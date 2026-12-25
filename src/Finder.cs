// The menu bar at the top: logo menu, active app and its menus, status icons and clock.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    public class FinderBar : Popup
    {
        public static readonly List<FinderBar> Bars = new List<FinderBar>(); public Mon Mon; AppBar bar; readonly StackPanel left = new StackPanel { Orientation = Orientation.Horizontal }, right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; readonly DockPanel root = new DockPanel { LastChildFill = true };
        DispatcherTimer second, fast; TextBlock clock, mon, netT; readonly Dictionary<string, TextBlock> glyph = new Dictionary<string, TextBlock>(); string dynKey; bool hidden; double edge; int n; Color wall; bool wallDark;
        /// Thickness of the bar, set apart from the size of what is in it.
        public const double Thin = 16, Thick = 80; public static double Size { get { return Math.Max(Thin, Math.Min(Thick, Cfg.D("finder.height", 28))); } }
        /// Text and icons follow their own setting, but always fit into a slim bar.
        static double Inner { get { return Math.Min(Math.Max(0.5, Cfg.D("finder.scale", 100) / 100) * Look.Zoom, Size / 21); } }

        public static void Rebuild()
        {
            foreach (var b in Bars.ToList()) b.Close(); Bars.Clear(); if (!Cfg.B("dockfinder.myfinder", true)) return; int s = Cfg.I("finder.multiscreen", 0); var all = Mon.All();
            foreach (var m in s == 0 ? all : new List<Mon> { Mon.At(s) }) { var b = new FinderBar(m); Bars.Add(b); b.Show(); b.Dock2(); }
        }
        FinderBar(Mon m)
        {
            Mon = m; Dismiss = false; Part = "finder"; Rounding = 1; SizeToContent = SizeToContent.Manual; Width = 400; Height = Size; var host = new Grid { Background = Look.Br(Color.FromArgb(1, 0, 0, 0)) }; host.Children.Add(root); host.Children.Add(Grip()); host.Children.Add(Corner()); Content = host; host.MouseRightButtonUp += (s, e) => { e.Handled = true; var c = N.Cursor(); Menu.Pop(BarMenu(), c.X, topY + hPx + 4, 0, 0, "fin.mbar"); }; host.PreviewMouseWheel += (s, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || Cfg.B("finder.lockheight")) return; e.Handled = true; SetSize(Size + Math.Sign(e.Delta) * 2); }; DockPanel.SetDock(right, System.Windows.Controls.Dock.Right); root.Children.Add(right); root.Children.Add(left); root.Margin = new Thickness(8, 0, 8, 0); root.LayoutTransform = new ScaleTransform(Inner, Inner);
            Tracker.FrontChanged += Left; Look.Changed += Restyle; TrayHost.Changed += Right; Media.Changed += Right; Weather.Changed += Right; Drives.Changed += Live; Shield.Changed += Live; Lyrics.Changed += Live; InUse.Changed += Right; second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; second.Tick += (s, e) => Log.Try("finder tick", Second); second.Start(); fast = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; fast.Tick += (s, e) => Log.Try("finder hide", Fast); fast.Start(); Left(); Right();
        }
        protected override bool Zooms { get { return false; } }
        void Restyle() { if (H != IntPtr.Zero) Tint(); Left(); Right(); }
        static bool WholeSolid { get { return !Cfg.B("themes.enable_finder") && Cfg.B("finder.solidmax") && Tracker.Front != null && N.IsZoomed(Tracker.Front.H); } }
        /// finder.darkmode: 0 as the rest, 1 by the wallpaper behind the bar, 2 light, 3 dark
        static bool? Own { get { int m = Cfg.I("finder.darkmode", 1); return m == 1 ? WholeSolid ? (bool?)null : !Paper.TopLight : m == 2 ? false : m == 3 ? true : (bool?)null; } }
        static void As(Action a) { Look.Force = Own; try { a(); } finally { Look.Force = null; } }

        // ---- thickness: a grip along the bottom edge, Ctrl + wheel, or the bar's own menu
        FrameworkElement Grip()
        {
            var g = new Border { Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Background = Look.Br(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.SizeNS }; bool on = false; if (Cfg.B("finder.lockheight")) { g.IsHitTestVisible = false; return g; }
            g.MouseLeftButtonDown += (s, e) => { e.Handled = true; CloseAll(); on = true; g.CaptureMouse(); }; g.MouseMove += (s, e) => { if (on) Stretch((N.Cursor().Y - topY + 1) / Mon.Scale); }; g.MouseLeftButtonUp += (s, e) => { if (!on) return; on = false; g.ReleaseMouseCapture(); SetSize(Size); }; return g;
        }
        /// Live while dragging: the bar changes at once, other windows move only when the size is final.
        void Stretch(double h) { h = Math.Round(Math.Max(Thin, Math.Min(Thick, h))); if (h == Size) return; Cfg.Set("finder.height", h, false); hPx = (int)Math.Round(h * Mon.Scale); Height = h; root.LayoutTransform = new ScaleTransform(Inner, Inner); N.SetWindowPos(H, N.TOPMOST, Mon.Bounds.L, topY, Mon.Bounds.W, hPx, N.SWP_NOACTIVATE); Tint(); }
        public static void SetSize(double h) { Cfg.Set("finder.height", Math.Round(Math.Max(Thin, Math.Min(Thick, h))), false); foreach (var b in Bars.ToList()) { b.Height = Size; b.root.LayoutTransform = new ScaleTransform(Inner, Inner); b.Dock2(); b.Tint(); } if (DockWindow.Me != null && DockWindow.Me.Vert) DockWindow.Me.Relayout(); }
        /// Optional: the very corner closes the maximised window, as if its own X were still there.
        FrameworkElement Corner() { var c = new Border { Width = 8, HorizontalAlignment = HorizontalAlignment.Right, Background = Look.Br(Color.FromArgb(1, 0, 0, 0)), IsHitTestVisible = Cfg.B("finder.fastclose") }; c.MouseEnter += (s, e) => { if (Zoomed()) c.Background = Look.Br(Color.FromRgb(255, 69, 58)); }; c.MouseLeave += (s, e) => c.Background = Look.Br(Color.FromArgb(1, 0, 0, 0)); c.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (Zoomed()) Tracker.Close(Tracker.Front.H); }; return c; }
        static bool Zoomed() { return Tracker.Front != null && N.IsWindow(Tracker.Front.H) && N.IsZoomed(Tracker.Front.H); }
        public static List<MI> BarMenu()
        {
            Func<string, double, MI> H1 = (t, h) => new MI(Lang.T(t), () => SetSize(h)) { Check = Size == h, Hint = h + " px" }; Func<double, MI> Z = z => new MI(z + "%", () => Cfg.Set("finder.scale", z)) { Check = Cfg.D("finder.scale", 100) == z };
            return new List<MI> { MI.Title(Lang.T("Bar thickness")), H1("Slim", 20), H1("Compact", 24), H1("Normal", 28), H1("Thick", 36), H1("Extra thick", 48), new MI(Lang.T("Custom") + "…", () => Ask.Prompt(Lang.T("Bar thickness") + " (16–80)", Size.ToString(), s => { double v; if (double.TryParse(s, out v)) SetSize(v); })), new MI(Lang.T("Lock bar thickness"), () => Cfg.Set("finder.lockheight", !Cfg.B("finder.lockheight"))) { Check = Cfg.B("finder.lockheight") }, MI.Line, new MI(Lang.T("Text and icon size")) { Sub = () => new[] { 70.0, 80, 90, 100, 115, 130, 150, 180 }.Select(Z).ToList() },
                new MI(Lang.T("Auto-Hide Finder")) { Sub = () => new[] { "Always show", "Hide when a window is maximized", "Auto-hide" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("finder.showmode", i)) { Check = Cfg.I("finder.showmode") == i }).ToList() }, new MI(Lang.T("Finder appearance")) { Sub = () => new[] { "Same as DockFinder", "Follow wallpaper color", "Light", "Dark" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("finder.darkmode", i)) { Check = Cfg.I("finder.darkmode", 1) == i }).ToList() }, new MI(Lang.T("Add or remove icons")) { Sub = BarItem.Choice }, new MI(Lang.T("Lock the icons in place"), () => Cfg.Set("finder.lockbtn", !Cfg.B("finder.lockbtn"))) { Check = Cfg.B("finder.lockbtn") }, new MI(Lang.T("Task Manager"), () => Tracker.Launch("taskmgr.exe")), MI.Line, new MI(Lang.T("Preferences") + "…", () => SettingsWindow.Open("Finder")), new MI(Lang.T("Restart dock"), App.Restart), new MI(Lang.T("Quit") + " DockFinder", App.Quit) };
        }
        public void Tint() { As(Tint2); }
        void Tint2()
        {
            if (Look.Glass == 4 && !Offscreen) { N.Acrylic(H, 1, 0, 0, 0, true, 2); Background = WholeSolid ? Look.Br(Look.Tint) : Paper.Frost(new RECT(Mon.Bounds.L, topY, Mon.Bounds.R, topY + Math.Max(1, hPx)), Look.Radius("finder"), Look.A(Look.Opacity("finder"), Look.Tint)); return; } Background = Brushes.Transparent;
            if (!Cfg.B("themes.enable_finder") && Cfg.B("finder.solidmax") && Tracker.Front != null && N.IsZoomed(Tracker.Front.H)) { var t = Look.Tint; N.Acrylic(H, 250, t.R, t.G, t.B, true, 2); return; }
            Look.Blur(H, "finder");
        }
        protected override void OnClosed(EventArgs e) { base.OnClosed(e); second.Stop(); fast.Stop(); Tracker.FrontChanged -= Left; Look.Changed -= Restyle; TrayHost.Changed -= Right; Media.Changed -= Right; Weather.Changed -= Right; Drives.Changed -= Live; Shield.Changed -= Live; Lyrics.Changed -= Live; InUse.Changed -= Right; if (bar != null) bar.Remove(); Bars.Remove(this); }
        public void Dock2()
        {
            N.AddEx(H, N.WS_EX_NOACTIVATE); var b = Mon.Bounds; int h = (int)Math.Round(Size * Mon.Scale); var r = new RECT(b.L, b.T, b.R, b.T + h); if (bar == null) bar = new AppBar(H); if (Cfg.I("finder.showmode") == 0 && Cfg.B("normal.windowsborder", true)) r = bar.Set(1, r); else bar.Remove(); topY = r.T; hPx = h; Tint(); N.SetWindowPos(H, N.TOPMOST, r.L, r.T, r.W, h, N.SWP_NOACTIVATE);
        }
        int topY, hPx;
        /// finder.showmode: 0 always, 1 hide while a window is maximised, 2 auto-hide
        void Fast()
        {
            var c = N.Cursor(); int m = Cfg.I("finder.showmode"); bool full = Tracker.FullScreen(Mon), hide = full || m == 2 || (m == 1 && Tracker.Front != null && !Tracker.Front.Min && N.IsZoomed(Tracker.Front.H)); bool at = Mon.Bounds.Contains(c) && c.Y <= Mon.Bounds.T + (hidden ? 1 : hPx + 2); edge = at ? edge + 60 : 0; if (hide && !full && (hidden ? edge >= 180 : at) || hide && Open.Any(p => p.Key != null && p.Key.StartsWith("fin"))) hide = false;
            if (hide != hidden) { hidden = hide; var b = Mon.Bounds; N.SetWindowPos(H, N.TOPMOST, b.L, hide ? b.T - hPx - 4 : topY, 0, 0, N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
        }
        bool? ownNow; /// the colours the bar was last built in; it is built anew only when they flip
        void Second()
        {
            if (clock != null) clock.Text = Clock(); if (++n % 2 == 0) { if (glyph.ContainsKey("vol")) glyph["vol"].Text = G(Audio.Glyph(Audio.Get(), Audio.Muted())); if (glyph.ContainsKey("wifi")) glyph["wifi"].Text = G(Net()); BatteryNow(); var k = Tracker.Front == null ? "" : Tracker.Front.H + "|" + N.IsZoomed(Tracker.Front.H); if (Cfg.I("finder.darkmode", 1) == 1) k += WholeSolid; if (Paper.Check()) { if (Look.Glass == 4 && DockWindow.Me != null) DockWindow.Me.View.Wake(); k += "w"; } if (k != dynKey) { dynKey = k; Tint(); } if (Own != ownNow) { Left(); Right(); } }
            if (mon != null) mon.Text = Stats(); if (netT != null) netT.Text = "↓ " + Sys.Rate(Sys.Down) + "\n↑ " + Sys.Rate(Sys.Up); var ims = Ime(); if (glyph.ContainsKey("ime") && glyph["ime"].Text != ims) glyph["ime"].Text = ims; if (n % 20 == 0 && !hidden) N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE);
        }
        static string G(int c) { return char.ConvertFromUtf32(c); }
        public static string Clock()
        {
            var t = DateTime.Now; var d = Cfg.S("findertime.datefmt", "ddd d MMM"); var f = Cfg.S("findertime.timefmt", "h:mm tt"); string s = ""; try { if (d.Trim() != "") s = t.ToString(d.Length == 1 ? "%" + d : d, Art.Culture) + "  "; if (f.Trim() != "") s += t.ToString(f.Length == 1 ? "%" + f : f, Art.Culture); } catch (FormatException) { s = t.ToString("t"); } return s;
        }
        static string Stats() { var l = new List<string>(); if (Cfg.B("findermonitor.CPUON")) l.Add("CPU " + Sys.Cpu.ToString("0") + "%"); if (Cfg.B("findermonitor.MENON")) l.Add("RAM " + Sys.Mem.ToString("0") + "%"); if (Cfg.B("findermonitor.DISKON")) l.Add("SSD " + Sys.DiskPct.ToString("0") + "%"); if (Cfg.B("findermonitor.TEMPON") && Sys.Temp > 0) l.Add(Sys.Temp.ToString("0") + "°C"); return string.Join("   ", l); }
        static int Net() { return Wifi.WifiUp ? 0xE701 : Wifi.Online ? 0xE839 : 0xEB55; }
        string Ime() { var f = N.GetForegroundWindow(); uint p; var hkl = N.GetKeyboardLayout(N.GetWindowThreadProcessId(f, out p)); try { return System.Globalization.CultureInfo.GetCultureInfo((int)(hkl.ToInt64() & 0xffff)).TwoLetterISOLanguageName.ToUpper(); } catch { return "EN"; } }

        // ---- left side
        Border Item(UIElement c, string key, Action<int, int> open, double pad = 9)
        {
            Border b = null; var bi = BarItem.Of(key); if (bi != null) pad = Math.Round(pad * Math.Max(0, Math.Min(300, Cfg.D("finder.spacing", 100))) / 100); b = UI.Hover(c, null, 5, new Thickness(pad, 2, pad, 3)); b.VerticalAlignment = VerticalAlignment.Center; b.Tag = key;
            DateTime slid = DateTime.MinValue; Action go = () => { if ((DateTime.Now - slid).TotalMilliseconds > 700 && WasOpen(key)) return; var at = Where(b, key); Popup.CloseAll(); Log.Try("finder menu", () => open(at, topY + hPx + 4)); }; b.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (bi != null && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && !Cfg.B("finder.lockbtn")) Drag(b, bi); else go(); }; if (bi != null) b.MouseRightButtonUp += (s, e) => { e.Handled = true; var q = N.Cursor(); Menu.Pop(bi.Menu2(), q.X, topY + hPx + 4, 0, 0, "fin.mbar"); };
            b.MouseEnter += (s, e) => { if (Open.Any(p => p is Menu && p.Key != null && p.Key.StartsWith("fin.m") && p.Key != key) && key.StartsWith("fin.m")) { go(); slid = DateTime.Now; } }; /* a click right after sliding over must not close what the sliding has opened */ return b;
        }
        /// Left edge of an item on the screen. The bar may have been built anew while the click was on its way.
        int Where(FrameworkElement b, string key)
        {
            if (PresentationSource.FromVisual(b) == null) b = AllItems().FirstOrDefault(x => x.Tag as string == key && PresentationSource.FromVisual(x) != null); return b == null ? N.Cursor().X - 12 : (int)b.PointToScreen(new Point(0, 0)).X;
        }
        /// Ctrl + drag moves an icon along the bar, like Command + drag on a Mac.
        void Drag(Border b, BarItem bi)
        {
            CloseAll(); int x0 = N.Cursor().X; double z = Mon.Scale * Inner; var tt = new TranslateTransform(); b.RenderTransform = tt; b.Opacity = 0.75; b.CaptureMouse(); MouseEventHandler mv = null; MouseButtonEventHandler up = null; Action end = () => { b.MouseMove -= mv; b.MouseLeftButtonUp -= up; b.ReleaseMouseCapture(); b.Opacity = 1; b.RenderTransform = null; }; mv = (s, e) => tt.X = (N.Cursor().X - x0) / z;
            up = (s, e) => { double at = b.TranslatePoint(new Point(b.ActualWidth / 2, 0), right).X; end(); if (Math.Abs(N.Cursor().X - x0) < 6) return; int n = 0; foreach (var o in right.Children.OfType<FrameworkElement>()) if (o != b && o.TranslatePoint(new Point(o.ActualWidth / 2, 0), right).X < at) n++; var there = right.Children.OfType<FrameworkElement>().Where(o => o != b).ToList(); var next = n < there.Count ? ItemOf(there[n]) : null; var l = BarItem.Shown; l.Remove(bi); bi.MoveTo(next == null ? l.Count : l.IndexOf(next)); };
            b.MouseMove += mv; b.MouseLeftButtonUp += up;
        }
        static BarItem ItemOf(FrameworkElement e) { return BarItem.Of(e.Tag as string ?? "") ?? (e is StackPanel ? BarItem.Of("fin.tray") : null); }
        new void Left() { lg.Run(() => As(Left2)); }
        void Left2()
        {
            left.Children.Clear(); var lp = Cfg.S("finder.logopath"); FrameworkElement logo; if (Cfg.I("finder.logotype") == 1 && File.Exists(lp)) logo = new Image { Source = Icons.File(lp), Width = 17, Height = 17 }; else if (Cfg.I("finder.logotype") == 2) logo = UI.Glyph(0xE782, 14); else logo = Mark();
            left.Children.Add(Item(logo, "fin.mlogo", (x, y) => Menu.Pop(SystemMenu(), x, y, 0, 0, "fin.mlogo"), 10)); var w = Tracker.Front; if (Cfg.B("finder.nologo")) left.Children.Clear(); if (Cfg.B("finder.user")) left.Children.Add(Item(UI.Text(Environment.UserName, 13), "fin.muser", (x, y) => Menu.Pop(UserMenu(), x, y, 0, 0, "fin.muser")));
            var name = w == null ? Lang.T("Explorer") : w.AppName; var nt = UI.Text(name, 13, null, FontWeights.Bold); nt.MaxWidth = 220; if (Cfg.B("finder.appname", true)) left.Children.Add(Item(nt, "fin.mapp", (x, y) => Menu.Pop(AppMenu(w), x, y, 0, 0, "fin.mapp"))); if (!Cfg.B("finder.findermenu", true)) return;
            foreach (var m in Menus(w)) { var mm = m; left.Children.Add(Item(UI.Text(m.Text, 13), "fin.m" + m.Text, (x, y) => { var l = mm.Sub(); if (l.Count > 0) Menu.Pop(l, x, y, 0, 0, "fin.m" + mm.Text); })); }
        }
        static FrameworkElement Mark() { var c = new Canvas { Width = 17, Height = 15 }; for (int i = 0; i < 4; i++) { double z = new[] { 3.4, 5.2, 4.4, 3 }[i]; var r = new System.Windows.Shapes.Rectangle { Width = z, Height = z, RadiusX = 1.2, RadiusY = 1.2, Fill = Look.FgB }; Canvas.SetLeft(r, new[] { 0, 4, 9.8, 14.6 }[i]); Canvas.SetTop(r, 12 - z); c.Children.Add(r); } var l = new System.Windows.Shapes.Rectangle { Width = 17.6, Height = 1.6, Fill = Look.FgB, RadiusX = .8, RadiusY = .8 }; Canvas.SetTop(l, 13.4); c.Children.Add(l); return c; }
        public static List<MI> SystemMenu()
        {
            Func<string, string, Action, MI> A = (s, ask, a) => new MI(Lang.T(s) + "…", () => { if (Cfg.B("finder.messageboxshutdown", true)) Ask.Confirm(Lang.T(ask), Lang.T("Yes"), a, Lang.T("No"), 0xE7E8); else a(); });
            return new List<MI> { new MI(Lang.T("About This PC"), AboutPop.Open), MI.Line, new MI(Lang.T("System Settings") + "…", () => Tracker.Launch("ms-settings:")), new MI("DockFinder " + Lang.T("Preferences") + "…", () => SettingsWindow.Open()), new MI(Lang.T("App Store") + "…", () => Tracker.Launch("ms-windows-store:")), MI.Line, new MI(Lang.T("Task Manager"), () => Tracker.Launch("taskmgr.exe")) { Hint = "Ctrl+Shift+Esc" }, MI.Line,
                A("Sleep", "Do you want to put your PC to sleep?", () => N.SetSuspendState(false, false, false)), A("Hibernate", "Do you want to make your PC hibernate?", () => N.SetSuspendState(true, false, false)), A("Restart", "Do you want to restart your PC?", () => Sys.Run("shutdown.exe", "/r /t 0")), A("Shut Down", "Do you want to shut down your PC?", () => Sys.Run("shutdown.exe", "/s /hybrid /t 0")), PowerOff.Updates ? A("Update and restart", "Do you want to restart your PC?", () => PowerOff.Install(true)) : null, PowerOff.Updates ? A("Update and shut down", "Do you want to shut down your PC?", () => PowerOff.Install(false)) : null, PowerOff.Item(), MI.Line, new MI(Lang.T("Lock"), () => N.LockWorkStation()) { Hint = "Win+L" }, A("Log out", "Do you want to log out?", () => Sys.Run("shutdown.exe", "/l")) }.Where(x => x != null).ToList();
        }
        static List<MI> UserMenu() { return new List<MI> { MI.Title(Environment.UserName), new MI(Lang.T("Account Settings"), () => Tracker.Launch("ms-settings:yourinfo")), new MI(Lang.T("Lock your screen"), () => N.LockWorkStation()) }; }
        static List<MI> AppMenu(AppWin w)
        {
            if (w == null) return new List<MI> { new MI(Lang.T("New Finder window"), () => Tracker.Launch("explorer.exe")), new MI(Lang.T("Empty the trash") + "…", Sys.EmptyTrash) }; var same = Tracker.Wins.Where(x => x.Key == w.Key).ToList();
            return new List<MI> { new MI(Lang.T("Run this app again"), () => Tracker.Launch(w.Aumid != null && w.Aumid.Contains("!") ? w.Aumid : w.Path)), new MI(Lang.T("Open app location"), () => Tracker.Launch("explorer.exe", "/select,\"" + w.Path + "\"")), MI.Line, new MI(Lang.T("Hide") + " " + w.AppName, () => same.ForEach(x => Tracker.Minimize(x.H))), new MI(Lang.T("Hide others"), () => Tracker.Wins.Where(x => x.Key != w.Key && !x.Min).ToList().ForEach(x => Tracker.Minimize(x.H))), new MI(Lang.T("Show all"), () => Tracker.Wins.Where(x => x.Min).ToList().ForEach(x => N.ShowWindowAsync(x.H, 9))), MI.Line, new MI(Lang.T("Quit") + " " + w.AppName, () => same.ForEach(x => Tracker.Close(x.H))) };
        }
        /// Keys are sent to the app that was active before the menu opened.
        static Action K(AppWin w, params byte[] k) { return async () => { if (w != null) Tracker.Activate(w.H); await Task.Delay(120); N.Keys(k); }; }
        static List<MI> Menus(AppWin w)
        {
            const byte C = 0x11, S = 0x10, A = 0x12, WIN = 0x5B; bool desk = w == null, exp = w != null && w.Exe == "explorer.exe"; var bar = new List<MI>(); Func<string, string, Action, MI> I = (t, h, a) => new MI(Lang.T(t), a) { Hint = h }; Action<string, Func<List<MI>>> add = (t, f) => bar.Add(new MI(Lang.T(t)) { Sub = f });
            if (w != null) { var real = N.GetMenu(w.H); if (real != IntPtr.Zero && N.GetMenuItemCount(real) > 1) { var l = Win32(w.H, real); if (l.Count(x => x.Sub != null) > 1) { bar.AddRange(l.Where(x => x.Sub != null)); add("Window", () => WindowMenu(w)); return bar; } } }
            if (desk || exp)
            {
                add("File", () => new List<MI> { I("New window", "Ctrl+N", () => Tracker.Launch("explorer.exe")), I("New folder", "Ctrl+Shift+N", K(w, C, S, 0x4E)), exp ? I("New Tab", "Ctrl+T", K(w, C, 0x54)) : null, MI.Line, I("Properties", "Alt+Enter", K(w, A, 0x0D)), I("Empty the trash", null, Sys.EmptyTrash), Ejector.Item() }.Where(x => x != null).ToList()); add("Edit", () => EditMenu(w));
                if (exp) add("View", () => new[] { "Oversized icons", "Large icons", "Medium icon", "Small icons", "List", "Details", "Tile", "Content" }.Select((t, i) => I(t, "Ctrl+Shift+" + (i + 1), K(w, C, S, (byte)(0x31 + i)))).Concat(new[] { MI.Line }).Concat(FolderSort.Menu(w.H)).Concat(new[] { MI.Line, I("Refresh", "F5", K(w, 0x74)) }).ToList()); else add("View", () => FolderSort.Menu(IntPtr.Zero).Concat(new[] { MI.Line, I("Refresh", "F5", K(null, 0x74)), I("Show Desktop", "Win+D", () => N.Keys(WIN, 0x44)) }).ToList());
                add("Go to", () => new[] { new[] { "Desktop", "shell:Desktop" }, new[] { "Documents", "shell:Personal" }, new[] { "Downloads", "shell:Downloads" }, new[] { "Pictures", "shell:My Pictures" }, new[] { "Music", "shell:My Music" }, new[] { "Videos", "shell:My Video" }, new[] { "This PC", "shell:MyComputerFolder" }, new[] { "Network", "shell:NetworkPlacesFolder" }, new[] { "Trash", "shell:RecycleBinFolder" } }.Select(x => I(x[0], null, () => Tracker.Launch("explorer.exe", x[1]))).Concat(new[] { MI.Line, I("Go to folder…", null, () => Ask.Prompt(Lang.T("Go to folder…"), "", s => { if (s.Trim() != "") Tracker.Launch("explorer.exe", "\"" + Environment.ExpandEnvironmentVariables(s.Trim('"', ' ')) + "\""); }, @"C:\")), I("Remote connect to…", null, () => Tracker.Launch("mstsc.exe")) }).ToList());
            }
            else if (new[] { "chrome.exe", "brave.exe", "msedge.exe", "vivaldi.exe", "opera.exe", "firefox.exe", "librewolf.exe" }.Contains(w.Exe))
            {
                bool ff = w.Exe == "firefox.exe" || w.Exe == "librewolf.exe"; add("File", () => new List<MI> { I("New Tab", "Ctrl+T", K(w, C, 0x54)), I("New Window", "Ctrl+N", K(w, C, 0x4E)), I("New incognito window", ff ? "Ctrl+Shift+P" : "Ctrl+Shift+N", K(w, C, S, ff ? (byte)0x50 : (byte)0x4E)), MI.Line, I("Open file…", "Ctrl+O", K(w, C, 0x4F)), I("Save page as…", "Ctrl+S", K(w, C, 0x53)), I("Print…", "Ctrl+P", K(w, C, 0x50)), MI.Line, I("Close tab", "Ctrl+W", K(w, C, 0x57)) }); add("Edit", () => EditMenu(w));
                add("View", () => new List<MI> { I("Refresh", "F5", K(w, 0x74)), I("Zoom in", "Ctrl++", K(w, C, 0xBB)), I("Zoom out", "Ctrl+-", K(w, C, 0xBD)), I("Actual size", "Ctrl+0", K(w, C, 0x30)), MI.Line, I("Full screen", "F11", K(w, 0x7A)) }); add("History", () => new List<MI> { I("Back", "Alt+←", K(w, A, 0x25)), I("Forward", "Alt+→", K(w, A, 0x27)), I("Reopen closed tab", "Ctrl+Shift+T", K(w, C, S, 0x54)), MI.Line, I("History", "Ctrl+H", K(w, C, 0x48)) }); add("Favorites", () => new List<MI> { I("Bookmark this page", "Ctrl+D", K(w, C, 0x44)), I("Downloads", "Ctrl+J", K(w, C, 0x4A)) });
            }
            else { add("File", () => new List<MI> { I("New", "Ctrl+N", K(w, C, 0x4E)), I("Open", "Ctrl+O", K(w, C, 0x4F)), I("Save", "Ctrl+S", K(w, C, 0x53)), I("Print…", "Ctrl+P", K(w, C, 0x50)), MI.Line, I("Close this window", "Alt+F4", () => Tracker.Close(w.H)) }); add("Edit", () => EditMenu(w)); add("View", () => new List<MI> { I("Full screen", "F11", K(w, 0x7A)), I("Zoom in", "Ctrl++", K(w, C, 0xBB)), I("Zoom out", "Ctrl+-", K(w, C, 0xBD)) }); }
            if (!desk) add("Window", () => WindowMenu(w)); return bar;
        }
        static List<MI> EditMenu(AppWin w) { const byte C = 0x11; Func<string, string, byte, MI> I = (t, h, k) => new MI(Lang.T(t), K(w, C, k)) { Hint = h }; return new List<MI> { I("Undo", "Ctrl+Z", 0x5A), I("Redo", "Ctrl+Y", 0x59), MI.Line, I("Cut", "Ctrl+X", 0x58), I("Copy", "Ctrl+C", 0x43), I("Paste", "Ctrl+V", 0x56), I("Select all", "Ctrl+A", 0x41), I("Find", "Ctrl+F", 0x46), MI.Line, new MI(Lang.T("Show emoticons and symbols"), () => N.Keys(0x5B, 0xBE)) { Hint = "Win+." } }; }
        static List<MI> WindowMenu(AppWin w)
        {
            var top = (N.GetWindowLongPtr(w.H, N.GWL_EXSTYLE).ToInt64() & N.WS_EX_TOPMOST) != 0; Action<double, double, double, double> put = (x, y, ww, h) => { var a = Mon.OfWindow(w.H).Work; N.ShowWindow(w.H, 9); RECT o; N.GetWindowRect(w.H, out o); var f = N.Frame(w.H); int l = f.L - o.L, r = o.R - f.R, b = o.B - f.B; N.SetWindowPos(w.H, IntPtr.Zero, a.L + (int)(a.W * x) - l, a.T + (int)(a.H * y), (int)(a.W * ww) + l + r, (int)(a.H * h) + b, N.SWP_NOZORDER); };
            var m = new List<MI> { new MI(Lang.T("Minimize"), () => Tracker.Minimize(w.H)), new MI(Lang.T(N.IsZoomed(w.H) ? "Restore" : "Maximize"), () => Tracker.ToggleMax(w.H)), new MI(Lang.T("Center on screen"), () => put(0.15, 0.1, 0.7, 0.8)), new MI(Lang.T("Left half"), () => put(0, 0, .5, 1)), new MI(Lang.T("Right half"), () => put(.5, 0, .5, 1)), new MI(Lang.T("Always on top"), () => N.SetWindowPos(w.H, top ? N.NOTOPMOST : N.TOPMOST, 0, 0, 0, 0, 3)) { Check = top }, MI.Line }; foreach (var x in Tracker.Wins.Where(x => x.Key == w.Key).Take(12)) { var xx = x; m.Add(new MI(x.Title.Length > 48 ? x.Title.Substring(0, 48) + "…" : x.Title, () => Tracker.Activate(xx.H)) { Check = x == w }); } m.Add(MI.Line); m.Add(new MI(Lang.T("Close this window"), () => Tracker.Close(w.H))); return m;
        }
        /// A classic program's own menu, read with the ordinary menu API.
        static List<MI> Win32(IntPtr win, IntPtr menu, bool init = false)
        {
            var l = new List<MI>(); int c = N.GetMenuItemCount(menu); for (int i = 0; i < c && i < 60; i++)
            {
                uint st = N.GetMenuState(menu, (uint)i, 0x400); if (st == 0xffffffff) continue; if ((st & 0x800) != 0) { if (l.Count > 0) l.Add(MI.Line); continue; } var s = new StringBuilder(200); N.GetMenuString(menu, (uint)i, s, 200, 0x400); var p = s.ToString().Split('\t'); var t = p[0].Replace("&&", "\u0001").Replace("&", "").Replace('\u0001', '&').Trim(); if (t.Length == 0 || t.Any(char.IsControl)) continue; var it = new MI(t) { Hint = p.Length > 1 ? p[1] : null, Off = (st & 3) != 0, Check = (st & 8) != 0 }; var sub = N.GetSubMenu(menu, i); int ix = i;
                if (sub != IntPtr.Zero) it.Sub = () => { IntPtr r; N.SendMessageTimeout(win, 0x117, sub, new IntPtr(ix), 2, 400, out r); return Win32(win, sub, true); }; else { uint id = N.GetMenuItemID(menu, i); it.Do = () => { Tracker.Activate(win); N.PostMessage(win, 0x111, new IntPtr(id & 0xffff), IntPtr.Zero); }; } l.Add(it);
            }
            return l;
        }

        // ---- right side; each entry's config value is its position (0 = off), as in the original file
        // COM calls made while building can deliver another "tray changed" message; without the gate icons would be added twice
        public List<FrameworkElement> AllItems() { return left.Children.OfType<FrameworkElement>().Concat(right.Children.OfType<FrameworkElement>()).Where(b => (b.Tag as string ?? "").StartsWith("fin")).ToList(); }
        readonly Gate rg = new Gate(), lg = new Gate(); void Right() { ownNow = Own; rg.Run(() => As(Right2)); }
        void Right2()
        {
            right.Children.Clear(); glyph.Clear(); clock = mon = netT = dhT = tmT = null; dhV = null; tmV = null; dhB = tmB = lyB = null; lyT = null; var parts = new List<KeyValuePair<int, UIElement>>(); Action<string, int, Func<UIElement>> add = (k, def, f) => { var bi = BarItem.ByKey("finder." + k); int o = bi == null ? Cfg.I("finder." + k, def) : bi.Pos; if (o > 0) parts.Add(new KeyValuePair<int, UIElement>(o, f())); };
            Func<string, int, string, Action<int, int>, UIElement> Gl = (k, g, tip, o) => { var t = UI.Glyph(g, 15); glyph[k] = t; var b = Item(t, "fin." + k, o, 7); b.ToolTip = Lang.T(tip); return b; };
            add("systemtime", 1, () => { clock = UI.Text(Clock(), 13); return Item(clock, "fin.cal", (x, y) => CalendarPop.Open(Mon.Bounds.R - 8, y, 1, 0, "fin.cal")); }); add("systemcontrol", 2, () => Gl("cc", 0xE9E9, "Control Center", (x, y) => ControlCenter.Open(Mon.Bounds.R - 8, y, "fin.cc"))); add("search", 3, () => Gl("search", 0xE721, "Search", (x, y) => Spotlight.Toggle()));
            if (Sys.HasBattery) add("battery", 7, () => { var b = new BatteryView(); batt = b; pct = UI.Text("", 12); return Item(UI.Row(pct, b.M(5)), "fin.batt", (x, y) => Flyouts.Battery(x, y, "fin.batt"), 7); }); add("audio", 6, () => { var e = Gl("vol", Audio.Glyph(Audio.Get(), Audio.Muted()), "Sound", (x, y) => Flyouts.Sound(x, y, "fin.vol")); ((Border)e).MouseWheel += (s, a) => { Audio.Set(Audio.Get() + Math.Sign(a.Delta) * 2); Osd.Volume(); }; return e; });
            add("display", 8, () => Gl("disp", 0xE706, "Display", (x, y) => Flyouts.Display(x, y, "fin.disp"))); add("wifi", 5, () => Gl("wifi", Net(), "Wi-Fi", (x, y) => Flyouts.Net(x, y, "fin.wifi"))); add("bluetooth", 0, () => Gl("bt", 0xE702, "Bluetooth", (x, y) => Flyouts.Bt(x, y, "fin.bt"))); add("stagemanager", 0, () => Gl("stage", 0xE7C4, "Stage Manager", (x, y) => Cfg.Set("stagemanager.enable", !Cfg.B("stagemanager.enable")))); add("systemIME", 0, () => { var t = UI.Text(Ime(), 11, null, FontWeights.Bold); glyph["ime"] = t; return Item(new Border { Child = t, BorderBrush = Look.FgB, BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3), Padding = new Thickness(3, 0, 3, 1) }, "fin.ime", (x, y) => Flyouts.Input(x, y, "fin.ime"), 6); }); add("microphone", 0, () => Gl("mic", 0xE720, "Microphone", (x, y) => Flyouts.Sound(x, y, "fin.mic"))); add("weather", 0, () => { var r = UI.Row(new Image { Source = Weather.Icon, Width = 17, Height = 17 }, UI.Text(double.IsNaN(Weather.Now) ? "" : Weather.Deg(Weather.Now), 13).M(5)); return Item(r, "fin.weather", (x, y) => Weather.Open(x, y, 0, 0, "fin.weather"), 7); });
            add("dhaal", 15, () => { dhV = new ShieldView(); dhT = UI.Text("", 13); int st = Cfg.I("finder.dhaal_style"); var own = Cfg.S("finder.dhaal_label", "Ads"); var r = UI.Row(st == 0 || st == 2 ? dhV : null, st == 3 && own != "" ? UI.Text(own, 13) : null, st == 2 ? null : dhT.M(st == 1 ? 0 : 5)); if (st == 1 || st == 3) dhV = null; dhB = Item(r, "fin.dhaal", (x, y) => Shield.Open(x, y, 0, 0, "fin.dhaal"), 7); return dhB; });
            add("ssdtemp", 16, () => { int st = Cfg.I("finder.ssd_style"); var own = Cfg.S("finder.ssd_label", "SSD"); tmV = st == 0 ? new TempView(false) : st == 2 ? new TempView(true) : null; tmT = UI.Text("", 13); tmB = Item(UI.Row(tmV, st == 3 && own != "" ? UI.Text(own, 13) : null, tmT.M(st == 1 || st == 4 ? 0 : 5)), "fin.ssd", (x, y) => Drives.Open(x, y, 0, 0, "fin.ssd"), 7); return tmB; });
            add("inuse", 4, () => { var r = UI.Row(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = Look.Br(InUse.Cam.Count > 0 ? Color.FromRgb(40, 200, 64) : Color.FromRgb(255, 149, 0)) }); if (InUse.Mic.Count > 0) r.Children.Add(UI.Glyph(0xE720, 12).M(4)); if (InUse.Cam.Count > 0) r.Children.Add(UI.Glyph(0xE722, 12).M(4)); var b = Item(r, "fin.inuse", (x, y) => InUse.Open(x, y, "fin.inuse"), 6); b.ToolTip = InUse.Tip; b.Visibility = InUse.Any ? Visibility.Visible : Visibility.Collapsed; return b; });
            add("lyrics", 0, () => { lyT = UI.Text("", 12.5, Cfg.B("finder.lyrics_color") ? Look.AccentB : Look.FgB); lyT.MaxWidth = Cfg.D("finder.lyrics_width", 340); lyB = Item(lyT, "fin.lyrics", (x, y) => Flyouts.Music(x, y, "fin.lyrics"), 7); return lyB; });
            add("textpos", 0, () => Item(UI.Text(Cfg.S("finder.text", "DockFinder"), 13), "fin.text", (x, y) => SettingsWindow.Open("Bar Items"), 7));
            if (new[] { "CPUON", "MENON", "DISKON", "TEMPON" }.Any(k => Cfg.B("findermonitor." + k))) { int o = new[] { "CPUON", "MENON", "DISKON", "TEMPON" }.Max(k => Cfg.I("findermonitor." + k)); mon = UI.Text(Stats(), 12); mon.FontFamily = new FontFamily("Segoe UI"); parts.Add(new KeyValuePair<int, UIElement>(o, Item(mon, "fin.mon", (x, y) => Flyouts.Monitor(x, y, "fin.mon")))); }
            if (Cfg.B("findermonitor.NETON")) { netT = UI.Text("", 8.5); netT.LineHeight = 10; netT.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; netT.MinWidth = 52; netT.TextAlignment = TextAlignment.Right; parts.Add(new KeyValuePair<int, UIElement>(Cfg.I("findermonitor.NETON"), Item(netT, "fin.netm", (x, y) => Flyouts.Monitor(x, y, "fin.netm"), 5))); }
            if (Media.Any && Cfg.I("finder.mediacontrol", 1) > 0 && Media.Title != "") { var t = UI.Text(Media.Title + (Media.Artist == "" ? "" : " – " + Media.Artist), 12); t.MaxWidth = 200; parts.Add(new KeyValuePair<int, UIElement>(BarItem.Of("fin.media").Pos, Item(UI.Row(UI.Glyph(Media.Playing ? 0xE8D6 : 0xE769, 12), t.M(6)), "fin.media", (x, y) => Flyouts.Music(x, y, "fin.media"), 7))); }
            if (Cfg.I("finder.systemtray", 30) > 0)
            {
                var st = new StackPanel { Orientation = Orientation.Horizontal }; var all = TrayHost.Visible.ToList(); bool every = Cfg.B("finder.trayall", false); var shown = all.Where(t => every ? Cfg.S("systray." + Safe(t.Key), "1") != "0" : Cfg.S("systray." + Safe(t.Key), "0") == "1").ToList(); if (shown.Count < all.Count) st.Children.Add(Item(UI.Glyph(0xE70D, 10), "fin.tray", (x, y) => TrayPop.Open(x, y, 0, 0, "fin.tray"), 6)); foreach (var t in shown) st.Children.Add(TrayHost.View(t, 16)); if (all.Count > 0) parts.Add(new KeyValuePair<int, UIElement>(BarItem.Of("fin.tray").Pos, st));
            }
            foreach (var p in parts.OrderByDescending(p => p.Key)) right.Children.Add(p.Value); BatteryNow(); Live();
        }
        TextBlock lyT; Border lyB; TextBlock dhT, tmT; ShieldView dhV; TempView tmV; Border dhB, tmB; string dhTip, tmTip;
        /// Only the numbers change; the bar itself stays as it is.
        void Live()
        {
            As(() =>
            {
                if (lyB != null) { lyT.Text = Lyrics.Line; lyB.Visibility = Lyrics.Line == "" ? Visibility.Collapsed : Visibility.Visible; }
                if (dhB != null) { dhT.Text = Shield.Text; dhT.Opacity = Shield.Now == Shield.State.On ? 1 : 0.55; if (dhV != null) dhV.InvalidateVisual(); if (dhTip != Shield.Tip || dhB.ToolTip == null) dhB.ToolTip = dhTip = Shield.Tip; dhB.Visibility = Cfg.B("finder.dhaal_hide") && (Shield.Now == Shield.State.Away || Shield.Now == Shield.State.Unknown) ? Visibility.Collapsed : Visibility.Visible; if (Shield.Fresh > 0 && Cfg.B("finder.dhaal_pulse", true) && !Offscreen) { FrameworkElement f = (FrameworkElement)dhV ?? dhT; f.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(500)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); } }
                if (tmB != null) { var d = Drives.Shown; bool every = Cfg.I("finder.ssd_style") == 4; tmT.Text = d == null ? "–" : every ? string.Join("  ", Drives.All.Where(q => q.Temp > 0).Select(q => Drives.Deg(q.Temp, false))) : Drives.Deg(d.Temp, Cfg.B("finder.ssd_showunit", true)); var c = d == null || !Cfg.B("finder.ssd_color", true) ? null : Drives.Tone(d.Temp); tmT.Foreground = c == null ? Look.FgB : Look.Br(c.Value); if (tmV != null) tmV.InvalidateVisual(); var tip = d == null ? Lang.T("Drive temperature") : d.Name + (d.Letters == "" ? "" : " (" + d.Letters + ")"); if (tip != tmTip || tmB.ToolTip == null) tmB.ToolTip = tmTip = tip; }
            });
        }
        public static string Safe(string k) { return k.Replace('=', '_'); }
        BatteryView batt; TextBlock pct; void BatteryNow() { if (batt == null || pct == null) return; int m = Cfg.I("finder.batteryvalue", 1); bool ac = Sys.Plugged; pct.Visibility = m == 1 || m == 2 && ac || m == 3 && !ac ? Visibility.Visible : Visibility.Collapsed; var bt = Cfg.B("finder.batterytime") ? Sys.BatteryLeft : null; pct.Text = Sys.BatteryPct + "%" + (bt == null ? "" : "  " + bt); if (bt != null) pct.Visibility = Visibility.Visible; batt.InvalidateVisual(); }
    }

    public class BatteryView : FrameworkElement
    {
        readonly bool? own = Look.Force; public BatteryView() { Width = 27; Height = 13; VerticalAlignment = VerticalAlignment.Center; }
        protected override void OnRender(DrawingContext dc) { Look.Force = own; try { Draw(dc); } finally { Look.Force = null; } }
        void Draw(DrawingContext dc)
        {
            int p = Sys.BatteryPct; bool ac = Sys.Plugged; var c = Look.Fg; dc.DrawRoundedRectangle(null, new Pen(Look.Br(Look.A(0.5, c)), 1), new Rect(0.5, 0.5, 23, 12), 3.5, 3.5); dc.DrawRoundedRectangle(Look.Br(Look.A(0.5, c)), null, new Rect(24.6, 4.2, 1.6, 4.6), 0.8, 0.8); var f = ac ? Color.FromRgb(52, 199, 89) : p <= 20 ? Color.FromRgb(255, 59, 48) : c; dc.DrawRoundedRectangle(Look.Br(f), null, new Rect(2, 2, Math.Max(2, 20 * p / 100.0), 9), 2, 2); if (ac) dc.DrawGeometry(Look.FgB, new Pen(Look.Br(Look.Tint), 0.6), Geometry.Parse("M13.4,0.6 L8.2,7.2 H11.4 L10.2,12.4 L15.6,5.6 H12.3 Z"));
        }
    }
}
