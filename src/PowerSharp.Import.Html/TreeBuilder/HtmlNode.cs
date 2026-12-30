// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>The kinds of nodes in the tree that <see cref="HtmlTreeBuilder"/> builds.</summary>
internal enum HtmlNodeKind
{
    /// <summary>The document: the root, whose children are comments before and after the <c>html</c> element and that element.</summary>
    Document = 0,

    /// <summary>An element of the HTML namespace: <see cref="HtmlNode.Name"/>, <see cref="HtmlNode.Attributes"/> and <see cref="HtmlNode.Children"/>.</summary>
    Element = 1,

    /// <summary>A run of text: <see cref="HtmlNode.Text"/>. Adjacent text is merged, so two text nodes are never siblings.</summary>
    Text = 2,

    /// <summary>A comment: <see cref="HtmlNode.Text"/> holds its data. Comments are kept so that clipboard fragment markers can be found.</summary>
    Comment = 3,
}

/// <summary>
/// A node of the HTML document tree (spec 31 FR-IMP-346, section 6.12): the document, an element, a text run or a comment. Only HTML elements appear; foreign
/// content and the other skipped subtrees are not in the tree.
/// </summary>
/// <remarks>
/// The tree builder creates and links the nodes; after <see cref="HtmlTreeBuilder.Build"/> returns the tree does not change. The members that walk the tree
/// (<see cref="Descendants"/>, <see cref="TextContent"/>) iterate with an explicit stack, so a deep tree cannot exhaust the call stack.
/// </remarks>
internal sealed class HtmlNode : IReadOnlyList<HtmlNode>
{
    // The children: null, the only one, or an array with room for more. Most nodes have none or one, and a document has thousands of nodes.
    private object? _children;
    private int _childCount;

    // The text, or a builder while more of it can come.
    private object _text;

    private HtmlNode(HtmlNodeKind kind, string? name, HtmlAttribute[] attributes, string text, int level)
    {
        Kind = kind;
        Name = name;
        Attributes = attributes;
        _text = text;
        Level = level;
    }

    /// <summary>Gets the kind of the node.</summary>
    public HtmlNodeKind Kind { get; }

    /// <summary>Gets the local name of an element, ASCII-lowercased; <see langword="null"/> for the other kinds.</summary>
    public string? Name { get; }

    /// <summary>Gets the attributes of an element in source order (the first of duplicates wins); empty for the other kinds.</summary>
    public IReadOnlyList<HtmlAttribute> Attributes { get; private set; }

    /// <summary>Gets the parent node, or <see langword="null"/> for the document.</summary>
    public HtmlNode? Parent { get; private set; }

    /// <summary>Gets the child nodes in document order; empty for text and comments.</summary>
    public IReadOnlyList<HtmlNode> Children => this;

    /// <summary>Gets the characters of a text node or the data of a comment; empty for the other kinds.</summary>
    public string Text
    {
        get
        {
            if (_text is StringBuilder)
            {
                _text = _text.ToString()!;
            }

            return (string)_text;
        }
    }

    /// <summary>
    /// Gets the nesting level of an element as <see cref="HtmlImportLimits.MaxNestingDepth"/> counts it: 0 for the document, <c>html</c>, <c>head</c> and
    /// <c>body</c>, 1 for their children, and one more per element below; the level of the parent for text and comments.
    /// </summary>
    public int Level { get; }

    /// <summary>Gets a value indicating whether this is a <c>p</c> element that the tree builder created before a table to hold text found outside its cells.</summary>
    public bool IsFosterParagraph { get; private init; }

    /// <summary>Gets or sets a value indicating whether the element is on the tree builder's stack of open elements; used only while the tree is built.</summary>
    internal bool IsOpen { get; set; }

    /// <summary>Gets or sets what gave the element its <see cref="Path"/>.</summary>
    internal ElementPaths? PathOwner { get; set; }

    /// <summary>Gets or sets the number that <see cref="ElementPaths"/> gave the element.</summary>
    internal int Path { get; set; }

    /// <summary>Gets the first child, or <see langword="null"/> when there is none.</summary>
    public HtmlNode? FirstChild => _childCount > 0 ? ChildAt(0) : null;

    /// <summary>Gets the last child, or <see langword="null"/> when there is none.</summary>
    public HtmlNode? LastChild => _childCount > 0 ? ChildAt(_childCount - 1) : null;

    int IReadOnlyCollection<HtmlNode>.Count => _childCount;

    HtmlNode IReadOnlyList<HtmlNode>.this[int index] => (uint)index < (uint)_childCount ? ChildAt(index) : throw new ArgumentOutOfRangeException(nameof(index), index, "The node has no such child.");

    /// <summary>Gets the concatenated text of all text nodes below this node in document order (comments are not text).</summary>
    public string TextContent
    {
        get
        {
            if (Kind == HtmlNodeKind.Text)
            {
                return Text;
            }

            var builder = new StringBuilder();
            foreach (HtmlNode node in Descendants())
            {
                if (node.Kind == HtmlNodeKind.Text)
                {
                    builder.Append(node.Text);
                }
            }

            return builder.ToString();
        }
    }

    /// <summary>Tells whether the node is an element with a name.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <returns><see langword="true"/> for an element named <paramref name="name"/>.</returns>
    public bool IsElement(string name)
    {
        return Kind == HtmlNodeKind.Element && string.Equals(Name, name, StringComparison.Ordinal);
    }

