using System.Net;

namespace Gleanvolt.Plugin.Pvpc.Tests;

public sealed class ReeClientTests
{
    private static readonly DateOnly Dec14 = new(2026, 12, 14);
    private static readonly DateOnly SpringForward = new(2026, 3, 29);
    private static readonly DateOnly FallBack = new(2026, 10, 25);

    private static async Task<ReeDay?> Read(DateOnly day, string body)
    {
        var stub = new Fixtures.Stub().Ree(day, body);
        return await Fixtures.NewReeClient(stub).GetDayAsync(day, CancellationToken.None);
    }

    private static void Contiguous(IReadOnlyList<PricePoint> points, DateOnly day)
    {
        Assert.Equal(Madrid.StartOf(day), points[0].Start);
        Assert.Equal(Madrid.StartOf(day.AddDays(1)), points[^1].End);
        for (var i = 1; i < points.Count; i++)
        {
            Assert.Equal(points[i - 1].End, points[i].Start);
        }

        Assert.All(points, p => Assert.Equal(TimeSpan.Zero, p.Start.Offset));
    }

    [Fact]
    public async Task ReadsARealDay()
    {
        var day = await Read(Dec14, Fixtures.File("ree-2026-12-14.json"));

        Assert.NotNull(day);
        Assert.True(day.Complete);
        Assert.Equal(24, day.Pvpc.Count);
        Assert.Equal(96, day.Spot.Count);

        // 00:00 in Madrid is 23:00 UTC the day before; REE's €/MWh as published.
        Assert.Equal(new PricePoint(new(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), 212.77m), day.Pvpc[0]);
        Assert.Equal(new PricePoint(new(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), new(2026, 12, 13, 23, 15, 0, TimeSpan.Zero), 228.4m), day.Spot[0]);
        Assert.Equal(181.77m, day.Pvpc[4].EurPerMwh);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 19, 46, 41, TimeSpan.Zero), day.UpdatedAt);
        Contiguous(day.Pvpc, Dec14);
        Contiguous(day.Spot, Dec14);
    }

    [Fact]
    public async Task SpringClockChangeHas23Hours()
    {
        var day = await Read(SpringForward, Fixtures.File("ree-2026-03-29.json"));

        Assert.NotNull(day);
        Assert.True(day.Complete);
        Assert.Equal(23, day.Pvpc.Count);
        Assert.Equal(92, day.Spot.Count);
        Contiguous(day.Pvpc, SpringForward);
        Contiguous(day.Spot, SpringForward);

        // 01:00+01:00 is 00:00 UTC, and the next hour REE sends is 03:00+02:00, 01:00 UTC: no 02:00 local.
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 0, 0, 0, TimeSpan.Zero), day.Pvpc[1].Start);
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), day.Pvpc[2].Start);
        Assert.DoesNotContain(day.Pvpc, h => TimeZoneInfo.ConvertTime(h.Start, Madrid.Zone).Hour == 2);
    }

    [Fact]
    public async Task AutumnClockChangeHas25HoursWithTheRepeatedHourTwice()
    {
        var day = await Read(FallBack, Fixtures.File("ree-2026-10-25.json"));

        Assert.NotNull(day);
        Assert.True(day.Complete);
        Assert.Equal(25, day.Pvpc.Count);
        Assert.Equal(100, day.Spot.Count);
        Contiguous(day.Pvpc, FallBack);
        Contiguous(day.Spot, FallBack);

        // 02:00+02:00 (00:00 UTC) and 02:00+01:00 (01:00 UTC): two hours, two prices, in order.
        Assert.Equal(new PricePoint(new(2026, 10, 25, 0, 0, 0, TimeSpan.Zero), new(2026, 10, 25, 1, 0, 0, TimeSpan.Zero), 226.3m), day.Pvpc[2]);
        Assert.Equal(new PricePoint(new(2026, 10, 25, 1, 0, 0, TimeSpan.Zero), new(2026, 10, 25, 2, 0, 0, TimeSpan.Zero), 212.01m), day.Pvpc[3]);
    }

    [Fact]
    public async Task NegativeSpotKeepsItsSign()
    {
        var day = await Read(SpringForward, Fixtures.File("ree-2026-03-29.json"));

        Assert.Equal(-10m, day!.Spot.Min(s => s.EurPerMwh));
    }

    [Fact]
    public async Task NotPublishedIsNull()
    {
        var stub = new Fixtures.Stub().Answer(ReeClient.PathOf(new(2026, 12, 17)), Fixtures.File("ree-not-published-2026-12-17.json"), HttpStatusCode.BadGateway);

        Assert.Null(await Fixtures.NewReeClient(stub).GetDayAsync(new DateOnly(2026, 12, 17), CancellationToken.None));
    }

    [Fact]
    public async Task SpotWithoutPvpcIsAnIncompleteDay()
    {
        // Tomorrow between the spot's publication (about 13:00) and the PVPC's (about 20:15).
        var day = await Read(Dec14, Fixtures.Ree(Dec14, pvpcHours: 0));

        Assert.NotNull(day);
        Assert.Empty(day.Pvpc);
        Assert.Equal(96, day.Spot.Count);
        Assert.False(day.Complete);
    }

    [Fact]
    public async Task PartPublishedIsIncomplete()
    {
        var day = await Read(Dec14, Fixtures.Ree(Dec14, pvpcHours: 20));

        Assert.Equal(20, day!.Pvpc.Count);
        Assert.False(day.Complete);
    }

    [Fact]
    public async Task HourlySpotOfOlderDays()
    {
        var day = await Read(Dec14, Fixtures.Ree(Dec14, spotMinutes: 60));

        Assert.Equal(24, day!.Spot.Count);
        Assert.Equal(TimeSpan.FromHours(1), day.Spot[0].End - day.Spot[0].Start);
    }

    [Fact]
    public void AsksForTheMadridDayInPeninsula() =>
        Assert.Equal(
            "es/datos/mercados/precios-mercados-tiempo-real?start_date=2026-12-14T00:00&end_date=2026-12-14T23:59&time_trunc=hour&geo_limit=peninsular",
            ReeClient.PathOf(Dec14));

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, ReadFailure.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.BadGateway, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.BadRequest, ReadFailure.ServiceChanged)]
    [InlineData(HttpStatusCode.NotFound, ReadFailure.ServiceChanged)]
    public async Task StatusMapsToFailure(HttpStatusCode status, ReadFailure expected)
    {
        var stub = new Fixtures.Stub { Always = status };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Fixtures.NewReeClient(stub).GetDayAsync(Dec14, CancellationToken.None));

        Assert.Equal(expected, ex.Failure);
    }

    [Fact]
    public async Task NetworkFailureIsUnreachable()
    {
        var stub = new Fixtures.Stub { Throw = new HttpRequestException("no route") };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Fixtures.NewReeClient(stub).GetDayAsync(Dec14, CancellationToken.None));

        Assert.Equal(ReadFailure.Unreachable, ex.Failure);
    }

    [Fact]
    public async Task TimeoutIsUnreachable()
    {
        var stub = new Fixtures.Stub { Throw = new TaskCanceledException("timed out") };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Fixtures.NewReeClient(stub).GetDayAsync(Dec14, CancellationToken.None));

        Assert.Equal(ReadFailure.Unreachable, ex.Failure);
    }

    [Fact]
    public async Task CallerCancellingIsNotAFailure()
    {
        var stub = new Fixtures.Stub { Throw = new TaskCanceledException("cancelled") };
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Fixtures.NewReeClient(stub).GetDayAsync(Dec14, cts.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"data":{}}""")]
    [InlineData("""{"included":[]}""")]
    [InlineData("""{"included":[{"id":"1001","attributes":{"values":[{"value":200,"datetime":"2026-12-14T00:00:00.000+01:00"}]}}]}""")]
    [InlineData("""{"included":[{"id":"600","attributes":{"values":[{"value":"x","datetime":"2026-12-14T00:00:00.000+01:00"}]}}]}""")]
    [InlineData("""{"included":[{"id":"600","attributes":{"values":[{"value":100,"datetime":"2026-12-20T00:00:00.000+01:00"}]}}]}""")]
    [InlineData("""{"included":[{"id":"600","attributes":{"values":[{"value":100,"datetime":"2026-12-14T23:30:00.000+01:00"}]}}]}""")]
    [InlineData("""{"included":[{"id":"600","attributes":{}}]}""")]
    public async Task UnexpectedAnswerIsServiceChanged(string body)
    {
        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Read(Dec14, body));

        Assert.Equal(ReadFailure.ServiceChanged, ex.Failure);
    }
}
