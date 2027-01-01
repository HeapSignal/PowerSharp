// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>A typeface that a presentation refers to in one font slot (spec 12 FR-LYT-390), from <see cref="PresentationFonts.GetUsedFonts"/>.</summary>
/// <param name="Typeface">The typeface name, with theme references resolved.</param>
/// <param name="Slot">The font slot that names the typeface.</param>
/// <param name="CharacterCount">
/// The number of characters (code points) of runs, fields, bullets and math that this typeface formats in this slot; 0 for a typeface that is only declared, such as an
/// unused theme font or list style level. Each typeface of a chart counts the names and categories of the chart once, whichever of its elements shows them.
/// </param>
/// <param name="Refs">
/// The elements that refer to the typeface, without duplicates, in the order met: shapes, pages (for their list styles and theme fonts) and the deck (for the default text style).
/// </param>
public sealed record UsedFont(string Typeface, FontSlot Slot, int CharacterCount, IReadOnlyList<ElementRef> Refs);

/// <content>The typefaces the presentation refers to.</content>
public sealed partial class PresentationFonts
{
    /// <summary>
    /// Lists every typeface that the text, fields, bullets, math, list styles and theme fonts of the presentation refer to (slides with their charts and SmartArt, layouts,
    /// masters, notes and handout), per font slot (FR-LYT-390). No font has to be installed.
    /// </summary>
    /// <returns>The typefaces, ordered by name (ignoring case) and then by slot.</returns>
    public IReadOnlyList<UsedFont> GetUsedFonts()
    {
        return new UsedFontsCollector().Collect(_presentation);
    }

    /// <summary>
    /// Lists the characters that every typeface formats (FR-LYT-394): those of <see cref="GetUsedFonts"/>, the other case of text in capitals, and what the
    /// values of slide numbers, dates and times can have.
    /// </summary>
    /// <returns>The code points by typeface name, ignoring case; a typeface without text is not in it.</returns>
    internal IReadOnlyDictionary<string, SortedSet<int>> GetUsedCharacters()
    {
        var characters = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        _ = new UsedFontsCollector(characters).Collect(_presentation);
        return characters;
    }
}

// One walk of the presentation. Names that differ only in case are one font; the first spelling met is kept.
internal sealed class UsedFontsCollector(Dictionary<string, SortedSet<int>>? characters = null)
{
    // A field shows another value on the next page or day than the one that is stored with it.
    private const string FieldDigits = "0123456789";
    private const string FieldText = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

    // What the number formats of the cultures put into numbers besides ASCII: spaces, a minus sign, quotation marks and currency signs.
    private const string NumberMarks = "\u00A0\u202F\u2212\u2019\u2013\u066B\u066C\u00A3\u00A5\u20AC";

    // The SYMBOL_CHARSET value of a:sym@charset and a:buFont@charset.
    private const byte SymbolCharset = 2;

    // The key of what PageMemo keeps for Visit.
    private static readonly object s_fontsOfPage = new();

    private readonly Dictionary<(string Name, FontSlot Slot), Entry> _entries = new(KeyComparer.Instance);

