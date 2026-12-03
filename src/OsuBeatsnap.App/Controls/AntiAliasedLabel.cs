using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// Label painted with <see cref="TextRenderingHint.ClearTypeGridFit"/> at (0,0)
    /// (original: AntiAliasedLabel). <see cref="RightAligned"/> pins the text to the right edge instead.
    /// </summary>
    internal sealed class AntiAliasedLabel : Label
    {
        public bool RightAligned { get; set; }

        public AntiAliasedLabel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            UseMnemonic = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var brush = new SolidBrush(Enabled ? ForeColor : ForeColor))
            using (var sf = new StringFormat(StringFormat.GenericDefault))
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                if (RightAligned)
                {
                    sf.Alignment = StringAlignment.Far;
                    g.DrawString(Text, Font, brush, new RectangleF(0, 0, Width, Height), sf);
                }
                else
                {
                    g.DrawString(Text, Font, brush, 0, 0, sf);
                }
            }
        }
    }
}
