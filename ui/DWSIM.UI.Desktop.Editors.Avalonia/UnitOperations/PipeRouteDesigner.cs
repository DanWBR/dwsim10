using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using DWSIM.Drawing.SkiaSharp.PlantDesigner;
using DWSIM.Interfaces;
using DWSIM.Interfaces.Enums;
using DWSIM.UI.Shared.Avalonia;
using SkiaSharp;
using Pipe = DWSIM.UnitOperations.UnitOperations.Pipe;

namespace DWSIM.UI.Desktop.Editors
{
    public static partial class PipeEditor
    {
        /// <summary>The cube edge the designer opens with, m.</summary>
        private const double RouteGridStep = 1.0;

        /// <summary>
        /// Opens the 2.5D designer of the pipe's route: the profile drawn as legs on a cube grid with its fittings on the
        /// points; Apply to Profile writes the drawing back as sections and calls <paramref name="applied"/>.
        /// </summary>
        private static void ShowRouteDesigner(Pipe pipe, List<string> fittings, List<Material> materials,
            List<(string Nominal, string Item, double DE, double DI)> sizes, Action applied)
        {
            var flowsheet = pipe.GetFlowsheet();
            var session = new PipeRouteSession(
                () => pipe.Profile.ToDrawing(RouteGridStep),
                (d, rep, elbows) =>
                {
                    flowsheet.RegisterSnapshot(SnapshotType.ObjectData, pipe);
                    return pipe.Profile.ApplyDrawing(d, rep, elbows);
                },
                fittings);
            session.ProfileChanged = applied;
            var designer = new RouteDesigner(session, materials, sizes);
            var window = AvaloniaCommon.GetDefaultEditorForm(pipe.GraphicObject.Tag + ": Route (2.5D)", 1240, 780, designer.Root, false);
            designer.CloseWindow = window.Close;
            using (var icon = typeof(PipeEditor).Assembly.GetManifestResourceStream(typeof(PipeEditor).Assembly.GetManifestResourceNames().First(n => n.EndsWith("pipe-route.png"))))
                window.Icon = new WindowIcon(icon);
            window.Show();
        }

        /// <summary>The widgets of the route designer, wired to a <see cref="PipeRouteSession"/>.</summary>
        private sealed class RouteDesigner
        {
            private readonly PipeRouteSession _s;
            private readonly List<Material> _materials;
            private readonly List<(string Nominal, string Item, double DE, double DI)> _sizes;
            private readonly PlantViewCanvas _canvas = new PlantViewCanvas();
            private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            private bool _loading, _fitted, _dirty;
            private string _armed = "";
            private DateTime _armedAt;

            public readonly Control Root;
            public Action CloseWindow = () => { };

            private ToggleButton _select, _pipe, _snap, _lockH, _lockV, _lockX, _lockY, _lockZ;
            private ComboBox _place, _size, _material;
            private TextBlock _level;
            private TextBox _stepH, _stepV;
            private Button _undo, _redo;

            public RouteDesigner(PipeRouteSession session, List<Material> materials, List<(string Nominal, string Item, double DE, double DI)> sizes)
            {
                _s = session;
                _materials = materials;
                _sizes = sizes;
                _s.Status = text => { _status.Text = text ?? ""; _status.ClearValue(TextBlock.ForegroundProperty); };
                _s.Editor.Changed += (o, e) => _dirty = true;
                _canvas.Controller = _s.Controller;

                var root = new DockPanel();
                foreach (var bar in new[] { ViewBar(), ToolBar(), ProfileBar() })
                {
                    DockPanel.SetDock(bar, Dock.Top);
                    root.Children.Add(bar);
                }
                var bottom = new DockPanel { Margin = new Thickness(8, 4, 8, 6) };
                var close = Btn("Close", Close);
                close.MinWidth = 100;
                DockPanel.SetDock(close, Dock.Right);
                bottom.Children.Add(close);
                bottom.Children.Add(_status);
                DockPanel.SetDock(bottom, Dock.Bottom);
                root.Children.Add(bottom);
                root.Children.Add(new Border
                {
                    Child = _canvas,
                    BorderThickness = new Thickness(0, 1, 0, 1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(50, 128, 128, 128))
                });
                Root = root;

                _s.Controller.StateChanged += Sync;
                Sync();
                _status.Text = _s.Summary();

                // fit once the canvas has its size
                _canvas.LayoutUpdated += (o, e) =>
                {
                    if (_fitted || _canvas.Bounds.Width < 10) return;
                    _fitted = true;
                    double sc = TopLevel.GetTopLevel(_canvas)?.RenderScaling ?? 1.0;
                    var v = _s.View;
                    v.Options.UiScale = (float)sc;
                    v.Options.Dark = _canvas.IsDark;
                    v.Camera.Width = _canvas.Bounds.Width * sc; v.Camera.Height = _canvas.Bounds.Height * sc;
                    v.FitAll();
                    Back();
                };
            }

