// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Shared;

// The pieces that the PDF, SVG and XPS exporters share; this file is compiled into each of their assemblies.
internal static class ExportSupport
{
    // The sink of one export: it collects what ExportSummary reports and forwards to the sinks of the caller.
    public static IDiagnosticsSink Sink(CollectingDiagnosticsSink collector, IDiagnosticsSink? runtime, IDiagnosticsSink? rendering)
    {
        List<IDiagnosticsSink> sinks = [collector];
        if (runtime is not null)
        {
            sinks.Add(runtime);
        }

        if (rendering is not null && !ReferenceEquals(rendering, runtime))
        {
            sinks.Add(rendering);
        }

        return sinks.Count == 1 ? collector : DiagnosticsSinks.Composite([.. sinks]);
    }

    // Says once that audio and video are not in the file, only their poster pictures (PS2809, PS2914). The slides are zero-based positions.
    public static void ReportMedia(Presentation presentation, IEnumerable<int> slides, DiagnosticDescriptor descriptor, DiagnosticsReporter reporter)
    {
        if (reporter.IsEnabled(descriptor) && slides.Any(index => presentation.Slides[index].Shapes.Descendants().Any(static shape => shape is MediaShape)))
        {
            reporter.Report(descriptor, default, [], descriptor.Code.ToString());
        }
    }

    // The zero-based positions of the slides that a selection exports.
    public static IEnumerable<int> Slides(Presentation presentation, ExportPageSelection selection, bool includeHidden)
    {
        return (includeHidden ? selection with { IncludeHidden = true } : selection).Resolve(presentation).Select(static position => position - 1);
    }
}

// Counts what is written to a stream that need not be seekable; it does not own the stream.
internal sealed class CountingStream(Stream inner) : Stream
{
    public long Written { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Written;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
        inner.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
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
        inner.Write(buffer, offset, count);
        Written += count;
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        Written += buffer.Length;
    }
}
