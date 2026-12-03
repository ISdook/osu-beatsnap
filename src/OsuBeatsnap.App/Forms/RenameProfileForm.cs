using System;
using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>
    /// Frameless 166x59 TopMost popup opened at the cursor to rename a preset (01_REPO_ANALYSIS.md §2.2).
    /// Enter / OK confirms, Esc cancels, and it closes (cancels) as soon as the mouse leaves its bounds.
    /// </summary>
    internal sealed class RenameProfileForm : Form
    {
        private readonly TextBox _input;
        private readonly Button _ok;

        public string InputString => _input.Text.Trim();

        public RenameProfileForm(int x, int y, string currentName)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = ThemeColors.HotkeyBody;
            ClientSize = new Size(166, 59);
            Location = new Point(x, y);

            _input = new TextBox
            {
                Location = new Point(8, 7),
                Size = new Size(150, 22),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = ThemeColors.TextBoxBg,
                ForeColor = ThemeColors.TextBoxFg,
                Font = ThemeFonts.Segoe(9.75f),
                MaxLength = 32,
                Text = currentName ?? "",
            };

            _ok = new Button
            {
                Text = "OK",
                Location = new Point(8, 34),
                Size = new Size(150, 19),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.HotkeyTitle,
                ForeColor = ThemeColors.PaleBlue,
                Font = ThemeFonts.Segoe(8.25f),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
            };
            _ok.FlatAppearance.BorderSize = 0;
            _ok.Click += (s, e) => Confirm();

            Controls.Add(_input);
            Controls.Add(_ok);

            Shown += (s, e) => { _input.Focus(); _input.SelectAll(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Confirm(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
            };
            MouseLeave += (s, e) => CloseIfMouseOutside();
            _input.MouseLeave += (s, e) => CloseIfMouseOutside();
            _ok.MouseLeave += (s, e) => CloseIfMouseOutside();
        }

        private void Confirm()
        {
            if (string.IsNullOrWhiteSpace(_input.Text)) { DialogResult = DialogResult.Cancel; return; }
            DialogResult = DialogResult.OK;
        }

        private void CloseIfMouseOutside()
        {
            // Moving between the form and its children raises MouseLeave on the form; only dismiss for a real exit.
            if (!Bounds.Contains(Cursor.Position))
                DialogResult = DialogResult.Cancel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(ThemeColors.HotkeyBorder))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
