// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Every row of the mapping tables of spec 16 holds in reading and in writing (T16.02.04). The rows come from the chapter, so that a new row without a test fails. A row is checked by its own words: a value or an element
/// that it names is changed in the file of a chart; then the members that it names, and that is the read test, have to change in the model, and the change has to be in the part that is written from the model, which is the
/// write test. What a row calls preserved has to be written. The rows of <see cref="s_byHand"/> say something else and have a test of their own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-004")]
public sealed partial class ChartMappingCoverageTests
{
    // How many charts are tried for a row: a value can be without effect in one of them.
    private const int MaxDonors = 12;

    private static readonly Dictionary<string, string> s_namespaces = new(StringComparer.Ordinal)
    {
        ["c"] = "http://schemas.openxmlformats.org/drawingml/2006/chart",
        ["a"] = "http://schemas.openxmlformats.org/drawingml/2006/main",
        ["cx"] = ChartDecks.ExtendedNamespace,
        ["cdr"] = "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing",
        ["cs"] = "http://schemas.microsoft.com/office/drawing/2012/chartStyle",
        ["c14"] = "http://schemas.microsoft.com/office/drawing/2007/8/2/chart",
        ["c15"] = "http://schemas.microsoft.com/office/drawing/2012/chart",
        ["c16"] = "http://schemas.microsoft.com/office/drawing/2014/chart",
        ["c16r3"] = "http://schemas.microsoft.com/office/drawing/2017/03/chart",
    };

    // The elements that the rows of a table are children of, where the rows do not say it.
    private static readonly Dictionary<string, string> s_parents = new(StringComparer.Ordinal)
    {
        ["5.3.1"] = "^chartSpace$",
        ["5.3.2"] = "^chart$",
        ["5.3.3"] = "^view3D$",
        ["5.3.4"] = "^(floor|sideWall|backWall)$",
        ["5.4.1"] = "^plotArea$",
        ["5.4.2"] = "^plotArea$",
        ["5.4.3"] = "Chart$",
        ["5.4.5"] = "^ser$",
        ["5.4.6"] = "^dTable$",
        ["5.6.2"] = "^dLbls?$",
        ["5.6.3"] = "^trendline$",
        ["5.6.4"] = "^errBars$",
        ["5.7.1"] = "Ax$",
        ["5.7.2"] = "Ax$",
        ["5.8.1"] = "^title$",
        ["5.8.2"] = "^legend$",
        ["5.10.1"] = "^chartStyle$",
        ["5.11.5"] = "^axis$",
    };

    // Rows with a rule instead of an element with a member, and the test that has it.
    private static readonly Dictionary<string, string> s_byHand = new(StringComparer.Ordinal);

    // The rare charts that cannot be written.
    private static readonly List<string> s_refused = [];

    private static readonly Lazy<Donor[]> s_donors = new(static () => [.. MakeDonors()]);

