// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.DocsSite;

// Lengths, colors, fills, lines, effects and 3D as the operations take them.
internal static partial class OperationsWriter
{
    // The quick presets that an effect starts from when members are left out.
    private static readonly OuterShadow s_shadow = QuickEffectPresets.TryGet("mediumShadow", out EffectList? medium) ? medium.OuterShadow! : throw new InvalidOperationException("There is no medium shadow.");
    private static readonly Reflection s_reflection = QuickEffectPresets.TryGet("halfReflection", out EffectList? half) ? half.Reflection! : throw new InvalidOperationException("There is no half reflection.");

    // Pixels, or another unit when it says the length exactly and pixels do not.
    private static JsonNode Size(Length length)
    {
        long emu = length.Emu;
        return emu == 0 ? 0
            : Exact(9525, 2, "px") ?? Exact(12700, 2, "pt") ?? Exact(914400, 3, "in") ?? Exact(360000, 2, "cm") ?? Text(Math.Round(emu / 9525.0, 2), "px");

        JsonNode? Exact(double unit, int decimals, string name)
        {
            double value = Math.Round(emu / unit, decimals);
            return Math.Abs((value * unit) - emu) <= 1 ? Text(value, name) : null;
        }

        static JsonNode Text(double value, string name)
        {
            return Say($"{value}{name}");
        }
    }

    // A place or a size on the slide; one that is as large as the slide is 100%.
    private static JsonNode Size(Length length, Length whole)
    {
        return length == whole ? "100%" : Size(length);
    }

    private static double Points(Length length)
    {
        return Math.Round(length.ToPoints(), 2);
    }

    private static double Degrees(Angle angle)
    {
        return Math.Round(angle.Degrees, 3);
    }

    private static double Part(Ratio ratio)
    {
        return Math.Round(ratio.ToFraction(), 5);
    }

    private static double Percent(Ratio ratio)
    {
        return Math.Round(ratio.Percent, 3);
    }

    private static JsonNode ColorOf(ColorSpec color)
    {
        if (color.Kind == ColorKind.Srgb && color.Transforms.All(static t => t.Kind == ColorTransformKind.Alpha) && color.Transforms.Count <= 1)
        {
            double alpha = color.Transforms.Count == 0 ? 1 : color.Transforms[0].RatioValue.ToFraction();
            string hex = $"#{color.Srgb.R:X2}{color.Srgb.G:X2}{color.Srgb.B:X2}";
            return alpha is >= 1 or < 0 ? hex : $"{hex}{(int)Math.Round(alpha * 255):X2}";
        }

        return JsonSerializer.SerializeToNode(ColorValueJson.FromColor(color))!;
    }

    private static JsonObject? RectOf(RelativeRect? rect)
    {
        return rect is not { } r ? null : Obj(("l", Part(r.Left)), ("t", Part(r.Top)), ("r", Part(r.Right)), ("b", Part(r.Bottom)));
    }

    private sealed partial class Batch
    {
        private JsonNode? FillOf(Fill? fill, string about = "fill")
        {
            switch (fill)
            {
                case null:
                    return null;
                case NoFill:
                    return "none";
                case GroupFill:
                    return "group";
                case SolidFill solid:
                    return ColorOf(solid.Color);
                case GradientFill gradient:
                    return GradientOf(gradient);
                case PatternFill { Pattern: { } pattern } pattered:
                    return Obj(
                        ("type", "pattern"), ("preset", PresetPatternTokens.GetToken(pattern)), ("foreground", pattered.Foreground is null ? null : ColorOf(pattered.Foreground)),
                        ("background", pattered.Background is null ? null : ColorOf(pattered.Background)));
                case PictureFill picture:
                    return PictureOf(picture, about);
                default:
                    Miss($"the {about} of the kind {fill.GetType().Name}");
                    return null;
            }
        }

