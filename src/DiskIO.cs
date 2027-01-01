// How fast the drives read and write, what they did today, and which program it was for.
// The speed and the sums come from Windows' own counter of each drive. For the programs Windows keeps a counter per process;
// DockFinder only asks for it. No administrator rights, no driver, and no file name is ever seen.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DockFinder
{
    public static class DiskIO
    {
        public static bool Shown { get { return BarItem.Of("fin.io").Pos > 0; } }
        public static int Every { get { return Math.Max(1, Math.Min(10, Cfg.I("finder.io_every", 2))); } }
        /// All drives together, or the one that was chosen as long as it is there.
        static List<Drives.Drive> Chosen { get { var w = Cfg.S("finder.io_drive", ""); var l = Drives.All; var one = l.Where(d => d.Name == w).ToList(); return w == "" || one.Count == 0 ? l : one; } }
        public static double Read { get { return Chosen.Sum(d => d.NowIn); } } public static double Write { get { return Chosen.Sum(d => d.NowOut); } }
        public static long DayRead { get { return Chosen.Sum(d => d.Day == null ? 0 : d.Day.In); } } public static long DayWrite { get { return Chosen.Sum(d => d.Day == null ? 0 : d.Day.Out); } }
        public static readonly Color Blue = Color.FromRgb(64, 156, 255), Orange = Color.FromRgb(255, 149, 0);
        public static Color ReadColor { get { return Look.Pick("finder.io_readcolor", Blue); } } public static Color WriteColor { get { return Look.Pick("finder.io_writecolor", Orange); } }
        /// Several curves become one; they end at the same moment, not begin at the same one.
        public static double[] Add(IEnumerable<double[]> l) { var a = l.ToList(); var r = new double[a.Count == 0 ? 0 : a.Max(x => x.Length)]; foreach (var x in a) for (int i = 0; i < x.Length; i++) r[r.Length - x.Length + i] += x[i]; return r; }
        /// What stands before the numbers.
        public static string Sign(bool read) { int k = Cfg.I("finder.io_sign"); return k == 0 ? read ? "R" : "W" : k == 1 ? read ? "↑" : "↓" : k == 2 ? Lang.T(read ? "Read" : "Write") : ""; }

        public static void Open(int x, int y, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; var now = new[] { UI.Text("", 19, null, FontWeights.SemiBold), UI.Text("", 19, null, FontWeights.SemiBold) }; var day = new[] { UI.Text("", 15, null, FontWeights.SemiBold), UI.Text("", 15, null, FontWeights.SemiBold) }; var cv = new[] { new Curve { Height = 30, Width = 128 }, new Curve { Height = 30, Width = 128 } }; var col = new[] { ReadColor, WriteColor }; var each = new StackPanel(); var since = UI.Text("", 10.5, Look.Fg2B); since.TextWrapping = TextWrapping.Wrap;
            Func<int, string, UIElement> Card = (i, n) => { var c = UI.Card(UI.Split(UI.Col(UI.Text(Lang.T(n), 11, Look.Br(col[i]), FontWeights.SemiBold), now[i]), cv[i]), 8); c.Margin = new Thickness(0, 0, 0, 6); return c; }; Func<int, string, FrameworkElement> Half = (i, n) => UI.Col(UI.Text(Lang.T(n), 11, Look.Br(col[i]), FontWeights.SemiBold), day[i]).With(q => q.Width = 126);
            Action fill = () =>
            {
                var l = Chosen; now[0].Text = Sys.Rate(Read); now[1].Text = Sys.Rate(Write); cv[0].Set(Add(l.Select(d => d.PastIn)), 0, 0, col[0]); cv[1].Set(Add(l.Select(d => d.PastOut)), 0, 0, col[1]); bool any = l.Any(d => d.Day != null); day[0].Text = any ? Usage.Size(DayRead) : "–"; day[1].Text = any ? Usage.Size(DayWrite) : "–";
                each.Children.Clear(); if (l.Count > 1) foreach (var d in l) { var n = UI.Text(d.Letters == "" ? d.Name : d.Letters + "  " + d.Name, 11, Look.Fg2B); n.MaxWidth = 122; n.TextTrimming = TextTrimming.CharacterEllipsis; n.HorizontalAlignment = HorizontalAlignment.Left; n.ToolTip = d.Name; Func<long, int, UIElement> V = (v, i) => { var t = UI.Text(d.Day == null ? "–" : Usage.Size(v), 11, Look.Br(col[i]), FontWeights.SemiBold); t.Width = 62; t.TextAlignment = TextAlignment.Right; return t; }; each.Children.Add(UI.Split(n, UI.Row(V(d.Day == null ? 0 : d.Day.In, 0), V(d.Day == null ? 0 : d.Day.Out, 1))).M(0, 3, 0, 0)); }
                var s = l.Where(d => d.Day != null && d.Day.Since != "").Select(d => d.Day.Since).FirstOrDefault(); since.Text = s == null ? "" : string.Format(Lang.T("counted since {0}"), s); since.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
            };
            fill(); Drives.Watchers++; Drives.Moved += fill; p.Closed += (s, e) => { Drives.Watchers--; Drives.Moved -= fill; };
            p.Content = UI.Col(UI.Text(Lang.T("Disk"), 13, null, FontWeights.SemiBold).M(2, 0, 0, 8), Card(0, "Reading now"), Card(1, "Writing now"), UI.Card(UI.Col(UI.Row(Half(0, "Read today"), Half(1, "Written today").M(8)), each.M(0, 4, 0, 0), since.M(0, 4, 0, 0)), 9).M(0, 0, 0, 6), DiskApps.List(p).M(0, 0, 0, 7), UI.Line(),
                UI.Hover(UI.Text(Lang.T("Temperature and health of the drives"), 13), () => { Popup.CloseAll(); Drives.Open(x, y, 0, 0, key); }, 5, new Thickness(8, 5, 8, 5)), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("Disk Speed"); }, 5, new Thickness(8, 5, 8, 5))).With(c => { c.Margin = new Thickness(10); c.Width = 285; }); p.ShowAt(x, y);
        }
    }

    /// Bytes read and written by each program today.
    public static class DiskApps
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr b, int size, out int got); [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [StructLayout(LayoutKind.Sequential)] struct IO { public ulong ro, wo, oo, r, w, o; } [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IO c);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int QueryDosDevice(string n, StringBuilder s, int max);

        public class One { public uint Pid, Parent; public long Born, In, Out; public string Exe; }
        static IntPtr mem; static int room = 1 << 20;
        /// Windows' list of all processes with what each has read and written, in a single question.
        public static List<One> All()
        {
            int got, st; while (true) { if (mem == IntPtr.Zero) mem = Marshal.AllocHGlobal(room); st = NtQuerySystemInformation(5, mem, room, out got); if (st != unchecked((int)0xC0000004) || room > 64 << 20) break; Marshal.FreeHGlobal(mem); mem = IntPtr.Zero; room = Math.Max(room * 2, got + 65536); }
            var l = new List<One>(); if (st != 0) return l; long end = mem.ToInt64() + got; var p = mem;
            while (p.ToInt64() + 256 <= end)
            {
                int next = Marshal.ReadInt32(p); uint pid = (uint)Marshal.ReadInt64(p, 80); int len = (ushort)Marshal.ReadInt16(p, 56); var s = Marshal.ReadIntPtr(p, 64); if (pid != 0) l.Add(new One { Pid = pid, Born = Marshal.ReadInt64(p, 32), Parent = (uint)Marshal.ReadInt64(p, 88), Exe = s == IntPtr.Zero || len == 0 ? "" : Marshal.PtrToStringUni(s, len / 2), In = Marshal.ReadInt64(p, 232), Out = Marshal.ReadInt64(p, 240) });
                if (next <= 0) break; p += next;
            }
            return l;
        }
        class Live { public IntPtr H; public string Id, App; public DateTime Begun; public long Born, In = -1, Out = -1; }
        static readonly Dictionary<uint, Live> live = new Dictionary<uint, Live>(); static readonly Dictionary<string, double[]> now = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); static NetApps.Book book; static readonly object gate = new object(); static readonly Stopwatch clock = new Stopwatch(); static DateTime saved = DateTime.Now; static bool busy; static int skip; public static int Watchers, Rounds;
        static string FileName { get { return Path.Combine(Cfg.Data, "diskapps.ini"); } }
        static bool Wanted { get { return Watchers > 0 || Cfg.B("finder.io_apps", true) && DiskIO.Shown; } }

        /// Once a second; every five seconds is enough while nobody looks.
        public static async void Tick() { if (busy || Cfg.B("debug.demo") || !Wanted || ++skip < (Watchers > 0 ? 1 : 5)) return; skip = 0; busy = true; try { await Task.Run(() => Log.Try("disk per app", Sample)); } finally { busy = false; } }
        static void Count(Live v, long i, long o, double dt, DateTime t)
        {
            if (v.In >= 0 && dt > 0 && i + o > v.In + v.Out) { double[] r; if (!now.TryGetValue(v.App, out r)) now[v.App] = r = new double[2]; r[0] += Math.Max(0, i - v.In) / dt; r[1] += Math.Max(0, o - v.Out) / dt; } if (i + o > 0 && (i != v.In || o != v.Out)) book.Take(t, v.Id, v.Begun, v.App, i, o); v.In = i; v.Out = o;
        }
        static void Bury(uint pid, Live v, double dt, DateTime t) { IO c; if (v.H != IntPtr.Zero) { if (GetProcessIoCounters(v.H, out c)) Count(v, (long)c.r, (long)c.w, dt, t); N.CloseHandle(v.H); } book.Last.Remove(v.Id); live.Remove(pid); } // it has ended: that was its last word
        static void Sample()
        {
            var all = new Dictionary<uint, One>(); foreach (var o in All()) all[o.Pid] = o; if (all.Count == 0) return; var born = new Dictionary<uint, string>(); foreach (var o in all.Values) { Live v; if (!live.TryGetValue(o.Pid, out v) || v.Born != o.Born) born[o.Pid] = Owner(o, all); } // whose they are takes longest, so it is asked before the lock
            List<string> next; lock (gate)
            {
                if (book == null) { Ini i = null; Log.Try("disk per app", () => i = Ini.Load(FileName)); book = i == null ? new NetApps.Book() : NetApps.Book.Of(i); }
                double dt = clock.IsRunning ? Math.Max(0.2, clock.Elapsed.TotalSeconds) : 0; clock.Restart(); now.Clear(); var t = DateTime.Now;
                foreach (var x in live.ToList()) { One o; if (!all.TryGetValue(x.Key, out o) || o.Born != x.Value.Born) Bury(x.Key, x.Value, dt, t); }
                foreach (var o in all.Values) { Live v; if (!live.TryGetValue(o.Pid, out v)) { v = live[o.Pid] = new Live { Born = o.Born, Id = o.Pid + "." + o.Born, App = born[o.Pid], H = o.Pid > 4 ? OpenProcess(0x1000, false, o.Pid) : IntPtr.Zero }; v.Begun = o.Pid == 4 ? Usage.Boot : o.Born > 0 ? DateTime.FromFileTime(o.Born) : DateTime.MinValue; } Count(v, o.In, o.Out, dt, t); }
                book.Turn(t); if (!Popup.Offscreen && (t - saved).TotalSeconds >= 60) Store(); next = book.Sum.Where(s => s.Value[0] + s.Value[1] >= 1024 && !NetApps.Named(s.Key)).OrderByDescending(s => s.Value[0] + s.Value[1]).Take(8).Select(s => s.Key).ToList();
            }
            Rounds++; foreach (var f in next) NetApps.NameOf(f); // a few names at a time, so that the panel has them when it opens
        }
        static void Store() { saved = DateTime.Now; var here = new HashSet<string>(live.Values.Select(v => v.Id)); foreach (var k in book.Last.Keys.Where(k => !here.Contains(k)).ToList()) book.Last.Remove(k); Log.Try("disk per app", () => book.ToIni().Save(FileName)); }
        public static void Save() { if (!Popup.Offscreen && System.Threading.Monitor.TryEnter(gate, 500)) try { if (book != null) Store(); } finally { System.Threading.Monitor.Exit(gate); } }

        static string Owner(One p, Dictionary<uint, One> all)
        {
            for (int n = 0; n < 6 && string.Equals(p.Exe, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase); n++) { One q; if (!all.TryGetValue(p.Parent, out q) || q.Pid == p.Pid || q.Born > p.Born) break; p = q; } var f = p.Pid <= 4 ? null : N.ProcessPath(p.Pid) ?? PathOf(p.Pid); return string.IsNullOrEmpty(f) || f.IndexOf('\\') < 0 /* Registry, memory compression */ ? NetApps.Win : NetApps.Of(f);
        }
        static Dictionary<string, string> letters;
        /// The file of a process that may not be opened, such as a virus scanner. Windows tells the name, though not with a drive letter.
        public static string PathOf(uint pid)
        {
            var text = Marshal.AllocHGlobal(2048); var q = Marshal.AllocHGlobal(24); try
            {
                Marshal.WriteInt64(q, 0, pid); Marshal.WriteInt64(q, 8, 0); Marshal.WriteInt16(q, 10, 2046); Marshal.WriteIntPtr(q, 16, text); int got; if (NtQuerySystemInformation(88, q, 24, out got) != 0) return null; int len = (ushort)Marshal.ReadInt16(q, 8); return len == 0 ? null : Plain(Marshal.PtrToStringUni(text, len / 2));
            }
            finally { Marshal.FreeHGlobal(q); Marshal.FreeHGlobal(text); }
        }
        static string Plain(string f)
        {
            if (letters == null || !letters.Keys.Any(k => f.StartsWith(k, StringComparison.OrdinalIgnoreCase))) { var m = new Dictionary<string, string>(); for (char c = 'A'; c <= 'Z'; c++) { var s = new StringBuilder(512); if (QueryDosDevice(c + ":", s, 512) > 0) m[s + "\\"] = c + ":\\"; } letters = m; }
            var h = letters.FirstOrDefault(k => f.StartsWith(k.Key, StringComparison.OrdinalIgnoreCase)); return h.Key == null ? f : h.Value + f.Substring(h.Key.Length);
        }
        /// What one program file has read and written today.
        public static long[] Did(string path) { long[] s; lock (gate) return book != null && book.Sum.TryGetValue(path, out s) ? new[] { s[0], s[1] } : new long[2]; }
        static string Since { get { var b = book; return b == null ? "" : b.Since; } }
        public static List<NetApps.Used> Today()
        {
            if (Cfg.B("debug.demo")) return new List<NetApps.Used> { new NetApps.Used { Name = "Browser", Down = 5230L << 20, Up = 2140L << 20, DownNow = 3.1e6, UpNow = 9.4e5 }, new NetApps.Used { Name = "Photo editor", Down = 3100L << 20, Up = 1220L << 20, DownNow = 1.8e7, UpNow = 6.2e6 }, new NetApps.Used { Name = "Cloud drive", Down = 890L << 20, Up = 1410L << 20, UpNow = 2.2e5 }, new NetApps.Used { Name = "Windows", Down = 960L << 20, Up = 610L << 20, DownNow = 4e4, UpNow = 7e4 }, new NetApps.Used { Name = "Music", Down = 210L << 20, Up = 12L << 20 } };
            var raw = new List<NetApps.Used>(); lock (gate) { if (book != null) foreach (var s in book.Sum) if (s.Value[0] + s.Value[1] >= 1024) { double[] r; now.TryGetValue(s.Key, out r); raw.Add(new NetApps.Used { Path = s.Key, Down = s.Value[0], Up = s.Value[1], DownNow = r == null ? 0 : r[0], UpNow = r == null ? 0 : r[1] }); } } return NetApps.Together(raw);
        }
        public static FrameworkElement List(Popup p)
        {
            return NetApps.List(p, new NetApps.Kind { Key = "finder.io_appsnow", Title = "Read and written by each app", Nothing = "Nothing is reading or writing right now", Glyph = 0xEDA2, Able = true, Today = Today, Since = () => Since, Watch = n => Watchers += n, Note = "Everything a program reads and writes is counted, also from memory or to another program, so the sum can be higher than that of the drives.",
                ReadFirst = true, SignIn = "R", SignOut = "W", In = DiskIO.ReadColor, Out = DiskIO.WriteColor });
        }
    }
}
