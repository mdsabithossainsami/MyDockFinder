// Which program used how much of the network today. Windows counts the bytes of every process itself (since Windows 11 24H2);
// DockFinder only asks for that counter. No administrator rights, no driver, and nobody sees what is sent or where to.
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
using System.Windows.Threading;
using Windows.Networking.Connectivity;

namespace DockFinder
{
    public static class NetApps
    {
        public class Used { public string Name, Path; public long Down, Up; public double DownNow, UpNow; public long All { get { return Down + Up; } } }
        [StructLayout(LayoutKind.Sequential)] struct NET { public ulong In, Out; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int kind, out NET v, int size, out int got);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid); [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long start, out long end, out long k, out long u); [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PROC { public uint size, usage, pid; public IntPtr heap; public uint module, threads, parent; public int pri; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint pid); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32First(IntPtr s, ref PROC p); [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32Next(IntPtr s, ref PROC p);
        const int Counters = 114;
        static bool Ask(IntPtr h, out long i, out long o) { NET v; int got; bool ok = NtQueryInformationProcess(h, Counters, out v, 16, out got) == 0; i = (long)v.In; o = (long)v.Out; return ok; }
        static int able = -1; /// Does this Windows count for each process?
        public static bool Able { get { if (able < 0) { long a, b; able = Ask(GetCurrentProcess(), out a, out b) ? 1 : 0; } return able == 1; } }

        /// Sums per program for one day. "Last" is what each process had counted when it was looked at last.
        public class Book
        {
            public string Day = "", Since = ""; public readonly Dictionary<string, long[]> Sum = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase); public readonly Dictionary<string, long[]> Last = new Dictionary<string, long[]>();
            public void Turn(DateTime now) { var d = now.ToString("yyyy-MM-dd"); if (d == Day) return; Day = d; Since = ""; Sum.Clear(); }
            /// id = process and its start; begun = when it started. What an unknown process did before today cannot be told apart, so it begins at zero.
            public void Take(DateTime now, string id, DateTime begun, string app, long i, long o)
            {
                Turn(now); long[] l; long di, dn; if (Last.TryGetValue(id, out l) && i >= l[0] && o >= l[1]) { di = i - l[0]; dn = o - l[1]; } else if (begun.Date == now.Date) { di = i; dn = o; } else { di = dn = 0; if (i + o > 0 && Since == "") Since = now.ToString("HH:mm"); }
                Last[id] = new[] { i, o }; if (di + dn <= 0) return; long[] s; if (!Sum.TryGetValue(app, out s)) Sum[app] = s = new long[2]; s[0] += di; s[1] += dn;
            }
            public Ini ToIni() { var n = new Ini(); n.Set("day", "date", Day); n.Set("day", "since", Since); var a = n.Sec("app", true); int k = 0; foreach (var s in Sum) a.Items.Add(new KeyValuePair<string, string>((++k).ToString(), s.Value[0] + ";" + s.Value[1] + ";" + s.Key)); var p = n.Sec("process", true); foreach (var l in Last) if (l.Value[0] + l.Value[1] > 0) p.Items.Add(new KeyValuePair<string, string>(l.Key, l.Value[0] + ";" + l.Value[1])); return n; }
            public static Book Of(Ini n)
            {
                var b = new Book { Day = n.Get("day", "date", ""), Since = n.Get("day", "since", "") }; Func<string, int, string[]> cut = (s, c) => { var p = s.Split(new[] { ';' }, c); long q; return p.Length == c && long.TryParse(p[0], out q) && long.TryParse(p[1], out q) ? p : null; };
                var a = n.Sec("app"); if (a != null) foreach (var i in a.Items) { var p = cut(i.Value, 3); if (p != null) b.Sum[p[2]] = new[] { long.Parse(p[0]), long.Parse(p[1]) }; } a = n.Sec("process"); if (a != null) foreach (var i in a.Items) { var p = cut(i.Value, 2); if (p != null) b.Last[i.Key] = new[] { long.Parse(p[0]), long.Parse(p[1]) }; } return b;
            }
        }
        class Live { public IntPtr H; public string Id, App; public DateTime Begun; public long In, Out; }
        static readonly Dictionary<uint, Live> live = new Dictionary<uint, Live>(); static readonly Dictionary<string, double[]> now = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); static Book book; static readonly object gate = new object(); static readonly Stopwatch clock = new Stopwatch(); static DateTime saved = DateTime.Now; static bool busy; static int skip; public static int Watchers;
        static string FileName { get { return Path.Combine(Cfg.Data, "netapps.ini"); } }
        static bool Wanted { get { return Watchers > 0 || Cfg.B("finder.net_apps", true) && BarItem.Of("fin.netm").Pos > 0; } }

