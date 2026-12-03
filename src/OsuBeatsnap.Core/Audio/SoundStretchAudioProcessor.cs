using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.StarRating;

namespace OsuBeatsnap.Core.Audio;

/// <summary>
/// decode (.mp3/.ogg) -> temp .wav -> <c>soundstretch.exe</c> -> temp .wav -> LAME mp3. Numbers on the SoundStretch command
/// line are always formatted with the invariant culture, so a comma-decimal OS locale cannot produce <c>-tempo=10,0</c>.
/// </summary>
public sealed class SoundStretchAudioProcessor : IAudioProcessor
{
    public const decimal DoubleTimeFactor = 1.5m;
    private static readonly TimeSpan SoundStretchTimeout = TimeSpan.FromMinutes(10);

    private readonly string _soundStretchPath;
    private readonly IAudioCodec _codec;
    private readonly IProcessRunner _runner;
    private readonly string _tempDirectory;

    public SoundStretchAudioProcessor(string soundStretchPath, IAudioCodec? codec = null, IProcessRunner? runner = null, string? tempDirectory = null)
    {
        _soundStretchPath = soundStretchPath ?? throw new ArgumentNullException(nameof(soundStretchPath));
        _codec = codec ?? new NAudioCodec();
        _runner = runner ?? new ProcessRunner();
        _tempDirectory = tempDirectory ?? Path.GetTempPath();
    }

    /// <summary>Tempo change in percent: <c>(multiplier - 1) * 100</c>, where multiplier is divided by 1.5 for DT compensation.</summary>
    public static decimal TempoPercent(decimal multiplier, bool preDoubleTime)
    {
        decimal effective = preDoubleTime ? multiplier / DoubleTimeFactor : multiplier;
        return (effective - 1m) * 100m;
    }

    /// <summary>Pitch shift in semitones: <c>12 * log2(multiplier)</c> (uses the user rate, not the DT-compensated one).</summary>
    public static double PitchSemitones(decimal multiplier) => 12.0 * Math.Log((double)multiplier, 2.0);

    public static string BuildArguments(string inWav, string outWav, decimal multiplier, bool preDoubleTime, bool changePitch, bool highQuality)
    {
        var inv = CultureInfo.InvariantCulture;
        string args = "\"" + inWav + "\" \"" + outWav + "\"";
        if (!highQuality) args += " -quick -naa";
        args += " -tempo=" + TempoPercent(multiplier, preDoubleTime).ToString("0.######", inv);
        if (changePitch)
        {
            string pitch = PitchSemitones(multiplier).ToString("0.######", inv);
            if (pitch != "0" && pitch != "-0") args += " -pitch=" + pitch;
        }
        return args;
    }

    public async Task GenerateAsync(AudioGenerationRequest request, CancellationToken ct)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (request.Multiplier <= 0m) throw new ArgumentOutOfRangeException(nameof(request), "multiplier must be positive");

        string ext = Path.GetExtension(request.InputPath).ToLowerInvariant();
        if (ext != ".mp3" && ext != ".ogg")
            throw new NotSupportedException("unsupported audio format '" + ext + "' (only .mp3 and .ogg are supported)");
        if (!File.Exists(request.InputPath))
            throw new FileNotFoundException("audio file not found: " + request.InputPath, request.InputPath);

        string id = Guid.NewGuid().ToString("N");
        string copy = Path.Combine(_tempDirectory, "osubeatsnap-" + id + ext);
        string wavIn = Path.Combine(_tempDirectory, "osubeatsnap-" + id + ".wav");
        string wavOut = Path.Combine(_tempDirectory, "osubeatsnap-" + id + ".stretched.wav");
        string mp3Temp = Path.Combine(_tempDirectory, "osubeatsnap-" + id + ".mp3");
        try
        {
            // work on a private copy: osu! may have the original open, and a failed run must never touch the song folder
            await Task.Run(() => CopyShared(request.InputPath, copy), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            await Task.Run(() => _codec.DecodeToWav(copy, wavIn), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            string args = BuildArguments(wavIn, wavOut, request.Multiplier, request.PreDoubleTime, request.ChangePitch, request.HighQuality);
            ProcessResult result = await _runner.RunAsync(_soundStretchPath, args, SoundStretchTimeout, ct).ConfigureAwait(false);
            if (result.ExitCode != 0 || !File.Exists(wavOut))
                throw new InvalidOperationException("soundstretch failed (exit code " + result.ExitCode.ToString(CultureInfo.InvariantCulture) + "): " + Tail(result.StdErr + result.StdOut));
            ct.ThrowIfCancellationRequested();

            await Task.Run(() => _codec.EncodeToMp3(wavOut, mp3Temp, request.HighQuality), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!File.Exists(mp3Temp) || new FileInfo(mp3Temp).Length == 0)
                throw new InvalidOperationException("mp3 encoder produced no output");

            string? outDir = Path.GetDirectoryName(request.OutputMp3Path);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            if (File.Exists(request.OutputMp3Path)) File.Delete(request.OutputMp3Path);
            File.Move(mp3Temp, request.OutputMp3Path);
        }
        finally
        {
            TryDelete(copy); TryDelete(wavIn); TryDelete(wavOut); TryDelete(mp3Temp);
        }
    }

    private static void CopyShared(string source, string destination)
    {
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            input.CopyTo(output);
    }

    private static string Tail(string text)
    {
        text = text.Trim();
        return text.Length <= 400 ? text : text.Substring(text.Length - 400);
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
