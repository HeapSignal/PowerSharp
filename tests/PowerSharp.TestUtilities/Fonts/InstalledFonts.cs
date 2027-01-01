// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Testing.Fonts;

/// <summary>
/// The fonts of this computer for the tests that compare with PowerPoint: those of the operating system and, where Office for macOS is
/// installed, those that Office keeps in its own programs (Calibri, Cambria Math). Office for Windows installs its fonts into the
/// system, Office for macOS does not, so the library does not see them there.
/// </summary>
/// <remarks>
/// The files are read in place. They are not free to pass on: never copy one into the repository, the corpus or a written file that is
/// kept. Without Office these are the fonts of the system and nothing else. A test that has to give the same on every computer uses
/// <see cref="TestFonts"/>.
/// </remarks>
public static class InstalledFonts
{
    // Each program has the same files; PowerPoint is the one that the pictures come from.
    private static readonly string[] s_programs = ["PowerPoint", "Word", "Excel"];

    private static readonly Lazy<FontOptions> s_options = new(static () => CreateOptions(OfficeFolder(OperatingSystem.IsMacOS() ? "/Applications" : null)));

    private static readonly Lazy<FontProvider> s_provider = new(static () => FontProvider.Create(Options));

    /// <summary>Gets the options: <see cref="FontOptions.Default"/> without Office for macOS, always the same object.</summary>
    public static FontOptions Options => s_options.Value;

    /// <summary>Gets the provider that all tests share. It is safe to use from several threads.</summary>
    public static IFontProvider Provider => s_provider.Value;

    /// <summary>Creates a provider of its own, which the caller disposes.</summary>
    /// <param name="diagnostics">The sink for the diagnostics, or <see langword="null"/>.</param>
    /// <returns>The provider.</returns>
    public static FontProvider CreateProvider(IDiagnosticsSink? diagnostics = null)
    {
        return FontProvider.Create(Options, diagnostics);
    }

    /// <summary>Gets a value indicating whether a family is on this computer under its own name.</summary>
    /// <param name="family">The name of the family.</param>
    /// <returns><see langword="true"/> when text in the family is not drawn with another one.</returns>
    public static bool Has(string family)
    {
        return Provider.Resolve(new FontRequest(family)).Face?.FamilyName == family;
    }

    /// <summary>Gets the folder of the fonts of the first Office program that has one.</summary>
    /// <param name="applications">The folder of the programs, or <see langword="null"/> where Office has no fonts of its own.</param>
    internal static string? OfficeFolder(string? applications)
    {
        return applications is null
            ? null
            : s_programs.Select(program => Path.Combine(applications, $"Microsoft {program}.app", "Contents", "Resources", "DFonts")).FirstOrDefault(Directory.Exists);
    }

    /// <summary>Makes the options for a folder of Office.</summary>
    /// <param name="folder">The folder, or <see langword="null"/> for the fonts of the system alone.</param>
    internal static FontOptions CreateOptions(string? folder)
    {
        return folder is null ? FontOptions.Default : new FontOptions { Sources = new FontSourceSet { Folders = [folder] } };
    }
}
