// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

/// <summary>A piece of evidence: whether the check passed, and the run that shows it.</summary>
public sealed record EvidenceCheck(bool Passed, string Run);

/// <summary>
/// What the gate needs beside the times, for one RID (NFR-NFR-280, T35.17.02). Each part is one file <c>&lt;rid&gt;/&lt;part&gt;.json</c> that the job with the evidence writes, so a
/// job that did not run leaves a gap. A gap fails the gate: no evidence is no pass.
/// </summary>
/// <param name="Rid">The runtime identifier.</param>
public sealed record NativeGateEvidence(string Rid)
{
    /// <summary>The parity corpus within the tolerance of spec 03 section 7 (<c>parity.json</c>).</summary>
    public EvidenceCheck? Parity { get; init; }

    /// <summary>The runs of AddressSanitizer, UndefinedBehaviorSanitizer and Miri without a finding (<c>sanitizers.json</c>).</summary>
    public EvidenceCheck? Sanitizers { get; init; }

    /// <summary>The nights in a row in which the fuzz targets of the C ABI found nothing (<c>fuzzing.json</c>).</summary>
    public int? CleanFuzzNights { get; init; }

    /// <summary>The size of the stripped library (<c>size.json</c>).</summary>
    public long? BinaryBytes { get; init; }

    /// <summary>The test that a library which does not load leaves the managed backend in charge (<c>fallback.json</c>).</summary>
    public EvidenceCheck? Fallback { get; init; }

    /// <summary>Reads the parts of a RID; a part without a file stays <see langword="null"/>.</summary>
    /// <param name="folder">The folder with one folder for each RID.</param>
    /// <param name="rid">The runtime identifier.</param>
    /// <exception cref="JsonException">A file is there and says something else: that is a mistake, not a gap.</exception>
    public static NativeGateEvidence Read(string folder, string rid)
    {
        T? Part<T>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
            where T : class
        {
            string file = Path.Combine(folder, rid, name + ".json");
            return File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllText(file), type) ?? throw new JsonException($"{file} is empty") : null;
        }

        return new NativeGateEvidence(rid)
        {
            Parity = Part("parity", NativeGateJsonContext.Default.EvidenceCheck),
            Sanitizers = Part("sanitizers", NativeGateJsonContext.Default.EvidenceCheck),
            CleanFuzzNights = Part("fuzzing", NativeGateJsonContext.Default.FuzzEvidence)?.CleanNights,
            BinaryBytes = Part("size", NativeGateJsonContext.Default.SizeEvidence)?.Bytes,
            Fallback = Part("fallback", NativeGateJsonContext.Default.EvidenceCheck),
        };
    }

    /// <summary>What the evidence does not show, one line for each condition of NFR-NFR-280 beside the speed-up.</summary>
    public IReadOnlyList<string> Problems()
    {
        List<string> problems = [];
        void Check(string name, EvidenceCheck? check)
        {
            if (check is null)
            {
                problems.Add($"{name}: no evidence");
            }
            else if (!check.Passed)
            {
                problems.Add($"{name}: failed ({check.Run})");
            }
        }

        Check("parity", Parity);
        Check("sanitizers", Sanitizers);
        if (CleanFuzzNights is not >= NativeGate.FuzzNights)
        {
            problems.Add(CleanFuzzNights is { } nights ? FormattableString.Invariant($"fuzzing: {nights} clean nights of {NativeGate.FuzzNights}") : "fuzzing: no evidence");
        }

        if (BinaryBytes is not (> 0 and <= NativeGate.MaxBinaryBytes))
        {
            problems.Add(BinaryBytes is { } bytes ? FormattableString.Invariant($"size: {bytes} bytes of at most {NativeGate.MaxBinaryBytes}") : "size: no evidence");
        }

        Check("fallback", Fallback);
        return problems;
    }
}

internal sealed record FuzzEvidence(int CleanNights, string Run);

internal sealed record SizeEvidence(long Bytes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(EvidenceCheck))]
[JsonSerializable(typeof(FuzzEvidence))]
[JsonSerializable(typeof(SizeEvidence))]
internal sealed partial class NativeGateJsonContext : JsonSerializerContext
{
}
