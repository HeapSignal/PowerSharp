// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// The values of a <c>PrintOptionsAtom</c> (<c>RT_PrintOptionsAtom</c> 0x1770, FR-PPT-051).
/// </summary>
/// <remarks>
/// Five bytes: what is printed, the color mode, then three Booleans of one byte for hidden slides, the scale to fit the paper and the frame around slides. The repository has no copy of [MS-PPT], so order and
/// values are measured: PowerPoint for macOS 16.118.1 saved decks with each value of <c>p:prnPr</c> as PPT. What is printed: 0 slides, 2, 3 and 4 handouts of 2, 3 and 6 slides, 5 notes pages, 6 the outline,
/// 7, 8 and 9 handouts of 4, 9 and 1 slides; no setting of a PPTX file gives 1, which counts as slides. The color mode: 0 black and white, 1 grayscale, 2 color.
/// </remarks>
/// <param name="printWhatCode">What is printed.</param>
/// <param name="colorModeCode">The color mode.</param>
/// <param name="printHidden">Whether hidden slides are printed.</param>
/// <param name="scaleToFit">Whether the page is scaled to fit the paper.</param>
/// <param name="frameSlides">Whether slides have a frame.</param>
internal sealed class PrintOptionsInfo(byte printWhatCode, byte colorModeCode, bool printHidden, bool scaleToFit, bool frameSlides)
{
    public byte PrintWhatCode { get; } = printWhatCode;

    public byte ColorModeCode { get; } = colorModeCode;

    public bool PrintHidden { get; } = printHidden;

    public bool ScaleToFit { get; } = scaleToFit;

    public bool FrameSlides { get; } = frameSlides;

    /// <summary>The <c>recType</c> of the atom.</summary>
    internal const ushort RecordTypeValue = 0x1770;

    /// <summary>The length of the atom in bytes.</summary>
    internal const int Length = 5;

    /// <summary>Gets the color mode; an unknown value is color.</summary>
    internal PrintColorMode ColorMode => ColorModeCode switch
    {
        0 => PrintColorMode.BlackAndWhite,
        1 => PrintColorMode.Grayscale,
        _ => PrintColorMode.Color,
    };

    /// <summary>Gets what is printed; an unknown value is slides.</summary>
    internal PrintWhat What => PrintWhatCode switch
    {
        2 => PowerSharp.PrintWhat.Handouts2,
        3 => PowerSharp.PrintWhat.Handouts3,
        4 => PowerSharp.PrintWhat.Handouts6,
        5 => PowerSharp.PrintWhat.Notes,
        6 => PowerSharp.PrintWhat.Outline,
        7 => PowerSharp.PrintWhat.Handouts4,
        8 => PowerSharp.PrintWhat.Handouts9,
        9 => PowerSharp.PrintWhat.Handouts1,
        _ => PowerSharp.PrintWhat.Slides,
    };

    /// <summary>Makes the options of print settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The options with the values that are in effect.</returns>
    internal static PrintOptionsInfo From(PrintSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        byte what = settings.EffectiveWhat switch
        {
            PowerSharp.PrintWhat.Handouts2 => 2,
            PowerSharp.PrintWhat.Handouts3 => 3,
            PowerSharp.PrintWhat.Handouts6 => 4,
            PowerSharp.PrintWhat.Notes => 5,
            PowerSharp.PrintWhat.Outline => 6,
            PowerSharp.PrintWhat.Handouts4 => 7,
            PowerSharp.PrintWhat.Handouts9 => 8,
            PowerSharp.PrintWhat.Handouts1 => 9,
            _ => 0,
        };
        byte color = settings.EffectiveColorMode switch
        {
            PrintColorMode.BlackAndWhite => 0,
            PrintColorMode.Grayscale => 1,
            _ => 2,
        };
        return new PrintOptionsInfo(what, color, settings.EffectivePrintHiddenSlides, settings.EffectiveScaleToFitPaper, settings.EffectiveFrameSlides);
    }

