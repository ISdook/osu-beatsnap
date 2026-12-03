using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace OsuBeatsnap.Core.Lazer;

/// <summary>What tosu reports about the focused osu! client (only the fields this app needs).</summary>
/// <param name="Client">"lazer" or "stable".</param>
/// <param name="State">tosu GameState number (5 = song select, 11 = multiplayer lobby, 13 = multiplayer song select).</param>
/// <param name="SongsFolder">For lazer: <c>&lt;lazer data&gt;\files</c>, the hashed file store.</param>
/// <param name="BeatmapFile">Path of the .osu, relative to <paramref name="SongsFolder"/> (lazer: <c>a\ab\abcdef…</c>).</param>
public sealed record TosuSnapshot(
    string Client,
    int State,
    string SongsFolder,
    string BeatmapFile,
    string AudioFile,
    string BackgroundFile,
    string Checksum,
    string Artist,
    string Title,
    string Version)
{
    public const int StateSongSelect = 5;
    public const int StateMultiplayerLobby = 11;
    public const int StateMultiplayerSongSelect = 13;

    public bool IsLazer => string.Equals(Client, "lazer", StringComparison.OrdinalIgnoreCase);

    public bool OnMapSelectScreen => State == StateSongSelect || State == StateMultiplayerLobby || State == StateMultiplayerSongSelect;

    public string? Resolve(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || string.IsNullOrWhiteSpace(SongsFolder)) return null;
        try { return Path.Combine(SongsFolder, relative.Replace('/', Path.DirectorySeparatorChar)); }
        catch (ArgumentException) { return null; }
    }
}

/// <summary>Source of <see cref="TosuSnapshot"/>s; null means tosu is not reachable.</summary>
public interface ITosuClient
{
    TosuSnapshot? TryRead();
}

/// <summary>
/// Reads tosu's <c>/json/v2</c> endpoint (tosu: https://github.com/tosuapp/tosu, default <c>http://127.0.0.1:24050</c>). tosu reads
/// osu!lazer's memory; this app has no lazer memory reader of its own.
/// </summary>
public sealed class TosuHttpClient : ITosuClient
{
    public const string DefaultUrl = "http://127.0.0.1:24050/json/v2";

    private readonly string _url;
    private readonly int _timeoutMs;

    public TosuHttpClient(string url = DefaultUrl, int timeoutMs = 700)
    {
        _url = url;
        _timeoutMs = timeoutMs;
    }

    public TosuSnapshot? TryRead()
    {
        try
        {
            var request = (HttpWebRequest)WebRequest.Create(_url);
            request.Proxy = null;                 // localhost: never wait for proxy auto-detection
            request.Timeout = _timeoutMs;
            request.ReadWriteTimeout = _timeoutMs;
            request.KeepAlive = false;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream!, Encoding.UTF8))
                return Parse(reader.ReadToEnd());
        }
        catch (WebException) { return null; }
        catch (IOException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Parses a <c>/json/v2</c> answer; null when it is not one.</summary>
    public static TosuSnapshot? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        object? root;
        try { root = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 256 }.DeserializeObject(json); }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        if (root is not IDictionary<string, object> obj) return null;

        string client = Str(obj, "client");
        if (client.Length == 0) return null;
        return new TosuSnapshot(
            client,
            Int(Get(obj, "state"), "number"),
            Str(Get(obj, "folders"), "songs"),
            Str(Get(obj, "files"), "beatmap"),
            Str(Get(obj, "files"), "audio"),
            Str(Get(obj, "files"), "background"),
            Str(Get(obj, "beatmap"), "checksum"),
            Str(Get(obj, "beatmap"), "artist"),
            Str(Get(obj, "beatmap"), "title"),
            Str(Get(obj, "beatmap"), "version"));
    }

    private static IDictionary<string, object>? Get(IDictionary<string, object>? obj, string key)
        => obj != null && obj.TryGetValue(key, out object? value) ? value as IDictionary<string, object> : null;

    private static string Str(IDictionary<string, object>? obj, string key)
        => obj != null && obj.TryGetValue(key, out object? value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";

    private static int Int(IDictionary<string, object>? obj, string key)
    {
        if (obj == null || !obj.TryGetValue(key, out object? value) || value == null || value is IEnumerable and not string) return -1;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException) { return -1; }
    }
}
