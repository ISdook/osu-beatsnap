using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>
    /// Standard light-themed resizable 569x319 dialog (min 350x160) listing generated MP3s that no remaining
    /// generated beatmap uses, with creation date, size and total reclaimable bytes (01_REPO_ANALYSIS.md §2.2).
    /// </summary>
    internal sealed class DeleteMp3sForm : Form
    {
        private readonly ListView _list;
        private readonly Label _summary;
        private readonly Button _delete;
        private readonly IReadOnlyList<UnusedMp3Entry> _entries;

        /// <summary>Full paths of the checked entries (valid after OK).</summary>
        public IReadOnlyList<string> FilesToDelete =>
            _list.CheckedItems.Cast<ListViewItem>().Select(i => ((UnusedMp3Entry)i.Tag!).FullPath).ToList();

        public DeleteMp3sForm(IReadOnlyList<UnusedMp3Entry> entries)
        {
            _entries = entries;
            Text = "Delete Unused MP3s";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(569, 319);
            MinimumSize = new Size(350, 160);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = true;
            Font = SystemFonts.MessageBoxFont ?? Font;

            var info = new Label
            {
                Text = "These generated mp3 files are no longer used by any generated beatmap:",
                Location = new Point(12, 10),
                AutoSize = true,
            };

            _list = new ListView
            {
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false,
                Location = new Point(12, 32),
                Size = new Size(545, 233),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            };
            _list.Columns.Add("File", 300);
            _list.Columns.Add("Date created", 130);
            _list.Columns.Add("Size", 90, HorizontalAlignment.Right);

            foreach (var entry in entries)
            {
                var item = new ListViewItem(entry.FullPath) { Checked = true, Tag = entry };
                item.SubItems.Add(entry.CreatedLocal.ToString("g", CultureInfo.CurrentCulture));
                item.SubItems.Add(FormatSize(entry.SizeBytes));
                _list.Items.Add(item);
            }
            _list.ItemChecked += (s, e) => UpdateSummary();

            _summary = new Label
            {
                Location = new Point(12, 276),
                AutoSize = false,
                Size = new Size(300, 32),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
            };

            _delete = new Button
            {
                Text = "Delete",
                Size = new Size(85, 27),
                Location = new Point(381, 280),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                DialogResult = DialogResult.OK,
            };
            var cancel = new Button
            {
                Text = "Cancel",
                Size = new Size(85, 27),
                Location = new Point(472, 280),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                DialogResult = DialogResult.Cancel,
            };

            AcceptButton = _delete;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { info, _list, _summary, _delete, cancel });
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            long bytes = _list.CheckedItems.Cast<ListViewItem>().Sum(i => ((UnusedMp3Entry)i.Tag!).SizeBytes);
            int count = _list.CheckedItems.Count;
            _summary.Text = count + " file(s) selected - " + FormatSize(bytes) + " will be freed";
            _delete.Enabled = count > 0;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.00", CultureInfo.InvariantCulture) + " MB";
            return (mb / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }
    }
}
