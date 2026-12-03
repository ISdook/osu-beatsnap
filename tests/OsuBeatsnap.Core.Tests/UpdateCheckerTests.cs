using System;
using OsuBeatsnap.Core.Updates;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class UpdateCheckerTests
{
    private const string Release = @"{
  ""html_url"": ""https://github.com/ISdook/osu-beatsnap/releases/tag/v1.2.0"",
  ""tag_name"": ""v1.2.0"",
  ""draft"": false,
  ""prerelease"": false,
  ""assets"": [
    { ""name"": ""notes.txt"", ""browser_download_url"": ""https://example.invalid/notes.txt"" },
    { ""name"": ""osu-beatsnap.exe"", ""browser_download_url"": ""https://github.com/ISdook/osu-beatsnap/releases/download/v1.2.0/osu-beatsnap.exe"" }
  ]
}";

    [Fact]
    public void ParsesTheLatestRelease()
    {
        var r = UpdateChecker.ParseRelease(Release)!;
        Assert.Equal(new Version(1, 2, 0), r.Version);
        Assert.Equal("v1.2.0", r.Tag);
        Assert.Equal("https://github.com/ISdook/osu-beatsnap/releases/download/v1.2.0/osu-beatsnap.exe", r.ExeUrl);
        Assert.EndsWith("/tag/v1.2.0", r.PageUrl);
    }

    [Fact]
    public void ReleaseWithoutTheExe_HasNoDownload()
        => Assert.Null(UpdateChecker.ParseRelease(@"{ ""tag_name"": ""v2.0.0"", ""assets"": [] }")!.ExeUrl);

    [Theory]
    [InlineData(@"{ ""tag_name"": ""v2.0.0"", ""draft"": true }")]
    [InlineData(@"{ ""tag_name"": ""v2.0.0"", ""prerelease"": true }")]
    [InlineData(@"{ ""tag_name"": ""latest"" }")]
    [InlineData(@"{ ""message"": ""Not Found"" }")]
    [InlineData("not json")]
    public void IgnoresDraftsPrereleasesAndJunk(string json) => Assert.Null(UpdateChecker.ParseRelease(json));

    [Theory]
    [InlineData("v1.2.0", "1.2.0")]
    [InlineData("1.2", "1.2.0")]
    [InlineData("V1.10.3", "1.10.3")]
    [InlineData("1.2.0-beta", "1.2.0")]
    [InlineData("1.2.0.7", "1.2.0")]
    public void ParsesVersions(string text, string expected) => Assert.Equal(Version.Parse(expected), UpdateChecker.ParseVersion(text));

    [Theory]
    [InlineData("1.1.0", "1.0.0", true)]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.10.0", "1.9.0", true)]   // numeric, not text, comparison
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "1.1.0", false)]
    public void IsNewer(string candidate, string current, bool expected)
        => Assert.Equal(expected, UpdateChecker.IsNewer(Version.Parse(candidate), Version.Parse(current)));
}
