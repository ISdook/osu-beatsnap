using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Export;

public sealed record Mp3DeleteResult(int Deleted, long BytesFreed, IReadOnlyList<string> Failed);

/// <summary>
/// <c>&lt;SongsFolder&gt;\modified_mp3_list.txt</c>: one line per generated mp3, <c>&lt;folder&gt;\&lt;audio&gt; | &lt;absolute .osu path&gt;</c>.
/// An mp3 is "unused" when every .osu listed for it is gone but the mp3 is still on disk.
/// </summary>
public sealed class Mp3ManifestStore
{
    public const string FileName = "modified_mp3_list.txt";
    private static readonly Regex LineRegex = new Regex(@"^(.+) \| (.+)$", RegexOptions.CultureInvariant);
    private static readonly object Gate = new object();

    private readonly string _songsFolder;

    public Mp3ManifestStore(string songsFolder)
    {
        _songsFolder = songsFolder ?? throw new ArgumentNullException(nameof(songsFolder));
    }

    public string ManifestPath => Path.Combine(_songsFolder, FileName);

    /// <summary>Relative (to the songs folder) path of <paramref name="audioFilename"/> inside <paramref name="beatmapFolder"/>.</summary>
    public string ToRelativeMp3Path(string beatmapFolder, string audioFilename)
    {
        string root = _songsFolder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        string folder = beatmapFolder.TrimEnd('\\', '/');
        string relFolder = (folder + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? folder.Substring(root.Length)
            : Path.GetFileName(folder);
        return Path.Combine(relFolder, audioFilename);
    }

    /// <summary>Appends <c>relativeMp3 | osuPath</c> unless that exact pair is already listed.</summary>
    public void Append(string relativeMp3, string osuPath)
    {
        if (string.IsNullOrWhiteSpace(_songsFolder) || !Directory.Exists(_songsFolder)) return;
        lock (Gate)
        {
            string line = relativeMp3 + " | " + osuPath;
            foreach (var entry in ReadEntries())
                if (string.Equals(entry.Mp3, relativeMp3, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Osu, osuPath, StringComparison.OrdinalIgnoreCase))
                    return;
            File.AppendAllText(ManifestPath, line + Environment.NewLine, new UTF8Encoding(false));
        }
    }

    /// <summary>mp3 files that still exist while none of the .osu files generated with them do.</summary>
    public IReadOnlyList<UnusedMp3Entry> GetUnusedMp3s()
    {
        lock (Gate)
        {
            var result = new List<UnusedMp3Entry>();
            foreach (var group in ReadEntries().GroupBy(e => e.Mp3, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Any(e => File.Exists(e.Osu))) continue;
                string full = Path.Combine(_songsFolder, group.Key);
                var info = new FileInfo(full);
                if (!info.Exists) continue;
                result.Add(new UnusedMp3Entry(info.FullName, info.CreationTime, info.Length));
            }
            return result;
        }
    }

    /// <summary>Drops lines (and malformed lines) whose mp3 no longer exists. The file is rewritten atomically.</summary>
    public void CleanUpManifestFile()
    {
        lock (Gate)
        {
            if (!File.Exists(ManifestPath)) return;
            var keep = ReadEntries().Where(e => File.Exists(Path.Combine(_songsFolder, e.Mp3))).Select(e => e.Mp3 + " | " + e.Osu).ToList();
            WriteAll(keep);
        }
    }

    /// <summary>
    /// Deletes the selected mp3s, but only those that are currently unused (the list on screen may be stale), then cleans the manifest.
    /// A file that cannot be deleted (locked by osu!) is reported in <see cref="Mp3DeleteResult.Failed"/> and the rest continues.
    /// </summary>
    public Mp3DeleteResult DeleteUnusedMp3s(IEnumerable<UnusedMp3Entry> selected)
    {
        var wanted = new HashSet<string>(selected.Select(s => Path.GetFullPath(s.FullPath)), StringComparer.OrdinalIgnoreCase);
        int deleted = 0;
        long freed = 0;
        var failed = new List<string>();
        foreach (var entry in GetUnusedMp3s())
        {
            if (!wanted.Contains(Path.GetFullPath(entry.FullPath))) continue;
            try
            {
                File.Delete(entry.FullPath);
                deleted++;
                freed += entry.SizeBytes;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                failed.Add(entry.FullPath);
            }
        }
        CleanUpManifestFile();
        return new Mp3DeleteResult(deleted, freed, failed);
    }

    private List<(string Mp3, string Osu)> ReadEntries()
    {
        var entries = new List<(string, string)>();
        if (!File.Exists(ManifestPath)) return entries;
        string[] lines;
        try { lines = File.ReadAllLines(ManifestPath, Encoding.UTF8); }
        catch (IOException) { return entries; }
        foreach (string raw in lines)
        {
            Match m = LineRegex.Match(raw.Trim());
            if (m.Success) entries.Add((m.Groups[1].Value, m.Groups[2].Value));
        }
        return entries;
    }

    private void WriteAll(List<string> lines)
    {
        string temp = ManifestPath + ".tmp";
        File.WriteAllLines(temp, lines, new UTF8Encoding(false));
        if (File.Exists(ManifestPath)) File.Replace(temp, ManifestPath, null);
        else File.Move(temp, ManifestPath);
    }
}
