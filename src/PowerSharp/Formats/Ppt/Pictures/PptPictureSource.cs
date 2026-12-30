// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>
/// The <c>Pictures</c> stream after the load: a picture is a range of it that is read from the file when somebody needs the bytes, so a load keeps no copy of the pictures
/// (NFR-PPT-002, FR-ARC-040). It opens the compound file a second time, at the first such read, because the operation of the load has ended by then.
/// </summary>
internal sealed class PptPictureSource : IDisposable
{
    private readonly Lock _gate = new();
    private readonly DocumentSource _document;
    private readonly LoadOptions _options;
    private OperationScope? _scope;
    private Stream? _file;
    private CompoundFile? _compound;
    private CfbStreamEntry? _pictures;
    private bool _disposed;

    /// <summary>Initializes the source.</summary>
    /// <param name="document">The file, which this object disposes with itself.</param>
    /// <param name="options">The options of the load.</param>
    internal PptPictureSource(DocumentSource document, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        _document = document;
        _options = options;
    }

    /// <summary>Gets a value indicating whether a picture is read from the file, which then has to stay open.</summary>
    internal bool IsUsed { get; private set; }

    /// <summary>Registers a part of the stream as a picture.</summary>
    /// <param name="blobs">The store of the presentation.</param>
    /// <param name="content">The same bytes, with the prefix, to find the identifier; they are read to their end.</param>
    /// <param name="prefix">Bytes that the file of the picture has and the stream has not, or an empty array.</param>
    /// <param name="offset">The offset in the stream.</param>
    /// <param name="length">The number of bytes in the stream.</param>
    /// <returns>The identifier.</returns>
    internal BlobId Add(BlobStore blobs, Stream content, byte[] prefix, long offset, long length)
    {
        var id = BlobId.Compute(content);
        _ = prefix.Length == 0
            ? blobs.AddRange(id, OpenRead, offset, length)
            : blobs.AddRange(id, () => new PrefixedRangeStream(prefix, OpenRead(), offset, length), 0, prefix.Length + length);
        IsUsed = true;
        return id;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _compound?.Dispose();
            _file?.Dispose();
            _scope?.Dispose();
            _document.Dispose();
        }
    }

    private Stream OpenRead()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _document.Verify();
            if (_pictures is null)
            {
                // What is wrong with the file was reported by the load, and its time limit and cancellation were for the load.
                _scope ??= new OperationScope(_options.Limits with { MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: _options.TimeProvider);
                _file ??= _document.OpenRead();
                _compound ??= CompoundFile.Open(_file, _scope);
                _pictures = _compound.Root.GetStream(BlipStoreReader.PicturesName) ?? throw new IOException("The file has no stream of pictures any more.");
            }

            return _pictures.OpenRead();
        }
    }
}

/// <summary>Some bytes and then a range of a stream, which can seek; it disposes the stream.</summary>
internal sealed class PrefixedRangeStream : Stream
{
    private readonly byte[] _prefix;
    private readonly Stream _inner;
    private readonly long _start;
    private long _position;

    /// <summary>Initializes the stream.</summary>
    /// <param name="prefix">The bytes that come first.</param>
    /// <param name="inner">The stream that has the range.</param>
    /// <param name="start">The offset of the range.</param>
    /// <param name="length">The length of the range.</param>
    internal PrefixedRangeStream(byte[] prefix, Stream inner, long start, long length)
    {
        _prefix = prefix;
        _inner = inner;
        _start = start;
        Length = prefix.Length + length;
    }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length { get; }

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        int read = (int)Math.Clamp(Length - _position, 0, buffer.Length);
        if (read == 0)
        {
            return 0;
        }

        if (_position < _prefix.Length)
        {
            read = Math.Min(read, _prefix.Length - (int)_position);
            _prefix.AsSpan((int)_position, read).CopyTo(buffer);
        }
        else
        {
            _inner.Position = _start + _position - _prefix.Length;
            read = _inner.Read(buffer[..read]);
        }

        _position += read;
        return read;
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? _position : Length);
        return _position;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is read only.");
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is read only.");
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
