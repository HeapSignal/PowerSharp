// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;
using PowerSharp.Packaging.Mce;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Where an element that a matrix does not model was read: <see cref="Row"/> is the row it stands in or in front of, and <see cref="Cells"/> the number of cells of that row
/// in front of it, or -1 for an element between two rows. The grid is only known once the matrix is read, so the anchors are made then (<see cref="MathPreservation.PlaceGridContent"/>).
/// </summary>
/// <param name="payload">The element as read.</param>
/// <param name="row">The row, or the number of rows in front of an element between rows.</param>
/// <param name="cells">The number of cells of the row in front of the element, or -1 for an element between rows.</param>
internal readonly struct GridKept(PreservedPayload payload, int row, int cells)
{
    public PreservedPayload Payload { get; } = payload;

    public int Row { get; } = row;

    public int Cells { get; } = cells;
}

/// <summary>
/// Keeps what the Office Math readers do not model (spec 19 section 5.6, SR-MTH-011, FR-MTH-012): unknown elements and attributes of elements that have a node of the
/// model, at the positions they were read at, as <see cref="PreservedPayload"/>s that <c>PreservedXmlEmitter</c> writes back.
/// </summary>
/// <remarks>
/// <para>
/// <b>Payloads.</b> An element is read as raw XML of the part reader and an attribute as its value, both through <see cref="McePreservationAdapter"/>, the sink that the other
/// PPTX readers use: the payload carries the namespace declarations it needs from outside its text and the markup-compatibility context where it goes back, and counts against
/// <c>MaxPreservedBytesPerPart</c>. Each is reported once for a part and a name with PS1901 (SR-MTH-011). Attributes and elements in a namespace that markup compatibility
/// ignores are not in the processed view that the readers see: they are only in the element that the <see cref="EquationItem"/> keeps.
/// </para>
/// <para>
/// <b>Anchors.</b> The known children of a node are those that its writer writes in schema order, as <see cref="PreservedAnchor"/> counts them.
/// </para>
/// <list type="bullet">
/// <item><description>
/// <b>Attributes</b> that no reader reads sit at <see cref="PreservedAnchor.Attributes"/> of the node of their element: the paragraph (<c>m:oMathPara</c>), the zone
/// (<c>m:oMath</c>), a run (<c>m:r</c>), its <see cref="MathRunProperties"/> (<c>m:rPr</c>), a structure and an argument (<c>m:e</c> and the other argument elements).
/// Every attribute of these elements is unknown, except the namespace declarations and the markup-compatibility attributes, which the part writer owns.
/// </description></item>
/// <item><description>
/// <b>Elements in the nodes of a zone, an argument or a paragraph</b> are <see cref="PreservedMathNode"/>s, or sit before the zone that follows them (<c>m:oMathPara</c>);
/// those of a structure sit at <c>BeforeChild</c> of the number of arguments in front of them, and those of a matrix before the cell that follows them (at <c>AfterChild</c> of
/// the preceding cell when inside a row), which is known once the grid is final.
/// </description></item>
/// <item><description>
/// <b>Elements of a run</b> sit among its known children: <c>m:rPr</c> (0), the DrawingML properties (1) and the text (2), at <c>BeforeChild</c> of the position after the
/// last known child in front of them, and at <c>AfterChild(2)</c> behind the text.
/// </description></item>
/// <item><description>
/// <b>Elements of <c>m:rPr</c></b> sit at <c>BeforeChild</c> of the number of properties in front of them, on the <see cref="MathRunProperties"/>.
/// </description></item>
/// <item><description>
/// <b>Elements of the other property elements</b> (<c>m:oMathParaPr</c>, <c>m:argPr</c>, the property element of a structure, <c>m:mcs</c> of a matrix) and of
/// <c>m:ctrlPr</c> sit at <see cref="PreservedAnchor.PartLevel"/> of the node that owns the property element (of the control properties for <c>m:ctrlPr</c>), in document order:
/// they have no node of their own, so a writer puts them at the end of the property element, in front of its <c>m:ctrlPr</c>, without the position among the known
/// properties that the file gave them.
/// </description></item>
/// </list>
/// <para>
/// <b>Attributes of an element without a node</b> (a property element, a child of one, <c>m:mr</c> and <c>m:t</c>) sit at <see cref="PreservedAnchor.Attributes"/> of the node that
/// holds the values, with the name of their element (<see cref="PreservedPayload.Element"/>), and are written when the element is.
/// </para>
/// </remarks>
internal static class MathPreservation
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string MustUnderstandName = "MustUnderstand";
    private const string ValueName = "val";
    private const string AlignAtName = "alnAt";

    /// <summary>
    /// Reads the element that the reader is on, with its content, as a payload that carries its namespace declarations and markup-compatibility context, and leaves the reader
    /// on its end. The payload sits at <c>BeforeChild(0)</c>; the caller places it.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <returns>The payload, which belongs to no node.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The payloads of the read exceed <c>MaxPreservedBytesPerPart</c> (PS0511).</exception>
    internal static PreservedPayload ReadElement(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        PptxPartReader reader = state.Reader;
        string xml = reader.ReadRawElement(out MceScope scope);
        PreservationSink sink = Sink(state);
        sink.Adapter.SetTarget(sink.Holder);
        PreservedPayload payload = sink.Adapter.AddElement(PreservedKind.Element, PreservedAnchor.BeforeChild(0), xml, scope);

        // The adapter adds to the node that it targets; the payload belongs to the caller.
        _ = sink.Holder.Preserved.Remove(payload);
        return payload;
    }

    /// <summary>
    /// Reads the unknown element that the reader is on, counting it as a node, with PS1901 (SR-MTH-011), and leaves the reader on its end.
    /// </summary>
    /// <param name="state">The state of the read.</param>
    /// <returns>The payload at <c>BeforeChild(0)</c>, or <see langword="null"/> when <c>MathMaxNodesPerItem</c> was reached (then <see cref="MathReadState.Exceeded"/> is set).</returns>
    internal static PreservedPayload? ReadUnknownChild(MathReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.TryCountNode())
        {
            return null;
        }

        state.ReportUnknown();
        return ReadElement(state);
    }

    /// <summary>Keeps the unknown element that the reader is on on <paramref name="owner"/> at <paramref name="anchor"/>; see <see cref="ReadUnknownChild"/>.</summary>
    /// <param name="state">The state of the read.</param>
    /// <param name="owner">The node that the element is kept on.</param>
    /// <param name="anchor">Where it is kept.</param>
    /// <returns><see langword="true"/> when the element was kept.</returns>
    internal static bool KeepChild(MathReadState state, ModelNode owner, PreservedAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(owner);
        PreservedPayload? payload = ReadUnknownChild(state);
        if (payload is null)
        {
            return false;
        }

        owner.Preserved.Add(payload.WithAnchor(anchor));
        return true;
    }

    /// <summary>
    /// Keeps every attribute of the element that the reader is on, except namespace declarations, on <paramref name="owner"/> at <see cref="PreservedAnchor.Attributes"/>, in document
    /// order, each with PS1901 (SR-MTH-011). The element's own <c>mc:MustUnderstand</c>, which the processed view hides, is kept as well, so that it goes back on the element.
    /// For the elements that no reader of the math reads any attribute of.
    /// </summary>
    /// <param name="state">The state of the read, whose reader is on the element.</param>
    /// <param name="owner">The node of the element.</param>
    /// <returns>The number of attributes kept.</returns>
    internal static int KeepAttributes(MathReadState state, ModelNode owner)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(owner);
        PptxPartReader reader = state.Reader;
        _ = reader.MoveToElement();
        if (!reader.HasAttributes)
        {
            return 0;
        }

        PreservationSink sink = Sink(state);
        sink.Adapter.SetTarget(owner);
        int count = 0;
        MceScope? scope = null;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (string.Equals(reader.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal))
                {
                    continue;
                }

                scope ??= reader.Mce.GetPreservationScope();
                state.ReportUnknownAttribute();
                _ = sink.Adapter.AddAttribute(reader.NamespaceURI, reader.LocalName, reader.Prefix, reader.Value, scope);
                count++;
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        // The element's own mc:MustUnderstand, which the processed view hides, goes back on the element (SR-PPTX-042).
        scope ??= reader.Mce.GetPreservationScope();
        if (scope.MustUnderstand.Count > 0)
        {
            var tokens = new List<string>(scope.MustUnderstand.Count);
            foreach (KeyValuePair<string, string> token in scope.MustUnderstand)
            {
                tokens.Add(token.Key);
            }

            _ = sink.Adapter.AddAttribute(MceNamespace, MustUnderstandName, "mc", string.Join(' ', tokens), scope);
            count++;
        }

        sink.Adapter.SetTarget(sink.Holder);
        return count;
    }

    /// <summary>
    /// Keeps the attributes that the readers do not read of an element that has no node of its own (a property element, the child of one, a row or a text) on the node that holds its
    /// values, each with PS1901 (SR-MTH-011). They carry the name of the element, so that the writer puts them on it again.
    /// </summary>
    /// <param name="state">The state of the read, whose reader is on the element.</param>
    /// <param name="owner">The node.</param>
    /// <param name="allowValue"><see langword="true"/> for the child of a property element, which has <c>m:val</c> and <c>m:alnAt</c>.</param>
    /// <param name="position">The number of elements of the same name in front of it, for one that a node can have more than once.</param>
    internal static void KeepElementAttributes(MathReadState state, ModelNode owner, bool allowValue, int position = 0)
    {
        ArgumentNullException.ThrowIfNull(owner);
        AddAll(owner, ReadElementAttributes(state, allowValue, position));
    }

    /// <summary>Reads the attributes as <see cref="KeepElementAttributes"/> does, for a caller that does not know yet whether the element is one that the model has.</summary>
    /// <param name="state">The state of the read, whose reader is on the element.</param>
    /// <param name="allowValue"><see langword="true"/> for the child of a property element.</param>
    /// <param name="position">The number of elements of the same name in front of it.</param>
    /// <returns>The attributes, or <see langword="null"/> without any.</returns>
    internal static List<PreservedPayload>? ReadElementAttributes(MathReadState state, bool allowValue, int position = 0)
    {
        ArgumentNullException.ThrowIfNull(state);
        PptxPartReader reader = state.Reader;
        _ = reader.MoveToElement();
        if (!reader.HasAttributes)
        {
            return null;
        }

        string element = reader.LocalName;
        List<PreservedPayload>? kept = null;
        MceScope? scope = null;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                string namespaceUri = reader.NamespaceURI;
                if (namespaceUri == XmlnsNamespace || (namespaceUri == XmlNamespace && reader.LocalName == "space"))
                {
                    continue;
                }

                // A value without the namespace is not the value, and is reported as a missing one (PS1907) by the reader of the property.
                if (allowValue && (namespaceUri.Length == 0 || MathReader.IsMathNamespace(namespaceUri)) && reader.LocalName is ValueName or AlignAtName)
                {
                    continue;
                }

                state.ReportUnknownAttribute();
                scope ??= reader.Mce.GetPreservationScope();
                PreservationSink sink = Sink(state);
                PreservedPayload payload = sink.Adapter.AddAttribute(namespaceUri, reader.LocalName, reader.Prefix, reader.Value, scope);
                _ = sink.Holder.Preserved.Remove(payload);
                (kept ??= []).Add(payload.InElement(element, position));
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        return kept;
    }

    /// <summary>Adds payloads to a node.</summary>
    /// <param name="owner">The node.</param>
    /// <param name="payloads">The payloads, or <see langword="null"/>.</param>
    internal static void AddAll(ModelNode owner, List<PreservedPayload>? payloads)
    {
        foreach (PreservedPayload payload in payloads ?? [])
        {
            owner.Preserved.Add(payload);
        }
    }

    /// <summary>
    /// Adds the elements that a matrix did not model to it, at the positions of the final grid: an element between rows in front of the first cell of the row that follows, and an
    /// element of a row behind the cell in front of it, or in front of the first cell of the row.
    /// </summary>
    /// <param name="matrix">The matrix, whose grid is final.</param>
    /// <param name="kept">The elements, in document order.</param>
    internal static void PlaceGridContent(EquationMatrix matrix, List<GridKept> kept)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(kept);
        int columns = matrix.ColumnCount;
        foreach (GridKept item in kept)
        {
            long first = (long)item.Row * columns;
            PreservedAnchor anchor = item.Cells > 0
                ? PreservedAnchor.AfterChild((int)Math.Min(first + item.Cells - 1, (long)matrix.RowCount * columns - 1))
                : PreservedAnchor.BeforeChild((int)Math.Min(first, (long)matrix.RowCount * columns));
            matrix.Preserved.Add(item.Payload.WithAnchor(anchor));
        }
    }

    private static PreservationSink Sink(MathReadState state)
    {
        return state.Preservation ??= new PreservationSink(state);
    }

    /// <summary>The adapter of one read, and the node that it adds payloads to when the caller places them itself.</summary>
    internal sealed class PreservationSink
    {
        internal PreservationSink(MathReadState state)
        {
            Holder = new EquationZone();
            Adapter = new McePreservationAdapter(state.Reader.Mce, Holder, state.Context.Scope, state.Reader.PartName);
        }

        internal McePreservationAdapter Adapter { get; }

        internal EquationZone Holder { get; }
    }
}
