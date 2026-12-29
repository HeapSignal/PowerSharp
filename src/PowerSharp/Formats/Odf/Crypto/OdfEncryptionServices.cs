// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>
/// The decryptor services of encrypted OpenDocument packages (FR-ODP-343, FR-SEC-006): the verifier of the password, which <see cref="EncryptionServices.BuiltIn"/> lists so that
/// <c>Presentation.Inspect</c> can check one. It decrypts the start of one entry, or the one entry of a package that is encrypted as a whole.
/// </summary>
internal sealed class OdfEncryptionServices : IEncryptionServices
{
    /// <inheritdoc/>
    /// <remarks><see cref="SecurityInspector"/> describes the scheme from the manifest itself.</remarks>
    public EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        return null;
    }

    /// <inheritdoc/>
    public IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (container.Scheme != EncryptedContainerScheme.Odf)
        {
            return null;
        }

        source.Position = 0;
        if (EncryptedPackageReader.TryOpen(source, scope) is { } whole)
        {
            return new Verifier(whole, whole.CreatePasswordVerifier(BlowfishCfbDecryptor.CreateFactory(scope)));
        }

        source.Position = 0;
        var package = OdfPackage.Open(source, scope);
        try
        {
            return new Verifier(package, OdfEntryDecryptor.CreatePasswordVerifier(package.GetManifest(), Open, scope, BlowfishCfbDecryptor.CreateFactory(scope)));
        }
        catch
        {
            package.Dispose();
            throw;
        }

        Stream Open(ManifestEntry entry)
        {
            if (!package.TryGetEntry(entry.FullPath, out ZipPackageEntry? stored))
            {
                OdfErrors.ThrowMissingPart(scope.Diagnostics, package.Format, entry.FullPath);
            }

            return package.Zip.OpenEntry(stored);
        }
    }

    private sealed class Verifier(IDisposable package, Func<SecretValue, bool> verify) : IPasswordVerifier
    {
        public bool Verify(SecretValue password)
        {
            ArgumentNullException.ThrowIfNull(password);
            return verify(password);
        }

        public void Dispose()
        {
            package.Dispose();
        }
    }
}
