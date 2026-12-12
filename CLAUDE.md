# Leftovers

A WPF app (.NET 10, C#, Fluent theme) that finds folders left behind by uninstalled apps in AppData (Roaming, Local,
LocalLow), ProgramData and Program Files, and moves the ones the user ticks to the Recycle Bin. Made on 2026-12-09
after a manual clean-up, so it can be repeated. The README is the user documentation; keep it in step with the app.

## Commands

```powershell
dotnet build -c Debug
bin\Debug\net10.0-windows\Leftovers.exe --scan <report.txt>        # read-only: every folder, its group and reason
bin\Debug\net10.0-windows\Leftovers.exe --snapshot <png> [ticked] [demo] [folded]  # the window drawn off-screen, not activated;
                                                       # demo: made-up apps' rows (ShowDemoLeftovers); folded: first group;
                                                       # on an error: <png>.error.txt and exit code 1
bin\Debug\net10.0-windows\Leftovers.exe --demo                  # the real window with the demo rows on every scan;
                                                       # Move to Recycle Bin and Ignore off
bin\Debug\net10.0-windows\Leftovers.exe --selftest <result.txt>    # recycles test files of its own in Temp (several at once, then the folder)
```

There are no unit tests. Check a change to the rules with `--scan` on the real PC and read every group: the
**Leftover** group is what "Tick suggested" ticks, so a wrong entry there is the bug that matters. Check the window
with `--snapshot` rather than opening it (the user may be in a game). While the user's Windows session is
disconnected (`query user` shows "Disc", e.g. when they're on another device) WPF draws nothing and every snapshot is
blank: say so and check later, it isn't a bug.

## Layout

- `Scanning/Signals.cs`: what says a folder is in use, read once per scan: Programs and Features (name, publisher,
  install folder and the folders inside it, icon, uninstaller), Store apps (by their compound name, not single words),
  `AppData\Local\Programs`, running processes, services, Run keys, PATH, Start menu and desktop shortcuts. Every
  used path's folder names and program name become names too (`AddPathNames`): data folders are named after the
  install folder or the .exe ("LGHUB", "EADesktop"), not after the Programs and Features name. Since 2026-12-10
  also the extensions of VS Code and the editors built on it (`ReadEditorExtensions`: publisher, name, display name
  from `package.nls.json`, author, and the homepage/repository/bugs site name spelled as the extension's texts spell
  it, hosting sites like GitHub left out): extensions install tools outside the editor.
- **Broken uninstall entries** (since 2026-12-10, `Signals.IsBroken`/`Gone`): shown in Programs and Features, the
  uninstaller is a full path that is gone, and the install folder and icon are gone too. Their paths are gone, but their
  names and publisher still count as signals (a moved program looks the same: see below); they also become
  `Category.BrokenEntry` rows (Path = the registry key, never tickable, `IsFolder` false).
  msiexec uninstallers, a missing drive and network paths never count as broken, and a 32-bit entry's path is also
  tried under the other Program Files. On the real PC: one, Unity 6000.3.25f1, whose entry points to `D:\Unity Engine`;
  the editor is installed, moved to `D:\Unity\Engine` on 17 Oct. The first version (2026-12-10) dropped a broken
  entry's names and called the entry's program gone; the user saw Unity listed as uninstalled. So the names stay, and
  the text says the program may have been moved.
- `Scanning/History.cs` (since 2026-12-10): `%APPDATA%\Leftovers\history.json`, path -> owner, proof, last seen.
  `Classify` returns the owner (`AppName.Owner`, `UsedPath.Owner`) with each in-use reason; the window's scan records
  them (`--scan` only reads). A folder nothing uses now gets "<owner> used it until <date> and is gone now". `Proof`
  is set only for running programs (`UsedPath.Proof`, carried through `AddPathNames`): while that file exists the
  folder stays in use, and that result records no owner, so the date stays the one it was seen running. History must
  never move a folder towards the suggestions. Tested on 2026-12-10 with a temporary entry for each rule.
- **Temp rows** (since 2026-12-10, `Scanner.OldTempFiles`): `AppData\Local\Temp` and `Windows\Temp` are left out of
  the folder list and get one Cache row each, with the entries directly inside untouched for `TempAge` (7 days; a
  file's newer of write and creation time, a folder's newest file; `TempPartAge`, which leaves out a folder it can't
  read all of) as `Found.Parts`. `OnRecycle` moves only the parts (`RecycleParts`): each is checked again right before
  (`IsOldTempPart`, so one an app started using since the scan stays), all at once, then one by one if Windows
  stopped, and nothing more after a cancel (-1). The row keeps what stayed.
- **Row menu and Export** (since 2026-12-10): the ListView's ContextMenu (right-click selects the row;
  `OnRowMenuOpening` enables items), Search the web (Google, the name in quotes plus "folder in <location>"),
  Properties (`Native.ShowProperties`, `SHObjectProperties`), Copy path; Export list writes `Report.Text` (shared
  with `--scan`) for every row.
