// Launchpad: full-screen app grid with pages, folders, search and drag to arrange.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    public class Launchpad : Window
    {
        static Launchpad me; public static bool IsOpen { get { return me != null && !me.closing; } } bool closing;
        class Cell { public string Name, Id; public List<Cell> Kids; public bool Folder { get { return Kids != null; } } }
        static List<Cell> cells; static string FileName { get { return Path.Combine(Cfg.Data, Cfg.I("normal.padicotype") == 2 ? "launchpad-own.ini" : "launchpad.ini"); } } bool hold;
        readonly Grid root = new Grid(); readonly Canvas canvas = new Canvas { ClipToBounds = true }; readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom }; readonly TranslateTransform slide = new TranslateTransform(); readonly TextBox search; int page, pages = 1, cols, rows; double cw, ch, w, h, padX, padY; List<Cell> shown; Mon mon; Cell drag; Border dragView; Point down; bool moved; Cell folder; Border folderView;

        public static void Toggle() { if (IsOpen) Hide(); else Open(); }
        public static new void Hide() { if (me != null) me.FadeOut(); }
        public static async void Preload() { await Task.Run(() => AppList.All()); Load(); if (Cfg.B("launchpad.ready")) Icons.Prefetch(cells.SelectMany(c => c.Folder ? c.Kids : new List<Cell> { c }).Select(c => Src(c.Id)).ToList()); }
        static void Load()
        {
            var apps = AppList.All(); int src = Cfg.I("normal.padicotype", 0); var hide = new HashSet<string>(Cfg.List("launchpad.hidden")); var by = apps.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First()); var l = new List<Cell>(); var used = new HashSet<string>(); var ini = Ini.Load(FileName);
            if (src == 1) { foreach (var d in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory }) foreach (var f in Directory.GetFiles(Environment.GetFolderPath(d)).Where(f => !f.EndsWith(".ini"))) l.Add(new Cell { Name = Path.GetFileNameWithoutExtension(f), Id = f }); cells = l; return; }
            foreach (var s in ini.Sections) { var kids = s.Items.Where(i => i.Key == "app").Select(i => i.Value).Where(i => by.ContainsKey(i) || i.Contains("\\") && File.Exists(i)).Select(i => { used.Add(i); return new Cell { Name = by.ContainsKey(i) ? by[i].Name : Path.GetFileNameWithoutExtension(i), Id = i }; }).Where(c => !hide.Contains(c.Id)).ToList(); if (kids.Count == 0) continue; if (s.Name.StartsWith("folder")) l.Add(new Cell { Name = ini.Get(s.Name, "name", Lang.T("Folder")), Kids = kids }); else l.Add(kids[0]); }
            if (src != 2) foreach (var a in apps) if (!used.Contains(a.Id) && !hide.Contains(a.Id) && !(a.Id.StartsWith("http") || a.Name.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0)) l.Add(new Cell { Name = a.Name, Id = a.Id }); cells = l;
        }
        static void Save() { if (Cfg.I("normal.padicotype", 0) == 1) return; var ini = new Ini(); int n = 0; foreach (var c in cells) { var s = ini.Sec((c.Folder ? "folder" : "app") + ++n, true); if (c.Folder) { s.Items.Add(new KeyValuePair<string, string>("name", c.Name)); foreach (var k in c.Kids) s.Items.Add(new KeyValuePair<string, string>("app", k.Id)); } else s.Items.Add(new KeyValuePair<string, string>("app", c.Id)); } ini.Save(FileName); }
        public static void Reset() { cells = null; }

        static void Open()
        {
            Popup.CloseAll(); Preview.Hide(); if (Cfg.I("normal.padicotype") == 1) cells = null; /* the desktop may have changed */ if (cells == null) Load(); else Newer(); me = new Launchpad(); me.ShowActivated = !Popup.Quiet; me.Show(); if (!Popup.Quiet) { me.Activate(); Tracker.Activate(new WindowInteropHelper(me).Handle); /* a hot corner or a command gives no right to the front by itself */ me.search.Focus(); } if (DockWindow.Me != null) DockWindow.Me.View.Wake();
        }
        static DateTime asked = DateTime.Now;
        /// Programs installed (or removed) since the last look appear without a restart.
        static async void Newer()
        {
            if ((DateTime.Now - asked).TotalMinutes < 2) return; asked = DateTime.Now; try { Func<string> ids = () => string.Join("|", AppList.All().Select(a => a.Id)); var was = ids(); var now = await Task.Run(() => { AppList.All(true); return ids(); }); if (was == now) return; Load(); if (IsOpen && me.drag == null && me.folderView == null) me.Fill(); } catch (Exception e) { Log.Write("new programs", e); }
        }
        DateTime wheel;
        Launchpad()
        {
            mon = Cfg.I("normal.multiscreenpad", 0) == 0 && DockWindow.Me != null ? DockWindow.Me.Mon : Mon.At(Math.Max(1, Cfg.I("normal.multiscreenpad", 1))); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Background = Brushes.Black; AllowsTransparency = true; Title = "Launchpad"; FontFamily = Look.Font; Left = Top = -10000; w = mon.Bounds.W / mon.Scale; h = mon.Bounds.H / mon.Scale; Width = w; Height = h; Opacity = 0;
            Background = Brushes.Transparent; root.Background = new SolidColorBrush(Color.FromRgb(30, 32, 44)); var wp = Wall(); if (wp != null) root.Children.Add(new Image { Source = wp, Stretch = Stretch.UniformToFill }); root.Children.Add(new Border { Background = Look.Br(Color.FromArgb(70, 0, 0, 0)) });
            search = new TextBox { Width = 210, FontSize = 14, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center }; var hint = UI.Text(Lang.T("Search"), 13, Look.Br(Color.FromArgb(150, 255, 255, 255))); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0); var g = new Grid(); g.Children.Add(hint); g.Children.Add(search); var sb = new Border { Child = UI.Row(UI.Glyph(0xE721, 12, Brushes.White).M(0, 0, 8), g), Background = Look.Br(Color.FromArgb(46, 255, 255, 255)), BorderBrush = Look.Br(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, FinderBar.Size + 22, 0, 0) };
            search.TextChanged += (s, e) => { hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; page = 0; Fill(); }; root.Children.Add(canvas); root.Children.Add(sb); root.Children.Add(dots); Content = root; Fill(); PreviewKeyDown += Keys;
            root.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(root); moved = false; if (drag == null) root.CaptureMouse(); }; root.MouseMove += Move; root.MouseLeftButtonUp += Up; MouseWheel += (s, e) => { if (folderView != null || (DateTime.Now - wheel).TotalMilliseconds < 220) return; /* a touchpad sends dozens of small steps */ wheel = DateTime.Now; Go(page + (e.Delta < 0 ? 1 : -1)); }; root.MouseRightButtonUp += (s, e) => { e.Handled = true; var q = N.Cursor(); Menu.Pop(Blank(), q.X, q.Y); }; Deactivated += (s, e) => { if (!hold && !Popup.Open.Any(p => p.Dismiss)) FadeOut(); };
        }
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e); var hw = new WindowInteropHelper(this).Handle; N.AddEx(hw, N.WS_EX_TOOLWINDOW); N.SetWindowPos(hw, IntPtr.Zero, mon.Bounds.L, mon.Bounds.T, mon.Bounds.W, mon.Bounds.H, 0); if (Cfg.B("launchpad.topmost")) N.SetWindowPos(hw, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE); if (DockWindow.Me != null) N.SetWindowPos(DockWindow.Me.H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE); BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
            var z = new ScaleTransform(1.12, 1.12, w / 2, h / 2); canvas.RenderTransform = z; var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; z.BeginAnimation(ScaleTransform.ScaleXProperty, a); z.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        void FadeOut() { if (closing || hold) return; closing = true; Popup.CloseAll(); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)); a.Completed += (s, e) => { Close(); if (me == this) me = null; Rest(); }; BeginAnimation(OpacityProperty, a); if (DockWindow.Me != null) DockWindow.Me.View.Wake(); }

        static BitmapSource wall; static string wallKey;
        /// Wallpaper, shrunk and blurred once, then stretched.
        static BitmapSource Wall()
        {
            try
            {
                var s = new StringBuilder(520); N.SystemParametersInfoStr(0x73, 520, s, 0); var f = s.ToString(); if (!File.Exists(f)) f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper"); if (!File.Exists(f)) return null; var k = f + File.GetLastWriteTime(f).Ticks; if (k == wallKey) return wall; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 480; b.UriSource = new Uri(f); b.EndInit(); int W = b.PixelWidth, H = b.PixelHeight; var im = new Image { Source = b, Width = W + 60, Height = H + 60, Stretch = Stretch.Fill, Effect = new BlurEffect { Radius = Math.Max(4, Cfg.D("themes.blur_pad", 28)), KernelType = KernelType.Gaussian } }; var v = new Canvas { Width = W, Height = H, ClipToBounds = true }; Canvas.SetLeft(im, -30); Canvas.SetTop(im, -30); v.Children.Add(im); v.Measure(new Size(W, H)); v.Arrange(new Rect(0, 0, W, H)); var r = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); wall = r; wallKey = k; return r;
            }
            catch (Exception e) { Log.Write("wallpaper", e); return null; }
        }

        List<MI> Blank()
        {
            var hid = Cfg.List("launchpad.hidden"); return new List<MI> { new MI(Lang.T("Add an icon") + "…", () => { hold = true; var o = new Microsoft.Win32.OpenFileDialog { Filter = "Programs and files|*.exe;*.lnk;*.url;*.*", DereferenceLinks = false, Multiselect = true }; try { if (o.ShowDialog(this) == true) { foreach (var f in o.FileNames) if (!cells.Any(c => c.Id == f)) cells.Add(new Cell { Name = Path.GetFileNameWithoutExtension(f), Id = f }); Save(); page = 999; Fill(); } } finally { hold = false; Activate(); } }), new MI(Lang.T("Sort by name"), () => { cells = cells.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); Save(); Fill(); }),
                new MI(Lang.T("Manage hidden icons") + " (" + hid.Count + ")") { Off = hid.Count == 0, Sub = hid.Count == 0 ? (Func<List<MI>>)null : () => hid.Take(30).Select(id => new MI(AppList.NameOf(id) ?? Path.GetFileNameWithoutExtension(id), () => { Cfg.SetList("launchpad.hidden", hid.Where(x => x != id)); Load(); Fill(); })).ToList() }, MI.Line, new MI(Lang.T("Preferences") + "…", () => { FadeOut(); SettingsWindow.Open("Launchpad"); }) };
        }
        /// Back to the automatic arrangement: forgets order, folders and hidden icons.
        public static void Forget() { try { File.Delete(FileName); } catch (Exception e) { Log.Write("launchpad reset", e); } Cfg.Set("launchpad.hidden", ""); cells = null; }
        /// For the self-test: type into the search box and count what is shown.
        public static int Search(string q) { if (me == null) return -1; me.search.Text = q; return me.shown.Count; }
        void Fill()
        {
            canvas.Children.Clear(); var q = search.Text.Trim(); shown = q == "" ? cells : cells.SelectMany(c => c.Folder ? c.Kids : new List<Cell> { c }).Where(c => c.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); double ico = Cfg.D("normal.padico_size", 84); cw = Math.Max(ico + 30, Cfg.D("normal.padicospace_width", 150)); ch = Math.Max(ico + 44, Cfg.D("normal.padicospace_height", 138)); double top = FinderBar.Size + 74, bot = 130; var dk = DockWindow.Me; if (dk != null && dk.Mon.Handle == mon.Handle) { var rr = dk.View.RestRectPx(); if (dk.Edge == 0) bot = Math.Max(90, (mon.Bounds.B - rr.T) / mon.Scale + 44); if (dk.Edge == 3) top = Math.Max(top, (rr.B - mon.Bounds.T) / mon.Scale + 74); } low = bot; cols = Math.Max(3, (int)((w - 120) / cw)); rows = Math.Max(2, (int)((h - top - bot) / ch)); cols = Math.Min(cols, 9); padX = (w - cols * cw) / 2; padY = top + (h - top - bot - rows * ch) / 2; int per = cols * rows; pages = Math.Max(1, (int)Math.Ceiling(shown.Count / (double)per)); page = Math.Min(page, pages - 1);
            var inner = new Canvas { RenderTransform = slide }; for (int i = 0; i < shown.Count; i++) { var c = shown[i]; if (c == drag) continue; var v = View(c, ico); Put(v, i); inner.Children.Add(v); } canvas.Children.Add(inner); slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = -page * w; Dots();
        }
        void Put(FrameworkElement v, int i) { int per = cols * rows, pg = i / per, r = i % per; Canvas.SetLeft(v, pg * w + padX + (r % cols) * cw); Canvas.SetTop(v, padY + (r / cols) * ch); }
        void Dots() { dots.Children.Clear(); double up = low - 30; dots.Margin = new Thickness(0, 0, 0, up); if (pages > 1) for (int i = 0; i < pages; i++) { int ii = i; var d = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(5), Background = Look.Br(Color.FromArgb(i == page ? (byte)255 : (byte)90, 255, 255, 255)) }; d.MouseLeftButtonUp += (s, e) => { e.Handled = true; Go(ii); }; dots.Children.Add(d); } }
        void Go(int p) { p = Math.Max(0, Math.Min(pages - 1, p)); page = p; slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-page * w, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); Dots(); }
        static string Src(string id) { if (id == null) return ""; return id.Contains("\\") && File.Exists(id) ? id : "shell:AppsFolder\\" + id; }

        Border View(Cell c, double ico, Cell inside = null)
        {
            FrameworkElement pic; if (c.Folder) { var g = new WrapPanel { Width = ico * 0.72, Height = ico * 0.72 }; foreach (var k in c.Kids.Take(9)) { var kk = k; var m = new Image { Width = ico * 0.24, Height = ico * 0.24 }; Lazy(m, kk); g.Children.Add(m); } pic = new Border { Width = ico * 0.88, Height = ico * 0.88, Margin = new Thickness(ico * 0.06), CornerRadius = new CornerRadius(ico * 0.2), Background = Look.Br(Color.FromArgb(70, 255, 255, 255)), Child = g, Padding = new Thickness(ico * 0.07) }; } else { var im = new Image { Width = ico, Height = ico }; Lazy(im, c); pic = im; }
            var t = UI.Text(c.Name, 12.5, Brushes.White); t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = cw - 12; t.Margin = new Thickness(0, 5, 0, 0); pic.HorizontalAlignment = HorizontalAlignment.Center; var b = new Border { Width = cw, Height = ch, Child = UI.Col(pic, t).With(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center; x.Background = Brushes.Transparent; }), Tag = c };
            b.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(root); moved = false; drag = c; dragView = b; root.CaptureMouse(); b.Child.Opacity = 0.7; e.Handled = true; }; b.MouseRightButtonUp += (s, e) => { e.Handled = true; Context(c, inside); }; return b;
        }
        void Lazy(Image m, Cell c) { if (Icons.Ready(Src(c.Id))) { m.Source = Icons.App(Src(c.Id)); return; } Icons.Later(Src(c.Id), Dispatcher, s => { if (!closing) m.Source = s; }); }
        static DispatcherTimer rest; static void Rest() { if (Cfg.B("launchpad.ready")) return; if (rest == null) { rest = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) }; rest.Tick += (s, e) => { rest.Stop(); if (!IsOpen) { Icons.Forget(); Health.Tidy(); } }; } rest.Stop(); rest.Start(); }
        void Context(Cell c, Cell inside)
        {
            var l = new List<MI>(); if (inside != null) { l.Add(new MI(Lang.T("Move out of folder"), () => { inside.Kids.Remove(c); int i = cells.IndexOf(inside); cells.Insert(i + 1, c); if (inside.Kids.Count == 0) cells.Remove(inside); Save(); CloseFolder(); Fill(); })); l.Add(MI.Line); } if (c.Folder) { l.Add(new MI(Lang.T("Open"), () => OpenFolder(c))); l.Add(new MI(Lang.T("Edit name"), () => Ask.Prompt(Lang.T("Edit name"), c.Name, s => { c.Name = s; Save(); if (IsOpen) Fill(); }))); l.Add(new MI(Lang.T("Ungroup"), () => { int i = cells.IndexOf(c); cells.RemoveAt(i); cells.InsertRange(i, c.Kids); Save(); Fill(); })); }
            else { l.Add(new MI(Lang.T("Open"), () => Run(c))); l.Add(new MI(Lang.T("Keep in Dock"), () => { if (DockWindow.Me == null) return; string a, id = c.Id; bool file = id.Contains("\\") && File.Exists(id); DockWindow.Me.View.Pin(file ? DockView.FromFile(id) : id.Contains("!") ? new DockItem { Kind = Kind.App, Path = id, Tag = c.Name, Pinned = true } : ByLink(c)); })); l.Add(new MI(Lang.T("Keep on the top bar"), () => BarApps.AddId(c.Name, c.Id))); l.Add(new MI(Lang.T("Delete this icon"), () => { cells.Remove(c); foreach (var f in cells.Where(x => x.Folder)) f.Kids.Remove(c); cells.RemoveAll(x => x.Folder && x.Kids.Count == 0); if (inside != null) CloseFolder(); Cfg.SetList("launchpad.hidden", Cfg.List("launchpad.hidden").Concat(new[] { c.Id })); Save(); Fill(); })); }
            l.Add(MI.Line); l.Add(new MI(Lang.T("Sort by name"), () => { cells = cells.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); Save(); Fill(); })); l.Add(new MI(Lang.T("Restore hidden icons"), () => { Cfg.Set("launchpad.hidden", ""); Load(); Fill(); })); var p = N.Cursor(); Menu.Pop(l, p.X, p.Y);
        }
        /// Desktop apps are listed by an id, so look their shortcut up in the Start menu to get the program path.
        static DockItem ByLink(Cell c)
        {
            foreach (var d in new[] { Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.StartMenu }) try { var f = Directory.EnumerateFiles(Environment.GetFolderPath(d), c.Name + ".lnk", SearchOption.AllDirectories).FirstOrDefault(); if (f != null) return DockView.FromFile(f); } catch { } return new DockItem { Kind = Kind.File, Path = "shell:AppsFolder\\" + c.Id, Tag = c.Name, Pinned = true };
        }
        void Run(Cell c) { FadeOut(); if (c.Id.Contains("\\") && File.Exists(c.Id)) Tracker.Launch(c.Id); else AppList.Launch(new AppList.App { Name = c.Name, Id = c.Id }); }

        void Move(object s, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return; var p = e.GetPosition(root); if (!moved && (p - down).Length < 8) return; moved = true; if (drag == null) { if (folderView == null) { slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = -page * w + (p.X - down.X); } return; } if (search.Text != "" || folderView != null) return;
            dragView.Child.Opacity = 1; Panel.SetZIndex(dragView, 99); Canvas.SetLeft(dragView, p.X - cw / 2 + page * w); Canvas.SetTop(dragView, p.Y - ch / 2); if (p.X > w - 30 && page < pages - 1 && turn < DateTime.Now) { turn = DateTime.Now.AddMilliseconds(800); Go(page + 1); } if (p.X < 30 && page > 0 && turn < DateTime.Now) { turn = DateTime.Now.AddMilliseconds(800); Go(page - 1); }
        }
        DateTime turn; double low = 130;
        void Up(object s, MouseButtonEventArgs e)
        {
            root.ReleaseMouseCapture(); var p = e.GetPosition(root); var d = drag; drag = null; if (d != null && dragView != null) dragView.Child.Opacity = 1;
            if (!moved) { if (d != null) { if (d.Folder) OpenFolder(d); else Run(d); } else if (folderView != null) CloseFolder(); else FadeOut(); return; }
            if (d == null) { double dx = p.X - down.X; if (folderView == null) Go(page + (dx < -80 ? 1 : dx > 80 ? -1 : 0)); return; } if (search.Text != "" || folderView != null) return;
            int col = Math.Max(0, Math.Min(cols - 1, (int)((p.X - padX) / cw))), row = Math.Max(0, Math.Min(rows - 1, (int)((p.Y - padY) / ch))), at = Math.Min(cells.Count - 1, page * cols * rows + row * cols + col); var over = cells[at]; double fx = (p.X - padX) / cw - col; if (over != d && !d.Folder && fx > 0.28 && fx < 0.72) { if (over.Folder) { cells.Remove(d); over.Kids.Add(d); } else { cells[at] = new Cell { Name = Lang.T("Folder"), Kids = new List<Cell> { over, d } }; cells.Remove(d); } } else { cells.Remove(d); cells.Insert(Math.Min(at, cells.Count), d); } Save(); Fill();
        }
        void OpenFolder(Cell c)
        {
            CloseFolder(); folder = c; double ico = Cfg.D("normal.padico_size", 84); var wp = new WrapPanel { Width = Math.Min(5, Math.Max(3, c.Kids.Count)) * cw }; foreach (var k in c.Kids.ToList()) { var kk = k; var v = View(k, ico, c); v.MouseLeftButtonUp += (s, e) => { e.Handled = true; root.ReleaseMouseCapture(); drag = null; Run(kk); }; wp.Children.Add(v); }
            var t = UI.Text(c.Name, 20, Brushes.White, FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 14); folderView = new Border { Child = UI.Col(t, UI.Scroll(wp).With(x => x.MaxHeight = h * 0.55)), Background = Look.Br(Color.FromArgb(150, 60, 62, 74)), CornerRadius = new CornerRadius(28), Padding = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; folderView.MouseLeftButtonDown += (s, e) => { if (drag == null) e.Handled = true; }; root.Children.Add(folderView); canvas.Opacity = 0.25;
        }
        void CloseFolder() { if (folderView != null) root.Children.Remove(folderView); folderView = null; folder = null; canvas.Opacity = 1; }
        void Keys(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { if (folderView != null) CloseFolder(); else if (search.Text != "") search.Text = ""; else FadeOut(); e.Handled = true; } if (e.Key == Key.Enter && shown.Count > 0 && search.Text != "") { Run(shown[0]); e.Handled = true; } if ((e.Key == Key.Right || e.Key == Key.PageDown) && search.Text == "") { Go(page + 1); e.Handled = true; } if ((e.Key == Key.Left || e.Key == Key.PageUp) && search.Text == "") { Go(page - 1); e.Handled = true; }
        }
    }
}
