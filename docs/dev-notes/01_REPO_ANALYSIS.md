# 01 — `osu-trainer` Complete Repository & Pixel-Level Specification

**Source Repository:** `https://github.com/funorange/osu-trainer`
- **Inspected Commit:** `c804554cea3f0482760db2bb36ecf7b37fc9e2a9` (2023-12-18, `"update libraries and fix song detection"`)
- **Pinned Submodule:** `osu-trainer/submodules/FsBeatmapParser` @ `58986c6b1d6f9d402d4818b0b2f5f6479eb5d91f` (`https://github.com/FunOrange/FsBeatmapParser.git`)
- **In-Tree Submodule:** `osu-trainer/submodules/globalKeyboardHook` (compiled as project `key preview.csproj`)
- **Reference Screenshot:** `osu-trainer/images/gui.png` (`427 × 531 px`, matches user-attached screenshot; note title bar shows `osu trainer v1.5` from an older release whereas `osu-trainer/version.txt` currently holds `current version: 1.8.0`, rendering `"osu trainer 1.8.0"` at runtime per `MainForm.cs:MainForm`).
- **Rule Compliance:** Every measurement, color, font, asset, formula, state transition, and quirk below cites exact `file:symbol` (or `[UNVERIFIED / NOT IN REPO]`).

---

## 1. Tech Stack, Packages, Native Binaries & Resources

### 1.1 Solution & Projects (`osu-trainer.sln`, `osu-trainer/osu-trainer.csproj`)
| Project | Language / SDK | Target Framework | Output Type | Platform Target | Notes |
|---|---|---|---|---|---|
| `osu-trainer` (`osu-trainer/osu-trainer.csproj`) | C# (old-style `.csproj`) | `.NET Framework 4.8` (`v4.8`) | `WinExe` | `x64` (`Prefer32Bit=false`) | Main WinForms desktop app; `App.config` sets `<probing privatePath="lib"/>`; PostBuildEvent moves DLLs/PDBs into `lib/` (`osu-trainer.csproj:375-417`). |
| `FsBeatmapProcessor` (`submodules/FsBeatmapParser/FsBeatmapProcessor.fsproj`) | F# (SDK-style `.fsproj`) | `net471` | `Library` | `AnyCPU` | `.osu` v14 parser, diff-changelist mutator, serializer, and BPM calculator. |
| `key preview` (`submodules/globalKeyboardHook/key preview.csproj`) | C# (old-style `.csproj`) | `v4.8` | `Library` | `AnyCPU` | Provides `Utilities.globalKeyboardHook` (`WH_KEYBOARD_LL`). |

### 1.2 NuGet Packages (`osu-trainer/packages.config`, `osu-trainer/osu-trainer.csproj:83-180`)
- **Memory Reading:** `OsuMemoryDataProvider` `0.10.3`, `ProcessMemoryDataFinder` `0.8.5` (Note: `.gitmodules` lists `ProcessMemoryDataFinder` as a submodule URL, but `.git` tree has no gitlink for it and `.csproj` consumes the NuGet DLLs).
- **Audio I/O & MP3 Encoding:** `NAudio` `2.0.1` (`NAudio.Core` `2.0.0`, `NAudio.Asio` `2.0.0`, `NAudio.Midi` `2.0.1`, `NAudio.Wasapi` `2.0.0`, `NAudio.WinForms` `2.0.1`, `NAudio.WinMM` `2.0.1`), `NAudio.Lame` `2.0.0` (ships native `libmp3lame.32.dll` / `libmp3lame.64.dll` via `NAudio.Lame.targets`), `NAudio.Vorbis` `1.5.0`, `NVorbis` `0.10.4`.
- **JSON / F# / Shell Dialogs / Drawing:** `Newtonsoft.Json` `13.0.1`, `FSharp.Core` `8.0.100`, `Microsoft.WindowsAPICodePack-Core` `1.1.0.2`, `Microsoft.WindowsAPICodePack-Shell` `1.1.0.0` (used for `CommonOpenFileDialog` folder picker in `SongsFolderForm.cs:browseButton_Click`), `System.Drawing.Common` `6.0.0`.
- **BCL / Runtime Shims:** `Microsoft.CSharp` `4.7.0`, `Microsoft.Win32.Registry` `4.7.0`, `System.Buffers` `4.4.0`, `System.Memory` `4.5.3`, `System.Numerics.Vectors` `4.4.0`, `System.Runtime.CompilerServices.Unsafe` `4.5.2`, `System.Runtime.InteropServices.RuntimeInformation` `4.3.0`, `System.Security.AccessControl` `4.7.0`, `System.Security.Principal.Windows` `4.7.0`, `System.ValueTuple` `4.5.0`, `System.IO.Compression`, `System.IO.Compression.FileSystem`.

### 1.3 Bundled Native / External Binaries (`osu-trainer/osu-trainer.csproj:292-320`)
| File | Size | Copy Rule | Invoked By | Purpose & Invocation |
|---|---|---|---|---|
| `binaries/oppai.exe` | 199,680 B | `CopyToOutputDirectory=Always` | `DifficultyCalculator.cs:CalculateStarRating` | `oppai-ng` CLI; invoked as `binaries\oppai.exe "temp.osu" -ojson` (hidden window, UTF-8 stdout). Returns JSON with `errstr`, `stars`, `aim_stars`, `speed_stars`. |
| `binaries/soundstretch.exe` | 282,816 B | `CopyToOutputDirectory=Always` | `SongSpeedChanger.cs:GenerateAudioFile` | SoundTouch CLI; invoked as `binaries\soundstretch.exe "<in.wav>" "<out.wav>" [-quick] [-naa] -tempo=<pct> [-pitch=<semitones>]`. |
| `updater.exe` | 809,984 B | `CopyToOutputDirectory=Always` | `Program.cs:Main` | `githupdater` (`v1.0.0.0`); launched synchronously (`WaitForExit()`) before UI startup; reads `version.txt`. |
| `libmp3lame.64.dll` / `.32.dll` | via NuGet | Moved to `lib/` by PostBuild | `NAudio.Lame.LameMP3FileWriter` | Native LAME MP3 encoder (`LAMEPreset.MEDIUM` or `LAMEPreset.STANDARD`). |

### 1.4 Embedded Resources & Assets (`osu-trainer/Properties/Resources.resx`, `osu-trainer/Forms/MainForm.resx`)
| Asset Path | Dimensions / Format | Used By | Exact Usage & Pixel Characteristics |
|---|---|---|---|
| `resources/Comfortaa-Bold.ttf` | 139,988 B TrueType | `Program.cs:Main`, `MainForm.cs:ApplyFonts` | Loaded into `Program.FontCollection` via `AddMemoryFont`. Family `Comfortaa` (Bold). |
| `resources/oof.ico` | 115,648 B `.ico` | `osu-trainer.csproj:ApplicationIcon`, `MainForm.resx:$this.Icon`, `MainForm.cs:titlePanel_Paint` | Pink circular `"oof!"` badge icon; drawn at `16×16` at `(10, 10)` in title bar. |
| `resources/lock-solid.png` | `16×16` 32bpp ARGB | `MainForm.resx:*LockCheck.CheckedImage` | Closed FontAwesome padlock; solid white `#FFFFFF` (`A=255`). Drawn at `10×10` centered in `ToggleIconButton`. |
| `resources/unlock-solid.png` | `16×16` 32bpp ARGB | `MainForm.resx:*LockCheck.UncheckedImage` | Open-shackle FontAwesome padlock; semi-transparent white `ARGB(128, 255, 255, 255)` (blends over `#262335` to muted gray). Drawn at `10×10`. |
| `resources/standard.png` | `48×48` 32bpp ARGB | `Icons.cs:GenerateIcon` (`GameMode.osu`) | White outer ring + white inner filled circle; tinted via `ColorMatrix` RGB scaling. Drawn at `16×16` in star badge. |
| `resources/taiko.png` | `48×48` 32bpp ARGB | `Icons.cs:GenerateIcon` (`GameMode.Taiko`) | White outer ring + inner divided drum ring; tinted via `ColorMatrix`. |
| `resources/catch.png` | `48×48` 32bpp ARGB | `Icons.cs:GenerateIcon` (`GameMode.CatchtheBeat`) | White outer ring + 3 inner dots (triangle cluster); tinted via `ColorMatrix`. |
| `resources/mania.png` | `48×48` 32bpp ARGB | `Icons.cs:GenerateIcon` (`GameMode.Mania`) | White outer ring + 3 vertical pill bars; tinted via `ColorMatrix`. |
| `resources/glow.png` | `20×20` 32bpp ARGB | `SongDisplay.cs:DrawStarRatingBadge` | Soft radial white glow (`RGB=255,255,255`, low alpha `1..~15`); drawn behind mode icon when `Stars >= 6.5` at `(Width - 28, Height - 24)`. |
| `resources/nobg.png` | `420×100` 32bpp ARGB | `MainForm.cs:GetSongBackground` | Flat `#7F7F7F` gray rectangle with centered dark-gray `"no background"` text; fallback when beatmap has no/missing BG. |
| `resources/hotkey.wav` | 208,480 B WAV | `MainForm.cs:CreateMapHotkeyHandler`, `ProfileHotkeyHandler` | Confirmation sound played via `System.Media.SoundPlayer` on global hotkey trigger. |
| `resources/edit-icon.png` (`256×256`), `star-solid.png` (`16×16`), `trash-alt-solid.png` (`24×24`), `undo-alt-solid.png` (`24×24`), `oof - original.ico`, `qN4Kxkl.png` | Various | **Unused in current code** | Leftover assets from earlier UI iterations. |

---

## 2. Full Module & File Map (`file -> responsibility -> dependencies`)

