// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// The decks of the chart round trips that no file of the corpus store stands for (T16.02.01): the extensions of table 5.9 of spec 16 that PowerPoint did not write into the store, user shapes, links to external
/// workbooks, parts that charts share, the Strict form, and the chart parts that LibreOffice wrote. The markup is written by hand from ECMA-376 part 1 clause 21 and [MS-ODRAWXML]; nothing of the library takes part.
/// </summary>
internal static class ChartDecks
{
    public const string ChartContentType = "application/vnd.openxmlformats-officedocument.drawingml.chart+xml";
    public const string DrawingContentType = "application/vnd.openxmlformats-officedocument.drawingml.chartshapes+xml";
    public const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string ExtendedNamespace = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    private const string R = FixtureDeck.OfficeRelationship;
    private const string C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ChartNamespaces = "xmlns:c=\"" + C + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";
    private const string C14 = " xmlns:c14=\"http://schemas.microsoft.com/office/drawing/2007/8/2/chart\"";
    private const string C15 = " xmlns:c15=\"http://schemas.microsoft.com/office/drawing/2012/chart\"";
    private const string C16 = " xmlns:c16=\"http://schemas.microsoft.com/office/drawing/2014/chart\"";
    private const string Filtering = "<c:ext uri=\"{02D57815-91ED-43cb-92C2-25804820EDAC}\"" + C15 + ">";
    private const string Labels = "<c:ext uri=\"{CE6537A1-D6FC-4f65-9D91-7224C49458BB}\"" + C15 + ">";
    private const string Flags = "<c:showLegendKey val=\"0\"/><c:showVal val=\"1\"/><c:showCatName val=\"0\"/><c:showSerName val=\"0\"/><c:showPercent val=\"0\"/><c:showBubbleSize val=\"0\"/>";
    private const string AxisRest = "<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>";
    private const string External = "<c:externalData r:id=\"rIdWorkbook\"><c:autoUpdate val=\"0\"/></c:externalData>";

