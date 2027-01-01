// Start-up, shut-down and the wiring between settings and features.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
[assembly: AssemblyTitle("DockFinder")]
[assembly: AssemblyProduct("DockFinder")]
[assembly: AssemblyVersion("27.1.1.0")]
[assembly: AssemblyFileVersion("27.1.1.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]

namespace DockFinder
{
    public class App : Application
    {
        /// A test copy (environment variable DF_TEST) runs beside the real one without answering for it.
        public static readonly string Tag = Environment.GetEnvironmentVariable("DF_TEST") ?? ""; public static readonly string HostName = "DockFinderHost" + Tag;
        public const string Version = "27.1.1"; static HwndSource host; static Mutex mutex; static bool ending; static uint shellMsg, cmdMsg, trayMsg; static IntPtr trayWas;
        /// Another copy of the program is at work (after a restart, for instance).
        public static bool Running { get { Mutex m; try { if (!Mutex.TryOpenExisting("Local\\DockFinder.Single" + Tag, out m)) return false; m.Dispose(); return true; } catch (UnauthorizedAccessException) { return true; } catch { return false; } } }
        /// The PC is locked or asleep: nothing on the screen can be looked at.
        public static volatile bool Locked;
        public static readonly string[] Commands = { "quit", "settings", "launchpad", "search", "stage", "control", "restart", "dock", "test", "shot" };

        [STAThread]
        public static int Main(string[] a)
        {
            Safer.Lock(); Log.Main = Environment.CurrentManagedThreadId;
            if (a.Length > 1 && a[0] == "--guard") { int pid; if (int.TryParse(a[1], out pid)) Shell.Guard(pid); return 0; }
            if (a.Length > 1 && a[0] == "--selftest") return SelfTest.Run(a[1], a.Length > 2 ? a[2] : ""); cmdMsg = N.RegisterWindowMessage("DockFinderCommand" + Tag);
            if (a.Length > 1 && a[0] == "--cmd") { int i = Array.IndexOf(Commands, a[1]); var w = N.FindWindow(null, HostName); if (i < 0 || w == IntPtr.Zero) return 1; N.AllowSetForegroundWindow((int)N.Pid(w)); N.PostMessage(w, cmdMsg, new IntPtr(i), IntPtr.Zero); return 0; }
            if (a.Length > 1 && a[0] == "--after") { int pid; if (int.TryParse(a[1], out pid)) try { Process.GetProcessById(pid).WaitForExit(8000); } catch { } }
            bool first; mutex = new Mutex(true, "Local\\DockFinder.Single" + Tag, out first); if (!first) { var w = N.FindWindow(null, HostName); if (w != IntPtr.Zero) N.PostMessage(w, cmdMsg, new IntPtr(1), IntPtr.Zero); return 0; }
            Cfg.Load(); Health.Args(a); Look.Draw(); try { System.Runtime.ProfileOptimization.SetProfileRoot(Cfg.Data); System.Runtime.ProfileOptimization.StartProfile("start.jit"); } catch { } /* the next starts are compiled on several cores */ Shell.UndoAll(); // anything a crashed run left behind
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log.Write("unhandled", e.Exception); e.Handled = true; Health.Fault("unhandled"); }; AppDomain.CurrentDomain.UnhandledException += (s, e) => { Log.Write("fatal", e.ExceptionObject as Exception); TerminateProcess(GetCurrentProcess(), 0xE0434352); /* the error is written down; the guard starts it again at once, instead of a frozen Dock while Windows collects its report */ }; TaskScheduler.UnobservedTaskException += (s, e) => { Log.Write("task", e.Exception); e.SetObserved(); };
            app.Startup += (s, e) => Begin(); app.SessionEnding += (s, e) => { End(); /* another program can still call the sign-out off; then the Dock and the bar come back */ var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(25) }; t.Tick += (o, a2) => { t.Stop(); Restart(); }; t.Start(); }; return app.Run();
        }

        static void Begin()
        {
            Lang.Load(Cfg.S("normal.language", "English")); Look.Update(); Shell.StartGuard(); Sys.CheckTrash();
            var p = new HwndSourceParameters(HostName) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)N.WS_EX_TOOLWINDOW, Width = 1, Height = 1 }; host = new HwndSource(p); host.AddHook(Hook); shellMsg = N.RegisterWindowMessage("SHELLHOOK"); N.RegisterShellHookWindow(host.Handle); trayMsg = N.RegisterWindowMessage("TaskbarCreated"); trayWas = Shell.RealTray; Log.Try("session", () => Microsoft.Win32.SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) Locked = true; if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) Locked = false; });
            Log.Try("tracker", Tracker.Start); if (Cfg.B("finder.trayhost", true) && !Health.Safe) Log.Try("tray", TrayHost.Start); if (!Cfg.B("state.two_lines")) { Cfg.Set("state.two_lines", 1, false); Cfg.Set("finder.net_style", 0, false); } /* upload above download, once */ Log.Try("finder", FinderBar.Rebuild); Log.Try("dock", Dock); if (Cfg.B("normal.hidealltaskbar")) Log.Try("taskbar", () => Shell.HideTaskbar(true)); OwnMin();
            Log.Try("extras", () => { HotCorners.Start(); Hot.Register(host.Handle); ScreenRound.Apply(); if (!Health.Safe) LiveWall.Apply(); Stage.Apply(); Media.Start(); Launchpad.Preload(); }); Log.Try("bluetooth notices", BtWatch.Apply); if (Tag == "") Log.Try("start with Windows", DockFinder.Startup.Follow); Cfg.Changed += OnCfg;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int n = 0; bool sampling = false; t.Tick += async (s, e) => { n++; Drives.Tick(); Shield.Tick(); InUse.Tick(); Lyrics.Tick(); PowerOff.Tick(); Usage.Save(); Log.Try("app time", AppTime.Tick); NetApps.Tick(); DiskApps.Tick(); Health.Tick(); if (n % 10 == 3) { Loud.Again(); Ram.Tick(); Pins.Tick(); } if (n % 2 == 0) { var _ = Media.Poll(); } if (n % 5 == 0) { Sys.PowerTick(); Look.Update(); Look.GlassTick(); Game(); } else if (Gamed) Game(); if (n % 60 == 5) { var _ = Weather.Update(); } if (sampling) return; sampling = true; try { await Task.Run(() => Sys.Sample((DateTime.Now - Sys.DiskSeen).TotalSeconds < 5, true)); } finally { sampling = false; } }; t.Start(); Look.Changed += () => { if (DockWindow.Me != null) DockWindow.Me.View.Wake(); };
            Look.GlassTick(); Health.Listen(); if (Cfg.FirstRun) Welcome();
        }
        static void OwnMin() { bool own = Cfg.B("minimize.enabled", true) && Cfg.S("minimize.effect", "genie") != "none" && DockWindow.Me != null; Shell.OwnMinimize(own); }
        public static void Dock() { Look.Draw(); bool on = Cfg.B("dockfinder.mydock", true) && !Gamed; if (on && DockWindow.Me == null) new DockWindow().Show(); if (!on && DockWindow.Me != null) DockWindow.Me.Close(); }
        /// Bar and Dock are closed while a game fills the screen.
        public static bool Gamed; static void Game() { bool f = Cfg.B("normal.gameautoclose") && Tracker.Filled(Mon.At(1)); if (f && !Gamed) { Gamed = true; if (DockWindow.Me != null) DockWindow.Me.Close(); foreach (var b in FinderBar.Bars.ToList()) b.Close(); } else if (!f && Gamed) { Gamed = false; Dock(); FinderBar.Rebuild(); } }

        static DispatcherTimer later; static readonly HashSet<string> dirty = new HashSet<string>();
        /// Sliders fire continuously, so rebuild work is batched.
        static void OnCfg(string key) { dirty.Add(key); if (later == null) { later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; later.Tick += (s, e) => { later.Stop(); var k = dirty.ToList(); dirty.Clear(); Log.Try("apply", () => Apply(k)); }; } later.Stop(); later.Start(); }
        static void Apply(List<string> keys)
        {
            Func<string, bool> any = p => keys.Any(k => k.StartsWith(p, StringComparison.OrdinalIgnoreCase)); if (keys.Contains("normal.language")) { Lang.Load(Cfg.S("normal.language", "English")); SettingsWindow.Refresh(); } if (keys.Contains("dockfinder.mydock")) Dock(); if (keys.Contains("normal.hidealltaskbar") || keys.Contains("normal.taskbarall") && Shell.TaskbarHidden) Shell.HideTaskbar(Cfg.B("normal.hidealltaskbar")); if (keys.Contains("finder.trayhost")) { if (Cfg.B("finder.trayhost", true)) TrayHost.Start(); else TrayHost.Stop(); }
            if (keys.Contains("themes.dockicons") || keys.Contains("normal.iconmask")) Icons.Clear(); if (any("visual.gear") && DockWindow.Me != null) DockWindow.Me.View.ReloadIcons(); if (any("normal.") || any("themes.") || any("calendar.") || any("clock.") || any("minimize.") || any("font.")) if (DockWindow.Me != null) { DockWindow.Me.Relayout(); if (any("themes.") || any("calendar.") || keys.Contains("normal.iconmask")) DockWindow.Me.View.ReloadIcons(); DockWindow.Me.View.Rebuild(false); } if (any("themes.") || any("font.")) Look.Raise();
            if (keys.Contains("normal.windowsborder")) foreach (var b in FinderBar.Bars.ToList()) b.Dock2(); if (keys.Contains("normal.uiscale") || keys.Contains("normal.blurvalue") || keys.Contains("normal.accentcustom")) Look.Raise(); if (any("finder") || any("barzone.") || any("barapps.") || any("visual.mark") || any("systray") || keys.Contains("dockfinder.myfinder") || keys.Contains("normal.language")) { FinderBar.Rebuild(); if (DockWindow.Me != null && DockWindow.Me.Vert) DockWindow.Me.Relayout(); } if (any("visual.render")) Look.Draw(); if (any("minimize.") || keys.Contains("dockfinder.mydock")) OwnMin(); if (any("hotkey.")) Hot.Register(host.Handle); if (keys.Contains("finder.mediatype")) Loud.Keys(host.Handle); if (any("screenround.")) ScreenRound.Apply(); if (any("wallpaper.")) LiveWall.Apply(); if (any("stagemanager.")) Stage.Apply(); if (keys.Contains("normal.btnotice")) Log.Try("bluetooth notices", BtWatch.Apply);
        }

        /// Explorer was started again: its taskbar is new, so the reserved strips and the hidden taskbar are asked for once more.
        static void NewTaskbar() { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) }; t.Tick += (s, e) => { t.Stop(); var r = Shell.RealTray; if (r == IntPtr.Zero || r == trayWas || ending) return; trayWas = r; Log.Write("the taskbar was started anew"); AppBar.Lost(); if (Shell.TaskbarHidden) Log.Try("taskbar", () => Shell.HideTaskbar(true)); foreach (var b in FinderBar.Bars.ToList()) Log.Try("finder", b.Dock2); if (DockWindow.Me != null) Log.Try("dock", DockWindow.Me.Relayout); }; t.Start(); }
        static DispatcherTimer disp;
        static IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == cmdMsg) { Log.Try("command", () => Command((int)w)); done = true; } else if (m == shellMsg) { if ((int)w == 0x8006) Tracker.RaiseFlash(l); } else if (m == trayMsg) NewTaskbar(); else if (m == 0x312) Hot.Pressed((int)w); else if (m == 0x1A) Look.Update();
            else if (m == 0x7E) { if (disp == null) { disp = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; disp.Tick += (s, e) => { disp.Stop(); Log.Try("display change", () => { if (DockWindow.Me != null) DockWindow.Me.Relayout(); FinderBar.Rebuild(); ScreenRound.Apply(); LiveWall.Apply(); }); }; } disp.Stop(); disp.Start(); }
            else if (m == 0x219 && ((int)w == 0x8000 || (int)w == 0x8004) && Cfg.B("normal.usbdevicenotice", true) && l != IntPtr.Zero && Marshal.ReadInt32(l, 4) == 2) { int mask = Marshal.ReadInt32(l, 12), d = 0; while (d < 26 && (mask >> d & 1) == 0) d++; bool on = (int)w == 0x8000; Osd.Note(0xE88E, (char)('A' + d) + ":  " + Lang.T(on ? "Device Connected" : "Volume ejected.")); }
            return IntPtr.Zero;
        }
        static void Command(int i) { switch (i) { case 0: Quit(); break; case 1: SettingsWindow.Open(); break; case 2: Launchpad.Toggle(); break; case 3: Spotlight.Toggle(); break; case 4: Cfg.Set("stagemanager.enable", !Cfg.B("stagemanager.enable")); break; case 5: var b = Mon.At(1); ControlCenter.Open(b.Bounds.R - 8, b.Work.T + 4, "fin.cc"); break; case 6: Restart(); break; case 7: if (DockWindow.Me != null) DockWindow.Me.ShowToggle(); break; case 8: SelfTest.Live(); break; case 9: Snap.Go(); break; } }

        static void Welcome()
        {
            var p = new Popup { Dismiss = false, Focusing = true }; var langs = Lang.Available(); int cur = Math.Max(0, langs.IndexOf(Cfg.S("normal.language", "English"))); System.Windows.Controls.Border lb = null; lb = UI.Button(langs[cur] + "  ▾", () => { var q = lb.PointToScreen(new Point(0, lb.ActualHeight)); Menu.Pop(langs.Select(x => new MI(x, () => { Cfg.Set("normal.language", x); Lang.Load(x); p.Close(); Welcome(); }) { Check = x == langs[cur] }).ToList(), (int)q.X, (int)q.Y); });
            Func<string, string, bool, UIElement> R = (t, k, d) => UI.Split(UI.Text(Lang.T(t), 13), new Toggle(Cfg.B(k, d), b => Cfg.Set(k, b))).M(0, 5, 0, 5); var col = UI.Col(new System.Windows.Controls.Image { Source = Art.Get("dockfinder"), Width = 84, Height = 84 }, UI.Text(Lang.T("Welcome to DockFinder"), 18, null, FontWeights.Bold).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 6, 0, 14); }), UI.Split(UI.Text(Lang.T("Display language"), 13), lb).M(0, 5, 0, 5), R("Enable myDock", "dockfinder.mydock", true), R("Enable myFinder", "dockfinder.myfinder", true), R("Hide the Windows taskbar", "normal.hidealltaskbar", false), UI.Split(UI.Text(Lang.T("Start with Windows"), 13), new Toggle(DockFinder.Startup.Mode > 0, b => DockFinder.Startup.Set(b ? 1 : 0))).M(0, 5, 0, 5), UI.Split(UI.Text(Lang.T("Import from a MyDockFinder folder"), 13), UI.Button(Lang.T("Import"), () => SettingsWindow.PickFolder(d => { Backup.Import(d); Restart(); }))).M(0, 5, 0, 14), UI.Button(Lang.T("Start"), () => { p.Close(); Cfg.Set("state.welcomed", 1, false); }, true)); col.Width = 340; col.Margin = new Thickness(24, 18, 24, 20); p.Content = col; var m = Mon.At(1).Bounds; p.ShowAt((m.L + m.R) / 2, (m.T + m.B) / 2, 0.5, 0.5);
        }

        static void End() { if (ending) return; ending = true; Log.Try("end", () => { Stage.Off(); BtWatch.Stop(); TrayHost.Stop(); foreach (var b in FinderBar.Bars.ToList()) b.Close(); if (DockWindow.Me != null) DockWindow.Me.Close(); Tracker.Stop(); Usage.Save(true); AppTime.Save(true); NetApps.Save(); DiskApps.Save(); }); Shell.UndoAll(); Cfg.Flush(); }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr p, uint code); [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        /// Everything is put back by End. Should Windows then keep the program from ending (a driver, a sound device), it does not wait for ever.
        public static void Quit() { End(); new System.Threading.Thread(() => { System.Threading.Thread.Sleep(4000); TerminateProcess(GetCurrentProcess(), 0); }) { IsBackground = true }.Start(); Current.Shutdown(); }
        public static new void Restart() { var exe = Assembly.GetExecutingAssembly().Location; End(); mutex.ReleaseMutex(); mutex.Dispose(); Process.Start(new ProcessStartInfo(exe, "--after " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); Current.Shutdown(); }
    }
}
