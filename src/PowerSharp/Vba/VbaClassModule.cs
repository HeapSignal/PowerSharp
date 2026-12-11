// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba;

/// <summary>A class module, <see cref="VbaModuleKind.Class"/>.</summary>
public sealed class VbaClassModule : MacroModule
{
    internal VbaClassModule(string name, string sourceCode)
        : base(name, VbaModuleKind.Class, sourceCode)
    {
    }
}
