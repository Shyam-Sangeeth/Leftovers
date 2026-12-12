# Leftovers

<img src="Assets/logo-64.png" width="64" align="right" alt="">

A small Windows app that finds the folders apps leave behind when you uninstall them, and moves the ones you choose to
the Recycle Bin.

It looks at every folder directly inside:

- `AppData\Roaming`, `AppData\Local` and `AppData\LocalLow`
- `ProgramData`
- `Program Files` and `Program Files (x86)`

For each one it checks whether anything on the PC still uses it. Nothing is deleted until you tick a folder and
confirm.

<img src="docs/window.png" alt="The Leftovers window: the space the leftovers take, a bar of the space per group, and the list by group">

*With sample rows (`--demo`): the apps in it are made up.*

## Requirements

- Windows 10 or 11, with the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
- Administrator rights only for folders in `Program Files`, `ProgramData` and Windows' Temp folder: when you tick one,
  a **Restart as administrator** button appears.

## Download

Download `Leftovers-<version>-x64.exe` from the [latest release](https://github.com/Shyam-Sangeeth/Leftovers/releases/latest)
and run it. There is nothing to install: it's one file, and its settings live in `%APPDATA%\Leftovers` (see
[Its files](#its-files)). The file isn't signed, so Windows SmartScreen may stop it the first time; click
**More info**, then **Run anyway**.

## Using it

1. Open Leftovers. It scans at once, which takes a second or two; **Scan again** scans once more. The summary at the
   top shows how much space the folders left by uninstalled apps take, or "Nothing left behind" when there are none,
   and one bar with the space of each group worth a look, each in its own colour: leftovers in green, changed lately
   in amber, game saves in blue, and caches and temporary files in pink (lighter or darker shades to suit Windows'
   light or dark mode).
2. Read [The groups](#the-groups). Each group in the list has the same dot, with its number of folders and their size.
   Every folder shows its name over where it is, its size, when it last changed and why it is in its group (an
   uninstall entry has no size or date). Click a group's heading to fold its folders away, and again to show them;
   groups stay folded until you close Leftovers, also after a scan.
3. Tick folders: **Tick suggested** ticks only the "Left by uninstalled apps" group; **Untick all** clears every
   tick. The line at the bottom says how many folders you ticked and how much space they take.
4. Click **Move to Recycle Bin** (see [Moving to the Recycle Bin](#moving-to-the-recycle-bin)).

Also in the window:

- **Show folders in use** shows the In use group.
- **Export list** saves the whole list, every group with its reasons, as a text file.
- **Open folder** and **Ignore** (the buttons under the list) act on the selected folder.
- Right-click a row for **Open folder**, **Search the web for its name** (to find out whose a folder is; for an
  uninstall entry it searches for how to uninstall the program), **Properties**, **Copy path** and **Ignore**.
- When Leftovers runs as administrator, its title says "Leftovers (administrator)".

## The groups

1. **Left by uninstalled apps.** Nothing uses it and it hasn't changed for 30 days. **Tick suggested** ticks these.
2. **Not matched to an app, but changed lately.** Nothing found uses it, but it changed in the last 30 days, so it may
   belong to a portable tool or a program you just used. Check before ticking.
3. **May hold game saves.** Nothing uses it, but it has save files (`.sav`, `.sl2`, `.save`, `.savegame`, `.ess`,
   `.co2` and similar), a save folder (`SaveGames`, `Saves`, `SaveData` and similar), a folder named after a Steam
   account, or "save" in its own name, or it's in `LocalLow`, where games keep saves. Never ticked for you.
4. **Caches and temporary files.** Never ticked for you. Shader caches (NVIDIA's DirectX and OpenGL caches, AMD's,
   Windows' own), package downloads (pip, npm, Yarn, uv), downloads of Playwright's browsers and of ONNX Runtime, crash
   dumps, the Windows debugger's symbols, the font cache of programs built on fontconfig (KiCad, GIMP, Inkscape), and
   the Intel graphics driver's compiler cache. Safe to clear; the cost is a slower first start or a download the next
   time they're needed. npm's cache also holds the tools that `npx` runs, so a tool started with `npx` downloads itself
   again on its next start. Also one row per Temp folder (yours in `AppData\Local\Temp`, and Windows' own, which needs
   administrator rights to read): the files and folders in it that nothing changed for 7 days. Newer ones belong to a
   setup or an app at work and stay, and so does the Temp folder itself.
5. **Installed apps entries whose uninstaller isn't there.** Broken entries in Installed apps (see
   [How it decides](#how-it-decides)), with the uninstaller they point to. The program may still be on the PC, moved
   elsewhere. They're shown for reference and can't be ticked: Leftovers doesn't change the registry.
6. **Ignored by you.** Select a folder and click **Ignore** to keep it out of the suggestions from now on. To undo it,
   select it here and click **Stop ignoring** (the same button); Leftovers scans again to sort it.
7. **In use, shown for reference.** Hidden unless you tick **Show folders in use**, with what uses each one.

## How it decides

A folder counts as in use when any of these point into it or share its name:

- a program in **Installed apps** (Programs and Features): its name, its publisher, its install folder and the folders
  right inside it, its icon and its uninstaller;
- a Store app;
- an app installed just for you (`AppData\Local\Programs`);
- a running program, a service, or a program that starts with Windows;
- a folder on your `PATH`;
- a Start menu or desktop shortcut;
- an extension in VS Code or an editor built on it (VS Code Insiders, Cursor, VSCodium, Windsurf, Antigravity): its
  publisher, name, author and website, since extensions install tools of their own (GitLens puts the GitKraken CLI in
  `AppData\Local\GitKrakenCLI`);
- a folder directly inside it named after one of the above (`ProgramData\Logishrd` holds `LGHUB`, Logitech G HUB's);
- a folder known to belong to an app although its name doesn't say so, while that app is installed (`DMCache` is
  Internet Download Manager's).

Names match on word boundaries, so `Logi` matches *Logitech G HUB* but not *Unity Technologies*, and `IDM` matches
*Internet Download Manager* by its initials. Common words such as "Games" or "Studio" don't count. When in doubt a
folder counts as in use: a missed leftover costs some disk space, while a wrong suggestion could remove an app's data.

**It remembers what it saw.** Each scan notes which app every folder in use belongs to. When a later scan finds
nothing using a folder, its reason names the app that did: "Discord used it until 3 Dec 2026 and is gone now". A folder
last used by a program that was running at a scan stays in use while that program is still on the PC, since a portable
tool isn't always running. The memory only names owners; it never makes a folder a suggestion by itself.

**Broken uninstall entries are listed.** An entry in Installed apps whose uninstaller isn't where the entry says,
and whose install folder and icon aren't either, is listed in its own group: the program was moved to another folder
or deleted by hand, and Windows' **Uninstall** won't work for it. Its name still keeps folders in use, since a moved
program looks the same in the registry as a deleted one. An entry on a drive that isn't connected, or on a network
path, is never called broken.

**A folder it can't read all of counts as in use.** Without administrator rights some folders, mostly in
`ProgramData`, can't be read in full, so their size, last change and save files aren't known. Such a folder is never
suggested; its reason says Leftovers couldn't read all of it.

Folders of Windows, .NET and installers' caches (deleting those breaks repairing or uninstalling programs) are never
suggested, and neither is the anti-cheat that games share (EasyAntiCheat) or crash reporters shared by many apps
(Sentry): they're always in use, shown under In use with the reason "Part of Windows or shared by many apps".

## Moving to the Recycle Bin

**Move to Recycle Bin** asks first, listing what you ticked. Everything goes to the Recycle Bin, so you can restore it.
A folder too big for the Recycle Bin makes Windows ask before deleting it for good.

Folders in `Program Files` and `ProgramData` usually need administrator rights: when you tick one, **Restart as
administrator** appears. A folder a program is using stays, and the message afterwards says which ones stayed and
why. For a Temp row only its old files and folders go; any a program is using stay, and the row keeps them.

If you cancel Windows' question, Leftovers stops there, and the message afterwards lists every folder that wasn't
moved. A Temp row's files and folders are checked again just before moving: any that changed since the scan stay.

## Its files

- `%APPDATA%\Leftovers\settings.json`: the folders you ignored. Delete it to stop ignoring every folder.
- `%APPDATA%\Leftovers\history.json`: what each scan saw, the apps the folders in use belong to. Delete it to make
  Leftovers forget former owners.

If `settings.json` can't be read (after a hand edit, say), the line under the summary says so, since the folders you
ignored may then show as suggestions. Fix the file and click **Scan again**. If you ignore a folder before fixing it,
the unreadable file is kept as `settings.unreadable.json` before a new one is written.

## Building

Needs the .NET 10 SDK. There are no unit tests: check a change to the matching with `--scan` and read every group.

```powershell
dotnet build -c Release          # bin\Release\net10.0-windows\Leftovers.exe
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -o publish
                                 # publish\Leftovers.exe: the single file a release ships
```

Headless modes, for checking changes without opening the window:

```powershell
Leftovers.exe --scan report.txt            # what a scan finds, grouped, with the reasons. Read-only (it reads the
                                           # history but doesn't add to it).
Leftovers.exe --snapshot window.png ticked # draws the window off-screen after a scan, suggestions ticked
Leftovers.exe --snapshot window.png demo   # the same, with made-up apps' folders instead of the PC's (docs/window.png)
Leftovers.exe --snapshot window.png folded # the same, with the first group folded
Leftovers.exe --demo                       # the window with made-up apps' folders; moving and Ignore are off
Leftovers.exe --selftest result.txt        # moves test files of its own to the Recycle Bin (several at once, then
                                           # their folder)
```
