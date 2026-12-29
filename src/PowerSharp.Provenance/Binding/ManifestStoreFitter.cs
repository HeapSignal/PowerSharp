// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Binding;

/// <summary>
/// Builds a manifest store of exactly the size that was reserved for it. The signature is built from its parts, so the size is known before anything is filled in, and the unsigned <c>pad</c>
/// header of the signature takes the difference.
/// </summary>
internal static class ManifestStoreFitter
{
    private const int MaxAttempts = 8;

    /// <summary>Builds the store.</summary>
    /// <param name="reservedSize">The size that the store must have.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="bind">
    /// Gives the manifest with its binding, which has to be larger by about the given number of bytes. The <c>pad</c> header cannot have every size, so a few bytes go into the binding when it does
    /// not fit.
    /// </param>
    /// <param name="sign">Signs a claim.</param>
    /// <returns>The store.</returns>
    /// <exception cref="InvalidOperationException">The manifest does not fit.</exception>
    public static byte[] Build(int reservedSize, TimeProvider timeProvider, Func<int, ProvenanceManifest> bind, Func<byte[], CoseSignatureParts> sign)
    {
        // The store is built more than once, and signing can wait for a time-stamp server in between. A time that went on would change the claim that was signed.
        var clock = new StoppedClock(timeProvider.GetUtcNow());
        int bindingPad = 0;
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            ProvenanceManifest bound = bind(bindingPad);
            List<(byte[] Claim, CoseSignatureParts Parts)> signed = [];
            var writer = new ManifestStoreWriter(
                clock,
                claim =>
                {
                    byte[] claimBytes = claim.ToArray();
                    CoseSignatureParts parts = sign(claimBytes);
                    signed.Add((claimBytes, parts));
                    return parts.Encode();
                });
            byte[] store = writer.Write(bound);

            long extra = (long)reservedSize - store.Length;
            if (extra < 0)
            {
                throw ReservationTooSmall(store.Length, reservedSize);
            }

            if (extra == 0)
            {
                return store;
            }

            if (CoseSignatureParts.TryGetPadLength(extra, out int padLength))
            {
                return Fill(reservedSize, bound, signed, padLength, clock);
            }

            // The pad entry takes 0 or at least 5 bytes, and not every size in between (a 24-byte pad takes 26 bytes). Move a
            // few bytes into the binding, which changes the claim, so the next attempt signs again.
            int shift = 1;
            while (shift <= extra && extra != shift && !CoseSignatureParts.TryGetPadLength(extra - shift, out _))
            {
                shift++;
            }

            if (shift > extra)
            {
                throw ReservationTooSmall(store.Length, reservedSize);
            }

            bindingPad += shift;
        }

        throw new InvalidOperationException("The manifest store could not be fitted exactly into the reserved range; reserve a little more space.");
    }

    private static byte[] Fill(int reservedSize, ProvenanceManifest bound, List<(byte[] Claim, CoseSignatureParts Parts)> signed, int padLength, StoppedClock clock)
    {
        // Rebuild the store with the signatures that already exist (nothing is signed or time-stamped twice); only the
        // active manifest, the last one signed, gets the pad entry.
        CoseSignatureParts active = signed[^1].Parts;
        var writer = new ManifestStoreWriter(
            clock,
            claim =>
            {
                foreach ((byte[] known, CoseSignatureParts parts) in signed)
                {
                    if (claim.SequenceEqual(known))
                    {
                        return ReferenceEquals(parts, active) ? parts.Encode(padLength) : parts.Encode();
                    }
                }

                throw new InvalidOperationException("The claim changed between the two passes of the store.");
            });
        byte[] store = writer.Write(bound);
        if (store.Length != reservedSize)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The padded manifest store is {store.Length} bytes, not the reserved {reservedSize}."));
        }

        return store;
    }

    private static InvalidOperationException ReservationTooSmall(int needed, int reservedSize)
    {
        return new InvalidOperationException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The manifest store needs {needed} bytes but only {reservedSize} are reserved. Reserve more space for the manifest (C2PA suggests starting with 25 KiB), or shorten the certificate chain or the assertions."));
    }

    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
