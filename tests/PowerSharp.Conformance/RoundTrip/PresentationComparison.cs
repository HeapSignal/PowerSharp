// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formats.Conversion;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// Compares the models of two presentations, one of which came through another format, and looks for a loss for each difference. The suites of the lossless round trips through ODP and
/// PPT share it.
/// </summary>
internal sealed class PresentationComparison
{
    private readonly Dictionary<string, SortedSet<string>> _losses = new(StringComparer.Ordinal);
    private readonly string _rule;
    private readonly long _tolerance;
    private readonly IReadOnlyDictionary<string, string[]> _explains;
    private readonly string[] _replaced;
    private string _part = "(presentation)";

    /// <summary>Initializes a comparison.</summary>
    /// <param name="rule">The rule of the findings.</param>
    /// <param name="toleranceEmu">By how much a frame may move, which the lengths of the format in the middle say.</param>
    /// <param name="losses">The losses that the conversion reported and that may explain a difference; none for a round trip in which nothing may be lost.</param>
    /// <param name="explains">The losses that explain a difference of an aspect: a code, or a code with a feature.</param>
    /// <param name="replaced">The losses of an object that is written as something else: whatever is different about the element follows from it.</param>
    public PresentationComparison(string rule, long toleranceEmu, IReadOnlyList<ConversionLoss> losses, IReadOnlyDictionary<string, string[]> explains, string[] replaced)
    {
        _rule = rule;
        _tolerance = toleranceEmu;
        _explains = explains;
        _replaced = replaced;
        foreach (ConversionLoss loss in losses)
        {
            string key = loss.Target is { } target ? target.WithRange(null).ToString() : string.Empty;
            if (!_losses.TryGetValue(key, out SortedSet<string>? codes))
            {
                _losses.Add(key, codes = new SortedSet<string>(StringComparer.Ordinal));
            }

            _ = codes.Add(loss.Code);
            _ = codes.Add(loss.Code + ":" + loss.Feature);
        }
    }

    public List<RoundTripFinding> Failures { get; } = [];

    public List<RoundTripFinding> Accepted { get; } = [];

    public void Compare(Presentation source, Presentation result)
    {
        Check(null, "slide size", Show(source.DeckSize.Width.Emu, source.DeckSize.Height.Emu), Show(result.DeckSize.Width.Emu, result.DeckSize.Height.Emu));
        Check(null, "title", source.Properties.Core.Title ?? string.Empty, result.Properties.Core.Title ?? string.Empty);
        Check(null, "sections", Sections(source), Sections(result));
        SlideMaster[] kept = FindKeptMasters(source, result);
        Check(null, "masters", Count(kept.Length), Count(result.Masters.Count));
        for (int i = 0; i < Math.Min(kept.Length, result.Masters.Count); i++)
        {
            SlideMaster before = kept[i];
            SlideMaster after = result.Masters[i];
            _part = "master " + Count(i + 1);
            Check(before, "name", before.Name ?? string.Empty, after.Name ?? string.Empty);
            ComparePage(before, after);
            CompareLayouts(source, before, after, "master " + Count(i + 1) + " layout ");
        }

        _part = "(presentation)";
        Check(null, "slides", Count(source.Slides.Count), Count(result.Slides.Count));
        for (int i = 0; i < Math.Min(source.Slides.Count, result.Slides.Count); i++)
        {
            Slide before = source.Slides[i];
            Slide after = result.Slides[i];
            _part = "slide " + Count(i + 1);
            Check(before, "hidden", before.Hidden.ToString(), after.Hidden.ToString());
            Check(before, "layout", LayoutOf(kept, before), LayoutOf([.. result.Masters], after));
            Check(before, "notes", NotesOf(before), NotesOf(after));
            Check(before, "comments", Count(before.Comments.Count), Count(after.Comments.Count));
            Check(before, "transition", TransitionOf(before), TransitionOf(after));
            Check(before, "effects", EffectsOf(before), EffectsOf(after));
            ComparePage(before, after);
        }
    }

    // A document of ODF names a master only by the pages that use it (draw:master-page-name of a draw:page, ODF 1.4 Part 3), so a master that no slide has can be left out, which the report says (FR-ODP-374). As many
    // as are missing are taken for left out. One that a slide has is never among them, so the numbers differ when it is missing.
    private SlideMaster[] FindKeptMasters(Presentation source, Presentation result)
    {
        var used = source.Slides.Select(static slide => slide.Layout?.Master).ToHashSet();
        int missing = source.Masters.Count - result.Masters.Count;
        var kept = new List<SlideMaster>();
        foreach (SlideMaster master in source.Masters)
        {
            if (missing > 0 && !used.Contains(master))
            {
                missing--;
                Report(master, null, "masters", master.Name, null);
            }
            else
            {
                kept.Add(master);
            }
        }

        return [.. kept];
    }

