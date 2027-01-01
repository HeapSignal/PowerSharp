// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Text;

namespace PowerSharp.Rendering.SvgConversion;

/// <summary>One element of the image with what it draws, read from the display list whose element scopes mark the elements.</summary>
internal sealed class SvgNode(string name, int start, int[] open)
{
    internal string Name { get; } = name;

    // The indices of the commands of the element scope.
    internal int Start { get; } = start;

    internal int End { get; set; }

    // The push commands that are open where the element starts.
    internal int[] Open { get; } = open;

    // Child elements (SvgNode), drawing commands (SvgDraw) and lines of text (TextMapper), in paint order.
    internal List<object> Items { get; } = [];

    // Shapes cannot express the element: it becomes a picture.
    internal bool Raster { get; set; }
}

/// <summary>A drawing command with the transform to page pixels and the opacity of the layers around it.</summary>
internal readonly record struct SvgDraw(int Index, Matrix3x2 Transform, float Opacity, RectangleF? Clip);

/// <summary>What <see cref="SvgToShapes"/> reads: the display list of the image, and what draws and gives its pictures.</summary>
internal sealed record SvgScene(DisplayList List, SvgPictures Pictures, ManagedRasterBackend Backend);

/// <summary>An image as a picture shape: the map of its unit square to EMU, its size in EMU before cropping, and the part of the unit square that shows.</summary>
internal readonly record struct ImagePlace(Matrix3x2 OnSlide, float Width, float Height, RectangleF Shown);

/// <summary>Reads the display list of an SVG image and writes shapes for it.</summary>
internal sealed class SvgToShapes
{
    private const double EmuPerPixel = Length.EmuPerInch / 96.0;
    private const int MaxDraws = 5000;
    private const int MaxPictures = 100;

    // The largest distance of outlines that have to be made from the exact ones, in page pixels.
    private const float OutlineTolerance = 0.02f;

    private readonly SvgScene _scene;
    private readonly DisplayList _list;
    private readonly SvgToShapesOptions _options;
    private readonly CancellationToken _cancellation;
    private readonly Dictionary<int, int> _popOfPush = [];
    private readonly double _x;
    private readonly double _y;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private readonly List<LayerInk> _inks = [];
    private readonly Dictionary<BlobId, ImageReference> _files = [];
    private Presentation _presentation = null!;

    private SvgToShapes(SvgScene scene, Rect2D bounds, SvgToShapesOptions options, CancellationToken cancellationToken)
    {
        DisplayList list = scene.List;
        _scene = scene;
        _list = list;
        _options = options;
        _cancellation = cancellationToken;
        _x = bounds.X.Emu;
        _y = bounds.Y.Emu;
        _scaleX = bounds.Width.Emu / (double)list.PageSize.Width;
        _scaleY = bounds.Height.Emu / (double)list.PageSize.Height;
    }

