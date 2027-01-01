using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// <c>powersharp-corpus add &lt;file&gt; --group &lt;g&gt; --license &lt;spdx&gt; --source &lt;url|team&gt;</c> (FR-TST-041,
/// FR-TST-049, spec 36 section 6.6): hashes the file, rejects content that is already in any manifest, scans it for
/// tags, writes a manifest entry with a pending privacy review and uploads the file to the store.
/// </summary>
/// <remarks>
/// Finding codes: ADD002 the content is already in the corpus (an active or a retired entry has the hash);
/// ADD003 the id is taken by an active entry; ADD004 the id belongs to a retired entry and is never reused (FR-TST-050);
/// ADD006 the upload failed and the manifest was put back. A manifest that is not valid before or after the change is reported with its own
/// MAN codes and nothing is written. The license rules (LIC codes, <see cref="LicenseChecker"/>) and the
/// producer check of the privacy scan (PRV020, PRV021, FR-TST-074) reject the file before anything is written; the other privacy
/// findings (<see cref="PrivacyScanner"/>) are printed after the summary line for the maintainer who reviews the file.
/// A file added to the <c>malformed</c> or <c>hostile</c> group gets the manual tag of the group (FR-TST-047).
/// </remarks>
internal static class AddCommand
{
    private const string ProducerUnknown = "unknown";
    private const string MalformedGroup = "malformed";
    private const string HostileGroup = "hostile";

    /// <summary>Adds a file to the corpus.</summary>
    /// <param name="file">The file, absolute or relative to <paramref name="currentDirectory"/>.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="options">The options.</param>
    /// <param name="storeOptions">The store options (<c>--store</c>).</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="environment">Looks up an environment variable; <see langword="null"/> reads the process environment.</param>
    /// <param name="time">The clock used for the <c>added</c> date when <c>--added</c> is not given; <see langword="null"/> uses the system clock.</param>
    /// <returns>The exit code (<see cref="Cli.Success"/>, <see cref="Cli.ValidationFailed"/> or <see cref="Cli.UsageError"/>).</returns>
    public static int Run(
        string file,
        CorpusLayout layout,
        string currentDirectory,
        CommandOptions options,
        StoreOptions storeOptions,
        TextWriter output,
        TextWriter error,
        Func<string, string?>? environment = null,
        TimeProvider? time = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        time ??= TimeProvider.System;
        string full = Path.GetFullPath(file, currentDirectory);
        string? problem = Check(file, full, options, time);
        if (problem is not null)
        {
            return Cli.Fail(error, problem);
        }

        return Run([(file, full, options)], layout, storeOptions, output, error, environment, time);
    }

