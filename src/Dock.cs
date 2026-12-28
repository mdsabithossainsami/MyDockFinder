// The Dock: layout and magnification, drawing, mouse handling, drag and drop, auto-hide.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    public enum Kind { App, Launchpad, Calendar, Clock, Control, Trash, Folder, File, Separator, StartMenu, VDesk, Weather, Battery, Network, Tray, MinWin, Group }

    public class DockItem
    {
        public Kind Kind; public string Tag, Path, Args, Match, IconFile, IconFull, Fx; public bool Pinned, Admin, NoPreview;
        public List<AppWin> Wins = new List<AppWin>(); public ImageSource Icon; public GlassThumb Thumb;
        public double Grow = 1, GrowTo = 1, Pos, Size, BounceAt = -1, Press; public bool Ghost, Attention;
        /// Where it is drawn, counted from its place: the pointer while it is dragged, and the glide of its neighbours. Held: 0..1, in the hand.
        public double OffU, OffV, Held;
        /// The turning part of the icon and the part that stays still (only the gear has both).
        public ImageSource Wheel, Still; public Point Axis;
        public bool IsApp { get { return Kind == Kind.App; } }
        static readonly Dictionary<Kind, string> codes = new Dictionary<Kind, string> { { Kind.Launchpad, "launchpad|" }, { Kind.Calendar, "systemtime" }, { Kind.Clock, "clock" }, { Kind.Control, "controlpanel" }, { Kind.Trash, "trash|" }, { Kind.Folder, "folder|" }, { Kind.File, "file|" }, { Kind.Separator, "delimiter|" }, { Kind.StartMenu, "startmenu" }, { Kind.VDesk, "virtualdesktop" }, { Kind.Weather, "weather" }, { Kind.Battery, "battery" }, { Kind.Network, "network" }, { Kind.Tray, "taskbar" }, { Kind.Group, "group|" } };

        public static DockItem Of(Kind k, string tag = null, string path = null) { return new DockItem { Kind = k, Tag = tag, Path = path, Pinned = true }; }
        public static List<DockItem> Load(string file)
        {
            var l = new List<DockItem>(); var ini = Ini.Load(file);
            foreach (var s in ini.Sections)
            {
                Func<string, string> g = k => { var v = ini.Get(s.Name, k); return string.IsNullOrEmpty(v) ? null : v; };
                var a = g("appname") ?? ""; var it = new DockItem { Pinned = true, Kind = Kind.App, Tag = g("tag"), Path = g("filepath"), Match = g("realpath"), Args = g("args"), IconFile = g("icon"), IconFull = g("icon2"), Fx = g("fx"), Admin = g("admin") == "1", NoPreview = g("nopreview") == "1" };
                foreach (var c in codes) if (string.Equals(c.Value, a, StringComparison.OrdinalIgnoreCase)) it.Kind = c.Key;
                if (it.IsApp && it.Path == null) { if (g("virtualpath") != null && g("virtualpath").Contains("!")) it.Path = g("virtualpath"); else if (a.EndsWith(".exe")) it.Path = a; else continue; }
                if (it.IsApp && Directory.Exists(it.Path)) it.Kind = Kind.Folder;
                l.Add(it);
            }
            return l;
        }
        public static void Save(string file, IEnumerable<DockItem> items)
        {
            var ini = new Ini(); int n = 0;
            foreach (var i in items)
            {
                var s = "ico" + ++n; ini.Set(s, "tag", i.Tag ?? ""); string c; ini.Set(s, "appname", codes.TryGetValue(i.Kind, out c) ? c : System.IO.Path.GetFileName(i.Match ?? i.Path ?? ""));
                if (i.Path != null) ini.Set(s, "filepath", i.Path); if (i.Match != null) ini.Set(s, "realpath", i.Match); if (i.Args != null) ini.Set(s, "args", i.Args); if (i.IconFile != null) ini.Set(s, "icon", i.IconFile); if (i.IconFull != null) ini.Set(s, "icon2", i.IconFull); if (!string.IsNullOrEmpty(i.Fx)) ini.Set(s, "fx", i.Fx); if (i.Admin) ini.Set(s, "admin", "1"); if (i.NoPreview) ini.Set(s, "nopreview", "1");
            }
            ini.Save(file);
        }
        public bool Owns(AppWin w)
        {
            if (!IsApp) return false; var k = w.Key; if (Pins.Web(Match)) return string.Equals(Match, w.Aumid, StringComparison.OrdinalIgnoreCase); if (Pins.Web(w.Aumid) && WebApps.Contains(w.Aumid)) return false;
            if (Path != null && Path.Contains("!") && !Path.Contains("\\")) return string.Equals(Path, k, StringComparison.OrdinalIgnoreCase);
            var p = Match ?? Path; if (p == null) return false; if (string.Equals(p, w.Path, StringComparison.OrdinalIgnoreCase)) return w.Aumid == null || !w.Aumid.Contains("!") || true;
            return !p.Contains("\\") && string.Equals(p, w.Exe, StringComparison.OrdinalIgnoreCase);
        }
        /// Websites that have an icon of their own in the Dock; their windows do not belong to the browser's icon.
        public static readonly HashSet<string> WebApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Name
        {
            get
            {
                if (Kind == Kind.Calendar) return DateTime.Now.ToString("yyyy/M/d dddd", Art.Culture); if (Kind == Kind.Clock) return Clk.T(DateTime.Now, Cfg.B("clock.seconds", true));
                if (Kind == Kind.Weather) return Weather.Text; if (Kind == Kind.Battery) return Lang.T("Battery") + " " + Sys.BatteryPct + "%"; if (Kind == Kind.MinWin) return Wins.Count > 0 ? Wins[0].Title : "";
                if (!string.IsNullOrEmpty(Tag)) return Lang.T(Tag); return Wins.Count > 0 ? Wins[0].AppName : System.IO.Path.GetFileNameWithoutExtension(Path ?? "");
            }
        }
        public void LoadIcon()
        {
            Wheel = Still = null; LoadIcon2(); var look = IconLook.Parse(Fx); Log.Try("icon look", () => Icon = Dress(look, Icon));
            if (Kind == Kind.Control && IconFile == null && Motion.Gear && Themes.Icon("ControlPlanel") == null) Log.Try("gear", () => { Still = Dress(look, Art.Get("control", 1)); Wheel = Dress(look.Front(), Art.Get("control", 2)); Axis = look.Map(new Point(128, 126)); });
        }
        /// The look of this one icon first, then the colours chosen for all icons.
        static ImageSource Dress(IconLook own, ImageSource s) { if (s == null) return null; s = own.Apply(s); return own.Coloured ? s : IconLook.All.Paint(s); }
        /// The file manager's icon, which has several drawings to choose from.
        public bool IsExplorer { get { return IsApp && Path != null && Path.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(Args); } }
        void LoadIcon2()
        {
            var own = Kind == Kind.Trash && Sys.TrashFull ? IconFull : IconFile; if (own != null && File.Exists(own)) { var e = System.IO.Path.GetExtension(own).ToLower(); Icon = Pins.Web(Match) && own.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) > 0 ? Icons.Tiled(own) : e == ".png" || e == ".jpg" ? Icons.File(own) : Icons.Raw(own); if (Icon != null) return; }
            switch (Kind)
            {
                case Kind.Launchpad: Icon = Icons.Sys("pad", "launchpad"); break;
                case Kind.Calendar: Icon = Art.Calendar(DateTime.Now); break;
                case Kind.Control: Icon = Icons.Sys("ControlPlanel", "control"); break;
                case Kind.Trash: Icon = Sys.TrashFull ? Icons.Sys("Trash_Full", "trashfull") : Icons.Sys("Trash_Empty", "trash"); break;
                case Kind.StartMenu: Icon = Icons.Sys("startmenu", "startmenu"); break;
                case Kind.VDesk: Icon = Icons.Sys("virtualdesktop", "vdesk"); break;
                case Kind.Network: Icon = Icons.Sys("Network", "network"); break;
                case Kind.Tray: Icon = Icons.Sys("Systemtray", "tray"); break;
                case Kind.Battery: Icon = Icons.Render(dc => { dc.DrawImage(Art.Get("battery"), new Rect(0, 0, 256, 256)); }); break;
                case Kind.Weather: Icon = Weather.Icon; break;
                case Kind.Folder: Icon = Icons.Sys("folder", "folder"); break;
                case Kind.App:
                    if (Wins.Count > 0 && (Path == null || Path.Contains("\\") && !Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))) { Icon = Icons.OfWindow(Wins[0].H); if (Icon != null) break; }
                    var ex = Cfg.S("themes.explorericon"); if (IsExplorer && ex != "windows") { Icon = ex == "" ? Icons.Sys("explorer", "explorer") : Art.Get(ex); break; }
                    Icon = Icons.App(Path != null && (Path.Contains("!") || Path.Contains("\\")) ? Path : Wins.Count > 0 ? Wins[0].Path : Path ?? ""); break;
                case Kind.File: Icon = Icons.Raw(Path); break;
                case Kind.Group: Icon = Together.Icon(this); break;
                case Kind.MinWin: Icon = Wins.Count > 0 ? Icons.App(Wins[0].Aumid != null && Wins[0].Aumid.Contains("!") ? Wins[0].Aumid : Wins[0].Path) : null; break;
            }
        }
    }

    public class DockWindow : Window
    {
        public static DockWindow Me; public IntPtr H; public DockView View; Popup back; public Mon Mon; AppBar bar; DispatcherTimer tick;
        public int Edge; // 0 bottom 1 left 2 right 3 top
        public bool Vert { get { return Edge == 1 || Edge == 2; } }
        public double Thick; public static string IcoFile { get { return Path.Combine(Cfg.Data, "ico.ini"); } }

        public DockWindow()
        {
            Me = this; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Title = "Dock";
            Left = Top = -10000; Width = Height = 50; View = new DockView(this); Content = View;
        }
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e); H = new WindowInteropHelper(this).Handle; N.AddEx(H, N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE, N.WS_EX_APPWINDOW); bar = new AppBar(H);
            back = new Popup { Dismiss = false, Part = "dock", Rounding = 1, SizeToContent = SizeToContent.Manual, Width = 10, Height = 10 }; back.Show(); Relayout();
            tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) }; tick.Tick += (s, a) => Log.Try("dock tick", Tick); tick.Start();
            Look.Changed += Restyle;
        }
        void Restyle() { Icons.Clear(); View.ReloadIcons(); View.NewGlass(); if (back.H != IntPtr.Zero) Look.Blur(back.H, "dock"); }
        protected override void OnClosed(EventArgs e) { base.OnClosed(e); Look.Changed -= Restyle; tick.Stop(); bar.Remove(); View.Dispose(); back.Close(); Me = null; }

        public void Relayout()
        {
            Edge = Cfg.I("normal.position", 0); Mon = Mon.At(Cfg.I("normal.multiscreen", 1)); View.ReadConfig();
            Thick = View.Max + View.EdgeGap + (Vert ? 300 : 96); var b = Mon.Bounds; int t = (int)(Thick * Mon.Scale);
            var r = Edge == 0 ? new RECT(b.L, b.B - t, b.R, b.B) : Edge == 3 ? new RECT(b.L, b.T, b.R, b.T + t) : Edge == 1 ? new RECT(b.L, b.T, b.L + t, b.B) : new RECT(b.R - t, b.T, b.R, b.B);
            if (Vert) { r.T = Mon.Work.T; r.B = Mon.Work.B; }
            N.SetWindowPos(H, N.TOPMOST, r.L, r.T, r.W, r.H, N.SWP_NOACTIVATE);
            if (Mode == 0 && Cfg.B("normal.windowsborder", true))
            {
                int s = (int)((View.Base + View.PadV * 2 + View.EdgeGap + 2) * Mon.Scale); var w = Edge == 0 ? new RECT(b.L, b.B - s, b.R, b.B) : Edge == 3 ? new RECT(b.L, b.T, b.R, b.T + s) : Edge == 1 ? new RECT(b.L, b.T, b.L + s, b.B) : new RECT(b.R - s, b.T, b.R, b.B);
                var got = bar.Set(Edge == 0 ? 3u : Edge == 3 ? 1u : Edge == 1 ? 0u : 2u, w);
                // stay clear of a visible taskbar or another bar on the same edge
                N.SetWindowPos(H, N.TOPMOST, r.L, r.T + (Edge == 0 ? got.B - b.B : Edge == 3 ? got.T - b.T : 0), r.W, r.H, N.SWP_NOACTIVATE);
            }
            else bar.Remove();
            View.NewGlass();
        }
        /// 0 always (reserves space) 1 overlay 2 auto-hide 3 smart 4 hotkey only 5 desktop only
        public int Mode { get { return Cfg.I("normal.displaymode", 0); } }
        public bool HotShown; double atEdge; bool hidden; string mode2;
        int slowCount;
        void Tick()
        {
            var c = N.Cursor(); var b = Mon.Bounds; bool inMon = b.Contains(c); int d = Edge == 0 ? b.B - 1 - c.Y : Edge == 3 ? c.Y - b.T : Edge == 1 ? c.X - b.L : b.R - 1 - c.X;
            bool full = Tracker.FullScreen(Mon); double span = Cfg.D("normal.actbarwidth", 100) / 100; int len = Vert ? b.H : b.W, mid = (Vert ? (b.T + b.B) / 2 : (b.L + b.R) / 2) + (int)(len * Cfg.D("normal.actbaroffset") / 100);
            bool near = inMon && d <= Math.Max(0, Cfg.I("normal.actbarheight", 2) - 2) && Math.Abs((Vert ? c.Y : c.X) - mid) <= len * span / 2;
            atEdge = near ? atEdge + 50 : 0; bool reveal = atEdge >= Cfg.D("normal.mouseactsleep", 1) * 100;
            bool over = View.Over || View.Dragging || View.DropOver || Preview.IsOpen || Popup.Open.Any(p => p.Key != null && p.Key.StartsWith("dock"));
            bool hide;
            switch (Mode)
            {
                case 2: hide = true; break; case 3: hide = Covered(); break; case 4: hide = !HotShown; break; case 5: hide = !Tracker.DesktopFront; break; default: hide = false; break;
            }
            string app = Tracker.Front == null ? null : Cfg.S("showmode." + Tracker.Front.Exe, null); if (app == "1") hide = false; if (app == "2") hide = true; if (Tracker.DesktopFront && Mode != 5) { int dm = Cfg.I("showmode.desktop"); if (dm == 1) hide = false; if (dm == 2) hide = true; }
            if (full) hide = true; if (hide && (over || (reveal && !full)) && !(Mode == 4 && !HotShown && !over)) hide = false; if (StageOrPad()) hide = false;
            if (!hide && hidden && !Launchpad.IsOpen && over == false && !reveal && (Mode == 2)) hide = true;
            if (!hide && View.HideTo == 1 && View.Hide > 0.98) View.Shoot(); hidden = hide; View.HideTo = hide ? 1 : 0; if (Math.Abs(View.HideTo - View.Hide) > 0.001) View.Wake();
            if (Second()) View.EverySecond(); if (++slowCount % 20 == 0) { View.SlowTick(); if (!full && View.Hide < 1) { N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE | N.SWP_NOSENDCHANGING); } }
        }
        int sec = -1; bool Second() { int s = DateTime.Now.Second; if (s == sec) return false; sec = s; return true; }
        bool StageOrPad() { return Launchpad.IsOpen; }
        bool Covered()
        {
            var r = View.RestRectPx(); if (Tracker.DesktopFront) return false;
            var l = Cfg.I("normal.showmodewindows", 1) == 0 ? (Tracker.Front == null ? new List<AppWin>() : new List<AppWin> { Tracker.Front }) : Tracker.Wins;
            return l.Any(w => !w.Min && N.IsWindow(w.H) && !N.IsIconic(w.H) && N.Frame(w.H).Intersects(r));
        }
        bool backShown = true;
        public void MoveBack(Rect r, double radius, bool blur)
        {
            if (back == null || back.H == IntPtr.Zero) return; if (!blur || r.Width < 2) { if (backShown) { N.SetWindowPos(back.H, IntPtr.Zero, -9000, -9000, 5, 5, N.SWP_NOZORDER | N.SWP_NOACTIVATE); backShown = false; } return; }
            backShown = true; RECT w; N.GetWindowRect(H, out w); double s = Mon.Scale; int x = w.L + (int)Math.Round(r.X * s), y = w.T + (int)Math.Round(r.Y * s), ww = (int)Math.Round(r.Width * s), hh = (int)Math.Round(r.Height * s), rd = (int)(radius * 2 * s);
            N.SetWindowPos(back.H, H, x, y, ww, hh, N.SWP_NOACTIVATE | N.SWP_NOSENDCHANGING); N.SetWindowRgn(back.H, N.CreateRoundRectRgn(0, 0, ww + 1, hh + 1, rd, rd), false);
        }
        public void ShowToggle() { HotShown = !HotShown; View.Wake(); }
    }

    public class DockView : FrameworkElement
    {
        readonly DockWindow win; public List<DockItem> Items = new List<DockItem>(); List<DockItem> pinned = new List<DockItem>();
        public double Base, Max, Gap, EdgeGap, PadV, Hide, HideTo; double amp, mouse; public bool Over; bool magnify; int effect; bool running; TimeSpan last; double clock;
        DockItem hover, pressed; Point downAt; public bool Dragging; bool dragOut; double grab, dragU, dragV; Ghost ghost; DispatcherTimer preview; bool dropOver; int dropAt = -1; DockItem dropOn;
        Skin skin; bool fade; int minPos;

        public DockView(DockWindow w)
        {
            win = w; AllowDrop = true; ReadConfig(); pinned = File.Exists(DockWindow.IcoFile) ? DockItem.Load(DockWindow.IcoFile) : Default(); Rebuild(true);
            Tracker.Changed += OnWins; Tracker.Minimizing += OnMin; Tracker.Flash += OnFlash; Weather.Changed += SlowTick; Tracker.FrontChanged += Wake; Progress.Changed += Wake; Tracker.Changed += Soon; Tracker.FrontChanged += Soon;
            preview = new DispatcherTimer(); preview.Tick += (s, e) => { preview.Stop(); if (hover != null && Over && !Dragging && !Popup.Open.Any(p => p.Dismiss)) Preview.ShowFor(hover, RectPx(hover), win.Edge); };
        }
        public void Dispose() { wheel.Off(); if (soon != null) soon.Stop(); Tracker.Changed -= Soon; Tracker.FrontChanged -= Soon; Tracker.Changed -= OnWins; Tracker.Minimizing -= OnMin; Tracker.Flash -= OnFlash; Weather.Changed -= SlowTick; Tracker.FrontChanged -= Wake; Progress.Changed -= Wake; CompositionTarget.Rendering -= Frame; foreach (var i in Items) if (i.Thumb != null) i.Thumb.Dispose(); Preview.Hide(); }

        static List<DockItem> Default()
        {
            var l = new List<DockItem> { new DockItem { Kind = Kind.App, Pinned = true, Tag = "Explorer", Path = @"C:\Windows\explorer.exe", Match = @"C:\Windows\explorer.exe" }, DockItem.Of(Kind.Launchpad, "Launchpad"), DockItem.Of(Kind.Calendar), DockItem.Of(Kind.Control, "Control Panel") };
            foreach (var p in new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" }) if (File.Exists(p)) l.Add(new DockItem { Kind = Kind.App, Pinned = true, Path = p, Match = p, Tag = "Microsoft Edge" });
            l.Add(DockItem.Of(Kind.Trash, "Trash")); return l;
        }
        // ---- glass: what lies behind the Dock. A picture is taken before it comes out, and again when other windows come or go.
        Lens.Shot shot, was; double mix = 1; bool looking; DispatcherTimer soon;
        /// With its own strip of the screen there is only wallpaper behind the Dock.
        bool Live { get { return Look.Glass == 5 && skin == null && !(win.Mode == 0 && Cfg.B("normal.windowsborder", true)); } }
        RECT Strip() { RECT r; N.GetWindowRect(win.H, out r); return r; }
        public void NewGlass() { shot = was = null; Soon(); Wake(); }
        public void Shoot() { was = null; mix = 1; shot = Live ? Lens.Take(Strip(), Look.Radius("dock")) : null; }
        void Soon() { if (!Live) return; if (soon == null) { soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) }; soon.Tick += (s, e) => { soon.Stop(); Look2(); }; } soon.Stop(); soon.Start(); }
        async void Look2()
        {
            if (!Live || looking || Hide > 0.9 || win.H == IntPtr.Zero) return; if (Dragging) { Soon(); return; } looking = true;
            try { var r = Strip(); double q = Look.Radius("dock"); var own = Popup.Open.Select(p => p.H).Concat(new[] { win.H }).ToList(); var s = await System.Threading.Tasks.Task.Run(() => Lens.Take(r, q, own)); if (s == null || !Live || Hide > 0.9) return; was = shot; shot = s; mix = was == null ? 1 : 0; Wake(); } catch (Exception e) { Log.Write("dock glass", e); } finally { looking = false; }
        }
        static readonly Pen[] shade = Enumerable.Range(1, 10).Select(i => { var p = new Pen(Look.Br(Color.FromArgb((byte)(20 * Math.Pow(1 - (i - 1) / 10.0, 2) + 1), 0, 0, 0)), 1.6); p.Freeze(); return p; }).ToArray();
        void Glassy(DrawingContext dc, Rect r, Geometry g, Color tint)
        {
            var px = ToPx(r); if (shot != null && shot.Has(px)) { if (was != null && mix < 1) { dc.DrawGeometry(Lens.Behind(was, px), null, g); dc.PushOpacity(mix); } dc.DrawGeometry(Lens.Behind(shot, px), null, g); if (was != null && mix < 1) dc.Pop(); } else dc.DrawGeometry(Paper.Behind(px, Look.Radius("dock")), null, g); dc.DrawGeometry(Look.Br(tint), null, g);
        }
        public void ReadConfig()
        {
            Base = Math.Max(20, Cfg.D("normal.defaultsize", 52)); effect = Cfg.I("normal.dockicoeffect", 1); magnify = effect == 1 || effect == 4 || effect == 6; fade = Cfg.I("normal.showeffect") == 1; minPos = Cfg.I("minimize.iconpos"); Max = magnify ? Math.Max(Base, Cfg.D("normal.maxsize", 82)) : Base;
            Gap = Cfg.D("normal.iconspace", 7); EdgeGap = Math.Max(0, Cfg.D("normal.edgedistance", 6)); PadV = Math.Max(4, Base * 0.11); skin = Skin.Load(Cfg.S("themes.dockskin", ""));
        }
        public void Reload() { pinned = File.Exists(DockWindow.IcoFile) ? DockItem.Load(DockWindow.IcoFile) : Default(); Items.Clear(); Rebuild(true); }
        public void ReloadIcons() { skin = Skin.Load(Cfg.S("themes.dockskin", "")); foreach (var i in Items) i.LoadIcon(); Wake(); }
        public void Save() { DockItem.Save(DockWindow.IcoFile, pinned); }
        void OnWins() { Rebuild(false); }
        void OnFlash(IntPtr h)
        {
            if (Cfg.S("MsgTips.all", "1") == "0") return; foreach (var i in Items.Where(i => i.IsApp && i.Wins.Any(w => w.H == h))) { if (Tracker.Front != null && i.Wins.Contains(Tracker.Front)) continue; if (Cfg.S("MsgTips." + i.Wins[0].Exe, "1") == "0") continue; if (!i.Attention) { i.Attention = true; i.BounceAt = clock; } } Wake();
        }

        // ---- item list
        readonly Gate bg = new Gate(); public void Rebuild(bool first) { bg.Run(() => Rebuild2(first)); }
        void Rebuild2(bool first)
        {
            bool showRun = Cfg.B("normal.runicon", true), intoIcon = Cfg.B("minimize.mintoico", true); var block = Cfg.List("normal.runblacklist");
            DockItem.WebApps.Clear(); foreach (var p in pinned) if (Pins.Web(p.Match)) DockItem.WebApps.Add(p.Match); var free = Tracker.Wins.ToList(); foreach (var p in pinned) { p.Wins = free.Where(p.Owns).ToList(); if (p.Wins.Count > 0 && Tracker.Front != null && p.Wins.Contains(Tracker.Front)) p.Attention = false; } free.RemoveAll(w => pinned.Any(p => p.Owns(w)));
            var runs = new List<DockItem>();
            if (showRun) foreach (var g in free.GroupBy(w => w.Key).Where(g => g.Key != "" && !block.Contains(g.First().Exe)))
                {
                    var it = Items.FirstOrDefault(i => !i.Pinned && i.IsApp && i.GrowTo > 0 && i.Wins.Count > 0 && i.Wins[0].Key == g.Key);
                    if (it == null) { var f = g.First(); it = new DockItem { Kind = Kind.App, Path = f.Aumid != null && f.Aumid.Contains("!") ? f.Aumid : f.Path, Match = f.Path, Grow = first ? 1 : 0, Wins = g.ToList() }; it.LoadIcon(); }
                    it.Wins = g.ToList(); if (Tracker.Front != null && it.Wins.Contains(Tracker.Front)) it.Attention = false; runs.Add(it);
                }
            int lim = Cfg.I("normal.runicolim", 0); if (lim > 0) runs = runs.Take(lim).ToList();
            var mins = new List<DockItem>();
            if (!intoIcon) foreach (var w in Tracker.Wins.Where(w => w.Min))
                { var it = Items.FirstOrDefault(i => i.Kind == Kind.MinWin && i.GrowTo > 0 && i.Wins[0].H == w.H); if (it == null) { it = new DockItem { Kind = Kind.MinWin, Grow = first ? 1 : 0 }; it.Wins.Add(w); it.LoadIcon(); } mins.Add(it); }
            var list = new List<DockItem>(); var tail = pinned.Count > 0 && pinned[pinned.Count - 1].Kind == Kind.Trash ? pinned.Skip(pinned.FindLastIndex(p => p.IsApp || p.Kind == Kind.Group || p.Kind == Kind.Launchpad || p.Kind == Kind.Control || p.Kind == Kind.Separator) + 1).ToList() : new List<DockItem>();
            list.AddRange(pinned.Take(pinned.Count - tail.Count));
            if (runs.Count > 0) { if (Cfg.B("normal.runicontag", true) && list.Count > 0) list.Add(Sep("run")); list.AddRange(runs); }
            // minimised windows: 0 at the end behind a separator, 1 at the end, 2 beside their own app icon
            if (minPos == 2) foreach (var x in mins.AsEnumerable().Reverse()) { int at = list.FindIndex(i => i.IsApp && i.Wins.Any(w => w.H == x.Wins[0].H)); list.Insert(at < 0 ? list.Count : at + 1, x); } if (minPos == 1) list.AddRange(mins);
            if (tail.Count + (minPos == 0 ? mins.Count : 0) > 0 && list.Count > 0) list.Add(Sep("tail")); if (minPos == 0) list.AddRange(mins); list.AddRange(tail);
            // keep vanishing items in place while they shrink
            for (int i = 0; i < Items.Count; i++) { var o = Items[i]; if (list.Contains(o) || o.Grow <= 0.01) continue; o.GrowTo = 0; int at = 0; for (int j = i - 1; j >= 0; j--) { int k = list.IndexOf(Items[j]); if (k >= 0) { at = k + 1; break; } } list.Insert(at, o); }
            foreach (var i in list) { if (pinned.Contains(i) || runs.Contains(i) || mins.Contains(i) || i.Kind == Kind.Separator && i.GrowTo > 0) i.GrowTo = 1; if (i.Icon == null && i.Kind != Kind.Separator) i.LoadIcon(); }
            foreach (var o in Items) if (!list.Contains(o) && o.Thumb != null) { o.Thumb.Dispose(); o.Thumb = null; }
            Items = list; Wake();
        }
        readonly Dictionary<string, DockItem> seps = new Dictionary<string, DockItem>();
        DockItem Sep(string id) { DockItem s; if (!seps.TryGetValue(id, out s)) seps[id] = s = new DockItem { Kind = Kind.Separator, Path = id, Grow = 1 }; s.GrowTo = 1; return s; }
        public bool DropOver { get { return dropOver; } }
        public void Pin(DockItem it, int at = -1) { it.Pinned = true; pinned.Remove(it); if (at < 0 || at >= pinned.Count) at = pinned.Count > 0 && pinned[pinned.Count - 1].Kind == Kind.Trash ? pinned.Count - 1 : pinned.Count; pinned.Insert(at, it); it.LoadIcon(); Save(); Rebuild(false); }
        public void Unpin(DockItem it) { pinned.Remove(it); if (it.IsApp && it.Wins.Count > 0) { it.Pinned = false; } Save(); Rebuild(false); }
        /// The place behind the last program, in front of the folders and the trash.
        public int AppsEnd() { return pinned.FindLastIndex(p => p.IsApp || p.Kind == Kind.Launchpad || p.Kind == Kind.Group) + 1; }
        public bool HasPinned(string path) { return pinned.Any(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Match, path, StringComparison.OrdinalIgnoreCase)); }
        public static DockItem FromFile(string f)
        {
            if (Directory.Exists(f)) return DockItem.Of(Kind.Folder, Path.GetFileName(f.TrimEnd('\\')), f);
            var e = Path.GetExtension(f).ToLowerInvariant(); if (e == ".exe") return new DockItem { Kind = Kind.App, Pinned = true, Path = f, Match = f, Tag = NameOfExe(f) };
            if (e == ".lnk") { string args; var t = Link.Target(f, out args); if (t != null && Directory.Exists(t)) return DockItem.Of(Kind.Folder, Path.GetFileNameWithoutExtension(f), t); if (t != null && t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return new DockItem { Kind = Kind.App, Pinned = true, Path = t, Match = t, Args = args, Tag = Path.GetFileNameWithoutExtension(f) }; }
            return DockItem.Of(Kind.File, Path.GetFileNameWithoutExtension(f), f);
        }
        static string NameOfExe(string f) { try { var n = System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileDescription; if (!string.IsNullOrWhiteSpace(n)) return n; } catch { } return Path.GetFileNameWithoutExtension(f); }

        int day = DateTime.Now.Day; bool trash;
        public void SlowTick()
        {
            if (DateTime.Now.Day != day) { day = DateTime.Now.Day; foreach (var i in Items.Where(i => i.Kind == Kind.Calendar)) i.LoadIcon(); Wake(); }
            Sys.CheckTrash(); if (trash != Sys.TrashFull) { trash = Sys.TrashFull; foreach (var i in Items.Where(i => i.Kind == Kind.Trash)) i.LoadIcon(); Wake(); }
            foreach (var i in Items.Where(i => i.Kind == Kind.Weather)) { if (i.Icon != Weather.Icon) { i.Icon = Weather.Icon; Wake(); } }
            if (Hide < 1 && Items.Any(i => i.Kind == Kind.Battery)) Wake(); if (Hide < 0.5 && shot == null && Live) Look2();
        }
        public void EverySecond() { if (Hide < 1 && Items.Any(i => i.Kind == Kind.Clock)) Wake(); }

        // ---- animation loop: runs only while something moves
        public void Wake() { if (!running) { running = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Frame; } }
        void Frame(object s, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; double dt = last == TimeSpan.Zero ? 0.016 : Math.Min(0.05, (t - last).TotalSeconds); last = t; clock += dt; bool busy = false;
            if (Popup.Quiet && Cfg.I("debug.hover") > 0) { Over = true; mouse = Cfg.I("debug.hover"); var dh = Hit(win.Vert ? new Point(ActualWidth / 2, mouse) : new Point(mouse, ActualHeight - 30)); if (dh != hover) { hover = dh; if (dh != null && dh.IsApp && dh.Wins.Count > 0) { preview.Interval = TimeSpan.FromMilliseconds(400); preview.Start(); } } }
            if (Popup.Quiet && Cfg.S("debug.drag") != "") { busy = true; if (clock > 0.5) TestDrag(); }
            Func<double, double, double, double> go = (v, to, sp) => { double n = v + (to - v) * (1 - Math.Exp(-dt * sp)); if (Math.Abs(n - to) < 0.004) return to; busy = true; return n; };
            amp = go(amp, (Over || dropOver) && magnify && !(Dragging && dragOut) ? 1 : 0, 16); if (was != null) { mix = go(mix, 1, 9); if (mix >= 1) was = null; } Hide = go(Hide, HideTo, 11);
            foreach (var i in Items) { i.Grow = go(i.Grow, i.Ghost && dragOut ? 0 : i.GrowTo, 13); i.Press = go(i.Press, i == pressed && !Dragging ? 1 : 0, 25); if (i.BounceAt >= 0) { double el = clock - i.BounceAt; if (el > (i.Attention ? 2.6 : 5.2) || (!i.Attention && i.Wins.Count > 0 && el % 0.65 < 0.03 && el > 0.6)) i.BounceAt = -1; else busy = true; }
                bool held = Dragging && i == pressed; i.Held = go(i.Held, held ? 1 : 0, 18); if (held) continue; i.OffU = Math.Abs(i.OffU) < 0.3 ? 0 : go(i.OffU, 0, 14); i.OffV = Math.Abs(i.OffV) < 0.3 ? 0 : go(i.OffV, 0, 14); }
            Items.RemoveAll(i => { if (i.GrowTo == 0 && i.Grow <= 0.01) { if (i.Thumb != null) { i.Thumb.Dispose(); i.Thumb = null; } return true; } return false; });
            if (Hide < 1 && Progress.Moving) busy = true; Opacity = fade && Hide < 0.995 ? 1 - Hide : 1; Arrange2(); InHand(); InvalidateVisual(); if (!busy) { CompositionTarget.Rendering -= Frame; running = false; }
        }

        double W(DockItem i) { return i.Kind == Kind.Separator ? 14 : i.Kind == Kind.MinWin ? Base * 1.25 : Base; }
        double barStart, barLen;
        void Arrange2()
        {
            double len = win.Vert ? ActualHeight : ActualWidth, fit = 1; double total = Items.Sum(i => (W(i) + Gap) * i.Grow) + Gap; if (len < 200) len = 200; if (total > len - 20) fit = (len - 20) / total;
            double start = (len - total * fit) / 2 + Gap * fit / 2, x = start, range = (Base + Gap) * 2.7 * fit; var b0 = new double[Items.Count]; var sz = new double[Items.Count];
            for (int k = 0; k < Items.Count; k++)
            {
                var i = Items[k]; double w = (W(i) + Gap) * i.Grow * fit; b0[k] = x; double d = Math.Abs(mouse - (x + w / 2)), g = d < range ? Math.Pow(Math.Cos(d / range * Math.PI / 2), 2) : 0;
                double m = i.Kind == Kind.Separator ? 1 : 1 + (Max / (Base * fit) - 1) * amp * g; sz[k] = w * m; x += w;
            }
            double end = x, mt = sz.Sum(), rest = end - start, mm = Math.Max(start, Math.Min(end, mouse)), at = 0, acc = 0;
            for (int k = 0; k < Items.Count; k++) { double w = (k + 1 < Items.Count ? b0[k + 1] : end) - b0[k]; if (mm <= b0[k] + w || k == Items.Count - 1) { at = acc + (w > 0 ? (mm - b0[k]) / w : 0) * sz[k]; break; } acc += sz[k]; }
            double p = amp > 0 ? mm - at : start; if (p < 6) p = Math.Min(6, start); if (p + mt > len - 6) p = Math.Max(6, len - 6 - mt); barStart = p - Gap * fit / 2 - 3; barLen = mt + Gap * fit + 6;
            for (int k = 0; k < Items.Count; k++) { var i = Items[k]; double full = W(i) + Gap; i.Pos = p; i.Size = sz[k] * W(i) / full; i.Pos += sz[k] * Gap / full / 2; p += sz[k]; }
        }
        /// u: along the edge, v: distance from the edge
        Rect At(double u, double v, double su, double sv)
        {
            if (!fade) v -= Hide * (Base + PadV * 2 + EdgeGap + 16);
            switch (win.Edge) { case 0: return new Rect(u, ActualHeight - v - sv, su, sv); case 3: return new Rect(u, v, su, sv); case 1: return new Rect(v, u, sv, su); default: return new Rect(ActualWidth - v - sv, u, sv, su); }
        }
        double Lift(DockItem i) { if (i.BounceAt < 0) return 0; double e = (clock - i.BounceAt) % 0.65 / 0.65; return Math.Sin(e * Math.PI) * Base * 0.62; }
        Rect IconRect(DockItem i) { double s = i.Size, u = i.Pos + i.OffU, v = EdgeGap + PadV + Lift(i) + i.OffV; if (i.Kind == Kind.MinWin) return At(u, v, s, s * 0.72); if (i.Held > 0) { double z = s + (Math.Max(s, Base * 1.12) - s) * i.Held; u -= (z - s) / 2; v -= (z - s) / 2; s = z; } return At(u, v, s, s); }
        /// The dragged icon hangs on the pointer; its place in the row stays open below it.
        void InHand() { if (!Dragging || dragOut || pressed == null) return; pressed.OffU = dragU - pressed.Pos - pressed.Size / 2; pressed.OffV = Math.Max(-EdgeGap - PadV, Math.Min(win.Thick - Base * 1.2 - EdgeGap - PadV, dragV - EdgeGap - PadV - pressed.Size / 2)); }
        public RECT ToPx(Rect r) { RECT w; N.GetWindowRect(win.H, out w); double s = win.Mon.Scale; return new RECT(w.L + (int)(r.X * s), w.T + (int)(r.Y * s), w.L + (int)(r.Right * s), w.T + (int)(r.Bottom * s)); }
        public RECT RectPx(DockItem i) { return ToPx(IconRect(i)); }
        public RECT RestRectPx() { double h = Hide; Hide = 0; double t = Items.Sum(i => (W(i) + Gap) * i.Grow) + Gap, l = win.Vert ? ActualHeight : ActualWidth; var r = ToPx(At((l - t) / 2, EdgeGap, t, Base + PadV * 2)); Hide = h; return r; }
        /// Where a window should fly to when minimised.
        public RECT TargetFor(AppWin w) { var i = Items.FirstOrDefault(x => x.Kind == Kind.MinWin && x.Wins[0].H == w.H) ?? Items.FirstOrDefault(x => x.IsApp && x.Wins.Any(y => y.H == w.H)); if (i != null && i.Size > 4) return RectPx(i); var r = RestRectPx(); return win.Vert ? new RECT(r.L, r.B - 60, r.R, r.B) : new RECT(r.R - 60, r.T, r.R, r.B); }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 2 || (win.Vert ? ActualHeight : ActualWidth) < 200) return; if (Hide > 0.995) { win.MoveBack(new Rect(), 0, false); if (Cfg.B("normal.actbarshow") && win.Mode != 4) { double L = win.Vert ? ActualHeight : ActualWidth, sl = L * Cfg.D("normal.actbarwidth", 100) / 100 - 8, sh = Math.Max(3, Cfg.D("normal.actbarheight", 2)), h0 = Hide; Hide = 0; var pr = At(L / 2 + L * Cfg.D("normal.actbaroffset") / 100 - sl / 2, 1, sl, sh); Hide = h0; dc.DrawRoundedRectangle(Look.Br(Look.Pick("themes.actbarcolor", Color.FromArgb(150, 160, 160, 170))), null, pr, sh / 2, sh / 2); } foreach (var i in Items) if (i.Thumb != null) i.Thumb.Move(new RECT(-9000, -9000, -8990, -8990)); wheel.Off(); return; }
            var bg = At(barStart, EdgeGap, Math.Max(1, barLen), Base + PadV * 2); double rad = Cfg.D("themes.radius_dock", 32) / 100 * (Base + PadV * 2);
            if (skin != null) { skin.Draw(dc, bg, win.Edge); win.MoveBack(new Rect(), 0, false); }
            else
            {
                bool frost = Look.Glass >= 4; win.MoveBack(bg, rad, !frost && !(fade && Hide > 0.25)); var q = bg; q.Inflate(-0.5, -0.5); rad = Math.Min(rad, Math.Min(bg.Width, bg.Height) / 2);
                for (int i = 1; i <= shade.Length; i++) { var z = bg; z.Inflate(i, i); z.Offset(0, win.Vert ? 0 : 1); dc.DrawRoundedRectangle(null, shade[i - 1], z, rad + i, rad + i); }
                if (frost) Glassy(dc, bg, new RectangleGeometry(bg, rad, rad), shot != null ? Lens.Tint("dock", shot, ToPx(bg)) : Look.A(Look.Opacity("dock"), Look.Tint)); bool shine = Lens.Shine; if (shine) dc.DrawRoundedRectangle(Lens.Gloss, null, bg, rad, rad);
                double st = Cfg.B("themes.enable_dock") ? Cfg.D("themes.stroke_dock", 40) / 100 : 0.4; if (shine) { dc.PushOpacity(Math.Min(1, st * 2)); dc.DrawRoundedRectangle(null, new Pen(Lens.Rim, 1.1), q, rad, rad); dc.Pop(); } else dc.DrawRoundedRectangle(null, new Pen(Look.Br(Color.FromArgb((byte)(255 * st * (Look.Dark ? 0.5 : 1)), 255, 255, 255)), 1.2), q, rad, rad);
            }
            var hit = Look.Br(Color.FromArgb(1, 0, 0, 0)); dc.DrawRectangle(hit, null, At(barStart, 0, Math.Max(1, barLen), Base + PadV * 2 + EdgeGap)); bool reflect = Cfg.B("themes.enable_iconreflection") && win.Edge == 0;
            DockItem gear = null; foreach (var i in Items.OrderBy(i => i.Held > 0))
            {
                if (i.Ghost && dragOut || i.Grow < 0.02 && !i.Ghost) continue; var r = IconRect(i);
                if (i.Kind == Kind.Separator) { var m = i.Pos + i.OffU + i.Size / 2; if (skin != null && skin.Sep != null) dc.DrawImage(skin.Sep, At(m - 4, EdgeGap + PadV, 8, Base)); else dc.DrawRectangle(Look.Br(Look.Dark ? Color.FromArgb((byte)(70 * i.Grow), 255, 255, 255) : Color.FromArgb((byte)(60 * i.Grow), 0, 0, 0)), null, At(m - 0.5, EdgeGap + PadV + 3, 1, Base - 6)); continue; }
                var hitR = r; if (amp > 0) dc.DrawRectangle(hit, null, hitR);
                bool hot = i == hover && Over; if (hot && (effect == 2 || effect == 5)) { var z = r; z.Inflate(3, 3); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(60, 255, 255, 255)), null, z, 10, 10); }
                if (hot && effect >= 3) { double a = Cfg.D("normal.dockicoeffect_bglight", 50) / 100; var z = r; z.Inflate(r.Width * .28, r.Height * .28); dc.DrawRectangle(new RadialGradientBrush(Color.FromArgb((byte)(150 * a), 255, 255, 255), Color.FromArgb(0, 255, 255, 255)), null, z); }
                dc.PushOpacity(i.Ghost ? 1 : Math.Min(1, i.Grow));
                if (i.Kind == Kind.MinWin)
                {
                    var o = r; if (i.Thumb == null && i.Grow > 0.9 && i.Wins.Count > 0 && !Genie.Busy(i.Wins[0].H)) i.Thumb = new GlassThumb(i.Wins[0].H); if (i.Thumb != null) i.Thumb.Move(ToPx(r)); else dc.DrawRoundedRectangle(Look.CardB, null, r, 5, 5);
                    if (i.Icon != null) { double z = r.Width * 0.42; i.Thumb?.Badge(i.Icon, ToPx(new Rect(r.Right - z * 0.85, r.Bottom - z * 0.8, z, z))); }
                }
                else if (i.Kind == Kind.Clock && i.IconFile == null) Art.Clock(dc, r, DateTime.Now);
                else if (i.Icon != null) { bool turn = i.Wheel != null && gear == null && i.Grow > 0.5 && Hide < 0.995; if (turn) { gear = i; wheel.At(i, r); } dc.DrawImage(turn ? i.Still : i.Icon, r); if (reflect) Reflect(dc, i.Icon, r); }
                if (i.Kind == Kind.Battery) Art.Txt(dc, Sys.BatteryPct + "%", r.Width * 0.17, Brushes.White, r.X + r.Width / 2, r.Y + r.Height * 0.74, FontWeights.Bold);
                if (hot && (effect == 3 || effect == 4 || effect == 5) && i.Icon != null) { dc.PushOpacityMask(new ImageBrush(i.Icon)); dc.DrawRectangle(Look.Br(Color.FromArgb((byte)(Cfg.D("normal.dockicoeffect_icolight", 50) * 0.9), 255, 255, 255)), null, r); dc.Pop(); }
                if ((i.Press > 0.02 || i == dropOn) && i.Icon != null) { dc.PushOpacityMask(new ImageBrush(i.Icon)); dc.DrawRectangle(Look.Br(Color.FromArgb((byte)(90 * Math.Max(i.Press, i == dropOn ? 1 : 0)), 0, 0, 0)), null, r); dc.Pop(); }
                dc.Pop();
                if (i.IsApp && i.Wins.Count > 0 && !i.Ghost && Cfg.B("normal.isrunning", true))
                {
                    double m = i.Pos + i.OffU + i.Size / 2; var fw = Tracker.OwnFront ?? Tracker.Front; bool front = fw != null && i.Wins.Contains(fw) && !fw.Min;
                    if (skin != null && skin.Run != null) { double rw = skin.Run.Width * 0.8, rh = skin.Run.Height * 0.8; dc.DrawImage(skin.Run, At(m - rw / 2, EdgeGap + skin.RunOffset, rw, rh)); }
                    else dc.DrawRoundedRectangle(front ? Look.AccentB : Look.Br(Look.Dark ? Color.FromArgb(220, 255, 255, 255) : Color.FromArgb(170, 0, 0, 0)), null, At(m - (front ? 4 : 2), EdgeGap + Math.Max(0.5, PadV / 2 - 2), front ? 8 : 4, 4), 2, 2);
                }
                var pg = Progress.Of(i); if (pg != null) Progress.Draw(dc, pg, r, clock);
                if (i.Attention) { double z = Math.Max(12, r.Width * 0.27); dc.DrawEllipse(Look.Br(Color.FromRgb(255, 59, 48)), new Pen(Brushes.White, 1), new Point(r.Right - z * 0.55, r.Y + z * 0.6), z / 2, z / 2); }
            }
            if (hover != null && Over && !Dragging && hover.Kind != Kind.Separator && Cfg.B("normal.showicontag", true) && !Preview.IsOpen && Hide < 0.3) Label(dc, hover);
            if (gear == null) wheel.Off();
        }
        /// The gear turns in a layer of its own, so the rest of the Dock is not drawn again for it.
        class Turner : DrawingVisual
        {
            readonly RotateTransform turn = new RotateTransform(); readonly MatrixTransform place = new MatrixTransform(); DockItem of; double speed, from, since; bool on; object drawn;
            public Turner() { var g = new TransformGroup(); g.Children.Add(turn); g.Children.Add(place); Transform = g; }
            public void At(DockItem i, Rect r)
            {
                if (drawn != i.Wheel) { using (var dc = RenderOpen()) dc.DrawImage(i.Wheel, new Rect(0, 0, 256, 256)); drawn = i.Wheel; } turn.CenterX = i.Axis.X; turn.CenterY = i.Axis.Y; place.Matrix = new Matrix(r.Width / 256, 0, 0, r.Height / 256, r.X, r.Y); Opacity = Math.Min(1, i.Grow); of = i;
                if (on && speed == Motion.GearTime) return; from = turn.Angle; since = Beat.Now; speed = Motion.GearTime; on = true; Beat.On(this, now => turn.Angle = (from + (now - since) / speed * (Cfg.B("visual.gearleft") ? -360 : 360)) % 360);
            }
            public void Off() { if (!on) return; Beat.Off(this); on = false; Opacity = 0; }
        }
        readonly Turner wheel = new Turner(); protected override int VisualChildrenCount { get { return 1; } } protected override Visual GetVisualChild(int i) { return wheel; }
        static void Reflect(DrawingContext dc, ImageSource s, Rect r)
        {
            double op = 1 - Cfg.D("themes.opacity_iconreflection", 60) / 100, off = Cfg.D("themes.offset_iconreflection", 0); dc.PushOpacityMask(new LinearGradientBrush(Color.FromArgb((byte)(255 * op), 0, 0, 0), Colors.Transparent, 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, r.Bottom), EndPoint = new Point(0, r.Bottom + r.Height * 0.45) });
            dc.PushClip(new RectangleGeometry(new Rect(r.X, r.Bottom, r.Width, r.Height * 0.45))); dc.PushTransform(new ScaleTransform(1, -1, 0, r.Bottom - r.Height * 0.06 + off / 2)); dc.DrawImage(s, r); dc.Pop(); dc.Pop(); dc.Pop();
        }
        void Label(DrawingContext dc, DockItem i)
        {
            var s = i.Name; if (string.IsNullOrEmpty(s)) return; var t = new FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Look.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 13 * Look.FontScale, Look.FgB, 1.25) { MaxTextWidth = 260, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
            var r = IconRect(i); double w = t.Width + 22, h = t.Height + 10, x, y; Geometry arrow;
            if (win.Edge == 0) { x = r.X + r.Width / 2 - w / 2; y = r.Y - h - 11; arrow = Geometry.Parse("M-6,0 L6,0 L0,6 Z"); } else if (win.Edge == 3) { x = r.X + r.Width / 2 - w / 2; y = r.Bottom + 11; arrow = Geometry.Parse("M-6,0 L6,0 L0,-6 Z"); } else if (win.Edge == 1) { x = r.Right + 11; y = r.Y + r.Height / 2 - h / 2; arrow = Geometry.Parse("M0,-6 L0,6 L-6,0 Z"); } else { x = r.X - w - 11; y = r.Y + r.Height / 2 - h / 2; arrow = Geometry.Parse("M0,-6 L0,6 L6,0 Z"); }
            if (!win.Vert) x = Math.Max(4, Math.Min(ActualWidth - w - 4, x)); var c = Look.Dark ? Color.FromArgb(238, 48, 48, 52) : Color.FromArgb(242, 244, 244, 247); if (Cfg.B("themes.enable_icontag")) c.A = (byte)(Cfg.D("themes.opacity_icontag", 90) * 2.55);
            var ap = win.Edge == 0 ? new Point(r.X + r.Width / 2, y + h) : win.Edge == 3 ? new Point(r.X + r.Width / 2, y) : win.Edge == 1 ? new Point(x, r.Y + r.Height / 2) : new Point(x + w, r.Y + r.Height / 2);
            var box = new Rect(x, y, w, h); arrow = arrow.Clone(); arrow.Transform = new TranslateTransform(ap.X, ap.Y); var one = Geometry.Combine(new RectangleGeometry(box, 7, 7), arrow, GeometryCombineMode.Union, null);
            for (int k = 1; k <= 6; k++) { var z = box; z.Inflate(k, k); dc.DrawRoundedRectangle(null, shade[k + 1], z, 7 + k, 7 + k); }
            if (Look.Glass == 5 && shot != null && !Cfg.B("themes.enable_icontag")) Glassy(dc, one.Bounds, one, Lens.Tint("window", shot, ToPx(box))); else dc.DrawGeometry(Look.Br(c), null, one); dc.DrawGeometry(null, new Pen(Lens.Shine ? Lens.Rim : Look.LineB, 0.8), one); dc.DrawText(t, new Point(x + 11, y + 5));
        }

        // ---- mouse
        DockItem Hit(Point p) { double u = win.Vert ? p.Y : p.X; foreach (var i in Items) if (u >= i.Pos - Gap / 2 && u < i.Pos + i.Size + Gap / 2) return i; return null; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this); mouse = win.Vert ? p.Y : p.X; Over = true; var h = Hit(p); if (h != hover && !Dragging) { hover = h; preview.Stop(); if (Preview.IsOpen && h != null && h.IsApp && h.Wins.Count > 0) Preview.ShowFor(h, RectPx(h), win.Edge); else { Preview.HideSoon(); if (h != null && h.IsApp && h.Wins.Count > 0 && !h.NoPreview && Cfg.B("DWMThumbnail.enabled", true)) { preview.Interval = TimeSpan.FromMilliseconds(100 + Cfg.D("DWMThumbnail.delay", 4) * 100); preview.Start(); } } }
            if (pressed != null && !Dragging && e.LeftButton == MouseButtonState.Pressed && (p - downAt).Length > 7 && !Cfg.B("normal.lockicon") && (pressed.Pinned || pressed.IsApp)) BeginDrag();
            if (Dragging) Drag(p); Wake();
        }
        protected override void OnMouseLeave(MouseEventArgs e) { if (Dragging) return; Over = false; hover = null; preview.Stop(); Preview.HideSoon(); Wake(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { downAt = e.GetPosition(this); pressed = Hit(downAt); if (pressed != null && pressed.Kind == Kind.Separator && !pressed.Pinned) pressed = null; if (e.ClickCount == 2 && pressed != null && pressed.Kind == Kind.Folder && Cfg.B("normal.folderdbl", true)) { var fp = pressed.Path; pressed = null; Popup.CloseAll(); Tracker.Launch("explorer.exe", "\"" + fp + "\""); return; } CaptureMouse(); Wake(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            letGo = true; ReleaseMouseCapture(); letGo = false; var it = pressed; pressed = null; if (Dragging) { EndDrag(it); return; }
            if (it != null && Hit(e.GetPosition(this)) == it) { preview.Stop(); Preview.Hide(); Log.Try("dock click", () => DockActions.Click(it, this)); }
            Wake();
        }
        /// The mouse was taken away in the middle of a drag (lock screen, another program in front): the icon goes back to its place.
        bool letGo; protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (letGo) return; var it = pressed; pressed = null; if (Dragging && it != null) { dragOut = false; EndDrag(it); } Wake(); }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { preview.Stop(); Preview.Hide(); var it = Hit(e.GetPosition(this)); Log.Try("dock menu", () => DockActions.ContextMenu(it, this)); }
        protected override void OnMouseUp(MouseButtonEventArgs e) { base.OnMouseUp(e); if (e.ChangedButton == MouseButton.Middle) { var it = Hit(e.GetPosition(this)); if (it != null && it.IsApp) { Bounce(it); Tracker.Launch(it.Path, it.Args); } } }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { var it = Hit(e.GetPosition(this)); if (it != null && it.IsApp && it.Wins.Count > 0) { if (e.Delta > 0) Tracker.Activate(it.Wins[0].H); else foreach (var w in it.Wins) Tracker.Minimize(w.H); } }
        public void Bounce(DockItem i) { if (Cfg.B("normal.jumpicon", true)) { i.BounceAt = clock; Wake(); } }
        public Point AnchorPx(DockItem i) { var r = i == null ? new RECT(N.Cursor().X, N.Cursor().Y, N.Cursor().X, N.Cursor().Y) : RectPx(i); int g = (int)(10 * win.Mon.Scale); return win.Edge == 0 ? new Point((r.L + r.R) / 2, r.T - g) : win.Edge == 3 ? new Point((r.L + r.R) / 2, r.B + g) : win.Edge == 1 ? new Point(r.R + g, (r.T + r.B) / 2) : new Point(r.L - g, (r.T + r.B) / 2); }
        public Point AnchorAlign { get { return win.Edge == 0 ? new Point(0.5, 1) : win.Edge == 3 ? new Point(0.5, 0) : win.Edge == 1 ? new Point(0, 0.5) : new Point(1, 0.5); } }

        // ---- drag to reorder / remove
        double Away(Point p) { return win.Edge == 0 ? ActualHeight - p.Y : win.Edge == 3 ? p.Y : win.Edge == 1 ? p.X : ActualWidth - p.X; }
        void BeginDrag()
        {
            Dragging = true; hover = null; preview.Stop(); Preview.Hide(); pressed.Ghost = true; grab = (win.Vert ? downAt.Y : downAt.X) - pressed.Pos - pressed.Size / 2; if (Math.Abs(grab) > pressed.Size / 2) grab = 0;
            // outside the Dock's own window the picture is carried by a small window
            var pic = pressed.Icon; if (pressed.Kind == Kind.Clock && pressed.IconFile == null) pic = Icons.Render(dc => Art.Clock(dc, new Rect(0, 0, 256, 256), DateTime.Now)); ghost = new Ghost(pressed.Kind == Kind.Separator ? null : pic, Base * 1.12); ghost.Show();
        }
        void Drag(Point p)
        {
            double v = Away(p), u = win.Vert ? p.Y : p.X; bool was = dragOut; dragOut = v > Math.Min(Base * 2.4 + EdgeGap, win.Thick - Base * 0.7) || v < -40; dragU = u - grab; dragV = v; ghost.Out(dragOut, pressed.Pinned); if (dragOut) return; if (was) pressed.Held = 1;
            int at = 0; var others = pinned.Where(i => i != pressed).ToList(); foreach (var i in others) if (dragU > i.Pos + i.Size / 2) at++;
            if (pressed.Kind != Kind.Trash && others.Count > 0 && others[others.Count - 1].Kind == Kind.Trash) at = Math.Min(at, others.Count - 1); // the trash stays at the end
            if (pinned.IndexOf(pressed) == at) return; Arrange2(); var old = Items.ToDictionary(i => i, i => i.Pos + i.OffU); pressed.Pinned = true; pinned.Remove(pressed); pinned.Insert(Math.Min(at, pinned.Count), pressed); Items.Remove(pressed); Rebuild(false);
            Arrange2(); double was2; foreach (var i in Items) if (i != pressed && old.TryGetValue(i, out was2)) i.OffU = was2 - i.Pos; InHand();
        }
        /// debug.drag=place,distance,height in quiet mode: carries one icon without the mouse, for pictures of the movement.
        void TestDrag() { var q = Cfg.S("debug.drag").Split(',').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); if (q.Length < 3) return; if (!Dragging) { pressed = pinned[(int)q[0]]; double c = pressed.Pos + pressed.Size / 2; downAt = win.Vert ? new Point(ActualWidth - 30, c) : new Point(c, ActualHeight - 30); BeginDrag(); tdAt = clock; } double k = Math.Min(1, (clock - tdAt) / 0.8), du = q[1] * k; var p = win.Vert ? new Point(ActualWidth - 30, downAt.Y + du) : new Point(downAt.X + du, ActualHeight - 30 - q[2] * k); mouse = win.Vert ? p.Y : p.X; Over = true; Drag(p); if (q.Length > 3 && clock - tdAt > q[3]) { Cfg.Set("debug.drag", "", false); var it = pressed; pressed = null; EndDrag(it); } }
        double tdAt;
        void EndDrag(DockItem it) { Dragging = false; it.Ghost = false; if (dragOut) it.OffU = it.OffV = it.Held = 0; if (ghost != null) ghost.Close(); ghost = null; if (dragOut && it.Pinned) { if (it.Kind != Kind.Trash) { Themes.Play("deletefile"); Unpin(it); } } else if (it.Kind != Kind.MinWin && pinned.Contains(it)) Save(); dragOut = false; Over = false; Rebuild(false); }

        // ---- files dropped from Explorer
        protected override void OnDragOver(DragEventArgs e)
        {
            e.Effects = DragDropEffects.None; e.Handled = true; if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return; dropOver = true; var p = e.GetPosition(this); mouse = win.Vert ? p.Y : p.X; var h = Hit(p); dropOn = null;
            if (h != null) { double f = ((win.Vert ? p.Y : p.X) - h.Pos) / Math.Max(1, h.Size); if (f > 0.2 && f < 0.8 && (h.IsApp || h.Kind == Kind.Trash || h.Kind == Kind.Folder)) dropOn = h; }
            dropAt = 0; foreach (var i in pinned) if (mouse > i.Pos + i.Size / 2) dropAt++; e.Effects = dropOn != null && dropOn.Kind == Kind.Trash ? DragDropEffects.Move : dropOn != null && dropOn.Kind == Kind.Folder ? DragDropEffects.Copy : DragDropEffects.Link; e.Effects &= e.AllowedEffects; if (e.Effects == DragDropEffects.None) e.Effects = e.AllowedEffects & DragDropEffects.Copy; Wake();
        }
        protected override void OnDragLeave(DragEventArgs e) { dropOver = false; dropOn = null; Wake(); }
        protected override void OnDrop(DragEventArgs e)
        {
            var f = e.Data.GetData(DataFormats.FileDrop) as string[]; var on = dropOn; int at = dropAt; dropOver = false; dropOn = null; e.Handled = true; Wake(); if (f == null) return;
            Dispatcher.BeginInvoke(new Action(() => Log.Try("drop", () =>
            {
                if (on != null && on.Kind == Kind.Trash) { Files.Recycle(f); return; }
                if (on != null && on.Kind == Kind.Folder) { Files.Copy(f, on.Path); return; }
                if (on != null && on.IsApp) { Tracker.Launch(on.Match ?? on.Path, string.Join(" ", f.Select(x => "\"" + x + "\""))); return; }
                foreach (var x in f) { var it = FromFile(x); if (HasPinned(it.Path)) continue; it.Grow = 0; Pin(it, at++); }
            })));
        }

        // ---- minimise / restore animation
        void OnMin(AppWin w) { if (!Cfg.B("minimize.enabled", true) || Cfg.List("minimize.blacklist").Contains(w.Exe)) return; if (!Cfg.B("minimize.mintoico", true) && !Items.Any(i => i.Kind == Kind.MinWin && i.Wins[0].H == w.H)) { w.Min = true; Rebuild(false); foreach (var i in Items.Where(i => i.Kind == Kind.MinWin)) if (i.Wins[0].H == w.H) i.Grow = 0.3; Arrange2(); } Genie.Play(w.H, w.Last, () => TargetFor(w), win.Edge, false, Wake); }
        public void Restore(AppWin w) { if (Tracker.Ours(w.H)) { Tracker.Activate(w.H); return; } if (Cfg.B("minimize.enabled", true) && N.IsIconic(w.H) && w.Last.W > 50 && !Cfg.List("minimize.blacklist").Contains(w.Exe)) { foreach (var i in Items) if (i.Thumb != null && i.Wins.Count > 0 && i.Wins[0].H == w.H) { i.Thumb.Dispose(); i.Thumb = null; } var t = TargetFor(w); Genie.Play(w.H, w.Last, () => t, win.Edge, true, () => Tracker.Activate(w.H)); } else Tracker.Activate(w.H); }
    }

    /// The icon under the cursor while it is dragged.
    class Ghost : Window
    {
        IntPtr h; readonly System.Windows.Controls.Image img; readonly System.Windows.Controls.Border tag; readonly double size;
        public Ghost(ImageSource s, double sz)
        {
            size = sz; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Topmost = true; IsHitTestVisible = false; SizeToContent = SizeToContent.WidthAndHeight; Left = Top = -9000;
            img = new System.Windows.Controls.Image { Source = s, Width = sz, Height = sz, Opacity = 0.9 }; tag = new System.Windows.Controls.Border { Child = UI.Text(Lang.T("Remove"), 12), Background = Look.Br(Look.A(0.93, Look.Tint)), CornerRadius = new CornerRadius(6), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Hidden, HorizontalAlignment = HorizontalAlignment.Center }; Content = UI.Col(tag, img);
        }
        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); h = new WindowInteropHelper(this).Handle; N.AddEx(h, N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TRANSPARENT); }
        void Follow() { var c = N.Cursor(); RECT r; N.GetWindowRect(h, out r); N.SetWindowPos(h, N.TOPMOST, c.X - r.W / 2, c.Y - (int)(r.H * 0.65), 0, 0, N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
        bool shown; public void Out(bool o, bool say) { if (o) { tag.Visibility = say ? Visibility.Visible : Visibility.Hidden; Follow(); } else if (shown) N.SetWindowPos(h, IntPtr.Zero, -9000, -9000, 0, 0, N.SWP_NOSIZE | N.SWP_NOZORDER | N.SWP_NOACTIVATE); shown = o; }
    }

    /// A picture skin for the Dock bar (themes\<name>\dockskin), cut in nine.
    public class Skin
    {
        public BitmapSource Bg, Run, Sep; public double RunOffset; Thickness clip, space;
        public static Skin Load(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Contains("..")) return null; var d = Path.Combine(Themes.Dir, name, "dockskin"); var f = Path.Combine(d, "config.ini"); if (!System.IO.File.Exists(f)) return null;
            var ini = Ini.Load(f); Func<string, double> n = k => { double v; double.TryParse(ini.Get("config", k, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v); return v; };
            Func<string, BitmapSource> img = k => { var v = (Look.Dark ? ini.Get("config", k + "_dark") : null) ?? ini.Get("config", k); if (v == null) return null; var p = Path.Combine(d, Path.GetFileName(v)); if (!System.IO.File.Exists(p)) return null; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(p); b.EndInit(); b.Freeze(); return b; };
            var s = new Skin { Bg = img("bg"), Run = img("run"), Sep = img("delimiter"), RunOffset = n("runoffset"), clip = new Thickness(n("clip_left"), n("clip_top"), n("clip_right"), n("clip_bottom")), space = new Thickness(n("space_left"), n("space_top"), n("space_right"), n("space_bottom")) }; return s.Bg == null ? null : s;
        }
        public void Draw(DrawingContext dc, Rect bar, int edge)
        {
            // the picture is larger than the bar by the 'space' margins (shadow)
            double w = Bg.PixelWidth, h = Bg.PixelHeight; bool v = edge == 1 || edge == 2; Rect o;
            if (v) { dc.PushTransform(new RotateTransform(edge == 1 ? 90 : -90, bar.X + bar.Width / 2, bar.Y + bar.Height / 2)); bar = new Rect(bar.X + bar.Width / 2 - bar.Height / 2, bar.Y + bar.Height / 2 - bar.Width / 2, bar.Height, bar.Width); }
            double sl = Math.Max(0, space.Left), st = Math.Max(0, space.Top), sr = Math.Max(0, space.Right), sb = Math.Max(0, Math.Min(space.Bottom, 14)); o = new Rect(bar.X - sl + 8, bar.Y - st, bar.Width + sl + sr - 16, bar.Height + st + sb);
            double[] sx = { 0, clip.Left, w - clip.Right, w }, sy = { 0, clip.Top, h - clip.Bottom, h }, dx = { o.X, o.X + clip.Left, o.Right - clip.Right, o.Right }, dy = { o.Y, o.Y + Math.Min(clip.Top, o.Height / 2), o.Bottom - Math.Min(clip.Bottom, o.Height / 2), o.Bottom };
            for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) { double cw = sx[x + 1] - sx[x], ch = sy[y + 1] - sy[y], tw = dx[x + 1] - dx[x], th = dy[y + 1] - dy[y]; if (cw < 1 || ch < 1 || tw <= 0 || th <= 0) continue; var br = new ImageBrush(Bg) { Viewbox = new Rect(sx[x] / w, sy[y] / h, cw / w, ch / h), Stretch = Stretch.Fill }; dc.DrawRectangle(br, null, new Rect(dx[x], dy[y], tw + 0.3, th + 0.3)); }
            if (v) dc.Pop();
        }
    }
}