        public static async void Tick()
        {
            if (busy || Cfg.B("debug.demo") || !Wanted || !Able || ++skip < (Watchers > 0 ? 1 : 3)) return; skip = 0; busy = true; try { await Task.Run(() => Log.Try("network per app", Sample)); } finally { busy = false; }
        }
        static void Sample()
        {
            lock (gate)
            {
                if (book == null) { Ini i = null; Log.Try("network per app", () => i = Ini.Load(FileName)); book = i == null ? new Book() : Book.Of(i); } double dt = clock.IsRunning ? Math.Max(0.2, clock.Elapsed.TotalSeconds) : 0; clock.Restart(); now.Clear();
                var all = new Dictionary<uint, PROC>(); var s = CreateToolhelp32Snapshot(2, 0); if (s == new IntPtr(-1)) return; try { var p = new PROC { size = (uint)Marshal.SizeOf(typeof(PROC)) }; if (Process32First(s, ref p)) do all[p.pid] = p; while (Process32Next(s, ref p)); } finally { N.CloseHandle(s); }
                foreach (var p in all.Values) if (p.pid > 4 && !live.ContainsKey(p.pid)) { var v = new Live(); live[p.pid] = v; v.H = OpenProcess(0x1000, false, p.pid); if (v.H == IntPtr.Zero) continue; long b, e, k, u; if (!GetProcessTimes(v.H, out b, out e, out k, out u)) b = 0; v.Begun = b == 0 ? DateTime.MinValue : DateTime.FromFileTime(b); v.Id = p.pid + "." + b; v.App = Owner(p, all); v.In = v.Out = -1; }
                var t = DateTime.Now; foreach (var x in live.ToList())
                {
                    var v = x.Value; long i, o; if (v.H != IntPtr.Zero && Ask(v.H, out i, out o)) { if (v.In >= 0 && dt > 0 && i + o > v.In + v.Out) { double[] r; if (!now.TryGetValue(v.App, out r)) now[v.App] = r = new double[2]; r[0] += (i - v.In) / dt; r[1] += (o - v.Out) / dt; } if (i + o > 0 && (i != v.In || o != v.Out)) book.Take(t, v.Id, v.Begun, v.App, i, o); v.In = i; v.Out = o; }
                    if (!all.ContainsKey(x.Key)) { if (v.H != IntPtr.Zero) { N.CloseHandle(v.H); book.Last.Remove(v.Id); } live.Remove(x.Key); } // it has ended: that was its last word
                }
                book.Turn(t); if ((t - saved).TotalSeconds >= 60) Store();
            }
        }
        static void Store() { saved = DateTime.Now; var here = new HashSet<string>(live.Values.Where(v => v.Id != null).Select(v => v.Id)); foreach (var k in book.Last.Keys.Where(k => !here.Contains(k)).ToList()) book.Last.Remove(k); Log.Try("network per app", () => book.ToIni().Save(FileName)); }
        public static void Save() { if (!Popup.Offscreen && System.Threading.Monitor.TryEnter(gate, 500)) try { if (book != null) Store(); } finally { System.Threading.Monitor.Exit(gate); } }

