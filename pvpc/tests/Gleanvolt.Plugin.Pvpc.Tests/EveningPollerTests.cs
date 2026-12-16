using Gleanvolt.Providers.Contracts;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gleanvolt.Plugin.Pvpc.Tests;

public sealed class EveningPollerTests
{
    // A Madrid time on 14 December 2026, as an instant.
    private static DateTimeOffset At(int hour, int minute) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 12, 14, hour, minute, 0), Madrid.Zone));

    [Theory]
    [InlineData(19, 45, false)]
    [InlineData(20, 0, true)]
    [InlineData(20, 30, true)]
    [InlineData(23, 30, true)]
    [InlineData(23, 45, false)]
    [InlineData(13, 0, false)]
    public void WaitsForTomorrowInTheEvening(int hour, int minute, bool expected) =>
        Assert.Equal(expected, EveningPoller.ShouldPublish(At(hour, minute), tomorrowComplete: false));

    [Fact]
    public void ACompleteTomorrowNeedsNoPolling() =>
        Assert.False(EveningPoller.ShouldPublish(At(20, 30), tomorrowComplete: true));

    [Fact]
    public void MadridTimeInSummerToo()
    {
        // 20:15 in Madrid in July is 18:15 UTC.
        Assert.True(EveningPoller.ShouldPublish(new DateTimeOffset(2026, 7, 1, 18, 15, 0, TimeSpan.Zero), tomorrowComplete: false));
        Assert.False(EveningPoller.ShouldPublish(new DateTimeOffset(2026, 7, 1, 17, 45, 0, TimeSpan.Zero), tomorrowComplete: false));
    }

    [Fact]
    public async Task AFailingPublishDoesNotStopThePoller() =>
        await EveningPoller.TickAsync(At(20, 30), tomorrowComplete: false, _ => throw new InvalidOperationException("the connection dropped"), NullLogger.Instance, CancellationToken.None);

    [Fact]
    public async Task PublishesWhenDue()
    {
        var calls = 0;

        await EveningPoller.TickAsync(At(20, 30), tomorrowComplete: false, _ => { calls++; return Task.FromResult<PublishResult?>(new PublishResult(true, [])); }, NullLogger.Instance, CancellationToken.None);
        await EveningPoller.TickAsync(At(12, 0), tomorrowComplete: false, _ => { calls++; return Task.FromResult<PublishResult?>(new PublishResult(true, [])); }, NullLogger.Instance, CancellationToken.None);

        Assert.Equal(1, calls);
    }
}
