using System;
using System.IO;

namespace OsuBeatsnap.Core.Persistence;

/// <summary>
/// Where user data lives: <c>%LOCALAPPDATA%\osu-beatsnap</c>. The original kept <c>userprofiles.txt</c> next to the exe, which fails
/// when the app is installed under Program Files; files found next to the exe are copied over once.
/// </summary>
public sealed class AppPaths
{
    public const string PresetFileName = "userprofiles.txt";
    public const string SettingsFileName = "settings.txt";

    public AppPaths(string dataDirectory) => DataDirectory = dataDirectory ?? throw new ArgumentNullException(nameof(dataDirectory));

    public string DataDirectory { get; }
    public string PresetFile => Path.Combine(DataDirectory, PresetFileName);
    public string SettingsFile => Path.Combine(DataDirectory, SettingsFileName);

    public static AppPaths Default()
        => new AppPaths(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu-beatsnap"));

    /// <summary>Creates the data directory and copies a legacy <c>userprofiles.txt</c> from <paramref name="legacyDirectory"/> if none exists yet.</summary>
    public void Prepare(string? legacyDirectory)
    {
        Directory.CreateDirectory(DataDirectory);
        try
        {
            if (legacyDirectory == null || File.Exists(PresetFile)) return;
            string legacy = Path.Combine(legacyDirectory, PresetFileName);
            if (File.Exists(legacy)) File.Copy(legacy, PresetFile);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* start with defaults */ }
    }
}
