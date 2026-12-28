using Pelican4Ever.Core.Players;
using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests;

public class OnboardingAndDialogueTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    public void WelcomeLetter_OnlyOnFirstDelivery(bool read, bool queued, bool expected)
        => Assert.Equal(expected, OnboardingQuestLogic.NeedsWelcomeLetter(read, queued));

    [Fact]
    public void PagedDialogue_SlicesEightFarmTypesIntoTwoFourItemPages()
    {
        string[] types = { "Standard", "Foraging", "Fishing", "Mining", "Combat", "FourCorners", "Ranching", "Beach" };

        DialoguePageSlice<string> page0 = PagedDialogueLogic.Slice(types, pageIndex: 0, pageSize: 4);
        Assert.Equal(0, page0.PageIndex);
        Assert.Equal(2, page0.TotalPages);
        Assert.False(page0.HasPrevious);
        Assert.True(page0.HasNext);
        Assert.Equal(new[] { "Standard", "Foraging", "Fishing", "Mining" }, page0.Items);

        DialoguePageSlice<string> page1 = PagedDialogueLogic.Slice(types, pageIndex: 1, pageSize: 4);
        Assert.Equal(1, page1.PageIndex);
        Assert.Equal(2, page1.TotalPages);
        Assert.True(page1.HasPrevious);
        Assert.False(page1.HasNext);
        Assert.Equal(new[] { "Combat", "FourCorners", "Ranching", "Beach" }, page1.Items);
    }

    [Fact]
    public void PagedDialogue_ClampsOutOfRangePagesAndHandlesSmallLists()
    {
        string[] small = { "OnlyOne" };
        DialoguePageSlice<string> slice = PagedDialogueLogic.Slice(small, pageIndex: 5, pageSize: 4);

        Assert.Equal(0, slice.PageIndex);
        Assert.Equal(1, slice.TotalPages);
        Assert.False(slice.HasPrevious);
        Assert.False(slice.HasNext);
        Assert.Equal(new[] { "OnlyOne" }, slice.Items);
    }

    [Fact]
    public void OnboardingQuestLogic_OffersOnlyToSyncedNeighborsWithoutResidence()
    {
        Assert.True(OnboardingQuestLogic.ShouldOfferOnboarding(
            isMainPlayer: false, isWorldReady: true, hostLayoutSynced: true, hasResidence: false));
        Assert.False(OnboardingQuestLogic.ShouldOfferOnboarding(
            isMainPlayer: true, isWorldReady: true, hostLayoutSynced: true, hasResidence: false));
        Assert.False(OnboardingQuestLogic.ShouldOfferOnboarding(
            isMainPlayer: false, isWorldReady: true, hostLayoutSynced: false, hasResidence: false));
        Assert.False(OnboardingQuestLogic.ShouldOfferOnboarding(
            isMainPlayer: false, isWorldReady: true, hostLayoutSynced: true, hasResidence: true));
    }

    [Fact]
    public void PlazaCatalogFormatter_ConsoleLineIncludesRemappedSlotAlias()
    {
        var remapped = new CatalogEntry(
            DoorId: "Farm_Portal_02",
            LocationName: "Farm",
            LocationDisplayName: "Granja principal",
            TileX: 62,
            TileY: 1,
            DefaultSlotId: "Pelican4Ever_Farm_06",
            Description: "Granja 2, al noreste de la Granja principal",
            IsClaimed: false,
            OwnerName: null,
            FarmType: null);

        string line = PlazaCatalogFormatter.FormatConsoleLine(remapped);
        Assert.Contains("Farm_Portal_02 -> Pelican4Ever_Farm_06", line);

        var unmapped = remapped with { DefaultSlotId = "Pelican4Ever_Farm_02" };
        string normalLine = PlazaCatalogFormatter.FormatConsoleLine(unmapped);
        Assert.DoesNotContain("->", normalLine);
    }
}
