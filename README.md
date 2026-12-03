<p align="center"><img src="docs/icon.png" width="96" alt="osu!beatsnap icon"></p>

<h1 align="center">osu!beatsnap</h1>

<p align="center">Make practice difficulties of any osu! beatmap: change the speed (rate / BPM), HP, CS, AR and OD, then send the new difficulty straight back into osu! — <b>works with osu!lazer and osu! stable</b>.</p>

<p align="center">
  <a href="../../releases/latest"><b>⬇ Download the latest release</b></a>
</p>

---

## What it does

* **Rate / BPM changer** – speed a map up or slow it down (e.g. 0.8x, 1.2x, or "make it 240 bpm"). The audio is re-timed with SoundTouch, with or without changing the pitch.
* **Difficulty sliders** – HP, CS, AR and OD, with locks, AR/OD scaling with the rate, and a Hard Rock circle-size toggle.
* **Live star rating** for osu!standard maps.
* **Presets** – four saveable presets plus global hotkeys (`Ctrl+Shift+X` creates the map, `Alt+Shift+A/S/D/F` loads preset 1–4 and creates it).
* **Extras** – no spinners, high-quality mp3, and a cleaner for mp3 files that no generated difficulty uses any more.

## Using it with osu!lazer

lazer stores beatmaps in its own database, so osu!beatsnap works from an exported `.osz`:

1. In osu!lazer, export the beatmap as an `.osz` (in the editor: **File → Export → Export package**; or right-click the set in song select and choose **Export**). lazer puts it in its `exports` folder.
2. In osu!beatsnap click **Open .osz / .osu** (or drag the `.osz` onto the window, or use *More! → Open Map File*). Pick the difficulty if the set has several.
3. Change the rate / settings and press **Create Map**.
4. The new `.osz` opens automatically and lazer imports it — the new difficulty shows up next to the original.

You can also start it with a file: `osu-beatsnap.exe "C:\path\to\map.osz"`.

## Using it with osu! stable

Start osu!, go to song select and pick a map — osu!beatsnap follows your selection automatically. Set your Songs folder once with the **Songs Folder** button if it is not detected.

## Install

There is no installer: download **`osu-beatsnap.exe`** from [Releases](../../releases/latest), put it anywhere (desktop, a USB stick…) and run it. That one file is the whole app.

Requires Windows 10/11 (x64) with .NET Framework 4.8 (already part of Windows 10 1903+ and Windows 11). Presets and settings are kept in `%LOCALAPPDATA%\osu-beatsnap`; on first start the exe also unpacks its helper files (audio encoder, soundstretch, oppai) there. To remove the app, delete the exe and that folder.

## Build from source

```
dotnet build OsuBeatsnap.sln -c Release
dotnet test  OsuBeatsnap.sln -c Release
src\OsuBeatsnap.App\bin\Release\net48\osu-beatsnap.exe
```

Needs the .NET SDK 8 and the .NET Framework 4.8 targeting pack (installed with Visual Studio's ".NET desktop development" workload). Every push is built and tested on Windows by GitHub Actions, which also builds the portable single-file exe, runs its self-test (`osu-beatsnap.exe --selftest <folder>`) from an empty folder, and publishes it as the release for the version in `src/OsuBeatsnap.App/version.txt`.

To build the portable exe yourself (after the normal build): `dotnet build src/OsuBeatsnap.App -c Release -p:Portable=true -p:PortableSource=<full path of src\OsuBeatsnap.App\bin\Release\net48\> -o out`

A preview of the UI without osu! running: `osu-beatsnap.exe --demo` (`--state ready|notready|error|empty|generating`, `--expanded`).

## Credits

osu!beatsnap is a rebuild of the behaviour of [osu-trainer](https://github.com/FunOrange/osu-trainer) by FunOrange (MIT). It uses oppai-ng, SoundTouch, NAudio and OsuMemoryDataProvider — see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

osu!beatsnap is a fan-made tool and is not affiliated with or endorsed by ppy Pty Ltd. "osu!" is a trademark of ppy Pty Ltd.

## License

[MIT](LICENSE)
