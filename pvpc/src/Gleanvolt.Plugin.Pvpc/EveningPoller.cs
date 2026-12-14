using Gleanvolt.Providers.Client.GridPrice;
using Gleanvolt.Providers.Contracts;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// Publishes unprompted while tomorrow's prices are due: every quarter hour from 20:00 to 23:30 Madrid time until
/// tomorrow is complete. REE publishes tomorrow's PVPC and surplus price together, usually between 20:15 and 20:50.
/// Outside those hours Gleanvolt's own hourly request is enough.
/// </summary>
public sealed class EveningPoller(GridPriceProviderConnection connection, PvpcFeed feed, TimeProvider time, ILogger<EveningPoller> logger) : BackgroundService
{
    private static readonly TimeOnly WaitFrom = new(20, 0);
    private static readonly TimeOnly WaitUntil = new(23, 30);
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    /// <summary>Whether to publish at <paramref name="now"/>.</summary>
    public static bool ShouldPublish(DateTimeOffset now, bool tomorrowComplete)
    {
        var time = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Madrid.Zone).DateTime);
        return !tomorrowComplete && time >= WaitFrom && time <= WaitUntil;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = time.GetUtcNow();
            var next = new DateTimeOffset(now.Ticks - now.Ticks % Step.Ticks, TimeSpan.Zero) + Step;
            await Task.Delay(next - now, time, stoppingToken).ConfigureAwait(false);

            await TickAsync(time.GetUtcNow(), feed.TomorrowComplete, connection.PublishNowAsync, logger, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// One quarter hour: publish when <see cref="ShouldPublish"/> says so. A publish that fails is logged, never thrown:
    /// an exception out of a background service would stop the plugin.
    /// </summary>
    internal static async Task TickAsync(DateTimeOffset now, bool tomorrowComplete, Func<CancellationToken, Task<PublishResult?>> publish, ILogger logger, CancellationToken cancellationToken)
    {
        if (!ShouldPublish(now, tomorrowComplete))
        {
            return;
        }

        try
        {
            if (await publish(cancellationToken).ConfigureAwait(false) is null)
            {
                logger.LogInformation("Nothing was published (not connected, or no prices); the next quarter hour tries again.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Publishing the prices failed ({Reason}); the next quarter hour tries again.", ex.Message);
        }
    }
}
