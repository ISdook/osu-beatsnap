# BUILD_NOTES – deviations, limits and open verification items

> Developer notes from the original rebuild. Since then the project was renamed to **osu!beatsnap**, an *Open .osz / .osu* workflow for osu!lazer was added (`src/OsuBeatsnap.Core/Import/MapFileImporter.cs`, deviation 18 below is addressed by it), and GitHub Actions builds and tests every push on Windows (`.github/workflows/build.yml`).

This file logs every place where the implementation differs from `02_SONNET_BUILD_PLAN.md` / `01_REPO_ANALYSIS.md`, the reason and the impact.
Nothing below is a stub: every control, formula and flow from the plan is implemented. The items under **"Not verified"** are things that could
not be executed in the Linux build sandbox and must be checked once on Windows.

## 1. How this was verified (and what that means)

* Sandbox: Linux, `dotnet` SDK 8, Mono 4.8 reference assemblies, `-p:SandboxStubs=true`, xvfb for the WinForms UI tests, a small xUnit-compatible
  runner (`tools/sandbox-verify/XunitShim`). Command: `bash tools/sandbox-verify/verify.sh [build|test|all]`.
* Result at hand-off: **0 errors, 0 warnings; Core.Tests 310/310; App.Tests 37/37.**
* On a real Windows machine use `dotnet build` / `dotnet test` (see `README.md`); the real `xunit` and NuGet packages are referenced there.

## 2. Not verified (needs one run on Windows)

| Area | What is unverified | Why |
|---|---|---|
| Star rating (`oppai.exe`) | The numeric results of the bundled `binaries\oppai.exe` were never produced in this sandbox. Parsing, the temp-file flow, timeouts and failure handling are unit-tested against a **fake `IProcessRunner`** with canned JSON. | Building / running the native oppai-ng source was blocked by the sandbox's security policy and was not retried or worked around. The shipped exe is the one from the original project. |
| Audio (`NAudio`, `NAudio.Vorbis`, `NAudio.Lame`) | Real decode → SoundTouch → LAME encode. The sandbox type-checks `NAudioCodec` against API stubs only. | NuGet packages are unavailable offline. If a signature differs on the real package the compiler will say so in that one file (`Audio/NAudioCodec.cs`). |
| osu! memory reader | `Platform.Windows/Detection/OsuMemoryProbe.cs` was written against `OsuMemoryDataProvider 0.10.3` from memory of its API and compiled against a stub. | Same. If the Windows build reports an error it is confined to this file. |
| Global hotkeys | `WH_KEYBOARD_LL` hook (`LowLevelKeyboardHookManager`). | Windows-only API; the matcher/presenter logic *is* tested. |
| Visual fidelity | Layout is tested for geometry and pixel samples under Mono/libgdiplus. Real Segoe UI / Comfortaa text metrics and DPI scaling were not seen. | Compare against `handoff/reference-gui.png` with `osu-trainer.exe --demo` on Windows. |
| GDI handle stability | The "no GDI leak while sliding" check from the QA list was not performed. | Needs Windows Task Manager. |
| osu! import | That osu! actually imports the generated `.osz` and plays the new mp3 (duration within ±50 ms). | Needs osu!. The `.osz` layout (forward-slash names, UTF-8, `.osu` + audio) is unit-tested. |

## 3. Deviations from the plan / analysis

