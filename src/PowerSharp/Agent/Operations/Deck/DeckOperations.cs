// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Serialization;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>What happens to the content when the slide size changes, as the token of <see cref="SlideSizeScaling"/>.</summary>
[JsonConverter(typeof(SlideScalingConverter))]
public enum SlideScaling
{
    /// <summary>Shapes keep their position and size.</summary>
    None,

    /// <summary>Everything is scaled so that it stays on the slide.</summary>
    EnsureFit,

    /// <summary>Everything is scaled so that it fills the slide; parts may leave it.</summary>
    Maximize,
}

/// <summary>Writes <see cref="SlideScaling"/> as its camel-case name.</summary>
internal sealed class SlideScalingConverter() : EnumNameConverter<SlideScaling>(JsonNamingPolicy.CamelCase);

/// <summary>Writes <see cref="SlideSizePreset"/> as the token of a DeckView.</summary>
internal sealed class SlideSizePresetConverter() : EnumNameConverter<SlideSizePreset>(JsonNamingPolicy.CamelCase);

/// <summary>Writes <see cref="PageOrientation"/> as its camel-case name.</summary>
internal sealed class SlideOrientationConverter() : EnumNameConverter<PageOrientation>(JsonNamingPolicy.CamelCase);

/// <summary>Sets the slide size (<c>setSlideSize</c>, FR-DOM-402); the same as <see cref="Presentation.SetSlideSize"/>. Exactly one of preset, and width with height, is given.</summary>
public sealed record SetSlideSizeOperation() : DeckOperation("setSlideSize")
{
    /// <summary>Gets the preset size.</summary>
    [JsonConverter(typeof(SlideSizePresetConverter))]
    public SlideSizePreset? Preset { get; init; }

    /// <summary>Gets the width, 1 to 56 inches.</summary>
    public LengthJson? Width { get; init; }

    /// <summary>Gets the height, 1 to 56 inches.</summary>
    public LengthJson? Height { get; init; }

    /// <summary>Gets the orientation; width and height change places when they do not have it. Landscape is the default of a preset.</summary>
    [JsonConverter(typeof(SlideOrientationConverter))]
    public PageOrientation? Orientation { get; init; }

    /// <summary>Gets what happens to the content; <see cref="SlideScaling.None"/> by default.</summary>
    public SlideScaling? Scaling { get; init; }
}

/// <summary>Sets the number of the first slide (<c>setFirstSlideNumber</c>, FR-DOM-402); the same as <see cref="Presentation.FirstSlideNumber"/>.</summary>
public sealed record SetFirstSlideNumberOperation() : DeckOperation("setFirstSlideNumber")
{
    /// <summary>Gets the number, 0 to 9999.</summary>
    public required int Value { get; init; }
}

/// <summary>Changes settings that are saved with the presentation (<c>setPresentationSettings</c>, FR-DOM-402); the same as the properties of <see cref="PresentationSettings"/>. Members that are left out stay.</summary>
public sealed record SetPresentationSettingsOperation() : DeckOperation("setPresentationSettings")
{
    /// <summary>Gets a value indicating whether the presentation reads from right to left.</summary>
    public bool? Rtl { get; init; }

    /// <summary>Gets a value indicating whether personal information is removed on save.</summary>
    public bool? RemovePersonalInfoOnSave { get; init; }

    /// <summary>Gets a value indicating whether TrueType fonts are embedded on save.</summary>
    public bool? EmbedTrueTypeFonts { get; init; }

    /// <summary>Gets a value indicating whether embedded fonts hold only the characters in use.</summary>
    public bool? SaveSubsetFonts { get; init; }

    /// <summary>Gets a value indicating whether pictures are compressed on save.</summary>
    public bool? AutoCompressPictures { get; init; }

    /// <summary>Gets a value indicating whether title slides show the footer, date and slide number.</summary>
    public bool? ShowSpecialPlaceholdersOnTitleSlide { get; init; }

    /// <summary>Gets the size of the notes pages and handouts. Their content is not scaled.</summary>
    public NotesSizeJson? NotesSize { get; init; }

