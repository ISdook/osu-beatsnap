**osu!beatsnap** — change the rate/BPM, HP, CS, AR and OD of any osu! beatmap and play the new difficulty right away, in **osu!lazer** or osu! stable.

### Download
**`osu-beatsnap.exe`** below is the whole app — portable, no installer, nothing to unzip. Put it anywhere and run it.
Needs Windows 10/11 x64 (with .NET Framework 4.8, already part of Windows). The **Update** button in the title bar keeps it up to date.

### Features
- **osu!lazer, press and play:** pick a map in lazer's song select (it is followed automatically through a built-in, hidden [tosu](https://github.com/tosuapp/tosu)), change the settings, press **Create Map** — the new difficulty is added to the **same set** in lazer straight away.
  - A backup of lazer's database (`client.realm`) is saved to `%LOCALAPPDATA%\osu-beatsnap\lazer-backups` before every change (newest 5 kept).
  - osu!beatsnap only writes to the exact lazer database format it was tested with; otherwise it falls back to lazer's "Edit externally".
- **osu! stable:** follows your song-select choice; Create Map imports the new difficulty into the same set.
- Rate / BPM changer (pitch kept or changed), HP / CS / AR / OD with locks and AR/OD scaling, Hard Rock circle size, no spinners, high-quality mp3.
- Live star rating, 4 presets, global hotkeys (`Ctrl+Shift+X`, `Alt+Shift+A/S/D/F`).
- Open or drag in any `.osz` / `.osu` file.
- Log and crash reports: **More! → Open Logs**.