    /// <summary>
    /// <c>add-list &lt;list.json&gt;</c>: adds many files as <c>add</c> adds one, and all of them or none. The list is a JSON array of objects: <c>file</c>, a path relative to the list, and the options
    /// of <c>add</c> without their hyphens, with an array for one that can be given more than once and <c>true</c> for one without a value.
    /// </summary>
    /// <param name="list">The list, absolute or relative to <paramref name="currentDirectory"/>.</param>
    /// <param name="layout">The repository layout.</param>
    /// <param name="currentDirectory">The directory relative paths are resolved against.</param>
    /// <param name="persons">The names that the privacy scan looks for in every file (<c>--person</c>): they stay out of the list.</param>
    /// <param name="storeOptions">The store options (<c>--store</c>).</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="environment">Looks up an environment variable; <see langword="null"/> reads the process environment.</param>
    /// <param name="time">The clock used for the <c>added</c> date; <see langword="null"/> uses the system clock.</param>
    /// <returns>The exit code.</returns>
    public static int RunList(
        string list,
        CorpusLayout layout,
        string currentDirectory,
        IReadOnlyList<string> persons,
        StoreOptions storeOptions,
        TextWriter output,
        TextWriter error,
        Func<string, string?>? environment = null,
        TimeProvider? time = null)
    {
        time ??= TimeProvider.System;
        string listPath = Path.GetFullPath(list, currentDirectory);
        List<(string File, string Full, CommandOptions Options)> files = [];
        try
        {
            if (JsonNode.Parse(File.ReadAllBytes(listPath)) is not JsonArray { Count: > 0 } items)
            {
                return Cli.Fail(error, FormattableString.Invariant($"'{list}' is not a JSON array with files"));
            }

            for (int i = 0; i < items.Count; i++)
            {
                string place = FormattableString.Invariant($"'{list}', entry {i + 1}: ");
                if (items[i] is not JsonObject item || CorpusModel.StringOf(item, "file") is not { } file)
                {
                    return Cli.Fail(error, place + "it is not an object with a file");
                }

                CommandOptions options = new();
                string full = Path.GetFullPath(file, Path.GetDirectoryName(listPath)!);
                string? problem = TakeOptions(item, options) ?? Check(file, full, options, time);
                if (problem is not null)
                {
                    return Cli.Fail(error, place + problem);
                }

                options.Persons.AddRange(persons);
                files.Add((file, full, options));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Cli.Fail(error, FormattableString.Invariant($"cannot read '{list}': {ex.Message}"));
        }

        return Run(files, layout, storeOptions, output, error, environment ?? Environment.GetEnvironmentVariable, time);
    }

    private static string? TakeOptions(JsonObject item, CommandOptions options)
    {
        foreach (KeyValuePair<string, JsonNode?> property in item)
        {
            string option = "--" + property.Key;
            if (property.Key == "file")
            {
                continue;
            }

            if (!CommandOptions.Handles(option))
            {
                return FormattableString.Invariant($"unknown option '{property.Key}'");
            }

            List<JsonNode?> values = property.Value is JsonArray array ? [.. array] : [property.Value];
            foreach (JsonNode? value in values)
            {
                int index = 0;
                string? text = value is JsonValue single && single.TryGetValue(out string? read) ? read : value?.ToJsonString();
                if (text is null || options.Take([option, text], ref index) is not null)
                {
                    return FormattableString.Invariant($"the option '{property.Key}' is not valid");
                }
            }
        }

        return null;
    }

    private static string? Check(string file, string full, CommandOptions options, TimeProvider time)
    {
        return CheckOptions(options, full, file, time, out _, out _, out _) ?? (File.Exists(full) ? null : FormattableString.Invariant($"file not found: '{file}'"));
    }

    private static int Run(
        IReadOnlyList<(string File, string Full, CommandOptions Options)> files,
        CorpusLayout layout,
        StoreOptions storeOptions,
        TextWriter output,
        TextWriter error,
        Func<string, string?> environment,
        TimeProvider time)
    {
        ICorpusStore store;
        try
        {
            store = StoreFactory.Create(storeOptions.Store, environment);
        }
        catch (StoreException ex)
        {
            return Cli.Fail(error, ex.Message);
        }

        using (store)
        {
            var model = CorpusModel.TryLoad(layout, out IReadOnlyList<Finding> findings);
            if (model is null)
            {
                return Reject(output, findings, "the manifests are not valid; run 'validate' and fix them first");
            }

            var permissions = PermissionRegistry.Load(layout, out IReadOnlyList<Finding> permissionProblems);
            if (permissionProblems.Count > 0)
            {
                return Reject(output, permissionProblems, "the permissions file is not valid");
            }

            var producers = ProducerList.Load(layout, out IReadOnlyList<Finding> producerProblems);
            if (producerProblems.Count > 0)
            {
                return Reject(output, producerProblems, "the file of the accepted producers is not valid");
            }

            List<Added> added = [];
            foreach ((string file, string full, CommandOptions options) in files)
            {
                int code = Insert(file, full, options, model, permissions, producers, time, output, error, out Added? one);
                if (one is null)
                {
                    return code;
                }

                added.Add(one);
            }

            List<ManifestDocument> saved = [];
            foreach (ManifestDocument manifest in added.Select(static one => one.Manifest).Distinct())
            {
                findings = model.Save(manifest);
                if (findings.Count > 0)
                {
                    saved.ForEach(CorpusModel.Restore);
                    return Reject(output, findings, "the entry would make the manifests invalid");
                }

                saved.Add(manifest);
            }

            foreach (Added one in added)
            {
                try
                {
                    string key = CorpusStoreClient.UploadAsync(store, one.Full, CancellationToken.None).GetAwaiter().GetResult();
                    if (!string.Equals(key, one.Sha256, StringComparison.Ordinal))
                    {
                        throw new StoreException("the file changed while it was added");
                    }
                }
                catch (Exception ex) when (ex is StoreException or IOException or HttpRequestException or TaskCanceledException)
                {
                    saved.ForEach(CorpusModel.Restore);
                    output.WriteLine(new Finding("ADD006", layout.Relative(one.Manifest.Path), 0, FormattableString.Invariant($"the upload to the {store.Description} failed ({ex.Message}); the manifest was put back")).ToString());
                    output.WriteLine("corpus add: nothing was added.");
                    return Cli.ValidationFailed;
                }
            }

            foreach (Added one in added)
            {
                Report(one, layout, store, output);
            }

            return Cli.Success;
        }
    }

    // Checks a file and puts its entry into the manifest in memory. Nothing is written yet.
    private static int Insert(
        string file,
        string full,
        CommandOptions options,
        CorpusModel model,
        PermissionRegistry permissions,
        ProducerList producers,
        TimeProvider time,
        TextWriter output,
        TextWriter error,
        out Added? result)
    {
        result = null;
        _ = CheckOptions(options, full, file, time, out string group, out string name, out string added);
        string display = file.Replace('\\', '/');
        LicenseVerdict license = LicenseChecker.Evaluate(
            new LicenseSubject(options.License ?? string.Empty, options.Source ?? string.Empty, options.Redistributable, options.Producer ?? ProducerUnknown, options.ProducerVersion ?? ProducerUnknown, options.Attribution ?? "none", options.Notes),
            SpdxLicenseList.Default,
            permissions);
        if (license.HasErrors)
        {
            foreach (LicenseFinding finding in license.Findings)
            {
                output.WriteLine(finding.Format(display));
            }

            output.WriteLine(FormattableString.Invariant($"corpus add: the license check failed; nothing was added ({license.Findings.Count(static f => f.IsError)} errors)."));
            return Cli.ValidationFailed;
        }

        if (producers.IsUnknown(options.Producer))
        {
            output.WriteLine(new PrivacyFinding("PRV020", true, "--producer", FormattableString.Invariant($"unknown producer '{options.Producer}'; a maintainer accepts a producer in {ProducerList.RelativePath} before its files enter the corpus (FR-TST-074)")).Format(display));
            output.WriteLine("corpus add: nothing was added.");
            return Cli.ValidationFailed;
        }

        string sha256;
        long size;
        ScanResult scan;
        PrivacyScanResult privacy;
        try
        {
            sha256 = Sha256Hex.OfFileAsync(full, CancellationToken.None).GetAwaiter().GetResult();
            size = new FileInfo(full).Length;
            scan = Scanner.ScanFile(full);
            privacy = PrivacyScanner.ScanFile(full, producers: producers, names: options.PrivacyNames());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Cli.Fail(error, FormattableString.Invariant($"cannot read '{file}': {ex.Message}"));
        }

        string id = group + "/" + name;
        string? rejection = FindConflict(model, sha256, id, model.Layout);
        if (rejection is not null)
        {
            output.WriteLine(rejection);
            output.WriteLine("corpus add: nothing was added.");
            return Cli.ValidationFailed;
        }

        if (privacy.Rejected)
        {
            foreach (PrivacyFinding finding in privacy.Findings.Where(static f => f.Rejects))
            {
                output.WriteLine(finding.Format(display));
            }

            output.WriteLine("corpus add: the file has an unknown producer or an evaluation mark; nothing was added (FR-TST-074).");
            return Cli.ValidationFailed;
        }

        // Hostile files are not parsed further than the scan. An answer on the command line needs no check.
        (bool? schemaValid, IReadOnlyList<string> schemaLines) = options.SchemaValid is null && group != HostileGroup
            ? SchemaExpectation.Check(model.Layout.Root, full, scan.Format)
            : (null, []);
        ManifestDocument manifest = model.GetOrCreate(group);
        manifest.InsertSorted(NewEntry(options, id, sha256, size, scan, schemaValid, added, !license.Embeddable));
        result = new Added(display, full, id, sha256, size, scan, license, privacy, schemaLines, manifest);
        return Cli.Success;
    }

    private static void Report(Added one, CorpusLayout layout, ICorpusStore store, TextWriter output)
    {
        output.WriteLine(FormattableString.Invariant($"corpus add: {one.Id} ({one.Scan.Format}, {one.Size} bytes, {one.Scan.Tags.Count} tags, sha256 {one.Sha256}) added to {layout.Relative(one.Manifest.Path)}; privacy review pending; stored in the {store.Description}."));
        foreach (LicenseFinding warning in one.License.Findings)
        {
            output.WriteLine(warning.Format(one.Display));
        }

        if (!one.License.Embeddable)
        {
            output.WriteLine(FormattableString.Invariant($"corpus add: the license does not allow embedding the file in packages or samples; it is tagged '{LicenseChecker.NonEmbeddableTag}' (FR-TST-072)."));
        }

        foreach (string line in one.SchemaLines)
        {
            output.WriteLine(line);
        }

        foreach (PrivacyFinding finding in one.Privacy.ReviewFindings)
        {
            output.WriteLine(finding.Format(one.Display));
        }

        output.WriteLine(one.Privacy.ReviewFindings.Count == 0
            ? FormattableString.Invariant($"corpus add: the privacy scan found nothing; a maintainer still records the review: 'privacy-review {one.Id} --reviewer <name>'.")
            : FormattableString.Invariant($"corpus add: {one.Privacy.ReviewFindings.Count} privacy findings need a maintainer's review before the file enters a subset: check them, then 'privacy-review {one.Id} --reviewer <name> --accept'."));
    }

    private static string? CheckOptions(CommandOptions options, string full, string file, TimeProvider time, out string group, out string name, out string added)
    {
        group = options.Group ?? string.Empty;
        name = options.Name ?? ManifestSyntax.NameFromFile(full);
        added = string.Empty;
        if (options.Group is null)
        {
            return "add needs --group <source group> (FR-TST-049)";
        }

        if (options.License is null)
        {
            return "add needs --license <SPDX expression> (FR-TST-070)";
        }

        if (options.Source is null)
        {
            return "add needs --source <url|team> (FR-TST-049)";
        }

        if (!ManifestSyntax.IsGroup(group))
        {
            return FormattableString.Invariant($"--group '{group}' is not a group name: lower-case letters and digits separated by single hyphens, at most 64 characters");
        }

        if (!ManifestSyntax.IsName(group, name))
        {
            return options.Name is null
                ? FormattableString.Invariant($"no id can be derived from the file name '{Path.GetFileName(file)}'; give --name")
                : FormattableString.Invariant($"--name '{name}' is not valid: lower-case letters, digits, '.', '_' and '-', starting with a letter or digit, id at most 200 characters");
        }

        if (!ManifestSyntax.IsSource(options.Source))
        {
            return FormattableString.Invariant($"--source '{options.Source}' must be 'team' or an http(s) URL without spaces");
        }

        foreach (string tag in options.ManualTags)
        {
            if (!ManifestSyntax.IsTag(tag))
            {
                return FormattableString.Invariant($"--manual-tag '{tag}' is not a tag: no spaces or parentheses, 1 to 300 characters");
            }
        }

        if (!options.TryGetAdded(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), out added))
        {
            return FormattableString.Invariant($"--added '{options.Added}' is not a date (yyyy-MM-dd)");
        }

        return null;
    }

