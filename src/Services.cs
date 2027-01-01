// System information and controls: battery, trash, sound, brightness, Wi-Fi, Bluetooth, media, weather.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;

namespace DockFinder
{
    public static class Sys
    {
        public static bool TrashFull;
        public static void CheckTrash() { var i = new N.RBINFO { cb = Marshal.SizeOf(typeof(N.RBINFO)) }; if (N.SHQueryRecycleBin(null, ref i) == 0) TrashFull = i.count > 0; }
        public static void EmptyTrash() { Ask.Confirm(Lang.T("Are you sure you want to empty the items in the trash?"), Lang.T("Yes"), () => { Task.Run(() => N.SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4)); Themes.Play("cleartrash"); }, Lang.T("No"), 0xE74D); }
        public static N.POWER Power { get { N.POWER p; N.GetSystemPowerStatus(out p); return p; } }
        public static bool HasBattery { get { var p = Power; return (p.flag & 128) == 0 && p.pct != 255; } }
        public static int BatteryPct { get { var p = Power; return p.pct == 255 ? 100 : p.pct; } }
        public static bool Plugged { get { return Power.ac == 1; } }
        /// "2:35" while on battery and Windows has an estimate.
        public static string BatteryLeft { get { var p = Power; return p.ac == 1 || p.life <= 0 ? null : p.life / 3600 + ":" + (p.life / 60 % 60).ToString("00"); } }
        public static string BatteryTime() { var p = Power; if (p.ac == 1 || p.life <= 0) return null; var t = TimeSpan.FromSeconds(p.life); return (t.TotalHours >= 1 ? (int)t.TotalHours + " " + Lang.T("hours") + " " : "") + t.Minutes + " " + Lang.T("minutes"); }
        public static readonly KeyValuePair<string, Guid>[] Plans = { new KeyValuePair<string, Guid>("Power saver", new Guid("a1841308-3541-4fab-bc81-f71556f20b4a")), new KeyValuePair<string, Guid>("Balanced", new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")), new KeyValuePair<string, Guid>("High performance", new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")) };
        public static Guid Plan { get { IntPtr p; if (N.PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return Guid.Empty; var g = (Guid)Marshal.PtrToStructure(p, typeof(Guid)); N.LocalFree(p); return g; } set { N.PowerSetActiveScheme(IntPtr.Zero, ref value); } }
        static bool? wasAc; static int warned = 100;
        public static void PowerTick()
        {
            if (!HasBattery) return; var ac = Plugged; if (Cfg.B("Powerset.enabled") && wasAc != ac) { var want = Cfg.S(ac ? "Powerset.AcOnLine" : "Powerset.battery", "Balanced"); var p = Plans.FirstOrDefault(x => x.Key == want); if (p.Key != null && wasAc != null) Plan = p.Value; } wasAc = ac;
            int b = BatteryPct; if (ac) warned = 100; else if (b <= 10 && warned > 10) { warned = 10; Osd.Note(0xE850, Lang.T("Battery percentage low, please connect a power supply.")); }
        }
        public static void Run(string f, string a) { Process.Start(new ProcessStartInfo(f, a) { CreateNoWindow = true, UseShellExecute = false }); }

        // ---- network adapters: the list costs time, so it is made anew only when Windows says that something changed
        static List<NetworkInterface> nets; static DateTime netsAt; static volatile bool netsNew = true; static bool netsTold; static readonly object netGate = new object(); static bool wifiUp, online;
        static List<NetworkInterface> Nets()
        {
            lock (netGate)
            {
                if (!netsTold) { netsTold = true; Log.Try("network events", () => { NetworkChange.NetworkAddressChanged += (s, e) => netsNew = true; NetworkChange.NetworkAvailabilityChanged += (s, e) => netsNew = true; }); }
                if (nets != null && !netsNew && (DateTime.Now - netsAt).TotalSeconds < 60) return nets; netsNew = false; netsAt = DateTime.Now; var l = new List<NetworkInterface>();
                try { var all = NetworkInterface.GetAllNetworkInterfaces(); wifiUp = all.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && n.OperationalStatus == OperationalStatus.Up); online = NetworkInterface.GetIsNetworkAvailable(); foreach (var n in all) if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Count > 0) l.Add(n); } catch { } return nets = l;
            }
        }
        public static bool WifiUp { get { if (nets == null) Nets(); return wifiUp; } }
        public static bool Online { get { if (nets == null) Nets(); return online; } }

        // ---- live statistics
        static long li, lk, lu; static DateTime lt; static readonly Dictionary<string, long[]> cards = new Dictionary<string, long[]>(); public static double[] PastDown = new double[0], PastUp = new double[0]; static double[] Push(double[] a, double v) { return a.Skip(Math.Max(0, a.Length - 89)).Concat(new[] { v }).ToArray(); } public static double Cpu, Mem, MemUsed, MemTotal, Down, Up, DiskPct, Temp; static PerformanceCounter disk, temp; static bool tried;
        static int round; /// set while a panel shows the disk
        public static DateTime DiskSeen;
        public static void Sample(bool wantDisk, bool wantTemp)
        {
            long i, k, u; if (N.GetSystemTimes(out i, out k, out u)) { double t = (k - lk) + (u - lu); if (lk != 0 && t > 0) Cpu = Math.Max(0, 100 * (1 - (i - li) / t)); li = i; lk = k; lu = u; }
            var m = new N.MEM { cb = 64 }; if (N.GlobalMemoryStatusEx(ref m)) { Mem = m.load; MemTotal = m.total / 1073741824.0; MemUsed = (m.total - m.avail) / 1073741824.0; }
            // every adapter is compared with itself, so one that has just been connected does not look like a burst
            var now = DateTime.Now; double dt = (now - lt).TotalSeconds; if (dt >= 0.5) { if (Cfg.B("debug.demo")) { double q = now.TimeOfDay.TotalSeconds; Down = 1048576 * Math.Max(0.1, 6 + 5 * Math.Sin(q / 3) + 2 * Math.Sin(q)); Up = 1048576 * Math.Max(0.05, 0.9 + 0.7 * Math.Sin(q / 4 + 1)); } else try { long r = 0, s = 0; foreach (var n in Nets()) { var st = n.GetIPStatistics(); long[] was; if (cards.TryGetValue(n.Id, out was) && dt < 10) { r += Math.Max(0, st.BytesReceived - was[0]); s += Math.Max(0, st.BytesSent - was[1]); } cards[n.Id] = new[] { st.BytesReceived, st.BytesSent }; } Down = r / dt; Up = s / dt; } catch { } lt = now; PastDown = Push(PastDown, Down); PastUp = Push(PastUp, Up); }
            // the counters of Windows are slow to ask: the disk only while someone looks at it, the temperature every fourth second
            if ((round++ & 3) != 0 && Temp > 0) wantTemp = false; if ((wantDisk || wantTemp) && !tried) { tried = true; try { disk = new PerformanceCounter("PhysicalDisk", "% Disk Time", "_Total"); } catch { } try { var c = new PerformanceCounterCategory("Thermal Zone Information"); var n = c.GetInstanceNames().FirstOrDefault(); if (n != null) temp = new PerformanceCounter("Thermal Zone Information", "Temperature", n); } catch { } }
            try { if (disk != null && wantDisk) DiskPct = Math.Min(100, disk.NextValue()); } catch { } try { if (temp != null && wantTemp) Temp = temp.NextValue() - 273.15; } catch { }
        }
        public static string Rate(double b) { return b > 1048576 ? (b / 1048576).ToString("0.0") + " MB/s" : (b / 1024).ToString("0") + " KB/s"; }
    }

    // ------------------------------------------------------------------ sound
    public static class Audio
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnum { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IColl c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDev d); [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDev d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IColl { int GetCount(out int n); int Item(int i, out IDev d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDev { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); int OpenPropertyStore(int a, out IProps p); int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); int GetState(out int s); }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProps { int GetCount(out int c); int GetAt(int i, out N.PROPKEY k); int GetValue(ref N.PROPKEY k, out N.PROPVARIANT v); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVol { int a(IntPtr p); int b(IntPtr p); int c(out int n); int d(float f, IntPtr g); int SetMasterVolumeLevelScalar(float f, IntPtr g); int e(out float f); int GetMasterVolumeLevelScalar(out float f); int h(uint n, float f, IntPtr g); int i(uint n, float f, IntPtr g); int j(uint n, out float f); int k(uint n, out float f); int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr g); int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyClient { }
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy { int a(); int b(); int c(); int d(); int e(); int f(); int g(); int h(); int i(); int j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }
        public class Dev { public string Id, Name; public bool Default; }

        static IVol Vol(int flow) { IDev d; if (((IEnum)new Enumerator()).GetDefaultAudioEndpoint(flow, 1, out d) != 0) return null; var g = typeof(IVol).GUID; object o; return d.Activate(ref g, 23, IntPtr.Zero, out o) == 0 ? (IVol)o : null; }
        /// flow 0 = output, 1 = microphone. -1 when there is no device.
        public static double Get(int flow = 0) { try { var v = Vol(flow); if (v == null) return -1; float f; v.GetMasterVolumeLevelScalar(out f); return f * 100; } catch { return -1; } }
        public static bool Muted(int flow = 0) { try { var v = Vol(flow); bool m = false; if (v != null) v.GetMute(out m); return m; } catch { return false; } }
        public static void Set(double pct, int flow = 0, bool wake = true) { try { var v = Vol(flow); if (v == null) return; v.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, pct / 100)), IntPtr.Zero); if (pct > 0 && wake) v.SetMute(false, IntPtr.Zero); } catch (Exception e) { Log.Write("volume", e); } }
        public static void Mute(bool m, int flow = 0) { try { var v = Vol(flow); if (v != null) v.SetMute(m, IntPtr.Zero); } catch { } }
        public static List<Dev> Devices(int flow)
        {
            var l = new List<Dev>(); try { var en = (IEnum)new Enumerator(); IColl c; IDev d; string def = null; if (en.GetDefaultAudioEndpoint(flow, 1, out d) == 0) d.GetId(out def); if (en.EnumAudioEndpoints(flow, 1, out c) != 0) return l; int n; c.GetCount(out n); for (int i = 0; i < n; i++) { c.Item(i, out d); string id; d.GetId(out id); IProps p; d.OpenPropertyStore(0, out p); var k = new N.PROPKEY { g = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), id = 14 }; N.PROPVARIANT v; p.GetValue(ref k, out v); l.Add(new Dev { Id = id, Name = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : id, Default = id == def }); } } catch (Exception e) { Log.Write("audio devices", e); }
            return l;
        }
        public static void SetDefault(string id) { try { var p = (IPolicy)new PolicyClient(); for (int r = 0; r < 3; r++) p.SetDefaultEndpoint(id, r); } catch (Exception e) { Log.Write("audio default", e); } }
        /// What the bar shows: read in the background every other second, because a sound device that is slow to answer must not hold up the bar.
        public static double Out = -1, Mic = -1; public static bool OutOff, MicOff; static int asking; static bool known;
        public static async Task Look2(bool fresh = false)
        {
            for (int i = 0; fresh && i < 20 && System.Threading.Volatile.Read(ref asking) == 1; i++) await Task.Delay(25); // what was asked before the change does not count
            await Look3();
        }
        static Task Look3()
        {
            if (System.Threading.Interlocked.Exchange(ref asking, 1) == 1) return Task.FromResult(0); return Task.Run(() => { try { double a = Get(0), b = Get(1); bool c = a >= 0 && Muted(0), d = b >= 0 && Muted(1); Out = a; Mic = b; OutOff = c; MicOff = d; known = true; } finally { System.Threading.Volatile.Write(ref asking, 0); } });
        }
        public static void First() { if (!known) Look3().Wait(400); }
        public static int Glyph(double v, bool m) { return m || v <= 0 ? 0xE74F : v < 34 ? 0xE993 : v < 67 ? 0xE994 : 0xE995; }
    }

    // ------------------------------------------------------------------ brightness
    public static class Bright
    {
        /// Built-in panel by WMI, external monitors by DDC/CI. -1 when unsupported.
        public static int Get() { try { using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE")) foreach (ManagementObject o in s.Get()) return Convert.ToInt32(o["CurrentBrightness"]); } catch { } return -1; }
        static DateTime lastSet; static int want = -1; static bool busy;
        public static void Set(int v) { want = Math.Max(1, Math.Min(100, v)); if (busy) return; busy = true; Task.Run(() => { try { while (want >= 0) { int x = want; want = -1; using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE")) foreach (ManagementObject o in s.Get()) o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)x }); } } catch (Exception e) { Log.Write("brightness", e); want = -1; } finally { busy = false; } int late = want; if (late >= 0) Set(late); /* moved again just while the last value was on its way */ }); }
        public class Ext { public Mon Mon; public string Name; public int Cur; }
        static T With<T>(Mon m, Func<IntPtr, T> f, T def) { uint n; if (!N.GetNumberOfPhysicalMonitorsFromHMONITOR(m.Handle, out n) || n == 0) return def; var a = new N.PHYSMON[n]; if (!N.GetPhysicalMonitorsFromHMONITOR(m.Handle, n, a)) return def; try { return f(a[0].h); } finally { N.DestroyPhysicalMonitors(n, a); } }
        public static List<Ext> External() { var l = new List<Ext>(); foreach (var m in Mon.All()) { int c = With(m, h => { uint a, b, x; return N.GetMonitorBrightness(h, out a, out b, out x) && x > 0 ? (int)(b * 100 / x) : -1; }, -1); if (c >= 0) l.Add(new Ext { Mon = m, Name = m.Name.TrimStart('\\', '.'), Cur = c }); } return l; }
        public static void SetExternal(Mon m, int v) { Task.Run(() => With(m, h => N.SetMonitorBrightness(h, (uint)Math.Max(1, v)), false)); }
    }

    // ------------------------------------------------------------------ Wi-Fi
    public static class Wifi
    {
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint v, IntPtr r, out uint n, out IntPtr h);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr p);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, ref Guid g, uint f, IntPtr r, out IntPtr p);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, ref Guid g, IntPtr s, IntPtr d, IntPtr r);
        [DllImport("wlanapi.dll")] static extern int WlanDisconnect(IntPtr h, ref Guid g, IntPtr r);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(IntPtr h, ref Guid g, uint f, string xml, string sec, bool over, IntPtr r, out uint why);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr h, ref Guid g, ref CONN c, IntPtr r);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct IFINFO { public Guid id; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string desc; public int state; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NET { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string profile; public uint ssidLen; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] ssid; public int bss; public uint bssids; public int connectable; public uint why; public uint nphy; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] phy; public int more; public uint quality; public int secure; public int auth; public int cipher; public uint flags; public uint res; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct CONN { public int mode; [MarshalAs(UnmanagedType.LPWStr)] public string profile; public IntPtr ssid, bssid; public int bss; public uint flags; }
        public class Net { public string Name, Profile; public int Signal; public bool Secure, On; public int Auth; }
        static IntPtr h; static Guid? iface; static bool tried; public static bool Denied;
        static readonly object gate = new object(); static bool Init() { lock (gate) return Init2(); }
        static bool Init2() { if (iface.HasValue) return true; if (tried && h == IntPtr.Zero) return false; tried = true; uint n; if (h == IntPtr.Zero && WlanOpenHandle(2, IntPtr.Zero, out n, out h) != 0) { h = IntPtr.Zero; return false; } IntPtr p; if (WlanEnumInterfaces(h, IntPtr.Zero, out p) != 0) return false; if (Marshal.ReadInt32(p) > 0) iface = ((IFINFO)Marshal.PtrToStructure(p + 8, typeof(IFINFO))).id; WlanFreeMemory(p); return iface.HasValue; }
        public static bool Available { get { try { return Init(); } catch { return false; } } }
        public static void Scan() { if (!Available) return; var g = iface.Value; WlanScan(h, ref g, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); }
        public static List<Net> List()
        {
            var l = new List<Net>(); if (!Available) return l; var g = iface.Value; IntPtr p; int rc = WlanGetAvailableNetworkList(h, ref g, 0, IntPtr.Zero, out p); Denied = rc == 5; if (rc != 0) return l; int n = Marshal.ReadInt32(p), sz = Marshal.SizeOf(typeof(NET));
            for (int i = 0; i < n; i++) { var w = (NET)Marshal.PtrToStructure(p + 8 + i * sz, typeof(NET)); var name = Encoding.UTF8.GetString(w.ssid, 0, (int)Math.Min(32, w.ssidLen)); if (name == "") continue; var o = l.FirstOrDefault(x => x.Name == name); if (o == null) { o = new Net { Name = name }; l.Add(o); } if ((w.flags & 2) != 0 && !string.IsNullOrEmpty(w.profile)) o.Profile = w.profile; o.On |= (w.flags & 1) != 0; o.Signal = Math.Max(o.Signal, (int)w.quality); o.Secure = w.secure != 0; o.Auth = w.auth; }
            WlanFreeMemory(p); return l.OrderByDescending(x => x.On).ThenByDescending(x => x.Profile != null).ThenByDescending(x => x.Signal).ToList();
        }
        static string X(string s) { return System.Security.SecurityElement.Escape(s); }
        public static bool Connect(Net w, string pass)
        {
            var g = iface.Value; if (w.Profile == null)
            {
                string sec = !w.Secure ? "<authEncryption><authentication>open</authentication><encryption>none</encryption><useOneX>false</useOneX></authEncryption>" : "<authEncryption><authentication>" + (w.Auth == 9 ? "WPA3SAE" : "WPA2PSK") + "</authentication><encryption>AES</encryption><useOneX>false</useOneX></authEncryption><sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>" + X(pass) + "</keyMaterial></sharedKey>";
                var xml = "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>" + X(w.Name) + "</name><SSIDConfig><SSID><name>" + X(w.Name) + "</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security>" + sec + "</security></MSM></WLANProfile>"; uint why; if (WlanSetProfile(h, ref g, 0, xml, null, true, IntPtr.Zero, out why) != 0) return false; w.Profile = w.Name;
            }
            var c = new CONN { mode = 0, profile = w.Profile, bss = 1 }; return WlanConnect(h, ref g, ref c, IntPtr.Zero) == 0;
        }
        public static void Disconnect() { var g = iface.Value; WlanDisconnect(h, ref g, IntPtr.Zero); }
        public static bool Online { get { return Sys.Online; } }
        public static bool WifiUp { get { return Sys.WifiUp; } }
    }

    // ------------------------------------------------------------------ radios and Bluetooth (Windows Runtime)
    public static class Radios
    {
        static async Task<Windows.Devices.Radios.Radio> Find(Windows.Devices.Radios.RadioKind k) { return (await Windows.Devices.Radios.Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == k); }
        public static bool BtOn, WifiOn = true, HasBt;
        public static async Task Refresh() { try { var b = await Find(Windows.Devices.Radios.RadioKind.Bluetooth); HasBt = b != null; BtOn = b != null && b.State == Windows.Devices.Radios.RadioState.On; var w = await Find(Windows.Devices.Radios.RadioKind.WiFi); WifiOn = w != null && w.State == Windows.Devices.Radios.RadioState.On; } catch (Exception e) { Log.Write("radios", e); } }
        public static async Task<bool> Set(bool bt, bool on) { try { await Windows.Devices.Radios.Radio.RequestAccessAsync(); var r = await Find(bt ? Windows.Devices.Radios.RadioKind.Bluetooth : Windows.Devices.Radios.RadioKind.WiFi); if (r == null) return false; var s = await r.SetStateAsync(on ? Windows.Devices.Radios.RadioState.On : Windows.Devices.Radios.RadioState.Off); await Refresh(); return s == Windows.Devices.Radios.RadioAccessStatus.Allowed; } catch (Exception e) { Log.Write("radio set", e); return false; } }
        public class BtDev { public string Name; public bool On; public int Battery = -1; }
        public static List<BtDev> Devices = new List<BtDev>();
        public static async Task LoadDevices()
        {
            try
            {
                var l = new List<BtDev>(); foreach (var sel in new[] { Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true), Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
                    foreach (var d in await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(sel, new[] { "System.Devices.Aep.IsConnected" })) { object c; d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out c); bool on = c is bool && (bool)c; var o = l.FirstOrDefault(x => x.Name == d.Name); if (o == null) l.Add(new BtDev { Name = d.Name, On = on }); else o.On |= on; }
                if (l.Any(x => x.On)) { const string k = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"; foreach (var d in await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync("System.Devices.DeviceInstanceId:~<\"BTH\"", new[] { k }, Windows.Devices.Enumeration.DeviceInformationKind.Device)) { object v; if (!d.Properties.TryGetValue(k, out v) || v == null) continue; var o = l.FirstOrDefault(x => x.On && d.Name.StartsWith(x.Name, StringComparison.OrdinalIgnoreCase)); if (o != null) o.Battery = Convert.ToInt32(v); } }
                Devices = l.OrderByDescending(x => x.On).ThenBy(x => x.Name).ToList();
            }
            catch (Exception e) { Log.Write("bluetooth", e); }
        }
    }

    // ------------------------------------------------------------------ now playing
    public static class Media
    {
        static GlobalSystemMediaTransportControlsSessionManager mgr; public static string Title = "", Artist = ""; public static bool Playing, Any; static double pos, rate = 1; static DateTimeOffset posAt; public static double Length;
        /// Seconds into the song. Players report their place only now and then, so the time since is added.
        public static double At { get { return Playing ? pos + (DateTimeOffset.Now - posAt).TotalSeconds * rate : pos; } }
        public static GlobalSystemMediaTransportControlsSessionManager Manager { get { return mgr; } } public static ImageSource Cover; public static event Action Changed; static string lastKey; static Dispatcher ui;
        public static async void Start() { ui = Dispatcher.CurrentDispatcher; try { mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); await Poll(); } catch (Exception e) { Log.Write("media", e); } }
        public static async Task Poll()
        {
            if (mgr == null) return; try
            {
                var s = mgr.GetCurrentSession(); string key; if (s == null) { Any = Playing = false; Title = Artist = ""; Cover = null; key = ""; }
                else
                {
                    Any = true; Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; var p = await s.TryGetMediaPropertiesAsync(); Title = p.Title ?? ""; Artist = p.Artist ?? ""; key = Title + "|" + Artist + "|" + Playing; var tl = s.GetTimelineProperties(); if (tl != null) { pos = tl.Position.TotalSeconds; posAt = tl.LastUpdatedTime; Length = (tl.EndTime - tl.StartTime).TotalSeconds; } var pr = s.GetPlaybackInfo().PlaybackRate; rate = pr.HasValue && pr.Value > 0 ? pr.Value : 1;
                    if (key != lastKey) { Cover = null; if (p.Thumbnail != null) using (var st = await p.Thumbnail.OpenReadAsync()) using (var ms = new MemoryStream()) { await st.AsStreamForRead().CopyToAsync(ms); ms.Position = 0; try { var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.StreamSource = ms; b.EndInit(); b.Freeze(); Cover = b; } catch { } } }
                }
                if (key != lastKey) { lastKey = key; if (Changed != null) Changed(); }
            }
            catch (Exception) { /* a player can vanish between two calls */ }
        }
        public static async void Do(string what) { try { var s = mgr == null ? null : mgr.GetCurrentSession(); if (s == null) return; if (what == "play") await s.TryTogglePlayPauseAsync(); if (what == "next") await s.TrySkipNextAsync(); if (what == "prev") await s.TrySkipPreviousAsync(); await Task.Delay(250); await Poll(); } catch { } }
    }

    // ------------------------------------------------------------------ weather (open-meteo.com; only after a city is entered)
    public static class Weather
    {
        public static double Now = double.NaN; public static int Code = -1; public static bool Night; public static event Action Changed; public static ImageSource Icon = Art.Get("weather");
        public class Day { public DateTime Date; public int Code; public double Lo, Hi; }
        public static List<Day> Days = new List<Day>(); static DateTime last;
        public static string City { get { return Cfg.S("weather.city"); } }
        static bool F { get { return Cfg.B("weather.fahrenheit"); } }
        public static string Deg(double c) { return Math.Round(F ? c * 9 / 5 + 32 : c) + "°"; }
        public static string Text { get { return City == "" ? Lang.T("Weather") : double.IsNaN(Now) ? City : City + "  " + Deg(Now) + "  " + Lang.T(Describe(Code)); } }
        public static string Describe(int c) { return c == 0 ? "Sunny" : c <= 2 ? "Slightly cloudy" : c == 3 ? "Cloudy" : c <= 48 ? "Foggy" : c <= 57 ? "Light rain" : c <= 67 ? "Rainy" : c <= 77 ? "Snowy" : c <= 82 ? "Rain showers" : c <= 86 ? "Snow showers" : "Thunderstorm"; }
        public static string KindOf(int c, bool night) { return c == 0 ? night ? "moon" : "sun" : c <= 2 ? "partly" : c == 3 ? "cloud" : c <= 48 ? "fog" : c <= 67 ? "rain" : c <= 77 ? "snow" : c <= 82 ? "rain" : c <= 86 ? "snow" : "storm"; }
        static dynamic Json(string url) { return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Net.Text(url)); }
        static string I(double d) { return d.ToString(CultureInfo.InvariantCulture); }
        public static async Task<string> SetCity(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) { Cfg.Set("weather.city", ""); Now = double.NaN; Icon = Art.Get("weather"); Fire(); return null; }
            try { var r = await Task.Run(() => { dynamic j = Json("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(name)); if (!((IDictionary<string, object>)j).ContainsKey("results")) return null; dynamic x = j["results"][0]; return new object[] { (string)x["name"], Convert.ToDouble(x["latitude"]), Convert.ToDouble(x["longitude"]) }; }); if (r == null) return Lang.T("City not found"); Cfg.Set("weather.lat", r[1]); Cfg.Set("weather.lon", r[2]); Cfg.Set("weather.city", r[0]); last = DateTime.MinValue; await Update(); return null; }
            catch (Exception e) { Log.Write("city", e); return Lang.T("Connection failed, please check your connection."); }
        }
        public static async Task Update()
        {
            if (City == "" || (DateTime.Now - last).TotalMinutes < 30) return; last = DateTime.Now; try
            {
                var u = "https://api.open-meteo.com/v1/forecast?latitude=" + I(Math.Round(Cfg.D("weather.lat"), 2)) + "&longitude=" + I(Math.Round(Cfg.D("weather.lon"), 2)) + "&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=6"; dynamic j = await Task.Run(() => Json(u)); var c = j["current"]; Now = Convert.ToDouble(c["temperature_2m"]); Code = Convert.ToInt32(c["weather_code"]); Night = Convert.ToInt32(c["is_day"]) == 0; var d = j["daily"]; var l = new List<Day>(); for (int i = 0; i < d["time"].Length; i++) l.Add(new Day { Date = DateTime.Parse((string)d["time"][i], CultureInfo.InvariantCulture), Code = Convert.ToInt32(d["weather_code"][i]), Hi = Convert.ToDouble(d["temperature_2m_max"][i]), Lo = Convert.ToDouble(d["temperature_2m_min"][i]) }); Days = l; Icon = Icons.Render(dc => { Art.Weather(dc, KindOf(Code, Night)); }); Fire();
            }
            catch (Exception e) { Log.Write("weather", e); last = DateTime.Now.AddMinutes(-25); }
        }
        static void Fire() { if (Changed != null) Changed(); }
        public static void Open(int x, int y, double ax, double ay, string key)
        {
            Popup.CloseAll(); var p = new Popup { Key = key, Focusing = true }; Action fill = null; fill = () =>
            {
                var c = new System.Windows.Controls.StackPanel { Margin = new Thickness(16), Width = 260 }; if (City != "") { c.Children.Add(UI.Split(UI.Col(UI.Text(City, 16, null, FontWeights.SemiBold), UI.Text(Lang.T(Describe(Code)), 12, Look.Fg2B)), UI.Text(double.IsNaN(Now) ? "–" : Deg(Now), 38, null, FontWeights.Light))); c.Children.Add(UI.Line()); foreach (var d in Days) c.Children.Add(UI.Split(UI.Row(new System.Windows.Controls.Image { Source = Icons.Render(dc => Art.Weather(dc, KindOf(d.Code, false)), 64), Width = 26 }, UI.Text(d.Date.ToString("dddd", Art.Culture), 13).M(8)), UI.Text(Deg(d.Lo) + "  –  " + Deg(d.Hi), 13)).M(0, 3, 0, 3)); c.Children.Add(UI.Line()); }
                var msg = UI.Text("", 12, Look.Fg2B); string city = City; Action go = async () => { msg.Text = "…"; var e = await SetCity(city); if (e == null) fill(); else msg.Text = e; }; var inp = UI.Input(City, s => city = s, 180, Lang.T("Search city name")); inp.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) go(); }; c.Children.Add(UI.Row(inp, UI.Button(Lang.T("OK"), go, true)).M(0, 4)); c.Children.Add(msg); c.Children.Add(UI.Text(Lang.T("Weather data: open-meteo.com"), 10, Look.Fg2B).M(0, 4)); p.Content = c;
            }; fill(); p.ShowAt(x, y, ax, ay);
        }
    }
}
