using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Forms
{
    internal enum LazerTargetChoice
    {
        Cancel,
        /// <summary>Wait until the user opens lazer's editor → File → Edit externally, then add the difficulty to that set.</summary>
        AddToSet,
        /// <summary>Import the new difficulty as its own beatmap set right away.</summary>
        SeparateSet,
    }

    /// <summary>Asks how a difficulty for an osu!lazer map should be delivered.</summary>
    internal sealed class LazerTargetForm : Form
    {
        public LazerTargetChoice Choice { get; private set; } = LazerTargetChoice.Cancel;

        public LazerTargetForm()
        {
            Text = "Create Map for osu!lazer";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(420, 238);
            BackColor = ThemeColors.FormBg;
            ForeColor = ThemeColors.TextBoxFg;
            Font = ThemeFonts.Segoe(9.75f);

            var title = new Label
            {
                Text = "Add the new difficulty to the same set?",
                Location = new Point(14, 12),
                Size = new Size(392, 22),
                ForeColor = Color.White,
                Font = ThemeFonts.Segoe(11f, FontStyle.Bold),
            };
            var body = new Label
            {
                Text = "osu!lazer only lets difficulties be added to a set through its editor:\n\n" +
                       "  1.  In osu!lazer, open this map in the editor\n" +
                       "  2.  Choose  File  →  Edit externally\n" +
                       "  3.  osu!beatsnap adds the difficulty automatically\n" +
                       "  4.  Click  \"Finish editing and import changes\"  in osu!lazer",
                Location = new Point(14, 42),
                Size = new Size(392, 130),
                ForeColor = ThemeColors.PaleBlue,
            };

            var add = MakeButton("Add to the set", new Rectangle(14, 190, 150, 32), ThemeColors.AccentPink2, Color.White);
            var separate = MakeButton("Separate set", new Rectangle(172, 190, 130, 32), ThemeColors.TitleBar, ThemeColors.PaleBlue);
            var cancel = MakeButton("Cancel", new Rectangle(310, 190, 96, 32), ThemeColors.TitleBar, ThemeColors.Disabled);
            add.Click += (s, e) => { Choice = LazerTargetChoice.AddToSet; DialogResult = DialogResult.OK; };
            separate.Click += (s, e) => { Choice = LazerTargetChoice.SeparateSet; DialogResult = DialogResult.OK; };
            cancel.DialogResult = DialogResult.Cancel;

            AcceptButton = add;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { title, body, add, separate, cancel });
        }

        private static Button MakeButton(string text, Rectangle bounds, Color back, Color fore)
        {
            var b = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Font = ThemeFonts.Segoe(9.75f, FontStyle.Bold),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderColor = ThemeColors.PaleBlue;
            return b;
        }
    }
}
