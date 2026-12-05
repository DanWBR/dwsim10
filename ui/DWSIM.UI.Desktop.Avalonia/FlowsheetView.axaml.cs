using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using DWSIM.Drawing.SkiaSharp;
using DWSIM.Interfaces.Enums.GraphicObjects;
using DWSIM.UI.Desktop.Avalonia.Controls;
using DWSIM.UI.Shared.Avalonia;
using SkiaSharp;
using unvell.ReoGrid;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia;

/// <summary>
/// Per-simulation flowsheet window.
/// Avalonia equivalent of DWSIM.UI.Forms.Forms.Flowsheet (Flowsheet.eto.cs).
///
/// In Phase 2, the canvas uses placeholder callbacks and the object palette lists
/// are populated with static names. Engine wiring (GraphicsSurface, FlowsheetObject)
/// is added when the engine projects are ported to .NET 8.
/// </summary>
public partial class FlowsheetView : UserControl
{
    // -------------------------------------------------------------------------
    // Host hooks — the view lives inside a document tab, so the window it is
    // shown in owns the dialogs, and closing is the host's decision
    // -------------------------------------------------------------------------

    /// <summary>
    /// The window this view is being shown in; child windows are owned by it. A document tab
    /// materialises one layout pass after it is added, so until then the shell window stands in.
    /// </summary>
    public Window HostWindow
    {
        get
        {
            if (TopLevel.GetTopLevel(this) is Window window) return window;

            return Application.Current?.ApplicationLifetime
                is IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow!
                : null!;
        }
    }

    /// <summary>
    /// The menu bar of this flowsheet. It is detached from the view and shown by the main
    /// window while this document is the active one.
    /// </summary>
    public Menu FlowsheetMenu => MainMenuBar;

    /// <summary>Opens the setup wizard over this simulation, for the welcome screen.</summary>
    public void ShowSetupWizard()
    {
        if (_flowsheet == null) return;
        new SimulationSetupWizard(_flowsheet)
        {
            ZoomToFit = () => { Canvas.Refresh(); ZoomFit(); },
            OpenExample = HostWindow is MainWindow mw ? path => mw.ReplaceDocument(this, path) : null
        }.Show(HostWindow);
    }

    /// <summary>Opens the data regression tool over this simulation, for the welcome screen.</summary>
    public void ShowDataRegression(bool loadFromFile)
    {
        if (_flowsheet == null) return;

        var window = new DataRegressionWindow(_flowsheet);
        if (loadFromFile) window.PromptLoadCase();
        window.Show(HostWindow);
    }

    /// <summary>Raised when the simulation name changes, so the host can retitle the tab.</summary>
    public event EventHandler? TitleChanged;

    /// <summary>Raised when the flowsheet asks to be closed, from the File menu.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Raised by File &gt; New, so the host opens another document.</summary>
    public event EventHandler? NewRequested;

    /// <summary>Raised by File &gt; Open, so the host opens another document.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>The host is asked to open one of the recently used files.</summary>
    public event EventHandler<string>? OpenRecentRequested;

    // -------------------------------------------------------------------------
    // Engine callbacks — set by the host once the engine is ready
    // -------------------------------------------------------------------------

    /// <summary>Called every frame: (SKSurface, SKImageInfo) → draw the flowsheet.</summary>
    public Action<SkiaSharp.SKSurface, SkiaSharp.SKImageInfo>? PaintCallback
    {
        get => Canvas.PaintCallback;
        set => Canvas.PaintCallback = value;
    }

    /// <summary>Called on pointer down at (x, y) in device pixels.</summary>
    public Action<int, int>? InputPressCallback
    {
        get => Canvas.InputPressCallback;
        set => Canvas.InputPressCallback = value;
    }

    /// <summary>Called on pointer release.</summary>
    public Action? InputReleaseCallback
    {
        get => Canvas.InputReleaseCallback;
        set => Canvas.InputReleaseCallback = value;
    }

    /// <summary>Called on pointer move at (x, y) in device pixels.</summary>
    public Action<int, int>? InputMoveCallback
    {
        get => Canvas.InputMoveCallback;
        set => Canvas.InputMoveCallback = value;
    }

    /// <summary>Zoom/pan callback: (deltaY, ptrX, ptrY, canvasW, canvasH).</summary>
    public Action<double, int, int, int, int>? WheelCallback
    {
        get => Canvas.WheelCallback;
        set => Canvas.WheelCallback = value;
    }

    // -------------------------------------------------------------------------
    // Phase 3: editor factory — set by the host (.NET Framework bootstrap)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Optional callback set by the host to provide real editor content.
    /// Given an object name, returns an ObjectEditorDescriptor with Avalonia Controls.
    /// If null, CreatePlaceholder() is used (Phase 2 behaviour).
    ///
    /// Usage in the .NET Framework bootstrap:
    ///   flwWin.EditorDescriptorFactory = name => {
    ///       var obj = flowsheet.SimulationObjects[name];
    ///       var panel = new AvaloniaEditorPanel();
    ///       obj.PopulateEditorPanel(panel);          // UO casts panel to AvaloniaEditorPanel
    ///       return new ObjectEditorDescriptor { PropertiesContent = panel, ShowConnections = true, ... };
    ///   };
    /// </summary>
    public Func<string, ObjectEditorDescriptor>? EditorDescriptorFactory { get; set; }

    /// <summary>
    /// Name of the simulation object last clicked on the canvas.
    /// Set by the host's InputReleaseCallback or InputPressCallback.
    /// </summary>
    public string? LastClickedObjectName { get; set; }

    // -------------------------------------------------------------------------
    // Simulation name
    // -------------------------------------------------------------------------

    private string _simulationName = "";

    public string SimulationName
    {
        get => _simulationName;
        set
        {
            _simulationName = value;
            TitleChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The full path of the file this simulation was loaded from or last saved to, or null
    /// when it has never been saved. The title bar shows it after the flowsheet name, as the classic
    /// UI does; the tab keeps only the flowsheet name.</summary>
    public string? FilePath => string.IsNullOrEmpty(_flowsheet?.FilePath) ? null : _flowsheet!.FilePath;

    /// <summary>What the tab and the title bar show for the flowsheet. A new simulation carries no
    /// name until the user sets one or saves it (at which point the file name becomes the name); an
    /// unnamed simulation falls back to its file name, or to "Untitled" before it has ever been saved.</summary>
    public string DisplayName =>
        !string.IsNullOrWhiteSpace(SimulationName) ? SimulationName
        : FilePath != null ? Path.GetFileNameWithoutExtension(FilePath)
        : "Untitled";

    // -------------------------------------------------------------------------
    // Extension containers (mirrors Eto FlowsheetForm containers for
    // DWSIM.Support and other extensions to inject panels via reflection)
    // -------------------------------------------------------------------------

    public StackPanel TopContainer => TopContainerPanel;
    public StackPanel BottomContainer => BottomContainerPanel;
    public StackPanel LeftContainer => LeftContainerPanel;
    public StackPanel RightContainer => RightContainerPanel;

    // -------------------------------------------------------------------------
    // Phase 6: engine state (set once a simulation file is loaded)
    // -------------------------------------------------------------------------

    private AvaloniaFlowsheet? _flowsheet;
    private GraphicsSurface? _surface;

    /// <summary>The simulation shown in this view, or null before one is loaded.</summary>
    internal AvaloniaFlowsheet? CurrentFlowsheet => _flowsheet;

    /// <summary>
    /// Public accessor matching the Eto FlowsheetForm.FlowsheetObject property.
    /// Used by extensions (IExtender.SetFlowsheet) and plugins (IUtilityPlugin5.SetFlowsheet).
    /// </summary>
    public DWSIM.Interfaces.IFlowsheet? FlowsheetObject => _flowsheet;

    // Connect mode state
    private bool _connectMode = false;
    private DWSIM.Interfaces.IGraphicObject? _connectSource = null;

    // Copy/paste clipboard
    private (DWSIM.Interfaces.Enums.GraphicObjects.ObjectType type, float x, float y)? _clipboard = null;

    // Backup timer
    private System.Timers.Timer? _backupTimer;

    // -------------------------------------------------------------------------
    // Controls created in code (hosted inside Dock.Avalonia panels)
    // -------------------------------------------------------------------------

    private readonly FlowsheetCanvas Canvas;

    // Wraps the canvas together with the drawing/sub toolbars so they live inside the flowsheet
    // document (over the drawing only), instead of spanning the whole view above editor and palette.
    private readonly DockPanel _canvasHost = new();
    private readonly EditorHolder EditorHolder;
    private readonly StackPanel PaletteStack;
    private readonly ResultsViewerPanel ResultsPanel;
    private readonly MaterialStreamListPanel MaterialStreamsPanel;
    private readonly LogPanel LogList;

    private SpreadsheetPanel? _spreadsheet;
    private readonly ReoGridControl SpreadsheetGrid;
    private readonly DynamicsManagerPanel DynManagerPanel;
    private readonly DynamicsIntegratorPanel IntegratorPanel;

    // Dock factory (to show/hide panels programmatically)
    private FlowsheetDockFactory? _dockFactory;
    private WatchPanelControl _watchPanel = null!;
    private Dock.Model.Core.IDock? _dockLayout;
    private DockControl? _dockControl;

    // -------------------------------------------------------------------------
    // Constructor
    // -------------------------------------------------------------------------

    public FlowsheetView()
    {
        // Create controls that will live inside the dock panels
        Canvas = new FlowsheetCanvas();
        EditorHolder = new EditorHolder();

        PaletteStack = new StackPanel { Spacing = 0 };

        ResultsPanel = new ResultsViewerPanel();
        MaterialStreamsPanel = new MaterialStreamListPanel();
        LogList = new LogPanel();
        LogList.AskAssistant = message =>
        {
            if (_flowsheet != null) DWSIM.GlobalSettings.Settings.AskAssistant?.Invoke(_flowsheet, "", message);
        };
        SpreadsheetGrid = new ReoGridControl();
        DynManagerPanel = new DynamicsManagerPanel();
        IntegratorPanel = new DynamicsIntegratorPanel();
        IntegratorPanel.OnIntegratorStep = () => { Canvas.Refresh(); UpdateResultsPanel(); };
        IntegratorPanel.OnViewResults = WriteIntegratorResultsToSpreadsheet;
        WireCapeOpenSelector();
        WireDataRegressionLauncher();
        WirePropertyPackageConfigurator();

        InitializeComponent();

        // A light/dark switch changes DarkMode, which the drawing engine reads for the
        // surface background and every object colour; repaint the open flowsheet so it
        // does not stay on the previous variant until the next pointer move.
        ActualThemeVariantChanged += (_, _) => Canvas?.Refresh();

        // Move the flowsheet-drawing toolbars into the document that holds the canvas, so they sit
        // over the drawing only (as in the classic UI), not across the editor and palette.
        RootPanel.Children.Remove(DrawingToolbarBorder);
        DockPanel.SetDock(DrawingToolbarBorder, global::Avalonia.Controls.Dock.Top);
        _canvasHost.Children.Add(DrawingToolbarBorder);
        _canvasHost.Children.Add(Canvas);

        SetupDockLayout();
        WireToolbar();
        WireMenus();
        WireMenuIcons();
        WireCanvas();
        WireSubToolbar();
        WireToolbarGroups();
        PopulatePalette();
        SetupBackupTimer();
        WireUIContextTracking();
        // closing is confirmed by the host through ConfirmCloseAsync()

        // the menu bar belongs to the main window, which shows the one of the active
        // flowsheet, so it is taken out of the view's own layout here
        RootPanel.Children.Remove(MainMenuBar);

        EditorHolder.CloseRequested += (_, _) =>
        {
            // Hide the editor tool via dock (instead of IsVisible on a Border)
            if (_dockFactory?.EditorTool != null)
                _dockFactory.EditorTool.IsActive = false;
        };
    }

    // -------------------------------------------------------------------------
    // Dock layout setup
    // -------------------------------------------------------------------------

    private void SetupDockLayout()
    {
        // Build palette content: header + scrollable items
        var paletteContent = new DockPanel();
        // The tool tab already labels this "Objects"; no in-panel header is needed. The search box
        // and the industry buttons stay above the scrolling list.
        var searchArea = new StackPanel { Margin = new Thickness(4, 4, 4, 2) };
        global::Avalonia.Automation.AutomationProperties.SetAutomationId(_paletteSearch, "PaletteSearch");
        _paletteIndustryBar.Margin = new Thickness(0, 4, 0, 2);
        searchArea.Children.Add(_paletteSearch);
        searchArea.Children.Add(_paletteIndustryBar);
        DockPanel.SetDock(searchArea, global::Avalonia.Controls.Dock.Top);
        paletteContent.Children.Add(searchArea);
        WirePaletteSearch();
        paletteContent.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = PaletteStack
        });

        _watchPanel = new WatchPanelControl();

        // Create the dock factory with pre-built controls
        // Center document tabs: Flowsheet canvas, Results, Material Streams, Spreadsheet
        // Bottom tool panel: Log (and later Dynamics Integrator)
        _dockFactory = new FlowsheetDockFactory(
            editorContent: EditorHolder,
            canvasContent: _canvasHost,
            paletteContent: paletteContent,
            logContent: LogList,
            resultsContent: ResultsPanel,
            materialStreamsContent: MaterialStreamsPanel,
            spreadsheetContent: SpreadsheetGrid,
            dynamicsManagerContent: DynManagerPanel,
            integratorContent: IntegratorPanel,
            watchContent: _watchPanel);

        var layout = _dockFactory.CreateLayout();
        _dockFactory.InitLayout(layout);
        _dockLayout = layout;

        _dockControl = new DockControl
        {
            Layout = layout,
            Factory = _dockFactory,
            InitializeFactory = false,   // already called InitLayout
            InitializeLayout = false
        };

        MainDockHost.Child = _dockControl;
    }

    // -------------------------------------------------------------------------
    // Canvas events
    // -------------------------------------------------------------------------

    private void WireCanvas()
    {
        // Open editor on left-click release (matches Eto Flowsheet.eto.cs single-click behavior).
        // InputReleased fires after InputReleaseCallback has finalized selection and set LastClickedObjectName.
        Canvas.InputReleased += (_, _) =>
        {
            // In connect mode a click picks the source, then the target, instead of opening an
            // editor. The surface has already finalized the selection by the time this fires, so
            // HandleConnectClick reads the clicked object off SelectedObject.
            if (_connectMode)
            {
                HandleConnectClick();
                return;
            }
            var name = LastClickedObjectName;
            if (!string.IsNullOrEmpty(name) && _flowsheet != null)
            {
                OpenEditorFor(name!);
            }
        };

        KeyDown += async (_, e) =>
        {
            // The object shortcuts act only when the key comes from the flowsheet canvas. A key
            // that bubbles up from an editor (a grid cell not being edited, a button, a check box)
            // must not delete, copy, paste or select objects on the flowsheet.
            bool fromCanvas = e.Source is Visual src && (ReferenceEquals(src, Canvas) || Canvas.IsVisualAncestorOf(src));
            // copy, paste, select all, undo and redo answer Cmd on macOS as well as Ctrl
            bool command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);

            if ((e.Key == Key.Delete || e.Key == Key.Back) && !fromCanvas)
            {
                return;
            }
            else if (!fromCanvas && command &&
                     (e.Key == Key.C || e.Key == Key.V || e.Key == Key.A))
            {
                return;
            }
            else if (e.Key == Key.Delete || e.Key == Key.Back)
            {
                HandleDelete();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _connectMode)
            {
                ExitConnectMode();
                e.Handled = true;
            }
            else if (e.Key == Key.C && command)
            {
                HandleCopy();
                e.Handled = true;
            }
            else if (e.Key == Key.V && command)
            {
                HandlePaste();
                e.Handled = true;
            }
            else if (e.Key == Key.A && command)
            {
                // Select All
                if (_flowsheet != null && _surface != null)
                {
                    _surface.SelectedObjects.Clear();
                    foreach (var obj in _flowsheet.SimulationObjects.Values)
                        if (obj.GraphicObject != null)
                            _surface.SelectedObjects[obj.Name] = obj.GraphicObject;
                    Canvas.Refresh();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                // F5 = Solve
                await SolveAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.F6)
            {
                BtnCalculatorActive.IsChecked = !BtnCalculatorActive.IsChecked.GetValueOrDefault();
                e.Handled = true;
            }
            else if (e.Key == Key.F8)
            {
                MenuFlowsheetCheck.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                e.Handled = true;
            }
            else if (e.Key == Key.F1)
            {
                OpenContextualHelp();
                e.Handled = true;
            }
            else if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                     e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                // Ctrl+Shift+S = Save As
                await SaveAsAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.N && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                // Ctrl+N = New simulation
                await NewSimulationAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                // Ctrl+O = Open simulation
                await OpenSimulationAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.Z && command)
            {
                // Ctrl+Z = Undo
                if (_flowsheet != null)
                {
                    try
            {
                _flowsheet.ProcessUndo();
                Canvas.Refresh();
                UpdateResultsPanel();
                if (DWSIM.GlobalSettings.Settings.UndoRedoRecalculateFlowsheet)
                    _flowsheet.RequestCalculation();
            }
                    catch (Exception ex) { AppendLog(L10n.T("Undo error: {0}", ex.Message)); }
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Y && command)
            {
                // Ctrl+Y = Redo
                if (_flowsheet != null)
                {
                    try
            {
                _flowsheet.ProcessRedo();
                Canvas.Refresh();
                UpdateResultsPanel();
                if (DWSIM.GlobalSettings.Settings.UndoRedoRecalculateFlowsheet)
                    _flowsheet.RequestCalculation();
            }
                    catch (Exception ex) { AppendLog(L10n.T("Redo error: {0}", ex.Message)); }
                }
                e.Handled = true;
            }
        };

        // Must use AddHandler with handledEventsToo: true because the canvas's
        // own OnPointerReleased sets e.Handled = true (standard routed-event pattern).
        Canvas.AddHandler(PointerReleasedEvent, (object? _, PointerReleasedEventArgs e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Right)
            {
                ShowCanvasContextMenu();
                e.Handled = true;
            }
        }, handledEventsToo: true);

        Canvas.PaletteItemDropped += (name, x, y) =>
        {
            if (_flowsheet == null) return;
            var (ox, oy) = CanvasToObject(x, y);
            AddPaletteObject(name, ox, oy);
        };

