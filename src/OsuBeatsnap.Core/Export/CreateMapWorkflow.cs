using System;
using System.IO;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Export;

/// <summary>The two kinds of dialog the Create Map flow can raise; the WinForms shell implements this with MessageBoxes.</summary>
public interface IUserNotifier
{
    /// <summary>One-time explanation shown the first time a map with AR or OD above 10 is generated.</summary>
    void ShowHighArOdNotice();

    void ShowError(string title, string message);
}

/// <summary>
/// The Create Map button / hotkey: one-time DT notice, run the export, report failures. The editor state is restored by
/// <see cref="BeatmapEditorController.GenerateBeatmapAsync"/> (try/finally), so a failed export can never leave the UI in "Working...".
/// </summary>
public sealed class CreateMapWorkflow
{
    public const string ErrorTitle = "Generating Map failed";

    private readonly BeatmapEditorController _controller;
    private readonly AppSettings _settings;
    private readonly ISettingsStore? _store;
    private readonly IUserNotifier _notifier;
    private int _running;

    public CreateMapWorkflow(BeatmapEditorController controller, AppSettings settings, ISettingsStore? store, IUserNotifier notifier)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _store = store;
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
    }

    public bool IsRunning => _running != 0;

    /// <summary>Returns the export result, or null when nothing was generated (no map loaded, already running, cancelled, failed).</summary>
    public async Task<BeatmapExportResult?> RunAsync()
    {
        if (_controller.State != EditorState.Ready || _controller.NewBeatmap == null) return null;
        if (System.Threading.Interlocked.Exchange(ref _running, 1) != 0) return null; // hotkey pressed again while working
        try
        {
            var map = _controller.NewBeatmap;
            bool hasAr = map.Mode != GameMode.Taiko && map.Mode != GameMode.Mania;
            if (!_settings.HighARODMessageShown && ((hasAr && map.ApproachRate > 10m) || map.OverallDifficulty > 10m))
            {
                _notifier.ShowHighArOdNotice();
                _settings.HighARODMessageShown = true;
                SaveSettings();
            }

            try
            {
                return await _controller.GenerateBeatmapAsync();
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            catch (Exception ex)
            {
                _notifier.ShowError(ErrorTitle, Describe(ex));
                return null;
            }
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _running, 0);
        }
    }

    private void SaveSettings()
    {
        try { _store?.Save(_settings); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* the flag only suppresses a notice */ }
    }

    public static string Describe(Exception ex)
    {
        switch (ex)
        {
            case FileNotFoundException f: return "A required file is missing:\n" + (f.FileName ?? f.Message) + "\n\n" + f.Message;
            case NotSupportedException n: return n.Message + "\n\nosu!beatsnap can only speed up .mp3 and .ogg audio.";
            case InvalidOperationException i when i.Message.StartsWith("soundstretch", StringComparison.OrdinalIgnoreCase):
                return i.Message + "\n\nMake sure binaries\\soundstretch.exe and libmp3lame.64.dll are next to the application.";
            case System.ComponentModel.Win32Exception w: return "Could not start an external program: " + w.Message;
            case IOException io: return "A file operation failed: " + io.Message;
            case UnauthorizedAccessException ua: return "Access was denied: " + ua.Message;
            default: return ex.Message;
        }
    }
}
