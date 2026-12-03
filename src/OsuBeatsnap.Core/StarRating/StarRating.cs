using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.StarRating;

public interface IStarRatingCalculator
{
    /// <summary>Star rating of <paramref name="beatmap"/> as it would be written to disk right now. Never throws for bad maps.</summary>
    Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct);
}

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

/// <summary>Runs an external program and captures its output (abstracted so oppai can be faked in tests).</summary>
public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct);
}

/// <summary><see cref="System.Diagnostics.Process"/> based runner: hidden window, redirected output, kill on timeout/cancel.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        using (var process = new Process { StartInfo = psi, EnableRaisingEvents = true })
        {
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            var exited = new TaskCompletionSource<bool>();
            var outDone = new TaskCompletionSource<bool>();
            var errDone = new TaskCompletionSource<bool>();
            process.OutputDataReceived += (s, e) => { if (e.Data == null) outDone.TrySetResult(true); else lock (stdout) stdout.AppendLine(e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) errDone.TrySetResult(true); else lock (stderr) stderr.AppendLine(e.Data); };
            process.Exited += (s, e) => exited.TrySetResult(true);

            if (!process.Start()) throw new InvalidOperationException("could not start " + fileName);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using (ct.Register(() => TryKill(process)))
            {
                Task finished = await Task.WhenAny(exited.Task, Task.Delay(timeout, ct)).ConfigureAwait(false);
                if (finished != exited.Task)
                {
                    TryKill(process);
                    ct.ThrowIfCancellationRequested();
                    throw new TimeoutException(Path.GetFileName(fileName) + " did not finish within " + timeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + "s");
                }
                // make sure the redirected streams are fully drained before reading the buffers
                await Task.WhenAll(outDone.Task, errDone.Task).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                lock (stdout) lock (stderr)
                    return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());
            }
        }
    }

    private static void TryKill(Process p)
    {
        try { if (!p.HasExited) p.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}

/// <summary>
/// Star rating through <c>binaries\oppai.exe "&lt;file&gt;" -ojson</c> (01_REPO_ANALYSIS.md §5.8). Runs are serialized,
/// every run uses a unique temp file that is always deleted, and anything that is not an osu!standard map with
/// <c>"errstr": "no error"</c> yields <see cref="StarRatingResult.Failed"/>.
/// </summary>
public sealed class OppaiStarRatingCalculator : IStarRatingCalculator
{
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(30);

    private readonly string _oppaiPath;
    private readonly IBeatmapParser _parser;
    private readonly IProcessRunner _runner;
    private readonly string _tempDirectory;
    private readonly SemaphoreSlim _serial = new SemaphoreSlim(1, 1);

    public OppaiStarRatingCalculator(string oppaiPath, IBeatmapParser parser, IProcessRunner? runner = null, string? tempDirectory = null)
    {
        _oppaiPath = oppaiPath ?? throw new ArgumentNullException(nameof(oppaiPath));
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _runner = runner ?? new ProcessRunner();
        _tempDirectory = tempDirectory ?? Path.GetTempPath();
    }

    public async Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct)
    {
        if (beatmap == null) throw new ArgumentNullException(nameof(beatmap));
        if (beatmap.Mode != GameMode.Osu) return StarRatingResult.Failed; // oppai only models osu!standard

        // serialize NOW (caller-side snapshot): later edits to the live beatmap cannot leak into this run
        string content = Serialize(beatmap);
        string temp = Path.Combine(_tempDirectory, "osubeatsnap-oppai-" + Guid.NewGuid().ToString("N") + ".osu");

        bool entered = false;
        try
        {
            await _serial.WaitAsync(ct).ConfigureAwait(false);
            entered = true;
            ct.ThrowIfCancellationRequested();

            File.WriteAllText(temp, content, new UTF8Encoding(true));
            ProcessResult result = await _runner.RunAsync(_oppaiPath, "\"" + temp + "\" -ojson", RunTimeout, ct).ConfigureAwait(false);
            return ParseOutput(result.StdOut);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException
                                   || ex is TimeoutException || ex is System.ComponentModel.Win32Exception)
        {
            return StarRatingResult.Failed; // missing oppai.exe, locked temp dir, hung process, ...
        }
        finally
        {
            TryDelete(temp);
            if (entered) _serial.Release();
        }
    }

    private string Serialize(BeatmapDocument beatmap)
    {
        // IBeatmapParser only exposes WriteFile; round-trip through a unique temp file when a custom parser is injected
        if (_parser is OsuBeatmapParser concrete) return concrete.Serialize(beatmap);
        string scratch = Path.Combine(_tempDirectory, "osubeatsnap-ser-" + Guid.NewGuid().ToString("N") + ".osu");
        try
        {
            _parser.WriteFile(beatmap, scratch);
            return File.ReadAllText(scratch, Encoding.UTF8);
        }
        finally { TryDelete(scratch); }
    }

    /// <summary>Parses oppai's JSON: needs <c>errstr == "no error"</c> and a positive <c>stars</c>; invalid JSON =&gt; failure.</summary>
    public static StarRatingResult ParseOutput(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return StarRatingResult.Failed;
        try
        {
            // oppai prints one JSON object (possibly preceded by log noise); take the outermost braces
            int start = json!.IndexOf('{');
            int end = json.LastIndexOf('}');
            if (start < 0 || end <= start) return StarRatingResult.Failed;

            var serializer = new JavaScriptSerializer();
            var map = serializer.DeserializeObject(json.Substring(start, end - start + 1)) as IDictionary<string, object>;
            if (map == null) return StarRatingResult.Failed;
            if (!map.TryGetValue("errstr", out var err) || !string.Equals(Convert.ToString(err, CultureInfo.InvariantCulture), "no error", StringComparison.Ordinal))
                return StarRatingResult.Failed;

            decimal stars = ReadNumber(map, "stars");
            decimal aim = ReadNumber(map, "aim_stars");
            decimal speed = ReadNumber(map, "speed_stars");
            return stars > 0m ? new StarRatingResult(stars, aim, speed, true) : StarRatingResult.Failed;
        }
        catch (ArgumentException) { return StarRatingResult.Failed; }
        catch (InvalidOperationException) { return StarRatingResult.Failed; }
        catch (FormatException) { return StarRatingResult.Failed; }
        catch (OverflowException) { return StarRatingResult.Failed; }
        catch (InvalidCastException) { return StarRatingResult.Failed; }
    }

    private static decimal ReadNumber(IDictionary<string, object> map, string key)
        => map.TryGetValue(key, out var v) && v != null ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m;

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
