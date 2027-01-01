// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

public abstract partial class MediaShape
{
    /// <summary>
    /// Gets a value indicating whether the media is recorded narration: what <see cref="PowerSharp.Presentation.MediaTimingService"/> says of the timing of the slide, or the narration mark that the
    /// frame has in the file (FR-MED-030).
    /// </summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    public bool IsNarration => Presentation?.MediaTimingService?.IsNarration(this) == true || MediaOriginDetector.IsMarkedNarration(this);

    /// <summary>
    /// Gets where the media comes from. Narration is recorded with the slide show. PowerPoint marks a film in the properties of its frame and a sound only in the timing of the slide, so both marks count.
    /// </summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    public MediaOrigin Origin => IsNarration ? MediaOrigin.SlideRecording : MediaOrigin.Inserted;
}