    /// <summary>Reads the body of the atom.</summary>
    /// <param name="body">The body; what a short one does not have is the default.</param>
    /// <returns>The options.</returns>
    internal static PrintOptionsInfo Read(ReadOnlySequence<byte> body)
    {
        Span<byte> data = [0, 2, 0, 0, 0];
        int length = (int)Math.Min(body.Length, Length);
        body.Slice(0, length).CopyTo(data);
        return new PrintOptionsInfo(data[0], data[1], data[2] != 0, data[3] != 0, data[4] != 0);
    }

    /// <summary>Gives the body of the atom.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] ToBytes()
    {
        return [PrintWhatCode, ColorModeCode, PrintHidden ? (byte)1 : (byte)0, ScaleToFit ? (byte)1 : (byte)0, FrameSlides ? (byte)1 : (byte)0];
    }

    /// <summary>Applies the options to the print settings, declaring only values that differ from the schema defaults.</summary>
    /// <param name="settings">The print settings of the presentation.</param>
    internal void Apply(PrintSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (What != PowerSharp.PrintWhat.Slides)
        {
            settings.What = What;
        }

        if (ColorMode != PrintColorMode.Color)
        {
            settings.ColorMode = ColorMode;
        }

        if (PrintHidden)
        {
            settings.PrintHiddenSlides = true;
        }

        if (ScaleToFit)
        {
            settings.ScaleToFitPaper = true;
        }

        if (FrameSlides)
        {
            settings.FrameSlides = true;
        }
    }
}

/// <summary>A record of the document container that the model does not map, kept with its header so the writer re-emits it unchanged (FR-PPT-050).</summary>
/// <param name="name">The record type name of [MS-PPT], for example <c>RT_DocRoutingSlipAtom</c>.</param>
/// <param name="recordType">The <c>recType</c>.</param>
/// <param name="offset">The offset of the record in the stream it was read from.</param>
/// <param name="bytes">The 8-byte header and the body; a stated length that overran its parent is clamped to the bytes that exist.</param>
internal sealed class PreservedDocumentRecord(string name, ushort recordType, long offset, byte[] bytes)
{
    public string Name { get; } = name;

    public ushort RecordType { get; } = recordType;

    public long Offset { get; } = offset;

    public byte[] Bytes { get; } = bytes;
}

/// <summary>What <see cref="DocumentContainerReader"/> found in the document container.</summary>
internal sealed class DocumentContainerInfo
{
    /// <summary>The name of the preserved payload that holds <c>serverZoom</c>.</summary>
    internal const string ServerZoomRecordName = "DocumentAtom.serverZoom";

    private readonly List<PreservedDocumentRecord> _preserved;

    internal DocumentContainerInfo(
        DocumentAtomInfo? atom,
        PrintOptionsInfo? printOptions,
        List<PreservedDocumentRecord> preserved,
        FontTable? fonts = null,
        ExternalObjectIndex? externalObjects = null,
        SoundCollection? sounds = null,
        DocInfoList? docInfo = null)
    {
        Atom = atom;
        PrintOptions = printOptions;
        _preserved = preserved;
        Fonts = fonts ?? new FontTable();
        ExternalObjects = externalObjects ?? ExternalObjectIndex.Empty;
        Sounds = sounds ?? SoundCollection.Empty;
        DocInfo = docInfo ?? new DocInfoList();
    }

    /// <summary>Gets the <c>DocumentAtom</c>, or <see langword="null"/> when the container has none that could be read.</summary>
    internal DocumentAtomInfo? Atom { get; }

    /// <summary>Gets the <c>PrintOptionsAtom</c>, or <see langword="null"/> when the container has none.</summary>
    internal PrintOptionsInfo? PrintOptions { get; }

    /// <summary>Gets the font table of the <c>FontCollectionContainer</c> and <c>FontCollection10Container</c> (FR-PPT-042, FR-PPT-043); empty when the container has none.</summary>
    internal FontTable Fonts { get; }

