// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.DocsPlayground;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.DocsSite;

/// <summary>
/// Writes a finished deck as a batch of JSON operations that makes it again. The playground shows every example in C# and in JSON, and only the C# is written by hand. The batch is for people to read and to
/// change, so it gives what is not a default anyway, and shapes with the same fill or line share one operation.
/// </summary>
internal static partial class OperationsWriter
{
    /// <summary>Writes the batch for <see cref="Presentation.Create"/>.</summary>
    /// <param name="problems">Gets what no operation can make: the shape and the property.</param>
    public static string Write(Presentation deck, ICollection<string> problems)
    {
        using var batch = new Batch(deck, problems);
        batch.AddDeck();
        return OperationsFormatter.Format(batch.Finish());
    }

    // The operations that are written so far, and a twin of the deck that they were applied to. The defaults of a new shape are those of its twin.
    private sealed partial class Batch(Presentation deck, ICollection<string> problems) : IDisposable
    {
        private readonly Presentation _twin = Workbench.NewDeck();
        private readonly OperationEngine _engine = new(OperationRegistry.Core);
        private readonly Dictionary<string, string> _refs = new(StringComparer.Ordinal);
        private readonly Dictionary<uint, string> _slides = [];
        // The layouts that stand for those of other masters, by the layout of the deck.
        private readonly Dictionary<SlideLayout, string> _designs = [];
        // Null is an empty line.
        private readonly List<JsonObject?> _ops = [];
        // What the problems are about.
        private string _place = "";

        public void Dispose()
        {
            _twin.Dispose();
        }

        public void AddDeck()
        {
            AddProperties();
            AddSlideSize();
            AddTheme();
            foreach (Slide slide in deck.Slides)
            {
                _slides[slide.Id] = Named(deck.Slides.Count == 1 ? "slide" : Say($"slide{slide.Index + 1}"));
            }

            AddDesigns();

            // Links may lead to slides that come later.
            foreach (Slide slide in deck.Slides)
            {
                Break();
                AddSlide(slide);
            }

            Break();
            _ops.AddRange(_later);
            AddSharedTransition();
        }

        /// <summary>The operations without the names that nothing uses, and with each image where it is used first.</summary>
        public List<JsonObject?> Finish()
        {
            while (_ops.Count > 0 && _ops[^1] is null)
            {
                _ops.RemoveAt(_ops.Count - 1);
            }

            HashSet<string> used = new(StringComparer.Ordinal);
            HashSet<string> images = new(StringComparer.Ordinal);
            foreach (JsonObject op in _ops.OfType<JsonObject>())
            {
                Visit(op, text =>
                {
                    if (text.StartsWith('$'))
                    {
                        _ = used.Add(text[1..].Split('/', '@')[0]);
                    }

                    return null;
                });
                PlaceImages(op, images);
            }

            foreach (JsonObject op in _ops.OfType<JsonObject>())
            {
                if ((string?)op["as"] is { } name && !used.Contains(name))
                {
                    _ = op.Remove("as");
                }
            }

            return _ops;
        }

        private void AddProperties()
        {
            CoreProperties core = deck.Properties.Core, usual = _twin.Properties.Core;
            JsonObject texts = Obj(
                ("title", Other(core.Title, usual.Title)), ("subject", Other(core.Subject, usual.Subject)), ("author", Other(core.Creator, usual.Creator)), ("keywords", Other(core.Keywords, usual.Keywords)),
                ("category", Other(core.Category, usual.Category)), ("description", Other(core.Description, usual.Description)));
            if (texts.Count > 0)
            {
                Add(Obj(("op", "setProperties"), ("core", texts)));
            }

            static string? Other(string? text, string? usual)
            {
                return text == usual ? null : text;
            }
        }

        private void AddSlideSize()
        {
            if (deck.DeckSize.Width == _twin.DeckSize.Width && deck.DeckSize.Height == _twin.DeckSize.Height)
            {
                return;
            }

            Add(Obj(("op", "setSlideSize"), ("width", Size(deck.DeckSize.Width)), ("height", Size(deck.DeckSize.Height)), ("scaling", "none")));
        }

