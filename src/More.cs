// Smaller helpers: microphone and camera in use, lyrics, sorting folders, ejecting drives, timed shutdown, Bluetooth notices, saved looks.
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
using Microsoft.Win32;

namespace DockFinder
{
    // ------------------------------------------------------------------ who is listening or watching
    /// Windows writes down which program holds the microphone or the camera (Settings > Privacy shows the same list). Only read here.
    public static class InUse
    {
        public static List<string> Mic = new List<string>(), Cam = new List<string>(); public static event Action Changed; static string last = ""; static int n;
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        public static bool Any { get { return Mic.Count + Cam.Count > 0; } }
        public static bool On { get { return Cfg.I("finder.inuse", 4) > 0; } }
        public static List<string> Read(string what)
        {
            var l = new List<string>(); using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + what)) if (k != null) { Take(k, l, false); using (var q = k.OpenSubKey("NonPackaged")) if (q != null) Take(q, l, true); } return l.Distinct().ToList();
        }
        static void Take(RegistryKey k, List<string> l, bool file)
        {
            long boot = DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64()).ToFileTimeUtc();
            foreach (var s in k.GetSubKeyNames()) using (var q = k.OpenSubKey(s))
                {
                    if (s == "NonPackaged" || q == null) continue; object a = q.GetValue("LastUsedTimeStart"), b = q.GetValue("LastUsedTimeStop"); if (!(a is long) || !(b is long) || (long)b != 0 || (long)a < boot) continue; // an entry from before the last start is a leftover
                    if (file) { var p = s.Replace('#', '\\'); var name = Path.GetFileNameWithoutExtension(p); var run = Process.GetProcessesByName(name); bool alive = run.Length > 0; foreach (var r in run) r.Dispose(); if (!alive) continue; string d = null; try { d = FileVersionInfo.GetVersionInfo(p).FileDescription; } catch { } l.Add(string.IsNullOrWhiteSpace(d) ? name : d.Trim()); }
                    else { var app = AppList.All().FirstOrDefault(x => x.Id.StartsWith(s + "!", StringComparison.OrdinalIgnoreCase)); l.Add(app != null ? app.Name : s.Split('_')[0]); }
                }
        }
        static bool busy;
        public static async void Tick()
        {
            if (!On && BarItem.Of("fin.mic").Pos <= 0 || busy || ++n % 2 != 0) return; busy = true; try { var r = await Task.Run(() => { List<string> a = null, b = null; Log.Try("in use", () => { a = Read("microphone"); b = Read("webcam"); }); return new[] { a ?? new List<string>(), b ?? new List<string>() }; }); Mic = r[0]; Cam = r[1]; var k = string.Join("|", Mic) + "#" + string.Join("|", Cam); if (k != last) { last = k; if (Changed != null) Changed(); } } finally { busy = false; }
        }
        public static string Tip { get { var l = new List<string>(); if (Mic.Count > 0) l.Add(Lang.T("Microphone") + ": " + string.Join(", ", Mic)); if (Cam.Count > 0) l.Add(Lang.T("Camera") + ": " + string.Join(", ", Cam)); return string.Join("\n", l); } }
        public static void Open(int x, int y, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; Action fill = () =>
            {
                var c = new StackPanel { Margin = new Thickness(10), Width = 260 }; Action<string, int, uint, List<string>> part = (t, g, col, l) => { if (l.Count == 0) return; c.Children.Add(UI.Text(Lang.T(t), 11, Look.Fg2B, FontWeights.SemiBold).M(6, 4, 0, 3)); foreach (var a in l) c.Children.Add(UI.Row(new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Look.Br(Color.FromRgb((byte)(col >> 16), (byte)(col >> 8), (byte)col)), Child = UI.Glyph(g, 12, Brushes.White) }, UI.Text(a, 13).M(9)).M(6, 3, 0, 3)); };
                part("Microphone in use", 0xE720, 0xFF9500, Mic); part("Camera in use", 0xE722, 0x28C840, Cam); if (!Any) c.Children.Add(UI.Text(Lang.T("Nobody uses the microphone or the camera."), 12, Look.Fg2B).M(6, 4)); c.Children.Add(UI.Line()); c.Children.Add(UI.Split(UI.Text(Lang.T("Mute the microphone"), 13), new Toggle(Audio.Muted(1), b => Audio.Mute(b, 1))).M(6, 2, 4, 4)); foreach (var q in new[] { new[] { "Microphone access", "ms-settings:privacy-microphone" }, new[] { "Camera access", "ms-settings:privacy-webcam" } }) c.Children.Add(UI.Hover(UI.Text(Lang.T(q[0]) + "…", 13), () => { p.Close(); Tracker.Launch(q[1]); }, 5, new Thickness(6, 4, 6, 4))); p.Content = c;
            }; fill(); Changed += fill; p.Closed += (s, e) => Changed -= fill; p.ShowAt(x, y);
        }
    }

    // ------------------------------------------------------------------ lyrics in the bar (off until switched on)
    /// Title and artist of the song that plays go to lrclib.net, a free collection of timed lyrics. Nothing is sent while this is off.
    public static class Lyrics
    {
        public static string Line = ""; public static event Action Changed; static string key = ""; static List<KeyValuePair<double, string>> rows; static DispatcherTimer t; static readonly Dictionary<string, List<KeyValuePair<double, string>>> had = new Dictionary<string, List<KeyValuePair<double, string>>>();
        public static bool On { get { return Cfg.I("finder.lyrics") > 0; } }
        public static void Tick() { if (!On) { if (t != null) t.Stop(); Say(""); return; } if (t == null) { t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; t.Tick += (s, e) => Now(); } if (!t.IsEnabled) t.Start(); }
        static void Say(string s) { if (s == Line) return; Line = s; if (Changed != null) Changed(); }
        static void Now()
        {
            if (!Media.Any || Media.Title == "") { Say(""); return; } var k = Media.Title + "\n" + Media.Artist; if (k != key) { key = k; rows = null; Say(""); if (had.ContainsKey(k)) rows = had[k]; else Fetch(k, Media.Title, Media.Artist, Media.Length); }
            if (rows == null || !Media.Playing && Line == "") return; Say(At(rows, Media.At + 0.15));
        }
        public static string At(List<KeyValuePair<double, string>> r, double sec) { var s = ""; foreach (var x in r) { if (x.Key > sec) break; s = x.Value; } return s; }
        public static List<KeyValuePair<double, string>> Parse(string lrc)
        {
            var l = new List<KeyValuePair<double, string>>(); foreach (var line in (lrc ?? "").Split('\n')) { var m = Regex.Matches(line, @"\[(\d+):(\d+(?:\.\d+)?)\]"); if (m.Count == 0) continue; var tx = line.Substring(m[m.Count - 1].Index + m[m.Count - 1].Length).Trim(); foreach (Match q in m) l.Add(new KeyValuePair<double, string>(int.Parse(q.Groups[1].Value) * 60 + double.Parse(q.Groups[2].Value, CultureInfo.InvariantCulture), tx)); } return l.OrderBy(x => x.Key).ToList();
        }
        /// "Artist - Song (Official Video)" from a browser becomes artist and song.
        public static string[] Clean(string title, string artist)
        {
            title = Regex.Replace(title, @"[\(\[【][^\)\]】]*(official|video|audio|lyric|visuali[sz]er|remaster|hd|4k|mv)[^\)\]】]*[\)\]】]", "", RegexOptions.IgnoreCase).Trim(); artist = Regex.Replace(artist, @"( - Topic|VEVO)$", "", RegexOptions.IgnoreCase).Trim(); int i = title.IndexOf(" - "); if (i > 0) { artist = title.Substring(0, i).Trim(); title = title.Substring(i + 3).Trim(); } return new[] { title, artist };
        }
        static async void Fetch(string k, string title, string artist, double len)
        {
            var c = Clean(title, artist); if (c[1] == "") return; var got = await Task.Run(() =>
            {
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; using (var w = new WebClient { Encoding = Encoding.UTF8 }) { w.Headers[HttpRequestHeader.UserAgent] = "DockFinder"; var j = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8 << 20 }.DeserializeObject(w.DownloadString("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(c[0]) + "&artist_name=" + Uri.EscapeDataString(c[1]))) as object[]; if (j == null) return null; Func<Dictionary<string, object>, string, object> G = (d, n) => { object v; return d.TryGetValue(n, out v) ? v : null; }; var best = j.OfType<Dictionary<string, object>>().Where(d => !string.IsNullOrEmpty(G(d, "syncedLyrics") as string)).OrderBy(d => len <= 0 ? 0 : Math.Abs(Convert.ToDouble(G(d, "duration") ?? 0, CultureInfo.InvariantCulture) - len)).FirstOrDefault(); return best == null ? new List<KeyValuePair<double, string>>() : Parse((string)G(best, "syncedLyrics")); }
                }
                catch (Exception e) { Log.Write("lyrics: " + e.Message); return null; }
            }); if (got == null) return; if (had.Count > 60) had.Clear(); had[k] = got; if (key == k) rows = got;
        }
    }

    // ------------------------------------------------------------------ sort and group a folder, through Explorer's own scripting interface
    public static class FolderSort
    {
        public static readonly string[][] By = { new[] { "Name", "System.ItemNameDisplay" }, new[] { "Date modified", "System.DateModified" }, new[] { "Type", "System.ItemTypeText" }, new[] { "Size", "System.Size" }, new[] { "Creation time", "System.DateCreated" } };
        /// The view of an Explorer window, or of the desktop when h is zero.
        static dynamic Doc(IntPtr h)
        {
            dynamic all = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"))).Windows(); if (h == IntPtr.Zero) { object loc = 0, root = null; int hw = 0; dynamic d = all.FindWindowSW(ref loc, ref root, 8, ref hw, 1); return d == null ? null : d.Document; }
            var title = N.Text(h); dynamic one = null; foreach (dynamic w in all) { if (w == null || new IntPtr((long)w.HWND) != h) continue; if (one == null || title.StartsWith((string)w.LocationName)) one = w; } return one == null ? null : one.Document; // tabs share a window: the title names the one in front
        }
        /// Now: { sorted by, "-" when descending, grouped by, flags }
        public static string[] State(IntPtr h) { dynamic d = Doc(h); if (d == null) return null; var s = (string)d.SortColumns; var m = Regex.Match(s ?? "", @"prop:(-?)([\w\.]+)"); return new[] { m.Groups[2].Value, m.Groups[1].Value, (string)d.GroupBy ?? "", Convert.ToString((object)d.FolderFlags) }; }
        public static void Sort(IntPtr h, string prop, bool down) { dynamic d = Doc(h); if (d != null) d.SortColumns = "prop:" + (down ? "-" : "") + prop + ";"; }
        public static void Group(IntPtr h, string prop) { dynamic d = Doc(h); if (d != null) d.GroupBy = prop; }
        static void Flag(IntPtr h, int f, bool on) { dynamic d = Doc(h); if (d == null) return; int v = Convert.ToInt32((object)d.FolderFlags); d.FolderFlags = on ? v | f : v & ~f; }
        static void Icon(IntPtr h, int px) { dynamic d = Doc(h); if (d == null) return; d.CurrentViewMode = 1; d.IconSize = px; }
        public static List<MI> Menu(IntPtr h)
        {
            var l = new List<MI>(); string[] st = null; Log.Try("folder view", () => st = State(h)); if (st == null) return l; bool down = st[1] == "-", desk = h == IntPtr.Zero; int fl; int.TryParse(st[3], out fl); Func<string, Action, MI> I = (t, a) => new MI(Lang.T(t), () => Log.Try("folder view", a));
            l.Add(new MI(Lang.T("Sort by")) { Sub = () => { var m = By.Select(b => { var i = I(b[0], () => Sort(h, b[1], b[1] == st[0] ? !down : b[1] == "System.DateModified" || b[1] == "System.DateCreated" || b[1] == "System.Size")); i.Check = b[1] == st[0]; return i; }).ToList(); m.Add(MI.Line); var a1 = I("Ascending", () => Sort(h, st[0], false)); a1.Check = !down && st[0] != ""; a1.Off = st[0] == ""; var a2 = I("Descending", () => Sort(h, st[0], true)); a2.Check = down; a2.Off = st[0] == ""; m.Add(a1); m.Add(a2); return m; } });
            if (!desk) l.Add(new MI(Lang.T("Group by")) { Sub = () => { var no = I("None", () => Group(h, "System.Null")); no.Check = st[2] == "" || st[2] == "System.Null"; return new[] { no, MI.Line }.Concat(By.Select(b => { var i = I(b[0], () => Group(h, b[1])); i.Check = st[2] == b[1]; return i; })).ToList(); } });
            else { l.Add(new MI(Lang.T("Icon size")) { Sub = () => new List<MI> { I("Large icons", () => Icon(h, 96)), I("Medium icon", () => Icon(h, 48)), I("Small icons", () => Icon(h, 32)) } }); var a = I("Icons are arranged automatically", () => Flag(h, 1, (fl & 1) == 0)); a.Check = (fl & 1) != 0; var g = I("Align icons to the grid", () => Flag(h, 4, (fl & 4) == 0)); g.Check = (fl & 4) != 0; l.Add(a); l.Add(g); } return l;
        }
    }

    // ------------------------------------------------------------------ USB sticks and disks
    public static class Ejector
    {
        public static List<string> Letters() { var l = new List<string>(); foreach (var d in DriveInfo.GetDrives()) try { var c = d.Name.Substring(0, 2); bool usb = Drives.All.Any(q => q.Bus == 7 && q.Letters.Split(' ').Contains(c)); if ((d.DriveType == DriveType.Removable || d.DriveType == DriveType.CDRom || usb) && d.IsReady) l.Add(c); } catch { } return l; }
        static string Name(string c) { try { var v = new DriveInfo(c).VolumeLabel; return (v == "" ? Lang.T("Drive") : v) + " (" + c + ")"; } catch { return c; } }
        /// Same command as "Eject" in Explorer, so Windows itself decides whether it is safe.
        public static void Do(string c)
        {
            Log.Try("eject", () => { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); sh.NameSpace(17).ParseName(c + "\\").InvokeVerb("Eject"); }); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; t.Tick += (s, e) => { t.Stop(); bool still = false; try { still = new DriveInfo(c).IsReady; } catch { } if (still) Osd.Note(0xE88E, c + "  " + Lang.T("is still in use. Close its files and try again.")); }; t.Start();
        }
        public static MI Item() { var l = Letters(); return l.Count == 0 ? null : new MI(Lang.T("Eject Device")) { Sub = () => l.Select(c => new MI(Name(c), () => Do(c))).ToList() }; }
    }

    // ------------------------------------------------------------------ shutdown with updates, shutdown later
    public static class PowerOff
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint InitiateShutdown(string pc, string text, uint wait, uint flags, uint why);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint a, out IntPtr t);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool LookupPrivilegeValue(string pc, string name, out long id);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool off, ref PRIV p, int n, IntPtr a, IntPtr b);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PRIV { public int count; public long id; public int attr; }
        /// Windows has updates that wait for a restart.
        public static bool Updates { get { try { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")) return k != null; } catch { return false; } } }
        /// The right every signed-in user has, but which a program must switch on before it may ask for a shutdown.
        public static bool Allow() { IntPtr t; if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28, out t)) return false; try { long id; if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out id)) return false; var p = new PRIV { count = 1, id = id, attr = 2 }; return AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero) && Marshal.GetLastWin32Error() == 0; } finally { CloseHandle(t); } }
        public static void Install(bool restart) { Allow(); uint r = InitiateShutdown(null, null, 0, (restart ? 4u : 8u) | 0x40u, 0x80000000); if (r != 0) { Log.Write("shutdown with updates: " + r); Sys.Run("shutdown.exe", restart ? "/r /t 0" : "/s /t 0"); } }

        public static DateTime At = DateTime.MinValue; static bool again, told;
        public static bool Waiting { get { return At > DateTime.Now; } }
        public static void Later(int min, bool restart) { At = DateTime.Now.AddMinutes(min); again = restart; told = false; Osd.Note(0xE7E8, Lang.T(restart ? "Restarts at" : "Shuts down at") + " " + Clk.T(At)); }
        public static void Cancel() { At = DateTime.MinValue; }
        /// Kept inside DockFinder instead of "shutdown /t", which would close programs by force and lose open work.
        public static void Tick() { if (At == DateTime.MinValue) return; var left = At - DateTime.Now; if (!told && left.TotalSeconds < 60) { told = true; Osd.Note(0xE7E8, Lang.T(again ? "The PC restarts in one minute." : "The PC shuts down in one minute.") + " " + Lang.T("You can cancel it in the menu at the left of the bar.")); } if (left.TotalSeconds > 0) return; At = DateTime.MinValue; if (!Popup.Quiet) Sys.Run("shutdown.exe", again ? "/r /t 0" : "/s /hybrid /t 0"); }
        public static MI Item()
        {
            if (Waiting) return new MI(Lang.T(again ? "Cancel the restart" : "Cancel the shutdown"), Cancel) { Hint = Clk.T(At) }; Func<int, bool, MI> M = (m, r) => new MI(m < 60 ? m + " " + Lang.T("minutes") : m / 60 + " " + Lang.T(m == 60 ? "hour" : "hours"), () => Later(m, r)); Action<bool> own = r => Ask.Prompt(Lang.T("After how many minutes?"), "45", s => { int v; if (int.TryParse(s, out v) && v > 0 && v < 1441) Later(v, r); });
            return new MI(Lang.T("Shut down later")) { Sub = () => new[] { 15, 30, 60, 120, 180 }.Select(m => M(m, false)).Concat(new[] { new MI(Lang.T("Custom") + "…", () => own(false)), MI.Line, new MI(Lang.T("Restart later")) { Sub = () => new[] { 15, 30, 60, 120 }.Select(m => M(m, true)).Concat(new[] { new MI(Lang.T("Custom") + "…", () => own(true)) }).ToList() } }).ToList() };
        }
    }

    // ------------------------------------------------------------------ "Headphones connected"
    public static class BtWatch
    {
        static readonly List<Windows.Devices.Enumeration.DeviceWatcher> all = new List<Windows.Devices.Enumeration.DeviceWatcher>(); static readonly Dictionary<string, DateTime> said = new Dictionary<string, DateTime>(); static Dispatcher ui;
        public static void Apply()
        {
            foreach (var w in all) try { w.Stop(); } catch { } all.Clear(); if (!Cfg.B("normal.btnotice", true)) return; ui = Dispatcher.CurrentDispatcher; const Windows.Devices.Bluetooth.BluetoothConnectionStatus yes = Windows.Devices.Bluetooth.BluetoothConnectionStatus.Connected;
            foreach (var kind in new Func<string>[] { () => Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromConnectionStatus(yes), () => Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(yes) }) try { var sel = kind(); var w = Windows.Devices.Enumeration.DeviceInformation.CreateWatcher(sel); var names = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(); bool ready = false; w.Added += (s, d) => { names[d.Id] = d.Name; if (ready) Say(d.Name, true); }; w.Updated += (s, d) => { }; w.Removed += (s, d) => { string n; if (names.TryRemove(d.Id, out n) && ready) Say(n, false); }; w.EnumerationCompleted += (s, d) => ready = true; w.Start(); all.Add(w); } catch (Exception ex) { Log.Write("no Bluetooth notices: " + ex.Message); } // a PC without Bluetooth
        }
        public static void Stop() { foreach (var w in all) try { w.Stop(); } catch { } all.Clear(); }
        static void Say(string name, bool on) { if (string.IsNullOrWhiteSpace(name)) return; ui.BeginInvoke(new Action(() => { DateTime t; var k = name + on; if (said.TryGetValue(k, out t) && (DateTime.Now - t).TotalSeconds < 15) return; said[k] = DateTime.Now; Osd.Note(0xE702, name + "\n" + Lang.T(on ? "Connected" : "Disconnected")); })); }
    }

    // ------------------------------------------------------------------ saved looks: colours, glass, icons, clock and calendar in one file
    public static class Looks
    {
        static readonly string[] parts = { "themes", "calendar", "clock", "font" }, extra = { "normal.accentcolor", "normal.accentcustom", "normal.darkmode", "normal.blurvalue", "normal.defaultsize", "normal.maxsize", "normal.iconspace", "normal.dockicoeffect", "normal.iconmask", "visual.gear", "visual.gearspeed", "visual.gearleft", "visual.mark", "visual.markspeed", "finder.wincolor", "finder.logotype", "finder.logocolor", "finder.height", "finder.scale", "finder.darkmode", "finder.spacing" };
        static string FileOf(string name) { return Path.Combine(Themes.Dir, name, "look.ini"); }
        public static List<string> All() { return Directory.Exists(Themes.Dir) ? Directory.GetDirectories(Themes.Dir).Select(Path.GetFileName).Where(n => File.Exists(FileOf(n))).OrderBy(n => n).ToList() : new List<string>(); }
        public static bool Save(string name)
        {
            name = string.Join("", (name ?? "").Split(Path.GetInvalidFileNameChars())).Trim(' ', '.'); if (name == "" || name == "default") return false; var ini = new Ini(); foreach (var s in parts) { var from = Cfg.Raw.Sec(s); if (from != null) ini.Sec(s, true).Items.AddRange(from.Items); } foreach (var k in extra) { var v = Cfg.S(k, null); if (v != null) { var q = k.Split('.'); ini.Set(q[0], q[1], v); } } foreach (var d in new[] { "icons", "dockskin", "clock", "sound" }) Directory.CreateDirectory(Path.Combine(Themes.Dir, name, d)); ini.Save(FileOf(name)); return true;
        }
        public static void Use(string name)
        {
            var ini = Ini.Load(FileOf(name)); foreach (var s in parts) { Cfg.Raw.Sections.RemoveAll(x => x.Name == s); var from = ini.Sec(s); if (from != null) Cfg.Raw.Sections.Add(from); } foreach (var k in extra) { var q = k.Split('.'); var v = ini.Get(q[0], q[1]); if (v != null) Cfg.Set(k, v, false); } Cfg.Flush(); foreach (var k in new[] { "themes.dockicons", "calendar.look", "clock.look", "font.look", "normal.uiscale", "finder.look" }) Cfg.Touch(k);
        }
        /// Takes away the look; pictures the user put beside it stay.
        public static void Forget(string name) { File.Delete(FileOf(name)); var d = Path.Combine(Themes.Dir, name); foreach (var s in Directory.GetDirectories(d)) if (!Directory.EnumerateFileSystemEntries(s).Any()) Directory.Delete(s); if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); }
    }

    // ------------------------------------------------------------------ a newer version? Asked only when the button is pressed.
    public static class Newer
    {
        public const string Page = "https://github.com/mdsabithossainsami/MyDockFinder/releases/latest";
        public static async Task<string> Look2()
        {
            try { var t = await Task.Run(() => { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; using (var w = new WebClient { Encoding = Encoding.UTF8 }) { w.Headers[HttpRequestHeader.UserAgent] = "DockFinder"; return Regex.Match(w.DownloadString("https://api.github.com/repos/mdsabithossainsami/MyDockFinder/releases/latest"), "\"tag_name\"\\s*:\\s*\"v?([\\d\\.]+)").Groups[1].Value; } }); System.Version a, b; return System.Version.TryParse(t, out a) && System.Version.TryParse(App.Version, out b) && a > b ? t : ""; }
            catch (Exception e) { Log.Write("update check: " + e.Message); return null; }
        }
    }
}
