// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Keeps the colors after the first of an element that holds one (PS0406) with a recorder. The color reader hands over such a color when it is on what follows it, which can be the next color, and the
/// recorder takes the place of what it keeps from the reader. So it gets them when the reader is on the end tag of the element: behind the first color, where they are written again.
/// </summary>
internal sealed class ExtraColorSink : IMcePreservationSink
{
    // Nearly no color has any.
    private List<(string Xml, int Index)>? _elements;

    private ExtraColorSink()
    {
    }

    /// <summary>Reads the color of the element that the reader is on, as <see cref="DrawingColorReader.ReadChoice"/> does.</summary>
    /// <param name="reader">The reader; it is on the end tag of the element afterwards.</param>
    /// <param name="values">The reader of the attribute values.</param>
    /// <param name="recorder">Keeps the other colors.</param>
    /// <returns>The first color, or <see langword="null"/> when there is none.</returns>
    public static ColorSpec? ReadChoice(PptxPartReader reader, PptxValueReader values, PreservedXmlRecorder recorder)
    {
        // A part has many colors, which are read one after another with one sink.
        ExtraColorSink extras = recorder.FreeColorSink ?? new ExtraColorSink();
        recorder.FreeColorSink = null;
        ColorSpec? color = DrawingColorReader.ReadChoice(reader, values, extras);
        if (extras._elements is { } elements)
        {
            extras._elements = null;
            foreach ((string xml, int index) in elements)
            {
                recorder.OnIgnoredElement(xml, index);
            }
        }

        recorder.FreeColorSink = extras;
        return color;
    }

    /// <inheritdoc/>
    public void OnIgnoredElement(string rawXml, int childIndex)
    {
        (_elements ??= []).Add((rawXml, childIndex));
    }

    /// <inheritdoc/>
    public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
    {
        // The color reader hands over elements only.
    }

    /// <inheritdoc/>
    public void OnAlternateContent(AlternateContentRecord record, int childIndex)
    {
    }

    /// <inheritdoc/>
    public void OnProcessContentWrapper(string rawStartTag, int childIndex)
    {
    }
}
