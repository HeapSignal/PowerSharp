// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The bytes of a UTF-8 document on their way to the framework reader, with a tap: the base64 content of the elements of one name can be taken here, as bytes, before the framework reader decodes it to
/// characters, looks at each of them and hands them out in pieces. That is most of the time of reading a flat document (NFR-NFR-010, NFR-NFR-071), whose pictures are base64 text.
/// </summary>
/// <remarks>
/// The stream ends a read directly behind each start tag <c>&lt;p:name&gt;</c> of the elements. The framework reader reports such a start tag without asking for more, so while the consumer is on it nothing of the
/// content has left this stream, and <see cref="Take"/> gives it out. A consumer that does not take the content loses nothing: the next read continues with it. The content ends with the first byte that base64 text
/// does not have: the end tag, or a reference, a comment or a damaged byte, which the framework reader then sees as ever. When the document holds the name in another place than in such a start tag or an end tag, for instance in a
/// tag with attributes, the tap closes for good, because the last start tag that was let through may then belong to another element than the one that the consumer is on.
/// </remarks>
internal sealed class Base64TapStream : Stream
{
    private const int BufferSize = 65_536;

    // More than the lines of any writer have.
    private const int LongestLine = 4096;

    // A longer prefix in front of the name closes the tap; those of the real writers have three and six characters.
    private const int MaxPrefix = 32;

    private static readonly SearchValues<byte> s_text = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/= \t\r\n"u8);
    private static readonly SearchValues<byte> s_prefix = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_."u8);

    private readonly Stream _inner;
    private readonly byte[] _name;
    private byte[]? _buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
    private int _start;
    private int _end;
    private int _stop;
    private bool _stopIsStartTag;
    private bool _open;
    private bool _closed;
    private bool _innerEnded;

    /// <summary>Puts the tap in front of a stream.</summary>
    /// <param name="inner">The bytes of the document; the stream is not disposed with this one.</param>
    /// <param name="localName">The local name of the elements, in ASCII.</param>
    public Base64TapStream(Stream inner, string localName)
    {
        _inner = inner;
        _name = Encoding.ASCII.GetBytes(localName);
    }

