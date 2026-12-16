using Gleanvolt.Feeds;
using Gleanvolt.Plugin.Pvpc.Resources;
using Gleanvolt.Plugins;
using Gleanvolt.Providers.Client.GridPrice;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.GridPrice;

namespace Gleanvolt.Plugin.Pvpc;

/// <summary>
/// The import and export prices for Gleanvolt: what the SDK asks after every hello and every refresh request, and what
/// <see cref="EveningPoller"/> publishes unprompted. Each answer carries yesterday, today and tomorrow as Madrid days,
/// whatever Gleanvolt's zone, priced by <see cref="GridTerms"/>.
///
/// <para>A day is read at most once every <see cref="PvpcOptions.MinimumTimeBetweenReads"/>, and a complete past day
/// never again. The surplus price is read only with a token; without one, or with one ESIOS refuses, the import prices
/// still go out and the status asks the owner for it. A failed read keeps the copy in hand and says so; with no slot
/// at all to publish the call throws, and Gleanvolt keeps what it stored.</para>
/// </summary>
public sealed class PvpcFeed : PluginFeed, IGridPriceSource
{
    private readonly ReeClient _ree;
    private readonly EsiosClient _esios;
    private readonly EsiosToken _token;
    private readonly PvpcOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<PvpcFeed> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Each day read, or null when the source has none yet, with when it was read.
    private readonly Dictionary<DateOnly, (ReeDay? Day, DateTimeOffset ReadAt)> _reeDays = [];
    private readonly Dictionary<DateOnly, (SurplusDay? Day, DateTimeOffset ReadAt)> _surplusDays = [];

    public PvpcFeed(ReeClient ree, EsiosClient esios, EsiosToken token, PvpcOptions options, TimeProvider time, ILogger<PvpcFeed> logger)
    {
        _ree = ree;
        _esios = esios;
        _token = token;
        _options = options;
        _time = time;
        _logger = logger;

        // A new token: the surplus days are read again with it.
        _token.Changed += () =>
        {
            lock (_surplusDays)
            {
                _surplusDays.Clear();
            }
        };
    }

    /// <summary>The prices last returned, for the page: empty until the first answer.</summary>
    public IReadOnlyList<GridPriceSlot> LastPrices { get; private set; } = [];

    /// <summary>The currency of <see cref="LastPrices"/>, or null.</summary>
    public string? LastCurrency { get; private set; }

    /// <summary>Whether tomorrow (in Madrid) has every hour's price, both directions when there is a token.</summary>
    public bool TomorrowComplete { get; private set; }

    /// <summary>REE's last update of the PVPC in hand, for the attribution its terms ask for.</summary>
    public DateTimeOffset? ReeUpdatedAt { get; private set; }

    /// <summary>ESIOS's last update of the surplus price in hand.</summary>
    public DateTimeOffset? EsiosUpdatedAt { get; private set; }

