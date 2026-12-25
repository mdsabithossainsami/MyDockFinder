// Settings (plain .ini files beside the exe, in data\) and translations.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Threading;

namespace DockFinder
{
    public class Ini
    {
        public class Section { public string Name; public List<KeyValuePair<string, string>> Items = new List<KeyValuePair<string, string>>(); }
        public List<Section> Sections = new List<Section>();

        public static Ini Load(string file)
        {
            var ini = new Ini(); if (!File.Exists(file)) return ini;
            Section cur = null;
            foreach (var raw in ReadText(file).Split('\n'))
            {
                var s = raw.Trim(); if (s.Length == 0 || s[0] == ';') continue;
                if (s[0] == '[' && s.EndsWith("]")) { cur = ini.Sec(s.Substring(1, s.Length - 2), true); continue; }
                int e = s.IndexOf('='); if (e <= 0 || cur == null) continue;
                cur.Items.Add(new KeyValuePair<string, string>(s.Substring(0, e).Trim(), s.Substring(e + 1).Trim()));
            }
            return ini;
        }
        /// UTF-16 (with or without BOM) and UTF-8 are both seen in the wild.
        static string ReadText(string f)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length > 3 && b[1] == 0 && b[3] == 0) return Encoding.Unicode.GetString(b);
            if (b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            return Encoding.UTF8.GetString(b);
        }
        public Section Sec(string n, bool add = false)
        {
            var s = Sections.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
            if (s == null && add) { s = new Section { Name = n }; Sections.Add(s); }
            return s;
        }
        public string Get(string sec, string key, string def = null)
        {
            var s = Sec(sec); if (s == null) return def;
            foreach (var i in s.Items) if (string.Equals(i.Key, key, StringComparison.OrdinalIgnoreCase)) return i.Value;
            return def;
        }
        public void Set(string sec, string key, string val)
        {
            var s = Sec(sec, true); int i = s.Items.FindIndex(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            var kv = new KeyValuePair<string, string>(key, val);
            if (i >= 0) s.Items[i] = kv; else s.Items.Add(kv);
        }
        public void Save(string file)
        {
            var sb = new StringBuilder();
            foreach (var s in Sections) { sb.Append('[').Append(s.Name).Append("]\r\n"); foreach (var i in s.Items) sb.Append(i.Key).Append('=').Append(i.Value).Append("\r\n"); }
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            // write-then-replace, so a crash never leaves half a file
            var tmp = file + ".tmp"; File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(true));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
    }

    public static class Cfg
    {
        public static string Root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        public static string Data = Path.Combine(Root, "data");
        public static string FileName { get { return Path.Combine(Data, "config.ini"); } }
        static Ini ini = new Ini();
        static DispatcherTimer saver;
        public static bool FirstRun;
        /// raised with "section.key" after a change
        public static event Action<string> Changed;

        public static void Load() { FirstRun = !File.Exists(FileName); ini = Ini.Load(FileName); }
        public static string S(string key, string def = "") { var p = key.Split(new[] { '.' }, 2); var v = ini.Get(p[0], p[1]); return v ?? def; }
        public static int I(string key, int def = 0) { double d; return double.TryParse(S(key, null), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (int)Math.Round(d) : def; }
        public static double D(string key, double def = 0) { double d; return double.TryParse(S(key, null), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def; }
        public static bool B(string key, bool def = false) { var v = S(key, null); return string.IsNullOrEmpty(v) ? def : v != "0"; }
        public static void Set(string key, object val, bool notify = true)
        {
            var p = key.Split(new[] { '.' }, 2);
            var s = val is bool ? ((bool)val ? "1" : "0") : Convert.ToString(val, CultureInfo.InvariantCulture);
            if (S(key, null) == s) return;
            ini.Set(p[0], p[1], s); SaveSoon();
            if (notify && Changed != null) Changed(key);
        }
        public static Ini Raw { get { return ini; } }
        /// Tells everyone that a setting (or a whole part of them) is new, although Set was not used.
        public static void Touch(string key) { if (Changed != null) Changed(key); }
        public static void Replace(Ini n) { ini = n; Flush(); }
        static void SaveSoon()
        {
            if (saver == null) { saver = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; saver.Tick += (s, e) => { saver.Stop(); Flush(); }; }
            saver.Stop(); saver.Start();
        }
        public static void Flush() { try { ini.Save(FileName); } catch (Exception ex) { Log.Write("config save", ex); } }
        public static List<string> List(string key) { return S(key).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }
        public static void SetList(string key, IEnumerable<string> v) { Set(key, string.Join("|", v)); }
    }

    /// Runs one rebuild at a time; a request that arrives meanwhile is done once afterwards.
    public class Gate { bool busy, again; public void Run(Action a) { if (busy) { again = true; return; } busy = true; try { int n = 0; do { again = false; a(); } while (again && ++n < 3); } finally { busy = false; } } }

    public static class Log
    {
        static readonly object gate = new object();
        public static void Write(string what, Exception ex = null)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Cfg.Data); var f = Path.Combine(Cfg.Data, "log.txt");
                    if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + what + (ex == null ? "" : ": " + ex) + "\r\n");
                }
            }
            catch { }
        }
        public static void Try(string what, Action a) { try { a(); } catch (Exception ex) { Write(what, ex); } }
    }

    /// The English text is the key; lang\<Name>.ini maps it to another language.
    public static class Lang
    {
        static Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string Dir { get { return Path.Combine(Cfg.Root, "lang"); } }
        public static List<string> Available()
        {
            var l = new List<string> { "English" };
            if (Directory.Exists(Dir)) l.AddRange(Directory.GetFiles(Dir, "*.ini").Select(Path.GetFileNameWithoutExtension).Where(x => x != "English"));
            return l;
        }
        public static void Load(string name)
        {
            map.Clear(); var f = Path.Combine(Dir, name + ".ini"); if (name == "English" || !File.Exists(f)) return;
            var tr = Ini.Load(f); var own = tr.Sec("text");
            if (own != null) { foreach (var i in own.Items) map[i.Key] = i.Value; return; }
            // a language file in the original app's layout: join it with its English twin
            var en = Ini.Load(Path.Combine(Dir, "English.ini"));
            foreach (var s in en.Sections) foreach (var i in s.Items) { var v = tr.Get(s.Name, i.Key); if (!string.IsNullOrEmpty(v) && !map.ContainsKey(i.Value)) map[i.Value] = v; }
        }
        public static readonly HashSet<string> Missing = new HashSet<string>();
        public static string T(string en) { string v; if (map.TryGetValue(en, out v)) return v; if (Popup.Offscreen) lock (Missing) Missing.Add(en); return en; }
    }
}
