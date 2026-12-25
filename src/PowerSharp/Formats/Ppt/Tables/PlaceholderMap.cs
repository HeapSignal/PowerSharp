// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// The <c>PlaceholderEnum</c> values of <c>PlaceholderAtom.placementId</c> and <c>SlideAtom.rgPlaceholderTypes</c> ([MS-PPT] 2.13.23) and the
/// placeholder types of the model (spec 22 table 5.2.4, FR-PPT-069, SR-PPT-020).
/// </summary>
internal static class PlaceholderMap
{
    /// <summary><c>PT_None</c>: not a placeholder.</summary>
    internal const byte None = 0x00;

    /// <summary><c>PT_MasterDate</c>.</summary>
    internal const byte Date = 0x07;

    /// <summary><c>PT_MasterSlideNumber</c>.</summary>
    internal const byte SlideNumber = 0x08;

    /// <summary><c>PT_MasterFooter</c>.</summary>
    internal const byte Footer = 0x09;

    /// <summary><c>PT_MasterHeader</c>.</summary>
    internal const byte Header = 0x0A;

    /// <summary><c>PT_VerticalObject</c>.</summary>
    internal const byte VerticalObject = 0x19;

    /// <summary><c>PT_Picture</c>.</summary>
    internal const byte Picture = 0x1A;

    // The index is the PlaceholderEnum value.
    private static readonly (PlaceholderRole Type, PlaceholderOrientation Orientation)[] s_types =
    [
        (PlaceholderRole.Unknown, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Title, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Body, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.CenteredTitle, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Subtitle, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.SlideImage, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Body, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.DateTime, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.SlideNumber, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Footer, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Header, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.SlideImage, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Body, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Title, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Body, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.CenteredTitle, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Subtitle, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Title, PlaceholderOrientation.Vertical),
        (PlaceholderRole.Body, PlaceholderOrientation.Vertical),
        (PlaceholderRole.Object, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Chart, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Table, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.ClipArt, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Diagram, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Media, PlaceholderOrientation.Horizontal),
        (PlaceholderRole.Object, PlaceholderOrientation.Vertical),
        (PlaceholderRole.Picture, PlaceholderOrientation.Horizontal),
    ];

    /// <summary>Finds the placeholder of a placement ID.</summary>
    /// <param name="placementId">The <c>PlaceholderEnum</c> value.</param>
    /// <param name="type">The type.</param>
    /// <param name="orientation">The orientation.</param>
    /// <returns><see langword="false"/> for <c>PT_None</c> and for a value that [MS-PPT] does not define.</returns>
    internal static bool TryGet(byte placementId, out PlaceholderRole type, out PlaceholderOrientation orientation)
    {
        bool known = placementId != None && placementId < s_types.Length;
        (type, orientation) = known ? s_types[placementId] : default;
        return known;
    }

    /// <summary>Finds the placement ID that a placeholder of a page is written with.</summary>
    /// <param name="type">The type.</param>
    /// <param name="orientation">The orientation.</param>
    /// <param name="page">The kind of the page; masters, notes and slides have IDs of their own for the same type.</param>
    /// <param name="placementId">The <c>PlaceholderEnum</c> value.</param>
    /// <returns><see langword="false"/> when the binary format has no such placeholder.</returns>
    internal static bool TryGetPlacementId(PlaceholderRole type, PlaceholderOrientation orientation, PageKind page, out byte placementId)
    {
        (int first, int last) = page switch
        {
            PageKind.Master or PageKind.Layout => (0x01, 0x04),
            PageKind.NotesMaster or PageKind.HandoutMaster => (0x05, 0x06),
            PageKind.NotesPage => (0x0B, 0x0C),
            _ => (0x0D, 0x1A),
        };
        return Find(first, last, type, orientation, out placementId)
            || Find(Date, Header, type, orientation, out placementId)
            || Find(0x0D, 0x1A, type, orientation, out placementId);
    }

    /// <summary>Maps the size byte of a placeholder.</summary>
    /// <param name="size">The <c>PlaceholderExtent</c> value.</param>
    /// <returns>The size; full for a value that [MS-PPT] does not define.</returns>
    internal static PlaceholderExtent ToSize(byte size)
    {
        return size switch
        {
            1 => PlaceholderExtent.Half,
            2 => PlaceholderExtent.Quarter,
            _ => PlaceholderExtent.Full,
        };
    }

    /// <summary>Maps a size to the byte that is written.</summary>
    /// <param name="size">The size.</param>
    /// <returns>The <c>PlaceholderExtent</c> value.</returns>
    internal static byte FromSize(PlaceholderExtent size)
    {
        return size switch
        {
            PlaceholderExtent.Half => 1,
            PlaceholderExtent.Quarter => 2,
            _ => 0,
        };
    }

    private static bool Find(int first, int last, PlaceholderRole type, PlaceholderOrientation orientation, out byte placementId)
    {
        for (int i = first; i <= last; i++)
        {
            if (s_types[i] == (type, orientation))
            {
                placementId = (byte)i;
                return true;
            }
        }

        placementId = None;
        return false;
    }
}