    public async Task<GridPriceData> GetPricesAsync(GridPriceWelcome site, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(site);

        if (!GridTerms.Supports(site.Currency))
        {
            var words = Say.Of(nameof(PageText.OnlyEur)).Format(site.Currency);
            NeedsOwner(words, ProviderStatusCodes.NotSetUp);
            throw new InvalidOperationException(words.En);
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var now = _time.GetUtcNow();
            var today = Madrid.DayOf(now);
            DateOnly[] wanted = [today.AddDays(-1), today, today.AddDays(1)];
            var token = _token.Current;
            ReadFailedException? reeFailure = null, esiosFailure = null;

            Forget(_reeDays, wanted);
            lock (_surplusDays)
            {
                Forget(_surplusDays, wanted);
            }

            foreach (var day in wanted)
            {
                if (NeedsRead(_reeDays, day, today, now, held => held is { Complete: true }))
                {
                    try
                    {
                        _reeDays[day] = (await _ree.GetDayAsync(day, cancellationToken).ConfigureAwait(false), now);
                    }
                    catch (ReadFailedException ex)
                    {
                        _logger.LogWarning("Reading REE for {Day} failed: {Reason}", day, ex.Message);
                        reeFailure ??= ex;
                    }
                }

                if (token is null)
                {
                    continue;
                }

                bool read;
                lock (_surplusDays)
                {
                    read = NeedsRead(_surplusDays, day, today, now, held => held is { Complete: true });
                }

                // After a refusal the other days would only be refused too.
                if (read && esiosFailure?.Failure != ReadFailure.TokenRefused)
                {
                    try
                    {
                        var surplus = await _esios.GetDayAsync(day, token, cancellationToken).ConfigureAwait(false);
                        lock (_surplusDays)
                        {
                            _surplusDays[day] = (surplus, now);
                        }
                    }
                    catch (ReadFailedException ex)
                    {
                        _logger.LogWarning("Reading ESIOS for {Day} failed: {Reason}", day, ex.Message);
                        esiosFailure ??= ex;
                    }
                }
            }

            var reeDays = _reeDays.Values.Select(held => held.Day).OfType<ReeDay>().ToList();
            List<SurplusDay> surplusDays;
            lock (_surplusDays)
            {
                surplusDays = token is null ? [] : [.. _surplusDays.Values.Select(held => held.Day).OfType<SurplusDay>()];
            }

            var tomorrow = today.AddDays(1);
            TomorrowComplete = reeDays.Any(day => day.Date == tomorrow && day.Complete)
                && (token is null || surplusDays.Any(day => day.Date == tomorrow && day.Complete));
            ReeUpdatedAt = reeDays.Select(day => day.UpdatedAt).Max();
            EsiosUpdatedAt = surplusDays.Select(day => day.UpdatedAt).Max();

            var slots = GridTerms.Apply(reeDays, surplusDays);
            Report(reeFailure, esiosFailure, token is null, slots.Count == 0);

            if (slots.Count == 0)
            {
                throw new InvalidOperationException(StatusWords?.En ?? "REE has no prices.");
            }

            LastPrices = slots;
            LastCurrency = GridTerms.Currency;
            Published(now);
            return new GridPriceData(now, null, GridTerms.Currency, slots);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void Forget<T>(Dictionary<DateOnly, (T Day, DateTimeOffset ReadAt)> days, DateOnly[] wanted)
    {
        foreach (var day in days.Keys.Except(wanted).ToList())
        {
            days.Remove(day);
        }
    }

    // Read unless the copy in hand is a complete past day, or younger than the minimum time between reads.
    private bool NeedsRead<T>(Dictionary<DateOnly, (T? Day, DateTimeOffset ReadAt)> days, DateOnly day, DateOnly today, DateTimeOffset now, Func<T?, bool> complete)
        where T : class =>
        !days.TryGetValue(day, out var held)
        || (!(day < today && complete(held.Day)) && now - held.ReadAt >= _options.MinimumTimeBetweenReads);

    // REE's trouble first (it is the import price), then the owner's token, then ESIOS's trouble.
    private void Report(ReadFailedException? ree, ReadFailedException? esios, bool noToken, bool nothing)
    {
        if (ree is not null)
        {
            Unhealthy(Failure(ree, "REE"), Code(ree));
        }
        else if (esios is { Failure: ReadFailure.TokenRefused })
        {
            NeedsOwner(Say.Of(nameof(PageText.TokenRefused)), ProviderStatusCodes.Refused);
        }
        else if (noToken)
        {
            NeedsOwner(Say.Of(nameof(PageText.NoToken)), ProviderStatusCodes.NotSetUp);
        }
        else if (esios is not null)
        {
            Unhealthy(Failure(esios, "ESIOS"), Code(esios));
        }
        else if (nothing)
        {
            Unhealthy(Say.Of(nameof(PageText.NoPrices)), ProviderStatusCodes.Unreachable);
        }
        else
        {
            Healthy();
        }
    }

    private static Words Failure(ReadFailedException failure, string source) => failure.Failure switch
    {
        ReadFailure.RateLimited => Say.Of(nameof(PageText.RateLimited)).Format(source),
        ReadFailure.ServiceChanged => Say.Of(nameof(PageText.ServiceChanged)).Format(source),
        _ => Say.Of(nameof(PageText.Unreachable)).Format(source, failure.Message),
    };

    private static string Code(ReadFailedException failure) => failure.Failure switch
    {
        ReadFailure.RateLimited => ProviderStatusCodes.RateLimited,
        ReadFailure.ServiceChanged => ProviderStatusCodes.ServiceChanged,
        _ => ProviderStatusCodes.Unreachable,
    };
}
