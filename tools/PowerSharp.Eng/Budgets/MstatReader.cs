// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace PowerSharp.Eng.Budgets;

/// <summary>What something in a NativeAOT program belongs to. The parts that nobody declared, such as tables of the runtime, have no assembly.</summary>
internal readonly record struct SizeOwner(string Assembly, string Namespace, string Type);

/// <summary>
/// Reads the size statistics that the NativeAOT compiler writes with <c>IlcGenerateMstatFile</c> (T02.09.06). The file is an assembly whose global methods are lists in IL: each entry of <c>Methods</c>,
/// <c>Types</c> and <c>RvaFields</c> loads the token of what it is about and then its sizes in bytes, each entry of <c>Blobs</c> a name and a size.
/// </summary>
internal static class MstatReader
{
    private const string OtherData = "(other data)";

    /// <summary>Reads the sizes, added up for each type.</summary>
    /// <param name="stream">The file.</param>
    /// <exception cref="BadImageFormatException">The file is no size statistics.</exception>
    public static Dictionary<SizeOwner, long> Read(Stream stream)
    {
        using PEReader image = new(stream);
        if (!image.HasMetadata)
        {
            throw new BadImageFormatException("the file has no metadata");
        }

        MetadataReader metadata = image.GetMetadataReader();
        Dictionary<SizeOwner, long> sizes = [];
        bool found = false;
        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            MethodDefinition method = metadata.GetMethodDefinition(handle);

            // How many of the numbers of an entry are sizes: a method has its code, its garbage collection information and its exception table. What follows them is the place of the mangled name.
            int numbers = metadata.GetString(method.Name) switch { "Methods" => 3, "Types" or "RvaFields" or "Blobs" => 1, _ => 0 };
            if (numbers == 0 || method.RelativeVirtualAddress == 0)
            {
                continue;
            }

            found = true;
            ReadList(metadata, image.GetMethodBody(method.RelativeVirtualAddress).GetILReader(), numbers, sizes);
        }

        return found ? sizes : throw new BadImageFormatException("the file is not a size statistic of the NativeAOT compiler");
    }

    private static void ReadList(MetadataReader metadata, BlobReader il, int numbers, Dictionary<SizeOwner, long> sizes)
    {
        SizeOwner owner = default;
        int left = 0;
        while (il.RemainingBytes > 0)
        {
            byte opcode = il.ReadByte();
            int number;
            switch (opcode)
            {
                case 0xD0: // ldtoken
                    owner = OwnerOf(metadata, MetadataTokens.EntityHandle(il.ReadInt32()));
                    left = numbers;
                    continue;
                case 0x72: // ldstr
                    owner = new SizeOwner(OtherData, string.Empty, metadata.GetUserString(MetadataTokens.UserStringHandle(il.ReadInt32() & 0xFFFFFF)));
                    left = numbers;
                    continue;
                case >= 0x15 and <= 0x1E: // ldc.i4.m1 to ldc.i4.8
                    number = opcode - 0x16;
                    break;
                case 0x1F: // ldc.i4.s
                    number = il.ReadSByte();
                    break;
                case 0x20: // ldc.i4
                    number = il.ReadInt32();
                    break;
                case 0x2A: // ret
                case 0x00: // nop
                    continue;
                default:
                    throw new BadImageFormatException($"the list has the unknown instruction 0x{opcode:X2}");
            }

            if (left > 0)
            {
                left--;
                sizes[owner] = sizes.GetValueOrDefault(owner) + number;
            }
        }
    }

    private static SizeOwner OwnerOf(MetadataReader metadata, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MethodSpecification:
                return OwnerOf(metadata, metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
            case HandleKind.MemberReference:
                return OwnerOf(metadata, metadata.GetMemberReference((MemberReferenceHandle)handle).Parent);
            case HandleKind.TypeSpecification:
                return metadata.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(OwnerProvider.Instance, genericContext: null);
            case HandleKind.TypeReference:
                return OwnerOfReference(metadata, (TypeReferenceHandle)handle);
            default:
                return new SizeOwner(OtherData, string.Empty, handle.Kind.ToString());
        }
    }

    // A nested type counts for the type around it.
    private static SizeOwner OwnerOfReference(MetadataReader metadata, TypeReferenceHandle handle)
    {
        TypeReference type = metadata.GetTypeReference(handle);
        while (type.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            type = metadata.GetTypeReference((TypeReferenceHandle)type.ResolutionScope);
        }

        string assembly = type.ResolutionScope.Kind == HandleKind.AssemblyReference ? metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) : OtherData;
        return new SizeOwner(assembly, metadata.GetString(type.Namespace), metadata.GetString(type.Name));
    }

    // A generic type counts for its definition, an array for the type of its elements.
    private sealed class OwnerProvider : ISignatureTypeProvider<SizeOwner, object?>
    {
        public static readonly OwnerProvider Instance = new();

        public SizeOwner GetArrayType(SizeOwner elementType, ArrayShape shape)
        {
            return elementType;
        }

        public SizeOwner GetSZArrayType(SizeOwner elementType)
        {
            return elementType;
        }

        public SizeOwner GetByReferenceType(SizeOwner elementType)
        {
            return elementType;
        }

        public SizeOwner GetPointerType(SizeOwner elementType)
        {
            return elementType;
        }

        public SizeOwner GetPinnedType(SizeOwner elementType)
        {
            return elementType;
        }

        public SizeOwner GetModifiedType(SizeOwner modifier, SizeOwner unmodifiedType, bool isRequired)
        {
            return unmodifiedType;
        }

        public SizeOwner GetGenericInstantiation(SizeOwner genericType, ImmutableArray<SizeOwner> typeArguments)
        {
            return genericType;
        }

        public SizeOwner GetFunctionPointerType(MethodSignature<SizeOwner> signature)
        {
            return new(OtherData, string.Empty, "function pointers");
        }

        public SizeOwner GetGenericMethodParameter(object? genericContext, int index)
        {
            return new(OtherData, string.Empty, "generic parameters");
        }

        public SizeOwner GetGenericTypeParameter(object? genericContext, int index)
        {
            return new(OtherData, string.Empty, "generic parameters");
        }

        public SizeOwner GetPrimitiveType(PrimitiveTypeCode typeCode)
        {
            return new("System.Private.CoreLib", "System", typeCode.ToString());
        }

        public SizeOwner GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            return new(OtherData, string.Empty, "types");
        }

        public SizeOwner GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            return OwnerOfReference(reader, handle);
        }

        public SizeOwner GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }
    }
}
