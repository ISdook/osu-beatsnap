# 03 — Carbon QA Verification & Parity Checklist (`osu-trainer` 1:1)

**Purpose:** Exhaustive visual parity, functional invariant, edge-case, and automated/manual verification protocol for Carbon to sign off on Sonnet's build against `osu-trainer` (`c804554`) and `osu-trainer/images/gui.png`.

---

## 1. Visual 1:1 Parity Checklist (Against Reference Screenshot `gui.png`)

### 1.1 Window Chrome & Dimensions
- [ ] Frameless window (`FormBorderStyle.None`), fixed width **`427 px`**, no resize border or maximize box.
- [ ] Collapsed `NOT_READY` height = **`493 px`**; Expanded `NOT_READY` = **`595 px`**.
- [ ] Collapsed `READY` height = **`531 px`** (matches `gui.png` `427×531`); Expanded `READY` = **`633 px`**.
- [ ] Title bar (`427×30`, `#241B2F`): `16×16` pink `oof!` icon at `(10, 10)`, white `Segoe UI 9.75pt Regular` title at `(30, 10)`, `45×30` minimize (`🗕`) & close (`✕`) buttons on right; close hover = `#E81123`, down = `#8B0A14`.
- [ ] Dragging `titlePanel` smoothly moves window; clicking elsewhere does NOT drag window and unfocuses text inputs.

### 1.2 Beatmap Banner (`SongDisplay`, `407×101` inside `TopPanel` padding `10`)
- [ ] Cover image scales to `width = 407`, vertically centered, cropped to `101 px` height, dimmed with `ARGB(100,0,0,0)`.
- [ ] Missing/unset background renders `nobg.png` (`#7F7F7F` `"no background"`); `NO_BEATMAP_LOADED` renders dimmed `#262335` with no pills.
- [ ] Top-right difficulty badge: `ARGB(128,0,0,0)` pill, radius `14`, right margin `5`, top `5`, `Segoe UI 12px Bold` white text with `1px` drop shadow.
- [ ] Song title: `Segoe UI 20.8px Bold` white with `1px` drop shadow, `X=5`, truncated with `...` (`EllipsisCharacter`) when exceeding `402 px`.
- [ ] Artist: `Segoe UI 14px Bold` white with `1px` drop shadow, `X=5`, `5 px` above bottom edge.
- [ ] Bottom-right star badge (`327, 74, 77×24`, `r=11`, `ARGB(240,0,0,0)`): hidden when `Stars <= 0` (incl. Taiko/Catch/Mania).
- [ ] Star color tiers verified: `<2.0` `#88B300`, `<2.7` `#66CCFF`, `<4.0` `#FFCC22`, `<5.3` `#FF66AA`, `<6.5` `#AA88FF`, `>=6.5` **white (`#FFFFFF`) text + `#17161C` mode icon + `20×20` `glow.png` behind icon** (exact match to `7.63` in `gui.png`!).
- [ ] Star number smoothly eases toward target at ~30fps when rate or CS changes.

### 1.3 Difficulty Sliders & Locks (`Middle1Panel`, `427×121`)
- [ ] Labels `HP`, `CS`, `AR`, `OD`: `Comfortaa 10pt Bold`, `#A79AE9` (`READY`) / `#888690` (`NOT_READY`).
- [ ] Numeric displays: `Comfortaa 11pt Bold`, centered, `0.#` format (`5`, `3.4`, `10`, `10.5`), `#262335` bg (`READY`) / `ControlDark` (disabled).
- [ ] Numeric value colors:
  - `HP`/`CS`: `#E0E0E0` equal to orig, `#72F1B8` lower, `#FE4450` higher.
  - `AR`/`OD`: `#E0E0E0` equal to `GetScaledAR/OD()`, `#72F1B8` lower, `#FE4450` higher, `#FF00FF` Magenta when `> 10`.
