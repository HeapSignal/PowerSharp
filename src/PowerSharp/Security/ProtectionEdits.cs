// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Security;

/// <summary>How the next save encrypts a presentation (<see cref="SecuritySettings.SetPassword"/>, <see cref="SecuritySettings.RemovePassword"/>).</summary>
/// <remarks>
/// It is a node of its own because the encryption of a package changes no part inside it: <see cref="Formats.Pptx.SourcePartTracker"/> knows the type and marks no part, so that the signatures of the
/// parts stay valid. The bytes of a binary or OpenDocument file change with the encryption, so there it counts as a change of the content.
/// </remarks>
internal sealed class ProtectionEdits : ModelNode
{
    private ProtectionState _state = ProtectionState.None;
    private ProtectionState _loaded = ProtectionState.None;

    /// <summary>Gets the state. It is replaced, never changed.</summary>
    internal ProtectionState State => _state;

    /// <summary>Gets whether a caller changed the state since the load.</summary>
    internal bool IsChanged => _state != _loaded;

    internal override string DiagnosticName => "the encryption of the presentation";

    /// <summary>Gets whether a change of a node leaves what the document says, and with it every part of a loaded package, as it is.</summary>
    /// <param name="scope">What changed.</param>
    /// <returns><see langword="true"/> for the signatures, and for the encryption of a package.</returns>
    internal static bool LeavesContent(object? scope)
    {
        return scope is SignatureEdits or ProtectionEdits { Presentation.SourcePackage: not null };
    }

    /// <summary>Replaces the state as a recorded change.</summary>
    /// <param name="next">The state.</param>
    internal void Change(ProtectionState next)
    {
        ArgumentNullException.ThrowIfNull(next);
        ModelProperty.WillSet(this, ref _state);
        _state = next;
    }

    /// <summary>Tells the presentation of a change, after the caller disposed what the former state held.</summary>
    internal void Report()
    {
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Takes the state of the file that was read; it changes no version and records no mutation.</summary>
    /// <param name="state">The state.</param>
    internal void Load(ProtectionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
        _loaded = state;
    }
}

/// <summary>One value, so that a rollback restores the password together with its settings.</summary>
/// <param name="Password">The password, or <see langword="null"/>.</param>
/// <param name="Settings">The parameters of the next save, or <see langword="null"/>.</param>
/// <param name="Encryption">What is reported about the encryption, or <see langword="null"/>.</param>
/// <param name="WasEncryptedToOpenPgp">Whether the document was encrypted to OpenPGP recipients.</param>
internal sealed record ProtectionState(SecretValue? Password, EncryptionSettings? Settings, EncryptionInfo? Encryption, bool WasEncryptedToOpenPgp)
{
    /// <summary>Gets the state of a document that is not encrypted.</summary>
    internal static ProtectionState None { get; } = new(null, null, null, false);
}
