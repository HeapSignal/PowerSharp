// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.NumberFormats;

namespace PowerSharp.Tests.Spreadsheets;

/// <summary>
/// Tests of number formats in the cells of a workbook (T31.26.06, FR-IMP-430 to FR-IMP-433, FR-IMP-436): every pair of the conformance suite, the texts that Excel displayed, and
/// the way from the styles of a file to the text of a cell.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NumberFormatTests
{
    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void Suite_ShowsTheExpectedTexts()
    {
        IReadOnlyList<FormatPair> pairs = [.. FormatPairs.LoadAll().Where(static pair => pair.Culture == "Invariant")];
        List<string> failures = PairFormatting.Run(pairs, []);

        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.IsGreaterThanOrEqualTo(500, pairs.Count);
    }

    [TestMethod]
    [Requirement("FR-IMP-430")]
    [Requirement("FR-IMP-431")]
    [Requirement("FR-IMP-434")]
    [Requirement("FR-IMP-436")]
    [Requirement("TR-IMP-013")]
    [DataRow(DateSystem.Excel1900, 1_600)]
    [DataRow(DateSystem.Excel1904, 30)]
    public void Cells_ShowTheTextsThatExcelDisplayed(DateSystem dates, int least)
    {
        // The pairs of numfmt/excel were read from cells of Excel 16; those that it shows otherwise are in numfmt/differences, with the reasons in the README there.
        FormatPair[] pairs = [.. Directory.GetFiles(Path.Combine(FormatPairs.Directory, "excel"), "*.tsv").Order(StringComparer.Ordinal).SelectMany(FormatPairs.LoadFile)
            .Where(pair => pair.DateSystem == dates && pair is { Culture: "Invariant", Mode: "Cell", Value.Kind: FormatPairValueKind.Number })];
        string[] codes = [.. pairs.Select(static pair => pair.Code).Distinct(StringComparer.Ordinal)];
        string formats = string.Concat(codes.Select(static (code, i) => $"<numFmt numFmtId=\"{i + 164}\" formatCode=\"{System.Security.SecurityElement.Escape(code)}\"/>"));
        string styles = "<xf/>" + string.Concat(codes.Select(static (_, i) => $"<xf numFmtId=\"{i + 164}\"/>"));
        string rows = string.Concat(pairs.Select((pair, i) => string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{i + 1}\"><c r=\"A{i + 1}\" s=\"{Array.IndexOf(codes, pair.Code) + 1}\"><v>{pair.Value.Number:R}</v></c></row>")));
        using Workbook workbook = SheetPackages.Open(
            "<sheetData>" + rows + "</sheetData>", null, dates == DateSystem.Excel1904 ? "date1904=\"1\"" : null, null,
            SheetPackages.Styles("<numFmts>" + formats + "</numFmts><cellXfs>" + styles + "</cellXfs>"));

        string[] shown = [.. workbook.GetRange("A:A").Cells.Select(static cell => cell.FormattedText)];
        Assert.HasCount(pairs.Length, shown);
        string[] failures = [.. pairs.Zip(shown).Where(static entry => entry.First.Expected != entry.Second).Select(static entry => entry.First.Name + ": expected '" + entry.First.Expected + "' but was '" + entry.Second + "'")];
        Assert.IsEmpty(failures, string.Join('\n', failures));
        Assert.IsGreaterThanOrEqualTo(least, pairs.Length);
    }

    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void Cells_ShowThePairsOfTheSuiteAsTheFormatterDoes()
    {
        FormatPair[] pairs = [.. FormatPairs.LoadAll().Where(static pair => pair.Category == "cells" && pair.Value.Kind == FormatPairValueKind.Number)];
        string formats = string.Concat(pairs.Select(static (pair, i) => $"<numFmt numFmtId=\"{i + 164}\" formatCode=\"{System.Security.SecurityElement.Escape(pair.Code)}\"/>"));
        string styles = "<xf/>" + string.Concat(pairs.Select(static (_, i) => $"<xf numFmtId=\"{i + 164}\"/>"));
        string rows = string.Concat(pairs.Select(static (pair, i) => string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"<row r=\"{i + 1}\"><c r=\"A{i + 1}\" s=\"{i + 1}\"><v>{pair.Value.Number:R}</v></c></row>")));
        using Workbook workbook = SheetPackages.Open(
            "<sheetData>" + rows + "</sheetData>", null, null, null, SheetPackages.Styles("<numFmts>" + formats + "</numFmts><cellXfs>" + styles + "</cellXfs>"));

        CollectionAssert.AreEqual(pairs.Select(static pair => pair.Expected).ToArray(), workbook.GetRange("A:A").Cells.Select(static cell => cell.FormattedText).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMP-430")]
    public void BuiltInFormats_NeedNoCodeInTheFile()
    {
        using Workbook workbook = SheetPackages.Open(
            "<sheetData><row r=\"1\"><c r=\"A1\" s=\"1\"><v>0.256</v></c><c r=\"B1\" s=\"2\"><v>45351</v></c><c r=\"C1\" s=\"3\"><v>-3</v></c><c r=\"D1\" s=\"4\"><v>5</v></c></row></sheetData>",
            null, null, null, SheetPackages.Styles("<cellXfs><xf/><xf numFmtId=\"9\"/><xf numFmtId=\"14\"/><xf numFmtId=\"37\"/><xf numFmtId=\"999\"/></cellXfs>"));

        Assert.AreEqual("26%|2/29/2024|(3)|5", string.Join('|', workbook.GetRange("A1:D1").Cells.Select(static cell => cell.FormattedText.Trim())));
    }
}
