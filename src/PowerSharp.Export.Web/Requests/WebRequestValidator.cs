// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg.Requests;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Requests;

/// <summary>
/// Checks what a request for a web format cannot have because it is code (<c>PSA3004</c>, FR-WEB-343), and what it sets on single shapes (<c>PSA3002</c>, FR-WEB-342). The templates
/// (<c>PSA3001</c>, FR-WEB-341) are compiled by <see cref="WebRequestMapper"/>, and the export itself leaves out a style sheet that is not safe (<c>PS3003</c>, FR-WEB-034).
/// </summary>
internal static class WebRequestValidator
{
    /// <summary>An item of <c>shapeAttributes</c> is not valid.</summary>
    internal const string AttributesCode = "PSA3002";

    /// <summary>The request has hooks, trusted HTML, scripts or an engine.</summary>
    internal const string CodeCode = "PSA3004";

    /// <summary>The most items of <c>shapeAttributes</c>.</summary>
    internal const int MaxShapeAttributes = 1000;

    private const int MaxShownLength = 64;

    // The names under which the typed API takes code, and those that somebody would try. Their case does not count.
    private static readonly Lazy<FrozenSet<string>> s_code = new(static () => new[]
    {
        "callbacks", "customEngine", "documentEnd", "documentStart", "engine", "eventHandlers", "hook", "hooks", "javascript", "rawHtml", "resourcePolicy", "resourceUrl", "script", "scripts",
        "shapeEnd", "shapeStart", "slideEnd", "slideStart", "templateEngine", "trustedHtml",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>Finds a member that would bring code into the page. It is refused by its name, before anything reads it.</summary>
    /// <param name="options">The member of the format.</param>
    /// <param name="pointer">Its place in the request.</param>
    /// <returns>The error, or <see langword="null"/> when there is none.</returns>
    public static OpError? FindCode(JsonElement options, string pointer)
    {
        if (options.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in options.EnumerateArray())
            {
                if (FindCode(item, pointer + "/" + MessageText.Invariant(index)) is { } inside)
                {
                    return inside;
                }

                index++;
            }
        }

        if (options.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (JsonProperty member in options.EnumerateObject())
        {
            string place = pointer + "/" + member.Name;
            if (s_code.Value.Contains(member.Name))
            {
                return ExportRequestJson.Error(
                    CodeCode, place, "Hooks, trusted HTML, scripts and engines are code, which a request cannot bring.", ["no " + member.Name],
                    hint: "Leave the member out. Use css, templates or shapeAttributes for the look of the page; only a program that calls the library can add code.");
            }

            // The names of templates and of data attributes are free.
            if (member.Name is not ("templates" or "data") && FindCode(member.Value, place) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>Checks the member <c>shapeAttributes</c> and makes the option.</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> to read the refs without looking for their shapes.</param>
    /// <param name="positions">The exported slides, from 1; all when it is <see langword="null"/>.</param>
    /// <param name="items">The items.</param>
    /// <param name="layer">The semantic layer of the page, whose elements get the attributes.</param>
    /// <param name="pointer">The place of the list in the request.</param>
    /// <param name="check">Counts the items.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The option, without the items that are wrong.</returns>
    public static IReadOnlyList<HtmlShapeAttributes> ShapeAttributes(
        Presentation? presentation,
        IReadOnlyList<int>? positions,
        IReadOnlyList<HtmlShapeAttributesRequest>? items,
        HtmlSemanticLayer layer,
        string pointer,
        ExportRequestChecks check,
        ICollection<OpError> errors)
    {
        if (items is not { Count: > 0 })
        {
            return [];
        }

        check.Count(items.Count, MaxShapeAttributes, pointer);
        if (layer == HtmlSemanticLayer.None)
        {
            errors.Add(Error(pointer, "The page has no elements for shapes, because semanticLayer is none.", ["semanticLayer: visuallyHidden", "semanticLayer: visible"]));
            return [];
        }

        positions ??= presentation is null ? [] : [.. Enumerable.Range(1, presentation.Slides.Count)];
        HashSet<Slide> slides = presentation is null ? [] : [.. positions.Select(position => presentation.Slides[position - 1])];
        var result = new List<HtmlShapeAttributes>();
        var seen = new HashSet<ElementRef>();
        for (int i = 0; i < Math.Min(items.Count, MaxShapeAttributes); i++)
        {
            string place = pointer + "/" + MessageText.Invariant(i);
            HtmlShapeAttributesRequest item = items[i];
            ElementRef? reference;
            if (presentation is null)
            {
                if (!ElementRef.TryParse(item.Ref, out reference))
                {
                    errors.Add(Error(place + "/ref", "The text is not a ref.", ["slide:<id>/shape:<id>"], Shown(item.Ref)));
                    continue;
                }
            }
            else if (SvgRequestValidator.FindShape(presentation, slides, item.Ref) is { } shape)
            {
                reference = ElementRef.Of(shape);
            }
            else
            {
                errors.Add(SvgRequestValidator.NoShape(presentation, positions, item.Ref, AttributesCode, place + "/ref"));
                continue;
            }

            if (!seen.Add(reference))
            {
                errors.Add(Error(place + "/ref", "The shape has another item in the list.", ["one item for each shape"]));
                continue;
            }

            if (CheckNames(item, place, errors))
            {
                result.Add(new HtmlShapeAttributes(reference) { Classes = item.Classes ?? [], Data = item.Data ?? ReadOnlyDictionary<string, string>.Empty });
            }
        }

        return result;
    }

    private static bool CheckNames(HtmlShapeAttributesRequest item, string place, ICollection<OpError> errors)
    {
        int before = errors.Count;
        for (int i = 0; i < (item.Classes?.Count ?? 0); i++)
        {
            if (!HtmlShapeAttributes.IsClass(item.Classes![i]))
            {
                errors.Add(Error(
                    place + "/classes/" + MessageText.Invariant(i), "A class starts with a letter or _, has letters, digits, _ and -, and does not start with ps-, which the classes of the page do.",
                    ["^(?!ps-)[A-Za-z_][A-Za-z0-9_-]*$"], Shown(item.Classes[i])));
            }
        }

        foreach ((string name, string value) in item.Data ?? ReadOnlyDictionary<string, string>.Empty)
        {
            if (!HtmlShapeAttributes.IsDataName(name) || value is null)
            {
                errors.Add(Error(
                    place + "/data", "The name of a data attribute starts with a lowercase letter, has lowercase letters, digits and -, and is not ref. Its value is a text.", ["^[a-z][a-z0-9-]*$"], Shown(name)));
            }
        }

        return errors.Count == before;
    }

    private static OpError Error(string pointer, string detail, IReadOnlyList<string> expected, string? found = null)
    {
        return ExportRequestJson.Error(AttributesCode, pointer, detail, expected, found);
    }

    private static string? Shown(string? text)
    {
        return text is null ? null : MessageText.Sanitize(text.Length > MaxShownLength ? text[..MaxShownLength] : text);
    }
}
