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
        public static readonly List<FinderBar> Bars = new List<FinderBar>(); public Mon Mon; AppBar bar; readonly StackPanel left = Row(), leftX = Row(), mid = Row(), right = Row(); readonly BarPanel root; readonly Border mark; static StackPanel Row() { return new StackPanel { Orientation = Orientation.Horizontal }; }
        DispatcherTimer second, fast; TextBlock clock; NetView netT, netD; readonly Dictionary<string, TextBlock> num = new Dictionary<string, TextBlock>(); readonly Dictionary<string, Sign> sign = new Dictionary<string, Sign>(); readonly Dictionary<string, TextBlock> glyph = new Dictionary<string, TextBlock>(); string dynKey; bool hidden; double edge; int n; Color wall; bool wallDark;
        /// Thickness of the bar, set apart from the size of what is in it.
        public const double Thin = 16, Thick = 80; public static double Size { get { return Math.Max(Thin, Math.Min(Thick, Cfg.D("finder.height", 28))); } }
        /// Text and icons follow their own setting, but always fit into a slim bar.
        static double Inner { get { return Math.Min(Math.Max(0.5, Cfg.D("finder.scale", 100) / 100) * Look.Zoom, Size / 21); } }

        public static void Rebuild()
        {
            foreach (var b in Bars.ToList()) b.Close(); Bars.Clear(); if (!Cfg.B("dockfinder.myfinder", true) || App.Gamed) return; int s = Cfg.I("finder.multiscreen", 0); var all = Mon.All();
            foreach (var m in s == 0 ? all : new List<Mon> { Mon.At(s) }) { var b = new FinderBar(m); Bars.Add(b); b.Show(); b.Dock2(); }
        }
        FinderBar(Mon m)
        {
            root = new BarPanel(UI.Row(left, leftX), mid, right); mark = new Border { Width = 2, CornerRadius = new CornerRadius(1), Background = Look.AccentB, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Visibility = Visibility.Collapsed }; Mon = m; Dismiss = false; Part = "finder"; Rounding = 1; SizeToContent = SizeToContent.Manual; Width = 400; Height = Size; var host = new Grid { Background = Look.Br(Color.FromArgb(1, 0, 0, 0)) }; host.Children.Add(root); host.Children.Add(mark); host.Children.Add(Grip()); host.Children.Add(Corner()); Content = host; host.MouseRightButtonUp += (s, e) => { e.Handled = true; var c = N.Cursor(); Menu.Pop(BarMenu(), c.X, topY + hPx + 4, 0, 0, "fin.mbar"); }; bool empty = false; host.MouseLeftButtonDown += (s, e) => empty = true; host.MouseLeftButtonUp += (s, e) => { if (empty) Reach(); empty = false; }; host.MouseLeave += (s, e) => empty = false; host.PreviewMouseWheel += (s, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || Cfg.B("finder.lockheight")) return; e.Handled = true; SetSize(Size + Math.Sign(e.Delta) * 2); }; root.Margin = new Thickness(8, 0, 8, 0); root.LayoutTransform = new ScaleTransform(Inner, Inner);
            Tracker.FrontChanged += Front2; Tracker.Changed += Dots; Look.Changed += Restyle; TrayHost.Changed += Right; Media.Changed += Right; Weather.Changed += Right; Drives.Changed += Live; Drives.Moved += Disk2; Shield.Changed += Live; Shield.Step += Climb; Lyrics.Changed += Live; InUse.Changed += Right; second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; second.Tick += (s, e) => Log.Try("finder tick", Second); second.Start(); fast = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; fast.Tick += (s, e) => Log.Try("finder hide", Fast); fast.Start(); Left(); Right();
        }
        protected override bool Zooms { get { return false; } }
        void Restyle() { logoKey = null; if (H != IntPtr.Zero) Tint(); Left(); Right(); }

        // ---- clicks. A press must never get lost: while a button is down the bar is not put together anew, and should Windows
        // not say that it was let go, or should the click land beside an icon (on the edge of the screen, on the grip), it still counts.
        readonly Dictionary<string, Action> clicks = new Dictionary<string, Action>(); string held; Action heldGo; int heldUp; bool waits;
        void Hold(string key, Action go) { held = key; heldGo = go; heldUp = 0; }
        void Release() { held = null; heldGo = null; if (!waits) return; waits = false; Dispatcher.BeginInvoke(new Action(Right)); }
        static bool Pressed { get { return (N.GetAsyncKeyState(1) & 0x8000) != 0 || (N.GetAsyncKeyState(2) & 0x8000) != 0; } }
        void Held() { if (held == null) return; if (Pressed && !Quiet) { heldUp = 0; return; } if (++heldUp < 3) return; var go = heldGo; var key = held; Release(); var c = Fake ?? N.Cursor(); if (go != null && KeyAt(c.X) == key && c.Y <= topY + hPx) go(); }
        /// Where the pointer is said to be while a test copy checks itself.
        public static POINT? Fake; public void Again() { Right(); } public void Late() { for (int i = 0; i < 3; i++) Held(); }
        /// The icon at this place across the bar, whatever the height; a few points beside it still count.
        string KeyAt(int x)
        {
            double k = Inner * Mon.Scale; string best = null; double near = 5 * Mon.Scale; foreach (var i in AllItems()) { if (!i.IsVisible || i.ActualWidth < 1 || PresentationSource.FromVisual(i) == null) continue; double l = i.PointToScreen(new Point(0, 0)).X, r = l + i.ActualWidth * k, d = x < l ? l - x : x > r ? x - r : 0; if (d < near) { near = d; best = i.Tag as string; } } return best;
        }
        /// A click that no icon took: the nearest one gets it.
        public void Reach() { Action a; var k = KeyAt((Fake ?? N.Cursor()).X); if (k != null && clicks.TryGetValue(k, out a)) a(); }
        static bool WholeSolid { get { return !Cfg.B("themes.enable_finder") && Cfg.B("finder.solidmax") && Tracker.Front != null && N.IsZoomed(Tracker.Front.H); } }
        /// finder.darkmode: 0 as the rest, 1 by the wallpaper behind the bar, 2 light, 3 dark
        /// It wears the colour of a maximized window.
        public bool Wears { get { return winCol != null; } }
        bool? Own { get { if (winCol != null) return EdgeColor.Lum(winCol.Value) < 0.56; int m = Cfg.I("finder.darkmode", 1); return m == 1 ? WholeSolid ? (bool?)null : !Paper.TopLight : m == 2 ? false : m == 3 ? true : (bool?)null; } }
        void As(Action a) { Look.Force = Own; try { a(); } finally { Look.Force = null; } }

        // ---- the bar takes the colour of a maximised window, so both look like one piece
        static string noLook; Color? winCol; IntPtr maxWin; bool asking; int asks, soon;
        void Front2() { Left(); soon = 3; }
        /// The maximised window right below this bar; the last one stays while a small window is in front of it.
        IntPtr Below()
        {
            var f = Tracker.Front; if (f != null && f.H != maxWin && N.IsZoomed(f.H) && !N.IsIconic(f.H) && Mon.OfWindow(f.H).Handle == Mon.Handle) maxWin = f.H; if (maxWin != IntPtr.Zero && (!N.IsWindow(maxWin) || !N.IsZoomed(maxWin) || N.IsIconic(maxWin) || !N.IsWindowVisible(maxWin) || N.Cloaked(maxWin) /* on another desktop */)) maxWin = IntPtr.Zero; return maxWin;
        }
        async void Skin()
        {
            if (Offscreen || asking || App.Locked) return; bool on = Cfg.B("finder.wincolor", true) && !hidden && !Tracker.FullScreen(Mon); var h = on ? Below() : IntPtr.Zero; if (h == IntPtr.Zero) { if (winCol != null) Wear(null); return; } if (Open.Any(p => p != this && p.IsVisible && !(p is FinderBar) && !(p is SettingsWindow))) return; // a menu may lie over the edge
            asking = true; try { var r = N.Frame(h); int y = topY + hPx; var c = await Task.Run(() => { try { return EdgeColor.Of(r, y); } catch (Exception e) { if (e.Message != noLook) Log.Write("window colour: " + (noLook = e.Message)); return null; } }); if (c != null && h == maxWin && N.IsZoomed(h) && (winCol == null || !EdgeColor.Near(winCol.Value, c.Value))) Wear(c); } finally { asking = false; }
        }
        void Wear(Color? c) { winCol = c; Tint(); if (Own != ownNow) { Left(); Right(); } }

        // ---- thickness: a grip along the bottom edge, Ctrl + wheel, or the bar's own menu
        FrameworkElement Grip()
        {
            var g = new Border { Height = Math.Max(2, Math.Min(4, Size * 0.13)), VerticalAlignment = VerticalAlignment.Bottom, Background = Look.Br(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.SizeNS }; bool on = false; if (Cfg.B("finder.lockheight")) { g.IsHitTestVisible = false; return g; }
            int from = 0; bool pulled = false; g.MouseLeftButtonDown += (s, e) => { e.Handled = true; on = true; pulled = false; from = N.Cursor().Y; g.CaptureMouse(); }; g.MouseMove += (s, e) => { if (!on || !pulled && Math.Abs(N.Cursor().Y - from) < 4 * Mon.Scale) return; if (!pulled) CloseAll(); pulled = true; Stretch((N.Cursor().Y - topY + 1) / Mon.Scale); }; g.MouseLeftButtonUp += (s, e) => { if (!on) return; e.Handled = true; on = false; g.ReleaseMouseCapture(); if (pulled) SetSize(Size); else Reach(); }; g.LostMouseCapture += (s, e) => on = false; return g;
        }
        /// Live while dragging: the bar changes at once, other windows move only when the size is final.
        void Stretch(double h) { h = Math.Round(Math.Max(Thin, Math.Min(Thick, h))); if (h == Size) return; Cfg.Set("finder.height", h, false); hPx = (int)Math.Round(h * Mon.Scale); Height = h; root.LayoutTransform = new ScaleTransform(Inner, Inner); N.SetWindowPos(H, N.TOPMOST, Mon.Bounds.L, topY, Mon.Bounds.W, hPx, N.SWP_NOACTIVATE); Tint(); }
        public static void SetSize(double h) { Cfg.Set("finder.height", Math.Round(Math.Max(Thin, Math.Min(Thick, h))), false); foreach (var b in Bars.ToList()) { b.Height = Size; b.root.LayoutTransform = new ScaleTransform(Inner, Inner); b.Dock2(); b.Tint(); } if (DockWindow.Me != null && DockWindow.Me.Vert) DockWindow.Me.Relayout(); }
        /// Optional: the very corner closes the maximised window, as if its own X were still there.
        FrameworkElement Corner() { var c = new Border { Width = 8, HorizontalAlignment = HorizontalAlignment.Right, Background = Look.Br(Color.FromArgb(1, 0, 0, 0)), IsHitTestVisible = Cfg.B("finder.fastclose") }; c.MouseEnter += (s, e) => { if (Zoomed()) c.Background = Look.Br(Color.FromRgb(255, 69, 58)); }; c.MouseLeave += (s, e) => c.Background = Look.Br(Color.FromArgb(1, 0, 0, 0)); c.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (Zoomed()) Tracker.Close(Tracker.Front.H); }; return c; }
        static bool Zoomed() { return Tracker.Front != null && N.IsWindow(Tracker.Front.H) && N.IsZoomed(Tracker.Front.H); }
        public static string Later(double w) { return w <= 0 ? Lang.T("At once") : string.Format(Lang.T(w == 1 ? "After {0} second" : "After {0} seconds"), w); }
        public static List<MI> BarMenu()
        {
            Func<string, double, MI> H1 = (t, h) => new MI(Lang.T(t), () => SetSize(h)) { Check = Size == h, Hint = h + " px" }; Func<double, MI> Z = z => new MI(z + "%", () => Cfg.Set("finder.scale", z)) { Check = Cfg.D("finder.scale", 100) == z };
            return new List<MI> { MI.Title(Lang.T("Bar thickness")), H1("Slim", 20), H1("Compact", 24), H1("Normal", 28), H1("Thick", 36), H1("Extra thick", 48), new MI(Lang.T("Custom") + "…", () => Ask.Prompt(Lang.T("Bar thickness") + " (16–80)", Size.ToString(), s => { double v; if (double.TryParse(s, out v)) SetSize(v); })), new MI(Lang.T("Lock bar thickness"), () => Cfg.Set("finder.lockheight", !Cfg.B("finder.lockheight"))) { Check = Cfg.B("finder.lockheight") }, MI.Line, new MI(Lang.T("Text and icon size")) { Sub = () => new[] { 70.0, 80, 90, 100, 115, 130, 150, 180 }.Select(Z).ToList() },
                new MI(Lang.T("Auto-Hide Finder")) { Sub = () => new[] { "Always show", "Hide when a window is maximized", "Auto-hide" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("finder.showmode", i)) { Check = Cfg.I("finder.showmode") == i }).ToList() }, new MI(Lang.T("Come back after full screen")) { Sub = () => Tracker.Waits.Select(w => new MI(Later(w), () => Cfg.Set("normal.fullback", w)) { Check = Cfg.D("normal.fullback") == w }).ToList() }, new MI(Lang.T("Behind the icons")) { Sub = () => new[] { "Nothing (clear)", "Glass" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("finder.back", i)) { Check = Cfg.I("finder.back") == i }).ToList() }, new MI(Lang.T("Finder appearance")) { Sub = () => new[] { "Same as DockFinder", "Follow wallpaper color", "Light", "Dark" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("finder.darkmode", i)) { Check = Cfg.I("finder.darkmode", 1) == i }).Concat(new[] { MI.Line, new MI(Lang.T("Take the color of a maximized window"), () => Cfg.Set("finder.wincolor", !Cfg.B("finder.wincolor", true))) { Check = Cfg.B("finder.wincolor", true) } }).ToList() }, new MI(Lang.T("Add or remove icons")) { Sub = BarItem.Choice }, new MI(Lang.T("Lock the icons in place"), () => Cfg.Set("finder.lockbtn", !Cfg.B("finder.lockbtn"))) { Check = Cfg.B("finder.lockbtn") }, new MI(Lang.T("Task Manager"), () => Tracker.Launch("taskmgr.exe")), MI.Line, new MI(Lang.T("Preferences") + "…", () => SettingsWindow.Open("Finder")), new MI(Lang.T("Restart dock"), App.Restart), new MI(Lang.T("Quit") + " DockFinder", App.Quit) };
        }
        /// finder.back: 0 nothing behind the icons while no window is maximised, 1 glass. A look of its own for the bar (Appearance) is kept.
        static bool Clear { get { return Cfg.I("finder.back") == 0 && !Cfg.B("themes.enable_finder"); } }
        public void Tint() { As(Tint2); }
        void Tint2()
        {
            if (winCol != null)
            {
                var b = Background as SolidColorBrush; if (b == null || b.IsFrozen) { N.Acrylic(H, 1, 0, 0, 0, true, 2); b = new SolidColorBrush(Look.Tint); Background = b; worn = null; } if (worn == winCol) return; worn = winCol; b.BeginAnimation(SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(winCol.Value, TimeSpan.FromMilliseconds(260))); return;
            }
            worn = null; if (Clear && !WholeSolid) { N.Acrylic(H, 1, 0, 0, 0, true, 2); Background = Brushes.Transparent; return; }
            if (Look.Glass >= 4 && !Offscreen) { N.Acrylic(H, 1, 0, 0, 0, true, 2); Background = WholeSolid ? Look.Br(Look.Tint) : Paper.Frost(new RECT(Mon.Bounds.L, topY, Mon.Bounds.R, topY + Math.Max(1, hPx)), Look.Radius("finder"), Look.A(Look.Opacity("finder"), Look.Tint)); return; } Background = Brushes.Transparent;
            if (!Cfg.B("themes.enable_finder") && Cfg.B("finder.solidmax") && Tracker.Front != null && N.IsZoomed(Tracker.Front.H)) { var t = Look.Tint; N.Acrylic(H, 250, t.R, t.G, t.B, true, 2); return; }
            Look.Blur(H, "finder");
        }
        Color? worn;
        protected override void OnClosed(EventArgs e) { base.OnClosed(e); second.Stop(); fast.Stop(); Tracker.FrontChanged -= Front2; Tracker.Changed -= Dots; Look.Changed -= Restyle; TrayHost.Changed -= Right; Media.Changed -= Right; Weather.Changed -= Right; Drives.Changed -= Live; Drives.Moved -= Disk2; Shield.Changed -= Live; Shield.Step -= Climb; Lyrics.Changed -= Live; InUse.Changed -= Right; if (bar != null) bar.Remove(); Bars.Remove(this); }
        public void Dock2()
        {
            N.AddEx(H, N.WS_EX_NOACTIVATE); var b = Mon.Bounds; int h = (int)Math.Round(Size * Mon.Scale); var r = new RECT(b.L, b.T, b.R, b.T + h); if (bar == null) bar = new AppBar(H); if (Cfg.I("finder.showmode") == 0 && Cfg.B("normal.windowsborder", true)) r = bar.Set(1, r); else bar.Remove(); topY = r.T; hPx = h; Tint(); N.SetWindowPos(H, N.TOPMOST, r.L, r.T, r.W, h, N.SWP_NOACTIVATE);
        }
        int topY, hPx;
        /// finder.showmode: 0 always, 1 hide while a window is maximised, 2 auto-hide
        void Fast()
        {
            Held(); var c = N.Cursor(); int m = Cfg.I("finder.showmode"); bool full = Tracker.Filled(Mon), hide = full || m == 2 || (m == 1 && Tracker.Front != null && !Tracker.Front.Min && N.IsZoomed(Tracker.Front.H)); bool at = Mon.Bounds.Contains(c) && c.Y <= Mon.Bounds.T + (hidden ? 1 : hPx + 2); edge = at ? edge + 60 : 0; if (hide && !full && (hidden ? edge >= 180 : at) || hide && Open.Any(p => p.Key != null && p.Key.StartsWith("fin"))) hide = false;
            if (++asks >= (soon > 0 ? 3 : 15)) { asks = 0; if (soon > 0) soon--; Skin(); } else if (maxWin == IntPtr.Zero ? Tracker.Front != null && Cfg.B("finder.wincolor", true) && N.IsZoomed(Tracker.Front.H) && soon == 0 && asks % 4 == 0 : !N.IsZoomed(maxWin) || N.IsIconic(maxWin)) { soon = 2; Skin(); }
            if (edge == 60 && !hidden && !hide && !Snap.On && !Quiet) N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE); // the pointer comes: no other window that wants to lie on top may take the click
            if (hide != hidden) { hidden = hide; if (hide) Motion.Rest(logoIn); else if (logoIn != null) Motion.Mark(logoIn); var b = Mon.Bounds; N.SetWindowPos(H, N.TOPMOST, b.L, hide ? b.T - hPx - 4 : topY, 0, 0, N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
        }
        bool? ownNow; /// the colours the bar was last built in; it is built anew only when they flip
        void Second()
        {
            second.Interval = TimeSpan.FromMilliseconds(Math.Max(250, 1010 - DateTime.Now.Millisecond)); /* right after the full second, so that no second is skipped */ if (clock != null) Steady.Set(clock, Clock()); if (++n % 2 == 0) { var ask = Audio.Look2(); if (glyph.ContainsKey("vol")) glyph["vol"].Text = G(Audio.Glyph(Audio.Out, Audio.OutOff)); Signs2(); BatteryNow(); var k = Tracker.Front == null ? "" : Tracker.Front.H + "|" + N.IsZoomed(Tracker.Front.H); if (Cfg.I("finder.darkmode", 1) == 1) k += WholeSolid; if (Paper.Check()) { if (Look.Glass >= 4 && DockWindow.Me != null) DockWindow.Me.View.Wake(); k += "w"; } if (k != dynKey) { dynKey = k; Tint(); } if (Own != ownNow) { Left(); Right(); } }
            Counts(); TimeNow(); if (netT != null) netT.Take(); if (Quiet && Cfg.B("debug.trayopen")) Tray2(true); if (trayOpen && (trayB == null || !trayB.IsMouseOver) && --trayLeft <= 0) Tray2(false); var ims = Ime(); if (glyph.ContainsKey("ime") && glyph["ime"].Text != ims) glyph["ime"].Text = ims; if (n % 20 == 0 && !hidden && !Snap.On) N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE);
        }
        static string G(int c) { return char.ConvertFromUtf32(c); }
        public static string Clock()
        {
            var t = DateTime.Now; var d = Cfg.S("findertime.datefmt", "ddd d MMM"); var f = Clk.Fix(Cfg.S("findertime.timefmt", "h:mm tt"), Cfg.B("findertime.seconds")); string s = ""; try { if (d.Trim() != "") s = t.ToString(d.Length == 1 ? "%" + d : d, Art.Culture) + "  "; if (f.Trim() != "") s += t.ToString(f.Length == 1 ? "%" + f : f, Art.Culture); } catch (FormatException) { s = Clk.T(t); } return s;
        }
        static string Disk() { Sys.DiskSeen = DateTime.Now; return Sys.DiskPct.ToString("0"); }
        static string Count(string tag) { return tag == "cpu" ? Math.Min(100, Sys.Cpu).ToString("0") + "%" : tag == "ram" ? Sys.Mem.ToString("0") + "%" : tag == "disk" ? Disk() + "%" : Sys.Temp > 0 ? Drives.Deg(Sys.Temp) : "–"; }
        /// Is every bar there, on the screen and in its place? Asked by Health.
        public static bool Sound() { return Bars.Count > 0 && Bars.ToList().All(b => { RECT r; return b.H != IntPtr.Zero && N.IsWindow(b.H) && N.IsWindowVisible(b.H) && N.GetWindowRect(b.H, out r) && (b.hidden || r.H > 0 && Math.Abs(r.T - b.topY) <= 2 && Math.Abs(r.L - b.Mon.Bounds.L) <= 2); }); }
        TextBlock atT; Border atI, atB; string atOf;
        void TimeNow()
        {
            if (atT == null) return; var now = AppTime.Now; if (atOf != now) { atOf = now; if (atI != null) atI.Child = AppTime.Icon(now, 16); } var s = (Cfg.I("finder.apptime_style") == 2 && now != null ? AppTime.Label(now) + "  " : "") + AppTime.Text; Steady.Set(atT, s); atT.Opacity = AppTime.Resting ? 0.55 : 1; if (atB.ToolTip as string != (now ?? "")) atB.ToolTip = now ?? "";
        }
        void Dots() { BarApps.Dots(AllItems()); }
        void Disk2() { if (netD != null && !hidden) netD.Take(); }
        void Climb() { if (dhT == null || hidden) return; As(() => Steady.Set(dhT, Shield.Text)); }
        void Counts() { foreach (var t in num) Steady.Set(t.Value, Count(t.Key), t.Key == "temp" ? null : "100%"); }
        /// Wi-Fi: the wave while it is connected, a plug on a cable, struck through when there is no network.
        void Signs2()
        {
            Sign g; if (sign.TryGetValue("wifi", out g)) { bool up = Wifi.WifiUp, wire = !up && Wifi.Online; g.Set(wire ? 0xE839 : 0xE701, !up && !wire); } if (!sign.TryGetValue("mic", out g)) return;
            bool off = Audio.Mic < 0 || Audio.MicOff; g.Set(0xE720, off, InUse.Mic.Count > 0 && !off ? Look.Br(Color.FromRgb(255, 149, 0)) : Own == null ? Look.FgB : Look.Br(Own.Value ? Color.FromRgb(245, 245, 247) : Color.FromRgb(29, 29, 31))); var b = g.Parent as Border; var tip = Lang.T("Microphone") + ": " + Lang.T(off ? "Off" : "On") + (InUse.Mic.Count > 0 ? "\n" + Lang.T("In use by") + " " + string.Join(", ", InUse.Mic) : ""); if (b != null && b.ToolTip as string != tip) b.ToolTip = tip;
        }
        /// After a switch was pressed somewhere: show it at once.
        public static async void Signs() { await Audio.Look2(true); foreach (var b in Bars.ToList()) b.Signs2(); }
        string Ime() { var f = N.GetForegroundWindow(); uint p; var hkl = N.GetKeyboardLayout(N.GetWindowThreadProcessId(f, out p)); try { return System.Globalization.CultureInfo.GetCultureInfo((int)(hkl.ToInt64() & 0xffff)).TwoLetterISOLanguageName.ToUpper(); } catch { return "EN"; } }

        // ---- left side
        Border Item(UIElement c, string key, Action<int, int> open, double pad = 9)
        {
            Border b = null; var bi = BarItem.Of(key); if (bi != null) pad = Math.Round(pad * Math.Max(0, Math.Min(300, Cfg.D("finder.spacing", 100))) / 100); b = UI.Hover(c, null, 5, new Thickness(pad, 2, pad, 3)); b.VerticalAlignment = VerticalAlignment.Center; b.Tag = key;
            if (bi != null) b.VerticalAlignment = VerticalAlignment.Stretch; if (c is FrameworkElement) ((FrameworkElement)c).VerticalAlignment = VerticalAlignment.Center; DateTime slid = DateTime.MinValue; Action start = () => { var at = Where(b, key); Popup.CloseAll(); var w = System.Diagnostics.Stopwatch.StartNew(); bool ok = false; Log.Try("finder menu", () => { open(at, topY + hPx + 4); ok = true; }); if (!ok) { var again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; again.Tick += (s, e) => { again.Stop(); if (!Open.Any(p => p.Key == key)) Log.Try("finder menu", () => open(at, topY + hPx + 4)); }; again.Start(); } if (w.ElapsedMilliseconds > 900) Log.Write("slow to open: " + key + " " + w.ElapsedMilliseconds + " ms"); }, go = () => { if ((DateTime.Now - slid).TotalMilliseconds > 700 && WasOpen(key)) return; start(); };
            // a menu opens on the press; an icon waits for the release, because it can also be pulled to another place
            clicks[key] = go; bool press = false, was = false; int px = 0; b.MouseLeftButtonDown += (s, e) => { e.Handled = true; if (e.ClickCount > 1 && Twice && Open.Any(p => p.Key == key)) return; if (bi == null) { go(); return; } was = WasOpen(key); if (Cfg.B("finder.lockbtn")) { if (!was) start(); return; } press = true; px = N.Cursor().X; Hold(key, () => { press = false; if (!was) start(); }); b.CaptureMouse(); };
            if (bi != null) { b.MouseMove += (s, e) => { if (!press || e.LeftButton != MouseButtonState.Pressed || Math.Abs(N.Cursor().X - px) < 9 * Mon.Scale) return; press = false; heldGo = null; Drag(b, bi, px); }; b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (!press) return; press = false; b.ReleaseMouseCapture(); Release(); if (!was) start(); }; }
            if (bi != null) b.MouseRightButtonUp += (s, e) => { e.Handled = true; var q = N.Cursor(); Menu.Pop(bi.Menu2(), q.X, topY + hPx + 4, 0, 0, "fin.mbar"); };
            b.MouseEnter += (s, e) => { if (Open.Any(p => p is Menu && p.Key != null && p.Key.StartsWith("fin.m") && p.Key != key) && key.StartsWith("fin.m")) { go(); slid = DateTime.Now; } }; /* a click right after sliding over must not close what the sliding has opened */ return b;
        }
        /// Left edge of an item on the screen. The bar may have been built anew while the click was on its way.
        int Where(FrameworkElement b, string key)
        {
            if (PresentationSource.FromVisual(b) == null) b = AllItems().FirstOrDefault(x => x.Tag as string == key && PresentationSource.FromVisual(x) != null); return b == null ? N.Cursor().X - 12 : (int)b.PointToScreen(new Point(0, 0)).X;
        }
        StackPanel[] Zones { get { return new[] { leftX, mid, right }; } }
        /// Pulling moves an icon along the bar: to the left, into the middle, or to the right. A thin line shows where it will stand.
        void Drag(Border b, BarItem bi, int x0)
        {
            CloseAll(); FrameworkElement el = b; while (el.Parent is FrameworkElement && !Zones.Contains(el.Parent)) el = (FrameworkElement)el.Parent; double z = Mon.Scale * Inner; var tt = new TranslateTransform(); el.RenderTransform = tt; el.Opacity = 0.75; root.ClipToBounds = false; ((FrameworkElement)root.Children[0]).ClipToBounds = false; b.CaptureMouse(); MouseEventHandler mv = null, lost = null; MouseButtonEventHandler up = null; int zone; BarItem next; double at;
            Action end = () => { Release(); b.MouseMove -= mv; b.MouseLeftButtonUp -= up; b.LostMouseCapture -= lost; b.ReleaseMouseCapture(); el.Opacity = 1; el.RenderTransform = null; mark.Visibility = Visibility.Collapsed; ((FrameworkElement)root.Children[0]).ClipToBounds = true; }; mv = (s, e) => { tt.X = (N.Cursor().X - x0) / z; Spot(el, out zone, out next, out at); mark.Height = Math.Max(8, ActualHeight - 6); mark.Margin = new Thickness(at - 1, 0, 0, 0); mark.Background = Look.AccentB; mark.Visibility = Visibility.Visible; }; lost = (s, e) => end();
            up = (s, e) => { e.Handled = true; Spot(el, out zone, out next, out at); end(); bi.Put(zone, next); }; b.MouseMove += mv; b.MouseLeftButtonUp += up; b.LostMouseCapture += lost;
        }
        /// The place below the pointer: which part of the bar, in front of which icon, and where the line goes.
        void Spot(FrameworkElement el, out int zone, out BarItem next, out double at)
        {
            var host = (FrameworkElement)Content; double x = N.Cursor().X; x = (x - Mon.Bounds.L) / Mon.Scale; Func<FrameworkElement, double> L = e => e.TranslatePoint(new Point(0, 0), host).X, R = e => e.TranslatePoint(new Point(e.ActualWidth, 0), host).X; double w = host.ActualWidth; Func<int, List<FrameworkElement>> In = k => Zones[k].Children.OfType<FrameworkElement>().Where(e => e != el && e.ActualWidth > 0).ToList();
            var m = In(1); double lr = R(left); if (m.Count > 0 && x > L(m[0]) - 26 && x < R(m.Last()) + 26 || m.Count == 0 && Math.Abs(x - w / 2) < w * 0.12) zone = 1; else zone = x < w / 2 && (In(2).Count == 0 || x < L(In(2)[0]) - 10) ? 0 : 2;
            var l = In(zone); var n = l.FirstOrDefault(e => (L(e) + R(e)) / 2 > x); next = n == null ? null : ItemOf(n); at = n != null ? L(n) : l.Count > 0 ? R(l.Last()) : zone == 1 ? w / 2 : zone == 0 ? lr + 2 : w - 10;
        }
        static BarItem ItemOf(FrameworkElement e) { return BarItem.Of(e.Tag as string ?? "") ?? (e is StackPanel ? BarItem.Of("fin.tray") : null); }
        FrameworkElement logoIn; Border logoB; string logoKey;
        /// Kept while nothing about it changes, so that its movement does not start anew with every window.
        Border Logo()
        {
            var lp = Cfg.S("finder.logopath"); int ty = Cfg.I("finder.logotype"); var k = string.Join("|", ty, lp, Own, Look.Fg, Cfg.S("visual.mark"), Cfg.S("visual.markspeed"), Cfg.S("finder.logocolor")); if (logoB != null && k == logoKey) return logoB; logoKey = k; var ink = Cfg.B("finder.logocolor") ? Look.AccentB : Look.FgB;
            FrameworkElement logo = ty == 1 && File.Exists(lp) ? new Image { Source = Icons.File(lp), Width = 17, Height = 17 } : ty == 2 ? UI.Glyph(0xE782, 14, ink) : ty == 3 ? UI.Glyph(0xE713, 15, ink) : ty == 4 ? new Image { Source = Art.Get("dockfinder"), Width = 18, Height = 18 } : (FrameworkElement)Mark(ink); Motion.Rest(logoIn); logoIn = logo; if (!hidden) Motion.Mark(logo); return logoB = Item(logo, "fin.mlogo", (x, y) => Menu.Pop(SystemMenu(), x, y, 0, 0, "fin.mlogo"), 10);
        }
        new void Left() { lg.Run(() => As(Left2)); }
        void Left2()
        {
            left.Children.Clear(); var w = Tracker.Front; if (!Cfg.B("finder.nologo")) left.Children.Add(Logo()); if (Cfg.B("finder.user")) left.Children.Add(Item(UI.Text(Environment.UserName, 13), "fin.muser", (x, y) => Menu.Pop(UserMenu(), x, y, 0, 0, "fin.muser")));
            var name = w == null ? Lang.T("Explorer") : w.AppName; var nt = UI.Text(name, 13, null, FontWeights.Bold); nt.MaxWidth = 220; if (Cfg.B("finder.appname", true)) left.Children.Add(Item(nt, "fin.mapp", (x, y) => Menu.Pop(AppMenu(w), x, y, 0, 0, "fin.mapp"))); if (!Cfg.B("finder.findermenu", true)) return;
            foreach (var m in Menus(w)) { var mm = m; left.Children.Add(Item(UI.Text(m.Text, 13), "fin.m" + m.Text, (x, y) => { var l = mm.Sub(); if (l.Count > 0) Menu.Pop(l, x, y, 0, 0, "fin.m" + mm.Text); })); }
        }
        static FrameworkElement Mark(Brush ink) { var c = new Canvas { Width = 17, Height = 15 }; for (int i = 0; i < 4; i++) { double z = new[] { 3.4, 5.2, 4.4, 3 }[i]; var r = new System.Windows.Shapes.Rectangle { Width = z, Height = z, RadiusX = 1.2, RadiusY = 1.2, Fill = ink }; Canvas.SetLeft(r, new[] { 0, 4, 9.8, 14.6 }[i]); Canvas.SetTop(r, 12 - z); c.Children.Add(r); } var l = new System.Windows.Shapes.Rectangle { Width = 17.6, Height = 1.6, Fill = ink, RadiusX = .8, RadiusY = .8 }; Canvas.SetTop(l, 13.4); c.Children.Add(l); return c; }
        public static List<MI> SystemMenu()
        {
            Func<string, string, Action, MI> A = (s, ask, a) => new MI(Lang.T(s) + "…", () => { if (Cfg.B("finder.messageboxshutdown", true)) Ask.Confirm(Lang.T(ask), Lang.T("Yes"), a, Lang.T("No"), 0xE7E8); else a(); });
            return new List<MI> { new MI(Lang.T("About This PC"), AboutPop.Open), MI.Line, new MI(Lang.T("System Settings") + "…", () => Tracker.Launch("ms-settings:")), new MI(Lang.T("App Store") + "…", () => Tracker.Launch("ms-windows-store:")), MI.Line, new MI("DockFinder " + Lang.T("Preferences") + "…", () => SettingsWindow.Open()), new MI(Lang.T("Restart dock"), App.Restart), new MI(Lang.T("Exit DockFinder"), App.Quit), MI.Line, new MI(Lang.T("Task Manager"), () => Tracker.Launch("taskmgr.exe")) { Hint = "Ctrl+Shift+Esc" }, MI.Line,
                A("Sleep", "Do you want to put your PC to sleep?", () => N.SetSuspendState(false, false, false)), A("Hibernate", "Do you want to make your PC hibernate?", () => N.SetSuspendState(true, false, false)), A("Restart", "Do you want to restart your PC?", () => Sys.Run("shutdown.exe", "/r /t 0")), A("Shut Down", "Do you want to shut down your PC?", () => Sys.Run("shutdown.exe", "/s /hybrid /t 0")), PowerOff.Updates ? A("Update and restart", "Do you want to restart your PC?", () => PowerOff.Install(true)) : null, PowerOff.Updates ? A("Update and shut down", "Do you want to shut down your PC?", () => PowerOff.Install(false)) : null, PowerOff.Item(), MI.Line, new MI(Lang.T("Lock"), () => N.LockWorkStation()) { Hint = "Win+L" }, A("Log out", "Do you want to log out?", () => Sys.Run("shutdown.exe", "/l")) }.Where(x => x != null).ToList();
        }
        static List<MI> UserMenu() { return new List<MI> { MI.Title(Environment.UserName), new MI(Lang.T("Account Settings"), () => Tracker.Launch("ms-settings:yourinfo")), new MI(Lang.T("Lock your screen"), () => N.LockWorkStation()) }; }
        static List<MI> AppMenu(AppWin w)
        {
            if (w == null) return new List<MI> { new MI(Lang.T("New Finder window"), () => Tracker.Launch("explorer.exe")), new MI(Lang.T("Empty the trash") + "…", Sys.EmptyTrash) }; var same = Tracker.Wins.Where(x => x.Key == w.Key).ToList();
            return new List<MI> { new MI(Lang.T("Run this app again"), () => Tracker.Launch(w.Aumid != null && w.Aumid.Contains("!") ? w.Aumid : w.Path)), new MI(Lang.T("Open app location"), () => Tracker.Launch("explorer.exe", "/select,\"" + w.Path + "\"")), BarApps.Offer(BarApps.FromWin(w)), MI.Line, new MI(Lang.T("Hide") + " " + w.AppName, () => same.ForEach(x => Tracker.Minimize(x.H))), new MI(Lang.T("Hide others"), () => Tracker.Wins.Where(x => x.Key != w.Key && !x.Min).ToList().ForEach(x => Tracker.Minimize(x.H))), new MI(Lang.T("Show all"), () => Tracker.Wins.Where(x => x.Min).ToList().ForEach(x => N.ShowWindowAsync(x.H, 9))), MI.Line, new MI(Lang.T("Quit") + " " + w.AppName, () => same.ForEach(x => Tracker.Close(x.H))) };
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
        public List<FrameworkElement> AllItems() { return left.Children.OfType<FrameworkElement>().Concat(Zones.SelectMany(z => z.Children.OfType<FrameworkElement>()).SelectMany(e => e is StackPanel ? ((StackPanel)e).Children.OfType<FrameworkElement>() : new[] { e })).Where(b => (b.Tag as string ?? "").StartsWith("fin")).ToList(); }
        readonly Gate rg = new Gate(), lg = new Gate(); void Right() { if (held != null) { waits = true; return; } ownNow = Own; rg.Run(() => As(Right2)); }
        class Piece { public BarItem Item; public UIElement El; }
        Border trayB; bool trayOpen, traySlide; int trayLeft;
        /// The hidden tray icons come out of the arrow to the left, and go back by themselves after a while.
        void Tray2(bool open) { if (trayOpen == open) return; if (open) { trayOpen = traySlide = true; trayLeft = 14; Right(); return; } trayOpen = false; if (trayB == null) { Right(); return; } var a = new System.Windows.Media.Animation.DoubleAnimation(trayB.ActualWidth, 0, TimeSpan.FromMilliseconds(180)); a.Completed += (s, e) => Right(); trayB.BeginAnimation(WidthProperty, a); }
        /// Where a panel of an icon opens: at its right edge on the right side, below it elsewhere.
        int Edge(string key, int x, out double ax) { var bi = BarItem.Of(key); var b = AllItems().FirstOrDefault(i => i.Tag as string == key && PresentationSource.FromVisual(i) != null); int w = b == null ? 0 : (int)(b.ActualWidth * Inner * Mon.Scale); int z = bi == null ? 2 : bi.Zone; ax = z == 2 ? 1 : z == 1 ? 0.5 : 0; return x + (int)(w * ax); }
        /// How high the contents of the bar may be, in the units the contents are laid out in.
        double Room { get { return Size / Inner; } }
        UIElement CountItem(string tag, int g, string label, Action<int, int> open)
        {
            int st = Cfg.I("finder.mon_style"); var t = UI.Text("", 12.5); num[tag] = t; Steady.Set(t, Count(tag), tag == "temp" ? null : "100%"); return Item(UI.Row(st == 1 ? UI.Glyph(g, 14) : st == 0 && label != "" ? UI.Text(label, 12.5) : null, t.M(st == 2 || label == "" && st == 0 ? 0 : 5)), "fin." + tag, open, 7);
        }
        void Right2()
        {
            Audio.First();
            foreach (var z in Zones) z.Children.Clear(); glyph.Clear(); num.Clear(); sign.Clear(); clock = dhT = tmT = atT = null; atI = atB = null; atOf = "?"; netT = netD = null; dhV = null; tmV = null; dhB = tmB = lyB = trayB = null; lyT = null; batt = null; pct = null; var parts = new List<Piece>(); Action<string, Func<UIElement>> add = (tag, f) => { var bi = BarItem.Of("fin." + tag); if (bi.Pos > 0) { var e = f(); if (e != null) parts.Add(new Piece { Item = bi, El = e }); } };
            Func<string, int, string, Action<int, int>, UIElement> Gl = (k, g, tip, o) => { var t = UI.Glyph(g, 15); glyph[k] = t; var b = Item(t, "fin." + k, o, 7); b.ToolTip = Lang.T(tip); return b; }; Func<string, int, string, Action<int, int>, UIElement> Si = (k, g, tip, o) => { var t = new Sign(g, false); sign[k] = t; var b = Item(t, "fin." + k, o, 7); b.ToolTip = Lang.T(tip); return b; }; double ax;
            add("cal", () => { clock = UI.Text("", 13); Steady.Set(clock, Clock()); return Item(clock, "fin.cal", (x, y) => { x = Edge("fin.cal", x, out ax); CalendarPop.Open(x, y, ax, 0, "fin.cal"); }); }); add("cc", () => Gl("cc", 0xE9E9, "Control Center", (x, y) => { x = Edge("fin.cc", x, out ax); ControlCenter.Open(x, y, "fin.cc", ax); })); add("search", () => Gl("search", 0xE721, "Search", (x, y) => Spotlight.Toggle()));
            add("batt", () => { var b = new BatteryView(); batt = b; pct = UI.Text("", 12); return Item(UI.Row(pct, b.M(5)), "fin.batt", (x, y) => Flyouts.Battery(x, y, "fin.batt"), 7); }); add("vol", () => { var e = Gl("vol", Audio.Glyph(Audio.Out, Audio.OutOff), "Sound", (x, y) => Flyouts.Sound(x, y, "fin.vol")); ((Border)e).MouseWheel += (s, a) => Loud.Go(Math.Sign(a.Delta) * Loud.Step, false, 0); return e; });
            add("disp", () => Gl("disp", 0xE706, "Display", (x, y) => Flyouts.Display(x, y, "fin.disp"))); add("wifi", () => Si("wifi", 0xE701, "Wi-Fi", (x, y) => Flyouts.Net(x, y, "fin.wifi"))); add("bt", () => Gl("bt", 0xE702, "Bluetooth", (x, y) => Flyouts.Bt(x, y, "fin.bt"))); add("stage", () => Gl("stage", 0xE7C4, "Stage Manager", (x, y) => Cfg.Set("stagemanager.enable", !Cfg.B("stagemanager.enable")))); add("ime", () => { var t = UI.Text(Ime(), 11, null, FontWeights.Bold); glyph["ime"] = t; return Item(new Border { Child = t, BorderBrush = Look.FgB, BorderThickness = new Thickness(1.2), CornerRadius = new CornerRadius(3), Padding = new Thickness(3, 0, 3, 1) }, "fin.ime", (x, y) => Flyouts.Input(x, y, "fin.ime"), 6); }); add("mic", () => Si("mic", 0xE720, "Microphone", (x, y) => Flyouts.Mic(x, y, "fin.mic"))); add("weather", () => { var r = UI.Row(new Image { Source = Weather.Icon, Width = 17, Height = 17 }, UI.Text(double.IsNaN(Weather.Now) ? "" : Weather.Deg(Weather.Now), 13).M(5)); return Item(r, "fin.weather", (x, y) => Weather.Open(x, y, 0, 0, "fin.weather"), 7); });
            add("dhaal", () => { dhV = new ShieldView(); dhT = UI.Text("", 13); int st = Cfg.I("finder.dhaal_style"); var own = Cfg.S("finder.dhaal_label", "Ads"); var r = UI.Row(st == 0 || st == 2 ? dhV : null, st == 3 && own != "" ? UI.Text(own, 13) : null, st == 2 ? null : dhT.M(st == 1 ? 0 : 5)); if (st == 1 || st == 3) dhV = null; dhB = Item(r, "fin.dhaal", (x, y) => Shield.Open(x, y, 0, 0, "fin.dhaal"), 7); return dhB; });
            add("ssd", () => { int st = Cfg.I("finder.ssd_style"); var own = Cfg.S("finder.ssd_label", "SSD"); tmV = st == 0 ? new TempView(false) : st == 2 ? new TempView(true) : null; tmT = UI.Text("", 13); tmB = Item(UI.Row(tmV, st == 3 && own != "" ? UI.Text(own, 13) : null, tmT.M(st == 1 || st == 4 ? 0 : 5)), "fin.ssd", (x, y) => Drives.Open(x, y, 0, 0, "fin.ssd"), 7); return tmB; });
            add("io", () => { netD = new NetView(Room, true); var b = Item(Cfg.B("finder.io_glyph") ? UI.Row(UI.Glyph(0xEDA2, 14), netD.M(5)) : (UIElement)netD, "fin.io", (x, y) => DiskIO.Open(x, y, "fin.io"), 7); b.Padding = new Thickness(b.Padding.Left, 0, b.Padding.Right, 0); return b; });
            add("inuse", () => { bool mic = BarItem.Of("fin.mic").Pos > 0; /* it shows by its own colour that it is in use */ var r = UI.Row(new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Background = Look.Br(InUse.Cam.Count > 0 ? Color.FromRgb(40, 200, 64) : Color.FromRgb(255, 149, 0)) }); if (InUse.Mic.Count > 0 && !mic) r.Children.Add(UI.Glyph(0xE720, 12).M(4)); if (InUse.Cam.Count > 0) r.Children.Add(UI.Glyph(0xE722, 12).M(4)); var b = Item(r, "fin.inuse", (x, y) => InUse.Open(x, y, "fin.inuse"), 6); b.ToolTip = InUse.Tip; b.Visibility = InUse.Cam.Count > 0 || InUse.Any && !mic ? Visibility.Visible : Visibility.Collapsed; return b; });
            add("lyrics", () => { lyT = UI.Text("", 12.5, Cfg.B("finder.lyrics_color") ? Look.AccentB : Look.FgB); lyT.MaxWidth = Cfg.D("finder.lyrics_width", 340); lyB = Item(lyT, "fin.lyrics", (x, y) => Flyouts.Music(x, y, "fin.lyrics"), 7); return lyB; });
            add("text", () => Item(UI.Text(Cfg.S("finder.text", "DockFinder"), 13), "fin.text", (x, y) => SettingsWindow.Open("Bar Items"), 7));
            add("cpu", () => CountItem("cpu", 0xE950, "CPU", (x, y) => Flyouts.Monitor(x, y, "fin.cpu"))); add("ram", () => CountItem("ram", 0xEEA0, "RAM", (x, y) => Ram.Open(x, y, "fin.ram"))); add("disk", () => CountItem("disk", 0xEDA2, "SSD", (x, y) => Drives.Open(x, y, 0, 0, "fin.disk"))); add("temp", () => CountItem("temp", 0xE9CA, "", (x, y) => Flyouts.Monitor(x, y, "fin.temp")));
            add("netm", () => { netT = new NetView(Room); var b = Item(netT, "fin.netm", (x, y) => Usage.Speed(x, y, "fin.netm"), 7); b.Padding = new Thickness(b.Padding.Left, 0, b.Padding.Right, 0); return b; });
            add("apptime", () => { int st = Cfg.I("finder.apptime_style"); atT = UI.Text("", 12.5); atI = st == 0 ? new Border { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center } : null; atB = Item(UI.Row(atI, atT.M(st == 0 ? 6 : 0)), "fin.apptime", (x, y) => { x = Edge("fin.apptime", x, out ax); AppTime.Open(x, y, ax, "fin.apptime"); }, 7); TimeNow(); return atB; });
            if (Media.Any && Media.Title != "") add("media", () => { var t = UI.Text(Media.Title + (Media.Artist == "" ? "" : " – " + Media.Artist), 12); t.MaxWidth = 200; return Item(UI.Row(UI.Glyph(Media.Playing ? 0xE8D6 : 0xE769, 12), t.M(6)), "fin.media", (x, y) => Flyouts.Music(x, y, "fin.media"), 7); });
            add("tray", () =>
            {
                var st = Row(); var all = TrayHost.Visible.ToList(); if (all.Count == 0) return null; bool every = Cfg.B("finder.trayall", false), panel = Cfg.I("finder.tray_out") == 1; Func<TrayIcon, bool> vis = t => every ? Cfg.S("systray." + Safe(t.Key), "1") != "0" : Cfg.S("systray." + Safe(t.Key), "0") == "1"; var shown = all.Where(vis).ToList(); var rest = all.Where(t => !vis(t)).ToList();
                if (rest.Count > 0)
                {
                    if (trayOpen && !panel) { var inner = Row(); foreach (var t in rest) inner.Children.Add(TrayHost.View(t, 16)); inner.HorizontalAlignment = HorizontalAlignment.Right; inner.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); trayB = new Border { Child = inner, ClipToBounds = true, Width = Math.Ceiling(inner.DesiredSize.Width) }; st.Children.Add(trayB); if (traySlide) trayB.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(0, trayB.Width, TimeSpan.FromMilliseconds(220)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase(), FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); }
                    var ar = new Arrow(trayOpen && !panel); if (traySlide) ar.Turn(true); traySlide = false; var ab = Item(ar, "fin.tray", (x, y) => { if (panel) TrayPop.Open(x + (int)(26 * Inner * Mon.Scale), y, 1, 0, "fin.tray"); else Tray2(!trayOpen); }, 5); ab.ToolTip = Lang.T("Hidden icons"); st.Children.Add(ab);
                }
                else trayOpen = false; foreach (var t in shown) st.Children.Add(TrayHost.View(t, 16)); return st;
            });
            foreach (var q in BarApps.All) { var a = q; add(a.Tag, () => { var b = Item(BarApps.View(a, Room), "fin." + a.Tag, (x, y) => BarApps.Go(a), 6); b.Padding = new Thickness(b.Padding.Left, 0, b.Padding.Right, 0); b.ToolTip = a.Name; b.MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; BarApps.Go(a, true); } }; return b; }); }
            foreach (var p in parts.OrderByDescending(p => p.Item.Pos)) Zones[p.Item.Zone].Children.Add(p.El); BatteryNow(); Counts(); Signs2(); Live(); Dots();
        }
        TextBlock lyT; Border lyB; TextBlock dhT, tmT; ShieldView dhV; TempView tmV; Border dhB, tmB; string dhTip, tmTip;
        /// Only the numbers change; the bar itself stays as it is.
        void Live()
        {
            As(() =>
            {
                if (lyB != null) { lyT.Text = Lyrics.Line; lyB.Visibility = Lyrics.Line == "" ? Visibility.Collapsed : Visibility.Visible; }
                if (dhB != null) { Steady.Set(dhT, Shield.Text); dhT.Opacity = Shield.Now == Shield.State.On ? 1 : 0.55; if (dhV != null) dhV.InvalidateVisual(); if (dhTip != Shield.Tip || dhB.ToolTip == null) dhB.ToolTip = dhTip = Shield.Tip; dhB.Visibility = Cfg.B("finder.dhaal_hide") && (Shield.Now == Shield.State.Away || Shield.Now == Shield.State.Unknown) ? Visibility.Collapsed : Visibility.Visible; if (Shield.Fresh > 0 && Cfg.B("finder.dhaal_pulse", true) && !Offscreen) { FrameworkElement f = (FrameworkElement)dhV ?? dhT; var pa = new System.Windows.Media.Animation.DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(500)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }; System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(pa, 20); f.BeginAnimation(OpacityProperty, pa); } }
                if (tmB != null) { var d = Drives.Shown; bool every = Cfg.I("finder.ssd_style") == 4; Steady.Set(tmT, d == null ? "–" : every ? string.Join("  ", Drives.All.Where(q => q.Temp > 0).Select(q => Drives.Deg(q.Temp, false))) : Drives.Deg(d.Temp, Cfg.B("finder.ssd_showunit", true))); var c = d == null || !Cfg.B("finder.ssd_color", true) ? null : Drives.Tone(d.Temp); tmT.Foreground = c == null ? Look.FgB : Look.Br(c.Value); if (tmV != null) tmV.InvalidateVisual(); var tip = d == null ? Lang.T("Drive temperature") : d.Name + (d.Letters == "" ? "" : " (" + d.Letters + ")"); if (tip != tmTip || tmB.ToolTip == null) tmB.ToolTip = tmTip = tip; }
            });
        }
        public static string Safe(string k) { return k.Replace('=', '_'); }
        BatteryView batt; TextBlock pct; void BatteryNow() { if (batt == null || pct == null) return; int m = Cfg.I("finder.batteryvalue", 1); bool ac = Sys.Plugged; pct.Visibility = m == 1 || m == 2 && ac || m == 3 && !ac ? Visibility.Visible : Visibility.Collapsed; var bt = Cfg.B("finder.batterytime") ? Sys.BatteryLeft : null; Steady.Set(pct, Sys.BatteryPct + "%" + (bt == null ? "" : "  " + bt)); if (bt != null) pct.Visibility = Visibility.Visible; batt.InvalidateVisual(); }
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
