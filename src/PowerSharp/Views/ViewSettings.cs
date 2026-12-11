// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The view properties of a presentation: the view the editor was last in and the settings of each view (the view properties
/// part, <c>p:viewPr</c> of ECMA-376 part 1 section 19.2.2, spec 07 section 4.13, FR-DOM-240, SR-DOM-090, SR-DOM-094). The
/// presentation creates them and exposes them as <see cref="Presentation.ViewSettings"/>.
/// </summary>
/// <remarks>
/// <para>
/// The settings are nullable declared values with <c>Effective…</c> counterparts for the schema defaults (AP3). Each view's
/// properties are a node that is <see langword="null"/> when the file declares none; assign a new instance to declare them.
/// Assigning a node that another owner holds throws <see cref="InvalidOperationException"/>.
/// </para>
/// <para>The drawing guides of the slide and notes views are <see cref="CommonSlideViewSettings.Guides"/>.</para>
/// </remarks>
public sealed class ViewSettings : ModelNode
{
    private EditorView _lastView;
    private bool? _showComments;
    private NormalViewSettings? _normal;
    private CommonSlideViewSettings? _slide;
    private CommonSlideViewSettings? _notes;
    private OutlineViewSettings? _outline;
    private NotesTextViewSettings? _notesText;
    private SorterViewSettings? _sorter;
    private Size2D? _gridSpacing;

    /// <summary>Initializes view properties that declare nothing. The presentation creates them.</summary>
    internal ViewSettings()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>lastView</c>: the view the presentation was in when it was last saved.
    /// <see cref="EditorView.NotDefined"/> when undeclared; the schema default is <see cref="EditorView.Slide"/>
    /// (<see cref="EffectiveLastView"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="EditorView"/>.</exception>
    public EditorView LastView
    {
        get => _lastView;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _lastView, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>showComments</c>: whether the editor shows the comments. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowComments
    {
        get => _showComments;
        set => ModelProperty.Set(this, ref _showComments, value);
    }

    /// <summary>Gets or sets the properties of the normal view, or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public NormalViewSettings? Normal
    {
        get => _normal;
        set => SetChild(ref _normal, value);
    }

    /// <summary>Gets or sets the properties of the slide view (<c>p:slideViewPr</c>), or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public CommonSlideViewSettings? Slide
    {
        get => _slide;
        set => SetChild(ref _slide, value);
    }

    /// <summary>Gets or sets the properties of the notes page view (<c>p:notesViewPr</c>), or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public CommonSlideViewSettings? Notes
    {
        get => _notes;
        set => SetChild(ref _notes, value);
    }

    /// <summary>Gets or sets the properties of the outline view, or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="ArgumentException">An entry of the collapse list refers to a slide that is not a slide of the presentation. Nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public OutlineViewSettings? Outline
    {
        get => _outline;
        set
        {
            if (value is not null && Presentation is { } presentation)
            {
                value.ThrowIfEntriesNotIn(presentation);
            }

            SetChild(ref _outline, value);
        }
    }

    /// <summary>Gets or sets the properties of the notes text view, or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public NotesTextViewSettings? NotesText
    {
        get => _notesText;
        set => SetChild(ref _notesText, value);
    }

    /// <summary>Gets or sets the properties of the slide sorter view, or <see langword="null"/> when the file declares none.</summary>
    /// <exception cref="InvalidOperationException">The node is owned elsewhere. Nothing changes.</exception>
    public SorterViewSettings? Sorter
    {
        get => _sorter;
        set => SetChild(ref _sorter, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>p:gridSpacing</c>: the distance between the lines of the drawing grid.
    /// <see langword="null"/> when undeclared.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An extent is negative or more than 27,273,042,316,900 EMU (<c>ST_PositiveCoordinate</c>).</exception>
    public Size2D? GridSpacing
    {
        get => _gridSpacing;
        set
        {
            if (value is { } spacing && (!spacing.IsNonNegative || spacing.Width > Length.MaxCoordinate || spacing.Height > Length.MaxCoordinate))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The grid spacing must be between 0 and 27273042316900 EMU in both directions.");
            }

            ModelProperty.Set(this, ref _gridSpacing, value);
        }
    }

    /// <summary>Gets <see cref="LastView"/>, or <see cref="EditorView.Slide"/> when it is undeclared.</summary>
    public EditorView EffectiveLastView => _lastView == EditorView.NotDefined ? EditorView.Slide : _lastView;

    /// <summary>Gets <see cref="ShowComments"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowComments => _showComments ?? true;

    /// <inheritdoc/>
    internal override string DiagnosticName => "ViewSettings";
}
