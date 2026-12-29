// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Threading;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf;

/// <summary>
/// Interprets the pages of an import ahead of the thread that makes the slides (T31.30.02, NFR-IMP-005). Every worker has a reader of the file of its own, because the objects, fonts and caches of a
/// reader belong to one thread.
/// </summary>
/// <remarks>
/// <para>
/// The result does not depend on the workers: only a page about which there is nothing to report is taken from them. A page with a diagnostic, a replaced font or an error gives <see langword="null"/>,
/// and the thread that makes the slides interprets it again. It comes to these pages in their order, and a worker reports what it reads for the first time, so that every report is made for the page
/// for which an import with one thread makes it.
/// </para>
/// <para>
/// At most twice as many pages as there are workers are held at a time. The limits hold for each reader.
/// </para>
/// </remarks>
internal sealed class ParallelPageInterpreter : IDisposable
{
    private readonly ReadOnlyMemory<byte> _pdf;
    private readonly PdfReadOptions _options;
    private readonly IFontProvider _provider;
    private readonly IReadOnlyList<int> _selected;
    private readonly TaskCompletionSource<PageContent?>[] _pages;
    private readonly CancellationToken _cancellation;
    private readonly CancellationTokenSource _stop;
    private readonly SemaphoreSlim _window;
    private readonly Task[] _workers;
    private int _next = -1;

    private ParallelPageInterpreter(ReadOnlyMemory<byte> pdf, PdfReadOptions options, IFontProvider provider, IReadOnlyList<int> selected, int degree, CancellationToken cancellation)
    {
        _pdf = pdf;
        _options = options;
        _provider = provider;
        _selected = selected;
        _pages = new TaskCompletionSource<PageContent?>[selected.Count];
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i] = new TaskCompletionSource<PageContent?>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        _cancellation = cancellation;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        _window = new SemaphoreSlim(2 * degree);
        _workers = new Task[degree];
        for (int i = 0; i < _workers.Length; i++)
        {
            _workers[i] = Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
    }

    /// <summary>Starts to interpret the pages when the options ask for more than one thread and there is more than one page.</summary>
    /// <param name="pdf">The file, which can be opened.</param>
    /// <param name="options">The options.</param>
    /// <param name="provider">The fonts that stand for those that are not embedded.</param>
    /// <param name="selected">The indexes of the pages in the order of the slides.</param>
    /// <param name="cancellation">A token that cancels the import.</param>
    /// <returns>The interpreter, or <see langword="null"/> when the pages are to be interpreted one after the other.</returns>
    public static ParallelPageInterpreter? Start(
        ReadOnlyMemory<byte> pdf, PdfReadOptions options, IFontProvider provider, IReadOnlyList<int> selected, CancellationToken cancellation)
    {
        int degree = Math.Min(ParallelismPolicy.EffectiveDegree(options.MaxDegreeOfParallelism), selected.Count);
        return degree < 2 ? null : new ParallelPageInterpreter(pdf, options, provider, selected, degree, cancellation);
    }

    /// <summary>Waits for a page. Each page is taken once, in the order of the slides.</summary>
    /// <param name="index">The position in the selection.</param>
    /// <returns>What the page paints, or <see langword="null"/> when the caller has to interpret it.</returns>
    /// <exception cref="OperationCanceledException">The import is cancelled.</exception>
    public PageContent? Take(int index)
    {
        Task<PageContent?> page = _pages[index].Task;
        page.Wait(_cancellation);
        _pages[index] = null!;
        _ = _window.Release();
        return page.Result;
    }

    /// <summary>Stops the workers and waits for them.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        Task.WaitAll(_workers, CancellationToken.None);
        _stop.Dispose();
        _window.Dispose();
    }

    private void Work()
    {
        Reader? reader = null;
        bool isBroken = false;
        try
        {
            while (true)
            {
                _window.Wait(_stop.Token);
                int index = Interlocked.Increment(ref _next);
                if (index >= _pages.Length)
                {
                    // The others wait for the end too.
                    _ = _window.Release();
                    return;
                }

                TaskCompletionSource<PageContent?> page = _pages[index];
                PageContent? content = null;
                try
                {
                    content = isBroken ? null : (reader ??= new Reader(_pdf, _options, _provider, _stop.Token)).Read(_selected[index]);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    // The thread that makes the slides meets the same error, at the page to which it belongs. A reader that failed is not used again.
                    isBroken = true;
                }

                page.SetResult(content);
            }
        }
        catch (OperationCanceledException)
        {
            // Nobody waits for the pages that are left.
        }
        finally
        {
            reader?.Dispose();
        }
    }

    /// <summary>A reader of the file for one thread.</summary>
    private sealed class Reader : IDisposable
    {
        private readonly DiagnosticsReporter _reporter = new(DiagnosticsSinks.Null);
        private readonly PdfReadOptions _options;
        private readonly LimitGuard _guard;
        private readonly PdfDocument _document;
        private readonly PdfFontFactory _fonts;
        private ContentInterpreter _interpreter;

        public Reader(ReadOnlyMemory<byte> pdf, PdfReadOptions options, IFontProvider provider, CancellationToken cancellation)
        {
            _options = options;
            _guard = new LimitGuard(_reporter, cancellation) { Aggregator = new ImportDiagnosticAggregator(_reporter, "document") };
            _document = new PdfDocument(DocumentOpener.Open(pdf, options.Password, _reporter, _guard, options.Limits));
            _fonts = new PdfFontFactory(_document.Store, _document.Streams, provider);
            _interpreter = new ContentInterpreter(_document, _fonts);
        }

        public PageContent? Read(int page)
        {
            IReadOnlyList<PdfPage> pages = _document.Pages.Pages;
            var aggregator = new ImportDiagnosticAggregator(_reporter, "page");
            _guard.Aggregator = aggregator;
            int replaced = _fonts.Substitutions.Count;
            PageContent content = _interpreter.Interpret(pages[page], _options.Annotations, _options.NotesToComments);
            bool isComplete = aggregator.Counts.Count == 0 && _fonts.Substitutions.Count == replaced && !_interpreter.Shadings.CanReport;
            if (_interpreter.Shadings.WasUsed)
            {
                // The colors of a shading are evaluated on the thread that makes the slides, with functions that keep their results. They go with the page.
                _interpreter = new ContentInterpreter(_document, _fonts);
            }

            return isComplete ? content : null;
        }

        public void Dispose()
        {
            _document.Dispose();
        }
    }
}
