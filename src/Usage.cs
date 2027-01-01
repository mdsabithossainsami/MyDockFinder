// How much was read, written, sent and received today, and the memory panel.
// Disk numbers are Windows' own counters for each drive; Wi-Fi numbers are Windows' own statistics. Only sums are kept.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Networking.Connectivity;

namespace DockFinder
{
    /// Sums for one day out of counters that start again at every boot.
    public class DayCount
    {
        public string Day = "", Since = ""; public long In, Out, LastIn, LastOut, Boot; bool live;
        public void Take(DateTime now, DateTime boot, long i, long o)
        {
            long b = boot.Ticks / TimeSpan.TicksPerMinute; bool first = Day == "", same = Boot != 0 && Math.Abs(b - Boot) <= 3 && i >= LastIn && o >= LastOut, turned = Day != now.ToString("yyyy-MM-dd");
            if (turned) { Day = now.ToString("yyyy-MM-dd"); In = Out = 0; Since = ""; }
            if (same && (live || !turned)) { In += i - LastIn; Out += o - LastOut; }
            else if (!same && (boot.Date == now.Date || live)) { In += i; Out += o; } // live: the drive was unplugged and is back, its counter began at zero
            else if (first || turned) Since = Clk.T(now); // switched on before today and not watched since: today's part is not known
            live = true; Boot = b; LastIn = i; LastOut = o;
        }
        public override string ToString() { return string.Join(";", Day, In, Out, LastIn, LastOut, Boot, Since); }
        public static DayCount Parse(string s) { var d = new DayCount(); var p = (s ?? "").Split(new[] { ';' }, 7); long[] n = new long[5]; if (p.Length < 6) return d; for (int k = 0; k < 5; k++) if (!long.TryParse(p[k + 1], out n[k])) return d; d.Day = p[0]; d.In = n[0]; d.Out = n[1]; d.LastIn = n[2]; d.LastOut = n[3]; d.Boot = n[4]; d.Since = p.Length > 6 ? p[6] : ""; return d; }
    }

    public static class Usage
    {
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public static DateTime Boot { get { return DateTime.Now.AddMilliseconds(-(double)GetTickCount64()); } }
        static string FileName { get { return Path.Combine(Cfg.Data, "usage.ini"); } }
        static Ini ini; static readonly Dictionary<string, DayCount> days = new Dictionary<string, DayCount>(); static DateTime saved = DateTime.Now; static readonly object gate = new object();
        static string Safe(string k) { return k.Replace('=', '_').Replace('[', '_').Replace(']', '_'); }
        public static DayCount Of(string key) { lock (gate) { key = Safe(key); DayCount d; if (days.TryGetValue(key, out d)) return d; if (ini == null) { ini = new Ini(); Log.Try("usage", () => { if (File.Exists(FileName)) ini = Ini.Load(FileName); }); } return days[key] = DayCount.Parse(ini.Get("disk", key)); } }
        /// Written once a minute and at the end; nothing else depends on it.
        public static void Save(bool now = false) { lock (gate) { if (ini == null || days.Count == 0 || !now && (DateTime.Now - saved).TotalSeconds < 60) return; saved = DateTime.Now; foreach (var d in days) ini.Set("disk", d.Key, d.Value.ToString()); Log.Try("usage save", () => ini.Save(FileName)); } }
        public static string Size(double b) { return b < 1048576 ? (b / 1024).ToString("0") + " KB" : b < 1073741824 ? (b / 1048576).ToString(b < 104857600 ? "0.0" : "0") + " MB" : b < 1099511627776 ? (b / 1073741824).ToString(b < 107374182400 ? "0.0" : "0") + " GB" : (b / 1099511627776).ToString("0.0") + " TB"; }

