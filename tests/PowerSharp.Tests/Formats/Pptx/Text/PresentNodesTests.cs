// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>Tests of <see cref="PresentNodes"/>: few nodes are compared, many are looked up, and nodes are told apart by reference (SR-TXT-122).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-122")]
public sealed class PresentNodesTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(100)]
    public void Contains_KnowsWhatWasAdded_AlsoAfterAQuestion(int count)
    {
        var present = new PresentNodes();
        List<ModelNode> nodes = [];
        for (int i = 0; i < count; i++)
        {
            nodes.Add(new RunProperties());
            Assert.IsFalse(present.Contains(nodes[i]));
            present.Add(nodes[i]);
            present.Add(nodes[i]);
            Assert.IsTrue(present.Contains(nodes[i]));
        }

        Assert.IsTrue(nodes.TrueForAll(present.Contains));
        Assert.IsFalse(present.Contains(new RunProperties()));
    }
}
