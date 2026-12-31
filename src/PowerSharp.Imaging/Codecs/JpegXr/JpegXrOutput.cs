// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Codecs.Png;

namespace PowerSharp.Imaging.Codecs.JpegXr;

/// <summary>PTM_COLOR_INFO( ) of ITU-T T.832 table A.7, as far as the conversion from YUV to RGB uses it.</summary>
/// <param name="Matrix">MATRIX_COEFFICIENTS.</param>
/// <param name="FullRange">FULL_RANGE_FLAG.</param>
internal readonly record struct JpegXrColorInfo(byte Matrix, bool FullRange)
{
    /// <summary>Gets what holds for files without the entry: the luma weights of JFIF and the full range.</summary>
    internal static JpegXrColorInfo Default => new(5, FullRange: true);
}

/// <summary>
/// The output formatting of ITU-T T.832 clause 9.10 for the rows of an image: the chroma planes are enlarged, the internal colours are
/// changed to those of the output, bias and scaling are undone, and the values become samples of a <see cref="PixelFormat"/>. Fixed-point
/// and floating-point values are linear light with the primaries of sRGB (clause C.2); they are clipped to 0 to 1 and encoded as sRGB.
/// </summary>
internal sealed class JpegXrOutput
{
    private const double FixedOne16 = 8192.0;
    private const double FixedOne32 = 16_777_216.0;

    private readonly JpegXrHeader _header;
    private readonly JpegXrPlane _plane;
    private readonly JpegXrHeader? _alphaHeader;
    private readonly JpegXrPlane? _alpha;
    private readonly JpegXrColorInfo _colorInfo;
    private readonly bool _premultiplied;
    private readonly bool _linear;
    private readonly bool _wide;
    private readonly int _width;
    private readonly int[][] _rows;
    private readonly int[] _alphaRow;
    private readonly int[] _upsampled;
    private readonly byte[] _inks;
    private readonly byte[] _converted;

    // The sRGB code, plus one, of each 16-bit linear value that was asked for.
    private readonly int[] _encoded;

    internal JpegXrOutput(JpegXrHeader header, JpegXrPlane plane, JpegXrHeader? alphaHeader, JpegXrPlane? alpha, JpegXrColorInfo colorInfo, bool premultiplied)
    {
        _header = header;
        _plane = plane;
        _alphaHeader = alphaHeader;
        _alpha = alpha;
        _colorInfo = colorInfo;
        _premultiplied = premultiplied;
        _linear = header.Depth is JpegXrDepth.Fixed16 or JpegXrDepth.Fixed32 or JpegXrDepth.Half or JpegXrDepth.Float32 || header.Color == JpegXrColor.Rgbe;
        _width = (int)header.Width;
        Format = ChooseFormat(header, plane.Header, alpha is not null);
        _wide = Format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64;
        _rows = new int[Math.Min(Math.Max(plane.Header.Components, 3), 4)][];
        for (int i = 0; i < _rows.Length; i++)
        {
            _rows[i] = new int[_width];
        }

        _alphaRow = alpha is null ? [] : new int[_width];
        _upsampled = plane.Header.HalfWidthChroma ? new int[plane.Stride(1)] : [];
        bool flattensInks = Inks && Format != PixelFormat.Cmyk32;
        _inks = flattensInks ? new byte[_width * 4] : [];
        _converted = flattensInks ? new byte[_width * 3] : [];
        _encoded = _linear && header.Depth is JpegXrDepth.Fixed16 or JpegXrDepth.Half ? new int[ushort.MaxValue + 1] : [];
    }

    /// <summary>Gets the pixel format of the rows.</summary>
    internal PixelFormat Format { get; }

    /// <summary>Gets a value indicating whether the colour values are linear light, to which the ICC profile of the file was applied by definition.</summary>
    internal bool IsLinear => _linear;

    /// <summary>Gets a value indicating whether the rows hold colours that are still multiplied with alpha.</summary>
    internal bool IsPremultiplied => _premultiplied && _alpha is not null && !_linear;

