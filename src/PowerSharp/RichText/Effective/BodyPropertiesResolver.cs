// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>Resolves the properties of a text body (spec 11 sections 6.1.4 and 6.1.5, FR-TXT-139).</summary>
internal static class BodyPropertiesResolver
{
    private static ResolutionChain<TextQuery, Angle> Rotation => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Rotation, TextChain.Value<TextBodyProperties, Angle>(static body => body.Rotation), Angle.Zero));

    private static ResolutionChain<TextQuery, bool> SpaceFirstLastParagraph => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.SpaceFirstLastParagraph, TextChain.Value<TextBodyProperties, bool>(static body => body.SpaceFirstLastParagraph), false));

    private static ResolutionChain<TextQuery, TextVerticalOverflow> VerticalOverflow => LazyInitializer.EnsureInitialized(ref field, static () =>
        Chain(TextBodyProperty.VerticalOverflow, TextChain.Value<TextBodyProperties, TextVerticalOverflow>(static body => body.VerticalOverflow), TextVerticalOverflow.Overflow));

    private static ResolutionChain<TextQuery, TextHorizontalOverflow> HorizontalOverflow => LazyInitializer.EnsureInitialized(ref field, static () =>
        Chain(TextBodyProperty.HorizontalOverflow, TextChain.Value<TextBodyProperties, TextHorizontalOverflow>(static body => body.HorizontalOverflow), TextHorizontalOverflow.Overflow));

    private static ResolutionChain<TextQuery, VerticalTextKind> VerticalType => LazyInitializer.EnsureInitialized(ref field, static () =>
        Chain(TextBodyProperty.VerticalType, TextChain.Value<TextBodyProperties, VerticalTextKind>(static body => body.VerticalType), VerticalTextKind.Horizontal, inCell: true));

    private static ResolutionChain<TextQuery, TextWrapping> Wrap => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Wrap, TextChain.Value<TextBodyProperties, TextWrapping>(static body => body.Wrap), TextWrapping.Square));

    private static ResolutionChain<TextQuery, Length> InsetLeft => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.InsetLeft, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetLeft), TextDefaults.HorizontalInset));

    private static ResolutionChain<TextQuery, Length> InsetTop => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.InsetTop, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetTop), TextDefaults.VerticalInset));

    private static ResolutionChain<TextQuery, Length> InsetRight => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.InsetRight, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetRight), TextDefaults.HorizontalInset));

    private static ResolutionChain<TextQuery, Length> InsetBottom => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.InsetBottom, TextChain.Value<TextBodyProperties, Length>(static body => body.InsetBottom), TextDefaults.VerticalInset));

    private static ResolutionChain<TextQuery, int> ColumnCount => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.ColumnCount, TextChain.Value<TextBodyProperties, int>(static body => body.ColumnCount), 1));

    private static ResolutionChain<TextQuery, Length> ColumnSpacing => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.ColumnSpacing, TextChain.Value<TextBodyProperties, Length>(static body => body.ColumnSpacing), Length.Zero));

    private static ResolutionChain<TextQuery, bool> RightToLeftColumns => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.RightToLeftColumns, TextChain.Value<TextBodyProperties, bool>(static body => body.RightToLeftColumns), false));

    private static ResolutionChain<TextQuery, bool> FromWordArt => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.FromWordArt, TextChain.Value<TextBodyProperties, bool>(static body => body.FromWordArt), false));

    private static ResolutionChain<TextQuery, TextAnchor> Anchor => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Anchor, TextChain.Value<TextBodyProperties, TextAnchor>(static body => body.Anchor), TextAnchor.Top));

    private static ResolutionChain<TextQuery, bool> AnchorCenter => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.AnchorCenter, TextChain.Value<TextBodyProperties, bool>(static body => body.AnchorCenter), false));

    private static ResolutionChain<TextQuery, bool> ForceAntialias => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.ForceAntialias, TextChain.Value<TextBodyProperties, bool>(static body => body.ForceAntialias), false));

    private static ResolutionChain<TextQuery, bool> Upright => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Upright, TextChain.Value<TextBodyProperties, bool>(static body => body.Upright), false));

    private static ResolutionChain<TextQuery, bool> CompatibleLineSpacing => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.CompatibleLineSpacing, TextChain.Value<TextBodyProperties, bool>(static body => body.CompatibleLineSpacing), false));

    private static ResolutionChain<TextQuery, TextWarp?> Warp => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Warp, TextChain.Optional<TextBodyProperties, TextWarp>(static body => body.Warp), null, inCell: true));

    private static ResolutionChain<TextQuery, Autofit> Autofit => LazyInitializer.EnsureInitialized(ref field, static () => Chain(TextBodyProperty.Autofit, ResolutionChain.Reference<TextBodyProperties, Autofit>(static body => body.Autofit), TextDefaults.Autofit));

    // The 3D members are inherited as the warp is, but a table cell has none. Only the renderer reads them.
    private static ResolutionChain<TextQuery, Scene3D?> Scene3D => LazyInitializer.EnsureInitialized(ref field, static () => Chain(nameof(TextBodyProperties.Scene3D), TextChain.Optional<TextBodyProperties, Scene3D>(static body => body.Scene3D), null));

    private static ResolutionChain<TextQuery, Text3DSpec?> Text3D => LazyInitializer.EnsureInitialized(ref field, static () => Chain(nameof(TextBodyProperties.Text3D), TextChain.Optional<TextBodyProperties, Text3DSpec>(static body => body.Text3D), null));

    /// <summary>Resolves the 3D scene and the 3D format of a text body (FR-TXT-029).</summary>
    internal static (Scene3D? Scene, Text3DSpec? Format) ResolveThreeD(TextBody body)
    {
        var query = new TextQuery(TextScope.Of(body), 0, null, null);
        return (Scene3D.Resolve(query).Value, Text3D.Resolve(query).Value);
    }

    /// <summary>Resolves every body property.</summary>
    internal static EffectiveTextBodyProperties Resolve(TextQuery query)
    {
        return new EffectiveTextBodyProperties(query)
        {
            Rotation = Rotation.Resolve(query).Value,
            SpaceFirstLastParagraph = SpaceFirstLastParagraph.Resolve(query).Value,
            VerticalOverflow = VerticalOverflow.Resolve(query).Value,
            HorizontalOverflow = HorizontalOverflow.Resolve(query).Value,
            VerticalType = VerticalType.Resolve(query).Value,
            Wrap = Wrap.Resolve(query).Value,
            InsetLeft = InsetLeft.Resolve(query).Value,
            InsetTop = InsetTop.Resolve(query).Value,
            InsetRight = InsetRight.Resolve(query).Value,
            InsetBottom = InsetBottom.Resolve(query).Value,
            ColumnCount = ColumnCount.Resolve(query).Value,
            ColumnSpacing = ColumnSpacing.Resolve(query).Value,
            RightToLeftColumns = RightToLeftColumns.Resolve(query).Value,
            FromWordArt = FromWordArt.Resolve(query).Value,
            Anchor = Anchor.Resolve(query).Value,
            AnchorCenter = AnchorCenter.Resolve(query).Value,
            ForceAntialias = ForceAntialias.Resolve(query).Value,
            Upright = Upright.Resolve(query).Value,
            CompatibleLineSpacing = CompatibleLineSpacing.Resolve(query).Value,
            Warp = Warp.Resolve(query).Value,
            Autofit = Autofit.Resolve(query).Value,
        };
    }

    internal static EffectiveExplanation Explain(TextBodyProperty property, TextQuery query)
    {
        return property switch
        {
            TextBodyProperty.Rotation => Rotation.Explain(query),
            TextBodyProperty.SpaceFirstLastParagraph => SpaceFirstLastParagraph.Explain(query),
            TextBodyProperty.VerticalOverflow => VerticalOverflow.Explain(query),
            TextBodyProperty.HorizontalOverflow => HorizontalOverflow.Explain(query),
            TextBodyProperty.VerticalType => VerticalType.Explain(query),
            TextBodyProperty.Wrap => Wrap.Explain(query),
            TextBodyProperty.InsetLeft => InsetLeft.Explain(query),
            TextBodyProperty.InsetTop => InsetTop.Explain(query),
            TextBodyProperty.InsetRight => InsetRight.Explain(query),
            TextBodyProperty.InsetBottom => InsetBottom.Explain(query),
            TextBodyProperty.ColumnCount => ColumnCount.Explain(query),
            TextBodyProperty.ColumnSpacing => ColumnSpacing.Explain(query),
            TextBodyProperty.RightToLeftColumns => RightToLeftColumns.Explain(query),
            TextBodyProperty.FromWordArt => FromWordArt.Explain(query),
            TextBodyProperty.Anchor => Anchor.Explain(query),
            TextBodyProperty.AnchorCenter => AnchorCenter.Explain(query),
            TextBodyProperty.ForceAntialias => ForceAntialias.Explain(query),
            TextBodyProperty.Upright => Upright.Explain(query),
            TextBodyProperty.CompatibleLineSpacing => CompatibleLineSpacing.Explain(query),
            TextBodyProperty.Warp => Warp.Explain(query),
            TextBodyProperty.Autofit => Autofit.Explain(query),
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "The value is not a member of the enumeration."),
        };
    }

    // A table cell takes only the properties marked with inCell from the text body; the others belong to a:tcPr (spec 13).
    private static ResolutionChain<TextQuery, T> Chain<T>(TextBodyProperty property, DeclaredValueReader<TextBodyProperties, T> read, T builtInDefault, bool inCell = false)
    {
        return Chain(property.ToString(), read, builtInDefault, inCell);
    }

    private static ResolutionChain<TextQuery, T> Chain<T>(string property, DeclaredValueReader<TextBodyProperties, T> read, T builtInDefault, bool inCell = false)
    {
        return new ResolutionChain<TextQuery, T>(
            property,
            builtInDefault,
            TextChain.Step(SourceLevel.Declared, query => query.Scope.IsTableCell && !inCell ? null : query.Scope.OwnBody, read),
            TextChain.Step(SourceLevel.Layout, static query => query.Scope.LayoutBody, read),
            TextChain.Step(SourceLevel.Master, static query => query.Scope.MasterBody, read));
    }
}
