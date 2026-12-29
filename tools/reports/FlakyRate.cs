using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Reports;

/// <summary>What a night says about flaky tests.</summary>
/// <param name="Date">The day of the night.</param>
/// <param name="Flaky">The number of flaky tests of all legs.</param>
/// <param name="Executions">The number of test executions of all legs.</param>
internal readonly record struct FlakyNight(DateOnly Date, int Flaky, int Executions);

/// <summary>
/// The flaky rate of the last seven days (T36.12.03, FR-TST-464, NFR-TST-003): flaky test executions divided by all test executions of the nights. Each <c>dashboard.json</c> has the nights of its
/// week, and the next dashboard goes on from there.
/// </summary>
/// <param name="Nights">The nights, the oldest first, one for each day.</param>
internal sealed record FlakyRate(IReadOnlyList<FlakyNight> Nights)
{
    /// <summary>The number of days, with the last one.</summary>
    public const int Days = 7;

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Gets the number of flaky tests.</summary>
    public long Flaky => Nights.Sum(static night => (long)night.Flaky);

    /// <summary>Gets the number of test executions.</summary>
    public long Executions => Nights.Sum(static night => (long)night.Executions);

    /// <summary>Gets the rate; zero when no test ran.</summary>
    public double Rate => Executions == 0 ? 0 : (double)Flaky / Executions;

    /// <summary>Gets a value that tells whether the rate is above 0.1%.</summary>
    public bool IsAboveLimit => Rate > Dashboard.FlakyRateLimit;

    /// <summary>Adds a night. An earlier run of the same day is replaced, and nights that are older than a week go.</summary>
    /// <param name="before">The nights up to now.</param>
    /// <param name="night">The new night.</param>
    /// <returns>The week that ends with the new night.</returns>
    public static FlakyRate Add(IEnumerable<FlakyNight> before, FlakyNight night)
    {
        DateOnly first = night.Date.AddDays(1 - Days);
        return new FlakyRate([.. before.Where(other => other.Date >= first && other.Date < night.Date).OrderBy(static other => other.Date), night]);
    }

    /// <summary>Reads a day.</summary>
    /// <param name="text">The text, as <c>yyyy-MM-dd</c>.</param>
    /// <param name="day">The day.</param>
    /// <returns>Whether the text is a day.</returns>
    public static bool TryParseDay(string? text, out DateOnly day)
    {
        return DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    /// <summary>Reads the nights of a dashboard.</summary>
    /// <param name="dashboard">The root of <c>dashboard.json</c>.</param>
    /// <returns>The nights; none when the dashboard was made without a day.</returns>
    public static IReadOnlyList<FlakyNight> Read(JsonElement dashboard)
    {
        List<FlakyNight> nights = [];
        if (dashboard.TryGetProperty("tests", out JsonElement tests) && tests.TryGetProperty("week", out JsonElement week))
        {
            foreach (JsonElement night in week.GetProperty("nights").EnumerateArray())
            {
                if (TryParseDay(night.GetProperty("date").GetString(), out DateOnly day))
                {
                    nights.Add(new FlakyNight(day, night.GetProperty("flaky").GetInt32(), night.GetProperty("executions").GetInt32()));
                }
            }
        }

        return nights;
    }

    /// <summary>Writes the property <c>week</c>.</summary>
    /// <param name="json">The writer, in the object <c>tests</c>.</param>
    public void Write(Utf8JsonWriter json)
    {
        json.WriteStartObject("week");
        json.WriteNumber("flakyRate", Math.Round(Rate, 8, MidpointRounding.AwayFromZero));
        json.WriteStartArray("nights");
        foreach (FlakyNight night in Nights)
        {
            json.WriteStartObject();
            json.WriteString("date", night.Date.ToString(DateFormat, CultureInfo.InvariantCulture));
            json.WriteNumber("flaky", night.Flaky);
            json.WriteNumber("executions", night.Executions);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>Gets the sentence of the dashboard.</summary>
    /// <returns>The text, without markup.</returns>
    public string Describe()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Flaky rate of the last {Days} days: {Rate * 100:0.000}% ({Flaky} flaky tests in {Executions} test executions of {Nights.Count} {(Nights.Count == 1 ? "night" : "nights")}); {(IsAboveLimit ? "above" : "within")} the limit of 0.1% (NFR-TST-003).");
    }
}
