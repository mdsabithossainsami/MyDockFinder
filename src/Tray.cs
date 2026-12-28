// Tray icons of other programs. Programs announce their icons to the window class
// "Shell_TrayWnd"; we stand in front of Explorer's, note the icon, and pass every message on.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    public class TrayIcon
    {
        public IntPtr H; public uint Id, Msg, Ver; public Guid G; public string Tip = ""; public ImageSource Img; public bool Hidden; public string Exe;
        public string Key { get { return Exe ?? ""; } }
        ImageSource seen; int plain;
        /// 1 a white sign, -1 a black sign, 0 a picture with colours. White on white cannot be seen, so signs take the colour of the bar's text.
        public int Plain
        {
            get
            {
                if (seen == Img) return plain; seen = Img; plain = 0; var b = Img as System.Windows.Media.Imaging.BitmapSource; if (b == null) return 0; var c = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = c.PixelWidth, h = c.PixelHeight; var p = new byte[w * h * 4]; c.CopyPixels(p, w * 4, 0); int n = 0, col = 0; double sum = 0;
                for (int i = 0; i < p.Length; i += 4) { if (p[i + 3] < 110) continue; n++; int hi = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), lo = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2])); if (hi - lo > 45) col++; sum += (hi + lo) / 2.0; } if (n == 0 || n > w * h * 0.88 || col > n * 0.05) return 0; sum /= n; return plain = sum > 205 ? 1 : sum < 60 ? -1 : 0;
            }
        }
        void Send(uint m, POINT p)
        {
            if (Ver >= 4) N.SendNotifyMessage(H, Msg, new IntPtr((p.X & 0xffff) | (p.Y << 16)), new IntPtr((long)(m | (Id << 16)))); else N.SendNotifyMessage(H, Msg, new IntPtr(Id), new IntPtr(m));
        }
        public void Mouse(MouseButton b, bool dbl)
        {
            N.AllowSetForegroundWindow((int)N.Pid(H)); var p = N.Cursor();
            if (b == MouseButton.Left) { Send(dbl ? 0x203u : 0x201u, p); Send(0x202, p); if (Ver >= 3 && !dbl) Send(0x400, p); }
            else if (b == MouseButton.Right) { Send(0x204, p); Send(0x205, p); if (Ver >= 3) Send(0x7B, p); }
        }
    }

    public static class TrayHost
    {
        public static readonly List<TrayIcon> Icons2 = new List<TrayIcon>(); public static event Action Changed;
        static IntPtr h, notify, band; static N.WndProc proc; static DispatcherTimer top; public static bool Running { get { return h != IntPtr.Zero; } }
        [StructLayout(LayoutKind.Sequential)] struct COPY { public IntPtr data; public int cb; public IntPtr p; }

        public static void Start()
        {
            if (h != IntPtr.Zero) return; proc = Proc; var inst = N.GetModuleHandle(null);
            foreach (var c in new[] { "Shell_TrayWnd", "TrayNotifyWnd" }) { var wc = new N.WNDCLASS { proc = proc, inst = inst, name = c }; N.RegisterClass(ref wc); }
            h = N.CreateWindowEx((uint)(N.WS_EX_TOPMOST | N.WS_EX_TOOLWINDOW | N.WS_EX_NOACTIVATE), "Shell_TrayWnd", "", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero); if (h == IntPtr.Zero) { Log.Write("tray host window failed"); return; }
            notify = N.CreateWindowEx(0, "TrayNotifyWnd", "", 0x40000000, 0, 0, 0, 0, h, IntPtr.Zero, inst, IntPtr.Zero); band = N.CreateWindowEx(0, "TrayNotifyWnd", "", 0x40000000, 0, 0, 0, 0, h, IntPtr.Zero, inst, IntPtr.Zero); if (band != IntPtr.Zero) Progress.Attach(h, band); Front();
            top = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; top.Tick += (s, e) => { if (N.FindWindow("Shell_TrayWnd", null) != h) Front(); Prune(); }; top.Start();
            N.SendNotifyMessage(new IntPtr(0xffff), N.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); // asks programs to announce their icons again
        }
        /// Our own app-bar calls must reach Explorer directly: sent to a window of this process, their data is a private pointer.
        public static IntPtr AppBar(uint m, ref N.APPBARDATA d) { if (h == IntPtr.Zero) return N.SHAppBarMessage(m, ref d); N.SetWindowPos(h, N.BOTTOM, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); try { return N.SHAppBarMessage(m, ref d); } finally { Front(); } }
        static void Front() { N.SetWindowPos(h, N.TOPMOST, 0, 0, 0, 0, N.SWP_NOMOVE | N.SWP_NOSIZE | N.SWP_NOACTIVATE); }
        public static void Stop() { if (h == IntPtr.Zero) return; top.Stop(); Progress.Detach(h); N.DestroyWindow(h); h = band = IntPtr.Zero; Icons2.Clear(); }
        static void Prune() { if (Icons2.RemoveAll(i => !N.IsWindow(i.H)) > 0) Fire(); }
        static void Fire() { if (Changed != null) Changed(); }

        static IntPtr Proc(IntPtr w, uint m, IntPtr wp, IntPtr lp)
        {
            if (w == band && w != IntPtr.Zero && m >= 0x400 && m < 0xC000) return Progress.Message(m, wp, lp);
            if (w != h) return N.DefWindowProc(w, m, wp, lp);
            if (m == 0x4A)
            {
                bool mine = false; try { var c = (COPY)Marshal.PtrToStructure(lp, typeof(COPY)); if (c.data.ToInt64() == 1 && c.cb >= 40) { Notify(c.p, c.cb); mine = true; } } catch (Exception e) { Log.Write("tray message", e); }
                // Explorer still gets everything: its own tray, app bars and overflow keep working.
                IntPtr r = IntPtr.Zero, real = Shell.RealTray; if (real != IntPtr.Zero) N.SendMessageTimeout(real, m, wp, lp, 2, 1500, out r); return mine && r == IntPtr.Zero ? new IntPtr(1) : r;
            }
            if (m >= 0x400) { var real = Shell.RealTray; if (real != IntPtr.Zero) { IntPtr r; N.SendMessageTimeout(real, m, wp, lp, 2, 500, out r); return r; } }
            return N.DefWindowProc(w, m, wp, lp);
        }
        /// Wire format: signature, command, then a 32-bit NOTIFYICONDATA.
        static void Notify(IntPtr p, int cb)
        {
            uint cmd = (uint)Marshal.ReadInt32(p, 4); var d = p + 8; int size = cb - 8; Func<int, uint> U = o => o + 4 <= size ? (uint)Marshal.ReadInt32(d, o) : 0;
            var hwnd = new IntPtr((int)U(4)); uint id = U(8), flags = U(12), msg = U(16), hicon = U(20); Func<int, int, string> S = (o, n) => { if (o + n * 2 > size) return ""; var s = Marshal.PtrToStringUni(d + o, n); int z = s.IndexOf('\0'); return z < 0 ? s : s.Substring(0, z); };
            uint state = U(280), mask = U(284), ver = U(800); Guid g = Guid.Empty; if ((flags & 0x20) != 0 && 952 + 0 <= size && size >= 952) { var b = new byte[16]; Marshal.Copy(d + 936, b, 0, 16); g = new Guid(b); }
            var it = Icons2.FirstOrDefault(i => g != Guid.Empty ? i.G == g : i.H == hwnd && i.Id == id);
            if (cmd == 2) { if (it != null) { Icons2.Remove(it); Fire(); } return; }
            if (cmd == 4) { if (it != null) it.Ver = ver; return; }
            if (cmd > 1) return; if (it == null) { if (!N.IsWindow(hwnd)) return; it = new TrayIcon { H = hwnd, Id = id, G = g }; var ex = N.ProcessPath(N.Pid(hwnd)); it.Exe = ex == null ? "" : ex.ToLowerInvariant(); Icons2.Add(it); }
            it.H = hwnd; if ((flags & 1) != 0) it.Msg = msg; if ((flags & 2) != 0 && hicon != 0) { var c = N.CopyIcon(new IntPtr((int)hicon)); if (c != IntPtr.Zero) { it.Img = Icons.FromHIcon(c); N.DestroyIcon(c); } }
            if ((flags & 4) != 0) it.Tip = S(24, 128); if ((flags & 8) != 0 && (mask & 1) != 0) it.Hidden = (state & 1) != 0;
            if ((flags & 0x10) != 0 && !string.IsNullOrEmpty(S(288, 256))) { /* balloon: Windows shows it itself */ }
            Fire();
        }
        /// debug.demo=1: made-up icons for pictures and checks.
        static List<TrayIcon> example; static List<TrayIcon> Example() { return example ?? (example = new[] { 0xE753, 0xE720, 0xE8BD, 0xE713, 0xE774 }.Select((g, i) => new TrayIcon { Exe = "example" + i, Tip = "Example " + (i + 1), Img = i == 0 || i == 3 ? Icons.Render(dc => Glyph(dc, g, i == 0 ? Brushes.White : Brushes.Black)) : Icons.Render(dc => { dc.DrawRoundedRectangle(Look.Br(new[] { Colors.Teal, Color.FromRgb(88, 86, 214), Colors.OrangeRed, Colors.Teal, Color.FromRgb(52, 170, 90) }[i]), null, new Rect(8, 8, 240, 240), 56, 56); Glyph(dc, g, Brushes.White, 150); }) }).ToList()); }
        static void Glyph(DrawingContext dc, int g, Brush b, double size = 230) { var t = new FormattedText(char.ConvertFromUtf32(g), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Look.Glyphs, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b, 1); dc.DrawText(t, new Point(128 - t.Width / 2, 128 - t.Height / 2)); }
        public static IEnumerable<TrayIcon> Visible { get { return Cfg.B("debug.demo") ? Example() : Icons2.Where(i => !i.Hidden && i.Img != null && !i.Exe.EndsWith("\\windows\\explorer.exe")); } }
        public static UIElement View(TrayIcon t, double size)
        {
            ImageSource s = t.Img; bool light = EdgeColor.Lum(Look.Fg) > 0.5; if ((!Cfg.B("finder.systemtray_color", true) || t.Plain == 1 && !light || t.Plain == -1 && light) && s is System.Windows.Media.Imaging.BitmapSource) { var br = new ImageBrush(s); var r = new System.Windows.Shapes.Rectangle { Width = size, Height = size, Fill = Look.FgB, OpacityMask = br }; return Wrap(t, r); }
            var im = new Image { Source = s, Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); return Wrap(t, im);
        }
        static UIElement Wrap(TrayIcon t, FrameworkElement e)
        {
            var b = UI.Hover(e, null, 5, new Thickness(4, 3, 4, 3)); b.ToolTip = string.IsNullOrEmpty(t.Tip) ? System.IO.Path.GetFileNameWithoutExtension(t.Exe) : t.Tip; b.VerticalAlignment = VerticalAlignment.Center; b.MouseUp += (s, a) => { a.Handled = true; if (a.ChangedButton != MouseButton.Middle) t.Mouse(a.ChangedButton, false); }; b.MouseDown += (s, a) => { if (a.ClickCount == 2 && a.ChangedButton == MouseButton.Left) t.Mouse(MouseButton.Left, true); }; return b;
        }
    }

    public static class TrayPop
    {
        public static void Open(int x, int y, double ax, double ay, string key)
        {
            var p = new Popup { Key = key }; Action fill = () => { var w = new WrapPanel { MaxWidth = 210, Margin = new Thickness(8) }; foreach (var t in TrayHost.Visible) w.Children.Add(TrayHost.View(t, 20)); if (w.Children.Count == 0) w.Children.Add(UI.Text(Lang.T(TrayHost.Running ? "No tray icons" : "Tray icons are turned off"), 12, Look.Fg2B)); p.Content = w; }; fill(); TrayHost.Changed += fill; p.Closed += (s, e) => TrayHost.Changed -= fill; p.ShowAt(x, y, ax, ay);
        }
    }
}
