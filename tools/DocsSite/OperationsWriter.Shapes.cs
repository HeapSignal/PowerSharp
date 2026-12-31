// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.DocsSite;

// Shapes: what makes them, and then what they look like.
internal static partial class OperationsWriter
{
    // Shapes with the same look share an operation when no more than this many others stand between them, so that it can be read near them.
    private const int Near = 6;

    // A block of so many operations has an empty line before it.
    private const int LongBlock = 5;

    [GeneratedRegex(@"^[\p{L}\d :.\-]+ \d+$")]
    private static partial Regex UsualName();

    // What the format operation "Op" gives to the target. "Rank" is its place behind the shape. What comes "Late" changes a part of what the ones before it set.
    private sealed record Format(int Rank, string Op, string Target, JsonObject Members, bool CanShare = true, bool IsLate = false);

    // A format and the number of its shape.
    private sealed record Placed(int Index, Format Format);

    // The operations of a shape that are its own, and those that it may share.
    private sealed class Entry
    {
        public List<JsonObject> Own { get; } = [];

        public List<Format> Formats { get; } = [];
    }

    private sealed partial class Batch
    {
        private readonly Dictionary<Shape, Shape> _twins = [];
        private readonly Dictionary<Shape, string> _aliases = [];
        private readonly List<Entry> _entries = [];
        private readonly List<JsonObject> _later = [];

        private void AddShapes(SlideBase slide, SlideBase twin, string name)
        {
            _entries.Clear();
            var late = new List<(Shape Shape, int Index)>();
            int index = 0;
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                Place(shape, slide, twin, name, index++, late);
                foreach ((Shape Shape, int Index) connector in late.Where(l => IsReady(l.Shape, slide)).ToArray())
                {
                    _ = late.Remove(connector);
                    PlaceShape(connector.Shape, slide, twin, name, connector.Index);
                }
            }

            foreach ((Shape shape, int place) in late)
            {
                PlaceShape(shape, slide, twin, name, place);
            }

            WriteEntries();
            AddOrder(slide, twin);
        }

        // What is painted on a master or a layout besides its placeholders. A page has no alias, so its name is its ref.
        private void AddPainting(SlideBase page, SlideBase twin, string target, bool withPlaceholders = true)
        {
            _entries.Clear();
            foreach (Shape shape in page.Shapes.Shapes.Where(s => withPlaceholders || s.Placeholder is null))
            {
                if (shape.Placeholder is not { } marker)
                {
                    PlaceShape(shape, page, twin, target, null);
                }
                else if (twin.Shapes.Shapes.FirstOrDefault(s => s.Placeholder is { } own && own.Type == marker.Type && own.EffectiveIndex == marker.EffectiveIndex) is { } own)
                {
                    _twins[shape] = own;
                    _aliases[shape] = Say($"{target}/shape:{own.Id}");
                }
            }

            WriteEntries();
            if (withPlaceholders)
            {
                AddOrder(page, twin);
            }
        }

        private static string RefOf(string name)
        {
            return name.StartsWith("master:", StringComparison.Ordinal) || name.StartsWith("layout:", StringComparison.Ordinal) ? name : "$" + name;
        }

        // Placeholders lie behind the other shapes, because the slide comes with them.
        private void AddOrder(SlideBase slide, SlideBase twin)
        {
            Shape[] order = [.. slide.Shapes.Shapes];
            for (int end = order.Length - 1; end >= 0; end--)
            {
                if (order[end].Placeholder is null || !_twins.TryGetValue(order[end], out Shape? own) || twin.Shapes.Shapes.ToList().IndexOf(own) == end)
                {
                    continue;
                }

                int start = end;
                while (start > 0 && order[start - 1].Placeholder is not null && _twins.ContainsKey(order[start - 1]))
                {
                    start--;
                }

                Add(Obj(("op", "setZOrder"), ("targets", order[start..(end + 1)].Select(s => (JsonNode?)RefOf(_aliases[s]))), ("action", "moveTo"), ("index", start)));
                end = start;
            }
        }

        private void Place(Shape shape, SlideBase slide, SlideBase twin, string name, int index, List<(Shape, int)> late)
        {
            if (shape is ShapeGroup group)
            {
                PlaceGroup(group, slide, twin, name);
            }
            else if (!IsReady(shape, slide))
            {
                late.Add((shape, index));
            }
            else
            {
                PlaceShape(shape, slide, twin, name, null);
            }
        }