### 2.1 `osu-trainer/` Core Application
| File | Primary Responsibility | Dependencies |
|---|---|---|
| `Program.cs` | Entry point: runs `updater.exe` synchronously, loads `Comfortaa-Bold.ttf` into `PrivateFontCollection`, sets `Application.CurrentCulture = en-US`, launches `MainForm`. | `MainForm`, `Properties.Resources` |
| `Colors.cs` | Central color palette constants and star-rating-to-color lookup (`GetDifficultyColor`). | `System.Drawing` |
| `Icons.cs` | Tints white `48×48` mode PNGs via `ColorMatrix` into a `(Width+2) × (Height+2)` (`50×50`) `Bitmap`. | `FsBeatmapProcessor.GameMode`, `Properties.Resources` |
| `JunUtils.cs` | `Clamp<T>`, `Quantize`, `FullPathFromSongsFolder`, `NormalizeText` (filename sanitizer), `GetBeatmapDirectoryName`, `RoundedRect` (`GraphicsPath`), `ColorToHSV`, `ColorFromHSV`, `LerpColor`. | `FsBeatmapProcessor`, `Properties.Settings` |
| `BeatmapEditor.cs` | Core controller/state machine (`EditorState`, `BadBeatmapReason`), async beatmap load/diffcalc coalescing queues, HP/CS/AR/OD/BPM/Rate/Lock/HR/Scale mutations, `.osz` export pipeline, `modified_mp3_list.txt` manifest tracking/cleanup, `userprofiles.txt` persistence, settings save/load. | `FsBeatmapProcessor`, `DifficultyCalculator`, `SongSpeedChanger`, `UserProfile`, `MainForm`, `JunUtils` |
| `DifficultyCalculator.cs` | AR/OD rate-scaling math (`CalculateMultipliedAR`, `CalculateMultipliedOD`), semaphore-serialized `oppai.exe` invocation (`CalculateStarRating`). | `FsBeatmapProcessor`, `Newtonsoft.Json`, `binaries/oppai.exe` |
| `SongSpeedChanger.cs` | Audio decoding (`.mp3` via `Mp3FileReader`, `.ogg` via `VorbisWaveReader`) -> WAV -> `soundstretch.exe` -> MP3 via `LameMP3FileWriter`. | `NAudio`, `NAudio.Lame`, `NAudio.Vorbis`, `binaries/soundstretch.exe` |
| `UserProfile.cs` | Plain data class for the 4 preset slots (17 serialized fields). | None |
| `Settings.cs` | Empty partial extension hook for `Properties.Settings`. | `Properties.Settings` |

### 2.2 `osu-trainer/Forms/`
| File | Primary Responsibility | Active? |
|---|---|---|
| `MainForm.cs` + `MainForm.Designer.cs` + `MainForm.resx` | Frameless main window (`427px` wide), custom title bar, all UI controls, event observer bindings to `BeatmapEditor`, osu! process/memory polling timers (`BeatmapUpdateTimer`, `OsuRunningTimer`), `formAnimationTimer` (Save button flash fade), `BackgroundWorker` for beatmap generation, global keyboard hook lifecycle, `version.txt` updates toggle. | **Active** |
| `HotkeyForm.cs` + `.Designer.cs` | Frameless dark-themed modal (`321×217`) to rebind Create Map + Profile 1–4 hotkeys (45 accepted keys, profile conflict detection). | **Active** |
| `RenameProfileForm.cs` + `.Designer.cs` | Frameless `TopMost` popup (`166×59`) positioned at cursor (`Cursor.X - 83, Cursor.Y - 15`) with auto-close on `MouseLeave`. | **Active** |
| `SongsFolderForm.cs` + `.Designer.cs` | Standard WinForms dialog (`453×98`) for manually setting/browsing osu! `Songs` folder via `CommonOpenFileDialog`. | **Active** |
| `DeleteMp3sForm.cs` + `.Designer.cs` | Standard light-themed resizable dialog (`569×319`, min `350×160`) listing orphaned generated MP3s with creation date, file size, and total reclaimed bytes. | **Active** |
| `UpdaterForm.cs` + `.Designer.cs` | Legacy GitHub release-notes update dialog (`559×380`). | **Dead / Unused** |

### 2.3 `osu-trainer/Controls/`
| File | Responsibility | Active? |
|---|---|---|
| `SongDisplay.cs` | Beatmap banner (`407×101`), cover aspect-fill crop, dark dim overlay, drop-shadow title (ellipsis-trimmed) & artist, top-right rounded difficulty pill, bottom-right animated star rating + mode icon + `>=6.5★` glow badge, salmon error overlay. | **Active** |
| `OptionSlider.cs` | Custom double-buffered rounded-cap track + circular hollow/filled thumb slider (`MinValue`, `MaxValue`, `Increment`, hover expansion, drag quantization, mouse-wheel stepping). | **Active** |
| `OsuButton.cs` | Animated 60fps triangle-patterned rounded (`r=4`) button with 25-shade brightness palette, hover white overlay fade (`0..48`), press shrink (`1.0 -> 0.95`), progress bar overlay (unused at runtime), and subtext (`Ctrl+Shift+X`). | **Active** |
| `OsuCheckBox.cs` | Custom pill-shaped toggle switch (`23×11` rounded rect `r=5`, `2px` stroke) with left or right text placement (`TextOnRight`). | **Active** |
| `ToggleIconButton.cs` | Circular highlight (`ARGB(32,255,255,255)` when checked/hovered, `ARGB(32,0,0,0)` when down) + `SquareSize/2` centered lock/unlock icon toggle button. | **Active** |
| `AntiAliasedLabel.cs` | `Label` subclass painting with `TextRenderingHint.ClearTypeGridFit` at `(0, 0)`. | **Active** |
| `ScrollableTextBox.cs` | `TextBox` subclass where mouse wheel steps integer value to the next multiple of `ScrollValue` (`5`) and invokes `OnLeave`. | **Active** |
| `AdvancedControl.cs`, `DoubleBufferedPanel.cs`, `ExtendedRatioBar.cs`, `IconButton.cs`, `NumericUpDownFix.cs`, `RatioBar.cs`, `StarsDisplay.cs` | Legacy/unused custom controls. | **Dead / Unused** |

### 2.4 Submodules
| File | Responsibility |
|---|---|
| `FsBeatmapParser/JunUtils.fs` | Invariant-culture number active patterns (`Int`, `Single`, `Double`, `Decimal`, `Bool`), quote-aware CSV/space splitter, `multiply`/`divide` truncating int helpers. |
| `FsBeatmapParser/General.fs`, `Editor.fs`, `Metadata.fs`, `Difficulty.fs`, `Events.fs`, `TimingPoints.fs`, `Colours.fs`, `HitObjects.fs` | Discriminated unions, line parsers, and string serializers for each `.osu` section. |
| `FsBeatmapParser/BeatmapProcessor.fs` | Splits lines by `[Section]` headers, merges duplicate sections in fixed order, parses all 8 sections into `BeatmapInternalRepresentation`. |
| `FsBeatmapParser/FsBeatmap.fs` | C#-facing `Beatmap` class: immutable original AST + prepend-only `changelist`, `SetRate`, `RemoveSpinners`, `Bpm`/`MinBpm`/`MaxBpm`/`Bpms`, `Save`. |
| `globalKeyboardHook/globalKeyboardHook.cs` | Win32 `SetWindowsHookEx(WH_KEYBOARD_LL)` hook firing `KeyDown`/`KeyUp` for keys in `HookedKeys` with `GetKeyState` modifier bitmask. |

---

## 3. Exact UI Design System & Pixel Specification

### 3.1 Color Palette (`Colors.cs`, `MainForm.Designer.cs`, `OsuCheckBox.cs`, `SongDisplay.cs`, `HotkeyForm.Designer.cs`)
| Token / Usage | Hex | RGB / ARGB | Citation |
|---|---|---|---|
| Main window & `Middle1Panel` / `middlePanel` / `BottomPanel` / `ReadOnlyBg` | `#262335` | `RGB(38, 35, 53)` | `Colors.cs:FormBg`, `Colors.cs:ReadOnlyBg`, `MainForm.Designer.cs:1211` |
| Title bar (`titlePanel`), `TopPanel`, `showExtrasButton`, slider track (`BodyColor`) | `#241B2F` | `RGB(36, 27, 47)` | `MainForm.Designer.cs:153,316,1030,1096` |
| `extrasPanel` (`More!` drawer background) | `#1F1D2C` | `RGB(31, 29, 44)` | `MainForm.Designer.cs:1121` |
| Editable TextBox Bg (`BpmMultiplierTextBox`, `NewBpmTextBox` at runtime `READY`) | `#241826` | `RGB(36, 24, 38)` | `Colors.cs:TextBoxBg`, `MainForm.cs:275,530` |
| Editable TextBox Bg (Designer initial before runtime override) | `#171019` | `RGB(23, 16, 25)` | `MainForm.Designer.cs:392,408` |
| Disabled Input Bg (`HP/CS/AR/ODDisplay`, `BpmMultiplierTextBox` when `NOT_READY`) | `SystemColors.ControlDark` | `#A0A0A0` (Win10 default) | `MainForm.cs:403,410,417,424,530` |
| Disabled Control / Label / `NewBpmTextBox`/`OriginalBpmTextBox` Bg when `NOT_READY` | `#888690` | `RGB(136, 134, 144)` | `Colors.cs:Disabled`, `MainForm.cs:244,265,267,369` |
| Primary Labels (`HP`, `CS`, `AR`, `OD`, `Rate`, `Old BPM`, `New BPM`, checkboxes, `More!`, `Edit Hotkeys`, `Delete Unused MP3s`) | `#A79AE9` | `RGB(167, 154, 233)` | `Colors.cs:PaleBlue`, `MainForm.Designer.cs:157,355,484,566` |
| Muted Secondary Text (`(min - max)` BPM range, `Save`, `Rename` buttons, hotkey modifier labels) | `#5A5A86` | `RGB(90, 90, 134)` | `MainForm.Designer.cs:232,427,441,471`, `MainForm.cs:967,975` |
| Default Numeric Value Text (`TextBoxFg`) | `#E0E0E0` | `RGB(224, 224, 224)` | `Colors.cs:TextBoxFg`, `MainForm.cs:304,448,469,489,515` |
| ReadOnly Disabled Text (`ReadOnlyFg`) | `#C0C0C0` | `Color.Silver` | `Colors.cs:ReadOnlyFg`, `MainForm.cs:404,411,418,425` |
| Easier / Decreased Stat Value (`HP/CS/AR/OD/BPM` lower than baseline) | `#72F1B8` | `RGB(114, 241, 184)` | `Colors.cs:Easier`, `MainForm.cs:302,443,464,484,510` |
| Harder / Increased Stat Value (`HP/CS/AR/OD/BPM` higher than baseline) | `#FE4450` | `RGB(254, 68, 80)` | `Colors.cs:AccentRed`, `MainForm.cs:300,438,459,479,505` |
| Over-10 Stat Value (`AR > 10` or `OD > 10`, requires DT) | `#FF00FF` | `Color.Magenta` | `MainForm.cs:494,520` |
| Slider Thumb Idle Stroke (`NippleIdleColor`) | `#8080FF` | `RGB(128, 128, 255)` | `MainForm.Designer.cs:338,712,781,851,922` |
| Slider Thumb Hover/Drag Stroke & Drag Fill (`HP/CS/AR/OD` `NippleColor`) | `#F0F0FF` | `RGB(240, 240, 255)` | `MainForm.Designer.cs:709,778,848,919` |
| Slider Thumb Hover/Drag Stroke & Drag Fill (`BpmSlider` `NippleColor`) | `#FFFFFF` | `Color.White` | `MainForm.Designer.cs:335` |
| Pill Toggle Default Border & Checked Fill (`OsuCheckBox`) | `#FF66AA` | `RGB(255, 102, 170)` | `OsuCheckBox.cs:85-87` |
| Pill Toggle Hover Border & Checked Hover Fill | `#FFDDEE` | `RGB(255, 221, 238)` | `OsuCheckBox.cs:85-87` |
| Pill Toggle Unchecked Hover Fill | `#ACC0167B` | `ARGB(172, 192, 22, 123)` | `OsuCheckBox.cs:88` |
| Lock Circular Highlight (Checked or Hover) | `#20FFFFFF` | `ARGB(32, 255, 255, 255)` | `ToggleIconButton.cs:54,57` |
| Lock Circular Highlight (MouseDown when unchecked) | `#20000000` | `ARGB(32, 0, 0, 0)` | `ToggleIconButton.cs:52` |
| Preset Buttons (`profileButton1..4`) Base Color | `#9370DB` | `Color.MediumPurple` | `MainForm.Designer.cs:170,190,210,244` |
| `ResetButton` Base Color (Enabled) | `#4682B4` | `Color.SteelBlue` | `MainForm.Designer.cs:963`, `MainForm.cs:568` |
| `GenerateMapButton` Base Color (Enabled) | `#C53383` | `RGB(197, 51, 131)` (`AccentPink2`) | `Colors.cs:AccentPink2`, `MainForm.Designer.cs:987`, `MainForm.cs:563` |
| `GenerateMapButton` Subtext Color (`Ctrl+Shift+X`) | `#DDA0DD` | `Color.Plum` | `MainForm.Designer.cs:998` |
| `GenerateMapButton` ProgressColor (unused at runtime) | `#00FF7F` | `Color.SpringGreen` | `MainForm.Designer.cs:995` |
| `SongsFolderButton` Base Color | `#B8860B` | `Color.DarkGoldenrod` | `MainForm.Designer.cs:1009` |
| Close Button Hover / MouseDown Bg | `#E81123` / `#8B0A14` | `RGB(232,17,35)` / `RGB(139,10,20)` | `MainForm.Designer.cs:1065-1066` |
| Title Bar Min/Close Button Text | `SystemColors.ButtonFace` | `#F0F0F0` (Win10 default) | `MainForm.Designer.cs:1069,1085` |
| Save Flash Animation Start -> End MouseOverBg | `#477342` -> `#2D2A3F` | `RGB(71,115,66)` -> `RGB(45,42,63)` | `MainForm.cs:957-958` |
| Banner Background Dim Overlay | `#64000000` | `ARGB(100, 0, 0, 0)` | `SongDisplay.cs:119` |
| Banner Text Drop Shadow & Difficulty Pill Fill | `#80000000` | `ARGB(128, 0, 0, 0)` | `SongDisplay.cs:125,176` |
| Banner Star Rating Pill Fill | `#F0000000` | `ARGB(240, 0, 0, 0)` | `SongDisplay.cs:225` |
| Banner Error Text (`SongDisplay.ErrorMessage`) | `#F97E72` | `RGB(249, 126, 114)` (`Salmon`) | `Colors.cs:Salmon`, `SongDisplay.cs:154` |
| Star Rating Tiers (`Colors.GetDifficultyColor`) | Easy `<2`: `#88B300`, Normal `<2.7`: `#66CCFF`, Hard `<4`: `#FFCC22`, Insane `<5.3`: `#FF66AA`, Expert `<6.5`: `#AA88FF`, Expert+ `>=6.5`: `#17161C` (icon) + `#FFFFFF` (text) | `Colors.cs:18-23,36-54`, `SongDisplay.cs:249-251` |
| `HotkeyForm` Title / Body / Border / Key Accent | `#2B2038` / `#302C43` / `#000000` / `#F1FA8C` (conflict: `#FF0000`) | `HotkeyForm.Designer.cs:100,116,150`, `HotkeyForm.cs:110,126,224` |

