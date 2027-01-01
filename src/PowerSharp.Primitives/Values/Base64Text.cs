// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Text;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// Decodes <c>xsd:base64Binary</c> text into caller buffers without building a string (FR-CORE-284). XML whitespace
/// (U+0020, U+0009, U+000D, U+000A) between the characters is skipped, so the line breaks of wrapped content need no
/// preparation. Content that arrives in pieces uses <see cref="Base64Decoder"/>.
/// </summary>
/// <remarks>
/// Invalid input is reported as <see cref="OperationStatus.InvalidData"/>; a reader reports it as PS0410. The alphabet is
/// the standard one of RFC 4648 section 4 ('A' to 'Z', 'a' to 'z', '0' to '9', '+', '/'): the URL-safe characters '-' and '_' are invalid.
/// </remarks>
public static class Base64Text
{
    /// <summary>Gets the number of bytes that text of a given length can decode to at most.</summary>
    /// <param name="encodedLength">The number of UTF-16 code units or UTF-8 bytes of the text, whitespace included.</param>
    /// <returns>The size of a buffer that always suffices for text of that length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encodedLength"/> is negative.</exception>
    public static int GetMaxDecodedLength(int encodedLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(encodedLength);
        return (int)((encodedLength * 3L) / 4);
    }

    /// <summary>Decodes a complete <c>xsd:base64Binary</c> text.</summary>
    /// <param name="source">The text. It must be complete: its length without whitespace is a multiple of four, padded with '=' as needed.</param>
    /// <param name="destination">The span that receives the bytes. <see cref="GetMaxDecodedLength"/> gives a size that always suffices.</param>
    /// <param name="bytesWritten">The number of bytes written, also when the status is not <see cref="OperationStatus.Done"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>, <see cref="OperationStatus.DestinationTooSmall"/> or
    /// <see cref="OperationStatus.InvalidData"/> (a character outside the alphabet, padding in the middle, or an incomplete group).
    /// Empty text and text of only whitespace decode to zero bytes.
    /// </returns>
    public static OperationStatus Decode(ReadOnlySpan<char> source, Span<byte> destination, out int bytesWritten)
    {
        var decoder = default(Base64Decoder);
        return decoder.Decode(source, destination, true, out _, out bytesWritten);
    }

    /// <summary>Decodes a complete <c>xsd:base64Binary</c> text in UTF-8.</summary>
    /// <param name="source">The text. It must be complete: its length without whitespace is a multiple of four, padded with '=' as needed.</param>
    /// <param name="destination">The span that receives the bytes. <see cref="GetMaxDecodedLength"/> gives a size that always suffices.</param>
    /// <param name="bytesWritten">The number of bytes written, also when the status is not <see cref="OperationStatus.Done"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>, <see cref="OperationStatus.DestinationTooSmall"/> or
    /// <see cref="OperationStatus.InvalidData"/> (a byte outside the alphabet, padding in the middle, or an incomplete group).
    /// Empty text and text of only whitespace decode to zero bytes.
    /// </returns>
    public static OperationStatus Decode(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten)
    {
        var decoder = default(Base64Decoder);
        return decoder.Decode(source, destination, true, out _, out bytesWritten);
    }
}

/// <summary>
/// A streaming <c>xsd:base64Binary</c> decoder (FR-CORE-284). It accepts the text in pieces of any size, also pieces that
/// end inside a group of four characters, between the two characters of padding or inside a run of whitespace, and writes
/// the bytes into buffers of the caller. The default value is a decoder at the start of a text.
/// </summary>
/// <remarks>
/// This is a mutable value type that holds the state between calls. Keep it in a local variable or a field that is not
/// <see langword="readonly"/> and do not copy it between calls. A decoder that reported <see cref="OperationStatus.InvalidData"/>
/// is not usable any more.
/// </remarks>
public struct Base64Decoder
{
    // Fewer characters are not worth the calls; a line of wrapped content has 64 or 76.
    private const int ShortestRun = 32;
    private const int PieceLength = 1024;

    private static readonly SearchValues<char> s_runEnds = SearchValues.Create(" \t\r\n=");
    private static readonly SearchValues<byte> s_runEndBytes = SearchValues.Create(" \t\r\n="u8);

    private int _count;
    private int _carry;
    private int _padding;
    private bool _ended;

    /// <summary>
    /// Gets a value that tells whether the text consumed so far is a complete <c>xsd:base64Binary</c> value: it ends at a
    /// group boundary or after the last padding character. It is true for a decoder that has consumed nothing.
    /// </summary>
    public readonly bool IsComplete => _ended || _count == 0;