    // The names of ISO/IEC 29500-1 annex A for the Transitional ones that the decks here use.
    private static readonly (string Transitional, string Strict)[] s_strict =
    [
        ("http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", "http://purl.oclc.org/ooxml/officeDocument/extendedProperties"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties", "http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties"),
        ("http://schemas.openxmlformats.org/drawingml/2006/", "http://purl.oclc.org/ooxml/drawingml/"),
        ("http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"),
        ("http://schemas.openxmlformats.org/officeDocument/2006/", "http://purl.oclc.org/ooxml/officeDocument/"),
    ];

    private static readonly string[] s_colorSlots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    /// <summary>Gets the decks by their name.</summary>
    public static IReadOnlyDictionary<string, Func<byte[]>> All { get; } = new SortedDictionary<string, Func<byte[]>>(StringComparer.Ordinal)
    {
        ["extended"] = Extended,
        ["extensions"] = Extensions,
        ["external-links"] = ExternalLinks,
        ["libreoffice"] = LibreOffice,
        ["maps"] = Maps,
        ["related"] = Related,
        ["shared-parts"] = SharedParts,
        ["strict"] = Strict,
        ["styles"] = Styles,
        ["user-shapes"] = UserShapes,
        ["workbooks"] = Workbooks,
    };

    /// <summary>Gives a workbook with a header row and two rows of data.</summary>
    /// <param name="contentType">The content type of its main part.</param>
    public static byte[] Workbook(string contentType = WorkbookContentType + ".main+xml")
    {
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var builder = new OpcBuilder();
        var workbook = new OpcPart("/xl/workbook.xml", contentType, "<workbook xmlns=\"" + Main + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        _ = workbook.AddRelationship(R + "worksheet", "worksheets/sheet1.xml", id: "rId1");
        _ = builder.AddPart(workbook);
        _ = builder.AddPart(
            "/xl/worksheets/sheet1.xml",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml",
            "<worksheet xmlns=\"" + Main + "\"><sheetData><row r=\"1\"><c r=\"B1\" t=\"inlineStr\"><is><t>North</t></is></c></row><row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Q1</t></is></c><c r=\"B2\"><v>4</v></c></row>"
            + "<row r=\"3\"><c r=\"A3\" t=\"inlineStr\"><is><t>Q2</t></is></c><c r=\"B3\"><v>-2</v></c></row></sheetData></worksheet>");
        _ = builder.AddPackageRelationship(R + "officeDocument", "xl/workbook.xml");
        return builder.Build();
    }

    /// <summary>Gives a deck with one column chart, its workbook and a drawing over it, to inject or to change something.</summary>
    public static byte[] Columns()
    {
        var deck = new FixtureDeck();
        _ = AddChart(deck, 1, Space(BarPlot(Series()), External));
        return deck.Build();
    }

    // Each extension of table 5.9 that the store does not have, on a host that table 5.9 names. One chart for each kind of host.
    private static byte[] Extensions()
    {
        var deck = new FixtureDeck();
        const string Full = "<c:extLst>" + Filtering + "<c15:fullRef><c15:sqref>Sheet1!$B$2:$B$9</c15:sqref></c15:fullRef><c15:levelRef><c15:sqref>Sheet1!$B$2:$B$3</c15:sqref></c15:levelRef><c15:formulaRef><c15:sqref>Sheet1!$B$2:$B$3</c15:sqref></c15:formulaRef></c:ext></c:extLst>";
        const string Inverted = "<c:ext uri=\"{6F2FDCE9-48DA-4B69-8628-5D25D57E5C99}\"" + C14 + "><c14:invertSolidFillFmt><c14:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c14:spPr></c14:invertSolidFillFmt></c:ext>";
        const string Exceptions = Filtering + "<c15:filteredSeriesTitle><c15:tx><c:strRef><c:f>Sheet1!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>North</c:v></c:pt></c:strCache></c:strRef></c15:tx></c15:filteredSeriesTitle>"
            + "<c15:filteredCategoryTitle><c15:cat><c:strRef><c:f>Sheet1!$A$2:$A$3</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>Q1</c:v></c:pt><c:pt idx=\"1\"><c:v>Q2</c:v></c:pt></c:strCache></c:strRef></c15:cat></c15:filteredCategoryTitle>"
            + "<c15:categoryFilterExceptions><c15:categoryFilterException><c15:sqref>Sheet1!$B$3</c15:sqref><c15:spPr><a:noFill/></c15:spPr><c15:invertIfNegative val=\"0\"/></c15:categoryFilterException></c15:categoryFilterExceptions></c:ext>";
        const string UniqueId = "<c:ext uri=\"{C3380CC4-5D6E-409C-BE32-E72D297353CC}\"" + C16 + "><c16:uniqueId val=\"{00000000-3B2E-4F6C-9E0B-5C2D7A1F8E44}\"/></c:ext>";
        const string NewerFormat = "<c:ext uri=\"{0A3F5C10-7A3E-4B4C-9B1D-0C5E8F1D2A01}\" xmlns:c16r2=\"http://schemas.microsoft.com/office/drawing/2015/06/chart\"><c16r2:formatcode2>0.0</c16r2:formatcode2></c:ext>";
        const string Unknown = "<c:ext uri=\"{0A3F5C10-7A3E-4B4C-9B1D-0C5E8F1D2A02}\"><x:note xmlns:x=\"urn:example:chart\" kind=\"kept\">text</x:note></c:ext>";
        _ = AddChart(deck, 1, Space(
            BarPlot(Series(valuesExtensions: Full, extensions: "<c:extLst>" + Inverted + Exceptions + UniqueId + NewerFormat + Unknown + "</c:extLst>"), axisExtensions: "<c:extLst><c:ext uri=\"{F40574EE-89B7-4290-83BB-5DA773EAF853}\"" + C15 + "><c15:numFmt formatCode=\"0\" sourceLinked=\"0\"/></c:ext></c:extLst>"),
            External,
            chartExtensions: "<c:extLst><c:ext uri=\"{56B9EC1D-385E-4148-901F-78D8002777C0}\" xmlns:c16r3=\"http://schemas.microsoft.com/office/drawing/2017/03/chart\"><c16r3:dataDisplayOptions16><c16r3:dispNaAsBlank val=\"1\"/></c16r3:dataDisplayOptions16></c:ext></c:extLst>",
            after: "<c:extLst><c:ext uri=\"{781A3756-C4B2-4CAC-9D66-4F8BD8637D16}\"" + C14 + "><c14:pivotOptions><c14:dropZoneFilter val=\"1\"/><c14:dropZoneCategories val=\"1\"/><c14:dropZoneData val=\"1\"/><c14:dropZoneSeries val=\"1\"/><c14:dropZonesVisible val=\"1\"/></c14:pivotOptions></c:ext>"
                + "<c:ext uri=\"{E28EC0CA-F0BB-4C9C-879D-F8772B89E7AC}\"" + C16 + "><c16:pivotOptions16><c16:showExpandCollapseFieldButtons val=\"1\"/></c16:pivotOptions16></c:ext>"
                + "<c:ext uri=\"{723BEF56-08C2-4564-9609-F4CBC75E7E54}\"" + C15 + "><c15:pivotSource><c:name>[Book1.xlsx]Sheet1!PivotTable1</c:name><c:fmtId val=\"0\"/></c15:pivotSource></c:ext></c:extLst>",
            before: "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"c14\"" + C14 + "><c14:style val=\"102\"/></mc:Choice><mc:Fallback><c:style val=\"2\"/></mc:Fallback></mc:AlternateContent>"));

        // Labels: a field that shows a cell, a size, a callout and leader lines.
        const string Id = "{0B0C0D0E-0000-4000-8000-000000000001}";
        const string Label = "<c:dLbl><c:idx val=\"0\"/><c:layout><c:manualLayout><c:x val=\"0.1\"/><c:y val=\"-0.1\"/></c:manualLayout></c:layout><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:fld id=\"" + Id
            + "\" type=\"CELLREF\"><a:rPr lang=\"en-US\"/><a:pPr/><a:t>[CELLREF]</a:t></a:fld><a:endParaRPr lang=\"en-US\"/></a:p></c:rich></c:tx>" + Flags
            + "<c:extLst>" + Labels + "<c15:spPr><a:prstGeom prst=\"wedgeRectCallout\"><a:avLst/></a:prstGeom></c15:spPr><c15:layout><c:manualLayout><c:w val=\"0.25\"/><c:h val=\"0.125\"/></c:manualLayout></c15:layout><c15:dlblFieldTable><c15:dlblFTEntry><c15:txfldGUID>" + Id
            + "</c15:txfldGUID><c15:f>Sheet1!$D$2</c15:f><c15:dlblFieldTableCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>9</c:v></c:pt></c15:dlblFieldTableCache></c15:dlblFTEntry></c15:dlblFieldTable><c15:showDataLabelsRange val=\"1\"/></c:ext></c:extLst></c:dLbl>";
        const string AllLabels = "<c:dLbls>" + Label + "<c:spPr><a:noFill/></c:spPr>" + Flags + "<c:extLst>" + Labels
            + "<c15:spPr><a:prstGeom prst=\"wedgeRectCallout\"><a:avLst/></a:prstGeom></c15:spPr><c15:showDataLabelsRange val=\"1\"/><c15:showLeaderLines val=\"1\"/><c15:leaderLines><c:spPr><a:ln w=\"9525\"/></c:spPr></c15:leaderLines></c:ext></c:extLst></c:dLbls>";
        const string Range = "<c:extLst>" + Filtering + "<c15:datalabelsRange><c15:f>Sheet1!$D$2:$D$3</c15:f><c15:dlblRangeCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>low</c:v></c:pt></c15:dlblRangeCache></c15:datalabelsRange></c:ext></c:extLst>";
        _ = AddChart(deck, 2, Space(BarPlot(Series(labels: AllLabels, extensions: Range)), External));

        // Literal categories with the switch that PowerPoint puts there, and a hidden slice.
        const string Automatic = "<c:cat><c:strLit><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt><c:pt idx=\"1\"><c:v>2</c:v></c:pt><c:extLst><c:ext uri=\"{E218EAE0-A670-482B-9A64-EF95B99D9540}\"" + C15 + "><c15:autoCat val=\"1\"/></c:ext></c:extLst></c:strLit></c:cat>";
        string pie = "<c:layout/><c:pieChart><c:varyColors val=\"1\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + Automatic + Values() + "</c:ser><c:firstSliceAng val=\"0\"/><c:extLst>" + Filtering
            + "<c15:filteredPieSeries><c15:ser><c:idx val=\"1\"/><c:order val=\"1\"/>" + Values() + "</c15:ser></c15:filteredPieSeries></c:ext></c:extLst></c:pieChart>";
        _ = AddChart(deck, 3, Space(pie, External));

        string scatter = "<c:layout/><c:scatterChart><c:scatterStyle val=\"lineMarker\"/><c:varyColors val=\"0\"/><c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>" + Values("xVal") + Values("yVal") + "<c:smooth val=\"0\"/></c:ser><c:axId val=\"1\"/><c:axId val=\"2\"/></c:scatterChart>"
            + ValueAxis(1, 2, "b") + ValueAxis(2, 1, "l");
        _ = AddChart(deck, 4, Space(scatter, External));
        return deck.Replace(MinimalPptx.PresentationPropertiesPartName, "/>", "><p:extLst><p:ext uri=\"{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}\"><p15:chartTrackingRefBased xmlns:p15=\"http://schemas.microsoft.com/office/powerpoint/2012/main\" val=\"1\"/></p:ext></p:extLst></p:presentationPr>").Build();
    }

    // The relationship types that Office and other programs write for a link (table 5.12.2).
    /// <summary>Gives a deck with one of the charts in the folder Rare, which have the elements that few charts have.</summary>
    /// <param name="name">The name of the file.</param>
    public static byte[] Rare(string name)
    {
        var deck = new FixtureDeck();
        _ = AddChart(deck, 1, File.ReadAllText(Path.Combine(RareFolder, name + ".xml")), hasWorkbook: false);
        return deck.Build();
    }

    /// <summary>Gets the names of the charts for <see cref="Rare"/>.</summary>
    public static string[] RareNames => [.. Directory.EnumerateFiles(RareFolder, "*.xml").Select(static file => Path.GetFileNameWithoutExtension(file)).Order(StringComparer.Ordinal)];

    private static string RareFolder => Path.Combine(Corpus.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Charts", "Rare");

    /// <summary>Gives a deck with one of the charts in the folder Extended, each of which has all that an extended chart of its kind can declare.</summary>
    /// <param name="name">The name of the file.</param>
    public static byte[] Extended(string name)
    {
        return Extended([name]);
    }

    /// <summary>Gives a deck with one chart of the folder LibreOffice, without the style and the colors.</summary>
    /// <param name="name">The name of the file.</param>
    public static byte[] FromLibreOffice(string name)
    {
        var deck = new FixtureDeck();
        _ = AddChart(deck, 1, Encoding.UTF8.GetString(LibreOfficePart(name)), hasWorkbook: false);
        return deck.Build();
    }

    /// <summary>Gives a deck with a column chart whose style and colors have every element of tables 5.10.1 to 5.10.3 of spec 16.</summary>
    public static byte[] Styles()
    {
        const string Kept = "<cs:extLst><a:ext uri=\"{0A0B0C0D-0000-4000-8000-000000000001}\"><x:kept xmlns:x=\"urn:powersharp:kept\"/></a:ext></cs:extLst>";
        string style = Encoding.UTF8.GetString(LibreOfficePart("style"))
            .Replace("<cs:dataPointLine><cs:lnRef idx=\"0\"/>", "<cs:dataPointLine><cs:lnRef idx=\"0\"><cs:styleClr val=\"auto\"/></cs:lnRef>", StringComparison.Ordinal)
            .Replace("<cs:floor><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"/></cs:floor>", "<cs:floor><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\" mods=\"ignoreCSTransforms\"><cs:styleClr val=\"2\"/></cs:fillRef>"
                + "<cs:effectRef idx=\"0\"><cs:styleClr val=\"auto\"/></cs:effectRef><cs:fontRef idx=\"minor\"><cs:styleClr val=\"auto\"/></cs:fontRef><cs:bodyPr lIns=\"38100\" anchor=\"ctr\"/>" + Kept + "</cs:floor>", StringComparison.Ordinal)
            .Replace("</cs:dataLabel>", "</cs:dataLabel><cs:dataLabelCallout><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"/></cs:dataLabelCallout>", StringComparison.Ordinal)
            .Replace("</cs:chartStyle>", Kept + "</cs:chartStyle>", StringComparison.Ordinal);
        string colors = Encoding.UTF8.GetString(LibreOfficePart("colors")).Replace("</cs:colorStyle>", "<cs:variation/><cs:variation><a:lumMod val=\"60000\"/></cs:variation>" + Kept + "</cs:colorStyle>", StringComparison.Ordinal);
        var deck = new FixtureDeck();
        OpcPart chart = AddChart(deck, 1, Space(BarPlot(Series()), External));
        _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", id: "rIdStyle");
        _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartColorStyle", "colors1.xml", id: "rIdColors");
        _ = deck.Add("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", Encoding.UTF8.GetBytes(style)).Add("/ppt/charts/colors1.xml", "application/vnd.ms-office.chartcolorstyle+xml", Encoding.UTF8.GetBytes(colors));
        return deck.Build();
    }

    /// <summary>Gives a deck whose charts declare what a chart can leave out, for the elements that no other chart of the tests has.</summary>
    public static byte[] Declared()
    {
        const string Protection = "<c:protection><c:chartObject val=\"1\"/><c:data val=\"1\"/><c:formatting val=\"1\"/><c:selection val=\"1\"/><c:userInterface val=\"1\"/></c:protection>";
        const string Layout = "<c:layout><c:manualLayout><c:layoutTarget val=\"inner\"/><c:xMode val=\"edge\"/><c:yMode val=\"edge\"/><c:wMode val=\"edge\"/><c:hMode val=\"edge\"/><c:x val=\"0.1\"/><c:y val=\"0.1\"/><c:w val=\"0.8\"/><c:h val=\"0.8\"/></c:manualLayout></c:layout>";
        const string DateAxis = "<c:dateAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"2\"/><c:crosses val=\"autoZero\"/><c:auto val=\"0\"/><c:baseTimeUnit val=\"days\"/><c:majorUnit val=\"1\"/><c:majorTimeUnit val=\"months\"/><c:minorUnit val=\"1\"/><c:minorTimeUnit val=\"months\"/></c:dateAx>";
        const string View = "<c:view3D><c:rotX val=\"15\"/><c:hPercent val=\"90\"/><c:rotY val=\"20\"/><c:depthPercent val=\"110\"/><c:rAngAx val=\"0\"/><c:perspective val=\"40\"/></c:view3D>";
        const string Values = "<c:val><c:numLit><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>4</c:v></c:pt><c:pt idx=\"1\"><c:v>5</c:v></c:pt></c:numLit></c:val>";
        const string Start = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>";
        const string Axes = "<c:axId val=\"1\"/><c:axId val=\"2\"/>";
        string xy = Values.Replace("c:val>", "c:xVal>", StringComparison.Ordinal) + Values.Replace("c:val>", "c:yVal>", StringComparison.Ordinal);
        string columns = Layout + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" + Start
            + "<c:invertIfNegative val=\"0\"/><c:pictureOptions><c:applyToFront val=\"0\"/><c:applyToSides val=\"0\"/><c:applyToEnd val=\"0\"/><c:pictureFormat val=\"stack\"/></c:pictureOptions><c:trendline><c:trendlineType val=\"linear\"/><c:dispRSqr val=\"0\"/><c:dispEq val=\"0\"/></c:trendline><c:errBars><c:errBarType val=\"both\"/><c:errValType val=\"fixedVal\"/><c:noEndCap val=\"0\"/><c:val val=\"1\"/></c:errBars>" + Values + "</c:ser>" + Axes + "</c:barChart>" + DateAxis + ValueAxis(2, 1, "l")
            + "<c:dTable><c:showHorzBorder val=\"0\"/><c:showVertBorder val=\"0\"/><c:showOutline val=\"0\"/><c:showKeys val=\"0\"/></c:dTable>";
        string line = "<c:layout/><c:lineChart><c:grouping val=\"standard\"/><c:varyColors val=\"0\"/>" + Start + "<c:marker><c:symbol val=\"circle\"/><c:size val=\"9\"/></c:marker>" + Values + "</c:ser>" + Axes + "</c:lineChart>" + DateAxis + ValueAxis(2, 1, "l");
        string bubbles = "<c:layout/><c:bubbleChart><c:varyColors val=\"0\"/>" + Start + "<c:invertIfNegative val=\"0\"/>" + xy + Values.Replace("c:val>", "c:bubbleSize>", StringComparison.Ordinal)
            + "<c:bubble3D val=\"1\"/></c:ser><c:bubble3D val=\"1\"/><c:bubbleScale val=\"80\"/><c:showNegBubbles val=\"0\"/><c:sizeRepresents val=\"w\"/>" + Axes + "</c:bubbleChart>" + ValueAxis(1, 2, "b") + ValueAxis(2, 1, "l");
        string ofPie = "<c:layout/><c:ofPieChart><c:ofPieType val=\"bar\"/><c:varyColors val=\"1\"/>" + Start + Values + "</c:ser><c:gapWidth val=\"90\"/><c:splitType val=\"pos\"/><c:splitPos val=\"1\"/><c:secondPieSize val=\"60\"/></c:ofPieChart>";
        string solids = "<c:layout/><c:bar3DChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" + Start + "<c:invertIfNegative val=\"0\"/>" + Values + "</c:ser><c:gapWidth val=\"90\"/><c:gapDepth val=\"90\"/><c:shape val=\"cone\"/>"
            + Axes + "<c:axId val=\"0\"/></c:bar3DChart>" + DateAxis + ValueAxis(2, 1, "l");
        string surface = "<c:layout/><c:surface3DChart><c:wireframe val=\"1\"/>" + Start + Values + "</c:ser>" + Axes + "<c:axId val=\"3\"/></c:surface3DChart>" + DateAxis + ValueAxis(2, 1, "l")
            + "<c:serAx><c:axId val=\"3\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"1\"/><c:crosses val=\"autoZero\"/></c:serAx>";
        var deck = new FixtureDeck();
        int number = 0;
        foreach (string plot in new[] { columns, line, bubbles, ofPie, solids, surface })
        {
            string xml = Space(plot, string.Empty, before: Protection);
            xml = plot == solids || plot == surface ? xml.Replace("<c:plotArea>", View + "<c:plotArea>", StringComparison.Ordinal) : xml;
            _ = AddChart(deck, ++number, xml, hasWorkbook: false);
        }

        return deck.Build();
    }

    private static byte[] ExternalLinks()
    {
        var deck = new FixtureDeck();
        foreach ((int number, string type, string target, string update) in new[] { (1, "oleObject", "file:///C:\\Data\\Book%201.xlsx", "0"), (2, "package", "https://example.com/data/book.xlsx", "1") })
        {
            OpcPart chart = AddChart(deck, number, Space(BarPlot(Series()), External.Replace("val=\"0\"", "val=\"" + update + "\"", StringComparison.Ordinal)), hasWorkbook: false);
            _ = chart.AddRelationship(R + type, target, OpcTargetMode.External, "rIdWorkbook");
        }

        return deck.Build();
    }

    // Every kind of shape and both kinds of anchors (table 5.12.1).
    private static byte[] UserShapes()
    {
        var deck = new FixtureDeck();
        OpcPart chart = AddChart(deck, 1, Space(BarPlot(Series()), External + "<c:userShapes r:id=\"rIdDrawing\"/>"));
        AddDrawing(deck, chart, "/ppt/drawings/drawing1.xml");
        return deck.Build();
    }

    // Two frames with one chart part, and two charts with one workbook, one style part and one drawing.
    private static byte[] SharedParts()
    {
        var deck = new FixtureDeck();
        OpcPart first = AddChart(deck, 1, Space(BarPlot(Series()), External + "<c:userShapes r:id=\"rIdDrawing\"/>"), frames: 2);
        OpcPart second = AddChart(deck, 2, Space(BarPlot(Series()), External + "<c:userShapes r:id=\"rIdDrawing\"/>", title: "Second"), hasWorkbook: false);
        _ = second.AddRelationship(R + "package", "../embeddings/Microsoft_Excel_Worksheet1.xlsx", id: "rIdWorkbook");
        AddDrawing(deck, first, "/ppt/drawings/drawing1.xml");
        _ = second.AddRelationship(R + "chartUserShapes", "../drawings/drawing1.xml", id: "rIdDrawing");
        _ = deck.Add("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", LibreOfficePart("style")).Add("/ppt/charts/colors1.xml", "application/vnd.ms-office.chartcolorstyle+xml", LibreOfficePart("colors"));
        foreach (OpcPart chart in new[] { first, second })
        {
            _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", id: "rIdStyle");
            _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartColorStyle", "colors1.xml", id: "rIdColors");
        }

        return deck.Build();
    }

    // A chart with the relationships of table 5.1 that no other deck has: colors of its own, a picture, a drawing for headers and footers, and a web link in the title.
    private static byte[] Related()
    {
        string slots = string.Concat(s_colorSlots.Select(static (slot, index) => string.Create(CultureInfo.InvariantCulture, $"<a:{slot}><a:srgbClr val=\"{index:X2}2233\"/></a:{slot}>")));
        const string Picture = "<c:spPr><a:blipFill><a:blip r:embed=\"rIdPicture\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill></c:spPr>";
        const string Print = "<c:printSettings><c:headerFooter/><c:pageMargins b=\"0.75\" l=\"0.7\" r=\"0.7\" t=\"0.75\" header=\"0.3\" footer=\"0.3\"/><c:pageSetup/><c:legacyDrawingHF r:id=\"rIdHeader\"/></c:printSettings>";
        var deck = new FixtureDeck();
        string xml = Space(BarPlot(Series()), Picture + External + Print, title: "Source").Replace("<a:rPr lang=\"en-US\"/><a:t>Source", "<a:rPr lang=\"en-US\"><a:hlinkClick r:id=\"rIdLink\"/></a:rPr><a:t>Source", StringComparison.Ordinal);
        OpcPart chart = AddChart(deck, 1, xml);
        _ = chart.AddRelationship(R + "themeOverride", "../theme/themeOverride1.xml", id: "rIdTheme");
        _ = chart.AddRelationship(R + "image", "../media/picture1.png", id: "rIdPicture");
        _ = chart.AddRelationship(R + "vmlDrawing", "../drawings/vmlDrawing1.vml", id: "rIdHeader");
        _ = chart.AddRelationship(R + "hyperlink", "https://example.com/source", OpcTargetMode.External, "rIdLink");
        _ = deck.Add("/ppt/theme/themeOverride1.xml", "application/vnd.openxmlformats-officedocument.themeOverride+xml", Encoding.UTF8.GetBytes("<a:themeOverride xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:clrScheme name=\"Own\">" + slots + "</a:clrScheme></a:themeOverride>"))
            .Add("/ppt/media/picture1.png", "image/png", FixtureDeck.Png)
            .Add("/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"LH\" style=\"width:10pt;height:10pt\"/></xml>"));
        return deck.Build();
    }

    private static byte[] Extended()
    {
        return Extended([.. Directory.EnumerateFiles(ExtendedFolder, "*.xml").Select(static file => Path.GetFileNameWithoutExtension(file)).Order(StringComparer.Ordinal)]);
    }

    private static byte[] Extended(string[] names)
    {
        var deck = new FixtureDeck();
        for (int number = 1; number <= names.Length; number++)
        {
            // The namespaces of table 5.2.2.
            string required = names[number - 1] switch
            {
                "funnel" => "cx2=\"http://schemas.microsoft.com/office/drawing/2015/10/21/chartex\"",
                "map" => "cx4=\"http://schemas.microsoft.com/office/drawing/2016/5/10/chartex\"",
                _ => "cx1=\"http://schemas.microsoft.com/office/drawing/2015/9/8/chartex\"",
            };
            OpcPart chart = AddExtendedChart(deck, number, required, File.ReadAllBytes(Path.Combine(ExtendedFolder, names[number - 1] + ".xml")));
            if (names[number - 1] == "waterfall")
            {
                _ = chart.AddRelationship(R + "package", "../embeddings/Microsoft_Excel_Worksheet1.xlsx", id: "rIdWorkbook");
                _ = deck.Add("/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", WorkbookContentType, Workbook());
            }
        }

        return deck.Build();
    }

    private static string ExtendedFolder => Path.Combine(Corpus.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Charts", "Extended");

    // A map with the outlines of two made-up regions in the readable form, each 30 degrees wide and high; the numbers are 1 and 2. White space and quotes are such that a writer of its own would change them.
    private static byte[] Maps()
    {
        const string Cx = "xmlns:cx=\"" + ExtendedNamespace + "\"";
        static string Region(string id, string name, int west, string rings)
        {
            return string.Create(CultureInfo.InvariantCulture, $"<cx:geoDataEntityQueryResult><cx:geoDataEntityQuery entityType=\"CountryRegion\" entityId=\"{id}\"/><cx:geoData entityName=\"{name}\" entityId=\"{id}\" east=\"{west + 30}\" west=\"{west}\" north=\"30.0\" south=\"0\"><cx:geoPolygons><cx:geoPolygon polygonId=\"1\"  numPoints='4' pcaRings=\"{rings}\"></cx:geoPolygon></cx:geoPolygons></cx:geoData></cx:geoDataEntityQueryResult>");
        }

        string geography = "<cx:geography projectionType=\"mercator\" viewedRegionType=\"countryRegion\" cultureLanguage=\"en-US\" cultureRegion=\"US\" attribution=\"Made up\"><cx:geoCache provider=\"{00000000-0000-0000-0000-000000000001}\"><cx:clear><cx:geoDataEntityQueryResults>\n  "
            + Region("w", "West", -30, "gq26257rQg25x857rQgi9oi67rQgq26257rQ") + "\n  " + Region("e", "East", 0, "Ag25x857rQgi9oi67rQgq26257rQ") + "\n</cx:geoDataEntityQueryResults></cx:clear></cx:geoCache></cx:geography>";
        string space = "<cx:chartSpace " + Cx + " xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><cx:chartData><cx:data id=\"0\">"
            + "<cx:strDim type=\"cat\"><cx:lvl ptCount=\"2\"><cx:pt idx=\"0\">West</cx:pt><cx:pt idx=\"1\">East</cx:pt></cx:lvl></cx:strDim><cx:numDim type=\"colorVal\"><cx:lvl ptCount=\"2\" formatCode=\"General\"><cx:pt idx=\"0\">1</cx:pt><cx:pt idx=\"1\">2</cx:pt></cx:lvl></cx:numDim></cx:data></cx:chartData>"
            + "<cx:chart><cx:plotArea><cx:plotAreaRegion><cx:series layoutId=\"regionMap\"><cx:dataId val=\"0\"/><cx:layoutPr><cx:regionLabelLayout val=\"none\"/>" + geography + "</cx:layoutPr></cx:series></cx:plotAreaRegion></cx:plotArea></cx:chart></cx:chartSpace>";

        var deck = new FixtureDeck();
        _ = AddExtendedChart(deck, 1, "cx4=\"http://schemas.microsoft.com/office/drawing/2016/5/10/chartex\"", Encoding.UTF8.GetBytes(space));
        return deck.Build();
    }

    // The prefix and the namespace that the frame requires.
    private static OpcPart AddExtendedChart(FixtureDeck deck, int number, string required, byte[] xml)
    {
        string name = "chartEx" + number.ToString(CultureInfo.InvariantCulture) + ".xml";
        string frame = Frame(0).Replace("\"" + C + "\"", "\"" + ExtendedNamespace + "\"", StringComparison.Ordinal).Replace("c:chart", "cx:chart", StringComparison.Ordinal).Replace("xmlns:c=", "xmlns:cx=", StringComparison.Ordinal);
        OpcPart slide = deck.Slide("<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:" + required + "><mc:Choice Requires=\"" + required[..3] + "\">" + frame + "</mc:Choice><mc:Fallback>" + FixtureDeck.Shape(4) + "</mc:Fallback></mc:AlternateContent>");
        _ = slide.AddRelationship("http://schemas.microsoft.com/office/2014/relationships/chartEx", "../charts/" + name, id: "rIdChart");
        var chart = new OpcPart("/ppt/charts/" + name, "application/vnd.ms-office.chartex+xml", xml);
        _ = deck.Add(chart);
        return chart;
    }

    // The Strict form of columns with a drawing and a link, and of a pie with a workbook. Percentages are texts with a sign in this form.
    private static byte[] Strict()
    {
        var deck = new FixtureDeck();
        OpcPart first = AddChart(deck, 1, Space(BarPlot(Series(), gap: "<c:gapWidth val=\"80%\"/><c:overlap val=\"-20%\"/>"), External + "<c:userShapes r:id=\"rIdDrawing\"/>"), hasWorkbook: false);
        _ = first.AddRelationship(R + "oleObject", "https://example.com/data/book.xlsx", OpcTargetMode.External, "rIdWorkbook");
        AddDrawing(deck, first, "/ppt/drawings/drawing1.xml");
        _ = AddChart(deck, 2, Space("<c:layout/><c:doughnutChart><c:varyColors val=\"1\"/>" + Series(isBar: false) + "<c:firstSliceAng val=\"90\"/><c:holeSize val=\"60%\"/></c:doughnutChart>", External));
        return ToStrict(deck.Build());
    }

    // The kinds of embedded workbooks that the library must not touch: one with macros, a template, a binary one and a compound file (table 5.1).
    private static byte[] Workbooks()
    {
        var deck = new FixtureDeck();
        (string Name, string Type, string Relationship, byte[] Content)[] workbooks =
        [
            ("Microsoft_Excel_Worksheet1.xlsx", WorkbookContentType, "package", Workbook()),
            ("Microsoft_Excel_Worksheet2.xlsm", "application/vnd.ms-excel.sheet.macroEnabled.12", "package", Workbook("application/vnd.ms-excel.sheet.macroEnabled.main+xml")),
            ("Microsoft_Excel_Worksheet3.xltx", "application/vnd.openxmlformats-officedocument.spreadsheetml.template", "package", Workbook("application/vnd.openxmlformats-officedocument.spreadsheetml.template.main+xml")),
            ("Microsoft_Excel_Worksheet4.xlsb", "application/vnd.ms-excel.sheet.binary.macroEnabled.12", "package", Workbook("application/vnd.ms-excel.sheet.binary.macroEnabled.main")),
            ("Microsoft_Excel_Worksheet6.xltm", "application/vnd.ms-excel.template.macroEnabled.12", "package", Workbook("application/vnd.ms-excel.template.macroEnabled.main+xml")),
            ("oleObject5.bin", "application/vnd.openxmlformats-officedocument.oleObject", "oleObject", Encoding.ASCII.GetBytes("a workbook of another format")),
        ];
        for (int number = 1; number <= workbooks.Length; number++)
        {
            (string name, string type, string relationship, byte[] content) = workbooks[number - 1];
            OpcPart chart = AddChart(deck, number, Space(BarPlot(Series()), External), hasWorkbook: false);
            _ = chart.AddRelationship(R + relationship, "../embeddings/" + name, id: "rIdWorkbook");
            _ = deck.Add("/ppt/embeddings/" + name, type, content);
        }

        return deck.Build();
    }

    // The parts as LibreOffice wrote them, each on a slide of its own (corpus/charts/roundtrip/README.md).
    private static byte[] LibreOffice()
    {
        var deck = new FixtureDeck();
        _ = deck.Add("/ppt/charts/style1.xml", "application/vnd.ms-office.chartstyle+xml", LibreOfficePart("style")).Add("/ppt/charts/colors1.xml", "application/vnd.ms-office.chartcolorstyle+xml", LibreOfficePart("colors"));
        string[] names = [.. Directory.EnumerateFiles(LibreOfficeFolder, "*.xml").Select(static file => Path.GetFileNameWithoutExtension(file)).Where(static name => name is not ("style" or "colors")).Order(StringComparer.Ordinal)];
        for (int number = 1; number <= names.Length; number++)
        {
            OpcPart chart = AddChart(deck, number, Encoding.UTF8.GetString(LibreOfficePart(names[number - 1])), hasWorkbook: false);
            _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartStyle", "style1.xml", id: "rId1");
            _ = chart.AddRelationship("http://schemas.microsoft.com/office/2011/relationships/chartColorStyle", "colors1.xml", id: "rId2");
        }

        return deck.Build();
    }

    private static string LibreOfficeFolder => Path.Combine(Corpus.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Charts", "LibreOffice");

    private static byte[] LibreOfficePart(string name)
    {
        return File.ReadAllBytes(Path.Combine(LibreOfficeFolder, name + ".xml"));
    }

    /// <summary>Adds a slide with a chart.</summary>
    private static OpcPart AddChart(FixtureDeck deck, int number, string xml, bool hasWorkbook = true, int frames = 1)
    {
        string text = number.ToString(CultureInfo.InvariantCulture);
        OpcPart slide = deck.Slide(string.Concat(Enumerable.Range(0, frames).Select(Frame)));
        _ = slide.AddRelationship(R + "chart", "../charts/chart" + text + ".xml", id: "rIdChart");
        var chart = new OpcPart("/ppt/charts/chart" + text + ".xml", ChartContentType, xml);
        _ = deck.Add(chart);
        if (hasWorkbook)
        {
            _ = chart.AddRelationship(R + "package", "../embeddings/Microsoft_Excel_Worksheet" + text + ".xlsx", id: "rIdWorkbook");
            _ = deck.Add("/ppt/embeddings/Microsoft_Excel_Worksheet" + text + ".xlsx", WorkbookContentType, Workbook());
        }

        return chart;
    }

    private static string Frame(int index)
    {
        string id = (4 + index).ToString(CultureInfo.InvariantCulture);
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"Chart " + id + "\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"" + (500_000 * (index + 1)).ToString(CultureInfo.InvariantCulture) + "\" y=\"500000\"/><a:ext cx=\"6096000\" cy=\"3429000\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + C + "\"><c:chart xmlns:c=\"" + C + "\" r:id=\"rIdChart\"/></a:graphicData></a:graphic></p:graphicFrame>";
    }

    private static string Space(string plot, string end, string? title = null, string chartExtensions = "", string after = "", string before = "")
    {
        string heading = title is null ? string.Empty : "<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>" + title + "</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";
        return "<c:chartSpace " + ChartNamespaces + "><c:date1904 val=\"0\"/><c:roundedCorners val=\"0\"/>" + before + "<c:chart>" + heading + "<c:autoTitleDeleted val=\"" + (title is null ? "1" : "0") + "\"/><c:plotArea>" + plot
            + "</c:plotArea><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/>" + chartExtensions + "</c:chart>" + end + after + "</c:chartSpace>";
    }

    private static string BarPlot(string series, string axisExtensions = "", string gap = "<c:gapWidth val=\"150\"/>")
    {
        return "<c:layout/><c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" + series + gap + "<c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>"
            + "<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>" + AxisRest
            + "<c:crossAx val=\"2\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/>" + axisExtensions + "</c:catAx>" + ValueAxis(2, 1, "l");
    }

    private static string ValueAxis(int id, int other, string position)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<c:valAx><c:axId val=\"{id}\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"{position}\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>{AxisRest}<c:crossAx val=\"{other}\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"between\"/></c:valAx>");
    }

    private static string Series(string labels = "", string valuesExtensions = "", string extensions = "", bool isBar = true)
    {
        return "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:tx><c:strRef><c:f>Sheet1!$B$1</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>North</c:v></c:pt></c:strCache></c:strRef></c:tx>" + (isBar ? "<c:invertIfNegative val=\"0\"/>" : string.Empty) + labels
            + "<c:cat><c:strRef><c:f>Sheet1!$A$2:$A$3</c:f><c:strCache><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>Q1</c:v></c:pt><c:pt idx=\"1\"><c:v>Q2</c:v></c:pt></c:strCache></c:strRef></c:cat>" + Values(extensions: valuesExtensions) + extensions + "</c:ser>";
    }

    private static string Values(string name = "val", string extensions = "")
    {
        return "<c:" + name + "><c:numRef><c:f>Sheet1!$B$2:$B$3</c:f><c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"2\"/><c:pt idx=\"0\"><c:v>4</c:v></c:pt><c:pt idx=\"1\"><c:v>-2</c:v></c:pt></c:numCache>" + extensions + "</c:numRef></c:" + name + ">";
    }

    private static void AddDrawing(FixtureDeck deck, OpcPart chart, string name)
    {
        const string Rectangle = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
        const string Box = "<a:xfrm><a:off x=\"100000\" y=\"100000\"/><a:ext cx=\"900000\" cy=\"400000\"/></a:xfrm>";
        static string Shape(int id, string shape)
        {
            return string.Create(CultureInfo.InvariantCulture, $"<cdr:sp macro=\"\" textlink=\"\"><cdr:nvSpPr><cdr:cNvPr id=\"{id}\" name=\"{shape}\"/><cdr:cNvSpPr/></cdr:nvSpPr><cdr:spPr>{Box}{Rectangle}</cdr:spPr><cdr:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>{shape}</a:t></a:r></a:p></cdr:txBody></cdr:sp>");
        }

        static string Anchor(string shape)
        {
            return "<cdr:relSizeAnchor><cdr:from><cdr:x>0.1</cdr:x><cdr:y>0.1</cdr:y></cdr:from><cdr:to><cdr:x>0.4</cdr:x><cdr:y>0.3</cdr:y></cdr:to>" + shape + "</cdr:relSizeAnchor>";
        }

        const string Table = "<cdr:graphicFrame macro=\"\"><cdr:nvGraphicFramePr><cdr:cNvPr id=\"8\" name=\"Table\"/><cdr:cNvGraphicFramePr/></cdr:nvGraphicFramePr><cdr:xfrm><a:off x=\"100000\" y=\"100000\"/><a:ext cx=\"900000\" cy=\"400000\"/></cdr:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"900000\"/></a:tblGrid><a:tr h=\"400000\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></cdr:graphicFrame>";
        var drawing = new OpcPart(
            name,
            DrawingContentType,
            "<c:userShapes " + ChartNamespaces + " xmlns:cdr=\"http://schemas.openxmlformats.org/drawingml/2006/chartDrawing\">" + Anchor(Shape(2, "Peak"))
            + "<cdr:absSizeAnchor><cdr:from><cdr:x>0.5</cdr:x><cdr:y>0.5</cdr:y></cdr:from><cdr:ext cx=\"900000\" cy=\"400000\"/>" + Shape(3, "Fixed size") + "</cdr:absSizeAnchor>"
            + Anchor("<cdr:grpSp><cdr:nvGrpSpPr><cdr:cNvPr id=\"4\" name=\"Group\"/><cdr:cNvGrpSpPr/></cdr:nvGrpSpPr><cdr:grpSpPr><a:xfrm><a:off x=\"100000\" y=\"100000\"/><a:ext cx=\"900000\" cy=\"400000\"/><a:chOff x=\"100000\" y=\"100000\"/><a:chExt cx=\"900000\" cy=\"400000\"/></a:xfrm></cdr:grpSpPr>" + Shape(5, "Inner") + "</cdr:grpSp>")
            + Anchor("<cdr:cxnSp macro=\"\"><cdr:nvCxnSpPr><cdr:cNvPr id=\"6\" name=\"Line\"/><cdr:cNvCxnSpPr/></cdr:nvCxnSpPr><cdr:spPr>" + Box + "<a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom><a:ln w=\"12700\"/></cdr:spPr></cdr:cxnSp>")
            + Anchor("<cdr:pic><cdr:nvPicPr><cdr:cNvPr id=\"7\" name=\"Logo\"/><cdr:cNvPicPr/></cdr:nvPicPr><cdr:blipFill><a:blip r:embed=\"rIdLogo\"/><a:stretch><a:fillRect/></a:stretch></cdr:blipFill><cdr:spPr>" + Box + Rectangle + "</cdr:spPr></cdr:pic>")
            + Anchor(Table) + "</c:userShapes>");
        _ = drawing.AddRelationship(R + "image", "../media/logo1.png", id: "rIdLogo");
        _ = deck.Add(drawing).Add("/ppt/media/logo1.png", "image/png", FixtureDeck.Png);
        _ = chart.AddRelationship(R + "chartUserShapes", ".." + name["/ppt".Length..], id: "rIdDrawing");
    }

    // The core properties and the package keep their names.
    private static byte[] ToStrict(byte[] package)
    {
        using var stream = new MemoryStream();
        using (var output = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var input = new ZipArchive(new MemoryStream(package));
            foreach (ZipArchiveEntry entry in input.Entries)
            {
                using Stream content = entry.Open();
                using var bytes = new MemoryStream();
                content.CopyTo(bytes);
                byte[] data = bytes.ToArray();
                if (Path.GetExtension(entry.FullName) is ".xml" or ".rels" && entry.FullName != "[Content_Types].xml")
                {
                    var text = new StringBuilder(Encoding.UTF8.GetString(data));
                    foreach ((string transitional, string strict) in s_strict)
                    {
                        _ = text.Replace(transitional, strict);
                    }

                    if (entry.FullName == "ppt/presentation.xml")
                    {
                        _ = text.Replace("<p:presentation ", "<p:presentation conformance=\"strict\" ");
                    }

                    data = Encoding.UTF8.GetBytes(text.ToString());
                }

                ZipArchiveEntry copy = output.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                copy.LastWriteTime = entry.LastWriteTime;
                using Stream target = copy.Open();
                target.Write(data);
            }
        }

        return stream.ToArray();
    }
}