- [ ] `HP`/`CS` slider tracks (`0..10`, step `0.1`, width `266`) end `25 px` left of `AR`/`OD` slider tracks (`0..11`, step `0.1`, width `291`) so `10.0` lines up vertically!
- [ ] Slider tracks: `4px` `#241B2F` rounded caps; thumbs: `15px` hollow circle (`1px` `#8080FF` stroke), hover expands to `18px` (`#F0F0FF` stroke, `Hand` cursor), drag fills solid `#F0F0FF`; thumb hidden when disabled.
- [ ] Lock icons (`20×21`): unlocked = `50%` white open padlock (`unlock-solid.png`), no background; locked = `100%` white closed padlock (`lock-solid.png`) inside `ARGB(32,255,255,255)` circular highlight.

### 1.4 Rate, BPM & Pill Toggles (`middlePanel`)
- [ ] `Rate` box (`#241826`, `42×20`, `Comfortaa 11pt Bold`, `#E0E0E0`) shows `0.00` (`1.10`), synced with `BpmSlider` (`0.50..2.00`, step `0.01`, hover/drag stroke `#FFFFFF`).
- [ ] `Old BPM` (`#262335`, readonly integer) + `(min - max)` (`#5A5A86`, `Comfortaa 9pt Bold`, hidden when `min == max`).
- [ ] `New BPM` (`#241826`, editable integer, `#FE4450` higher / `#72F1B8` lower / `#E0E0E0` equal) + `BpmLockCheck` (`21×21`) + `(newmin - newmax)`.
- [ ] Right-side toggles (`HR Circlesize`, `Scale AR`, `Scale OD`): `Comfortaa 9pt Bold`, `#A79AE9`, `23×11` pill (`r=5`, `2px` `#FF66AA` stroke; transparent when unchecked, solid `#FF66AA` when checked, hover border `#FFDDEE`, unchecked hover fill `ARGB(172,192,22,123)`).

### 1.5 Presets, `▶ More!` Drawer & Bottom Bar
- [ ] 4 preset `OsuButton`s (`96×24`, `#9370DB` `MediumPurple`, animated triangles, `6px` gaps) + `Save` / `Rename` (`#5A5A86`, `Segoe UI 8.25pt`) hidden in `NOT_READY`, visible in `READY`.
- [ ] Clicking `Save` flashes `"Saved!"` white text with ~530ms smooth color fade back to `#5A5A86` `"Save"`.
- [ ] `▶ More!` (`427×20`, `#241B2F`, `#A79AE9`, `Segoe UI 6.75pt`) toggles to `▼ Less` and reveals `extrasPanel` (`427×102`, `#1F1D2C`) with exact 6 controls:
  - Left (`TextOnRight = true`, pill on left): `Change pitch`, `No spinners`, `High quality mp3`.
  - Right: `Edit Hotkeys`, `Delete Unused MP3s`, `Check for updates` (pill on right, always enabled).
- [ ] `BottomPanel`: `Songs Folder` (`#B8860B`, `407×28`) visible ONLY in `NOT_READY`; `Reset` (`130×61`, `#4682B4`) and `Create Map` (`271×62`, `#C53383`, subtext `Ctrl+Shift+X` in `#DDA0DD` `7pt`) disabled (`#241826` bg, `#888690` text) when `NOT_READY` or unmodified, `"Working..."` while generating.

---

## 2. Functional Invariants (Zero-Tolerance Rules)

1. **Valid osu! Beatmap Output:** Every generated `.osu` file must:
   - Start with `osu file format v14` (UTF-8) and load without errors in osu! (stable & lazer).
   - Preserve all 8 sections (including `[Colours]` `SliderBorder` and `SliderTrackOverride`, `[HitObjects]` slider curves/repeats/edgeSounds, `[TimingPoints]` kiai/effects/inherited SV lines).
   - Include `"osutrainer"` in `[Metadata] Tags:`.
   - Use exact `Version` naming: `{origVersion}[ {rate:0.##}x ({bpm:0}bpm)][ HP{v:0.#}][ CS{v:0.#}][ AR{v:0.#}][ OD{v:0.#}]`.
