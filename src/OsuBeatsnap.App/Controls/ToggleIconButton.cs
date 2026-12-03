using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Lock / unlock toggle (original: ToggleIconButton, §3.4 C): a 10x10 icon centred in a 20x20 square, with a
    /// circular highlight ARGB(32,255,255,255) when checked or hovered (ARGB(32,0,0,0) while pressed and unchecked).
    /// </summary>
    internal sealed class ToggleIconButton : Control
    {
        private const int SquareSize = 20;
        private const int IconSize = 10;
        private const int CircleDiameter = 19;

        private bool _checked;
        private bool _hover;
        private bool _down;
        private Bitmap? _checkedImage;
        private Bitmap? _uncheckedImage;

        public event EventHandler? Toggled;

        public Bitmap? CheckedImage
        {
            get => _checkedImage;
            set { _checkedImage = value; Invalidate(); }
        }

        public Bitmap? UncheckedImage
        {
            get => _uncheckedImage;
            set { _uncheckedImage = value; Invalidate(); }
        }

        public bool Checked
        {
            get => _checked;
            set { if (_checked == value) return; _checked = value; Invalidate(); }
        }

        public ToggleIconButton()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Cursor = Cursors.Hand;
            Size = new Size(20, 21);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            bool hover = _hover && Enabled;
            Color? highlight = null;
            if (_down && !_checked && Enabled) highlight = ThemeColors.LockPressed;
            else if (_checked || hover) highlight = ThemeColors.LockHighlight;

            // The circle is centred inside the 20x20 square, which is centred in the control.
            int sqX = (Width - SquareSize) / 2;
            int sqY = (Height - SquareSize) / 2;

            if (highlight.HasValue)
            {
                using (var b = new SolidBrush(highlight.Value))
                    g.FillEllipse(b, sqX + 0.5f, sqY + 0.5f, CircleDiameter, CircleDiameter);
            }

            var img = _checked ? _checkedImage : _uncheckedImage;
            if (img != null)
            {
                var dest = new Rectangle(sqX + (SquareSize - IconSize) / 2, sqY + (SquareSize - IconSize) / 2, IconSize, IconSize);
                if (Enabled)
                {
                    g.DrawImage(img, dest);
                }
                else
                {
                    using (var ia = new ImageAttributes())
                    {
                        var cm = new ColorMatrix { Matrix33 = 0.5f };
                        ia.SetColorMatrix(cm);
                        g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                    }
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }

        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); }
            base.OnMouseDown(e); // (the original mistakenly called base.OnMouseLeave here)
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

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
            if (!Enabled) { _hover = false; _down = false; }
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }
}