### 3.2 Typography (`Program.cs:Main`, `MainForm.cs:ApplyFonts`, `MainForm.Designer.cs`, `SongDisplay.cs:updateFonts`)
- **Custom Bundled Font:** `Comfortaa` Bold (`resources/Comfortaa-Bold.ttf`), loaded into `Program.FontCollection.Families[0]`.
- **Exact Runtime Font Assignments:**
  - `MainForm.Font` (inherited by `SongDisplay`, title bar): `Segoe UI`, `9.75pt`, `Bold` (`MainForm.Designer.cs:1219`).
  - Title bar text (`titlePanel_Paint`): `new Font(Font, FontStyle.Regular)` -> `Segoe UI`, `9.75pt`, `Regular`, `#FFFFFF`, drawn at `(30, 10)` (`MainForm.cs:828`).
  - Minimize (`🗕` U+1F5D5) & Close (`✕` U+2715) buttons: `Segoe UI Semilight`, `9pt`, `Regular` (`MainForm.Designer.cs:1068,1084`).
  - `SongDisplay` (all derived from `SongDisplay.Font.FontFamily` = `Segoe UI`, `GraphicsUnit.Pixel`!):
    - Difficulty badge: `12px`, `Bold` (`SongDisplay.cs:208`)
    - Artist: `14px`, `Bold` (`SongDisplay.cs:209`)
    - Title (and ErrorMessage): `20.8px`, `Bold` (`SongDisplay.cs:210`)
    - Star rating number: `17px`, `Bold` (`SongDisplay.cs:211`)
  - `HPDisplay`, `CSDisplay`, `ARDisplay`, `ODDisplay`, `BpmMultiplierTextBox`: `Comfortaa`, `11pt`, `Bold` (`MainForm.cs:165,172`).
  - `hplabel`, `cslabel`, `arlabel`, `odlabel`, `BpmMultiplierLabel`, `OriginalBpmLabel`, `NewBpmLabel`, `OriginalBpmTextBox`, `NewBpmTextBox`: `Comfortaa`, `10pt`, `Bold` (`MainForm.cs:167,173-174`).
  - `OriginalBpmRangeTextBox`, `NewBpmRangeTextBox`, `HRCheck`, `ScaleARCheck`, `ScaleODCheck`, `ChangePitchCheck`, `NoSpinnersCheck`, `highQualityMp3Check`, `updatesCheck`: `Comfortaa`, `9pt`, `Bold` (`MainForm.cs:169-170,176-177`).
  - `profileButton1..4`: `Segoe UI`, `9pt`, `Regular` (`MainForm.Designer.cs:171,191,211,245`).
  - `saveButton1..4`, `renameButton1..4`: `Segoe UI`, `8.25pt`, `Regular` (`MainForm.Designer.cs:231,470`).
  - `showExtrasButton` (`▶ More!` / `▼ Less`): `Segoe UI`, `6.75pt`, `Regular` (`MainForm.Designer.cs:156`).
  - `editHotkeysButton`, `button1` (`Delete Unused MP3s`): `Segoe UI`, `9.75pt`, `Regular` (`MainForm.Designer.cs:565,1183`).
  - `SongsFolderButton`: `Segoe UI`, `9pt`, `Regular` (`MainForm.Designer.cs:1012`).
  - `ResetButton`, `GenerateMapButton` main text: `Segoe UI`, `12pt`, `Regular` (`MainForm.Designer.cs:966,989`).
  - `GenerateMapButton` subtext (`Ctrl+Shift+X`): `Segoe UI`, `7pt`, `Regular` (`OsuButton.cs:321,328`).

### 3.3 Window Chrome, Dimensions & DPI Behavior (`MainForm.Designer.cs`, `MainForm.cs`, `Properties/app.manifest`)
- **Border Style:** `FormBorderStyle.None`, `MaximizeBox = false`, `KeyPreview = true`, fixed width `427px` (`MainForm.Designer.cs:1212,1220-1224`).
- **DPI Scaling:** `Properties/app.manifest:48-54` has `<dpiAware>` **commented out** -> process runs **DPI-unaware** (bitmap-scaled by Windows DWM on >100% DPI displays). `MainForm.AutoScaleMode = AutoScaleMode.Font` with `AutoScaleDimensions = (8F, 17F)` (`MainForm.Designer.cs:1209-1210`).
- **Frameless Window Dragging (`MainForm.cs:772-793`):** Only `titlePanel` (`427×30`) handles dragging (`MouseDown` records `MouseX = Cursor.Position.X - Left`, `MouseY = Cursor.Position.Y - Top`; `MouseMove` moves `Left`/`Top`; `MouseUp` clears `Drag`). No double-click maximize, no resize handles.
- **Exact Window Heights Across All 4 Layout States (`MainForm.cs:RearrangeLayout`, `MainForm.Designer.cs`):**

| State | `titlePanel` | `TopPanel` | `Middle1Panel` | `middlePanel` | `extrasPanel` | `BottomPanel` | Total `MainForm.Height` | Gap above `BottomPanel` |
|---|---|---|---|---|---|---|---|---|
| `NOT_READY`, Collapsed | `30` (`Y=0`) | `121` (`Y=30`) | `121` (`Y=151`) | `110` (`Y=272`) | Hidden (`0`) | `111` (`Y=382`) | **`493`** (`427×493`) | `0 px` |
| `NOT_READY`, Expanded (`More!`) | `30` (`Y=0`) | `121` (`Y=30`) | `121` (`Y=151`) | `110` (`Y=272`) | `102` (`Y=382`) | `111` (`Y=484`) | **`595`** (`427×595`) | `0 px` |
| `READY`, Collapsed (Screenshot) | `30` (`Y=0`) | `121` (`Y=30`) | `121` (`Y=151`) | `178` (`Y=272`) | Hidden (`0`) | `78` (`Y=453`) | **`531`** (`427×531`) | `3 px` (`Y=450..453`) |
| `READY`, Expanded (`More!`) | `30` (`Y=0`) | `121` (`Y=30`) | `121` (`Y=151`) | `178` (`Y=272`) | `102` (`Y=450`) | `78` (`Y=555`) | **`633`** (`427×633`) | `3 px` (`Y=552..555`) |

### 3.4 Component-by-Component Exact Coordinates & Visual Spec

#### A. Custom Title Bar (`titlePanel`, `427×30` at `(0, 0)`)
- Background `#241B2F` (`MainForm.Designer.cs:1096`).
- App icon `oof.ico` drawn at `16×16` at `(10, 10)` (`MainForm.cs:826-827`).
- Title string (`"osu trainer 1.8.0"` from `version.txt`, fallback `"osu trainer"`) drawn at `(30, 10)` in `#FFFFFF` (`MainForm.cs:68,828`).
- `minimizeButton`: `45×30` at `(337, 0)`, `Dock.Right`, Flat, border `#241B2F`, text `"🗕"` (`MainForm.Designer.cs:1078-1092`).
- `closeButton`: `45×30` at `(382, 0)`, `Dock.Right`, Flat, border `#241B2F`, hover `#E81123`, down `#8B0A14`, text `"✕"` (`MainForm.Designer.cs:1060-1076`).