    private static string? FindConflict(CorpusModel model, string sha256, string id, CorpusLayout layout)
    {
        if (model.FindBySha256(sha256) is var (otherManifest, other))
        {
            string otherId = CorpusModel.IdOf(other) ?? "(no id)";
            string state = CorpusModel.IsRetired(other) ? "the retired entry" : "the entry";
            return new Finding("ADD002", layout.Relative(otherManifest.Path), 0, FormattableString.Invariant($"the content is already in the corpus as {state} '{otherId}' (sha256 {sha256}); the same content cannot be added twice (FR-TST-049)")).ToString();
        }

        if (model.FindById(id) is var (idManifest, existing))
        {
            return CorpusModel.IsRetired(existing)
                ? new Finding("ADD004", layout.Relative(idManifest.Path), 0, FormattableString.Invariant($"the id '{id}' belongs to a retired entry and is never reused for other content (FR-TST-050); choose another --name")).ToString()
                : new Finding("ADD003", layout.Relative(idManifest.Path), 0, FormattableString.Invariant($"the id '{id}' is already taken by an active entry; choose another --name")).ToString();
        }

        return null;
    }

    private static JsonObject NewEntry(CommandOptions options, string id, string sha256, long size, ScanResult scan, bool? schemaValid, string added, bool nonEmbeddable)
    {
        bool scanProblem = scan.Format == "unknown" || scan.Tags.Any(static t => t.StartsWith("scan:", StringComparison.Ordinal));
        JsonArray tags = [.. scan.Tags.Select(static t => (JsonNode?)JsonValue.Create(t))];
        IEnumerable<string> manualTagValues = nonEmbeddable ? options.ManualTags.Append(LicenseChecker.NonEmbeddableTag) : options.ManualTags;
        string group = id[..id.IndexOf('/', StringComparison.Ordinal)];
        if (group is MalformedGroup or HostileGroup)
        {
            // FR-TST-047: files of these groups carry the tag of their group, so that "not malformed" and "not hostile" keep them out.
            manualTagValues = manualTagValues.Append(group);
        }

        JsonArray manualTags = [.. manualTagValues.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(static t => (JsonNode?)JsonValue.Create(t))];
        JsonArray knownIssues = [.. options.KnownIssues.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(static t => (JsonNode?)JsonValue.Create(t))];
        JsonObject entry = new()
        {
            ["id"] = id,
            ["sha256"] = sha256,
            ["size"] = size,
            ["format"] = scan.Format,
            ["source"] = options.Source,
            ["license"] = options.License,
            ["attribution"] = options.Attribution ?? "none",
            ["producer"] = new JsonObject
            {
                ["application"] = options.Producer ?? ProducerUnknown,
                ["version"] = options.ProducerVersion ?? ProducerUnknown,
                ["build"] = options.ProducerBuild ?? ProducerUnknown,
            },
            ["tags"] = tags,
            ["manualTags"] = manualTags,
            ["expectations"] = new JsonObject
            {
                ["opensWithoutRepair"] = options.OpensWithoutRepair ?? !scanProblem,
                ["schemaValid"] = options.SchemaValid ?? schemaValid ?? !scanProblem,
                ["knownIssues"] = knownIssues,
            },
            ["redistributable"] = options.Redistributable,
            ["privacyReview"] = new JsonObject { ["reviewer"] = null, ["date"] = null },
            ["added"] = added,
            ["status"] = "active",
        };
        if (options.Notes is not null)
        {
            entry["notes"] = options.Notes;
        }

        return entry;
    }

    private static int Reject(TextWriter output, IReadOnlyList<Finding> findings, string reason)
    {
        foreach (Finding finding in findings)
        {
            output.WriteLine(finding.ToString());
        }

        output.WriteLine(FormattableString.Invariant($"corpus add: {reason}; nothing was added ({findings.Count} errors)."));
        return Cli.ValidationFailed;
    }

    private sealed record Added(string Display, string Full, string Id, string Sha256, long Size, ScanResult Scan, LicenseVerdict License, PrivacyScanResult Privacy, IReadOnlyList<string> SchemaLines, ManifestDocument Manifest);
}