    internal static ShapeGroup Convert(SvgPicture svg, ShapeList shapes, Rect2D bounds, SvgToShapesOptions options, CancellationToken cancellationToken, RelativeRect crop = default)
    {
        ArgumentNullException.ThrowIfNull(svg);
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RasterScale, 0.5);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.RasterScale, 8);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Width.Emu, nameof(bounds));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bounds.Height.Emu, nameof(bounds));

        // The image and the compressed images in it share the limits of the presentation.
        Presentation? presentation = shapes.FindPresentation();
        var inflation = new SvgInflation(presentation?.Slides.Limits ?? ResourceLimits.Server);
        var document = SvgDocument.Load(svg.Data.Span, new SvgLoadOptions { Inflation = inflation }, cancellationToken);
        (double width, double height) = SvgImageElement.GetIntrinsicSize(document);
        using var blobs = new BlobStore();
        var backend = new ManagedRasterBackend(RasterBackendOptions.ForImagesOf(blobs));
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null);

        // Without a resolver the source reads data URIs only: no file and no address is opened (section 6.9.11).
        var source = new SvgImageSource(new SvgImageOptions { Decoders = ImageDecoderSet.Of(presentation?.ImageDecoders), Inflation = inflation }, reporter);

        // What a crop leaves is the page of the display list, and its clip cuts the rest off.
        RectangleF? shown = crop == RelativeRect.None ? null : Visible(width, height, crop);
        (double pageWidth, double pageHeight) = shown is { } part ? (part.Width, part.Height) : (width, height);

        // Filters are drawn at the resolution of the pictures.
        double resolution = Math.Min(options.RasterScale * Math.Sqrt(bounds.Width.Emu / pageWidth * (bounds.Height.Emu / pageHeight)) / EmuPerPixel, RasterFallbackPieces.MaxSide / Math.Max(width, height));
        using var images = new SvgPictures(source, blobs, reporter, CreateOptions);
        DisplayList list = Interpret(document, width, height, CreateOptions() with { MarkElements = true, Pictures = images }, shown, reporter, cancellationToken);
        var converter = new SvgToShapes(new SvgScene(list, images, backend), bounds, options, cancellationToken);
        SvgNode root = converter.Read(out int draws, out int pictures);
        root.Raster |= draws > MaxDraws || pictures > MaxPictures;

        var group = new ShapeGroup();
        shapes.Add(group);
        try
        {
            converter._presentation = group.Presentation ?? throw new ArgumentException("The shapes belong to no presentation.", nameof(shapes));
            converter.Write(root, group.Shapes);
        }
        catch
        {
            _ = shapes.Remove(group);
            throw;
        }

        Frame(group);
        group.Name = "SVG";
        return group;

        SvgRenderOptions CreateOptions()
        {
            return new SvgRenderOptions
            {
                PaintServers = new SvgPaintServers(),
                Markers = new SvgMarkers(),
                Text = new SvgTextSource(new SvgFontTextShaper(options.Fonts ?? PowerSharpTextDefaults.FontProvider)),
                Filters = new SvgFilterSettings { Rasterizer = backend, Images = new BlobStoreFilterImageSink(blobs), ImageSource = source, Resolution = resolution },
            };
        }
    }

    // The display list in pixels of the intrinsic size, with an element scope around every element.
    private static DisplayList Interpret(SvgDocument document, double width, double height, SvgRenderOptions options, RectangleF? shown, DiagnosticsReporter reporter, CancellationToken cancellationToken)
    {
        var tree = new SvgRenderTree(document, options, reporter, cancellationToken);
        if (shown is not { } part)
        {
            var whole = new DisplayListBuilder(new SizeF((float)width, (float)height), diagnostics: reporter);
            tree.Render(whole, width, height);
            return whole.Build();
        }

        var builder = new DisplayListBuilder(new SizeF(part.Width, part.Height), diagnostics: reporter);
        using (builder.Clip(builder.AddPath(Rectangle(new RectangleF(0, 0, part.Width, part.Height)))))
        using (builder.Transform(Matrix3x2.CreateTranslation(-part.X, -part.Y)))
        {
            tree.Render(builder, width, height);
        }

        return builder.Build();
    }

    // The part of the image that a crop leaves, in pixels; a negative crop adds empty space.
    private static RectangleF Visible(double width, double height, RelativeRect crop)
    {
        double left = (double)crop.Left.Units / Ratio.UnitsPerWhole;
        double top = (double)crop.Top.Units / Ratio.UnitsPerWhole;
        double right = (double)crop.Right.Units / Ratio.UnitsPerWhole;
        double bottom = (double)crop.Bottom.Units / Ratio.UnitsPerWhole;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(1 - left - right, nameof(crop));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(1 - top - bottom, nameof(crop));
        return new RectangleF((float)(left * width), (float)(top * height), (float)((1 - left - right) * width), (float)((1 - top - bottom) * height));
    }

    // The group takes the frame of its children, and its child space is the space of the page, so that every child stays where it was put.
    private static void Frame(ShapeGroup group)
    {
        long left = long.MaxValue;
        long top = long.MaxValue;
        long right = long.MinValue;
        long bottom = long.MinValue;
        foreach (Shape child in group.Shapes)
        {
            Point2D at;
            Size2D size;
            if (child is ShapeGroup nested && nested.Transform is { Offset: { } offset, Extent: { } extent })
            {
                (at, size) = (offset, extent);
            }
            else if (child.Transform is { Offset: { } own, Extent: { } frame })
            {
                (at, size) = (own, frame);
            }
            else
            {
                continue;
            }

            // A child that stands on its side takes its height for its width.
            double turn = child.Transform?.Rotation is { } angle ? Math.Abs(angle.Degrees % 180) : 0;
            if (turn is >= 45 and < 135)
            {
                long shift = (size.Width.Emu - size.Height.Emu) / 2;
                at = new Point2D(new Length(at.X.Emu + shift), new Length(at.Y.Emu - shift));
                size = new Size2D(size.Height, size.Width);
            }

            left = Math.Min(left, at.X.Emu);
            top = Math.Min(top, at.Y.Emu);
            right = Math.Max(right, at.X.Emu + size.Width.Emu);
            bottom = Math.Max(bottom, at.Y.Emu + size.Height.Emu);
        }

        if (left > right)
        {
            return;
        }

        var position = new Point2D(new Length(left), new Length(top));
        var area = new Size2D(new Length(right - left), new Length(bottom - top));
        group.Transform = new DeclaredGroupTransform(position, area, position, area, null, null, null);
    }

    private SvgNode Read(out int draws, out int pictures)
    {
        var root = new SvgNode("svg", 0, []) { End = _list.CommandCount - 1 };
        var nodes = new Stack<SvgNode>([root]);
        var scopes = new Stack<(int Push, Matrix3x2 Transform, float Opacity, RectangleF? Clip)>();
        var layers = new Stack<(SvgNode Node, int FirstInk, float Opacity)>();
        Matrix3x2 transform = Matrix3x2.Identity;
        float opacity = 1;
        RectangleF? clip = null;
        draws = 0;
        pictures = 0;
        CommandPayloads payloads = _list.Payloads;
        ReadOnlySpan<Command> commands = _list.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            Command command = commands[i];
            SvgNode node = nodes.Peek();
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    int[] open = new int[scopes.Count];
                    int at = scopes.Count;
                    foreach ((int push, _, _, _) in scopes)
                    {
                        open[--at] = push;
                    }

                    var child = new SvgNode(command.AsBeginElement(payloads).ElementRef, i, open);
                    node.Items.Add(child);
                    nodes.Push(child);
                    break;
                case Opcode.EndElement:
                    node.End = i;
                    _ = nodes.Pop();
                    if (IsText(node) && !node.Raster && !_options.TextAsShapes)
                    {
                        GatherLines(node);
                    }

                    break;
                case Opcode.PushTransform:
                    scopes.Push((i, transform, opacity, clip));
                    transform = command.AsPushTransform(payloads).Transform * transform;
                    break;
                case Opcode.PushClip:
                    scopes.Push((i, transform, opacity, clip));
                    if (Rectangle(_list.Resources.Paths[command.AsPushClip().Path], transform) is { } area)
                    {
                        clip = clip is { } outer ? RectangleF.Intersect(outer, area) : area;
                    }
                    else if (!IsOwnClip(i))
                    {
                        node.Raster = true;
                    }

                    break;
                case Opcode.PushClipGlyphs:
                    scopes.Push((i, transform, opacity, clip));
                    node.Raster = true;
                    break;
                case Opcode.PushLayer:
                    scopes.Push((i, transform, opacity, clip));
                    LayerParams layer = command.AsPushLayer(payloads).Parameters;
                    if (layer.Blend != BlendMode.Normal || layer.Mask is not null || layer.Effects is not null || layer.ClipPathId is not null || layer.Composite != CompositeOperator.SourceOver)
                    {
                        node.Raster = true;
                    }

                    opacity *= layer.Opacity;
                    layers.Push((node, _inks.Count, layer.Opacity));
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer:
                    if (command.Opcode == Opcode.PopLayer)
                    {
                        // The shapes of a layer take its opacity one by one, which is the same only when they do not cover each other.
                        (SvgNode owner, int firstInk, float own) = layers.Pop();
                        owner.Raster |= own < 1 && !owner.Raster && ShowsThrough(CollectionsMarshal.AsSpan(_inks)[firstInk..]);
                    }

                    (int pushed, transform, opacity, clip) = scopes.Pop();
                    _popOfPush[pushed] = i;
                    break;
                case Opcode.FillPath or Opcode.StrokePath or Opcode.DrawGlyphRun:
                    draws++;
                    var draw = new SvgDraw(i, transform, opacity, clip);
                    AddInk(draw, node);
                    node.Items.Add(draw);
                    node.Raster |= !Expressible(draw);
                    break;
                case Opcode.DrawImage when node.Name == "image":
                    draws++;
                    var image = new SvgDraw(i, transform, opacity, clip);
                    AddInk(image, node);
                    node.Items.Add(image);
                    node.Raster |= Place(image) is null;
                    break;
                case Opcode.DrawImage or Opcode.DrawList:
                    var picture = new SvgDraw(i, transform, opacity, clip);
                    AddInk(picture, node);
                    node.Items.Add(picture);
                    node.Raster = true;
                    break;
                default:
                    break;
            }
        }

        foreach (object item in Flatten(root))
        {
            pictures += item is SvgNode { Raster: true } ? 1 : 0;
        }

        return root;
    }

    private static IEnumerable<SvgNode> Flatten(SvgNode root)
    {
        var pending = new Stack<SvgNode>([root]);
        while (pending.TryPop(out SvgNode? node))
        {
            yield return node;
            if (!node.Raster)
            {
                foreach (object item in node.Items)
                {
                    if (item is SvgNode child)
                    {
                        pending.Push(child);
                    }
                }
            }
        }
    }

    // The rectangle a path covers in page pixels, or null when it is not an upright rectangle.
    private static RectangleF? Rectangle(Graphics.Paths.Path path, Matrix3x2 transform)
    {
        if (transform.M12 != 0 || transform.M21 != 0 || path.SubpathCount != 1)
        {
            return null;
        }

        RectangleF box = path.Bounds;
        foreach (Graphics.Paths.Subpath subpath in path.EnumerateSubpaths())
        {
            foreach (Graphics.Paths.PathVerb verb in subpath.Verbs)
            {
                if (verb is Graphics.Paths.PathVerb.CubicTo or Graphics.Paths.PathVerb.QuadTo)
                {
                    return null;
                }
            }

            foreach (Vector2 point in subpath.Points)
            {
                if ((point.X != box.Left && point.X != box.Right) || (point.Y != box.Top && point.Y != box.Bottom))
                {
                    return null;
                }
            }
        }

        var a = Vector2.Transform(new Vector2(box.Left, box.Top), transform);
        var b = Vector2.Transform(new Vector2(box.Right, box.Bottom), transform);
        return new RectangleF(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    // What a command covers, for the comparison in translucent layers and with the clip.
    private void AddInk(in SvgDraw draw, SvgNode node)
    {
        Command command = _list.Commands[draw.Index];
        CommandPayloads payloads = _list.Payloads;
        switch (command.Opcode)
        {
            case Opcode.FillPath:
                FillPathView fill = command.AsFillPath();
                Add(_list.Resources.Paths[fill.Path], fill.FillRule, null, draw.Transform, IsText(node) ? node : new object());
                break;
            case Opcode.StrokePath:
                // The fill and the stroke of one path are one shape.
                StrokePathView stroke = command.AsStrokePath();
                object unit = node.Items.Count > 0 && node.Items[^1] is SvgDraw before && IsOutline(before, draw) ? _inks[^1].Unit : new object();
                Add(_list.Resources.Paths[stroke.Path], FillRule.NonZero, _list.Resources.Strokes[stroke.Stroke], draw.Transform, IsText(node) ? node : unit);
                break;
            case Opcode.DrawGlyphRun:
                DrawGlyphRunView glyphs = command.AsDrawGlyphRun(payloads);
                Graphics.Paths.Path outline = Outline((GlyphRun)_list.Resources.GlyphRuns[glyphs.GlyphRun]);
                Add(outline, FillRule.NonZero, glyphs.FillPaint is null && glyphs.Stroke is { } line ? _list.Resources.Strokes[line] : null, draw.Transform, node);
                break;
            case Opcode.DrawImage when Place(draw) is { } place:
                Add(Rectangle(place.Shown), FillRule.NonZero, null, command.AsDrawImage(payloads).Transform * draw.Transform, new object());
                break;
            default:
                // A picture covers the page for all that is known here; it becomes a picture either way.
                var page = new Graphics.Paths.PathBuilder();
                _ = page.MoveTo(Vector2.Zero).LineTo(new Vector2(_list.PageSize.Width, 0)).LineTo(new Vector2(_list.PageSize.Width, _list.PageSize.Height)).LineTo(new Vector2(0, _list.PageSize.Height)).Close();
                Add(page.ToPath(), FillRule.NonZero, null, Matrix3x2.Identity, new object());
                break;
        }

        void Add(Graphics.Paths.Path path, FillRule rule, StrokeStyle? stroke, Matrix3x2 transform, object unit)
        {
            RectangleF box = path.SubpathCount == 0 ? default : Cover(path.Bounds, transform);
            float reach = stroke is null ? 0 : stroke.Width / 2 * Scale(transform);
            _inks.Add(new LayerInk(path, rule, stroke, transform, new RectangleF(box.X - reach, box.Y - reach, box.Width + (2 * reach), box.Height + (2 * reach)), unit));
        }
    }

    private bool ShowsThrough(ReadOnlySpan<LayerInk> inks)
    {
        // The inner half of an outline lies on the fill of its own shape. A thin one stays a shape, because the difference is less than the
        // shape is worth; under a thick one a band would show.
        const float ThinStroke = 2;
        for (int i = 1; i < inks.Length; i++)
        {
            if (inks[i].Stroke is { } stroke && ReferenceEquals(inks[i].Unit, inks[i - 1].Unit) && stroke.Width * Scale(inks[i].Transform) > ThinStroke)
            {
                return true;
            }
        }

        return LayerOverlap.Any(_list.PageSize, inks, _cancellation);
    }

    private bool Expressible(in SvgDraw draw)
    {
        // What reaches out of the clip would show.
        const float Slack = 0.75f;
        RectangleF box = _inks[^1].Box;
        if (draw.Clip is { } clip && box.Width + box.Height > 0
            && (box.Left < clip.Left - Slack || box.Top < clip.Top - Slack || box.Right > clip.Right + Slack || box.Bottom > clip.Bottom + Slack))
        {
            return false;
        }

        Command command = _list.Commands[draw.Index];
        if (command.Opcode == Opcode.DrawGlyphRun)
        {
            DrawGlyphRunView glyphs = command.AsDrawGlyphRun(_list.Payloads);
            return (glyphs.FillPaint is not { } inside || HasFill(inside, draw)) && (glyphs.StrokePaint is not { } line || HasFill(line, draw));
        }

        return HasFill(command.Opcode == Opcode.FillPath ? command.AsFillPath().Paint : command.AsStrokePath().Paint, draw);
    }

    private bool HasFill(PaintId paint, in SvgDraw draw)
    {
        GeometryMapper geometry = Geometry(_inks[^1].Path, draw.Transform);
        return geometry.IsEmpty || PaintMapper.Fill(_list.Resources.Paints[paint], PaintSpace(draw.Transform), geometry.Frame, 1) is not null;
    }

    // The upright box around a turned one.
    private static RectangleF Cover(RectangleF box, Matrix3x2 transform)
    {
        var a = Vector2.Transform(new Vector2(box.Left, box.Top), transform);
        var b = Vector2.Transform(new Vector2(box.Right, box.Top), transform);
        var c = Vector2.Transform(new Vector2(box.Left, box.Bottom), transform);
        var d = Vector2.Transform(new Vector2(box.Right, box.Bottom), transform);
        var low = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
        var high = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
        return new RectangleF(low.X, low.Y, high.X - low.X, high.Y - low.Y);
    }

    private static Graphics.Paths.Path Outline(GlyphRun run)
    {
        return GlyphRunGeometry.GetOutline(run);
    }

    private static bool IsText(SvgNode node)
    {
        return node.Name.StartsWith("text", StringComparison.Ordinal);
    }
    // From page pixels to EMU on the slide.
    private Matrix3x2 PaintSpace(Matrix3x2 transform)
    {
        return transform * Matrix3x2.CreateScale((float)_scaleX, (float)_scaleY) * Matrix3x2.CreateTranslation((float)_x, (float)_y);
    }

    private static float Scale(Matrix3x2 transform)
    {
        return MathF.Sqrt(MathF.Abs(transform.GetDeterminant()));
    }

    private GeometryMapper Geometry(Graphics.Paths.Path path, Matrix3x2 transform)
    {
        return new GeometryMapper(path, transform, _x, _y, _scaleX, _scaleY);
    }

    private void Write(SvgNode node, ShapeList target)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (node.Raster)
        {
            RasterFallbackPieces.Add(_scene.Backend, _presentation, _list, node, _popOfPush, target, PaintSpace(Matrix3x2.Identity), _options.RasterScale * _scaleX / EmuPerPixel, _options.RasterScale * _scaleY / EmuPerPixel, _cancellation);
            return;
        }

        for (int i = 0; i < node.Items.Count; i++)
        {
            if (node.Items[i] is SvgNode child)
            {
                WriteChild(child, target);
                continue;
            }

            if (node.Items[i] is TextMapper line)
            {
                line.AddTo(target, Anchor(node));
                continue;
            }

            var draw = (SvgDraw)node.Items[i];
            Command command = _list.Commands[draw.Index];
            CommandPayloads payloads = _list.Payloads;
            if (command.Opcode == Opcode.DrawGlyphRun)
            {
                WriteLetters(draw, target);
                continue;
            }

            if (command.Opcode == Opcode.DrawImage)
            {
                WriteImage(draw, target);
                continue;
            }

            SvgDraw? outline = null;
            Graphics.Paths.Path path;
            PaintId? paint = null;
            if (command.Opcode == Opcode.FillPath)
            {
                FillPathView fill = command.AsFillPath();
                path = _list.Resources.Paths[fill.Path];
                paint = fill.Paint;

                // The fill and the stroke of one path are one shape.
                if (i + 1 < node.Items.Count && node.Items[i + 1] is SvgDraw next && IsOutline(draw, next))
                {
                    outline = next;
                    i++;
                }

                // Custom geometry is filled by the even-odd rule. Where the image fills more than that, the shape takes the outline of the filled
                // area; a stroke along the lines inside it is then a shape of its own.
                Graphics.Paths.Path covered = EvenOddOutline.Create(path, fill.FillRule, OutlineTolerance / Math.Max(Scale(draw.Transform), 1e-6f), _cancellation);
                if (!ReferenceEquals(covered, path))
                {
                    path = covered;
                    i -= outline is null ? 0 : 1;
                    outline = null;
                }
            }
            else
            {
                path = _list.Resources.Paths[command.AsStrokePath().Path];
                outline = draw;
            }

            GeometryMapper geometry = Geometry(path, draw.Transform);
            if (geometry.IsEmpty)
            {
                continue;
            }

            VectorShape shape = geometry.AddTo(target, paint is not null, outline is not null);
            shape.Format.Fill = paint is { } id
                ? PaintMapper.Fill(_list.Resources.Paints[id], PaintSpace(draw.Transform), geometry.Frame, draw.Opacity)
                : new Formatting.NoFill();
            if (outline is { } own)
            {
                StrokePathView stroke = _list.Commands[own.Index].AsStrokePath();
                shape.Format.Line = PaintMapper.Line(
                    _list.Resources.Strokes[stroke.Stroke],
                    PaintMapper.Fill(_list.Resources.Paints[stroke.Paint], PaintSpace(own.Transform), geometry.Frame, own.Opacity)!,
                    Scale(own.Transform) * Math.Sqrt(_scaleX * _scaleY));
            }
            else
            {
                shape.Format.Line = new Formatting.LineProperties { Fill = new Formatting.NoFill() };
            }
        }
    }

    // A group element becomes a group; another element becomes one only when it draws more than one shape, as a shape with markers does. A group
    // is made only for what will not be empty: a group that loses its last shape leaves its parent.
    private void WriteChild(SvgNode child, ShapeList target)
    {
        if (child.Raster || !Draws(child) || (child.Name is not ("g" or "a") && IsOneShape(child)))
        {
            Write(child, target);
            return;
        }

        var group = new ShapeGroup();
        target.Add(group);
        Write(child, group.Shapes);
        if (group.Shapes.Count == 0)
        {
            _ = target.Remove(group);
        }
        else
        {
            Frame(group);
        }
    }

    private static bool Draws(SvgNode node)
    {
        return Flatten(node).Any(static each => each.Raster || each.Items.Any(static item => item is SvgDraw or TextMapper));
    }

    private bool IsOneShape(SvgNode node)
    {
        return node.Items.Count switch
        {
            0 => true,
            1 => node.Items[0] is SvgDraw or TextMapper || (node.Items[0] is SvgNode only && IsOneShape(only) && only.Name is not ("g" or "a")),
            2 => node.Items[0] is SvgDraw first && node.Items[1] is SvgDraw second && IsOutline(first, second),
            _ => false,
        };
    }

    // Whether the second draw strokes the path that the first fills.
    private bool IsOutline(in SvgDraw fill, in SvgDraw stroke)
    {
        Command first = _list.Commands[fill.Index];
        Command second = _list.Commands[stroke.Index];
        return first.Opcode == Opcode.FillPath && second.Opcode == Opcode.StrokePath && fill.Transform == stroke.Transform
            && ReferenceEquals(_list.Resources.Paths[first.AsFillPath().Path], _list.Resources.Paths[second.AsStrokePath().Path]);
    }

    // Whether a clip is the box of the image element that it is opened for: a rectangle in the space of the element, with the image as its only
    // content. Such a clip is a crop of the picture, turned or not.
    private bool IsOwnClip(int index)
    {
        ReadOnlySpan<Command> commands = _list.Commands;
        return index + 2 < commands.Length && commands[index + 1].Opcode == Opcode.DrawImage && commands[index + 2].Opcode == Opcode.PopClip
            && Rectangle(_list.Resources.Paths[commands[index].AsPushClip().Path], Matrix3x2.Identity) is not null;
    }

    // The place of an image as a picture shape, or null when a picture shape cannot show it: a skewed one, one that is cut by an edge that does
    // not run along its own, and one whose pixels are to stay visible.
    private ImagePlace? Place(in SvgDraw draw)
    {
        DrawImageView view = _list.Commands[draw.Index].AsDrawImage(_list.Payloads);
        Matrix3x2 onPage = view.Transform * draw.Transform;
        Matrix3x2 onSlide = PaintSpace(onPage);
        var across = new Vector2(onSlide.M11, onSlide.M12);
        var down = new Vector2(onSlide.M21, onSlide.M22);
        float width = across.Length();
        float height = down.Length();
        const float Skew = 0.002f;
        if (view.Interpolation == ImageInterpolation.Nearest || !(width >= 1) || !(height >= 1) || MathF.Abs(Vector2.Dot(across, down)) > Skew * width * height
            || !Matrix3x2.Invert(onPage, out Matrix3x2 toUnit))
        {
            return null;
        }

        var shown = new RectangleF(0, 0, 1, 1);
        if (draw.Index > 0 && _list.Commands[draw.Index - 1].Opcode == Opcode.PushClip && IsOwnClip(draw.Index - 1) && Matrix3x2.Invert(view.Transform, out Matrix3x2 own))
        {
            RectangleF box = _list.Resources.Paths[_list.Commands[draw.Index - 1].AsPushClip().Path].Bounds;
            shown = RectangleF.Intersect(shown, Cover(box, own)) ?? default;
        }

        if (draw.Clip is { } clip)
        {
            // Half a pixel that the clip takes from an edge does not show; a slanted edge cannot be a crop.
            const float Slack = 0.5f;
            RectangleF box = Cover(shown, onPage);
            if (box.Left < clip.Left - Slack || box.Top < clip.Top - Slack || box.Right > clip.Right + Slack || box.Bottom > clip.Bottom + Slack)
            {
                float turn = Math.Min(Math.Abs(across.X), Math.Abs(across.Y));
                if (turn > Skew * width)
                {
                    return null;
                }

                shown = RectangleF.Intersect(shown, Cover(clip, toUnit)) ?? default;
            }
        }

        return new ImagePlace(onSlide, width, height, shown);
    }

    private void WriteImage(in SvgDraw draw, ShapeList target)
    {
        if (Place(draw) is not { } place || !(place.Shown.Width > 0) || !(place.Shown.Height > 0))
        {
            return;
        }

        DrawImageView view = _list.Commands[draw.Index].AsDrawImage(_list.Payloads);
        BlobId source = ((ImageResource)_list.Resources.Images[view.Image]).Source;
        if (!_files.TryGetValue(source, out ImageReference file))
        {
            file = _presentation.Images.Add(_scene.Pictures.GetFile(source).ToArray()).Reference;
            _files.Add(source, file);
        }

        // DrawingML mirrors a shape in its own frame, then turns it around its center.
        var center = Vector2.Transform(new Vector2(place.Shown.X + (place.Shown.Width / 2), place.Shown.Y + (place.Shown.Height / 2)), place.OnSlide);
        long width = Math.Max((long)Math.Round((double)place.Width * place.Shown.Width), 1);
        long height = Math.Max((long)Math.Round((double)place.Height * place.Shown.Height), 1);
        double degrees = DeterministicMath.Atan2(place.OnSlide.M12, place.OnSlide.M11) * 180 / Math.PI;
        bool mirrored = place.OnSlide.GetDeterminant() < 0;
        bool across = mirrored && Math.Abs(degrees) > 90;
        if (across)
        {
            degrees += degrees > 0 ? -180 : 180;
        }

        var frame = new Rect2D(new Length((long)Math.Round(center.X - (width / 2.0))), new Length((long)Math.Round(center.Y - (height / 2.0))), new Length(width), new Length(height));
        PictureShape picture = target.AddPicture(file, frame, PictureFit.Stretch);
        picture.SetCrop(new CropInsets(Inset(place.Shown.Left), Inset(place.Shown.Top), Inset(1 - place.Shown.Right), Inset(1 - place.Shown.Bottom)));
        Angle? rotation = Math.Abs(degrees) < 0.01 ? null : Angle.FromDegrees(degrees);
        if (rotation is not null || mirrored)
        {
            picture.Transform = new DeclaredTransform(frame.Location, frame.Size, rotation, across ? true : null, mirrored && !across ? true : null);
        }

        float opacity = view.Opacity * draw.Opacity;
        if (opacity < 1)
        {
            picture.Fill = picture.Fill with { Blip = picture.Fill.Blip.WithEffects([new Formatting.AlphaModulateFixedEffect(Ratio.FromFraction(opacity))]) };
        }

        static Ratio Inset(float part)
        {
            return part > 1e-5f ? Ratio.FromFraction(part) : Ratio.Zero;
        }
    }

    private static Graphics.Paths.Path Rectangle(RectangleF part)
    {
        var builder = new Graphics.Paths.PathBuilder();
        _ = builder.MoveTo(new Vector2(part.Left, part.Top)).LineTo(new Vector2(part.Right, part.Top)).LineTo(new Vector2(part.Right, part.Bottom)).LineTo(new Vector2(part.Left, part.Bottom)).Close();
        return builder.ToPath();
    }

    // Replaces the glyph runs of a text by its lines. Runs that a text box cannot show stay as they are and become outlines.
    private void GatherLines(SvgNode node)
    {
        var items = new List<object>();
        var lines = new List<TextMapper>();
        int letters = 0;
        for (int i = 0; i < node.Items.Count; i++)
        {
            var draw = (SvgDraw)node.Items[i];
            Command command = _list.Commands[draw.Index];
            if (command.Opcode == Opcode.DrawGlyphRun)
            {
                DrawGlyphRunView view = command.AsDrawGlyphRun(_list.Payloads);
                var run = (GlyphRun)_list.Resources.GlyphRuns[view.GlyphRun];
                int before = lines.Count;
                if (view.FillPaint is { } paint && view.StrokePaint is null && _list.Resources.Paints[paint] is SolidPaint solid
                    && TextMapper.TryAdd(lines, run, PaintSpace(draw.Transform), (paint, draw.Opacity), PaintMapper.Fill(solid, Matrix3x2.Identity, default, draw.Opacity)!))
                {
                    items.AddRange(lines[before..]);
                    continue;
                }
            }
            else if (command.Opcode == Opcode.FillPath && lines.Count > 0
                && !(i + 1 < node.Items.Count && IsOutline(draw, (SvgDraw)node.Items[i + 1]))
                && Rectangle(_list.Resources.Paths[command.AsFillPath().Path], Matrix3x2.Identity) is { } bar
                && lines[^1].TryDecorate(bar, PaintSpace(draw.Transform), (command.AsFillPath().Paint, draw.Opacity)))
            {
                continue;
            }

            items.Add(draw);
        }

        // Letters that are turned or placed one by one, as along a path, are worth more as outlines than as a box each.
        foreach (TextMapper line in lines)
        {
            letters += line.Letters;
        }

        if (lines.Count == 0 || (lines.Count >= 3 && letters < 2 * lines.Count) || lines.Exists(line => Math.Abs(line.Angle - lines[0].Angle) > 1e-4))
        {
            return;
        }

        node.Items.Clear();
        node.Items.AddRange(items);
    }

    private static TextLineAnchor Anchor(SvgNode text)
    {
        return text.Name switch
        {
            SvgRenderOptions.MiddleText => TextLineAnchor.Middle,
            SvgRenderOptions.EndText => TextLineAnchor.End,
            _ => TextLineAnchor.Start,
        };
    }

    // The letters of a glyph run as one shape.
    private void WriteLetters(in SvgDraw draw, ShapeList target)
    {
        DrawGlyphRunView view = _list.Commands[draw.Index].AsDrawGlyphRun(_list.Payloads);
        Graphics.Paths.Path outline = Outline((GlyphRun)_list.Resources.GlyphRuns[view.GlyphRun]);
        if (outline.SubpathCount == 0 || (view.FillPaint ?? view.StrokePaint) is null)
        {
            return;
        }

        outline = EvenOddOutline.Create(outline, FillRule.NonZero, OutlineTolerance / Math.Max(Scale(draw.Transform), 1e-6f), _cancellation);
        GeometryMapper geometry = Geometry(outline, draw.Transform);
        VectorShape shape = geometry.AddTo(target, view.FillPaint is not null, view.StrokePaint is not null);
        shape.Format.Fill = view.FillPaint is { } fill
            ? PaintMapper.Fill(_list.Resources.Paints[fill], PaintSpace(draw.Transform), geometry.Frame, draw.Opacity)
            : new Formatting.NoFill();
        shape.Format.Line = view.Stroke is { } stroke && view.StrokePaint is { } strokePaint
            ? PaintMapper.Line(
                _list.Resources.Strokes[stroke],
                PaintMapper.Fill(_list.Resources.Paints[strokePaint], PaintSpace(draw.Transform), geometry.Frame, draw.Opacity)!,
                Scale(draw.Transform) * Math.Sqrt(_scaleX * _scaleY))
            : new Formatting.LineProperties { Fill = new Formatting.NoFill() };
    }
}
