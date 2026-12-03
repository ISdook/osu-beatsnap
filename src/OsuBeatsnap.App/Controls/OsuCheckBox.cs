using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Pill-shaped toggle (original: OsuCheckBox, §3.4 D / F): a 23x11 rounded rectangle (r=5, 2px stroke) with the
    /// caption either left of the pill (<see cref="TextOnRight"/> = false, pill pinned to the right edge) or right
    /// of it (pill at x=10).
    /// </summary>
    internal sealed class OsuCheckBox : Control
    {
        private const int PillWidth = 23;
        private const int PillHeight = 11;
        private const int PillTop = 6;
        private const float PillRadius = 5f;
        private const float PenWidth = 2f;

        private bool _checked;
        private bool _hover;

        public bool TextOnRight { get; set; }

        /// <summary>Raised only when the user toggles the control (never when <see cref="Checked"/> is assigned in code).</summary>
        public event EventHandler? Toggled;

        public bool Checked
        {
            get => _checked;
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        public OsuCheckBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Cursor = Cursors.Hand;
            Size = new Size(130, 24);
        }

        private Rectangle IndicatorRect => TextOnRight
            ? new Rectangle(10, PillTop, PillWidth, PillHeight)
            : new Rectangle(Width - 35, PillTop, PillWidth, PillHeight);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            bool hover = _hover && Enabled;
            Color border = !Enabled ? ThemeColors.Disabled : (hover ? ThemeColors.PinkHover : ThemeColors.Pink);
            Color fill;
            if (_checked)
                fill = !Enabled ? ThemeColors.Disabled : (hover ? ThemeColors.PinkHover : ThemeColors.Pink);
            else
                fill = hover ? ThemeColors.PinkUncheckedHoverFill : Color.Transparent;

            var ind = IndicatorRect;
            using (var path = GraphicsHelpers.RoundedRect(ind.X, ind.Y, ind.Width, ind.Height, PillRadius))
            {
                if (fill.A > 0)
                    using (var fb = new SolidBrush(fill)) g.FillPath(fb, path);
                using (var pen = new Pen(border, PenWidth)) g.DrawPath(pen, path);
            }

            int dy = Font.Height / 10;
            RectangleF textRect = TextOnRight
                ? new RectangleF(ind.Right + 6, dy, Math.Max(0, Width - ind.Right - 6), Height + dy)
                : new RectangleF(0, dy, ind.Right - 2, Height + dy);

            using (var sf = new StringFormat(StringFormat.GenericDefault))
            using (var fg = new SolidBrush(Enabled ? ForeColor : ThemeColors.Disabled))
            {
                sf.Alignment = StringAlignment.Near;           // text hugs the left edge of its box in both layouts
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(Text, Font, fg, textRect, sf);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            _checked = !_checked;
            Invalidate();
            Toggled?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) _hover = false;
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }
}
