// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>
/// Each recolor preset on three pictures (T10.12.03): a landscape of soft tones, all hues with a ramp of grays, and flat fields of strong colors. The first picture of a slide has no
/// effect; its score is only reported, because it tells what the reference itself loses.
/// </summary>
/// <remarks>
/// PowerPoint for macOS writes a recolored picture into its PDF file as pixels, at 300 dots an inch. The reference are these pictures as they are in the file, taken out by <c>pdfimages -png</c> for
/// each slide: <c>slide&lt;n&gt;-&lt;number&gt;.png</c>, in the order of the shapes. A drawing of the page is no reference here: Poppler makes every picture a pixel wider and higher, and
/// that alone takes the flat fields without an effect from an SSIM of 1.000 to 0.925. The frames are 128 by 96 whole pixels at 1280 pixels a slide, so a picture of the reference is
/// made smaller by the mean of the area of each pixel, and nothing else is done to it.
/// </remarks>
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
        string? reference = VisualFixture.Entries().Single(static entry => entry.Name == Fixture.Name).Reference;
        Assert.IsNotNull(reference);
        _ = PowerPointRenders.File(reference + "-reference");
        using Presentation deck = Fixture.Load();
        List<string> report = [];
        List<string> faults = [];
        for (int page = 1; page <= deck.Slides.Count; page++)
        {
            RgbaImage slide = PowerPointRenders.Render(deck.Slides[page - 1]);
            Shape[] frames = [.. VisualFixture.Shapes(deck, page)];
            Assert.HasCount(RecolorPresets.Names.Count + 1, frames);
            for (int i = 0; i < frames.Length; i++)
            {
                (int x, int y, int width, int height) = Fixture.Area(deck, frames[i], slide);
                Assert.AreEqual((Width, Height), (width, height), frames[i].Name);
                RgbaImage expected = AreaMean.Apply(ExpectedPictures.Decode(PowerPointRenders.ReferenceEntry(reference, FormattableString.Invariant($"slide{page}-{i:000}.png"))), Width, Height);
                double ssim = Ssim.Compute(expected, slide.Crop(x, y, width, height));
                string score = FormattableString.Invariant($"{ssim:0.0000} {frames[i].Name}");
                report.Add(score);
                if (i > 0 && ssim < Fixture.MinimumSsim)
                {
                    faults.Add(score);
                }
            }
        }

        report.Sort(StringComparer.Ordinal);
        TestContext.WriteLine(string.Join('\n', report));
        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    [TestMethod]
    public void TheMeanOfAnArea_CountsPartsOfPixels()
    {
        RgbaImage image = new(3, 1);
        (image[0, 0], image[1, 0], image[2, 0]) = ((30, 0, 90, 255), (60, 0, 90, 255), (120, 255, 90, 255));

        RgbaImage half = AreaMean.Apply(image, 2, 1);

        // Each pixel has one and a half of the source.
        Assert.AreEqual(((byte)40, (byte)0, (byte)90, (byte)255), half[0, 0]);
        Assert.AreEqual(((byte)100, (byte)170, (byte)90, (byte)255), half[1, 0]);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        foreach ((string picture, Func<int, int, (double, double, double)> color) in new (string, Func<int, int, (double, double, double)>)[] { ("landscape", Landscape), ("hues", Hues), ("fields", Fields) })
        {
            ImageReference image = deck.Images.Add(CreatePicture(color)).Reference;
            Slide slide = AddSlide(deck);
            for (int i = 0; i <= RecolorPresets.Names.Count; i++)
            {
                string name = i == 0 ? "original" : RecolorPresets.Names[i - 1];
                double x = 24 + (i % Columns * 114);
                double y = 30 + (i / Columns * 102);
                AddLabel(slide, x, y - 14, 108, name, 7);
                PictureShape frame = slide.Shapes.Shapes.AddPicture(image, Bounds(x, y, 96, 72), PictureFit.Stretch);
                frame.Name = picture + " " + name;
                if (i > 0)
                {
                    Assert.IsTrue(RecolorPresets.TryGet(name, out IReadOnlyList<ImageEffect>? effects));
                    frame.Fill = frame.Fill with { Blip = frame.Fill.Blip.WithEffects(effects!) };
                }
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
