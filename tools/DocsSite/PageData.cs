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
internal sealed record FrontData(string Poster, string PosterText, IReadOnlyList<PickData> Picks, IReadOnlyList<CodeData> Code, IReadOnlyList<SheetData> Sheet, IReadOnlyList<FileData> Files, string Request);

/// <summary>A shape of the first slide, in percent of the slide.</summary>
internal sealed record PickData(string Name, double Left, double Top, double Width, double Height);

/// <summary>Lines of code, and the shape that they make.</summary>
internal sealed record CodeData(string? Shape, string Html);

/// <summary>A slide of the sheet.</summary>
internal sealed record SheetData(string Name, string Guide, string Picture, string PictureText, string Code);

/// <summary>A file of the first slide.</summary>
internal sealed record FileData(string Extension, string Meaning, string Call, long Kilobytes);
