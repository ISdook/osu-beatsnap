using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Difficulty;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.StarRating;

namespace OsuBeatsnap.Core.Editor;

/// <summary>
/// The editor state machine (01_REPO_ANALYSIS.md §6): owns the original / new beatmap, all locks, toggles and presets and
/// publishes immutable <see cref="EditorSnapshot"/>s. Every public mutator must be called on the dispatcher's (UI) thread;
/// beatmap loading and star rating run on worker threads with latest-wins coalescing and marshal their results back.
/// </summary>
public sealed class BeatmapEditorController : IDisposable
{
    public const string OsuBeatsnapTag = "osubeatsnap";

    private readonly IBeatmapParser _parser;
    private readonly IStarRatingCalculator _starRating;
    private readonly IBeatmapExporter? _exporter;
    private readonly IUiDispatcher _ui;
    private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

    // ---- beatmaps ---------------------------------------------------------------------------------------------
    private BeatmapDocument? _original;
    private BeatmapDocument? _new;

    // ---- load coalescing ----------------------------------------------------------------------------------------
    private readonly object _loadGate = new object();
    private string? _pendingLoadPath;
    private bool _loadLoopRunning;
    private Task _loadLoopTask = Task.FromResult(true);

    // ---- diffcalc coalescing --------------------------------------------------------------------------------------
    private readonly object _diffGate = new object();
    private BeatmapDocument? _pendingDiffClone;
    private long _diffVersion;
    private long _pendingDiffVersion;
    private bool _diffLoopRunning;
    private Task _diffLoopTask = Task.FromResult(true);

    // ---- observable state ---------------------------------------------------------------------------------------
    public EditorState State { get; private set; } = EditorState.NotReady;
    public BadBeatmapReason BadReason { get; private set; } = BadBeatmapReason.NoBeatmapLoaded;
    public StarRatingResult StarRating { get; private set; } = StarRatingResult.Failed;

    public bool HpIsLocked { get; private set; }
    public bool CsIsLocked { get; private set; }
    public bool ArIsLocked { get; private set; }
    public bool OdIsLocked { get; private set; }
    public bool BpmIsLocked { get; private set; }
    public decimal LockedHP { get; private set; } = 4m;
    public decimal LockedCS { get; private set; } = 4m;
    public decimal LockedAR { get; private set; } = 9m;
    public decimal LockedOD { get; private set; } = 8m;
    public int LockedBpm { get; private set; } = 200;

    public bool ScaleAR { get; private set; } = true;
    public bool ScaleOD { get; private set; } = true;
    public bool ForceHardrockCirclesize { get; private set; }
    public bool NoSpinners { get; private set; }
    public bool ChangePitch { get; private set; }
    public bool HighQualityMp3s { get; private set; }
    public decimal BpmRate { get; private set; } = 1m;

    public UserProfile[] UserProfiles { get; private set; } = UserProfile.CreateDefaults();
    public string CreateMapHotkeyText { get; set; } = "X";

    public BeatmapDocument? OriginalBeatmap => _original;
    public BeatmapDocument? NewBeatmap => _new;

    // ---- events (same four as the original) -----------------------------------------------------------------------
    public event Action? StateChanged;
    public event Action? BeatmapSwitched;
    public event Action? BeatmapModified;
    public event Action? ControlsModified;
    /// <summary>Raised after every change with the fresh view-model; the UI only renders these.</summary>
    public event Action<EditorSnapshot>? SnapshotChanged;
    /// <summary>Raised when preset data changed (Save / Rename / Load) so the host can persist <c>userprofiles.txt</c>.</summary>
    public event Action? ProfilesChanged;

