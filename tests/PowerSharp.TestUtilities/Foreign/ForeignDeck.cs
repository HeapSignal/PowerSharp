// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Foreign;

/// <summary>
/// A deck of three slides as a program other than PowerPoint writes it, which a test changes part by part before it is packed: a title, bullets, a hyperlink,
/// a picture, a group and a shape on the first slide, a table and a chart on the second, a linked video, a connector and notes on the third.
/// </summary>
/// <remarks>The deck is written by hand and is valid as it is: it loads without a diagnostic. No part comes from a product.</remarks>
public sealed class ForeignDeck
{
    /// <summary>The name of the item of the first slide.</summary>
    public const string Slide1 = "ppt/slides/slide1.xml";

    /// <summary>The name of the item of the second slide.</summary>
    public const string Slide2 = "ppt/slides/slide2.xml";

    /// <summary>The name of the item of the relationships of the first slide.</summary>
    public const string Slide1Relationships = "ppt/slides/_rels/slide1.xml.rels";

    /// <summary>The name of the item of the presentation.</summary>
    public const string Main = "ppt/presentation.xml";

    /// <summary>The name of the item of the relationships of the presentation.</summary>
    public const string MainRelationships = "ppt/_rels/presentation.xml.rels";

    /// <summary>The name of the item of the content types.</summary>
    public const string ContentTypes = "[Content_Types].xml";

    /// <summary>The name of the item of the package relationships.</summary>
    public const string PackageRelationships = "_rels/.rels";

    /// <summary>The name of the item of the picture.</summary>
    public const string Picture = "ppt/media/image1.png";

    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    // Two by two pixels, red and white.
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAIAAAD91JpzAAAAE0lEQVR4nGM4ISf3//9/BiAGsgA5cAgDJitvbAAAAABJRU5ErkJggg==";

    private static readonly (string Name, string Text)[] s_parts = ReadParts();

    private readonly List<(string Name, byte[] Data)> _items = [];

    /// <summary>Initializes a new instance of the <see cref="ForeignDeck"/> class with the parts of the valid deck.</summary>
    public ForeignDeck()
    {
        foreach ((string name, string text) in s_parts)
        {
            _items.Add((name, Encoding.UTF8.GetBytes(Declaration + text)));
        }

        _items.Add((Picture, Convert.FromBase64String(Png)));
    }

    /// <summary>Gets the names of the items, in the order of the archive.</summary>
    public IReadOnlyList<string> Names => [.. _items.Select(static item => item.Name)];

    /// <summary>Gets the bytes of an item.</summary>
    /// <param name="name">The name of the item.</param>
    /// <returns>The bytes.</returns>
    public byte[] this[string name] => _items[Find(name)].Data;

    /// <summary>Replaces text of an item, which has to be there.</summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="old">The text to replace, everywhere.</param>
    /// <param name="text">The new text.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck Replace(string name, string old, string text)
    {
        return Edit(name, before => before.Contains(old, StringComparison.Ordinal)
            ? before.Replace(old, text, StringComparison.Ordinal)
            : throw new ArgumentException("The item " + name + " does not hold the text " + old + ".", nameof(old)));
    }

    /// <summary>Changes the text of an item.</summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="edit">Gives the new text for the old one.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck Edit(string name, Func<string, string> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        return EditBytes(name, bytes => Encoding.UTF8.GetBytes(edit(Encoding.UTF8.GetString(bytes))));
    }

    /// <summary>Changes the bytes of an item.</summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="edit">Gives the new bytes for the old ones.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck EditBytes(string name, Func<byte[], byte[]> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        int index = Find(name);
        _items[index] = (name, edit(_items[index].Data));
        return this;
    }

    /// <summary>Adds an item with an XML declaration.</summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="text">The text after the declaration.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck Add(string name, string text)
    {
        _items.Add((name, Encoding.UTF8.GetBytes(Declaration + text)));
        return this;
    }

    /// <summary>Gives an item another name in the archive. What refers to it stays as it is.</summary>
    /// <param name="name">The name of the item.</param>
    /// <param name="newName">The new name.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck Rename(string name, string newName)
    {
        int index = Find(name);
        _items[index] = (newName, _items[index].Data);
        return this;
    }

    /// <summary>Takes an item out of the archive.</summary>
    /// <param name="name">The name of the item.</param>
    /// <returns>This deck.</returns>
    public ForeignDeck Remove(string name)
    {
        _items.RemoveAt(Find(name));
        return this;
    }

    /// <summary>Packs the items, compressed, in their order.</summary>
    /// <param name="damage">Changes what the archive holds or says about an item, or <see langword="null"/>.</param>
    /// <returns>The bytes of the file.</returns>
    public byte[] Build(Action<string, ZipEntrySpec>? damage = null)
    {
        var zip = new ZipBuilder();
        foreach ((string name, byte[] data) in _items)
        {
            var entry = new ZipEntrySpec(name, data) { Method = ZipEntrySpec.MethodDeflate };
            damage?.Invoke(name, entry);
            _ = zip.Add(entry);
        }

        return zip.Build();
    }

    private static (string Name, string Text)[] ReadParts()
    {
        using Stream stream = typeof(ForeignDeck).Assembly.GetManifestResourceStream("ForeignDeck.txt")!;
        using var reader = new StreamReader(stream);
        var parts = new List<(string Name, string Text)>();
        _ = reader.ReadLine();
        while (reader.ReadLine() is { } header)
        {
            parts.Add((header["=== ".Length..], reader.ReadLine()!));
        }

        return [.. parts];
    }

    private int Find(string name)
    {
        int index = _items.FindIndex(item => item.Name == name);
        return index >= 0 ? index : throw new ArgumentException("The deck has no item " + name + ".", nameof(name));
    }
}