        // A connector waits for the shapes at its ends.
        private bool IsReady(Shape shape, SlideBase slide)
        {
            return shape is not Connector connector || ((IEnumerable<ConnectionEnd?>)[connector.Start, connector.End]).All(end => end is not { } own || slide.Shapes.Descendants().FirstOrDefault(s => s.Id == own.ShapeId) is not { } other || _aliases.ContainsKey(other));
        }

        private void PlaceShape(Shape shape, SlideBase slide, SlideBase twin, string name, int? zIndex)
        {
            _place = $"{name}, {shape.Name}";
            if (shape.Placeholder is { } marker && twin.Shapes.Descendants().FirstOrDefault(s => s.Placeholder is { } own && own.Type == marker.Type && own.EffectiveIndex == marker.EffectiveIndex && s.GetType() == shape.GetType()) is { } placed)
            {
                AddPlaceholder(shape, placed, name);
                return;
            }

            JsonObject? op = shape switch
            {
                VectorShape auto => MakerOf(auto),
                Connector connector => MakerOf(connector, slide),
                MediaShape media => MakerOf(media),
                PictureShape picture => MakerOf(picture),
                ChartShape chart => MakerOf(chart),
                DiagramShape graphic => MakerOf(graphic),
                Table table => MakerOf(table),
                InkShape ink => MakerOf(ink),
                _ => null,
            };
            if (op is null)
            {
                Miss($"no operation makes a shape of the kind {shape.Kind}");
                return;
            }

            if (shape.Placeholder is not null && twin.Shapes.Shapes.FirstOrDefault(s => s.Placeholder is { } own && own.EffectiveIndex == shape.Placeholder.Value.EffectiveIndex) is { } empty)
            {
                // A table or a chart that filled a placeholder: the operations put it beside the empty one.
                Add(Obj(("op", "deleteElement"), ("targets", new JsonArray(Say($"${name}/shape:{empty.Id}")))));
            }

            string alias = Named(NameOf(shape), isCounted: !HasOwnName(shape));
            op["as"] = alias;
            foreach (string parent in (string[])["parent", "slide", "target"])
            {
                if (op.ContainsKey(parent))
                {
                    op[parent] = RefOf(name);
                }
            }

            if (zIndex is { } place)
            {
                op["zIndex"] = place;
            }

            if (Run(op) is not { } made || FindMade(made, twin) is not { } own)
            {
                return;
            }

            var entry = new Entry();
            entry.Own.Add(op);
            _twins[shape] = own;
            _aliases[shape] = alias;
            AddLook(shape, own, alias, entry);
            _entries.Add(entry);
        }

        private static Shape? FindMade(OperationResult made, SlideBase twin)
        {
            string id = made.Created[0].ToString().Split(':')[^1];
            return twin.Shapes.Descendants().FirstOrDefault(s => Say($"{s.Id}") == id);
        }

        // A placeholder is there as soon as its slide is, so it has a ref and no name.
        private void AddPlaceholder(Shape shape, Shape own, string slide)
        {
            var entry = new Entry();
            _twins[shape] = own;
            _aliases[shape] = Say($"{slide}/shape:{own.Id}");
            AddLook(shape, own, _aliases[shape], entry);
            _entries.Add(entry);
        }

        // What the shape has besides what the operation that makes it gives it.
        private void AddLook(Shape shape, Shape own, string alias, Entry entry)
        {
            string target = RefOf(alias);
            AddFrame(shape, own, target, entry);
            if (shape.IsHidden && !own.IsHidden)
            {
                entry.Formats.Add(new Format(0, "setHidden", target, Obj(("hidden", true))));
            }

            if (shape.ClickAction is { } click)
            {
                AddLink(click, "click", target, entry);
            }

            if (shape.HoverAction is { } hover)
            {
                AddLink(hover, "hover", target, entry);
            }

            if (GeometryOf(shape) is { } geometry && !geometry.Equals(GeometryOf(own)))
            {
                AddGeometry(shape, geometry, target, entry);
            }

            if (FormatOf(shape) is { } format && FormatOf(own) is { } before)
            {
                AddFormat(format, before, target, entry);
            }

            if (ReferencesOf(StyleOf(shape)) is var style && !JsonNode.DeepEquals(style, ReferencesOf(StyleOf(own))))
            {
                entry.Formats.Add(new Format(0, "setShapeStyle", target, style.DeepClone().AsObject(), CanShare: false));
            }

            if (shape is VectorShape { TextBody: { } text })
            {
                AddText(text, ((VectorShape)own).EnsureTextBody(), target + "/text", target, entry);
            }

            switch (shape)
            {
                case PictureShape and not MediaShape when shape is PictureShape picture && CropOf(picture) is var crop && !JsonNode.DeepEquals(crop, CropOf((PictureShape)own)):
                    entry.Own.Add(Obj(("op", "cropImage"), ("target", target), ("crop", crop.DeepClone())));
                    break;
                case ChartShape chart:
                    if (!HasUsualName(chart) && chart.Name != own.Name)
                    {
                        entry.Own.Add(Obj(("op", "setShapeName"), ("target", target), ("name", chart.Name)));
                    }

                    AddChartLook(chart.Chart, ((ChartShape)own).Chart, target, entry);
                    break;
                case DiagramShape graphic:
                    AddSmartArtLook(graphic, (DiagramShape)own, target, entry);
                    break;
                case Table table:
                    AddTableLook(table, (Table)own, target, entry);
                    break;
                default:
                    break;
            }
        }

