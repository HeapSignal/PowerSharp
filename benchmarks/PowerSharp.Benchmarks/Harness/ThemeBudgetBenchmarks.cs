// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Themes;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// The budgets of themes (T08.13.01, NFR-THM-001 to 004) and of moving and removing a slide of a large deck (NFR-DOM-004) on the harness. The lookup of NFR-THM-001 is
/// the time of <c>theme.effective.cached.x1000</c> divided by 1,000.
/// </summary>
internal static class ThemeBudgetBenchmarks
{
    private const int Slides = 10_000;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of(
            "theme.effective.cached.x1000",
            "theme",
            static () => SlideEditingBenchmarks.Deck(1),
            static deck =>
            {
                for (int i = 0; i < Micro.Batch; i++)
                {
                    _ = deck.Slides[0].GetEffectiveTheme();
                }
            },
            "NFR-THM-001");

        int shade = 0;
        yield return new Case<Presentation>(
            static () => Micro.Describe("theme.effective.compose", "theme", "NFR-THM-001"),
            static () => SlideEditingBenchmarks.Deck(1),
            static deck => _ = deck.Slides[0].GetEffectiveTheme(),
            before: deck => deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, (byte)++shade));

        yield return Micro.Of(
            "theme.colors.100000",
            "theme",
            static () => SlideEditingBenchmarks.Deck(1).Slides[0].GetEffectiveTheme(),
            static theme => ThemeBenchmarks.ResolveColors(theme, 100_000),
            "NFR-THM-002");

        yield return Micro.Of("theme.parse.40KB", "theme", static () => ThemeBenchmarks.LargeTheme(), static xml => _ = Theme.Load(new MemoryStream(xml)), "NFR-THM-003");

        yield return new Case<Applied>(
            static () => Micro.Describe("theme.apply.500", "theme", "NFR-THM-004"),
            static () => new Applied(),
            static state => state.Apply(),
            before: static state => state.Prepare(),
            after: static state => state.Dispose());

        yield return Micro.Of(
            "slides.move.10000",
            "model",
            static () => SlideEditingBenchmarks.SectionedDeck(Slides),
            static deck => deck.Slides.Move(deck.Slides[1], deck.Slides.Count - 1),
            "NFR-DOM-004");

        // The slide that a run removed is replaced before the next one, so that the deck keeps its size.
        yield return new Case<Presentation>(
            static () => Micro.Describe("slides.remove.10000", "model", "NFR-DOM-004"),
            static () => SlideEditingBenchmarks.SectionedDeck(Slides),
            static deck => deck.Slides.RemoveAt(Slides / 2),
            before: static deck =>
            {
                if (deck.Slides.Count < Slides)
                {
                    _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
                }
            });
    }

    private sealed class Applied : IDisposable
    {
        private readonly byte[] _theme;
        private Presentation? _deck;
        private Theme? _applied;

        public Applied()
        {
            // Another accent, so that the theme is not the one the deck has.
            using var other = Presentation.Create();
            other.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(10, 120, 90);
            using var saved = new MemoryStream();
            other.Masters[0].Theme.Save(saved);
            _theme = saved.ToArray();
        }

        public void Prepare()
        {
            _deck = SlideEditingBenchmarks.Deck(500);
            _applied = Theme.Load(new MemoryStream(_theme));
        }

        public void Apply()
        {
            _deck!.ApplyTheme(_applied!);
        }

        public void Dispose()
        {
            _deck?.Dispose();
            _deck = null;
        }
    }
}
