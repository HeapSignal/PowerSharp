// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.IsoBmff;

/// <summary>What the reader of a container asks of the decode that it runs in.</summary>
/// <remarks>
/// The files of this folder but HeifPictureDecoder.cs are compiled into PowerSharp.Imaging.Heic too, which reaches the library
/// through its public types only. They therefore use nothing internal of PowerSharp.Imaging but each other.
/// </remarks>
internal abstract class HeifHost
{
    /// <summary>Gets the token of the caller.</summary>
    internal abstract CancellationToken CancellationToken { get; }

    /// <summary>Compares the size of a picture, and the memory for it and for the image that is made of it, with the limits.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="workingBytes">The bytes that the picture takes beside the image.</param>
    internal abstract void CheckSize(long width, long height, long workingBytes);

    /// <summary>Ends the decode because the data are damaged.</summary>
    [DoesNotReturn]
    internal abstract void Fail(string reason, long? offset = null);

    /// <summary>Ends the decode because the picture uses something that is not supported.</summary>
    [DoesNotReturn]
    internal abstract void FailUnsupported(string reason);

    /// <summary>Notes that a feature of the file was left out.</summary>
    internal abstract void Ignore(string feature);
}

/// <summary>
/// Reads still pictures from the container of HEIF (ISO/IEC 23008-12): coded items and grids of them, with opacity, color information and
/// transformations. A format says how one item is decoded.
/// </summary>
internal abstract class HeifPictureReader
{
    private const int MaxGridTiles = 4096;

    /// <summary>The columns and rows that a coded tile may have beside those that it shows: coding blocks have up to 128.</summary>
    private const int TileMargin = 128;

    /// <summary>More bytes than a decoder takes for one sample of a picture with three full planes.</summary>
    private const int MaxTileSampleBytes = 16;

    /// <summary>Tells whether items of a type hold coded pictures of this format.</summary>
    protected abstract bool IsCoded(uint type);

    /// <summary>Tells whether a property that only this format has may be essential.</summary>
    protected abstract bool IsKnownProperty(uint type);

    /// <summary>Decodes a coded item.</summary>
    /// <param name="reader">The file.</param>
    /// <param name="item">The item.</param>
    /// <param name="data">Its data.</param>
    /// <param name="checkSize">Gets the width, the height and the bytes of the picture before it is made, and throws when they are not allowed.</param>
    /// <param name="host">The decode.</param>
    protected abstract HeifPicture DecodeCoded(IsoBmffReader reader, IsoBmffItem item, byte[] data, Action<int, int, long> checkSize, HeifHost host);

    /// <summary>Decodes the primary picture of a file with its opacity.</summary>
    /// <param name="data">A buffer that starts with the file.</param>
    /// <param name="length">The bytes of the file.</param>
    /// <param name="host">The decode.</param>
    protected HeifImage Read(byte[] data, int length, HeifHost host)
    {
        var reader = IsoBmffReader.Read(data, length, out string? error);
        if (reader is null)
        {
            host.Fail(error!, length);
        }

        IsoBmffItem primary = reader.Items[reader.PrimaryItem];
        HeifPicture picture = DecodeItem(reader, primary, null, host);
        HeifPicture? alpha = DecodeAlpha(reader, primary, picture, host);
        HeifColor color = GetColor(reader, primary, picture, out bool hasProfile, out ReadOnlyMemory<byte> profile);
        if (!HeifRowConverter.IsSupported(picture, color))
        {
            host.FailUnsupported("The matrix coefficients of the picture are not supported.");
        }

        if (!TryGetCrop(reader, primary, picture, out int left, out int top, out int width, out int height))
        {
            host.Ignore("clap");
            (left, top, width, height) = (0, 0, picture.Width, picture.Height);
        }

        (double? peak, double black) = GetLuminance(reader, primary);
        return new HeifImage
        {
            Picture = picture,
            Alpha = alpha,
            IsPremultiplied = alpha is not null && primary.GetReferences(IsoBmffReader.Code("prem"u8)).Length > 0,
            Color = color,
            HasProfile = hasProfile,
            IccProfile = profile,
            PeakLuminance = peak,
            BlackLuminance = black,
            Left = left,
            Top = top,
            Width = width,
            Height = height,
            Orientation = GetOrientation(reader, primary),
        };
    }