    /// <summary>Decodes the next piece of a UTF-16 text.</summary>
    /// <param name="source">The piece. Whitespace is skipped.</param>
    /// <param name="destination">The span that receives the bytes of this call.</param>
    /// <param name="isFinalBlock"><see langword="true"/> when no more text follows, so that an incomplete group is an error.</param>
    /// <param name="charsConsumed">The number of characters of <paramref name="source"/> that were taken: all of them for <see cref="OperationStatus.Done"/>, the index of the offending character for <see cref="OperationStatus.InvalidData"/>.</param>
    /// <param name="bytesWritten">The number of bytes written to <paramref name="destination"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>: the whole piece was consumed (and, for the final block, the text is complete).
    /// <see cref="OperationStatus.DestinationTooSmall"/>: <paramref name="destination"/> is full; call again with the rest of the source and a new destination.
    /// <see cref="OperationStatus.InvalidData"/>: a character outside the alphabet, '=' in the wrong place, data after padding, or, for the final block, an incomplete group.
    /// </returns>
    public OperationStatus Decode(ReadOnlySpan<char> source, Span<byte> destination, bool isFinalBlock, out int charsConsumed, out int bytesWritten)
    {
        int written = 0;
        int nextRun = 0;
        for (int i = 0; i < source.Length; i++)
        {
            if (i >= nextRun && _count == 0 && !_ended && source.Length - i >= ShortestRun)
            {
                i += DecodeRun(source[i..], destination, ref written, out int length);
                nextRun = i + length;
                if (i == source.Length)
                {
                    break;
                }
            }

            Step step = Accept(source[i], destination, ref written);
            if (step != Step.Accepted)
            {
                charsConsumed = i;
                bytesWritten = written;
                return step == Step.DestinationFull ? OperationStatus.DestinationTooSmall : OperationStatus.InvalidData;
            }
        }

        charsConsumed = source.Length;
        bytesWritten = written;
        return isFinalBlock && !IsComplete ? OperationStatus.InvalidData : OperationStatus.Done;
    }

    /// <summary>Decodes the next piece of a UTF-8 text.</summary>
    /// <param name="source">The piece. Whitespace is skipped.</param>
    /// <param name="destination">The span that receives the bytes of this call.</param>
    /// <param name="isFinalBlock"><see langword="true"/> when no more text follows, so that an incomplete group is an error.</param>
    /// <param name="bytesConsumed">The number of bytes of <paramref name="source"/> that were taken: all of them for <see cref="OperationStatus.Done"/>, the index of the offending byte for <see cref="OperationStatus.InvalidData"/>.</param>
    /// <param name="bytesWritten">The number of bytes written to <paramref name="destination"/>.</param>
    /// <returns>See <see cref="Decode(ReadOnlySpan{char}, Span{byte}, bool, out int, out int)"/>.</returns>
    public OperationStatus Decode(ReadOnlySpan<byte> source, Span<byte> destination, bool isFinalBlock, out int bytesConsumed, out int bytesWritten)
    {
        int written = 0;
        int nextRun = 0;
        for (int i = 0; i < source.Length; i++)
        {
            if (i >= nextRun && _count == 0 && !_ended && source.Length - i >= ShortestRun)
            {
                int run = DecodeRun(source[i..], destination, ref written, out int length);
                i += run;
                if (length == 0 && i < source.Length)
                {
                    i += DecodeLines(source[i..], run, destination, ref written);
                }

                nextRun = i + length;
                if (i == source.Length)
                {
                    break;
                }
            }

            Step step = Accept(source[i], destination, ref written);
            if (step != Step.Accepted)
            {
                bytesConsumed = i;
                bytesWritten = written;
                return step == Step.DestinationFull ? OperationStatus.DestinationTooSmall : OperationStatus.InvalidData;
            }
        }

        bytesConsumed = source.Length;
        bytesWritten = written;
        return isFinalBlock && !IsComplete ? OperationStatus.InvalidData : OperationStatus.Done;
    }

    /// <summary>
    /// Decodes the lines at the start of a source that have one length, hold whole groups and nothing else, and end in the same line end: what wrapped content is but for its last line.
    /// </summary>
    /// <param name="source">The ASCII bytes.</param>
    /// <param name="destination">Receives the decoded bytes.</param>
    /// <param name="bytesConsumed">The length of the lines with their ends; 0 when the first line is not such a line or a group is open. The rest is for <see cref="Decode(ReadOnlySpan{byte}, Span{byte}, bool, out int, out int)"/>.</param>
    /// <param name="bytesWritten">The number of bytes that were decoded.</param>
    /// <returns>The number of lines.</returns>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    public readonly int DecodeLines(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesConsumed, out int bytesWritten)
    {
        bytesConsumed = 0;
        bytesWritten = 0;
        int feed = _count == 0 && !_ended ? source.IndexOf((byte)'\n') : -1;
        if (feed <= 0)
        {
            return 0;
        }

        int line = source[feed - 1] == (byte)'\r' ? feed - 1 : feed;
        int first = line == 0 || line % 4 != 0 ? 0 : DecodeGroups(source[..line], destination, ref bytesWritten);
        if (first != line || line == 0 || bytesWritten != line / 4 * 3)
        {
            bytesWritten = 0;
            return 0;
        }

        int more = DecodeLines(source[line..], line, destination, ref bytesWritten);
        bytesConsumed = more + feed + 1;
        return 1 + (more / (feed + 1));
    }