        public class Net { public string Name; public bool On, Wifi; public long Down, Up; }
        /// Today's traffic of every network this PC used, as Windows itself has counted it.
        public static async Task<List<Net>> Networks()
        {
            if (Cfg.B("debug.demo")) return new List<Net> { new Net { Name = "Home Wi-Fi", On = true, Wifi = true, Down = 1843L << 20, Up = 212L << 20 } };
            var l = new List<Net>(); var from = new DateTimeOffset(DateTime.Today); var any = new NetworkUsageStates { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };
            foreach (var p in NetworkInformation.GetConnectionProfiles()) try { var u = await p.GetNetworkUsageAsync(from, DateTimeOffset.Now, DataUsageGranularity.Total, any); var n = new Net { Name = p.ProfileName, Wifi = p.IsWlanConnectionProfile, On = p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None, Down = u.Sum(x => (long)x.BytesReceived), Up = u.Sum(x => (long)x.BytesSent) }; if (n.Down + n.Up > 0 || n.On && n.Wifi) l.Add(n); } catch (Exception e) { Log.Write("network use: " + e.Message); }
            return l.OrderByDescending(n => n.On).ThenByDescending(n => n.Down + n.Up).ToList();
        }
        static UIElement Pair(string a, string b, double size = 12) { return UI.Row(UI.Text("↑", size, Look.Br(Color.FromRgb(48, 209, 88)), FontWeights.Bold), UI.Text(b, size, null, FontWeights.SemiBold).M(3, 0, 10), UI.Text("↓", size, Look.Br(Color.FromRgb(10, 132, 255)), FontWeights.Bold), UI.Text(a, size, null, FontWeights.SemiBold).M(3)); }
        /// "Today on this network" for the Wi-Fi and the speed panel. wifi = only the wireless ones.
        public static FrameworkElement Today(Popup p, bool wifi)
        {
            var box = new StackPanel(); var card = UI.Card(box, 9); bool busy = false; Action<List<Net>> show = l =>
            {
                if (wifi) l = l.Where(n => n.Wifi).ToList(); box.Children.Clear(); card.Visibility = l.Count == 0 ? Visibility.Collapsed : Visibility.Visible; if (l.Count == 0) return;
                foreach (var n in l.Take(4)) { var t = UI.Text(n.Name, 12); t.MaxWidth = 104; t.HorizontalAlignment = HorizontalAlignment.Left; box.Children.Add(UI.Split(t, Pair(Size(n.Down), Size(n.Up))).M(2, 3, 2, 3)); }
                box.Children.Insert(0, UI.Text(Lang.T(wifi ? "Used today on Wi-Fi" : "Used today"), 11, Look.Fg2B, FontWeights.SemiBold).M(2, 0, 0, 3)); if (l.Count > 1) box.Children.Add(UI.Split(UI.Text(Lang.T("Together"), 12, Look.Fg2B), UI.Text(Size(l.Sum(n => n.Down + n.Up)), 12, null, FontWeights.SemiBold)).M(2, 3, 2, 0));
            };
            Action load = async () => { if (busy) return; busy = true; try { show(known = await Task.Run(() => Networks())); /* Windows takes its time over this; the bar must not wait */ } catch (Exception e) { Log.Write("network use", e); } finally { busy = false; } }; show(known);
            load(); var t2 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; t2.Tick += (s, e) => load(); t2.Start(); p.Closed += (s, e) => t2.Stop(); return card;
        }
        static List<Net> known = new List<Net>(); // the last answer, shown while Windows counts anew
        public static void Speed(int x, int y, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; var d = UI.Text("", 19, null, FontWeights.SemiBold); var u = UI.Text("", 19, null, FontWeights.SemiBold); var gd = new Curve { Height = 30, Width = 128 }; var gu = new Curve { Height = 30, Width = 128 }; Func<string, Color, TextBlock, Curve, UIElement> C = (n, c, t, g) => { var k = UI.Card(UI.Split(UI.Col(UI.Text((n == "Upload" ? "↑ " : "↓ ") + Lang.T(n), 11, Look.Br(c), FontWeights.SemiBold), t), g), 8); k.Margin = new Thickness(0, 0, 0, 6); return k; };
            Action tick = () => { d.Text = Sys.Rate(Sys.Down); u.Text = Sys.Rate(Sys.Up); gd.Set(Sys.PastDown, 0, 0, Color.FromRgb(10, 132, 255)); gu.Set(Sys.PastUp, 0, 0, Color.FromRgb(48, 209, 88)); }; tick(); var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tm.Tick += (s, e) => tick(); tm.Start(); p.Closed += (s, e) => tm.Stop();
            p.Content = UI.Col(UI.Text(Lang.T("Network speed"), 13, null, FontWeights.SemiBold).M(2, 0, 0, 8), C("Upload", Color.FromRgb(48, 209, 88), u, gu), C("Download", Color.FromRgb(10, 132, 255), d, gd), NetApps.List(p).M(0, 0, 0, 6), Today(p, false).M(0, 0, 0, 7), UI.Line(), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("Hardware Status"); }, 5, new Thickness(8, 5, 8, 5))).With(c => { c.Margin = new Thickness(10); c.Width = 285; }); p.ShowAt(x, y);
        }
    }

    /// Memory: who uses it, and giving back what programs hold but do not need right now.
    public static class Ram
    {
        [DllImport("psapi.dll", SetLastError = true)] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int pid);
        static long Avail() { var m = new N.MEM { cb = 64 }; return N.GlobalMemoryStatusEx(ref m) ? (long)m.avail : 0; }
        static bool busy; static DateTime last;
        /// Asks Windows to take the unused pages of your own programs out of memory. Nothing is closed and nothing is lost;
        /// a program that needs a page again gets it back from Windows. Returns the bytes gained.
        public static long Clean(Func<Process, bool> which = null)
        {
            long was = Avail(); int me = Process.GetCurrentProcess().SessionId; foreach (var p in Process.GetProcesses()) using (p) try { if (p.Id < 8 || p.SessionId != me || which != null && !which(p)) continue; var h = OpenProcess(0x500, false, p.Id); if (h == IntPtr.Zero) continue; try { EmptyWorkingSet(h); } finally { N.CloseHandle(h); } } catch { }
            System.Threading.Thread.Sleep(350); return Math.Max(0, Avail() - was);
        }
        public static async Task<long> Go() { if (busy) return -1; busy = true; last = DateTime.Now; try { return await Task.Run(() => Clean()); } finally { busy = false; } }
        public static async void Say() { long n = await Go(); if (n >= 0) { Osd.Note(0xEEA0, string.Format(Lang.T("{0} of memory is free again"), Usage.Size(n))); Sys.Sample(false, false); } }
        /// Optional: by itself above a limit, at most every ten minutes.
        public static void Tick() { int lim = Cfg.I("finder.ram_auto"); if (lim < 50 || Sys.Mem < lim || (DateTime.Now - last).TotalMinutes < 10 || Popup.Quiet) return; Say(); }
        static List<KeyValuePair<string, long>> Top()
        {
            if (Cfg.B("debug.demo")) return new List<KeyValuePair<string, long>> { P("Browser", 1840), P("Photo editor", 960), P("Music", 310), P("Notes", 140), P("DockFinder", 95) }; var d = new Dictionary<string, long>(); int me = Process.GetCurrentProcess().SessionId; foreach (var p in Process.GetProcesses()) using (p) try { if (p.SessionId != me) continue; long n; d.TryGetValue(p.ProcessName, out n); d[p.ProcessName] = n + p.WorkingSet64; } catch { } return d.OrderByDescending(x => x.Value).Take(6).ToList();
        }
        static KeyValuePair<string, long> P(string n, long mb) { return new KeyValuePair<string, long>(n, mb << 20); }
        public static void Open(int x, int y, string key)
        {
            if (Cfg.I("finder.ram_click") == 1 && !Popup.Offscreen) { Say(); return; }
            Popup.CloseAll(); var p = new Popup { Key = key }; var big = UI.Text("", 24, null, FontWeights.Bold); var sub = UI.Text("", 12, Look.Fg2B); var line = new Flyouts.ProgressLine(); var list = new StackPanel(); var say = UI.Text("", 12, Look.Br(Color.FromRgb(48, 209, 88)), FontWeights.SemiBold); say.HorizontalAlignment = HorizontalAlignment.Center; say.Visibility = Visibility.Collapsed;
            Action tick = async () => { big.Text = Sys.Mem.ToString("0") + "%"; sub.Text = Sys.MemUsed.ToString("0.0") + " / " + Sys.MemTotal.ToString("0.0") + " GB"; line.V = Sys.Mem / 100; line.InvalidateVisual(); var l = await Task.Run(() => Top()); list.Children.Clear(); foreach (var t in l) { var n = UI.Text(t.Key, 12); n.MaxWidth = 150; n.HorizontalAlignment = HorizontalAlignment.Left; list.Children.Add(UI.Split(n, UI.Text(Usage.Size(t.Value), 12, Look.Fg2B)).M(2, 3, 2, 3)); } };
            Border b = null; b = UI.Button(Lang.T("Free memory"), async () => { if (busy) return; ((TextBlock)b.Child).Text = "…"; long n = await Go(); ((TextBlock)b.Child).Text = Lang.T("Free memory"); say.Text = string.Format(Lang.T("{0} of memory is free again"), Usage.Size(n)); say.Visibility = Visibility.Visible; await Task.Run(() => Sys.Sample(false, false)); tick(); }, true); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(0, 0, 0, 6); b.Padding = new Thickness(14, 7, 14, 7);
            var why = UI.Text(Lang.T("Nothing is closed. Programs take back what they really need, so the number rises again slowly."), 11, Look.Fg2B); why.TextWrapping = TextWrapping.Wrap; tick(); var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; tm.Tick += (s, e) => tick(); tm.Start(); p.Closed += (s, e) => tm.Stop();
            p.Content = UI.Col(UI.Text(Lang.T("Memory"), 13, null, FontWeights.SemiBold).M(2, 0, 0, 8), UI.Card(UI.Col(UI.Split(sub, big), line.M(0, 6, 0, 2)), 10).M(0, 0, 0, 7), b, say.M(0, 0, 0, 6), why.M(2, 0, 2, 8), UI.Card(list, 8), UI.Line(), UI.Hover(UI.Text(Lang.T("Task Manager") + "…", 13), () => { Popup.CloseAll(); Tracker.Launch("taskmgr.exe"); }, 5, new Thickness(8, 5, 8, 5)), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("Hardware Status"); }, 5, new Thickness(8, 5, 8, 5))).With(c => { c.Margin = new Thickness(10); c.Width = 260; }); p.ShowAt(x, y);
        }
    }

    /// One place that decides between 12 and 24 hours, for every clock in the program.
    public static class Clk
    {
        /// 0 = 12-hour with AM/PM, 1 = 24-hour, 2 = as each format is written. Who had chosen a 24-hour format before keeps it.
        public static int Hours { get { return Cfg.I("findertime.hours", Cfg.S("findertime.timefmt").IndexOf('H') >= 0 ? 1 : 0); } set { Cfg.Set("findertime.hours", value); Cfg.Touch("clock.look"); } }
        public static string Fix(string f, bool seconds = false)
        {
            if (string.IsNullOrEmpty(f) || f.IndexOfAny(new[] { 'h', 'H' }) < 0) return f; if (seconds && f.IndexOf('s') < 0) { int i = f.LastIndexOf('m'); if (i >= 0) f = f.Insert(i + 1, ":ss"); } int k = Hours; if (k == 2) return f;
            if (k == 1) return f.Replace('h', 'H').Replace(" tt", "").Replace("tt ", "").Replace("tt", ""); f = f.Replace("HH", "h").Replace('H', 'h'); return f.IndexOf('t') >= 0 ? f : f + " tt";
        }
        public static string T(DateTime t, bool seconds = false) { return t.ToString(Fix("h:mm tt", seconds), Art.Culture); }
    }
}
