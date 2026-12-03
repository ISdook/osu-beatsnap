# 02 — Sonnet Implementation Blueprint & Build Plan (`osu-trainer` 1:1)

**Primary Target Stack:** C# WinForms (`.NET Framework 4.8` x64 for 1:1 native parity with original repo, or `.NET 8.0-windows` WinForms if modernizing runtime—all interface contracts below are strictly decoupled so core engines remain pure C# and portable across WinForms/Avalonia/Tauri/Electron if a different UI shell is chosen).
**Source of Truth:** `handoff/01_REPO_ANALYSIS.md` (commit `c804554cea3f0482760db2bb36ecf7b37fc9e2a9` + `FsBeatmapParser` `58986c6b1d6f9d402d4818b0b2f5f6479eb5d91f`).

---

## 1. Target Solution & Folder Structure

```text
OsuBeatsnap.sln
├── src/
│   ├── OsuBeatsnap.Core/                     # Pure C# (no WinForms dependency, unit-testable)
│   │   ├── Models/
│   │   │   ├── BeatmapModels.cs             # GameMode, BeatmapDocument, TimingPoint, HitObject, BeatmapEvent, ColourSetting
│   │   │   ├── EditorModels.cs              # EditorState, BadBeatmapReason, EditorSnapshot, BpmSummary, StarRatingResult
│   │   │   ├── UserProfile.cs               # 17-field preset DTO
│   │   │   └── AppSettings.cs               # Persistent user config + HotkeyBindings
│   │   ├── Beatmap/
│   │   │   ├── IBeatmapParser.cs            # Parse(path) / Write(doc, path)
│   │   │   ├── OsuBeatmapParser.cs          # 1:1 v14 section parser/serializer (fixing SliderBorder bug)
│   │   │   ├── BeatmapMutator.cs            # SetRate, RemoveSpinners, ModifyMetadata, BuildOutputFilename
│   │   │   └── BpmCalculator.cs             # Dominant, Min, Max BPM exact decimal formulas
│   │   ├── Difficulty/
│   │   │   ├── DifficultyMath.cs            # AR/OD ms conversions, CalculateMultipliedAR/OD, Quantize, Clamp
│   │   │   ├── IStarRatingCalculator.cs
│   │   │   └── OppaiStarRatingCalculator.cs # Serialized oppai.exe runner with unique temp file & cancellation
│   │   ├── Audio/
│   │   │   ├── IAudioProcessor.cs
│   │   │   └── SoundStretchAudioProcessor.cs# NAudio + NVorbis -> WAV -> soundstretch.exe -> NAudio.Lame MP3
│   │   ├── Export/
│   │   │   ├── IBeatmapExporter.cs
│   │   │   ├── OszBeatmapExporter.cs        # Atomic .osu + .mp3 + .osz creation, ShellExecute, manifest update
│   │   │   └── Mp3ManifestStore.cs          # modified_mp3_list.txt read/append/orphan-scan/cleanup
│   │   ├── Persistence/
│   │   │   ├── IPresetStore.cs              # userprofiles.txt 4x17 line format (invariant culture)
│   │   │   ├── ISettingsStore.cs            # JSON or Properties.Settings wrapper
│   │   │   └── VersionConfigStore.cs        # version.txt reader/writer ("current version", "check for updates")
│   │   └── State/
│   │       └── BeatmapEditorController.cs   # Thread-safe state machine, coalescing async queues, all lock/toggle rules
│   ├── OsuBeatsnap.Platform.Windows/         # Windows-specific OS/process integrations
│   │   ├── Detection/
│   │   │   ├── IOsuDetector.cs
│   │   │   └── OsuMemoryDetector.cs         # OsuMemoryDataProvider + Process.GetProcessesByName("osu!")
│   │   └── Hotkeys/
│   │       ├── IGlobalHotkeyManager.cs
│   │       └── LowLevelKeyboardHookManager.cs # WH_KEYBOARD_LL (CapsLock-safe!)
│   └── OsuBeatsnap.App/                      # WinForms UI Shell (1:1 visual replica)
│       ├── Program.cs                       # Single-instance guard optional, InvariantCulture default, Comfortaa load
│       ├── Theme/
│       │   ├── ThemeColors.cs               # Exact palette from Colors.cs + Designer hex tokens
│       │   ├── ThemeFonts.cs                # Cached Comfortaa & Segoe UI Font instances (disposed cleanly)
│       │   └── ModeIconRenderer.cs          # Cached ColorMatrix mode icon tinting
│       ├── Controls/
│       │   ├── SongDisplay.cs               # 407x101 banner, aspect-fill crop, dim, diff pill, animated stars + glow
│       │   ├── OptionSlider.cs              # Rounded-cap track, hollow/filled thumb, hover 15->18px, wheel step
│       │   ├── OsuButton.cs                 # 60fps procedural 30-triangle rounded button, press shrink, subtext
│       │   ├── OsuCheckBox.cs               # 23x11 pill toggle, TextOnRight support, hover fill
│       │   ├── ToggleIconButton.cs          # Circular highlight + 10x10 lock/unlock icon
│       │   ├── AntiAliasedLabel.cs          # ClearTypeGridFit label
│       │   └── ScrollableTextBox.cs         # MouseWheel multiple-of-5 stepping + Space lock toggle
│       ├── Forms/
│       │   ├── MainForm.cs (+ Designer.cs)  # 427px frameless window (493/531/595/633 heights)
│       │   ├── HotkeyForm.cs (+ Designer.cs)# 321x217 frameless rebind modal
│       │   ├── RenameProfileForm.cs         # 166x59 TopMost cursor popup with MouseLeave dismiss
│       │   ├── SongsFolderForm.cs           # 453x98 folder picker modal
│       │   └── DeleteMp3sForm.cs            # 569x319 unused MP3 review/delete dialog
│       ├── Assets/                          # Embedded resources (exact specs below)
│       └── binaries/                        # oppai.exe, soundstretch.exe, libmp3lame.64.dll
└── tests/
    └── OsuBeatsnap.Core.Tests/               # xUnit/NUnit unit & integration tests
```

