// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Text;

namespace PowerSharp.Export.Web.Html;

/// <summary>Collects markup in a pooled array: a slide is more than the large-object size, and there is one after the other.</summary>
internal sealed class PooledTextWriter : TextWriter
{
    private const int FirstLength = 1024;

    private char[] _text = ArrayPool<char>.Shared.Rent(FirstLength);
    private int _length;

    /// <summary>Creates a writer whose lines end with LF.</summary>
    internal PooledTextWriter()
        : base(CultureInfo.InvariantCulture)
    {
        NewLine = "\n";
    }

    /// <inheritdoc/>
    public override Encoding Encoding => Encoding.Unicode;

    /// <inheritdoc/>
    public override void Write(char value)
    {
        if (_length == _text.Length)
        {
            Grow(1);
        }

        _text[_length++] = value;
    }

    /// <inheritdoc/>
    public override void Write(char[] buffer, int index, int count)
    {
        Write(buffer.AsSpan(index, count));
    }

    /// <inheritdoc/>
    public override void Write(string? value)
    {
        Write(value.AsSpan());
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<char> buffer)
    {
        if (buffer.Length > _text.Length - _length)
        {
            Grow(buffer.Length);
        }

        buffer.CopyTo(_text.AsSpan(_length));
        _length += buffer.Length;
    }

    /// <summary>Gets the text that was written.</summary>
    public override string ToString()
    {
        return new string(_text, 0, _length);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (_text.Length != 0)
        {
            ArrayPool<char>.Shared.Return(_text);
            (_text, _length) = ([], 0);
        }

        base.Dispose(disposing);
    }

    private void Grow(int count)
    {
        char[] larger = ArrayPool<char>.Shared.Rent(Math.Max(checked(_length + count), (int)Math.Min(Array.MaxLength, 2L * _text.Length)));
        _text.AsSpan(0, _length).CopyTo(larger);
        ArrayPool<char>.Shared.Return(_text);
        _text = larger;
    }
}
