// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>Reads notes pages and the notes master (T22.05.02, FR-PPT-071, FR-PPT-072).</summary>
internal static class NotesReader
{
    /// <summary>Reads the notes master.</summary>
    /// <param name="context">The load, in which the main masters are known.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The <c>NotesContainer</c>.</param>
    /// <param name="master">The notes master, which has no content yet.</param>
    internal static void ReadMaster(PptLoadContext context, RecordReader reader, in RecordEntry container, NotesMaster master)
    {
        MasterTextStyleSet styles = StylesOf(context);
        styles.Apply(PptTextType.Notes, master.NotesStyle, context.Text, context.Defaults.Pictures);
        context.Presentation.PptRecords?.AddStyles(master, reader, container);
        master.Name = PageRecords.ReadName(reader, container);
        var records = RoundTripRecordSet.Read(reader, container);
        if (context.RoundTrip is { } payloads)
        {
            _ = RoundTripStylesReader.ReadNotesStyle(payloads, records, master.NotesStyle);
            master.HeaderFooter = RoundTripStylesReader.ReadHeaderFooterDefaults(reader, records) ?? master.HeaderFooter;
        }

        MainMasterReader.ApplyTheme(
            context, records, master, PageRecords.ReadScheme(reader, container) ?? context.FirstMaster?.Scheme, context.FirstMaster?.Master, null);
        var sink = new PageShapeSink(
            context, PageKind.NotesMaster, styles, new TextPageContext(context.NotesHeadersFooters, TextPageContext.AnyNumber, context.Now))
        { Master = context.FirstMaster?.Master };
        DrawingResult drawing = context.Drawings.Read(reader, container, master, sink);
        PageRecords.SetBackground(master, drawing);
        PageRecords.PreserveUnknown(context, reader, container, master);
    }

    /// <summary>Reads the notes page of a slide.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The <c>NotesContainer</c>.</param>
    /// <param name="slide">The slide.</param>
    internal static void Read(PptLoadContext context, RecordReader reader, in RecordEntry container, Slide slide)
    {
        var atom = SlideAtom.ReadNotes(reader, container);
        var notes = new NotesPage(context.Presentation)
        {
            DrawsMasterShapes = atom.FollowsMasterObjects,
            Name = PageRecords.ReadName(reader, container),
        };
        slide.Notes = notes;
        if (context.RoundTrip is { } payloads)
        {
            var records = RoundTripRecordSet.Read(reader, container);
            notes.ThemeOverride = RoundTripThemeReader.ReadOverride(payloads, records, context.Presentation);
            notes.ColorMapOverride = RoundTripThemeReader.ReadColorMapOverride(payloads, records);
        }

        HeadersFooters settings = HeadersFooters.Find(reader, container, 0) ?? context.NotesHeadersFooters;
        var page = new TextPageContext(settings, slide.Number.ToString(CultureInfo.InvariantCulture), context.Now);
        var sink = new PageShapeSink(context, PageKind.NotesPage, StylesOf(context), page) { Master = context.FirstMaster?.Master };
        DrawingResult drawing = context.Drawings.Read(reader, container, notes, sink);
        if (!atom.FollowsMasterBackground)
        {
            PageRecords.SetBackground(notes, drawing);
        }

        sink.DropInheritedFrames();
        context.Presentation.PptRecords?.AddSettings(notes, reader, container);
        HeadersFootersMapper.Apply(settings, notes.HeaderFooter, notes);

        // The private copy of what the binary format cannot hold counts before the records, as on a slide.
        var original = DowngradedOoxmlTagReader.Open(context, reader, container);
        original?.RestoreFlags(notes);
        original?.RestoreShapes(notes);
        PageRecords.PreserveUnknown(context, reader, container, notes);
    }

    private static MasterTextStyleSet StylesOf(PptLoadContext context)
    {
        return context.NotesStyles ?? context.FirstMaster?.Styles ?? context.Defaults.Styles;
    }
}