    // Between a row and what is wrong with it.
    private const string Separator = " => ";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void EveryRow_IsReadAndWritten()
    {
        IReadOnlyList<ChartMappingRow> rows = ChartMappingTable.Read(CorpusApi.Default.RepositoryRoot);
        Assert.IsGreaterThan(500, rows.Count);
        string[] unknown = [.. s_byHand.Keys.Where(key => !rows.Any(row => IsKey(row, key)))];
        Assert.IsEmpty(unknown, "Rows that the chapter no longer has: " + string.Join(", ", unknown));

        string[] faults = [.. FindFaults(rows.Where(static row => row.Table != "5.14.1" && !s_byHand.Keys.Any(key => IsKey(row, key))))];

        TestContext.WriteLine($"{rows.Count} rows, {faults.Length} without a test");

        // The rows that still have no check (T16.02.04 is open until the file is empty). A row that has one now has to leave the file.
        string path = Path.Combine(CorpusApi.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Charts", "Generated", "open-mapping-rows.txt");
        string[] open = [.. faults.Select(static fault => fault[..fault.IndexOf(Separator, StringComparison.Ordinal)]).Distinct().Order(StringComparer.Ordinal)];
        if (SnapshotMode.IsUpdateMode())
        {
            File.WriteAllLines(path, open);
        }

        Assert.IsEmpty(s_refused, string.Join('\n', s_refused));
        string[] known = File.ReadAllLines(path);
        Assert.IsEmpty(open.Except(known), "Rows without a check:\n" + string.Join('\n', faults.Where(fault => !known.Any(row => fault.StartsWith(row, StringComparison.Ordinal)))));
        Assert.IsEmpty(known.Except(open), "Rows that have a check now; take them out of open-mapping-rows.txt:\n" + string.Join('\n', known.Except(open)));
    }

    // Two rows, one of which names a member that does not exist, as a check of the check.
    [TestMethod]
    public void ARowWithoutAnEffect_IsReported()
    {
        const string Chapter = """
            **Table 5.3.1: sample.**

            | Element or attribute | Model member | Default and notes |
            |---|---|---|
            | `c:roundedCorners@val` | `Chart.RoundedCorners` | |
            | `c:lang@val` | `Chart.Nothing` | |
            | `c:notThere@val` | `Chart.Date1904` | |

            | `c:other` | not a row of the table | |
            """;
        IReadOnlyList<ChartMappingRow> rows = ChartMappingTable.Parse(Chapter);

        string[] faults = [.. FindFaults(rows)];

        Assert.HasCount(3, rows);
        Assert.HasCount(2, faults);
        Assert.Contains("c:lang@val", faults[0]);
        Assert.Contains("read", faults[0]);
        Assert.Contains("c:notThere@val", faults[1]);
    }

    private static bool IsKey(ChartMappingRow row, string key)
    {
        return (row.Table + " " + row.Name).StartsWith(key, StringComparison.Ordinal);
    }

    private static IEnumerable<string> FindFaults(IEnumerable<ChartMappingRow> rows)
    {
        foreach (ChartMappingRow row in rows)
        {
            string[] members = GetMembers(row);
            foreach (Target target in GetTargets(row))
            {
                if (Check(row, target, members) is { } fault)
                {
                    yield return $"{row}: {target}{Separator}{fault}";
                }
            }
        }
    }

    // The parts of the first cell outside of parentheses.
    private static Target[] GetTargets(ChartMappingRow row)
    {
        Target[] targets = [.. TokenPattern().Matches(ParenthesisPattern().Replace(row.Cells[0], string.Empty)).Select(match => Target.Parse(match.Groups[1].Value, s_parents.GetValueOrDefault(row.Table)))];
        return targets.Length > 0 ? targets : [new Target([row.Name], null, null)];
    }

    private static string[] GetMembers(ChartMappingRow row)
    {
        string text = row.Cells[row.Table == "5.9" ? 4 : 1];
        return text.Contains("preserved", StringComparison.Ordinal) ? [] : [.. MemberPattern().Matches(ParenthesisPattern().Replace(text, string.Empty)).Select(static match => match.Groups[1].Value.Split('.')[^1])];
    }

    private static string? Check(ChartMappingRow row, Target target, string[] members)
    {
        bool isRead = false;
        bool isWritten = false;
        int tried = 0;
        string reason = string.Empty;
        foreach (Donor donor in s_donors.Value)
        {
            foreach (string part in donor.Package.ChartFamily.ToArray())
            {
                XElement root = donor.Roots[part];
                XElement? element = root.DescendantsAndSelf().FirstOrDefault(target.IsMatch);
                if (element is null || tried++ == MaxDonors)
                {
                    continue;
                }

                foreach (Action<XElement> change in GetChanges(row, target, element))
                {
                    XElement copy = new(root);
                    change(copy.DescendantsAndSelf().First(target.IsMatch));
                    byte[] changed = donor.With(part, copy);
                    try
                    {
                        isRead |= members.Length == 0 || donor.Read(changed).Any(line => IsAbout(line, members));
                        isWritten |= Count(ChartPackage.Read(FeatureCorpus.Rewrite(changed)), part, target) == Count(copy, target) && Count(ChartPackage.Read(donor.Rewritten), part, target) == Count(root, target);
                    }
                    catch (PowerSharpException refused)
                    {
                        // A chart without what the change took away cannot be written, so the chart as it was shows the row.
                        reason = refused.GetType().Name + ": " + refused.Message;
                        isRead |= members.Length == 0 || donor.Has(members);
                        isWritten |= Count(ChartPackage.Read(donor.Rewritten), part, target) == Count(root, target);
                    }

                    if (isRead && isWritten)
                    {
                        return null;
                    }
                }
            }
        }

        return tried == 0 ? "no chart has it" : (isRead ? string.Empty : "not read as " + string.Join(", ", members) + "; ") + (isWritten ? string.Empty : "not written") + (reason.Length > 0 ? " (" + reason + ")" : string.Empty);
    }

    private static bool IsAbout(string line, string[] members)
    {
        return line[..line.IndexOf('=', StringComparison.Ordinal)].Split('/', '[').Any(step => members.Contains(step, StringComparer.Ordinal));
    }

    // The values of an attribute, or the number of the elements, in their order.
    private static string Count(XElement root, Target target)
    {
        return string.Join('|', root.DescendantsAndSelf().Where(target.IsMatch).Select(element => target.Attribute is { } attribute ? Normalize(element.Attribute(attribute)!.Value) : element.HasElements ? "+" : element.Value));
    }

    private static string Count(ChartPackage package, string part, Target target)
    {
        return package.Has(part) ? Count(package.Xml(part), target) : "no part";
    }

    private static string Normalize(string value)
    {
        return value switch
        {
            "true" => "1",
            "false" => "0",
            _ => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number.ToString("R", CultureInfo.InvariantCulture) : value,
        };
    }

    // Other values that the row allows, or the element is left out.
    private static IEnumerable<Action<XElement>> GetChanges(ChartMappingRow row, Target target, XElement element)
    {
        if (target.Attribute is not { } attribute)
        {
            if (!element.HasElements && element.Value.Length > 0)
            {
                foreach (string value in GetValues(row, element.Value))
                {
                    yield return changed => changed.Value = value;
                }
            }

            if (element.Parent is not null)
            {
                yield return static changed => (changed.Parent is { Name.LocalName: "ext" } extension ? extension : changed).Remove();
            }

            yield break;
        }

        foreach (string value in GetValues(row, element.Attribute(attribute)!.Value))
        {
            yield return changed => changed.SetAttributeValue(attribute, value);
        }
    }

    private static IEnumerable<string> GetValues(ChartMappingRow row, string old)
    {
        string[] named = [.. NamePattern().Matches(row.Cells[0]).Select(static match => match.Groups[1].Value)];
        if (named.Contains(old, StringComparer.Ordinal))
        {
            return named.Where(value => value != old).Take(3);
        }

        if (old is "0" or "1" or "true" or "false")
        {
            return [old is "0" or "false" ? "1" : "0", "2"];
        }

        return double.TryParse(old, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? [(number + 1).ToString("R", CultureInfo.InvariantCulture), (number - 1).ToString("R", CultureInfo.InvariantCulture), (number / 2).ToString("R", CultureInfo.InvariantCulture)]
            : [old + "x", .. named.Take(3)];
    }

    private static IEnumerable<Donor> MakeDonors()
    {
        foreach ((string name, Func<byte[]> make) in ChartDecks.All.Concat(ChartEdits.All.Where(static edit => edit.Key != "presets")).Append(new("declared", ChartDecks.Declared)))
        {
            yield return new Donor(name, ChartPackage.Read(make()));
        }

        foreach (string name in ChartDecks.RareNames)
        {
            Donor? donor = null;
            try
            {
                donor = new Donor("rare " + name, ChartPackage.Read(ChartDecks.Rare(name)));
            }
            catch (PowerSharpException refused)
            {
                s_refused.Add(name + ": " + refused.Message);
            }

            if (donor is not null)
            {
                yield return donor;
            }
        }

        foreach (ChartVariant type in ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown)))
        {
            yield return new Donor(type.ToString(), ChartPackage.Read(ChartEdits.Create(type)));
        }
    }

