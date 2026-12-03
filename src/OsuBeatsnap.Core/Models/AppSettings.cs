namespace OsuBeatsnap.Core.Models;

/// <summary>
/// Hotkey key codes. Values are Win32 virtual-key codes, identical to <c>System.Windows.Forms.Keys</c>
/// (so Core stays free of WinForms). Defaults: Create Map = X, Profiles 1..4 = A, S, D, F.
/// </summary>
public sealed class HotkeyBindings
{
    public const int Count = 5; // [0]=CreateMap, [1..4]=Profile1..4

    public int CreateMap { get; set; } = 0x58;  // X
    public int Profile1 { get; set; } = 0x41;   // A
    public int Profile2 { get; set; } = 0x53;   // S
    public int Profile3 { get; set; } = 0x44;   // D
    public int Profile4 { get; set; } = 0x46;   // F

    public int[] ToArray() => new[] { CreateMap, Profile1, Profile2, Profile3, Profile4 };

    public static HotkeyBindings FromArray(int[] keys)
    {
        var d = new HotkeyBindings();
        if (keys == null || keys.Length < Count) return d;
        d.CreateMap = keys[0]; d.Profile1 = keys[1]; d.Profile2 = keys[2]; d.Profile3 = keys[3]; d.Profile4 = keys[4];
        return d;
    }
}

/// <summary>Persistent user configuration (original: .NET <c>Properties.Settings</c>, §4.1).</summary>
public sealed class AppSettings
{
    public string SongsFolder { get; set; } = "";
    public bool NoSpinners { get; set; }
    public bool ChangePitch { get; set; }
    public bool HighQualityMp3s { get; set; }
    public bool HighARODMessageShown { get; set; }

    public bool HPLockedState { get; set; }
    public bool CSLockedState { get; set; }
    public bool ARLockedState { get; set; }
    public bool ODLockedState { get; set; }
    public bool BpmLockedState { get; set; }
    public decimal LockedHPSetting { get; set; } = 4m;
    public decimal LockedCSSetting { get; set; } = 4m;
    public decimal LockedARSetting { get; set; } = 9m;
    public decimal LockedODSetting { get; set; } = 8m;
    public decimal LockedBpmSetting { get; set; } = 200m;
    public decimal BpmRate { get; set; } = 1m;

    public HotkeyBindings Hotkeys { get; set; } = new HotkeyBindings();
}
