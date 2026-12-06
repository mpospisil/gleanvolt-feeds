using Gleanvolt.Providers.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gleanvolt.Plugin.Spotovky.Tests;

public sealed class AfternoonPollerTests
{
    private static readonly TimeZoneInfo Prague = TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");
    private static readonly DateOnly Today = new(2026, 12, 5);

    // A Prague time on 5 December 2026 (or a later day), as an instant.
    private static DateTimeOffset At(int hour, int minute, int day = 5) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, day, hour, minute, 0), Prague));

    [Theory]
    [InlineData(12, 55, false)]
    [InlineData(13, 0, true)]
    [InlineData(14, 0, true)]
    [InlineData(15, 30, true)]
    public void WaitsForTomorrowFromOneToHalfPastThree(int hour, int minute, bool expected) =>
        Assert.Equal(expected, AfternoonPoller.ShouldPublish(At(hour, minute), tomorrowComplete: false, rateDoneOn: Today));

    [Fact]
    public void NotAfterHalfPastThreeOnceTheRateIsDone() =>
        Assert.False(AfternoonPoller.ShouldPublish(At(15, 31), tomorrowComplete: false, rateDoneOn: Today));

    [Fact]
    public void CompleteTomorrowNeedsNoPollingBeforeTheRate()
    {
        Assert.False(AfternoonPoller.ShouldPublish(At(14, 0), tomorrowComplete: true, rateDoneOn: null));
        Assert.False(AfternoonPoller.ShouldPublish(At(15, 0), tomorrowComplete: true, rateDoneOn: null));
    }

    [Fact]
    public void OnceForTheFinalRate()
    {
        Assert.True(AfternoonPoller.ShouldPublish(At(15, 15), tomorrowComplete: true, rateDoneOn: null));
        Assert.False(AfternoonPoller.ShouldPublish(At(15, 30), tomorrowComplete: true, rateDoneOn: Today));
    }

    [Fact]
    public void ALateStartStillPublishesTheRate() =>
        Assert.True(AfternoonPoller.ShouldPublish(At(16, 0), tomorrowComplete: true, rateDoneOn: Today.AddDays(-1)));

    [Fact]
    public void NothingInTheMorning() =>
        Assert.False(AfternoonPoller.ShouldPublish(At(10, 0, day: 6), tomorrowComplete: false, rateDoneOn: Today));

    [Fact]
    public async Task AFailingPublishDoesNotStopThePoller()
    {
        var poller = new AfternoonPollerState();

        await poller.TickAsync(At(14, 0), tomorrowComplete: false, _ => throw new InvalidOperationException("the connection dropped"), NullLogger.Instance, CancellationToken.None);

        Assert.Null(poller.RateDoneOn);
    }

    [Fact]
    public async Task AnAcceptedPublishAfterTheRateIsRemembered()
    {
        var poller = new AfternoonPollerState();

        await poller.TickAsync(At(15, 15), tomorrowComplete: true, _ => Task.FromResult<PublishResult?>(new PublishResult(true, [])), NullLogger.Instance, CancellationToken.None);

        Assert.Equal(Today, poller.RateDoneOn);
    }
}