#### B. Beatmap Banner Header (`TopPanel` `427×121` padding `10` -> `SongDisplay` `407×101` at `(10, 10)`)
- Effective draw height: `height = Width / 4 = 407 / 4 = 101px` (`SongDisplay.cs:105`).
- **Background Loading & Cropping (`MainForm.cs:GetSongBackground`, `SongDisplay.cs:prepareImage`):**
  - When `Cover == null` (initial `NO_BEATMAP_LOADED` or `ERROR_LOADING_BEATMAP`): solid fill `#262335` (`Colors.ReadOnlyBg`).
  - When beatmap loaded but `Background` empty or file missing: loads `Properties.Resources.nobg` (`420×100` gray `"no background"`).
  - When BG image exists: `Image.FromFile(imageAbsolutePath)` (note: holds file handle open; never disposed on switch!). Scaled horizontally to `width = 407` (`scaleFactor = width / image.Width`, `newHeight = image.Height * scaleFactor`), vertically centered at `y = (height / 2) - (newHeight / 2)`.
  - Dimmed with `ARGB(100, 0, 0, 0)` rectangle over `(0, 0, 407, 101)` (`SongDisplay.cs:119-120`).
- **Artist (`SongDisplay.cs:129-132`):** Bottom baseline `bottom = height - 5 = 96`; `artistY = 96 - (int)MeasureString(Artist, 14px Bold).Height`; drawn at `(5, artistY)` white with 1px drop shadow (`ARGB(128,0,0,0)`) at `(5, artistY + 1)`.
- **Title (`SongDisplay.cs:135-145`):** `titleY = artistY - titleHeight`; rect `(5, titleY, Width - 5, titleHeight)` = `(5, titleY, 402, titleHeight)`; `StringTrimming.EllipsisCharacter`; white over 1px Y+1 drop shadow (`ARGB(128,0,0,0)`).
- **Top-Right Difficulty Badge (`SongDisplay.cs:DrawDifficultyBadge`):** Omitted if `Difficulty` is null/whitespace. Pill width = `MeasureString(Difficulty, 12px Bold).Width + 30`, height = `difficultySize.Height + 12`, position `(Width - 5 - difficultyWidth, 5)`, corner radius `14`, fill `ARGB(128, 0, 0, 0)`. Text centered inside pill; shadow drawn at `rect.Y + 3`, white text at `rect.Y + 2`.
- **Bottom-Right Star Rating + Mode Icon Badge (`SongDisplay.cs:DrawStarRatingBadge`):** Omitted if `Stars <= 0` (also hidden for Taiko/Catch/Mania since `oppai.exe` fails and returns `0`).
  - Pill rect: `(Width - 80, Height - 27, 77, 24)` = `(327, 74, 77, 24)`, corner radius `11`, fill `ARGB(240, 0, 0, 0)`.
  - If `Stars >= 6.5`: draws `glow.png` (`20×20`) at `(Width - 28, Height - 24)` = `(379, 77)`.
  - Mode icon (`16×16`): drawn at `(Width - 26, Height - 22)` = `(381, 79)`, tinted with `Colors.GetDifficultyColor(_stars)` (or `Colors.Disabled` if disabled). Note `Icons.cs:GenerateIcon` creates a `50×50` bitmap from the `48×48` source (`+2px` padding on bottom-right) then scales to `16×16`.
  - Star number (`"{Stars:0.00}"`, `17px Bold`): right-aligned & bottom-aligned inside `RectangleF(4, Height - 47, Width - 34, Height / 2 - 3)` = `(4, 54, 373, 47.5)`. Color = `Colors.GetDifficultyColor(Stars)`, EXCEPT when `Stars >= 6.5` text overrides to `Color.White` (while mode icon remains `#17161C` over `glow.png`).
  - **Star Animation (`SongDisplay.cs:TimerOnElapsed`):** `System.Timers.Timer` at `33ms` (~30fps); exponential ease `_stars += (_targetStars - _stars) * 0.4f`.
- **Fallback / Error States (`MainForm.cs:UpdateSongDisplay`):**
  - `NO_BEATMAP_LOADED`: `Artist`/`Title`/`Difficulty` null, `Cover` null -> plain dimmed `#262335` rectangle, no badges.
  - `ERROR_LOADING_BEATMAP`: `Artist = "failed to load beatmap"`, `Title = ""`, `Difficulty = ""`, `Cover = null`.
  - `EMPTY_MAP` (`HitObjectCount == 0`): shows `Artist`, `Title`, `Cover`, and `Difficulty = "empty map"`.
  - (`SongDisplay.ErrorMessage` salmon centered text exists in `SongDisplay.cs:99-103,152-164` but is never assigned by `MainForm`).

#### C. Difficulty Controls (`Middle1Panel` `427×121`, padding `L=10, T=3, R=15, B=5` -> `tableLayoutPanel1` `402×113`)
4 columns × 4 rows (`MainForm.Designer.cs:588-621`):
- **Columns:** Col 0 = `38px` (Labels `HP`/`CS`/`AR`/`OD`), Col 1 = `41px` (ReadOnly Displays), Col 2 = `100%` (`297px`, Sliders), Col 3 = `26px` (Lock `ToggleIconButton`s).
- **Rows:** 4 equal ~25% rows (`~28px` each).
- **Exact Control Specs (`MainForm.Designer.cs:623-945`):**
  - **Labels (`hplabel`, `cslabel`, `arlabel`, `odlabel`):** `AntiAliasedLabel`, `Comfortaa 10pt Bold`, `Margin(9, 9, 3, 0)`, right-aligned, `#A79AE9` when `READY`/`GENERATING_BEATMAP`, `#888690` when `NOT_READY`.
  - **Numeric Displays (`HPDisplay`, `CSDisplay`, `ARDisplay`, `ODDisplay`):** `35×22`, `ReadOnly = true`, `BorderStyle.None`, `TextAlign.Center`, `Comfortaa 11pt Bold`, `Enter -> Unfocus`. Format: `newVal.ToString("0.#")` (`MainForm.cs:434,455,475,501`).
    - Bg: `#262335` (`ReadOnlyBg`) when enabled, `SystemColors.ControlDark` when disabled (`NOT_READY`, or `CS`/`AR` on Taiko/Mania).
    - Text Color Rules (`MainForm.cs:436-522`):
      - `HP` & `CS`: compared against `OriginalBeatmap` (`>` `#FE4450`, `<` `#72F1B8`, `==` `#E0E0E0`).
      - `AR` & `OD`: compared against **`editor.GetScaledAR()` / `editor.GetScaledOD()`** (`>` `#FE4450`, `<` `#72F1B8`, `==` `#E0E0E0`), then overridden to **`Color.Magenta` (`#FF00FF`)** if `> 10`!
      - Note: On `ToggleHpCsArOdDisplay` (`StateChanged`), `ForeColor` resets to `Color.Silver` until `UpdateHpCsArOdDisplay` runs.
  - **Sliders (`HPSlider`, `CSSlider`, `ARSlider`, `ODSlider`):** `OptionSlider`:
    - `HP` & `CS`: `Min=0`, `Max=10`, `Increment=0.1`, `Margin(3, 3, 28, 3)` -> `Size(266, 22)`. Right margin `28px` is intentional so value `10` aligns vertically with `10` on the `0..11` AR/OD sliders!
    - `AR` & `OD`: `Min=0`, `Max=11`, `Increment=0.1`, `Margin(3, 3, 3, 3)` -> `Size(291, 22/23)`.
    - Styling: `Thickness=4`, `BodyColor=#241B2F` (round line caps), `NippleDiameter=15`, `NippleExpandedDiameter=18`, `NippleStrokeWidth=0` (1px GDI+ hairline), `NippleIdleColor=#8080FF`, `NippleColor=#F0F0FF`, `FillNipple=false`, `FillDraggingNipple=false` (NOTE: `OptionSlider.cs:288` ignores `FillDraggingNipple` and hardcodes `bool fill = dragging ? true : FillNipple;`!).
    - Geometry (`OptionSlider.cs:372-389`): `StartX = max(Thickness/2, NippleExpandedDiameter/2) + 2 = 11`, `EndX = Width - 11 - 2 = Width - 13`. When `!Enabled`, only the track line is drawn (no thumb).
    - Interactions (`OptionSlider.cs:293-368`): Dragging ONLY starts when clicking inside `GetNippleRect()` (clicking empty track does NOT jump the slider!). Hovering thumb expands diameter `15 -> 18`, switches cursor to `Hand`, switches stroke `#8080FF -> #F0F0FF`. Mouse wheel steps `±Increment` (`0.1`) clamped to `[Min, Max]`.
  - **Lock Buttons (`HPLockCheck`, `CSLockCheck`, `ARLockCheck`, `ODLockCheck`):** `ToggleIconButton`, `Size(20, 21)`, `X=379`, `Y=3, 31, 59, 87`.
    - `SquareSize = 20`; icon drawn at `10×10` at `(5, 5)`.
    - Unlocked: `unlock-solid.png` (50% white open padlock), transparent bg (hover adds `ARGB(32,255,255,255)` circle `19×19`).
    - Locked: `lock-solid.png` (100% white closed padlock) inside `ARGB(32,255,255,255)` circle `19×19`.
    - Note: `ToggleLockButtons` (`MainForm.cs:319-325`) is misnamed—it actually toggles `checkControls` (the `OsuCheckBox`es), NOT the lock buttons! Lock buttons remain clickable even in `NOT_READY` (though `ToggleHpLock` etc. will crash with `NullReferenceException` on `NewBeatmap` if clicked when `NOT_READY`!).

