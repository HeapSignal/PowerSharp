// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conformance.PowerPoint;

/// <summary>
/// Hands decks that tests check to a run in PowerPoint: with a folder in <see cref="FolderVariable"/> the tests write the decks there, and the person or the script that has PowerPoint opens them
/// (<c>docs/testing/manual/powerpoint-acceptance.md</c>). Without the variable nothing is written.
/// </summary>
internal static class PowerPointDecks
{
    /// <summary>The environment variable with the folder that gets the decks.</summary>
    public const string FolderVariable = "POWERSHARP_POWERPOINT_DECKS";

    /// <summary>Writes a deck when the variable names a folder.</summary>
    /// <param name="kind">The subfolder: what the deck checks.</param>
    /// <param name="name">The name of the file with its extension. The characters that separate folders are replaced.</param>
    /// <param name="content">The package.</param>
    public static void Write(string kind, string name, byte[] content)
    {
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder)
        {
            string directory = Directory.CreateDirectory(Path.Combine(folder, kind)).FullName;
            File.WriteAllBytes(Path.Combine(directory, name.Replace('/', '_').Replace('\\', '_')), content);
        }
    }
}
