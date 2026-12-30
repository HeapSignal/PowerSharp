// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Containers;

/// <summary>T36.13.01, T36.14.01, T36.25.02, FR-TST-196, FR-TST-341, FR-TST-345: the external tools of the nightly checks run in containers whose content is pinned by hashes.</summary>
[TestClass]
public sealed partial class ContainerPinTests
{
    [TestMethod]
    [DataRow("verapdf")]
    [DataRow("odfvalidator")]
    [DataRow("libreoffice")]
    public void EveryBaseImage_IsPinnedByItsDigest(string container)
    {
        string[] bases = [.. Read(container, "Dockerfile").Split('\n').Where(static line => line.StartsWith("FROM ", StringComparison.Ordinal))];

        Assert.IsNotEmpty(bases);
        foreach (string line in bases)
        {
            Assert.IsTrue(DigestPattern().IsMatch(line), line);
        }
    }

    // The nightly job either names the image with its digest and version, or builds the container of the repository.
    [TestMethod]
    public void VeraPdf_IsTheSameInTheContainerAndTheWorkflow()
    {
        string version = Read("verapdf", "version.txt").Trim();
        string image = Read("verapdf", "Dockerfile").Split('\n').Single(static line => line.StartsWith("FROM ", StringComparison.Ordinal))["FROM ".Length..].Trim();
        string workflow = File.ReadAllText(Path.Combine(RepoPaths.Root, ".github", "workflows", "nightly.yml"));

        Assert.IsTrue(Version.TryParse(version, out _), version);
        Assert.IsTrue(
            workflow.Contains(image + " # v" + version, StringComparison.Ordinal) || workflow.Contains("eng/containers/verapdf", StringComparison.Ordinal),
            "nightly.yml uses another veraPDF than eng/containers/verapdf.");
    }

    [TestMethod]
    public void OdfValidator_IsOneReleaseWithItsHash()
    {
        string version = Read("odfvalidator", "version.txt").Trim();
        string add = Read("odfvalidator", "Dockerfile").Split('\n').Single(static line => line.StartsWith("ADD ", StringComparison.Ordinal));

        Assert.IsTrue(Version.TryParse(version, out _), version);
        Assert.IsTrue(DownloadPattern().IsMatch(add), add);
        Assert.Contains($"/{version}/odfvalidator-{version}-jar-with-dependencies.jar ", add);
        Assert.Contains("docker build -t powersharp-odfvalidator eng/containers/odfvalidator", File.ReadAllText(Path.Combine(RepoPaths.Root, ".github", "workflows", "nightly.yml")));
    }

    [TestMethod]
    public void LibreOffice_HasACurrentAndAPreviousRelease()
    {
        string[][] releases = [.. Read("libreoffice", "versions.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(static line => !line.StartsWith('#')).Select(static line => line.Split(' '))];

        CollectionAssert.AreEqual((string[])["current", "previous"], releases.Select(static release => release[0]).ToArray());
        Assert.IsTrue(releases.All(static release => release.Length == 3 && HashPattern().IsMatch(release[2])));
        Assert.IsGreaterThan(Version.Parse(releases[1][1]), Version.Parse(releases[0][1]));
        Assert.Contains("sha256sum -c", Read("libreoffice", "Dockerfile"));
        Assert.Contains("install-test-fonts.sh", Read("libreoffice", "Dockerfile"));
    }

    private static string Read(string container, string file)
    {
        return File.ReadAllText(Path.Combine(RepoPaths.Root, "eng", "containers", container, file)).ReplaceLineEndings("\n");
    }

    [GeneratedRegex("^FROM [a-z0-9/._:-]+@sha256:[0-9a-f]{64}$")]
    private static partial Regex DigestPattern();

    // A folder that is new at the root would be missing in the images, whose builds take what this file lets through.
    [TestMethod]
    public void DockerIgnore_LetsEveryFolderOfTheRepositoryThrough()
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepoPaths.Root, ".dockerignore"));

        Assert.Contains("*", lines);
        foreach (string project in Directory.EnumerateFiles(RepoPaths.Root, "*.slnx").SelectMany(File.ReadAllLines).Where(static line => line.Contains("Path=\"", StringComparison.Ordinal)))
        {
            string path = project.Split("Path=\"")[1];
            Assert.Contains("!" + path[..path.IndexOfAny(['/', '"'])], lines, project);
        }
    }

    [GeneratedRegex("^ADD --checksum=sha256:[0-9a-f]{64} https://repo1\\.maven\\.org/maven2/org/odftoolkit/odfvalidator/")]
    private static partial Regex DownloadPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex HashPattern();
}
