// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Collections;

namespace PowerSharp.Primitives.Tests.Collections;

/// <summary>The tables that stand in for frozen dictionaries of value types (T35.08.05): they find what a dictionary with the same content finds.</summary>
[TestClass]
public sealed class TableTests
{
    [TestMethod]
    [TestCategory("T35.08.05")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(16)]
    public void AKeyTableIsTheDictionaryWithItsKeys(int capacity)
    {
        var expected = new Dictionary<(int, DayOfWeek), string>();
        var table = new KeyTable<(int, DayOfWeek), string>(capacity);
        for (int i = 0; i < 500; i++)
        {
            (int, DayOfWeek) key = ((i * 7919) - 1000, (DayOfWeek)(i % 7));
            expected.Add(key, "v" + i);
            Assert.IsFalse(table.ContainsKey(key));
            table.Add(key, "v" + i);
        }

        Assert.AreEqual(expected.Count, table.Count);
        CollectionAssert.AreEqual(expected.Keys.ToArray(), table.Keys.ToArray());
        foreach (((int, DayOfWeek) key, string value) in expected)
        {
            Assert.IsTrue(table.TryGetValue(key, out string? found));
            Assert.AreEqual(value, found);
            Assert.AreEqual(value, table[key]);
            Assert.AreEqual(value, table.GetValueOrDefault(key));
        }

        Assert.IsFalse(table.TryGetValue((1, DayOfWeek.Monday), out _));
        Assert.IsNull(table.GetValueOrDefault((1, DayOfWeek.Monday)));
        _ = Assert.ThrowsExactly<KeyNotFoundException>(() => table[(1, DayOfWeek.Monday)]);
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void AKeyTableRefusesAKeyThatItHas()
    {
        var table = new KeyTable<Guid, int> { [Guid.Empty] = 1 };
        Assert.IsFalse(table.TryAdd(Guid.Empty, 2));
        _ = Assert.ThrowsExactly<ArgumentException>(() => table.Add(Guid.Empty, 2));
        Assert.AreEqual(1, table[Guid.Empty]);
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void ANameTableFindsNamesAndPartsOfTexts()
    {
        var table = new NameTable<DayOfWeek>(StringComparer.OrdinalIgnoreCase) { ["sun"] = DayOfWeek.Sunday, ["mon"] = DayOfWeek.Monday };
        Assert.AreEqual(DayOfWeek.Monday, table["MON"]);
        Assert.IsTrue(table.TryGetValue("a sun b".AsSpan(2, 3), out DayOfWeek day));
        Assert.AreEqual(DayOfWeek.Sunday, day);
        Assert.IsFalse(table.TryGetValue("tue", out _));
        Assert.AreEqual(DayOfWeek.Friday, table.GetValueOrDefault("tue", DayOfWeek.Friday));

        // A name that comes after the first lookup is found too.
        table.Add("tue", DayOfWeek.Tuesday);
        Assert.IsTrue(table.ContainsKey("Tue"));
        Assert.IsFalse(table.TryAdd("tue", DayOfWeek.Friday));
        table["tue"] = DayOfWeek.Wednesday;
        Assert.AreEqual("tue", table.FindName(DayOfWeek.Wednesday));
        Assert.IsNull(table.FindName(DayOfWeek.Friday));
        Assert.AreEqual("mon sun tue", string.Join(' ', table.Names.Order(StringComparer.Ordinal)));
        Assert.AreEqual(3, table.Count);
        _ = Assert.ThrowsExactly<ArgumentException>(() => table.Add("SUN", DayOfWeek.Sunday));
        _ = Assert.ThrowsExactly<KeyNotFoundException>(() => table["fri"]);
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    public void ANameTableIsCaseSensitiveWhenItsComparerIs()
    {
        var table = new NameTable<int>(StringComparer.Ordinal) { ["a"] = 0 };
        Assert.IsTrue(table.TryGetValue("a", out int value));
        Assert.AreEqual(0, value);
        Assert.IsFalse(table.ContainsKey("A"));
    }
}
