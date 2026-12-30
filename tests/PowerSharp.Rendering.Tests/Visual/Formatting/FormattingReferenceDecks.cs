// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>The reference decks of chapter 10 (T10.23.01): gradients, picture fills, lines and effects, each tile one shape that is compared alone.</summary>
internal static class FormattingReferenceDecks
{
    public static readonly VisualFixture Gradients = Reference("gradients", CreateGradients, 0.98, 4);

    /// <summary>Every pattern at 96 dots an inch. The picture of a shape ends a pixel inside of it, so that no antialiased edge counts.</summary>
    /// <remarks>
    /// Of a round and a turned shape the picture still has the edge. PowerPoint moves the outline to a whole pixel in a picture of 1280 pixels, which is not copied: all 947 pixels that
    /// differ in the 9 round shapes are less than a pixel from it (16.0 build 20729), so the share of equal pixels is that of the others. The similarity is that of all pixels.
    /// </remarks>
    public static readonly VisualFixture Patterns = Reference("patterns", CreatePatterns, 0.98, -1) with { MinimumEqual = 0.99, UncountedOutline = 1.5 };

    /// <summary>The same deck at 300 dots an inch: the manifest says how wide PowerPoint has to draw it.</summary>
    public static readonly VisualFixture PatternsLarge = Reference("patterns-300", CreatePatterns, 0.98, -1);

    public static readonly VisualFixture PictureFills = Reference("picture-fills", CreatePictureFills, 0.98, 4);

    public static readonly VisualFixture Lines = Reference("lines", CreateLines, 0.98, 6);

    public static readonly VisualFixture Effects = Reference("effects", CreateEffects, 0.95, 26);

    public static readonly IReadOnlyList<VisualFixture> Fixtures = [Gradients, Patterns, PatternsLarge, PictureFills, Lines, Effects];

    private static readonly GradientStop[] s_stops =
    [
        new(Ratio.Zero, Rgb(0xF4, 0xD0, 0x40)), new(Ratio.FromPercent(40), Rgb(0xD0, 0x40, 0x50)), new(Ratio.One, Rgb(0x20, 0x30, 0x80)),
    ];

    private static VisualFixture Reference(string name, Func<Presentation> create, double minimum, double margin)
    {
        return new VisualFixture(name, "Formatting", create, minimum) { Scope = ScoreScope.Shape, Margin = margin, HasExpectedPictures = false };
    }

    private static string Text(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    // TR-FMT-003: 24 angles for each aspect ratio, scaled and not; then turned and mirrored shapes; then the direction presets.
    private static Presentation CreateGradients()
    {
        var deck = Presentation.Create();
        foreach ((double width, double height) in new[] { (96.0, 96.0), (132.0, 44.0), (36.0, 108.0) })
        {
            foreach (bool scaled in new[] { false, true })
            {
                Tiles tiles = new(deck, 6, 4);
                for (int angle = 0; angle < 360; angle += 15)
                {
                    VectorShape shape = tiles.Add(Text($"angle {angle} scaled {scaled} {width}x{height}"), PresetShape.Rectangle, width, height);
                    shape.Format.Fill = new GradientFill(s_stops, new LinearShading(Angle.FromDegrees(angle), scaled), null, TileMirroring.None, true);
                }
            }
        }

        foreach (bool rotates in new[] { true, false })
        {
            Tiles tiles = new(deck, 6, 4);
            for (int angle = 0; angle < 360; angle += 45)
            {
                foreach ((string name, double turn, bool horizontal, bool vertical) in new[] { ("turned 30", 30.0, false, false), ("flipped H", 0.0, true, false), ("flipped V", 0.0, false, true) })
                {
                    VectorShape shape = tiles.Add(Text($"{name} angle {angle} rotates {rotates}"), PresetShape.Rectangle, 90, 60);
                    shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(turn), FlipHorizontal = horizontal, FlipVertical = vertical };
                    shape.Format.Fill = new GradientFill(s_stops, new LinearShading(Angle.FromDegrees(angle), false), null, TileMirroring.None, rotates);
                }
            }
        }

        Tiles paths = new(deck, 5, 4);
        foreach (PathShadeKind kind in new[] { PathShadeKind.Circle, PathShadeKind.Rectangle, PathShadeKind.Shape })
        {
            foreach ((string name, RelativeRect focus) in new[]
            {
                ("center", Inset(50, 50, 50, 50)), ("top left", Inset(0, 0, 100, 100)), ("top right", Inset(100, 0, 0, 100)), ("bottom left", Inset(0, 100, 100, 0)), ("bottom right", Inset(100, 100, 0, 0)),
            })
            {
                VectorShape shape = paths.Add($"{kind} {name}", kind == PathShadeKind.Shape ? PresetShape.Hexagon : PresetShape.Rectangle, 132, 88);
                shape.Format.Fill = new GradientFill(s_stops, new PathShading(kind, focus), null, TileMirroring.None, true);
            }
        }

        return deck;
    }

