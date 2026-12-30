// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Shapes;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>The decks of the mapping tests, by a name such as <c>extended/box</c>.</summary>
internal static class ChartMappingDecks
{
    /// <summary>Makes a deck.</summary>
    /// <param name="name">The folder and the name of a chart, or the name of a deck of <see cref="ChartDecks"/>.</param>
    public static byte[] Make(string name)
    {
        string[] parts = name.Split('/');
        return parts.Length == 1 && ChartDecks.All.TryGetValue(name, out Func<byte[]>? make) ? make() : parts[0] switch
        {
            "extended" => ChartDecks.Extended(parts[1]),
            "rare" => ChartDecks.Rare(parts[1]),
            "libreoffice" => ChartDecks.FromLibreOffice(parts[1]),
            "columns" => ChartDecks.Columns(),
            "declared" => ChartDecks.Declared(),
            _ => throw new ArgumentException("There is no deck " + name + ".", nameof(name)),
        };
    }

    /// <summary>Finds the part of the chart family that has a place.</summary>
    /// <returns>The name of the part and the position of its chart: a chart part belongs to the slide with its number, a drawing or a style to the first chart.</returns>
    public static (string Part, int Chart) Find(ChartPackage package, string at)
    {
        string part = package.ChartFamily.First(part => ChartMarkup.Has(package.Xml(part), at));
        string number = string.Concat(Path.GetFileNameWithoutExtension(part).Where(char.IsAsciiDigit));
        return (part, ChartCorpus.IsChart(part) ? int.Parse(number, System.Globalization.CultureInfo.InvariantCulture) - 1 : 0);
    }

    /// <summary>Gets a chart by its position.</summary>
    public static Chart ChartOf(Presentation presentation, int index)
    {
        return presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartShape>()).ElementAt(index).Chart;
    }
}
