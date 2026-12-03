**osu!beatsnap** — change the rate/BPM, HP, CS, AR and OD of any osu! beatmap and send the new difficulty straight back into the game.

### Download
**`osu-beatsnap.exe`** below is the whole app — portable, no installer, nothing to unzip. Put it anywhere and run it.
Needs Windows 10/11 x64 (with .NET Framework 4.8, already part of Windows). From 1.1.0 on, the small **Update** button in the title bar updates it in place.

### What's new in 1.5.0
- **Press Create Map and play.** For osu!lazer maps the new difficulty is written straight into osu!lazer's database and appears in the **same set** right away — no editor, no "Edit externally", nothing to click in lazer.
- **Backup first, every time.** Before each change, a copy of lazer's database (`client.realm`) is saved to `%LOCALAPPDATA%\osu-beatsnap\lazer-backups` (the newest 5 are kept).
- **Safety checks:** osu!beatsnap only writes when lazer's database is the exact format it was built and tested for, and never changes lazer's database version. Otherwise (or on any error) it falls back to lazer's "Edit externally" and tells you why — see `More! → Open Logs`.
- Tested on every build against osu!lazer's own database code: lazer must see the new difficulty in the set, read it, reopen its database afterwards and be able to open a backup.

### What's new in 1.4.0
- **Create Map on an osu!lazer map always adds the difficulty to the same set** — the "separate set" option is gone. A small window tells you what to do in lazer:
  1. open the map in lazer's editor → **File → Edit externally**
  2. osu!beatsnap adds the difficulty by itself
  3. click **Finish editing and import changes** in lazer
- The edit is now also recognised when lazer re-saved the map (matched by artist / title / mapper), which is why it could wait forever before.
- **Log and crash reports**: `More! → Open Logs` opens `%LOCALAPPDATA%\osu-beatsnap\logs`. Errors are written to `crash-*.txt` with the recent log, and the app tells you instead of closing.

### What's new in 1.2.0
- **tosu is built in.** When osu!lazer is running, osu!beatsnap downloads the official tosu on first use, runs it hidden (no window, no dashboard, no overlay), keeps it up to date and closes it when you close the app. Maps you pick in lazer just load. Your own tosu is used instead if it is already running.
- **Create Map now goes to osu!lazer.** The new `.osz` is handed to lazer's own exe (instead of whatever Windows opens `.osz` files with, usually osu! stable), so the new difficulty is imported into lazer.
- **Rate box fixed:** the "Rate" label covered the number.
- **Update button is easier to see.**

### What's new in 1.1.0
- **No more lag with osu!lazer running.** lazer's process is also called `osu!`, and the app was scanning it with the osu! stable memory reader 50 times a second. lazer is now recognised and skipped.
- **Auto-detect in osu!lazer** through [tosu](https://github.com/tosuapp/tosu): while tosu is running, the map you pick in lazer's song select loads automatically.
- **Safe lazer import:** created difficulties are sent to lazer as their own set, so lazer never replaces the original set (1.0.0 kept the original set ID, which makes lazer delete the old copy on import).
- **Update button** in the title bar (checks GitHub, downloads and restarts).
- Cleaner look while no map is loaded (dark boxes + a hint instead of grey boxes).

### Using it with osu!lazer
- **Automatic:** run tosu (download it from its GitHub releases), then just pick maps in lazer.
- **Manual:** export a map as `.osz` (editor → File → Export → Export package) and drop it on the window.
