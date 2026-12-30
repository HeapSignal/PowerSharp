// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.ML.Tokenizers;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tools.Tokens;

namespace PowerSharp.Ai.Tokenizers.Tests;

/// <summary>The exact estimator over the published vocabularies (T39.20.01, FR-AIS-154), against counts that a tokenizer without that package gives.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-154")]
public sealed class BpeTokenEstimatorTests
{
    // The counts that the cookbook of the publisher of the vocabularies prints for these texts.
    [TestMethod]
    [DataRow("", 0, 0, 0)]
    [DataRow("antidisestablishmentarianism", 5, 6, 6)]
    [DataRow("2 + 2 = 4", 5, 7, 7)]
    [DataRow("お誕生日おめでとう", 14, 9, 8)]
    public void Count_GivesThePublishedCounts(string text, int r50k, int cl100k, int o200k)
    {
        Assert.AreEqual(r50k, Vocabularies.Estimator(TokenEncoding.R50kBase).Count(text));
        Assert.AreEqual(cl100k, Vocabularies.Estimator(TokenEncoding.Cl100kBase).Count(text));
        Assert.AreEqual(o200k, Vocabularies.Estimator(TokenEncoding.O200kBase).Count(text));
    }

    [TestMethod]
    [DataRow(TokenEncoding.R50kBase)]
    [DataRow(TokenEncoding.Cl100kBase)]
    [DataRow(TokenEncoding.O200kBase)]
    [Timeout(TestTimeouts.Slow)]
    public void Count_EdgeTexts_AgreesWithTheReferenceTokenizer(TokenEncoding encoding)
    {
        string[] texts =
        [
            " ", "   ", "\r\n\r\n", " \n \n", "a  b", "\t\ta", "\u00A0x", "I'm we'LL IT'S don't", "1234567", " 12 345", "٣٤٥٦",
            "<|endoftext|>", "a<|endofprompt|>b", "\0\u0001", "e\u0301\u0302", "\U0001F468\u200D\U0001F469\u200D\U0001F467", "a\uD800b", "\uDC00", "\uD83D\uDE00\uD83D",
            "{\"id\":\"s1\",\"t\":[1,2,3]}", "////\n//", new string('=', 300), new string(' ', 300) + "x", string.Concat(Enumerable.Repeat("ab", 500)),
        ];
        var reference = BytePairTokenizer.Read(Vocabularies.NameOf(encoding), new StringReader(Encoding.ASCII.GetString(Vocabularies.Read(encoding))));
        BpeTokenEstimator estimator = Vocabularies.Estimator(encoding);

        foreach (string text in texts)
        {
            Assert.AreEqual(reference.Count(text), estimator.Count(text), "text " + Array.IndexOf(texts, text));
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Count_LongRunWithoutABreak_TakesNoLongTime()
    {
        // One piece of the pattern: a tokenizer that looks at every pair again after each join would need minutes.
        BpeTokenEstimator estimator = Vocabularies.Estimator(TokenEncoding.O200kBase);
        const int Length = 400_000;

        int count = estimator.Count(string.Concat(Enumerable.Range(0, Length).Select(static i => (char)('a' + (i * (long)i % 23)))));

        Assert.IsGreaterThan(Length / 8, count);
        Assert.IsLessThan(Length, count);
    }

    [TestMethod]
    public async Task Count_FromManyThreads_IsAlwaysTheSame()
    {
        BpeTokenEstimator estimator = Vocabularies.Estimator(TokenEncoding.Cl100kBase);
        string[] texts = [.. Vocabularies.Corpus().Take(8).SelectMany(static file => file.Samples)];
        int expected = texts.Sum(text => estimator.Count(text));

        int[] counts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => texts.Sum(text => estimator.Count(text)))));

