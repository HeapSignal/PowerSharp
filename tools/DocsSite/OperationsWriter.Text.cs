// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.DocsSite;

// Text: what it says goes with the shape, and how it looks comes after it.
internal static partial class OperationsWriter
{
    // What a run in the text of an operation can say itself. The rest takes a formatText of its own.
    private static readonly string[] s_ofRun = ["bold", "italic", "underline", "strike", "size", "color", "font", "link"];

    // A part of a paragraph with one format.
    private sealed record Span(string Text, int Start, JsonObject Format);

    private sealed partial class Batch
    {
        // The text without its formats, as a string: a line feed starts a paragraph and \v a line. Equations and fields come later.
        private static string? PlainOf(TextBody body)
        {
            string text = string.Join('\n', body.Paragraphs.Where(static p => !IsEquation(p)).Select(static p => string.Concat(p.Items.Select(TextOf))));
            return text.Length == 0 ? null : text;
        }

        private static string TextOf(InlineItem item)
        {
            return item switch { Run run => run.Text, LineBreak => "\v", _ => "" };
        }

        // A paragraph that is an equation and nothing else.
        private static bool IsEquation(Paragraph paragraph)
        {
            return paragraph.Items.Any(static i => i is EquationItem) && paragraph.Items.All(static i => i is EquationItem || TextOf(i).Length == 0);
        }

        /// <param name="target">The ref of the text.</param>
        /// <param name="owner">The ref of the shape or the cell.</param>
        private void AddText(TextBody body, TextBody own, string target, string owner, Entry entry)
        {
            bool isEmpty = body.Paragraphs.All(static p => p.Items.Count == 0);
            if (!body.ListStyle.IsEmpty && own.ListStyle.IsEmpty)
            {
                Miss("the list style of the text");
            }

            if (!isEmpty)
            {
                AddBody(body.Properties, own, owner, entry);
                AddEquations(body, owner, entry);
                AddParagraphs(body, own, target, owner, entry);
                // An animation by paragraph looks at what the text says, and at the levels.
                foreach (JsonObject equation in entry.Own.Where(static op => (string?)op["op"] == "insertMath").ToArray())
                {
                    _ = Run(equation);
                }

                foreach (Format level in entry.Formats.Where(static f => f.Op == "setParagraphFormat" && f.Members["format"]!["level"] is not null))
                {
                    _ = Run(Obj(("op", level.Op), ("target", level.Target), ("format", level.Members["format"]!.DeepClone())));
                }
            }
        }

        private void AddParagraphs(TextBody body, TextBody own, string target, string owner, Entry entry)
        {
            Paragraph[] paragraphs = [.. body.Paragraphs.Where(static p => !IsEquation(p))];
            // Where they are among the equations.
            int[] places = [.. paragraphs.Select(p => body.Paragraphs.ToList().IndexOf(p))];
            if (paragraphs.Any(static p => p.Items.Count > 0))
            {
                AddRuns([.. paragraphs.Select((p, i) => SpansOf(p, own.Paragraphs[Math.Min(i, own.Paragraphs.Count - 1)]))], places, target, entry);
            }

            // What a paragraph has it has with an equation in it too.
            var looks = new JsonObject[body.Paragraphs.Count];
            var bullets = new JsonObject?[looks.Length];
            for (int i = 0; i < looks.Length; i++)
            {
                Paragraph before = own.Paragraphs[Math.Min(i, own.Paragraphs.Count - 1)];
                looks[i] = LookOf(body.Paragraphs[i].Properties, before);
                bullets[i] = BulletOf(body.Paragraphs[i].Properties, before);
            }

            JsonObject common = CommonOf(looks);
            if (common.Count > 0)
            {
                entry.Formats.Add(new Format(6, "setParagraphFormat", owner, Obj(("format", common))));
            }

            for (int i = 0; i < looks.Length; i++)
            {
                if (Without(looks[i], common) is { Count: > 0 } rest)
                {
                    entry.Formats.Add(new Format(6, "setParagraphFormat", Say($"{target}/para:{i}"), Obj(("format", rest)), IsLate: true));
                }
            }

            if (bullets.All(b => b is not null && JsonNode.DeepEquals(b, bullets[0])))
            {
                entry.Formats.Add(new Format(7, "setBullets", owner, Obj(("bullet", bullets[0]))));
            }
            else
            {
                for (int i = 0; i < bullets.Length; i++)
                {
                    if (bullets[i] is { } bullet)
                    {
                        entry.Formats.Add(new Format(7, "setBullets", Say($"{target}/para:{i}"), Obj(("bullet", bullet)), IsLate: true));
                    }
                }
            }

            AddFields(paragraphs, places, target, entry);
        }

