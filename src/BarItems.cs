// What can stand on the menu bar, where and in which order, and how it is moved, hidden and set up.
using System;
using System.Collections.Generic;
using System.Linq;

namespace DockFinder
{
    public class BarItem
    {
        public string Tag, Key, Name, Page; public int Glyph, Def; public Func<int> Auto; public BarApp App;
        public static BarItem ForApp(BarApp a) { return new BarItem { Tag = a.Tag, Key = "barapps." + a.Tag + "_pos", Def = 1, Glyph = 0xECAA, Name = a.Name, Page = "Pinned Apps", App = a }; }
        /// The icons every bar has, and the programs the user has pinned to it.
        public static List<BarItem> All { get { return Fixed.Concat(BarApps.All.Select(a => a.Item)).ToList(); } }
        static BarItem I(string tag, string key, int def, int glyph, string name, string page = "Finder", Func<int> auto = null) { return new BarItem { Tag = tag, Key = key, Def = def, Glyph = glyph, Name = name, Page = page, Auto = auto }; }
        /// The value of a key is the place counted from the right, 0 is off, as in the original's settings file.
        static readonly BarItem[] Fixed = {
            I("cal", "finder.systemtime", 1, 0xE823, "Date and time", "Time & Date"), I("cc", "finder.systemcontrol", 2, 0xE9E9, "Control Center"), I("search", "finder.search", 3, 0xE721, "Search"),
            I("wifi", "finder.wifi", 5, 0xE701, "Internet connection"), I("vol", "finder.audio", 6, 0xE767, "Volume", "Audio & Media"), I("batt", "finder.battery", 7, 0xE83F, "Battery", "Battery"), I("disp", "finder.display", 8, 0xE706, "Display"),
            I("bt", "finder.bluetooth", 0, 0xE702, "Bluetooth"), I("mic", "finder.microphone", 4, 0xE720, "Microphone", "Audio & Media"), I("inuse", "finder.inuse", 4, 0xEC71, "Microphone and camera in use", "Finder"), I("lyrics", "finder.lyrics", 0, 0xE90B, "Lyrics", "Audio & Media"), I("ime", "finder.systemIME", 0, 0xE765, "Input method"), I("stage", "finder.stagemanager", 0, 0xE7C4, "Stage Manager", "Stage Manager"), I("weather", "finder.weather", 0, 0xE753, "Weather"),
            I("dhaal", "finder.dhaal", 15, 0xEA18, "Ads blocked by Dhaal", "Ads Blocked", () => Shield.Def), I("ssd", "finder.ssdtemp", 16, 0xE9CA, "SSD temperature", "SSD Temperature", () => Drives.Def), /* the same place as the temperature means: just to the right of it */ I("io", "finder.diskio", 16, 0xEDA2, "Disk read and write", "Disk Speed", () => Of("fin.ssd").Pos),
            I("cpu", "findermonitor.CPUON", 0, 0xE950, "Processor", "Hardware Status"), I("ram", "findermonitor.MENON", 0, 0xEEA0, "Memory", "Hardware Status"), I("disk", "findermonitor.DISKON", 0, 0xEDA2, "Storage", "Hardware Status"), I("temp", "findermonitor.TEMPON", 0, 0xE9CA, "Temperatures", "Hardware Status"), I("netm", "findermonitor.NETON", 0, 0xE968, "Network speed", "Hardware Status"),
            I("apptime", "finder.apptime", 22, 0xE916, "Time in the current app", "App Time"),
            I("media", "finder.mediapos", 29, 0xE8D6, "Media playback", "Audio & Media"), I("tray", "finder.systemtray", 30, 0xE71D, "Tray icons of other programs", "System Icon Tray"), I("text", "finder.textpos", 0, 0xE8D2, "Your own text") };
        static readonly Dictionary<string, int> spare = new Dictionary<string, int> { { "bt", 9 }, { "cpu", 20 }, { "ram", 19 }, { "io", 16 }, { "disk", 18 }, { "temp", 17 }, { "netm", 21 }, { "ime", 11 }, { "stage", 12 }, { "weather", 13 }, { "text", 35 }, { "lyrics", 28 }, { "apptime", 22 } };
        public static BarItem Of(string tag) { var f = Fixed.FirstOrDefault(i => "fin." + i.Tag == tag); if (f != null || tag == null || !tag.StartsWith("fin.app")) return f; var a = BarApps.Of(tag.Substring(4)); return a == null ? null : a.Item; }
        public static BarItem ByKey(string key) { return All.FirstOrDefault(i => i.Key == key); }
        /// 0 left, 1 middle, 2 right
        public int Zone { get { if (Tag == "io" && Cfg.S("finder.diskio") == "" && Cfg.S("barzone.io") == "") return Of("fin.ssd").Zone; var z = Cfg.S("barzone." + Tag); return z == "left" ? 0 : z == "middle" ? 1 : 2; } set { Cfg.Set("barzone." + Tag, value == 0 ? "left" : value == 1 ? "middle" : ""); } }
        public static readonly string[] ZoneNames = { "Left", "Middle", "Right" };

