// Win32 / DWM / Shell declarations. Only documented system DLLs are called, except
// SetWindowCompositionAttribute (user32, used for the blur behind panels).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace DockFinder
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int L, T, R, B;
        public RECT(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; }
        public int W { get { return R - L; } }
        public int H { get { return B - T; } }
        public bool Contains(POINT p) { return p.X >= L && p.X < R && p.Y >= T && p.Y < B; }
        public bool Intersects(RECT o) { return L < o.R && o.L < R && T < o.B && o.T < B; }
    }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; public SIZE(int w, int h) { W = w; H = h; } }

    public static class N
    {
        // ---- windows
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] public static extern IntPtr GetClassLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr res);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool RegisterShellHookWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CopyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint a, uint p, ref ANIMATIONINFO v, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")] public static extern bool SystemParametersInfoStr(uint a, uint p, StringBuilder v, uint f);
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
        [DllImport("user32.dll")] public static extern IntPtr GetMenu(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetSubMenu(IntPtr m, int i);
        [DllImport("user32.dll")] public static extern int GetMenuItemCount(IntPtr m);
        [DllImport("user32.dll")] public static extern uint GetMenuItemID(IntPtr m, int i);
        [DllImport("user32.dll")] public static extern uint GetMenuState(IntPtr m, uint i, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetMenuString(IntPtr m, uint i, StringBuilder s, int n, uint f);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint tid);
        [DllImport("user32.dll")] public static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowEx(uint ex, string c, string t, uint s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string s);
        [DllImport("user32.dll")] public static extern bool SetProcessDefaultLayout(uint l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASS { public uint style; public WndProc proc; public int a, b; public IntPtr inst, icon, cursor, bg; public string menu, name; }
        [StructLayout(LayoutKind.Sequential)] public struct ANIMATIONINFO { public uint cb; public int min; }
        [StructLayout(LayoutKind.Sequential)] public struct WINDOWPLACEMENT { public int len, flags, show; public POINT min, max; public RECT normal; }

        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOPMOST = 8;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOW = 0x40, SWP_HIDE = 0x80, SWP_NOOWNERZ = 0x200, SWP_NOSENDCHANGING = 0x400, SWP_ASYNC = 0x4000;
        public static readonly IntPtr TOPMOST = new IntPtr(-1), NOTOPMOST = new IntPtr(-2), BOTTOM = new IntPtr(1);
        public const uint EV_FOREGROUND = 3, EV_MINSTART = 0x16, EV_MINEND = 0x17, EV_DESTROY = 0x8001, EV_SHOW = 0x8002, EV_HIDE = 0x8003, EV_LOCATION = 0x800B, EV_NAME = 0x800C, EV_CLOAK = 0x8017, EV_UNCLOAK = 0x8018;

        public static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
        public static uint Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
        public static void AddEx(IntPtr h, long add, long remove = 0)
        {
            long v = GetWindowLongPtr(h, GWL_EXSTYLE).ToInt64();
            SetWindowLongPtr(h, GWL_EXSTYLE, new IntPtr((v | add) & ~remove));
        }
        public static POINT Cursor() { POINT p; GetCursorPos(out p); return p; }
        public static void Keys(params byte[] vk)
        {
            foreach (var k in vk) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = vk.Length - 1; i >= 0; i--) keybd_event(vk[i], 0, 2, UIntPtr.Zero);
        }

        // ---- monitors
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MONITORINFOEX { public int cb; public RECT mon, work; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dev; }
        public delegate bool MonProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr r, MonProc p, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX i);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);

        // ---- gdi
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int n, ref DIBSECTION d);
        [StructLayout(LayoutKind.Sequential)]
        public struct DIBSECTION
        {
            public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits;
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biX, biY; public uint biUsed, biImp;
            public uint m0, m1, m2; public IntPtr section; public uint offset;
        }

        // ---- dwm
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] public static extern int DwmGetRect(IntPtr h, int a, out RECT v, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dst, IntPtr src, out IntPtr id);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr id, out SIZE s);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMBPROPS p);
        [DllImport("dwmapi.dll")] public static extern int DwmEnableBlurBehindWindow(IntPtr h, ref BLURBEHIND b);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential)] public struct THUMBPROPS { public uint flags; public RECT dst, src; public byte opacity; public int visible, clientOnly; }
        [StructLayout(LayoutKind.Sequential)] public struct BLURBEHIND { public uint flags; public int enable; public IntPtr rgn; public int max; }
        [StructLayout(LayoutKind.Sequential)] public struct ACCENT { public int state, flags; public uint color; public int anim; }
        [StructLayout(LayoutKind.Sequential)] public struct COMPATTR { public int attr; public IntPtr data; public int size; }
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref COMPATTR a);

        /// Blur behind a window. argb is the tint; alpha 0 removes the effect.
        public static void Acrylic(IntPtr h, byte a, byte r, byte g, byte b, bool on = true, int state = 4)
        {
            var ac = new ACCENT { state = on ? state : 0, flags = state == 2 ? 2 : 0, color = (uint)((Math.Max((byte)1, a) << 24) | (b << 16) | (g << 8) | r) };
            IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf(ac));
            try
            {
                Marshal.StructureToPtr(ac, p, false);
                var d = new COMPATTR { attr = 19, data = p, size = Marshal.SizeOf(ac) };
                SetWindowCompositionAttribute(h, ref d);
            }
            finally { Marshal.FreeHGlobal(p); }
        }
        public static void Corner(IntPtr h, int pref) { DwmSetWindowAttribute(h, 33, ref pref, 4); }
        public static bool Cloaked(IntPtr h) { int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; }
        public static RECT Frame(IntPtr h) { RECT r; if (DwmGetRect(h, 9, out r, 16) != 0 || r.W <= 0) GetWindowRect(h, out r); return r; }
        /// Per-pixel transparent, non-layered window (needed as a DWM thumbnail target).
        public static void ClearGlass(IntPtr h)
        {
            var rgn = CreateRectRgn(0, 0, -1, -1);
            var b = new BLURBEHIND { flags = 3, enable = 1, rgn = rgn };
            DwmEnableBlurBehindWindow(h, ref b); DeleteObject(rgn);
        }

        // ---- shell
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int cb; public IntPtr hwnd; public uint msg, edge; public RECT rc; public IntPtr l; }
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr h, string r, uint f);
        [StructLayout(LayoutKind.Sequential, Pack = 8)] public struct RBINFO { public int cb; public long size, count; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBin(string r, ref RBINFO i);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FILEOP { public IntPtr h; public uint func; [MarshalAs(UnmanagedType.LPWStr)] public string from, to; public ushort flags; public int aborted; public IntPtr map; [MarshalAs(UnmanagedType.LPWStr)] public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHFileOperation(ref FILEOP f);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string p, IntPtr b, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT p);
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE s, int flags, out IntPtr hbm); }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { int GetCount(out uint c); int GetAt(uint i, out PROPKEY k); [PreserveSig] int GetValue(ref PROPKEY k, out PROPVARIANT v); int SetValue(ref PROPKEY k, ref PROPVARIANT v); int Commit(); }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PROPKEY { public Guid g; public uint id; }
        [StructLayout(LayoutKind.Sequential)] public struct PROPVARIANT { public ushort vt, a, b, c; public IntPtr p, p2; }
        [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAppActivation { int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string args, int opt, out uint pid); }
        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] public class AppActivation { }

        public static string WindowAumid(IntPtr h)
        {
            try
            {
                var iid = typeof(IPropertyStore).GUID; object o;
                if (SHGetPropertyStoreForWindow(h, ref iid, out o) != 0 || o == null) return null;
                var ps = (IPropertyStore)o;
                var k = new PROPKEY { g = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), id = 5 };
                PROPVARIANT v; string s = null;
                if (ps.GetValue(ref k, out v) == 0) { if (v.vt == 31) s = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
                Marshal.ReleaseComObject(ps);
                return s;
            }
            catch { return null; }
        }

        // ---- processes
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint f, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
        public static string ProcessPath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(h); }
        }
        public static string ProcessAumid(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(512); int n = 512; return GetApplicationUserModelId(h, ref n, s) == 0 ? s.ToString() : null; }
            finally { CloseHandle(h); }
        }

        // ---- system state
        [StructLayout(LayoutKind.Sequential)] public struct POWER { public byte ac, flag, pct, saver; public int life, full; }
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out POWER p);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)] public struct MEM { public uint cb, load; public ulong total, avail, tp, ap, tv, av, ae; }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEM m);
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hib, bool force, bool nowake);
        [DllImport("powrprof.dll")] public static extern uint PowerGetActiveScheme(IntPtr k, out IntPtr g);
        [DllImport("powrprof.dll")] public static extern uint PowerSetActiveScheme(IntPtr k, ref Guid g);
        [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr h);

        // ---- physical monitors (external display brightness)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct PHYSMON { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
        [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
        [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out] PHYSMON[] a);
        [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitors(uint n, PHYSMON[] a);
        [DllImport("dxva2.dll")] public static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
        [DllImport("dxva2.dll")] public static extern bool SetMonitorBrightness(IntPtr h, uint v);
    }

    public class Mon
    {
        public IntPtr Handle; public RECT Bounds, Work; public string Name; public bool Primary; public double Scale;
        public static List<Mon> All()
        {
            var l = new List<Mon>();
            N.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, d, r, p) => { l.Add(From(m)); return true; }, IntPtr.Zero);
            l.Sort((a, b) => a.Primary != b.Primary ? (a.Primary ? -1 : 1) : a.Bounds.L.CompareTo(b.Bounds.L));
            return l;
        }
        public static Mon From(IntPtr m)
        {
            var i = new N.MONITORINFOEX { cb = Marshal.SizeOf(typeof(N.MONITORINFOEX)) }; N.GetMonitorInfo(m, ref i);
            uint x, y; if (N.GetDpiForMonitor(m, 0, out x, out y) != 0) x = 96;
            return new Mon { Handle = m, Bounds = i.mon, Work = i.work, Name = i.dev, Primary = (i.flags & 1) != 0, Scale = x / 96.0 };
        }
        public static Mon OfWindow(IntPtr h) { return From(N.MonitorFromWindow(h, 2)); }
        public static Mon OfPoint(POINT p) { return From(N.MonitorFromPoint(p, 2)); }
        /// index 1 = primary, as in config "multiscreen"
        public static Mon At(int index) { var a = All(); return a[Math.Max(0, Math.Min(a.Count - 1, index - 1))]; }
    }
}
