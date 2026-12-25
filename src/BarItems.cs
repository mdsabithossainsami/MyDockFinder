// What can stand on the right side of the menu bar, in which order, and how it is moved, hidden and set up.
using System;
using System.Collections.Generic;
using System.Linq;

namespace DockFinder
{
    public class BarItem
    {
        public string Tag, Key, Name, Page; public int Glyph, Def; public Func<int> Auto; public string[] Group;
        static BarItem I(string tag, string key, int def, int glyph, string name, string page = "Finder", string[] group = null, Func<int> auto = null) { return new BarItem { Tag = tag, Key = key, Def = def, Glyph = glyph, Name = name, Page = page, Group = group, Auto = auto }; }
        /// The value of a key is the place counted from the right, 0 is off, as in the original's settings file.
        public static readonly BarItem[] All = {
            I("cal", "finder.systemtime", 1, 0xE823, "Date and time", "Time & Date"), I("cc", "finder.systemcontrol", 2, 0xE9E9, "Control Center"), I("search", "finder.search", 3, 0xE721, "Search"),
            I("wifi", "finder.wifi", 5, 0xE701, "Internet connection"), I("vol", "finder.audio", 6, 0xE767, "Volume", "Audio & Media"), I("batt", "finder.battery", 7, 0xE83F, "Battery", "Battery"), I("disp", "finder.display", 8, 0xE706, "Display"),
            I("bt", "finder.bluetooth", 0, 0xE702, "Bluetooth"), I("mic", "finder.microphone", 0, 0xE720, "Microphone", "Audio & Media"), I("inuse", "finder.inuse", 4, 0xEC71, "Microphone and camera in use", "Finder"), I("lyrics", "finder.lyrics", 0, 0xE90B, "Lyrics", "Audio & Media"), I("ime", "finder.systemIME", 0, 0xE765, "Input method"), I("stage", "finder.stagemanager", 0, 0xE7C4, "Stage Manager", "Stage Manager"), I("weather", "finder.weather", 0, 0xE753, "Weather"),
            I("dhaal", "finder.dhaal", 15, 0xEA18, "Ads blocked by Dhaal", "Ads Blocked", null, () => Shield.Def), I("ssd", "finder.ssdtemp", 16, 0xE9CA, "SSD temperature", "SSD Temperature", null, () => Drives.Def),
            I("mon", "findermonitor.CPUON", 20, 0xE9D9, "Processor, memory, storage", "Hardware Status", new[] { "findermonitor.CPUON", "findermonitor.MENON", "findermonitor.DISKON", "findermonitor.TEMPON" }), I("netm", "findermonitor.NETON", 21, 0xE968, "Network speed", "Hardware Status"),
            I("media", "finder.mediapos", 29, 0xE8D6, "Media playback", "Audio & Media"), I("tray", "finder.systemtray", 30, 0xE71D, "Tray icons of other programs", "System Icon Tray"), I("text", "finder.textpos", 0, 0xE8D2, "Your own text") };
        static readonly Dictionary<string, int> spare = new Dictionary<string, int> { { "bt", 9 }, { "mic", 10 }, { "ime", 11 }, { "stage", 12 }, { "weather", 13 }, { "text", 35 }, { "lyrics", 28 } };
        public static BarItem Of(string tag) { return All.FirstOrDefault(i => "fin." + i.Tag == tag); }
        public static BarItem ByKey(string key) { return All.FirstOrDefault(i => i.Key == key && i.Group == null); }

        public int Pos
        {
            get { if (Tag == "media" && Cfg.I("finder.mediacontrol", 1) <= 0) return 0; if (Tag == "batt" && !Sys.HasBattery) return 0; if (Group != null) return Group.Max(k => Cfg.I(k)); return Cfg.I(Key, Auto != null ? Auto() : Tag == "mon" || Tag == "netm" ? 0 : Def); }
            set { if (Group != null) { foreach (var k in Group.Where(k => Cfg.I(k) > 0)) Cfg.Set(k, value); return; } Cfg.Set(Key, value); }
        }
        public bool On
        {
            get { return Pos > 0; }
            set
            {
                if (value == On) return; if (Tag == "media") { Cfg.Set("finder.mediacontrol", value ? 1 : 0); if (value && Cfg.I(Key, Def) <= 0) Cfg.Set(Key, Def); return; }
                if (!value) { Cfg.Set("barplace." + Tag, Pos); if (Group != null) { Cfg.Set("barplace.parts", string.Join(",", Group.Where(k => Cfg.I(k) > 0))); foreach (var k in Group) Cfg.Set(k, 0); } else Cfg.Set(Key, 0); return; }
                int d; if (!spare.TryGetValue(Tag, out d)) d = Def; int at = Math.Max(1, Cfg.I("barplace." + Tag, d)); if (Group == null) { Cfg.Set(Key, at); return; } var parts = Cfg.S("barplace.parts", "findermonitor.CPUON,findermonitor.MENON").Split(',').Where(k => Group.Contains(k)).ToList(); foreach (var k in parts.Count > 0 ? parts : Group.Take(2).ToList()) Cfg.Set(k, at);
            }
        }
        /// From left to right, as on the bar.
        public static List<BarItem> Shown { get { return All.Where(i => i.On).OrderByDescending(i => i.Pos).ToList(); } }
        /// step -1: one place to the left.
        public void Move(int step) { var l = Shown; int i = l.IndexOf(this); if (i >= 0) MoveTo(i + step); }
        public void MoveTo(int at) { var l = Shown; if (!l.Remove(this)) return; at = Math.Max(0, Math.Min(l.Count, at)); l.Insert(at, this); for (int i = 0; i < l.Count; i++) l[i].Pos = l.Count - i; }
        public static void Reset() { foreach (var i in All) { if (i.Group != null) { var on = i.Group.Where(k => Cfg.I(k) > 0).ToList(); foreach (var k in on) Cfg.Set(k, i.Def); } else if (i.On) { int d; if (!spare.TryGetValue(i.Tag, out d)) d = i.Def; Cfg.Set(i.Key, d); } Cfg.Set("barplace." + i.Tag, ""); } }

        /// The menu of a right click on the item.
        public List<MI> Menu2()
        {
            var l = Shown; int at = l.IndexOf(this); var m = new List<MI> { MI.Title(Lang.T(Name)), new MI(Lang.T("Move left"), () => Move(-1)) { Off = at <= 0 }, new MI(Lang.T("Move right"), () => Move(1)) { Off = at < 0 || at == l.Count - 1 }, new MI(Lang.T("Hide this icon"), () => On = false), new MI(Lang.T("Options") + "…", () => SettingsWindow.Open(Page)), MI.Line, new MI(Lang.T("Arrange the bar") + "…", () => SettingsWindow.Open("Bar Items")), new MI(Lang.T("Add or remove icons")) { Sub = Choice }, new MI(Lang.T("The whole bar")) { Sub = FinderBar.BarMenu } };
            return m;
        }
        public static List<MI> Choice() { return All.Where(i => i.Tag != "batt" || Sys.HasBattery).Select(i => new MI(Lang.T(i.Name), () => i.On = !i.On) { Check = i.On }).ToList(); }
    }
}
