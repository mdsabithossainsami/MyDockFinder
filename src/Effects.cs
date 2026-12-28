// Window thumbnails, the minimise animations and hover previews - all drawn live by the
// Windows compositor (DWM), so no other program is touched or recorded.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    /// A see-through window that can hold DWM thumbnails.
    public class Glass : IDisposable
    {
        public HwndSource Src; public IntPtr H { get { return Src.Handle; } }
        public Glass(RECT r, bool passClicks = true)
        {
            var p = new HwndSourceParameters("DockFinderGlass") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)(N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE | N.WS_EX_TOPMOST), PositionX = r.L, PositionY = r.T, Width = r.W, Height = r.H };
            Src = new HwndSource(p); Src.CompositionTarget.BackgroundColor = Colors.Transparent; N.ClearGlass(Src.Handle); N.Corner(Src.Handle, 1);
            if (passClicks) Src.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => { if (m == 0x84) { done = true; return new IntPtr(-1); } return IntPtr.Zero; });
        }
        public void Show(RECT r) { N.SetWindowPos(H, N.TOPMOST, r.L, r.T, r.W, r.H, N.SWP_NOACTIVATE | N.SWP_SHOW); }
        public void Dispose() { if (Src != null) { Src.Dispose(); Src = null; } }
    }

    public class Thumb : IDisposable
    {
        IntPtr id; public SIZE Size; public bool Ok { get { return id != IntPtr.Zero; } }
        public Thumb(IntPtr dst, IntPtr src) { if (N.DwmRegisterThumbnail(dst, src, out id) != 0) id = IntPtr.Zero; else N.DwmQueryThumbnailSourceSize(id, out Size); }
        public void Set(RECT dst, byte op = 255, RECT? src = null, bool show = true)
        {
            if (id == IntPtr.Zero) return; var p = new N.THUMBPROPS { flags = 1 | 4 | 8 | (src.HasValue ? 2u : 0), dst = dst, opacity = op, visible = show ? 1 : 0, src = src ?? new RECT() }; N.DwmUpdateThumbnailProperties(id, ref p);
        }
        public void Dispose() { if (id != IntPtr.Zero) { N.DwmUnregisterThumbnail(id); id = IntPtr.Zero; } }
    }

    /// Live miniature of a minimised window in the Dock.
    public class GlassThumb : IDisposable
    {
        Glass g; Thumb t; Image badge; RECT cur;
        public GlassThumb(IntPtr w) { g = new Glass(new RECT(-9000, -9000, -8990, -8990)); t = new Thumb(g.H, w); }
        public void Move(RECT r)
        {
            if (g == null || (r.L == cur.L && r.T == cur.T && r.R == cur.R && r.B == cur.B)) return; cur = r; g.Show(r);
            double k = t.Size.W > 0 ? Math.Min((double)r.W / t.Size.W, (double)r.H / t.Size.H) : 1; int w = (int)(t.Size.W * k), h = (int)(t.Size.H * k); t.Set(new RECT((r.W - w) / 2, r.H - h, (r.W + w) / 2, r.H));
        }
        public void Badge(ImageSource s, RECT r) { }
        public void Dispose() { if (g == null) return; t.Dispose(); g.Dispose(); g = null; }
    }

    /// Genie, scale and suck effects: the window's thumbnail is cut in strips that are moved every frame.
    public static class Genie
    {
        static int StripCount(double len) { return (int)Math.Max(48, Math.Min(140, len / 4)); } static readonly HashSet<IntPtr> busy = new HashSet<IntPtr>();
        public static bool Busy(IntPtr h) { return busy.Contains(h); }
        public static readonly string[] Effects = { "genie", "scale", "suck", "none" };

        public static void Play(IntPtr win, RECT from, Func<RECT> target, int edge, bool restore, Action done)
        {
            var fx = Cfg.S("minimize.effect", "genie"); if (fx == "none" || busy.Contains(win) || from.W < 40 || from.H < 30) { done(); return; }
            var mon = Mon.OfPoint(new POINT { X = (from.L + from.R) / 2, Y = (from.T + from.B) / 2 }).Bounds; var first = target();
            var area = new RECT(Math.Min(mon.L, first.L), Math.Min(mon.T, first.T), Math.Max(mon.R, first.R), Math.Max(mon.B, first.B)); var g = new Glass(area); int n = fx == "scale" ? 1 : StripCount(edge == 1 || edge == 2 ? from.W : from.H);
            var th = Enumerable.Range(0, n).Select(i => new Thumb(g.H, win)).ToArray(); if (!th[0].Ok) { foreach (var t in th) t.Dispose(); g.Dispose(); done(); return; }
            busy.Add(win); var src = th[0].Size; double dur = Cfg.D("minimize.speed", 420) / 1000.0; if (Cfg.B("minimize.shiftslow", true) && (N.GetAsyncKeyState(0x10) & 0x8000) != 0) dur *= 6;
            bool vert = edge == 1 || edge == 2; var sw = Stopwatch.StartNew(); EventHandler tick = null; bool shown = false;
            // the visible frame is a little smaller than the thumbnail source (invisible resize borders)
            Action<double> draw = p =>
            {
                var to = target(); if (fx == "scale")
                {
                    double q = p * p * (3 - 2 * p); Func<int, int, int> L = (a, b) => (int)Math.Round(a + (b - a) * q); th[0].Set(new RECT(L(from.L, to.L) - area.L, L(from.T, to.T) - area.T, L(from.R, to.R) - area.L, L(from.B, to.B) - area.T), (byte)(255 * (1 - Math.Max(0, q - 0.6) / 0.4 * 0.9))); return;
                }
                double bendT = fx == "suck" ? 0.25 : 0.45, bend = Smooth(Math.Min(1, p / bendT)), slide = Math.Max(0, (p - bendT * 0.55) / (1 - bendT * 0.55)); slide = slide * slide * (fx == "suck" ? 1 : 1.6 - 0.6 * slide);
                // a = axis towards the Dock, c = across it
                double a0, a1, c0, c1, t0, t1, ta; bool neg = edge == 1 || edge == 3; if (!vert) { a0 = from.T; a1 = from.B; c0 = from.L; c1 = from.R; t0 = to.L; t1 = to.R; ta = neg ? to.B : to.T; } else { a0 = from.L; a1 = from.R; c0 = from.T; c1 = from.B; t0 = to.T; t1 = to.B; ta = neg ? to.R : to.L; }
                double near = neg ? Math.Max(a1, ta + 1) : Math.Min(a0, ta - 1), shift = (neg ? ta - a1 : ta - a0) * slide, tail = neg ? to.H * 0.5 : 0;
                Func<double, double, double, double> edgeAt = (a, wide, tight) => { double f = neg ? (near - a) / (near - ta) : (a - near) / (ta - near); f = Math.Max(0, Math.Min(1, f)); return wide + (tight - wide) * Smooth(f) * bend; };
                for (int i = 0; i < n; i++)
                {
                    double f0 = i / (double)n, f1 = (i + 1) / (double)n, s0 = a0 + (a1 - a0) * f0 + shift, s1 = a0 + (a1 - a0) * f1 + shift; double lim = neg ? to.T : vert ? to.R : to.B; bool gone;
                    if (neg) { double l = vert ? to.L : to.T; gone = s1 <= l; s0 = Math.Max(s0, l); } else { gone = s0 >= lim; s1 = Math.Min(s1, lim); }
                    double mid = (s0 + s1) / 2, e0 = edgeAt(mid, c0, t0), e1 = edgeAt(mid, c1, t1); int p0 = (int)Math.Floor(s0), p1 = (int)Math.Floor(s1); if (p1 <= p0) p1 = p0 + 1;
                    var d = vert ? new RECT(p0 - area.L, (int)e0 - area.T, p1 - area.L, (int)e1 - area.T) : new RECT((int)e0 - area.L, p0 - area.T, (int)e1 - area.L, p1 - area.T);
                    var sr = vert ? new RECT((int)(src.W * f0), 0, Math.Max((int)(src.W * f0) + 1, (int)(src.W * f1)), src.H) : new RECT(0, (int)(src.H * f0), src.W, Math.Max((int)(src.H * f0) + 1, (int)(src.H * f1))); th[i].Set(d, 255, sr, !gone && d.W > 0);
                }
            };
            Action end = () => { CompositionTarget.Rendering -= tick; foreach (var t in th) t.Dispose(); g.Dispose(); busy.Remove(win); };
            tick = (s, e) =>
            {
                double p = Math.Min(1, sw.Elapsed.TotalSeconds / dur);
                try { draw(restore ? 1 - p : p); if (!shown) { shown = true; g.Show(area); } } catch (Exception ex) { Log.Write("genie", ex); p = 1; }
                if (p < 1) return; if (!restore) { end(); done(); return; }
                CompositionTarget.Rendering -= tick; done(); // window is back; drop the overlay a moment later
                var w = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) }; w.Tick += (a, b) => { w.Stop(); end(); }; w.Start();
            };
            try { draw(restore ? 1 : 0); g.Show(area); shown = true; } catch { } CompositionTarget.Rendering += tick;
        }
        static double Smooth(double x) { return x * x * (3 - 2 * x); }
    }

    /// Hover previews of an app's windows.
    public class Preview : Popup
    {
        protected override bool Eases { get { return false; } }
        static Preview cur; static DispatcherTimer bye; public static bool IsOpen { get { return cur != null; } }
        readonly List<Thumb> thumbs = new List<Thumb>(); readonly List<KeyValuePair<Border, AppWin>> cells = new List<KeyValuePair<Border, AppWin>>(); DispatcherTimer peekT; Glass peek; Thumb peekThumb;
        public static void ShowFor(DockItem it, RECT r, int edge)
        {
            Hide2(); var wins = it.Wins.Where(w => N.IsWindow(w.H)).Take(8).ToList(); if (wins.Count == 0) return; cur = new Preview(wins, it, edge); int g = 12;
            if (edge == 0) cur.ShowAt((r.L + r.R) / 2, r.T - g, 0.5, 1); else if (edge == 3) cur.ShowAt((r.L + r.R) / 2, r.B + g, 0.5, 0); else if (edge == 1) cur.ShowAt(r.R + g, (r.T + r.B) / 2, 0, 0.5); else cur.ShowAt(r.L - g, (r.T + r.B) / 2, 1, 0.5); cur.Register();
        }
        Preview(List<AppWin> wins, DockItem it, int edge)
        {
            Dismiss = false; var p = new StackPanel { Orientation = edge == 1 || edge == 2 ? Orientation.Vertical : Orientation.Horizontal, Margin = new Thickness(6) }; double size = Cfg.D("DWMThumbnail.size", 138) * 1.35; bool title = Cfg.B("DWMThumbnail.title", true), ctl = Cfg.B("DWMThumbnail.control", true);
            foreach (var w in wins)
            {
                var ww = w; double rw = Math.Max(1, w.Last.W), rh = Math.Max(1, w.Last.H), k = Math.Min(size * 1.6 / rw, size / rh), cw = Math.Max(150, rw * k), ch = Math.Max(60, rh * k);
                var hole = new Border { Width = cw, Height = ch, Margin = new Thickness(6, 2, 6, 6) }; var head = new DockPanel { Height = 24, Margin = new Thickness(8, 2, 6, 0), Width = cw - 4 };
                if (ctl) { var c = Light(Color.FromRgb(255, 95, 87), () => { Tracker.Close(ww.H); Hide2(); }); var m = Light(Color.FromRgb(254, 188, 46), () => { Hide2(); Tracker.Minimize(ww.H); }); var z = Light(Color.FromRgb(40, 200, 64), () => { Hide2(); Tracker.Activate(ww.H); Tracker.ToggleMax(ww.H); }); head.Children.Add(UI.Row(c, m, z)); }
                if (title) { var t = UI.Text(w.Title, 12); t.Margin = new Thickness(6, 0, 0, 0); head.Children.Add(t); }
                var cell = new Border { Child = UI.Col(head, hole), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent };
                cell.MouseEnter += (s, e) => { cell.Background = Look.HoverB; Peek(ww); }; cell.MouseLeave += (s, e) => { cell.Background = Brushes.Transparent; Peek(null); };
                cell.MouseLeftButtonUp += (s, e) => { Hide2(); if (N.IsIconic(ww.H) && DockWindow.Me != null) DockWindow.Me.View.Restore(ww); else Tracker.Activate(ww.H); }; cells.Add(new KeyValuePair<Border, AppWin>(hole, w)); p.Children.Add(cell);
            }
            Content = p; MouseEnter += (s, e) => { if (bye != null) bye.Stop(); }; MouseLeave += (s, e) => HideSoon();
        }
        public static FrameworkElement Light(Color c, Action a) { var b = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7), Background = Look.Br(c), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }; var ink = Look.Br(Color.FromArgb(150, 0, 0, 0)); var sign = new System.Windows.Shapes.Path { Data = Geometry.Parse(c.R == 255 ? "M4,4 L9,9 M9,4 L4,9" : c.R > 200 ? "M3.5,6.5 L9.5,6.5" : "M3.5,6.5 L9.5,6.5 M6.5,3.5 L6.5,9.5"), Stroke = ink, StrokeThickness = 1.3, Visibility = Visibility.Hidden }; b.Child = sign; b.MouseEnter += (s, e) => sign.Visibility = Visibility.Visible; b.MouseLeave += (s, e) => sign.Visibility = Visibility.Hidden;
            b.MouseLeftButtonDown += (s, e) => e.Handled = true; /* or the title bar starts to drag the window and the click is lost */ b.MouseLeftButtonUp += (s, e) => { e.Handled = true; a(); }; return b; }
        void Register()
        {
            double s = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; foreach (var c in cells)
            { var o = c.Key.TransformToAncestor(this).Transform(new Point()); var t = new Thumb(H, c.Value.H); if (!t.Ok) continue; double bw = c.Key.Width * s, bh = c.Key.Height * s, k = Math.Min(bw / Math.Max(1, t.Size.W), bh / Math.Max(1, t.Size.H)); int w = (int)(t.Size.W * k), h = (int)(t.Size.H * k), x = (int)(o.X * s + (bw - w) / 2), y = (int)(o.Y * s + (bh - h) / 2); t.Set(new RECT(x, y, x + w, y + h)); thumbs.Add(t); }
        }
        void Peek(AppWin w)
        {
            if (peekT != null) peekT.Stop(); if (peek != null) { peekThumb.Dispose(); peek.Dispose(); peek = null; } if (w == null || !Cfg.B("DWMThumbnail.aeropeek", true) || w.Last.W < 50) return;
            peekT = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }; peekT.Tick += (s, e) => { peekT.Stop(); if (cur != this) return; peek = new Glass(w.Last); peekThumb = new Thumb(peek.H, w.H); peekThumb.Set(new RECT(0, 0, w.Last.W, w.Last.H)); peek.Show(w.Last); N.SetWindowPos(H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE); if (DockWindow.Me != null) N.SetWindowPos(DockWindow.Me.H, N.TOPMOST, 0, 0, 0, 0, 3 | N.SWP_NOACTIVATE); }; peekT.Start();
        }
        protected override void OnClosed(EventArgs e) { base.OnClosed(e); Peek(null); foreach (var t in thumbs) t.Dispose(); }
        public static void HideSoon() { if (cur == null) return; if (bye == null) { bye = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) }; bye.Tick += (s, e) => { bye.Stop(); Hide2(); }; } bye.Stop(); bye.Start(); }
        static void Hide2() { if (bye != null) bye.Stop(); if (cur != null) { var c = cur; cur = null; c.Close(); if (DockWindow.Me != null) DockWindow.Me.View.Wake(); } }
        public static new void Hide() { Hide2(); }
    }
}
