// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg;

namespace PowerSharp.Export.Web;

/// <summary>The classes and data attributes that a page sets on the element of a shape (spec 30 section 12.1, FR-WEB-342).</summary>
/// <param name="Ref">The ref of the shape.</param>
public sealed record HtmlShapeAttributes(ElementRef Ref)
{
    // The classes of the pages themselves. A caller who sets one could hide content that has to be there.
    private const string OwnClassPrefix = "ps-";

    /// <summary>Gets the classes. A class starts with a letter or <c>_</c> and has letters, digits, <c>_</c> and <c>-</c>; <c>ps-</c> at its start is for the classes of the export.</summary>
    public IReadOnlyList<string> Classes { get; init; } = [];

    /// <summary>Gets the data attributes by their names without <c>data-</c>: a lowercase letter and then lowercase letters, digits and <c>-</c>. <c>ref</c> is the attribute of the export.</summary>
    public IReadOnlyDictionary<string, string> Data { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>Tells whether a class can be set.</summary>
    internal static bool IsClass(string? name)
    {
        return name is not null && !name.StartsWith(OwnClassPrefix, StringComparison.OrdinalIgnoreCase) && IsAccepted(name, SvgCallbackValues.ValidateClass);
    }

    /// <summary>Tells whether a data attribute can be set.</summary>
    internal static bool IsDataName(string? name)
    {
        return name is not null && IsAccepted(name, SvgCallbackValues.ValidateDataName);
    }

    /// <summary>Checks the names.</summary>
    /// <param name="property">The option, for the exception.</param>
    internal void Validate(string property)
    {
        WebOptionsValidation.RequireNotNull(Ref, property);
        WebOptionsValidation.RequireNotNull(Classes, property);
        WebOptionsValidation.RequireNotNull(Data, property);
        foreach (string name in Classes)
        {
            if (!IsClass(name))
            {
                throw new ArgumentException("A class of a shape is not a name that can be set.", property);
            }
        }

        foreach ((string name, string value) in Data)
        {
            if (!IsDataName(name) || value is null)
            {
                throw new ArgumentException("A data attribute of a shape has a name that cannot be set, or no value.", property);
            }
        }
    }

    private static bool IsAccepted(string value, Action<string, string> validate)
    {
        try
        {
            validate(value, nameof(value));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
