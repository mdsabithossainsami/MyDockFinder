# What changed

## 27.1.1

The first release since 2.2: everything listed under 2.3 to 2.7 comes with it.

**New**
- **Pinned apps** on the bar at the top: choose the programs you use most, one click opens them, or brings their window to the front when they are open. Another click puts the window away, Shift or the middle button opens a second one. They start straight from the program file, not by way of Explorer
- Each one can have a colour of its own (as it is, grey, nine ready colours or any other), or all the same; the strength can be set. Size, names, a tile as in the Dock and the dot below open programs: Preferences > Pinned Apps
- They stand anywhere on the bar: pull them with the mouse, or use the right click. Programs can also be added from the menus of the Dock, of Launchpad and of the program in front ("Keep on the top bar"), or from a file

## 2.7

**Changed**
- The volume bar looks like the one of macOS: a small, plain, matte panel without glass or shine, a small loudspeaker, a thin bar in white (dark grey in the light look) and a small percentage. Only the bar and the number turn red from the alert level on. The iOS/iPadOS style is plain in the same way
- **Play sound on volume change** is now a quiet drop of water, made by the program itself. While a key is held it drips, it does not pile up. A theme's own `volume.wav` still comes first

**Repaired**
- The volume bar could stay away while its sound was heard: its time ran out while the PC was busy, before the bar had been drawn. Now the time counts from the first picture on. The bar also no longer waits for glass, is put on top again with every key, and is made anew if it failed or vanished

## 2.6

**Repaired**
- With the macOS or iOS/iPadOS volume style the keyboard's volume keys still brought up the bar of Windows. Now DockFinder answers them, as ordinary hot keys; with the Windows style, or when DockFinder ends, Windows has them back

**New**
- The volume bar is a glass tube that fills and empties smoothly, with the percentage beside it, and turns red from an alert level you choose (Preferences > Audio & Media)

## 2.5

**New**
- **Disk read and write** on the bar, between the temperature and the processor: reading above, writing below. A click shows the speed, what was read and written today, and how much of it each app did today or is doing right now
- Two lines or one, letters, arrows or words, order, text size, colours, a disk symbol, which drive and how often: Preferences > Disk Speed, or a right click on the item

## 2.4

**Clicks on the bar**
- A click could get lost: whenever a program moved its tray icon (Google Drive does so ten times a second while it syncs), the whole right side of the bar was put together anew, and the icon under the mouse vanished between press and release. Now only that one small picture changes
- While a button is down, the bar stays as it is. If Windows does not report the release, or the click lands just beside an icon or on the lower edge, it still counts
- A double click no longer closes the panel it has just opened
- A panel that fails to open is tried again at once; one that does not become visible is put right. If the bar ever stands still, Preferences > Health says for how long and on what

**Lighter**
- Without the Dock about 90 instead of 230 MB of memory, and about a quarter of the processor time while a program moves its tray icon
- Launchpad's pictures are made when it is opened, and given back a few minutes after it was closed. Both this and who paints the bar can be set in Preferences > Health
- The sound device, the network counters of Windows and Explorer's tray are asked in the background

**The bar's background**
- While no window is maximised there is nothing behind the icons, so the wallpaper goes through to the edge. The glass can be had back: right-click the bar > Behind the icons

**Safer**
- Windows libraries are taken from Windows' own folder only; look-alikes placed beside the program are refused, and Health tells you when a foreign library lies in the folder
- Windows no longer loads input hooks and add-ons of other programs into DockFinder, nor libraries from the network
- Everything asked from the internet must be encrypted, also after a redirection, and has a limit in time and size

**Repaired**
- A PC on standby was mistaken for a hang, and DockFinder was started anew for no reason

## 2.3

**New**
- **Network speed**: upload stands above download, and a click shows how much each app has used today or is using right now
- **App time**: hours, minutes and seconds in the current app on the bar, today or since you opened it. Satas's screen time is read and carried on; nothing is changed there
- **Screenshots** with `Ctrl+Alt+S`: the screen is photographed first, then you drag over a part or click a window, so open menus and whatever lights up under the mouse are in the picture. At once, in 3 or in 10 seconds
- **After full screen** you choose how long bar and Dock stay away, from at once to a minute
- **The shield counts live**: 1, 2, 3, 4, 5, and its panel shows how many a second. When one program keeps knocking at a blocked address without a pause, it says so

