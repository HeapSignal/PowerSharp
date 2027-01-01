// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Vba;

/// <summary>
/// Options of reading a VBA project (spec 33 section 3.2, IR-VBA-003). They are composed into
/// <see cref="LoadOptions.Vba"/> and are accepted by <c>MacroProject.FromBinary</c>.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. Reading never compiles or runs VBA (FR-VBA-182).
/// Every value of <see cref="AnalyzeOnLoad"/> is valid, so the record has nothing to validate; <see cref="LoadOptions.Validate"/>
/// only checks that the composed value is not <see langword="null"/>. The record holds the scan itself, and only when it is asked for: a program that never turns it on is
/// published without the parser of macros and the scanner (NFR-PLT-004).
/// </remarks>
public sealed record VbaReadOptions
{
    private readonly Action<VbaProjectReader>? _scan;

    /// <summary>Initializes the options.</summary>
    /// <param name="AnalyzeOnLoad">The value of <see cref="AnalyzeOnLoad"/>.</param>
    [SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "The name of the parameter is part of the public API, as in every positional record.")]
    public VbaReadOptions(bool AnalyzeOnLoad = false)
    {
        this.AnalyzeOnLoad = AnalyzeOnLoad;
    }

    // Without a mention of the scan, which the constructor above has.
    private VbaReadOptions(Action<VbaProjectReader>? scan)
    {
        _scan = scan;
    }

    /// <summary>Gets the default read options: no analysis on load.</summary>
    public static VbaReadOptions Default { get; } = new(scan: null);

    /// <summary>
    /// Gets a value indicating whether the static macro risk scan runs as soon as the project is loaded instead of on the first call of
    /// <c>MacroProject.Analyze</c>. The default is <see langword="false"/>: loading a presentation does not parse or scan
    /// the project (NFR-VBA-003).
    /// </summary>
    public bool AnalyzeOnLoad
    {
        get => _scan is not null;
        init => _scan = value ? VbaProjectReader.Scan : null;
    }

    /// <summary>Gets the value of the options.</summary>
    /// <param name="AnalyzeOnLoad">The value of <see cref="AnalyzeOnLoad"/>.</param>
    [SuppressMessage("Style", "IDE1006:Naming Styles", Justification = "The name of the parameter is part of the public API, as in every positional record.")]
    public void Deconstruct(out bool AnalyzeOnLoad)
    {
        AnalyzeOnLoad = this.AnalyzeOnLoad;
    }

    /// <summary>Runs the scan of a project that was just loaded, when it is asked for.</summary>
    /// <param name="reader">The reader of the project.</param>
    internal void ScanLoaded(VbaProjectReader reader)
    {
        _scan?.Invoke(reader);
    }
}