#### D. Rate, BPM & Right-Side Pill Toggles (`middlePanel`, `Y=272`, `Width=427`, `Height=110` NOT_READY / `178` READY)
- **Left/Center Controls (`MainForm.Designer.cs:303-545`):**
  - `BpmMultiplierLabel` (`"Rate"`): `(47, 7)`, `Comfortaa 10pt Bold`, `#A79AE9`.
  - `BpmMultiplierTextBox`: `(90, 5)`, `42×20`, `BorderStyle.None`, `TextAlign.Center`, `Comfortaa 11pt Bold`, Bg `#241826` (`READY`) / `ControlDark` (`NOT_READY`), Fg `#E0E0E0`. Formats as `editor.BpmRate.ToString("0.00")`. Submits on `Enter` (suppresses bell) or `Leave`. Invalid parse reverts text (`MainForm.cs:600-607,832-839`).
  - `BpmSlider`: `(136, 2)`, `131×23`, `OptionSlider`, `Min=0.5`, `Max=2.0`, `Increment=0.01`, `Value=1.0`, `Thickness=4`, `BodyColor=#241B2F`, `NippleDiameter=15`, `NippleExpandedDiameter=18`, `NippleIdleColor=#8080FF`, `NippleColor=#FFFFFF`, `NippleStrokeWidth=0`.
  - `OriginalBpmLabel` (`"Old BPM"`): `(18, 36)`.
  - `OriginalBpmTextBox`: `(89, 35)`, `42×18`, `ReadOnly`, `Enter->Unfocus`, Bg `#262335` (`READY`) / `#888690` (`NOT_READY`), Fg `#E0E0E0`, rounded integer (`Math.Round(oldbpm).ToString("0")`).
  - `OriginalBpmRangeTextBox`: `(163, 35)`, `85×18`, `ReadOnly`, Bg `#262335`, Fg `#5A5A86`, `Comfortaa 9pt Bold`, text `"({min} - {max})"`. Visible only when `READY`/`GENERATING` AND `oldmin != oldmax` (`MainForm.cs:309`).
  - `NewBpmLabel` (`"New BPM"`): `(15, 65)`.
  - `NewBpmTextBox` (`ScrollableTextBox`): `(89, 64)`, `42×18`, `BorderStyle.None`, `TextAlign.Center`, `Comfortaa 10pt Bold`, Bg `#241826` (`READY`) / `#888690` (`NOT_READY`).
    - Text color: `#FE4450` if `newbpm > oldbpm + 0.001M`, `#72F1B8` if `newbpm < oldbpm - 0.001M`, `#E0E0E0` otherwise (`MainForm.cs:299-304`).
    - Submits on `Enter` or `Leave` (`int.TryParse` -> `editor.SetBpm(bpm)`).
    - **Hidden Shortcut (`MainForm.cs:626-633`):** Pressing `Space` inside `NewBpmTextBox` toggles `BpmLockCheck.Checked`!
    - **Mouse Wheel (`ScrollableTextBox.cs:24-36`):** Steps up/down to next multiple of `5` (`ScrollValue = 5`) and immediately fires `OnLeave` -> `SetBpm`.
  - `BpmLockCheck`: `ToggleIconButton`, `(136, 62)`, `21×21`, same lock/unlock icons (`10×10` centered in `20×20` circle).
  - `NewBpmRangeTextBox`: `(163, 64)`, `85×18`, `ReadOnly`, Bg `#262335`, Fg `#5A5A86`, `Comfortaa 9pt Bold`, text `"({newmin} - {newmax})"`. Visible iff `oldmin != oldmax`.
- **Right-Side Pill Toggles (`OsuCheckBox`, `TextOnRight = false`, `Anchor = Top|Right`):**
  - `HRCheck` (`"HR Circlesize"`): `(285, 4)`, `132×24`.
  - `ScaleARCheck` (`"Scale AR"`): `(315, 33)`, `102×24`.
  - `ScaleODCheck` (`"Scale OD"`): `(313, 61)`, `104×25`.
  - Pill geometry (`OsuCheckBox.cs:55-106`): `hoverPadding=4`, `penWidth=2`, `indicatorWidth=25`; when `TextOnRight=false`, pill sits on right at `X = Width - 35`, `Y = 6`, `W = 23`, `H = 11`, radius `5`. Text drawn left-aligned inside `(0, FontHeight/10, indicatorRect.Right - 2, Height + FontHeight/10)` — note `OsuCheckBox.cs:71,80` uses `StringAlignment.Near` for `TextOnRight=false` (so text aligns to left edge of each control box, making `"HR Circlesize"`, `"Scale AR"`, `"Scale OD"` right-align neatly to the pill because their control widths differ!).

#### E. Preset Row (`middlePanel`, hidden when `NOT_READY`, visible when `READY`/`GENERATING_BEATMAP`)
- 4 `OsuButton`s (`Color = MediumPurple` `#9370DB`, `BrightnessRange = 0.01`, `TriangleCount = 30`, `Segoe UI 9pt`, `#FFFFFF`, `Size = 96×24`, `Y = 92`):
  - `profileButton1`: `X = 10` (`"Profile 1"`)
  - `profileButton2`: `X = 112` (`"Profile 2"`, `6px` gap)
  - `profileButton3`: `X = 214` (`"Profile 3"`, `6px` gap)
  - `profileButton4`: `X = 316` (`"Profile 4"`, `6px` gap)
- 4 `Save` flat `Button`s (`Size = 96×20`, `Y = 115`, `Segoe UI 8.25pt`, `#5A5A86`): `X = 10, 112, 214, 315` (note `saveButton4` is 1px left at `315` vs `profileButton4` at `316`!).
  - Click sets text `"Saved!"`, `ForeColor = White`, `saveButtonHighlight[i] = 1.0M`, calls `editor.SaveProfile(i)`. `formAnimationTimer` (`16ms` ~60fps) decrements by `0.03M`/tick (~33 ticks = ~530ms), lerping `MouseOverBackColor` `#477342 -> #2D2A3F` and `ForeColor` `#FFFFFF -> #5A5A86`, then restoring `"Save"` and `MouseOverBackColor = Color.Empty` (`MainForm.cs:953-980`).
- 4 `Rename` flat `Button`s (`Size = 96×20`, `Y = 132`, `Segoe UI 8.25pt`, `#5A5A86`): `X = 10, 112, 214, 315`.
  - Click opens `RenameProfileForm(Cursor.Position.X - 83, Cursor.Position.Y - 15)`. Confirming (`OK`) calls `editor.RenameProfile(i, InputString)`. Note `RenameProfileForm` auto-closes if mouse leaves its bounds!
- `showExtrasButton`: `Anchor = Bottom|Left`, `Location = (0, 159)` (in designer `Height=179`, so always pinned to bottom `20px` of `middlePanel`), `Size = 427×20`, Bg `#241B2F`, Fg `#A79AE9`, `Segoe UI 6.75pt`, text `"▶ More!"` (collapsed) / `"▼ Less"` (expanded) (`MainForm.Designer.cs:150-165`, `MainForm.cs:1002-1015`).

#### F. `▶ More!` Drawer (`extrasPanel`, `427×102`, Bg `#1F1D2C`, `Visible = false` initially)
Every single control actually present in the repository (`MainForm.Designer.cs:1119-1206`):
- **Left Column (`OsuCheckBox`, `TextOnRight = true`, `Comfortaa 9pt Bold`, pill on left at `X=10, Y=6`):**
  1. `ChangePitchCheck` (`"Change pitch"`): `(2, 9)`, `130×24`, default `false` (persisted in `Settings.ChangePitch`). Note `Anchor = Top|Right` in designer (fixed width form so visual pos stays `X=2`).
  2. `NoSpinnersCheck` (`"No spinners"`): `(2, 39)`, `124×24`, default `false` (persisted in `Settings.NoSpinners`).
  3. `highQualityMp3Check` (`"High quality mp3"`): `(2, 69)`, `155×24`, default `false` (persisted in `Settings.HighQualityMp3s`).
- **Right Column:**
  4. `editHotkeysButton` (`"Edit Hotkeys"`): flat `Button`, `(328, 11)`, `89×23`, `Segoe UI 9.75pt`, `#A79AE9`, `TextAlign = MiddleRight`. Opens `HotkeyForm` centered on `MainForm`.
  5. `button1` (`"Delete Unused MP3s"`): flat `Button`, `(280, 38)`, `137×23`, `Segoe UI 9.75pt`, `#A79AE9`, `TextAlign = MiddleRight`. Guards `gameLoaded == true` (asks user to close osu!), opens `DeleteMp3sForm`, deletes orphaned MP3s, updates `modified_mp3_list.txt`.
  6. `updatesCheck` (`"Check for updates"`): `OsuCheckBox` (`TextOnRight = false`, pill on right!), `(251, 69)`, `160×24`, `Comfortaa 9pt Bold`, `#A79AE9`. Reads/rewrites `check for updates: true|false` in `version.txt` (`MainForm.cs:347-361,1027-1078`). Always stays enabled (not in `checkControls` list!).
- **Explicitly NOT in `More!`:** There is NO `Overlay`, `Force`, `Output folder`, or `Song Folder` control inside `extrasPanel`. (`SongsFolderButton` lives inside `BottomPanel` and is only visible when `State == NOT_READY`!).

#### G. Bottom Action Bar (`BottomPanel`, `Dock = Bottom`, `Padding(10, 5, 10, 10)`)
- `SongsFolderButton` (`OsuButton`): `(10, 3)`, `407×28`, `Color = DarkGoldenrod` (`#B8860B`), `Segoe UI 9pt`, `"Songs Folder"`. **Visible ONLY in `NOT_READY` state** (`MainForm.cs:551,555`).
- `ResetButton` (`OsuButton`): `Anchor = Bottom|Left`, `130×61`, `Y = 37` (`NOT_READY`, `H=111`) or `Y = 4` (`READY`, `H=78`), `X = 10`. Enabled: `Color = SteelBlue` (`#4682B4`), `ForeColor = White`. Disabled: `Color = #241826`, `ForeColor = #888690`.
- `GenerateMapButton` (`OsuButton`): `Anchor = Bottom|Left`, `271×62` (1px taller than `ResetButton`!), `Y = 37` (`NOT_READY`) or `Y = 4` (`READY`), `X = 146` (`6px` gap from `ResetButton`).
  - Enabled: `Color = #C53383` (`AccentPink2`), `ForeColor = White`. Disabled: `Color = #241826`, `ForeColor = #888690`.
  - Text: `"Create Map"` (`READY`/`NOT_READY`), `"Working..."` (`GENERATING_BEATMAP`), `TextYOffset = -3`.
  - Subtext: `$"Ctrl+Shift+{Hotkeys[0]}"` (default `"Ctrl+Shift+X"`), `SubtextColor = Color.Plum` (`#DDA0DD`) when enabled / `#888690` when disabled, `Segoe UI 7pt`, rendered at `Y = TextYOffset + 37 + 1 = 35` (`OsuButton.cs:316-333`).
- **Procedural Triangle Animation (`OsuButton.cs:111-203,258-380`):**
  - 60fps WinForms `Timer` (`Interval = 16ms`, `1000/60`).
  - `TriangleCount = 30`, each triangle has normalized `X ∈ [0,1)`, `Y ∈ [0,1)` (respawns at `Y=1f` when `Y < 0`), `Size ∈ [20, 60)` px (equilateral-like isosceles base=height=`Size`: `(x, y), (x+Size/2, y-Size), (x+Size, y)`), `Speed = max(rand, 0.1) * 0.01` per tick, `Shade ∈ [0..23]` into 25-color gradient from `ControlPaint.Dark(Color, 0.01f)` to `ControlPaint.Light(Color, 0.01f)`.
  - Clipped to `RoundedRect(0, 0, Width, Height, radius: 4)`.
  - Hover overlay: white rectangle alpha increments `+16`/tick up to `48`, decays `-5`/tick down to `0`.
  - Press scale: `_size` shrinks `-0.005f`/tick down to `0.95f` while left mouse down, rebounds `+0.025f`/tick back to `1.0f`.