---

## 2. Asset Extraction / Recreation Plan

Every asset in `osu-trainer/resources/` must be copied verbatim from the source repo (respecting OFL / CC BY 4.0 attributions in `README.md`) OR recreated to exact pixel dimensions and alpha values if authoring clean-room:

| Asset | Target Spec | Extraction / Clean-Room Recreation Rule |
|---|---|---|
| `Comfortaa-Bold.ttf` | TrueType Bold font (OFL) | Bundle official Google Fonts `Comfortaa-Bold.ttf`; load via `PrivateFontCollection.AddMemoryFont` at startup. |
| `oof.ico` | Multi-res `.ico` (incl. `16×16`, `32×32`, `256×256`) | Pink gradient circle with white bold `"oof!"` text (from repo `resources/oof.ico`); rendered `16×16` at `(10, 10)` in `titlePanel`. |
| `lock-solid.png` | `16×16` 32bpp ARGB | FontAwesome `lock` solid glyph, closed shackle, `#FFFFFF` alpha `255`. |
| `unlock-solid.png` | `16×16` 32bpp ARGB | FontAwesome `unlock` solid glyph, right-lifted shackle, `#FFFFFF` alpha `128` (`50%` opacity). |
| `standard.png`, `taiko.png`, `catch.png`, `mania.png` | `48×48` 32bpp ARGB each | Pure white (`#FFFFFF`) osu! mode icons on transparent background; tinted at runtime via RGB `ColorMatrix` into `50×50` bitmap, drawn at `16×16`. |
| `glow.png` | `20×20` 32bpp ARGB | Soft radial white gradient (`#FFFFFF`, max alpha `~15..30` fading to `0` at edges) placed behind mode icon when `Stars >= 6.5`. |
| `nobg.png` | `420×100` 32bpp ARGB | Solid `#7F7F7F` background with centered muted dark-gray (`#5A5A5A`) `"no background"` label. |
| `hotkey.wav` | PCM WAV audio | Short confirmation chime played via `SoundPlayer` on global hotkey trigger. |
| Triangle Button Texture | **NO static bitmap!** | Procedurally rendered at 60fps in `OsuButton.cs` (`30` upward-drifting isosceles triangles, `Size ∈ [20, 60)`, 25-shade `ControlPaint.Dark`..`Light` `0.01f` palette, `r=4` clip). |