    // A layout that no slide has is left out, which the report says (FR-ODP-374). The others come back in their order.
    private void CompareLayouts(Presentation source, SlideMaster before, SlideMaster after, string part)
    {
        var left = new Queue<SlideLayout>(after.Layouts);
        foreach (SlideLayout layout in before.Layouts)
        {
            _part = part + layout.Name;
            if (left.TryPeek(out SlideLayout? other) && other.Name == layout.Name)
            {
                _ = left.Dequeue();
                Check(layout, "layout type", layout.LayoutType.ToString(), other.LayoutType.ToString());
                ComparePage(layout, other);
            }
            else
            {
                Report(layout, null, source.Slides.Any(slide => ReferenceEquals(slide.Layout, layout)) ? "layout" : "unused layout", layout.Name, null);
            }
        }

        foreach (SlideLayout extra in left)
        {
            _part = part + extra.Name;
            Report(before, null, "added layout", null, extra.Name);
        }
    }

    private void ComparePage(SlideBase before, SlideBase after)
    {
        CompareShapes(before, before.Shapes.Shapes, after.Shapes.Shapes, "/");
    }

    // Shapes are compared in their order. When the number differs, the names find the ones that belong together.
    private void CompareShapes(ModelNode owner, ShapeList before, ShapeList after, string path)
    {
        var left = new List<Shape>(after);
        foreach (Shape shape in before)
        {
            int place = before.Count == after.Count ? 0 : left.FindIndex(other => other.Name == shape.Name);
            string own = path + shape.Name + "[" + Count(shape.ZIndex + 1) + "]";
            if (place < 0 || left.Count == 0)
            {
                Report(shape, own, "shape", shape.Kind + " " + shape.Name, null);
                continue;
            }

            Shape other = left[place];
            left.RemoveAt(place);
            CompareShape(shape, other, own);
        }

        foreach (Shape extra in left)
        {
            // A control may come back as its picture. The loss that says so belongs to the control.
            ModelNode? control = (owner as Slide)?.Controls.FirstOrDefault(item => item.Name == extra.Name);
            Report(control ?? owner, path + extra.Name, "added shape", null, extra.Kind + " " + extra.Name);
        }
    }

    private void CompareShape(Shape before, Shape after, string path)
    {
        Check(before, "kind", before.Kind.ToString(), after.Kind.ToString(), path);
        Check(before, "name", before.Name, after.Name, path);
        Check(before, "alt text", before.AltText ?? string.Empty, after.AltText ?? string.Empty, path);
        Check(before, "hidden", before.IsHidden.ToString(), after.IsHidden.ToString(), path);
        Check(before, "placeholder", before.Placeholder?.Type.ToString() ?? string.Empty, after.Placeholder?.Type.ToString() ?? string.Empty, path);
        Check(before, "click action", ActionOf(before.ClickAction), ActionOf(after.ClickAction), path);
        CompareFrame(before, after, path);
        Check(before, "geometry", GeometryOf(before), GeometryOf(after), path);
        Check(before, "text", TextOf(before), TextOf(after), path);
        Check(before, "fill", FillOf(before), FillOf(after), path);
        switch (before, after)
        {
            case (ShapeGroup group, ShapeGroup other):
                CompareShapes(before, group.Shapes, other.Shapes, path + "/");
                break;
            case (Table table, Table other):
                Check(before, "table size", Count(table.Rows.Count) + "x" + Count(table.Columns.Count), Count(other.Rows.Count) + "x" + Count(other.Columns.Count), path);
                long[] grid = GridOf(table);
                long[] otherGrid = GridOf(other);

                // A row without a height is as high as its text; the least height that is read is one point.
                if (grid.Length == otherGrid.Length && grid.Zip(otherGrid).Any(pair => Math.Abs(pair.First - pair.Second) > (pair.First == 0 ? Length.EmuPerPoint : _tolerance)))
                {
                    Report(before, path, "table grid", Show(grid), Show(otherGrid));
                }

                Check(before, "table text", TextOf(table), TextOf(other), path);
                break;
            case (ChartShape chart, ChartShape other):
                Check(before, "chart", ChartOf(chart.Chart), ChartOf(other.Chart), path);
                break;
            case (PictureShape picture, PictureShape other):
                Check(before, "image", picture.Image is null ? "none" : "image", other.Image is null ? "none" : "image", path);
                break;
        }
    }

