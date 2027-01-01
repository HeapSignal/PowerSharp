// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The markup-compatibility values that the <see cref="MceXmlReader"/> has seen in a part so far: every <c>mc:Ignorable</c>,
/// <c>mc:ProcessContent</c>, <c>mc:MustUnderstand</c>, <c>mc:PreserveElements</c> and <c>mc:PreserveAttributes</c> token, so that writers
/// can re-emit them with the content they preserve (spec 06 section 6.7, FR-PKG-240, FR-PKG-241).
/// </summary>
/// <remarks>
/// <para>
/// Each list holds pairs of the token as written and the namespace name it resolved to in the scope of the element that carried it: a
/// prefix (<c>w14</c>) for <see cref="Ignorable"/> and <see cref="MustUnderstand"/>, a qualified name (<c>v:shape</c>) or a wildcard
/// (<c>w14:*</c>) for the others. A token is listed once per namespace it resolved to, in the order the reader first met it, so the lists
/// are the same for the same part whatever reads it. A token whose prefix was not declared is not listed (PS0650).
/// </para>
/// <para>The lists grow while the part is read; read them when the reader is done.</para>
/// </remarks>
public sealed class McePartContext
{
    private Values? _ignorable;
    private Values? _processContent;
    private Values? _mustUnderstand;
    private Values? _preserveElements;
    private Values? _preserveAttributes;

    internal McePartContext()
    {
    }

    /// <summary>Gets the prefixes of <c>mc:Ignorable</c> and the namespaces they name.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Ignorable => Get(ref _ignorable).View;

    /// <summary>Gets the qualified names of <c>mc:ProcessContent</c> and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> ProcessContent => Get(ref _processContent).View;

    /// <summary>Gets the prefixes of <c>mc:MustUnderstand</c> and the namespaces they name.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> MustUnderstand => Get(ref _mustUnderstand).View;

    /// <summary>Gets the qualified names of <c>mc:PreserveElements</c> and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> PreserveElements => Get(ref _preserveElements).View;

    /// <summary>Gets the qualified names of <c>mc:PreserveAttributes</c> and the namespaces of their prefixes.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> PreserveAttributes => Get(ref _preserveAttributes).View;

    /// <summary>Gets a value indicating whether the part has had no markup-compatibility value so far.</summary>
    public bool IsEmpty =>
        (_ignorable?.View.Count ?? 0) == 0
        && (_processContent?.View.Count ?? 0) == 0
        && (_mustUnderstand?.View.Count ?? 0) == 0
        && (_preserveElements?.View.Count ?? 0) == 0
        && (_preserveAttributes?.View.Count ?? 0) == 0;

    /// <summary>Records a resolved token; a pair already recorded is not added again.</summary>
    /// <param name="kind">The attribute the token came from.</param>
    /// <param name="token">The token as written.</param>
    /// <param name="namespaceUri">The namespace its prefix resolved to.</param>
    internal void Add(MceAttributeKind kind, string token, string namespaceUri)
    {
        Values values = kind switch
        {
            MceAttributeKind.Ignorable => Get(ref _ignorable),
            MceAttributeKind.ProcessContent => Get(ref _processContent),
            MceAttributeKind.MustUnderstand => Get(ref _mustUnderstand),
            MceAttributeKind.PreserveElements => Get(ref _preserveElements),
            MceAttributeKind.PreserveAttributes => Get(ref _preserveAttributes),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        values.Add(token, namespaceUri);
    }

    // Each part has one of these objects, and most have none or one of the attributes. The views are live, so asking for one makes it.
    private static Values Get(ref Values? values)
    {
        return Volatile.Read(ref values) ?? Interlocked.CompareExchange(ref values, new Values(), null) ?? values;
    }

    // One list of distinct pairs in first-seen order, with a read-only view that callers cannot cast back to the list.
    private sealed class Values
    {
        private readonly List<KeyValuePair<string, string>> _items = [];
        private readonly HashSet<(string Token, string NamespaceUri)> _seen = [];

        public Values()
        {
            View = new ReadOnlyCollection<KeyValuePair<string, string>>(_items);
        }

        public ReadOnlyCollection<KeyValuePair<string, string>> View { get; }

        public void Add(string token, string namespaceUri)
        {
            if (_seen.Add((token, namespaceUri)))
            {
                _items.Add(new KeyValuePair<string, string>(token, namespaceUri));
            }
        }
    }
}
