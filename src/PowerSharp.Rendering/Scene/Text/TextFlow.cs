// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The scopes around the paragraphs and runs of a text while its lines are drawn: structure elements (FR-SCN-404) outside, element markers
/// (FR-SCN-501) inside. They draw nothing and change nothing of the order in which the text is drawn.
/// </summary>
internal sealed class TextFlow : IDisposable
{
    private readonly DisplayListBuilder _builder;
    private readonly TextElementMarkers? _markers;
    private readonly TextStructureTagger? _tags;
    private readonly int _depth;
    private int _paragraph = -1;
    private int? _markerDepth;

    private TextFlow(DisplayListBuilder builder, TextElementMarkers? markers, TextStructureTagger? tags)
    {
        _builder = builder;
        _markers = markers;
        _tags = tags;
        _depth = builder.ScopeDepth;
    }

    /// <summary>Gets the scopes of a text. Texts of an element without markers and tags, such as those of a chart, share an object, as they open no scopes.</summary>
    internal static TextFlow Of(ElementContext element, SceneText text)
    {
        TextElementMarkers? markers = element.Page.Options.ElementMarkers >= ElementMarkerLevel.Paragraph ? TextElementMarkers.Of(text.Body, element.Page.Options) : null;
        var tags = TextStructureTagger.Of(element, text);
        return markers is null && tags is null ? element.PlainText ??= new TextFlow(element.Builder, null, null) : new TextFlow(element.Builder, markers, tags);
    }

    /// <summary>Gets the markers when a line is drawn run by run or in finer parts, or <see langword="null"/>.</summary>
    internal TextElementMarkers? UnitMarkers => _markers is { Units: not null } ? _markers : null;

    /// <summary>Gets a value indicating whether the text is a part of the structure of the document.</summary>
    internal bool IsTagged => _tags is not null;

    /// <summary>Gets a value indicating whether the paragraph of the line is a part of the structure: it shows more than white space.</summary>
    internal bool HasElement => _tags is { IsInArtifact: false };

    /// <summary>Gets a value indicating whether the paragraphs of the text share one element, so that a space has to stand between them.</summary>
    internal bool JoinsParagraphs => _tags is { JoinsParagraphs: true };

    private bool AwaitsLabel => _tags is { AwaitsLabel: true };

    /// <summary>Goes to the paragraph of a line.</summary>
    internal void Enter(int paragraph)
    {
        if (paragraph == _paragraph)
        {
            return;
        }

        CloseMarker();
        _paragraph = paragraph;
        _tags?.Enter(paragraph);
        if (!AwaitsLabel)
        {
            OpenMarker();
        }
    }

    /// <summary>Opens what is around the highlights of a line. Those of the first line of a list item are drawn before its label and are no part of the item.</summary>
    internal EmissionScope OpenHighlights()
    {
        var scope = EmissionScope.Open(_builder);
        if (AwaitsLabel)
        {
            _tags!.OpenHighlights();
            MarkParagraph();
        }

        return scope;
    }

    /// <summary>Opens what is around the bullet or the number of a paragraph.</summary>
    internal EmissionScope OpenLabel()
    {
        var scope = EmissionScope.Open(_builder);
        if (AwaitsLabel)
        {
            _tags!.OpenLabel();
            MarkParagraph();
        }

        return scope;
    }

    /// <summary>Starts the text of a line, after its label.</summary>
    internal void BeginText()
    {
        if (AwaitsLabel)
        {
            _tags!.OpenBody();
            OpenMarker();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_markers is not null || _tags is not null)
        {
            _builder.CloseScopesTo(_depth);
        }
    }

    private void OpenMarker()
    {
        if (_markers is not null)
        {
            _markerDepth = _builder.ScopeDepth;
            MarkParagraph();
        }
    }

    private void CloseMarker()
    {
        if (_markerDepth is { } depth)
        {
            _builder.CloseScopesTo(depth);
            _markerDepth = null;
        }
    }

    private void MarkParagraph()
    {
        if (_markers is not null)
        {
            _builder.BeginElement(_markers.GetParagraph(_paragraph));
        }
    }
}
