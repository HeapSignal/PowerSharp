#!/usr/bin/env dotnet
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// WriteColorDeck: the calibration deck of the color transforms and PowerPoint's colors of it (T04.09.01, T04.09.04, TR-CORE-005).
//
//   dotnet run tools/calibration/WriteColorDeck.cs -- deck <deck.pptx> [<list.json>]
//   dotnet run tools/calibration/WriteColorDeck.cs -- sample <colors.json> <producer> <slide1.png> <slide2.png>
//
// The first command writes the deck, with the independent test package builder, and the list of its swatches, which is corpus/calibration/color-transforms.pptx.manifest.json. Draw the
// slides of the deck with PowerPoint at 1920 pixels or more. The second command takes the median of 3 x 3 pixels in the middle of each swatch and writes the colors in the order of the
// list; <producer> says what drew them, for example "PowerPoint 16.118.1 for macOS". ColorCalibrationVisualTests compares them with PowerSharp.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:project ../../tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj
#:include SwatchSampling.cs
#:include ColorCalibrationDeck.cs
using System.Globalization;
using System.Text;
using PowerSharp.Calibration;
using PowerSharp.Imaging;
using PowerSharp.Testing.Imaging;

switch (args)
{
    case ["deck", var deck]:
        File.WriteAllBytes(deck, ColorCalibrationDeck.Build());
        return 0;
    case ["deck", var deck, var list]:
        File.WriteAllBytes(deck, ColorCalibrationDeck.Build());
        File.WriteAllText(list, ColorCalibrationDeck.Sidecar());
        return 0;
    case ["sample", var output, var producer, var first, var second]:
        RgbaImage[] pictures = [Read(first), Read(second)];
        var json = new StringBuilder("{\n  \"schemaVersion\": 1,\n  \"license\": \"MIT\",\n");
        _ = json.Append(CultureInfo.InvariantCulture, $"  \"producer\": \"{producer}\",\n  \"colors\": [\n");
        for (int i = 0; i < ColorCalibrationDeck.Swatches.Count; i++)
        {
            DeckSwatch swatch = ColorCalibrationDeck.Swatches[i];
            RgbaImage picture = pictures[swatch.Slide - 1];
            (byte r, byte g, byte b) = SwatchSampling.Sample(picture, swatch.X * picture.Width / 960, swatch.Y * picture.Height / 540);
            string end = i + 1 == ColorCalibrationDeck.Swatches.Count ? "\n" : i % 16 == 15 ? ",\n" : ", ";
            _ = json.Append(CultureInfo.InvariantCulture, $"{(i % 16 == 0 ? "    " : string.Empty)}\"{r:X2}{g:X2}{b:X2}\"{end}");
        }

        File.WriteAllText(output, json.Append("  ]\n}\n").ToString());
        return 0;
    default:
        Console.Error.WriteLine("usage: WriteColorDeck deck <deck.pptx> [<list.json>] | sample <colors.json> <producer> <slide1.png> <slide2.png>");
        return 2;
}

static RgbaImage Read(string path)
{
    using var decoded = RasterImage.Decode(File.ReadAllBytes(path), new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
    var picture = new RgbaImage(decoded.Width, decoded.Height);
    for (int y = 0; y < decoded.Height; y++)
    {
        // The picture is opaque, so premultiplied and straight pixels are the same.
        decoded.GetRowSpan(y)[..(4 * decoded.Width)].CopyTo(picture.Pixels.AsSpan(4 * decoded.Width * y));
    }

    return picture;
}