    // Decodes the whole groups in front of the next whitespace or padding with the vector code of the framework. It stops in front of a character outside the alphabet and when the destination is full, which the caller meets
    // with the next character. The result is the number of characters that were taken; behind length more of them there is nothing to gain from another call.
    private static int DecodeRun(ReadOnlySpan<char> source, Span<byte> destination, ref int written, out int length)
    {
        int end = source.IndexOfAny(s_runEnds);
        length = end < 0 ? source.Length : end;
        Span<byte> piece = stackalloc byte[PieceLength];
        int taken = 0;
        while (length - taken >= 4)
        {
            ReadOnlySpan<char> next = source.Slice(taken, Math.Min(length - taken, PieceLength) & ~3);
            _ = Ascii.FromUtf16(next, piece, out int narrowed);
            int consumed = DecodeGroups(piece[..(narrowed & ~3)], destination, ref written);
            taken += consumed;
            if (consumed < next.Length)
            {
                break;
            }
        }

        length -= taken;
        return taken;
    }

    private static int DecodeRun(ReadOnlySpan<byte> source, Span<byte> destination, ref int written, out int length)
    {
        int end = source.IndexOfAny(s_runEndBytes);
        length = end < 0 ? source.Length : end;
        int taken = DecodeGroups(source[..(length & ~3)], destination, ref written);
        length -= taken;
        return taken;
    }

    // Decodes the lines that follow a line, as long as they have its length and end as it does, which is so in all content but the last line. The source begins with the end of that line, and the result is where
    // the end of the last decoded line begins. A line that holds anything but whole groups is left to the caller.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int DecodeLines(ReadOnlySpan<byte> source, int line, Span<byte> destination, ref int written)
    {
        int end = source[0] == (byte)'\r' ? 2 : 1;
        int step = end + line;
        int decodedLength = line / 4 * 3;
        int taken = 0;
        while (source.Length - taken > step
            && source[taken + end - 1] == (byte)'\n'
            && source[taken] == source[0]
            && source[taken + step] == source[0]
            && (end == 1 || (source.Length - taken > step + 1 && source[taken + step + 1] == (byte)'\n'))
            && destination.Length - written >= decodedLength)
        {
            // Only groups without whitespace and padding give this many bytes.
            _ = Base64.DecodeFromUtf8(source.Slice(taken + end, line), destination[written..], out int consumed, out int decoded, isFinalBlock: false);
            if (consumed != line || decoded != decodedLength)
            {
                break;
            }

            written += decoded;
            taken += step;
        }

        return taken;
    }

    // Decodes groups of four characters without whitespace and padding, as many as are valid and fit.
    private static int DecodeGroups(ReadOnlySpan<byte> groups, Span<byte> destination, ref int written)
    {
        int fitting = Math.Min(groups.Length, (destination.Length - written) / 3 * 4);
        _ = Base64.DecodeFromUtf8(groups[..fitting], destination[written..], out int consumed, out int decoded, isFinalBlock: false);
        written += decoded;
        return consumed;
    }

    private static int SextetValue(int c)
    {
        if (c >= 'A' && c <= 'Z')
        {
            return c - 'A';
        }

        if (c >= 'a' && c <= 'z')
        {
            return c - 'a' + 26;
        }

        if (c >= '0' && c <= '9')
        {
            return c - '0' + 52;
        }

        if (c == '+')
        {
            return 62;
        }

        return c == '/' ? 63 : -1;
    }

    private Step Accept(int c, Span<byte> destination, ref int written)
    {
        if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
        {
            return Step.Accepted;
        }

        if (c == '=')
        {
            if (_ended || (_count != 2 && _count != 3))
            {
                return Step.Invalid;
            }

            _padding++;
            if (_padding == 4 - _count)
            {
                _ended = true;
            }

            return Step.Accepted;
        }

        int sextet = SextetValue(c);
        if (sextet < 0 || _ended || _padding > 0)
        {
            return Step.Invalid;
        }

        if (_count == 0)
        {
            _carry = sextet;
            _count = 1;
            return Step.Accepted;
        }

        if (written >= destination.Length)
        {
            return Step.DestinationFull;
        }

        switch (_count)
        {
            case 1:
                destination[written++] = (byte)((_carry << 2) | (sextet >> 4));
                _carry = sextet & 0xF;
                _count = 2;
                break;
            case 2:
                destination[written++] = (byte)((_carry << 4) | (sextet >> 2));
                _carry = sextet & 0x3;
                _count = 3;
                break;
            default:
                destination[written++] = (byte)((_carry << 6) | sextet);
                _carry = 0;
                _count = 0;
                break;
        }

        return Step.Accepted;
    }

    private enum Step
    {
        Accepted,
        DestinationFull,
        Invalid,
    }
}
