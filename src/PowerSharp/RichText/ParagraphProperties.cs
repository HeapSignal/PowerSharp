// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The properties of a paragraph (<c>a:pPr</c>), of the default of a list style (<c>a:defPPr</c>) or of one of its nine levels
/// (<c>a:lvl1pPr</c> to <c>a:lvl9pPr</c>); <c>CT_TextParagraphProperties</c>, spec 11 section 3.3, FR-TXT-040 to FR-TXT-049,
/// FR-TXT-060 to FR-TXT-064, SR-TXT-040 to SR-TXT-064. Every member is a nullable declared value: <see langword="null"/>
/// means that the paragraph declares nothing and inherits the value (AP3); the effective values come from the inheritance
/// chain (spec 11 section 6.1.3), not from this class.
/// </summary>
/// <remarks>
/// <para>
/// A setter validates its value and throws. An enumeration property holds a schema member or <see langword="null"/>; a token
/// of a file that is not in the schema is kept with its raw token (SR-TXT-167), readable through the <c>…RawToken</c>
/// property while the property reads the <c>Unknown</c> member.
/// </para>
/// <para>
/// The bullet has four independent groups: <see cref="BulletColor"/>, <see cref="BulletSize"/>, <see cref="BulletFont"/> and
/// <see cref="Bullet"/> (FR-TXT-060). Each setter that changes a value records one mutation of the presentation
/// (FR-ARC-031); assigning the value a property already holds changes nothing.
/// </para>
/// </remarks>
public sealed class ParagraphProperties : ModelNode
{
    // ST_TextMargin and ST_TextIndent: 0..51206400 EMU, and -51206400..51206400 EMU.
    private const long MaxMarginEmu = 51_206_400;
    private const long MaxCoordinate32Emu = int.MaxValue;

    private const int MarginLeftPlace = 0;
    private const int MarginRightPlace = 1;
    private const int IndentPlace = 2;
    private const int DefaultTabSizePlace = 3;

    private const int RightToLeftPlace = 0;
    private const int EastAsianLineBreakPlace = 1;
    private const int LatinLineBreakPlace = 2;
    private const int HangingPunctuationPlace = 3;

    private const int AlignmentPlace = 0;
    private const int FontAlignmentPlace = 1;

    // The level, the lengths, the flags and the alignments, in few bytes.
    private PackedTextValues _bag;

    // The spacing, the bullet and the tab stops; null for the many paragraphs that declare none of them.
    private ParagraphExtras? _extras;

    private RunProperties? _defaultRunProperties;