        private void AddRuns(List<Span>[] spans, int[] places, string target, Entry entry)
        {
            Span[] all = [.. spans.SelectMany(static s => s)];
            JsonObject common = CommonOf([.. all.Select(static s => s.Format)]);
            // A link is a part of the text.
            _ = common.Remove("link");
            if (common.Count > 0)
            {
                entry.Formats.Add(new Format(5, "formatText", target, Obj(("format", common))));
            }

            JsonObject[][] rests = [.. spans.Select(line => line.Select(s => Without(s.Format, common)).ToArray())];
            Each((rest, i, span) =>
            {
                if (rest["link"] is JsonObject link && IsLater(link))
                {
                    _later.Add(Obj(("op", "setHyperlink"), ("target", RangeOf(i, span)), ("event", "click"), ("link", link)));
                    _ = rest.Remove("link");
                }
            });
            bool hasRuns = rests.Any(static line => line.Skip(1).Any(r => !JsonNode.DeepEquals(r, line[0])) || line.Any(static r => r.ContainsKey("link")));
            if (hasRuns && entry.Own.Count > 0 && entry.Own[0].ContainsKey("text"))
            {
                entry.Own[0]["text"] = new JsonArray([.. spans.Select((line, i) => rests[i].Any(static r => r.Any(static m => ValueInRun(m.Key, m.Value) is not null))
                    ? Obj(("runs", line.Select((s, j) => (JsonNode?)RunOf(s, rests[i][j]))))
                    : Obj(("text", string.Concat(line.Select(static s => s.Text)))))]);
                Each(static (rest, _, _) =>
                {
                    foreach ((string name, JsonNode? value) in rest.ToArray())
                    {
                        if (ValueInRun(name, value) is not null)
                        {
                            _ = rest.Remove(name);
                        }
                    }
                });
            }

            Each((rest, i, span) =>
            {
                if (rest["link"] is { } link)
                {
                    entry.Own.Add(Obj(("op", "setHyperlink"), ("target", RangeOf(i, span)), ("event", "click"), ("link", link)));
                    _ = rest.Remove("link");
                }
            });
            for (int i = 0; i < rests.Length; i++)
            {
                bool isWhole = rests[i].All(r => JsonNode.DeepEquals(r, rests[i][0]));
                for (int j = 0; j < (isWhole ? Math.Min(1, rests[i].Length) : rests[i].Length); j++)
                {
                    if (rests[i][j].Count > 0)
                    {
                        entry.Formats.Add(new Format(5, "formatText", isWhole ? Say($"{target}/para:{places[i]}") : RangeOf(i, spans[i][j]), Obj(("format", rests[i][j])), IsLate: true));
                    }
                }
            }

            void Each(Action<JsonObject, int, Span> action)
            {
                for (int i = 0; i < rests.Length; i++)
                {
                    for (int j = 0; j < rests[i].Length; j++)
                    {
                        action(rests[i][j], i, spans[i][j]);
                    }
                }
            }

            string RangeOf(int paragraph, Span span)
            {
                return Say($"{target}/para:{places[paragraph]}@{span.Start}..{span.Start + span.Text.Length}");
            }

            static JsonObject RunOf(Span span, JsonObject rest)
            {
                JsonObject run = Obj(("text", span.Text));
                foreach ((string name, JsonNode? value) in rest)
                {
                    if (ValueInRun(name, value) is { } own)
                    {
                        run[name] = own;
                    }
                }

                return run;
            }
        }

