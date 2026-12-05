using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using DWSIM.Localization;

namespace DWSIM.UI.Desktop.Avalonia;

public class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<global::Avalonia.Controls.DataGrid, object> _translatedGrids = new();

    /// <summary>
    /// Translates the texts of the windows as they load (nothing changes in English). The column
    /// headers of the data grids are translated here, because the shared library doesn't
    /// reference the data grid; a column added later is translated when it comes in.
    /// </summary>
    private static void InstallTranslator()
    {
        var T = DWSIM.UI.Shared.Avalonia.UiTranslator.Lookup;
        DWSIM.UI.Shared.Avalonia.UiTranslator.Install();
        if (!DWSIM.UI.Shared.Avalonia.UiTranslator.Installed) return;
        void Translate(global::Avalonia.Controls.DataGridColumn col)
        {
            if (col.Header is string h && T(h) is string t) col.Header = t;
        }
        DWSIM.UI.Shared.Avalonia.UiTranslator.AddHandler(c =>
        {
            if (c is not global::Avalonia.Controls.DataGrid g || DWSIM.UI.Shared.Avalonia.UiTranslator.GetNoTranslate(g)) return;
            foreach (var col in g.Columns) Translate(col);
            if (_translatedGrids.TryGetValue(g, out _)) return;
            _translatedGrids.Add(g, new object());
            g.Columns.CollectionChanged += (s, e) =>
            {
                if (e.NewItems == null) return;
                foreach (var col in e.NewItems.OfType<global::Avalonia.Controls.DataGridColumn>()) Translate(col);
            };
        });
    }

    public override void RegisterServices()
    {
        base.RegisterServices();

        // the canvas lives in the netstandard bridge and cannot reference the engine itself
        DWSIM.UI.Shared.Avalonia.FlowsheetCanvas.KeyboardStateSink =
            (shift, ctrl, alt) => DWSIM.GlobalSettings.KeyboardState.SetState(shift, ctrl, alt);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // An exception that escapes a UI event handler would otherwise end the process at once
        // (issue #133: a connection the surface refused closed the app on macOS). Report it in the
        // active simulation's log and keep running, as the classic edition does with its error form.
        global::Avalonia.Threading.Dispatcher.UIThread.UnhandledException += OnUIThreadException;

        // Persisted settings are written back on close, but were never read back at startup:
        // UIScalingFactor, DarkMode, UILanguage and the rest always came up at their defaults
        // (scaling reverted to 1.0 every restart). Load them before anything reads them.
        try { DWSIM.GlobalSettings.Settings.LoadSettings("dwsim_newui.ini"); } catch { }

        // The Inspector always starts disabled: it slows every calculation down, and a session that
        // needs its reports turns it on from the toolbar or the settings.
        DWSIM.GlobalSettings.Settings.InspectorEnabled = false;

        // Honor the persisted DarkMode flag. Engine wrote it last session; we read it here
        // before any window is shown so the choice is reflected from the splash onward.
        if (DWSIM.GlobalSettings.Settings.DarkMode)
            RequestedThemeVariant = ThemeVariant.Dark;

        // The language of the interface, before any text is translated. A change in the settings
        // takes effect at the next start. Until the user chooses one, DWSIM follows the system.
        if (DWSIM.GlobalSettings.Settings.UILanguageFollowsSystem)
            DWSIM.GlobalSettings.Settings.UILanguage = DWSIM.Localization.L10n.SystemLanguage();
        DWSIM.UI.Shared.Avalonia.Localization.SetCulture(DWSIM.GlobalSettings.Settings.UILanguage);
        InstallTranslator();

        // Apply the persisted UI scaling factor before any window is built, so the whole interface -
        // fonts, control heights and menu icons - comes up at the chosen size (issue #17).
        ApplyUIScaling();

        // no window may come up bigger than the screen, or its title bar ends up out of reach
        WindowFit.Install();

        // copying flowsheet objects also puts the XML on the system clipboard, so it can be pasted
        // elsewhere. Reading back is what the engine keeps in process: the Avalonia clipboard is
        // asynchronous and the engine asks for the text from the UI thread, where waiting deadlocks.
        DWSIM.FlowsheetBase.FlowsheetBase.ClipboardTextWriter = text =>
        {
            var clipboard = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?
                .MainWindow?.Clipboard;

            _ = clipboard?.SetTextAsync(text);
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var filePath = desktop.Args?.FirstOrDefault(IsFlowsheetFile);

            var main = new MainWindow();
            desktop.MainWindow = main;

            // a file passed on the command line opens as the first document of the shell
            if (filePath != null)
                main.Opened += (_, _) => main.OpenFlowsheetFile(filePath);

            InstallFileActivationHandler(main);

            desktop.Exit += (_, _) => { if (RestartOnExit) StartAgain(); };
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// True when the user asked to restart DWSIM (after a change of language): the program starts
    /// again once it exits. The main window clears it if the user decides to keep DWSIM open.
    /// </summary>
    internal static bool RestartOnExit { get; set; }

    /// <summary>Closes the main window, which asks about the open simulations, and starts DWSIM again once it exits.</summary>
    internal static void RequestRestart()
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop || desktop.MainWindow == null) return;
        RestartOnExit = true;
        desktop.MainWindow.Close();
    }

    private static void StartAgain()
    {
        try
        {
            var exe = System.Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = System.AppContext.BaseDirectory };
            // a framework-dependent build that runs as "dotnet DWSIM.UI.Desktop.Avalonia.dll"
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", System.StringComparison.OrdinalIgnoreCase))
                psi.ArgumentList.Add(typeof(App).Assembly.Location);
            System.Diagnostics.Process.Start(psi);
        }
        catch { }
    }

    private void OnUIThreadException(object? sender, global::Avalonia.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        var ex = e.Exception is System.Reflection.TargetInvocationException tie && tie.InnerException != null
            ? tie.InnerException : e.Exception;

        System.Console.Error.WriteLine("Unhandled exception on the UI thread: " + ex);

        var main = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
        var fs = main?.ActiveFlowsheet?.CurrentFlowsheet;
        if (fs == null) return; // nowhere to report it: let the runtime handle it as before

        try
        {
            fs.ShowMessage(L10n.T("Unexpected error: {0}", ex.Message), DWSIM.Interfaces.IFlowsheet.MessageType.GeneralError);
            e.Handled = true;
        }
        catch { }
    }

    /// <summary>
    /// Scales the whole interface by the persisted UI scaling factor. Every control reads
    /// FontSizeNormal (see App.axaml), so multiplying the font-size resources and the text-control
    /// minimum height scales fonts, buttons, tabs and input fields together; menu icons follow via
    /// IconHelper. Base values match those defined in App.axaml. Applied once at startup (issue #17).
    /// </summary>
    private void ApplyUIScaling()
    {
        var scale = DWSIM.GlobalSettings.Settings.UIScalingFactor;
        if (scale <= 0) scale = 1.0;
        scale = System.Math.Max(0.5, System.Math.Min(3.0, scale));

        Resources["ControlContentThemeFontSize"] = 12.0 * scale;
        Resources["FontSizeNormal"] = 12.0 * scale;
        Resources["FontSizeSmall"] = 11.0 * scale;
        Resources["TextControlThemeMinHeight"] = 24.0 * scale;

        // Controls built in code (object editors, the Objects palette, the integrator panel)
        // read the same factor so their hard-coded sizes follow the preference too.
        DWSIM.UI.Shared.Avalonia.UiScale.Factor = scale;

        // Control geometry that App.axaml styles keep fixed would otherwise stay at its
        // unscaled size while the fonts grow, so buttons, tabs, grids and toolbars read these
        // resources and grow with the same factor (issue: scaling looked cramped and icons
        // stayed small).
        Resources["ControlMinHeight"] = 28.0 * scale;
        Resources["ControlPadding"] = new Thickness(12.0 * scale, 5.0 * scale);
        Resources["TabHeaderMinHeight"] = 34.0 * scale;
        Resources["TabStripHeight"] = 28.0 * scale;
        Resources["DataGridRowHeight"] = 28.0 * scale;
        Resources["DataGridHeaderHeight"] = 24.0 * scale;
        Resources["ToolbarIconSize"] = 16.0 * scale;
        Resources["ToolbarButtonMinSize"] = 32.0 * scale;
        Resources["SubToolbarButtonMinSize"] = 24.0 * scale;
        Resources["VdividerHeight"] = 18.0 * scale;

        IconHelper.IconFontSize = 14.0 * scale;

        // The Semi theme gives every control its height and padding from its own resources
        // (32 px text boxes, combo boxes, spinners, buttons, menu bar items and tabs; 16 px
        // check boxes), which the font resources above do not touch. At 1.0 the theme values
        // stand; at any other factor they are read back from the theme and rewritten scaled,
        // so the whole control shrinks or grows with the text instead of the text alone.
        if (System.Math.Abs(scale - 1.0) < 1e-9) return;

        foreach (var key in new[]
        {
            "SemiHeightControlSmall", "SemiHeightControlDefault", "SemiHeightControlLarge",
            "ButtonSmallHeight", "ButtonDefaultHeight", "ButtonLargeHeight",
            "TextBoxSmallHeight", "TextBoxDefaultHeight", "TextBoxLargeHeight", "TextBoxTextAreaHeight",
            "ComboBoxSmallHeight", "ComboBoxDefaultHeight", "ComboBoxLargeHeight",
            "NumericUpDownSmallHeight", "NumericUpDownDefaultHeight", "NumericUpDownLargeHeight",
            "AutoCompleteBoxSmallHeight", "AutoCompleteBoxDefaultHeight", "AutoCompleteBoxLargeHeight",
            "TopLevelMenuItemMinHeight", "TabItemCardDefaultHeight",
            "CheckBoxBoxWidth", "CheckBoxBoxHeight", "CheckBoxBoxGlyphWidth", "CheckBoxBoxGlyphHeight"
        })
            ScaleThemeDouble(key, scale);

        foreach (var key in new[]
        {
            "ButtonSmallPadding", "ButtonDefaultPadding", "ButtonLargePadding",
            "TextBoxContentPadding", "TextBoxInnerLeftContentPadding", "TextBoxInnerRightContentPadding",
            "TextBoxTextAreaContentPadding",
            "ComboBoxSelectorDefaultPadding", "ComboBoxItemDefaultPadding",
            "TopLevelMenuItemPadding", "MenuItemPadding", "ListBoxItemDefaultPadding",
            "RadioButtonButtonSmallPadding", "RadioButtonButtonDefaultPadding", "RadioButtonButtonLargePadding"
        })
            ScaleThemeThickness(key, scale);
    }

    /// <summary>Rewrites a theme size resource multiplied by the scaling factor.</summary>
    private void ScaleThemeDouble(string key, double scale)
    {
        if (this.TryGetResource(key, ActualThemeVariant, out var value) && value is double d)
            Resources[key] = d * scale;
    }

    /// <summary>Rewrites a theme padding resource multiplied by the scaling factor.</summary>
    private void ScaleThemeThickness(string key, double scale)
    {
        if (this.TryGetResource(key, ActualThemeVariant, out var value) && value is Thickness t)
            Resources[key] = new Thickness(t.Left * scale, t.Top * scale, t.Right * scale, t.Bottom * scale);
    }

    private static bool IsFlowsheetFile(string path)
    {
        return !string.IsNullOrEmpty(path) && File.Exists(path) &&
               (path.EndsWith(".dwxmz", System.StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".dwxml", System.StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(".xml", System.StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Opens the files the operating system hands to a running application. macOS never puts a
    /// double-clicked document on the command line: it sends it to the application delegate, which
    /// reaches us as a file activation. Without this, opening a flowsheet from Finder or from a
    /// link in a report starts DWSIM with nothing loaded.
    /// </summary>
    private void InstallFileActivationHandler(MainWindow main)
    {
        if (TryGetFeature(typeof(IActivatableLifetime)) is not IActivatableLifetime activatable) return;

        var ready = main.IsLoaded;
        var pending = new List<string>();

        main.Opened += (_, _) =>
        {
            ready = true;
            foreach (var path in pending) main.OpenFlowsheetFile(path);
            pending.Clear();
        };

        activatable.Activated += (_, e) =>
        {
            if (e is not FileActivatedEventArgs fileArgs) return;

            foreach (var item in fileArgs.Files)
            {
                var path = item.TryGetLocalPath();
                if (!IsFlowsheetFile(path)) continue;

                // the activation can arrive before the shell window exists, so hold on to it
                if (ready) main.OpenFlowsheetFile(path); else pending.Add(path);
            }
        };
    }
}