    [GeneratedRegex(@"\([^()]*(?:\([^()]*\)[^()]*)*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ParenthesisPattern();

    [GeneratedRegex(@"`((?:[a-z0-9]+:\w+/)*(?:[a-z0-9]+:\w+)?(?:@\w+)?)`", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"`([A-Z][\w.]*)`", RegexOptions.CultureInvariant)]
    private static partial Regex MemberPattern();

    [GeneratedRegex(@"`(\w+)`", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    /// <summary>An element or an attribute that a row names.</summary>
    private sealed record Target(string[] Path, string? Attribute, Regex? Parent)
    {
        public static Target Parse(string text, string? parent)
        {
            string[] parts = text.Split('@');
            string[] path = parts[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
            return new Target(path, parts.Length > 1 ? parts[1] : null, path.Length == 1 && parent is not null ? new Regex(parent, RegexOptions.CultureInvariant) : null);
        }

        public bool IsMatch(XElement element)
        {
            XElement? step = element;
            for (int i = Path.Length - 1; i >= 0; i--)
            {
                string[] name = Path[i].Split(':');
                if (step is null || name.Length != 2 || step.Name.LocalName != name[1] || step.Name.NamespaceName != s_namespaces.GetValueOrDefault(name[0]))
                {
                    return false;
                }

                step = step.Parent;
            }

            return (Attribute is null || element.Attribute(Attribute) is not null) && (Parent is null || (element.Parent is { } parent && Parent.IsMatch(parent.Name.LocalName)));
        }

        public override string ToString()
        {
            return string.Join('/', Path) + (Attribute is null ? string.Empty : "@" + Attribute);
        }
    }

    /// <summary>A deck whose charts are changed.</summary>
    private sealed class Donor
    {
        private readonly HashSet<string> _model;

        public Donor(string name, ChartPackage package)
        {
            Name = name;
            Package = package;
            Roots = package.ChartFamily.ToDictionary(static part => part, package.Xml);
            _model = ReadModel(package.ToArray());
            Rewritten = FeatureCorpus.Rewrite(package.ToArray());
        }

        public string Name { get; }

        public ChartPackage Package { get; }

        public Dictionary<string, XElement> Roots { get; }

        public byte[] Rewritten { get; }

        public byte[] With(string part, XElement root)
        {
            byte[] old = Package[part];
            Package.SetXml(part, root);
            byte[] result = Package.ToArray();
            Package[part] = old;
            return result;
        }

        /// <summary>Gives what is another value in the model.</summary>
        public IEnumerable<string> Read(byte[] changed)
        {
            HashSet<string> model = ReadModel(changed);
            return model.Except(_model).Concat(_model.Except(model));
        }

        /// <summary>Tells whether the model has one of the members.</summary>
        public bool Has(string[] members)
        {
            return _model.Any(line => IsAbout(line, members));
        }

        private static HashSet<string> ReadModel(byte[] package)
        {
            using var presentation = Presentation.Load(new MemoryStream(package, writable: false));
            HashSet<string> lines = [];
            int index = 0;
            foreach (ChartShape frame in presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartShape>()))
            {
                string chart = "#" + (index++).ToString(CultureInfo.InvariantCulture);
                lines.UnionWith(ChartModelText.Of(frame.Chart).Select(line => chart + line));
            }

            return lines;
        }
    }
}
