// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>The chains of the paragraph and bullet properties (spec 11 section 6.1.3).</summary>
internal static class ParagraphChains
{
    internal static TextPropertyChain<Bullet> Bullet => LazyInitializer.EnsureInitialized(ref field, static () => Reference(ParagraphProperty.Bullet, static paragraph => paragraph.Bullet, TextDefaults.Bullet));

    internal static TextPropertyChain<BulletColor> BulletColor => LazyInitializer.EnsureInitialized(ref field, static () =>
        Reference(ParagraphProperty.BulletColor, static paragraph => paragraph.BulletColor, TextDefaults.BulletColor));

    internal static TextPropertyChain<BulletSize> BulletSize => LazyInitializer.EnsureInitialized(ref field, static () =>
        Reference(ParagraphProperty.BulletSize, static paragraph => paragraph.BulletSize, TextDefaults.BulletSize));

    internal static TextPropertyChain<BulletTypeface> BulletFont => LazyInitializer.EnsureInitialized(ref field, static () =>
        Reference(ParagraphProperty.BulletFont, static paragraph => paragraph.BulletFont, TextDefaults.BulletFont));

    private static TextPropertyChain<Length> MarginLeft => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.MarginLeft, static paragraph => paragraph.MarginLeft, Length.Zero));

    private static TextPropertyChain<Length> MarginRight => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.MarginRight, static paragraph => paragraph.MarginRight, Length.Zero));

    private static TextPropertyChain<Length> Indent => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.Indent, static paragraph => paragraph.Indent, Length.Zero));

    private static TextPropertyChain<Length> TabSize => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.DefaultTabSize, static paragraph => paragraph.DefaultTabSize, TextDefaults.TabSize));

    private static TextPropertyChain<bool> RightToLeft => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.RightToLeft, static paragraph => paragraph.RightToLeft, false));

    private static TextPropertyChain<ParagraphAlignment> Alignment => LazyInitializer.EnsureInitialized(ref field, static () => TextChain.Paragraph(
        ParagraphProperty.Alignment,
        TextChain.Value<ParagraphProperties, ParagraphAlignment>(static paragraph => paragraph.Alignment),
        static query => OfficeDeviations.GetDefaultAlignment(RightToLeft.Resolve(query).Value)));

    private static TextPropertyChain<bool> EastAsianLineBreak => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.EastAsianLineBreak, static paragraph => paragraph.EastAsianLineBreak, true));

    private static TextPropertyChain<bool> LatinLineBreak => LazyInitializer.EnsureInitialized(ref field, static () => Value(ParagraphProperty.LatinLineBreak, static paragraph => paragraph.LatinLineBreak, false));

    // [MS-OI29500] 2.1.1406(d): PowerPoint hangs punctuation unless a level turns it off.
    private static TextPropertyChain<bool> HangingPunctuation => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.HangingPunctuation, static paragraph => paragraph.HangingPunctuation, true));

    private static TextPropertyChain<TextLineAlignment> FontAlignmentChain => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.TextLineAlignment, static paragraph => paragraph.TextLineAlignment, TextLineAlignment.Auto));

    private static TextPropertyChain<TextSpacing> LineSpacing => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.LineSpacing, static paragraph => paragraph.LineSpacing, TextDefaults.LineSpacing));

    private static TextPropertyChain<TextSpacing> SpaceBefore => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.SpaceBefore, static paragraph => paragraph.SpaceBefore, TextDefaults.ParagraphSpacing));

    private static TextPropertyChain<TextSpacing> SpaceAfter => LazyInitializer.EnsureInitialized(ref field, static () =>
        Value(ParagraphProperty.SpaceAfter, static paragraph => paragraph.SpaceAfter, TextDefaults.ParagraphSpacing));

    private static TextPropertyChain<IReadOnlyList<TabStop>> TabStops => LazyInitializer.EnsureInitialized(ref field, static () =>
        Reference(ParagraphProperty.TabStops, static paragraph => paragraph.TabStops, TextDefaults.TabStops));

    /// <summary>Resolves every paragraph property; the caller resolves the bullet, which depends on the content of the paragraph.</summary>
    internal static EffectiveParagraphProperties Resolve(TextQuery query, EffectiveBullet bullet)
    {
        return new EffectiveParagraphProperties(query)
        {
            Level = query.Level,
            MarginLeft = MarginLeft.Resolve(query).Value,
            MarginRight = MarginRight.Resolve(query).Value,
            Indent = Indent.Resolve(query).Value,
            Alignment = Alignment.Resolve(query).Value,
            DefaultTabSize = TabSize.Resolve(query).Value,
            RightToLeft = RightToLeft.Resolve(query).Value,
            EastAsianLineBreak = EastAsianLineBreak.Resolve(query).Value,
            LatinLineBreak = LatinLineBreak.Resolve(query).Value,
            HangingPunctuation = HangingPunctuation.Resolve(query).Value,
            TextLineAlignment = FontAlignmentChain.Resolve(query).Value,
            LineSpacing = LineSpacing.Resolve(query).Value,
            SpaceBefore = SpaceBefore.Resolve(query).Value,
            SpaceAfter = SpaceAfter.Resolve(query).Value,
            TabStops = TabStops.Resolve(query).Value is { Count: > 0 } tabs ? Array.AsReadOnly([.. tabs]) : TextDefaults.TabStops,
            Bullet = bullet,
            DefaultRun = RunChains.Resolve(query.WithRun(null)),
        };
    }

    internal static EffectiveExplanation Explain(ParagraphProperty property, TextQuery query)
    {
        return property switch
        {
            ParagraphProperty.MarginLeft => MarginLeft.Explain(query),
            ParagraphProperty.MarginRight => MarginRight.Explain(query),
            ParagraphProperty.Indent => Indent.Explain(query),
            ParagraphProperty.Alignment => Alignment.Explain(query),
            ParagraphProperty.DefaultTabSize => TabSize.Explain(query),
            ParagraphProperty.RightToLeft => RightToLeft.Explain(query),
            ParagraphProperty.EastAsianLineBreak => EastAsianLineBreak.Explain(query),
            ParagraphProperty.LatinLineBreak => LatinLineBreak.Explain(query),
            ParagraphProperty.HangingPunctuation => HangingPunctuation.Explain(query),
            ParagraphProperty.TextLineAlignment => FontAlignmentChain.Explain(query),
            ParagraphProperty.LineSpacing => LineSpacing.Explain(query),
            ParagraphProperty.SpaceBefore => SpaceBefore.Explain(query),
            ParagraphProperty.SpaceAfter => SpaceAfter.Explain(query),
            ParagraphProperty.TabStops => TabStops.Explain(query),
            ParagraphProperty.Bullet => Bullet.Explain(query),
            ParagraphProperty.BulletColor => BulletColor.Explain(query),
            ParagraphProperty.BulletSize => BulletSize.Explain(query),
            ParagraphProperty.BulletFont => BulletFont.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    private static TextPropertyChain<T> Value<T>(ParagraphProperty property, Func<ParagraphProperties, T?> read, T builtInDefault)
        where T : struct
    {
        return TextChain.Paragraph(property, TextChain.Value(read), _ => builtInDefault);
    }

    private static TextPropertyChain<T> Reference<T>(ParagraphProperty property, Func<ParagraphProperties, T?> read, T builtInDefault)
        where T : class
    {
        return TextChain.Paragraph(property, ResolutionChain.Reference(read), _ => builtInDefault);
    }
}
