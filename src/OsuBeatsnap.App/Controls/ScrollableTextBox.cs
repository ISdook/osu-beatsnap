using System;
using System.Globalization;
using System.Windows.Forms;

namespace OsuBeatsnap.App.Controls
{
    /// <summary>
    /// TextBox whose mouse wheel steps the integer value to the next multiple of <see cref="ScrollValue"/> (5)
    /// and immediately commits via <see cref="Control.OnLeave"/> (original: ScrollableTextBox, §3.4 D).
    /// </summary>
    internal class ScrollableTextBox : TextBox
    {
        public int ScrollValue { get; set; } = 5;

        /// <summary>Raised when the user presses Space inside the box (hidden shortcut: toggles the BPM lock).</summary>
        public event EventHandler? SpacePressed;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (int.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && ScrollValue > 0)
            {
                int remainder = ((value % ScrollValue) + ScrollValue) % ScrollValue;
                int next;
                if (e.Delta > 0)
                    next = value - remainder + ScrollValue;           // next multiple above
                else
                    next = remainder == 0 ? value - ScrollValue : value - remainder; // next multiple below
                if (next < 1) next = 1;
                Text = next.ToString(CultureInfo.InvariantCulture);
                OnLeave(EventArgs.Empty);
            }
            if (e is HandledMouseEventArgs h) h.Handled = true;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (e.KeyChar == ' ')
            {
                e.Handled = true;
                SpacePressed?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (e.KeyChar == (char)Keys.Enter)
            {
                e.Handled = true; // suppress the Windows "ding"
                return;
            }
            base.OnKeyPress(e);
        }
    }
}
