// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>Writes the classes and data attributes that the caller sets on the elements of single shapes (FR-WEB-342).</summary>
/// <param name="attributes">The option.</param>
internal sealed class ShapeAttributeWriter(IReadOnlyList<HtmlShapeAttributes> attributes)
{
    private readonly Dictionary<string, HtmlShapeAttributes> _attributes = attributes.ToDictionary(static item => item.Ref.ToString(), StringComparer.Ordinal);

    /// <summary>Tells whether a shape has any.</summary>
    /// <param name="reference">The ref of the shape.</param>
    public bool Has(string reference)
    {
        return _attributes.ContainsKey(reference);
    }

    /// <summary>Writes them on the element that was just started, after the class of the page.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="reference">The ref of the shape, or <see langword="null"/>.</param>
    /// <param name="own">The class that the page gives the element, or <see langword="null"/>.</param>
    public void Write(HtmlWriter writer, string? reference, string? own = null)
    {
        HtmlShapeAttributes? item = reference is null ? null : _attributes.GetValueOrDefault(reference);
        string classes = string.Join(' ', (item?.Classes ?? []).Prepend(own).Where(static name => !string.IsNullOrEmpty(name)).Distinct(StringComparer.Ordinal));
        if (classes.Length > 0)
        {
            _ = writer.Attribute("class", classes);
        }

        // In the order of the names, so that the page does not depend on the order of a request.
        foreach ((string name, string value) in item?.Data.OrderBy(static pair => pair.Key, StringComparer.Ordinal) ?? Enumerable.Empty<KeyValuePair<string, string>>())
        {
            _ = writer.Attribute("data-" + name, value);
        }
    }
}
