// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>Each recolor preset on three pictures (T10.12.03): a landscape of soft tones, all hues with a ramp of grays, and flat fields of strong colors.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-FMT-171")]
public sealed class RecolorVisualTests
{
    internal static readonly VisualFixture Fixture = new("recolor", "Formatting", CreateDeck, 0.97) { Scope = ScoreScope.Shape, Margin = 0, HasExpectedPictures = false };

    private const int Width = 128;
    private const int Height = 96;
    private const int Columns = 8;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Presets_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        foreach ((string picture, Func<int, int, (double, double, double)> color) in new (string, Func<int, int, (double, double, double)>)[] { ("landscape", Landscape), ("hues", Hues), ("fields", Fields) })
        {
            ImageReference image = deck.Images.Add(CreatePicture(color)).Reference;
            Slide slide = AddSlide(deck);
            for (int i = 0; i < RecolorPresets.Names.Count; i++)
            {
                string name = RecolorPresets.Names[i];
                Assert.IsTrue(RecolorPresets.TryGet(name, out IReadOnlyList<ImageEffect>? effects));
                double x = 24 + (i % Columns * 114);
                double y = 28 + (i / Columns * 100);
                AddLabel(slide, x, y - 14, 108, name, 7);
                PictureShape frame = slide.Shapes.Shapes.AddPicture(image, Bounds(x, y, 104, 78), PictureFit.Stretch);
                frame.Name = picture + " " + name;
                frame.Fill = frame.Fill with { Blip = frame.Fill.Blip.WithEffects(effects!) };
            }
        }

        return deck;
    }

    // Sky, hills and water: tones between, with a little deterministic grain, as in a photograph.
    private static (double Red, double Green, double Blue) Landscape(int x, int y)
    {
        double grain = ((((x * 73) ^ (y * 151)) * 31 % 17) - 8) / 1.5;
        double hill = 44 + (8 * Math.Sin(x / 11.0)) + (5 * Math.Sin(x / 4.7));
        (double red, double green, double blue) = y < hill ? (110 + y, 150 + (0.9 * y), 230 - (0.4 * y))
            : y < 70 ? (70 + (0.3 * x), 105 + (0.25 * x), 50 + (0.1 * y))
            : (40 + (0.4 * y), 80 + (0.6 * y), 110 + (0.8 * y));
        return (red + grain, green + grain, blue + grain);
    }

    private static (double Red, double Green, double Blue) Hues(int x, int y)
    {
        if (y >= 72)
        {
            return (x * 2, x * 2, x * 2);
        }

        double light = y / 72.0;
        return (Channel(0), Channel(2), Channel(4));

        double Channel(int shift)
        {
            double part = Math.Clamp(Math.Abs((((x * 6.0 / Width) + shift) % 6) - 3) - 1, 0, 1);
            return 255 * (light < 0.5 ? part * light * 2 : 1 - ((1 - part) * (1 - light) * 2));
        }
    }

    private static (double Red, double Green, double Blue) Fields(int x, int y)
    {
        return ((x / 32) + (y / 32 * 4)) switch
        {
            0 => (255, 0, 0),
            1 => (0, 255, 0),
            2 => (0, 0, 255),
            3 => (255, 255, 255),
            4 => (0, 255, 255),
            5 => (255, 0, 255),
            6 => (255, 255, 0),
            7 => (0, 0, 0),
            8 => (128, 128, 128),
            9 => (200, 100, 40),
            10 => (30, 90, 60),
            _ => (90, 40, 120),
        };
    }

    private static byte[] CreatePicture(Func<int, int, (double Red, double Green, double Blue)> color)
    {
        using var image = RasterImage.Create(Width, Height, PixelFormat.Rgba32);
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < Width; x++)
            {
                (double red, double green, double blue) = color(x, y);
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = (Byte(red), Byte(green), Byte(blue), 255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgb));
        return stream.ToArray();

        static byte Byte(double value)
        {
            return (byte)Math.Clamp(Math.Round(value), 0, 255);
        }
    }
}
