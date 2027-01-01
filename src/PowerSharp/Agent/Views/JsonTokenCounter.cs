// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Counts the tokens of the JSON of views and nodes, one after another in the same buffers.</summary>
/// <param name="estimator">What counts.</param>
internal sealed class JsonTokenCounter(ITokenEstimator estimator) : IDisposable
{
    private readonly ArrayBufferWriter<byte> _bytes = new();
    private Utf8JsonWriter? _writer;
    private char[] _text = [];

    /// <summary>Counts the tokens of <see cref="DeckView.ToJson"/>.</summary>
    /// <param name="view">The view.</param>
    internal int Count(DeckView view)
    {
        view.WriteJson(Start());
        return Finish();
    }

    /// <summary>Counts the tokens of a node with some of its fields.</summary>
    /// <param name="node">The node.</param>
    /// <param name="includes">Which fields count.</param>
    internal int Count(DeckViewNode node, Func<DeckViewField, bool> includes)
    {
        DeckViewJsonContext.WriteNode(Start(), node, includes);
        return Finish();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _writer?.Dispose();
    }

    private Utf8JsonWriter Start()
    {
        _bytes.ResetWrittenCount();
        _writer ??= DeckViewJsonContext.CreateWriter(_bytes);
        _writer.Reset();
        return _writer;
    }

    private int Finish()
    {
        _writer!.Flush();

        // Text has at most one character for each byte.
        if (_text.Length < _bytes.WrittenCount)
        {
            _text = new char[Math.Max(_bytes.WrittenCount, Math.Min(_text.Length * 2L, Array.MaxLength))];
        }

        return estimator.Count(_text.AsSpan(0, Encoding.UTF8.GetChars(_bytes.WrittenSpan, _text)));
    }
}
