// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Conformance.Charts.Mapping;

/// <summary>What a test of a mapping row shows.</summary>
[Flags]
internal enum MappingSides
{
    /// <summary>The model has what the file says.</summary>
    Read = 1,

    /// <summary>The file has what the model says.</summary>
    Write = 2,

    /// <summary>Both.</summary>
    Both = Read | Write,
}

/// <summary>Names a row of a mapping table of spec 16 that a test covers. <see cref="ChartMappingCoverageTests"/> collects them (T16.02.04).</summary>
/// <param name="table">The number of the table, such as <c>5.3.1</c>.</param>
/// <param name="row">
/// The element or attribute that the first cell of the row names, such as <c>c:lang@val</c>, or the start of that cell with an asterisk. When more rows of the table name the same one: the start of the cell, a colon, a space and the name.
/// </param>
/// <param name="sides">What the test shows.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class MappingRowAttribute(string table, string row, MappingSides sides) : Attribute
{
    /// <summary>Gets the number of the table.</summary>
    public string Table { get; } = table;

    /// <summary>Gets the element or attribute.</summary>
    public string Row { get; } = row;

    /// <summary>Gets what the test shows.</summary>
    public MappingSides Sides { get; } = sides;
}

/// <summary>A test that runs once for each of <see cref="ChartMappingCases.All"/> and covers the rows that these name.</summary>
/// <param name="sides">What the test shows.</param>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class MappingCasesAttribute(MappingSides sides) : Attribute
{
    /// <summary>Gets what the test shows.</summary>
    public MappingSides Sides { get; } = sides;
}
