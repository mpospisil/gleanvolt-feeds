using System.Net;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.GridPrice;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.Spotovky.Tests;

public sealed class SpotovkyFeedTests : IDisposable
{
    private static readonly GridPriceWelcome Prague = new() { TimeZone = "Europe/Prague", Currency = "CZK" };
    private static readonly DateOnly Dec4 = new(2026, 12, 4);
    private static readonly DateOnly Dec5 = new(2026, 12, 5);
    private static readonly DateOnly Dec6 = new(2026, 12, 6);

    // 15:00 in Prague on 5 December.
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.Zero));
    private readonly TestSettings _settings = new();
    private readonly SpotovkyFixture.Stub _stub = new();

    public void Dispose() => _settings.Dispose();

    private ImportFee? _importFee;

    private (SpotovkyFeed Feed, ExportFee Fee) Feed()
    {
        var fee = new ExportFee(_settings.Create());
        _importFee = new ImportFee(_settings.Create());
        var feed = new SpotovkyFeed(SpotovkyFixture.Client(_stub), _importFee, fee, new SpotovkyOptions(), _time, NullLogger<SpotovkyFeed>.Instance);
        return (feed, fee);
    }

    private void ServeThreeDays(decimal czk = 2m)
    {
        _stub.Day(Dec4, SpotovkyFixture.Day(Dec4, czk));
        _stub.Day(Dec5, SpotovkyFixture.Day(Dec5, czk));
        _stub.Day(Dec6, SpotovkyFixture.Day(Dec6, czk));
    }

    [Fact]
    public async Task PublishesThreePragueDays()
    {
        ServeThreeDays();
        var (feed, _) = Feed();

        var data = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal("CZK", data.Currency);
        Assert.Equal(_time.GetUtcNow(), data.IssuedAt);
        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 23, 0, 0, TimeSpan.Zero), data.Slots[0].Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 23, 0, 0, TimeSpan.Zero), data.Slots[^1].End);
        Assert.True(feed.Status!.Healthy);
        Assert.Equal(_time.GetUtcNow(), feed.LastPublishedAt);
        Assert.True(feed.TomorrowComplete);
        Assert.Equal(data.Slots, feed.LastPrices);
        Assert.Equal("CZK", feed.LastCurrency);
    }

    [Fact]
    public async Task PragueDaysWhateverTheZone()
    {
        // 00:30 on 6 December in Prague, still the 5th in UTC.
        _time.SetUtcNow(new DateTimeOffset(2026, 12, 5, 23, 30, 0, TimeSpan.Zero));
        var (feed, _) = Feed();
        _stub.Day(Dec6, SpotovkyFixture.Day(Dec6));

        await feed.GetPricesAsync(Prague with { TimeZone = "UTC" }, CancellationToken.None);

        Assert.Equal(1, _stub.Calls(Dec5));
        Assert.Equal(1, _stub.Calls(Dec6));
        Assert.Equal(1, _stub.Calls(new DateOnly(2026, 12, 7)));
        Assert.Equal(0, _stub.Calls(Dec4));
    }

    [Fact]
    public async Task TomorrowNotYetIsFine()
    {
        _stub.Day(Dec4, SpotovkyFixture.Day(Dec4));
        _stub.Day(Dec5, SpotovkyFixture.Day(Dec5));
        var (feed, _) = Feed();

        var data = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(2 * 96, data.Slots.Count);
        Assert.True(feed.Status!.Healthy);
        Assert.False(feed.TomorrowComplete);
    }

    [Fact]
    public async Task NoTodayAndNothingElse()
    {
        var (feed, _) = Feed();

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Prague, CancellationToken.None));

        Assert.False(feed.Status!.Healthy);
        Assert.False(feed.Status.NeedsOwner);
        Assert.Equal(Say.Of(nameof(Resources.PageText.NoPrices)), feed.StatusWords);
    }

    [Fact]
    public async Task OtherCurrencyNeedsOwner()
    {
        ServeThreeDays();
        var (feed, _) = Feed();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Prague with { Currency = "USD" }, CancellationToken.None));

        Assert.True(feed.Status!.NeedsOwner);
        Assert.Equal(ProviderStatusCodes.NotSetUp, feed.Status.Code);
        Assert.Contains("USD", ex.Message);
        Assert.Equal(0, _stub.Total);
    }

    [Fact]
    public async Task OutageWithCacheStillPublishes()
    {
        ServeThreeDays();
        var (feed, _) = Feed();
        var first = await feed.GetPricesAsync(Prague, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(10));
        _stub.Always = HttpStatusCode.InternalServerError;
        var second = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(first.Slots, second.Slots);
        Assert.False(feed.Status!.Healthy);
        Assert.Equal(ProviderStatusCodes.Unreachable, feed.Status.Code);
    }

    [Fact]
    public async Task OutageWithNothingThrows()
    {
        _stub.Always = HttpStatusCode.InternalServerError;
        var (feed, _) = Feed();

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Prague, CancellationToken.None));

        Assert.Equal(ProviderStatusCodes.Unreachable, feed.Status!.Code);
    }

    [Fact]
    public async Task RateLimitIsReported()
    {
        ServeThreeDays();
        var (feed, _) = Feed();
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(10));
        _stub.Always = HttpStatusCode.TooManyRequests;
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(ProviderStatusCodes.RateLimited, feed.Status!.Code);
    }

    [Fact]
    public async Task ReadsAtMostEveryFiveMinutes()
    {
        ServeThreeDays();
        var (feed, _) = Feed();

        await feed.GetPricesAsync(Prague, CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(1));
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(1, _stub.Calls(Dec4));
        Assert.Equal(1, _stub.Calls(Dec5));
        Assert.Equal(1, _stub.Calls(Dec6));

        _time.Advance(TimeSpan.FromMinutes(5));
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(1, _stub.Calls(Dec4));
        Assert.Equal(2, _stub.Calls(Dec5));
        Assert.Equal(2, _stub.Calls(Dec6));
    }

    [Fact]
    public async Task TomorrowNotPublishedIsAskedAgainAfterFiveMinutes()
    {
        _stub.Day(Dec4, SpotovkyFixture.Day(Dec4));
        _stub.Day(Dec5, SpotovkyFixture.Day(Dec5));
        var (feed, _) = Feed();

        await feed.GetPricesAsync(Prague, CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(2));
        await feed.GetPricesAsync(Prague, CancellationToken.None);
        Assert.Equal(1, _stub.Calls(Dec6));

        _stub.Day(Dec6, SpotovkyFixture.Day(Dec6));
        _time.Advance(TimeSpan.FromMinutes(4));
        var data = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.Equal(2, _stub.Calls(Dec6));
        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.True(feed.TomorrowComplete);
    }

    [Fact]
    public async Task FeeAppliesWithoutRead()
    {
        ServeThreeDays(czk: 2m);
        var (feed, fee) = Feed();
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        fee.Save(0.30m);
        var data = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.All(data.Slots, slot => Assert.Equal(1.70m, slot.Export!.FinalPerKwh));
        Assert.Equal(3, _stub.Total);
    }

    [Fact]
    public async Task EuroWelcomeGetsEuroPerKwh()
    {
        _stub.Day(Dec5, SpotovkyFixture.Day(Dec5, czk: 2m, eur: 80m));
        var (feed, _) = Feed();

        var data = await feed.GetPricesAsync(Prague with { Currency = "EUR" }, CancellationToken.None);

        Assert.Equal("EUR", data.Currency);
        Assert.All(data.Slots, slot => Assert.Equal(0.08m, slot.Export!.FinalPerKwh));
    }

    [Fact]
    public async Task ImportFeeAppliesWithoutRead()
    {
        ServeThreeDays(czk: 2m);
        var (feed, _) = Feed();
        await feed.GetPricesAsync(Prague, CancellationToken.None);

        _importFee!.Save(0.45m);
        var data = await feed.GetPricesAsync(Prague, CancellationToken.None);

        Assert.All(data.Slots, slot => Assert.Equal(new GridSlotPrice(2m, 2.45m), slot.Import));
        Assert.Equal(3, _stub.Total);
    }
}
