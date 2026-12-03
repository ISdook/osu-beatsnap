using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OsuBeatsnap.Core.Difficulty;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Beatmaps;

/// <summary>Rate scaling, spinner removal and export metadata rules (01_REPO_ANALYSIS.md §4.5, §5.6).</summary>
public static class BeatmapMutator
{
    /// <summary>|multiplier - 1| above this means "the audio / map really changed speed".</summary>
    public const decimal RateEpsilon = 0.001m;

    /// <summary>Smallest rate the editor accepts from the user (original bug: no <c>return</c> after rejecting).</summary>
    public const decimal MinUserRate = 0.1m;

    /// <summary>Largest rate the editor accepts from the user.</summary>
    public const decimal MaxUserRate = 5.0m;

    public static bool IsValidUserRate(decimal rate) => rate >= MinUserRate && rate <= MaxUserRate;

    /// <summary>
    /// Recomputes every timestamp of the working copy from the immutable original:
    /// hit objects / events / timing point times are truncated <c>int(t / rate)</c>; uninherited <c>beatLength</c> is divided by
    /// <paramref name="rate"/> (inherited SV lines keep theirs); <c>PreviewTime</c> becomes <c>int((1/rate) * original)</c>.
    /// </summary>
    public static void SetRate(BeatmapDocument doc, decimal rate)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        if (rate <= 0m) throw new ArgumentOutOfRangeException(nameof(rate), "rate must be positive");

        BeatmapAst o = doc.Original;
        BeatmapWorking w = doc.Working;

        w.TimingPoints = o.TimingPoints
            .Select(tp => tp.Uninherited
                ? tp with { Time = HitObject.Scale(tp.Time, rate), BeatLength = tp.BeatLength / rate }
                : tp with { Time = HitObject.Scale(tp.Time, rate) })
            .ToList();

        w.HitObjects = o.HitObjects
            .Where(h => !(w.SpinnersRemoved && h.IsSpinner))
            .Select(h => h.WithRate(rate))
            .ToList();

        w.Events = o.Events.Select(e => ScaleEvent(e, rate)).ToList();

        int originalPreview = (int)BeatmapDocument.ReadDecimal(o.General, "PreviewTime", -1m);
        w.PreviewTime = originalPreview < 0 ? originalPreview : (int)((1m / rate) * originalPreview); // -1 means "no preview": keep it

