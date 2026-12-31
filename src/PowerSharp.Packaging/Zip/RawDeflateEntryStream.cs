// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The decompressed bytes of one entry whose compressed bytes are the raw range of its data (FR-PKG-012): a <see cref="DeflateStream"/> over
/// the range, or the entry stream of a <see cref="ZipArchive"/> over the single-entry archive of a Deflate64 entry, with a failure of the
/// decompressor turned into the library's exception.
/// </summary>
/// <remarks>
/// <para>
/// The decompressors of the runtime report corrupt data as <see cref="InvalidDataException"/>. This wrapper reports PS0610 through the
/// diagnostics of the operation and throws <see cref="CorruptDocumentException"/> that names the part, as every failure of a read does
/// (FR-DIA-112, FR-PKG-527); the wrapper is faulted afterwards, so every later read throws the same exception without reporting again.
/// A chapter 6 code for corrupt compressed data does not exist, so PS0610 (<c>CorruptZipStructure</c>, "entry ranges are inconsistent") is the
/// nearest one (reported as a specification gap).
/// </para>
/// <para>
/// The wrapper owns the decompressor and, when given, a second resource that must outlive it (the <see cref="ZipArchive"/> of a Deflate64
/// entry); both are disposed with it, the decompressor first. It reads and allocates exactly what the decompressor does.
/// </para>
/// </remarks>
internal sealed class RawDeflateEntryStream : Stream
{
    private const int SkipLength = 64 * 1024;

    private readonly Stream _decompressed;
    private readonly IDisposable? _owner;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly DiagnosticLocation _location;
    private bool _closed;
    private readonly bool _endsAtDamage;
    private readonly Func<(Stream Data, IDisposable? Owner)>? _reopen;
    private CorruptDocumentException? _failure;
    private long _delivered;
    private bool _ended;

    /// <summary>Initializes a wrapper.</summary>
    /// <param name="decompressed">The decompressor output; disposed with this stream.</param>
    /// <param name="owner">A resource that <paramref name="decompressed"/> reads through and that is disposed after it, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">The entry that is read, for the diagnostic and the exception.</param>
    /// <param name="endsAtDamage">Whether the stream ends, with PS0610, where the data is damaged, instead of failing.</param>
    /// <param name="reopen">Opens the same data from its start, for the bytes before the damage that the decompressor does not hand out; it is used only when the stream ends at the damage.</param>
    public RawDeflateEntryStream(Stream decompressed, IDisposable? owner, DiagnosticsReporter diagnostics, DiagnosticLocation location, bool endsAtDamage = false, Func<(Stream Data, IDisposable? Owner)>? reopen = null)
    {
        _endsAtDamage = endsAtDamage;
        _reopen = reopen;
        _decompressed = decompressed;
        _owner = owner;
        _diagnostics = diagnostics;
        _location = location;
    }

    /// <summary>Creates the wrapper of a Deflate decompressor over the compressed bytes of a raw range.</summary>
    /// <param name="compressed">The compressed bytes; disposed with the result.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="location">The entry that is read.</param>
    /// <param name="endsAtDamage">Whether the stream ends, with PS0610, where the data is damaged, instead of failing.</param>
    /// <param name="reopen">Opens the same data from its start, for the bytes before the damage that the decompressor does not hand out; it is used only when the stream ends at the damage.</param>
    /// <returns>The stream of the decompressed bytes.</returns>
    public static RawDeflateEntryStream OverDeflate(Stream compressed, DiagnosticsReporter diagnostics, DiagnosticLocation location, bool endsAtDamage = false, Func<Stream>? reopen = null)
    {
        return new RawDeflateEntryStream(
            new DeflateStream(compressed, CompressionMode.Decompress, leaveOpen: false),
            null,
            diagnostics,
            location,
            endsAtDamage,
            reopen is null ? null : () => (new DeflateStream(reopen(), CompressionMode.Decompress, leaveOpen: false), null));
    }

    /// <inheritdoc />
    public override bool CanRead => !_closed;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException("The stream has no length.");

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException("The stream is not seekable.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ThrowIfFaulted();
        if (_ended)
        {
            return 0;
        }

        try
        {
            int read = _decompressed.Read(buffer);
            _delivered += read;
            return read;
        }
        catch (InvalidDataException exception)
        {
            Fail(exception);
            return ReadUpToDamage(buffer);
        }
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        Span<byte> one = stackalloc byte[1];
        return Read(one) == 0 ? -1 : one[0];
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

#pragma warning disable RS0027 // The override keeps the optional token of Stream; the overload with an array has more parameters.
    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        ThrowIfFaulted();
        if (_ended)
        {
            return 0;
        }

        try
        {
            int read = await _decompressed.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            _delivered += read;
            return read;
        }
        catch (InvalidDataException exception)
        {
            Fail(exception);
            return ReadUpToDamage(buffer.Span);
        }
    }
#pragma warning restore RS0027

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is not seekable.");
    }

    /// <inheritdoc />
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is read-only.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_closed)
        {
            _closed = true;
            try
            {
                _decompressed.Dispose();
            }
            finally
            {
                _owner?.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void ThrowIfFaulted()
    {
        if (_failure is not null)
        {
            ExceptionDispatchInfo.Throw(_failure);
        }
    }

    // The decompressor throws away what it decoded in the call that met the damage, which is all of an entry that fits one buffer. The data is
    // decompressed again up to that call and then byte by byte, so that only the byte at the damage itself can be missing.
    private int ReadUpToDamage(Span<byte> buffer)
    {
        if (_reopen is null)
        {
            return 0;
        }

        int count = 0;
        try
        {
            (Stream data, IDisposable? owner) = _reopen();
            using (owner)
            using (data)
            {
                byte[] skipped = new byte[(int)Math.Min(_delivered, SkipLength)];
                for (long left = _delivered; left > 0;)
                {
                    int read = data.Read(skipped, 0, (int)Math.Min(left, skipped.Length));
                    if (read == 0)
                    {
                        return 0;
                    }

                    left -= read;
                }

                while (count < buffer.Length && data.Read(buffer.Slice(count, 1)) != 0)
                {
                    count++;
                }
            }
        }
        catch (InvalidDataException)
        {
            // The damage, which was reported.
        }

        return count;
    }

    private void Fail(InvalidDataException inner)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CorruptZipStructure;
        if (_endsAtDamage)
        {
            _ended = true;
            _diagnostics.Report(descriptor, _location);
            return;
        }

        var exception = new CorruptDocumentException(descriptor.Code, "The compressed data of a ZIP entry is corrupt.", _location, inner);
        _failure = exception;
        _diagnostics.ReportAndThrow(descriptor, exception, _location);
    }
}