        private void AddFormat(ShapeFormat format, ShapeFormat before, string target, Entry entry)
        {
            if (format.Fill is { } fill && !fill.Equals(before.Fill))
            {
                AddShared(entry, 1, "setFill", target, "fill", FillOf(fill));
            }

            if (format.Line is { } line && !line.Equals(before.Line))
            {
                AddShared(entry, 2, "setLine", target, "line", LineOf(line, before.GetEffective().Line));
            }

            if (format.Effects is { } effects && !effects.Equals(before.Effects) && !(effects is EffectList { IsEmpty: true } && before.GetEffective().Effects.Value is EffectList { IsEmpty: true }))
            {
                AddShared(entry, 3, "setEffects", target, "effects", EffectsOf(effects));
            }

            JsonObject solid = Obj(("scene", Equals(format.Scene3D, before.Scene3D) ? null : SceneOf(format.Scene3D)), ("shape", Equals(format.Shape3D, before.Shape3D) ? null : SolidOf(format.Shape3D)));
            if (solid.Count > 0)
            {
                entry.Formats.Add(new Format(4, "set3D", target, solid));
            }
        }

        private static void AddShared(Entry entry, int rank, string op, string target, string member, JsonNode? value)
        {
            if (value is not null)
            {
                entry.Formats.Add(new Format(rank, op, target, Obj((member, value))));
            }
        }

        // Where the shape is, when the operation that made it could not say it.
        private static void AddFrame(Shape shape, Shape own, string target, Entry entry)
        {
            ShapePlacement frame = shape.GetEffectiveFrame().Value;
            ShapePlacement before = own.GetEffectiveFrame().Value;
            bool isNear = Close(frame.X, before.X) && Close(frame.Y, before.Y) && Close(frame.Width, before.Width) && Close(frame.Height, before.Height);
            // A table is as high as its rows.
            if (!isNear && shape is not Table)
            {
                entry.Own.Add(Obj(("op", "setBounds"), ("target", target), ("x", Size(frame.X)), ("y", Size(frame.Y)), ("width", Size(frame.Width)), ("height", Size(frame.Height))));
            }

            if (frame.Rotation != before.Rotation)
            {
                entry.Own.Add(Obj(("op", "setRotation"), ("target", target), ("degrees", Degrees(frame.Rotation))));
            }

            if (frame.FlipHorizontal != before.FlipHorizontal || frame.FlipVertical != before.FlipVertical)
            {
                entry.Own.Add(Obj(("op", "setFlip"), ("target", target), ("horizontal", frame.FlipHorizontal), ("vertical", frame.FlipVertical)));
            }

            static bool Close(Length a, Length b)
            {
                return Math.Abs(a.Emu - b.Emu) <= 60;
            }
        }

        private void AddLink(Hyperlink link, string trigger, string target, Entry entry)
        {
            if (LinkOf(link, isText: false) is { } value)
            {
                (IsLater(value) ? _later : entry.Own).Add(Obj(("op", "setHyperlink"), ("target", target), ("event", trigger), ("link", value)));
            }
        }

        // A link to a slide that the batch has not made yet waits until the end.
        private bool IsLater(JsonObject link)
        {
            return (string?)link["slide"] is { } slide && !_refs.ContainsKey(slide[1..]);
        }

