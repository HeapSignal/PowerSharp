// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the shapes of a drawing with their type, flags, anchor, properties, client data and text: the inverse of <c>ShapeKindMapper</c> and its mappers (FR-PPT-321, FR-PPT-323,
/// FR-PPT-324).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is stated.</b> A shape states what differs from the defaults of the format, because a file has no styles: fill, line and text box as they are in effect. A placeholder that follows
/// one of the master states only what differs from that one.
/// </para>
/// <para>
/// <b>Kept data.</b> Properties and records that the load kept because the model has no place for them are written again when they still fit the shape (FR-PPT-154).
/// </para>
/// </remarks>
/// <param name="context">The save.</param>
/// <param name="page">The page.</param>
/// <param name="format">Writes the formatting.</param>
/// <param name="ids">The identifiers of the shapes in the order of the drawing, a group before its children.</param>
internal sealed class ShapeWriter(PptWriteContext context, PptPageEntry page, FormatPropertyWriter format, uint[] ids)
{
    private const ushort Rectangle = 1;
    private const ushort LineType = 20;
    private const ushort PictureType = 75;
    private const ushort HostControl = 201;
    private const ushort TextBox = 202;
    private const byte HeaderVersion = 2;
    private const byte PhotoFlag = 4;

    private int _next;

    /// <summary>Writes the <c>OfficeArtFSP</c> of a shape.</summary>
    /// <param name="writer">The writer, in the container of the shape.</param>
    /// <param name="type">The shape type.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="flags">The flags.</param>
    internal static void WriteHeader(RecordWriter writer, ushort type, uint id, uint flags)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Span<byte> body = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(body, id);
        BinaryPrimitives.WriteUInt32LittleEndian(body[4..], flags);
        writer.WriteAtom((ushort)RecordType.OfficeArtFSP, body, HeaderVersion, type);
    }

    /// <summary>Writes a shape, a group with its children.</summary>
    /// <param name="writer">The writer, in the container of the group around it.</param>
    /// <param name="drawn">The shape.</param>
    internal void Write(RecordWriter writer, in DrawnShape drawn)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Write(writer, drawn, false);
    }

    private void Write(RecordWriter writer, in DrawnShape drawn, bool isChild)
    {
        uint id = ids[_next++];
        if (drawn.Shape is { } single && FindGroup(single, context) is { } kept)
        {
            WriteKept(writer, drawn, kept, id);
            return;
        }

        if (drawn.Shape is Table table && !context.Forms.IsKept(table))
        {
            WriteTable(writer, drawn, table, id, isChild);
            return;
        }

        if ((drawn.Shape is { } shape ? context.Forms.Get(shape)?.Group ?? shape as ShapeGroup : null) is not { } group)
        {
            WriteShape(writer, drawn, id, isChild);
            return;
        }

        writer.BeginContainer((ushort)RecordType.OfficeArtSpgrContainer);
        WriteShape(writer, drawn, id, isChild);
        foreach (Shape child in group.Shapes)
        {
            if (!context.Omitted.Contains(child))
            {
                Write(writer, new DrawnShape(child, child.GetEffectiveFrame().Value, 0, 0, 0), true);
            }
        }

        writer.EndContainer();
    }

    /// <summary>Finds the group that stood for a shape or a table in the file that was read, if the shape is still the same.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="context">The save.</param>
    /// <returns>The group, or <see langword="null"/>.</returns>
    internal static PptGroupRecords? FindGroup(Shape shape, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return shape is ShapeGroup || context.Forms.Get(shape) is not null ? null : context.FindGroup(shape);
    }

    // The shapes of the group get the identifiers of this save, and its pictures the indexes.
    private void WriteKept(RecordWriter writer, DrawnShape drawn, PptGroupRecords group, uint id)
    {
        context.Losses.Element = drawn.Shape;
        byte[] bytes = [.. group.Bytes];
        for (int i = 0; i < group.ShapeIds.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(group.ShapeIds[i]), i == 0 ? id : ids[_next++]);
        }

        foreach ((int offset, uint source, ImageReference picture) in group.Pictures)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), context.Stage.AddPicture(picture, source));
        }

        foreach (uint link in group.Links)
        {
            context.Stage.KeepLink(link);
        }

        bool hasOwnId = context.FindShape(drawn.Shape!) is { HasOwnId: true };
        writer.BeginContainer((ushort)RecordType.OfficeArtSpgrContainer);
        bool isFirst = true;
        foreach (Range place in GetRecords(bytes, RecordHeader.Size, bytes.Length))
        {
            if (!isFirst)
            {
                writer.WriteRecord(bytes.AsSpan(place));
                continue;
            }

            isFirst = false;
            writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
            foreach (Range child in GetRecords(bytes, place.Start.Value + RecordHeader.Size, place.End.Value))
            {
                if (PreservedRecords.GetType(bytes.AsSpan(child)) != RecordType.OfficeArtClientData)
                {
                    writer.WriteRecord(bytes.AsSpan(child));
                }
            }

            WriteClientData(writer, drawn, id, 0, null, hasOwnId, context.FindShape(drawn.Shape!) is { HasClientData: true });
            writer.EndContainer();
        }

        writer.EndContainer();
    }

    private static IEnumerable<Range> GetRecords(byte[] bytes, int start, int end)
    {
        while (start < end)
        {
            int next = start + RecordHeader.Size + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + sizeof(uint)));
            yield return start..next;
            start = next;
        }
    }

    private void WriteTable(RecordWriter writer, in DrawnShape drawn, Table table, uint id, bool isChild)
    {
        TableGroupWriter group = context.GetTable(table);
        writer.BeginContainer((ushort)RecordType.OfficeArtSpgrContainer);
        WriteShape(writer, drawn with { Frame = group.GetFrame(drawn.Frame) }, id, isChild);
        foreach (TablePart part in group.Parts)
        {
            var properties = new OfficeArtPropertyWriter();
            PptShapeText? text = null;
            ushort type = Rectangle;
            OfficeArtShapeFlags flags = OfficeArtShapeFlags.Child | OfficeArtShapeFlags.HaveAnchor | OfficeArtShapeFlags.HaveShapeType;
            if (part.Cell is { } cell)
            {
                EffectiveCellFormat cellFormat = table.GetEffectiveCellFormat(cell.RowIndex, cell.ColumnIndex);
                properties.SetBoolean(PropertyIds.ProtectionBooleans, 2, false);
                TextBoxPropertyWriter.Write(properties, cellFormat);
                format.WriteFill(properties, TableGroupWriter.GetFill(cell, cellFormat));
                properties.SetBoolean(PropertyIds.LineBooleans, 3, false);
                text = context.Text.Create(cell.TextBody ?? new TextBody(), PptTextType.Other, context.GetStyles(page), context.Defaults, page.Page.Kind, context.FindText(cell));
            }
            else
            {
                type = LineType;
                flags |= part.IsUp ? OfficeArtShapeFlags.FlipVertical : 0;
                properties.SetBoolean(PropertyIds.TextBooleans, 1, false);
                properties.SetBoolean(PropertyIds.TextBooleans, 2, false);
                properties.SetBoolean(PropertyIds.GeometryBooleans, 0, false);
                properties.SetBoolean(PropertyIds.FillBooleans, 4, false);
                format.WriteLine(properties, WrittenLine.From(part.Line), type);
                properties.SetBoolean(PropertyIds.LineBooleans, 4, true);
            }

            writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
            WriteHeader(writer, type, ids[_next++], (uint)flags);
            properties.Write(writer);
            writer.BeginAtom((ushort)RecordType.OfficeArtChildAnchor);
            writer.WriteInt32(part.Left);
            writer.WriteInt32(part.Top);
            writer.WriteInt32(part.Right);
            writer.WriteInt32(part.Bottom);
            writer.EndAtom();
            if (text is { HasTags: true })
            {
                writer.BeginContainer((ushort)RecordType.OfficeArtClientData);
                PlaceholderDrawing.WriteTags(writer, null, text);
                writer.EndContainer();
            }

            text?.WriteTextBox(writer);
            writer.EndContainer();
        }

        writer.EndContainer();
    }

    private void WriteShape(RecordWriter writer, in DrawnShape source, uint id, bool isChild)
    {
        // The picture of a text with math is no title or body, because it has no text. That of ink reaches beyond the points of the strokes.
        DrawnShape drawn = source.Shape is VectorShape or InkShape && context.Forms.Get(source.Shape)?.Picture is { } standing
            ? source with { PlacementId = 0, HeaderFooterId = 0, Frame = standing.GetFrame(source.Frame) }
            : source.Shape is VectorShape math && context.Forms.IsKept(math) && context.FindShape(math) is { Placeholder: null } ? source with { PlacementId = 0, HeaderFooterId = 0 }
            : source;
        context.Losses.Element = (object?)drawn.Shape ?? drawn.Control ?? (object)page.Page;
        FrameForm? form = drawn.Shape is { } shown ? context.Forms.Get(shown) : null;
        ShapeGroup? group = form?.Group ?? drawn.Shape as ShapeGroup;
        PageKind kind = page.Role == PptPageRole.ContentMaster ? PageKind.Master : page.Page.Kind;
        PptTextType textType = drawn.Shape is { } typed ? PptTextWriter.GetTextType(typed, kind) : PptTextType.Other;
        bool isMaster = page.Role is PptPageRole.MainMaster or PptPageRole.ContentMaster or PptPageRole.TitleMaster;
        if (drawn is { PlacementId: not 0, Shape: { } placeholder } && isMaster)
        {
            context.AddMasterShape(page, textType, id, placeholder);
        }
        else if (page.Role == PptPageRole.NotesMaster && drawn is { PlacementId: not 0, Shape: { Placeholder: { } marker } onNotes })
        {
            context.AddNotesShape(marker.Type, id, onNotes);
        }

        uint masterId = drawn.PlacementId != 0 && page.Role == PptPageRole.Slide ? context.FindMasterShape(page, textType)
            : drawn is { PlacementId: not 0, Shape.Placeholder: { } follower } && page.Role == PptPageRole.Notes ? context.FindNotesShape(follower.Type) : 0;
        Shape? master = masterId == 0 ? null : context.GetMasterShape(masterId);
        ShapePlacement frame = drawn.Frame;
        OfficeArtShapeFlags flags = OfficeArtShapeFlags.HaveAnchor
            | (isChild ? OfficeArtShapeFlags.Child : 0)
            | (frame.FlipHorizontal ? OfficeArtShapeFlags.FlipHorizontal : 0)
            | (frame.FlipVertical ? OfficeArtShapeFlags.FlipVertical : 0);
        uint objectId = drawn.Shape is { } holder ? context.Stage.AddObject(holder) : drawn.Control is { } known ? context.Stage.AddControl(known, page) : 0;
        TextBody? body = (drawn.Shape as ITextBodyOwner)?.TextBody;
        int rotation = ToRotation(frame);
        ushort type;
        if (form is null && drawn.Shape is { } same && FindRecords(same, isChild, masterId, objectId, out OfficeArtPropertyWriter? properties) is { } records)
        {
            // A shape that nobody has changed says what it said, with the numbers that this save gives.
            (type, flags) = (records.ShapeType, records.Flags);
            body = records.HasTextBox ? body : null;
            MetroBlobWriter.Keep(properties!, same);
        }
        else
        {
            records = null;
            properties = new OfficeArtPropertyWriter();
            type = WriteProperties(properties, drawn, group, form, master, masterId, objectId, ref body, ref flags);
        }

        PptShapeText? text = body is null ? null : context.Text.Create(body, textType, context.GetStyles(page), context.Defaults, kind, drawn.Shape is { } written ? context.FindText(written) : null);
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        if (group is not null)
        {
            WriteGroupSpace(writer, group, frame);
        }
        else if (drawn.Shape is Table grid && !context.Forms.IsKept(grid))
        {
            writer.BeginAtom((ushort)RecordType.OfficeArtFSPGR, version: 1);
            context.GetTable(grid).WriteSpace(writer);
            writer.EndAtom();
        }

        WriteHeader(writer, type, id, (uint)flags);
        properties!.Write(writer);
        if (records?.Anchor is { } anchor)
        {
            writer.WriteRecord(anchor);
        }
        else
        {
            WriteAnchor(writer, frame, rotation, isChild);
        }

        WriteClientData(writer, drawn, id, objectId, text, records is null or { HasOwnId: true }, records is { HasClientData: true });
        text?.WriteTextBox(writer);
        writer.EndContainer();
    }

    // Works out the properties of a shape from the model.
    private ushort WriteProperties(
        OfficeArtPropertyWriter properties, in DrawnShape drawn, ShapeGroup? group, FrameForm? form, Shape? master, uint masterId, uint objectId, ref TextBody? body, ref OfficeArtShapeFlags flags)
    {
        ushort type;
        ShapePlacement frame = drawn.Frame;
        switch (drawn.Shape)
        {
            case not null when group is not null:
                type = 0;
                flags |= OfficeArtShapeFlags.Group;
                break;
            case not null when form?.Picture is { } standIn:
                type = PictureType;
                flags |= OfficeArtShapeFlags.HaveShapeType;
                WriteFramePicture(properties, standIn);
                body = null;
                break;
            case Table table:
                type = 0;
                flags |= OfficeArtShapeFlags.Group;
                context.GetTable(table).WriteGroup(properties);
                break;
            case VectorShape shape when body is not null && master is null && TryWriteWordArt(properties, body, frame, out type):
                flags |= OfficeArtShapeFlags.HaveShapeType;
                body = null;
                break;
            case VectorShape shape:
                type = WriteAutoShape(properties, shape, frame, master, drawn.PlacementId != 0);
                flags |= master is not null && type == Rectangle ? 0 : OfficeArtShapeFlags.HaveShapeType;
                break;
            case InkShape { BinaryForm: { } look } when form is null:
                // The strokes go back with the preserved properties; what shows them is a picture or a path.
                flags |= OfficeArtShapeFlags.HaveShapeType;
                type = look is PictureShape preview ? WritePicture(properties, preview, frame) : WriteAutoShape(properties, (VectorShape)look, frame, null, false);
                break;
            case Connector connector:
                flags |= OfficeArtShapeFlags.Connector | OfficeArtShapeFlags.HaveShapeType;
                type = WriteGeometry(properties, connector.GetEffectiveGeometry().Value, frame);
                WriteFormat(properties, connector, type, null, false);
                break;
            case PictureShape picture:
                flags |= OfficeArtShapeFlags.HaveShapeType;
                type = WritePicture(properties, picture, frame);
                break;
            case null when drawn.Control is { } control:
                flags |= OfficeArtShapeFlags.HaveShapeType;
                type = objectId == 0 ? PictureType : HostControl;
                WriteObjectPicture(properties, control.Fallback, objectId, ref flags);
                properties.SetString(PropertyIds.ShapeName, control.Name);
                break;
            case { } other when objectId != 0 || DrawingWriter.GetPreview(other) is not null:
                flags |= OfficeArtShapeFlags.HaveShapeType;
                type = PictureType;
                WriteObjectPicture(properties, DrawingWriter.GetPreview(other), objectId, ref flags);
                break;
            default:
                // The slide image of a notes page that has none.
                flags |= OfficeArtShapeFlags.HaveShapeType;
                type = Rectangle;
                properties.SetBoolean(PropertyIds.FillBooleans, 4, false);
                properties.SetBoolean(PropertyIds.LineBooleans, 3, false);
                break;
        }

        if (masterId != 0)
        {
            flags |= OfficeArtShapeFlags.HaveMaster;
            properties.Set(PropertyIds.MasterShape, masterId);
        }

        properties.Set(PropertyIds.Rotation, ToRotation(frame), 0);
        if (drawn.Shape is { } described)
        {
            WriteMetadata(properties, described);
            AddPreserved(properties, described);
            MetroBlobWriter.Write(properties, described, context);
        }

        return type;
    }

    // The header of a group that stood for one shape belongs to the whole group (WriteKept); PowerPoint repairs a file that has it in front of anything else.
    private PptShapeRecords? FindRecords(Shape shape, bool isChild, uint masterId, uint objectId, out OfficeArtPropertyWriter? properties)
    {
        properties = context.Options.LossPolicy != ConversionLossPolicy.DropAndReport && context.FindShape(shape) is { } records && (records.Flags & OfficeArtShapeFlags.Child) != 0 == isChild
            && ((records.Flags & OfficeArtShapeFlags.Group) == 0 || shape is ShapeGroup or Table)
            ? OfficeArtPropertyWriter.Create(records, masterId, objectId, context.Stage.AddPicture, context.Plan.HasOldMasters ? id => context.KeptShapeIds.Contains(id) || context.ShapeIds.TryReserve(id) : null)
            : null;
        return properties is null ? null : context.FindShape(shape);
    }

    private ushort WritePicture(OfficeArtPropertyWriter properties, PictureShape picture, ShapePlacement frame)
    {
        ushort type = WriteGeometry(properties, SketchedGeometry.GetDrawn(picture), frame);
        type = type == Rectangle ? PictureType : type;
        _ = format.WritePictureFrame(properties, picture.Fill);
        WriteFormat(properties, picture, type, null, false);
        return type;
    }

    private ushort WriteAutoShape(OfficeArtPropertyWriter properties, VectorShape shape, ShapePlacement frame, Shape? master, bool isPlaceholder)
    {
        ushort type = WriteGeometry(properties, SketchedGeometry.GetDrawn(shape), frame);
        if (type == Rectangle && shape.IsTextBox && !isPlaceholder)
        {
            type = TextBox;
        }

        WriteFormat(properties, shape, type, master, shape is { FillsLikeBackground: true, Format.Fill: null });
        if (shape.TextBody is { } body)
        {
            if (context.Losses.IsPlanned)
            {
                ReportText(shape, body.GetEffective());
            }

            TextBoxPropertyWriter.Write(properties, body, (master as ITextBodyOwner)?.TextBody?.GetEffective(), shape.Placeholder is not null);
        }

        return type;
    }

    private ushort WriteGeometry(OfficeArtPropertyWriter properties, ShapeGeometry geometry, ShapePlacement frame)
    {
        return GeometryPropertyWriter.Write(properties, geometry, frame.Width, frame.Height, context.Scope.Cancellation);
    }

    private void WriteFormat(OfficeArtPropertyWriter properties, Shape shape, ushort type, Shape? master, bool usesBackground)
    {
        EffectiveShapeFormat own = shape.GetEffectiveFormat();
        EffectiveShapeFormat? inherited = master is VectorShape ? master.GetEffectiveFormat() : null;
        if (usesBackground)
        {
            FormatPropertyWriter.WriteBackgroundFill(properties);
        }
        else if (inherited is null || own.Fill.Value != inherited.Fill.Value)
        {
            format.WriteFill(properties, OmitsFill(shape) ? Fill.None : own.Fill.Value);
        }

        var line = WrittenLine.From(own.Line);
        if (context.Losses.IsOmitted(shape, FormattingLossRules.LineGradientFeature))
        {
            line = line with { IsVisible = false };
        }

        if (context.Losses.IsOmitted(shape, FormattingLossRules.LineDashFeature))
        {
            line = line with { Dash = LineDash.Solid };
        }

        WrittenLine? below = inherited is null ? null : WrittenLine.From(inherited.Line);
        if (line != below)
        {
            format.WriteLine(properties, line, type, below);
        }

        bool hasShadow = (inherited is null || own.Effects.Value != inherited.Effects.Value)
            && !context.Losses.IsOmitted(shape, "shadow.preset") && !context.Losses.IsOmitted(shape, "shadow.perspective") && format.WriteShadow(properties, own.Effects.Value);
        if (!hasShadow && inherited?.Effects.Value is EffectList { OuterShadow: not null } && own.Effects.Value != inherited.Effects.Value)
        {
            properties.SetBoolean(PropertyIds.ShadowBooleans, 1, false);
        }
    }

    private bool OmitsFill(Shape shape)
    {
        return context.Losses.IsOmitted(shape, FormattingLossRules.FillAlphaFeature) || context.Losses.IsOmitted(shape, FormattingLossRules.FillStopsFeature)
            || context.Losses.IsOmitted(shape, FormattingLossRules.FillPathFeature);
    }

    // What the text box of the format has no property for. Only here it is known whether a warped text is WordArt.
    private void ReportText(Shape shape, EffectiveTextBodyProperties text)
    {
        if (text.Warp is { Preset: not TextWarpPreset.NoShape } warp)
        {
            Report("text.warp", ConversionLossKind.Dropped, LossSeverity.Major, "omitted: " + warp.Preset.ToString());
        }

        if (text.ColumnCount > 1)
        {
            Report("text.columns", ConversionLossKind.Dropped, LossSeverity.Major, "omitted; the text runs in one column");
        }

        if (text.Anchor == TextAnchor.Justified)
        {
            Report("text.anchor", ConversionLossKind.Approximated, LossSeverity.Minor, "written at the top of its box");
        }

        if (text.VerticalType is VerticalTextKind.MongolianVertical or VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl && !text.FromWordArt)
        {
            Report("text.vertical", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest of the directions that the format has");
        }

        if (text.Upright)
        {
            Report("text.upright", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted; the text turns with its shape");
        }

        if (text.VerticalOverflow is TextVerticalOverflow.Ellipsis or TextVerticalOverflow.Clip)
        {
            Report("text.overflow", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted; all of the text is drawn");
        }

        if (text.Rotation.Normalize().Units % Angle.Quarter.Units != 0)
        {
            Report("text.rotation", ConversionLossKind.Dropped, LossSeverity.Major, "omitted; the format turns text by quarters only");
        }

        if (text.Autofit is Autofit.Normal fit && (fit.FontScale < Ratio.One || fit.LineSpacingReduction > Ratio.Zero))
        {
            Report("text.autofit", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the text sizes and line spacing that the fit gives");
        }

        void Report(string feature, ConversionLossKind kind, LossSeverity severity, string action)
        {
            _ = context.Losses.Report(DiagnosticDescriptors.TextPropertyDroppedOrApproximated, kind, severity, feature, action, shape);
        }
    }

    // The letters of WordArt have the formatting of the first run; the format has one for all.
    private bool TryWriteWordArt(OfficeArtPropertyWriter properties, TextBody body, ShapePlacement frame, out ushort type)
    {
        type = 0;
        EffectiveTextBodyProperties text = body.GetEffective();
        if (!text.FromWordArt || text.Warp is not { } warp || !MsosptMap.TryGetValue(warp.Preset, out type) || MsosptMap.Get(type).Kind != MsosptKind.WordArt)
        {
            return false;
        }

        var guides = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (GeometryGuide guide in warp.Adjustments)
        {
            if (guide.Formula is not { Operator: GuideOperator.Value, A: { IsLiteral: true } value })
            {
                return false;
            }

            guides[guide.Name] = value.Literal;
        }

        // A warp that declares no guides has the defaults of the type.
        int?[] adjusts = [];
        if ((guides.Count > 0 && !AdjustValueMap.TryInvert(type, name => guides.GetValueOrDefault(name), frame.Width.Emu, frame.Height.Emu, out adjusts))
            || !WordArtPropertyWriter.TryWrite(properties, body, text, format, type))
        {
            return false;
        }

        GeometryPropertyWriter.WriteAdjusts(properties, adjusts);
        return true;
    }

    private static void WriteMetadata(OfficeArtPropertyWriter properties, Shape shape)
    {
        if (!string.IsNullOrEmpty(shape.Name))
        {
            properties.SetString(PropertyIds.ShapeName, shape.Name);
        }

        if (!string.IsNullOrEmpty(shape.AltText))
        {
            properties.SetString(PropertyIds.ShapeDescription, shape.AltText);
        }

        properties.SetBoolean(PropertyIds.GroupShapeBooleans, ShapeMetadataMapper.HiddenBit, shape.IsHidden);
        foreach ((int bit, ShapeLockFlags flag) in ShapeMetadataMapper.LockBits)
        {
            if ((shape.Locks & flag) != 0)
            {
                properties.SetBoolean(PropertyIds.ProtectionBooleans, bit, true);
            }
        }

        // The numbers of MSOBWMODE are in the order of the model.
        if (shape.GrayscaleMode is { } mode and not GrayscaleMode.Unknown)
        {
            properties.Set(PropertyIds.GrayscaleMode, (uint)mode);
        }
    }

    private static void AddPreserved(OfficeArtPropertyWriter properties, Shape shape)
    {
        if (PreservedRecords.Find(shape, Drawing.PreservedRecords.UnmappedPropertiesName) is not { } kept)
        {
            return;
        }

        bool isWordArt = properties.Has(PropertyIds.GeometryText);
        bool hasShadow = properties.Has(PropertyIds.ShadowBooleans);
        bool hasInk = shape is not InkShape ink || ink.BinaryForm is not null;
        bool is3D = shape is VectorShape or Connector or PictureShape && shape.GetEffectiveFormat().Scene3D.Value is not null;
        properties.AddPreserved(
            kept.Span,
            id => id switch
            {
                // Links to other shapes of the file that was read, the DrawingML of the shape as it was, and what counts formulas that have changed.
                PropertyIds.TextId or PropertyIds.NextTextShape or PropertyIds.MetroBlob or PropertyIds.AdjustHandles or PropertyIds.LimitX or PropertyIds.LimitY => false,
                >= PropertyIds.GeometryText and <= PropertyIds.GeometryTextBooleans => isWordArt,

                // Without a shadow in the model, a type that nothing shows would become an ordinary shadow.
                >= PropertyIds.ShadowType and <= PropertyIds.ShadowBooleans => hasShadow,

                // Strokes that were edited since are in no record.
                >= PropertyIds.InkData and <= PropertyIds.InkBooleans => hasInk,
                >= PropertyIds.ThreeDSpecularAmount and <= PropertyIds.ThreeDStyleBooleans => is3D,
                _ => true,
            });
    }

    // The format turns the other way for a shape that is mirrored once.
    private static int ToRotation(ShapePlacement frame)
    {
        long units = ((frame.Rotation.Units % (long)Angle.FullCircleUnits) + Angle.FullCircleUnits) % Angle.FullCircleUnits;
        long value = ((units << 16) + (Angle.UnitsPerDegree / 2)) / Angle.UnitsPerDegree;
        return (int)(frame.FlipHorizontal != frame.FlipVertical ? -value : value);
    }

    // The anchor of a shape that stands more upright than flat is the one of the shape after a quarter turn.
    private static ShapePlacement ToAnchor(ShapePlacement frame, int rotation)
    {
        if (!AnchorMapper.IsSwapped(rotation))
        {
            return frame;
        }

        long x = frame.X.Emu + ((frame.Width.Emu - frame.Height.Emu) / 2);
        long y = frame.Y.Emu + ((frame.Height.Emu - frame.Width.Emu) / 2);
        return new ShapePlacement(new Length(x), new Length(y), frame.Height, frame.Width, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical);
    }

    private static void WriteAnchor(RecordWriter writer, ShapePlacement frame, int rotation, bool isChild)
    {
        ShapePlacement anchor = ToAnchor(frame, rotation);
        if (!isChild)
        {
            PlaceholderDrawing.WriteAnchor(writer, anchor);
            return;
        }

        writer.BeginAtom((ushort)RecordType.OfficeArtChildAnchor);
        WriteRectangle(writer, anchor.X, anchor.Y, anchor.Width, anchor.Height);
        writer.EndAtom();
    }

    // The space of the children has the units of the model.
    private static void WriteGroupSpace(RecordWriter writer, ShapeGroup group, ShapePlacement frame)
    {
        DeclaredGroupTransform? transform = group.DeclaredGroupTransform;
        Point2D offset = transform?.ChildOffset ?? new Point2D(frame.X, frame.Y);
        Size2D extent = transform?.ChildExtent ?? new Size2D(frame.Width, frame.Height);
        writer.BeginAtom((ushort)RecordType.OfficeArtFSPGR, version: 1);
        WriteRectangle(writer, offset.X, offset.Y, extent.Width, extent.Height);
        writer.EndAtom();
    }

    private static void WriteRectangle(RecordWriter writer, Length x, Length y, Length width, Length height)
    {
        writer.WriteInt32(ToInt32(x.Emu));
        writer.WriteInt32(ToInt32(y.Emu));
        writer.WriteInt32(ToInt32((double)x.Emu + width.Emu));
        writer.WriteInt32(ToInt32((double)y.Emu + height.Emu));
    }

    private static int ToInt32(double value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    private void WriteClientData(RecordWriter writer, in DrawnShape drawn, uint id, uint objectId, PptShapeText? text, bool statesId, bool writesEmpty)
    {
        DrawnShape shape = drawn;
        byte[] records = ProgTagWriter.Capture(context.Scope.Diagnostics, data =>
        {
            if (shape.Shape is { } source)
            {
                WriteShapeRecords(data, source, objectId);
            }
            else if (objectId != 0)
            {
                WriteObjectReference(data, objectId);
            }

            // PowerPoint writes the tags behind the placeholder, and before the record of a date, a footer or a number, which stands in place of the placeholder (measured).
            bool tagsAreFirst = shape.HeaderFooterId != 0;
            if (tagsAreFirst)
            {
                WriteTags(data);
            }

            PlaceholderDrawing.WritePlaceholder(data, shape, context);
            if (shape.Shape is not null)
            {
                WritePreservedRecords(data, shape.Shape);
            }

            if (!tagsAreFirst)
            {
                WriteTags(data);
            }

            // The private copies of downgraded shapes name them by their IDs too.
            if (statesId && (context.Plan.WritesRoundTripRecords || context.Options.PreserveDowngradedOoxml) && shape.Shape is { HasId: true, Id: not 0 } known && known.Id != id && !IsStandIn(known))
            {
                data.BeginAtom((ushort)RecordType.RoundTripShapeId12Atom);
                data.WriteUInt32(known.Id);
                data.EndAtom();
            }
        });
        if (records.Length == 0 && !writesEmpty)
        {
            return;
        }

        void WriteTags(RecordWriter data)
        {
            PlaceholderDrawing.WriteTags(data, shape.Shape, text, context.Plan.WritesRoundTripRecords && shape.Shape is { } described && !MetroBlobWriter.CanWrite(described, context));
        }

        writer.BeginContainer((ushort)RecordType.OfficeArtClientData);
        for (int position = 0; position < records.Length;)
        {
            int length = RecordHeader.Size + BinaryPrimitives.ReadInt32LittleEndian(records.AsSpan(position + sizeof(uint)));
            writer.WriteRecord(records.AsSpan(position, length));
            position += length;
        }

        writer.EndContainer();
    }

    /// <summary>Gets whether a shape is in the group that stands for a diagram or a zoom. Such shapes are on a slide of their own, where they have the identifiers of other shapes of the page.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a shape in a group on a slide that is in no presentation.</returns>
    internal static bool IsStandIn(Shape shape)
    {
        return shape.ContainingGroup is not null && shape.Presentation is null;
    }

    private void WriteShapeRecords(RecordWriter writer, Shape shape, uint objectId)
    {
        if (shape.IsPhoto)
        {
            writer.WriteAtom((ushort)RecordType.ShapeFlags10Atom, [PhotoFlag]);
        }

        if (objectId != 0)
        {
            WriteObjectReference(writer, objectId);
        }

        context.Stage.WriteShapeRecords(writer, shape, page);

        // PowerPoint gives every sound and movie the action that plays it (measured).
        if ((shape.ClickAction ?? (shape is MediaShape && objectId != 0 ? Hyperlink.StartStopMedia : null)) is { } click)
        {
            _ = context.Stage.WriteInteractiveInfo(writer, click, false);
        }

        if (shape.HoverAction is { } hover)
        {
            _ = context.Stage.WriteInteractiveInfo(writer, hover, true);
        }
    }

    // The picture that stands for an object, with the number of the object.
    private void WriteObjectPicture(OfficeArtPropertyWriter properties, PictureFill? picture, uint objectId, ref OfficeArtShapeFlags flags)
    {
        if (picture is not null)
        {
            _ = format.WritePictureFrame(properties, picture);
        }

        if (objectId != 0)
        {
            flags |= OfficeArtShapeFlags.OleShape;
            properties.Set(PropertyIds.PictureId, objectId);
        }
    }

    // The picture that stands for a shape without records.
    private void WriteFramePicture(OfficeArtPropertyWriter properties, FramePicture picture)
    {
        if (picture.Fill is { } fill)
        {
            _ = format.WritePictureFrame(properties, fill);
        }
        else if (context.Stage.AddPicture(picture.Data) is not 0 and var index)
        {
            properties.SetBlip(PropertyIds.Picture, index);
        }
    }

    private static void WriteObjectReference(RecordWriter writer, uint objectId)
    {
        writer.BeginAtom((ushort)RecordType.ExternalObjectRefAtom);
        writer.WriteUInt32(objectId);
        writer.EndAtom();
    }

    // The recoloring of a picture and the records that the reader does not know. The tags of other programs are in the tags of the shape. Those that describe an object are in the list of the objects.
    private static void WritePreservedRecords(RecordWriter writer, Shape shape)
    {
        if (shape.PreservedOrNull is not { } preserved)
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload is { Format: PreservedFormat.Ppt, IsBinary: true } && payload.LocalName != Drawing.PreservedRecords.UnmappedPropertiesName
                && PreservedRecords.IsWholeRecord(payload.Data.Span) && PreservedRecords.GetType(payload.Data.Span) is var type
                && (type != RecordType.RecolorInfoAtom || shape is PictureShape) && type is not (RecordType.OfficeArtSpContainer or RecordType.OfficeArtSpgrContainer or RecordType.ExternalOleObjectAtom or RecordType.ExternalMediaAtom or RecordType.MetaFile or RecordType.CString)
                && !ProgTagWriter.IsForeign(payload.Data.Span))
            {
                writer.WriteRecord(payload.Data.Span);
            }
        }
    }
}
