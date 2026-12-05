using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using DWSIM.UI.Shared.Avalonia;
using S = DWSIM.GlobalSettings.Settings;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia;

/// <summary>
/// The general settings of the application, grouped as the Windows settings form groups them:
/// the solver, the flowsheet, the compound datasets, the backups, Python and the rest, plus what
/// this interface has of its own.
/// </summary>
public partial class PreferencesWindow : Window
{


    private static readonly string[] FontSizes =
        { "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16" };

    /// <summary>
    /// The systems of units a new simulation can start in. They are the ones the engine adds to
    /// every flowsheet, plus whatever the user has defined.
    /// </summary>
    private static readonly string[] UnitSystems =
        { "SI", "SI (Engineering)", "CGS", "ENG", "C1", "C2", "C3", "C4", "C5" };

    // solver
    private NumericUpDown _timeout = null!;
    private CheckBox _parallel = null!;
    private NumericUpDown _threads = null!;
    private CheckBox _simd = null!;
    private CheckBox _breakOnException = null!;
    private CheckBox _inspector = null!;
    private CheckBox _clearInspector = null!;

    // flowsheet
    private ComboBox _unitSystem = null!;
    private CheckBox _antiAlias = null!;
    private CheckBox _editOnSelect = null!;
    private CheckBox _solverOnEdit = null!;
    private CheckBox _fixedInputSize = null!;
    private ComboBox _editorFontSize = null!;
    private ComboBox _reportFontSize = null!;
    private CheckBox _undoRedoRecalc = null!;

    // compounds
    private ListBox _datasets = null!;
    private ListBox _interactions = null!;
    private CheckBox _replaceComps = null!;

    // backups
    private TextBox _configDir = null!;
    private CheckBox _enableBackup = null!;
    private NumericUpDown _backupInterval = null!;
    private TextBox _backupFolder = null!;

    // python
    private TextBox _pythonPath = null!;
    private TextBox _solidCraftPath = null!;
    private CheckBox _scLabels = null!, _scFlow = null!, _scInsulation = null!, _scPlatforms = null!, _scInstruments = null!, _scReplay = null!, _scRender = null!;
    private NumericUpDown _scRackHeight = null!, _scItemGap = null!;
    private ComboBox _ccStandard = null!;
    private TextBox _ccOwner = null!;
    private NumericUpDown _ccClearance = null!;
    private static readonly string[] DrawingStandards = { "ISO", "ASME", "Petrobras" };

    // other
    private CheckBox _checkUpdates = null!;
    private CheckBox _autoUpdates = null!;
    private CheckBox _hideSolidPhaseCO = null!;
    private CheckBox _loadExtensions = null!;
    private NumericUpDown _debugLevel = null!;

    // interface
    private NumericUpDown _scaling = null!;
    private ComboBox _theme = null!;
    private ComboBox _culture = null!;
    private readonly List<string> _languageCodes = new();

    public PreferencesWindow()
    {
        InitializeComponent();
        IconHelper.ApplyWindowIcon(this);

        Tabs.Items.Add(Tab("Solver", BuildSolver()));
        Tabs.Items.Add(Tab("Flowsheet", BuildFlowsheet()));
        Tabs.Items.Add(Tab("User Compounds", BuildCompounds()));
        Tabs.Items.Add(Tab("Backups", BuildBackups()));
        Tabs.Items.Add(Tab("Python", BuildPython()));
        Tabs.Items.Add(Tab("Other", BuildOther()));
        Tabs.Items.Add(Tab("Interface", BuildInterface()));

        BtnOK.Click += OnOK;
        BtnCancel.Click += (_, _) => Close();
    }