    /// <summary>Gets a value indicating whether the last byte that was read is the end of a start tag of the elements, so that <see cref="Take"/> gives its content.</summary>
    public bool IsOpen => _open;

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
        get => throw new NotSupportedException("The stream has no position.");
        set => throw new NotSupportedException("The stream is not seekable.");
    }

    /// <summary>Gives the bytes that come next, from the start of the content of an element on, for a caller that finds out itself how many of them are text and takes those with <see cref="Advance"/>.</summary>
    /// <returns>The bytes, with at least one line end when the buffer can hold the line; empty when the tap is not open.</returns>
    public ReadOnlySpan<byte> Peek()
    {
        if (!_open)
        {
            return default;
        }

        ReadOnlySpan<byte> bytes = _buffer.AsSpan(_start, _end - _start);
        if (bytes.Length < LongestLine && !bytes.Contains((byte)'\n'))
        {
            _ = Fill();
            bytes = _buffer.AsSpan(_start, _end - _start);
        }

        return bytes;
    }

    /// <summary>Takes the first bytes of those that <see cref="Peek"/> gave.</summary>
    /// <param name="count">How many, all of them base64 text or white space.</param>
    public void Advance(int count)
    {
        _start += count;
        _stop = _start;
    }

    /// <summary>
    /// Gives the next piece of the base64 text behind the start tag, white space included. The span is valid until the next call. It is empty at the first byte that base64 text does not have and at the end of the document; the
    /// framework reader continues there.
    /// </summary>
    /// <param name="maxBytes">The most bytes to give.</param>
    /// <returns>The piece.</returns>
    public ReadOnlySpan<byte> Take(int maxBytes)
    {
        if (!_open || (_start == _end && !Fill()))
        {
            _open = false;
            return default;
        }

        ReadOnlySpan<byte> available = _buffer.AsSpan(_start, Math.Min(maxBytes, _end - _start));
        int other = available.IndexOfAnyExcept(s_text);
        if (other >= 0)
        {
            available = available[..other];
            _open = other > 0;
        }

        _start += available.Length;
        _stop = _start;
        return available;
    }

    /// <summary>Tells whether the next byte begins a tag, so that the text that was taken is a whole text node.</summary>
    /// <returns><see langword="true"/> for a '&lt;'.</returns>
    public bool IsAtTag()
    {
        if (_start == _end && !Fill())
        {
            return false;
        }

        _stop = _start;
        return _buffer![_start] == (byte)'<';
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
        if (buffer.IsEmpty)
        {
            return 0;
        }

        _open = false;
        while (_start == _stop)
        {
            if (!FindStop())
            {
                return 0;
            }
        }

        int count = Math.Min(buffer.Length, _stop - _start);
        _buffer.AsSpan(_start, count).CopyTo(buffer);
        _start += count;
        _open = _stopIsStartTag && _start == _stop;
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
        if (disposing && _buffer is { } buffer)
        {
            _buffer = null;
            _start = _end = _stop = 0;
            _innerEnded = true;
            ArrayPool<byte>.Shared.Return(buffer);
        }

        base.Dispose(disposing);
    }

    // Finds the place up to which the next bytes can be read: behind the next start tag of the elements, or in front of what may be the beginning of one that the buffer does not hold whole. False at the end of the document.
    private bool FindStop()
    {
        _stopIsStartTag = false;
        while (true)
        {
            ReadOnlySpan<byte> bytes = _buffer.AsSpan(_start, _end - _start);
            if (_closed || _innerEnded)
            {
                if (bytes.IsEmpty && !Fill())
                {
                    return false;
                }

                if (_closed)
                {
                    _stop = _end;
                    return true;
                }

                bytes = _buffer.AsSpan(_start, _end - _start);
            }

            int name = bytes.IndexOf(_name);
            if (name < 0)
            {
                // What may be the start of a tag that is cut stays for the next time, unless nothing follows.
                int kept = _innerEnded ? 0 : KeptTail(bytes);
                if (bytes.Length > kept)
                {
                    _stop = _end - kept;
                    return true;
                }
            }
            else if (name + _name.Length < bytes.Length)
            {
                Judge(bytes, name);
                return true;
            }
            else if (_innerEnded)
            {
                _stop = _end;
                return true;
            }
            else if (name > MaxPrefix + 2)
            {
                // The byte behind the name is needed: what is far enough in front of it goes first, so that the buffer has room.
                _stop = _start + name - MaxPrefix - 2;
                return true;
            }

            _ = Fill();
        }
    }

    // The number of bytes at the end that have to stay: those from the last '<' on, when a tag with the name can still come of them. When a tag of the elements is found later, its '<' is in the buffer then.
    private int KeptTail(ReadOnlySpan<byte> bytes)
    {
        int longest = Math.Min(bytes.Length, 2 + MaxPrefix + _name.Length);
        int tag = bytes[^longest..].LastIndexOf((byte)'<');
        return tag < 0 ? Math.Min(bytes.Length, _name.Length - 1) : longest - tag;
    }

    // Sets the stop behind a tag that holds the name; a place that is not exactly a start tag or an end tag closes the tap.
    private void Judge(ReadOnlySpan<byte> bytes, int name)
    {
        int after = name + _name.Length;
        int first = Math.Max(0, name - MaxPrefix - 2);
        int tag = bytes[first..name].LastIndexOf((byte)'<');
        if (tag >= 0 && bytes[after] == (byte)'>')
        {
            ReadOnlySpan<byte> lead = bytes[(first + tag + 1)..name];
            bool isEnd = lead.Length > 0 && lead[0] == (byte)'/';
            ReadOnlySpan<byte> prefix = isEnd ? lead[1..] : lead;
            if (prefix.IsEmpty || (prefix[^1] == (byte)':' && prefix[..^1].IndexOfAnyExcept(s_prefix) < 0 && prefix.Length > 1))
            {
                _stop = _start + after + 1;
                _stopIsStartTag = !isEnd;
                return;
            }
        }

        _closed = true;
        _stop = _end;
    }

    // Reads more behind the bytes that are left, which move to the front. False when nothing came.
    private bool Fill()
    {
        if (_innerEnded || _buffer is not { } buffer)
        {
            return false;
        }

        int left = _end - _start;
        if (_start > 0)
        {
            buffer.AsSpan(_start, left).CopyTo(buffer);
            _start = 0;
            _end = left;
            _stop = 0;
        }

        int read = _inner.Read(buffer, _end, buffer.Length - _end);
        if (read <= 0)
        {
            _innerEnded = true;
            return false;
        }

        _end += read;
        return true;
    }
}
