using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Difficulty;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Export;

/// <summary>Hands a finished .osz to osu! (the shell association imports it).</summary>
public interface IOszLauncher
{
    void Open(string oszPath);
}

/// <summary>A launcher that also wants to know whether the map came from outside the osu! stable Songs folder (lazer / a file).</summary>
public interface IOszTargetAwareLauncher : IOszLauncher
{
    void Open(string oszPath, bool fromOutsideSongsFolder);
}

public sealed class ShellOszLauncher : IOszLauncher
{
    public void Open(string oszPath)
        => Process.Start(new ProcessStartInfo(oszPath) { UseShellExecute = true });
}

/// <summary>
/// Builds the new difficulty (.osu), its audio (reused when the same file already exists), zips the whole beatmap folder plus the
/// new files into an .osz and opens it. Replaces the original's behaviour where regenerating identical settings produced a duplicate
/// ZIP entry, the .osz name was truncated at the first dot of the folder name, and any failure left the UI stuck in "Working...".
/// </summary>
public sealed class OszBeatmapExporter : IBeatmapExporter
{
    public const decimal DoubleTimeFactor = 1.5m;
    private static readonly TimeSpan StaleOszAge = TimeSpan.FromDays(1);
    private static readonly HashSet<string> AlreadyCompressed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { ".mp3", ".ogg", ".jpg", ".jpeg", ".png", ".mp4", ".avi", ".flv", ".m4v", ".mkv", ".webm", ".zip" };

    private readonly IBeatmapParser _parser;
    private readonly IAudioProcessor _audio;
    private readonly IOszLauncher _launcher;
    private readonly Func<string> _songsFolder;
    private readonly string _tempRoot;

