using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using OsuBeatsnap.App.Controls;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.App.Forms
{
    /// <summary>
    /// Frameless 427px main window. A pure view: it renders <see cref="EditorSnapshot"/>s via <see cref="Render"/> and
    /// raises user-intent events; <c>MainForm.Wiring.cs</c> (phase 4) connects it to the editor controller.
    /// Layout / colour rules: 01_REPO_ANALYSIS.md §3.3 - §3.4.
    /// </summary>
    internal sealed partial class MainForm : Form
    {
        public const int FormWidth = 427;

        // Layout state heights (§3.3).
        private const int TitleHeight = 30;
        private const int TopHeight = 121;
        private const int Middle1Height = 121;
        private const int MiddleReadyHeight = 178;
        private const int MiddleNotReadyHeight = 110;
        private const int ExtrasHeight = 102;
        private const int BottomReadyHeight = 78;
        private const int BottomNotReadyHeight = 111;

        private EditorSnapshot _snapshot = new EditorSnapshot();
        private bool _extrasExpanded;
        private bool _ready;
        private string _titleText = "osu!beatsnap";
        private Icon? _titleIcon;

        // dragging
        private bool _drag;
        private int _mouseX, _mouseY;

        // banner cover management (no file locks: images are copied into memory)
        private Bitmap? _cover;
        private string? _coverPath;
        private bool _coverIsPlaceholder;
        private static Bitmap? _noBackground;

        // Save flash animation (§3.4 E)
        private readonly decimal[] _saveHighlight = new decimal[4];
        private readonly Timer _formAnimationTimer = new Timer { Interval = 16 };

        // text boxes the user may be editing: remember what we last wrote so async updates do not clobber typing
        private readonly Dictionary<TextBox, string> _lastRendered = new Dictionary<TextBox, string>();

        // ---- events raised towards the presenter -----------------------------------------------------------------
        public event Action<decimal>? HpChanged;
        public event Action<decimal>? CsChanged;
        public event Action<decimal>? ArChanged;
        public event Action<decimal>? OdChanged;
        public event Action<decimal>? RateChanged;
        public event Action<int>? NewBpmChanged;
        public event Action<bool>? HpLockToggled;
        public event Action<bool>? CsLockToggled;
        public event Action<bool>? ArLockToggled;
        public event Action<bool>? OdLockToggled;
        public event Action<bool>? BpmLockToggled;
        public event Action<bool>? HrToggled;
        public event Action<bool>? ScaleArToggled;
        public event Action<bool>? ScaleOdToggled;
        public event Action<bool>? ChangePitchToggled;
        public event Action<bool>? NoSpinnersToggled;
        public event Action<bool>? HighQualityMp3Toggled;
        public event Action<bool>? CheckForUpdatesToggled;
        public event Action? ResetClicked;
        public event Action? GenerateClicked;
        public event Action<int>? LoadProfileClicked;
        public event Action<int>? SaveProfileClicked;
        public event Action<int, string>? RenameProfileRequested;
        public event Action<int[]>? HotkeysChanged;
        public event Action<string>? SongsFolderChanged;
        public event Action? DeleteUnusedMp3sClicked;
        /// <summary>The user picked (button / drag &amp; drop / command line) a .osz or .osu file to open.</summary>
        public event Action<string>? OpenMapFileRequested;
        /// <summary>The small "Update" button in the title bar was clicked.</summary>
        public event Action? UpdateClicked;
        /// <summary>"Open Logs" in the More! drawer.</summary>
        public event Action? OpenLogsClicked;

        public MainForm()
        {
            ThemeFonts.Initialize();
            InitializeComponent();
            _titleIcon = Assets.TryLoadIcon(16);
            Icon? appIcon = WindowIcons.FromExe() ?? Assets.TryLoadIcon(32);
            if (appIcon != null) Icon = appIcon;
            WireViewEvents();
            songDisplay.SetHint(DefaultHintTitle, DefaultHintText);
            _formAnimationTimer.Tick += FormAnimationTimer_Tick;
            RearrangeLayout();
            Render(_snapshot);
        }

        // =============================================================================================================
        // window chrome
        // =============================================================================================================

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);           // WinForms sends its own (default) icon here...
            WindowIcons.Apply(Handle);         // ...so the exe's icon is set afterwards: taskbar, Alt+Tab, title
        }

                protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x00020000; // WS_MINIMIZEBOX: lets the taskbar minimise / restore a borderless window
                return cp;
            }
        }

        /// <summary>Title shown in the custom title bar (e.g. "osu!beatsnap 1.8.0").</summary>
        public string TitleText
        {
            get => _titleText;
            set { _titleText = value; Text = value; titlePanel?.Invalidate(); }
        }

        public bool ExtrasExpanded => _extrasExpanded;

        public void SetExtrasExpanded(bool expanded)
        {
            _extrasExpanded = expanded;
            showExtrasButton.Text = expanded ? "▼ Less" : "▶ More!";
            RearrangeLayout();
        }

        /// <summary>Applies the four fixed layouts of §3.3 (493 / 595 collapsed+expanded NOT_READY, 531 / 633 READY).</summary>
        private void RearrangeLayout()
        {
            bool ready = _ready;
            int middleHeight = ready ? MiddleReadyHeight : MiddleNotReadyHeight;
            int bottomHeight = ready ? BottomReadyHeight : BottomNotReadyHeight;
            int total = ready ? (_extrasExpanded ? 633 : 531) : (_extrasExpanded ? 595 : 493);

            titlePanel.SetBounds(0, 0, FormWidth, TitleHeight);
            topPanel.SetBounds(0, TitleHeight, FormWidth, TopHeight);
            middle1Panel.SetBounds(0, TitleHeight + TopHeight, FormWidth, Middle1Height);
            int middleY = TitleHeight + TopHeight + Middle1Height; // 272
            middlePanel.SetBounds(0, middleY, FormWidth, middleHeight);
            showExtrasButton.Location = new Point(0, middleHeight - 20);

            int y = middleY + middleHeight;
            extrasPanel.Visible = _extrasExpanded;
            if (_extrasExpanded)
            {
                extrasPanel.SetBounds(0, y, FormWidth, ExtrasHeight);
            }

            bottomPanel.SetBounds(0, total - bottomHeight, FormWidth, bottomHeight);
            int buttonY = ready ? 4 : 37;
            resetButton.Location = new Point(10, buttonY);
            generateMapButton.Location = new Point(146, buttonY);
            SetVisible(songsFolderButton, !ready);
            SetVisible(openMapButton, !ready);

            ClientSize = new Size(FormWidth, total);
        }

        private void WireViewEvents()
        {
            // --- window chrome
            titlePanel.Paint += titlePanel_Paint;
            titlePanel.MouseDown += titlePanel_MouseDown;
            titlePanel.MouseMove += titlePanel_MouseMove;
            titlePanel.MouseUp += (s, e) => _drag = false;
            closeButton.Click += (s, e) => Close();
            minimizeButton.Click += (s, e) => WindowState = FormWindowState.Minimized;
            updateButton.Click += (s, e) => UpdateClicked?.Invoke();

            // clicking anywhere that is not an input removes focus from text boxes
            MouseDown += (s, e) => ActiveControl = null;
            // no text box starts focused (matches the reference); deferred because WinForms assigns initial focus after Shown
            Shown += (s, e) => { ActiveControl = null; BeginInvoke(new Action(() => ActiveControl = null)); };
            foreach (var p in new Control[] { topPanel, middle1Panel, middlePanel, extrasPanel, bottomPanel })
                p.MouseDown += (s, e) => ActiveControl = null;

            // --- sliders
            hpSlider.Scroll += (s, e) => HpChanged?.Invoke(hpSlider.Value);
            csSlider.Scroll += (s, e) => CsChanged?.Invoke(csSlider.Value);
            arSlider.Scroll += (s, e) => ArChanged?.Invoke(arSlider.Value);
            odSlider.Scroll += (s, e) => OdChanged?.Invoke(odSlider.Value);
            bpmSlider.Scroll += (s, e) => RateChanged?.Invoke(bpmSlider.Value);

            // --- locks / pills
            hpLockCheck.Toggled += (s, e) => HpLockToggled?.Invoke(hpLockCheck.Checked);
            csLockCheck.Toggled += (s, e) => CsLockToggled?.Invoke(csLockCheck.Checked);
            arLockCheck.Toggled += (s, e) => ArLockToggled?.Invoke(arLockCheck.Checked);
            odLockCheck.Toggled += (s, e) => OdLockToggled?.Invoke(odLockCheck.Checked);
            bpmLockCheck.Toggled += (s, e) => BpmLockToggled?.Invoke(bpmLockCheck.Checked);
            hrCheck.Toggled += (s, e) => HrToggled?.Invoke(hrCheck.Checked);
            scaleArCheck.Toggled += (s, e) => ScaleArToggled?.Invoke(scaleArCheck.Checked);
            scaleOdCheck.Toggled += (s, e) => ScaleOdToggled?.Invoke(scaleOdCheck.Checked);
            changePitchCheck.Toggled += (s, e) => ChangePitchToggled?.Invoke(changePitchCheck.Checked);
            noSpinnersCheck.Toggled += (s, e) => NoSpinnersToggled?.Invoke(noSpinnersCheck.Checked);
            highQualityMp3Check.Toggled += (s, e) => HighQualityMp3Toggled?.Invoke(highQualityMp3Check.Checked);
            updatesCheck.Toggled += (s, e) => CheckForUpdatesToggled?.Invoke(updatesCheck.Checked);

            // --- read-only displays: Enter unfocuses, focus is never kept
            foreach (var tb in new TextBox[] { hpDisplay, csDisplay, arDisplay, odDisplay, originalBpmTextBox, originalBpmRangeTextBox, newBpmRangeTextBox })
            {
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ActiveControl = null; e.SuppressKeyPress = true; } };
                tb.GotFocus += (s, e) => ActiveControl = null;
            }

            // --- rate box
            bpmMultiplierTextBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitRateText(); }
            };
            bpmMultiplierTextBox.Leave += (s, e) => CommitRateText();

            // --- new BPM box (Enter / Leave / wheel-induced Leave commit; Space toggles the BPM lock)
            newBpmTextBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitBpmText(); }
            };
            newBpmTextBox.Leave += (s, e) => CommitBpmText();
            newBpmTextBox.SpacePressed += (s, e) =>
            {
                if (!bpmLockCheck.Enabled) return;
                bpmLockCheck.Checked = !bpmLockCheck.Checked;
                BpmLockToggled?.Invoke(bpmLockCheck.Checked);
            };

            // --- presets
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                profileButtons[i].Click += (s, e) => LoadProfileClicked?.Invoke(index);
                saveButtons[i].Click += (s, e) => OnSaveClicked(index);
                renameButtons[i].Click += (s, e) => OnRenameClicked(index);
            }

            // --- drawer / bottom bar
            showExtrasButton.Click += (s, e) => SetExtrasExpanded(!_extrasExpanded);
            editHotkeysButton.Click += (s, e) => OnEditHotkeysClicked();
            deleteMp3sButton.Click += (s, e) => DeleteUnusedMp3sClicked?.Invoke();
            songsFolderButton.Click += (s, e) => OnSongsFolderClicked();
            openMapButton.Click += (s, e) => OnOpenMapClicked();
            openMapDrawerButton.Click += (s, e) => OnOpenMapClicked();
            openLogsButton.Click += (s, e) => OpenLogsClicked?.Invoke();
            EnableFileDrop(this);
            resetButton.Click += (s, e) => ResetClicked?.Invoke();
            generateMapButton.Click += (s, e) => GenerateClicked?.Invoke();
        }

        // ---- title bar painting + dragging (§3.4 A, MainForm.cs:772-793) ------------------------------------------

        private void titlePanel_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (_titleIcon != null)
            {
                try { g.DrawIcon(_titleIcon, new Rectangle(10, 10, 16, 16)); } catch { /* icon frame unsupported: skip */ }
            }
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var brush = new SolidBrush(Color.White))
                g.DrawString(_titleText, ThemeFonts.Segoe(9.75f, FontStyle.Regular), brush, 30, 10);
        }

        private void titlePanel_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _drag = true;
            _mouseX = Cursor.Position.X - Left;
            _mouseY = Cursor.Position.Y - Top;
            ActiveControl = null;
        }

        private void titlePanel_MouseMove(object? sender, MouseEventArgs e)
        {
            if (!_drag) return;
            Left = Cursor.Position.X - _mouseX;
            Top = Cursor.Position.Y - _mouseY;
        }

        // =============================================================================================================
        // text commit helpers
        // =============================================================================================================

        private bool _committing;

        private void CommitRateText()
        {
            string text = bpmMultiplierTextBox.Text.Trim();
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal rate))
            {
                _committing = true;
                try { RateChanged?.Invoke(rate); }
                finally { _committing = false; }
            }
            RevertText(bpmMultiplierTextBox); // controller re-renders the accepted value; invalid / rejected input reverts
        }

        private void CommitBpmText()
        {
            if (int.TryParse(newBpmTextBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int bpm))
            {
                _committing = true;
                try { NewBpmChanged?.Invoke(bpm); }
                finally { _committing = false; }
            }
            RevertText(newBpmTextBox);
        }

        private void RevertText(TextBox tb)
        {
            if (_lastRendered.TryGetValue(tb, out var last) && tb.Text != last)
            {
                // If the presenter re-rendered with a new value, Render() already replaced the text and
                // _lastRendered matches it; otherwise the input was rejected and the previous text is restored.
                tb.Text = last;
            }
        }

        private void SetText(TextBox tb, string text)
        {
            if (!_committing && tb.Focused && _lastRendered.TryGetValue(tb, out var last) && tb.Text != last)
                return; // the user is typing: do not clobber
            if (tb.Text != text) tb.Text = text;
            _lastRendered[tb] = text;
        }

        // =============================================================================================================
        // presets / dialogs
        // =============================================================================================================

        private void OnSaveClicked(int index)
        {
            saveButtons[index].Text = "Saved!";
            saveButtons[index].ForeColor = Color.White;
            _saveHighlight[index] = 1.0m;
            if (!_formAnimationTimer.Enabled) _formAnimationTimer.Start();
            SaveProfileClicked?.Invoke(index);
        }

        private void FormAnimationTimer_Tick(object? sender, EventArgs e)
        {
            bool any = false;
            for (int i = 0; i < 4; i++)
            {
                if (_saveHighlight[i] <= 0m) continue;
                _saveHighlight[i] -= 0.03m;
                if (_saveHighlight[i] <= 0m)
                {
                    _saveHighlight[i] = 0m;
                    saveButtons[i].Text = "Save";
                    saveButtons[i].ForeColor = ThemeColors.Muted;
                    saveButtons[i].FlatAppearance.MouseOverBackColor = Color.Empty;
                }
                else
                {
                    float t = (float)_saveHighlight[i];
                    saveButtons[i].FlatAppearance.MouseOverBackColor = ThemeColors.Lerp(ThemeColors.SaveFlashEnd, ThemeColors.SaveFlashStart, t);
                    saveButtons[i].ForeColor = ThemeColors.Lerp(ThemeColors.Muted, Color.White, t);
                    any = true;
                }
            }
            if (!any) _formAnimationTimer.Stop();
        }

        private void OnRenameClicked(int index)
        {
            string current = index < _snapshot.ProfileNames.Count ? _snapshot.ProfileNames[index] : "Profile " + (index + 1);
            using (var dlg = new RenameProfileForm(Cursor.Position.X - 83, Cursor.Position.Y - 15, current))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    RenameProfileRequested?.Invoke(index, dlg.InputString);
            }
        }

        private void OnEditHotkeysClicked()
        {
            using (var dlg = new HotkeyForm(_currentHotkeys))
            {
                dlg.StartPosition = FormStartPosition.Manual;
                dlg.Location = new Point(Left + (Width - dlg.Width) / 2, Top + (Height - dlg.Height) / 2);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    HotkeysChanged?.Invoke(dlg.SelectedKeys);
            }
        }

        private int[] _currentHotkeys = new HotkeyBindings().ToArray();

        /// <summary>Hotkeys currently bound (used to prefill the Edit Hotkeys dialog and the Create Map subtext).</summary>
        public void SetHotkeys(int[] keys)
        {
            _currentHotkeys = (int[])keys.Clone();
            generateMapButton.Subtext = "Ctrl+Shift+" + HotkeyForm.KeyName(keys[0]);
            generateMapButton.Invalidate();
        }

        private void OnSongsFolderClicked()
        {
            using (var dlg = new SongsFolderForm(_songsFolder))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    SongsFolderChanged?.Invoke(dlg.SongsFolder);
            }
        }

        private string _songsFolder = "";

        // ---- opening maps from a file (osu!lazer exports, loose .osu files) -------------------------------------------

        private void OnOpenMapClicked()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Open a beatmap (.osz exported from osu!lazer, or a .osu file)",
                Filter = MapFileImporter.FileDialogFilter,
                CheckFileExists = true,
                Multiselect = false,
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.FileName))
                    OpenMapFileRequested?.Invoke(dlg.FileName);
            }
        }

        /// <summary>Text / look of the title bar's update button (<paramref name="highlight"/>: an update is available).</summary>
        public void SetUpdateButton(string text, bool highlight, bool enabled = true)
        {
            updateButton.Text = text;
            updateButton.Enabled = enabled;
            updateButton.BackColor = highlight ? ThemeColors.AccentPink2 : ThemeColors.UpdateIdleBg;
            updateButton.ForeColor = Color.White;
            updateButton.FlatAppearance.BorderColor = highlight ? ThemeColors.Pink : ThemeColors.PaleBlue;
            updateButton.FlatAppearance.MouseOverBackColor = highlight ? ThemeColors.Pink : ThemeColors.UpdateIdleHover;
        }

        private string? _createMapStatus;

        /// <summary>Temporary text on the Create Map button (e.g. while waiting for osu!lazer); null restores it.</summary>
        public void SetCreateMapStatus(string? text)
        {
            _createMapStatus = text;
            Render(_snapshot);
        }

        /// <summary>Shows the non-modal "waiting for osu!lazer" window next to the main window.</summary>
        public LazerWaitForm ShowLazerWaitWindow(string mapName)
        {
            var window = new LazerWaitForm(mapName) { Owner = this };
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(Math.Max(0, Left + (Width - window.Width) / 2), Math.Max(0, Top + 120));
            window.Show(this);
            return window;
        }

        public const string DefaultHintTitle = "Select a map in osu!";
        public const string DefaultHintText = "or open / drop a .osz or .osu file";

        /// <summary>Text shown in the empty banner while no beatmap is loaded.</summary>
        public void SetNoMapHint(string title, string text) => songDisplay.SetHint(title, text);

        /// <summary>Raises <see cref="OpenMapFileRequested"/> as if the user had chosen <paramref name="path"/> (command line, tests).</summary>
        public void RequestOpenMapFile(string path)
        {
            if (!string.IsNullOrWhiteSpace(path)) OpenMapFileRequested?.Invoke(path);
        }

        /// <summary>Every control accepts dropped files, so a .osz / .osu can be dropped anywhere on the window.</summary>
        private void EnableFileDrop(Control control)
        {
            control.AllowDrop = true;
            control.DragEnter += OnFileDragEnter;
            control.DragDrop += OnFileDragDrop;
            foreach (Control child in control.Controls) EnableFileDrop(child);
        }

        private static string? DroppedMapFile(DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return null;
            return (e.Data.GetData(DataFormats.FileDrop) as string[])?.FirstOrDefault(MapFileImporter.IsSupported);
        }

        private void OnFileDragEnter(object? sender, DragEventArgs e)
            => e.Effect = DroppedMapFile(e) != null ? DragDropEffects.Copy : DragDropEffects.None;

        private void OnFileDragDrop(object? sender, DragEventArgs e)
        {
            string? file = DroppedMapFile(e);
            if (file == null) return;
            // the drop source (Explorer) waits until this handler returns: open the map once the drop has completed
            BeginInvoke(new Action(() => OpenMapFileRequested?.Invoke(file)));
        }

        /// <summary>Lets the user choose one difficulty of an opened .osz; returns its .osu path, or null when cancelled.</summary>
        public string? ChooseDifficulty(IReadOnlyList<ImportedDifficulty> difficulties)
        {
            if (difficulties.Count == 0) return null;
            if (difficulties.Count == 1) return difficulties[0].OsuPath;
            using (var dlg = new DifficultyPickerForm(difficulties))
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.SelectedPath : null;
        }

        public void SetSongsFolder(string folder) => _songsFolder = folder ?? "";

        /// <summary>Shows the Delete Unused MP3s dialog; returns the files the user chose to delete (empty if cancelled).</summary>
        public IReadOnlyList<string> ShowDeleteMp3sDialog(IReadOnlyList<UnusedMp3Entry> entries)
        {
            using (var dlg = new DeleteMp3sForm(entries))
            {
                dlg.StartPosition = FormStartPosition.CenterParent;
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FilesToDelete : Array.Empty<string>();
            }
        }

        public void SetCheckForUpdates(bool value) => updatesCheck.Checked = value;

        // =============================================================================================================
        // Render(snapshot)
        // =============================================================================================================

        private static string Fmt(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture);

        private static Color CompareColor(decimal value, decimal baseline)
        {
            if (value > baseline) return ThemeColors.AccentRed;
            if (value < baseline) return ThemeColors.Easier;
            return ThemeColors.TextBoxFg;
        }

        /// <summary>Renders every control from the snapshot (01_REPO_ANALYSIS.md §3.4, MainForm.cs:243-560).</summary>
        public void Render(EditorSnapshot s)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke(new Action<EditorSnapshot>(Render), s); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                return;
            }
            _snapshot = s;
            bool ready = s.State != EditorState.NotReady;
            bool layoutChanged = ready != _ready;
            _ready = ready;
            if (layoutChanged) RearrangeLayout();

            bool generating = s.State == EditorState.GeneratingBeatmap;
            bool nonStd = s.IsNonStandardForCsAr;
            Color labelColor = ready ? ThemeColors.PaleBlue : ThemeColors.Disabled;

            // ---- banner ------------------------------------------------------------------------------------
            UpdateSongDisplay(s);

            // ---- labels ------------------------------------------------------------------------------------
            foreach (var l in new[] { hpLabel, csLabel, arLabel, odLabel, bpmMultiplierLabel, originalBpmLabel, newBpmLabel })
            {
                if (l.ForeColor != labelColor) l.ForeColor = labelColor;
            }
            foreach (var c in new[] { hrCheck, scaleArCheck, scaleOdCheck, changePitchCheck, noSpinnersCheck, highQualityMp3Check })
            {
                c.ForeColor = labelColor;
                c.Enabled = ready;
            }

            // ---- HP / CS / AR / OD -------------------------------------------------------------------------
            RenderStat(hpDisplay, hpSlider, hpLockCheck, ready, true, s.HP, s.OriginalHP, s.HpLocked, overTenMagenta: false);
            RenderStat(csDisplay, csSlider, csLockCheck, ready, !nonStd, s.CS, s.OriginalCS, s.CsLocked, overTenMagenta: false);
            RenderStat(arDisplay, arSlider, arLockCheck, ready, !nonStd, s.AR, s.ScaledAR, s.ArLocked, overTenMagenta: true);
            RenderStat(odDisplay, odSlider, odLockCheck, ready, true, s.OD, s.ScaledOD, s.OdLocked, overTenMagenta: true);

            // ---- rate / BPM --------------------------------------------------------------------------------
            bpmSlider.Enabled = ready;
            bpmSlider.Value = ready ? s.BpmRate : 1.0m;
            bpmMultiplierTextBox.Enabled = true;
            bpmMultiplierTextBox.ReadOnly = !ready;
            bpmMultiplierTextBox.BackColor = ready ? ThemeColors.TextBoxBg : ThemeColors.DisabledInputBg;
            bpmMultiplierTextBox.ForeColor = ready ? ThemeColors.TextBoxFg : ThemeColors.ReadOnlyFg;
            SetText(bpmMultiplierTextBox, ready ? s.BpmRate.ToString("0.00", CultureInfo.InvariantCulture) : "");

            originalBpmTextBox.BackColor = ready ? ThemeColors.ReadOnlyBg : ThemeColors.DisabledInputBg;
            originalBpmTextBox.ForeColor = ThemeColors.TextBoxFg;
            SetText(originalBpmTextBox, ready ? Math.Round(s.OldBpm).ToString("0", CultureInfo.InvariantCulture) : "");

            newBpmTextBox.ReadOnly = !ready;
            newBpmTextBox.BackColor = ready ? ThemeColors.TextBoxBg : ThemeColors.DisabledInputBg;
            Color newBpmColor = ThemeColors.TextBoxFg;
            if (s.NewBpm > s.OldBpm + 0.001m) newBpmColor = ThemeColors.AccentRed;
            else if (s.NewBpm < s.OldBpm - 0.001m) newBpmColor = ThemeColors.Easier;
            newBpmTextBox.ForeColor = newBpmColor;
            SetText(newBpmTextBox, ready ? Math.Round(s.NewBpm).ToString("0", CultureInfo.InvariantCulture) : "");

            bpmLockCheck.Enabled = ready;
            bpmLockCheck.Checked = s.BpmLocked;

            bool showRanges = ready && s.OldMinBpm != s.OldMaxBpm;
            SetVisible(originalBpmRangeTextBox, showRanges);
            SetVisible(newBpmRangeTextBox, showRanges);
            if (showRanges)
            {
                originalBpmRangeTextBox.Text = "(" + Math.Round(s.OldMinBpm).ToString("0", CultureInfo.InvariantCulture) + " - " + Math.Round(s.OldMaxBpm).ToString("0", CultureInfo.InvariantCulture) + ")";
                newBpmRangeTextBox.Text = "(" + Math.Round(s.NewMinBpm).ToString("0", CultureInfo.InvariantCulture) + " - " + Math.Round(s.NewMaxBpm).ToString("0", CultureInfo.InvariantCulture) + ")";
            }

            // ---- toggles -----------------------------------------------------------------------------------
            hrCheck.Checked = s.HardRockCircleSize;
            scaleArCheck.Checked = s.ScaleAR;
            scaleOdCheck.Checked = s.ScaleOD;
            changePitchCheck.Checked = s.ChangePitch;
            noSpinnersCheck.Checked = s.NoSpinners;
            highQualityMp3Check.Checked = s.HighQualityMp3;

            // ---- presets -----------------------------------------------------------------------------------
            for (int i = 0; i < 4; i++)
            {
                SetVisible(profileButtons[i], ready);
                SetVisible(saveButtons[i], ready);
                SetVisible(renameButtons[i], ready);
                if (i < s.ProfileNames.Count && profileButtons[i].Text != s.ProfileNames[i])
                {
                    profileButtons[i].Text = s.ProfileNames[i];
                    profileButtons[i].Invalidate();
                }
            }

            // ---- bottom buttons ----------------------------------------------------------------------------
            bool canAct = s.State == EditorState.Ready && s.NewMapIsDifferent;
            StyleActionButton(resetButton, canAct, ThemeColors.ResetBlue);
            StyleActionButton(generateMapButton, canAct, ThemeColors.AccentPink2);
            generateMapButton.Text = generating ? "Working..." : (_createMapStatus ?? "Create Map");
            generateMapButton.Subtext = _createMapStatus != null && _createMapStatus.StartsWith("Waiting", StringComparison.Ordinal)
                ? "click to stop waiting" : "Ctrl+Shift+" + s.CreateMapHotkeyText;
            generateMapButton.SubtextColor = canAct ? ThemeColors.Plum : ThemeColors.Disabled;
            generateMapButton.Invalidate();
            resetButton.Invalidate();
        }

        private void StyleActionButton(OsuButton b, bool enabled, Color enabledColor)
        {
            b.Enabled = enabled;
            b.Color = enabled ? enabledColor : ThemeColors.TextBoxBg;
            b.ForeColor = enabled ? Color.White : ThemeColors.Disabled;
        }

        /// <summary>
        /// Always assigns the control's own visibility flag: <see cref="Control.Visible"/> reads false for every child of a
        /// form that has not been shown yet, so comparing against the getter would skip the assignment before first show.
        /// </summary>
        private static void SetVisible(Control c, bool visible)
        {
            bool changed = c.Visible != visible;
            c.Visible = visible;
            if (changed) c.Parent?.Invalidate(c.Bounds, true); // some hosts leave stale pixels when a child is hidden
            if (visible) c.Invalidate();
        }

        private void RenderStat(TextBox display, OptionSlider slider, ToggleIconButton lockButton, bool ready, bool controlEnabled,
                                decimal value, decimal baseline, bool locked, bool overTenMagenta)
        {
            bool enabled = ready && controlEnabled;
            display.BackColor = enabled ? ThemeColors.ReadOnlyBg : ThemeColors.DisabledInputBg;
            if (!ready)
            {
                display.ForeColor = ThemeColors.ReadOnlyFg;
                SetText(display, "");
            }
            else
            {
                Color c = CompareColor(value, baseline);
                if (overTenMagenta && value > 10m) c = ThemeColors.OverTen;
                display.ForeColor = enabled ? c : ThemeColors.ReadOnlyFg;
                SetText(display, Fmt(value));
            }

            slider.Enabled = enabled;
            slider.Value = value; // clamps to the slider range (e.g. HR CS 11.05 shows at 10)
            lockButton.Enabled = ready;
            lockButton.Checked = locked;
        }

        // ---- banner ----------------------------------------------------------------------------------------------

        private void UpdateSongDisplay(EditorSnapshot s)
        {
            bool ready = s.State != EditorState.NotReady;
            if (!ready && s.BadReason == BadBeatmapReason.NoBeatmapLoaded)
            {
                songDisplay.Artist = null; songDisplay.Title = null; songDisplay.Difficulty = null;
                SetCover(null, null, false);
                songDisplay.Stars = 0f;
                return;
            }
            if (!ready && s.BadReason == BadBeatmapReason.ErrorLoadingBeatmap)
            {
                songDisplay.Artist = "failed to load beatmap"; songDisplay.Title = ""; songDisplay.Difficulty = "";
                SetCover(null, null, false);
                songDisplay.Stars = 0f;
                return;
            }

            songDisplay.Artist = s.Artist;
            songDisplay.Title = s.Title;
            songDisplay.Difficulty = !ready && s.BadReason == BadBeatmapReason.EmptyMap ? "empty map" : s.Difficulty;
            songDisplay.Mode = s.Mode;
            UpdateCoverFor(s.BackgroundFile);
            songDisplay.Stars = ready ? (float)s.Stars : 0f;
        }

        private void UpdateCoverFor(string? backgroundFile)
        {
            if (!string.IsNullOrWhiteSpace(backgroundFile) && string.Equals(_coverPath, backgroundFile, StringComparison.OrdinalIgnoreCase) && _cover != null && !_coverIsPlaceholder)
                return;

            var loaded = Assets.TryLoadImageFromDisk(backgroundFile);
            if (loaded != null)
            {
                SetCover(loaded, backgroundFile, false);
            }
            else
            {
                _noBackground ??= Assets.LoadBitmap("nobg.png");
                SetCover(_noBackground, null, true);
            }
        }

        private void SetCover(Bitmap? image, string? path, bool placeholder)
        {
            if (!ReferenceEquals(_cover, image))
            {
                if (_cover != null && !_coverIsPlaceholder) _cover.Dispose();
            }
            _cover = image;
            _coverPath = path;
            _coverIsPlaceholder = placeholder;
            songDisplay.Cover = image;
        }

        /// <summary>Settles the animated star number immediately (used by screenshots / tests).</summary>
        public void SettleAnimations() => songDisplay.SetStarsImmediate((float)_snapshot.Stars > 0f && _ready ? (float)_snapshot.Stars : 0f);

        /// <summary>Renders the whole form into a bitmap (used by <c>--screenshot</c> and tests).</summary>
        public Bitmap CaptureBitmap()
        {
            var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _formAnimationTimer.Stop();
                _formAnimationTimer.Dispose();
                if (_cover != null && !_coverIsPlaceholder) _cover.Dispose();
                _titleIcon?.Dispose();
                _lockIcon?.Dispose();
                _unlockIcon?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
