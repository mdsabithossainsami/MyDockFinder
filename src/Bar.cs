// Parts of the menu bar: the three places for icons, counters that stand still, struck-through signs, the arrow of the tray,
// and the colour of a maximised window.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DockFinder
{
    /// Left, true middle and right on one line. The middle moves aside when the others need the room.
    public class BarPanel : Panel
    {
        readonly FrameworkElement l, c, r; public BarPanel(FrameworkElement left, FrameworkElement mid, FrameworkElement right) { l = left; c = mid; r = right; l.ClipToBounds = true; foreach (var e in new[] { l, c, r }) Children.Add(e); }
        protected override Size MeasureOverride(Size s) { double h = double.IsInfinity(s.Height) ? 30 : s.Height, w = double.IsInfinity(s.Width) ? 1000 : s.Width; foreach (var e in new[] { r, c, l }) e.Measure(new Size(double.PositiveInfinity, h)); return new Size(w, h); }
        protected override Size ArrangeOverride(Size s)
        {
            double w = s.Width, h = s.Height, R = Math.Min(w, r.DesiredSize.Width), C = c.DesiredSize.Width, L = Math.Max(0, Math.Min(l.DesiredSize.Width, w - R - C)), x = Math.Max(L, Math.Min((w - C) / 2, w - R - C)); l.Arrange(new Rect(0, 0, L, h)); c.Arrange(new Rect(x, 0, C, h)); r.Arrange(new Rect(w - R, 0, R, h)); return s;
        }
    }

    public static class Steady
    {
        static readonly Regex digits = new Regex("[0-9]");
        public static double Width(TextBlock like, string s) { var t = new TextBlock { Text = s, FontSize = like.FontSize, FontFamily = like.FontFamily, FontWeight = like.FontWeight }; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return t.DesiredSize.Width; }
        /// Reserves the room of the text with the broadest digits, so that a changing number moves nothing beside it.
        public static void Set(TextBlock t, string s, string widest = null) { t.Text = s; var k = digits.Replace(widest ?? s, "0"); if (t.Tag as string == k) return; t.Tag = k; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); t.MinWidth = Math.Ceiling(Width(t, k)); }
    }

    /// Speed up and down, upload above download (or before it in one line), each number in a column of its own.
    public class NetView : Grid
    {
        readonly TextBlock[] num = new TextBlock[2], unit = new TextBlock[2];
        /// The disk item looks the same, with settings of its own.
        readonly bool disk, one, turned;
        public NetView(double room, bool forDisk = false)
        {
            disk = forDisk; var set = disk ? "finder.io_" : "finder.net_"; one = Cfg.I(set + "style") == 1; turned = disk && Cfg.I("finder.io_first") == 1; bool colour = Cfg.B(set + "color", true); double k = Math.Max(60, Math.Min(250, Cfg.D(set + "size", 100))) / 100, fs = one ? Math.Min(12.5 * k, room / 1.25) : Math.Min(9.6 * k, room / 2.24); VerticalAlignment = VerticalAlignment.Center; for (int i = 0; i < (one ? 6 : 3); i++) ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); if (!one) for (int i = 0; i < 2; i++) RowDefinitions.Add(new RowDefinition { Height = new GridLength(fs * 1.12) });
            for (int i = 0; i < 2; i++)
            {
                bool read = (i == 0) != turned; var a = T(disk ? DiskIO.Sign(read) : i == 0 ? "↑" : "↓", fs, colour ? Look.Br(disk ? read ? DiskIO.ReadColor : DiskIO.WriteColor : i == 0 ? Color.FromRgb(48, 209, 88) : Color.FromRgb(48, 148, 255)) : Look.FgB); a.FontWeight = FontWeights.Bold; num[i] = T("", fs, Look.FgB); num[i].TextAlignment = TextAlignment.Right; num[i].Width = Math.Ceiling(Math.Max(Steady.Width(num[i], "00.0"), Steady.Width(num[i], "000"))) + 1; num[i].Margin = new Thickness(fs * 0.2, 0, fs * 0.28, 0); unit[i] = T("", fs, Look.FgB); unit[i].Width = Math.Ceiling(Math.Max(Steady.Width(unit[i], Bits ? "Mb/s" : "MB/s"), Steady.Width(unit[i], "KB/s"))); if (one && i == 1) a.Margin = new Thickness(fs * 0.6, 0, 0, 0);
                var row = new[] { a, num[i], unit[i] }; for (int c = 0; c < 3; c++) { SetColumn(row[c], one ? i * 3 + c : c); if (!one) SetRow(row[c], i); Children.Add(row[c]); }
            }
            Take();
        }
        TextBlock T(string s, double fs, Brush b) { var t = UI.Text(s, 12, b); t.FontSize = fs; t.TextTrimming = TextTrimming.None; t.LineHeight = fs * 1.12; t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; if (!one) t.VerticalAlignment = VerticalAlignment.Top; System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); return t; }
        bool Bits { get { return !disk && Cfg.I("finder.net_unit") == 1; } }
        public static string[] Parts(double bytes, bool bits)
        {
            double v = bytes * (bits ? 8 : 1), step = bits ? 1000 : 1024; int i = 0; v /= step; while (v >= 999.5 && i < 2) { v /= step; i++; } return new[] { v.ToString(i == 0 || v >= 99.95 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture), "KMG"[i] + (bits ? "b/s" : "B/s") };
        }
        public void Take() { for (int i = 0; i < 2; i++) { var p = Parts(disk ? (i == 0) != turned ? DiskIO.Read : DiskIO.Write : i == 0 ? Sys.Up : Sys.Down, Bits); num[i].Text = p[0]; unit[i].Text = p[1]; } }
    }

    /// A sign from the icon font that can be struck through: "/" means off.
    public class Sign : Grid
    {
        readonly TextBlock t; readonly System.Windows.Shapes.Line line; int code; bool off; readonly double z;
        public Sign(int glyph, bool slash, double size = 15, Brush b = null) { z = size; Width = Height = size + 1; VerticalAlignment = VerticalAlignment.Center; Background = Brushes.Transparent; t = UI.Glyph(glyph, size, b); line = new System.Windows.Shapes.Line { X1 = size * 0.1, Y1 = size * 0.97, X2 = size * 0.97, Y2 = size * 0.1, Stroke = t.Foreground, StrokeThickness = size * 0.105, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; Children.Add(t); Children.Add(line); off = !slash; code = glyph; Set(glyph, slash); }
        public void Set(int glyph, bool slash, Brush b = null)
        {
            if (b != null) t.Foreground = line.Stroke = b; if (glyph != code) t.Text = char.ConvertFromUtf32(code = glyph); if (slash == off) return; off = slash; line.Visibility = slash ? Visibility.Visible : Visibility.Collapsed; t.Opacity = slash ? 0.8 : 1; if (!slash) { t.Clip = null; return; }
            var cut = new LineGeometry(new Point(0, z * 1.07), new Point(z * 1.07, 0)).GetWidenedPathGeometry(new Pen(Brushes.Black, z * 0.32)); t.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-2, -2, z + 6, z + 6)), cut); // a gap beside the stroke keeps it readable
        }
        public bool Struck { get { return off; } }
    }

    /// The arrow in front of the hidden tray icons. It points to where they come out.
    public class Arrow : Border
    {
        readonly RotateTransform turn = new RotateTransform();
        public Arrow(bool open) { Width = Height = 17; CornerRadius = new CornerRadius(8.5); Background = Look.Br(Look.A(0.13, Look.Fg)); VerticalAlignment = VerticalAlignment.Center; turn.Angle = open ? 180 : 0; Child = new System.Windows.Shapes.Path { Data = Geometry.Parse("M4.4,0.8 L1,4.2 L4.4,7.6"), Stroke = Look.Br(Look.A(0.88, Look.Fg)), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = turn, RenderTransformOrigin = new Point(0.5, 0.5), Margin = new Thickness(0, 0, 1, 0) }; }
        public void Turn(bool open) { turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(open ? 0 : 180, open ? 180 : 0, TimeSpan.FromMilliseconds(220))); }
    }

    /// The colour at the upper edge of a window. Three thin lines of the screen are looked at, counted, and forgotten.
    public static class EdgeColor
    {
        public static Color? Of(RECT win, int below)
        {
            int x = win.L + win.W / 20, w = win.W * 9 / 10, y = Math.Max(win.T, below) + 2; if (w < 40) return null; var n = new Dictionary<int, long[]>();
            using (var b = new System.Drawing.Bitmap(w, 6, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size); var d = b.LockBits(new System.Drawing.Rectangle(0, 0, w, 6), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); var p = new int[w];
                try { foreach (int row in new[] { 0, 3, 5 }) { System.Runtime.InteropServices.Marshal.Copy(d.Scan0 + row * d.Stride, p, 0, w); for (int i = 0; i < w; i += 3) { int v = p[i], R = v >> 16 & 255, G = v >> 8 & 255, B = v & 255, k = R >> 3 << 10 | G >> 3 << 5 | B >> 3; long[] s; if (!n.TryGetValue(k, out s)) n[k] = s = new long[4]; s[0]++; s[1] += R; s[2] += G; s[3] += B; } } } finally { b.UnlockBits(d); }
            }
            var m = n.Values.OrderByDescending(s => s[0]).First(); return Color.FromRgb((byte)(m[1] / m[0]), (byte)(m[2] / m[0]), (byte)(m[3] / m[0]));
        }
        public static double Lum(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; }
        public static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 7; }
    }
}
