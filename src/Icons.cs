// Icon loading, macOS-style icon plates, and the original artwork drawn in code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    public static class Themes
    {
        public static string Dir { get { return Path.Combine(Cfg.Root, "themes"); } }
        public static List<string> With(string sub) { return Directory.Exists(Dir) ? Directory.GetDirectories(Dir).Where(d => Directory.Exists(Path.Combine(d, sub))).Select(Path.GetFileName).ToList() : new List<string>(); }
        public static string FileOf(string cfgKey, string sub, string name)
        {
            var t = Cfg.S(cfgKey, "default"); if (t.Length == 0 || t.Contains("..")) return null;
            var f = Path.Combine(Dir, t, sub, name); return File.Exists(f) ? f : null;
        }
        public static string Icon(string name)
        {
            return (Look.Dark ? FileOf("themes.dockicons", "icons", name + "_dark.png") : null) ?? FileOf("themes.dockicons", "icons", name + ".png");
        }
        public static string Sound(string name) { return FileOf("themes.dockicons", "sound", name + ".wav"); }
        public static void Play(string name)
        {
            var f = Sound(name); Log.Try("sound", () => { if (f != null) { using (var p = new System.Media.SoundPlayer(f)) p.Play(); } });
        }
    }

    public static class Icons
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ImageSource> cache = new System.Collections.Concurrent.ConcurrentDictionary<string, ImageSource>();
        public static void Clear() { cache.Clear(); }
        // ---- icons made on a thread of their own, handed over when they are ready
        static readonly Queue<KeyValuePair<string, Action<ImageSource>>> want = new Queue<KeyValuePair<string, Action<ImageSource>>>(); static bool making;
        public static void Later(string path, Dispatcher to, Action<ImageSource> done)
        {
            lock (want) { want.Enqueue(new KeyValuePair<string, Action<ImageSource>>(path, s => to.BeginInvoke(DispatcherPriority.Background, new Action(() => done(s))))); if (making) return; making = true; }
            var t = new System.Threading.Thread(() => { while (true) { KeyValuePair<string, Action<ImageSource>> x; lock (want) { if (want.Count == 0) { making = false; return; } x = want.Dequeue(); } try { x.Value(App(x.Key)); } catch (Exception e) { Log.Write("icon " + x.Key, e); } } }) { IsBackground = true }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start();
        }
        /// Launchpad is closed for a while: its hundreds of pictures need not stay in memory. What the Dock shows it holds itself.
        public static void Forget() { foreach (var k in cache.Keys.Where(k => k.Contains("shell:AppsFolder")).ToList()) { ImageSource s; cache.TryRemove(k, out s); } }
        /// Builds icons on a background thread so Launchpad opens with them ready.
        public static void Prefetch(List<string> paths) { var t = new System.Threading.Thread(() => { foreach (var p in paths) { try { App(p); } catch (Exception e) { Log.Write("prefetch " + p, e); } } }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); }

        public static BitmapSource File(string f)
        {
            try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 256; b.UriSource = new Uri(f); b.EndInit(); b.Freeze(); return b; }
            catch { return null; }
        }

        /// Shell image for a file path or a packaged app id.
        public static BitmapSource Shell(string path, int size = 256, bool iconOnly = true)
        {
            object o = null; IntPtr hb = IntPtr.Zero;
            try
            {
                if (path.Contains("!") && !path.Contains("\\")) path = "shell:AppsFolder\\" + path;
                // web-app launchers have no icon of their own: use the browser next to them
                if (path.EndsWith("_proxy.exe", StringComparison.OrdinalIgnoreCase)) { var alt = new[] { "brave.exe", "chrome.exe", "msedge.exe", "vivaldi.exe" }.Select(n => Path.Combine(Path.GetDirectoryName(path), n)).FirstOrDefault(System.IO.File.Exists); if (alt != null) path = alt; }
                var iid = typeof(N.IShellItemImageFactory).GUID;
                if (N.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out o) != 0) return null;
                if (((N.IShellItemImageFactory)o).GetImage(new SIZE(size, size), iconOnly ? 4 : 0, out hb) != 0) return null;
                return FromHBitmap(hb);
            }
            catch { return null; }
            finally { if (hb != IntPtr.Zero) N.DeleteObject(hb); if (o != null) Marshal.ReleaseComObject(o); }
        }
        static BitmapSource FromHBitmap(IntPtr hb)
        {
            var d = new N.DIBSECTION(); if (N.GetObject(hb, Marshal.SizeOf(d), ref d) == 0 || d.bmBits == IntPtr.Zero || d.bmBitsPixel != 32) return null;
            int w = d.bmWidth, h = d.bmHeight, st = w * 4; var px = new byte[st * h];
            Marshal.Copy(d.bmBits, px, 0, px.Length);
            if (d.biHeight > 0) { var f = new byte[px.Length]; for (int y = 0; y < h; y++) Buffer.BlockCopy(px, y * st, f, (h - 1 - y) * st, st); px = f; }
            bool alpha = false; for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { alpha = true; break; }
            if (!alpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, st); b.Freeze(); return b;
        }
        /// The icon a window shows in its own title bar, for programs whose file has none (installers and the like).
        public static ImageSource OfWindow(IntPtr w)
        {
            IntPtr i; if (N.SendMessageTimeout(w, 0x7F, new IntPtr(1), IntPtr.Zero, 2, 100, out i) == IntPtr.Zero || i == IntPtr.Zero) i = N.GetClassLongPtr(w, -14); if (i == IntPtr.Zero) return null; var s = FromHIcon(i); return s == null ? null : Cfg.B("normal.iconmask", true) ? Plate(s) : s;
        }
        public static BitmapSource FromHIcon(IntPtr h)
        {
            try { var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; } catch { return null; }
        }

        /// Icon of an app or file as the Dock shows it.
        public static ImageSource App(string path, bool? mask = null)
        {
            bool m = mask ?? Cfg.B("normal.iconmask", true); var k = (m ? "m|" + Pack.Key : "r|") + path; ImageSource r;
            if (cache.TryGetValue(k, out r)) return r;
            var own = Shell(path); var s = own ?? (BitmapSource)Art.Get("app");
            r = m && !Directory.Exists(path) ? Plate(Trim(s)) : s; if (own != null || !System.IO.File.Exists(path)) cache[k] = r; /* Windows was only busy: ask again next time */ return r;
        }
        public static bool Ready(string path) { return cache.ContainsKey((Cfg.B("normal.iconmask", true) ? "m|" + Pack.Key : "r|") + path); }
        public static ImageSource Raw(string path) { return App(path, false); }
        /// The picture of a program file; an app from the Store has a proper one only under its name in the list of apps.
        public static ImageSource OfFile(string path) { return Raw(Family(path) == null ? path : AppList.IdOf(Family(path)) ?? path); }
        /// C:\...\WindowsApps\Name_1.2.3.0_x64__abc\x.exe -> Name_abc
        public static string Family(string path) { var m = System.Text.RegularExpressions.Regex.Match(path ?? "", @"\\WindowsApps\\([^\\_]+)_[^\\]*__([^\\_]+)\\"); return m.Success ? m.Groups[1].Value + "_" + m.Groups[2].Value : null; }
        /// A picture from a file, drawn like the icon of a program.
        public static ImageSource Tiled(string file) { var s = File(file) as BitmapSource; return s == null || !Cfg.B("normal.iconmask", true) ? s : Plate(Trim(s)); }

        /// Just the picture, without a tile behind it and without the empty edge around it.
        public static ImageSource Bare(BitmapSource s) { if (s == null) return null; Int32Rect r; double c; Measure(s, out r, out c); if (r.Width < 8) return s; int z = Math.Min(Math.Min(s.PixelWidth, s.PixelHeight), Math.Max(r.Width, r.Height) + 2), x = Math.Max(0, Math.Min(s.PixelWidth - z, r.X + r.Width / 2 - z / 2)), y = Math.Max(0, Math.Min(s.PixelHeight - z, r.Y + r.Height / 2 - z / 2)); var b = new CroppedBitmap(s, new Int32Rect(x, y, z, z)); b.Freeze(); return b; }

        /// The shell returns small icons centred in a 256px canvas; crop them back.
        static BitmapSource Trim(BitmapSource s)
        {
            Int32Rect r; double cover; Measure(s, out r, out cover); if (r.Width < 8 || (r.Width > s.PixelWidth * 0.9 && r.Height > s.PixelHeight * 0.9)) return s;
            int side = Math.Max(r.Width, r.Height), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            int x = Math.Max(0, Math.Min(s.PixelWidth - side, cx - side / 2)), y = Math.Max(0, Math.Min(s.PixelHeight - side, cy - side / 2));
            var c = new CroppedBitmap(s, new Int32Rect(x, y, Math.Min(side, s.PixelWidth), Math.Min(side, s.PixelHeight))); c.Freeze(); return c;
        }
        static void Measure(BitmapSource s, out Int32Rect box, out double cover)
        {
            var c = s.Format == PixelFormats.Pbgra32 ? s : new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight; var px = new byte[w * h * 4]; c.CopyPixels(px, w * 4, 0);
            int l = w, t = h, r = 0, b = 0, n = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (px[(y * w + x) * 4 + 3] > 200) { n++; if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y; }
            if (r < l) { box = new Int32Rect(0, 0, 0, 0); cover = 0; return; }
            box = new Int32Rect(l, t, r - l + 1, b - t + 1); cover = n / (double)(box.Width * box.Height);
        }
        public static Geometry Squircle(Rect r) { return Pack.Outline(r); }
        /// Icons that already fill a square are clipped to it; the rest sit on a white tile.
        static ImageSource Plate(BitmapSource s)
        {
            Int32Rect box; double cover; Measure(s, out box, out cover);
            bool full = cover > 0.86 && Math.Abs(box.Width - box.Height) < box.Width * 0.06;
            return Pack.Done(Render(dc => Pack.App(dc, new Rect(20, 18, 216, 216), s, full)));
        }
        public static void Shadow(DrawingContext dc, Rect r)
        {
            for (int i = 6; i > 0; i--) { var q = r; q.Inflate(i, i); q.Offset(0, 4); dc.DrawGeometry(Look.Br(Color.FromArgb(9, 0, 0, 0)), null, Pack.Outline(q)); }
        }
        public static ImageSource Render(Action<DrawingContext> draw, int size = 256)
        {
            var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { if (size != 256) dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0)); draw(dc); if (size != 256) dc.Pop(); }
            var b = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
        }
        /// Themed picture if the chosen theme has one, otherwise our own drawing.
        public static ImageSource Sys(string themeName, string art)
        {
            var f = Themes.Icon(themeName); var k = "s|" + themeName + "|" + art + "|" + f + Look.Dark + Pack.Key; ImageSource r; if (cache.TryGetValue(k, out r)) return r;
            r = (f != null ? File(f) : null) ?? Art.Get(art); cache[k] = r; return r;
        }
        public static void SavePng(ImageSource s, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create((BitmapSource)s)); using (var f = System.IO.File.Create(file)) e.Save(f);
        }
    }

    /// All built-in pictures. Nothing here is copied from another product.
    public static class Art
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ImageSource> cache = new System.Collections.Concurrent.ConcurrentDictionary<string, ImageSource>();
        static readonly Rect P = new Rect(20, 18, 216, 216);
        static Color C(uint v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static LinearGradientBrush G(uint a, uint b, double ang = 90) { return new LinearGradientBrush(C(a), C(b), ang); }
        static Pen Pn(Brush b, double w) { return new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }
        [ThreadStatic] static Brush tile; [ThreadStatic] static bool apart;
        /// While a picture is taken apart the tile is only remembered; the icon pack draws it.
        static void Tile(DrawingContext dc, Brush b) { if (apart) tile = b; else Pack.Tile(dc, P, b); }
        /// Signs in one colour, which an icon pack may paint anew.
        static readonly HashSet<string> plain = new HashSet<string> { "control", "settings", "startmenu", "vdesk", "network", "tray", "battery", "url", "run", "app", "together" };
        /// The drawings to choose from for the file manager.
        public static readonly string[] Explorers = { "", "explorer2", "explorer3", "explorer4", "explorer5", "explorer6", "explorer7", "windows" }, ExplorerNames = { "Smile", "Smile, purple", "Smile, dark", "Blue folder", "Yellow folder", "Drawers", "Compass", "Windows' own icon" };
        public static void Txt(DrawingContext dc, string s, double size, Brush b, double cx, double cy, FontWeight w, FontFamily f = null)
        {
            var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(f ?? new FontFamily("Segoe UI, Nirmala UI"), FontStyles.Normal, w, FontStretches.Normal), size, b, 1);
            dc.DrawText(t, new Point(cx - t.Width / 2, cy - t.Height / 2));
        }
        static void Glyph(DrawingContext dc, int g, double size, Brush b, double cx = 128, double cy = 126) { Txt(dc, char.ConvertFromUtf32(g), size, b, cx, cy, FontWeights.Normal, Look.Glyphs); }

        /// layer: 0 the whole picture, 1 its tile, 2 what is on the tile
        public static ImageSource Get(string n, int layer = 0)
        {
            var k = Pack.Key + layer + n; ImageSource r; if (cache.TryGetValue(k, out r)) return r; if (n == "dockfinder" || n == "weather") return cache[k] = Icons.Render(dc => Pack.As("", () => { Draw(dc, n); return 0; }));
            var g = new DrawingGroup(); tile = null; apart = true; try { using (var dc = g.Open()) Draw(dc, n); } finally { apart = false; } var t = tile; return cache[k] = Pack.Done(Icons.Render(dc => Pack.Compose(dc, P, t, g, plain.Contains(n), layer)));
        }
        static void Smile(DrawingContext dc, uint a, uint b, uint c, uint d, uint line)
        {
            Tile(dc, G(a, b)); dc.PushClip(Icons.Squircle(P)); dc.DrawGeometry(G(c, d), null, Geometry.Parse("M138,18 H236 V234 H150 C146,206 144,186 144,164 H112 C114,108 122,62 138,18 Z")); dc.Pop();
            var ink = Look.Br(C(line)); dc.DrawLine(Pn(ink, 12), new Point(82, 84), new Point(82, 106)); dc.DrawLine(Pn(ink, 12), new Point(176, 84), new Point(176, 106)); dc.DrawGeometry(null, Pn(ink, 10), Geometry.Parse("M62,160 C94,204 164,204 196,160"));
        }
        static void Folder2(DrawingContext dc, uint a, uint b, uint c, uint d)
        {
            Tile(dc, G(0xFDFDFF, 0xE4E8F0)); dc.DrawRoundedRectangle(G(a, b), null, new Rect(58, 78, 70, 40), 10, 10); dc.DrawRoundedRectangle(G(a, b), null, new Rect(58, 90, 140, 88), 11, 11); dc.DrawRoundedRectangle(Brushes.White, null, new Rect(70, 98, 116, 40), 5, 5); dc.DrawRoundedRectangle(G(c, d), null, new Rect(58, 110, 140, 72), 11, 11); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(90, 255, 255, 255)), null, new Rect(66, 114, 124, 3), 1.5, 1.5);
        }
        static void Draw(DrawingContext dc, string n)
        {
            var w = Brushes.White;
            switch (n)
            {
                case "explorer": // two-tone smiling window
                    if (Pack.DarkTile) Smile(dc, 0x7CC8FF, 0x1E7BF2, 0x2A4F86, 0x15305C, 0xEAF4FF); else Smile(dc, 0x7CC8FF, 0x1E7BF2, 0xF4F9FF, 0xC9DEF8, 0x123A6B); break;
                case "explorer2": Smile(dc, 0xD59BFF, 0x7A3CF0, 0xFBF5FF, 0xE2CFFA, 0x3E1670); break;
                case "explorer3": Smile(dc, 0x4A4A52, 0x1B1B20, 0x8E8E98, 0x5E5E68, 0xFFFFFF); break;
                case "explorer4": Folder2(dc, 0x4AA8F0, 0x2C86DA, 0x86CDFF, 0x3F9DEE); break;
                case "explorer5": Folder2(dc, 0xF2B632, 0xDB9716, 0xFFDD7A, 0xF7BC35); break;
                case "explorer6": // two drawers
                    Tile(dc, G(0xFFB36B, 0xE5702A)); for (int i = 0; i < 2; i++) { var q = new Rect(60, 62 + i * 68, 136, 58); dc.DrawRoundedRectangle(G(0xFFFFFF, 0xF1E3D6), null, q, 10, 10); dc.DrawRoundedRectangle(Look.Br(C(0xC75A1C)), null, new Rect(106, q.Y + 24, 44, 10), 5, 5); } break;
                case "explorer7": // compass
                    Tile(dc, G(0x35D6C0, 0x0B8A9C)); dc.DrawEllipse(w, null, new Point(128, 126), 78, 78); for (int i = 0; i < 12; i++) { dc.PushTransform(new RotateTransform(i * 30, 128, 126)); dc.DrawLine(new Pen(Look.Br(C(0x9FB4BC)), i % 3 == 0 ? 5 : 2.5), new Point(128, 56), new Point(128, i % 3 == 0 ? 68 : 63)); dc.Pop(); }
                    dc.PushTransform(new RotateTransform(40, 128, 126)); dc.DrawGeometry(Look.Br(C(0xFF4B3E)), null, Geometry.Parse("M128,70 L142,126 H114 Z")); dc.DrawGeometry(Look.Br(C(0x35505C)), null, Geometry.Parse("M128,182 L114,126 H142 Z")); dc.Pop(); dc.DrawEllipse(w, null, new Point(128, 126), 6, 6); break;
                case "together": Tile(dc, G(0xFF8A5C, 0xE03E7B)); for (int i = 0; i < 3; i++) dc.DrawRoundedRectangle(Look.Br(Color.FromArgb((byte)(130 + i * 62), 255, 255, 255)), null, new Rect(58 + i * 24, 56 + i * 24, 92, 92), 18, 18); break;
                case "launchpad":
                    Tile(dc, G(0xE9ECF2, 0xB9BFCB)); uint[] cs = { 0xFF5F57, 0xFFBD2E, 0x28C840, 0x0A7AFF, 0xAF52DE, 0xFF2D55, 0x5AC8FA, 0xFF9500, 0x34C759 };
                    for (int i = 0; i < 9; i++) { var q = new Rect(56 + (i % 3) * 52, 54 + (i / 3) * 52, 40, 40); dc.DrawRoundedRectangle(Look.Br(C(cs[i])), null, q, 10, 10); } break;
                case "control": case "settings":
                    Tile(dc, G(0x9A9AA2, 0x55555C)); dc.DrawEllipse(null, new Pen(Look.Br(C(0xF2F2F4)), 16), new Point(128, 126), 58, 58);
                    for (int i = 0; i < 16; i++) { dc.PushTransform(new RotateTransform(i * 22.5, 128, 126)); dc.DrawRoundedRectangle(Look.Br(C(0xF2F2F4)), null, new Rect(121, 48, 14, 18), 3, 3); dc.Pop(); }
                    for (int i = 0; i < 3; i++) { dc.PushTransform(new RotateTransform(i * 120, 128, 126)); dc.DrawLine(new Pen(Look.Br(C(0xF2F2F4)), 12), new Point(128, 126), new Point(128, 72)); dc.Pop(); }
                    dc.DrawEllipse(Look.Br(C(0xF2F2F4)), null, new Point(128, 126), 17, 17); dc.DrawEllipse(Look.Br(C(0x6A6A70)), null, new Point(128, 126), 7, 7); break;
                case "trash": case "trashfull":
                    if (n == "trashfull") { dc.DrawEllipse(Look.Br(C(0xFFFFFF)), null, new Point(100, 62), 26, 24); dc.DrawEllipse(Look.Br(C(0xE4E8EE)), null, new Point(136, 50), 28, 26); dc.DrawEllipse(Look.Br(C(0xF6F7FA)), null, new Point(164, 64), 24, 22); }
                    var body = Geometry.Parse("M54,66 L72,222 C73,232 80,238 90,238 H166 C176,238 183,232 184,222 L202,66 Z");
                    dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(225, 238, 241, 246), Color.FromArgb(225, 176, 184, 196), 0), new Pen(Look.Br(Color.FromArgb(150, 255, 255, 255)), 3), body);
                    for (int i = 0; i < 6; i++) { double x1 = 74 + i * 21.6, x2 = 86 + i * 16.8; dc.DrawLine(Pn(Look.Br(Color.FromArgb(70, 60, 70, 90)), 4), new Point(x1, 92), new Point(x2, 218)); }
                    dc.DrawEllipse(Look.Br(Color.FromArgb(n == "trashfull" ? (byte)0 : (byte)120, 90, 100, 120)), null, new Point(128, 66), 70, 10);
                    dc.DrawEllipse(null, new Pen(G(0xFFFFFF, 0xAEB6C4), 8), new Point(128, 66), 76, 13); break;
                case "startmenu":
                    Tile(dc, G(0x2F8CFF, 0x0B4FD0)); for (int i = 0; i < 4; i++) dc.DrawRoundedRectangle(w, null, new Rect(70 + (i % 2) * 61, 68 + (i / 2) * 61, 55, 55), 7, 7); break;
                case "vdesk":
                    Tile(dc, G(0x6A5CFF, 0x3A2BB8)); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(120, 255, 255, 255)), null, new Rect(60, 66, 104, 78), 10, 10); dc.DrawRoundedRectangle(w, null, new Rect(92, 104, 108, 80), 10, 10); break;
                case "network": Tile(dc, G(0x40D3FF, 0x0A74E8)); Glyph(dc, 0xE774, 124, w); break;
                case "tray": Tile(dc, G(0x8E95A5, 0x4C5263)); Glyph(dc, 0xE70E, 100, w); break;
                case "battery": Tile(dc, G(0x5BE07A, 0x1E9E44)); Glyph(dc, 0xE83F, 120, w); break;
                case "weather": Tile(dc, G(0x4FB6FF, 0x1C63DA)); dc.DrawEllipse(G(0xFFE259, 0xFFA726), null, new Point(160, 98), 36, 36); Cloud(dc, w, 0); break;
                case "clock": Tile(dc, G(0x3A3A3E, 0x121214)); dc.DrawEllipse(w, null, new Point(128, 126), 86, 86); break;
                case "folder":
                    dc.DrawRoundedRectangle(G(0x5AB6F2, 0x3C97DE), null, new Rect(18, 48, 100, 60), 14, 14); dc.DrawRoundedRectangle(G(0x5AB6F2, 0x3C97DE), null, new Rect(18, 64, 220, 150), 16, 16);
                    dc.DrawRoundedRectangle(G(0x92D6FF, 0x55B2F3), null, new Rect(18, 84, 220, 132), 16, 16); break;
                case "usb":
                    dc.DrawRoundedRectangle(G(0xF6F7F9, 0xB7BDC8), new Pen(Look.Br(C(0x9AA1AE)), 2), new Rect(40, 30, 176, 196), 22, 22); dc.DrawRoundedRectangle(G(0xD9DDE4, 0x9EA6B4), null, new Rect(58, 48, 140, 116), 12, 12); Glyph(dc, 0xE88E, 74, w, 128, 106); dc.DrawEllipse(Look.Br(C(0x34C759)), null, new Point(186, 196), 7, 7); break;
                case "file": dc.DrawRoundedRectangle(G(0xFFFFFF, 0xE3E6EC), new Pen(Look.Br(C(0xB9C0CC)), 2), new Rect(56, 24, 144, 208), 12, 12); break;
                case "run": Tile(dc, G(0x3C3C42, 0x17171A)); Txt(dc, ">_", 92, w, 128, 122, FontWeights.Bold, new FontFamily("Consolas")); break;
                case "url": Tile(dc, G(0x52C7FF, 0x1769E0)); Glyph(dc, 0xE71B, 110, w); break;
                case "dockfinder":
                    Tile(dc, G(0x23263A, 0x0D0F1C)); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(70, 255, 255, 255)), null, new Rect(42, 40, 172, 20), 7, 7);
                    dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(70, 255, 255, 255)), null, new Rect(42, 150, 172, 62), 18, 18);
                    uint[] d = { 0x0A7AFF, 0x34C759, 0xFF9500, 0xFF2D55 }; double[] sz = { 32, 48, 42, 30 }; double x = 50; for (int i = 0; i < 4; i++) { dc.DrawRoundedRectangle(Look.Br(C(d[i])), null, new Rect(x, 203 - sz[i], sz[i], sz[i]), sz[i] * .25, sz[i] * .25); x += sz[i] + 2; } break;
                default: Tile(dc, G(0xF2F4F8, 0xC6CCD8)); Glyph(dc, 0xECAA, 110, Look.Br(C(0x6B7385))); break;
            }
        }
        static void Cloud(DrawingContext dc, Brush b, double dy)
        {
            dc.DrawEllipse(b, null, new Point(98, 144 + dy), 30, 30); dc.DrawEllipse(b, null, new Point(136, 130 + dy), 40, 40); dc.DrawEllipse(b, null, new Point(170, 150 + dy), 26, 26); dc.DrawRoundedRectangle(b, null, new Rect(72, 146 + dy, 124, 30), 15, 15);
        }

        /// kind: sun, moon, partly, cloud, fog, rain, snow, storm
        public static void Weather(DrawingContext dc, string kind)
        {
            bool night = kind == "moon"; var w = Brushes.White; dc.DrawGeometry(night ? G(0x24305E, 0x0B1026) : kind == "sun" || kind == "partly" ? G(0x4FB6FF, 0x1C63DA) : G(0x8A9BB4, 0x4A5A75), null, Icons.Squircle(P));
            if (kind == "sun") dc.DrawEllipse(G(0xFFE259, 0xFFA726), null, new Point(128, 126), 52, 52);
            else if (night) dc.DrawGeometry(Look.Br(C(0xF4F0D8)), null, new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(128, 126), 54, 54), new EllipseGeometry(new Point(156, 108), 46, 46)));
            else { if (kind == "partly") dc.DrawEllipse(G(0xFFE259, 0xFFA726), null, new Point(160, 98), 36, 36); Cloud(dc, w, kind == "cloud" || kind == "partly" ? 0 : -24); }
            var pen = Pn(w, 7);
            if (kind == "rain") for (int i = 0; i < 4; i++) dc.DrawLine(pen, new Point(92 + i * 26, 172), new Point(84 + i * 26, 198));
            if (kind == "snow") for (int i = 0; i < 4; i++) dc.DrawEllipse(w, null, new Point(90 + i * 26, 176 + i % 2 * 18), 6, 6);
            if (kind == "fog") for (int i = 0; i < 3; i++) dc.DrawLine(pen, new Point(78, 172 + i * 16), new Point(182, 172 + i * 16));
            if (kind == "storm") dc.DrawGeometry(G(0xFFE259, 0xFFA726), null, Geometry.Parse("M136,150 L108,190 H128 L118,222 L156,176 H134 Z"));
        }

        static ImageSource Done(Action<DrawingContext> d, bool pack) { var s = Icons.Render(d); return pack ? Pack.Done(s) : s; }
        public static ImageSource Calendar(DateTime t)
        {
            var f = Cfg.S("calendar.pic"); if (f == "" || !System.IO.File.Exists(f)) f = Themes.Icon("Calendar"); var bg = f == null ? null : Icons.File(f);
            return Done(dc =>
            {
                if (bg != null) dc.DrawImage(bg, new Rect(0, 0, 256, 256)); else { Tile(dc, G(0xFFFFFF, 0xF0F0F3)); }
                Func<string, FontFamily> F = k => Cfg.S(k) == "" ? null : new FontFamily(Cfg.S(k)); int al = Cfg.I("calendar.align"); Action<string, string, double, Color, double, FontWeight> W = (k, s, z, c, y, fw) => { double cx = 128 + Cfg.D("calendar." + k + "x"), cy = y + Cfg.D("calendar." + k + "y"); if (al != 0) { var m = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(F("calendar." + k + "font") ?? new FontFamily("Segoe UI, Nirmala UI"), FontStyles.Normal, fw, FontStretches.Normal), z, Brushes.Black, 1); cx = (al == 1 ? 46 + m.Width / 2 : 210 - m.Width / 2) + Cfg.D("calendar." + k + "x"); } Txt(dc, s, z, Look.Br(Look.Pick("calendar." + k + "color", c)), cx, cy, fw, F("calendar." + k + "font")); };
                dc.PushTransform(new RotateTransform(Cfg.D("calendar.rotate"), 128, 126)); string mf = Cfg.S("calendar.monthfmt", "MMM"); if (mf != "-") W("month", t.ToString(mf, Culture).ToUpper(), 38 * Cfg.D("calendar.monthsize", 100) / 100, C(0xFF3B30), 66, FontWeights.SemiBold);
                W("day", t.Day.ToString(), 128 * Cfg.D("calendar.daysize", 100) / 100, Pack.DarkTile || Pack.Id == "glass" ? Colors.White : C(0x222226), 148, FontWeights.Light); dc.Pop();
            }, true);
        }
        public static CultureInfo Culture { get { return Cfg.S("normal.language", "English") == "Bangla" ? CultureInfo.GetCultureInfo("bn-BD") : Cfg.S("normal.language", "English") == "English" ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.CurrentCulture; } }

        /// Clock face: a theme's clock\ folder, or our own.
        public static void Clock(DrawingContext dc, Rect r, DateTime t)
        {
            dc.PushTransform(new TranslateTransform(r.X, r.Y)); dc.PushTransform(new ScaleTransform(r.Width / 256, r.Height / 256));
            double s = t.Second, m = t.Minute + s / 60, h = t.Hour % 12 + m / 60; var c = new Point(128, 128);
            if (Cfg.S("themes.timeskin", "default") == "digital")
            {
                Icons.Shadow(dc, P); dc.DrawGeometry(Look.Br(Look.Pick("clock.digibg", C(0x1C1C1E))), null, Icons.Squircle(P)); string fm = Cfg.S("clock.digifmt", "HH:mm"), tx; bool sec = Cfg.B("clock.seconds", true), hrs = fm.IndexOfAny(new[] { 'h', 'H' }) >= 0, split = fm.Contains("|"); fm = Clk.Fix(fm); if (split && fm.EndsWith("tt") && !Cfg.S("clock.digifmt").Contains("tt")) fm = fm.Replace(" tt", "");
                // hours and minutes large, seconds and AM/PM small below them
                string small = null; if (hrs && !split && fm.IndexOfAny(new[] { 'd', 'M', 'y' }) < 0) { bool tt = fm.Contains("tt"), had = fm.Contains("s"); fm = fm.Replace(":ss", "").Replace(":s", "").Replace("tt", "").Trim(); small = ((sec || had ? "ss" : "") + (tt ? " tt" : "")).Trim(); if (small == "") small = null; }
                try { tx = t.ToString(fm, Culture); if (small != null) small = t.ToString(small == "tt" ? "tt" : small, Culture); } catch { tx = t.ToString("HH:mm"); } var ls = tx.Split('|'); double z = Cfg.D("clock.digisize", 100) / 100 * (ls.Length > 1 ? 74 : tx.Length > 5 ? 48 : 70);
                if (small != null) { var ff = Cfg.S("clock.digifont") == "" ? null : new FontFamily(Cfg.S("clock.digifont")); var dcc = Look.Pick("clock.digicolor", Colors.White); Txt(dc, tx, z, Look.Br(dcc), 128, 104, FontWeights.SemiBold, ff); Txt(dc, small, z * 0.58, Look.Br(sec ? Look.Pick("clock.second", C(0xFF9500)) : dcc), 128, 104 + z * 0.94, FontWeights.SemiBold, ff); dc.Pop(); dc.Pop(); return; }
                for (int i = 0; i < ls.Length; i++) Txt(dc, ls[i], z, Look.Br(Look.Pick("clock.digicolor", Colors.White)), 128, 126 + (i - (ls.Length - 1) / 2.0) * z * 1.12, FontWeights.SemiBold, Cfg.S("clock.digifont") == "" ? null : new FontFamily(Cfg.S("clock.digifont"))); dc.Pop(); dc.Pop(); return;
            }
            var dir = Themes.FileOf("themes.timeskin", "clock", "bg.png");
            if (dir != null && Cfg.S("themes.timeskin", "default") != "default")
            {
                var d = Path.GetDirectoryName(dir); var full = new Rect(0, 0, 256, 256); Hand(dc, d, "bg", full, 0, c); Hand(dc, d, "hour", full, h * 30, c); Hand(dc, d, "minute", full, m * 6, c); Hand(dc, d, "second", full, s * 6, c);
            }
            else
            {
                dc.DrawImage(Get("clock"), new Rect(0, 0, 256, 256)); c = new Point(128, 126); if (Cfg.S("clock.face") != "") dc.DrawEllipse(Look.Br(Look.Pick("clock.face", Colors.White)), null, c, 86, 86); Color hc = Look.Pick("clock.hand", C(0x1C1C1E)), sc = Look.Pick("clock.second", C(0xFF9500));
                for (int i = 0; i < 12; i++) { dc.PushTransform(new RotateTransform(i * 30, c.X, c.Y)); dc.DrawLine(Pn(Look.Br(hc), i % 3 == 0 ? 6 : 3), new Point(128, 48), new Point(128, i % 3 == 0 ? 62 : 56)); dc.Pop(); }
                L(dc, c, h * 30, 46, 9, hc); L(dc, c, m * 6, 66, 7, hc); L(dc, c, s * 6, 72, 3, sc); dc.DrawEllipse(Look.Br(sc), null, c, 6, 6);
            }
            dc.Pop(); dc.Pop();
        }
        static void L(DrawingContext dc, Point c, double a, double len, double w, Color col) { dc.PushTransform(new RotateTransform(a, c.X, c.Y)); dc.DrawLine(Pn(Look.Br(col), w), new Point(c.X, c.Y + 10), new Point(c.X, c.Y - len)); dc.Pop(); }
        static readonly Dictionary<string, BitmapSource> hands = new Dictionary<string, BitmapSource>();
        static void Hand(DrawingContext dc, string dir, string n, Rect r, double a, Point c)
        {
            var f = Path.Combine(dir, n + "_dark.png"); if (!Look.Dark || !System.IO.File.Exists(f)) f = Path.Combine(dir, n + ".png"); if (!System.IO.File.Exists(f)) return;
            BitmapSource b; if (!hands.TryGetValue(f, out b)) hands[f] = b = Icons.File(f); if (b == null) return;
            // hand pictures are cropped strips: keep their proportion, centred on the pivot
            double k = 256.0 / BgWidth(dir), hw = SrcW(f) * k, hh = SrcH(f) * k; if (n == "bg") { hw = r.Width; hh = r.Height; }
            dc.PushTransform(new RotateTransform(a, c.X, c.Y)); dc.DrawImage(b, new Rect(c.X - hw / 2, c.Y - hh / 2, hw, hh)); dc.Pop();
        }
        static readonly Dictionary<string, Size> sizes = new Dictionary<string, Size>();
        static Size Src(string f) { Size s; if (!sizes.TryGetValue(f, out s)) { using (var st = System.IO.File.OpenRead(f)) { var d = BitmapDecoder.Create(st, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None); s = new Size(d.Frames[0].PixelWidth, d.Frames[0].PixelHeight); } sizes[f] = s; } return s; }
        static double SrcW(string f) { return Src(f).Width; }
        static double SrcH(string f) { return Src(f).Height; }
        static double BgWidth(string dir) { return SrcW(Path.Combine(dir, "bg.png")); }
    }
}
