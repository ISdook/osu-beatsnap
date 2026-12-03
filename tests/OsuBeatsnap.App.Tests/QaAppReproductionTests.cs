using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OsuBeatsnap.App;
using OsuBeatsnap.App.Controls;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Platform.Windows.Detection;
using Xunit;

namespace OsuBeatsnap.App.Tests;

/// <summary>
/// Targeted WinForms visual parity, custom-control pixel, HotkeyForm OEM/close UX, and Windows probe tests.
/// </summary>
public sealed class QaAppReproductionTests
{
    [Fact]
    public void OptionSlider_MasksTrackInsideIdleHollowThumb()
    {
        Sta.Run(() =>
        {
            using var slider = new OptionSlider
            {
                Size = new Size(266, 22),
                MinValue = 0m,
                MaxValue = 10m,
                Value = 5m,
                BackColor = ThemeColors.FormBg,
                BodyColor = ThemeColors.TitleBar,
                FillNipple = false,
            };
            using var bmp = new Bitmap(slider.Width, slider.Height);
            slider.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            // At Value = 5 (midpoint X = 11 + 0.5 * (253 - 11) = 132, Y = 11), the center of the hollow thumb
            // MUST be FormBg (#262335), NOT the slider track BodyColor (#241B2F) bleeding through!
            Color center = bmp.GetPixel(132, 11);
            Assert.Equal(ThemeColors.FormBg.ToArgb(), center.ToArgb());
        });
    }

    [Fact]
    public void HotkeyForm_SupportsAllElevenOemPunctuationKeys_AndClosingPreservesReboundKeys()
    {
        // Original HotkeyForm.cs:55-65 maps all 11 OEM keys to their exact symbols:
        (Keys Key, string Display)[] oem =
        {
            (Keys.OemMinus, "-"),
            (Keys.Oemplus, "="),
            (Keys.OemOpenBrackets, "["),
            (Keys.OemCloseBrackets, "]"),
            (Keys.OemPipe, @"\"),
            (Keys.OemSemicolon, ";"),
            (Keys.OemQuotes, "'"),
            (Keys.Oemtilde, "`"),
            (Keys.Oemcomma, ","),
            (Keys.OemPeriod, "."),
            (Keys.OemQuestion, "/"),
        };

        foreach (var (k, display) in oem)
            Assert.Equal(display, HotkeyForm.KeyName((int)k));

        Sta.Run(() =>
        {
            int[] initial = { (int)Keys.X, (int)Keys.A, (int)Keys.S, (int)Keys.D, (int)Keys.F };
            using var form = new HotkeyForm(initial) { ShowInTaskbar = false };
            form.Show();

            var begin = typeof(HotkeyForm).GetMethod("BeginListening", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var processCmd = typeof(HotkeyForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;

            // Rebind Create Map to '[' (OemOpenBrackets)
            begin.Invoke(form, new object[] { 0 });
            var msg = new Message();
            processCmd.Invoke(form, new object[] { msg, Keys.OemOpenBrackets });
            Assert.Equal((int)Keys.OemOpenBrackets, form.SelectedKeys[0]);

            // Closing via Esc when not listening must NOT discard the rebound key (DialogResult.OK, not Cancel)
            processCmd.Invoke(form, new object[] { msg, Keys.Escape });
            Assert.Equal(DialogResult.OK, form.DialogResult);
        });
    }

    [Fact]
    public void MainForm_ReadyAndExpandedScreenshots_DoNotTruncateNewBpmOrChangePitch_AndAlignStatValues()
    {
        Sta.Run(() =>
        {
            using var form = new MainForm { ShowInTaskbar = false };
            form.TitleText = "osu!beatsnap";
            form.Show();
            form.Render(DemoData.Ready());
            form.SettleAnimations();
            Application.DoEvents();

            using (var bmp = form.CaptureBitmap())
            {
                // 1. "New BPM" label in middlePanel (Y 332..356): leftmost bright glyph pixel must start around X=18 (<= 21),
                //    and rightmost bright glyph pixel ("M") must reach >= 76 (previously clipped at "New BP" X=27..75).
                (int minX, int maxX, _, _) = BrightBounds(bmp, 5, 332, 88, 356, 200);
                Assert.InRange(minX, 16, 21);
                Assert.InRange(maxX, 76, 84);

                // 2. HP value "5" (X 50..86, Y 155..180): top pixel must align with gui.png [163..173], not 3px too high (160).
                (_, _, int hpMinY, int hpMaxY) = BrightBounds(bmp, 50, 155, 86, 180, 250);
                Assert.InRange(hpMinY, 162, 165);
                Assert.InRange(hpMaxY, 172, 175);

                // 3. Idle HP slider thumb center (225, 168) must be FormBg (#262335), not TitleBar (#241B2F).
                Assert.Equal(ThemeColors.FormBg.ToArgb(), bmp.GetPixel(225, 168).ToArgb());
            }

            // 4. Expand More! drawer and verify "Change pitch" has its trailing "h" intact beyond X = 128!
            form.SetExtrasExpanded(true);
            Application.DoEvents();
            using (var exp = form.CaptureBitmap())
            {
                // Extras drawer starts at Y = 450; "Change pitch" row is around Y = 459..483, X = 38..150.
                // Without the trailing 'h' ("Change pitc"), maxX stopped at 118; full "Change pitch" extends to 126.
                (_, int cpMaxX, _, _) = BrightBounds(exp, 38, 458, 160, 484, 200);
                Assert.InRange(cpMaxX, 123, 134);
            }
        });
    }

#if !SANDBOX_STUBS
    [Fact]
    public void OsuMemoryProbe_ConstructsAndDisposesCleanlyOnWindows()
    {
        using var probe = new OsuMemoryProbe();
        // Whether osu! is running or not, neither FindProcess nor ReadMemory may throw.
        _ = probe.FindProcess();
        _ = probe.ReadMemory();
    }
#endif

    private static (int MinX, int MaxX, int MinY, int MaxY) BrightBounds(Bitmap bmp, int x0, int y0, int x1, int y1, int minSum)
    {
        int minX = 9999, maxX = -1, minY = 9999, maxY = -1;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Color c = bmp.GetPixel(x, y);
                if (c.R + c.G + c.B >= minSum)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        return (minX, maxX, minY, maxY);
    }
}
