using System.Collections.Generic;
using System.Linq;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public sealed class PlazaCatalogFormatterTests
    {
        [Theory]
        [InlineData("Farm", "Granja principal")]
        [InlineData("farm", "Granja principal")]
        [InlineData("Pelican4Ever_Bridge_1", "Puente Oeste")]
        [InlineData("Pelican4Ever_Bridge_2", "Puente Oeste Lejano")]
        [InlineData("Pelican4Ever_Bridge_3", "Puente Oeste Exterior")]
        [InlineData("Pelican4Ever_Bridge_4", "Puente Este (Herrería)")]
        [InlineData("Pelican4Ever_Bridge_5", "Puente Este (Museo)")]
        [InlineData("Pelican4Ever_Bridge_6", "Puente Este Lejano (Herrería)")]
        [InlineData("Pelican4Ever_Bridge_15", "Puente Este Extremo (Museo)")]
        [InlineData("Town", "Town")]
        [InlineData("", "Granja principal")]
        [InlineData(null, "Granja principal")]
        public void GetLocationDisplayName_ReturnsFriendlyName(string? location, string expected)
        {
            string actual = PlazaCatalogFormatter.GetLocationDisplayName(location);
            Assert.Equal(expected, actual);
        }

        [Fact]
        public void ExtractSlotNumber_ParsesCorrectly()
        {
            Assert.Equal(1, PlazaCatalogFormatter.ExtractSlotNumber("Pelican4Ever_Farm_01"));
            Assert.Equal(8, PlazaCatalogFormatter.ExtractSlotNumber("Pelican4Ever_Farm_08"));
            Assert.Equal(16, PlazaCatalogFormatter.ExtractSlotNumber("Pelican4Ever_Farm_16"));
            Assert.Equal(int.MaxValue, PlazaCatalogFormatter.ExtractSlotNumber("Invalid"));
            Assert.Equal(int.MaxValue, PlazaCatalogFormatter.ExtractSlotNumber(""));
        }

        [Theory]
        [InlineData("Pelican4Ever_Farm_05", "Pelican4Ever_Bridge_1", 6, true)]
        [InlineData("Pelican4Ever_Farm_06", "Pelican4Ever_Bridge_1", 6, true)]
        [InlineData("Pelican4Ever_Farm_07", "Pelican4Ever_Bridge_1", 6, false)]
        [InlineData("Pelican4Ever_Farm_08", "Pelican4Ever_Bridge_1", 6, false)]
        [InlineData("Pelican4Ever_Farm_05", "Pelican4Ever_Bridge_1", 4, false)]
        [InlineData("Pelican4Ever_Farm_01", "Farm", 4, true)]
        public void IsDoorActive_RespectsIntermediateFarmSlotCount(
            string defaultSlotId,
            string locationName,
            int farmSlotCount,
            bool expectedActive)
        {
            Assert.Equal(expectedActive, PlazaCatalogFormatter.IsDoorActive(defaultSlotId, locationName, farmSlotCount));
        }

        [Theory]
        [InlineData(4, 4, 4, 0, 0, 0)]
        [InlineData(6, 6, 4, 2, 0, 0)]
        [InlineData(8, 8, 4, 4, 0, 0)]
        [InlineData(12, 12, 4, 4, 4, 0)]
        [InlineData(16, 16, 4, 4, 4, 4)]
        public void FilterActiveDoors_FiltersByFarmSlotCount(
            int slotCount,
            int expectedTotal,
            int expectedFarm,
            int expectedBridge1,
            int expectedBridge2,
            int expectedBridge3)
        {
            var allDoors = DoorCatalogFixture.LoadDoorSpecs();
            var active = PlazaCatalogFormatter.FilterActiveDoors(allDoors, slotCount);

            Assert.Equal(expectedTotal, active.Count);
            Assert.Equal(expectedFarm, active.Count(d => d.LocationName == "Farm"));
            Assert.Equal(expectedBridge1, active.Count(d => d.LocationName == "Pelican4Ever_Bridge_1"));
            Assert.Equal(expectedBridge2, active.Count(d => d.LocationName == "Pelican4Ever_Bridge_2"));
            Assert.Equal(expectedBridge3, active.Count(d => d.LocationName == "Pelican4Ever_Bridge_3"));
        }

        [Fact]
        public void FormatChatLine_FormatsFreeAndClaimedCorrectly()
        {
            var freeEntry = new CatalogEntry(
                DoorId: "Farm_Portal_05",
                LocationName: "Pelican4Ever_Bridge_1",
                LocationDisplayName: "Puente Oeste",
                TileX: 8,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_05",
                Description: "Granja 5, al noroeste del Puente Oeste",
                IsClaimed: false,
                OwnerName: null,
                FarmType: null
            );

            string freeText = PlazaCatalogFormatter.FormatChatLine(freeEntry);
            Assert.Equal("Libre: Granja 5, al noroeste del Puente Oeste", freeText);

            var claimedEntry = new CatalogEntry(
                DoorId: "Farm_Portal_01",
                LocationName: "Farm",
                LocationDisplayName: "Granja principal",
                TileX: 18,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_01",
                Description: "Granja 1, al noroeste de la Granja principal",
                IsClaimed: true,
                OwnerName: "Alex",
                FarmType: "Standard"
            );

            string claimedText = PlazaCatalogFormatter.FormatChatLine(claimedEntry);
            Assert.Equal("Granja de Alex: Granja principal", claimedText);

            CatalogEntry sharedEntry = claimedEntry with { OwnerName = "Polvorón", TenantName = "Aion" };
            Assert.Equal("Granja de Polvorón + Aion (inquilino): Granja principal", PlazaCatalogFormatter.FormatChatLine(sharedEntry));
        }

        [Fact]
        public void FormatChatSummary_ShowsTenantOnSharedFarmAndLeavesSoloFarmsUnchanged()
        {
            var shared = new CatalogEntry(
                DoorId: "Farm_Portal_06",
                LocationName: "Pelican4Ever_Bridge_1",
                LocationDisplayName: "Granja principal",
                TileX: 62,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_06",
                Description: "Granja 6",
                IsClaimed: true,
                OwnerName: "Polvorón",
                FarmType: "Foraging")
            {
                TenantName = "Aion"
            };
            var solo = new CatalogEntry(
                DoorId: "Farm_Portal_01",
                LocationName: "Farm",
                LocationDisplayName: "Puente Oeste",
                TileX: 18,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_01",
                Description: "Granja 1",
                IsClaimed: true,
                OwnerName: "Alex",
                FarmType: null);

            IReadOnlyList<string> lines = PlazaCatalogFormatter.FormatChatSummary(new[] { shared, solo });

            Assert.Contains("Polvorón + Aion (inquilino), Granja forestal - Granja principal", lines);
            Assert.Contains("Alex - Puente Oeste", lines);
            Assert.DoesNotContain(lines, l => l.Contains("Alex (inquilino)"));
        }

        [Fact]
        public void BuildCatalogEntries_CarriesTenantNameFromLookup()
        {
            DoorSpec door = PlazaCatalogFormatter.FilterActiveDoors(DoorCatalogFixture.LoadDoorSpecs(), 4).First();
            IReadOnlyList<CatalogEntry> entries = PlazaCatalogFormatter.BuildCatalogEntries(
                new[] { door },
                4,
                _ => (true, "Polvorón", "Aion", "Foraging", "Granja"));

            Assert.Single(entries);
            Assert.Equal("Polvorón", entries[0].OwnerName);
            Assert.Equal("Aion", entries[0].TenantName);
            Assert.Equal("Foraging", entries[0].FarmType);
        }

        [Fact]
        public void FormatConsoleLine_FormatsFreeAndClaimedCorrectly()
        {
            var freeEntry = new CatalogEntry(
                DoorId: "Farm_Portal_05",
                LocationName: "Pelican4Ever_Bridge_1",
                LocationDisplayName: "Puente Oeste",
                TileX: 8,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_05",
                Description: "Granja 5, al noroeste del Puente Oeste",
                IsClaimed: false,
                OwnerName: null,
                FarmType: null
            );

            string freeConsole = PlazaCatalogFormatter.FormatConsoleLine(freeEntry);
            Assert.Equal("  Farm_Portal_05 [LIBRE] en Puente Oeste (8,1) - Granja 5, al noroeste del Puente Oeste", freeConsole);

            var claimedEntry = new CatalogEntry(
                DoorId: "Farm_Portal_01",
                LocationName: "Farm",
                LocationDisplayName: "Granja principal",
                TileX: 18,
                TileY: 1,
                DefaultSlotId: "Pelican4Ever_Farm_01",
                Description: "Granja 1, al noroeste de la Granja principal",
                IsClaimed: true,
                OwnerName: "Alex",
                FarmType: "Standard"
            );

            string claimedConsole = PlazaCatalogFormatter.FormatConsoleLine(claimedEntry);
            Assert.Equal("  Farm_Portal_01 [Ocupada por Alex (Standard)] en Granja principal (18,1) - Granja 1, al noroeste de la Granja principal", claimedConsole);

            CatalogEntry sharedEntry = claimedEntry with { OwnerName = "Polvorón", TenantName = "Aion" };
            Assert.Equal(
                "  Farm_Portal_01 [Ocupada por Polvorón + Aion (inquilino) (Standard)] en Granja principal (18,1) - Granja 1, al noroeste de la Granja principal",
                PlazaCatalogFormatter.FormatConsoleLine(sharedEntry));
        }
    }
}