    /// <summary>Gets the external objects by <c>exObjId</c> (FR-PPT-047); empty when the container has no <c>ExObjListContainer</c>.</summary>
    internal ExternalObjectIndex ExternalObjects { get; }

    /// <summary>Gets the sounds by sound identifier (FR-PPT-230); empty when the container has no <c>SoundCollectionContainer</c>.</summary>
    internal SoundCollection Sounds { get; }

    /// <summary>Gets the VBA information, the view records and the programmable tags of the document (FR-PPT-049).</summary>
    internal DocInfoList DocInfo { get; }

    /// <summary>
    /// Gets the records that the model has no equivalent for, in file order: the summary container, the routing slip, the HTML publish,
    /// broadcast and envelope records, and records no mapper knows (FR-PPT-050, FR-PPT-012).
    /// </summary>
    internal IReadOnlyList<PreservedDocumentRecord> PreservedRecords => _preserved;

    /// <summary>
    /// Applies the document atom, the print options and the preserved records to the presentation. The preserved records are added to the
    /// preserved content of <see cref="Presentation.Settings"/> at part level, which is the node of the presentation that holds the
    /// document-level data; <c>serverZoom</c> is added as a record of <see cref="ServerZoomRecordName"/> with its 8 bytes.
    /// </summary>
    /// <param name="presentation">The presentation being loaded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal void ApplyTo(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        PresentationSettings settings = presentation.Settings;
        if (Atom is { } atom)
        {
            DocumentAtomMapper.Apply(atom, presentation);
            settings.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, ServerZoomRecordName, atom.GetServerZoomBytes()));
        }

        PrintOptions?.Apply(presentation.Print);
        foreach (PreservedDocumentRecord record in _preserved)
        {
            settings.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, record.Name, record.Bytes));
        }
    }
}

/// <summary>
/// Reads the children of the <c>DocumentContainer</c> that describe the presentation as a whole: the <c>DocumentAtom</c>, the
/// <c>PrintOptionsAtom</c> and the records that are preserved (FR-PPT-040, FR-PPT-050, FR-PPT-051).
/// </summary>
/// <remarks>
/// <para>
/// The environment's font collections (<see cref="FontTable"/>), the external object list (<see cref="ExternalObjectIndex"/>), the sound
/// collection (<see cref="SoundCollection"/>) and the document information list with the programmable tags (<see cref="DocInfoList"/>) are
/// read here without reading any payload; a second container of the same kind is ignored and reported as PS2206. The master, slide and notes
/// lists need the persist object store and are read by <see cref="SlideListReader"/>. The other children (drawing group, headers and footers,
/// slide show information) belong to the readers of their own tasks, which walk the same container; this reader ignores them unless a
/// <see cref="RecordClassifier"/> is given, in which case a child that is unknown or misplaced (PS2205) is preserved too.
/// </para>
/// <para>
/// Preserved are the <c>SummaryContainer</c> (bookmarks, 0x0402) and <c>DocRoutingSlipAtom</c> (0x0406) wherever they lie in the container, and
/// <c>HtmlPublishInfo9</c> (0x177D), <c>BroadcastDocInfo9</c> (0x177E), <c>EnvelopeFlags9Atom</c> (0x1784) and <c>EnvelopeData9Atom</c> (0x1785)
/// whether they are children of the container or lie in the data of a <c>ProgBinaryTag</c> of its <c>ProgTags</c> (where [MS-PPT] puts them,
/// in <c>PP9DocBinaryTagExtension</c>). The reader of programmable tags (FR-PPT-255) must leave these four types to this reader. A second
/// <c>DocumentAtom</c> or <c>PrintOptionsAtom</c> is ignored and reported as PS2206.
/// </para>
/// </remarks>
internal static class DocumentContainerReader
{
    private const int MaxPreservedDepth = 4;

