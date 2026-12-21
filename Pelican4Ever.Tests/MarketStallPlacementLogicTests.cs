using System;
using System.Collections.Generic;
using System.Linq;
using Pelican4Ever.Core.Economy;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class MarketStallPlacementLogicTests
    {
        [Fact]
        public void TownFootprint_IsCenteredInShiftedZoneAndClearsLitterTile()
        {
            var footprint = MarketStallPlacementLogic.GetTownFootprintTiles();
            var actions = MarketStallPlacementLogic.GetTownActionTiles();

            Assert.Equal(6, footprint.Count);
            Assert.Equal(3, actions.Count);
            Assert.Contains((MarketStallPlacementLogic.TownLitterTileX, MarketStallPlacementLogic.TownLitterTileY), footprint);
            Assert.All(footprint, t => Assert.True(MarketStallPlacementLogic.IsTownZoneTile("Town", t.X, t.Y)));
            Assert.All(actions, t => Assert.True(MarketStallPlacementLogic.IsTownActionTile("Town", t.X, t.Y)));
            Assert.Equal((62, 66), MarketStallPlacementLogic.GetSpriteTopLeftTile(
                MarketStallPlacementLogic.TownStallTileX,
                MarketStallPlacementLogic.TownStallTileY));
        }

        [Theory]
        [InlineData("Pelican4Ever_Market", true)]
        [InlineData("pelican4ever_market extra", true)]
        [InlineData("  Pelican4Ever_Market  ", true)]
        [InlineData("Pelican4Ever_MarketOther", false)]
        [InlineData("Billboard 1", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void IsMarketAction_MatchesExactToken(string? action, bool expected)
        {
            Assert.Equal(expected, MarketStallPlacementLogic.IsMarketAction(action));
        }

        [Theory]
        [InlineData("Farm", true)]
        [InlineData("Pelican4Ever_Farm_01", true)]
        [InlineData("Pelican4Ever_Farm_16", true)]
        [InlineData("Town", false)]
        [InlineData("Pelican4Ever_Bridge_1", false)]
        [InlineData("", false)]
        public void CanBuildInLocation_AllowsHostFarmAndPrivateResidencesOnly(string? locationName, bool expected)
        {
            Assert.Equal(expected, MarketStallPlacementLogic.CanBuildInLocation(locationName));
        }

        [Theory]
        [InlineData(1750, false)]
        [InlineData(1800, true)]
        [InlineData(2300, true)]
        [InlineData(200, true)]
        [InlineData(550, true)]
        [InlineData(600, false)]
        [InlineData(1200, false)]
        public void ShouldShowNightLantern_MatchesEveningAndNightWindow(int timeOfDay, bool expected)
        {
            Assert.Equal(expected, MarketStallPlacementLogic.ShouldShowNightLantern(timeOfDay));
        }

        [Theory]
        [InlineData("spring", "Mods/Pelican4Ever.SVRTMP/MarketStall_spring")]
        [InlineData("Summer", "Mods/Pelican4Ever.SVRTMP/MarketStall_summer")]
        [InlineData("FALL", "Mods/Pelican4Ever.SVRTMP/MarketStall_fall")]
        [InlineData("autumn", "Mods/Pelican4Ever.SVRTMP/MarketStall_fall")]
        [InlineData("winter", "Mods/Pelican4Ever.SVRTMP/MarketStall_winter")]
        [InlineData("unknown", "Mods/Pelican4Ever.SVRTMP/MarketStall_spring")]
        [InlineData(null, "Mods/Pelican4Ever.SVRTMP/MarketStall_spring")]
        public void GetSeasonalTextureAssetKey_NormalizesSeason(string? season, string expected)
        {
            Assert.Equal(expected, MarketStallPlacementLogic.GetSeasonalTextureAssetKey(season));
        }

        [Fact]
        public void FilterSortAndPaginate_WorksForBrowseAndMineViews()
        {
            var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
            var listings = new List<MarketListing>
            {
                new() { ListingId = "a", SellerId = 1, IsReserved = true, PriceGold = 300, CreatedAtUtc = t0, ItemId = "(O)24" },
                new() { ListingId = "b", SellerId = 1, IsReserved = true, PriceGold = 100, CreatedAtUtc = t0.AddMinutes(5), ItemId = "(O)128" },
                new() { ListingId = "c", SellerId = 2, IsReserved = true, PriceGold = 500, CreatedAtUtc = t0.AddMinutes(10), ItemId = "(O)348" },
                new() { ListingId = "d", SellerId = 2, DepositSlot = 3, IsReserved = false, PriceGold = 50, CreatedAtUtc = t0.AddMinutes(15) },
                new() { ListingId = "e", SellerId = 1, IsReserved = true, IsSold = true, PriceGold = 999, CreatedAtUtc = t0.AddMinutes(20) },
                new() { ListingId = "f", SellerId = 1, IsReserved = false, PriceGold = 10, CreatedAtUtc = t0.AddMinutes(25) },
            };

            var browseByPrice = CommunityMarketLogic.FilterAndSortListings(
                listings,
                viewerId: 2,
                mineOnly: false,
                category: MarketCategoryFilter.All,
                sort: MarketSortOrder.PriceAsc);

            Assert.Equal(new[] { "b", "a" }, browseByPrice.Select(l => l.ListingId).ToArray());

            var browseFish = CommunityMarketLogic.FilterAndSortListings(
                listings,
                viewerId: 2,
                mineOnly: false,
                category: MarketCategoryFilter.Fish,
                sort: MarketSortOrder.Newest,
                categoryResolver: l => l.ListingId == "b" ? MarketCategoryFilter.Fish : MarketCategoryFilter.Crops);

            Assert.Equal(new[] { "b" }, browseFish.Select(l => l.ListingId).ToArray());

            var mine = CommunityMarketLogic.FilterAndSortListings(
                listings,
                viewerId: 2,
                mineOnly: true,
                sort: MarketSortOrder.Newest);

            Assert.Equal(new[] { "d", "c" }, mine.Select(l => l.ListingId).ToArray());

            var page = CommunityMarketLogic.Paginate(browseByPrice, pageIndex: 99, pageSize: 1);
            Assert.Equal(1, page.PageIndex);
            Assert.Equal(2, page.TotalPages);
            Assert.Equal(2, page.TotalCount);
            Assert.Equal("a", Assert.Single(page.Items).ListingId);
        }

        [Fact]
        public void PruneSoldListings_RemovesOnlyOldOrExcessSoldListings()
        {
            var now = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
            var list = new List<MarketListing>
            {
                new() { ListingId = "active", IsReserved = true, IsSold = false, CreatedAtUtc = now.AddDays(-30) },
                new() { ListingId = "pending_deposit", DepositSlot = 0, IsSold = false, CreatedAtUtc = now.AddDays(-30) },
                new() { ListingId = "sold_recent_1", IsSold = true, SoldAtUtc = now.AddDays(-1) },
                new() { ListingId = "sold_recent_2", IsSold = true, SoldAtUtc = now.AddDays(-2) },
                new() { ListingId = "sold_excess", IsSold = true, SoldAtUtc = now.AddDays(-3) },
                new() { ListingId = "sold_expired", IsSold = true, SoldAtUtc = now.AddDays(-10) },
            };

            int removed = CommunityMarketLogic.PruneSoldListings(list, maxSoldToKeep: 2, now, TimeSpan.FromDays(7));

            Assert.Equal(2, removed);
            Assert.Equal(
                new[] { "active", "pending_deposit", "sold_recent_1", "sold_recent_2" },
                list.Select(l => l.ListingId).ToArray());
        }

        [Fact]
        public void PruneSoldListings_ProtectsSoldListingWithPendingDelivery()
        {
            var now = new DateTimeOffset(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
            var list = new List<MarketListing>
            {
                new() { ListingId = "sold_pending", IsSold = true, SoldAtUtc = now.AddDays(-30) },
                new() { ListingId = "sold_expired", IsSold = true, SoldAtUtc = now.AddDays(-30) },
            };

            var protectedIds = new HashSet<string> { "sold_pending" };
            int removed = CommunityMarketLogic.PruneSoldListings(list, maxSoldToKeep: 0, now, TimeSpan.FromDays(7), protectedIds);

            Assert.Equal(1, removed);
            Assert.Equal("sold_pending", Assert.Single(list).ListingId);
        }
    }
}