        private void AddSlide(Slide slide)
        {
            string name = _slides[slide.Id];
            _place = Say($"slide {slide.Index + 1}");
            SlideLayout? layout = slide.Layout;
            SlideLayout? own = _twin.Layouts.FirstOrDefault(l => l.LayoutTypeToken == layout?.LayoutTypeToken);
            if (layout is null || (own is null && _twin.Layouts.All(l => l.Name != layout.Name)))
            {
                Miss($"the layout {layout?.Name} is not in a new presentation");
            }

            JsonNode selector = layout is not null && _designs.TryGetValue(layout, out string? design) ? "$" + design : own is not null && own.Name == layout!.Name || layout is null ? Obj(("type", own?.LayoutTypeToken ?? "blank")) : Obj(("name", layout.Name));
            string? notes = slide.Notes?.Text is { Length: > 0 } text ? text : null;
            Add(Obj(("op", "addSlide"), ("layout", selector), ("placeholders", TextsOf(slide)), ("notes", notes), ("hidden", slide.Hidden ? true : null), ("as", name)));
            Slide twin = _twin.Slides[^1];
            AddBackground(slide, twin, "$" + name);
            AddTransition(slide);
            if (slide.ColorMapOverride is { } map && twin.ColorMapOverride is null)
            {
                Add(Obj(("op", "setColorMap"), ("target", "$" + name), ("map", MapOf(map))));
            }

            AddThemeOverride(slide.ThemeOverride, name);
            AddShapes(slide, twin, name);
            _place = Say($"slide {slide.Index + 1}");
            AddComments(slide, name);
            AddAnimations(slide, twin);
        }

        // No operation adds a master. A layout can look like one: it hides the graphics of the first master and has the background and the shapes of the other one itself.
        private void AddDesigns()
        {
            SlideLayout[] others = [.. deck.Slides.Select(static s => s.Layout).OfType<SlideLayout>().Where(l => l.Master != deck.Masters[0]).Distinct()];
            foreach (SlideLayout layout in others)
            {
                SlideMaster master = layout.Master!;
                int index = deck.Masters.ToList().IndexOf(master);
                string title = index < s_ordinals.Length ? s_ordinals[index] + " design" : Say($"Design {index + 1}");
                title = others.Count(l => l.Master == master) == 1 ? title : $"{title}, {layout.Name}";
                _place = $"the {char.ToLowerInvariant(title[0])}{title[1..]}";
                if (ColorsOf(master.Theme.Colors, deck.Masters[0].Theme.Colors) is not null || !SameMap(master.ColorMap, deck.Masters[0].ColorMap)
                    || FontsOf(master.Theme.Fonts.Major, deck.Masters[0].Theme.Fonts.Major) is not null || FontsOf(master.Theme.Fonts.Minor, deck.Masters[0].Theme.Fonts.Minor) is not null)
                {
                    Miss("the colors and the fonts of another master (a layout has those of the first one)");
                }

                Break();
                string name = Named(title), target = "$" + name;
                _designs[layout] = name;
                if (Add(Obj(("op", "addLayout"), ("master", RefOf(deck.Masters[0])), ("type", layout.LayoutTypeToken ?? "blank"), ("name", title), ("as", name))) is null)
                {
                    continue;
                }

                SlideLayout twin = _twin.Masters[0].Layouts[^1];
                Add(Obj(("op", "setBackgroundGraphicsVisible"), ("target", target), ("visible", false)));
                AddBackground(layout.Background.Properties is null && layout.Background.StyleReference is null ? master : layout, twin, target);
                if (layout.DrawsMasterShapes)
                {
                    AddPainting(master, twin, name, withPlaceholders: false);
                }

                AddPainting(layout, twin, name);
            }

            static string RefOf(SlideMaster master)
            {
                return AgentInterface.ElementRef.Of(master).ToString();
            }
        }

        private static readonly string[] s_ordinals = ["First", "Second", "Third", "Fourth"];

        // What the placeholders say, by their role in the layout.
        private static JsonObject? TextsOf(Slide slide)
        {
            var texts = new JsonObject();
            int bodies = 0;
            foreach (VectorShape shape in slide.Shapes.Shapes.OfType<VectorShape>())
            {
                string? role = shape.Placeholder?.Type switch
                {
                    PlaceholderRole.Title or PlaceholderRole.CenteredTitle => "title",
                    PlaceholderRole.Subtitle => "subtitle",
                    PlaceholderRole.Body or PlaceholderRole.Object => Say($"idx:{shape.Placeholder.Value.EffectiveIndex}"),
                    _ => null,
                };
                bodies += role?.StartsWith("idx", StringComparison.Ordinal) == true ? 1 : 0;
                if (role is not null && shape.TextBody is { } text && PlainOf(text) is { } plain)
                {
                    texts[role.StartsWith("idx", StringComparison.Ordinal) && bodies == 1 ? "body" : role] = plain;
                }
            }

            return texts.Count == 0 ? null : texts;
        }

