using System;
using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>
    /// Non-modal window shown while osu!beatsnap waits for osu!lazer's "Edit externally" of the map's set. It stays on top so it is
    /// visible next to the game, shows what to do and how long it has been waiting, and can be cancelled.
    /// </summary>
    internal sealed class LazerWaitForm : Form
    {
        private readonly Label _status;
        private readonly Timer _clock = new Timer { Interval = 500 };
        private readonly DateTime _started = DateTime.UtcNow;
        private string _statusText = "Waiting for osu!lazer...";

        public event Action? Cancelled;
        private bool _closingByCode;

        public LazerWaitForm(string mapName)
        {
            Text = "Add to osu!lazer";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(400, 236);
            BackColor = ThemeColors.FormBg;
            ForeColor = ThemeColors.TextBoxFg;
            Font = ThemeFonts.Segoe(9.75f);

            var title = new Label
            {
                Text = "Adding the new difficulty to " + mapName,
                Location = new Point(14, 12),
                Size = new Size(372, 22),
                AutoEllipsis = true,
                ForeColor = Color.White,
                Font = ThemeFonts.Segoe(10.5f, FontStyle.Bold),
            };
            var steps = new Label
            {
                Text = "Now in osu!lazer:\n\n" +
                       "  1.  open this map in the editor\n" +
                       "  2.  choose  File  →  Edit externally\n\n" +
                       "osu!beatsnap then adds the difficulty and tells you to click\n" +
                       "\"Finish editing and import changes\" in osu!lazer.",
                Location = new Point(14, 40),
                Size = new Size(372, 116),
                ForeColor = ThemeColors.PaleBlue,
            };
            _status = new Label
            {
                Location = new Point(14, 162),
                Size = new Size(372, 22),
                ForeColor = ThemeColors.Pink,
                Font = ThemeFonts.Segoe(9.75f, FontStyle.Bold),
            };
            var cancel = new Button
            {
                Text = "Cancel",
                Bounds = new Rectangle(296, 194, 90, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.TitleBar,
                ForeColor = ThemeColors.PaleBlue,
                UseVisualStyleBackColor = false,
            };
            cancel.FlatAppearance.BorderColor = ThemeColors.PaleBlue;
            cancel.Click += (s, e) => Close();

            Controls.AddRange(new Control[] { title, steps, _status, cancel });
            CancelButton = cancel;

            _clock.Tick += (s, e) => RefreshStatus();
            _clock.Start();
            RefreshStatus();
        }

        public void SetStatus(string text)
        {
            _statusText = text;
            RefreshStatus();
        }

        /// <summary>Closes the window without raising <see cref="Cancelled"/>.</summary>
        public void Finish()
        {
            _closingByCode = true;
            if (!IsDisposed) Close();
        }

        private void RefreshStatus()
        {
            TimeSpan waited = DateTime.UtcNow - _started;
            _status.Text = _statusText + "   " + ((int)waited.TotalMinutes) + ":" + waited.Seconds.ToString("00");
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _clock.Stop();
            _clock.Dispose();
            if (!_closingByCode) Cancelled?.Invoke();
            base.OnFormClosed(e);
        }
    }
}
