// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests with more workbooks of Excel 16 (T31.29.06, TR-IMP-013): runs in a cell, defined names, chart sheets, the date system of 1904 and a chart of every type.
/// <c>eng/windows/office/New-ExcelImportFixtures.ps1</c> made the workbooks, which are in the corpus, and what Excel itself says about them, which is in
/// <c>corpus/fixtures/import/excel</c>. <c>POWERSHARP_EXCEL_FIXTURES</c> names the folder of a new run.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-013")]
public sealed class ExcelImportFixtureTests
{
    /// <summary>The types of Excel (XlChartType) and what they are here.</summary>
    private static readonly Dictionary<int, ChartVariant> s_types = new()
    {
        [51] = ChartVariant.ClusteredColumn,
        [52] = ChartVariant.StackedColumn,
        [53] = ChartVariant.PercentStackedColumn,
        [54] = ChartVariant.ClusteredColumn3D,
        [55] = ChartVariant.StackedColumn3D,
        [56] = ChartVariant.PercentStackedColumn3D,
        [-4100] = ChartVariant.Column3D,
        [57] = ChartVariant.ClusteredBar,
        [58] = ChartVariant.StackedBar,
        [59] = ChartVariant.PercentStackedBar,
        [60] = ChartVariant.ClusteredBar3D,
        [61] = ChartVariant.StackedBar3D,
        [62] = ChartVariant.PercentStackedBar3D,
        [4] = ChartVariant.Line,
        [63] = ChartVariant.StackedLine,
        [64] = ChartVariant.PercentStackedLine,
        [65] = ChartVariant.LineWithMarkers,
        [66] = ChartVariant.StackedLineWithMarkers,
        [67] = ChartVariant.PercentStackedLineWithMarkers,
        [-4101] = ChartVariant.Line3D,
        [5] = ChartVariant.Pie,
        [69] = ChartVariant.ExplodedPie,
        [-4102] = ChartVariant.Pie3D,
        [70] = ChartVariant.ExplodedPie3D,
        [68] = ChartVariant.PieOfPie,
        [71] = ChartVariant.BarOfPie,
        [-4120] = ChartVariant.Doughnut,
        [80] = ChartVariant.ExplodedDoughnut,
        [1] = ChartVariant.Area,
        [76] = ChartVariant.StackedArea,
        [77] = ChartVariant.PercentStackedArea,
        [-4098] = ChartVariant.Area3D,
        [78] = ChartVariant.StackedArea3D,
        [79] = ChartVariant.PercentStackedArea3D,
        [-4169] = ChartVariant.ScatterWithMarkers,
        [72] = ChartVariant.ScatterWithSmoothLinesAndMarkers,
        [73] = ChartVariant.ScatterWithSmoothLines,
        [74] = ChartVariant.ScatterWithStraightLinesAndMarkers,
        [75] = ChartVariant.ScatterWithStraightLines,
        [15] = ChartVariant.Bubble,
        [87] = ChartVariant.BubbleWith3D,
        [88] = ChartVariant.HighLowClose,
        [89] = ChartVariant.OpenHighLowClose,
        [90] = ChartVariant.VolumeHighLowClose,
        [91] = ChartVariant.VolumeOpenHighLowClose,
        [83] = ChartVariant.Surface3D,
        [84] = ChartVariant.WireframeSurface3D,
        [85] = ChartVariant.Contour,
        [86] = ChartVariant.WireframeContour,
        [-4151] = ChartVariant.Radar,
        [81] = ChartVariant.RadarWithMarkers,
        [82] = ChartVariant.FilledRadar,
        [92] = ChartVariant.ClusteredCylinder,
        [93] = ChartVariant.StackedCylinder,
        [94] = ChartVariant.PercentStackedCylinder,
        [95] = ChartVariant.ClusteredHorizontalCylinder,
        [96] = ChartVariant.StackedHorizontalCylinder,
        [97] = ChartVariant.PercentStackedHorizontalCylinder,
        [98] = ChartVariant.Cylinder3D,
        [99] = ChartVariant.ClusteredCone,
        [100] = ChartVariant.StackedCone,
        [101] = ChartVariant.PercentStackedCone,
        [102] = ChartVariant.ClusteredHorizontalCone,
        [103] = ChartVariant.StackedHorizontalCone,
        [104] = ChartVariant.PercentStackedHorizontalCone,
        [105] = ChartVariant.Cone3D,
        [106] = ChartVariant.ClusteredPyramid,
        [107] = ChartVariant.StackedPyramid,
        [108] = ChartVariant.PercentStackedPyramid,
        [109] = ChartVariant.ClusteredHorizontalPyramid,
        [110] = ChartVariant.StackedHorizontalPyramid,
        [111] = ChartVariant.PercentStackedHorizontalPyramid,
        [112] = ChartVariant.Pyramid3D,
        [117] = ChartVariant.Treemap,
        [120] = ChartVariant.Sunburst,
        [119] = ChartVariant.Waterfall,
        [123] = ChartVariant.Funnel,
        [122] = ChartVariant.Pareto,
        [118] = ChartVariant.Histogram,
        [121] = ChartVariant.BoxAndWhisker,
    };

