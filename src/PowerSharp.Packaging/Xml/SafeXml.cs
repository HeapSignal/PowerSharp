// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.ComponentModel;
using System.IO;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The factories of every <see cref="XmlReader"/> and <see cref="XmlWriter"/> that PowerSharp uses on document parts (spec 06 section 3.6
/// and section 6.15, FR-PKG-440 to FR-PKG-448, FR-PKG-523).
/// </summary>
/// <remarks>
/// <para>
/// A reader is the bottom of the XML reader stack of spec 06 section 6.15. From the bottom: the part stream, a byte limit of
/// <see cref="ResourceLimits.MaxXmlPartBytes"/>, the encoding policy (UTF-8 and UTF-16 as they are, other declared encodings decoded
/// leniently with PS0690, XML 1.1 read as XML 1.0 with PS0691), the <see cref="XmlReader"/> of the framework with DTDs prohibited (or
/// ignored), no resolver and character checking, and a wrapper that enforces <see cref="ResourceLimits.MaxXmlDepth"/>,
/// <see cref="ResourceLimits.MaxXmlAttributesPerElement"/>, <see cref="ResourceLimits.MaxXmlNameLength"/> and
/// <see cref="ResourceLimits.MaxXmlAttributeValueLength"/> and checks cancellation every 1,024 nodes.
/// </para>
/// <para>
/// A limit failure is a <see cref="ResourceLimitExceededException"/> with PS0511, reported through the operation's diagnostics first.
/// Malformed XML, a document type declaration under <see cref="XmlDtdPolicy.Prohibit"/> and a reference to an undeclared entity are
/// the <see cref="XmlException"/> of the framework reader; format readers turn it into their own error. Nothing is ever fetched: the
/// reader has no <see cref="XmlResolver"/>, and the library opens no file and no connection.
/// </para>
/// <para>
/// A part with characters that XML 1.0 forbids is read again with them replaced by U+FFFD and reported with PS0692 when
/// <see cref="SafeXmlReaderOptions.RecoverInvalidCharacters"/> is set and the input can be read again, which a seekable stream can
/// (FR-PKG-444, <see cref="InvalidCharacterRecovery"/>). Otherwise such a part fails with
/// <see cref="CorruptDocumentException"/>.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static partial class SafeXml
{
    /// <summary>
    /// The number of characters that entity expansion may produce. The framework reads 0 as no limit, so the smallest positive value is
    /// used: with DTDs prohibited or ignored no entity can be declared, and the predefined entities and character references do not
    /// count.
    /// </summary>
    [ThreadStatic]
    private static KeptPiece? s_keptPiece;

    private const long MaxCharactersFromEntities = 1;

    /// <summary>Creates a safe reader over an XML part (FR-PKG-440 to FR-PKG-443, FR-PKG-445).</summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope)
    {
        return CreateReader(input, options, scope, null);
    }

    /// <summary>Creates a safe reader over an XML part whose name is given for diagnostics and limit failures (FR-PKG-527).</summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name (<c>/ppt/slides/slide1.xml</c>) that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <returns>A reader positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    /// <exception cref="CorruptDocumentException">At a read: the part has a character that XML 1.0 forbids and it is not recovered (PS0692).</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        return CreateReader(input, options, scope, partName, null, null);
    }

    /// <summary>
    /// Creates a safe reader over an XML part that shares the name table and the settings of the readers of one load and sizes its buffers to a
    /// short part (NFR-PPTX-005).
    /// </summary>
    /// <param name="input">The part's bytes. The reader does not close it.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name (<c>/ppt/slides/slide1.xml</c>) that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <param name="resources">What the readers of the load share, or <see langword="null"/> for a reader that shares nothing. The reader must be used on the thread that uses <paramref name="resources"/>.</param>
    /// <param name="length">
    /// How many bytes the part has, when the caller knows (the uncompressed size of a ZIP entry), or <see langword="null"/>. The framework reader
    /// allocates a byte buffer and a character buffer of 4,096 for a stream whose length it does not know and of the length for a seekable stream
    /// shorter than that, so a part that is shorter than 4,096 bytes says so and reads with buffers of its own size. The value only sizes buffers: a
    /// part that proves longer reads as it would without it, and nothing a reader reads or reports changes.
    /// </param>
    /// <returns>A reader positioned before the first node, which reads what a reader without resources reads.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part is longer than <see cref="ResourceLimits.MaxXmlPartBytes"/>, at the first read that sees it.</exception>
    /// <exception cref="CorruptDocumentException">At a read: the part has a character that XML 1.0 forbids and it is not recovered (PS0692).</exception>
    public static XmlReader CreateReader(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName, SafeXmlReaderResources? resources, long? length)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        // A seekable input is read again from where it is now when characters have to be replaced (FR-PKG-444); another input cannot be.
        InvalidCharacterRecovery? recovery = options.RecoverInvalidCharacters && input.CanSeek
            ? InvalidCharacterRecovery.ForSeekable(input, options, scope, partName)
            : null;
        return Create(input, options, scope, partName, recovery, resources, length ?? (resources is not null && input.CanSeek ? input.Length - input.Position : null), null);
    }

    /// <summary>
    /// Creates a safe reader over a part that is read twice in a load, first to check it and then for the model. When the first reader had the whole part in memory, the second one takes it from there, so that the part is
    /// decompressed and parsed once.
    /// </summary>
    /// <param name="part">What stands for the part; the second reader is asked for with the same object.</param>
    /// <param name="open">Opens the part. It is not called when the part is in memory.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name.</param>
    /// <param name="resources">What the readers of the load share. It keeps one part.</param>
    /// <param name="length">How many bytes the part has, when the caller knows, or <see langword="null"/>.</param>
    /// <param name="isCheck">Whether this is the reader that checks the part.</param>
    /// <param name="stream">The stream that was opened, which the caller disposes after the reader, or <see langword="null"/>.</param>
    /// <returns>A reader positioned before the first node, which reads what a reader of the stream reads.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/>, <paramref name="open"/>, <paramref name="options"/>, <paramref name="scope"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static XmlReader CreatePartReader(
        object part,
        Func<Stream> open,
        SafeXmlReaderOptions options,
        OperationScope scope,
        string? partName,
        SafeXmlReaderResources resources,
        long? length,
        bool isCheck,
        out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(resources);
        stream = null;
        if ((resources.TakeKept(part) ?? resources.ReadAhead?.Take(part)) is { } document)
        {
            return new PlainXmlReader(document, resources.GetSettings(options, scope.Limits), resources.NameTable);
        }

        Stream opened = open();
        try
        {
            // A part that is compressed cannot be read again from its stream, so the part is opened again (FR-PKG-444).
            InvalidCharacterRecovery? recovery = !options.RecoverInvalidCharacters
                ? null
                : opened.CanSeek
                    ? InvalidCharacterRecovery.ForSeekable(opened, options, scope, partName)
                    : InvalidCharacterRecovery.ForOpener(open, opened, options, scope, partName);
            XmlReader reader = Create(opened, options, scope, partName, recovery, resources, length, isCheck ? part : null);
            stream = opened;
            return reader;
        }
        catch
        {
            opened.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a safe reader over an XML part that it can open again, so that a part with characters that XML 1.0 forbids is recovered
    /// whatever kind of stream the part has (FR-PKG-444, spec 06 section 6.15).
    /// </summary>
    /// <param name="open">Opens the part. It is called once now and once more when characters have to be replaced. The reader disposes every stream it returns.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name, or <see langword="null"/>.</param>
    /// <param name="length">The length that the part should have, with which a part in the form that every writer uses is read whole and without the framework reader, or <see langword="null"/>.</param>
    /// <returns>A reader positioned before the first node; disposing it disposes the streams of the part.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="open"/> returned a stream that cannot be read.</exception>
    internal static XmlReader CreateReader(Func<Stream> open, SafeXmlReaderOptions options, OperationScope scope, string? partName, long? length = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        Stream first = open();
        var recovery = InvalidCharacterRecovery.ForOpener(open, first, options, scope, partName);
        try
        {
            if (!first.CanRead)
            {
                throw new ArgumentException("The stream cannot be read.", nameof(open));
            }

            XmlReader reader = Create(first, options, scope, partName, recovery, null, length, null);
            if (reader is PlainXmlReader)
            {
                // The part is in memory and has no such characters, so nothing opens it again.
                recovery.Dispose();
            }

            return reader;
        }
        catch
        {
            recovery.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Creates a reader for a piece of XML that was read before and is in memory, which is quicker than the framework reader and gives the same nodes. The caller makes a framework reader when there is none.
    /// </summary>
    /// <param name="xml">The XML of one element.</param>
    /// <param name="settings">The settings for the framework reader, of which the treatment of white space counts here.</param>
    /// <returns>The reader, or <see langword="null"/> when the XML has something that only the framework reader reads, such as a comment, a reference to a character or an error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static XmlReader? TryCreatePieceReader(string xml, XmlReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(settings);
        if (s_keptPiece is { } kept && ReferenceEquals(kept.Xml, xml))
        {
            return new PlainXmlReader(kept.Document, settings, kept.Document.Names.Table, ownsDocument: false);
        }

        PlainXmlNames names = PlainXmlNames.Shared;
        return PlainXmlDocument.TryScan(xml, names) is { } document ? new PlainXmlReader(document, settings, names.Table) : null;
    }

    /// <summary>
    /// Keeps a piece of XML that several readers of <see cref="TryCreatePieceReader(string, XmlReaderSettings)"/> read one after another on this thread, so that it is scanned once.
    /// </summary>
    /// <param name="xml">The XML of one element; the readers are made for the same string.</param>
    /// <returns>What ends the keeping when it is disposed, after the readers, or <see langword="null"/> when the piece is not kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static IDisposable? KeepPiece(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return PlainXmlDocument.TryScan(xml, PlainXmlNames.Shared) is { } document ? s_keptPiece = new KeptPiece(xml, document, s_keptPiece) : null;
    }

    /// <summary>Creates a reader of a part that is in memory, as <see cref="CreateReader(Stream, SafeXmlReaderOptions, OperationScope, string?, SafeXmlReaderResources?, long?)"/> does for a stream.</summary>
    /// <param name="xml">The bytes, which stay as they are until the reader is disposed.</param>
    /// <param name="length">How many of them are the part.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The part, for diagnostics, or <see langword="null"/>.</param>
    /// <param name="resources">What the readers of an operation share.</param>
    /// <returns>The reader.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partName"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static XmlReader CreateReader(byte[] xml, int length, SafeXmlReaderOptions options, OperationScope scope, string? partName, SafeXmlReaderResources resources)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(resources);
        PlainXmlNames names = resources.Names;
        return length > 0 && length <= scope.Limits.MaxXmlPartBytes && PlainXmlDocument.TryScan(xml, length, isPooled: false, names, scope.Limits) is { } document
            ? new PlainXmlReader(document, resources.GetSettings(options, scope.Limits), names.Table)
            : CreateReader(new MemoryStream(xml, 0, length, writable: false), options, scope, partName, resources, length);
    }

    /// <summary>Creates a reader as <see cref="TryCreatePieceReader(string, XmlReaderSettings)"/> does for XML in UTF-8.</summary>
    /// <param name="xml">The array with the XML of one element, which is not changed while the reader is used.</param>
    /// <param name="length">The length of the XML.</param>
    /// <param name="settings">The settings for the framework reader.</param>
    /// <returns>The reader, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static XmlReader? TryCreatePieceReader(byte[] xml, int length, XmlReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(settings);
        PlainXmlNames names = PlainXmlNames.Shared;
        return PlainXmlDocument.TryScan(xml, length, isPooled: false, names, ResourceLimits.TrustedDesktop) is { } document ? new PlainXmlReader(document, settings, names.Table) : null;
    }

    /// <summary>
    /// Decodes the next piece of the base64 text of an element, past the characters of the framework reader, so that the pictures of a flat document cost no more than their decoding (NFR-NFR-010, NFR-NFR-071). The reader
    /// must have been made with the name of the element in <see cref="SafeXmlReaderOptions.Base64Element"/>, and it must be on the start tag.
    /// </summary>
    /// <remarks>
    /// Call it until it gives <see langword="null"/>, and read the nodes of the element after that, as if it had not been called: what this method did not take comes from the reader, with the same <paramref name="decoder"/>.
    /// That is all of the text for a reader that cannot do better, and for most documents nothing. Text that is not base64 is also left to the reader.
    /// </remarks>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="decoder">The decoder, which keeps an incomplete group between the pieces.</param>
    /// <param name="destination">The span that receives the bytes; at least 3.</param>
    /// <param name="isValid"><see langword="false"/> when the text is not base64; the decoder cannot be used any more then.</param>
    /// <returns>The number of bytes written, which can be 0, or <see langword="null"/> when the reader has to give the rest.</returns>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 3 bytes.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static int? ReadBase64(XmlReader reader, ref Base64Decoder decoder, Span<byte> destination, out bool isValid)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (destination.Length < 3)
        {
            throw new ArgumentException("The destination must have room for 3 bytes.", nameof(destination));
        }

        isValid = true;
        if (reader is not LimitedXmlReader limited)
        {
            return null;
        }

        int ofLines = limited.ReadBase64Lines(in decoder, destination);
        if (ofLines > 0)
        {
            return ofLines;
        }

        ReadOnlySpan<byte> piece = limited.TakeBase64(destination.Length);
        if (piece.IsEmpty)
        {
            return null;
        }

        // Four characters give three bytes and a group that is open has given fewer, so a piece as long as the destination always fits.
        isValid = decoder.Decode(piece, destination, isFinalBlock: false, out _, out int written) == OperationStatus.Done;
        return written;
    }

    /// <summary>
    /// Tells a reader that its stream left input out behind the end tag that the reader is on, so that the lines and columns of what follows are those of the whole document. This member is for the other libraries of PowerSharp.
    /// </summary>
    /// <param name="reader">A reader that <see cref="CreateReader(Stream, SafeXmlReaderOptions, OperationScope, string?)"/> made, which has read nothing behind the end tag.</param>
    /// <param name="lines">The line feeds of the input that was left out; it has no carriage return on its own.</param>
    /// <param name="lastColumns">The characters behind the last line feed, or all of them when there is none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public static void SkipInput(XmlReader reader, int lines, int lastColumns)
    {
        ArgumentNullException.ThrowIfNull(reader);
        (reader as LimitedXmlReader)?.SkipInput(lines, lastColumns);
    }

    private sealed class KeptPiece(string xml, PlainXmlDocument document, KeptPiece? outer) : IDisposable
    {
        public string Xml { get; } = xml;

        public PlainXmlDocument Document { get; } = document;

        public void Dispose()
        {
            if (ReferenceEquals(s_keptPiece, this))
            {
                s_keptPiece = outer;
            }

            Document.Dispose();
        }
    }

    private static XmlReader Create(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName, InvalidCharacterRecovery? recovery, SafeXmlReaderResources? resources, long? length, object? keepFor)
    {
        DiagnosticLocation? location = partName is null ? null : new DiagnosticLocation(PartName: partName);
        var limited = new LimitedReadStream(input, scope.Budget, LimitIds.MaxXmlPartBytes, location, leaveOpen: true);
        XmlReaderSettings settings = resources is null ? CreateReaderSettings(options, scope.Limits) : resources.GetSettings(options, scope.Limits);
        BufferedPart? buffered = null;
        if (length is > 0 and <= PlainXmlDocument.MaxLength && length <= scope.Limits.MaxXmlPartBytes)
        {
            buffered = new BufferedPart(limited, (int)length);
            PlainXmlNames names = resources?.Names ?? PlainXmlNames.Shared;
            if (buffered.TryScan(names, scope.Limits) is { } document)
            {
                resources?.Keep(keepFor, document);
                return new PlainXmlReader(document, settings, names.Table, ownsDocument: keepFor is null);
            }
        }

        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(buffered ?? (Stream)limited, options, scope.Diagnostics, location, length ?? -1, pooled: true);
        XmlReader inner = CreateFramework(prepared, options, settings, out Base64TapStream? tap);
        return new LimitedXmlReader(inner, scope, partName, recovery, prepared.Replay, buffered, tap);
    }

    // The framework reader for a prepared input, behind a tap when the options name an element of base64 text. Only bytes that are read as UTF-8 can have one.
    internal static XmlReader CreateFramework(XmlEncodingPolicy.PreparedInput prepared, SafeXmlReaderOptions options, XmlReaderSettings settings, out Base64TapStream? tap)
    {
        tap = null;
        if (prepared.Text is { } text)
        {
            return CreateFramework(text, null, settings);
        }

        Stream stream = prepared.Stream!;
        if (options.Base64Element is { Length: > 0 } name && prepared.Family is XmlByteFamily.AsciiCompatible or XmlByteFamily.Utf8Bom)
        {
            stream = tap = new Base64TapStream(stream, name);
        }

        return CreateFramework(null, stream, settings);
    }

    // The framework reads the first bytes when it creates a reader, and fails there for some damaged parts (a byte order mark of UTF-32 with bytes that are none). A caller
    // expects every failure of a part from the reader, so the reader that it gets fails at its first node.
    private static XmlReader CreateFramework(TextReader? text, Stream? stream, XmlReaderSettings settings)
    {
        try
        {
            return text is not null ? XmlReader.Create(text, settings) : XmlReader.Create(stream!, settings);
        }
        catch (Exception exception) when (exception is XmlException or ArgumentException)
        {
            return new UnreadableXmlReader(settings, exception);
        }
    }

    /// <summary>The settings of the framework reader (FR-PKG-440, FR-PKG-445).</summary>
    internal static XmlReaderSettings CreateReaderSettings(SafeXmlReaderOptions options, ResourceLimits limits)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = MaxCharactersFromEntities,
            MaxCharactersInDocument = limits.MaxXmlPartBytes,
            CheckCharacters = true,
            IgnoreWhitespace = false,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            ConformanceLevel = ConformanceLevel.Document,
            CloseInput = false,
            Async = false,
        };
        if (options.Dtd == XmlDtdPolicy.Ignore)
        {
            // PS-XML-DTD-IGNORE: only for formats whose chapter allows it (FR-PKG-440: ODF, imported HTML); the declaration is skipped
            // unprocessed, its entities stay undeclared and nothing it names is fetched.
            settings.DtdProcessing = DtdProcessing.Ignore;
        }

        return settings;
    }
}
