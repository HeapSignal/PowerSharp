// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.EntryPoints;

/// <summary>Images of single slides (T24.20.02, FR-SCN-491).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderToImageTests
{
    [TestMethod]
    [Requirement("FR-SCN-491")]
    public void ASlide_IsDrawnByTheManagedBackend()
    {
        using TestSceneEnvironment scene = CreateDeck();

        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Width = 96, Backend = RasterBackendKind.Managed });

        Assert.AreEqual((96, 54), (image.Width, image.Height));
        Assert.AreEqual(RasterBackendKind.Managed, image.Backend);
        Assert.AreEqual(scene.Presentation.Version, image.PresentationVersion);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, image.Pixels.GetRowSpan(10).Slice(4 * 10, 4).ToArray());
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, image.Pixels.GetRowSpan(50).Slice(4 * 90, 4).ToArray());
    }

    /// <summary>The managed backend takes the place of the native one when there is none.</summary>
    [TestMethod]
    [Requirement("FR-SCN-491")]
    public void WithoutTheNativeCore_TheManagedBackendIsUsedAndReported()
    {
        using TestSceneEnvironment scene = CreateDeck();

        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage(
            new RasterOptions { Width = 96, Backend = RasterBackendKind.Native }, new RenderOptions { Diagnostics = scene.Sink });

        Assert.AreEqual(RasterBackendKind.Managed, image.Backend);
        scene.Sink.AssertCount("PS2601", 1);
    }

    /// <summary>The pages that are drawn at the same time and the pictures that are decoded at the same time share the threads of the caller.</summary>
    [TestMethod]
    public void PagesAndTheirPictures_ShareTheThreads()
    {
        using TestSceneEnvironment scene = CreateDeck();
        (Presentation presentation, _) = SlidePages.Find(scene.Presentation.Slides[0]);
        foreach (int? threads in new int?[] { 1, 2, 3, 4, 8, 64, null })
        {
            using var dispatch = new RasterDispatch(presentation, new RasterOptions(), new RenderOptions { MaxDegreeOfParallelism = threads });
            int most = ParallelismPolicy.EffectiveDegree(threads);
            Assert.AreEqual(Math.Min(most, 4), dispatch.BackendOptions.PictureThreads);
            foreach (int pages in new[] { 1, 2, 5, 100 })
            {
                dispatch.ShareThreads(pages);
                int each = dispatch.BackendOptions.PictureThreads;
                Assert.IsGreaterThanOrEqualTo(1, each);
                Assert.IsLessThanOrEqualTo(most, each * Math.Min(pages, most), $"{threads} threads and {pages} pages");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-491")]
    public void InvalidOptions_AreRefused()
    {
        using TestSceneEnvironment scene = CreateDeck();

        _ = Assert.Throws<ArgumentException>(() => scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Width = -1 }));
        _ = Assert.Throws<ArgumentException>(() => scene.Presentation.RenderPages(PageSelection.AllSlides, new RasterOptions { Width = -1 }));
    }

    internal static TestSceneEnvironment CreateDeck()
    {
        var scene = new TestSceneEnvironment(slides: 1);
        TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "red", 0, 0, 480, 270).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
        return scene;
    }
}