    /// <summary>Resolves the document container of the newest user edit and reads it.</summary>
    /// <param name="store">The persist object store of the file.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="info">The result, or <see langword="null"/> when the document container could not be resolved (PS2203 was reported).</param>
    /// <param name="classifier">The classifier of the load, or <see langword="null"/> to keep no unknown record.</param>
    /// <returns><see langword="true"/> when the document container was found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static bool TryRead(PersistObjectStore store, DiagnosticsReporter reporter, out DocumentContainerInfo? info, RecordClassifier? classifier = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reporter);
        info = null;
        if (store.TryGet(store.Directory.DocumentPersistId, PersistObjectRecordKind.Document, out PersistObject document) != PersistLookupStatus.Found)
        {
            return false;
        }

        info = Read(document, reporter, classifier);
        return true;
    }

    /// <summary>Reads the children of a document container.</summary>
    /// <param name="document">The persist object of kind <see cref="PersistObjectRecordKind.Document"/>.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="classifier">The classifier of the load, or <see langword="null"/> to keep no unknown record.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The container exceeds a record limit.</exception>
    internal static DocumentContainerInfo Read(in PersistObject document, DiagnosticsReporter reporter, RecordClassifier? classifier = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        RecordReader reader = document.Reader;
        DocumentAtomInfo? atom = null;
        PrintOptionsInfo? print = null;
        var preserved = new List<PreservedDocumentRecord>();
        var fonts = new FontTable();
        var docInfo = new DocInfoList();
        ExternalObjectIndex? externalObjects = null;
        SoundCollection? sounds = null;
        bool hasEnvironment = false;
        bool hasDocInfoList = false;
        foreach (RecordEntry child in reader.Children(document.Record))
        {
            switch (child.Header.Type)
            {
                case (ushort)RecordType.Environment when child.Header.IsContainer:
                    if (hasEnvironment)
                    {
                        ReportDuplicate(reporter, child.Offset, "Environment");
                    }
                    else
                    {
                        hasEnvironment = true;
                        fonts.AddCollections(reader, child, reporter);
                    }

                    break;
                case (ushort)RecordType.FontCollection:
                case (ushort)RecordType.FontCollection10:
                    fonts.AddCollection(reader, child, reporter);
                    break;
                case (ushort)RecordType.ExternalObjectList when child.Header.IsContainer:
                    if (externalObjects is not null)
                    {
                        ReportDuplicate(reporter, child.Offset, "ExObjListContainer");
                    }
                    else
                    {
                        externalObjects = ExternalObjectReader.Read(reader, child, reporter);
                    }

                    break;
                case (ushort)RecordType.SoundCollection when child.Header.IsContainer:
                    if (sounds is not null)
                    {
                        ReportDuplicate(reporter, child.Offset, "SoundCollectionContainer");
                    }
                    else
                    {
                        sounds = SoundCollectionReader.Read(reader, child, reporter);
                    }

                    break;
                case (ushort)RecordType.List when child.Header.IsContainer:
                    if (hasDocInfoList)
                    {
                        ReportDuplicate(reporter, child.Offset, "DocInfoListContainer");
                    }
                    else
                    {
                        hasDocInfoList = true;
                        DocInfoListReader.ReadList(reader, child, docInfo, reporter);
                    }

                    break;
                case DocumentAtomMapper.RecordTypeValue:
                    if (atom is not null)
                    {
                        ReportDuplicate(reporter, child.Offset, "DocumentAtom");
                    }
                    else if (DocumentAtomMapper.TryRead(reader, child, reporter, out DocumentAtomInfo? read))
                    {
                        atom = read;
                    }

                    break;
                case PrintOptionsInfo.RecordTypeValue:
                    if (print is not null)
                    {
                        ReportDuplicate(reporter, child.Offset, "PrintOptionsAtom");
                    }
                    else if (reader.TryGetBody(child, 1, out ReadOnlySequence<byte> body))
                    {
                        print = PrintOptionsInfo.Read(body);
                    }

                    break;
                case (ushort)RecordType.Summary:
                case (ushort)RecordType.DocRoutingSlipAtom:
                case (ushort)RecordType.HtmlPublishInfo9:
                case (ushort)RecordType.BroadcastDocInfo9:
                case (ushort)RecordType.EnvelopeFlags9Atom:
                case (ushort)RecordType.EnvelopeData9Atom:
                    preserved.Add(Preserve(reader, child));
                    break;
                case (ushort)RecordType.ProgTags:
                    CollectFromProgTags(reader, child, preserved);
                    if (child.Header.IsContainer)
                    {
                        DocInfoListReader.ReadProgTags(reader, child, docInfo, reporter);
                    }

                    break;
                default:
                    if (classifier is not null && classifier.Classify(child, (ushort)RecordType.Document) != RecordPlacement.Known)
                    {
                        preserved.Add(Preserve(reader, child));
                    }

                    break;
            }
        }

        // The fonts of the PP10 formatting are in the extension of the document, behind the main collection in the table.
        if (docInfo.FindTag(FontTable.Collection10TagName)?.Data is { } extension)
        {
            foreach (RecordEntry record in reader.Walk(extension.BodyOffset, extension.EndOffset))
            {
                fonts.AddCollection(reader, record, reporter);
            }
        }

        return new DocumentContainerInfo(atom, print, preserved, fonts, externalObjects, sounds, docInfo);
    }

    // ProgTags -> ProgBinaryTag -> BinaryTagDataBlob holds a sequence of records; the HTML publish, broadcast and envelope records are among them.
    private static void CollectFromProgTags(RecordReader reader, in RecordEntry progTags, List<PreservedDocumentRecord> preserved)
    {
        foreach (RecordEntry tag in reader.Children(progTags))
        {
            if (tag.Header.Type != (ushort)RecordType.ProgBinaryTag || !tag.Header.IsContainer)
            {
                continue;
            }

            foreach (RecordEntry blob in reader.Children(tag))
            {
                if (blob.Header.Type != (ushort)RecordType.BinaryTagDataBlob)
                {
                    continue;
                }

                CollectFromRecords(reader.Walk(blob.BodyOffset, blob.EndOffset), reader, preserved, 0);
            }
        }
    }

    private static void CollectFromRecords(RecordReader.RecordWalk walk, RecordReader reader, List<PreservedDocumentRecord> preserved, int depth)
    {
        foreach (RecordEntry record in walk)
        {
            switch (record.Header.Type)
            {
                case (ushort)RecordType.HtmlPublishInfo9:
                case (ushort)RecordType.BroadcastDocInfo9:
                case (ushort)RecordType.EnvelopeFlags9Atom:
                case (ushort)RecordType.EnvelopeData9Atom:
                    preserved.Add(Preserve(reader, record));
                    break;
                default:
                    if (record.Header.IsContainer && depth < MaxPreservedDepth)
                    {
                        CollectFromRecords(reader.Children(record), reader, preserved, depth + 1);
                    }

                    break;
            }
        }
    }

    // The bytes of a record, the header included. A length that overran the parent is clamped to the bytes that exist.
    private static PreservedDocumentRecord Preserve(RecordReader reader, in RecordEntry record)
    {
        byte[] bytes = new byte[RecordHeader.Size + (int)record.BodyLength];
        reader.Tail(record.Offset).Slice(0, bytes.Length).CopyTo(bytes);
        if (record.IsClamped)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)record.BodyLength);
        }

        string name = RecordTypeTable.TryGet(record.Header.Type, out RecordTypeInfo info)
            ? info.GetName()
            : "RT_Unknown_" + record.Header.Type.ToString("X4", CultureInfo.InvariantCulture);
        return new PreservedDocumentRecord(name, record.Header.Type, record.Offset, bytes);
    }

    private static void ReportDuplicate(DiagnosticsReporter reporter, long offset, string name)
    {
        if (!reporter.IsEnabled(DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate))
        {
            return;
        }

        reporter.Report(
            DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate,
            new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
            default,
            string.Create(CultureInfo.InvariantCulture, $"duplicate {name}@{offset}"));
    }
}