---

## 4. Data Models, Config/Preset Schemas & `.osu` Transformations

### 4.1 User Settings (`App.config`, `Properties/Settings.settings`, `BeatmapEditor.cs:106-157`, `MainForm.cs:867-878`)
Stored via .NET `ApplicationSettingsBase` (`%LOCALAPPDATA%\...\user.config`). Saved ONLY on `MainForm_FormClosing` (plus immediately on `SongsFolder` auto-detect/manual change and `HighARODMessageShown`):
- `SongsFolder` (`string`, `""`), `NoSpinners` (`bool`, `false`), `ChangePitch` (`bool`, `false`), `HighQualityMp3s` (`bool`, `false`), `HighARODMessageShown` (`bool`, `false`), `DoNotCheckForUpdates` (`bool`, `false` — **unused**).
- Lock flags & values: `HPLockedState`/`CSLockedState`/`ARLockedState`/`ODLockedState`/`BpmLockedState` (`false`); `LockedHPSetting` (`4`), `LockedCSSetting` (`4`), `LockedARSetting` (`9`), `LockedODSetting` (`8`), `LockedBpmSetting` (`200`), `BpmRate` (`1`).
- Hotkeys (`System.Windows.Forms.Keys`): `HotkeyCreateMap` (`X`), `HotkeyProfile1` (`A`), `HotkeyProfile2` (`S`), `HotkeyProfile3` (`D`), `HotkeyProfile4` (`F`).
- **Note:** `ScaleAR` and `ScaleOD` are NOT saved in `Settings`; on startup they derive from locks: `ScaleAR = !ArIsLocked`, `ScaleOD = !OdIsLocked` (`BeatmapEditor.cs:111-112`). `ForceHardrockCirclesize` is also NOT persisted across restarts.

### 4.2 Preset Storage Schema (`userprofiles.txt`, `BeatmapEditor.cs:906-979`, `UserProfile.cs`)
Plain-text file in executable working directory (`userprofiles.txt`), **68 lines total** (4 profiles × 17 lines each, sequential, no headers/delimiters):
```text
[offset + 0]  Name                    (string, default "Profile 1".."Profile 4")
[offset + 1]  HpIsLocked              ("True" | "False")
[offset + 2]  CsIsLocked              ("True" | "False")
[offset + 3]  ArIsLocked              ("True" | "False")
[offset + 4]  OdIsLocked              ("True" | "False")
[offset + 5]  lockedHP                (decimal, e.g. "0")
[offset + 6]  lockedCS                (decimal, e.g. "0")
[offset + 7]  lockedAR                (decimal, e.g. "0")
[offset + 8]  lockedOD                (decimal, e.g. "0")
[offset + 9]  ScaleAR                 ("True" | "False", default True)
[offset + 10] ScaleOD                 ("True" | "False", default True)
[offset + 11] ForceHardrockCirclesize ("True" | "False")
[offset + 12] ChangePitch             ("True" | "False")
[offset + 13] NoSpinners              ("True" | "False")
[offset + 14] BpmIsLocked             ("True" | "False")
[offset + 15] lockedBpm               (int, default 200)
[offset + 16] BpmMultiplier           (decimal, default 1.0)
```
On parse error/truncation, all 4 profiles reset to default `"Profile 1"`..`"Profile 4"`. Written on `MainForm_FormClosing` ONLY (not immediately when clicking `Save` or `Rename`!).

### 4.3 MP3 Manifest Schema (`<SongsFolder>\modified_mp3_list.txt`, `BeatmapEditor.cs:222-227,290-364`)
One entry per generated MP3 (appended whenever a new MP3 is created, NOT when reusing an existing MP3):
`<beatmapFolderRelativeToSongs>\<audioFilename> | <absoluteGeneratedOsuPath>`
- `GetUnusedMp3s()` parses via regex `(.+) \| (.+)`, groups all `.osu` paths per relative MP3 path, and returns MP3s where **none** of the associated `.osu` paths exist on disk AND the MP3 file still exists in `SongsFolder`.
- `CleanUpManifestFile()` removes lines whose MP3 no longer exists.

### 4.4 `version.txt` Schema (`osu-trainer/version.txt`, `MainForm.cs:59-72,347-361,1035-1078`)
4 `key: value` lines in app working directory:
```text
github repository name: FunOrange/osu-trainer
application name: osu-trainer.exe
current version: 1.8.0
check for updates: true
```

### 4.5 `.osu` Parsing, Changelist Mutation & Serialization (`FsBeatmapParser`)
- **Output Header (`FsBeatmap.fs:143`):** Always writes `"osu file format v14"`, blank line, then the 8 sections in fixed order (`General`, `Editor`, `Metadata`, `Difficulty`, `Events`, `TimingPoints`, `Colours`, `HitObjects`), UTF-8 **with BOM** (`File.WriteAllLines(..., Text.Encoding.UTF8)` in .NET).
- **Section Transformations:**
  1. **`[General]` (`General.fs`, `FsBeatmap.fs:164-168,302-308`):**
     - `AudioFilename`: replaced when `preDT || |multiplier - 1| > 0.001`.
     - `PreviewTime`: scaled by `int((1M / rate) * decimal(originalPreviewTime))` (always recomputed from original on `SetRate`).
     - All other 14 known fields (`AudioLeadIn`, `Countdown`, `SampleSet`, `StackLeniency`, `Mode`, `LetterboxInBreaks`, `UseSkinSprites`, `OverlayPosition`, `SkinPreference`, `EpilepsyWarning`, `CountdownOffset`, `SpecialStyle`, `WidescreenStoryboard`, `SamplesMatchPlaybackRate`) & unknown lines/comments preserved verbatim.
  2. **`[Editor]` (`Editor.fs`, `FsBeatmap.fs:135`):** Preserved verbatim; **`Bookmarks` are NOT scaled**.
  3. **`[Metadata]` (`Metadata.fs`, `BeatmapEditor.cs:822-878`):**
     - `Version`: appended with:
       1. If `preDT || |multiplier - 1M| > 0.001M`: ` $" {multiplier:0.##}x ({map.Bpm:0}bpm)"` (where `map.Bpm` is the target scaled BPM **before** the `1/1.5` DT-compensation slowdown!).
       2. If `NewBeatmap.HPDrainRate != OriginalBeatmap.HPDrainRate`: ` $" HP{HP:0.#}"`
       3. If mode not Taiko/Mania AND `NewBeatmap.CircleSize != OriginalBeatmap.CircleSize`: ` $" CS{CS:0.#}"`
       4. If mode not Taiko/Mania AND (`NewBeatmap.ApproachRate != GetScaledAR() || NewBeatmap.ApproachRate > 10M`): ` $" AR{AR:0.#}"`
       5. If `NewBeatmap.OverallDifficulty != GetScaledOD() || NewBeatmap.OverallDifficulty > 10M`: ` $" OD{OD:0.#}"`
       6. Note: `NoSpinners` suffix (`" nospin"`) is commented out (`BeatmapEditor.cs:864-865`)!
     - `Tags`: appends `"osutrainer"` (`BeatmapEditor.cs:875-877`).
     - `BeatmapID` / `BeatmapSetID`: preserved unchanged (intentionally so `LoadBeatmap` can match generated maps back to original diff by `BeatmapID`, `BeatmapEditor.cs:807`).
  4. **`[Difficulty]` (`Difficulty.fs`, `FsBeatmap.fs:348-366`):**
     - `HPDrainRate`, `CircleSize`, `OverallDifficulty`, `ApproachRate` updated (note: if original map had no `ApproachRate` line—old `.osu` v5/v6 maps—`BeatmapConstructorWrapper` sets `ApproachRate = OverallDifficulty` so `replaceOrAppend` appends it on save).
     - `SliderMultiplier`, `SliderTickRate` preserved unchanged.
  5. **`[Events]` (`Events.fs`, `FsBeatmap.fs:170-175`):**
     - `Background` (`0,0,file,x,y` or `0,0,file`): preserved as `0,0,"<file>",<x>,<y>`.
     - `Video` (`1` or `Video` with 5 fields): `startTime = int(startTime / rate)`, written as `Video,<startTime>,"<file>"` (offsets dropped).
     - `Break` (`2,start,end`): `startTime = int(startTime / rate)`, `endTime = int(endTime / rate)`. Note `tryParseEvent` only matches `"2"`, NOT `"Break"`.
     - Storyboard lines: treated as `Comment`, **NOT scaled**.
  6. **`[TimingPoints]` (`TimingPoints.fs`, `FsBeatmap.fs:177-184`):**
     - Parses 8-field and legacy 6-field (v5, sets `uninherited=true, effects=0`) lines; `time` parsed as `decimal` then cast `int`.
     - `SetRate(rate)`:
       - Uninherited (`uninherited == true`): `time = int(time / rate)`, `beatLength = beatLength / rate`.
       - Inherited (`uninherited == false`, green SV lines): `time = int(time / rate)`, `beatLength` unchanged.
  7. **`[Colours]` (`Colours.fs`):** Preserved, EXCEPT **bug** at `Colours.fs:49`: `"SliderBorder"` match accidentally written as duplicate `"SliderTrackOverride"`, dropping `SliderBorder` lines!
  8. **`[HitObjects]` (`HitObjects.fs`, `FsBeatmap.fs:147-161,186-194`):**
     - Bitmask dispatch on `typeval`: bit 0 (`1`) HitCircle, bit 1 (`2`) Slider, bit 3 (`8`) Spinner, bit 7 (`128`) Mania Hold.
     - `SetRate(rate)`: `time = int(time / rate)` for all 4 types; `endTime = int(endTime / rate)` for Spinner and Hold; all trailing curve/hitsample fields preserved in `remainder`.
     - `RemoveSpinners()`: filters out all `Spinner` (`(typeval & 8) != 0`) objects.