    private static bool IsSharedProperty(uint type)
    {
        return type == IsoBmffReader.Code("ispe"u8) || type == IsoBmffReader.Code("pixi"u8)
            || type == IsoBmffReader.Code("colr"u8) || type == IsoBmffReader.Code("auxC"u8) || type == IsoBmffReader.Code("irot"u8)
            || type == IsoBmffReader.Code("imir"u8) || type == IsoBmffReader.Code("clap"u8) || type == IsoBmffReader.Code("pasp"u8)
            || type == IsoBmffReader.Code("clli"u8) || type == IsoBmffReader.Code("mdcv"u8);
    }

    // A tile of a grid comes with a check of its size.
    private HeifPicture DecodeItem(IsoBmffReader reader, IsoBmffItem item, Action<int, int, long>? checkSize, HeifHost host)
    {
        foreach (IsoBmffProperty property in item.Properties)
        {
            if (property.Essential && !IsSharedProperty(property.Box.Type) && !IsKnownProperty(property.Box.Type))
            {
                host.FailUnsupported("The picture has an essential property that is not supported.");
            }
        }

        byte[]? data = reader.GetData(item);
        if (data is null)
        {
            host.Fail("The data of a picture are not in the file.");
        }

        if (!reader.TryCount(data.Length))
        {
            host.Fail("The data of the picture items do not fit the file.");
        }

        if (item.Type == IsoBmffReader.Code("grid"u8))
        {
            return DecodeGrid(reader, item, data, host);
        }

        if (!IsCoded(item.Type))
        {
            host.FailUnsupported("The coding of the picture is not supported.");
        }

        return DecodeCoded(reader, item, data, checkSize ?? ((width, height, bytes) => host.CheckSize(width, height, bytes)), host);
    }

    // The grid derivation of HEIF, section 6.6.2.3 of ISO/IEC 23008-12: tiles of one size, row by row.
    private HeifPicture DecodeGrid(IsoBmffReader reader, IsoBmffItem item, byte[] data, HeifHost host)
    {
        var fields = new IsoBmffReader.Fields(data);
        _ = fields.Read(1);
        int size = (fields.Read(1) & 1) != 0 ? 4 : 2;
        int rows = (int)fields.Read(1) + 1;
        int columns = (int)fields.Read(1) + 1;
        long width = fields.Read(size);
        long height = fields.Read(size);
        uint[] tiles = item.GetReferences(IsoBmffReader.Code("dimg"u8)).ToArray();
        if (fields.Overrun || width == 0 || height == 0 || tiles.Length != rows * columns || tiles.Length > MaxGridTiles)
        {
            host.Fail("The grid of the picture is not valid.");
        }

        // The three planes of the whole picture; its size is checked first, so that the product of any two sizes counts as too large.
        host.CheckSize(width, height, height > long.MaxValue / 8 / width ? long.MaxValue : width * height * 3 * sizeof(ushort));
        HeifPicture? canvas = null;
        int tileWidth = 0;
        int tileHeight = 0;
        int[] next = LinkEqualTiles(reader, tiles, host);

        // Called with the size of a tile before it is decoded; all have the size of the first one.
        void CheckTile(int tileColumns, int tileRows, long bytes)
        {
            if (canvas is null)
            {
                // A tile outside the picture would only cost time.
                if ((long)tileColumns * columns < width || (long)tileRows * rows < height
                    || (long)tileColumns * (columns - 1) >= width || (long)tileRows * (rows - 1) >= height)
                {
                    host.Fail("The tiles of the picture do not fit it.");
                }
            }
            else if (tileColumns != tileWidth || tileRows != tileHeight)
            {
                host.Fail("The tiles of the picture differ in size or format.");
            }

            if (bytes > ((long)tileColumns + TileMargin) * ((long)tileRows + TileMargin) * MaxTileSampleBytes)
            {
                host.Fail("The coded size of a tile does not fit the size that it shows.");
            }

            host.CheckSize(tileColumns, tileRows, bytes);
        }

        for (int i = 0; i < tiles.Length; i++)
        {
            if (next[i] < 0)
            {
                continue;
            }

            host.CancellationToken.ThrowIfCancellationRequested();
            HeifPicture picture = DecodeItem(reader, reader.Items[tiles[i]], CheckTile, host);
            if (canvas is null)
            {
                if ((columns > 1 && (picture.Width & picture.SubsamplingX) != 0) || (rows > 1 && (picture.Height & picture.SubsamplingY) != 0))
                {
                    host.Fail("The tiles of the picture do not fit it.");
                }

                tileWidth = picture.Width;
                tileHeight = picture.Height;
                canvas = CreateCanvas(picture, (int)width, (int)height);
            }
            else if (picture.BitDepth != canvas.BitDepth || picture.ChromaBitDepth != canvas.ChromaBitDepth
                || picture.Planes.Length != canvas.Planes.Length || picture.SubsamplingX != canvas.SubsamplingX || picture.SubsamplingY != canvas.SubsamplingY)
            {
                host.Fail("The tiles of the picture differ in size or format.");
            }

            // Every place of the tile is filled now, so that no more than one tile is in memory.
            for (int place = i; place < tiles.Length;)
            {
                if (picture.Damage is not null)
                {
                    canvas.Damage ??= picture.Damage;
                    canvas.IntactRows = Math.Min(canvas.IntactRows, (place / columns * picture.Height) + picture.IntactRows);
                }

                Place(canvas, picture, place % columns * picture.Width, place / columns * picture.Height);
                int following = next[place];
                next[place] = -1;
                place = following;
            }
        }

        return canvas!;
    }

