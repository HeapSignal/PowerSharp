// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>The names of the options of effects, mostly directions (FR-ANI-172). The same name stands for different numbers in different presets; <see cref="EffectPresets.Resolve"/> gives the number.</summary>
public enum AnimationVariant
{
    /// <summary>No option. Presets that have options take their own default for it.</summary>
    None = 0,

    /// <summary>Across.</summary>
    Across = 1,

    /// <summary>Bottom.</summary>
    Bottom = 2,

    /// <summary>Bottom left.</summary>
    BottomLeft = 3,

    /// <summary>Bottom right.</summary>
    BottomRight = 4,

    /// <summary>Gradual change of the color through the hues, clockwise.</summary>
    GradualAndCycleClockwise = 5,

    /// <summary>Gradual change of the color through the hues, counterclockwise.</summary>
    GradualAndCycleCounterClockwise = 6,

    /// <summary>Down left.</summary>
    DownLeft = 7,

    /// <summary>Down right.</summary>
    DownRight = 8,

    /// <summary>Bold text.</summary>
    FontBold = 9,

    /// <summary>Italic text.</summary>
    FontItalic = 10,

    /// <summary>Underline text.</summary>
    FontUnderline = 11,

    /// <summary>Gradual change of the value.</summary>
    Gradual = 12,

    /// <summary>Horizontal.</summary>
    Horizontal = 13,

    /// <summary>Horizontal in.</summary>
    HorizontalIn = 14,

    /// <summary>Horizontal out.</summary>
    HorizontalOut = 15,

    /// <summary>In.</summary>
    In = 16,

    /// <summary>In bottom.</summary>
    InBottom = 17,

    /// <summary>In center.</summary>
    InCenter = 18,

    /// <summary>In slightly.</summary>
    InSlightly = 19,

    /// <summary>Instant change of the value.</summary>
    Instant = 20,

    /// <summary>Left.</summary>
    Left = 21,

    /// <summary>Out.</summary>
    Out = 22,

    /// <summary>Out bottom.</summary>
    OutBottom = 23,

    /// <summary>Out center.</summary>
    OutCenter = 24,

    /// <summary>Out slightly.</summary>
    OutSlightly = 25,

    /// <summary>Right.</summary>
    Right = 26,

    /// <summary>Top.</summary>
    Top = 27,

    /// <summary>Top left.</summary>
    TopLeft = 28,

    /// <summary>Top right.</summary>
    TopRight = 29,

    /// <summary>Up left.</summary>
    UpLeft = 30,

    /// <summary>Up right.</summary>
    UpRight = 31,

    /// <summary>Vertical.</summary>
    Vertical = 32,

    /// <summary>Vertical in.</summary>
    VerticalIn = 33,

    /// <summary>Vertical out.</summary>
    VerticalOut = 34,

    /// <summary>A wheel with 1 spoke.</summary>
    Wheel1 = 35,

    /// <summary>A wheel with 2 spokes.</summary>
    Wheel2 = 36,

    /// <summary>A wheel with 3 spokes.</summary>
    Wheel3 = 37,

    /// <summary>A wheel with 4 spokes.</summary>
    Wheel4 = 38,

    /// <summary>A wheel with 8 spokes.</summary>
    Wheel8 = 39,

    /// <summary>Up: a 3D model turns as the viewer sees it, around the center of the view.</summary>
    Up = 40,

    /// <summary>Down: a 3D model turns as the viewer sees it, around the center of the view.</summary>
    Down = 41,

    /// <summary>Clockwise: a 3D model turns as the viewer sees it, around the center of the view.</summary>
    Clockwise = 42,

    /// <summary>Counterclockwise: a 3D model turns as the viewer sees it, around the center of the view.</summary>
    Counterclockwise = 43,

    /// <summary>Left, around the center of the 3D model: its own axes turn with it.</summary>
    ObjectLeft = 44,

    /// <summary>Right, around the center of the 3D model.</summary>
    ObjectRight = 45,

    /// <summary>Back, around the center of the 3D model.</summary>
    ObjectBack = 46,

    /// <summary>Front, around the center of the 3D model.</summary>
    ObjectFront = 47,

    /// <summary>Clockwise, around the center of the 3D model.</summary>
    ObjectClockwise = 48,

    /// <summary>Counterclockwise, around the center of the 3D model.</summary>
    ObjectCounterclockwise = 49,
}
