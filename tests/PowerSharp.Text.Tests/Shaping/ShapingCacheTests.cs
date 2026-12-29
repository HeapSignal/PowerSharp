// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>Tests of what makes shaping fast (T35.05.04): the digests that pass over lookups and the plans that a face keeps.</summary>
[TestClass]
public class ShapingCacheTests
{
    /// <summary>A digest may say too often that a glyph can be in the set, never that a glyph of the set is not.</summary>
    [TestMethod]
    public void ADigest_NeverDeniesAGlyphOfTheSet()
    {
        var random = new Random(20261228);
        for (int round = 0; round < 300; round++)
        {
            GlyphDigest digest = default;
            var glyphs = new System.Collections.Generic.HashSet<ushort>();
            for (int i = random.Next(1, 6); i > 0; i--)
            {
                int start = random.Next(0, 65536);
                int end = Math.Min(65535, start + random.Next(0, round % 3 == 0 ? 2000 : 70));
                digest = digest.With((ushort)start, (ushort)end);
                glyphs.UnionWith(Enumerable.Range(start, end - start + 1).Select(static glyph => (ushort)glyph));
            }

            foreach (ushort glyph in glyphs)
            {
                Assert.IsTrue(digest.MayContain(glyph), $"round {round}, glyph {glyph}");
            }

            Assert.AreEqual(digest, digest.Union(default));
        }
    }

    [TestMethod]
    public void ADigestOfAFewGlyphs_DeniesNearlyAllOthers()
    {
        GlyphDigest digest = default(GlyphDigest).With(100, 100).With(1500, 1503);

        int allowed = Enumerable.Range(0, 65536).Count(glyph => digest.MayContain((ushort)glyph));

        Assert.IsLessThan(200, allowed);
        Assert.IsFalse(default(GlyphDigest).MayContain(0), "The empty set.");
        Assert.IsTrue(GlyphDigest.Everything.MayContain(65535));
    }

    /// <summary>Whatever an item differs in from another gives it a plan of its own, and the cache does not grow without a limit.</summary>
    [TestMethod]
    public void ThePlansOfAFace_AreKeptByWhatTheyDependOn()
    {
        var latin = ScriptTag.FromScript(UnicodeScript.Latin);
        var key = new FeaturePlanKey(latin, default, TextDirection.LeftToRight, false, true, true, false, default);
        FeaturePlanKey[] others =
        [
            key with { Script = ScriptTag.FromScript(UnicodeScript.Greek) },
            key with { Language = LanguageSystemTag.FromLanguage("tr") },
            key with { Direction = TextDirection.RightToLeft },
            key with { Vertical = true },
            key with { Ligatures = false },
            key with { Kerning = false },
            key with { SmallCaps = true },
            key with { Coordinates = PowerSharp.Text.Fonts.VariationCoordinates.FromNormalized([1000]) },
        ];
        var cache = new FeaturePlanCache();
        FeaturePlan plan = Plan();
        cache.Add(key, plan);

        Assert.AreSame(plan, cache.Find(key));
        foreach (FeaturePlanKey other in others)
        {
            Assert.IsNull(cache.Find(other), other.ToString());
        }

        for (int i = 1; i <= FeaturePlanCache.Capacity; i++)
        {
            cache.Add(key with { Coordinates = PowerSharp.Text.Fonts.VariationCoordinates.FromNormalized([i]) }, Plan());
        }

        Assert.IsNull(cache.Find(key), "The cache starts anew when it is full.");
    }

    private static FeaturePlan Plan()
    {
        return new FeaturePlan(default, default, [], [], []);
    }
}
