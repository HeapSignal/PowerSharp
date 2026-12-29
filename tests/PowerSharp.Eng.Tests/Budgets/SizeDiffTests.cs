// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Eng.Budgets;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Budgets;

/// <summary>What made a NativeAOT program larger (T02.09.06), with two size statistics of the shape that the compiler writes: about generic, nested and array types too.</summary>
[TestClass]
public sealed class SizeDiffTests
{
    [TestMethod]
    public void TwoPrograms_TheTablesHaveTheIncreasesByAssemblyNamespaceAndType()
    {
        using TempFolder folder = new();
        string before = Write(folder, "before", deck: 1000, nested: 100, list: 50, array: 8, blob: 300);
        string after = Write(folder, "after", deck: 1500, nested: 90000, list: 40, array: 8, blob: 301);

        (int exitCode, string output, string error) = Run(before, after);

        Assert.AreEqual((0, string.Empty), (exitCode, error));
        Assert.AreEqual(
            """
            Code and data: 1,491 bytes before, 91,882 now (+90,391).

            | Assembly | Before | Now | Growth |
            |---|---:|---:|---:|
            | `PowerSharp` | 1,111 | 91,511 | +90,400 |
            | `(other data)` | 300 | 301 | +1 |

            | Namespace | Before | Now | Growth |
            |---|---:|---:|---:|
            | `PowerSharp: PowerSharp.Text` | 103 | 90,003 | +89,900 |
            | `PowerSharp: PowerSharp` | 1,008 | 1,508 | +500 |
            | `(other data): (none)` | 300 | 301 | +1 |

            | Type | Before | Now | Growth |
            |---|---:|---:|---:|
            | `PowerSharp: PowerSharp.Text.Shaper` | 103 | 90,003 | +89,900 |
            | `PowerSharp: PowerSharp.Deck` | 1,008 | 1,508 | +500 |
            | `(other data): Strings` | 300 | 301 | +1 |

            """.ReplaceLineEndings("\n"),
            output);
    }

    [TestMethod]
    public void TheSameProgram_NothingGrew()
    {
        using TempFolder folder = new();
        string file = Write(folder, "a", deck: 1, nested: 2, list: 3, array: 4, blob: 5);

        Assert.AreEqual("Code and data: 48 bytes before, 48 now (0).\n\nAssembly: nothing grew.\n\nNamespace: nothing grew.\n\nType: nothing grew.\n", Run(file, file).Output);
    }

    [TestMethod]
    public void Largest_ShowsTwentyAndOrdersEqualOnesByName()
    {
        var after = Enumerable.Range(0, 30).ToDictionary(static i => new SizeOwner("a", "n", $"T{i:00}"), static i => i == 25 ? 9L : 5L);

        IReadOnlyList<SizeChange> changes = SizeDiff.Largest(new Dictionary<SizeOwner, long>(), after, static owner => owner.Type);

        Assert.HasCount(20, changes);
        Assert.AreEqual(new SizeChange("T25", 0, 9), changes[0]);
        Assert.AreEqual("T00 T18", $"{changes[1].Name} {changes[^1].Name}");
    }

    [TestMethod]
    public void AFileThatIsNoStatistic_IsAnError()
    {
        using TempFolder folder = new();
        string text = folder.Combine("text.mstat");
        File.WriteAllText(text, "no assembly");

        Assert.AreEqual(2, Run(text, text).ExitCode);
        Assert.AreEqual(2, Run(typeof(SizeDiffTests).Assembly.Location, text).ExitCode);
        Assert.AreEqual(2, Run(folder.Combine("missing"), text).ExitCode);
        Assert.AreEqual(2, new SizeDiffCommand().Run([], TextWriter.Null, TextWriter.Null));
    }

