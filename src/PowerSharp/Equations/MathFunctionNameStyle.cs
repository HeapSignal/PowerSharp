// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Equations;

/// <summary>
/// Declares the names of functions that this library creates upright (<c>m:sty</c> is <c>p</c>), as PowerPoint does for its own. A run without a
/// style is italic for PowerPoint in a function name too: it draws and saves <c>lim</c> as three italic letters.
/// </summary>
internal static class MathFunctionNameStyle
{
    /// <summary>
    /// Declares the runs of a name upright, also when the name has scripts or limits; the scripts and limits themselves stay as they are. A run that
    /// declares a style, an alphabet or normal text is not changed, nor is a single letter, which is a variable such as <c>f</c>.
    /// </summary>
    /// <param name="name">The name of a new function.</param>
    public static void Declare(EquationArgument name)
    {
        foreach (EquationNode node in name.Nodes)
        {
            switch (node)
            {
                case EquationRun run when IsUndeclaredName(run):
                    run.Properties.Style = MathStyle.Plain;
                    break;
                case EquationSubscript script:
                    Declare(script.Base);
                    break;
                case EquationSuperscript script:
                    Declare(script.Base);
                    break;
                case EquationSubSuperscript script:
                    Declare(script.Base);
                    break;
                case EquationLowerLimit limit:
                    Declare(limit.Base);
                    break;
                case EquationUpperLimit limit:
                    Declare(limit.Base);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Gets whether a run is upright as the name of a function: declared so, or of several letters without a style of its own.</summary>
    /// <param name="run">A run of the name.</param>
    /// <returns><see langword="true"/> for a name such as <c>sin</c>.</returns>
    public static bool IsPlainName(EquationRun run)
    {
        MathRunProperties properties = run.DeclaredProperties;
        return properties.NormalText is null && properties.Script is null && (properties.Style is null or MathStyle.Plain);
    }

    private static bool IsUndeclaredName(EquationRun run)
    {
        MathRunProperties properties = run.DeclaredProperties;
        if (properties.NormalText is not null || properties.Script is not null || properties.Style is not null)
        {
            return false;
        }

        int letters = 0;
        foreach (char c in run.Text)
        {
            letters += char.IsLetter(c) ? 1 : 0;
        }

        return letters > 1;
    }
}
