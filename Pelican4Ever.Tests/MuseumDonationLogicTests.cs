using System;
using System.Collections.Generic;
using System.Text.Json;
using Pelican4Ever.Core.Players;
using Pelican4Ever.Core.Quests;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests
{
    public class MuseumDonationLogicTests
    {
        [Theory]
        [InlineData("107", "(O)107")]
        [InlineData("(O)107", "(O)107")]
        [InlineData("(o)74", "(O)74")]
        [InlineData(" 80 ", "(O)80")]
        [InlineData("", "")]
        [InlineData(null, "")]
        public void NormalizeQualifiedObjectId_HandlesRawAndQualifiedIds(string? raw, string expected)
        {
            Assert.Equal(expected, MuseumDonationLogic.NormalizeQualifiedObjectId(raw));
        }

        [Fact]
        public void RecordDonation_AllowsOnePerPlayerOfSameItem_BlocksDuplicates()
        {
            var p1 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var p2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var first = MuseumDonationLogic.RecordDonation(100L, "107", p1);
            Assert.True(first.Success);
            Assert.Equal("(O)107", first.NormalizedItemId);
            Assert.Equal(1, first.PersonalTotal);

            var dup = MuseumDonationLogic.RecordDonation(100L, "(O)107", p1);
            Assert.False(dup.Success);
            Assert.Equal(MuseumDonationFailure.AlreadyDonatedByPlayer, dup.Failure);
            Assert.Single(p1);

            var other = MuseumDonationLogic.RecordDonation(200L, "107", p2);
            Assert.True(other.Success);
            Assert.Equal(1, other.PersonalTotal);
        }

        [Fact]
        public void GetDisplayState_ReflectsAllFourStatesAccurately()
        {
            var donated = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "(O)80" };
            var global = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "(O)80", "(O)82", "(O)84" };

            Assert.Equal(MuseumItemDisplayState.DonatedByPlayer, MuseumDonationLogic.GetDisplayState("80", donated, global, playerHasInInventory: true));
            Assert.Equal(MuseumItemDisplayState.DonableNow, MuseumDonationLogic.GetDisplayState("82", donated, global, playerHasInInventory: true));
            Assert.Equal(MuseumItemDisplayState.InMuseumOnly, MuseumDonationLogic.GetDisplayState("84", donated, global, playerHasInInventory: false));
            Assert.Equal(MuseumItemDisplayState.MissingInBoth, MuseumDonationLogic.GetDisplayState("86", donated, global, playerHasInInventory: false));
        }

        [Fact]
        public void CountPersonalDonationsByTag_CountsDistinctNormalizedItems()
        {
            var donated = new[] { "80", "(O)80", "107", "(O)82" };
            var tags = new[] { "", "item_type_arch", "item_type_minerals" };

            var counts = MuseumDonationLogic.CountPersonalDonationsByTag(
                donated,
                tags,
                (id, tag) => tag == "item_type_arch" ? id == "(O)107" : (id == "(O)80" || id == "(O)82"));

            Assert.Equal(3, counts[""]);
            Assert.Equal(1, counts["item_type_arch"]);
            Assert.Equal(2, counts["item_type_minerals"]);
        }

        [Fact]
        public void RecordDonation_SignalsRustyKeyAtSixtyPersonalDonations()
        {
            var donations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            MuseumDonationOutcome last = default!;
            for (int i = 1; i <= 59; i++)
            {
                last = MuseumDonationLogic.RecordDonation(1L, i.ToString(), donations);
                Assert.False(last.UnlockedRustyKey);
            }

            last = MuseumDonationLogic.RecordDonation(1L, "60", donations);
            Assert.True(last.Success);
            Assert.Equal(60, last.PersonalTotal);
            Assert.True(last.UnlockedRustyKey);
        }

        [Fact]
        public void BackfillHostDonations_RunsOnceOnlyWhenHostIsEmpty()
        {
            var host = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int added = MuseumDonationLogic.BackfillHostDonations(host, new[] { "80", "107", "80" }, alreadyBackfilled: false);
            Assert.Equal(2, added);
            Assert.Contains("(O)80", host);
            Assert.Contains("(O)107", host);

            Assert.Equal(0, MuseumDonationLogic.BackfillHostDonations(host, new[] { "82" }, alreadyBackfilled: true));
            Assert.Equal(0, MuseumDonationLogic.BackfillHostDonations(host, new[] { "84" }, alreadyBackfilled: false));
        }

        [Fact]
        public void ServerWorldState_V11Migration_InitializesMuseumDonationsAndPersists()
        {
            var state = new ServerWorldState { SchemaVersion = 11 };
            state.Players[77L] = new PlayerRecord { UniqueMultiplayerID = 77L, PlayerName = "Lin", MuseumDonations = null! };

            Assert.True(state.Migrate());
            Assert.Equal(ServerWorldState.CurrentSchemaVersion, state.SchemaVersion);
            Assert.NotNull(state.Players[77L].MuseumDonations);

            state.Players[77L].MuseumDonations.Add("(O)107");
            state.MuseumHostBackfillDone = true;
            var restored = JsonSerializer.Deserialize<ServerWorldState>(JsonSerializer.Serialize(state))!;

            Assert.True(restored.MuseumHostBackfillDone);
            Assert.Contains("(O)107", restored.Players[77L].MuseumDonations);
        }
    }
}
