// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PowerSharp.Mcp.Transports;

namespace PowerSharp.Mcp.Protocol;

/// <summary>
/// A connection over two streams that still answers after the client closed its side (FR-AIS-120). The transport of the SDK counts as closed from that moment and drops every
/// answer. Here the server learns that no more requests come, which ends its subscriptions, while the way to the client stays open until the connection is disposed.
/// </summary>
internal sealed class AnsweringTransport : ITransport
{
    private readonly Channel<JsonRpcMessage> _incoming = Channel.CreateUnbounded<JsonRpcMessage>(new UnboundedChannelOptions { SingleWriter = true });
    private readonly EndingInput _input;
    private readonly StreamServerTransport _inner;
    private readonly Task _passing;

    internal AnsweringTransport(Stream input, Stream output, string name)
    {
        _input = new EndingInput(input);
        _inner = new StreamServerTransport(_input, output, name);
        _passing = PassAsync();
    }

    public string? SessionId => _inner.SessionId;

    public ChannelReader<JsonRpcMessage> MessageReader => _incoming.Reader;

    /// <summary>Gets a task that ends when the client closed its side.</summary>
    internal Task Ended => _input.Ended;

    public Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default)
    {
        return _inner.SendMessageAsync(message, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _inner.DisposeAsync().ConfigureAwait(false);
        await _passing.ConfigureAwait(false);
    }

    private async Task PassAsync()
    {
        try
        {
            bool isOpen = true;
            while (isOpen)
            {
                Task<bool> waiting = _inner.MessageReader.WaitToReadAsync().AsTask();
                _ = await Task.WhenAny(waiting, _input.Ended).ConfigureAwait(false);

                // The transport passes each message on before it reads again, so after the end all of them are here.
                isOpen = !_input.Ended.IsCompleted && await waiting.ConfigureAwait(false);
                while (_inner.MessageReader.TryRead(out JsonRpcMessage? message))
                {
                    _ = _incoming.Writer.TryWrite(message);
                }
            }

            _ = _incoming.Writer.TryComplete();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The server has to know why the connection broke.
            _ = _incoming.Writer.TryComplete(exception);
        }
    }
}
