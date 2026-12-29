using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Reports;

/// <summary>A page that is less like its baseline than in the days before.</summary>
/// <param name="Page">The page: a corpus ID and a number.</param>
/// <param name="Baseline">The kind of the baseline.</param>
/// <param name="Ssim">The SSIM of the night.</param>
/// <param name="Median">The median of the days before.</param>
/// <param name="Days">How many days the median is of.</param>
internal sealed record VisualDrop(string Page, string Baseline, double Ssim, double Median, int Days);

/// <summary>The trend of the visual scores (T36.26.02, FR-TST-150), which <c>powersharp-visual trend</c> writes.</summary>
/// <param name="Compared">How many scores had days before them.</param>
/// <param name="Drops">The pages whose score is more than 0.01 below the median of seven days, the largest drop first.</param>
internal sealed record VisualTrend(int Compared, IReadOnlyList<VisualDrop> Drops)
{
    /// <summary>The value of the property <c>schema</c>.</summary>
    public const string Schema = "powersharp-visual-trend/1";

    /// <summary>Reads the file.</summary>
    /// <param name="file">The path.</param>
    /// <returns>The trend.</returns>
    /// <exception cref="DashboardInputException">The file is no such file.</exception>
    public static VisualTrend Read(string file)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (root.GetProperty("schema").GetString() != Schema)
            {
                throw new DashboardInputException($"'{file}' is not a {Schema} file");
            }

            List<VisualDrop> drops = [.. root.GetProperty("alerts").EnumerateArray().Select(static alert => new VisualDrop(
                alert.GetProperty("page").GetString() ?? string.Empty,
                alert.GetProperty("baseline").GetString() ?? string.Empty,
                alert.GetProperty("ssim").GetDouble(),
                alert.GetProperty("median").GetDouble(),
                alert.GetProperty("days").GetInt32()))];
            return new VisualTrend(root.GetProperty("compared").GetInt32(), drops);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new DashboardInputException($"'{file}' is not a {Schema} file: {exception.Message}", exception);
        }
    }

    /// <summary>Gets the sentence of the dashboard.</summary>
    /// <returns>The text, without markup.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Compared} scores were compared with the median of the seven days before; {Drops.Count} fell by more than 0.01 (FR-TST-150).");
    }

    /// <summary>Gets the cells of a row: page, baseline, SSIM, median and days.</summary>
    /// <param name="drop">The page.</param>
    /// <returns>The texts, without markup.</returns>
    public static IReadOnlyList<string> Cells(VisualDrop drop)
    {
        return
        [
            drop.Page,
            drop.Baseline,
            drop.Ssim.ToString("0.0000", CultureInfo.InvariantCulture),
            drop.Median.ToString("0.0000", CultureInfo.InvariantCulture),
            drop.Days.ToString(CultureInfo.InvariantCulture),
        ];
    }
}
