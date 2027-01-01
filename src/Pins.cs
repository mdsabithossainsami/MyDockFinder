// Programs pinned to the Windows taskbar come into the Dock by themselves, and several programs can be opened with one click.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace DockFinder
{
    /// Reads what is pinned to the taskbar. Nothing is changed there.
    public static class Pins
    {
        public class Pin { public string Key, Name, Target, Args, Aumid, Link; }
        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"); } }
        const string Band = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";
        static byte[] Blob() { try { using (var k = Registry.CurrentUser.OpenSubKey(Band)) return k == null ? null : k.GetValue("Favorites") as byte[]; } catch { return null; } }
        static int Find(byte[] b, string s) { if (b == null) return -1; var q = Encoding.Unicode.GetBytes(s); for (int i = 0; i + q.Length <= b.Length; i++) { int k = 0; while (k < q.Length && b[i + k] == q[k]) k++; if (k == q.Length) return i; } return -1; }
        /// Ids of Store apps, which have no shortcut file: they stand in the same list as text.
        public static List<KeyValuePair<int, string>> Ids(byte[] b)
        {
            var l = new List<KeyValuePair<int, string>>(); if (b == null) return l; for (int odd = 0; odd < 2; odd++) { int n = (b.Length - odd) & ~1; if (n < 2) continue; foreach (Match m in Regex.Matches(Encoding.Unicode.GetString(b, odd, n), @"[A-Za-z0-9][\w.\-]*_[a-z0-9]{13}![\w.]+")) if (!l.Any(x => x.Value == m.Value)) l.Add(new KeyValuePair<int, string>(odd + m.Index * 2, m.Value)); } return l;
        }
        public static List<Pin> All()
        {
            var b = Blob(); var l = new List<KeyValuePair<int, Pin>>();
            if (Directory.Exists(Dir)) foreach (var f in Directory.GetFiles(Dir, "*.lnk"))
            {
                int at = Find(b, Path.GetFileName(f)); if (b != null && at < 0) continue; // left over from an earlier pin
                var p = new Pin { Key = Path.GetFileName(f), Name = Path.GetFileNameWithoutExtension(f), Link = f }; p.Target = Link.Target(f, out p.Args); try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic i = sh.NameSpace(Dir).ParseName(p.Key); p.Aumid = i == null ? null : i.ExtendedProperty("System.AppUserModel.ID") as string; } catch { } l.Add(new KeyValuePair<int, Pin>(at < 0 ? int.MaxValue : at, p));
            }
            foreach (var x in Ids(b)) if (!l.Any(q => q.Value.Aumid == x.Value)) l.Add(new KeyValuePair<int, Pin>(x.Key, new Pin { Key = x.Value, Aumid = x.Value })); return l.OrderBy(x => x.Key).Select(x => x.Value).ToList();
        }
        public static DockItem Item(Pin p)
        {
            if (p.Aumid == "Microsoft.Windows.Explorer" || p.Target != null && p.Target.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) && p.Args == null) return new DockItem { Kind = Kind.App, Pinned = true, Tag = "Explorer", Path = @"C:\Windows\explorer.exe", Match = @"C:\Windows\explorer.exe" };
            if (p.Link == null) { var n = AppList.NameOf(p.Aumid); return n == null ? null : new DockItem { Kind = Kind.App, Pinned = true, Tag = n, Path = p.Aumid }; } // no name: no longer installed
            if (p.Target == null || !File.Exists(p.Target)) return null; var it = DockView.FromFile(p.Link); if (!it.IsApp) return it; it.Args = Clean(it.Args);
            // a website kept as an app: its picture is in the shortcut, and its windows carry its own id
            if (Web(p.Aumid)) { it.Match = p.Aumid; Log.Try("web app icon", () => { var s = Icons.Raw(p.Link); var f = Path.Combine(Cfg.Data, "icons", Regex.Replace(p.Aumid, @"[^\w.\-]", "_") + ".png"); if (s != null) { Icons.SavePng(s, f); it.IconFile = f; } }); } return it;
        }
        static string Clean(string a) { if (a == null) return null; a = Regex.Replace(a, @"\s*--source-shortcut-location=\S+", "").Trim(); return a == "" ? null : a; }
        public static bool Web(string aumid) { return aumid != null && aumid.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) >= 0; }

        static long stamp; static bool busy;
        /// Looks whether the list has changed; costs one registry read.
        public static async void Tick()
        {
            if (!Cfg.B("normal.taskbarpins", true) || DockWindow.Me == null || busy || Popup.Quiet && !Cfg.B("debug.pins")) return; long s = 17; var b = Blob(); if (b != null) foreach (var x in b) s = s * 31 + x; if (s == stamp) return; busy = true;
            try { await Task.Run(() => AppList.All()); if (DockWindow.Me != null) Log.Try("taskbar pins", () => Take(DockWindow.Me.View)); stamp = s; } finally { busy = false; }
        }
        /// Every pin comes in once. One that was then taken out of the Dock stays out, until it is pinned to the taskbar anew.
        public static int Take(DockView v)
        {
            var now = All(); var had = Cfg.List("state.taskpins"); var keep = had.Where(k => now.Any(p => p.Key == k)).ToList(); int n = 0;
            foreach (var p in now) { if (keep.Contains(p.Key)) continue; var it = Item(p); if (it == null) continue; keep.Add(p.Key); if (it.Tag == "Explorer" ? v.HasPinned(it.Path) : v.HasPinned(it.Match ?? it.Path) || Web(p.Aumid) == false && v.HasPinned(it.Path)) continue; it.Grow = 0; v.Pin(it, v.AppsEnd()); n++; }
            if (keep.Count != had.Count || keep.Except(had).Any()) Cfg.SetList("state.taskpins", keep); return n;
        }
        public static void Again() { stamp = 0; Cfg.Set("state.taskpins", "", false); Tick(); }
    }

    /// Several programs with one click. The chosen ones can stay in the Dock as one icon.
    public static class Together
    {
        /// Entries are ids from the Start menu, or paths; kept in one line, separated by "|".
        public static List<string> Of(DockItem it) { return (it.Args ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }
        public static async void Open(IEnumerable<string> ids)
        {
            foreach (var id in ids.ToList()) { var i = id; Log.Try("open together", () => { if (i.Contains("!")) Tracker.Launch(i); else if (i.Contains(":\\") && File.Exists(i)) Tracker.Launch(i); else System.Diagnostics.Process.Start("explorer.exe", "\"shell:AppsFolder\\" + i + "\""); }); await Task.Delay(250); } // one after another, so the PC stays quick
        }
        static ImageSource IconOf(string id) { return Icons.App(id.Contains("!") || id.Contains(":\\") ? id : "shell:AppsFolder\\" + id); }
        /// A tile with the first four programs on it.
        public static ImageSource Icon(DockItem it)
        {
            var l = Of(it).Take(4).ToList(); if (l.Count == 0) return Art.Get("together"); return Icons.Render(dc => { Pack.Tile(dc, new Rect(20, 18, 216, 216), new LinearGradientBrush(Color.FromRgb(226, 230, 240), Color.FromRgb(168, 176, 194), 90)); for (int i = 0; i < l.Count; i++) { var s = IconOf(l[i]); if (s != null) dc.DrawImage(s, l.Count == 1 ? new Rect(64, 62, 128, 128) : new Rect(40 + i % 2 * 88, (l.Count == 2 ? 82 : 38) + i / 2 * 88, 88, 88)); } });
        }
        /// The window to choose with. it = a group in the Dock that is changed, or null.
        public static async void Choose(DockItem it = null)
        {
            Popup.CloseAll(); var chosen = it != null ? Of(it) : Cfg.List("state.together"); string name = it != null ? it.Tag ?? "" : "", find = ""; var p = new Popup { Dismiss = false, Focusing = true, Key = "together" }; var list = new StackPanel(); var count = UI.Text("", 12, Look.Fg2B); bool only = false; List<AppList.App> all = new List<AppList.App>();
            Action fill = () => { list.Children.Clear(); count.Text = string.Format(Lang.T("{0} chosen"), chosen.Count); foreach (var a in all.Where(a => (find == "" || a.Name.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0) && (!only || chosen.Contains(a.Id))).OrderBy(a => chosen.Contains(a.Id) ? 0 : 1).Take(find == "" && !only ? 60 : 200)) list.Children.Add(Line(a, chosen, () => count.Text = string.Format(Lang.T("{0} chosen"), chosen.Count))); if (all.Count == 0) list.Children.Add(UI.Text("…", 14, Look.Fg2B).M(14, 14)); };
            Border search = UI.Input("", s => { find = s; fill(); }, 330, Lang.T("Search")); var head = UI.Text(Lang.T("Open several apps together"), 15, null, FontWeights.SemiBold); var tip = UI.Text(Lang.T("Choose the apps. One click then opens all of them."), 12, Look.Fg2B); tip.TextWrapping = TextWrapping.Wrap;
            var some = UI.Row(UI.Hover(UI.Text(Lang.T("Apps in the Dock"), 12, Look.AccentInk), () => { if (DockWindow.Me != null) foreach (var a in all) if (!chosen.Contains(a.Id) && DockWindow.Me.View.Items.Any(i => i.IsApp && i.Pinned && !i.IsExplorer && string.Equals(i.Name, a.Name, StringComparison.CurrentCultureIgnoreCase))) chosen.Add(a.Id); fill(); }), UI.Hover(UI.Text(Lang.T("Only the chosen ones"), 12, Look.AccentInk), () => { only = !only; fill(); }), UI.Hover(UI.Text(Lang.T("None"), 12, Look.AccentInk), () => { chosen.Clear(); fill(); }));
            var sc = UI.Scroll(list); sc.Height = 300; var nb = UI.Input(name, s => name = s, 330, Lang.T("Name, for example Morning")); Action keep = () => { if (chosen.Count == 0) return; Cfg.SetList("state.together", chosen); };
            var go = UI.Button(Lang.T("Open all"), () => { keep(); p.Close(); Open(chosen); }, true); var pin = UI.Button(Lang.T(it == null ? "Keep in Dock" : "Save"), () => { if (chosen.Count == 0 || DockWindow.Me == null) return; keep(); p.Close(); var v = DockWindow.Me.View; if (it == null) { it = new DockItem { Kind = Kind.Group, Pinned = true, Grow = 0 }; it.Args = string.Join("|", chosen); it.Tag = name == "" ? Lang.T("My apps") : name; v.Pin(it, v.AppsEnd()); } else { it.Args = string.Join("|", chosen); it.Tag = name == "" ? it.Tag : name; it.LoadIcon(); v.Save(); v.Wake(); } });
            p.Content = UI.Col(head, tip.M(0, 3, 0, 10), search, some.M(0, 4, 0, 2), UI.Card(sc, 4), nb.M(0, 10, 0, 0), UI.Split(count, UI.Row(UI.Button(Lang.T("Cancel"), p.Close), pin, go)).M(0, 12, 0, 0)).With(c => { c.Margin = new Thickness(20); c.Width = 340; }); p.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) p.Close(); };
            fill(); var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.55); all = Cfg.B("debug.demo") ? new[] { "Browser", "Calendar", "Camera", "Mail", "Music", "Notes", "Photos", "Video" }.Select(n => new AppList.App { Name = n, Id = n }).ToList() : await Task.Run(() => AppList.All()); fill();
        }
        internal static UIElement Line(AppList.App a, List<string> chosen, Action changed)
        {
            var img = new Image { Width = 24, Height = 24 }; if (!Popup.Offscreen && !Cfg.B("debug.demo")) img.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { if (PresentationSource.FromVisual(img) != null) img.Source = IconOf(a.Id); })); var tick = UI.Glyph(0xE73E, 12, Brushes.White); var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.2), Child = tick }; var name = UI.Text(a.Name, 13); name.MaxWidth = 240;
            Action paint = () => { bool on = chosen.Contains(a.Id); tick.Visibility = on ? Visibility.Visible : Visibility.Hidden; box.Background = on ? Look.AccentB : Brushes.Transparent; box.BorderBrush = on ? Look.AccentB : Look.Fg2B; }; paint(); var b = UI.Hover(UI.Split(UI.Row(img, name.M(9)), box), () => { if (!chosen.Remove(a.Id)) chosen.Add(a.Id); paint(); changed(); }, 6, new Thickness(8, 4, 8, 4)); return b;
        }
    }
}
