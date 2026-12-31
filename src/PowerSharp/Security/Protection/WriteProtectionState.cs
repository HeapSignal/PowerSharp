// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace PowerSharp.Security.Protection;

/// <summary>
/// The write protection of a presentation: the verifier that an OOXML file has, the password itself that a PPT file has, or both after
/// <see cref="SecuritySettings.SetWriteProtection"/>. A verifier that is missing is made from the password when a writer asks for it.
/// </summary>
/// <param name="verifier">The verifier, or <see langword="null"/> when only the password is known.</param>
/// <param name="password">The password, or <see langword="null"/> when only the verifier is known. The settings own and dispose it.</param>
internal sealed class WriteProtectionState(ModifyVerifier? verifier, SecretValue? password)
{
    private ModifyVerifier? _made;

    public SecretValue? Password { get; } = password;

    /// <summary>Gets what the protection states about itself. A PPT file has no hash.</summary>
    /// <returns>The description.</returns>
    internal WriteProtection Describe()
    {
        return verifier?.Describe() ?? new WriteProtection(WriteProtection.NoHash, SpinCount: 0, IsLegacyForm: false);
    }

    /// <summary>Gets the verifier. One that has to be made keeps its salt, so that two saves of the presentation write the same.</summary>
    /// <param name="create">Makes the verifier of a password.</param>
    /// <returns>The verifier.</returns>
    internal ModifyVerifier GetVerifier(Func<SecretValue, ModifyVerifier> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (verifier is not null)
        {
            return verifier;
        }

        if (_made is null)
        {
            _ = Interlocked.CompareExchange(ref _made, create(Password!), null);
        }

        return _made;
    }

    /// <summary>Compares a password with the one of the file, in a time that does not depend on where they differ.</summary>
    /// <param name="candidate">The password to check.</param>
    /// <returns><see langword="true"/> when they are equal; <see langword="null"/> when the file has a verifier.</returns>
    internal bool? Matches(SecretValue candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return verifier is not null || Password is null
            ? null
            : CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(candidate.AsSpan()), MemoryMarshal.AsBytes(Password.AsSpan()));
    }

    /// <summary>Copies the protection for the settings of another presentation.</summary>
    /// <returns>The copy, with a password of its own.</returns>
    internal WriteProtectionState Copy()
    {
        return new WriteProtectionState(verifier, Password is null ? null : SecretValue.FromChars(Password.AsSpan()));
    }
}