        private static JsonObject GradientOf(GradientFill gradient)
        {
            JsonNode?[] stops = [.. gradient.Stops.Select(static s => Obj(("position", Part(s.Position)), ("color", ColorOf(s.Color))))];
            string? flip = gradient.Flip == TileMirroring.None ? null : Camel(gradient.Flip);
            if (gradient.Shading is not PathShading path)
            {
                var linear = gradient.Shading as LinearShading;
                return Obj(
                    ("type", "gradient"), ("angle", linear is null || linear.Angle == Angle.Zero ? null : Degrees(linear.Angle)), ("scaled", linear?.Scaled == true ? true : null), ("stops", stops),
                    ("tileRect", RectOf(gradient.TileRect)), ("flip", flip), ("rotateWithShape", gradient.RotateWithShape));
            }

            string kind = path.Kind switch { PathShadeKind.Rectangle => "rectangle", PathShadeKind.Shape => "path", _ => "radial" };
            JsonNode? focus = RectOf(path.FocusRect);
            bool isTiled = false;
            foreach ((string? name, (RelativeRect Focus, RelativeRect Tile) preset) in ((string?, (RelativeRect, RelativeRect))[])
                [
                    (null, GradientFocus.Center), ("topLeft", GradientFocus.FromCorner(RectCorner.TopLeft)), ("topRight", GradientFocus.FromCorner(RectCorner.TopRight)),
                    ("bottomLeft", GradientFocus.FromCorner(RectCorner.BottomLeft)), ("bottomRight", GradientFocus.FromCorner(RectCorner.BottomRight)),
                ])
            {
                if (path.FocusRect == preset.Focus && (gradient.TileRect ?? default(RelativeRect)) == preset.Tile)
                {
                    focus = name;
                    isTiled = true;
                    break;
                }
            }

            return Obj(
                ("type", "gradient"), ("kind", kind), ("focus", focus), ("stops", stops), ("tileRect", isTiled ? null : RectOf(gradient.TileRect)), ("flip", flip), ("rotateWithShape", gradient.RotateWithShape));
        }

        private JsonObject? PictureOf(PictureFill picture, string about)
        {
            if (picture.Blip.Image is not { } image || deck.Images.Find(image.Id) is not { } found)
            {
                Miss($"the {about} with a linked image");
                return null;
            }

            Ratio? opacity = picture.Blip.Effects.OfType<AlphaModulateFixedEffect>().FirstOrDefault()?.Amount;
            if (picture.Blip.Effects.Count > (opacity is null ? 0 : 1))
            {
                Miss($"the image effects of the {about}");
            }

            JsonObject? tile = null;
            if (picture.Mode is TileMode tiles)
            {
                tile = Obj(
                    ("offsetX", tiles.OffsetX.Emu == 0 ? null : Size(tiles.OffsetX)), ("offsetY", tiles.OffsetY.Emu == 0 ? null : Size(tiles.OffsetY)),
                    ("scaleX", tiles.ScaleX == Ratio.One ? null : Part(tiles.ScaleX)), ("scaleY", tiles.ScaleY == Ratio.One ? null : Part(tiles.ScaleY)),
                    ("flip", tiles.Flip == TileMirroring.None ? null : Camel(tiles.Flip)), ("alignment", tiles.Alignment == RectAlignment.TopLeft ? null : Camel(tiles.Alignment)));
            }
            else if (picture.Mode is StretchMode { FillRect: { IsNone: false } })
            {
                Miss($"the place of the image in the {about} (no member in the fill)");
            }

            return Obj(
                ("type", "picture"), ("image", found.Ref), ("mode", tile is null ? null : "tile"), ("crop", picture.SourceRect is { IsNone: false } crop ? RectOf(crop) : null),
                ("tile", tile is { Count: > 0 } ? tile : null), ("transparency", opacity is { } part ? Math.Round(1 - part.ToFraction(), 5) : null), ("rotateWithShape", picture.RotateWithShape));
        }

