// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Testing.Tests.Fonts;

/// <summary>Tests of the fonts for the comparisons with PowerPoint: those of Office for macOS are read where they are, and a computer without them has the fonts of its system.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InstalledFontsTests
{
    [TestMethod]
    public void OfficeFolder_IsThatOfTheFirstProgramThatHasFonts()
    {
        using var applications = new TestTempDirectory();
        Assert.IsNull(InstalledFonts.OfficeFolder(null));
        Assert.IsNull(InstalledFonts.OfficeFolder(applications.Path));

        string word = Directory.CreateDirectory(Path.Combine(applications.Path, "Microsoft Word.app", "Contents", "Resources", "DFonts")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(applications.Path, "Microsoft PowerPoint.app", "Contents"));
        Assert.AreEqual(word, InstalledFonts.OfficeFolder(applications.Path));

        string powerPoint = Directory.CreateDirectory(Path.Combine(applications.Path, "Microsoft PowerPoint.app", "Contents", "Resources", "DFonts")).FullName;
        Assert.AreEqual(powerPoint, InstalledFonts.OfficeFolder(applications.Path));
    }

    [TestMethod]
    public void Options_WithoutOffice_AreTheFontsOfTheSystem()
    {
        Assert.AreSame(FontOptions.Default, InstalledFonts.CreateOptions(null));
    }

    [TestMethod]
    public void Options_WithOffice_AddItsFolderToTheFontsOfTheSystem()
    {
        FontSourceSet sources = InstalledFonts.CreateOptions("/office").Sources;

        Assert.AreEqual("/office", Assert.ContainsSingle(sources.Folders));
        Assert.IsTrue(sources.IncludeSystemFonts);
        Assert.IsEmpty(sources.Files);
    }

    [TestMethod]
    public void Options_AreOneObject()
    {
        FontOptions first = InstalledFonts.Options;

        Assert.AreSame(first, InstalledFonts.Options);
    }
}
