// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// Every value of <c>bwMode</c> on a filled shape with text, a gradient, a line and a picture, and on the background, in grayscale and in black and white (T24.26.05, spec 24 section 6.15).
/// The approved pictures hold what the table of the specification gives. Nobody has compared them with PowerPoint's print previews yet: that is the second test, which says so.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SCN-013")]
public sealed class BlackWhiteVisualTests
{
    // `Unknown` is no value of a file but what a value that is not in the schema becomes.
    private static readonly GrayscaleMode?[] s_modes = [null, .. Enum.GetValues<GrayscaleMode>().Where(static mode => mode != GrayscaleMode.Unknown).Cast<GrayscaleMode?>()];

    internal static readonly IReadOnlyList<VisualFixture> Fixtures =
    [
        .. new[] { "grayscale", "black-white" }.Select(static colors => new VisualFixture("bw-modes-" + colors, "Scene", CreateDeck, 0.95) { ColorMode = colors }),
    ];

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Names => Fixtures.Select(static fixture => fixture.Name);

    [TestMethod]
    [DataRow("bw-modes-grayscale", 1)]
    [DataRow("bw-modes-grayscale", 2)]
    [DataRow("bw-modes-black-white", 1)]
    [DataRow("bw-modes-black-white", 2)]
    public void Pages_LookAsExpected(string name, int page)
    {
        Fixtures.Single(fixture => fixture.Name == name).AssertExpected(page);
    }

    // A black and white page has gray pixels only at edges, and neither mode leaves a color where a mode maps it; `Color` keeps its own.
    [TestMethod]
    [DynamicData(nameof(Names))]
    public void OnlyTheModeColor_KeepsColors(string name)
    {
        VisualFixture fixture = Fixtures.Single(fixture => fixture.Name == name);
        using Presentation deck = fixture.Load();
        RgbaImage page = fixture.Render(deck, 1);
        foreach (Shape shape in VisualFixture.Shapes(deck, 1))
        {
            (int x, int y, int width, int height) = fixture.Area(deck, shape, page);
            RgbaImage area = page.Crop(x, y, width, height);
            bool hasColor = Enumerable.Range(0, width * height).Any(i => Math.Abs(area.Pixels[4 * i] - area.Pixels[(4 * i) + 2]) > 8);
            Assert.AreEqual(shape.GrayscaleMode == GrayscaleMode.Color, hasColor, shape.Name);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Names))]
    public void Pages_LookAsInPowerPoint(string name)
    {
        Fixtures.Single(fixture => fixture.Name == name).AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        ImageReference picture = deck.Images.Add(TestPng.Write(Gradient())).Reference;
        Slide modes = AddSlide(deck);
        for (int i = 0; i < s_modes.Length; i++)
        {
            string name = s_modes[i]?.ToString() ?? "none";
            double x = 20 + (i % 6 * 156);
            double y = 20 + (i / 6 * 260);
            AddLabel(modes, x, y, 140, name);
            Set(AddText(modes, name + " text", x, y + 24, 140, 50, "Text", 20), Fill.Solid(Orange));
            Set(AddShape(modes, name + " gradient", PresetShape.Ellipse, x, y + 86, 140, 40), Fill.LinearGradient(Angle.Zero, new GradientStop(Ratio.Zero, Blue), new GradientStop(Ratio.One, Pale)));
            VectorShape line = AddShape(modes, name + " line", PresetShape.Rectangle, x, y + 138, 140, 24);
            line.Format.Fill = Fill.None;
            line.Format.Line = Line(4, Green);
            line.GrayscaleMode = s_modes[i];
            PictureShape photo = modes.Shapes.Shapes.AddPicture(picture, Bounds(x, y + 176, 140, 60), PictureFit.Stretch);
            photo.Name = name + " picture";
            photo.GrayscaleMode = s_modes[i];

            void Set(VectorShape shape, Fill fill)
            {
                shape.Format.Fill = fill;
                shape.GrayscaleMode = s_modes[i];
            }
        }

        Slide back = AddSlide(deck);
        back.Background.Properties = new BackgroundProperties(Fill.Solid(Orange));
        back.Background.GrayscaleMode = GrayscaleMode.LightGray;
        _ = AddText(back, "on the background", 60, 60, 600, 80, "The background is light gray", 32, frame: false);
        return deck;
    }

    // From red to blue, darker to the bottom.
    private static RgbaImage Gradient()
    {
        RgbaImage image = new(70, 30);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                image[x, y] = ((byte)(240 - (x * 3)), (byte)(120 - (y * 3)), (byte)(30 + (x * 3)), 255);
            }
        }

        return image;
    }
}
