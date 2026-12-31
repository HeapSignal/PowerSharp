#!/usr/bin/env dotnet
// Av1TablesGen: takes the constant tables of the AV1 decoder from the text of the AV1 specification (T14.11.01).
//
//   dotnet run tools/Av1TablesGen/Av1TablesGen.cs -- [--check] [--root <dir>] [--spec <file>]
//
// Input is the HTML form of the AV1 Bitstream & Decoding Process Specification (docs/standards/README.md, key av1-spec),
// by default docs/standards/cache/av1/av1-spec.html, which git ignores. Output:
//
//   src/PowerSharp.Imaging/Codecs/Avif/Av1Tables.g.cs        scans, quantizers, filters, weights
//   src/PowerSharp.Imaging/Codecs/Avif/Av1DefaultCdfs.g.cs   the default probabilities that key frames use
//
// What is changed on the way, each time with a check that nothing is lost:
//   - A probability f is written as 32768 - f, the form that the symbol decoder compares with; the last value of each
//     list, a counter, stays as it is.
//   - Of the quantizer matrices only the 32x32 and 32x16 ones are written, the 32x32 ones as a triangle. All others follow
//     from them by section 9.5.2; the tool derives all of them again and compares them with the table of section 9.5.3.
//
// Options:
//   --check   write nothing; exit 1 when a committed file differs from a regeneration
//
// Exit codes: 0 success, 1 difference or invalid data, 2 usage or input error. The tool reads local files only.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

return Av1TablesTool.Run(args, Console.Out, Console.Error);

/// <summary>The command line of the tool.</summary>
internal static partial class Av1TablesTool
{
    private const string OutputFolder = "src/PowerSharp.Imaging/Codecs/Avif";

    /// <summary>Tables of the specification, the C# type of the elements and what they are.</summary>
    private static readonly (string Name, string Type, string Text)[] Plain =
    [
        ("Dc_Qlookup", "short", "Section 7.12.2: the DC quantizers, 256 for each of 8, 10 and 12 bits."),
        ("Ac_Qlookup", "short", "Section 7.12.2: the AC quantizers, 256 for each of 8, 10 and 12 bits."),
        ("Cos128_Lookup", "short", "Section 7.13.2.2: 4096 cos(i pi / 128)."),
        ("Transform_Row_Shift", "byte", "Section 7.13.3: the shift after the row transforms, by transform size."),
        ("Subpel_Filters", "sbyte", "Section 7.11.3.4: 6 filters of 16 positions of 8 taps."),
        ("Upscale_Filter", "short", "Section 7.16: 64 positions of 8 taps for super resolution."),
        ("Sgr_Params", "byte", "Section 7.17.3: radius and strength of both passes of the self-guided filter."),
        ("Dr_Intra_Derivative", "short", "Section 9.3: the step of the directional predictors, by angle."),
        ("Intra_Filter_Taps", "sbyte", "Section 9.3: 5 modes of 8 positions of 7 taps for recursive intra prediction."),
        ("Sm_Weights_Tx_4x4", "byte", "Section 9.3: smooth prediction weights for 4 samples."),
        ("Sm_Weights_Tx_8x8", "byte", "Section 9.3: smooth prediction weights for 8 samples."),
        ("Sm_Weights_Tx_16x16", "byte", "Section 9.3: smooth prediction weights for 16 samples."),
        ("Sm_Weights_Tx_32x32", "byte", "Section 9.3: smooth prediction weights for 32 samples."),
        ("Sm_Weights_Tx_64x64", "byte", "Section 9.3: smooth prediction weights for 64 samples."),
        ("Coeff_Base_Ctx_Offset", "byte", "Section 8.3.2: context offsets of coeff_base, 5 rows of 5 for each transform size."),
        ("Gaussian_Sequence", "short", "Section 9.3: the random numbers of the film grain."),
        ("Default_Scan_4x4", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_4x8", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_8x4", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_8x8", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_8x16", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_16x8", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_16x16", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_16x32", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_32x16", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_32x32", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_4x16", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_16x4", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_8x32", "ushort", "Section 9.2: scan order."),
        ("Default_Scan_32x8", "ushort", "Section 9.2: scan order."),
    ];