        private void AddBackground(SlideBase page, SlideBase twin, string target)
        {
            if (page.Background.Properties is { } properties && !Equals(properties, twin.Background.Properties))
            {
                Add(Obj(("op", "setBackground"), ("target", target), ("fill", FillOf(properties.Fill, "background")), ("effects", properties.Effects is EffectList { IsEmpty: false } list ? EffectsOf(list) : null)));
            }
            else if (page.Background.StyleReference is { } style && !Equals(style, twin.Background.StyleReference))
            {
                Add(Obj(("op", "setBackground"), ("target", target), ("themeStyle", Obj(("index", style.Index), ("color", style.Color is null ? null : ColorOf(style.Color))))));
            }
        }

        // The colors, the fonts and the background of the first master, on which every layout stands.
        private void AddTheme()
        {
            _place = "the theme";
            SlideMaster master = deck.Masters[0];
            SlideMaster twin = _twin.Masters[0];
            Add(Obj(("op", "setThemeColors"), ("colors", ColorsOf(master.Theme.Colors, twin.Theme.Colors))), "colors");
            JsonObject? major = FontsOf(master.Theme.Fonts.Major, twin.Theme.Fonts.Major);
            JsonObject? minor = FontsOf(master.Theme.Fonts.Minor, twin.Theme.Fonts.Minor);
            if (major is not null || minor is not null)
            {
                Add(Obj(("op", "setThemeFonts"), ("major", major), ("minor", minor)));
            }

            string target = AgentInterface.ElementRef.Parse("master:" + master.Id.ToString(CultureInfo.InvariantCulture)).ToString();
            if (!SameMap(master.ColorMap, twin.ColorMap))
            {
                Add(Obj(("op", "setColorMap"), ("target", target), ("map", MapOf(master.ColorMap))));
            }

            AddBackground(master, twin, target);
            AddPainting(master, twin, target);
        }

        private void AddThemeOverride(ThemeOverride? given, string slide)
        {
            if (given is null || given.IsEmpty)
            {
                return;
            }

            Theme theme = deck.Masters[0].Theme;
            JsonObject? colors = given.Colors is null ? null : ColorsOf(given.Colors, theme.Colors);
            JsonObject? major = given.Fonts is null ? null : FontsOf(given.Fonts.Major, theme.Fonts.Major);
            JsonObject? minor = given.Fonts is null ? null : FontsOf(given.Fonts.Minor, theme.Fonts.Minor);
            if (colors is not null || major is not null || minor is not null)
            {
                Add(Obj(("op", "setThemeOverride"), ("target", "$" + slide), ("colors", colors), ("fonts", major is null && minor is null ? null : Obj(("major", major), ("minor", minor)))));
            }

            if (given.Formats is not null)
            {
                Miss("the effects of the theme override (no member in setThemeOverride)");
            }
        }

        private void AddComments(Slide slide, string name)
        {
            Comment[] comments = [.. slide.Comments.Where(static c => c.Parent is null)];
            if (comments.Length == 0)
            {
                return;
            }

            Break();
            foreach (Comment comment in comments)
            {
                string? alias = Named("comment");
                object? position = comment.Position is { } point && (point.X.Emu != 0 || point.Y.Emu != 0) ? Obj(("x", Size(point.X)), ("y", Size(point.Y))) : null;
                Add(Obj(("op", "addComment"), ("slide", "$" + name), ("text", comment.Text), ("author", AuthorOf(comment.Author)), ("position", position), ("storage", comment.Storage == CommentStorage.Modern ? null : Camel(comment.Storage)), ("as", alias)));
                foreach (Comment reply in comment.Replies)
                {
                    Add(Obj(("op", "replyToComment"), ("comment", "$" + alias), ("text", reply.Text), ("author", AuthorOf(reply.Author))));
                }

                if (comment.Status is { } status and not CommentStatus.Active)
                {
                    Add(Obj(("op", "resolveComment"), ("comment", "$" + alias), ("status", status == CommentStatus.Resolved ? null : Camel(status))));
                }
            }

            static JsonObject AuthorOf(Commenter author)
            {
                return Obj(("name", author.Name), ("initials", author.Initials));
            }
        }

