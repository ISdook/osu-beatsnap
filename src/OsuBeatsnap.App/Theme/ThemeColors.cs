using System.Drawing;

namespace OsuBeatsnap.App.Theme
{
    /// <summary>
    /// Colour palette inherited from FunOrange's osu-beatsnap (01_REPO_ANALYSIS.md §3.1: Colors.cs + MainForm.Designer.cs tokens).
    /// </summary>
    internal static class ThemeColors
    {
        // Surfaces
        public static readonly Color FormBg = Color.FromArgb(38, 35, 53);          // #262335 window, middle/bottom panels, read-only bg
        public static readonly Color ReadOnlyBg = FormBg;
        public static readonly Color TitleBar = Color.FromArgb(36, 27, 47);        // #241B2F title bar, banner frame, slider tracks, More! bar
        public static readonly Color ExtrasBg = Color.FromArgb(31, 29, 44);        // #1F1D2C More! drawer
        public static readonly Color TextBoxBg = Color.FromArgb(36, 24, 38);       // #241826 editable boxes at runtime
        public static readonly Color TextBoxBgDesigner = Color.FromArgb(23, 16, 25); // #171019 designer-time value
        public static readonly Color DisabledInputBg = Color.FromArgb(31, 29, 44);    // #1F1D2C empty value boxes (no map loaded)
        public static readonly Color Disabled = Color.FromArgb(136, 134, 144);     // #888690

        // Text
        public static readonly Color PaleBlue = Color.FromArgb(167, 154, 233);     // #A79AE9 primary labels
        public static readonly Color Muted = Color.FromArgb(90, 90, 134);          // #5A5A86 secondary text
        public static readonly Color TextBoxFg = Color.FromArgb(224, 224, 224);    // #E0E0E0
        public static readonly Color ReadOnlyFg = Color.Silver;                    // #C0C0C0
        public static readonly Color Easier = Color.FromArgb(114, 241, 184);       // #72F1B8 lower than baseline
        public static readonly Color AccentRed = Color.FromArgb(254, 68, 80);      // #FE4450 higher than baseline
        public static readonly Color OverTen = Color.Magenta;                      // #FF00FF AR/OD > 10
        public static readonly Color Salmon = Color.FromArgb(249, 126, 114);       // #F97E72 banner error text
        public static readonly Color ButtonFace = Color.FromArgb(240, 240, 240);   // SystemColors.ButtonFace

        // Slider thumbs
        public static readonly Color NippleIdle = Color.FromArgb(128, 128, 255);   // #8080FF
        public static readonly Color NippleActive = Color.FromArgb(240, 240, 255); // #F0F0FF (HP/CS/AR/OD)
        public static readonly Color NippleActiveBpm = Color.White;                // #FFFFFF (Rate slider)

        // Pill toggles
        public static readonly Color Pink = Color.FromArgb(255, 102, 170);         // #FF66AA
        public static readonly Color PinkHover = Color.FromArgb(255, 221, 238);    // #FFDDEE
        public static readonly Color PinkUncheckedHoverFill = Color.FromArgb(172, 192, 22, 123);

        // Lock highlight
        public static readonly Color LockHighlight = Color.FromArgb(32, 255, 255, 255);
        public static readonly Color LockPressed = Color.FromArgb(32, 0, 0, 0);

        // Buttons
        public static readonly Color PresetPurple = Color.MediumPurple;            // #9370DB
        public static readonly Color ResetBlue = Color.SteelBlue;                  // #4682B4
        public static readonly Color AccentPink2 = Color.FromArgb(197, 51, 131);   // #C53383 Create Map
        public static readonly Color Plum = Color.Plum;                            // #DDA0DD Create Map subtext
        public static readonly Color SpringGreen = Color.SpringGreen;              // #00FF7F (unused progress colour)
        public static readonly Color SongsFolderGold = Color.DarkGoldenrod;        // #B8860B
        public static readonly Color UpdateIdleBg = Color.FromArgb(0x4A, 0x3D, 0x7A);   // title bar "Update" button
        public static readonly Color UpdateIdleHover = Color.FromArgb(0x5E, 0x4E, 0x9C);
        public static readonly Color OpenMapPurple = Color.FromArgb(124, 77, 255);  // #7C4DFF Open .osz / .osu (lazer workflow)

        // Title bar buttons
        public static readonly Color CloseHover = Color.FromArgb(232, 17, 35);     // #E81123
        public static readonly Color CloseDown = Color.FromArgb(139, 10, 20);      // #8B0A14

        // Save flash animation
        public static readonly Color SaveFlashStart = Color.FromArgb(71, 115, 66); // #477342
        public static readonly Color SaveFlashEnd = Color.FromArgb(45, 42, 63);    // #2D2A3F

        // Banner
        public static readonly Color BannerDim = Color.FromArgb(100, 0, 0, 0);
        public static readonly Color BannerShadow = Color.FromArgb(128, 0, 0, 0);
        public static readonly Color BannerPill = Color.FromArgb(128, 0, 0, 0);
        public static readonly Color StarPill = Color.FromArgb(240, 0, 0, 0);

        // Star rating tiers (Colors.GetDifficultyColor)
        public static readonly Color StarEasy = Color.FromArgb(0x88, 0xB3, 0x00);
        public static readonly Color StarNormal = Color.FromArgb(0x66, 0xCC, 0xFF);
        public static readonly Color StarHard = Color.FromArgb(0xFF, 0xCC, 0x22);
        public static readonly Color StarInsane = Color.FromArgb(0xFF, 0x66, 0xAA);
        public static readonly Color StarExpert = Color.FromArgb(0xAA, 0x88, 0xFF);
        public static readonly Color StarExpertPlus = Color.FromArgb(0x17, 0x16, 0x1C);

        // Hotkey dialog
        public static readonly Color HotkeyTitle = Color.FromArgb(0x2B, 0x20, 0x38);  // #2B2038
        public static readonly Color HotkeyBody = Color.FromArgb(0x30, 0x2C, 0x43);   // #302C43
        public static readonly Color HotkeyBorder = Color.Black;                      // #000000
        public static readonly Color HotkeyKey = Color.FromArgb(0xF1, 0xFA, 0x8C);    // #F1FA8C
        public static readonly Color HotkeyConflict = Color.Red;                      // #FF0000

        /// <summary>Colour of the star number / mode icon for a given star rating.</summary>
        public static Color GetDifficultyColor(float stars)
        {
            if (stars < 2.0f) return StarEasy;
            if (stars < 2.7f) return StarNormal;
            if (stars < 4.0f) return StarHard;
            if (stars < 5.3f) return StarInsane;
            if (stars < 6.5f) return StarExpert;
            return StarExpertPlus;
        }

        public static Color Lerp(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }
}
