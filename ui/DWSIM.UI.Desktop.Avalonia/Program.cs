//    Entry point of the DWSIM desktop application.
//
//    This file is part of DWSIM.
//
//    DWSIM is free software: you can redistribute it and/or modify
//    it under the terms of the GNU General Public License as published by
//    the Free Software Foundation, either version 3 of the License, or
//    (at your option) any later version.
//
//    DWSIM is distributed in the hope that it will be useful,
//    but WITHOUT ANY WARRANTY; without even the implied warranty of
//    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//    GNU General Public License for more details.
//
//    You should have received a copy of the GNU General Public License
//    along with DWSIM.  If not, see <http://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.WebView.Desktop;
using System;

namespace DWSIM.UI.Desktop.Avalonia;

class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // IronPython reads the console encoding while it builds its standard streams, and a legacy
        // code page has no data item there, so the language fails to load with "No data is
        // available for encoding 1252". Registering the provider and running the console in UTF-8
        // keeps that path on an encoding the runtime knows.
        PrepareTextEncodings();

        // a second DWSIM an extension started to work without any window (a digital twin's forecast)
        var workerExit = 0;
        if (DWSIM.SharedClasses.HeadlessWorker.TryRun(ref workerExit))
        {
            Environment.Exit(workerExit);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

        // an update downloaded in this session is installed now that the windows are closed
        DWSIM.SharedClasses.UpdateCheck.RunPendingInstaller();
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void PrepareTextEncodings()
    {
        // the legacy code pages, which the engine reads simulation files and databases with
        try { System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance); }
        catch (Exception ex) { Console.WriteLine("Could not register the legacy code pages: " + ex.Message); }

        // scripts run through IronPython, which builds its standard streams from the console
        // encoding; UTF-8 is one the runtime can describe, a legacy code page is not
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; }
        catch (Exception) { }

        try { Console.InputEncoding = System.Text.Encoding.UTF8; }
        catch (Exception) { }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        // No .WithInterFont(): use each platform's own UI font (Segoe UI on Windows, San Francisco
        // on macOS, the fontconfig default on Linux), which the OS rasterises with native hinting and
        // reads sharper than the bundled Inter, closer to the WinForms edition.
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseDesktopWebView()
            .LogToTrace()
            // The toolbar and palette icons are Unicode symbol/emoji glyphs. Windows (Segoe UI Emoji)
            // and macOS (Apple Color Emoji) cover them; a stock Linux install often ships no font that
            // does, so those icons showed as empty boxes. Ship two small monochrome fonts and register
            // them as fallbacks - the platform UI font stays primary, these only fill the glyphs it
            // lacks (issue #56). Monochrome also means the glyphs honour the foreground colour we set
            // on some of them (the green Solve, red Abort).
            .With(new FontManagerOptions
            {
                FontFallbacks = new[]
                {
                    new FontFallback { FontFamily = new FontFamily("avares://DWSIM.UI.Desktop.Avalonia/Assets/Fonts#Noto Sans Symbols2") },
                    new FontFallback { FontFamily = new FontFamily("avares://DWSIM.UI.Desktop.Avalonia/Assets/Fonts#Noto Emoji") },
                }
            });

        // WSLg and some VMs present a blank window with the GPU compositor; force Avalonia's own
        // software renderer when asked, so the app can be verified there. Opt-in, off by default.
        if (Environment.GetEnvironmentVariable("DWSIM_SOFTWARE_RENDER") == "1")
            builder = builder.With(new global::Avalonia.X11PlatformOptions
            {
                RenderingMode = new[] { global::Avalonia.X11RenderingMode.Software }
            });

        return builder;
    }
}