- **Output Filenames (`BeatmapEditor.cs:825-842,868-872`):**
  - `.osu` filename: `{NormalizeText(Artist)} - {NormalizeText(Title)} ({NormalizeText(Creator)}) [{NormalizeText(Version)}].osu`, where `NormalizeText` strips `"` `*` `\` `/` `?` `<` `>` `|` `:` (`JunUtils.cs:29-32`).
  - Audio filename (always `.mp3` when generated):
    - `preDT == true`: `{baseName} {multiplier:0.000}x withDT[ (pitch lowered|raised)].mp3` (pitch suffix only if `changePitch && |multiplier - 1M| > 0.001M`).
    - `preDT == false && |multiplier - 1M| > 0.001M`: `{baseName} {multiplier:0.000}x[ (pitch lowered|raised)].mp3`.
    - Otherwise: unchanged original `AudioFilename` (no audio re-encoding!).

---

## 5. Exact Mathematical Formulas (`file:symbol` Cited)

### 5.1 Approach Rate (AR) Scaling (`DifficultyCalculator.cs:CalculateMultipliedAR`, `ApproachRateToMs`, `MsToApproachRate`)
$$\text{AR\_to\_ms}(ar) = \begin{cases} 1800 - 120 \cdot ar & \text{if } ar \le 5 \\ 1200 - 150 \cdot (ar - 5) & \text{if } ar > 5 \end{cases}$$
$$\text{newMs} = \frac{\text{AR\_to\_ms}(ar_{\text{orig}})}{\text{rate}}$$
$$\text{newAR} = \operatorname{clamp}\!\left(\operatorname{MsToApproachRate}(\text{newMs}),\; 0,\; 11\right)$$
- **`MsToApproachRate(ms)` discrete search quirk:** Loops `for (int AR = 0; AR <= 110; AR++)`, computes `diff = |AR_to_ms(AR / 10.0) - ms|`; stops as soon as `diff >= smallestDiff` and returns `(AR - 1) / 10.0` (so ties round **down** to the lower `0.1` step!). If `ms <= 300` (AR 11.0), loop finishes and returns `300`, which `Clamp(300, 0, 11)` caps to `11`.

### 5.2 Overall Difficulty (OD) Scaling (`DifficultyCalculator.cs:CalculateMultipliedOD`, `OverallDifficultyToMs`, `MsToOverallDifficulty`)
$$\text{OD\_to\_ms}(od) = -6.0 \cdot od + 79.5$$
$$\text{newMs} = \frac{\text{OD\_to\_ms}(od_{\text{orig}})}{\text{rate}}$$
$$\text{ms\_to\_OD}(ms) = \frac{79.5 - ms}{6.0}$$
$$\text{newOD} = \operatorname{clamp}\!\left(\frac{\operatorname{Math.Round}(\text{ms\_to\_OD}(\text{newMs}) \cdot 10)}{10},\; 0,\; 11\right)$$
- Note: Uses .NET `Math.Round` (**banker's rounding / round-half-to-even**) to `0.1` precision! Also uses osu!standard 300-window formula (`79.5 - 6*OD`) for ALL modes including Taiko/Mania.

### 5.3 HardRock CircleSize (`BeatmapEditor.cs:433,738,1089`)
$$\text{CS}_{\text{HR}} = \text{CS}_{\text{orig}} \times 1.3$$
- **Quirk:** NOT clamped to `10` in `BeatmapEditor.cs` (if original CS > `7.69`, `NewBeatmap.CircleSize` exceeds `10`, while `CSSlider.Value` clamps visually to `10`). Also in `ApplyBpmMultiplier` (`BeatmapEditor.cs:709-710`), if `ScaleOD && !OdIsLocked && ForceHardrockCirclesize`, it sets `OD = clamp(GetScaledOD() * 1.4, 0, 10)` (a legacy HR-emulation artifact).

### 5.4 Dominant, Min & Max BPM (`FsBeatmap.fs:Bpm`, `MinBpm`, `MaxBpm`)
Given uninherited timing points $T = [t_0, t_1, \dots, t_{n-1}]$ with `beatLength` $b_i$ (ms/beat) and timestamp $\tau_i$, and last hit object start time $\tau_{\text{last}}$:
- Duration of segment $i$: $d_i = \tau_{i+1} - \tau_i$ for $i < n - 1$; $d_{n-1} = \max(0, \tau_{\text{last}} - \tau_{n-1})$.
- Group by exact `decimal` $b_i$, sum durations $D(b) = \sum_{b_i = b} d_i$.
- Dominant BPM: $\text{BPM} = \frac{60000}{\arg\max_b D(b)}$.
- Min BPM: $\frac{60000}{\max_i b_i}$; Max BPM: $\frac{60000}{\min_i b_i}$.
- Display rounding (`MainForm.cs:297-298,307-308`): `Math.Round(bpm)` formatted as `"0"` (banker's rounding).

### 5.5 Rate / BPM Synchronization & DT-Compensation (`BeatmapEditor.cs:191-204,664-718`)
- Setting target integer `bpm`: `multiplier = clamp(bpm / originalBpm, 0.1, 5.0)`.
- Slider quantization (`JunUtils.cs:Quantize`): `steps = (int)((value + step / 2) / step); return steps * step;` (note: truncates toward zero after adding `step/2`, symmetrical for positive values).
- **Pre-DT Compensation (`compensateForDT = NewBeatmap.ApproachRate > 10 || NewBeatmap.OverallDifficulty > 10`):**
  - `exportBeatmap.ApproachRate = CalculateMultipliedAR(NewBeatmap, 1 / 1.5M)`
  - `exportBeatmap.OverallDifficulty = CalculateMultipliedOD(NewBeatmap, 1 / 1.5M)`
  - `compensatedRate = (NewBeatmap.Bpm / OriginalBeatmap.Bpm) / 1.5M`
  - `exportBeatmap.SetRate(compensatedRate)`

### 5.6 Timestamp & Timing Scaling (`FsBeatmap.fs:SetRate`, `JunUtils.fs:divide`)
- `divide(t, rate) = (int)((decimal)t / rate)` (truncation toward zero).
- `PreviewTime = (int)((1M / rate) * (decimal)originalPreviewTime)`.
- Uninherited `beatLength_new = beatLength_orig / rate` (exact `decimal`).

### 5.7 Audio Tempo & Pitch Formulas (`SongSpeedChanger.cs:12-68`)
- `multiplier = preDT ? (effectiveMultiplier / 1.5M) : effectiveMultiplier`
- SoundStretch tempo percentage: `tempo = (multiplier - 1) * 100` (passed as `-tempo={tempo}`).
- SoundStretch pitch shift (only when `changePitch == true`):
  $$\text{semitones} = \frac{1200 \cdot \frac{\ln(\text{effectiveMultiplier})}{\ln 2}}{100} = 12 \cdot \log_2(\text{effectiveMultiplier})$$
  (passed as `-pitch={semitones}`).
- Quality flags:
  - `highQuality == false` (default): passes `-quick -naa`, encodes MP3 with `LAMEPreset.MEDIUM` (~165 kbps VBR).
  - `highQuality == true`: omits `-quick -naa`, encodes MP3 with `LAMEPreset.STANDARD` (~190 kbps VBR).

### 5.8 Star Rating Calculation (`DifficultyCalculator.cs:CalculateStarRating`)
- Writes `NewBeatmap` to `"temp.osu"` in app working directory under a `Semaphore(1, 1)` mutex.
- Runs `binaries\oppai.exe "temp.osu" -ojson`, parses JSON fields `errstr`, `stars`, `aim_stars`, `speed_stars`, deletes `"temp.osu"`.
- If `errstr != "no error"` (including all Taiko, Catch, Mania maps) or JSON parse fails: returns `(0, 0, 0)` (star badge hidden when `Stars <= 0`).
- Note: Even when `AR > 10` or `OD > 10`, `NewBeatmap` already has scaled hitobject timestamps and `AR`/`OD` written directly into `temp.osu`, which `oppai.exe` computes directly (though `oppai` only models osu!standard star rating circa ~2019–2020 ppv2).

---

## 6. End-to-End Execution Traces & State Interactions

### 6.1 osu! Auto-Detection -> Beatmap Load -> UI Update
1. `OsuRunningTimer` (`500ms`) checks `Process.GetProcessesByName("osu!")`. If transitioning `false -> true`, waits `5000ms` asynchronously, sets `gameLoaded = true`. Auto-detects `SongsFolder` from `processes[0].MainModule.FileName` if unset. Reads `GeneralData.OsuStatus`; sets `mapSelectScreen = (SongSelect | MultiplayerRoom | MultiplayerSongSelect)`. Hooks/unhooks `globalKeyboardHook` accordingly (`MainForm.cs:722-766`).
2. `BeatmapUpdateTimer` (`20ms`) reads `Beatmap.OsuFileName` & `Beatmap.FolderName` from osu! memory when `gameLoaded == true && mapSelectScreen && State != GENERATING_BEATMAP`. If `OsuFileName != previousBeatmapRead` and full path exists, calls `editor.RequestBeatmapLoad(absoluteFilename)` (`MainForm.cs:689-720`).
3. `BeatmapEditor.ServiceBeatmapChangeRequest()` (`BeatmapEditor.cs:376-443`) runs coalescing loop (`Task.Run(() => LoadBeatmap(...))`).
   - If the selected map has `"osutrainer"` in `Tags`, `LoadBeatmap` scans all `*.osu` files in the same folder to find the first non-`osutrainer` diff with matching `BeatmapID` and loads THAT original diff instead (`BeatmapEditor.cs:799-813`)!
   - If `HitObjectCount == 0` -> `NOT_READY (EMPTY_MAP)`.
   - Otherwise applies active state in **exact precedence order** (`BeatmapEditor.cs:414-434`):
     1. If `BpmIsLocked`: `SetBpm(lockedBpm)` (computes `BpmRate`), then `NewBeatmap.SetRate(BpmRate)`.
     2. If `ScaleAR`: `AR = CalculateMultipliedAR(orig, BpmRate)`.
     3. If `ScaleOD`: `OD = CalculateMultipliedOD(orig, BpmRate)`.
     4. Locks override scaled values: `if (HpIsLocked) HP = lockedHP`, `if (CsIsLocked) CS = lockedCS`, `if (ArIsLocked) AR = lockedAR`, `if (OdIsLocked) OD = lockedOD`.
     5. HardRock CS overrides CS lock: `if (ForceHardrockCirclesize) CS = orig.CS * 1.3M`.
   - Sets `State = READY`, fires `RequestDiffCalc()`, `BeatmapSwitched`, `BeatmapModified`, `ControlsModified`.

### 6.2 Lock / Toggle / Slider Interaction Matrix (`BeatmapEditor.cs:502-748`)
| User Action | Side Effects on Other Controls |
|---|---|
| Drag `HPSlider` | Sets `HP`; if `HpIsLocked`, updates `lockedHP`. |
| Drag `CSSlider` | Sets `CS`, clears `ForceHardrockCirclesize = false`; if `CsIsLocked`, updates `lockedCS`; triggers `RequestDiffCalc()`. |
| Drag `ARSlider` | Sets `AR`, **clears `ScaleAR = false`**; if `ArIsLocked`, updates `lockedAR`. |
| Drag `ODSlider` | Sets `OD`, **clears `ScaleOD = false` AND `ForceHardrockCirclesize = false`**; if `OdIsLocked`, updates `lockedOD`. |
| Toggle `HPLockCheck` | Lock ON: captures `lockedHP = NewBeatmap.HP`. Lock OFF: **reverts `HP` to `OriginalBeatmap.HP`**. |
| Toggle `CSLockCheck` | Clears `ForceHardrockCirclesize = false`. Lock ON: captures `lockedCS = NewBeatmap.CS`. Lock OFF: **reverts `CS` to `OriginalBeatmap.CS`** (no diffcalc triggered!). |
| Toggle `ARLockCheck` | Lock ON: clears `ScaleAR = false`, captures `lockedAR = NewBeatmap.AR`. Lock OFF: calls `SetScaleAR(true)` (scales AR to current `BpmRate`). |
| Toggle `ODLockCheck` | Clears `ForceHardrockCirclesize = false`. Lock ON: clears `ScaleOD = false`, captures `lockedOD = NewBeatmap.OD`. Lock OFF: calls `SetScaleOD(true)`. |
| Toggle `BpmLockCheck` | Lock ON: captures `lockedBpm = (int)NewBeatmap.Bpm`. Lock OFF: keeps current `BpmRate` (does NOT revert!). |
| Toggle `HRCheck` | Clears `CsIsLocked = false`. ON: `CS = orig.CS * 1.3M`. OFF: `CS = orig.CS`. Triggers `RequestDiffCalc()`. |
| Toggle `ScaleARCheck` | Always clears `ArIsLocked = false`. ON (if not Taiko/Mania): sets `AR = CalculateMultipliedAR(orig, BpmRate)`. OFF: keeps current `AR`. |
| Toggle `ScaleODCheck` | Always clears `OdIsLocked = false`. ON: sets `OD = CalculateMultipliedOD(orig, BpmRate)`. OFF: keeps current `OD`. |
| Click `ResetButton` | Resets HP/CS/AR/OD to original, unlocks all 5 locks, clears `ForceHardrockCirclesize`, sets `ScaleAR=true`, `ScaleOD=true`, `BpmRate=1.0`, `SetRate(1.0)`, triggers `RequestDiffCalc()`. **Does NOT reset `NoSpinners`, `ChangePitch`, or `HighQualityMp3s`!** |

### 6.3 Preset Save & Load Nuances (`BeatmapEditor.cs:980-1115`)
- **`SaveProfile(i)`:** Copies all lock states/values, toggles, and BPM settings. **Important UX rule (`BeatmapEditor.cs:994-1023`):** If `HP` or `CS` differs from original, it is automatically saved as **locked** even if the lock icon wasn't checked. If `ScaleAR` is ON, `ArIsLocked` is forced `false`; else if `AR != orig.AR`, it is saved as `ArIsLocked = true` with `ScaleAR = false`. Same for `OD`/`ScaleOD`.
- **`LoadProfile(i)`:** Applies HP/CS/AR/OD locks (or reverts unlocked ones to original), applies `ForceHardrockCirclesize`, `ChangePitch`, `NoSpinners`, applies `BpmIsLocked ? SetBpm(lockedBpm) : ApplyBpmMultiplier(BpmMultiplier)`, then applies `ScaleAR` and `ScaleOD` **after** BPM rate update (note: in `LoadProfile`, `ScaleAR` does NOT check `Mode != Taiko/Mania`!).
- **Profile Hotkeys (`Alt+Shift+{A|S|D|F}`):** Calls `editor.LoadProfile(whichProfile)` AND immediately triggers `GenerateMapButton_Click` + plays `hotkey.wav` (`MainForm.cs:928-951`)!

### 6.4 `Create Map` Execution Trace (`MainForm.cs:658-667,802-818`, `BeatmapEditor.cs:184-281`)
1. `GenerateMapButton_Click`: checks one-time `HighARODMessageShown` alert (bug: checks `ApproachRate > 10M || ApproachRate > 10M`, missing `OverallDifficulty > 10M`), starts `BackgroundWorker.RunWorkerAsync()`.
2. Worker thread calls `editor.GenerateBeatmap()`:
   - `SetState(GENERATING_BEATMAP)` (marshaled via `mainform.Invoke`) -> button text becomes `"Working..."`, disabled, dark bg.
   - Clones `NewBeatmap` -> `exportBeatmap`; calls `ModifyBeatmapMetadata`.
   - If `compensateForDT`: slows `exportBeatmap` AR, OD, and rate by `1/1.5M`.
   - If `NoSpinners`: removes all spinners.
   - Checks if `Path.Combine(songDir, exportBeatmap.AudioFilename)` already exists (**audio reuse cache**). If missing:
     - Calls `SongSpeedChanger.GenerateAudioFile(...)` -> copies input audio to `<guid><ext>` in app CWD -> decodes to `<guid>.wav` -> runs `soundstretch.exe` -> encodes via LAME to `<AudioFilename>` in app CWD -> deletes 3 temp files.
     - Appends relative MP3 + absolute `.osu` path to `<SongsFolder>\modified_mp3_list.txt`.
   - Saves `exportBeatmap` `.osu` to app CWD (`Path.GetFileName(exportBeatmap.Filename)`).
   - `AddNewBeatmapToSongFolder`: zips **entire existing song folder** into `<songFolderName>.osz` in app CWD -> opens `.osz` in `ZipArchiveMode.Update`, adds new `.osu` and new `.mp3` -> deletes temp `.mp3` -> launches `.osz` via `Process.Start` (`UseShellExecute = true`) so osu! imports it -> deletes temp `.osu` (**leaves `.osz` in app CWD**).
   - `SetState(READY)`.
3. If any exception occurs, `BackgroundWorker_RunWorkerCompleted` displays `MessageBox` (`"Generating Map failed"`), NOTE: `State` remains stuck in `GENERATING_BEATMAP` if an unhandled exception aborts `GenerateBeatmap()` before line 240!

---

## 7. Complete Catalog of Known Bugs, Quirks & Edge Cases in Original Repo

1. **Create Map hotkey hardcoded to `Keys.X` (`MainForm.cs:677`):** `CreateMapHotkeyHandler` checks `k.KeyCode == Keys.X` instead of `Hotkeys[0]`, so rebinding the Create Map hotkey updates the UI subtext and `HookedKeys` but breaks triggering!
2. **CapsLock breaks global hotkeys (`globalKeyboardHook.cs:131`):** `AddModifiers` does `key |= Keys.CapsLock` (`0x14`), corrupting `KeyEventArgs.KeyCode` whenever CapsLock is toggled ON.
3. **Missing `return` on invalid rate (`BeatmapEditor.cs:692-695`):** `if (multiplier < 0.1M)` invokes `BeatmapModified` but forgets `return`, allowing `0` or negative rates (causing `DivideByZeroException` in `SetRate` / `CalculateMultipliedAR`).
4. **High AR/OD dialog checks AR twice (`MainForm.cs:660`):** `ApproachRate > 10M || ApproachRate > 10M` omits `OverallDifficulty > 10M`.
5. **Stuck `GENERATING_BEATMAP` on error (`BeatmapEditor.cs:184-241`):** No `try/finally` around `SetState(EditorState.READY)`; any audio/zip error permanently locks UI until restart.
6. **Unbounded re-entrancy in `OsuRunningTimer_Tick` (`MainForm.cs:722-734`):** `async void` timer tick sleeps `5000ms` on `false -> true` transition while timer keeps firing every `500ms`.
7. **Thread-safety & race conditions:**
   - `BeatmapEditor.serviceBeatmapRequestLocked` / `serviceDiffCalcRequestLocked` are plain non-volatile `bool`s, `mapChangeRequests` / `diffCalcRequests` lists grow unboundedly forever (never cleared!), and `BeatmapEditor` mutates `NewBeatmap` on UI thread while `DifficultyCalculator` reads/saves `NewBeatmap` on a `Task.Run` thread.
   - `Program.cs:31` sets `Application.CurrentCulture = en-US` only on the UI thread; `Task.Run` / `BackgroundWorker` threads inherit OS culture! (Critical for comma-decimal locales when `SongSpeedChanger` formats `-tempo=` / `-pitch=`!).
8. **GDI / File Handle Leaks:**
   - `MainForm.cs:GetSongBackground` calls `Image.FromFile(path)` without copying to memory or disposing previous `Cover`, locking the background image file on disk!
   - `SongDisplay.cs:updateIcon` never assigns `_lastMode`/`_lastColor`, leaking a new `50×50` `Bitmap` on every 33ms animation tick.
   - `MainForm.cs:UpdateHpCsArOdDisplay` allocates `new Font(...)` on every update without disposing.
   - `OsuButton.cs:GetFrame`, `OptionSlider.cs:OnPaint`, `IconButton.cs`, `ToggleIconButton.cs` allocate undisposed `Pen`/`SolidBrush`/`Font` objects every paint frame (60fps!).
9. **ZIP collision & leftover `.osz` (`BeatmapEditor.cs:246-266`):** `ZipFile.CreateFromDirectory` includes existing `.osu` files; if user regenerates identical settings, `archive.CreateEntryFromFile` creates a duplicate ZIP entry. Also `outputOsz` is never cleaned up, and `Path.GetFileNameWithoutExtension(songFolder)` truncates folder names containing dots (e.g. `12345 Artist - Song feat. X` -> `12345 Artist - Song feat.osz`).
10. **Parser quirks in `FsBeatmapParser`:**
    - `Colours.fs:49`: `SliderBorder` dropped due to duplicate `"SliderTrackOverride"` case.
    - `BeatmapEditor.cs:807`: `BeatmapID == 0` (unsubmitted/legacy maps) matches the first non-`osutrainer` diff in the folder instead of the right diff.
    - `MainForm.cs:709`: `previousBeatmapRead` compares filename only, not folder+filename.
    - `BeatmapEditor.cs:937`: `SaveProfilesToDisk` error message wrongly says `"version.txt"` instead of `"userprofiles.txt"`.
    - `ToggleIconButton.cs:32`: `OnMouseDown` calls `base.OnMouseLeave(e)` instead of `base.OnMouseDown(e)`.
    - `BeatmapEditor.cs:709-710`: Changing BPM with `HR Circlesize` active unexpectedly multiplies OD by `1.4x` (up to 10).
    - `BeatmapEditor.cs:595,651`: Editing OD or toggling OD lock unexpectedly turns OFF `HR Circlesize`.
    - `BeatmapEditor.cs:631`: Unlocking CS reverts CS to original without calling `RequestDiffCalc()` (stale star rating).
    - No single-instance mutex (`Program.cs`) — multiple instances can launch and collide on `"temp.osu"` and `"userprofiles.txt"`.