    private void CompareFrame(Shape before, Shape after, string path)
    {
        ShapePlacement? left = before.GetEffectiveFrame().Value;
        ShapePlacement? right = after.GetEffectiveFrame().Value;
        if (left is not { } a || right is not { } b)
        {
            Check(before, "frame", left is null ? "none" : "frame", right is null ? "none" : "frame", path);
            return;
        }

        // ODF and PPT place the shapes of a group on the page, and PPTX in the child space of the group (a:chOff and a:chExt, ECMA-376 Part 1, 20.1.7.5), which any size
        // may have. So the places on the slide are compared, which also finds a child space that was changed while the frames stayed.
        if (before.ContainingGroup is not null || after.ContainingGroup is not null)
        {
            ShapeTransform expected = before.GetLocalToSlideTransform();
            ShapeTransform actual = after.GetLocalToSlideTransform();
            if (!IsSamePlace(expected, actual, before is Table))
            {
                Report(before, path, "frame", Place(expected), Place(actual));
            }

            return;
        }

        // The size of a table is that of its columns and rows, whatever its frame says.
        bool isClose = Close(a.X.Emu, b.X.Emu) && Close(a.Y.Emu, b.Y.Emu) && (before is Table || (Close(a.Width.Emu, b.Width.Emu) && Close(a.Height.Emu, b.Height.Emu)));
        if (!isClose)
        {
            Report(before, path, "frame", Show(a.X.Emu, a.Y.Emu, a.Width.Emu, a.Height.Emu), Show(b.X.Emu, b.Y.Emu, b.Width.Emu, b.Height.Emu));
        }

        double turn = Math.Abs(a.Rotation.Degrees - b.Rotation.Degrees) % 360;
        if (a.FlipHorizontal != b.FlipHorizontal || a.FlipVertical != b.FlipVertical)
        {
            // A half turn and a flip are together the other flip: 180 H is 0 V.
            if (!isClose || !IsSamePlace(before.GetLocalToSlideTransform(), after.GetLocalToSlideTransform(), before is Table))
            {
                Report(before, path, "rotation", Turn(a), Turn(b));
            }
        }
        else if (Math.Min(turn, 360 - turn) > 0.02)
        {
            Report(before, path, "rotation", Turn(a), Turn(b));
        }

        bool Close(long x, long y)
        {
            return Math.Abs(x - y) <= _tolerance;
        }

        static string Turn(ShapePlacement frame)
        {
            return frame.Rotation.Degrees.ToString("0.##", CultureInfo.InvariantCulture) + (frame.FlipHorizontal ? " H" : string.Empty) + (frame.FlipVertical ? " V" : string.Empty);
        }
    }

    // Three corners say where the box is, how large it is, how it is turned and whether it is mirrored.
    private bool IsSamePlace(ShapeTransform before, ShapeTransform after, bool isTable)
    {
        (double Width, double Height) size = isTable ? (before.LocalWidth, before.LocalHeight) : (after.LocalWidth, after.LocalHeight);
        return IsNear(before.TransformPoint(0, 0), after.TransformPoint(0, 0))
            && IsNear(before.TransformPoint(before.LocalWidth, 0), after.TransformPoint(size.Width, 0))
            && IsNear(before.TransformPoint(0, before.LocalHeight), after.TransformPoint(0, size.Height));

        bool IsNear((double X, double Y) left, (double X, double Y) right)
        {
            return Math.Abs(left.X - right.X) <= _tolerance && Math.Abs(left.Y - right.Y) <= _tolerance;
        }
    }

    private static string Place(ShapeTransform transform)
    {
        (double X, double Y)[] corners = [transform.TransformPoint(0, 0), transform.TransformPoint(transform.LocalWidth, 0), transform.TransformPoint(0, transform.LocalHeight)];
        return string.Join(", ", corners.Select(static corner => Show((long)Math.Round(corner.X), (long)Math.Round(corner.Y))));
    }

