// What makes DockFinder harder to misuse. Everything here only takes rights away from DockFinder itself.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

namespace DockFinder
{
    public static class Safer
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetDefaultDllDirectories(uint f);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessMitigationPolicy(int kind, ref uint flags, UIntPtr size); [DllImport("kernel32.dll")] static extern bool GetProcessMitigationPolicy(IntPtr p, int kind, out uint flags, UIntPtr size);
        const int Extensions = 6, Images = 10;

        /// The first thing that runs.
        public static void Lock()
        {
            try
            {
                SetDefaultDllDirectories(0x800); // libraries come from Windows' own folder: one that somebody puts beside DockFinder.exe is not taken
                uint on = 1; SetProcessMitigationPolicy(Extensions, ref on, new UIntPtr(4)); // no window hooks, input add-ons or start-up libraries of other programs inside DockFinder
                uint im = 1 | 2 | 4; SetProcessMitigationPolicy(Images, ref im, new UIntPtr(4)); // no libraries from the network or from files a browser has left in its low-rights folders
            }
            catch (EntryPointNotFoundException) { } // an older Windows
        }
        /// DockFinder is one file and brings no library along. A library beside it was put there by somebody else, and Windows loads one or two of those before any program can say no.
        public static string[] Strangers(string folder) { try { return Directory.GetFiles(folder, "*.dll").Concat(Directory.GetFiles(folder, "*.config").Where(f => Path.GetFileName(f).StartsWith("DockFinder", StringComparison.OrdinalIgnoreCase))).Select(Path.GetFileName).ToArray(); } catch (Exception) { return new string[0]; } }
        public static bool Locked(IntPtr process) { uint a, b; return GetProcessMitigationPolicy(process, Extensions, out a, new UIntPtr(4)) && GetProcessMitigationPolicy(process, Images, out b, new UIntPtr(4)) && (a & 1) == 1 && (b & 7) == 7; }
    }

    /// The only way DockFinder asks the internet for text: encrypted, with a time limit, and never more than expected.
    public static class Net
    {
        public static bool Fine(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.UserInfo == ""; }
        public static string Text(string url, int most = 2 << 20)
        {
            if (!Fine(url)) throw new WebException("not an encrypted address"); ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "DockFinder"; r.Timeout = r.ReadWriteTimeout = 20000; r.MaximumAutomaticRedirections = 4; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var a = r.GetResponse()) { if (!Fine(a.ResponseUri.AbsoluteUri)) throw new WebException("led to an address that is not encrypted"); using (var s = a.GetResponseStream()) return Read(s, most); }
        }
        /// Reads to the end, but gives up when there is more than anything useful would be.
        public static string Read(Stream s, int most) { using (var m = new MemoryStream()) { var b = new byte[16384]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { if (m.Length + n > most) throw new InvalidDataException("the answer is too long"); m.Write(b, 0, n); } return Encoding.UTF8.GetString(m.GetBuffer(), 0, (int)m.Length); } }
    }
}
