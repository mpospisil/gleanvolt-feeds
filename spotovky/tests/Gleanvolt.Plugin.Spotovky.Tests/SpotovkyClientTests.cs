using System.Net;

namespace Gleanvolt.Plugin.Spotovky.Tests;

public sealed class SpotovkyClientTests
{
    private static readonly DateOnly Dec5 = new(2026, 12, 5);
    private static readonly DateOnly ClocksBack = new(2026, 10, 25);

    [Fact]
    public async Task ReadsSlots()
    {
        var stub = new SpotovkyFixture.Stub().Day(Dec5, SpotovkyFixture.Day20261205);

        var day = await SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None);

        Assert.NotNull(day);
        Assert.Equal(Dec5, day.Date);
        Assert.True(day.Complete);
        Assert.Equal(4, day.Slots.Count);
        var first = day.Slots[0];
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 23, 0, 0, TimeSpan.Zero), first.Start);
        Assert.Equal(first.Start.AddMinutes(15), first.End);
        Assert.Equal(6.32m, first.Czk);
        Assert.Equal(259.22m, first.EurPerMwh);
        Assert.Equal(-0.5m, day.Slots[2].Czk);
        Assert.Equal(1, stub.Calls("/v2/prices/2026-12-05"));
    }

    [Fact]
    public async Task NotPublishedIsNull()
    {
        var stub = new SpotovkyFixture.Stub();

        Assert.Null(await SpotovkyFixture.Client(stub).GetDayAsync(new DateOnly(2026, 12, 7), CancellationToken.None));
    }

    [Fact]
    public async Task DstDayKeepsOrder()
    {
        var stub = new SpotovkyFixture.Stub().Day(ClocksBack, SpotovkyFixture.Day(ClocksBack));

        var day = await SpotovkyFixture.Client(stub).GetDayAsync(ClocksBack, CancellationToken.None);

        Assert.NotNull(day);
        Assert.Equal(100, day.Slots.Count);
        for (var i = 1; i < day.Slots.Count; i++)
        {
            Assert.True(day.Slots[i].Start > day.Slots[i - 1].Start);
            Assert.Equal(day.Slots[i].Start, day.Slots[i - 1].End);
        }
    }

    [Fact]
    public async Task ResolutionSetsEnd()
    {
        var stub = new SpotovkyFixture.Stub().Day(Dec5, SpotovkyFixture.Day(Dec5, resolution: "PT60M"));

        var day = await SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None);

        Assert.NotNull(day);
        Assert.Equal(24, day.Slots.Count);
        Assert.Equal(day.Slots[0].Start.AddMinutes(60), day.Slots[0].End);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, ReadFailure.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.BadRequest, ReadFailure.ServiceChanged)]
    public async Task StatusMapsToFailure(HttpStatusCode status, ReadFailure expected)
    {
        var stub = new SpotovkyFixture.Stub { Always = status };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None));

        Assert.Equal(expected, ex.Failure);
    }

    [Fact]
    public async Task NetworkFailureIsUnreachable()
    {
        var stub = new SpotovkyFixture.Stub { Throw = new HttpRequestException("no route") };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None));

        Assert.Equal(ReadFailure.Unreachable, ex.Failure);
    }

    [Fact]
    public async Task TimeoutIsUnreachable()
    {
        var stub = new SpotovkyFixture.Stub { Throw = new TaskCanceledException("timed out") };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None));

        Assert.Equal(ReadFailure.Unreachable, ex.Failure);
    }

    [Fact]
    public async Task CallerCancellingIsNotAFailure()
    {
        var stub = new SpotovkyFixture.Stub { Throw = new TaskCanceledException("cancelled") };
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpotovkyFixture.Client(stub).GetDayAsync(Dec5, cts.Token));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"version":3,"date":"2026-12-05","resolution":"PT15M","complete":true,"slots":[]}""")]
    [InlineData("""{"version":2,"date":"2026-12-05","resolution":"P1D","complete":true,"slots":[]}""")]
    [InlineData("""{"version":2,"date":"2026-12-05","resolution":"PT15M","complete":true,"slots":[{"czk":1.0,"eur":40.0}]}""")]
    [InlineData("""{"version":2,"date":"2026-12-05","resolution":"PT15M","complete":true}""")]
    public async Task UnexpectedAnswerIsServiceChanged(string body)
    {
        var stub = new SpotovkyFixture.Stub().Day(Dec5, body);

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => SpotovkyFixture.Client(stub).GetDayAsync(Dec5, CancellationToken.None));

        Assert.Equal(ReadFailure.ServiceChanged, ex.Failure);
    }
}