2. **Exact Audio Synchronization:**
   - Without `Change pitch`: audio duration scales to `origDuration / effectiveRate` (or `/ (effectiveRate / 1.5)` for `preDT`), pitch unchanged.
   - With `Change pitch`: audio duration matches above AND pitch shifts by `12 * log2(effectiveRate)` semitones.
   - Rate `1.00x` (within `±0.001`) with `AR <= 10 && OD <= 10`: MUST NOT re-encode audio; reuses original `AudioFilename`.
3. **Locale-Safe Float Parsing & Formatting:**
   - Under `de-DE`, `fr-FR`, `ru-RU`, `tr-TR` (comma decimal separator): `.osu` parsing, `.osu` writing, `userprofiles.txt` read/write, `soundstretch.exe` `-tempo=`/`-pitch=` CLI args, `Rate` input `"1.10"`, and `oppai.exe` JSON parsing MUST NEVER fail or emit commas (`1,10`).
4. **Unicode & Special-Character Path Safety:**
   - Beatmap folders, titles, artists, and audio files containing CJK/Cyrillic/accented characters, spaces, quotes, brackets, or dots (`feat.`) must load, display, encode, zip into `.osz`, and clean up without path truncation or mojibake.
   - Forbidden Windows filename characters (`" * \ / ? < > | :`) stripped from generated `.osu` filename via `NormalizeText`.
5. **No File Locks or Partial/Orphaned Temp Files:**
   - Loading a beatmap background MUST NOT keep the `.jpg`/`.png` file handle locked on disk (must clone into memory and dispose stream immediately).
   - Canceling or failing during `Create Map` or `CalculateStarRating` MUST NOT leave half-written `.osu`/`.mp3`/`.wav` temp files or leave the UI permanently stuck in `"Working..."` (`GENERATING_BEATMAP`).

---

## 3. High-Risk Bug Surfaces & Edge-Case Audit

| Risk Surface | Specific Failure Mode to Test | Expected Behavior |
|---|---|---|
| **osu! Closed / Updated / Admin** | osu! not running, osu! started AFTER osu-trainer, osu! closed mid-session, osu! running as Administrator, or memory signature mismatch after osu! patch. | No unhandled exception (`Win32Exception`, `NullReferenceException`); gracefully stays/transitions safely; `Songs Folder` manual override remains usable. |
| **Rapid Map Switching** | User holds Down arrow in osu! Song Select scrolling through 30 maps/second. | Coalescing queue cancels/supersedes stale loads & `oppai.exe` runs; final UI state matches the last selected map with zero stale title/cover/star overwrite. |
| **Rapid Slider Dragging** | Scrubbing `CSSlider` or `BpmSlider` rapidly back and forth. | No `IOException` collision on `temp.osu`; no `oppai.exe` zombie processes; final star rating matches final slider value. |
| **Lock / Toggle / HR Conflicts** | (a) Unlocking CS/HP/AR/OD in `NOT_READY`; (b) Enabling `HR Circlesize` then changing `Rate` or `OD`; (c) Locking `AR=10` then clicking `Scale AR`; (d) Original `CS=8.5` with `HR Circlesize` (`8.5 * 1.3 = 11.05`). | No NRE in `NOT_READY`; `Scale AR` clears `ArIsLocked`; `ARLock` clears `ScaleAR`; `CS` slider clamps cleanly without throwing; `Reset` clears locks/HR/rate while keeping `NoSpinners`/`ChangePitch`/`HighQualityMp3s`. |
| **Hotkey Conflicts & CapsLock** | (a) Rebinding Create Map from `X` to `G` and pressing `Ctrl+Shift+G`; (b) Pressing `Ctrl+Shift+X` or `Alt+Shift+A` with **CapsLock ON**; (c) Pressing hotkeys while playing a map (not Song Select); (d) Binding two profiles to the same key in `HotkeyForm`. | Rebound key triggers Create Map; CapsLock ON still fires hotkeys; hotkeys are unhooked during gameplay; `HotkeyForm` highlights conflicting profile key in Red and refuses duplicate. |
| **Non-Standard Modes (Taiko / Catch / Mania)** | Loading a Taiko, Catch, or Mania beatmap. | Taiko & Mania: `CS` and `AR` sliders/displays disabled; `Scale AR` ignored; `Version` omits `CS`/`AR` tags; star badge hidden cleanly (`oppai` returns error -> `0`). Catch: `CS`/`AR` enabled; star badge hidden cleanly. Mania `Hold` notes (`type & 128`) scale BOTH `time` and `endTime` properly. |
| **Legacy & Edge-Case `.osu` Files** | (a) v5 map with 6-field timing points & missing `ApproachRate`; (b) Empty map (`0` hit objects); (c) Map with `PreviewTime: -1`; (d) Selecting an already-generated `osutrainer` diff; (e) `BeatmapID: 0` unsubmitted map; (f) Corrupt `.osu` file. | (a) `AR` defaults to `OD`, timing parses; (b) `EMPTY_MAP` state (`"empty map"` badge, controls disabled); (c) `PreviewTime` stays `-1` or valid; (d) auto-loads original non-`osutrainer` diff; (e) doesn't crash; (f) shows `"failed to load beatmap"` without crashing. |
| **Audio Encoder Failures** | (a) Unsupported audio format (`.wav`, `.flac`); (b) Missing `soundstretch.exe` or `libmp3lame.64.dll`; (c) Missing audio file in song folder; (d) Rate `0` or `0.05` typed into `Rate` box; (e) `preDT` (`AR=10.5`) at `Rate=1.00`. | Clean error dialog, temp files cleaned up, UI recovers to `READY` (NOT stuck in `"Working..."`); rate `< 0.1` rejected & reverted; `preDT` at `1.00x` still generates `0.667x` `withDT.mp3`. |