    // TR-FMT-004: the 54 presets, and some of them in other colors, on another outline and on a turned shape, where the pattern stays upright.
    private static Presentation CreatePatterns()
    {
        var deck = Presentation.Create();
        Tiles tiles = new(deck, 9, 6);
        PresetPattern[] presets = [.. Enum.GetValues<PresetPattern>().Where(static preset => preset != PresetPattern.Unknown)];
        foreach (PresetPattern preset in presets)
        {
            tiles.Add(preset.ToString(), PresetShape.Rectangle, 84, 60).Format.Fill = new PatternFill(preset, Ink, Pale);
        }

        tiles = new Tiles(deck, 9, 6);
        foreach (PresetPattern preset in presets.Where(static (_, i) => i % 6 == 0))
        {
            tiles.Add($"{preset} light on dark", PresetShape.Rectangle, 84, 60).Format.Fill = new PatternFill(preset, Rgb(0xFF, 0xF0, 0xA0), Blue);
            tiles.Add($"{preset} round", PresetShape.Ellipse, 84, 60).Format.Fill = new PatternFill(preset, Orange, Rgb(0xFF, 0xFF, 0xFF));
            VectorShape turned = tiles.Add($"{preset} turned", PresetShape.Rectangle, 60, 44);
            turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
            turned.Format.Fill = new PatternFill(preset, Ink, Pale);
        }

        return deck;
    }

    // TR-FMT-005.
    private static Presentation CreatePictureFills()
    {
        var deck = Presentation.Create();
        ImageReference image = deck.Images.Add(CreatePicture()).Reference;
        Tiles stretched = new(deck, 6, 4);
        RelativeRect[] rects = [Inset(0, 0, 0, 0), Inset(20, 10, 0, 30), Inset(-25, -10, -5, -40), Inset(-20, 25, 20, -25)];
        foreach (RelativeRect target in rects)
        {
            foreach (RelativeRect source in rects)
            {
                VectorShape shape = stretched.Add(Text($"to {target.Left.ToFraction() * 100:0} from {source.Left.ToFraction() * 100:0}"), PresetShape.RoundRectangle, 120, 80);
                shape.Format.Fill = new PictureFill(new Blip(image), source, new StretchMode(target), null, true);
            }
        }

        Tiles tiled = new(deck, 6, 4);
        foreach (RectAlignment alignment in Enum.GetValues<RectAlignment>())
        {
            foreach (TileMirroring flip in Enum.GetValues<TileMirroring>())
            {
                VectorShape shape = tiled.Add($"tile {alignment} {flip}", PresetShape.Rectangle, 116, 76);
                shape.Format.Fill = Tile(image, 0, 0, 50, 50, flip, alignment);
            }
        }

        foreach ((double x, double y, double sx, double sy) in new[] { (0.0, 0.0, 100.0, 100.0), (0.0, 0.0, 25.0, 25.0), (7.0, 3.0, 50.0, 50.0), (-9.0, 5.0, 40.0, 80.0), (0.0, 0.0, 150.0, 60.0), (0.0, 0.0, -50.0, 50.0) })
        {
            VectorShape shape = tiled.Add(Text($"offset {x} {y} scale {sx} {sy}"), PresetShape.Rectangle, 116, 76);
            shape.Format.Fill = Tile(image, x, y, sx, sy, TileMirroring.None, RectAlignment.TopLeft);
        }

        return deck;
    }

