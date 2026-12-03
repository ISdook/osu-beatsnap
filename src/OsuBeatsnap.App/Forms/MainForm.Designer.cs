#nullable enable
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using OsuBeatsnap.App.Controls;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>Panel with double buffering enabled (avoids flicker while the buttons animate).</summary>
    internal sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    partial class MainForm
    {
        // ---- panels --------------------------------------------------------------------------------------------
        private BufferedPanel titlePanel = null!;
        private BufferedPanel topPanel = null!;
        private BufferedPanel middle1Panel = null!;
        private BufferedPanel middlePanel = null!;
        private BufferedPanel extrasPanel = null!;
        private BufferedPanel bottomPanel = null!;

        // ---- title bar -----------------------------------------------------------------------------------------
        private Button minimizeButton = null!;
        private Button closeButton = null!;

        // ---- banner --------------------------------------------------------------------------------------------
        private SongDisplay songDisplay = null!;

        // ---- HP / CS / AR / OD ---------------------------------------------------------------------------------
        private AntiAliasedLabel hpLabel = null!, csLabel = null!, arLabel = null!, odLabel = null!;
        private TextBox hpDisplay = null!, csDisplay = null!, arDisplay = null!, odDisplay = null!;
        private OptionSlider hpSlider = null!, csSlider = null!, arSlider = null!, odSlider = null!;
        private ToggleIconButton hpLockCheck = null!, csLockCheck = null!, arLockCheck = null!, odLockCheck = null!;

        // ---- rate / BPM ----------------------------------------------------------------------------------------
        private AntiAliasedLabel bpmMultiplierLabel = null!, originalBpmLabel = null!, newBpmLabel = null!;
        private TextBox bpmMultiplierTextBox = null!;
        private OptionSlider bpmSlider = null!;
        private TextBox originalBpmTextBox = null!, originalBpmRangeTextBox = null!;
        private ScrollableTextBox newBpmTextBox = null!;
        private TextBox newBpmRangeTextBox = null!;
        private ToggleIconButton bpmLockCheck = null!;
        private OsuCheckBox hrCheck = null!, scaleArCheck = null!, scaleOdCheck = null!;

        // ---- presets -------------------------------------------------------------------------------------------
        private readonly OsuButton[] profileButtons = new OsuButton[4];
        private readonly Button[] saveButtons = new Button[4];
        private readonly Button[] renameButtons = new Button[4];
        private Button showExtrasButton = null!;
        private Button updateButton = null!;

        // ---- More! drawer --------------------------------------------------------------------------------------
        private OsuCheckBox changePitchCheck = null!, noSpinnersCheck = null!, highQualityMp3Check = null!, updatesCheck = null!;
        private Button editHotkeysButton = null!, deleteMp3sButton = null!, openMapDrawerButton = null!, openLogsButton = null!;

        // ---- bottom bar ----------------------------------------------------------------------------------------
        private OsuButton songsFolderButton = null!, openMapButton = null!, resetButton = null!, generateMapButton = null!;

        private Bitmap? _lockIcon;
        private Bitmap? _unlockIcon;

        private void InitializeComponent()
        {
            SuspendLayout();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            KeyPreview = true;
            BackColor = ThemeColors.FormBg;
            Font = ThemeFonts.Segoe(9.75f, FontStyle.Bold);
            ClientSize = new Size(FormWidth, 531);
            StartPosition = FormStartPosition.CenterScreen;
            Text = "osu!beatsnap";
            DoubleBuffered = true;

            _lockIcon = Assets.LoadBitmap("lock-solid.png");
            _unlockIcon = Assets.LoadBitmap("unlock-solid.png");

            // ---- panels --------------------------------------------------------------------------------------
            titlePanel = NewPanel(ThemeColors.TitleBar);
            topPanel = NewPanel(ThemeColors.TitleBar);
            middle1Panel = NewPanel(ThemeColors.FormBg);
            middlePanel = NewPanel(ThemeColors.FormBg);
            extrasPanel = NewPanel(ThemeColors.ExtrasBg);
            bottomPanel = NewPanel(ThemeColors.FormBg);
            extrasPanel.Visible = false;

            // ---- title bar (427x30) --------------------------------------------------------------------------
            closeButton = NewTitleButton("✕", 382);
            closeButton.FlatAppearance.MouseOverBackColor = ThemeColors.CloseHover;
            closeButton.FlatAppearance.MouseDownBackColor = ThemeColors.CloseDown;
            minimizeButton = NewTitleButton("\U0001F5D5", 337);
            minimizeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x3B, 0x30, 0x4B);
            minimizeButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(0x2C, 0x22, 0x3A);
            updateButton = new Button
            {
                Text = "Update",
                Bounds = new Rectangle(236, 4, 96, 22),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.UpdateIdleBg,
                ForeColor = Color.White,
                Font = ThemeFonts.Segoe(8.25f, FontStyle.Bold),
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            updateButton.FlatAppearance.BorderSize = 1;
            updateButton.FlatAppearance.BorderColor = ThemeColors.PaleBlue;
            updateButton.FlatAppearance.MouseOverBackColor = ThemeColors.UpdateIdleHover;
            updateButton.FlatAppearance.MouseDownBackColor = ThemeColors.UpdateIdleBg;
            titlePanel.Controls.Add(updateButton);
            titlePanel.Controls.Add(minimizeButton);
            titlePanel.Controls.Add(closeButton);

            // ---- banner (407x101 at (10,10) inside the 427x121 top panel) -------------------------------------
            songDisplay = new SongDisplay { Location = new Point(10, 10), Size = new Size(407, 101) };
            topPanel.Controls.Add(songDisplay);

            // ---- HP / CS / AR / OD rows (table origin = (10,3) inside Middle1Panel) ----------------------------
            hpLabel = NewStatLabel("HP", 0);
            csLabel = NewStatLabel("CS", 1);
            arLabel = NewStatLabel("AR", 2);
            odLabel = NewStatLabel("OD", 3);

            hpDisplay = NewValueBox(0);
            csDisplay = NewValueBox(1);
            arDisplay = NewValueBox(2);
            odDisplay = NewValueBox(3);

            hpSlider = NewStatSlider(0, max: 10m, width: 266, height: 22);
            csSlider = NewStatSlider(1, max: 10m, width: 266, height: 22);
            arSlider = NewStatSlider(2, max: 11m, width: 291, height: 22);
            odSlider = NewStatSlider(3, max: 11m, width: 291, height: 23);

            hpLockCheck = NewLock(0);
            csLockCheck = NewLock(1);
            arLockCheck = NewLock(2);
            odLockCheck = NewLock(3);

            middle1Panel.Controls.AddRange(new Control[]
            {
                hpLabel, csLabel, arLabel, odLabel,
                hpDisplay, csDisplay, arDisplay, odDisplay,
                hpSlider, csSlider, arSlider, odSlider,
                hpLockCheck, csLockCheck, arLockCheck, odLockCheck,
            });

            // ---- rate / BPM block ----------------------------------------------------------------------------
            bpmMultiplierLabel = NewBpmLabel("Rate", x: 47, y: 7);
            originalBpmLabel = NewBpmLabel("Old BPM", x: 18, y: 36);
            newBpmLabel = NewBpmLabel("New BPM", x: 15, y: 65);

            bpmMultiplierTextBox = new TextBox
            {
                Location = new Point(90, 5),
                AutoSize = false,
                Size = new Size(42, 20),
                BorderStyle = BorderStyle.None,
                TextAlign = HorizontalAlignment.Center,
                Font = ThemeFonts.Comfortaa(11f),
                BackColor = ThemeColors.TextBoxBg,
                ForeColor = ThemeColors.TextBoxFg,
                MaxLength = 6,
            };

            bpmSlider = new OptionSlider
            {
                Location = new Point(136, 2),
                Size = new Size(131, 23),
                MinValue = 0.5m,
                MaxValue = 2.0m,
                Increment = 0.01m,
                Value = 1.0m,
                Thickness = 4,
                BodyColor = ThemeColors.TitleBar,
                NippleDiameter = 15,
                NippleExpandedDiameter = 18,
                NippleStrokeWidth = 0,
                NippleIdleColor = ThemeColors.NippleIdle,
                NippleColor = ThemeColors.NippleActiveBpm,
                BackColor = ThemeColors.FormBg,
            };

            originalBpmTextBox = new TextBox
            {
                Location = new Point(89, 35),
                AutoSize = false,
                Size = new Size(42, 18),
                ReadOnly = true,
                TabStop = false,
                BorderStyle = BorderStyle.None,
                TextAlign = HorizontalAlignment.Center,
                Font = ThemeFonts.Comfortaa(10f),
                BackColor = ThemeColors.ReadOnlyBg,
                ForeColor = ThemeColors.TextBoxFg,
                Cursor = Cursors.Default,
            };

            originalBpmRangeTextBox = NewRangeBox(new Point(163, 35));
            newBpmRangeTextBox = NewRangeBox(new Point(163, 64));

            newBpmTextBox = new ScrollableTextBox
            {
                Location = new Point(89, 64),
                AutoSize = false,
                Size = new Size(42, 18),
                BorderStyle = BorderStyle.None,
                TextAlign = HorizontalAlignment.Center,
                Font = ThemeFonts.Comfortaa(10f),
                BackColor = ThemeColors.TextBoxBg,
                ForeColor = ThemeColors.TextBoxFg,
                MaxLength = 5,
            };

            bpmLockCheck = new ToggleIconButton
            {
                Location = new Point(136, 62),
                Size = new Size(21, 21),
                BackColor = ThemeColors.FormBg,
                CheckedImage = _lockIcon,
                UncheckedImage = _unlockIcon,
            };

            hrCheck = NewPillCheck("HR Circlesize", new Rectangle(285, 4, 132, 24), textOnRight: false);
            scaleArCheck = NewPillCheck("Scale AR", new Rectangle(315, 33, 102, 24), textOnRight: false);
            scaleOdCheck = NewPillCheck("Scale OD", new Rectangle(313, 61, 104, 25), textOnRight: false);

            middlePanel.Controls.AddRange(new Control[]
            {
                bpmMultiplierLabel, originalBpmLabel, newBpmLabel,
                bpmMultiplierTextBox, bpmSlider,
                originalBpmTextBox, originalBpmRangeTextBox,
                newBpmTextBox, bpmLockCheck, newBpmRangeTextBox,
                hrCheck, scaleArCheck, scaleOdCheck,
            });

            // ---- preset row ----------------------------------------------------------------------------------
            int[] profileX = { 10, 112, 214, 316 };
            int[] flatX = { 10, 112, 214, 315 }; // note: Save/Rename #4 sit 1px left of Profile 4 (original quirk)
            for (int i = 0; i < 4; i++)
            {
                profileButtons[i] = new OsuButton
                {
                    Location = new Point(profileX[i], 92),
                    Size = new Size(96, 24),
                    Color = ThemeColors.PresetPurple,
                    BrightnessRange = 0.01f,
                    TriangleCount = 30,
                    Font = ThemeFonts.Segoe(9f),
                    ForeColor = Color.White,
                    BackColor = ThemeColors.FormBg,
                    Text = "Profile " + (i + 1),
                };
                saveButtons[i] = NewFlatTextButton("Save", new Rectangle(flatX[i], 115, 96, 20), ThemeFonts.Segoe(8.25f), ThemeColors.Muted);
                renameButtons[i] = NewFlatTextButton("Rename", new Rectangle(flatX[i], 132, 96, 20), ThemeFonts.Segoe(8.25f), ThemeColors.Muted);
                // initial state is NOT_READY: the preset row is hidden until a beatmap is loaded
                profileButtons[i].Visible = saveButtons[i].Visible = renameButtons[i].Visible = false;
                middlePanel.Controls.Add(profileButtons[i]);
                middlePanel.Controls.Add(saveButtons[i]);
                middlePanel.Controls.Add(renameButtons[i]);
            }

            showExtrasButton = new Button
            {
                Text = "▶ More!",
                Location = new Point(0, 158),
                Size = new Size(FormWidth, 20),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.TitleBar,
                ForeColor = ThemeColors.PaleBlue,
                Font = ThemeFonts.Segoe(6.75f),
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            showExtrasButton.FlatAppearance.BorderSize = 0;
            showExtrasButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x2B, 0x20, 0x38);
            showExtrasButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(0x1E, 0x16, 0x28);
            middlePanel.Controls.Add(showExtrasButton);

            // ---- More! drawer (427x102) ----------------------------------------------------------------------
            changePitchCheck = NewPillCheck("Change pitch", new Rectangle(2, 9, 180, 24), textOnRight: true);
            noSpinnersCheck = NewPillCheck("No spinners", new Rectangle(2, 39, 180, 24), textOnRight: true);
            highQualityMp3Check = NewPillCheck("High quality mp3", new Rectangle(2, 69, 180, 24), textOnRight: true);
            updatesCheck = NewPillCheck("Check for updates", new Rectangle(251, 69, 160, 24), textOnRight: false);

            editHotkeysButton = NewDrawerButton("Edit Hotkeys", new Rectangle(328, 11, 89, 23));
            deleteMp3sButton = NewDrawerButton("Delete Unused MP3s", new Rectangle(280, 38, 137, 23));
            openMapDrawerButton = NewDrawerButton("Open Map File", new Rectangle(214, 11, 108, 23));
            openLogsButton = NewDrawerButton("Open Logs", new Rectangle(196, 38, 80, 23));

            extrasPanel.Controls.AddRange(new Control[]
            {
                changePitchCheck, noSpinnersCheck, highQualityMp3Check, updatesCheck,
                editHotkeysButton, deleteMp3sButton, openMapDrawerButton, openLogsButton,
            });
            foreach (var c in extrasPanel.Controls.OfType<OsuCheckBox>()) c.BackColor = ThemeColors.ExtrasBg;

            // ---- bottom bar ----------------------------------------------------------------------------------
            songsFolderButton = new OsuButton
            {
                Location = new Point(10, 3),
                Size = new Size(198, 28),
                Color = ThemeColors.SongsFolderGold,
                BrightnessRange = 0.01f,
                TriangleCount = 30,
                Font = ThemeFonts.Segoe(9f),
                ForeColor = Color.White,
                BackColor = ThemeColors.FormBg,
                Text = "Songs Folder",
            };
            openMapButton = new OsuButton
            {
                Location = new Point(214, 3),
                Size = new Size(203, 28),
                Color = ThemeColors.OpenMapPurple,
                BrightnessRange = 0.01f,
                TriangleCount = 30,
                Font = ThemeFonts.Segoe(9f),
                ForeColor = Color.White,
                BackColor = ThemeColors.FormBg,
                Text = "Open .osz / .osu",
            };
            resetButton = new OsuButton
            {
                Location = new Point(10, 4),
                Size = new Size(130, 61),
                Color = ThemeColors.ResetBlue,
                BrightnessRange = 0.01f,
                TriangleCount = 30,
                Font = ThemeFonts.Segoe(12f),
                ForeColor = Color.White,
                BackColor = ThemeColors.FormBg,
                Text = "Reset",
            };
            generateMapButton = new OsuButton
            {
                Location = new Point(146, 4),
                Size = new Size(271, 62),
                Color = ThemeColors.AccentPink2,
                BrightnessRange = 0.01f,
                TriangleCount = 30,
                Font = ThemeFonts.Segoe(12f),
                ForeColor = Color.White,
                BackColor = ThemeColors.FormBg,
                Text = "Create Map",
                Subtext = "Ctrl+Shift+X",
                SubtextColor = ThemeColors.Plum,
                TextYOffset = -3,
                ProgressColor = ThemeColors.SpringGreen,
            };
            bottomPanel.Controls.AddRange(new Control[] { songsFolderButton, openMapButton, resetButton, generateMapButton });

            // z-order: panels are positioned absolutely by RearrangeLayout()
            Controls.AddRange(new Control[] { titlePanel, topPanel, middle1Panel, middlePanel, extrasPanel, bottomPanel });

            ResumeLayout(false);
        }

        // ---- factories -------------------------------------------------------------------------------------------

        private static BufferedPanel NewPanel(Color back) => new BufferedPanel { BackColor = back };

        private Button NewTitleButton(string text, int x)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, 0),
                Size = new Size(45, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.TitleBar,
                ForeColor = ThemeColors.ButtonFace,
                Font = ThemeFonts.Segoe(9f, FontStyle.Regular, GraphicsUnit.Point, "Segoe UI Semilight"),
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Default,
            };
            b.FlatAppearance.BorderColor = ThemeColors.TitleBar;
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private AntiAliasedLabel NewStatLabel(string text, int row) => new AntiAliasedLabel
        {
            Text = text,
            Font = ThemeFonts.Comfortaa(10f),
            ForeColor = ThemeColors.PaleBlue,
            BackColor = ThemeColors.FormBg,
            Location = new Point(19, 3 + row * 28 + 9),
            Size = new Size(28, 20),
        };

        private TextBox NewValueBox(int row) => new TextBox
        {
            Location = new Point(51, 3 + row * 28 + (row == 3 ? 7 : 6)),
            AutoSize = false,
            Size = new Size(35, 19),
            ReadOnly = true,
            TabStop = false,
            BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center,
            Font = ThemeFonts.Comfortaa(11f),
            BackColor = ThemeColors.ReadOnlyBg,
            ForeColor = ThemeColors.TextBoxFg,
            Cursor = Cursors.Default,
        };

        private OptionSlider NewStatSlider(int row, decimal max, int width, int height) => new OptionSlider
        {
            Location = new Point(92, 3 + row * 28 + 3),
            Size = new Size(width, height),
            MinValue = 0m,
            MaxValue = max,
            Increment = 0.1m,
            Thickness = 4,
            BodyColor = ThemeColors.TitleBar,
            NippleDiameter = 15,
            NippleExpandedDiameter = 18,
            NippleStrokeWidth = 0,
            NippleIdleColor = ThemeColors.NippleIdle,
            NippleColor = ThemeColors.NippleActive,
            FillNipple = false,
            FillDraggingNipple = false,
            BackColor = ThemeColors.FormBg,
        };

        private ToggleIconButton NewLock(int row) => new ToggleIconButton
        {
            Location = new Point(10 + 379, 3 + row * 28 + 3),
            Size = new Size(20, 21),
            BackColor = ThemeColors.FormBg,
            CheckedImage = _lockIcon,
            UncheckedImage = _unlockIcon,
        };

        private AntiAliasedLabel NewBpmLabel(string text, int x, int y)
        {
            return new AntiAliasedLabel
            {
                Text = text,
                RightAligned = false,
                Font = ThemeFonts.Comfortaa(10f),
                ForeColor = ThemeColors.PaleBlue,
                BackColor = ThemeColors.FormBg,
                Location = new Point(x, y),
                // ends before the value boxes (x = 89/90): a wider label is painted over them and hides the number
                Size = new Size(Math.Max(10, BpmValueBoxX - 2 - x), 20),
            };
        }

        private const int BpmValueBoxX = 89;

        private TextBox NewRangeBox(Point location) => new TextBox
        {
            Location = location,
            AutoSize = false,
            Size = new Size(85, 18),
            ReadOnly = true,
            TabStop = false,
            BorderStyle = BorderStyle.None,
            Font = ThemeFonts.Comfortaa(9f),
            BackColor = ThemeColors.ReadOnlyBg,
            ForeColor = ThemeColors.Muted,
            Cursor = Cursors.Default,
        };

        private OsuCheckBox NewPillCheck(string text, Rectangle bounds, bool textOnRight) => new OsuCheckBox
        {
            Text = text,
            Bounds = bounds,
            TextOnRight = textOnRight,
            Font = ThemeFonts.Comfortaa(9f),
            ForeColor = ThemeColors.PaleBlue,
            BackColor = ThemeColors.FormBg,
        };

        private Button NewFlatTextButton(string text, Rectangle bounds, Font font, Color fore)
        {
            var b = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.FormBg,
                ForeColor = fore,
                Font = font,
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.Empty;
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(0x1E, 0x1B, 0x2B);
            return b;
        }

        private Button NewDrawerButton(string text, Rectangle bounds)
        {
            var b = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.ExtrasBg,
                ForeColor = ThemeColors.PaleBlue,
                Font = ThemeFonts.Segoe(9.75f),
                TextAlign = ContentAlignment.MiddleRight,
                UseVisualStyleBackColor = false,
                TabStop = false,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x28, 0x26, 0x3A);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(0x1A, 0x18, 0x28);
            return b;
        }
    }
}