---

## 3. Exact Interface Contracts

### 3.1 `IBeatmapParser` & `BeatmapDocument`
```csharp
public interface IBeatmapParser
{
    BeatmapDocument ParseFile(string path);          // Throws or sets Valid=false on malformed/empty [General]
    void WriteFile(BeatmapDocument doc, string path); // UTF-8, header "osu file format v14", 8 sections in order
}
```
- Must preserve immutable original AST (`Original`) alongside mutable working copy (`Working`) so repeated `SetRate(r)` calls ALWAYS scale from original timestamps/beatLengths (zero cumulative drift!).
- All numeric parsing and formatting MUST pass `CultureInfo.InvariantCulture`.

### 3.2 `IStarRatingCalculator`
```csharp
public readonly record struct StarRatingResult(decimal Stars, decimal AimStars, decimal SpeedStars, bool Success);

public interface IStarRatingCalculator
{
    Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct);
}
```
- Writes a **snapshot clone** of `beatmap` to a temp file (serialized via `SemaphoreSlim(1, 1)` or unique temp path in `Path.GetTempPath()`), invokes `binaries/oppai.exe "<path>" -ojson`, parses JSON (`errstr == "no error"`), deletes temp file in `finally`. Returns `(0, 0, 0, false)` for Taiko/Catch/Mania or errors.

### 3.3 `IAudioProcessor`
```csharp
public sealed record AudioProcessRequest(
    string InputFilePath,
    string OutputFilePath,
    decimal EffectiveMultiplier,
    bool ChangePitch,
    bool PreDoubleTime,
    bool HighQualityMp3);

public interface IAudioProcessor
{
    Task ProcessAsync(AudioProcessRequest request, CancellationToken ct);
}
```
- Supports `.mp3` (`Mp3FileReader` -> PCM) and `.ogg` (`VorbisWaveReader` -> 16-bit PCM); throws `NotSupportedException` for other extensions.
- Formats `-tempo=` and `-pitch=` using `CultureInfo.InvariantCulture` (NEVER system locale!).
- Writes to temp output file first, then moves/replaces target; cleans up all temp files in `finally`.

### 3.4 `IOsuDetector`
```csharp
public enum OsuScreenStatus { Unknown, SongSelect, MultiplayerRoom, MultiplayerSongSelect, Other }

public sealed record OsuDetectionSnapshot(
    bool IsOsuRunning,
    OsuScreenStatus ScreenStatus,
    string? DetectedSongsFolder,
    string? BeatmapFolderName,
    string? BeatmapOsuFileName);

public interface IOsuDetector : IDisposable
{
    OsuDetectionSnapshot Poll();
}
```
- Never throws when `osu!.exe` exits, is elevated (handle `Win32Exception` on `MainModule.FileName`), or memory signatures fail.
- Tracks `(FolderName, OsuFileName)` pair (not filename alone) to detect switches cleanly.

### 3.5 `IGlobalHotkeyManager`
```csharp
public interface IGlobalHotkeyManager : IDisposable
{
    void Configure(IReadOnlyList<Keys> hookedKeys); // [0]=CreateMap, [1..4]=Profile1..4
    void SetEnabled(bool enabled);                  // Hooked ONLY on SongSelect / Multiplayer screens
    event EventHandler<HotkeyEventArgs> HotkeyPressed;
}
```
- Must NOT bitwise-OR `Keys.CapsLock` into `KeyCode`!
- `CreateMap` MUST match `Hotkeys[0]` (NOT hardcoded `Keys.X`), with `Ctrl+Shift`; `Profile 1..4` match `Hotkeys[1..4]` with `Alt+Shift`.

