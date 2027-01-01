// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The bytes of a large worksheet part between its stream and the XML reader. It gives the XML reader at most one row at a time, so that whoever reads the rows can take plain ones straight from the bytes when the XML
/// reader has come to the end of a row and has nothing that it has not read yet.
/// </summary>
/// <remarks>
/// The XML reader sees a part without the rows that were taken, which is well-formed wherever the whole part is. It reads everything that is not plain and so finds every error. Each <c>&lt;/row</c> in the bytes that
/// it got is counted, also one in a comment: only when it has come to as many ends of rows is it behind the last of them.
/// </remarks>
internal sealed class SheetRowFeed : Stream
{
    private const int BufferLength = 1 << 18;

    // A longer row goes to the XML reader.
    private const int MaxBufferLength = 1 << 22;

    private readonly Stream _inner;
    private byte[] _buffer;
    private int _start;
    private int _end;
    private bool _isAtEnd;
    private bool _wasChecked;

    /// <summary>Initializes a feed. The stream stays open.</summary>
    /// <param name="inner">The bytes of the part.</param>
    internal SheetRowFeed(Stream inner)
    {
        _inner = inner;
        _buffer = ArrayPool<byte>.Shared.Rent(BufferLength);
    }

    /// <summary>Gets whether rows can still be taken from the bytes.</summary>
    internal bool IsOpen { get; private set; } = true;

    /// <summary>Gets whether the last byte that the XML reader got is the end of a row.</summary>
    internal bool IsBehindRow { get; private set; }

    /// <summary>Gets how many ends of rows the XML reader got.</summary>
    internal long RowEnds { get; private set; }

    /// <summary>Gets how many bytes were given or taken.</summary>
    internal long Consumed { get; private set; }

    /// <summary>Gets the bytes that are in memory and were neither given nor taken.</summary>
    internal ReadOnlySpan<byte> Buffered => _buffer.AsSpan(_start, _end - _start);

    /// <inheritdoc />
    public override bool CanRead => true;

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

    /// <summary>Gives the rest of the bytes to the XML reader as they come.</summary>
    internal void StopTaking()
    {
        IsOpen = false;
    }

    /// <summary>Takes bytes from the front of <see cref="Buffered"/>.</summary>
    /// <param name="count">How many.</param>
    internal void Take(int count)
    {
        _start += count;
        Consumed += count;
    }

    /// <summary>Reads more bytes behind those of <see cref="Buffered"/>.</summary>
    /// <returns><see langword="false"/> at the end of the part, or when a row is too long.</returns>
    internal bool Fill()
    {
        if (_isAtEnd)
        {
            return false;
        }

        if (_start > 0)
        {
            Buffered.CopyTo(_buffer);
            (_start, _end) = (0, _end - _start);
        }

        if (_end == _buffer.Length)
        {
            if (_buffer.Length >= MaxBufferLength)
            {
                return false;
            }

            byte[] longer = ArrayPool<byte>.Shared.Rent(_buffer.Length * 2);
            _buffer.AsSpan(0, _end).CopyTo(longer);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = longer;
        }

        // At least half of the room, so that a long row is not searched anew for every few bytes.
        int wanted = (_buffer.Length - _end + 1) / 2;
        int read = _inner.ReadAtLeast(_buffer.AsSpan(_end), wanted, throwOnEndOfStream: false);
        _end += read;
        _isAtEnd = read < wanted;
        return read > 0;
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
        if (buffer.IsEmpty || (_start == _end && !Fill()))
        {
            return 0;
        }

        if (!_wasChecked)
        {
            _wasChecked = true;
            while (_end < 256 && Fill())
            {
            }

            IsOpen = IsUtf8(Buffered);
        }

        int count = Math.Min(buffer.Length, IsOpen ? LengthToRowEnd(buffer.Length) : _end - _start);
        Buffered[..count].CopyTo(buffer);
        Take(count);
        return count;
    }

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
        if (disposing && _buffer.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_buffer);
            (_buffer, _start, _end, _isAtEnd) = ([], 0, 0, true);
        }

        base.Dispose(disposing);
    }

    // XML 1.0 in UTF-8: with a declaration in the form that nearly every program writes, or without one.
    private static bool IsUtf8(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("\uFEFF"u8))
        {
            head = head[3..];
        }

        if (!head.StartsWith("<?xml"u8))
        {
            return head.Length > 1 && head[0] == (byte)'<' && head[1] != 0;
        }

        int close = head.IndexOf("?>"u8);
        if (close < 0 || !head.StartsWith("<?xml version=\"1.0\""u8))
        {
            return false;
        }

        ReadOnlySpan<byte> rest = head[19..close];
        return rest.IndexOf("encoding"u8) < 0 || (rest.Length >= 17 && rest.StartsWith(" encoding=\""u8) && rest[16] == (byte)'"' && Ascii.EqualsIgnoreCase(rest.Slice(11, 5), "utf-8"u8));
    }

    // How many bytes there are up to the end of the next row and with it, at most the wanted number. An end that is only partly in memory or that does not fit is not cut.
    private int LengthToRowEnd(int wanted)
    {
        ReadOnlySpan<byte> end = "</row>"u8;
        IsBehindRow = false;
        while (true)
        {
            ReadOnlySpan<byte> bytes = Buffered;
            int at = bytes[..(int)Math.Min(bytes.Length, wanted + 5L)].IndexOf(end[..5]);
            if (at < 0 && bytes.Length >= end.Length)
            {
                return Math.Min(wanted, bytes.Length - end.Length + 1);
            }

            if (at >= 0 && at + end.Length <= bytes.Length)
            {
                if (bytes[at + 5] != (byte)'>' || (at == 0 && wanted < end.Length))
                {
                    // Another name, or an end tag with white space.
                    IsOpen = false;
                    return bytes.Length;
                }

                if (at + end.Length > wanted)
                {
                    return Math.Min(at, wanted);
                }

                RowEnds++;
                IsBehindRow = true;
                return at + end.Length;
            }

            if (at > 0)
            {
                return at;
            }

            if (!Fill())
            {
                return bytes.Length;
            }
        }
    }
}
