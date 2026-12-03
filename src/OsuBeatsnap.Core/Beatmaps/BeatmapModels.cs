using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace OsuBeatsnap.Core.Beatmaps;

/// <summary>Thrown by <see cref="IBeatmapParser"/> for files that are not (or not fully) valid .osu beatmaps (System.IO.InvalidDataException is sealed on net48).</summary>
public sealed class BeatmapParseException : Exception
{
    public BeatmapParseException(string message) : base(message) { }
    public BeatmapParseException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>One <c>Key: Value</c> line of [General]/[Metadata]/[Difficulty], or an unrecognised line kept verbatim.</summary>
public sealed class KeyValueLine
{
    /// <summary>Null for comment / unparsable lines (they are written back untouched).</summary>
    public string? Key { get; }
    public string Value { get; }
    /// <summary>The exact source line; written back when the line was not modified.</summary>
    public string Raw { get; }

    public KeyValueLine(string? key, string value, string raw)
    {
        Key = key;
        Value = value;
        Raw = raw;
    }

    public static KeyValueLine Parse(string line)
    {
        string trimmed = line.Trim();
        int idx = trimmed.IndexOf(':');
        if (trimmed.Length == 0 || trimmed.StartsWith("//", StringComparison.Ordinal) || idx <= 0)
            return new KeyValueLine(null, "", line);
        return new KeyValueLine(trimmed.Substring(0, idx).Trim(), trimmed.Substring(idx + 1).Trim(), line);
    }

    public KeyValueLine WithValue(string value, string separator) => new KeyValueLine(Key, value, Key + separator + value);
}

/// <summary>A [TimingPoints] line. <see cref="Time"/> is truncated to an int exactly like the original parser.</summary>
public sealed record TimingPoint(int Time, decimal BeatLength, int Meter, int SampleSet, int SampleIndex, int Volume, bool Uninherited, int Effects)
{
    public string Serialize() => string.Join(",",
        Time.ToString(CultureInfo.InvariantCulture),
        BeatLength.ToString(CultureInfo.InvariantCulture),
        Meter.ToString(CultureInfo.InvariantCulture),
        SampleSet.ToString(CultureInfo.InvariantCulture),
        SampleIndex.ToString(CultureInfo.InvariantCulture),
        Volume.ToString(CultureInfo.InvariantCulture),
        Uninherited ? "1" : "0",
        Effects.ToString(CultureInfo.InvariantCulture));
}

/// <summary>A [HitObjects] line. Only the timestamps are interpreted; every other field is carried verbatim.</summary>
public sealed class HitObject
{
    private readonly string[] _fields;

    public HitObject(string[] fields)
    {
        if (fields == null || fields.Length < 4) throw new BeatmapParseException("hit object needs at least x,y,time,type");
        _fields = (string[])fields.Clone();
        Time = ParseInt(_fields[2]);
        Type = ParseInt(_fields[3]);
    }

    public int Time { get; }
    public int Type { get; }

    public bool IsCircle => (Type & 1) != 0;
    public bool IsSlider => (Type & 2) != 0;
    public bool IsSpinner => (Type & 8) != 0;
    public bool IsManiaHold => (Type & 128) != 0;

    /// <summary>End time of spinners / mania holds (field 5, for holds the part before the first ':'), otherwise null.</summary>
    public int? EndTime
    {
        get
        {
            if (!(IsSpinner || IsManiaHold) || _fields.Length < 6) return null;
            string f = _fields[5];
            int colon = f.IndexOf(':');
            return ParseInt(colon >= 0 ? f.Substring(0, colon) : f);
        }
    }

