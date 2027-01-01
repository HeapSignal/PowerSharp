// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Collections;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The formatting fields of the view (spec 10 section 12.1, FR-FMT-420, FR-FMT-421): the effective values, which are what is shown, and at <see cref="DetailLevel.Full"/> where each comes from.
/// </summary>
/// <remarks>A value that nothing declares, so that only the built-in default applies, is left out.</remarks>
internal static class FormattingDescriber
{
    internal static IDeckViewContributor Shapes { get; } = new ShapeFormattingContributor();

    internal static IDeckViewContributor Slides { get; } = new SlideFormattingContributor();

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static string TokenOf<T>(NameTable<T> tokens, T value)
        where T : struct
    {
        return tokens.FindName(value) ?? CamelCase(value.ToString()!);
    }

    private static DeckViewValue Object(List<KeyValuePair<string, DeckViewValue>> members)
    {
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static DeckViewValue Token(string value)
    {
        return DeckViewValue.FromToken(value);
    }

    private static DeckViewValue Points(Length length)
    {
        return TextStyleViewBuilder.PointsOf(length);
    }

    private static string KindOf(Fill fill)
    {
        return fill switch
        {
            NoFill => "none",
            SolidFill => "solid",
            GradientFill => "gradient",
            PatternFill => "pattern",
            PictureFill => "picture",
            GroupFill => "group",
            _ => "unknown",
        };
    }

    internal static List<KeyValuePair<string, DeckViewValue>> FillSummary(Fill fill, ColorScope theme, Presentation? presentation)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>> { new("type", Token(KindOf(fill))) };
        switch (fill)
        {
            case SolidFill solid:
                members.Add(new("color", ColorSummary.Of(solid.Color, theme)));
                break;
            case GradientFill gradient:
                {
                    var summary = new List<KeyValuePair<string, DeckViewValue>>
                {
                    new("kind", Token(gradient.Shading is PathShading path
                        ? path.Kind switch { PathShadeKind.Circle => "radial", PathShadeKind.Rectangle => "rectangle", _ => "path" }
                        : "linear")),
                };
                    if (gradient.Shading is LinearShading linear)
                    {
                        summary.Add(new("angle", ValueRendering.AngleOf(linear.Angle)));
                        if (linear.Scaled == true)
                        {
                            summary.Add(new("scaled", DeckViewValue.FromBoolean(true)));
                        }
                    }

                    summary.Add(new("stops", DeckViewValue.FromArray([.. gradient.Stops.Select(stop => Object(
                [
                    new("position", ValueRendering.FractionOf(stop.Position)),
                    new("color", ColorSummary.Of(stop.Color, theme)),
                ]))])));
                    AddPlacement(summary, gradient);
                    members.Add(new("gradient", Object(summary)));
                    break;
                }

            case PatternFill pattern:
                {
                    var summary = new List<KeyValuePair<string, DeckViewValue>>();
                    if (pattern.Pattern is { } preset && preset != PresetPattern.Unknown)
                    {
                        summary.Add(new("preset", Token(PresetPatternTokens.GetToken(preset))));
                    }

                    if (pattern.Foreground is { } foreground)
                    {
                        summary.Add(new("foreground", ColorSummary.Of(foreground, theme)));
                    }

                    if (pattern.Background is { } background)
                    {
                        summary.Add(new("background", ColorSummary.Of(background, theme)));
                    }

                    members.Add(new("pattern", Object(summary)));
                    break;
                }

            case PictureFill picture:
                members.Add(new("picture", Object(PictureSummary(picture, presentation))));
                break;
        }

        return members;
    }