    // TR-FMT-006.
    private static Presentation CreateLines()
    {
        var deck = Presentation.Create();
        Tiles dashes = new(deck, 6, 6);
        foreach (PresetLineDash dash in Enum.GetValues<PresetLineDash>().Where(static dash => dash != PresetLineDash.Unknown))
        {
            foreach (LineCap cap in Enum.GetValues<LineCap>())
            {
                VectorShape shape = dashes.Add($"{dash} {cap}", PresetShape.Rectangle, 120, 56);
                shape.Format.Line = new LineProperties(Length.FromPoints(5), cap, fill: Fill.Solid(Ink), dash: LineDash.Preset(dash), join: LineJoin.Miter());
            }
        }

        Tiles compounds = new(deck, 5, 4);
        foreach (PenAlignment alignment in Enum.GetValues<PenAlignment>())
        {
            foreach (CompoundLine compound in Enum.GetValues<CompoundLine>())
            {
                foreach (PresetShape outline in new[] { PresetShape.Rectangle, PresetShape.Ellipse })
                {
                    VectorShape shape = compounds.Add($"{compound} {alignment} {outline}", outline, 128, 82);
                    shape.Format.Line = new LineProperties(Length.FromPoints(12), LineCap.Flat, compound, alignment, Fill.Solid(Blue), join: LineJoin.Miter());
                }
            }
        }

        Tiles joins = new(deck, 5, 4);
        foreach ((string name, LineJoin join) in new (string, LineJoin)[] { ("round", LineJoin.Round), ("bevel", LineJoin.Bevel), ("miter 100", LineJoin.Miter(Ratio.FromPercent(100))), ("miter 200", LineJoin.Miter(Ratio.FromPercent(200))), ("miter 800", LineJoin.Miter(Ratio.FromPercent(800))) })
        {
            foreach (PresetShape outline in new[] { PresetShape.Rectangle, PresetShape.Triangle, PresetShape.Star5 })
            {
                VectorShape shape = joins.Add($"{name} {outline}", outline, 120, 76);
                shape.Format.Line = new LineProperties(Length.FromPoints(9), LineCap.Flat, fill: Fill.Solid(Ink), join: join);
            }
        }

        foreach (double angle in new[] { 0.0, 45.0, 90.0, 200.0, 315.0 })
        {
            VectorShape shape = joins.Add(Text($"gradient line {angle}"), PresetShape.RoundRectangle, 120, 76);
            shape.Format.Line = new LineProperties(Length.FromPoints(12), LineCap.Flat, fill: new GradientFill(s_stops, new LinearShading(Angle.FromDegrees(angle), false), null, TileMirroring.None, true));
        }

        return deck;
    }

