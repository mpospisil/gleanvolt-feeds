using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Spotovky.Resources;
using Gleanvolt.Providers.Client.GridPrice;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.GridPrice;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// The import and export prices for Gleanvolt: what the SDK asks after every hello and every refresh request, and what
/// <see cref="AfternoonPoller"/> publishes unprompted. Each answer carries yesterday, today and tomorrow, as Prague
/// delivery days whatever Gleanvolt's zone (spotovky.cz's days are Prague's), priced by <see cref="GridTerms"/> with
/// the fees in use. Gleanvolt keeps a slot that has ended as it was first stored, so a republish changes the future only.
///
/// <para>A day is read at most once every <see cref="SpotovkyOptions.MinimumTimeBetweenReads"/>, and a complete past
/// day never again. A failed read keeps the copy in hand and says so in the status; with no slot at all to publish the
/// status is set and the call throws, and Gleanvolt keeps what it stored.</para>
/// </summary>
public sealed class SpotovkyFeed : PluginFeed, IGridPriceSource
{
    /// <summary>spotovky.cz's days are Prague's.</summary>
    public static readonly TimeZoneInfo Prague = TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");

    private readonly SpotovkyClient _client;
    private readonly ImportFee _importFee;
    private readonly ExportFee _exportFee;
    private readonly SpotovkyOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<SpotovkyFeed> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Each day read, or null when spotovky.cz has none yet, with when it was read.
    private readonly Dictionary<DateOnly, (SpotovkyDay? Day, DateTimeOffset ReadAt)> _days = [];

    public SpotovkyFeed(SpotovkyClient client, ImportFee importFee, ExportFee exportFee, SpotovkyOptions options, TimeProvider time, ILogger<SpotovkyFeed> logger)
    {
        _client = client;
        _importFee = importFee;
        _exportFee = exportFee;
        _options = options;
        _time = time;
        _logger = logger;
    }

    /// <summary>The prices last returned, for the page: empty until the first answer.</summary>
    public IReadOnlyList<GridPriceSlot> LastPrices { get; private set; } = [];

    /// <summary>The currency of <see cref="LastPrices"/>, or null.</summary>
    public string? LastCurrency { get; private set; }

    /// <summary>Whether tomorrow (in Prague) has been read in full.</summary>
    public bool TomorrowComplete { get; private set; }

    public async Task<GridPriceData> GetPricesAsync(GridPriceWelcome site, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(site);

        if (!GridTerms.Supports(site.Currency))
        {
            var words = Say.Of(nameof(PageText.OnlyCzkEur)).Format(site.Currency);
            NeedsOwner(words, ProviderStatusCodes.NotSetUp);
            throw new InvalidOperationException(words.En);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var now = _time.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Prague).DateTime);
            DateOnly[] wanted = [today.AddDays(-1), today, today.AddDays(1)];
            ReadFailedException? failure = null;

            foreach (var day in _days.Keys.Except(wanted).ToList())
            {
                _days.Remove(day);
            }

            foreach (var day in wanted)
            {
                if (_days.TryGetValue(day, out var held)
                    && ((day < today && held.Day is { Complete: true }) || now - held.ReadAt < _options.MinimumTimeBetweenReads))
                {
                    continue;
                }

                try
                {
                    _days[day] = (await _client.GetDayAsync(day, cancellationToken).ConfigureAwait(false), now);
                }
                catch (ReadFailedException ex)
                {
                    _logger.LogWarning("Reading spotovky.cz for {Day} failed: {Reason}", day, ex.Message);
                    failure ??= ex;
                }
            }

            TomorrowComplete = _days.TryGetValue(today.AddDays(1), out var tomorrow) && tomorrow.Day is { Complete: true };

            var slots = GridTerms.Apply(_days.Values.Select(held => held.Day).OfType<SpotovkyDay>(), site.Currency, _importFee.Current, _exportFee.Current);

            if (failure is not null)
            {
                Report(failure);
            }

            if (slots.Count == 0)
            {
                if (failure is null)
                {
                    Unhealthy(Say.Of(nameof(PageText.NoPrices)), ProviderStatusCodes.Unreachable);
                }

                throw new InvalidOperationException(StatusWords?.En ?? "spotovky.cz has no prices.");
            }

            if (failure is null)
            {
                Healthy();
            }

            LastPrices = slots;
            LastCurrency = site.Currency;
            Published(now);
            return new GridPriceData(now, null, site.Currency, slots);
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Report(ReadFailedException failure)
    {
        switch (failure.Failure)
        {
            case ReadFailure.RateLimited:
                Unhealthy(Say.Of(nameof(PageText.RateLimited)), ProviderStatusCodes.RateLimited);
                break;
            case ReadFailure.ServiceChanged:
                Unhealthy(Say.Of(nameof(PageText.ServiceChanged)), ProviderStatusCodes.ServiceChanged);
                break;
            default:
                Unhealthy(Say.Of(nameof(PageText.Unreachable)).Format(failure.Message), ProviderStatusCodes.Unreachable);
                break;
        }
    }
}