        private JsonObject? LinkOf(Hyperlink link, bool isText)
        {
            string? slide = link.TargetSlide is { } to && _slides.TryGetValue(to.Id, out string? name) ? "$" + name : null;
            string? action = link.ActionType switch
            {
                LinkAction.NextSlide => "nextSlide",
                LinkAction.PreviousSlide => "previousSlide",
                LinkAction.FirstSlide => "firstSlide",
                LinkAction.LastSlide => "lastSlide",
                LinkAction.LastViewedSlide => "lastViewed",
                LinkAction.EndShow => "endShow",
                LinkAction.NoAction when !isText => "none",
                _ => null,
            };
            if (link.Url is null && slide is null && action is null)
            {
                Miss($"a link of the kind {link.ActionType}");
                return null;
            }

            return Obj(("url", link.Url), ("slide", link.Url is null ? slide : null), ("action", link.Url is null && slide is null ? action : null), ("tooltip", link.Tooltip));
        }

        private static ShapeGeometry? GeometryOf(Shape shape)
        {
            return shape switch { VectorShape auto => auto.Geometry, Connector connector => connector.Geometry, PictureShape picture => picture.Geometry, _ => null };
        }

        private static ShapeFormat? FormatOf(Shape shape)
        {
            return shape switch { VectorShape auto => auto.Format, Connector connector => connector.Format, PictureShape picture => picture.Format, _ => null };
        }

        // The parts of a style, or null for each when there is none.
        private static JsonObject ReferencesOf(Themes.ShapeStyleReference? style)
        {
            return new JsonObject
            {
                ["line"] = PartOf(style?.Line),
                ["fill"] = PartOf(style?.Fill),
                ["effect"] = PartOf(style?.Effect),
                ["font"] = style is null ? null : Obj(("collection", Camel(style.Font.Collection)), ("color", style.Font.Color is { } color ? ColorOf(color) : null)),
            };

            static JsonObject? PartOf(Themes.StyleMatrixReference? part)
            {
                return part is not { } own ? null : Obj(("index", own.Index), ("color", own.Color is { } color ? ColorOf(color) : null));
            }
        }

        private static Themes.ShapeStyleReference? StyleOf(Shape shape)
        {
            return shape switch { VectorShape auto => auto.Style, Connector connector => connector.Style, PictureShape picture => picture.Style, _ => null };
        }

        private static bool HasUsualName(Shape shape)
        {
            return shape.Name.Length == 0 || UsualName().IsMatch(shape.Name);
        }

        private static bool HasOwnName(Shape shape)
        {
            return !HasUsualName(shape) || (shape is VectorShape { TextBody: { } text } && WordsOf(text) is not null);
        }

        // Short, and it tells which shape it is: the name that it was given, or its first words, or its form.
        private static string NameOf(Shape shape)
        {
            return !HasUsualName(shape) ? shape.Name : shape switch
            {
                VectorShape { TextBody: { } text } when WordsOf(text) is { } words => words,
                VectorShape { IsTextBox: true } => "text",
                VectorShape { Geometry: PresetGeometry preset } => PresetShapeTokens.ToToken(preset.Preset),
                VectorShape => "path",
                Connector { Start: not null } => "connector",
                Connector => "line",
                PictureShape => "picture",
                ChartShape => "chart",
                Table => "table",
                DiagramShape => "diagram",
                InkShape => "ink",
                ShapeGroup => "group",
                _ => shape.Kind.ToString(),
            };
        }

        private static string? WordsOf(RichText.TextBody text)
        {
            const int Longest = 16;
            string name = "";
            foreach (string word in NotInName().Split(text.GetPlainText()).Where(static w => w.Length > 0).Take(3))
            {
                if (name.Length > 0 && name.Length + word.Length >= Longest)
                {
                    break;
                }

                name += (name.Length == 0 ? "" : " ") + word;
            }

            return name.Length < 2 || !char.IsAsciiLetter(name[0]) || name.Length > 24 ? null : name.ToLowerInvariant();
        }

        // The members that every shape has.
        private JsonObject Common(Shape shape, params ReadOnlySpan<(string, object?)> special)
        {
            ShapePlacement frame = shape.GetEffectiveFrame().Value;
            JsonObject result = Obj(special);
            result["bounds"] = BoundsOf(frame.Bounds);
            Append(
                result, ("rotation", frame.Rotation == Angle.Zero ? null : Degrees(frame.Rotation)), ("flipH", frame.FlipHorizontal ? true : null), ("flipV", frame.FlipVertical ? true : null),
                ("name", UsualName().IsMatch(shape.Name) || shape.Name.Length == 0 ? null : shape.Name), ("altText", shape.AltText is { Length: > 0 } text ? text : null), ("altTitle", shape.AltTextTitle), ("decorative", shape.IsDecorative ? true : null));
            return result;
        }

        private static void Append(JsonObject op, params ReadOnlySpan<(string, object?)> members)
        {
            foreach ((string name, JsonNode? value) in Obj(members).ToArray())
            {
                op[name] = value!.DeepClone();
            }
        }

