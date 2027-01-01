// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Collections;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A fill in an operation (spec 10 section 12.3, <c>FillSpec</c>): <c>"none"</c>, <c>"inherit"</c>, <c>"group"</c>, <c>"background"</c>, a color (a solid fill), or an object with a <c>type</c> of <c>solid</c>,
/// <c>gradient</c>, <c>pattern</c> or <c>picture</c>.
/// </summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(FillSpecJsonConverter))]
public sealed record FillSpecJson(JsonElement Value);

internal sealed class FillSpecJsonConverter : JsonConverter<FillSpecJson>
{
    public override FillSpecJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new FillSpecJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, FillSpecJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>Where a fill is used, which decides the forms that are possible.</summary>
internal enum FillUse
{
    Shape,
    Line,
    Background,
    Overlay,

    // No group and no slide behind it, and no box that an image could cover.
    Text,

    // As text: the size of a part of a chart is not known.
    Chart,
}

/// <summary>A picture fill whose source was checked; the fill is made for each target, because <c>cover</c> and <c>contain</c> follow its box.</summary>
internal sealed record PictureRequest(
    ImageSourceSpecJson Source, string Mode, RelativeRect? Crop, FocalPoint? Focus, TileMode? Tile, Ratio? Transparency, bool? RotateWithShape)
{
    public PictureFill Build(ApplyContext context, Size2D? box)
    {
        PresentationImage image = ImageSourceResolver.Add(context, ImageSourceResolver.Take(Source));
        PictureFill fill = Mode switch
        {
            "tile" => new PictureFill(context.Presentation.Images.CreateBlip(image) with { UseLocalDpi = null }, Crop, Tile ?? TileMode.Default),
            "cover" when Fits(image, box) => PictureFill.Cover(image, box!.Value, Focus),
            "contain" when Fits(image, box) => PictureFill.Contain(image, box!.Value),
            _ => new PictureFill(context.Presentation.Images.CreateBlip(image) with { UseLocalDpi = null }, Crop, new StretchMode(RelativeRect.None)),
        };
        if (Transparency is { } transparency && transparency != Ratio.Zero)
        {
            fill = fill with { Blip = fill.Blip.WithEffect(new AlphaModulateFixedEffect(new Ratio(Ratio.UnitsPerWhole - transparency.Units))) };
        }

        return fill with { RotateWithShape = RotateWithShape };
    }

    private static bool Fits(PresentationImage image, Size2D? box)
    {
        return box is { Width.Emu: > 0, Height.Emu: > 0 } && image.NaturalSize is { Width.Emu: > 0, Height.Emu: > 0 };
    }
}

/// <summary>A parsed <see cref="FillSpecJson"/>.</summary>
internal sealed record FillRequest(Fill? Fill, bool Inherit = false, bool Background = false, PictureRequest? Picture = null)
{
    private static NameTable<PathShadeKind> PathKinds => LazyInitializer.EnsureInitialized(ref field, static () => new NameTable<PathShadeKind>(StringComparer.Ordinal)
    {
        ["radial"] = PathShadeKind.Circle,
        ["rectangle"] = PathShadeKind.Rectangle,
        ["path"] = PathShadeKind.Shape,
    });

    internal static NameTable<TileMirroring> Flips => LazyInitializer.EnsureInitialized(ref field, static () => new NameTable<TileMirroring>(StringComparer.Ordinal)
    {
        ["none"] = TileMirroring.None,
        ["x"] = TileMirroring.X,
        ["y"] = TileMirroring.Y,
        ["xy"] = TileMirroring.XY,
    });

    internal static NameTable<PresetPattern> Patterns => LazyInitializer.EnsureInitialized(ref field, CreatePatterns);

    internal static NameTable<RectAlignment> Alignments => LazyInitializer.EnsureInitialized(ref field, static () => new NameTable<RectAlignment>(StringComparer.Ordinal)
    {
        ["topLeft"] = RectAlignment.TopLeft,
        ["top"] = RectAlignment.Top,
        ["topRight"] = RectAlignment.TopRight,
        ["left"] = RectAlignment.Left,
        ["center"] = RectAlignment.Center,
        ["right"] = RectAlignment.Right,
        ["bottomLeft"] = RectAlignment.BottomLeft,
        ["bottom"] = RectAlignment.Bottom,
        ["bottomRight"] = RectAlignment.BottomRight,
    });

