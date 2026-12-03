using System;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Editor;

public interface IPresetStore
{
    /// <summary>Reads <c>userprofiles.txt</c> (4 x 17 lines); falls back to "Profile 1".."Profile 4" on any problem.</summary>
    UserProfile[] Load();

    /// <summary>Atomic write (temp file + replace), InvariantCulture.</summary>
    void Save(UserProfile[] profiles);
}

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}

/// <summary>Everything the exporter needs; the beatmaps are private clones the exporter may mutate freely.</summary>
/// <param name="TargetFolder">When set, the new difficulty (and its audio) is written straight into this folder (osu!lazer's
/// "Edit externally" folder of the set) instead of being packed into an .osz and opened.</param>
public sealed record BeatmapExportRequest(
    BeatmapDocument NewBeatmap,
    BeatmapDocument OriginalBeatmap,
    bool NoSpinners,
    bool ChangePitch,
    bool HighQualityMp3,
    string? TargetFolder = null);

public sealed record BeatmapExportResult(string OszPath, string OsuFileName, string AudioFilename, bool AudioGenerated, bool PreDoubleTime)
{
    /// <summary>Set when the difficulty was written into osu!lazer's "Edit externally" folder instead of an .osz.</summary>
    public string? TargetFolder { get; init; }
}

/// <summary>Produces the .osz (new .osu + audio) and hands it to osu! (implemented in Phase 3).</summary>
public interface IBeatmapExporter
{
    Task<BeatmapExportResult> ExportAsync(BeatmapExportRequest request, CancellationToken ct);
}

/// <summary>Marshals work onto the UI thread. The default implementation runs the action inline.</summary>
public interface IUiDispatcher
{
    void Send(Action action);
}

public sealed class InlineDispatcher : IUiDispatcher
{
    public void Send(Action action) => action();
}

public sealed class SynchronizationContextDispatcher : IUiDispatcher
{
    private readonly SynchronizationContext _context;

    public SynchronizationContextDispatcher(SynchronizationContext context) => _context = context ?? throw new ArgumentNullException(nameof(context));

    public void Send(Action action)
    {
        if (SynchronizationContext.Current == _context) action();
        else _context.Post(_ => action(), null);
    }
}
