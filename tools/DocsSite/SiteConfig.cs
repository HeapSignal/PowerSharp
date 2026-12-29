// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.DocsSite;

internal sealed record SiteSection(string Title, IReadOnlyList<string> Pages);

/// <summary>The contents of the site, <c>docs/site/site.json</c>: what the guides are and in which order.</summary>
internal sealed record SiteConfig(string Title, string Repository, IReadOnlyList<SiteSection> Sections)
{
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web);

    public static SiteConfig Load(string file)
    {
        return JsonSerializer.Deserialize<SiteConfig>(File.ReadAllText(file), s_options) ?? throw new InvalidDataException(file + " is empty.");
    }
}
