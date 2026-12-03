using System;
using System.IO;

namespace OsuBeatsnap.Core.Detection;

public sealed record OsuProcessInfo(int ProcessId, string? ExecutablePath);

/// <summary>What the osu! memory reader reports for the current frame.</summary>
/// <param name="OnMapSelectScreen">SongSelect, MultiplayerRoom or MultiplayerSongSelect.</param>
public sealed record OsuMemorySample(bool OnMapSelectScreen, string? FolderName, string? OsuFileName);

/// <summary>Source of osu! state; the Windows implementation walks the process and its memory.</summary>
public interface IOsuProbe
{
    /// <summary>The running osu! (stable) process, or null.</summary>
    OsuProcessInfo? FindProcess();

    /// <summary>One memory read; null when it could not be read (not ready yet, process gone, access denied).</summary>
    OsuMemorySample? ReadMemory();
}

/// <summary>
/// Poll-driven osu! watcher (original: OsuRunningTimer 500 ms + BeatmapUpdateTimer 20 ms). Call <see cref="Poll"/> at the fast rate;
/// the process check is rate limited internally. Everything is raised on the calling (UI) thread.
/// </summary>
public sealed class OsuWatcher : IDisposable
{
    public static readonly TimeSpan ProcessCheckInterval = TimeSpan.FromMilliseconds(500);
    /// <summary>After osu! appears its memory is not reliable yet; the original waited 5 s before reading.</summary>
    public static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(5);

    private readonly IOsuProbe _probe;
    private readonly Func<DateTime> _clock;
    private readonly Func<string> _songsFolder;

    private DateTime _nextProcessCheck = DateTime.MinValue;
    private DateTime? _loadedAt;
    private bool _running;
    private bool _mapSelect;
    private string? _previous;

    public OsuWatcher(IOsuProbe probe, Func<string> songsFolder, Func<DateTime>? clock = null)
    {
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _songsFolder = songsFolder ?? throw new ArgumentNullException(nameof(songsFolder));
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>osu! is running and its memory is considered readable (grace period elapsed).</summary>
    public bool GameLoaded { get; private set; }

    public bool Running => _running;
    public bool OnMapSelectScreen => _mapSelect;

    /// <summary>Raised whenever osu! is (re)detected, with its executable path (null when access was denied).</summary>
    public event Action<string?>? ExecutableDetected;
    public event Action<bool>? RunningChanged;
    /// <summary>True on song select / multiplayer screens: the global hotkeys may be hooked.</summary>
    public event Action<bool>? MapSelectScreenChanged;
    /// <summary>Absolute path of the newly selected .osu file (it exists on disk).</summary>
    public event Action<string>? BeatmapSelected;

    /// <summary>Forget the last map so the next read raises <see cref="BeatmapSelected"/> again (e.g. after a generation finished).</summary>
    public void ForgetCurrentBeatmap() => _previous = null;

    public void Poll(bool allowBeatmapEvents = true)
    {
        DateTime now = _clock();
        if (now >= _nextProcessCheck)
        {
            _nextProcessCheck = now + ProcessCheckInterval;
            CheckProcess(now);
        }

        if (!GameLoaded && _running && _loadedAt.HasValue && now >= _loadedAt.Value + StartupGrace)
            GameLoaded = true;
        if (!GameLoaded) return;

        OsuMemorySample? sample;
        try { sample = _probe.ReadMemory(); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception || ex is IOException || ex is UnauthorizedAccessException)
        {
            sample = null; // process exited between the check and the read, or protected
        }
        if (sample == null) return;

        SetMapSelect(sample.OnMapSelectScreen);
        if (!sample.OnMapSelectScreen || !allowBeatmapEvents) return;
        if (string.IsNullOrWhiteSpace(sample.OsuFileName) || string.IsNullOrWhiteSpace(sample.FolderName)) return;

        string folder = sample.FolderName!.TrimEnd();
        string file = sample.OsuFileName!;
        if (folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;

        string key = folder + "\u0001" + file; // folder AND file: two sets can share a diff file name
        if (key == _previous) return;

        string songs = _songsFolder();
        if (string.IsNullOrEmpty(songs)) return;
        string path;
        try { path = Path.Combine(songs, folder, file); }
        catch (ArgumentException) { return; } // illegal characters read from memory
        if (!File.Exists(path)) return;

        _previous = key;
        BeatmapSelected?.Invoke(path);
    }

    private void CheckProcess(DateTime now)
    {
        OsuProcessInfo? info;
        try { info = _probe.FindProcess(); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception || ex is UnauthorizedAccessException)
        {
            info = null;
        }

        if (info != null && !_running)
        {
            _running = true;
            _loadedAt = now;
            RunningChanged?.Invoke(true);
            ExecutableDetected?.Invoke(info.ExecutablePath);
        }
        else if (info == null && _running)
        {
            _running = false;
            _loadedAt = null;
            GameLoaded = false;
            _previous = null;
            SetMapSelect(false);
            RunningChanged?.Invoke(false);
        }
    }

    private void SetMapSelect(bool value)
    {
        if (_mapSelect == value) return;
        _mapSelect = value;
        MapSelectScreenChanged?.Invoke(value);
    }

    public void Dispose() => (_probe as IDisposable)?.Dispose();
}
