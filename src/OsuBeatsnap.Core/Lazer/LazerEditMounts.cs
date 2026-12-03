using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace OsuBeatsnap.Core.Lazer;

/// <summary>
/// Finds osu!lazer's "Edit externally" folder of a beatmap. lazer copies the whole set to <c>%TEMP%\&lt;set hash&gt;\</c> (64 hex
/// characters) while its editor shows "Beatmap is mounted externally"; "Finish editing and import changes" re-imports that folder
/// as an update of the same set (new difficulties included, scores kept). The folder of a map is recognised by an .osu file whose
/// MD5 equals the map's checksum (what tosu reports).
/// </summary>
public static class LazerEditMounts
{
    private static readonly Regex SetHashName = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    public static string? Find(string osuMd5, string? tempRoot = null)
    {
        if (string.IsNullOrWhiteSpace(osuMd5)) return null;
        string root = tempRoot ?? Path.GetTempPath();
        if (!Directory.Exists(root)) return null;

        string[] candidates;
        try
        {
            candidates = Directory.GetDirectories(root)
                .Where(d => SetHashName.IsMatch(Path.GetFileName(d)))
                .Where(d => DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) < MaxAge)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }

        foreach (string dir in candidates)
        {
            try
            {
                foreach (string osu in Directory.EnumerateFiles(dir, "*.osu", SearchOption.TopDirectoryOnly))
                    if (string.Equals(Md5(osu), osuMd5, StringComparison.OrdinalIgnoreCase)) return dir;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
        return null;
    }

    public static string Md5(string path)
    {
        using (var md5 = MD5.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
