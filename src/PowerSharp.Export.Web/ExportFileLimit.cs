// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Web;

/// <summary>The limit on the bytes of one file of an export, <see cref="ResourceLimits.MaxExportBytes"/>.</summary>
internal static class ExportFileLimit
{
    /// <summary>Checks the bytes of a file.</summary>
    /// <param name="bytes">The bytes so far.</param>
    /// <param name="limits">The limits of the export or, without them, of the presentation.</param>
    /// <param name="reporter">Gets the diagnostic.</param>
    /// <exception cref="ResourceLimitExceededException">The file is larger than the limit (PS0511).</exception>
    public static void Check(long bytes, ResourceLimits limits, DiagnosticsReporter reporter)
    {
        long most = limits.MaxExportBytes;
        if (bytes > most)
        {
            reporter.ThrowLimitExceeded(LimitIds.MaxExportBytes, most, bytes);
        }
    }
}
