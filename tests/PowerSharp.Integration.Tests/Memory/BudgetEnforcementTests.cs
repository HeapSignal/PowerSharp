// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.CorpusGen;
using PowerSharp.Integration.Tests.Reliability;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Memory;

/// <summary>The budgets for payloads and for pixels hold (T35.07.04).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[DoNotParallelize] // It reads the heap of the process.
public sealed class BudgetEnforcementTests
{
    private const long Megabyte = 1024 * 1024;
    private const long Allowance = 8 * Megabyte;

    [TestMethod]
    [Requirement("NFR-NFR-107")]
    public void Blobs_BeyondTheBudget_AreInTemporaryFiles()
    {
        const long Budget = 16 * Megabyte;
        const int Blobs = 40;
        using var folder = new TestTempDirectory();
        long before = RetainedMemory.Read();
        var ids = new List<BlobId>();
        using (var store = new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = Budget, TemporaryDirectory = folder.Path }))
        {
            // 120 MB from streams, so that nothing but the store has them.
            for (int i = 0; i < Blobs; i++)
            {
                ids.Add(store.Add(new Payload(i, 3 * Megabyte)));
                Assert.IsLessThanOrEqualTo(Budget, store.MemoryBytes);
            }

            Assert.IsLessThanOrEqualTo(Budget + Allowance, RetainedMemory.Read() - before);
            Assert.IsGreaterThanOrEqualTo((Blobs * 3 * Megabyte) - Budget, store.TemporaryFileBytes);
            for (int i = 0; i < Blobs; i++)
            {
                using Stream content = store.Get(ids[i]).OpenRead();
                Assert.IsTrue(Payload.Has(content, i, 3 * Megabyte), "Blob " + i);
            }
        }

        Assert.IsEmpty(Directory.EnumerateFileSystemEntries(folder.Path));
    }

    [TestMethod]
    [Requirement("NFR-NFR-107")]
    public void Deck_FromAStreamThatCannotSeek_KeepsItsMediaWithinTheBudget()
    {
        const long Budget = 4 * Megabyte;
        using var folder = new TestTempDirectory();
        byte[] file = ReliabilityDecks.File(SizeClass.M);
        Assert.IsGreaterThan(Budget + Allowance, file.LongLength, "The deck has to be larger than what may stay in memory.");
        LoadOptions options = new() { Fonts = ReliabilityDecks.Fonts, Blobs = new BlobStoreOptions { MaxInMemoryBytes = Budget, TemporaryDirectory = folder.Path } };

        // The model of the deck is in memory in both cases. From an array the media stay where they are.
        Presentation.Load(file, options).Dispose();
        long model = Kept(() => Presentation.Load(file, options));
        long fromStream = Kept(() => Presentation.Load(TestStreams.NonSeekable(new MemoryStream(file, writable: false)), options));

        Assert.IsLessThanOrEqualTo(Budget + Allowance, fromStream - model);
    }

    [TestMethod]
    [Requirement("NFR-NFR-108")]
    public void Pixels_BeyondTheBudget_AreRefused_AndThePoolGoesOn()
    {
        using Presentation deck = ReliabilityDecks.Load(SizeClass.XS);
        using var session = RenderSession.Create(deck, ReliabilityDecks.Render());
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        // A page of 1920 x 1080 needs 8.3 MB for its pixels alone, one of 480 x 270 half a megabyte.
        var budget = new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = 6 * Megabyte }, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var backend = new ManagedRasterBackend(new RasterBackendOptions { Budget = budget });
        for (int round = 0; round < 3; round++)
        {
            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => backend.Render(page.DisplayList, new RasterOptions { Width = 1920 }));
            Assert.AreEqual("PS0511", exception.Code.ToString());

            using RenderedImage image = backend.Render(page.DisplayList, new RasterOptions { Width = 480 });
            Assert.AreEqual(480, image.Width);
        }
    }

    private static long Kept(Func<Presentation> load)
    {
        long before = RetainedMemory.Read();
        using Presentation deck = load();
        long kept = RetainedMemory.Read() - before;
        GC.KeepAlive(deck);
        return kept;
    }

    /// <summary>Bytes that are made while they are read and that no two seeds have in common.</summary>
    private sealed class Payload(int seed, long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public static bool Has(Stream content, int seed, long length)
        {
            byte[] buffer = new byte[64 * 1024];
            long position = 0;
            int read;
            while ((read = content.Read(buffer)) > 0)
            {
                for (int i = 0; i < read; i++)
                {
                    if (buffer[i] != At(seed, position + i))
                    {
                        return false;
                    }
                }

                position += read;
            }

            return position == length;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = (int)Math.Min(count, length - _position);
            for (int i = 0; i < read; i++)
            {
                buffer[offset + i] = At(seed, _position + i);
            }

            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        private static byte At(int seed, long position)
        {
            return (byte)(position < sizeof(int) ? seed >> (8 * (int)position) : position * 31);
        }
    }
}
