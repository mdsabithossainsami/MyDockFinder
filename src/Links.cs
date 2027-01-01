// Two status icons with a life of their own: how warm the drives are, and what the Dhaal shield has stopped.
// Drives are asked the way Satas does it: straight from Windows, read-only, no administrator, no driver.
// Dhaal is asked on this PC only (127.0.0.1); it answers with sums, never with names of sites or apps.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    // ------------------------------------------------------------------ temperature of the drives
    public static class Drives
    {
        public class Drive { public int No, Temp, Bus, Left = -1; public long Ever; /* today, and right now per second */ public DayCount Day; public double NowIn, NowOut; public double[] PastIn = new double[0], PastOut = new double[0]; internal long wasIn, wasOut; internal DateTime at; public string Name, Letters = ""; public readonly List<double> Past = new List<double>(); internal int Slow; }
        public static List<Drive> All = new List<Drive>(); public static event Action Changed;
        static readonly Dictionary<int, Drive> known = new Dictionary<int, Drive>(); static bool busy; static int skip, scan; static DateTime warned; public static int Watchers;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string f, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, byte[] i, int il, byte[] o, int ol, out int got, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        /// Opened without any right to read or write the contents: only questions about the device are possible.
        static IntPtr Open(string p) { return CreateFile(p, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); }
        static byte[] Ask(IntPtr h, uint code, byte[] q, int size) { var o = new byte[size]; int n; if (!DeviceIoControl(h, code, q, q.Length, o, size, out n, IntPtr.Zero)) return null; Array.Resize(ref o, n); return o; }
        static byte[] Prop(int id) { var b = new byte[12]; b[0] = (byte)id; return b; }
        const uint Query = 0x2D1400;
        static string Str(byte[] r, int at) { int o = BitConverter.ToInt32(r, at); if (o <= 0 || o >= r.Length) return ""; int e = o; while (e < r.Length && r[e] != 0) e++; return Encoding.ASCII.GetString(r, o, e - o).Trim(); }
        /// NVMe drives: the health page they keep themselves.
        static byte[] Health(IntPtr h)
        {
            var q = new byte[48 + 512]; Action<int, int> put = (i, v) => BitConverter.GetBytes(v).CopyTo(q, i); put(0, 50); put(8, 3); put(12, 2); put(16, 2); put(24, 40); put(28, 512); var r = Ask(h, Query, q, q.Length); return r == null || r.Length < 56 ? null : r.Skip(48).ToArray();
        }
        /// Others: what Windows' own storage driver knows, else the report of Satas' disk helper if that is installed.
        static int Other(IntPtr h, int no)
        {
            var r = Ask(h, Query, Prop(52), 256); if (r != null && r.Length >= 28 && BitConverter.ToUInt16(r, 12) > 0) { int t = BitConverter.ToInt16(r, 26); if (t > 0 && t < 120) return t; }
            try { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Satas Helper", "data"); var ran = Path.Combine(d, "ran.txt"); var f = Path.Combine(d, "disk" + no + ".json"); if (File.Exists(f) && (DateTime.Now - File.GetLastWriteTime(ran)).TotalMinutes < 15) { var m = Regex.Match(File.ReadAllText(f), "\"temperature\"\\s*:\\s*\\{\\s*\"current\"\\s*:\\s*(\\d+)"); if (m.Success) return int.Parse(m.Groups[1].Value); } } catch { } return 0;
        }
        /// Windows' own counters of the drive: bytes read and written since the start of the PC. Nothing on the drive is touched.
        static void Flow(IntPtr h, Drive d)
        {
            var r = Ask(h, 0x70020, new byte[0], 128); if (r == null || r.Length < 16) return; Flow(d, BitConverter.ToInt64(r, 0), BitConverter.ToInt64(r, 8), DateTime.Now);
        }
        static double[] Push(double[] a, double v) { return a.Skip(Math.Max(0, a.Length - 89)).Concat(new[] { v }).ToArray(); }
        public static void Flow(Drive d, long i, long o, DateTime now)
        {
            if (d.Day == null) d.Day = Cfg.B("debug.demo") ? new DayCount() : Usage.Of(d.Name + " " + d.No); d.Day.Take(now, Usage.Boot, i, o); double dt = (now - d.at).TotalSeconds; if (d.at != DateTime.MinValue && dt > 0.2 && dt < 70) { d.NowIn = Math.Max(0, (i - d.wasIn) / dt); d.NowOut = Math.Max(0, (o - d.wasOut) / dt); d.PastIn = Push(d.PastIn, d.NowIn); d.PastOut = Push(d.PastOut, d.NowOut); } d.at = now; d.wasIn = i; d.wasOut = o;
        }
        static void Letters()
        {
            foreach (var d in known.Values) d.Letters = "";
            for (char c = 'C'; c <= 'Z'; c++) { var h = Open("\\\\.\\" + c + ":"); if (h == new IntPtr(-1)) continue; try { var r = Ask(h, 0x560000, new byte[0], 256); if (r == null || r.Length < 32) continue; Drive d; if (known.TryGetValue(BitConverter.ToInt32(r, 8), out d)) d.Letters += (d.Letters == "" ? "" : " ") + c + ":"; } finally { CloseHandle(h); } }
        }
        /// debug.demo=1: made-up numbers for pictures, so that nothing of a real PC is shown.
        static void Example() { Drive d; if (!known.TryGetValue(0, out d)) { known[0] = d = new Drive { No = 0, Name = "Example SSD 1TB", Letters = "C: D:", Left = 98 }; for (int i = 0; i < 89; i++) d.Past.Add(41 + 3 * Math.Sin(i / 9.0) + Math.Sin(i / 2.7)); } int n = Environment.TickCount / 1000; d.Temp = (int)Math.Round(42 + 3 * Math.Sin(n / 9.0) + Math.Sin(n / 2.7)); d.Past.Add(d.Temp); if (d.Past.Count > 90) d.Past.RemoveAt(0); d.Ever = 14200L << 30; double q = n; Flow(d, (long)((18.4 + n % 9000 * 0.004 + 0.02 * Math.Sin(q / 3)) * (1 << 30)), (long)((9.1 + n % 9000 * 0.002 + 0.01 * Math.Sin(q / 4)) * (1 << 30)), DateTime.Now); }
        static void Read()
        {
            if (Cfg.B("debug.demo")) { Example(); return; }
            bool look = scan-- <= 0; if (look) scan = 30;
            for (int n = 0; n < 16; n++)
            {
                Drive d; known.TryGetValue(n, out d); if (d == null && !look) continue; var h = Open("\\\\.\\PhysicalDrive" + n); if (h == new IntPtr(-1)) { known.Remove(n); continue; }
                try
                {
                    if (d == null) { var r = Ask(h, Query, Prop(0), 1024); if (r == null || r.Length < 36) continue; known[n] = d = new Drive { No = n, Bus = BitConverter.ToInt32(r, 28), Name = (Str(r, 12) + " " + Str(r, 16)).Trim() }; }
                    var p = d.Bus == 17 || d.Bus == 8 ? Health(h) : null; if (p != null && p.Length > 5) { int k = BitConverter.ToUInt16(p, 1); if (k > 200) d.Temp = k - 273; d.Left = Math.Max(0, 100 - p[5]); if (p.Length >= 56) d.Ever = BitConverter.ToInt64(p, 48) * 512000; }
                    else if (d.Slow-- <= 0) { d.Slow = 10; d.Temp = Other(h, n); } // a resting hard disk is not asked all the time
                    if (d.Temp > 0) lock (d.Past) { d.Past.Add(d.Temp); if (d.Past.Count > 90) d.Past.RemoveAt(0); } Flow(h, d);
                }
                finally { CloseHandle(h); }
            }
            if (look) Letters();
        }
        /// Only the speed, for the disk item: temperature and health need not be asked as often.
        static void Flows() { if (Cfg.B("debug.demo")) { Example(); return; } foreach (var d in known.Values.ToList()) { var h = Open("\\\\.\\PhysicalDrive" + d.No); if (h == new IntPtr(-1)) continue; try { Flow(h, d); } finally { CloseHandle(h); } } }
        static int quick; public static event Action Moved;
        /// Once a second; works only while something shows the result.
        public static async void Tick()
        {
            bool shown = Cfg.I("finder.ssdtemp", Def) > 0 || Cfg.I("findermonitor.DISKON") > 0; if (busy) return; bool whole = ++skip >= (Watchers > 0 ? 1 : shown ? Math.Max(1, Cfg.I("finder.ssd_every", 2)) : 60) /* hidden: once a minute, only for the sums of the day */, speed = ++quick >= DiskIO.Every && DiskIO.Shown; if (speed && All.Count == 0) whole = true; if (!whole && !speed) return; quick = 0; if (whole) skip = 0; busy = true;
            try { await Task.Run(() => Log.Try("drives", whole ? (Action)Read : Flows)); if (whole) { All = known.Values.OrderBy(d => d.No).ToList(); if (Changed != null) Changed(); Warn(); } if (Moved != null) Moved(); } finally { busy = false; }
        }
        /// Shown from the start where Satas is in use; otherwise it waits in the settings.
        public static int Def { get { return Satas.There ? 16 : 0; } }
        public static Drive Shown { get { var l = All.Where(d => d.Temp > 0).ToList(); var w = Cfg.S("finder.ssd_drive", ""); return l.FirstOrDefault(d => d.Name == w) ?? (w == "" || l.Count == 0 ? l.OrderByDescending(d => d.Temp).FirstOrDefault() : null); } }
        public static string Deg(double c, bool unit = true) { bool f = Cfg.I("finder.ssd_unit") == 1; return Math.Round(f ? c * 9 / 5 + 32 : c) + (unit ? f ? "°F" : "°C" : "°"); }
        public static int Warm { get { return Cfg.I("finder.ssd_warm", 55); } } public static int Hot { get { return Math.Max(Warm + 1, Cfg.I("finder.ssd_hot", 70)); } }
        public static Color? Tone(double t) { return t >= Hot ? Color.FromRgb(255, 69, 58) : t >= Warm ? Color.FromRgb(255, 159, 10) : (Color?)null; }
        static void Warn() { var d = All.FirstOrDefault(x => x.Temp >= Hot); if (d == null || !Cfg.B("finder.ssd_notify", true) || (DateTime.Now - warned).TotalMinutes < 15) return; warned = DateTime.Now; Osd.Note(0xE9CA, d.Name + ": " + Deg(d.Temp)); }
        /// For the self-test.
        public static void Fake(params Drive[] d) { All = d.ToList(); }

        public static void Open(int x, int y, double ax, double ay, string key)
        {
            var p = new Popup { Key = key }; var list = new StackPanel(); var graphs = new Dictionary<int, Curve>(); var temps = new Dictionary<int, TextBlock>(); var flows = new Dictionary<int, Action>(); string shape = null; Color blue = Look.Dark ? Color.FromRgb(90, 172, 255) : Color.FromRgb(0, 112, 235), orange = Color.FromRgb(255, 149, 0); Action fill = () =>
            {
                var s = string.Join("|", All.Select(d => d.No + d.Name + d.Letters + (d.Temp > 0))); if (s != shape)
                {
                    shape = s; list.Children.Clear(); graphs.Clear(); temps.Clear(); flows.Clear(); foreach (var d in All)
                    {
                        var t = temps[d.No] = UI.Text("", 20, null, FontWeights.SemiBold); var name = UI.Text(d.Name, 12, null, FontWeights.SemiBold); name.MaxWidth = 190; name.HorizontalAlignment = HorizontalAlignment.Left; var sub = UI.Text(d.Letters + (d.Left >= 0 ? (d.Letters == "" ? "" : "  ·  ") + d.Left + "% " + Lang.T("life left") : ""), 11, Look.Fg2B); var g = graphs[d.No] = new Curve { Height = 34, Margin = new Thickness(0, 6, 0, 0) }; var day = new[] { UI.Text("", 15, null, FontWeights.SemiBold), UI.Text("", 15, null, FontWeights.SemiBold) }; var now = new[] { UI.Text("", 11, Look.Fg2B), UI.Text("", 11, Look.Fg2B) }; var cv = new[] { new Curve { Height = 22 }, new Curve { Height = 22 } }; var since = UI.Text("", 10.5, Look.Fg2B); since.TextWrapping = TextWrapping.Wrap; Func<int, string, Color, UIElement> Half = (i, n, col2) => UI.Col(UI.Text(Lang.T(n), 11, Look.Br(col2), FontWeights.SemiBold), day[i], now[i], cv[i].M(0, 4, 0, 0)).With(q => q.Width = 128);
                        var c = UI.Col(UI.Split(UI.Col(name, sub), t), d.Temp > 0 ? g : null, UI.Line().M(0, 9, 0, 7), UI.Row(Half(0, "Read today", blue), ((FrameworkElement)Half(1, "Written today", orange)).M(14)), since.M(0, 5, 0, 0)); list.Children.Add(UI.Card(c, 10).M(0, 0, 0, 7)); var no = d.No;
                        flows[no] = () => { var e = All.FirstOrDefault(q => q.No == no); if (e == null || e.Day == null) { day[0].Text = day[1].Text = "–"; return; } day[0].Text = Usage.Size(e.Day.In); day[1].Text = Usage.Size(e.Day.Out); now[0].Text = Lang.T("now") + " " + Sys.Rate(e.NowIn); now[1].Text = Lang.T("now") + " " + Sys.Rate(e.NowOut); cv[0].Set(e.PastIn, 0, 0, blue); cv[1].Set(e.PastOut, 0, 0, orange); since.Text = string.Join("  ·  ", new[] { e.Day.Since == "" ? null : string.Format(Lang.T("counted since {0}"), e.Day.Since), e.Ever > 0 ? string.Format(Lang.T("{0} written in its whole life"), Usage.Size(e.Ever)) : null }.Where(q => q != null)); since.Visibility = since.Text == "" ? Visibility.Collapsed : Visibility.Visible; };
                    }
                    if (All.Count == 0) list.Children.Add(UI.Text(Lang.T("Reading the drives…"), 12, Look.Fg2B).M(4, 4, 0, 8));
                }
                foreach (var d in All) { TextBlock t; if (!temps.TryGetValue(d.No, out t)) continue; t.Text = d.Temp > 0 ? Deg(d.Temp) : "–"; var c = Tone(d.Temp); t.Foreground = c == null ? Look.FgB : Look.Br(c.Value); lock (d.Past) graphs[d.No].Set(d.Past, 20, 90, c ?? Look.Accent); flows[d.No](); }
            };
            fill(); Watchers++; Changed += fill; p.Closed += (s, e) => { Watchers--; Changed -= fill; }; var col = UI.Col(UI.Text(Lang.T("Drives"), 13, null, FontWeights.SemiBold).M(2, 0, 0, 8), list, All.Any(d => d.Temp <= 0) ? UI.Text(Lang.T("A drive that shows “–” keeps its temperature to itself."), 11, Look.Fg2B).With(t => t.TextWrapping = TextWrapping.Wrap).M(2, 0, 0, 6) : null, UI.Line(), UI.Hover(UI.Text(Lang.T(Satas.Word) + "…", 13), () => { Popup.CloseAll(); Satas.Open(); }, 5, new Thickness(8, 5, 8, 5)), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("SSD Temperature"); }, 5, new Thickness(8, 5, 8, 5))); col.Width = 290; col.Margin = new Thickness(10); p.Content = col; p.ShowAt(x, y, ax, ay);
        }
    }

    // ------------------------------------------------------------------ the shield
    public static class Shield
    {
        public enum State { Unknown, Away, Old, Off, On } public class Sums { public long Requests, Ads, Trackers, Danger, Other, Blocked; }
        public static readonly Friend App = new Friend("Dhaal", "Dhaal blocks ads and trackers on the whole PC. Free.", @"^Dhaal-Setup[\w.\-]*\.exe$"); public static bool There { get { return App.There; } } public static void Start() { App.Open(); } public static string Do { get { return App.Installed || Now == State.On || Now == State.Off || Now == State.Old ? "Open Dhaal" : "Get Dhaal"; } } public static int Def { get { return There ? 15 : 0; } }
        public static State Now; public static Sums Today = new Sums(); public static long Ever, Fresh; static long first = -1, last = -1, demo; public static event Action Changed; static bool busy; static int skip; public static int Watchers; public static readonly List<double> Past = new List<double>();
        static int Port()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { var m = Regex.Match((k == null ? null : k.GetValue("AutoConfigURL") as string) ?? "", @"^http://127\.0\.0\.1:(\d{2,5})/dhaal\.pac"); return m.Success ? int.Parse(m.Groups[1].Value) : 47821; }
        }
        static string Get(out State s)
        {
            try { var r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Port() + "/dhaal.now"); r.Proxy = null; r.Timeout = r.ReadWriteTimeout = 1500; r.AllowAutoRedirect = false; using (var a = r.GetResponse()) using (var t = new StreamReader(a.GetResponseStream())) { s = State.On; var c = new char[4096]; int n = t.ReadBlock(c, 0, c.Length); return new string(c, 0, n); } }
            catch (WebException e) { s = e.Response != null ? State.Old : State.Away; if (e.Response != null) e.Response.Close(); return null; }
        }
        // ---- between two answers the numbers climb from the old one to the new one, so the pace can be seen: 1, 2, 3, 4, 5
        static Sums was; static long wasEver; static int step, steps; static DispatcherTimer climb; static DateTime asked; public static event Action Step; public static bool Runs { get { return Cfg.B("finder.dhaal_live", true); } }
        public static long Mid(long a, long b, int i, int n) { return n <= 0 || i >= n || b < a ? b : a + (b - a) * i / n; }
        /// How many steps, and how long each: one by one while that is slow enough to read, never more than five a second.
        public static int Steps(long more, double ms) { return more <= 0 ? 0 : (int)Math.Max(1, Math.Min(more, ms / 190)); }
        static long At(Func<Sums, long> f) { return was == null ? f(Today) : Mid(f(was), f(Today), step, steps); } static long EverAt { get { return was == null ? Ever : Mid(wasEver, Ever, step, steps); } }
        static void Climb(Sums old, long oldEver)
        {
            double ms = Math.Max(1, Cfg.I("finder.dhaal_every", 2)) * 960.0; bool fits = Runs && Now == State.On && old != null && Today.Blocked >= old.Blocked && (DateTime.Now - asked).TotalMilliseconds < ms * 3 && !global::DockFinder.App.Locked; asked = DateTime.Now; steps = fits ? Steps(Today.Blocked - old.Blocked, ms) : 0; step = 0; was = steps > 0 ? old : null; wasEver = oldEver; if (climb != null) climb.Stop(); if (steps == 0) return;
            if (climb == null) { climb = new DispatcherTimer(); climb.Tick += (s, e) => { if (++step >= steps) climb.Stop(); if (Step != null) Step(); }; } climb.Interval = TimeSpan.FromMilliseconds(ms / steps); climb.Start();
        }
        static readonly System.Web.Script.Serialization.JavaScriptSerializer js = new System.Web.Script.Serialization.JavaScriptSerializer();
        public static void Take(string json)
        {
            var j = (Dictionary<string, object>)js.DeserializeObject(json); var t = (Dictionary<string, object>)j["today"]; Func<Dictionary<string, object>, string, long> L = (d, k) => { object o; return d.TryGetValue(k, out o) && o != null ? Convert.ToInt64(o, CultureInfo.InvariantCulture) : 0; };
            var old = last < 0 ? null : Today; long oldEver = Ever; Today = new Sums { Requests = L(t, "requests"), Ads = L(t, "ads"), Trackers = L(t, "trackers"), Danger = L(t, "malware"), Other = L(t, "annoyances"), Blocked = L(t, "blocked") }; Ever = L(j, "ever"); Now = Convert.ToBoolean(j["on"]) ? State.On : State.Off;
            if (first < 0 || Ever < first) first = Ever; Fresh = last < 0 || Ever < last ? 0 : Ever - last; last = Ever; Past.Add(Fresh); if (Past.Count > 90) Past.RemoveAt(0); Climb(old, oldEver);
        }
        public static async void Tick()
        {
            if (Watchers <= 0 && Cfg.I("finder.dhaal", Def) <= 0 || busy || ++skip < Math.Max(1, Cfg.I("finder.dhaal_every", 2)) * (Now == State.Away || Now == State.Old ? 5 : 1)) return; skip = 0; busy = true;
            try { State s = State.Away; if (Cfg.B("debug.demo")) { demo += demo == 0 ? 2417 : Environment.TickCount / 1000 % 4; Take("{\"ever\":" + (demo + 48210) + ",\"on\":true,\"today\":{\"ads\":" + demo * 6 / 10 + ",\"annoyances\":12,\"blocked\":" + (demo + 15) + ",\"malware\":3,\"requests\":" + demo * 5 + ",\"trackers\":" + (demo - demo * 6 / 10) + "}}"); if (Changed != null) Changed(); return; } var r = await Task.Run(() => Get(out s)); if (r == null) { Now = s; Fresh = 0; } else Log.Try("dhaal", () => Take(r)); if (Changed != null) Changed(); } catch (Exception e) { Log.Write("dhaal", e); } finally { busy = false; }
        }
        public static readonly string[] What = { "Ads and trackers", "Ads", "Trackers", "Everything blocked", "Ads | Trackers" };
        public static string Num(long n) { if (!Cfg.B("finder.dhaal_short", true) || n < 10000 || Runs && n < 10000000) return n.ToString("N0", CultureInfo.InvariantCulture); return n < 1000000 ? (n / 1000.0).ToString(n < 100000 ? "0.0" : "0", CultureInfo.InvariantCulture) + "K" : (n / 1000000.0).ToString("0.00", CultureInfo.InvariantCulture) + "M"; }
        public static string Text
        {
            get
            {
                if (Now == State.Unknown) return "…"; if (Now == State.Away || Now == State.Old) return "–"; int per = Cfg.I("finder.dhaal_period"); if (per == 1) return Num(EverAt); if (per == 2) return Num(Math.Max(0, EverAt - first));
                switch (Cfg.I("finder.dhaal_what")) { case 1: return Num(At(s => s.Ads)); case 2: return Num(At(s => s.Trackers)); case 3: return Num(At(s => s.Blocked)); case 4: return Num(At(s => s.Ads)) + " | " + Num(At(s => s.Trackers)); default: return Num(At(s => s.Ads + s.Trackers)); }
            }
        }
        public static string Tip { get { return "Dhaal: " + Lang.T(Word); } }
        public static string Word { get { return Now == State.On ? "The shield is on" : Now == State.Off ? "The shield is off" : Now == State.Old ? "Update Dhaal to see its count here" : Now == State.Away ? App.Installed ? "Dhaal is not running" : "Dhaal is not on this PC yet. Click to get it." : "Asking Dhaal…"; } }

        public static void Open(int x, int y, double ax, double ay, string key)
        {
            var p = new Popup { Key = key }; var word = UI.Text("", 11, Look.Fg2B); var big = UI.Text("", 30, null, FontWeights.Bold); var sub = UI.Text(Lang.T("blocked today"), 12, Look.Fg2B); var g = new Curve { Height = 34 }; var rows = new Dictionary<string, TextBlock>(); var box = new StackPanel(); foreach (var k in new[] { "Ads", "Trackers", "Dangerous", "Annoyances", "Requests checked", "Since the beginning" }) { var t = rows[k] = UI.Text("", 12, null, FontWeights.SemiBold); box.Children.Add(UI.Split(UI.Text(Lang.T(k), 12), t).M(2, 3, 2, 3)); }
            var pic = new ShieldView { Width = 26, Height = 30 }; var knock = UI.Text(Lang.T("One program keeps asking for a blocked address without a pause. That slows the PC down. Often it is Windows' own activity history, which can be switched off in Windows."), 11.5, Look.Fg2B); knock.TextWrapping = TextWrapping.Wrap; var knockC = UI.Card(UI.Col(UI.Text(Lang.T("Something keeps knocking"), 12, Look.Br(Color.FromRgb(255, 149, 0)), FontWeights.SemiBold), knock.M(0, 3, 0, 6), UI.Button(Lang.T("Open in Windows"), () => { Popup.CloseAll(); Tracker.Launch("ms-settings:privacy-activityhistory"); })), 9); knockC.Margin = new Thickness(0, 0, 0, 7);
            Action run = () => { if (Now == State.On) big.Text = At(s => s.Blocked).ToString("N0", CultureInfo.InvariantCulture); }; Action fill = () => { double pace = Past.Count < 3 ? 0 : Past.Skip(Math.Max(0, Past.Count - 10)).Average() / Math.Max(1, Cfg.I("finder.dhaal_every", 2)); sub.Text = Lang.T("blocked today") + (pace >= 0.1 && Now == State.On ? "  ·  " + string.Format(Lang.T("{0} a second"), pace.ToString(pace < 10 ? "0.0" : "0", CultureInfo.InvariantCulture)) : ""); knockC.Visibility = Health.Rate >= Health.Loud ? Visibility.Visible : Visibility.Collapsed; word.Text = Lang.T(Word); bool ok = Now == State.On || Now == State.Off; Func<long, string> F = n => ok ? n.ToString("N0", CultureInfo.InvariantCulture) : "–"; big.Text = F(At(s => s.Blocked)); rows["Ads"].Text = F(Today.Ads); rows["Trackers"].Text = F(Today.Trackers); rows["Dangerous"].Text = F(Today.Danger); rows["Annoyances"].Text = F(Today.Other); rows["Requests checked"].Text = F(Today.Requests); rows["Since the beginning"].Text = F(Ever); g.Set(Past, 0, 0, Color.FromRgb(48, 209, 88)); pic.InvalidateVisual(); };
            fill(); Watchers++; Changed += fill; Step += run; p.Closed += (s, e) => { Watchers--; Changed -= fill; Step -= run; }; var col = UI.Col(UI.Row(pic, UI.Col(UI.Text("Dhaal", 13, null, FontWeights.SemiBold), word).M(9)).M(2, 0, 0, 8), UI.Card(UI.Col(big, sub, g.M(0, 6, 0, 0)), 10).M(0, 0, 0, 7), knockC, UI.Card(box, 8).M(0, 0, 0, 7), UI.Line(), UI.Hover(UI.Text(Lang.T(Do) + "…", 13, Do == "Get Dhaal" ? Look.AccentInk : null, Do == "Get Dhaal" ? FontWeights.SemiBold : FontWeights.Normal), () => { Popup.CloseAll(); Start(); }, 5, new Thickness(8, 5, 8, 5)), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("Ads Blocked"); }, 5, new Thickness(8, 5, 8, 5))); col.Width = 260; col.Margin = new Thickness(10); p.Content = col; p.ShowAt(x, y, ax, ay);
        }
    }

    // ------------------------------------------------------------------ drawings
    /// A shield; green while it is on, empty when it is not. Flashes softly when something was stopped.
    public class ShieldView : FrameworkElement
    {
        static readonly Geometry shape = Geometry.Parse("M10,0.5 C12.6,2.4 15.6,3.4 18.6,3.6 C19,10.6 17,17.6 10,21.4 C3,17.6 1,10.6 1.4,3.6 C4.4,3.4 7.4,2.4 10,0.5 Z"), tick = Geometry.Parse("M6,10.6 L9,13.6 L14.2,7.6"); static ShieldView() { shape.Freeze(); tick.Freeze(); }
        readonly bool? own = Look.Force; public ShieldView() { Width = 14; Height = 16; VerticalAlignment = VerticalAlignment.Center; }
        protected override void OnRender(DrawingContext dc)
        {
            Look.Force = own; try
            {
                double z = Math.Min(ActualWidth / 20, ActualHeight / 22); bool on = Shield.Now == Shield.State.On, col = Cfg.B("finder.dhaal_color", true); Brush line = on && col ? Look.Br(Color.FromRgb(48, 209, 88)) : on ? Look.FgB : Look.Fg2B; dc.PushTransform(new ScaleTransform(z, z)); dc.DrawGeometry(on ? col ? line : Look.Br(Look.A(0.18, Look.Fg)) : null, new Pen(line, 1.7), shape); if (on) dc.DrawGeometry(null, new Pen(col ? Brushes.White : Look.FgB, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, tick); dc.Pop();
            }
            finally { Look.Force = null; }
        }
    }
    /// A small thermometer whose column follows the temperature, or a ring.
    public class TempView : FrameworkElement
    {
        public bool Ring; readonly bool? own = Look.Force; public TempView(bool ring) { Ring = ring; Width = ring ? 16 : 9; Height = 16; VerticalAlignment = VerticalAlignment.Center; }
        protected override void OnRender(DrawingContext dc)
        {
            Look.Force = own; try
            {
                var d = Drives.Shown; double t = d == null ? 0 : d.Temp, v = Math.Max(0.06, Math.Min(1, (t - 20) / 65)); var c = d != null && Cfg.B("finder.ssd_color", true) ? Drives.Tone(t) ?? Look.Fg : Look.Fg; var b = Look.Br(c);
                if (Ring) { dc.DrawEllipse(null, new Pen(Look.Br(Look.A(0.25, Look.Fg)), 2.2), new Point(8, 8), 6.4, 6.4); double a = Math.PI * 2 * Math.Min(0.999, v); var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(new Point(8, 1.6), false, false); x.ArcTo(new Point(8 + 6.4 * Math.Sin(a), 8 - 6.4 * Math.Cos(a)), new Size(6.4, 6.4), 0, a > Math.PI, SweepDirection.Clockwise, true, false); } dc.DrawGeometry(null, new Pen(b, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g); return; }
                dc.DrawGeometry(null, new Pen(Look.FgB, 1.1), body); double h = 7.6 * v; dc.DrawRoundedRectangle(b, null, new Rect(3.6, 10.4 - h, 1.8, h + 1.6), 0.9, 0.9); dc.DrawEllipse(b, null, new Point(4.5, 12.4), 2, 2);
            }
            finally { Look.Force = null; }
        }
        static readonly Geometry body = Geometry.Parse("M2.6,2.6 A1.9,1.9 0 0 1 6.4,2.6 L6.4,9.4 A3.5,3.5 0 1 1 2.6,9.4 Z"); static TempView() { body.Freeze(); }
    }
    public class Curve : FrameworkElement
    {
        double[] v = new double[0]; double lo, hi; Color col; public void Set(IEnumerable<double> d, double low, double high, Color c) { v = d.ToArray(); lo = low; hi = high > low ? high : Math.Max(4, v.DefaultIfEmpty(0).Max() * 1.15); col = c; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (v.Length < 2 || w < 2) return; Func<int, Point> P = i => new Point(w - (v.Length - 1 - i) * w / 89, h - 1 - (h - 3) * Math.Max(0, Math.Min(1, (v[i] - lo) / (hi - lo)))); var g = new StreamGeometry(); var a = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(P(0), false, false); for (int i = 1; i < v.Length; i++) c.LineTo(P(i), true, true); } using (var c = a.Open()) { c.BeginFigure(new Point(P(0).X, h), true, true); for (int i = 0; i < v.Length; i++) c.LineTo(P(i), false, false); c.LineTo(new Point(w, h), false, false); }
            dc.DrawGeometry(new LinearGradientBrush(Look.A(0.35, col), Look.A(0.02, col), 90), null, a); dc.DrawGeometry(null, new Pen(Look.Br(col), 1.6) { LineJoin = PenLineJoin.Round }, g);
        }
    }
}
