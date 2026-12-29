// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Samples.BrowserRendering;

/// <summary>An open deck that draws its slides as pixels.</summary>
internal sealed class DeckViewer : IDisposable
{
    private const string Family = "Noto Sans";

    private readonly Presentation _presentation;
    private readonly RenderSession _session;
    private readonly IReadOnlyList<PageRef> _pages;
    private readonly ManagedRasterBackend _backend;
    private CollectingDiagnosticsSink _found = new();

    /// <summary>Opens a deck.</summary>
    /// <param name="deck">The bytes of the PPTX file.</param>
    /// <param name="font">The font that stands in for every font that the deck names and does not have, because a browser gives a program no fonts.</param>
    public DeckViewer(byte[] deck, byte[] font)
    {
        var fonts = new FontOptions
        {
            Sources = new FontSourceSet { MemoryFonts = [font], IncludeSystemFonts = false },
            DefaultRegularFont = Family,
            DefaultEastAsianFont = Family,
            DefaultSymbolFont = Family,
        };
        var sink = new CallbackSink(diagnostic => _found.Report(diagnostic));
        _presentation = Presentation.Load(new MemoryStream(deck), new LoadOptions { Fonts = fonts });
        try
        {
            // One session and one backend for all slides: they keep the fonts, the pictures and the shapes of the letters.
            _session = RenderSession.Create(_presentation, new RenderOptions { Fonts = fonts, Diagnostics = sink });
        }
        catch
        {
            _presentation.Dispose();
            throw;
        }

        _pages = _session.GetPages(PageSelection.AllSlides);
        _backend = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = _session.ImageMaterializer, Diagnostics = sink });
    }

    /// <summary>Gets the number of slides that are shown.</summary>
    public int Count => _pages.Count;

    /// <summary>Draws a slide. The caller disposes the picture.</summary>
    /// <param name="index">The position of the slide, from 0.</param>
    /// <param name="width">The width in pixels; the height follows from the shape of the slide.</param>
    /// <param name="found">What could not be drawn as the deck says.</param>
    public RenderedImage Draw(int index, int width, out IReadOnlyList<Diagnostic> found)
    {
        _found = new CollectingDiagnosticsSink();
        ScenePage page = _session.BuildPage(_pages[index]);
        RenderedImage image = _backend.Render(page.DisplayList, new RasterOptions { Width = width });
        found = _found.Diagnostics;
        return image;
    }

    public void Dispose()
    {
        _session.Dispose();
        _presentation.Dispose();
    }

    private sealed class CallbackSink(Func<Diagnostic, DiagnosticAction> report) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return report(diagnostic);
        }
    }
}
