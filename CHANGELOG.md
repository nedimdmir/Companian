# Changelog

## 1.6.0 — 2026-12-27

- Add a window-relative auto-click target that follows the selected window when it moves.
- Stop and report when Windows rejects mouse input or the selected target window closes.
- Add French to the first-launch and Settings language selectors, with translations for navigation, clicker and common settings.
- Update the README with the new clicker workflow and language coverage.

## 1.5.2 — 2026-12-27

- Clarify that choosing a local installer queues it; users then start the selected install batch.
- Open interactive EXE installers visibly while keeping them at current-user permissions in no-admin mode.
- Explain that applications such as DaVinci Resolve, which require machine-wide administrator access, cannot be installed in no-admin mode.
- Improve retry feedback and avoid adding a non-standard `/CURRENTUSER` switch to NSIS installers.

## 1.5.1 — 2026-11-30

- Fix a crash on startup (`ArgumentOutOfRangeException` in `LoadSettings`): drop-down lists are now
  filled before saved settings are applied.

## 1.5.0 — 2026-11-27

- Show the language picker once for existing profiles when upgrading, with language names and
  instructions visible in multiple languages.
- Check winget availability off the UI thread with a short timeout to keep slower PCs responsive.
- Reduce duplicate first-run list work, pause cursor polling while minimized and add clearer card
  headings with a small brand accent.

## 1.4.0 — 2026-11-27

- Ask users to choose a language the first time the app starts and remember their selection.
- Keep the build output folder to a single `Companian.exe` for clear release downloads.

## 1.3.0 — 2026-11-27

- Refresh the interface with more spacious cards, a larger working area and coordinated navy/violet
  dark and light palettes.
- Improve global hotkey reliability: when F6 or F8 is already taken, try Ctrl+Alt+F6/F8.
- Fix machine-wide MSI launches so Windows can request administrator approval; a cancelled prompt
  is reported as a skipped install. Clarify installer file types and MSIX/APPX user scope.
- Reduce idle work by pausing cursor position updates while the app is hidden or another page is open.

## 1.2.0 — 2026-11-27

- Settings: add a one-time administrator setup that registers an on-demand, highest-privilege
  Task Scheduler task and creates a desktop shortcut to run it without another UAC prompt.

## 1.1.0 — 2026-11-27

- New **Bulk Install Manager** page. Tick programs from a catalog of 40 popular apps, search winget
  for any other package, or add your own .exe / .msi / .msix setup files; they install one after
  another in the background with per-program status and a live log. "Install for me only" uses
  winget's user scope and never lets an installer open a UAC prompt; programs that need admin
  rights are skipped and marked. MSI, Inno Setup and NSIS installers are detected and run silently.
  Save / load the list as `.json` to reuse it after reinstalling Windows.
- List columns now scale with the display DPI.
- Auto clicker: new "list of positions" mode. Queue any number of positions, each with its own
  button, single/double click and wait (ms) after the click; reorder, edit and remove steps.
  F8 adds the cursor position as a new step. Repeat the list a set number of rounds, for a
  duration, or forever. Save and load the list as a `.json` file; the list is also remembered
  between runs.

## 1.0.0 — 2026-11-27

First release.

- Auto clicker: cursor or fixed position, left/right/middle, single/double click,
  h/m/s/ms interval, count / duration / infinite modes, start delay, F6 / F8 global hotkeys.
- Shutdown timer: shut down, restart, sleep, hibernate, lock, sign out; countdown or a set time;
  quick picks; cancel window in the last minute; optional force-close.
- Keep awake: prevents sleep and screen-off, optional time limit and 1 px mouse nudge.
- Reminders: one-off or repeating on-screen notifications.
- Languages: Turkish, English, German, Spanish (switch at runtime).
- Dark and light themes, system tray, start with Windows.
- Per-user install and uninstall without administrator rights; portable use without installing.
