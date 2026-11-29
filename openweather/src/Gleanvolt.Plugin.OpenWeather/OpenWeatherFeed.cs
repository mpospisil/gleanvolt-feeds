using Gleanvolt.Feeds;
using Gleanvolt.Plugin.OpenWeather.Resources;
using Gleanvolt.Providers.Client.Weather;
using Gleanvolt.Providers.Contracts;
using Gleanvolt.Providers.Contracts.Weather;

namespace Gleanvolt.Plugin.OpenWeather;

/// <summary>
/// The weather for Gleanvolt (gleanvolt#424): what the SDK asks after every hello and every
/// <see cref="IWeatherClient.RefreshRequested"/>. It reads OpenWeatherMap at most once every
/// <see cref="OpenWeatherOptions.MinimumTimeBetweenReads"/> per site and answers sooner requests with that reading, so a
/// reconnecting Gleanvolt costs no burst of calls.
///
/// <para>Every failure becomes a status Gleanvolt shows on its Settings: no key, no location or a refused key needs the
/// owner; an outage, a rate limit or a changed service only says the weather is not being read. Nothing is retried on a
/// clock: the next request from Gleanvolt is the next try.</para>
/// </summary>
public sealed class OpenWeatherFeed : PluginFeed, IWeatherSource
{
    private readonly OpenWeatherClient _client;
    private readonly ApiKey _key;
    private readonly OpenWeatherOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<OpenWeatherFeed> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private WeatherData? _last;
    private WeatherSite? _lastSite;
    private DateTimeOffset? _lastReadAt;

    // Whether the status is about the key (none, or refused), which a new key settles.
    private bool _keyProblem;

    public OpenWeatherFeed(OpenWeatherClient client, ApiKey key, OpenWeatherOptions options, TimeProvider time, ILogger<OpenWeatherFeed> logger)
    {
        ArgumentNullException.ThrowIfNull(key);
        _client = client;
        _key = key;
        _options = options;
        _time = time;
        _logger = logger;

        // Saved or removed on the page: the next request reads with the key in use.
        key.Changed += KeyChanged;
    }

    /// <summary>The newest reading, or null.</summary>
    public WeatherData? LastReading => _last;

    /// <summary>When OpenWeatherMap was last asked, whatever it answered.</summary>
    public DateTimeOffset? LastReadAt => _lastReadAt;

    public async Task<WeatherData?> GetReadingAsync(WeatherSite site, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(site);

        if (_key.Current is not { } key)
        {
            KeyProblem(nameof(PageText.NoKey), ProviderStatusCodes.NotSetUp);
            return null;
        }

        if (site.Latitude is not { } latitude || site.Longitude is not { } longitude)
        {
            Problem(nameof(PageText.NoLocation), ProviderStatusCodes.NotSetUp, needsOwner: true);
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            // Another request may have read while this one waited; the same site's reading is reused.
            if (TooSoon() && site == _lastSite)
            {
                if (_last is not null)
                {
                    Published(_time.GetUtcNow());
                }

                return _last;
            }

            _lastReadAt = _time.GetUtcNow();
            _lastSite = site;

            try
            {
                _last = await _client.GetCurrentAsync(key, latitude, longitude, cancellationToken).ConfigureAwait(false);
                _keyProblem = false;
                Healthy();
                Published(_time.GetUtcNow());
                return _last;
            }
            catch (ReadFailedException ex)
            {
                _logger.LogWarning("Reading OpenWeatherMap failed: {Reason}", ex.Message);
                _last = null;

                switch (ex.Failure)
                {
                    case ReadFailure.Refused:
                        KeyProblem(nameof(PageText.KeyRefused), ProviderStatusCodes.Refused);
                        break;
                    case ReadFailure.RateLimited:
                        Problem(nameof(PageText.RateLimited), ProviderStatusCodes.RateLimited, needsOwner: false);
                        break;
                    case ReadFailure.ServiceChanged:
                        Problem(nameof(PageText.ServiceChanged), ProviderStatusCodes.ServiceChanged, needsOwner: false);
                        break;
                    default:
                        _keyProblem = false;
                        Unhealthy(Say.Of(nameof(PageText.Unreachable)).Format(ex.Message), ProviderStatusCodes.Unreachable);
                        break;
                }

                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The key changed on the page: the next request reads again rather than reuse a reading. With no key the owner is
    /// needed; a new key settles a status about the old one (none, or refused) until the next read says how it does.
    /// </summary>
    public void KeyChanged()
    {
        _lastReadAt = null;
        _last = null;

        if (_key.Current is null)
        {
            KeyProblem(nameof(PageText.NoKey), ProviderStatusCodes.NotSetUp);
        }
        else if (_keyProblem)
        {
            _keyProblem = false;
            Healthy();
        }
        else
        {
            RaiseChanged();
        }
    }

    /// <summary>What OpenWeatherMap made of the key the page just checked: a refused one needs the owner at once.</summary>
    public void KeyChecked(KeyCheck check)
    {
        if (check == KeyCheck.Refused)
        {
            KeyProblem(nameof(PageText.KeyRefused), ProviderStatusCodes.Refused);
        }
    }

    private bool TooSoon() => _lastReadAt is { } at && _time.GetUtcNow() - at < _options.MinimumTimeBetweenReads;

    private void KeyProblem(string text, string code)
    {
        _keyProblem = true;
        NeedsOwner(Say.Of(text), code);
    }

    private void Problem(string text, string code, bool needsOwner)
    {
        _keyProblem = false;
        if (needsOwner)
        {
            NeedsOwner(Say.Of(text), code);
        }
        else
        {
            Unhealthy(Say.Of(text), code);
        }
    }
}
