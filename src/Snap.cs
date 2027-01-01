// Screenshots. The screen is photographed first, then the photo is shown to choose from: so an open menu, a tooltip or
// whatever lights up under the mouse is in the picture. Pictures go to the clipboard and into your own folder, nowhere else.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DockFinder
{
    public static class Snap
    {
        public class Photo { public Mon M; public BitmapSource Pic; public List<RECT> Wins = new List<RECT>(); }
        static readonly List<SnapWindow> open = new List<SnapWindow>(); public static bool On { get { return open.Count > 0; } }
        static bool waiting;

        /// At once, or after some seconds (time to open a menu that closes as soon as a key is pressed).
        public static void Go(double wait = 0)
        {
            if (On || waiting) return; if (wait <= 0) { Shoot(); return; } waiting = true; if (wait >= 1) Osd.Note(0xE722, string.Format(Lang.T("The picture is taken in {0} seconds"), wait), 1.2); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(wait) }; t.Tick += (s, e) => { t.Stop(); waiting = false; Shoot(); }; t.Start();
        }
        static void Shoot()
        {
            if (On) return; var all = new List<Photo>(); var wins = Rects(); foreach (var m in Mon.All()) { var b = Lens.Whole(m.Bounds, Cfg.B("shot.pointer")); if (b != null) all.Add(new Photo { M = m, Pic = b, Wins = wins }); } if (all.Count == 0) { Osd.Note(0xE722, Lang.T("Windows does not allow a picture of the screen right now")); return; }
            if (Popup.Quiet) { Finish(all[0].Pic); return; } // automated checks: nothing is laid over the user's screen
            var c = N.Cursor(); foreach (var f in all) open.Add(new SnapWindow(f, f.M.Bounds.Contains(c))); foreach (var w in open.ToList()) w.Put();
        }
        /// What can be picked with one click: our own bar, Dock and panels first (they lie on top), then the windows from front to back.
        static List<RECT> Rects()
        {
            var l = new List<RECT>(); RECT r; foreach (var p in Enumerable.Reverse(Popup.Open.ToList())) if (p.H != IntPtr.Zero && p.IsVisible) { N.GetWindowRect(p.H, out r); if (r.L > -15000 && r.W > 0) l.Add(r); } foreach (var b in FinderBar.Bars) if (b.H != IntPtr.Zero && b.IsVisible) { N.GetWindowRect(b.H, out r); l.Add(r); }
            foreach (var w in Tracker.ZOrder.ToList()) if (N.IsWindow(w.H) && !N.IsIconic(w.H)) { r = N.Frame(w.H); if (r.W > 0 && r.H > 0) l.Add(r); } return l;
        }
        public static void Close() { var l = open.ToList(); open.Clear(); foreach (var w in l) w.Close(); }

        /// The piece between two corners, inside the picture; null when it is too small to be meant.
        public static Int32Rect? Piece(POINT a, POINT b, RECT at) { int l = Math.Max(at.L, Math.Min(a.X, b.X)), r = Math.Min(at.R, Math.Max(a.X, b.X)), t = Math.Max(at.T, Math.Min(a.Y, b.Y)), u = Math.Min(at.B, Math.Max(a.Y, b.Y)); return r - l < 4 || u - t < 4 ? (Int32Rect?)null : new Int32Rect(l - at.L, t - at.T, r - l, u - t); }
        /// The topmost window below a point, cut to the screen; without one the whole screen.
        public static RECT Under(POINT p, IList<RECT> wins, RECT screen) { foreach (var w in wins) if (w.Contains(p)) return new RECT(Math.Max(w.L, screen.L), Math.Max(w.T, screen.T), Math.Min(w.R, screen.R), Math.Min(w.B, screen.B)); return screen; }
        public static BitmapSource Cut(BitmapSource b, Int32Rect r) { var c = new WriteableBitmap(new CroppedBitmap(b, r)); c.Freeze(); return c; } // a copy: the photo of the whole screen can go

        public static string Folder { get { var f = Cfg.S("shot.folder"); return f != "" ? f : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"); } }
        public static string Save(BitmapSource b, string dir, DateTime t) { Directory.CreateDirectory(dir); var n = Path.Combine(dir, "Screenshot " + t.ToString("yyyy-MM-dd HH.mm.ss", System.Globalization.CultureInfo.InvariantCulture)); var f = n + ".png"; for (int i = 2; File.Exists(f); i++) f = n + " (" + i + ").png"; var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (var s = File.Create(f)) p.Save(s); return f; }
        public static void Finish(BitmapSource b)
        {
            Close(); if (Popup.Quiet) { Save(b, Path.Combine(Cfg.Data, "shots"), DateTime.Now); return; } bool copied = false; string file = null; if (Cfg.B("shot.copy", true)) for (int i = 0; i < 5 && !copied; i++) try { Clipboard.SetImage(b); copied = true; } catch (System.Runtime.InteropServices.ExternalException) { System.Threading.Thread.Sleep(40); /* another program has it open */ }
            if (Cfg.B("shot.save", true)) try { file = Save(b, Folder, DateTime.Now); } catch (Exception e) { Log.Write("screenshot", e); } Show(b, copied, file);
        }
        static void Show(BitmapSource b, bool copied, string file)
        {
            var p = new Popup { Dismiss = false, Key = "shot" }; double w = 220, h = Math.Max(24, Math.Min(150, w * b.PixelHeight / b.PixelWidth)); var pic = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(8), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }, Cursor = file != null ? Cursors.Hand : null }; if (file != null) pic.MouseLeftButtonUp += (s, e) => { p.Close(); Tracker.Launch(file); };
            var say = UI.Text(Lang.T(copied && file != null ? "Copied, and saved in Pictures" : copied ? "Copied" : file != null ? "Saved" : "The picture could not be kept"), 12, null, FontWeights.SemiBold); var acts = UI.Row(file == null ? null : UI.Button(Lang.T("Show in folder"), () => { p.Close(); Tracker.Launch("explorer.exe", "/select,\"" + file + "\""); }), UI.Button(Lang.T("Close"), p.Close).M(6)); p.Content = UI.Col(pic, say.M(1, 9, 0, 8), acts).With(c => c.Margin = new Thickness(11));
            var m = Mon.OfPoint(N.Cursor()).Work; p.ShowAt(m.R - 10, m.B - 10, 1, 1); double left = Math.Max(3, Cfg.D("notify.seconds", 5)); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; t.Tick += (s, e) => { if (p.IsMouseOver) return; if ((left -= 0.5) > 0) return; t.Stop(); p.Close(); }; t.Start(); p.Closed += (s, e) => t.Stop();
        }
    }

    /// The photo of one screen, darkened, with the chosen piece in full light.
    public class SnapView : FrameworkElement
    {
        public Snap.Photo Of; public RECT? Hot; public POINT? From; public POINT To; readonly double k; public SnapView(Snap.Photo p) { Of = p; k = 1 / p.M.Scale; ClipToBounds = true; }
        /// What would be taken now, in pixels of the picture.
        public Int32Rect? Chosen { get { if (From != null) return Snap.Piece(From.Value, To, Of.M.Bounds); return Hot == null ? (Int32Rect?)null : Snap.Piece(new POINT { X = Hot.Value.L, Y = Hot.Value.T }, new POINT { X = Hot.Value.R, Y = Hot.Value.B }, Of.M.Bounds); } }
        protected override void OnRender(DrawingContext dc)
        {
            var all = new Rect(0, 0, Of.Pic.PixelWidth * k, Of.Pic.PixelHeight * k); dc.DrawImage(Of.Pic, all); var c = Chosen; var dim = Look.Br(Color.FromArgb(118, 0, 0, 0)); if (c == null) { dc.DrawRectangle(dim, null, all); return; } var r = new Rect(c.Value.X * k, c.Value.Y * k, c.Value.Width * k, c.Value.Height * k); dc.DrawGeometry(dim, null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(r))); dc.DrawRectangle(null, new Pen(Look.AccentB, 2), r);
            if (From == null) return; var t = UI.Text(c.Value.Width + " × " + c.Value.Height, 12, Brushes.White, FontWeights.SemiBold); t.Measure(new Size(400, 40)); double w = t.DesiredSize.Width + 14, h = t.DesiredSize.Height + 6, y = r.Bottom + 8 + h > all.Height ? Math.Max(4, r.Top - h - 8) : r.Bottom + 8, x = Math.Max(4, Math.Min(all.Width - w - 4, r.Left)); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(210, 20, 20, 22)), null, new Rect(x, y, w, h), 6, 6); dc.DrawText(new FormattedText(t.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(t.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, Brushes.White, 1), new Point(x + 7, y + 3));
        }
    }
    public class SnapWindow : Window
    {
        readonly SnapView v; readonly Snap.Photo p; readonly bool main; IntPtr h; bool down;
        public SnapWindow(Snap.Photo photo, bool first)
        {
            p = photo; main = first; Title = "DockFinder"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = first; Topmost = true; Left = Top = -20000; Width = Height = 100; Background = Brushes.Black; Cursor = Cursors.Cross; UseLayoutRounding = true; FontFamily = Look.Font; v = new SnapView(p); var g = new Grid(); g.Children.Add(v); if (first) g.Children.Add(Bar(p)); Content = g;
            MouseMove += (s, e) => { var c = N.Cursor(); if (down) v.To = c; else v.Hot = Snap.Under(c, p.Wins, p.M.Bounds); v.InvalidateVisual(); }; MouseLeave += (s, e) => { if (down) return; v.Hot = null; v.InvalidateVisual(); };
            MouseLeftButtonDown += (s, e) => { down = true; v.From = v.To = N.Cursor(); CaptureMouse(); }; MouseLeftButtonUp += (s, e) => { if (!down) return; down = false; ReleaseMouseCapture(); v.To = N.Cursor(); if (v.Chosen == null) { v.From = null; v.Hot = Snap.Under(N.Cursor(), p.Wins, p.M.Bounds); } Take(v.Chosen); }; MouseRightButtonUp += (s, e) => Snap.Close(); LostMouseCapture += (s, e) => { if (!down) return; down = false; v.From = null; v.InvalidateVisual(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Snap.Close(); else if (e.Key == Key.Enter) Take(new Int32Rect(0, 0, p.Pic.PixelWidth, p.Pic.PixelHeight)); };
        }
        void Take(Int32Rect? r) { if (r == null) return; var b = Snap.Cut(p.Pic, r.Value); Log.Try("screenshot", () => Snap.Finish(b)); }
        /// The strip at the top: what to do, and the other ways.
        public static FrameworkElement Bar(Snap.Photo p)
        {
            Func<string, Action, Border> B = (t, a) => { var x = new Border { Child = UI.Text(t, 12.5, Brushes.White, FontWeights.SemiBold), CornerRadius = new CornerRadius(7), Background = Look.Br(Color.FromArgb(46, 255, 255, 255)), Padding = new Thickness(11, 5, 11, 6), Margin = new Thickness(6, 0, 0, 0), Cursor = Cursors.Hand }; x.MouseLeftButtonDown += (s, e) => e.Handled = true; x.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); }; return x; };
            var row = UI.Row(UI.Text(Lang.T("Drag over a part, or click a window"), 12.5, Brushes.White).M(8, 0, 8), B(Lang.T("Whole screen"), () => Snap.Finish(p.Pic)), B(Lang.T("In 3 seconds"), () => { Snap.Close(); Snap.Go(3); }), B(Lang.T("In 10 seconds"), () => { Snap.Close(); Snap.Go(10); }), B(Lang.T("Cancel"), Snap.Close)); return new Border { Child = row, Background = Look.Br(Color.FromArgb(225, 28, 28, 32)), CornerRadius = new CornerRadius(12), Padding = new Thickness(7), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 46, 0, 0), Cursor = Cursors.Arrow };
        }
        public void Put()
        {
            Show(); h = new WindowInteropHelper(this).Handle; N.AddEx(h, N.WS_EX_TOOLWINDOW, N.WS_EX_APPWINDOW); var b = p.M.Bounds; N.SetWindowPos(h, N.TOPMOST, b.L, b.T, b.W, b.H, main ? 0u : N.SWP_NOACTIVATE); if (!main) return; Activate(); Tracker.Activate(h); Focus(); v.Hot = Snap.Under(N.Cursor(), p.Wins, b); v.InvalidateVisual();
        }
    }
}