        // The value of a member in a run of the text, which has no other underline and strike than the simple ones.
        private static JsonNode? ValueInRun(string name, JsonNode? value)
        {
            return !s_ofRun.Contains(name) || value is null ? null
                : name is not ("underline" or "strike") ? value.DeepClone()
                : (string?)value switch { "single" => true, "none" => false, _ => null };
        }

        // The runs of a paragraph, those with the same format as one.
        private List<Span> SpansOf(Paragraph paragraph, Paragraph before)
        {
            var spans = new List<Span>();
            EffectiveRunProperties usual = before.Runs.FirstOrDefault()?.GetEffective() ?? before.GetEffectiveEndProperties();
            int at = 0;
            foreach (InlineItem item in paragraph.Items)
            {
                string text = TextOf(item);
                if (item is Run run)
                {
                    JsonObject format = FormatOf(run.Properties, usual);
                    if (spans.Count > 0 && (JsonNode.DeepEquals(spans[^1].Format, format)))
                    {
                        spans[^1] = spans[^1] with { Text = spans[^1].Text + text };
                    }
                    else
                    {
                        spans.Add(new Span(text, at, format));
                    }
                }
                else if (text.Length > 0 && spans.Count > 0)
                {
                    spans[^1] = spans[^1] with { Text = spans[^1].Text + text };
                }
                else if (text.Length > 0)
                {
                    spans.Add(new Span(text, at, FormatOf(((LineBreak)item).Properties, usual)));
                }

                at += item.AgentLength;
            }

            if (spans.Count == 0)
            {
                spans.Add(new Span("", 0, FormatOf(paragraph.EndProperties, usual)));
            }

            return spans;
        }

        // What of a format differs from what the text has without it.
        private JsonObject FormatOf(RunProperties run, EffectiveRunProperties usual)
        {
            Fill? paint = run.Fill is null || run.Fill.Equals(usual.Fill) ? null : run.Fill;
            LineProperties? outline = run.Outline is not { } line || line.Equals(usual.Outline) || (line.Fill is NoFill && usual.Outline?.Fill is null or NoFill) ? null : line;
            EffectProperties? effects = run.Effects is not { } own || own.Equals(usual.Effects) || (own is EffectList { IsEmpty: true } && usual.Effects is null or EffectList { IsEmpty: true }) ? null : own;

            return Obj(
                ("size", run.Size is { } size && size != usual.Size ? Points(size) : null), ("bold", run.Bold == usual.Bold ? null : run.Bold), ("italic", run.Italic == usual.Italic ? null : run.Italic),
                ("underline", run.Underline is not { } underline || underline == usual.Underline ? null : underline == TextUnderline.None ? "none" : Camel(underline)),
                ("strike", run.Strike is not { } strike || strike == usual.Strike ? null : Camel(strike)), ("caps", run.Caps is not { } caps || caps == usual.Caps ? null : Camel(caps)),
                ("spacing", run.Spacing is { } spacing && spacing != usual.Spacing ? Points(spacing) : null), ("kerning", run.KerningMinSize is { } kerning && kerning != usual.KerningMinSize ? Points(kerning) : null),
                ("baseline", run.Baseline is { } baseline && baseline != usual.Baseline ? Percent(baseline) : null), ("color", paint is SolidFill solid ? ColorOf(solid.Color) : null),
                ("fill", paint is null or SolidFill ? null : FillOf(paint, "fill of the text")), ("outline", outline is null ? null : LineOf(outline)), ("effects", effects is null ? null : EffectsOf(effects)), ("font", FontOf(run.Latin, usual.Latin)), ("eastAsianFont", FontOf(run.EastAsian, usual.EastAsian)),
                ("complexScriptFont", FontOf(run.ComplexScript, usual.ComplexScript)), ("symbolFont", run.Symbol is { } symbol && symbol.Typeface != usual.Symbol?.Typeface ? symbol.Typeface : null),
                ("highlight", run.Highlight is { } highlight && !highlight.Equals(usual.Highlight) ? ColorOf(highlight) : null), ("language", run.Language is { Length: > 0 } language && language != usual.Language ? language : null),
                ("link", run.ClickHyperlink is { } link ? LinkOf(link, isText: true) : null));

            static string? FontOf(TextFont? font, ResolvedTextFont usual)
            {
                return font is null || font.Typeface == usual.Declared.Typeface || font.Typeface == usual.Typeface ? null : font.Typeface;
            }
        }

