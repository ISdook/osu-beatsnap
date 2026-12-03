using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>
    /// Frameless dark 321x217 modal that rebinds Create Map (Ctrl+Shift+key) and Profile 1-4 (Alt+Shift+key).
    /// 45 keys are accepted (A-Z, 0-9, F1-F9); two profiles cannot share a key - the clashing keys flash red
    /// and the assignment is refused (01_REPO_ANALYSIS.md §2.2, §3.1).
    /// </summary>
    internal sealed class HotkeyForm : Form
    {
        private static readonly Dictionary<Keys, string> OemKeyNames = new Dictionary<Keys, string>
        {
            [Keys.OemMinus] = "-",
            [Keys.Oemplus] = "=",
            [Keys.OemOpenBrackets] = "[",
            [Keys.OemCloseBrackets] = "]",
            [Keys.OemPipe] = @"\",
            [Keys.OemSemicolon] = ";",
            [Keys.OemQuotes] = "'",
            [Keys.Oemtilde] = "`",
            [Keys.Oemcomma] = ",",
            [Keys.OemPeriod] = ".",
            [Keys.OemQuestion] = "/",
        };

        private static readonly int[] AcceptedKeys = BuildAcceptedKeys();

        private readonly int[] _keys;
        private readonly Label[] _keyBoxes = new Label[HotkeyRows];
        private readonly Color[] _keyColors = new Color[HotkeyRows];
        private readonly Timer _flashTimer = new Timer { Interval = 700 };
        private readonly Label _hint;
        private int _listening = -1;
        private bool _drag;
        private Point _dragStart;

        private const int HotkeyRows = 5;

        public int[] SelectedKeys => (int[])_keys.Clone();

        public HotkeyForm(int[] currentKeys)
        {
            _keys = new int[HotkeyRows];
            var defaults = new Core.Models.HotkeyBindings().ToArray();
            for (int i = 0; i < HotkeyRows; i++)
                _keys[i] = currentKeys != null && i < currentKeys.Length ? currentKeys[i] : defaults[i];

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = ThemeColors.HotkeyBody;
            ClientSize = new Size(321, 217);

            // ---- title bar ----------------------------------------------------------------------------------
            var title = new Panel { Bounds = new Rectangle(1, 1, 319, 30), BackColor = ThemeColors.HotkeyTitle };
            var titleLabel = new Label
            {
                Text = "Edit Hotkeys",
                ForeColor = Color.White,
                Font = ThemeFonts.Segoe(9.75f),
                AutoSize = true,
                Location = new Point(10, 7),
                BackColor = Color.Transparent,
            };
            var close = new Button
            {
                Text = "✕",
                Bounds = new Rectangle(274, 0, 45, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.HotkeyTitle,
                ForeColor = ThemeColors.ButtonFace,
                Font = ThemeFonts.Segoe(9f, FontStyle.Regular, GraphicsUnit.Point, "Segoe UI Semilight"),
                UseVisualStyleBackColor = false,
                TabStop = false,
            };
            close.FlatAppearance.BorderSize = 0;
            close.FlatAppearance.MouseOverBackColor = ThemeColors.CloseHover;
            close.FlatAppearance.MouseDownBackColor = ThemeColors.CloseDown;
            close.Click += (s, e) => DialogResult = DialogResult.OK;
            title.Controls.Add(titleLabel);
            title.Controls.Add(close);
            title.MouseDown += (s, e) => { _drag = true; _dragStart = Cursor.Position; };
            title.MouseMove += (s, e) =>
            {
                if (!_drag) return;
                var now = Cursor.Position;
                Location = new Point(Left + now.X - _dragStart.X, Top + now.Y - _dragStart.Y);
                _dragStart = now;
            };
            title.MouseUp += (s, e) => _drag = false;
            titleLabel.MouseDown += (s, e) => { _drag = true; _dragStart = Cursor.Position; };
            titleLabel.MouseMove += (s, e) =>
            {
                if (!_drag) return;
                var now = Cursor.Position;
                Location = new Point(Left + now.X - _dragStart.X, Top + now.Y - _dragStart.Y);
                _dragStart = now;
            };
            titleLabel.MouseUp += (s, e) => _drag = false;
            Controls.Add(title);

            // ---- rows ---------------------------------------------------------------------------------------
            string[] names = { "Create Map", "Profile 1", "Profile 2", "Profile 3", "Profile 4" };
            for (int i = 0; i < HotkeyRows; i++)
            {
                int y = 40 + i * 28;
                var name = new Label
                {
                    Text = names[i],
                    ForeColor = ThemeColors.PaleBlue,
                    Font = ThemeFonts.Comfortaa(9f),
                    AutoSize = false,
                    Bounds = new Rectangle(16, y, 110, 22),
                    TextAlign = ContentAlignment.MiddleLeft,
                };
                var mods = new Label
                {
                    Text = i == 0 ? "Ctrl + Shift +" : "Alt + Shift +",
                    ForeColor = ThemeColors.Muted,
                    Font = ThemeFonts.Comfortaa(9f),
                    AutoSize = false,
                    Bounds = new Rectangle(130, y, 110, 22),
                    TextAlign = ContentAlignment.MiddleRight,
                };
                int index = i;
                var box = new Label
                {
                    Bounds = new Rectangle(248, y, 56, 22),
                    BackColor = ThemeColors.TextBoxBg,
                    ForeColor = ThemeColors.HotkeyKey,
                    Font = ThemeFonts.Comfortaa(10f),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Cursor = Cursors.Hand,
                };
                box.Click += (s, e) => BeginListening(index);
                _keyBoxes[i] = box;
                _keyColors[i] = ThemeColors.HotkeyKey;
                Controls.Add(name);
                Controls.Add(mods);
                Controls.Add(box);
            }

            _hint = new Label
            {
                Text = "Click a key, then press the new one",
                ForeColor = ThemeColors.Muted,
                Font = ThemeFonts.Segoe(8.25f),
                AutoSize = false,
                Bounds = new Rectangle(16, 175, 289, 14),
                TextAlign = ContentAlignment.MiddleCenter,
            };
            Controls.Add(_hint);

            var ok = MakeButton("OK", new Rectangle(66, 192, 90, 20));
            ok.Click += (s, e) => DialogResult = DialogResult.OK;
            var cancel = MakeButton("Cancel", new Rectangle(166, 192, 90, 20));
            cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            Controls.Add(ok);
            Controls.Add(cancel);

            _flashTimer.Tick += (s, e) =>
            {
                _flashTimer.Stop();
                for (int i = 0; i < HotkeyRows; i++) _keyColors[i] = ThemeColors.HotkeyKey;
                RefreshBoxes();
            };

            RefreshBoxes();
        }

        private static Button MakeButton(string text, Rectangle bounds)
        {
            var b = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeColors.HotkeyTitle,
                ForeColor = ThemeColors.PaleBlue,
                Font = ThemeFonts.Segoe(8.25f),
                UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand,
                TabStop = false,
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private void BeginListening(int index)
        {
            _listening = index;
            _hint.Text = "Press a key (Esc to cancel)";
            RefreshBoxes();
        }

        private void RefreshBoxes()
        {
            for (int i = 0; i < HotkeyRows; i++)
            {
                _keyBoxes[i].Text = i == _listening ? "..." : KeyName(_keys[i]);
                _keyBoxes[i].ForeColor = _keyColors[i];
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_listening >= 0)
            {
                Keys key = keyData & Keys.KeyCode;
                if (key == Keys.Escape)
                {
                    _listening = -1;
                    _hint.Text = "Click a key, then press the new one";
                    RefreshBoxes();
                    return true;
                }
                if (Array.IndexOf(AcceptedKeys, (int)key) >= 0)
                {
                    TryAssign(_listening, (int)key);
                    return true;
                }
                return true; // swallow unsupported keys while listening
            }
            if ((keyData & Keys.KeyCode) == Keys.Escape)
            {
                DialogResult = DialogResult.OK;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void TryAssign(int row, int key)
        {
            // Profiles share the Alt+Shift modifier set, so two of them on one key would be ambiguous.
            if (row >= 1)
            {
                for (int i = 1; i < HotkeyRows; i++)
                {
                    if (i != row && _keys[i] == key)
                    {
                        _keyColors[row] = ThemeColors.HotkeyConflict;
                        _keyColors[i] = ThemeColors.HotkeyConflict;
                        _listening = -1;
                        _hint.Text = "That key is already used by another profile";
                        RefreshBoxes();
                        _keyBoxes[row].Text = KeyName(key);
                        _flashTimer.Stop();
                        _flashTimer.Start();
                        // refused: the previous binding stays; the box text reverts when the flash ends
                        return;
                    }
                }
            }
            _keys[row] = key;
            _listening = -1;
            _hint.Text = "Click a key, then press the new one";
            RefreshBoxes();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(ThemeColors.HotkeyBorder))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _flashTimer.Dispose();
            base.Dispose(disposing);
        }

        // ---- key helpers --------------------------------------------------------------------------------------

        private static int[] BuildAcceptedKeys()
        {
            var list = new List<int>();
            for (int k = (int)Keys.A; k <= (int)Keys.Z; k++) list.Add(k);        // 26
            for (int k = (int)Keys.D0; k <= (int)Keys.D9; k++) list.Add(k);      // 10
            foreach (Keys oem in OemKeyNames.Keys) list.Add((int)oem);           // 11 (original 47 keys)
            for (int k = (int)Keys.F1; k <= (int)Keys.F9; k++) list.Add(k);      // +9 function keys
            return list.ToArray();
        }

        public static int AcceptedKeyCount => AcceptedKeys.Length;

        /// <summary>Human readable key name ("X", "5", "[", "F2").</summary>
        public static string KeyName(int virtualKey)
        {
            var key = (Keys)virtualKey;
            if (key >= Keys.D0 && key <= Keys.D9) return ((int)key - (int)Keys.D0).ToString();
            if (OemKeyNames.TryGetValue(key, out string? oem)) return oem;
            return key.ToString();
        }
    }
}
