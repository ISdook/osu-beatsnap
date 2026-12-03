using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App.Controls;
using OsuBeatsnap.App.Theme;
using Xunit;

namespace OsuBeatsnap.App.Tests;

public class ControlTests
{
    [Fact]
    public void ControlPaintDark_SteelBlue_MatchesReferenceShade()
    {
        // ControlPaint.Dark(SteelBlue, 0.01f) is the darkest triangle shade of the blue Reset button (~#2F5677).
        Color c = GraphicsHelpers.ControlPaintDark(Color.SteelBlue, 0.01f);
        Assert.InRange((int)c.R, 0x2F - 2, 0x2F + 2);
        Assert.InRange((int)c.G, 0x56 - 2, 0x56 + 2);
        Assert.InRange((int)c.B, 0x77 - 2, 0x77 + 2);
    }

    [Fact]
    public void ControlPaintLight_IsBrighterThanDark()
    {
        Color d = GraphicsHelpers.ControlPaintDark(ThemeColors.PresetPurple, 0.01f);
        Color l = GraphicsHelpers.ControlPaintLight(ThemeColors.PresetPurple, 0.01f);
        Assert.True(l.GetBrightness() > d.GetBrightness());
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(2.0f)]
    [InlineData(2.7f)]
    [InlineData(4.0f)]
    [InlineData(5.3f)]
    [InlineData(6.5f)]
    public void DifficultyColor_BandsStartAtDocumentedThresholds(float stars)
    {
        Color below = ThemeColors.GetDifficultyColor(stars - 0.01f);
        Color at = ThemeColors.GetDifficultyColor(stars);
        if (stars > 1.5f) Assert.NotEqual(below, at); else Assert.Equal(ThemeColors.StarEasy, at);
    }

    [Fact]
    public void Lerp_ClampsAndInterpolates()
    {
        Assert.Equal(ThemeColors.SaveFlashEnd, ThemeColors.Lerp(ThemeColors.SaveFlashEnd, ThemeColors.SaveFlashStart, -1f));
        Assert.Equal(ThemeColors.SaveFlashStart, ThemeColors.Lerp(ThemeColors.SaveFlashEnd, ThemeColors.SaveFlashStart, 2f));
        Color mid = ThemeColors.Lerp(Color.Black, Color.White, 0.5f);
        Assert.Equal(127, mid.R);
    }

    [Fact]
    public void OptionSlider_SetValueClampsAndNeverRaisesScroll()
    {
        Sta.Run(() =>
        {
            using (var s = new OptionSlider { MinValue = 0m, MaxValue = 10m, Increment = 0.1m, Width = 266, Height = 22 })
            {
                int raised = 0;
                s.Scroll += (a, b) => raised++;
                s.Value = 11.05m;
                Assert.Equal(10m, s.Value);
                s.Value = -3m;
                Assert.Equal(0m, s.Value);
                s.Value = 4.4m;
                Assert.Equal(4.4m, s.Value);
                Assert.Equal(0, raised);
            }
        });
    }

    [Fact]
    public void OsuCheckBox_ToggledEventIsUserOnly()
    {
        Sta.Run(() =>
        {
            using (var c = new OsuCheckBox { Width = 120, Height = 23, Text = "Scale AR" })
            {
                int raised = 0;
                c.Toggled += (a, b) => raised++;
                c.Checked = true;
                c.Checked = false;
                Assert.Equal(0, raised);
            }
        });
    }

    [Fact]
    public void ToggleIconButton_ToggledEventIsUserOnly()
    {
        Sta.Run(() =>
        {
            using (var c = new ToggleIconButton { Width = 20, Height = 20 })
            {
                int raised = 0;
                c.Toggled += (a, b) => raised++;
                c.Checked = true;
                Assert.True(c.Checked);
                Assert.Equal(0, raised);
            }
        });
    }
}