    public BeatmapEditorController(IBeatmapParser parser, IStarRatingCalculator starRating, IBeatmapExporter? exporter = null, IUiDispatcher? dispatcher = null)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _starRating = starRating ?? throw new ArgumentNullException(nameof(starRating));
        _exporter = exporter;
        _ui = dispatcher ?? new InlineDispatcher();
    }

    // =================================================================================================================
    //  settings / presets plumbing
    // =================================================================================================================

    /// <summary>Restores persisted locks and toggles. <c>ScaleAR/ScaleOD</c> derive from the locks; HR is never persisted.</summary>
    public void ApplySettings(AppSettings s)
    {
        NoSpinners = s.NoSpinners;
        ChangePitch = s.ChangePitch;
        HighQualityMp3s = s.HighQualityMp3s;
        HpIsLocked = s.HPLockedState; CsIsLocked = s.CSLockedState; ArIsLocked = s.ARLockedState; OdIsLocked = s.ODLockedState;
        BpmIsLocked = s.BpmLockedState;
        LockedHP = s.LockedHPSetting; LockedCS = s.LockedCSSetting; LockedAR = s.LockedARSetting; LockedOD = s.LockedODSetting;
        LockedBpm = (int)s.LockedBpmSetting;
        if (!BpmIsLocked && s.BpmRate > 0m)
            BpmRate = DifficultyMath.Clamp(s.BpmRate, BeatmapMutator.MinUserRate, BeatmapMutator.MaxUserRate);
        ScaleAR = !ArIsLocked;
        ScaleOD = !OdIsLocked;
        Publish(controls: true);
    }

    /// <summary>Copies the persistent part of the editor state into <paramref name="s"/> (everything else is left untouched).</summary>
    public void ExtractSettings(AppSettings s)
    {
        s.NoSpinners = NoSpinners;
        s.ChangePitch = ChangePitch;
        s.HighQualityMp3s = HighQualityMp3s;
        s.HPLockedState = HpIsLocked; s.CSLockedState = CsIsLocked; s.ARLockedState = ArIsLocked; s.ODLockedState = OdIsLocked;
        s.BpmLockedState = BpmIsLocked;
        s.LockedHPSetting = LockedHP; s.LockedCSSetting = LockedCS; s.LockedARSetting = LockedAR; s.LockedODSetting = LockedOD;
        s.LockedBpmSetting = LockedBpm;
        s.BpmRate = BpmRate;
    }

    public void SetProfiles(UserProfile[] profiles)
    {
        if (profiles == null || profiles.Length != UserProfile.ProfileCount) profiles = UserProfile.CreateDefaults();
        UserProfiles = profiles.Select(p => p.Clone()).ToArray();
        Publish();
    }

    // =================================================================================================================
    //  beatmap loading (latest wins)
    // =================================================================================================================

    /// <summary>Queues <paramref name="path"/>; a newer request supersedes any older one that has not been applied yet.</summary>
    public Task RequestBeatmapLoad(string path)
    {
        lock (_loadGate)
        {
            _pendingLoadPath = path;
            if (!_loadLoopRunning)
            {
                _loadLoopRunning = true;
                _loadLoopTask = Task.Run(ServiceLoadRequests);
            }
            return _loadLoopTask;
        }
    }

    private void ServiceLoadRequests()
    {
        while (true)
        {
            string? path;
            lock (_loadGate)
            {
                path = _pendingLoadPath;
                _pendingLoadPath = null;
                if (path == null) { _loadLoopRunning = false; return; }
            }
            if (_lifetime.IsCancellationRequested) { lock (_loadGate) _loadLoopRunning = false; return; }

            LoadOutcome outcome = ReadFromDisk(path);

            bool superseded;
            lock (_loadGate) superseded = _pendingLoadPath != null;
            if (superseded) continue; // a newer selection arrived while parsing: never show the stale map

            _ui.Send(() => ApplyLoad(outcome));
        }
    }

    private sealed class LoadOutcome
    {
        public BeatmapDocument? Document;
        public bool Failed;
    }

    private LoadOutcome ReadFromDisk(string path)
    {
        try
        {
            BeatmapDocument doc = _parser.ParseFile(path);
            if (doc.HasOsuBeatsnapTag)
            {
                BeatmapDocument? source = ResolveOriginalDifficulty(doc);
                if (source != null) doc = source;
            }
            return new LoadOutcome { Document = doc };
        }
        catch (Exception ex) when (ex is BeatmapParseException || ex is IOException || ex is UnauthorizedAccessException
                                   || ex is FormatException || ex is OverflowException || ex is ArgumentException)
        {
            Logging.AppLog.Warn("could not load beatmap " + path, ex);
            return new LoadOutcome { Failed = true };
        }
    }

    /// <summary>
    /// A generated (tagged) difficulty maps back to the diff it came from: same BeatmapID and not tagged itself. Unsubmitted
    /// maps (BeatmapID 0) have no usable ID, so there the original is the untagged diff whose Version is the longest prefix of
    /// the generated Version.
    /// </summary>
    private BeatmapDocument? ResolveOriginalDifficulty(BeatmapDocument tagged)
    {
        string? folder = Path.GetDirectoryName(tagged.Filename);
        if (folder == null || !Directory.Exists(folder)) return null;

        BeatmapDocument? best = null;
        foreach (string file in Directory.EnumerateFiles(folder, "*.osu"))
        {
            if (string.Equals(Path.GetFullPath(file), tagged.Filename, StringComparison.OrdinalIgnoreCase)) continue;
            BeatmapDocument candidate;
            try { candidate = _parser.ParseFile(file); }
            catch (Exception ex) when (ex is BeatmapParseException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is OverflowException)
            { continue; }
            if (candidate.HasOsuBeatsnapTag) continue;

            if (tagged.BeatmapID != 0)
            {
                if (candidate.BeatmapID == tagged.BeatmapID) return candidate;
            }
            else if (candidate.BeatmapID == 0
                     && candidate.Version.Length > 0
                     && tagged.Version.StartsWith(candidate.Version, StringComparison.Ordinal)
                     && string.Equals(candidate.Title, tagged.Title, StringComparison.Ordinal)
                     && string.Equals(candidate.Creator, tagged.Creator, StringComparison.Ordinal)
                     && (best == null || candidate.Version.Length > best.Version.Length))
            {
                best = candidate;
            }
        }
        return best;
    }

    /// <summary>Loads synchronously (used by tests and by hosts that already run off-thread). Applies on the dispatcher.</summary>
    public void LoadBeatmap(string path)
    {
        LoadOutcome outcome = ReadFromDisk(path);
        _ui.Send(() => ApplyLoad(outcome));
    }

    private void ApplyLoad(LoadOutcome outcome)
    {
        if (State == EditorState.GeneratingBeatmap) return; // the map being exported must not change underneath the exporter

        if (outcome.Failed || outcome.Document == null)
        {
            SetNotReady(BadBeatmapReason.ErrorLoadingBeatmap);
            return;
        }

        BeatmapDocument doc = outcome.Document;
        if (doc.HitObjectCount == 0)
        {
            _original = doc;
            _new = null;
            SetNotReady(BadBeatmapReason.EmptyMap);
            return;
        }
        if (doc.OriginalBpms.Bpm <= 0m)
        {
            SetNotReady(BadBeatmapReason.ErrorLoadingBeatmap); // no uninherited timing point: BPM math is impossible
            return;
        }

        _original = doc;
        _new = doc.Clone();
        bool stdOrCatch = _new.Mode != GameMode.Taiko && _new.Mode != GameMode.Mania;

        // precedence (§6.1): BPM lock / persisted rate -> scale AR -> scale OD -> locks override -> HR overrides the CS lock
        if (BpmIsLocked) SetBpmInternal(LockedBpm);
        else _new.SetRate(BpmRate);
        if (ScaleAR && stdOrCatch) _new.ApproachRate = DifficultyMath.CalculateMultipliedAR(_original, BpmRate);
        if (ScaleOD) _new.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(_original, BpmRate);
        if (HpIsLocked) _new.HPDrainRate = LockedHP;
        if (CsIsLocked && stdOrCatch) _new.CircleSize = LockedCS;
        if (ArIsLocked && stdOrCatch) _new.ApproachRate = LockedAR;
        if (OdIsLocked) _new.OverallDifficulty = LockedOD;
        if (ForceHardrockCirclesize && stdOrCatch) _new.CircleSize = DifficultyMath.HardRockCircleSize(_original.CircleSize);

        StarRating = StarRatingResult.Failed;
        BadReason = BadBeatmapReason.NoBeatmapLoaded;
        SetState(EditorState.Ready, notify: false);
        RequestDiffCalc();
        Publish(state: true, switched: true, modified: true, controls: true);
    }

    private void SetNotReady(BadBeatmapReason reason)
    {
        StarRating = StarRatingResult.Failed;
        BadReason = reason;
        if (reason != BadBeatmapReason.EmptyMap) { _original = null; _new = null; }
        SetState(EditorState.NotReady, notify: false);
        Interlocked.Increment(ref _diffVersion); // invalidates any in-flight star rating
        Publish(state: true, switched: true);
    }

    /// <summary>Forgets the current beatmap (e.g. osu! closed).</summary>
    public void ClearBeatmap()
    {
        if (State == EditorState.GeneratingBeatmap) return;
        _original = null;
        _new = null;
        SetNotReady(BadBeatmapReason.NoBeatmapLoaded);
    }

    private void SetState(EditorState state, bool notify = true)
    {
        State = state;
        if (notify) Publish(state: true);
    }

    // =================================================================================================================
    //  sliders / locks / toggles (§6.2)
    // =================================================================================================================

    private bool Active => State == EditorState.Ready && _new != null && _original != null;

    public void SetHP(decimal value)
    {
        if (!Active) return;
        _new!.HPDrainRate = value;
        if (HpIsLocked) LockedHP = value;
        Publish(modified: true, controls: true);
    }

    public void SetCS(decimal value)
    {
        if (!Active) return;
        _new!.CircleSize = value;
        ForceHardrockCirclesize = false;
        if (CsIsLocked) LockedCS = value;
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void SetAR(decimal value)
    {
        if (!Active) return;
        _new!.ApproachRate = value;
        ScaleAR = false;
        if (ArIsLocked) LockedAR = value;
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void SetOD(decimal value)
    {
        if (!Active) return;
        _new!.OverallDifficulty = value;
        ScaleOD = false;
        ForceHardrockCirclesize = false;
        if (OdIsLocked) LockedOD = value;
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void ToggleHpLock(bool locked)
    {
        if (!Active) return;
        HpIsLocked = locked;
        if (locked) LockedHP = _new!.HPDrainRate;
        else _new!.HPDrainRate = _original!.HPDrainRate;
        Publish(modified: true, controls: true);
    }

    public void ToggleCsLock(bool locked)
    {
        if (!Active) return;
        ForceHardrockCirclesize = false;
        CsIsLocked = locked;
        if (locked) LockedCS = _new!.CircleSize;
        else _new!.CircleSize = _original!.CircleSize;
        RequestDiffCalc(); // original bug: unlocking CS left a stale star rating
        Publish(modified: true, controls: true);
    }

    public void ToggleArLock(bool locked)
    {
        if (!Active) return;
        ArIsLocked = locked;
        if (locked)
        {
            ScaleAR = false;
            LockedAR = _new!.ApproachRate;
            Publish(modified: true, controls: true);
        }
        else
        {
            SetScaleAR(true);
        }
    }

    public void ToggleOdLock(bool locked)
    {
        if (!Active) return;
        ForceHardrockCirclesize = false;
        OdIsLocked = locked;
        if (locked)
        {
            ScaleOD = false;
            LockedOD = _new!.OverallDifficulty;
            RequestDiffCalc();
            Publish(modified: true, controls: true);
        }
        else
        {
            SetScaleOD(true);
        }
    }

    public void ToggleBpmLock(bool locked)
    {
        if (!Active) return;
        BpmIsLocked = locked;
        if (locked) LockedBpm = (int)Math.Round(_new!.Bpm, MidpointRounding.AwayFromZero);
        Publish(controls: true); // unlocking keeps the current rate on purpose
    }

    public void SetHardRockCircleSize(bool on)
    {
        if (!Active) return;
        CsIsLocked = false;
        ForceHardrockCirclesize = on;
        if (_new!.Mode != GameMode.Taiko && _new.Mode != GameMode.Mania)
            _new.CircleSize = on ? DifficultyMath.HardRockCircleSize(_original!.CircleSize) : _original!.CircleSize;
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void SetScaleAR(bool on)
    {
        if (!Active) return;
        ArIsLocked = false;
        ScaleAR = on;
        if (on && _new!.Mode != GameMode.Taiko && _new.Mode != GameMode.Mania)
            _new.ApproachRate = DifficultyMath.CalculateMultipliedAR(_original!, BpmRate);
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void SetScaleOD(bool on)
    {
        if (!Active) return;
        OdIsLocked = false;
        ScaleOD = on;
        if (on) _new!.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(_original!, BpmRate);
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    public void SetNoSpinners(bool on) { NoSpinners = on; Publish(controls: true); }
    public void SetChangePitch(bool on) { ChangePitch = on; Publish(controls: true); }
    public void SetHighQualityMp3s(bool on) { HighQualityMp3s = on; Publish(controls: true); }

    // ---- rate / bpm ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Applies a rate. Values below 0.1 are rejected (the view reverts its text; original bug: no <c>return</c> here), values
    /// above 5 are clamped. Returns whether the rate was applied.
    /// </summary>
    public bool ApplyBpmMultiplier(decimal multiplier)
    {
        if (!Active) return false;
        if (multiplier < BeatmapMutator.MinUserRate)
        {
            Publish(modified: true, controls: true); // lets the UI restore the previous text
            return false;
        }
        ApplyRateInternal(Math.Min(multiplier, BeatmapMutator.MaxUserRate));
        if (BpmIsLocked) LockedBpm = (int)Math.Round(_new!.Bpm, MidpointRounding.AwayFromZero);
        RequestDiffCalc();
        Publish(modified: true, controls: true);
        return true;
    }

    /// <summary>Sets the target (new) BPM as a whole number; the rate becomes <c>bpm / originalBpm</c> clamped to [0.1, 5].</summary>
    public bool SetBpm(int bpm)
    {
        if (!Active) return false;
        if (bpm <= 0) { Publish(modified: true, controls: true); return false; }
        SetBpmInternal(bpm);
        RequestDiffCalc();
        Publish(modified: true, controls: true);
        return true;
    }

    private void SetBpmInternal(int bpm)
    {
        decimal rawRate = (decimal)bpm / _original!.OriginalBpms.Bpm;
        decimal rate = DifficultyMath.Clamp(rawRate, BeatmapMutator.MinUserRate, BeatmapMutator.MaxUserRate);
        ApplyRateInternal(rate);
        if (BpmIsLocked)
            LockedBpm = rate == rawRate ? bpm : (int)Math.Round(_new!.Bpm, MidpointRounding.AwayFromZero);
    }

    private void ApplyRateInternal(decimal rate)
    {
        BpmRate = rate;
        _new!.SetRate(rate);
        if (ScaleAR && !ArIsLocked && _new.Mode != GameMode.Taiko && _new.Mode != GameMode.Mania)
            _new.ApproachRate = DifficultyMath.CalculateMultipliedAR(_original!, rate);
        if (ScaleOD && !OdIsLocked)
        {
            decimal od = DifficultyMath.CalculateMultipliedOD(_original!, rate);
            // original artifact (BeatmapEditor.cs:709): with HR Circlesize active the scaled OD is multiplied by 1.4 (max 10)
            _new.OverallDifficulty = ForceHardrockCirclesize ? DifficultyMath.Clamp(od * 1.4m, 0m, 10m) : od;
        }
    }

    // ---- reset --------------------------------------------------------------------------------------------------

    /// <summary>Back to the original map: HP/CS/AR/OD, all 5 locks, HR, rate 1.0, Scale AR/OD on. Keeps NoSpinners/ChangePitch/HighQuality.</summary>
    public void Reset()
    {
        if (!Active) return;
        _new!.HPDrainRate = _original!.HPDrainRate;
        _new.CircleSize = _original.CircleSize;
        _new.ApproachRate = _original.ApproachRate;
        _new.OverallDifficulty = _original.OverallDifficulty;
        HpIsLocked = CsIsLocked = ArIsLocked = OdIsLocked = BpmIsLocked = false;
        ForceHardrockCirclesize = false;
        ScaleAR = true;
        ScaleOD = true;
        BpmRate = 1m;
        _new.SetRate(1m);
        RequestDiffCalc();
        Publish(modified: true, controls: true);
    }

    // =================================================================================================================
    //  presets (§6.3)
    // =================================================================================================================

    public void RenameProfile(int index, string name)
    {
        if (index < 0 || index >= UserProfile.ProfileCount) return;
        if (string.IsNullOrWhiteSpace(name)) return;
        UserProfiles[index].Name = name.Trim();
        Publish();
        ProfilesChanged?.Invoke();
    }

    public void SaveProfile(int index)
    {
        if (!Active || index < 0 || index >= UserProfile.ProfileCount) return;
        UserProfile p = UserProfiles[index];

        // HP / CS that differ from the original are saved as locked even if the lock icon is off
        p.LockedHP = _new!.HPDrainRate;
        p.HpIsLocked = HpIsLocked || _new.HPDrainRate != _original!.HPDrainRate;
        p.LockedCS = _new.CircleSize;
        p.CsIsLocked = CsIsLocked || _new.CircleSize != _original!.CircleSize;

        p.LockedAR = _new.ApproachRate;
        if (ScaleAR) { p.ScaleAR = true; p.ArIsLocked = false; }
        else
        {
            p.ScaleAR = false;
            p.ArIsLocked = ArIsLocked || _new.ApproachRate != _original!.ApproachRate;
        }

        p.LockedOD = _new.OverallDifficulty;
        if (ScaleOD) { p.ScaleOD = true; p.OdIsLocked = false; }
        else
        {
            p.ScaleOD = false;
            p.OdIsLocked = OdIsLocked || _new.OverallDifficulty != _original!.OverallDifficulty;
        }

        p.ForceHardrockCirclesize = ForceHardrockCirclesize;
        p.ChangePitch = ChangePitch;
        p.NoSpinners = NoSpinners;
        p.BpmIsLocked = BpmIsLocked;
        p.LockedBpm = BpmIsLocked ? LockedBpm : (int)Math.Round(_new.Bpm, MidpointRounding.AwayFromZero);
        p.BpmMultiplier = BpmRate;

        Publish();
        ProfilesChanged?.Invoke();
    }

    public void LoadProfile(int index)
    {
        if (!Active || index < 0 || index >= UserProfile.ProfileCount) return;
        UserProfile p = UserProfiles[index];
        bool stdOrCatch = _new!.Mode != GameMode.Taiko && _new.Mode != GameMode.Mania;

        HpIsLocked = p.HpIsLocked;
        if (HpIsLocked) { LockedHP = p.LockedHP; _new.HPDrainRate = LockedHP; }
        else _new.HPDrainRate = _original!.HPDrainRate;

        CsIsLocked = p.CsIsLocked;
        if (CsIsLocked) { LockedCS = p.LockedCS; if (stdOrCatch) _new.CircleSize = LockedCS; }
        else _new.CircleSize = _original!.CircleSize;

        ArIsLocked = p.ArIsLocked;
        if (ArIsLocked) { LockedAR = p.LockedAR; if (stdOrCatch) _new.ApproachRate = LockedAR; }
        else _new.ApproachRate = _original!.ApproachRate;

        OdIsLocked = p.OdIsLocked;
        if (OdIsLocked) { LockedOD = p.LockedOD; _new.OverallDifficulty = LockedOD; }
        else _new.OverallDifficulty = _original!.OverallDifficulty;

        ForceHardrockCirclesize = p.ForceHardrockCirclesize;
        if (ForceHardrockCirclesize && stdOrCatch) _new.CircleSize = DifficultyMath.HardRockCircleSize(_original!.CircleSize);
        ChangePitch = p.ChangePitch;
        NoSpinners = p.NoSpinners;

        // the scale flags are in place before the rate is applied, so the rate step scales (or leaves alone) correctly
        ScaleAR = p.ScaleAR;
        ScaleOD = p.ScaleOD;
        BpmIsLocked = p.BpmIsLocked;
        LockedBpm = p.LockedBpm;
        if (BpmIsLocked) SetBpmInternal(LockedBpm);
        else ApplyRateInternal(DifficultyMath.Clamp(p.BpmMultiplier, BeatmapMutator.MinUserRate, BeatmapMutator.MaxUserRate));

        if (ScaleAR && !ArIsLocked && stdOrCatch) _new.ApproachRate = DifficultyMath.CalculateMultipliedAR(_original!, BpmRate);
        if (ScaleOD && !OdIsLocked) _new.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(_original!, BpmRate);

        RequestDiffCalc();
        Publish(modified: true, controls: true);
        ProfilesChanged?.Invoke();
    }

    // =================================================================================================================
    //  generation
    // =================================================================================================================

    /// <summary>
    /// True when the new map differs from the original in anything an exported map would contain: a difficulty value, the rate,
    /// or removed spinners.
    /// </summary>
    public bool NewMapIsDifferent()
    {
        if (!Active) return false;
        BeatmapDocument n = _new!, o = _original!;
        if (n.HPDrainRate != o.HPDrainRate || n.CircleSize != o.CircleSize
            || n.ApproachRate != o.ApproachRate || n.OverallDifficulty != o.OverallDifficulty) return true;
        if (Math.Abs(BpmRate - 1m) > BeatmapMutator.RateEpsilon) return true;
        return NoSpinners && o.Original.HitObjects.Any(h => h.IsSpinner);
    }

    /// <summary>
    /// Exports the current map. The state ALWAYS returns to Ready (original bug: an exception left the UI stuck in
    /// "Working..."); the exception, if any, is rethrown to the caller after the state has been restored.
    /// </summary>
    /// <summary>Folder the next export writes into directly (osu!lazer "Edit externally"); cleared by that export.</summary>
    public string? ExportTargetFolder { get; set; }

    public async Task<BeatmapExportResult> GenerateBeatmapAsync()
    {
        if (_exporter == null) throw new InvalidOperationException("no exporter configured");
        if (!Active) throw new InvalidOperationException("no beatmap is loaded");
        if (State == EditorState.GeneratingBeatmap) throw new InvalidOperationException("a map is already being generated");

        string? target = ExportTargetFolder;
        ExportTargetFolder = null; // one export only
        var request = new BeatmapExportRequest(_new!.Clone(), _original!, NoSpinners, ChangePitch, HighQualityMp3s, target);
        SetState(EditorState.GeneratingBeatmap);
        try
        {
            return await _exporter.ExportAsync(request, _lifetime.Token) is { } result ? result : throw new InvalidOperationException("exporter returned nothing");
        }
        finally
        {
            _ui.Send(() => SetState(EditorState.Ready));
        }
    }

    // =================================================================================================================
    //  star rating (latest wins)
    // =================================================================================================================

    /// <summary>Recalculates the star rating of the current new map in the background; stale results are discarded.</summary>
    public Task RequestDiffCalc()
    {
        if (_new == null || State == EditorState.NotReady) return Task.FromResult(true);

        BeatmapDocument snapshotClone = _new.Clone(); // the worker never touches the live beatmap
        lock (_diffGate)
        {
            _pendingDiffClone = snapshotClone;
            _pendingDiffVersion = Interlocked.Increment(ref _diffVersion);
            if (!_diffLoopRunning)
            {
                _diffLoopRunning = true;
                _diffLoopTask = Task.Run(ServiceDiffRequests);
            }
            return _diffLoopTask;
        }
    }

    private async Task ServiceDiffRequests()
    {
        while (true)
        {
            BeatmapDocument? clone;
            long version;
            lock (_diffGate)
            {
                clone = _pendingDiffClone;
                version = _pendingDiffVersion;
                _pendingDiffClone = null;
                if (clone == null) { _diffLoopRunning = false; return; }
            }

            StarRatingResult result;
            try { result = await _starRating.CalculateAsync(clone, _lifetime.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { lock (_diffGate) _diffLoopRunning = false; return; }
            catch (Exception) { result = StarRatingResult.Failed; }

            bool newerPending;
            lock (_diffGate) newerPending = _pendingDiffClone != null;
            if (newerPending || version != Interlocked.Read(ref _diffVersion)) continue; // stale

            _ui.Send(() =>
            {
                if (Interlocked.Read(ref _diffVersion) != version || _new == null) return; // map or settings changed meanwhile
                StarRating = result;
                Publish(modified: true);
            });
        }
    }

    // =================================================================================================================
    //  snapshot / events
    // =================================================================================================================

    public EditorSnapshot Snapshot => BuildSnapshot();

    private EditorSnapshot BuildSnapshot()
    {
        var names = UserProfiles.Select(p => p.Name).ToArray();
        if (State == EditorState.NotReady || _original == null)
        {
            BeatmapDocument? shown = State == EditorState.NotReady && BadReason == BadBeatmapReason.EmptyMap ? _original : null;
            return new EditorSnapshot
            {
                State = EditorState.NotReady,
                BadReason = BadReason,
                // an empty map still shows its banner (with the "empty map" badge)
                Artist = shown?.Artist,
                Title = shown?.Title,
                Difficulty = shown?.Version,
                BackgroundFile = shown == null ? null : ResolveBackground(shown),
                Mode = shown?.Mode ?? GameMode.Osu,
                HpLocked = HpIsLocked, CsLocked = CsIsLocked, ArLocked = ArIsLocked, OdLocked = OdIsLocked, BpmLocked = BpmIsLocked,
                ScaleAR = ScaleAR, ScaleOD = ScaleOD, HardRockCircleSize = ForceHardrockCirclesize,
                NoSpinners = NoSpinners, ChangePitch = ChangePitch, HighQualityMp3 = HighQualityMp3s,
                ProfileNames = names,
                CreateMapHotkeyText = CreateMapHotkeyText,
            };
        }

        BeatmapDocument o = _original, n = _new ?? _original;
        BpmSummary oldBpm = o.OriginalBpms, newBpm = n.Bpms;
        string? background = ResolveBackground(o);

        return new EditorSnapshot
        {
            State = State,
            BadReason = BadReason,
            Artist = o.Artist,
            Title = o.Title,
            Difficulty = o.Version,
            BackgroundFile = background,
            Mode = o.Mode,
            Stars = StarRating.Success ? StarRating.Stars : 0m,
            OriginalHP = o.HPDrainRate, OriginalCS = o.CircleSize, OriginalAR = o.ApproachRate, OriginalOD = o.OverallDifficulty,
            HP = n.HPDrainRate, CS = n.CircleSize, AR = n.ApproachRate, OD = n.OverallDifficulty,
            ScaledAR = DifficultyMath.CalculateMultipliedAR(o, BpmRate),
            ScaledOD = DifficultyMath.CalculateMultipliedOD(o, BpmRate),
            HpLocked = HpIsLocked, CsLocked = CsIsLocked, ArLocked = ArIsLocked, OdLocked = OdIsLocked, BpmLocked = BpmIsLocked,
            ScaleAR = ScaleAR, ScaleOD = ScaleOD, HardRockCircleSize = ForceHardrockCirclesize,
            NoSpinners = NoSpinners, ChangePitch = ChangePitch, HighQualityMp3 = HighQualityMp3s,
            BpmRate = BpmRate,
            OldBpm = oldBpm.Bpm, OldMinBpm = oldBpm.MinBpm, OldMaxBpm = oldBpm.MaxBpm,
            NewBpm = newBpm.Bpm, NewMinBpm = newBpm.MinBpm, NewMaxBpm = newBpm.MaxBpm,
            ProfileNames = names,
            CreateMapHotkeyText = CreateMapHotkeyText,
            NewMapIsDifferent = NewMapIsDifferent(),
        };
    }

    private static string? ResolveBackground(BeatmapDocument map)
    {
        string? file = map.BackgroundFilename;
        string? folder = Path.GetDirectoryName(map.Filename);
        if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(folder)) return null;
        try
        {
            string full = Path.Combine(folder, file);
            return File.Exists(full) ? full : null;
        }
        catch (ArgumentException) { return null; } // illegal path characters in the event line
    }

    private void Publish(bool state = false, bool switched = false, bool modified = false, bool controls = false)
    {
        if (state) StateChanged?.Invoke();
        if (switched) BeatmapSwitched?.Invoke();
        if (modified) BeatmapModified?.Invoke();
        if (controls) ControlsModified?.Invoke();
        SnapshotChanged?.Invoke(BuildSnapshot());
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
