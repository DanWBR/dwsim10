using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DWSIM.Interfaces;
using R = DWSIM.Reports;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia
{
    /// <summary>
    /// The report window: the reports of the simulation on the left (document settings and
    /// sections) and the pages of the current one on the right. The work is done by
    /// <see cref="R.ReportEditor"/>, which the classic window uses too.
    /// </summary>
    public sealed class ReportWindow : Window
    {
        private readonly IFlowsheet _flowsheet;
        private readonly R.ReportEditor _editor;
        private R.ReportSectionSchema _schema = new();
        private bool _loading;
        private int _page;
        private Bitmap _bitmap;

        private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly DispatcherTimer _resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly DispatcherTimer _deleteTimer = new() { Interval = TimeSpan.FromSeconds(3) };

        // ----- reports
        private readonly ComboBox _report = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly Button _delete = new() { Content = "Delete" };

        // ----- document
        private readonly TextBox _name = new(), _title = new(), _subtitle = new();
        private readonly TextBox _company = new(), _project = new(), _docNumber = new(), _revision = new(), _author = new(), _footerNote = new();
        private readonly TextBox _accent = new() { Width = 110, Watermark = "#RRGGBB" };
        private readonly Border _accentSwatch = new() { Width = 28, Height = 22, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center };
        private readonly ComboBox _pageSize = new() { ItemsSource = new[] { "A4", L10n.T("Letter") }, HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _orientation = new() { ItemsSource = new[] { L10n.T("Portrait"), L10n.T("Landscape") }, HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _units = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _font = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _numberFormat = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _fractionFormat = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ComboBox _language = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        private const string DefaultFont = "Default (Calibri)";
        private const double TopRowHeight = 36;
        private readonly CheckBox _cover = new() { Content = "Cover page" };
        private readonly CheckBox _contents = new() { Content = "Table of contents" };
        private readonly TextBlock _logoState = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _clearLogo = new() { Content = "Remove" };

        // ----- sections
        private readonly ListBox _sections = new() { Height = 150 };
        private readonly Button _add = new() { Content = "Add...", HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly Button _remove = new() { Content = "Remove", HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly Button _up = new() { Content = "Move Up", HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly Button _down = new() { Content = "Move Down", HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TabControl _sectionTabs = new();
        private readonly CheckBox _enabled = new() { Content = "Include this section" };
        private readonly TextBox _heading = new();
        private readonly ComboBox _sectionOrientation = new() { ItemsSource = new[] { L10n.T("Same as the report"), L10n.T("Portrait"), L10n.T("Landscape") }, HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly CheckBox _pageBreak = new() { Content = "Start on a new page" };
        private readonly StackPanel _options = new() { Spacing = 6 };
        private readonly StackPanel _objects = new() { Spacing = 1 };
        private readonly StackPanel _properties = new() { Spacing = 1 };
        private readonly TextBlock _objectsHint = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _propertiesHint = new() { TextWrapping = TextWrapping.Wrap };
        private readonly StackPanel _objectButtons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        private readonly StackPanel _propertyButtons = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
        private readonly TextBox _objectSearch = new() { Watermark = "Search" };
        private readonly TextBox _propertySearch = new() { Watermark = "Search" };

        // ----- preview
        private readonly Button _prev = new() { Content = "<", MinWidth = 40 };
        private readonly Button _next = new() { Content = ">", MinWidth = 40 };
        private readonly TextBlock _pageLabel = new() { Text = "Page 0 of 0", VerticalAlignment = VerticalAlignment.Center };
        private readonly ComboBox _zoom = new() { ItemsSource = new[] { L10n.T("Fit page"), L10n.T("Fit width"), "50%", "75%", "100%", "150%", "200%" }, MinWidth = 120 };
        private readonly Image _image = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
        private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = new SolidColorBrush(Color.FromRgb(160, 160, 160)) };
        private readonly TextBox _warnings = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 80, IsVisible = false };

        public ReportWindow(IFlowsheet flowsheet, string title)
        {
            _flowsheet = flowsheet;
            _editor = new R.ReportEditor(flowsheet);
            Title = title;
            Width = 1240;
            Height = 760;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            IconHelper.ApplyWindowIcon(this);
            Content = BuildContent();

            _loading = true;
            var units = new List<string> { "Same as the simulation" };
            units.AddRange(_editor.UnitSystems());
            _units.ItemsSource = units;
            var fonts = new List<string> { DefaultFont };
            fonts.AddRange(R.ReportStyle.InstalledFonts());
            _font.ItemsSource = fonts;
            _zoom.SelectedIndex = 0;
            _loading = false;

            Wire();
            FillReports();
            ShowDefinition();

            Opened += (_, _) =>
            {
                // a small screen gets the whole window
                var area = Screens.ScreenFromWindow(this)?.WorkingArea;
                if (area.HasValue)
                {
                    var scale = RenderScaling;
                    Width = Math.Min(Width, area.Value.Width / scale);
                    Height = Math.Min(Height, area.Value.Height / scale - 40);
                }
                RefreshPreview();
            };
            Closing += (_, _) =>
            {
                _previewTimer.Stop();
                _resizeTimer.Stop();
                _deleteTimer.Stop();
                // the reports stay with the simulation, which saves them with its file
                _editor.Save();
                _editor.Dispose();
                _image.Source = null;
                _bitmap?.Dispose();
                _bitmap = null;
            };
        }

        // ------------------------------------------------------------------ layout

        private static Grid Form(params (string label, Control control)[] rows)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(8) };
            for (var i = 0; i < rows.Length; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                if (!string.IsNullOrEmpty(rows[i].label))
                {
                    var label = new TextBlock { Text = rows[i].label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                    Grid.SetRow(label, i);
                    grid.Children.Add(label);
                }
                rows[i].control.Margin = new Thickness(0, 3);
                Grid.SetRow(rows[i].control, i);
                Grid.SetColumn(rows[i].control, 1);
                grid.Children.Add(rows[i].control);
            }
            return grid;
        }

        private static StackPanel Row(params Control[] controls)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var c in controls) c.VerticalAlignment = VerticalAlignment.Center;
            p.Children.AddRange(controls);
            return p;
        }

        private Control BuildContent()
        {
            var root = new Grid { ColumnDefinitions = new ColumnDefinitions("470,6,*") };

            // ----- left
            var btnNew = new Button { Content = "New" };
            var btnDuplicate = new Button { Content = "Duplicate" };
            var btnImport = new Button { Content = "Load Template..." };
            var btnTemplate = new Button { Content = "Save Template..." };
            btnNew.Click += (_, _) => ShowNewMenu(btnNew);
            btnDuplicate.Click += (_, _) => { _editor.Duplicate(); AfterListChange(); };
            btnImport.Click += async (_, _) => await ImportTemplate();
            btnTemplate.Click += async (_, _) => await SaveTemplate();
            _delete.Click += (_, _) => Delete();

            var reportRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = TopRowHeight };
            reportRow.Children.Add(new TextBlock { Text = L10n.T("Report"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            _report.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_report, 1);
            reportRow.Children.Add(_report);
            var buttons = new WrapPanel();
            foreach (var b in new[] { btnNew, btnDuplicate, _delete, btnImport, btnTemplate })
            {
                b.Margin = new Thickness(0, 6, 6, 0);
                buttons.Children.Add(b);
            }
            var top = new StackPanel { Margin = new Thickness(8, 8, 8, 4) };
            top.Children.Add(reportRow);
            top.Children.Add(buttons);

            var btnLogo = new Button { Content = "Choose..." };
            btnLogo.Click += async (_, _) => await ChooseLogo();
            _clearLogo.Click += (_, _) => { _editor.Current.Branding.Logo = null; ShowLogoState(); QueuePreview(); };
            var btnDefaultBranding = new Button { Content = "Use This Branding in New Reports" };
            btnDefaultBranding.Click += (_, _) =>
            {
                try
                {
                    _editor.SaveBrandingAsDefault();
                    ShowWarnings(new[] { "New reports will start with this company, author, logo, colour and footer note." });
                }
                catch (Exception ex) { ShowWarnings(new[] { "The branding could not be saved: " + ex.Message }); }
            };
            var document = new ScrollViewer
            {
                Content = Form(
                    ("Name", _name), ("Title", _title), ("Subtitle", _subtitle), ("Page size", _pageSize), ("Orientation", _orientation),
                    ("", _cover), ("", _contents), ("System of units", _units), ("Number format", _numberFormat), ("Fraction format", _fractionFormat),
                    ("Language", _language),
                    ("Company", _company), ("Project", _project), ("Document number", _docNumber), ("Revision", _revision), ("Author", _author),
                    ("Colour", Row(_accent, _accentSwatch)), ("Font", _font), ("Footer note", _footerNote),
                    ("Logo", Row(btnLogo, _clearLogo, _logoState)), ("", btnDefaultBranding))
            };

            var sectionButtons = new StackPanel { Spacing = 6, Margin = new Thickness(6, 0, 0, 0), Width = 110 };
            sectionButtons.Children.AddRange(new Control[] { _add, _remove, _up, _down });
            var sectionList = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(8, 8, 8, 4) };
            sectionList.Children.Add(_sections);
            Grid.SetColumn(sectionButtons, 1);
            sectionList.Children.Add(sectionButtons);

            var settings = new StackPanel();
            settings.Children.Add(Form(("", _enabled), ("Heading", _heading), ("Orientation", _sectionOrientation), ("", _pageBreak)));
            _options.Margin = new Thickness(8, 0, 8, 8);
            settings.Children.Add(_options);

            var btnObjectsAll = new Button { Content = "Tick All" };
            var btnObjectsNone = new Button { Content = "Clear" };
            btnObjectsAll.Click += (_, _) => { TickAll(_objects, _ => true); ApplyObjects(); };
            btnObjectsNone.Click += (_, _) => { TickAll(_objects, _ => false); ApplyObjects(); };
            _objectButtons.Children.AddRange(new Control[] { btnObjectsAll, btnObjectsNone });
            var btnPropertiesDefault = new Button { Content = "Default" };
            var btnPropertiesNone = new Button { Content = "Clear" };
            btnPropertiesDefault.Click += (_, _) => { TickAll(_properties, c => _schema.DefaultProperties.Contains(c.Id)); ApplyProperties(); };
            btnPropertiesNone.Click += (_, _) => { TickAll(_properties, _ => false); ApplyProperties(); };
            _propertyButtons.Children.AddRange(new Control[] { btnPropertiesDefault, btnPropertiesNone });

            _sectionTabs.Items.Add(new TabItem { Header = "Settings", Content = new ScrollViewer { Content = settings } });
            _sectionTabs.Items.Add(new TabItem { Header = "Objects", Content = Checklist(_objectsHint, _objectButtons, _objectSearch, _objects) });
            _sectionTabs.Items.Add(new TabItem { Header = "Properties", Content = Checklist(_propertiesHint, _propertyButtons, _propertySearch, _properties) });

            var sectionsPage = new DockPanel();
            DockPanel.SetDock(sectionList, global::Avalonia.Controls.Dock.Top);
            sectionsPage.Children.Add(sectionList);
            sectionsPage.Children.Add(_sectionTabs);

            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Document", Content = document });
            tabs.Items.Add(new TabItem { Header = "Sections", Content = sectionsPage });

            var btnRefresh = new Button { Content = "Update Preview" };
            var btnExport = new Button { Content = "Export..." };
            btnRefresh.Click += (_, _) => { _previewTimer.Stop(); RefreshPreview(); };
            btnExport.Click += async (_, _) => await Export();
            var actions = Row(btnRefresh, btnExport);
            actions.Margin = new Thickness(8);

            var left = new DockPanel();
            DockPanel.SetDock(top, global::Avalonia.Controls.Dock.Top);
            DockPanel.SetDock(actions, global::Avalonia.Controls.Dock.Bottom);
            left.Children.Add(top);
            left.Children.Add(actions);
            left.Children.Add(tabs);
            root.Children.Add(left);

            var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
            Grid.SetColumn(splitter, 1);
            root.Children.Add(splitter);

            // ----- right
            var bar = Row(_prev, _pageLabel, _next, new TextBlock { Text = "Zoom", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }, _zoom);
            // the row of the report and the bar of the pages have the same height and the same top margin, so that their centres are on one line
            bar.Height = TopRowHeight;
            bar.Margin = new Thickness(4, 8, 8, 6);
            _scroll.Content = _image;
            var right = new DockPanel();
            DockPanel.SetDock(bar, global::Avalonia.Controls.Dock.Top);
            DockPanel.SetDock(_warnings, global::Avalonia.Controls.Dock.Bottom);
            right.Children.Add(bar);
            right.Children.Add(_warnings);
            right.Children.Add(_scroll);
            Grid.SetColumn(right, 2);
            root.Children.Add(right);
            return root;
        }

        private static Control Checklist(TextBlock hint, Control buttons, TextBox search, StackPanel list)
        {
            var panel = new DockPanel { Margin = new Thickness(8) };
            hint.Margin = new Thickness(0, 0, 0, 6);
            search.Margin = new Thickness(0, 6, 0, 0);
            // the list shows the lines that have the text of the search box, and the buttons act on the lines shown
            search.TextChanged += (_, _) => Filter(list, search.Text);
            DockPanel.SetDock(hint, global::Avalonia.Controls.Dock.Top);
            DockPanel.SetDock(buttons, global::Avalonia.Controls.Dock.Top);
            DockPanel.SetDock(search, global::Avalonia.Controls.Dock.Top);
            panel.Children.Add(hint);
            panel.Children.Add(buttons);
            panel.Children.Add(search);
            panel.Children.Add(new ScrollViewer { Content = list, Margin = new Thickness(0, 6, 0, 0) });
            return panel;
        }

        private void Wire()
        {
            _report.SelectionChanged += (_, _) =>
            {
                if (_loading || _report.SelectedIndex < 0) return;
                _editor.Select(_report.SelectedIndex);
                ShowDefinition();
                QueuePreview();
            };
            _name.TextChanged += (_, _) =>
            {
                if (_loading) return;
                // a name that is empty or that another report has is not taken
                if (_editor.Rename(_name.Text))
                {
                    _name.Background = null;
                    FillReports();
                }
                else _name.Background = new SolidColorBrush(Color.FromRgb(255, 228, 225));
            };
            foreach (var box in new[] { _title, _subtitle, _company, _project, _docNumber, _revision, _author, _accent, _footerNote })
                box.TextChanged += (_, _) => ApplyDocument();
            foreach (var combo in new[] { _pageSize, _orientation, _units, _font, _numberFormat, _fractionFormat, _language })
                combo.SelectionChanged += (_, _) => ApplyDocument();
            _cover.IsCheckedChanged += (_, _) => ApplyDocument();
            _contents.IsCheckedChanged += (_, _) => ApplyDocument();

            _sections.SelectionChanged += (_, _) => { if (!_loading) ShowSection(); };
            _add.Click += (_, _) => ShowAddMenu();
            _remove.Click += (_, _) =>
            {
                var i = _sections.SelectedIndex;
                if (i < 0) return;
                _editor.RemoveSection(i);
                FillSections(i);
                QueuePreview();
            };
            _up.Click += (_, _) => MoveSection(-1);
            _down.Click += (_, _) => MoveSection(1);
            _enabled.IsCheckedChanged += (_, _) => ApplySection();
            _heading.TextChanged += (_, _) => ApplySection();
            _sectionOrientation.SelectionChanged += (_, _) => ApplySection();
            _pageBreak.IsCheckedChanged += (_, _) => ApplySection();

            _prev.Click += (_, _) => { if (_page > 0) { _page--; ShowPage(); } };
            _next.Click += (_, _) => { if (_page < _editor.Pages.Count - 1) { _page++; ShowPage(); } };
            _zoom.SelectionChanged += (_, _) => { if (!_loading) ShowPage(); };
            _scroll.SizeChanged += (_, _) =>
            {
                // the fitted zooms follow the size of the window, once the user stops dragging
                if (_zoom.SelectedIndex > 1) return;
                _resizeTimer.Stop();
                _resizeTimer.Start();
            };
            _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RefreshPreview(); };
            _resizeTimer.Tick += (_, _) => { _resizeTimer.Stop(); ShowPage(); };
            _deleteTimer.Tick += (_, _) => { _deleteTimer.Stop(); _delete.Content = "Delete"; };
        }

        // ------------------------------------------------------------------ reports

        private void FillReports()
        {
            var was = _loading;
            _loading = true;
            _report.ItemsSource = _editor.Definitions.Select(d => d.Name).ToList();
            _report.SelectedIndex = _editor.Definitions.IndexOf(_editor.Current);
            _loading = was;
        }

        private void AfterListChange()
        {
            FillReports();
            ShowDefinition();
            QueuePreview();
        }

        /// <summary>Deletes the current report at the second click, so that one click by mistake does not lose it.</summary>
        private void Delete()
        {
            if (!_deleteTimer.IsEnabled)
            {
                _delete.Content = "Click again to delete";
                _deleteTimer.Start();
                return;
            }
            _deleteTimer.Stop();
            _delete.Content = "Delete";
            _editor.Delete();
            AfterListChange();
        }

        private static readonly FilePickerFileType TemplateType = new("Report template") { Patterns = new[] { "*.dwrpt" } };

        private async Task ImportTemplate()
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Load Report Template", FileTypeFilter = new[] { TemplateType, FilePickerFileTypes.All } });
            var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (path == null) return;
            try
            {
                _editor.Import(path);
                AfterListChange();
            }
            catch (Exception ex) { ShowWarnings(new[] { "The template could not be loaded: " + ex.Message }); }
        }

        /// <summary>The folder of the templates of the user. A template saved there is listed by the New button from then on.</summary>
        private async Task<IStorageFolder> UserTemplateFolder()
        {
            try
            {
                System.IO.Directory.CreateDirectory(R.ReportTemplates.UserFolder);
                return await StorageProvider.TryGetFolderFromPathAsync(R.ReportTemplates.UserFolder);
            }
            catch { return null; }
        }

        private async Task SaveTemplate()
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Report Template", SuggestedFileName = _editor.Current.Name, DefaultExtension = "dwrpt", FileTypeChoices = new[] { TemplateType },
                SuggestedStartLocation = await UserTemplateFolder()
            });
            var path = file?.TryGetLocalPath();
            if (path == null) return;
            try { _editor.ExportTemplate(path); }
            catch (Exception ex) { ShowWarnings(new[] { "The template could not be saved: " + ex.Message }); }
        }

        // ------------------------------------------------------------------ document

        private void ShowDefinition()
        {
            var d = _editor.Current;
            _loading = true;
            _name.Text = d.Name;
            _name.Background = null;
            _title.Text = d.Title;
            _subtitle.Text = d.Subtitle;
            _pageSize.SelectedIndex = d.PageSize == R.PageSize.Letter ? 1 : 0;
            _orientation.SelectedIndex = d.Landscape ? 1 : 0;
            _cover.IsChecked = d.IncludeCover;
            _contents.IsChecked = d.IncludeTableOfContents;
            var units = (IList<string>)_units.ItemsSource;
            var unit = string.IsNullOrEmpty(d.UnitSystem) ? 0 : units.IndexOf(d.UnitSystem);
            _units.SelectedIndex = Math.Max(0, unit);
            // each format of the list shows an example, and a format that the list does not have stays in it
            var options = _flowsheet.FlowsheetOptions;
            var numbers = R.ReportNumberFormats.List(options.NumberFormat, d.NumberFormat, R.ReportNumberFormats.NumberSample);
            _numberFormat.ItemsSource = numbers;
            _numberFormat.SelectedIndex = R.ReportNumberFormats.IndexOf(numbers, d.NumberFormat);
            var fractions = R.ReportNumberFormats.List(options.FractionNumberFormat, d.FractionNumberFormat, R.ReportNumberFormats.FractionSample);
            _fractionFormat.ItemsSource = fractions;
            _fractionFormat.SelectedIndex = R.ReportNumberFormats.IndexOf(fractions, d.FractionNumberFormat);
            // the language of the texts of the report; a report saved before the option existed shows the one of the interface
            var languages = R.ReportL10n.Languages(d.Language);
            _language.ItemsSource = languages;
            _language.SelectedIndex = R.ReportL10n.IndexOf(languages, d.Language);
            _company.Text = d.Branding.Company;
            _project.Text = d.Branding.Project;
            _docNumber.Text = d.Branding.DocumentNumber;
            _revision.Text = d.Branding.Revision;
            _author.Text = d.Branding.Author;
            _accent.Text = d.Branding.AccentColor;
            _footerNote.Text = d.Branding.FooterNote;
            // a font that this computer does not have stays in the list, so that the report keeps it
            var fonts = (List<string>)_font.ItemsSource;
            var font = R.ReportStyle.CleanFont(d.Branding.FontFamily);
            var at = font.Length == 0 ? 0 : fonts.FindIndex(f => string.Equals(f, font, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                fonts = new List<string>(fonts) { font };
                _font.ItemsSource = fonts;
                at = fonts.Count - 1;
            }
            _font.SelectedIndex = at;
            ShowAccent();
            ShowLogoState();
            _loading = false;
            FillSections(0);
        }

        private void ShowLogoState()
        {
            var logo = _editor.Current.Branding.Logo;
            var has = logo != null && logo.Length > 0;
            _logoState.Text = has ? L10n.T("Logo set") : L10n.T("No logo");
            _clearLogo.IsEnabled = has;
        }

        private void ApplyDocument()
        {
            if (_loading) return;
            var d = _editor.Current;
            d.Title = _title.Text ?? "";
            d.Subtitle = _subtitle.Text ?? "";
            d.PageSize = _pageSize.SelectedIndex == 1 ? R.PageSize.Letter : R.PageSize.A4;
            d.Landscape = _orientation.SelectedIndex == 1;
            d.IncludeCover = _cover.IsChecked == true;
            d.IncludeTableOfContents = _contents.IsChecked == true;
            d.UnitSystem = _units.SelectedIndex <= 0 ? "" : (string)_units.SelectedItem;
            d.NumberFormat = (_numberFormat.SelectedItem as R.ReportNumberFormat)?.Format ?? "";
            d.FractionNumberFormat = (_fractionFormat.SelectedItem as R.ReportNumberFormat)?.Format ?? "";
            d.Language = (_language.SelectedItem as R.ReportL10n.ReportLanguage)?.Code ?? "";
            d.Branding.Company = _company.Text ?? "";
            d.Branding.Project = _project.Text ?? "";
            d.Branding.DocumentNumber = _docNumber.Text ?? "";
            d.Branding.Revision = _revision.Text ?? "";
            d.Branding.Author = _author.Text ?? "";
            d.Branding.FooterNote = _footerNote.Text ?? "";
            d.Branding.FontFamily = _font.SelectedIndex <= 0 ? "" : (string)_font.SelectedItem;
            // a colour is taken when it is empty or written as #RRGGBB
            var colour = (_accent.Text ?? "").Trim();
            if (colour.Length == 0 || R.ReportStyle.TryParse(colour, out _, out _, out _))
                d.Branding.AccentColor = colour.Length == 0 || colour.StartsWith("#") ? colour : "#" + colour;
            ShowAccent();
            QueuePreview();
        }

        private void ShowAccent()
        {
            var colour = (_accent.Text ?? "").Trim();
            var valid = R.ReportStyle.TryParse(colour.Length == 0 ? R.ReportStyle.DefaultAccent : colour, out var r, out var g, out var b);
            _accentSwatch.Background = valid ? new SolidColorBrush(Color.FromRgb((byte)r, (byte)g, (byte)b)) : Brushes.Transparent;
            ToolTip.SetTip(_accent, valid ? null : L10n.T("Write the colour as #RRGGBB, or leave it empty for the colour of the program."));
        }

        private void ShowNewMenu(Control anchor)
        {
            // the templates of the program come first, and then the ones that the user saved
            var menu = new ContextMenu();
            var own = true;
            foreach (var template in _editor.Templates)
            {
                if (own && !template.BuiltIn) menu.Items.Add(new Separator());
                own = template.BuiltIn;
                var item = new MenuItem { Header = template.Name };
                ToolTip.SetTip(item, template.Description);
                var chosen = template;
                item.Click += (_, _) =>
                {
                    try
                    {
                        _editor.New(chosen);
                        AfterListChange();
                    }
                    catch (Exception ex) { ShowWarnings(new[] { "The template could not be loaded: " + ex.Message }); }
                };
                menu.Items.Add(item);
            }
            menu.Open(anchor);
        }

        private async Task ChooseLogo()
        {
            var pictures = new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif" } };
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose the Logo", FileTypeFilter = new[] { pictures } });
            var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
            if (path == null) return;
            try
            {
                // the report keeps the logo as a PNG, whatever the file is
                using (var source = new Bitmap(path))
                using (var ms = new MemoryStream())
                {
                    source.Save(ms);
                    _editor.Current.Branding.Logo = ms.ToArray();
                }
                ShowLogoState();
                QueuePreview();
            }
            catch (Exception ex) { ShowWarnings(new[] { "The picture could not be read: " + ex.Message }); }
        }

        // ------------------------------------------------------------------ sections

        private R.ReportSectionEntry CurrentEntry
        {
            get
            {
                var i = _sections.SelectedIndex;
                return i >= 0 && i < _editor.Current.Sections.Count ? _editor.Current.Sections[i] : null;
            }
        }

        private static string ListText(R.ReportSectionEntry entry) => R.ReportEditor.TitleOf(entry) + (entry.Enabled ? "" : "  (left out)");

        private void FillSections(int selected)
        {
            _loading = true;
            _sections.ItemsSource = _editor.Current.Sections.Select(ListText).ToList();
            if (_editor.Current.Sections.Count > 0) _sections.SelectedIndex = Math.Max(0, Math.Min(selected, _editor.Current.Sections.Count - 1));
            _loading = false;
            ShowSection();
        }

        private void ShowAddMenu()
        {
            var menu = new ContextMenu();
            foreach (var section in _editor.AvailableSections())
            {
                var item = new MenuItem { Header = L10n.T(section.DisplayName) };
                ToolTip.SetTip(item, L10n.T(section.Description));
                var id = section.Id;
                item.Click += (_, _) =>
                {
                    if (_editor.AddSection(id) == null) return;
                    FillSections(_editor.Current.Sections.Count - 1);
                    QueuePreview();
                };
                menu.Items.Add(item);
            }
            menu.Open(_add);
        }

        private void MoveSection(int delta)
        {
            var i = _sections.SelectedIndex;
            if (i < 0) return;
            var target = _editor.MoveSection(i, delta);
            if (target == i) return;
            FillSections(target);
            QueuePreview();
        }

        /// <summary>Shows the entry that is selected in the list: its settings, objects and properties.</summary>
        private void ShowSection()
        {
            var entry = CurrentEntry;
            _sectionTabs.IsEnabled = entry != null;
            _remove.IsEnabled = entry != null;
            _up.IsEnabled = entry != null && _sections.SelectedIndex > 0;
            _down.IsEnabled = entry != null && _sections.SelectedIndex < _editor.Current.Sections.Count - 1;

            _loading = true;
            _options.Children.Clear();
            _objects.Children.Clear();
            _properties.Children.Clear();
            if (entry == null)
            {
                _schema = new R.ReportSectionSchema();
                _heading.Text = "";
                _loading = false;
                return;
            }

            _schema = _editor.SchemaOf(entry);
            _enabled.IsChecked = entry.Enabled;
            _heading.Text = entry.Title;
            _sectionOrientation.SelectedIndex = !entry.Landscape.HasValue ? 0 : entry.Landscape.Value ? 2 : 1;
            _pageBreak.IsChecked = entry.PageBreakBefore;

            foreach (var opt in _schema.Options) _options.Children.Add(OptionRow(entry, opt));

            foreach (var choice in _schema.Objects)
                _objects.Children.Add(Tick(choice, entry.Objects.Count == 0 || entry.Objects.Contains(choice.Id, StringComparer.OrdinalIgnoreCase), ApplyObjects));
            var properties = entry.Properties.Count > 0 ? entry.Properties : _schema.DefaultProperties;
            foreach (var choice in _schema.Properties)
                _properties.Children.Add(Tick(choice, properties.Contains(choice.Id), ApplyProperties));

            _objectSearch.IsEnabled = _schema.Objects.Count > 0;
            _propertySearch.IsEnabled = _schema.Properties.Count > 0;
            Filter(_objects, _objectSearch.Text);
            Filter(_properties, _propertySearch.Text);
            _objectButtons.IsEnabled = _schema.Objects.Count > 0;
            _objectsHint.Text = _schema.Objects.Count > 0 ? L10n.T("When no object is ticked, the section covers all of them.") : L10n.T("This section does not choose objects.");
            _propertyButtons.IsEnabled = _schema.Properties.Count > 0;
            _propertiesHint.Text = _schema.Properties.Count > 0 ? L10n.T("When no property is ticked, the section uses its default ones.") : L10n.T("This section does not choose properties.");
            _loading = false;
        }

        private CheckBox Tick(R.ReportChoice choice, bool ticked, Action apply)
        {
            var box = new CheckBox { Content = choice.ToString(), Tag = choice, IsChecked = ticked, MinHeight = 24, Padding = new Thickness(6, 0, 0, 0) };
            box.IsCheckedChanged += (_, _) => { if (!_loading) apply(); };
            return box;
        }

        /// <summary>The control of an option of the section: a tick, a list or a text box, by the kind of the option.</summary>
        private Control OptionRow(R.ReportSectionEntry entry, R.ReportOptionInfo opt)
        {
            if (opt.Kind == R.ReportOptionKind.Flag)
            {
                bool.TryParse(opt.Default, out var fallback);
                var box = new CheckBox { Content = opt.Label, IsChecked = entry.Flag(opt.Name, fallback) };
                box.IsCheckedChanged += (_, _) => { if (_loading) return; entry.Set(opt.Name, box.IsChecked == true); QueuePreview(); };
                return box;
            }
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(new TextBlock { Text = opt.Label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            Control editor;
            if (opt.Kind == R.ReportOptionKind.Choice)
            {
                var value = entry.Option(opt.Name, opt.Default);
                var combo = new ComboBox { ItemsSource = opt.Choices.ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
                global::DWSIM.UI.Shared.Avalonia.AvaloniaEditorExtensions.TranslateOptions(combo, opt.Choices);
                combo.SelectedIndex = Math.Max(0, opt.Choices.IndexOf(opt.Choices.Contains(value) ? value : opt.Default));
                combo.SelectionChanged += (_, _) => { if (_loading || combo.SelectedItem == null) return; entry.Set(opt.Name, combo.SelectedItem); QueuePreview(); };
                editor = combo;
            }
            else
            {
                var box = new TextBox { Text = entry.Option(opt.Name, opt.Default) };
                box.TextChanged += (_, _) =>
                {
                    if (_loading) return;
                    var text = box.Text ?? "";
                    if (opt.Kind == R.ReportOptionKind.Number)
                    {
                        if (!double.TryParse(text, out var number) && !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return;
                        entry.Set(opt.Name, number);
                    }
                    else entry.Set(opt.Name, text);
                    QueuePreview();
                };
                editor = box;
            }
            Grid.SetColumn(editor, 1);
            row.Children.Add(editor);
            return row;
        }

        private void ApplySection()
        {
            var entry = CurrentEntry;
            if (_loading || entry == null) return;
            entry.Enabled = _enabled.IsChecked == true;
            entry.Title = (_heading.Text ?? "").Trim();
            entry.Landscape = _sectionOrientation.SelectedIndex == 1 ? false : _sectionOrientation.SelectedIndex == 2 ? true : (bool?)null;
            entry.PageBreakBefore = _pageBreak.IsChecked == true;
            // the list shows the heading of each section
            var i = _sections.SelectedIndex;
            _loading = true;
            _sections.ItemsSource = _editor.Current.Sections.Select(ListText).ToList();
            _sections.SelectedIndex = i;
            _loading = false;
            QueuePreview();
        }

        private static IEnumerable<CheckBox> Ticks(StackPanel list) => list.Children.OfType<CheckBox>();

        private void ApplyObjects()
        {
            var entry = CurrentEntry;
            if (entry == null) return;
            var all = Ticks(_objects).ToList();
            var ticked = all.Where(b => b.IsChecked == true).ToList();
            entry.Objects.Clear();
            // every object ticked is the same as none named: the section follows the flowsheet
            if (ticked.Count < all.Count) entry.Objects.AddRange(ticked.Select(b => ((R.ReportChoice)b.Tag).Id));
            QueuePreview();
        }

        private void ApplyProperties()
        {
            var entry = CurrentEntry;
            if (entry == null) return;
            entry.Properties.Clear();
            entry.Properties.AddRange(Ticks(_properties).Where(b => b.IsChecked == true).Select(b => ((R.ReportChoice)b.Tag).Id));
            QueuePreview();
        }

        private void TickAll(StackPanel list, Func<R.ReportChoice, bool> ticked)
        {
            _loading = true;
            foreach (var box in Ticks(list).Where(b => b.IsVisible)) box.IsChecked = ticked((R.ReportChoice)box.Tag);
            _loading = false;
        }

        private static void Filter(StackPanel list, string text)
        {
            var words = (text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var box in Ticks(list))
            {
                var line = box.Content as string ?? "";
                box.IsVisible = words.All(w => line.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0);
            }
        }

        // ------------------------------------------------------------------ preview and export

        /// <summary>Asks for a new preview shortly, so that typing does not rebuild the report at each key.</summary>
        private void QueuePreview()
        {
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        private void RefreshPreview()
        {
            var warnings = new List<string>();
            try
            {
                _editor.Preview();
                warnings.AddRange(_editor.Warnings);
            }
            catch (Exception ex) { warnings.Add("The report could not be built: " + ex.Message); }
            ShowWarnings(warnings);
            _page = Math.Max(0, Math.Min(_page, _editor.Pages.Count - 1));
            ShowPage();
        }

        private void ShowWarnings(IEnumerable<string> warnings)
        {
            var list = warnings.ToList();
            _warnings.Text = string.Join(Environment.NewLine, list);
            _warnings.IsVisible = list.Count > 0;
        }

        /// <summary>Draws the current page at the zoom of the list.</summary>
        private void ShowPage()
        {
            var old = _bitmap;
            if (_editor.Pages.Count == 0)
            {
                _image.Source = null;
                _bitmap = null;
                _pageLabel.Text = "Page 0 of 0";
            }
            else
            {
                var page = _editor.Pages[_page];
                var room = _scroll.Bounds.Size;
                double scale;
                switch (_zoom.SelectedIndex)
                {
                    case 0: scale = Math.Min((room.Width - 20) / page.Width, (room.Height - 20) / page.Height); break;
                    case 1: scale = (room.Width - 40) / page.Width; break;
                    default:
                        var percent = 100.0;
                        double.TryParse(((string)_zoom.SelectedItem ?? "100").TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out percent);
                        // a page is measured in points, 72 to the inch, and the window in units of 1/96 inch
                        scale = percent / 100.0 * 96.0 / 72.0;
                        break;
                }
                if (double.IsNaN(scale) || scale <= 0) scale = 1;
                scale = Math.Max(0.1, Math.Min(8.0, scale));
                // the picture has the pixels of the screen, so the text stays sharp on a scaled display
                using (var ms = new MemoryStream(page.ToPng((float)(scale * RenderScaling))))
                    _bitmap = new Bitmap(ms);
                _image.Source = _bitmap;
                _image.Width = page.Width * scale;
                _image.Height = page.Height * scale;
                _pageLabel.Text = L10n.T("Page {0} of {1}", _page + 1, _editor.Pages.Count);
            }
            old?.Dispose();
            _scroll.Offset = default;
            _prev.IsEnabled = _page > 0;
            _next.IsEnabled = _page < _editor.Pages.Count - 1;
        }

        private async Task Export()
        {
            FilePickerFileType Type(string name, string extension) => new(name) { Patterns = new[] { "*." + extension } };
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Report",
                SuggestedFileName = _editor.Current.Name,
                DefaultExtension = "pdf",
                FileTypeChoices = new[]
                {
                    Type("PDF document", "pdf"), Type("Word document", "docx"), Type("Excel workbook", "xlsx"),
                    Type("Web page", "html"), Type("Comma separated values", "csv"), Type("Plain text", "txt")
                }
            });
            var path = file?.TryGetLocalPath();
            if (path == null) return;
            try
            {
                _editor.Export(path);
                _editor.Save();
                ShowWarnings(_editor.Warnings);
            }
            catch (Exception ex)
            {
                ShowWarnings(new[] { "The report could not be written: " + ex.Message });
                return;
            }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true }); }
            catch { }
        }
    }
}
