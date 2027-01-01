// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Writer;

namespace PowerSharp.Vba.Signatures;

/// <summary>
/// Leaves the signatures of a VBA project out of a save that does not copy the project (T33.07.03, FR-VBA-125): they sign another project than the one that
/// is written. <c>VbaProjectWriter</c> drops the streams, this type the parts of a package.
/// </summary>
internal static class VbaSignatureInvalidation
{
    // One save reports the loss once, whether the signatures are streams, parts or both.
    private const string DeduplicationKey = "vbaSignatures";

    /// <summary>Gives the relationships that the project part keeps.</summary>
    /// <param name="relationships">The relationships of the project part of the source.</param>
    /// <param name="isVerbatim">Whether the save copies the project of the source.</param>
    /// <param name="scope">The operation of the save, for PS3308.</param>
    /// <returns>The relationships, without those to signatures unless the project is copied.</returns>
    internal static ImmutableArray<Relationship> Keep(ImmutableArray<Relationship> relationships, bool isVerbatim, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (isVerbatim || relationships.IsDefaultOrEmpty)
        {
            return relationships;
        }

        ImmutableArray<Relationship> kept = relationships.RemoveAll(VbaSignatureLocator.IsSignature);
        if (kept.Length != relationships.Length)
        {
            Report(scope);
        }

        return kept;
    }

    /// <summary>
    /// Gives the signatures that stand beside a project, for a file that stores them in another place than the one it was read from: a part of a package, a property of a binary
    /// presentation. They sign the bytes of the project, which a copy has, and not the file around it.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="scope">The operation of the save, for PS3308.</param>
    /// <param name="preservesSignatures">Whether an unchanged project keeps its signatures (<see cref="VbaWriteOptions.PreserveSignaturesWhenUnchanged"/>).</param>
    /// <returns>The signatures; none when the project is not copied.</returns>
    internal static IReadOnlyList<VbaNewSignature> KeepBeside(MacroProject project, OperationScope scope, bool preservesSignatures = true)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        IReadOnlyList<VbaProjectSignature> beside = project.FindSignatureParts?.Invoke() ?? [];
        var kept = new List<VbaNewSignature>(beside.Count);
        if (preservesSignatures && VbaWriteDecision.CopiesVerbatim(project))
        {
            foreach (VbaProjectSignature signature in beside)
            {
                if (VbaSignatureBlob.WithHeader(signature.Data) is { } data)
                {
                    kept.Add(new VbaNewSignature(signature.Scheme, data));
                }
            }
        }

        if (kept.Count < beside.Count)
        {
            Report(scope);
        }

        return kept;
    }

    /// <summary>Reports that the saved project is not signed any more (PS3308), once for a save.</summary>
    /// <param name="scope">The operation of the save.</param>
    internal static void Report(OperationScope scope)
    {
        scope.Diagnostics.Report(DiagnosticDescriptors.VBASignaturesDroppedBecauseProjectChanged, deduplicationKey: DeduplicationKey);
    }
}