---

## 4. Verification Procedures for Carbon

### 4.1 Build Verification
```powershell
# Clean restore + Release x64 build (or dotnet build for .NET 8)
msbuild OsuBeatsnap.sln /t:Restore,Rebuild /p:Configuration=Release /p:Platform="Any CPU"
# Verify runtime output layout:
# - osu-trainer.exe
# - binaries/oppai.exe, binaries/soundstretch.exe
# - version.txt
# - lib/ (including libmp3lame.64.dll, NAudio*.dll, OsuMemoryDataProvider.dll, etc.)
```

### 4.2 Automated Unit Test Suite (`OsuBeatsnap.Core.Tests`)
Carbon must run `dotnet test` / `vstest.console.exe` covering:
1. **`DifficultyMathTests`:**
   - `AR 9.0 @ 1.5x -> 10.3`, `AR 9.0 @ 1.0x -> 9.0`, `AR 5.0 @ 1.5x -> 7.0`, `AR 10.0 @ 1.5x -> 11.0`, `AR 10.0 @ 2.0x -> 11.0` (clamped), `AR 0.0 @ 0.5x -> 0.0` (clamped), `AR 10.5 @ 1/1.5x -> 9.3` (preDT inverse).
   - `OD 8.0 @ 1.5x -> 9.8`, `OD 10.0 @ 1.5x -> 11.0`, `OD 0.0 @ 0.5x -> 0.0`, tie-case banker's rounding verification.
   - `Quantize(1.104, 0.01) == 1.10`, `Quantize(1.106, 0.01) == 1.11`.