    /// <summary>New object with every time (start and, for spinners/holds, end) divided by <paramref name="rate"/> (truncating).</summary>
    public HitObject WithRate(decimal rate)
    {
        var f = (string[])_fields.Clone();
        f[2] = Scale(Time, rate).ToString(CultureInfo.InvariantCulture);
        if ((IsSpinner || IsManiaHold) && f.Length >= 6)
        {
            string tail = f[5];
            int colon = tail.IndexOf(':');
            int end = ParseInt(colon >= 0 ? tail.Substring(0, colon) : tail);
            string newEnd = Scale(end, rate).ToString(CultureInfo.InvariantCulture);
            f[5] = colon >= 0 ? newEnd + tail.Substring(colon) : newEnd;
        }
        return new HitObject(f);
    }

    public string Serialize() => string.Join(",", _fields);

    /// <summary>JunUtils.divide: <c>(int)((decimal)t / rate)</c> (truncation toward zero).</summary>
    public static int Scale(int t, decimal rate) => (int)((decimal)t / rate);

    internal static int ParseInt(string s)
    {
        if (decimal.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return (int)d;
        throw new BeatmapParseException("not a number: '" + s + "'");
    }
}

/// <summary>An [Events] entry.</summary>
public abstract record BeatmapEvent
{
    public abstract string Serialize();
}

/// <summary><c>0,start,"file"[,x,y]</c></summary>
public sealed record BackgroundEvent(int StartTime, string File, int? X, int? Y) : BeatmapEvent
{
    public override string Serialize() => X.HasValue && Y.HasValue
        ? "0," + StartTime.ToString(CultureInfo.InvariantCulture) + ",\"" + File + "\"," + X.Value.ToString(CultureInfo.InvariantCulture) + "," + Y.Value.ToString(CultureInfo.InvariantCulture)
        : "0," + StartTime.ToString(CultureInfo.InvariantCulture) + ",\"" + File + "\"";
}

/// <summary><c>Video,start,"file"</c> (offsets are dropped like in the original).</summary>
public sealed record VideoEvent(int StartTime, string File) : BeatmapEvent
{
    public override string Serialize() => "Video," + StartTime.ToString(CultureInfo.InvariantCulture) + ",\"" + File + "\"";
}

/// <summary><c>2,start,end</c></summary>
public sealed record BreakEvent(int Start, int End) : BeatmapEvent
{
    public override string Serialize() => "2," + Start.ToString(CultureInfo.InvariantCulture) + "," + End.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Comments and storyboard lines: never scaled, written back verbatim.</summary>
public sealed record RawEvent(string Line) : BeatmapEvent
{
    public override string Serialize() => Line;
}

/// <summary>
/// Immutable parse result of an .osu file. Every rate change is recomputed from this tree so repeated
/// <c>SetRate</c> calls never accumulate rounding drift.
/// </summary>
public sealed class BeatmapAst
{
    public int FormatVersion { get; init; } = 14;
    public IReadOnlyList<KeyValueLine> General { get; init; } = Empty<KeyValueLine>();
    public IReadOnlyList<string> Editor { get; init; } = Empty<string>();
    public IReadOnlyList<KeyValueLine> Metadata { get; init; } = Empty<KeyValueLine>();
    public IReadOnlyList<KeyValueLine> Difficulty { get; init; } = Empty<KeyValueLine>();
    public IReadOnlyList<BeatmapEvent> Events { get; init; } = Empty<BeatmapEvent>();
    public IReadOnlyList<TimingPoint> TimingPoints { get; init; } = Empty<TimingPoint>();
    public IReadOnlyList<string> Colours { get; init; } = Empty<string>();
    public IReadOnlyList<HitObject> HitObjects { get; init; } = Empty<HitObject>();
    /// <summary>Sections the editor does not interpret ([Variables], [Fonts], ...), kept verbatim in file order.</summary>
    public IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> ExtraSections { get; init; } = Empty<KeyValuePair<string, IReadOnlyList<string>>>();
    /// <summary>True when the [Difficulty] section had an <c>ApproachRate</c> line (old v5/v6 maps do not).</summary>
    public bool HasApproachRateLine { get; init; } = true;

    internal static IReadOnlyList<T> Empty<T>() => new ReadOnlyCollection<T>(new List<T>());
}
