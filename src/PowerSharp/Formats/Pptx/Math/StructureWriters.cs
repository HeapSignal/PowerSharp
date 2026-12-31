// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Text;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// Writes the structures of Office Math (spec 19 section 5.2, SR-MTH-010, SR-MTH-020 to SR-MTH-037, T19.03.01): the property element with the declared properties in the order of the schema, then the
/// arguments.
/// </summary>
/// <remarks>
/// <b><c>m:mcs</c>.</b> The columns of a matrix are written as runs of columns with the same declared alignment, whose counts sum to the number of columns (SR-MTH-031). A run without a declared alignment has
/// no <c>m:mcJc</c>.
/// </remarks>
internal static class StructureWriters
{
    /// <summary>Writes a structure.</summary>
    /// <param name="context">The services of the write.</param>
    /// <param name="node">The structure.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnreachableException"><paramref name="node"/> is not one of the structures of the model.</exception>
    internal static void Write(MathWriteContext context, EquationNode node)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(node);
        switch (node)
        {
            case EquationAccent accent:
                WriteAccent(context, accent);
                break;
            case EquationBar bar:
                WriteBar(context, bar);
                break;
            case EquationBorderBox borderBox:
                WriteBorderBox(context, borderBox);
                break;
            case EquationBox box:
                WriteBox(context, box);
                break;
            case EquationDelimiter delimiter:
                WriteDelimiter(context, delimiter);
                break;
            case EquationRows array:
                WriteEquationArray(context, array);
                break;
            case EquationFraction fraction:
                WriteFraction(context, fraction);
                break;
            case EquationFunction function:
                WritePlain(context, "func", function, ("fName", function.Name), ("e", function.Base));
                break;
            case EquationGroupCharacter group:
                WriteGroupCharacter(context, group);
                break;
            case EquationLowerLimit limit:
                WritePlain(context, "limLow", limit, ("e", limit.Base), ("lim", limit.Limit));
                break;
            case EquationUpperLimit limit:
                WritePlain(context, "limUpp", limit, ("e", limit.Base), ("lim", limit.Limit));
                break;
            case EquationMatrix matrix:
                WriteMatrix(context, matrix);
                break;
            case EquationNary nary:
                WriteNary(context, nary);
                break;
            case EquationPhantom phantom:
                WritePhantom(context, phantom);
                break;
            case EquationRadical radical:
                WriteRadical(context, radical);
                break;
            case EquationPreSubSuperscript scripts:
                WritePlain(context, "sPre", scripts, ("sub", scripts.Subscript), ("sup", scripts.Superscript), ("e", scripts.Base));
                break;
            case EquationSubscript script:
                WritePlain(context, "sSub", script, ("e", script.Base), ("sub", script.Subscript));
                break;
            case EquationSuperscript script:
                WritePlain(context, "sSup", script, ("e", script.Base), ("sup", script.Superscript));
                break;
            case EquationSubSuperscript scripts:
                WriteSubSuperscript(context, scripts);
                break;
            default:
                throw new UnreachableException("No writer for " + node.GetType().Name + ".");
        }
    }

    private static void WriteAccent(MathWriteContext context, EquationAccent accent)
    {
        context.Start("acc", accent);
        var properties = new MathPropertyElement(context, "accPr", accent);
        properties.Value("chr", accent.Character);
        Finish(context, properties, accent, ("e", accent.Base));
    }

    private static void WriteBar(MathWriteContext context, EquationBar bar)
    {
        context.Start("bar", bar);
        var properties = new MathPropertyElement(context, "barPr", bar);
        properties.Value("pos", bar.PositionToken);
        Finish(context, properties, bar, ("e", bar.Base));
    }

    private static void WriteBorderBox(MathWriteContext context, EquationBorderBox box)
    {
        context.Start("borderBox", box);
        var properties = new MathPropertyElement(context, "borderBoxPr", box);
        properties.Flag("hideTop", box.HideTop);
        properties.Flag("hideBot", box.HideBottom);
        properties.Flag("hideLeft", box.HideLeft);
        properties.Flag("hideRight", box.HideRight);
        properties.Flag("strikeH", box.StrikeHorizontal);
        properties.Flag("strikeV", box.StrikeVertical);
        properties.Flag("strikeBLTR", box.StrikeBottomLeftToTopRight);
        properties.Flag("strikeTLBR", box.StrikeTopLeftToBottomRight);
        Finish(context, properties, box, ("e", box.Base));
    }

    private static void WriteBox(MathWriteContext context, EquationBox box)
    {
        context.Start("box", box);
        var properties = new MathPropertyElement(context, "boxPr", box);
        properties.Flag("opEmu", box.ActsAsOperator);
        properties.Flag("noBreak", box.NoBreak);
        properties.Flag("diff", box.Differential);
        properties.Break(box.Break);
        properties.Flag("aln", box.IsAlignmentPoint);
        Finish(context, properties, box, ("e", box.Base));
    }

    private static void WriteDelimiter(MathWriteContext context, EquationDelimiter delimiter)
    {
        context.Start("d", delimiter);
        var properties = new MathPropertyElement(context, "dPr", delimiter);
        properties.Value("begChr", delimiter.BeginCharacter);
        properties.Value("sepChr", delimiter.SeparatorSign);
        properties.Value("endChr", delimiter.EndCharacter);
        properties.Flag("grow", delimiter.Grow);
        properties.Value("shp", delimiter.ShapeToken);
        FinishRepeated(context, properties, delimiter, delimiter.Arguments);
    }

    private static void WriteEquationArray(MathWriteContext context, EquationRows array)
    {
        context.Start("eqArr", array);
        var properties = new MathPropertyElement(context, "eqArrPr", array);
        properties.Value("baseJc", array.BaseJustificationToken);
        properties.Flag("maxDist", array.MaximumDistribution);
        properties.Flag("objDist", array.ObjectDistribution);
        properties.Value("rSpRule", array.RowSpacingRuleToken);
        properties.Number("rSp", array.RowSpacing);
        FinishRepeated(context, properties, array, array.Rows);
    }

    private static void WriteFraction(MathWriteContext context, EquationFraction fraction)
    {
        context.Start("f", fraction);
        var properties = new MathPropertyElement(context, "fPr", fraction);
        properties.Value("type", fraction.KindToken);
        Finish(context, properties, fraction, ("num", fraction.Numerator), ("den", fraction.Denominator));
    }

    private static void WriteGroupCharacter(MathWriteContext context, EquationGroupCharacter group)
    {
        context.Start("groupChr", group);
        var properties = new MathPropertyElement(context, "groupChrPr", group);
        properties.Value("chr", group.Character);
        properties.Value("pos", group.PositionToken);
        properties.Value("vertJc", group.VerticalJustificationToken);
        Finish(context, properties, group, ("e", group.Base));
    }

    private static void WriteNary(MathWriteContext context, EquationNary nary)
    {
        context.Start("nary", nary);
        var properties = new MathPropertyElement(context, "naryPr", nary);
        properties.Value("chr", nary.Operator);
        properties.Value("limLoc", nary.LimitLocationToken);
        properties.Flag("grow", nary.Grow);
        properties.Flag("subHide", nary.HideSubscript);
        properties.Flag("supHide", nary.HideSuperscript);
        Finish(context, properties, nary, ("sub", nary.Subscript), ("sup", nary.Superscript), ("e", nary.Base));
    }

    private static void WritePhantom(MathWriteContext context, EquationPhantom phantom)
    {
        context.Start("phant", phantom);
        var properties = new MathPropertyElement(context, "phantPr", phantom);
        properties.Flag("show", phantom.Show);
        properties.Flag("zeroWid", phantom.ZeroWidth);
        properties.Flag("zeroAsc", phantom.ZeroAscent);
        properties.Flag("zeroDesc", phantom.ZeroDescent);
        properties.Flag("transp", phantom.Transparent);
        Finish(context, properties, phantom, ("e", phantom.Base));
    }

    private static void WriteRadical(MathWriteContext context, EquationRadical radical)
    {
        context.Start("rad", radical);
        var properties = new MathPropertyElement(context, "radPr", radical);
        properties.Flag("degHide", radical.HideDegree);
        Finish(context, properties, radical, ("deg", radical.Degree), ("e", radical.Base));
    }

    private static void WriteSubSuperscript(MathWriteContext context, EquationSubSuperscript scripts)
    {
        context.Start("sSubSup", scripts);
        var properties = new MathPropertyElement(context, "sSubSupPr", scripts);
        properties.Flag("alnScr", scripts.AlignScripts);
        Finish(context, properties, scripts, ("e", scripts.Base), ("sub", scripts.Subscript), ("sup", scripts.Superscript));
    }

    // A structure whose property element holds only m:ctrlPr: func, limLow, limUpp, sPre, sSub, sSup.
    private static void WritePlain(MathWriteContext context, string localName, EquationNode node, params ReadOnlySpan<(string Name, EquationArgument Argument)> arguments)
    {
        context.Start(localName, node);
        Finish(context, new MathPropertyElement(context, localName + "Pr", node), node, arguments);
    }

    // Ends the property element, writes the arguments with what the structure keeps between them, and ends the structure.
    private static void Finish(MathWriteContext context, MathPropertyElement properties, EquationNode node, params ReadOnlySpan<(string Name, EquationArgument Argument)> arguments)
    {
        properties.Finish(node, node.ControlPropertiesOrNull);
        TextWriteSupport.ChildGaps gaps = context.Gaps(node);
        foreach ((string name, EquationArgument argument) in arguments)
        {
            gaps.BeforeChild();
            MathWriter.WriteArgument(context, name, argument);
            gaps.ChildWritten();
        }

        gaps.Finish();
        context.End();
    }

    private static void FinishRepeated(MathWriteContext context, MathPropertyElement properties, EquationNode node, IReadOnlyList<EquationArgument> arguments)
    {
        properties.Finish(node, node.ControlPropertiesOrNull);
        TextWriteSupport.ChildGaps gaps = context.Gaps(node);
        foreach (EquationArgument argument in arguments)
        {
            gaps.BeforeChild();
            MathWriter.WriteArgument(context, "e", argument);
            gaps.ChildWritten();
        }

        gaps.Finish();
        context.End();
    }

    // m:m (CT_M). The reader anchors what it keeps to the cells: in front of the first cell of a row for what stood in front of the row, and behind a cell for what followed it in the row.
    private static void WriteMatrix(MathWriteContext context, EquationMatrix matrix)
    {
        context.Start("m", matrix);
        var properties = new MathPropertyElement(context, "mPr", matrix);
        properties.Value("baseJc", matrix.BaseJustificationToken);
        properties.Flag("plcHide", matrix.HidePlaceholders);
        properties.Value("rSpRule", matrix.RowSpacingRuleToken);
        properties.Value("cGpRule", matrix.ColumnGapRuleToken);
        properties.Number("rSp", matrix.RowSpacing);
        properties.Number("cSp", matrix.MinColumnWidth);
        properties.Number("cGp", matrix.ColumnGap);
        properties.Open();
        WriteColumns(context, matrix);
        properties.Finish(matrix, matrix.ControlPropertiesOrNull);
        int cell = 0;
        for (int row = 0; row < matrix.RowCount; row++)
        {
            WriteKept(context, matrix, PreservedAnchorKind.BeforeChild, cell);
            context.StartIn("mr", matrix, row, andLater: row == matrix.RowCount - 1);
            for (int column = 0; column < matrix.ColumnCount; column++, cell++)
            {
                if (column > 0)
                {
                    WriteKept(context, matrix, PreservedAnchorKind.BeforeChild, cell);
                }

                MathWriter.WriteArgument(context, "e", matrix[row, column]);
                WriteKept(context, matrix, PreservedAnchorKind.AfterChild, cell);
            }

            context.End();
        }

        WriteKept(context, matrix, PreservedAnchorKind.BeforeChild, cell, andLater: true);
        WriteKept(context, matrix, PreservedAnchorKind.AfterChild, cell, andLater: true);
        context.End();
    }

    private static void WriteKept(MathWriteContext context, EquationMatrix matrix, PreservedAnchorKind kind, int cell, bool andLater = false)
    {
        if (context.Emitter is null || matrix.PreservedOrNull is not { } content)
        {
            return;
        }

        foreach (PreservedPayload payload in content)
        {
            PreservedAnchor anchor = payload.Anchor;
            if (anchor.Kind == kind && (anchor.ChildIndex == cell || (andLater && anchor.ChildIndex > cell)))
            {
                context.WritePayload(payload);
            }
        }
    }

    // m:mcs (CT_MCS): one m:mc for each run of columns with the same declared alignment.
    private static void WriteColumns(MathWriteContext context, EquationMatrix matrix)
    {
        context.StartIn("mcs", matrix);
        int entry = 0;
        for (int column = 0; column < matrix.ColumnCount; entry++)
        {
            string? alignment = matrix.GetColumnAlignmentToken(column);
            int count = 1;

            // ST_Integer255 is the type of m:count.
            while (count < 255 && column + count < matrix.ColumnCount && string.Equals(matrix.GetColumnAlignmentToken(column + count), alignment, StringComparison.Ordinal))
            {
                count++;
            }

            bool isLast = column + count == matrix.ColumnCount;
            context.StartIn("mc", matrix, entry, isLast);
            var properties = new MathPropertyElement(context, "mcPr", matrix, entry, isLast);
            properties.Value("count", count.ToString(CultureInfo.InvariantCulture));
            properties.Value("mcJc", alignment);
            properties.Close();
            context.End();
            column += count;
        }

        context.End();
    }
}