    /// <summary>The sizes whose column and row scans the decoder computes; the tool checks that the table says the same.</summary>
    private static readonly (int Width, int Height)[] LineScans = [(4, 4), (4, 8), (8, 4), (8, 8), (8, 16), (16, 8), (16, 16), (4, 16), (16, 4)];

    /// <summary>Default probabilities of everything but coefficients. "Copies" is how often the decoder keeps the list.</summary>
    private static readonly (string Name, int Copies)[] Modes =
    [
        ("Intra_Frame_Y_Mode", 1), ("Uv_Mode_Cfl_Not_Allowed", 1), ("Uv_Mode_Cfl_Allowed", 1), ("Angle_Delta", 1), ("Intrabc", 1),
        ("Partition_W8", 1), ("Partition_W16", 1), ("Partition_W32", 1), ("Partition_W64", 1), ("Partition_W128", 1),
        ("Tx_8x8", 1), ("Tx_16x16", 1), ("Tx_32x32", 1), ("Tx_64x64", 1), ("Txfm_Split", 1),
        ("Filter_Intra_Mode", 1), ("Filter_Intra", 1), ("Segment_Id", 1), ("Skip", 1),
        ("Mv_Joint", 1), ("Mv_Class", 1), ("Mv_Sign", 2), ("Mv_Class0_Bit", 2), ("Mv_Bit", 2),
        ("Palette_Y_Size", 1), ("Palette_Uv_Size", 1), ("Palette_Y_Mode", 1), ("Palette_Uv_Mode", 1),
        ("Palette_Size_2_Y_Color", 1), ("Palette_Size_3_Y_Color", 1), ("Palette_Size_4_Y_Color", 1), ("Palette_Size_5_Y_Color", 1),
        ("Palette_Size_6_Y_Color", 1), ("Palette_Size_7_Y_Color", 1), ("Palette_Size_8_Y_Color", 1),
        ("Palette_Size_2_Uv_Color", 1), ("Palette_Size_3_Uv_Color", 1), ("Palette_Size_4_Uv_Color", 1), ("Palette_Size_5_Uv_Color", 1),
        ("Palette_Size_6_Uv_Color", 1), ("Palette_Size_7_Uv_Color", 1), ("Palette_Size_8_Uv_Color", 1),
        ("Delta_Q", 1), ("Delta_Lf", 5),
        ("Intra_Tx_Type_Set1", 1), ("Intra_Tx_Type_Set2", 1), ("Inter_Tx_Type_Set1", 1), ("Inter_Tx_Type_Set2", 1), ("Inter_Tx_Type_Set3", 1),
        ("Cfl_Sign", 1), ("Cfl_Alpha", 1), ("Use_Wiener", 1), ("Use_Sgrproj", 1), ("Restoration_Type", 1),
    ];