        // Double-click with modifiers (matches Eto Flowsheet.eto.cs behavior):
        //   No modifier:   Edit/View properties
        //   Shift:          Edit connections
        //   Alt:            View results
        //   Ctrl:           Debug object
        Canvas.InputDoubleClick += (mods) =>
        {
            var obj = _surface?.SelectedObject;
            if (obj == null)
            {
                // Double-click on empty canvas fits the drawing to the view (classic UI behaviour).
                // Use the device size the surface reasons in (matches the wheel-zoom path), not the
                // logical bounds, or the fit comes out scaled down on high-DPI displays.
                if (_surface != null)
                {
                    var dev = Canvas.DeviceSize;
                    _surface.ZoomAll(dev.Width, dev.Height);
                    Canvas.Refresh();
                }
                return;
            }
            if (_flowsheet == null) return;
            var simObj = _flowsheet.SimulationObjects.ContainsKey(obj.Name)
                ? _flowsheet.SimulationObjects[obj.Name] : null;
            if (simObj == null) return;

            if (mods.HasFlag(KeyModifiers.Shift))
            {
                // Edit connections
                OpenEditorFor(obj.Name);
                AppendLog(L10n.T("Edit connections for '{0}'.", obj.Tag));
            }
            else if (mods.HasFlag(KeyModifiers.Alt))
            {
                // View results - copy properties to log
                var su = _flowsheet.FlowsheetOptions.SelectedUnitSystem;
                var sb = new StringBuilder();
                sb.AppendLine($"--- Results: {obj.Tag} ({obj.ObjectType}) ---");
                foreach (var prop in simObj.GetProperties(Interfaces.Enums.PropertyType.ALL))
                {
                    try
                    {
                        var val = simObj.GetPropertyValue(prop, su);
                        var unit = simObj.GetPropertyUnit(prop, su);
                        sb.AppendLine($"  {prop} = {val} {unit}");
                    }
                    catch { }
                }
                AppendLog(sb.ToString());
            }
            else if (mods.HasFlag(KeyModifiers.Control))
            {
                // Debug - trigger the debug context menu action
                AppendLog(L10n.T("Debug mode for '{0}' - use right-click > Debug Object.", obj.Tag));
            }
            else
            {
                // Default: open editor
                OpenEditorFor(obj.Name);
            }
        };
    }

    private static ObjectType? PaletteNameToObjectType(string name) => name switch
    {
        // Static names (used by fallback palette and context menus)
        "Material Stream"      => ObjectType.MaterialStream,
        "Energy Stream"        => ObjectType.EnergyStream,
        "Information Stream"   => ObjectType.OT_InformationCarrier,
        "Information Carrier"  => ObjectType.OT_InformationCarrier,
        "Mixer"                => ObjectType.NodeIn,
        "Stream Mixer"         => ObjectType.NodeIn,
        "Splitter"             => ObjectType.NodeOut,
        "Stream Splitter"      => ObjectType.NodeOut,
        "Valve"                => ObjectType.Valve,
        "Pump"                 => ObjectType.Pump,
        "Compressor"           => ObjectType.Compressor,
        "Expander"             => ObjectType.Expander,
        "Expander (Turbine)"   => ObjectType.Expander,
        "Heater"               => ObjectType.Heater,
        "Cooler"               => ObjectType.Cooler,
        "Heat Exchanger"       => ObjectType.HeatExchanger,
        "Flash Vessel"         => ObjectType.Vessel,
        "Gas-Liquid Separator" => ObjectType.Vessel,
        "Filter"               => ObjectType.Filter,
        "Pipe Segment"         => ObjectType.Pipe,
        "Short-cut Column"     => ObjectType.ShortcutColumn,
        "Shortcut Column"      => ObjectType.ShortcutColumn,
        "Distillation Column"  => ObjectType.DistillationColumn,
        "Absorption Column"    => ObjectType.AbsorptionColumn,
        "Absorption/Extraction Column" => ObjectType.AbsorptionColumn,
        "Refluxed Absorber"    => ObjectType.RefluxedAbsorber,
        "Reboiled Absorber"    => ObjectType.ReboiledAbsorber,
        "CSTR Reactor"         => ObjectType.RCT_CSTR,
        "Continuous Stirred Tank Reactor (CSTR)" => ObjectType.RCT_CSTR,
        "PFR Reactor"          => ObjectType.RCT_PFR,
        "Plug-Flow Reactor (PFR)" => ObjectType.RCT_PFR,
        "Conversion Reactor"   => ObjectType.RCT_Conversion,
        "Equilibrium Reactor"  => ObjectType.RCT_Equilibrium,
        "Gibbs Reactor"        => ObjectType.RCT_Gibbs,
        "Gibbs Reactor (Reaktoro)" => ObjectType.RCT_Gibbs,
        "Polymerization Reactor" => ObjectType.RCT_Polymerization,
        "Free-Radical Polymerization Reactor" => ObjectType.RCT_Polymerization,
        "Recycle"              => ObjectType.OT_Recycle,
        "Recycle Block"        => ObjectType.OT_Recycle,
        "Energy Recycle"       => ObjectType.OT_EnergyRecycle,
        "Energy Recycle Block" => ObjectType.OT_EnergyRecycle,
        "Adjust"               => ObjectType.OT_Adjust,
        "Controller Block"     => ObjectType.OT_Adjust,
        "Spec"                 => ObjectType.OT_Spec,
        "Specification Block"  => ObjectType.OT_Spec,
        "PID Controller"       => ObjectType.Controller_PID,
        "Switch"               => ObjectType.Switch,
        "Input"                => ObjectType.Input,
        "Input Box"            => ObjectType.Input,
        "Text Block"           => ObjectType.GO_Text,
        "Property Table"       => ObjectType.GO_Table,
        "Chart Object"         => ObjectType.GO_Chart,
        "Spreadsheet Table"    => ObjectType.GO_SpreadsheetTable,
        "Master Table"         => ObjectType.GO_MasterTable,
        "Spreadsheet"          => ObjectType.GO_SpreadsheetTable,
        "Compound Separator"   => ObjectType.ComponentSeparator,
        "Tank"                 => ObjectType.Tank,
        "Orifice Plate"        => ObjectType.OrificePlate,
        "Analog Gauge"         => ObjectType.AnalogGauge,
        "Digital Gauge"        => ObjectType.DigitalGauge,
        "Level Gauge"          => ObjectType.LevelGauge,
        "Wind Turbine"         => ObjectType.WindTurbine,
        "Water Electrolyzer"   => ObjectType.WaterElectrolyzer,
        "Solar Panel"          => ObjectType.SolarPanel,
        "Hydroelectric Turbine" => ObjectType.HydroelectricTurbine,
        _                      => null
    };

    /// <summary>
    /// Adds an object to the flowsheet from the palette.
    /// Tries the engine's string-based AddObject (uses ObjectList) first,
    /// falls back to the static ObjectType mapping.
    /// </summary>
    private void AddPaletteObject(string name, int x, int y)
    {
        if (_flowsheet == null) return;

        // The engine's string-based AddObject resolves both built-in objects and registered external
        // unit operations (bioreactors, anaerobic digester, etc.), keyed by name or display name. Try
        // it and only fall back to the static ObjectType map when it produces no object.
        try
        {
            if (_flowsheet.AddObject(name, x, y) != null)
            {
                Canvas.Refresh();
                UpdateResultsPanel();
                return;
            }
        }
        catch { }

        // Fallback to ObjectType-based mapping
        var type = PaletteNameToObjectType(name);
        if (type == null) return;
        _flowsheet.AddObject(type.Value, x, y, name);
        Canvas.Refresh();
        UpdateResultsPanel();
    }

    /// <summary>
    /// Opens (or brings to front) the editor for the given object.
    /// Uses EditorDescriptorFactory when set; falls back to CreatePlaceholder.
    /// </summary>
    public void OpenEditorFor(string objectName)
    {
        ObjectEditorContainer editor;
        AvaloniaEditorPanel? editorPanel = null;

        if (EditorDescriptorFactory != null)
        {
            var descriptor = EditorDescriptorFactory(objectName);
            editor = new ObjectEditorContainer(objectName, descriptor);
            editorPanel = descriptor.PropertiesContent as AvaloniaEditorPanel;
        }
        else
        {
            editor = ObjectEditorContainer.CreatePlaceholder(objectName, objectName);
        }

        EditorHolder.OpenEditor(editor);

        // Show the display name (Tag) instead of the internal GUID name
        if (_flowsheet != null && _flowsheet.SimulationObjects.TryGetValue(objectName, out var simObj))
        {
            var tag = simObj.GraphicObject?.Tag ?? objectName;
            EditorHolder.SetDisplayName(tag);
        }
        else if (_surface != null)
        {
            // annotations are not simulation objects, so their tag comes off the surface
            var graphic = _surface.DrawingObjects.FirstOrDefault(o => o.Name == objectName);
            if (graphic != null) EditorHolder.SetDisplayName(graphic.Tag);
        }

        // Arm OnAfterEdit after ALL deferred visual-tree events have settled.
        // When controls enter the tree, Avalonia fires deferred TextChanged /
        // SelectionChanged events via DispatcherOperations. Until ArmAfterEdit()
        // is called, the OnAfterEdit getter returns null, so those deferred events
        // cannot trigger RequestCalculation.
        //
        // Two-level post: the outer post at Background priority runs after all
        // Normal-priority events (where Avalonia queues TextChanged). The inner
        // post ensures we run after any events that were queued during the first
        // Background pass.
        if (editorPanel != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                Dispatcher.UIThread.Post(() => editorPanel.ArmAfterEdit(),
                    DispatcherPriority.Background);
            }, DispatcherPriority.Background);
        }
    }

    public void CloseAllEditors()
    {
        EditorHolder.CloseAll();
    }

    /// <summary>
    /// Re-populates the editor panel for the currently selected canvas object.
    /// Invoked when the engine signals UpdateOpenEditForms (e.g. after a solve)
    /// so calculated outputs become visible without the user having to reselect.
    /// </summary>
    private void RefreshSelectedObjectEditor()
    {
        var name = _surface?.SelectedObject?.Name;
        if (!string.IsNullOrEmpty(name)) OpenEditorFor(name!);
    }

    // -------------------------------------------------------------------------
    // Phase 6: simulation file open + engine wiring
    // -------------------------------------------------------------------------

    private async Task OpenSimulationAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("No top level");

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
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

        if (files.Count == 0) return;

        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        SetStatus("Loading simulation...");
        AppendLog(L10n.T("Opening {0}", Path.GetFileName(path)));

        try
        {
            await LoadSimulationAsync(path);
            AppendLog(L10n.T("Simulation loaded successfully."));
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Error loading simulation: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
            SetStatus("Load failed.");
        }
    }

    private async Task LoadSimulationAsync(string path)
    {
        var fs = new AvaloniaFlowsheet();
        fs.OnLogMessage = (msg, type, eid) => AppendLog(msg, type, eid);
        fs.OnUpdateInterface = () =>
        {
            Canvas.Refresh();
            // open object editors hold live grids; this is the engine's post-solve signal
            DWSIM.UI.Desktop.Editors.MaterialStreamTabbedEditor.RefreshAll();
            _watchPanel.RefreshValues();
        };
        fs.OnUpdateOpenEditForms = RefreshSelectedObjectEditor;
        fs.OnCloseOpenEditForms = CloseAllEditors;
        // an extension asking for a page from a local server gets a docked panel here
        fs.OnWebPanelRequested = ShowWebPanel;
        // the assistant asks what the user is working on, to fit its suggestions to it
        fs.OnGetUIContext = GetUIContext;

        // Wire spreadsheet BEFORE file load: LoadSpreadsheetData callback
        // is invoked during LoadFromXML/LoadZippedXML on the background thread.
        WireSpreadsheet(fs);

        var dlg = new LoadingDialog("Loading Simulation", $"Reading {Path.GetFileName(path)}...");
        dlg.Show(HostWindow);

        try
        {
            await Task.Run(() =>
            {
                fs.Initialize();
                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".dwxmz" || ext == ".zip")
                    fs.LoadZippedXML(path);
                else if (ext == ".dwxml" || ext == ".xml")
                    fs.LoadFromXML(System.Xml.Linq.XDocument.Load(path));
            });

            _flowsheet = fs;
            _watchPanel.SetFlowsheet(fs);
            // Without this, Save silently degrades to Save As for every opened file.
            _flowsheet.FilePath = path;
            if (_flowsheet.Options != null) _flowsheet.Options.FilePath = path;
            _surface = (GraphicsSurface)fs.GetSurface();
            _surface.Flowsheet = _flowsheet;

            // the floating property tables and the anchored lists draw nothing for an object
            // type that has no visible properties configured; the WinForms UI seeds them when
            // a flowsheet is created, so do the same here
            DWSIM.UI.Desktop.Editors.FlowsheetObjectTypes.EnsureDefaults(_flowsheet);

            WireEngineSurface(_surface);
            MaterialStreamsPanel.SetFlowsheet(fs);
            ResultsPanel.SetFlowsheet(fs);
            IntegratorPanel.SetFlowsheet(fs);
            DynManagerPanel.SetFlowsheet(fs);
            PopulatePalette(); // re-populate with icons from ObjectList

            SimulationName = fs.Options?.SimulationName ?? "";
            SetStatus("Ready");
            _surface.Center((int)(Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale), (int)(Canvas.Bounds.Height * GlobalSettings.Settings.DpiScale));
            _surface.ZoomAll((int)(Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale), (int)(Canvas.Bounds.Height * GlobalSettings.Settings.DpiScale));
            Canvas.Refresh();
            UpdateResultsPanel();
            LoadFlowsheetExtensions();
            LoadFlowsheetPlugins();
        }
        finally
        {
            dlg.Finish();
        }
    }

    // -------------------------------------------------------------------------
    // Script editor
    // -------------------------------------------------------------------------

    private void OpenScriptEditor()
    {
        var editor = new ScriptEditorWindow();

        // the scripts belong to the simulation, so the manager edits them in place and they are
        // written to the file with everything else
        if (_flowsheet != null) editor.SetFlowsheet(_flowsheet);

        editor.RunRequested += (_, script) => RunScript(editor, script, background: false);
        editor.RunAsyncRequested += (_, script) => RunScript(editor, script, background: true);

        editor.StopRequested += (_, _) =>
        {
            DWSIM.GlobalSettings.Settings.CalculatorStopRequested = true;
        };

        editor.Show(HostWindow);
    }

    /// <summary>
    /// Runs a script of the simulation, sending whatever it prints and whatever the flowsheet
    /// reports while it runs to the manager's output pane.
    /// </summary>
    private void RunScript(ScriptEditorWindow editor, DWSIM.Interfaces.IScript script, bool background)
    {
        if (_flowsheet == null)
        {
            editor.AppendOutput("A simulation isn't loaded.");
            editor.NotifyRunCompleted();
            return;
        }

        Task.Run(() =>
        {
            var sb = new StringBuilder();

            // IronPython writes through the flowsheet log, which reports on OnMessage; only
            // Python.NET prints to the console, so that is the one worth redirecting, and
            // redirecting it for both would show every line twice
            var console = script.PythonInterpreter == DWSIM.Interfaces.Enums.Scripts.Interpreter.Python_NET;

            var prevOut = Console.Out;
            using var sw = new StringWriter(sb);
            if (console) Console.SetOut(sw);

            Action<string> prevMsg = _flowsheet.OnMessage!;
            _flowsheet.OnMessage = msg =>
            {
                sb.AppendLine(msg);
                prevMsg?.Invoke(msg);
            };

            try
            {
                if (background) _flowsheet.RunScriptAsync(script.ID);
                else _flowsheet.RunScript(script.ID);
            }
            catch (Exception ex)
            {
                sb.AppendLine($"Error: {ex.Message}");
            }
            finally
            {
                _flowsheet.OnMessage = prevMsg;
                if (console) Console.SetOut(prevOut);
            }

            var output = sb.ToString();

            Dispatcher.UIThread.Post(() =>
            {
                if (!string.IsNullOrEmpty(output)) editor.AppendOutput(output);
                editor.NotifyRunCompleted();
                AppendLog(L10n.T("Script execution complete."));
            });
        });
    }

    // Public entry points used by MainWindow and command-line bootstrap
    public Task NewAsync()    => NewSimulationAsync();

    /// <summary>Creates the simulation without the setup wizard, for the hosts that open it themselves.</summary>
    public Task NewWithoutWizardAsync() => NewSimulationAsync(showWizard: false);
    public Task LoadAsync(string path) => LoadSimulationAsync(path);

    private async Task NewSimulationAsync(bool showWizard = true)
    {
        var fs = new AvaloniaFlowsheet();
        fs.OnLogMessage = (msg, type, eid) => AppendLog(msg, type, eid);
        fs.OnUpdateInterface = () =>
        {
            Canvas.Refresh();
            // open object editors hold live grids; this is the engine's post-solve signal
            DWSIM.UI.Desktop.Editors.MaterialStreamTabbedEditor.RefreshAll();
            _watchPanel.RefreshValues();
        };
        fs.OnUpdateOpenEditForms = RefreshSelectedObjectEditor;
        fs.OnCloseOpenEditForms = CloseAllEditors;
        // an extension asking for a page from a local server gets a docked panel here
        fs.OnWebPanelRequested = ShowWebPanel;
        // the assistant asks what the user is working on, to fit its suggestions to it
        fs.OnGetUIContext = GetUIContext;

        var dlg = new LoadingDialog("New Simulation", "Loading databases...");
        dlg.Show(HostWindow);

        try
        {
            await Task.Run(() => fs.Initialize());
        }
        finally
        {
            dlg.Finish();
        }

        _flowsheet = fs;
        _watchPanel.SetFlowsheet(fs);
        _surface = (GraphicsSurface)fs.GetSurface();
        _surface.Flowsheet = _flowsheet;

        // the floating property tables and the anchored lists draw nothing for an object
        // type that has no visible properties configured; the WinForms UI seeds them when
        // a flowsheet is created, so do the same here
        DWSIM.UI.Desktop.Editors.FlowsheetObjectTypes.EnsureDefaults(_flowsheet);

        WireEngineSurface(_surface);
        WireSpreadsheet(fs);
        MaterialStreamsPanel.SetFlowsheet(fs);
        ResultsPanel.SetFlowsheet(fs);
        IntegratorPanel.SetFlowsheet(fs);
        DynManagerPanel.SetFlowsheet(fs);
        PopulatePalette(); // re-populate with icons from ObjectList

        ApplyPreferredUnitSystem(fs);

        CloseAllEditors();
        SimulationName = "";
        SetStatus("Ready");
        Canvas.Refresh();
        UpdateResultsPanel();
        LoadFlowsheetExtensions();
        LoadFlowsheetPlugins();
        AppendLog(L10n.T("New simulation created."));

        if (showWizard)
        {
            var wizard = new SimulationSetupWizard(fs)
            {
                ZoomToFit = () => { Canvas.Refresh(); ZoomFit(); },
                OpenExample = HostWindow is MainWindow mw ? path => mw.ReplaceDocument(this, path) : null
            };
            wizard.Show();
        }
    }

    /// <summary>
    /// Puts the files stored inside the simulation (File Explorer, scripts, recordings) into the saved
    /// archive as the .db entry that LoadZippedXML reads back.
    /// </summary>
    private void AddStoredFiles(ZipArchive zip)
    {
        var db = _flowsheet?.FileDatabaseProvider;
        if (db == null || !db.IsDatabaseLoaded || db.GetFiles().Count == 0) return;
        var dbfile = Path.ChangeExtension(Path.GetTempFileName(), "db");
        try
        {
            db.ExportDatabase(dbfile);
            if (File.Exists(dbfile)) zip.CreateEntryFromFile(dbfile, Path.GetFileName(dbfile), CompressionLevel.Optimal);
        }
        finally
        {
            try { File.Delete(dbfile); } catch { }
        }
    }

    private async Task SaveSimulationAsync(string path)
    {
        if (_flowsheet == null) return;

        SetStatus("Saving...");
        AppendLog(L10n.T("Saving to {0}...", Path.GetFileName(path)));

        // the flowsheet picture shown by the welcome screens, drawn here on the UI thread
        byte[]? preview = null;
        try
        {
            preview = _surface?.RenderThumbnailPng(DWSIM.SharedClasses.FlowsheetFileInfo.PreviewMaxWidth,
                                                   DWSIM.SharedClasses.FlowsheetFileInfo.PreviewMaxHeight);
        }
        catch { }

        try
        {
            await Task.Run(() =>
            {
                var xdoc = _flowsheet.SaveToXML();

                var ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".dwxmz" || ext == ".zip")
                {
                    var xmlfile = Path.ChangeExtension(Path.GetTempFileName(), "xml");
                    try
                    {
                        xdoc.Save(xmlfile);
                        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
                        zip.CreateEntryFromFile(xmlfile, Path.GetFileName(xmlfile),
                            CompressionLevel.Optimal);
                        AddStoredFiles(zip);
                        if (preview != null)
                        {
                            // PNG is compressed already
                            var entry = zip.CreateEntry(DWSIM.SharedClasses.FlowsheetFileInfo.PreviewEntryName,
                                                        CompressionLevel.NoCompression);
                            using var es = entry.Open();
                            es.Write(preview, 0, preview.Length);
                        }
                    }
                    finally
                    {
                        try { File.Delete(xmlfile); } catch { }
                    }
                }
                else
                {
                    xdoc.Save(path);
                }

                _flowsheet.FilePath = path;
                _flowsheet.Options.FilePath = path;
            });

            // Saving does not rename a flowsheet the user has named. A flowsheet that was never named
            // adopts the file name (without extension) as its name on the first save. Either way the
            // title bar is refreshed so it picks up the new file path after the flowsheet name.
            if (string.IsNullOrWhiteSpace(SimulationName))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (_flowsheet.Options != null) _flowsheet.Options.SimulationName = name;
                SimulationName = name;
            }
            else
            {
                TitleChanged?.Invoke(this, EventArgs.Empty);
            }
            AppendLog(L10n.T("Saved to {0}.", Path.GetFileName(path)));
            SetStatus("Ready");
            RecentFilesManager.Add(path);
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Save error: {0}", ex.Message));
            SetStatus("Save failed.");
        }
    }

    private async Task SaveAsAsync()
    {
        if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }

        var topLevel = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("No top level");

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save DWSIM Simulation",
            DefaultExtension = "dwxmz",
            SuggestedFileName = SimulationName,
            FileTypeChoices = new[]
            {
                new FilePickerFileType("DWSIM Simulation (compressed)") { Patterns = new[] { "*.dwxmz" } },
                new FilePickerFileType("DWSIM Simulation (XML)")        { Patterns = new[] { "*.dwxml" } },
            }
        });

        if (file == null) return;
        var path = file.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        await SaveSimulationAsync(path);
    }

    private Task SolveAsync() => SolveAsync(customOrder: false);

    private async Task SolveAsync(bool customOrder)
    {
        if (_flowsheet == null)
        {
            AppendLog(L10n.T("A simulation isn't loaded."));
            return;
        }

        SetStatus(customOrder ? L10n.T("Solving (custom order)...") : L10n.T("Solving..."));
        AppendLog(customOrder ? L10n.T("Solve started (custom calculation order).") : L10n.T("Solve started."));
        DWSIM.GlobalSettings.Settings.CalculatorStopRequested = false;

        var dlg = new LoadingDialog("Solving Flowsheet", "Running calculation order. This may take a while for large flowsheets.");
        dlg.Show(HostWindow);

        try
        {
            List<Exception> errors;
            if (customOrder)
                errors = await Task.Run(() => _flowsheet.RequestCalculationAndWait());
            else
                errors = await Task.Run(() => _flowsheet.RequestCalculationAndWait());

            if (errors.Count == 0)
            {
                AppendLog(L10n.T("Solve complete."));
                SetStatus("Ready");
            }
            else
            {
                foreach (var ex in errors)
                    AppendLog(L10n.T("Error: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
                SetStatus("Solve finished with errors.");
            }
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Solver exception: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
            SetStatus("Solver error.");
        }
        finally
        {
            dlg.Finish();
            Canvas.Refresh();
            UpdateResultsPanel();
            SolveRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WireEngineSurface(GraphicsSurface surface)
    {
        // the toolbar toggles and the state selector belong to the flowsheet being opened
        BtnCalculatorActive.IsChecked = DWSIM.GlobalSettings.Settings.CalculatorActivated;
        MenuCalculatorActive.IsChecked = BtnCalculatorActive.IsChecked.GetValueOrDefault();
        BtnDynamicsMode.IsChecked = _flowsheet?.DynamicMode ?? false;
        ShowSolverStrategy();
        RefreshStoredSolutions();

        // the engine places the floating tables against its own idea of the viewport size,
        // which otherwise stays at the 1024x768 default
        void SyncSurfaceSize()
        {
            var size = Canvas.DeviceSize;
            if (size.Width > 0 && size.Height > 0)
                surface.Size = new SkiaSharp.SKSize(size.Width, size.Height);
        }

        Canvas.SizeChanged += (_, _) => SyncSurfaceSize();
        SyncSurfaceSize();

        PaintCallback = (surf, _) =>
        {
            SyncSurfaceSize();
            // the stream colour legend is drawn in screen space at the bitmap's own density
            surface.OverlayScale = (float)Canvas.PixelsPerDip;
            // the padlocks of locked objects show on screen only, never in exported images
            surface.DrawLockMarkers = true;
            try { surface.UpdateSurface(surf); }
            finally { surface.DrawLockMarkers = false; }
        };

        // the layout is recorded once per drag, just before the first move, so a drag is one undo step
        var pointerDown = false;
        var dragRecorded = false;

        InputPressCallback = (x, y) =>
        {
            pointerDown = true;
            dragRecorded = false;
            surface.InputPress(x, y);
        };

        InputReleaseCallback = () =>
        {
            pointerDown = false;
            surface.InputRelease();
            LastClickedObjectName = surface.SelectedObject?.Name;
        };

        InputMoveCallback = (x, y) =>
        {
            if (pointerDown && !dragRecorded && !surface.ControlPanelMode && surface.SelectedObject != null &&
                surface.SelectedObjects.Values.Any(o => !surface.IsPositionLocked(o)))
            {
                dragRecorded = true;
                try { _flowsheet?.RegisterSnapshot(DWSIM.Interfaces.Enums.SnapshotType.ObjectLayout); } catch { }
            }
            surface.InputMove(x, y);
            Canvas.Refresh();
        };

        ChkLockLayout.IsChecked = surface.LockLayout;
        var opts = _flowsheet?.FlowsheetOptions;
        surface.ShowGrid = opts?.FlowsheetDisplayGrid ?? false;
        surface.SnapToGrid = opts?.FlowsheetSnapToGrid ?? false;
        ChkDrawGrid.IsChecked = surface.ShowGrid;
        ChkSnapToGrid.IsChecked = surface.SnapToGrid;

        WheelCallback = (delta, px, py, cw, ch) =>
        {
            surface.Zoom = Math.Clamp(surface.Zoom + (float)(delta > 0 ? 0.1 : -0.1), 0.1f, 10f);
            Canvas.Refresh();
        };

        // Wire the Avalonia editor factory so clicking a flowsheet object
        // shows its properties panel populated by the real engine data.
        var factory = new DWSIM.UI.Desktop.Editors.AvaloniaEditorFactory(_flowsheet!);
        // an annotation changes nothing in the process, so editing one only has to repaint
        factory.RedrawRequested = () => Canvas.Refresh();
        EditorDescriptorFactory = factory.CreateDescriptor;
    }

    // -------------------------------------------------------------------------
    // Spreadsheet wiring
    // -------------------------------------------------------------------------

    /// <summary>
    /// Create the SpreadsheetPanel, point SpreadsheetGrid at it, and wire
    /// flowsheet callbacks so the engine can evaluate/read spreadsheet data.
    /// </summary>
    private void WireSpreadsheet(AvaloniaFlowsheet fs)
    {
        _spreadsheet = new SpreadsheetPanel(fs);

        // Replace the Spreadsheet document tab content with the grid and its toolbar. The map by
        // id has to point at it as well, or a layout restored from the file puts the empty
        // placeholder grid back into the tab.
        if (_dockFactory != null)
        {
            var spreadsheet = new SpreadsheetToolbar(_spreadsheet, fs);
            _dockFactory.ContentById["Spreadsheet"] = spreadsheet;
            if (_dockFactory.SpreadsheetDocument != null)
                _dockFactory.SpreadsheetDocument.Content = spreadsheet;
        }

        // Spreadsheet context menu (Import Data, Export Data, Create Chart)
        SetupSpreadsheetContextMenu(fs);

        // Wire engine callbacks for data retrieval
        fs.RetrieveSpreadsheetData = range =>
        {
            try { return _spreadsheet.GetDataFromRange(range); }
            catch { return new System.Collections.Generic.List<string[]>(); }
        };
        fs.RetrieveSpreadsheetFormat = range =>
        {
            try { return _spreadsheet.GetFormatFromRange(range); }
            catch { return new System.Collections.Generic.List<string[]>(); }
        };

        // LoadSpreadsheetData callback - invoked by engine during LoadFromXML/LoadZippedXML.
        // Runs on a background thread, so dispatch UI work to the Avalonia UI thread.
        fs.LoadSpreadsheetData = xdoc =>
        {
            try
            {
                var root = xdoc.Element("DWSIM_Simulation_Data");
                var spreadsheetEl = root?.Element("Spreadsheet");
                if (spreadsheetEl == null) return;

                var rgfEl = spreadsheetEl.Element("RGFData");
                if (rgfEl != null && !string.IsNullOrEmpty(rgfEl.Value))
                {
                    // RGF format: JSON dictionary of worksheet name -> RGF XML JSON
                    var sdict = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(rgfEl.Value);
                    if (sdict != null && sdict.Count > 0)
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            _spreadsheet.Grid.RemoveWorksheet(0);
                            _spreadsheet.Loaded = false;
                            // every worksheet exists before any is loaded: LoadRGF drops a formula that
                            // refers to a worksheet stored later in the file, and the cell kept its saved value
                            var sheets = new Dictionary<string, Worksheet>();
                            foreach (var item in sdict)
                                sheets[item.Key] = _spreadsheet.Grid.NewWorksheet(item.Key);
                            foreach (var item in sdict)
                            {
                                try
                                {
                                    var sheet = sheets[item.Key];
                                    var xmldoc = Newtonsoft.Json.JsonConvert.DeserializeXmlNode(
                                        DWSIM.Automation.Flowsheet2.DefaultSheetFont(item.Value));
                                    var tmpfile = DWSIM.SharedClasses.Utility.GetTempFileName();
                                    xmldoc!.Save(tmpfile);
                                    sheet.LoadRGF(tmpfile);
                                    System.IO.File.Delete(tmpfile);
                                }
                                catch { }
                            }
                            _spreadsheet.Loaded = true;
                            if (_spreadsheet.Grid.Worksheets.Count > 0)
                                _spreadsheet.Grid.CurrentWorksheet = _spreadsheet.Grid.Worksheets[0];
                            // Recalculate every worksheet once the sheets are loaded so a cell that
                            // reads a property or cross-references another cell resolves on opening,
                            // instead of showing the stale/zero value it was saved with until re-touched.
                            _spreadsheet.EvaluateAll();
                        });
                    }
                }
                else
                {
                    // Legacy format: Data1/Data2 pipe-separated strings
                    var data1 = spreadsheetEl.Element("Data1")?.Value ?? "";
                    var data2 = spreadsheetEl.Element("Data2")?.Value ?? "";
                    if (!string.IsNullOrEmpty(data1))
                        _spreadsheet.CopyDT1FromString(data1);
                    if (!string.IsNullOrEmpty(data2))
                        _spreadsheet.CopyDT2FromString(data2);
                    if (!string.IsNullOrEmpty(data1) || !string.IsNullOrEmpty(data2))
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            _spreadsheet.CopyFromDT();
                            _spreadsheet.EvaluateAll();
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog(L10n.T("Spreadsheet load warning: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.Warning);
            }
        };

        // SaveSpreadsheetData callback - invoked by engine during SaveToXML
        // the panel layout travels in the simulation file, in its own section
        fs.SaveLayoutData = xdoc =>
        {
            try
            {
                Dispatcher.UIThread.Invoke(() => DockLayoutState.Save(xdoc, _dockLayout));
            }
            catch (Exception ex)
            {
                AppendLog(L10n.T("Could not store the panel layout: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.Warning);
            }
        };

        fs.LoadLayoutData = xdoc =>
        {
            try
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var restored = DockLayoutState.Load(xdoc);
                    if (restored == null || _dockLayout == null) return;

                    // Apply the saved split proportions onto the live layout instead of swapping the
                    // whole tree in. Replacing the layout detaches every panel control, and the canvas
                    // and web view do not survive that, so a file saved by this UI reopened with all
                    // panels blank (issue #72). The layout is fixed and a hidden panel is a proportion
                    // of zero, so the proportions restore the whole arrangement without a detach.
                    DockLayoutState.ApplyProportions(_dockLayout, restored);
                });
            }
            catch (Exception ex)
            {
                AppendLog(L10n.T("Could not restore the panel layout, keeping the default one: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.Warning);
            }
        };

        fs.SaveSpreadsheetData = xdoc =>
        {
            try
            {
                var root = xdoc.Element("DWSIM_Simulation_Data");
                if (root == null) return;

                root.Add(new System.Xml.Linq.XElement("Spreadsheet"));
                root.Element("Spreadsheet")!.Add(new System.Xml.Linq.XElement("RGFData"));

                Dispatcher.UIThread.Invoke(() =>
                {
                    var sdict = new Dictionary<string, string>();
                    foreach (var sheet in _spreadsheet.Grid.Worksheets)
                    {
                        var tmpfile = DWSIM.SharedClasses.Utility.GetTempFileName();
                        sheet.SaveRGF(tmpfile);
                        var xmldoc = new System.Xml.XmlDocument();
                        xmldoc.Load(tmpfile);
                        sdict.Add(sheet.Name, Newtonsoft.Json.JsonConvert.SerializeXmlNode(xmldoc));
                        System.IO.File.Delete(tmpfile);
                    }
                    root.Element("Spreadsheet")!.Element("RGFData")!.Value =
                        Newtonsoft.Json.JsonConvert.SerializeObject(sdict);
                });
            }
            catch (Exception ex)
            {
                AppendLog(L10n.T("Spreadsheet save warning: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.Warning);
            }
        };
    }

    // -------------------------------------------------------------------------
    // Spreadsheet context menu
    // -------------------------------------------------------------------------

    private void SetupSpreadsheetContextMenu(AvaloniaFlowsheet fs)
    {
        if (_spreadsheet == null) return;

        var menuImport = new MenuItem { Header = "Import Data (GETPROPVAL)", Icon = IconHelper.MIcon("⬇") }; // down arrow
        var menuExport = new MenuItem { Header = "Export Data (SETPROPVAL)", Icon = IconHelper.MIcon("⬆") }; // up arrow

        menuImport.Click += async (_, _) =>
        {
            var dlg = new PropertySelectorDialog(fs);
            await dlg.ShowDialog(HostWindow);
            if (!dlg.Confirmed || dlg.SelectedObjectId == null || dlg.SelectedPropertyKey == null) return;

            var ws = _spreadsheet.Grid.CurrentWorksheet;
            var cell = ws.Cells[ws.SelectionRange.StartPos];
            var units = dlg.SelectedUnit ?? "";
            cell.Formula = SpreadsheetPanel.FormulaCall("GETPROPVAL",
                dlg.SelectedObjectId, dlg.SelectedPropertyKey, units);
        };

        menuExport.Click += async (_, _) =>
        {
            var dlg = new PropertySelectorDialog(fs);
            await dlg.ShowDialog(HostWindow);
            if (!dlg.Confirmed || dlg.SelectedObjectId == null || dlg.SelectedPropertyKey == null) return;

            var ws = _spreadsheet.Grid.CurrentWorksheet;
            var scell = ws.Cells[ws.SelectionRange.StartPos];
            var currdata = scell.Formula ?? scell.Data?.ToString() ?? "";
            var units = dlg.SelectedUnit ?? "";
            scell.Formula = SpreadsheetPanel.FormulaCall("SETPROPVAL",
                dlg.SelectedObjectId, dlg.SelectedPropertyKey, currdata, units);
        };

        var contextMenu = new ContextMenu();
        contextMenu.Items.Add(menuImport);
        contextMenu.Items.Add(menuExport);

        _spreadsheet.Grid.ContextMenu = contextMenu;
    }

    // -------------------------------------------------------------------------
    // Log / status helpers
    // -------------------------------------------------------------------------

    private void ShowSolverStrategy()
    {
        var strategy = _flowsheet?.FlowsheetOptions.SolverStrategy ?? Interfaces.Enums.SolverStrategy.SequentialModular;
        MenuStrategySequential.IsChecked = strategy == Interfaces.Enums.SolverStrategy.SequentialModular;
        MenuStrategySimultaneous.IsChecked = strategy == Interfaces.Enums.SolverStrategy.Simultaneous;
        MenuStrategyAuto.IsChecked = strategy == Interfaces.Enums.SolverStrategy.Auto;
    }

    private void SetSolverStrategy(Interfaces.Enums.SolverStrategy strategy)
    {
        if (_flowsheet == null) { ShowSolverStrategy(); return; }
        _flowsheet.FlowsheetOptions.SolverStrategy = strategy;
        ShowSolverStrategy();
        if (strategy != Interfaces.Enums.SolverStrategy.SequentialModular &&
            DWSIM.FlowsheetSolver.FlowsheetSolver.ResolveFlowsheetSolver(_flowsheet) == null &&
            DWSIM.FlowsheetSolver.FlowsheetSolver.FlowsheetSolvers.Count == 0 &&
            !_flowsheet.ExternalSolvers.Values.Any(es => es is Interfaces.IExternalFlowsheetSolver))
        {
            AppendLog(L10n.T("Solver strategy set, but a flowsheet solver isn't installed: the sequential solver will run until one is."),
                      Interfaces.IFlowsheet.MessageType.Warning);
        }
        else
        {
            AppendLog(L10n.T("Solver strategy: {0}.", strategy));
        }
    }

    public void AppendLog(string message)
    {
        AppendLog(message, DWSIM.Interfaces.IFlowsheet.MessageType.Information);
    }

    /// <summary>The engine reports through here: the kind of message and the exception, if any.</summary>
    public void AppendLog(string message, DWSIM.Interfaces.IFlowsheet.MessageType type,
                          string exceptionId = "")
    {
        if (Dispatcher.UIThread.CheckAccess())
            LogList.Add(message, type, exceptionId);
        else
            Dispatcher.UIThread.Post(() => LogList.Add(message, type, exceptionId));
    }

    // The bottom status bar (Ready / Zoom) was removed to give the canvas more room; these remain as
    // no-ops so callers (zoom, status updates) do not have to change. Zoom is on the view toolbar.
    public void SetStatus(string text) { }

    public void SetZoom(float zoom) { }

    // -------------------------------------------------------------------------
    // Menu icons
    // -------------------------------------------------------------------------

    private void WireMenuIcons()
    {
        // File
        IconHelper.Set(MenuNew,    "\U0001F4C4"); // page
        IconHelper.Set(MenuOpen,   "\U0001F4C2"); // open folder
        IconHelper.Set(MenuSave,   "\U0001F4BE"); // floppy
        IconHelper.Set(MenuSaveAs, "\U0001F4BE");
        IconHelper.Set(MenuSolve,       "▶");
        IconHelper.Set(MenuSolveCustom, "⏩");
        IconHelper.Set(MenuStop,        "⏹");
        IconHelper.Set(MenuClose,  "✖");      // heavy X

        // Edit
        IconHelper.Set(MenuUndo,   "↩");      // left hook arrow
        IconHelper.Set(MenuRedo,   "↪");      // right hook arrow
        IconHelper.Set(MenuCut,    "✂");      // scissors
        IconHelper.Set(MenuCopy,   "\U0001F4CB");  // clipboard
        IconHelper.Set(MenuPaste,  "\U0001F4CC");  // pushpin
        IconHelper.Set(MenuClone,  "❐");      // copy squares
        IconHelper.Set(MenuSelectAll, "☐");   // ballot box
        IconHelper.Set(MenuInvertSelection, "↔"); // left-right arrow
        IconHelper.Set(MenuDeselectAll, "☒"); // ballot box with X
        IconHelper.Set(MenuDelete, "\U0001F5D1");  // waste basket
        IconHelper.Set(MenuDisconnectAll, "⛓"); // chains
        IconHelper.Set(MenuAddObject, "➕");   // plus
        IconHelper.Set(MenuSimSettings, "⚙"); // gear
        IconHelper.Set(MenuGlobalSettings, "\U0001F527"); // wrench

        // Solver

        // Dynamics
        IconHelper.Set(MenuDynamicsToggle, "⚡");
        IconHelper.Set(MenuDynWizard,      "\U0001F9ED"); // compass
        IconHelper.Set(MenuDynManager,     "\U0001F4CA"); // chart
        IconHelper.Set(MenuDynIntegrator,  "⏱");     // stopwatch
        IconHelper.Set(MenuDynPIDTuning,   "\U0001F39B"); // control knobs
        IconHelper.Set(MenuDepressurization, "📉"); // chart decreasing
        IconHelper.Set(MenuColumnInternals, "🗼"); // tower

        // View
        IconHelper.Set(MenuShowEditor,     "\U0001F4DD"); // memo
        IconHelper.Set(MenuShowPalette,    "\U0001F3A8"); // palette
        IconHelper.Set(MenuShowResults,    "\U0001F4C3"); // page with curl
        IconHelper.Set(MenuShowSubToolbar, "\U0001F527"); // wrench
        IconHelper.Set(MenuCloseAllEditors, "✖");
        IconHelper.Set(MenuZoomIn,   "\U0001F50D"); // magnifying glass
        IconHelper.Set(MenuZoomOut,  "\U0001F50D");
        IconHelper.Set(MenuZoomFit,  "⬜");     // white large square
        IconHelper.Set(MenuZoomReset,"1⃣"); // 1 keycap

        // Tools
        IconHelper.Set(MenuSensitivity,    "\U0001F4C8"); // chart increasing
        IconHelper.Set(MenuOptimizer,      "\U0001F3AF"); // target
        IconHelper.Set(MenuPropertyChart,  "\U0001F4CA"); // bar chart
        IconHelper.Set(MenuBalance,        "⚖");     // scales
        IconHelper.Set(MenuFlowsheetCheck, "✅");  // check mark button
        IconHelper.Set(MenuInspector,      "\U0001F50E"); // magnifying glass right
        IconHelper.Set(MenuCreateCompound, "\U0001F9EA"); // test tube
        IconHelper.Set(MenuPolymerChar,    "\U0001F9EC"); // dna (polymer chains)
        IconHelper.Set(MenuScripts,        "\U0001F4DC"); // scroll
        IconHelper.Set(MenuReactions,      "⚗");     // alembic
        IconHelper.Set(MenuUOExtManager,   "\U0001F50C"); // plug

        // Utilities
        IconHelper.Set(MenuUtilTCP, "\U0001F4D0"); // triangular ruler
        IconHelper.Set(MenuUtilPE,  "\U0001F4C8");
        IconHelper.Set(MenuUtilBE,  "\U0001F4C8");

        // Results
        IconHelper.Set(MenuMarkdownReport, "\U0001F4DD"); // memo

        // Help
        IconHelper.Set(MenuHelpHtml,    "\U0001F4D6"); // open book
        IconHelper.Set(MenuHelpSupport, "❤");     // heart
        IconHelper.Set(MenuHelpBug,     "\U0001F41B"); // bug
        IconHelper.Set(MenuHelpWebsite, "\U0001F310"); // globe
        IconHelper.Set(MenuAbout,       "ℹ");     // info
    }

    // -------------------------------------------------------------------------
    // Toolbar wiring
    // -------------------------------------------------------------------------

    private void WireToolbar()
    {
        BtnSave.Click += (_, _) => MenuSave.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnSimSettings.Click += (_, _) => MenuSimSettings.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnUndo.Click += (_, _) => MenuUndo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnRedo.Click += (_, _) => MenuRedo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnZoomIn.Click += (_, _) => ZoomIn();
        BtnZoomOut.Click += (_, _) => ZoomOut();
        BtnZoomFit.Click += (_, _) => ZoomFit();
        BtnZoomReset.Click += (_, _) => ZoomReset();

        BtnDelete.Click += (_, _) => HandleDelete();
        BtnConnect.IsCheckedChanged += (_, _) =>
        {
            _connectMode = BtnConnect.IsChecked.GetValueOrDefault();
            if (_connectMode)
                SetStatus("Connect mode: click the source object");
            else
                ExitConnectMode();
        };

        // the toggle shows the saved setting; the solver itself runs sequentially while the inspector is on
        BtnInspector.IsChecked = DWSIM.GlobalSettings.Settings.InspectorEnabled;
        BtnInspector.IsCheckedChanged += (_, _) =>
        {
            if (_syncingInspectorToggle) return;
            var enabled = BtnInspector.IsChecked.GetValueOrDefault();
            DWSIM.GlobalSettings.Settings.InspectorEnabled = enabled;
            AppendLog(enabled ? L10n.T("Inspector enabled.") : L10n.T("Inspector disabled."));
            GlobalSettingsChanged?.Invoke();
        };
        GlobalSettingsChanged += SyncInspectorToggle;
    }

    private bool _syncingInspectorToggle;

    /// <summary>Raised by whoever changes a global setting from a window (preferences, inspector), so every
    /// open flowsheet view can refresh the toolbar state it mirrors.</summary>
    public static event Action? GlobalSettingsChanged;

    public static void NotifyGlobalSettingsChanged() => GlobalSettingsChanged?.Invoke();

    private void SyncInspectorToggle()
    {
        var enabled = DWSIM.GlobalSettings.Settings.InspectorEnabled;
        if (BtnInspector.IsChecked == enabled) return;
        _syncingInspectorToggle = true;
        try { BtnInspector.IsChecked = enabled; }
        finally { _syncingInspectorToggle = false; }
    }

    // -------------------------------------------------------------------------
    // Sub-toolbar (grid, snap, alignment, search)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Toolbar buttons that mirror the WinForms groups: the settings shortcuts, the calculator
    /// and dynamic mode toggles, and the flowsheet state store.
    /// </summary>
    private void WireToolbarGroups()
    {
        BtnUnitOpsExt.Click += (_, _) => MenuUOExtManager.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnDynManager.Click += (_, _) => MenuDynManager.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BtnDynIntegrator.Click += (_, _) => MenuDynIntegrator.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        BtnCalculatorActive.IsChecked = DWSIM.GlobalSettings.Settings.CalculatorActivated;
        MenuCalculatorActive.IsChecked = BtnCalculatorActive.IsChecked.GetValueOrDefault();
        BtnCalculatorActive.IsCheckedChanged += (_, _) =>
        {
            var on = BtnCalculatorActive.IsChecked.GetValueOrDefault();
            DWSIM.GlobalSettings.Settings.CalculatorActivated = on;
            MenuCalculatorActive.IsChecked = on;
            AppendLog(on ? L10n.T("Flowsheet calculator activated.") : L10n.T("Flowsheet calculator deactivated."));
        };
        MenuCalculatorActive.Click += (_, _) =>
            BtnCalculatorActive.IsChecked = MenuCalculatorActive.IsChecked;

        MenuSolve.Click += async (_, _) => await SolveAsync();
        MenuSolveCustom.Click += async (_, _) => await SolveAsync(customOrder: true);
        MenuStop.Click += (_, _) => BtnStop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        BtnDynamicsMode.IsCheckedChanged += (_, _) =>
        {
            if (_flowsheet == null) return;
            if (_flowsheet.DynamicMode == BtnDynamicsMode.IsChecked.GetValueOrDefault()) return;
            MenuDynamicsToggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        };

        BtnStoreSolution.Click += (_, _) =>
        {
            if (_flowsheet == null) return;
            var id = "State " + (_flowsheet.StoredSolutions.Count + 1) + " (" + DateTime.Now.ToString("HH:mm:ss") + ")";
            _flowsheet.StoredSolutions.Add(id, _flowsheet.GetProcessData());
            RefreshStoredSolutions();
            CbStoredSolutions.SelectedItem = id;
            AppendLog(L10n.T("Stored the current flowsheet state as '{0}'.", id));
        };

        BtnLoadSolution.Click += (_, _) =>
        {
            if (_flowsheet == null || CbStoredSolutions.SelectedItem is not string id) return;
            if (!_flowsheet.StoredSolutions.ContainsKey(id)) return;
            _flowsheet.LoadProcessData(_flowsheet.StoredSolutions[id]);
            _flowsheet.UpdateInterface();
            Canvas.Refresh();
            AppendLog(L10n.T("Restored the flowsheet state '{0}'.", id));
        };

        BtnDeleteSolution.Click += (_, _) =>
        {
            if (_flowsheet == null || CbStoredSolutions.SelectedItem is not string id) return;
            _flowsheet.StoredSolutions.Remove(id);
            RefreshStoredSolutions();
            AppendLog(L10n.T("Removed the flowsheet state '{0}'.", id));
        };
    }

    /// <summary>Repopulates the stored state selector from the flowsheet.</summary>
    private void RefreshStoredSolutions()
    {
        var selected = CbStoredSolutions.SelectedItem as string;
        var items = _flowsheet == null ? new List<string>() : _flowsheet.StoredSolutions.Keys.ToList();
        CbStoredSolutions.ItemsSource = items;
        if (selected != null && items.Contains(selected)) CbStoredSolutions.SelectedItem = selected;
        else if (items.Count > 0) CbStoredSolutions.SelectedIndex = 0;
    }

    private void WireSubToolbar()
    {
        // stored in the flowsheet options, so they are saved with the file
        ChkDrawGrid.IsCheckedChanged += (_, _) =>
        {
            var on = ChkDrawGrid.IsChecked.GetValueOrDefault();
            if (_surface != null) _surface.ShowGrid = on;
            if (_flowsheet != null) _flowsheet.FlowsheetOptions.FlowsheetDisplayGrid = on;
            Canvas.Refresh();
        };

        ChkSnapToGrid.IsCheckedChanged += (_, _) =>
        {
            var on = ChkSnapToGrid.IsChecked.GetValueOrDefault();
            if (_surface != null) _surface.SnapToGrid = on;
            if (_flowsheet != null) _flowsheet.FlowsheetOptions.FlowsheetSnapToGrid = on;
        };

        ChkMultiSelect.IsCheckedChanged += (_, _) =>
        {
            if (_surface != null)
                _surface.MultiSelectMode = ChkMultiSelect.IsChecked.GetValueOrDefault();
        };

        // stored in the flowsheet options, so it is saved with the file
        ChkLockLayout.IsCheckedChanged += (_, _) =>
        {
            if (_surface == null) return;
            var locked = ChkLockLayout.IsChecked.GetValueOrDefault();
            if (_surface.LockLayout == locked) return;
            _surface.LockLayout = locked;
            Canvas.Refresh();
            AppendLog(locked ? L10n.T("Layout locked: objects cannot be moved.") : L10n.T("Layout unlocked."));
        };

        // Alignment buttons
        BtnAlignLeft.Click   += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Lefts);
        BtnAlignCenter.Click += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Centers);
        BtnAlignRight.Click  += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Rights);
        BtnAlignTop.Click    += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Tops);
        BtnAlignMiddle.Click += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Middles);
        BtnAlignBottom.Click += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.Bottoms);
        BtnEqualizeH.Click   += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.EqualizeHorizontal);
        BtnEqualizeV.Click   += (_, _) => AlignSelected(GraphicsSurface.AlignDirection.EqualizeVertical);

        // Search
        TbSearch.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Return) SearchObject(TbSearch.Text);
        };
    }

    private void AlignSelected(GraphicsSurface.AlignDirection direction)
    {
        if (_surface == null) return;
        try
        {
            _surface.AlignSelectedObjects(direction);
            Canvas.Refresh();
        }
        catch (Exception ex) { AppendLog(L10n.T("Align error: {0}", ex.Message)); }
    }

    private void SearchObject(string? query)
    {
        if (string.IsNullOrWhiteSpace(query) || _surface == null || _flowsheet == null) return;

        foreach (var go in _flowsheet.GraphicObjects.Values)
        {
            if (go.Tag != null && go.Tag.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                var sgo = go as DWSIM.Drawing.SkiaSharp.GraphicObjects.GraphicObject;
                _surface.SelectedObject = sgo;
                // Center view on found object
                if (sgo != null)
                {
                    var cw = (int)Canvas.Bounds.Width;
                    var ch = (int)Canvas.Bounds.Height;
                    if (cw > 0 && ch > 0)
                    {
                        _surface.OffsetAll(
                            -(sgo.X - cw / (2 * _surface.Zoom)),
                            -(sgo.Y - ch / (2 * _surface.Zoom)));
                    }
                }
                Canvas.Refresh();
                AppendLog(L10n.T("Found '{0}'.", go.Tag));
                return;
            }
        }
        AppendLog(L10n.T("Object '{0}' not found.", query));
    }

    /// <summary>
    /// Puts the new simulation in the system of units the settings ask for. A simulation read
    /// from a file keeps the one it was saved with.
    /// </summary>
    private static void ApplyPreferredUnitSystem(AvaloniaFlowsheet fs)
    {
        var preferred = DWSIM.GlobalSettings.Settings.PreferredSystemOfUnits;
        if (string.IsNullOrEmpty(preferred)) return;

        var system = fs.AvailableSystemsOfUnits.FirstOrDefault(x => x.Name == preferred);
        if (system != null) fs.FlowsheetOptions.SelectedUnitSystem = system;
    }

    // -------------------------------------------------------------------------
    // Backup timer
    // -------------------------------------------------------------------------

    private void SetupBackupTimer()
    {
        if (!DWSIM.GlobalSettings.Settings.EnableBackupCopies) return;
        var interval = DWSIM.GlobalSettings.Settings.BackupInterval;
        if (interval <= 0) interval = 5;

        _backupTimer = new System.Timers.Timer(interval * 60 * 1000);
        _backupTimer.Elapsed += (_, _) => Dispatcher.UIThread.Post(SaveBackupCopy);
        _backupTimer.AutoReset = true;
        _backupTimer.Start();
    }

    private void SaveBackupCopy()
    {
        if (_flowsheet == null) return;
        try
        {
            var backupDir = BackupRecoveryWindow.ResolveBackupFolder();
            Directory.CreateDirectory(backupDir);

            var fname = $"backup_{DateTime.Now:yyyyMMdd_HHmmss}_{SimulationName}.dwxmz";
            var path = Path.Combine(backupDir, fname);

            var xdoc = _flowsheet.SaveToXML();
            var xmlfile = Path.ChangeExtension(Path.GetTempFileName(), "xml");
            try
            {
                xdoc.Save(xmlfile);
                using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
                zip.CreateEntryFromFile(xmlfile, Path.GetFileName(xmlfile), CompressionLevel.Optimal);
                AddStoredFiles(zip);
            }
            finally
            {
                try { File.Delete(xmlfile); } catch { }
            }

            System.Diagnostics.Debug.WriteLine($"[Backup] Saved {path}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Backup] Error: {ex.Message}");
        }
    }

    // -------------------------------------------------------------------------
    // Menu wiring
    // -------------------------------------------------------------------------

    private void WireMenus()
    {
        MenuClose.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        MenuAbout.Click += async (_, _) => await ShowAboutDialogAsync();
        MenuDelete.Click += (_, _) => HandleDelete();

        MenuSelectAll.Click += (_, _) =>
        {
            if (_flowsheet == null || _surface == null) return;
            _surface.SelectedObjects.Clear();
            foreach (var obj in _flowsheet.SimulationObjects.Values)
                if (obj.GraphicObject != null)
                    _surface.SelectedObjects[obj.Name] = obj.GraphicObject;
            Canvas.Refresh();
            AppendLog(L10n.T("Selected {0} objects.", _surface.SelectedObjects.Count));
        };

        MenuInvertSelection.Click += (_, _) =>
        {
            if (_flowsheet == null || _surface == null) return;
            var allNames = new HashSet<string>();
            foreach (var obj in _flowsheet.SimulationObjects.Values)
                if (obj.GraphicObject != null) allNames.Add(obj.Name);
            var currentlySelected = new HashSet<string>(_surface.SelectedObjects.Keys);
            _surface.SelectedObjects.Clear();
            foreach (var name in allNames)
            {
                if (!currentlySelected.Contains(name))
                    _surface.SelectedObjects[name] = _flowsheet.SimulationObjects[name].GraphicObject;
            }
            Canvas.Refresh();
        };

        MenuDeselectAll.Click += (_, _) =>
        {
            if (_surface == null) return;
            _surface.SelectedObjects.Clear();
            _surface.SelectedObject = null;
            Canvas.Refresh();
        };

        MenuCut.Click += (_, _) =>
        {
            HandleCopy();
            HandleDelete();
        };

        MenuClone.Click += (_, _) =>
        {
            if (_surface == null || _flowsheet == null) return;
            var obj = _surface.SelectedObject;
            if (obj == null) return;
            var simObj = _flowsheet.SimulationObjects.ContainsKey(obj.Name) ? _flowsheet.SimulationObjects[obj.Name] : null;
            if (simObj == null) return;
            CloneObject(simObj);
        };

        MenuCopy.Click           += (_, _) => HandleCopy();
        MenuPaste.Click          += (_, _) => HandlePaste();
        MenuDisconnectAll.Click  += (_, _) => HandleDisconnectAll();

        // Add Object sub-items
        MenuAddMaterialStream.Click    += (_, _) => AddObjectAtCenter(ObjectType.MaterialStream, "Material Stream");
        MenuAddEnergyStream.Click      += (_, _) => AddObjectAtCenter(ObjectType.EnergyStream, "Energy Stream");
        // annotations have no simulation object behind them and take the other entry point
        MenuAddText.Click              += (_, _) => AddAnnotationAtCenter(ObjectType.GO_Text);
        MenuAddMarkdownText.Click      += (_, _) => AddAnnotationAtCenter(ObjectType.GO_MarkdownText);
        MenuAddRectangle.Click         += (_, _) => AddAnnotationAtCenter(ObjectType.GO_Rectangle);
        MenuAddButton.Click            += (_, _) => AddAnnotationAtCenter(ObjectType.GO_Button);
        MenuAddImage.Click             += async (_, _) => await AddImageAsync();
        MenuAddTable.Click             += (_, _) => AddAnnotationAtCenter(ObjectType.GO_Table);
        MenuAddMasterTable.Click       += (_, _) => AddAnnotationAtCenter(ObjectType.GO_MasterTable);
        MenuAddSpreadsheetTable.Click  += (_, _) => AddAnnotationAtCenter(ObjectType.GO_SpreadsheetTable);
        MenuAddChart.Click             += (_, _) => AddAnnotationAtCenter(ObjectType.GO_Chart);

        // Global Settings
        MenuGlobalSettings.Click += async (_, _) => { await new PreferencesWindow().ShowDialog(HostWindow); GlobalSettingsChanged?.Invoke(); };

        // Solver strategy: which solver takes the flowsheet when Solve is pressed (saved with the simulation)
        MenuStrategySequential.Click += (_, _) => SetSolverStrategy(Interfaces.Enums.SolverStrategy.SequentialModular);
        MenuStrategySimultaneous.Click += (_, _) => SetSolverStrategy(Interfaces.Enums.SolverStrategy.Simultaneous);
        MenuStrategyAuto.Click += (_, _) => SetSolverStrategy(Interfaces.Enums.SolverStrategy.Auto);

        // View: Close All Editors, Sub-Toolbar
        MenuCloseAllEditors.Click += (_, _) => CloseAllEditors();
        MenuShowSubToolbar.Click += (_, _) =>
            SubToolbarGroup.IsVisible = MenuShowSubToolbar.IsChecked;

        // Utilities
        MenuUtilTCP.Click += (_, _) => OpenUtilityWindow(Interfaces.Enums.FlowsheetUtility.TrueCriticalPoint);
        MenuUtilPE.Click  += (_, _) => OpenUtilityWindow(Interfaces.Enums.FlowsheetUtility.PhaseEnvelope);
        MenuUtilBE.Click  += (_, _) => OpenUtilityWindow(Interfaces.Enums.FlowsheetUtility.PhaseEnvelopeBinary);
        MenuUnitSystems.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new UnitSystemEditorWindow(_flowsheet).Show(HostWindow);
        };
        MenuPetroleumChar.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new PetroleumCharacterizationWindow(_flowsheet).Show(HostWindow);
        };
        MenuDistCurve.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new DistillationCurveWindow(_flowsheet).Show(HostWindow);
        };
        MenuAssayManager.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new AssayManagerWindow(_flowsheet).Show(HostWindow);
        };
        MenuPolymerChar.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new PolymerCharacterizationWindow(_flowsheet).Show(HostWindow);
        };
        MenuBulkPseudos.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new BulkPseudocompoundsWindow(_flowsheet).Show(HostWindow);
        };
        MenuUtilLLE.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new LLEEnvelopeWindow(_flowsheet).Show(HostWindow);
        };
        MenuPureComp.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new CompoundPropertyEditorWindow(_flowsheet).Show(HostWindow);
        };
        MenuHydrates.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new HydratesWindow(_flowsheet).Show(HostWindow);
        };
        MenuColdFlow.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ColdFlowPropertiesWindow(_flowsheet).Show(HostWindow);
        };
        MenuStreamDistCurves.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            var sel = _surface?.SelectedObject;
            new StreamDistillationCurvesWindow(_flowsheet, sel != null && sel.ObjectType == ObjectType.MaterialStream ? sel.Tag : null).Show(HostWindow);
        };
        MenuSepSizing.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new SeparatorSizingWindow(_flowsheet).Show(HostWindow);
        };
        MenuDepressurization.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new DepressurizationWindow(_flowsheet).Show(HostWindow);
        };
        MenuColumnInternals.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ColumnInternalsWindow(_flowsheet).Show(HostWindow);
        };
        DWSIM.UI.Desktop.Editors.AttachedUtilitiesEditor.OpenUtility = utility =>
        {
            if (_flowsheet == null) return;
            if (utility is DWSIM.Automation.DynamicRunner.ColumnInternals.ColumnInternalsUtility ci) new ColumnInternalsWindow(_flowsheet, ci).Show(HostWindow);
            if (utility is DWSIM.Thermodynamics.Utilities.PetroleumProperties.DistillationCurvesUtility dc) new StreamDistillationCurvesWindow(_flowsheet, null, dc).Show(HostWindow);
        };
        MenuMcCabeThiele.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            if (_flowsheet.SelectedCompounds.Count < 2) { AppendLog(L10n.T("The McCabe-Thiele diagram needs two compounds in the simulation.")); return; }
            new McCabeThieleWindow(_flowsheet).Show(HostWindow);
        };
        MenuPackageComparison.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            if (_flowsheet.SelectedCompounds.Count < 2) { AppendLog(L10n.T("The property package comparison needs two compounds in the simulation.")); return; }
            new PackageComparisonWindow(_flowsheet).Show(HostWindow);
        };
        MenuEosExplorer.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            if (_flowsheet.SelectedCompounds.Count < 1) { AppendLog(L10n.T("The equation of state explorer needs a compound in the simulation.")); return; }
            new EosExplorerWindow(_flowsheet).Show(HostWindow);
        };
        MenuPsvSizing.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new PsvSizingWindow(_flowsheet).Show(HostWindow);
        };

        MenuReactions.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ReactionManagerWindow(_flowsheet).Show();
        };

        MenuSensitivity.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new SensitivityAnalysisWindow(_flowsheet).Show();
        };
        MenuOptimizer.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new OptimizerWindow(_flowsheet).Show();
        };
        MenuPropertyChart.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new PropertyChartWindow(_flowsheet).Show();
        };
        MenuBalance.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new BalanceSummaryWindow(_flowsheet).Show();
        };
        MenuLiveSliders.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new LiveSlidersWindow(_flowsheet).Show(HostWindow);
        };
        MenuScenarioComparison.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ScenarioComparisonWindow(_flowsheet).Show(HostWindow);
        };
        MenuExplainResult.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ExplainResultWindow(_flowsheet, _surface?.SelectedObject?.Name).Show(HostWindow);
        };
        MenuFlowsheetCheck.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new FlowsheetCheckWindow(_flowsheet, name =>
            {
                if (_flowsheet.SimulationObjects.TryGetValue(name, out var obj) && obj.GraphicObject != null)
                    SearchObject(obj.GraphicObject.Tag);
                OpenEditorFor(name);
            }).Show();
        };
        MenuInspector.Click += (_, _) =>
        {
            var w = new InspectorReportsWindow();
            w.Closed += (_, _) => GlobalSettingsChanged?.Invoke();
            w.Show();
        };
        MenuCreateCompound.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new CompoundCreatorWindow(_flowsheet).Show();
        };
        MenuBiomassCompound.Click += (_, _) =>
            new BiomassCompoundCreatorWindow(_flowsheet).Show(HostWindow);
        MenuDataRegression.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new DataRegressionWindow(_flowsheet).Show(HostWindow);
        };

        // in a document shell these open another simulation instead of replacing this one
        MenuNew.Click  += async (_, _) =>
        {
            if (NewRequested != null) NewRequested(this, EventArgs.Empty);
            else await NewSimulationAsync();
        };
        MenuOpen.Click += async (_, _) =>
        {
            if (OpenRequested != null) OpenRequested(this, EventArgs.Empty);
            else await OpenSimulationAsync();
        };

        MenuSimSettings.Click += async (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            var dlg = new SimulationSettingsWindow(_flowsheet, refreshCanvas: () => Canvas?.Refresh());
            await dlg.ShowDialog(HostWindow);
        };

        // View > Show/Hide panels: toggle proportion to 0 or restore
        // Stream colour mode: stored on the flowsheet, so it travels with the file.
        var streamColorItems = new[] { MenuStreamColorStatus, MenuStreamColorT, MenuStreamColorP,
                                       MenuStreamColorVF, MenuStreamColorPhase, MenuStreamColorFlow };
        for (var i = 0; i < streamColorItems.Length; i++)
        {
            var mode = i;
            streamColorItems[i].Click += (_, _) =>
            {
                if (_flowsheet == null) return;
                _flowsheet.FlowsheetOptions.StreamColorMode = mode;
                Canvas.Refresh();
            };
        }
        MenuStreamColor.SubmenuOpened += (_, _) =>
        {
            var current = _flowsheet?.FlowsheetOptions.StreamColorMode ?? 0;
            for (var i = 0; i < streamColorItems.Length; i++) streamColorItems[i].IsChecked = i == current;
        };

        MenuShowEditor.Click += (_, _) => ToggleDockTool(_dockFactory?.EditorTool);
        MenuShowPalette.Click += (_, _) => ToggleDockTool(_dockFactory?.PaletteTool);
        MenuShowResults.Click += (_, _) => ToggleDockTool(_dockFactory?.LogTool);
        MenuShowWatch.Click += (_, _) => _dockFactory?.ShowWatch();

        MenuZoomIn.Click += (_, _) => ZoomIn();
        MenuZoomOut.Click += (_, _) => ZoomOut();
        MenuZoomFit.Click += (_, _) => ZoomFit();
        MenuZoomReset.Click += (_, _) => ZoomReset();

        MenuScripts.Click += (_, _) => OpenScriptEditor();

        MenuUndo.Click += (_, _) =>
        {
            if (_flowsheet == null) return;
            try
            {
                _flowsheet.ProcessUndo();
                Canvas.Refresh();
                UpdateResultsPanel();
                if (DWSIM.GlobalSettings.Settings.UndoRedoRecalculateFlowsheet)
                    _flowsheet.RequestCalculation();
            }
            catch (Exception ex) { AppendLog(L10n.T("Undo error: {0}", ex.Message)); }
        };

        MenuRedo.Click += (_, _) =>
        {
            if (_flowsheet == null) return;
            try
            {
                _flowsheet.ProcessRedo();
                Canvas.Refresh();
                UpdateResultsPanel();
                if (DWSIM.GlobalSettings.Settings.UndoRedoRecalculateFlowsheet)
                    _flowsheet.RequestCalculation();
            }
            catch (Exception ex) { AppendLog(L10n.T("Redo error: {0}", ex.Message)); }
        };

        BtnSolve.Click += async (_, _) => await SolveAsync();
        BtnStop.Click += (_, _) =>
        {
            DWSIM.GlobalSettings.Settings.CalculatorStopRequested = true;
            SetStatus("Stop requested.");
            AppendLog(L10n.T("Stop requested."));
        };

        // the list is read when the submenu opens, so it is never stale
        MenuRecent.SubmenuOpened += (_, _) =>
            RecentFilesMenu.Fill(MenuRecent, path => OpenRecentRequested?.Invoke(this, path));

        RecentFilesMenu.Fill(MenuRecent, path => OpenRecentRequested?.Invoke(this, path));

        MenuSave.Click += async (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            var path = _flowsheet.FilePath;
            if (string.IsNullOrEmpty(path))
                await SaveAsAsync();
            else
                await SaveSimulationAsync(path);
        };

        MenuSaveAs.Click += async (_, _) => await SaveAsAsync();

        MenuExportPNG.Click += async (_, _) => await ExportFlowsheetAsync(FlowsheetExportFormat.Png);
        MenuExportSVG.Click += async (_, _) => await ExportFlowsheetAsync(FlowsheetExportFormat.Svg);
        MenuExportPDF.Click += async (_, _) => await ExportFlowsheetAsync(FlowsheetExportFormat.Pdf);

        // Solve with custom calculation order
        BtnSolveForce.Click += async (_, _) => await SolveAsync(customOrder: true);

        // --- Dynamics menu ---
        MenuDynamicsToggle.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            _flowsheet.DynamicMode = !_flowsheet.DynamicMode;
            var state = _flowsheet.DynamicMode ? "enabled" : "disabled";
            AppendLog(L10n.T("Dynamic mode {0}.", state));
            Canvas.Refresh();
        };
        MenuDynManager.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            // Activate the Dynamics Manager document tab
            if (_dockFactory?.DynamicsManagerDocument != null)
                _dockFactory.DynamicsManagerDocument.IsActive = true;
        };
        MenuDynIntegrator.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            // Activate the Integrator tool tab in the bottom dock
            if (_dockFactory?.IntegratorTool != null)
                _dockFactory.IntegratorTool.IsActive = true;
        };
        MenuDynPIDTuning.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new PIDTuningWindow(_flowsheet).Show(HostWindow);
        };
        MenuDynWizard.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            var wizard = new DynamicsWizard(_flowsheet);
            // The manager builds its lists once; anything the wizard creates needs it to reload.
            wizard.OnApplied = () => DynManagerPanel?.Populate();
            wizard.Show(HostWindow);
        };

        // --- Results menu ---
        MenuResultsReport.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new ReportWindow(_flowsheet, SimulationName + " - Report").Show(HostWindow);
        };
        MenuMarkdownReport.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            OpenMarkdownReportViewer();
        };

        // --- Help menu ---
        MenuHelpContext.Click += (_, _) => OpenContextualHelp();
        MenuHelpTutorials.Click += (_, _) => OpenUrl(DWSIM.Automation.FluentAPI.Diagnostics.FindingExplanations.TutorialsRoot);
        MenuHelpHtml.Click += (_, _) => OpenUrl(Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory, "docs", "dwsim-help", "index.html"));
        MenuHelpSupport.Click += (_, _) => OpenUrl("https://dwsim.org/wiki/index.php?title=Support");
        MenuHelpBug.Click += (_, _) => OpenUrl("https://github.com/DanWBR/dwsim11/issues");
        MenuHelpWebsite.Click += (_, _) => OpenUrl("https://dwsim.org");

        // --- UO Extensions Manager ---
        MenuUOExtManager.Click += (_, _) =>
        {
            if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
            new UnitOpExtensionsManagerWindow(_flowsheet).Show(HostWindow);
        };
    }

    // -------------------------------------------------------------------------
    // Events raised to host
    // -------------------------------------------------------------------------

    public event EventHandler? SolveRequested;

    // -------------------------------------------------------------------------
    // Zoom helpers
    // -------------------------------------------------------------------------

    private void ZoomIn()
    {
        if (_surface != null)
        {
            _surface.Zoom = Math.Clamp(_surface.Zoom + 0.1f, 0.1f, 10f);
            SetZoom(_surface.Zoom);
        }
        Canvas.Refresh();
    }

    private void ZoomOut()
    {
        if (_surface != null)
        {
            _surface.Zoom = Math.Clamp(_surface.Zoom - 0.1f, 0.1f, 10f);
            SetZoom(_surface.Zoom);
        }
        Canvas.Refresh();
    }

    private void ZoomFit()
    {
        if (_surface != null)
        {
            _surface.ZoomAll((int)(Canvas.Bounds.Width * GlobalSettings.Settings.DpiScale), (int)(Canvas.Bounds.Height * GlobalSettings.Settings.DpiScale));
            SetZoom(_surface.Zoom);
        }
        Canvas.Refresh();
    }

    private void ZoomReset()
    {
        if (_surface != null)
            _surface.Zoom = 1.0f;
        SetZoom(1.0f);
        Canvas.Refresh();
    }

    // -------------------------------------------------------------------------
    // Results panel population
    // -------------------------------------------------------------------------

    private void UpdateResultsPanel()
    {
        if (_flowsheet == null) return;

        // Results tab - update object list and let user select for per-object reports
        try { ResultsPanel.UpdateList(); } catch { }

        // Spreadsheet tab - recalculate all formulas (custom functions read live data)
        try { _spreadsheet?.EvaluateAll(); } catch { }

        // Material streams tab - rebuild the full property table
        try { MaterialStreamsPanel.UpdateList(); } catch { }
    }

    // -------------------------------------------------------------------------
    // Delete / connect helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Copies the selected objects with their data (conditions, flows, compositions, settings), the property
    /// packages and the compounds, as the Classic UI does, so that Paste makes real copies of them (issue #154).
    /// </summary>
    private void HandleCopy()
    {
        if (_surface == null || _flowsheet == null) return;
        var obj = _surface.SelectedObject;
        if (obj == null) return;
        var names = _surface.SelectedObjects.Count > 0
            ? _surface.SelectedObjects.Values.Select(g => g.Name).ToList()
            : new List<string> { obj.Name };
        try
        {
            DWSIM.SharedClasses.SystemClipboard.SetText(_flowsheet.GetObjectsXml(names));
            _clipboard = (obj.ObjectType, obj.X + 30, obj.Y + 30);
            AppendLog(names.Count == 1 ? L10n.T("Copied '{0}'.", obj.Tag) : L10n.T("Copied {0} objects.", names.Count));
        }
        catch (Exception ex) { AppendLog(L10n.T("Copy error: {0}", ex.Message)); }
    }

    private void HandlePaste()
    {
        if (_flowsheet == null) return;
        var text = DWSIM.SharedClasses.SystemClipboard.GetText() ?? "";
        if (!text.TrimStart().StartsWith("<DWSIM_Simulation_Data")) return;
        try
        {
            var pasted = _flowsheet.PasteObjectsXml(text, 40);
            foreach (var o in pasted) o.GraphicObject.PositionLocked = false;
            Canvas.Refresh();
            UpdateResultsPanel();
            AppendLog(pasted.Count == 1 ? L10n.T("Pasted '{0}'.", pasted[0].GraphicObject.Tag) : L10n.T("Pasted {0} objects.", pasted.Count));
        }
        catch (Exception ex) { AppendLog(L10n.T("Paste error: {0}", ex.Message)); }
    }

    /// <summary>
    /// A copy of one object with its data, next to it, through the same path as copy and paste but without the
    /// clipboard (issue #156: the clone came from CloneXML, which doesn't copy the drawing, so it failed).
    /// </summary>
    private void CloneObject(Interfaces.ISimulationObject simObj)
    {
        if (_flowsheet == null || simObj?.GraphicObject == null) return;
        var tag = simObj.GraphicObject.Tag;
        try
        {
            var pasted = _flowsheet.PasteObjectsXml(_flowsheet.GetObjectsXml(new[] { simObj.Name }), 50);
            foreach (var o in pasted)
            {
                o.GraphicObject.PositionLocked = false;
                var name = tag + " (Clone)";
                if (!_flowsheet.GraphicObjects.Values.Any(g => g != o.GraphicObject && g.Tag == name)) o.GraphicObject.Tag = name;
            }
            Canvas.Refresh();
            UpdateResultsPanel();
            AppendLog(pasted.Count > 0 ? L10n.T("Cloned '{0}' as '{1}'.", tag, pasted[0].GraphicObject.Tag) : L10n.T("'{0}' could not be cloned.", tag));
        }
        catch (Exception ex) { AppendLog(L10n.T("Clone error: {0}", ex.Message)); }
    }

    private void HandleDisconnectAll()
    {
        if (_surface == null || _flowsheet == null) return;
        var obj = _surface.SelectedObject as DWSIM.Drawing.SkiaSharp.GraphicObjects.GraphicObject;
        if (obj == null) return;

        int count = 0;
        foreach (var other in _flowsheet.GraphicObjects.Values)
        {
            if (other.Name == obj.Name) continue;
            var go = other as DWSIM.Drawing.SkiaSharp.GraphicObjects.GraphicObject;
            if (go == null) continue;
            try { _surface.DisconnectObject(obj, go); count++; } catch { }
            try { _surface.DisconnectObject(go, obj); count++; } catch { }
        }

        Canvas.Refresh();
        AppendLog(L10n.T("Disconnected all connections from '{0}'.", obj.Tag));
    }

    private void HandleDelete()
    {
        if (_surface == null || _flowsheet == null) return;
        var obj = _surface.SelectedObject;
        if (obj == null) return;

        var tag = obj.Tag;
        // Route deletion through the flowsheet's own logic (the same path the WinForms edition uses).
        // It disconnects every attached input/output/energy port, removes the connection lines, clears
        // any spec/adjust/PID references and drops the object from both the simulation-object and
        // graphic-object dictionaries. The previous surface-only delete left ports occupied and the
        // connection lines still drawn on the canvas.
        _flowsheet.DeleteSelectedObject(this, EventArgs.Empty, obj, confirmation: false, triggercalc: false);
        Canvas.Refresh();
        UpdateResultsPanel();
        AppendLog(L10n.T("Deleted '{0}'.", tag));
    }

    private void HandleConnectClick()
    {
        if (_surface == null) return;
        var obj = _surface.SelectedObject;

        if (obj == null)
        {
            ExitConnectMode();
            return;
        }

        if (_connectSource == null)
        {
            _connectSource = obj;
            SetStatus(L10n.T("Connect: now click the target to connect '{0}' to", obj.Tag));
        }
        else
        {
            try
            {
                _surface.ConnectObject(
                    (DWSIM.Drawing.SkiaSharp.GraphicObjects.GraphicObject)_connectSource,
                    (DWSIM.Drawing.SkiaSharp.GraphicObjects.GraphicObject)obj);
                AppendLog(L10n.T("Connected '{0}' to '{1}'.", _connectSource.Tag, obj.Tag));
                Canvas.Refresh();
            }
            catch (Exception ex)
            {
                AppendLog(L10n.T("Connect error: {0}", ex.Message));
            }
            ExitConnectMode();
        }
    }

    private void ExitConnectMode()
    {
        _connectMode   = false;
        _connectSource = null;
        BtnConnect.IsChecked = false;
        SetStatus("Ready");
    }

    /// <summary>
    /// Adds an annotation (table, chart, text, picture, rectangle, button) at the centre of the
    /// view. These have no simulation object behind them, so they do not go through AddObject.
    /// </summary>
    private void AddAnnotationAtCenter(ObjectType type, SkiaSharp.SKImage? image = null)
    {
        if (_flowsheet == null) return;

        var (cx, cy) = ViewCenter();

        var obj = _flowsheet.AddGraphicObject(type, cx, cy, "", image);
        if (obj == null) return;

        Canvas.Refresh();
        AppendLog(L10n.T("Added '{0}'.", obj.Tag));
        OpenEditorFor(obj.Name);
    }

    /// <summary>Asks for a picture file and embeds it on the flowsheet.</summary>
    private async Task AddImageAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select an Image",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Image")
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" }
                },
                FilePickerFileTypes.All
            }
        });

        if (files.Count == 0) return;

        try
        {
            using var stream = await files[0].OpenReadAsync();
            var image = SkiaSharp.SKImage.FromEncodedData(stream);
            if (image == null)
            {
                AppendLog(L10n.T("Could not read that file as an image."));
                return;
            }
            AddAnnotationAtCenter(ObjectType.GO_Image, image);
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Could not read that file as an image: {0}", ex.Message));
        }
    }

    /// <summary>
    /// Converts a point on the canvas into the coordinates an object is placed in.
    /// </summary>
    /// <remarks>
    /// This is the conversion both of the other interfaces make when something is dropped on the
    /// flowsheet: the Windows one divides the client point by the zoom, and the Eto one wrote
    /// <c>e.Location.X * DpiScale / Zoom</c>. The canvas hands out a point that already carries the
    /// display scale, so only the zoom is left to divide by.
    /// </remarks>
    private (int X, int Y) CanvasToObject(double x, double y)
    {
        var zoom = _surface?.Zoom ?? 1.0f;
        if (zoom <= 0.0f) zoom = 1.0f;
        return ((int)(x / zoom), (int)(y / zoom));
    }

    /// <summary>The middle of the visible area, in the coordinates an object is placed in.</summary>
    private (int X, int Y) ViewCenter()
    {
        double cx = Canvas.Bounds.Width / 2;
        double cy = Canvas.Bounds.Height / 2;

        if (_surface != null)
        {
            cx = _surface.Size.Width / 2;
            cy = _surface.Size.Height / 2;
        }

        return CanvasToObject(cx, cy);
    }

    private void AddObjectAtCenter(ObjectType type, string name)
    {
        if (_flowsheet == null) return;
        var (cx, cy) = ViewCenter();
        _flowsheet.AddObject(type, cx, cy, name);
        Canvas.Refresh();
        UpdateResultsPanel();
        AppendLog(L10n.T("Added '{0}'.", name));
    }

    // -------------------------------------------------------------------------
    // Context menu
    // -------------------------------------------------------------------------

    // the table and chart classes declare their own ClipboardData, which hides the base property
    private static string? AnnotationClipboardText(object obj) => obj switch
    {
        DWSIM.Drawing.SkiaSharp.GraphicObjects.Tables.MasterTableGraphic t => t.ClipboardData,
        DWSIM.Drawing.SkiaSharp.GraphicObjects.Tables.SpreadsheetTableGraphic t => t.ClipboardData,
        DWSIM.Drawing.SkiaSharp.GraphicObjects.Tables.TableGraphic t => t.ClipboardData,
        DWSIM.Drawing.SkiaSharp.GraphicObjects.Charts.OxyPlotGraphic c => c.ClipboardData,
        _ => null
    };

    private void ShowCanvasContextMenu()
    {
        var obj = _surface?.SelectedObject;
        var ctx = new ContextMenu();

        if (obj != null)
        {
            // ---- Object is selected: show object-specific menu ----
            var header = new MenuItem { Header = obj.Tag ?? obj.Name, IsEnabled = false, FontWeight = FontWeight.SemiBold };
            ctx.Items.Add(header);

            var simObj = _flowsheet?.SimulationObjects.ContainsKey(obj.Name) == true
                ? _flowsheet.SimulationObjects[obj.Name] : null;

            // Toggle Active/Inactive (CheckMenuItem like Eto)
            var toggleActive = new MenuItem { Header = "Toggle Active/Inactive", Icon = IconHelper.MIcon("⏻") };
            toggleActive.Click += (_, _) =>
            {
                obj.Active = !obj.Active;
                if (simObj != null) simObj.GraphicObject.Status = obj.Active
                    ? Interfaces.Enums.GraphicObjects.Status.Idle
                    : Interfaces.Enums.GraphicObjects.Status.Inactive;
                Canvas.Refresh();
                AppendLog(obj.Active ? L10n.T("{0}: activated.", obj.Tag) : L10n.T("{0}: deactivated.", obj.Tag));
            };
            ctx.Items.Add(toggleActive);

            // Toggle Show/Hide Label
            var toggleLabel = new MenuItem { Header = "Toggle Show/Hide Label", Icon = IconHelper.MIcon("\U0001F3F7") }; // label
            toggleLabel.Click += (_, _) =>
            {
                obj.DrawLabel = !obj.DrawLabel;
                Canvas.Refresh();
            };
            ctx.Items.Add(toggleLabel);

            ctx.Items.Add(new Separator());

            var openProp = new MenuItem { Header = "Edit/View", Icon = IconHelper.MIcon("\U0001F4DD") }; // memo
            openProp.Click += (_, _) => OpenEditorFor(obj.Name);
            ctx.Items.Add(openProp);

            var appearance = new MenuItem { Header = "Edit Appearance...", Icon = IconHelper.MIcon("\U0001F3A8") }; // palette
            appearance.Click += (_, _) => ShowAppearanceEditor(obj);
            ctx.Items.Add(appearance);

            // position lock of the selected objects: checked when every one of them is locked
            var lockTargets = ObjectsForCommand(obj);
            var lockPosition = new MenuItem
            {
                Header = "Lock Position",
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = lockTargets.Count > 0 && lockTargets.All(o => o.PositionLocked)
            };
            ToolTip.SetTip(lockPosition, "Keep the selected objects where they are. Dragging, aligning, snapping and the automatic layouts leave them in place.");
            lockPosition.Click += (_, _) => SetPositionLock(lockTargets, !lockTargets.All(o => o.PositionLocked));
            ctx.Items.Add(lockPosition);

            var copyData = new MenuItem { Header = "Copy Data to Clipboard", Icon = IconHelper.MIcon("\U0001F4CB") }; // clipboard
            copyData.Click += async (_, _) =>
            {
                if (simObj == null)
                {
                    // tables and charts keep the text of what they draw
                    var text = AnnotationClipboardText(obj);
                    if (text == null) return;
                    try
                    {
                        var tclip = TopLevel.GetTopLevel(this)?.Clipboard;
                        if (tclip != null)
                            await tclip.SetTextAsync(text);
                        AppendLog(L10n.T("Data copied to clipboard."));
                    }
                    catch (Exception ex) { AppendLog(L10n.T("Copy failed: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError); }
                    return;
                }
                try
                {
                    var sb = new StringBuilder();
                    sb.AppendLine($"Object: {obj.Tag} ({obj.ObjectType})");
                    sb.AppendLine("---");
                    var su = _flowsheet!.FlowsheetOptions.SelectedUnitSystem;
                    var nf = _flowsheet.FlowsheetOptions.NumberFormat;
                    foreach (var prop in simObj.GetProperties(Interfaces.Enums.PropertyType.ALL))
                    {
                        try
                        {
                            var val = simObj.GetPropertyValue(prop, su);
                            var unit = simObj.GetPropertyUnit(prop, su);
                            sb.AppendLine($"{prop}\t{val}\t{unit}");
                        }
                        catch { }
                    }
                    var clip = TopLevel.GetTopLevel(this)?.Clipboard;
                    if (clip != null)
                        await clip.SetTextAsync(sb.ToString());
                    AppendLog(L10n.T("Data copied to clipboard."));
                }
                catch (Exception ex) { AppendLog(L10n.T("Copy failed: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError); }
            };
            ctx.Items.Add(copyData);

            ctx.Items.Add(new Separator());

            // Calculate
            var calculate = new MenuItem { Header = "Calculate", Icon = IconHelper.MIcon("▶") }; // play
            calculate.Click += async (_, _) =>
            {
                if (_flowsheet == null || simObj == null) return;
                AppendLog(L10n.T("Calculating {0}...", obj.Tag));
                try
                {
                    await Task.Run(() => _flowsheet.RequestCalculation3(simObj, false));
                    Canvas.Refresh();
                    UpdateResultsPanel();
                    AppendLog(L10n.T("{0} calculated.", obj.Tag));
                }
                catch (Exception ex) { AppendLog(L10n.T("Calculation error: {0}", ex.Message)); }
            };
            ctx.Items.Add(calculate);

            // Debug
            var debug = new MenuItem { Header = "Debug Object", Icon = IconHelper.MIcon("\U0001F41B") }; // bug
            debug.Click += async (_, _) =>
            {
                if (simObj == null) return;
                try
                {
                    var report = await Task.Run(() =>
                    {
                        simObj.DebugMode = true;
                        _flowsheet?.RequestCalculation3(simObj, false);
                        var r = simObj.GetDebugReport();
                        simObj.DebugMode = false;
                        return r;
                    });
                    var okBtn = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
                    okBtn.Classes.Add("dialog");
                    var okPanel = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Margin = new Thickness(0, 8, 0, 0)
                    };
                    okPanel.Children.Add(okBtn);
                    var dlg = new Window
                    {
                        Title = L10n.T("Debug Report - {0}", obj.Tag),
                        Width = 600, Height = 450,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Icon = IconHelper.GetWindowIcon(),
                        Content = new DockPanel
                        {
                            Margin = new Thickness(12),
                            LastChildFill = true,
                            Children =
                            {
                                new TextBox
                                {
                                    Text = report ?? L10n.T("(there isn't any debug data)"),
                                    IsReadOnly = true,
                                    AcceptsReturn = true,
                                    TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                                    FontFamily = new FontFamily("Consolas,Courier New,monospace"),
                                    FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(11)
                                }
                            }
                        }
                    };
                    DockPanel.SetDock(okPanel, global::Avalonia.Controls.Dock.Bottom);
                    ((DockPanel)dlg.Content).Children.Insert(0, okPanel);
                    okBtn.Click += (_, _) => dlg.Close();
                    await dlg.ShowDialog(HostWindow);
                }
                catch (Exception ex) { AppendLog(L10n.T("Debug error: {0}", ex.Message)); }
            };
            ctx.Items.Add(debug);

            // only when the DWSIM Assistant is loaded and the object ended its calculation with an error
            if (simObj != null && DWSIM.GlobalSettings.Settings.AskAssistant != null &&
                !string.IsNullOrWhiteSpace(simObj.ErrorMessage))
            {
                var ask = new MenuItem { Header = "Ask the DWSIM Assistant Why It Failed", Icon = IconHelper.MIcon("\U0001F4AC") }; // speech balloon
                ask.Click += (_, _) =>
                {
                    // the assistant reads the object's own error
                    if (_flowsheet != null) DWSIM.GlobalSettings.Settings.AskAssistant?.Invoke(_flowsheet, simObj.Name, "");
                };
                ctx.Items.Add(ask);
            }

            // Why this result: the balances and the diagram of the solved object
            if (simObj != null && DWSIM.Automation.DynamicRunner.Insight.UnitInsightStudy.Supports(simObj))
            {
                var explain = new MenuItem { Header = "Explain Result...", Icon = IconHelper.MIcon("💡") }; // light bulb
                explain.Click += (_, _) => { if (_flowsheet != null) new ExplainResultWindow(_flowsheet, simObj.Name).Show(HostWindow); };
                ctx.Items.Add(explain);
            }

            ctx.Items.Add(new Separator());

            // Clone
            var clone = new MenuItem { Header = "Clone", Icon = IconHelper.MIcon("❐") }; // copy
            clone.Click += (_, _) =>
            {
                if (_flowsheet == null || simObj == null) return;
                // a copy starts free to move
                CloneObject(simObj);
            };
            ctx.Items.Add(clone);

            var rename = new MenuItem { Header = "Rename...", Icon = IconHelper.MIcon("✏") }; // pencil
            rename.Click += async (_, _) => await RenameSelectedObjectAsync();
            ctx.Items.Add(rename);

            var copy = new MenuItem { Header = "Copy\tCtrl+C", Icon = IconHelper.MIcon("\U0001F4CB") }; // clipboard
            copy.Click += (_, _) => HandleCopy();
            ctx.Items.Add(copy);

            ctx.Items.Add(new Separator());

            var disconnectAll = new MenuItem { Header = "Disconnect All", Icon = IconHelper.MIcon("⛓") }; // chains
            disconnectAll.Click += (_, _) => HandleDisconnectAll();
            ctx.Items.Add(disconnectAll);

            var delete = new MenuItem { Header = "Delete", Icon = IconHelper.MIcon("\U0001F5D1") }; // wastebasket
            delete.Click += (_, _) => HandleDelete();
            ctx.Items.Add(delete);
        }
        else
        {
            // ---- No object selected: show canvas menu ----

            // Add Object submenu - use engine objects when available
            var addObjMenu = new MenuItem { Header = "Add New Object", Icon = IconHelper.MIcon("➕") }; // plus

            if (_flowsheet?.AvailableSimulationObjects != null && _flowsheet.AvailableSimulationObjects.Count > 0)
            {
                // Build from engine ObjectList (like Eto does)
                foreach (var kvp in _flowsheet.AvailableSimulationObjects.OrderBy(x => x.Key))
                {
                    var displayName = kvp.Key;
                    var mi = new MenuItem { Header = displayName };
                    mi.Click += (_, _) =>
                    {
                        var centerX = (int)(Canvas.Bounds.Width / 2);
                        var centerY = (int)(Canvas.Bounds.Height / 2);
                        if (_surface != null)
                        {
                            centerX = (int)(_surface.Size.Width / 2);
                            centerY = (int)(_surface.Size.Height / 2);
                        }
                        AddPaletteObject(displayName, centerX, centerY);
                        Canvas.Refresh();
                        UpdateResultsPanel();
                        AppendLog(L10n.T("Added '{0}'.", displayName));
                    };
                    addObjMenu.Items.Add(mi);
                }
            }
            else
            {
                // Static fallback
                var categories = new (string header, string[] items)[]
                {
                    ("Streams", new[] { "Material Stream", "Energy Stream" }),
                    ("Pressure Changers", new[] { "Valve", "Pump", "Compressor", "Expander" }),
                    ("Separators", new[] { "Flash Vessel", "Distillation Column" }),
                    ("Mixers/Splitters", new[] { "Mixer", "Splitter" }),
                    ("Heat Exchangers", new[] { "Heater", "Cooler", "Heat Exchanger" }),
                    ("Reactors", new[] { "Conversion Reactor", "Equilibrium Reactor", "Gibbs Reactor" }),
                    ("Logical", new[] { "Recycle", "Adjust", "Spec" }),
                };
                foreach (var (catHeader, items) in categories)
                {
                    var catMenu = new MenuItem { Header = L10n.T(catHeader) };
                    foreach (var itemName in items)
                    {
                        var mi = new MenuItem { Header = itemName };
                        var captured = itemName;
                        mi.Click += (_, _) =>
                        {
                            var type = PaletteNameToObjectType(captured);
                            if (type == null || _flowsheet == null) return;
                            var centerX = (int)(Canvas.Bounds.Width / 2);
                            var centerY = (int)(Canvas.Bounds.Height / 2);
                            _flowsheet.AddObject(type.Value, centerX, centerY, captured);
                            Canvas.Refresh();
                            UpdateResultsPanel();
                            AppendLog(L10n.T("Added '{0}'.", captured));
                        };
                        catMenu.Items.Add(mi);
                    }
                    addObjMenu.Items.Add(catMenu);
                }
            }
            ctx.Items.Add(addObjMenu);

            ctx.Items.Add(new Separator());

            var paste = new MenuItem { Header = "Paste\tCtrl+V", IsEnabled = _clipboard != null, Icon = IconHelper.MIcon("\U0001F4CC") }; // pushpin
            paste.Click += (_, _) => HandlePaste();
            ctx.Items.Add(paste);

            ctx.Items.Add(new Separator());

            var zoomAll = new MenuItem { Header = "Zoom All", Icon = IconHelper.MIcon("⬜") }; // fit
            zoomAll.Click += (_, _) => ZoomFit();
            ctx.Items.Add(zoomAll);

            var zoomDefault = new MenuItem { Header = "Default Zoom (100%)", Icon = IconHelper.MIcon("1⃣") }; // 1 keycap
            zoomDefault.Click += (_, _) => ZoomReset();
            ctx.Items.Add(zoomDefault);

            ctx.Items.Add(new Separator());

            // Layout operations
            var autoLayout = new MenuItem { Header = "Perform Auto-Layout", Icon = IconHelper.MIcon("\U0001F4D0") }; // ruler
            autoLayout.Click += (_, _) =>
            {
                if (LayoutIsLocked()) return;
                try
                {
                    _surface?.AutoArrange();
                    Canvas.Refresh();
                    AppendLog(L10n.T("Auto-layout applied."));
                }
                catch (Exception ex) { AppendLog(L10n.T("Auto-layout error: {0}", ex.Message)); }
            };
            ctx.Items.Add(autoLayout);

            // orthogonal layout: streams lined up on their ports, feeds left, products right; optionally
            // wrapped into rows for a drawing between half and twice as wide as it is tall
            foreach (var wrap in new[] { false, true })
            {
                var ortho = new MenuItem { Header = wrap ? L10n.T("Orthogonal Layout (Wrapped Rows)") : L10n.T("Orthogonal Layout"), Icon = IconHelper.MIcon("\U0001F4D0") };
                ortho.Click += (_, _) =>
                {
                    if (LayoutIsLocked()) return;
                    try
                    {
                        _surface?.OrthogonalArrange(wrap);
                        ZoomFit();
                        Canvas.Refresh();
                        AppendLog(L10n.T("Orthogonal layout applied."));
                    }
                    catch (Exception ex) { AppendLog(L10n.T("Orthogonal layout error: {0}", ex.Message)); }
                };
                ctx.Items.Add(ortho);
            }

            var restoreLayout = new MenuItem { Header = "Restore Layout", Icon = IconHelper.MIcon("↩") }; // undo
            restoreLayout.Click += (_, _) =>
            {
                try
                {
                    _surface?.RestoreLayout();
                    Canvas.Refresh();
                    AppendLog(L10n.T("Layout restored."));
                }
                catch (Exception ex) { AppendLog(L10n.T("Restore layout error: {0}", ex.Message)); }
            };
            ctx.Items.Add(restoreLayout);

            ctx.Items.Add(new Separator());

            var lockLayout = new MenuItem
            {
                Header = "Lock Layout",
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = _surface?.LockLayout ?? false
            };
            ToolTip.SetTip(lockLayout, "Keep every object where it is. Panning and zooming still work.");
            lockLayout.Click += (_, _) => ChkLockLayout.IsChecked = !(_surface?.LockLayout ?? false);
            ctx.Items.Add(lockLayout);

            ctx.Items.Add(new Separator());

            var appearance = new MenuItem { Header = "Flowsheet Appearance...", Icon = IconHelper.MIcon("🎨") };
            ToolTip.SetTip(appearance, "Background color and grid of the flowsheet drawing.");
            appearance.Click += (_, _) => ShowFlowsheetAppearance();
            ctx.Items.Add(appearance);
        }

        Canvas.ContextMenu = ctx;
        ctx.Open(Canvas);
    }

    private async Task RenameSelectedObjectAsync()
    {
        var obj = _surface?.SelectedObject;
        if (obj == null) return;
        var newName = await ShowInputDialogAsync("Rename Object", "New name:", obj.Tag);
        if (!string.IsNullOrWhiteSpace(newName) && newName != obj.Tag)
        {
            obj.Tag = newName;
            _flowsheet?.UpdateInterface();
            Canvas.Refresh();
            AppendLog(L10n.T("Renamed to '{0}'.", newName));
        }
    }

    // -------------------------------------------------------------------------
    // Dialog helpers
    // -------------------------------------------------------------------------

    private async Task<string?> ShowInputDialogAsync(string title, string prompt, string defaultValue = "")
    {
        string? result = null;
        var tb   = new TextBox { Text = defaultValue };
        var cancel = new Button { Content = "Cancel", MinWidth = 80, IsCancel  = true };
        cancel.Classes.Add("dialog");
        var ok     = new Button { Content = "OK",     MinWidth = 80, IsDefault = true };
        ok.Classes.Add("dialog");

        var btnPanel = new StackPanel
        {
            Orientation         = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 0, 16, 12)
        };
        btnPanel.Children.Add(cancel);
        btnPanel.Children.Add(ok);

        var body = new DockPanel();
        DockPanel.SetDock(btnPanel, global::Avalonia.Controls.Dock.Bottom);
        body.Children.Add(btnPanel);
        body.Children.Add(new StackPanel
        {
            Margin  = new Thickness(16, 16, 16, 8),
            Spacing = 10,
            Children = { new TextBlock { Text = prompt }, tb }
        });

        var dlg = new Window
        {
            Title  = title,
            Width  = 360,
            Height = 160,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = IconHelper.GetWindowIcon(),
            Content = body
        };
        ok.Click     += (_, _) => { result = tb.Text; dlg.Close(); };
        cancel.Click += (_, _) => dlg.Close();
        tb.KeyDown   += (_, e) => { if (e.Key == Key.Return) { result = tb.Text; dlg.Close(); } };
        await dlg.ShowDialog(HostWindow);
        return result;
    }

    private async Task ShowAboutDialogAsync()
    {
        await new AboutWindow().ShowDialog(HostWindow);
    }

    // -------------------------------------------------------------------------
    // Object palette population (ComboBox category selector + ListBox with icons)
    // -------------------------------------------------------------------------

    /// <summary>One object of the palette: its name, icon and description, the Patreon access level
    /// it needs (0 for one that anyone can use) and the industries it belongs to (none for a general one).</summary>
    private sealed record PaletteItem(string name, byte[]? icon, string? tip, int level = 0, string[]? industries = null);

    /// <summary>A collapsible section of the palette, with its cells, for the search and the industry filter.</summary>
    private sealed class PaletteSection
    {
        public string Category = "";
        public Control Header = null!;
        public WrapPanel Items = null!;
        public TextBlock Arrow = null!;
        public bool UserExpanded = true;
        public readonly List<(Control cell, PaletteItem item)> Cells = new();
    }

    /// <summary>Category name -> the objects in it.</summary>
    private readonly Dictionary<string, List<PaletteItem>> _paletteCategories = new();
    private readonly List<PaletteSection> _paletteSections = new();
    private readonly List<(Border badge, int level)> _paletteBadges = new();
    private readonly TextBox _paletteSearch = new() { Watermark = "Search objects (name, function or industry)" };
    private readonly WrapPanel _paletteIndustryBar = new();
    private string? _paletteIndustry;
    private bool _paletteFiltering;
    private DispatcherTimer? _paletteFilterTimer;

    /// <summary>Static fallback categories used when ObjectList is empty (before Initialize).</summary>
    private static readonly (string category, string[] items)[] FallbackCategories =
    {
        ("Streams",           new[] { "Material Stream", "Energy Stream", "Information Stream" }),
        ("Pressure Changers", new[] { "Valve", "Pump", "Compressor", "Expander", "Pipe Segment" }),
        ("Separators",        new[] { "Flash Vessel", "Filter", "Short-cut Column" }),
        ("Mixers/Splitters",  new[] { "Mixer", "Splitter" }),
        ("Heat Exchangers",   new[] { "Heater", "Cooler", "Heat Exchanger" }),
        ("Columns",           new[] { "Distillation Column", "Absorption Column", "Refluxed Absorber", "Reboiled Absorber" }),
        ("Reactors",          new[] { "Conversion Reactor", "Equilibrium Reactor", "Gibbs Reactor", "PFR Reactor", "CSTR Reactor" }),
        ("Solids",            new[] { "Filter" }),
        ("Logical",           new[] { "Recycle", "Energy Recycle", "Adjust", "Spec", "PID Controller", "Switch", "Input" }),
        ("Other",             new[] { "Text Block", "Property Table", "Chart Object", "Spreadsheet Table", "Master Table" }),
    };

    /// <summary>Section order matching the classic WinForms palette (SimulationObjectsPanel):
    /// the TableLayoutPanel rows put the groups in this sequence. Categories not listed here
    /// (should be none) are appended at the end.</summary>
    private static readonly string[] CategoryOrder =
    {
        "Streams",
        "Refining",
        "Biochemical",
        "Premium",
        "Pressure Changers",
        "Separators",
        "Mixers/Splitters",
        "Heat Exchangers",
        "Reactors",
        "Columns",
        "Solids",
        "Clean Power",
        "Electrolyzers",
        "User Models",
        "CAPE-OPEN",
        "Logical",
        "Other",
    };

    /// <summary>Maps every ObjectClass enum member to a palette category name. The enum in
    /// DWSIM.Interfaces has 22 members: any left unmapped would collapse into "Other".</summary>
    private static string ObjectClassToCategory(Interfaces.Enums.SimulationObjectClass cls) => cls switch
    {
        Interfaces.Enums.SimulationObjectClass.Streams          => "Streams",
        Interfaces.Enums.SimulationObjectClass.PressureChangers => "Pressure Changers",
        Interfaces.Enums.SimulationObjectClass.Separators       => "Separators",
        Interfaces.Enums.SimulationObjectClass.MixersSplitters  => "Mixers/Splitters",
        Interfaces.Enums.SimulationObjectClass.Exchangers       => "Heat Exchangers",
        Interfaces.Enums.SimulationObjectClass.Reactors         => "Reactors",
        Interfaces.Enums.SimulationObjectClass.Columns          => "Columns",
        Interfaces.Enums.SimulationObjectClass.Solids           => "Solids",
        Interfaces.Enums.SimulationObjectClass.CAPEOPEN         => "CAPE-OPEN",
        Interfaces.Enums.SimulationObjectClass.UserModels       => "User Models",
        Interfaces.Enums.SimulationObjectClass.Logical          => "Logical",
        Interfaces.Enums.SimulationObjectClass.Indicators       => "Logical",
        Interfaces.Enums.SimulationObjectClass.Controllers      => "Logical",
        Interfaces.Enums.SimulationObjectClass.Switches         => "Logical",
        Interfaces.Enums.SimulationObjectClass.Inputs           => "Logical",
        Interfaces.Enums.SimulationObjectClass.CleanPowerSources => "Clean Power",
        Interfaces.Enums.SimulationObjectClass.Electrolyzers    => "Electrolyzers",
        Interfaces.Enums.SimulationObjectClass.Premium          => "Premium",
        Interfaces.Enums.SimulationObjectClass.Refinery         => "Refining",
        Interfaces.Enums.SimulationObjectClass.Bio              => "Biochemical",
        _                                                       => "Other"
    };

    private void PopulatePalette()
    {
        _paletteCategories.Clear();
        _paletteSections.Clear();
        _paletteBadges.Clear();
        PaletteStack.Children.Clear();

        // Build categories from ObjectList if available (after Initialize)
        if (_flowsheet?.AvailableSimulationObjects != null && _flowsheet.AvailableSimulationObjects.Count > 0)
        {
            foreach (var kvp in _flowsheet.AvailableSimulationObjects.OrderBy(x => x.Key))
            {
                var obj = kvp.Value;
                try
                {
                    bool visible = (bool)(obj.GetType().GetProperty("Visible")?.GetValue(obj) ?? true);
                    if (!visible) continue;
                }
                catch { }

                var displayName = obj.GetDisplayName();
                var category = ObjectClassToCategory(obj.ObjectClass);

                // A third-party unit operation (loaded from unitops\, neither open nor Plus) is
                // grouped under its own ProductName, or a shared "Third-Party" section when it
                // does not override one. Otherwise fall through to the normal grouping below.
                var thirdParty = DWSIM.SharedClasses.Utility.GetThirdPartyPaletteGroup(obj);
                if (thirdParty.IsThirdParty)
                {
                    category = string.IsNullOrEmpty(thirdParty.GroupName) ? "Third-Party" : thirdParty.GroupName;
                }
                // Patreon, refining and bioprocess unit operations stay in the section of their
                // function (Reactors, Exchangers...); the industry buttons above the palette narrow
                // the list down to one industry, as in the classic palette (SimulationObjectsPanel).
                byte[]? iconBytes = null;
                try { iconBytes = obj.GetIconBitmapBytes(); } catch { }
                string? tip = null;
                try { tip = obj.GetDisplayDescription(); } catch { }

                int level = DWSIM.SharedClasses.Utility.GetRequiredAccessLevel(obj);
                var industries = DWSIM.SharedClasses.Utility.GetPaletteIndustries(obj);

                if (!_paletteCategories.ContainsKey(category))
                    _paletteCategories[category] = new List<PaletteItem>();
                _paletteCategories[category].Add(new PaletteItem(displayName, iconBytes, tip, level, industries));
            }
        }

        // Fallback to static list if ObjectList is empty
        if (_paletteCategories.Count == 0)
        {
            foreach (var (cat, items) in FallbackCategories)
            {
                _paletteCategories[cat] = items.Select(n => new PaletteItem(n, null, null)).ToList();
            }
        }

        // ChemSep-column shortcut under Columns (Windows only): a CAPE-OPEN unit operation preset to
        // ChemSep, shown with the distillation-column icon - mirrors the classic WinForms palette
        // (SimulationObjectsPanel). Inserting it routes to the engine's "ChemSep Column" AddObject case.
        if (OperatingSystem.IsWindows() && _paletteCategories.TryGetValue("Columns", out var columnItems)
            && columnItems.All(it => it.name != "ChemSep Column"))
        {
            var icon = columnItems.FirstOrDefault(it => it.name == "Distillation Column")?.icon;
            columnItems.Add(new PaletteItem("ChemSep Column", icon, "ChemSep Rigorous Separation Column (CAPE-OPEN)"));
        }

        // Build collapsible sections for each category, in the classic palette order, with any
        // third-party product groups appended after the built-ins (alphabetical) and the shared
        // "Third-Party" catch-all last.
        var extras = _paletteCategories.Keys.Where(k => !CategoryOrder.Contains(k)).ToList();
        var orderedCats = CategoryOrder.Where(_paletteCategories.ContainsKey)
            .Concat(extras.Where(k => k != "Third-Party").OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
            .Concat(extras.Where(k => k == "Third-Party"));
        foreach (var cat in orderedCats)
        {
            var items = _paletteCategories[cat];

            // --- Category header (clickable toggle) ---
            var arrowText = new TextBlock
            {
                Text = "↓",  // down arrow = expanded
                FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(11),
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.SteelBlue,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 4, 0),
                Width = DWSIM.UI.Shared.Avalonia.UiScale.Size(16)
            };
            var headerLabel = new TextBlock
            {
                Text = L10n.T(cat),
                FontWeight = FontWeight.SemiBold,
                FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(11),
                VerticalAlignment = VerticalAlignment.Center
            };
            var headerPanel = new StackPanel
            {
                Orientation = global::Avalonia.Layout.Orientation.Horizontal,
                Cursor = new Cursor(StandardCursorType.Hand),
                Height = DWSIM.UI.Shared.Avalonia.UiScale.Size(30),
            };
            // Theme-aware band: light in the light variant, dark in the dark one, so the
            // header text (which inherits the theme foreground) stays legible in both.
            headerPanel.Bind(global::Avalonia.Controls.Panel.BackgroundProperty,
                             headerPanel.GetResourceObservable("PaletteHeaderBackground"));
            headerPanel.Children.Add(arrowText);
            headerPanel.Children.Add(headerLabel);

            // --- Items grid (2-column wrap of icon+label) ---
            var itemsPanel = new WrapPanel
            {
                Orientation = global::Avalonia.Layout.Orientation.Horizontal,
                Margin = new Thickness(4, 2, 4, 6)
            };
            var section = new PaletteSection { Category = cat, Header = headerPanel, Items = itemsPanel, Arrow = arrowText };

            foreach (var pit in items)
            {
                var name = pit.name;
                var iconBytes = pit.icon;
                var tip = pit.tip;
                var cell = new StackPanel
                {
                    Orientation = global::Avalonia.Layout.Orientation.Vertical,
                    Width = DWSIM.UI.Shared.Avalonia.UiScale.Size(90),
                    Margin = new Thickness(2, 4),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Tag = name
                };

                // Hover tooltip: the object description, as in the classic UI.
                if (!string.IsNullOrWhiteSpace(tip))
                    global::Avalonia.Controls.ToolTip.SetTip(cell, tip);

                // Icon
                Control iconCtrl;
                if (iconBytes != null && iconBytes.Length > 0)
                {
                    try
                    {
                        using var ms = new MemoryStream(iconBytes);
                        var bmp = new global::Avalonia.Media.Imaging.Bitmap(ms);
                        iconCtrl = new Image
                        {
                            Source = bmp,
                            Width = DWSIM.UI.Shared.Avalonia.UiScale.Size(40),
                            Height = DWSIM.UI.Shared.Avalonia.UiScale.Size(40),
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                    }
                    catch
                    {
                        iconCtrl = new Border
                        {
                            Width = DWSIM.UI.Shared.Avalonia.UiScale.Size(40), Height = DWSIM.UI.Shared.Avalonia.UiScale.Size(40),
                            Background = Brushes.LightGray,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                    }
                }
                else
                {
                    iconCtrl = new Border
                    {
                        Width = DWSIM.UI.Shared.Avalonia.UiScale.Size(40), Height = DWSIM.UI.Shared.Avalonia.UiScale.Size(40),
                        Background = Brushes.LightGray,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                }
                cell.Children.Add(WithLevelBadge(iconCtrl, pit.level));

                // Label
                cell.Children.Add(new TextBlock
                {
                    Text = name,
                    FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(10),
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxWidth = DWSIM.UI.Shared.Avalonia.UiScale.Size(86)
                });

                // Wire double-click to add object
                cell.DoubleTapped += (_, _) =>
                {
                    if (_flowsheet == null) return;
                    var (cx, cy) = ViewCenter();
                    AddPaletteObject(name, cx, cy);
                    AppendLog(L10n.T("Added '{0}'.", name));
                };

                // Wire drag-drop from each cell
                WirePaletteCellDrag(cell, name);

                itemsPanel.Children.Add(cell);
                section.Cells.Add((cell, pit));
            }

            // Toggle expand/collapse on header click
            headerPanel.PointerPressed += (_, _) =>
            {
                bool wasVisible = itemsPanel.IsVisible;
                itemsPanel.IsVisible = !wasVisible;
                arrowText.Text = wasVisible ? "→" : "↓";  // right arrow = collapsed, down = expanded
                // while a search or an industry is on, the sections open by themselves, and the
                // state the user chose comes back when the filter is cleared
                if (!_paletteFiltering) section.UserExpanded = itemsPanel.IsVisible;
            };

            PaletteStack.Children.Add(headerPanel);
            PaletteStack.Children.Add(itemsPanel);
            _paletteSections.Add(section);
        }

        BuildPaletteIndustryBar();
        ApplyPaletteFilter();
    }

    // -------------------------------------------------------------------------
    // Palette search, industry filter and level badges
    // -------------------------------------------------------------------------

    private void WirePaletteSearch()
    {
        _paletteFilterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _paletteFilterTimer.Tick += (_, _) => { _paletteFilterTimer.Stop(); ApplyPaletteFilter(); };
        _paletteSearch.TextChanged += (_, _) => { _paletteFilterTimer.Stop(); _paletteFilterTimer.Start(); };
        _paletteSearch.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { _paletteSearch.Text = ""; e.Handled = true; }
        };

        // the licence check finishes in the background, after the palette is built
        EventHandler onLevel = (_, _) => Dispatcher.UIThread.Post(RefreshPaletteBadges);
        AttachedToVisualTree += (_, _) => DWSIM.SharedClasses.Utility.UserAccessLevelChanged += onLevel;
        DetachedFromVisualTree += (_, _) => DWSIM.SharedClasses.Utility.UserAccessLevelChanged -= onLevel;
    }

    /// <summary>One button per industry that the loaded unit operations belong to, plus "All".</summary>
    private void BuildPaletteIndustryBar()
    {
        _paletteIndustryBar.Children.Clear();
        var industries = DWSIM.SharedClasses.PaletteIndustry.Sort(
            _paletteSections.SelectMany(s => s.Cells).SelectMany(c => c.item.industries ?? Array.Empty<string>()));
        if (_paletteIndustry != null && !industries.Contains(_paletteIndustry)) _paletteIndustry = null;
        _paletteIndustryBar.IsVisible = industries.Count > 0;
        if (industries.Count == 0) return;

        var buttons = new List<global::Avalonia.Controls.Primitives.ToggleButton>();
        bool updating = false;
        foreach (var ind in new string?[] { null }.Concat(industries))
        {
            var b = new global::Avalonia.Controls.Primitives.ToggleButton
            {
                Content = ind != null ? L10n.T(ind) : L10n.T("All"),
                Tag = ind,
                IsChecked = ind == _paletteIndustry,
                FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(10),
                Padding = new Thickness(8, 2),
                Margin = new Thickness(0, 0, 4, 4),
                MinHeight = 0,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            // one button is always on: pressing the selected one again leaves it on
            b.IsCheckedChanged += (_, _) =>
            {
                if (updating) return;
                updating = true;
                if (b.IsChecked == true)
                {
                    _paletteIndustry = b.Tag as string;
                    foreach (var other in buttons) if (other != b) other.IsChecked = false;
                    updating = false;
                    ApplyPaletteFilter();
                }
                else
                {
                    if ((b.Tag as string) == _paletteIndustry) b.IsChecked = true;
                    updating = false;
                }
            };
            buttons.Add(b);
            _paletteIndustryBar.Children.Add(b);
        }
    }

    /// <summary>
    /// Shows the objects that match the search text and the selected industry. A general unit
    /// operation (one that doesn't belong to any industry) shows under every industry, after the
    /// ones of that industry. While a filter is on, every section with a match is open; when the
    /// filter is cleared, the sections go back to the state the user left them in.
    /// </summary>
    private void ApplyPaletteFilter()
    {
        var query = _paletteSearch.Text?.Trim() ?? "";
        bool filtering = query.Length > 0 || _paletteIndustry != null;
        var cmp = StringComparer.OrdinalIgnoreCase;

        foreach (var s in _paletteSections)
        {
            int visible = 0;
            foreach (var (cell, it) in s.Cells)
            {
                var inds = it.industries ?? Array.Empty<string>();
                bool show = (_paletteIndustry == null || inds.Length == 0 || inds.Contains(_paletteIndustry, cmp))
                            && DWSIM.SharedClasses.Utility.PaletteSearchMatches(query, it.name, it.tip ?? "", s.Category, string.Join(" ", inds));
                cell.IsVisible = show;
                if (show) visible++;
            }

            // the objects of the selected industry come first in their section
            var ordered = s.Cells
                .Select((c, i) => (c.cell, first: _paletteIndustry != null && (c.item.industries ?? Array.Empty<string>()).Contains(_paletteIndustry, cmp), i))
                .OrderBy(x => x.first ? 0 : 1).ThenBy(x => x.i).Select(x => x.cell).ToList();
            if (!ordered.SequenceEqual(s.Items.Children))
            {
                s.Items.Children.Clear();
                s.Items.Children.AddRange(ordered);
            }

            s.Header.IsVisible = visible > 0;
            bool expanded = filtering ? visible > 0 : s.UserExpanded;
            s.Items.IsVisible = s.Header.IsVisible && expanded;
            s.Arrow.Text = expanded ? "↓" : "→";
        }

        _paletteFiltering = filtering;
    }

    /// <summary>Puts the level badge on the bottom right corner of an icon (L1, L2 or L3, with a lock
    /// when the user's level is below it). An object that anyone can use keeps its plain icon.</summary>
    private Control WithLevelBadge(Control icon, int level)
    {
        if (level <= 0) return icon;
        var badge = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(3, 0, 3, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, -DWSIM.UI.Shared.Avalonia.UiScale.Size(10), -DWSIM.UI.Shared.Avalonia.UiScale.Size(3)),
        };
        _paletteBadges.Add((badge, level));
        FillLevelBadge(badge, level, DWSIM.SharedClasses.Utility.GetUserAccessLevel());
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        grid.Children.Add(icon);
        grid.Children.Add(badge);
        return grid;
    }

    internal static void FillLevelBadge(Border badge, int level, int userLevel)
    {
        bool locked = userLevel < level;
        var (back, fore, border) = level switch
        {
            1 => (Color.FromRgb(225, 245, 238), Color.FromRgb(8, 80, 65), Color.FromRgb(15, 110, 86)),
            2 => (Color.FromRgb(238, 237, 254), Color.FromRgb(60, 52, 137), Color.FromRgb(83, 74, 183)),
            _ => (Color.FromRgb(250, 238, 218), Color.FromRgb(99, 56, 6), Color.FromRgb(133, 79, 11)),
        };
        var foreBrush = new SolidColorBrush(fore);
        badge.Background = new SolidColorBrush(back);
        badge.BorderBrush = new SolidColorBrush(border);
        var row = new StackPanel { Orientation = global::Avalonia.Layout.Orientation.Horizontal, Spacing = 2 };
        if (locked)
        {
            double s = DWSIM.UI.Shared.Avalonia.UiScale.Size(1);
            var lockIcon = new global::Avalonia.Controls.Canvas { Width = 7 * s, Height = 9 * s, VerticalAlignment = VerticalAlignment.Center };
            lockIcon.Children.Add(new global::Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("M1.5,4.5 V3 A2,2 0 0 1 5.5,3 V4.5"),
                Stroke = foreBrush,
                StrokeThickness = 1.2,
                RenderTransform = new ScaleTransform(s, s),
                RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute)
            });
            var body = new global::Avalonia.Controls.Shapes.Rectangle { Width = 6 * s, Height = 4.5 * s, Fill = foreBrush };
            global::Avalonia.Controls.Canvas.SetLeft(body, 0.5 * s);
            global::Avalonia.Controls.Canvas.SetTop(body, 4.5 * s);
            lockIcon.Children.Add(body);
            row.Children.Add(lockIcon);
        }
        row.Children.Add(new TextBlock
        {
            Text = "L" + level,
            FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(9),
            FontWeight = FontWeight.Bold,
            Foreground = foreBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        badge.Child = row;
        global::Avalonia.Controls.ToolTip.SetTip(badge, locked
            ? L10n.T("Needs a Patreon membership of Level {0} or higher", level)
            : L10n.T("Patreon Level {0} unit operation, included in your membership", level));
    }

    private void RefreshPaletteBadges()
    {
        int userLevel = DWSIM.SharedClasses.Utility.GetUserAccessLevel();
        foreach (var (badge, level) in _paletteBadges) FillLevelBadge(badge, level, userLevel);
    }

    /// <summary>Wires drag-drop from a single palette cell.</summary>
    private static void WirePaletteCellDrag(Control cell, string itemName)
    {
        PointerEventArgs? press = null;
        bool dragging = false;

        cell.AddHandler(PointerPressedEvent, (s, e) =>
        {
            if (e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed)
                press = e;
        }, handledEventsToo: true);

        cell.AddHandler(PointerMovedEvent, async (s, e) =>
        {
            if (press == null || dragging) return;
            if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) { press = null; return; }

            // Check minimum drag distance to avoid accidental drags
            var startPos = press.GetPosition(cell);
            var curPos = e.GetPosition(cell);
            var dx = Math.Abs(curPos.X - startPos.X);
            var dy = Math.Abs(curPos.Y - startPos.Y);
            if (dx < 4 && dy < 4) return;

            dragging = true;
            try
            {
                var data = new DataObject();
                data.Set("PaletteItem", itemName);
                await DragDrop.DoDragDrop(press, data, DragDropEffects.Copy);
            }
            finally
            {
                press = null;
                dragging = false;
            }
        }, handledEventsToo: true);

        cell.AddHandler(PointerReleasedEvent, (s, e) =>
        {
            press = null;
        }, handledEventsToo: true);
    }

    // -------------------------------------------------------------------------
    // View menu panel toggle helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Stored proportions for dock panels that were hidden via the View menu.
    /// When the user toggles a panel off, we save its Proportion here and set
    /// it to 0 so the panel collapses. Toggling it back on restores the saved value.
    /// </summary>
    private readonly Dictionary<string, double> _savedProportions = new();

    private void ToggleDockTool(Dock.Model.Avalonia.Controls.Tool? tool)
    {
        if (tool == null) return;

        var id = tool.Id ?? tool.Title ?? "";
        if (tool.Proportion > 0.01)
        {
            // Currently visible - hide it
            _savedProportions[id] = tool.Proportion;
            tool.Proportion = 0;
        }
        else
        {
            // Currently hidden - restore it
            tool.Proportion = _savedProportions.TryGetValue(id, out var saved) ? saved : 0.20;
            _savedProportions.Remove(id);
        }
    }

    // -------------------------------------------------------------------------
    // URL / utility helpers
    // -------------------------------------------------------------------------

    /// <summary>F1: the tutorials page that explains the selected object, or the Fundamentals track when nothing is selected.</summary>
    private void OpenContextualHelp()
    {
        var obj = _surface?.SelectedObject;
        OpenUrl(obj != null
            ? DWSIM.Automation.FluentAPI.Diagnostics.ContextualHelp.UrlFor(obj.ObjectType, HelpLinks.Language())
            : DWSIM.Automation.FluentAPI.Diagnostics.ContextualHelp.DefaultUrl(HelpLinks.Language()));
    }

    private static void OpenUrl(string url)
    {
        // Use the per-OS opener first; ShellExecute can fail with "no application found" on a machine
        // whose default browser registration is broken (and pops the shell's own error dialog).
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
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true }); }
            catch { }
        }
    }

    // -------------------------------------------------------------------------
    // Data regression
    // -------------------------------------------------------------------------

    /// <summary>
    /// Registers the host launcher behind IFlowsheet.CallDataRegressionUtility, which property
    /// package editors call to regress a binary pair and get the parameters back. The engine
    /// calls it synchronously and expects the result, so the window runs on a nested dispatcher
    /// frame, the same pattern as the CAPE-OPEN picker.
    /// </summary>
    /// <summary>The active window of this app, falling back to the flowsheet window.</summary>
    private Window ActiveOwnerWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var active = desktop.Windows.FirstOrDefault(w => w.IsActive);
            if (active != null) return active;
        }
        return HostWindow;
    }

    /// <summary>
    /// The objects a context-menu command acts on: the whole selection when the clicked object is part
    /// of it, otherwise the clicked object alone.
    /// </summary>
    private List<DWSIM.Interfaces.IGraphicObject> ObjectsForCommand(DWSIM.Interfaces.IGraphicObject clicked)
    {
        var list = new List<DWSIM.Interfaces.IGraphicObject>();
        if (_surface != null && clicked != null && _surface.SelectedObjects.ContainsKey(clicked.Name))
            list.AddRange(_surface.SelectedObjects.Values.Where(o => o != null && !o.IsConnector));
        else if (clicked != null)
            list.Add(clicked);
        return list;
    }

    /// <summary>True (after telling the user) when the whole layout is locked and nothing can be arranged.</summary>
    private bool LayoutIsLocked()
    {
        if (_surface?.LockLayout != true) return false;
        AppendLog(L10n.T("The flowsheet layout is locked. Turn off Lock Layout on the drawing toolbar to arrange the objects."));
        return true;
    }

    /// <summary>Locks or unlocks the position of the objects, as one undo step.</summary>
    private void SetPositionLock(List<DWSIM.Interfaces.IGraphicObject> objects, bool locked)
    {
        if (objects.Count == 0) return;
        try { _flowsheet?.RegisterSnapshot(DWSIM.Interfaces.Enums.SnapshotType.ObjectLayout); } catch { }
        foreach (var o in objects) o.PositionLocked = locked;
        Canvas.Refresh();
        if (objects.Count == 1)
            AppendLog(locked ? L10n.T("{0}: position locked.", objects[0].Tag) : L10n.T("{0}: position unlocked.", objects[0].Tag));
        else
            AppendLog(locked ? L10n.T("{0} objects: position locked.", objects.Count) : L10n.T("{0} objects: position unlocked.", objects.Count));
    }

    /// <summary>The background color and grid of the drawing, from the context menu of an empty area.</summary>
    private void ShowFlowsheetAppearance()
    {
        if (_flowsheet == null) return;
        var window = new FlowsheetAppearanceWindow(_flowsheet.FlowsheetOptions, _surface, () => Canvas.Refresh(),
                                                   on => ChkDrawGrid.IsChecked = on, on => ChkSnapToGrid.IsChecked = on);
        window.Show(HostWindow);
    }

    /// <summary>
    /// The Edit Appearance window for the clicked object, or for the whole selection when the clicked
    /// object is part of it. Works for annotations (text, rectangles, tables) as well.
    /// </summary>
    private void ShowAppearanceEditor(DWSIM.Interfaces.IGraphicObject clicked)
    {
        var objects = ObjectsForCommand(clicked);
        if (objects.Count == 0 || _flowsheet == null) return;
        var window = new AppearanceEditorWindow(_flowsheet, _surface, objects, () => Canvas.Refresh());
        window.Show(HostWindow);
    }

    /// <summary>
    /// The material stream editor asks the host to open the property package editor, which is
    /// what the cog button next to the picker does in the WinForms form.
    /// </summary>
    private void WirePropertyPackageConfigurator()
    {
        DWSIM.UI.Desktop.Editors.MaterialStreamTabbedEditor.ConfigurePropertyPackage = (fs, pp) =>
        {
            var package = pp as DWSIM.Thermodynamics.PropertyPackages.PropertyPackage;
            if (package == null) return;
            new PropertyPackageEditorWindow(fs, package).Show(ActiveOwnerWindow());
        };
    }

    private void WireDataRegressionLauncher()
    {
        DWSIM.FlowsheetBase.FlowsheetBase.DataRegressionLauncher = (comp1, comp2, model) =>
        {
            if (_flowsheet == null) return null!;

            DWSIM.Interfaces.IInteractionParameter? result = null;

            void Show()
            {
                var win = new DataRegressionWindow(_flowsheet, comp1, comp2, model);
                var frame = new DispatcherFrame();
                win.Closed += (_, _) => { result = win.Result; frame.Continue = false; };
                // Own it from whatever window made the call (typically a property package
                // editor), so it does not open behind the caller.
                win.Show(ActiveOwnerWindow());
                Dispatcher.UIThread.PushFrame(frame);
            }

            if (Dispatcher.UIThread.CheckAccess()) Show();
            else Dispatcher.UIThread.Invoke(Show);

            return result!;
        };
    }

    // -------------------------------------------------------------------------
    // CAPE-OPEN
    // -------------------------------------------------------------------------

    /// <summary>
    /// Points the engine's CAPE-OPEN unit-operation picker at the Avalonia one. The engine
    /// calls it synchronously from inside the CapeOpenUO constructor, so the dialog is run on
    /// a nested dispatcher frame rather than awaited.
    /// </summary>
    private void WireCapeOpenSelector()
    {
        if (!OperatingSystem.IsWindows()) return;

        DWSIM.UnitOperations.UnitOperations.CapeOpenUO.SelectorOverride = () =>
        {
            DWSIM.UnitOperations.UnitOperations.Auxiliary.CapeOpen.CapeOpenUnitOpInfo? picked = null;

            void Show()
            {
                var win = new CapeOpenSelectorWindow();
                var frame = new DispatcherFrame();
                win.Closed += (_, _) => { picked = win.Selected; frame.Continue = false; };
                win.Show(HostWindow);
                Dispatcher.UIThread.PushFrame(frame);
            }

            if (Dispatcher.UIThread.CheckAccess()) Show();
            else Dispatcher.UIThread.Invoke(Show);

            return picked!;
        };

        // The ChemSep-column shortcut: scan the registry for ChemSep's CAPE-OPEN object directly,
        // without a picker (the WinForms wait-window path is not built here).
        DWSIM.UnitOperations.UnitOperations.CapeOpenUO.ChemSepFinderOverride = () =>
            DWSIM.UnitOperations.UnitOperations.CapeOpenUO
                .SearchRegisteredUnitOperations(true)
                .FirstOrDefault(x => (x.Name ?? string.Empty).ToLower().Contains("chemsep"))!;
    }

    // -------------------------------------------------------------------------
    // Dynamics: integrator results
    // -------------------------------------------------------------------------

    /// <summary>
    /// Dumps the integrator's monitored-variable history into a new spreadsheet worksheet,
    /// one row per stored time step. Mirrors the Eto integrator's View Results button.
    /// </summary>
    private void WriteIntegratorResultsToSpreadsheet()
    {
        if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }
        if (_spreadsheet == null) { AppendLog(L10n.T("The spreadsheet is not available.")); return; }

        try
        {
            var dm = _flowsheet.DynamicsManager;
            if (!dm.ScheduleList.ContainsKey(dm.CurrentSchedule))
            { AppendLog(L10n.T("Select a schedule first.")); return; }

            var schedule = dm.ScheduleList[dm.CurrentSchedule];
            if (!dm.IntegratorList.ContainsKey(schedule.CurrentIntegrator))
            { AppendLog(L10n.T("The selected schedule doesn't have an integrator.")); return; }

            var integrator = dm.IntegratorList[schedule.CurrentIntegrator];

            if (integrator.MonitoredVariables.Count == 0)
            { AppendLog(L10n.T("Monitored variables aren't defined for this integrator.")); return; }
            if (integrator.MonitoredVariableValues.Count == 0)
            { AppendLog(L10n.T("There aren't any stored results yet. Run the integrator first.")); return; }

            var sheet = _spreadsheet.Grid.NewWorksheet("Integrator Results");
            sheet.RowCount = integrator.MonitoredVariableValues.Count + 1;

            sheet.Cells[0, 0].Data = "Time (ms)";
            int col = 1;
            foreach (var v in integrator.MonitoredVariables)
            {
                sheet.Cells[0, col].Data = v.Description +
                    (string.IsNullOrEmpty(v.PropertyUnits) ? "" : " (" + v.PropertyUnits + ")");
                col += 1;
            }

            // The dictionary is keyed by the timestamp's tick count, not by a step index: the
            // integrator stores it as DateTime.Ticks starting from DateTime zero.
            int row = 1;
            foreach (var item in integrator.MonitoredVariableValues)
            {
                sheet.Cells[row, 0].Data = item.Key / (double)TimeSpan.TicksPerMillisecond;
                col = 1;
                foreach (var v in item.Value)
                {
                    sheet.Cells[row, col].Data =
                        double.TryParse(v.PropertyValue, System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out var d)
                            ? d : (object)v.PropertyValue;
                    col += 1;
                }
                row += 1;
            }

            _spreadsheet.Grid.CurrentWorksheet = sheet;
            if (_dockFactory?.SpreadsheetDocument != null)
                _dockFactory.SpreadsheetDocument.IsActive = true;

            AppendLog(L10n.T("Integrator results written to the spreadsheet ({0} step(s), {1} variable(s)).", row - 1, col - 1));
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Could not write the integrator results: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
        }
    }

    // -------------------------------------------------------------------------
    // Flowsheet export
    // -------------------------------------------------------------------------

    private enum FlowsheetExportFormat { Png, Svg, Pdf }

    /// <summary>
    /// Renders the flowsheet through GraphicsSurface.UpdateCanvas into a SkiaSharp raster,
    /// SVG or PDF surface. The bounds come from ZoomAll on a throwaway clone of the current
    /// zoom/offset so the export always contains the whole drawing, not just the viewport.
    /// </summary>
    private async Task ExportFlowsheetAsync(FlowsheetExportFormat format)
    {
        if (_flowsheet == null || _surface == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }

        var (ext, description) = format switch
        {
            FlowsheetExportFormat.Png => (".png", "PNG Image"),
            FlowsheetExportFormat.Svg => (".svg", "SVG Drawing"),
            _ => (".pdf", "PDF Document")
        };

        var file = await HostWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Flowsheet",
            SuggestedFileName = (SimulationName ?? "flowsheet") + ext,
            DefaultExtension = ext.TrimStart('.'),
            FileTypeChoices = new[]
            {
                new FilePickerFileType(description) { Patterns = new[] { "*" + ext } }
            }
        });

        var path = file?.Path?.LocalPath;
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            // Exports exactly what is on screen, at the current zoom and pan. ZoomAll is not
            // used here: on this surface panning moves the objects themselves, so fitting the
            // drawing for the export would alter the simulation.
            int w = Math.Max(64, (int)Canvas.Bounds.Width);
            int h = Math.Max(64, (int)Canvas.Bounds.Height);

            // the stream colour legend at the export's own density: 2 for the PNG, 1 for the vector formats
            var screenOverlay = _surface.OverlayScale;
            _surface.OverlayScale = format == FlowsheetExportFormat.Png ? 2.0f : 1.0f;
            try
            {
                switch (format)
                {
                    case FlowsheetExportFormat.Png:
                    {
                        // 2x for a usable resolution on screens and in documents.
                        const int scale = 2;
                        using var bmp = new SKBitmap(w * scale, h * scale);
                        using (var canvas = new SKCanvas(bmp))
                        {
                            // UpdateCanvas clears to the theme background itself, so the objects
                            // and the background always read the same light/dark variant.
                            canvas.Scale(scale);
                            _surface.UpdateCanvas(canvas);
                        }
                        using var image = SKImage.FromBitmap(bmp);
                        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                        using var fs = File.Create(path);
                        data.SaveTo(fs);
                        break;
                    }
                    case FlowsheetExportFormat.Svg:
                    {
                        using var stream = new SKFileWStream(path);
                        var writer = new SKXmlStreamWriter(stream);
                        using var canvas = SKSvgCanvas.Create(SKRect.Create(w, h), writer);
                        _surface.UpdateCanvas(canvas);
                        break;
                    }
                    default:
                    {
                        using var stream = new SKFileWStream(path);
                        using var document = SKDocument.CreatePdf(stream);
                        var canvas = document.BeginPage(w, h);
                        _surface.UpdateCanvas(canvas);
                        document.EndPage();
                        document.Close();
                        break;
                    }
                }
            }
            finally
            {
                _surface.OverlayScale = screenOverlay;
            }

            AppendLog(L10n.T("Flowsheet exported to {0}.", path));
            SetStatus("Flowsheet exported.");
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Export failed: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
        }
    }

    private void OpenUtilityWindow(Interfaces.Enums.FlowsheetUtility utility)
    {
        if (_flowsheet == null) { AppendLog(L10n.T("A simulation isn't loaded.")); return; }

        // Pre-select the stream picked on the canvas, if there is one. Every utility
        // window also exposes its own picker, so a non-stream selection is not an error.
        var obj = _surface?.SelectedObject;
        var preselected = obj != null && obj.ObjectType == ObjectType.MaterialStream ? obj.Tag : null;

        try
        {
            Window window = utility switch
            {
                Interfaces.Enums.FlowsheetUtility.TrueCriticalPoint
                    => new TrueCriticalPointWindow(_flowsheet, preselected),
                Interfaces.Enums.FlowsheetUtility.PhaseEnvelopeBinary
                    => new BinaryEnvelopeWindow(_flowsheet),
                _ => new PhaseEnvelopeWindow(_flowsheet, preselected)
            };
            window.Show(HostWindow);
        }
        catch (Exception ex) { AppendLog(L10n.T("Utility error: {0}", ex.Message)); }
    }

    private void OpenMarkdownReportViewer()
    {
        if (_flowsheet == null) return;
        var viewer = new MarkdownReportWindow(_flowsheet, SimulationName + " - Markdown Report Viewer");
        viewer.Show();
    }

    // -------------------------------------------------------------------------
    // Closing confirmation
    // -------------------------------------------------------------------------

    /// <summary>
    /// Asks whether the simulation may be closed and shuts the view down when it may.
    /// The host calls this before removing the document.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        bool? result = null;
        var no  = new Button { Content = "No",  MinWidth = 80, IsDefault = true };
        no.Classes.Add("dialog");
        var yes = new Button { Content = "Yes", MinWidth = 80 };
        yes.Classes.Add("dialog");

        var btnPanel = new StackPanel
        {
            Orientation = global::Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 0, 16, 12)
        };
        btnPanel.Children.Add(no);
        btnPanel.Children.Add(yes);

        var body = new DockPanel();
        DockPanel.SetDock(btnPanel, global::Avalonia.Controls.Dock.Bottom);
        body.Children.Add(btnPanel);
        body.Children.Add(new TextBlock
        {
            Text = "Are you sure you want to close this simulation?\nUnsaved changes will be lost.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            FontSize = DWSIM.UI.Shared.Avalonia.UiScale.Font(13),
            Margin = new Thickness(20, 20, 20, 0)
        });

        var dlg = new Window
        {
            Title = "Close Simulation",
            Width = 380, Height = 160,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = IconHelper.GetWindowIcon(),
            Content = body
        };
        yes.Click += (_, _) => { result = true;  dlg.Close(); };
        no.Click  += (_, _) => { result = false; dlg.Close(); };
        await dlg.ShowDialog(HostWindow);

        if (result != true) return false;

        _backupTimer?.Stop();
        _backupTimer?.Dispose();

        return true;
    }

    // -------------------------------------------------------------------------
    // Extension / Plugin loading for FlowsheetView
    // (Ported from DWSIM.UI.Desktop.Forms Flowsheet.eto.cs lines 2016-2116)
    // -------------------------------------------------------------------------

    /// <summary>
    /// Finds the MainWindow instance via the Avalonia application lifetime.
    /// Returns null when running in file-open-direct mode (no MainWindow).
    /// </summary>
    private static MainWindow? FindMainWindow()
    {
        if (global::Avalonia.Application.Current?.ApplicationLifetime
            is IClassicDesktopStyleApplicationLifetime desktop)
        {
            return desktop.MainWindow as MainWindow;
        }
        return null;
    }

    /// <summary>
    /// Returns the top-level MenuItem matching the given header text
    /// (the "_" mnemonic prefix is stripped for comparison).
    /// </summary>
    /// <summary>Reorders a menu's items by their text (access-key underscores and ellipses ignored). Separators are dropped.</summary>
    private static void SortMenuAlphabetically(MenuItem? menu)
    {
        if (menu == null) return;
        var items = menu.Items.OfType<MenuItem>().ToList();
        static string Key(MenuItem m) => (m.Header?.ToString() ?? "").Replace("_", "").TrimEnd('.').Trim();
        items.Sort((a, b) => string.Compare(Key(a), Key(b), StringComparison.CurrentCultureIgnoreCase));
        menu.Items.Clear();
        foreach (var m in items) menu.Items.Add(m);
    }

    private MenuItem? FindTopLevelMenu(string header)
    {
        return MainMenuBar.Items
            .OfType<MenuItem>()
            .FirstOrDefault(m =>
                (m.Header?.ToString() ?? "").Replace("_", "") == header);
    }

    /// <summary>
    /// The top-level menu an extension collection owns: found by its display text, or created and placed
    /// at the position the collection asks for (before Help when it does not say). A menu created on an
    /// earlier pass of <see cref="LoadFlowsheetExtensions"/> is emptied so its items are not doubled.
    /// </summary>
    private MenuItem FindOrCreateTopLevelMenu(DWSIM.Interfaces.IExtenderCollection extender)
    {
        var header = extender.DisplayText ?? "Extensions";
        var menu = FindTopLevelMenu(header);
        if (menu == null)
        {
            menu = new MenuItem { Header = header };
            var at = (extender as DWSIM.Interfaces.IExtenderCollection2)?.InsertAtPosition ?? -1;
            var help = MainMenuBar.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header?.ToString() ?? "").Replace("_", "") == "Help");
            var last = help != null ? MainMenuBar.Items.IndexOf(help) : MainMenuBar.Items.Count;
            if (at < 0 || at > last) at = last;
            MainMenuBar.Items.Insert(at, menu);
        }
        else if (_ownedExtensionMenus.Contains(menu))
        {
            menu.Items.Clear();
        }
        _ownedExtensionMenus.Add(menu);
        try { (extender as DWSIM.Interfaces.IExtenderCollection2)?.SetMenuItem(menu); } catch { }
        return menu;
    }

    private readonly HashSet<MenuItem> _ownedExtensionMenus = new();

    /// <summary>
    /// Loads FlowsheetView-level extenders (from MainWindow.Extenders).
    /// Mirrors Eto Flowsheet.eto.cs lines 2016-2085.
    /// </summary>
    /// <summary>The extension buttons this flowsheet contributes to the shared menu bar strip.
    /// They live here, not on the strip, so the strip can show only the active flowsheet's set and
    /// the buttons do not pile up as simulations are opened and closed.</summary>
    internal readonly List<global::Avalonia.Controls.Control> ExtensionButtons = new();

    private void LoadFlowsheetExtensions()
    {
        if (_flowsheet == null) return;

        ExtensionButtons.Clear();

        var mform = FindMainWindow();
        if (mform == null) return;

        foreach (DWSIM.Interfaces.IExtenderCollection extender in mform.Extenders)
        {
            // main-window extensions get a menu item here as well: this is the window that
            // has the menus, and the one that can tell an extension which flowsheet is active
            if (extender.Level != DWSIM.Interfaces.Enums.ExtenderLevel.FlowsheetWindow &&
                extender.Level != DWSIM.Interfaces.Enums.ExtenderLevel.MainWindow)
                continue;

            if (extender.Category == DWSIM.Interfaces.Enums.ExtenderCategory.InitializationScript &&
                extender.Level == DWSIM.Interfaces.Enums.ExtenderLevel.MainWindow)
                continue;

            // the collection's own top-level menu, resolved once: FindOrCreateTopLevelMenu empties
            // an owned menu, so calling it per item would keep only the last entry
            MenuItem? collectionMenu = null;

            foreach (var item in extender.Collection)
            {
                if (item is not DWSIM.Interfaces.IExtender ext)
                    continue;

                try
                {
                    // SetFlowsheetGUI may fail if the extension hard-casts to an
                    // Eto-specific type or touches Eto APIs internally. Catch any
                    // exception so the rest of the initialization (SetFlowsheet,
                    // menu item, Run) still proceeds. This also guards against
                    // third-party extensions we don't control.
                    if (ext is DWSIM.Interfaces.IExtender6 ext6)
                    {
                        try { ext6.SetFlowsheetGUI(this); }
                        catch (Exception exGui)
                        {
                            Console.WriteLine($"Extension '{ext.DisplayText}': SetFlowsheetGUI not compatible with Avalonia ({exGui.GetType().Name}); continuing without GUI reference.");
                        }
                    }

                    ext.SetFlowsheet(_flowsheet);

                    if (extender.Category == DWSIM.Interfaces.Enums.ExtenderCategory.InitializationScript)
                    {
                        ext.Run();
                    }
                    else
                    {
                        // Create a menu item for this extension
                        var menuItem = new MenuItem
                        {
                            Header = ext.DisplayText,
                            // the icon the extension supplies; the screwdriver for those without one
                            Icon = IconHelper.MIcon(ExtensionImage(ext), "\U0001FA9B")
                        };
                        menuItem.Click += (_, _) =>
                        {
                            try { ext.Run(); }
                            catch (Exception ex)
                            {
                                Debug.WriteLine($"Error running extension {ext.DisplayText}: {ex}");
                            }
                        };

                        // Add to the appropriate top-level menu based on category
                        MenuItem? targetMenu = extender.Category switch
                        {
                            DWSIM.Interfaces.Enums.ExtenderCategory.File      => FindTopLevelMenu("File"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Edit      => FindTopLevelMenu("Edit"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Settings  => FindTopLevelMenu("Edit"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.View      => FindTopLevelMenu("View"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Tools     => FindTopLevelMenu("Tools"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Utilities => FindTopLevelMenu("Utilities"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Dynamics  => FindTopLevelMenu("Dynamics"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Optimization => FindTopLevelMenu("Flowsheet Analysis"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Results   => FindTopLevelMenu("Results"),
                            DWSIM.Interfaces.Enums.ExtenderCategory.Help      => FindTopLevelMenu("Help"),
                            // a collection filed under NewItem brings its own top-level menu, named after
                            // the collection, the way the Windows interface gives the Operator Training
                            // extender a menu of its own
                            DWSIM.Interfaces.Enums.ExtenderCategory.NewItem   => collectionMenu ??= FindOrCreateTopLevelMenu(extender),
                            _ => null
                        };

                        if (targetMenu != null)
                        {
                            var at = ext.InsertAtPosition;
                            if (at >= 0 && at < targetMenu.Items.Count) targetMenu.Items.Insert(at, menuItem);
                            else targetMenu.Items.Add(menuItem);
                        }

                        // the Windows interface keeps one entry at the right of its menu strip,
                        // the assistant, and leaves everything else on a menu. A main-window
                        // extension filed under Tools is that kind of entry.
                        if (extender.Level == DWSIM.Interfaces.Enums.ExtenderLevel.MainWindow &&
                            extender.Category == DWSIM.Interfaces.Enums.ExtenderCategory.Tools)
                            AddExtensionButton(ext);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error loading extension {extender.DisplayText}: {ex}");
                }
            }
        }

        // The menu-bar extension strip is built by SetActiveFlowsheet, which ran when the view was
        // added - before the flowsheet loaded and these buttons existed - so the strip came out
        // empty. Re-apply them now that ExtensionButtons is populated, or the assistant button (and
        // any other MainWindow/Tools extension) never shows.
        // extensions land at the end of their menus in load order; Tools and Utilities are long
        // enough that an alphabetical list is the only way to find anything in them
        SortMenuAlphabetically(FindTopLevelMenu("Tools"));
        SortMenuAlphabetically(FindTopLevelMenu("Utilities"));

        mform.RefreshExtensionButtons(this);
    }

    /// <summary>
    /// Shows a page served on the machine itself on a panel docked to the right of the flowsheet,
    /// where the Windows interface docks the assistant.
    /// </summary>
    public void ShowWebPanel(string title, string url)
    {
        if (_dockFactory == null) return;

        // The macOS WebView binding (Avalonia.WebView.MacCatalyst over ObjCRuntime) aborts the
        // process under .NET 8+: AppKit registration reflects for GetFunctionPointerForDelegateInternal,
        // which is now an ambiguous match, and throws from a static constructor that cannot be caught
        // here, taking the whole app down with SIGABRT. The page is served locally, so on macOS open
        // it in the system browser instead of embedding it.
        if (OperatingSystem.IsMacOS())
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { AppendLog(L10n.T("Could not open '{0}': {1}", title, ex.Message)); }
            return;
        }

        // The Linux binding builds its browser through WebKitGTK 4.0 and waits for it on this
        // thread. Where that library is missing (Ubuntu 24.04 and later ship only 4.1) the wait never
        // ends and the whole window freezes (dwsim10 issue #92), so check for it before embedding.
        if (OperatingSystem.IsLinux() && !LinuxEmbeddedBrowserAvailable())
        {
            AppendLog(L10n.T("'{0}' opens in your web browser: the panel needs WebKitGTK 4.0 (libwebkit2gtk-4.0-37), which is not installed.", title));
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { AppendLog(L10n.T("Could not open '{0}': {1}", title, ex.Message)); }
            return;
        }

        if (_dockFactory.WebTool != null)
        {
            // already open: just bring it forward. The host builds its own browser when shown.
            _dockFactory.WebTool.Title = title;
            _dockFactory.ShowWebTool();
            return;
        }

        try
        {
            _dockFactory.OpenWebTool(title, new Uri(url));
        }
        catch (Exception ex)
        {
            AppendLog(L10n.T("Could not open '{0}' here: {1}", title, ex.Message));
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }

    private static bool? _linuxEmbeddedBrowser;

    /// <summary>True when the GTK 3 and WebKitGTK 4.0 libraries the Linux web view binds to load.</summary>
    private static bool LinuxEmbeddedBrowserAvailable()
    {
        if (_linuxEmbeddedBrowser is bool known) return known;

        static bool Loads(string name)
        {
            if (!System.Runtime.InteropServices.NativeLibrary.TryLoad(name, out var handle)) return false;
            System.Runtime.InteropServices.NativeLibrary.Free(handle);
            return true;
        }

        _linuxEmbeddedBrowser = Loads("libgtk-3.so.0") && Loads("libwebkit2gtk-4.0.so.37");
        return _linuxEmbeddedBrowser.Value;
    }

    /// <summary>
    /// Puts an extension on the toolbar, using the icon it publishes. An extension with no icon is
    /// reachable from its menu only.
    /// </summary>
    private static byte[]? ExtensionImage(DWSIM.Interfaces.IExtender ext)
    {
        try { return ext.DisplayImage; }
        catch { return null; }
    }

    private void AddExtensionButton(DWSIM.Interfaces.IExtender ext)
    {
        byte[]? png = null;
        try { png = ext.DisplayImage; } catch { }

        // icon and name side by side, as the entry on the Windows menu strip shows them
        var row = new StackPanel
        {
            Orientation = global::Avalonia.Layout.Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
        };

        try
        {
            if (png == null || png.Length == 0) throw new InvalidOperationException("no icon");
            using var stream = new MemoryStream(png);
            row.Children.Add(new Image
            {
                Source = new global::Avalonia.Media.Imaging.Bitmap(stream),
                Width = 18,
                Height = 18,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Extension '{ext.DisplayText}': icon not usable ({ex.GetType().Name}).");
        }

        row.Children.Add(new TextBlock
        {
            Text = ext.DisplayText,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
        });

        var button = new Button { Content = row };
        button.Classes.Add("toolbar");
        ToolTip.SetTip(button, ext.DisplayText);

        button.Click += (_, _) =>
        {
            try { ext.Run(); }
            catch (Exception ex) { AppendLog(L10n.T("Error running {0}: {1}", ext.DisplayText, ex.Message)); }
        };

        // collect the button on this flowsheet; the main window puts the active flowsheet's
        // buttons on the strip and takes them off when it stops being active, so they do not
        // accumulate across opened and closed simulations
        ExtensionButtons.Add(button);
    }

    /// <summary>
    /// Populates the Plugins menu with items from MainWindow.Plugins.
    /// Mirrors Eto Flowsheet.eto.cs lines 2087-2116.
    /// </summary>
    private void LoadFlowsheetPlugins()
    {
        if (_flowsheet == null) return;

        var mform = FindMainWindow();
        if (mform == null) return;

        var pluginItems = new List<MenuItem>();

        foreach (DWSIM.Interfaces.IUtilityPlugin5 iplugin in mform.Plugins)
        {
            var mi = new MenuItem
            {
                Header = iplugin.Name,
                Tag = iplugin.UniqueID,
                Icon = IconHelper.MIcon("\U0001F50C") // electric plug
            };
            mi.Click += (_, _) =>
            {
                try
                {
                    iplugin.SetFlowsheet(_flowsheet);
                    // IUtilityPlugin5.UtilityForm is typed as Object;
                    // in the Eto UI it returns an Eto.Forms.Form.
                    // If a plugin returns an Avalonia Window, show it directly.
                    var form = iplugin.UtilityForm;
                    if (form is Window avWin)
                    {
                        avWin.Show();
                    }
                    else
                    {
                        Console.WriteLine($"Plugin '{iplugin.Name}' returned a non-Avalonia form type; cannot display.");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error running plugin {iplugin.Name}: {ex.Message}");
                }
            };
            pluginItems.Add(mi);
        }

        foreach (var pi in pluginItems)
            MenuPlugins.Items.Add(pi);

        // Neither edition ships utility plugins by default; a top-level menu that is always
        // empty is just noise, so hide it until the plugins/ folder actually contributes one.
        MenuPlugins.IsVisible = MenuPlugins.Items.Count > 0;
    }
}
