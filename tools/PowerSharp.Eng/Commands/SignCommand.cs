// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng sign</c>: signs the packages or programs of a release and verifies the signatures, or says why it signs nothing
/// (T02.08.03, FR-PLT-073). It prints <c>state=signed</c> or <c>state=unsigned</c>, a line for <c>GITHUB_OUTPUT</c>.
/// </summary>
internal sealed class SignCommand : ReleaseCommand
{
    private readonly ToolRunner _run;
    private readonly Func<string, string?> _environment;

    public SignCommand(ToolRunner? run = null, Func<string, string?>? environment = null)
    {
        _run = run ?? ProcessTool.Run;
        _environment = environment ?? Environment.GetEnvironmentVariable;
    }

    public override string Name => "sign";

    public override string Summary => "sign the packages or programs of a release";

    protected override string Usage =>
        "usage: powersharp-eng sign <packages|windows|macos> <folder> [--decisions <docs/decisions.md>] [--dry-run | --verify]\n"
        + "  packages, windows: SIGNING_CERTIFICATE (a PKCS#12 file in Base64) and SIGNING_CERTIFICATE_PASSWORD\n"
        + "  macos: APPLE_SIGNING_IDENTITY, a name in the keychain that eng/release/import-apple-certificate.sh filled\n"
        + "  Without them, or while D-005 is pending, it signs nothing. --dry-run prints the commands and runs none.\n"
        + "  --verify signs nothing and verifies files that were signed before, such as those inside of a package.";

    protected override IReadOnlyCollection<string> Options => ["--decisions"];

    protected override IReadOnlyCollection<string> Switches => ["--dry-run", "--verify"];

    protected override int Words => 2;

    protected override int Run(CommandOptions options, TextWriter output)
    {
        SigningKind kind = options.Words[0] switch
        {
            "packages" => SigningKind.Packages,
            "windows" => SigningKind.Windows,
            "macos" => SigningKind.MacOs,
            var other => throw new InvalidOperationException($"'{other}' is not packages, windows or macos"),
        };
        if (options.Has("--verify"))
        {
            return Verify(kind, options.Words[1], output);
        }

        var decisions = DecisionRegistry.Load(options.Value("--decisions") ?? Path.Combine("docs", "decisions.md"));
        bool decided = decisions.Contains("D-005") && !decisions.IsPending("D-005");
        bool dryRun = options.Has("--dry-run");
        string[] files = [.. Directory.EnumerateFiles(options.Words[1], "*", SearchOption.AllDirectories)];
        string work = Directory.CreateTempSubdirectory("powersharp-sign-").FullName;
        try
        {
            var plan = SigningPlan.Create(kind, files, decided, decided ? Certificate(kind, dryRun) : null, work);
            if (!plan.Signs)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"::notice::Skipped signing ({options.Words[0]}, {plan.Files.Count} files): {plan.Reason}. The files stay unsigned."));
                output.WriteLine("state=unsigned");
                return ExitOk;
            }

            foreach (SigningCommand command in plan.Commands)
            {
                output.WriteLine(command.ToString());
                if (dryRun)
                {
                    continue;
                }

                ToolResult result = Run(command);
                output.Write(result.Output);
                // notarytool ends with 0 when the service refuses the files.
                if (result.ExitCode != 0 || (command.Program == "xcrun" && !result.Output.Contains("status: Accepted", StringComparison.Ordinal)))
                {
                    output.WriteLine($"::error::{command.Program} failed: {result.Error.Trim()}");
                    return ExitFindings;
                }
            }

            output.WriteLine(dryRun ? "state=unsigned" : "state=signed");
            return ExitOk;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private int Verify(SigningKind kind, string folder, TextWriter output)
    {
        if (SigningPlan.Verification(kind, Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) is not { } command)
        {
            output.WriteLine($"::error::There is nothing to verify in {folder}.");
            return ExitFindings;
        }

        output.WriteLine(command.ToString());
        ToolResult result = Run(command);
        output.Write(result.Output);
        if (result.ExitCode != 0)
        {
            output.WriteLine($"::error::{command.Program} refuses a signature: {result.Error.Trim()}");
        }

        return result.ExitCode == 0 ? ExitOk : ExitFindings;
    }

    private ToolResult Run(SigningCommand command)
    {
        return _run(command.Program == "signtool" ? SignTool() : command.Program, command.Arguments);
    }

    /// <summary>The certificate of the environment; that of a PKCS#12 file goes into the store of the user, where the tools look for it.</summary>
    private SigningCertificate? Certificate(SigningKind kind, bool dryRun)
    {
        if (kind == SigningKind.MacOs)
        {
            return _environment("APPLE_SIGNING_IDENTITY") is { Length: > 0 } identity ? new SigningCertificate(string.Empty, string.Empty, identity) : null;
        }

        if (_environment("SIGNING_CERTIFICATE") is not { Length: > 0 } encoded)
        {
            return null;
        }

        using X509Certificate2 certificate = Load(Convert.FromBase64String(encoded), _environment("SIGNING_CERTIFICATE_PASSWORD"), dryRun);
        if (!dryRun)
        {
            using X509Store store = new(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            store.Add(certificate);
        }

        return new SigningCertificate(certificate.Thumbprint, certificate.GetCertHashString(HashAlgorithmName.SHA256), string.Empty);
    }

    private static X509Certificate2 Load(byte[] file, string? password, bool dryRun)
    {
        try
        {
            return X509CertificateLoader.LoadPkcs12(file, password, dryRun ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException($"SIGNING_CERTIFICATE is no PKCS#12 file that SIGNING_CERTIFICATE_PASSWORD opens: {exception.Message}", exception);
        }
    }

    // The runners have the Windows SDK, but not on PATH.
    private static string SignTool()
    {
        string kits = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "bin");
        string? newest = Directory.Exists(kits)
            ? Directory.EnumerateDirectories(kits, "10.*").Select(static folder => Path.Combine(folder, "x64", "signtool.exe")).Where(File.Exists).Order(StringComparer.Ordinal).LastOrDefault()
            : null;
        return newest ?? "signtool";
    }
}
