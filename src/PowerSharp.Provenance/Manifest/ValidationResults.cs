// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Provenance.Cbor;

namespace PowerSharp.Provenance.Manifest;

/// <summary>One result of a check, with a status code of C2PA.</summary>
/// <param name="Code">The status code, for example <c>claimSignature.validated</c>.</param>
/// <param name="Uri">The box that was checked, or <see langword="null"/>.</param>
/// <param name="Explanation">A text for people, or <see langword="null"/>.</param>
internal sealed record ValidationStatus(string Code, string? Uri, string? Explanation = null);

/// <summary>
/// Writes the <c>validationResults</c> of an ingredient assertion: what the software that made the assertion found when it checked the ingredient. C2PA asks for them whenever the ingredient
/// has a manifest, and its reference tool calls a manifest invalid without them.
/// </summary>
internal static class ValidationResults
{
    /// <summary>Creates the map.</summary>
    /// <param name="passed">The checks that passed.</param>
    /// <param name="failure">The check that failed, or <see langword="null"/>.</param>
    /// <returns>The map with the results of the active manifest of the ingredient.</returns>
    public static CborValue Create(IEnumerable<ValidationStatus> passed, ValidationStatus? failure = null)
    {
        return CborValue.CreateTextMap(
        [
            new("activeManifest", CborValue.CreateTextMap(
            [
                new("success", CborValue.CreateArray([.. passed.Select(ToCbor)])),
                new("informational", CborValue.CreateArray([])),
                new("failure", CborValue.CreateArray(failure is null ? [] : [ToCbor(failure)])),
            ])),
        ]);
    }

    private static CborValue ToCbor(ValidationStatus status)
    {
        List<KeyValuePair<string, CborValue>> entries = [new("code", CborValue.FromText(status.Code))];
        if (status.Uri is not null)
        {
            entries.Add(new("url", CborValue.FromText(status.Uri)));
        }

        if (status.Explanation is not null)
        {
            entries.Add(new("explanation", CborValue.FromText(status.Explanation)));
        }

        return CborValue.CreateTextMap(entries);
    }
}