        Assert.IsTrue(counts.All(count => count == expected), string.Join(", ", counts));
    }

    [TestMethod]
    public void Load_FromPathStreamAndMemory_IsTheSame_AndTheStreamStaysOpen()
    {
        const string Text = "Quarterly results: 12 % growth, 3 risks.";
        byte[] content = Vocabularies.Read(TokenEncoding.R50kBase);
        int expected = Vocabularies.Estimator(TokenEncoding.R50kBase).Count(Text);
        using TestTempDirectory directory = new();
        string path = Path.Combine(directory.Path, "vocabulary.tiktoken");
        File.WriteAllBytes(path, content);
        using var stream = new MemoryStream(content);

        Assert.AreEqual(expected, BpeTokenEstimator.Load(TokenEncoding.R50kBase, path).Count(Text));
        Assert.AreEqual(expected, BpeTokenEstimator.Load(TokenEncoding.R50kBase, stream).Count(Text));
        Assert.IsTrue(stream.CanRead);
    }

    [TestMethod]
    public void Load_AnotherContent_IsRefused()
    {
        byte[] small = Encoding.ASCII.GetBytes("YQ== 0\n");

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => BpeTokenEstimator.Load(TokenEncoding.O200kBase, small));
        StringAssert.Contains(exception.Message, "O200kBase", StringComparison.Ordinal);
        Assert.ThrowsExactly<InvalidDataException>(() => BpeTokenEstimator.Load(TokenEncoding.O200kBase, new MemoryStream(small)));
        Assert.ThrowsExactly<InvalidDataException>(() => BpeTokenEstimator.Load(TokenEncoding.O200kBase, new MemoryStream(new byte[(16 * 1024 * 1024) + 1])));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BpeTokenEstimator.Load((TokenEncoding)9, small));
        Assert.ThrowsExactly<ArgumentNullException>(() => BpeTokenEstimator.Load(TokenEncoding.O200kBase, (Stream)null!));
        Assert.ThrowsExactly<ArgumentException>(() => BpeTokenEstimator.Load(TokenEncoding.O200kBase, string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => new BpeTokenEstimator(null!));
    }

    [TestMethod]
    public void OwnTokenizer_VocabularyWithMerges_IsCounted()
    {
        // Runs without a published vocabulary: a byte pair encoding in the form of two files, a vocabulary and the list of its joins.
        using var vocabulary = new MemoryStream(Encoding.UTF8.GetBytes("""{"a":0,"b":1,"c":2,"ab":3,"abc":4}"""));
        using var merges = new MemoryStream(Encoding.UTF8.GetBytes("a b\nab c\n"));
        var estimator = new BpeTokenEstimator(BpeTokenizer.Create(vocabulary, merges));

        Assert.AreEqual(1, estimator.Count("abc"));
        Assert.AreEqual(2, estimator.Count("abca"));
        Assert.AreEqual(3, estimator.Count("cba"));
        Assert.AreEqual(0, estimator.Count(string.Empty));
    }

    [TestMethod]
    public void BudgetedViewsAndChunks_UseIt()
    {
        BpeTokenEstimator estimator = Vocabularies.Estimator(TokenEncoding.O200kBase);
        using var deck = Presentation.Create();
        for (int i = 0; i < 12; i++)
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
            _ = slide.Shapes.Shapes.AddTextBox(
                new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(2)),
                $"Point {i}: revenue grew by {i * 3} % in the region, and the team opened offices in Pune, Leipzig and Austin.");
        }

        DeckView view = deck.Describe(new DescribeOptions { MaxTokens = 600, Tokens = estimator });

        int size = estimator.Count(view.ToJson());
        Assert.IsLessThanOrEqualTo(600, size);
        Assert.IsGreaterThan(300, size, "the budget is used");

        IReadOnlyList<DeckChunk> chunks = DeckChunker.Chunk(deck, new ChunkOptions { MaxTokens = 12, Tokens = estimator });

        Assert.IsGreaterThan(12, chunks.Count);
        Assert.IsTrue(chunks.All(chunk => estimator.Count(chunk.Text) <= 12));
    }
}