| # | File(s) | Deviation | Reason | Impact |
|---|---|---|---|---|
| 1 | `Beatmaps/OsuBeatmapParser.cs`, `Beatmaps/BeatmapMutator.cs` | For `osu file format v5` and lower the "uninherited" flag is derived from the sign of the beat length (no 7th column). | Those files have no explicit flag. | Matches osu!'s own reader. |
| 2 | parser | `PreviewTime: -1` is kept as-is (not rescaled). | −1 means "unset" in osu!. | Preview point unchanged. |
| 3 | parser/writer | Unknown sections and unknown keys in known sections are preserved and written back. | Round-trip safety for Storyboard/`CustomUnknownKey`. | None visible. |
| 4 | `Editor/BeatmapEditorController.cs` | Unlocked `BpmRate` persists across map switches and settings restarts (`BeatmapEditor.cs:120-123, 415-417`); only `Reset()` resets `BpmRate` to `1.0`. | 1:1 parity with original rate-practice workflow. | As specified. |
| 5 | controller | Unlocking CS recalculates the star rating through diffcalc; locks are guarded so a locked value is never modified by a rate/HR change. | Plan section "lock rules". | As specified. |
| 6 | `Difficulty/DifficultyMath.cs`, `Editor/BeatmapEditorController.cs` | Hard Rock circle size is `CS × 1.3`, and the legacy `BeatmapEditor.cs:709` HR+Rate OD `× 1.4` (clamped `0..10`) quirk is kept. | Plan/analysis require 1:1 behaviour. | Identical to the original. |
| 7 | writer | Files are written UTF-8 **with BOM**; tag list is de-duplicated and `osutrainer` appended once. | Original behaviour + dedupe. | None. |
| 8 | `03_CARBON_QA_CHECKLIST.md` | Two QA values are wrong and were **not** followed: AR 5 @ 1.5x is 7.7 (the doc says 7.0), and AR 10.5 pre-DT @ (1/1.5) gives 9.3 (matches the doc). Tests assert the mathematically correct numbers. | Verified by the discrete 0..110 search in the plan. | Documented here only. |
| 9 | `Export/Mp3ManifestStore.cs` | The `modified_mp3_list.txt` line is also appended when an existing mp3 is **reused** for a new (mp3, osu) pair. | Otherwise the new .osu would be treated as orphaned later. | Slightly more manifest lines. |
| 10 | `Export/OszBeatmapExporter.cs` | With *No Spinners* the new difficulty is named `… nospin`, and the exporter refuses to overwrite the original `.osu`. | Avoids a name collision with the original difficulty. | New suffix visible in osu!. |
| 11 | exporter | The `.osz` is built in one pass from the whole beatmap folder minus replaced entries (no duplicate zip entries) and kept at `%TEMP%\osu-trainer\osz\<folder>.osz`; files older than 1 day are swept on the next export. | Reliable hand-off to osu!, no stale files. | Temp usage only. |
| 12 | `Persistence/AppPaths.cs` | User data lives in `%LOCALAPPDATA%\osu-trainer`; a legacy `userprofiles.txt` next to the exe is copied once. | Program Files installs are not writable. | `userprofiles.txt` format unchanged (68 lines). |
| 13 | `Persistence/FileSettingsStore.cs` | Settings are a plain `key: value` text file instead of the .NET `user.config`. | Portable, culture-proof, no config schema upgrades. | Old `user.config` values are not migrated. |
| 14 | `Detection/OsuSongsFolderResolver.cs` | Songs folder is auto-detected from `BeatmapDirectory` in `osu!.<user>.cfg`, else `<install>\Songs`, only if none is configured. | The plan only says "detect from the process". | A configured folder always wins. |
| 15 | `Detection/OsuDetection.cs` | Nothing is cleared when osu! closes (the loaded map stays editable); events are suppressed for 5 s after osu! starts. | Avoids flicker / memory reads during startup. | None. |
| 16 | `Presenter/MainPresenter.cs` | Presets are saved on every Save/Rename **and** on close; settings on close and on every change. | Plan requirement (crash safety). | None. |
| 17 | App title | `version.txt` yields **"osu trainer 1.8.0"**; the reference screenshot shows an older `v1.5`. `--demo` uses the screenshot text for visual QA. | The title is data-driven from `version.txt`. | Edit `version.txt` (`current version: 1.5`) to get the exact screenshot title. |
| 18 | Whole project | **osu! stable vs. osu!lazer.** The plan (and `osu-trainer`) read the *stable* client's memory and Songs folder. The memory reader, Songs folder and `.osz` import therefore target **osu! stable**. Generated `.osz` files can still be imported into lazer manually (drag & drop), but live map detection does not work with lazer. | lazer has a different storage (Realm) and no stable-style process layout; no equivalent reader exists in the plan. | Project name says "lazer"; behaviour follows the plan. A lazer-specific detector would be a new feature. |

## 4. Project-specific notes

* C# is `LangVersion 10` on `net48` with an `IsExternalInit` polyfill (`build/Polyfills.cs`); `Nullable` enabled.
* Real NuGet packages: Core → `NAudio 2.0.1`, `NAudio.Vorbis 1.5.0`, `NAudio.Lame 2.0.0`; Platform.Windows → `OsuMemoryDataProvider 0.10.3`,
  `ProcessMemoryDataFinder 0.8.5`. The sandbox swaps these for stubs under `tools/sandbox-verify/Stubs` (never shipped).
* Culture: every number is read/written with `InvariantCulture` (tests run under de-DE, fr-FR, ar-SA).