        public int Pos
        {
            get { if (Tag == "media" && Cfg.I("finder.mediacontrol", 1) <= 0) return 0; if (Tag == "batt" && !Sys.HasBattery) return 0; return Cfg.I(Key, Auto != null ? Auto() : Def); }
            set { Cfg.Set(Key, value); }
        }
        public bool On
        {
            get { return Pos > 0; }
            set
            {
                if (value == On) return; if (Tag == "media") { Cfg.Set("finder.mediacontrol", value ? 1 : 0); if (value && Cfg.I(Key, Def) <= 0) Cfg.Set(Key, Def); return; }
                Pin(); if (value && Tag == "ssd" && Cfg.S("finder.diskio") == "") Cfg.Set("finder.diskio", 0); // only the temperature was asked for
                if (!value) { Cfg.Set("barplace." + Tag, Pos); Cfg.Set(Key, 0); return; }
                int d; if (!spare.TryGetValue(Tag, out d)) d = Def; Cfg.Set(Key, Math.Max(1, Cfg.I("barplace." + Tag, d)));
            }
        }
        /// From left to right, as on the bar.
        public static List<BarItem> Shown { get { return All.Where(i => i.On).OrderBy(i => i.Zone).ThenByDescending(i => i.Pos).ToList(); } }
        /// step -1: one place to the left. At the end of a part of the bar the next step leads into the neighbouring part.
        public void Move(int step) { var l = Shown; int i = l.IndexOf(this), j = i + step; if (i < 0) return; if (j >= 0 && j < l.Count && l[j].Zone == Zone) MoveTo(j); else if (Zone + step >= 0 && Zone + step <= 2) { Zone += step; MoveTo(i); } }
        public bool Can(int step) { var l = Shown; int j = l.IndexOf(this) + step; return j >= 0 && j < l.Count && l[j].Zone == Zone || Zone + step >= 0 && Zone + step <= 2; }
        /// Into a part of the bar, in front of another icon, or at its end.
        /// Until something is moved the disk item simply stands beside the temperature. From then on it has a place of its own, so it neither jumps nor goes away with it.
        static void Pin() { var i = Of("fin.io"); if (Cfg.S("finder.diskio") != "" || i.Pos <= 0) return; int z = i.Zone, p = i.Pos; Cfg.Set("barzone.io", z == 0 ? "left" : z == 1 ? "middle" : ""); Cfg.Set("finder.diskio", p); }
        public void Put(int zone, BarItem next) { Pin(); var l = Shown; l.Remove(this); Zone = zone; int at = next != null ? l.IndexOf(next) : l.Count(i => i.Zone <= zone); l.Insert(Math.Max(0, at), this); for (int i = 0; i < l.Count; i++) l[i].Pos = l.Count - i; }
        public void MoveTo(int at) { Pin(); var l = Shown; if (!l.Remove(this)) return; at = Math.Max(0, Math.Min(l.Count, at)); l.Insert(at, this); for (int i = 0; i < l.Count; i++) l[i].Pos = l.Count - i; }
        public static void Reset() { int n = 90; foreach (var i in All) { if (i.App != null) { i.Zone = 1; if (i.On) Cfg.Set(i.Key, n--); Cfg.Set("barplace." + i.Tag, ""); continue; } i.Zone = 2; if (i.On) { int d; if (!spare.TryGetValue(i.Tag, out d)) d = i.Def; Cfg.Set(i.Key, d); } Cfg.Set("barplace." + i.Tag, ""); } }

