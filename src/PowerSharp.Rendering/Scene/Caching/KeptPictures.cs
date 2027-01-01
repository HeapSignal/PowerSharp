// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The decoded pictures of a presentation that more than one session has drawn (NFR-NAT-001). Each render of a slide is a session of its own, and most of its time went into decoding the same
/// pictures again: an editor or an agent draws the same slide after each change.
/// </summary>
/// <remarks>
/// <para>
/// A picture is kept from the second decode on, so that a deck that is drawn once holds and copies nothing. Only weak references to the pixels are kept: the garbage collector takes them when it
/// collects large arrays, and the next session decodes again. At most <see cref="MaxBytes"/> are followed for a presentation.
/// </para>
/// <para>
/// The key has the digest of the file, the crop, the effects and the size, and what the options of a session change about decoding. A session with a sink for diagnostics keeps nothing, because
/// a decoder may have something to report each time.
/// </para>
/// </remarks>
internal sealed class KeptPictures
{
    /// <summary>The most bytes of pixels of a presentation.</summary>
    internal const long MaxBytes = 32L * 1024 * 1024;

    /// <summary>The least bytes of a picture: a smaller array would go with the next collection, and it is decoded soon.</summary>
    internal const int MinBytes = 128 * 1024;

    private const int MaxEntries = 64;

    private static readonly ConditionalWeakTable<Presentation, KeptPictures> s_kept = [];

    private readonly Lock _gate = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _entries = [];

    // The one that was used last is the first.
    private readonly LinkedList<Entry> _recency = [];
    private long _bytes;
    private long _reuses;

    private KeptPictures()
    {
    }

    /// <summary>Gets how often a picture was not decoded again, for tests.</summary>
    internal long Reuses => Interlocked.Read(ref _reuses);

    /// <summary>Gets the pictures of a presentation.</summary>
    internal static KeptPictures For(Presentation presentation)
    {
        return s_kept.GetValue(presentation, static _ => new KeptPictures());
    }

    /// <summary>Gets the keeper of a session, or <see langword="null"/> when the session must decode each picture itself.</summary>
    internal static IPixelKeeper? ForSession(SessionSnapshot snapshot)
    {
        return snapshot.Options.Diagnostics is null
            ? new Session(For(snapshot.Presentation), snapshot.Options.ApplyImageOrientation, ImageDecoderSet.Of(snapshot.Presentation.ImageDecoders))
            : null;
    }

    /// <summary>Forgets everything, so that the next session decodes as the first one did.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _recency.Clear();
            _bytes = 0;
        }
    }

    private (byte[] Pixels, Size2I Size)? Find(in Key key)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out LinkedListNode<Entry>? node) || node.Value.Pixels?.TryGetTarget(out byte[]? pixels) != true)
            {
                return null;
            }

            _recency.Remove(node);
            _recency.AddFirst(node);
            return (pixels!, node.Value.Size);
        }
    }

    private void Offer(in Key key, MaterializedImage image)
    {
        int length = checked((int)image.ByteCount);
        if (length is < MinBytes || length > MaxBytes)
        {
            return;
        }

        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out LinkedListNode<Entry>? known))
            {
                // Seen once.
                Add(new Entry(key));
                return;
            }

            if (known.Value.Pixels?.TryGetTarget(out _) == true)
            {
                return;
            }

            Remove(known);
        }

        byte[] pixels = GC.AllocateUninitializedArray<byte>(length);
        image.Pixels.CopyTo(pixels);
        lock (_gate)
        {
            if (!_entries.ContainsKey(key))
            {
                Add(new Entry(key) { Pixels = new WeakReference<byte[]>(pixels), Size = image.Size, Length = length });
            }
        }
    }

    private void Add(Entry entry)
    {
        _entries.Add(entry.Key, _recency.AddFirst(entry));
        _bytes += entry.Length;
        while ((_bytes > MaxBytes || _entries.Count > MaxEntries) && _recency.Last is { } last)
        {
            Remove(last);
        }
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _ = _entries.Remove(node.Value.Key);
        _recency.Remove(node);
        _bytes -= node.Value.Length;
    }

    private readonly record struct Key(ImageResource Image, Size2I Size, bool AppliesOrientation, ImageDecoderSet Decoders);

    private sealed class Entry(Key key)
    {
        internal Key Key { get; } = key;

        // Rows without padding. Null: the picture was seen once.
        internal WeakReference<byte[]>? Pixels { get; init; }

        // The decoder may give fewer pixels than were asked for.
        internal Size2I Size { get; init; }

        internal int Length { get; init; }
    }

    private sealed class Session(KeptPictures pictures, bool appliesOrientation, ImageDecoderSet decoders) : IPixelKeeper
    {
        // As those of the materializer, whose place a kept picture takes.
        private readonly BudgetedBufferPool _buffers = new ResourceBudget(ResourceLimits.Server with { MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None).Buffers;

        public bool Contains(ImageResource image, Size2I size)
        {
            return pictures.Find(KeyOf(image, size)) is not null;
        }

        public MaterializedImage? Find(ImageResource image, Size2I size)
        {
            if (pictures.Find(KeyOf(image, size)) is not { } kept)
            {
                return null;
            }

            RentedBuffer<byte> buffer = _buffers.Rent<byte>(kept.Pixels.Length);
            kept.Pixels.CopyTo(buffer.Span);
            _ = Interlocked.Increment(ref pictures._reuses);
            return new MaterializedImage(buffer, kept.Size, kept.Size.Width * 4);
        }

        public void Offer(ImageResource image, Size2I size, MaterializedImage pixels)
        {
            if (pixels.Stride == pixels.Size.Width * 4)
            {
                pictures.Offer(KeyOf(image, size), pixels);
            }
        }

        private Key KeyOf(ImageResource image, Size2I size)
        {
            return new Key(image, size, appliesOrientation, decoders);
        }
    }
}
