using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>Standard 453x98 dialog to set / browse the osu! <c>Songs</c> folder (01_REPO_ANALYSIS.md §2.2).</summary>
    internal sealed class SongsFolderForm : Form
    {
        private readonly TextBox _path;

        public string SongsFolder => _path.Text.Trim();

        public SongsFolderForm(string currentFolder)
        {
            Text = "Songs Folder";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(453, 98);
            Font = SystemFonts.MessageBoxFont ?? Font;

            var label = new Label { Text = "Path to your osu! Songs folder:", Location = new Point(12, 10), AutoSize = true };
            _path = new TextBox { Location = new Point(12, 30), Size = new Size(350, 23), Text = currentFolder ?? "" };
            var browse = new Button { Text = "Browse...", Location = new Point(370, 29), Size = new Size(70, 25) };
            var ok = new Button { Text = "OK", Location = new Point(278, 63), Size = new Size(75, 25) };
            var cancel = new Button { Text = "Cancel", Location = new Point(365, 63), Size = new Size(75, 25), DialogResult = DialogResult.Cancel };

            browse.Click += (s, e) =>
            {
                string? picked = VistaFolderPicker.Pick(this, _path.Text, "Select your osu! Songs folder");
                if (!string.IsNullOrEmpty(picked)) _path.Text = picked;
            };
            ok.Click += (s, e) =>
            {
                string folder = _path.Text.Trim();
                if (folder.Length > 0 && !Directory.Exists(folder))
                {
                    MessageBox.Show(this, "That folder does not exist.", "Songs Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                DialogResult = DialogResult.OK;
            };

            AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { label, _path, browse, ok, cancel });
        }
    }
}
