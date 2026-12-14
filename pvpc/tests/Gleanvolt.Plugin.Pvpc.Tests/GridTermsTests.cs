using Gleanvolt.Providers.Contracts.GridPrice;
using Gleanvolt.Providers.Testing;

namespace Gleanvolt.Plugin.Pvpc.Tests;

public sealed class GridTermsTests
{
    private static ReeDay Ree(string file, DateOnly day) => ReeClient.Parse(day, Fixtures.File(file));

    private static SurplusDay Surplus(string file, DateOnly day) => EsiosClient.Parse(day, Fixtures.File(file))!;

    private static void PassesTheRules(IReadOnlyList<GridPriceSlot> slots, DateTimeOffset at) =>
        Assert.Empty(GridPriceDataRules.Check(new GridPriceData(at, null, "EUR", slots), "EUR", at));

    [Fact]
    public void ARealDayPricedByTheHour()
    {
        var day = new DateOnly(2026, 12, 14);
        var slots = GridTerms.Apply([Ree("ree-2026-12-14.json", day)], [Surplus("esios-1739-latest-2026-12-14.json", day)]);

        Assert.Equal(96, slots.Count);

        // 00:00–00:15 in Madrid: spot 228.40 €/MWh, PVPC 212.77, surplus 218.80 — per kWh.
        var first = slots[0];
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), first.Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 23, 15, 0, TimeSpan.Zero), first.End);
        Assert.Equal(new GridSlotPrice(0.2284m, 0.21277m), first.Import);
        Assert.Equal(new GridSlotPrice(0.2284m, 0.2188m), first.Export);

        // Every quarter of an hour has that hour's PVPC and surplus price.
        Assert.All(slots.Take(4), slot => Assert.Equal(0.21277m, slot.Import!.FinalPerKwh));
        Assert.All(slots.Take(4), slot => Assert.Equal(0.2188m, slot.Export!.FinalPerKwh));
        Assert.Equal(0.18959m, slots[4].Import!.FinalPerKwh);
        PassesTheRules(slots, new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void SpringClockChange()
    {
        var day = new DateOnly(2026, 3, 29);
        var slots = GridTerms.Apply([Ree("ree-2026-03-29.json", day)], [Surplus("esios-1739-synthetic-2026-03-29.json", day)]);

        Assert.Equal(92, slots.Count);
        Assert.Equal(TimeSpan.FromHours(23), slots[^1].End - slots[0].Start);
        Assert.DoesNotContain(slots, s => TimeZoneInfo.ConvertTime(s.Start, Madrid.Zone).Hour == 2);
        PassesTheRules(slots, new DateTimeOffset(2026, 3, 29, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void AutumnClockChange()
    {
        var day = new DateOnly(2026, 10, 25);
        var slots = GridTerms.Apply([Ree("ree-2026-10-25.json", day)], [Surplus("esios-1739-synthetic-2026-10-25.json", day)]);

        Assert.Equal(100, slots.Count);
        Assert.Equal(TimeSpan.FromHours(25), slots[^1].End - slots[0].Start);

        // The 02:00 hour twice, each with its own PVPC, in order and not overlapping.
        var twoOClock = slots.Where(s => TimeZoneInfo.ConvertTime(s.Start, Madrid.Zone).Hour == 2).ToList();
        Assert.Equal(8, twoOClock.Count);
        Assert.Equal(0.2263m, twoOClock[0].Import!.FinalPerKwh);
        Assert.Equal(0.21201m, twoOClock[4].Import!.FinalPerKwh);
        for (var i = 1; i < slots.Count; i++)
        {
            Assert.Equal(slots[i - 1].End, slots[i].Start);
        }

        PassesTheRules(slots, new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void NegativePricesKeepTheirSignBothWays()
    {
        var day = new DateOnly(2026, 3, 29);
        var slots = GridTerms.Apply([Ree("ree-2026-03-29.json", day)], [Surplus("esios-1739-synthetic-2026-03-29.json", day)]);

        // 10:00 in Madrid (08:00 UTC): spot −0.5 … and a surplus price of −4.08 €/MWh, both negative per kWh.
        var slot = slots.Single(s => s.Start == new DateTimeOffset(2026, 3, 29, 8, 0, 0, TimeSpan.Zero));
        Assert.True(slot.Import!.SpotPerKwh < 0);
        Assert.Equal(-0.00408m, slot.Export!.FinalPerKwh);
        Assert.True(slot.Import.FinalPerKwh > 0, "the PVPC carries tolls and charges and stays positive");
        Assert.Contains(slots, s => s.Export!.FinalPerKwh == -0.01062m);
    }

    [Fact]
    public void NoSurplusDayMeansNoExportPrice()
    {
        var day = new DateOnly(2026, 12, 14);
        var slots = GridTerms.Apply([Ree("ree-2026-12-14.json", day)], []);

        Assert.Equal(96, slots.Count);
        Assert.All(slots, slot => Assert.Null(slot.Export));
        Assert.All(slots, slot => Assert.NotNull(slot.Import));
        PassesTheRules(slots, new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void AnHourNotPublishedHasNoPriceNotAnInventedOne()
    {
        var day = new DateOnly(2026, 12, 14);
        var ree = ReeClient.Parse(day, Fixtures.Ree(day, pvpc: 200m, pvpcHours: 20));
        var surplus = EsiosClient.Parse(day, Fixtures.Esios(day, price: 90m))!;

        var slots = GridTerms.Apply([ree], [surplus]);

        // Hours 20–23: no PVPC, so import is null there, while export is still the surplus price.
        Assert.Equal(96, slots.Count);
        Assert.All(slots.Take(80), slot => Assert.Equal(0.2m, slot.Import!.FinalPerKwh));
        Assert.All(slots.Skip(80), slot => Assert.Null(slot.Import));
        Assert.All(slots, slot => Assert.Equal(0.09m, slot.Export!.FinalPerKwh));
    }

    [Fact]
    public void SpotOnlyIsNotSent()
    {
        var day = new DateOnly(2026, 12, 15);

        Assert.Empty(GridTerms.Apply([ReeClient.Parse(day, Fixtures.Ree(day, pvpcHours: 0))], []));
    }

    [Fact]
    public void HourlySpotGivesHourSlots()
    {
        var day = new DateOnly(2026, 12, 14);
        var slots = GridTerms.Apply([ReeClient.Parse(day, Fixtures.Ree(day, spotMinutes: 60))], []);

        Assert.Equal(24, slots.Count);
        Assert.All(slots, slot => Assert.Equal(TimeSpan.FromHours(1), slot.End - slot.Start));
    }

    [Fact]
    public void ThreeDaysInOrder()
    {
        DateOnly[] days = [new(2026, 12, 13), new(2026, 12, 14), new(2026, 12, 15)];
        var ree = days.Reverse().Select(d => ReeClient.Parse(d, Fixtures.Ree(d))).ToList();

        var slots = GridTerms.Apply(ree, []);

        Assert.Equal(3 * 96, slots.Count);
        PassesTheRules(slots, new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("EUR", true)]
    [InlineData("eur", true)]
    [InlineData("CZK", false)]
    [InlineData("", false)]
    public void Supports(string currency, bool expected) => Assert.Equal(expected, GridTerms.Supports(currency));
}
