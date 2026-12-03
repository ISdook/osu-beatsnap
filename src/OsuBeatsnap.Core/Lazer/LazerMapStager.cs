using System;
using System.IO;
using System.Linq;
using System.Text;
using OsuBeatsnap.Core.Beatmaps;

namespace OsuBeatsnap.Core.Lazer;

/// <summary>
/// osu!lazer keeps every file under a content hash (<c>files\a\ab\abcdef…</c>), so a selected map has no folder with readable names.
/// This copies the selected .osu, its audio and its background into <c>&lt;root&gt;\&lt;checksum&gt;\</c> under the names the .osu uses,
/// which is exactly the layout the editor and the .osz exporter work with (like a stable Songs folder entry).
/// </summary>
public sealed class LazerMapStager
{
    private readonly IBeatmapParser _parser;

    public LazerMapStager(IBeatmapParser parser, string root)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        Root = root ?? throw new ArgumentNullException(nameof(root));
    }

    public string Root { get; }

    /// <summary>Returns the staged .osu path. Throws <see cref="FileNotFoundException"/> when lazer's file is missing.</summary>
    public string Stage(TosuSnapshot snapshot)
    {
        if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
        string? osuSource = snapshot.Resolve(snapshot.BeatmapFile);
        if (osuSource == null || !File.Exists(osuSource)) throw new FileNotFoundException("osu!lazer's beatmap file was not found.", osuSource);

        string key = SafeName(snapshot.Checksum.Length > 0 ? snapshot.Checksum : Path.GetFileName(osuSource));
        string folder = Path.Combine(Root, key);
        Directory.CreateDirectory(folder);

        BeatmapDocument doc = _parser.ParseFile(osuSource);
        string osuName = BeatmapMutator.BuildOsuFileName(doc.Artist, doc.Title, doc.Creator, doc.Version);
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(osuName))) osuName = "beatmap.osu";
        string osuTarget = Path.Combine(folder, osuName);
        CopyIfDifferent(osuSource, osuTarget);

        CopyNamed(snapshot.Resolve(snapshot.AudioFile), folder, doc.AudioFilename);
        CopyNamed(snapshot.Resolve(snapshot.BackgroundFile), folder, doc.BackgroundFilename);

        Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow); // keeps recently used maps out of CleanUp
        return osuTarget;
    }

    /// <summary>The lazer checksum (MD5 of the .osu) of a map staged by this class, or null for any other path.</summary>
    public string? ChecksumOf(string? osuPath)
    {
        if (string.IsNullOrEmpty(osuPath)) return null;
        try
        {
            string? folder = Path.GetDirectoryName(Path.GetFullPath(osuPath));
            string? parent = folder == null ? null : Path.GetDirectoryName(folder);
            if (parent == null || !string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return null;
            return Path.GetFileName(folder);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return null; }
    }

    /// <summary>Removes staged maps that were not used for <paramref name="maxAge"/> (best effort).</summary>
    public void CleanUp(TimeSpan maxAge)
    {
        if (!Directory.Exists(Root)) return;
        foreach (string dir in Directory.EnumerateDirectories(Root))
        {
            try { if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(dir) > maxAge) Directory.Delete(dir, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void CopyNamed(string? source, string folder, string? name)
    {
        if (source == null || string.IsNullOrWhiteSpace(name) || !File.Exists(source)) return;
        string fileName = Path.GetFileName(name!.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
        if (fileName.Length == 0 || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
        // keep sub-folders the .osu refers to ("bg/image.jpg")
        string relative = name.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        string target = Path.GetFullPath(Path.Combine(folder, relative));
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) target = Path.Combine(folder, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        CopyIfDifferent(source, target);
    }

    private static void CopyIfDifferent(string source, string target)
    {
        if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(source).Length) return;
        File.Copy(source, target, overwrite: true);
    }

    private static string SafeName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name) sb.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
        string s = sb.ToString().Trim();
        if (s.Length > 64) s = s.Substring(0, 64);
        return s.Length == 0 ? "beatmap" : s;
    }
}
