// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The data styles of the date and time formats (<c>datetime1</c> to <c>datetime13</c>) that the fields of one part use (FR-ODP-206, spec 23 section 4.4).</summary>
/// <param name="prefix">What the names begin with: the automatic styles of the two parts share one element in a flat document, so their names must differ.</param>
internal sealed class OdfDateStyleTable(string prefix = "")
{
    // Each code has the components by which OdfFieldMapper finds the number of the format again.
    private static readonly string[] s_codes =
    [
        "m/d/yyyy",
        "dddd, mmmm dd, yyyy",
        "d mmmm yyyy",
        "mmmm dd, yyyy",
        "dd-mmm-yy",
        "mmmm yy",
        "mmm-yy",
        "m/d/yyyy h:mm AM/PM",
        "m/d/yyyy h:mm:ss AM/PM",
        "h:mm",
        "h:mm:ss",
        "h:mm AM/PM",
        "h:mm:ss AM/PM",
    ];

    private readonly SortedSet<int> _used = [];
    private readonly Dictionary<OdfStyleElement, string> _kept = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gives the name of the style of a format, which is written from now on.</summary>
    /// <param name="format">The number of the format.</param>
    /// <returns>The name, or <see langword="null"/> for a number that is no format.</returns>
    internal string? GetName(int format)
    {
        if (format < 1 || format > s_codes.Length)
        {
            return null;
        }

        _ = _used.Add(format);
        return NameOf(format);
    }

    /// <summary>Gives the name of a style of the file that was read, which is written from now on.</summary>
    /// <param name="style">The style.</param>
    /// <returns>The name.</returns>
    internal string GetName(OdfStyleElement style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (!_kept.TryGetValue(style, out string? name))
        {
            name = prefix + "datestyle" + (_kept.Count + 1).ToString(CultureInfo.InvariantCulture);
            _kept.Add(style, name);
        }

        return name;
    }

    /// <summary>Writes the styles that are in use as children of <c>office:automatic-styles</c>.</summary>
    /// <param name="writer">The writer of the part.</param>
    internal void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (int format in _used)
        {
            _ = NumberStyleConverter.Write(writer, NameOf(format), s_codes[format - 1]);
        }

        foreach ((OdfStyleElement style, string name) in _kept)
        {
            OdfResourcePreservation.Write(writer, new OdfStyleElement(
                style.NamespaceUri,
                style.LocalName,
                style.Prefix,
                [.. style.Attributes.Select(attribute => attribute is { Namespace: OdfNamespace.Style, LocalName: "name" } ? attribute with { Value = name } : attribute)],
                style.Children,
                style.Text));
        }
    }

    private string NameOf(int format)
    {
        return prefix + "datetime" + format.ToString(CultureInfo.InvariantCulture);
    }
}
