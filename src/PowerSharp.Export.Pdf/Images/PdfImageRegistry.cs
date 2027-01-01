// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The settings of the images of a document.</summary>
internal sealed record PdfImageSettings
{
    public float? Resolution { get; init; }

    public PdfImageCompression Compression { get; init; } = PdfImageCompression.Auto;

    public int JpegQuality { get; init; } = 95;

    public bool PassThroughJpeg { get; init; } = true;

    public ColorKeyMask? TransparentColor { get; init; }

    public int PdfAPart { get; init; }

    public CompressionLevel Level { get; init; } = CompressionLevel.Optimal;

    public long MaxPixels { get; init; } = ResourceLimits.Server.MaxImagePixels;

    public long MaxSide { get; init; } = ResourceLimits.Server.MaxImageDimension;

    public DiagnosticsReporter? Diagnostics { get; init; }

    /// <summary>Gets the file of a picture, or <see langword="null"/> when it cannot be read; without it no file is passed through.</summary>
    public Func<BlobId, IBlobSource?>? Files { get; init; }

    /// <summary>Gets a value that tells whether the materializer turns pictures as their Exif data ask (FR-SCN-364); a file that asks for it is not passed through then.</summary>
    public bool ApplyOrientation { get; init; }
}

/// <summary>
/// The image XObjects of a document (spec 27 FR-PDF-140, FR-PDF-141): a picture gets its object number at its first use, the largest size
/// over all its uses is kept, and it is encoded and written at the end of the document, in the order of the numbers. Until then only the
/// description of the picture is held, never its bytes.
/// </summary>
internal sealed class PdfImageRegistry
{
    private static readonly RectangleF s_fullCrop = new(0f, 0f, 1f, 1f);

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly IImageMaterializer _materializer;
    private readonly PageTransparencyTracker? _transparency;
    private readonly Dictionary<(ImageResource Image, bool Smooth), Entry> _entries = [];
    private readonly List<Entry> _order = [];
    private int _written;

    // The encoded data of one picture, used again for the next one (NFR-NFR-102).
    private PooledBufferWriter? _jpeg;
    private PooledBufferWriter? _flate;
    private byte[]? _file;

    public PdfImageRegistry(PdfObjectWriter objects, PdfStreamWriter streams, IImageMaterializer materializer, PdfImageSettings settings, PageTransparencyTracker? transparency)
    {
        _objects = objects;
        _streams = streams;
        _materializer = materializer;
        Settings = settings;
        _transparency = transparency;
    }

    public PdfImageSettings Settings { get; }

    private PooledBufferWriter Jpeg => _jpeg ??= new PooledBufferWriter();

    private PooledBufferWriter Flate => _flate ??= new PooledBufferWriter();

    private ColorSpaceRegistry ColorSpaces => field ??= new ColorSpaceRegistry(_objects, _streams, Settings.Diagnostics);

    /// <summary>Gets the number of images, without soft masks.</summary>
    public int ImageCount => _order.Count;

    public int PassedThroughCount { get; private set; }

    public int FlateCount { get; private set; }

    public int JpegCount { get; private set; }

    public int DownsampledCount { get; private set; }

    /// <summary>Gets the object number of a picture and records the size that this use needs.</summary>
    /// <param name="image">The picture; not a vector picture.</param>
    /// <param name="needed">The pixels that the whole cropped picture needs for this use.</param>
    /// <param name="interpolation">How it is to be sampled.</param>
    /// <param name="pageIndex">The page of the use, for diagnostics.</param>
    /// <returns>The object number.</returns>
    public int Use(ImageResource image, (double Width, double Height) needed, ImageInterpolation interpolation, int pageIndex)
    {
        (ImageResource, bool) key = (image, interpolation != ImageInterpolation.Nearest);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry(image, _objects.AllocateObjectNumber(), interpolation, pageIndex);
            _entries.Add(key, entry);
            _order.Add(entry);

            // FR-PDF-098: the page group is decided with the page, long before the image is encoded.
            if (_transparency is not null && Settings.PdfAPart != 1 && ImageDictionaryPolicy.MayHaveAlpha(image, Settings.Files?.Invoke(image.Source)))
            {
                _transparency.MarkTransparent(entry.Number);
            }
        }

