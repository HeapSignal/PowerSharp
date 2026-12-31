// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// Maps the programmable tags of the presentation, of its pages and of their shapes (FR-PPT-255, FR-PPT-256): a string tag becomes a tag of the model, the
/// records in <c>___PPT9</c> to <c>___PPT12</c> are read by the readers of their extensions, and the binary tags of other programs are preserved.
/// </summary>
internal static class ProgTagMapper
{
    /// <summary>The tag with the extensions of PowerPoint 2002.</summary>
    internal const string Tag10 = "___PPT10";

    /// <summary>The tag with the extensions of PowerPoint 2003.</summary>
    internal const string Tag11 = "___PPT11";

    private const string Tag9 = "___PPT9";
    private const string Tag12 = "___PPT12";

    /// <summary>Maps the tags of the presentation.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal static void ApplyDocument(RecordReader reader, DocInfoList info, Presentation presentation, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (ProgrammableTag tag in info.Tags)
        {
            if (tag.Kind == ProgrammableTagKind.String)
            {
                _ = presentation.AppData.Tags.AddLoaded(tag.Name, tag.StringValue, reporter);
            }
            else if (IsForeign(tag.Name))
            {
                PreservedRecords.Add(presentation.Settings, reader, tag.Record);
            }
        }

        // Records of the extensions that have no place in the model.
        foreach (string name in (ReadOnlySpan<string>)[Tag10, Tag11])
        {
            foreach (RecordEntry record in ReadExtension(reader, info, name))
            {
                if (record.Header.Type is (ushort)RecordType.PhotoAlbumInfo10Atom
                    or (ushort)RecordType.DocToolbarStates10Atom
                    or (ushort)RecordType.SmartTagStore11Container)
                {
                    PreservedRecords.Add(presentation.Settings, reader, record);
                }
            }
        }
    }

    /// <summary>Maps the tags of a page.</summary>
    /// <param name="reader">The reader of the page.</param>
    /// <param name="container">The container of the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal static void ApplyPage(RecordReader reader, in RecordEntry container, SlideBase page, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.ProgTags && child.Header.IsContainer)
            {
                Apply(reader, child, page, () => page.AppData.Tags, reporter);
                foreach (RecordEntry record in TextExtensionMapper.ReadTags(reader, child))
                {
                    if (IsPageExtension((RecordType)record.Header.Type))
                    {
                        PreservedRecords.Add(page, reader, record);
                    }
                }
            }
        }
    }

    /// <summary>Gets whether a record of the extensions of a page has no place in the model and is kept with the page: when the page was made, and what it does with the changes of its master.</summary>
    /// <param name="type">The type of the record.</param>
    /// <returns><see langword="true"/> for a record that the writer puts back into the tag.</returns>
    internal static bool IsPageExtension(RecordType type)
    {
        return type is RecordType.SlideFlags10Atom or RecordType.SlideTime10Atom;
    }

    /// <summary>Maps the tags of a shape or a page.</summary>
    /// <param name="reader">The reader of the tags.</param>
    /// <param name="progTags">The <c>ProgTags</c> container.</param>
    /// <param name="node">What the tags belong to.</param>
    /// <param name="tags">Gives the tags of the node; they are made only when there is one.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal static void Apply(RecordReader reader, in RecordEntry progTags, ModelNode node, Func<TagMap> tags, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var list = new DocInfoList();
        DocInfoListReader.ReadProgTags(reader, progTags, list, reporter);
        foreach (ProgrammableTag tag in list.Tags)
        {
            if (tag.Kind == ProgrammableTagKind.String)
            {
                if (RoundTrip.AccessibilityTags.TryRead(node, tag.Name, tag.StringValue) || (node is SlideLayout && tag.Name == RoundTrip.LayoutOrderTag.Name))
                {
                    continue;
                }

                _ = tags().AddLoaded(tag.Name, tag.StringValue, reporter);
            }
            else if (IsForeign(tag.Name))
            {
                // The private tag is about the slide as it was read. Its reader has used it, and in a later save it could bring back what an edit took away.
                PreservedRecords.Add(node, reader, tag.Record);
            }
        }
    }

    /// <summary>Walks the records in an extension of the presentation.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The tags of the presentation.</param>
    /// <param name="name">The name of the tag.</param>
    /// <returns>The records.</returns>
    internal static IEnumerable<RecordEntry> ReadExtension(RecordReader reader, DocInfoList info, string name)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(info);
        var records = new List<RecordEntry>();
        if (info.FindTag(name)?.Data is { } data)
        {
            foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
            {
                records.Add(record);
            }
        }

        return records;
    }

    private static bool IsExtension(string name)
    {
        return name is Tag9 or Tag10 or Tag11 or Tag12;
    }

    /// <summary>Gets whether a tag is of another program: the library reads those of PowerPoint and its own, and keeps the others.</summary>
    /// <param name="name">The name of the tag.</param>
    /// <returns><see langword="true"/> for a tag that is kept.</returns>
    internal static bool IsForeign(string name)
    {
        return !IsExtension(name) && name != Writer.DowngradedOoxmlTagWriter.TagName;
    }
}
