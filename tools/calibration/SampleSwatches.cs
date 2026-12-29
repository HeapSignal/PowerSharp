#!/usr/bin/env dotnet
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// SampleSwatches: compares PowerPoint's picture of a deck of color swatches with every candidate space and tie rule of the color transforms (T04.09.02, TR-CORE-005).
//
//   dotnet run tools/calibration/SampleSwatches.cs -- <deck.pptx> <slide number> <picture.png> <errors.csv>
//
// Every shape of the slide with a solid fill is a swatch. The tool takes the median of 3 x 3 pixels in its middle, resolves its color in each candidate space (chapter 04 section
// 6.8) and with each rule for exact halves (FR-CORE-198), writes the errors of every channel as CSV and prints a summary for each transform. The deck of
// corpus/visual/colors and PowerPoint's pictures of it are corpus files with the tags feature:color-transforms and feature:color-transforms-reference.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include SwatchSampling.cs
using System.Globalization;
using PowerSharp;
using PowerSharp.Calibration;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing.Imaging;

if (args.Length != 4 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number))
{
    Console.Error.WriteLine("usage: SampleSwatches <deck.pptx> <slide number> <picture.png> <errors.csv>");
    return 2;
}

using var deck = Presentation.Load(File.ReadAllBytes(args[0]));
using var decoded = RasterImage.Decode(File.ReadAllBytes(args[2]), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
var picture = new RgbaImage(decoded.Width, decoded.Height);
for (int y = 0; y < decoded.Height; y++)
{
    // The picture is opaque, so premultiplied and straight pixels are the same.
    decoded.GetRowSpan(y)[..(4 * decoded.Width)].CopyTo(picture.Pixels.AsSpan(4 * decoded.Width * y));
}

double scale = decoded.Width / deck.DeckSize.Width.ToPoints();
var swatches = new List<Swatch>();
foreach (VectorShape shape in deck.Slides[number - 1].Shapes.Shapes.OfType<VectorShape>())
{
    if (shape.Format.Fill is SolidFill { Color: { } color })
    {
        Rect2D bounds = shape.GetSlideBounds();
        swatches.Add(new Swatch(
            shape.Name,
            color,
            (int)((bounds.X.ToPoints() + (bounds.Width.ToPoints() / 2)) * scale),
            (int)((bounds.Y.ToPoints() + (bounds.Height.ToPoints() / 2)) * scale)));
    }
}

IReadOnlyList<SwatchError> errors = SwatchSampling.Compare(picture, swatches);
File.WriteAllText(args[3], SwatchSampling.ToCsv(errors));
Console.Write(SwatchSampling.Summary(errors));
return 0;