    // TR-FMT-008: each effect over its parameters. Effect lists of more than one effect are the matter of EffectCompositionStudy.
    private static Presentation CreateEffects()
    {
        var deck = Presentation.Create();
        ColorSpec dark = Rgb(0x20, 0x30, 0x50).WithAlpha(Ratio.FromPercent(70));
        Tiles? tiles = null;
        int count = 0;
        void Add(string name, EffectList list)
        {
            if (count++ % 12 == 0)
            {
                tiles = new Tiles(deck, 4, 3);
            }

            VectorShape shape = tiles!.Add(name, count % 2 == 0 ? PresetShape.Ellipse : PresetShape.RoundRectangle, 116, 70);
            shape.Format.Fill = Fill.Solid(Blue);
            shape.Format.Line = Line(2);
            shape.Format.Effects = list;
        }

        OuterShadow shadow = new(dark, Length.FromPoints(4), Length.FromPoints(8), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, false);
        foreach (double blur in new[] { 0.0, 2.0, 8.0, 20.0 })
        {
            Add(Text($"outer blur {blur}"), new EffectList(OuterShadow: shadow with { BlurRadius = Length.FromPoints(blur) }));
        }

        foreach ((double distance, double direction) in new[] { (3.0, 0.0), (12.0, 135.0), (18.0, 225.0), (12.0, 290.0) })
        {
            Add(Text($"outer distance {distance} direction {direction}"), new EffectList(OuterShadow: shadow with { Distance = Length.FromPoints(distance), Direction = Angle.FromDegrees(direction) }));
        }

        foreach ((double x, double y, RectAlignment alignment) in new[] { (90.0, 90.0, RectAlignment.Center), (110.0, 110.0, RectAlignment.Center), (100.0, 50.0, RectAlignment.Bottom), (100.0, -40.0, RectAlignment.Bottom) })
        {
            Add(Text($"outer scale {x} {y} {alignment}"), new EffectList(OuterShadow: shadow with { ScaleX = Ratio.FromPercent(x), ScaleY = Ratio.FromPercent(y), Alignment = alignment, Distance = Length.FromPoints(4) }));
        }

        foreach ((double x, double y) in new[] { (15.0, 0.0), (-20.0, 0.0), (0.0, 8.0) })
        {
            Add(Text($"outer skew {x} {y}"), new EffectList(OuterShadow: shadow with { SkewX = Angle.FromDegrees(x), SkewY = Angle.FromDegrees(y), ScaleY = Ratio.FromPercent(60), Alignment = RectAlignment.Bottom }));
        }

        Add("outer color", new EffectList(OuterShadow: shadow with { Color = Rgb(0xD0, 0x30, 0x60) }));
        foreach (double radius in new[] { 2.0, 6.0, 12.0, 22.0 })
        {
            Add(Text($"glow {radius}"), new EffectList(Glow: new Glow(Rgb(0xE0, 0x80, 0x20).WithAlpha(Ratio.FromPercent(60)), Length.FromPoints(radius))));
        }

        foreach (double radius in new[] { 1.0, 4.0, 9.0, 18.0 })
        {
            Add(Text($"soft edge {radius}"), new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(radius))));
        }

        foreach ((double blur, double distance, double direction) in new[] { (0.0, 6.0, 45.0), (5.0, 4.0, 225.0), (9.0, 0.0, 0.0), (6.0, 14.0, 90.0) })
        {
            Add(Text($"inner blur {blur} distance {distance} direction {direction}"), new EffectList(InnerShadow: new InnerShadow(dark, Length.FromPoints(blur), Length.FromPoints(distance), Angle.FromDegrees(direction))));
        }

        foreach ((double blur, double start, double end, double distance) in new[] { (0.0, 50.0, 35.0, 0.0), (0.5, 60.0, 100.0, 4.0), (4.0, 80.0, 60.0, 0.0), (0.0, 100.0, 90.0, 8.0) })
        {
            Add(Text($"reflection blur {blur} opacity {start} to {end} distance {distance}"), new EffectList(Reflection: Reflection.Default with
            {
                BlurRadius = Length.FromPoints(blur),
                StartOpacity = Ratio.FromPercent(start),
                EndOpacity = Ratio.Zero,
                EndPosition = Ratio.FromPercent(end),
                Distance = Length.FromPoints(distance),
                Direction = Angle.FromDegrees(90),
                ScaleY = Ratio.FromPercent(-100),
                Alignment = RectAlignment.BottomLeft,
                RotateWithShape = false,
            }));
        }

        foreach ((double radius, bool grow) in new[] { (2.0, true), (8.0, true), (4.0, false) })
        {
            Add(Text($"blur {radius} grow {grow}"), new EffectList(Blur: new Blur(Length.FromPoints(radius), grow)));
        }

        foreach (BlendMode blend in Enum.GetValues<BlendMode>())
        {
            Add($"overlay {blend}", new EffectList(FillOverlay: new FillOverlay(Fill.Solid(Rgb(0xF0, 0xB0, 0x60)), blend)));
        }

        return deck;
    }

    private static PictureFill Tile(ImageReference image, double x, double y, double scaleX, double scaleY, TileMirroring flip, RectAlignment alignment)
    {
        return new PictureFill(new Blip(image), null, new TileMode(Length.FromPoints(x), Length.FromPoints(y), Ratio.FromPercent(scaleX), Ratio.FromPercent(scaleY), flip, alignment), null, true);
    }

    private static RelativeRect Inset(double left, double top, double right, double bottom)
    {
        return new RelativeRect(Ratio.FromPercent(left), Ratio.FromPercent(top), Ratio.FromPercent(right), Ratio.FromPercent(bottom));
    }

    // 64 x 48, without symmetry: a wedge in one corner, a stripe, and two ramps. The file says 96 dots an inch, because PowerPoint for
    // macOS takes 144 for one that says nothing.
    private static byte[] CreatePicture()
    {
        using var image = RasterImage.Create(64, 48, PixelFormat.Rgba32);
        for (int y = 0; y < 48; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 64; x++)
            {
                (byte red, byte green, byte blue) = x + (2 * y) < 40 ? ((byte)0xD0, (byte)0x30, (byte)0x30)
                    : y is >= 34 and < 40 ? ((byte)0x20, (byte)0x20, (byte)0x28)
                    : ((byte)(60 + (x * 3)), (byte)(200 - (y * 3)), (byte)(x > 48 ? 0xF0 : 0x80));
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = (red, green, blue, 255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgb, Dpi: 96));
        return stream.ToArray();
    }

    /// <summary>Places shapes in the middle of the cells of a grid, slide after slide, each with a label above.</summary>
    internal sealed class Tiles(Presentation deck, int columns, int rows)
    {
        private Slide? _slide;
        private int _count;

        public VectorShape Add(string name, PresetShape preset, double width, double height)
        {
            int cell = _count++ % (columns * rows);
            if (cell == 0)
            {
                _slide = AddSlide(deck);
            }

            (double cellWidth, double cellHeight) = (936.0 / columns, 528.0 / rows);
            double x = 12 + (cell % columns * cellWidth);
            double y = 8 + (cell / columns * cellHeight);
            AddLabel(_slide!, x, y, cellWidth - 4, name, 6);

            // Whole points, so that a difference of a pixel is not one of rounding.
            return AddShape(_slide!, name, preset, Math.Round(x + ((cellWidth - width) / 2)), Math.Round(y + 8 + ((cellHeight - 8 - height) / 2)), width, height);
        }
    }
}
