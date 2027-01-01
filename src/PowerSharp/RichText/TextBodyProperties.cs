// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The body properties of a text body (<c>a:bodyPr</c>, <c>CT_TextBodyProperties</c>; spec 11 section 3.3, FR-TXT-020 to
/// FR-TXT-028, FR-TXT-030, SR-TXT-001 to SR-TXT-028). Every member is a nullable declared value: <see langword="null"/> means
/// that the body declares nothing and inherits the value (AP3); the effective values come from the inheritance chain
/// (spec 11 section 6.1.4), not from this class.
/// </summary>
/// <remarks>
/// <para>
/// A setter validates its value and throws; the loader of a file may bring values that the API rejects (a negative inset,
/// FR-TXT-021) and keeps them as declared. An enumeration property holds a schema member or <see langword="null"/>; a token
/// of a file that is not in the schema is kept with its raw token (SR-TXT-167), readable through the <c>…RawToken</c>
/// property while the property reads the <c>Unknown</c> member.
/// </para>
/// <para>
/// Each setter that changes a value records one mutation of the presentation (FR-ARC-031); assigning the value a property
/// already holds changes nothing.
/// </para>
/// </remarks>
public sealed partial class TextBodyProperties : ModelNode
{
    // The largest ST_Coordinate32 / ST_PositiveCoordinate32 value, in EMU.
    private const long MaxCoordinate32Emu = int.MaxValue;

    private const int InsetLeftPlace = 0;
    private const int InsetTopPlace = 1;
    private const int InsetRightPlace = 2;
    private const int InsetBottomPlace = 3;
    private const int ColumnSpacingPlace = 4;

    private const int SpaceFirstLastParagraphPlace = 0;
    private const int RightToLeftColumnsPlace = 1;
    private const int FromWordArtPlace = 2;
    private const int AnchorCenterPlace = 3;
    private const int ForceAntialiasPlace = 4;
    private const int UprightPlace = 5;
    private const int CompatibleLineSpacingPlace = 6;

    private const int VerticalOverflowPlace = 0;
    private const int HorizontalOverflowPlace = 1;
    private const int VerticalTypePlace = 2;
    private const int WrapPlace = 3;
    private const int AnchorPlace = 4;

    // Every declared value but the references, in few bytes.
    private PackedTextValues _bag;

    // The warp and the three-dimensional formatting; null for nearly all text.
    private BodyExtras? _extras;

    private Autofit? _autofit;

    /// <summary>Initializes body properties that declare nothing, which is <c>&lt;a:bodyPr/&gt;</c> (SR-TXT-001).</summary>
    public TextBodyProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared additional rotation of the text inside its shape (<c>rot</c>), kept as given and not
    /// normalized (FR-TXT-028). <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    public Angle? Rotation
    {
        get => _bag.Rotation;
        set => Store(_bag.WithRotation(value));
    }

