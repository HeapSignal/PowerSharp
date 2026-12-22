// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Scene;

/// <summary>Which inherited content a slide or layout page shows (<c>showMasterSp</c>, FR-SCN-041, FR-SCN-045).</summary>
/// <param name="ShowsMaster">Whether the shapes of the master are drawn.</param>
/// <param name="ShowsLayout">Whether the shapes of the layout are drawn below those of the slide.</param>
internal readonly record struct MasterContentVisibility(bool ShowsMaster, bool ShowsLayout)
{
    internal static MasterContentVisibility Of(Slide slide)
    {
        // A layout that hides the master hides it on its slides too; a slide that hides it also hides the layout.
        return new MasterContentVisibility(slide.DrawsMasterShapes && slide.Layout?.DrawsMasterShapes != false, slide.DrawsMasterShapes);
    }

    internal static MasterContentVisibility Of(SlideLayout layout)
    {
        return new MasterContentVisibility(layout.DrawsMasterShapes, ShowsLayout: false);
    }
}
