// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Eng.Release;

/// <summary>What a signing run signs. Each kind needs a computer of its own: <c>signtool</c> runs on Windows and <c>codesign</c> on macOS.</summary>
internal enum SigningKind
{
    /// <summary>The <c>.nupkg</c> files, with an author signature.</summary>
    Packages,

    /// <summary>Windows programs and libraries, with Authenticode.</summary>
    Windows,

    /// <summary>macOS programs and dynamic libraries, with <c>codesign</c> and notarization.</summary>
    MacOs,
}

/// <summary>The certificate of a run as the tools name it: they take it from the store or the keychain, so that no password is on a command line.</summary>
/// <param name="Sha1">The SHA-1 thumbprint, which <c>signtool</c> asks for; empty on macOS.</param>
/// <param name="Sha256">The SHA-256 fingerprint, which <c>dotnet nuget sign</c> asks for; empty on macOS.</param>
/// <param name="Identity">The name of the identity in the keychain; empty elsewhere.</param>
internal sealed record SigningCertificate(string Sha1, string Sha256, string Identity);

/// <summary>One command of a plan.</summary>
internal sealed record SigningCommand(string Program, IReadOnlyList<string> Arguments)
{
    public override string ToString()
    {
        return Program + " " + string.Join(' ', Arguments);
    }
}

/// <summary>
/// The commands that sign the files of a release and verify the signatures (T02.08.03, T26.16.05, FR-PLT-073, FR-NAT-216). Without decision
/// D-005 or without a certificate there are none, and <see cref="Reason"/> says why. Files that no platform verifies (Linux, Android and
/// static libraries) are in no plan.
/// </summary>
internal sealed record SigningPlan(IReadOnlyList<string> Files, IReadOnlyList<SigningCommand> Commands, string? Reason)
{
    /// <summary>The RFC 3161 service that countersigns, so that a signature outlives its certificate.</summary>
    public const string Timestamper = "http://timestamp.digicert.com";

    /// <summary>The profile that eng/release/import-apple-certificate.sh stores in the keychain for <c>notarytool</c>.</summary>
    public const string NotaryProfile = "powersharp-notary";

    /// <summary>Whether the files are signed when the commands have run.</summary>
    public bool Signs => Commands.Count > 0;

    /// <param name="kind">What to sign.</param>
    /// <param name="files">The files of the release; those that the kind does not sign are left out.</param>
    /// <param name="decided">Whether decision D-005 has a certificate.</param>
    /// <param name="certificate">The certificate, or <see langword="null"/> without one.</param>
    /// <param name="work">A folder for the archive that goes to the notary service.</param>
    public static SigningPlan Create(SigningKind kind, IEnumerable<string> files, bool decided, SigningCertificate? certificate, string work)
    {
        string[] selected = [.. files.Where(file => IsSigned(kind, file)).Order(StringComparer.Ordinal)];
        string? reason = !decided ? "decision D-005 (code-signing certificate) is pending"
            : certificate is null ? "there is no certificate"
            : selected.Length == 0 ? "there is nothing to sign"
            : null;
        return new SigningPlan(selected, reason is null ? CommandsFor(kind, selected, certificate!, work) : [], reason);
    }

    /// <summary>The command that verifies files that were signed before, for example those that a package carries; <see langword="null"/> when there are none.</summary>
    public static SigningCommand? Verification(SigningKind kind, IEnumerable<string> files)
    {
        string[] selected = [.. files.Where(file => IsSigned(kind, file)).Order(StringComparer.Ordinal)];
        return selected.Length == 0 ? null : VerificationOf(kind, selected);
    }

    /// <summary>Whether <paramref name="kind"/> signs the file: a package by its name, a program or library by its first bytes.</summary>
    public static bool IsSigned(SigningKind kind, string file)
    {
        if (kind == SigningKind.Packages)
        {
            return file.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase);
        }

        Span<byte> start = stackalloc byte[4];
        using FileStream stream = File.OpenRead(file);
        if (stream.ReadAtLeast(start, 4, throwOnEndOfStream: false) < 4)
        {
            return false;
        }

        return kind == SigningKind.Windows
            ? start[0] == (byte)'M' && start[1] == (byte)'Z'
            : BinaryPrimitives.ReadUInt32LittleEndian(start) == 0xFEEDFACF && !file.EndsWith(".o", StringComparison.Ordinal);
    }

    private static SigningCommand VerificationOf(SigningKind kind, string[] files)
    {
        return kind switch
        {
            SigningKind.Packages => new("dotnet", ["nuget", "verify", "--all", .. files]),
            SigningKind.Windows => new("signtool", ["verify", "/pa", "/all", "/tw", .. files]),
            _ => new("codesign", ["--verify", "--strict", .. files]),
        };
    }

    private static SigningCommand[] CommandsFor(SigningKind kind, string[] files, SigningCertificate certificate, string work)
    {
        switch (kind)
        {
            case SigningKind.Packages:
                return
                [
                    new("dotnet", ["nuget", "sign", .. files, "--certificate-fingerprint", certificate.Sha256, "--timestamper", Timestamper, "--overwrite"]),
                    VerificationOf(kind, files),
                ];

            case SigningKind.Windows:
                return
                [
                    new("signtool", ["sign", "/sha1", certificate.Sha1, "/fd", "SHA256", "/tr", Timestamper, "/td", "SHA256", .. files]),
                    VerificationOf(kind, files),
                ];

            default:
                string upload = Path.Combine(work, "notarize.zip");
                return
                [
                    new("codesign", ["--force", "--options", "runtime", "--timestamp", "--sign", certificate.Identity, .. files]),
                    VerificationOf(kind, files),
                    new("zip", ["-q", "-r", upload, .. files]),
                    new("xcrun", ["notarytool", "submit", upload, "--keychain-profile", NotaryProfile, "--wait"]),
                ];
        }
    }
}
