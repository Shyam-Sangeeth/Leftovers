# Changelog

## 0.1.0 (2026-12-12)

The first release.

### What it does

- **Scans** every top-level folder in `AppData\Roaming`, `AppData\Local`, `AppData\LocalLow`, `ProgramData`,
  `Program Files` and `Program Files (x86)`, plus known caches and Temp folders (yours, and Windows' with
  administrator rights), with each folder's size and last change.
- **Decides what's in use** from installed programs, Store apps, per-user installs, running programs, services,
  startup entries, PATH and shortcuts, matching names on whole words (reasons read like "Matches GitKraken
  (VS Code extension GitLens — Git supercharged)"):
  - Extensions in VS Code and the editors built on it count as installed apps (their publisher, name, author and
    website): `GitKrakenCLI` and `gk` belong to the GitLens extension, through "GitKraken" and its initials.
  - A folder holding one named after an app counts as that app's: `ProgramData\Logishrd` holds `LGHUB`.
  - Folders whose name doesn't say whose they are, known to belong to an app, count as in use while it's installed:
    `Roaming\DMCache` is Internet Download Manager's.
  - `Sentry` (a crash reporter's id shared by the apps built with it) is always in use, and `NEO` (the Intel
    graphics driver's compiler cache) is a cache.
- **Remembers what it saw.** Each scan notes which app every folder in use belongs to
  (`%APPDATA%\Leftovers\history.json`). Once nothing uses a folder, its reason names that app: "Discord used it
  until 3 Dec 2026 and is gone now". A folder last used by a running program stays in use while that program is
  still on the PC (a portable tool isn't always running).
- **Broken uninstall entries.** An entry in Installed apps whose uninstaller, install folder and icon aren't where it
  says is listed in "Installed apps entries whose uninstaller isn't there" (never ticked). Its name still keeps
  folders in use: a program moved to another folder leaves the same entry.
- **Groups:** left by uninstalled apps (what **Tick suggested** ticks), changed lately, may hold game saves, "Caches
  and temporary files" (caches that rebuild themselves and old temporary files), "Installed apps entries whose
  uninstaller isn't there", ignored by you, and in use (hidden unless shown).
- **Old temporary files.** One row per Temp folder (yours, and Windows' with administrator rights) in "Caches and
  temporary files", with the files and folders nothing changed for 7 days. Moving it moves only those, never the
  Temp folder: each is checked again just before moving, and any that changed since the scan or that a program is
  using stay. Cancelling Windows' question stops there.
- **The window.** A summary at the top shows how much space the leftovers take, with one bar showing the space of
  each group worth a look, each group in its own colour (leftovers green, changed lately amber, game saves blue,
  caches pink, in shades for light or dark mode). Group headings have a matching dot, their number of folders and
  their size. Each folder shows its name over where it is; sizes line up on the right in one format ("96 MB",
  "4.0 MB", "< 1 KB", "Empty", with 1000 KB shown as "1.0 MB"). Buttons have icons, and the line at the bottom
  reads "3 folders ticked · 826 MB".
- **An icon:** a green folder with a bite out of its corner and two crumbs falling from it, over the summary bar's
  four colours, in the title bar, the taskbar and Explorer.
- **Groups fold.** Click a group's heading to fold its folders away and again to show them; a chevron shows which.
  Folded groups stay folded after a scan and when "Show folders in use" changes, until Leftovers closes.
- **A row menu:** Open folder, Search the web for its name, Properties, Copy path and Ignore.
- **Export list** saves the whole list, every group with its reasons, as a text file.
- **Tick suggested** ticks the leftovers group; **Untick all** clears every tick.
- **Move to Recycle Bin** after a confirmation; Windows asks before deleting a folder too big for the bin.
  **Restart as administrator** for `Program Files`, `ProgramData` and Windows' Temp folder. **Ignore** keeps a
  folder out of later suggestions, and **Stop ignoring** undoes it.

Ideas for the history, broken uninstall entries, old temporary files, the row menu and **Export list** were taken
from a look at what Revo Uninstaller does (its help and screen texts, not its code).

### Safety

- A folder Leftovers can't read all of without administrator rights is never suggested.
- **Stop ignoring** scans again before the folder can be ticked, as it may be in use.
- If `settings.json` can't be read, Leftovers keeps the file (copied aside) rather than overwriting the folders you
  ignored, and the scan line says so.
- Cancelling Windows' "delete for good?" question stops the move, and the message afterwards lists every folder that
  wasn't moved.

### For developers

- Headless `--scan`, `--snapshot` and `--selftest` for checking changes; `--scan` reads the history to name former
  owners, but doesn't write it.
- `--snapshot <png> demo` draws the window with made-up apps' folders in every group rather than the PC's (the
  README's picture, `docs/window.png`); `folded` folds the first group and regroups the list. When it fails it
  writes `<file>.error.txt` and exits with code 1.
- `--demo` opens the real window with the same made-up rows on every scan; **Move to Recycle Bin** and **Ignore**
  are off.