    private static TabItem Tab(string header, Control content)
    {
        return new TabItem
        {
            Header = header,
            Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = content
            }
        };
    }

    private static AvaloniaEditorPanel Page()
    {
        return new AvaloniaEditorPanel { Margin = new Thickness(14, 10) };
    }

    // -------------------------------------------------------------------------
    // Solver
    // -------------------------------------------------------------------------

    private Control BuildSolver()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Solution Inspector");

        _inspector = page.CreateAndAddCheckBoxRow("Enable Inspector Reports", S.InspectorEnabled, null);
        page.CreateAndAddDescriptionRow(
            L10n.T("Enabling Inspector Reports will create model description and performance reports on-the-fly as the calculations are requested by the flowsheet solver. Use the Solution Inspector tool to view these reports."));

        _clearInspector = page.CreateAndAddCheckBoxRow(
            "Clear Previous Reports on new Flowsheet Calculation Request",
            S.ClearInspectorHistoryOnNewCalculationRequest, null);
        page.CreateAndAddDescriptionRow(
            L10n.T("This will erase all previously stored reports when a new flowsheet calculation request is made."));

        page.CreateAndAddLabelRow("Solver Options");

        _timeout = page.CreateAndAddNumericEditorRow("Solver Timeout (seconds)",
            S.SolverTimeoutSeconds, 10, 86400, 0, null);
        page.CreateAndAddDescriptionRow("The solver's maximum calculation (waiting) time.");

        _parallel = page.CreateAndAddCheckBoxRow("Enable CPU Parallel Processing",
            S.EnableParallelProcessing, null);
        page.CreateAndAddDescriptionRow(
            L10n.T("Enables utilization of all CPU cores during flowsheet calculations. The Inspector is turned off while this is on."));

        _threads = page.CreateAndAddNumericEditorRow("Max Parallel Threads",
            S.MaxDegreeOfParallelism > 0 ? S.MaxDegreeOfParallelism : Environment.ProcessorCount,
            1, 256, 0, null);

        _simd = page.CreateAndAddCheckBoxRow("Enable SIMD Extensions", S.UseSIMDExtensions, null);
        page.CreateAndAddDescriptionRow(
            "Enables utilization of special CPU instructions for accelerated math calculations.");

        _breakOnException = page.CreateAndAddCheckBoxRow("Break on Exception",
            S.SolverBreakOnException, null);
        page.CreateAndAddDescriptionRow(
            L10n.T("If activated, the solver will not calculate the rest of the flowsheet when an error occurs during the calculation of an intermediate block."));

        // the two cannot be on at the same time, as in the Windows form
        _inspector.IsCheckedChanged += (_, _) =>
        {
            if (_inspector.IsChecked == true) _parallel.IsChecked = false;
        };
        _parallel.IsCheckedChanged += (_, _) =>
        {
            if (_parallel.IsChecked == true) _inspector.IsChecked = false;
        };

        return page;
    }

    // -------------------------------------------------------------------------
    // Flowsheet
    // -------------------------------------------------------------------------

    private Control BuildFlowsheet()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Systems of Units");

        var systems = UnitSystems.ToList();
        var current = Math.Max(0, systems.IndexOf(S.PreferredSystemOfUnits ?? "SI"));

        _unitSystem = page.CreateAndAddDropDownRow("Default System of Units", systems, current, null);
        page.CreateAndAddDescriptionRow("The system of units a new simulation starts in.");

        page.CreateAndAddLabelRow("Renderer");

        _antiAlias = page.CreateAndAddCheckBoxRow("Enable Anti-Aliasing", S.DrawingAntiAlias, null);
        page.CreateAndAddDescriptionRow("Sets anti-aliasing (edge smoothing) for the flowsheet.");

        page.CreateAndAddLabelRow("Flowsheet Object Editors");

        _editOnSelect = page.CreateAndAddCheckBoxRow("View/Open Object Editor After Selection",
            S.EditOnSelect, null);
        page.CreateAndAddDescriptionRow("Opens the object editor after selection on the flowsheet.");

        _solverOnEdit = page.CreateAndAddCheckBoxRow("Call Solver on Editor Property Update",
            S.CallSolverOnEditorPropertyChanged, null);
        page.CreateAndAddDescriptionRow(
            "Requests a flowsheet calculation after an object property is changed on the editor.");

        _fixedInputSize = page.CreateAndAddCheckBoxRow("Fix Size of Input Controls",
            S.EditorTextBoxFixedSize, null);

        var sizes = FontSizes.ToList();

        _editorFontSize = page.CreateAndAddDropDownRow("Font Size (Editor Labels/Descriptions)",
            sizes, Math.Max(0, sizes.IndexOf(S.EditorFontSize > 0 ? S.EditorFontSize.ToString() : "10")), null);

        _reportFontSize = page.CreateAndAddDropDownRow("Font Size (Text Reports)",
            sizes, Math.Max(0, sizes.IndexOf(S.ResultsReportFontSize.ToString())), null);

        page.CreateAndAddLabelRow("Undo/Redo");

        _undoRedoRecalc = page.CreateAndAddCheckBoxRow("Recalculate the Flowsheet after Undo/Redo",
            S.UndoRedoRecalculateFlowsheet, null);

        return page;
    }

    // -------------------------------------------------------------------------
    // User compounds
    // -------------------------------------------------------------------------

    private Control BuildCompounds()
    {
        var page = Page();

        page.CreateAndAddLabelRow("User Compound Datasets");
        page.CreateAndAddDescriptionRow(
            L10n.T("Compound datasets are read when the application starts. XML datasets and single compound JSON files are both accepted."));

        _datasets = new ListBox { Height = 150, FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(11) };
        foreach (var db in S.UserDatabases) _datasets.Items.Add(db);
        page.CreateAndAddControlRow(_datasets);

        page.CreateAndAddTwoButtonsRow("Add Dataset...", null, "Remove Selected", null,
            async (btn, e) => await AddAsync(false), (btn, e) => Remove(false));

        _replaceComps = page.CreateAndAddCheckBoxRow(
            "Replace Compounds with the Same Name", S.ReplaceComps, null);
        page.CreateAndAddDescriptionRow(
            "When on, a user compound replaces the one already loaded under the same name.");

        page.CreateAndAddLabelRow("User Interaction Parameter Datasets");

        _interactions = new ListBox { Height = 150, FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(11) };
        foreach (var db in S.UserInteractionsDatabases) _interactions.Items.Add(db);
        page.CreateAndAddControlRow(_interactions);

        page.CreateAndAddTwoButtonsRow("Add Dataset...", null, "Remove Selected", null,
            async (btn, e) => await AddAsync(true), (btn, e) => Remove(true));

        return page;
    }

    private async System.Threading.Tasks.Task AddAsync(bool interactions)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;

        var types = interactions
            ? new[] { new FilePickerFileType("Interaction Parameter Files") { Patterns = new[] { "*.xml" } } }
            : new[] { new FilePickerFileType("Compound Datasets") { Patterns = new[] { "*.xml", "*.json" } } };

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select File",
            AllowMultiple = false,
            FileTypeFilter = types
        });

        var path = files?.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        if (interactions)
        {
            if (S.UserInteractionsDatabases.Contains(path)) return;
            S.UserInteractionsDatabases.Add(path);
            _interactions.Items.Add(path);
        }
        else
        {
            if (S.UserDatabases.Contains(path)) return;
            S.UserDatabases.Add(path);
            _datasets.Items.Add(path);
        }
    }

    private void Remove(bool interactions)
    {
        var list = interactions ? _interactions : _datasets;
        if (list.SelectedItem is not string path) return;

        if (interactions) S.UserInteractionsDatabases.Remove(path);
        else S.UserDatabases.Remove(path);

        list.Items.Remove(path);
    }

    // -------------------------------------------------------------------------
    // Backups
    // -------------------------------------------------------------------------

    private Control BuildBackups()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Configuration Directory");

        _configDir = page.CreateAndAddStringEditorRow("Directory", S.GetConfigFileDir(), null);
        _configDir.IsReadOnly = true;

        page.CreateAndAddButtonRow("Open Configuration Directory", null, (btn, e) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = S.GetConfigFileDir(),
                    UseShellExecute = true
                });
            }
            catch (Exception) { }
        });

        page.CreateAndAddLabelRow("Backup Copies");

        _enableBackup = page.CreateAndAddCheckBoxRow("Enable Backup Copies", S.EnableBackupCopies, null);

        _backupInterval = page.CreateAndAddNumericEditorRow("Backup Interval (minutes)",
            S.BackupInterval, 1, 120, 0, null);

        _backupFolder = page.CreateAndAddStringEditorRow("Backup Folder", BackupFolder(), null);
        _backupFolder.IsReadOnly = true;

        page.CreateAndAddButtonRow("Browse for the Backup Folder...", null,
            async (btn, e) => await BrowseBackupAsync());

        page.CreateAndAddButtonRow("Purge Backup Folder", null, (btn, e) => PurgeBackupFolder());

        page.CreateAndAddDescriptionRow(
            L10n.T("Backup copies are written while a simulation is open. Purging deletes every file in the folder above."));

        return page;
    }

    /// <summary>The folder the backups go to: what the user picked, or the default one.</summary>
    private static string BackupFolder()
    {
        if (!string.IsNullOrEmpty(S.BackupFolder)) return S.BackupFolder;

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "DWSIM Application Data", "Backup");
    }

    private async System.Threading.Tasks.Task BrowseBackupAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Backup Folder",
            AllowMultiple = false
        });

        var path = folders?.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        S.BackupFolder = path;
        _backupFolder.Text = path;
    }

    private void PurgeBackupFolder()
    {
        try
        {
            var folder = BackupFolder();
            if (!Directory.Exists(folder)) return;

            foreach (var file in Directory.GetFiles(folder))
            {
                try { File.Delete(file); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }

    // -------------------------------------------------------------------------
    // Python
    // -------------------------------------------------------------------------

    private Control BuildPython()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Python.NET Interpreter Settings");
        page.CreateAndAddDescriptionRow(
            L10n.T("Set the path of the Python 3.x dynamic library to enable integration with DWSIM. Restart DWSIM for the change to take effect."));

        _pythonPath = page.CreateAndAddStringEditorRow("Python Library Path", S.PythonPath ?? "", null);

        page.CreateAndAddButtonRow("Browse for the Python Library...", null,
            async (btn, e) => await BrowsePythonAsync());

        page.CreateAndAddButtonRow("Get WinPython", null, (btn, e) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://winpython.github.io/",
                    UseShellExecute = true
                });
            }
            catch (Exception) { }
        });

        return page;
    }

    private async System.Threading.Tasks.Task BrowsePythonAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Python Library",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Python Libraries") { Patterns = new[] { "*.dll", "*.so", "*.dylib" } },
                FilePickerFileTypes.All
            }
        });

        var path = files?.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) _pythonPath.Text = path;
    }

    // -------------------------------------------------------------------------
    // Other
    // -------------------------------------------------------------------------

    private Control BuildOther()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Updates");

        _checkUpdates = page.CreateAndAddCheckBoxRow("Check for Updates", S.CheckForUpdates, null);
        _autoUpdates = page.CreateAndAddCheckBoxRow("Offer to Download and Install New Versions", S.AutomaticUpdates, null);

        page.CreateAndAddLabelRow("CAPE-OPEN");

        _hideSolidPhaseCO = page.CreateAndAddCheckBoxRow("Hide the Solid Phase from CAPE-OPEN Components",
            S.HideSolidPhaseFromCAPEOPENComponents, null);

        page.CreateAndAddLabelRow("Extensions");

        _loadExtensions = page.CreateAndAddCheckBoxRow("Load Extensions and Plugins at Startup",
            S.LoadExtensionsAndPlugins, null);
        page.CreateAndAddDescriptionRow("Takes effect the next time the application starts.");

        page.CreateAndAddLabelRow("SolidCraft (3D Plant Model)");

        _solidCraftPath = page.CreateAndAddStringEditorRow("SolidCraft Folder", S.SolidCraftPath ?? "", null);
        page.CreateAndAddButtonRow("Browse for the SolidCraft Folder...", null,
            async (btn, e) => await BrowseSolidCraftAsync());
        page.CreateAndAddDescriptionRow(
            L10n.T("The folder that holds solidcraft-cli, for Tools > Export 3D Plant Model. Leave it empty to look in the usual install folders and on the PATH."));

        // what the export draws, kept as one JSON text (the extension's ExportOptions)
        var sc = ReadSolidCraftOptions();
        _scLabels = page.CreateAndAddCheckBoxRow("3D labels with tags and operating conditions", sc.Value<bool?>("Labels") ?? true, null);
        _scFlow = page.CreateAndAddCheckBoxRow("Flow animation", sc.Value<bool?>("FlowAnimation") ?? true, null);
        _scInsulation = page.CreateAndAddCheckBoxRow("Insulation on hot and cold lines", sc.Value<bool?>("Insulation") ?? true, null);
        _scPlatforms = page.CreateAndAddCheckBoxRow("Platforms and ladders on tall columns and vessels", sc.Value<bool?>("Platforms") ?? true, null);
        _scInstruments = page.CreateAndAddCheckBoxRow("Transmitters and indicators", sc.Value<bool?>("Instruments") ?? true, null);
        _scReplay = page.CreateAndAddCheckBoxRow("Replay the last dynamic run on gauges", sc.Value<bool?>("DynamicReplay") ?? true, null);
        _scRender = page.CreateAndAddCheckBoxRow("Photorealistic rendering (GPU path tracing)", sc.Value<bool?>("Render") ?? true, null);
        _scRackHeight = page.CreateAndAddNumericEditorRow("Pipe rack height (m)", sc.Value<double?>("RackHeight") ?? 6, 2.5, 30, 1, null);
        _scItemGap = page.CreateAndAddNumericEditorRow("Smallest gap between items (m)", sc.Value<double?>("ItemGap") ?? 2, 0.5, 20, 1, null);

        page.CreateAndAddLabelRow("CADCraft (Process Flow Diagram)");
        var standard = Array.FindIndex(DrawingStandards, s => string.Equals(s, sc.Value<string>("DrawingStandard"), StringComparison.OrdinalIgnoreCase));
        _ccStandard = page.CreateAndAddDropDownRow("Drawing standard",
            new List<string> { "ISO (ISO 7200 title block, A sheets)", "ASME (Y14.1 title block, ANSI sheets)", "Petrobras (N-381 legend, A sheets)" }, Math.Max(0, standard), null);
        _ccOwner = page.CreateAndAddStringEditorRow("Company in the title block", sc.Value<string>("DrawingOwner") ?? "", null);
        _ccClearance = page.CreateAndAddNumericEditorRow("Line clearance on the PFD and P&ID (mm)", sc.Value<double?>("LineClearance") ?? 4, 1, 15, 1, null);
        page.CreateAndAddDescriptionRow(
            L10n.T("Tools > Export Process Flow Diagram draws the flowsheet in CADCraft (installed separately, with SolidCraft in the ArtCraft suite) and saves it as DXF, DWG, PDF and PNG."));

        page.CreateAndAddLabelRow("Debug Mode");

        _debugLevel = page.CreateAndAddNumericEditorRow("Debug Level (0 = off)", S.DebugLevel, 0, 3, 0, null);

        return page;
    }

    /// <summary>The 3D export options saved in the settings; settings the extension adds later are kept as they are.</summary>
    private static Newtonsoft.Json.Linq.JObject ReadSolidCraftOptions()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(S.SolidCraftOptions))
                return Newtonsoft.Json.Linq.JObject.Parse(S.SolidCraftOptions);
        }
        catch (Exception) { }
        return new Newtonsoft.Json.Linq.JObject();
    }

    private async System.Threading.Tasks.Task BrowseSolidCraftAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage == null) return;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the SolidCraft Folder",
            AllowMultiple = false
        });

        var path = folders?.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) _solidCraftPath.Text = path;
    }

    // -------------------------------------------------------------------------
    // Interface
    // -------------------------------------------------------------------------

    private Control BuildInterface()
    {
        var page = Page();

        page.CreateAndAddLabelRow("Scaling");

        _scaling = page.CreateAndAddNumericEditorRow("Scaling Factor",
            S.UIScalingFactor > 0 ? S.UIScalingFactor : 1.0, 0.2, 3.0, 2, null);
        _scaling.Increment = 0.05m;
        page.CreateAndAddDescriptionRow(
            L10n.T("Scales the whole interface - fonts, controls and menu icons. For example, 1.25 makes everything 25% larger. Takes effect the next time the application starts."));

        page.CreateAndAddLabelRow("Appearance");

        var themes = new List<string> { L10n.Key("Theme/Light", "Light"), L10n.Key("Theme/Dark", "Dark"), L10n.Key("Theme/SystemDefault", "System default") };

        var currentTheme = 2;
        var variant = global::Avalonia.Application.Current?.RequestedThemeVariant;
        if (variant == ThemeVariant.Light) currentTheme = 0;
        else if (variant == ThemeVariant.Dark) currentTheme = 1;

        _theme = page.CreateAndAddDropDownRow("Theme", themes, currentTheme, null);
        page.CreateAndAddDescriptionRow("The theme is applied as soon as the settings are accepted.");

        // the language of the system (an empty code), then English and the languages that have a
        // catalog, each in its own name
        _languageCodes.Clear();
        _languageCodes.Add("");
        _languageCodes.AddRange(L10n.AvailableLanguages());
        var current = S.UILanguageFollowsSystem ? "" : L10n.Normalize(string.IsNullOrWhiteSpace(S.UILanguage) ? L10n.SourceLanguage : S.UILanguage);
        if (current == L10n.PseudoLanguage && !_languageCodes.Contains(current)) _languageCodes.Add(current);
        // the drop-down is wide enough for the longest name, such as the system language with its notice
        var names = _languageCodes.Select(LanguageName).ToList();
        var widest = names.Max(n => new global::Avalonia.Media.TextFormatting.TextLayout(n, new global::Avalonia.Media.Typeface(FontFamily), FontSize, null).Width);
        _culture = page.CreateAndAddDropDownRow("Language", names, Math.Max(0, _languageCodes.IndexOf(current)), null,
            (int)Math.Max(160, Math.Ceiling(widest) + 48));
        UiTranslator.SetNoTranslate(_culture, true);
        page.CreateAndAddDescriptionRow("DWSIM shows the new language after it restarts.");

        return page;
    }

    // -------------------------------------------------------------------------
    // Accept
    // -------------------------------------------------------------------------

    /// <summary>The name of a language in that language: "English", "Português (Brasil)", with the machine translation notice.</summary>
    private static string LanguageName(string code) =>
        code == "" ? L10n.T("System language: {0}", L10n.LanguageName(L10n.SystemLanguage())) : L10n.LanguageName(code);

    private async void OnOK(object? sender, RoutedEventArgs e)
    {
        // solver
        S.InspectorEnabled = _inspector.IsChecked.GetValueOrDefault();
        S.ClearInspectorHistoryOnNewCalculationRequest = _clearInspector.IsChecked.GetValueOrDefault();
        S.SolverTimeoutSeconds = (int)(_timeout.Value ?? 3600);
        S.EnableParallelProcessing = _parallel.IsChecked.GetValueOrDefault();
        S.MaxDegreeOfParallelism = (int)(_threads.Value ?? Environment.ProcessorCount);
        S.UseSIMDExtensions = _simd.IsChecked.GetValueOrDefault();
        S.SolverBreakOnException = _breakOnException.IsChecked.GetValueOrDefault();

        // flowsheet
        if (_unitSystem.SelectedItem is string units) S.PreferredSystemOfUnits = units;
        S.DrawingAntiAlias = _antiAlias.IsChecked.GetValueOrDefault();
        S.EditOnSelect = _editOnSelect.IsChecked.GetValueOrDefault();
        S.CallSolverOnEditorPropertyChanged = _solverOnEdit.IsChecked.GetValueOrDefault();
        S.EditorTextBoxFixedSize = _fixedInputSize.IsChecked.GetValueOrDefault();

        if (_editorFontSize.SelectedItem is string editorSize && int.TryParse(editorSize, out var editorValue))
            S.EditorFontSize = editorValue;
        if (_reportFontSize.SelectedItem is string reportSize && int.TryParse(reportSize, out var reportValue))
            S.ResultsReportFontSize = reportValue;

        S.UndoRedoRecalculateFlowsheet = _undoRedoRecalc.IsChecked.GetValueOrDefault();

        // compounds
        S.ReplaceComps = _replaceComps.IsChecked.GetValueOrDefault();

        // backups
        S.EnableBackupCopies = _enableBackup.IsChecked.GetValueOrDefault();
        S.BackupInterval = (int)(_backupInterval.Value ?? 5);

        // python
        S.PythonPath = _pythonPath.Text ?? "";

        // SolidCraft
        S.SolidCraftPath = _solidCraftPath.Text ?? "";
        var options = ReadSolidCraftOptions();
        options["Labels"] = _scLabels.IsChecked.GetValueOrDefault();
        options["FlowAnimation"] = _scFlow.IsChecked.GetValueOrDefault();
        options["Insulation"] = _scInsulation.IsChecked.GetValueOrDefault();
        options["Platforms"] = _scPlatforms.IsChecked.GetValueOrDefault();
        options["Instruments"] = _scInstruments.IsChecked.GetValueOrDefault();
        options["DynamicReplay"] = _scReplay.IsChecked.GetValueOrDefault();
        options["Render"] = _scRender.IsChecked.GetValueOrDefault();
        options["RackHeight"] = (double)(_scRackHeight.Value ?? 6);
        options["ItemGap"] = (double)(_scItemGap.Value ?? 2);
        options["DrawingStandard"] = DrawingStandards[Math.Max(0, _ccStandard.SelectedIndex)];
        options["DrawingOwner"] = _ccOwner.Text ?? "";
        options["LineClearance"] = (double)(_ccClearance.Value ?? 4);
        S.SolidCraftOptions = options.ToString(Newtonsoft.Json.Formatting.None);

        // other
        S.CheckForUpdates = _checkUpdates.IsChecked.GetValueOrDefault();
        S.AutomaticUpdates = _autoUpdates.IsChecked.GetValueOrDefault();
        S.HideSolidPhaseFromCAPEOPENComponents = _hideSolidPhaseCO.IsChecked.GetValueOrDefault();
        S.LoadExtensionsAndPlugins = _loadExtensions.IsChecked.GetValueOrDefault();
        S.DebugLevel = (int)(_debugLevel.Value ?? 0);

        // interface
        S.UIScalingFactor = (double)(_scaling.Value ?? 1.0m);

        ApplyTheme();

        var languageChanged = false;
        if (_culture.SelectedIndex >= 0 && _culture.SelectedIndex < _languageCodes.Count)
        {
            var code = _languageCodes[_culture.SelectedIndex];
            var language = code == "" ? L10n.SystemLanguage() : code;
            languageChanged = language != L10n.Language;
            S.UILanguageFollowsSystem = code == "";
            S.UILanguage = language;
        }

        try { S.SaveSettings("dwsim_newui.ini"); }
        catch (Exception) { }

        // the interface takes its language when the program starts
        if (languageChanged && await AskRestartAsync())
        {
            Close();
            global::Avalonia.Threading.Dispatcher.UIThread.Post(App.RequestRestart);
            return;
        }

        Close();
    }

    private async System.Threading.Tasks.Task<bool> AskRestartAsync()
    {
        var restart = false;
        var dlg = new Window
        {
            Title = L10n.T("Language"),
            SizeToContent = SizeToContent.WidthAndHeight,
            MaxWidth = 460,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = IconHelper.GetWindowIcon()
        };
        var later = new Button { Content = L10n.T("Later"), MinWidth = 80, IsCancel = true };
        later.Classes.Add("dialog");
        later.Click += (_, _) => dlg.Close();
        var now = new Button { Content = L10n.T("Restart Now"), MinWidth = 80, IsDefault = true };
        now.Classes.Add("dialog");
        now.Click += (_, _) => { restart = true; dlg.Close(); };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(16, 16, 16, 12),
            Children = { later, now }
        };
        var body = new DockPanel();
        DockPanel.SetDock(buttons, global::Avalonia.Controls.Dock.Bottom);
        body.Children.Add(buttons);
        body.Children.Add(new TextBlock
        {
            Text = L10n.T("DWSIM shows the new language after it restarts. Open simulations are closed first, and DWSIM asks before it discards unsaved changes. Restart now?"),
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            FontSize = UiScale.Font(13),
            Margin = new Thickness(20, 20, 20, 0)
        });
        dlg.Content = body;
        await dlg.ShowDialog(this);
        return restart;
    }

    private void ApplyTheme()
    {
        var app = global::Avalonia.Application.Current;
        if (app == null) return;

        switch (_theme.SelectedIndex)
        {
            case 0:
                app.RequestedThemeVariant = ThemeVariant.Light;
                S.DarkMode = false;
                break;
            case 1:
                app.RequestedThemeVariant = ThemeVariant.Dark;
                S.DarkMode = true;
                break;
            default:
                app.RequestedThemeVariant = ThemeVariant.Default;
                break;
        }
    }

}