    /// <summary>Gets the value of an attribute of an element.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <returns>The value, or <see langword="null"/> when the element has no such attribute.</returns>
    public string? GetAttribute(string name)
    {
        IReadOnlyList<HtmlAttribute> attributes = Attributes;
        for (int i = 0; i < attributes.Count; i++)
        {
            if (string.Equals(attributes[i].Name, name, StringComparison.Ordinal))
            {
                return attributes[i].Value;
            }
        }

        return null;
    }

    /// <summary>Enumerates the nodes below this node in document order (pre-order), without this node, iteratively.</summary>
    /// <returns>The descendants.</returns>
    public IEnumerable<HtmlNode> Descendants()
    {
        if (_childCount == 0)
        {
            yield break;
        }

        var stack = new Stack<(HtmlNode Node, int Index)>();
        stack.Push((this, 0));
        while (stack.Count > 0)
        {
            (HtmlNode node, int index) = stack.Pop();
            if (index >= node._childCount)
            {
                continue;
            }

            stack.Push((node, index + 1));
            HtmlNode child = node.ChildAt(index);
            yield return child;
            if (child._childCount > 0)
            {
                stack.Push((child, 0));
            }
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Kind switch
        {
            HtmlNodeKind.Document => "#document",
            HtmlNodeKind.Element => "<" + Name + ">",
            HtmlNodeKind.Comment => "<!--" + Text + "-->",
            _ => Text,
        };
    }

    internal static HtmlNode CreateDocument()
    {
        return new HtmlNode(HtmlNodeKind.Document, null, [], string.Empty, 0);
    }

    internal static HtmlNode CreateElement(string name, HtmlAttribute[] attributes, int level, bool fosterParagraph = false)
    {
        return new HtmlNode(HtmlNodeKind.Element, name, attributes, string.Empty, level) { IsFosterParagraph = fosterParagraph };
    }

    internal static HtmlNode CreateComment(string data, int level)
    {
        return new HtmlNode(HtmlNodeKind.Comment, null, [], data, level);
    }

    // Appends a child, or inserts it before a child of this node.
    internal void Insert(HtmlNode child, HtmlNode? before)
    {
        child.Parent = this;
        int index = before is null ? -1 : LastIndexOf(before);
        InsertAt(index < 0 ? _childCount : index, child);
    }

    // "Insert a character": text goes into the text node just before the insertion point when there is one, else into a new text node.
    // The string of the whole text, when there is one, becomes that of the node.
    internal void InsertText(ReadOnlySpan<char> text, HtmlNode? before, string? whole = null)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int index = before is null ? _childCount : LastIndexOf(before);
        if (index < 0)
        {
            index = _childCount;
        }

        if (index > 0 && ChildAt(index - 1) is { Kind: HtmlNodeKind.Text } previous)
        {
            previous.AppendText(text);
            return;
        }

        var node = new HtmlNode(HtmlNodeKind.Text, null, [], whole ?? text.ToString(), Level) { Parent = this };
        InsertAt(index, node);
    }

    // Adds the attributes that the element does not have yet (a repeated <html> or <body> start tag), at most up to a total count.
    internal bool MergeAttributes(IReadOnlyList<HtmlAttribute> attributes, int maxCount)
    {
        if (attributes.Count == 0)
        {
            return true;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (HtmlAttribute attribute in Attributes)
        {
            names.Add(attribute.Name);
        }

        List<HtmlAttribute>? merged = null;
        bool dropped = false;
        foreach (HtmlAttribute attribute in attributes)
        {
            if (!names.Add(attribute.Name))
            {
                continue;
            }

            merged ??= [.. Attributes];
            if (merged.Count >= maxCount)
            {
                dropped = true;
                break;
            }

            merged.Add(attribute);
        }

        if (merged is not null)
        {
            Attributes = merged.ToArray();
        }

        return !dropped;
    }

    // Gets the child just before a child of this node, or null.
    internal HtmlNode? ChildBefore(HtmlNode child)
    {
        int index = LastIndexOf(child);
        return index > 0 ? ChildAt(index - 1) : null;
    }

    IEnumerator<HtmlNode> IEnumerable<HtmlNode>.GetEnumerator()
    {
        for (int i = 0; i < _childCount; i++)
        {
            yield return ChildAt(i);
        }
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable<HtmlNode>)this).GetEnumerator();
    }

    private HtmlNode ChildAt(int index)
    {
        return _children is HtmlNode[] children ? children[index] : (HtmlNode)_children!;
    }

    // Searches from the end, where the insertion points are.
    private int LastIndexOf(HtmlNode child)
    {
        int index = _childCount - 1;
        while (index >= 0 && !ReferenceEquals(ChildAt(index), child))
        {
            index--;
        }

        return index;
    }

    private void InsertAt(int index, HtmlNode child)
    {
        if (_childCount == 0)
        {
            _children = child;
            _childCount = 1;
            return;
        }

        if (_children is not HtmlNode[] children)
        {
            children = new HtmlNode[4];
            children[0] = (HtmlNode)_children!;
            _children = children;
        }
        else if (_childCount == children.Length)
        {
            Array.Resize(ref children, 2 * _childCount);
            _children = children;
        }

        Array.Copy(children, index, children, index + 1, _childCount - index);
        children[index] = child;
        _childCount++;
    }

    private void AppendText(ReadOnlySpan<char> text)
    {
        if (_text is not StringBuilder builder)
        {
            _text = builder = new StringBuilder((string)_text);
        }

        builder.Append(text);
    }
}
