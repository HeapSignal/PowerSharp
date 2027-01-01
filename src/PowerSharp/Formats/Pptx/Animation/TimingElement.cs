// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// An element that the readers of the timing tree read: one of a <see cref="TimingDocument"/>, which a file gives, or an <see cref="XElement"/>, which the writer or another format made. The readers do not see the difference.
/// </summary>
internal readonly struct TimingElement
{
    private readonly object? _store;
    private readonly int _index;

    /// <summary>Initializes an element of a tree.</summary>
    /// <param name="element">The element.</param>
    public TimingElement(XElement element)
    {
        _store = element;
        _index = 0;
    }

    /// <summary>Initializes an element of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The place of the element in the order of the document.</param>
    public TimingElement(TimingDocument document, int index)
    {
        _store = document;
        _index = index;
    }

    /// <summary>Gets the element of the tree, which a document makes when it is asked for the first time; <see langword="null"/> for the default value.</summary>
    public XElement? Source => _store is TimingDocument document ? document.ElementAt(_index) : (XElement?)_store;

    /// <summary>Gets the document, or <see langword="null"/> for an element of a tree.</summary>
    public TimingDocument? Document => _store as TimingDocument;

    /// <summary>Gets the place in the order of the document.</summary>
    public int Index => _index;

    /// <summary>Gets the name.</summary>
    public XName Name => _store is TimingDocument document ? document.NameOf(_index) : ((XElement)_store!).Name;

    /// <summary>Gets the text of an element without child elements.</summary>
    public string Value => _store is TimingDocument document ? document.TextOf(_index) : ((XElement)_store!).Value;

    /// <summary>Gets the first child element.</summary>
    public TimingElement? FirstChild
    {
        get
        {
            if (_store is TimingDocument document)
            {
                int child = document.FirstChildOf(_index);
                return child < 0 ? null : new TimingElement(document, child);
            }

            return ElementFrom(((XElement)_store!).FirstNode);
        }
    }

    /// <summary>Gets the next element with the same parent.</summary>
    public TimingElement? Next
    {
        get
        {
            if (_store is TimingDocument document)
            {
                int next = document.NextOf(_index);
                return next < 0 ? null : new TimingElement(document, next);
            }

            return ElementFrom(((XElement)_store!).NextNode);
        }
    }

    /// <summary>Gets the child elements.</summary>
    /// <returns>The elements.</returns>
    public Children Elements()
    {
        return new Children(FirstChild, null);
    }

    /// <summary>Gets the child elements of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The elements.</returns>
    public Children Elements(XName name)
    {
        return new Children(FirstChild, name);
    }

    /// <summary>Gets the first child element of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The element, or <see langword="null"/>.</returns>
    public TimingElement? Element(XName name)
    {
        if (_store is TimingDocument document)
        {
            int child = document.FirstChildOf(_index);
            while (child >= 0 && !ReferenceEquals(document.NameOf(child), name))
            {
                child = document.NextOf(child);
            }

            return child < 0 ? null : new TimingElement(document, child);
        }

        return ((XElement)_store!).Element(name) is { } element ? new TimingElement(element) : null;
    }

    /// <summary>Tells which attributes of <see cref="TimingAttributeSet"/> the element has.</summary>
    /// <returns>The attributes.</returns>
    public TimingAttributeSet AttributeSet()
    {
        if (_store is TimingDocument document)
        {
            return document.AttributesOf(_index);
        }

        TimingAttributeSet found = TimingAttributeSet.None;
        for (XAttribute? attribute = ((XElement)_store!).FirstAttribute; attribute is not null; attribute = attribute.NextAttribute)
        {
            found |= TimingAttributeSets.Of(attribute.Name);
        }

        return found;
    }

    /// <summary>Gets the text of an attribute.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The text, or <see langword="null"/> when the element does not declare it.</returns>
    public string? Attribute(XName name)
    {
        return _store is TimingDocument document ? document.AttributeText(_index, name) : ((XElement)_store!).Attribute(name)?.Value;
    }

    /// <summary>Gets the characters of an attribute, which are valid until the next call for an element of the same document.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The characters.</param>
    /// <returns><see langword="false"/> when the element does not declare it.</returns>
    public bool TryGetAttribute(XName name, out ReadOnlySpan<char> value)
    {
        if (_store is TimingDocument document)
        {
            return document.TryGetAttribute(_index, name, out value);
        }

        XAttribute? attribute = ((XElement)_store!).Attribute(name);
        value = attribute is null ? default : attribute.Value;
        return attribute is not null;
    }

    /// <summary>Notes that the model has an item for the element.</summary>
    public void MarkItem()
    {
        if (_store is TimingDocument document)
        {
            document.MarkItem(_index);
        }
        else
        {
            TimingXml.MarkItem((XElement)_store!);
        }
    }

    /// <summary>Notes that a value of the item was set (<see cref="TimingDocument.IsChanged"/>). An element of a tree needs no note, because its items are always compared.</summary>
    public void MarkChanged()
    {
        (_store as TimingDocument)?.MarkChanged(_index);
    }

    /// <summary>Gets what the reader noted on the element (<see cref="TimingValue"/>).</summary>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public object? GetNote()
    {
        return _store is TimingDocument document ? document.GetNote(_index) : ((XElement)_store!).Annotation<TimingValue>()?.Value;
    }

    /// <summary>Notes a value on the element, which has none.</summary>
    /// <param name="value">The value.</param>
    public void SetNote(object value)
    {
        if (_store is TimingDocument document)
        {
            document.SetNote(_index, value);
        }
        else
        {
            ((XElement)_store!).AddAnnotation(new TimingValue(value));
        }
    }

    /// <summary>Gets the element as one of a tree, on its own for an element of a document.</summary>
    /// <returns>The element, which is not changed.</returns>
    public XElement ToTree()
    {
        return _store is TimingDocument document ? document.ToTree(_index) : (XElement)_store!;
    }

    private static TimingElement? ElementFrom(XNode? node)
    {
        while (node is not null and not XElement)
        {
            node = node.NextNode;
        }

        return node is XElement element ? new TimingElement(element) : null;
    }

    /// <summary>Child elements.</summary>
    /// <param name="first">The first child.</param>
    /// <param name="name">The name of the wanted ones, or <see langword="null"/> for all.</param>
    public struct Children(TimingElement? first, XName? name)
    {
        private TimingElement? _next = first;

        /// <summary>Gets the element.</summary>
        public TimingElement Current { get; private set; }

        /// <summary>Gets the enumerator.</summary>
        /// <returns>The same value.</returns>
        public readonly Children GetEnumerator()
        {
            return this;
        }

        /// <summary>Moves to the next element.</summary>
        /// <returns><see langword="false"/> behind the last one.</returns>
        public bool MoveNext()
        {
            while (_next is { } element)
            {
                _next = element.Next;
                if (name is null || element.Name == name)
                {
                    Current = element;
                    return true;
                }
            }

            return false;
        }
    }
}

