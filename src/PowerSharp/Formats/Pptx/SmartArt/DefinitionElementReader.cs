// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// One element of a definition part while it is read: its attributes, and what it keeps only to be written back. Unknown
/// attributes and children, the extension lists and the content that markup compatibility leaves out go to the preservation data of the
/// element they stand in (FR-SMA-075, SR-SMA-063).
/// </summary>
internal sealed class DefinitionElementReader
{
    internal const string DiagramNamespace = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly Holder s_nothing = new();
    private static readonly Func<ReadOnlySpan<string>, string, string, bool> s_isKnown = static (names, namespaceUri, localName) =>
        (namespaceUri.Length == 0 && names.Contains(localName)) || (namespaceUri == RelationshipsNamespace && localName == "blip");

    private readonly Holder _holder;
    private readonly PartState _part;
    private readonly PreservedXmlRecorder.FrameScope? _frame;
    private Dictionary<string, string>? _raw;
    private List<string>? _wrapped;

    private DefinitionElementReader(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, Holder holder, PartState part, bool enter)
    {
        _part = part;
        Context = context;
        Reader = reader;
        Recorder = recorder;
        _holder = holder;
        _frame = enter ? recorder.Enter(holder) : null;
    }

    public PptxReadContext Context { get; }

    public PptxPartReader Reader { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets the values that the model cannot express, and declared defaults, keyed by attribute.</summary>
    public IDictionary<string, string> Raw => _raw ??= new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Gets the limit that the part breaks, or <see langword="null"/>. What was read of the part is incomplete then.</summary>
    public DiagramLimit? Limit => _part.Broken;

    /// <summary>Checks the nesting of the layout elements (spec 18 section 8.3); the root layout node is the first level.</summary>
    /// <returns><see langword="false"/> when the element the reader is on is too deep, so that its children must not be read.</returns>
    public bool TryNest()
    {
        int most = Context.Scope.Limits.SmartArtMaxDefinitionDepth;
        if (Reader.Depth > most)
        {
            _part.Broken = new DiagramLimit(nameof(ResourceLimits.SmartArtMaxDefinitionDepth), most);
        }

        return _part.Broken is null;
    }

    /// <summary>Starts the root element; the recorder attaches to the reader, so call it before the first node is read.</summary>
    /// <param name="context">The context.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="lists">Has the constraint lists that were taken out of the part, or <see langword="null"/>.</param>
    /// <returns>The reader of the root element.</returns>
    public static DefinitionElementReader Root(PptxReadContext context, PptxPartReader reader, ConstraintListCutter? lists = null)
    {
        var holder = new Holder();
        return new DefinitionElementReader(context, reader, new PreservedXmlRecorder(reader, holder, context.Scope), holder, new PartState { Lists = lists }, enter: false);
    }

    /// <summary>Moves to the root element of a definition.</summary>
    /// <returns><see langword="false"/> when the root is another element.</returns>
    public bool TryStart(string localName)
    {
        if (Reader.MoveToContent() == XmlNodeType.Element && Reader.NamespaceURI == DiagramNamespace && Reader.LocalName == localName)
        {
            return true;
        }

        Recorder.Complete();
        return false;
    }

    /// <summary>Ends the root element: reads the rest of the part, where damage counts as well, and returns what the root keeps.</summary>
    public DefinitionPreservation CloseRoot()
    {
        while (Reader.Read())
        {
        }

        DefinitionPreservation kept = Close();
        Recorder.Complete();
        return kept;
    }

    /// <summary>Starts the element that the reader is on and keeps the attributes that are not <paramref name="known"/>.</summary>
    public DefinitionElementReader Child(params ReadOnlySpan<string> known)
    {
        if (Reader.IsEmptyElement && Recorder.HasNothingToKeep(known, s_isKnown))
        {
            // Nothing of it can be preserved, like of nearly every constraint.
            return new DefinitionElementReader(Context, Reader, Recorder, s_nothing, _part, enter: false);
        }

        var element = new DefinitionElementReader(Context, Reader, Recorder, new Holder(), _part, enter: true);
        element.Attributes(known);
        return element;
    }

    /// <summary>Keeps the attributes of the element the reader is on that are not <paramref name="known"/>; <c>r:blip</c> is always known.</summary>
    public void Attributes(params ReadOnlySpan<string> known)
    {
        _ = Recorder.RecordUnknown(known, s_isKnown);
    }

    /// <summary>Visits the children of the element the reader is on. A child that <paramref name="visit"/> does not read is preserved.</summary>
    public void Children(Func<string, bool> visit)
    {
        Visit(visit, static (visit, namespaceUri, name) => namespaceUri == DiagramNamespace && visit(name));
    }

    /// <summary>Visits the children of the element the reader is on, whatever their namespace. A child that <paramref name="visit"/> does not read is preserved.</summary>
    public void ChildrenOfAny(Func<string, string, bool> visit)
    {
        Visit(visit, static (visit, namespaceUri, name) => visit(namespaceUri, name));
    }

    private void Visit<TState>(TState state, Func<TState, string, string, bool> visit)
    {
        if (Reader.IsEmptyElement)
        {
            return;
        }

        string namespaceUri = Reader.NamespaceURI;
        string localName = Reader.LocalName;
        int depth = Reader.Depth;
        List<(string NamespaceUri, string Name)>? read = null;
        for (int index = 0; FillReader.NextChild(Reader, depth); index++)
        {
            (string NamespaceUri, string Name) child = (Reader.NamespaceURI, Reader.LocalName);
            if (visit(state, child.NamespaceUri, child.Name))
            {
                read ??= [];
                if (!read.Contains(child))
                {
                    read.Add(child);
                }
            }
            else if (read is not null && read.Contains(child))
            {
                // One that is allowed once: the writer puts what was read in the order of the schema, where a second one that was kept could stand in front of the first.
                Reader.Report(DiagnosticDescriptors.DuplicateElementDropped, default, string.Concat("PS2123:", child.Name));
                _ = Reader.ReadRawElement(out _);
            }
            else
            {
                Recorder.OnUnhandledChild(
                    new PptxUnhandledChild(PartKind.DiagramLayout, namespaceUri, localName, Reader.NamespaceURI, Reader.LocalName, index, 0), Reader);
            }
        }
    }

    /// <summary>
    /// Reads a child element that has no object of its own, such as <c>catLst</c>: what is unknown in it goes to this element, with the path of the child and the number of
    /// its children in front that were read (<see cref="ValueElementContent"/>).
    /// </summary>
    /// <param name="path">The path of the child in this element.</param>
    /// <param name="visit">Reads a child of the diagram namespace.</param>
    /// <param name="known">The attributes that are read.</param>
    public void Wrapped(string path, Func<string, bool> visit, params string[] known)
    {
        WrappedOfAny(path, (namespaceUri, name) => namespaceUri == DiagramNamespace && visit(name), known);
    }

    /// <summary>Does what <see cref="Wrapped"/> does for children of any namespace.</summary>
    public void WrappedOfAny(string path, Func<string, string, bool> visit, params string[] known)
    {
        (_wrapped ??= []).Add(path);
        ValueElementContent.ReadAttributes(Recorder, path, known);
        if (Reader.IsEmptyElement)
        {
            return;
        }

        int depth = Reader.Depth;
        int position = 0;
        while (FillReader.NextChild(Reader, depth))
        {
            if (visit(Reader.NamespaceURI, Reader.LocalName))
            {
                position++;
            }
            else
            {
                ValueElementContent.ReadChild(Recorder, path, position);
            }
        }
    }

    /// <summary>
    /// Keeps the unknown attributes of a child element of DrawingML content, such as <c>dgm:sp3d</c>, whose content another reader reads next.
    /// </summary>
    public void WrappedAttributes(string path, params string[] known)
    {
        ValueElementContent.ReadAttributes(Recorder, path, known);
        _ = Reader.MoveToElement();
    }

    /// <summary>Reads an element with attributes only: its unknown content goes to its own preservation data.</summary>
    public void Leaf()
    {
        Children(static _ => false);
    }

    public string? Text(string name)
    {
        // The definitions of the library repeat the same few values thousands of times (NFR-SMA-005).
        return Reader.GetAttribute(name) is { } value ? _part.Share(value) : null;
    }

    /// <summary>Returns a string attribute whose schema default is the empty string.</summary>
    public string? Optional(string name)
    {
        string? value = Reader.GetAttribute(name);
        if (value is { Length: 0 })
        {
            Raw[name] = value;
        }

        return string.IsNullOrEmpty(value) ? null : _part.Share(value);
    }

    public TEnum Token<TEnum>(string name, TEnum absent, string? key = null)
        where TEnum : unmanaged, Enum
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        TEnum value = DiagramTokens.Parse<TEnum>(text);
        if (!IsKnown(value) || EqualityComparer<TEnum>.Default.Equals(value, absent))
        {
            Raw[key ?? name] = text;
        }

        return value;
    }