    /// <summary>Gets what the editor prints; a member that is left out stays.</summary>
    public PrintSettingsJson? Print { get; init; }

    /// <summary>Gets the settings of a photo album; a member that is left out stays.</summary>
    public PhotoAlbumJson? PhotoAlbum { get; init; }

    /// <summary>Gets the characters that may not begin or end a line in one language; a member that is left out stays.</summary>
    public KinsokuJson? Kinsoku { get; init; }

    /// <summary>Gets the settings to remove before the others are set.</summary>
    public IReadOnlyList<RemovableSetting>? Remove { get; init; }
}

/// <summary>A setting of a presentation that <c>setPresentationSettings</c> can remove.</summary>
[JsonConverter(typeof(RemovableSettingConverter))]
public enum RemovableSetting
{
    /// <summary>The photo album settings; the presentation is an ordinary one then.</summary>
    PhotoAlbum,

    /// <summary>The line-break characters; the usual ones of each language apply then.</summary>
    Kinsoku,
}

/// <summary>Writes <see cref="RemovableSetting"/> as its camel-case name.</summary>
internal sealed class RemovableSettingConverter() : EnumNameConverter<RemovableSetting>(JsonNamingPolicy.CamelCase);

/// <summary>The size of notes pages and handouts.</summary>
public sealed record NotesSizeJson
{
    /// <summary>Gets the width, more than 0 and at most 56 inches.</summary>
    public required LengthJson Width { get; init; }

    /// <summary>Gets the height, more than 0 and at most 56 inches.</summary>
    public required LengthJson Height { get; init; }
}

/// <summary>What the editor prints, with the names that a <c>DeckView</c> has.</summary>
public sealed record PrintSettingsJson
{
    /// <summary>Gets what is printed: slides, handouts with a number of slides for each page, notes or the outline.</summary>
    [JsonConverter(typeof(PrintWhatConverter))]
    public PrintWhat? What { get; init; }

    /// <summary>Gets the colors of the print.</summary>
    [JsonConverter(typeof(PrintColorModeConverter))]
    public PrintColorMode? ColorMode { get; init; }

    /// <summary>Gets whether hidden slides are printed.</summary>
    public bool? HiddenSlides { get; init; }

    /// <summary>Gets whether the slides are scaled to the paper.</summary>
    public bool? ScaleToFitPaper { get; init; }

    /// <summary>Gets whether a frame is printed around each slide.</summary>
    public bool? FrameSlides { get; init; }
}

internal sealed class PrintWhatConverter() : EnumNameConverter<PrintWhat>(JsonNamingPolicy.CamelCase);

internal sealed class PrintColorModeConverter() : EnumNameConverter<PrintColorMode>(JsonNamingPolicy.CamelCase);

/// <summary>The settings of a photo album, with the names that a <c>DeckView</c> has.</summary>
public sealed record PhotoAlbumJson
{
    /// <summary>Gets whether the pictures are black and white.</summary>
    public bool? BlackAndWhite { get; init; }

    /// <summary>Gets whether captions stand below the pictures.</summary>
    public bool? ShowCaptions { get; init; }

    /// <summary>Gets how many pictures a slide has.</summary>
    [JsonConverter(typeof(PhotoAlbumLayoutConverter))]
    public PhotoAlbumLayout? Layout { get; init; }

    /// <summary>Gets the shape of the frames.</summary>
    [JsonConverter(typeof(PhotoAlbumFrameShapeConverter))]
    public PhotoAlbumFrameShape? FrameShape { get; init; }
}

internal sealed class PhotoAlbumLayoutConverter() : EnumNameConverter<PhotoAlbumLayout>(JsonNamingPolicy.CamelCase);

internal sealed class PhotoAlbumFrameShapeConverter() : EnumNameConverter<PhotoAlbumFrameShape>(JsonNamingPolicy.CamelCase);

/// <summary>The characters that may not begin or end a line in the text of one language (kinsoku).</summary>
public sealed record KinsokuJson
{
    /// <summary>Gets the language, such as <c>ja-JP</c>. Required unless the presentation has one; without it no text uses the characters.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the characters that may not begin a line.</summary>
    public string? InvalidLineStartChars { get; init; }