### 3.6 `IPresetStore` & `ISettingsStore`
```csharp
public interface IPresetStore
{
    UserProfile[] Load();                   // Reads userprofiles.txt (4 x 17 lines); falls back to Profile 1..4
    void Save(UserProfile[] profiles);      // Atomic write (temp + replace) with InvariantCulture
}

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}
```

### 3.7 `BeatmapEditorController` (State/ViewModel Contract)
- Owns `EditorState` (`NOT_READY`, `READY`, `GENERATING_BEATMAP`), `BadBeatmapReason`, `OriginalBeatmap`, `NewBeatmap`, all 5 lock flags + locked values, `ScaleAR`, `ScaleOD`, `ForceHardrockCirclesize`, `NoSpinners`, `ChangePitch`, `HighQualityMp3s`, `BpmRate`, `StarRating`, `UserProfiles[4]`.
- Emits 4 observable events matching the original architecture: `StateChanged`, `BeatmapSwitched`, `BeatmapModified`, `ControlsModified`.
- Uses `CancellationTokenSource` / latest-wins coalescing for `RequestBeatmapLoad(path)` and `RequestDiffCalc()` (no unbounded `List` growth, no race on `NewBeatmap` mutation during diffcalc).
- Wraps `GenerateBeatmapAsync()` in `try/finally` so `State` ALWAYS returns to `READY` even if audio/ZIP/ShellExecute throws.

---

## 4. Strict Phased Build Order & Acceptance Checks

### Phase 1: Project Scaffold, Theme Tokens, Custom Controls & Static 1:1 UI
**Scope:**
1. Create solution + projects (`Core`, `Platform.Windows`, `App`, `Core.Tests`) and bundle assets (`Comfortaa-Bold.ttf`, `oof.ico`, lock/unlock PNGs, 4 mode PNGs, `glow.png`, `nobg.png`, `hotkey.wav`).
2. Implement `ThemeColors`, `ThemeFonts` (disposable cached fonts), and `ModeIconRenderer` (cached tinted icons).
3. Build all 7 active custom controls to exact pixel/color/behavior specs from `01_REPO_ANALYSIS.md` §3:
   - `SongDisplay` (with cover aspect-fill crop, `ARGB(100,0,0,0)` dim, difficulty pill `r=14`, star pill `r=11`, `>=6.5★` glow + white text + dark mode icon, 30fps star ease animation).
   - `OptionSlider` (`Thickness=4`, `#241B2F` round-cap track, `15px->18px` hollow/filled thumb, 1px hairline stroke `#8080FF -> #F0F0FF/#FFFFFF`, drag-from-thumb-only, wheel step, hidden thumb when disabled).
   - `OsuButton` (60fps 30-triangle upward drift, 25-shade `0.01f` palette, `r=4` clip, hover white overlay `0..48`, press shrink `1.0 -> 0.95`, `Subtext` `7pt` at `offsetY=37`).
   - `OsuCheckBox` (`23×11` pill `r=5`, `2px` border `#FF66AA`, hover `#FFDDEE` / unchecked fill `ARGB(172,192,22,123)`, `TextOnRight` support).
   - `ToggleIconButton` (`20×21` / `21×21`, `10×10` lock/unlock icon, `ARGB(32,255,255,255)` circular highlight when checked/hovered).
   - `AntiAliasedLabel`, `ScrollableTextBox` (`ScrollValue=5`, `Space` lock toggle).
4. Assemble `MainForm` (`427px` wide frameless, exact coordinates & 4 state heights `493`/`595`/`531`/`633`, `More!` drawer `extrasPanel` with all 6 controls, `SongsFolderButton` in `BottomPanel`) + the 4 sub-forms (`HotkeyForm`, `RenameProfileForm`, `SongsFolderForm`, `DeleteMp3sForm`).

