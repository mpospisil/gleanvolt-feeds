using System.Net;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.GridPrice;
using Gleanvolt.Providers.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Gleanvolt.Plugin.Pvpc.Tests;

public sealed class PvpcFeedTests : IDisposable
{
    private static readonly GridPriceWelcome Spain = new() { TimeZone = "Europe/Madrid", Currency = "EUR" };
    private static readonly DateOnly Dec13 = new(2026, 12, 13);
    private static readonly DateOnly Dec14 = new(2026, 12, 14);
    private static readonly DateOnly Dec15 = new(2026, 12, 15);

    // 21:00 in Madrid on 14 December: tomorrow is published.
    private FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 14, 20, 0, 0, TimeSpan.Zero));
    private readonly TestSettings _settings = new();
    private readonly Fixtures.Stub _stub = new();
    private EsiosToken? _token;

    public void Dispose() => _settings.Dispose();

    private PvpcFeed Feed(string? token = "test-token-not-real")
    {
        _token = new EsiosToken(_settings.Create());
        if (token is not null)
        {
            _token.Save(token);
        }

        return new PvpcFeed(Fixtures.NewReeClient(_stub), Fixtures.NewEsiosClient(_stub), _token, new PvpcOptions(), _time, NullLogger<PvpcFeed>.Instance);
    }

    private void ServeThreeDays(bool surplus = true)
    {
        foreach (var day in new[] { Dec13, Dec14, Dec15 })
        {
            _stub.Ree(day, Fixtures.Ree(day, pvpc: 200m, spot: 100m));
            if (surplus)
            {
                _stub.Esios(day, Fixtures.Esios(day, price: 90m));
            }
        }
    }

    [Fact]
    public async Task PublishesThreeMadridDaysBothWays()
    {
        ServeThreeDays();
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal("EUR", data.Currency);
        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.Equal(Madrid.StartOf(Dec13), data.Slots[0].Start);
        Assert.Equal(Madrid.StartOf(Dec15.AddDays(1)), data.Slots[^1].End);
        Assert.All(data.Slots, slot => Assert.Equal(new GridSlotPrice(0.1m, 0.2m), slot.Import));
        Assert.All(data.Slots, slot => Assert.Equal(new GridSlotPrice(0.1m, 0.09m), slot.Export));
        Assert.True(feed.Status!.Healthy);
        Assert.True(feed.TomorrowComplete);
        Assert.Equal(data.Slots, feed.LastPrices);
        Assert.NotNull(feed.ReeUpdatedAt);
        Assert.NotNull(feed.EsiosUpdatedAt);
        Assert.Empty(GridPriceDataRules.Check(data, "EUR", data.IssuedAt));
    }

    [Fact]
    public async Task RealTodayAndTomorrow()
    {
        _stub.Ree(Dec14, Fixtures.File("ree-2026-12-14.json"));
        _stub.Ree(Dec15, Fixtures.File("ree-2026-12-15.json"));
        _stub.Esios(Dec14, Fixtures.File("esios-1739-latest-2026-12-14.json"));
        _stub.Esios(Dec15, Fixtures.File("esios-1739-synthetic-2026-12-15.json"));
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(2 * 96, data.Slots.Count);
        Assert.True(feed.TomorrowComplete);
        Assert.Empty(GridPriceDataRules.Check(data, "EUR", data.IssuedAt));
    }

    [Fact]
    public async Task MadridDaysWhateverTheZone()
    {
        // 00:30 on 15 December in Madrid, still the 14th in UTC.
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 23, 30, 0, TimeSpan.Zero));
        _stub.Ree(Dec15, Fixtures.Ree(Dec15));
        var feed = Feed(token: null);

        await feed.GetPricesAsync(Spain with { TimeZone = "UTC" }, CancellationToken.None);

        Assert.Equal(1, _stub.ReeCalls(Dec14));
        Assert.Equal(1, _stub.ReeCalls(Dec15));
        Assert.Equal(1, _stub.ReeCalls(Dec15.AddDays(1)));
        Assert.Equal(0, _stub.ReeCalls(Dec13));
    }

    [Fact]
    public async Task NoTokenSendsImportAndAsksForIt()
    {
        ServeThreeDays();
        var feed = Feed(token: null);

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.All(data.Slots, slot => Assert.NotNull(slot.Import));
        Assert.All(data.Slots, slot => Assert.Null(slot.Export));
        Assert.True(feed.Status!.NeedsOwner);
        Assert.Equal(ProviderStatusCodes.NotSetUp, feed.Status.Code);
        Assert.Equal(0, _stub.EsiosCalls(Dec14));
        Assert.True(feed.TomorrowComplete);
    }

    [Fact]
    public async Task RefusedTokenStillSendsImport()
    {
        ServeThreeDays(surplus: false);
        _stub.Esios(Dec13, "{}", HttpStatusCode.Forbidden);
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.All(data.Slots, slot => Assert.Null(slot.Export));
        Assert.True(feed.Status!.NeedsOwner);
        Assert.Equal(ProviderStatusCodes.Refused, feed.Status.Code);

        // Refused once: the other days aren't asked with the same token.
        Assert.Equal(0, _stub.EsiosCalls(Dec14));
        Assert.False(feed.TomorrowComplete);
    }

    [Fact]
    public async Task ANewTokenIsUsedAtOnce()
    {
        ServeThreeDays();
        var feed = Feed();
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        _token!.Save("another-test-token");
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(2, _stub.EsiosCalls(Dec14));
        Assert.Equal(1, _stub.ReeCalls(Dec14));
        Assert.Equal("another-test-token", _stub.Requests[^1].Headers.GetValues("x-api-key").Single());
    }

    [Fact]
    public async Task TomorrowNotPublishedYet()
    {
        // 18:00 in Madrid: REE has tomorrow's spot but not its PVPC, ESIOS nothing for tomorrow.
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 17, 0, 0, TimeSpan.Zero));
        _stub.Ree(Dec13, Fixtures.Ree(Dec13));
        _stub.Ree(Dec14, Fixtures.Ree(Dec14));
        _stub.Ree(Dec15, Fixtures.Ree(Dec15, pvpcHours: 0));
        _stub.Esios(Dec13, Fixtures.Esios(Dec13));
        _stub.Esios(Dec14, Fixtures.Esios(Dec14));
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(2 * 96, data.Slots.Count);
        Assert.True(data.Slots[^1].End <= Madrid.StartOf(Dec15));
        Assert.True(feed.Status!.Healthy);
        Assert.False(feed.TomorrowComplete);
    }

    [Fact]
    public async Task TomorrowNotPublishedAtAll()
    {
        _stub.Ree(Dec13, Fixtures.Ree(Dec13));
        _stub.Ree(Dec14, Fixtures.Ree(Dec14));
        var feed = Feed(token: null);

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(2 * 96, data.Slots.Count);
        Assert.False(feed.TomorrowComplete);
    }

    [Fact]
    public async Task NothingAtAllThrows()
    {
        var feed = Feed();

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Spain, CancellationToken.None));

        Assert.False(feed.Status!.Healthy);
        Assert.False(feed.Status.NeedsOwner);
        Assert.Equal(Say.Of(nameof(Resources.PageText.NoPrices)), feed.StatusWords);
    }

    [Fact]
    public async Task OtherCurrencyNeedsOwner()
    {
        ServeThreeDays();
        var feed = Feed();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Spain with { Currency = "CZK" }, CancellationToken.None));

        Assert.True(feed.Status!.NeedsOwner);
        Assert.Equal(ProviderStatusCodes.NotSetUp, feed.Status.Code);
        Assert.Contains("CZK", ex.Message);
        Assert.Equal(0, _stub.Total);
    }

    [Fact]
    public async Task OutageWithPricesInHandStillPublishes()
    {
        ServeThreeDays();
        var feed = Feed();
        var first = await feed.GetPricesAsync(Spain, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(10));
        _stub.Always = HttpStatusCode.InternalServerError;
        var second = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(first.Slots, second.Slots);
        Assert.False(feed.Status!.Healthy);
        Assert.Equal(ProviderStatusCodes.Unreachable, feed.Status.Code);
    }

    [Fact]
    public async Task OutageWithNothingThrows()
    {
        _stub.Always = HttpStatusCode.InternalServerError;
        var feed = Feed();

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.GetPricesAsync(Spain, CancellationToken.None));

        Assert.Equal(ProviderStatusCodes.Unreachable, feed.Status!.Code);
    }

    [Fact]
    public async Task RateLimitIsReported()
    {
        ServeThreeDays();
        var feed = Feed();
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(10));
        _stub.Always = HttpStatusCode.TooManyRequests;
        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.Equal(ProviderStatusCodes.RateLimited, feed.Status!.Code);
    }

    [Fact]
    public async Task ChangedFormatIsReportedAndPricesInHandStillSent()
    {
        ServeThreeDays();
        var feed = Feed();
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        _time.Advance(TimeSpan.FromMinutes(10));
        _stub.Ree(Dec15, """{"included":[]}""");
        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.Equal(ProviderStatusCodes.ServiceChanged, feed.Status!.Code);
    }

    [Fact]
    public async Task EsiosTroubleDoesNotHideImport()
    {
        ServeThreeDays(surplus: false);
        _stub.Esios(Dec13, "{}", HttpStatusCode.ServiceUnavailable);
        _stub.Esios(Dec14, "{}", HttpStatusCode.ServiceUnavailable);
        _stub.Esios(Dec15, "{}", HttpStatusCode.ServiceUnavailable);
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.All(data.Slots, slot => Assert.Null(slot.Export));
        Assert.Equal(ProviderStatusCodes.Unreachable, feed.Status!.Code);
        Assert.False(feed.Status.NeedsOwner);
    }

    [Fact]
    public async Task ReadsAtMostEveryFiveMinutesAndACompletePastDayOnce()
    {
        ServeThreeDays();
        var feed = Feed();

        await feed.GetPricesAsync(Spain, CancellationToken.None);
        _time.Advance(TimeSpan.FromMinutes(1));
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(1, _stub.ReeCalls(Dec14));
        Assert.Equal(1, _stub.EsiosCalls(Dec14));

        _time.Advance(TimeSpan.FromMinutes(5));
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(1, _stub.ReeCalls(Dec13));
        Assert.Equal(1, _stub.EsiosCalls(Dec13));
        Assert.Equal(2, _stub.ReeCalls(Dec14));
        Assert.Equal(2, _stub.EsiosCalls(Dec15));
    }

    [Fact]
    public async Task TomorrowIsAskedAgainOnceItIsDue()
    {
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 19, 0, 0, TimeSpan.Zero));
        _stub.Ree(Dec13, Fixtures.Ree(Dec13));
        _stub.Ree(Dec14, Fixtures.Ree(Dec14));
        var feed = Feed(token: null);
        await feed.GetPricesAsync(Spain, CancellationToken.None);

        _stub.Ree(Dec15, Fixtures.Ree(Dec15));
        _time.Advance(TimeSpan.FromMinutes(6));
        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(2, _stub.ReeCalls(Dec15));
        Assert.Equal(3 * 96, data.Slots.Count);
        Assert.True(feed.TomorrowComplete);
    }

    [Fact]
    public async Task ClockChangeDayPassesTheRules()
    {
        var day = new DateOnly(2026, 10, 25);
        _time = new FakeTimeProvider(new DateTimeOffset(2026, 10, 25, 12, 0, 0, TimeSpan.Zero));
        _stub.Ree(day, Fixtures.File("ree-2026-10-25.json"));
        _stub.Esios(day, Fixtures.File("esios-1739-synthetic-2026-10-25.json"));
        var feed = Feed();

        var data = await feed.GetPricesAsync(Spain, CancellationToken.None);

        Assert.Equal(100, data.Slots.Count);
        Assert.Empty(GridPriceDataRules.Check(data, "EUR", data.IssuedAt));
    }
}