        private JsonObject BoundsOf(Rect2D box)
        {
            return Obj(("x", Size(box.X)), ("y", Size(box.Y)), ("width", Size(box.Width, deck.DeckSize.Width)), ("height", Size(box.Height, deck.DeckSize.Height)));
        }

        private JsonObject MakerOf(VectorShape shape)
        {
            var preset = shape.Geometry as PresetGeometry;
            string? token = preset is null || preset.Preset == PresetShape.Rectangle ? null : PresetShapeTokens.ToToken(preset.Preset);
            JsonObject op = Common(shape, ("op", "addShape"), ("parent", ""), ("kind", shape.IsTextBox ? "textBox" : "vectorShape"), ("preset", token), ("as", ""));
            Append(op, ("adjustments", AdjustmentsOf(preset)), ("text", shape.TextBody is { } text ? PlainOf(text) : null));
            return op;
        }

        private static JsonObject? AdjustmentsOf(PresetGeometry? geometry)
        {
            if (geometry is null)
            {
                return null;
            }

            var usual = PresetGeometry.Create(geometry.Preset);
            var changed = new JsonObject();
            foreach (GeometryGuide guide in geometry.Adjustments)
            {
                long value = geometry.GetAdjustment(guide.Name);
                if (value != usual.GetAdjustment(guide.Name))
                {
                    changed[guide.Name] = value;
                }
            }

            return changed.Count == 0 ? null : changed;
        }

        private void AddGeometry(Shape shape, ShapeGeometry geometry, string target, Entry entry)
        {
            if (geometry is PresetGeometry preset)
            {
                // The twin has it already, or the shape is a picture or a connector, which are made without one.
                entry.Own.Add(Obj(("op", "setGeometry"), ("target", target), ("preset", PresetShapeTokens.ToToken(preset.Preset)), ("adjustments", AdjustmentsOf(preset))));
                return;
            }

            var custom = (CustomGeometry)geometry;
            ShapePlacement frame = shape.GetEffectiveFrame().Value;
            if (IsRectangle(custom, frame))
            {
                // A new shape is one already.
                return;
            }

            bool isOne = custom.Paths.All(static p => p.Fill == PathFillMode.Normal && p.Stroke) || custom.Paths.Count == 1 && custom.Paths[0].Fill == PathFillMode.Normal && custom.Paths[0].Stroke;
            JsonObject op;
            if (isOne)
            {
                string path = PathWriter.Shorten(custom.ToSvgPathData(frame.Width, frame.Height, new SvgPathExportOptions { Unit = LengthUnit.Pixel, Decimals = 6 }));
                op = Obj(("op", "setCustomGeometry"), ("target", target), ("viewBox", (double[])[0, 0, Math.Round(frame.Width.ToPixels(), 3), Math.Round(frame.Height.ToPixels(), 3)]), ("svgPath", path));
            }
            else
            {
                op = Obj(("op", "setCustomGeometry"), ("target", target), ("paths", custom.Paths.Select(static p => (JsonNode?)Obj(
                    ("width", p.Width == 0 ? null : p.Width), ("height", p.Height == 0 ? null : p.Height), ("fill", p.Fill == PathFillMode.Normal ? null : p.Fill == PathFillMode.None ? "none" : Camel(p.Fill)),
                    ("stroke", p.Stroke ? null : false), ("commands", p.Commands.Select(CommandOf))))));
            }

            if (custom.TextRect is { } rect && shape is VectorShape { TextBody: { } text } && text.GetPlainText().Length > 0 && IsOwnTextRect(rect, custom))
            {
                Miss("the text rectangle of the custom geometry");
            }

            entry.Formats.Add(new Format(0, "setCustomGeometry", target, WithoutFirst(op, 2), CanShare: false));

            static bool IsRectangle(CustomGeometry geometry, ShapePlacement frame)
            {
                return geometry.Paths is [{ Fill: PathFillMode.Normal, Stroke: true }]
                    && PathWriter.Shorten(geometry.ToSvgPathData(frame.Width, frame.Height, new SvgPathExportOptions { Unit = LengthUnit.Pixel, Decimals = 6 })) == Say($"M0 0 H{frame.Width.ToPixels():0.##} V{frame.Height.ToPixels():0.##} H0 Z");
            }

            static bool IsOwnTextRect(GeometryTextRect rect, CustomGeometry geometry)
            {
                return rect is not { Left: { IsLiteral: true, Literal: 0 }, Top: { IsLiteral: true, Literal: 0 } } && geometry.Paths.Count > 0 && !(rect.Left.GuideName == "l" && rect.Top.GuideName == "t");
            }

            static JsonNode? CommandOf(PathCommand command)
            {
                return command switch
                {
                    MoveToCommand c => new JsonArray("M", c.Point.X.Literal, c.Point.Y.Literal),
                    LineToCommand c => new JsonArray("L", c.Point.X.Literal, c.Point.Y.Literal),
                    ArcToCommand c => new JsonArray("A", c.WidthRadius.Literal, c.HeightRadius.Literal, c.StartAngle.Literal / 60000.0, c.SwingAngle.Literal / 60000.0),
                    QuadraticBezierToCommand c => new JsonArray("Q", c.Control.X.Literal, c.Control.Y.Literal, c.End.X.Literal, c.End.Y.Literal),
                    CubicBezierToCommand c => new JsonArray("C", c.Control1.X.Literal, c.Control1.Y.Literal, c.Control2.X.Literal, c.Control2.Y.Literal, c.End.X.Literal, c.End.Y.Literal),
                    _ => new JsonArray("Z"),
                };
            }
        }

