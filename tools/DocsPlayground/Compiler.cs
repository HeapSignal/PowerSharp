// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace PowerSharp.DocsPlayground;

/// <summary>Compiles C# code as the program of a new console project, and runs it. It is a class of its own because the browser fetches the compiler only when it is used.</summary>
internal sealed class Compiler(IEnumerable<byte[]> references)
{
    private const string FileName = "Program.cs";

    // Those of a new console project, without System.Net.Http.
    private const string Usings = "global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq; global using System.Threading; global using System.Threading.Tasks;";

    private static readonly CSharpParseOptions s_language = new(LanguageVersion.CSharp14);
    private static readonly CSharpCompilationOptions s_options = new(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable, concurrentBuild: false);

    private readonly MetadataReference[] _references = [.. references.Select(static bytes => MetadataReference.CreateFromImage(bytes))];

    /// <summary>Runs the code, unless it has errors.</summary>
    /// <returns>What is wrong with it.</returns>
    public async Task<IReadOnlyList<Problem>> RunAsync(string code)
    {
        // The directive names the file for the lines of the errors. A tree with a file name would do so too, but then the compiler takes the hash of the file on another thread and waits for it, and a
        // browser has no other thread.
        SyntaxTree program = CSharpSyntaxTree.ParseText(SourceText.From($"#line 1 \"{FileName}\"\n{code}", System.Text.Encoding.UTF8), s_language);
        var compilation = CSharpCompilation.Create("Playground", [CSharpSyntaxTree.ParseText(Usings, s_language), program], _references, s_options);
        using var assembly = new MemoryStream();
        using var symbols = new MemoryStream();
        EmitResult result = compilation.Emit(assembly, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        List<Problem> problems = [.. result.Diagnostics
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning && !d.IsSuppressed)
            .OrderByDescending(static d => d.Severity).ThenBy(static d => d.Location.SourceSpan.Start)
            .Select(static d => new Problem(d.Severity == DiagnosticSeverity.Error ? "error" : "warning", d.Id, d.GetMessage(System.Globalization.CultureInfo.InvariantCulture), d.Location.IsInSource ? d.Location.GetMappedLineSpan().StartLinePosition.Line + 1 : 0))];
        if (!result.Success)
        {
            return problems;
        }

        try
        {
            await StartAsync(Assembly.Load(assembly.ToArray(), symbols.ToArray()));
        }
        catch (Exception error)
        {
            // The code is that of a visitor, so it can throw everything.
            int line = new StackTrace(error, fNeedFileInfo: true).GetFrames().FirstOrDefault(static f => f.GetFileName() == FileName)?.GetFileLineNumber() ?? 0;
            problems.Insert(0, new Problem("error", error.GetType().Name, error.Message, line));
        }

        return problems;
    }

    private static async Task StartAsync(Assembly assembly)
    {
        MethodInfo entry = assembly.EntryPoint!;
        // The entry point of an asynchronous program waits for the end of the task, and a browser has no second thread for that. The method behind it returns the task.
        MethodInfo start = entry.DeclaringType!.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(m => m != entry && m.Name is "<Main>$" or "Main" && typeof(Task).IsAssignableFrom(m.ReturnType)) ?? entry;
        try
        {
            if (start.Invoke(null, start.GetParameters().Length == 0 ? null : [Array.Empty<string>()]) is Task task)
            {
                await task;
            }
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(error.InnerException);
        }
    }
}
