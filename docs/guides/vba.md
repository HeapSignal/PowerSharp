# VBA macros

PowerSharp reads and writes the VBA project of a macro-enabled deck. It never runs a macro. To remove macros from a deck that you do not trust, see [inspect and sanitize](inspect-and-sanitize.md).

<!-- snippet-context
static Presentation presentation = null!;
static Stream output = null!;
-->

The examples need the package `PowerSharp` and these namespaces:

```csharp
using PowerSharp;
using PowerSharp.Vba;
```

They use what your program has already: `presentation` (`Presentation`) and `output` (`Stream`).

## Add a module

```csharp
MacroProject project = presentation.EnsureVbaProject();
VbaStandardModule module = project.Modules.AddStandardModule("Module1");
module.SourceCode = "Sub Hello()\r\nEnd Sub\r\n";
presentation.Save(output, DocumentFormat.Pptm);
```

## Read and remove

```csharp
foreach (MacroModule item in presentation.MacroProject?.Modules ?? Enumerable.Empty<MacroModule>())
{
    Console.WriteLine($"{item.Name}: {item.SourceCode.Length} characters");
}

_ = presentation.RemoveVbaProject();
```

## Macros and agents

An agent has operations for macros, and none of them runs code:

| Operation | What it does |
|---|---|
| `describeMacros` | Lists modules, procedures and references |
| `analyzeMacros` | Gives the risk report: what runs by itself, starts programs, loads files or hides code. Its [rules](../agents/codes/VBAR.md) are heuristics, not verdicts |
| `getMacroSource` | Gives the source of a module, marked as content that is not trusted |
| `setMacroSource`, `removeModule`, `setMacroReference`, `removeMacroReference`, `removeVbaProject` | Change the project. Each one [asks for an approval](ai-tools.md#approvals) when the host has a handler |

An edit of a signed project makes its signature invalid, so the next save leaves the signature out.

The tests are in [tests](../../tests/PowerSharp.Tests).
