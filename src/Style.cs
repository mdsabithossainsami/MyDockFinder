// Icon packs and shapes, ready-made looks, and the small movements (turning gear, waving mark).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    /// Movements that go on by themselves. Slow frames on purpose: they must cost next to nothing.
    /// One clock for all endless movements. Every picture costs a redraw, so they all move in the same one, a few times a second.
    public static class Beat
    {
        static readonly Dictionary<object, Action<double>> all = new Dictionary<object, Action<double>>(); static DispatcherTimer t; static readonly System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); static int fps;
        public static double Now { get { return w.Elapsed.TotalSeconds; } }
        public static void On(object who, Action<double> step) { all[who] = step; if (t == null) { t = new DispatcherTimer(DispatcherPriority.Render); t.Tick += (s, e) => { if (App.Locked) return; if (fps != Motion.Fps) Pace(); double n = Now; foreach (var a in all.Values.ToList()) a(n); }; Pace(); } if (!t.IsEnabled) t.Start(); }
        static void Pace() { fps = Motion.Fps; t.Interval = TimeSpan.FromMilliseconds(1000.0 / fps); }
        public static void Off(object who) { if (all.Remove(who) && all.Count == 0) t.Stop(); }
        public static int Count { get { return all.Count; } }
    }

    public static class Motion
    {
        /// Slow movements need few pictures; on battery even fewer.
        public static int Fps { get { return Sys.Plugged || !Sys.HasBattery ? 20 : 12; } }
        /// Nobody sees it: the movement stops and costs nothing.
        public static void Rest(FrameworkElement e)
        {
            if (e == null) return; Beat.Off(e); if (e.RenderTransform is TransformGroup) e.RenderTransform = Transform.Identity;
        }
        public static bool Gear { get { return Cfg.B("visual.gear", true); } }
        /// Seconds for one turn. 1 slow ... 10 quick
        public static double GearTime { get { return 33.0 / Math.Max(1, Math.Min(10, Cfg.D("visual.gearspeed", 3))); } }
        public static readonly string[] Marks = { "Still", "Wave", "Swing", "Breathe", "Turn", "Float" };
        /// Lets the mark at the left of the bar move.
        public static void Mark(FrameworkElement e) { Move(e, Cfg.I("visual.mark", 1), 9.0 / Math.Max(1, Math.Min(10, Cfg.D("visual.markspeed", 3)))); }
        /// To and fro between two values; "late" is the part of a full swing it lags behind.
        static double Swing(double now, double sec, double from, double to, double late = 0) { return from + (to - from) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * (now / sec - late))); }
        public static void Move(FrameworkElement e, int kind, double sec)
        {
            if (kind <= 0 || Popup.Offscreen) return; e.RenderTransformOrigin = new Point(0.5, 0.5); var r = new RotateTransform(); var s = new ScaleTransform(1, 1); var m = new TranslateTransform(); var k = new SkewTransform(); var g = new TransformGroup(); foreach (Transform t in new Transform[] { k, s, r, m }) g.Children.Add(t); e.RenderTransform = g;
            if (kind == 2) e.RenderTransformOrigin = new Point(0.5, 0); double t0 = Beat.Now; int lost = 0;
            Beat.On(e, now =>
            {
                if (PresentationSource.FromVisual(e) == null) { if (++lost > 40) Beat.Off(e); return; } lost = 0; now -= t0;
                // a wave is three soft movements that never meet at the same moment
                if (kind == 1) { r.Angle = Swing(now, sec, -9, 9); m.Y = Swing(now, sec, 0.9, -0.9, 0.25); k.AngleX = Swing(now, sec, -7, 7, 0.125); }
                if (kind == 2) r.Angle = Swing(now, sec, -14, 14); if (kind == 3) s.ScaleX = s.ScaleY = Swing(now, sec, 0.88, 1.08); if (kind == 4) r.Angle = now / (sec * 3) * 360 % 360; if (kind == 5) m.Y = Swing(now, sec, 1.6, -1.6);
            });
        }
    }

    /// One style for every icon: the tile behind it and its outline. Drawn in code; a theme folder with pictures still wins.
    public static class Pack
    {
        public static readonly string[] Ids = { "", "light", "dark", "glass", "neon", "one" }, Names = { "Classic", "Light", "Dark", "Glass", "Neon", "One color" };
        public static readonly string[] Shapes = { "", "circle", "square", "leaf", "shield" }, ShapeNames = { "Rounded square", "Circle", "Square", "Leaf", "Shield" };
        [ThreadStatic] static string force; // while a sample of another pack is drawn
        public static string Id { get { return force ?? Cfg.S("themes.iconpack"); } }
        static string Shape { get { return Cfg.S("themes.iconshape"); } }
        public static Color One { get { return Look.Pick("themes.packcolor", Look.Accent); } }
        /// Everything that changes how an icon is drawn; part of every cache key.
        public static string Key { get { return Id + "/" + Shape + (Id == "one" ? "/" + One : "") + "|"; } }
        /// Letters and numbers drawn on a tile.
        public static Color Ink { get { return Id == "light" ? Color.FromRgb(28, 28, 32) : Colors.White; } }
        public static bool DarkTile { get { return Id == "dark" || Id == "neon"; } }
        public static T As<T>(string id, Func<T> f) { var was = force; force = id; try { return f(); } finally { force = was; } }

        public static Geometry Outline(Rect r)
        {
            double w = r.Width, h = r.Height; switch (Shape)
            {
                case "circle": return new EllipseGeometry(r);
                case "square": return new RectangleGeometry(r, w * 0.07, h * 0.07);
                case "leaf": return Round(r, 0.46, 0.12, 0.46, 0.12);
                case "shield": return Round(r, 0.2, 0.2, 0.48, 0.48);
                default: return new RectangleGeometry(r, w * 0.225, h * 0.225);
            }
        }
        static Geometry Round(Rect r, double a, double b, double c, double d)
        {
            double w = r.Width, h = r.Height; a *= w; b *= w; c *= w; d *= w; var g = new StreamGeometry(); using (var x = g.Open())
            {
                Action<double, double, double> arc = (px, py, q) => x.ArcTo(new Point(px, py), new Size(q, q), 0, false, SweepDirection.Clockwise, true, false); x.BeginFigure(new Point(r.X + a, r.Y), true, true); x.LineTo(new Point(r.Right - b, r.Y), true, false); arc(r.Right, r.Y + b, b); x.LineTo(new Point(r.Right, r.Bottom - c), true, false); arc(r.Right - c, r.Bottom, c); x.LineTo(new Point(r.X + d, r.Bottom), true, false); arc(r.X, r.Bottom - d, d); x.LineTo(new Point(r.X, r.Y + a), true, false); arc(r.X + a, r.Y, a);
            }
            g.Freeze(); return g;
        }
        static LinearGradientBrush G(Color a, Color b) { var g = new LinearGradientBrush(a, b, 90); g.Freeze(); return g; }
        static Color C(byte a, uint v) { return Color.FromArgb(a, (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static Color Main(Brush b) { var g = b as GradientBrush; var s = b as SolidColorBrush; return g != null ? g.GradientStops[0].Color : s != null ? s.Color : Colors.Gray; }
        static Color Lift(Color c) { double m = Math.Max(c.R, Math.Max(c.G, c.B)), k = m < 1 ? 1 : Math.Max(1, 235 / m); return Color.FromRgb((byte)Math.Min(255, c.R * k), (byte)Math.Min(255, c.G * k), (byte)Math.Min(255, c.B * k)); }

        /// The tile. own = the colour the icon would have in the classic pack.
        public static void Tile(DrawingContext dc, Rect r, Brush own)
        {
            var o = Outline(r); Icons.Shadow(dc, r); var i = r; i.Inflate(-1, -1); var edge = Outline(i);
            switch (Id)
            {
                case "light": dc.DrawGeometry(G(C(255, 0xFFFFFF), C(255, 0xE9EAF0)), null, o); break;
                case "dark": dc.DrawGeometry(G(C(255, 0x36363C), C(255, 0x151518)), null, o); dc.DrawGeometry(null, new Pen(Look.Br(C(46, 0xFFFFFF)), 2), edge); break;
                case "glass": dc.PushOpacity(0.5); dc.DrawGeometry(own, null, o); dc.Pop(); Gloss(dc, r); break;
                case "neon": dc.DrawGeometry(G(C(255, 0x17171F), C(255, 0x08080C)), null, o); Glow(dc, r, Lift(Main(own))); break;
                default: dc.DrawGeometry(own, null, o); dc.DrawGeometry(null, new Pen(Look.Br(C(50, 0xFFFFFF)), 2), edge); break;
            }
        }
        static void Gloss(DrawingContext dc, Rect r)
        {
            var i = r; i.Inflate(-2, -2); dc.PushClip(Outline(r)); dc.DrawRectangle(G(C(120, 0xFFFFFF), C(18, 0xFFFFFF)), null, new Rect(r.X, r.Y, r.Width, r.Height * 0.52)); dc.Pop(); dc.DrawGeometry(null, new Pen(G(C(210, 0xFFFFFF), C(60, 0xFFFFFF)), 3.5), Outline(i));
        }
        static void Glow(DrawingContext dc, Rect r, Color c) { var i = r; i.Inflate(-9, -9); var o = Outline(i); for (int k = 5; k > 0; k--) dc.DrawGeometry(null, new Pen(Look.Br(Color.FromArgb(34, c.R, c.G, c.B)), 4 + k * 5), o); dc.DrawGeometry(null, new Pen(Look.Br(c), 5), o); }

        /// Our own pictures. layer: 0 all, 1 only the tile, 2 only what is on it. plain = a one-colour sign, which may take the tile's colour.
        public static void Compose(DrawingContext dc, Rect r, Brush tile, Drawing fore, bool plain, int layer)
        {
            if (tile != null && layer != 2) Tile(dc, r, tile); if (layer == 1) return; if (tile == null || !plain || Id != "light" && Id != "dark" && Id != "neon") { dc.DrawDrawing(fore); if (Id == "neon" && tile != null && layer != 2) Glow(dc, r, Lift(Main(tile))); return; }
            // the sign takes the colour of its old tile
            Brush b = tile; if (Id != "light") { var c = Lift(Main(tile)); b = G(c, Color.FromRgb((byte)(c.R * 0.82), (byte)(c.G * 0.82), (byte)(c.B * 0.82))); } var all = new Rect(0, 0, 256, 256); var mask = new DrawingGroup(); mask.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(all))); mask.Children.Add(fore);
            dc.PushOpacityMask(new DrawingBrush(mask) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = all, ViewportUnits = BrushMappingMode.Absolute, Viewport = all }); dc.DrawRectangle(b, null, all); dc.Pop();
        }
        /// Icons of other programs. full = the picture fills its square already.
        public static void App(DrawingContext dc, Rect r, BitmapSource s, bool full)
        {
            var own = G(C(255, 0xFFFFFF), C(255, 0xE8E8ED)); var inside = new Rect(r.X + 34, r.Y + 34, r.Width - 68, r.Height - 68); if (Shape == "circle" || Shape == "leaf" || Shape == "shield") inside.Inflate(-8, -8);
            if (!full) { if (Id == "neon") Tile(dc, r, Look.Br(Average(s))); else if (Id == "glass") Tile(dc, r, Look.Br(C(150, 0xFFFFFF))); else if (Id == "" || Id == "one") { Icons.Shadow(dc, r); dc.DrawGeometry(own, null, Outline(r)); } else Tile(dc, r, own); dc.DrawImage(s, inside); return; }
            Icons.Shadow(dc, r); dc.PushClip(Outline(r)); if (Id == "glass") dc.PushOpacity(0.86); dc.DrawImage(s, new Rect(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6)); if (Id == "glass") dc.Pop(); if (Id == "dark") dc.DrawRectangle(G(C(20, 0), C(80, 0)), null, r); dc.Pop();
            if (Id == "glass") Gloss(dc, r); if (Id == "neon") Glow(dc, r, Lift(Average(s)));
        }
        /// The strongest colour of a picture, not its grey average.
        static Color Average(BitmapSource s)
        {
            var c = s.Format == PixelFormats.Pbgra32 ? s : new FormatConvertedBitmap(s, PixelFormats.Pbgra32, null, 0); int w = c.PixelWidth, h = c.PixelHeight; var p = new byte[w * h * 4]; c.CopyPixels(p, w * 4, 0); double r = 0, g = 0, b = 0, n = 0;
            for (int i = 0; i < p.Length; i += 16) { if (p[i + 3] < 200) continue; int hi = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), lo = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2])); double k = Math.Pow((hi - lo) / 255.0, 2) + 0.0005; b += p[i] * k; g += p[i + 1] * k; r += p[i + 2] * k; n += k; } return n <= 0 ? Color.FromRgb(120, 160, 255) : Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n));
        }
        /// "One color": the finished picture in shades of the chosen colour.
        public static ImageSource Done(ImageSource s) { return Id == "one" ? IconLook.Shade(s, One, 1, 1, 1) : s; }
    }

    /// Ready-made looks: icon pack, colours and corner shapes in one click.
    public static class Presets
    {
        static readonly string[] keys = { "themes.iconpack", "themes.iconshape", "themes.packcolor", "normal.darkmode", "normal.accentcolor", "normal.accentcustom", "themes.enable_dock", "themes.radius_dock", "themes.opacity_dock", "themes.stroke_dock", "clock.face", "clock.hand", "clock.second", "clock.digibg", "clock.digicolor" };
        static readonly Dictionary<string, string> sets = new Dictionary<string, string> {
            { "Classic", "" },
            { "Night", "themes.iconpack=dark;normal.darkmode=2;normal.accentcolor=1;clock.face=#FF1C1C1E;clock.hand=#FFF2F2F7" },
            { "Paper", "themes.iconpack=light;normal.darkmode=1;normal.accentcolor=8;themes.enable_dock=1;themes.opacity_dock=70;themes.radius_dock=26" },
            { "Crystal", "themes.iconpack=glass;normal.accentcolor=10;themes.enable_dock=1;themes.opacity_dock=22;themes.stroke_dock=70;themes.radius_dock=40" },
            { "Neon", "themes.iconpack=neon;normal.darkmode=2;normal.accentcolor=11;normal.accentcustom=#FF19D3FF;clock.face=#FF0C0C12;clock.hand=#FF8BE9FF;clock.second=#FFFF3DA5;clock.digibg=#FF0C0C12;clock.digicolor=#FF39FFB6;themes.enable_dock=1;themes.opacity_dock=78" },
            { "Rose", "themes.iconpack=one;themes.packcolor=#FFE8467C;themes.iconshape=circle;normal.accentcolor=3;themes.radius_dock=50;themes.enable_dock=1;themes.opacity_dock=45" },
            { "Ocean", "themes.iconpack=one;themes.packcolor=#FF1C8CE0;themes.iconshape=leaf;normal.accentcolor=1" },
            { "Forest", "themes.iconpack=one;themes.packcolor=#FF3C9A52;normal.accentcolor=7;themes.enable_dock=1;themes.opacity_dock=55" } };
        public static IEnumerable<string> Names { get { return sets.Keys; } }
        static Dictionary<string, string> Of(string n) { return sets[n].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]); }
        public static void Use(string n)
        {
            var d = Of(n); foreach (var k in keys) { string v; if (d.TryGetValue(k, out v)) Cfg.Set(k, v); else if (Cfg.S(k, null) != null && k != "normal.accentcustom") Cfg.Set(k, k == "normal.darkmode" ? "3" : k == "normal.accentcolor" ? "1" : k == "themes.radius_dock" ? "32" : k == "themes.stroke_dock" ? "40" : k == "themes.enable_dock" ? "0" : k == "themes.opacity_dock" ? "50" : ""); } Look.Update();
        }
        /// Three icons as this look draws them.
        public static UIElement Sample(string n)
        {
            var d = Of(n); string pack, col; d.TryGetValue("themes.iconpack", out pack); d.TryGetValue("themes.packcolor", out col); var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var a in new[] { "explorer", "launchpad", "control" }) { var aa = a; row.Children.Add(new Image { Width = 30, Height = 30, Source = Pack.As(pack ?? "", () => col == null ? Art.Get(aa) : IconLook.Shade(Pack.As("", () => Art.Get(aa)), (Color)ColorConverter.ConvertFromString(col), 1, 1, 1)) }); } return row;
        }
    }
}