**Looks after itself**
- A part that keeps failing or has gone missing is built anew
- When DockFinder hangs or takes far too much memory, it is started afresh; after a crash it is back within seconds instead of standing frozen
- After several crashes in a row it starts carefully, without glass, live wallpaper and tray icons, and stays closed if that does not help
- The watcher is watched too. Preferences > Health shows what happened and when

**Repaired**
- The same error over and over no longer fills the log
- Apps from the Store have their proper name and icon also right after the start

## 2.2

**Real glass**
- The Dock, its labels, menus, panels and notices show what is really behind them, softened, with light on the edges, on every PC, even where Windows itself cannot blur
- **Clearness of the glass** and **Light on the edges** can be set in Preferences > Appearance; text gets as much backing as it needs to stay readable
- The picture behind a panel is only shown there. It is never saved or sent
- Rounder buttons, cards and fields, a softer shadow below the Dock, panels that fade in, a clearer Preferences window

**Repaired**
- The Dock no longer slips away while a file is held over it, and a file dropped beside the trash lands in front of it
- After Explorer restarts, the hidden taskbar and the space for bar and Dock come back by themselves
- Settings are read again when the file is busy, and are never taken for empty; a restart no longer meets the old watcher
- The bar no longer takes the colour of a window on another desktop, and stays quiet while the PC is locked
- A changed screen no longer brings the bar back over a game
- Launchpad: icons can be taken out of a folder, a touchpad turns one page at a time, new programs appear without a restart
- A second click closes the fan of a folder; at the top of the screen the fan opens downwards
- Several notices stand below each other instead of on top of each other
- Stage Manager leaves windows on other screens alone
- The microphone shortcuts show the microphone, not the speaker; the last step of the brightness slider is no longer lost
- Shift + click on an icon opens another window
- Much less work for the processor while nothing happens

## 2.1

**New**
- **Restart dock** and **Exit DockFinder** in the menu of the icon at the far left
- **Start with Windows**: one clear switch, and DockFinder comes back by itself after a crash
- **The bar takes the colour of a maximised window**
- **Every icon of the bar can stand on the left, in the middle or on the right**: drag it there with the mouse
- **Network speed** shows down and up, in two lines or one, in any text size; its panel shows what was used today on each network
- **SSD panel** with what was read and written today and right now
- **Free memory** with one click on the memory icon, or by itself above a limit
- **Microphone on the bar**, struck through while it is off; the same for Wi-Fi
- **12 or 24 hours** everywhere, with seconds if you like; the digital clock of the Dock shows them too
- **Icon packs, shapes, colours, seven Explorer icons and eight ready-made looks**
- **Movement**: the gear of the settings icon turns, the icon at the left of the bar moves like a wave; kind and speed can be chosen
- **Programs pinned to the taskbar** come into the Dock by themselves
- **Open several apps together** with one click
- **Dhaal and Satas** can be fetched from their GitHub page or right here, always after asking, and only if the checksum fits

**Repaired**
- An icon that is dragged along the Dock stays in your hand; before, only a gap was seen
- The Preferences window has an icon in the taskbar and in the Dock, so it can be found again after minimising
- Numbers on the bar no longer push their neighbours to the side
- The arrow of the hidden tray icons points to the left, where they come out; white and black tray icons are readable on every bar
- No jump of the network speed when a connection comes back, and no skipped second in the clocks

## 2.0 (25 December 2026)

The first version for everyone.

- **Dock** with magnification, live previews, folders, badges, trash, skins and icon themes
- **Menu bar** on which every icon can be moved, hidden and set up, and any height from 16 to 80 pixels
- **SSD temperature** on the bar, live, with warning colours and a notice when a drive gets hot
- **Ads blocked** on the bar, live from [Dhaal](https://github.com/mdsabithossainsami/Dhaal)
- **Launchpad**, **Control Centre**, **Stage Manager**, **Search** with a calculator, hot corners and shortcuts
- **Genie** and two more effects for minimising windows
- Weather, lyrics, battery, music, CPU and memory, microphone and camera in use
- Light and dark, English and Bangla
- Import of settings from a MyDockFinder folder
- Everything that is changed in Windows is put back on exit, and after a crash too
