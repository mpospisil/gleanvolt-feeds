using System.Net;
using System.Text;

namespace Gleanvolt.Plugin.OpenWeather.Tests;

/// <summary>OpenWeatherMap's answer, faked: nothing in these tests reaches the real service.</summary>
internal static class OpenWeatherFixture
{
    /// <summary>The sample's <c>dt</c>.</summary>
    public const long ObservedAt = 1787417210;

    // A real response from api.openweathermap.org/data/2.5/weather, trimmed to the fields recorded; the same one
    // Gleanvolt's built-in read before gleanvolt#425.
    public const string Sample = """
        {
          "weather": [{ "id": 800, "main": "Clear", "description": "clear sky", "icon": "01d" }],
          "main": { "temp": 19.62, "feels_like": 18.97, "pressure": 1017, "humidity": 51 },
          "visibility": 10000,
          "wind": { "speed": 6.69, "deg": 320 },
          "clouds": { "all": 5 },
          "dt": 1787417210,
          "sys": { "country": "CZ", "sunrise": 1787370925, "sunset": 1787421524 },
          "timezone": 7200,
          "cod": 200
        }
        """;

    /// <summary>Answers every request with one status and body, and counts them.</summary>
    public sealed class Stub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public HttpRequestMessage? LastRequest { get; private set; }

        public HttpStatusCode Status { get; set; } = status;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
