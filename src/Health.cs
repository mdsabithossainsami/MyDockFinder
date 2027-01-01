// DockFinder looks after itself. Two watch each other: the program notices parts that broke or are missing and builds
// them anew; the small second copy (the guard) notices that the program ended, hangs or swells, and starts it again.
// What happened is kept in data\health.txt, in plain words. Only DockFinder itself is ever ended or restarted.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace DockFinder
{
    public static class Health
    {
        // ---- the diary
        public class Entry { public DateTime At; public string Key, Arg; public string Text { get { string t; return string.Format(Lang.T(Words.TryGetValue(Key, out t) ? t : Key), Arg); } } }
        static readonly Dictionary<string, string> Words = new Dictionary<string, string> {
            { "crash", "It had stopped by itself and was started again ({0})" }, { "ended", "Another program had closed it; it came back" }, { "hang", "It did not answer for {0} seconds and was started again" }, { "memory", "It needed too much memory ({0}) and was started afresh" }, { "handles", "It held too many Windows objects ({0}) and was started afresh" },
            { "careful", "It had stopped several times, so it was started carefully, without glass, live wallpaper and tray icons" }, { "gaveup", "It stopped {0} times in a short while and stays closed now" }, { "part", "A part had failed and was built anew: {0}" }, { "missing", "A part was missing and was put back: {0}" }, { "guard", "The watcher had been closed and was started again" }, { "slow", "The bar did not react for a moment ({0})" }, { "panel", "A panel had not become visible and was put right" }, { "stranger", "A file that is not part of DockFinder lies in its folder: {0}" }, { "errors", "Too many errors in a row; it was started afresh" }, { "knock", "A program asks for a blocked address again and again, about {0} times a second" } };
        static string FileName { get { return Path.Combine(Cfg.Data, "health.txt"); } }
        static readonly object gate = new object();
        public static void Note(string key, string arg = "")
        {
            string t; Log.Write("health: " + string.Format(Words.TryGetValue(key, out t) ? t : key, arg)); lock (gate) try { Directory.CreateDirectory(Cfg.Data); var l = File.Exists(FileName) ? File.ReadAllLines(FileName).ToList() : new List<string>(); l.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "|" + key + "|" + arg.Replace('|', ' ').Replace('\n', ' ').Replace('\r', ' ')); File.WriteAllLines(FileName, l.Skip(Math.Max(0, l.Count - 200))); } catch (Exception e) { Log.Write("health", e); }
        }
        /// Newest first.
        public static List<Entry> Diary()
        {
            var r = new List<Entry>(); lock (gate) try { if (File.Exists(FileName)) foreach (var s in File.ReadAllLines(FileName)) { var p = s.Split(new[] { '|' }, 3); DateTime d; if (p.Length == 3 && DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d)) r.Add(new Entry { At = d, Key = p[1], Arg = p[2] }); } } catch (IOException) { } r.Reverse(); return r;
        }
        public static readonly string[] Stops = { "crash", "ended", "hang", "memory", "handles", "errors" };
        /// How often it had to be started again since then.
        public static int Count(DateTime since, IEnumerable<Entry> l = null) { return (l ?? Diary()).Count(e => e.At >= since && Stops.Contains(e.Key)); }

        // ---- inside the program
        public static bool On { get { return Cfg.B("health.on", true); } }
        /// Started carefully after several crashes: the parts that lean most on Windows and on drivers stay off this time.
        public static bool Safe; public static readonly DateTime Born = DateTime.Now; static string back; static bool told;
        public static void Args(string[] a) { Safe = a.Contains("--safe"); int i = Array.IndexOf(a, "--back"); if (i >= 0 && i + 1 < a.Length) back = a[i + 1]; }

        static readonly Dictionary<string, List<DateTime>> faults = new Dictionary<string, List<DateTime>>(); static readonly Dictionary<string, List<DateTime>> repairs = new Dictionary<string, List<DateTime>>();
        /// Which part of the program an error belongs to.
        public static string PartOf(string what) { if (string.IsNullOrEmpty(what)) return null; var w = what.ToLowerInvariant(); return w.StartsWith("finder") || w == "dhaal" ? "bar" : w.StartsWith("dock") ? "dock" : w == "tray" ? "tray" : w == "unhandled" ? "all" : null; }
        /// Adds a moment to a list and tells how many of them lie within the last seconds.
        static int Hit(Dictionary<string, List<DateTime>> d, string k, DateTime now, double seconds) { List<DateTime> l; if (!d.TryGetValue(k, out l)) d[k] = l = new List<DateTime>(); l.RemoveAll(t => (now - t).TotalSeconds > seconds); l.Add(now); return l.Count; }
        /// Every error that was caught comes by here. Five in a minute in the same part: it is built anew.
        public static bool Fault(string what)
        {
            if (Popup.Offscreen || !On) return false; var part = PartOf(what); if (part == null) return false; lock (faults) { if (Hit(faults, part, DateTime.Now, 60) < (part == "all" ? 20 : 5)) return false; faults[part].Clear(); }
            var app = Application.Current; if (app == null) return false; app.Dispatcher.BeginInvoke(new Action(() => Repair(part, "part"))); return true;
        }
        /// At most three times an hour for each part, so that a repair that does not help does not go on for ever.
        static void Repair(string part, string why)
        {
            lock (faults) if (Hit(repairs, part, DateTime.Now, 3600) > 3) return; if (part == "all") { if (Diary().Count(e => e.Key == "errors" && (DateTime.Now - e.At).TotalHours < 1) >= 3) return; Note("errors"); App.Restart(); return; } Note(why, part == "bar" ? "Finder" : part == "dock" ? "Dock" : "System Icon Tray");
            try { if (part == "bar") FinderBar.Rebuild(); else if (part == "dock") { if (DockWindow.Me != null) DockWindow.Me.Close(); App.Dock(); } else { TrayHost.Stop(); if (Cfg.B("finder.trayhost", true) && !Safe) TrayHost.Start(); } } catch (Exception e) { Log.Write("repair of " + part, e); }
        }

        // ---- does the bar answer? A thread of its own asks every other second; it notes what the main thread was busy with
        static DateTime sent, noted = DateTime.MinValue; static volatile bool open; static System.Threading.Timer ear;
        public static void Listen()
        {
            var d = Dispatcher.CurrentDispatcher; string at = ""; ear = new System.Threading.Timer(o =>
            {
                try
                {
                    if (!open) { open = true; at = ""; sent = DateTime.UtcNow; d.BeginInvoke(DispatcherPriority.Input, new Action(() => { double s = (DateTime.UtcNow - sent).TotalSeconds; open = false; if (s < 3 || s > 600 || Away() > 60 || App.Locked || (DateTime.Now - noted).TotalMinutes < 10) return; noted = DateTime.Now; Note("slow", s.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s" + (at == "" ? "" : ", " + at)); })); }
                    else if (at == "" && (DateTime.UtcNow - sent).TotalSeconds > 1.5) at = Log.Doing;
                }
                catch (Exception) { }
            }, null, 15000, 2000);
        }
        [StructLayout(LayoutKind.Sequential)] struct LAST { public uint cb, time; } [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LAST l);
        /// Seconds since anybody touched the PC. Asleep or left alone, Windows gives programs hardly any time; that is no fault of theirs.
        static double Away() { var l = new LAST { cb = 8 }; return GetLastInputInfo(ref l) ? unchecked((uint)Environment.TickCount - l.time) / 1000.0 : 0; }
        /// Gives memory back that is no longer needed; only while nothing is open that could stutter.
        public static void Tidy() { if (Popup.Open.Any(p => p.IsVisible)) return; System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(2, GCCollectionMode.Forced, true, true); }

        static Process guard; static int n, odd;
        public static void Watched(Process p) { guard = p; }
        /// Once a second; looks at things every ten.
        public static void Tick()
        {
            n++; if (!told && n >= 3) { told = true; if (back != null && Cfg.B("health.tell", true)) Osd.Note(0xE95E, Lang.T(Safe ? "DockFinder had stopped several times. It runs carefully now: glass, live wallpaper and tray icons rest until the next start." : "DockFinder had stopped and has come back by itself.")); }
            if (n == 20) { var s = Safer.Strangers(AppDomain.CurrentDomain.BaseDirectory); if (s.Length > 0) { var t = string.Join(", ", s.Take(4)); if (Cfg.S("state.strangers") != t) { Cfg.Set("state.strangers", t, false); Note("stranger", t); if (!Popup.Quiet) Osd.Note(0xE7BA, string.Format(Lang.T("DockFinder's folder holds a file that is not part of it: {0}. If you did not put it there, delete it."), t)); } } }
            if (App.Tag != "") Try(); if (!App.Locked && !Popup.Offscreen && (n == 25 || n % 900 == 0 && Away() > 5)) Tidy(); if (!On || App.Locked || Popup.Offscreen || n % 10 != 7) return;
            if (guard != null && Gone(guard)) { guard = null; Note("guard"); Shell.StartGuard(); }
            if (!App.Gamed) { bool bar = Cfg.B("dockfinder.myfinder", true) && !FinderBar.Sound(), dock = Cfg.B("dockfinder.mydock", true) && (DockWindow.Me == null || !N.IsWindow(DockWindow.Me.H)); odd = bar || dock ? odd + 1 : 0; if (odd >= 2) { odd = 0; if (bar) Repair("bar", "missing"); if (dock) Repair("dock", "missing"); } }
            Knock();
        }
        /// Only in a test copy (DF_TEST is set): breaks something on purpose, to see that it is noticed.
        static void Try()
        {
            if (n == Cfg.I("debug.hang", -1)) System.Threading.Thread.Sleep(600000); if (n == Cfg.I("debug.crash", -1)) new System.Threading.Thread(() => { throw new InvalidOperationException("test"); }).Start(); if (n == Cfg.I("debug.fault", -1)) for (int i = 0; i < 6; i++) Log.Try("finder tick", () => { throw new InvalidOperationException("test"); }); if (n == Cfg.I("debug.lost", -1)) foreach (var b in FinderBar.Bars.ToList()) b.Close();
            if (n == 8 && Cfg.B("debug.press")) SelfTest.Clicks(); var o = Cfg.S("debug.open"); if (o != "" && n == 6) foreach (var b in FinderBar.Bars.Take(1)) { var i = b.AllItems().FirstOrDefault(x => (string)x.Tag == o); if (i != null) SelfTest.Press(i); }
        }
        static bool Gone(Process p) { try { return p.HasExited; } catch { return false; } }

        // ---- a program that runs against the shield without a pause costs a whole processor core
        public const int Loud = 25; static DateTime heard = DateTime.MinValue, warned = DateTime.MinValue; public static double Rate;
        /// Blocked requests per second over the last minute and a half; 0 while there is not enough to tell.
        public static double Speed(IList<double> past, double every) { return past.Count < 20 ? 0 : past.Skip(Math.Max(0, past.Count - 60)).Average() / Math.Max(1, every); }
        static void Knock()
        {
            Rate = Shield.Now == Shield.State.On ? Speed(Shield.Past, Cfg.I("finder.dhaal_every", 2)) : 0; if (Rate < Loud) { heard = DateTime.MinValue; return; } if (heard == DateTime.MinValue) { heard = DateTime.Now; return; }
            if ((DateTime.Now - heard).TotalMinutes < 3 || warned.Date == DateTime.Today || Cfg.S("state.knock") == DateTime.Today.ToString("yyyy-MM-dd") || Popup.Quiet) return; warned = DateTime.Now; Cfg.Set("state.knock", DateTime.Today.ToString("yyyy-MM-dd"), false); Note("knock", Rate.ToString("0")); if (Cfg.B("health.tell", true)) Osd.Note(0xEA18, string.Format(Lang.T("A program asks for a blocked address again and again, about {0} times a second"), Rate.ToString("0")) + ". " + Lang.T("That slows the PC down. More about it: click the shield."));
        }

        // ---- the second copy
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr p, int kind); [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr p, uint code); [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
        public const uint Hung = 0xDF000001, Swollen = 0xDF000002;
        /// A game or a presentation is on the screen: nothing is started anew then.
        static bool Occupied() { int s; return SHQueryUserNotificationState(out s) == 0 && s >= 2 && s <= 4; }
        /// What is too much, or null. Ordinary are 90 to 350 MB, 1400 handles and 400 drawing objects; Windows itself stops a program at 10000 of those.
        public static string TooMuch(long mb, int handles, int gdi, int user, out string key) { key = null; int lim = Math.Max(App.Tag != "" ? 1 : 500, Cfg.I("health.mem_mb", 1200)); if (mb > lim) { key = "memory"; return mb + " MB"; } if (handles > 15000 || gdi > 7000 || user > 7000) { key = "handles"; return Math.Max(handles, Math.Max(gdi, user)).ToString(); } return null; }
        /// Waits until the program ends; ends it when it hangs, asks it to begin afresh when it swells. Returns why it went, or null.
        public static string Stand(Process p, IntPtr handle, string host)
        {
            string why = null; double silent = 0; int big = 0, round = 0; int step = Math.Max(500, Cfg.I("debug.guard_ms", 5000)); double limit = Cfg.D("health.hang_s", 40); var clock = Stopwatch.StartNew(); DateTime from = DateTime.Now, read = from;
            while (!p.WaitForExit(step))
            {
                double past = clock.Elapsed.TotalSeconds; clock.Restart(); if ((DateTime.Now - read).TotalSeconds > 60) { read = DateTime.Now; Cfg.Load(); } if (!On) { silent = 0; continue; } if (past > step / 1000.0 + 20) { silent = 0; continue; } // the PC slept
                var w = N.FindWindow(null, host); if (w == IntPtr.Zero || N.Pid(w) != (uint)p.Id) { silent = 0; continue; } IntPtr r; bool answers = N.SendMessageTimeout(w, 0, IntPtr.Zero, IntPtr.Zero, 2, 4000, out r) != IntPtr.Zero; silent = answers || Away() > 60 && !Popup.Quiet ? 0 : silent + past;
                if (silent >= limit) { why = silent.ToString("0"); Note("hang", why); TerminateProcess(handle, Hung); p.WaitForExit(5000); return "hang"; }
                if (!answers || ++round % Math.Max(1, 60000 / step) != 0 && step >= 5000 || (DateTime.Now - from).TotalSeconds < 60 && step >= 5000) continue; p.Refresh(); string key; var much = TooMuch(p.PrivateMemorySize64 >> 20, p.HandleCount, GetGuiResources(handle, 0), GetGuiResources(handle, 1), out key); big = much == null ? 0 : big + 1;
                if (big < 3 || Occupied()) continue; big = 0; if (Diary().Count(e => e.Key == key && (DateTime.Now - e.At).TotalHours < 24) >= 3) continue; /* starting afresh does not help */ Note(key, much); N.PostMessage(w, N.RegisterWindowMessage("DockFinderCommand" + App.Tag), new IntPtr(Array.IndexOf(App.Commands, "restart")), IntPtr.Zero); if (!p.WaitForExit(20000)) { TerminateProcess(handle, Swollen); p.WaitForExit(5000); } return key;
            }
            return null;
        }
        /// How it comes back, by how often it stopped in the last ten minutes: 0 as always, 1 carefully, 2 not at all.
        public static int Way(int stops) { return stops >= 5 ? 2 : stops >= 3 ? 1 : 0; }
    }
}
