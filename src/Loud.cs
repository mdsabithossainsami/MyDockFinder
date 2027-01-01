// The volume: the keys of the keyboard, the bar that shows how loud it is, and the quiet drop of water.
// The keys are asked for from Windows as ordinary hot keys. No keyboard hook; when DockFinder ends, Windows has them back at once.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DockFinder
{
    public static class Loud
    {
        const int First = 200; static readonly uint[] keys = { 0xAD, 0xAE, 0xAF }; // off, down, up
        /// The Windows style leaves the keys to Windows.
        public static bool Wanted { get { return Cfg.I("finder.mediatype", 1) != 0; } }
        public static bool Taken; static bool lost; static IntPtr h;
        /// Every key also together with Shift, Ctrl and Alt, for whoever holds one down in a game.
        public static void Keys(IntPtr hwnd)
        {
            h = hwnd; if (h == IntPtr.Zero) return; if (Taken || lost) for (int i = 0; i < 24; i++) N.UnregisterHotKey(h, First + i); Taken = lost = false; if (!Wanted || Popup.Quiet && !Cfg.B("debug.keys") || Popup.Offscreen) return;
            int got = 0; for (int i = 0; i < 24; i++) if (N.RegisterHotKey(h, First + i, (uint)(i / 3), keys[i % 3]) && i < 3) got++; Taken = got == 3; lost = !Taken;
        }
        /// Another program had the keys, perhaps only the copy of DockFinder that was just ending.
        public static void Again() { if (lost) Keys(h); }
        public static int Step { get { return Math.Max(1, Math.Min(20, Cfg.I("finder.vol_step", 2))); } }
        public static bool Pressed(int id) { if (id < First || id >= First + 24) return false; int k = (id - First) % 3; Go(k == 0 ? 0 : k == 1 ? -Step : Step, k == 0, 0); return true; }

        static double play = -1; static bool quiet; static readonly double[] more = new double[2]; static readonly bool[] turn = new bool[2], busy = new bool[2];
        /// Changes the volume (flow 0) or the microphone (1). The sound device is asked in the background; what is pressed meanwhile is added up, so a held key never piles up.
        public static async void Go(double by, bool mute, int flow)
        {
            if (Popup.Quiet) { if (play < 0) play = 60; if (mute) quiet = !quiet; else { play = Next(play, by, Step); if (by > 0) quiet = false; } Osd.Show(flow, play, quiet); return; } /* a test copy only plays it, the PC keeps its volume */ if (mute) turn[flow] = !turn[flow]; else more[flow] += by; if (busy[flow]) return; busy[flow] = true;
            try
            {
                while (more[flow] != 0 || turn[flow])
                {
                    double d = more[flow]; bool t = turn[flow]; more[flow] = 0; turn[flow] = false; double v = -1; bool off = false;
                    await Task.Run(() => { v = Audio.Get(flow); if (v < 0) return; off = Audio.Muted(flow); if (t) Audio.Mute(off = !off, flow); if (d != 0) { v = Next(v, d, Step); Audio.Set(v, flow, !(off && d < 0)); if (d > 0 && v > 0) off = false; } });
                    if (v < 0) break; if (flow == 0) { Audio.Out = v; Audio.OutOff = off; } else { Audio.Mic = v; Audio.MicOff = off; } Osd.Show(flow, v, off); FinderBar.Signs();
                }
            }
            catch (Exception e) { Log.Write("volume", e); }
            finally { busy[flow] = false; }
        }
        /// Whole steps land on whole steps: 2 % makes even numbers, as with Windows. Several presses may come as one.
        public static double Next(double v, double d, int step) { v = Math.Round(v); if (Math.Abs(d) % step == 0) v = d > 0 ? Math.Floor(v / step) * step : Math.Ceiling(v / step) * step; return Math.Max(0, Math.Min(100, v + d)); }

        public static bool Warns { get { return Cfg.B("finder.vol_warn", true); } } public static double Alert { get { return Math.Max(20, Math.Min(100, Cfg.D("finder.vol_alert", 80))); } }
        public static readonly Color Red = Color.FromRgb(232, 76, 64);
        /// The usual colour; over the last steps before the alert level it turns into a calm red.
        public static Color Shade(double v, Color usual, double alert) { double k = 1 - (alert - v) / 6; return k <= 0 ? usual : Mix(usual, Red, Math.Min(1, k)); }
        static Color Mix(Color a, Color b, double k) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k)); }
    }

    /// A thin plain bar that fills and empties smoothly. It only works while it moves.
    public class Meter : FrameworkElement
    {
        double now = -1, goal, alert = 1000; bool runs; TimeSpan last; public event Action<double, Color> Moved;
        public Meter(double w, double h) { Width = w; Height = h; Unloaded += (s, e) => Stop(); }
        /// Nearly white on a dark panel, dark grey on a light one, as in macOS.
        public static Color Plain { get { return Look.Dark ? Color.FromRgb(236, 236, 238) : Color.FromRgb(72, 72, 74); } }
        public double Now { get { return now; } } public Color Tone { get { return Loud.Shade(now, Plain, alert); } }
        public void To(double v, double alertAt) { goal = Math.Max(0, Math.Min(100, v)); alert = alertAt; if (now < 0 || Popup.Offscreen || !SystemParameters.ClientAreaAnimation) { now = goal; Tell(); return; } if (!runs && now != goal) { runs = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Run; } else Tell(); }
        void Stop() { if (runs) { runs = false; CompositionTarget.Rendering -= Run; } }
        void Run(object s, EventArgs e) { var t = ((RenderingEventArgs)e).RenderingTime; if (t == last) return; double dt = last == TimeSpan.Zero ? 0.016 : Math.Min(0.05, (t - last).TotalSeconds); last = t; now = Toward(now, goal, dt); if (now == goal) Stop(); Tell(); }
        /// Fast at first, then softly to the end, whatever the picture rate is.
        public static double Toward(double a, double b, double dt) { a += (b - a) * (1 - Math.Exp(-13 * dt)); return Math.Abs(b - a) < 0.15 ? b : a; }
        void Tell() { InvalidateVisual(); if (Moved != null) Moved(now, Tone); }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, r = h / 2; if (w < h || h < 1) return;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), r, r)); dc.DrawRectangle(Look.Br(Look.Dark ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(34, 0, 0, 0)), null, new Rect(0, 0, w, h));
            if (now > 0.2) dc.DrawRoundedRectangle(Look.Br(Tone), null, new Rect(0, 0, Math.Max(h, w * now / 100), h), r, r); dc.Pop();
        }
    }

    /// The loudspeaker, drawn here: a filled body and up to three waves. Waves that are not reached stay faintly visible, so nothing jumps.
    public class Speaker : FrameworkElement
    {
        static readonly Geometry body = Shape("M3.1,9.1 L6.4,9.1 L10.9,5.3 C11.5,4.8 12.2,5.1 12.2,5.9 L12.2,18.1 C12.2,18.9 11.5,19.2 10.9,18.7 L6.4,14.9 L3.1,14.9 C2.4,14.9 2,14.5 2,13.8 L2,10.2 C2,9.5 2.4,9.1 3.1,9.1 Z");
        static readonly Geometry[] waves = { Wave(3.4), Wave(6.6), Wave(9.8) }; int reach; bool off;
        static Geometry Shape(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
        static Geometry Wave(double r) { double a = 42 * Math.PI / 180, x = 11.6 + r * Math.Cos(a), y = r * Math.Sin(a); var f = new PathFigure { StartPoint = new Point(x, 12 - y) }; f.Segments.Add(new ArcSegment(new Point(x, 12 + y), new Size(r, r), 0, false, SweepDirection.Clockwise, true)); var g = new PathGeometry(new[] { f }); g.Freeze(); return g; }
        static Pen Line(Color c, double w) { var p = new Pen(Look.Br(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
        public static int Reach(double v) { return v <= 0 ? 0 : v < 34 ? 1 : v < 67 ? 2 : 3; }
        public void Set(double v, bool isOff) { int n = Reach(v); bool o = isOff || n == 0; if (n == reach && o == off) return; reach = n; off = o; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            double z = Math.Min(ActualWidth, ActualHeight) / 24; if (z <= 0) return; var c = Meter.Plain; dc.PushTransform(new ScaleTransform(z, z)); dc.DrawGeometry(Look.Br(c), null, body);
            if (off) { dc.DrawLine(Line(Osd.Matte, 4.6), new Point(4.4, 3.6), new Point(20, 19.9)); dc.DrawLine(Line(c, 1.7), new Point(3.6, 4), new Point(19.4, 20.3)); }
            else for (int i = 0; i < 3; i++) dc.DrawGeometry(null, Line(i < reach ? c : Color.FromArgb(58, c.R, c.G, c.B), 1.7), waves[i]); dc.Pop();
        }
    }

    /// A drop of water, made here and not read from a file: a soft tone that rises like the bubble under a drop, and a second, fainter one.
    public static class Water
    {
        const int Rate = 44100; public const int Length = 260; // milliseconds
        static System.Media.SoundPlayer[] drops; static DateTime last; static int turn;
        public static short[] Samples(double pitch)
        {
            var s = new double[Rate * Length / 1000]; Fall(s, 0.004, 560 * pitch, 2300); Fall(s, 0.098, 760 * pitch, 720); var o = new short[s.Length]; int end = Rate / 50;
            for (int i = 0; i < s.Length; i++) { double k = Math.Min(1, (s.Length - 1 - i) / (double)end); o[i] = (short)Math.Round(s[i] * k); } return o;
        }
        /// One bubble: it swells within 6 ms, its pitch climbs by about a third, and it dies away.
        static void Fall(double[] s, double at, double hz, double loud)
        {
            double turned = 0; for (int i = (int)(at * Rate); i < s.Length; i++) { double t = i / (double)Rate - at; if (t < 0) continue; turned += hz * (1 + 0.36 * (1 - Math.Exp(-t * 24))) / Rate; double swell = t < 0.006 ? 0.5 - 0.5 * Math.Cos(Math.PI * t / 0.006) : 1; s[i] += loud * swell * Math.Exp(-t * 34) * Math.Sin(2 * Math.PI * turned); }
        }
        static System.Media.SoundPlayer Player(double pitch)
        {
            var s = Samples(pitch); var m = new MemoryStream(); var w = new BinaryWriter(m); Action<string> tag = x => { foreach (char c in x) w.Write((byte)c); };
            tag("RIFF"); w.Write(36 + s.Length * 2); tag("WAVEfmt "); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); tag("data"); w.Write(s.Length * 2); foreach (short x in s) w.Write(x); w.Flush(); m.Position = 0; var p = new System.Media.SoundPlayer(m); p.Load(); return p;
        }
        /// A drop is never cut off by the next one: that would click. While a key is held it drips, it does not pile up.
        public static void Play() { var now = DateTime.UtcNow; if ((now - last).TotalMilliseconds < Length + 20 && now >= last) return; last = now; if (drops == null) drops = new[] { Player(1), Player(1.07), Player(0.95) }; drops[turn++ % drops.Length].Play(); }
    }
}
