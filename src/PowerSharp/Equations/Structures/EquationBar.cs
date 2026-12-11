// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A bar over or under a base (<c>m:bar</c>, <c>CT_Bar</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-021,
/// SR-MTH-021).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>. <see cref="Position"/> is declared or <see langword="null"/>;
/// <see cref="EffectivePosition"/> reports <see cref="EquationVerticalPosition.Bottom"/> when none is declared.
/// </para>
/// </remarks>
public sealed class EquationBar : EquationNode
{
    /// <summary>The position of an <c>m:bar</c> without <c>m:pos</c>: below the base (SR-MTH-021).</summary>
    internal const EquationVerticalPosition DefaultPosition = EquationVerticalPosition.Bottom;

    private MathEnumSlot<EquationVerticalPosition>? _position;

    /// <summary>Initializes a detached bar with an empty base that declares no property.</summary>
    public EquationBar()
    {
        Base = CreateArgument();
    }

    /// <summary>
    /// Gets or sets the declared position of the bar (<c>m:barPr/m:pos</c>), or <see langword="null"/>. A value that a file holds
    /// and the schema does not define reads as <see cref="EquationVerticalPosition.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="EquationVerticalPosition"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="EquationVerticalPosition.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public EquationVerticalPosition? Position
    {
        get => _position?.Value;
        set => MathProperties.SetEnum(this, MathTokens.VerticalPositions, ref _position, value, nameof(value));
    }

    /// <summary>Gets <see cref="Position"/> when declared with a schema member, otherwise the default <see cref="EquationVerticalPosition.Bottom"/>.</summary>
    public EquationVerticalPosition EffectivePosition => MathProperties.Resolve(MathTokens.VerticalPositions, _position, DefaultPosition);

    /// <summary>Gets the argument that carries the bar (<c>m:e</c>).</summary>
    public EquationArgument Base { get; }

    /// <summary>Gets the attribute value of <see cref="Position"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? PositionToken => MathProperties.ToToken(MathTokens.VerticalPositions, _position);

    /// <inheritdoc/>
    internal override void CollectArguments(List<EquationArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override EquationBar Clone()
    {
        var copy = new EquationBar { _position = _position };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="Position"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetPositionFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.VerticalPositions, ref _position, token, nameof(token));
    }
}
