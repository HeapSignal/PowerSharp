// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Ppt.Persist;

/// <summary>
/// Table 5.2.2 of spec 22 as static data with a forward and a reverse look-up (FR-PPT-025, SR-PPT-020): <c>UserEditAtom.lastView</c> (a
/// <c>ViewTypeEnum</c> of [MS-PPT] 2.13.38) to the model's <see cref="EditorView"/> (the <c>lastView</c> of the view properties) and back.
/// </summary>
/// <remarks>
/// <para>
/// The forward table maps <c>V_Slide</c> (1) to <see cref="EditorView.Slide"/>; <c>V_SlideMaster</c> (2) and <c>V_TitleMaster</c> (10) to
/// <see cref="EditorView.SlideMaster"/>; <c>V_Notes</c> (3) and <c>V_NotesText</c> (13) to <see cref="EditorView.Notes"/>; <c>V_Handout</c> (4)
/// to <see cref="EditorView.Handout"/>; <c>V_NotesMaster</c> (5) to <see cref="EditorView.NotesMaster"/>; <c>V_Outline</c> (7) to
/// <see cref="EditorView.Outline"/>; <c>V_SlideSorter</c> (8) to <see cref="EditorView.SlideSorter"/> and <c>V_Thumbnails</c> (15) to
/// <see cref="EditorView.SlideThumbnail"/>. Every other value, the other defined views and a value outside the enumeration included, maps to
/// <see cref="EditorView.Slide"/>, as the table says (the spec 22 table names the values <c>VT_*</c>; [MS-PPT] names them <c>V_*</c>).
/// </para>
/// <para>
/// The reverse table writes <see cref="EditorView.Slide"/> and <see cref="EditorView.NotDefined"/> as 1, and every other view as the first
/// value of its forward row (title master and notes text view are not written back). It is the left inverse of the forward table for every
/// view the forward table produces except <see cref="EditorView.NotDefined"/>, which the forward table never produces.
/// </para>
/// </remarks>
internal static class LastViewTable
{
    /// <summary><c>V_Slide</c>.</summary>
    internal const ushort Slide = 0x0001;

    /// <summary><c>V_SlideMaster</c>.</summary>
    internal const ushort SlideMaster = 0x0002;

    /// <summary><c>V_Notes</c>.</summary>
    internal const ushort Notes = 0x0003;

    /// <summary><c>V_Handout</c>.</summary>
    internal const ushort Handout = 0x0004;

    /// <summary><c>V_NotesMaster</c>.</summary>
    internal const ushort NotesMaster = 0x0005;

    /// <summary><c>V_Outline</c>.</summary>
    internal const ushort Outline = 0x0007;

    /// <summary><c>V_SlideSorter</c>.</summary>
    internal const ushort SlideSorter = 0x0008;

    /// <summary><c>V_TitleMaster</c>.</summary>
    internal const ushort TitleMaster = 0x000A;

    /// <summary><c>V_NotesText</c>.</summary>
    internal const ushort NotesText = 0x000D;

    /// <summary><c>V_Thumbnails</c>.</summary>
    internal const ushort Thumbnails = 0x000F;

    /// <summary>Maps the <c>lastView</c> of a <c>UserEditAtom</c> to the model's last view.</summary>
    /// <param name="lastView">The <c>ViewTypeEnum</c> value as stored.</param>
    /// <returns>The view type; never <see cref="EditorView.NotDefined"/>.</returns>
    internal static EditorView ToViewType(ushort lastView)
    {
        return lastView switch
        {
            SlideMaster or TitleMaster => EditorView.SlideMaster,
            Notes or NotesText => EditorView.Notes,
            Handout => EditorView.Handout,
            NotesMaster => EditorView.NotesMaster,
            Outline => EditorView.Outline,
            SlideSorter => EditorView.SlideSorter,
            Thumbnails => EditorView.SlideThumbnail,
            _ => EditorView.Slide,
        };
    }

    /// <summary>Maps the model's last view to the <c>lastView</c> value that the writer stores.</summary>
    /// <param name="viewType">The view type; a value that is not a member of <see cref="EditorView"/> is written as the slide view.</param>
    /// <returns>The <c>ViewTypeEnum</c> value.</returns>
    internal static ushort FromViewType(EditorView viewType)
    {
        return viewType switch
        {
            EditorView.SlideMaster => SlideMaster,
            EditorView.Notes => Notes,
            EditorView.Handout => Handout,
            EditorView.NotesMaster => NotesMaster,
            EditorView.Outline => Outline,
            EditorView.SlideSorter => SlideSorter,
            EditorView.SlideThumbnail => Thumbnails,
            _ => Slide,
        };
    }
}
