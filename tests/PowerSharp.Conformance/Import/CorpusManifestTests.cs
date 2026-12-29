// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Import;

/// <summary>The manifest of the corpus of the PDF import (T31.29.01): licences, hashes, categories, and nothing in the folder that it does not name.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-007")]
public sealed class CorpusManifestTests
{
    // TeX is the category that is missing; the manifest says why.
    private static readonly string[] s_categories = ["cjk", "encrypted", "multi-column", "office", "rtl", "scanned", "tagged", "vector"];

    [TestMethod]
    public void EveryFileAndRender_IsThere_WithItsHash()
    {
        List<string> named = [];
        foreach (CorpusPdf file in PdfImportCorpus.Files)
        {
            Check(file.Name, file.Hash);
            Assert.IsNotEmpty(file.Pages, file.Name);
            foreach (CorpusPage page in file.Pages)
            {
                Check(page.Render, page.RenderHash);
            }
        }

        Assert.AreSequenceEqual(named.Order(StringComparer.Ordinal), PdfImportCorpus.Paths.Order(StringComparer.Ordinal));

        void Check(string path, string hash)
        {
            named.Add(path);
            Assert.AreEqual(hash, Convert.ToHexStringLower(SHA256.HashData(PdfImportCorpus.Read(path))), path);
        }
    }

    [TestMethod]
    public void EveryFile_HasALicence()
    {
        foreach (CorpusPdf file in PdfImportCorpus.Files)
        {
            Assert.StartsWith("MIT; the pages hold subsets of ", file.License, file.Name);
            Assert.Contains("SIL Open Font License 1.1", file.License, file.Name);
        }
    }

    [TestMethod]
    public void EveryCategory_IsCovered()
    {
        Assert.AreSequenceEqual(s_categories, PdfImportCorpus.Files.Select(static file => file.Category).Distinct().Order(StringComparer.Ordinal));
        Assert.StartsWith("Files of TeX", (string)PdfImportCorpus.Manifest["missing"]!);
    }

    [TestMethod]
    public void Renders_AreOfTheNamedRenderer()
    {
        Assert.AreEqual("Poppler", (string)PdfImportCorpus.Manifest["renderer"]!["name"]!);
        Assert.Contains("version", (string)PdfImportCorpus.Manifest["renderer"]!["version"]!);
        Assert.AreEqual(150, (int)PdfImportCorpus.Manifest["renderer"]!["dpi"]!);
    }

    // The folder of a person must not get into a file that everybody has.
    [TestMethod]
    public void Files_NameNoFolderOfAComputer()
    {
        foreach (CorpusPdf file in PdfImportCorpus.Files)
        {
            string text = Encoding.Latin1.GetString(file.Read());
            Assert.DoesNotContain("/" + "Users/", text, file.Name);
            Assert.DoesNotContain("/home/", text, file.Name);
        }
    }
}