        // What of a line differs from the line that the shape has without it.
        private JsonNode? LineOf(LineProperties line, EffectiveLine? before = null)
        {
            if (line.Fill is NoFill)
            {
                return "none";
            }

            JsonNode? paint = line.Fill is GradientFill or PatternFill ? FillOf(line.Fill, "line") : null;
            JsonObject result = Obj(
                ("width", line.Width is not { } width || width == before?.Width.Value ? null : Size(width)), ("color", line.Fill is SolidFill solid ? ColorOf(solid.Color) : null), ("fill", paint),
                ("dash", line.Dash is null || line.Dash.Equals(before?.Dash.Value) ? null : DashOf(line.Dash)), ("cap", line.Cap is not { } cap || cap == before?.Cap.Value ? null : Camel(cap)),
                ("join", line.Join is null || line.Join.Equals(before?.Join.Value) ? null : line.Join is MiterJoin ? "miter" : line.Join is BevelJoin ? "bevel" : "round"),
                ("miterLimit", line.Join is MiterJoin { Limit: { } limit } && !line.Join.Equals(before?.Join.Value) ? Part(limit) : null),
                ("compound", line.Compound is not { } compound || compound == before?.Compound.Value ? null : Camel(compound)),
                ("alignment", line.Alignment is not { } alignment || alignment == before?.Alignment.Value ? null : Camel(alignment)), ("head", EndOf(line.Head)), ("tail", EndOf(line.Tail)),
                ("sketch", line.Sketch is null ? null : Camel(line.Sketch.Type)));
            return result.Count == 0 ? null : result;

            static JsonObject? EndOf(LineEnd? end)
            {
                return end is null || end.Type == LineEndType.None ? null : Obj(
                    ("type", Camel(end.Type)), ("width", end.Width is null or LineEndSize.Medium ? null : Camel(end.Width)), ("length", end.Length is null or LineEndSize.Medium ? null : Camel(end.Length)));
            }

            static JsonNode? DashOf(LineDash dash)
            {
                return dash switch
                {
                    PresetDash preset => preset.Value switch
                    {
                        PresetLineDash.LargeDash => "lgDash",
                        PresetLineDash.LargeDashDot => "lgDashDot",
                        PresetLineDash.LargeDashDotDot => "lgDashDotDot",
                        PresetLineDash.SystemDash => "sysDash",
                        PresetLineDash.SystemDot => "sysDot",
                        PresetLineDash.SystemDashDot => "sysDashDot",
                        PresetLineDash.SystemDashDotDot => "sysDashDotDot",
                        _ => Camel(preset.Value),
                    },
                    CustomDash custom => new JsonArray([.. custom.Stops.SelectMany(static s => (JsonNode?[])[Part(s.Dash), Part(s.Space)])]),
                    _ => null,
                };
            }
        }

        private JsonNode? EffectsOf(EffectProperties effects)
        {
            if (effects is not EffectList list)
            {
                Miss("effects as a graph");
                return null;
            }

            JsonObject result = Obj(
                ("outerShadow", list.OuterShadow is { } outer ? Shadow(outer) : null),
                ("innerShadow", list.InnerShadow is { } inner ? Obj(
                    ("color", ColorOf(inner.Color)), ("blur", Or(inner.BlurRadius, Length.FromPoints(5))), ("distance", Or(inner.Distance, Length.FromPoints(4))), ("direction", Or(inner.Direction, Angle.Quarter))) : null),
                ("presetShadow", list.PresetShadow is { } preset ? Obj(
                    ("preset", PresetShadowKindTokens.GetToken(preset.Preset)), ("color", ColorOf(preset.Color)), ("distance", Size(preset.Distance)), ("direction", Degrees(preset.Direction))) : null),
                ("glow", list.Glow is { } glow ? Obj(("color", ColorOf(glow.Color)), ("radius", Size(glow.Radius))) : null),
                ("softEdge", list.SoftEdge is { } edge ? Obj(("radius", Size(edge.Radius))) : null),
                ("reflection", list.Reflection is { } mirrored ? Mirrored(mirrored) : null),
                ("blur", list.Blur is { } blur ? Obj(("radius", Size(blur.Radius)), ("grow", blur.Grow ? null : false)) : null),
                ("fillOverlay", list.FillOverlay is { } overlay ? Obj(
                    ("fill", FillOf(overlay.Fill, "fill overlay")), ("blend", overlay.Blend == BlendMode.Over ? null : overlay.Blend == BlendMode.Multiply ? "mult" : Camel(overlay.Blend))) : null));
            return result.Count == 0 ? "none" : result;

            static JsonObject Shadow(OuterShadow s)
            {
                return Obj(
                    ("color", ColorOf(s.Color)), ("blur", Or(s.BlurRadius, s_shadow.BlurRadius)), ("distance", Or(s.Distance, s_shadow.Distance)), ("direction", Or(s.Direction, s_shadow.Direction)),
                    ("scaleX", Or(s.ScaleX, s_shadow.ScaleX)), ("scaleY", Or(s.ScaleY, s_shadow.ScaleY)), ("skewX", Or(s.SkewX, s_shadow.SkewX)), ("skewY", Or(s.SkewY, s_shadow.SkewY)),
                    // Where a shadow is not scaled or skewed, it is the same whatever it hangs on.
                    ("alignment", s.Alignment == s_shadow.Alignment || (s.ScaleX == Ratio.One && s.ScaleY == Ratio.One && s.SkewX == default && s.SkewY == default) ? null : Camel(s.Alignment)),
                    ("rotateWithShape", s.RotateWithShape == s_shadow.RotateWithShape ? null : s.RotateWithShape));
            }

            static JsonObject Mirrored(Reflection r)
            {
                Reflection d = s_reflection;
                return Obj(
                    ("blur", Or(r.BlurRadius, d.BlurRadius)), ("startOpacity", Or(r.StartOpacity, d.StartOpacity)), ("startPosition", Or(r.StartPosition, d.StartPosition)), ("endOpacity", Or(r.EndOpacity, d.EndOpacity)),
                    ("endPosition", Or(r.EndPosition, d.EndPosition)), ("distance", Or(r.Distance, d.Distance)), ("direction", Or(r.Direction, d.Direction)), ("fadeDirection", Or(r.FadeDirection, d.FadeDirection)),
                    ("scaleX", Or(r.ScaleX, d.ScaleX)), ("scaleY", Or(r.ScaleY, d.ScaleY)), ("skewX", Or(r.SkewX, d.SkewX)), ("skewY", Or(r.SkewY, d.SkewY)),
                    ("alignment", r.Alignment == d.Alignment ? null : Camel(r.Alignment)), ("rotateWithShape", r.RotateWithShape == d.RotateWithShape ? null : r.RotateWithShape));
            }

            static object? Or(object value, object usual)
            {
                return value.Equals(usual) ? null : value switch
                {
                    Length length => Size(length),
                    Angle angle => Degrees(angle),
                    Ratio ratio => Part(ratio),
                    _ => null,
                };
            }
        }

