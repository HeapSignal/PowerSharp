// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>What the brand rules look at: the visible shapes of a slide and the runs of their text, table cells included.</summary>
internal static class BrandContent
{
    // In paint order, group members included, hidden shapes and their members left out.
    internal static IEnumerable<Shape> Shapes(Slide slide)
    {
        var pending = new Stack<Shape>();
        Push(pending, slide.Shapes.Shapes);
        while (pending.Count > 0)
        {
            Shape shape = pending.Pop();
            if (shape.IsHidden)
            {
                continue;
            }

            if (shape is ShapeGroup group)
            {
                Push(pending, group.Shapes);
            }

            yield return shape;
        }
    }

    /// <summary>Gets the shapes of <see cref="Shapes(Slide)"/>, which a run lists once for all its rules.</summary>
    /// <param name="context">The context of a rule.</param>
    /// <param name="slide">A slide of the presentation.</param>
    internal static Shape[] Shapes(LintContext context, Slide slide)
    {
        return context.Lists.Get(slide, LintShapeList.Visible, static slide => [.. Shapes(slide)]);
    }

    // Whether the shape's locks forbid moving it.
    internal static bool IsPositionLocked(Shape shape)
    {
        return (shape.Locks & ShapeLockFlags.Move) != 0;
    }

    // The runs and fields that have text, with the ref that a finding about them names: their own, else that of the shape.
    internal static IEnumerable<(string Text, EffectiveRunProperties Properties, ElementRef Ref, InlineItem Item)> Text(Shape shape, ElementRef shapeRef)
    {
        foreach ((string text, InlineItem item) in Items(shape))
        {
            yield return (text, EffectiveOf(item), RefOf(item, shapeRef), item);
        }
    }

    /// <summary>Gets the runs and fields of a shape that have text.</summary>
    /// <param name="shape">The shape.</param>
    internal static IEnumerable<(string Text, InlineItem Item)> Items(Shape shape)
    {
        foreach (TextBody body in ContentRules.Bodies(shape))
        {
            foreach (Paragraph paragraph in body.ParagraphNodes)
            {
                foreach (InlineItem item in paragraph.ItemNodes)
                {
                    string? text = (item as Run)?.Text ?? (item as TextField)?.CachedText;
                    if (!string.IsNullOrEmpty(text))
                    {
                        yield return (text, item);
                    }
                }
            }
        }
    }

    /// <summary>Gets the effective properties of a run or field of <see cref="Items"/>.</summary>
    /// <param name="item">The run or field.</param>
    internal static EffectiveRunProperties EffectiveOf(InlineItem item)
    {
        return item is Run run ? run.GetEffective() : ((TextField)item).GetEffective();
    }

    /// <summary>Gets the ref that a finding about a run or field names: its own, else that of the shape.</summary>
    /// <param name="item">The run or field.</param>
    /// <param name="shapeRef">The ref of the shape.</param>
    internal static ElementRef RefOf(InlineItem item, ElementRef shapeRef)
    {
        return ElementRef.TryOf(item, out ElementRef? reference) ? reference : shapeRef;
    }

    private static void Push(Stack<Shape> pending, ShapeList shapes)
    {
        var list = new List<Shape>(shapes);
        for (int i = list.Count - 1; i >= 0; i--)
        {
            pending.Push(list[i]);
        }
    }
}
