// Stage Manager, hot corners, shortcuts, rounded screen corners, video wallpaper, layout backups, import.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    /// One app on stage; the other apps wait as live miniatures at the side of the screen.
    public static class Stage
    {
        static Glass g; static readonly List<Thumb> thumbs = new List<Thumb>(); static readonly HashSet<IntPtr> put = new HashSet<IntPtr>(); static DispatcherTimer t; static bool shown; static string sig; static readonly List<string> recent = new List<string>(); static RECT area; static bool on; static IntPtr lastFront;
        static bool Skip(AppWin w) { return Popup.Quiet && !w.Title.StartsWith("DockFinder test") || Cfg.List("stagemanager.blacklist").Contains(w.Exe); }
        public static bool Quiet(IntPtr h) { return on && put.Contains(h); }
        public static void Apply()
        {
            bool want = Cfg.B("stagemanager.enable"); if (want == on) { sig = null; if (on) IconsOff(Cfg.B("stagemanager.hideicons")); return; } on = want; IconsOff(on); hushed.Clear();
            if (on) { Tracker.FrontChanged += Front; Tracker.Changed += Later; t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; t.Tick += (s, e) => Log.Try("stage", Tick); t.Start(); Front(); }
            else { Tracker.FrontChanged -= Front; Tracker.Changed -= Later; t.Stop(); Clear(); foreach (var h in put.ToList()) if (N.IsIconic(h)) N.ShowWindowAsync(h, 4); put.Clear(); }
        }
        /// On exit: bring back the windows this feature minimised.
        public static void Off() { if (!on) return; on = false; IconsOff(false); Tracker.FrontChanged -= Front; Tracker.Changed -= Later; t.Stop(); Clear(); foreach (var h in put) if (N.IsIconic(h)) N.ShowWindowAsync(h, 4); put.Clear(); }
        static void Later() { sig = null; }
        static void Front() { Focus(Tracker.Front); if (Tracker.Front != null && !Tracker.DesktopFront) Sound(Tracker.Front); }
        static readonly HashSet<string> hushed = new HashSet<string>();
        /// Optional: an app that goes to the side pauses its video or music, and goes on when it is back on stage.
        static async void Sound(AppWin f)
        {
            if (!Cfg.B("stagemanager.pausemedia") || Media.Manager == null) return; try { foreach (var s in Media.Manager.GetSessions()) { var id = (s.SourceAppUserModelId ?? "").ToLowerInvariant(); Func<AppWin, bool> mine = w => id != "" && (w.Aumid != null && w.Aumid.ToLowerInvariant() == id || w.Exe != "" && (id.EndsWith(w.Exe) || id == Path.GetFileNameWithoutExtension(w.Exe))); if (!Tracker.Wins.Any(mine)) continue; bool play = s.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; if (mine(f)) { if (hushed.Remove(id) && !play) await s.TryPlayAsync(); } else if (play && Tracker.Wins.Where(mine).All(w => !Skip(w)) && await s.TryPauseAsync()) hushed.Add(id); } } catch (Exception e) { Log.Write("stage media", e); }
        }
        static void IconsOff(bool off) { if (off) { if (!Cfg.B("stagemanager.hideicons") || Cfg.B("state.icons_hidden") || !Shell.DesktopIcons || Popup.Offscreen) return; Cfg.Set("state.icons_hidden", true, false); Cfg.Flush(); Shell.DesktopIcons = false; } else if (Cfg.B("state.icons_hidden")) { Shell.DesktopIcons = true; Cfg.Set("state.icons_hidden", false, false); } }
        public static void Focus(AppWin f)
        {
            if (f == null) { if (Tracker.DesktopFront && Cfg.B("stagemanager.desktophidewindows")) foreach (var w in Tracker.Wins.Where(w => !w.Min && !Skip(w))) { put.Add(w.H); N.ShowWindowAsync(w.H, 7); } sig = null; return; }
            if (N.IsIconic(f.H)) return; recent.Remove(f.Key); recent.Insert(0, f.Key); put.Remove(f.H); if (Skip(f)) return; var here = Mon.OfWindow(f.H).Handle; /* what is on another screen stays there */ foreach (var w in Tracker.Wins.Where(w => w.Key != f.Key && !N.IsIconic(w.H) && !Skip(w) && Mon.OfWindow(w.H).Handle == here)) { put.Add(w.H); N.ShowWindowAsync(w.H, 7); } sig = null;
        }
        static void Tick()
        {
            var m = Mon.At(Cfg.I("normal.multiscreen", 1)); var f = Tracker.Front; bool rightSide = Cfg.I("stagemanager.listpos") == 1; double s = m.Scale; int n = Cfg.I("stagemanager.count", 5), ts = (int)(Cfg.D("stagemanager.windowssize", 126) * s), gap = (int)(Cfg.D("stagemanager.space", 35) * s);
            var groups = Tracker.Wins.Where(w => (f == null || w.Key != f.Key) && !Skip(w) && w.Last.W > 40 && (w.Min || w.Screen == null || w.Screen.Handle == m.Handle)).GroupBy(w => w.Key).OrderBy(q => { int i = recent.IndexOf(q.Key); return i < 0 ? 999 : i; }).Take(n).ToList(); int tw = (int)(ts * 1.45), wide = tw + (int)(28 * s), tall = groups.Count * (ts + gap); area = new RECT(rightSide ? m.Bounds.R - wide : m.Bounds.L, m.Bounds.T + (m.Bounds.H - tall) / 2, rightSide ? m.Bounds.R : m.Bounds.L + wide, m.Bounds.T + (m.Bounds.H + tall) / 2);
            int mode = Cfg.I("stagemanager.listshowmode"); var c = N.Cursor(); bool edge = m.Bounds.Contains(c) && (rightSide ? c.X >= m.Bounds.R - 2 : c.X <= m.Bounds.L + 1); bool cover = f != null && !N.IsIconic(f.H) && N.Frame(f.H).Intersects(area); if (f != null && f.H != lastFront && !N.IsIconic(f.H)) { lastFront = f.H; Front(); } bool vis = groups.Count > 0 && !Launchpad.IsOpen && !Tracker.Filled(m) && (mode == 1 || !(cover || mode == 2) || edge || shown && area.Contains(c));
            if (!vis) { if (shown) Clear(); return; } var k = string.Join(",", groups.SelectMany(q => q).Select(w => w.H.ToString())) + ts + gap + rightSide; if (shown && k == sig) return; Clear(); sig = k; shown = true; g = new Glass(area, false); var cv = new Canvas(); g.Src.RootVisual = cv; int y = 0;
            foreach (var q in groups)
            {
                var wins = q.ToList(); int i = 0; foreach (var w in wins.Take(3).Reverse()) { var th = new Thumb(g.H, w.H); if (!th.Ok) continue; double z = Math.Min((double)tw / Math.Max(1, th.Size.W), (double)ts / Math.Max(1, th.Size.H)) * (wins.Count > 1 ? 0.9 : 1); int ww = (int)(th.Size.W * z), hh = (int)(th.Size.H * z), x = (int)(14 * s) + (tw - ww) / 2 + i * (int)(7 * s), yy = y + (ts - hh) / 2 + i * (int)(7 * s); th.Set(new RECT(x, yy, x + ww, yy + hh)); thumbs.Add(th); i++; }
                var first = wins[0]; var hit = new Border { Width = wide / s, Height = (ts + gap) / s, Background = Look.Br(Color.FromArgb(1, 0, 0, 0)), ToolTip = Cfg.B("stagemanager.showwindowtitle", true) ? first.Title : null }; Canvas.SetTop(hit, y / s); hit.MouseLeftButtonUp += (o, e) => { foreach (var w in wins.Skip(1).Take(3)) { put.Remove(w.H); N.ShowWindowAsync(w.H, 4); } put.Remove(first.H); Tracker.Activate(first.H); }; cv.Children.Add(hit);
                var ic = new Image { Source = Icons.App(first.Aumid != null && first.Aumid.Contains("!") ? first.Aumid : first.Path), Width = 34, Height = 34, IsHitTestVisible = false }; Canvas.SetLeft(ic, 8); Canvas.SetTop(ic, (y + ts) / s - 6); cv.Children.Add(ic); y += ts + gap;
            }
            g.Show(area);
        }
        static void Clear() { foreach (var x in thumbs) x.Dispose(); thumbs.Clear(); if (g != null) g.Dispose(); g = null; shown = false; }
    }

    public static class HotCorners
    {
        public static readonly string[] Actions = { "Do nothing", "Show all windows", "Open Launchpad", "Put display to sleep", "Open Start Menu", "Show Desktop", "Notification Center", "Lock Screen", "Windows widget" }; public static readonly string[] Keys = { "topleft", "topright", "bottomleft", "bottomright" }; static DispatcherTimer t; static int inside; static bool fired;
        public static void Start() { t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; POINT last = new POINT(); t.Tick += (s, e) => { var c = N.Cursor(); if (c.X == last.X && c.Y == last.Y && inside == 0) return; last = c; if (!Keys.Any(k => Cfg.I("hotcorner." + k) > 0)) return; var m = Mon.OfPoint(c); var b = m.Bounds; bool l = c.X <= b.L + 1, r = c.X >= b.R - 2, u = c.Y <= b.T + 1, d = c.Y >= b.B - 2; int k2 = u && l ? 0 : u && r ? 1 : d && l ? 2 : d && r ? 3 : -1; if (k2 < 0) { inside = 0; fired = false; return; } if (fired || (N.GetAsyncKeyState(1) & 0x8000) != 0 || Tracker.FullScreen(m)) return; if (++inside < 4) return; fired = true; Log.Try("hot corner", () => Do(Cfg.I("hotcorner." + Keys[k2]))); }; t.Start(); }
        public static void Do(int a) { switch (a) { case 1: N.Keys(0x5B, 9); break; case 2: Launchpad.Toggle(); break; case 3: IntPtr r; N.SendMessageTimeout(new IntPtr(0xffff), 0x112, new IntPtr(0xF170), new IntPtr(2), 2, 200, out r); break; case 4: N.Keys(0x5B); break; case 5: N.Keys(0x5B, 0x44); break; case 6: N.Keys(0x5B, 0x4E); break; case 7: N.LockWorkStation(); break; case 8: N.Keys(0x5B, 0x57); break; } }
    }

    public static class Hot
    {
        public class Def { public string Key, Name, Default; public Action Do; public Def(string k, string n, string d, Action a) { Key = k; Name = n; Default = d; Do = a; } }
        static Action Vol(int d, int flow) { return () => Loud.Go(d, d == 0, flow); }
        public static readonly List<Def> All = new List<Def> { new Def("pad", "Show Launchpad shortcut", "", Launchpad.Toggle), new Def("dock", "Show Dock shortcut", "", () => { if (DockWindow.Me != null) DockWindow.Me.ShowToggle(); }), new Def("search", "Search", "", Spotlight.Toggle), new Def("shot", "Screenshot", "Ctrl+Alt+S", () => Snap.Go()), new Def("stage", "Stage Manager Hotkeys", "", () => Cfg.Set("stagemanager.enable", !Cfg.B("stagemanager.enable"))), new Def("taskbar", "Show or hide the taskbar hot keys", "", () => Cfg.Set("normal.hidealltaskbar", !Shell.TaskbarHidden)), new Def("border", "Reserve space on or off", "", () => Cfg.Set("normal.windowsborder", !Cfg.B("normal.windowsborder", true))), new Def("volup", "Volume up shortcut", "", Vol(4, 0)), new Def("voldown", "Volume down shortcut", "", Vol(-4, 0)), new Def("volmute", "Volume mute shortcut", "", Vol(0, 0)), new Def("micup", "Microphone volume up shortcut", "", Vol(4, 1)), new Def("micdown", "Microphone volume down shortcut", "", Vol(-4, 1)), new Def("micmute", "Microphone mute shortcut", "", Vol(0, 1)), new Def("briup", "Brightness up shortcut", "", () => Bri(5)), new Def("bridown", "Brightness down shortcut", "", () => Bri(-5)) };
        static void Bri(int d) { int b = Bright.Get(); if (b < 0) return; b = Math.Max(1, Math.Min(100, b + d)); Bright.Set(b); Osd.Brightness(b); } static IntPtr h; public static readonly HashSet<string> Failed = new HashSet<string>();
        public static void Register(IntPtr hwnd) { h = hwnd; Loud.Keys(h); Failed.Clear(); for (int i = 0; i < All.Count; i++) { N.UnregisterHotKey(h, 100 + i); uint m, v; if (Parse(Cfg.S("hotkey." + All[i].Key, All[i].Default), out m, out v) && !N.RegisterHotKey(h, 100 + i, m, v)) Failed.Add(All[i].Key); } N.UnregisterHotKey(h, 190); if (Cfg.B("shot.prtsc") && !N.RegisterHotKey(h, 190, 0, 0x2C)) Failed.Add("prtsc"); }
        public static void Pressed(int id) { if (Loud.Pressed(id)) return; if (id == 190) Log.Try("hotkey", () => Snap.Go()); if (id >= 100 && id < 100 + All.Count) Log.Try("hotkey", All[id - 100].Do); }
        static bool Parse(string s, out uint m, out uint v) { m = 0; v = 0; if (string.IsNullOrWhiteSpace(s)) return false; foreach (var p in s.Split('+').Select(x => x.Trim())) { if (p == "Ctrl") m |= 2; else if (p == "Alt") m |= 1; else if (p == "Shift") m |= 4; else if (p == "Win") m |= 8; else { Key k; if (!Enum.TryParse(p, out k)) return false; v = (uint)KeyInterop.VirtualKeyFromKey(k); } } return v != 0 && (m != 0 || v >= 0x70 && v <= 0x87 || v >= 0xA6); }
        public static string Describe(KeyEventArgs e) { var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return null; var m = Keyboard.Modifiers; string s = ""; if ((m & ModifierKeys.Control) != 0) s += "Ctrl+"; if ((m & ModifierKeys.Alt) != 0) s += "Alt+"; if ((m & ModifierKeys.Shift) != 0) s += "Shift+"; if ((m & ModifierKeys.Windows) != 0) s += "Win+"; return s + k; }
    }

    /// Black quarter-circles in the screen corners.
    public class ScreenRound : Window
    {
        static readonly List<ScreenRound> all = new List<ScreenRound>();
        public static void Apply() { foreach (var w in all) w.Close(); all.Clear(); if (!Cfg.B("screenround.enable")) return; int no = 0; foreach (var m in Mon.All()) if (Cfg.B("screenround.on" + ++no, true)) for (int i = 0; i < 4; i++) { var w = new ScreenRound(i, m, Cfg.D("screenround.size", 12)); w.Show(); all.Add(w); } }
        readonly Mon m; readonly int c; readonly double r;
        ScreenRound(int corner, Mon mon, double rad) { m = mon; c = corner; r = rad; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Width = Height = rad; Left = Top = -9000; IsHitTestVisible = false; Content = new System.Windows.Shapes.Path { Fill = Look.Br(Look.Pick("screenround.color", Colors.Black)), Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, rad, rad)), new EllipseGeometry(new Point(corner % 2 == 0 ? rad : 0, corner < 2 ? rad : 0), rad, rad)) }; }
        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); var h = new WindowInteropHelper(this).Handle; N.AddEx(h, N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT); int z = (int)Math.Ceiling(r * m.Scale); N.SetWindowPos(h, N.TOPMOST, c % 2 == 0 ? m.Bounds.L : m.Bounds.R - z, c < 2 ? m.Bounds.T : m.Bounds.B - z, z, z, N.SWP_NOACTIVATE); }
    }

    /// A video file played behind the desktop icons.
    public static class LiveWall
    {
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr c, IntPtr p); [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint k, byte a, uint f); static DispatcherTimer t;
        class One { public Window W; public MediaElement M; public Mon Mon; public bool Paused; } static readonly List<One> all = new List<One>();
        public static void Apply()
        {
            if (t != null) t.Stop(); foreach (var o in all) o.W.Close(); all.Clear(); var f = Cfg.S("wallpaper.video"); if (f == "" || !File.Exists(f)) return; var prog = N.FindWindow("Progman", null); IntPtr r; N.SendMessageTimeout(prog, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out r); IntPtr host = IntPtr.Zero, view = N.FindWindowEx(prog, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero) host = prog; else N.EnumWindows((h, l) => { if (N.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) host = N.FindWindowEx(IntPtr.Zero, h, "WorkerW", null); return true; }, IntPtr.Zero); if (host == IntPtr.Zero) { Log.Write("no wallpaper host"); return; } RECT pr; N.GetWindowRect(host, out pr);
            foreach (var m in Cfg.I("wallpaper.screens") == 1 ? Mon.All() : new List<Mon> { Mon.At(1) })
            {
                var o = new One { Mon = m }; bool first = all.Count == 0; var fit = Cfg.I("wallpaper.fit") == 1 ? Stretch.Uniform : Stretch.UniformToFill; FrameworkElement body; if (new[] { ".png", ".jpg", ".jpeg", ".bmp" }.Contains(Path.GetExtension(f).ToLowerInvariant())) body = new Image { Source = Full(f), Stretch = fit };
                else { var me = o.M = new MediaElement { Source = new Uri(f), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, IsMuted = !first || Cfg.B("wallpaper.mute", true), Stretch = fit }; double sp = Math.Max(0.1, Cfg.D("wallpaper.speed", 100) / 100); me.MediaOpened += (s, e) => { if (sp != 1) me.SpeedRatio = sp; }; me.MediaEnded += (s, e) => { me.Position = TimeSpan.FromMilliseconds(1); me.Play(); }; me.MediaFailed += (s, e) => Log.Write("video wallpaper", e.ErrorException); body = me; }
                var w = o.W = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.Black, Content = body, Left = -9000, Top = -9000, Width = 100, Height = 100 }; w.Show(); var hw = new WindowInteropHelper(w).Handle; N.SetWindowLongPtr(hw, N.GWL_STYLE, new IntPtr(0x50000000)); N.AddEx(hw, N.WS_EX_TOOLWINDOW | 0x80000); SetLayeredWindowAttributes(hw, 0, 255, 2); SetParent(hw, host); N.SetWindowPos(hw, view != IntPtr.Zero ? view : IntPtr.Zero, m.Bounds.L - pr.L, m.Bounds.T - pr.T, m.Bounds.W, m.Bounds.H, N.SWP_NOACTIVATE | N.SWP_SHOW); if (o.M != null) o.M.Play(); all.Add(o);
            }
            if (all.All(o => o.M == null)) return; t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (s, e) => { foreach (var o in all) { bool p = Tracker.FullScreen(o.Mon) || Tracker.Wins.Any(q => !q.Min && q.Screen != null && q.Screen.Handle == o.Mon.Handle && N.IsZoomed(q.H)); if (p == o.Paused || o.M == null) continue; o.Paused = p; if (p) o.M.Pause(); else o.M.Play(); } }; t.Start();
        }
        static System.Windows.Media.Imaging.BitmapImage Full(string f) { var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.UriSource = new Uri(f); b.EndInit(); b.Freeze(); return b; }
    }

    public static class Backup
    {
        public static string Dir { get { return Path.Combine(Cfg.Data, "backup"); } }
        static readonly string[] files = { "config.ini", "ico.ini", "launchpad.ini" };
        public static string Create() { Cfg.Flush(); var d = Path.Combine(Dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")); Directory.CreateDirectory(d); foreach (var f in files) { var s = Path.Combine(Cfg.Data, f); if (File.Exists(s)) File.Copy(s, Path.Combine(d, f), true); } return d; }
        public static List<string> All() { return Directory.Exists(Dir) ? Directory.GetDirectories(Dir).OrderByDescending(x => x).ToList() : new List<string>(); }
        public static void Restore(string d) { var state = Cfg.Raw.Sec("state"); foreach (var f in files) { var s = Path.Combine(d, f); if (File.Exists(s)) File.Copy(s, Path.Combine(Cfg.Data, f), true); } var ini = Ini.Load(Cfg.FileName); ini.Sections.RemoveAll(x => x.Name == "state"); if (state != null) ini.Sections.Add(state); Cfg.Replace(ini); App.Restart(); }

        /// Takes only settings, pictures, sounds and translations from a MyDockFinder folder. No program file is copied or run.
        public static string Import(string dir)
        {
            if (!File.Exists(Path.Combine(dir, "config.ini"))) { var sub = Directory.GetDirectories(dir).FirstOrDefault(d => File.Exists(Path.Combine(d, "config.ini"))); if (sub == null) return Lang.T("The configuration file was not found."); dir = sub; } Create(); int n = 0; var old = Ini.Load(Path.Combine(dir, "config.ini"));
            foreach (var s in old.Sections.Where(s => new[] { "normal", "DWMThumbnail", "minimize", "finder", "font", "themes", "findermonitor", "Powerset", "MsgTips", "stagemanager", "finderlogo" }.Contains(s.Name, StringComparer.OrdinalIgnoreCase))) foreach (var i in s.Items) { if (i.Key == "edgedistance" || i.Key == "displaymode" || i.Key == "logopath" || i.Key == "multiscreen" || i.Key == "dockskin" || i.Value == "") continue; Cfg.Set(s.Name + "." + i.Key, i.Value, false); n++; }
            var ico = Path.Combine(dir, "ico.ini"); if (File.Exists(ico)) { var l = DockItem.Load(ico); if (l.Count > 0) DockItem.Save(DockWindow.IcoFile, l); }
            foreach (var top in new[] { "themes", "lang" }) { var src = Path.Combine(dir, top); if (!Directory.Exists(src)) continue; foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories)) { var e = Path.GetExtension(f).ToLowerInvariant(); if (e != ".png" && e != ".ini" && e != ".wav") continue; if (new FileInfo(f).Length > 8 << 20) continue; var to = Path.Combine(Cfg.Root, top, f.Substring(src.Length + 1)); if (File.Exists(to)) continue; Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to); n++; } } Cfg.Flush(); return n + " " + Lang.T("items imported");
        }
    }

    public static class Startup
    {
        const string K = @"Software\Microsoft\Windows\CurrentVersion\Run"; static string Exe { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }
        /// 0 off, 1 registry value, 2 scheduled task
        public static int Mode { get { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(K)) if (k != null && k.GetValue("DockFinder") != null) return 1; return Cfg.I("state.task") == 1 ? 2 : 0; } }
        const string Allowed = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; static string Value { get { return "\"" + Exe + "\""; } }
        /// Switched off in the Task Manager: Windows then skips the entry although it is there.
        public static bool Blocked { get { if (Mode != 1) return false; using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Allowed)) { var b = k == null ? null : k.GetValue("DockFinder") as byte[]; return b != null && b.Length > 0 && (b[0] & 1) == 1; } } }
        static bool Task(string a) { try { using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("schtasks.exe", a) { CreateNoWindow = true, UseShellExecute = false })) return p.WaitForExit(8000) && p.ExitCode == 0; } catch { return false; } }
        /// Returns the way that was really set: Windows does not let everybody make a task, and then the list is used.
        public static int Set(int m)
        {
            if (m == 2 && !Task("/create /f /tn DockFinder /sc onlogon /it /tr \"\\\"" + Exe + "\\\"\"")) { m = 1; Osd.Note(0xE946, Lang.T("Windows did not allow a scheduled task, so the start-up list is used.")); } if (m != 2 && Cfg.I("state.task") == 1) Task("/delete /f /tn DockFinder"); Cfg.Set("state.task", m == 2 ? 1 : 0, false);
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(K)) { if (m == 1) k.SetValue("DockFinder", Value); else k.DeleteValue("DockFinder", false); } if (m == 1) using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Allowed, true)) if (k != null) k.DeleteValue("DockFinder", false); return m;
        }
        /// The folder was moved: the entry follows.
        public static void Follow() { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(K, true)) { var v = k == null ? null : k.GetValue("DockFinder") as string; if (v != null && v != Value && !File.Exists(v.Trim('"'))) k.SetValue("DockFinder", Value); } }
    }
}
