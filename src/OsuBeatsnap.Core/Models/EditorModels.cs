using System.Collections.Generic;

namespace OsuBeatsnap.Core.Models;

/// <summary>osu! game modes, numeric values match the <c>Mode:</c> field of the .osu [General] section.</summary>
public enum GameMode
{
    Osu = 0,
    Taiko = 1,
    CatchTheBeat = 2,
    Mania = 3,
}

/// <summary>Editor state machine states (original: <c>EditorState</c>).</summary>
public enum EditorState
{
    NotReady,
    Ready,
    GeneratingBeatmap,
}

/// <summary>Why the editor is in <see cref="EditorState.NotReady"/> (original: <c>BadBeatmapReason</c>).</summary>
public enum BadBeatmapReason
{
    NoBeatmapLoaded,
    ErrorLoadingBeatmap,
    EmptyMap,
}

/// <summary>Result of an oppai star rating run. <see cref="Success"/> is false for non-standard modes or errors.</summary>
public readonly record struct StarRatingResult(decimal Stars, decimal AimStars, decimal SpeedStars, bool Success)
{
    public static StarRatingResult Failed => new StarRatingResult(0m, 0m, 0m, false);
}

/// <summary>Min / dominant / max BPM of a beatmap.</summary>
public readonly record struct BpmSummary(decimal Bpm, decimal MinBpm, decimal MaxBpm);

/// <summary>A generated MP3 that no remaining generated .osu references any more (Delete Unused MP3s dialog row).</summary>
public sealed record UnusedMp3Entry(string FullPath, System.DateTime CreatedLocal, long SizeBytes);

/// <summary>
/// Immutable view-model of everything the main window displays. The BeatmapEditorController publishes a new
/// snapshot after every change; the UI only ever renders snapshots.
/// </summary>
public sealed record EditorSnapshot
{
    public EditorState State { get; init; } = EditorState.NotReady;
    public BadBeatmapReason BadReason { get; init; } = BadBeatmapReason.NoBeatmapLoaded;

    // Banner
    public string? Artist { get; init; }
    public string? Title { get; init; }
    public string? Difficulty { get; init; }
    /// <summary>Absolute path of the background image, or null/empty when the beatmap has none.</summary>
    public string? BackgroundFile { get; init; }
    public GameMode Mode { get; init; } = GameMode.Osu;
    public decimal Stars { get; init; }

    // Original (unmodified) difficulty
    public decimal OriginalHP { get; init; }
    public decimal OriginalCS { get; init; }
    public decimal OriginalAR { get; init; }
    public decimal OriginalOD { get; init; }

    // Working (new) difficulty
    public decimal HP { get; init; }
    public decimal CS { get; init; }
    public decimal AR { get; init; }
    public decimal OD { get; init; }
    /// <summary>AR that the current rate would produce from the original AR (colour baseline).</summary>
    public decimal ScaledAR { get; init; }
    public decimal ScaledOD { get; init; }

    // Locks and toggles
    public bool HpLocked { get; init; }
    public bool CsLocked { get; init; }
    public bool ArLocked { get; init; }
    public bool OdLocked { get; init; }
    public bool BpmLocked { get; init; }
    public bool ScaleAR { get; init; } = true;
    public bool ScaleOD { get; init; } = true;
    public bool HardRockCircleSize { get; init; }
    public bool NoSpinners { get; init; }
    public bool ChangePitch { get; init; }
    public bool HighQualityMp3 { get; init; }

    // Rate / BPM
    public decimal BpmRate { get; init; } = 1m;
    public decimal OldBpm { get; init; }
    public decimal OldMinBpm { get; init; }
    public decimal OldMaxBpm { get; init; }
    public decimal NewBpm { get; init; }
    public decimal NewMinBpm { get; init; }
    public decimal NewMaxBpm { get; init; }

    // Presets / hotkeys
    public IReadOnlyList<string> ProfileNames { get; init; } = new[] { "Profile 1", "Profile 2", "Profile 3", "Profile 4" };
    public string CreateMapHotkeyText { get; init; } = "X";

    /// <summary>True when the working beatmap differs from the original (enables Reset / Create Map).</summary>
    public bool NewMapIsDifferent { get; init; }

    public bool IsNonStandardForCsAr => Mode == GameMode.Taiko || Mode == GameMode.Mania;
}