        private static JsonObject LookOf(ParagraphProperties paragraph, Paragraph before)
        {
            EffectiveParagraphProperties usual = before.GetEffective();
            return Obj(
                ("alignment", paragraph.Alignment is { } alignment && alignment != usual.Alignment ? Camel(alignment) : null), ("level", paragraph.Level is { } level && level != usual.Level ? level : null),
                ("marginLeft", Other(paragraph.MarginLeft, usual.MarginLeft)), ("marginRight", Other(paragraph.MarginRight, usual.MarginRight)), ("indent", Other(paragraph.Indent, usual.Indent)),
                ("lineSpacing", SpacingOf(paragraph.LineSpacing, usual.LineSpacing)), ("spaceBefore", SpacingOf(paragraph.SpaceBefore, usual.SpaceBefore)), ("spaceAfter", SpacingOf(paragraph.SpaceAfter, usual.SpaceAfter)),
                ("rtl", paragraph.RightToLeft == usual.RightToLeft ? null : paragraph.RightToLeft), ("eastAsianLineBreak", paragraph.EastAsianLineBreak == usual.EastAsianLineBreak ? null : paragraph.EastAsianLineBreak),
                ("latinLineBreak", paragraph.LatinLineBreak == usual.LatinLineBreak ? null : paragraph.LatinLineBreak),
                ("hangingPunctuation", paragraph.HangingPunctuation == usual.HangingPunctuation ? null : paragraph.HangingPunctuation),
                ("textLineAlignment", paragraph.TextLineAlignment is { } font && font != usual.TextLineAlignment ? Camel(font) : null), ("defaultTabSize", Other(paragraph.DefaultTabSize, usual.DefaultTabSize)),
                ("tabStops", paragraph.TabStops is { Count: > 0 } stops ? stops.Select(static t => (JsonNode?)Obj(("position", Size(t.Position)), ("alignment", t.Alignment == TabStopAlignment.Left ? null : Camel(t.Alignment)))) : null));

            static JsonNode? Other(Length? length, Length usual)
            {
                return length is not { } own || own == usual ? null : Size(own);
            }

            static JsonObject? SpacingOf(TextSpacing? spacing, TextSpacing usual)
            {
                return spacing is not { } own || own.Equals(usual) ? null : own.Unit == TextSpacingUnit.Percent ? Obj(("percent", Percent(own.Percent))) : Obj(("points", Points(own.Points)));
            }
        }

        private JsonObject? BulletOf(ParagraphProperties paragraph, Paragraph before)
        {
            if (paragraph.Bullet is null || (paragraph.Bullet is Bullet.None && before.GetEffectiveBullet().Kind == BulletKind.None))
            {
                return null;
            }

            JsonNode? color = paragraph.BulletColor switch { BulletColor.Explicit own => ColorOf(own.Color), BulletColor.FollowText => "followText", _ => null };
            JsonNode? size = paragraph.BulletSize switch
            {
                BulletSize.Percent percent => Obj(("percent", Percent(percent.Value))),
                BulletSize.Points points => Obj(("points", Points(points.Value))),
                BulletSize.FollowText => "followText",
                _ => null,
            };
            string? font = paragraph.BulletFont switch { BulletTypeface.Explicit own => own.Font.Typeface, BulletTypeface.FollowText => "followText", _ => null };
            return paragraph.Bullet switch
            {
                Bullet.Character character => Obj(("kind", "character"), ("char", character.Char == "\u2022" ? null : character.Char), ("font", font), ("color", color), ("size", size)),
                Bullet.AutoNumber number => Obj(
                    ("kind", "number"), ("scheme", number.Scheme == AutoNumberScheme.ArabicPeriod ? null : Camel(number.Scheme)), ("startAt", number.StartAt == 1 ? null : number.StartAt), ("font", font), ("color", color), ("size", size)),
                Bullet.Picture picture when deck.Images.Find(picture.Image.Id) is { } image => Obj(("kind", "picture"), ("image", Obj(("image", image.Ref))), ("size", size)),
                _ => Obj(("kind", "none")),
            };
        }