    [TestMethod]
    [Requirement("FR-IMP-416")]
    [Requirement("FR-IMP-441")]
    public void Runs_HaveTheLookThatExcelReports()
    {
        using Workbook workbook = Open("excel-richtext", out CollectingDiagnosticsSink sink);
        using JsonDocument facts = Facts("excel-richtext");
        JsonElement[] cells = [.. facts.RootElement.GetProperty("cells").EnumerateArray()];
        using var host = new ImportHost();
        Table table = host.Table(workbook, $"Runs!A1:A{cells.Length}");

        var failures = new List<string>();
        for (int row = 0; row < cells.Length; row++)
        {
            string expected = string.Join("; ", cells[row].GetProperty("runs").EnumerateArray().Select(static run => run.GetProperty("text").GetString() + "|" + run.GetProperty("look").GetString()));
            string actual = Looks(table[row, 0].TextBody!);
            if (expected != actual)
            {
                failures.Add($"{cells[row].GetProperty("cell").GetString()}\n  Excel {expected}\n  here  {actual}");
            }
        }

        Assert.IsGreaterThan(10, cells.Length);
        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMP-412")]
    [Requirement("FR-IMP-424")]
    public void Names_LeadToTheCellsOfExcel()
    {
        using Workbook workbook = Open("excel-names", out _);
        using JsonDocument facts = Facts("excel-names");
        WorkbookView view = workbook.Describe();
        var failures = new List<string>();
        int ranges = 0;
        foreach (JsonElement name in facts.RootElement.GetProperty("names").EnumerateArray())
        {
            // Excel writes the scope of a name before it: 'Year''s end'!Same.
            string written = name.GetProperty("name").GetString()!;
            int mark = written.LastIndexOf('!');
            string plain = written[(mark + 1)..];
            string? scope = mark < 0 ? null : written[..mark].Trim('\'').Replace("''", "'", StringComparison.Ordinal);
            WorkbookNameView[] listed = [.. view.DefinedNames.Where(one => one.Name == plain && one.Scope == scope)];
            if (listed.Length != 1 || listed[0].Hidden == name.GetProperty("visible").GetBoolean())
            {
                failures.Add($"{written} is listed {listed.Length} times{(listed.Length == 1 ? ", hidden " + listed[0].Hidden : string.Empty)}.");
            }

            // OFFSET is not calculated (spec 16), so a name that it moves is no reference here.
            bool isCalculated = name.GetProperty("refersTo").GetString()!.Contains('(', StringComparison.Ordinal);
            string wanted = name.GetProperty("areas").GetInt32() == 1 && !isCalculated ? $"{name.GetProperty("sheet").GetString()}!{name.GetProperty("texts").GetString()}" : "refused";
            string found;
            try
            {
                WorkbookRange range = workbook.GetRange(written);
                found = $"{range.Sheet}!{string.Join('|', range.Cells.Select(static cell => cell.FormattedText))}";
            }
            catch (ArgumentException)
            {
                found = "refused";
            }

            ranges += wanted == "refused" ? 0 : 1;
            if (wanted != found)
            {
                failures.Add($"{written} {name.GetProperty("refersTo").GetString()}\n  Excel {wanted}\n  here  {found}");
            }
        }

        Assert.IsGreaterThan(7, ranges);
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    [TestMethod]
    [Requirement("FR-IMP-411")]
    [Requirement("FR-IMP-450")]
    [Requirement("FR-IMP-452")]
    public void ChartSheets_AreListedAndGiveTheirChart()
    {
        using Workbook workbook = Open("excel-chartsheets", out CollectingDiagnosticsSink sink);
        using JsonDocument facts = Facts("excel-chartsheets");
        JsonElement[] sheets = [.. facts.RootElement.GetProperty("sheets").EnumerateArray()];

        // XlSheetVisibility: -1 shown, 0 hidden, 2 very hidden.
        CollectionAssert.AreEqual(
            sheets.Select(static sheet => $"{sheet.GetProperty("name").GetString()} {sheet.GetProperty("visible").GetInt32() switch { -1 => "Visible", 0 => "Hidden", _ => "VeryHidden" }} {(sheet.GetProperty("chart").GetBoolean() ? "ChartSheet" : "Worksheet")}").ToArray(),
            workbook.Worksheets.Select(static sheet => $"{sheet.Name} {sheet.Visibility} {sheet.Kind}").ToArray());

        ChartVariant[] types = [ChartVariant.ClusteredColumn, ChartVariant.Pie, ChartVariant.Line];
        string[] values = ["North 1,3,2 / South 4,2,5", "North 1,3,2 / South 4,2,5", "North 1,3,2 / South 4,2,5"];
        JsonElement[] charts = [.. sheets.Where(static sheet => sheet.GetProperty("chart").GetBoolean())];
        Assert.HasCount(types.Length, charts);
        for (int i = 0; i < charts.Length; i++)
        {
            using var host = new ImportHost();
            _ = WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector(charts[i].GetProperty("name").GetString()!, Index: 0));
            using var loaded = Presentation.Load(host.Save());
            ChartShape shape = loaded.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single();
            Assert.AreEqual((types[i], charts[i].GetProperty("title").GetString()), (shape.Chart.Type, shape.Chart.GetEffectiveTitle()));
            Assert.AreEqual(values[i], DataCharts.Values(shape.Chart));
        }

        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMP-417")]
    [Requirement("FR-IMP-431")]
    public void Dates_OfThe1904System_ShowTheTextsOfExcel()
    {
        using Workbook workbook = Open("excel-dates1904", out _);
        using JsonDocument facts = Facts("excel-dates1904");
        Assert.AreEqual(DateSystem.Excel1904, workbook.DateSystem);
        var failures = new List<string>();
        int count = 0;
        foreach (JsonElement cell in facts.RootElement.GetProperty("cells").EnumerateArray())
        {
            count++;
            string text = workbook.Worksheets[0].GetCell(cell.GetProperty("cell").GetString()!).FormattedText;
            if (text != cell.GetProperty("text").GetString())
            {
                failures.Add($"{cell.GetProperty("cell").GetString()}: Excel '{cell.GetProperty("text").GetString()}', here '{text}'");
            }
        }

        Assert.AreEqual(48, count);
        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-IMP-450")]
    [Requirement("FR-IMP-452")]
    [Requirement("FR-IMP-453")]
    public void EveryTypeOfChart_ComesAsThatType()
    {
        using Workbook workbook = Open("excel-chart-types", out CollectingDiagnosticsSink sink);
        using JsonDocument facts = Facts("excel-chart-types");
        JsonElement[] made = [.. facts.RootElement.GetProperty("charts").EnumerateArray().Where(static chart => chart.GetProperty("refused").GetString()!.Length == 0)];
        var failures = new List<string>();
        foreach (JsonElement chart in made)
        {
            int type = chart.GetProperty("type").GetInt32();
            string name = chart.GetProperty("name").GetString()!;
            string sheet = chart.GetProperty("sheet").GetString()!;
            if (!workbook.Worksheets.Single(one => one.Name == sheet).Charts.Any(one => one.Name == name))
            {
                failures.Add($"{name} is not listed.");
                continue;
            }

            try
            {
                using var host = new ImportHost();
                _ = WorkbookImporter.ImportChart(host.Shapes, workbook, new WorkbookChartSelector(sheet, Name: name));
                using var loaded = Presentation.Load(host.Save());
                ChartShape shape = loaded.Slides[0].Shapes.Shapes.OfType<ChartShape>().Single();
                if ((shape.Chart.Type, shape.Chart.GetEffectiveTitle()) != (s_types[type], $"Type {type}"))
                {
                    failures.Add($"{name} is {shape.Chart.Type} with the title '{shape.Chart.GetEffectiveTitle()}' and not {s_types[type]}.");
                }

                if (shape.Chart.Series.Count == 0)
                {
                    failures.Add($"{name} has no series.");
                }
            }
            catch (FeatureNotSupportedException exception)
            {
                failures.Add($"{name}: {exception.Message}");
            }
        }

        Assert.HasCount(s_types.Count, made);
        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.AreEqual(string.Empty, SheetPackages.Codes(sink));
    }

    // The runs of a cell as the script writes them: letters that look the same one after the other are one run, and a new paragraph is the line break of the cell.
    private static string Looks(TextBody body)
    {
        var runs = new List<(string Text, string Look)>();
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            foreach (InlineItem item in body.Paragraphs[i].Items)
            {
                string look = item is Run run ? Look(run.Properties) : runs.Count > 0 ? runs[^1].Look : string.Empty;
                Add(item is Run text ? text.Text : "\n", look);
            }

            if (i < body.Paragraphs.Count - 1)
            {
                Add("\n", runs.Count > 0 ? runs[^1].Look : string.Empty);
            }
        }

        return string.Join("; ", runs.Select(static run => run.Text + "|" + run.Look));

        void Add(string text, string look)
        {
            if (runs.Count > 0 && runs[^1].Look == look)
            {
                runs[^1] = (runs[^1].Text + text, look);
            }
            else
            {
                runs.Add((text, look));
            }
        }
    }

    private static string Look(RunProperties run)
    {
        string underline = run.Underline switch { TextUnderline.Single => "2", TextUnderline.Double => "-4119", _ => "-4142" };
        string color = run.Fill is SolidFill { Color: { } solid } ? solid.ToString()!.Split(' ')[^1] : "000000";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{run.Latin?.Typeface}|{run.Size!.Value.ToPoints()}|{run.Bold == true}|{run.Italic == true}|{underline}|{run.Strike == TextStrike.Single}|{run.Baseline?.Units < 0}|{run.Baseline?.Units > 0}|{color}");
    }

    private static Workbook Open(string name, out CollectingDiagnosticsSink sink)
    {
        if (Folder is { } folder)
        {
            return SheetPackages.Open(File.ReadAllBytes(Path.Combine(folder, name + ".xlsx")), SheetPackages.Collect(out sink));
        }

        CorpusFile? file = CorpusApi.Query("feature:" + name).FirstOrDefault(static file => file.IsCached);
        if (file is null)
        {
            Assert.Inconclusive($"{name} is not in the cache. The step `excel` of eng/windows/Run-WindowsTasks.ps1 makes it; it is in the corpus store with the tag feature:{name}. Run: {CorpusApi.FetchCommand}");
        }

        return SheetPackages.Open(file!.ReadAllBytes(), SheetPackages.Collect(out sink));
    }

    private static JsonDocument Facts(string name)
    {
        string folder = Folder ?? Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "fixtures", "import", "excel");
        return JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, name + ".json")));
    }

    private static string? Folder => Environment.GetEnvironmentVariable("POWERSHARP_EXCEL_FIXTURES") is { Length: > 0 } folder ? folder : null;
}
