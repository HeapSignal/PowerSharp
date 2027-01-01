// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>Tests of the anchors that <see cref="TextReadSupport.ChildTracker"/> gives, below and beyond the 64 positions that it keeps as bits.</summary>
[TestClass]
public sealed class ChildTrackerTests
{
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Map_EveryThirdOf200ChildrenMapped_CountsTheMappedChildrenInFront()
    {
        var tracker = new TextReadSupport.ChildTracker();
        for (int index = 0; index < 200; index += 3)
        {
            tracker.Add(index);
        }

        for (int index = 0; index <= 200; index++)
        {
            // 0, 3, 6 and so on lie in front of a position: the position divided by three, rounded up.
            Assert.AreEqual((index + 2) / 3, tracker.Map(index), $"Position {index}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Map_ChildrenThatBecameSeveralItems_CountsEachItem()
    {
        var tracker = new TextReadSupport.ChildTracker();
        tracker.AddItems(0, 3);
        tracker.AddItems(1, 0);
        tracker.AddItems(2, 1);
        tracker.AddItems(70, 2);

        Assert.AreEqual((0, 3, 3, 4, 4, 6), (tracker.Map(0), tracker.Map(1), tracker.Map(2), tracker.Map(3), tracker.Map(70), tracker.Map(71)));

        tracker.Clear();
        Assert.AreEqual(0, tracker.Map(71));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Map_NothingMapped_IsZero()
    {
        var tracker = new TextReadSupport.ChildTracker();

        Assert.AreEqual(0, tracker.Map(63));
        Assert.AreEqual(0, tracker.Map(1000));
        Assert.AreEqual(0, TextReadSupport.ChildTracker.None.Map(5));
    }
}