- These four came from a survey of Revo Uninstaller (portable, its help PDF and `lang\english.ini`, not its code) on
  2026-12-10; the user chose them, and asked for the temp files too. Left out on purpose: uninstalling apps, registry
  clean-up (later, with a `.reg` backup), browser and "tracks" cleaners, permanent delete.
- `Scanner.InnerMatch`: a folder counts as in use when a folder directly inside it (of the first 32, common words and
  short names skipped) matches an app.
- `Scanning/NameMatcher.cs`: name matching on word boundaries only (same name, one starting the other, a run of whole
  words, a shared distinctive word, initials). Substring matching made "Logi" match "Unity Techno**logi**es" and
  "Unity" match "Comm**unity**" (found in the first real scan).
- `Scanning/Rules.cs`: system folders never listed, rebuildable caches, common words, save-file markers.
- `Scanning/Scanner.cs`: the roots, measuring (4 folders at a time; skips links), save detection, and `Classify`.
  `Measure` walks one folder at a time without `IgnoreInaccessible`, so a folder it can't read sets
  `Measured.Unreadable`, and `Classify` makes such a folder In use ("couldn't read all of it"): before (found in a
  review on 2026-12-11) it looked empty and old and could be suggested. A candidate's measurement skips the caches
  that have rows of their own (`nestedCaches`), so `Local\NVIDIA` doesn't count DXCache and GLCache twice.
- `Native.cs`: `SHFileOperation` with `FOF_ALLOWUNDO` (Recycle Bin) and `FOF_WANTNUKEWARNING` (Windows asks before
  deleting a folder too big for the bin for good), and process paths.
