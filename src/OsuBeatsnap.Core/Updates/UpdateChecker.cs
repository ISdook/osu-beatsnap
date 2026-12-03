using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace OsuBeatsnap.Core.Updates;

/// <summary>The newest release on GitHub.</summary>
/// <param name="ExeUrl">Download URL of the release's <c>osu-beatsnap.exe</c>, or null when the release has none.</param>
public sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string? ExeUrl);

/// <summary>
/// Asks GitHub for the latest release of the repository named in version.txt ("github repository name: owner/repo") and downloads
/// its portable exe. GitHub's API is anonymous here (60 requests / hour / IP is plenty for a check per start or click).
/// </summary>
public sealed class UpdateChecker
{
    public const string ExeAssetName = "osu-beatsnap.exe";

    private readonly string _repository;

    public UpdateChecker(string repository)
    {
        _repository = string.IsNullOrWhiteSpace(repository) ? throw new ArgumentException("repository is required", nameof(repository)) : repository.Trim();
    }

    public string ReleasesPage => "https://github.com/" + _repository + "/releases/latest";

    /// <summary>The latest release; throws <see cref="WebException"/> / <see cref="IOException"/> when GitHub cannot be reached.</summary>
    public ReleaseInfo? GetLatest()
    {
        EnableModernTls();
        var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + _repository + "/releases/latest");
        request.UserAgent = "osu-beatsnap-updater";
        request.Accept = "application/vnd.github+json";
        request.Timeout = 10000;
        request.ReadWriteTimeout = 10000;
        using (var response = (HttpWebResponse)request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream()!, Encoding.UTF8))
            return ParseRelease(reader.ReadToEnd());
    }

    public static ReleaseInfo? ParseRelease(string json)
    {
        object? root;
        try { root = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.DeserializeObject(json); }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        if (root is not IDictionary<string, object> obj) return null;
        if (obj.TryGetValue("draft", out object? draft) && draft is bool d && d) return null;
        if (obj.TryGetValue("prerelease", out object? pre) && pre is bool p && p) return null;

        string tag = Str(obj, "tag_name");
        Version? version = ParseVersion(tag);
        if (version == null) return null;

        string? exeUrl = null;
        if (obj.TryGetValue("assets", out object? assets) && assets is IEnumerable list)
        {
            foreach (object item in list)
            {
                if (item is IDictionary<string, object> asset
                    && string.Equals(Str(asset, "name"), ExeAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    exeUrl = Str(asset, "browser_download_url");
                    break;
                }
            }
        }
        return new ReleaseInfo(version, tag, Str(obj, "html_url"), string.IsNullOrEmpty(exeUrl) ? null : exeUrl);
    }

    /// <summary>"v1.2.0", "1.2", "1.2.0.0" → Version; null for anything else.</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = text!.Trim().TrimStart('v', 'V');
        int dash = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (dash >= 0) t = t.Substring(0, dash);
        if (!Version.TryParse(t, out Version? v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    public static bool IsNewer(Version candidate, Version current)
        => candidate.CompareTo(new Version(current.Major, current.Minor, Math.Max(current.Build, 0))) > 0;

    /// <summary>Downloads <paramref name="url"/> to <paramref name="targetPath"/> and checks that the result is a Windows executable.</summary>
    public static void Download(string url, string targetPath, Action<int>? progressPercent = null, CancellationToken ct = default)
    {
        EnableModernTls();
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "osu-beatsnap-updater";
        request.Timeout = 30000;
        request.ReadWriteTimeout = 30000;
        request.AllowAutoRedirect = true;
        string temp = targetPath + ".part";
        try
        {
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var input = response.GetResponseStream()!)
            using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                long total = response.ContentLength, done = 0;
                var buffer = new byte[81920];
                int read, lastPercent = -1;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    output.Write(buffer, 0, read);
                    done += read;
                    if (total > 0 && progressPercent != null)
                    {
                        int percent = (int)(done * 100 / total);
                        if (percent != lastPercent) { lastPercent = percent; progressPercent(percent); }
                    }
                }
            }
            var info = new FileInfo(temp);
            if (info.Length < 100 * 1024) throw new InvalidDataException("the downloaded file is too small to be the app");
            using (var check = File.OpenRead(temp))
                if (check.ReadByte() != 'M' || check.ReadByte() != 'Z') throw new InvalidDataException("the downloaded file is not a Windows program");
            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(temp, targetPath);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void EnableModernTls()
    {
        try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
        catch (NotSupportedException) { }
    }

    private static string Str(IDictionary<string, object> obj, string key)
        => obj.TryGetValue(key, out object? value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";
}
