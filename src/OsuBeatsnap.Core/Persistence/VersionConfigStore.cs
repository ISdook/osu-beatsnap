using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OsuBeatsnap.Core.Persistence;

/// <summary>
/// Reads / writes <c>version.txt</c> (4 <c>key: value</c> lines, 01_REPO_ANALYSIS.md §4.4):
/// <code>
/// github repository name: ISdook/osu-beatsnap
/// application name: osu-beatsnap.exe
/// current version: 1.8.0
/// check for updates: true
/// </code>
/// Unknown lines are preserved verbatim when the file is rewritten.
/// </summary>
public sealed class VersionConfigStore
{
    private const string CurrentVersionKey = "current version";
    private const string CheckForUpdatesKey = "check for updates";
    private const string RepositoryKey = "github repository name";
    public const string DefaultRepository = "ISdook/osu-beatsnap";

    private readonly string _path;

    public VersionConfigStore(string path)
    {
        _path = path;
    }

    private Dictionary<string, string> ReadValues()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(_path)) return map;
        foreach (var line in File.ReadAllLines(_path))
        {
            int idx = line.IndexOf(':');
            if (idx <= 0) continue;
            map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
        }
        return map;
    }

    /// <summary>Version string such as "1.8.0", or null when the file / key is missing.</summary>
    public string? CurrentVersion
    {
        get
        {
            try { return ReadValues().TryGetValue(CurrentVersionKey, out var v) && v.Length > 0 ? v : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>GitHub "owner/repo" the updater checks (falls back to <see cref="DefaultRepository"/>).</summary>
    public string Repository
    {
        get
        {
            try { return ReadValues().TryGetValue(RepositoryKey, out var v) && v.Contains("/") ? v : DefaultRepository; }
            catch (IOException) { return DefaultRepository; }
            catch (UnauthorizedAccessException) { return DefaultRepository; }
        }
    }

    /// <summary>Window title: "osu!beatsnap 1.8.0", falling back to "osu!beatsnap".</summary>
    public string TitleText
    {
        get
        {
            var v = CurrentVersion;
            return v == null ? "osu!beatsnap" : "osu!beatsnap " + v;
        }
    }

    /// <summary>The <c>check for updates</c> flag (defaults to true when missing / unparsable).</summary>
    public bool CheckForUpdates
    {
        get
        {
            try
            {
                return !ReadValues().TryGetValue(CheckForUpdatesKey, out var v)
                       || (!string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)
                           && !string.Equals(v, "no", StringComparison.OrdinalIgnoreCase));
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }

    /// <summary>Rewrites only the <c>check for updates</c> line (adding it if absent).</summary>
    public void SetCheckForUpdates(bool value)
    {
        try
        {
            var lines = File.Exists(_path) ? new List<string>(File.ReadAllLines(_path)) : new List<string>();
            string newLine = CheckForUpdatesKey + ": " + (value ? "true" : "false");
            bool replaced = false;
            for (int i = 0; i < lines.Count; i++)
            {
                int idx = lines[i].IndexOf(':');
                if (idx > 0 && string.Equals(lines[i].Substring(0, idx).Trim(), CheckForUpdatesKey, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = newLine;
                    replaced = true;
                }
            }
            if (!replaced) lines.Add(newLine);
            File.WriteAllLines(_path, lines, new UTF8Encoding(false));
        }
        catch (IOException) { /* version.txt is best-effort */ }
        catch (UnauthorizedAccessException) { }
    }
}
