// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Conformance.Web;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The pages that the web samples write are valid (T30.29.02). What the samples print is checked by the samples job.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-WEB-001")]
[Requirement("FR-WEB-254")]
public sealed class WebExportSampleTests
{
    [TestMethod]
    [DataRow("Html")]
    [DataRow("Templates")]
    public void Page_IsValidHtml(string sample)
    {
        using var folder = new TestTempDirectory();
        string file = Path.Combine(folder.Path, "deck.html");
        Run(sample, file);

        AssertValid(file);
    }

    [TestMethod]
    public void Player_IsValidHtml()
    {
        using var folder = new TestTempDirectory();
        Run("Html5", folder.Path);

        string[] pages = Directory.GetFiles(folder.Path, "*.html", SearchOption.AllDirectories);
        Assert.IsNotEmpty(pages);
        foreach (string page in pages)
        {
            AssertValid(page);
        }
    }

    private static void AssertValid(string file)
    {
        List<string> errors = HtmlConformance.Check(File.ReadAllText(file));
        Assert.IsEmpty(errors, Path.GetFileName(file) + "\n" + string.Join('\n', errors));
    }

    private static void Run(string sample, string argument)
    {
        MethodInfo main = Assembly.Load(sample).EntryPoint!;
        _ = main.Invoke(null, [new[] { argument }]);
    }
}