        private static JsonObject WithoutFirst(JsonObject op, int count)
        {
            foreach (string name in op.Select(static m => m.Key).Take(count).ToArray())
            {
                _ = op.Remove(name);
            }

            return op;
        }

        private JsonObject MakerOf(Connector line, SlideBase slide)
        {
            ShapePlacement frame = line.GetEffectiveFrame().Value;
            JsonObject from = PointOf(frame.FlipHorizontal ? frame.X + frame.Width : frame.X, frame.FlipVertical ? frame.Y + frame.Height : frame.Y);
            JsonObject to = PointOf(frame.FlipHorizontal ? frame.X : frame.X + frame.Width, frame.FlipVertical ? frame.Y : frame.Y + frame.Height);
            var preset = line.Geometry as PresetGeometry;
            bool isStraight = preset is null or { Preset: PresetShape.Line or PresetShape.StraightConnector1 };
            JsonObject op;
            if (line.Start is null && line.End is null && isStraight && frame.Rotation == Angle.Zero)
            {
                op = Obj(("op", "addShape"), ("parent", ""), ("kind", "line"), ("as", ""), ("from", from), ("to", to));
            }
            else
            {
                op = Obj(
                    ("op", "addShape"), ("parent", ""), ("kind", "connector"), ("as", ""), ("routing", isStraight ? null : preset!.Preset.ToString().StartsWith("Curved", StringComparison.Ordinal) ? "curved" : "elbow"),
                    ("start", End(line.Start, from)), ("end", End(line.End, to)), ("adjustments", AdjustmentsOf(preset)));
            }

            Append(op, ("name", UsualName().IsMatch(line.Name) ? null : line.Name), ("altText", line.AltText is { Length: > 0 } text ? text : null), ("decorative", line.IsDecorative ? true : null));
            return op;

            JsonObject End(ConnectionEnd? end, JsonObject point)
            {
                return end is { } own && slide.Shapes.Descendants().FirstOrDefault(s => s.Id == own.ShapeId) is { } other && _aliases.TryGetValue(other, out string? alias)
                    ? Obj(("shape", "$" + alias), ("site", own.SiteIndex))
                    : point;
            }

            static JsonObject PointOf(Length x, Length y)
            {
                return Obj(("x", Size(x)), ("y", Size(y)));
            }
        }

        private JsonObject? MakerOf(PictureShape picture)
        {
            if (picture.Image is not { } image || deck.Images.Find(image.Id) is not { } found)
            {
                Miss("a picture with a linked image");
                return null;
            }

            RelativeRect crop = picture.Fill.SourceRect ?? default;
            Size2D box = picture.GetEffectiveFrame().Value.Extent;
            var cover = PictureFill.Cover(found, box);
            bool isCover = !crop.IsNone && cover.SourceRect is { } covered && Close(covered, crop);
            JsonObject op = Common(picture, ("op", "addPicture"), ("target", ""), ("as", ""), ("source", Obj(("image", found.Ref))), ("fit", isCover ? "cover" : "stretch"));
            // The operation has no turn and no flips; AddFrame adds them.
            _ = op.Remove("rotation");
            _ = op.Remove("flipH");
            _ = op.Remove("flipV");
            if ((string?)op["altTitle"] is { } title)
            {
                _ = op.Remove("altTitle");
                op["title"] = title;
            }

            return op;

            static bool Close(RelativeRect a, RelativeRect b)
            {
                return Math.Abs(a.Left.Units - b.Left.Units) + Math.Abs(a.Top.Units - b.Top.Units) + Math.Abs(a.Right.Units - b.Right.Units) + Math.Abs(a.Bottom.Units - b.Bottom.Units) < 40;
            }
        }