- `Assets\`: the logo (since 2026-12-10, the user's pick of three ideas: a green folder with a bite out of its corner
  and two crumbs, over the summary bar's four colours, on a dark rounded tile). `logo.svg` is the design;
  `make-icons.ps1` draws it with WPF into `Leftovers.ico` (16 to 256 px; 16 px placed by hand on whole pixels),
  `logo-256.png` and `logo-64.png`. The .ico is the app's icon (csproj `ApplicationIcon`) and the window's.
- `MainWindow.xaml(.cs)`, `FolderItem.cs`, `Settings.cs` (`%APPDATA%\Leftovers\settings.json`: ignored folders).
  `Settings.Load` retries a locked file and sets `LoadError` for one it can't parse (it used to return empty
  settings silently, and the next save wrote over the user's list): the scan line warns, `OnScan` reloads it, and the
  first `Save` copies the old file to `settings.unreadable.json`. `Save` throws; `OnIgnore` catches and rolls back.
- **Ignore and moving** (`OnIgnore`, `OnRecycle`): Ignore changes the row at once; **Stop ignoring** saves and scans
  again, since the folder may be in use now and must not be tickable before it's classified. After a cancel,
  `OnRecycle` stops and lists every row it didn't try (`NotMoved`); a row whose folder is already gone (moved with a
  parent) just leaves the list.
- **The window** (redesigned 2026-12-10 with the unslop skill's process): a summary card (the leftovers' size and
  count, or "Nothing left behind", and one bar of the space per group worth a look, `UpdateSummary`), the list in a
  card with plain group headings (dot, title, "n folders · size" through `GroupSummary`), and the selection line.
  Groups are `GroupKey` records (order, title, category) and the `Rows` view sorts by category then size, so a group's
  title carries no number. The list doesn't use the Fluent Expander for groups: it drew its header over the first rows
  and left an empty band below. Rows need `GridView.GridViewItemContainerStyleKey` as the base of their style (the
  plain ListViewItem style shows the item's type name), and a column header style of our own drops the theme's, so
  Size is right-aligned with a TextBlock header. Colours are the theme's brushes, which follow light and dark mode,
  plus one colour per group (`GroupBrush0`-`3`, by `Category`: aqua-green, amber, blue, pink) in the bar, the legend
  and the group dots. They're the dataviz skill's reference palette, light- and dark-mode steps chosen by
  `ApplyGroupColours` from the window background and again on Windows' `UserPreferenceChanged`; its validator passed
  them on adjacent pairs for colour-blind and normal vision (violet next to blue failed, so caches are pink). Light
  mode's are under 3:1 on the card, which the legend's text labels make up for. Not the Windows accent: it can be any
  colour (on the user's PC a dark grey). The user found the first, all-grey version (green leftovers, greys for the
  rest) ugly on 2026-12-10. Icons are Segoe Fluent Icons. `Format.Size` keeps every value under 1,000 of its unit.
- **Folding groups** (asked for on 2026-12-10): the group heading is a `ToggleButton` (style `GroupHeading`) whose
  `IsChecked` hides the group's `ItemsPresenter` through a template trigger. The list makes its headings again on every
  regroup (scan, Show folders in use, Ignore), so the state lives in `folded` (a set of categories, for the window's
  life), set from `Checked`/`Unchecked` and read back in `Loaded`. Testing it: UI Automation doesn't expose a group
  heading (WPF's GroupItem peer lists only the rows), and a posted mouse click doesn't reach WPF (it reads the real
  cursor), so check with `--snapshot <png> [demo] folded`, which waits for the list to draw its groups before folding
  the first one.

## Rules

- **Err towards "in use".** A missed leftover costs disk space; a wrong suggestion deletes an app's data. When a
  matching rule is loosened, re-run `--scan` and read the Leftover group. What can't be known (an unreadable folder,
  an un-ignored folder before a scan) is never tickable as a suggestion.
- **Never delete without the user's tick and confirmation, and only to the Recycle Bin.** No permanent delete.
- **Game saves are never suggested.** New save markers go in `Rules.SaveExtensions` / `SaveFolderNames`.
- Keep `RenderMode.SoftwareOnly` (WPF's GPU path draws a blank window on the development PC, as in AudioDesk).
- WPF projects don't import `System.IO` implicitly: add `using System.IO;` where needed.

## Decisions (the user's, 2026-12-09)

- **Name:** Leftovers. **Deleting:** to the Recycle Bin only (chosen over permanent delete and a per-time switch).
- Started from a manual clean-up request ("delete all unused files left by uninstalled programs"); the user asked for
  an app instead of a one-off clean-up. Nothing has been deleted from the PC by Claude.
- WPF, .NET 10, Fluent theme, like the user's other apps, but its look is its own: on 2026-12-10 the user said it
  needn't follow the other apps' design. It keeps the standard Windows title bar. No tray icon, installer or update
  check yet.

## State on 2026-12-09

- Version 0.1.0. Builds clean (Debug and Release). A local git repo on `master`, **nothing committed yet** (commit
  only when the user asks).
- Checked on the real PC with `--scan` (about 1 s once the file cache is warm, 339 folders): Leftover 46 folders
  (9.1 GB, mostly `Local\WWE 2K25`'s 8.3 GB shader cache), changed lately 33, game saves 19, caches 13 (45 GB, of
  which NVIDIA's DXCache is 32 GB), in use 228. Every group was read by hand and the matching fixed until the
  Leftover group held only real leftovers.
- Real cases the rules were tuned on (keep them working): `Sandfall` (Clair Obscur's saves; matched through the folder
  inside its install folder), `LGHUB`/`lghub`/`LGHUBData` (G HUB's install folder name), `EADesktop`/`EA Desktop` (the
  EA app's .exe), `IDM` (initials of Internet Download Manager), `MSI` (exact), `steelseries-gg-client` ("SteelSeries"
  camelCase), `PotPlayerMini64`, `unityhub-updater`, Battle.net folders kept because a Battle.net service is still
  registered, `Nightreign` (`.co2` saves in a Steam-id folder), `ProgramData\dbg` (debugger symbols, a cache). Added on
  2026-12-10, when the user saw wrong flags: `GitKrakenCLI` and `gk` (GitLens's GitKraken CLI: homepage gitkraken.com
  spelled "GitKraken", initials "gk"), `ProgramData\Logishrd` (holds `LGHUB`), `Sentry` (shared, in `SystemNames`),
  `NEO` (Intel's driver compiler cache, in `Caches`), `Roaming\DMCache` (Internet Download Manager's:
  `Rules.KnownOwners`, in use only while the owner is installed). DMCache's owner was found by searching the running
  programs' files for the folder name: only `IDMan.exe` held it ("%s%sDMCache\%s", "%s\settings.bak",
  `CIDMCacheDatabase`), and its `settings.bak` was written at the second Windows began a restart, as IDM closed. Use the
  same search for the next folder whose owner isn't obvious. The same 237 folders before and after; only those six
  moved, none towards the suggestions.
- `--snapshot` works (the window drawn off-screen; the off-screen copy loses the window's 16 px margin, the real
  window doesn't). `--selftest` moved its test folder to the Recycle Bin (code 0).
- The user ran the app once (2026-12-09). Not yet tried by them: ticking, deleting, Restart as administrator, Ignore.

## State on 2026-12-10

- Still 0.1.0, unreleased, and still nothing committed: the user said to leave it uncommitted. Builds clean.
- `--scan` on the real PC (241 rows, about 2 s): no leftovers (the 46 of 2026-12-09 and most caches were gone by
  then; how isn't recorded), caches and temporary files 6 rows (737 MB, with the Temp row: 1 entry older than 7
  days), 1 broken uninstall entry (Unity, moved: see Layout), in use 232. `history.json` held 152 folders after the
  first window scan. No `settings.json` yet: nothing ignored.
- `docs/window.png` (the README's picture) is `--snapshot <png> demo` of the Release build: redraw it when the window
  changes. Since 2026-12-10 (the user asked for dummy names) the demo rows are made up (`ShowDemoLeftovers`:
  Lumenpad, Brightnote, Quillmate, TinyClip, Cobalt Racer; paths that don't exist), in every group, instead of the
  PC's own folders with a made-up group, so no real folder name shows and none can be acted on.
- Seen by the user: the redesign, the logo, folding, the colours, `--demo`, the Unity entry. Not yet tried by them:
  the row menu, Export list, moving the Temp row, ticking and deleting, Restart as administrator, Ignore. Clicks
  can't be automated (see Folding groups), so these need the user.
- Light mode and folding by keyboard are unchecked.

## State on 2026-12-11

- The README was reorganised for a new reader: Requirements, Download (since the 0.1.0 release on 2026-12-12), Using
  it (a walk-through, then the other buttons and the row menu), The groups, How it decides, Moving to the Recycle Bin,
  Its files, Building. Keep that order; a new button or group goes in Using it or The groups. Added what it had missed: **Untick all**, **Stop ignoring**, the
  full cache and save-marker lists, and that system folders show under In use rather than "never listed". The
  CHANGELOG's 0.1.0 now lists Untick all and Stop ignoring (both there since the first version).
- A code review (10 findings, all checked against the code) and the fixes: see `Scanner.cs`, Temp rows, `Settings.cs`
  and Ignore and moving in Layout. Checked: `--scan` before and after, with the same rows in the same groups (only
  `Local\NVIDIA`'s size changed, now Empty without its caches); `--selftest`; `--snapshot` with a bad path exits 1; a
  broken `settings.json` (a test file, deleted afterwards; the user has none) doesn't break `--scan`.
- Not checked yet, because these need clicks or a connected session: cancelling a move, Stop ignoring's rescan, the
  settings warning on the scan line, and snapshots (the session was disconnected, so they came out blank).
  `docs/window.png` still matches: the window's look didn't change.

## State on 2026-12-12

- First commit, pushed on the user's request to a new **public** repo, github.com/Shyam-Sangeeth/Leftovers (the
  user's choice), with a description and topics. The "nothing committed" notes above are history.
- **0.1.0 released** (tag `v0.1.0`), the user's request. The CHANGELOG's Unreleased section and the old unreleased
  0.1.0 were merged into one 0.1.0 entry, since no one had a build before. The asset is one framework-dependent
  single-file exe, `Leftovers-<version>-x64.exe` (about 330 KB; needs the .NET 10 Desktop Runtime), from the
  `dotnet publish` line in the README's Building. No MSI yet (see Not done yet). To release: bump `<Version>` in the
  csproj, add the CHANGELOG entry, publish, run `--scan` with the published exe, then tag and `gh release create`
  with the CHANGELOG entry as notes (ask the user first).

## Not done yet (ideas, none promised)

- Revo Uninstaller's other ideas, left out on 2026-12-10: uninstalling apps from Leftovers, browser and "tracks"
  cleaners, an autorun manager, permanent delete (against the rules).
- An MSI installer (WiX, like AudioDesk's `installer\`).
- Leftovers deeper than the top level: inside `AppData\Local\Programs`, `Documents\My Games`, `Saved Games`, and
  registry keys of uninstalled apps (`HKCU\Software\<vendor>`). Registry clean-up would need the same "err towards in
  use" care and a backup (.reg export) before deleting.
- A "Details" pane with what's in a folder (largest files), and sorting by column.
