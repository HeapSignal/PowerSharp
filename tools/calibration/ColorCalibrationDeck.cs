// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Calibration;

/// <summary>A swatch of the color calibration deck.</summary>
/// <param name="Slide">The number of the slide, from 1.</param>
/// <param name="Name">The name of the shape.</param>
/// <param name="Base">The base color: its element and attributes.</param>
/// <param name="Transform">The transform element with its value, or an empty string.</param>
/// <param name="X">The middle of the swatch in points from the left edge.</param>
/// <param name="Y">The middle of the swatch in points from the upper edge.</param>
internal sealed record DeckSwatch(int Slide, string Name, string Base, string Transform, int X, int Y);

/// <summary>
/// The calibration deck of the color transforms (T04.09.01, TR-CORE-005): the first slide has a swatch for each transform and value over twelve base colors, the second one base
/// colors given in linear light and as hue, saturation and luminance. The package is written with the independent test package builder, not with PowerSharp's writer.
/// </summary>
internal static class ColorCalibrationDeck
{
    /// <summary>The number of swatches on the first slide: 12 base colors with 21 transforms at five percentages, two at four angles and five without a value.</summary>
    public const int TransformSwatches = 12 * ((21 * 5) + (2 * 4) + 5);

    private const int Columns = 48;
    private const int CellWidth = 20;
    private const int CellHeight = 18;
    private const int EmuPerPoint = 12_700;
    private const string Namespaces = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    private const string SecondSlide = "/ppt/slides/slide2.xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    private static readonly string[] s_bases = ["FF0000", "00FF00", "0000FF", "000000", "FFFFFF", "808080", "C0C0C0", "4472C4", "ED7D31", "FFC000", "70AD47", "5B9BD5"];

    private static readonly string[] s_ratios =
    [
        "tint", "shade", "alpha", "alphaOff", "alphaMod", "hueMod", "sat", "satOff", "satMod", "lum", "lumOff", "lumMod", "red", "redOff", "redMod", "green", "greenOff", "greenMod",
        "blue", "blueOff", "blueMod",
    ];

    /// <summary>Lists the swatches in the order of the shapes.</summary>
    public static IReadOnlyList<DeckSwatch> Swatches { get; } = [.. Place(1, Transforms()), .. Place(2, Bases())];

    /// <summary>Writes the deck.</summary>
    public static byte[] Build()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        Replace(builder, MinimalPptx.SlidePartName, _ => SlideXml(1));
        Replace(builder, MinimalPptx.PresentationPartName, static xml => xml.Replace("<p:sldId id=\"256\" r:id=\"rId2\"/>", "<p:sldId id=\"256\" r:id=\"rId2\"/><p:sldId id=\"257\" r:id=\"rId7\"/>", StringComparison.Ordinal));
        string relationships = MinimalPptx.GetRelationshipBase(MinimalPptxVariant.Transitional);
        _ = builder.Parts.Single(static part => part.PartName == MinimalPptx.PresentationPartName).AddRelationship(relationships + "/slide", "slides/slide2.xml", id: "rId7");
        var second = new OpcPart(SecondSlide, SlideContentType, SlideXml(2));
        _ = second.AddRelationship(relationships + "/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        return builder.AddPart(second).Build();
    }

    /// <summary>Writes the list of the swatches: one line for each, with its color and the middle of it in points.</summary>
    public static string Sidecar()
    {
        var json = new StringBuilder("{\n  \"schemaVersion\": 1,\n  \"license\": \"MIT\",\n  \"generator\": \"tools/calibration/WriteColorDeck.cs\",\n  \"unit\": \"pt\",\n  \"slideSize\": [960, 540],\n  \"swatches\": [\n");
        for (int i = 0; i < Swatches.Count; i++)
        {
            DeckSwatch swatch = Swatches[i];
            _ = json.Append(
                CultureInfo.InvariantCulture,
                $"    {{ \"slide\": {swatch.Slide}, \"name\": \"{swatch.Name}\", \"base\": \"{swatch.Base}\", \"transform\": \"{swatch.Transform}\", \"center\": [{swatch.X}, {swatch.Y}] }}{(i + 1 < Swatches.Count ? "," : string.Empty)}\n");
        }

        return json.Append("  ]\n}\n").ToString();
    }

