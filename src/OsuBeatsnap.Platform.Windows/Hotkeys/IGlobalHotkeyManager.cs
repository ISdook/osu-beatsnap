using System;
using OsuBeatsnap.Core.Hotkeys;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Platform.Windows.Hotkeys
{
    public interface IGlobalHotkeyManager : IDisposable
    {
        /// <summary>Raised on the thread that created the manager (the UI thread), never from inside the hook callback.</summary>
        event Action<HotkeyAction>? HotkeyPressed;

        void SetBindings(HotkeyBindings bindings);

        /// <summary>Installs / removes the low-level keyboard hook. The hook is only wanted while osu! is on a map select screen.</summary>
        bool Enabled { get; set; }
    }
}
