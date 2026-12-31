// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The wrapping reader of the safe XML reader stack (spec 06 section 6.15, FR-PKG-441, FR-PKG-523): it enforces
/// <see cref="ResourceLimits.MaxXmlDepth"/>, <see cref="ResourceLimits.MaxXmlAttributesPerElement"/>,
/// <see cref="ResourceLimits.MaxXmlNameLength"/> and <see cref="ResourceLimits.MaxXmlAttributeValueLength"/> on every element, and
/// checks the operation's cancellation every 1,024 nodes. It lists the namespace declarations in scope as the wrapped reader does, so that
/// the markup-compatibility reader can capture <c>mc:AlternateContent</c> with them.
/// </summary>
/// <remarks>
/// <para>
/// The limits are checked when <see cref="Read"/> moves to an element (and to a processing instruction, whose target is a name).
/// The depth of an element is its nesting level, 1 for the root. Every attribute counts, namespace declarations included; a name is
/// counted with its prefix. A failure reports PS0511 through the operation's diagnostics and throws
/// <see cref="ResourceLimitExceededException"/>, with the part name, line and column of the offending node.
/// </para>
/// <para>
/// When the wrapped reader fails on a character that XML 1.0 forbids, <see cref="Read"/> and <see cref="Value"/> ask the <see cref="InvalidCharacterRecovery"/>
/// for a reader over the part with those characters replaced (FR-PKG-444) and goes on with it, so that the consumer sees one reader that
/// did not fail. The recovered reader has to stand on a node that agrees with the last node the consumer saw (its depth and, for an element
/// or an end element, its name); a part that reads as other nodes the second time ends in a <see cref="CorruptDocumentException"/> too, so
/// that the sequence of nodes never repeats or skips a node. Without recovery the failure is a <see cref="CorruptDocumentException"/>. Other
/// XML errors pass as they are. An <see cref="ArgumentException"/> (an <see cref="ArgumentOutOfRangeException"/> or a
/// <see cref="DecoderFallbackException"/>) that the framework reader raises on a damaged part, in <see cref="Read"/>, <see cref="Value"/> or
/// <see cref="ReadValueChunk"/>, becomes an <see cref="XmlException"/> with that exception as its cause, so a damaged part never ends in a raw
/// framework exception.
/// </para>
/// <para>
/// <see cref="ReadOuterXml"/> does the same for the exceptions of the framework writer that makes the copy, which refuses reserved names that the
/// framework reader accepts.
/// </para>
/// <para>
/// Every other member forwards to the wrapped reader. The movement helpers of <see cref="XmlReader"/> (<c>Skip</c>, <c>ReadSubtree</c>,
/// <c>ReadElementContentAsString</c> and the others) are not overridden, so they move through <see cref="Read"/> and are checked too.
/// </para>
/// </remarks>
internal sealed class LimitedXmlReader : XmlReader, IXmlLineInfo, IXmlNamespaceResolver
{
    private const int ChunkSize = 256;

    private readonly InvalidCharacterRecovery? _recovery;
    private readonly IDisposable? _input;
    private readonly IDisposable? _buffer;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly string? _partName;
    private readonly int _maxDepth;
    private readonly long _maxAttributes;
    private readonly long _maxNameLength;
    private readonly long _maxAttributeValueLength;
    private XmlReader _inner;
    private char[]? _chunk;
    private long _nodes;
    private XmlNodeType _lastType;
    private int _lastDepth;
    private string _lastLocalName = string.Empty;
    private bool _recovered;
    private CancellationCheckpoint _checkpoint;

