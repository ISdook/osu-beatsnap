using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Logging;

namespace OsuBeatsnap.Core.Lazer;

public enum LazerStatus
{
    /// <summary>osu!lazer is not running.</summary>
    NotRunning,
    /// <summary>lazer runs, but tosu (which reads lazer's selection) is not reachable.</summary>
    NoTosu,
    /// <summary>lazer runs and the app is installing / starting its own copy of tosu.</summary>
    StartingTosu,
    /// <summary>lazer runs and tosu reports its selection: maps are followed automatically.</summary>
    Following,
}

/// <summary>
/// Follows the map selected in osu!lazer's song select through tosu. Everything slow (process check, HTTP, copying files) runs on a
/// background thread; events are raised through the <see cref="IUiDispatcher"/>, i.e. on the UI thread.
/// </summary>
public sealed class LazerWatcher : IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan ProcessCheckInterval = TimeSpan.FromSeconds(2);

    private readonly ITosuClient _tosu;
    private readonly LazerMapStager _stager;
    private readonly Func<bool> _isLazerRunning;
    private readonly IUiDispatcher _ui;
    private readonly CancellationTokenSource _cts = new CancellationTokenSource();
    private Task? _loop;

    private bool _lazerRunning;
    private DateTime _nextProcessCheck = DateTime.MinValue;
    private LazerStatus _status = LazerStatus.NotRunning;
    private bool _mapSelect;
    private string? _lastChecksum;
    private volatile bool _paused;
    private readonly Func<bool>? _ensureTosu;
    private DateTime _nextTosuStart = DateTime.MinValue;
    public static readonly TimeSpan TosuRetryInterval = TimeSpan.FromSeconds(20);

    /// <param name="ensureTosu">Optional: starts the app's own tosu when none answers (returns true when it is starting / running).
    /// Called on the watcher's background thread, at most every <see cref="TosuRetryInterval"/>.</param>
    public LazerWatcher(ITosuClient tosu, LazerMapStager stager, Func<bool> isLazerRunning, IUiDispatcher ui, Func<bool>? ensureTosu = null)
    {
        _ensureTosu = ensureTosu;
        _tosu = tosu ?? throw new ArgumentNullException(nameof(tosu));
        _stager = stager ?? throw new ArgumentNullException(nameof(stager));
        _isLazerRunning = isLazerRunning ?? throw new ArgumentNullException(nameof(isLazerRunning));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
    }

    public event Action<LazerStatus>? StatusChanged;
    public event Action<bool>? MapSelectScreenChanged;
    /// <summary>Path of the staged .osu of the newly selected lazer map.</summary>
    public event Action<string>? BeatmapSelected;

    public LazerStatus Status => _status;

    /// <summary>osu!lazer's file store folder as tosu last reported it (its parent holds client.realm).</summary>
    public string? LastFilesFolder { get; private set; }

    /// <summary>lazer checksum of a map this watcher loaded, or null (map from osu! stable / a file).</summary>
    public string? ChecksumOf(string? osuPath) => _stager.ChecksumOf(osuPath);

    /// <summary>While true (a map is being generated) selections are not reported; the next one after resuming is.</summary>
    public bool Paused { get => _paused; set => _paused = value; }

    public void Start()
    {
        if (_loop != null) return;
        _loop = Task.Run(() => RunAsync(_cts.Token));
    }

    /// <summary>Forget the last map so the current selection is reported again.</summary>
    public void ForgetCurrentBeatmap() => _lastChecksum = null;

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { PollOnce(DateTime.UtcNow); }
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { /* never let the watcher die; try again next tick */ }
            try { await Task.Delay(PollInterval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>One poll (tests call this directly).</summary>
    public void PollOnce(DateTime now)
    {
        if (now >= _nextProcessCheck)
        {
            _nextProcessCheck = now + ProcessCheckInterval;
            _lazerRunning = _isLazerRunning();
        }
        if (!_lazerRunning)
        {
            SetMapSelect(false);
            SetStatus(LazerStatus.NotRunning);
            _lastChecksum = null;
            return;
        }

        TosuSnapshot? snapshot = _tosu.TryRead();
        if (snapshot == null || !snapshot.IsLazer)
        {
            SetMapSelect(false);
            if (snapshot == null && _ensureTosu != null)
            {
                if (now >= _nextTosuStart)
                {
                    _nextTosuStart = now + TosuRetryInterval;
                    bool starting;
                    try { starting = _ensureTosu(); }
                    catch (Exception ex) when (!(ex is OutOfMemoryException)) { starting = false; }
                    SetStatus(starting ? LazerStatus.StartingTosu : LazerStatus.NoTosu);
                }
                return; // keep "starting" until tosu answers (it needs a few seconds to find lazer)
            }
            SetStatus(LazerStatus.NoTosu);
            return;
        }

        SetStatus(LazerStatus.Following);
        if (!string.IsNullOrWhiteSpace(snapshot.SongsFolder)) LastFilesFolder = snapshot.SongsFolder;
        SetMapSelect(snapshot.OnMapSelectScreen);
        if (!snapshot.OnMapSelectScreen || _paused) return;
        if (string.IsNullOrEmpty(snapshot.BeatmapFile)) return;

        string key = snapshot.Checksum.Length > 0 ? snapshot.Checksum : snapshot.BeatmapFile;
        if (key == _lastChecksum) return;

        string staged;
        try { staged = _stager.Stage(snapshot); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is BeatmapParseException
                                   || ex is ArgumentException || ex is NotSupportedException || ex is FormatException)
        {
            AppLog.Warn("lazer: could not copy the selected map (" + snapshot.Artist + " - " + snapshot.Title + " [" + snapshot.Version + "], file " +
                        snapshot.BeatmapFile + " in " + snapshot.SongsFolder + ")", ex);
            _lastChecksum = key; // don't retry a broken map 2.5 times per second
            return;
        }
        AppLog.Info("lazer: selected " + snapshot.Artist + " - " + snapshot.Title + " [" + snapshot.Version + "] md5=" + snapshot.Checksum + " -> " + staged);
        _lastChecksum = key;
        _ui.Send(() => BeatmapSelected?.Invoke(staged));
    }

    private void SetStatus(LazerStatus status)
    {
        if (_status == status) return;
        AppLog.Info("lazer status: " + _status + " -> " + status);
        _status = status;
        _ui.Send(() => StatusChanged?.Invoke(status));
    }

    private void SetMapSelect(bool value)
    {
        if (_mapSelect == value) return;
        _mapSelect = value;
        _ui.Send(() => MapSelectScreenChanged?.Invoke(value));
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); }
        catch (AggregateException) { }
        _cts.Dispose();
    }
}
