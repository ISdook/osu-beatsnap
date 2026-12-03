using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class SoundStretchAudioProcessorTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private readonly string _input;

    public SoundStretchAudioProcessorTests()
    {
        _input = Path.Combine(_dir, "song.mp3");
        File.WriteAllBytes(_input, new byte[] { 1, 2, 3, 4 });
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class FakeCodec : IAudioCodec
    {
        public Action<string, string>? OnDecode;
        public Action<string, string, bool>? OnEncode;
        public bool? HighQualitySeen;
        public string? DecodeInput;
        public void DecodeToWav(string inputPath, string wavPath)
        {
            DecodeInput = inputPath;
            if (OnDecode != null) OnDecode(inputPath, wavPath); else File.WriteAllBytes(wavPath, new byte[] { 9, 9 });
        }
        public void EncodeToMp3(string wavPath, string mp3Path, bool highQuality)
        {
            HighQualitySeen = highQuality;
            if (OnEncode != null) OnEncode(wavPath, mp3Path, highQuality); else File.WriteAllBytes(mp3Path, new byte[] { 7, 7, 7 });
        }
    }

    private sealed class FakeRunner : IProcessRunner
    {
        public string? File_, Args;
        public int ExitCode;
        public bool WriteOutput = true;
        public Func<Task>? Hook;
        public async Task<ProcessResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
        {
            File_ = fileName; Args = arguments;
            if (Hook != null) await Hook();
            ct.ThrowIfCancellationRequested();
            // second quoted token is the output wav
            string[] quoted = arguments.Split('"');
            if (WriteOutput) File.WriteAllBytes(quoted[3], new byte[] { 5, 5 });
            return new ProcessResult(ExitCode, "", ExitCode == 0 ? "" : "something went wrong");
        }
    }

    private SoundStretchAudioProcessor Create(FakeCodec codec, FakeRunner runner) => new SoundStretchAudioProcessor("soundstretch.exe", codec, runner, _dir);

    private string[] Leftovers() => Directory.GetFiles(_dir).Where(f => Path.GetFileName(f).StartsWith("osubeatsnap-")).ToArray();

    // ---- arguments --------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("1.1", false, false, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=10")]
    [InlineData("1.1", false, false, true, "\"a.wav\" \"b.wav\" -tempo=10")]
    [InlineData("1.25", false, false, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=25")]
    [InlineData("0.8", false, false, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=-20")]
    [InlineData("1.1", false, true, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=10 -pitch=1.650042")]
    [InlineData("0.5", false, true, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=-50 -pitch=-12")]
    [InlineData("2", false, true, true, "\"a.wav\" \"b.wav\" -tempo=100 -pitch=12")]
    [InlineData("1.0", true, false, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=-33.333333")]
    [InlineData("1.5", true, false, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=0")]
    [InlineData("1.0", true, true, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=-33.333333")]   // 12*log2(1) = 0 -> no -pitch
    [InlineData("1.5", true, true, false, "\"a.wav\" \"b.wav\" -quick -naa -tempo=0 -pitch=7.019550")]
    public void ArgumentsMatchTheDocumentedFormulas(string multiplier, bool preDt, bool pitch, bool highQuality, string expected)
    {
        // expected strings above are written with a fixed-width pitch only where the value needs trailing zeros trimmed
        expected = expected.Replace("-pitch=7.019550", "-pitch=7.01955");
        string actual = SoundStretchAudioProcessor.BuildArguments("a.wav", "b.wav", decimal.Parse(multiplier, CultureInfo.InvariantCulture), preDt, pitch, highQuality);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    public void ArgumentsNeverUseTheCurrentCulture(string culture)
    {
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
            string args = SoundStretchAudioProcessor.BuildArguments("a.wav", "b.wav", 1.1m, false, true, false);
            Assert.Equal("\"a.wav\" \"b.wav\" -quick -naa -tempo=10 -pitch=1.650042", args);
            Assert.DoesNotContain(",", args);
        }
        finally { Thread.CurrentThread.CurrentCulture = saved; }
    }

    // ---- pipeline ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ProducesTheMp3AndCleansEveryTempFile()
    {
        var codec = new FakeCodec(); var runner = new FakeRunner();
        string output = Path.Combine(_dir, "out", "song 1.100x.mp3");
        await Create(codec, runner).GenerateAsync(new AudioGenerationRequest(_input, output, 1.1m, false, false, false), CancellationToken.None);

        Assert.True(File.Exists(output));
        Assert.Equal(new byte[] { 7, 7, 7 }, File.ReadAllBytes(output));
        Assert.Equal("soundstretch.exe", runner.File_);
        Assert.Contains("-quick -naa -tempo=10", runner.Args);
        Assert.False(codec.HighQualitySeen == true);
        Assert.Empty(Leftovers());
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(_input)); // the original is never touched
        Assert.NotEqual(_input, codec.DecodeInput);                          // the decoder works on a private copy
    }

    [Fact]
    public async Task HighQualityUsesFullSoundTouchAndStandardLame()
    {
        var codec = new FakeCodec(); var runner = new FakeRunner();
        await Create(codec, runner).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.3m, false, false, true), CancellationToken.None);
        Assert.True(codec.HighQualitySeen == true);
        Assert.DoesNotContain("-quick", runner.Args);
        Assert.DoesNotContain("-naa", runner.Args);
    }

    [Fact]
    public async Task OggInputIsAccepted_AndExistingOutputIsReplaced()
    {
        string ogg = Path.Combine(_dir, "song.OGG");
        File.WriteAllBytes(ogg, new byte[] { 1 });
        string output = Path.Combine(_dir, "o.mp3");
        File.WriteAllBytes(output, new byte[] { 0 });
        await Create(new FakeCodec(), new FakeRunner()).GenerateAsync(new AudioGenerationRequest(ogg, output, 1.2m, false, false, false), CancellationToken.None);
        Assert.Equal(new byte[] { 7, 7, 7 }, File.ReadAllBytes(output));
    }

    [Theory]
    [InlineData("song.wav")]
    [InlineData("song.flac")]
    [InlineData("song")]
    public async Task UnsupportedFormatsAreRejectedBeforeAnyWork(string name)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, new byte[] { 1 });
        var runner = new FakeRunner();
        await Assert.ThrowsAsync<NotSupportedException>(() => Create(new FakeCodec(), runner).GenerateAsync(new AudioGenerationRequest(path, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
        Assert.Null(runner.Args);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task MissingInputThrowsFileNotFound()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(() => Create(new FakeCodec(), new FakeRunner()).GenerateAsync(new AudioGenerationRequest(Path.Combine(_dir, "nope.mp3"), Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
    }

    [Fact]
    public async Task SoundStretchFailureCleansUpAndWritesNothing()
    {
        var runner = new FakeRunner { ExitCode = 2 };
        string output = Path.Combine(_dir, "o.mp3");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Create(new FakeCodec(), runner).GenerateAsync(new AudioGenerationRequest(_input, output, 1.2m, false, false, false), CancellationToken.None));
        Assert.StartsWith("soundstretch failed", ex.Message);
        Assert.Contains("something went wrong", ex.Message);
        Assert.False(File.Exists(output));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task MissingSoundStretchOutputIsAFailureEvenWithExitCodeZero()
    {
        var runner = new FakeRunner { WriteOutput = false };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(new FakeCodec(), runner).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task DecoderAndEncoderFailuresCleanUp()
    {
        var badDecode = new FakeCodec { OnDecode = (i, w) => { File.WriteAllBytes(w, new byte[] { 1 }); throw new InvalidDataException("corrupt mp3"); } };
        await Assert.ThrowsAsync<InvalidDataException>(() => Create(badDecode, new FakeRunner()).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
        Assert.Empty(Leftovers());

        var badEncode = new FakeCodec { OnEncode = (w, m, q) => { File.WriteAllBytes(m, new byte[] { 1 }); throw new DllNotFoundException("libmp3lame.64.dll"); } };
        await Assert.ThrowsAsync<DllNotFoundException>(() => Create(badEncode, new FakeRunner()).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
        Assert.Empty(Leftovers());
        Assert.False(File.Exists(Path.Combine(_dir, "o.mp3")));
    }

    [Fact]
    public async Task EmptyEncoderOutputIsAFailure()
    {
        var codec = new FakeCodec { OnEncode = (w, m, q) => File.WriteAllBytes(m, new byte[0]) };
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(codec, new FakeRunner()).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), CancellationToken.None));
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task CancellationDuringSoundStretchCleansUp()
    {
        using (var cts = new CancellationTokenSource())
        {
            var runner = new FakeRunner { Hook = () => { cts.Cancel(); return Task.FromResult(true); } };
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create(new FakeCodec(), runner).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 1.2m, false, false, false), cts.Token));
        }
        Assert.Empty(Leftovers());
        Assert.False(File.Exists(Path.Combine(_dir, "o.mp3")));
    }

    [Fact]
    public async Task NonPositiveMultiplierIsRejected()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Create(new FakeCodec(), new FakeRunner()).GenerateAsync(new AudioGenerationRequest(_input, Path.Combine(_dir, "o.mp3"), 0m, false, false, false), CancellationToken.None));
    }
}
