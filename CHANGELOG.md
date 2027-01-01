# Changelog

## 1.8.2 — 2027-01-01

- Fix crash (`ArgumentException`) when switching dark/light theme while a reminder `ToastForm` or shutdown `WarningForm` is open.
- Fix Web Drop "Copy" button on mobile HTTP (add `<textarea>` + `execCommand('copy')` fallback when `navigator.clipboard` is unavailable).
- Fix Web Drop inside restricted mobile QR webviews that block cookies by sending `X-Drop-Key` on API/upload requests and `?k=` on download links.
- Accept the `companian_auth` session cookie on `POST /web/prepare` and `POST /web/text` so users do not have to re-enter the PIN after refreshing the page.
- Remove the 250 ms blocking read loop at the end of `DropServer.HandleClient` to free client slots immediately.
- Enforce `MaxFilesPerSession` (200) on LocalSend v2 `prepare-upload` requests.
- Only bind the UDP multicast discovery socket when `EnableLanDiscovery` is enabled, and start/stop it dynamically when toggled.
- Atomically reserve `.part` filenames on upload to avoid concurrent filename collisions, and clean up stale `.part` files older than 24 hours on server start.
- Add HTTP fallback for `DropServer.SendText` to match `SendFiles` on manual IP peers.
- Fix sidebar list initial height so menu items never overlap the footer label.
- Update clicker button, tray menu, status, hints, and settings hotkey labels dynamically when custom hotkeys are chosen.
- Preserve Drop server startup errors and early log entries when the AirDrop page has not been opened yet (show `ERROR` badge instead of getting stuck on `STARTING`).
- Fix `ManualResetEvent` disposal race/leak in `PromptIncomingTransfer` and show the incoming transfer dialog cleanly when the main window is hidden in the tray.
- Prevent duplicate manual trusted contacts, disable click-position controls in keyboard mode, remember the last `.json` folder in sequence Open/Save dialogs, and unify the single-instance mutex between normal and elevated launches.

## 1.8.1 — 2027-01-01

- Fix a startup crash (`ArgumentOutOfRangeException`) caused by `Load*Settings()` setting `ComboBox.SelectedIndex` before `EnsurePageBuilt()` populated ComboBox items.
- Make the sidebar navigation list scrollable and anchored between header and footer so all 7 entries stay visible across DPI scales.
- Rename the File Drop sidebar entry to **AirDrop / Paylaşım** (`AirDrop / File Drop`, `AirDrop / Freigabe`, `AirDrop / Compartir`, `AirDrop / Partage`) so it is immediately recognizable.
- Add a full `MainForm` UI smoke test to `tests/RunTests.cs` covering all 7 pages, all 5 languages, and both themes.

## 1.8.0 — 2026-12-30

### Security hardening
- Close LocalSend name-spoofing bypass in `ContactsOnly` mode: strictly match cryptographic certificate fingerprints.
- Add QR access key (`?k=<random>` + `HttpOnly; SameSite=Strict` cookie) and `Origin`/`Host` CSRF verification to Web Drop.
- Replace Web Drop wildcard upload tokens with per-file single-use tokens, enforce approved filename/size limits (`413`), check free disk space (`507`), and write NTFS `Zone.Identifier` (Mark-of-the-Web) on received files.
- Add per-IP PIN brute-force lockout (`429` after 5 wrong attempts), constant-time comparisons, `POST /web/auth` cookie auth (no PIN in URLs), and DPAPI encryption for stored PIN (`settings.ini`) and TLS certificate password (`drop-cert.key`).
- Fix SSRF/endpoint validation in multicast discovery and `/register` (`http`/`https` only, ports `1024–65535`, private LAN IPv4 only, 10 s reply cooldown).
- Pin peer TLS certificate SHA-256 fingerprint on outgoing HTTPS transfers when known.
- Add DoS protections: max 16 concurrent TCP clients, max 64 HTTP headers, serialized incoming transfer prompt (`429` when busy), per-session cancellation, and Windows reserved filename sanitization (`CON`, `PRN`, `AUX`, `NUL`, `COM1–9`, `LPT1–9`).
- Fix MSIX/APPX PowerShell command injection in `Setup.cs` (pass package path via `$env:COMPANIAN_PKG_PATH`) and warn when importing setup `.json` lists containing local installers.
- Warn before creating an elevated scheduled task pointing to a user-writable folder (`ElevatedShortcut.IsUserWritableLocation`).

### Performance (low-end PC optimization)
- True lazy page construction: only the sidebar and active landing page are built on startup.
- Zero `powershell.exe` spawned at startup (Hotspot queried only when opening File Drop).
- Smart `secondTimer`: stops completely when no shutdown timer, keep-awake, or reminders are active (0% idle CPU).
- Cached GDI brushes/pens inside `Theme` (with proper `Dispose()`) to eliminate per-frame allocations.
- Debounced responsive layout resizing and automatic narrow-window text box scaling.

### New features & fixes
- Drop: add **text/clipboard sharing** (PC ↔ Phone, Web Drop & LocalSend v2 `text/plain`), **Download All (.zip)** via built-in `ZipArchive`, QR key rotation, HTTP fallback for manual IP sends, accurate receive progress `%`, Web Drop `try/catch` + auto-unlock, and `NO_PROFILE` Hotspot messaging.
- Expand built-in `QrCode` generator to ISO/IEC 18004 Versions **1–9** (up to 230 UTF-8 bytes) with BCH(18,6) version info.
- Auto Clicker: add **random jitter (±ms)** and **keyboard key mode** (`Space`, `Enter`, `Tab`, `Esc`, `E/F/R`, `1–5`).
- Settings: add **customizable global hotkeys** (`F4/F6/F7/F9/F10` and `F8/F11/F12`) and on-demand **Check for updates**.
- Persist reminders in `%APPDATA%\Companian\reminders.json`.
- Localize all status badges and sidebar footer, and expand French translations.
- Add permanent security & regression test suite (`tests/RunTests.cs`) executed via `./build.ps1 -Test` in GitHub Actions.

## 1.7.0 — 2026-12-30

- Add **File Drop** (`nav_drop`): 100% local, direct file sharing with zero third-party servers or cloud dependency.
  - Direct **Windows Mobile Hotspot** toggle + **Wi-Fi QR code** so phones not on the same Wi-Fi/router can connect in one scan.
  - Zero-install **Web Drop & QR code** (plain HTTP mobile web app for iPhone, Android, Samsung, Huawei, Xiaomi browsers) with multi-file upload progress and downloadable shared files.
  - Local network auto-discovery and encrypted HTTPS file transfer (LocalSend v2 protocol compatible).
  - Full customization & privacy controls: device name, visibility (**Off / Everyone / Trusted contacts only**), trusted contacts list, approval policy (ask / auto for contacts / auto for everyone), optional PIN, save folder and drag-and-drop.
- Add pure C# built-in QR code generator (`src/QrCode.cs`) with no external dependencies.
- Redesign UI with responsive card layouts, proportional table columns, rounded corporate dark/light themes, double-buffered rendering, pill status badges and live sidebar activity dots.
- Improve startup & runtime performance: lazy-initialize Bulk Install catalog, sniff local installer EXEs on a background thread, and start Drop server asynchronously after first paint.
- Fix French `Lang.T` `IndexOutOfRangeException` crash on untranslated keys.
- Fix clicker window-target button label restoration and stop overwriting fixed X/Y coordinates.
- Fix `ElevatedShortcut` Task Scheduler registration on non-US locales by using locale-independent XML and clean up the task/shortcut during uninstall.
- Align `app.manifest` version (`1.7.0.0`) and README language count (5 languages).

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