            private static Button Btn(string text, Action click)
            {
                var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
                b.Click += (o, e) => click();
                return b;
            }

            private static WrapPanel Bar() { return new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 4, 8, 2) }; }

            private static void Add(WrapPanel bar, Control c, double left = 0)
            {
                c.Margin = new Thickness(left, 0, 6, 2);
                c.VerticalAlignment = VerticalAlignment.Center;
                bar.Children.Add(c);
            }

            private static TextBlock Label(string text) { return new TextBlock { Text = text }; }

            /// <summary>True on the second click of a two-click confirmation (within ten seconds of the first).</summary>
            private bool Confirmed(string what)
            {
                if (_armed == what && (DateTime.Now - _armedAt).TotalSeconds < 10) { _armed = ""; return true; }
                _armed = what; _armedAt = DateTime.Now;
                return false;
            }

            private void Warn(string text)
            {
                _status.Text = text;
                _status.Foreground = Brushes.DarkOrange;
            }

            /// <summary>The camera, the display toggles, undo and delete, and the picture.</summary>
            private Control ViewBar()
            {
                var v = _s.View;
                var bar = Bar();
                Add(bar, Btn("Isometric", () => { v.Camera.SetView(CameraView.IsoSE, _s.Controller.Now); Back(); }));
                Add(bar, Btn("Plan", () => { v.Camera.SetView(CameraView.Plan, _s.Controller.Now); Back(); }));
                Add(bar, Btn("Front", () => { v.Camera.SetView(CameraView.Front, _s.Controller.Now); Back(); }));
                Add(bar, Btn("Turn Left", () => { v.Camera.Turn(-1, _s.Controller.Now); Back(); }));
                Add(bar, Btn("Turn Right", () => { v.Camera.Turn(1, _s.Controller.Now); Back(); }));
                Add(bar, Btn("Fit", () => { v.FitAll(); Back(); }));
                Add(bar, Toggle("Labels", v.Options.ShowLabels, b => v.Options.ShowLabels = b), 10);
                Add(bar, Toggle("Sizes", v.Options.ShowSizes, b => v.Options.ShowSizes = b));
                Add(bar, Toggle("Elevations", v.Options.ShowElevations, b => v.Options.ShowElevations = b));
                Add(bar, Toggle("Grid", v.Options.ShowGrid, b => v.Options.ShowGrid = b));
                Add(bar, _undo = Btn("Undo", () => { _s.Undo(); Back(); }), 10);
                Add(bar, _redo = Btn("Redo", () => { _s.Redo(); Back(); }));
                Add(bar, Btn("Delete", () => { _s.DeleteSelection(); Back(); }));
                Add(bar, Btn("Export PNG...", async () => await Export()), 10);
                return bar;
            }

            private ToggleButton Toggle(string text, bool on, Action<bool> set)
            {
                var t = new ToggleButton { Content = text, IsChecked = on };
                t.IsCheckedChanged += (o, e) => { if (!_loading) { set(t.IsChecked == true); Back(); } };
                return t;
            }

