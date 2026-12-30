// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Threading;

namespace PowerSharp.Imaging;

/// <summary>
/// Decodes the pictures of one page at the same time: helpers decode the pictures that the page is going to ask for, and
/// the page asks this materializer, on its own thread and in its own order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Same results.</b> A helper only makes pixels (<see cref="ImageMaterializer.Prepare"/>). Everything that another thread could see or that depends on the order
/// happens in the request, as without helpers: the entry and the counts of the cache, the buffer that is charged to the budget, and the reports. A picture that has
/// anything to report or that fails is decoded again by its request, which reports it or throws. A list that names a picture that is not asked for costs time only.
/// </para>
/// <para>
/// <b>Threads.</b> The thread of the page counts as one of the threads. While the picture that it asks for is being decoded, it decodes another one. A
/// thread pool without a free thread delays nothing, as pictures that no helper has begun are decoded by their requests.
/// </para>
/// </remarks>
internal sealed class ImageReadAhead : IImageMaterializer, IDisposable
{
    /// <summary>The most bytes that the pictures of one page may take while they wait for their requests, at four bytes per pixel of the files.</summary>
    internal const long MaxPendingBytes = 128L * 1024 * 1024;

    /// <summary>The fewest pixels of a picture for which a helper is worth it.</summary>
    internal const long MinPixels = 128 * 128;

    private readonly MaterializationCache _cache;
    private readonly ImageMaterializer _materializer;
    private readonly Item[] _items;
    private readonly CancellationTokenSource _stop;

    private ImageReadAhead(MaterializationCache cache, ImageMaterializer materializer, Item[] items, CancellationToken cancellationToken)
    {
        _cache = cache;
        _materializer = materializer;
        _items = items;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    }

    private enum ItemState
    {
        Waiting,
        Running,
        Done,

        // The request decodes it itself, or its pixels were taken.
        Taken,
    }

    /// <summary>Starts to decode pictures.</summary>
    /// <param name="materializer">The materializer of the page. Only a cache over an <see cref="ImageMaterializer"/> without a budget of the caller can be read ahead.</param>
    /// <param name="requests">The pictures with the sizes that the page will ask for, in the order of its requests.</param>
    /// <param name="threads">The most threads that decode, that of the page included.</param>
    /// <param name="cancellationToken">The token of the page.</param>
    /// <returns>The materializer to draw the page with, or <see langword="null"/> when there is nothing to gain. Disposing it waits for the helpers.</returns>
    internal static ImageReadAhead? Start(IImageMaterializer? materializer, IReadOnlyList<(ImageResource Image, Size2I Target)> requests, int threads, CancellationToken cancellationToken)
    {
        if (threads < 2 || requests.Count < 2 || !ParallelismPolicy.IsParallelismSupported
            || materializer is not MaterializationCache { Inner: ImageMaterializer { CanPrepare: true } inner } cache)
        {
            return null;
        }

        var items = new List<Item>(requests.Count);
        var known = new HashSet<(ImageResource, Size2I)>();
        long bytes = 0;
        foreach ((ImageResource image, Size2I target) in requests)
        {
            long pixels = (long)image.PixelSize.Width * image.PixelSize.Height;
            Size2I bucket = MaterializationCache.GetBucket(image, target);
            if (pixels < MinPixels || pixels > (MaxPendingBytes - bytes) / 4 || cache.Contains(image, target) || !known.Add((image, bucket)))
            {
                continue;
            }

            bytes += pixels * 4;
            items.Add(new Item(image, bucket));
        }

        if (items.Count < 2)
        {
            return null;
        }

        var ahead = new ImageReadAhead(cache, inner, [.. items], cancellationToken);
        for (int helper = Math.Min(threads, items.Count) - 1; helper > 0; helper--)
        {
            _ = Task.Run(ahead.Help, CancellationToken.None);
        }

        return ahead;
    }

    /// <inheritdoc/>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        return _cache.Materialize(image, targetPixelSize, Take, cancellationToken);
    }

    /// <summary>Stops the helpers, waits for the pictures that they are at, and frees the pixels that nobody asked for.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        foreach (Item item in _items)
        {
            // A helper that has not begun finds nothing left to do, so a busy thread pool does not hold up the page.
            if (!item.TryMove(ItemState.Waiting, ItemState.Taken) && item.State != ItemState.Taken)
            {
                item.Finished.Wait(CancellationToken.None);
                item.Pixels?.Dispose();
                item.Pixels = null;
                _ = item.TryMove(ItemState.Done, ItemState.Taken);
            }
        }

        _stop.Dispose();
    }

    // What the cache calls for a picture that it does not have.
    private MaterializedImage Take(ImageResource image, Size2I bucket, CancellationToken cancellationToken)
    {
        Item? item = Array.Find(_items, other => other.Bucket == bucket && other.Image.Equals(image));
        if (item is null || item.TryMove(ItemState.Waiting, ItemState.Taken))
        {
            return _materializer.Materialize(image, bucket, cancellationToken);
        }

        while (item.State == ItemState.Running)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!RunNext())
            {
                item.Finished.Wait(cancellationToken);
            }
        }

        if (item.TryMove(ItemState.Done, ItemState.Taken) && item.Pixels is { } pixels)
        {
            item.Pixels = null;
            using (pixels)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return _materializer.Finish(pixels);
            }
        }

        return _materializer.Materialize(image, bucket, cancellationToken);
    }

    private void Help()
    {
        while (RunNext())
        {
        }
    }

    // Decodes the first picture that nobody has begun.
    private bool RunNext()
    {
        foreach (Item item in _items)
        {
            if (item.TryMove(ItemState.Waiting, ItemState.Running))
            {
                try
                {
                    // Dispose waits for every item that runs before it disposes the source.
                    item.Pixels = _materializer.Prepare(item.Image, item.Bucket, _stop.Token);
                }
                finally
                {
                    _ = item.TryMove(ItemState.Running, ItemState.Done);
                    item.Finished.Set();
                }

                return true;
            }
        }

        return false;
    }

    private sealed class Item(ImageResource image, Size2I bucket)
    {
        private int _state;

        internal ImageResource Image { get; } = image;

        internal Size2I Bucket { get; } = bucket;

        // Not disposed: it has no handle unless a caller asks for one.
        internal ManualResetEventSlim Finished { get; } = new(false);

        // Written while the item runs and read after it has ended.
        internal RasterImage? Pixels { get; set; }

        internal ItemState State => (ItemState)Volatile.Read(ref _state);

        internal bool TryMove(ItemState from, ItemState to)
        {
            return Interlocked.CompareExchange(ref _state, (int)to, (int)from) == (int)from;
        }
    }
}
