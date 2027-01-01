// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Fonts;

/// <summary>An embedded font that unpacks to too much is not used, and the deck is drawn with another one (FR-PKG-522).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddedFontLimitTests
{
    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void AFontOverTheRatio_IsLeftOut()
    {
        using var deck = new FitTestDeck();
        EmbeddingTestFont.SetFont(deck.AddTextBox("ab"), "Bomb Test");
        _ = deck.Presentation.Fonts.AddEmbeddedFont(EmbeddingTestFont.Create("Bomb Test"), FontEmbeddingScope.AllCharacters);
        byte[] file = EmbeddingTestFont.Save(deck.Presentation);
        using var changed = new MemoryStream();
        changed.Write(file);
        using (var archive = new ZipArchive(changed, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry font = archive.Entries.Single(static entry => entry.FullName.StartsWith("ppt/fonts/", StringComparison.Ordinal));
            string name = font.FullName;
            font.Delete();
            using Stream content = archive.CreateEntry(name, CompressionLevel.SmallestSize).Open();
            content.Write(new byte[2 << 20]);
        }

        var sink = new CollectingDiagnosticsSink();
        using var loaded = Presentation.Load(changed.ToArray(), new LoadOptions { Limits = ResourceLimits.Untrusted, Diagnostics = DiagnosticsOptions.Default with { Sink = sink } });
        using RenderedImage image = loaded.Slides[0].RenderToImage();

        Assert.IsGreaterThan(0, image.Width);
        Assert.IsTrue(sink.Diagnostics.Any(static item => item.Code.ToString() == "PS0511"), string.Join('\n', sink.Diagnostics));
    }
}
