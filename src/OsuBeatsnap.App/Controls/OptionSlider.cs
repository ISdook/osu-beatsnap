using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OsuBeatsnap.Core.Difficulty;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Custom slider: rounded-cap track plus a hollow (idle) / filled (dragging) circular thumb that expands on hover.
    /// (original: OptionSlider, 01_REPO_ANALYSIS.md §3.4 C). Dragging only starts from the thumb itself.
    /// </summary>
    internal sealed class OptionSlider : Control
    {
        private decimal _min;
        private decimal _max = 10m;
        private decimal _increment = 0.1m;
        private decimal _value;
        private bool _hoverNipple;
        private bool _dragging;

        private Pen? _trackPen;
        private Pen? _idlePen;
        private Pen? _activePen;
        private SolidBrush? _fillBrush;
        private SolidBrush? _backBrush;

        public event EventHandler? Scroll;

        public int Thickness { get; set; } = 4;
        public Color BodyColor { get; set; } = Color.FromArgb(36, 27, 47);
        public int NippleDiameter { get; set; } = 15;
        public int NippleExpandedDiameter { get; set; } = 18;
        public float NippleStrokeWidth { get; set; } // 0 = 1px GDI+ hairline
        public Color NippleIdleColor { get; set; } = Color.FromArgb(128, 128, 255);
        public Color NippleColor { get; set; } = Color.FromArgb(240, 240, 255);
        public bool FillNipple { get; set; }
        /// <summary>Kept for designer parity; like the original, the drag fill is hard-wired to true (OptionSlider.cs:288).</summary>
        public bool FillDraggingNipple { get; set; }

        public decimal MinValue
        {
            get => _min;
            set { _min = value; Value = _value; Invalidate(); }
        }

        public decimal MaxValue
        {
            get => _max;
            set { _max = value; Value = _value; Invalidate(); }
        }

        public decimal Increment
        {
            get => _increment;
            set => _increment = value;
        }

        /// <summary>Current value. Setting it never raises <see cref="Scroll"/> (that is user-driven only).</summary>
        public decimal Value
        {
            get => _value;
            set
            {
                decimal v = DifficultyMath.Clamp(value, _min, _max);
                if (v == _value) return;
                _value = v;
                Invalidate();
            }
        }

        public OptionSlider()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Size = new Size(291, 22);
        }

        private float StartX => Math.Max(Thickness / 2f, NippleExpandedDiameter / 2f) + 2f;   // 11
        private float EndX => Width - StartX - 2f;                                              // Width - 13

        private float ValueToX(decimal v)
        {
            if (_max <= _min) return StartX;
            float frac = (float)((v - _min) / (_max - _min));
            return StartX + frac * (EndX - StartX);
        }

        private decimal XToValue(float x)
        {
            float span = EndX - StartX;
            if (span <= 0f) return _min;
            float frac = (x - StartX) / span;
            if (frac < 0f) frac = 0f; else if (frac > 1f) frac = 1f;
            return _min + (decimal)frac * (_max - _min);
        }

        private float CurrentDiameter => (_hoverNipple || _dragging) ? NippleExpandedDiameter : NippleDiameter;

        private RectangleF GetNippleRect()
        {
            float d = CurrentDiameter;
            float cx = ValueToX(_value);
            float cy = Height / 2f;
            return new RectangleF(cx - d / 2f, cy - d / 2f, d, d);
        }

        private void EnsureGdi()
        {
            if (_trackPen == null)
            {
                _trackPen = new Pen(BodyColor, Thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                _idlePen = new Pen(NippleIdleColor, Math.Max(1f, NippleStrokeWidth));
                _activePen = new Pen(NippleColor, Math.Max(1f, NippleStrokeWidth));
                _fillBrush = new SolidBrush(NippleColor);
                _backBrush = new SolidBrush(BackColor);
            }
        }

        private void ResetGdi()
        {
            _trackPen?.Dispose(); _trackPen = null;
            _idlePen?.Dispose(); _idlePen = null;
            _activePen?.Dispose(); _activePen = null;
            _fillBrush?.Dispose(); _fillBrush = null;
            _backBrush?.Dispose(); _backBrush = null;
        }

        private int _gdiSignature;

        private int ComputeSignature()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + BodyColor.ToArgb();
                h = h * 31 + NippleIdleColor.ToArgb();
                h = h * 31 + NippleColor.ToArgb();
                h = h * 31 + BackColor.ToArgb();
                h = h * 31 + Thickness;
                h = h * 31 + NippleStrokeWidth.GetHashCode();
                return h;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Rebuild cached pens/brushes only when a styling property changed since the last paint.
            int sig = ComputeSignature();
            if (sig != _gdiSignature)
            {
                ResetGdi();
                _gdiSignature = sig;
            }
            EnsureGdi();

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cy = Height / 2f;

            g.DrawLine(_trackPen!, StartX, cy, EndX, cy);

            if (!Enabled) return; // thumb hidden when disabled

            var rect = GetNippleRect();
            bool active = _hoverNipple || _dragging;
            bool fill = _dragging ? true : FillNipple;
            g.FillEllipse(fill ? _fillBrush! : _backBrush!, rect);
            g.DrawEllipse(active ? _activePen! : _idlePen!, rect);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled && GetNippleRect().Contains(e.Location))
            {
                _dragging = true;
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Enabled) return;

            if (_dragging)
            {
                decimal raw = XToValue(e.X);
                decimal q = DifficultyMath.Clamp(DifficultyMath.Quantize(raw, _increment), _min, _max);
                if (q != _value)
                {
                    _value = q;
                    Invalidate();
                    Scroll?.Invoke(this, EventArgs.Empty);
                }
                return;
            }

            bool hover = GetNippleRect().Contains(e.Location);
            if (hover != _hoverNipple)
            {
                _hoverNipple = hover;
                Cursor = hover ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                _hoverNipple = GetNippleRect().Contains(e.Location);
                Cursor = _hoverNipple ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverNipple && !_dragging)
            {
                _hoverNipple = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled || e.Delta == 0) return;
            decimal next = DifficultyMath.Clamp(_value + (e.Delta > 0 ? _increment : -_increment), _min, _max);
            next = DifficultyMath.Clamp(DifficultyMath.Quantize(next, _increment), _min, _max);
            if (next == _value) return;
            _value = next;
            Invalidate();
            Scroll?.Invoke(this, EventArgs.Empty);
            if (e is HandledMouseEventArgs h) h.Handled = true;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) { _hoverNipple = false; _dragging = false; Cursor = Cursors.Default; }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ResetGdi();
            base.Dispose(disposing);
        }
    }
}