/// <summary>Goes through the descendants of an element in the order of the document, and knows the elements around each.</summary>
internal sealed class TimingWalk
{
    private readonly TimingDocument? _document;

    // The open elements, by their numbers in the document or as they are.
    private readonly List<int> _indexes = [];
    private readonly List<XElement>? _elements;
    private int _index;
    private XElement? _element;

    /// <summary>Initializes a walk.</summary>
    /// <param name="root">The element to start at.</param>
    public TimingWalk(TimingElement root)
    {
        _document = root.Document;
        _index = root.Index;
        if (_document is null)
        {
            _element = root.Source;
            _elements = [];
        }
    }

    /// <summary>Gets the element that the walk is at.</summary>
    public TimingElement Current => _document is { } document ? new TimingElement(document, _index) : new TimingElement(_element!);

    /// <summary>Gets the name of the element that the walk is at.</summary>
    public XName Name => _document is { } document ? document.NameOf(_index) : _element!.Name;

    /// <summary>Gets how many elements the current one lies in.</summary>
    public int Depth => _elements is { } elements ? elements.Count : _indexes.Count;

    /// <summary>Gets the name of an element that the current one lies in.</summary>
    /// <param name="up">1 for the parent, 2 for its parent.</param>
    /// <returns>The name.</returns>
    public XName NameAbove(int up)
    {
        return _document is { } document ? document.NameOf(_indexes[^up]) : _elements![^up].Name;
    }

    /// <summary>Goes to the next element in document order.</summary>
    /// <returns><see langword="false"/> after the last one.</returns>
    public bool MoveNext()
    {
        return _document is { } document ? MoveNext(document) : MoveNextElement();
    }

    private bool MoveNext(TimingDocument document)
    {
        int child = document.FirstChildOf(_index);
        if (child >= 0)
        {
            _indexes.Add(_index);
            _index = child;
            return true;
        }

        while (_indexes.Count > 0)
        {
            int next = document.NextOf(_index);
            if (next >= 0)
            {
                _index = next;
                return true;
            }

            _index = _indexes[^1];
            _indexes.RemoveAt(_indexes.Count - 1);
        }

        return false;
    }

    private bool MoveNextElement()
    {
        if (new TimingElement(_element!).FirstChild is { } child)
        {
            _elements!.Add(_element!);
            _element = child.Source;
            return true;
        }

        while (_elements!.Count > 0)
        {
            if (new TimingElement(_element!).Next is { } next)
            {
                _element = next.Source;
                return true;
            }

            _element = _elements[^1];
            _elements.RemoveAt(_elements.Count - 1);
        }

        return false;
    }
}
