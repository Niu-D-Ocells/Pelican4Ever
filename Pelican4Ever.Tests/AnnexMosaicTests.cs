using System;
using System.Collections.Generic;
using System.Linq;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class AnnexMosaicTests
    {
        private static readonly AnnexSide[] Sides = { AnnexSide.North, AnnexSide.East, AnnexSide.South };

        [Fact]
        public void EveryAnnexHasAMosaicBasedOnItsOwnFarmMap()
        {
            foreach (AnnexTemplate template in AnnexTemplateCatalog.Templates.Values)
            {
                foreach (AnnexSide side in Sides)
                {
                    AnnexMosaic mosaic = AnnexMosaic.For(template.Id, side);
                    Assert.Contains(template.SourceVanillaMap, mosaic.SourceMaps.Select(m => "Maps/" + m));
                }
            }

            Assert.Equal(AnnexTemplateCatalog.Templates.Count * Sides.Length, AnnexMosaic.All.Count);
        }

        [Fact]
        public void Mosaics_ReadOnlyInsideTheVanillaFarms()
        {
            Dictionary<string, VanillaExitPassage> farms = AnnexTemplateCatalog.Templates.Values
                .ToDictionary(t => t.SourceVanillaMap, t => VanillaFarmExitTable.Table[t.Id]);

            foreach ((string name, AnnexMosaic mosaic) in AnnexMosaic.All)
            {
                for (int x = 0; x < AnnexMosaic.Width; x++)
                {
                    for (int y = 0; y < AnnexMosaic.Height; y++)
                    {
                        AnnexMosaicSource cell = mosaic[x, y];
                        Assert.True(x + cell.OffsetX >= 0 && y + cell.OffsetY >= 0, $"{name} ({x}, {y})");
                        if (farms.TryGetValue(cell.MapAsset, out VanillaExitPassage? farm))
                            Assert.True(x + cell.OffsetX < farm.MapWidth && y + cell.OffsetY < farm.MapHeight, $"{name} ({x}, {y})");
                    }
                }
            }
        }

        [Fact]
        public void HandPlacedTiles_StayInsideTheMapAndInDrawnLayers()
        {
            string[] layers = { "Back", "Buildings", "Front", "AlwaysFront" };
            foreach ((string name, AnnexMosaic mosaic) in AnnexMosaic.All)
            {
                Assert.All(mosaic.Tiles, t =>
                {
                    Assert.Contains(t.Layer, layers);
                    Assert.InRange(t.X, 0, AnnexMosaic.Width - 1);
                    Assert.InRange(t.Y, 0, AnnexMosaic.Height - 1);
                    Assert.False(t.Layer == "Back" && t.Sheet == null, $"{name}: suelo vacío en ({t.X}, {t.Y})");
                });
                Assert.Equal(mosaic.Tiles.Count, mosaic.Tiles.Select(t => (t.Layer, t.X, t.Y)).Distinct().Count());
            }
        }

        [Fact]
        public void Parse_RejectsRowsAndPlansOfTheWrongSize()
        {
            Assert.Throws<FormatException>(() => AnnexMosaic.Parse("@ X_North\ns Farm 0 0\nr 0*39\n"));
            Assert.Throws<FormatException>(() => AnnexMosaic.Parse("@ X_North\ns Farm 0 0\nr 0*40\n"));
        }

        [Fact]
        public void For_UnknownTemplate_Throws()
        {
            Assert.Throws<KeyNotFoundException>(() => AnnexMosaic.For("NoExiste", AnnexSide.North));
        }
    }
}
