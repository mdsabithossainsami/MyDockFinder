// Programs pinned to the bar at the top: one click opens them, or brings their window to the front. Each can have a colour and a place of its own.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DockFinder
{
    /// One pinned program. What is known about it stands in [barapps] as app3_name, app3_path and so on; its place is kept like that of any other icon of the bar.
    public class BarApp
    {
        public string Tag; /* app3 */ public DockItem It; public BarItem Item; string G(string k) { return Cfg.S("barapps." + Tag + "_" + k); }
        void S(string k, string v) { Cfg.Set("barapps." + Tag + "_" + k, v ?? ""); }
        public string Name { get { return G("name"); } } public string Id { get { return G("id"); } }
        /// "" as it is, "grey", or a colour
        public string Tone { get { return G("tone"); } set { S("tone", value); } }
        public bool Label { get { var l = G("label"); return l == "" ? Cfg.B("barapps.names") : l == "1"; } set { S("label", value ? "1" : "0"); } }
        public BarApp(string tag)
        {
            Tag = tag; Func<string, string> n = k => { var v = G(k); return v == "" ? null : v; };
            It = new DockItem { Kind = G("kind") == "folder" ? Kind.Folder : G("kind") == "file" ? Kind.File : Kind.App, Pinned = true, Tag = Name, Path = n("path"), Match = n("match"), Args = n("args"), IconFile = n("icon"), Admin = G("admin") == "1" };
            Item = BarItem.ForApp(this);
        }
        public void Write(string id, DockItem d) { S("id", id); S("name", d.Tag); S("kind", d.Kind == Kind.Folder ? "folder" : d.Kind == Kind.File ? "file" : ""); S("path", d.Path); S("match", d.Match); S("args", d.Args); S("icon", d.IconFile); S("admin", d.Admin ? "1" : ""); }
        public void Wipe() { foreach (var k in new[] { "id", "name", "kind", "path", "match", "args", "icon", "admin", "tone", "label", "pos" }) S(k, ""); Cfg.Set("barzone." + Tag, ""); Cfg.Set("barplace." + Tag, ""); }

        /// Its windows, the one used last first.
        public List<AppWin> Wins { get { return Tracker.Wins.Where(Owns).OrderBy(w => { int i = Tracker.ZOrder.IndexOf(w); return i < 0 ? 999 : i; }).ToList(); } }
        public bool Owns(AppWin w) { return It.Kind != Kind.Folder && (It.Owns(w) || Id != "" && w.Aumid != null && string.Equals(w.Aumid, Id, StringComparison.OrdinalIgnoreCase)); }
        public bool Running { get { return Tracker.Wins.Any(Owns); } }
    }

    public static class BarApps
    {
        static List<BarApp> all; static string from; /// From the settings; read anew only when one comes or goes.
        public static List<BarApp> All { get { var now = Cfg.S("barapps.list"); return all != null && from == now ? all : (all = Cfg.List("barapps.list").Where(t => Cfg.S("barapps." + t + "_path") != "").Select(t => new BarApp(t)).ToList()).With(x => from = now); } }
        public static void Forget() { all = null; }
        public static BarApp Of(string tag) { return All.FirstOrDefault(a => a.Tag == tag); }
        static bool Same(string a, string b) { return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        public static BarApp Find(string id, DockItem d) { return All.FirstOrDefault(a => Same(a.Id, id) || d != null && Same(a.It.Path, d.Path) && (a.It.Args ?? "") == (d.Args ?? "")); }

        /// Puts a program on the bar: in the middle, where nothing else pushes it about, behind the ones already there.
        public static BarApp Add(string id, DockItem d)
        {
            if (d == null || string.IsNullOrEmpty(d.Path)) return null; var had = Find(id, d); if (had != null) { had.Item.On = true; return had; }
            int n = 1; var l = Cfg.List("barapps.list"); while (l.Contains("app" + n)) n++; var tag = "app" + n; var a = new BarApp(tag); a.Wipe(); a.Write(id ?? "", d); Cfg.SetList("barapps.list", l.Concat(new[] { tag })); Forget(); a = Of(tag); if (a == null) return null; var mates = All.Where(x => x != a && x.Item.On).ToList();
            // beside the last one, wherever the user has put it; otherwise the middle, in front of what stands there
            var next = mates.OrderBy(x => x.Item.Zone).ThenByDescending(x => x.Item.Pos).LastOrDefault(); var s = BarItem.Shown.Where(i => i != a.Item).ToList(); int at = next == null ? -1 : s.IndexOf(next.Item); int zone = at < 0 ? 1 : next.Item.Zone; var after = at < 0 ? s.FirstOrDefault(i => i.Zone == 1) : at + 1 < s.Count && s[at + 1].Zone == zone ? s[at + 1] : null; a.Item.Put(zone, after); return a;
        }
        public static void Remove(BarApp a) { a.Wipe(); Cfg.SetList("barapps.list", Cfg.List("barapps.list").Where(t => t != a.Tag)); Forget(); }

        // ---- finding out what is behind an entry of the Start menu
        /// The program itself, so that it starts straight away instead of by way of Explorer. Takes a moment: not on the thread of the windows.
        public static DockItem Resolve(string name, string id)
        {
            if (id == "Microsoft.Windows.Explorer") return new DockItem { Kind = Kind.App, Tag = name, Path = @"C:\Windows\explorer.exe", Match = @"C:\Windows\explorer.exe" };
            if (id.Contains(":\\") && (File.Exists(id) || Directory.Exists(id))) { var f = DockView.FromFile(id); if (!string.IsNullOrEmpty(name)) f.Tag = name; return f; } if (id.Contains("!") && !id.Contains("\\")) return new DockItem { Kind = Kind.App, Tag = name, Path = id };
            string t = null, args = null; try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); dynamic i = sh.NameSpace("shell:AppsFolder").ParseName(id); if (i != null) { t = i.ExtendedProperty("System.Link.TargetParsingPath") as string; args = i.ExtendedProperty("System.Link.Arguments") as string; } } catch (Exception e) { Log.Write("app " + id, e); }
            if (t != null && t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(t)) return new DockItem { Kind = Kind.App, Tag = name, Path = t, Args = string.IsNullOrWhiteSpace(args) ? null : args, Match = Pins.Web(id) ? id : t, IconFile = Pins.Web(id) ? WebIcon(id) : null };
            return new DockItem { Kind = Kind.File, Tag = name, Path = "shell:AppsFolder\\" + id };
        }
        /// A website kept as an app has the browser for a program, so its picture is put aside.
        static string WebIcon(string id) { string f = null; Log.Try("web app icon", () => { var s = Icons.Raw("shell:AppsFolder\\" + id); var p = Path.Combine(Cfg.Data, "icons", System.Text.RegularExpressions.Regex.Replace(id, @"[^\w.\-]", "_") + ".png"); if (s != null) { Icons.SavePng(s, p); f = p; } }); return f; }
        /// Work that talks to the shell, on a thread as the shell wants it.
        static Task<T> Aside<T>(Func<T> f) { var c = new TaskCompletionSource<T>(); var t = new System.Threading.Thread(() => { try { c.SetResult(f()); } catch (Exception e) { c.SetException(e); } }) { IsBackground = true }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); return c.Task; }

        /// The list becomes exactly what was chosen; whatever stays keeps its colour and place.
        public static async Task Take(List<AppList.App> chosen)
        {
            foreach (var a in All.ToList()) if (Listed(a) != null && !chosen.Any(c => c == Listed(a))) Remove(a); foreach (var c in chosen) { if (All.Any(a => Listed(a) == c)) continue; try { var d = await Aside(() => Resolve(c.Name, c.Id)); Add(c.Id, d); } catch (Exception e) { Log.Write("pin to the bar " + c.Name, e); } } SettingsWindow.Refresh();
        }
        static List<AppList.App> seen = new List<AppList.App>();
        /// The entry of the Start menu a pinned program stands for; null for one that came from a file.
        static AppList.App Listed(BarApp a) { return seen.FirstOrDefault(x => Same(x.Id, a.Id)) ?? seen.FirstOrDefault(x => a.It.IsApp && a.Id == "" && string.Equals(x.Name, a.Name, StringComparison.CurrentCultureIgnoreCase)); }
        public static async void AddFile(string f) { try { var d = await Aside(() => DockView.FromFile(f)); Add("", d); SettingsWindow.Refresh(); } catch (Exception e) { Log.Write("pin to the bar " + f, e); } }
        public static async void AddId(string name, string id) { try { Add(id, await Aside(() => Resolve(name, id))); SettingsWindow.Refresh(); } catch (Exception e) { Log.Write("pin to the bar " + id, e); } }
        /// An icon of the Dock, or the program in front.
        public static void AddItem(DockItem i) { var d = new DockItem { Kind = i.Kind, Tag = i.Name, Path = i.Path, Match = i.Match, Args = i.Args, IconFile = i.IconFile, Admin = i.Admin }; Add("", d); SettingsWindow.Refresh(); }
        public static DockItem FromWin(AppWin w) { bool s = w.Aumid != null && w.Aumid.Contains("!"); return new DockItem { Kind = Kind.App, Tag = w.AppName, Path = s ? w.Aumid : w.Path, Match = s ? null : w.Path }; }

        // ---- a click
        public static string Last; /// what a test copy would have opened
        public static int Started; static DateTime at; static string atOf;
        /// The second press of a double click is not a click of its own: it would open the program twice, or put it away again at once.
        public static bool Twice(string tag, DateTime now, int ms = 600) { bool t = tag == atOf && (now - at).TotalMilliseconds < ms && now >= at; if (!t) { atOf = tag; at = now; } return t; }
        public static void Go(BarApp a, bool fresh = false)
        {
            if (Twice(a.Tag, DateTime.UtcNow)) return; Last = a.Tag; var w = fresh || Keyboard.Modifiers == ModifierKeys.Shift ? new List<AppWin>() : a.Wins; var f = Tracker.OwnFront ?? Tracker.Front; if (Popup.Quiet || Popup.Offscreen) { Started++; return; } if (w.Count == 0) { Hop(a.Tag); Start(a, a.It.Admin); return; }
            if (f != null && w.Contains(f) && !N.IsIconic(f.H)) { if (w.Count > 1) { var o = Tracker.Wins.Where(a.Owns).ToList(); Show(o[(o.IndexOf(f) + 1) % o.Count]); } else if (Cfg.I("barapps.front") == 0) Tracker.Minimize(f.H); return; } Show(w.FirstOrDefault(x => !N.IsIconic(x.H)) ?? w[0]);
        }
        static void Show(AppWin w) { Tracker.Activate(w.H); }
        /// Beside the bar's own work, so that the bar stays quick while Windows gets the program ready.
        internal static void Start(BarApp a, bool admin) { var p = a.It.Path; var args = a.It.Args; bool dir = a.It.Kind == Kind.Folder, shell = p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase); Task.Run(() => { if (dir || shell) Tracker.Launch("explorer.exe", "\"" + p + "\""); else Tracker.Launch(p, args, admin); }); }
        /// A little jump says that the click was taken.
        static void Hop(string tag)
        {
            if (!Cfg.B("normal.jumpicon", true)) return; foreach (var b in FinderBar.Bars.ToList()) { var v = b.AllItems().FirstOrDefault(i => i.Tag as string == "fin." + tag) as Border; var c = v == null ? null : v.Child as FrameworkElement; if (c == null) continue; var t = new TranslateTransform(); c.RenderTransform = t; var k = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop }; double h = -Math.Max(2, Math.Min(5, (b.ActualHeight - 18) / 2)); int at = 0; foreach (var y in new[] { h, 0, h * 0.6, 0 }) k.KeyFrames.Add(new EasingDoubleKeyFrame(y, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at += 130)), new SineEase { EasingMode = y == 0 ? EasingMode.EaseIn : EasingMode.EaseOut })); Timeline.SetDesiredFrameRate(k, 40); t.BeginAnimation(TranslateTransform.YProperty, k); }
        }

        // ---- pictures
        static readonly Dictionary<string, ImageSource> pics = new Dictionary<string, ImageSource>(); static bool Tile { get { return Cfg.I("barapps.shape") == 1; } }
        static string Key(BarApp a) { return string.Join("|", a.Tag, a.It.Path, a.It.IconFile, a.Tone, Cfg.I("barapps.much", 100), Tile ? Pack.Key + Cfg.S("themes.explorericon") + Look.Dark : ""); }
        /// Shows the picture now if it is there, else as soon as it is made; the bar does not wait for it.
        public static void Picture(BarApp a, Image to)
        {
            var k = Key(a); ImageSource s; lock (pics) pics.TryGetValue(k, out s); if (s != null) { to.Source = s; return; } if (Popup.Offscreen) { to.Source = Art.Get("app"); } var it = a.It; var tone = a.Tone; double much = Cfg.D("barapps.much", 100); bool tile = Tile; var d = to.Dispatcher;
            Aside(() => Make(it, tone, much, tile)).ContinueWith(t => { if (t.IsFaulted) { Log.Write("icon on the bar " + it.Path, t.Exception.GetBaseException()); return; } if (t.Result == null) return; d.BeginInvoke(new Action(() => { lock (pics) { if (pics.Count > 200) pics.Clear(); pics[k] = t.Result; } to.Source = t.Result; })); });
        }
        /// The colour of the icon changes, its shape stays visible.
        public static ImageSource Paint(ImageSource s, string tone, double much)
        {
            if (s == null || tone == "") return s; if (tone == "grey") return IconLook.Shade(s, null, 0, 1 - much / 100, 1); Color c; try { c = (Color)ColorConverter.ConvertFromString(tone); } catch { return s; } return IconLook.Shade(s, c, much / 100, 1, 1);
        }
        internal static ImageSource Make(DockItem it, string tone, double much, bool tile)
        {
            ImageSource s = null; var own = it.IconFile; if (own != null && File.Exists(own)) { var e = Path.GetExtension(own).ToLowerInvariant(); s = e == ".png" || e == ".jpg" ? tile ? Icons.Tiled(own) : Icons.Bare(Icons.File(own)) : tile ? Icons.App(own) : Icons.Bare(Icons.Shell(own)); }
            if (s == null && (it.Kind == Kind.Folder || it.IsExplorer && tile)) { var ex = Cfg.S("themes.explorericon"); s = it.Kind == Kind.Folder ? Icons.Sys("folder", "folder") : ex == "windows" ? Icons.App(it.Path) : ex == "" ? Icons.Sys("explorer", "explorer") : Art.Get(ex); tile = true; } else if (s == null) s = tile ? Icons.App(it.Path) : Icons.Bare(Icons.Shell(it.Path)) ?? Art.Get("app");
            var q = s; if (tile && q != null) s = Icons.Render(dc => dc.DrawImage(q, new Rect(-20, -18, 256, 256)), 256).Crop(216); return Paint(s, tone, much);
        }
        static ImageSource Crop(this ImageSource s, int z) { var c = new System.Windows.Media.Imaging.CroppedBitmap((System.Windows.Media.Imaging.BitmapSource)s, new Int32Rect(0, 0, z, z)); c.Freeze(); return c; }

        // ---- on the bar
        /// room: how high the bar is inside. The dot below a program that is open is switched on and off without touching anything else.
        public static UIElement View(BarApp a, double room)
        {
            double z = Math.Max(10, Math.Min(Math.Max(10, room - 7), Cfg.D("barapps.size", 19))); var img = new Image { Width = z, Height = z, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); Picture(a, img);
            var dot = new Border { Width = 4, Height = 2.4, CornerRadius = new CornerRadius(1.2), Background = Look.AccentB, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -3.4), Tag = "dot", Visibility = Visibility.Hidden }; var g = new Grid { Width = z, Height = z, VerticalAlignment = VerticalAlignment.Center }; g.Children.Add(img); g.Children.Add(dot);
            if (!a.Label) return new StackPanel { Orientation = Orientation.Horizontal, Children = { g } }; var t = UI.Text(a.Name, 12.5); t.MaxWidth = 130; t.TextTrimming = TextTrimming.CharacterEllipsis; return UI.Row(g, t.M(5));
        }
        /// Which programs are open.
        public static void Dots(IEnumerable<FrameworkElement> items)
        {
            if (All.Count == 0) return; bool on = Cfg.B("barapps.dots", true); foreach (var b in items.OfType<Border>()) { var tag = b.Tag as string ?? ""; if (!tag.StartsWith("fin.app")) continue; var a = Of(tag.Substring(4)); var p = b.Child as StackPanel; if (a == null || p == null) continue; var d = ((Grid)p.Children[0]).Children.OfType<Border>().First(); var v = on && a.Running ? Visibility.Visible : Visibility.Hidden; if (d.Visibility != v) d.Visibility = v; }
        }

        // ---- menus
        public static readonly string[] Tones = { "#0A84FF", "#30D158", "#FF9F0A", "#FF453A", "#FF375F", "#BF5AF2", "#40C8E0", "#FFD60A", "#FFFFFF" }, ToneNames = { "Blue", "Green", "Orange", "Red", "Pink", "Purple", "Turquoise", "Yellow", "White" };
        static ImageSource Spot(string c) { return Icons.Render(dc => dc.DrawEllipse(c == "" ? null : Look.Br((Color)ColorConverter.ConvertFromString(c)), new Pen(Look.Br(Look.A(0.35, Look.Fg)), 10), new Point(128, 128), 96, 96), 64); }
        public static List<MI> Colours(string now, Action<string> set)
        {
            var l = new List<MI> { new MI(Lang.T("As it is"), () => set("")) { Check = now == "" }, new MI(Lang.T("Grey"), () => set("grey")) { Check = now == "grey" }, MI.Line }; for (int i = 0; i < Tones.Length; i++) { var c = Tones[i]; l.Add(new MI(Lang.T(ToneNames[i]), () => set(c)) { Check = now == c, Image = Spot(c) }); } l.Add(MI.Line); bool own = now != "" && now != "grey" && !Tones.Contains(now);
            l.Add(new MI(Lang.T("Choose a color") + "…", () => SettingsWindow.PickColor(own || Tones.Contains(now) ? (Color)ColorConverter.ConvertFromString(now) : Look.Accent, c => set("#" + c.ToString().Substring(3)))) { Check = own, Image = own ? Spot(now) : null }); return l;
        }
        /// What the right click on a pinned program offers before the entries every icon has.
        public static List<MI> Menu2(BarApp a)
        {
            var l = new List<MI> { MI.Title(a.Name) }; var w = a.Wins; if (w.Count > 0) { foreach (var x in w.Take(10)) { var q = x; l.Add(new MI(x.Title.Length > 48 ? x.Title.Substring(0, 48) + "…" : x.Title, () => Show(q)) { Check = x == Tracker.Front }); } l.Add(MI.Line); }
            l.Add(new MI(Lang.T(w.Count > 0 ? "Run this app again" : "Open"), () => Go(a, true))); if (a.It.IsApp && a.It.Path.Contains("\\")) { l.Add(new MI(Lang.T("Run with administrative permissions"), () => Start(a, true))); l.Add(new MI(Lang.T("Open app location"), () => Tracker.Launch("explorer.exe", "/select,\"" + a.It.Path + "\""))); } if (w.Count > 0) l.Add(new MI(Lang.T(w.Count > 1 ? "Close all windows" : "Quit"), () => { foreach (var x in w) Tracker.Close(x.H); })); l.Add(MI.Line);
            l.Add(new MI(Lang.T("Color")) { Sub = () => Colours(a.Tone, c => a.Tone = c) }); l.Add(new MI(Lang.T("Show the name"), () => a.Label = !a.Label) { Check = a.Label }); l.Add(new MI(Lang.T("Remove from the bar"), () => { Remove(a); SettingsWindow.Refresh(); })); l.Add(MI.Line); return l;
        }
        /// "Keep on the top bar" for the menus of the Dock, of Launchpad and of the program in front.
        public static MI Offer(DockItem d) { var had = Find("", d); return had == null ? new MI(Lang.T("Keep on the top bar"), () => AddItem(d)) : new MI(Lang.T("Remove from the top bar"), () => { Remove(had); SettingsWindow.Refresh(); }); }

        /// The window to choose with.
        public static async void Choose()
        {
            Popup.CloseAll(); var chosen = new List<string>(); string find = ""; var p = new Popup { Dismiss = false, Focusing = true, Key = "barapps" }; var list = new StackPanel(); var count = UI.Text("", 12, Look.Fg2B); var all = new List<AppList.App>(); Action say = () => count.Text = string.Format(Lang.T("{0} chosen"), chosen.Count);
            Action fill = () => { list.Children.Clear(); say(); foreach (var a in all.Where(a => find == "" || a.Name.IndexOf(find, StringComparison.CurrentCultureIgnoreCase) >= 0).OrderBy(a => chosen.Contains(a.Id) ? 0 : 1).Take(find == "" ? 80 : 200)) list.Children.Add(Together.Line(a, chosen, say)); if (all.Count == 0) list.Children.Add(UI.Text("…", 14, Look.Fg2B).M(14, 14)); };
            var head = UI.Text(Lang.T("Apps on the top bar"), 15, null, FontWeights.SemiBold); var tip = UI.Text(Lang.T("Choose the apps you use most."), 12, Look.Fg2B); tip.TextWrapping = TextWrapping.Wrap; var sc = UI.Scroll(list); sc.Height = 330; bool ready = false; var ok = UI.Button(Lang.T("OK"), async () => { if (!ready) return; p.Close(); await Take(all.Where(a => chosen.Contains(a.Id)).ToList()); }, true);
            p.Content = UI.Col(head, tip.M(0, 3, 0, 10), UI.Input("", s => { find = s; fill(); }, 330, Lang.T("Search")), UI.Card(sc, 4).M(0, 8), UI.Split(count, UI.Row(UI.Button(Lang.T("Cancel"), p.Close), ok)).M(0, 12, 0, 0)).With(c => { c.Margin = new Thickness(20); c.Width = 340; }); p.KeyDown += (s, e) => { if (e.Key == Key2.Escape) p.Close(); };
            fill(); var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.55); all = Cfg.B("debug.demo") ? new[] { "Browser", "Calendar", "Camera", "Mail", "Music", "Notes", "Photos", "Video" }.Select(n => new AppList.App { Name = n, Id = n }).ToList() : await Task.Run(() => AppList.All()); seen = all; foreach (var a in All) { var e = Listed(a); if (e != null && !chosen.Contains(e.Id)) chosen.Add(e.Id); } ready = true; fill();
        }
        static class Key2 { public const Key Escape = System.Windows.Input.Key.Escape; }
    }
}