        private void AddBody(TextBodyProperties body, TextBody own, string owner, Entry entry)
        {
            EffectiveTextBodyProperties usual = own.GetEffective();
            JsonObject insets = Obj(
                ("left", Other(body.InsetLeft, usual.InsetLeft)), ("top", Other(body.InsetTop, usual.InsetTop)), ("right", Other(body.InsetRight, usual.InsetRight)), ("bottom", Other(body.InsetBottom, usual.InsetBottom)));
            JsonObject? warp = body.Warp is { } bent && !bent.Equals(usual.Warp) && (bent.Preset != TextWarpPreset.NoShape || usual.Warp is not null) ? Obj(("preset", Camel(bent.Preset)), ("adjustments", AdjustmentsOf(bent))) : null;
            JsonObject look = Obj(
                ("insets", insets.Count == 0 ? null : insets), ("anchor", body.Anchor is { } anchor && anchor != usual.Anchor ? Camel(anchor) : null), ("anchorCenter", body.AnchorCenter == usual.AnchorCenter ? null : body.AnchorCenter),
                ("wrap", body.Wrap is { } wrap && wrap != usual.Wrap ? Camel(wrap) : null), ("verticalType", body.VerticalType is { } vertical && vertical != usual.VerticalType ? Camel(vertical) : null),
                ("columns", body.ColumnCount is { } columns && columns != usual.ColumnCount ? columns : null), ("columnSpacing", Other(body.ColumnSpacing, usual.ColumnSpacing)),
                ("rtlColumns", body.RightToLeftColumns == usual.RightToLeftColumns ? null : body.RightToLeftColumns), ("rotation", body.Rotation is { } turn && turn != usual.Rotation ? Degrees(turn) : null),
                ("upright", body.Upright == usual.Upright ? null : body.Upright), ("warp", warp), ("verticalOverflow", body.VerticalOverflow is { } over && over != usual.VerticalOverflow ? Camel(over) : null),
                ("horizontalOverflow", body.HorizontalOverflow is { } side && side != usual.HorizontalOverflow ? Camel(side) : null));
            if (look.Count > 0)
            {
                entry.Formats.Add(new Format(8, "setTextBodyFormat", owner, look, CanShare: false));
            }

            if (body.Autofit is { } fit && !fit.Equals(usual.Autofit))
            {
                entry.Formats.Add(new Format(9, "setAutofit", owner, fit switch
                {
                    Autofit.Normal normal => Obj(
                        ("mode", "normal"), ("fontScale", normal.FontScale is { } scale ? Percent(scale) : null), ("lineSpacingReduction", normal.LineSpacingReduction is { } less ? Percent(less) : null), ("recompute", false)),
                    Autofit.Shape => Obj(("mode", "shape")),
                    _ => Obj(("mode", "none")),
                }, CanShare: false));
            }

            if (body.Scene3D is not null || body.Text3D is not null)
            {
                Miss("the 3D of the text (setTextBodyFormat has no scene and no shape)");
            }

            static JsonNode? Other(Length? length, Length usual)
            {
                return length is not { } own || own == usual ? null : Size(own);
            }

            static JsonObject? AdjustmentsOf(TextWarp warp)
            {
                var values = new JsonObject();
                foreach (GeometryGuide guide in warp.Adjustments)
                {
                    values[guide.Name] = guide.Formula.A.Literal;
                }

                return values.Count == 0 ? null : values;
            }
        }

