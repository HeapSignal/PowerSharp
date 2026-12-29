// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Conformance.Import;

/// <summary>The paragraphs of the shapes and tables of a slide in the order of the shapes, with the values that its fields show.</summary>
internal static class SlideTextParts
{
    /// <summary>Lists the paragraphs of a slide that have text. Equations are left out: their text in the model is LaTeX.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="fields">What the fields show.</param>
    /// <returns>The texts.</returns>
    public static IEnumerable<string> Paragraphs(Slide slide, FieldContext fields)
    {
        return Bodies(slide.Shapes.Shapes)
            .SelectMany(static body => body.Paragraphs)
            .Where(static paragraph => !paragraph.Items.Any(static item => item is EquationItem))
            .Select(paragraph => paragraph.Items.Any(static item => item is TextField)
                ? string.Concat(paragraph.Items.Select(item => item is TextField field ? field.Evaluate(fields) : (item as Run)?.Text))
                : paragraph.Text)
            .Where(static text => !string.IsNullOrWhiteSpace(text));
    }

    private static IEnumerable<TextBody> Bodies(IEnumerable<Shape> shapes)
    {
        foreach (Shape shape in shapes.Where(static shape => !shape.IsHidden))
        {
            switch (shape)
            {
                case ShapeGroup group:
                    foreach (TextBody body in Bodies(group.Shapes))
                    {
                        yield return body;
                    }

                    break;
                case Table table:
                    foreach (TextBody body in table.Rows.SelectMany(static row => row.Cells).Where(static cell => ReferenceEquals(cell.MergeOrigin, cell)).Select(static cell => cell.TextBody).OfType<TextBody>())
                    {
                        yield return body;
                    }

                    break;
                case VectorShape { TextBody: { } own }:
                    yield return own;
                    break;
            }
        }
    }
}
