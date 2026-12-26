// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The equations that the refs of an operation address: by themselves, or as all of a paragraph, text, shape, page or deck.</summary>
internal static class MathTargets
{
    /// <summary>The text that operations with a scope search: without layouts and masters, which have refs of their own.</summary>
    public static FindTextOptions Scope()
    {
        return new FindTextOptions { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };
    }

    /// <summary>Resolves a ref to one equation, or reports <c>PSA1905</c> with the refs of those nearby.</summary>
    public static bool TryMath(ValidationContext context, string target, string pointer, bool overrideLocks, [NotNullWhen(true)] out EquationItem? item)
    {
        item = null;
        if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
        {
            return false;
        }

        if (node is not EquationItem found)
        {
            MathOperationErrors.NotMath(context, pointer, node, "a math: ref");
            return false;
        }

        item = found;
        return TextTargets.CheckLock(context, found, overrideLocks, pointer);
    }

    /// <summary>Resolves a ref to an equation or to those of a scope, or reports why it is neither.</summary>
    public static (bool IsMath, List<EquationItem> Items)? Validate(ValidationContext context, string target, string pointer, bool overrideLocks)
    {
        if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
        {
            return null;
        }

        if (node is not (EquationItem or PowerSharp.Presentation or SlideBase or Shape or TableCell or SmartArtItem or TextBody or Paragraph))
        {
            MathOperationErrors.NotMath(context, pointer, node, "a math: ref, or the ref of a paragraph, text, shape, cell or slide");
            return null;
        }

        List<EquationItem> items = In([node]);
        return CheckLocks(context, items, overrideLocks, pointer) ? (node is EquationItem, items) : null;
    }

    public static bool CheckLocks(ValidationContext context, IEnumerable<EquationItem> items, bool overrideLocks, string pointer)
    {
        return items.GroupBy(static item => TextTargets.ShapeOf(item)).All(group => TextTargets.CheckLock(context, group.First(), overrideLocks, pointer));
    }

    /// <summary>The equations of an operation that was checked, each once; those of the deck when it has no refs.</summary>
    public static List<EquationItem> Resolve(ApplyContext context, string? target, IReadOnlyList<string>? targets)
    {
        return target is null && targets is null
            ? In([context.Presentation])
            : In([.. TextTargets.List(target, targets).Select(context.ResolveReference<object>)]);
    }

    public static List<EquationItem> In(IEnumerable<object> nodes)
    {
        var items = new List<EquationItem>();
        var seen = new HashSet<EquationItem>(ReferenceEqualityComparer.Instance);
        foreach (object node in nodes)
        {
            IEnumerable<EquationItem> found = node is EquationItem item ? [item] : TextScopes.Collect([node], Scope()).SelectMany(static entry => entry.Paragraph.Items).OfType<EquationItem>();
            items.AddRange(found.Where(seen.Add));
        }

        return items;
    }

    public static void Changing(ApplyContext context, EquationItem item)
    {
        if (item.Parent is Paragraph { Body: { } body })
        {
            TextTargets.Changing(context, body);
        }

        context.ReportChanging(TextTargets.RefOf(item));
    }
}
