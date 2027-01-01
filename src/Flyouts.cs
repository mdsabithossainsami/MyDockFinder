// Popups opened from the menu bar: control centre, sound, Wi-Fi, Bluetooth, battery, calendar, search, OSD.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DockFinder
{
    public static class Flyouts
    {
        static Popup Make(string key, bool focus = false) { Popup.CloseAll(); return new Popup { Key = key, Focusing = focus }; }
        static TextBlock Head(string s) { return UI.Text(Lang.T(s), 13, null, FontWeights.SemiBold); }
        static UIElement Link(string s, string uri) { return UI.Hover(UI.Text(Lang.T(s) + "…", 13), () => { Popup.CloseAll(); Tracker.Launch(uri); }, 5, new Thickness(8, 5, 8, 5)); }
        static StackPanel Box(double w, params UIElement[] c) { var p = UI.Col(c); p.Margin = new Thickness(10); p.Width = w; return p; }
        static UIElement Pick(int glyph, string text, bool on, Action a, string right = null)
        {
            var ic = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = on ? Look.AccentB : Look.CardB, Child = UI.Glyph(glyph, 13, on ? Brushes.White : Look.FgB) }; var t = UI.Text(text, 13); t.Margin = new Thickness(9, 0, 0, 0); var d = new DockPanel(); d.Children.Add(ic); if (right != null) { var r = UI.Text(right, 12, Look.Fg2B); DockPanel.SetDock(r, System.Windows.Controls.Dock.Right); d.Children.Add(r); } d.Children.Add(t); return UI.Hover(d, a, 6, new Thickness(6, 4, 6, 4));
        }

        public static void Sound(int x, int y, string key)
        {
            var p = Make(key); Action fill = null; fill = () =>
            {
                var c = Box(270, Head("Sound").M(4, 0, 0, 8), new Slide(0, 100, Audio.Get(), v => Audio.Set(v), 262, 0xE767).M(4, 0, 4, 6)); c.Children.Add(UI.Split(UI.Text(Lang.T("Mute"), 13), new Toggle(Audio.Muted(), b => Audio.Mute(b))).M(8, 2, 6, 2)); c.Children.Add(UI.Line()); c.Children.Add(UI.Text(Lang.T("Output"), 11, Look.Fg2B, FontWeights.SemiBold).M(8, 2, 0, 3)); foreach (var d in Audio.Devices(0)) { var dd = d; c.Children.Add(Pick(0xE7F5, d.Name, d.Default, () => { Audio.SetDefault(dd.Id); fill(); })); }
                var mic = Audio.Devices(1); if (mic.Count > 0) { c.Children.Add(UI.Line()); c.Children.Add(UI.Split(UI.Text(Lang.T("Microphone"), 13), new Toggle(!Audio.Muted(1), b => { Audio.Mute(!b, 1); FinderBar.Signs(); })).M(8, 2, 6, 6)); c.Children.Add(new Slide(0, 100, Audio.Get(1), v => Audio.Set(v, 1), 262, 0xE720).M(4, 0, 4, 6)); foreach (var d in mic) { var dd = d; c.Children.Add(Pick(0xE720, d.Name, d.Default, () => { Audio.SetDefault(dd.Id); fill(); })); } } c.Children.Add(UI.Line()); c.Children.Add(Link("Audio settings", "ms-settings:sound")); p.Content = c;
            }; fill(); p.ShowAt(x, y);
        }
        /// On, off, how loud, which one, and who is listening.
        public static void Mic(int x, int y, string key)
        {
            if (Cfg.I("finder.mic_click") == 1 && !Popup.Offscreen && !Popup.Quiet) { Audio.Mute(!Audio.Muted(1), 1); FinderBar.Signs(); return; } var p = Make(key); Action fill = null; fill = () =>
            {
                bool on = !Audio.Muted(1); var mic = Audio.Devices(1); var c = Box(270, UI.Split(UI.Row(new Sign(0xE720, !on || mic.Count == 0), Head("Microphone").M(8)), new Toggle(on, b => { Audio.Mute(!b, 1); FinderBar.Signs(); fill(); })).M(6, 0, 6, 8)); if (mic.Count == 0) c.Children.Add(UI.Text(Lang.T("No microphone found"), 12, Look.Fg2B).M(8, 0, 0, 6)); else { c.Children.Add(new Slide(0, 100, Audio.Get(1), v => { Audio.Set(v, 1); FinderBar.Signs(); }, 262, 0xE720).M(4, 0, 4, 6)); foreach (var d in mic) { var dd = d; c.Children.Add(Pick(0xE720, d.Name, d.Default, () => { Audio.SetDefault(dd.Id); fill(); })); } }
                if (InUse.Mic.Count > 0) { c.Children.Add(UI.Line()); c.Children.Add(UI.Text(Lang.T("In use by"), 11, Look.Fg2B, FontWeights.SemiBold).M(8, 2, 0, 3)); foreach (var n in InUse.Mic) c.Children.Add(UI.Text(n, 13).M(8, 2, 8, 2)); } c.Children.Add(UI.Line()); c.Children.Add(Link("Which apps may use it", "ms-settings:privacy-microphone")); c.Children.Add(Link("Audio settings", "ms-settings:sound")); p.Content = c;
            }; fill(); p.ShowAt(x, y);
        }
        public static void Battery(int x, int y, string key)
        {
            var p = Make(key); Action fill = null; fill = () => { var t = Sys.BatteryTime(); var c = Box(250, UI.Split(Head("Battery"), UI.Text(Sys.BatteryPct + "%", 13, Look.Fg2B)).M(8, 0, 8, 4), UI.Text(Lang.T(Sys.Plugged ? Sys.BatteryPct >= 100 ? "Battery Fully" : "Power Source Connected" : "On battery power") + (t == null ? "" : "  ·  " + t), 12, Look.Fg2B).M(8, 0, 0, 2), UI.Line(), UI.Text(Lang.T("Power plan"), 11, Look.Fg2B, FontWeights.SemiBold).M(8, 2, 0, 3)); var cur = Sys.Plan; foreach (var q in Sys.Plans) { var qq = q; c.Children.Add(Pick(0xE945, Lang.T(q.Key), q.Value == cur, () => { Sys.Plan = qq.Value; fill(); })); } c.Children.Add(UI.Line()); c.Children.Add(Link("Battery settings", "ms-settings:batterysaver")); p.Content = c; }; fill(); p.ShowAt(x, y);
        }
        public static void Display(int x, int y, string key)
        {
            var p = Make(key); int b = Bright.Get(); var c = Box(270, Head("Display").M(4, 0, 0, 8)); if (b >= 0) c.Children.Add(new Slide(1, 100, b, v => Bright.Set((int)v), 262, 0xE706).M(4, 0, 4, 6)); var ext = new StackPanel(); c.Children.Add(ext);
            Task.Run(() => Bright.External()).ContinueWith(t => p.Dispatcher.BeginInvoke(new Action(() => { foreach (var m in t.Result) { var mm = m; ext.Children.Add(UI.Text(m.Name, 11, Look.Fg2B).M(8)); ext.Children.Add(new Slide(1, 100, m.Cur, v => Bright.SetExternal(mm.Mon, (int)v), 262, 0xE706).M(4, 2, 4, 6)); } }))); c.Children.Add(UI.Split(UI.Text(Lang.T("Dark Mode"), 13), new Toggle(Look.Dark, d => { p.Close(); ControlCenter.Dark(d); })).M(8, 2, 6, 4)); c.Children.Add(UI.Line()); c.Children.Add(UI.Text(Lang.T("Screen Mirroring"), 11, Look.Fg2B, FontWeights.SemiBold).M(8, 2, 0, 3));
            foreach (var o in new[] { new[] { "Main screen only", "/internal" }, new[] { "Duplicate", "/clone" }, new[] { "Expand", "/extend" }, new[] { "Secondary screen only", "/external" } }) { var oo = o; c.Children.Add(UI.Hover(UI.Text(Lang.T(o[0]), 13), () => { p.Close(); Sys.Run("DisplaySwitch.exe", oo[1]); }, 5, new Thickness(8, 4, 8, 4))); } c.Children.Add(UI.Line()); c.Children.Add(Link("Night Light", "ms-settings:nightlight")); c.Children.Add(Link("Display settings", "ms-settings:display")); p.Content = c; p.ShowAt(x, y);
        }
        public static void Net(int x, int y, string key)
        {
            var p = Make(key, true); var list = new StackPanel(); Toggle sw = null; bool typing = false; Action load = null;
            load = () => Task.Run(() => Wifi.List()).ContinueWith(t => p.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (typing) return; list.Children.Clear(); if (!Wifi.Available) { list.Children.Add(UI.Text(Lang.T("No Wi-Fi adapter found"), 12, Look.Fg2B).M(8, 4)); return; } if (Wifi.Denied) { var w = UI.Text(Lang.T("Windows needs location access to list Wi-Fi networks."), 12, Look.Fg2B); w.TextWrapping = TextWrapping.Wrap; list.Children.Add(w.M(8, 4, 8, 4)); list.Children.Add(Link("Location settings", "ms-settings:privacy-location")); return; }
                foreach (var n in t.Result.Take(12)) { var nn = n; int g = n.Signal > 75 ? 0xE701 : n.Signal > 50 ? 0xE874 : n.Signal > 25 ? 0xE873 : 0xE872; list.Children.Add(Pick(g, n.Name, n.On, () => { if (nn.On) { Wifi.Disconnect(); Later(900, load); return; } if (nn.Profile != null || !nn.Secure) { Wifi.Connect(nn, null); Later(2500, load); return; } typing = true; list.Children.Clear(); AskPass(list, nn, () => { typing = false; load(); }); }, n.Secure ? "🔒" : null)); }
            })));
            sw = new Toggle(Radios.WifiOn, async b => { await Radios.Set(false, b); FinderBar.Signs(); Later(1500, load); }); var c = Box(285, UI.Split(Head("Wi-Fi"), sw).M(8, 0, 6, 6), Usage.Today(p, true), UI.Line(), list, UI.Line(), Link("Network settings", "ms-settings:network")); p.Content = c; p.ShowAt(x, y); load(); Task.Run(() => Wifi.Scan()); Later(3000, () => { if (p.IsVisible) load(); }); Radios.Refresh().ContinueWith(t => p.Dispatcher.BeginInvoke(new Action(() => sw.Set(Radios.WifiOn))));
        }
        static void Later(int ms, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (s, e) => { t.Stop(); a(); }; t.Start(); }
        /// The password goes only to Windows' own Wi-Fi service; it is not kept or logged.
        static void AskPass(StackPanel list, Wifi.Net n, Action done)
        {
            var pb = new PasswordBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.FgB, CaretBrush = Look.FgB, FontSize = 13 }; Action go = () => { if (pb.Password.Length < 8) return; Wifi.Connect(n, pb.Password); pb.Clear(); Later(3000, done); }; pb.KeyDown += (s, e) => { if (e.Key == Key.Enter) go(); }; list.Children.Add(UI.Text(n.Name, 13, null, FontWeights.SemiBold).M(8, 4, 0, 6)); list.Children.Add(new Border { Child = pb, Background = Look.CardB, BorderBrush = Look.LineB, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(8, 0, 8, 8) }); list.Children.Add(UI.Row(UI.Button(Lang.T("Cancel"), done), UI.Button(Lang.T("Join"), go, true)).With(r => { r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 0, 8, 4); })); pb.Focus();
        }
        public static void Bt(int x, int y, string key)
        {
            var p = Make(key); var list = new StackPanel(); var sw = new Toggle(Radios.BtOn, async b => await Radios.Set(true, b)); p.Content = Box(260, UI.Split(Head("Bluetooth"), sw).M(8, 0, 6, 6), UI.Line(), list, UI.Line(), Link("Bluetooth settings", "ms-settings:bluetooth")); p.ShowAt(x, y); int mode = Cfg.I("finder.bluetoothbattery", 2);
            Func<Task> load = async () => { await Radios.Refresh(); sw.Set(Radios.BtOn); await Radios.LoadDevices(); list.Children.Clear(); foreach (var d in Radios.Devices.Take(12)) list.Children.Add(Pick(0xE702, d.Name, d.On, () => { p.Close(); Tracker.Launch("ms-settings:bluetooth"); }, d.On && d.Battery >= 0 && mode == 2 ? d.Battery + "%" : null)); if (list.Children.Count == 0) list.Children.Add(UI.Text(Lang.T("No devices"), 12, Look.Fg2B).M(8, 4)); }; var _ = load();
        }
        public static void Input(int x, int y, string key)
        {
            var arr = new IntPtr[32]; int n = N.GetKeyboardLayoutList(32, arr); var front = Tracker.Front; uint pid; var cur = front == null ? IntPtr.Zero : N.GetKeyboardLayout(N.GetWindowThreadProcessId(front.H, out pid)); var l = new List<MI>();
            for (int i = 0; i < n; i++) { var h = arr[i]; string name; try { name = CultureInfo.GetCultureInfo((int)(h.ToInt64() & 0xffff)).NativeName; } catch { name = h.ToString("X"); } l.Add(new MI(name, () => { if (front != null) N.PostMessage(front.H, 0x50, IntPtr.Zero, h); }) { Check = h == cur }); }
            l.Add(MI.Line); l.Add(new MI(Lang.T("Show emoticons and symbols"), () => N.Keys(0x5B, 0xBE))); l.Add(new MI(Lang.T("Show on-screen keyboard"), () => Tracker.Launch("osk.exe"))); l.Add(new MI(Lang.T("Keyboard settings") + "…", () => Tracker.Launch("ms-settings:regionlanguage"))); Menu.Pop(l, x, y, 0, 0, key);
        }
        public static void Monitor(int x, int y, string key)
        {
            var p = Make(key); var cpu = new Graph(); var net = new Graph { Auto = true }; var a = UI.Text("", 12, Look.Fg2B); var b = UI.Text("", 12, Look.Fg2B); var m = new ProgressLine(); var d = UI.Text("", 12, Look.Fg2B); var top = new StackPanel(); Func<string, UIElement, UIElement> H = (s, v) => UI.Split(Head(s), v).M(0, 6, 0, 4); var mt = UI.Text("", 12, Look.Fg2B); p.Content = Box(270, H("Processor", a), cpu, H("Memory", mt), m, H("Network", b), net, UI.Line(), H("Storage", d), top, UI.Line(), Link("Task Manager", "taskmgr.exe"));
            foreach (var dr in DriveInfo.GetDrives().Where(q => q.DriveType == DriveType.Fixed && q.IsReady)) { double used = 1 - (double)dr.AvailableFreeSpace / dr.TotalSize; var pl = new ProgressLine { V = used }; top.Children.Add(UI.Split(UI.Text(dr.Name, 12), UI.Text((dr.AvailableFreeSpace >> 30) + " GB " + Lang.T("free"), 11, Look.Fg2B))); top.Children.Add(pl.M(0, 3, 0, 6)); }
            Action tick = () => { Sys.DiskSeen = DateTime.Now; a.Text = Sys.Cpu.ToString("0") + "%" + (Sys.Temp > 0 ? "  ·  " + Sys.Temp.ToString("0") + "°C" : ""); mt.Text = Sys.MemUsed.ToString("0.0") + " / " + Sys.MemTotal.ToString("0.0") + " GB"; m.V = Sys.Mem / 100; m.InvalidateVisual(); b.Text = "↓ " + Sys.Rate(Sys.Down) + "  ↑ " + Sys.Rate(Sys.Up); d.Text = Sys.DiskPct > 0 ? Sys.DiskPct.ToString("0") + "%" : ""; cpu.Add(Sys.Cpu); net.Add(Sys.Down + Sys.Up); }; var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (s, e) => tick(); p.Closed += (s, e) => t.Stop(); tick(); t.Start(); p.ShowAt(x, y);
        }
        class Graph : FrameworkElement
        {
            readonly List<double> v = new List<double>(); public bool Auto; public Graph() { Height = 44; } public void Add(double d) { v.Add(d); if (v.Count > 60) v.RemoveAt(0); InvalidateVisual(); }
            protected override void OnRender(DrawingContext dc) { double w = ActualWidth, h = Height, max = Auto ? Math.Max(1024, v.DefaultIfEmpty(1).Max()) : 100; dc.DrawRoundedRectangle(Look.CardB, null, new Rect(0, 0, w, h), 6, 6); if (v.Count < 2) return; var g = new StreamGeometry(); using (var c = g.Open()) { double x0 = w - (v.Count - 1) * w / 59; c.BeginFigure(new Point(x0, h), true, true); for (int i = 0; i < v.Count; i++) c.LineTo(new Point(x0 + i * w / 59, h - 2 - (h - 6) * v[i] / max), true, true); c.LineTo(new Point(w, h), false, false); } dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 6, 6)); dc.DrawGeometry(Look.Br(Look.A(0.3, Look.Accent)), new Pen(Look.AccentB, 1.3), g); dc.Pop(); }
        }
        public class ProgressLine : FrameworkElement { public double V; public ProgressLine() { Height = 6; } protected override void OnRender(DrawingContext dc) { dc.DrawRoundedRectangle(Look.LineB, null, new Rect(0, 0, ActualWidth, 6), 3, 3); dc.DrawRoundedRectangle(V > 0.9 ? Look.Br(Color.FromRgb(255, 59, 48)) : Look.AccentB, null, new Rect(0, 0, Math.Max(6, ActualWidth * V), 6), 3, 3); } }

        public static UIElement Player(double w)
        {
            var img = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(7), Background = Media.Cover != null ? (Brush)new ImageBrush(Media.Cover) { Stretch = Stretch.UniformToFill } : Look.CardB, Child = Media.Cover == null ? UI.Glyph(0xE8D6, 18) : null }; var a = UI.Text(Media.Title == "" ? Lang.T("Not playing") : Media.Title, 13, null, FontWeights.SemiBold); var b = UI.Text(Media.Artist, 12, Look.Fg2B); var tx = UI.Col(a, b); tx.Margin = new Thickness(10, 0, 4, 0); tx.VerticalAlignment = VerticalAlignment.Center; var btn = UI.Row(UI.Hover(UI.Glyph(0xE892, 13), () => Media.Do("prev")), UI.Hover(UI.Glyph(Media.Playing ? 0xE769 : 0xE768, 15), () => Media.Do("play")), UI.Hover(UI.Glyph(0xE893, 13), () => Media.Do("next"))); btn.VerticalAlignment = VerticalAlignment.Center;
            var d = new DockPanel { Width = w }; d.Children.Add(img); DockPanel.SetDock(btn, System.Windows.Controls.Dock.Right); d.Children.Add(btn); d.Children.Add(tx); return d;
        }
        public static void Music(int x, int y, string key) { var p = Make(key); Action f = () => p.Content = new Border { Child = Player(290), Margin = new Thickness(12) }; f(); Media.Changed += f; p.Closed += (s, e) => Media.Changed -= f; p.ShowAt(x, y); }
    }

    public static class ControlCenter
    {
        public static void Dark(bool d) { int m = Cfg.I("normal.darkmode", 3); if (m == 3 || Cfg.B("normal.darkmodesystem", true)) { if (m != 3) Cfg.Set("normal.darkmode", d ? 2 : 1); Look.SetOsDark(d); } else Cfg.Set("normal.darkmode", d ? 2 : 1); Look.Update(); }
        static Border Big(int g, string t, string s, bool on, Action a)
        {
            var ic = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = on ? Look.AccentB : Look.Br(Look.A(0.18, Look.Fg)), Child = UI.Glyph(g, 14, on ? Brushes.White : Look.FgB) }; var tx = UI.Col(UI.Text(t, 13, null, FontWeights.SemiBold), s == null ? null : UI.Text(s, 11, Look.Fg2B)); tx.VerticalAlignment = VerticalAlignment.Center; tx.Margin = new Thickness(9, 0, 0, 0); tx.MaxWidth = 95; return UI.Hover(UI.Row(ic, tx), a, 8, new Thickness(4));
        }
        static UIElement Small(int g, string t, bool on, Action a) { var b = UI.Card(UI.Col(UI.Glyph(g, 17, on ? Look.AccentInk : Look.FgB), new Viewbox { Child = UI.Text(t, 10.5), StretchDirection = StretchDirection.DownOnly, Height = 15, Margin = new Thickness(-7, 4, -7, 0) }), 9); /* a long name gets a little smaller instead of being cut off */ b.Width = 72; b.Margin = new Thickness(0, 0, 8, 8); b.MouseLeftButtonUp += (s, e) => Log.Try("cc", a); return b; }
        public static void Open(int x, int y, string key, double ax = 1)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; Action fill = null; fill = () =>
            {
                if (Mouse.Captured is Slide) return; /* a new song must not take the slider out of the hand */ var net = Wifi.WifiUp; var conn = UI.Card(UI.Col(Big(0xE701, "Wi-Fi", Lang.T(net ? "Connected" : Radios.WifiOn ? "On" : "Off"), Radios.WifiOn, async () => { await Radios.Set(false, !Radios.WifiOn); fill(); }), Big(0xE702, "Bluetooth", Lang.T(Radios.BtOn ? "On" : "Off"), Radios.BtOn, async () => { await Radios.Set(true, !Radios.BtOn); fill(); }), Big(0xE709, Lang.T("Airplane Mode"), null, false, () => { p.Close(); Tracker.Launch("ms-settings:network-airplanemode"); })), 6); conn.Width = 152; conn.Margin = new Thickness(0, 0, 8, 8);
                var r = new WrapPanel { Width = 160 }; r.Children.Add(Small(0xE708, Lang.T("Dark Mode"), Look.Dark, () => { p.Close(); Dark(!Look.Dark); })); r.Children.Add(Small(0xE7C4, Lang.T("Stage Manager"), Cfg.B("stagemanager.enable"), () => { p.Close(); Cfg.Set("stagemanager.enable", !Cfg.B("stagemanager.enable")); })); r.Children.Add(Small(0xE793, Lang.T("Night Light"), false, () => { p.Close(); Tracker.Launch("ms-settings:nightlight"); })); r.Children.Add(Small(0xE708 + 0x37, Lang.T("Focus"), false, () => { p.Close(); Tracker.Launch("ms-settings:quiethours"); }));
                var c = new StackPanel { Margin = new Thickness(12, 12, 4, 4), Width = 320 }; c.Children.Add(UI.Row(conn, r)); int b = Bright.Get(); if (b >= 0) c.Children.Add(UI.Card(UI.Col(UI.Text(Lang.T("Display"), 12, null, FontWeights.SemiBold).M(2, 0, 0, 6), new Slide(1, 100, b, v => Bright.Set((int)v), 288, 0xE706)), 10).M(0, 0, 8, 8)); c.Children.Add(UI.Card(UI.Col(UI.Text(Lang.T("Sound"), 12, null, FontWeights.SemiBold).M(2, 0, 0, 6), new Slide(0, 100, Audio.Get(), v => Audio.Set(v), 288, 0xE767)), 10).M(0, 0, 8, 8)); c.Children.Add(UI.Card(Flyouts.Player(288), 10).M(0, 0, 8, 8));
                var acts = UI.Row(Small(0xE7F4, Lang.T("Screen Mirroring"), false, () => { p.Close(); N.Keys(0x5B, 0x50); }), Small(0xE722, Lang.T("Screenshot"), false, () => { p.Close(); Snap.Go(0.3); }), Small(0xE8EF, Lang.T("Calculator"), false, () => { p.Close(); Tracker.Launch("calc.exe"); }), Small(0xE91C, Lang.T("Notifications"), false, () => { p.Close(); N.Keys(0x5B, 0x4E); })); c.Children.Add(acts); p.Content = c;
            }; fill(); Media.Changed += fill; p.Closed += (s, e) => Media.Changed -= fill; p.ShowAt(x, y, ax, 0); Radios.Refresh().ContinueWith(t => p.Dispatcher.BeginInvoke(new Action(() => { if (p.IsVisible) fill(); })));
        }
    }

    public static class CalendarPop
    {
        public static void Open(int x, int y, double ax, double ay, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; var m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); Action fill = null; var big = UI.Text("", 26, null, FontWeights.SemiBold).M(4); Steady.Set(big, Clk.T(DateTime.Now, true)); fill = () =>
            {
                if (big.Parent is Panel) ((Panel)big.Parent).Children.Remove(big); var cul = Art.Culture; var g = new Grid { Width = 252 }; for (int i = 0; i < 7; i++) g.ColumnDefinitions.Add(new ColumnDefinition()); for (int i = 0; i < 7; i++) g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(i == 0 ? 24 : 32) }); int first = (int)cul.DateTimeFormat.FirstDayOfWeek, off = ((int)m.DayOfWeek - first + 7) % 7;
                for (int i = 0; i < 7; i++) { var t = UI.Text(cul.DateTimeFormat.ShortestDayNames[(first + i) % 7], 11, Look.Fg2B, FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; Grid.SetColumn(t, i); g.Children.Add(t); }
                for (int i = 0; i < 42; i++) { var d = m.AddDays(i - off); bool today = d == DateTime.Today; var t = UI.Text(d.Day.ToString(), 13, today ? Brushes.White : d.Month == m.Month ? Look.FgB : Look.Fg2B, today ? FontWeights.Bold : FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Center; if (d.Month != m.Month) t.Opacity = 0.6; var b = new Border { Child = t, Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = today ? Look.Br(Color.FromRgb(255, 59, 48)) : Brushes.Transparent }; Grid.SetColumn(b, i % 7); Grid.SetRow(b, 1 + i / 7); g.Children.Add(b); }
                var nav = UI.Row(UI.Hover(UI.Glyph(0xE76B, 11), () => { m = m.AddMonths(-1); fill(); }), UI.Hover(UI.Glyph(0xECCB, 9), () => { m = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); fill(); }), UI.Hover(UI.Glyph(0xE76C, 11), () => { m = m.AddMonths(1); fill(); })); p.Content = UI.Col(big, UI.Text(DateTime.Now.ToString("dddd, d MMMM", cul), 15, null, FontWeights.SemiBold).M(4), UI.Split(UI.Text(m.ToString("MMMM yyyy", cul), 13, null, FontWeights.SemiBold).M(4), nav).M(0, 8, 0, 4), g, UI.Line(), UI.Row(UI.Button(Lang.T("Notifications"), () => { p.Close(); N.Keys(0x5B, 0x4E); }), UI.Button(Lang.T("Time & Date"), () => { p.Close(); Tracker.Launch("ms-settings:dateandtime"); }))).With(c => c.Margin = new Thickness(14));
            }; fill(); var beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; beat.Tick += (s, e) => Steady.Set(big, Clk.T(DateTime.Now, true)); beat.Start(); p.Closed += (s, e) => beat.Stop(); p.MouseWheel += (s, e) => { m = m.AddMonths(e.Delta > 0 ? -1 : 1); fill(); }; p.ShowAt(x, y, ax, ay);
        }
    }

    public static class AboutPop
    {
        static string Q(string cls, string prop) { try { using (var s = new System.Management.ManagementObjectSearcher("SELECT " + prop + " FROM " + cls)) foreach (System.Management.ManagementObject o in s.Get()) return Convert.ToString(o[prop]).Trim(); } catch { } return "–"; }
        public static async void Open()
        {
            var v = await Task.Run(() => new[] { Q("Win32_ComputerSystem", "Model"), Q("Win32_Processor", "Name"), Q("Win32_VideoController", "Name"), Q("Win32_OperatingSystem", "Caption") + " (" + Environment.OSVersion.Version.Build + ")" }); var m = new N.MEM { cb = 64 }; N.GlobalMemoryStatusEx(ref m); var p = new Popup { Dismiss = false, Focusing = true, Key = "about" }; Func<string, string, UIElement> R = (a, b) => { var l = UI.Text(Lang.T(a), 12, null, FontWeights.SemiBold); l.Width = 90; l.TextAlignment = TextAlignment.Right; var t = UI.Text(b, 12, Look.Fg2B).M(10); t.MaxWidth = 250; return UI.Row(l, t).M(0, 3); };
            p.Content = UI.Col(Preview.Light(Color.FromRgb(255, 95, 87), p.Close).With(l => l.HorizontalAlignment = HorizontalAlignment.Left), UI.Glyph(0xE7F8, 84).M(0, 4, 0, 10), UI.Text(Environment.MachineName, 20, null, FontWeights.Bold).With(t => t.HorizontalAlignment = HorizontalAlignment.Center), UI.Text(v[0], 12, Look.Fg2B).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 2, 0, 14); }), R("Processor", v[1]), R("Graphics", v[2]), R("Memory", Math.Round(m.total / 1073741824.0) + " GB"), R("OS", v[3]), UI.Button(Lang.T("More info") + "…", () => { p.Close(); Tracker.Launch("ms-settings:about"); }).With(b => { b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new Thickness(0, 18, 0, 0); })).With(c => { c.Margin = new Thickness(16, 14, 26, 20); c.MinWidth = 320; }); var mo = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt((mo.L + mo.R) / 2, (mo.T + mo.B) / 2, 0.5, 0.6);
        }
    }

    /// App and file search box.
    public static class Spotlight
    {
        public static void Toggle()
        {
            if (Popup.WasOpen("fin.search")) return; Popup.CloseAll(); var p = new Popup { Key = "fin.search", Focusing = true }; var res = new StackPanel(); int sel = 0; var acts = new List<Action>(); var box = new TextBox { FontSize = 22, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Look.FgB, CaretBrush = Look.FgB, FontFamily = Look.Font, Width = 520 };
            Action paint = () => { for (int i = 0; i < res.Children.Count; i++) ((Border)res.Children[i]).Background = i == sel ? Look.HoverB : Brushes.Transparent; };
            Func<ImageSource, string, string, Action, Image> add = (img, t, s, a) => { int me = acts.Count; Action go = () => { p.Close(); Log.Try("search", a); }; var im = new Image { Source = img, Width = 26, Height = 26 }; acts.Add(go); var tx = UI.Text(t, 14); tx.MaxWidth = 380; var b = new Border { Child = UI.Row(im, tx.M(10), UI.Text(s, 11, Look.Fg2B).M(10)), CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 5, 8, 5) }; b.MouseEnter += (o, e) => { sel = me; paint(); }; b.MouseLeftButtonUp += (o, e) => go(); res.Children.Add(b); return im; };
            box.TextChanged += (s, e) =>
            {
                res.Children.Clear(); acts.Clear(); sel = 0; var q = box.Text.Trim(); if (q == "") return; double r; if (q.Any(c => "+-*/".Contains(c)) && q.All(c => "0123456789.+-*/() ".Contains(c))) try { r = Convert.ToDouble(new System.Data.DataTable().Compute(q, null), CultureInfo.InvariantCulture); add(Art.Get("run"), "= " + r.ToString("0.########"), Lang.T("Copy"), () => Clipboard.SetText(r.ToString("0.########"))); } catch { }
                foreach (var a in AppList.All().Where(a => a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).OrderBy(a => a.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1).Take(7)) { var aa = a; var src = a.Id.Contains("\\") && File.Exists(a.Id) ? a.Id : "shell:AppsFolder\\" + a.Id; bool now = Icons.Ready(src); var im = add(now ? Icons.App(src) : null, a.Name, Lang.T("App"), () => AppList.Launch(aa)); /* a picture that is not ready yet must not hold up the typing */ if (!now) p.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (PresentationSource.FromVisual(im) != null) im.Source = Icons.App(src); })); }
                add(Art.Get("folder"), Lang.T("Search files for") + " “" + q + "”", "Explorer", () => Tracker.Launch("search-ms:query=" + Uri.EscapeDataString(q) + "&")); add(Art.Get("network"), Lang.T("Search the web for") + " “" + q + "”", "", () => Tracker.Launch("https://duckduckgo.com/?q=" + Uri.EscapeDataString(q))); paint();
            };
            p.PreviewKeyDown += (s, e) => { if (e.Key == Key.Down) { sel = Math.Min(acts.Count - 1, sel + 1); paint(); e.Handled = true; } if (e.Key == Key.Up) { sel = Math.Max(0, sel - 1); paint(); e.Handled = true; } if (e.Key == Key.Enter && sel < acts.Count && sel >= 0) acts[sel](); }; var row = UI.Row(UI.Glyph(0xE721, 20, Look.Fg2B).M(4, 0, 12), box); p.Content = UI.Col(row, res.M(0, 8)).With(c => c.Margin = new Thickness(14, 12, 14, 8)); var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt((m.L + m.R) / 2, m.T + m.H / 4, 0.5, 0); box.Focus(); Keyboard.Focus(box);
        }
    }

    /// Volume / brightness bubble and short notices.
    public class Osd : Popup
    {
        static Osd cur; static DispatcherTimer hide; readonly Speaker horn = new Speaker(); readonly TextBlock sign = UI.Glyph(0xE706, 18), pct = UI.Text("100%", 11, Look.Fg2B); Meter bar; int style; bool off, gone, drawn; double alert = 1000;
        /// A plain matte panel without glass, so nothing has to be prepared and nothing behind it can hide it.
        public static Color Matte { get { return Look.Dark ? Color.FromRgb(40, 40, 42) : Color.FromRgb(242, 242, 244); } }
        Osd() { Dismiss = false; Part = "none"; Background = Look.Br(Matte); ContentRendered += (s, e) => drawn = true; Closed += (s, e) => { gone = true; if (cur == this) cur = null; }; }
        /// It must come at once also while the PC is busy or a key is held.
        protected override bool Prompt { get { return true; } }
        /// The time counts only from the first picture on, and only while the program answers. Otherwise a busy PC would take the bar away before anybody has seen it, and only the sound would be left.
        static void Bye(Osd o, int ms) { if (hide != null) hide.Stop(); int left = Math.Max(1, ms / 100), blind = 0; var t = hide = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(100) }; t.Tick += (s, e) => { if (!o.drawn && !Offscreen && ++blind < 50) return; if (--left > 0) return; t.Stop(); o.Fade(); }; t.Start(); }
        UIElement Whole { get { return VisualTreeHelper.GetChildrenCount(this) == 0 ? null : VisualTreeHelper.GetChild(this, 0) as UIElement; } }
        /// Panel, edge and contents go together; a key pressed meanwhile brings them back.
        int fade; void Fade() { if (gone) return; var w = Whole; int no = ++fade; if (w == null || Offscreen || !SystemParameters.ClientAreaAnimation) { Close(); return; } var a = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(190)); a.Completed += (s, e) => { if (no == fade) Close(); }; w.BeginAnimation(OpacityProperty, a); }
        void Stay() { fade++; var w = Whole; if (w != null) w.BeginAnimation(OpacityProperty, null); if (!Offscreen && H != IntPtr.Zero) N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
        static void Level(int glyph, double v, bool off = false, double alert = 1000, double from = -1)
        {
            int st = Cfg.I("finder.mediatype", 1); if (st == 0) return; if (cur != null && (cur.style != st || cur.gone || !cur.IsVisible)) { var old = cur; cur = null; old.Close(); }
            if (cur == null) { var o = new Osd { style = st }; cur = o; try { o.Build(from >= 0 ? from : v, alert); } catch { if (cur == o) cur = null; try { o.Close(); } catch { } throw; } /* a bar that failed must not stand in the way of the next one */ }
            cur.Stay(); cur.off = off; cur.alert = alert; bool sound = glyph != 0xE720 && glyph != 0xE706; cur.horn.Visibility = sound ? Visibility.Visible : Visibility.Collapsed; cur.sign.Visibility = sound ? Visibility.Collapsed : Visibility.Visible; if (sound) cur.horn.Set(v, off); else cur.sign.Text = char.ConvertFromUtf32(glyph); cur.bar.To(off ? 0 : v, alert); Bye(cur, Cfg.I("finder.voltiptime", 1500));
        }
        /// macOS: a small panel low in the middle. iOS: a flat strip at the top.
        void Build(double from, double alertAt)
        {
            bool mac = style == 1; horn.Width = horn.Height = mac ? 24 : 20; horn.HorizontalAlignment = HorizontalAlignment.Center; horn.VerticalAlignment = VerticalAlignment.Center; sign.Foreground = Look.Br(Meter.Plain); bar = new Meter(mac ? 148 : 170, mac ? 4 : 5) { VerticalAlignment = VerticalAlignment.Center }; alert = alertAt; bar.To(from, alertAt);
            bar.Moved += (n, c) => { pct.Text = off ? Lang.T("Muted") : Math.Round(n) + "%"; pct.Foreground = !off && n >= alert ? Look.Br(Loud.Red) : Look.Fg2B; }; var icon = new Grid(); icon.Children.Add(horn); icon.Children.Add(sign); var m = Mon.At(1).Bounds;
            if (mac) { pct.HorizontalAlignment = HorizontalAlignment.Center; Content = UI.Col(icon.M(0, 16, 0, 12), bar, pct.M(0, 8, 0, 12)).With(c => c.Width = 188); ShowAt((m.L + m.R) / 2, m.B - (int)(m.H * 0.16), 0.5, 1); }
            else { icon.Width = 22; pct.FontSize = 12 * Look.FontScale; pct.MinWidth = 36; pct.TextAlignment = TextAlignment.Right; Content = UI.Row(icon.M(14, 11, 10, 11), bar, pct.M(8, 0, 14, 0)); ShowAt((m.L + m.R) / 2, m.T + 60, 0.5, 0); }
        }
        /// Volume (0) or microphone (1), already changed.
        public static void Show(int flow, double v, bool off)
        {
            if (v < 0) return; if (flow == 1) { Level(0xE720, v, off); return; } Level(Audio.Glyph(v, off), v, off, Loud.Warns ? Loud.Alert : 1000, was); was = off ? 0 : v; Log.Try("volume sound", Tick);
        }
        static double was = -1; // the next bar begins where the last one ended, so that also the first step is seen moving
        static DateTime ticked;
        /// A quiet drop of water; a theme may bring its own volume.wav.
        static void Tick() { if (!Cfg.B("finder.audiotip") || Popup.Offscreen) return; if (Themes.Sound("volume") == null) { Water.Play(); return; } if ((DateTime.Now - ticked).TotalMilliseconds < 90) return; ticked = DateTime.Now; Themes.Play("volume"); }
        public static void Volume() { Show(0, Audio.Get(), Audio.Muted()); }
        public static void Brightness(int v) { Level(0xE706, v); }
        static readonly List<Popup> notes = new List<Popup>();
        /// Several at once stand below each other.
        static int NoteTop(int top) { foreach (var q in notes) { RECT r; if (N.GetWindowRect(q.H, out r) && r.B + 8 > top) top = r.B + 8; } return top; }
        public static void Note(int glyph, string text, double seconds = 0) { var p = new Popup { Dismiss = false }; var t = UI.Text(text, 13); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 250; p.Content = UI.Row(UI.Glyph(glyph, 24, Look.AccentInk), t.M(12)).With(r => r.Margin = new Thickness(14)); var m = Mon.At(1).Work; p.ShowAt(m.R - 10, NoteTop(m.T + 10), 1, 0); notes.Add(p); p.Closed += (s, e) => notes.Remove(p); var d = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds > 0 ? seconds : Cfg.D("notify.seconds", 5)) }; d.Tick += (s, e) => { d.Stop(); p.Close(); }; d.Start(); p.MouseLeftButtonUp += (s, e) => p.Close(); }
    }
}
