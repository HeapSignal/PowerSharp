using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary><c>powersharp-corpus rescan &lt;format&gt; ...</c> (FR-TST-044): writes the scanner tags of the entries again, which is needed after the scanner learned new tags. The manual tags stay.</summary>
/// <remarks>Finding code: CAC001 the file of an entry is not in the cache; nothing is written then.</remarks>
internal static class RescanCommand
{
    /// <summary>Scans the files again.</summary>
    /// <param name="formats">The formats of the entries.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> formats, CorpusLayout layout, TextWriter output, TextWriter error)
    {
        if (formats.Count == 0)
        {
            return Cli.Fail(error, "rescan needs a format, for example ppt");
        }

        var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
        if (model is null)
        {
            return Reject(output, findings, "the manifests are not valid");
        }

        int count = 0;
        List<ManifestDocument> changed = [];
        List<Finding> missing = [];
        foreach ((ManifestDocument manifest, JsonObject entry) in model.Entries.Where(item => !CorpusModel.IsRetired(item.Entry) && formats.Contains(CorpusModel.StringOf(item.Entry, "format"), StringComparer.Ordinal)))
        {
            string sha256 = CorpusModel.StringOf(entry, "sha256")!;
            string file = CorpusCache.Of(layout).PathOf(sha256);
            if (!File.Exists(file))
            {
                missing.Add(new Finding("CAC001", layout.Relative(manifest.Path), 0, FormattableString.Invariant($"'{CorpusModel.IdOf(entry)}' is not in the cache; run 'fetch'")));
                continue;
            }

            IReadOnlyList<string> tags = Scanner.ScanFile(file).Tags;
            count++;
            if (!tags.SequenceEqual(CorpusModel.StringsOf(entry, "tags"), StringComparer.Ordinal))
            {
                entry["tags"] = new JsonArray([.. tags.Select(static tag => (JsonNode?)JsonValue.Create(tag))]);
                output.WriteLine(FormattableString.Invariant($"corpus rescan: {CorpusModel.IdOf(entry)}: {tags.Count} tags"));
                changed.Add(manifest);
            }
        }

        if (missing.Count > 0)
        {
            return Reject(output, missing, "not every file is there");
        }

        foreach (ManifestDocument manifest in changed.Distinct())
        {
            findings = model.Save(manifest);
            if (findings.Count > 0)
            {
                return Reject(output, findings, "the tags would make the manifests invalid");
            }
        }

        output.WriteLine(FormattableString.Invariant($"corpus rescan: {count} files scanned, {changed.Count} entries changed."));
        return Cli.Success;
    }

    private static int Reject(TextWriter output, IReadOnlyList<Finding> findings, string reason)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus rescan: {reason}; nothing was changed ({findings.Count} errors)."));
        return Cli.ValidationFailed;
    }
}
