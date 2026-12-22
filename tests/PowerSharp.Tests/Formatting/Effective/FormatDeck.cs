// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tests.Themes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formatting.Effective;

// A slide, layout and master with a body placeholder each, and a theme whose second styles use phClr.
internal sealed class FormatDeck
{
    public static readonly ColorSpec Red = ColorSpec.FromSrgb(0xC0, 0, 0);
    public static readonly ColorSpec Green = ColorSpec.FromSrgb(0, 0xC0, 0);
    public static readonly ColorSpec Blue = ColorSpec.FromSrgb(0, 0, 0xC0);
    public static readonly ColorSpec PlaceholderColor = ColorSpec.FromScheme(ThemeColorName.PlaceholderColor);

    public FormatDeck()
    {
        ThemeFormats formats = Pages.Master.Theme.Formats;
        formats.SetFillStyle(1, Fill.Solid(PlaceholderColor.Darker(Ratio.FromPercent(25))));
        formats.SetBackgroundFillStyle(1, Fill.Solid(PlaceholderColor));
        formats.SetLineStyle(1, new LineProperties(new Length(25_400), fill: Fill.Solid(PlaceholderColor), dash: LineDash.Preset(PresetLineDash.Dash), join: new BevelJoin()));
        formats.SetEffectStyle(1, new ThemeEffectStyle(
            new EffectList(Glow: new Glow(PlaceholderColor, new Length(100))),
            new Scene3D(new Camera3D(PresetCamera.PerspectiveFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null),
            new Shape3D(null, new Length(500), null, null, null, null, PlaceholderColor, null)));
        Slide = Add(Pages.Slide);
        Layout = Add(Pages.Layout);
        Master = Add(Pages.Master);
    }

    public EffectiveThemeDeck Pages { get; } = new();

    public VectorShape Slide { get; }

    public VectorShape Layout { get; }

    public VectorShape Master { get; }

    public static ShapeStyleReference Style(int line, int fill, int effect)
    {
        return new ShapeStyleReference
        {
            Line = new StyleMatrixReference(line, Blue),
            Fill = new StyleMatrixReference(fill, Blue),
            Effect = new StyleMatrixReference(effect, Blue),
        };
    }

    private static VectorShape Add(SlideBase page)
    {
        var shape = new VectorShape { Placeholder = new Placeholder(PlaceholderRole.Body, 1) };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }
}
