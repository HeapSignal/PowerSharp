// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Equations;

/// <summary>
/// Builds the equation model from presentation MathML (T19.10.02, FR-MTH-144), the mapping of chapter 19 section 6.5.1 in reverse,
/// also for MathML that another tool wrote. Content MathML is left out with a warning (T19.10.03, FR-MTH-145). The work is linear in
/// the elements, and the recursion is bounded by the depth limit of the reader.
/// </summary>
internal sealed class MathMLImporter
{
    private const string ApplyFunction = "\u2061";

    private readonly string _input;
    private readonly DiagnosticsReporter? _reporter;
    private readonly List<(string Feature, string Action, int Count)> _losses = [];
    private int _nodes;
    private int _depth;

    private MathMLImporter(string input, DiagnosticsReporter? reporter)
    {
        _input = input;
        _reporter = reporter;
    }

    /// <summary>Reads MathML into a zone, or into a paragraph for <c>display="block"</c>.</summary>
    public static MathContent Import(
        string mathml,
        int maxLength,
        out IReadOnlyList<(string Feature, string Action, int Count)> losses,
        DiagnosticsReporter? reporter = null)
    {
        MathMLElement math = MathMLReader.Read(mathml, maxLength, reporter);
        var importer = new MathMLImporter(mathml, reporter);
        MathContent content;
        try
        {
            content = importer.Root(math);
        }
        catch (InvalidOperationException error) when (error.Message.Contains("MathMaxNestingDepth", StringComparison.Ordinal))
        {
            // One element can give two levels (munderover), which the model refuses itself.
            importer.Limit("the equation nests deeper than the limit (MathMaxNestingDepth)");
            throw;
        }
        losses = importer._losses;
        return content;
    }

    private MathContent Root(MathMLElement math)
    {
        var environment = new Environment(null);
        List<MathMLElement> children = Presentation(math.Children);
        bool block = math.Attribute("display") == "block" || math.Attribute("mode") == "display";
        if (!block)
        {
            var zone = new EquationZone();
            AddTo(zone, Sequence(children, environment));
            return zone;
        }

        var paragraph = new EquationParagraph();
        List<MathMLElement> unwrapped = children;
        while (unwrapped is [{ Name: "mrow" } only])
        {
            unwrapped = Presentation(only.Children);
        }

        // Several zones of display math are written as a table of one column whose cells are aligned as the paragraph is.
        if (unwrapped is [{ Name: "mtable" } table] && IsZoneTable(table, out EquationJustification? justification))
        {
            List<MathMLElement> rows = Presentation(table.Children);
            paragraph.Justification = justification;
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0)
                {
                    paragraph.AddZone(new EquationZone());
                }

                AddTo(paragraph.Zones[i], Sequence(Presentation(Presentation(rows[i].Children)[0].Children), environment));
            }

