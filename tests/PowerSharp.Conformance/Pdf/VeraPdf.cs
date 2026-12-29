// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// Runs veraPDF over files that a test holds in memory, with <see cref="PdfValidation"/>, and keeps the results for the dashboard: with <c>POWERSHARP_HARNESS_LOGS</c> the findings of the run go into
/// <c>verapdf.sarif</c> in that folder (FR-TST-343, FR-TST-481).
/// </summary>
[TestClass]
public static class VeraPdf
{
    public const string CommandVariable = PdfValidation.CommandVariable;

    private const string LogVariable = "POWERSHARP_HARNESS_LOGS";

    private static readonly Lock s_gate = new();
    private static readonly SarifRunBuilder s_log = HarnessRules.Create(HarnessRules.VeraPdfHarness);
    private static readonly HashSet<string> s_files = new(StringComparer.Ordinal);
    private static string? s_version;

    public static bool IsAvailable => PdfValidation.IsAvailable;

    /// <summary>Validates a file that declares the conformance; one that does not fails the test, with or without veraPDF.</summary>
    /// <param name="file">The bytes of the PDF file.</param>
    /// <param name="flavour">The veraPDF flavour, for example <c>2b</c> or <c>ua1</c>.</param>
    /// <param name="name">The corpus ID or another name for the report.</param>
    /// <returns>The failed rules as text, empty when the file conforms.</returns>
    public static IReadOnlyList<string> Validate(byte[] file, string flavour, string name)
    {
        PdfProfile profile = PdfProfiles.Get(flavour);
        PdfValidation.AssertDeclares(file, profile, name);
        VeraPdfReport report = ValidateAnyFile(file, flavour, name);
        lock (s_gate)
        {
            PdfValidation.AddTo(s_log, name, profile, report);
            _ = s_files.Add(name + " " + flavour);
            s_version ??= report.Version;
        }

        return [.. report.Findings.Select(static finding => finding.ToString())];
    }

    /// <summary>Validates a file whatever it declares, which only the controls of the job need. The result is not logged.</summary>
    /// <param name="file">The bytes of the PDF file.</param>
    /// <param name="flavour">The veraPDF flavour.</param>
    /// <param name="name">A name for the report.</param>
    /// <returns>The report.</returns>
    public static VeraPdfReport ValidateAnyFile(byte[] file, string flavour, string name)
    {
        using var directory = new TestTempDirectory();
        string path = Path.Combine(directory.Path, "file.pdf");
        File.WriteAllBytes(path, file);
        return PdfValidation.ValidateAsync(path, PdfProfiles.Get(flavour), name).GetAwaiter().GetResult();
    }

    [AssemblyCleanup]
    public static void WriteLog()
    {
        if (s_files.Count == 0 || Environment.GetEnvironmentVariable(LogVariable) is not { Length: > 0 } folder)
        {
            return;
        }

        string version = typeof(Presentation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        SarifRun run = s_log.WithInvocation(new HarnessInvocation("pdf-exports", new Dictionary<string, string> { ["PowerSharp"] = version, ["veraPDF"] = s_version ?? "unknown" })
        {
            Counts = new Dictionary<string, double> { ["files"] = s_files.Count },
        }).Build();
        SarifLog.Create(run).WriteTo(Path.Combine(folder, "verapdf.sarif"));
        Accessibility.AccessibilityLog.WriteTo(folder, s_version);
    }
}
