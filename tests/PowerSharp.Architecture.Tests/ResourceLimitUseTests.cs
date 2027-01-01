// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Every limit of <c>ResourceLimits</c> is read by the library (spec 05 section 8). A limit that only a preset, an error message or a constant of the same value stands for can be set and has no effect.
/// </summary>
/// <remarks>The test reads the source text. A member of the same name of another type counts as a read, so a limit that is copied into the options of a part needs a test of that part too.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class ResourceLimitUseTests
{
    private const string LimitsFile = "src/PowerSharp.Primitives/Limits/LimitIds.g.cs";

    [GeneratedRegex(@"public static readonly LimitId (?<name>\w+) =", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Limit();

    [TestMethod]
    public void EveryLimit_IsReadSomewhere()
    {
        string root = RepositoryReader.Root;
        var unread = Limit().Matches(File.ReadAllText(Path.Combine(root, LimitsFile))).Select(static match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        Assert.IsGreaterThan(50, unread.Count, "The declarations of the limits were not found.");

        foreach (string path in SourceScans.EnumerateCSharpFiles(root, "src"))
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith("ResourceLimits", StringComparison.Ordinal) || name == "LimitIds.g.cs")
            {
                continue;
            }

            string text = File.ReadAllText(Path.Combine(root, path));
            if (unread.Any(limit => text.Contains(limit, StringComparison.Ordinal)))
            {
                unread.ExceptWith([.. LimitReads.Find(CodeMasker.Mask(text), unread)]);
            }
        }

        Assert.IsEmpty(unread, "Limits that can be set and that nothing reads: " + string.Join(", ", unread.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [DataRow("if (count > options.Limits.MaxThings) { }", true)]
    [DataRow("int most = (limits ?? ResourceLimits.Server).MaxThings;", true)]
    [DataRow("int? most = limits?.MaxThings;", true)]
    [DataRow("budget.Check(LimitIds.MaxThings, count);", true)]
    [DataRow("using var depth = budget.EnterDepth(LimitIds.MaxThings);", true)]
    [DataRow("private static readonly int s_most = ResourceLimits.Server.MaxThings;", false)]
    [DataRow("reporter.ThrowLimitExceeded(LimitIds.MaxThings, MaxThings, count);", false)]
    [DataRow("private const int MaxThings = 1000;", false)]
    [DataRow("if (count > Merger.MaxThings) { }", false)]
    [DataRow("if (count > Limits.MaxThings) { }", true)]
    [DataRow("return limits with { MaxThings = 5 };", false)]
    [DataRow("limits.MaxThings = 5;", false)]
    public void TheScan_TellsAReadFromANameOrADefault(string code, bool isRead)
    {
        Assert.AreEqual(isRead, LimitReads.Find(CodeMasker.Mask(code), new HashSet<string> { "MaxThings" }).Any());
    }
}
