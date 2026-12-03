using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Persistence;

/// <summary>
/// User settings as <c>key: value</c> lines (the original used .NET user.config). Unknown keys are ignored, bad values fall back
/// to the default for that key only, numbers use the invariant culture, and saves are atomic.
/// </summary>
public sealed class FileSettingsStore : ISettingsStore
{
    private readonly string _path;

    public FileSettingsStore(string path) => _path = path ?? throw new ArgumentNullException(nameof(path));

    public AppSettings Load()
    {
        var s = new AppSettings();
        Dictionary<string, string> v;
        try { v = Read(); }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return s; }

        s.SongsFolder = Str(v, "SongsFolder", s.SongsFolder);
        s.NoSpinners = Bool(v, "NoSpinners", s.NoSpinners);
        s.ChangePitch = Bool(v, "ChangePitch", s.ChangePitch);
        s.HighQualityMp3s = Bool(v, "HighQualityMp3s", s.HighQualityMp3s);
        s.HighARODMessageShown = Bool(v, "HighARODMessageShown", s.HighARODMessageShown);
        s.HPLockedState = Bool(v, "HPLockedState", s.HPLockedState);
        s.CSLockedState = Bool(v, "CSLockedState", s.CSLockedState);
        s.ARLockedState = Bool(v, "ARLockedState", s.ARLockedState);
        s.ODLockedState = Bool(v, "ODLockedState", s.ODLockedState);
        s.BpmLockedState = Bool(v, "BpmLockedState", s.BpmLockedState);
        s.LockedHPSetting = Dec(v, "LockedHPSetting", s.LockedHPSetting);
        s.LockedCSSetting = Dec(v, "LockedCSSetting", s.LockedCSSetting);
        s.LockedARSetting = Dec(v, "LockedARSetting", s.LockedARSetting);
        s.LockedODSetting = Dec(v, "LockedODSetting", s.LockedODSetting);
        s.LockedBpmSetting = Dec(v, "LockedBpmSetting", s.LockedBpmSetting);
        s.BpmRate = Dec(v, "BpmRate", s.BpmRate);
        var hk = s.Hotkeys;
        hk.CreateMap = Int(v, "HotkeyCreateMap", hk.CreateMap);
        hk.Profile1 = Int(v, "HotkeyProfile1", hk.Profile1);
        hk.Profile2 = Int(v, "HotkeyProfile2", hk.Profile2);
        hk.Profile3 = Int(v, "HotkeyProfile3", hk.Profile3);
        hk.Profile4 = Int(v, "HotkeyProfile4", hk.Profile4);
        return s;
    }

    public void Save(AppSettings s)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        void Line(string key, string value) => sb.Append(key).Append(": ").AppendLine(value.Replace("\r", "").Replace("\n", ""));
        Line("SongsFolder", s.SongsFolder);
        Line("NoSpinners", B(s.NoSpinners)); Line("ChangePitch", B(s.ChangePitch)); Line("HighQualityMp3s", B(s.HighQualityMp3s));
        Line("HighARODMessageShown", B(s.HighARODMessageShown));
        Line("HPLockedState", B(s.HPLockedState)); Line("CSLockedState", B(s.CSLockedState));
        Line("ARLockedState", B(s.ARLockedState)); Line("ODLockedState", B(s.ODLockedState)); Line("BpmLockedState", B(s.BpmLockedState));
        Line("LockedHPSetting", s.LockedHPSetting.ToString(inv)); Line("LockedCSSetting", s.LockedCSSetting.ToString(inv));
        Line("LockedARSetting", s.LockedARSetting.ToString(inv)); Line("LockedODSetting", s.LockedODSetting.ToString(inv));
        Line("LockedBpmSetting", s.LockedBpmSetting.ToString(inv)); Line("BpmRate", s.BpmRate.ToString(inv));
        Line("HotkeyCreateMap", s.Hotkeys.CreateMap.ToString(inv));
        Line("HotkeyProfile1", s.Hotkeys.Profile1.ToString(inv)); Line("HotkeyProfile2", s.Hotkeys.Profile2.ToString(inv));
        Line("HotkeyProfile3", s.Hotkeys.Profile3.ToString(inv)); Line("HotkeyProfile4", s.Hotkeys.Profile4.ToString(inv));
        AtomicFile.WriteAllText(_path, sb.ToString());
    }

    private Dictionary<string, string> Read()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(_path)) return map;
        foreach (string line in File.ReadAllLines(_path, Encoding.UTF8))
        {
            int i = line.IndexOf(':');
            if (i <= 0) continue;
            map[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
        }
        return map;
    }

    private static string B(bool v) => v ? "True" : "False";
    private static string Str(Dictionary<string, string> v, string key, string def) => v.TryGetValue(key, out var x) ? x : def;
    private static bool Bool(Dictionary<string, string> v, string key, bool def)
        => v.TryGetValue(key, out var x) && bool.TryParse(x, out var b) ? b : def;
    private static decimal Dec(Dictionary<string, string> v, string key, decimal def)
        => v.TryGetValue(key, out var x) && decimal.TryParse(x, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : def;
    private static int Int(Dictionary<string, string> v, string key, int def)
        => v.TryGetValue(key, out var x) && int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i > 0 && i < 256 ? i : def;
}
