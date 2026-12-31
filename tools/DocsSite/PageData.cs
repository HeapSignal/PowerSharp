// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.DocsSite;

/// <summary>A page as the Angular app of apps/docs reads it (src/app/content.ts has the same names). Addresses begin at the root of the site and end with a slash.</summary>
/// <param name="Path">The address of the page.</param>
/// <param name="Title">The title of the window, without the name of the site.</param>
/// <param name="Description">A sentence for search engines.</param>
/// <param name="Area">Which entry of the header is current: guides, api, codes or none.</param>
/// <param name="Heading">The first heading.</param>
/// <param name="Html">What comes after the first heading.</param>
internal sealed record PageData(string Path, string Title, string Description, string Area, string Heading, string Html)
{
    /// <summary>What stands above the heading.</summary>
    public string? Where { get; init; }

    /// <summary>The file of content/lists with the pages beside this one. A page without it has the whole width.</summary>
    public string? List { get; init; }

    /// <summary>The headings of the list "On this page".</summary>
    public IReadOnlyList<LinkData> OnPage { get; init; } = [];

    public LinkData? Previous { get; init; }

    public LinkData? Next { get; init; }

    /// <summary>Where the source of the page can be changed.</summary>
    public string? Edit { get; init; }
}

/// <summary>A link: an address, or a place on the page.</summary>
internal sealed record LinkData(string To, string Text);

/// <summary>The pages beside a page.</summary>
internal sealed record ListData(string Label, IReadOnlyList<ListGroup> Groups);

/// <summary>A part of <see cref="ListData"/> that can be folded.</summary>
internal sealed record ListGroup(string Title, IReadOnlyList<LinkData> Links);

/// <summary>What the first page shows of the slides and files that were made for it.</summary>
/// <param name="Game">What the first slide of the game shows.</param>
internal sealed record FrontData(HouseData House, MixData Mix, string Game, IReadOnlyList<PickData> Picks, IReadOnlyList<CodeData> Code, IReadOnlyList<SheetData> Sheet, IReadOnlyList<FileData> Files, string Request);

/// <summary>The slides of a day, which are drawn as <c>slides/house/0.svg</c> and so on.</summary>
internal sealed record HouseData(IReadOnlyList<string> Times, string Picture, IReadOnlyList<StoryData> Stories);

/// <summary>What happens at a place, in percent of the slide, from one slide to another.</summary>
internal sealed record StoryData(string Name, double Left, double Top, double Width, double Height, int From, int To, string Text);

/// <summary>The words that somebody can choose, and what each slide shows: the looks change first, then the tellers. The slides are <c>slides/mix/topic-teller-look.svg</c>.</summary>
internal sealed record MixData(IReadOnlyList<ChoiceData> Topics, IReadOnlyList<ChoiceData> Tellers, IReadOnlyList<ChoiceData> Looks, IReadOnlyList<string> Pictures);

/// <summary>A word of the sentence.</summary>
internal sealed record ChoiceData(string Id, string Name);

/// <summary>A shape of the first slide, in percent of the slide.</summary>
internal sealed record PickData(string Name, double Left, double Top, double Width, double Height);

/// <summary>Lines of code, and the shape that they make.</summary>
internal sealed record CodeData(string? Shape, string Html);

/// <summary>A slide of the sheet.</summary>
internal sealed record SheetData(string Name, string Guide, string Picture, string PictureText, string Code);

/// <summary>A file of the first slide.</summary>
internal sealed record FileData(string Extension, string Meaning, string Call, long Kilobytes);

/// <summary>A page of the playground.</summary>
/// <param name="Kind"><c>code</c> or <c>operations</c>.</param>
/// <param name="Megabytes">How much the visitor downloads before the first run.</param>
/// <param name="Other">The other page of the playground.</param>
internal sealed record PlayData(string Path, string Title, string Description, string Heading, string Kind, int Megabytes, IReadOnlyList<ExampleData> Examples, LinkData Other);

/// <summary>An example of the playground, and the slide that came of it while the site was built.</summary>
/// <param name="Text">The text, or nothing when it is in a file of its own.</param>
/// <param name="Source">The address of that file.</param>
/// <param name="HasTwin">Whether the other page has the example too, under the same id.</param>
internal sealed record ExampleData(string Id, string Name, string About, string Kind, string Text, string? Source, string Picture, string PictureText, string Group, string? Show, LinkData Guide, string? Deck, bool HasTwin);
