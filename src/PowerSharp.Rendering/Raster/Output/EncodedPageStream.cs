// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Output;

/// <summary>
/// The file of a page that waits for the pages before it. Its buffer comes from the pool, so that the files of a deck, 6 MB each for a bitmap of 1920 x 1080, are not new arrays in the large object
/// heap (NFR-NFR-105). It can only be appended to.
/// </summary>
internal sealed class EncodedPageStream : Stream
{
    private readonly ResourceBudget _budget;
    private RentedBuffer<byte>? _buffer;
    private int _length;

    /// <summary>Creates an empty file.</summary>
    /// <param name="capacity">The bytes that the file will probably have.</param>
    public EncodedPageStream(int capacity)
    {
        // A budget of its own, like that of an image without an operation: the pixels were within the limits, and the file has about their size. It is never larger than an array can be, and while it grows there are two.
        _budget = new ResourceBudget(ResourceLimits.Server with { MaxDuration = null, MemoryBudgetBytes = 2L * Array.MaxLength }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        try
        {
            _buffer = _budget.Buffers.Rent<byte>(capacity);
        }
        catch
        {
            _budget.Dispose();
            throw;
        }
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => _buffer is not null;

    public override long Length => _length;

    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <summary>Gets the bytes of the file so far.</summary>
    public ReadOnlySpan<byte> Written => Buffer.Span[.._length];

    private RentedBuffer<byte> Buffer => _buffer ?? throw new ObjectDisposedException(nameof(EncodedPageStream));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        RentedBuffer<byte> current = Buffer;
        if (buffer.Length > current.Length - _length)
        {
            current = Grow(current, checked(_length + buffer.Length));
        }

        buffer.CopyTo(current.Span[_length..]);
        _length += buffer.Length;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    public override void WriteByte(byte value)
    {
        Write([value]);
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _buffer is { } buffer)
        {
            _buffer = null;
            buffer.Dispose();
            _budget.Dispose();
        }

        base.Dispose(disposing);
    }

    private RentedBuffer<byte> Grow(RentedBuffer<byte> full, int needed)
    {
        RentedBuffer<byte> larger = _budget.Buffers.Rent<byte>((int)Math.Min(Math.Max(needed, full.Length * 2L), Array.MaxLength));
        full.Span[.._length].CopyTo(larger.Span);
        _buffer = larger;
        full.Dispose();
        return larger;
    }
}
