using System.Linq;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class BridgeRetouchesTests
    {
        private static readonly string[] AllowedLayers = { "Back", "Buildings", "Buildings2", "Front", "AlwaysFront2", "AlwaysFront3" };

        [Fact]
        public void Retouches_StayInsideBridgeMapAndUseKnownLayers()
        {
            PlazaLocation bridge = HostPlazaLayout.Find("Pelican4Ever_Bridge_1", HostPlazaLayout.BaseFarmSlotCount)!;
            foreach (BridgeRetouch r in BridgeRetouches.All)
            {
                Assert.InRange(r.X, 0, bridge.Width - 1);
                Assert.InRange(r.Y, 0, bridge.Height - 1);
                Assert.Contains(r.Layer, AllowedLayers);
                Assert.True(r.TileIndex >= 0);
            }
        }

        /// <summary>La hoja <c>Paths</c> son marcadores de datos: en una capa que se dibuja, el jugador ve el icono (issue #49).</summary>
        [Fact]
        public void Retouches_NeverDrawPathsMarkers()
        {
            Assert.DoesNotContain(BridgeRetouches.All, r => string.Equals(r.TileSheetId, "Paths", System.StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void GrassAtFormerRock_HasNoBlockingRetouch()
        {
            Assert.Contains(new BridgeRetouch("Back", 16, 13, 175), BridgeRetouches.Common);
            Assert.DoesNotContain(BridgeRetouches.All, tile => tile.X == 16 && tile.Y == 13
                && tile.Layer is "Buildings" or "Buildings2");
        }

        [Fact]
        public void WestCanopy_MatchesSealedBridge()
        {
            for (int y = 25; y <= 26; y++)
                for (int x = 0; x <= 1; x++)
                    Assert.Contains(new BridgeRetouch("AlwaysFront3", x, y, 783 + x + 32 * (y - 25), "spring_town"), BridgeRetouches.Common);
        }

        [Fact]
        public void Retouches_DoNotRepeatTheSameTile()
        {
            var all = BridgeRetouches.All.ToList();
            Assert.Equal(all.Count, all.Select(r => (r.Layer, r.X, r.Y)).Distinct().Count());
        }

        [Fact]
        public void Retouches_DoNotOverlapPortalsMailboxesOrMinecart()
        {
            PlazaLocation bridge = HostPlazaLayout.Find("Pelican4Ever_Bridge_1", HostPlazaLayout.BaseFarmSlotCount)!;
            foreach (BridgeRetouch r in BridgeRetouches.All)
            {
                bool isNorthPortal = (r.X == 8 || r.X == 9 || r.X == 25 || r.X == 26) && r.Y <= 2;
                bool isSouthPortal = (r.X == 8 || r.X == 9 || r.X == 25 || r.X == 26) && r.Y >= bridge.Height - 3;
                bool isMailbox = (r.X == 7 || r.X == 24) && (r.Y == 1 || r.Y == 2 || r.Y == 26 || r.Y == 27);
                bool isMinecart = r.X == MinecartPlazaLogic.BridgeMinecartTileX
                    && (r.Y == MinecartPlazaLogic.BridgeMinecartTileY || r.Y == MinecartPlazaLogic.BridgeArrivalTileY);

                Assert.False(isNorthPortal, $"Retoque ({r.Layer}, {r.X}, {r.Y}) solapa portal norte.");
                Assert.False(isSouthPortal, $"Retoque ({r.Layer}, {r.X}, {r.Y}) solapa portal sur.");
                Assert.False(isMailbox, $"Retoque ({r.Layer}, {r.X}, {r.Y}) solapa buzón.");
                Assert.False(isMinecart, $"Retoque ({r.Layer}, {r.X}, {r.Y}) solapa vagoneta.");
            }
        }

        [Fact]
        public void EastPassageCanopy_OnlyAppliesWhenEastPassageIsActive()
        {
            Assert.Equal(BridgeRetouches.Common.Count, BridgeRetouches.For(eastPassageActive: false).Count());
            Assert.Equal(
                BridgeRetouches.Common.Count + BridgeRetouches.EastPassageCanopy.Count,
                BridgeRetouches.For(eastPassageActive: true).Count());
        }
    }
}
