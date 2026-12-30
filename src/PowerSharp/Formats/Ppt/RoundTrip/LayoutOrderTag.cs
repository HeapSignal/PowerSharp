// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>
/// The string tag of a content master that says behind which placeholders of its layout the other shapes stand (FR-PPT-068). The title and the body of the main master, which the content
/// master repeats, say that too, unless the layout has more placeholders than the master repeats.
/// </summary>
internal static class LayoutOrderTag
{
    /// <summary>The name of the tag. Its value has one number for each shape that the content master draws, in their order: how many placeholders of the XML it covers.</summary>
    internal const string Name = "___PowerSharp_LayoutOrder";

    /// <summary>Gives the value of the tag.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="master">Its master.</param>
    /// <returns>The value, or <see langword="null"/> when the repeated placeholders are enough.</returns>
    internal static string? Create(SlideLayout layout, SlideBase master)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(master);
        int repeated = master.Shapes.Shapes.Count(PlaceholderDrawing.IsRepeatedInContentMaster);
        int all = 0;
        var covered = new List<int>();
        foreach (Shape shape in layout.Shapes.Shapes)
        {
            if (PlaceholderDrawing.IsDrawnInContentMaster(shape))
            {
                covered.Add(all);
            }
            else
            {
                all++;
            }
        }

        return covered.Exists(count => count < all && count >= repeated) ? string.Join(' ', covered.Select(static count => count.ToString(CultureInfo.InvariantCulture))) : null;
    }

    /// <summary>Reads the tag of a content master.</summary>
    /// <param name="reader">The reader of the page.</param>
    /// <param name="container">The container of the page.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <returns>The numbers, or <see langword="null"/> without a tag that has nothing but numbers.</returns>
    internal static int[]? Read(RecordReader reader, in RecordEntry container, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type != (ushort)RecordType.ProgTags || !child.Header.IsContainer)
            {
                continue;
            }

            var list = new DocInfoList();
            DocInfoListReader.ReadProgTags(reader, child, list, reporter);
            foreach (ProgrammableTag tag in list.Tags)
            {
                if (tag.Kind == ProgrammableTagKind.String && tag.Name == Name)
                {
                    return Parse(tag.StringValue ?? string.Empty);
                }
            }
        }

        return null;
    }

    private static int[]? Parse(string value)
    {
        string[] parts = value.Split(' ');
        int[] numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]) || numbers[i] > short.MaxValue)
            {
                return null;
            }
        }

        return numbers;
    }
}
