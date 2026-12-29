// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Raster.Backends;

/// <summary>What an engine says of one page: whether the managed rasterizer had to draw it, and the code that says why (FR-RAS-403, T26.18.01).</summary>
internal sealed class RasterDrawReport
{
    /// <summary>Gets a value indicating whether the managed rasterizer drew the page for the engine.</summary>
    internal bool IsManaged { get; private set; }

    /// <summary>Gets the code of the diagnostic about it, or <see langword="null"/> when there is none.</summary>
    internal DiagnosticCode? Fallback { get; private set; }

    /// <summary>Says that the managed rasterizer drew the page.</summary>
    /// <param name="fallback">The code of the diagnostic about it, or <see langword="null"/>.</param>
    internal void UseManaged(DiagnosticCode? fallback)
    {
        IsManaged = true;
        Fallback = fallback;
    }
}

/// <summary>A factory that says what the load of its library found (T26.18.02).</summary>
internal interface IRasterBackendLoadReport
{
    /// <summary>Gets the diagnostics of the load, empty when the library is usable, or when nobody asked for it.</summary>
    ImmutableArray<Diagnostic> LoadDiagnostics { get; }
}

/// <summary>
/// Which backends drew the pages of one call and what the native one reported meanwhile, for the results of tools (FR-RAS-403, FR-NAT-260, FR-NAT-261).
/// Pages can be drawn on several threads.
/// </summary>
internal sealed class RasterBackendUsage
{
    // The codes of the native core, PS2601 to PS2605, are registered for its assembly.
    private static readonly DiagnosticCode s_first = DiagnosticCode.Parse("PS2601", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_last = DiagnosticCode.Parse("PS2605", CultureInfo.InvariantCulture);

    private readonly Lock _gate = new();
    private readonly List<Diagnostic> _diagnostics = [];
    private int _native;
    private int _managed;
    private DiagnosticCode? _fallback;

    /// <summary>Gets the number of pages that the native core drew.</summary>
    internal int NativePages => Volatile.Read(ref _native);

    /// <summary>Gets the number of pages that the managed rasterizer drew.</summary>
    internal int ManagedPages => Volatile.Read(ref _managed);

    /// <summary>Gets the diagnostics PS2601 to PS2605, the first of each code. The RID is that of the process, so it needs no comparison.</summary>
    internal ImmutableArray<Diagnostic> Diagnostics
    {
        get
        {
            lock (_gate)
            {
                return [.. _diagnostics];
            }
        }
    }

    /// <summary>Gets the backend of the pages together: the native one only when it drew all of them, and else the managed one with the first code that says why.</summary>
    internal BackendUse Use
    {
        get
        {
            lock (_gate)
            {
                return _native > 0 && _managed == 0 ? new BackendUse(RasterBackendKind.Native) : new BackendUse(RasterBackendKind.Managed, _fallback);
            }
        }
    }

    /// <summary>Tells whether a code is one of PS2601 to PS2605.</summary>
    internal static bool IsOfNativeCore(DiagnosticCode code)
    {
        return code.CompareTo(s_first) >= 0 && code.CompareTo(s_last) <= 0;
    }

    /// <summary>Counts a page.</summary>
    internal void Add(BackendUse use)
    {
        lock (_gate)
        {
            if (use.Kind == RasterBackendKind.Native)
            {
                _native++;
            }
            else
            {
                _managed++;
                _fallback ??= use.Fallback;
            }
        }
    }

    /// <summary>Keeps a diagnostic of the native core that is the first with its code; others are not kept.</summary>
    internal void Keep(Diagnostic diagnostic)
    {
        if (!IsOfNativeCore(diagnostic.Code))
        {
            return;
        }

        lock (_gate)
        {
            if (!_diagnostics.Exists(known => known.Code == diagnostic.Code))
            {
                _diagnostics.Add(diagnostic);
            }
        }
    }

    /// <summary>Gets a sink that passes everything on and keeps what <see cref="Keep"/> takes.</summary>
    /// <param name="next">The sink of the caller, or <see langword="null"/>.</param>
    internal IDiagnosticsSink Listen(IDiagnosticsSink? next)
    {
        return new Listener(this, next);
    }

    private sealed class Listener(RasterBackendUsage usage, IDiagnosticsSink? next) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            usage.Keep(diagnostic);
            return next?.Report(diagnostic) ?? DiagnosticAction.Continue;
        }

        public bool IsEnabled(DiagnosticSeverity severity)
        {
            // The native core reports with the severity Info too.
            return severity >= DiagnosticSeverity.Info || (next?.IsEnabled(severity) ?? false);
        }
    }
}

/// <summary>What drew a page.</summary>
/// <param name="Kind">The backend.</param>
/// <param name="Fallback">The code of the diagnostic that says why it is not the native one, or <see langword="null"/>.</param>
internal readonly record struct BackendUse(RasterBackendKind Kind, DiagnosticCode? Fallback = null)
{
    /// <summary>Gets a number for a cache. Every fallback code is one of PS2601 to PS2605.</summary>
    internal int Pack()
    {
        return Fallback is { } code ? ((int)Kind << 16) | ((code.Block * 100) + code.Number) : (int)Kind << 16;
    }

    /// <summary>Reads a number of <see cref="Pack"/>.</summary>
    internal static BackendUse Unpack(int value)
    {
        int number = value & 0x3FFF;
        return new BackendUse(
            value >> 16 == (int)RasterBackendKind.Native ? RasterBackendKind.Native : RasterBackendKind.Managed,
            number > 0 && DiagnosticCode.TryParse("PS" + number.ToString("0000", CultureInfo.InvariantCulture), out DiagnosticCode code) ? code : null);
    }
}
