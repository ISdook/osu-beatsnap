using System;
using System.IO;
using System.Linq;
using System.Text;

namespace OsuBeatsnap.Core.Detection;

/// <summary>
/// Finds the Songs folder from osu!'s install directory: the <c>BeatmapDirectory</c> line of <c>osu!.&lt;user&gt;.cfg</c> when present
/// (it may be absolute or relative to the install directory), otherwise <c>&lt;install&gt;\Songs</c>. Returns null if nothing exists.
/// </summary>
public static class OsuSongsFolderResolver
{
    public static string? Resolve(string? osuExecutablePath)
    {
        if (string.IsNullOrWhiteSpace(osuExecutablePath)) return null;
        try
        {
            string? dir = Path.GetDirectoryName(osuExecutablePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            foreach (string cfg in Directory.EnumerateFiles(dir, "osu!.*.cfg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string? configured = ReadBeatmapDirectory(cfg);
                if (configured == null) continue;
                string full = Path.IsPathRooted(configured) ? configured : Path.Combine(dir, configured);
                if (Directory.Exists(full)) return Path.GetFullPath(full);
            }

            string songs = Path.Combine(dir, "Songs");
            return Directory.Exists(songs) ? songs : null;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
        {
            return null;
        }
    }

    private static string? ReadBeatmapDirectory(string cfgPath)
    {
        foreach (string raw in File.ReadAllLines(cfgPath, Encoding.UTF8))
        {
            string line = raw.Trim();
            if (!line.StartsWith("BeatmapDirectory", StringComparison.OrdinalIgnoreCase)) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string value = line.Substring(eq + 1).Trim();
            if (value.Length > 0) return value;
        }
        return null;
    }
}
