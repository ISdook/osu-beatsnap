using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace OsuBeatsnap.Core.Lazer;

/// <summary>
/// Keeps a private copy of tosu (https://github.com/tosuapp/tosu, LGPL-3.0) in <c>%LOCALAPPDATA%\osu-beatsnap\tosu</c>: downloads the
/// official Windows release from GitHub, updates it when a newer one is out (tosu follows osu!lazer's updates), and writes its
/// <c>tosu.env</c> so it runs quietly (no dashboard, no in-game overlay, no self-update: this class does the updating).
/// </summary>
public sealed class TosuInstaller
{
    public const string LatestReleaseApi = "https://api.github.com/repos/tosuapp/tosu/releases/latest";
    private const string InstalledFile = "installed-version.txt";

    /// <summary>tosu.env values this app relies on; everything else keeps tosu's defaults.</summary>
    public static readonly IReadOnlyDictionary<string, string> RequiredConfig = new Dictionary<string, string>
    {
        ["OPEN_DASHBOARD_ON_STARTUP"] = "false",
        ["ENABLE_AUTOUPDATE"] = "false",
        ["ENABLE_INGAME_OVERLAY"] = "false",
        ["ENABLE_KEY_OVERLAY"] = "false",
    };

    public TosuInstaller(string root) => Root = root ?? throw new ArgumentNullException(nameof(root));

    public string Root { get; }
    public string ExePath => Path.Combine(Root, "tosu.exe");
    public string ConfigPath => Path.Combine(Root, "tosu.env");
    public bool IsInstalled => File.Exists(ExePath);

    public string? InstalledTag
    {
        get
        {
            try { return File.Exists(Path.Combine(Root, InstalledFile)) ? File.ReadAllText(Path.Combine(Root, InstalledFile)).Trim() : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Tag and Windows zip URL of a GitHub "latest release" answer; null when it has no Windows zip.</summary>
    public static (string Tag, string ZipUrl)? ParseLatest(string json)
    {
        object? root;
        try { root = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.DeserializeObject(json); }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        if (root is not IDictionary<string, object> obj) return null;
        string tag = Str(obj, "tag_name");
        if (tag.Length == 0 || !obj.TryGetValue("assets", out object? assets) || assets is not IEnumerable list) return null;
        foreach (object item in list)
        {
            if (item is not IDictionary<string, object> asset) continue;
            string name = Str(asset, "name");
            if (name.IndexOf("windows", StringComparison.OrdinalIgnoreCase) >= 0 && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                return (tag, Str(asset, "browser_download_url"));
        }
        return null;
    }

    /// <summary>
    /// Installs tosu when it is missing and updates it when GitHub has a newer release. Returns true when tosu.exe is ready.
    /// Network problems leave an existing copy in place (it still works for the lazer version it supports).
    /// </summary>
    public bool EnsureInstalled(Action<string>? progress = null)
    {
        Directory.CreateDirectory(Root);
        (string Tag, string ZipUrl)? latest = null;
        try { latest = ParseLatest(Http.GetString(LatestReleaseApi)); }
        catch (Exception ex) when (ex is WebException || ex is IOException) { }

        if (latest != null && (!IsInstalled || !string.Equals(InstalledTag, latest.Value.Tag, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                progress?.Invoke("downloading tosu " + latest.Value.Tag + "...");
                Install(latest.Value.Tag, latest.Value.ZipUrl);
            }
            catch (Exception ex) when (ex is WebException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                if (!IsInstalled) return false;
            }
        }
        if (!IsInstalled) return false;
        WriteConfig();
        return true;
    }

    /// <summary>Downloads the release zip and unpacks it into <see cref="Root"/> (tosu.exe and whatever ships next to it).</summary>
    public void Install(string tag, string zipUrl)
    {
        Directory.CreateDirectory(Root);
        string zip = Path.Combine(Root, "download.zip");
        try
        {
            Http.Download(zipUrl, zip);
            using (var archive = ZipFile.OpenRead(zip))
            {
                if (!archive.Entries.Any(e => string.Equals(e.Name, "tosu.exe", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("the tosu download does not contain tosu.exe");
                string root = Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (entry.Name.Length == 0) continue; // directory
                    // tosu.exe may sit in a sub folder of the zip: flatten that one level so it always ends up as Root\tosu.exe
                    string relative = string.Equals(entry.Name, "tosu.exe", StringComparison.OrdinalIgnoreCase) ? entry.Name : entry.FullName;
                    string target = Path.GetFullPath(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: true);
                }
            }
            File.WriteAllText(Path.Combine(Root, InstalledFile), tag);
        }
        finally
        {
            try { if (File.Exists(zip)) File.Delete(zip); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Creates / patches tosu.env so the required values are set; other lines are kept.</summary>
    public void WriteConfig()
    {
        var lines = File.Exists(ConfigPath) ? File.ReadAllLines(ConfigPath).ToList() : new List<string>();
        foreach (var pair in RequiredConfig)
        {
            int index = lines.FindIndex(l => l.TrimStart().StartsWith(pair.Key + "=", StringComparison.Ordinal));
            string line = pair.Key + "=" + pair.Value;
            if (index >= 0) lines[index] = line;
            else lines.Add(line);
        }
        File.WriteAllLines(ConfigPath, lines);
    }

    private static string Str(IDictionary<string, object> obj, string key)
        => obj.TryGetValue(key, out object? value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";

    private static class Http
    {
        private static WebRequest Create(string url, string? accept = null)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch (NotSupportedException) { }
            var request = WebRequest.Create(url);
            request.Timeout = 20000;
            if (request is HttpWebRequest http)
            {
                http.UserAgent = "osu-beatsnap";
                http.ReadWriteTimeout = 30000;
                if (accept != null) http.Accept = accept;
            }
            return request;
        }

        public static string GetString(string url)
        {
            using (var response = Create(url, "application/vnd.github+json").GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()!, Encoding.UTF8))
                return reader.ReadToEnd();
        }

        public static void Download(string url, string target)
        {
            using (var response = Create(url).GetResponse())
            using (var input = response.GetResponseStream()!)
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write))
                input.CopyTo(output);
        }
    }
}