        // Applies an operation to the twin and keeps it. An operation without the member that it is about is left out.
        private OperationResult? Add(JsonObject op, string? about = null)
        {
            if (about is not null && op[about] is null)
            {
                return null;
            }

            _ops.Add(op);
            return Run(op);
        }

        private OperationResult? Run(JsonObject op)
        {
            var own = (JsonObject)op.DeepClone();
            Visit(own, text => text.StartsWith('$') && _refs.TryGetValue(text[1..].Split('/', '@')[0], out string? known) ? known + text[(1 + text[1..].Split('/', '@')[0].Length)..] : null);
            PlaceImages(own, [.. _twin.Images.Select(static i => i.Ref)]);
            _ = own.Remove("as");
            // Nobody reads the findings or the changes of the twin, and to make them takes longer than the operation.
            ApplyResult result = _engine.ApplyJson(_twin, new JsonObject { ["ops"] = new JsonArray(own), ["lint"] = false, ["returnDiff"] = false }.ToJsonString());
            if (!result.Succeeded)
            {
                Miss($"{op["op"]} is refused: {string.Join(" ", result.Errors.Select(static e => $"{e.Code} {e.JsonPointer} {e.Message}"))}");
                return null;
            }

            OperationResult done = result.Operations[0];
            if ((string?)op["as"] is { } name && done.Created.Count > 0)
            {
                _refs[name] = done.Created[0].ToString();
            }

            return done;
        }

        // The data of an image stands where the image is used first. After that its ref is enough.
        private void PlaceImages(JsonObject op, HashSet<string> placed)
        {
            foreach (JsonObject owner in Objects(op).ToArray())
            {
                if ((string?)(owner["image"] as JsonValue) is { } image && image.StartsWith("image:", StringComparison.Ordinal) && placed.Add(image) && deck.Images.Find(image) is { } found)
                {
                    string data = $"data:{found.ContentType};base64,{Convert.ToBase64String(found.ReadAllBytes().Span)}";
                    if (owner["type"] is null)
                    {
                        _ = owner.Remove("image");
                        owner["dataUri"] = data;
                    }
                    else
                    {
                        owner["image"] = data;
                    }
                }
            }
        }

        private static IEnumerable<JsonObject> Objects(JsonNode? node)
        {
            return node switch
            {
                JsonObject o => o.SelectMany(static m => Objects(m.Value)).Prepend(o),
                JsonArray a => a.SelectMany(Objects),
                _ => [],
            };
        }

