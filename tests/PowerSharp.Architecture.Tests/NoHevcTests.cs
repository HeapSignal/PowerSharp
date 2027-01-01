// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// No published package or program decodes HEVC (T14.31.02, FR-IMG-386, D-212): H.265 is covered by patents, and the MIT license grants no right to them. The decoder of the repository is
/// in <c>PowerSharp.Imaging.Heic</c>, which is not packed, and which nothing but tests and fuzzing may refer to.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-386")]
public sealed class NoHevcTests
{
    private const string Decoder = "PowerSharp.Imaging.Heic";

    private static bool IsOfHevc(string typeName)
    {
        string name = typeName[(typeName.LastIndexOfAny(['.', '+', '/']) + 1)..];
        return name.StartsWith("Hevc", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Heic", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("H265", StringComparison.OrdinalIgnoreCase)
            || typeName.StartsWith(Decoder + ".", StringComparison.Ordinal);
    }

    // What a project takes in: references, linked files and grants, but no comments.
    private static bool Mentions(string projectXml)
    {
        return XDocument.Parse(projectXml).Descendants().Attributes().Any(static attribute => attribute.Value.Contains(Decoder, StringComparison.OrdinalIgnoreCase));
    }

    // The projects whose output leaves the repository: the packages and the programs under src, the applications, and the playground of the documentation site.
    private static List<string> PublishedProjects()
    {
        string root = RepositoryReader.Root;
        return
        [
            .. RepositoryReader.ReadSourceProjects().Where(static project => project.Name != Decoder).Select(project => Path.Combine(root, project.RelativePath)),
            Path.Combine(root, "apps", "agent-server", "PowerSharp.AgentServer.csproj"),
            Path.Combine(root, "tools", "DocsPlayground", "DocsPlayground.csproj"),
        ];
    }

    [TestMethod]
    public void PublishedAssemblies_ContainNoHevcType()
    {
        List<MetadataFacts> assemblies = [.. RepositoryReader.ReadCompiledAssemblies().Where(static assembly => assembly.Name != Decoder).Select(static assembly => MetadataFacts.ReadFile(assembly.Path))];

        foreach (string program in (string[])["PowerSharp.Imaging", "PowerSharp.Cli", "PowerSharp.Mcp.Tool", "PowerSharp.All"])
        {
            Assert.IsTrue(RepositoryReader.ReadSourceProjects().Any(project => project.Name == program), program);
        }

        Assert.IsTrue(assemblies.Any(static facts => facts.AssemblyName == "PowerSharp.Imaging"), "The compiled assemblies were not found; see layering-assemblies.txt.");
        Assert.IsEmpty(
            assemblies.SelectMany(static facts => facts.DefinedTypes.Where(static type => IsOfHevc(type.FullName)).Select(type => facts.AssemblyName + " contains " + type.FullName)),
            "A published assembly decodes HEVC (FR-IMG-386).");
        Assert.IsEmpty(assemblies.Where(static facts => facts.AssemblyReferences.Contains(Decoder)).Select(static facts => facts.AssemblyName), "A published assembly refers to the decoder (FR-IMG-386).");
    }

    [TestMethod]
    public void TheScan_FindsTheTypesOfTheDecoder()
    {
        var decoder = MetadataFacts.ReadFile(RepositoryReader.ReadCompiledAssemblies().Single(static assembly => assembly.Name == Decoder).Path);

        Assert.IsGreaterThan(10, decoder.DefinedTypes.Count(static type => IsOfHevc(type.FullName)));
        Assert.IsFalse(IsOfHevc("PowerSharp.Imaging.Codecs.IsoBmff.HeifPictureReader"), "AVIF uses the container too.");
    }

    [TestMethod]
    public void PublishedProjects_DoNotReferToTheDecoder()
    {
        List<string> projects = PublishedProjects();

        Assert.IsEmpty(projects.Where(static project => Mentions(File.ReadAllText(project))), "A published project refers to " + Decoder + " (FR-IMG-386).");
        Assert.IsTrue(Mentions("<Project><ItemGroup><ProjectReference Include=\"..\\PowerSharp.Imaging.Heic\\PowerSharp.Imaging.Heic.csproj\" /></ItemGroup></Project>"));
        Assert.IsTrue(Mentions("<Project><ItemGroup><Compile Include=\"..\\PowerSharp.Imaging.Heic\\*.cs\" /></ItemGroup></Project>"));
    }

    // A published project that referred to a project outside src, apps and the playground could reach the decoder through it.
    [TestMethod]
    public void PublishedProjects_ReferToPublishedProjectsOnly()
    {
        List<string> projects = PublishedProjects();
        HashSet<string> published = [.. projects.Select(static project => Path.GetFileNameWithoutExtension(project))];

        Assert.IsEmpty(projects.SelectMany(project => RepositoryReader.ParseProject(project, File.ReadAllText(project)).ProjectReferences.Where(reference => !published.Contains(reference)).Select(reference => project + " refers to " + reference)));
    }

    [TestMethod]
    public void TheDecoder_CannotBePacked()
    {
        string root = RepositoryReader.Root;
        var project = XDocument.Load(Path.Combine(root, "src", Decoder, Decoder + ".csproj"));

        Assert.AreEqual("false", project.Descendants("IsPackable").Single().Value);
        Assert.DoesNotContain(";" + Decoder + ";", File.ReadAllText(Path.Combine(root, "Directory.Build.props")), "A project on the list of packages can be packed.");
        Assert.DoesNotContain("\"" + Decoder + "\"", File.ReadAllText(Path.Combine(root, "eng", "package-layouts.json")));
        Assert.DoesNotContain("InternalsVisibleTo Include=\"" + Decoder + "\"", File.ReadAllText(Path.Combine(root, "src", "PowerSharp.Imaging", "PowerSharp.Imaging.csproj")), "The decoder plugs in through public types alone.");
    }
}
