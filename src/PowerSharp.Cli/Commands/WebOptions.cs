// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Parsing;
using PowerSharp.Conversion;
using PowerSharp.Conversion.Export;

namespace PowerSharp.Cli.Commands;

/// <summary>
/// The options of <c>convert</c> for HTML and Markdown (FR-LOW-145). Each one is a member of the options of its format in an export request (spec 30 section 12.1), which checks it, so the
/// result is that of the same member in the file of <c>--options</c>. What is needed seldom is only there.
/// </summary>
internal static class WebOptions
{
    private static readonly ExportFormat[] s_pages = [ExportFormat.Html, ExportFormat.Html5];
    private static readonly (string, string)[] s_places = [("none", "\"none\""), ("below", "\"below\""), ("aside", "\"aside\"")];
    private static readonly (string, string)[] s_included = [("none", "false"), ("below", "true")];

    private static readonly Rule[] s_rules =
    [
        new("page-layout", "layout", [ExportFormat.Html], [("document", "\"document\""), ("slide-show", "\"slideShow\""), ("slide-per-file", "\"slidePerFile\"")]),
        new("linked-files", "slideEmbedding", [ExportFormat.Html], [(string.Empty, "\"external\"")]),
        new("linked-files", "resources", [ExportFormat.Html5], [(string.Empty, "\"link\"")]),
        new("no-animations", "animateShapes", [ExportFormat.Html5], [(string.Empty, "false")]),
        new("no-animations", "animateTransitions", [ExportFormat.Html5], [(string.Empty, "false")]),
        new("notes", "notes", s_pages, s_places),
        new("notes", "includeNotes", [ExportFormat.Markdown], s_included),
        new("comments", "comments", s_pages, s_places),
        new("comments", "includeComments", [ExportFormat.Markdown], s_included),
        new("flavor", "flavor", [ExportFormat.Markdown],
            [("default", "\"default\""), ("commonmark", "\"commonMark\""), ("github", "\"github\""), ("gitlab", "\"gitLab\""), ("pandoc", "\"pandoc\""), ("multimarkdown", "\"multiMarkdown\"")]),
        new("profile", "profile", [ExportFormat.Markdown], [("standard", "\"standard\""), ("llm-friendly", "\"llmFriendly\""), ("round-trip", "\"powerSharpRoundTrip\"")]),
        new("content", "exportType", [ExportFormat.Markdown], [("sequential", "\"sequential\""), ("text-only", "\"textOnly\""), ("visual", "\"visual\"")]),
        new("images-folder", "imagesFolder", [ExportFormat.Markdown], null),
    ];

    /// <summary>Gets the options.</summary>
    internal static OptionSpec[] Specs { get; } =
    [
        new("page-layout", "html: document (default), slide-show or slide-per-file.", "name"),
        new("linked-files", "html: the pictures of the slides, html5: all resources in files next to the page, not in it."),
        new("no-animations", "html5: no animations and transitions."),
        new("notes", "html, html5: the speaker notes none (default), below or aside. markdown: none or below (default).", "place"),
        new("comments", "html, html5: the comments none (default), below or aside. markdown: none (default) or below.", "place"),
        new("flavor", "markdown: default, commonmark, github, gitlab, pandoc or multimarkdown.", "name"),
        new("profile", "markdown: standard (default), llm-friendly, or round-trip for the import of PowerSharp.", "name"),
        new("content", "markdown: sequential (default), text-only, or visual with a picture of each slide.", "name"),
        new("images-folder", "markdown: the folder of the pictures, seen from the file; images by default.", "name"),
    ];

    /// <summary>Checks the options of a command line before anything is read.</summary>
    /// <exception cref="UsageException">An option is for another format, or has a value that it does not know.</exception>
    internal static void Check(ParsedCommandLine line, ExportFormat format)
    {
        foreach (IGrouping<string, Rule> option in s_rules.Where(rule => line.Has(rule.Option)).GroupBy(static rule => rule.Option))
        {
            Rule[] own = [.. option.Where(rule => rule.Formats.Contains(format))];
            if (own.Length == 0)
            {
                string known = string.Join(" and ", option.SelectMany(static rule => rule.Formats).Distinct().Select(ConvertCommand.NameOf));
                throw new UsageException("The option --" + option.Key + " is for " + known + ", and the format is " + ConvertCommand.NameOf(format) + ".");
            }

            _ = ValueOf(line, own[0]);
        }
    }

    /// <summary>Puts the options of the command line over those of the file.</summary>
    /// <param name="line">The command line.</param>
    /// <param name="format">The format.</param>
    /// <param name="exports">The members of the file.</param>
    /// <returns>The members of the request.</returns>
    internal static IReadOnlyDictionary<string, JsonElement> Apply(ParsedCommandLine line, ExportFormatEntry format, IReadOnlyDictionary<string, JsonElement> exports)
    {
        var given = new Dictionary<string, string>();
        foreach (Rule rule in s_rules.Where(rule => line.Has(rule.Option) && format.Format is { } known && rule.Formats.Contains(known)))
        {
            given.Add(rule.Member, ValueOf(line, rule));
        }

        if (given.Count == 0)
        {
            return exports;
        }

        using var document = JsonDocument.Parse(JsonText.Write(writer =>
        {
            if (exports.TryGetValue(format.Name, out JsonElement options))
            {
                foreach (JsonProperty property in options.EnumerateObject().Where(property => !given.ContainsKey(property.Name)))
                {
                    property.WriteTo(writer);
                }
            }

            foreach ((string name, string value) in given)
            {
                writer.WritePropertyName(name);
                writer.WriteRawValue(value);
            }
        }));
        return new Dictionary<string, JsonElement>(exports) { [format.Name] = document.RootElement.Clone() };
    }

    // The value as JSON.
    private static string ValueOf(ParsedCommandLine line, Rule rule)
    {
        if (rule.Values is null)
        {
            return "\"" + JsonEncodedText.Encode(line.Get(rule.Option)!) + "\"";
        }

        string text = line.Get(rule.Option)!;
        foreach ((string word, string json) in rule.Values)
        {
            if (string.Equals(word, text, StringComparison.OrdinalIgnoreCase))
            {
                return json;
            }
        }

        throw new UsageException(
            "The value of --" + rule.Option + (rule.Formats.Length == 1 && s_rules.Count(other => other.Option == rule.Option) > 1 ? " for " + ConvertCommand.NameOf(rule.Formats[0]) : string.Empty)
            + " is one of: " + string.Join(", ", rule.Values.Select(static value => value.Word)) + ".");
    }

    /// <summary>What an option sets.</summary>
    /// <param name="Option">The option.</param>
    /// <param name="Member">The member of the options of the format.</param>
    /// <param name="Formats">The formats that have the member.</param>
    /// <param name="Values">The words and the values as JSON; the word of an option without a value is empty; <see langword="null"/> for any text.</param>
    private sealed record Rule(string Option, string Member, ExportFormat[] Formats, (string Word, string Json)[]? Values);
}
