// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;

namespace PowerSharp.RichText;

/// <content>The 3D slots (spec 11 section 3.3, FR-TXT-029).</content>
public sealed partial class TextBodyProperties
{
    /// <summary>Gets or sets the 3D scene of the text (<c>a:scene3d</c>), or <see langword="null"/> to inherit it.</summary>
    public Scene3D? Scene3D
    {
        get => _extras?.Scene3D;
        set
        {
            if (value is null && _extras?.SceneDetails is not null)
            {
                Store((_extras ?? BodyExtras.None) with { SceneDetails = null });
            }

            Store((_extras ?? BodyExtras.None) with { Scene3D = value });
        }
    }

    /// <summary>Gets or sets the 3D format of the text (<c>a:sp3d</c> or <c>a:flatTx</c>), or <see langword="null"/> to inherit it.</summary>
    public Text3DSpec? Text3D
    {
        get => _extras?.Text3D;
        set
        {
            if (value is not Text3DSpec.Extruded && _extras?.ShapeDetails is not null)
            {
                Store((_extras ?? BodyExtras.None) with { ShapeDetails = null });
            }

            Store((_extras ?? BodyExtras.None) with { Text3D = value });
        }
    }

    // What the file had beyond the records, such as omitted attributes and unknown children; it goes when the member is removed.
    internal ThreeDReadDetails? SceneDetails => _extras?.SceneDetails;

    internal ThreeDReadDetails? ShapeDetails => _extras?.ShapeDetails;

    internal void SetThreeDDetails(ThreeDReadDetails? scene, ThreeDReadDetails? shape)
    {
        Store((_extras ?? BodyExtras.None) with { SceneDetails = scene });
        Store((_extras ?? BodyExtras.None) with { ShapeDetails = shape });
    }
}
