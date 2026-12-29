// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Resources;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>What the library adds to the assembly, and what its definitions hold in memory (T18.29.03).</summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SMA-005")]
public sealed class ResourceSizeTests
{
    private const long LargestResources = 3 * 1024 * 1024 / 2;
    private const long LargestMemory = 8 * 1024 * 1024;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Resources_AreUnderOneAndAHalfMegabytesCompressed()
    {
        Assembly assembly = typeof(SmartArtLibrary).Assembly;
        string[] names = [.. assembly.GetManifestResourceNames().Where(static name => name.StartsWith("PowerSharp.SmartArt.", StringComparison.Ordinal))];
        Assert.IsGreaterThan(50, names.Length);

        long plain = 0;
        long compressed = 0;
        foreach (string name in names)
        {
            Assert.EndsWith(EmbeddedResources.CompressedSuffix, name);
            using Stream resource = assembly.GetManifestResourceStream(name)!;
            using Stream content = EmbeddedResources.Open(name[..^EmbeddedResources.CompressedSuffix.Length]);
            using var output = new MemoryStream();
            content.CopyTo(output);

            plain += output.Length;
            compressed += resource.Length;
        }

        TestContext.WriteLine($"{names.Length} resources, {plain} bytes, {compressed} compressed");
        Assert.IsLessThan(LargestResources, compressed);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AllDefinitions_AreUnderEightMegabytes()
    {
        // Another library first, so that what the readers keep for themselves is there already.
        _ = ReadAll(new SmartArtLibrary());

        // What other tests left can be freed between the two readings (more than a megabyte was in one run), which makes the difference too small. Nothing of that kind makes too much memory look
        // like little five times, so only a difference that cannot be is measured again.
        int count = 0;
        long held = 0;
        for (int round = 0; round < 5 && held <= count * 100L; round++)
        {
            long before = RetainedMemory.Read();
            var library = new SmartArtLibrary();
            List<object> definitions = ReadAll(library);
            held = RetainedMemory.Read() - before;
            GC.KeepAlive(library);
            Assert.HasCount(library.ReadCount, definitions);
            count = definitions.Count;
            TestContext.WriteLine($"{count} definitions, {held} bytes");
        }

        Assert.IsInRange(count * 100L, LargestMemory, held);
    }

    private static List<object> ReadAll(SmartArtLibrary library)
    {
        var definitions = new List<object>();
        foreach (SmartArtLayout layout in Enum.GetValues<SmartArtLayout>())
        {
            Add(library.TryGetLayout(layout, out LayoutDefinition? definition) ? definition : null);
        }

        foreach (SmartArtColorStyle style in Enum.GetValues<SmartArtColorStyle>())
        {
            Add(library.TryGetColors(style, out ColorsDefinition? definition) ? definition : null);
        }

        foreach (SmartArtQuickStyle style in Enum.GetValues<SmartArtQuickStyle>())
        {
            Add(library.TryGetQuickStyle(style, out QuickStyleDefinition? definition) ? definition : null);
        }

        return definitions;

        void Add(object? definition)
        {
            if (definition is not null)
            {
                definitions.Add(definition);
            }
        }
    }
}
