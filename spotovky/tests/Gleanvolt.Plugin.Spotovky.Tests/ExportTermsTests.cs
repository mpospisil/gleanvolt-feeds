using Gleanvolt.Providers.Contracts.ExportPrice;
using Gleanvolt.Providers.Testing;

namespace Gleanvolt.Plugin.Spotovky.Tests;

public sealed class ExportTermsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 23, 0, 0, TimeSpan.Zero);

    private static SpotovkyDay Day(DateOnly date, params (DateTimeOffset Start, decimal Czk, decimal Eur)[] slots) =>
        new(date, true, [.. slots.Select(s => new SpotSlot(s.Start, s.Start.AddMinutes(15), s.Czk, s.Eur))]);

    [Fact]
    public void CzkSubtractsFee()
    {
        var prices = ExportTerms.Apply([Day(new(2026, 12, 5), (T0, 2.10m, 86m))], "CZK", 0.30m);

        Assert.Equal(1.80m, Assert.Single(prices).PricePerKwh);
    }

    [Fact]
    public void NegativePassesThrough()
    {
        var prices = ExportTerms.Apply([Day(new(2026, 12, 5), (T0, -0.50m, -20m))], "CZK", 0.30m);

        Assert.Equal(-0.80m, Assert.Single(prices).PricePerKwh);
    }

    [Fact]
    public void EurIsPerKwh()
    {
        var prices = ExportTerms.Apply([Day(new(2026, 12, 5), (T0, 6.32m, 259.22m))], "EUR", 0.01m);

        Assert.Equal(0.24922m, Assert.Single(prices).PricePerKwh);
    }

    [Fact]
    public void ZeroFeeIsSpot()
    {
        var prices = ExportTerms.Apply([Day(new(2026, 12, 5), (T0, 6.32m, 259.22m))], "CZK", 0m);

        var slot = Assert.Single(prices);
        Assert.Equal(6.32m, slot.PricePerKwh);
        Assert.Equal(T0, slot.Start);
        Assert.Equal(T0.AddMinutes(15), slot.End);
    }

    [Fact]
    public void ManyDaysOrdered()
    {
        var yesterday = Day(new(2026, 12, 4), (T0.AddDays(-1), 1m, 40m), (T0.AddDays(-1).AddMinutes(15), 1m, 40m));
        var today = Day(new(2026, 12, 5), (T0, 2m, 80m), (T0.AddMinutes(15), 2m, 80m));

        var prices = ExportTerms.Apply([today, yesterday], "CZK", 0m);

        Assert.Equal(4, prices.Count);
        for (var i = 1; i < prices.Count; i++)
        {
            Assert.True(prices[i].Start >= prices[i - 1].End);
        }

        Assert.All(prices, p => Assert.Equal(TimeSpan.Zero, p.Start.Offset));
        Assert.All(prices, p => Assert.Equal(TimeSpan.Zero, p.End.Offset));
    }

    [Fact]
    public async Task OutputPassesTheRules()
    {
        var day = new DateOnly(2026, 10, 25);
        var stub = new SpotovkyFixture.Stub().Day(day, SpotovkyFixture.Day(day, czk: -0.5m));
        var spot = await SpotovkyFixture.Client(stub).GetDayAsync(day, CancellationToken.None);

        var prices = ExportTerms.Apply([spot!], "CZK", 0.3m);
        var data = new ExportPriceData(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero), null, "CZK", prices);

        Assert.Equal(100, prices.Count);
        Assert.Empty(ExportPriceDataRules.Check(data, "CZK", data.IssuedAt));
    }

    [Theory]
    [InlineData("CZK", true)]
    [InlineData("czk", true)]
    [InlineData("EUR", true)]
    [InlineData("USD", false)]
    [InlineData("", false)]
    public void Supports(string currency, bool expected) => Assert.Equal(expected, ExportTerms.Supports(currency));
}
