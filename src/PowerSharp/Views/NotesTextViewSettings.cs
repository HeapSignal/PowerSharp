// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The properties of the notes text view (<c>p:notesTextViewPr</c>, <c>CT_NotesTextViewProperties</c> of ECMA-376 part 1
/// section 19.2.2, spec 07 section 4.13, FR-DOM-244, SR-DOM-093): the scale and origin of <see cref="CommonViewSettings"/>,
/// kept for round trips.
/// </summary>
public sealed class NotesTextViewSettings : CommonViewSettings
{
    /// <summary>Initializes properties that declare nothing.</summary>
    public NotesTextViewSettings()
    {
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "NotesTextViewSettings";
}