    // Where a gradient begins and how it repeats, as FillSpec reads it. What FillSpec takes when a member is left out is left out here too.
    private static void AddPlacement(List<KeyValuePair<string, DeckViewValue>> summary, GradientFill gradient)
    {
        RelativeRect tile = gradient.TileRect ?? RelativeRect.None;
        if (gradient.Shading is PathShading path)
        {
            RelativeRect focus = path.FocusRect ?? RelativeRect.None;
            if (CornerOf(focus, tile) is { } corner)
            {
                // The name of a corner stands for its tile rectangle too.
                summary.Add(new("focus", Token(corner)));
                tile = RelativeRect.None;
            }
            else if (focus != GradientFocus.Center.Focus)
            {
                summary.Add(new("focus", ValueRendering.RelativeRectOf(focus)));
            }
        }

        if (tile != RelativeRect.None)
        {
            summary.Add(new("tileRect", ValueRendering.RelativeRectOf(tile)));
        }

        if (gradient.Flip != TileMirroring.None)
        {
            summary.Add(new("flip", Token(TokenOf(FillRequest.Flips, gradient.Flip))));
        }

        if (gradient.RotateWithShape == false)
        {
            summary.Add(new("rotateWithShape", DeckViewValue.FromBoolean(false)));
        }
    }

    private static string? CornerOf(RelativeRect focus, RelativeRect tile)
    {
        foreach (RectCorner corner in (ReadOnlySpan<RectCorner>)[RectCorner.TopLeft, RectCorner.TopRight, RectCorner.BottomLeft, RectCorner.BottomRight])
        {
            if (GradientFocus.FromCorner(corner) == (focus, tile))
            {
                return CamelCase(corner.ToString());
            }
        }

        return null;
    }

    private static List<KeyValuePair<string, DeckViewValue>> PictureSummary(PictureFill picture, Presentation? presentation)
    {
        var summary = new List<KeyValuePair<string, DeckViewValue>>();
        Blip blip = picture.Blip;
        if ((blip.Image ?? blip.SvgPicture) is { IsDefault: false } used && presentation?.ImagesOrNull?.FindForUse(used) is { } found)
        {
            summary.Add(new("image", Token(found.Ref)));
        }

        summary.Add(new("mode", Token(picture.DrawnMode is TileMode ? "tile" : "stretch")));
        if (picture.SourceRect is { } crop && (crop.Left != Ratio.Zero || crop.Top != Ratio.Zero || crop.Right != Ratio.Zero || crop.Bottom != Ratio.Zero))
        {
            summary.Add(new("crop", ValueRendering.RelativeRectOf(crop)));
        }

        return summary;
    }

    private static DeckViewValue? LineSummary(EffectiveLine line, ColorScope theme)
    {
        if (line.Fill.Source == SourceLevel.BuiltInDefault && line.Width.Source == SourceLevel.BuiltInDefault)
        {
            return null;
        }

        // A line is visible unless the view says otherwise.
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        if (!line.IsVisible)
        {
            members.Add(new("visible", DeckViewValue.FromBoolean(false)));
            return Object(members);
        }

        members.AddRange(FillSummary(line.Fill.Value, theme, null));
        members.Add(new("width", Points(line.Width.Value)));
        if (line.Dash.Source != SourceLevel.BuiltInDefault && !line.Dash.Value.Equals(LineDash.Solid))
        {
            members.Add(new("dash", DashOf(line.Dash.Value)));
        }

        if (line.Cap.Source != SourceLevel.BuiltInDefault && line.Cap.Value != LineCap.Flat)
        {
            members.Add(new("cap", Token(TokenOf(LineRequest.Caps, line.Cap.Value))));
        }

        if (line.Compound.Source != SourceLevel.BuiltInDefault && line.Compound.Value != CompoundLine.Single)
        {
            members.Add(new("compound", Token(TokenOf(LineRequest.Compounds, line.Compound.Value))));
        }

        foreach ((string name, LineEnd end) in new[] { ("head", line.Head.Value), ("tail", line.Tail.Value) })
        {
            if (end.Type != LineEndType.None)
            {
                members.Add(new(name, Token(TokenOf(LineRequest.EndTypes, end.Type))));
            }
        }

        if (line.Sketch.Value is { Type: not SketchedLineStyle.None } sketch)
        {
            members.Add(new("sketch", Token(TokenOf(LineRequest.Sketches, sketch.Type))));
        }

        return Object(members);
    }