    public IReadOnlyList<UsedFont> Collect(Presentation presentation)
    {
        AddListStyle(presentation.DefaultTextStyle, presentation.Masters.Count > 0 ? presentation.Masters[0].GetEffectiveTheme() : null, ElementRef.Deck);
        PageMemo? memo = characters is null ? PageMemo.For(presentation) : null;
        foreach (Slide slide in presentation.Slides)
        {
            Visit(slide, memo);
            if (slide.Notes is { } notes)
            {
                Visit(notes, memo);
            }
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            Visit(master, memo);
            VisitMasterStyles(master);
            foreach (SlideLayout layout in master.Layouts)
            {
                Visit(layout, memo);
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            VisitPage(notesMaster);
            EffectiveTheme theme = notesMaster.GetEffectiveTheme();
            ElementRef page = RefOf(notesMaster);
            AddListStyle(notesMaster.NotesStyle, theme, page);
            AddThemeFonts(theme, page);
        }

        if (presentation.HandoutMaster is { } handout)
        {
            VisitPage(handout);
            AddThemeFonts(handout.GetEffectiveTheme(), RefOf(handout));
        }

        var result = new List<UsedFont>(_entries.Count);
        foreach (((string _, FontSlot slot), Entry entry) in _entries)
        {
            result.Add(new UsedFont(entry.Typeface, slot, entry.Count, entry.Refs.AsReadOnly()));
        }

        result.Sort(static (a, b) =>
        {
            int c = StringComparer.OrdinalIgnoreCase.Compare(a.Typeface, b.Typeface);
            return c != 0 ? c : a.Slot.CompareTo(b.Slot);
        });
        return result.AsReadOnly();
    }

    private static ElementRef RefOf(SlideBase page)
    {
        return ElementRef.TryOf(page, out ElementRef? reference) ? reference : ElementRef.Deck;
    }

    // What a page refers to stays the same until the page changes: its shapes hold their text and their own formatting, and the rest is shared by all pages.
    private void Visit(SlideBase page, PageMemo? memo)
    {
        if (memo is null)
        {
            VisitPage(page);
            return;
        }

        PageFont[] fonts = memo.Get(page, s_fontsOfPage, static page =>
        {
            var collector = new UsedFontsCollector();
            collector.VisitPage(page);
            return (PageFont[])[.. collector._entries.Select(static entry => new PageFont(entry.Value.Typeface, entry.Key.Slot, entry.Value.Count, [.. entry.Value.Refs]))];
        });
        foreach (PageFont font in fonts)
        {
            Entry entry = GetEntry(font.Typeface, font.Slot);
            entry.Count += font.Count;
            entry.Add(font.Refs);
        }
    }

    private void VisitMasterStyles(SlideMaster master)
    {
        EffectiveTheme theme = master.GetEffectiveTheme();
        ElementRef page = RefOf(master);
        AddListStyle(master.TitleStyle, theme, page);
        AddListStyle(master.BodyStyle, theme, page);
        AddListStyle(master.OtherStyle, theme, page);
        AddThemeFonts(theme, page);
    }

    private void VisitPage(SlideBase page)
    {
        ElementRef pageRef = RefOf(page);
        EffectiveTheme? theme = null;
        foreach (Shape shape in page.Shapes.Shapes.Count > 0 ? page.Shapes.Descendants() : [])
        {
            ElementRef shapeRef = shape.Id == 0 || pageRef == ElementRef.Deck ? pageRef : pageRef.Append(RefStep.Shape(shape.Id));
            if (shape is ITextBodyOwner { TextBody: { } body })
            {
                VisitBody(body, theme ??= page.GetEffectiveTheme(), shapeRef);
            }
            else if (shape is Table table)
            {
                foreach (TableRow row in table.Rows)
                {
                    foreach (TableCell cell in row.Cells)
                    {
                        if (cell.TextBody is { } cellBody)
                        {
                            VisitBody(cellBody, theme ??= page.GetEffectiveTheme(), shapeRef);
                        }
                    }
                }
            }
            else if (shape is ChartShape { Chart: { IsReadable: true } chart })
            {
                AddChart(chart, theme ??= page.GetEffectiveTheme(), shapeRef);
            }
            else if (shape is DiagramShape diagram)
            {
                foreach (SmartArtItem node in diagram.Diagram.GetAllNodes())
                {
                    if (node.Point.TextBody is { } nodeBody)
                    {
                        VisitBody(nodeBody, theme ??= page.GetEffectiveTheme(), shapeRef);
                        AddDiagramBullet(nodeBody, theme);
                    }
                }
            }
        }
    }

    // A subset without the letters of a chart would show boxes in it. The names, categories and numbers of a chart are not text bodies, and which of its elements shows which of them depends on
    // its options, so every font of the chart gets all of them, and counts them once.
    private void AddChart(Chart chart, EffectiveTheme theme, ElementRef reference)
    {
        HashSet<string> texts = characters is null ? new(StringComparer.Ordinal) : new(StringComparer.Ordinal) { FieldText, NumberMarks };
        var counted = new HashSet<(string?, string?, string?)>();
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            if (holder is ChartText { Rich: null } text)
            {
                _ = texts.Add(text.PlainText);
            }
            else if (holder is ChartValues values)
            {
                ChartValueContent content = values.Content;
                texts.UnionWith(content.Levels.SelectMany(static level => level).OfType<string>());
                texts.UnionWith((content.NonNumericTexts ?? new Dictionary<int, string>()).Values);
                if (characters is not null)
                {
                    _ = texts.Add(content.FormatCode ?? string.Empty);
                }
            }
        }

        texts.UnionWith(chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList).SelectMany(static series => series.TrendlineList).Select(static trendline => trendline.Name).OfType<string>());
        foreach (TextBody body in ChartImages.TextsOf(chart))
        {
            if (body.Parent is not ChartTextAppearance format)
            {
                VisitBody(body, theme, reference);
            }
            else if (format.IsPresent || ReferenceEquals(format, chart.TextFormat))
            {
                EffectiveRunProperties run = format.GetEffective();

                // A chart that shows only numbers refers to its font all the same.
                Add(GetTypeface(run.Latin, FontSlot.Latin, UnicodeScript.Common, run, theme), FontSlot.Latin, 0, reference);
                if (characters is not null || counted.Add((run.Latin?.Typeface, run.EastAsian?.Typeface, run.ComplexScript?.Typeface)))
                {
                    foreach (string text in texts)
                    {
                        AddText(text, run, theme, reference);
                    }
                }
            }
        }

