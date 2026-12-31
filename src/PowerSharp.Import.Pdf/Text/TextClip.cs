// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>
/// The clip that the text of render modes 4 to 7 between <c>BT</c> and <c>ET</c> makes: the outlines of its glyphs as one path (ISO 32000-2 section 9.3.6,
/// spec 31 FR-IMP-223).
/// </summary>
internal sealed class TextClip
{
    // A page has millions of glyphs at most. From this many points on the text counts as one rectangle.
    private const int MaxPoints = 1_000_000;

    private readonly ImmutableArray<PdfPathVerb>.Builder _verbs = ImmutableArray.CreateBuilder<PdfPathVerb>();
    private readonly ImmutableArray<PdfPoint>.Builder _points = ImmutableArray.CreateBuilder<PdfPoint>();
    private PdfRectangle? _rest;

    /// <summary>Adds text.</summary>
    /// <param name="mark">The text.</param>
    /// <param name="count">The number of points in the text clips of the page.</param>
    /// <returns><see langword="false"/> when boxes stand for some glyphs.</returns>
    public bool Add(TextMark mark, ref int count)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (mark.Font is Type3Font)
        {
            // Render modes have no effect on them.
            return true;
        }

        bool isExact = true;
        bool isBlank = ReferenceEquals(mark.Font.Face, PdfFontFace.Blank);
        Span<PdfPoint> corners = stackalloc PdfPoint[4];
        foreach (TextGlyph glyph in mark.Glyphs)
        {
            if (!isBlank && glyph.GlyphId < mark.Font.Face.GlyphCount && count < MaxPoints)
            {
                if (GlyphPath.Create(mark.Font.Face.GetOutline(glyph.GlyphId), mark.GetGlyphMatrix(glyph)) is { } path)
                {
                    _verbs.AddRange(path.Verbs);
                    _points.AddRange(path.Points);
                    count += path.Points.Length;
                }

                continue;
            }

            if (string.IsNullOrWhiteSpace(glyph.Text))
            {
                continue;
            }

            isExact = false;
            mark.GetBox(glyph, corners);
            if (count < MaxPoints)
            {
                _verbs.AddRange(PdfPathVerb.Move, PdfPathVerb.Line, PdfPathVerb.Line, PdfPathVerb.Line, PdfPathVerb.Close);
                _points.AddRange(corners);
                count += corners.Length;
            }
            else
            {
                foreach (PdfPoint corner in corners)
                {
                    _rest = _rest is { } box
                        ? new PdfRectangle(Math.Min(box.X0, corner.X), Math.Min(box.Y0, corner.Y), Math.Max(box.X1, corner.X), Math.Max(box.Y1, corner.Y))
                        : new PdfRectangle(corner.X, corner.Y, corner.X, corner.Y);
                }
            }
        }

        return isExact;
    }

    /// <summary>Makes the path.</summary>
    /// <returns>The path in page space; <see langword="null"/> when the text has no ink, which clips nothing.</returns>
    public PdfPath? Build()
    {
        if (_rest is { } rest)
        {
            var box = PdfPath.FromRectangle(rest, PdfMatrix.Identity);
            _verbs.AddRange(box.Verbs);
            _points.AddRange(box.Points);
            _rest = null;
        }

        return _points.Count == 0 ? null : new PdfPath(_verbs.ToImmutable(), _points.ToImmutable());
    }
}
