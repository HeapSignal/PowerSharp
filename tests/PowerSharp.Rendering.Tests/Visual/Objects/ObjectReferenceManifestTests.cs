// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Visual.Objects;

/// <summary>The decks of T15.22.01 are in the manifest with their pages and in the README, and every shape of them can be compared alone.</summary>
[TestClass]
[Requirement("TR-MED-009")]
public sealed class ObjectReferenceManifestTests
{
    public static IEnumerable<string> Names => ObjectReferenceTests.Fixtures.Select(static fixture => fixture.Name);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Deck_IsInTheManifest_AndInTheReadme(string name)
    {
        VisualFixture fixture = ObjectReferenceTests.Fixtures.Single(fixture => fixture.Name == name);
        VisualFixture.Entry entry = VisualFixture.Entries().Single(entry => entry.Name == name);
        using Presentation deck = fixture.Load();

        Assert.HasCount(entry.Pages, deck.Slides);
        Assert.IsTrue(File.Exists(RepositoryFiles.Path($"tests/PowerSharp.Rendering.Tests/Visual/{entry.Test}.cs")), entry.Test);
        Assert.Contains("| `" + name + "` |", File.ReadAllText(RepositoryFiles.Path("corpus/visual/objects/README.md")));
        string[] shapes = [.. Enumerable.Range(1, entry.Pages).SelectMany(page => VisualFixture.Shapes(deck, page).Select(shape => $"{page} {shape.Name}"))];
        CollectionAssert.AllItemsAreUnique(shapes);
    }
}
