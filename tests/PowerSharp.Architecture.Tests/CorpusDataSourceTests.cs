// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// No <c>[DynamicData]</c> source consists only of the files that are in the corpus cache: on a computer without the corpus, such as the runners of GitHub, it is empty,
/// and MSTest fails a test without a row. A source lists the files of the manifest, and the test that reads one that is not there is inconclusive with the reason.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-043")]
public sealed partial class CorpusDataSourceTests
{
    [TestMethod]
    public void NoDataSource_ConsistsOnlyOfCachedFiles()
    {
        List<string> violations = [];
        int sources = 0;
        foreach (string folder in new[] { "tests", "fuzz", "tools" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(RepositoryReader.Root, folder), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(RepositoryReader.Root, file).Replace('\\', '/');
                if (SourceScans.IsBuildOutput(relative))
                {
                    continue;
                }

                string source = File.ReadAllText(file);
                sources += Attributes().Count(source);
                // Only such a file can have one, and the search for the declarations is most of the work.
                if (source.Contains("IsCached", StringComparison.Ordinal))
                {
                    violations.AddRange(Find(source).Select(name => $"{relative}: {name} is empty without the corpus; leave out IsCached."));
                }
            }
        }

        Assert.IsGreaterThan(500, sources);
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("public static IEnumerable<string> Files => Corpus.Default.Files.Where(static file => file.IsCached).Select(static file => file.Id);", true)]
    [DataRow("public static IEnumerable<string> Files => Corpus.Default.Files.Where(static file => file is { IsCached: true }).Select(static file => file.Id);", true)]
    [DataRow("public static IEnumerable<string> Files()\n    {\n        return Corpus.Default.Files.Where(static file => file.IsCached).Select(static file => file.Id);\n    }", true)]
    [DataRow("public static IEnumerable<string> Files()\n    {\n        var cached = Corpus.Default.Files.Where(static file => file.IsCached).Select(static file => file.Id);\n        return [Built, .. cached];\n    }", false)]
    [DataRow("public static IEnumerable<string> Files => Corpus.Default.Files.Select(static file => file.Id);", false)]
    [DataRow("public static IEnumerable<string> Files => Corpus.Default.Files.Select(static file => file.Id);\n\n    private static bool Has(CorpusFile file)\n    {\n        return file.IsCached;\n    }", false)]
    public void Find_KnowsASourceThatIsEmptyWithoutTheCorpus(string declaration, bool isViolation)
    {
        string source = "public sealed class SomeTests\n{\n    " + declaration + "\n\n    [TestMethod]\n    [DynamicData(nameof(Files))]\n    public void Test(string id)\n    {\n    }\n}\n";

        CollectionAssert.AreEqual(isViolation ? ["Files"] : Array.Empty<string>(), Find(source).ToArray());
    }

    // The sources that a file declares itself. A declaration with a body ends at the brace of its member, any other at a semicolon at the end of a line.
    private static IEnumerable<string> Find(string source)
    {
        source = source.ReplaceLineEndings("\n");
        foreach (string name in Attributes().Matches(source).Select(static match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal))
        {
            Match start = Regex.Match(source, @"\n    (public|internal|private|protected) static [^\n;={]*\b" + name + @"\b", RegexOptions.CultureInvariant);
            if (!start.Success)
            {
                continue;
            }

            int line = source.IndexOf('\n', start.Index + 1);
            string close = source.AsSpan(line).StartsWith("\n    {\n") ? "\n    }" : ";\n";
            int end = source.IndexOf(close, start.Index + start.Length, StringComparison.Ordinal);
            string declaration = source[start.Index..(end < 0 ? source.Length : end)];
            if (declaration.Contains("IsCached", StringComparison.Ordinal) && !FixedRow().IsMatch(declaration))
            {
                yield return name;
            }
        }
    }

    [GeneratedRegex(@"\[DynamicData\((nameof\((\w+\.)*(?<name>\w+)\)|""(?<name>\w+)"")", RegexOptions.CultureInvariant)]
    private static partial Regex Attributes();

    // A collection expression with a row that is always there before the files of the corpus.
    [GeneratedRegex(@"\[\s*[^\s.\[\]][^\[\]]*,\s*\.\.", RegexOptions.CultureInvariant)]
    private static partial Regex FixedRow();
}
