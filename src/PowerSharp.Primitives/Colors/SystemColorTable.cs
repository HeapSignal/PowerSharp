// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The built-in RGB values of the 30 system colors (spec 04 section 6.11): the default Windows 10 values that PowerPoint
/// typically records in <c>lastClr</c>. There is no standard table; this one is PowerSharp's definition, and
/// <see cref="SystemColorPolicy.Overrides"/> replaces entries of it. Nothing here reads the operating system (FR-CORE-194).
/// </summary>
internal static class SystemColorTable
{
    /// <summary>Gets the built-in value of a system color.</summary>
    /// <param name="color">The system color.</param>
    /// <param name="value">The value, or black when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> for <see cref="WindowsColor.Unknown"/> and for a value that is not a defined member.</returns>
    internal static bool TryGetRgb(WindowsColor color, out Rgb24 value)
    {
        int packed = color switch
        {
            WindowsColor.ScrollBar => 0xC8C8C8,
            WindowsColor.Background => 0x000000,
            WindowsColor.ActiveCaption => 0x99B4D1,
            WindowsColor.InactiveCaption => 0xBFCDDB,
            WindowsColor.Menu => 0xF0F0F0,
            WindowsColor.Window => 0xFFFFFF,
            WindowsColor.WindowFrame => 0x646464,
            WindowsColor.MenuText => 0x000000,
            WindowsColor.WindowText => 0x000000,
            WindowsColor.CaptionText => 0x000000,
            WindowsColor.ActiveBorder => 0xB4B4B4,
            WindowsColor.InactiveBorder => 0xF4F7FC,
            WindowsColor.AppWorkspace => 0xABABAB,
            WindowsColor.Highlight => 0x0078D7,
            WindowsColor.MarkText => 0xFFFFFF,
            WindowsColor.ButtonFace => 0xF0F0F0,
            WindowsColor.ButtonShadow => 0xA0A0A0,
            WindowsColor.GrayText => 0x6D6D6D,
            WindowsColor.ButtonText => 0x000000,
            WindowsColor.InactiveCaptionText => 0x000000,
            WindowsColor.ButtonHighlight => 0xFFFFFF,
            WindowsColor.ThreeDDarkShadow => 0x696969,
            WindowsColor.ThreeDLight => 0xE3E3E3,
            WindowsColor.InfoText => 0x000000,
            WindowsColor.InfoBackground => 0xFFFFE1,
            WindowsColor.HotLight => 0x0066CC,
            WindowsColor.GradientActiveCaption => 0xB9D1EA,
            WindowsColor.GradientInactiveCaption => 0xD7E4F2,
            WindowsColor.MenuHighlight => 0x3399FF,
            WindowsColor.MenuBar => 0xF0F0F0,
            _ => -1,
        };

        if (packed < 0)
        {
            value = default;
            return false;
        }

        value = new Rgb24((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed);
        return true;
    }
}
