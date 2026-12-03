using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Beatmaps;

/// <summary>Mutable working state of a beatmap; a deep copy of the <see cref="BeatmapAst"/> that edits are applied to.</summary>
public sealed class BeatmapWorking
{
    public List<KeyValueLine> General { get; set; } = new List<KeyValueLine>();
    public List<string> Editor { get; set; } = new List<string>();
    public List<KeyValueLine> Metadata { get; set; } = new List<KeyValueLine>();
    public List<KeyValueLine> Difficulty { get; set; } = new List<KeyValueLine>();
    public List<BeatmapEvent> Events { get; set; } = new List<BeatmapEvent>();
    public List<TimingPoint> TimingPoints { get; set; } = new List<TimingPoint>();
    public List<string> Colours { get; set; } = new List<string>();
    public List<HitObject> HitObjects { get; set; } = new List<HitObject>();

    public decimal HP { get; set; }
    public decimal CS { get; set; }
    public decimal AR { get; set; }
    public decimal OD { get; set; }
    public string AudioFilename { get; set; } = "";
    public int PreviewTime { get; set; } = -1;
    public string Version { get; set; } = "";
    public string Tags { get; set; } = "";
    public bool SpinnersRemoved { get; set; }

    public BeatmapWorking Clone() => new BeatmapWorking
    {
        General = General.ToList(),
        Editor = Editor.ToList(),
        Metadata = Metadata.ToList(),
        Difficulty = Difficulty.ToList(),
        Events = Events.ToList(),
        TimingPoints = TimingPoints.ToList(),
        Colours = Colours.ToList(),
        HitObjects = HitObjects.ToList(),
        HP = HP, CS = CS, AR = AR, OD = OD,
        AudioFilename = AudioFilename,
        PreviewTime = PreviewTime,
        Version = Version,
        Tags = Tags,
        SpinnersRemoved = SpinnersRemoved,
    };
}

/// <summary>
/// A beatmap with an immutable <see cref="Original"/> tree and a mutable <see cref="Working"/> copy. All rate changes are
/// computed from <see cref="Original"/>, so any sequence of <see cref="SetRate"/> calls is drift free.
/// </summary>
public sealed class BeatmapDocument
{
    public BeatmapAst Original { get; }
    public BeatmapWorking Working { get; }

    /// <summary>Absolute path the beatmap was loaded from (empty for generated copies).</summary>
    public string Filename { get; set; }

    /// <summary>File name (without directory) the exported .osu will have; set by <see cref="BeatmapMutator.ModifyMetadata"/>.</summary>
    public string? OutputFileName { get; set; }

    /// <summary>Current rate applied to timestamps (1 = unmodified).</summary>
    public decimal Rate { get; internal set; } = 1m;

    /// <summary>Parsing either succeeds (a document exists) or throws, so a constructed document is always valid.</summary>
    public bool Valid => true;

    public BeatmapDocument(BeatmapAst ast, string filename)
    {
        Original = ast ?? throw new ArgumentNullException(nameof(ast));
        Filename = filename ?? "";
        Working = new BeatmapWorking
        {
            General = ast.General.ToList(),
            Editor = ast.Editor.ToList(),
            Metadata = ast.Metadata.ToList(),
            Difficulty = ast.Difficulty.ToList(),
            Events = ast.Events.ToList(),
            TimingPoints = ast.TimingPoints.ToList(),
            Colours = ast.Colours.ToList(),
            HitObjects = ast.HitObjects.ToList(),
        };
        Working.HP = ReadDecimal(ast.Difficulty, "HPDrainRate", 5m);
        Working.CS = ReadDecimal(ast.Difficulty, "CircleSize", 5m);
        Working.OD = ReadDecimal(ast.Difficulty, "OverallDifficulty", 5m);
        Working.AR = ast.HasApproachRateLine ? ReadDecimal(ast.Difficulty, "ApproachRate", Working.OD) : Working.OD; // old maps: AR = OD
        Working.AudioFilename = Find(ast.General, "AudioFilename") ?? "";
        Working.PreviewTime = (int)ReadDecimal(ast.General, "PreviewTime", -1m);
        Working.Version = Find(ast.Metadata, "Version") ?? "";
        Working.Tags = Find(ast.Metadata, "Tags") ?? "";
    }

    private BeatmapDocument(BeatmapDocument source)
    {
        Original = source.Original;
        Working = source.Working.Clone();
        Filename = source.Filename;
        OutputFileName = source.OutputFileName;
        Rate = source.Rate;
    }

    public BeatmapDocument Clone() => new BeatmapDocument(this);

