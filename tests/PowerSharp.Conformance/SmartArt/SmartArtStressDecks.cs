// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.SmartArt;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>Decks with more nodes, levels, text or diagrams than a person makes (T18.27.01), with the names that <c>corpus/smartart/manifest.json</c> has.</summary>
internal static class SmartArtStressDecks
{
    /// <summary>Text with markup, scripts of both directions, characters outside the BMP and what looks like an escape of OOXML.</summary>
    internal const string Odd = "Ünï <&\"'> 漢字 עברית العربية \U0001F600 _x0041_ %41\u00A0\u200F";

    private static readonly SortedDictionary<string, (SmartArtLayout Layout, int Diagrams, Func<SmartArtNodeSpec[]> Nodes, bool Reversed)> s_decks = new(StringComparer.Ordinal)
    {
        ["generated/smartart-deep-levels"] = (SmartArtLayout.VerticalBulletList, 1, static () => [Chain(1, 40)], false),
        ["generated/smartart-long-text"] = (SmartArtLayout.BasicProcess, 1, static () => [new(string.Join(' ', Enumerable.Repeat("A long sentence that has to wrap many times.", 500))), new(new string('m', 5_000)), new("Short")], false),
        ["generated/smartart-many-diagrams"] = (SmartArtLayout.BasicCycle, 60, static () => Flat(5), false),
        ["generated/smartart-many-nodes"] = (SmartArtLayout.BasicBlockList, 1, static () => Flat(500), false),
        ["generated/smartart-odd-text"] = (SmartArtLayout.VerticalBulletList, 1, static () => [new(Odd, [new(Odd), new(string.Empty)]), new(string.Empty), new("   "), new("Line one\nline two")], true),
        ["generated/smartart-wide-chart"] = (SmartArtLayout.OrganizationChart, 1, static () => [new("Root", [new("Assistant", IsAssistant: true), .. Enumerable.Range(1, 12).Select(static i => new SmartArtNodeSpec(Name(i), Flat(8)))])], false),
    };

    /// <summary>Gets the names of the decks.</summary>
    public static IEnumerable<string> Ids => s_decks.Keys;

    /// <summary>Makes a deck.</summary>
    /// <param name="id">Its name.</param>
    /// <returns>The package.</returns>
    public static byte[] Build(string id)
    {
        (SmartArtLayout layout, int diagrams, _, bool reversed) = s_decks[id];
        using var presentation = Presentation.Create();
        for (int i = 0; i < diagrams; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            _ = slide.Shapes.Shapes.AddSmartArt(
                new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(800), Length.FromPoints(420)),
                layout,
                new SmartArtCreateOptions { Nodes = GetNodes(id), Reversed = reversed });
        }

        return FixtureRoundTrip.Save(presentation, new SaveOptions { Layout = RenderingLayoutServices.Default });
    }

    /// <summary>Gets the nodes that each diagram of a deck was made from.</summary>
    public static SmartArtNodeSpec[] GetNodes(string id)
    {
        return s_decks[id].Nodes();
    }

    /// <summary>Gets the number of diagrams in a deck.</summary>
    public static int CountDiagrams(string id)
    {
        return s_decks[id].Diagrams;
    }

    private static SmartArtNodeSpec[] Flat(int count)
    {
        return [.. Enumerable.Range(1, count).Select(static i => new SmartArtNodeSpec(Name(i)))];
    }

    private static SmartArtNodeSpec Chain(int level, int levels)
    {
        return new SmartArtNodeSpec(Name(level), level == levels ? null : [Chain(level + 1, levels)]);
    }

    private static string Name(int number)
    {
        return "Node " + number.ToString(CultureInfo.InvariantCulture);
    }
}