        private static JsonObject? SceneOf(Scene3D? scene)
        {
            if (scene is null)
            {
                return null;
            }

            Camera3D camera = scene.Camera;
            LightRig3D light = scene.LightRig;
            return Obj(
                ("camera", Obj(
                    ("preset", PresetCameraTokens.GetToken(camera.Preset)), ("fieldOfView", camera.FieldOfView is { } field ? Degrees(field) : null), ("zoom", camera.Zoom is { } zoom && zoom != Ratio.One ? Part(zoom) : null),
                    ("rotation", TurnOf(camera.Rotation)))),
                ("lightRig", light.Rig == LightRigType.ThreePoint && light.Direction == LightRigDirection.Top && light.Rotation is null ? null : Obj(
                    ("rig", LightRigTypeTokens.GetToken(light.Rig)), ("direction", light.Direction == LightRigDirection.Top ? null : LightRigDirectionTokens.GetToken(light.Direction)), ("rotation", TurnOf(light.Rotation)))));

            static JsonObject? TurnOf(Rotation3D? rotation)
            {
                return rotation is not { } r ? null : Obj(("lat", Degrees(r.Latitude)), ("lon", Degrees(r.Longitude)), ("rev", r.Revolution == Angle.Zero ? null : Degrees(r.Revolution)));
            }
        }

        private static JsonObject? SolidOf(Shape3D? solid)
        {
            return solid is null ? null : Obj(
                ("z", solid.Z is { } z && z.Emu != 0 ? Size(z) : null), ("extrusionHeight", solid.ExtrusionHeight is { } height ? Size(height) : null),
                ("extrusionColor", solid.ExtrusionColor is null ? null : ColorOf(solid.ExtrusionColor)), ("contourWidth", solid.ContourWidth is { } width ? Size(width) : null),
                ("contourColor", solid.ContourColor is null ? null : ColorOf(solid.ContourColor)), ("material", solid.Material is { } material ? PresetMaterialTokens.GetToken(material) : null),
                ("bevelTop", BevelOf(solid.Top)), ("bevelBottom", BevelOf(solid.Bottom)));

            static JsonObject? BevelOf(Bevel3D? bevel)
            {
                return bevel is null ? null : Obj(
                    ("preset", bevel.Preset is { } preset ? BevelPresetTokens.GetToken(preset) : null), ("width", bevel.Width is { } width ? Size(width) : null), ("height", bevel.Height is { } height ? Size(height) : null));
            }
        }
    }
}