    /// <summary>Initializes paragraph properties that declare nothing, which is <c>&lt;a:pPr/&gt;</c>.</summary>
    public ParagraphProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>lvl</c>: the outline level of the paragraph, from 0 to 8 (FR-TXT-041). It has no effect
    /// inside a list style, which fixes the level by its element. <see langword="null"/> when undeclared, which is level 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 8.</exception>
    public int? Level
    {
        get => _bag.Small - 1;
        set
        {
            if (value is { } level && (level < 0 || level > 8))
            {
                throw new ArgumentOutOfRangeException(nameof(value), level, "A paragraph level must be from 0 to 8.");
            }

            if ((value ?? 0) != (Level ?? 0) && Parent is Paragraph { Body: { } body } paragraph)
            {
                ChangeLevel(body, paragraph, value);
                return;
            }

            Store(_bag.WithSmall(value + 1));
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>marL</c>: the left margin, from 0 to 51206400 EMU (FR-TXT-042). <see langword="null"/>
    /// when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 51206400 EMU.</exception>
    public Length? MarginLeft
    {
        get => _bag.GetLength(MarginLeftPlace);
        set => Store(_bag.WithLength(MarginLeftPlace, CheckMargin(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared <c>marR</c>: the right margin, from 0 to 51206400 EMU (FR-TXT-042). <see langword="null"/>
    /// when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 51206400 EMU.</exception>
    public Length? MarginRight
    {
        get => _bag.GetLength(MarginRightPlace);
        set => Store(_bag.WithLength(MarginRightPlace, CheckMargin(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared <c>indent</c>: the indent of the first line relative to <see cref="MarginLeft"/>, from
    /// -51206400 to 51206400 EMU (FR-TXT-042). <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside -51206400 to 51206400 EMU.</exception>
    public Length? Indent
    {
        get => _bag.GetLength(IndentPlace);
        set
        {
            if (value is { } indent && (indent.Emu < -MaxMarginEmu || indent.Emu > MaxMarginEmu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), indent, "An indent must be from -51206400 to 51206400 EMU.");
            }

            Store(_bag.WithLength(IndentPlace, value));
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>algn</c>: the horizontal alignment (FR-TXT-043). <see langword="null"/> when undeclared;
    /// the schema default is <see cref="ParagraphAlignment.Left"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ParagraphAlignment"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="ParagraphAlignment.Unknown"/>, which only a file token sets.</exception>
    public ParagraphAlignment? Alignment
    {
        get => (ParagraphAlignment?)_bag.GetEnum(AlignmentPlace);
        set => Store(AlignmentPlace, TextEnumSlot<ParagraphAlignment>.FromValue(TextTokens.Alignment, value, nameof(value)));
    }

    /// <summary>Gets the token of an <see cref="Alignment"/> that is <see cref="ParagraphAlignment.Unknown"/>, or <see langword="null"/>.</summary>
    public string? AlignmentRawToken => _bag.GetToken(AlignmentPlace);

    /// <summary>
    /// Gets or sets the declared <c>defTabSz</c>: the distance of the default tab stops (FR-TXT-047). <see langword="null"/>
    /// when undeclared; the schema default is 914400 EMU (1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value.</exception>
    public Length? DefaultTabSize
    {
        get => _bag.GetLength(DefaultTabSizePlace);
        set
        {
            if (value is { } size && (size.Emu < 0 || size.Emu > MaxCoordinate32Emu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), size, "The default tab size must be zero or more and fit in a signed 32-bit EMU value.");
            }

            Store(_bag.WithLength(DefaultTabSizePlace, value));
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>rtl</c>: whether the paragraph runs from right to left (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RightToLeft
    {
        get => _bag.GetFlag(RightToLeftPlace);
        set => Store(_bag.WithFlag(RightToLeftPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>eaLnBrk</c>: whether East Asian line breaking rules apply (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? EastAsianLineBreak
    {
        get => _bag.GetFlag(EastAsianLineBreakPlace);
        set => Store(_bag.WithFlag(EastAsianLineBreakPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>latinLnBrk</c>: whether a Latin word may break across lines (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? LatinLineBreak
    {
        get => _bag.GetFlag(LatinLineBreakPlace);
        set => Store(_bag.WithFlag(LatinLineBreakPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>hangingPunct</c>: whether punctuation may hang past the margin (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? HangingPunctuation
    {
        get => _bag.GetFlag(HangingPunctuationPlace);
        set => Store(_bag.WithFlag(HangingPunctuationPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>fontAlgn</c>: the vertical alignment of fonts of different sizes on a line (FR-TXT-048).
    /// <see langword="null"/> when undeclared; the schema default is <see cref="RichText.TextLineAlignment.Auto"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="RichText.TextLineAlignment"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="RichText.TextLineAlignment.Unknown"/>, which only a file token sets.</exception>
    public TextLineAlignment? TextLineAlignment
    {
        get => (TextLineAlignment?)_bag.GetEnum(FontAlignmentPlace);
        set => Store(FontAlignmentPlace, TextEnumSlot<TextLineAlignment>.FromValue(TextTokens.FontAlign, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="TextLineAlignment"/> that is <see cref="RichText.TextLineAlignment.Unknown"/>, or <see langword="null"/>.</summary>
    public string? FontAlignmentRawToken => _bag.GetToken(FontAlignmentPlace);

    /// <summary>
    /// Gets or sets the declared <c>a:lnSpc</c>: the line spacing as a percentage or a distance in points, the declared form
    /// kept (FR-TXT-044). <see langword="null"/> when undeclared; the schema default is 100 %.
    /// </summary>
    public TextSpacing? LineSpacing
    {
        get => _extras?.LineSpacing;
        set => Store(Extras with { LineSpacing = value });
    }

    /// <summary>
    /// Gets or sets the declared <c>a:spcBef</c>: the space before the paragraph (FR-TXT-044). <see langword="null"/> when
    /// undeclared; the schema default is 0 pt.
    /// </summary>
    public TextSpacing? SpaceBefore
    {
        get => _extras?.SpaceBefore;
        set => Store(Extras with { SpaceBefore = value });
    }

    /// <summary>
    /// Gets or sets the declared <c>a:spcAft</c>: the space after the paragraph (FR-TXT-044). <see langword="null"/> when
    /// undeclared; the schema default is 0 pt.
    /// </summary>
    public TextSpacing? SpaceAfter
    {
        get => _extras?.SpaceAfter;
        set => Store(Extras with { SpaceAfter = value });
    }

    /// <summary>
    /// Gets or sets the declared bullet colour group (<c>a:buClrTx</c> or <c>a:buClr</c>), which inherits independently of the
    /// other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletColor? BulletColor
    {
        get => _extras?.BulletColor;
        set => Store(Extras with { BulletColor = value });
    }

    /// <summary>
    /// Gets or sets the declared bullet size group (<c>a:buSzTx</c>, <c>a:buSzPct</c> or <c>a:buSzPts</c>), which inherits
    /// independently of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletSize? BulletSize
    {
        get => _extras?.BulletSize;
        set => Store(Extras with { BulletSize = value });
    }

    /// <summary>
    /// Gets or sets the declared bullet typeface group (<c>a:buFontTx</c> or <c>a:buFont</c>), which inherits independently
    /// of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public BulletTypeface? BulletFont
    {
        get => _extras?.BulletFont;
        set => Store(Extras with { BulletFont = value });
    }

    /// <summary>
    /// Gets or sets the declared bullet kind group (<c>a:buNone</c>, <c>a:buAutoNum</c>, <c>a:buChar</c> or <c>a:buBlip</c>),
    /// which inherits independently of the other bullet groups (FR-TXT-060). <see langword="null"/> when undeclared.
    /// </summary>
    public Bullet? Bullet
    {
        get => _extras?.Bullet;
        set => Store(Extras with { Bullet = value });
    }

    /// <summary>
    /// Gets the declared tab stops (<c>a:tabLst</c>). <see langword="null"/> means that no list is declared and the paragraph
    /// inherits it; an empty list is a declared empty <c>&lt;a:tabLst/&gt;</c> (FR-TXT-046). The list is a snapshot that does
    /// not change; read the property again after a change. Change the tab stops with <see cref="SetTabStops"/>,
    /// <see cref="AddTabStop"/> and <see cref="RemoveTabStop"/>.
    /// </summary>
    public IReadOnlyList<TabStop>? TabStops => _extras?.TabStops;

    /// <summary>
    /// Gets the default run properties of the paragraph (<c>a:defRPr</c>), which exist on every property set and take part in
    /// run inheritance (FR-TXT-049). They declare nothing until a value is set.
    /// </summary>
    /// <remarks>They are allocated the first time they are read, because most paragraphs declare none. It is safe to read them from several threads, also the first time.</remarks>
    public RunProperties DefaultRunProperties
    {
        get
        {
            RunProperties? existing = Volatile.Read(ref _defaultRunProperties);
            if (existing is not null)
            {
                return existing;
            }

            RunProperties created = Adopt(new RunProperties());
            return Interlocked.CompareExchange(ref _defaultRunProperties, created, null) ?? created;
        }
    }

    /// <summary>Gets <see cref="DefaultRunProperties"/> when they were read or declared before, or <see langword="null"/>, which means that they declare nothing. Does not allocate.</summary>
    internal RunProperties? DefaultRunPropertiesOrNull => Volatile.Read(ref _defaultRunProperties);

    /// <summary>Gives properties that no text body has yet other default run properties.</summary>
    /// <param name="properties">The run properties, which have no owner.</param>
    internal void LoadDefaultRunProperties(RunProperties properties)
    {
        Volatile.Write(ref _defaultRunProperties, Adopt(properties));
    }

    /// <summary>
    /// Replaces the declared tab stops. The list is sorted by position; of several tab stops at one position the last one
    /// stays (FR-TXT-045).
    /// </summary>
    /// <param name="tabStops">The tab stops in any order, or <see langword="null"/> to declare no list. An empty sequence declares an empty list.</param>
    /// <exception cref="ArgumentException">More than 32 distinct positions are given.</exception>
    public void SetTabStops(IEnumerable<TabStop>? tabStops)
    {
        ReplaceTabStops(tabStops is null ? null : TabStopList.Normalize(tabStops, nameof(tabStops)));
    }

    /// <summary>
    /// Adds a tab stop to the declared list, which is declared by this call when it was not: the list stays sorted, and a tab
    /// stop already at the position is replaced (FR-TXT-045).
    /// </summary>
    /// <param name="tabStop">The tab stop.</param>
    /// <exception cref="ArgumentException">The list already holds 32 tab stops at other positions.</exception>
    public void AddTabStop(TabStop tabStop)
    {
        ReplaceTabStops((TabStopsOrNull ?? TabStopList.Empty).With(tabStop));
    }

    /// <summary>
    /// Removes the tab stop at a position. The list stays declared, also when it becomes empty; use <see cref="SetTabStops"/>
    /// with <see langword="null"/> to declare no list.
    /// </summary>
    /// <param name="position">The position of the tab stop.</param>
    /// <returns><see langword="true"/> when a tab stop was removed.</returns>
    public bool RemoveTabStop(Length position)
    {
        if (TabStopsOrNull is null)
        {
            return false;
        }

        TabStopList without = TabStopsOrNull.Without(position);
        if (ReferenceEquals(without, TabStopsOrNull))
        {
            return false;
        }

        ReplaceTabStops(without);
        return true;
    }

    /// <summary>Sets <see cref="Alignment"/> from a token of a file: a schema token sets its member, any other sets <see cref="ParagraphAlignment.Unknown"/> and keeps the token.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetAlignmentToken(string token)
    {
        Store<ParagraphAlignment>(AlignmentPlace, TextEnumSlot<ParagraphAlignment>.FromToken(TextTokens.Alignment, token, nameof(token)));
    }

    /// <summary>Sets <see cref="TextLineAlignment"/> from a token of a file; see <see cref="SetAlignmentToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetFontAlignmentToken(string token)
    {
        Store<TextLineAlignment>(FontAlignmentPlace, TextEnumSlot<TextLineAlignment>.FromToken(TextTokens.FontAlign, token, nameof(token)));
    }

    /// <summary>
    /// Sets <see cref="DefaultTabSize"/> as a file declares it. A file may hold a negative value, which the loader keeps
    /// (FR-TXT-047); the public setter rejects it.
    /// </summary>
    /// <param name="value">The value, or <see langword="null"/> when undeclared.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value does not fit in a signed 32-bit EMU value.</exception>
    internal void LoadDefaultTabSize(Length? value)
    {
        if (value is { } size && !size.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(nameof(value), size, "The default tab size must fit in a signed 32-bit EMU value.");
        }

        Store(_bag.WithLength(DefaultTabSizePlace, value));
    }

    /// <summary>
    /// Sets the tab stops as a file declares them: the declared order and count are kept, with duplicates and more than 32
    /// stops (FR-TXT-045, SR-TXT-054). The next call of <see cref="SetTabStops"/> or <see cref="AddTabStop"/> normalizes them.
    /// </summary>
    /// <param name="tabStops">The tab stops as declared, or <see langword="null"/> when no list is declared.</param>
    internal void LoadTabStops(IEnumerable<TabStop>? tabStops)
    {
        ReplaceTabStops(tabStops is null ? null : TabStopList.FromFile(tabStops, nameof(tabStops)));
    }

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>
    /// Creates a detached copy that declares the same values, holds a copy of <see cref="DefaultRunProperties"/> and the same
    /// preserved payloads (spec 11 section 6.6). The declared values are immutable, and the tab stop list is an immutable
    /// snapshot, so the copy shares them; it shares no node with this instance.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    internal ParagraphProperties Clone()
    {
        var copy = new ParagraphProperties
        {
            _bag = _bag,
            _extras = _extras,
        };
        if (DefaultRunPropertiesOrNull is { } defaultRunProperties)
        {
            copy._defaultRunProperties = copy.Adopt(defaultRunProperties.Clone());

            // That an a:defRPr which declares nothing was in the file goes with every copy.
            ListStyleMapper.CopyReadState(defaultRunProperties, copy._defaultRunProperties);
        }

        PreservedContent? preserved = PreservedOrNull;
        if (preserved is { Count: > 0 })
        {
            foreach (PreservedPayload payload in preserved)
            {
                copy.Preserved.Add(payload);
            }
        }

        return copy;
    }

    private TabStopList? TabStopsOrNull => _extras?.TabStops;

    private ParagraphExtras Extras => _extras ?? ParagraphExtras.None;

    private void Store<TEnum>(int place, TextEnumSlot<TEnum>? slot)
        where TEnum : unmanaged, Enum
    {
        Store(_bag.WithEnum(place, slot));
    }

    private void Store(PackedTextValues next)
    {
        _ = ModelProperty.Set(this, ref _bag, next);
    }

    private void Store(ParagraphExtras next)
    {
        _ = ModelProperty.Set(this, ref _extras, next == ParagraphExtras.None ? null : next);
    }

    private static Length? CheckMargin(Length? value, string paramName)
    {
        if (value is { } margin && (margin.Emu < 0 || margin.Emu > MaxMarginEmu))
        {
            throw new ArgumentOutOfRangeException(paramName, margin, "A margin must be from 0 to 51206400 EMU.");
        }

        return value;
    }

    private void ReplaceTabStops(TabStopList? next)
    {
        if (TabStopsOrNull is null ? next is null : next is not null && TabStopsOrNull.HasSameItems(next))
        {
            return;
        }

        Store(Extras with { TabStops = next });
    }

    // The closure of its own, so that a paragraph without a body makes none.
    private void ChangeLevel(TextBody body, Paragraph paragraph, int? value)
    {
        body.ChangeLevel(paragraph, () => Store(_bag.WithSmall(value + 1)));
    }

    private sealed record ParagraphExtras(
        TextSpacing? LineSpacing, TextSpacing? SpaceBefore, TextSpacing? SpaceAfter, BulletColor? BulletColor, BulletSize? BulletSize, BulletTypeface? BulletFont, Bullet? Bullet, TabStopList? TabStops)
    {
        internal static ParagraphExtras None { get; } = new(null, null, null, null, null, null, null, null);
    }
}
