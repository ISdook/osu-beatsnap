namespace OsuBeatsnap.Core.Models;

/// <summary>
/// One of the four preset slots. Serialised as exactly <see cref="FieldCount"/> lines in <c>userprofiles.txt</c>
/// (see 01_REPO_ANALYSIS.md §4.2).
/// </summary>
public sealed class UserProfile
{
    public const int FieldCount = 17;
    public const int ProfileCount = 4;

    public string Name { get; set; } = "Profile 1";
    public bool HpIsLocked { get; set; }
    public bool CsIsLocked { get; set; }
    public bool ArIsLocked { get; set; }
    public bool OdIsLocked { get; set; }
    public decimal LockedHP { get; set; }
    public decimal LockedCS { get; set; }
    public decimal LockedAR { get; set; }
    public decimal LockedOD { get; set; }
    public bool ScaleAR { get; set; } = true;
    public bool ScaleOD { get; set; } = true;
    public bool ForceHardrockCirclesize { get; set; }
    public bool ChangePitch { get; set; }
    public bool NoSpinners { get; set; }
    public bool BpmIsLocked { get; set; }
    public int LockedBpm { get; set; } = 200;
    public decimal BpmMultiplier { get; set; } = 1.0m;

    public static UserProfile CreateDefault(int index) => new UserProfile { Name = "Profile " + (index + 1) };

    public static UserProfile[] CreateDefaults()
    {
        var profiles = new UserProfile[ProfileCount];
        for (int i = 0; i < profiles.Length; i++)
            profiles[i] = CreateDefault(i);
        return profiles;
    }

    public UserProfile Clone() => (UserProfile)MemberwiseClone();
}
