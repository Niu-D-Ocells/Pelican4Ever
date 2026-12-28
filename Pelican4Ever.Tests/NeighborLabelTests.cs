using Pelican4Ever.Core.Players;
using Xunit;

namespace Pelican4Ever.Tests;

public class NeighborLabelTests
{
    [Theory]
    [InlineData(2, true, true, false, false, true)]
    [InlineData(1, true, true, false, false, false)]
    [InlineData(2, false, true, false, false, false)]
    [InlineData(2, true, false, false, false, false)]
    [InlineData(2, true, true, true, false, false)]
    [InlineData(2, true, true, false, true, false)]
    public void Filters(long other, bool sameMap, bool onScreen, bool hidden, bool inEvent, bool expected)
        => Assert.Equal(expected, NeighborLabel.Visible(1, other, sameMap, onScreen, hidden, inEvent));

    [Fact]
    public void KeepsWholeGraphemes()
    {
        Assert.Equal("Iñés 林", NeighborLabel.Shorten("Iñés 林"));
        Assert.Equal("1234567890123456n\u0303…", NeighborLabel.Shorten("1234567890123456n\u0303ab"));
    }
}
