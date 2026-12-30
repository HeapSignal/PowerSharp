// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>Reads and writes one value for each of <see cref="ChartMappingCases.All"/> (T16.02.04).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CHM-004")]
public sealed class ChartMappingValueTests
{
    public static IEnumerable<TestDataRow<int>> Cases => ChartMappingCases.All.Select(static (one, index) => new TestDataRow<int>(index) { DisplayName = one.Name });

    /// <summary>The value of the file is the value of the model, and it was another one before the change. What is only kept is still there after a save of the untouched deck.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    [MappingCases(MappingSides.Read)]
    public void AValueOfTheFile_IsThatOfTheModel(int index)
    {
        MappingCase one = ChartMappingCases.All[index];
        byte[] deck = ChartMappingDecks.Make(one.Deck);
        (byte[] changed, string part, int chart) = Change(one, deck);
        using var presentation = Presentation.Load(new MemoryStream(changed, writable: false));
        if (one.Model is not { } member)
        {
            _ = ChartMappingDecks.ChartOf(presentation, chart).Type;
            AssertWritten(one, ChartPackage.Read(ChartScenarios.Save(presentation)).Xml(part), ChartPackage.Read(changed).Xml(part));
            return;
        }

        Assert.AreEqual(one.Value, ChartModelPath.Get(ChartMappingDecks.ChartOf(presentation, chart), member));
        if (one.Xml is not null)
        {
            using var before = Presentation.Load(new MemoryStream(deck, writable: false));
            Assert.AreNotEqual(one.Value, ChartModelPath.Get(ChartMappingDecks.ChartOf(before, chart), member), "The deck has the value before the change, so that the case shows nothing.");
        }
    }

    /// <summary>A chart that is written from the model has the value; so has one whose member was set, when it can be set.</summary>
    [TestMethod]
    [DynamicData(nameof(Cases))]
    [MappingCases(MappingSides.Write)]
    public void AValueOfTheModel_IsWritten(int index)
    {
        MappingCase one = ChartMappingCases.All[index];
        byte[] deck = ChartMappingDecks.Make(one.Deck);
        (byte[] changed, string part, int chart) = Change(one, deck);
        XElement expected = ChartPackage.Read(changed).Xml(part);

        AssertWritten(one, ChartPackage.Read(FeatureCorpus.Rewrite(changed)).Xml(part), expected);

        if (one is { Xml: not null, Model: { } member })
        {
            using var presentation = Presentation.Load(new MemoryStream(deck, writable: false));
            Chart model = ChartMappingDecks.ChartOf(presentation, chart);
            if (one.Setting == MemberSetting.Refused)
            {
                Exception refusal = Assert.Throws<TargetInvocationException>(() => ChartModelPath.Set(model, member, one.Value!)).InnerException!;
                Assert.IsTrue(refusal is ArgumentException or InvalidOperationException, refusal.ToString());
            }
            else if (one.Setting != MemberSetting.Half)
            {
                Assert.AreEqual(one.Setting == MemberSetting.Written, ChartModelPath.Set(model, member, one.Value!), "The member can be set, or the case says why not.");
                if (one.Setting == MemberSetting.Written)
                {
                    AssertSet(one, ChartPackage.Read(ChartScenarios.Save(presentation)).Xml(part), expected);
                }
            }
        }
    }

    private static (byte[] Package, string Part, int Chart) Change(MappingCase one, byte[] deck)
    {
        var package = ChartPackage.Read(deck);
        (string part, int chart) = ChartMappingDecks.Find(package, one.At);
        if (one.Xml is not null)
        {
            XElement root = package.Xml(part);
            ChartMarkup.Set(root, one.At, one.Xml);
            package.SetXml(part, root);
        }

        return (package.ToArray(), part, chart);
    }

    private static void AssertWritten(MappingCase one, XElement actual, XElement expected)
    {
        AssertPlace(one.At, actual, expected);
        if (one.Written?.Split('=', 2) is [string at, string value])
        {
            Assert.AreEqual(value, ChartMarkup.Get(actual, at), at);
        }
    }

    // A member that was set changes one value, not the markup around it.
    private static void AssertSet(MappingCase one, XElement actual, XElement expected)
    {
        if (one.Xml?.StartsWith('<') != true)
        {
            AssertPlace(one.At, actual, expected);
        }
    }

    private static void AssertPlace(string at, XElement actual, XElement expected)
    {
        if (ChartMarkup.IsParent(expected, at))
        {
            // The writer may add elements with the value that their absence means.
            string[] children = ChartMarkup.Get(expected, at).Split(' ');
            Assert.AreSequenceEqual(children, [.. ChartMarkup.Get(actual, at).Split(' ').Where(children.Contains)], at);
            return;
        }

        Assert.AreEqual(Normalize(ChartMarkup.Get(expected, at)), Normalize(ChartMarkup.Get(actual, at)), at);
    }

    private static string Normalize(string value)
    {
        return value switch { "true" => "1", "false" => "0", _ => value };
    }
}
