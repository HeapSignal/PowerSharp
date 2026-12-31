// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The <c>formatText</c> operation (spec 11 section 12.3).</summary>
public sealed record FormatTextOperation() : DeckOperation("formatText")
{
    /// <summary>Gets one target: a text, paragraph, run or range ref.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the targets, at most 1,000.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the formatting to set and to remove.</summary>
    public required RunFormatJson Format { get; init; }

    /// <summary>Gets whether runs of equal formatting are joined in the changed paragraphs; true by default.</summary>
    public bool? Normalize { get; init; }

    /// <summary>Gets the text that the single target must hold.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class FormatTextOperations
{
    public static void Validate(FormatTextOperation operation, ValidationContext context)
    {
        operation.Format.Validate(context, "/format");
        foreach ((string target, string pointer) in TextTargets.List(context, operation.Target, operation.Targets, operation.ExpectText) ?? [])
        {
            if (TextTargets.TryText(context, target, pointer, out TextRefTarget? text))
            {
                _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, pointer);
                _ = TextTargets.CheckExpectText(context, operation.ExpectText, text, target);
                operation.Format.CheckEffects(context, PropertiesIn(text), pointer, target);
            }
        }
    }

    // The run properties of what lies in a target, also in part.
    private static IEnumerable<RunProperties?> PropertiesIn(TextRefTarget text)
    {
        int offset = 0;
        foreach (Paragraph paragraph in text.Range.Paragraph is { } own ? [own] : text.Body!.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                if (offset < text.Range.Start + text.Range.Length && offset + item.AgentLength > text.Range.Start)
                {
                    yield return RunSplitter.PropertiesOf(item);
                }

                offset += item.AgentLength;
            }

            // The separator of paragraphs.
            offset++;
        }
    }

    public static void Apply(FormatTextOperation operation, ApplyContext context)
    {
        foreach (string target in TextTargets.List(operation.Target, operation.Targets))
        {
            TextRefTarget text = TextTargets.Text(context, target);
            ElementRef changed = text.Range.ToRef();
            operation.Format.ApplyTo(TextTargets.RangeOf(text), context);
            if (operation.Normalize ?? true)
            {
                _ = RunNormalizer.Normalize(text.Paragraph is { } paragraph ? [paragraph] : text.Body!.Paragraphs, null);
            }

            context.ReportChanged(changed);
        }
    }
}
