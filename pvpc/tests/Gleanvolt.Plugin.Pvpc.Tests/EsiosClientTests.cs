using System.Net;

namespace Gleanvolt.Plugin.Pvpc.Tests;

public sealed class EsiosClientTests
{
    private const string Token = "test-token-not-real";
    private static readonly DateOnly Dec14 = new(2026, 12, 14);

    private static async Task<SurplusDay?> Read(DateOnly day, string body)
    {
        var stub = new Fixtures.Stub().Esios(day, body);
        return await Fixtures.NewEsiosClient(stub).GetDayAsync(day, Token, CancellationToken.None);
    }

    [Fact]
    public async Task ReadsTheRealAnswer()
    {
        // ESIOS's own answer for 14 December (the latest day, which it serves without a token), in the dated query's shape.
        var day = await Read(Dec14, Fixtures.File("esios-1739-latest-2026-12-14.json"));

        Assert.NotNull(day);
        Assert.True(day.Complete);
        Assert.Equal(24, day.Hours.Count);
        Assert.Equal(new PricePoint(new(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), new(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), 218.8m), day.Hours[0]);
        Assert.Equal(211.54m, day.Hours[^1].EurPerMwh);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 19, 46, 41, TimeSpan.Zero), day.UpdatedAt);
    }

    [Fact]
    public async Task ClockChangeDays()
    {
        var spring = await Read(new(2026, 3, 29), Fixtures.File("esios-1739-synthetic-2026-03-29.json"));
        var autumn = await Read(new(2026, 10, 25), Fixtures.File("esios-1739-synthetic-2026-10-25.json"));

        Assert.Equal(23, spring!.Hours.Count);
        Assert.True(spring.Complete);
        Assert.Equal(25, autumn!.Hours.Count);
        Assert.True(autumn.Complete);
        for (var i = 1; i < autumn.Hours.Count; i++)
        {
            Assert.Equal(autumn.Hours[i - 1].End, autumn.Hours[i].Start);
        }
    }

    [Fact]
    public async Task NegativeKeepsItsSign()
    {
        var day = await Read(new(2026, 3, 29), Fixtures.File("esios-1739-synthetic-2026-03-29.json"));

        Assert.Equal(-10.62m, day!.Hours.Min(h => h.EurPerMwh));
        Assert.Equal(-0.5m, day.Hours.Single(h => h.Start == new DateTimeOffset(2026, 3, 29, 6, 0, 0, TimeSpan.Zero)).EurPerMwh);
    }

    [Fact]
    public async Task TheTokenGoesInTheHeaderOnly()
    {
        var stub = new Fixtures.Stub().Esios(Dec14, Fixtures.Esios(Dec14));

        await Fixtures.NewEsiosClient(stub).GetDayAsync(Dec14, " " + Token + " ", CancellationToken.None);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(Token, Assert.Single(request.Headers.GetValues("x-api-key")));
        Assert.DoesNotContain(Token, request.RequestUri!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AsksForTheMadridDayInUtc()
    {
        Assert.Equal("indicators/1739?start_date=2026-12-13T23:00:00Z&end_date=2026-12-14T22:59:59Z", EsiosClient.PathOf(Dec14));
        Assert.Equal("indicators/1739?start_date=2026-10-24T22:00:00Z&end_date=2026-10-25T22:59:59Z", EsiosClient.PathOf(new(2026, 10, 25)));
    }

    [Fact]
    public async Task NoValuesYetIsNull() =>
        Assert.Null(await Read(new(2026, 12, 15), Fixtures.EsiosAnswer([])));

    [Fact]
    public async Task ValuesOutsideTheDayAreLeftOut()
    {
        var day = await Read(Dec14, Fixtures.File("esios-1739-latest-2026-12-14.json"));
        var before = await Read(new(2026, 12, 13), Fixtures.File("esios-1739-latest-2026-12-14.json"));

        Assert.Equal(24, day!.Hours.Count);
        Assert.Null(before);
    }

    [Fact]
    public async Task OtherGeographiesAreLeftOut()
    {
        var values = new object[]
        {
            new { value = 90m, datetime_utc = "2026-12-13T23:00:00Z", geo_id = 3 },
            new { value = 999m, datetime_utc = "2026-12-14T00:00:00Z", geo_id = 8741 },
        };

        var day = await Read(Dec14, Fixtures.EsiosAnswer(values));

        Assert.Equal(90m, Assert.Single(day!.Hours).EurPerMwh);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ReadFailure.TokenRefused)]
    [InlineData(HttpStatusCode.Forbidden, ReadFailure.TokenRefused)]
    [InlineData(HttpStatusCode.TooManyRequests, ReadFailure.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ReadFailure.Unreachable)]
    [InlineData(HttpStatusCode.BadRequest, ReadFailure.ServiceChanged)]
    public async Task StatusMapsToFailure(HttpStatusCode status, ReadFailure expected)
    {
        var stub = new Fixtures.Stub { Always = status };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Fixtures.NewEsiosClient(stub).GetDayAsync(Dec14, Token, CancellationToken.None));

        Assert.Equal(expected, ex.Failure);
        Assert.DoesNotContain(Token, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NetworkFailureIsUnreachable()
    {
        var stub = new Fixtures.Stub { Throw = new HttpRequestException("no route") };

        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Fixtures.NewEsiosClient(stub).GetDayAsync(Dec14, Token, CancellationToken.None));

        Assert.Equal(ReadFailure.Unreachable, ex.Failure);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"indicators":[]}""")]
    [InlineData("""{"indicator":{"id":1001,"tiempo":[{"id":4}],"values":[]}}""")]
    [InlineData("""{"indicator":{"id":1739,"tiempo":[{"id":4}],"values":[{"value":90,"datetime_utc":"2026-12-13T23:15:00Z","geo_id":3}]}}""")]
    [InlineData("""{"indicator":{"id":1739,"tiempo":[{"id":4}],"values":[{"datetime_utc":"2026-12-13T23:00:00Z","geo_id":3}]}}""")]
    [InlineData("""{"indicator":{"id":1739,"tiempo":[{"id":4}],"values":[{"value":1,"datetime_utc":"2026-12-13T23:00:00Z"},{"value":2,"datetime_utc":"2026-12-13T23:00:00Z"}]}}""")]
    public async Task UnexpectedAnswerIsServiceChanged(string body)
    {
        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Read(Dec14, body));

        Assert.Equal(ReadFailure.ServiceChanged, ex.Failure);
    }

    [Fact]
    public async Task QuarterHourPricesAreServiceChanged()
    {
        // If REE ever publishes 1739 in 15 minutes, an hour's length would be wrong for three quarters of them.
        var ex = await Assert.ThrowsAsync<ReadFailedException>(() => Read(Dec14, Fixtures.Esios(Dec14, timeId: 154)));

        Assert.Equal(ReadFailure.ServiceChanged, ex.Failure);
    }
}
