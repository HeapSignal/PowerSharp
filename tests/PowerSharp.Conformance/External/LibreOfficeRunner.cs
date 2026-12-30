// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Conformance.External;

/// <summary>What LibreOffice did with a file (FR-TST-340).</summary>
/// <param name="IsOpened">Whether LibreOffice loaded the file.</param>
/// <param name="IsConverted">Whether it wrote the output.</param>
/// <param name="OutputPath">The output, or <see langword="null"/> without one.</param>
/// <param name="Message">What LibreOffice says about a failure, without paths, or <see langword="null"/>.</param>
public sealed record LibreOfficeConversion(bool IsOpened, bool IsConverted, string? OutputPath, string? Message);

/// <summary>
/// A headless LibreOffice that converts files (T36.13.01, FR-TST-340, FR-TST-341, FR-TST-345). <c>SOFFICE</c> names the program; the nightly job points it to the container of
/// <c>eng/containers/libreoffice</c>. Each conversion has a new profile, so that no setting, no lock and no recovery of an earlier one counts, and only one runs at a time.
/// </summary>
public sealed class LibreOfficeRunner
{
    /// <summary>The environment variable that names the program.</summary>
    public const string CommandVariable = "SOFFICE";

    private const string MacPath = "/Applications/LibreOffice.app/Contents/MacOS/soffice";

    private static readonly SemaphoreSlim s_one = new(1, 1);

    private readonly string _program;

    /// <summary>Initializes a runner.</summary>
    /// <param name="program">The program.</param>
    public LibreOfficeRunner(string program)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        _program = program;
    }

    /// <summary>Gets the time that a conversion may take before LibreOffice is ended.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Finds LibreOffice.</summary>
    /// <returns>A runner, or <see langword="null"/>.</returns>
    public static LibreOfficeRunner? Find()
    {
        string? program = (ViewerProgram.Find(CommandVariable, "soffice") ?? ViewerProgram.Find(null, Environment.GetEnvironmentVariable("PATH"), "libreoffice"))?.Path;
        program ??= File.Exists(MacPath) ? MacPath : null;
        return program is null ? null : new LibreOfficeRunner(program);
    }

    /// <summary>Finds LibreOffice, or makes the test inconclusive.</summary>
    /// <returns>A runner.</returns>
    /// <exception cref="AssertInconclusiveException">It is not there.</exception>
    public static LibreOfficeRunner Require()
    {
        return Find() ?? throw new AssertInconclusiveException("LibreOffice was not found. Set " + CommandVariable + " to soffice (the nightly workflow does).");
    }

    /// <summary>Gets the version, for example <c>26.8.4.1</c>, which every result records (FR-TST-341).</summary>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>The version.</returns>
    /// <exception cref="AssertFailedException">LibreOffice did not name it.</exception>
    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        using var profile = new TestTempDirectory();
        (int? exitCode, string text) = await RunAsync(profile.Path, ["--version"], ct);

        // "LibreOffice 26.8.4.1 5c56e20b..."
        string[] words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int name = Array.IndexOf(words, "LibreOffice");
        return exitCode == 0 && name >= 0 && name + 1 < words.Length && Version.TryParse(words[name + 1], out _)
            ? words[name + 1]
            : throw new AssertFailedException("LibreOffice did not name its version: " + Trim(text));
    }

    /// <summary>Converts a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="format">The format, <c>pdf</c>, <c>png</c> or <c>odp</c>. A picture is that of the first slide.</param>
    /// <param name="outputFolder">The folder of the output, which gets the name of the file with the new extension.</param>
    /// <param name="ct">Cancels the wait and ends LibreOffice.</param>
    /// <returns>What happened. A file that does not open, an output that is missing and a run that takes too long are results and no errors of the runner.</returns>
    /// <exception cref="AssertFailedException">LibreOffice cannot be started.</exception>
    public async Task<LibreOfficeConversion> ConvertAsync(string file, string format, string outputFolder, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFolder);
        if (format is not ("pdf" or "png" or "odp"))
        {
            throw new ArgumentException("The runner converts to pdf, png and odp.", nameof(format));
        }

        if (!File.Exists(file))
        {
            throw new FileNotFoundException("The file to convert is not there.", file);
        }

        _ = Directory.CreateDirectory(outputFolder);
        string target = Path.Combine(Path.GetFullPath(outputFolder), Path.GetFileNameWithoutExtension(file) + "." + format);
        File.Delete(target);
        using var profile = new TestTempDirectory();
        (int? exitCode, string text) = await RunAsync(profile.Path, ["--convert-to", format, "--outdir", Path.GetFullPath(outputFolder), Path.GetFullPath(file)], ct);
        if (exitCode is null)
        {
            return new LibreOfficeConversion(false, false, null, "LibreOffice did not end in time.");
        }

        // LibreOffice ends with 0 also when it could not load the file; then there is a message and no output.
        if (exitCode == 0 && File.Exists(target) && new FileInfo(target).Length > 0)
        {
            return new LibreOfficeConversion(true, true, target, null);
        }

        // It names the filter as soon as it has loaded the file: "convert deck.pptx -> deck.pdf using filter : impress_pdf_Export".
        bool isOpened = text.Contains("using filter", StringComparison.Ordinal);
        string message = Trim(text.Replace(Path.GetFullPath(file), Path.GetFileName(file), StringComparison.Ordinal).Replace(Path.GetFullPath(outputFolder), ".", StringComparison.Ordinal));
        return new LibreOfficeConversion(isOpened, false, null, message.Length > 0 ? message : FormattableString.Invariant($"LibreOffice ended with {exitCode} and said nothing."));
    }

    private static string Trim(string text)
    {
        const int Shown = 500;
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > Shown ? text[..Shown] : text;
    }

    private async Task<(int? ExitCode, string Text)> RunAsync(string profile, string[] arguments, CancellationToken ct)
    {
        var start = new ProcessStartInfo(_program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in (string[])["-env:UserInstallation=" + new Uri(profile).AbsoluteUri, "--headless", "--norestore", "--nologo", "--nodefault", "--nolockcheck", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        await s_one.WaitAsync(ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Timeout);
            using var process = new Process { StartInfo = start };
            try
            {
                _ = process.Start();
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                throw new AssertFailedException("LibreOffice cannot be started: " + exception.Message, exception);
            }

            try
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                return (process.ExitCode, await output + "\n" + await error);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                ct.ThrowIfCancellationRequested();
                return (null, string.Empty);
            }
        }
        finally
        {
            _ = s_one.Release();
        }
    }
}