    // The tap for base64 content, and what its use hides from the framework reader: the lines that it did not see, and the characters of the line that it takes for the line _shiftedLine.
    private Base64TapStream? _tap;
    private int _hiddenLines;
    private int _hiddenColumns;
    private int _shiftedLine = -1;
    private (int Line, int Position) _tapStart;
    private int _tapColumn;
    private bool _tapInUse;
    private bool _tapAfterReturn;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The reader to wrap; this reader disposes it.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that failures name, or <see langword="null"/>.</param>
    /// <param name="recovery">The recovery from forbidden characters, which this reader disposes, or <see langword="null"/> for none.</param>
    /// <param name="input">What the wrapped reader reads from, which this reader disposes after the wrapped reader (a pooled buffer goes back to its pool), or <see langword="null"/> for none.</param>
    /// <param name="buffer">What the text is read from, which is given back when the reader is closed, or <see langword="null"/>.</param>
    /// <param name="tap">The tap for base64 content that <paramref name="inner"/> reads through, or <see langword="null"/>; disposed with the reader.</param>
    public LimitedXmlReader(XmlReader inner, OperationScope scope, string? partName, InvalidCharacterRecovery? recovery = null, IDisposable? input = null, IDisposable? buffer = null, Base64TapStream? tap = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(scope);
        _inner = inner;
        _recovery = recovery;
        _input = input;
        _buffer = buffer;
        _tap = tap;
        _diagnostics = scope.Diagnostics;
        _partName = partName;
        ResourceLimits limits = scope.Limits;
        _maxDepth = limits.MaxXmlDepth;
        _maxAttributes = limits.MaxXmlAttributesPerElement;
        _maxNameLength = limits.MaxXmlNameLength;
        _maxAttributeValueLength = limits.MaxXmlAttributeValueLength;
        _checkpoint = scope.CreateCheckpoint(CancellationCheckpoint.DefaultInterval);
    }

    /// <inheritdoc />
    public override int AttributeCount => _inner.AttributeCount;

    /// <inheritdoc />
    public override string BaseURI => _inner.BaseURI;

    /// <inheritdoc />
    public override bool CanResolveEntity => _inner.CanResolveEntity;

    /// <summary>
    /// Gets a value indicating whether <see cref="ReadValueChunk"/> works, which it does as long as the wrapped reader supports it (the
    /// framework's text reader does). A consumer that reads a very long text node, such as the base64 content of a flat OpenDocument file,
    /// reads it in chunks through this member and never builds the whole value as a string.
    /// </summary>
    public override bool CanReadValueChunk => _inner.CanReadValueChunk;

    /// <inheritdoc />
    public override int Depth => _inner.Depth;

    /// <inheritdoc />
    public override bool EOF => _inner.EOF;

    /// <inheritdoc />
    public override bool HasValue => _inner.HasValue;

    /// <inheritdoc />
    public override bool IsDefault => _inner.IsDefault;

    /// <inheritdoc />
    public override bool IsEmptyElement => _inner.IsEmptyElement;

    /// <inheritdoc />
    public override string LocalName => _inner.LocalName;

    /// <inheritdoc />
    public override string Name => _inner.Name;

    /// <inheritdoc />
    public override string NamespaceURI => _inner.NamespaceURI;

    /// <inheritdoc />
    public override XmlNameTable NameTable => _inner.NameTable;

    /// <inheritdoc />
    public override XmlNodeType NodeType => _inner.NodeType;

    /// <inheritdoc />
    public override string Prefix => _inner.Prefix;

    /// <inheritdoc />
    public override char QuoteChar => _inner.QuoteChar;

    /// <inheritdoc />
    public override ReadState ReadState => _inner.ReadState;

    /// <inheritdoc />
    public override XmlReaderSettings? Settings => _inner.Settings;

    /// <inheritdoc />
    public override string Value
    {
        get
        {
            // A long text node is parsed lazily, so its forbidden characters can surface here and not in Read.
            while (true)
            {
                try
                {
                    return _inner.Value;
                }
                catch (XmlException exception) when (InvalidCharacterRecovery.IsInvalidCharacterError(exception))
                {
                    Recover(Shift(exception));
                }
                catch (XmlException exception) when (_shiftedLine >= 0)
                {
                    throw Shift(exception);
                }
                catch (ArgumentException exception)
                {
                    throw Malformed(exception);
                }
            }
        }
    }

    /// <inheritdoc />
    public override string XmlLang => _inner.XmlLang;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _inner.XmlSpace;

    /// <inheritdoc />
    public int LineNumber => _inner is IXmlLineInfo info ? CurrentPosition(info).Line : 0;