    private static (int ExitCode, string Output, string Error) Run(string before, string after)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        return (new SizeDiffCommand().Run([before, after], output, error), output.ToString(), error.ToString());
    }

    // Methods: Deck.Save and a method of the generic type List`1 of an instantiation, each with 1 byte of garbage collection information and 2 of exception tables; a method of the type Run inside Shaper.
    // Types: the array Deck[] and List`1. Blobs: Strings. The last number of an entry is the place of its mangled name.
    private static string Write(TempFolder folder, string name, int deck, int nested, int list, int array, int blob)
    {
        MetadataBuilder metadata = new();
        metadata.AddAssembly(metadata.GetOrAddString(name), new Version(2, 2), default, default, 0, AssemblyHashAlgorithm.None);
        metadata.AddModule(0, metadata.GetOrAddString(name), metadata.GetOrAddGuid(Guid.Empty), default, default);
        AssemblyReferenceHandle library = Reference(metadata, "PowerSharp");
        AssemblyReferenceHandle runtime = Reference(metadata, "System.Private.CoreLib");
        TypeReferenceHandle deckType = metadata.AddTypeReference(library, metadata.GetOrAddString("PowerSharp"), metadata.GetOrAddString("Deck"));
        TypeReferenceHandle shaper = metadata.AddTypeReference(library, metadata.GetOrAddString("PowerSharp.Text"), metadata.GetOrAddString("Shaper"));
        TypeReferenceHandle run = metadata.AddTypeReference(shaper, default, metadata.GetOrAddString("Run"));
        TypeReferenceHandle listType = metadata.AddTypeReference(runtime, metadata.GetOrAddString("System.Collections.Generic"), metadata.GetOrAddString("List`1"));

        BlobBuilder signature = new();
        new BlobEncoder(signature).TypeSpecificationSignature().GenericInstantiation(listType, 1, isValueType: false).AddArgument().Int32();
        TypeSpecificationHandle listOfInt = metadata.AddTypeSpecification(metadata.GetOrAddBlob(signature));
        signature = new BlobBuilder();
        new BlobEncoder(signature).TypeSpecificationSignature().SZArray().Type(deckType, isValueType: false);
        TypeSpecificationHandle decks = metadata.AddTypeSpecification(metadata.GetOrAddBlob(signature));
        signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(0, static type => type.Void(), static _ => { });
        BlobHandle method = metadata.GetOrAddBlob(signature);

        BlobBuilder code = new();
        MethodBodyStreamEncoder bodies = new(code);
        MethodDefinitionHandle first = List("Methods", il =>
        {
            Entry(il, metadata.AddMemberReference(deckType, metadata.GetOrAddString("Save"), method), deck, 1, 2, 700);
            Entry(il, metadata.AddMemberReference(run, metadata.GetOrAddString("Shape"), method), nested, 1, 2, 701);
            Entry(il, metadata.AddMemberReference(listOfInt, metadata.GetOrAddString("Add"), method), list, 1, 2, 702);
        });
        List("Types", il =>
        {
            Entry(il, decks, array - 3, 703);
            Entry(il, listOfInt, 27, 704);
        });
        List("Blobs", il =>
        {
            il.LoadString(metadata.GetOrAddUserString("Strings"));
            il.LoadConstantI4(blob);
        });
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), first);

        BlobBuilder image = new();
        new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), code).Serialize(image);
        string path = folder.Combine(name + ".mstat");
        using FileStream file = File.Create(path);
        image.WriteContentTo(file);
        return path;

        MethodDefinitionHandle List(string listName, Action<InstructionEncoder> write)
        {
            InstructionEncoder il = new(new BlobBuilder());
            write(il);
            il.OpCode(ILOpCode.Ret);
            return metadata.AddMethodDefinition(MethodAttributes.Public | MethodAttributes.Static, MethodImplAttributes.IL, metadata.GetOrAddString(listName), method, bodies.AddMethodBody(il), default);
        }
    }

    private static AssemblyReferenceHandle Reference(MetadataBuilder metadata, string name)
    {
        return metadata.AddAssemblyReference(metadata.GetOrAddString(name), new Version(1, 0), default, default, default, default);
    }

    private static void Entry(InstructionEncoder il, EntityHandle subject, params int[] numbers)
    {
        il.OpCode(ILOpCode.Ldtoken);
        il.Token(subject);
        foreach (int number in numbers)
        {
            il.LoadConstantI4(number);
        }
    }
}