    /// <summary>Gets the colour space of the values that an ICC profile of the file describes.</summary>
    internal IccColorSpace ColorSpace => Inks
        ? IccColorSpace.Cmyk
        : Format is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16 ? IccColorSpace.Gray : IccColorSpace.Rgb;

    private bool Inks => _header.Color is JpegXrColor.Cmyk or JpegXrColor.CmykDirect || (_header.Color == JpegXrColor.Components && _plane.Header.Components > 3);

    /// <summary>The pixel format that the image gets.</summary>
    internal static PixelFormat ChooseFormat(JpegXrHeader header, JpegXrPlaneHeader plane, bool alpha)
    {
        bool wide = header.Depth is not (JpegXrDepth.White1 or JpegXrDepth.Black1 or JpegXrDepth.Unsigned8 or JpegXrDepth.Bits555 or JpegXrDepth.Bits565)
            || header.Color == JpegXrColor.Rgbe;
        bool inks = header.Color is JpegXrColor.Cmyk or JpegXrColor.CmykDirect || (header.Color == JpegXrColor.Components && plane.Components > 3);
        bool gray = header.Color == JpegXrColor.Luma || (header.Color == JpegXrColor.Components && plane.Components < 3);
        return (inks, gray, alpha, wide) switch
        {
            (true, _, false, _) => PixelFormat.Cmyk32,
            (true, _, true, _) => PixelFormat.Rgba32,
            (_, true, false, false) => PixelFormat.Gray8,
            (_, true, false, true) => PixelFormat.Gray16,
            (_, true, true, false) => PixelFormat.GrayAlpha16,
            (_, _, true, true) => PixelFormat.Rgba64,
            (_, _, true, false) => PixelFormat.Rgba32,
            (_, _, false, true) => PixelFormat.Rgb48,
            _ => PixelFormat.Rgb24,
        };
    }

    /// <summary>Tells whether the internal colour format of a plane can become the output format (tables 179 and 183).</summary>
    internal static bool IsConvertible(JpegXrColor output, JpegXrPlaneHeader plane)
    {
        return output switch
        {
            JpegXrColor.Cmyk or JpegXrColor.CmykDirect => plane.Color == JpegXrColor.Cmyk,
            JpegXrColor.Components => plane.Color == JpegXrColor.Components,
            JpegXrColor.Luma => plane.Color == JpegXrColor.Luma,
            _ => plane.Color is JpegXrColor.Luma or JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444,
        };
    }

    /// <summary>Writes one row of the image.</summary>
    /// <param name="y">The row in the image.</param>
    /// <param name="shift">How often the width is halved.</param>
    /// <param name="output">The row that takes the pixels.</param>
    internal void WriteRow(int y, int shift, Span<byte> output)
    {
        LoadRow(y);
        ConvertColor();
        Unscale(_rows, _header.Color, _header.Depth, _plane.Header);
        if (_alpha is not null)
        {
            LoadComponent(_alpha, _alphaHeader!, 0, y, _alphaRow);
            // The values of the alpha plane are those of a gray picture, also when it is interleaved with inks.
            Unscale([_alphaRow], JpegXrColor.Luma, _alphaHeader!.Depth, _alpha.Header);
            FinishAlpha();
        }

        int components = FinishColor();
        Pack(components, shift, output);
    }

    private static int ToSample(double value)
    {
        return value >= 1 ? ushort.MaxValue : value > 0 ? (int)((value * ushort.MaxValue) + 0.5) : 0;
    }

    private static long Weighted(int first, int firstWeight, int second, int secondWeight)
    {
        return (((long)first * firstWeight) + ((long)second * secondWeight) + 4) >> 3;
    }

    // Table 181: the weights of a sample and its neighbour; the four of a position are w, 8 - w, position and 8 - position.
    private static (int Odd, int OddNext, int EvenBefore, int Even) Filter(int centering)
    {
        int position = centering > 4 ? 0 : centering;
        return (4 + position, 4 - position, position, 8 - position);
    }