**Phase 1 Acceptance Checks:**
- [ ] Window size in `READY` collapsed state is **exactly `427 × 531 px`**, matching `osu-trainer/images/gui.png` pixel-for-pixel when loaded with mock data (`CANDYYYLAND`, `tofubeats`, `Boxart Wongline: FOREVER`, `7.63★`, `HP 5`, `CS 3.4`, `AR 10` locked green, `OD 10` green, `Rate 1.10`, `Old BPM 160 (40 - 160)`, `New BPM 176` locked red `(44 - 176)`, 4 presets, `▶ More!`, `Reset`, `Create Map / Ctrl+Shift+X`).
- [ ] `HP`/`CS` slider tracks end `25px` left of `AR`/`OD` slider tracks so value `10` aligns vertically across all 4 rows.
- [ ] Clicking `▶ More!` toggles to `▼ Less` and expands height by `102px` (`531 -> 633` in `READY`, `493 -> 595` in `NOT_READY`), revealing `#1F1D2C` panel with all 6 controls at exact coordinates.
- [ ] Zero GDI handle growth over 60 seconds of idle 60fps `OsuButton` animation (verified via Task Manager GDI Objects column).

---

### Phase 2: `.osu` Parser/Writer, Difficulty/Rate/BPM Math & Star Rating Engine
**Scope:**
1. Implement `OsuBeatmapParser` handling all 8 `.osu` sections, v5 6-field timing points, missing `ApproachRate` fallback (`AR = OD`), quote-aware CSV, `SliderBorder` preservation, and UTF-8 v14 serialization.
2. Implement `BpmCalculator` (`Bpm`, `MinBpm`, `MaxBpm` with uninherited-only duration weighting) and `BeatmapMutator` (`SetRate`, `RemoveSpinners`, `ModifyMetadata`, `NormalizeText`).
3. Implement `DifficultyMath` (`CalculateMultipliedAR` with discrete `0..110` step search, `CalculateMultipliedOD` with `Math.Round` banker's rounding, `Quantize`, `Clamp`).
4. Implement `OppaiStarRatingCalculator` with serialized `oppai.exe` invocation and graceful `(0,0,0)` fallback for non-standard modes.
5. Implement `BeatmapEditorController` state machine with full lock/toggle/slider precedence and `NewMapIsDifferent()`.

**Phase 2 Acceptance Checks:**
- [ ] Unit tests verify `CalculateMultipliedAR` and `CalculateMultipliedOD` against golden values across rates `0.5x`, `0.75x`, `1.0x`, `1.10x`, `1.5x`, `2.0x` and boundary AR/OD `0`, `5`, `9.5`, `10`, `11`.
- [ ] Unit tests verify `BpmCalculator` on single-BPM, variable-BPM (sv + multiple red lines), and empty/0-hitobject maps.
- [ ] Round-trip `.osu` parse -> `SetRate(1.25)` -> `WriteFile` -> re-parse produces valid `.osu` with scaled `PreviewTime`, `Video`, `Break`, `TimingPoints` (uninherited `beatLength/rate`, inherited unchanged), `HitObjects` (circles/sliders/spinners/mania holds), `"osutrainer"` tag, and exact `Version` & filename format.
- [ ] `SetRate` rejects `multiplier < 0.1M` cleanly (reverts UI, no divide-by-zero).
- [ ] `OppaiStarRatingCalculator` returns exact star rating for osu!standard maps and `(0,0,0)` without crashing for Taiko, Catch, and Mania maps.

---

### Phase 3: Audio Tempo/Pitch Pipeline & `Create Map` `.osz` Generation
**Scope:**
1. Implement `SoundStretchAudioProcessor`: `.mp3` / `.ogg` decode -> temp WAV -> `soundstretch.exe` (`-quick -naa` when `!HighQualityMp3`, `-tempo=`, optional `-pitch=`) -> `LameMP3FileWriter` (`LAMEPreset.MEDIUM` vs `LAMEPreset.STANDARD`).
2. Implement `OszBeatmapExporter`:
   - `preDT` compensation (`AR > 10 || OD > 10`) slows export AR/OD/rate and audio tempo by `1/1.5M`.
   - Audio reuse check (`File.Exists(Path.Combine(songDir, exportAudioFilename))`).
   - `Mp3ManifestStore` (`<SongsFolder>\modified_mp3_list.txt`) append, `GetUnusedMp3s()`, `CleanUpManifestFile()`.
   - ZIP creation into `.osz` (handling existing entry replacement cleanly if regenerating same diff!) + `Process.Start` (`UseShellExecute = true`) + temp file cleanup (including removing `.osz` after handoff or keeping in temp dir).
3. Wire `GenerateMapButton_Click` (including fixed `AR > 10 || OD > 10` one-time DT alert), `Working...` disabled state, error dialog, and `try/finally` state recovery.

**Phase 3 Acceptance Checks:**
- [ ] Generating a `1.10x` map from `.mp3` and `.ogg` sources produces a playable `.mp3` with exact duration `origDuration / 1.10` (±50ms) and valid `.osz` that imports into osu! cleanly.
- [ ] Generating with `Change pitch = true` applies `-pitch = 12 * log2(effectiveMultiplier)` and appends `(pitch raised)` / `(pitch lowered)` to the MP3 filename.
- [ ] Generating a map with `AR = 10.5` or `OD = 10.5` triggers `preDT`, names audio `... withDT.mp3`, slows map & audio by `1/1.5x`, and shows the one-time DT notice dialog once.
- [ ] Re-generating a map with the same rate & pitch reuses the existing MP3 without invoking `soundstretch.exe` or LAME.
- [ ] Running under a comma-decimal OS locale (`de-DE` / `fr-FR`) produces identical `.osu` floats and SoundStretch arguments (`1.10`, NOT `1,10`).

---

### Phase 4: Live osu! Detection, Global Hotkeys, Presets, Settings & Full Wiring
**Scope:**
1. Implement `OsuMemoryDetector` polling `osu!.exe` process, `Songs` folder auto-detection (with `try/catch` for access denied), `OsuStatus` screen detection, and `(FolderName, OsuFileName)` beatmap switching.
2. Implement `osutrainer`-tagged map auto-resolution (loading original non-`osutrainer` diff with matching `BeatmapID`, guarding `BeatmapID == 0` fallback).
3. Implement `LowLevelKeyboardHookManager`: hooks ONLY when on `SongSelect | MultiplayerRoom | MultiplayerSongSelect`; `Ctrl+Shift+{Hotkeys[0]}` triggers Create Map; `Alt+Shift+{Hotkeys[1..4]}` loads profile + triggers Create Map; plays `hotkey.wav`; CapsLock-safe.
4. Implement `IPresetStore` (`userprofiles.txt`, save on `Save`/`Rename` AND on close so crashes don't lose presets!), `Save` button `"Saved!"` 530ms color-fade animation, `RenameProfileForm` cursor popup, `HotkeyForm`, `SongsFolderForm`, `DeleteMp3sForm`, and `version.txt` `Check for updates` toggle.

**Phase 4 Acceptance Checks:**
- [ ] Launching with osu! closed starts in `NOT_READY` (`427×493`), shows `Songs Folder` golden button, disables sliders/toggles/action buttons.
- [ ] Selecting a map in osu! Song Select transitions to `READY` (`427×531`), populates banner/BPM/sliders/stars, hides `Songs Folder`, reveals 4 presets.
- [ ] Switching maps rapidly preserves locked HP/CS/AR/OD/BPM and `Scale AR`/`Scale OD`/`HR Circlesize` rules without stale overwrites or crashes.
- [ ] Global hotkeys work while osu! is focused (including when CapsLock is ON AND after rebinding Create Map away from `X`), and automatically unhook during gameplay.
- [ ] Presets, locks, hotkeys, and toggles persist across app restart.

---

## 5. Non-Negotiable 100% Parity Checklist

Sonnet **MUST NOT** redesign, simplify, or omit ANY of the following:
1. **Exact Theme & Geometry:** Frameless `427px` window, `#262335` body, `#241B2F` title bar & banner frame & slider tracks & `More!` bar, `#1F1D2C` `More!` drawer, `493`/`595`/`531`/`633` state heights, and shorter `HP`/`CS` slider tracks aligning value `10` vertically with `AR`/`OD`.
2. **Exact Fonts:** Embedded `Comfortaa-Bold.ttf` for labels, numeric boxes, BPM ranges, and checkboxes; `Segoe UI` for title bar, `SongDisplay`, preset buttons, `Save`/`Rename`, `More!`, `Reset`, and `Create Map` (+ `7pt` subtext).
3. **Procedural Triangle Buttons:** Live 60fps floating triangle animation on `profileButton1..4` (`MediumPurple`), `ResetButton` (`SteelBlue`), `GenerateMapButton` (`#C53383`), `SongsFolderButton` (`DarkGoldenrod`), and dialog buttons—NOT flat solid rectangles.
4. **Banner Visuals:** Cover aspect-fill crop, `ARGB(100,0,0,0)` dim, `1px` drop shadows, ellipsis-trimmed title, top-right rounded difficulty pill (`r=14`), bottom-right animated star badge (`r=11`, `ARGB(240,0,0,0)`) with `>=6.5★` white text + dark mode icon + `glow.png`, and `nobg.png` fallback.
5. **Stat Color Semantics:** `HP`/`CS` colored vs. original; `AR`/`OD` colored vs. **rate-scaled baseline** (`GetScaledAR`/`GetScaledOD`), turning **Magenta (`#FF00FF`)** when `> 10`; `New BPM` colored vs. `Old BPM`.
6. **Exact Lock & Toggle Visuals:** `ToggleIconButton` `ARGB(32,255,255,255)` circular highlight + `lock-solid`/`unlock-solid` icons; `OsuCheckBox` `23×11` pink (`#FF66AA`) pill outlines/fills with `TextOnRight` flipped inside `More!`.
7. **Exact `More!` Drawer Contents:** Only the 6 real controls (`Change pitch`, `No spinners`, `High quality mp3`, `Edit Hotkeys`, `Delete Unused MP3s`, `Check for updates`). Do NOT invent phantom controls (`Overlay`, `Force`, etc.).
8. **Exact Core Mechanics:** `preDT` 1.5x slowdown for `AR/OD > 10`, `"osutrainer"` tag + original-diff auto-resolution, `NewBpmTextBox` mouse-wheel step-by-5 + `Space` lock toggle, `SaveProfile` auto-lock-on-modified rule, and `modified_mp3_list.txt` orphan cleanup.
9. **Intentional Bug Fixes Over Original (Preserve UX, Fix Crashes/Corruption):**
   - Fix `CreateMapHotkeyHandler` to honor `Hotkeys[0]` instead of hardcoded `Keys.X`.
   - Fix `globalKeyboardHook` CapsLock bitmask corruption.
   - Fix `ApplyBpmMultiplier` missing `return` when `multiplier < 0.1M`.
   - Fix `HighARODMessageShown` check to test `ApproachRate > 10M || OverallDifficulty > 10M`.
   - Fix `GenerateBeatmap` `try/finally` state reset, `CultureInfo.InvariantCulture` on background threads, `Colours.fs` `SliderBorder` drop, `Image.FromFile` lock leak, and GDI resource leaks.
   - Fix `ToggleCsLock` unlock to trigger `RequestDiffCalc()`, and guard lock clicks in `NOT_READY` state.
