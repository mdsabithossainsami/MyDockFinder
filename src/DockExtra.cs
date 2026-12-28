// Extras for Dock icons: progress bars and badges, jump lists, custom look of a single icon.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DockFinder
{
    /// Progress and badges that programs show on their taskbar button. Programs send them to the window named by the
    /// "TaskbandHWND" property of the taskbar; while our tray host stands in front, that is us, and all of it is passed on to Explorer.
    public static class Progress
    {
        public class P { public int State; public double Value; public ImageSource Badge; }
        static readonly Dictionary<IntPtr, P> all = new Dictionary<IntPtr, P>(); public static event Action Changed;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string s, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string s);
        public static void Attach(IntPtr tray, IntPtr band) { SetProp(tray, "TaskbandHWND", band); }
        public static void Detach(IntPtr tray) { RemoveProp(tray, "TaskbandHWND"); all.Clear(); }
        public static IntPtr Message(uint m, IntPtr w, IntPtr l)
        {
            Log.Try("progress", () => Take(m, w, l)); IntPtr r = IntPtr.Zero, tray = Shell.RealTray, real = tray == IntPtr.Zero ? IntPtr.Zero : GetProp(tray, "TaskbandHWND"); if (real != IntPtr.Zero) N.SendMessageTimeout(real, m, w, l, 2, 500, out r); return r;
        }
        static void Take(uint m, IntPtr w, IntPtr l)
        {
            int k = (int)m - 0x400; if (k != 64 && k != 65 && k != 79) return; P p; if (!all.TryGetValue(w, out p)) all[w] = p = new P();
            if (k == 64) { p.Value = Math.Max(0, Math.Min(1, (l.ToInt64() & 0xffff) / 65535.0)); if (p.State == 0 || p.State == 1) p.State = 2; } else if (k == 65) { p.State = (int)l; if (p.State == 0) p.Value = 0; }
            else { p.Badge = null; if (l != IntPtr.Zero) { var c = N.CopyIcon(l); if (c != IntPtr.Zero) { p.Badge = Icons.FromHIcon(c); N.DestroyIcon(c); } } }
            foreach (var h in all.Keys.Where(h => !N.IsWindow(h)).ToList()) all.Remove(h); if (Changed != null) Changed();
        }
        /// For the self-test.
        public static void Fake(IntPtr w, int state, double v) { all[w] = new P { State = state, Value = v }; if (Changed != null) Changed(); }
        public static P Of(DockItem i) { if (all.Count == 0 || !i.IsApp || !Cfg.B("normal.progress", true)) return null; P best = null; foreach (var w in i.Wins) { P p; if (all.TryGetValue(w.H, out p) && (p.State != 0 || p.Badge != null) && (best == null || best.State == 0)) best = p; } return best != null && Cfg.List("progress.blacklist").Contains(i.Wins[0].Exe) ? null : best; }
        public static bool Moving { get { return all.Values.Any(p => p.State == 1); } }
        public static void Draw(DrawingContext dc, P p, Rect r, double clock)
        {
            if (p.State != 0)
            {
                double h = Math.Max(4, r.Height * 0.11), w = r.Width * 0.78; var t = new Rect(r.X + (r.Width - w) / 2, r.Bottom - h * 2.1, w, h); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(170, 20, 20, 24)), new Pen(Look.Br(Color.FromArgb(120, 255, 255, 255)), 0.8), t, h / 2, h / 2);
                var c = p.State == 4 ? Color.FromRgb(255, 69, 58) : p.State == 8 ? Color.FromRgb(255, 204, 0) : Look.Pick("themes.progresscolor", Color.FromRgb(48, 209, 88)); double a = 0, b = p.Value; if (p.State == 1) { a = (clock * 0.7) % 1.3 - 0.3; b = Math.Min(1, a + 0.3); a = Math.Max(0, a); }
                t.Inflate(-1, -1); if (b > a) dc.DrawRoundedRectangle(Look.Br(c), null, new Rect(t.X + t.Width * a, t.Y, Math.Max(h - 2, t.Width * (b - a)), t.Height), t.Height / 2, t.Height / 2);
            }
            if (p.Badge != null) { double z = r.Width * 0.4; dc.DrawImage(p.Badge, new Rect(r.Right - z * 0.9, r.Y, z, z)); }
        }
    }

    /// The tasks and files a program offers in its Windows jump list. Read-only.
    public static class Jump
    {
        public class Entry { public string Title, Path, Args, Dir; }
        [ComImport, Guid("86bec222-30f2-47e0-9f25-60d11cd75c28")] class DocLists { }
        [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDocLists { [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id); [PreserveSig] int GetList(int type, uint n, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IObjArray { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IItem { void a(); void b(); [PreserveSig] int GetDisplayName(uint k, [MarshalAs(UnmanagedType.LPWStr)] out string s); }
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class LinkObj { }
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILink { [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, IntPtr fd, uint f); void b(); void c(); [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void e(); [PreserveSig] int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void g(); [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); }
        [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPersistStm { void GetClassID(out Guid g); [PreserveSig] int IsDirty(); [PreserveSig] int Load(System.Runtime.InteropServices.ComTypes.IStream s); }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IStore { void a(); void b(); [PreserveSig] int GetValue(ref N.PROPKEY k, out N.PROPVARIANT v); }
        [DllImport("shlwapi.dll")] static extern System.Runtime.InteropServices.ComTypes.IStream SHCreateMemStream(byte[] b, uint n);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, StringBuilder o, int n, IntPtr r);

        /// File name Windows derives from an application id (CRC-64 of the upper-case UTF-16 text).
        public static string Hash(string id)
        {
            ulong c = ulong.MaxValue; foreach (var b in Encoding.Unicode.GetBytes(id.ToUpperInvariant())) { c ^= b; for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? (c >> 1) ^ 0x92C64265D32139A4UL : c >> 1; } return c.ToString("x");
        }
        static readonly Dictionary<string, string> roots = new Dictionary<string, string> { { "{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.GetEnvironmentVariable("ProgramW6432") }, { "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.GetEnvironmentVariable("ProgramFiles(x86)") }, { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", Environment.SystemDirectory }, { "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.GetFolderPath(Environment.SpecialFolder.Windows) } };
        static List<string> Ids(DockItem it, string exe)
        {
            var l = new List<string>(); foreach (var w in it.Wins) if (!string.IsNullOrEmpty(w.Aumid)) l.Add(w.Aumid); if (it.Path != null && it.Path.Contains("!")) l.Add(it.Path); if (it.Tag != null) l.AddRange(AppList.All().Where(a => a.Name == it.Tag).Select(a => a.Id)); if (exe != null && exe.EndsWith("\\windows\\explorer.exe", StringComparison.OrdinalIgnoreCase)) l.Add("Microsoft.Windows.Explorer");
            if (exe != null) { foreach (var r in roots) if (!string.IsNullOrEmpty(r.Value) && exe.StartsWith(r.Value + "\\", StringComparison.OrdinalIgnoreCase)) { l.Add(r.Key + exe.Substring(r.Value.Length)); break; } l.Add(exe); } return l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        static readonly byte[] head = { 0x4C, 0, 0, 0, 1, 0x14, 2, 0, 0, 0, 0, 0, 0xC0, 0, 0, 0, 0, 0, 0, 0x46 };
        public static List<Entry> Tasks(DockItem it, string exe)
        {
            var l = new List<Entry>(); var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Recent), "CustomDestinations"); if (!Directory.Exists(dir)) return l;
            foreach (var id in Ids(it, exe))
            {
                var f = Path.Combine(dir, Hash(id) + ".customDestinations-ms"); if (!File.Exists(f) || new FileInfo(f).Length > 4 << 20) continue; byte[] b; using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b = new byte[s.Length]; int o = 0, n; while (o < b.Length && (n = s.Read(b, o, b.Length - o)) > 0) o += n; }
                for (int i = 0; i + head.Length < b.Length && l.Count < 12; i++) { if (b[i] != 0x4C) continue; int k = 1; while (k < head.Length && b[i + k] == head[k]) k++; if (k < head.Length) continue; var part = new byte[b.Length - i]; Buffer.BlockCopy(b, i, part, 0, part.Length); object lk = new LinkObj(); try { if (((IPersistStm)lk).Load(SHCreateMemStream(part, (uint)part.Length)) >= 0) { var e = Read((ILink)lk); if (e != null && !l.Any(x => x.Title == e.Title && x.Args == e.Args)) l.Add(e); } } catch { } finally { Marshal.ReleaseComObject(lk); } i += head.Length; }
                if (l.Count > 0) break;
            }
            return l;
        }
        static Entry Read(ILink k)
        {
            var s = new StringBuilder(1024); k.GetPath(s, 1024, IntPtr.Zero, 0); var e = new Entry { Path = s.ToString() }; s = new StringBuilder(4096); k.GetArguments(s, 4096); e.Args = s.ToString(); s = new StringBuilder(1024); k.GetWorkingDirectory(s, 1024); e.Dir = s.ToString(); var key = new N.PROPKEY { g = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), id = 2 }; N.PROPVARIANT v; if (((IStore)k).GetValue(ref key, out v) == 0 && v.vt == 31) e.Title = Marshal.PtrToStringUni(v.p);
            if (string.IsNullOrEmpty(e.Title)) { s = new StringBuilder(1024); k.GetDescription(s, 1024); e.Title = s.ToString(); } if (e.Title != null && e.Title.StartsWith("@")) { var o = new StringBuilder(512); if (SHLoadIndirectString(e.Title, o, 512, IntPtr.Zero) == 0) e.Title = o.ToString(); else return null; } if (e.Path == "") return null; if (string.IsNullOrEmpty(e.Title)) e.Title = Path.GetFileNameWithoutExtension(e.Path); return e;
        }
        /// Recent files as Windows recorded them for this program.
        public static List<string> Recent(DockItem it, string exe, int max)
        {
            var l = new List<string>(); foreach (var id in Ids(it, exe))
            {
                object o = null, d = new DocLists(); try { var x = (IDocLists)d; var g = typeof(IObjArray).GUID; if (x.SetAppID(id) < 0 || x.GetList(0, (uint)max + 4, ref g, out o) < 0 || o == null) continue; uint n; ((IObjArray)o).GetCount(out n); var gi = typeof(IItem).GUID; for (uint i = 0; i < n && l.Count < max; i++) { object q; string s; if (((IObjArray)o).GetAt(i, ref gi, out q) < 0 || q == null) continue; if (((IItem)q).GetDisplayName(0x80058000, out s) == 0 && !l.Contains(s) && (File.Exists(s) || Directory.Exists(s))) l.Add(s); } }
                catch { } finally { Marshal.ReleaseComObject(d); } if (l.Count > 0) break;
            }
            return l;
        }
        public static void Run(Entry e) { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Path, e.Args ?? "") { UseShellExecute = true, WorkingDirectory = Directory.Exists(e.Dir) ? e.Dir : "" }); } catch (Exception x) { Log.Write("jump list", x); } }
    }

    /// How one icon is drawn: size, offset, background, shadow, corner roundness. Kept as text in ico.ini.
    public class IconLook
    {
        public double Scale = 100, X, Y, Angle = 90, Round = 23; public string Bg = "", Bg2 = ""; public bool Shadow;
        /// Colours: a tint with its strength, how colourful, how bright (100 = as it is).
        public string Tone = ""; public double Much = 60, Sat = 100, Lum = 100;
        public bool Coloured { get { return Tone != "" && Much > 0 || Sat != 100 || Lum != 100; } }
        /// The colours chosen for all icons together.
        public static IconLook All { get { return new IconLook { Tone = Cfg.S("themes.icontone"), Much = Cfg.D("themes.icontonemuch", 60), Sat = Cfg.D("themes.iconsat", 100), Lum = Cfg.D("themes.iconlum", 100) }; } }
        public ImageSource Paint(ImageSource s) { return s == null || !Coloured ? s : Shade(s, Tone == "" ? (Color?)null : C(Tone, Colors.Gray), Much / 100, Sat / 100, Lum / 100); }
        /// The part of the look that a second layer on top needs: place and size, but no background of its own.
        public IconLook Front() { var k = (IconLook)MemberwiseClone(); k.Bg = k.Bg2 = ""; k.Shadow = false; k.Round = 23; return k; }
        /// Where a point of the picture ends up.
        public Point Map(Point p) { return new Point(128 + (p.X - 128) * Scale / 100 + X * 1.28, 128 + (p.Y - 128) * Scale / 100 + Y * 1.28); }
        public static ImageSource Shade(ImageSource src, Color? tone, double much, double sat, double lum)
        {
            var b = src as BitmapSource ?? (BitmapSource)Icons.Render(dc => dc.DrawImage(src, new Rect(0, 0, 256, 256))); if (b.Format != PixelFormats.Pbgra32) b = new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; var p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); double tr = tone.HasValue ? tone.Value.R / 255.0 : 0, tg = tone.HasValue ? tone.Value.G / 255.0 : 0, tb = tone.HasValue ? tone.Value.B / 255.0 : 0; if (!tone.HasValue) much = 0;
            for (int i = 0; i < p.Length; i += 4)
            {
                double a = p[i + 3] / 255.0; if (a <= 0) continue; double B = p[i] / 255.0 / a, G = p[i + 1] / 255.0 / a, R = p[i + 2] / 255.0 / a, l = 0.3 * R + 0.59 * G + 0.11 * B; R = l + (R - l) * sat; G = l + (G - l) * sat; B = l + (B - l) * sat;
                if (much > 0) { double k = l < 0.5 ? l * 2 : (l - 0.5) * 2; R += ((l < 0.5 ? tr * k : tr + (1 - tr) * k) - R) * much; G += ((l < 0.5 ? tg * k : tg + (1 - tg) * k) - G) * much; B += ((l < 0.5 ? tb * k : tb + (1 - tb) * k) - B) * much; }
                p[i] = Px(B * lum, a); p[i + 1] = Px(G * lum, a); p[i + 2] = Px(R * lum, a);
            }
            var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, p, w * 4); o.Freeze(); return o;
        }
        static byte Px(double v, double a) { return (byte)(Math.Max(0, Math.Min(1, v)) * a * 255 + 0.5); }
        public static IconLook Parse(string s) { var k = new IconLook(); if (string.IsNullOrEmpty(s)) return k; var p = s.Split(';'); Func<int, double, double> d = (i, v) => { double r; return i < p.Length && double.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r) ? r : v; }; k.Scale = d(0, 100); k.X = d(1, 0); k.Y = d(2, 0); k.Angle = d(3, 90); k.Round = d(4, 23); k.Shadow = d(5, 0) != 0; k.Bg = p.Length > 6 ? p[6] : ""; k.Bg2 = p.Length > 7 ? p[7] : ""; k.Tone = p.Length > 8 ? p[8] : ""; k.Much = d(9, 60); k.Sat = d(10, 100); k.Lum = d(11, 100); return k; }
        public override string ToString() { var s = string.Join(";", new object[] { Scale, X, Y, Angle, Round, Shadow ? 1 : 0, Bg, Bg2 }.Select(o => Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture))); if (Coloured) s += ";" + string.Join(";", new object[] { Tone, Much, Sat, Lum }.Select(o => Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture))); return s == "100;0;0;90;23;0;;" ? "" : s; }
        static Color C(string s, Color d) { try { return s == "" ? d : (Color)ColorConverter.ConvertFromString(s); } catch { return d; } }
        public ImageSource Apply(ImageSource src)
        {
            if (src == null || ToString() == "") return src; return Paint(ToString().StartsWith("100;0;0;90;23;0;;") ? src : Icons.Render(dc =>
            {
                var r = new Rect(20, 18, 216, 216); double rad = 216 * Round / 100; var box = new RectangleGeometry(r, rad, rad); var img = new Rect(128 - 128 * Scale / 100 + X * 1.28, 128 - 128 * Scale / 100 + Y * 1.28, 256 * Scale / 100, 256 * Scale / 100); bool own = Bg != "";
                if (Shadow) { if (own) for (int i = 6; i > 0; i--) { var q = r; q.Inflate(i, i); q.Offset(0, 5); dc.DrawRoundedRectangle(Look.Br(Color.FromArgb(14, 0, 0, 0)), null, q, rad + i, rad + i); } else for (int i = 1; i <= 5; i++) { var q = img; q.Offset(0, i * 1.6); dc.PushOpacityMask(new ImageBrush(src) { ViewportUnits = BrushMappingMode.Absolute, Viewport = q }); dc.DrawRectangle(Look.Br(Color.FromArgb(26, 0, 0, 0)), null, q); dc.Pop(); } }
                if (own) { var a = C(Bg, Colors.White); dc.DrawGeometry(Bg2 == "" ? (Brush)Look.Br(a) : new LinearGradientBrush(a, C(Bg2, a), Angle), null, box); }
                if (own || Round != 23) { dc.PushClip(box); dc.DrawImage(src, img); dc.Pop(); } else dc.DrawImage(src, img);
            }));
        }
    }
}
