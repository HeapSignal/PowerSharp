// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// The PDF gate of writer tests (T36.14.02, FR-TST-342, FR-TST-343, TR-TST-012): veraPDF checks a file against the profile of the conformance that it declares.
/// <c>POWERSHARP_VERAPDF</c> names the command line program; the nightly workflow points it to the container of <c>eng/containers/verapdf</c>, and a developer can name an installed one. Without
/// it a test is inconclusive. <c>POWERSHARP_VERAPDF_REPORTS</c> names a folder that keeps the reports of the files that fail.
/// </summary>
/// <example>
/// <code>
/// PdfValidation.AssertConforms(path, PdfProfiles.Get("2b"));
/// </code>
/// </example>
public static class PdfValidation
{
    /// <summary>The environment variable that names the program.</summary>
    public const string CommandVariable = "POWERSHARP_VERAPDF";

    /// <summary>The environment variable that names the folder of the reports.</summary>
    public const string ReportsVariable = "POWERSHARP_VERAPDF_REPORTS";

    private const int ShownFindings = 20;

    /// <summary>Gets a value indicating whether veraPDF can be called.</summary>
    public static bool IsAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CommandVariable));

    /// <summary>Validates a file and gives the report. This does not look at what the file declares.</summary>
    /// <param name="path">The PDF file.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="name">A name for the kept report, or <see langword="null"/> for that of the file.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>The report.</returns>
    /// <exception cref="AssertInconclusiveException">veraPDF is not there.</exception>
    /// <exception cref="AssertFailedException">veraPDF did not write a report.</exception>
    public static Task<VeraPdfReport> ValidateAsync(string path, PdfProfile profile, string? name = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(profile);
        return IsAvailable
            ? ValidateAsync(new ViewerProgram(Environment.GetEnvironmentVariable(CommandVariable)!), path, profile, name, Environment.GetEnvironmentVariable(ReportsVariable), ct)
            : throw new AssertInconclusiveException("Set " + CommandVariable + " to the veraPDF command to validate (the nightly workflow does).");
    }

    /// <summary>Validates a file with a named program; see <see cref="ValidateAsync(string, PdfProfile, string?, CancellationToken)"/>.</summary>
    /// <param name="program">The program.</param>
    /// <param name="path">The PDF file.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="name">A name for the kept report, or <see langword="null"/> for that of the file.</param>
    /// <param name="reports">The folder that keeps the reports of files that fail, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>The report.</returns>
    internal static async Task<VeraPdfReport> ValidateAsync(ViewerProgram program, string path, PdfProfile profile, string? name, string? reports, CancellationToken ct)
    {
        // veraPDF ends with 1 when the file does not conform, so the exit code is no error by itself; the report decides.
        string text = await program.RunAsync(["--format", "xml", "--flavour", profile.Flavour, Path.GetFullPath(path)], ct, static code => code is 0 or 1);
        VeraPdfReport report;
        try
        {
            report = VeraPdfReport.Parse(text);
        }
        catch (FormatException exception)
        {
            throw new AssertFailedException((name ?? Path.GetFileName(path)) + ": " + exception.Message, exception);
        }

        if (!report.IsCompliant && !string.IsNullOrEmpty(reports))
        {
            _ = Directory.CreateDirectory(reports);
            string safe = string.Concat((name ?? Path.GetFileNameWithoutExtension(path)).Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_'));
            await File.WriteAllTextAsync(Path.Combine(reports, safe + "-" + profile.Flavour + ".xml"), text, ct);
        }

        return report;
    }

    /// <summary>Fails the test when a file does not declare a conformance or does not have it.</summary>
    /// <param name="path">The PDF file.</param>
    /// <param name="profile">The conformance that the test expects.</param>
    /// <param name="name">What was written, for the message and the kept report, or <see langword="null"/> for the name of the file.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>The report, for a log of the run.</returns>
    /// <exception cref="AssertInconclusiveException">The file declares the conformance, and veraPDF is not there to check it.</exception>
    /// <exception cref="AssertFailedException">The file does not declare the conformance, or veraPDF found a failed rule.</exception>
    public static async Task<VeraPdfReport> AssertConformsAsync(string path, PdfProfile profile, string? name = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(profile);
        name ??= Path.GetFileName(path);
        AssertDeclares(await File.ReadAllBytesAsync(path, ct), profile, name);
        VeraPdfReport report = await ValidateAsync(path, profile, name, ct);
        AssertConforms(report, profile, name);
        return report;
    }

    /// <summary>Fails the test when a file does not declare a conformance or does not have it; see <see cref="AssertConformsAsync"/>.</summary>
    /// <param name="path">The PDF file.</param>
    /// <param name="profile">The conformance that the test expects.</param>
    public static void AssertConforms(string path, PdfProfile profile)
    {
        _ = AssertConformsAsync(path, profile).GetAwaiter().GetResult();
    }

    /// <summary>Fails the test when a report has a failed rule.</summary>
    /// <param name="report">The report.</param>
    /// <param name="profile">The profile that was checked.</param>
    /// <param name="name">What was checked, for the message.</param>
    public static void AssertConforms(VeraPdfReport report, PdfProfile profile, string name)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(profile);
        if (report.IsCompliant)
        {
            return;
        }

        StringBuilder text = new StringBuilder().Append(name).Append(" is not ").Append(profile.Name).Append(": ").Append(report.Findings.Count).Append(" failed rules (veraPDF ").Append(report.Version ?? "?").Append(')');
        foreach (VeraPdfFinding finding in report.Findings.Take(ShownFindings))
        {
            text.Append('\n').Append(finding);
        }

        if (report.Findings.Count > ShownFindings)
        {
            text.Append("\n... and ").Append(report.Findings.Count - ShownFindings).Append(" more");
        }

        throw new AssertFailedException(text.ToString());
    }

    /// <summary>Fails the test when a file does not declare a conformance: a profile that the file does not claim says nothing about it (FR-TST-342).</summary>
    /// <param name="file">The bytes of the PDF file.</param>
    /// <param name="profile">The conformance that the test expects.</param>
    /// <param name="name">What was written, for the message.</param>
    public static void AssertDeclares(ReadOnlySpan<byte> file, PdfProfile profile, string name)
    {
        ArgumentNullException.ThrowIfNull(profile);
        IReadOnlyList<PdfProfile>? declared;
        try
        {
            declared = PdfProfiles.FromMetadata(file);
        }
        catch (FormatException exception)
        {
            throw new AssertFailedException(name + ": " + exception.Message, exception);
        }

        if (declared is null && file.IndexOf("/Encrypt"u8) >= 0)
        {
            // The metadata of an encrypted file is encrypted with it. veraPDF reads it, and the first rules of every profile are those of the declaration.
            return;
        }

        if (declared is null || !declared.Contains(profile))
        {
            throw new AssertFailedException(
                name + " is to be checked as " + profile.Name + " and declares " + (declared is null or { Count: 0 } ? "no conformance" : string.Join(" and ", declared)) + ".");
        }
    }

    /// <summary>Gives the findings of a report to the log of the veraPDF harness, which the dashboard of the night reads (FR-TST-481).</summary>
    /// <param name="log">The log.</param>
    /// <param name="corpusId">The corpus ID of the file, or a name for a file that was made in a test.</param>
    /// <param name="profile">The profile that was checked.</param>
    /// <param name="report">The report.</param>
    public static void AddTo(SarifRunBuilder log, string corpusId, PdfProfile profile, VeraPdfReport report)
    {
        ArgumentNullException.ThrowIfNull(log);
        ArgumentException.ThrowIfNullOrWhiteSpace(corpusId);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(report);
        string[] place = corpusId.Split('/', 2);
        foreach (VeraPdfFinding finding in report.Findings)
        {
            _ = log.AddFinding(new HarnessFinding(
                "PSH-VP-001",
                finding.ToString(),
                place[0],
                place.Length > 1 ? place[1] : null,
                Metrics: new Dictionary<string, double> { ["failedChecks"] = finding.FailedChecks },
                Details: new Dictionary<string, string> { ["profile"] = profile.Name, ["veraPdfRule"] = finding.RuleId, ["veraPdfVersion"] = report.Version ?? "unknown" }));
        }
    }
}
