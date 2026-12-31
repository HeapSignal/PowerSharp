// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Contracts;

/// <summary>The descriptions in the schema of a <see cref="DeckOutline"/>, which a model reads before it writes one.</summary>
internal static class DeckOutlineSchema
{
    /// <summary>Adds the descriptions of the schema.</summary>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe<DeckOutline>("theme", "The name of a built-in theme. There is one, PowerSharp, which a deck without a template has anyway. Change colors and fonts afterwards with setThemeColors and setThemeFonts."),
                Describe<DeckOutline>("template", "The deck whose masters and layouts are used."),
                Describe<DeckOutline>("slides", "The slides in no section; they come first."),
                Describe<OutlineSlide>("kind", "What the slide is for. title, section, quote and closing show title and subtitle or body; bullets shows bullets or body; twoColumn and comparison show left and right; picture shows image, chart shows chart and table shows table."),
                Describe<OutlineSlide>("layout", "The name of a layout; the best one by default."),
                Describe<OutlineSlide>("body", "Text in Markdown: paragraphs, bold, italic, code, links and lists."),
                Describe<OutlineSlide>("notes", "The speaker notes."),
                Describe<OutlineImage>("source", "The picture itself, as data:image/png;base64,... for example, or the ref of an image of the template. A path or a URL works only where the host reads them."),
                Describe<OutlineImage>("altText", "What the picture shows, for people who do not see it."),
                Describe<OutlineTable>("rows", "The rows, each with the text of its cells."),
                Describe<OutlineSeries>("values", "One value for each category; null leaves a gap."),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string description)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": \"" + description + "\" }");
    }
}
