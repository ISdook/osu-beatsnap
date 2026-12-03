using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Import;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>Small dialog listing the difficulties of an opened .osz (double-click or OK picks one).</summary>
    internal sealed class DifficultyPickerForm : Form
    {
        private readonly ListBox _list;
        private readonly IReadOnlyList<ImportedDifficulty> _difficulties;

        public string? SelectedPath => _list.SelectedIndex >= 0 ? _difficulties[_list.SelectedIndex].OsuPath : null;

        public DifficultyPickerForm(IReadOnlyList<ImportedDifficulty> difficulties)
        {
            _difficulties = difficulties ?? throw new ArgumentNullException(nameof(difficulties));

            Text = "Choose a difficulty";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(380, 300);
            BackColor = ThemeColors.FormBg;
            ForeColor = ThemeColors.PaleBlue;
            Font = ThemeFonts.Segoe(9.75f);

            var first = difficulties.FirstOrDefault();
            var header = new Label
            {
                Text = first == null ? "" : first.Artist + " - " + first.Title,
                Location = new Point(12, 10),
                Size = new Size(356, 20),
                AutoEllipsis = true,
                ForeColor = Color.White,
            };

            _list = new ListBox
            {
                Location = new Point(12, 36),
                Size = new Size(356, 214),
                BackColor = ThemeColors.TextBoxBg,
                ForeColor = ThemeColors.TextBoxFg,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
            };
            foreach (var d in difficulties) _list.Items.Add(d.DisplayName);
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;

            var ok = new Button { Text = "Open", Location = new Point(212, 262), Size = new Size(75, 27), DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", Location = new Point(293, 262), Size = new Size(75, 27), DialogResult = DialogResult.Cancel };
            foreach (var b in new[] { ok, cancel })
            {
                b.FlatStyle = FlatStyle.Flat;
                b.BackColor = ThemeColors.TitleBar;
                b.ForeColor = ThemeColors.PaleBlue;
                b.UseVisualStyleBackColor = false;
            }

            _list.DoubleClick += (s, e) => { if (_list.SelectedIndex >= 0) { DialogResult = DialogResult.OK; Close(); } };

            AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { header, _list, ok, cancel });
        }
    }
}
