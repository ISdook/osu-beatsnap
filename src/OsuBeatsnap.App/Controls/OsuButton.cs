using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Animated triangle-patterned rounded button (original: OsuButton, 01_REPO_ANALYSIS.md §3.4 G).
    /// 60 fps timer; 30 upward-drifting isosceles triangles shaded from a 25-colour palette
    /// (ControlPaint.Dark .. Light by <see cref="BrightnessRange"/>), clipped to a radius-4 rounded rectangle;
    /// hover overlay fade (0..48), press shrink (1.0 -> 0.95) and an optional 7pt subtext.
    /// </summary>
    internal sealed class OsuButton : Control
    {
        private const int ShadeCount = 25;
        private const float CornerRadius = 4f;

        private struct Triangle
        {
            public float X;      // 0..1 of width
            public float Y;      // 0..1 of height (base line); respawns at 1 when < 0
            public float Size;   // px
            public float Speed;  // normalised units / tick
            public int Shade;    // 0..23
        }

        private readonly Random _random = new Random();
        private readonly Timer _timer = new Timer { Interval = 1000 / 60 };
        private Triangle[] _triangles = Array.Empty<Triangle>();

        private Color _color = Color.MediumPurple;
        private float _brightnessRange = 0.01f;
        private int _triangleCount = 30;

        private SolidBrush[]? _palette;
        private SolidBrush? _baseBrush;
        private SolidBrush? _bgBrush;
        private GraphicsPath? _clipPath;
        private Size _clipPathSize;

        private bool _hover;
        private bool _pressed;
        private int _hoverAlpha;     // 0..48
        private float _size = 1f;    // 0.95..1.0

        public string Subtext { get; set; } = "";
        public Color SubtextColor { get; set; } = Color.Plum;
        public int TextYOffset { get; set; }
        /// <summary>0..1 progress overlay (unused at runtime, kept for parity with the original).</summary>
        public float Progress { get; set; }
        public Color ProgressColor { get; set; } = Color.SpringGreen;

        public Color Color
        {
            get => _color;
            set { if (_color == value) return; _color = value; InvalidatePalette(); Invalidate(); }
        }

        public float BrightnessRange
        {
            get => _brightnessRange;
            set { _brightnessRange = value; InvalidatePalette(); Invalidate(); }
        }

        public int TriangleCount
        {
            get => _triangleCount;
            set { _triangleCount = Math.Max(0, value); SpawnTriangles(); }
        }

        public OsuButton()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Cursor = Cursors.Default;
            _timer.Tick += OnTick;
            SpawnTriangles();
        }

        private void SpawnTriangles()
        {
            _triangles = new Triangle[_triangleCount];
            for (int i = 0; i < _triangles.Length; i++)
            {
                _triangles[i] = NewTriangle(initial: true);
            }
        }

        private Triangle NewTriangle(bool initial)
        {
            return new Triangle
            {
                X = (float)_random.NextDouble(),
                Y = initial ? (float)_random.NextDouble() : 1f,
                Size = 20f + (float)_random.NextDouble() * 40f,                  // [20, 60)
                Speed = Math.Max((float)_random.NextDouble(), 0.1f) * 0.01f,
                Shade = _random.Next(0, ShadeCount - 1),                         // 0..23
            };
        }

        private void InvalidatePalette()
        {
            if (_palette != null)
            {
                foreach (var b in _palette) b.Dispose();
                _palette = null;
            }
            _baseBrush?.Dispose(); _baseBrush = null;
        }

        private void EnsurePalette()
        {
            if (_palette != null) return;
            Color dark = GraphicsHelpers.ControlPaintDark(_color, _brightnessRange);
            Color light = GraphicsHelpers.ControlPaintLight(_color, _brightnessRange);
            _palette = new SolidBrush[ShadeCount];
            for (int i = 0; i < ShadeCount; i++)
                _palette[i] = new SolidBrush(ThemeColors.Lerp(dark, light, i / (float)(ShadeCount - 1)));
            _baseBrush = new SolidBrush(_color);
        }

        private GraphicsPath GetClipPath()
        {
            if (_clipPath == null || _clipPathSize != Size)
            {
                _clipPath?.Dispose();
                _clipPath = GraphicsHelpers.RoundedRect(0, 0, Width, Height, CornerRadius);
                _clipPathSize = Size;
            }
            return _clipPath;
        }

        // ---- animation -------------------------------------------------------------------------------------

        private void OnTick(object? sender, EventArgs e)
        {
            for (int i = 0; i < _triangles.Length; i++)
            {
                _triangles[i].Y -= _triangles[i].Speed;
                if (_triangles[i].Y < 0f)
                {
                    _triangles[i] = NewTriangle(initial: false);
                }
            }

            bool live = Enabled;
            if (_hover && live) _hoverAlpha = Math.Min(48, _hoverAlpha + 16);
            else _hoverAlpha = Math.Max(0, _hoverAlpha - 5);

            if (_pressed && live) _size = Math.Max(0.95f, _size - 0.005f);
            else _size = Math.Min(1f, _size + 0.025f);

            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateTimer();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateTimer();
        }

        private void UpdateTimer()
        {
            bool shouldRun = IsHandleCreated && Visible && !DesignMode;
            if (shouldRun && !_timer.Enabled) _timer.Start();
            else if (!shouldRun && _timer.Enabled) _timer.Stop();
        }

        // ---- mouse -----------------------------------------------------------------------------------------

        protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) _pressed = true;
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) _pressed = false;
            base.OnMouseUp(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (Enabled) base.OnClick(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) { _hover = false; _pressed = false; }
            Invalidate();
        }

        // ---- painting --------------------------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            EnsurePalette();
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Parent colour behind the rounded corners.
            if (_bgBrush == null || _bgBrush.Color != BackColor)
            {
                _bgBrush?.Dispose();
                _bgBrush = new SolidBrush(BackColor);
            }
            g.FillRectangle(_bgBrush, ClientRectangle);

            int w = Width, h = Height;
            var state = g.Save();
            if (_size < 0.9999f)
            {
                g.TranslateTransform(w / 2f, h / 2f);
                g.ScaleTransform(_size, _size);
                g.TranslateTransform(-w / 2f, -h / 2f);
            }

            g.SetClip(GetClipPath(), CombineMode.Replace);
            g.FillRectangle(_baseBrush!, 0, 0, w, h);

            var pts = new PointF[3];
            for (int i = 0; i < _triangles.Length; i++)
            {
                var t = _triangles[i];
                float x = (t.X * (w + t.Size)) - (t.Size / 2f);
                float y = t.Y * (h + t.Size);
                pts[0] = new PointF(x, y);
                pts[1] = new PointF(x + t.Size / 2f, y - t.Size);
                pts[2] = new PointF(x + t.Size, y);
                g.FillPolygon(_palette![Math.Min(t.Shade, ShadeCount - 1)], pts);
            }

            if (_hoverAlpha > 0)
            {
                using (var overlay = new SolidBrush(Color.FromArgb(_hoverAlpha, 255, 255, 255)))
                    g.FillRectangle(overlay, 0, 0, w, h);
            }

            if (Progress > 0f)
            {
                using (var pb = new SolidBrush(Color.FromArgb(90, ProgressColor)))
                    g.FillRectangle(pb, 0, 0, w * Math.Min(1f, Progress), h);
            }

            g.ResetClip();

            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var shadow = new SolidBrush(Color.FromArgb(64, 0, 0, 0)))
            using (var fg = new SolidBrush(Enabled ? ForeColor : ThemeColors.Disabled))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                g.DrawString(Text, Font, shadow, new RectangleF(0, TextYOffset + 1, w, h), sf);
                g.DrawString(Text, Font, fg, new RectangleF(0, TextYOffset, w, h), sf);

                if (!string.IsNullOrEmpty(Subtext))
                {
                    using (var sub = new SolidBrush(Enabled ? SubtextColor : ThemeColors.Disabled))
                    {
                        var subFont = ThemeFonts.Segoe(7f);
                        float subY = TextYOffset + 37 + 1;
                        sf.LineAlignment = StringAlignment.Near;
                        g.DrawString(Subtext, subFont, shadow, new RectangleF(0, subY, w, h), sf);
                        g.DrawString(Subtext, subFont, sub, new RectangleF(0, subY, w, h), sf);
                    }
                }
            }
            g.Restore(state);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                InvalidatePalette();
                _bgBrush?.Dispose();
                _clipPath?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
