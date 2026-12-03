using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Beatmap banner (original: SongDisplay, 01_REPO_ANALYSIS.md §3.4 B). 407x101: aspect-fill cover, dim overlay,
    /// drop-shadowed ellipsis-trimmed title + artist, top-right difficulty pill and a bottom-right animated
    /// star-rating + mode-icon badge (with glow for >= 6.5 stars).
    /// </summary>
    internal sealed class SongDisplay : Control
    {
        private const float StarEase = 0.4f;
        private static Bitmap? _glow;

        private readonly Timer _starTimer = new Timer { Interval = 33 }; // ~30 fps
        private string? _artist;
        private string? _title;
        private string? _difficulty;
        private Image? _cover;
        private GameMode _mode = GameMode.Osu;
        private float _stars;
        private float _targetStars;
        private bool _disabled;
        private string? _errorMessage;

        public string? Artist { get => _artist; set { _artist = value; Invalidate(); } }
        public string? Title { get => _title; set { _title = value; Invalidate(); } }
        public string? Difficulty { get => _difficulty; set { _difficulty = value; Invalidate(); } }

        /// <summary>Cover image. Owned by the caller (the main form disposes it); null draws the plain #262335 panel.</summary>
        public Image? Cover { get => _cover; set { _cover = value; Invalidate(); } }

        public GameMode Mode { get => _mode; set { _mode = value; Invalidate(); } }
        public bool DisabledLook { get => _disabled; set { _disabled = value; Invalidate(); } }
        public string? ErrorMessage { get => _errorMessage; set { _errorMessage = value; Invalidate(); } }

        private string? _hintTitle, _hintText;

        /// <summary>Centered two-line hint shown while no beatmap is loaded (e.g. "Select a map in osu!").</summary>
        public void SetHint(string? title, string? text)
        {
            if (_hintTitle == title && _hintText == text) return;
            _hintTitle = title; _hintText = text;
            Invalidate();
        }

        /// <summary>Target star rating; the displayed number eases toward it (exponential, factor 0.4 per 33 ms).</summary>
        public float Stars
        {
            get => _targetStars;
            set
            {
                _targetStars = value;
                if (_targetStars <= 0f) { _stars = 0f; _starTimer.Stop(); }
                else if (!_starTimer.Enabled && Math.Abs(_stars - _targetStars) > 0.0005f) _starTimer.Start();
                Invalidate();
            }
        }

        /// <summary>Currently displayed (eased) value, exposed for tests / screenshots.</summary>
        public float DisplayedStars => _stars;

        public void SetStarsImmediate(float stars)
        {
            _targetStars = stars;
            _stars = stars;
            _starTimer.Stop();
            Invalidate();
        }

        public SongDisplay()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Size = new Size(407, 101);
            _starTimer.Tick += (s, e) =>
            {
                _stars += (_targetStars - _stars) * StarEase;
                if (Math.Abs(_targetStars - _stars) < 0.005f)
                {
                    _stars = _targetStars;
                    _starTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // The banner is always 4:1.
            int h = Width / 4;
            if (Height != h && h > 0) Height = h;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int width = Width;
            int height = Width / 4; // 407 / 4 = 101
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // ---- cover + dim -------------------------------------------------------------------------------
            using (var bg = new SolidBrush(ThemeColors.ReadOnlyBg))
                g.FillRectangle(bg, 0, 0, width, Height);

            if (_cover != null && _cover.Width > 0)
            {
                float scale = width / (float)_cover.Width;
                float newHeight = _cover.Height * scale;
                float y = (height / 2f) - (newHeight / 2f);
                var state = g.Save();
                g.SetClip(new Rectangle(0, 0, width, height));
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_cover, 0f, y, (float)width, newHeight);
                g.Restore(state);
            }

            using (var dim = new SolidBrush(ThemeColors.BannerDim))
                g.FillRectangle(dim, 0, 0, width, height);

            // ---- error overlay -----------------------------------------------------------------------------
            if (!string.IsNullOrEmpty(_errorMessage))
            {
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var br = new SolidBrush(ThemeColors.Salmon))
                    g.DrawString(_errorMessage, ThemeFonts.Segoe(20.8f, FontStyle.Bold, GraphicsUnit.Pixel), br, new RectangleF(0, 0, width, height), sf);
                return;
            }

            // ---- no beatmap: hint ----------------------------------------------------------------------------
            if (string.IsNullOrEmpty(_title) && string.IsNullOrEmpty(_artist) && !string.IsNullOrEmpty(_hintTitle))
            {
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far })
                using (var title = new SolidBrush(ThemeColors.PaleBlue))
                    g.DrawString(_hintTitle, ThemeFonts.Segoe(16f, FontStyle.Bold, GraphicsUnit.Pixel), title, new RectangleF(8, 0, width - 16, height / 2f + 2), sf);
                if (!string.IsNullOrEmpty(_hintText))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                    using (var text = new SolidBrush(ThemeColors.Disabled))
                        g.DrawString(_hintText, ThemeFonts.Segoe(12f, FontStyle.Regular, GraphicsUnit.Pixel), text, new RectangleF(8, height / 2f + 6, width - 16, height / 2f - 6), sf);
                return;
            }

            Font diffFont = ThemeFonts.Segoe(12f, FontStyle.Bold, GraphicsUnit.Pixel);
            Font artistFont = ThemeFonts.Segoe(14f, FontStyle.Bold, GraphicsUnit.Pixel);
            Font titleFont = ThemeFonts.Segoe(20.8f, FontStyle.Bold, GraphicsUnit.Pixel);
            Font starFont = ThemeFonts.Segoe(17f, FontStyle.Bold, GraphicsUnit.Pixel);

            using (var shadow = new SolidBrush(ThemeColors.BannerShadow))
            using (var white = new SolidBrush(Color.White))
            {
                // ---- artist + title ------------------------------------------------------------------------
                int bottom = height - 5;
                int artistY = bottom;
                if (!string.IsNullOrEmpty(_artist))
                {
                    artistY = bottom - (int)g.MeasureString(_artist, artistFont).Height;
                    g.DrawString(_artist, artistFont, shadow, 5, artistY + 1);
                    g.DrawString(_artist, artistFont, white, 5, artistY);
                }

                if (!string.IsNullOrEmpty(_title))
                {
                    int titleHeight = (int)g.MeasureString(_title, titleFont).Height;
                    int titleY = artistY - titleHeight;
                    var rect = new RectangleF(5, titleY, width - 5, titleHeight);
                    var rectShadow = new RectangleF(5, titleY + 1, width - 5, titleHeight);
                    using (var sf = new StringFormat(StringFormat.GenericDefault))
                    {
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        g.DrawString(_title, titleFont, shadow, rectShadow, sf);
                        g.DrawString(_title, titleFont, white, rect, sf);
                    }
                }

                // ---- difficulty badge (top right) ------------------------------------------------------------
                if (!string.IsNullOrWhiteSpace(_difficulty))
                {
                    var size = g.MeasureString(_difficulty, diffFont);
                    float pw = size.Width + 30f;
                    float ph = size.Height + 12f;
                    var pill = new RectangleF(width - 5 - pw, 5, pw, ph);
                    using (var path = GraphicsHelpers.RoundedRect(pill, 14f))
                    using (var pillBrush = new SolidBrush(ThemeColors.BannerPill))
                        g.FillPath(pillBrush, path);

                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.DrawString(_difficulty, diffFont, shadow, new RectangleF(pill.X, pill.Y + 3, pill.Width, pill.Height), sf);
                        g.DrawString(_difficulty, diffFont, white, new RectangleF(pill.X, pill.Y + 2, pill.Width, pill.Height), sf);
                    }
                }
            }

            // ---- star rating badge (bottom right) -------------------------------------------------------------
            if (_stars > 0f)
                DrawStarRatingBadge(g, width, height, starFont);
        }

        private void DrawStarRatingBadge(Graphics g, int width, int height, Font starFont)
        {
            var pillRect = new RectangleF(width - 80, height - 27, 77, 24);
            using (var path = GraphicsHelpers.RoundedRect(pillRect, 11f))
            using (var pillBrush = new SolidBrush(ThemeColors.StarPill))
                g.FillPath(pillBrush, path);

            bool expertPlus = _stars >= 6.5f;
            Color color = _disabled ? ThemeColors.Disabled : ThemeColors.GetDifficultyColor(_stars);

            if (expertPlus)
            {
                _glow ??= Assets.LoadBitmap("glow.png");
                g.DrawImage(_glow, new Rectangle(width - 28, height - 24, 20, 20));
            }

            var icon = ModeIconRenderer.Get(_mode, color);
            g.DrawImage(icon, new Rectangle(width - 26, height - 22, 16, 16));

            Color textColor = expertPlus && !_disabled ? Color.White : color;
            using (var br = new SolidBrush(textColor))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far })
            {
                var textRect = new RectangleF(4, height - 47, width - 34, height / 2f - 3);
                g.DrawString(_stars.ToString("0.00", CultureInfo.InvariantCulture), starFont, br, textRect, sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _starTimer.Stop();
                _starTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
