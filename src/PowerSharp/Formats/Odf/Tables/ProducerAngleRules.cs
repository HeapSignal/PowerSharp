// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>
/// Says what an angle without a unit means in <c>draw:gradient</c>, <c>draw:opacity</c> and <c>draw:hatch</c> (FR-ODP-171, SR-ODP-003). The table says what
/// LibreOffice 26.8 makes of the files of each producer and edition (tests/PowerSharp.Conformance/Odf/Pairs/angles-*.fodp).
/// </summary>
/// <remarks>
/// The rotation of a hatch is in tenths of a degree in every file: LibreOffice writes <c>draw:rotation="450"</c> for lines at 45 degrees. The angle of a gradient is in
/// tenths before ODF 1.2, or when the document names no edition. In ODF 1.2 it is in tenths in the files of OpenOffice.org and its relatives and of LibreOffice before 7.0, and in degrees
/// in all others. Since ODF 1.3 it is in degrees.
/// </remarks>
internal static class ProducerAngleRules
{
    private const int FirstLibreOfficeWithUnits = 7;

    /// <summary>Tells whether the angle of a gradient without a unit is in tenths of a degree.</summary>
    /// <param name="generator">The producer.</param>
    /// <param name="version">The edition of ODF of the document, or <see langword="null"/> when it is not known, which counts as 1.2.</param>
    /// <returns><see langword="true"/> for tenths, <see langword="false"/> for degrees.</returns>
    public static bool WritesTenths(OdfGenerator generator, OdfDocumentVersion? version)
    {
        if (version is { } edition && !edition.IsAtLeast(1, 2))
        {
            return true;
        }

        return version?.IsAtLeast(1, 3) != true
            && (generator.Producer == OdfProducer.OpenOffice
                || (generator.Producer == OdfProducer.LibreOffice && (generator.Version is null || generator.Version.Major < FirstLibreOfficeWithUnits)));
    }

    /// <summary>Reads the angle of a gradient by the options of the document and its producer, reporting PS2308 and PS2337.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when it is absent.</param>
    /// <param name="document">The document.</param>
    /// <param name="attribute">The qualified attribute name.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <returns>The angle from 0 to less than 360 degrees; zero when the attribute is absent or invalid.</returns>
    public static Angle ReadGradient(string? text, OdfReadContext document, string attribute, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Read(text, document, WritesTenths(document.Generator, document.Version), attribute, location);
    }

    /// <summary>Reads the rotation of a hatch by the options of the document, reporting PS2308 and PS2337.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when it is absent.</param>
    /// <param name="document">The document.</param>
    /// <param name="attribute">The qualified attribute name.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <returns>The angle from 0 to less than 360 degrees; zero when the attribute is absent or invalid.</returns>
    public static Angle ReadHatch(string? text, OdfReadContext document, string attribute, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Read(text, document, producerWritesTenths: true, attribute, location);
    }

    private static Angle Read(string? text, OdfReadContext document, bool producerWritesTenths, string attribute, DiagnosticLocation? location)
    {
        return OdfAngle.TryRead(text, document.Options.UnitlessGradientAngles, producerWritesTenths, document.Scope, attribute, location, out Angle angle)
            ? angle.Normalize()
            : Angle.Zero;
    }
}
