// How long each app was in front today, to the second. Satas keeps the same count for its screen time; where it does,
// both agree: DockFinder reads Satas's file of the day (it never writes there) and carries it on second by second.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    public static class AppTime
    {
        public const string Desktop = "File Explorer / Desktop"; [StructLayout(LayoutKind.Sequential)] struct LAST { public uint cb, time; } [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LAST l);
        static double Idle() { var l = new LAST { cb = 8 }; return GetLastInputInfo(ref l) ? unchecked((uint)Environment.TickCount - l.time) / 1000.0 : 0; }
        // The same names as in Satas, or the two would not find each other.
        static readonly Dictionary<string, string> pretty = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "brave", "Brave" }, { "chrome", "Chrome" }, { "msedge", "Edge" }, { "firefox", "Firefox" }, { "code", "VS Code" }, { "satas", "Satas" }, { "windowsterminal", "Terminal" }, { "whatsapp", "WhatsApp" }, { "telegram", "Telegram" }, { "discord", "Discord" }, { "spotify", "Spotify" }, { "vlc", "VLC" }, { "winword", "Word" }, { "excel", "Excel" }, { "powerpnt", "PowerPoint" }, { "steam", "Steam" }, { "studio64", "Android Studio" }, { "claude", "Claude" }, { "notepad", "Notepad" }, { "acrobat", "Acrobat" } };
        public static string NameOf(string path, string title = null, bool frame = false)
        {
            if (frame) { if (string.IsNullOrWhiteSpace(title)) return "Store app"; var p = title.Split(new[] { " - " }, StringSplitOptions.None); return p[p.Length - 1].Trim(); }
            var n = Path.GetFileName(path ?? ""); if (n.EndsWith(".old", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4); if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4); if (n == "" || n.Equals("lockapp", StringComparison.OrdinalIgnoreCase)) return null; if (n.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return Desktop; string q; return pretty.TryGetValue(n, out q) ? q : n;
        }

        /// Seconds of one day. Whoever counted more is right: DockFinder may have been closed for a while, or Satas.
        public class Sheet
        {
            public string Day = ""; public readonly Dictionary<string, double> Sec = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public void Turn(DateTime now) { var d = now.ToString("yyyy-MM-dd"); if (Day == d) return; Day = d; Sec.Clear(); }
            public void Add(string app, double s) { double v; Sec.TryGetValue(app, out v); Sec[app] = v + s; }
            public void Meet(Dictionary<string, double> other) { foreach (var o in other) { double v; Sec.TryGetValue(o.Key, out v); if (o.Value > v) Sec[o.Key] = o.Value; } }
        }
        public static Dictionary<string, double> Read(string json) { var r = new Dictionary<string, double>(); var j = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; object a; if (j == null || !j.TryGetValue("apps", out a) || !(a is Dictionary<string, object>)) return r; foreach (var i in (Dictionary<string, object>)a) if (i.Value is IConvertible) r[i.Key] = Convert.ToDouble(i.Value, System.Globalization.CultureInfo.InvariantCulture); return r; }

        static readonly Sheet today = new Sheet(); static readonly Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); static readonly Stopwatch clock = new Stopwatch(); static bool loaded; static DateTime seen, saved = DateTime.Now; static int n;
        public static string Now; public static double Sitting; public static bool Resting, Linked; /// this app has been in front since then, without a break
        static string FileName { get { return Path.Combine(Cfg.Data, "apptime.ini"); } }
        static string Theirs(DateTime d) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Satas", "usage", d.ToString("yyyy-MM-dd") + ".json"); }
        public static bool On { get { return BarItem.Of("fin.apptime").Pos > 0; } }
        static void Load() { loaded = true; today.Turn(DateTime.Now); Log.Try("app time", () => { var i = Ini.Load(FileName); var p = i.Sec("path"); if (p != null) foreach (var x in p.Items) paths[x.Key] = x.Value; if (i.Get("day", "date") != today.Day) return; p = i.Sec("app"); double v; if (p != null) foreach (var x in p.Items) if (double.TryParse(x.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) today.Sec[x.Key] = v; }); }
        public static void Save(bool force = false)
        {
            if (!loaded || Popup.Offscreen || !force && (DateTime.Now - saved).TotalSeconds < 60) return; saved = DateTime.Now; var i = new Ini(); i.Set("day", "date", today.Day); foreach (var s in today.Sec) i.Set("app", Key(s.Key), Math.Round(s.Value).ToString(System.Globalization.CultureInfo.InvariantCulture)); foreach (var p in paths) i.Set("path", Key(p.Key), p.Value); Log.Try("app time", () => i.Save(FileName));
        }
        static string Key(string s) { return s.Replace('=', ' ').TrimStart('[', ';'); }

        /// Which app is in front, by Satas's rules: nothing while the PC is locked or nobody has touched it for five minutes.
        static string Front(out string path)
        {
            path = null; if (App.Locked || Idle() > 300) return null; var h = N.GetForegroundWindow(); if (h == IntPtr.Zero) return null; if (N.Pid(h) == (uint)Process.GetCurrentProcess().Id) return Now; // our own panels: still the app behind them
            var pid = N.Pid(h); if (h != seenH || pid != seenPid) { seenPath = N.ProcessPath(pid); seenH = h; seenPid = pid; } path = seenPath; bool frame = path != null && path.EndsWith("\\applicationframehost.exe", StringComparison.OrdinalIgnoreCase); var f = Tracker.Front; if (frame) path = f != null && f.H == h ? f.Path : null; return NameOf(path, frame ? N.Text(h) : null, frame);
        }
        static IntPtr seenH; static uint seenPid; static string seenPath; static IntPtr lastH; static string lastName, lastPath; static int same;
        public static void Tick()
        {
            if (!On && !Cfg.B("finder.apptime_count")) { clock.Reset(); return; } if (Cfg.B("debug.demo")) { today.Turn(DateTime.Now); if (today.Sec.Count == 0) { today.Sec["Browser"] = 5021; today.Sec["Photo editor"] = 2640; today.Sec["Messages"] = 1310; today.Sec["Music"] = 415; Now = "Browser"; Sitting = 754; Linked = true; } today.Add("Browser", 1); Sitting++; return; }
            if (!loaded) Load(); today.Turn(DateTime.Now); double dt = clock.IsRunning ? clock.Elapsed.TotalSeconds : 0; clock.Restart(); if (dt > 5) dt = 0; // the PC slept
            if (n++ % 2 == 0) Follow(); string path = null, app; var h = N.GetForegroundWindow(); if (h == lastH && ++same < 5 && !App.Locked) { app = lastName; path = lastPath; } else { app = Front(out path); lastH = h; lastName = app; lastPath = path; same = 0; }
            Resting = app == null; if (app == null) { Save(); return; } if (app != Now) { Now = app; Sitting = 0; if (path != null) paths[app] = path; } Sitting += dt; if (dt > 0) today.Add(app, dt); Save();
        }
        /// Satas writes its file about once a minute; it is read only when it is new.
        static void Follow()
        {
            if (!Cfg.B("finder.apptime_satas", true)) { Linked = false; return; } var f = Theirs(DateTime.Now); DateTime t; try { t = File.GetLastWriteTimeUtc(f); } catch { return; } if (t.Year < 2000) { Linked = false; seen = t; return; } Linked = true; if (t == seen) return;
            try { string s; using (var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) s = r.ReadToEnd(); today.Meet(Read(s)); seen = t; } catch (IOException) { } catch (Exception e) { seen = t; Log.Write("Satas's screen time: " + e.Message); }
        }

        public static double Of(string app) { double v; return app != null && today.Sec.TryGetValue(app, out v) ? v : 0; }
        public static string Fmt(double sec, int style = -1)
        {
            var t = TimeSpan.FromSeconds(Math.Max(0, Math.Floor(sec))); int h = (int)t.TotalHours; if (style < 0) style = Cfg.I("finder.apptime_format"); if (style == 1) return h + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
            Func<string, string> U = k => Lang.T(k).TrimEnd('#'); return h > 0 ? h + U("h#") + " " + t.Minutes.ToString("00") + U("m#") + " " + t.Seconds.ToString("00") + U("s#") : t.Minutes > 0 ? t.Minutes + U("m#") + " " + t.Seconds.ToString("00") + U("s#") : t.Seconds + U("s#");
        }
        public static double Shown { get { return Cfg.I("finder.apptime_what") == 1 ? Sitting : Of(Now); } }
        public static string Text { get { return Now == null ? "–" : Fmt(Shown); } }
        public static string PathOf(string app) { string p; return app != null && paths.TryGetValue(app, out p) && File.Exists(p) ? p : null; }
        /// The name to show: Satas's name is the key, but an app from the Store is called as in the start menu.
        public static string Label(string app) { if (app == Desktop) return Lang.T(Desktop); var f = Icons.Family(PathOf(app)); var id = f == null ? null : AppList.IdOf(f); return (id == null ? null : AppList.NameOf(id)) ?? app; }
        static string Listed(string app) { var a = app == null ? null : AppList.All().FirstOrDefault(x => x.Name.Equals(app, StringComparison.OrdinalIgnoreCase)) ?? AppList.All().FirstOrDefault(x => x.Name.StartsWith(app + " ", StringComparison.OrdinalIgnoreCase)); return a == null ? null : "shell:AppsFolder\\" + a.Id; }
        public static UIElement Icon(string app, double size) { var p = PathOf(app); if (p == null && app == Desktop) p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"); if (p == null) p = Listed(app); return p != null ? (UIElement)new Image { Source = Icons.OfFile(p), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center } : UI.Glyph(0xE916, size * 0.86); }

        public static void Open(int x, int y, double ax, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key }; var name = UI.Text("", 13, null, FontWeights.SemiBold); name.MaxWidth = 190; var word = UI.Text("", 11, Look.Fg2B); var big = UI.Text("", 26, null, FontWeights.Bold); var sit = UI.Text("", 12, null, FontWeights.SemiBold); var sum = UI.Text("", 12, null, FontWeights.SemiBold); var ic = new Border { Width = 30, Height = 30 }; var list = new StackPanel(); string drawn = null; int k = 0;
            Action rows = () =>
            {
                list.Children.Clear(); var l = today.Sec.Where(s => s.Value >= 1).OrderByDescending(s => s.Value).Take(8).ToList(); double top = l.Count == 0 ? 1 : l[0].Value; foreach (var s in l) { var t = UI.Text(Label(s.Key), 12); t.MaxWidth = 122; t.HorizontalAlignment = HorizontalAlignment.Left; t.TextTrimming = TextTrimming.CharacterEllipsis; list.Children.Add(UI.Col(UI.Split(UI.Row(Icon(s.Key, 17), t.M(7)), UI.Text(Fmt(s.Value), 12, s.Key == Now ? Look.AccentInk : Look.Fg2B, s.Key == Now ? FontWeights.SemiBold : FontWeights.Normal)), new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Look.AccentB, Opacity = 0.55, Width = Math.Max(3, 220 * s.Value / top), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 0) }).M(2, 3, 2, 3)); }
            };
            Action tick = () => { if (drawn != Now) { drawn = Now; ic.Child = Icon(Now, 28); name.Text = Now == null ? Lang.T("No app in front") : Label(Now); } word.Text = Lang.T(Resting ? "Paused: nobody is at the PC" : "In front today"); big.Text = Fmt(Of(Now)); sit.Text = Fmt(Sitting); sum.Text = Fmt(today.Sec.Values.Sum()); if (k++ % 3 == 0) rows(); }; tick(); var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tm.Tick += (s, e) => tick(); tm.Start(); p.Closed += (s, e) => tm.Stop();
            var note = UI.Text(Lang.T(Linked ? "Together with Satas's screen time" : "Counted by DockFinder"), 11, Look.Fg2B).M(2, 7, 2, 0); var col = UI.Col(UI.Row(ic, UI.Col(name, word).M(9)).M(2, 0, 0, 8), UI.Card(UI.Col(big, UI.Split(UI.Text(Lang.T("Since you opened it this time"), 12, Look.Fg2B), sit).M(0, 4, 0, 0), UI.Split(UI.Text(Lang.T("All apps today"), 12, Look.Fg2B), sum).M(0, 4, 0, 0)), 10).M(0, 0, 0, 7), UI.Card(UI.Col(UI.Text(Lang.T("Today"), 11, Look.Fg2B, FontWeights.SemiBold).M(2, 0, 0, 3), list, note), 8).M(0, 0, 0, 7), UI.Line(), UI.Hover(UI.Text(Lang.T(Satas.Word) + "…", 13), () => { Popup.CloseAll(); Satas.Open(); }, 5, new Thickness(8, 5, 8, 5)), UI.Hover(UI.Text(Lang.T("Options") + "…", 13), () => { Popup.CloseAll(); SettingsWindow.Open("App Time"); }, 5, new Thickness(8, 5, 8, 5))); col.Width = 260; col.Margin = new Thickness(10); p.Content = col; p.ShowAt(x, y, ax, 0);
        }
    }
}
