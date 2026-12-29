// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.ExceptionServices;
using System.Xml;

namespace PowerSharp.Packaging.Xml;

/// <summary>The reader of a part for which the framework cannot create one: it stands before the first node and fails there with the failure of the framework (FR-PKG-441).</summary>
internal sealed class UnreadableXmlReader : XmlReader
{
    private readonly ExceptionDispatchInfo _failure;
    private readonly NameTable _names = new();
    private ReadState _state = ReadState.Initial;

    /// <summary>Initializes the reader.</summary>
    /// <param name="settings">The settings of the reader that could not be created.</param>
    /// <param name="failure">The failure, thrown by <see cref="Read"/>.</param>
    internal UnreadableXmlReader(XmlReaderSettings settings, Exception failure)
    {
        Settings = settings;
        _failure = ExceptionDispatchInfo.Capture(failure);
    }

    /// <inheritdoc />
    public override XmlReaderSettings? Settings { get; }

    /// <inheritdoc />
    public override int AttributeCount => 0;

    /// <inheritdoc />
    public override string BaseURI => string.Empty;

    /// <inheritdoc />
    public override int Depth => 0;

    /// <inheritdoc />
    public override bool EOF => false;

    /// <inheritdoc />
    public override bool IsEmptyElement => false;

    /// <inheritdoc />
    public override string LocalName => string.Empty;

    /// <inheritdoc />
    public override string NamespaceURI => string.Empty;

    /// <inheritdoc />
    public override XmlNameTable NameTable => _names;

    /// <inheritdoc />
    public override XmlNodeType NodeType => XmlNodeType.None;

    /// <inheritdoc />
    public override string Prefix => string.Empty;

    /// <inheritdoc />
    public override ReadState ReadState => _state;

    /// <inheritdoc />
    public override string Value => string.Empty;

    /// <inheritdoc />
    public override bool Read()
    {
        if (_state == ReadState.Closed)
        {
            return false;
        }

        _state = ReadState.Error;
        _failure.Throw();
        return false;
    }

    /// <inheritdoc />
    public override void Close()
    {
        _state = ReadState.Closed;
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        throw new ArgumentOutOfRangeException(nameof(i));
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        return null;
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        return null;
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        return null;
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        return false;
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        return false;
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        return false;
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        throw new InvalidOperationException("The reader is not on an entity reference.");
    }
}
