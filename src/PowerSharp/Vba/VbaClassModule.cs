// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba;

/// <summary>A class module, <see cref="VbaModuleKind.Class"/>.</summary>
public sealed class VbaClassModule : MacroModule
{
    /// <summary>
    /// The attribute that says what the module is an instance of, a class. VBA does not compile a project that has a class module without it ("Invalid procedure call or argument", measured with
    /// PowerPoint 16.0 build 20729), and a class that the editor exported to a file has none.
    /// </summary>
    internal const string BaseAttribute = "Attribute VB_Base = \"0{FCFB3D2A-A0FA-1068-A738-08002B3371B5}\"\r\n";

    internal VbaClassModule(string name, string sourceCode)
        : base(name, VbaModuleKind.Class, sourceCode)
    {
    }

    /// <summary>Gets the source code as the writer needs it: with <c>VB_Base</c>, which is added after <c>VB_Name</c> when it is missing.</summary>
    internal static string WithBase(string source)
    {
        const string Name = "Attribute VB_Name";
        if (source.Contains("Attribute VB_Base", StringComparison.OrdinalIgnoreCase))
        {
            return source;
        }

        int start = source.StartsWith(Name, StringComparison.OrdinalIgnoreCase) ? source.IndexOf('\n', StringComparison.Ordinal) + 1 : 0;
        return source[..start] + BaseAttribute + source[start..];
    }
}
