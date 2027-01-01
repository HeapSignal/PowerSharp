// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Progress;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Rendering.Raster.Output.Tiff;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Raster;

/// <summary>Saves the slides of a presentation as pictures.</summary>
public static class RasterExportExtensions
{
    /// <summary>Saves every slide as an image file, in slide order (FR-RAS-327).</summary>
    /// <remarks>
    /// Hidden slides are left out unless <see cref="RenderOptions.IncludeHiddenSlides"/> is set. Up to
    /// <see cref="RenderOptions.MaxDegreeOfParallelism"/> slides are rendered at the same time and at most twice as many are ahead, while the
    /// streams are asked for and written one after the other on the calling thread.
    /// </remarks>
    /// <param name="presentation">The presentation. It must not change during the call.</param>
    /// <param name="output">Gives the stream for a page. The stream is written and flushed and stays open: it belongs to the caller.</param>
    /// <param name="options">The size, format and colours of the images, or <see langword="null"/> for PNG files at 96 dots per inch.</param>
    /// <param name="render">How the pages are built, or <see langword="null"/> for the defaults.</param>
    /// <param name="pages">The slides, or <see langword="null"/> for all of them.</param>
    /// <param name="ct">The token that stops the export between pages and between the commands of a page.</param>
    /// <example>
    /// <code>
    /// FileStream? file = null;
    /// presentation.SaveAsImages(page =>
    /// {
    ///     file?.Dispose();
    ///     return file = File.Create($"slide{page.Index + 1}.png");
    /// });
    /// file?.Dispose();
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed during the call, or <paramref name="output"/> gave no stream.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static void SaveAsImages(this Presentation presentation, Func<PageRef, Stream> output, RasterOptions? options = null, RenderOptions? render = null, PageSelection? pages = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        RasterOptions raster = options ?? new RasterOptions();
        raster.Validate();
        ct.ThrowIfCancellationRequested();
        using var export = new RasterDispatch(presentation, raster, render ?? new RenderOptions(), caches: CacheSwitch.Pages);
        IReadOnlyList<PageRef> selected = export.Session.GetPages(pages ?? PageSelection.AllSlides, ct);
        export.ShareThreads(selected.Count);

        // Pages that render at the same time are also encoded at the same time: the file of a PNG takes longer than its pixels.
        bool isAhead = PageScheduler.EffectiveDegree(export.Session.Options.MaxDegreeOfParallelism, selected.Count) > 1;
        PageScheduler.RunFiles(
            selected.Count,
            export.Session.Options.MaxDegreeOfParallelism,
            index =>
            {
                RenderedImage image = export.Render(selected[index], ct);
                try
                {
                    if (!isAhead)
                    {
                        return (Image: image, File: (EncodedPage?)null);
                    }

                    // The pixels are not needed any more once the file exists.
                    EncodedPage file = image.EncodePage(raster.Format);
                    image.Dispose();
                    return (Image: image, File: file);
                }
                catch
                {
                    image.Dispose();
                    throw;
                }
            },
            (index, page) =>
            {
                using (page.Image)
                using (page.File)
                {
                    Stream stream = output(selected[index])
                        ?? throw new InvalidOperationException(FormattableString.Invariant($"No stream was given for page {selected[index].Index}."));
                    if (page.File is { } file)
                    {
                        page.Image.Write(file, stream);
                    }
                    else
                    {
                        page.Image.Save(stream, raster.Format);
                    }

                    stream.Flush();
                }

                Report(export, selected, index);
            },
            static page =>
            {
                page.File?.Dispose();
                page.Image.Dispose();
            },
            ct);
    }

    /// <summary>Saves pages of the presentation as one TIFF file with a page for each of them (FR-RAS-325, FR-RAS-326).</summary>
    /// <remarks>
    /// Up to <see cref="RenderOptions.MaxDegreeOfParallelism"/> pages are rendered ahead and no more are held in memory. Each page keeps its
    /// own size and resolution. An exception leaves an incomplete file in the stream.
    /// </remarks>
    /// <param name="presentation">The presentation. It must not change during the call.</param>
    /// <param name="output">The stream, which is flushed and stays open. When it cannot seek, the file is built in memory.</param>
    /// <param name="options">The size, colours and compression, or <see langword="null"/> for 24-bit pages with LZW at 96 dots per inch.</param>
    /// <param name="pages">The slides, or <see langword="null"/> for all. Hidden slides need <see cref="PageSelection.IncludeHidden"/> or <see cref="RenderOptions.IncludeHiddenSlides"/>.</param>
    /// <param name="ct">The token that stops the export between pages and between the commands of a page.</param>
    /// <example>
    /// <code>presentation.SaveAsTiff(stream, new TiffExportOptions { Compression = TiffOutputCompression.CcittGroup4 });</code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid, or the stream cannot be written.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pages"/> names a slide that does not exist.</exception>
    /// <exception cref="InvalidOperationException">The selection has no page, or the presentation changed during the call.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static void SaveAsTiff(this Presentation presentation, Stream output, TiffExportOptions? options = null, PageSelection? pages = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        TiffExportOptions tiff = options ?? new TiffExportOptions();
        var raster = tiff.ToRasterOptions();
        ct.ThrowIfCancellationRequested();
        using var export = new RasterDispatch(presentation, raster, tiff.Render, caches: CacheSwitch.Pages);
        IReadOnlyList<PageRef> selected = export.Session.GetPages(pages ?? PageSelection.AllSlides, ct);
        if (selected.Count == 0)
        {
            throw new InvalidOperationException("The selection has no page, and a TIFF file needs one.");
        }

        export.ShareThreads(selected.Count);
        string?[] names = new string?[selected.Count];
        for (int i = 0; tiff.WritePageNames && i < names.Length; i++)
        {
            names[i] = TiffPageEncoder.PageName((selected[i].Source.Resolve(presentation).Node as SlideBase)?.GetTitle());
        }

        MultiPageTiffExporter.Write(
            selected.Count,
            tiff.Render.MaxDegreeOfParallelism,
            index => new TiffSourcePage(export.Render(selected[index], ct), names[index]),
            raster,
            output,
            ct,
            index => Report(export, selected, index));
    }

    private static void Report(RasterDispatch export, IReadOnlyList<PageRef> pages, int index)
    {
        export.Session.Options.Progress?.Report(new ProgressInfo(
            ProgressPhase.Exporting,
            (index + 1.0) / pages.Count,
            index + 1,
            pages.Count,
            ProgressUnit.Pages,
            SlideIndex: pages[index].IsHandout ? null : pages[index].Index));
    }
}
