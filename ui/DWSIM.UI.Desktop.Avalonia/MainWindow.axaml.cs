using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using System.Threading.Tasks;
using DWSIM.Interfaces;
using DWSIM.Thermodynamics.BaseClasses;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia;

/// <summary>
/// DWSIM launcher / welcome screen.
/// Equivalent of DWSIM.UI.Forms.Forms.MainForm (MainForm.eto.cs).
/// </summary>
public partial class MainWindow : Window
{
    public List<ConstantProperties> UserCompounds { get; } = new();

    public List<IUtilityPlugin5> Plugins { get; } = new();

    public List<IExtenderCollection> Extenders { get; } = new();

    /// <summary>
    /// Bottom container for extension panels (licensing, support).
    /// Mirrors Eto MainForm.BottomContainer so DWSIM.Support.dll can access it via reflection.
    /// </summary>
    public StackPanel BottomContainer => BottomPane;

    public MainWindow()
    {
        GlobalSettings.Settings.OldUI = false;
        GlobalSettings.Settings.DpiScale = GetTopLevel(this)?.RenderScaling ?? 1.0;

        InitializeComponent();
        IconHelper.ApplyWindowIcon(this);

        InitializeSupport();

        // the settings can keep the extensions out of the way, as the Windows launcher does
        if (GlobalSettings.Settings.LoadExtensionsAndPlugins)
        {
            LoadPlugins();
            LoadExtenders();
        }

        SetupDocuments();

        WireButtons();
        WireMenus();
        WireMenuIcons();
        LoadRecentFiles();
        LoadSamples();
        LoadFosseeFlowsheets();
        LoadCaseLibraryFlowsheets();
        // read the marker before laying it down again: if it survived, the last run did not close
        // normally, and the backup copies are worth offering back
        _previousRunCrashed = File.Exists(SessionLockPath);
        WriteSessionLock();

        Closing += OnMainWindowClosing;
        Opened += OnMainWindowOpened;
    }

    private bool _previousRunCrashed;

    private static string SessionLockPath =>
        Path.Combine(DWSIM.GlobalSettings.Settings.GetConfigFileDir(), "session.lock");

    private static void WriteSessionLock()
    {
        try { File.WriteAllText(SessionLockPath, DateTime.Now.ToString("o")); } catch { }
    }

    private async void OnMainWindowOpened(object? sender, EventArgs e)
    {
        var splash = new SplashWindow();
        splash.Show(this);

        if (_previousRunCrashed && BackupRecoveryWindow.FindBackups().Length > 0)
            await new BackupRecoveryWindow(OpenFlowsheetFile).ShowDialog(this);

        _ = CheckForUpdatesAsync();
    }