        private static void AddFields(Paragraph[] paragraphs, int[] places, string target, Entry entry)
        {
            for (int i = 0; i < paragraphs.Length; i++)
            {
                int at = 0;
                foreach (InlineItem item in paragraphs[i].Items)
                {
                    if (item is TextField field)
                    {
                        entry.Own.Add(Obj(("op", "insertField"), ("target", Say($"{target}/para:{places[i]}@{at}..{at}")), ("type", field.Type.Kind == FieldKind.SlideNumber ? "slideNumber" : field.Type.Token)));
                    }
                    else if (item is EquationItem math)
                    {
                        entry.Own.Add(EquationOf(math, paragraphs[i], Say($"{target}/para:{places[i]}@{at}..{at}"), null));
                    }

                    at += item.AgentLength;
                }
            }
        }

        private static void AddEquations(TextBody body, string owner, Entry entry)
        {
            // The first one takes the place of the empty paragraph of a new text, when there is no other paragraph.
            bool isAlone = body.Paragraphs.All(IsEquation);
            for (int i = 0; i < body.Paragraphs.Count; i++)
            {
                if (!IsEquation(body.Paragraphs[i]))
                {
                    continue;
                }

                foreach (EquationItem math in body.Paragraphs[i].Items.OfType<EquationItem>())
                {
                    entry.Own.Add(EquationOf(math, body.Paragraphs[i], owner, isAlone && i == 0 ? null : i));
                }
            }
        }

        private static JsonObject EquationOf(EquationItem math, Paragraph line, string target, int? paragraph)
        {
            EquationNode? first = ((math.Content as EquationParagraph)?.Zones[0] ?? math.Content as EquationZone)?.Nodes is { Count: > 0 } nodes ? nodes[0] : null;
            RunProperties? text = (first as EquationRun)?.DrawingProperties ?? first?.ControlProperties;
            RunProperties usual = line.Properties.DefaultRunProperties;
            string latex = MathConverter.ToLatexWithReport(math.Content, out _, new LatexWriteOptions(AlwaysBrace: false));
            JsonNode? color = (text?.Fill ?? usual.Fill) is SolidFill solid ? ColorOf(solid.Color) : null;
            latex = WithoutColor(latex);
            string? justification = math.Content is EquationParagraph { Justification: { } side } && side != EquationJustification.CenterGroup ? Camel(side) : null;
            return Obj(
                ("op", "insertMath"), ("target", target), ("paragraphIndex", paragraph), ("latex", latex), ("display", math.IsDisplay ? null : false), ("justification", justification),
                ("font", text?.Latin is { } font && font.Typeface != "Cambria Math" ? font.Typeface : null), ("size", (text?.Size ?? usual.Size) is { } size ? Points(size) : null), ("color", color));
        }

        // The operation colors the whole equation, so the color needs no place in it when there is only one.
        private static string WithoutColor(string latex)
        {
            const string Command = @"\textcolor[HTML]{";
            string[] parts = latex.Split(Command);
            if (parts.Length == 1 || parts.Skip(1).Select(static p => p[..6]).Distinct().Count() > 1)
            {
                return latex;
            }

            for (int at = latex.IndexOf(Command, StringComparison.Ordinal); at >= 0; at = latex.IndexOf(Command, StringComparison.Ordinal))
            {
                int start = at + Command.Length + "RRGGBB}{".Length, end = start;
                for (int depth = 1; depth > 0; end++)
                {
                    depth += latex[end] switch { '{' when latex[end - 1] != '\\' => 1, '}' when latex[end - 1] != '\\' => -1, _ => 0 };
                }

                latex = latex[..at] + latex[start..(end - 1)] + latex[end..];
            }

            return latex;
        }

        // The members that all have alike.
        private static JsonObject CommonOf(JsonObject[] formats)
        {
            var common = new JsonObject();
            foreach ((string name, JsonNode? value) in formats.Length == 0 ? [] : formats[0].ToArray())
            {
                if (formats.All(f => f.TryGetPropertyValue(name, out JsonNode? other) && JsonNode.DeepEquals(other, value)))
                {
                    common[name] = value?.DeepClone();
                }
            }

            return common;
        }

        private static JsonObject Without(JsonObject format, JsonObject common)
        {
            var rest = new JsonObject();
            foreach ((string name, JsonNode? value) in format)
            {
                if (!common.ContainsKey(name))
                {
                    rest[name] = value?.DeepClone();
                }
            }

            return rest;
        }
    }
}
