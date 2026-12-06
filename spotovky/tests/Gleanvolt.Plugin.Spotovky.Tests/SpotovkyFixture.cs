using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Gleanvolt.Plugin.Spotovky.Tests;

/// <summary>spotovky.cz's answers, faked: nothing in these tests reaches the real service.</summary>
internal static class SpotovkyFixture
{
    // The live answer for 2026-12-05 (api.spotovky.cz/v2/prices/2026-12-05), its first two slots verbatim, two more
    // in the same form.
    public const string Day20261205 = """
        {"version":2,"date":"2026-12-05","resolution":"PT15M","complete":true,"negative":false,"rate":24.4,"slots":[
          {"start":"2026-12-05T00:00:00+01:00","czk":6.32,"eur":259.22,"rank":28},
          {"start":"2026-12-05T00:15:00+01:00","czk":6.1,"eur":249.83,"rank":18},
          {"start":"2026-12-05T00:30:00+01:00","czk":-0.5,"eur":-20.49,"rank":1},
          {"start":"2026-12-05T00:45:00+01:00","czk":2.1,"eur":86.07,"rank":5}]}
        """;

    public const string NotPublished = """{"error": "No data for 2026-12-07"}""";

    /// <summary>
    /// A whole Prague day as spotovky.cz sends it: every quarter hour from local midnight to the next, with the offset
    /// each one has, so the day the clocks go back has 100 slots and the 02:00 hour twice.
    /// </summary>
    public static string Day(DateOnly day, decimal czk = 2m, decimal eur = 80m, bool complete = true, string resolution = "PT15M")
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");
        var step = resolution == "PT60M" ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(15);
        var start = Utc(day, zone);
        var end = Utc(day.AddDays(1), zone);
        var slots = new List<object>();

        for (var at = start; at < end; at += step)
        {
            var local = TimeZoneInfo.ConvertTime(at, zone);
            slots.Add(new { start = local.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture), czk, eur, rank = 1 });
        }

        return JsonSerializer.Serialize(new
        {
            version = 2,
            date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            resolution,
            complete,
            negative = czk < 0,
            rate = 24.4,
            slots,
        });
    }

    private static DateTimeOffset Utc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>Answers by path (404 for any other), and counts the requests per path.</summary>
    public sealed class Stub : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _answers = [];
        private readonly Dictionary<string, int> _calls = [];

        /// <summary>When set, every request throws it instead of answering.</summary>
        public Exception? Throw { get; set; }

        /// <summary>When set, every request answers with this status and an empty JSON object.</summary>
        public HttpStatusCode? Always { get; set; }

        public Stub Answer(string path, string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _answers[path] = (status, body);
            return this;
        }

        public Stub Day(DateOnly day, string body) => Answer(PathOf(day), body);

        public static string PathOf(DateOnly day) => "/v2/prices/" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public int Calls(string path)
        {
            lock (_calls)
            {
                return _calls.GetValueOrDefault(path);
            }
        }

        public int Calls(DateOnly day) => Calls(PathOf(day));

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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;

            lock (_calls)
            {
                _calls[path] = _calls.GetValueOrDefault(path) + 1;
            }

            if (Throw is { } ex)
            {
                return Task.FromException<HttpResponseMessage>(ex);
            }

            var (status, body) = Always is { } always ? (always, "{}")
                : _answers.TryGetValue(path, out var answer) ? answer
                : (HttpStatusCode.NotFound, NotPublished);

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    public static SpotovkyClient Client(Stub stub) =>
        new(new HttpClient(stub) { BaseAddress = new Uri("https://api.spotovky.cz/") });
}