    // A preset by its name, and a pattern of its own as the operations read it: the lengths of the dashes and spaces in multiples of the width.
    private static DeckViewValue DashOf(LineDash dash)
    {
        return dash switch
        {
            PresetDash preset => Token(TokenOf(LineRequest.Dashes, preset.Value)),
            CustomDash { Stops.Count: > 0 } custom => DeckViewValue.FromArray([.. custom.Stops.SelectMany(static stop => new[] { stop.Dash, stop.Space })
                .Select(static length => DeckViewValue.FromNumber(length.Units / (double)Ratio.UnitsPerWhole))]),
            _ => Token("custom"),
        };
    }

    internal static List<DeckViewValue> EffectSummaries(EffectProperties effects, ColorScope theme)
    {
        var result = new List<DeckViewValue>();
        if (effects is EffectDag)
        {
            result.Add(Object([new("type", Token("effectDag"))]));
            return result;
        }

        var list = (EffectList)effects;
        void Add(string type, params (string Name, DeckViewValue Value)[] parameters)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>> { new("type", Token(type)) };
            foreach ((string name, DeckViewValue value) in parameters)
            {
                members.Add(new(name, value));
            }

            result.Add(Object(members));
        }

        DeckViewValue Color(ColorSpec color)
        {
            return ColorSummary.Of(color, theme);
        }

        if (list.OuterShadow is { } outer)
        {
            Add("outerShadow", ("color", Color(outer.Color)), ("blur", Points(outer.BlurRadius)), ("distance", Points(outer.Distance)), ("direction", ValueRendering.AngleOf(outer.Direction)));
        }

        if (list.InnerShadow is { } inner)
        {
            Add("innerShadow", ("color", Color(inner.Color)), ("blur", Points(inner.BlurRadius)), ("distance", Points(inner.Distance)), ("direction", ValueRendering.AngleOf(inner.Direction)));
        }

        if (list.PresetShadow is { } preset)
        {
            Add("presetShadow", ("preset", Token(preset.Preset == PresetShadowKind.Unknown ? "unknown" : PresetShadowKindTokens.GetToken(preset.Preset))), ("color", Color(preset.Color)), ("distance", Points(preset.Distance)), ("direction", ValueRendering.AngleOf(preset.Direction)));
        }

        if (list.Glow is { } glow)
        {
            Add("glow", ("color", Color(glow.Color)), ("radius", Points(glow.Radius)));
        }

        if (list.SoftEdge is { } softEdge)
        {
            Add("softEdge", ("radius", Points(softEdge.Radius)));
        }

        if (list.Reflection is { } reflection)
        {
            Add("reflection", ("blur", Points(reflection.BlurRadius)), ("distance", Points(reflection.Distance)), ("startOpacity", ValueRendering.FractionOf(reflection.StartOpacity)), ("endPosition", ValueRendering.FractionOf(reflection.EndPosition)));
        }

        if (list.Blur is { } blur)
        {
            Add("blur", ("radius", Points(blur.Radius)));
        }

        if (list.FillOverlay is { } overlay)
        {
            Add("fillOverlay", ("fill", Object(FillSummary(overlay.Fill, theme, null))));
        }