            /// <summary>The drawing tools: select, pipe and place, working level, cube edges and axis lock.
            /// They follow the controller, so that the keys and the buttons stay in step.</summary>
            private Control ToolBar()
            {
                var ctl = _s.Controller;
                var bar = Bar();
                Func<string, Action, ToggleButton> tb = (text, act) =>
                {
                    var t = new ToggleButton { Content = text };
                    t.Click += (o, e) => { if (!_loading) { act(); Back(); } };
                    return t;
                };
                Func<AxisLock, Action> lk = l => () => _s.SetLock(ctl.Lock == l ? AxisLock.Auto : l);
                Add(bar, _select = tb("Select", () => _s.SetTool(PlantTool.Select)));
                Add(bar, _pipe = tb("Pipe", () => _s.SetTool(PlantTool.Pipe)));
                Add(bar, Label("Fitting:"), 6);
                var kinds = new List<string> { "(none)" };
                kinds.AddRange(_s.View.Kinds.Select(k => k.Name));
                Add(bar, _place = new ComboBox { Width = 210, ItemsSource = kinds, SelectedIndex = 0 });
                ToolTip.SetTip(_place, "Pick a fitting, then click a point of the route (or a pipe, which is split there)");
                _place.SelectionChanged += (o, e) =>
                {
                    if (_loading) return;
                    int i = _place.SelectedIndex - 1;
                    _s.SetPlaceKind(i >= 0 ? _s.View.Kinds[i].Id : null);
                    Back();
                };
                Add(bar, Label("Level:"), 10);
                Add(bar, Btn("Down", () => { _s.ShiftLevel(-1); Back(); }));
                Add(bar, _level = new TextBlock { MinWidth = 90, TextAlignment = TextAlignment.Center });
                Add(bar, Btn("Up", () => { _s.ShiftLevel(1); Back(); }));
                Add(bar, Label("Step (m):"), 10);
                Add(bar, _stepH = new TextBox { Width = 60 });
                Add(bar, Label("/"));
                Add(bar, _stepV = new TextBox { Width = 60 });
                Action steps = () =>
                {
                    if (_loading) return;
                    double h, w;
                    var ci = CultureInfo.CurrentCulture;
                    if (!double.TryParse(_stepH.Text, NumberStyles.Float, ci, out h)) h = 0;
                    if (!double.TryParse(_stepV.Text, NumberStyles.Float, ci, out w)) w = 0;
                    _s.SetSteps(h, w);
                };
                _stepH.LostFocus += (o, e) => steps(); _stepV.LostFocus += (o, e) => steps();
                _stepH.KeyDown += (o, e) => { if (e.Key == Key.Enter) { steps(); Back(); } };
                _stepV.KeyDown += (o, e) => { if (e.Key == Key.Enter) { steps(); Back(); } };
                Add(bar, _snap = tb("Snap", () => _s.SetSnap(_snap.IsChecked == true)));
                Add(bar, Label("Axis:"), 10);
                Add(bar, _lockH = tb("H", lk(AxisLock.Horizontal))); Add(bar, _lockV = tb("V", lk(AxisLock.Vertical)));
                Add(bar, _lockX = tb("X", lk(AxisLock.X))); Add(bar, _lockY = tb("Y", lk(AxisLock.Y))); Add(bar, _lockZ = tb("Z", lk(AxisLock.Z)));
                return bar;
            }

            /// <summary>The pipe new legs get, the elbows, and the way back to the profile.</summary>
            private Control ProfileBar()
            {
                var bar = Bar();
                var pen = _s.Editor.Drawing.Pen;
                Add(bar, Label("Pipe:"));
                var sizeNames = _sizes.Select(x => x.Nominal + ": " + x.Item).ToList();
                int sizeIndex = -1; double best = double.MaxValue;
                for (int i = 0; i < _sizes.Count; i++)
                {
                    double d = Math.Abs(_sizes[i].DE * 0.0254 - pen.OuterDiameterM) + Math.Abs(_sizes[i].DI * 0.0254 - pen.InnerDiameterM);
                    if (d < best) { best = d; sizeIndex = i; }
                }
                if (best > 1e-4) sizeIndex = -1;
                Add(bar, _size = new ComboBox { Width = 330, ItemsSource = sizeNames, SelectedIndex = sizeIndex, PlaceholderText = "(as drawn)" });
                Add(bar, _material = new ComboBox { Width = 170, ItemsSource = _materials.Select(m => m.Display).ToList(), SelectedIndex = Material.IndexOf(_materials, pen.Material) });
                ToolTip.SetTip(_size, "The pipe of the new legs; the selected legs take it too");
                ToolTip.SetTip(_material, "The wall material of the new legs; the selected legs take it too");
                _size.SelectionChanged += (o, e) => { if (!_loading) { PenChanged(); Back(); } };
                _material.SelectionChanged += (o, e) => { if (!_loading) { PenChanged(); Back(); } };

                var elbows = new CheckBox { Content = "Elbows at new corners", IsChecked = _s.AddElbows };
                ToolTip.SetTip(elbows, "When the drawing is applied, a new corner without an elbow or bend gets an elbow of 45, 90 or 180 degrees, by its angle");
                elbows.IsCheckedChanged += (o, e) => _s.AddElbows = elbows.IsChecked == true;
                Add(bar, elbows, 10);
                var read = Btn("Read Profile", () =>
                {
                    if (_dirty && !Confirmed("read")) { Warn("Read the drawing again from the profile? The changes here are replaced (Undo brings them back). Click Read Profile again to go on."); return; }
                    _s.ReadProfile();
                    _dirty = false;
                    Back();
                });
                ToolTip.SetTip(read, "Draws the profile again as the table has it");
                Add(bar, read, 10);
                var apply = Btn("Apply to Profile", () =>
                {
                    var rep = _s.Apply();
                    if (rep.Ok) _dirty = false;
                    else { _status.Foreground = Brushes.Red; }
                    Back();
                });
                apply.FontWeight = FontWeight.SemiBold;
                ToolTip.SetTip(apply, "Writes the drawing to the hydraulic profile: a section for each straight run, the fittings on the points, an elbow at each new corner");
                Add(bar, apply);
                return bar;
            }

