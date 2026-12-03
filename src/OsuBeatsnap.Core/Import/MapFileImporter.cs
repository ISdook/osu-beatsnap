using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Import;

/// <summary>One difficulty found in an opened .osu / .osz file.</summary>
public sealed record ImportedDifficulty(string OsuPath, string Artist, string Title, string Version, GameMode Mode, bool IsGenerated)
{
    /// <summary>Text for the difficulty picker, e.g. "[Insane] (osu!)".</summary>
    public string DisplayName
    {
        get
        {
            string mode = Mode switch
            {
                GameMode.Taiko => "taiko",
                GameMode.CatchTheBeat => "catch",
                GameMode.Mania => "mania",
                _ => "osu!",
            };
            return "[" + Version + "] (" + mode + ")" + (IsGenerated ? "  - generated" : "");
        }
    }
}

/// <summary>
/// Opens beatmaps that are not in an osu! (stable) Songs folder: a single <c>.osu</c> file, or an <c>.osz</c> archive such as the one
/// osu!lazer writes with "Export" (song select / editor). Archives are extracted into a work folder under the app's data directory,
/// so the normal Create Map flow can build the new difficulty next to the original files and hand the finished <c>.osz</c> back to
/// whichever osu! client is registered for <c>.osz</c> files (lazer imports it automatically).
/// </summary>
public sealed class MapFileImporter
{
    public const string FileDialogFilter = "osu! beatmaps (*.osz;*.osu)|*.osz;*.osu|All files (*.*)|*.*";

    private readonly IBeatmapParser _parser;

    public MapFileImporter(IBeatmapParser parser, string importRoot)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        ImportRoot = importRoot ?? throw new ArgumentNullException(nameof(importRoot));
    }

    /// <summary>Folder that receives one sub-folder per extracted .osz.</summary>
    public string ImportRoot { get; }

    public static bool IsSupported(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string ext = Path.GetExtension(path!);
        return string.Equals(ext, ".osz", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".osu", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the playable difficulties of <paramref name="path"/>: original difficulties first (sorted by name), generated ones after.
    /// Throws <see cref="FileNotFoundException"/>, <see cref="NotSupportedException"/> (wrong extension) or
    /// <see cref="InvalidDataException"/> (broken archive / no usable difficulty).
    /// </summary>
    public IReadOnlyList<ImportedDifficulty> Import(string path)
    {
        if (path == null) throw new ArgumentNullException(nameof(path));
        if (!File.Exists(path)) throw new FileNotFoundException("The file does not exist.", path);
        if (!IsSupported(path)) throw new NotSupportedException("Only .osz and .osu files can be opened.");

        IEnumerable<string> osuFiles;
        if (string.Equals(Path.GetExtension(path), ".osu", StringComparison.OrdinalIgnoreCase))
        {
            osuFiles = new[] { Path.GetFullPath(path) };
        }
        else
        {
            string folder = Extract(path);
            osuFiles = Directory.EnumerateFiles(folder, "*.osu", SearchOption.TopDirectoryOnly);
        }

        var found = new List<ImportedDifficulty>();
        foreach (string file in osuFiles)
        {
            BeatmapDocument doc;
            try { doc = _parser.ParseFile(file); }
            catch (Exception ex) when (ex is BeatmapParseException || ex is IOException || ex is UnauthorizedAccessException
                                       || ex is FormatException || ex is OverflowException || ex is ArgumentException)
            {
                continue;
            }
            found.Add(new ImportedDifficulty(Path.GetFullPath(file), doc.Artist, doc.Title, doc.Version, doc.Mode, doc.HasOsuBeatsnapTag));
        }

        if (found.Count == 0)
            throw new InvalidDataException("No readable .osu difficulty was found in " + Path.GetFileName(path) + ".");

        return found
            .OrderBy(d => d.IsGenerated)
            .ThenBy(d => d.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Extracts the archive into a fresh folder under <see cref="ImportRoot"/> and returns that folder.</summary>
    public string Extract(string oszPath)
    {
        string baseName = SafeName(Path.GetFileNameWithoutExtension(oszPath));
        Directory.CreateDirectory(ImportRoot);
        string target = Path.Combine(ImportRoot, baseName);
        if (Directory.Exists(target))
        {
            try { Directory.Delete(target, true); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                target = Path.Combine(ImportRoot, baseName + " (" + Guid.NewGuid().ToString("N").Substring(0, 8) + ")"); // still in use
            }
        }
        Directory.CreateDirectory(target);
        string root = Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        try
        {
            using (var archive = ZipFile.Open(oszPath, ZipArchiveMode.Read, Encoding.UTF8))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string relative = entry.FullName.Replace('\\', '/').TrimStart('/');
                    if (relative.Length == 0 || relative.EndsWith("/", StringComparison.Ordinal)) continue; // directory entry
                    string destination;
                    try { destination = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))); }
                    catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { continue; }
                    if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // "zip slip": never write outside
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                }
            }
        }
        catch (InvalidDataException)
        {
            TryDeleteDirectory(target);
            throw new InvalidDataException(Path.GetFileName(oszPath) + " is not a valid .osz archive.");
        }
        return target;
    }

    /// <summary>Removes extracted folders older than <paramref name="maxAge"/> (best effort).</summary>
    public void CleanUp(TimeSpan maxAge, DateTime? nowUtc = null)
    {
        if (!Directory.Exists(ImportRoot)) return;
        DateTime now = nowUtc ?? DateTime.UtcNow;
        foreach (string dir in Directory.EnumerateDirectories(ImportRoot))
        {
            try
            {
                if (now - Directory.GetLastWriteTimeUtc(dir) > maxAge) Directory.Delete(dir, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string SafeName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name ?? "")
            sb.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
        string result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length > 80) result = result.Substring(0, 80).TrimEnd();
        return result.Length == 0 ? "beatmap" : result;
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
