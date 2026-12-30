// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Equations;

/// <summary>A construct that the MathML writer could not carry over, reported to the caller of the conversion (spec 19 section 8.1, PS1909).</summary>
/// <param name="code">The diagnostic code, <c>PS1909</c> for lossy conversion.</param>
/// <param name="message">What was left out.</param>
internal readonly struct MathMLWarning(string code, string message)
{
    public string Code { get; } = code;

    public string Message { get; } = message;
}