    // Gives for each tile the next one that shows the same picture, or the number of tiles behind the last one. Writers name an item more than
    // once, or give several items the same data, where the tiles of a picture are equal.
    private int[] LinkEqualTiles(IsoBmffReader reader, uint[] tiles, HeifHost host)
    {
        int[] next = new int[tiles.Length];
        next.AsSpan().Fill(tiles.Length);
        int[] last = new int[tiles.Length];
        var firstByContent = new Dictionary<IsoBmffItem, int>(SameContent.Instance);
        var firstById = new Dictionary<uint, int>();
        for (int i = 0; i < tiles.Length; i++)
        {
            if (!firstById.TryGetValue(tiles[i], out int first))
            {
                if (!reader.Items.TryGetValue(tiles[i], out IsoBmffItem? item) || !IsCoded(item.Type))
                {
                    host.Fail("A tile of the picture is missing.");
                }

                first = firstByContent.TryAdd(item, i) ? i : firstByContent[item];
                firstById.Add(tiles[i], first);
            }

            if (first != i)
            {
                next[last[first]] = i;
            }

            last[first] = i;
        }

        return next;
    }

    private static HeifPicture CreateCanvas(HeifPicture tile, int width, int height)
    {
        var planes = new HeifPlane[tile.Planes.Length];
        for (int plane = 0; plane < planes.Length; plane++)
        {
            int planeWidth = plane == 0 ? width : (width + tile.SubsamplingX) >> tile.SubsamplingX;
            int planeHeight = plane == 0 ? height : (height + tile.SubsamplingY) >> tile.SubsamplingY;
            planes[plane] = new HeifPlane(new ushort[(long)planeWidth * planeHeight], planeWidth, planeWidth, planeHeight);
        }

        return new HeifPicture
        {
            Width = width,
            Height = height,
            BitDepth = tile.BitDepth,
            ChromaBitDepth = tile.ChromaBitDepth,
            SubsamplingX = tile.SubsamplingX,
            SubsamplingY = tile.SubsamplingY,
            ChromaColumn = tile.ChromaColumn,
            ChromaRow = tile.ChromaRow,
            Planes = planes,
            Color = tile.Color,
            IntactRows = height,
        };
    }