            return paragraph;
        }

        string? style = math.Attribute("style");
        if (style == "text-align:left")
        {
            paragraph.Justification = EquationJustification.Left;
        }
        else if (style == "text-align:right")
        {
            paragraph.Justification = EquationJustification.Right;
        }

        AddTo(paragraph.Zones[0], Sequence(children, environment));
        return paragraph;
    }

    private static bool IsZoneTable(MathMLElement table, out EquationJustification? justification)
    {
        justification = null;
        List<MathMLElement> rows = Presentation(table.Children);
        if (rows.Count < 2)
        {
            return false;
        }

        string? first = null;
        foreach (MathMLElement row in rows)
        {
            if (row.Name != "mtr" || Presentation(row.Children) is not [{ Name: "mtd" } cell])
            {
                return false;
            }

            string? style = cell.Attribute("style");
            if (style is not ("text-align:left" or "text-align:center" or "text-align:right") || (first is not null && first != style))
            {
                return false;
            }

            first = style;
        }

        justification = first switch
        {
            "text-align:left" => EquationJustification.Left,
            "text-align:right" => EquationJustification.Right,
            _ => null,
        };
        return true;
    }

    // ------------------------------------------------------------------ elements that are not presentation

    private static bool IsContent(string name)
    {
        return name is "apply" or "ci" or "cn" or "csymbol" or "bind" or "bvar" or "cs" or "cbytes" or "cerror" or "share" or "set"
            or "list" or "vector" or "matrix" or "matrixrow" or "lambda" or "interval" or "piecewise" or "reln" or "fn" or "declare";
    }

    // The children that are presentation MathML: semantics gives its first child, annotations and content markup give nothing.
    private static List<MathMLElement> Presentation(List<MathMLElement> children)
    {
        var result = new List<MathMLElement>(children.Count);
        foreach (MathMLElement child in children)
        {
            MathMLElement current = child;
            while (current.Name == "semantics" && current.Children.Count > 0)
            {
                current = current.Children[0];
            }

            if (current.Name is not ("annotation" or "annotation-xml" or "semantics"))
            {
                result.Add(current);
            }
        }

        return result;
    }

    private void Loss(string feature, string action)
    {
        for (int i = 0; i < _losses.Count; i++)
        {
            if (_losses[i].Feature == feature && _losses[i].Action == action)
            {
                _losses[i] = (feature, action, _losses[i].Count + 1);
                return;
            }
        }

        _losses.Add((feature, action, 1));
    }

    private void Limit(string reason)
    {
        MathParseException.Throw(_reporter, LatexErrorCodes.Limit, _input, 0, 0, "an equation over a limit", null, reason, format: "MathML");
    }

    private T Count<T>(T node)
    {
        if (++_nodes > MathLimits.MaxNodesPerItem)
        {
            Limit("the equation has more than " + MathLimits.MaxNodesPerItem.ToString(CultureInfo.InvariantCulture) + " nodes (MathMaxNodesPerItem)");
        }

        return node;
    }

    // ------------------------------------------------------------------ sequences

    private static void AddTo(EquationZone zone, List<EquationNode> nodes)
    {
        foreach (EquationNode node in nodes)
        {
            zone.Add(node);
        }
    }

    private static void Fill(EquationArgument argument, List<EquationNode> nodes)
    {
        foreach (EquationNode node in nodes)
        {
            argument.Add(node);
        }
    }

    private List<EquationNode> Argument(MathMLElement? element, Environment environment)
    {
        var nodes = new List<EquationNode>();
        if (element is null)
        {
            return nodes;
        }

        if (element.Name is "mrow" && !IsStructureRow(element))
        {
            return Sequence(Presentation(element.Children), environment);
        }

        return Sequence([element], environment);
    }

    // A row that is more than its content: delimiters, a border drawn by style.
    private static bool IsStructureRow(MathMLElement row)
    {
        List<MathMLElement> children = Presentation(row.Children);
        return row.Attribute("style") is not null || IsEnclosed(children, out _, out _);
    }

    private List<EquationNode> Sequence(List<MathMLElement> elements, Environment environment)
    {
        var output = new List<EquationNode>();
        var pending = new StringBuilder();
        RunStyle pendingStyle = default;
        bool hasPending = false;

        void Flush()
        {
            if (hasPending)
            {
                output.Add(NewRun(pending.ToString(), pendingStyle));
                pending.Clear();
                hasPending = false;
            }
        }

        void Text(string text, RunStyle style)
        {
            if (text.Length == 0)
            {
                return;
            }

            if (hasPending && pendingStyle != style)
            {
                Flush();
            }

            pending.Append(text);
            pendingStyle = style;
            hasPending = true;
        }

        for (int i = 0; i < elements.Count; i++)
        {
            MathMLElement element = elements[i];

            // f, function application, argument.
            if (i + 2 < elements.Count && elements[i + 1].Name == "mo" && TokenText(elements[i + 1]) == ApplyFunction)
            {
                Flush();
                EquationFunction function = Count(new EquationFunction());
                Enter();
                Fill(function.Name, Argument(element, environment));
                MathFunctionNameStyle.Declare(function.Name);
                Fill(function.Base, Argument(elements[i + 2], environment));
                _depth--;
                output.Add(function);
                i += 2;
                continue;
            }

            if (IsLargeOperatorHead(element, out MathMLElement? op, out MathMLElement? lower, out MathMLElement? upper, out bool underOver))
            {
                Flush();
                output.Add(Nary(op!, lower, upper, underOver, i + 1 < elements.Count ? elements[++i] : null, environment));
                continue;
            }

            switch (element.Name)
            {
                case "mi":
                case "mn":
                case "mo":
                    (string token, RunStyle style) = Token(element, environment);
                    if (element.Name == "mo" && token is "\u2061" or "\u2062" or "\u2063" or "\u2064")
                    {
                        break;
                    }

                    Text(token, style);
                    break;
                case "mtext":
                    Text(element.Text.ToString().ReplaceLineEndings(" "), Variant(element, environment) with { Normal = true });
                    break;
                case "ms":
                    Text(
                        (element.Attribute("lquote") ?? "\"") + Collapse(element.Text.ToString()) + (element.Attribute("rquote") ?? "\""),
                        Variant(element, environment) with { Normal = true });
                    break;
                case "mspace":
                    Text(SpaceOf(element.Attribute("width")), default);
                    break;
                case "mrow":
                    if (IsStructureRow(element))
                    {
                        Flush();
                        AddStructure(output, element, environment);
                    }
                    else
                    {
                        Flush();
                        output.AddRange(Sequence(Presentation(element.Children), environment));
                    }

                    break;
                case "mstyle":
                    Flush();
                    if (element.Attribute("mathcolor") is not null || element.Attribute("color") is not null)
                    {
                        Loss("colour", "the colour of mstyle was dropped");
                    }

                    output.AddRange(Sequence(Presentation(element.Children), new Environment(element.Attribute("mathvariant") ?? environment.Variant)));
                    break;
                case "math" or "merror" or "maction" or "mtd" or "mtr" or "maligngroup" or "malignmark" or "none" or "mprescripts":
                    if (element.Name is "merror" or "maction")
                    {
                        Loss("unsupported element", "the element " + element.Name + " was kept as its content");
                    }

                    Flush();
                    output.AddRange(Sequence(Presentation(element.Children), environment));
                    break;
                default:
                    Flush();
                    AddStructure(output, element, environment);
                    break;
            }
        }

        Flush();
        return output;
    }

    private void Enter()
    {
        if (++_depth > MathLimits.MaxNestingDepth)
        {
            Limit("the equation nests deeper than " + MathLimits.MaxNestingDepth.ToString(CultureInfo.InvariantCulture) + " levels (MathMaxNestingDepth)");
        }
    }

    private void AddStructure(List<EquationNode> output, MathMLElement element, Environment environment)
    {
        Enter();
        List<MathMLElement> children = Presentation(element.Children);
        MathMLElement? Child(int index)
        {
            return index < children.Count ? children[index] : null;
        }

        switch (element.Name)
        {
            case "mrow":
                Row(output, element, children, environment);
                break;
            case "mfenced":
                output.Add(Fenced(element, children, environment));
                break;
            case "mfrac":
                EquationFraction fraction = Count(new EquationFraction());
                string? thickness = element.Attribute("linethickness");
                if (thickness is not null && thickness.TrimEnd('e', 'm', 'x', 'p', 't', '%') is "0" or "0.0")
                {
                    fraction.Kind = EquationFractionKind.NoBar;
                }
                else if (element.Attribute("bevelled") == "true")
                {
                    fraction.Kind = EquationFractionKind.Skewed;
                }

                Fill(fraction.Numerator, Argument(Child(0), environment));
                Fill(fraction.Denominator, Argument(Child(1), environment));
                output.Add(fraction);
                break;
            case "msqrt":
                EquationRadical root = Count(new EquationRadical { HideDegree = true });
                Fill(root.Base, Sequence(children, environment));
                output.Add(root);
                break;
            case "mroot":
                EquationRadical radical = Count(new EquationRadical());
                Fill(radical.Base, Argument(Child(0), environment));
                Fill(radical.Degree, Argument(Child(1), environment));
                output.Add(radical);
                break;
            case "msub":
                EquationSubscript sub = Count(new EquationSubscript());
                Fill(sub.Base, Argument(Child(0), environment));
                Fill(sub.Subscript, Argument(Child(1), environment));
                output.Add(sub);
                break;
            case "msup":
                EquationSuperscript sup = Count(new EquationSuperscript());
                Fill(sup.Base, Argument(Child(0), environment));
                Fill(sup.Superscript, Argument(Child(1), environment));
                output.Add(sup);
                break;
            case "msubsup":
                EquationSubSuperscript both = Count(new EquationSubSuperscript());
                Fill(both.Base, Argument(Child(0), environment));
                Fill(both.Subscript, Argument(Child(1), environment));
                Fill(both.Superscript, Argument(Child(2), environment));
                output.Add(both);
                break;
            case "mmultiscripts":
                Multiscripts(output, children, environment);
                break;
            case "mover":
            case "munder":
            case "munderover":
                Limits(output, element, children, environment);
                break;
            case "mtable":
                output.Add(Table(element, children, environment));
                break;
            case "mphantom":
                EquationPhantom phantom = Count(new EquationPhantom { Show = false });
                Fill(phantom.Base, Sequence(children, environment));
                output.Add(phantom);
                break;
            case "mpadded":
                Padded(output, element, children, environment);
                break;
            case "menclose":
                Enclose(output, element, children, environment);
                break;
            default:
                if (IsContent(element.Name))
                {
                    Loss("content MathML", "content markup was left out");
                }
                else
                {
                    Loss("unsupported element", "an element without a presentation form in the equation was kept as its content");
                    output.AddRange(Sequence(children, environment));
                }

                break;
        }

        _depth--;
    }

    // ------------------------------------------------------------------ rows and delimiters

    private static bool IsFence(MathMLElement element, bool opening)
    {
        if (element.Name != "mo" || element.Attribute("fence") == "false")
        {
            return false;
        }

        if (element.Attribute("fence") == "true")
        {
            return true;
        }

        // Without the attribute, the characters that the operator dictionary makes fences.
        return Side(element) == (opening ? 1 : -1);
    }

    // 1 for an opening character, -1 for a closing one, 0 for one that can be either, such as a bar.
    private static int Side(MathMLElement element)
    {
        return TokenText(element) switch
        {
            "(" or "[" or "{" or "\u27E8" or "\u230A" or "\u2308" => 1,
            ")" or "]" or "}" or "\u27E9" or "\u230B" or "\u2309" => -1,
            _ => 0,
        };
    }

    // Whether the fences at the ends of a row belong together, or one of them has no partner. In f(x) and (a)+(b) they do not enclose the row.
    private static bool IsEnclosed(List<MathMLElement> children, out bool opens, out bool closes)
    {
        opens = children.Count > 0 && IsFence(children[0], opening: true);
        closes = children.Count > (opens ? 1 : 0) && IsFence(children[^1], opening: false);
        if (!opens && !closes)
        {
            return false;
        }

        // Where the ends are marked as fences, characters without the mark are text.
        MathMLElement end = opens ? children[0] : children[^1];
        bool isMarked = end.Attribute("fence") == "true";
        int side = Side(end);
        int depth = 0;
        for (int i = opens ? 1 : 0; i < children.Count - (closes ? 1 : 0); i++)
        {
            MathMLElement child = children[i];
            if (child.Name != "mo" || child.Attribute("separator") == "true" || child.Attribute("fence") == "false" || (isMarked && child.Attribute("fence") != "true"))
            {
                continue;
            }

            if (side == 0 && TokenText(child) == TokenText(end))
            {
                return false;
            }

            depth += Side(child);
            if (depth < 0)
            {
                if (opens)
                {
                    return false;
                }

                depth = 0;
            }
        }

        // A fence that is still open inside belongs to the one at the end.
        return !closes || depth == 0;
    }

    private void Row(List<EquationNode> output, MathMLElement row, List<MathMLElement> children, Environment environment)
    {
        if (row.Attribute("style") is { } style && BorderOfStyle(style) is { } box)
        {
            Fill(box.Base, Sequence(children, environment));
            output.Add(box);
            return;
        }

        if (!IsEnclosed(children, out bool opens, out bool closes))
        {
            output.AddRange(Sequence(children, environment));
            return;
        }

        EquationDelimiter delimiter = Count(new EquationDelimiter
        {
            BeginCharacter = opens ? TokenText(children[0]) : string.Empty,
            EndCharacter = closes ? TokenText(children[^1]) : string.Empty,
        });
        MathMLElement fence = opens ? children[0] : children[^1];
        if (fence.Attribute("stretchy") == "false")
        {
            delimiter.Grow = false;
        }

        if (fence.Attribute("symmetric") == "false")
        {
            delimiter.Shape = EquationDelimiterShape.Match;
        }

        var segment = new List<MathMLElement>();
        EquationArgument argument = delimiter.Arguments[0];
        string? separator = null;
        for (int i = opens ? 1 : 0; i < children.Count - (closes ? 1 : 0); i++)
        {
            MathMLElement child = children[i];
            if (child.Name == "mo" && child.Attribute("separator") == "true")
            {
                separator ??= TokenText(child);
                Fill(argument, SegmentNodes(segment, environment));
                argument = delimiter.AddArgument();
                segment.Clear();
            }
            else
            {
                segment.Add(child);
            }
        }

        Fill(argument, SegmentNodes(segment, environment));
        if (separator is not null && separator != "|")
        {
            delimiter.SeparatorSign = separator;
        }

        output.Add(delimiter);
    }

    private List<EquationNode> SegmentNodes(List<MathMLElement> segment, Environment environment)
    {
        return segment is [var single] ? Argument(single, environment) : Sequence(segment, environment);
    }

    // mfenced of MathML 3: open "(", close ")" and separators "," unless said otherwise.
    private EquationDelimiter Fenced(MathMLElement element, List<MathMLElement> children, Environment environment)
    {
        EquationDelimiter delimiter = Count(new EquationDelimiter
        {
            BeginCharacter = element.Attribute("open")?.Trim() ?? "(",
            EndCharacter = element.Attribute("close")?.Trim() ?? ")",
        });
        string separators = string.Concat((element.Attribute("separators") ?? ",").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        for (int i = 0; i < children.Count; i++)
        {
            EquationArgument argument = i == 0 ? delimiter.Arguments[0] : delimiter.AddArgument();
            Fill(argument, Argument(children[i], environment));
        }

        if (children.Count > 1)
        {
            // One separator for all: the model has one.
            string separator = separators.Length == 0 ? string.Empty : separators[..(char.IsHighSurrogate(separators[0]) && separators.Length > 1 ? 2 : 1)];
            if (separator != "|")
            {
                delimiter.SeparatorSign = separator;
            }

            if (separators.Length > 1 && separators.AsSpan().IndexOfAnyExcept(separators[0]) >= 0)
            {
                Loss("separators", "only the first separator of mfenced was kept");
            }
        }

        return delimiter;
    }

    // ------------------------------------------------------------------ large operators

    private static bool IsLargeOperator(MathMLElement element)
    {
        if (element.Name != "mo")
        {
            return false;
        }

        string text = TokenText(element);
        if (text.Length == 0 || !Rune.TryGetRuneAt(text, 0, out Rune rune) || rune.Utf16SequenceLength != text.Length)
        {
            return false;
        }

        return element.Attribute("largeop") == "true" || MathClass.Get(rune.Value) == UnicodeMathClass.Large;
    }

    private static bool IsLargeOperatorHead(
        MathMLElement element,
        out MathMLElement? op,
        out MathMLElement? lower,
        out MathMLElement? upper,
        out bool underOver)
    {
        op = null;
        lower = null;
        upper = null;
        underOver = false;
        if (IsLargeOperator(element))
        {
            op = element;
            return true;
        }

        if (element.Name is not ("msub" or "msup" or "msubsup" or "munder" or "mover" or "munderover"))
        {
            return false;
        }

        List<MathMLElement> children = Presentation(element.Children);
        if (children.Count == 0 || !IsLargeOperator(children[0]) || element.Attribute("accent") == "true")
        {
            return false;
        }

        op = children[0];
        underOver = element.Name is "munder" or "mover" or "munderover";
        switch (element.Name)
        {
            case "msub" or "munder":
                lower = children.Count > 1 ? children[1] : null;
                break;
            case "msup" or "mover":
                upper = children.Count > 1 ? children[1] : null;
                break;
            default:
                lower = children.Count > 1 ? children[1] : null;
                upper = children.Count > 2 ? children[2] : null;
                break;
        }

        return true;
    }

    private EquationNary Nary(MathMLElement op, MathMLElement? lower, MathMLElement? upper, bool underOver, MathMLElement? body, Environment environment)
    {
        Enter();
        string character = TokenText(op);
        EquationNary nary = Count(new EquationNary { Operator = character });
        if (op.Attribute("stretchy") == "true")
        {
            nary.Grow = true;
        }

        if (lower is not null || upper is not null)
        {
            EquationLimitLocation location = underOver ? EquationLimitLocation.UnderOver : EquationLimitLocation.SubSuperscript;
            if (location != EquationNary.DefaultLimitLocation(character))
            {
                nary.LimitLocation = location;
            }
        }

        if (lower is null)
        {
            nary.HideSubscript = true;
        }
        else
        {
            Fill(nary.Subscript, Argument(lower, environment));
        }

        if (upper is null)
        {
            nary.HideSuperscript = true;
        }
        else
        {
            Fill(nary.Superscript, Argument(upper, environment));
        }

        Fill(nary.Base, Argument(body, environment));
        _depth--;
        return nary;
    }

    // ------------------------------------------------------------------ scripts and limits

    private void Multiscripts(List<EquationNode> output, List<MathMLElement> children, Environment environment)
    {
        if (children.Count == 0)
        {
            return;
        }

        int prescripts = children.FindIndex(static c => c.Name == "mprescripts");
        int postEnd = prescripts < 0 ? children.Count : prescripts;
        List<EquationNode> current = Argument(children[0], environment);
        int depth = _depth;
        for (int i = 1; i < postEnd; i += 2)
        {
            MathMLElement? subscript = children[i].Name == "none" ? null : children[i];
            MathMLElement? superscript = i + 1 < postEnd && children[i + 1].Name != "none" ? children[i + 1] : null;
            EquationNode? node = null;
            if (subscript is not null && superscript is not null)
            {
                EquationSubSuperscript both = Count(new EquationSubSuperscript());
                Fill(both.Base, current);
                Fill(both.Subscript, Argument(subscript, environment));
                Fill(both.Superscript, Argument(superscript, environment));
                node = both;
            }
            else if (subscript is not null)
            {
                EquationSubscript sub = Count(new EquationSubscript());
                Fill(sub.Base, current);
                Fill(sub.Subscript, Argument(subscript, environment));
                node = sub;
            }
            else if (superscript is not null)
            {
                EquationSuperscript sup = Count(new EquationSuperscript());
                Fill(sup.Base, current);
                Fill(sup.Superscript, Argument(superscript, environment));
                node = sup;
            }

            if (node is not null)
            {
                Enter();
                current = [node];
            }
        }

        if (prescripts >= 0 && prescripts + 1 < children.Count)
        {
            if (children.Count - prescripts - 1 > 2)
            {
                Loss("prescripts", "only the first pair of prescripts was kept");
            }

            EquationPreSubSuperscript pre = Count(new EquationPreSubSuperscript());
            Fill(pre.Base, current);
            if (children[prescripts + 1].Name != "none")
            {
                Fill(pre.Subscript, Argument(children[prescripts + 1], environment));
            }

            if (prescripts + 2 < children.Count && children[prescripts + 2].Name != "none")
            {
                Fill(pre.Superscript, Argument(children[prescripts + 2], environment));
            }

            current = [pre];
        }

        _depth = depth;
        output.AddRange(current);
    }

    private void Limits(List<EquationNode> output, MathMLElement element, List<MathMLElement> children, Environment environment)
    {
        MathMLElement? @base = children.Count > 0 ? children[0] : null;
        MathMLElement? second = children.Count > 1 ? children[1] : null;
        if (element.Name == "munderover")
        {
            EquationLowerLimit lower = Count(new EquationLowerLimit());
            Fill(lower.Base, Argument(@base, environment));
            Fill(lower.Limit, Argument(second, environment));
            EquationUpperLimit upper = Count(new EquationUpperLimit());
            upper.Base.Add(lower);
            Fill(upper.Limit, Argument(children.Count > 2 ? children[2] : null, environment));
            output.Add(upper);
            return;
        }

        bool over = element.Name == "mover";
        string mark = second is { Name: "mo" } ? TokenText(second) : string.Empty;
        if (mark.Length > 0 && Rune.TryGetRuneAt(mark, 0, out Rune rune) && rune.Utf16SequenceLength == mark.Length)
        {
            int code = rune.Value;
            if (over && code is 0x203E or 0x00AF && element.Attribute("accent") != "true")
            {
                EquationBar bar = Count(new EquationBar { Position = EquationVerticalPosition.Top });
                Fill(bar.Base, Argument(@base, environment));
                output.Add(bar);
                return;
            }

            if (!over && code is '_' or 0x0332 && element.Attribute("accentunder") != "true")
            {
                EquationBar bar = Count(new EquationBar());
                Fill(bar.Base, Argument(@base, environment));
                output.Add(bar);
                return;
            }

            if (code is 0x23DE or 0x23DF or 0x23B4 or 0x23B5 or 0x23DC or 0x23DD or 0x23E0 or 0x23E1 || (second!.Attribute("stretchy") == "true" && code is >= 0x2190 and <= 0x21FF))
            {
                // The defaults of the model: the character below, U+23DF.
                EquationGroupCharacter group = Count(new EquationGroupCharacter());
                if (code != 0x23DF)
                {
                    group.Character = mark;
                }

                if (over)
                {
                    group.Position = EquationVerticalPosition.Top;
                }

                Fill(group.Base, Argument(@base, environment));
                output.Add(group);
                return;
            }

            bool accent = element.Attribute(over ? "accent" : "accentunder") == "true"
                || code is (>= 0x0300 and <= 0x036F) or (>= 0x20D0 and <= 0x20FF) or 0x02C6 or 0x02C7 or 0x02DC or 0x02D9 or 0x00A8 or 0x00B4 or 0x02D8 or 0x02DA;
            if (accent && AccentForms.TryGet(code, out AccentForm form, over ? AccentPosition.Over : AccentPosition.Under))
            {
                EquationAccent node = Count(new EquationAccent { Character = char.ConvertFromUtf32(form.Combining) });
                Fill(node.Base, Argument(@base, environment));
                output.Add(node);
                return;
            }
        }

        if (over)
        {
            EquationUpperLimit upper = Count(new EquationUpperLimit());
            Fill(upper.Base, Argument(@base, environment));
            Fill(upper.Limit, Argument(second, environment));
            output.Add(upper);
        }
        else
        {
            EquationLowerLimit lower = Count(new EquationLowerLimit());
            Fill(lower.Base, Argument(@base, environment));
            Fill(lower.Limit, Argument(second, environment));
            output.Add(lower);
        }
    }

    // ------------------------------------------------------------------ tables

    private static string? CellAlignment(MathMLElement cell)
    {
        string? style = cell.Attribute("style");
        if (cell.Attribute("columnalign") is { } align)
        {
            return align;
        }

        return style is null ? null
            : style.Contains("text-align:left", StringComparison.Ordinal) ? "left"
            : style.Contains("text-align:right", StringComparison.Ordinal) ? "right"
            : null;
    }

    private EquationNode Table(MathMLElement table, List<MathMLElement> children, Environment environment)
    {
        var rows = new List<List<MathMLElement>>(children.Count);
        foreach (MathMLElement row in children)
        {
            List<MathMLElement> cells = Presentation(row.Children);
            if (row.Name == "mlabeledtr" && cells.Count > 0)
            {
                Loss("equation label", "the label of a row was left out");
                cells.RemoveAt(0);
            }

            rows.Add(row.Name is "mtr" or "mlabeledtr" ? cells : [row]);
        }

        int columns = 1;
        bool groups = false;
        bool pairs = rows.Count > 0;
        foreach (List<MathMLElement> cells in rows)
        {
            columns = Math.Max(columns, cells.Count);
            foreach (MathMLElement cell in cells)
            {
                groups |= Presentation(cell.Children) is [.. var inner] && inner.Exists(static c => c.Name is "maligngroup" or "malignmark");
                pairs &= cell.Attribute("style") is { } style && style.Contains("padding-", StringComparison.Ordinal) || cell.Attribute("columnspan") is not null;
            }
        }

        string? tableAlign = table.Attribute("columnalign");
        pairs |= tableAlign is "right left" || (tableAlign is not null && tableAlign.StartsWith("right left right left", StringComparison.Ordinal));
        if (groups || pairs)
        {
            return EquationArray(rows, environment);
        }

        if ((long)Math.Max(1, rows.Count) * columns > MathLimits.MaxMatrixCells)
        {
            Limit("the matrix has more than " + MathLimits.MaxMatrixCells.ToString(CultureInfo.InvariantCulture) + " cells (MathMaxMatrixCells)");
        }

        EquationMatrix matrix = Count(new EquationMatrix(Math.Max(1, rows.Count), columns));
        string[] aligns = tableAlign?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        for (int column = 0; column < columns; column++)
        {
            string? align = aligns.Length > 0 ? aligns[Math.Min(column, aligns.Length - 1)] : null;
            align ??= rows.Count > 0 && column < rows[0].Count ? CellAlignment(rows[0][column]) : null;
            if (align is "left" or "right")
            {
                matrix.SetColumnAlignment(column, align == "left" ? EquationHorizontalAlignment.Left : EquationHorizontalAlignment.Right);
            }
        }

        for (int row = 0; row < rows.Count; row++)
        {
            for (int column = 0; column < rows[row].Count; column++)
            {
                if (rows[row][column].Attribute("columnspan") is not null || rows[row][column].Attribute("rowspan") is not null)
                {
                    Loss("spanning cell", "the span of a matrix cell was dropped");
                }

                Fill(matrix[row, column], Sequence(Presentation(rows[row][column].Children), environment));
            }
        }

        return matrix;
    }

    // Each row is one line; the second and later of the parts start with an alignment point.
    private EquationRows EquationArray(List<List<MathMLElement>> rows, Environment environment)
    {
        EquationRows array = Count(new EquationRows());
        for (int r = 0; r < rows.Count; r++)
        {
            EquationArgument line = r < array.Rows.Count ? array.Rows[r] : array.InsertRow(r);
            var parts = new List<List<MathMLElement>>();
            var part = new List<MathMLElement>();
            bool isFirst = true;
            foreach (MathMLElement cell in rows[r])
            {
                // An empty cell in front counts as well: a row that begins at the alignment point.
                if (!isFirst)
                {
                    parts.Add(part);
                    part = [];
                }

                isFirst = false;
                foreach (MathMLElement child in Presentation(cell.Children))
                {
                    // A cell of the writer is a row of several nodes written bare; maligngroup and malignmark split.
                    if (child.Name is "maligngroup" or "malignmark")
                    {
                        if (part.Count > 0 || parts.Count > 0)
                        {
                            parts.Add(part);
                            part = [];
                        }
                        else
                        {
                            parts.Add([]);
                        }
                    }
                    else
                    {
                        part.Add(child);
                    }
                }
            }

            parts.Add(part);
            if (parts.Count > 1 && parts[0].Count == 0 && rows[r].Count == 1)
            {
                // A leading maligngroup starts the first part and is not a point.
                parts.RemoveAt(0);
            }

            for (int p = 0; p < parts.Count; p++)
            {
                List<EquationNode> nodes = Sequence(parts[p], environment);
                if (p > 0)
                {
                    if (nodes is not [EquationRun first, ..])
                    {
                        first = NewRun(string.Empty, default);
                        nodes.Insert(0, first);
                    }

                    first.Properties.IsAlignmentPoint = true;
                }

                Fill(line, nodes);
            }
        }

        return array;
    }

    // ------------------------------------------------------------------ phantoms and borders

    private static bool IsZero(string? length)
    {
        return length is not null && length.Trim().TrimEnd('e', 'm', 'x', 'p', 't', '%') is "0" or "0.0";
    }

    private void Padded(List<EquationNode> output, MathMLElement element, List<MathMLElement> children, Environment environment)
    {
        bool width = IsZero(element.Attribute("width"));
        bool height = IsZero(element.Attribute("height"));
        bool depth = IsZero(element.Attribute("depth"));
        if (!width && !height && !depth)
        {
            output.AddRange(Sequence(children, environment));
            return;
        }

        bool hidden = children is [{ Name: "mphantom" }];
        EquationPhantom phantom = Count(new EquationPhantom());
        if (hidden)
        {
            phantom.Show = false;
        }

        if (width)
        {
            phantom.ZeroWidth = true;
        }

        if (height)
        {
            phantom.ZeroAscent = true;
        }

        if (depth)
        {
            phantom.ZeroDescent = true;
        }

        Fill(phantom.Base, Sequence(hidden ? Presentation(children[0].Children) : children, environment));
        output.Add(phantom);
    }

    private void Enclose(List<EquationNode> output, MathMLElement element, List<MathMLElement> children, Environment environment)
    {
        string[] notations = (element.Attribute("notation") ?? "longdiv").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (Array.IndexOf(notations, "radical") >= 0)
        {
            EquationRadical root = Count(new EquationRadical { HideDegree = true });
            Fill(root.Base, Sequence(children, environment));
            output.Add(root);
            return;
        }

        bool top = false;
        bool bottom = false;
        bool left = false;
        bool right = false;
        var box = new EquationBorderBox();
        foreach (string notation in notations)
        {
            switch (notation)
            {
                case "box" or "roundedbox":
                    top = bottom = left = right = true;
                    break;
                case "top":
                    top = true;
                    break;
                case "bottom":
                    bottom = true;
                    break;
                case "left":
                    left = true;
                    break;
                case "right":
                    right = true;
                    break;
                case "actuarial":
                    top = right = true;
                    break;
                case "horizontalstrike":
                    box.StrikeHorizontal = true;
                    break;
                case "verticalstrike":
                    box.StrikeVertical = true;
                    break;
                case "updiagonalstrike":
                    box.StrikeBottomLeftToTopRight = true;
                    break;
                case "downdiagonalstrike":
                    box.StrikeTopLeftToBottomRight = true;
                    break;
                default:
                    Loss("enclosure notation", "a notation of menclose without a border box form was dropped");
                    break;
            }
        }

        Hide(box, top, bottom, left, right);
        Fill(box.Base, Sequence(children, environment));
        output.Add(Count(box));
    }

    private static void Hide(EquationBorderBox box, bool top, bool bottom, bool left, bool right)
    {
        if (!top)
        {
            box.HideTop = true;
        }

        if (!bottom)
        {
            box.HideBottom = true;
        }

        if (!left)
        {
            box.HideLeft = true;
        }

        if (!right)
        {
            box.HideRight = true;
        }
    }

    // The CSS with which the Core profile draws a border box (MathMLWriter.BorderBoxStyle).
    private EquationBorderBox? BorderOfStyle(string style)
    {
        bool all = style.Contains("border:", StringComparison.Ordinal);
        bool top = all || style.Contains("border-top:", StringComparison.Ordinal);
        bool bottom = all || style.Contains("border-bottom:", StringComparison.Ordinal);
        bool left = all || style.Contains("border-left:", StringComparison.Ordinal);
        bool right = all || style.Contains("border-right:", StringComparison.Ordinal);
        bool horizontal = style.Contains(") center/100% ", StringComparison.Ordinal);
        bool vertical = style.Contains(" 100% no-repeat", StringComparison.Ordinal) && !style.Contains("center/100% 100%", StringComparison.Ordinal);
        bool up = style.Contains("to bottom right", StringComparison.Ordinal);
        bool down = style.Contains("to top right", StringComparison.Ordinal);
        if (!(top || bottom || left || right || horizontal || vertical || up || down))
        {
            return null;
        }

        EquationBorderBox box = Count(new EquationBorderBox());
        Hide(box, top, bottom, left, right);
        if (horizontal)
        {
            box.StrikeHorizontal = true;
        }

        if (vertical)
        {
            box.StrikeVertical = true;
        }

        if (up)
        {
            box.StrikeBottomLeftToTopRight = true;
        }

        if (down)
        {
            box.StrikeTopLeftToBottomRight = true;
        }

        return box;
    }

    // ------------------------------------------------------------------ tokens

    // White space of a token is collapsed and trimmed, as MathML says.
    private static string Collapse(string text)
    {
        var result = new StringBuilder(text.Length);
        bool space = false;
        foreach (char c in text)
        {
            if (c is ' ' or '\t' or '\r' or '\n')
            {
                space = result.Length > 0;
                continue;
            }

            if (space)
            {
                result.Append(' ');
                space = false;
            }

            result.Append(c);
        }

        return result.ToString();
    }

    private static string TokenText(MathMLElement element)
    {
        return Collapse(element.Text.ToString());
    }

    private static RunStyle Variant(MathMLElement element, Environment environment)
    {
        return (element.Attribute("mathvariant") ?? environment.Variant) switch
        {
            "normal" => new RunStyle(MathStyle.Plain, null),
            "bold" => new RunStyle(MathStyle.Bold, null),
            "italic" => new RunStyle(MathStyle.Italic, null),
            "bold-italic" => new RunStyle(MathStyle.BoldItalic, null),
            "script" => new RunStyle(MathStyle.Plain, EquationScript.Script),
            "bold-script" => new RunStyle(MathStyle.Bold, EquationScript.Script),
            "fraktur" => new RunStyle(MathStyle.Plain, EquationScript.Fraktur),
            "bold-fraktur" => new RunStyle(MathStyle.Bold, EquationScript.Fraktur),
            "double-struck" => new RunStyle(MathStyle.Plain, EquationScript.DoubleStruck),
            "sans-serif" => new RunStyle(MathStyle.Plain, EquationScript.SansSerif),
            "bold-sans-serif" => new RunStyle(MathStyle.Bold, EquationScript.SansSerif),
            "sans-serif-italic" => new RunStyle(MathStyle.Italic, EquationScript.SansSerif),
            "sans-serif-bold-italic" => new RunStyle(MathStyle.BoldItalic, EquationScript.SansSerif),
            "monospace" => new RunStyle(MathStyle.Plain, EquationScript.Monospace),
            _ => default,
        };
    }

    private static (string Text, RunStyle Style) Token(MathMLElement element, Environment environment)
    {
        string text = TokenText(element);
        RunStyle style = Variant(element, environment);

        // An identifier of several letters is upright.
        if (element.Name == "mi" && style == default && text.Length > 1 && !(text.Length == 2 && char.IsSurrogatePair(text, 0)))
        {
            style = new RunStyle(MathStyle.Plain, null);
        }

        return (text, style);
    }

    private static string SpaceOf(string? width)
    {
        double em = 0;
        if (width is not null && width.EndsWith("em", StringComparison.Ordinal)
            && !double.TryParse(width.AsSpan(0, width.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out em))
        {
            em = 0;
        }

        // The widths that the writer gives its spaces (MathMLTokens.GetSpaceWidth).
        return em switch
        {
            <= 0 => string.Empty,
            < 0.2 => "\u2009",
            < 0.236 => "\u205F",
            < 0.27 => " ",
            < 0.5 => "\u2004",
            < 1.5 => "\u2003",
            _ => "\u2003\u2003",
        };
    }

    private EquationRun NewRun(string text, RunStyle style)
    {
        EquationRun run = Count(new EquationRun(text));
        if (style.Normal)
        {
            run.Properties.NormalText = true;
        }

        if (style.Style is { } value && !(style.Normal && value == MathStyle.Plain))
        {
            run.Properties.Style = value;
        }

        if (style.Script is { } script)
        {
            run.Properties.Script = script;
        }

        return run;
    }

    private readonly record struct RunStyle(MathStyle? Style, EquationScript? Script, bool Normal = false);

    private readonly struct Environment(string? variant)
    {
        public string? Variant { get; } = variant;
    }
}
