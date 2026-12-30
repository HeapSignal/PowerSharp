// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>The decks of T10.23.01 are in the manifest with their pages and in the README, and every shape of them can be compared alone.</summary>
[TestClass]
[Requirement("RR-FMT-039")]
public sealed class FormattingReferenceManifestTests
{
    public static IEnumerable<string> Names => FormattingReferenceDecks.Fixtures.Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Deck_IsInTheManifest_AndInTheReadme(string name)
    {
        VisualFixture fixture = FormattingReferenceDecks.Fixtures.Single(fixture => fixture.Name == name);
        VisualFixture.Entry entry = VisualFixture.Entries().Single(entry => entry.Name == name);
        using Presentation deck = fixture.Load();

        Assert.HasCount(entry.Pages, deck.Slides);
        Assert.IsTrue(File.Exists(RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Visual/{entry.Test}.cs")), entry.Test);
        Assert.Contains("| `" + name + "` |", File.ReadAllText(RepositoryFiles.Path("corpus/visual/formatting/README.md")));
        string[] shapes = [.. Enumerable.Range(1, entry.Pages).SelectMany(page => VisualFixture.Shapes(deck, page).Select(shape => $"{page} {shape.Name}"))];
        CollectionAssert.AllItemsAreUnique(shapes);
    }
}
