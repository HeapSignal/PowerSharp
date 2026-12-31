// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Architecture.Tests.Security;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>A member of a defined type: the full name of the type and the name of the method, field, property or event.</summary>
internal sealed record MemberFact(string DeclaringType, string Name);

/// <summary>
/// What the compliance architecture tests need from the metadata of a managed assembly (T02.12.01, T02.12.03): the assembly version, the
/// informational version attribute, every defined type and member name, the user strings of the code and the
/// references that the security tests already read (<see cref="MetadataFacts"/>). Read with System.Reflection.Metadata, so the assembly is
/// never loaded or run.
/// </summary>
internal sealed record ComplianceFacts(
    string AssemblyName,
    string Path,
    Version AssemblyVersion,
    string? InformationalVersion,
    IReadOnlyList<string> TypeNames,
    IReadOnlyList<MemberFact> Members,
    IReadOnlyList<string> UserStrings,
    MetadataFacts References)
{
    /// <summary>Reads the facts of an assembly file.</summary>
    /// <param name="path">The path of the assembly.</param>
    /// <returns>The facts.</returns>
    public static ComplianceFacts ReadFile(string path)
    {
        return Read(File.ReadAllBytes(path), path);
    }

    /// <summary>Reads the facts of an assembly image.</summary>
    /// <param name="image">The bytes of the assembly.</param>
    /// <param name="path">The path shown in messages.</param>
    /// <returns>The facts.</returns>
    public static ComplianceFacts Read(byte[] image, string path)
    {
        using MemoryStream stream = new(image, writable: false);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        AssemblyDefinition assembly = reader.GetAssemblyDefinition();

        List<string> typeNames = [];
        List<MemberFact> members = [];
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string fullName = MetadataFacts.TypeName(reader, handle);
            if (IsCompilerGenerated(fullName))
            {
                continue;
            }

            typeNames.Add(fullName);

            foreach (MethodDefinitionHandle method in type.GetMethods())
            {
                AddMember(reader, members, fullName, reader.GetMethodDefinition(method).Name);
            }

            foreach (PropertyDefinitionHandle property in type.GetProperties())
            {
                AddMember(reader, members, fullName, reader.GetPropertyDefinition(property).Name);
            }

            foreach (EventDefinitionHandle evt in type.GetEvents())
            {
                AddMember(reader, members, fullName, reader.GetEventDefinition(evt).Name);
            }

            foreach (FieldDefinitionHandle field in type.GetFields())
            {
                AddMember(reader, members, fullName, reader.GetFieldDefinition(field).Name);
            }
        }

        List<string> userStrings = [];
        UserStringHandle userString = MetadataTokens.UserStringHandle(0);
        while (true)
        {
            userString = reader.GetNextHandle(userString);
            if (userString.IsNil)
            {
                break;
            }

            userStrings.Add(reader.GetUserString(userString));
        }

        return new ComplianceFacts(
            reader.GetString(assembly.Name),
            path,
            assembly.Version,
            ReadInformationalVersion(reader, assembly),
            typeNames,
            members,
            userStrings,
            MetadataFacts.Read(new MemoryStream(image, writable: false), path));
    }

    private static void AddMember(MetadataReader reader, List<MemberFact> members, string declaringType, StringHandle name)
    {
        string text = reader.GetString(name);
        if (!IsCompilerGenerated(text))
        {
            members.Add(new MemberFact(declaringType, text));
        }
    }

    private static bool IsCompilerGenerated(string name)
    {
        return name.Contains('<', StringComparison.Ordinal) || name == "<Module>";
    }

    private static string? ReadInformationalVersion(MetadataReader reader, AssemblyDefinition assembly)
    {
        foreach (CustomAttributeHandle handle in assembly.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (AttributeTypeName(reader, attribute) != "System.Reflection.AssemblyInformationalVersionAttribute")
            {
                continue;
            }

            BlobReader value = reader.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() != 1)
            {
                return null;
            }

            return value.ReadSerializedString();
        }

        return null;
    }

    private static string? AttributeTypeName(MetadataReader reader, CustomAttribute attribute)
    {
        return attribute.Constructor.Kind switch
        {
            HandleKind.MemberReference when reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent.Kind == HandleKind.TypeReference
                => MetadataFacts.TypeName(reader, (TypeReferenceHandle)reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent),
            HandleKind.MethodDefinition
                => MetadataFacts.TypeName(reader, reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()),
            _ => null,
        };
    }
}