        return result;
    }

    private static DeckViewValue? ThreeDSummary(Scene3D? scene, Shape3D? shape)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>();
        if (scene is not null && scene.Camera.Preset != PresetCamera.Unknown)
        {
            members.Add(new("camera", Token(PresetCameraTokens.GetToken(scene.Camera.Preset))));
        }

        if (shape?.Top is { } bevel)
        {
            members.Add(new("bevelTop", Token(BevelPresetTokens.GetToken(bevel.Preset ?? BevelPreset.Circle))));
        }

        if (shape?.ExtrusionHeight is { } height && height != Length.Zero)
        {
            members.Add(new("extrusion", Points(height)));
        }

        if (shape?.Material is { } material && material != PresetMaterial.Unknown)
        {
            members.Add(new("material", Token(PresetMaterialTokens.GetToken(material))));
        }

        return members.Count == 0 ? null : Object(members);
    }

    private sealed class ShapeFormattingContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_fill = new("fill", DetailLevel.Style);
        private static readonly DeckViewField s_line = new("line", DetailLevel.Style);
        private static readonly DeckViewField s_effects = new("effects", DetailLevel.Style);
        private static readonly DeckViewField s_threeD = new("threeD", DetailLevel.Style);
        private static readonly DeckViewField s_sources = new("formatSources", DetailLevel.Full);
        private static readonly DeckViewField s_effectDag = new("effectDag", DetailLevel.Full);
        private static readonly DeckViewField s_hidden = new("hiddenFormatting", DetailLevel.Full);
        private static readonly DeckViewField s_imageLayer = new("imageLayer", DetailLevel.Full);
        private static readonly DeckViewField s_corrections = new("pictureCorrections", DetailLevel.Full);
        private static readonly DeckViewField s_svgImage = new("svgPicture", DetailLevel.Full);
        private static readonly DeckViewField s_fillEffects = new("fillImageEffects", DetailLevel.Full);

        // The names of the properties of the effective format, a fixed set, as members of the view.
        private static readonly ConcurrentDictionary<string, string> s_sourceNames = new(StringComparer.Ordinal);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
            [s_fill, s_line, s_effects, s_threeD, s_sources, s_effectDag, s_hidden, s_imageLayer, s_corrections, s_svgImage, s_fillEffects];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (node is not (VectorShape or Connector or PictureShape or ShapeGroup) || LayoutContributor.PageOf(node) is not { } page)
            {
                return;
            }

            var theme = ColorScope.Of(page.GetEffectiveTheme(), builder);
            EffectiveShapeFormat format = node.GetEffectiveFormat();
            Presentation? presentation = node.Presentation;

            // The fill of a picture frame lies behind its picture, which the picture fields describe.
            if (format.Fill.Source != SourceLevel.BuiltInDefault)
            {
                _ = builder.Set(s_fill, Object(FillSummary(format.Fill.Value, theme, presentation)));
            }

            if (node is not ShapeGroup && LineSummary(format.Line, theme) is { } line)
            {
                _ = builder.Set(s_line, line);
            }

            if (format.Effects.Source != SourceLevel.BuiltInDefault && EffectSummaries(format.Effects.Value, theme) is { Count: > 0 } effects)
            {
                _ = builder.Set(s_effects, DeckViewValue.FromArray(effects));
            }

            if (ThreeDSummary(format.Scene3D.Value, format.Shape3D.Value) is { } threeD)
            {
                _ = builder.Set(s_threeD, threeD);
            }

            if (builder.Includes(s_sources))
            {
                Full(node, format, builder);
            }
        }

        private static void Full(Shape node, EffectiveShapeFormat format, DeckViewNodeBuilder builder)
        {
            var sources = new List<KeyValuePair<string, DeckViewValue>>(16);
            bool ownSources = false;
            void Add(string name, SourceLevel source)
            {
                if (source != SourceLevel.BuiltInDefault)
                {
                    ownSources |= source != SourceLevel.ShapeStyle;
                    sources.Add(new(name, TextStyleViewBuilder.TokenOf(source)));
                }
            }

            void Explain(FormatQuery query, ShapeFormatProperty property)
            {
                EffectiveExplanation item = FormatResolver.Explain(query, property);
                Add(s_sourceNames.GetOrAdd(item.Property, static property => CamelCase(property.Replace(".", "", StringComparison.Ordinal))), item.Source);
            }

            // In the order of ShapeFormatProperty. The members of a line come from the same levels in the effective format, which is there already.
            var query = FormatQuery.Of(node, null);
            EffectiveLine line = format.Line;
            Explain(query, ShapeFormatProperty.Fill);
            Add("lineFill", line.Fill.Source);
            Add("lineWidth", line.Width.Source);
            Add("lineCap", line.Cap.Source);
            Add("lineCompound", line.Compound.Source);
            Add("lineAlignment", line.Alignment.Source);
            Add("lineDash", line.Dash.Source);
            Add("lineJoin", line.Join.Source);
            Add("lineHead", line.Head.Source);
            Add("lineTail", line.Tail.Source);
            Add("lineSketch", line.Sketch.Source);
            Explain(query, ShapeFormatProperty.Effects);
            Explain(query, ShapeFormatProperty.Scene3D);
            Explain(query, ShapeFormatProperty.Shape3D);

            // What only the shape style gives is not worth listing: the style fields say it already.
            if (ownSources)
            {
                _ = builder.Set(s_sources, Object(sources));
            }

            if (format.Effects.Value is EffectDag)
            {
                _ = builder.Set(s_effectDag, DeckViewValue.FromBoolean(true));
            }

            ShapeFormat? own = node switch
            {
                VectorShape auto => auto.FormatOrNull,
                Connector connector => connector.FormatOrNull,
                PictureShape picture => picture.FormatOrNull,
                _ => null,
            };
            if (own?.Hidden is { } hidden)
            {
                var kinds = new List<DeckViewValue>(5);
                foreach ((string name, bool present) in new[]
                {
                    ("fill", hidden.Fill is not null), ("line", hidden.Line is not null), ("effects", hidden.Effects is not null),
                    ("scene3D", hidden.Scene3D is not null), ("shape3D", hidden.Shape3D is not null),
                })
                {
                    if (present)
                    {
                        kinds.Add(Token(name));
                    }
                }

                _ = builder.Set(s_hidden, DeckViewValue.FromArray(kinds));
            }

            PictureFill? fill = (node as PictureShape)?.Fill ?? format.Fill.Value as PictureFill;
            if (fill is null)
            {
                return;
            }

            if (fill.Blip.ImageLayer is { Effects.Count: > 0 } layer)
            {
                _ = builder.Set(s_imageLayer, DeckViewValue.FromArray([.. layer.Effects.Select(static effect => Token(
                    effect is ArtisticEffect artistic ? CamelCase(artistic.Kind.ToString()) : CamelCase(effect.GetType().Name)))]));
            }

            if (node is PictureShape && fill.Blip.ImageLayer is not null)
            {
                Corrections(s_corrections, fill.Blip.GetPictureCorrections(), builder);
            }

            if (fill.Blip.SvgPicture is { IsDefault: false })
            {
                _ = builder.Set(s_svgImage, DeckViewValue.FromBoolean(true));
            }

            // The effects of a picture frame are in imageEffects of the picture fields.
            if (node is not PictureShape && fill.Blip.Effects.Count > 0)
            {
                _ = builder.Set(s_fillEffects, DeckViewValue.FromArray([.. fill.Blip.Effects.Select(static effect => Token(ImageEffectRequest.TypeOf(effect)))]));
            }
        }
    }

    // The values in the units of setPictureCorrections; what changes nothing is left out.
    private static void Corrections(DeckViewField field, PictureCorrectionValues values, DeckViewNodeBuilder builder)
    {
        if (values.IsNeutral)
        {
            return;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>>(5);
        Add("brightness", values.Brightness, default);
        Add("contrast", values.Contrast, default);
        Add("saturation", values.Saturation ?? PictureCorrectionValues.Whole, PictureCorrectionValues.Whole);
        if (values.Temperature is { } kelvin and not PictureCorrectionValues.NeutralTemperature)
        {
            members.Add(new("temperature", DeckViewValue.FromInteger(kelvin)));
        }

        Add("sharpness", values.Sharpness, default);
        _ = builder.Set(field, Object(members));

        void Add(string name, Ratio value, Ratio neutral)
        {
            if (value != neutral)
            {
                members.Add(new(name, DeckViewValue.FromNumber(value.Percent)));
            }
        }
    }

    private sealed class SlideFormattingContributor : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_background = new("background", DetailLevel.Style);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_background];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            if (!builder.Includes(s_background))
            {
                return;
            }

            EffectiveBackground background = node.GetEffectiveBackground();
            if (background.Fill.Source == SourceLevel.BuiltInDefault)
            {
                return;
            }

            string source = background.Source.BackgroundOrNull?.StyleReference is not null ? "style"
                : ReferenceEquals(background.Source, node) ? "own"
                : background.Source is SlideLayout ? "layout"
                : "master";
            var members = new List<KeyValuePair<string, DeckViewValue>> { new("source", Token(source)) };
            members.Add(new("fill", Object(FillSummary(background.Fill.Value, node.GetEffectiveTheme(), node.Presentation))));
            _ = builder.Set(s_background, Object(members));
        }
    }
}
