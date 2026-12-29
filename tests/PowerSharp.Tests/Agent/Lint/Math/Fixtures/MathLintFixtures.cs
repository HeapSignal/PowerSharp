// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Tests.Agent.Operations.Equations;
using PowerSharp.Tests.Agent.Operations.Pictures;
using PowerSharp.Tests.Agent.Operations.Text;

namespace PowerSharp.Tests.Agent.Lint.Equations.Fixtures;

/// <summary>Decks with one fault for each math rule of the core, and decks that come close to it without one (T19.19.03).</summary>
internal static class MathLintFixtures
{
    /// <summary>Gets the decks with one finding.</summary>
    public static IReadOnlyDictionary<string, Func<Presentation>> Faults { get; } = new Dictionary<string, Func<Presentation>>
    {
        ["PSL1902"] = static () => Font("Calibri"),
        ["PSL1903"] = static () => Picture(@"$\frac{a}{b}$"),
        ["PSL1905"] = static () => Prose("Energy $E=mc^2$ of mass"),
    };

    /// <summary>Gets the decks without a finding.</summary>
    public static IReadOnlyDictionary<string, Func<Presentation>> Clean { get; } = new Dictionary<string, Func<Presentation>>
    {
        ["PSL1902"] = static () => Font("STIX Two Math"),
        ["PSL1903"] = static () => Picture("Photo of x^2"),
        ["PSL1905"] = static () => Prose("It costs $5 and $10"),
    };

    private static Presentation Font(string typeface)
    {
        Presentation deck = MathDecks.Deck();
        MathDecks.At(deck, 0, 1).ApplyFormat(properties => properties.Latin = new TextFont(typeface));
        return deck;
    }

    private static Presentation Picture(string altText)
    {
        Presentation deck = PictureOps.Deck();
        PictureOps.Photo(deck).AltText = altText;
        return deck;
    }

    private static Presentation Prose(string text)
    {
        Presentation deck = TextOps.Deck();
        TextOps.Body(deck).Paragraphs[0].Text = text;
        return deck;
    }
}