    public OszBeatmapExporter(IBeatmapParser parser, IAudioProcessor audio, IOszLauncher launcher, Func<string> songsFolder, string? tempRoot = null)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _audio = audio ?? throw new ArgumentNullException(nameof(audio));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _songsFolder = songsFolder ?? throw new ArgumentNullException(nameof(songsFolder));
        _tempRoot = tempRoot ?? Path.Combine(Path.GetTempPath(), "osu-beatsnap");
    }

    /// <summary>Directory the generated .osz files are placed in; stale ones are removed on the next export.</summary>
    public string OszDirectory => Path.Combine(_tempRoot, "osz");

    public Task<BeatmapExportResult> ExportAsync(BeatmapExportRequest request, CancellationToken ct)
        => Task.Run(() => ExportCoreAsync(request, ct), ct); // everything runs off the UI thread

    private async Task<BeatmapExportResult> ExportCoreAsync(BeatmapExportRequest request, CancellationToken ct)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        BeatmapDocument source = request.NewBeatmap, original = request.OriginalBeatmap;
        if (string.IsNullOrEmpty(original.Filename)) throw new InvalidOperationException("the original beatmap has no file path");
        string songDir = Path.GetDirectoryName(original.Filename) ?? throw new InvalidOperationException("the original beatmap has no folder");

        // ---- build the export map ---------------------------------------------------------------------------------
        decimal rate = source.Rate;
        bool hasAr = source.Mode != GameMode.Taiko && source.Mode != GameMode.Mania;
        bool preDt = (hasAr && source.ApproachRate > 10m) || source.OverallDifficulty > 10m;
        BeatmapDocument export = source.Clone();
        BeatmapMutator.ModifyMetadata(export, source, original, preDt, request.ChangePitch);
        // Outside the osu! stable Songs folder (osu!lazer maps, opened .osz/.osu files) the new difficulty is exported on its own:
        // other .osu files and the original BeatmapSetID would make lazer replace (delete) the existing set on import.
        bool standalone = !IsInsideSongsFolder(songDir);
        string? targetFolder = string.IsNullOrWhiteSpace(request.TargetFolder) ? null : request.TargetFolder;
        if (targetFolder != null) export.ClearBeatmapId();   // joins the existing set in osu!lazer
        else if (standalone) export.DetachOnlineIds();
        if (preDt)
        {
            // the player adds DoubleTime (1.5x) on top, so the map and its audio are made 1.5x slower than asked for
            if (hasAr) export.ApproachRate = DifficultyMath.CalculateMultipliedAR(export.ApproachRate, 1m / DoubleTimeFactor);
            export.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(export.OverallDifficulty, 1m / DoubleTimeFactor);
            export.SetRate(rate / DoubleTimeFactor);
        }
        if (request.NoSpinners)
        {
            export.RemoveSpinners();
            if (string.Equals(export.Version, original.Version, StringComparison.Ordinal))
            {
                // rate 1.0 and no difficulty changes: without a distinguishing suffix the new file would take the original
                // difficulty's file name and replace it inside the set (the upstream " nospin" suffix is commented out)
                export.Version += " nospin";
                export.OutputFileName = BeatmapMutator.BuildOsuFileName(export.Artist, export.Title, export.Creator, export.Version);
            }
        }

        string audioName = export.AudioFilename;
        string osuName = export.OutputFileName ?? BeatmapMutator.BuildOsuFileName(export.Artist, export.Title, export.Creator, export.Version);
        if (string.Equals(osuName, Path.GetFileName(original.Filename), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("the generated difficulty would overwrite the original difficulty '" + original.Version + "'; change a setting first");
        string exportAudioInFolder = Path.Combine(songDir, audioName);
        bool needsNewAudio = BeatmapMutator.NeedsNewAudio(rate, preDt);
        bool generateAudio = needsNewAudio && !File.Exists(exportAudioInFolder); // reuse an earlier run's file

        if (targetFolder != null)
            return await ExportIntoFolderAsync(export, original, songDir, targetFolder, osuName, audioName, needsNewAudio, preDt, rate, request, ct).ConfigureAwait(false);

        // ---- everything below leaves no temp files behind on failure -------------------------------------------------
        Directory.CreateDirectory(_tempRoot);
        string work = Path.Combine(_tempRoot, "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        string? osz = null;
        try
        {
            string tempOsu = Path.Combine(work, osuName);
            _parser.WriteFile(export, tempOsu);
            ct.ThrowIfCancellationRequested();

            string? tempAudio = null;
            if (generateAudio)
            {
                tempAudio = Path.Combine(work, "audio.mp3");
                string inputAudio = Path.Combine(songDir, original.AudioFilename);
                await _audio.GenerateAsync(new AudioGenerationRequest(inputAudio, tempAudio, rate, preDt, request.ChangePitch, request.HighQualityMp3), ct).ConfigureAwait(false);
            }

            osz = PrepareOszPath(songDir);
            BuildOsz(osz, songDir, tempOsu, osuName, tempAudio, audioName, standalone, ct);

            if (_launcher is IOszTargetAwareLauncher aware) aware.Open(osz, standalone);
            else _launcher.Open(osz);

            RecordInManifest(songDir, needsNewAudio ? audioName : null, Path.Combine(songDir, osuName));
            string finished = osz;
            osz = null; // handed over: osu! reads it asynchronously, so it must stay until the next export's stale-file sweep
            return new BeatmapExportResult(finished, osuName, audioName, generateAudio, preDt);
        }
        finally
        {
            if (osz != null) TryDelete(osz);
            TryDeleteDirectory(work);
        }
    }

    /// <summary>
    /// osu!lazer "Edit externally": the set is mounted as a plain folder; adding the .osu (and its audio) there and letting the user
    /// click "Finish editing and import changes" makes lazer re-import the set as an update, i.e. with the new difficulty inside it.
    /// </summary>
    private async Task<BeatmapExportResult> ExportIntoFolderAsync(BeatmapDocument export, BeatmapDocument original, string songDir, string targetFolder,
        string osuName, string audioName, bool needsNewAudio, bool preDt, decimal rate, BeatmapExportRequest request, CancellationToken ct)
    {
        if (!Directory.Exists(targetFolder)) throw new DirectoryNotFoundException("osu!lazer's edit folder is gone (was editing finished already?): " + targetFolder);
        string targetAudio = Path.Combine(targetFolder, audioName);
        bool generateAudio = needsNewAudio && !File.Exists(targetAudio);

        Directory.CreateDirectory(_tempRoot);
        string work = Path.Combine(_tempRoot, "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string tempOsu = Path.Combine(work, osuName);
            _parser.WriteFile(export, tempOsu);
            ct.ThrowIfCancellationRequested();

            if (generateAudio)
            {
                string tempAudio = Path.Combine(work, "audio.mp3");
                string inputAudio = File.Exists(Path.Combine(targetFolder, original.AudioFilename))
                    ? Path.Combine(targetFolder, original.AudioFilename)
                    : Path.Combine(songDir, original.AudioFilename);
                await _audio.GenerateAsync(new AudioGenerationRequest(inputAudio, tempAudio, rate, preDt, request.ChangePitch, request.HighQualityMp3), ct).ConfigureAwait(false);
                File.Copy(tempAudio, targetAudio, overwrite: true);
            }
            File.Copy(tempOsu, Path.Combine(targetFolder, osuName), overwrite: true);
            return new BeatmapExportResult("", osuName, audioName, generateAudio, preDt) { TargetFolder = targetFolder };
        }
        finally
        {
            TryDeleteDirectory(work);
        }
    }

    private string PrepareOszPath(string songDir)
    {
        Directory.CreateDirectory(OszDirectory);
        foreach (string old in Directory.EnumerateFiles(OszDirectory, "*.osz"))
        {
            try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(old) > StaleOszAge) File.Delete(old); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Path.GetFileName keeps folder names that contain dots intact ("123 Artist - Song feat. X")
        string baseName = NormalizeFileName(Path.GetFileName(songDir.TrimEnd('\\', '/')));
        if (baseName.Length == 0) baseName = "beatmap";
        string path = Path.Combine(OszDirectory, baseName + ".osz");
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            path = Path.Combine(OszDirectory, baseName + " (" + Guid.NewGuid().ToString("N").Substring(0, 8) + ").osz"); // previous one still opened by osu!
        }
        return path;
    }

    private static string NormalizeFileName(string name)
    {
        var sb = new StringBuilder();
        foreach (char c in name) sb.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
        return sb.ToString().Trim();
    }

    /// <summary>
    /// One pass: every file of the beatmap folder except the ones being (re)generated, then the new .osu and the new audio.
    /// Skipping instead of "update the archive afterwards" is what avoids a duplicate entry when the same settings are generated twice.
    /// </summary>
    private static void BuildOsz(string oszPath, string songDir, string tempOsu, string osuName, string? tempAudio, string audioName, bool onlyNewDifficulty, CancellationToken ct)
    {
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Normalize(osuName) };
        if (tempAudio != null) replaced.Add(Normalize(audioName));

        using (var stream = new FileStream(oszPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, false, Encoding.UTF8))
        {
            string root = songDir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (string file in Directory.EnumerateFiles(songDir, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                string entryName = Normalize(file.Substring(root.Length));
                if (replaced.Contains(entryName)) continue;
                if (string.Equals(Path.GetExtension(file), ".osz", StringComparison.OrdinalIgnoreCase)) continue;
                if (onlyNewDifficulty && string.Equals(Path.GetExtension(file), ".osu", StringComparison.OrdinalIgnoreCase)) continue;
                AddFile(zip, file, entryName);
            }
            AddFile(zip, tempOsu, Normalize(osuName));
            if (tempAudio != null) AddFile(zip, tempAudio, Normalize(audioName));
        }
    }

    private static string Normalize(string relativePath) => relativePath.Replace('\\', '/');

    private static void AddFile(ZipArchive zip, string path, string entryName)
    {
        var level = AlreadyCompressed.Contains(Path.GetExtension(path)) ? CompressionLevel.NoCompression : CompressionLevel.Fastest;
        ZipArchiveEntry entry = zip.CreateEntry(entryName, level);
        entry.LastWriteTime = new DateTimeOffset(File.GetLastWriteTime(path));
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (Stream output = entry.Open())
            input.CopyTo(output);
    }

    private bool IsInsideSongsFolder(string folder)
    {
        string songs = _songsFolder();
        if (string.IsNullOrWhiteSpace(songs)) return false;
        try
        {
            string root = Path.GetFullPath(songs).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            return (Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) { return false; }
    }

    private void RecordInManifest(string songDir, string? audioNameIfGenerated, string osuPath)
    {
        string songs = _songsFolder();
        if (audioNameIfGenerated == null || string.IsNullOrWhiteSpace(songs) || !Directory.Exists(songs)) return;
        // maps opened from a file or from osu!lazer live outside the Songs folder: their mp3s are not tracked there
        if (!IsInsideSongsFolder(songDir)) return;
        try
        {
            var store = new Mp3ManifestStore(songs);
            store.Append(store.ToRelativeMp3Path(songDir, audioNameIfGenerated), osuPath);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // the manifest only drives the "Delete Unused MP3s" convenience; never fail an otherwise finished export over it
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
