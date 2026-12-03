using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using OsuBeatsnap.Core.Logging;

namespace OsuBeatsnap.Core.Lazer;

/// <summary>Artist / title / mapper of the loaded map: second way to recognise its set if no .osu has the exact MD5.</summary>
public sealed record LazerMapHint(string Artist, string Title, string Creator)
{
    public override string ToString() => Artist + " - " + Title + " (" + Creator + ")";
}

/// <summary>
/// Finds osu!lazer's "Edit externally" folder of a beatmap. lazer copies the whole set to <c>%TEMP%\&lt;set hash&gt;\</c> (64 hex
/// characters) while its editor shows "Beatmap is mounted externally"; "Finish editing and import changes" re-imports that folder
/// as an update of the same set (new difficulties included, scores kept). The folder of a map is recognised by an .osu file whose
/// MD5 equals the loaded map's, or else by an .osu with the same artist, title and mapper (newest folder first).
/// </summary>
public static class LazerEditMounts
{
    private static readonly Regex SetHashName = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    public static string? Find(string osuMd5, string? tempRoot = null, LazerMapHint? hint = null, bool log = false)
    {
        if (string.IsNullOrWhiteSpace(osuMd5)) return null;
        string root = tempRoot ?? Path.GetTempPath();
        if (!Directory.Exists(root))
        {
            if (log) AppLog.Warn("edit folder search: temp folder does not exist: " + root);
            return null;
        }

        string[] candidates;
        try
        {
            candidates = Directory.GetDirectories(root)
                .Where(d => SetHashName.IsMatch(Path.GetFileName(d)))
                .Where(d => DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) < MaxAge)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            if (log) AppLog.Warn("edit folder search: cannot list " + root, ex);
            return null;
        }

        var report = log ? new StringBuilder("edit folder search in " + root + ": " + candidates.Length + " candidate folder(s)") : null;
        string? byMetadata = null;
        foreach (string dir in candidates)
        {
            try
            {
                foreach (string osu in Directory.EnumerateFiles(dir, "*.osu", SearchOption.TopDirectoryOnly))
                {
                    string md5 = Md5(osu);
                    report?.Append("\n    ").Append(Path.GetFileName(dir)).Append(" | ").Append(md5).Append(" | ").Append(Path.GetFileName(osu));
                    if (string.Equals(md5, osuMd5, StringComparison.OrdinalIgnoreCase))
                    {
                        if (report != null) AppLog.Info(report.Append("\n  -> exact match").ToString());
                        return dir;
                    }
                    if (byMetadata == null && hint != null && SameSong(osu, hint)) byMetadata = dir;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                report?.Append("\n    ").Append(Path.GetFileName(dir)).Append(" unreadable: ").Append(ex.Message);
            }
        }
        if (report != null)
            AppLog.Info(report.Append(byMetadata != null ? "\n  -> matched by artist/title/mapper: " + byMetadata : "\n  -> no match (looking for md5 " + osuMd5 + ")").ToString());
        return byMetadata;
    }

    private static bool SameSong(string osuPath, LazerMapHint hint)
    {
        var values = ReadMetadata(osuPath);
        return Eq(values, "Artist", hint.Artist) && Eq(values, "Title", hint.Title) && Eq(values, "Creator", hint.Creator);
    }

    private static bool Eq(Dictionary<string, string> values, string key, string expected)
        => values.TryGetValue(key, out string? v) && string.Equals(v.Trim(), (expected ?? "").Trim(), StringComparison.Ordinal);

    private static Dictionary<string, string> ReadMetadata(string osuPath)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool inMetadata = false;
        foreach (string raw in File.ReadLines(osuPath))
        {
            string line = raw.Trim();
            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                if (inMetadata) break;
                inMetadata = string.Equals(line, "[Metadata]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inMetadata) continue;
            int idx = line.IndexOf(':');
            if (idx > 0) map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1);
        }
        return map;
    }

    public static string Md5(string path)
    {
        using (var md5 = MD5.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
