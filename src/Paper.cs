// The desktop wallpaper as a source of colour and of frosted glass, for Windows builds that cannot blur by themselves.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DockFinder
{
    public static class Paper
    {
        static string key; static DateTime checkedAt; static BitmapSource small; static readonly Dictionary<int, BitmapSource> blurs = new Dictionary<int, BitmapSource>(); static Color avg = Color.FromRgb(60, 60, 70), vivid = Color.FromRgb(10, 122, 255); static bool topLight;
        static string FileName()
        {
            var s = new StringBuilder(520); N.SystemParametersInfoStr(0x73, 520, s, 0); var f = s.ToString(); if (f == "") return ""; if (File.Exists(f)) return f;
            f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper"); return File.Exists(f) ? f : "";
        }
        /// True when the wallpaper changed since the last call.
        public static bool Check()
        {
            if ((DateTime.Now - checkedAt).TotalSeconds < 4) return false; checkedAt = DateTime.Now; string k = "?";
            try
            {
                var f = FileName(); var dc = System.Drawing.SystemColors.Desktop; k = f == "" ? "c" + dc.ToArgb() : f + File.GetLastWriteTime(f).Ticks; if (k == key) return false; key = k; blurs.Clear();
                if (f == "") small = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { dc.B, dc.G, dc.R, 255 }, 4);
                else { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 480; b.UriSource = new Uri(f); b.EndInit(); small = b; }
                small.Freeze(); Measure();
            }
            catch (Exception e) { key = k; Log.Write("wallpaper", e); if (small == null) { small = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 70, 60, 60, 255 }, 4); small.Freeze(); } }
            return true;
        }
        static void Measure()
        {
            var c = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0); int w = c.PixelWidth, h = c.PixelHeight; var p = new byte[w * h * 4]; c.CopyPixels(p, w * 4, 0); double r = 0, g = 0, b = 0, n = 0, tl = 0, tn = 0, vr = 0, vg = 0, vb = 0, vn = 0.001;
            for (int i = 0; i < p.Length; i += 28) { int y = i / 4 / w; double B = p[i], G = p[i + 1], R = p[i + 2], mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B)), sat = mx < 40 ? 0 : (mx - mn) / mx, q = sat * sat * sat; r += R; g += G; b += B; n++; vr += R * q; vg += G * q; vb += B * q; vn += q; if (y <= h / 20) { tl += 0.299 * R + 0.587 * G + 0.114 * B; tn++; } }
            avg = Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n)); topLight = tl / Math.Max(1, tn) > 150; double m = Math.Max(vr, Math.Max(vg, vb)) / vn, k = m < 1 ? 0 : 225 / m; vivid = vn / n < 0.01 ? Color.FromRgb(140, 140, 145) : Color.FromRgb((byte)Math.Min(255, vr / vn * k), (byte)Math.Min(255, vg / vn * k), (byte)Math.Min(255, vb / vn * k));
        }
        public static Color Average { get { Check(); return avg; } }
        public static Color Vivid { get { Check(); return vivid; } }
        /// Is the strip behind the menu bar bright?
        public static bool TopLight { get { Check(); return topLight; } }
        public static BitmapSource Blurred(double radius)
        {
            Check(); int k = (int)Math.Round(radius); BitmapSource r; if (blurs.TryGetValue(k, out r)) return r; if (k < 1 || small.PixelWidth < 4) return small; int W = small.PixelWidth, H = small.PixelHeight, pad = k * 2;
            var g = new Grid { Width = W, Height = H, ClipToBounds = true }; g.Children.Add(new Image { Source = small, Width = W + pad * 2, Height = H + pad * 2, Margin = new Thickness(-pad), Stretch = Stretch.Fill, Effect = new BlurEffect { Radius = k, KernelType = KernelType.Gaussian } }); g.Measure(new Size(W, H)); g.Arrange(new Rect(0, 0, W, H));
            var t = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); t.Render(g); t.Freeze(); blurs[k] = t; return t;
        }
        /// The blurred wallpaper exactly as it lies behind this screen rectangle.
        public static ImageBrush Behind(RECT r, double radius)
        {
            var b = Blurred(radius); var m = Mon.OfPoint(new POINT { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }).Bounds; double W = b.PixelWidth, H = b.PixelHeight, kx = m.W / W, ky = m.H / H; if (style != "2") kx = ky = Math.Max(kx, ky); double ox = (W * kx - m.W) / 2, oy = (H * ky - m.H) / 2;
            var q = new ImageBrush(b) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect((r.L - m.L + ox) / kx / W, (r.T - m.T + oy) / ky / H, Math.Max(0.0001, r.W / kx / W), Math.Max(0.0001, r.H / ky / H)), Stretch = Stretch.Fill }; q.Freeze(); return q;
        }
        static readonly string style = Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallpaperStyle", "10"));
        public static Brush Frost(RECT r, double radius, Color tint)
        {
            var d = new DrawingGroup(); var box = new RectangleGeometry(new Rect(0, 0, Math.Max(1, r.W), Math.Max(1, r.H))); d.Children.Add(new GeometryDrawing(Behind(r, radius), null, box)); d.Children.Add(new GeometryDrawing(Look.Br(tint), null, box)); var b = new DrawingBrush(d) { Stretch = Stretch.Fill }; b.Freeze(); return b;
        }
    }
}