    private static void Replace(OpcBuilder builder, string name, Func<string, string> change)
    {
        OpcPart old = builder.Parts.Single(part => part.PartName == name);
        var part = new OpcPart(name, old.ContentType, change(old.Xml!));
        foreach (OpcRelationship relationship in old.Relationships)
        {
            part.Relationships.Add(relationship);
        }

        builder.Parts[builder.Parts.IndexOf(old)] = part;
    }

    private static IEnumerable<(string Base, string Transform)> Transforms()
    {
        foreach (string color in s_bases)
        {
            foreach (string kind in s_ratios)
            {
                for (int percent = 0; percent <= 100; percent += 25)
                {
                    yield return ($"srgbClr val='{color}'", string.Create(CultureInfo.InvariantCulture, $"{kind} val='{percent * 1_000}'"));
                }
            }

            foreach (string kind in new[] { "hue", "hueOff" })
            {
                for (int degrees = 0; degrees < 360; degrees += 90)
                {
                    yield return ($"srgbClr val='{color}'", string.Create(CultureInfo.InvariantCulture, $"{kind} val='{degrees * 60_000}'"));
                }
            }

            foreach (string kind in new[] { "comp", "inv", "gray", "gamma", "invGamma" })
            {
                yield return ($"srgbClr val='{color}'", kind);
            }
        }
    }

    // Colors in linear light and in HSL, plain and with a transform. Many of the HSL ones are exact halves in 8 bits.
    private static IEnumerable<(string Base, string Transform)> Bases()
    {
        for (int i = 0; i < 200; i++)
        {
            string color = string.Create(CultureInfo.InvariantCulture, $"scrgbClr r='{i * 1_003 % 100_001}' g='{i * 37_021 % 100_001}' b='{i * 61_057 % 100_001}'");
            yield return (color, string.Empty);
            yield return (color, i % 2 == 0 ? "satMod val='50000'" : "lumMod val='50000'");
        }

        for (int hue = 0; hue < 360; hue += 15)
        {
            foreach (int saturation in new[] { 25, 50, 75, 100 })
            {
                foreach (int luminance in new[] { 25, 50, 75 })
                {
                    string color = string.Create(CultureInfo.InvariantCulture, $"hslClr hue='{hue * 60_000}' sat='{saturation * 1_000}' lum='{luminance * 1_000}'");
                    yield return (color, string.Empty);
                    yield return (color, saturation % 50 == 0 ? "lumMod val='50000'" : "satMod val='50000'");
                }
            }
        }
    }

    private static IEnumerable<DeckSwatch> Place(int slide, IEnumerable<(string Base, string Transform)> colors)
    {
        int i = 0;
        foreach ((string color, string transform) in colors)
        {
            int x = (i % Columns * CellWidth) + (CellWidth / 2);
            int y = (i / Columns * CellHeight) + (CellHeight / 2);
            i++;
            yield return new DeckSwatch(slide, string.Create(CultureInfo.InvariantCulture, $"Swatch {slide}.{i}"), color, transform, x, y);
        }
    }

    private static string SlideXml(int slide)
    {
        StringBuilder xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld ")
            .Append(Namespaces)
            .Append("><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>\n");
        int id = 1;
        foreach (DeckSwatch swatch in Swatches.Where(swatch => swatch.Slide == slide))
        {
            id++;
            string element = swatch.Base.Split(' ')[0];
            string transform = swatch.Transform.Length == 0 ? string.Empty : $"<a:{swatch.Transform}/>";
            string color = $"<a:{swatch.Base}>{transform}</a:{element}>".Replace('\'', '"');
            _ = xml.Append(
                CultureInfo.InvariantCulture,
                $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{swatch.Name}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{(swatch.X - (CellWidth / 2)) * EmuPerPoint}\" y=\"{(swatch.Y - (CellHeight / 2)) * EmuPerPoint}\"/>")
                .Append(CultureInfo.InvariantCulture, $"<a:ext cx=\"{CellWidth * EmuPerPoint}\" cy=\"{CellHeight * EmuPerPoint}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>")
                .Append("<a:solidFill>").Append(color).Append("</a:solidFill><a:ln><a:noFill/></a:ln></p:spPr></p:sp>\n");
        }

        return xml.Append("</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>\n").ToString();
    }
}
