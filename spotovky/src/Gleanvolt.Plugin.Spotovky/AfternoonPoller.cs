using Gleanvolt.Providers.Client.ExportPrice;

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
    private static readonly TimeOnly FinalRate = new(15, 15);
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    private DateOnly? _rateDoneOn;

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

            now = time.GetUtcNow();
            if (!ShouldPublish(now, feed.TomorrowComplete, _rateDoneOn))
            {
                continue;
            }

            var result = await connection.PublishNowAsync(stoppingToken).ConfigureAwait(false);
            if (result is null)
            {
                logger.LogInformation("Not connected to Gleanvolt; the next quarter hour tries again.");
            }
            else if (result.Accepted)
            {
                var local = TimeZoneInfo.ConvertTime(now, SpotovkyFeed.Prague);
                if (TimeOnly.FromDateTime(local.DateTime) >= FinalRate)
                {
                    _rateDoneOn = DateOnly.FromDateTime(local.DateTime);
                }
            }
        }
    }
}