    /// <summary>Gets the characters that may not end a line.</summary>
    public string? InvalidLineEndChars { get; init; }
}

/// <summary>Validates and applies the operations on the size, numbering and settings of the deck.</summary>
internal static class DeckOperations
{
    private const string SlideSizeSpecInvalid = "PSA0704";

    private static readonly Length s_minSize = new(914_400);
    private static readonly Length s_maxSize = new(51_206_400);
    private static readonly Length s_minNotesSize = new(1);

    /// <summary>Checks <c>setSlideSize</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateSize(SetSlideSizeOperation operation, ValidationContext context)
    {
        bool isPreset = operation.Preset is not null;
        bool isCustom = operation.Width is not null && operation.Height is not null;
        if (operation.Preset == SlideSizePreset.Custom || isPreset == isCustom || (isPreset && (operation.Width ?? operation.Height) is not null))
        {
            context.Report(
                SlideSizeSpecInvalid,
                isPreset ? "/preset" : string.Empty,
                PsaCodes.Format(SlideSizeSpecInvalid, null),
                ElementRef.Deck.ToString(),
                ["preset", "width and height"],
                null,
                "Give preset, such as widescreen, or both width and height, such as 13.333in and 7.5in.");
            return;
        }

        CheckSide(operation.Width, context, "/width");
        CheckSide(operation.Height, context, "/height");
    }

    /// <summary>Applies <c>setSlideSize</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplySize(SetSlideSizeOperation operation, ApplyContext context)
    {
        DeckSize size;
        if (operation.Preset is { } preset)
        {
            size = DeckSize.FromPreset(preset, operation.Orientation ?? PageOrientation.Landscape);
        }
        else
        {
            size = new DeckSize(operation.Width!.Resolve(default), operation.Height!.Resolve(default));
            if (operation.Orientation is { } orientation && size.Width != size.Height && size.Orientation != orientation)
            {
                size = new DeckSize(size.Height, size.Width);
            }
        }

        context.ReportChanging(ElementRef.Deck);
        context.Presentation.SetSlideSize(size, operation.Scaling switch
        {
            SlideScaling.EnsureFit => SlideSizeScaling.EnsureFit,
            SlideScaling.Maximize => SlideSizeScaling.Maximize,
            _ => SlideSizeScaling.DoNotScale,
        });
        context.ReportChanged(ElementRef.Deck);
    }

    /// <summary>Checks <c>setFirstSlideNumber</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateNumber(SetFirstSlideNumberOperation operation, ValidationContext context)
    {
        _ = context.CheckRange<int>(operation.Value, 0, 9999, "/value");
    }