    private static void Place(HeifPicture canvas, HeifPicture tile, int x, int y)
    {
        for (int plane = 0; plane < canvas.Planes.Length; plane++)
        {
            HeifPlane source = tile.Planes[plane];
            HeifPlane target = canvas.Planes[plane];
            int left = plane == 0 ? x : x >> canvas.SubsamplingX;
            int top = plane == 0 ? y : y >> canvas.SubsamplingY;
            int width = Math.Min(source.Width, target.Width - left);
            int height = Math.Min(source.Height, target.Height - top);
            for (int row = 0; row < height && width > 0; row++)
            {
                source.GetRow(row)[..width].CopyTo(target.GetRow(top + row)[left..]);
            }
        }
    }

    private static bool IsAlpha(IsoBmffReader reader, IsoBmffItem item)
    {
        if (!item.TryGetProperty(IsoBmffReader.Code("auxC"u8), out IsoBmffBox box) || box.Length < 5)
        {
            return false;
        }

        ReadOnlySpan<byte> type = reader.GetContent(box)[4..];
        type = type[..Math.Min(type.Length, 64)];
        int end = type.IndexOf((byte)0);
        type = end < 0 ? type : type[..end];
        return type.SequenceEqual("urn:mpeg:mpegB:cicp:systems:auxiliary:alpha"u8) || type.SequenceEqual("urn:mpeg:hevc:2015:auxid:1"u8);
    }

    private HeifPicture? DecodeAlpha(IsoBmffReader reader, IsoBmffItem primary, HeifPicture picture, HeifHost host)
    {
        foreach (KeyValuePair<uint, IsoBmffItem> pair in reader.Items)
        {
            if (pair.Value.GetReferences(IsoBmffReader.Code("auxl"u8)).Contains(primary.Id) && IsAlpha(reader, pair.Value))
            {
                HeifPicture alpha = DecodeItem(reader, pair.Value, null, host);
                if (alpha.Width == picture.Width && alpha.Height == picture.Height)
                {
                    return alpha;
                }

                host.Ignore("alpha");
                return null;
            }
        }

        return null;
    }

    // An ICC profile counts before numbers; the first one is taken.
    private static HeifColor GetColor(IsoBmffReader reader, IsoBmffItem item, HeifPicture picture, out bool hasProfile, out ReadOnlyMemory<byte> profile)
    {
        HeifColor color = picture.Color;
        hasProfile = false;
        profile = default;
        foreach (IsoBmffProperty property in item.Properties)
        {
            ReadOnlySpan<byte> content = reader.GetContent(property.Box);
            if (property.Box.Type != IsoBmffReader.Code("colr"u8) || content.Length < 4)
            {
                continue;
            }

            if (content.StartsWith("nclx"u8) && content.Length >= 11)
            {
                color = new HeifColor((content[4] << 8) | content[5], (content[6] << 8) | content[7], (content[8] << 8) | content[9], (content[10] & 0x80) != 0);
            }
            else if (!hasProfile && (content.StartsWith("prof"u8) || content.StartsWith("rICC"u8)))
            {
                hasProfile = true;
                profile = content[4..].ToArray();
            }
        }

        return color;
    }

    // The brightest and the darkest luminance in cd/m²: those of the mastering display, of which the brightest pixel may use less.
    private static (double? Peak, double Black) GetLuminance(IsoBmffReader reader, IsoBmffItem item)
    {
        double? peak = null;
        double black = 0.0;
        if (item.TryGetProperty(IsoBmffReader.Code("mdcv"u8), out IsoBmffBox display) && display.Length >= 24)
        {
            var fields = new IsoBmffReader.Fields(reader.GetContent(display)[16..]);
            double most = fields.Read(4) / 10000.0;
            double least = fields.Read(4) / 10000.0;
            if (most > least)
            {
                (peak, black) = (most, least);
            }
        }

        if (item.TryGetProperty(IsoBmffReader.Code("clli"u8), out IsoBmffBox light) && light.Length >= 4)
        {
            double most = new IsoBmffReader.Fields(reader.GetContent(light)).Read(2);
            if (most > 0)
            {
                peak = peak is { } mastered ? Math.Min(mastered, most) : most;
            }
        }

        return (peak, black);
    }