    /// <summary>Gets the fill of a target; a picture is added to the presentation here.</summary>
    public Fill? Resolve(ApplyContext context, Size2D? box)
    {
        return Picture is null ? Fill : Picture.Build(context, box);
    }

    /// <summary>Gets the request with its picture in the presentation, for a target without a box.</summary>
    public FillRequest Resolved(ApplyContext context)
    {
        return Picture is null ? this : new FillRequest(Picture.Build(context, null));
    }

    public static FillRequest? Parse(SpecReader reader, JsonElement value, string pointer, FillUse use)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            switch (value.GetString())
            {
                case "none":
                    return new FillRequest(PowerSharp.Formatting.Fill.None);
                case "inherit" when TakesPictures(use):
                    return new FillRequest(null, Inherit: true);
                case "group" when use == FillUse.Shape:
                    return new FillRequest(PowerSharp.Formatting.Fill.Group);
                case "background" when use == FillUse.Shape:
                    return new FillRequest(null, Background: true);
                case "inherit" or "group" or "background":
                    reader.Violation(pointer, "This fill cannot be used here.", ["a color", "a fill object", "none"], value.GetString(), "Give a color or a fill object.");
                    return null;
                default:
                    return reader.ColorOf(value, pointer) is { } named ? new FillRequest(PowerSharp.Formatting.Fill.Solid(named)) : null;
            }
        }

        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("type", out JsonElement type))
        {
            return reader.ColorOf(value, pointer) is { } color ? new FillRequest(PowerSharp.Formatting.Fill.Solid(color)) : null;
        }

        int errors = reader.Context.Errors.Count;
        FillRequest? request = (type.ValueKind == JsonValueKind.String ? type.GetString() : null) switch
        {
            "none" => Plain(reader, value, pointer, PowerSharp.Formatting.Fill.None),
            "group" when use == FillUse.Shape => Plain(reader, value, pointer, PowerSharp.Formatting.Fill.Group),
            "solid" => Solid(reader, value, pointer),
            "gradient" => Gradient(reader, value, pointer),
            "pattern" => Pattern(reader, value, pointer),
            "picture" when TakesPictures(use) => PictureOf(reader, value, pointer, use),
            _ => Unknown(reader, type, pointer, use),
        };
        return reader.Context.Errors.Count == errors ? request : null;
    }

    private static bool TakesPictures(FillUse use)
    {
        return use is not (FillUse.Line or FillUse.Overlay);
    }

    private static FillRequest? Unknown(SpecReader reader, JsonElement type, string pointer, FillUse use)
    {
        string[] types = TakesPictures(use) ? ["none", "solid", "gradient", "pattern", "picture"] : ["none", "solid", "gradient", "pattern"];
        reader.Violation(pointer + "/type", "The fill has no such type here.", types, type.GetRawText(), "Use a type that expected lists.");
        return null;
    }

    // The object form of the words "none" and "group", as a view shows them.
    private static FillRequest Plain(SpecReader reader, JsonElement value, string pointer, Fill fill)
    {
        _ = reader.Object(value, pointer, "type");
        return new FillRequest(fill);
    }

    private static FillRequest? Solid(SpecReader reader, JsonElement value, string pointer)
    {
        _ = reader.Object(value, pointer, "type", "color");
        if (!value.TryGetProperty("color", out _))
        {
            reader.Violation(pointer + "/color", "A solid fill needs a color.", ["a color"], null, "Add color, for example \"accent1\".");
            return null;
        }

        return reader.Color(value, "color", pointer) is { } color ? new FillRequest(PowerSharp.Formatting.Fill.Solid(color)) : null;
    }

    /// <summary>
    /// Reads the paint of a line as a view shows it: <c>type</c> beside <c>color</c>, <c>gradient</c> or <c>pattern</c>. Errors are reported.
    /// </summary>
    /// <returns><see langword="true"/> when the line has one of these members other than <c>color</c>.</returns>
    internal static bool TryParsePaintOfView(SpecReader reader, JsonElement line, string pointer, ColorSpec? color, out Fill? fill)
    {
        fill = null;
        string? type = reader.Text(line, "type", pointer);
        string? given = line.TryGetProperty("gradient", out _) ? "gradient" : line.TryGetProperty("pattern", out _) ? "pattern" : null;
        if (type is null && given is null)
        {
            return false;
        }

        if (color is null && line.TryGetProperty("color", out _))
        {
            // What is wrong with the color is reported already.
            return true;
        }

        string? expected = color is not null ? "solid" : given;
        if ((type ?? given) is var kind && (kind is not ("none" or "solid" or "gradient" or "pattern") || (kind == "none" ? null : kind) != expected || (color is not null && given is not null)))
        {
            reader.Violation(
                pointer + "/type", "The type of the line does not go with its other members.", ["solid with color", "gradient with gradient", "pattern with pattern", "none"], type,
                "Give the line as the view shows it, or only color or fill.");
            return true;
        }

        fill = kind switch
        {
            "solid" => PowerSharp.Formatting.Fill.Solid(color!),
            "gradient" => Gradient(reader, line.GetProperty("gradient"), pointer + "/gradient")?.Fill,
            "pattern" => Pattern(reader, line.GetProperty("pattern"), pointer + "/pattern")?.Fill,
            _ => PowerSharp.Formatting.Fill.None,
        };
        return true;
    }

    // A view holds the parameters of a fill under the name of its type: { type: gradient, gradient: { kind, angle, stops } }.
    private static bool TryEnter(SpecReader reader, ref JsonElement value, ref string pointer, string name)
    {
        if (!value.TryGetProperty(name, out JsonElement inner))
        {
            return true;
        }

        _ = reader.Object(value, pointer, "type", name);
        value = inner;
        pointer += "/" + name;
        if (inner.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        reader.Violation(pointer, "The value is not an object.", ["an object with the parameters of the fill"], inner.ValueKind.ToString(), "Give an object.");
        return false;
    }

    private static FillRequest? Gradient(SpecReader reader, JsonElement value, string pointer)
    {
        if (!TryEnter(reader, ref value, ref pointer, "gradient"))
        {
            return null;
        }

        _ = reader.Object(value, pointer, "type", "kind", "angle", "scaled", "stops", "focus", "rotateWithShape", "tileRect", "flip");
        const string Hint = "Give 2 to 1024 stops, each {\"position\": 0 to 1, \"color\": ...}.";
        var stops = new List<GradientStop>();
        if (!value.TryGetProperty("stops", out JsonElement list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 2 or > 1024)
        {
            reader.Error("PSA1002", pointer + "/stops", "The number of stops is wrong.", ["2 to 1024 stops"], null, Hint);
        }
        else
        {
            int index = 0;
            foreach (JsonElement stop in list.EnumerateArray())
            {
                string at = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{pointer}/stops/{index++}");
                if (!reader.Object(stop, at, "position", "color"))
                {
                    continue;
                }

                if (!stop.TryGetProperty("position", out _) || !stop.TryGetProperty("color", out _))
                {
                    reader.Error("PSA1002", at, "A stop needs position and color.", ["position", "color"], null, Hint);
                    continue;
                }

                Ratio? position = reader.Fraction(stop, "position", at, 0, 1, "PSA1002");
                ColorSpec? color = reader.Color(stop, "color", at);
                if (position is { } place && color is not null)
                {
                    stops.Add(new GradientStop(place, color));
                }
            }
        }

        string kind = reader.Text(value, "kind", pointer) ?? "linear";
        TileMirroring flip = reader.Token(value, "flip", pointer, Flips, PsaCodes.SchemaViolation) ?? TileMirroring.None;
        RelativeRect? tile = Rect(reader, value, "tileRect", pointer, "PSA1002");
        GradientShading shading;
        if (kind == "linear")
        {
            if (value.TryGetProperty("focus", out _))
            {
                reader.Violation(pointer + "/focus", "A linear gradient has no focus.", ["kind radial, rectangle or path"], null, "Leave focus out, or set kind.");
            }

            shading = new LinearShading(reader.Degrees(value, "angle", pointer) ?? Angle.Zero, reader.Flag(value, "scaled", pointer));
        }
        else
        {
            if (value.TryGetProperty("angle", out _) || value.TryGetProperty("scaled", out _))
            {
                reader.Violation(pointer + "/angle", "angle and scaled go with kind linear.", ["kind linear"], null, "Leave angle out, or set kind to linear.");
            }

            PathShadeKind path = reader.TokenOf(kind, pointer + "/kind", PathKinds, PsaCodes.SchemaViolation) ?? PathShadeKind.Circle;
            (RelativeRect Focus, RelativeRect Tile) preset = GradientFocus.Center;
            RelativeRect? focus = null;
            if (value.TryGetProperty("focus", out JsonElement given))
            {
                if (given.ValueKind == JsonValueKind.String)
                {
                    preset = given.GetString() switch
                    {
                        "center" => GradientFocus.Center,
                        "topLeft" => GradientFocus.FromCorner(RectCorner.TopLeft),
                        "topRight" => GradientFocus.FromCorner(RectCorner.TopRight),
                        "bottomLeft" => GradientFocus.FromCorner(RectCorner.BottomLeft),
                        "bottomRight" => GradientFocus.FromCorner(RectCorner.BottomRight),
                        _ => FocusError(reader, pointer, given),
                    };
                }
                else
                {
                    focus = Rect(reader, value, "focus", pointer, "PSA1002");
                }
            }

            shading = new PathShading(path, focus ?? preset.Focus);
            tile ??= focus is null ? preset.Tile : null;
        }

        bool? rotate = reader.Flag(value, "rotateWithShape", pointer);
        return stops.Count < 2 ? null : new FillRequest(new GradientFill(stops, shading, tile, flip, rotate));
    }

    private static (RelativeRect Focus, RelativeRect Tile) FocusError(SpecReader reader, string pointer, JsonElement given)
    {
        reader.Violation(pointer + "/focus", "The focus is not known.", ["center", "topLeft", "topRight", "bottomLeft", "bottomRight", "{l, t, r, b}"], given.GetString(), "Use a focus that expected lists.");
        return GradientFocus.Center;
    }

    private static RelativeRect? Rect(SpecReader reader, JsonElement owner, string name, string pointer, string code)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        string at = pointer + "/" + name;
        if (!reader.Object(value, at, "l", "t", "r", "b"))
        {
            return null;
        }

        return new RelativeRect(
            reader.Fraction(value, "l", at, -10, 10, code) ?? Ratio.Zero,
            reader.Fraction(value, "t", at, -10, 10, code) ?? Ratio.Zero,
            reader.Fraction(value, "r", at, -10, 10, code) ?? Ratio.Zero,
            reader.Fraction(value, "b", at, -10, 10, code) ?? Ratio.Zero);
    }

    private static FillRequest? Pattern(SpecReader reader, JsonElement value, string pointer)
    {
        if (!TryEnter(reader, ref value, ref pointer, "pattern"))
        {
            return null;
        }

        _ = reader.Object(value, pointer, "type", "preset", "foreground", "background");
        if (!value.TryGetProperty("preset", out _))
        {
            reader.Error("PSA1003", pointer + "/preset", "A pattern fill needs a preset.", ["pct20", "cross", "dkDnDiag"], null, "Add preset, for example \"pct20\".");
            return null;
        }

        PresetPattern? preset = reader.Token(value, "preset", pointer, Patterns, "PSA1003");
        ColorSpec foreground = reader.Color(value, "foreground", pointer) ?? ColorSpec.FromScheme(ThemeColorName.Text1);
        ColorSpec background = reader.Color(value, "background", pointer) ?? ColorSpec.FromScheme(ThemeColorName.Background1);
        return preset is { } pattern ? new FillRequest(PowerSharp.Formatting.Fill.Pattern(pattern, foreground, background)) : null;
    }

    private static FillRequest? PictureOf(SpecReader reader, JsonElement value, string pointer, FillUse use)
    {
        if (!TryEnter(reader, ref value, ref pointer, "picture"))
        {
            return null;
        }

        _ = reader.Object(value, pointer, "type", "image", "mode", "crop", "focus", "tile", "transparency", "rotateWithShape");
        string? image = reader.Text(value, "image", pointer);
        string mode = reader.Text(value, "mode", pointer) ?? "stretch";
        if (mode is not ("stretch" or "tile" or "cover" or "contain"))
        {
            reader.Violation(pointer + "/mode", "The mode is not known.", ["stretch", "tile", "cover", "contain"], mode, "Use a mode that expected lists.");
        }

        if (use is FillUse.Text or FillUse.Chart && mode is "cover" or "contain")
        {
            reader.Violation(
                pointer + "/mode", use == FillUse.Text ? "Text has no box that an image could cover." : "The size of a part of a chart is not known, so an image cannot cover it or be contained in it.", ["stretch", "tile"], mode, "Set mode to stretch or tile, and use crop for a part of the image.");
        }

        RelativeRect? crop = Rect(reader, value, "crop", pointer, "PSA1007");
        if (crop is not null && mode is "cover" or "contain")
        {
            reader.Violation(pointer + "/crop", "cover and contain compute the crop.", ["mode stretch or tile"], mode, "Leave crop out, or set mode to stretch.");
        }

        FocalPoint? focus = null;
        if (value.TryGetProperty("focus", out JsonElement point) && reader.Object(point, pointer + "/focus", "x", "y"))
        {
            focus = new FocalPoint(
                reader.Number(point, "x", pointer + "/focus", 0, 1, "PSA1007") ?? 0.5,
                reader.Number(point, "y", pointer + "/focus", 0, 1, "PSA1007") ?? 0.5);
        }

        TileMode? tile = null;
        if (value.TryGetProperty("tile", out JsonElement tiles))
        {
            string at = pointer + "/tile";
            if (mode != "tile")
            {
                reader.Violation(at, "tile goes with mode tile.", ["mode tile"], mode, "Set mode to tile, or leave tile out.");
            }
            else if (reader.Object(tiles, at, "offsetX", "offsetY", "scaleX", "scaleY", "flip", "alignment"))
            {
                const long Far = 27_273_042_316_900;
                tile = new TileMode(
                    reader.Length(tiles, "offsetX", at, -Far, Far, "PSA1007") ?? Length.Zero,
                    reader.Length(tiles, "offsetY", at, -Far, Far, "PSA1007") ?? Length.Zero,
                    reader.Fraction(tiles, "scaleX", at, -100, 100, "PSA1007") ?? Ratio.One,
                    reader.Fraction(tiles, "scaleY", at, -100, 100, "PSA1007") ?? Ratio.One,
                    reader.Token(tiles, "flip", at, Flips, PsaCodes.SchemaViolation) ?? TileMirroring.None,
                    reader.Token(tiles, "alignment", at, Alignments, PsaCodes.SchemaViolation) ?? RectAlignment.TopLeft);
            }
        }

        Ratio? transparency = reader.Fraction(value, "transparency", pointer, 0, 1, "PSA1007");
        bool? rotate = reader.Flag(value, "rotateWithShape", pointer);
        const string Formats = "Give image: and the digits of an image of the deck, a data:image/...;base64 URI, or a path the caller resolves; PNG, JPEG, GIF, BMP and TIFF are read.";
        if (image is null)
        {
            reader.Error("PSA1004", pointer + "/image", "A picture fill needs an image.", ["image"], null, Formats);
            return null;
        }

        ImageSourceSpecJson source = image.StartsWith("image:", StringComparison.Ordinal) ? new ImageSourceSpecJson { Image = image }
            : image.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? new ImageSourceSpecJson { DataUri = image }
            : new ImageSourceSpecJson { Path = image };

        // The resolver of the picture operations reports its own codes; here any of them is PSA1004.
        var probe = new ValidationContext(reader.Context.Presentation, reader.Context.OperationIndex) { Resources = reader.Context.Resources };
        ImageSource? found = ImageSourceResolver.Resolve(probe, source, pointer + "/image");
        if (found is null || found.Svg is not null)
        {
            string why = found is null ? string.Join(" ", probe.Errors.Select(static error => error.Message)) : "An SVG image cannot be used as a fill here.";
            reader.Error("PSA1004", pointer + "/image", why, ["a raster image"], image.Length > 80 ? image[..80] : image, Formats);
            return null;
        }

        return new FillRequest(null, Picture: new PictureRequest(source, mode, crop, focus, tile, transparency, rotate));
    }

    private static NameTable<PresetPattern> CreatePatterns()
    {
        var patterns = new NameTable<PresetPattern>(StringComparer.Ordinal);
        for (int i = 0; i < PresetPatternTokens.Count; i++)
        {
            patterns.Add(PresetPatternTokens.GetToken((PresetPattern)i), (PresetPattern)i);
        }

        return patterns;
    }
}