    // Tables 188 to 192, without the clipping.
    private static void Unscale(ReadOnlySpan<int[]> rows, JpegXrColor color, JpegXrDepth depth, JpegXrPlaneHeader plane)
    {
        int scale = plane.Scaled ? 3 : 0;
        int bias = depth switch
        {
            JpegXrDepth.Bits555 => 1 << 4,
            JpegXrDepth.Bits565 => 1 << 5,
            JpegXrDepth.Unsigned8 => 1 << 7,
            JpegXrDepth.Bits10 => 1 << 9,
            JpegXrDepth.Unsigned16 => (1 << 15) >> plane.ShiftBits,
            _ => 0,
        };
        int rounding = !plane.Scaled ? 0 : depth is JpegXrDepth.White1 or JpegXrDepth.Black1 or JpegXrDepth.Unsigned16 ? 4 : 3;
        for (int i = 0; i < rows.Length; i++)
        {
            int added = (color, i) switch
            {
                (JpegXrColor.Rgbe, _) => 0,
                (JpegXrColor.Cmyk, < 3) => (bias >> 1) << scale,
                (JpegXrColor.Cmyk, _) => -((bias >> 1) << scale),
                _ => bias << scale,
            };
            int right = depth == JpegXrDepth.Bits565 && i != 1 ? scale + 1 : scale;
            foreach (ref int value in rows[i].AsSpan())
            {
                value = ((value + added + rounding) >> right) << plane.ShiftBits;
            }
        }
    }

    // Table 192 for BD32F.
    private static double ToFloat(int value, JpegXrPlaneHeader plane)
    {
        int bits = plane.MantissaBits;
        long magnitude = Math.Abs((long)value);
        long exponent = magnitude >> bits;
        long mantissa = magnitude & ((1L << bits) - 1);
        if (exponent == 0)
        {
            exponent = 1;
        }
        else
        {
            mantissa |= 1L << bits;
        }

        double result = Math.ScaleB(mantissa, (int)Math.Clamp(exponent - plane.ExponentBias - bits, -1000, 1000));
        return value < 0 ? -result : result;
    }

    private void LoadRow(int y)
    {
        for (int i = 0; i < Math.Min(_plane.Header.Components, _rows.Length); i++)
        {
            LoadComponent(_plane, _header, i, y, _rows[i]);
        }

        if (_plane.Header.Components < 3 && _header.Color is not (JpegXrColor.Luma or JpegXrColor.Components))
        {
            // The colour differences of an image that was coded without them are 0.
            _rows[1].AsSpan().Clear();
            _rows[2].AsSpan().Clear();
        }
    }

    // Table 178: the values of one component, enlarged when it has half of the columns or rows.
    private void LoadComponent(JpegXrPlane plane, JpegXrHeader header, int component, int y, int[] row)
    {
        int stride = plane.Stride(component);
        int[] samples = plane.Samples[component];
        int top = header.Top + y;
        if (component == 0 || !plane.Header.HalfWidthChroma)
        {
            samples.AsSpan((top * stride) + header.Left, row.Length).CopyTo(row);
            return;
        }

        ReadOnlySpan<int> source;
        if (plane.Header.Color == JpegXrColor.Yuv420)
        {
            int last = (header.MacroblockRows * 8) - 1;
            int middle = top >> 1;
            (int odd, int oddNext, int evenBefore, int even) = Filter(plane.Header.CenteringY);
            bool isOdd = (top & 1) != 0;
            int other = isOdd ? Math.Min(last, middle + 1) : Math.Max(0, middle - 1);
            ReadOnlySpan<int> near = samples.AsSpan(middle * stride, stride);
            ReadOnlySpan<int> far = samples.AsSpan(other * stride, stride);
            for (int x = 0; x < stride; x++)
            {
                _upsampled[x] = (int)Weighted(near[x], isOdd ? odd : even, far[x], isOdd ? oddNext : evenBefore);
            }

            source = _upsampled;
        }
        else
        {
            source = samples.AsSpan(top * stride, stride);
        }

        (int right, int rightNext, int leftBefore, int left) = Filter(plane.Header.CenteringX);
        for (int x = 0; x < row.Length; x++)
        {
            int at = header.Left + x;
            int middle = at >> 1;
            row[x] = (at & 1) != 0
                ? (int)Weighted(source[middle], right, source[Math.Min(stride - 1, middle + 1)], rightNext)
                : (int)Weighted(source[middle], left, source[Math.Max(0, middle - 1)], leftBefore);
        }
    }

