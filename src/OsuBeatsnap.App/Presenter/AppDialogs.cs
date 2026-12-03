using System.Media;
using System.Windows.Forms;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Export;

namespace OsuBeatsnap.App.Presenter
{
    /// <summary>Message boxes the presenter and the Create Map flow need; replaceable in tests.</summary>
    internal interface IAppDialogs : IUserNotifier
    {
        void ShowInfo(string title, string message);

        /// <summary>How a difficulty for an osu!lazer map should be delivered (same set via "Edit externally", or its own set).</summary>
        Forms.LazerTargetChoice AskLazerTarget();
    }

    internal sealed class MessageBoxDialogs : IAppDialogs
    {
        private readonly IWin32Window? _owner;

        public MessageBoxDialogs(IWin32Window? owner) => _owner = owner;

        public void ShowHighArOdNotice()
            => Show("osu!beatsnap",
                "This map has an AR or OD above 10.\n\n" +
                "osu! cannot show values above 10 without DoubleTime, so the map and its audio are generated 1.5x slower " +
                "(the file is marked \"withDT\"). Add the DoubleTime mod when you play it to get the speed and AR/OD you asked for.\n\n" +
                "This notice is only shown once.", MessageBoxIcon.Information);

        public void ShowError(string title, string message) => Show(title, message, MessageBoxIcon.Error);

        public void ShowInfo(string title, string message) => Show(title, message, MessageBoxIcon.Information);

        public Forms.LazerTargetChoice AskLazerTarget()
        {
            using (var form = new Forms.LazerTargetForm())
            {
                var result = _owner != null ? form.ShowDialog(_owner) : form.ShowDialog();
                return result == DialogResult.OK ? form.Choice : Forms.LazerTargetChoice.Cancel;
            }
        }

        private void Show(string title, string message, MessageBoxIcon icon)
        {
            if (_owner != null) MessageBox.Show(_owner, message, title, MessageBoxButtons.OK, icon);
            else MessageBox.Show(message, title, MessageBoxButtons.OK, icon);
        }
    }

    internal interface IHotkeySound
    {
        void Play();
    }

    /// <summary>Plays the embedded <c>hotkey.wav</c> confirmation sound (asynchronously, so the hotkey never blocks).</summary>
    internal sealed class HotkeySound : IHotkeySound, System.IDisposable
    {
        private SoundPlayer? _player;

        public void Play()
        {
            try
            {
                if (_player == null)
                {
                    _player = new SoundPlayer(Assets.Open("hotkey.wav"));
                    _player.Load();
                }
                _player.Play();
            }
            catch (System.Exception ex) when (ex is System.InvalidOperationException || ex is System.IO.IOException || ex is System.TimeoutException || ex is System.IO.FileNotFoundException)
            {
                // no audio device / unsupported wav: the hotkey itself still worked
            }
        }

        public void Dispose() => _player?.Dispose();
    }
}