    /// <inheritdoc />
    public int LinePosition => _inner is IXmlLineInfo info ? CurrentPosition(info).Position : 0;

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return _inner is IXmlLineInfo info && info.HasLineInfo();
    }

    /// <inheritdoc />
    public override bool Read()
    {
        if (_tapInUse)
        {
            EndTap();
        }

        if (!ReadInner())
        {
            _recovery?.Complete();
            return false;
        }

        _nodes++;
        _lastType = _inner.NodeType;
        _lastDepth = _inner.Depth;
        _lastLocalName = _inner.LocalName;
        _checkpoint.Tick();
        switch (_inner.NodeType)
        {
            case XmlNodeType.Element:
                CheckElement();
                break;
            case XmlNodeType.ProcessingInstruction:
                CheckName(_inner.Name.Length);
                break;
            default:
                break;
        }

        return true;
    }

    /// <inheritdoc />
    public override void Close()
    {
        _inner.Close();
        _tap?.Dispose();
        _recovery?.Complete();
        _recovery?.Dispose();
        _input?.Dispose();
        _buffer?.Dispose();
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        return _inner.GetAttribute(i);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        return _inner.GetAttribute(name);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        return _inner.GetAttribute(name, namespaceURI);
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        return _inner.LookupNamespace(prefix);
    }

    /// <inheritdoc />
    public IDictionary<string, string> GetNamespacesInScope(XmlNamespaceScope scope)
    {
        return _inner is IXmlNamespaceResolver resolver ? resolver.GetNamespacesInScope(scope) : new Dictionary<string, string>();
    }

    /// <inheritdoc />
    public string? LookupPrefix(string namespaceName)
    {
        return _inner is IXmlNamespaceResolver resolver ? resolver.LookupPrefix(namespaceName) : null;
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        _inner.MoveToAttribute(i);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        return _inner.MoveToAttribute(name);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        return _inner.MoveToAttribute(name, ns);
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        return _inner.MoveToElement();
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        return _inner.MoveToFirstAttribute();
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        return _inner.MoveToNextAttribute();
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        return _inner.ReadAttributeValue();
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        _inner.ResolveEntity();
    }

    /// <summary>
    /// Reads the value of the current text node in pieces. The call goes straight to the wrapped reader: a forbidden character in the part
    /// is not recovered here, because a recovered reader would start the node again and the pieces that were handed out are gone; the
    /// <see cref="XmlException"/> reaches the consumer.
    /// </summary>
    /// <param name="buffer">The array that receives the characters.</param>
    /// <param name="index">The position in <paramref name="buffer"/> where the characters start.</param>
    /// <param name="count">The most characters to read.</param>
    /// <returns>The number of characters read; 0 at the end of the value.</returns>
    public override int ReadValueChunk(char[] buffer, int index, int count)
    {
        try
        {
            return _inner.ReadValueChunk(buffer, index, count);
        }
        catch (XmlException exception) when (_shiftedLine >= 0)
        {
            throw Shift(exception);
        }
        catch (ArgumentException exception) when (ArgumentsAreValid(buffer, index, count))
        {
            // The arguments are the caller's and checked here, so an ArgumentException with valid arguments comes from the damaged part.
            throw Malformed(exception);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The framework reader lets names through that Namespaces in XML reserves (an element named <c>xmlns:x</c>), and the framework writer that makes the copy refuses them with an
    /// <see cref="ArgumentException"/> or an <see cref="InvalidOperationException"/>. The part is malformed then, and the consumer gets the <see cref="XmlException"/> of a malformed part.
    /// </remarks>
    public override string ReadOuterXml()
    {
        try
        {
            return base.ReadOuterXml();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            throw Malformed(exception);
        }
    }

    /// <summary>
    /// Gives the next piece of the base64 content of the element that the reader is on, past the framework reader; see <see cref="SafeXml.ReadBase64"/>.
    /// </summary>
    /// <param name="maxBytes">The most bytes to give.</param>
    /// <returns>The characters as bytes, valid until the next call of the reader; empty when the reader has to give the rest.</returns>
    internal ReadOnlySpan<byte> TakeBase64(int maxBytes)
    {
        if (_tap is not { } tap || (!_tapInUse && !(tap.IsOpen && _inner.NodeType == XmlNodeType.Element && !_inner.IsEmptyElement && _inner is IXmlLineInfo)))
        {
            return default;
        }

        ReadOnlySpan<byte> piece = tap.Take(maxBytes);
        if (!_tapInUse)
        {
            if (piece.IsEmpty)
            {
                return piece;
            }

            // The framework reader stands behind the '>' of the start tag, which has no attributes; its position is that of the name.
            var info = (IXmlLineInfo)_inner;
            _tapStart = Shift(info.LineNumber, info.LinePosition);
            _tapStart.Position += NameLength() + 1;
            _tapInUse = true;
            _tapColumn = info.LinePosition + NameLength() + 1;
            _tapAfterReturn = false;
            if (_shiftedLine != info.LineNumber)
            {
                _shiftedLine = info.LineNumber;
                _hiddenColumns = 0;
            }

            // A recovered reader reads the text node that the framework reader never sees.
            _nodes++;
            _lastType = XmlNodeType.Text;
            _lastDepth++;
        }

        Hide(piece);
        return piece;
    }

    // The framework reader goes on. When the text does not end where the tap was left, the rest of it is a text node of the framework reader: the same node, which is counted when it is read.
    private void EndTap()
    {
        _tapInUse = false;
        if (_tap is { } tap && !tap.IsAtTag())
        {
            _nodes--;
            _lastType = XmlNodeType.Element;
            _lastDepth--;
        }
    }

    // The position of the current node. While the tap is in use that is the text node, which begins behind the start tag.
    private (int Line, int Position) CurrentPosition(IXmlLineInfo info)
    {
        return _tapInUse ? _tapStart : Shift(info.LineNumber, info.LinePosition);
    }

    // Counts the lines and the characters of a piece as the framework reader does: a line ends with a line feed, or with a carriage return that none follows.
    private void Hide(ReadOnlySpan<byte> piece)
    {
        if (piece.IsEmpty)
        {
            return;
        }

        int last = piece.LastIndexOfAny((byte)'\n', (byte)'\r');
        if (last < 0)
        {
            _hiddenColumns += piece.Length;
            _tapAfterReturn = false;
            return;
        }

        int lines = piece.Count((byte)'\n');
        if (piece.Contains((byte)'\r'))
        {
            lines += piece.Count((byte)'\r') - piece.Count("\r\n"u8);
        }

        if (_tapAfterReturn && piece[0] == (byte)'\n')
        {
            lines--;
        }

        _hiddenLines += lines;
        _hiddenColumns = piece.Length - last - _tapColumn;
        _tapAfterReturn = piece[^1] == (byte)'\r';
    }

    // The position in the document for a position that the framework reader gives.
    private (int Line, int Position) Shift(int line, int position)
    {
        if (_shiftedLine < 0)
        {
            return (line, position);
        }

        // The reader only goes on, so nobody asks for a position in front of the content on the line of the last one.
        return (line + _hiddenLines, line == _shiftedLine ? position + _hiddenColumns : position);
    }

    // The same for the position in an exception of the framework reader.
    private XmlException Shift(XmlException exception)
    {
        if (_shiftedLine < 0 || exception.LineNumber <= 0)
        {
            return exception;
        }

        (int line, int position) = Shift(exception.LineNumber, exception.LinePosition);
        string message = exception.Message;
        int end = message.LastIndexOf(" Line ", StringComparison.Ordinal);
        return new XmlException(end < 0 ? message : message[..end], exception, line, position);
    }

    private static bool ArgumentsAreValid(char[]? buffer, int index, int count)
    {
        return buffer is not null && index >= 0 && count >= 0 && index <= buffer.Length - count;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            _tap?.Dispose();
            _recovery?.Complete();
            _recovery?.Dispose();
            _input?.Dispose();
            _buffer?.Dispose();
        }

        base.Dispose(disposing);
    }

    // Reads the next node of the wrapped reader. A forbidden character makes it swap the wrapped reader for the recovered one once; with
    // no recovery left it fails with CorruptDocumentException.
    private bool ReadInner()
    {
        while (true)
        {
            try
            {
                return _inner.Read();
            }
            catch (XmlException exception) when (InvalidCharacterRecovery.IsInvalidCharacterError(exception))
            {
                Recover(Shift(exception));
            }
            catch (XmlException exception) when (_shiftedLine >= 0)
            {
                throw Shift(exception);
            }
            catch (ArgumentException exception)
            {
                throw Malformed(exception);
            }
        }
    }

    // The framework reader fails with an ArgumentException (an ArgumentOutOfRangeException from its encoding switch on a damaged declaration,
    // a DecoderFallbackException from a decoder that refuses bytes) for some damaged parts instead of the XmlException that it means for them.
    // Only the calls into the framework reader are guarded, so a defect of this library is never taken for a damaged part. The consumer gets the
    // XmlException that every other malformed part gives, with the framework's exception as the cause and the position that the reader reached.
    private XmlException Malformed(Exception cause)
    {
        int line = 0;
        int position = 0;
        if (_inner is IXmlLineInfo { } info && info.HasLineInfo())
        {
            (line, position) = Shift(info.LineNumber, info.LinePosition);
        }

        string part = _partName is null ? "The XML part" : "The XML part " + _partName;
        return new XmlException(part + " is malformed: the XML reader failed with " + cause.GetType().Name + ".", cause, line, position);
    }

    // Swaps the wrapped reader for the recovered one, positioned on the node that is current, or fails with CorruptDocumentException. The
    // consumer has seen the nodes up to the current one, so the recovered reader has to stand on a node that agrees with it; a part that
    // reads as other nodes the second time (a source that changed between the two opens, an encoding that the two readers decode differently)
    // would otherwise continue from the wrong place and give a node sequence that does not nest.
    private void Recover(XmlException exception)
    {
        XmlReader? replacement = _recovered ? null : _recovery?.Recover(exception, _nodes);
        bool diverged = false;
        if (replacement is not null && _nodes > 0 && !StandsOnLastNode(replacement))
        {
            replacement.Dispose();
            replacement = null;
            diverged = true;
        }

        if (replacement is null)
        {
            if (_nodes == 0 && exception is { LineNumber: 1, LinePosition: 1 })
            {
                // The part does not even begin as XML: it is malformed, not a document with a bad character.
                throw exception;
            }

            InvalidCharacterRecovery.ThrowCorrupt(_diagnostics, _partName, exception, recoveryAttempted: diverged || (_recovery is not null && _recovered));
        }

        _recovered = true;
        XmlReader failed = _inner;
        _inner = replacement;
        failed.Dispose();

        // The recovered reader has read the document itself, whole.
        _tap?.Dispose();
        _tap = null;
        _shiftedLine = -1;
    }

    // Tells whether a recovered reader stands where the consumer is: at the depth of the last node, on an element or end element of the same
    // name when that node was one, and on a node of character data or markup other than elements when it was not. Text, white space and CDATA are
    // alike here, because replacing a forbidden character can turn white space into text.
    private bool StandsOnLastNode(XmlReader replacement)
    {
        if (replacement.Depth != _lastDepth)
        {
            return false;
        }

        XmlNodeType type = replacement.NodeType;
        if (_lastType is XmlNodeType.Element or XmlNodeType.EndElement)
        {
            return type == _lastType && string.Equals(replacement.LocalName, _lastLocalName, StringComparison.Ordinal);
        }

        return type is not (XmlNodeType.Element or XmlNodeType.EndElement);
    }

    private void CheckElement()
    {
        int depth = _inner.Depth + 1;
        if (depth > _maxDepth)
        {
            Fail(LimitIds.MaxXmlDepth, _maxDepth, depth);
        }

        CheckName(NameLength());
        int count = _inner.AttributeCount;
        if (count == 0)
        {
            return;
        }

        if (count > _maxAttributes)
        {
            Fail(LimitIds.MaxXmlAttributesPerElement, _maxAttributes, count);
        }

        for (int i = 0; i < count; i++)
        {
            _inner.MoveToAttribute(i);
            CheckName(NameLength());
            long length = ValueLength();
            if (length > _maxAttributeValueLength)
            {
                Fail(LimitIds.MaxXmlAttributeValueLength, _maxAttributeValueLength, length);
            }
        }

        _ = _inner.MoveToElement();
    }

    // The length of the value of the attribute that the wrapped reader is on. Asking for the value would make a string of every attribute of a part, whether somebody reads it or not.
    private long ValueLength()
    {
        if (!_inner.CanReadValueChunk)
        {
            return _inner.Value.Length;
        }

        _chunk ??= new char[ChunkSize];
        long length = 0;
        for (int read = ChunkSize; read == ChunkSize;)
        {
            read = _inner.ReadValueChunk(_chunk, 0, ChunkSize);
            length += read;
        }

        return length;
    }

    // The length of the qualified name of an element or attribute. Asking for the name itself would make a string for every element of a part.
    private int NameLength()
    {
        int prefix = _inner.Prefix.Length;
        return (prefix == 0 ? 0 : prefix + 1) + _inner.LocalName.Length;
    }

    private void CheckName(int length)
    {
        if (length > _maxNameLength)
        {
            Fail(LimitIds.MaxXmlNameLength, _maxNameLength, length);
        }
    }

    [DoesNotReturn]
    private void Fail(LimitId id, long configured, long observed)
    {
        bool hasLine = HasLineInfo();
        var location = new DiagnosticLocation(
            PartName: _partName,
            Line: hasLine ? LineNumber : null,
            Column: hasLine ? LinePosition : null);
        _diagnostics.ThrowLimitExceeded(id, configured, observed, location);
    }
}
