using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;

namespace Gleanvolt.Plugin.Spotovky;

/// <summary>
/// spotovky.cz's REST API, one Prague delivery day per call: <c>GET v2/prices/{yyyy-MM-dd}</c>. A day not published yet
/// (tomorrow before about 13:05) is a 404, which is null here, not a failure. Slots carry only their start; each ends
/// one <c>resolution</c> later. Days the clocks change have 92 or 100 slots, kept in the order of their offsets.
/// </summary>
public sealed class SpotovkyClient(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public async Task<SpotovkyDay?> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var path = "v2/prices/" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string body;

        try
        {
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new ReadFailedException(ReadFailure.RateLimited, "spotovky.cz is limiting requests (429).");
            }

            if ((int)response.StatusCode >= 500)
            {
                throw new ReadFailedException(ReadFailure.Unreachable, $"spotovky.cz answered {(int)response.StatusCode}.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ReadFailedException(ReadFailure.ServiceChanged, $"spotovky.cz answered {(int)response.StatusCode} for {path}.");
            }

            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, ex.Message, ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ReadFailedException(ReadFailure.Unreachable, "spotovky.cz did not answer in time.", ex);
        }

        return Parse(day, body);
    }

    private static SpotovkyDay Parse(DateOnly day, string body)
    {
        Answer? answer;

        try
        {
            answer = JsonSerializer.Deserialize<Answer>(body, Json);
        }
        catch (JsonException ex)
        {
            throw Changed("the answer is not the JSON expected", ex);
        }

        if (answer is null || answer.Version != 2)
        {
            throw Changed($"format version {answer?.Version} instead of 2");
        }

        if (answer.Slots is null)
        {
            throw Changed("the answer has no slots");
        }

        var length = Resolution(answer.Resolution);
        var slots = new List<SpotSlot>(answer.Slots.Count);

        foreach (var slot in answer.Slots)
        {
            if (slot.Start is not { } start || slot.Czk is not { } czk || slot.Eur is not { } eur)
            {
                throw Changed("a slot without its start or prices");
            }

            var utc = start.ToUniversalTime();
            slots.Add(new SpotSlot(utc, utc + length, czk, eur));
        }

        slots.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new SpotovkyDay(day, answer.Complete, slots);
    }

    // PT15M, PT60M: whole minutes, 5 to 60 of them, as Gleanvolt takes them.
    private static TimeSpan Resolution(string? text)
    {
        if (text is not null && text.StartsWith("PT", StringComparison.Ordinal) && text.EndsWith('M'))
        {
            try
            {
                var length = XmlConvert.ToTimeSpan(text);
                if (length >= TimeSpan.FromMinutes(5) && length <= TimeSpan.FromMinutes(60) && length.Seconds == 0)
                {
                    return length;
                }
            }
            catch (FormatException)
            {
            }
        }

        throw Changed($"a slot length of {text ?? "nothing"}");
    }

    private static ReadFailedException Changed(string what, Exception? inner = null) =>
        new(ReadFailure.ServiceChanged, $"spotovky.cz sent {what}.", inner);

    private sealed record Answer(
        int Version,
        string? Resolution,
        bool Complete,
        [property: JsonPropertyName("slots")] List<Slot>? Slots);

    private sealed record Slot(DateTimeOffset? Start, decimal? Czk, decimal? Eur);
}
