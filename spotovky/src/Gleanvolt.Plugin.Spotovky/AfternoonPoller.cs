using Gleanvolt.Providers.Client.ExportPrice;
using Gleanvolt.Providers.Contracts;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// Publishes unprompted while tomorrow's prices are due: every quarter hour from 13:00 to 15:30 Prague time until
/// tomorrow is complete (spotovky.cz has it from about 13:05), and once each day from 15:15, after spotovky.cz
/// republishes today and tomorrow with ČNB's final rate at 15:00. The quarter of an hour's grace outlasts the feed's
/// 5-minute reuse of a read, so the publish carries the new rate. Slots that ended before then keep the earlier one:
/// Gleanvolt never rewrites a price that has ended.
/// </summary>
public sealed class AfternoonPoller(ExportPriceProviderConnection connection, SpotovkyFeed feed, TimeProvider time, ILogger<AfternoonPoller> logger) : BackgroundService
{
    private static readonly TimeOnly WaitFrom = new(13, 0);
    private static readonly TimeOnly WaitUntil = new(15, 30);
    internal static readonly TimeOnly FinalRate = new(15, 15);
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    private readonly AfternoonPollerState _state = new();

    /// <summary>Whether to publish at <paramref name="now"/>.</summary>
    /// <param name="now">The moment.</param>
    /// <param name="tomorrowComplete">Whether tomorrow has been read in full.</param>
    /// <param name="rateDoneOn">The Prague day the final-rate publish last went out, or null.</param>
    public static bool ShouldPublish(DateTimeOffset now, bool tomorrowComplete, DateOnly? rateDoneOn)
    {
        var local = TimeZoneInfo.ConvertTime(now, SpotovkyFeed.Prague);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var today = DateOnly.FromDateTime(local.DateTime);

        return (!tomorrowComplete && time >= WaitFrom && time <= WaitUntil)
            || (time >= FinalRate && rateDoneOn != today);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = time.GetUtcNow();
            var next = new DateTimeOffset(now.Ticks - now.Ticks % Step.Ticks, TimeSpan.Zero) + Step;
            await Task.Delay(next - now, time, stoppingToken).ConfigureAwait(false);

            await _state.TickAsync(time.GetUtcNow(), feed.TomorrowComplete, connection.PublishNowAsync, logger, stoppingToken).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// One quarter hour of <see cref="AfternoonPoller"/>: publish when <see cref="AfternoonPoller.ShouldPublish"/> says so,
/// and remember the day the final-rate publish was accepted. A publish that fails is logged, never thrown: an exception
/// out of a background service would stop the plugin.
/// </summary>
internal sealed class AfternoonPollerState
{
    /// <summary>The Prague day the final-rate publish was accepted, or null.</summary>
    public DateOnly? RateDoneOn { get; private set; }

    public async Task TickAsync(DateTimeOffset now, bool tomorrowComplete, Func<CancellationToken, Task<PublishResult?>> publish, ILogger logger, CancellationToken cancellationToken)
    {
        if (!AfternoonPoller.ShouldPublish(now, tomorrowComplete, RateDoneOn))
        {
            return;
        }

        PublishResult? result;
        try
        {
            result = await publish(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Publishing the export prices failed ({Reason}); the next quarter hour tries again.", ex.Message);
            return;
        }

        if (result is null)
        {
            logger.LogInformation("Nothing was published (not connected, or no prices); the next quarter hour tries again.");
            return;
        }

        var local = TimeZoneInfo.ConvertTime(now, SpotovkyFeed.Prague);
        if (result.Accepted && TimeOnly.FromDateTime(local.DateTime) >= AfternoonPoller.FinalRate)
        {
            RateDoneOn = DateOnly.FromDateTime(local.DateTime);
        }
    }
}
