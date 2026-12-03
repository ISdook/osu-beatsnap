using System;
using System.Globalization;
using System.IO;
using System.Text;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Persistence;

/// <summary>
/// <c>userprofiles.txt</c>: 4 profiles x 17 lines, no headers (01_REPO_ANALYSIS.md §4.2). Numbers use the invariant culture. Any
/// problem on load (missing, truncated, unparsable) yields the four default profiles. Saves are atomic (temp file + replace).
/// </summary>
public sealed class FilePresetStore : IPresetStore
{
    private readonly string _path;

    public FilePresetStore(string path) => _path = path ?? throw new ArgumentNullException(nameof(path));

    public UserProfile[] Load()
    {
        try
        {
            if (!File.Exists(_path)) return UserProfile.CreateDefaults();
            string[] lines = File.ReadAllLines(_path, Encoding.UTF8);
            if (lines.Length < UserProfile.ProfileCount * UserProfile.FieldCount) return UserProfile.CreateDefaults();

            var result = new UserProfile[UserProfile.ProfileCount];
            for (int i = 0; i < result.Length; i++)
            {
                int o = i * UserProfile.FieldCount;
                string name = lines[o].Trim();
                result[i] = new UserProfile
                {
                    Name = name.Length == 0 ? "Profile " + (i + 1) : name,
                    HpIsLocked = ParseBool(lines[o + 1]),
                    CsIsLocked = ParseBool(lines[o + 2]),
                    ArIsLocked = ParseBool(lines[o + 3]),
                    OdIsLocked = ParseBool(lines[o + 4]),
                    LockedHP = ParseDecimal(lines[o + 5]),
                    LockedCS = ParseDecimal(lines[o + 6]),
                    LockedAR = ParseDecimal(lines[o + 7]),
                    LockedOD = ParseDecimal(lines[o + 8]),
                    ScaleAR = ParseBool(lines[o + 9]),
                    ScaleOD = ParseBool(lines[o + 10]),
                    ForceHardrockCirclesize = ParseBool(lines[o + 11]),
                    ChangePitch = ParseBool(lines[o + 12]),
                    NoSpinners = ParseBool(lines[o + 13]),
                    BpmIsLocked = ParseBool(lines[o + 14]),
                    LockedBpm = int.Parse(lines[o + 15].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture),
                    BpmMultiplier = ParseDecimal(lines[o + 16]),
                };
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException || ex is OverflowException)
        {
            return UserProfile.CreateDefaults();
        }
    }

    public void Save(UserProfile[] profiles)
    {
        if (profiles == null || profiles.Length != UserProfile.ProfileCount) throw new ArgumentException("exactly 4 profiles are required", nameof(profiles));
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        foreach (UserProfile p in profiles)
        {
            sb.AppendLine(p.Name.Replace("\r", " ").Replace("\n", " "));
            sb.AppendLine(Bool(p.HpIsLocked)).AppendLine(Bool(p.CsIsLocked)).AppendLine(Bool(p.ArIsLocked)).AppendLine(Bool(p.OdIsLocked));
            sb.AppendLine(p.LockedHP.ToString(inv)).AppendLine(p.LockedCS.ToString(inv)).AppendLine(p.LockedAR.ToString(inv)).AppendLine(p.LockedOD.ToString(inv));
            sb.AppendLine(Bool(p.ScaleAR)).AppendLine(Bool(p.ScaleOD)).AppendLine(Bool(p.ForceHardrockCirclesize));
            sb.AppendLine(Bool(p.ChangePitch)).AppendLine(Bool(p.NoSpinners)).AppendLine(Bool(p.BpmIsLocked));
            sb.AppendLine(p.LockedBpm.ToString(inv)).AppendLine(p.BpmMultiplier.ToString(inv));
        }
        AtomicFile.WriteAllText(_path, sb.ToString());
    }

    private static string Bool(bool v) => v ? "True" : "False";

    private static bool ParseBool(string s)
    {
        s = s.Trim();
        if (string.Equals(s, "True", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(s, "False", StringComparison.OrdinalIgnoreCase)) return false;
        throw new FormatException("not a boolean: " + s);
    }

    private static decimal ParseDecimal(string s) => decimal.Parse(s.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture);
}

internal static class AtomicFile
{
    /// <summary>Writes UTF-8 (no BOM) to a temp file next to <paramref name="path"/> and swaps it in.</summary>
    public static void WriteAllText(string path, string text)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