        // Gives each text of the operation to the function and puts what it returns in its place.
        private static void Visit(JsonObject op, Func<string, string?> change)
        {
            foreach (JsonObject owner in Objects(op).ToArray())
            {
                foreach ((string name, JsonNode? value) in owner.ToArray())
                {
                    if (name is not ("text" or "notes") && value is JsonValue single && single.TryGetValue(out string? text) && change(text) is { } changed)
                    {
                        owner[name] = changed;
                    }
                    else if (value is JsonArray list)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] is JsonValue item && item.TryGetValue(out string? each) && change(each) is { } other)
                            {
                                list[i] = other;
                            }
                        }
                    }
                }
            }
        }

        private void Break()
        {
            if (_ops.Count > 0 && _ops[^1] is not null)
            {
                _ops.Add(null);
            }
        }

        private void Miss(string what)
        {
            string problem = $"{_place}: {what}";
            if (!problems.Contains(problem))
            {
                problems.Add(problem);
            }
        }

        // A name for the batch that nothing has yet, from words of any kind.
        private string Named(string words, bool isCounted = false)
        {
            // The first star of the kind "star4" is no "star41".
            words = isCounted ? words.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') : words;
            string[] parts = [.. NotInName().Split(words).Where(static p => p.Length > 0)];
            string name = string.Concat(parts.Select(static (p, i) => (i == 0 ? char.ToLowerInvariant(p[0]) : char.ToUpperInvariant(p[0])) + p[1..]));
            name = name.Length == 0 || !char.IsAsciiLetter(name[0]) ? "n" + name : name;
            string free = isCounted ? name + "1" : name;
            for (int i = 2; !_names.Add(free); i++)
            {
                free = Say($"{name}{i}");
            }

            return free;
        }

        private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    }

    [GeneratedRegex("[^A-Za-z0-9]+")]
    private static partial Regex NotInName();

    private static bool SameMap(ColorMap a, ColorMap b)
    {
        return MapOf(a).ToJsonString() == MapOf(b).ToJsonString();
    }

    private static JsonNode MapOf(ColorMap map)
    {
        JsonObject slots = AllOf(map);
        return slots.ToJsonString() == AllOf(ColorMap.Inverted).ToJsonString() ? "inverted" : slots.ToJsonString() == AllOf(ColorMap.Default).ToJsonString() ? "default" : slots;
    }

    private static JsonObject AllOf(ColorMap map)
    {
        return Obj(
            ("bg1", Slot(map.Background1)), ("tx1", Slot(map.Text1)), ("bg2", Slot(map.Background2)), ("tx2", Slot(map.Text2)), ("accent1", Slot(map.Accent1)), ("accent2", Slot(map.Accent2)),
            ("accent3", Slot(map.Accent3)), ("accent4", Slot(map.Accent4)), ("accent5", Slot(map.Accent5)), ("accent6", Slot(map.Accent6)), ("hlink", Slot(map.Hyperlink)), ("folHlink", Slot(map.FollowedHyperlink)));

        static string Slot(ThemeColorSlot slot)
        {
            return slot switch
            {
                ThemeColorSlot.Dark1 => "dk1",
                ThemeColorSlot.Light1 => "lt1",
                ThemeColorSlot.Dark2 => "dk2",
                ThemeColorSlot.Light2 => "lt2",
                ThemeColorSlot.Hyperlink => "hlink",
                ThemeColorSlot.FollowedHyperlink => "folHlink",
                _ => Camel(slot),
            };
        }
    }

    private static JsonObject? ColorsOf(ThemeColors colors, ThemeColors before)
    {
        JsonObject changed = Obj(
            ("dark1", Changed(colors.Dark1, before.Dark1)), ("light1", Changed(colors.Light1, before.Light1)), ("dark2", Changed(colors.Dark2, before.Dark2)), ("light2", Changed(colors.Light2, before.Light2)),
            ("accent1", Changed(colors.Accent1, before.Accent1)), ("accent2", Changed(colors.Accent2, before.Accent2)), ("accent3", Changed(colors.Accent3, before.Accent3)),
            ("accent4", Changed(colors.Accent4, before.Accent4)), ("accent5", Changed(colors.Accent5, before.Accent5)), ("accent6", Changed(colors.Accent6, before.Accent6)),
            ("hyperlink", Changed(colors.Hyperlink, before.Hyperlink)), ("followedHyperlink", Changed(colors.FollowedHyperlink, before.FollowedHyperlink)));
        return changed.Count == 0 ? null : changed;

        static JsonNode? Changed(Primitives.Colors.ColorSpec color, Primitives.Colors.ColorSpec before)
        {
            return color.Equals(before) ? null : ColorOf(color);
        }
    }

    private static JsonObject? FontsOf(ThemeFontList fonts, ThemeFontList before)
    {
        JsonObject changed = Obj(
            ("latin", fonts.Latin.Typeface == before.Latin.Typeface ? null : fonts.Latin.Typeface),
            ("eastAsian", fonts.EastAsian.Typeface == before.EastAsian.Typeface ? null : fonts.EastAsian.Typeface),
            ("complexScript", fonts.ComplexScript.Typeface == before.ComplexScript.Typeface ? null : fonts.ComplexScript.Typeface));
        return changed.Count == 0 ? null : changed;
    }

    // An object with the members that have a value.
    private static JsonObject Obj(params ReadOnlySpan<(string Name, object? Value)> members)
    {
        var result = new JsonObject();
        foreach ((string name, object? value) in members)
        {
            JsonNode? node = value switch
            {
                null => null,
                JsonNode given => given.Parent is null ? given : given.DeepClone(),
                string text => text,
                bool flag => flag,
                int number => number,
                long number => number,
                uint number => number,
                double number => number,
                IEnumerable<JsonNode?> list => new JsonArray([.. list.Select(static n => n?.Parent is null ? n : n.DeepClone())]),
                IEnumerable<string> list => new JsonArray([.. list.Select(static t => (JsonNode?)t)]),
                IEnumerable<double> list => new JsonArray([.. list.Select(static t => (JsonNode?)t)]),
                _ => throw new ArgumentException($"{name} is no JSON value."),
            };
            if (node is not null)
            {
                result[name] = node;
            }
        }

        return result;
    }

    private static string Camel(Enum value)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }

    private static string Say(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }
}
