// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads the iteration attributes of <c>dgm:presOf</c>, <c>dgm:forEach</c> and <c>dgm:if</c> (SR-SMA-056).</summary>
internal static class IterationReader
{
    /// <summary>Reads the attributes of the element the reader is on.</summary>
    public static Iteration Read(DefinitionElementReader element)
    {
        (string? Axis, string? PointType, string? HideLastTransition, string? Start, string? Count, string? Step) written =
            (element.Text("axis"), element.Text("ptType"), element.Text("hideLastTrans"), element.Text("st"), element.Text("cnt"), element.Text("step"));
        if (element.Iterations.TryGetValue(written, out Iteration known))
        {
            return known;
        }

        int kept = element.Raw.Count;
        var iteration = Iteration.Parse(written.Axis, written.PointType, written.HideLastTransition, written.Start, written.Count, written.Step, element.Raw);
        if (element.Raw.Count == kept)
        {
            // A value that goes to the raw values of its element is read again for the next one.
            element.Iterations.Add(written, iteration);
        }

        return iteration;
    }
}
