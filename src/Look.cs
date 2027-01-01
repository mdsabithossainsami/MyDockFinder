// Colours, glyphs, small custom controls and the blurred popup window everything is built from.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DockFinder
{
    public static class Look
    {
        static bool dark; /// set only while one bar is being built in the opposite colours
        [ThreadStatic] public static bool? Force;
        public static bool Dark { get { return Force ?? dark; } set { dark = value; } }
        /// Size of every panel, menu and label.
        public static double Zoom { get { return Math.Max(0.8, Math.Min(1.6, Cfg.D("normal.uiscale", 100) / 100)); } }
        /// 1 blurred by Windows, 2 clear, 3 solid, 4 blurred wallpaper, 5 our own glass (Lens). "Auto" uses our own where Windows cannot blur.
        public static int Glass { get { if (Health.Safe) return 4; int k = Cfg.I("themes.glass"); return k != 0 ? k : Cfg.I("state.glass", 2) == 1 ? 1 : 5; } }
        /// Who paints: a bar alone is so little that the processor does it, which saves the graphics driver's hundred megabytes. The Dock with its movements gets the graphics card.
        public static bool Plain { get { int k = Cfg.I("visual.render"); return k == 2 || k == 0 && !Cfg.B("dockfinder.mydock", true); } }
        public static void Draw() { var k = Plain ? System.Windows.Interop.RenderMode.SoftwareOnly : System.Windows.Interop.RenderMode.Default; if (RenderOptions.ProcessRenderMode != k) RenderOptions.ProcessRenderMode = k; }
        public static double Radius(string part) { return 1 + (Cfg.B("themes.enable_" + part) ? Cfg.D("themes.blur_" + part, 15) : Cfg.D("normal.blurvalue", 15)) * 0.8; }
        public static double Opacity(string part) { return Cfg.B("themes.enable_" + part) ? Cfg.D("themes.opacity_" + part, 50) / 100 : part == "finder" ? 0.42 : part == "dock" ? 0.36 : 0.8; }
        public static Color Pick(string key, Color def) { try { var s = Cfg.S(key); return s == "" ? def : (Color)ColorConverter.ConvertFromString(s); } catch { return def; } }
        public static event Action Changed;
        public static Color Fg { get { return Dark ? Color.FromRgb(245, 245, 247) : Color.FromRgb(28, 28, 30); } }
        public static Brush FgB { get { return Br(Fg); } }
        public static Brush Fg2B { get { return Br(Color.FromArgb(Dark ? (byte)150 : (byte)140, Fg.R, Fg.G, Fg.B)); } }
        public static Brush HoverB { get { return Br(Dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0)); } }
        public static Brush CardB { get { return Br(Dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(120, 255, 255, 255)); } }
        public static Brush LineB { get { return Br(Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0)); } }
        public static Color Tint { get { var c = Dark ? Color.FromRgb(34, 34, 38) : Color.FromRgb(240, 240, 245); double k = Cfg.D("themes.opacity_wallpapercolor") / 100 * 0.5; if (k <= 0) return c; var w = Paper.Average; return Color.FromRgb((byte)(c.R + (w.R - c.R) * k), (byte)(c.G + (w.G - c.G) * k), (byte)(c.B + (w.B - c.B) * k)); } }
        public static readonly FontFamily Glyphs = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static FontFamily Font { get { return new FontFamily(Cfg.S("font.allfont", "Segoe UI Variable Text, Segoe UI") + ", Nirmala UI, Segoe UI, Segoe UI Emoji"); } }
        public static double FontScale { get { return Math.Max(0.7, Math.Min(1.6, Cfg.D("font.scale", 100) / 100)); } }
        public static FontWeight Weight(FontWeight w) { return Cfg.B("font.bold") && w == FontWeights.Normal ? FontWeights.SemiBold : w; }

        public static Color Accent
        {
            get
            {
                switch (Cfg.I("normal.accentcolor", 1))
                {
                    case 2: return Color.FromRgb(155, 81, 224); case 3: return Color.FromRgb(247, 79, 158); case 4: return Color.FromRgb(255, 82, 87);
                    case 5: return Color.FromRgb(247, 130, 27); case 6: return Color.FromRgb(245, 185, 10); case 7: return Color.FromRgb(98, 186, 70);
                    case 8: return Color.FromRgb(140, 140, 145);
                    case 9: var g = SystemParameters.WindowGlassColor; return Color.FromRgb(g.R, g.G, g.B);
                    case 10: return Paper.Vivid; case 11: return Pick("normal.accentcustom", Color.FromRgb(10, 122, 255)); default: return Color.FromRgb(10, 122, 255);
                }
            }
        }
        public static readonly string[] AccentNames = { "Blue", "Purple", "Pink", "Red", "Orange", "Yellow", "Green", "Graphite", "Follow OS", "Follow wallpaper color", "Custom" };
        public static Brush AccentB { get { return Br(Accent); } }
        /// The accent colour for signs and words: lighter on dark glass, where it would be hard to read.
        public static Brush AccentInk { get { var c = Accent; double k = Dark ? 0.38 : 0; return Br(Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k))); } }
        public static SolidColorBrush Br(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Color A(double a, Color c) { return Color.FromArgb((byte)Math.Max(0, Math.Min(255, a * 255)), c.R, c.G, c.B); }

        public static bool OsDark()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0; }
            catch { return false; }
        }
        public static void SetOsDark(bool dark)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            { k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord); k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord); }
            IntPtr r, s = Marshal.StringToHGlobalUni("ImmersiveColorSet");
            N.SendMessageTimeout(new IntPtr(0xffff), 0x1A, IntPtr.Zero, s, 2, 200, out r); Marshal.FreeHGlobal(s); Update();
        }
        /// normal.darkmode: 1 light, 2 dark, 3 follow Windows, 4 automatic by sunrise / sunset
        public static void Update()
        {
            bool d; int m = Cfg.I("normal.darkmode", 3);
            if (m == 4)
            {
                TimeSpan a, b; if (!TimeSpan.TryParse(Cfg.S("normal.sunrise", "6:00"), out a)) a = TimeSpan.FromHours(6); if (!TimeSpan.TryParse(Cfg.S("normal.sunset", "18:00"), out b)) b = TimeSpan.FromHours(18);
                var n = DateTime.Now.TimeOfDay; d = n < a || n >= b;
                if (Cfg.B("normal.darkmodesystem") && OsDark() != d) { Dark = d; SetOsDark(d); }
            }
            else d = m == 2 || (m == 3 && OsDark());
            if (d == Dark && inited) return; inited = true; Dark = d; Raise();
        }
        static bool inited;
        public static void Raise() { if (Changed != null) Changed(); }

        /// blur strength 0-100 → tint opacity; section = finder / menu / window / folder / dock
        public static void Blur(IntPtr h, string part, bool on = true)
        {
            double op = Cfg.B("themes.enable_" + part) ? Cfg.D("themes.opacity_" + part, 50) / 100 : (Dark ? 0.62 : 0.60);
            var t = Tint; int k = Glass; if (k >= 4) { N.Acrylic(h, 1, 0, 0, 0, on, 2); return; }
            // clear glass has no blur behind it, so panels with text need a stronger tint
            if (k == 2 && !Cfg.B("themes.enable_" + part)) op = part == "dock" ? 0.55 : part == "finder" ? 0.66 : 0.93; if (k == 3) op = 1;
            N.Acrylic(h, (byte)(op * 255), t.R, t.G, t.B, on, k == 1 ? 4 : 2);
        }
        /// Windows stops blurring in battery saver, and when its transparency effects are off: each of these states is looked at once.
        public static string GlassKey { get { bool tr = true; try { tr = Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1)) != 0; } catch { } return Environment.OSVersion.Version + (Sys.Power.saver == 1 ? " saver" : "") + (tr ? "" : " plain"); } }
        static bool probing; public static async void GlassTick() { if (probing || App.Locked || Cfg.I("themes.glass") != 0 || Cfg.S("state.glassos") == GlassKey) return; probing = true; try { await ProbeBlur(); } finally { probing = false; } }
        /// Some Windows builds paint "blur behind" as a flat colour. Put a tiny white window under a tiny glass one, look at the pixel, and remember the answer.
        public static async System.Threading.Tasks.Task ProbeBlur()
        {
            var m = Mon.At(1).Bounds; int x = m.R - 50, y = m.T + 120; HwndSource a = null; Popup b = null;
            try
            {
                Func<Color, HwndSource> mk = c => { var p = new HwndSourceParameters("DockFinder glass check", 48, 48) { WindowStyle = unchecked((int)0x90000000), ExtendedWindowStyle = (int)(N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT) }; p.SetPosition(x, y); var s = new HwndSource(p); s.CompositionTarget.BackgroundColor = c; s.RootVisual = new Border { Background = new SolidColorBrush(c) }; return s; };
                a = mk(Colors.White); N.SetWindowPos(a.Handle, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE);
                b = new Popup { Dismiss = false, Rounding = 1, SizeToContent = SizeToContent.Manual, Width = 40, Height = 40 }; b.Show(); N.Acrylic(b.H, 120, 0, 0, 0); N.SetWindowPos(b.H, N.TOPMOST, x, y, 48, 48, N.SWP_NOACTIVATE);
                Func<int> pick = () => { using (var bmp = new System.Drawing.Bitmap(1, 1)) { using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(x + 24, y + 24, 0, 0, bmp.Size); return bmp.GetPixel(0, 0).G; } };
                // real glass changes with what is behind it, a flat colour does not
                await System.Threading.Tasks.Task.Delay(600); int light = pick(); ((Border)a.RootVisual).Background = Brushes.Black; await System.Threading.Tasks.Task.Delay(400); int black = pick(); if (Popup.Quiet) Log.Write("glass check " + light + " " + black);
                int now = light - black > 40 ? 1 : 2; bool change = Cfg.I("state.glass", 2) != now; Cfg.Set("state.glass", now, false); Cfg.Set("state.glassos", GlassKey, false); if (change) Raise();
            }
            catch (Exception e) { Log.Write("glass check", e); }
            finally { if (b != null) b.Close(); if (a != null) a.Dispose(); }
        }
    }

    public static class UI
    {
        public static TextBlock Text(string s, double size = 13, Brush b = null, FontWeight? w = null)
        {
            return new TextBlock { Text = s, FontSize = size * Look.FontScale, Foreground = b ?? Look.FgB, FontFamily = Look.Font, FontWeight = Look.Weight(w ?? FontWeights.Normal), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static TextBlock Glyph(int code, double size = 16, Brush b = null)
        {
            return new TextBlock { Text = char.ConvertFromUtf32(code), FontFamily = Look.Glyphs, FontSize = size, Foreground = b ?? Look.FgB, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        }
        /// The accent colour with a little light from above.
        public static Brush AccentG { get { var c = Look.Accent; Func<double, Color> up = k => Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k)); var b = new LinearGradientBrush(up(0.16), c, 90); b.Freeze(); return b; } }
        public static Brush EdgeB { get { return Lens.Shine ? cards[Look.Dark ? 0 : 1] : Brushes.Transparent; } }
        static readonly Brush[] cards = { Fall(46, 14), Fall(210, 80) }; static Brush Fall(byte a, byte b) { var g = new LinearGradientBrush(Color.FromArgb(a, 255, 255, 255), Color.FromArgb(b, 255, 255, 255), 90); g.Freeze(); return g; }
        /// Gives way a little under the finger.
        public static void Springy(FrameworkElement b, double to = 0.96)
        {
            var z = new ScaleTransform(1, 1); b.RenderTransform = z; b.RenderTransformOrigin = new Point(0.5, 0.5); Action<double> go = v => { var a = new DoubleAnimation(v, TimeSpan.FromMilliseconds(v < 1 ? 70 : 190)) { EasingFunction = new QuadraticEase() }; z.BeginAnimation(ScaleTransform.ScaleXProperty, a); z.BeginAnimation(ScaleTransform.ScaleYProperty, a); };
            b.PreviewMouseLeftButtonDown += (s, e) => go(to); b.PreviewMouseLeftButtonUp += (s, e) => go(1); b.MouseLeave += (s, e) => { if (z.ScaleX != 1) go(1); };
        }
        public static Border Hover(UIElement child, Action click, double radius = 7, Thickness? pad = null)
        {
            var b = new Border { Child = child, CornerRadius = new CornerRadius(radius), Background = Brushes.Transparent, Padding = pad ?? new Thickness(6, 4, 6, 4) };
            var own = Look.Force == null ? null : Look.HoverB; b.MouseEnter += (s, e) => b.Background = own ?? Look.HoverB; b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            if (click != null) b.MouseLeftButtonUp += (s, e) => { e.Handled = true; Log.Try("click", click); };
            return b;
        }
        public static Border Button(string s, Action click, bool primary = false)
        {
            var t = Text(s, 13, primary ? Brushes.White : Look.FgB); t.HorizontalAlignment = HorizontalAlignment.Center;
            Brush n = primary ? AccentG : Look.Br(Look.Dark ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0)), over = primary ? n : Look.Br(Look.Dark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(42, 0, 0, 0));
            var b = new Border { Child = t, Background = n, BorderBrush = primary ? cards[0] : EdgeB, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 4, 13, 5), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += (x, e) => { b.Background = over; if (primary) b.Opacity = 0.9; }; b.MouseLeave += (x, e) => { b.Background = n; b.Opacity = 1; }; Springy(b);
            b.MouseLeftButtonUp += (x, e) => { e.Handled = true; Log.Try("button " + s, click); };
            return b;
        }
        public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) if (x != null) p.Children.Add(x); return p; }
        public static StackPanel Col(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) if (x != null) p.Children.Add(x); return p; }
        public static DockPanel Split(UIElement left, UIElement right)
        {
            var d = new DockPanel { LastChildFill = true }; DockPanel.SetDock(right, System.Windows.Controls.Dock.Right); d.Children.Add(right); d.Children.Add(left); return d;
        }
        public static Border Card(UIElement c, double pad = 12) { return new Border { Child = c, Background = Look.CardB, BorderBrush = EdgeB, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(13), Padding = new Thickness(Math.Max(0, pad - 1)) }; }
        public static FrameworkElement Line() { return new Border { Height = 1, Background = Look.LineB, Margin = new Thickness(8, 5, 8, 5) }; }
        public static T With<T>(this T e, Action<T> a) { a(e); return e; }
        public static T M<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }

        public static Border Input(string val, Action<string> changed, double width = 200, string hint = null, bool live = true)
        {
            var box = new TextBox { Text = val, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.FgB, CaretBrush = Look.FgB, FontSize = 13 * Look.FontScale, FontFamily = Look.Font, VerticalContentAlignment = VerticalAlignment.Center };
            var tip = Text(hint ?? "", 13, Look.Fg2B); tip.IsHitTestVisible = false; tip.Margin = new Thickness(3, 0, 0, 0);
            tip.Visibility = string.IsNullOrEmpty(val) ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { tip.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (live) changed(box.Text); };
            if (!live) { box.LostKeyboardFocus += (s, e) => changed(box.Text); box.KeyDown += (s, e) => { if (e.Key == Key.Enter) changed(box.Text); }; }
            var g = new Grid(); g.Children.Add(tip); g.Children.Add(box);
            return new Border { Child = g, Width = width, Background = Look.CardB, BorderBrush = Look.LineB, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center, Tag = box }.With(q => { box.GotKeyboardFocus += (s, e) => q.BorderBrush = Look.AccentB; box.LostKeyboardFocus += (s, e) => q.BorderBrush = Look.LineB; });
        }
        public static ScrollViewer Scroll(UIElement c)
        {
            var s = new ScrollViewer { Content = c, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            s.Resources.Add(typeof(ScrollBar), BarStyle); return s;
        }
        static Style bar;
        static Style BarStyle
        {
            get
            {
                return bar ?? (bar = (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
<Setter Property='Width' Value='9'/><Setter Property='MinWidth' Value='9'/><Setter Property='Background' Value='Transparent'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
<Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border x:Name='b' CornerRadius='2.5' Margin='2,1' Background='#70888888'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#C0888888'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
</ControlTemplate></Setter.Value></Setter></Style>"));
            }
        }
    }

    public class Toggle : FrameworkElement
    {
        public bool On; public Action<bool> Flip; double t;
        static readonly DependencyProperty TP = DependencyProperty.Register("TT", typeof(double), typeof(Toggle), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public Toggle(bool on, Action<bool> f) { On = on; Flip = f; Width = 38; Height = 22; VerticalAlignment = VerticalAlignment.Center; SetValue(TP, on ? 1.0 : 0.0); }
        public void Set(bool on) { On = on; BeginAnimation(TP, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase() }); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { e.Handled = true; Set(!On); Log.Try("toggle", () => Flip(On)); }
        protected override void OnRender(DrawingContext dc)
        {
            t = (double)GetValue(TP); var off = Look.Dark ? Color.FromRgb(90, 90, 95) : Color.FromRgb(205, 205, 210); var a = Look.Accent;
            var c = Color.FromRgb((byte)(off.R + (a.R - off.R) * t), (byte)(off.G + (a.G - off.G) * t), (byte)(off.B + (a.B - off.B) * t));
            dc.DrawRoundedRectangle(Look.Br(c), null, new Rect(0, 0, 38, 22), 11, 11); dc.DrawRoundedRectangle(null, new Pen(Look.Br(Color.FromArgb(24, 0, 0, 0)), 1), new Rect(0.5, 0.5, 37, 21), 10.5, 10.5);
            dc.DrawEllipse(Look.Br(Color.FromArgb(40, 0, 0, 0)), null, new Point(11 + 16 * t, 11.8), 9.4, 9.4);
            dc.DrawEllipse(Brushes.White, null, new Point(11 + 16 * t, 11), 9, 9);
        }
    }

    public class Slide : FrameworkElement
    {
        public double Min, Max, Value; public Action<double> Moved; public int Icon; bool drag;
        /// thick = the filled control-centre style with a glyph inside
        public Slide(double min, double max, double v, Action<double> moved, double width = 190, int icon = 0)
        { Min = min; Max = max; Value = Math.Max(min, Math.Min(max, v)); Moved = moved; Width = width; Icon = icon; Height = icon != 0 ? 24 : 20; VerticalAlignment = VerticalAlignment.Center; }
        public void Set(double v) { if (drag) return; Value = Math.Max(Min, Math.Min(Max, v)); InvalidateVisual(); }
        void At(MouseEventArgs e) { double p = (e.GetPosition(this).X - Height / 2) / Math.Max(1, ActualWidth - Height); Value = Min + Math.Max(0, Math.Min(1, p)) * (Max - Min); InvalidateVisual(); Log.Try("slider", () => Moved(Value)); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { drag = true; CaptureMouse(); At(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) At(e); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); drag = false; }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { drag = false; ReleaseMouseCapture(); e.Handled = true; }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (Icon == 0) return; Value = Math.Max(Min, Math.Min(Max, Value + Math.Sign(e.Delta) * (Max - Min) / 50)); InvalidateVisual(); Moved(Value); e.Handled = true; }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = Height, p = Max > Min ? (Value - Min) / (Max - Min) : 0, x = h / 2 + p * (w - h);
            if (Icon != 0)
            {
                dc.DrawRoundedRectangle(Look.Br(Look.Dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0)), null, new Rect(0, 0, w, h), h / 2, h / 2);
                dc.DrawRoundedRectangle(Brushes.White, null, new Rect(0, 0, x + h / 2, h), h / 2, h / 2);
                var ft = new FormattedText(char.ConvertFromUtf32(Icon), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Glyphs, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13, Look.Br(Color.FromRgb(110, 110, 115)), 1.25);
                dc.DrawText(ft, new Point(6, (h - ft.Height) / 2));
                dc.DrawEllipse(Brushes.White, new Pen(Look.Br(Color.FromArgb(40, 0, 0, 0)), 0.7), new Point(x, h / 2), h / 2 - 0.5, h / 2 - 0.5);
                return;
            }
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            dc.DrawRoundedRectangle(Look.LineB, null, new Rect(0, h / 2 - 2, w, 4), 2, 2);
            dc.DrawRoundedRectangle(Look.AccentB, null, new Rect(0, h / 2 - 2, x, 4), 2, 2); dc.DrawEllipse(Look.Br(Color.FromArgb(30, 0, 0, 0)), null, new Point(x, h / 2 + 0.8), 9.2, 9.2);
            dc.DrawEllipse(Brushes.White, new Pen(Look.Br(Color.FromArgb(60, 0, 0, 0)), 0.8), new Point(x, h / 2), 8.5, 8.5);
        }
    }

    /// Blurred, rounded, non-taskbar window. Closes itself on an outside click when Dismiss is set.
    public class Popup : Window
    {
        public IntPtr H; public string Part = "window"; public bool Dismiss = true, Focusing; public string Key;
        public static readonly List<Popup> Open = new List<Popup>();
        /// A window like that of any program: on the taskbar, in the Dock, can be minimised, other windows may cover it.
        public bool AsApp;
        static readonly ControlTemplate frame = Frame0(); static ControlTemplate Frame0()
        {
            var g = new FrameworkElementFactory(typeof(Grid)); var b = new FrameworkElementFactory(typeof(Border)); b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty)); var a = new FrameworkElementFactory(typeof(System.Windows.Documents.AdornerDecorator)); a.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter))); g.AppendChild(b); g.AppendChild(a); g.AppendChild(new FrameworkElementFactory(typeof(RimLine))); var t = new ControlTemplate(typeof(Window)) { VisualTree = g }; t.Seal(); return t;
        }
        static DateTime shownAt; static POINT shownBy; /// When and with the pointer where the last panel came up: the second half of a double click must not close it again.
        public static bool Twice { get { var c = N.Cursor(); return (DateTime.UtcNow - shownAt).TotalMilliseconds < 500 && Math.Abs(c.X - shownBy.X) < 8 && Math.Abs(c.Y - shownBy.Y) < 8; } }
        static DispatcherTimer watch; static readonly Dictionary<string, DateTime> closedAt = new Dictionary<string, DateTime>();
        public Popup Parent2; public int Rounding = 2;
        /// debug.quiet=1: never take the focus, ignore full-screen apps (used for automated checks)
        public static bool Quiet { get { return Cfg.B("debug.quiet"); } }

        public Popup()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Transparent;
            SizeToContent = SizeToContent.WidthAndHeight; Left = -20000; Top = -20000; FontFamily = Look.Font; UseLayoutRounding = true; Title = "DockFinder"; Template = frame;
        }
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int a, b, c, d; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e); H = new WindowInteropHelper(this).Handle; if (veil) { int on = 1; N.DwmSetWindowAttribute(H, 13, ref on, 4); }
            var src = HwndSource.FromHwnd(H); src.CompositionTarget.BackgroundColor = Colors.Transparent;
            var m = new MARGINS { a = -1, b = -1, c = -1, d = -1 }; DwmExtendFrameIntoClientArea(H, ref m);
            if (AsApp) N.AddEx(H, N.WS_EX_APPWINDOW, N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE); else N.AddEx(H, N.WS_EX_TOOLWINDOW | (Focusing ? 0 : N.WS_EX_NOACTIVATE), N.WS_EX_APPWINDOW);
            int dark = Look.Dark ? 1 : 0; N.DwmSetWindowAttribute(H, 20, ref dark, 4);
            N.Corner(H, Rounding); if (Rounding == 2 && Lens.Shine) { int none = unchecked((int)0xFFFFFFFE); N.DwmSetWindowAttribute(H, 34, ref none, 4); } /* the edge is drawn by RimLine */ Look.Blur(H, Part);
        }
        protected virtual bool Zooms { get { return true; } }
        protected override void OnContentChanged(object a, object b) { base.OnContentChanged(a, b); var f = b as FrameworkElement; if (f != null && Zooms && Look.Zoom != 1) f.LayoutTransform = new ScaleTransform(Look.Zoom, Look.Zoom); }
        RECT frostAt; protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); Frost(); }
        protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); Frost(); }
        Lens.Shot shot; bool seen;
        /// Where Windows cannot blur, the panel shows a softened picture of what lies behind it; the preferences, which are moved about, show the wallpaper.
        public void Frost(bool force = false)
        {
            if (H == IntPtr.Zero || Offscreen || Part == "finder" || Part == "dock" || Part == "none") return; int k = Look.Glass; if (k < 4) { if (force || k == 1 && Background == Brushes.Transparent) Background = k == 1 && Lens.Shine ? Lens.Gloss : Brushes.Transparent; return; } RECT r; N.GetWindowRect(H, out r); if (r.L < -15000 || !force && r.L == frostAt.L && r.T == frostAt.T && r.R == frostAt.R && r.B == frostAt.B) return; frostAt = r;
            if (k == 5 && !AsApp) { if (shot == null || !shot.Has(r)) shot = Lens.Take(r, Look.Radius(Part), seen ? Open.Skip(Math.Max(0, Open.IndexOf(this))).Select(p => p.H).ToList() : null); if (shot != null) { Background = Lens.Pane(Lens.Behind(shot, r), r, Lens.Tint(Part, shot, r)); return; } }
            Background = Lens.Pane(Paper.Behind(r, Look.Radius(Part)), r, Look.A(Look.Opacity(Part), Look.Tint));
        }
        /// The content comes in softly; not where live pictures of windows lie on the panel.
        protected virtual bool Eases { get { return !AsApp; } }
        void Ease()
        {
            var f = Content as FrameworkElement; if (f == null || !Eases || !Cfg.B("visual.ease", true) || !SystemParameters.ClientAreaAnimation) return; var tt = new TranslateTransform(); f.RenderTransform = tt; var q = new CubicEase { EasingMode = EasingMode.EaseOut };
            f.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(150)) { FillBehavior = FillBehavior.Stop }); tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = q, FillBehavior = FillBehavior.Stop });
        }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == System.Windows.Input.Key.Escape && Dismiss) Close(); }

        /// Place in screen pixels: the box (x,y) is the anchor, ax/ay in 0..1 say which point of the popup sits on it.
        public void ShowAt(int x, int y, double ax = 0, double ay = 0)
        {
            shownAt = DateTime.UtcNow; shownBy = N.Cursor(); Veil(); Show(); UpdateLayout(); Place(x, y, ax, ay);
            Open.Add(this); if (Dismiss && !Offscreen) { StartWatch(); Sure(x, y, ax, ay); }
            if (Focusing && !Quiet) { Activate(); Tracker.Activate(H); }
        }
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        /// Is the panel really to be seen? If something kept it hidden or off the screen, it is put right.
        void Sure(int x, int y, double ax, double ay)
        {
            int seen = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; t.Tick += (s, e) => { if (!Open.Contains(this) || H == IntPtr.Zero || App.Locked) { t.Stop(); return; } RECT r; int hid = 0; N.GetWindowRect(H, out r); DwmGetWindowAttribute(H, 14, out hid, 4); if ((hid & 1) == 0 && N.IsWindowVisible(H) && r.L > -15000 && r.W > 8) { t.Stop(); return; } if (++seen < 2) return; /* the glass hides a panel for a moment while it looks behind it */ t.Stop(); int off = 0; N.DwmSetWindowAttribute(H, 13, ref off, 4); if (!IsVisible) Show(); Place(x, y, ax, ay); Health.Note("panel", Key ?? ""); }; t.Start();
        }
        /// Hidden until the first picture is drawn, so no empty frame flashes up.
        bool veil; protected virtual bool Prompt { get { return false; } } void Veil()
        {
            if (Offscreen) return; int off = 0; veil = true; Action lift = () => { if (H != IntPtr.Zero && !seen) Ease(); seen = true; if (H != IntPtr.Zero) N.DwmSetWindowAttribute(H, 13, ref off, 4); };
            ContentRendered += (s, e) => { if (Prompt) lift(); else Dispatcher.BeginInvoke(lift, DispatcherPriority.Background); }; var t = new DispatcherTimer(Prompt ? DispatcherPriority.Input : DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) }; t.Tick += (s, e) => { t.Stop(); if (IsLoaded) lift(); }; t.Start();
        }
        public static bool Offscreen;
        public void Place(int x, int y, double ax, double ay)
        {
            if (Offscreen) return; RECT r; N.GetWindowRect(H, out r); var m = Mon.OfPoint(new POINT { X = x, Y = y }).Bounds;
            int l = (int)(x - r.W * ax), t = (int)(y - r.H * ay);
            l = Math.Max(m.L + 4, Math.Min(m.R - r.W - 4, l)); t = Math.Max(m.T + 2, Math.Min(m.B - r.H - 4, t));
            N.SetWindowPos(H, AsApp ? IntPtr.Zero : N.TOPMOST, l, t, 0, 0, N.SWP_NOSIZE | N.SWP_NOACTIVATE);
        }
        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e); Lens.Gone = DateTime.Now; shot = null; Open.Remove(this); if (Key != null) closedAt[Key] = DateTime.Now;
            foreach (var c in Open.Where(p => p.Parent2 == this).ToList()) c.Close();
        }
        public static void CloseAll() { foreach (var p in Open.Where(p => p.Dismiss).ToList()) p.Close(); }
        /// True when a popup with this key is open (it is closed) or was closed by this very click.
        public static bool WasOpen(string key)
        {
            var o = Open.FirstOrDefault(p => p.Key == key); if (o != null) { o.Close(); return true; }
            DateTime t; return closedAt.TryGetValue(key, out t) && (DateTime.Now - t).TotalMilliseconds < 350;
        }
        static bool down;
        static void StartWatch()
        {
            if (watch == null)
            {
                watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
                watch.Tick += (s, e) =>
                {
                    if (!Open.Any(p => p.Dismiss)) { watch.Stop(); return; }
                    if ((N.GetAsyncKeyState(0x1B) & 0x8001) != 0) { CloseAll(); return; } // menus never take the focus, so Esc is looked up
                    bool d = (N.GetAsyncKeyState(1) & 0x8000) != 0 || (N.GetAsyncKeyState(2) & 0x8000) != 0;
                    if (d && !down && !Twice)
                    {
                        var c = N.Cursor(); RECT r;
                        if (!Open.Any(p => { N.GetWindowRect(p.H, out r); return r.Contains(c); })) CloseAll();
                    }
                    down = d;
                };
            }
            N.GetAsyncKeyState(0x1B); down = (N.GetAsyncKeyState(1) & 0x8000) != 0 || (N.GetAsyncKeyState(2) & 0x8000) != 0; watch.Start();
        }
    }

    public class MI
    {
        public string Text, Hint; public int Glyph; public ImageSource Image; public bool Check, Sep, Header, Off; public Action Do; public Func<List<MI>> Sub;
        public MI(string t = null, Action a = null) { Text = t; Do = a; }
        public static MI Line { get { return new MI { Sep = true }; } }
        public static MI Title(string s) { return new MI(s) { Header = true }; }
    }

    public class Menu : Popup
    {
        Menu child; Border hot; DispatcherTimer open;
        public static Menu Pop(List<MI> items, int x, int y, double ax = 0, double ay = 0, string key = null)
        {
            CloseAll(); var m = new Menu(items) { Key = key }; m.ShowAt(x, y, ax, ay); return m;
        }
        public Menu(List<MI> items)
        {
            Part = "menu"; var col = new StackPanel { Margin = new Thickness(6), MinWidth = 180 };
            bool marks = items.Any(i => i.Check), pics = items.Any(i => i.Glyph != 0 || i.Image != null);
            foreach (var it in items) col.Children.Add(it.Sep ? UI.Line() : Row(it, marks, pics));
            var sc = UI.Scroll(col); sc.MaxHeight = SystemParameters.PrimaryScreenHeight * 0.8; Content = sc;
        }
        FrameworkElement Row(MI it, bool marks, bool pics)
        {
            if (it.Header) return UI.Text(it.Text, 11, Look.Fg2B, FontWeights.SemiBold).M(10, 4, 10, 3);
            var g = new DockPanel(); var fg = it.Off ? Look.Fg2B : Look.FgB; var parts = new List<TextBlock>();
            if (marks) { var c = UI.Glyph(0xE73E, 11, fg); c.Width = 18; c.Opacity = it.Check ? 1 : 0; g.Children.Add(c); parts.Add(c); }
            if (pics)
            {
                FrameworkElement p; if (it.Image != null) p = new Image { Source = it.Image, Width = 18, Height = 18 }; else { var gl = UI.Glyph(it.Glyph == 0 ? 0x20 : it.Glyph, 14, fg); gl.Width = 18; parts.Add(gl); p = gl; }
                p.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(p);
            }
            if (it.Sub != null) { var a = UI.Glyph(0xE76C, 9, fg); a.Margin = new Thickness(18, 0, 0, 0); DockPanel.SetDock(a, System.Windows.Controls.Dock.Right); g.Children.Add(a); parts.Add(a); }
            else if (it.Hint != null) { var h = UI.Text(it.Hint, 12, Look.Fg2B); h.Margin = new Thickness(24, 0, 0, 0); DockPanel.SetDock(h, System.Windows.Controls.Dock.Right); g.Children.Add(h); parts.Add(h); }
            var t = UI.Text(it.Text, 13, fg); t.MaxWidth = 340; t.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(t); parts.Add(t);
            var b = new Border { Child = g, CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 4, 9, 5), Background = Brushes.Transparent };
            if (it.Off) { b.MouseEnter += (s, e) => Hot(null, null); return b; }
            var old = parts.Select(p => p.Foreground).ToList();
            Action<bool> paint = on => { b.Background = on ? UI.AccentG : Brushes.Transparent; for (int i = 0; i < parts.Count; i++) parts[i].Foreground = on ? Brushes.White : old[i]; };
            b.Tag = paint;
            b.MouseEnter += (s, e) => { Hot(b, it); };
            b.MouseLeave += (s, e) => { if (child == null || !child.IsVisible) { paint(false); hot = null; } };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (it.Sub != null) { OpenSub(b, it); return; } CloseAll(); if (it.Do != null) Dispatcher.BeginInvoke(new Action(() => Log.Try("menu " + it.Text, it.Do))); };
            return b;
        }
        void Hot(Border b, MI it)
        {
            if (hot != null && hot != b) ((Action<bool>)hot.Tag)(false);
            if (hot != b && child != null) { child.Close(); child = null; }
            hot = b; if (open != null) open.Stop(); if (b == null) return; ((Action<bool>)b.Tag)(true);
            if (it.Sub != null && child == null) { open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) }; open.Tick += (s, e) => { open.Stop(); if (hot == b && IsVisible) OpenSub(b, it); }; open.Start(); }
        }
        void OpenSub(Border b, MI it)
        {
            if (child != null) return; List<MI> l = null; Log.Try("submenu", () => l = it.Sub()); if (l == null || l.Count == 0) return;
            child = new Menu(l) { Parent2 = this }; var p = b.PointToScreen(new Point(b.ActualWidth, 0)); child.ShowAt((int)p.X - 2, (int)p.Y - 6);
            RECT me, c; N.GetWindowRect(H, out me); N.GetWindowRect(child.H, out c);
            if (c.L < me.R - 20) child.Place(me.L + 2, (int)p.Y - 6, 1, 0); // no room on the right
        }
    }

    public static class Ask
    {
        /// Small modal-style question; yes runs only after a click.
        public static void Confirm(string text, string yes, Action act, string no = null, int glyph = 0xE897)
        {
            Popup.CloseAll(); var p = new Popup { Dismiss = false, Focusing = true };
            var t = UI.Text(text, 14, null, FontWeights.SemiBold); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.MaxWidth = 300; t.TextAlignment = TextAlignment.Center;
            var a = UI.Button(yes, () => { p.Close(); act(); }, true); a.HorizontalAlignment = HorizontalAlignment.Stretch; a.Margin = new Thickness(0, 14, 0, 6); a.Padding = new Thickness(14, 7, 14, 7);
            var c = UI.Button(no ?? Lang.T("Cancel"), () => p.Close()); c.Margin = new Thickness(0); c.Padding = new Thickness(14, 7, 14, 7);
            p.Content = UI.Col(UI.Glyph(glyph, 38, Look.AccentInk).M(0, 0, 0, 12), t, a, c).With(x => { x.Margin = new Thickness(22); x.Width = 250; });
            p.KeyDown += (s, e) => { if (e.Key == Key.Escape) p.Close(); };
            var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.6);
        }
        public static void Prompt(string title, string val, Action<string> ok, string hint = null)
        {
            Popup.CloseAll(); var p = new Popup { Dismiss = false, Focusing = true }; string cur = val; var inp = UI.Input(val, s => cur = s, 300, hint);
            Action done = () => { p.Close(); ok(cur); };
            var row = UI.Row(UI.Button(Lang.T("Cancel"), () => p.Close()), UI.Button(Lang.T("OK"), done, true)); row.HorizontalAlignment = HorizontalAlignment.Right; row.Margin = new Thickness(0, 14, 0, 0);
            p.Content = UI.Col(UI.Text(title, 14, null, FontWeights.SemiBold).M(0, 0, 0, 10), inp, row).With(x => x.Margin = new Thickness(18));
            p.KeyDown += (s, e) => { if (e.Key == Key.Escape) p.Close(); if (e.Key == Key.Enter) done(); };
            var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.6); ((TextBox)inp.Tag).Focus(); ((TextBox)inp.Tag).SelectAll();
        }
    }
}