        /// The menu of a right click on the item.
        public List<MI> Menu2()
        {
            var m = new List<MI> { App != null ? null : MI.Title(Lang.T(Name)), new MI(Lang.T("Move left"), () => Move(-1)) { Off = !Can(-1) }, new MI(Lang.T("Move right"), () => Move(1)) { Off = !Can(1) }, new MI(Lang.T("Place on the bar")) { Sub = () => ZoneNames.Select((z, i) => new MI(Lang.T(z), () => Put(i, null)) { Check = Zone == i }).ToList() }, new MI(Lang.T("Hide this icon"), () => On = false), new MI(Lang.T("Options") + "…", () => SettingsWindow.Open(Page)), MI.Line, new MI(Lang.T("Arrange the bar") + "…", () => SettingsWindow.Open("Bar Items")), new MI(Lang.T("Add or remove icons")) { Sub = Choice }, new MI(Lang.T("The whole bar")) { Sub = FinderBar.BarMenu } }; if (App != null) { m.RemoveAt(0); return BarApps.Menu2(App).Concat(m).ToList(); } int own = 5;
            if (Tag == "ram") m.Insert(own, new MI(Lang.T("Free memory now"), Ram.Say)); if (Tag == "mic") m.Insert(own, new MI(Lang.T(Audio.Muted(1) ? "Switch the microphone on" : "Switch the microphone off"), () => { Audio.Mute(!Audio.Muted(1), 1); FinderBar.Signs(); }));
            if (Tag == "netm") m.Insert(own, new MI(Lang.T("Text size")) { Sub = () => new[] { 80.0, 100, 120, 140, 160, 200 }.Select(z => new MI(z + "%", () => Cfg.Set("finder.net_size", z)) { Check = Cfg.D("finder.net_size", 100) == z }).Concat(new[] { MI.Line }).Concat(new[] { "Two lines", "One line" }.Select((t, i) => new MI(Lang.T(t), () => Cfg.Set("finder.net_style", i)) { Check = Cfg.I("finder.net_style") == i })).ToList() });
            if (Tag == "io") { m.Insert(own, new MI(Lang.T("Text size")) { Sub = () => new[] { 80.0, 100, 120, 140, 160, 200 }.Select(z => new MI(z + "%", () => Cfg.Set("finder.io_size", z)) { Check = Cfg.D("finder.io_size", 100) == z }).ToList() }); m.Insert(own, new MI(Lang.T("Style")) { Sub = () => new[] { "Two lines", "One line" }.Select((t, i) => new MI(Lang.T(t), () => Cfg.Set("finder.io_style", i)) { Check = Cfg.I("finder.io_style") == i }).Concat(new[] { MI.Line }).Concat(DiskSigns.Select((t, i) => new MI(Lang.T(t), () => Cfg.Set("finder.io_sign", i)) { Check = Cfg.I("finder.io_sign") == i })).ToList() }); }
            if (Tag == "apptime") m.Insert(own, new MI(Lang.T("What is counted")) { Sub = () => new[] { "This app, today", "Since you opened it this time" }.Select((t, i) => new MI(Lang.T(t), () => Cfg.Set("finder.apptime_what", i)) { Check = Cfg.I("finder.apptime_what") == i }).ToList() });
            if (Tag == "cal") m.Insert(own, new MI(Lang.T("Time format")) { Sub = () => new List<MI> { new MI(Lang.T("12 hours (AM/PM)"), () => Clk.Hours = 0) { Check = Clk.Hours == 0 }, new MI(Lang.T("24 hours"), () => Clk.Hours = 1) { Check = Clk.Hours == 1 }, MI.Line, new MI(Lang.T("Show seconds"), () => Cfg.Set("findertime.seconds", !Cfg.B("findertime.seconds"))) { Check = Cfg.B("findertime.seconds") } } }); return m;
        }
        public static readonly string[] DiskSigns = { "Letters (R, W)", "Arrows (↑, ↓)", "Words (Read, Write)", "Numbers only" };
        public static List<MI> Choice() { return All.Where(i => i.Tag != "batt" || Sys.HasBattery).Select(i => new MI(Lang.T(i.Name), () => i.On = !i.On) { Check = i.On }).ToList(); }
    }
}