        private static JsonObject CropOf(PictureShape picture)
        {
            var crop = CropInsets.FromRelativeRect(picture.Fill.SourceRect ?? default);
            return Obj(("left", Side(crop.Left)), ("top", Side(crop.Top)), ("right", Side(crop.Right)), ("bottom", Side(crop.Bottom)));

            static JsonNode? Side(Ratio part)
            {
                return Math.Abs(part.ToFraction()) < 0.0005 ? null : Part(part);
            }
        }

        private void PlaceGroup(ShapeGroup group, SlideBase slide, SlideBase twin, string name)
        {
            foreach (Shape child in group.Shapes)
            {
                Place(child, slide, twin, name, 0, []);
            }

            _place = $"{name}, {group.Name}";
            string[] targets = [.. group.Shapes.Where(_aliases.ContainsKey).Select(s => "$" + _aliases[s])];
            if (targets.Length == 0)
            {
                Miss("a group without shapes");
                return;
            }

            string alias = Named(UsualName().IsMatch(group.Name) ? "group" : group.Name, isCounted: UsualName().IsMatch(group.Name));
            JsonObject op = Obj(("op", "group"), ("targets", targets), ("name", UsualName().IsMatch(group.Name) ? null : group.Name), ("as", alias));
            if (Run(op) is not { } made || FindMade(made, twin) is not ShapeGroup own)
            {
                return;
            }

            var entry = new Entry();
            entry.Own.Add(op);
            _twins[group] = own;
            _aliases[group] = alias;
            string target = "$" + alias;
            AddGroupFrame(group, own, target, entry);
            if (group.AltText is { Length: > 0 } text)
            {
                entry.Own.Add(Obj(("op", "setAltText"), ("target", target), ("altText", text)));
            }

            if (group.ClickAction is { } click)
            {
                AddLink(click, "click", target, entry);
            }

            if (group.IsHidden)
            {
                entry.Formats.Add(new Format(0, "setHidden", target, Obj(("hidden", true))));
            }

            if (group.Format.Fill is { } fill && !fill.Equals(own.Format.Fill))
            {
                AddShared(entry, 1, "setFill", target, "fill", FillOf(fill));
            }

            if (group.Format.Effects is { } effects && !effects.Equals(own.Format.Effects))
            {
                AddShared(entry, 3, "setEffects", target, "effects", EffectsOf(effects));
            }

            if (group.Format.Scene3D is { } scene && !scene.Equals(own.Format.Scene3D))
            {
                entry.Formats.Add(new Format(4, "set3D", target, Obj(("scene", SceneOf(scene)))));
            }

            _entries.Add(entry);
        }

        // A new group is as large as what is in it. The one of the deck may be stretched, moved and turned.
        private static void AddGroupFrame(ShapeGroup group, ShapeGroup own, string target, Entry entry)
        {
            if (group.Transform is not { Offset: { } offset, Extent: { } extent } given || own.Transform is not { Offset: { } ownOffset, Extent: { } ownExtent })
            {
                return;
            }

            Point2D from = given.ChildOffset ?? offset;
            Size2D space = given.ChildExtent ?? extent;
            double scaleX = space.Width.Emu == 0 ? 1 : (double)extent.Width.Emu / space.Width.Emu;
            double scaleY = space.Height.Emu == 0 ? 1 : (double)extent.Height.Emu / space.Height.Emu;
            double width = ownExtent.Width.Emu * scaleX, height = ownExtent.Height.Emu * scaleY;
            double x = offset.X.Emu + ((ownOffset.X.Emu - from.X.Emu) * scaleX), y = offset.Y.Emu + ((ownOffset.Y.Emu - from.Y.Emu) * scaleY);
            Angle turn = given.Rotation ?? Angle.Zero;
            // A group turns and flips around the middle of its frame, and the new frame has another middle.
            (double cx, double cy) = (offset.X.Emu + (extent.Width.Emu / 2.0), offset.Y.Emu + (extent.Height.Emu / 2.0));
            (double dx, double dy) = (x + (width / 2) - cx, y + (height / 2) - cy);
            dx = given.FlipHorizontal == true ? -dx : dx;
            dy = given.FlipVertical == true ? -dy : dy;
            (double sin, double cos) = turn.SinCos();
            x = cx + (dx * cos) - (dy * sin) - (width / 2);
            y = cy + (dx * sin) + (dy * cos) - (height / 2);
            if (Math.Abs(x - ownOffset.X.Emu) > 60 || Math.Abs(y - ownOffset.Y.Emu) > 60 || Math.Abs(width - ownExtent.Width.Emu) > 60 || Math.Abs(height - ownExtent.Height.Emu) > 60)
            {
                entry.Own.Add(Obj(("op", "setBounds"), ("target", target), ("x", Size(new Length((long)x))), ("y", Size(new Length((long)y))), ("width", Size(new Length((long)width))), ("height", Size(new Length((long)height)))));
            }

            if (turn != Angle.Zero)
            {
                entry.Own.Add(Obj(("op", "setRotation"), ("target", target), ("degrees", Degrees(turn))));
            }

            if (given.FlipHorizontal == true || given.FlipVertical == true)
            {
                entry.Own.Add(Obj(("op", "setFlip"), ("target", target), ("horizontal", given.FlipHorizontal == true ? true : null), ("vertical", given.FlipVertical == true ? true : null)));
            }
        }

