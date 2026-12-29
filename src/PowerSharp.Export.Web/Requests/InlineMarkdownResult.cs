// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Requests;

/// <summary>
/// Takes the Markdown of an export whose text goes into the result in place of a file (T30.25.03, FR-WEB-346). Pictures are not kept: the text names them by their paths and has their
/// alternative texts, and <see cref="FilesLeftOut"/> counts them.
/// </summary>
internal sealed class InlineMarkdownResult : IExportOutput
{
    /// <summary>The most bytes of UTF-8 that a result has.</summary>
    internal const int MaxBytes = 1024 * 1024;

    private readonly ArrayBufferWriter<byte> _text = new();

    /// <summary>Gets a value indicating whether the text is longer than <see cref="MaxBytes"/>.</summary>
    public bool IsTooLong { get; private set; }

    /// <summary>Gets the number of files that the export would write beside the Markdown file.</summary>
    public int FilesLeftOut { get; private set; }

    /// <summary>Gets the size of the text in bytes.</summary>
    public long Length => Bytes.Length;

    /// <summary>Gets the bytes of the text.</summary>
    public ReadOnlySpan<byte> Bytes => _text.WrittenSpan;

    /// <summary>Gets the text.</summary>
    public string Text => Encoding.UTF8.GetString(Bytes);

    /// <inheritdoc/>
    public Stream CreateFile(string relativePath, string contentType)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        ArgumentNullException.ThrowIfNull(contentType);
        if (!contentType.StartsWith("text/markdown", StringComparison.Ordinal))
        {
            FilesLeftOut++;
            return Stream.Null;
        }

        _text.Clear();
        return new TextStream(this);
    }

    /// <inheritdoc/>
    public bool Exists(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        return false;
    }

    // Ends the export as soon as the text is too long, so that a great deck does not fill the memory first.
    private sealed class TextStream(InlineMarkdownResult owner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => owner.Length;

        public override long Position
        {
            get => owner.Length;
            set => throw new NotSupportedException();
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

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (owner.Length + buffer.Length > MaxBytes)
            {
                owner.IsTooLong = true;
                throw new IOException("The Markdown is longer than a result can be.");
            }

            owner._text.Write(buffer);
        }
    }
}