    // Tables 184 to 187.
    private void ConvertColor()
    {
        int[] first = _rows[0];
        int[] second = _rows[1];
        int[] third = _rows[2];
        switch (_header.Color)
        {
            case JpegXrColor.Rgb or JpegXrColor.Rgbe:
                for (int x = 0; x < first.Length; x++)
                {
                    int t = -second[x];
                    int v = third[x];
                    int green = first[x] - (t >> 1);
                    int red = t + green - ((v + 1) >> 1);
                    int blue = v + red;
                    first[x] = red;
                    second[x] = green;
                    third[x] = blue;
                }

                // Without the flag the packed formats were coded with red and blue exchanged.
                if (_header.Depth is JpegXrDepth.Bits555 or JpegXrDepth.Bits565 or JpegXrDepth.Bits10 && !_header.RedBlueNotSwapped)
                {
                    (_rows[0], _rows[2]) = (_rows[2], _rows[0]);
                }

                break;
            case JpegXrColor.Cmyk:
                int[] fourth = _rows[3];
                for (int x = 0; x < first.Length; x++)
                {
                    int key = fourth[x] + (first[x] >> 1);
                    int magenta = key - first[x] - (second[x] >> 1);
                    int cyan = second[x] + magenta + (third[x] >> 1);
                    int yellow = cyan - third[x];
                    first[x] = cyan;
                    second[x] = magenta;
                    third[x] = yellow;
                    fourth[x] = key;
                }

                break;
            case JpegXrColor.CmykDirect:
                (_rows[0], _rows[1], _rows[2], _rows[3]) = (_rows[1], _rows[2], _rows[3], _rows[0]);
                break;
            default:
                break;
        }
    }

    // Brings the colour values into the range of the pixel format; returns how many arrays hold them.
    private int FinishColor()
    {
        if (Inks)
        {
            for (int i = 0; i < 4; i++)
            {
                foreach (ref int value in _rows[i].AsSpan())
                {
                    value = _header.Depth == JpegXrDepth.Unsigned8 ? Math.Clamp(value, 0, 255) : ((Math.Clamp(value, 0, 65535) * 255) + 32767) / 65535;
                }
            }

            return 4;
        }

        int components = Format is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16 ? 1 : 3;
        bool grayWithAlpha = components == 3 && (_header.Color == JpegXrColor.Luma || (_header.Color == JpegXrColor.Components && _plane.Header.Components < 3));
        if (grayWithAlpha)
        {
            components = 1;
        }

        if (_header.Color is JpegXrColor.Yuv420 or JpegXrColor.Yuv422 or JpegXrColor.Yuv444)
        {
            FinishYuv();
        }
        else if (_linear)
        {
            FinishLinear(components);
        }
        else
        {
            for (int i = 0; i < components; i++)
            {
                foreach (ref int value in _rows[i].AsSpan())
                {
                    value = Expand(value, i);
                }
            }
        }

        if (grayWithAlpha)
        {
            _rows[0].CopyTo(_rows[1], 0);
            _rows[0].CopyTo(_rows[2], 0);
            components = 3;
        }

        return components;
    }

