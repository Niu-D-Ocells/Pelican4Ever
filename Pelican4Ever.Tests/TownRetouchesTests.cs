using System.Linq;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class TownRetouchesTests
    {
        private static readonly string[] AllowedLayers = { "Back", "Buildings", "Buildings2", "Paths", "Front", "AlwaysFront" };

        [Fact]
        public void Retouches_StayInsideTownMapAndUseKnownLayers()
        {
            foreach (TownRetouch r in TownRetouches.All)
            {
                Assert.InRange(r.X, 0, 129);
                Assert.InRange(r.Y, 0, 109);
                Assert.Contains(r.Layer, AllowedLayers);
                if (r.TileIndex.HasValue)
                    Assert.True(r.TileIndex.Value >= 0);
            }
        }

        [Fact]
        public void Retouches_DoNotRepeatTheSameTile()
        {
            var all = TownRetouches.All.ToList();
            Assert.Equal(all.Count, all.Select(r => (r.Layer, r.X, r.Y)).Distinct().Count());
        }

        [Fact]
        public void Retouches_KeepEastGateCorridorsFreeOfBlockingBuildings()
        {
            int blacksmithEnd = HostPlazaLayout.TownEastBlacksmithGateFirstRow + HostPlazaLayout.TownEastBlacksmithGateRowCount;
            int museumEnd = HostPlazaLayout.TownEastMuseumGateFirstRow + HostPlazaLayout.TownEastMuseumGateRowCount;

            foreach (TownRetouch r in TownRetouches.All)
            {
                if (!string.Equals(r.Layer, "Buildings", System.StringComparison.Ordinal) || r.X < 111)
                    continue;

                bool inBlacksmithCorridor = r.Y >= HostPlazaLayout.TownEastBlacksmithGateFirstRow && r.Y < blacksmithEnd;
                bool inMuseumCorridor = r.Y >= HostPlazaLayout.TownEastMuseumGateFirstRow && r.Y < museumEnd;

                if (inBlacksmithCorridor || inMuseumCorridor)
                {
                    Assert.Null(r.TileIndex);
                }
            }
        }
    }
}
