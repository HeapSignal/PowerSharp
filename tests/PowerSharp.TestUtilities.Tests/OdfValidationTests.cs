// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Versioning;
using System.Text;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests;

/// <summary>
/// Tests of <see cref="OdfValidation"/> (T36.25.02, FR-TST-196). The fixtures are made by the builders and are judged by the validator of the ODF Toolkit where <c>POWERSHARP_ODFVALIDATOR</c> names it, as
/// in the nightly job.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-196")]
public sealed class OdfValidationTests
{
    private const string Namespaces =
        "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:x=\"urn:example\"";

    private const string Page = "<draw:page draw:master-page-name=\"Default\"><draw:frame><draw:text-box><text:p>a</text:p></draw:text-box></draw:frame>{0}</draw:page>";
    private const string Foreign = "<x:data x:mark=\"1\"/>";
    private const string Unknown = "<draw:nonsense/>";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [DataRow(OdfBuilder.PresentationMediaType, "1.3")]
    [DataRow(OdfBuilder.PresentationTemplateMediaType, "1.3")]
    [DataRow(OdfBuilder.PresentationMediaType, "1.4")]
    [DataRow(null, "1.3")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void ValidFixture_Passes(string? mediaType, string edition)
    {
        OdfValidation.AssertValid(Create(mediaType, edition, string.Empty));
        OdfValidation.AssertValid(Create(mediaType, edition, Foreign), isExtended: true);
    }

    [TestMethod]
    [DataRow(OdfBuilder.PresentationMediaType, "1.3", Unknown, false, "nonsense")]
    [DataRow(OdfBuilder.PresentationTemplateMediaType, "1.3", Unknown, false, "nonsense")]
    [DataRow(OdfBuilder.PresentationMediaType, "1.4", Unknown, true, "nonsense")]
    [DataRow(null, "1.3", Unknown, false, "nonsense")]
    [DataRow(null, "1.3", Unknown, true, "nonsense")]
    [DataRow(OdfBuilder.PresentationMediaType, "1.3", Foreign, false, "x:data")]
    [DataRow(null, "1.3", Foreign, false, "x:data")]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public void InvalidFixture_IsReportedWithItsName(string? mediaType, string edition, string content, bool isExtended, string expected)
    {
        OdfValidation.RequireValidator();

        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(() => OdfValidation.AssertValid(Create(mediaType, edition, content), isExtended, "deck 1"));

        Assert.Contains("deck 1", failure.Message);
        Assert.Contains(expected, failure.Message);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    public async Task BrokenPackages_AreReported()
    {
        OdfValidation.RequireValidator();
        OdfBuilder wrongType = CreatePackage(OdfBuilder.PresentationMediaType, "1.3", string.Empty);
        wrongType.MimetypeContent = OdfBuilder.PresentationTemplateMediaType;
        OdfBuilder missing = CreatePackage(OdfBuilder.PresentationMediaType, "1.3", string.Empty);
        missing.Files[0].OmitFromPackage = true;

        IReadOnlyList<string> findings = await OdfValidation.ValidateAsync(
            [new("good", Create(OdfBuilder.PresentationMediaType, "1.3", string.Empty)), new("wrong type", wrongType.Build()), new("missing", missing.Build())], TestContext.CancellationToken);

        Assert.IsTrue(findings.Any(static finding => finding.StartsWith("wrong type", StringComparison.Ordinal)), string.Join('\n', findings));
        Assert.IsTrue(findings.Any(static finding => finding.StartsWith("missing", StringComparison.Ordinal)), string.Join('\n', findings));
        Assert.IsFalse(findings.Any(static finding => finding.StartsWith("good", StringComparison.Ordinal)), string.Join('\n', findings));
    }

    [TestMethod]
    [DataRow("<a/>", "no edition")]
    [DataRow("<a>", "no edition")]
    [DataRow("PK", "no edition")]
    [DataRow("<office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:version=\"1.1\"/>", "the edition '1.1'")]
    public async Task AFileWithoutAKnownEdition_IsAFinding(string content, string expected)
    {
        IReadOnlyList<string> findings = await OdfValidation.ValidateAsync(new ViewerProgram("not-called"), [new("deck", Encoding.UTF8.GetBytes(content))], TestContext.CancellationToken);

        Assert.HasCount(1, findings);
        Assert.StartsWith("deck: names " + expected, findings[0]);
    }

    // The forms of the two programs behind the command. {0} is the path of the first file.
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [UnsupportedOSPlatform("windows")]
    [DataRow(0, "", null)]
    [DataRow(2, "{0}/content.xml[2,8506]:  Error: unexpected attribute \"office:nonsense\"", "deck/content.xml[2,8506]: unexpected attribute \"office:nonsense\"")]
    [DataRow(2, "{0}:  Fatal: The ODF package 'x' shall be a ZIP file!", "deck: The ODF package 'x' shall be a ZIP file!")]
    [DataRow(2, "Error at line:2, column:12,742 of file://{0}\n  unexpected attribute \"a\"\n", "deck[2,12742]: unexpected attribute \"a\"")]
    [DataRow(2, "{0}/content.xml[2,3]:  Error: \"all\" is referenced by an IDREF, but not defined.", null)]
    [DataRow(2, "{0}/content.xml[2,3]:  Error: \"id7\" is referenced by an IDREF, but not defined.", "deck/content.xml[2,3]: \"id7\" is referenced by an IDREF, but not defined.")]
    public async Task Output_IsRead(int exitCode, string output, string? expected)
    {
        using var folder = new TestTempDirectory();

        IReadOnlyList<string> findings = await OdfValidation.ValidateAsync(Program(folder, exitCode, output), [new("deck", Create(OdfBuilder.PresentationMediaType, "1.3", string.Empty))], TestContext.CancellationToken);

        CollectionAssert.AreEqual(expected is null ? Array.Empty<string>() : [expected], findings.ToArray());
    }

    // A program that ends without a verdict must never read as "no findings".
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [UnsupportedOSPlatform("windows")]
    [DataRow(1, "Exception in thread main", "ended with 1")]
    [DataRow(2, "something else", "named no error")]
    public async Task AnEndWithoutAVerdict_Fails(int exitCode, string output, string expected)
    {
        using var folder = new TestTempDirectory();
        ViewerProgram program = Program(folder, exitCode, output);

        AssertFailedException failure = await Assert.ThrowsExactlyAsync<AssertFailedException>(
            () => OdfValidation.ValidateAsync(program, [new("deck", Create(null, "1.3", string.Empty))], TestContext.CancellationToken));

        Assert.Contains(expected, failure.Message);
    }

    [UnsupportedOSPlatform("windows")]
    private static ViewerProgram Program(TestTempDirectory folder, int exitCode, string output)
    {
        _ = folder.WriteAllText("output.txt", output);
        string script = folder.WriteAllText("odfvalidator", $"#!/bin/sh\nfor file; do :; done\nwhile IFS= read -r line || [ -n \"$line\" ]; do printf '%s\\n' \"$line\" | sed \"s#{{0}}#$file#\"; done < '{folder.GetPath("output.txt")}'\nexit {exitCode}\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return new ViewerProgram(script);
    }

    private static byte[] Create(string? mediaType, string edition, string content)
    {
        return mediaType is null
            ? Encoding.UTF8.GetBytes(
                $"<office:document {Namespaces} office:version=\"{edition}\" office:mimetype=\"{OdfBuilder.PresentationMediaType}\">{Styles}<office:body><office:presentation>{Page.Replace("{0}", content, StringComparison.Ordinal)}</office:presentation></office:body></office:document>")
            : CreatePackage(mediaType, edition, content).Build();
    }

    private const string Styles =
        "<office:automatic-styles><style:page-layout style:name=\"PM\"/></office:automatic-styles><office:master-styles><style:master-page style:name=\"Default\" style:page-layout-name=\"PM\"/></office:master-styles>";

    private static OdfBuilder CreatePackage(string mediaType, string edition, string content)
    {
        return new OdfBuilder { MediaType = mediaType, Version = edition }
            .AddFile("content.xml", "text/xml", $"<office:document-content {Namespaces} office:version=\"{edition}\"><office:body><office:presentation>{Page.Replace("{0}", content, StringComparison.Ordinal)}</office:presentation></office:body></office:document-content>")
            .AddFile("styles.xml", "text/xml", $"<office:document-styles {Namespaces} office:version=\"{edition}\">{Styles}</office:document-styles>");
    }
}