    // Table 195 and the packing tables 196 to 199, with the short fields stretched to a whole number of bytes.
    private int Expand(int value, int component)
    {
        switch (_header.Depth)
        {
            case JpegXrDepth.White1:
            case JpegXrDepth.Black1:
                // Both name the brighter of the two values 1 before the packing.
                return Math.Clamp(value, 0, 1) * 255;
            case JpegXrDepth.Bits555:
            case JpegXrDepth.Bits565 when component != 1:
                value = Math.Clamp(value, 0, 31);
                return (value << 3) | (value >> 2);
            case JpegXrDepth.Bits565:
                value = Math.Clamp(value, 0, 63);
                return (value << 2) | (value >> 4);
            case JpegXrDepth.Bits10:
                value = Math.Clamp(value, 0, 1023);
                return (value << 6) | (value >> 4);
            case JpegXrDepth.Unsigned16:
                return Math.Clamp(value, 0, 65535);
            default:
                return Math.Clamp(value, 0, 255);
        }
    }

    private void FinishYuv()
    {
        int[] luma = _rows[0];
        int[] blue = _rows[1];
        int[] red = _rows[2];
        bool isFixed = _header.Depth is JpegXrDepth.Fixed16;
        double most = _header.Depth switch { JpegXrDepth.Unsigned8 => 255, JpegXrDepth.Bits10 => 1023, JpegXrDepth.Fixed16 => FixedOne16, _ => 65535 };
        double middle = _header.Depth switch { JpegXrDepth.Unsigned8 => 128, JpegXrDepth.Bits10 => 512, JpegXrDepth.Fixed16 => 0, _ => 32768 };
        double lumaOffset = _colorInfo.FullRange || isFixed ? 0 : middle / 8;
        double lumaScale = _colorInfo.FullRange || isFixed ? 1 / most : 1 / (middle * 219 / 128);
        double chromaScale = _colorInfo.FullRange || isFixed ? 1 / most : 1 / (middle * 224 / 128);
        (double redWeight, double blueWeight) = _colorInfo.Matrix switch
        {
            1 => (0.2126, 0.0722),
            4 => (0.30, 0.11),
            7 => (0.212, 0.087),
            9 or 10 => (0.2627, 0.0593),
            _ => (0.299, 0.114),
        };
        double top = _wide ? ushort.MaxValue : byte.MaxValue;
        for (int x = 0; x < luma.Length; x++)
        {
            if (!isFixed)
            {
                luma[x] = Math.Clamp(luma[x], 0, (int)most);
                blue[x] = Math.Clamp(blue[x], 0, (int)most);
                red[x] = Math.Clamp(red[x], 0, (int)most);
            }

            double y = (luma[x] - lumaOffset) * lumaScale;
            double cb = (blue[x] - middle) * chromaScale;
            double cr = (red[x] - middle) * chromaScale;
            double r;
            double g;
            double b;
            if (_colorInfo.Matrix == 8)
            {
                // YCgCo of clause A.7.21.5.
                g = y + cb;
                b = y - cb - cr;
                r = y - cb + cr;
            }
            else
            {
                r = y + (2 * (1 - redWeight) * cr);
                b = y + (2 * (1 - blueWeight) * cb);
                g = (y - (redWeight * r) - (blueWeight * b)) / (1 - redWeight - blueWeight);
            }

            luma[x] = Round(r);
            blue[x] = Round(g);
            red[x] = Round(b);
        }

        int Round(double value)
        {
            value = isFixed ? PngTransfer.SrgbEncode(value) : value;
            return value >= 1 ? (int)top : value > 0 ? (int)((value * top) + 0.5) : 0;
        }
    }

