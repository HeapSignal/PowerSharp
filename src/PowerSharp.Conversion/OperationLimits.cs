// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;

namespace PowerSharp.Conversion;

/// <summary>
/// The limits of operations over several inputs or outputs (spec 34 section 8.2): <c>MaxMergeSources</c>, <c>MaxBatchInputs</c> and <c>MaxPerSlideOutputs</c> of chapter 05. Those of the load options of the whole
/// operation count, and without them those of the presentation, or the defaults where there is none yet. Exceeding one is PS0511.
/// </summary>
internal static class OperationLimits
{
    /// <summary>Checks the number of sources of a merge.</summary>
    /// <param name="count">The number.</param>
    /// <param name="options">The options of the merge.</param>
    /// <exception cref="ResourceLimitExceededException">There are more than the limit.</exception>
    public static void CheckMergeSources(int count, MergeOptions options)
    {
        Check(LimitIds.MaxMergeSources, (options.Load?.Limits ?? ResourceLimits.Server).MaxMergeSources, count, options.Output?.Diagnostics ?? options.Load?.Diagnostics.Sink);
    }

    /// <summary>Checks the number of inputs of a batch.</summary>
    /// <param name="count">The number.</param>
    /// <param name="limits">The limits of the batch, or <see langword="null"/> for the defaults.</param>
    /// <param name="sink">Gets the diagnostic, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException">There are more than the limit.</exception>
    public static void CheckBatchInputs(int count, ResourceLimits? limits, IDiagnosticsSink? sink)
    {
        Check(LimitIds.MaxBatchInputs, (limits ?? ResourceLimits.Server).MaxBatchInputs, count, sink);
    }

    /// <summary>Checks the number of outputs that a conversion writes, where the format writes one for each slide or page; for the other formats it does nothing.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="format">The format.</param>
    /// <param name="slides">The number of slides that are written. Slides of a handout share their pages.</param>
    /// <param name="options">The options of the conversion.</param>
    /// <param name="sink">Gets the diagnostic, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException">There are more than the limit.</exception>
    public static void CheckSlideOutputs(Presentation presentation, ExportFormat format, int slides, ConvertOptions options, IDiagnosticsSink? sink)
    {
        if (ExportFormats.GetKind(format) != ExportFormatKind.PerSlide && format != ExportFormat.Xaml)
        {
            return;
        }

        int perOutput = format is ExportFormat.Svg or ExportFormat.Emf or ExportFormat.Xaml || options.Rendering?.PageLayout is not HandoutPageLayout handout ? 1 : handout.SlidesPerPage;
        CheckOutputs(presentation, ((long)slides + perOutput - 1) / perOutput, options, sink);
    }

    /// <summary>Checks a number of outputs.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="count">The number.</param>
    /// <param name="options">The options of the conversion.</param>
    /// <param name="sink">Gets the diagnostic, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException">There are more than the limit.</exception>
    public static void CheckOutputs(Presentation presentation, long count, ConvertOptions options, IDiagnosticsSink? sink)
    {
        Check(LimitIds.MaxPerSlideOutputs, (options.Load?.Limits ?? presentation.Slides.Limits).MaxPerSlideOutputs, count, sink);
    }

    private static void Check(LimitId id, long limit, long count, IDiagnosticsSink? sink)
    {
        if (count > limit)
        {
            Throw(id, limit, count, sink);
        }
    }

    [DoesNotReturn]
    private static void Throw(LimitId id, long limit, long count, IDiagnosticsSink? sink)
    {
        new DiagnosticsReporter(sink ?? DiagnosticsSinks.Null).ThrowLimitExceeded(id, limit, count);
    }
}