    private void Check(ModelNode? owner, string aspect, string before, string after, string? path = null)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            Report(owner, path, aspect, before, after);
        }
    }

    private void Report(ModelNode? owner, string? path, string aspect, string? before, string? after)
    {
        string? code = FindLoss(owner, aspect);
        (code is null ? Failures : Accepted).Add(new RoundTripFinding(_rule, _part, path, aspect, before, after, code));
    }

    // A loss of the element, of what holds it, or of the whole presentation.
    private string? FindLoss(ModelNode? owner, string aspect)
    {
        var codes = new SortedSet<string>(StringComparer.Ordinal);
        for (ModelNode? node = owner; node is not null; node = node.Parent)
        {
            if (ElementRef.TryOf(node, out ElementRef? target) && _losses.TryGetValue(target.WithRange(null).ToString(), out SortedSet<string>? found))
            {
                codes.UnionWith(found);
            }
        }

        if (_losses.TryGetValue(string.Empty, out SortedSet<string>? deck))
        {
            codes.UnionWith(deck);
        }

        string[] explaining = _explains.GetValueOrDefault(aspect, []);
        _ = codes.RemoveWhere(code => !explaining.Contains(code) && !_replaced.Contains(code));
        return codes.Count == 0 ? null : string.Join(' ', codes);
    }

    private static string Sections(Presentation presentation)
    {
        return string.Join("; ", presentation.Sections.Select(static section => section.Name + ": " + string.Join(',', section.Slides.Select(static slide => Count(slide.Index)))));
    }

    private static string LayoutOf(SlideMaster[] masters, Slide slide)
    {
        return slide.Layout is { Master: { } master } layout ? Count(Array.IndexOf(masters, master) + 1) + "/" + layout.Name : "none";
    }

    private static string NotesOf(Slide slide)
    {
        return slide.Notes?.NotesText is { } body ? AgentText.GetText(body) : string.Empty;
    }

    private static string TransitionOf(Slide slide)
    {
        // No transition and a cut that is not through black look the same: the next slide is there.
        return slide.Transition is not { } transition ? string.Empty
            : transition is { Kind: TransitionKind.None } or { Kind: TransitionKind.Cut, Options: ThroughBlackOptions { ThroughBlack: false } } ? transition.AdvanceAfter.ToString() ?? string.Empty
            : transition.Kind + " " + transition.AdvanceAfter;
    }

    private static string EffectsOf(Slide slide)
    {
        return slide.Timing is { HasRoot: true } timing ? Count(timing.MainSequence.Effects.Count) : "0";
    }

    private static string ActionOf(Hyperlink? action)
    {
        return action is null ? string.Empty : action.ActionType + " " + action.Url + " " + (action.TargetSlide is { } slide ? Count(slide.Index) : string.Empty);
    }

    private static string GeometryOf(Shape shape)
    {
        ShapeGeometry? geometry = shape switch
        {
            VectorShape auto => auto.GetEffectiveGeometry().Value,
            Connector connector => connector.GetEffectiveGeometry().Value,
            _ => null,
        };
        return geometry switch
        {
            null => string.Empty,
            // The two are the same straight line.
            PresetGeometry { Preset: PresetShape.Line } => nameof(PresetShape.StraightConnector1),
            PresetGeometry preset => preset.Preset.ToString(),
            _ => "custom",
        };
    }

    private static string FillOf(Shape shape)
    {
        return shape is VectorShape ? shape.GetEffectiveFormat().Fill.Value?.GetType().Name ?? string.Empty : string.Empty;
    }

    private static string TextOf(Shape shape)
    {
        if (shape is not VectorShape { TextBody: { } body })
        {
            return string.Empty;
        }

        // The text that a field had when it was shown last is not content: every program computes it again (ECMA-376 Part 1, 21.1.2.2.4). What the field shows is.
        bool isField = shape.Placeholder?.Type is PlaceholderRole.DateTime or PlaceholderRole.SlideNumber;
        body = body.Clone();
        foreach (TextField field in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>())
        {
            if (isField || field.Type.Kind is FieldKind.DateTime or FieldKind.SlideNumber)
            {
                field.CachedText = isField ? "(field)" : "(" + field.Type.Kind + ")";
            }
        }

        return AgentText.GetText(body);
    }

    private static long[] GridOf(Table table)
    {
        return [.. table.Columns.Select(static column => column.Width.Emu), .. table.Rows.Select(static row => row.Height.Emu)];
    }

    private static string TextOf(Table table)
    {
        return string.Join('|', table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody is { } body ? AgentText.GetText(body) : string.Empty));
    }

    private static string ChartOf(Chart chart)
    {
        return chart.IsReadable
            ? chart.Type + " " + string.Join(';', chart.Series.Select(static series => series.GetEffectiveName() + "=" + Count(series.Values.PointCount)))
            : "unreadable";
    }

    private static string Count(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Show(params long[] values)
    {
        return string.Join(' ', values.Select(static value => value.ToString(CultureInfo.InvariantCulture)));
    }
}
