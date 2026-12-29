// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Requests;

/// <summary>The Markdown that goes into a result (T30.25.03, FR-WEB-346). The request that asks for it is tested in PowerSharp.Conversion.Tests.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-346")]
public sealed class InlineMarkdownResultTests
{
    [TestMethod]
    public void TheText_IsThatOfTheFile_AndPicturesAreCounted()
    {
        using Presentation presentation = HtmlDeck.Create(["Title", "Text ü"]);
        MarkdownExportOptions options = new() { Profile = MarkdownProfile.LlmFriendly };
        using var file = new MemoryStream();
        _ = presentation.SaveAsMarkdown(new OneFile(file), options);

        var inline = new InlineMarkdownResult();
        _ = presentation.SaveAsMarkdown(inline, options);

        Assert.AreEqual(Encoding.UTF8.GetString(file.ToArray()), inline.Text);
        Assert.AreEqual(file.ToArray().Length, inline.Length);
        Assert.Contains("Text ü", inline.Text);
        Assert.AreEqual(0, inline.FilesLeftOut);
        Assert.IsFalse(inline.Exists("a.md"));

        using (Stream picture = inline.CreateFile("images/a.png", "image/png"))
        {
            picture.Write([1, 2, 3]);
        }

        Assert.AreEqual(1, inline.FilesLeftOut);
        Assert.AreEqual(file.ToArray().Length, inline.Length);
    }

    [TestMethod]
    public void MoreThanOneMebibyte_EndsTheExport()
    {
        var inline = new InlineMarkdownResult();
        using Stream stream = inline.CreateFile("a.md", "text/markdown; charset=UTF-8");
        stream.Write(new byte[InlineMarkdownResult.MaxBytes]);
        Assert.IsFalse(inline.IsTooLong);

        _ = Assert.ThrowsExactly<IOException>(() => stream.Write([1]));

        Assert.IsTrue(inline.IsTooLong);
        Assert.AreEqual(InlineMarkdownResult.MaxBytes, inline.Length);
    }

    private sealed class OneFile(MemoryStream stream) : Rendering.Export.IExportOutput
    {
        public Stream CreateFile(string relativePath, string contentType)
        {
            return stream;
        }

        public bool Exists(string relativePath)
        {
            return false;
        }
    }
}
