// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PowerSharp.Analyzers.Contracts;

/// <summary>Writes the class derived from <c>PowerSharp.Serialization.ObjectContract</c> for one type.</summary>
internal sealed class ContractWriter
{
    // The values of ContractMemberFlags in src/PowerSharp/Serialization/ObjectContract.cs.
    private const int Init = 1;
    private const int Argument = 2;
    private const int Required = 4;
    private const int NotNullGet = 8;
    private const int NotNullSet = 16;
    private const int NullableArgument = 32;
    private const int Ignored = 64;
    private const int Settable = 128;
    private const int SkipNull = 256;
    private const int SkipDefault = 512;
    private const int Always = 1024;
    private const int NoGet = 2048;
    private const int AcceptsNull = 4096;

    private readonly INamedTypeSymbol _type;
    private readonly Action<ITypeSymbol> _reach;
    private readonly string _name;
    private readonly StringBuilder _members = new();
    private readonly StringBuilder _getters = new();
    private readonly StringBuilder _setters = new();
    private readonly List<string> _arguments = new();
    private readonly List<string> _initializers = new();
    private readonly string _contract;
    private readonly string _namespace;

    public ContractWriter(INamedTypeSymbol type, Action<ITypeSymbol> reach)
    {
        _type = type;
        _reach = reach;
        _name = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        string name = "";
        for (INamedTypeSymbol? part = type; part is not null; part = part.ContainingType)
        {
            name = part.Name + (name.Length == 0 ? "" : "_" + name);
        }

        _contract = name + string.Concat(type.TypeArguments.Select(static argument => "_" + argument.Name)) + "JsonContract";
        _namespace = type.ContainingNamespace.ToDisplayString();
        if (!_namespace.StartsWith("PowerSharp", StringComparison.Ordinal))
        {
            _namespace = "PowerSharp.Serialization";
        }
    }

    public string FullName => _namespace + "." + _contract;

    /// <summary>Gets the name of the value of <c>ObjectCreation</c>.</summary>
    public string Creation { get; private set; } = "None";