        foreach (Shape shape in ChartImages.ShapesOf(chart))
        {
            if (shape is ITextBodyOwner { TextBody: { } body })
            {
                VisitBody(body, theme, reference);
            }
        }
    }

    // The layout gives nodes of deeper levels a bullet that is not in their text.
    private void AddDiagramBullet(TextBody body, EffectiveTheme theme)
    {
        if (characters is null)
        {
            return;
        }

        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            EffectiveRunProperties effective = run.GetEffective();
            AddCharacter(GetTypeface(effective.Latin, FontSlot.Latin, UnicodeScript.Common, effective, theme), new Rune('\u2022'), capitals: false);
        }
    }

    private void VisitBody(TextBody body, EffectiveTheme theme, ElementRef reference)
    {
        AddListStyle(body.ListStyleForReading, theme, reference);
        foreach (Paragraph paragraph in body.ParagraphNodes)
        {
            AddDeclared(paragraph.PropertiesOrNull?.DefaultRunPropertiesOrNull, theme, reference);
            AddDeclared(paragraph.EndProperties, theme, reference);
            EffectiveRunProperties? first = null;
            foreach (InlineItem item in paragraph.ItemNodes)
            {
                switch (item)
                {
                    case Run run:
                        AddDeclared(run.Properties, theme, reference);
                        EffectiveRunProperties effective = RunChains.Read(run);
                        first ??= run.Text.Length > 0 ? effective : null;
                        AddText(run.Text, effective, theme, reference);
                        break;
                    case TextField field:
                        AddDeclared(field.Properties, theme, reference);
                        EffectiveRunProperties fieldEffective = field.GetEffective();
                        first ??= field.CachedText.Length > 0 ? fieldEffective : null;
                        AddText(field.CachedText, fieldEffective, theme, reference);
                        AddFieldCharacters(field, fieldEffective, theme);
                        break;
                    case LineBreak lineBreak:
                        AddDeclared(lineBreak.Properties, theme, reference);
                        break;
                    case EquationItem math:
                        AddMath(math, theme, reference);
                        break;
                }
            }

            AddBullet(paragraph, first, theme, reference);
        }
    }

    // Each character goes to the slot of the core Unicode tables and counts for the typeface of that slot.
    private void AddText(string text, EffectiveRunProperties run, EffectiveTheme theme, ElementRef reference)
    {
        if (text.Length == 0)
        {
            return;
        }

        Span<FontSlot> slots = text.Length <= 256 ? stackalloc FontSlot[text.Length] : new FontSlot[text.Length];
        CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
        UnicodeScript script = FirstScript(text);

        // The typeface follows from the slot and the script, which most characters share with the one in front of them.
        string? typeface = null;
        FontSlot slot = default;
        int count = 0;
        for (int i = 0; i < text.Length;)
        {
            _ = Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length);
            UnicodeScript own = ScriptOf(rune);
            bool isNext = IsStrong(own) && own != script;
            if (isNext)
            {
                script = own;
            }

            if (i == 0 || isNext || slots[i] != slot)
            {
                Flush();
                slot = slots[i];
                ResolvedTextFont? font = slot switch
                {
                    FontSlot.EastAsian => run.EastAsian,
                    FontSlot.ComplexScript => run.ComplexScript,
                    FontSlot.Symbol => run.Symbol,
                    _ => run.Latin,
                };
                typeface = font is null ? null : GetTypeface(font, slot, script, run, theme);
            }

            if (typeface is not null)
            {
                count++;
                AddCharacter(typeface, rune, run.Caps is TextCaps.All or TextCaps.Small);
            }

            i += length;
        }

        Flush();

        void Flush()
        {
            if (count > 0)
            {
                Add(typeface!, slot, count, reference);
                count = 0;
            }
        }
    }

    private static UnicodeScript ScriptOf(Rune rune)
    {
        return rune.IsAscii ? char.IsAsciiLetter((char)rune.Value) ? UnicodeScript.Latin : UnicodeScript.Common : CoreUnicode.GetScript(rune.Value);
    }

    // The digits, spaces and marks of a text have the script of the letters in front of them, at its start that of the first ones.
    private static UnicodeScript FirstScript(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (ScriptOf(rune) is var script && IsStrong(script))
            {
                return script;
            }
        }

        return UnicodeScript.Common;
    }

    private static bool IsStrong(UnicodeScript script)
    {
        return script is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown);
    }

    private static string GetTypeface(ResolvedTextFont font, FontSlot slot, UnicodeScript script, EffectiveRunProperties run, EffectiveTheme theme)
    {
        return font.ThemeReference is { } themed && (slot == FontSlot.Latin || font.Typeface.Length == 0)
            ? ThemeScripts.Resolve(theme, themed, slot, script, run.Language, run.AlternateLanguage) ?? font.Typeface
            : font.Typeface;
    }

    private void AddFieldCharacters(TextField field, EffectiveRunProperties run, EffectiveTheme theme)
    {
        if (characters is null)
        {
            return;
        }

        string typeface = GetTypeface(run.Latin, FontSlot.Latin, UnicodeScript.Common, run, theme);
        foreach (Rune rune in (field.Type.Kind == FieldKind.DateTime ? FieldText : FieldDigits).EnumerateRunes())
        {
            AddCharacter(typeface, rune, capitals: false);
        }
    }

    private void AddCharacter(string typeface, Rune rune, bool capitals)
    {
        if (characters is null || typeface.Length == 0 || Rune.IsControl(rune))
        {
            return;
        }

        if (!characters.TryGetValue(typeface, out SortedSet<int>? set))
        {
            set = [];
            characters.Add(typeface, set);
        }

        _ = set.Add(rune.Value);
        if (capitals)
        {
            foreach (Rune capital in rune.ToString().ToUpperInvariant().EnumerateRunes())
            {
                _ = set.Add(capital.Value);
            }
        }
    }

    // A bullet is drawn only on a paragraph that has text; its characters are those of the label.
    private void AddBullet(Paragraph paragraph, EffectiveRunProperties? text, EffectiveTheme theme, ElementRef reference)
    {
        if (paragraph.PropertiesOrNull?.BulletFont is BulletTypeface.Explicit declared)
        {
            AddDeclaredFont(declared.Font, FontSlot.Latin, theme, reference);
        }

        if (text is null || !BulletResolver.IsVisible(paragraph))
        {
            return;
        }

        EffectiveBullet bullet = paragraph.GetEffectiveBullet();
        string? label = bullet.Kind == BulletKind.Character ? bullet.Character : bullet.Label;
        if (!bullet.IsVisible || string.IsNullOrEmpty(label))
        {
            return;
        }

        if (bullet.FontFollowsText || bullet.Font is not { } font)
        {
            AddText(label, text, theme, reference);
            return;
        }

        var slots = new FontSlot[label.Length];
        CoreUnicode.ClassifyFontSlots(label, slots, text.Language, text.AlternateLanguage, hasSymbolFont: true);
        for (int i = 0; i < label.Length;)
        {
            _ = Rune.DecodeFromUtf16(label.AsSpan(i), out Rune rune, out int length);
            AddCharacter(font.Typeface, rune, capitals: false);
            Add(font.Typeface, font.Declared.Charset == SymbolCharset ? FontSlot.Symbol : slots[i], 1, reference);
            i += length;
        }
    }

    // Math text takes the Latin font of its drawing properties, else the math font.
    private void AddMath(EquationItem math, EffectiveTheme theme, ElementRef reference)
    {
        var zones = new List<EquationZone>();
        if (math.Content is EquationParagraph paragraph)
        {
            zones.AddRange(paragraph.Zones);
        }
        else if (math.Content is EquationZone zone)
        {
            zones.Add(zone);
        }

        var pending = new Stack<EquationNode>();
        var arguments = new List<EquationArgument>();
        foreach (EquationZone zone in zones)
        {
            foreach (EquationNode node in zone.Nodes)
            {
                pending.Push(node);
            }
        }

        while (pending.Count > 0)
        {
            EquationNode node = pending.Pop();
            if (node is EquationRun run)
            {
                string typeface = EquationRun.DefaultMathFont;
                if (run.DeclaredDrawingProperties?.Latin is { } latin)
                {
                    typeface = latin.ThemeReference is { } themed ? theme.ResolveTypeface(themed, script: null) ?? typeface : latin.Typeface;
                }

                int count = 0;
                foreach (Rune rune in run.Text.EnumerateRunes())
                {
                    count++;
                    AddCharacter(typeface, rune, capitals: false);
                }

                Add(typeface, FontSlot.Latin, count, reference);
                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (EquationArgument argument in arguments)
            {
                foreach (EquationNode child in argument.Nodes)
                {
                    pending.Push(child);
                }
            }
        }
    }

    private void AddListStyle(ListStyle style, EffectiveTheme? theme, ElementRef reference)
    {
        for (int level = -1; level <= 8; level++)
        {
            ParagraphProperties? properties = level < 0 ? style.DefaultLevel : style.GetLevel(level);
            if (properties is null)
            {
                continue;
            }

            AddDeclared(properties.DefaultRunPropertiesOrNull, theme, reference);
            if (properties.BulletFont is BulletTypeface.Explicit bulletFont)
            {
                AddDeclaredFont(bulletFont.Font, FontSlot.Latin, theme, reference);
            }
        }
    }

    private void AddDeclared(RunProperties? properties, EffectiveTheme? theme, ElementRef reference)
    {
        if (properties is null || properties.DeclaresNothing())
        {
            return;
        }

        AddDeclaredFont(properties.Latin, FontSlot.Latin, theme, reference);
        AddDeclaredFont(properties.EastAsian, FontSlot.EastAsian, theme, reference);
        AddDeclaredFont(properties.ComplexScript, FontSlot.ComplexScript, theme, reference);
        AddDeclaredFont(properties.Symbol, FontSlot.Symbol, theme, reference);
    }

    private void AddDeclaredFont(TextFont? font, FontSlot slot, EffectiveTheme? theme, ElementRef reference)
    {
        if (font is null)
        {
            return;
        }

        string? typeface = font.ThemeReference is { } themed ? theme?.ResolveTypeface(themed, script: null) : font.Typeface;
        Add(typeface, slot, 0, reference);
    }

    private void AddThemeFonts(EffectiveTheme theme, ElementRef reference)
    {
        ThemeFonts fonts = theme.Fonts;
        foreach (ThemeFontList collection in (ReadOnlySpan<ThemeFontList>)[fonts.Major, fonts.Minor])
        {
            Add(collection.Latin.Typeface, FontSlot.Latin, 0, reference);
            Add(collection.EastAsian.Typeface, FontSlot.EastAsian, 0, reference);
            Add(collection.ComplexScript.Typeface, FontSlot.ComplexScript, 0, reference);
        }
    }

    private void Add(string? typeface, FontSlot slot, int count, ElementRef reference)
    {
        if (string.IsNullOrEmpty(typeface))
        {
            return;
        }

        Entry entry = GetEntry(typeface, slot);
        entry.Count += count;
        entry.Add([reference]);
    }

    private Entry GetEntry(string typeface, FontSlot slot)
    {
        if (!_entries.TryGetValue((typeface, slot), out Entry? entry))
        {
            entry = new Entry(typeface);
            _entries.Add((typeface, slot), entry);
        }

        return entry;
    }

    private sealed class PageFont(string typeface, FontSlot slot, int count, ElementRef[] refs)
    {
        public string Typeface { get; } = typeface;

        public FontSlot Slot { get; } = slot;

        public int Count { get; } = count;

        public ElementRef[] Refs { get; } = refs;
    }

    private sealed class Entry(string typeface)
    {
        public string Typeface { get; } = typeface;

        public int Count { get; set; }

        public List<ElementRef> Refs { get; } = [];

        private readonly HashSet<ElementRef> _seen = [];
        private ElementRef? _last;

        public void Add(ReadOnlySpan<ElementRef> references)
        {
            foreach (ElementRef reference in references)
            {
                // The characters of one shape come one after another.
                if (!ReferenceEquals(reference, _last) && _seen.Add(reference))
                {
                    Refs.Add(reference);
                }

                _last = reference;
            }
        }
    }

    private sealed class KeyComparer : IEqualityComparer<(string Name, FontSlot Slot)>
    {
        public static KeyComparer Instance { get; } = new();

        public bool Equals((string Name, FontSlot Slot) x, (string Name, FontSlot Slot) y)
        {
            return x.Slot == y.Slot && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
        }

        public int GetHashCode((string Name, FontSlot Slot) obj)
        {
            return HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name), obj.Slot);
        }
    }
}