        public const string Win = "*windows";
        /// The program a process belongs to. A web view works for the program that opened it; Windows' own helpers count as one.
        static string Owner(PROC p, Dictionary<uint, PROC> all)
        {
            for (int n = 0; n < 6 && string.Equals(p.exe, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase); n++) { PROC q; if (!all.TryGetValue(p.parent, out q) || q.pid == p.pid) break; p = q; }
            var f = N.ProcessPath(p.pid); if (string.IsNullOrEmpty(f)) return Win; return Of(f);
        }
        static readonly string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        public static string Of(string path) { return path.StartsWith(windir, StringComparison.OrdinalIgnoreCase) && !path.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) ? Win : path; }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> names = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string NameOf(string app)
        {
            if (app == Win) return "Windows"; return names.GetOrAdd(app, f =>
            {
                string n = null; var m = System.Text.RegularExpressions.Regex.Match(f, @"\\WindowsApps\\([^\\_]+)_[^\\]*__([^\\_]+)\\", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (m.Success) { var a = AppList.All().FirstOrDefault(x => x.Id.StartsWith(m.Groups[1].Value + "_" + m.Groups[2].Value + "!", StringComparison.OrdinalIgnoreCase)); if (a != null) n = a.Name; }
                if (n == null) try { var v = FileVersionInfo.GetVersionInfo(f); n = string.IsNullOrWhiteSpace(v.FileDescription) ? v.ProductName : v.FileDescription; } catch { } return string.IsNullOrWhiteSpace(n) ? Path.GetFileNameWithoutExtension(f) : n.Trim();
            });
        }
        /// Everything that goes through Dhaal is counted at the program that wanted it; Dhaal would only show all of it a second time.
        static bool Between(string app) { return app.EndsWith("\\dhaal.exe", StringComparison.OrdinalIgnoreCase) && (Shield.Now == Shield.State.On || Shield.Now == Shield.State.Off); }
        /// What one program file has received today.
        public static long Came(string path) { long[] s; lock (gate) return book != null && book.Sum.TryGetValue(path, out s) ? s[0] : 0; }
        public static string Since { get { var b = book; return b == null ? "" : b.Since; } } // asked by the panel itself, which must never wait for a count
        public static bool Named(string app) { return app == Win || names.ContainsKey(app); }
        public static List<Used> Today()
        {
            if (Cfg.B("debug.demo")) return new List<Used> { new Used { Name = "Browser", Down = 1310L << 20, Up = 96L << 20, DownNow = 2.4e6, UpNow = 8e4 }, new Used { Name = "Messages", Down = 240L << 20, Up = 71L << 20, DownNow = 9e3, UpNow = 3e4 }, new Used { Name = "Music", Down = 188L << 20, Up = 4L << 20 }, new Used { Name = "Cloud drive", Down = 61L << 20, Up = 38L << 20 }, new Used { Name = "Windows", Down = 44L << 20, Up = 3L << 20 } };
            var raw = new List<Used>(); lock (gate) { if (book != null) foreach (var s in book.Sum) if (!Between(s.Key)) { double[] r; now.TryGetValue(s.Key, out r); raw.Add(new Used { Path = s.Key, Down = s.Value[0], Up = s.Value[1], DownNow = r == null ? 0 : r[0], UpNow = r == null ? 0 : r[1] }); } }
            return Together(raw);
        }
        /// Several files of one program are one line.
        public static List<Used> Together(List<Used> raw)
        {
            return raw.GroupBy(u => NameOf(u.Path)).Select(g => new Used { Name = g.Key, Path = g.OrderByDescending(u => u.All).First().Path == Win ? null : g.OrderByDescending(u => u.All).First().Path, Down = g.Sum(u => u.Down), Up = g.Sum(u => u.Up), DownNow = g.Sum(u => u.DownNow), UpNow = g.Sum(u => u.UpNow) }).OrderByDescending(u => u.All).ToList();
        }
        /// Older Windows: its own data-use list, which it brings up to date about once an hour.
        static async Task<List<Used>> ByWindows()
        {
            var d = new Dictionary<string, Used>(); var any = new NetworkUsageStates { Roaming = TriStates.DoNotCare, Shared = TriStates.DoNotCare };
            foreach (var p in NetworkInformation.GetConnectionProfiles()) try { foreach (var a in await p.GetAttributedNetworkUsageAsync(new DateTimeOffset(DateTime.Today), DateTimeOffset.Now, any)) { var n = string.IsNullOrEmpty(a.AttributionName) ? a.AttributionId : a.AttributionName; if (string.IsNullOrEmpty(n)) continue; if (n.IndexOf('\\') >= 0) n = Path.GetFileNameWithoutExtension(n); else if (n.IndexOf('_') > 0) n = n.Split('_')[0]; Used u; if (!d.TryGetValue(n, out u)) d[n] = u = new Used { Name = n }; u.Down += (long)a.BytesReceived; u.Up += (long)a.BytesSent; } } catch (Exception e) { Log.Write("network per app: " + e.Message); }
            return d.Values.Where(u => u.All > 0).OrderByDescending(u => u.All).ToList();
        }

        /// The list for the speed panel: today, or what each program does right now. The disk panel shows the same kind of list with its own numbers.
        public class Kind { public string Key, Title, Nothing, Note = "", SignIn, SignOut; public int Glyph; public bool Able, ReadFirst; public Func<List<Used>> Today; public Func<string> Since; public Action<int> Watch; public Color In, Out; }
        public static FrameworkElement List(Popup p) { return List(p, new Kind { Key = "finder.net_appsnow", Title = "Used by each app", Nothing = "Nothing is using the network right now", Glyph = 0xE774, Able = Able, Today = Today, Since = () => Since, Watch = n => Watchers += n, SignIn = "↓", SignOut = "↑", In = Color.FromRgb(10, 132, 255), Out = Color.FromRgb(48, 209, 88) }); }
        public static FrameworkElement List(Popup p, Kind k)
        {
            bool nowOnly = Cfg.B(k.Key), all = false, busy2 = false; var rows = new StackPanel(); var foot = UI.Text("", 11, Look.Fg2B); foot.TextWrapping = TextWrapping.Wrap; foot.Margin = new Thickness(2, 6, 2, 0); var head = new Border(); var sc = UI.Scroll(rows); sc.MaxHeight = 236; Action fill = null;
            Func<string, bool, UIElement> tab = (t, on) => { var x = UI.Text(Lang.T(t), 11, on ? Brushes.White : Look.FgB, FontWeights.SemiBold); var b = UI.Hover(x, () => { if ((t == "Right now") == nowOnly) return; nowOnly = !nowOnly; Cfg.Set(k.Key, nowOnly, false); fill(); }, 6, new Thickness(8, 2, 8, 3)); if (on) { b.Background = Look.AccentB; b.MouseLeave += (s, e) => b.Background = Look.AccentB; } return b; };
            Func<string, string, Color, UIElement> num = (sg, s, c) => { var a = UI.Text(s, 11.5, null, FontWeights.SemiBold); a.Width = nowOnly ? 62 : 54; a.TextAlignment = TextAlignment.Right; return UI.Row(UI.Text(sg, 11.5, Look.Br(c), FontWeights.Bold).M(5), a); };
            Action<List<Used>> show = l =>
            {
                head.Child = UI.Split(UI.Text(Lang.T(k.Title), 11, Look.Fg2B, FontWeights.SemiBold), UI.Row(tab("Today", !nowOnly), tab("Right now", nowOnly))); rows.Children.Clear(); if (nowOnly) l = l.Where(u => u.DownNow + u.UpNow >= 50).OrderByDescending(u => u.DownNow + u.UpNow).ToList(); else l = l.Where(u => u.All >= 1024).ToList(); int most = all ? 60 : 6;
                double top = l.Count == 0 ? 1 : nowOnly ? l[0].DownNow + l[0].UpNow : l[0].All; foreach (var u in l.Take(most))
                {
                    var n = UI.Text(u.Name, 12); n.MaxWidth = 92; n.HorizontalAlignment = HorizontalAlignment.Left; n.TextTrimming = TextTrimming.CharacterEllipsis; n.ToolTip = u.Name; var ic = u.Path != null && File.Exists(u.Path) ? (UIElement)new Image { Source = Icons.OfFile(u.Path), Width = 17, Height = 17 } : new Border { Width = 17, Height = 17, Child = UI.Glyph(u.Name == "Windows" ? 0xE713 : k.Glyph, 14) };
                    var o = num(k.SignOut, nowOnly ? Sys.Rate(u.UpNow) : Usage.Size(u.Up), k.Out); var i = num(k.SignIn, nowOnly ? Sys.Rate(u.DownNow) : Usage.Size(u.Down), k.In); var line = UI.Split(UI.Row(ic, n.M(7)), k.ReadFirst ? UI.Row(i, o) : UI.Row(o, i)); double part = (nowOnly ? u.DownNow + u.UpNow : u.All) / Math.Max(1, top); rows.Children.Add(UI.Col(line, new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Look.AccentB, Opacity = 0.55, Width = Math.Max(3, 255 * part), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0) }).M(2, 3, 2, 3));
                }
                if (l.Count > most) rows.Children.Add(UI.Hover(UI.Text(string.Format(Lang.T("{0} more"), l.Count - most), 12, Look.AccentInk), () => { all = true; fill(); }, 5, new Thickness(4, 3, 4, 3))); if (l.Count == 0) rows.Children.Add(UI.Text(Lang.T(nowOnly ? k.Nothing : "Still counting…"), 12, Look.Fg2B).M(2, 4, 0, 4));
                var since = k.Able ? k.Since() : ""; foot.Text = !k.Able ? Lang.T("Windows brings this list up to date about once an hour.") : since != "" ? string.Format(Lang.T("Programs that were already open are counted from {0} on."), since) : ""; if (k.Note != "") foot.Text += (foot.Text == "" ? "" : " ") + Lang.T(k.Note); foot.Visibility = foot.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            };
            List<Used> win = null; fill = async () => { if (busy2) return; busy2 = true; try { if (k.Able || Cfg.B("debug.demo")) show(await Task.Run(k.Today)); else { if (win == null) show(win = await ByWindows()); else show(win); } } catch (Exception e) { Log.Write("network per app", e); } finally { busy2 = false; } };
            show(new List<Used>()); fill(); k.Watch(1); var t2 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; t2.Tick += (s, e) => { if (!rows.IsMouseOver || nowOnly) fill(); }; t2.Start(); p.Closed += (s, e) => { k.Watch(-1); t2.Stop(); }; return UI.Card(UI.Col(head, sc.M(0, 5, 0, 0), foot), 9);
        }
    }
}