    // The clean aperture as whole pixels.
    private static bool TryGetCrop(IsoBmffReader reader, IsoBmffItem item, HeifPicture picture, out int left, out int top, out int width, out int height)
    {
        left = 0;
        top = 0;
        width = picture.Width;
        height = picture.Height;
        if (!item.TryGetProperty(IsoBmffReader.Code("clap"u8), out IsoBmffBox box))
        {
            return true;
        }

        if (box.Length < 32)
        {
            return false;
        }

        var fields = new IsoBmffReader.Fields(reader.GetContent(box));
        return TryGetSpan(fields.Read(4), fields.Read(4), (int)ReadAt(reader, box, 16), ReadAt(reader, box, 20), picture.Width, out left, out width)
            && TryGetSpan(ReadAt(reader, box, 8), ReadAt(reader, box, 12), (int)ReadAt(reader, box, 24), ReadAt(reader, box, 28), picture.Height, out top, out height);
    }

    private static uint ReadAt(IsoBmffReader reader, IsoBmffBox box, int offset)
    {
        return new IsoBmffReader.Fields(reader.GetContent(box)[offset..]).Read(4);
    }

    private static bool TryGetSpan(uint size, uint sizeDivisor, int offset, uint offsetDivisor, int full, out int start, out int length)
    {
        start = 0;
        length = full;
        if (sizeDivisor == 0 || offsetDivisor == 0 || size % sizeDivisor != 0 || size / sizeDivisor == 0 || size / sizeDivisor > (uint)full)
        {
            return false;
        }

        int whole = (int)(size / sizeDivisor);

        // The offset is that between the two centers.
        Int128 twice = ((Int128)(full - whole) * offsetDivisor) + ((Int128)2 * offset);
        Int128 divisor = (Int128)2 * offsetDivisor;
        if (twice < 0 || twice % divisor != 0 || twice / divisor > full - whole)
        {
            return false;
        }

        start = (int)(twice / divisor);
        length = whole;
        return true;
    }

    private static ExifOrientation GetOrientation(IsoBmffReader reader, IsoBmffItem item)
    {
        // Quarter turns against the clock, then a mirror: 0 swaps top and bottom, 1 left and right.
        int turns = item.TryGetProperty(IsoBmffReader.Code("irot"u8), out IsoBmffBox rotation) && rotation.Length > 0 ? reader.GetContent(rotation)[0] & 3 : 0;
        int mirror = item.TryGetProperty(IsoBmffReader.Code("imir"u8), out IsoBmffBox axis) && axis.Length > 0 ? reader.GetContent(axis)[0] & 1 : -1;
        return (turns, mirror) switch
        {
            (1, -1) => ExifOrientation.Rotate270,
            (2, -1) => ExifOrientation.Rotate180,
            (3, -1) => ExifOrientation.Rotate90,
            (0, 0) or (2, 1) => ExifOrientation.FlipVertical,
            (0, 1) or (2, 0) => ExifOrientation.FlipHorizontal,
            (1, 0) or (3, 1) => ExifOrientation.Transpose,
            (1, 1) or (3, 0) => ExifOrientation.Transverse,
            _ => ExifOrientation.Unspecified,
        };
    }

    // Two items give the same picture when they name the same bytes of the file and have the same properties.
    private sealed class SameContent : IEqualityComparer<IsoBmffItem>
    {
        internal static SameContent Instance { get; } = new();

        public bool Equals(IsoBmffItem? x, IsoBmffItem? y)
        {
            return ReferenceEquals(x, y) || (x is not null && y is not null && x.Type == y.Type && x.ConstructionMethod == y.ConstructionMethod
                && CollectionsMarshal.AsSpan(x.Extents).SequenceEqual(CollectionsMarshal.AsSpan(y.Extents))
                && CollectionsMarshal.AsSpan(x.Properties).SequenceEqual(CollectionsMarshal.AsSpan(y.Properties)));
        }

        public int GetHashCode(IsoBmffItem item)
        {
            var hash = default(HashCode);
            hash.Add(item.Type);
            foreach ((long, long) extent in item.Extents)
            {
                hash.Add(extent);
            }

            foreach (IsoBmffProperty property in item.Properties)
            {
                hash.Add(property.Box.Start);
            }

            return hash.ToHashCode();
        }
    }
}