2. **`BpmCalculatorTests`:** Single TP, multi-TP weighted dominant BPM (verify longest-duration beatLength wins over first/last), inherited green lines ignored, empty hitobjects -> `0`.
3. **`OsuBeatmapParserTests`:** Round-trip standard, Taiko, Catch, Mania (with `Hold` notes), v5 (6-field TPs, no AR), `[Colours]` with `SliderBorder` & `SliderTrackOverride`, `[Events]` with `Background`/`Video`/`Break`/Storyboard, `RemoveSpinners()`, `SetRate(1.10)` repeated calls (no drift), UTF-8 Unicode metadata, and `NormalizeText`.
4. **`LocaleInvarianceTests`:** Run parser, writer, preset store, and SoundStretch arg builder inside a thread with `CurrentCulture = new CultureInfo("de-DE")`; assert zero commas in numeric fields/args.
5. **`EditorStateMachineTests`:** All 12 rows of the Lock/Toggle/Slider interaction matrix (`01_REPO_ANALYSIS.md` §6.2), `SaveProfile` auto-lock rule, `LoadProfile` order of operations, `NewMapIsDifferent()`, invalid rate `< 0.1` rejection, `preDT` metadata & audio naming.
6. **`Mp3ManifestStoreTests`:** Parse `relMp3 | absOsu`, multi-diff sharing 1 MP3 (deleted 1 diff -> MP3 NOT orphaned; deleted both diffs -> MP3 IS orphaned), `CleanUpManifestFile()`.

### 4.3 Integration Tests
1. **End-to-End `.mp3` & `.ogg` Audio Pipeline:** Generate 2-second synthetic sine-wave `.mp3` and `.ogg` fixtures -> run `SoundStretchAudioProcessor` at `1.25x` (`ChangePitch=false`, `ChangePitch=true`, `HighQuality=true`, `PreDoubleTime=true`) -> verify output `.mp3` decodes cleanly via `Mp3FileReader` and duration matches expected ratio within `±60ms`.
2. **End-to-End `oppai.exe` Star Rating:** Run `OppaiStarRatingCalculator` on a real osu!standard `.osu` fixture at `1.0x` and `1.5x` (assert `stars(1.5x) > stars(1.0x) > 0`), and on a Mania fixture (assert `(0, 0, 0, false)`).
3. **End-to-End `.osz` Packaging:** Verify generated `.osz` is a valid ZIP containing all original folder assets + new `.osu` + new `.mp3` with zero duplicate ZIP entries on repeated export.

### 4.4 Manual QA Walkthrough (Live with osu! + Visual Side-by-Side)
1. **Cold Start (osu! closed):** Confirm `427×493`, golden `Songs Folder` button visible, all controls disabled, `▶ More!` expands to `427×595` and `Check for updates` remains interactive.
2. **Visual Overlay Check:** Load a variable-BPM osu!standard map (`>= 6.5★`), set `Rate = 1.10`, lock `AR = 10` & `New BPM`, set `OD = 10`, rename 4 presets -> take screenshot and compare side-by-side against `osu-trainer/images/gui.png` (check every pixel color, alignment, font weight, pill radius, lock circle, and `glow.png`).
3. **Scroll & Keyboard Shortcuts:** Mouse-wheel over `HPSlider` (±0.1), `BpmSlider` (±0.01), `NewBpmTextBox` (multiples of 5); press `Space` inside `NewBpmTextBox` to toggle BPM lock; press `Enter` in `Rate` box (no Windows ding sound).
4. **Preset Workflow:** Tweak settings -> `Save` (observe green-to-dark fade `"Saved!"`) -> `Rename` (verify cursor popup & `MouseLeave` auto-close) -> `Reset` -> click preset button -> verify exact restoration -> close & reopen app -> verify `userprofiles.txt` & settings persisted.
5. **Live Generation & Hotkeys:** Rebind Create Map in `HotkeyForm`, toggle CapsLock ON, focus osu! Song Select, press `Ctrl+Shift+<key>` and `Alt+Shift+<profileKey>` -> confirm `hotkey.wav` plays, `"Working..."` displays, `.osz` imports into osu!, generated diff appears under `"osutrainer"` search, audio syncs cleanly in-game.
6. **Cleanup Flow:** Delete generated map in osu!, close osu!, open `More!` -> `Delete Unused MP3s` -> verify orphaned MP3 appears with date & size -> click `Delete` -> confirm file deleted and manifest cleaned.
7. **Memory/GDI Stability:** Leave app open in `READY` state for 5 minutes with animations running and perform 20 map switches -> confirm GDI Objects count and private working set stay flat (no leaks).