            private void PenChanged()
            {
                var pen = _s.Editor.Drawing.Pen.Clone();
                int i = _size.SelectedIndex;
                if (i >= 0)
                {
                    pen.OuterDiameterM = _sizes[i].DE * 0.0254;
                    pen.InnerDiameterM = _sizes[i].DI * 0.0254;
                    pen.Size = _sizes[i].DE.ToString("0.###", CultureInfo.InvariantCulture) + "\" OD";
                }
                int m = _material.SelectedIndex;
                if (m >= 0) pen.Material = _materials[m].Stored;
                _s.SetPen(pen);
            }

            private void Sync()
            {
                var ctl = _s.Controller;
                var g = _s.Editor.Drawing.Grid;
                _loading = true;
                _select.IsChecked = ctl.Tool == PlantTool.Select;
                _pipe.IsChecked = ctl.Tool == PlantTool.Pipe;
                _place.SelectedIndex = ctl.Tool == PlantTool.Place && ctl.PlaceKind != null ? _s.View.Kinds.IndexOf(ctl.PlaceKind) + 1 : 0;
                _level.Text = g.Level + " (z = " + g.LevelZ.ToString("0.###", CultureInfo.CurrentCulture) + " m)";
                if (!_stepH.IsFocused) _stepH.Text = g.StepH.ToString("0.###", CultureInfo.CurrentCulture);
                if (!_stepV.IsFocused) _stepV.Text = g.StepV.ToString("0.###", CultureInfo.CurrentCulture);
                _snap.IsChecked = g.Snap;
                _lockH.IsChecked = ctl.Lock == AxisLock.Horizontal; _lockV.IsChecked = ctl.Lock == AxisLock.Vertical;
                _lockX.IsChecked = ctl.Lock == AxisLock.X; _lockY.IsChecked = ctl.Lock == AxisLock.Y; _lockZ.IsChecked = ctl.Lock == AxisLock.Z;
                _undo.IsEnabled = _s.Editor.CanUndo;
                _redo.IsEnabled = _s.Editor.CanRedo;
                _loading = false;
            }

            /// <summary>Redraws and gives the keyboard back to the canvas, so that the shortcuts keep working after a toolbar click.</summary>
            private void Back()
            {
                _canvas.Redraw();
                _canvas.Focus();
            }

            private void Close()
            {
                if (_dirty && !Confirmed("close"))
                {
                    Warn("The drawing has changes that aren't in the profile. Click Apply to Profile to keep them, or Close again to leave them.");
                    return;
                }
                CloseWindow();
            }

