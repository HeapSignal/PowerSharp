// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Cli;

/// <summary>
/// The standard input, whose reads end when the command is cancelled. The system does not interrupt a read of a terminal or a pipe, so a command that waits for its input would hear
/// neither Ctrl+C nor <c>--timeout</c>.
/// </summary>
/// <param name="input">The input. It is not closed.</param>
/// <param name="cancellationToken">Cancels a read. What the system reads after that is lost, and the program ends without it.</param>
internal sealed class CancellableInput(Stream input, CancellationToken cancellationToken) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        // The read has a buffer of its own, because it can go on after this call has ended.
        byte[] own = new byte[buffer.Length];
        int count = Task.Run(() => input.Read(own, 0, own.Length), cancellationToken).WaitAsync(cancellationToken).GetAwaiter().GetResult();
        own.AsSpan(0, count).CopyTo(buffer);
        Array.Clear(own);
        return count;
    }

    public override void Flush()
    {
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
        throw new NotSupportedException();
    }
}