    /// <summary>Applies <c>setFirstSlideNumber</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplyNumber(SetFirstSlideNumberOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        context.Presentation.FirstSlideNumber = operation.Value;
        context.ReportChanged(ElementRef.Deck);
    }

    /// <summary>Checks <c>setPresentationSettings</c>: the notes size, and the language and characters of the line breaks.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ValidateSettings(SetPresentationSettingsOperation operation, ValidationContext context)
    {
        if (operation.NotesSize is { } size)
        {
            CheckNotesSide(size.Width, context, "/notesSize/width");
            CheckNotesSide(size.Height, context, "/notesSize/height");
        }

        if (operation.Kinsoku is not { } kinsoku)
        {
            return;
        }

        string? present = operation.Remove?.Contains(RemovableSetting.Kinsoku) == true ? null : context.Presentation.Kinsoku?.Language;
        string language = kinsoku.Language ?? present ?? string.Empty;
        if (!LanguageTag.IsWellFormed(language))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/kinsoku/language", "The characters need the language whose text they are for.", null, ["a BCP 47 language tag such as ja-JP"],
                language.Length == 0 ? "no language" : MessageText.Sanitize(language), "Give the language of the text, such as ja-JP, zh-CN or ko-KR.");
        }

        CheckLineCharacters(context, kinsoku.InvalidLineStartChars, "/kinsoku/invalidLineStartChars");
        CheckLineCharacters(context, kinsoku.InvalidLineEndChars, "/kinsoku/invalidLineEndChars");
    }

    /// <summary>Applies <c>setPresentationSettings</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void ApplySettings(SetPresentationSettingsOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        PresentationSettings settings = context.Presentation.Settings;
        settings.RightToLeft = operation.Rtl ?? settings.RightToLeft;
        settings.RemovePersonalInfoOnSave = operation.RemovePersonalInfoOnSave ?? settings.RemovePersonalInfoOnSave;
        settings.EmbedTrueTypeFonts = operation.EmbedTrueTypeFonts ?? settings.EmbedTrueTypeFonts;
        settings.SaveSubsetFonts = operation.SaveSubsetFonts ?? settings.SaveSubsetFonts;
        settings.AutoCompressPictures = operation.AutoCompressPictures ?? settings.AutoCompressPictures;
        settings.ShowSpecialPlaceholdersOnTitleSlide = operation.ShowSpecialPlaceholdersOnTitleSlide ?? settings.ShowSpecialPlaceholdersOnTitleSlide;
        if (operation.NotesSize is { } size)
        {
            context.Presentation.NotesSize = new Size2D(size.Width.Resolve(default), size.Height.Resolve(default));
        }

        foreach (RemovableSetting setting in operation.Remove ?? [])
        {
            if (setting == RemovableSetting.Kinsoku)
            {
                context.Presentation.Kinsoku = null;
            }
            else
            {
                context.Presentation.PhotoAlbum = null;
            }
        }

        if (operation.Print is { } given)
        {
            PrintSettings print = context.Presentation.Print;
            print.What = given.What ?? print.What;
            print.ColorMode = given.ColorMode ?? print.ColorMode;
            print.PrintHiddenSlides = given.HiddenSlides ?? print.PrintHiddenSlides;
            print.ScaleToFitPaper = given.ScaleToFitPaper ?? print.ScaleToFitPaper;
            print.FrameSlides = given.FrameSlides ?? print.FrameSlides;
        }

        if (operation.PhotoAlbum is { } photos)
        {
            PhotoAlbumSettings album = context.Presentation.PhotoAlbum ??= new PhotoAlbumSettings();
            album.BlackAndWhite = photos.BlackAndWhite ?? album.BlackAndWhite;
            album.ShowCaptions = photos.ShowCaptions ?? album.ShowCaptions;
            album.Layout = photos.Layout ?? album.Layout;
            album.FrameShape = photos.FrameShape ?? album.FrameShape;
        }

        if (operation.Kinsoku is { } characters)
        {
            KinsokuSettings kinsoku = context.Presentation.Kinsoku ??= new KinsokuSettings();
            kinsoku.Language = characters.Language ?? kinsoku.Language;
            kinsoku.InvalidLineStartChars = characters.InvalidLineStartChars ?? kinsoku.InvalidLineStartChars;
            kinsoku.InvalidLineEndChars = characters.InvalidLineEndChars ?? kinsoku.InvalidLineEndChars;
        }

        context.ReportChanged(ElementRef.Deck);
    }

    private static void CheckNotesSide(LengthJson side, ValidationContext context, string pointer)
    {
        if (side.TryResolve(context, pointer, null, out Length length))
        {
            _ = context.CheckRange(length, s_minNotesSize, s_maxSize, pointer);
        }
    }

    private static void CheckLineCharacters(ValidationContext context, string? characters, string pointer)
    {
        if (characters is not null)
        {
            _ = Text.TextOperationErrors.CheckCharacters(context, characters, pointer, oneParagraph: true);
        }
    }

    /// <summary>Checks one side of a slide size, which may be missing.</summary>
    /// <param name="side">The side.</param>
    /// <param name="context">The context.</param>
    /// <param name="pointer">The relative pointer of the side.</param>
    internal static void CheckSide(LengthJson? side, ValidationContext context, string pointer)
    {
        if (side is not null && side.TryResolve(context, pointer, null, out Length length))
        {
            _ = context.CheckRange(length, s_minSize, s_maxSize, pointer);
        }
    }
}