    /// <summary>Reads a token that the model expresses; an unknown one and a declared default have to be kept.</summary>
    /// <param name="text">The token.</param>
    /// <param name="value">The value of an absent attribute; receives the value.</param>
    internal static bool TryToken<TEnum>(string text, ref TEnum value)
        where TEnum : unmanaged, Enum
    {
        TEnum absent = value;
        value = DiagramTokens.Parse<TEnum>(text);
        return IsKnown(value) && !EqualityComparer<TEnum>.Default.Equals(value, absent);
    }

    /// <summary>Reads a number that the model expresses; text that is no number and a declared default have to be kept.</summary>
    /// <param name="text">The number.</param>
    /// <param name="value">The value of an absent attribute; receives the value.</param>
    internal static bool TryNumber(string text, ref double value)
    {
        double absent = value;
        return DiagramTokens.TryParseDouble(text, out value) && !value.Equals(absent);
    }

    /// <summary>Reads a name; an empty one has to be kept.</summary>
    /// <param name="text">The name.</param>
    /// <param name="value">Receives the name.</param>
    internal bool TryName(string text, ref string? value)
    {
        value = text.Length > 0 ? _part.Share(text) : null;
        return value is not null;
    }

    public bool Boolean(string name, bool absent, string? key = null)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseBoolean(text, out bool value) && value != absent)
        {
            return value;
        }

        Raw[key ?? name] = text;
        return absent;
    }

    public int Integer(string name, int absent, string? key = null)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseInteger(text, out int value) && value != absent)
        {
            return value;
        }

        Raw[key ?? name] = text;
        return absent;
    }

    public uint Unsigned(string name, uint absent)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (uint.TryParse(text.AsSpan().Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint value) && value != absent)
        {
            return value;
        }

        Raw[name] = text;
        return absent;
    }

    public double Number(string name, double absent)
    {
        string? text = Reader.GetAttribute(name);
        if (text is null)
        {
            return absent;
        }

        if (DiagramTokens.TryParseDouble(text, out double value) && !value.Equals(absent))
        {
            return value;
        }

        Raw[name] = text;
        return absent;
    }

    /// <summary>
    /// Returns the first constraint of the part that is equal. The lists for other numbers of nodes and for the reversed direction repeat many, and a constraint does
    /// not change, so the definitions of the library take less memory (NFR-SMA-005).
    /// </summary>
    public Constraint Share(Constraint constraint)
    {
        return _part.Share(constraint);
    }

    /// <summary>Returns the first color of the part that is equal: the lists of a color definition repeat a few colors for some fifty labels (NFR-SMA-005).</summary>
    public ColorSpec Share(ColorSpec color)
    {
        return _part.Share(color);
    }

    /// <summary>Returns the first list of the part with the same colors, which <see cref="Share(ColorSpec)"/> returned; a list that keeps something of its own stays as it is.</summary>
    public ColorList Share(ColorList list)
    {
        return ReferenceEquals(list.Preservation, DefinitionPreservation.None) ? _part.Share(list) : list;
    }

    /// <summary>Gets the constraints of the list that the reader is on, when they were taken out of the part; call it once for each list, in document order.</summary>
    public IReadOnlyList<Constraint>? CutConstraints()
    {
        return _part.Lists?.Next();
    }

    /// <summary>Gets the iteration attributes that the part had so far, by their text: axis, ptType, hideLastTrans, st, cnt and step. Equal ones share their lists (NFR-SMA-005).</summary>
    public Dictionary<(string? Axis, string? PointType, string? HideLastTransition, string? Start, string? Count, string? Step), Iteration> Iterations => _part.Iterations;

    /// <summary>Ends the element, after its children, and returns what it keeps.</summary>
    public DefinitionPreservation Close()
    {
        _frame?.Dispose();
        return _holder.HasPreserved || _raw is { Count: > 0 }
            ? new DefinitionPreservation(_holder.HasPreserved ? _holder.Preserved : null, _raw) { Wrappers = _wrapped ?? [] }
            : _wrapped is null ? DefinitionPreservation.None
            : _wrapped is [var path] ? _part.ShareWrapper(path)
            : new DefinitionPreservation { Wrappers = _wrapped };
    }

    private static bool IsKnown<TEnum>(TEnum value)
        where TEnum : unmanaged, Enum
    {
        // Unknown is the member after the last token.
        return System.Runtime.CompilerServices.Unsafe.As<TEnum, int>(ref value) < DiagramTokens.Tokens<TEnum>().Count;
    }

    // One for all elements of a part.
    private sealed class PartState
    {
        private readonly HashSet<string> _texts = new(StringComparer.Ordinal);
        private readonly HashSet<Constraint> _constraints = [];
        private readonly Dictionary<string, DefinitionPreservation> _wrappers = new(StringComparer.Ordinal);

        private readonly HashSet<ColorSpec> _colors = [];
        private readonly HashSet<ColorList> _colorLists = new(new SameColors());

        public DiagramLimit? Broken { get; set; }

        public ConstraintListCutter? Lists { get; init; }

        public Dictionary<(string? Axis, string? PointType, string? HideLastTransition, string? Start, string? Count, string? Step), Iteration> Iterations { get; } = [];

        public string Share(string text)
        {
            return Share(_texts, text);
        }

        public Constraint Share(Constraint constraint)
        {
            return Share(_constraints, constraint);
        }

        public ColorSpec Share(ColorSpec color)
        {
            return Share(_colors, color);
        }

        public ColorList Share(ColorList list)
        {
            return Share(_colorLists, list);
        }

        // Nearly every shape of a definition has a list of adjustments, and nothing else to keep (NFR-SMA-005).
        public DefinitionPreservation ShareWrapper(string path)
        {
            if (!_wrappers.TryGetValue(path, out DefinitionPreservation? known))
            {
                _wrappers.Add(path, known = new DefinitionPreservation { Wrappers = [path] });
            }

            return known;
        }

        private static T Share<T>(HashSet<T> known, T value)
        {
            if (known.TryGetValue(value, out T? first))
            {
                return first;
            }

            _ = known.Add(value);
            return value;
        }
    }

    // The colors are shared already, so the same object is the same color.
    private sealed class SameColors : IEqualityComparer<ColorList>
    {
        public bool Equals(ColorList? x, ColorList? y)
        {
            if (x is null || y is null || x.Method != y.Method || x.HueDirection != y.HueDirection || x.Colors.Count != y.Colors.Count)
            {
                return ReferenceEquals(x, y);
            }

            for (int i = 0; i < x.Colors.Count; i++)
            {
                if (!ReferenceEquals(x.Colors[i], y.Colors[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode(ColorList obj)
        {
            var hash = new HashCode();
            hash.Add((int)obj.Method);
            hash.Add((int)obj.HueDirection);
            for (int i = 0; i < obj.Colors.Count; i++)
            {
                hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Colors[i]));
            }

            return hash.ToHashCode();
        }
    }

    // Takes the payloads of one element from the recorder; the model keeps them as plain data.
    private sealed class Holder : ModelNode;
}
