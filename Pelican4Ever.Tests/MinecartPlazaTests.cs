using Pelican4Ever.Core.Config;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class MinecartPlazaTests
    {
        [Theory]
        [InlineData(1, false)]
        [InlineData(4, false)]
        [InlineData(5, true)]
        [InlineData(16, true)]
        public void ShouldIncludePlazaDestination_RequiresAtLeastOneBridge(int farmSlotCount, bool expected)
        {
            Assert.Equal(expected, MinecartPlazaLogic.ShouldIncludePlazaDestination(farmSlotCount));
        }

        [Fact]
        public void GetBridgeMinecartAction_ExcludesCurrentBridgeFromDestinationMenu()
        {
            Assert.Equal(
                "MinecartTransport Default Pelican4Ever_Plaza",
                MinecartPlazaLogic.GetBridgeMinecartAction("Pelican4Ever_Bridge_1"));
            Assert.Equal(
                "MinecartTransport Default Pelican4Ever_Bridge_2",
                MinecartPlazaLogic.GetBridgeMinecartAction("Pelican4Ever_Bridge_2"));
            Assert.Equal(
                "MinecartTransport Default Pelican4Ever_Bridge_3",
                MinecartPlazaLogic.GetBridgeMinecartAction("Pelican4Ever_Bridge_3"));
            Assert.Equal(
                "MinecartTransport Default Pelican4Ever_Bridge_4",
                MinecartPlazaLogic.GetBridgeMinecartAction("Pelican4Ever_Bridge_4"));
        }

        [Theory]
        [InlineData(4, 0)]
        [InlineData(8, 1)]
        [InlineData(9, 2)]
        [InlineData(16, 3)]
        [InlineData(32, 7)]
        [InlineData(64, 15)]
        public void GetActiveMinecartDestinations_IncludesEveryActiveBridge(int farmSlotCount, int expectedCount)
        {
            var destinations = MinecartPlazaLogic.GetActiveMinecartDestinations(farmSlotCount);

            Assert.Equal(expectedCount, destinations.Count);
            if (expectedCount > 0)
            {
                Assert.Equal(MinecartPlazaLogic.PlazaDestinationId, destinations[0].DestinationId);
                Assert.Equal(1, destinations[0].BridgeNumber);
            }

            for (int i = 1; i < destinations.Count; i++)
            {
                Assert.Equal(i + 1, destinations[i].BridgeNumber);
                Assert.Equal(HostPlazaLayout.BridgeName(i + 1), destinations[i].DestinationId);
            }
        }

        [Fact]
        public void ServerConfig_BypassMinecartUnlockRequirement_DefaultsToFalse()
        {
            var cfg = new ServerConfig();
            Assert.False(cfg.BypassMinecartUnlockRequirement);
        }

        [Theory]
        [InlineData("Pelican4Ever_Bridge_1", 16, true)]
        [InlineData("pelican4ever_bridge_3", 16, true)]
        [InlineData("Pelican4Ever_Bridge_4", 16, false)]
        [InlineData("Pelican4Ever_Bridge_4", 32, true)]
        [InlineData("Pelican4Ever_Bridge_7", 32, true)]
        [InlineData("Pelican4Ever_Bridge_8", 32, false)]
        [InlineData("Pelican4Ever_Bridge_15", 64, true)]
        [InlineData("Town", 32, false)]
        [InlineData("", 32, false)]
        [InlineData(null, 32, false)]
        public void ShouldEnsureClientBridgeLocation_MatchesActiveChain(string? locationName, int farmSlotCount, bool expected)
        {
            Assert.Equal(expected, MinecartPlazaLogic.ShouldEnsureClientBridgeLocation(locationName, farmSlotCount));
        }
    }
}
