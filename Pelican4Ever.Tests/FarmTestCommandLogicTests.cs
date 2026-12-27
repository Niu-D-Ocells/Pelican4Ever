using Pelican4Ever.Core.World;
using Xunit;

namespace Pelican4Ever.Tests;

public class FarmTestCommandLogicTests
{
    [Theory]
    [InlineData("03", "Pelican4Ever_Farm_03")]
    [InlineData("3", "Pelican4Ever_Farm_03")]
    [InlineData("12", "Pelican4Ever_Farm_12")]
    [InlineData("Pelican4Ever_Farm_07", "Pelican4Ever_Farm_07")]
    [InlineData("03/North", "Pelican4Ever_Annex_03_North")]
    [InlineData("3/south", "Pelican4Ever_Annex_03_South")]
    [InlineData("Pelican4Ever_Annex_05_East", "Pelican4Ever_Annex_05_East")]
    [InlineData("host", "Farm")]
    [InlineData("Farm", "Farm")]
    public void TryParseTarget_AcceptsSlotsAnnexesAndHost(string text, string expectedLocation)
    {
        Assert.True(FarmTestCommandLogic.TryParseTarget(text, out FarmTestTarget target));
        Assert.Equal(expectedLocation, target.LocationName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("100")]
    [InlineData("-1")]
    [InlineData("03/West")]
    [InlineData("03/")]
    [InlineData("Pelican4Ever_Annex_03")]
    public void TryParseTarget_RejectsInvalidText(string? text)
    {
        Assert.False(FarmTestCommandLogic.TryParseTarget(text, out _));
    }

    [Theory]
    [InlineData("beach", "Beach")]
    [InlineData("FOURCORNERS", "FourCorners")]
    [InlineData("Meadowlands", "Ranching")]
    [InlineData("Ranching", "Ranching")]
    public void TryParseFarmType_NormalizesToCatalogIds(string text, string expected)
    {
        Assert.True(FarmTestCommandLogic.TryParseFarmType(text, out string id));
        Assert.Equal(expected, id);
    }

    [Theory]
    [InlineData("Farm_Beach")]
    [InlineData("Island")]
    [InlineData("")]
    public void TryParseFarmType_RejectsUnknownTypes(string text)
    {
        Assert.False(FarmTestCommandLogic.TryParseFarmType(text, out _));
    }

    [Theory]
    [InlineData("farming", 0)]
    [InlineData("Mining", 3)]
    [InlineData("COMBAT", 4)]
    [InlineData("luck", 5)]
    public void TryParseSkill_MapsToFarmerExperienceIndex(string text, int expected)
    {
        Assert.True(FarmTestCommandLogic.TryParseSkill(text, out int index));
        Assert.Equal(expected, index);
    }

    [Fact]
    public void TryParseSkill_RejectsUnknown()
    {
        Assert.False(FarmTestCommandLogic.TryParseSkill("magic", out _));
        Assert.False(FarmTestCommandLogic.TryParseSkill(null, out _));
    }

    [Theory]
    // Farmer.getBaseExperienceForLevel
    [InlineData(0, 0)]
    [InlineData(1, 100)]
    [InlineData(4, 1300)]
    [InlineData(8, 6900)]
    [InlineData(9, 10000)]
    [InlineData(10, 15000)]
    public void ExperienceForLevel_MatchesVanillaTable(int level, int expected)
    {
        Assert.Equal(expected, FarmTestCommandLogic.ExperienceForLevel(level));
    }

    [Theory]
    [InlineData(null, 1, true, 1)]
    [InlineData("5", 1, true, 5)]
    [InlineData("0", 1, false, 0)]
    [InlineData("51", 1, false, 51)]
    [InlineData("x", 1, false, 0)]
    public void TryParseCount_IsBounded(string? text, int fallback, bool ok, int expected)
    {
        Assert.Equal(ok, FarmTestCommandLogic.TryParseCount(text, fallback, 1, 50, out int count));
        Assert.Equal(expected, count);
    }

    [Fact]
    public void TryParseEnums_AcceptNamesNotNumbers()
    {
        Assert.True(FarmTestCommandLogic.TryParseEntry("cave", out FarmTestEntry entry));
        Assert.Equal(FarmTestEntry.Cave, entry);
        Assert.False(FarmTestCommandLogic.TryParseEntry("1", out _));
        Assert.True(FarmTestCommandLogic.TryParseSpawn("Crate", out FarmTestSpawn spawn));
        Assert.Equal(FarmTestSpawn.Crate, spawn);
        Assert.False(FarmTestCommandLogic.TryParseSpawn("trees", out _));
        Assert.True(FarmTestCommandLogic.TryParseWeather("storm", out FarmTestWeather weather));
        Assert.Equal("Storm", FarmTestCommandLogic.VanillaWeatherId(weather));
        Assert.Equal("Sun", FarmTestCommandLogic.VanillaWeatherId(FarmTestWeather.Sun));
    }

    [Theory]
    [InlineData("spring", "1", null, 1, "spring", 1, 1, 0)]
    [InlineData("summer", "21", null, 1, "summer", 21, 1, 48)]
    [InlineData("FALL", "28", "2", 1, "fall", 28, 2, 195)]
    [InlineData("invierno", "5", null, 3, "winter", 5, 3, 312)]
    [InlineData("otoño", "13", "1", 9, "fall", 13, 1, 68)]
    [InlineData("autumn", "2", null, 1, "fall", 2, 1, 57)]
    public void TryParseDate_AcceptsSeasonsAndDefaultsToCurrentYear(
        string season, string day, string? year, int currentYear,
        string expectedKey, int expectedDay, int expectedYear, int expectedTotalDays)
    {
        Assert.True(FarmTestCommandLogic.TryParseDate(season, day, year, currentYear, out FarmTestDate date));
        Assert.Equal(expectedKey, date.SeasonKey);
        Assert.Equal(expectedDay, date.Day);
        Assert.Equal(expectedYear, date.Year);
        Assert.Equal(expectedTotalDays, date.TotalDays);
    }

    [Theory]
    [InlineData("spring", "0", null)]
    [InlineData("spring", "29", null)]
    [InlineData("spring", "x", null)]
    [InlineData("spring", null, null)]
    [InlineData("monsoon", "1", null)]
    [InlineData(null, "1", null)]
    [InlineData("spring", "1", "0")]
    [InlineData("spring", "1", "-1")]
    [InlineData("spring", "1", "1000")]
    public void TryParseDate_RejectsInvalidDates(string? season, string? day, string? year)
    {
        Assert.False(FarmTestCommandLogic.TryParseDate(season, day, year, currentYear: 1, out _));
    }

    [Theory]
    [InlineData("full", true, 0)]
    [InlineData("FULL", true, 0)]
    [InlineData("llena", true, 0)]
    [InlineData("0", false, 0)]
    [InlineData("42", false, 42)]
    public void TryParseVital_AcceptsFullAndNumbers(string text, bool full, int value)
    {
        Assert.True(FarmTestCommandLogic.TryParseVital(text, out FarmTestVital vital));
        Assert.Equal(full, vital.Full);
        Assert.Equal(value, vital.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("mucho")]
    public void TryParseVital_RejectsInvalidValues(string? text)
    {
        Assert.False(FarmTestCommandLogic.TryParseVital(text, out _));
    }

    [Theory]
    [InlineData("spring_2_1", "spring_2_1")]
    [InlineData("ccDoorUnlock", "ccDoorUnlock")]
    [InlineData("Pelican4Ever_WelcomeNeighbor", "Pelican4Ever_WelcomeNeighbor")]
    [InlineData("mod.mail-1", "mod.mail-1")]
    public void TryParseMailId_AcceptsVanillaAndModIds(string text, string expected)
    {
        Assert.True(FarmTestCommandLogic.TryParseMailId(text, out string mailId));
        Assert.Equal(expected, mailId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("con espacios")]
    [InlineData("%broadcast")]
    [InlineData("id/con/barra")]
    [InlineData("_empiezaMal")]
    public void TryParseMailId_RejectsInvalidIds(string? text)
    {
        Assert.False(FarmTestCommandLogic.TryParseMailId(text, out _));
    }

    [Fact]
    public void TryParseTile_AcceptsNonNegativeCoordinatesOnly()
    {
        Assert.True(FarmTestCommandLogic.TryParseTile("64", "15", out int x, out int y));
        Assert.Equal(64, x);
        Assert.Equal(15, y);
        Assert.False(FarmTestCommandLogic.TryParseTile("-1", "15", out _, out _));
        Assert.False(FarmTestCommandLogic.TryParseTile("64", null, out _, out _));
        Assert.False(FarmTestCommandLogic.TryParseTile("x", "15", out _, out _));
    }

    [Theory]
    [InlineData("472", "472")]
    [InlineData("(O)472", "472")]
    [InlineData("(o)297", "297")]
    [InlineData("BlueJazzSeeds", "BlueJazzSeeds")]
    public void TryParseSeedId_StripsObjectQualifier(string text, string expected)
    {
        Assert.True(FarmTestCommandLogic.TryParseSeedId(text, out string seedId));
        Assert.Equal(expected, seedId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("(BC)9")]
    [InlineData("con espacios")]
    public void TryParseSeedId_RejectsInvalidIds(string? text)
    {
        Assert.False(FarmTestCommandLogic.TryParseSeedId(text, out _));
    }

    [Theory]
    [InlineData("ready", true, 0)]
    [InlineData("maduro", true, 0)]
    [InlineData("0", false, 0)]
    [InlineData("3", false, 3)]
    public void TryParseCropPhase_AcceptsReadyAndNumbers(string text, bool ready, int phase)
    {
        Assert.True(FarmTestCommandLogic.TryParseCropPhase(text, out FarmTestCropPhase parsed));
        Assert.Equal(ready, parsed.Ready);
        Assert.Equal(phase, parsed.Phase);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("-1")]
    [InlineData("crecido")]
    public void TryParseCropPhase_RejectsInvalidPhases(string? text)
    {
        Assert.False(FarmTestCommandLogic.TryParseCropPhase(text, out _));
    }
}
