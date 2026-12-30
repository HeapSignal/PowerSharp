// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Loading;

/// <summary>A load of PPT and ODP leaves the pictures in the file and reads them on demand (NFR-PPT-002, NFR-ODP-002), under the rules of <see cref="SourceAccess"/> (spec 05 section 3.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-PPT-002")]
[Requirement("NFR-ODP-002")]
public sealed class SourcePicturesTests
{
    private const int Large = 3_000_000;

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    [Requirement("FR-ARC-040")]
    public void Pictures_StayInTheFile_AndKeepTheirBytes(DocumentFormat format)
    {
        byte[][] images = [Jpeg(1, 5000), Jpeg(2, 70_000), Bitmap(3, 40, 30)];
        byte[] file = Save(format, images);
        using var presentation = Presentation.Load(file);

        PresentationImage[] loaded = [.. presentation.Images];

        Assert.HasCount(images.Length, loaded);
        foreach (byte[] image in images)
        {
            Assert.IsTrue(loaded.Any(candidate => candidate.ReadAllBytes().Span.SequenceEqual(image)));
        }

        foreach (byte[] jpeg in images[..2])
        {
            Assert.IsTrue(presentation.Blobs.TryGetBackingKind(BlobId.Compute(jpeg), out BlobBackingKind kind));
            Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        }

        using var again = Presentation.Load(Save(presentation, format));
        Assert.HasCount(images.Length, again.Images);
    }

    /// <summary>What a load allocates does not depend on the size of the pictures.</summary>
    [TestMethod]
    [DoNotParallelize]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void Load_AllocatesNothingForTheSizeOfThePictures(DocumentFormat format)
    {
        byte[] small = Save(format, [Jpeg(1, 5000), Jpeg(2, 5000)]);
        byte[] large = Save(format, [Jpeg(1, Large), Jpeg(2, Large)]);
        _ = Allocated(small);
        _ = Allocated(large);

        long more = Allocated(large) - Allocated(small);

        // The directory of a compound file has four bytes for each sector of 512.
        Assert.IsLessThan(Large / 10, more);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt, SourceAccess.CopyToTemp)]
    [DataRow(DocumentFormat.Ppt, SourceAccess.LoadIntoMemory)]
    [DataRow(DocumentFormat.Odp, SourceAccess.CopyToTemp)]
    [DataRow(DocumentFormat.Odp, SourceAccess.LoadIntoMemory)]
    [Requirement("FR-ARC-041")]
    public void Copy_ReleasesTheStream(DocumentFormat format, SourceAccess access)
    {
        byte[] image = Jpeg(1, 50_000);
        var stream = new MemoryStream(Save(format, [image]));
        using var presentation = Presentation.Load(stream, new LoadOptions { SourceAccess = access });
        stream.Dispose();

        CollectionAssert.AreEqual(image, presentation.Images.Single().ReadAllBytes().ToArray());
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    [Requirement("FR-DIA-292")]
    public void Dispose_LeavesTheStreamOfTheCallerOpen_AndEndsTheReads(DocumentFormat format)
    {
        using var stream = new MemoryStream(Save(format, [Jpeg(1, 50_000)]));
        var presentation = Presentation.Load(stream);
        PresentationImage image = presentation.Images.Single();

        presentation.Dispose();

        Assert.IsTrue(stream.CanRead);
        _ = Assert.Throws<ObjectDisposedException>(() => image.ReadAllBytes());
    }

    /// <summary>As for PPTX. A deck without pictures needs its stream no longer.</summary>
    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void Save_ToTheStreamThatThePicturesAreReadFrom_IsRefused(DocumentFormat format)
    {
        using var stream = new MemoryStream();
        stream.Write(Save(format, [Jpeg(1, 50_000)]));
        stream.Position = 0;
        using (var presentation = Presentation.Load(stream))
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(stream, format));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Save(stream, DocumentFormat.Pptx));
        }

        using var plain = new MemoryStream();
        plain.Write(Save(format, []));
        plain.Position = 0;
        using var without = Presentation.Load(plain);
        plain.SetLength(0);
        without.Save(plain, format);
        Assert.IsGreaterThan(0, plain.Length);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt, "deck.ppt")]
    [DataRow(DocumentFormat.Odp, "deck.odp")]
    public void Save_ToTheFileThatThePicturesAreReadFrom_KeepsThem(DocumentFormat format, string name)
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath(name);
        byte[] image = Jpeg(1, 50_000);
        File.WriteAllBytes(path, Save(format, [image]));
        using (var presentation = Presentation.Load(path))
        {
            presentation.Save(path);
            CollectionAssert.AreEqual(image, presentation.Images.Single().ReadAllBytes().ToArray());
        }

        using var again = Presentation.Load(path);
        CollectionAssert.AreEqual(image, again.Images.Single().ReadAllBytes().ToArray());
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    [Requirement("FR-ARC-040")]
    public void Pictures_AreReadOnSeveralThreads(DocumentFormat format)
    {
        byte[][] images = [.. Enumerable.Range(1, 12).Select(static seed => Jpeg(seed, 60_000))];
        using var presentation = Presentation.Load(Save(format, images));
        PresentationImage[] loaded = [.. presentation.Images];

        _ = Parallel.For(0, 48, i => Assert.IsTrue(images.Any(image => loaded[i % loaded.Length].ReadAllBytes().Span.SequenceEqual(image))));
    }

    private static long Allocated(byte[] file)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        Presentation.Load(file).Dispose();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static byte[] Save(DocumentFormat format, byte[][] images)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
        for (int i = 0; i < images.Length; i++)
        {
            _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(images[i]).Reference, PictureDeck.Box(i * 500_000L, 0, 400_000, 400_000));
        }

        return Save(presentation, format);
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    // A small JPEG and bytes behind its end, which a reader ignores.
    private static byte[] Jpeg(int seed, int length)
    {
        byte[] tail = new byte[length];
        new Random(seed).NextBytes(tail);
        return [.. PictureDeck.Jpeg(8, 6, 1), .. tail];
    }

    // PPT keeps a bitmap without the header of the file, which is made anew.
    private static byte[] Bitmap(int seed, int width, int height)
    {
        int stride = ((width * 3) + 3) & ~3;
        byte[] pixels = new byte[stride * height];
        new Random(seed).NextBytes(pixels);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("BM"u8);
        writer.Write(54 + pixels.Length);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        writer.Write(0);
        writer.Write(pixels.Length);
        writer.Write(0L);
        writer.Write(0L);
        writer.Write(pixels);
        writer.Flush();
        return output.ToArray();
    }
}