    /// <summary>Writes the class.</summary>
    /// <returns>Its code.</returns>
    public string Write()
    {
        IMethodSymbol? constructor = FindConstructor();
        bool setsRequired = constructor is not null && Attributes.Find(constructor, "SetsRequiredMembersAttribute") is not null;
        ImmutableArray<IParameterSymbol> parameters = constructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
        foreach (IParameterSymbol parameter in parameters)
        {
            WriteParameter(parameter);
        }

        int index = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? declaring = _type; declaring is not null && declaring.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); declaring = declaring.BaseType)
        {
            bool isNamed = declaring.Equals(_type, SymbolEqualityComparer.Default);
            foreach (ISymbol member in declaring.GetMembers())
            {
                if (member is IFieldSymbol or IPropertySymbol && Attributes.Find(member, "JsonIncludeAttribute") is not null)
                {
                    _ = _members.Append("#error JsonContractGenerator does not know JsonInclude, which ").Append(_name).Append(" has.\n");
                }

                if (member is IPropertySymbol { IsStatic: false, IsIndexer: false, ExplicitInterfaceImplementations.IsEmpty: true, DeclaredAccessibility: Accessibility.Public } property
                    && names.Add(property.Name))
                {
                    if (!isNamed)
                    {
                        isNamed = true;
                        _ = _members.Append("        members.From(typeof(").Append(declaring.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).Append("));\n");
                    }

                    WriteProperty(property, index++, parameters, setsRequired);
                }
            }
        }

        CheckAttributes(_type, "JsonConverterAttribute", "JsonUnmappedMemberHandlingAttribute");
        return ToText(constructor);
    }

    private static string Name(ITypeSymbol type)
    {
        return (type.IsReferenceType ? type.WithNullableAnnotation(NullableAnnotation.None) : type).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private static bool CanBeNull(ITypeSymbol type)
    {
        return type.IsReferenceType || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
    }

    /// <summary>Whether the annotations say that a value of a class is never <see langword="null"/>.</summary>
    private static bool IsNotNull(ISymbol symbol, ITypeSymbol type, string allows, string forbids)
    {
        return CanBeNull(type)
            && (Attributes.Find(symbol, forbids) is not null || (type.NullableAnnotation == NullableAnnotation.NotAnnotated && type.IsReferenceType && Attributes.Find(symbol, allows) is null));
    }

    /// <summary>The constructor that reading calls, chosen as the platform does: the marked one, the one without parameters, or the only one. A structure is made without one.</summary>
    private IMethodSymbol? FindConstructor()
    {
        var constructors = _type.InstanceConstructors.Where(static constructor => !constructor.IsImplicitlyDeclared || constructor.Parameters.IsEmpty).ToList();
        if (constructors.Find(static constructor => Attributes.Find(constructor, "JsonConstructorAttribute") is not null) is { } marked)
        {
            return marked;
        }

        if (_type.IsValueType)
        {
            return null;
        }

        IMethodSymbol? empty = constructors.Find(static constructor => constructor.Parameters.IsEmpty && constructor.DeclaredAccessibility == Accessibility.Public);
        return empty ?? (constructors.Count == 1 && constructors[0].DeclaredAccessibility == Accessibility.Public ? constructors[0] : null);
    }

    private void CheckAttributes(ISymbol symbol, params string[] known)
    {
        foreach (AttributeData attribute in symbol.GetAttributes())
        {
            if (attribute.AttributeClass is { } type && type.Name.StartsWith("Json", StringComparison.Ordinal) && !known.Contains(type.Name)
                && type.ContainingNamespace.ToDisplayString() == "System.Text.Json.Serialization")
            {
                _ = _members.Append("#error JsonContractGenerator does not know ").Append(type.Name).Append(", which ").Append(symbol.ToDisplayString()).Append(" has.\n");
            }
        }
    }

    private void WriteParameter(IParameterSymbol parameter)
    {
        _reach(parameter.Type);
        if (parameter.HasExplicitDefaultValue && parameter.ExplicitDefaultValue is not null)
        {
            _ = _members.Append("#error JsonContractGenerator does not know default values like that of ").Append(parameter.Name).Append(" of ").Append(_name).Append(".\n");
        }

        bool isNullable = CanBeNull(parameter.Type) && !IsNotNull(parameter, parameter.Type, "AllowNullAttribute", "DisallowNullAttribute");
        _ = _members.Append("        members.Parameter<").Append(Name(parameter.Type)).Append(">(").Append(Literal(parameter.Name)).Append(isNullable ? ", true" : ", false")
            .Append(parameter.HasExplicitDefaultValue ? ", true" : ", false").Append(");\n");
        _arguments.Add($"({Name(parameter.Type)})arguments[{_arguments.Count.ToString(CultureInfo.InvariantCulture)}]");
    }

    private void WriteProperty(IPropertySymbol property, int index, ImmutableArray<IParameterSymbol> parameters, bool setsRequired)
    {
        CheckAttributes(property, "JsonConverterAttribute", "JsonIgnoreAttribute", "JsonPropertyNameAttribute", "JsonRequiredAttribute");
        AttributeData? ignore = Attributes.Find(property, "JsonIgnoreAttribute");
        string condition = ignore is null ? "" : ignore.NamedArguments.Length == 1 ? ignore.NamedArguments[0].Value.ToCSharpString() : ".Always";
        bool isIgnored = condition.EndsWith(".Always", StringComparison.Ordinal);
        int flags = isIgnored ? Ignored
            : condition.EndsWith(".WhenWritingNull", StringComparison.Ordinal) ? SkipNull
            : condition.EndsWith(".WhenWritingDefault", StringComparison.Ordinal) ? SkipDefault
            : condition.EndsWith(".Never", StringComparison.Ordinal) ? Always : 0;
        if (condition.Length > 0 && flags == 0)
        {
            _ = _members.Append("#error JsonContractGenerator does not know ").Append(condition).Append(".\n");
        }

        string number = index.ToString(CultureInfo.InvariantCulture);
        bool isRequired = (property.IsRequired && !setsRequired) || Attributes.Find(property, "JsonRequiredAttribute") is not null;
        bool notNullSet = IsNotNull(property, property.Type, "AllowNullAttribute", "DisallowNullAttribute");
        flags |= (isRequired ? Required : 0) | (IsNotNull(property, property.Type, "MaybeNullAttribute", "NotNullAttribute") ? NotNullGet : 0)
            | (Attributes.Find(property, "AcceptsNullAttribute") is not null ? AcceptsNull : 0);
        if (!isIgnored)
        {
            _reach(property.Type);
            if (property.GetMethod is { DeclaredAccessibility: Accessibility.Public })
            {
                _ = _getters.Append("            ").Append(number).Append(" => value.").Append(Escape(property.Name)).Append(",\n");
            }
            else
            {
                flags |= NoGet;
            }
        }

        if (property.SetMethod is { DeclaredAccessibility: Accessibility.Public } setter)
        {
            flags |= notNullSet ? NotNullSet : 0;
            bool isParameter = parameters.Any(parameter => string.Equals(parameter.Name, property.Name, StringComparison.OrdinalIgnoreCase));
            if (!isIgnored)
            {
                flags |= setter.IsInitOnly ? Init : Settable;
                if (!setter.IsInitOnly)
                {
                    _ = _setters.Append("            case ").Append(number).Append(":\n                ").Append(Target()).Append('.').Append(Escape(property.Name)).Append(" = (")
                        .Append(Name(property.Type)).Append(")member;\n                break;\n");
                }

                if ((property.IsRequired && !setsRequired) || (setter.IsInitOnly && !isParameter))
                {
                    if (isParameter)
                    {
                        _ = _members.Append("#error JsonContractGenerator does not know required properties that are parameters too, like ").Append(property.ToDisplayString()).Append(".\n");
                    }

                    flags |= Argument | (CanBeNull(property.Type) && !notNullSet ? NullableArgument : 0);
                    _initializers.Add($"{Escape(property.Name)} = ({Name(property.Type)})arguments[{(_arguments.Count + _initializers.Count).ToString(CultureInfo.InvariantCulture)}]");
                }
            }
        }

        _ = _members.Append("        members");
        if (Attributes.GetConverter(property) is { } converter && !isIgnored)
        {
            _ = property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } optional
                ? _members.Append(".WithOptional<").Append(Name(optional.TypeArguments[0])).Append(">(new ")
                : _members.Append(".With(new ");
            _ = _members.Append(Name(converter)).Append("())");
        }

        _ = _members.Append(".Add<").Append(Name(property.Type)).Append(">(").Append(Literal(property.Name)).Append(", (global::PowerSharp.Serialization.ContractMemberFlags)")
            .Append(flags.ToString(CultureInfo.InvariantCulture));
        if (Attributes.GetArgument(Attributes.Find(property, "JsonPropertyNameAttribute")) is string jsonName)
        {
            _ = _members.Append(", ").Append(Literal(jsonName));
        }

        _ = _members.Append(");\n");
    }

    private static string Literal(string value)
    {
        return SymbolDisplay.FormatLiteral(value, quote: true);
    }

    private static string Escape(string name)
    {
        return SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
    }

    private string Target()
    {
        return _type.IsValueType ? $"global::System.Runtime.CompilerServices.Unsafe.Unbox<{_name}>(target)" : $"(({_name})target)";
    }

    private string ToText(IMethodSymbol? constructor)
    {
        var text = new StringBuilder();
        _ = text.Append("namespace ").Append(_namespace).Append("\n{\ninternal sealed class ").Append(_contract).Append(" : global::PowerSharp.Serialization.ObjectContract\n{\n");
        if (Attributes.GetArgument(Attributes.Find(_type, "JsonUnmappedMemberHandlingAttribute")) is int handling)
        {
            _ = text.Append("    internal override global::System.Text.Json.Serialization.JsonUnmappedMemberHandling? UnmappedMembers => (global::System.Text.Json.Serialization.JsonUnmappedMemberHandling)")
                .Append(handling.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        }

        if (!_type.IsAbstract && (_type.IsValueType || constructor is not null))
        {
            bool hasArguments = _arguments.Count + _initializers.Count > 0;
            Creation = hasArguments ? "Arguments" : "New";
            _ = text.Append("    internal override object New(").Append(hasArguments ? "object?[] arguments" : "").Append(")\n    {\n        return new ").Append(_name).Append('(')
                .Append(string.Join(", ", _arguments)).Append(')');
            _ = _initializers.Count == 0 ? text : text.Append("\n        {\n            ").Append(string.Join(",\n            ", _initializers)).Append(",\n        }");
            _ = text.Append(";\n    }\n\n");
        }

        _ = text.Append("    internal override object? Get(object target, int index)\n    {\n        var value = (").Append(_name).Append(")target;\n        return index switch\n        {\n")
            .Append(_getters).Append("            _ => null,\n        };\n    }\n\n");
        if (_setters.Length > 0)
        {
            _ = text.Append("    internal override void Set(object target, int index, object? member)\n    {\n        switch (index)\n        {\n").Append(_setters).Append("        }\n    }\n\n");
        }

        return text.Append("    protected override void AddMembers(global::PowerSharp.Serialization.ContractMembers members)\n    {\n").Append(_members).Append("    }\n}\n}\n\n").ToString();
    }
}
