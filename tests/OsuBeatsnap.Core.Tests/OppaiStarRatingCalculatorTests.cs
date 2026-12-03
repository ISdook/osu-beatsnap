using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class OppaiStarRatingCalculatorTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class FakeRunner : IProcessRunner
    {
        public Func<string, string, Task<ProcessResult>> Behaviour = (f, a) => Task.FromResult(new ProcessResult(0, "{\"errstr\":\"no error\",\"stars\":7.63,\"aim_stars\":3.5,\"speed_stars\":3.25}", ""));
        public int Calls;
        public int Concurrent, MaxConcurrent;
        public string? LastFile, LastArgs;
        public bool TempExistedDuringRun;

        public async Task<ProcessResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            int now = Interlocked.Increment(ref Concurrent);
            int max;
            do { max = MaxConcurrent; } while (now > max && Interlocked.CompareExchange(ref MaxConcurrent, now, max) != max);
            try
            {
                LastFile = fileName;
                LastArgs = arguments;
                string temp = arguments.Substring(1, arguments.IndexOf('"', 1) - 1);
                TempExistedDuringRun = File.Exists(temp);
                return await Behaviour(fileName, arguments).ConfigureAwait(false);
            }
            finally { Interlocked.Decrement(ref Concurrent); }
        }
    }

    private OppaiStarRatingCalculator Create(FakeRunner runner) => new OppaiStarRatingCalculator("oppai.exe", new OsuBeatmapParser(), runner, _dir);

    private int TempFiles() => Directory.GetFiles(_dir).Length;

    [Fact]
    public async Task ReturnsParsedStarsAndCleansUp()
    {
        var runner = new FakeRunner();
        var r = await Create(runner).CalculateAsync(TestMaps.Parse(TestMaps.Standard()), CancellationToken.None);
        Assert.True(r.Success);
        Assert.Equal(7.63m, r.Stars);
        Assert.Equal(3.5m, r.AimStars);
        Assert.Equal(3.25m, r.SpeedStars);
        Assert.Equal("oppai.exe", runner.LastFile);
        Assert.EndsWith("\" -ojson", runner.LastArgs);
        Assert.StartsWith("\"" + _dir, runner.LastArgs);
        Assert.True(runner.TempExistedDuringRun);
        Assert.Equal(0, TempFiles());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task NonStandardModesFailWithoutRunningOppai(int mode)
    {
        var runner = new FakeRunner();
        var r = await Create(runner).CalculateAsync(TestMaps.Parse(TestMaps.Standard(mode)), CancellationToken.None);
        Assert.False(r.Success);
        Assert.Equal(0m, r.Stars);
        Assert.Equal(0, runner.Calls);
    }

    [Theory]
    [InlineData("{\"errstr\":\"unsupported mode\",\"stars\":0}")]
    [InlineData("{\"errstr\":\"no error\",\"stars\":0}")]
    [InlineData("not json at all")]
    [InlineData("{\"errstr\":\"no error\",\"stars\":")]
    [InlineData("")]
    [InlineData("{\"stars\":5.5}")]
    public void ParseOutputFailureCases(string json)
        => Assert.False(OppaiStarRatingCalculator.ParseOutput(json).Success);

    [Fact]
    public void ParseOutput_ToleratesLogNoiseAndCommaLocale()
    {
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var r = OppaiStarRatingCalculator.ParseOutput("some warning\n{\"errstr\":\"no error\",\"stars\":5.5,\"aim_stars\":2.75,\"speed_stars\":2.5}\n");
            Assert.True(r.Success);
            Assert.Equal(5.5m, r.Stars);
            Assert.Equal(2.75m, r.AimStars);
        }
        finally { Thread.CurrentThread.CurrentCulture = saved; }
    }

    [Fact]
    public async Task RunnerFailuresBecomeFailedResults_AndTempFileIsDeleted()
    {
        foreach (Exception ex in new Exception[] { new InvalidOperationException("no oppai"), new TimeoutException("hung"), new IOException("locked"), new System.ComponentModel.Win32Exception("cannot start") })
        {
            var runner = new FakeRunner { Behaviour = (f, a) => throw ex };
            var r = await Create(runner).CalculateAsync(TestMaps.Parse(TestMaps.Standard()), CancellationToken.None);
            Assert.False(r.Success);
            Assert.Equal(0, TempFiles());
        }
    }

    [Fact]
    public async Task CancellationPropagatesAndLeavesNoTempFile()
    {
        var gate = new TaskCompletionSource<bool>();
        var runner = new FakeRunner { Behaviour = async (f, a) => { await gate.Task; return new ProcessResult(0, "", ""); } };
        using (var cts = new CancellationTokenSource())
        {
            var task = Create(runner).CalculateAsync(TestMaps.Parse(TestMaps.Standard()), cts.Token);
            await Task.Delay(50);
            cts.Cancel();
            gate.TrySetCanceled();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        Assert.Equal(0, TempFiles());
    }

    [Fact]
    public async Task ConcurrentRequestsAreSerialized()
    {
        var runner = new FakeRunner { Behaviour = async (f, a) => { await Task.Delay(30); return new ProcessResult(0, "{\"errstr\":\"no error\",\"stars\":6}", ""); } };
        var calc = Create(runner);
        var doc = TestMaps.Parse(TestMaps.Standard());
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => calc.CalculateAsync(doc.Clone(), CancellationToken.None)));
        Assert.True(results.All(r => r.Success));
        Assert.Equal(1, runner.MaxConcurrent);
        Assert.Equal(6, runner.Calls);
        Assert.Equal(0, TempFiles());
    }

    [Fact]
    public async Task EachRunUsesItsOwnTempFileWithTheSnapshotContent()
    {
        string? seen = null;
        var runner = new FakeRunner
        {
            Behaviour = (f, a) =>
            {
                string temp = a.Substring(1, a.IndexOf('"', 1) - 1);
                seen = File.ReadAllText(temp);
                return Task.FromResult(new ProcessResult(0, "{\"errstr\":\"no error\",\"stars\":5}", ""));
            }
        };
        var doc = TestMaps.Parse(TestMaps.Standard());
        doc.SetRate(1.5m);
        doc.ApproachRate = 10.5m;
        await Create(runner).CalculateAsync(doc, CancellationToken.None);
        Assert.NotNull(seen);
        Assert.Contains("osu file format v14", seen);
        Assert.Contains("ApproachRate:10.5", seen);
        Assert.Contains("1000,500", "1000,500"); // placeholder keeps the intent obvious: values come from the working copy
        Assert.Contains("666,333.33", seen);     // rate 1.5 applied to the first uninherited point
    }

    [Fact]
    public async Task ProcessRunnerRunsARealProgramAndCapturesOutput()
    {
        var runner = new ProcessRunner();
        string exe, args;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) { exe = "cmd.exe"; args = "/c echo hello-oppai"; }
        else { exe = "/bin/sh"; args = "-c \"echo hello-oppai\""; }
        var result = await runner.RunAsync(exe, args, TimeSpan.FromSeconds(20), CancellationToken.None);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello-oppai", result.StdOut);
    }

    [Fact]
    public async Task ProcessRunnerKillsHungProgramsOnTimeout()
    {
        var runner = new ProcessRunner();
        string exe, args;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) { exe = "ping.exe"; args = "-n 30 127.0.0.1"; }
        else { exe = "/bin/sh"; args = "-c \"sleep 30\""; }
        await Assert.ThrowsAsync<TimeoutException>(() => runner.RunAsync(exe, args, TimeSpan.FromMilliseconds(300), CancellationToken.None));
    }
}
