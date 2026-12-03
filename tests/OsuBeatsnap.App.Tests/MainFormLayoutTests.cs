using System.Drawing;
using System.Windows.Forms;
using OsuBeatsnap.App;
using OsuBeatsnap.App.Controls;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Models;
using Xunit;

namespace OsuBeatsnap.App.Tests;

public class MainFormLayoutTests
{
    private static void WithForm(EditorSnapshot snapshot, bool expanded, System.Action<MainForm> body)
    {
        Sta.Run(() =>
        {
            using (var form = new MainForm())
            {
                form.ShowInTaskbar = false;
                form.Show();                       // Control.Visible reads false for children until the form is shown
                form.Render(snapshot);
                form.SetExtrasExpanded(expanded);
                Application.DoEvents();
                body(form);
            }
        });
    }

    [Theory]
    [InlineData(EditorState.Ready, false, 531)]
    [InlineData(EditorState.Ready, true, 633)]
    [InlineData(EditorState.NotReady, false, 493)]
    [InlineData(EditorState.NotReady, true, 595)]
    [InlineData(EditorState.GeneratingBeatmap, false, 531)]
    public void ClientSize_MatchesDocumentedHeights(EditorState state, bool expanded, int height)
    {
        var snap = state == EditorState.NotReady ? DemoData.NotReady() : DemoData.Ready() with { State = state };
        WithForm(snap, expanded, f => Assert.Equal(new Size(427, height), f.ClientSize));
    }

    [Fact]
    public void MoreDrawer_Adds102Pixels()
    {
        WithForm(DemoData.Ready(), false, f =>
        {
            int collapsed = f.ClientSize.Height;
            f.SetExtrasExpanded(true);
            Assert.Equal(collapsed + 102, f.ClientSize.Height);
            f.SetExtrasExpanded(false);
            Assert.Equal(collapsed, f.ClientSize.Height);
        });
    }

    [Fact]
    public void HpCsTracks_EndTwentyFivePixelsBeforeArOd()
    {
        WithForm(DemoData.Ready(), false, f =>
        {
            var hp = Sta.Field<OptionSlider>(f, "hpSlider");
            var cs = Sta.Field<OptionSlider>(f, "csSlider");
            var ar = Sta.Field<OptionSlider>(f, "arSlider");
            var od = Sta.Field<OptionSlider>(f, "odSlider");
            Assert.Equal(266, hp.Width);
            Assert.Equal(266, cs.Width);
            Assert.Equal(291, ar.Width);
            Assert.Equal(291, od.Width);
            Assert.Equal(hp.Left, ar.Left);
            Assert.Equal(25, ar.Right - hp.Right);
        });
    }

    [Fact]
    public void Render_ColorCodesStatsAgainstBaselines()
    {
        var snap = DemoData.Ready() with
        {
            OriginalHP = 5m, HP = 6m,           // higher  -> red
            OriginalCS = 4m, CS = 3m,           // lower   -> green
            OriginalAR = 9m, AR = 9m, ScaledAR = 9m, // equal -> neutral
            OriginalOD = 8m, OD = 11m, ScaledOD = 9m, // > 10 -> magenta
        };
        WithForm(snap, false, f =>
        {
            Assert.Equal(ThemeColors.AccentRed, Sta.Field<TextBox>(f, "hpDisplay").ForeColor);
            Assert.Equal(ThemeColors.Easier, Sta.Field<TextBox>(f, "csDisplay").ForeColor);
            Assert.Equal(ThemeColors.TextBoxFg, Sta.Field<TextBox>(f, "arDisplay").ForeColor);
            Assert.Equal(ThemeColors.OverTen, Sta.Field<TextBox>(f, "odDisplay").ForeColor);
        });
    }

    [Fact]
    public void ActionButtons_EnabledOnlyWhenReadyAndDifferent()
    {
        WithForm(DemoData.Ready() with { NewMapIsDifferent = true }, false, f =>
        {
            Assert.True(Sta.Field<OsuButton>(f, "generateMapButton").Enabled);
            Assert.True(Sta.Field<OsuButton>(f, "resetButton").Enabled);
        });
        WithForm(DemoData.Ready() with { NewMapIsDifferent = false }, false, f =>
        {
            Assert.False(Sta.Field<OsuButton>(f, "generateMapButton").Enabled);
            Assert.False(Sta.Field<OsuButton>(f, "resetButton").Enabled);
        });
        WithForm(DemoData.NotReady(), false, f =>
        {
            Assert.False(Sta.Field<OsuButton>(f, "generateMapButton").Enabled);
            Assert.True(Sta.Field<OsuButton>(f, "songsFolderButton").Visible);
        });
    }

    [Fact]
    public void Generating_ShowsWorkingText()
    {
        WithForm(DemoData.Generating(), false, f =>
            Assert.Equal("Working...", Sta.Field<OsuButton>(f, "generateMapButton").Text));
        WithForm(DemoData.Ready(), false, f =>
            Assert.Equal("Create Map", Sta.Field<OsuButton>(f, "generateMapButton").Text));
    }

    [Fact]
    public void PresetRow_VisibleOnlyWhenReady()
    {
        WithForm(DemoData.Ready(), false, f =>
        {
            foreach (var b in Sta.Field<OsuButton[]>(f, "profileButtons")) Assert.True(b.Visible);
            foreach (var b in Sta.Field<Button[]>(f, "saveButtons")) Assert.True(b.Visible);
            foreach (var b in Sta.Field<Button[]>(f, "renameButtons")) Assert.True(b.Visible);
            Assert.Equal("230 bpm", Sta.Field<OsuButton[]>(f, "profileButtons")[0].Text);
        });
        WithForm(DemoData.NotReady(), false, f =>
        {
            foreach (var b in Sta.Field<OsuButton[]>(f, "profileButtons")) Assert.False(b.Visible);
            foreach (var b in Sta.Field<Button[]>(f, "saveButtons")) Assert.False(b.Visible);
            foreach (var b in Sta.Field<Button[]>(f, "renameButtons")) Assert.False(b.Visible);
        });
    }

    [Fact]
    public void Rendering_DoesNotRaiseUserIntentEvents()
    {
        Sta.Run(() =>
        {
            using (var f = new MainForm())
            {
                int raised = 0;
                f.HpChanged += v => raised++;
                f.CsChanged += v => raised++;
                f.ArChanged += v => raised++;
                f.OdChanged += v => raised++;
                f.Render(DemoData.Ready());
                f.Render(DemoData.Ready() with { HP = 7m, AR = 9.5m });
                Assert.Equal(0, raised);
            }
        });
    }
}
