// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>What every raster entry point shares: the session that builds the pages and the engine that draws them (FR-SCN-491, FR-RAS-353).</summary>
internal sealed class RasterDispatch : IDisposable
{
    private readonly RasterOptions _raster;
    // A page rarely has more pictures, and four is also what the native core uses unless its options say otherwise.
    private const int MaxPictureThreads = 4;

    private RasterBackendOptions _backend;
    private readonly IRasterEngine _engine;

    internal RasterDispatch(Presentation presentation, RasterOptions raster, RenderOptions scene, IFontProvider? fonts = null, CacheSwitch caches = CacheSwitch.Enabled)
    {
        // An image has no place for a table that is only read out.
        scene = scene.WithoutChartDataTables() with { ChartImage = raster };
        if (RasterSimulation.RequiresGrayscaleScene(raster))
        {
            scene = scene with { ColorMode = OutputColorMode.Grayscale };
        }

        // The store has the pictures; the pages that they are drawn from are not kept too.
        scene = scene with { Cache = null };
        RasterBackendOptions given = raster.BackendOptions ?? RasterBackendOptions.Default;
        Usage = given.Usage ?? new RasterBackendUsage();
        IDiagnosticsSink? sink = given.Diagnostics ?? scene.Diagnostics;
        if (given.Backends?.Native is not null || raster.Backend == RasterBackendKind.Native)
        {
            sink = Usage.Listen(sink);
        }

        var diagnostics = new DiagnosticsReporter(sink ?? DiagnosticsSinks.Null);
        RasterEncoder.RequireSupported(raster.Format, diagnostics);
        Session = SessionIslands.CreateSession(presentation, scene, fonts, caches, given.Limits);
        try
        {
            _backend = given with
            {
                ImageMaterializer = given.ImageMaterializer ?? Session.ImageMaterializer,
                Diagnostics = sink,
                Usage = Usage,
                PictureThreads = PictureThreads(pagesAtOnce: 1),
            };
            _raster = raster with { BackendOptions = _backend };
            _engine = RasterBackendSelector.Select(_raster, diagnostics);
            if (_engine.Kind != RasterBackendKind.Native && _raster.Backend != RasterBackendKind.Managed && _backend.Backends?.Native is IRasterBackendLoadReport load)
            {
                // An automatic choice reports nothing; the results of tools say it (FR-NAT-261).
                foreach (Diagnostic diagnostic in load.LoadDiagnostics)
                {
                    Usage.Keep(diagnostic);
                }
            }
        }
        catch
        {
            Session.Dispose();
            throw;
        }
    }

    internal RenderSession Session { get; }

    /// <summary>Gets what drew the pages of this dispatch, and what the native backend reported.</summary>
    internal RasterBackendUsage Usage { get; }

    /// <summary>Gets the options of the pixels, with what the session added to them.</summary>
    internal RasterOptions Raster => _raster;

    internal RasterBackendOptions BackendOptions => _backend;

    internal RasterBackendKind EngineKind => _engine.Kind;

    public void Dispose()
    {
        _engine.Dispose();
        Session.Dispose();
    }

    /// <summary>
    /// Divides the threads of <see cref="RenderOptions.MaxDegreeOfParallelism"/> between the pages that are made at the same time, so that decoding the pictures of a page
    /// at once does not add to them. Call it before the first page is drawn.
    /// </summary>
    /// <param name="pageCount">The number of pages.</param>
    internal void ShareThreads(int pageCount)
    {
        int pages = PageScheduler.EffectiveDegree(Session.Options.MaxDegreeOfParallelism, pageCount);
        _backend = _backend with { PictureThreads = PictureThreads(pages) };
    }

    private int PictureThreads(int pagesAtOnce)
    {
        return Math.Clamp(ParallelismPolicy.EffectiveDegree(Session.Options.MaxDegreeOfParallelism) / pagesAtOnce, 1, MaxPictureThreads);
    }

    /// <summary>Builds and draws a page.</summary>
    internal RenderedImage Render(PageRef page, CancellationToken ct)
    {
        // The time of this span without that of the render span inside it is the time of building the scene.
        string format = FormatToken(_raster.Format);
        long timer = PowerSharpTelemetry.StartOperationTimer();
        using Activity? activity = PowerSharpTelemetry.StartExportPage(format, page.Index);
        try
        {
            RenderedImage image = Render(Session.BuildPage(page, ct), ct);
            PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.ExportPage, timer, format);
            return image;
        }
        catch (Exception exception)
        {
            PowerSharpTelemetry.RecordFailure(activity, exception);
            throw;
        }
    }

    /// <summary>Draws a page of the session.</summary>
    internal RenderedImage Render(ScenePage page, CancellationToken ct)
    {
        return Render(page.DisplayList, null, ct);
    }

    /// <summary>Renders a display list that has the size of a page.</summary>
    /// <param name="list">The display list, made from pages of <see cref="Session"/>.</param>
    /// <param name="options">The options of the output, or <see langword="null"/> for those of the dispatch.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal RenderedImage Render(DisplayList list, RasterOptions? options, CancellationToken ct)
    {
        return RasterPipeline.Render(list, options ?? _raster, _engine, _backend, Session.PresentationVersion, ct);
    }

    /// <summary>Renders a part of a page to an image of a size.</summary>
    /// <param name="page">The page, built by <see cref="Session"/>.</param>
    /// <param name="region">The part in points.</param>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal RenderedImage Render(ScenePage page, RectangleF region, int width, int height, CancellationToken ct)
    {
        RasterOptions sized = _raster with { Width = width, Height = height, PreserveAspectRatio = false, Region = region };
        return RasterPipeline.Render(page.DisplayList, sized, _engine, _backend, Session.PresentationVersion, ct);
    }

    /// <summary>Renders a display list that is no page of the presentation, one pixel for each point.</summary>
    internal RenderedImage RenderList(DisplayList list, CancellationToken ct)
    {
        return RasterPipeline.Render(list, _raster with { Scale = 1 }, _engine, _backend, Session.PresentationVersion, ct);
    }

    private static string FormatToken(RasterFormat format)
    {
        return format switch
        {
            RasterFormat.Png => "png",
            RasterFormat.Jpeg => "jpeg",
            RasterFormat.Bmp => "bmp",
            RasterFormat.Gif => "gif",
            RasterFormat.Tiff => "tiff",
            _ => "webp",
        };
    }
}