    // ---- metadata ---------------------------------------------------------------------------------------------

    public string Artist => Find(Working.Metadata, "Artist") ?? "";
    public string Title => Find(Working.Metadata, "Title") ?? "";
    public string Creator => Find(Working.Metadata, "Creator") ?? "";
    public string Version { get => Working.Version; set => Working.Version = value; }
    public string Tags { get => Working.Tags; set => Working.Tags = value; }
    public string AudioFilename { get => Working.AudioFilename; set => Working.AudioFilename = value; }
    public int PreviewTime => Working.PreviewTime;
    public int BeatmapID => (int)ReadDecimal(Working.Metadata, "BeatmapID", 0m);
    public int BeatmapSetID => (int)ReadDecimal(Working.Metadata, "BeatmapSetID", -1m);

    /// <summary>
    /// Makes the difficulty a stand-alone, unsubmitted map (BeatmapID 0, BeatmapSetID -1). osu!lazer marks an existing set for
    /// deletion when it imports an archive whose first .osu carries the same BeatmapSetID, so maps sent to lazer must not keep it.
    /// </summary>
    public void DetachOnlineIds()
    {
        SetMetadataValue("BeatmapID", "0");
        SetMetadataValue("BeatmapSetID", "-1");
    }

    /// <summary>A new difficulty inside an existing set: no BeatmapID of its own (it would duplicate the original's), set id kept.</summary>
    public void ClearBeatmapId() => SetMetadataValue("BeatmapID", "0");

    private void SetMetadataValue(string key, string value)
    {
        int index = Working.Metadata.FindIndex(l => string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase));
        var line = new KeyValueLine(key, value, key + ":" + value);
        if (index >= 0) Working.Metadata[index] = line;
        else Working.Metadata.Add(line);
    }

    public GameMode Mode
    {
        get
        {
            int m = (int)ReadDecimal(Working.General, "Mode", 0m);
            return m >= 0 && m <= 3 ? (GameMode)m : GameMode.Osu;
        }
    }

    /// <summary>First <c>0,_,"file"</c> background entry, or null.</summary>
    public string? BackgroundFilename => Working.Events.OfType<BackgroundEvent>().Select(b => b.File).FirstOrDefault();

    /// <summary>Tags that mark a difficulty as generated: this app's own tag and the one osu-trainer (FunOrange) writes.</summary>
    public static readonly string[] GeneratedTags = { "osubeatsnap", "osutrainer" };

    /// <summary>True for a difficulty generated by osu!beatsnap (or by osu-trainer, whose tag is recognised too).</summary>
    public bool HasOsuBeatsnapTag => Tags.Split(' ').Any(t => GeneratedTags.Any(g => string.Equals(t, g, StringComparison.OrdinalIgnoreCase)));

    // ---- difficulty -------------------------------------------------------------------------------------------

    public decimal HPDrainRate { get => Working.HP; set => Working.HP = value; }
    public decimal CircleSize { get => Working.CS; set => Working.CS = value; }
    public decimal ApproachRate { get => Working.AR; set => Working.AR = value; }
    public decimal OverallDifficulty { get => Working.OD; set => Working.OD = value; }

    // ---- structure --------------------------------------------------------------------------------------------

    public int HitObjectCount => Working.HitObjects.Count;

    public BpmSummary Bpms => BpmCalculator.Calculate(Working.TimingPoints, Working.HitObjects);
    public decimal Bpm => Bpms.Bpm;
    public decimal MinBpm => Bpms.MinBpm;
    public decimal MaxBpm => Bpms.MaxBpm;
    /// <summary>BPM figures of the unmodified file.</summary>
    public BpmSummary OriginalBpms => BpmCalculator.Calculate(Original.TimingPoints, Original.HitObjects);

    /// <summary>Scales every timestamp from the original tree (see <see cref="BeatmapMutator.SetRate"/>).</summary>
    public void SetRate(decimal rate) => BeatmapMutator.SetRate(this, rate);

    /// <summary>Removes every spinner; survives later <see cref="SetRate"/> calls.</summary>
    public void RemoveSpinners() => BeatmapMutator.RemoveSpinners(this);

    // ---- helpers ----------------------------------------------------------------------------------------------

    internal static string? Find(IEnumerable<KeyValueLine> lines, string key)
        => lines.FirstOrDefault(l => l.Key != null && string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;

    internal static decimal ReadDecimal(IEnumerable<KeyValueLine> lines, string key, decimal fallback)
    {
        string? v = Find(lines, key);
        return v != null && decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
    }
}
