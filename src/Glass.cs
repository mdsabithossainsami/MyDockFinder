// Real glass: the piece of screen that lies behind a panel, softened. The picture stays in memory, is shown in the panel and thrown away with it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DockFinder
{
    public static class Lens
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr d);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr d, int m);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);

        /// A softened piece of the screen, a quarter of its size.
        public class Shot
        {
            public RECT At; public BitmapSource Soft; public byte[] Px; public int W, H;
            public bool Has(RECT r) { return r.L >= At.L - 8 && r.T >= At.T - 8 && r.R <= At.R + 8 && r.B <= At.B + 8; }
            /// How dark and how bright it gets behind this rectangle, 0..255 (the outer tenths are left out).
            public void Range(RECT r, out double lo, out double hi)
            {
                int x0 = Clamp((r.L - At.L) * W / Math.Max(1, At.W), W - 1), x1 = Clamp((r.R - At.L) * W / Math.Max(1, At.W), W - 1), y0 = Clamp((r.T - At.T) * H / Math.Max(1, At.H), H - 1), y1 = Clamp((r.B - At.T) * H / Math.Max(1, At.H), H - 1); var n = new int[256]; int all = 0;
                for (int y = y0; y <= y1; y += 2) for (int x = x0; x <= x1; x += 2) { int i = (y * W + x) * 4; n[(Px[i] * 29 + Px[i + 1] * 150 + Px[i + 2] * 77) >> 8]++; all++; }
                lo = 0; hi = 255; int sum = 0; bool got = false; for (int v = 0; v < 256; v++) { sum += n[v]; if (!got && sum >= all * 0.1) { lo = v; got = true; } if (sum >= all * 0.9) { hi = v; break; } }
            }
        }
        static int Clamp(int v, int max) { return v < 0 ? 0 : v > max ? max : v; }

        static readonly object one = new object(); /// when one of our own panels went away; it may still be on the screen for a moment
        public static DateTime Gone;
        const int Part = 4, Edge = 72;
        /// Looks at the screen. "without" are our own windows lying there: they are left out of the picture for these few milliseconds. Null when the screen cannot be seen.
        public static Shot Take(RECT want, double radius, IList<IntPtr> without = null)
        {
            if (App.Locked || want.W < 1 || want.H < 1) return null; var m = Mon.OfPoint(new POINT { X = (want.L + want.R) / 2, Y = (want.T + want.B) / 2 }).Bounds; var r = new RECT(Math.Max(m.L, want.L - Edge), Math.Max(m.T, want.T - Edge), Math.Min(m.R, want.R + Edge), Math.Min(m.B, want.B + Edge)); if (r.W < 8 || r.H < 8) return null;
            int w = Math.Max(2, r.W / Part), h = Math.Max(2, r.H / Part); byte[] px; var off = new List<IntPtr>();
            lock (one)
                try { if (without != null) foreach (var x in without) if (x != IntPtr.Zero && SetWindowDisplayAffinity(x, 0x11)) off.Add(x); if (off.Count > 0 || (DateTime.Now - Gone).TotalMilliseconds < 120) N.DwmFlush(); px = Copy(r, w, h); }
                catch (Exception e) { if (e.Message != said) Log.Write("glass: " + (said = e.Message)); return null; } finally { foreach (var x in off) SetWindowDisplayAffinity(x, 0); }
            return px == null ? null : Make(px, w, h, r, radius);
        }
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [StructLayout(LayoutKind.Sequential)] struct CURSOR { public int cb, flags; public IntPtr h; public POINT at; } [StructLayout(LayoutKind.Sequential)] struct ICON { public bool icon; public int x, y; public IntPtr mask, color; } [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSOR c); [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICON i); [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr d, int x, int y, IntPtr i, int w, int h, uint step, IntPtr br, uint f);
        /// The screen as it is, with all our own panels, for a screenshot. It waits for the glass, which hides a panel for a moment while it looks behind it.
        public static BitmapSource Whole(RECT r, bool pointer)
        {
            if (App.Locked) return null; lock (one) { N.DwmFlush(); N.DwmFlush(); try { using (var b = new System.Drawing.Bitmap(r.W, r.H, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) {
                using (var g = System.Drawing.Graphics.FromImage(b)) { var d = g.GetHdc(); var s = GetDC(IntPtr.Zero); try { if (!BitBlt(d, 0, 0, r.W, r.H, s, r.L, r.T, 0x00CC0020)) return null; var c = new CURSOR { cb = Marshal.SizeOf(typeof(CURSOR)) }; ICON i; if (pointer && GetCursorInfo(ref c) && c.flags == 1 && GetIconInfo(c.h, out i)) { DrawIconEx(d, c.at.X - r.L - i.x, c.at.Y - r.T - i.y, c.h, 0, 0, 0, IntPtr.Zero, 3); if (i.mask != IntPtr.Zero) DeleteObject(i.mask); if (i.color != IntPtr.Zero) DeleteObject(i.color); } } finally { ReleaseDC(IntPtr.Zero, s); g.ReleaseHdc(d); } }
                var k = b.LockBits(new System.Drawing.Rectangle(0, 0, r.W, r.H), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); try { var o = BitmapSource.Create(r.W, r.H, 96, 96, PixelFormats.Bgr32, null, k.Scan0, k.Stride * r.H, k.Stride); o.Freeze(); return o; } finally { b.UnlockBits(k); } } }
            catch (Exception e) { Log.Write("screenshot", e); return null; } }
        }
        static string said;
        static byte[] Copy(RECT r, int w, int h)
        {
            using (var b = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(b)) { var d = g.GetHdc(); var s = GetDC(IntPtr.Zero); try { SetStretchBltMode(d, 4); if (!StretchBlt(d, 0, 0, w, h, s, r.L, r.T, r.W, r.H, 0x00CC0020)) return null; } finally { ReleaseDC(IntPtr.Zero, s); g.ReleaseHdc(d); } }
                var k = b.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); try { var p = new byte[w * h * 4]; for (int y = 0; y < h; y++) Marshal.Copy(k.Scan0 + y * k.Stride, p, y * w * 4, w * 4); return p; } finally { b.UnlockBits(k); }
            }
        }
        /// Also used by the self-test, with a painted scene instead of the screen.
        public static Shot Make(byte[] px, int w, int h, RECT at, double radius)
        {
            Soften(px, w, h, radius); Liven(px, 1.3); var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4); b.Freeze(); return new Shot { At = at, Soft = b, Px = px, W = w, H = h };
        }
        /// Three passes of a running average are as good as a Gaussian blur, and take the same time for every radius.
        static void Soften(byte[] p, int w, int h, double radius)
        {
            double s = Math.Max(0, radius) * 0.5; int k = (int)Math.Round((Math.Sqrt(4 * s * s + 1) - 1) / 2); if (k < 1) return; var line = new byte[Math.Max(w, h)];
            for (int n = 0; n < 3; n++) for (int c = 0; c < 3; c++) { for (int y = 0; y < h; y++) Run(p, y * w * 4 + c, 4, w, k, line); for (int x = 0; x < w; x++) Run(p, x * 4 + c, w * 4, h, k, line); }
        }
        static void Run(byte[] p, int at, int step, int n, int k, byte[] line)
        {
            for (int i = 0; i < n; i++) line[i] = p[at + i * step]; int all = 2 * k + 1, sum = 0; for (int i = -k; i <= k; i++) sum += line[Clamp(i, n - 1)];
            for (int i = 0; i < n; i++) { p[at + i * step] = (byte)((sum + k) / all); sum += line[Clamp(i + k + 1, n - 1)] - line[Clamp(i - k, n - 1)]; }
        }
        /// Glass makes the colours behind it a little richer.
        static void Liven(byte[] p, double f) { int q = (int)(f * 256); for (int i = 0; i < p.Length; i += 4) { int l = (p[i] * 29 + p[i + 1] * 150 + p[i + 2] * 77) >> 8; for (int c = 0; c < 3; c++) p[i + c] = (byte)Clamp(l + ((p[i + c] - l) * q >> 8), 255); p[i + 3] = 255; } }

        // ---- painting
        /// 0 thick milky glass .. 1 thin clear glass
        static double Clear { get { return Math.Max(0, Math.Min(1, Cfg.D("themes.clear", 50) / 100)); } }
        /// The colour laid over the picture. Panels with text get as much of it as reading needs: more of it over a white page in dark mode, for instance.
        public static Color Tint(string part, Shot s, RECT r)
        {
            var t = Look.Tint; if (Cfg.B("themes.enable_" + part)) return Look.A(Look.Opacity(part), t); if (part == "dock") return Look.A(0.44 - 0.4 * Clear, t);
            double op = 0.84 - 0.62 * Clear, lo, hi, l = EdgeColor.Lum(t) * 255; s.Range(r, out lo, out hi); double need = Look.Dark ? (hi <= 76 ? 0 : (hi - 76) / Math.Max(1, hi - l)) : (lo >= 176 ? 0 : (176 - lo) / Math.Max(1, l - lo)); return Look.A(Math.Min(0.97, Math.Max(op, need)), t);
        }
        public static ImageBrush Behind(Shot s, RECT r)
        {
            var q = new ImageBrush(s.Soft) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect((r.L - s.At.L) / (double)s.At.W, (r.T - s.At.T) / (double)s.At.H, Math.Max(0.0001, r.W / (double)s.At.W), Math.Max(0.0001, r.H / (double)s.At.H)), Stretch = Stretch.Fill, TileMode = TileMode.FlipXY }; q.Freeze(); return q;
        }
        public static bool Shine { get { return Cfg.B("themes.rim", true) && Look.Glass != 3; } }
        static LinearGradientBrush Down(params double[] v) { var c = new GradientStopCollection(); for (int i = 0; i < v.Length; i += 2) c.Add(new GradientStop(Color.FromArgb((byte)v[i + 1], 255, 255, 255), v[i])); var b = new LinearGradientBrush(c, 90); b.Freeze(); return b; }
        static readonly Brush glossD = Down(0, 34, 0.12, 16, 0.5, 4, 1, 12), glossL = Down(0, 120, 0.12, 56, 0.5, 14, 1, 40), rimD = Down(0, 120, 0.25, 46, 0.75, 26, 1, 56), rimL = Down(0, 255, 0.3, 170, 0.75, 120, 1, 190);
        /// Light falling on the upper part.
        public static Brush Gloss { get { return Look.Dark ? glossD : glossL; } }
        /// The bright line where the light catches the edge.
        public static Brush Rim { get { return Look.Dark ? rimD : rimL; } }
        public static Brush Pane(Brush behind, RECT r, Color tint, bool strip = false)
        {
            var d = new DrawingGroup(); double w = Math.Max(1, r.W), h = Math.Max(1, r.H); var box = new RectangleGeometry(new Rect(0, 0, w, h)); d.Children.Add(new GeometryDrawing(behind, null, box)); d.Children.Add(new GeometryDrawing(Look.Br(tint), null, box));
            if (Shine) { d.Children.Add(new GeometryDrawing(Gloss, null, box)); if (strip) d.Children.Add(new GeometryDrawing(Look.Br(Look.Dark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0)), null, new RectangleGeometry(new Rect(0, h - 1, w, 1)))); } var b = new DrawingBrush(d) { Stretch = Stretch.Fill }; b.Freeze(); return b;
        }
    }

    /// The bright edge of a panel. It lies above the content, so that it goes all the way round.
    public class RimLine : FrameworkElement
    {
        public RimLine() { IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc)
        {
            var p = Window.GetWindow(this) as Popup; if (p == null || p.Rounding != 2 || !Lens.Shine && p.Part != "none" || ActualWidth < 20) return; var s = PresentationSource.FromVisual(this); double one = s == null || s.CompositionTarget == null ? 1 : 1 / s.CompositionTarget.TransformToDevice.M11;
            dc.DrawRoundedRectangle(null, new Pen(p.Part == "none" ? Look.Br(Look.Dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0)) : Lens.Rim, one), new Rect(one / 2, one / 2, ActualWidth - one, ActualHeight - one), 8 - one / 2, 8 - one / 2);
        }
    }
}
