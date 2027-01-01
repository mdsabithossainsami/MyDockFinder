// What happens when a Dock item is clicked, its menus, folder stacks and the icon editor.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DockFinder
{
    public static class Link
    {
        public static string Target(string lnk, out string args)
        {
            args = null; try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(lnk); string t = l.TargetPath; string a = l.Arguments; args = string.IsNullOrEmpty(a) ? null : a; return string.IsNullOrEmpty(t) ? null : t; } catch { return null; }
        }
    }

    public static class Files
    {
        static void Op(uint f, string[] from, string to, ushort flags) { var o = new N.FILEOP { func = f, from = string.Join("\0", from) + "\0\0", to = to == null ? null : to + "\0\0", flags = flags }; N.SHFileOperation(ref o); }
        /// Always to the Recycle Bin (undo flag), never a permanent delete.
        public static void Recycle(string[] f) { Op(3, f, null, 0x40); Sys.CheckTrash(); }
        public static void Copy(string[] f, string to) { Op(2, f, to, 0x40); }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(uint f, uint s, string a, string e, StringBuilder o, ref int n);
        static string AppFor(string ext) { var s = new StringBuilder(1024); int n = 1024; return AssocQueryString(0, 2, ext, null, s, ref n) == 0 ? s.ToString() : null; }
        /// Recent files whose default program is this exe.
        public static List<string> Recent(string exe, int max)
        {
            var l = new List<string>(); if (exe == null || max <= 0) return l; var ext = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); var dir = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            foreach (var f in new DirectoryInfo(dir).GetFiles("*.lnk").OrderByDescending(f => f.LastWriteTime).Take(50))
            {
                var e = Path.GetExtension(Path.GetFileNameWithoutExtension(f.Name)); if (e.Length < 2) continue; bool ok; if (!ext.TryGetValue(e, out ok)) ext[e] = ok = string.Equals(AppFor(e), exe, StringComparison.OrdinalIgnoreCase); if (!ok) continue;
                string a; var t = Link.Target(f.FullName, out a); if (t != null && File.Exists(t)) l.Add(t); if (l.Count >= max) break;
            }
            return l;
        }
    }

    public static class DockActions
    {
        public static void Click(DockItem it, DockView v)
        {
            Popup.CloseAll(); it.Attention = false; var a = v.AnchorPx(it); var al = v.AnchorAlign;
            switch (it.Kind)
            {
                case Kind.App:
                    if (Launchpad.IsOpen) Launchpad.Hide();
                    if (it.Wins.Count == 0 || Keyboard.Modifiers == ModifierKeys.Shift) { v.Bounce(it); Tracker.Launch(it.Path, it.Args, it.Admin); return; }
                    var order = Tracker.ZOrder.Where(it.Wins.Contains).ToList(); if (order.Count == 0) order = it.Wins; var f = Tracker.OwnFront ?? Tracker.Front;
                    if (f != null && it.Wins.Contains(f) && !N.IsIconic(f.H)) { if (it.Wins.Count == 1) Tracker.Minimize(f.H); else { var next = it.Wins[(it.Wins.IndexOf(f) + 1) % it.Wins.Count]; if (N.IsIconic(next.H)) v.Restore(next); else Tracker.Activate(next.H); } return; }
                    var w = order.FirstOrDefault(x => !N.IsIconic(x.H)); if (w != null) Tracker.Activate(w.H); else v.Restore(order[0]); break;
                case Kind.MinWin: v.Restore(it.Wins[0]); break;
                case Kind.Launchpad: Launchpad.Toggle(); break;
                case Kind.Calendar: case Kind.Clock: if (!Popup.WasOpen("dock.cal")) CalendarPop.Open((int)a.X, (int)a.Y, al.X, al.Y, "dock.cal"); break;
                case Kind.Control: Tracker.Launch("control.exe"); break;
                case Kind.Trash: Tracker.Launch("explorer.exe", "shell:RecycleBinFolder"); break;
                case Kind.StartMenu: N.Keys(0x5B); break;
                case Kind.VDesk: N.Keys(0x5B, 0x09); break;
                case Kind.Weather: if (!Popup.WasOpen("dock.weather")) Weather.Open((int)a.X, (int)a.Y, al.X, al.Y, "dock.weather"); break;
                case Kind.Battery: Tracker.Launch("ms-settings:batterysaver"); break;
                case Kind.Network: Tracker.Launch("explorer.exe", "shell:NetworkPlacesFolder"); break;
                case Kind.Tray: if (!Popup.WasOpen("dock.tray")) TrayPop.Open((int)a.X, (int)a.Y, al.X, al.Y, "dock.tray"); break;
                case Kind.Folder: if (Cfg.S("folder." + Id(it) + ".open", Cfg.B("normal.foldernoopen") ? "direct" : "pop") == "direct") Tracker.Launch("explorer.exe", "\"" + it.Path + "\""); else if (!Popup.WasOpen("dock.stack")) { if (Cfg.S("folder." + Id(it) + ".view", "grid") == "fan" && !v.AnchorAlign.Y.Equals(0.5)) Fan.Open(it, (int)a.X, (int)a.Y); else Stack.Open(it, (int)a.X, (int)a.Y, al.X, al.Y); } break;
                case Kind.File: v.Bounce(it); Tracker.Launch(it.Path, it.Args); break;
                case Kind.Group: v.Bounce(it); Together.Open(Together.Of(it)); break;
            }
        }
        static string Id(DockItem i) { return (i.Path ?? "").Replace('.', '_').Replace('=', '_').ToLowerInvariant(); }

        public static void ContextMenu(DockItem it, DockView v)
        {
            var l = it == null || it.Kind == Kind.Separator ? BarMenu(it, v) : ItemMenu(it, v); var a = v.AnchorPx(it != null && it.Kind == Kind.Separator && !it.Pinned ? null : it); var al = v.AnchorAlign; Menu.Pop(l, (int)a.X, (int)a.Y, al.X, al.Y, "dock.menu");
        }
        static List<MI> BarMenu(DockItem sep, DockView v)
        {
            var l = new List<MI>(); if (sep != null && sep.Pinned) l.Add(new MI(Lang.T("Remove this separator"), () => v.Unpin(sep)));
            l.Add(new MI(Lang.T("Add an app icon"), () => IconEditor.Open(null, v))); l.Add(new MI(Lang.T("Add a system shortcut")) { Sub = () => SystemItems(v) }); l.Add(new MI(Lang.T("Add a separator"), () => v.Pin(DockItem.Of(Kind.Separator)))); l.Add(new MI(Lang.T("Open several apps together") + "…", () => Together.Choose())); l.Add(MI.Line);
            l.Add(new MI(Lang.T("Position on screen")) { Sub = () => new[] { "Bottom", "Left", "Right", "Top" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("normal.position", i)) { Check = Cfg.I("normal.position") == i }).ToList() });
            l.Add(new MI(Lang.T("Dock display mode")) { Sub = () => SettingsWindow.DockModes.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("normal.displaymode", i)) { Check = Cfg.I("normal.displaymode") == i }).ToList() });
            l.Add(new MI(Lang.T("Lock icon dragging"), () => Cfg.Set("normal.lockicon", !Cfg.B("normal.lockicon"))) { Check = Cfg.B("normal.lockicon") }); l.Add(new MI(Lang.T("Show desktop icons"), () => Shell.DesktopIcons = !Shell.DesktopIcons) { Check = Shell.DesktopIcons }); l.Add(new MI(Lang.T(Shell.TaskbarHidden ? "Show taskbar" : "Hide taskbar"), () => Cfg.Set("normal.hidealltaskbar", !Shell.TaskbarHidden))); l.Add(MI.Line);
            l.Add(new MI(Lang.T("Task Manager"), () => Tracker.Launch("taskmgr.exe"))); l.Add(new MI(Lang.T("Preferences") + "…", () => SettingsWindow.Open())); l.Add(new MI(Lang.T("Restart dock"), App.Restart)); l.Add(new MI(Lang.T("Quit") + " DockFinder", App.Quit)); return l;
        }
        static List<MI> SystemItems(DockView v)
        {
            var d = new[] { new KeyValuePair<string, Kind>("Explorer", Kind.App), P("Launchpad", Kind.Launchpad), P("Calendar", Kind.Calendar), P("Clock", Kind.Clock), P("Control Panel", Kind.Control), P("Trash", Kind.Trash), P("Start menu", Kind.StartMenu), P("Virtual desktop", Kind.VDesk), P("Weather", Kind.Weather), P("Battery", Kind.Battery), P("Local Network", Kind.Network), P("Tray icon", Kind.Tray) };
            return d.Select(x => new MI(Lang.T(x.Key), () => v.Pin(x.Value == Kind.App ? new DockItem { Kind = Kind.App, Pinned = true, Tag = "Explorer", Path = @"C:\Windows\explorer.exe", Match = @"C:\Windows\explorer.exe", Grow = 0 } : new DockItem { Kind = x.Value, Tag = x.Key, Pinned = true, Grow = 0 }))).ToList();
        }
        static KeyValuePair<string, Kind> P(string s, Kind k) { return new KeyValuePair<string, Kind>(s, k); }

        /// The id under which the Start menu knows this program.
        static string Launch(DockItem it) { if (it.Path != null && it.Path.Contains("!") && !it.Path.Contains("\\")) return it.Path; var n = it.Name; var a = AppList.Find(n); return a == null ? it.Path != null && it.Path.Contains(":\\") ? it.Path : null : a.Id; }
        public static void TestMenu(DockItem it) { Menu.Pop(ItemMenu(it, null), 0, 0); }
        static List<MI> ItemMenu(DockItem it, DockView v)
        {
            var l = new List<MI>();
            if (it.Kind == Kind.Trash) { l.Add(new MI(Lang.T("Open"), () => Click(it, v))); l.Add(new MI(Lang.T("Empty the trash"), Sys.EmptyTrash) { Off = !Sys.TrashFull }); l.Add(MI.Line); }
            if (it.Kind == Kind.Folder)
            {
                var k = "folder." + Id(it); l.Add(new MI(Lang.T("Open in Explorer"), () => Tracker.Launch("explorer.exe", "\"" + it.Path + "\""))); l.Add(MI.Line); l.Add(MI.Title(Lang.T("Folder display effect"))); foreach (var o in new[] { "grid", "list", "fan" }) { var oo = o; l.Add(new MI(Lang.T(char.ToUpper(o[0]) + o.Substring(1)), () => { Cfg.Set(k + ".view", oo); Cfg.Set(k + ".open", "pop"); }) { Check = Cfg.S(k + ".view", "grid") == o && Cfg.S(k + ".open", "pop") == "pop" }); }
                l.Add(new MI(Lang.T("Directly open"), () => Cfg.Set(k + ".open", "direct")) { Check = Cfg.S(k + ".open") == "direct" }); l.Add(MI.Line); l.Add(MI.Title(Lang.T("Sort by"))); foreach (var o in new[] { "Name", "Last modified", "Creation time", "Type", "Size" }) { var oo = o; l.Add(new MI(Lang.T(o), () => Cfg.Set(k + ".sort", oo)) { Check = Cfg.S(k + ".sort", "Name") == o }); }
                l.Add(new MI(Lang.T("Reverse sort"), () => Cfg.Set(k + ".rev", !Cfg.B(k + ".rev"))) { Check = Cfg.B(k + ".rev") }); l.Add(MI.Line);
            }
            if (it.IsApp)
            {
                foreach (var w in it.Wins.Take(12)) { var ww = w; var t = w.Title.Length > 50 ? w.Title.Substring(0, 50) + "…" : w.Title; l.Add(new MI(t, () => { if (N.IsIconic(ww.H)) v.Restore(ww); else Tracker.Activate(ww.H); }) { Check = w == Tracker.Front, Glyph = w.Min ? 0xE921 : 0 }); } if (it.Wins.Count > 0) l.Add(MI.Line);
                var exe = it.Wins.Count > 0 ? it.Wins[0].Path : it.Match; int n = Cfg.I("normal.ProcessRecentFiles", 3); var en = Path.GetFileName(exe ?? "").ToLowerInvariant(); List<string> rec = null, pins = Cfg.List("pins." + en).Where(f => File.Exists(f) || Directory.Exists(f)).ToList(); if (n > 0) Log.Try("recent", () => { rec = Jump.Recent(it, exe, n); if (rec.Count == 0) rec = Files.Recent(exe, n); });
                Func<string, MI> file = r => new MI(Path.GetFileName(r.TrimEnd('\\')), () => Tracker.Launch(Directory.Exists(r) ? "explorer.exe" : r, Directory.Exists(r) ? "\"" + r + "\"" : null)); if (pins.Count > 0) { l.Add(MI.Title(Lang.T("Pinned"))); l.AddRange(pins.Select(file)); l.Add(MI.Line); }
                if (rec != null && rec.Count > 0) { l.Add(MI.Title(Lang.T("Recently opened files"))); l.AddRange(rec.Where(r => !pins.Contains(r)).Select(file)); l.Add(new MI(Lang.T("Pin to this menu")) { Sub = () => rec.Concat(pins).Distinct().Select(r => new MI(Path.GetFileName(r.TrimEnd('\\')), () => Cfg.SetList("pins." + en, pins.Contains(r) ? pins.Where(q => q != r) : pins.Concat(new[] { r }))) { Check = pins.Contains(r) }).ToList() }); l.Add(MI.Line); }
                List<Jump.Entry> tasks = null; if (Cfg.B("normal.jumplist", true)) Log.Try("jump list", () => tasks = Jump.Tasks(it, exe)); if (tasks != null && tasks.Count > 0) { l.Add(MI.Title(Lang.T("Tasks"))); foreach (var t in tasks) { var tt = t; l.Add(new MI(t.Title, () => Jump.Run(tt))); } l.Add(MI.Line); } var priv = new[] { "chrome.exe", "brave.exe", "vivaldi.exe" }.Contains(en) ? "--incognito" : en == "msedge.exe" ? "--inprivate" : new[] { "firefox.exe", "librewolf.exe" }.Contains(en) ? "-private-window" : null; if (priv != null && (tasks == null || tasks.Count == 0)) l.Add(new MI(Lang.T("New incognito window"), () => Tracker.Launch(exe, priv)));
                l.Add(new MI(Lang.T(it.Wins.Count > 0 ? "Run this app again" : "Open"), () => { v.Bounce(it); Tracker.Launch(it.Path, it.Args); })); l.Add(new MI(Lang.T("Run with administrative permissions"), () => Tracker.Launch(exe ?? it.Path, it.Args, true))); if (exe != null && exe.Contains("\\")) l.Add(new MI(Lang.T("Open app location"), () => Tracker.Launch("explorer.exe", "/select,\"" + exe + "\"")));
            }
            if (it.Kind == Kind.Group) { l.Add(new MI(Lang.T("Open all"), () => Click(it, v))); foreach (var id in Together.Of(it)) { var i = id; l.Add(new MI(AppList.NameOf(i) ?? Path.GetFileNameWithoutExtension(i), () => Together.Open(new[] { i }))); } l.Add(MI.Line); l.Add(new MI(Lang.T("Choose the apps") + "…", () => Together.Choose(it))); }
            if (it.Kind == Kind.Launchpad) { l.Add(new MI(Lang.T("Open"), () => Click(it, v))); l.Add(new MI(Lang.T("Open several apps together") + "…", () => Together.Choose())); }
            if (it.IsExplorer) l.Add(new MI(Lang.T("Choose another icon")) { Sub = () => Art.Explorers.Select((x, i) => new MI(Lang.T(Art.ExplorerNames[i]), () => { it.IconFile = null; Cfg.Set("themes.explorericon", x); }) { Check = it.IconFile == null && Cfg.S("themes.explorericon") == x, Image = x == "windows" ? Icons.App(it.Path) : Art.Get(x == "" ? "explorer" : x) }).ToList() });
            if (it.Kind == Kind.Control) l.Add(new MI(Lang.T("Turn the gear"), () => Cfg.Set("visual.gear", !Motion.Gear)) { Check = Motion.Gear });
            if (it.Kind == Kind.File) { l.Add(new MI(Lang.T("Open"), () => Click(it, v))); l.Add(new MI(Lang.T("Open app location"), () => Tracker.Launch("explorer.exe", "/select,\"" + it.Path + "\""))); }
            if (it.Kind == Kind.Clock) l.Add(new MI(Lang.T("Select watch face")) { Sub = () => new[] { "default" }.Concat(Themes.With("clock")).Concat(new[] { "digital" }).Distinct().Select(t => new MI(t, () => Cfg.Set("themes.timeskin", t)) { Check = Cfg.S("themes.timeskin", "default") == t }).ToList() });
            if (it.Kind != Kind.MinWin) l.Add(new MI(Lang.T("Options")) { Sub = () => Options(it, v) });
            if (it.IsApp && it.Wins.Count > 0 || it.Kind == Kind.MinWin) { l.Add(MI.Line); l.Add(new MI(Lang.T(it.Wins.Count > 1 ? "Close all windows" : "Quit"), () => { foreach (var w in it.Wins.ToList()) Tracker.Close(w.H); })); }
            return l;
        }
        static List<MI> Options(DockItem it, DockView v)
        {
            var l = new List<MI>(); if (it.Pinned) l.Add(new MI(Lang.T("Remove from Dock"), () => v.Unpin(it))); else l.Add(new MI(Lang.T("Keep in Dock"), () => { if (it.Tag == null) it.Tag = it.Name; v.Pin(it); }));
            if ((it.IsApp || it.Kind == Kind.Folder) && !string.IsNullOrEmpty(it.Path ?? (it.Wins.Count > 0 ? it.Wins[0].Path : null))) l.Add(BarApps.Offer(it.Path != null ? it : BarApps.FromWin(it.Wins[0])));
            if (it.Pinned) l.Add(new MI(Lang.T("Edit this icon"), () => IconEditor.Open(it, v))); if (it.IsApp && Launch(it) != null) l.Add(new MI(Lang.T("Open together with other apps") + "…", () => { var id = Launch(it); var had = Cfg.List("state.together"); if (!had.Contains(id)) Cfg.SetList("state.together", had.Concat(new[] { id })); Together.Choose(); })); if (!it.IsApp) return l; var exe = it.Wins.Count > 0 ? it.Wins[0].Exe : Path.GetFileName(it.Match ?? it.Path ?? "").ToLowerInvariant(); l.Add(MI.Line);
            if (!it.Pinned) l.Add(new MI(Lang.T("Hide this app icon"), () => { Cfg.SetList("normal.runblacklist", Cfg.List("normal.runblacklist").Concat(new[] { exe }).Distinct()); v.Rebuild(false); }));
            Action<string, string> flag = (txt, key) => { var on = Cfg.List(key).Contains(exe); l.Add(new MI(Lang.T(txt), () => { var c = Cfg.List(key); if (on) c.Remove(exe); else c.Add(exe); Cfg.SetList(key, c); }) { Check = on }); }; flag("Do not show minimize animation for this app", "minimize.blacklist"); flag("Do not show progress for this app", "progress.blacklist"); l.Add(new MI(Lang.T("Do not show previews for this app"), () => { it.NoPreview = !it.NoPreview; if (it.Pinned) v.Save(); }) { Check = it.NoPreview });
            l.Add(new MI(Lang.T("Set up a message reminder"), () => Cfg.Set("MsgTips." + exe, Cfg.S("MsgTips." + exe, "1") == "0")) { Check = Cfg.S("MsgTips." + exe, "1") != "0" });
            l.Add(new MI(Lang.T("Show or hide the Dock while this app is active")) { Sub = () => new[] { "Follow settings", "Always show", "Always hide" }.Select((s, i) => new MI(Lang.T(s), () => Cfg.Set("showmode." + exe, i)) { Check = Cfg.I("showmode." + exe) == i }).ToList() }); return l;
        }
    }

    /// Folder contents as a grid or list, with navigation.
    public class Stack : Popup
    {
        readonly DockItem item; readonly Stack<string> back = new Stack<string>(); string dir; int ax, ay; double alx, aly; readonly string key;
        public static void Open(DockItem it, int x, int y, double alx, double aly) { var s = new Stack(it) { ax = x, ay = y, alx = alx, aly = aly }; s.Fill(it.Path); s.ShowAt(x, y, alx, aly); }
        Stack(DockItem it) { item = it; Key = "dock.stack"; Part = "folder"; Focusing = true; key = "folder." + (it.Path ?? "").Replace('.', '_').Replace('=', '_').ToLowerInvariant(); }
        public static List<FileSystemInfo> List(string dir, string key)
        {
            var l = new List<FileSystemInfo>(); try { l = new DirectoryInfo(dir).GetFileSystemInfos().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).ToList(); } catch (Exception ex) { Log.Write("folder", ex); }
            Func<FileSystemInfo, long> size = f => f is FileInfo ? ((FileInfo)f).Length : 0; IEnumerable<FileSystemInfo> q = l.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
            switch (Cfg.S(key + ".sort", "Name")) { case "Last modified": q = l.OrderByDescending(f => f.LastWriteTime); break; case "Creation time": q = l.OrderByDescending(f => f.CreationTime); break; case "Type": q = l.OrderBy(f => f.Extension).ThenBy(f => f.Name); break; case "Size": q = l.OrderByDescending(size); break; }
            if (Cfg.B(key + ".rev")) q = q.Reverse(); return q.OrderBy(f => f is DirectoryInfo ? 0 : 1).ToList();
        }
        void Fill(string d)
        {
            dir = d; bool list = Cfg.S(key + ".view", "grid") == "list"; var files = List(d, key); double cell = Cfg.D("folder.iconsize", 64); Panel p = list ? (Panel)new StackPanel() : new WrapPanel { Width = Math.Max(3, Math.Min(6, (int)Math.Ceiling(Math.Sqrt(files.Count)))) * (cell + 36) };
            foreach (var f in files.Take(400))
            {
                var ff = f; var img = new Image { Width = list ? 22 : cell, Height = list ? 22 : cell }; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { img.Source = ff is DirectoryInfo ? Icons.Sys("folder", "folder") : (ImageSource)(Icons.Shell(ff.FullName, 128, false) ?? Art.Get("file")); }));
                var name = f is FileInfo && f.Extension.ToLower() == ".lnk" ? Path.GetFileNameWithoutExtension(f.Name) : f.Name; var t = UI.Text(name, 12); FrameworkElement body; if (list) body = UI.Row(img, t.M(9)); else { t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 32; t.Width = cell + 24; body = UI.Col(img, t.M(0, 4)); }
                var b = UI.Hover(body, () => { if (ff is DirectoryInfo) { back.Push(dir); Fill(ff.FullName); Reposition(); } else { Close(); Tracker.Launch(ff.FullName); } }, 8); b.ToolTip = f.Name; b.Margin = new Thickness(1); Point down = new Point();
                b.PreviewMouseLeftButtonDown += (s, e) => down = e.GetPosition(this); b.PreviewMouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - down).Length > 8) DragDrop.DoDragDrop(b, new DataObject(DataFormats.FileDrop, new[] { ff.FullName }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }; p.Children.Add(b);
            }
            if (files.Count == 0) p.Children.Add(UI.Text(Lang.T("Empty"), 13, Look.Fg2B).M(20, 20, 20, 20));
            var head = new DockPanel { Margin = new Thickness(6, 2, 6, 8) }; if (back.Count > 0) head.Children.Add(UI.Hover(UI.Glyph(0xE72B, 13), () => { Fill(back.Pop()); Reposition(); })); var open = UI.Hover(UI.Glyph(0xE8A7, 13), () => { Close(); Tracker.Launch("explorer.exe", "\"" + dir + "\""); }); open.ToolTip = Lang.T("Open in Explorer"); DockPanel.SetDock(open, System.Windows.Controls.Dock.Right); head.Children.Add(open); var ti = UI.Text(Path.GetFileName(dir.TrimEnd('\\')), 13, null, FontWeights.SemiBold); ti.HorizontalAlignment = HorizontalAlignment.Center; head.Children.Add(ti);
            var sc = UI.Scroll(p); sc.MaxHeight = SystemParameters.PrimaryScreenHeight * 0.55; Content = UI.Col(head, sc).With(x => x.Margin = new Thickness(8));
        }
        void Reposition() { UpdateLayout(); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Place(ax, ay, alx, aly))); }
    }

    /// Folder contents as a curved fan above the Dock.
    public class Fan : Window
    {
        public static void Open(DockItem it, int x, int y)
        {
            if (cur != null) { cur.Close(); return; } bool up = Cfg.I("normal.position") == 0; double room = Mon.OfPoint(new POINT { X = x, Y = y }).Bounds.H * 0.8 / Math.Max(1, Mon.OfPoint(new POINT { X = x, Y = y }).Scale); int most = Math.Max(3, Math.Min(9, (int)((room - 70) / 58) - 1));
            var key = "folder." + (it.Path ?? "").Replace('.', '_').Replace('=', '_').ToLowerInvariant(); var l = Stack.List(it.Path, key).Take(most).ToList(); var w = cur = new Fan { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true, Width = 420, Height = 70 + (l.Count + 1) * 58, Left = -9000, Top = -9000 }; var c = new Canvas(); w.Content = c;
            for (int i = 0; i <= l.Count; i++)
            {
                bool more = i == l.Count; var f = more ? null : l[i]; var img = new Image { Width = 48, Height = 48, Source = more ? Icons.Sys("folder", "folder") : f is DirectoryInfo ? Icons.Sys("folder", "folder") : (ImageSource)(Icons.Shell(f.FullName, 96, false) ?? Art.Get("file")) }; var tx = UI.Text(more ? Lang.T("Open in Explorer") : f.Name, 12, Brushes.White); tx.MaxWidth = 210; var lab = new Border { Child = tx, Background = Look.Br(Color.FromArgb(190, 30, 30, 34)), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 3, 9, 4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                var row = UI.Row(lab, img); row.Background = Look.Br(Color.FromArgb(1, 0, 0, 0)); row.Measure(new Size(400, 60)); double bend = 0.9 * i * i, ex = 270 + bend, at0 = up ? w.Height - 62 : 6, ey = up ? at0 - i * 58 : at0 + i * 58; row.MouseLeftButtonUp += (s, e) => { w.Close(); Tracker.Launch(more ? "explorer.exe" : f.FullName, more ? "\"" + it.Path + "\"" : null); };
                row.RenderTransform = new RotateTransform(up ? i * 0.9 : -i * 0.9, row.DesiredSize.Width - 24, 24); Canvas.SetLeft(row, ex - row.DesiredSize.Width + 24); var an = new System.Windows.Media.Animation.DoubleAnimation(at0, ey, TimeSpan.FromMilliseconds(230)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } }; row.BeginAnimation(Canvas.TopProperty, an); c.Children.Add(row);
            }
            w.Deactivated += (s, e) => { try { w.Close(); } catch { } }; w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); }; w.Show(); var h = new System.Windows.Interop.WindowInteropHelper(w).Handle; N.AddEx(h, N.WS_EX_TOOLWINDOW); RECT r; N.GetWindowRect(h, out r); double k = r.W / w.Width; N.SetWindowPos(h, N.TOPMOST, x - (int)(270 * k), up ? y - r.H : y, 0, 0, N.SWP_NOSIZE); w.Activate(); N.SetForegroundWindow(h);
        }
        static Fan cur; protected override void OnClosed(EventArgs e) { base.OnClosed(e); if (cur == this) cur = null; }
        bool closing; protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { if (closing) return; closing = true; base.OnClosing(e); }
    }

    /// Add or edit a Dock item: name, program, arguments, picture.
    public class IconEditor : Popup
    {
        public static void Open(DockItem it, DockView v)
        {
            Popup.CloseAll(); var p = new IconEditor { Dismiss = false, Focusing = true, AllowDrop = true }; bool add = it == null; var d = add ? new DockItem { Kind = Kind.App, Pinned = true } : it; string name = add ? "" : it.Name, path = d.Path ?? "", args = d.Args ?? "", icon = d.IconFile, full = d.IconFull; bool admin = d.Admin; var lk = IconLook.Parse(d.Fx); var img = new Image { Width = 84, Height = 84, Source = add ? Art.Get("app") : d.Icon }; Border nameBox = null, pathBox = null; bool sys = !add && !(it.IsApp || it.Kind == Kind.File || it.Kind == Kind.Folder) || !add && it.IsExplorer;
            Action refresh = () => { ImageSource s = null; if (icon != null) s = icon.ToLower().EndsWith(".png") || icon.ToLower().EndsWith(".jpg") ? Icons.File(icon) : Icons.Raw(icon); if (s == null && sys) { var q = new DockItem { Kind = d.Kind, IconFull = full, Path = d.Path, Args = d.Args }; q.LoadIcon(); s = q.Icon; } if (s == null && !string.IsNullOrEmpty(path)) s = Icons.App(path); if (s == null) s = Art.Get("app"); img.Source = lk.Apply(s); };
            Action<string> take = f => { var e = Path.GetExtension(f).ToLowerInvariant(); if (e == ".png" || e == ".ico" || e == ".jpg") { icon = f; refresh(); return; } var n = DockView.FromFile(f); ((TextBox)pathBox.Tag).Text = n.Path; d.Kind = n.Kind; d.Match = n.Match; if (n.Args != null) args = n.Args; if (name == "") ((TextBox)nameBox.Tag).Text = n.Tag ?? ""; refresh(); };
            nameBox = UI.Input(name, s => name = s, 300, Lang.T("Edit name")); pathBox = UI.Input(path, s => { path = s; }, 230, Lang.T("Run a command"));
            Action<string, Action<string>> pick = (filter, a) => { var o = new Microsoft.Win32.OpenFileDialog { Filter = filter, DereferenceLinks = false }; if (o.ShowDialog(p) == true) a(o.FileName); };
            var ib = UI.Button(Lang.T("Select an image"), () => pick("Images and programs|*.png;*.ico;*.jpg;*.exe;*.lnk", f => { icon = f; refresh(); })); var rs = UI.Button(Lang.T("Restore"), () => { icon = full = null; lk = new IconLook(); p.Close(); if (!add) { d.IconFile = d.IconFull = d.Fx = null; d.LoadIcon(); v.Save(); v.Wake(); } Open(it, v); });
            var err = UI.Text("", 12, Look.Br(Color.FromRgb(255, 69, 58)));
            Action ok = () =>
            {
                if (!sys && path.Trim() == "") { err.Text = Lang.T("The program path and icon cannot be empty."); return; } if (add && v.HasPinned(path)) { err.Text = Lang.T("This program is already in the Dock."); return; }
                d.Tag = name; d.IconFile = icon; d.IconFull = full; d.Fx = lk.ToString(); if (!sys) { if (d.Path != path) { d.Path = path.Trim('"', ' '); if (Directory.Exists(d.Path)) d.Kind = Kind.Folder; else if (d.Kind == Kind.Folder) d.Kind = Kind.App; if (d.Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) d.Match = d.Path; } d.Args = args == "" ? null : args; d.Admin = admin; }
                d.LoadIcon(); if (add) { d.Grow = 0; v.Pin(d); } else { v.Save(); v.Wake(); } p.Close();
            };
            var col = UI.Col(UI.Text(Lang.T(add ? "Add an app icon" : "Edit this icon"), 15, null, FontWeights.SemiBold).M(0, 0, 0, 12), img, UI.Row(ib, rs).With(x => { x.HorizontalAlignment = HorizontalAlignment.Center; x.Margin = new Thickness(0, 8, 0, 12); }), nameBox);
            if (!sys) { col.Children.Add(UI.Row(pathBox, UI.Button("…", () => pick("Programs|*.exe;*.lnk|All files|*.*", take))).M(0, 8)); col.Children.Add(UI.Input(args, s => args = s, 300, Lang.T("Arguments")).M(0, 8)); col.Children.Add(UI.Split(UI.Text(Lang.T("Run with administrative permissions"), 12), new Toggle(admin, b => admin = b)).M(0, 10)); col.Children.Add(UI.Text(Lang.T("Files can be dragged and dropped here"), 11, Look.Fg2B).M(0, 10)); }
            if (d.Kind == Kind.Trash) col.Children.Add(UI.Button(Lang.T("Select an image for the full trash"), () => pick("Images|*.png;*.ico;*.jpg", f => { full = f; refresh(); })).M(0, 8));
            var lookB = new StackPanel { Width = 290, Margin = new Thickness(26, 0, 0, 0) }; lookB.Children.Add(UI.Text(Lang.T("Icon appearance"), 13, null, FontWeights.SemiBold).M(0, 3, 0, 10));
            Action<string, double, double, double, Action<double>> S = (t, a, b, c, set) => lookB.Children.Add(UI.Split(UI.Text(Lang.T(t), 12), new Slide(a, b, c, x => { set(Math.Round(x)); refresh(); }, 150)).M(0, 3, 0, 3)); S("Icon scale", 30, 170, lk.Scale, x => lk.Scale = x); S("Horizontal offset", -50, 50, lk.X, x => lk.X = x); S("Vertical offset", -50, 50, lk.Y, x => lk.Y = x); S("Corner radius", 0, 50, lk.Round, x => lk.Round = x);
            Action<string, Func<string>, Action<string>> C = (t, get, set) => { var sw = new Border { Width = 34, Height = 20, CornerRadius = new CornerRadius(5), BorderBrush = Look.LineB, BorderThickness = new Thickness(1) }; Action paint = () => { try { sw.Background = get() == "" ? Brushes.Transparent : Look.Br((Color)ColorConverter.ConvertFromString(get())); } catch { } refresh(); }; paint(); sw.MouseLeftButtonUp += (s, e) => SettingsWindow.PickColor(Colors.White, q => { set(q.ToString()); paint(); }); lookB.Children.Add(UI.Split(UI.Text(Lang.T(t), 12), UI.Row(UI.Button(Lang.T("None"), () => { set(""); paint(); }), sw.M(6))).M(0, 3, 0, 3)); };
            C("Background color", () => lk.Bg, x => lk.Bg = x); C("Gradient color", () => lk.Bg2, x => lk.Bg2 = x); S("Gradient angle", 0, 360, lk.Angle, x => lk.Angle = x); C("Color of the icon", () => lk.Tone, x => lk.Tone = x); S("Strength", 0, 100, lk.Much, x => lk.Much = x); S("Colorfulness", 0, 200, lk.Sat, x => lk.Sat = x); S("Brightness", 40, 160, lk.Lum, x => lk.Lum = x); lookB.Children.Add(UI.Split(UI.Text(Lang.T("Shadow"), 12), new Toggle(lk.Shadow, b => { lk.Shadow = b; refresh(); })).M(0, 5)); if (d.Kind == Kind.Calendar || d.Kind == Kind.Clock) lookB.Children.Add(UI.Button(Lang.T(d.Kind == Kind.Clock ? "Clock" : "Calendar icon") + "…", () => { p.Close(); SettingsWindow.Open("Calendar & Clock"); }).M(0, 12));
            col.Children.Add(err); col.Children.Add(UI.Row(UI.Button(Lang.T("Cancel"), p.Close), UI.Button(Lang.T("OK"), ok, true)).With(x => { x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 12, 0, 0); })); p.Content = UI.Row(col, lookB).With(x => x.Margin = new Thickness(20)); if (add) img.Source = Art.Get("app"); else if (d.Icon != null) img.Source = d.Icon;
            p.Drop += (s, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) take(f[0]); }; p.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) p.Close(); }; var m = Mon.OfPoint(N.Cursor()).Bounds; p.ShowAt(m.L + m.W / 2, m.T + m.H / 2, 0.5, 0.55);
        }
    }
}