    /// <summary>
    /// Gets or sets the declared <c>spcFirstLastPara</c>: whether the spacing before the first paragraph and after the last
    /// one counts (FR-TXT-030). <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? SpaceFirstLastParagraph
    {
        get => _bag.GetFlag(SpaceFirstLastParagraphPlace);
        set => Store(_bag.WithFlag(SpaceFirstLastParagraphPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>vertOverflow</c>: what happens to text that is taller than the body.
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextVerticalOverflow.Overflow"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextVerticalOverflow"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextVerticalOverflow.Unknown"/>, which only a file token sets.</exception>
    public TextVerticalOverflow? VerticalOverflow
    {
        get => (TextVerticalOverflow?)_bag.GetEnum(VerticalOverflowPlace);
        set => Store(VerticalOverflowPlace, TextEnumSlot<TextVerticalOverflow>.FromValue(TextTokens.VerticalOverflow, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="VerticalOverflow"/> that is <see cref="TextVerticalOverflow.Unknown"/>, or <see langword="null"/>.</summary>
    public string? VerticalOverflowRawToken => _bag.GetToken(VerticalOverflowPlace);

    /// <summary>
    /// Gets or sets the declared <c>horzOverflow</c>: what happens to text that is wider than the body.
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextHorizontalOverflow.Overflow"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextHorizontalOverflow"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextHorizontalOverflow.Unknown"/>, which only a file token sets.</exception>
    public TextHorizontalOverflow? HorizontalOverflow
    {
        get => (TextHorizontalOverflow?)_bag.GetEnum(HorizontalOverflowPlace);
        set => Store(HorizontalOverflowPlace, TextEnumSlot<TextHorizontalOverflow>.FromValue(TextTokens.HorizontalOverflow, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="HorizontalOverflow"/> that is <see cref="TextHorizontalOverflow.Unknown"/>, or <see langword="null"/>.</summary>
    public string? HorizontalOverflowRawToken => _bag.GetToken(HorizontalOverflowPlace);

    /// <summary>
    /// Gets or sets the declared <c>vert</c>: the direction of the text (FR-TXT-023). <see langword="null"/> when undeclared;
    /// the schema default is <see cref="VerticalTextKind.Horizontal"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="VerticalTextKind"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="VerticalTextKind.Unknown"/>, which only a file token sets.</exception>
    public VerticalTextKind? VerticalType
    {
        get => (VerticalTextKind?)_bag.GetEnum(VerticalTypePlace);
        set => Store(VerticalTypePlace, TextEnumSlot<VerticalTextKind>.FromValue(TextTokens.VerticalText, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="VerticalType"/> that is <see cref="VerticalTextKind.Unknown"/>, or <see langword="null"/>.</summary>
    public string? VerticalTypeRawToken => _bag.GetToken(VerticalTypePlace);

    /// <summary>
    /// Gets or sets the declared <c>wrap</c>: whether lines break at the right edge. <see langword="null"/> when undeclared;
    /// the schema default is <see cref="TextWrapping.Square"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextWrapping"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextWrapping.Unknown"/>, which only a file token sets.</exception>
    public TextWrapping? Wrap
    {
        get => (TextWrapping?)_bag.GetEnum(WrapPlace);
        set => Store(WrapPlace, TextEnumSlot<TextWrapping>.FromValue(TextTokens.Wrapping, value, nameof(value)));
    }

    /// <summary>Gets the token of a <see cref="Wrap"/> that is <see cref="TextWrapping.Unknown"/>, or <see langword="null"/>.</summary>
    public string? WrapRawToken => _bag.GetToken(WrapPlace);

    /// <summary>
    /// Gets or sets the declared left inset (<c>lIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 91440 EMU (0.1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetLeft
    {
        get => _bag.GetLength(InsetLeftPlace);
        set => Store(_bag.WithLength(InsetLeftPlace, CheckInset(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared top inset (<c>tIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 45720 EMU (0.05 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetTop
    {
        get => _bag.GetLength(InsetTopPlace);
        set => Store(_bag.WithLength(InsetTopPlace, CheckInset(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared right inset (<c>rIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 91440 EMU (0.1 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetRight
    {
        get => _bag.GetLength(InsetRightPlace);
        set => Store(_bag.WithLength(InsetRightPlace, CheckInset(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared bottom inset (<c>bIns</c>). <see langword="null"/> when undeclared; the schema default is
    /// 45720 EMU (0.05 inch).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value (FR-TXT-021).</exception>
    public Length? InsetBottom
    {
        get => _bag.GetLength(InsetBottomPlace);
        set => Store(_bag.WithLength(InsetBottomPlace, CheckInset(value, nameof(value))));
    }

    /// <summary>
    /// Gets or sets the declared <c>numCol</c>: the number of text columns, from 1 to 16 (FR-TXT-022).
    /// <see langword="null"/> when undeclared; the schema default is 1.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 16.</exception>
    public int? ColumnCount
    {
        get => _bag.Small;
        set
        {
            if (value is { } count && (count < 1 || count > 16))
            {
                throw new ArgumentOutOfRangeException(nameof(value), count, "The number of text columns must be from 1 to 16.");
            }

            Store(_bag.WithSmall(value));
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>spcCol</c>: the space between columns, zero or more (FR-TXT-022).
    /// <see langword="null"/> when undeclared; the schema default is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or larger than a 32-bit EMU value.</exception>
    public Length? ColumnSpacing
    {
        get => _bag.GetLength(ColumnSpacingPlace);
        set
        {
            if (value is { } spacing && (spacing.Emu < 0 || spacing.Emu > MaxCoordinate32Emu))
            {
                throw new ArgumentOutOfRangeException(nameof(value), spacing, "The space between columns must be zero or more and fit in a signed 32-bit EMU value.");
            }

            Store(_bag.WithLength(ColumnSpacingPlace, value));
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>rtlCol</c>: whether columns run from right to left. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? RightToLeftColumns
    {
        get => _bag.GetFlag(RightToLeftColumnsPlace);
        set => Store(_bag.WithFlag(RightToLeftColumnsPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>fromWordArt</c>: whether the text came from a WordArt object (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? FromWordArt
    {
        get => _bag.GetFlag(FromWordArtPlace);
        set => Store(_bag.WithFlag(FromWordArtPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>anchor</c>: the vertical position of the text in the body (FR-TXT-024).
    /// <see langword="null"/> when undeclared; the schema default is <see cref="TextAnchor.Top"/>. It is independent of
    /// <see cref="AnchorCenter"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TextAnchor"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TextAnchor.Unknown"/>, which only a file token sets.</exception>
    public TextAnchor? Anchor
    {
        get => (TextAnchor?)_bag.GetEnum(AnchorPlace);
        set => Store(AnchorPlace, TextEnumSlot<TextAnchor>.FromValue(TextTokens.Anchor, value, nameof(value)));
    }

    /// <summary>Gets the token of an <see cref="Anchor"/> that is <see cref="TextAnchor.Unknown"/>, or <see langword="null"/>.</summary>
    public string? AnchorRawToken => _bag.GetToken(AnchorPlace);

    /// <summary>
    /// Gets or sets the declared <c>anchorCtr</c>: whether the text block is centred horizontally (FR-TXT-024).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? AnchorCenter
    {
        get => _bag.GetFlag(AnchorCenterPlace);
        set => Store(_bag.WithFlag(AnchorCenterPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>forceAA</c>: whether text is antialiased regardless of its size (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ForceAntialias
    {
        get => _bag.GetFlag(ForceAntialiasPlace);
        set => Store(_bag.WithFlag(ForceAntialiasPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>upright</c>: whether the text ignores the rotation of its shape (FR-TXT-028).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? Upright
    {
        get => _bag.GetFlag(UprightPlace);
        set => Store(_bag.WithFlag(UprightPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared <c>compatLnSpc</c>: whether lines are spaced as in older PowerPoint versions (FR-TXT-030).
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? CompatibleLineSpacing
    {
        get => _bag.GetFlag(CompatibleLineSpacingPlace);
        set => Store(_bag.WithFlag(CompatibleLineSpacingPlace, value));
    }

    /// <summary>
    /// Gets or sets the declared text warp (<c>a:prstTxWarp</c>, FR-TXT-027): a preset with its adjustment guides. <see langword="null"/> means that no warp is declared;
    /// a warp of <see cref="TextWarpPreset.NoShape"/> (<c>textNoShape</c>) is a declared warp and differs from <see langword="null"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="TextWarp"/> is immutable: change the guides or the preset by assigning <c>Warp with { … }</c> or a new warp. A token of a file that is not in the schema reads as a
    /// warp whose preset is <see cref="TextWarpPreset.Unknown"/> with its raw token (SR-TXT-025).
    /// </remarks>
    public TextWarp? Warp
    {
        get => _extras?.Warp;
        set => Store((_extras ?? BodyExtras.None) with { Warp = value });
    }

    /// <summary>
    /// Gets or sets the declared autofit choice (<c>a:noAutofit</c>, <c>a:normAutofit</c> or <c>a:spAutoFit</c>;
    /// FR-TXT-025). <see langword="null"/> means that the body declares none of the three and inherits the choice as a whole.
    /// </summary>
    public Autofit? Autofit
    {
        get => _autofit;
        set => ModelProperty.Set(this, ref _autofit, value);
    }

    /// <summary>Sets <see cref="VerticalOverflow"/> from a token of a file: a schema token sets its member, any other sets <see cref="TextVerticalOverflow.Unknown"/> and keeps the token.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalOverflowToken(string token)
    {
        Store<TextVerticalOverflow>(VerticalOverflowPlace, TextEnumSlot<TextVerticalOverflow>.FromToken(TextTokens.VerticalOverflow, token, nameof(token)));
    }

    /// <summary>Sets <see cref="HorizontalOverflow"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetHorizontalOverflowToken(string token)
    {
        Store<TextHorizontalOverflow>(HorizontalOverflowPlace, TextEnumSlot<TextHorizontalOverflow>.FromToken(TextTokens.HorizontalOverflow, token, nameof(token)));
    }

    /// <summary>Sets <see cref="VerticalType"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalTypeToken(string token)
    {
        Store<VerticalTextKind>(VerticalTypePlace, TextEnumSlot<VerticalTextKind>.FromToken(TextTokens.VerticalText, token, nameof(token)));
    }

    /// <summary>Sets <see cref="Wrap"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetWrapToken(string token)
    {
        Store<TextWrapping>(WrapPlace, TextEnumSlot<TextWrapping>.FromToken(TextTokens.Wrapping, token, nameof(token)));
    }

    /// <summary>Sets <see cref="Anchor"/> from a token of a file; see <see cref="SetVerticalOverflowToken"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetAnchorToken(string token)
    {
        Store<TextAnchor>(AnchorPlace, TextEnumSlot<TextAnchor>.FromToken(TextTokens.Anchor, token, nameof(token)));
    }

    /// <summary>
    /// Sets the four insets as a file declares them, as one mutation. A file may hold a negative inset, which the loader keeps
    /// and passes to layout unchanged (FR-TXT-021); the public setters reject it.
    /// </summary>
    /// <param name="left"><c>lIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="top"><c>tIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="right"><c>rIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <param name="bottom"><c>bIns</c>, or <see langword="null"/> when undeclared.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value does not fit in a signed 32-bit EMU value.</exception>
    internal void LoadInsets(Length? left, Length? top, Length? right, Length? bottom)
    {
        CheckCoordinate32(left, nameof(left));
        CheckCoordinate32(top, nameof(top));
        CheckCoordinate32(right, nameof(right));
        CheckCoordinate32(bottom, nameof(bottom));
        Store(_bag.WithLength(InsetLeftPlace, left).WithLength(InsetTopPlace, top).WithLength(InsetRightPlace, right).WithLength(InsetBottomPlace, bottom));
    }

    /// <inheritdoc/>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    private void Store<TEnum>(int place, TextEnumSlot<TEnum>? slot)
        where TEnum : unmanaged, Enum
    {
        Store(_bag.WithEnum(place, slot));
    }

    private void Store(PackedTextValues next)
    {
        _ = ModelProperty.Set(this, ref _bag, next);
    }

    private void Store(BodyExtras next)
    {
        _ = ModelProperty.Set(this, ref _extras, next == BodyExtras.None ? null : next);
    }

    private static Length? CheckInset(Length? value, string paramName)
    {
        if (value is { } inset && (inset.Emu < 0 || inset.Emu > MaxCoordinate32Emu))
        {
            throw new ArgumentOutOfRangeException(paramName, inset, "An inset must be zero or more and fit in a signed 32-bit EMU value.");
        }

        return value;
    }

    private static void CheckCoordinate32(Length? value, string paramName)
    {
        if (value is { } length && !length.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(paramName, length, "An inset must fit in a signed 32-bit EMU value.");
        }
    }

    private sealed record BodyExtras(TextWarp? Warp, Scene3D? Scene3D, Text3DSpec? Text3D, ThreeDReadDetails? SceneDetails, ThreeDReadDetails? ShapeDetails)
    {
        internal static BodyExtras None { get; } = new(null, null, null, null, null);
    }
}
