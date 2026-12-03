using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace OsuBeatsnap.Core.Beatmaps;

public interface IBeatmapParser
{
    /// <summary>Parses an .osu file. Throws <see cref="BeatmapParseException"/> / <see cref="IOException"/> for unusable files.</summary>
    BeatmapDocument ParseFile(string path);

    /// <summary>Writes <paramref name="doc"/> as UTF-8 with the header <c>osu file format v14</c> and the 8 sections in fixed order.</summary>
    void WriteFile(BeatmapDocument doc, string path);
}

/// <summary>Reads and writes .osu files (01_REPO_ANALYSIS.md §4.5). Every number goes through <see cref="CultureInfo.InvariantCulture"/>.</summary>
public sealed class OsuBeatmapParser : IBeatmapParser
{
    public const string HeaderPrefix = "osu file format v";
    public const int OutputFormatVersion = 14;
    private const string Newline = "\r\n";

    private static readonly string[] KnownSections = { "General", "Editor", "Metadata", "Difficulty", "Events", "TimingPoints", "Colours", "HitObjects" };

    // ---- reading ----------------------------------------------------------------------------------------------

    public BeatmapDocument ParseFile(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8); // honours a BOM, tolerates invalid bytes
        return ParseText(text, Path.GetFullPath(path));
    }

    public BeatmapDocument ParseText(string text, string filename)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));
        string[] lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);

        int index = 0;
        while (index < lines.Length && lines[index].Trim('﻿', ' ', '\t').Length == 0) index++;
        if (index >= lines.Length) throw new BeatmapParseException("file is empty");

        string header = lines[index].Trim('﻿', ' ', '\t');
        if (!header.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase))
            throw new BeatmapParseException("missing 'osu file format vNN' header");
        int formatVersion = 14;
        int.TryParse(header.Substring(HeaderPrefix.Length).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out formatVersion);
        index++;

        // split into sections; duplicate sections are merged in the order they appear
        var sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var extraOrder = new List<string>();
        List<string>? current = null;
        for (; index < lines.Length; index++)
        {
            string line = lines[index];
            string trimmed = line.Trim();
            if (trimmed.Length > 2 && trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
            {
                string name = trimmed.Substring(1, trimmed.Length - 2);
                if (!sections.TryGetValue(name, out current))
                {
                    current = new List<string>();
                    sections[name] = current;
                    if (!KnownSections.Contains(name, StringComparer.OrdinalIgnoreCase)) extraOrder.Add(name);
                }
                continue;
            }
            current?.Add(line);
        }

        if (!sections.TryGetValue("General", out var generalRaw))
            throw new BeatmapParseException("[General] section is missing");

        List<KeyValueLine> general = ParseKeyValues(generalRaw);
        if (string.IsNullOrWhiteSpace(BeatmapDocument.Find(general, "AudioFilename")))
            throw new BeatmapParseException("[General] has no AudioFilename");

        List<KeyValueLine> difficulty = ParseKeyValues(Get(sections, "Difficulty"));
        bool hasAr = difficulty.Any(l => string.Equals(l.Key, "ApproachRate", StringComparison.OrdinalIgnoreCase));

        var extras = new List<KeyValuePair<string, IReadOnlyList<string>>>();
        foreach (string name in extraOrder)
            extras.Add(new KeyValuePair<string, IReadOnlyList<string>>(name, sections[name].ToList()));

        var ast = new BeatmapAst
        {
            FormatVersion = formatVersion,
            General = general,
            Editor = NonBlank(Get(sections, "Editor")),
            Metadata = ParseKeyValues(Get(sections, "Metadata")),
            Difficulty = difficulty,
            Events = NonBlank(Get(sections, "Events")).Select(ParseEvent).ToList(),
            TimingPoints = ParseTimingPoints(Get(sections, "TimingPoints")),
            Colours = NonBlank(Get(sections, "Colours")),
            HitObjects = ParseHitObjects(Get(sections, "HitObjects")),
            ExtraSections = extras,
            HasApproachRateLine = hasAr,
        };
        return new BeatmapDocument(ast, filename);
    }

    private static List<string> Get(Dictionary<string, List<string>> sections, string name)
        => sections.TryGetValue(name, out var l) ? l : new List<string>();

    private static List<string> NonBlank(IEnumerable<string> lines) => lines.Where(l => l.Trim().Length > 0).ToList();

    private static List<KeyValueLine> ParseKeyValues(IEnumerable<string> lines)
        => NonBlank(lines).Select(KeyValueLine.Parse).ToList();

    private static BeatmapEvent ParseEvent(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith("//", StringComparison.Ordinal) || line.StartsWith(" ", StringComparison.Ordinal) || line.StartsWith("_", StringComparison.Ordinal))
            return new RawEvent(line);

        string[] f = SplitCsv(trimmed);
        try
        {
            if (f.Length >= 3)
            {
                if (f[0] == "0")
                {
                    int start = HitObject.ParseInt(f[1]);
                    int? x = f.Length >= 5 ? HitObject.ParseInt(f[3]) : (int?)null;
                    int? y = f.Length >= 5 ? HitObject.ParseInt(f[4]) : (int?)null;
                    return new BackgroundEvent(start, f[2], x, y);
                }
                if (f[0] == "1" || string.Equals(f[0], "Video", StringComparison.Ordinal))
                    return new VideoEvent(HitObject.ParseInt(f[1]), f[2]);
                if (f[0] == "2")
                    return new BreakEvent(HitObject.ParseInt(f[1]), HitObject.ParseInt(f[2]));
            }
        }
        catch (BeatmapParseException)
        {
            // an event we cannot interpret is carried through untouched rather than failing the whole map
        }
        return new RawEvent(line);
    }

    private static List<TimingPoint> ParseTimingPoints(IEnumerable<string> lines)
    {
        var result = new List<TimingPoint>();
        foreach (string raw in NonBlank(lines))
        {
            string line = raw.Trim();
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            string[] f = line.Split(',');
            if (f.Length < 2) throw new BeatmapParseException("malformed timing point: " + line);
            try
            {
                int time = (int)ParseDecimal(f[0]);
                decimal beatLength = ParseDecimal(f[1]);
                int meter = f.Length > 2 ? (int)ParseDecimal(f[2]) : 4;
                int sampleSet = f.Length > 3 ? (int)ParseDecimal(f[3]) : 0;
                int sampleIndex = f.Length > 4 ? (int)ParseDecimal(f[4]) : 0;
                int volume = f.Length > 5 ? (int)ParseDecimal(f[5]) : 100;
                // v5 (6 fields) has no uninherited flag: the sign of beatLength decides (negative = inherited SV line)
                bool uninherited = f.Length > 6 ? f[6].Trim() == "1" : beatLength > 0m;
                int effects = f.Length > 7 ? (int)ParseDecimal(f[7]) : 0;
                result.Add(new TimingPoint(time, beatLength, meter, sampleSet, sampleIndex, volume, uninherited, effects));
            }
            catch (FormatException ex) { throw new BeatmapParseException("malformed timing point: " + line, ex); }
        }
        return result;
    }

    private static List<HitObject> ParseHitObjects(IEnumerable<string> lines)
    {
        var result = new List<HitObject>();
        foreach (string raw in NonBlank(lines))
        {
            string line = raw.Trim();
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            result.Add(new HitObject(line.Split(',')));
        }
        return result;
    }

    private static decimal ParseDecimal(string s)
    {
        if (decimal.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        throw new FormatException("not a number: '" + s + "'");
    }

    /// <summary>Splits on commas that are not inside double quotes; surrounding quotes are removed from the fields.</summary>
    public static string[] SplitCsv(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        foreach (char c in line)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (c == ',' && !quoted) { fields.Add(sb.ToString()); sb.Clear(); continue; }
            sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields.ToArray();
    }

    // ---- writing ----------------------------------------------------------------------------------------------

    public void WriteFile(BeatmapDocument doc, string path)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        File.WriteAllText(path, Serialize(doc), new UTF8Encoding(true));
    }

    public string Serialize(BeatmapDocument doc)
    {
        BeatmapWorking w = doc.Working;
        var sb = new StringBuilder();
        void Line(string s) => sb.Append(s).Append(Newline);

        Line(HeaderPrefix + OutputFormatVersion.ToString(CultureInfo.InvariantCulture));
        Line("");

        Line("[General]");
        foreach (var l in ApplyGeneral(w)) Line(l);
        Line("");

        Line("[Editor]");
        foreach (var l in w.Editor) Line(l);
        Line("");

        Line("[Metadata]");
        foreach (var l in ApplyMetadata(w)) Line(l);
        Line("");

        Line("[Difficulty]");
        foreach (var l in ApplyDifficulty(w)) Line(l);
        Line("");

        Line("[Events]");
        foreach (var e in w.Events) Line(e.Serialize());
        Line("");

        Line("[TimingPoints]");
        foreach (var t in w.TimingPoints) Line(t.Serialize());
        Line("");

        Line("[Colours]");
        foreach (var l in w.Colours) Line(l);
        Line("");

        Line("[HitObjects]");
        foreach (var h in w.HitObjects) Line(h.Serialize());

        foreach (var extra in doc.Original.ExtraSections)
        {
            Line("");
            Line("[" + extra.Key + "]");
            foreach (var l in extra.Value) Line(l);
        }
        return sb.ToString();
    }

    private static IEnumerable<string> ApplyGeneral(BeatmapWorking w)
    {
        bool audioDone = false, previewDone = false;
        foreach (var l in w.General)
        {
            if (Is(l, "AudioFilename")) { audioDone = true; yield return "AudioFilename: " + w.AudioFilename; }
            else if (Is(l, "PreviewTime")) { previewDone = true; yield return "PreviewTime: " + w.PreviewTime.ToString(CultureInfo.InvariantCulture); }
            else yield return l.Raw;
        }
        if (!audioDone) yield return "AudioFilename: " + w.AudioFilename;
        if (!previewDone && w.PreviewTime >= 0) yield return "PreviewTime: " + w.PreviewTime.ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<string> ApplyMetadata(BeatmapWorking w)
    {
        bool versionDone = false, tagsDone = false;
        foreach (var l in w.Metadata)
        {
            if (Is(l, "Version")) { versionDone = true; yield return "Version:" + w.Version; }
            else if (Is(l, "Tags")) { tagsDone = true; yield return "Tags:" + w.Tags; }
            else yield return l.Raw;
        }
        if (!versionDone) yield return "Version:" + w.Version;
        if (!tagsDone && w.Tags.Length > 0) yield return "Tags:" + w.Tags;
    }

    private static IEnumerable<string> ApplyDifficulty(BeatmapWorking w)
    {
        bool hp = false, cs = false, ar = false, od = false;
        foreach (var l in w.Difficulty)
        {
            if (Is(l, "HPDrainRate")) { hp = true; yield return "HPDrainRate:" + Num(w.HP); }
            else if (Is(l, "CircleSize")) { cs = true; yield return "CircleSize:" + Num(w.CS); }
            else if (Is(l, "ApproachRate")) { ar = true; yield return "ApproachRate:" + Num(w.AR); }
            else if (Is(l, "OverallDifficulty")) { od = true; yield return "OverallDifficulty:" + Num(w.OD); }
            else yield return l.Raw;
        }
        // replaceOrAppend: old maps without an ApproachRate line get one (AR = OD at load time)
        if (!hp) yield return "HPDrainRate:" + Num(w.HP);
        if (!cs) yield return "CircleSize:" + Num(w.CS);
        if (!od) yield return "OverallDifficulty:" + Num(w.OD);
        if (!ar) yield return "ApproachRate:" + Num(w.AR);
    }

    private static bool Is(KeyValueLine l, string key) => l.Key != null && string.Equals(l.Key, key, StringComparison.OrdinalIgnoreCase);

    private static string Num(decimal d) => d.ToString("0.############", CultureInfo.InvariantCulture);
}
