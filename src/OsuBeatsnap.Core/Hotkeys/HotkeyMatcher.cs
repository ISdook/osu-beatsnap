using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Hotkeys;

public enum HotkeyActionKind { CreateMap, LoadProfileAndCreateMap }

public readonly record struct HotkeyAction(HotkeyActionKind Kind, int ProfileIndex);

/// <summary>
/// Pure hotkey decoding: <c>Ctrl+Shift+{Create Map key}</c> creates the map, <c>Alt+Shift+{Profile key}</c> loads that profile and
/// creates the map. The modifier state is passed in explicitly (read from GetAsyncKeyState), never OR-ed into the key code: the
/// original ORed CapsLock (0x14) into the key and stopped matching whenever CapsLock was on. It also compared against a hardcoded
/// X instead of the configured Create Map key.
/// </summary>
public static class HotkeyMatcher
{
    public static HotkeyAction? Match(int virtualKey, bool ctrl, bool shift, bool alt, HotkeyBindings bindings)
    {
        if (!shift) return null;
        if (ctrl && !alt && virtualKey == bindings.CreateMap)
            return new HotkeyAction(HotkeyActionKind.CreateMap, -1);
        if (alt && !ctrl)
        {
            int[] keys = bindings.ToArray();
            for (int i = 1; i < keys.Length; i++)
                if (virtualKey == keys[i]) return new HotkeyAction(HotkeyActionKind.LoadProfileAndCreateMap, i - 1);
        }
        return null;
    }
}
