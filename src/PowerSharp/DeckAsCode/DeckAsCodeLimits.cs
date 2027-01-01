// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;

namespace PowerSharp.DeckAsCode;

/// <summary>How much an import of a deck as code reads (spec 40 FR-ENH-406). The files are untrusted, so what is over a limit is refused before it is read.</summary>
public sealed record DeckAsCodeLimits
{
    /// <summary>Gets the limits that count when none are given.</summary>
    public static DeckAsCodeLimits Default { get; } = new();

    /// <summary>Gets the most files of a folder: 10,000.</summary>
    public int MaxFiles { get; init; } = 10_000;

    /// <summary>Gets the most bytes of one JSON file: 64 MiB. A single-file deck, which holds all pages, may have <see cref="MaxTotalBytes"/>.</summary>
    public long MaxJsonBytes { get; init; } = 64L << 20;

    /// <summary>Gets the most bytes of all files together: 1 GiB.</summary>
    public long MaxTotalBytes { get; init; } = 1L << 30;

    /// <summary>Gets the limits that <paramref name="limits"/> configures for deck as code (FR-ENH-406).</summary>
    /// <param name="limits">The enhancement limits.</param>
    /// <returns>The number of files and the bytes of one JSON file of <paramref name="limits"/>, with the default for all files together.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    public static DeckAsCodeLimits From(EnhancementLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new DeckAsCodeLimits { MaxFiles = limits.MaxDeckAsCodeFiles, MaxJsonBytes = limits.MaxDeckAsCodeFileBytes };
    }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxJsonBytes, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxTotalBytes, 1);
    }
}