        // Writes the shapes, each followed by the formats that no shape after it has.
        private void WriteEntries()
        {
            var places = new SortedDictionary<int, List<(int Rank, int First, JsonObject Op)>>();
            // Where the formats of the text of a target have been written, because those of a part of it come after them.
            var written = new Dictionary<string, int>(StringComparer.Ordinal);
            Placed[] formats = [.. _entries.SelectMany(static (e, i) => e.Formats.Select(f => new Placed(i, f)))];
            foreach (IGrouping<(bool IsLate, int Rank, string Op), Placed> kind in formats.GroupBy(static f => (f.Format.IsLate, f.Format.Rank, f.Format.Op)).OrderBy(static g => g.Key.IsLate).ThenBy(static g => g.Key.Rank))
            {
                foreach (Placed[] same in kind.GroupBy(static f => f.Format.CanShare ? f.Format.Members.ToJsonString() : $"{f.Index} {f.Format.Target} {f.Format.Members.ToJsonString()}").Select(static g => g.OrderBy(static f => f.Index).ToArray()))
                {
                    int start = 0;
                    for (int i = 1; i <= same.Length; i++)
                    {
                        if (i < same.Length && same[i].Index - same[i - 1].Index <= Near)
                        {
                            continue;
                        }

                        Placed[] part = same[start..i];
                        start = i;
                        string[] targets = [.. part.Select(static f => f.Format.Target).Distinct()];
                        int place = part.Max(f => Math.Max(f.Index, kind.Key.IsLate ? written.GetValueOrDefault(Owner(f.Format.Target)) : 0));
                        foreach (string target in targets.Where(_ => !kind.Key.IsLate))
                        {
                            written[Owner(target)] = Math.Max(written.GetValueOrDefault(Owner(target)), place);
                        }

                        JsonObject op = Obj(("op", kind.Key.Op));
                        bool isList = targets.Length > 1 || kind.Key.Op is "setFill" or "setLine" or "setEffects" or "set3D" or "setHidden" or "setImageEffects";
                        Append(op, isList ? ("targets", targets) : (kind.Key.Op == "setShapeStyle" ? "shape" : "target", targets[0]));
                        foreach ((string member, JsonNode? value) in part[0].Format.Members)
                        {
                            op[member] = value?.DeepClone();
                        }

                        if (!places.TryGetValue(place, out List<(int Rank, int First, JsonObject Op)>? there))
                        {
                            places[place] = there = [];
                        }

                        there.Add((kind.Key.IsLate ? 100 + kind.Key.Rank : kind.Key.Rank, part[0].Index, op));
                    }
                }
            }

            bool isAfterFormat = false;
            int block = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                bool isGroup = (string?)_entries[i].Own.FirstOrDefault()?["op"] == "group";
                if (isAfterFormat && block >= LongBlock && !isGroup && _entries[i].Own.Count > 0)
                {
                    Break();
                    block = 0;
                }

                _ops.AddRange(_entries[i].Own);
                block += _entries[i].Own.Count;
                isAfterFormat = false;
                if (places.TryGetValue(i, out List<(int Rank, int First, JsonObject Op)>? there))
                {
                    _ops.AddRange(there.OrderBy(static f => f.Rank).ThenBy(static f => f.First).Select(static f => f.Op));
                    block += there.Count;
                    isAfterFormat = true;
                }
            }

            static string Owner(string target)
            {
                return target.Split('/')[0];
            }
        }
    }
}