    /// <summary>Startup update check: if enabled, ask GitHub whether the running edition has a newer
    /// release. With automatic updates on and an installer for this installation type, offer to
    /// download it and install it when DWSIM closes; otherwise offer the release page.</summary>
    private async Task CheckForUpdatesAsync()
    {
        if (!DWSIM.GlobalSettings.Settings.CheckForUpdates) return;
        try
        {
            var current = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";
            DWSIM.GlobalSettings.Settings.CurrentRunningVersion = current;
            var info = await Task.Run(() => DWSIM.SharedClasses.UpdateCheck.CheckForUpdate(current, false));
            if (info == null) return;

            bool install = DWSIM.GlobalSettings.Settings.AutomaticUpdates && info.CanInstall;
            var text = DWSIM.SharedClasses.UpdateCheck.Describe(info, current);
            if (DWSIM.GlobalSettings.Settings.AutomaticUpdates && !info.CanInstall)
                text += "\n\nThis copy of DWSIM is portable, so it is updated by hand from the release page.";

            var body = new TextBlock
            {
                Text = text,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                Margin = new Thickness(14)
            };

            var later = new Button { Content = "Later", IsCancel = true, MinWidth = 90, Margin = new Thickness(6) };
            var action = new Button
            {
                Content = install ? L10n.T("Download and Install") : L10n.T("Open Release Page"),
                IsDefault = true, Width = 180, Margin = new Thickness(6)
            };
            action.Classes.Add("dialog");

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(8)
            };
            buttons.Children.Add(later);
            buttons.Children.Add(action);

            var root = new DockPanel();
            DockPanel.SetDock(buttons, global::Avalonia.Controls.Dock.Bottom);
            root.Children.Add(buttons);
            root.Children.Add(new ScrollViewer { Content = body });

            var dlg = new Window
            {
                Title = "Update Available",
                Width = 560,
                Height = 420,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = root
            };
            IconHelper.ApplyWindowIcon(dlg);
            bool accepted = false;
            later.Click += (_, _) => dlg.Close();
            action.Click += (_, _) => { accepted = true; dlg.Close(); };
            await dlg.ShowDialog(this);
            if (!accepted) return;

            if (!install) { OpenUrl(info.ReleaseUrl); return; }

            var installer = await DownloadUpdateAsync(info);
            if (installer == null) return;

            DWSIM.SharedClasses.UpdateCheck.PendingInstaller = installer;
            if (await ConfirmAsync("Install Update",
                    L10n.T("{0}\n\nClose DWSIM now? If you choose No, the update is installed when you close DWSIM.", DWSIM.SharedClasses.UpdateCheck.InstallDescription())))
                Close();
        }
        catch { }
    }

    /// <summary>Downloads the installer of <paramref name="info"/> with a progress window, and returns its
    /// path, or null when the user cancels or the download fails.</summary>
    private async Task<string?> DownloadUpdateAsync(DWSIM.SharedClasses.UpdateInfo info)
    {
        var cts = new System.Threading.CancellationTokenSource();
        var label = new TextBlock { Text = L10n.T("Downloading {0}...", info.AssetName), TextWrapping = TextWrapping.Wrap };
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, Height = 18, Margin = new Thickness(0, 10, 0, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        cancel.Classes.Add("dialog");

        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(label);
        panel.Children.Add(bar);
        panel.Children.Add(cancel);

        var dlg = new Window
        {
            Title = "Downloading Update",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel
        };
        IconHelper.ApplyWindowIcon(dlg);

        string? result = null;
        string? error = null;
        bool finished = false;
        cancel.Click += (_, _) => { cts.Cancel(); dlg.Close(); };
        dlg.Closing += (_, _) => { if (!finished) cts.Cancel(); };
        dlg.Opened += async (_, _) =>
        {
            try
            {
                result = await Task.Run(() => DWSIM.SharedClasses.UpdateCheck.DownloadUpdate(info, (read, total) =>
                    global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        if (total > 0) bar.Value = 100.0 * read / total;
                        label.Text = L10n.T("Downloading {0} ({1:N0} of {2:N0} MB)...", info.AssetName, read / 1048576.0, total / 1048576.0);
                    }), cts.Token));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!cts.IsCancellationRequested) error = ex.Message; }
            finished = true;
            dlg.Close();
        };
        await dlg.ShowDialog(this);

        if (error != null)
        {
            await ConfirmAsync("Update", L10n.T("The update couldn't be downloaded: {0}\n\nYou can download it from the release page.", error), okOnly: true);
            OpenUrl(info.ReleaseUrl);
        }
        return cts.IsCancellationRequested && !finished ? null : result;
    }

    private bool _exitConfirmed;

    private void OnMainWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // same prompt as the classic edition: with simulations open, ask before quitting (the X
        // button, the Exit menu and the OS close request all come through here)
        if (_openViews.Count > 0 && !_exitConfirmed)
        {
            e.Cancel = true;
            _ = ConfirmExitAsync();
            return;
        }
        try { DWSIM.GlobalSettings.Settings.SaveSettings("dwsim_newui.ini"); } catch { }
        // a clean close clears the marker, so the next run does not offer recovery
        try { File.Delete(SessionLockPath); } catch { }
    }

    private async System.Threading.Tasks.Task ConfirmExitAsync()
    {
        if (!await ConfirmAsync("Exit DWSIM", "There are open simulations. Are you sure you want to close DWSIM? Unsaved changes will be lost."))
        {
            App.RestartOnExit = false;
            return;
        }
        _exitConfirmed = true;
        Close();
    }

    private void LoadRecentFiles()
    {
        RecentFilesList.Items.Clear();
        foreach (var path in RecentFilesManager.Load())
            RecentFilesList.Items.Add(path);
    }

    private void LoadSamples()
    {
        SamplesList.Items.Clear();
        try
        {
            var samplesDir = FindSamplesDirectory();
            if (samplesDir != null)
            {
                var files = Directory.EnumerateFiles(samplesDir, "*.dwxm*")
                    .OrderBy(x => Path.GetFileNameWithoutExtension(x))
                    .ToList();
                foreach (var file in files)
                    SamplesList.Items.Add(new SampleItem(
                        Path.GetFileNameWithoutExtension(file), file));
            }
            else
            {
                SamplesList.Items.Add("(The samples directory wasn't found)");
            }
        }
        catch
        {
            SamplesList.Items.Add("(Could not load samples)");
        }
    }

    /// <summary>
    /// Searches for the samples directory in multiple locations:
    /// 1. Next to the running executable (installed layout)
    /// 2. DWSIM install directory (AppData\Local\DWSIM)
    /// 3. Repository PlatformFiles\Common\samples (development layout)
    /// </summary>
    private static string? FindSamplesDirectory()
    {
        var candidates = new System.Collections.Generic.List<string>();

        // 1. Standard: next to the executable
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "samples"));

        // 2. Installed DWSIM location (Windows)
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
            candidates.Add(Path.Combine(localAppData, "DWSIM", "samples"));

        // 3. Development layout: repo\PlatformFiles\Common\samples
        var repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));
        candidates.Add(Path.Combine(repoRoot, "PlatformFiles", "Common", "samples"));

        foreach (var dir in candidates)
        {
            if (Directory.Exists(dir))
                return dir;
        }

        return null;
    }

    private void WireButtons()
    {
        // Process Modeling
        LnkNew.Click += (_, _) => OpenNewFlowsheet();
        LnkNewWizard.Click += async (_, _) => await OpenNewWithWizardAsync();
        LnkNewFromDrawing.Click += (_, _) => OpenNewFromDrawing();
        LnkImportSimulation.Click += (_, _) => ImportFromOtherSimulators();
        LnkLoadFile.Click += async (_, _) => await OpenFileDialogAsync();

        // Compound creation / data regression. Both tools work over a flowsheet, so a new
        // simulation is opened for them, which is what the Windows screen does with its MDI child
        LnkNewRegression.Click += (_, _) => OpenRegression(loadFromFile: false);
        LnkLoadRegression.Click += (_, _) => OpenRegression(loadFromFile: true);
        LnkNewCompound.Click += (_, _) => new CompoundCreatorWindow().Show(this);
        LnkNewSolid.Click += (_, _) => new BiomassCompoundCreatorWindow().Show(this);
        LnkNewBlackOil.Click += (_, _) => new BlackOilCompoundCreatorWindow().Show(this);
        LnkNewCompoundWiz.Click += (_, _) => new CompoundCreatorWindow().Show(this);

        // the preview in the details panel is small, so a click opens it in a window of its own
        DetailsPreview.Tapped += async (_, _) =>
        {
            if (_detailsPreviewPng == null) return;
            var screen = Screens.ScreenFromWindow(this);
            var viewer = new ImageViewerWindow(_detailsPreviewPng, DetailsTitle.Text ?? "Image");
            if (screen != null)
            {
                viewer.Width = screen.WorkingArea.Width / screen.Scaling * 0.8;
                viewer.Height = screen.WorkingArea.Height / screen.Scaling * 0.85;
            }
            await viewer.ShowDialog(this);
        };
        LnkDatabaseManager.Click += async (_, _) => await new DatabaseManagerWindow().ShowDialog(this);

        // Documentation
        LnkGuideHtml.Click += (_, _) => OpenUserGuide();
        LnkGuidePdf.Click += (_, _) => OpenUserGuidePdf();
        LnkTutorials.Click += (_, _) => OpenUrl("https://dwsim.org/tutorials/");
        LnkLearning.Click += (_, _) => OpenUrl("https://dwsim.org/wiki/index.php?title=Category:Tutorials");
        LnkPublications.Click += (_, _) => OpenUrl("https://dwsim.org/wiki/index.php?title=Literature");
        LnkApiDocs.Click += (_, _) => OpenUrl("https://dwsim.org/help/api/");

        // Support
        BtnSupportPatreon.Click += (_, _) => OpenUrl("https://www.patreon.com/cw/dwsim/membership");
        BtnSponsorGitHub.Click += (_, _) => OpenUrl("https://github.com/sponsors/DanWBR");
        BtnSponsorPatreon.Click += (_, _) => OpenUrl("https://www.patreon.com/join/dwsim?");
        BtnSponsorCoffee.Click += (_, _) => OpenUrl("https://www.buymeacoffee.com/dwsim");

        // FOSSEE
        BtnFosseeProject.Click += (_, _) => OpenUrl("https://dwsim.fossee.in/flowsheeting-project");
        BtnFosseeSite.Click += (_, _) => OpenUrl("https://fossee.in/");
        FosseeList.DoubleTapped += (_, _) => OpenFosseeFlowsheet();

        // Case Library
        BtnCaseLibraryRepo.Click += (_, _) => OpenUrl("https://github.com/DanWBR/dwsim-case-library");
        DetailsOpen.Click += (_, _) => _detailsOpen?.Invoke();
        BtnCaseLibraryContribute.Click += (_, _) => OpenUrl("https://github.com/DanWBR/dwsim-case-library/blob/main/CONTRIBUTING.md");
        CaseLibraryList.DoubleTapped += (_, _) => OpenCaseLibraryFlowsheet();

        // details panel: follows the selection of the list on top
        RecentFilesList.SelectionChanged += (_, _) =>
        {
            if (RecentFilesList.SelectedItem is string p)
            {
                SetOpenButton("Open", () => OpenFlowsheetFile(p));
                ShowDetails(Path.GetFileNameWithoutExtension(p), () => DWSIM.SharedClasses.FlowsheetFileInfo.Read(p));
            }
        };
        SamplesList.SelectionChanged += (_, _) =>
        {
            if (SamplesList.SelectedItem is SampleItem s)
            {
                SetOpenButton("Open", () => OpenFlowsheetFile(s.FilePath));
                ShowDetails(s.DisplayName, () => DWSIM.SharedClasses.FlowsheetFileInfo.Read(s.FilePath));
            }
        };
        CaseLibraryList.SelectionChanged += (_, _) =>
        {
            if (CaseLibraryList.SelectedItem is CaseLibraryItem c)
            {
                SetOpenButton("Download and Open", OpenCaseLibraryFlowsheet);
                ShowDetails(c.Flowsheet.Title, () => DWSIM.SharedClasses.FlowsheetFileInfo.ReadCaseLibrary(c.Flowsheet));
            }
        };
        FosseeList.SelectionChanged += (_, _) =>
        {
            if (FosseeList.SelectedItem is FosseeItem f)
            {
                SetOpenButton("Download and Open", OpenFosseeFlowsheet);
                ShowDetails(f.Flowsheet.Title, () => DWSIM.SharedClasses.FlowsheetFileInfo.FromFossee(f.Flowsheet));
            }
        };
        WelcomeTabs.SelectionChanged += (_, e) =>
        {
            // the lists raise the same routed event; only a change of tab clears the panel
            if (!ReferenceEquals(e.Source, WelcomeTabs)) return;
            foreach (var lb in new[] { RecentFilesList, SamplesList, CaseLibraryList, FosseeList })
                lb.SelectedItem = null;
            ClearDetails();
        };

        BtnSettings.Click += async (_, _) => { await new PreferencesWindow().ShowDialog(this); FlowsheetView.NotifyGlobalSettingsChanged(); };
        BtnAbout.Click += (_, _) => ShowAbout();
    }

    private async System.Threading.Tasks.Task OpenNewWithWizardAsync()
    {
        var view = AddDocument("");
        await view.NewWithoutWizardAsync();
        view.ShowSetupWizard();
    }

    private async void OpenRegression(bool loadFromFile)
    {
        var view = AddDocument("");
        await view.NewWithoutWizardAsync();
        view.ShowDataRegression(loadFromFile);
    }

    // -------------------------------------------------------------------------
    // FOSSEE flowsheets
    // -------------------------------------------------------------------------

    // -------------------------------------------------------------------------
    // Details panel of the welcome screen
    // -------------------------------------------------------------------------

    private int _detailsRequest;

    // what the Open button at the bottom of the panel does for the item shown
    private Action? _detailsOpen;

    private void SetOpenButton(string text, Action? action)
    {
        _detailsOpen = action;
        DetailsOpen.Content = text;
        DetailsOpen.IsVisible = action != null;
    }

    private void ClearDetails()
    {
        _detailsRequest++;
        DetailsTitle.Text = "Simulation Details";
        DetailsSubtitle.IsVisible = false;
        DetailsBadges.Children.Clear();
        DetailsBadges.IsVisible = false;
        DetailsBadgeNote.IsVisible = false;
        DetailsWarning.IsVisible = false;
        SetDetailsPreview(null);
        SetOpenButton("Open", null);
        DetailsComments.IsVisible = false;
        DetailsSections.Children.Clear();
        DetailsFooter.Children.Clear();
        DetailsFooter.IsVisible = false;
        DetailsNote.Text = "Select a simulation in the list to see its details.";
        DetailsNote.IsVisible = true;
    }

    /// <summary>Reads the details in the background; only the last request reaches the panel.</summary>
    private async void ShowDetails(string title, Func<DWSIM.SharedClasses.FlowsheetFileInfo> read)
    {
        var req = ++_detailsRequest;
        DetailsTitle.Text = title;
        DWSIM.SharedClasses.FlowsheetFileInfo info;
        try
        {
            info = await Task.Run(read);
        }
        catch (Exception ex)
        {
            if (req != _detailsRequest) return;
            DetailsNote.Text = ex.Message;
            DetailsNote.IsVisible = true;
            return;
        }
        if (req != _detailsRequest) return;

        DetailsTitle.Text = info.DisplayTitle();
        var subtitle = info.Subtitle();
        DetailsSubtitle.Text = subtitle;
        DetailsSubtitle.IsVisible = subtitle != "";

        // the badges (a 3D model in the file), with what the model holds under them
        DetailsBadges.Children.Clear();
        foreach (var b in info.Badges())
        {
            var badge = new Border { Child = new TextBlock { Text = b } };
            badge.Classes.Add("detailsBadge");
            DetailsBadges.Children.Add(badge);
        }
        DetailsBadges.IsVisible = DetailsBadges.Children.Count > 0;
        var about3d = info.Model3DDescription();
        DetailsBadgeNote.Text = about3d;
        DetailsBadgeNote.IsVisible = about3d != "";

        SetDetailsPreview(info.Preview);

        DetailsWarningText.Text = info.Warning;
        DetailsWarning.IsVisible = !string.IsNullOrEmpty(info.Warning);

        DetailsComments.Text = info.Comments;
        DetailsComments.IsVisible = !string.IsNullOrWhiteSpace(info.Comments);

        DetailsSections.Children.Clear();
        foreach (var section in info.GetSections())
            DetailsSections.Children.Add(BuildDetailsSection(section));

        DetailsFooter.Children.Clear();
        var footer = info.FooterLines();
        for (int i = 0; i < footer.Count; i++)
        {
            // the folder is the last line: one line, shortened at the start, the whole path in the tooltip
            bool folder = i == footer.Count - 1;
            var tb = new TextBlock
            {
                Text = footer[i],
                FontSize = 11,
                TextWrapping = folder ? TextWrapping.NoWrap : TextWrapping.Wrap,
                TextTrimming = folder ? TextTrimming.LeadingCharacterEllipsis : TextTrimming.None
            };
            if (folder) ToolTip.SetTip(tb, footer[i]);
            DetailsFooter.Children.Add(tb);
        }
        DetailsFooter.IsVisible = DetailsFooter.Children.Count > 0;

        var note = "";
        if (!string.IsNullOrEmpty(info.ErrorMessage))
            note = info.ErrorMessage;
        else if (info.Preview == null && !string.IsNullOrEmpty(info.FilePath))
            note = "This file doesn't have a flowsheet picture yet. It gets one the next time it's saved.";
        DetailsNote.Text = note;
        DetailsNote.IsVisible = note != "";
    }

    /// <summary>A header in small capitals, then the items as tags or the facts as a two-column table.</summary>
    private static Control BuildDetailsSection(DWSIM.SharedClasses.FlowsheetFileInfo.DetailSection section)
    {
        var panel = new StackPanel { Spacing = 8 };
        var header = new TextBlock { Text = section.Header.ToUpperInvariant() };
        header.Classes.Add("detailsHeader");
        panel.Children.Add(header);

        if (section.Items.Count > 0)
        {
            var tags = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, -6) };
            foreach (var item in section.Items)
            {
                var chip = new Border { Child = new TextBlock { Text = item } };
                chip.Classes.Add("detailsChip");
                tags.Children.Add(chip);
            }
            panel.Children.Add(tags);
        }

        if (section.Facts.Count > 0)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            int row = 0;
            foreach (var kv in section.Facts)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var label = new TextBlock { Text = kv.Key, Opacity = 0.6, FontSize = 12, Margin = new Thickness(0, 0, 14, 4) };
                var value = new SelectableTextBlock { Text = kv.Value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
                Grid.SetRow(label, row);
                Grid.SetRow(value, row);
                Grid.SetColumn(value, 1);
                grid.Children.Add(label);
                grid.Children.Add(value);
                row++;
            }
            panel.Children.Add(grid);
        }

        return panel;
    }

    private byte[]? _detailsPreviewPng;

    private void SetDetailsPreview(byte[]? png)
    {
        _detailsPreviewPng = null;
        var old = DetailsPreview.Source as IDisposable;
        DetailsPreview.Source = null;
        old?.Dispose();
        DetailsPreviewCard.IsVisible = false;
        if (png == null) return;
        try
        {
            using var ms = new MemoryStream(png);
            DetailsPreview.Source = new global::Avalonia.Media.Imaging.Bitmap(ms);
            DetailsPreviewCard.IsVisible = true;
            _detailsPreviewPng = png;
        }
        catch { }
    }

    private sealed class FosseeItem
    {
        public FosseeItem(DWSIM.SharedClasses.FOSSEEFlowsheet flowsheet)
        {
            Flowsheet = flowsheet;
        }

        public DWSIM.SharedClasses.FOSSEEFlowsheet Flowsheet { get; }

        public override string ToString()
        {
            return $"{Flowsheet.Title} - {Flowsheet.ProposerName} ({Flowsheet.Institution})";
        }
    }

    /// <summary>
    /// Reads the flowsheet index off the FOSSEE site. It is a web request, so it runs in the
    /// background and the list fills in when it lands.
    /// </summary>
    private async void LoadFosseeFlowsheets()
    {
        FosseeList.Items.Clear();
        FosseeList.Items.Add("Loading flowsheets from dwsim.fossee.in...");

        try
        {
            var list = await System.Threading.Tasks.Task.Run(
                () => DWSIM.SharedClasses.FOSSEEFlowsheets.GetFOSSEEFlowsheets());

            FosseeList.Items.Clear();

            if (list == null || list.Count == 0)
            {
                FosseeList.Items.Add("(The server didn't return any flowsheets)");
                return;
            }

            foreach (var flowsheet in list.OrderBy(x => x.Title))
                FosseeList.Items.Add(new FosseeItem(flowsheet));
        }
        catch (Exception ex)
        {
            FosseeList.Items.Clear();
            FosseeList.Items.Add("(Could not reach the FOSSEE site: " + ex.Message + ")");
        }
    }

    /// <summary>
    /// Downloads the selected flowsheet and opens it as a document, after asking, which is what
    /// the Windows welcome screen does.
    /// </summary>
    private async void OpenFosseeFlowsheet()
    {
        if (FosseeList.SelectedItem is not FosseeItem item) return;

        var info = item.Flowsheet;

        var message = $"Title: {info.Title}\nAuthor: {info.ProposerName}\nInstitution: {info.Institution}\n\n" +
                      "Download and open this flowsheet?";

        if (!await ConfirmAsync("Open FOSSEE Flowsheet", message)) return;

        try
        {
            var path = await System.Threading.Tasks.Task.Run(() =>
            {
                // the index only carries the page address; the download link lives on the page
                var details = string.IsNullOrEmpty(info.DownloadLink)
                    ? DWSIM.SharedClasses.FOSSEEFlowsheets.GetFOSSEEFlowsheetInfo(info.Address)
                    : info;

                var temp = DWSIM.SharedClasses.FOSSEEFlowsheets.DownloadFlowsheet(details.DownloadLink, null);

                // the download has no extension, and the loader picks the reader from it
                var target = Path.Combine(Path.GetTempPath(),
                    MakeFileName(info.Title) + (IsZip(temp) ? ".dwxmz" : ".dwxml"));

                File.Copy(temp, target, true);
                try { File.Delete(temp); } catch { }

                return target;
            });

            OpenFlowsheetFile(path);
        }
        catch (Exception ex)
        {
            await ConfirmAsync("Error", L10n.T("Could not download the flowsheet: {0}", ex.Message), okOnly: true);
        }
    }

    private static bool IsZip(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return stream.ReadByte() == 'P' && stream.ReadByte() == 'K';
        }
        catch
        {
            return false;
        }
    }

    // -------------------------------------------------------------------------
    // Case Library flowsheets (github.com/DanWBR/dwsim-case-library)
    // -------------------------------------------------------------------------

    private sealed class CaseLibraryItem
    {
        public CaseLibraryItem(DWSIM.SharedClasses.CaseLibraryFlowsheet flowsheet)
        {
            Flowsheet = flowsheet;
        }

        public DWSIM.SharedClasses.CaseLibraryFlowsheet Flowsheet { get; }

        public override string ToString() => Flowsheet.DisplayName;
    }

    /// <summary>
    /// Reads the case index off the GitHub repository. It is a web request, so it runs in the
    /// background and the list fills in when it lands.
    /// </summary>
    private async void LoadCaseLibraryFlowsheets()
    {
        CaseLibraryList.Items.Clear();
        CaseLibraryList.Items.Add("Loading cases from the DWSIM Case Library...");

        try
        {
            // the list, or the copy from last time when the Case Library cannot be reached (note says so)
            string note = null;
            var list = await System.Threading.Tasks.Task.Run(
                () => DWSIM.SharedClasses.CaseLibraryFlowsheets.GetCaseLibraryFlowsheets(ref note));

            CaseLibraryList.Items.Clear();

            if (list == null || list.Count == 0)
            {
                CaseLibraryList.Items.Add("(The server didn't return any cases)");
                return;
            }

            if (note != null) CaseLibraryList.Items.Add("(" + note + ")");
            foreach (var flowsheet in list)
                CaseLibraryList.Items.Add(new CaseLibraryItem(flowsheet));
        }
        catch (Exception ex)
        {
            CaseLibraryList.Items.Clear();
            // the message names what failed and why
            CaseLibraryList.Items.Add("(" + ex.Message + ")");
        }
    }

    /// <summary>
    /// Downloads the selected case and opens it as a document, after asking.
    /// </summary>
    private async void OpenCaseLibraryFlowsheet()
    {
        if (CaseLibraryList.SelectedItem is not CaseLibraryItem item) return;

        var info = item.Flowsheet;

        // a case this DWSIM cannot open says what it needs
        var missing = info.MissingComponents;
        var message = $"Title: {info.Title}\nCategory: {info.Category}\n\n" +
                      (missing.Count > 0
                          ? "This case uses components of DWSIM Patreon Edition that this DWSIM does not have: " + string.Join(", ", missing) +
                            ". It will not open here.\n\nDownload and try to open it anyway?"
                          : "Download and open this case?");

        if (!await ConfirmAsync("Open Case Library Flowsheet", message)) return;

        try
        {
            var path = await System.Threading.Tasks.Task.Run(
                () => DWSIM.SharedClasses.CaseLibraryFlowsheets.DownloadFlowsheet(info.DownloadUrl, null));

            OpenFlowsheetFile(path);
        }
        catch (Exception ex)
        {
            await ConfirmAsync("Error", L10n.T("Could not download the case: {0}", ex.Message), okOnly: true);
        }
    }

    private static string MakeFileName(string title)
    {
        var name = new string(title.Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray());
        return string.IsNullOrWhiteSpace(name) ? "fossee_flowsheet" : name.Trim();
    }

    private async System.Threading.Tasks.Task<bool> ConfirmAsync(string title, string message,
                                                                 bool okOnly = false)
    {
        var result = false;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 0, 16, 12)
        };

        var dlg = new Window
        {
            Title = title,
            Width = 460,
            Height = 220,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = IconHelper.GetWindowIcon()
        };

        if (!okOnly)
        {
            var no = new Button { Content = "No", MinWidth = 80, IsCancel = true };
            no.Classes.Add("dialog");
            no.Click += (_, _) => dlg.Close();
            buttons.Children.Add(no);
        }

        var ok = new Button { Content = okOnly ? L10n.T("OK") : L10n.T("Yes"), Width = 80, IsDefault = true };
        ok.Classes.Add("dialog");
        ok.Click += (_, _) => { result = true; dlg.Close(); };
        buttons.Children.Add(ok);

        var body = new DockPanel();
        DockPanel.SetDock(buttons, global::Avalonia.Controls.Dock.Bottom);
        body.Children.Add(buttons);
        body.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(13),
            Margin = new Thickness(20, 20, 20, 0)
        });

        dlg.Content = body;

        await dlg.ShowDialog(this);

        return result;
    }

    private void OpenUserGuidePdf()
    {
        // The distribution ships docs/User_Guide.pdf (case matters on Linux/macOS).
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "docs", "User_Guide.pdf");
        if (File.Exists(path)) OpenUrl(path); else OpenUserGuide();
    }

    private void WireMenus()
    {
        MenuNew.Click   += (_, _) => OpenNewFlowsheet();

        // the list is read when the submenu opens, so it is never stale
        MenuRecent.SubmenuOpened += (_, _) => RecentFilesMenu.Fill(MenuRecent, OpenFlowsheetFile);
        RecentFilesMenu.Fill(MenuRecent, OpenFlowsheetFile);
        MenuOpen.Click  += async (_, _) => await OpenFileDialogAsync();
        MenuExit.Click  += (_, _) => Close();
        MenuAbout.Click += (_, _) => ShowAbout();
        MenuPrefs.Click += async (_, _) => { await new PreferencesWindow().ShowDialog(this); FlowsheetView.NotifyGlobalSettingsChanged(); };
        MenuUserGuide.Click += (_, _) => OpenUserGuide();
        MenuHelpSupport.Click += (_, _) => OpenUrl("https://dwsim.org/wiki/index.php?title=Support");
        MenuHelpBug.Click += (_, _) => OpenUrl("https://github.com/DanWBR/dwsim11/issues");
        MenuHelpWebsite.Click += (_, _) => OpenUrl("https://dwsim.org");

        RecentFilesList.DoubleTapped += (_, _) =>
        {
            if (RecentFilesList.SelectedItem is string path)
                OpenFlowsheetFile(path);
        };

        SamplesList.DoubleTapped += (_, _) =>
        {
            if (SamplesList.SelectedItem is SampleItem si)
                OpenFlowsheetFile(si.FilePath);
        };
    }

    private void WireMenuIcons()
    {
        IconHelper.Set(MenuNew,         "\U0001F4C4"); // page
        IconHelper.Set(MenuOpen,        "\U0001F4C2"); // open folder
        IconHelper.Set(MenuExit,        "✖");          // heavy X
        IconHelper.Set(MenuPrefs,       "⚙");          // gear
        IconHelper.Set(MenuUserGuide,   "\U0001F4D6"); // open book
        IconHelper.Set(MenuHelpSupport, "❤");          // heart
        IconHelper.Set(MenuHelpBug,     "\U0001F41B"); // bug
        IconHelper.Set(MenuHelpWebsite, "\U0001F310"); // globe
        IconHelper.Set(MenuAbout,       "ℹ");          // info
    }

    private static void OpenUserGuide()
    {
        // Try local docs first, then online
        var localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "docs", "dwsim-help", "index.html");
        if (File.Exists(localPath))
            OpenUrl(localPath);
        else
            OpenUrl("https://dwsim.org/");
    }

    private static void OpenUrl(string url)
    {
        // ShellExecute (UseShellExecute=true) is the obvious choice, but on a machine whose default
        // browser/protocol registration is broken it throws "no application found" and pops the shell's
        // own error dialog. The per-OS openers resolve the default handler more reliably, so try them
        // first (both for web URLs and local file paths) and fall back to ShellExecute.
        try
        {
            if (OperatingSystem.IsWindows())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + url + "\"") { UseShellExecute = false });
            else if (OperatingSystem.IsMacOS())
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("open", url) { UseShellExecute = false });
            else
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
        }
        catch
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch
            {
                // Browser launch can fail on locked-down machines; fail silently rather than crash.
            }
        }
    }

    // -------------------------------------------------------------------------
    // Documents: one tab per open simulation, in place of the MDI client area
    // -------------------------------------------------------------------------

    // Open simulations are kept permanently in the visual tree (DocContentHost), with only the
    // active one visible, instead of Dock's document virtualization. Dock detached an inactive
    // simulation, and its nested inner DockControl came back blank when the tab was shown again
    // (and crashed when a document was floated), so the simulation tabs are hosted by hand here.
    private readonly List<FlowsheetView> _openViews = new();
    private readonly Dictionary<FlowsheetView, Button> _tabButtons = new();

    private static readonly IBrush ActiveTabBrush = new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0));

    /// <summary>The simulation the menu and the window title currently follow.</summary>
    public FlowsheetView? ActiveFlowsheet { get; private set; }

    private void SetupDocuments()
    {
        // Simulation tabs are hand-hosted in DocTabBar / DocContentHost (see AddDocument), so the
        // open simulations are never detached from the visual tree. Nothing to initialize here.
    }

    /// <summary>A simulation tab: the title (click activates the simulation) and a close X.</summary>
    private Button BuildTab(FlowsheetView view)
    {
        var titleText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Text = view.DisplayName };

        var glyph = new global::Avalonia.Controls.Shapes.Path
        {
            Width = 9,
            Height = 9,
            Stretch = Stretch.Uniform,
            Data = Geometry.Parse("M0,1 L1,0 L4.5,3.5 L8,0 L9,1 L5.5,4.5 L9,8 L8,9 L4.5,5.5 L1,9 L0,8 L3.5,4.5 Z"),
            Fill = Brushes.Gray,
            VerticalAlignment = VerticalAlignment.Center
        };
        var close = new Button
        {
            Content = glyph,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2),
            Width = 18,
            Height = 18,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.Hand)
        };
        close.Click += (_, e) => { e.Handled = true; _ = TryCloseDocumentAsync(view); };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(titleText);
        row.Children.Add(close);

        var tab = new Button
        {
            Content = row,
            Background = Brushes.Transparent,
            Padding = new Thickness(10, 4),
            Margin = new Thickness(0, 0, 2, 0),
            BorderThickness = new Thickness(0, 0, 0, 2),
            BorderBrush = Brushes.Transparent,
            Cursor = new global::Avalonia.Input.Cursor(global::Avalonia.Input.StandardCursorType.Hand)
        };
        tab.Click += (_, _) => SetActiveFlowsheet(view);
        return tab;
    }

    /// <summary>Confirms with the simulation, then removes its tab and content and shows the next one.</summary>
    private async System.Threading.Tasks.Task TryCloseDocumentAsync(FlowsheetView view)
    {
        if (!await view.ConfirmCloseAsync()) return;
        RemoveDocument(view);
    }

    /// <summary>
    /// Opens a simulation in place of a new one, without asking to save the new one: the simulation
    /// wizard does this when the user picks a ready-made simulation of the process.
    /// </summary>
    internal void ReplaceDocument(FlowsheetView view, string path)
    {
        OpenFlowsheetFile(path);
        if (_openViews.Contains(view)) RemoveDocument(view);
    }

    /// <summary>Removes the tab and the content of a simulation and shows the next one.</summary>
    private void RemoveDocument(FlowsheetView view)
    {
        var index = _openViews.IndexOf(view);
        _openViews.Remove(view);
        DocContentHost.Children.Remove(view);
        if (_tabButtons.TryGetValue(view, out var tab))
        {
            DocTabBar.Children.Remove(tab);
            _tabButtons.Remove(view);
        }

        if (ReferenceEquals(ActiveFlowsheet, view))
        {
            if (_openViews.Count > 0)
                SetActiveFlowsheet(_openViews[System.Math.Min(index, _openViews.Count - 1)]);
            else
                ShowWelcomeIfEmpty();
        }
    }

    /// <summary>The window title: the flowsheet name, followed by the full file path in parentheses
    /// once the simulation has been saved, mirroring the classic Windows title bar.</summary>
    private static string FormatTitle(FlowsheetView view) =>
        view.FilePath != null
            ? $"DWSIM - {view.DisplayName} ({view.FilePath})"
            : $"DWSIM - {view.DisplayName}";

    private FlowsheetView AddDocument(string title)
    {
        var view = new FlowsheetView
        {
            SimulationName = title,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsVisible = false
        };

        _openViews.Add(view);
        DocContentHost.Children.Add(view);

        var tab = BuildTab(view);
        _tabButtons[view] = tab;
        DocTabBar.Children.Add(tab);

        view.TitleChanged += (_, _) =>
        {
            if (_tabButtons.TryGetValue(view, out var t) && t.Content is StackPanel row &&
                row.Children.Count > 0 && row.Children[0] is TextBlock tb)
                tb.Text = view.DisplayName;
            if (ReferenceEquals(ActiveFlowsheet, view)) Title = FormatTitle(view);
        };
        view.CloseRequested += (_, _) => _ = TryCloseDocumentAsync(view);

        // File > New and File > Open open another document instead of replacing this one
        view.NewRequested += (_, _) => OpenNewFlowsheet();
        view.OpenRequested += async (_, _) => await OpenFileDialogAsync();
        view.OpenRecentRequested += (_, path) => OpenFlowsheetFile(path);

        WelcomeHost.IsVisible = false;
        DocumentsHost.IsVisible = true;

        SetActiveFlowsheet(view);

        return view;
    }

    /// <summary>
    /// Puts the menu of the active simulation in the main window's menu bar, which is what the
    /// Windows MDI parent does with its child menus.
    /// </summary>
    private void SetActiveFlowsheet(FlowsheetView? view)
    {
        ActiveFlowsheet = view;

        // Show only the active simulation. The others stay parented in DocContentHost, hidden, so
        // their inner DockControl is never detached from the visual tree (which returned it blank).
        foreach (var v in _openViews) v.IsVisible = ReferenceEquals(v, view);
        foreach (var pair in _tabButtons)
        {
            var active = ReferenceEquals(pair.Key, view);
            pair.Value.BorderBrush = active ? ActiveTabBrush : Brushes.Transparent;
            pair.Value.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
        }

        MenuHost.Content = view != null ? view.FlowsheetMenu : BaseMenu;
        Title = view != null ? FormatTitle(view) : L10n.T("DWSIM");

        // the extension buttons follow the active flowsheet: show its set, and none on the welcome
        // screen, so opening and closing simulations does not leave stale buttons on the strip
        if (MenuBarExtensions != null)
        {
            MenuBarExtensions.Children.Clear();
            // The Support button is persistent: it rides the strip on the welcome screen and on every
            // flowsheet, to the left of the flowsheet's own extension buttons (e.g. the assistant).
            if (BtnSupportPatreon != null) MenuBarExtensions.Children.Add(BtnSupportPatreon);
            if (view != null)
                foreach (var button in view.ExtensionButtons)
                    MenuBarExtensions.Children.Add(button);
        }
    }

    /// <summary>
    /// Re-applies the given view's extension buttons to the menu-bar strip. LoadFlowsheetExtensions
    /// populates the buttons after the flowsheet has loaded, which is after SetActiveFlowsheet
    /// already built the strip from the then-empty list; this puts them on once they exist.
    /// </summary>
    public void RefreshExtensionButtons(FlowsheetView view)
    {
        if (ActiveFlowsheet != view || MenuBarExtensions == null) return;
        MenuBarExtensions.Children.Clear();
        if (BtnSupportPatreon != null) MenuBarExtensions.Children.Add(BtnSupportPatreon);
        foreach (var button in view.ExtensionButtons)
            MenuBarExtensions.Children.Add(button);
    }

    private void ShowWelcomeIfEmpty()
    {
        if (_openViews.Count > 0) return;

        DocumentsHost.IsVisible = false;
        WelcomeHost.IsVisible = true;

        SetActiveFlowsheet(null);
    }

    // -------------------------------------------------------------------------
    // Actions
    // -------------------------------------------------------------------------

    private async void OpenNewFlowsheet()
    {
        var view = AddDocument("");
        await view.NewWithoutWizardAsync();
    }

    /// <summary>
    /// A new, empty flowsheet with the Import Flowsheet from Drawing wizard (CAD Tools) open on it, to build the
    /// flowsheet from a process flow diagram or a P&amp;ID.
    /// </summary>
    private async void OpenNewFromDrawing()
    {
        const string drawingImportId = "e7d93c50-2a1f-4b6e-9c84-5f0b3a7d1e62";
        var importer = Extenders.SelectMany(c => c.Collection).OfType<IExtender>().FirstOrDefault(x => x.ID == drawingImportId);
        if (importer == null)
        {
            await ConfirmAsync("Create New from PFD or P&ID", "The import from a PFD or P&ID is part of the CAD Tools extension, which was not found.", okOnly: true);
            return;
        }

        // the import sets the compounds and the property package up from the drawing
        var view = AddDocument("");
        await view.NewWithoutWizardAsync();
        if (view.FlowsheetObject == null) return;

        if (importer is IExtender6 gui)
        {
            try { gui.SetFlowsheetGUI(view); } catch { }
        }
        importer.SetFlowsheet(view.FlowsheetObject);
        // the "Loading databases" window closes on a posted call: open the wizard after it is gone, or the
        // wizard takes that closing window as its owner and closes with it
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Activate();
            importer.Run();
        }, global::Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// Opens the wizard that imports a simulation of another process simulator (File > Import files from other
    /// process simulators on a simulation window), for the shortcut of the welcome screen.
    /// </summary>
    private async void ImportFromOtherSimulators()
    {
        const string simulationImportId = "7C2B9E14-5A3D-4F8B-9E61-3D0A6B1C4E71";
        var importer = Extenders.SelectMany(c => c.Collection).OfType<IExtender>().FirstOrDefault(x => x.ID == simulationImportId);
        if (importer == null)
        {
            await ConfirmAsync("Import from Other Simulators", "The import of files from other process simulators is an extension of the Patreon edition, which was not found.", okOnly: true);
            return;
        }

        // the wizard opens over this window, which is also what opens the flowsheet it builds
        importer.SetMainWindow(this);
        if (importer is IExtender6 gui)
        {
            try { gui.SetFlowsheetGUI(this); } catch { }
        }
        importer.Run();
    }

    private async System.Threading.Tasks.Task OpenFileDialogAsync()
    {
        var top = TopLevel.GetTopLevel(this)!;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open DWSIM Simulation",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("DWSIM Simulation")
                {
                    Patterns = new[] { "*.dwxmz", "*.dwxml", "*.xml" }
                },
                FilePickerFileTypes.All
            }
        });

        if (files.Count > 0)
            OpenFlowsheetFile(files[0].Path.LocalPath);
    }

    public async void OpenFlowsheetFile(string path)
    {
        var view = AddDocument(System.IO.Path.GetFileNameWithoutExtension(path));

        try
        {
            await view.LoadAsync(path);
            RecentFilesManager.Add(path);
            LoadRecentFiles();
        }
        catch { }
    }

    private async void ShowAbout()
    {
        await new AboutWindow().ShowDialog(this);
    }

    // -------------------------------------------------------------------------
    // Recent files management
    // -------------------------------------------------------------------------

    public void AddRecentFile(string path)
    {
        if (!RecentFilesList.Items.Contains(path))
            RecentFilesList.Items.Insert(0, path);
    }

    // -------------------------------------------------------------------------
    // Extension / Plugin loading
    // (Ported from DWSIM.UI.Desktop.Forms MainForm.eto.cs)
    // -------------------------------------------------------------------------

    private void InitializeSupport()
    {
        Assembly? sa = null;
        // Probe the app's own directory first (flat self-contained bundle, the macOS/Linux layout),
        // then the parent directory (the nested Windows Plus layout).
        var appDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
        foreach (var candidate in new[]
                 {
                     Path.Combine(appDir, "DWSIM.Support.dll"),
                     Path.Combine(Path.GetDirectoryName(appDir)!, "DWSIM.Support.dll")
                 })
        {
            try
            {
                if (File.Exists(candidate))
                {
                    // LoadFrom (default ALC), NOT LoadFile (isolated ALC): the Plus extensions load via
                    // Assembly.LoadFrom into the default context and resolve DWSIM.Support there. LoadFile
                    // here would put the app's DWSIM.Support - the one that runs the licence check and
                    // populates Initialization.Details - in a SEPARATE instance, so the extensions saw a
                    // second copy with an empty licence state (GetAccessLevel()=0) and their Plus gate fired
                    // even for valid subscribers, while the membership panel (this instance) showed the tier.
                    sa = Assembly.LoadFrom(candidate);
                    break;
                }
            }
            catch { }
        }

        if (sa != null)
        {
            try
            {
                var tp = sa.CreateInstance("DWSIM.Support.Initialization");
                tp?.GetType().GetMethod("Initialize")?.Invoke(tp, new object[] { this });
                Console.WriteLine("Support Initialized successfully.");
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error initializing Support: " + ex.Message);
            }
        }
    }

    private void LoadPlugins()
    {
        var pluginAssemblies = LoadPluginAssemblies();
        var pluginList = GetPlugins(pluginAssemblies);
        foreach (var ip in pluginList)
        {
            Console.WriteLine($"Loaded plugin library {ip.Name}");
            Plugins.Add(ip);
        }

        // Discover IUnitOperationExtension types in plugin + extender assemblies
        var uoExtAssemblies = new List<Assembly>(pluginAssemblies);
        try { uoExtAssemblies.AddRange(LoadExtenderDLLs()); } catch { }

        foreach (var asm in uoExtAssemblies)
        {
            try
            {
                foreach (var t in asm.GetExportedTypes())
                {
                    try
                    {
                        // a flowsheet-level solver registers with the solver, so that a flowsheet whose
                        // SolverStrategy asks for one finds it
                        if (t.GetInterfaces().Contains(typeof(IExternalFlowsheetSolver))
                            && !t.IsAbstract && !t.IsInterface)
                        {
                            if (Activator.CreateInstance(t) is IExternalFlowsheetSolver fsolver)
                            {
                                DWSIM.FlowsheetSolver.FlowsheetSolver.RegisterFlowsheetSolver(fsolver);
                                Console.WriteLine($"Loaded flowsheet solver: {fsolver.DisplayText}");
                            }
                        }
                        if (t.GetInterfaces().Contains(typeof(IUnitOperationExtension))
                            && !t.IsAbstract && !t.IsInterface)
                        {
                            var uoext = Activator.CreateInstance(t) as IUnitOperationExtension;
                            if (uoext != null &&
                                !DWSIM.FlowsheetBase.FlowsheetBase.AvailableUnitOperationExtensions.ContainsKey(uoext.Name))
                            {
                                DWSIM.FlowsheetBase.FlowsheetBase.AvailableUnitOperationExtensions.Add(uoext.Name, uoext);
                                Console.WriteLine($"Loaded unit operation extension: {uoext.Name}");
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    private List<Assembly> LoadPluginAssemblies()
    {
        var pluginAssemblyList = new List<Assembly>();

        // 1. plugins/ next to the executable
        var basePlugins = GetExtensionDirectory("plugins");
        if (Directory.Exists(basePlugins))
        {
            foreach (var fi in new DirectoryInfo(basePlugins).GetFiles("*.*", SearchOption.TopDirectoryOnly))
            {
                if (fi.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                    fi.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    try { pluginAssemblyList.Add(Assembly.LoadFile(fi.FullName)); }
                    catch (Exception ex) { Console.WriteLine($"Error loading {fi.FullName}: {ex.Message}"); }
                }
            }
        }

        // 2. plugins/ in the user config directory
        var configPlugins = Path.Combine(GlobalSettings.Settings.GetConfigFileDir(), "plugins");
        if (Directory.Exists(configPlugins))
        {
            foreach (var fi in new DirectoryInfo(configPlugins).GetFiles("*.*", SearchOption.TopDirectoryOnly))
            {
                if (fi.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) ||
                    fi.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    try { pluginAssemblyList.Add(Assembly.LoadFile(fi.FullName)); }
                    catch (Exception ex) { Console.WriteLine($"Error loading {fi.FullName}: {ex.Message}"); }
                }
            }
        }

        return pluginAssemblyList;
    }

    private static List<IUtilityPlugin5> GetPlugins(List<Assembly> assemblies)
    {
        var availableTypes = new List<Type>();
        foreach (var asm in assemblies)
        {
            try
            {
                availableTypes.AddRange(asm.GetExportedTypes());
                Console.WriteLine("Loaded plugin dll: " + asm);
            }
            catch (Exception ex) { Console.WriteLine("Error loading plugin dll: " + ex.Message); }
        }

        var pluginTypes = availableTypes.FindAll(t => t.GetInterfaces().Contains(typeof(IUtilityPlugin5)));
        var result = new List<IUtilityPlugin5>();
        foreach (var t in pluginTypes)
        {
            try
            {
                if (Activator.CreateInstance(t) is IUtilityPlugin5 p)
                    result.Add(p);
            }
            catch { }
        }
        return result;
    }

    /// <summary>
    /// Where an extension folder lives: beside the executable, which is where the Windows
    /// application keeps extenders, ppacks, unitops and plugins, and where the engine looks first.
    /// The folder one level up is kept as a second place to look, as the engine does.
    /// </summary>
    private static string GetExtensionDirectory(string name)
    {
        var exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;

        var candidates = new[]
        {
            Path.Combine(exeDir, name),
            Path.Combine(Directory.GetParent(exeDir)?.FullName ?? exeDir, name),
            Path.Combine(GlobalSettings.Settings.GetConfigFileDir(), name)
        };

        return candidates.FirstOrDefault(Directory.Exists) ?? candidates[0];
    }

    /// <summary>
    /// Where the extensions are read from. DWSIM_EXTENDERS_DIR points it somewhere else, which is
    /// how an extension built for the Windows edition can be tried here without being copied over.
    /// </summary>
    private static string GetExtendersDirectory()
    {
        var overridden = Environment.GetEnvironmentVariable("DWSIM_EXTENDERS_DIR");
        if (!string.IsNullOrEmpty(overridden)) return overridden;

        return GetExtensionDirectory("extenders");
    }

    private List<Assembly> LoadExtenderDLLs()
    {
        var extenderDlls = new List<Assembly>();

        var dir = GetExtendersDirectory();
        Console.WriteLine($"Loading extensions from {dir}");

        if (Directory.Exists(dir))
        {
            foreach (var fi in new DirectoryInfo(dir).GetFiles("*Extensions*.dll"))
            {
                try { extenderDlls.Add(Assembly.LoadFrom(fi.FullName)); }
                catch (Exception ex) { Console.WriteLine($"Error loading extender {fi.FullName}: {ex.Message}"); }
            }
        }
        return extenderDlls;
    }

    private static List<IExtenderCollection> GetExtenders(List<Assembly> assemblies)
    {
        var availableTypes = new List<Type>();
        foreach (var asm in assemblies)
        {
            try
            {
                availableTypes.AddRange(asm.GetExportedTypes());
                Console.WriteLine("Loaded extension dll: " + asm);
            }
            catch (Exception ex) { Console.WriteLine("Error loading extension dll: " + ex.Message); }
        }

        var extTypes = availableTypes.FindAll(t => t.GetInterfaces().Contains(typeof(IExtenderCollection)));
        var result = new List<IExtenderCollection>();
        foreach (var t in extTypes)
        {
            try
            {
                if (Activator.CreateInstance(t) is IExtenderCollection ec)
                    result.Add(ec);
            }
            catch { }
        }
        return result;
    }

    private void LoadExtenders()
    {
        List<IExtenderCollection> extList;
        try { extList = GetExtenders(LoadExtenderDLLs()); }
        catch { return; }

        foreach (var extender in extList)
        {
            Extenders.Add(extender);

            // only an initialization script runs on its own; everything else becomes a menu item
            // on the simulation window, which is where the menus and the active flowsheet are
            if (extender.Level == Interfaces.Enums.ExtenderLevel.MainWindow &&
                extender.Category == Interfaces.Enums.ExtenderCategory.InitializationScript)
            {
                foreach (var item in extender.Collection)
                {
                    try
                    {
                        if (item is IExtender6 ext6) ext6.SetFlowsheetGUI(this);
                        item.SetMainWindow(this);
                        item.Run();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error running extension {extender.DisplayText}: {ex}");
                    }
                }
            }

        }


    }



    // -------------------------------------------------------------------------
    // Helper types
    // -------------------------------------------------------------------------

    private sealed class SampleItem
    {
        public string DisplayName { get; }
        public string FilePath { get; }
        public SampleItem(string displayName, string filePath)
        {
            DisplayName = displayName;
            FilePath = filePath;
        }
        public override string ToString() => DisplayName;
    }
}
