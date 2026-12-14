using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Gleanvolt.Plugin.Pvpc.Tests;

/// <summary>
/// REE's and ESIOS's answers, from the recorded files in <c>Fixtures/</c> (see its README for which are real) or built
/// in the same shape. Nothing in these tests reaches the real services.
/// </summary>
internal static class Fixtures
{
    public static string File(string name) => System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>
    /// A Madrid day as REE's REData answers it: the spot (series 600) every <paramref name="spotMinutes"/> and the PVPC
    /// (series 1001) every hour, from local midnight to the next, each with its own offset, so the clock-change days
    /// have their 23 or 25 hours. <paramref name="pvpcHours"/> limits how many PVPC hours there are; 0 leaves the series out.
    /// </summary>
    public static string Ree(DateOnly day, decimal pvpc = 200m, decimal spot = 100m, int? pvpcHours = null, int spotMinutes = 15)
    {
        var start = Madrid.StartOf(day);
        var end = Madrid.StartOf(day.AddDays(1));
        var spots = new List<object>();
        var hours = new List<object>();

        for (var at = start; at < end; at += TimeSpan.FromMinutes(spotMinutes))
        {
            spots.Add(new { value = spot, percentage = 0.5, datetime = Local(at) });
        }

        for (var at = start; at < end && (pvpcHours is null || hours.Count < pvpcHours); at += TimeSpan.FromHours(1))
        {
            hours.Add(new { value = pvpc, percentage = 0.5, datetime = Local(at) });
        }

        var included = new List<object>();
        if (hours.Count > 0)
        {
            included.Add(Series(ReeClient.PvpcSeries, "PVPC", hours));
        }

        included.Add(Series(ReeClient.SpotSeries, "Precio mercado spot", spots));

        return JsonSerializer.Serialize(new
        {
            data = new { type = "Precios mercado peninsular en tiempo real", id = "mer13", attributes = new Dictionary<string, object?> { ["title"] = "Precios mercado peninsular en tiempo real", ["last-update"] = "2026-12-13T20:46:41.000+01:00", ["description"] = null } },
            included,
        });
    }

    private static object Series(string id, string title, List<object> values) =>
        new { type = title, id, groupId = (string?)null, attributes = new Dictionary<string, object?> { ["title"] = title, ["magnitude"] = "price", ["composite"] = false, ["last-update"] = "2026-12-13T20:46:41.000+01:00", ["values"] = values } };

    /// <summary>A Madrid day of ESIOS indicator 1739 in the real answer's shape, every hour at <paramref name="price"/>.</summary>
    public static string Esios(DateOnly day, decimal price = 90m, int timeId = 4)
    {
        var start = Madrid.StartOf(day);
        var end = Madrid.StartOf(day.AddDays(1));
        var values = new List<object>();

        for (var at = start; at < end; at += TimeSpan.FromHours(1))
        {
            values.Add(new { value = price, datetime = Local(at), datetime_utc = at.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), tz_time = at.ToString("yyyy-MM-dd'T'HH:mm:ss'.000Z'", CultureInfo.InvariantCulture), geo_id = 3, geo_name = "España" });
        }

        return EsiosAnswer(values, timeId);
    }

    public static string EsiosAnswer(IEnumerable<object> values, int timeId = 4) => JsonSerializer.Serialize(new
    {
        indicator = new
        {
            name = "Precio de la energía excedentaria del autoconsumo para el mecanismo de compensación simplificada (PVPC)",
            short_name = "Precio de la energía excedentaria",
            id = 1739,
            composited = false,
            step_type = "linear",
            disaggregated = false,
            magnitud = new[] { new { name = "Precio €/MWh", id = 23 } },
            tiempo = new[] { new { name = timeId == 4 ? "Hora" : "Quinceminutal", id = timeId } },
            geos = new[] { new { geo_id = 3, geo_name = "España" } },
            values_updated_at = "2026-12-13T20:46:41.000+01:00",
            values,
        },
    });

    private static string Local(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, Madrid.Zone).ToString("yyyy-MM-dd'T'HH:mm:ss'.000'zzz", CultureInfo.InvariantCulture);

    /// <summary>Answers by path and query (REE's "no data" 502 for any other), and counts the requests.</summary>
    public sealed class Stub : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _answers = [];
        private readonly Dictionary<string, int> _calls = [];
        private readonly List<HttpRequestMessage> _requests = [];

        /// <summary>When set, every request throws it instead of answering.</summary>
        public Exception? Throw { get; set; }

        /// <summary>When set, every request answers with this status and an empty JSON object.</summary>
        public HttpStatusCode? Always { get; set; }

        public Stub Answer(string pathAndQuery, string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _answers[pathAndQuery] = (status, body);
            return this;
        }

        public Stub Ree(DateOnly day, string body) => Answer(ReeClient.PathOf(day), body);

        public Stub Esios(DateOnly day, string body, HttpStatusCode status = HttpStatusCode.OK) => Answer(EsiosClient.PathOf(day), body, status);

        public int Calls(string pathAndQuery)
        {
            lock (_calls)
            {
                return _calls.GetValueOrDefault(pathAndQuery);
            }
        }

        public int ReeCalls(DateOnly day) => Calls(ReeClient.PathOf(day));

        public int EsiosCalls(DateOnly day) => Calls(EsiosClient.PathOf(day));

        public int Total
        {
            get
            {
                lock (_calls)
                {
                    return _calls.Values.Sum();
                }
            }
        }

        public IReadOnlyList<HttpRequestMessage> Requests
        {
            get
            {
                lock (_calls)
                {
                    return [.. _requests];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri!.PathAndQuery.TrimStart('/');

            lock (_calls)
            {
                _calls[key] = _calls.GetValueOrDefault(key) + 1;
                _requests.Add(request);
            }

            if (Throw is { } ex)
            {
                return Task.FromException<HttpResponseMessage>(ex);
            }

            var (status, body) = Always is { } always ? (always, "{}")
                : _answers.TryGetValue(key, out var answer) ? answer
                : key.StartsWith("indicators/", StringComparison.Ordinal) ? (HttpStatusCode.OK, EsiosAnswer([]))
                : (HttpStatusCode.BadGateway, File("ree-not-published-2026-12-17.json"));

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    public static ReeClient NewReeClient(Stub stub) => new(new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://apidatos.ree.es/") });

    public static EsiosClient NewEsiosClient(Stub stub) => new(new HttpClient(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.esios.ree.es/") });
}
