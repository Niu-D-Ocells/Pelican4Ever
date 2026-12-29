using Pelican4Ever.Core.Server;
using Xunit;

namespace Pelican4Ever.Tests;

public class DrawBoundEventPolicyTests
{
    private const string QiPlane = "StardewValley.Events.QiPlaneEvent";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Headless_AlwaysSkips_WithoutAskingWhetherItRenders(bool rendering)
        => Assert.Equal(DrawBoundEventAction.SkipHeadless, DrawBoundEventPolicy.Decide(HostMode.Headless, QiPlane, rendering));

    [Theory]
    [InlineData(HostMode.Human)]
    [InlineData(HostMode.Agent)]
    public void HumanAndAgent_DeliverOnlyWhenActuallyRendering(HostMode mode)
    {
        Assert.Equal(DrawBoundEventAction.Deliver, DrawBoundEventPolicy.Decide(mode, QiPlane, isRendering: true));
        Assert.Equal(DrawBoundEventAction.SkipNotRendering, DrawBoundEventPolicy.Decide(mode, QiPlane, isRendering: false));
    }

    [Theory]
    [InlineData("StardewValley.Events.WorldChangeEvent")]
    [InlineData("StardewValley.Events.SoundInTheNightEvent")]
    [InlineData("StardewValley.Events.FairyEvent")]
    [InlineData("StardewValley.Events.WitchEvent")]
    [InlineData(null)]
    public void EventsThatAdvanceWithoutDrawing_AreNeverSkipped(string? type)
    {
        foreach (HostMode mode in new[] { HostMode.Human, HostMode.Agent, HostMode.Headless })
            Assert.Equal(DrawBoundEventAction.Deliver, DrawBoundEventPolicy.Decide(mode, type, isRendering: false));
    }

    [Fact]
    public void Rendering_IsMeasuredByRecentFrames_AndToleratesSlowDrawing()
    {
        Assert.True(DrawBoundEventPolicy.IsRendering(0));
        Assert.True(DrawBoundEventPolicy.IsRendering(30));
        Assert.False(DrawBoundEventPolicy.IsRendering(DrawBoundEventPolicy.NotRenderingAfterTicks));
        Assert.False(DrawBoundEventPolicy.IsRendering(int.MaxValue));
    }
}
