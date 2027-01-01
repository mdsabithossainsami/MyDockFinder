// Tracks open application windows (no code is injected into other programs) and controls them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace DockFinder
{
    public class AppWin
    {
        public IntPtr H; public uint Pid; public string Path, Aumid, Title; public RECT Last; public bool Min; public Mon Screen; internal int Asked;
        /// stable identity of the application: packaged id, else exe path
        public string Key { get { return (Aumid != null && Aumid.Contains("!") ? Aumid : Path ?? "").ToLowerInvariant(); } }
        public string Exe { get { return Path == null ? "" : System.IO.Path.GetFileName(Path).ToLowerInvariant(); } }
        public string AppName { get { return Tracker.NameOf(this); } }
    }

    public static class Tracker
    {
        public static List<AppWin> Wins = new List<AppWin>();
        public static AppWin Front;                       // last active window that is not ours
        public static bool DesktopFront;                  // the desktop itself is active
        public static event Action Changed, FrontChanged;
        public static event Action<AppWin> Minimizing;
        public static event Action<IntPtr> Flash;
        static readonly uint me = (uint)Process.GetCurrentProcess().Id;
        static readonly List<IntPtr> hooks = new List<IntPtr>(); static N.WinEventProc proc; static DispatcherTimer soon, slow;
        static readonly Dictionary<IntPtr, AppWin> known = new Dictionary<IntPtr, AppWin>();
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();

        public static void Start()
        {
            proc = OnEvent;
            foreach (var r in new[] { new[] { N.EV_FOREGROUND, N.EV_FOREGROUND }, new[] { N.EV_MINSTART, N.EV_MINEND }, new[] { N.EV_DESTROY, N.EV_HIDE }, new[] { N.EV_NAME, N.EV_NAME }, new[] { N.EV_CLOAK, N.EV_UNCLOAK } })
                hooks.Add(N.SetWinEventHook(r[0], r[1], IntPtr.Zero, proc, 0, 0, 2)); // out of context, skip own process
            soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; soon.Tick += (s, e) => { soon.Stop(); Scan(); };
            slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; slow.Tick += (s, e) => Scan(); slow.Start(); Scan();
        }
        public static void Stop() { foreach (var h in hooks) N.UnhookWinEvent(h); hooks.Clear(); }
        public static void RaiseFlash(IntPtr h) { if (Flash != null) Flash(h); }

        static void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint th, uint time)
        {
            if (h == IntPtr.Zero || obj != 0) return;
            if (ev == N.EV_MINSTART) { AppWin w; if (known.TryGetValue(h, out w) && Minimizing != null) Log.Try("minimize", () => Minimizing(w)); }
            // buttons, tooltips and helper windows come and go all the time; only windows of programs are worth a look
            AppWin k; bool mine = known.TryGetValue(h, out k) && k.Title != null; if (ev == N.EV_NAME && mine) { k.Title = N.Text(h); return; }
            if (!mine && ev != N.EV_FOREGROUND && !(N.GetWindow(h, 4) == IntPtr.Zero && IsApp(h))) return;
            if (ev == N.EV_FOREGROUND) UpdateFront(h);
            if (!soon.IsEnabled) soon.Start();
        }
        /// Our own windows that behave like a program's window (the preferences): they are in the Dock and on the taskbar.
        public static readonly HashSet<IntPtr> Own = new HashSet<IntPtr>(); public static bool Ours(IntPtr h) { return Own.Contains(h); }
        /// The preferences while they are in front. Front stays the program the user worked with, because the menus of the bar belong to it.
        public static AppWin OwnFront { get { if (Own.Count == 0) return null; var h = N.GetForegroundWindow(); return Own.Contains(h) ? Wins.FirstOrDefault(w => w.H == h) : null; } }
        public static void Add(IntPtr h) { Own.Add(h); if (!Popup.Offscreen) Scan(); }
        public static void Drop(IntPtr h) { if (Own.Remove(h) && !Popup.Offscreen && proc != null) Scan(); }
        static void UpdateFront(IntPtr h)
        {
            if (N.Pid(h) == me) return; var c = N.Class(h);
            bool desk = c == "Progman" || c == "WorkerW"; AppWin w = null; if (!desk && !known.TryGetValue(h, out w)) { if (IsApp(h)) { w = Make(h); known[h] = w; } else return; }
            if (w == Front && desk == DesktopFront) return; Front = w; DesktopFront = desk; if (FrontChanged != null) FrontChanged();
        }

        static bool IsApp(IntPtr h)
        {
            if (!N.IsWindowVisible(h)) return false; long ex = N.GetWindowLongPtr(h, N.GWL_EXSTYLE).ToInt64();
            if ((ex & N.WS_EX_TOOLWINDOW) != 0 || ((ex & N.WS_EX_NOACTIVATE) != 0 && (ex & N.WS_EX_APPWINDOW) == 0)) return false;
            if (N.GetWindow(h, 4) != IntPtr.Zero && (ex & N.WS_EX_APPWINDOW) == 0) return false;
            if (N.Cloaked(h)) return false; var c = N.Class(h);
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow") return false;
            return N.Text(h).Length > 0;
        }
        static AppWin Make(IntPtr h)
        {
            var w = new AppWin { H = h, Pid = N.Pid(h) }; w.Path = N.ProcessPath(w.Pid);
            if (w.Exe == "applicationframehost.exe")
                N.EnumChildWindows(h, (c, l) => { uint p = N.Pid(c); if (p != w.Pid) { w.Pid = p; w.Path = N.ProcessPath(p); return false; } return true; }, IntPtr.Zero);
            w.Aumid = N.WindowAumid(h); if (w.Aumid == null || !w.Aumid.Contains("!")) w.Aumid = N.ProcessAumid(w.Pid) ?? w.Aumid;
            return w;
        }
        static bool scanned;
        /// Optional: a window that has just opened goes to the middle of its screen, size unchanged.
        static void Center(AppWin w)
        {
            if (Popup.Quiet && !w.Title.StartsWith("DockFinder test")) return; RECT r; if (N.IsIconic(w.H) || N.IsZoomed(w.H) || !N.GetWindowRect(w.H, out r)) return; var a = Mon.OfWindow(w.H).Work; if (r.W >= a.W || r.H >= a.H) return;
            N.SetWindowPos(w.H, IntPtr.Zero, a.L + (a.W - r.W) / 2, a.T + (a.H - r.H) / 2, 0, 0, N.SWP_NOSIZE | N.SWP_NOACTIVATE | 4);
        }
        public static void Scan()
        {
            var list = new List<AppWin>(); bool diff = false; var fresh = new List<AppWin>();
            N.EnumWindows((h, l) =>
            {
                if (!IsApp(h) || N.Pid(h) == me && !Own.Contains(h)) return true; AppWin w;
                if (!known.TryGetValue(h, out w)) { w = Make(h); known[h] = w; diff = true; fresh.Add(w); }
                // a Store app shows its frame before the program inside is there: ask a few times who it really is
                if (w.Asked < 20 && (w.Path == null || w.Exe == "applicationframehost.exe")) { w.Asked++; var q = Make(h); if (q.Path != null && q.Path != w.Path) { w.Pid = q.Pid; w.Path = q.Path; w.Aumid = q.Aumid; diff = true; } }
                if (w.Path == null) return true;
                w.Title = N.Text(h);
                bool m = N.IsIconic(h); if (m != w.Min) { w.Min = m; diff = true; }
                if (!m) { w.Last = N.Frame(h); w.Screen = Mon.OfWindow(h); }
                list.Add(w); return true;
            }, IntPtr.Zero);
            if (scanned && Cfg.B("normal.centernew")) foreach (var w in fresh.Where(list.Contains)) Log.Try("center", () => Center(w)); scanned = true;
            // keep a stable order: first seen first
            var order = Wins.Where(list.Contains).Concat(list.Where(x => !Wins.Contains(x))).ToList();
            if (order.Count != Wins.Count) diff = true; ZOrder = list; Wins = order;
            foreach (var k in known.Keys.Where(k => !N.IsWindow(k)).ToList()) known.Remove(k);
            if (Front != null && !list.Contains(Front)) { Front = null; diff = true; UpdateFront(N.GetForegroundWindow()); if (FrontChanged != null) FrontChanged(); }
            UpdateFront(N.GetForegroundWindow()); // Windows does not always tell us, for instance when we switched ourselves
            if (diff && Changed != null) Changed();
        }
        public static List<AppWin> ZOrder = new List<AppWin>();

        public static string NameOf(AppWin w)
        {
            string n; if (names.TryGetValue(w.Key, out n)) return n;
            if (w.Aumid != null && w.Aumid.Contains("!")) n = AppList.NameOf(w.Aumid);
            if (n == null && w.Exe == "explorer.exe") n = Lang.T("Explorer");
            if (n == null) try { var v = FileVersionInfo.GetVersionInfo(w.Path); n = v.FileDescription; if (string.IsNullOrWhiteSpace(n)) n = v.ProductName; } catch { }
            if (string.IsNullOrWhiteSpace(n)) n = System.IO.Path.GetFileNameWithoutExtension(w.Path ?? w.Title); if (AppList.Known || w.Aumid == null || !w.Aumid.Contains("!")) names[w.Key] = n; /* until the list of apps is read, the name of a Store app is a guess */ return n;
        }

        // ---- control
        public static void Activate(IntPtr h)
        {
            if (N.IsIconic(h)) N.ShowWindow(h, 9);
            // A synthetic key press gives this process the right to change the foreground window.
            N.keybd_event(0xFC, 0, 0, UIntPtr.Zero); N.keybd_event(0xFC, 0, 2, UIntPtr.Zero); N.SetForegroundWindow(h); if (!soon.IsEnabled) soon.Start();
        }
        public static void Minimize(IntPtr h) { N.ShowWindowAsync(h, 6); }
        public static void Close(IntPtr h) { N.PostMessage(h, 0x112, new IntPtr(0xF060), IntPtr.Zero); }
        public static void ToggleMax(IntPtr h) { N.ShowWindowAsync(h, N.IsZoomed(h) ? 9 : 3); }
        /// Is a window covering a whole monitor (game, video)?
        public static bool FullScreen(Mon m)
        {
            if (Popup.Quiet) return false; var h = N.GetForegroundWindow(); var c = N.Class(h); if (h == IntPtr.Zero || c == "Progman" || c == "WorkerW" || N.Pid(h) == me || c == "XamlExplorerHostIslandWindow") return false;
            RECT r; N.GetWindowRect(h, out r); return r.L <= m.Bounds.L && r.T <= m.Bounds.T && r.R >= m.Bounds.R && r.B >= m.Bounds.B && (N.GetWindowLongPtr(h, N.GWL_STYLE).ToInt64() & 0xC00000) == 0 && !Snipping(h);
        }

        static readonly Dictionary<IntPtr, DateTime[]> filled = new Dictionary<IntPtr, DateTime[]>(); public static readonly double[] Waits = { 0, 1, 2, 3, 5, 10, 15, 30, 60 };
        /// As above, and for a while after it: how long bar and Dock stay away once full screen is left can be chosen.
        public static bool Filled(Mon m) { DateTime[] t; if (!filled.TryGetValue(m.Handle, out t)) filled[m.Handle] = t = new DateTime[2]; return Lasts(FullScreen(m), DateTime.UtcNow, t, Cfg.D("normal.fullback")); }
        /// t: since when it was full, and when it was seen full last. What filled the screen for a moment only is not waited for.
        public static bool Lasts(bool full, DateTime now, DateTime[] t, double wait) { if (full) { if ((now - t[1]).TotalSeconds > 6) t[0] = now; t[1] = now; return true; } double since = (now - t[1]).TotalSeconds; return (t[1] - t[0]).TotalSeconds > 1.5 && since >= 0 && since < wait; }
        static readonly string[] snipping = { "snippingtool.exe", "screenclippinghost.exe", "sharex.exe", "lightshot.exe", "greenshot.exe" }; static IntPtr askedH; static bool askedSnip;
        /// The sheet a screenshot tool lays over the screen is no full-screen app: the bar stays, so that it can be photographed.
        static bool Snipping(IntPtr h) { if (h == askedH) return askedSnip; askedH = h; var p = N.ProcessPath(N.Pid(h)); return askedSnip = p != null && snipping.Contains(System.IO.Path.GetFileName(p).ToLowerInvariant()); }

        // ---- launching
        public static void Launch(string target, string args = null, bool admin = false)
        {
            if (string.IsNullOrEmpty(target)) return;
            try
            {
                if (target.Contains("!") && !target.Contains("\\")) { if (string.IsNullOrEmpty(args)) { uint pid; ((N.IAppActivation)new N.AppActivation()).ActivateApplication(target, "", 0, out pid); } else Process.Start("explorer.exe", "shell:AppsFolder\\" + target); return; }
                var si = new ProcessStartInfo(target, args ?? "") { UseShellExecute = true };
                try { if (System.IO.Path.IsPathRooted(target) && File.Exists(target)) si.WorkingDirectory = System.IO.Path.GetDirectoryName(target); } catch { }
                if (admin) si.Verb = "runas"; Process.Start(si);
            }
            catch (System.ComponentModel.Win32Exception ex) { if (ex.NativeErrorCode != 1223) Log.Write("launch " + target, ex); }
            catch (Exception ex) { Log.Write("launch " + target, ex); }
        }
    }

    /// Every installed app, as the Start menu knows it (shell:AppsFolder).
    public static class AppList
    {
        public class App { public string Name, Id; }
        /// The id of the first app of a Store package, such as Name_abc!App.
        public static string IdOf(string family) { var a = All().FirstOrDefault(x => x.Id.StartsWith(family + "!", StringComparison.OrdinalIgnoreCase)); return a == null ? null : a.Id; }
        public static bool Known { get { return all != null; } }
        static List<App> all; static readonly object gate = new object();
        public static List<App> All(bool refresh = false)
        {
            lock (gate)
            {
                if (all != null && !refresh) return all; var l = new List<App>();
                try
                {
                    dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic f = sh.NameSpace("shell:AppsFolder");
                    foreach (dynamic i in f.Items()) l.Add(new App { Name = (string)i.Name, Id = (string)i.Path });
                }
                catch (Exception ex) { Log.Write("apps", ex); }
                return all = l.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }
        public static App Find(string name) { var l = all; return l == null || string.IsNullOrEmpty(name) ? null : l.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase)); }
        public static string NameOf(string aumid) { if (all == null) return null; var a = all.FirstOrDefault(x => string.Equals(x.Id, aumid, StringComparison.OrdinalIgnoreCase)); return a == null ? null : a.Name; }
        public static void Launch(App a) { if (a.Id.Contains("!")) Tracker.Launch(a.Id); else Process.Start("explorer.exe", "\"shell:AppsFolder\\" + a.Id + "\""); }
    }

    /// Changes made to Windows itself; everything here is undone on exit, and by the guard process after a crash.
    public static class Shell
    {
        public static bool TaskbarHidden; static DispatcherTimer keep; static int quick;
        static IEnumerable<IntPtr> Bars()
        {
            // The tray host creates its own window with the same class, so keep only Explorer's.
            IntPtr h = IntPtr.Zero; while ((h = N.FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero) if (IsExplorer(h)) yield return h;
            h = IntPtr.Zero; while ((h = N.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) if (IsExplorer(h)) yield return h;
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, KeyValuePair<uint, bool>> whose = new System.Collections.Concurrent.ConcurrentDictionary<IntPtr, KeyValuePair<uint, bool>>();
        static bool IsExplorer(IntPtr h) { uint pid = N.Pid(h); KeyValuePair<uint, bool> k; if (whose.TryGetValue(h, out k) && k.Key == pid) return k.Value; var p = N.ProcessPath(pid); bool yes = p != null && p.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase); if (p != null) whose[h] = new KeyValuePair<uint, bool>(pid, yes); return yes; }
        public static IntPtr RealTray { get { return Bars().FirstOrDefault(); } }

        static void AutoHide(bool on)
        {
            var d = new N.APPBARDATA { cb = Marshal.SizeOf(typeof(N.APPBARDATA)), hwnd = RealTray, l = new IntPtr(on ? 1 : 2) }; TrayHost.AppBar(10, ref d);
        }
        static bool IsAutoHide() { var d = new N.APPBARDATA { cb = Marshal.SizeOf(typeof(N.APPBARDATA)) }; return ((int)TrayHost.AppBar(4, ref d) & 1) != 0; }
        public static void HideTaskbar(bool hide)
        {
            if (hide)
            {
                if (!TaskbarHidden) { Cfg.Set("state.taskbar_autohide", IsAutoHide(), false); Cfg.Set("state.taskbar_hidden", true, false); Cfg.Flush(); if (!IsAutoHide()) AutoHide(true); }
                TaskbarHidden = true; Apply(); if (keep == null) { keep = new DispatcherTimer(); keep.Tick += (s, e) => { if (TaskbarHidden) Apply(); if (--quick == 0) keep.Interval = TimeSpan.FromMilliseconds(250); }; }
                quick = 75; keep.Interval = TimeSpan.FromMilliseconds(40); keep.Start(); /* Windows shows it once more just after the switch: look often at first */
            }
            else { if (keep != null) keep.Stop(); TaskbarHidden = false; Restore(); }
            Room();
        }
        /// Windows gives the taskbar's strip free (or takes it back) a moment later: only then can the Dock take its place at the edge.
        static void Room()
        {
            if (DockWindow.Me == null) return; int n = 0; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += (s, e) => { if (++n >= 3) t.Stop(); if (DockWindow.Me != null) Log.Try("dock place", DockWindow.Me.Relayout); }; t.Start();
        }
        static void Apply() { bool all = Cfg.B("normal.taskbarall", true); var dock = all ? IntPtr.Zero : Mon.At(Cfg.I("normal.multiscreen", 1)).Handle; foreach (var b in Bars()) { bool hide = all || N.MonitorFromWindow(b, 2) == dock; if (N.IsWindowVisible(b) == hide) N.ShowWindowAsync(b, hide ? 0 : 8); } }
        static void Restore()
        {
            foreach (var b in Bars()) N.ShowWindowAsync(b, 8);
            if (Cfg.B("state.taskbar_hidden")) { if (!Cfg.B("state.taskbar_autohide")) AutoHide(false); Cfg.Set("state.taskbar_hidden", false, false); }
        }
        static IntPtr DeskView() { var v = N.FindWindowEx(N.FindWindow("Progman", null), IntPtr.Zero, "SHELLDLL_DefView", null); if (v == IntPtr.Zero) N.EnumWindows((h, l) => { if (N.Class(h) != "WorkerW") return true; v = N.FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null); return v == IntPtr.Zero; }, IntPtr.Zero); return v; }
        /// Same switch as Explorer own View > Show desktop icons.
        public static bool DesktopIcons { get { var v = DeskView(); return v != IntPtr.Zero && N.IsWindowVisible(N.FindWindowEx(v, IntPtr.Zero, "SysListView32", null)); } set { var v = DeskView(); if (v != IntPtr.Zero && value != DesktopIcons) N.PostMessage(v, 0x111, new IntPtr(0x7402), IntPtr.Zero); } }
        public static bool MinAnim { get { var a = new N.ANIMATIONINFO { cb = 8 }; N.SystemParametersInfo(0x48, 8, ref a, 0); return a.min != 0; } set { var a = new N.ANIMATIONINFO { cb = 8, min = value ? 1 : 0 }; N.SystemParametersInfo(0x49, 8, ref a, 0); } }
        /// Windows' own minimise animation is switched off while ours plays instead.
        public static void OwnMinimize(bool on)
        {
            if (on) { if (!Cfg.B("state.anim_off") && MinAnim) { Cfg.Set("state.anim_off", true, false); Cfg.Flush(); MinAnim = false; } }
            else if (Cfg.B("state.anim_off")) { MinAnim = true; Cfg.Set("state.anim_off", false, false); }
        }
        public static void UndoAll() { Log.Try("taskbar", () => { if (Cfg.B("state.taskbar_hidden")) HideTaskbar(false); }); Log.Try("animation", () => OwnMinimize(false)); Log.Try("desktop icons", () => { if (Cfg.B("state.icons_hidden")) { DesktopIcons = true; Cfg.Set("state.icons_hidden", false, false); } }); Cfg.Flush(); }

        /// Second copy of this exe that only waits for the main one and undoes the above if it died.
        public static void StartGuard() { Health.Watched(Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true })); }
        public static void Guard(int pid)
        {
            uint code = 0; string why = null; try { Cfg.Load(); var p = Process.GetProcessById(pid); var h = p.Handle; why = Health.Stand(p, h, App.HostName); GetExitCodeProcess(h, out code); } catch (Exception e) { if (!(e is ArgumentException)) Log.Write("guard", e); }
            // ended properly and nothing left to give back, or already running again (a restart): then hands off
            System.Threading.Thread.Sleep(300); if (App.Running) return; Cfg.Load(); if (code == 0 && !Cfg.B("state.taskbar_hidden") && !Cfg.B("state.anim_off") && !Cfg.B("state.icons_hidden")) return; UndoAll();
            // after a crash it comes back, like a service would; not when the user ended it, and not again and again
            if (code < 0x80000000 || !Cfg.B("normal.keepalive", true)) return; if (why == null) { why = code == 0xFFFFFFFF ? "ended" : "crash"; Health.Note(why, code.ToString("X8")); }
            int stops = Health.Count(DateTime.Now.AddMinutes(-10)), way = Health.Way(stops); if (way == 2) { Health.Note("gaveup", stops.ToString()); return; } if (way == 1) Health.Note("careful"); System.Threading.Thread.Sleep(Math.Min(4000, 500 * stops)); if (App.Running) return;
            Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--back " + why + (way == 1 ? " --safe" : "")) { UseShellExecute = false });
        }
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
    }

    /// Reserves a strip of the screen, as the taskbar does.
    public class AppBar
    {
        /// Explorer forgets every reserved strip when it is started again; the bars then have to ask anew.
        static int era; public static void Lost() { era++; }
        readonly IntPtr h; int since = -1; bool on { get { return since == era; } set { since = value ? era : -1; } } readonly uint msg = N.RegisterWindowMessage("DockFinderAppBar");
        public AppBar(IntPtr hwnd) { h = hwnd; }
        /// edge: 0 left 1 top 2 right 3 bottom. Returns the rectangle Windows granted.
        public RECT Set(uint edge, RECT want)
        {
            var d = new N.APPBARDATA { cb = Marshal.SizeOf(typeof(N.APPBARDATA)), hwnd = h, msg = msg, edge = edge, rc = want };
            if (!on) { TrayHost.AppBar(0, ref d); on = true; }
            int w = want.W, hh = want.H; TrayHost.AppBar(2, ref d);
            if (edge == 0) d.rc.R = d.rc.L + w; if (edge == 1) d.rc.B = d.rc.T + hh; if (edge == 2) d.rc.L = d.rc.R - w; if (edge == 3) d.rc.T = d.rc.B - hh;
            TrayHost.AppBar(3, ref d); return d.rc;
        }
        public void Remove() { if (!on) return; var d = new N.APPBARDATA { cb = Marshal.SizeOf(typeof(N.APPBARDATA)), hwnd = h }; TrayHost.AppBar(1, ref d); on = false; }
    }
}