        entry.Needed = (Math.Max(entry.Needed.Width, needed.Width), Math.Max(entry.Needed.Height, needed.Height));
        return entry.Number;
    }

    /// <summary>Encodes and writes the images that are not written yet.</summary>
    /// <param name="ct">A token that cancels the work.</param>
    public void WriteAll(CancellationToken ct)
    {
        try
        {
            for (; _written < _order.Count; _written++)
            {
                ct.ThrowIfCancellationRequested();
                Write(_order[_written], ct);
            }
        }
        finally
        {
            _jpeg?.Dispose();
            _jpeg = null;
            _flate?.Dispose();
            _flate = null;
            ReturnFile();
        }
    }

    private void Write(Entry entry, CancellationToken ct)
    {
        ImageResource image = entry.Image;
        var source = new Size2I(
            ResolutionPolicy.Round((double)image.PixelSize.Width * image.Crop.Width),
            ResolutionPolicy.Round((double)image.PixelSize.Height * image.Crop.Height));
        bool pdfA = Settings.PdfAPart > 0;
        Size2I target = Settings.Resolution is null ? source : ResolutionPolicy.Target(source, entry.Needed);
        if (ImageDictionaryPolicy.NeedsPreResample(entry.Interpolation, pdfA, source, entry.Needed))
        {
            target = new Size2I(ResolutionPolicy.Round(entry.Needed.Width), ResolutionPolicy.Round(entry.Needed.Height));
        }

        Size2I capped = ResolutionPolicy.Cap(target, Settings.MaxPixels, Settings.MaxSide);
        if (capped != target)
        {
            Report(DiagnosticDescriptors.ImageAbovePixelLimitDownsampled, entry);
            target = capped;
        }

        bool reduced = target.Width < source.Width || target.Height < source.Height;
        DownsampledCount += reduced ? 1 : 0;

        SourceJpeg? copy = Settings.PassThroughJpeg && target == source ? FindCopy(entry) : null;
        bool jpegSource = image.Format == ImageFormat.Jpeg;
        ImageEncodings candidates = ImageCompressionPolicy.Candidates(Settings.Compression, jpegSource, copy is not null, jpegSource && image.Effects.IsEmpty);
        if (copy is not null && candidates == ImageEncodings.PassThrough)
        {
            WritePassThrough(entry, copy);
            return;
        }

        Encode(entry, source, target, copy, ct);
    }

    // The file of a JPEG picture that can be in the document as it is, or null.
    private SourceJpeg? FindCopy(Entry entry)
    {
        ImageResource image = entry.Image;
        if (!JpegPassThrough.IsCandidate(image) || ReadFile(image.Source) is not { Length: > 0 } file)
        {
            return null;
        }

        if (!JpegPassThrough.TryRead(image, file.Span, out CmykJpegInfo jpeg))
        {
            if (jpeg.IsReadable && !jpeg.IsDctDecodeFrame)
            {
                Report(DiagnosticDescriptors.JPEGVariantCannotPassThrough, entry);
            }

            return null;
        }

        // PDF readers draw the samples as they are stored.
        if (Settings.ApplyOrientation && JpegPassThrough.IsTurned(file.Span))
        {
            return null;
        }

        // FR-PDF-082: a reader does not look for the profile in the file of the picture.
        ReadOnlyMemory<byte> profile = image.IccProfile is { } icc ? Read(icc) : CmykJpegPolicy.ReadIccProfile(file.Span);

        // PDF/A-1 knows version 2 of ICC profiles, later files version 4 (ISO 32000-1 Table 67).
        bool isTooNew = Settings.PdfAPart == 1 && profile.Length > 8 && profile.Span[8] > 2;
        bool hasProfile = !isTooNew && !profile.IsEmpty
            && ColorSpaces.IsUsable(profile.Span, jpeg.ComponentCount, new DiagnosticLocation(PageIndex: entry.PageIndex));
        var copy = new SourceJpeg(file, jpeg, hasProfile ? profile : default);
        if (jpeg.IsCmyk)
        {
            return CmykJpegPolicy.Decide(jpeg, hasProfile, Settings.PdfAPart > 0).Action == CmykJpegAction.PassThrough ? copy : null;
        }

        return image.ColorSpace != ImageColorSpace.Cmyk && !isTooNew ? copy : null;
    }

    private void Encode(Entry entry, Size2I source, Size2I target, SourceJpeg? copy, CancellationToken ct)
    {
        ImageResource image = entry.Image;
        using MaterializedImage materialized = _materializer.Materialize(image, target, ct);

        // The materializer halves only; the resampler makes the exact size.
        using RasterImage? resampled = target != source && materialized.Size != target ? Resample(materialized, target, entry.Interpolation) : null;
        Size2I size = resampled is null ? materialized.Size : target;
        int width = size.Width;
        int height = size.Height;
        int count = checked(width * height);
        var rows = new PixelRows(materialized, resampled);
        bool isJpeg = image.Format == ImageFormat.Jpeg;
        if (ImageCompressionPolicy.Candidates(Settings.Compression, isJpeg, copy is not null, opaque: true) == ImageEncodings.Jpeg && rows.IsOpaque(out bool isGray))
        {
            // Most pictures: the encoder reads the pixels where they are.
            EncodeJpeg(rows, default, width, height, isGray, ct);
            WriteJpeg(entry, width, height, isGray, mask: 0, isStencilled: false, Settings.TransparentColor);
            return;
        }

        byte[] color = ArrayPool<byte>.Shared.Rent(checked(count * 3));
        byte[] alpha = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            for (int y = 0; y < height; y++)
            {
                _ = RasterIslandWriter.Unpremultiply(rows[y], width, 1, 4 * width, color.AsSpan(3 * y * width, 3 * width), alpha.AsSpan(y * width, width));
            }

            bool stencil = Settings.PdfAPart == 1;
            if (stencil)
            {
                // FR-PDF-102: the alpha is on and off, except where a smaller size mixed the two; other images were flattened.
                foreach (ref byte value in alpha.AsSpan(0, count))
                {
                    value = value < 128 ? (byte)0 : (byte)255;
                }
            }

            ImageSamples? mask = SoftMaskImageEncoder.GetMask(alpha, width, height);

            ReadOnlySpan<byte> rgb = color.AsSpan(0, count * 3);
            ColorKeyMask? key = Settings.TransparentColor;
            if (key is not null && mask is not null)
            {
                Report(DiagnosticDescriptors.ColorKeyMaskIgnoredForImage, entry);
                key = null;
            }

            CompressionLevel level = ImageCompressionPolicy.Level(Settings.Compression, Settings.Level);
            ImageEncodings candidates = ImageCompressionPolicy.Candidates(Settings.Compression, isJpeg, copy is not null, mask is null);
            ImageSamples samples = FlateImageEncoder.Pack(rgb, width, height, keepDirect: key is not null, color);
            bool gray = samples is { Colors: 1, Palette: null };
            bool hasFlate = (candidates & ImageEncodings.Flate) != 0;
            bool hasJpeg = (candidates & ImageEncodings.Jpeg) != 0;
            if (hasFlate)
            {
                FlateImageEncoder.Encode(samples, width, height, level, Flate);
            }

            if (hasJpeg)
            {
                EncodeJpeg(default, rgb, width, height, gray, ct);
            }

            ImageEncodings chosen = ImageCompressionPolicy.Smallest(
                hasFlate ? Flate.WrittenCount : null, hasJpeg ? Jpeg.WrittenCount : null, (candidates & ImageEncodings.PassThrough) != 0 ? copy!.File.Length : null);
            if (chosen == ImageEncodings.PassThrough)
            {
                WritePassThrough(entry, copy!);
                return;
            }

            int maskNumber = 0;
            if (mask is not null)
            {
                maskNumber = _objects.AllocateObjectNumber();
                if (!stencil)
                {
                    _transparency?.MarkTransparent(entry.Number);
                }
            }

            bool smooth = ImageDictionaryPolicy.Interpolate(entry.Interpolation, Settings.PdfAPart > 0);
            if (chosen == ImageEncodings.Jpeg)
            {
                WriteJpeg(entry, width, height, gray, maskNumber, stencil, key);
            }
            else
            {
                FlateCount++;
                int[]? ranges = key is null ? null : ImageDictionaryPolicy.ColorKey(key, gray || samples.Palette is not null ? 1 : 3);
                var dictionary = new Dictionary(width, height, samples.Colors, samples.Bits) { Palette = samples.Palette, Mask = maskNumber, IsStencilled = stencil, ColorKey = ranges, Interpolate = smooth };
                _ = _streams.Write(entry.Number, Flate.WrittenSpan, PdfStreamFilter.None, dictionary, WriteEntries);
            }

            if (mask is { } written)
            {
                FlateImageEncoder.Encode(written, width, height, level, Flate);
                _ = _streams.Write(maskNumber, Flate.WrittenSpan, PdfStreamFilter.None, new Dictionary(width, height, 1, written.Bits) { IsStencil = stencil, Interpolate = smooth }, WriteEntries);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(color);
            ArrayPool<byte>.Shared.Return(alpha);
        }
    }

    private static RasterImage Resample(MaterializedImage pixels, Size2I target, ImageInterpolation interpolation)
    {
        using var image = RasterImage.Create(pixels.Size.Width, pixels.Size.Height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            pixels.Pixels.Slice(y * pixels.Stride, 4 * pixels.Size.Width).CopyTo(image.GetRowSpan(y));
        }

        ResampleFilter filter = target.Width > pixels.Size.Width ? ImageDictionaryPolicy.Filter(interpolation) : ResampleFilter.Lanczos3;
        return Resampler.Resample(image, target.Width, target.Height, filter);
    }

    // The JPEG data of opaque pixels, which are rows or RGB samples. The encoder reads them twice, so they are in the format that it needs.
    private void EncodeJpeg(PixelRows rows, ReadOnlySpan<byte> rgb, int width, int height, bool gray, CancellationToken ct)
    {
        using var image = RasterImage.Create(width, height, gray ? PixelFormat.Gray8 : PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            int step = rgb.IsEmpty ? 4 : 3;
            ReadOnlySpan<byte> source = rgb.IsEmpty ? rows[y] : rgb.Slice(3 * y * width, 3 * width);
            Span<byte> row = image.GetRowSpan(y);
            if (gray)
            {
                for (int x = 0; x < width; x++)
                {
                    row[x] = source[step * x];
                }
            }
            else if (rgb.IsEmpty)
            {
                PixelConverter.ConvertRow(source, PixelFormat.Rgba32, row, PixelFormat.Rgb24, width);
            }
            else
            {
                source.CopyTo(row);
            }
        }

        Jpeg.Reset();
        using var output = new BufferWriterStream(Jpeg);
        image.Encode(output, ImageCompressionPolicy.JpegOptions(Settings.JpegQuality), ct);
    }

    private void WriteJpeg(Entry entry, int width, int height, bool gray, int mask, bool isStencilled, ColorKeyMask? key)
    {
        JpegCount++;
        int components = gray ? 1 : 3;
        var dictionary = new Dictionary(width, height, components, 8)
        {
            Jpeg = true,
            Mask = mask,
            IsStencilled = isStencilled,
            ColorKey = key is null ? null : ImageDictionaryPolicy.ColorKey(key, components),
            Interpolate = ImageDictionaryPolicy.Interpolate(entry.Interpolation, Settings.PdfAPart > 0),
        };
        _ = _streams.Write(entry.Number, Jpeg.WrittenSpan, PdfStreamFilter.None, dictionary, WriteEntries);
    }

    private void WritePassThrough(Entry entry, SourceJpeg copy)
    {
        PassedThroughCount++;
        CmykJpegInfo jpeg = copy.Info;
        PdfColorSpace? space = !copy.Profile.IsEmpty ? ColorSpaces.GetIccBased(copy.Profile.Span, jpeg.ComponentCount) : null;
        int[]? ranges = Settings.TransparentColor is { } key && !jpeg.IsCmyk ? ImageDictionaryPolicy.ColorKey(key, jpeg.ComponentCount) : null;
        var dictionary = new Dictionary(entry.Image.PixelSize.Width, entry.Image.PixelSize.Height, jpeg.ComponentCount, 8)
        {
            Jpeg = true,
            ColorKey = ranges,
            Interpolate = ImageDictionaryPolicy.Interpolate(entry.Interpolation, Settings.PdfAPart > 0),
            Space = space,
            Inverted = jpeg.IsInverted,
        };
        _ = _streams.Write(entry.Number, copy.File.Span, PdfStreamFilter.None, dictionary, WriteEntries);
    }

    private ReadOnlyMemory<byte> Read(BlobId id)
    {
        return Read(id, static length => new byte[length]);
    }

    // The file of a picture, valid until the next one is read.
    private ReadOnlyMemory<byte> ReadFile(BlobId id)
    {
        return Read(id, length =>
        {
            ReturnFile();
            return _file = ArrayPool<byte>.Shared.Rent(length);
        });
    }

    private ReadOnlyMemory<byte> Read(BlobId id, Func<int, byte[]> getBuffer)
    {
        if (Settings.Files?.Invoke(id) is not { } source || source.Length > Array.MaxLength)
        {
            return default;
        }

        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return memory;
        }

        int length = (int)source.Length;
        byte[] bytes = getBuffer(length);
        using Stream stream = source.OpenRead();
        stream.ReadExactly(bytes, 0, length);
        return bytes.AsMemory(0, length);
    }

    private void ReturnFile()
    {
        if (_file is { } file)
        {
            _file = null;
            ArrayPool<byte>.Shared.Return(file);
        }
    }

    private void Report(DiagnosticDescriptor descriptor, Entry entry)
    {
        DiagnosticsReporter? reporter = Settings.Diagnostics;
        if (reporter is null || !reporter.IsEnabled(descriptor))
        {
            return;
        }

        string image = entry.Number.ToString(CultureInfo.InvariantCulture);
        KeyValuePair<string, string>[] arguments = [new("image", image)];
        reporter.Report(descriptor, new DiagnosticLocation(PageIndex: entry.PageIndex), arguments, descriptor.Code + "|" + image);
    }

    // ISO 32000-2 Tables 87 and 145; no /Intent, /Alternates, /OPI or /Name (FR-PDF-157).
    private static void WriteEntries(PdfValueWriter values, Dictionary image)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Image"u8);
        values.WriteName("Width"u8);
        values.WriteInteger(image.Width);
        values.WriteName("Height"u8);
        values.WriteInteger(image.Height);
        if (image.IsStencil)
        {
            // ISO 32000-1 section 8.9.6.2: with this decode array a sample of 1 is painted.
            values.WriteName("ImageMask"u8);
            values.WriteBoolean(true);
            values.WriteName("Decode"u8);
            values.BeginArray();
            values.WriteInteger(1);
            values.WriteInteger(0);
            values.EndArray();
        }
        else
        {
            WriteColorSpace(values, image);
        }

        values.WriteName("BitsPerComponent"u8);
        values.WriteInteger(image.Bits);
        if (image.Inverted)
        {
            CmykJpegPolicy.WriteDecodeArray(values);
        }

        if (image.ColorKey is { } ranges)
        {
            values.WriteName("Mask"u8);
            values.BeginArray();
            foreach (int value in ranges)
            {
                values.WriteInteger(value);
            }

            values.EndArray();
        }

        if (image.Mask != 0)
        {
            values.WriteName(image.IsStencilled ? "Mask"u8 : "SMask"u8);
            values.WriteReference(image.Mask);
        }

        if (image.Interpolate)
        {
            values.WriteName("Interpolate"u8);
            values.WriteBoolean(true);
        }

        values.WriteName("Filter"u8);
        if (image.Jpeg)
        {
            values.WriteName("DCTDecode"u8);
            return;
        }

        values.WriteName("FlateDecode"u8);
        values.WriteName("DecodeParms"u8);
        values.BeginDictionary();
        values.WriteName("Predictor"u8);
        values.WriteInteger(15);
        values.WriteName("Colors"u8);
        values.WriteInteger(image.Colors);
        values.WriteName("BitsPerComponent"u8);
        values.WriteInteger(image.Bits);
        values.WriteName("Columns"u8);
        values.WriteInteger(image.Width);
        values.EndDictionary();
    }

    private static void WriteColorSpace(PdfValueWriter values, Dictionary image)
    {
        values.WriteName("ColorSpace"u8);
        if (image.Space is { } space)
        {
            space.WriteValue(values);
        }
        else if (image.Palette is { } palette)
        {
            values.BeginArray();
            values.WriteName("Indexed"u8);
            values.WriteName("DeviceRGB"u8);
            values.WriteInteger((palette.Length / 3) - 1);
            values.WriteHexString(palette);
            values.EndArray();
        }
        else
        {
            values.WriteName(image.Colors switch { 1 => "DeviceGray"u8, 4 => "DeviceCMYK"u8, _ => "DeviceRGB"u8 });
        }
    }

    private readonly record struct Dictionary(int Width, int Height, int Colors, int Bits)
    {
        public bool Jpeg { get; init; }

        public byte[]? Palette { get; init; }

        public PdfColorSpace? Space { get; init; }

        public bool Inverted { get; init; }

        public int[]? ColorKey { get; init; }

        public int Mask { get; init; }

        // Whether the mask is a stencil (/Mask), not a soft mask.
        public bool IsStencilled { get; init; }

        // Whether the image is a stencil itself.
        public bool IsStencil { get; init; }

        public bool Interpolate { get; init; }
    }

    // A JPEG file that the document can hold as it is, with its ICC profile when the document can use it.
    private sealed record SourceJpeg(ReadOnlyMemory<byte> File, CmykJpegInfo Info, ReadOnlyMemory<byte> Profile);

    private sealed class Entry(ImageResource image, int number, ImageInterpolation interpolation, int pageIndex)
    {
        public ImageResource Image { get; } = image;

        public int Number { get; } = number;

        public ImageInterpolation Interpolation { get; } = interpolation;

        public int PageIndex { get; } = pageIndex;

        public (double Width, double Height) Needed { get; set; }
    }

    // The premultiplied RGBA rows of a picture, from the resampler or as they were decoded.
    private readonly struct PixelRows(MaterializedImage decoded, RasterImage? resampled)
    {
        private readonly int _width = resampled?.Width ?? decoded.Size.Width;
        private readonly int _height = resampled?.Height ?? decoded.Size.Height;

        public ReadOnlySpan<byte> this[int y] => resampled is null ? decoded.Pixels.Slice(y * decoded.Stride, 4 * _width) : resampled.GetRowSpan(y)[..(4 * _width)];

        /// <summary>Returns whether no pixel is transparent, and whether all of them are gray.</summary>
        public bool IsOpaque(out bool isGray)
        {
            uint alpha = uint.MaxValue;
            uint color = 0;
            for (int y = 0; y < _height; y++)
            {
                ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(this[y]);
                int x = 0;
                if (Vector128.IsHardwareAccelerated)
                {
                    Vector128<uint> alphas = Vector128<uint>.AllBitsSet;
                    Vector128<uint> colors = Vector128<uint>.Zero;
                    for (; x <= pixels.Length - Vector128<uint>.Count; x += Vector128<uint>.Count)
                    {
                        var four = Vector128.Create(pixels[x..]);
                        alphas &= four;
                        colors |= four ^ (four >>> 8);
                    }

                    alpha &= alphas[0] & alphas[1] & alphas[2] & alphas[3];
                    color |= colors[0] | colors[1] | colors[2] | colors[3];
                }

                for (; x < pixels.Length; x++)
                {
                    alpha &= pixels[x];
                    color |= pixels[x] ^ (pixels[x] >>> 8);
                }

                if (!Is(alpha, 3, 255))
                {
                    break;
                }
            }

            // Red differs from green and green from blue in no pixel.
            int first = BitConverter.IsLittleEndian ? 0 : 1;
            isGray = Is(color, first, 0) && Is(color, first + 1, 0);
            return Is(alpha, 3, 255);
        }

        // The bytes of a pixel lie in memory in the order R, G, B, A on every computer.
        private static bool Is(uint pixel, int index, byte value)
        {
            return MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in pixel))[index] == value;
        }
    }
}