            private async System.Threading.Tasks.Task Export()
            {
                var top = TopLevel.GetTopLevel(_canvas);
                if (top == null) return;
                var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Export PNG", SuggestedFileName = "pipe-route.png", DefaultExtension = "png",
                    FileTypeChoices = new[] { new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } } }
                });
                var path = file?.TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;
                try { _s.ExportPng(path, Math.Max((int)_s.View.Camera.Width, 1600), Math.Max((int)_s.View.Camera.Height, 1000)); }
                catch (Exception ex) { _status.Text = ex.Message; _status.Foreground = Brushes.Red; }
            }
        }

        /// <summary>
        /// The Avalonia canvas of a plant view: it renders the view into a bitmap at the screen's pixel density with the
        /// engine's renderer and passes the pointer and the keyboard to the controller, in device pixels.
        /// </summary>
        internal sealed class PlantViewCanvas : Control
        {
            private WriteableBitmap _bitmap;
            private PlantViewController _ctl;
            private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            private MouseButton _pressed = MouseButton.None;

            public PlantViewCanvas()
            {
                Focusable = true;
                ClipToBounds = true;
                _timer.Tick += (s, e) => { if (_ctl == null || !_ctl.Tick()) _timer.Stop(); };
                PointerPressed += OnPressed;
                PointerReleased += OnReleased;
                PointerMoved += OnMoved;
                PointerExited += (s, e) => _ctl?.PointerLeave();
                PointerWheelChanged += (s, e) => { var p = Dev(e.GetPosition(this)); _ctl?.Wheel(e.Delta.Y, p.X, p.Y); e.Handled = true; };
                DoubleTapped += (s, e) => { var p = Dev(e.GetPosition(this)); _ctl?.DoubleClick(p.X, p.Y); };
                KeyDown += (s, e) => { if (_ctl != null && _ctl.KeyDown(e.Key.ToString(), Mods(e.KeyModifiers))) { e.Handled = true; Redraw(); } };
                ActualThemeVariantChanged += (s, e) => { if (_ctl != null) { _ctl.View.Options.Dark = IsDark; InvalidateVisual(); } };
            }

            public bool IsDark { get { return ActualThemeVariant == ThemeVariant.Dark; } }

            public PlantViewController Controller
            {
                get { return _ctl; }
                set
                {
                    if (_ctl != null) _ctl.Invalidated -= Redraw;
                    _ctl = value;
                    if (_ctl != null) _ctl.Invalidated += Redraw;
                    InvalidateVisual();
                }
            }

            /// <summary>Redraws, and keeps redrawing while the camera turns to a new view.</summary>
            public void Redraw()
            {
                InvalidateVisual();
                if (_ctl != null && _ctl.View.Camera.Animating && !_timer.IsEnabled) _timer.Start();
            }

            private double Scale { get { return TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0; } }

            private Point Dev(Point p) { double s = Scale; return new Point(p.X * s, p.Y * s); }

            private static KeyMods Mods(KeyModifiers m)
            {
                return ((m & KeyModifiers.Shift) != 0 ? KeyMods.Shift : 0) | ((m & KeyModifiers.Control) != 0 ? KeyMods.Ctrl : 0) | ((m & KeyModifiers.Alt) != 0 ? KeyMods.Alt : 0);
            }

            private static PointerButton? Btn(MouseButton b)
            {
                switch (b)
                {
                    case MouseButton.Left: return PointerButton.Left;
                    case MouseButton.Middle: return PointerButton.Middle;
                    case MouseButton.Right: return PointerButton.Right;
                    default: return null;
                }
            }

            private void OnPressed(object sender, PointerPressedEventArgs e)
            {
                Focus();
                var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
                _pressed = kind == PointerUpdateKind.RightButtonPressed ? MouseButton.Right : kind == PointerUpdateKind.MiddleButtonPressed ? MouseButton.Middle : MouseButton.Left;
                var b = Btn(_pressed);
                var p = Dev(e.GetPosition(this));
                if (_ctl != null && b.HasValue) _ctl.PointerDown(p.X, p.Y, b.Value, Mods(e.KeyModifiers));
                e.Pointer.Capture(this);
                e.Handled = true;
            }

            private void OnMoved(object sender, PointerEventArgs e)
            {
                var p = Dev(e.GetPosition(this));
                _ctl?.PointerMove(p.X, p.Y, Mods(e.KeyModifiers));
            }

            private void OnReleased(object sender, PointerReleasedEventArgs e)
            {
                var b = Btn(e.InitialPressMouseButton != MouseButton.None ? e.InitialPressMouseButton : _pressed);
                var p = Dev(e.GetPosition(this));
                if (_ctl != null && b.HasValue) _ctl.PointerUp(p.X, p.Y, b.Value, Mods(e.KeyModifiers));
                _pressed = MouseButton.None;
                e.Pointer.Capture(null);
                e.Handled = true;
            }

            public override void Render(DrawingContext context)
            {
                int logW = (int)Bounds.Width, logH = (int)Bounds.Height;
                if (logW <= 0 || logH <= 0) return;
                double s = Scale;
                int w = Math.Max(1, (int)(logW * s)), h = Math.Max(1, (int)(logH * s));
                if (_bitmap == null || _bitmap.PixelSize.Width != w || _bitmap.PixelSize.Height != h)
                {
                    _bitmap?.Dispose();
                    _bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96 * s, 96 * s), PixelFormats.Bgra8888, AlphaFormat.Premul);
                }
                using (var fb = _bitmap.Lock())
                {
                    var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                    using (var surface = SKSurface.Create(info, fb.Address, fb.RowBytes))
                    {
                        if (_ctl != null)
                        {
                            var v = _ctl.View;
                            v.Options.UiScale = (float)s;
                            v.Options.Dark = IsDark;
                            v.Camera.Width = w; v.Camera.Height = h;
                            PlantRenderer.Render(surface.Canvas, v);
                        }
                        else surface.Canvas.Clear(SKColors.White);
                        surface.Canvas.Flush();
                    }
                }
                context.DrawImage(_bitmap, new Rect(0, 0, logW, logH));
            }
        }
    }
}
