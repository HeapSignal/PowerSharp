// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Receives every shape of a drawing after <see cref="DrawingReader"/> has made it.</summary>
internal interface IPptShapeSink
{
    /// <summary>
    /// Called once for each shape, in the order of the file, a group before its children. The shape is in its tree and has its frame, geometry,
    /// formatting, name and text-frame properties. The ends of connectors are set after the last call.
    /// </summary>
    /// <param name="context">The shape and the records it came from.</param>
    void OnShape(in PptShapeContext context);

    /// <summary>Tells whether the page takes a shape; one that it does not take is not read.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="source">The shape.</param>
    /// <param name="contents">What the client data of the shape says.</param>
    /// <returns><see langword="true"/> to read the shape.</returns>
    bool Accepts(RecordReader reader, OfficeArtShape source, PptClientData contents)
    {
        return true;
    }

    /// <summary>Called for each cell of a table after the table, to read its text.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="source">The shape of the cell.</param>
    /// <param name="cell">The cell, which has its formatting.</param>
    /// <param name="isRoundTrip">Whether the table came from its DrawingML, so that the cell has its text already.</param>
    void OnCell(RecordReader reader, OfficeArtShape source, TableCell cell, bool isRoundTrip)
    {
    }
}

/// <summary>A shape of the model with the records of the file that later readers need: text, placeholders, actions, animation, media.</summary>
/// <param name="shape">The shape, attached to its tree.</param>
/// <param name="shapeId">The <c>spid</c> as stored; <see cref="Shape.Id"/> can differ after a repair of duplicates.</param>
/// <param name="shapeType">The <c>MSOSPT</c> value.</param>
/// <param name="masterShapeId">The <c>hspMaster</c> of a shape with <c>fHaveMaster</c>, or <see langword="null"/> (FR-PPT-153).</param>
/// <param name="reader">The reader that the records belong to.</param>
/// <param name="clientTextbox">The <c>OfficeArtClientTextbox</c>, or <see langword="null"/>.</param>
/// <param name="clientData">The <c>OfficeArtClientData</c>, or <see langword="null"/>.</param>
/// <param name="contents">What <see cref="ClientDataDispatcher"/> found in the client data.</param>
/// <param name="properties">The property tables of the shape.</param>
internal readonly struct PptShapeContext(
    Shape shape,
    uint shapeId,
    ushort shapeType,
    uint? masterShapeId,
    RecordReader reader,
    RecordEntry? clientTextbox,
    RecordEntry? clientData,
    PptClientData contents,
    OfficeArtProperties properties)
{
    public Shape Shape { get; } = shape;

    public uint ShapeId { get; } = shapeId;

    public ushort ShapeType { get; } = shapeType;

    public uint? MasterShapeId { get; } = masterShapeId;

    public RecordReader Reader { get; } = reader;

    public RecordEntry? ClientTextbox { get; } = clientTextbox;

    public RecordEntry? ClientData { get; } = clientData;

    public PptClientData Contents { get; } = contents;

    public OfficeArtProperties Properties { get; } = properties;

    /// <summary>The <c>PlaceholderAtom</c>, or <see langword="null"/>.</summary>
    internal PptPlaceholderAtom? Placeholder => Contents.Placeholder;

    /// <summary>Gets a value indicating whether the shape comes from the DrawingML that PowerPoint keeps next to the binary shape, with its text.</summary>
    internal bool IsRoundTrip { get; init; }

    /// <summary>
    /// Gets the client data that belongs to the text: that of the shape, or that of the shape with the text in a binary group that stands for one shape
    /// (a picture of its effects with the text above).
    /// </summary>
    internal RecordEntry? TextData { get; init; } = clientData;
}

/// <summary>The fields of <c>PlaceholderAtom</c> ([MS-PPT] 2.7.8).</summary>
/// <param name="position">The <c>position</c>; −1 when the shape is no placeholder of the layout.</param>
/// <param name="placementId">The <c>placementId</c> (<c>PlaceholderEnum</c>); 0 is no placeholder.</param>
/// <param name="size">The <c>size</c> (<c>PlaceholderExtent</c>).</param>
internal readonly struct PptPlaceholderAtom(int position, byte placementId, byte size)
{
    public int Position { get; } = position;

    public byte PlacementId { get; init; } = placementId;

    public byte Size { get; } = size;
}

/// <summary>The header of a drawing (<c>OfficeArtFDG</c>).</summary>
/// <param name="drawingId">The identifier of the drawing, <c>rh.recInstance</c>.</param>
/// <param name="shapeCount">The number of shapes that the drawing states (<c>csp</c>); never used as a count to read.</param>
/// <param name="lastShapeId">The identifier of the last shape (<c>spidCur</c>).</param>
internal readonly struct DrawingHeader(ushort drawingId, uint shapeCount, uint lastShapeId)
{
    public ushort DrawingId { get; } = drawingId;

    public uint ShapeCount { get; } = shapeCount;

    public uint LastShapeId { get; } = lastShapeId;
}

/// <summary>What a drawing says about its page besides the shapes.</summary>
/// <param name="background">The fill of the background shape, or <see langword="null"/> when the drawing has none.</param>
/// <param name="header">The header of the drawing, or <see langword="null"/>.</param>
internal readonly struct DrawingResult(Fill? background, DrawingHeader? header = null)
{
    public Fill? Background { get; } = background;

    public DrawingHeader? Header { get; } = header;

    /// <summary>Gets the background that the DrawingML of the background shape gives, or <see langword="null"/>.</summary>
    internal SlideBackground? RoundTripBackground { get; init; }

    /// <summary>Gets the shapes by the identifiers that they have in the file, by which animations name them; <see langword="null"/> without a drawing.</summary>
    internal IReadOnlyDictionary<uint, Shape>? Shapes { get; init; }
}
