// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The property updaters that <c>Presentation.UpdateProperties</c> routes to (spec 07 FR-DOM-307): the property-update counterpart of
/// <see cref="InspectorTable"/>.
/// </summary>
/// <remarks>
/// <para>
/// The built-in table, <see cref="BuiltIn"/>, names every implementation of the core assembly directly; nothing is discovered by reflection, so it
/// is NativeAOT and trimming safe. A format that no entry lists, such as <see cref="DocumentFormat.Ppt95"/>, has no
/// updater: <c>UpdateProperties</c> throws <see cref="UnsupportedFormatException"/> for it.
/// </para>
/// <para>
/// Tests build their own table with the constructor and pass it to the internal overload of <c>Presentation.UpdateProperties</c>; there is no
/// mutable static state.
/// </para>
/// </remarks>
internal sealed class PropertyUpdaterTable
{
    private static readonly IPropertyUpdater[] s_builtInUpdaters =
    [
        Pptx.PptxPropertyUpdater.Instance,
        Ppt.PptPropertyUpdater.Instance,
        Odf.OdfPropertyUpdater.Instance,
    ];

    private readonly IPropertyUpdater[] _updaters;

    /// <summary>Initializes a table; the first updater that lists a format serves it.</summary>
    /// <param name="updaters">The updaters, in lookup order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="updaters"/> or an updater is <see langword="null"/>.</exception>
    internal PropertyUpdaterTable(IReadOnlyList<IPropertyUpdater> updaters)
    {
        ArgumentNullException.ThrowIfNull(updaters);
        _updaters = [.. updaters];
        foreach (IPropertyUpdater updater in _updaters)
        {
            ArgumentNullException.ThrowIfNull(updater, nameof(updaters));
        }
    }

    /// <summary>Gets the table of the updaters built into the core assembly.</summary>
    internal static PropertyUpdaterTable BuiltIn { get; } = new(s_builtInUpdaters);

    /// <summary>Gets the updaters, in lookup order.</summary>
    internal IReadOnlyList<IPropertyUpdater> Updaters => _updaters;

    /// <summary>Returns the updater of <paramref name="format"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The first updater that lists the format, or <see langword="null"/> when none does.</returns>
    internal IPropertyUpdater? Find(DocumentFormat format)
    {
        if (format == DocumentFormat.Unknown)
        {
            return null;
        }

        foreach (IPropertyUpdater updater in _updaters)
        {
            IReadOnlyList<DocumentFormat> formats = updater.Formats;
            for (int i = 0; i < formats.Count; i++)
            {
                if (formats[i] == format)
                {
                    return updater;
                }
            }
        }

        return null;
    }
}