    private void FinishLinear(int components)
    {
        bool divides = _premultiplied && _alpha is not null;
        for (int i = 0; i < components; i++)
        {
            int[] row = _rows[i];
            for (int x = 0; x < row.Length; x++)
            {
                if (divides)
                {
                    double alpha = _alphaRow[x] / 65535.0;
                    row[x] = alpha > 0 ? ToSample(PngTransfer.SrgbEncode(ToLinear(row[x], _header, _plane.Header) / alpha)) : 0;
                }
                else if (_encoded.Length > 0)
                {
                    ref int known = ref _encoded[(ushort)Math.Clamp(row[x], short.MinValue, short.MaxValue)];
                    if (known == 0)
                    {
                        known = ToSample(PngTransfer.SrgbEncode(ToLinear(row[x], _header, _plane.Header))) + 1;
                    }

                    row[x] = known - 1;
                }
                else
                {
                    row[x] = ToSample(PngTransfer.SrgbEncode(ToLinear(row[x], _header, _plane.Header)));
                }
            }
        }
    }

    private static double ToLinear(int value, JpegXrHeader header, JpegXrPlaneHeader plane)
    {
        if (header.Color == JpegXrColor.Rgbe)
        {
            // Table 193: a value holds an exponent above seven bits of mantissa, the lowest exponent without the hidden bit.
            int exponent = Math.Max(value >> 7, 1);
            int mantissa = value <= 0 ? 0 : (value >> 7) > 1 ? (value & 0x7F) + 128 : value;
            return Math.ScaleB(mantissa, Math.Min(exponent, 1000) - 136);
        }

        return header.Depth switch
        {
            JpegXrDepth.Fixed16 => Math.Clamp(value, short.MinValue, short.MaxValue) / FixedOne16,
            JpegXrDepth.Fixed32 => value / FixedOne32,
            JpegXrDepth.Half => value <= 0 ? 0 : HalfToDouble(Math.Min(value, 32767)),
            _ => ToFloat(value, plane),
        };

        static double HalfToDouble(int bits)
        {
            double number = (double)BitConverter.UInt16BitsToHalf((ushort)bits);
            return double.IsNaN(number) ? 0 : number;
        }
    }

    private void FinishAlpha()
    {
        foreach (ref int value in _alphaRow.AsSpan())
        {
            switch (_alphaHeader!.Depth)
            {
                case JpegXrDepth.Fixed16 or JpegXrDepth.Fixed32 or JpegXrDepth.Half or JpegXrDepth.Float32:
                    value = ToSample(Math.Clamp(ToLinear(value, _alphaHeader, _alpha!.Header), 0.0, 1.0));
                    value = _wide ? value : (value + 128) / 257;
                    break;
                case JpegXrDepth.Unsigned16 or JpegXrDepth.Bits10:
                    value = Math.Clamp(_alphaHeader.Depth == JpegXrDepth.Bits10 ? (value << 6) | (value >> 4) : value, 0, 65535);
                    value = _wide ? value : (value + 128) / 257;
                    break;
                default:
                    value = Math.Clamp(value, 0, 255) * (_wide ? 257 : 1);
                    break;
            }
        }
    }

    private void Pack(int components, int shift, Span<byte> output)
    {
        ReadOnlySpan<int[]> rows = _rows.AsSpan(0, components);
        if (_inks.Length > 0)
        {
            for (int x = 0; x < _width; x++)
            {
                for (int i = 0; i < 4; i++)
                {
                    _inks[(x * 4) + i] = (byte)rows[i][x];
                }
            }

            Processing.PixelConverter.ConvertRow(_inks, PixelFormat.Cmyk32, _converted, PixelFormat.Rgb24, _width);
            for (int x = 0; x < _width; x++)
            {
                for (int i = 0; i < 3; i++)
                {
                    rows[i][x] = _converted[(x * 3) + i];
                }
            }

            rows = rows[..3];
        }

        int channels = rows.Length + (_alpha is null ? 0 : 1);
        int target = 0;
        for (int x = 0; x < _width; x += 1 << shift)
        {
            for (int i = 0; i < channels; i++)
            {
                int value = i < rows.Length ? rows[i][x] : _alphaRow[x];
                if (_wide)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(output[target..], (ushort)value);
                    target += 2;
                }
                else
                {
                    output[target++] = (byte)value;
                }
            }
        }
    }
}