    /// <summary>Default probabilities of coefficients: each table starts with a dimension of 4 quantizer ranges.</summary>
    private static readonly string[] Coefficients =
    [
        "Txb_Skip", "Eob_Pt_16", "Eob_Pt_32", "Eob_Pt_64", "Eob_Pt_128", "Eob_Pt_256", "Eob_Pt_512", "Eob_Pt_1024", "Eob_Extra",
        "Dc_Sign", "Coeff_Base_Eob", "Coeff_Base", "Coeff_Br",
    ];

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? root = null;
        string? spec = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "--spec" when i + 1 < args.Length:
                    spec = args[++i];
                    break;
                default:
                    error.WriteLine($"Unknown argument '{args[i]}'. See the comment at the top of the tool.");
                    return 2;
            }
        }

        root ??= FindRoot();
        if (root is null)
        {
            error.WriteLine("No folder with PowerSharp.slnx found; pass --root.");
            return 2;
        }

        spec ??= Path.Combine(root, "docs/standards/cache/av1/av1-spec.html");
        if (!File.Exists(spec))
        {
            error.WriteLine("The specification is not in the cache; see docs/standards/README.md, key av1-spec.");
            return 2;
        }

        try
        {
            Dictionary<string, Table> tables = Read(File.ReadAllText(spec));
            bool same = true;
            foreach ((string name, string text) in new[] { ("Av1Tables.g.cs", WriteTables(tables)), ("Av1DefaultCdfs.g.cs", WriteCdfs(tables)) })
            {
                string path = Path.Combine(root, OutputFolder, name);
                bool equal = File.Exists(path) && File.ReadAllText(path) == text;
                same &= equal;
                if (!equal && !check)
                {
                    File.WriteAllText(path, text);
                }

                output.WriteLine($"{name}: {(equal ? "unchanged" : check ? "differs" : "written")}");
            }

            return same || !check ? 0 : 1;
        }
        catch (InvalidDataException problem)
        {
            error.WriteLine(problem.Message);
            return 1;
        }
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? folder = new(Environment.CurrentDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
            {
                return folder.FullName;
            }
        }

        return null;
    }

    /// <summary>A table: its values in reading order and the length of the innermost lists.</summary>
    private sealed record Table(int[] Values, int RowLength);

    /// <summary>Reads each "Name[ a ][ b ] = { ... }" of the code blocks whose values are all numbers.</summary>
    private static Dictionary<string, Table> Read(string html)
    {
        var tables = new Dictionary<string, Table>(StringComparer.Ordinal);
        foreach (Match block in CodeBlock().Matches(html))
        {
            string code = WebUtility.HtmlDecode(Tag().Replace(block.Groups[1].Value, string.Empty));
            code = Comment().Replace(code, " ");
            foreach (Match head in TableHead().Matches(code))
            {
                int start = head.Index + head.Length - 1;
                int depth = 0;
                int end = start;
                for (; end < code.Length; end++)
                {
                    depth += code[end] == '{' ? 1 : code[end] == '}' ? -1 : 0;
                    if (depth == 0)
                    {
                        break;
                    }
                }

                string body = code[start..Math.Min(end + 1, code.Length)];
                int inner = body.LastIndexOf('{');
                string last = body[(inner + 1)..body.IndexOf('}', inner)];
                if (Numbers(body.Replace('{', ',').Replace('}', ',')) is { } values)
                {
                    tables[head.Groups[1].Value] = new Table(values, Numbers(last)!.Length);
                }
            }
        }

        return tables;
    }

    /// <summary>The values of a list with commas, or null when one is a name.</summary>
    private static int[]? Numbers(string list)
    {
        var values = new List<int>();
        foreach (string part in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int product = 1;
            foreach (string factor in part.Split('*', StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(factor, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
                {
                    return null;
                }

                product *= value;
            }

            values.Add(product);
        }

        return [.. values];
    }

    private static Table Get(Dictionary<string, Table> tables, string name)
    {
        return tables.TryGetValue(name, out Table? table) ? table : throw new InvalidDataException($"The specification has no table {name}.");
    }

    private static string WriteTables(Dictionary<string, Table> tables)
    {
        var text = new StringBuilder();
        WriteHead(text, "Av1Tables", "Constant tables of the AV1 specification.");
        foreach ((string name, string type, string comment) in Plain)
        {
            WriteTable(text, Pascal(name), type, comment, Get(tables, name).Values);
        }

        foreach ((int width, int height) in LineScans)
        {
            CheckLineScans(tables, width, height);
        }

        (int[] square, int[] wide) = PackMatrices(Get(tables, "Quantizer_Matrix").Values, Get(tables, "Qm_Offset").Values);
        WriteTable(text, "QuantizerMatrixSquare", "byte", "Section 9.5.3: the lower triangles (528 values) of the 32x32 quantizer matrices, luma and chroma of 15 levels.", square);
        WriteTable(text, "QuantizerMatrixWide", "byte", "Section 9.5.3: the 32x16 quantizer matrices (512 values), luma and chroma of 15 levels.", wide);
        return Finish(text);
    }

    private static void CheckLineScans(Dictionary<string, Table> tables, int width, int height)
    {
        int[] rows = Get(tables, $"Mrow_Scan_{width}x{height}").Values;
        int[] columns = Get(tables, $"Mcol_Scan_{width}x{height}").Values;
        for (int i = 0; i < width * height; i++)
        {
            if (rows[i] != i || columns[i] != (i % height * width) + (i / height))
            {
                throw new InvalidDataException($"The line scans of {width}x{height} do not run along rows and columns.");
            }
        }
    }

    /// <summary>Keeps the fundamental matrices and proves that section 9.5.2 gives all the others.</summary>
    private static (int[] Square, int[] Wide) PackMatrices(int[] all, int[] offsets)
    {
        const int Total = 3344;
        int[] widths = [4, 8, 16, 32, 64, 4, 8, 8, 16, 16, 32, 32, 64, 4, 16, 8, 32, 16, 64];
        int[] heights = [4, 8, 16, 32, 64, 8, 4, 16, 8, 32, 16, 64, 32, 16, 4, 32, 8, 64, 16];
        if (all.Length != 15 * 2 * Total || offsets.Length != widths.Length)
        {
            throw new InvalidDataException("The quantizer matrices have another size than expected.");
        }

        var square = new List<int>();
        var wide = new List<int>();
        for (int set = 0; set < 30; set++)
        {
            ReadOnlySpan<int> matrices = all.AsSpan(set * Total, Total);
            ReadOnlySpan<int> full = matrices.Slice(offsets[3], 1024);
            ReadOnlySpan<int> half = matrices.Slice(offsets[10], 512);
            for (int row = 0; row < 32; row++)
            {
                for (int column = 0; column <= row; column++)
                {
                    square.Add(full[(row * 32) + column]);
                }
            }

            wide.AddRange(half);
            for (int size = 0; size < widths.Length; size++)
            {
                int width = Math.Min(widths[size], 32);
                int height = Math.Min(heights[size], 32);
                for (int row = 0; row < height; row++)
                {
                    for (int column = 0; column < width; column++)
                    {
                        int expected = matrices[offsets[size] + (row * width) + column];
                        if (Derive(full, half, width, height, row, column) != expected)
                        {
                            throw new InvalidDataException($"Section 9.5.2 does not give matrix {set}, size {width}x{height}.");
                        }
                    }
                }
            }
        }

        return ([.. square], [.. wide]);
    }

    /// <summary>Section 9.5.2, with the 16x32 matrix as the transpose of the 32x16 one and the 32x32 one from its triangle.</summary>
    private static int Derive(ReadOnlySpan<int> full, ReadOnlySpan<int> half, int width, int height, int row, int column)
    {
        int fullWidth = width >= height ? 32 : 16;
        int fullHeight = width <= height ? 32 : 16;
        int ratioX = fullWidth / width;
        int ratioY = fullHeight / height;
        int x = (ratioX * column) + ((ratioX + 1) / 2) - 1;
        int y = (ratioY * row) + ((ratioY + 1) / 2) - 1;
        return width == height ? full[(Math.Max(x, y) * 32) + Math.Min(x, y)] : width > height ? half[(y * 32) + x] : half[(x * 32) + y];
    }

    private static string WriteCdfs(Dictionary<string, Table> tables)
    {
        var text = new StringBuilder();
        WriteHead(text, "Av1DefaultCdfs", "Section 9.4: the default probabilities of the symbols of key frames, each as 32768 minus the value of the specification.");
        text.Append("    // One array holds all probabilities of a context: first those of modes, then those of coefficients. A constant is where\n");
        text.Append("    // a table starts, one with \"Length\" how many values one list has, its counter included.\n");
        var modes = new List<int>();
        foreach ((string name, int copies) in Modes)
        {
            Table table = Get(tables, $"Default_{name}_Cdf");
            WriteOffset(text, name, modes.Count, table.RowLength);
            for (int copy = 0; copy < copies; copy++)
            {
                modes.AddRange(Invert(table, $"Default_{name}_Cdf"));
            }
        }

        int start = modes.Count;
        var sets = new List<int>[4];
        for (int set = 0; set < 4; set++)
        {
            sets[set] = [];
            foreach (string name in Coefficients)
            {
                Table table = Get(tables, $"Default_{name}_Cdf");
                int length = table.Values.Length / 4;
                if (set == 0)
                {
                    WriteOffset(text, name, start + sets[0].Count, table.RowLength);
                }

                sets[set].AddRange(Invert(table, $"Default_{name}_Cdf").AsSpan(set * length, length));
            }
        }

        text.Append(CultureInfo.InvariantCulture, $"    public const int CoefficientsStart = {start};\n");
        text.Append(CultureInfo.InvariantCulture, $"    public const int CoefficientsSize = {sets[0].Count};\n");
        text.Append(CultureInfo.InvariantCulture, $"    public const int Size = {start + sets[0].Count};\n\n");
        WriteTable(text, "Modes", "ushort", "The probabilities of everything but coefficients.", modes);
        WriteTable(text, "Coefficients", "ushort", "The probabilities of coefficients, for four ranges of the quantizer index.", [.. sets[0], .. sets[1], .. sets[2], .. sets[3]]);
        return Finish(text);
    }

    private static void WriteOffset(StringBuilder text, string name, int offset, int length)
    {
        text.Append(CultureInfo.InvariantCulture, $"    public const int {Pascal(name)} = {offset};\n");
        text.Append(CultureInfo.InvariantCulture, $"    public const int {Pascal(name)}Length = {length};\n");
    }

    private static int[] Invert(Table table, string name)
    {
        int[] values = [.. table.Values];
        int length = table.RowLength;
        if (values.Length % length != 0)
        {
            throw new InvalidDataException($"{name} has lists of different lengths.");
        }

        for (int start = 0; start < values.Length; start += length)
        {
            int last = 0;
            for (int i = start; i < start + length - 1; i++)
            {
                if (values[i] < last)
                {
                    throw new InvalidDataException($"{name} falls.");
                }

                last = values[i];
                values[i] = 32768 - last;
            }

            if (last != 32768 || values[start + length - 1] != 0)
            {
                throw new InvalidDataException($"{name} does not end with 32768, 0.");
            }
        }

        return values;
    }

    private static void WriteHead(StringBuilder text, string type, string summary)
    {
        text.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n");
        text.Append("// <auto-generated/>\n");
        text.Append("// Written by tools/Av1TablesGen from the text of the AV1 Bitstream & Decoding Process Specification. Do not edit.\n");
        text.Append("using System;\n\nnamespace PowerSharp.Imaging.Codecs.Avif;\n\n");
        text.Append(CultureInfo.InvariantCulture, $"/// <summary>{summary}</summary>\ninternal static class {type}\n{{\n");
    }

    private static string Finish(StringBuilder text)
    {
        while (text[^1] == '\n')
        {
            text.Length--;
        }

        return text.Append("\n}\n").ToString();
    }

    private static void WriteTable(StringBuilder text, string name, string type, string comment, IReadOnlyList<int> values)
    {
        (int low, int high) = type switch
        {
            "byte" => (0, 255),
            "sbyte" => (-128, 127),
            "short" => (-32768, 32767),
            _ => (0, 65535),
        };
        if (values.Any(value => value < low || value > high))
        {
            // The middle position of a filter has a tap of 128.
            type = type == "sbyte" ? "short" : throw new InvalidDataException($"{name} does not fit {type}.");
        }

        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>{comment}</summary>\n    public static ReadOnlySpan<{type}> {name} =>\n    [");
        for (int i = 0; i < values.Count; i++)
        {
            text.Append(i % 32 == 0 ? "\n        " : " ").Append(values[i].ToString(CultureInfo.InvariantCulture)).Append(',');
        }

        text.Append("\n    ];\n\n");
    }

    private static string Pascal(string name)
    {
        return name.Replace("_", string.Empty, StringComparison.Ordinal);
    }

    [GeneratedRegex("<pre[^>]*>(.*?)</pre>", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"\b([A-Z][A-Za-z0-9_]*)\s*(?:\[[^\]]*\]\s*)+=\s*\{")]
    private static partial Regex TableHead();
}