        doc.Rate = rate;
    }

    private static BeatmapEvent ScaleEvent(BeatmapEvent e, decimal rate)
    {
        switch (e)
        {
            case VideoEvent v: return v with { StartTime = HitObject.Scale(v.StartTime, rate) };
            case BreakEvent b: return b with { Start = HitObject.Scale(b.Start, rate), End = HitObject.Scale(b.End, rate) };
            default: return e; // background (static) and comment / storyboard lines are never scaled
        }
    }

    public static void RemoveSpinners(BeatmapDocument doc)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        doc.Working.SpinnersRemoved = true;
        doc.Working.HitObjects = doc.Working.HitObjects.Where(h => !h.IsSpinner).ToList();
    }

    // ---- export naming ----------------------------------------------------------------------------------------

    /// <summary>Strips the characters Windows does not allow in file names: <c>" * \ / ? &lt; &gt; | :</c>.</summary>
    public static string NormalizeText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text!.Length);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': case '*': case '\\': case '/': case '?': case '<': case '>': case '|': case ':':
                    continue;
                default:
                    sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Whether the exported map needs a new (re-encoded) audio file.</summary>
    public static bool NeedsNewAudio(decimal multiplier, bool preDoubleTime)
        => preDoubleTime || Math.Abs(multiplier - 1m) > RateEpsilon;

    /// <summary>
    /// File name of the exported audio: <c>{base} {m:0.000}x[ withDT][ (pitch lowered|raised)].mp3</c>, or the unchanged original
    /// name when neither the rate nor DT compensation changes the audio.
    /// </summary>
    public static string GetExportAudioFilename(string originalAudioFilename, decimal multiplier, bool preDoubleTime, bool changePitch)
    {
        if (!NeedsNewAudio(multiplier, preDoubleTime)) return originalAudioFilename;

        string baseName = Path.GetFileNameWithoutExtension(originalAudioFilename);
        var sb = new StringBuilder(baseName);
        sb.Append(' ').Append(multiplier.ToString("0.000", CultureInfo.InvariantCulture)).Append('x');
        if (preDoubleTime) sb.Append(" withDT");
        if (changePitch && Math.Abs(multiplier - 1m) > RateEpsilon)
            sb.Append(multiplier < 1m ? " (pitch lowered)" : " (pitch raised)");
        sb.Append(".mp3");
        return sb.ToString();
    }

    /// <summary>
    /// Applies the export metadata rules to <paramref name="target"/> (a clone that is about to be written):
    /// version suffixes, "osubeatsnap" tag, new audio file name and the .osu file name.
    /// <paramref name="newBeatmap"/> is the editor's working beatmap BEFORE any DT compensation.
    /// </summary>
    public static void ModifyMetadata(BeatmapDocument target, BeatmapDocument newBeatmap, BeatmapDocument originalBeatmap, bool preDoubleTime, bool changePitch)
    {
        decimal multiplier = newBeatmap.Rate;
        bool rateChanged = preDoubleTime || Math.Abs(multiplier - 1m) > RateEpsilon;
        bool standardOrCatch = newBeatmap.Mode != GameMode.Taiko && newBeatmap.Mode != GameMode.Mania;

        var version = new StringBuilder(newBeatmap.Version);
        if (rateChanged)
        {
            version.Append(' ')
                   .Append(multiplier.ToString("0.##", CultureInfo.InvariantCulture)).Append("x (")
                   .Append(newBeatmap.Bpm.ToString("0", CultureInfo.InvariantCulture)).Append("bpm)");
        }
        if (newBeatmap.HPDrainRate != originalBeatmap.HPDrainRate)
            version.Append(" HP").Append(newBeatmap.HPDrainRate.ToString("0.#", CultureInfo.InvariantCulture));
        if (standardOrCatch && newBeatmap.CircleSize != originalBeatmap.CircleSize)
            version.Append(" CS").Append(newBeatmap.CircleSize.ToString("0.#", CultureInfo.InvariantCulture));
        if (standardOrCatch && (newBeatmap.ApproachRate != DifficultyMath.CalculateMultipliedAR(originalBeatmap, multiplier) || newBeatmap.ApproachRate > 10m))
            version.Append(" AR").Append(newBeatmap.ApproachRate.ToString("0.#", CultureInfo.InvariantCulture));
        if (newBeatmap.OverallDifficulty != DifficultyMath.CalculateMultipliedOD(originalBeatmap, multiplier) || newBeatmap.OverallDifficulty > 10m)
            version.Append(" OD").Append(newBeatmap.OverallDifficulty.ToString("0.#", CultureInfo.InvariantCulture));
        // the original also had an " nospin" suffix; it is commented out upstream and therefore intentionally absent here

        target.Version = version.ToString();
        if (!target.HasOsuBeatsnapTag)
            target.Tags = string.IsNullOrWhiteSpace(target.Tags) ? "osubeatsnap" : target.Tags.TrimEnd() + " osubeatsnap";

        target.AudioFilename = GetExportAudioFilename(newBeatmap.AudioFilename, multiplier, preDoubleTime, changePitch);
        target.OutputFileName = BuildOsuFileName(target.Artist, target.Title, target.Creator, target.Version);
    }

    public static string BuildOsuFileName(string artist, string title, string creator, string version)
        => NormalizeText(artist) + " - " + NormalizeText(title) + " (" + NormalizeText(creator) + ") [" + NormalizeText(version) + "].osu";
}
