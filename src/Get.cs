// The two sister programs, Dhaal and Satas: opening them, and getting them when they are not on this PC.
// Nothing is fetched before a click. The file comes from the maker's own GitHub release, is compared with
// the checksum GitHub lists for it, and is then handed to Windows like any other download.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace DockFinder
{
    public class Friend
    {
        public const string Maker = "mdsabithossainsami";
        public readonly string Name, About; readonly Regex setup; bool? there; string exe; DateTime looked;
        public Friend(string name, string about, string file) { Name = name; About = about; setup = new Regex(file, RegexOptions.IgnoreCase); }
        public string Page { get { return "https://github.com/" + Maker + "/" + Name; } }
        static string Dir(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

        /// The program file, or null. Looked up again after a few seconds, so a fresh installation is noticed.
        public string Exe
        {
            get
            {
                if (Cfg.B("debug.nofriends")) return null; if (exe != null && File.Exists(exe)) return exe; if ((DateTime.Now - looked).TotalSeconds < 3) return exe = null; looked = DateTime.Now; exe = null;
                foreach (var d in new[] { Path.Combine(Dir(Environment.SpecialFolder.LocalApplicationData), "Programs"), Dir(Environment.SpecialFolder.ProgramFiles), Dir(Environment.SpecialFolder.ProgramFilesX86) }) { var f = Path.Combine(d, Name, Name + ".exe"); if (File.Exists(f)) return exe = f; }
                foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine }) Log.Try("installed programs", () =>
                {
                    using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) if (k != null) foreach (var n in k.GetSubKeyNames()) using (var a = k.OpenSubKey(n))
                    { var title = a == null ? null : a.GetValue("DisplayName") as string; var at = a == null ? null : a.GetValue("InstallLocation") as string; if (exe != null || string.IsNullOrEmpty(at) || title == null || !Regex.IsMatch(title, "^" + Name + @"\b", RegexOptions.IgnoreCase)) continue; var f = Path.Combine(at.Trim('"'), Name + ".exe"); if (File.Exists(f)) exe = f; }
                }); return exe;
            }
        }
        public bool Installed { get { return Exe != null; } }
        /// In use on this PC when DockFinder started; decides only what the bar shows at first.
        public bool There { get { return there ?? (there = !Cfg.B("debug.nofriends") && (Installed || Directory.Exists(Path.Combine(Dir(Environment.SpecialFolder.LocalApplicationData), Name)))).Value; } }

        public void Open()
        {
            if (!Cfg.B("debug.nofriends")) foreach (var p in Process.GetProcessesByName(Name)) try { var f = p.MainModule.FileName; Start(f); return; } catch { }
            if (Installed) { Start(Exe); return; } var a = Cfg.B("debug.nofriends") ? null : AppList.All().FirstOrDefault(x => string.Equals(x.Name, Name, StringComparison.OrdinalIgnoreCase)); if (a != null) AppList.Launch(a); else Offer();
        }
        static void Start(string f) { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(f) }); }

        // ---- getting it
        public class Release { public string Version, File, Url, Sha; public long Size; }
        /// Picks the Windows installer out of GitHub's answer; null when there is none that can be checked.
        public Release Read(string json)
        {
            var j = (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8 << 20 }.DeserializeObject(json); object o; if (!j.TryGetValue("assets", out o)) return null;
            foreach (Dictionary<string, object> a in (object[])o)
            {
                var n = a["name"] as string ?? ""; object dg; if (!setup.IsMatch(n)) continue; var r = new Release { Version = (j["tag_name"] as string ?? "").TrimStart('v'), File = n, Url = a["browser_download_url"] as string ?? "", Size = Convert.ToInt64(a["size"]), Sha = (a.TryGetValue("digest", out dg) ? dg as string : null) ?? "" };
                Uri u; if (!Uri.TryCreate(r.Url, UriKind.Absolute, out u) || u.Scheme != "https" || u.Host != "github.com" || !u.AbsolutePath.StartsWith("/" + Maker + "/" + Name + "/releases/download/", StringComparison.OrdinalIgnoreCase)) return null;
                if (!Regex.IsMatch(r.Sha, "^sha256:[0-9a-f]{64}$") || r.Size < 1000 || r.Size > 300L << 20) return null; return r;
            }
            return null;
        }
        static HttpWebRequest Web(string url) { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "DockFinder"; r.Timeout = r.ReadWriteTimeout = 20000; return r; }
        public Release Latest() { using (var a = Web("https://api.github.com/repos/" + Maker + "/" + Name + "/releases/latest").GetResponse()) using (var t = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return Read(t.ReadToEnd()); }
        /// Saves and checks the file. Returns null when it is not exactly what GitHub lists; then nothing is kept.
        public static string Save(Stream from, Release r, string dir, Action<long> at, Func<bool> stop)
        {
            Directory.CreateDirectory(dir); var f = Path.Combine(dir, Path.GetFileName(r.File)); bool good = false; long n = 0; try
            {
                using (var sha = SHA256.Create()) using (var o = File.Create(f))
                {
                    var b = new byte[81920]; int k; while ((k = from.Read(b, 0, b.Length)) > 0) { if (stop() || (n += k) > r.Size) return null; o.Write(b, 0, k); sha.TransformBlock(b, 0, k, null, 0); at(n); } sha.TransformFinalBlock(b, 0, 0);
                    good = n == r.Size && "sha256:" + BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() == r.Sha;
                }
                if (good) Mark(f); return good ? f : null;
            }
            finally { if (!good) try { Directory.Delete(dir, true); } catch { } }
        }
        string Fetch(Release r, string dir, Action<long> at, Func<bool> stop)
        {
            using (var a = (HttpWebResponse)Web(r.Url).GetResponse()) { var u = a.ResponseUri; if (u.Scheme != "https" || u.Host != "github.com" && !u.Host.EndsWith(".githubusercontent.com")) throw new WebException("unexpected address " + u.Host); using (var s = a.GetResponseStream()) return Save(s, r, dir, at, stop); }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string f, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        /// "This file came from the internet": lets SmartScreen and the virus scanner look at it, as with a browser.
        static void Mark(string f) { try { using (var h = CreateFile(f + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero)) if (!h.IsInvalid) using (var s = new FileStream(h, FileAccess.Write)) { var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"); s.Write(b, 0, b.Length); } } catch { } }

        /// Asks first: fetch it here, or open the page and do it by hand.
        public void Offer()
        {
            Popup.CloseAll(); var p = new Popup { Dismiss = false, Focusing = true, Key = "get" }; bool stop = false; p.Closed += (s, e) => stop = true;
            var head = UI.Text(string.Format(Lang.T("{0} is not on this PC yet"), Name), 15, null, FontWeights.SemiBold); head.TextWrapping = TextWrapping.Wrap; head.TextAlignment = TextAlignment.Center;
            var about = UI.Text(Lang.T(About), 12.5); var from = UI.Text(Lang.T("From") + ": github.com/" + Maker + "/" + Name, 11.5, Look.Fg2B); var how = UI.Text(Lang.T("DockFinder fetches the installer from there, compares it with the checksum GitHub lists, and opens it. You then follow its steps."), 11.5, Look.Fg2B); var say = UI.Text("", 12); foreach (var t in new[] { about, how, say }) { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.TextAlignment = TextAlignment.Center; } from.HorizontalAlignment = HorizontalAlignment.Center; say.Visibility = Visibility.Collapsed;
            var line = new Flyouts.ProgressLine { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) }; var acts = new StackPanel(); Func<string, Action, bool, Border> B = (t, a, main) => { var b = UI.Button(Lang.T(t), a, main); b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(0, 6, 0, 0); b.Padding = new Thickness(14, 7, 14, 7); return b; };
            Action page = () => { p.Close(); Tracker.Launch(Page); }; Action<string> tell = s => { say.Text = s; say.Visibility = Visibility.Visible; }; Action<Border[]> set = l => { acts.Children.Clear(); foreach (var b in l) acts.Children.Add(b); }; Action get = null; get = async () =>
            {
                stop = false; set(new[] { B("Cancel", p.Close, false) }); how.Visibility = Visibility.Collapsed; tell(Lang.T("Asking GitHub for the newest version…")); string file = null, dir = Path.Combine(Path.GetTempPath(), "DockFinder-" + Guid.NewGuid().ToString("N").Substring(0, 8)); bool lost = false; Release r = null;
                try
                {
                    r = await Task.Run(() => Latest()); if (stop) return; if (r != null)
                    {
                        line.Visibility = Visibility.Visible; double mb = r.Size / 1048576.0; int seen = -1; var ui = p.Dispatcher; Action<long> at = n => { int k = (int)(n * 100 / r.Size); if (k == seen) return; seen = k; ui.BeginInvoke(new Action(() => { line.V = k / 100.0; line.InvalidateVisual(); say.Text = Name + " " + r.Version + "  ·  " + (n / 1048576.0).ToString("0.0") + " / " + mb.ToString("0.0") + " MB"; })); }; file = await Task.Run(() => Fetch(r, dir, at, () => stop));
                    }
                }
                catch (Exception e) { Log.Write("get " + Name + ": " + e.Message); lost = true; }
                if (stop) return; line.Visibility = Visibility.Collapsed; if (file == null) { tell(Lang.T(lost ? "Connection failed, please check your connection." : r == null ? "No installer that can be checked was found there." : "The file is not the one GitHub lists, so it was thrown away.")); set(new[] { B("Try again", get, true), B("Open the GitHub page", page, false), B("Cancel", p.Close, false) }); return; }
                tell(Lang.T("Checked. The installer is open now; follow its steps.")); set(new[] { B("Close", p.Close, false) }); Process run = null; try { run = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = dir }); } catch (System.ComponentModel.Win32Exception e) { Log.Write("installer: " + e.Message); tell(Lang.T("Windows did not start the installer.")); }
                await Task.Run(() => { try { if (run != null) run.WaitForExit(); } catch { } for (int i = 0; i < 5 && Directory.Exists(dir); i++) try { Directory.Delete(dir, true); } catch { System.Threading.Thread.Sleep(1500); } }); looked = DateTime.MinValue; there = null;
                if (Installed) { AppList.All(true); SettingsWindow.Refresh(); if (p.IsVisible) { tell(string.Format(Lang.T("{0} is ready."), Name)); set(new[] { B("Open", () => { p.Close(); Open(); }, true), B("Close", p.Close, false) }); } }
            };
            set(new[] { B("Download and install here", get, true), B("Open the GitHub page", page, false), B("Not now", p.Close, false) });
            p.Content = UI.Col(UI.Glyph(0xE896, 34, Look.AccentInk).M(0, 0, 0, 10), head, about.M(0, 8, 0, 8), from, how.M(0, 8, 0, 0), say.M(0, 10, 0, 0), line, acts.M(0, 10, 0, 0)).With(c => { c.Margin = new Thickness(22); c.Width = 300; }); p.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) p.Close(); }; var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.6);
        }
    }
    public static class Satas
    {
        public static readonly Friend App = new Friend("Satas", "Satas watches over your PC: health and temperature of the drives, memory, cleaning up. Free.", @"^Satas-Setup[\w.\-]*\.exe$");
        public static bool There { get { return App.There; } } public static void Open() { App.Open(); } public static string Word { get { return App.Installed ? "Open Satas" : "Get Satas"; } }
    }
}
