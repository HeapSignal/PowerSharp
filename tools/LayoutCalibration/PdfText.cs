// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace PowerSharp.LayoutCalibration;

/// <summary>A glyph of a PDF page: its origin from the left and the top of the page, in points, and its text.</summary>
internal sealed record PdfGlyph(double X, double Y, double Size, string Text)
{
    /// <summary>Gets the name of the font without the tag of a subset.</summary>
    public string Font { get; init; } = string.Empty;

    /// <summary>Gets the advance in points.</summary>
    public double Advance { get; init; }

    /// <summary>Gets the matrix from the em square, with y up, to the page, with y down: xx, xy, yx, yy.</summary>
    public double[] Matrix { get; init; } = [1, 0, 0, 1];

    /// <summary>Gets the width of the stroke when the outline is also stroked, or 0.</summary>
    public double Stroke { get; init; }

    /// <summary>Gets the bounds of the clip: left, top, right and bottom.</summary>
    public double[] Clip { get; init; } = [];
}

/// <summary>A painted path of a PDF page. The points are the ends of its segments and the control points of its curves, from the top left of the page.</summary>
internal sealed record PdfPath(bool IsStroke, string Color, double LineWidth, List<List<(double X, double Y)>> Figures, double[] Clip)
{
    /// <summary>Gets the left, top, right and bottom of the points.</summary>
    public double[] Bounds => Figures.Count == 0
        ? []
        : [Figures.Min(static f => f.Min(static p => p.X)), Figures.Min(static f => f.Min(static p => p.Y)), Figures.Max(static f => f.Max(static p => p.X)), Figures.Max(static f => f.Max(static p => p.Y))];
}

/// <summary>What a PDF page shows.</summary>
internal sealed record PdfPage(List<PdfGlyph> Glyphs, List<PdfPath> Paths);

/// <summary>A minimal reader of the text of a PDF file: the objects, the page tree, the content streams and the text operators.</summary>
internal sealed class PdfText
{
    private readonly byte[] _data;
    private readonly Dictionary<int, object?> _objects = [];
    private readonly Dictionary<int, PdfFont> _fonts = [];

    private PdfText(byte[] data)
    {
        _data = data;
    }

    public static List<PdfPage> Read(byte[] data)
    {
        var pdf = new PdfText(data);
        pdf.ReadObjects();
        Dictionary<string, object?> catalog = pdf._objects.Values.OfType<Dictionary<string, object?>>().First(static d => d.GetValueOrDefault("Type") is "/Catalog");
        var pages = new List<PdfPage>();
        pdf.Walk(pdf.Dictionary(catalog["Pages"]), null, null, pages);
        return pages;
    }

    /// <summary>The lines of a page from the top: glyphs whose baselines are close, in the order of x, without spaces.</summary>
    public static List<(string Text, double Baseline)> Lines(List<PdfGlyph> glyphs, double size)
    {
        var lines = new List<List<PdfGlyph>>();
        foreach (PdfGlyph glyph in glyphs.Where(static g => !string.IsNullOrWhiteSpace(g.Text)).OrderBy(static g => g.Y))
        {
            if (lines.Count == 0 || glyph.Y - lines[^1][0].Y > size * 0.45)
            {
                lines.Add([]);
            }

            lines[^1].Add(glyph);
        }

        return
        [
            .. lines.Select(static line => (
                string.Concat(line.OrderBy(static g => g.X).Select(static g => g.Text)),
                line.GroupBy(static g => Math.Round(g.Y, 2)).OrderByDescending(static g => g.Count()).First().Key)),
        ];
    }

    private void ReadObjects()
    {
        string text = Encoding.Latin1.GetString(_data);
        int at = 0;
        while ((at = text.IndexOf(" obj", at, StringComparison.Ordinal)) >= 0)
        {
            int start = at;
            while (start > 0 && (char.IsAsciiDigit(text[start - 1]) || text[start - 1] == ' '))
            {
                start--;
            }

            at += 4;
            string[] parts = text[start..(at - 4)].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
            {
                continue;
            }

            var lexer = new PdfLexer(_data, at);
            object? value = lexer.Read();
            if (value is Dictionary<string, object?> dictionary && lexer.Read() is PdfKeyword { Name: "stream" })
            {
                int from = lexer.Position;
                from += _data[from] == '\r' ? 2 : 1;
                int to = text.IndexOf("endstream", from, StringComparison.Ordinal);
                value = new PdfStream(dictionary, _data[from..to]);
                at = to;
            }

            _objects[int.Parse(parts[0], CultureInfo.InvariantCulture)] = value;
        }

        foreach (PdfStream stream in _objects.Values.OfType<PdfStream>().Where(static s => s.Dictionary.GetValueOrDefault("Type") is "/ObjStm").ToList())
        {
            byte[] data = Decode(stream);
            int count = (int)(double)stream.Dictionary["N"]!;
            int first = (int)(double)stream.Dictionary["First"]!;
            var header = new PdfLexer(data, 0);
            for (int i = 0; i < count; i++)
            {
                int number = (int)(double)header.Read()!;
                int offset = (int)(double)header.Read()!;
                _objects.TryAdd(number, new PdfLexer(data, first + offset).Read());
            }
        }
    }

    private object? Resolve(object? value)
    {
        return value is PdfReference reference ? _objects.GetValueOrDefault(reference.Number) : value;
    }

    private Dictionary<string, object?> Dictionary(object? value)
    {
        return Resolve(value) switch
        {
            Dictionary<string, object?> dictionary => dictionary,
            PdfStream stream => stream.Dictionary,
            _ => [],
        };
    }

    private static byte[] Decode(PdfStream stream)
    {
        object? filter = stream.Dictionary.GetValueOrDefault("Filter");
        if (filter is null)
        {
            return stream.Data;
        }

        if (filter is not ("/FlateDecode" or List<object?> { Count: 1 }))
        {
            throw new InvalidDataException("The reader decodes FlateDecode streams only.");
        }

        using var inflate = new ZLibStream(new MemoryStream(stream.Data), CompressionMode.Decompress);
        var output = new MemoryStream();
        inflate.CopyTo(output);
        return output.ToArray();
    }

    private void Walk(Dictionary<string, object?> node, Dictionary<string, object?>? resources, List<object?>? box, List<PdfPage> pages)
    {
        resources = node.TryGetValue("Resources", out object? own) ? Dictionary(own) : resources;
        box = node.TryGetValue("MediaBox", out object? size) ? (List<object?>)Resolve(size)! : box;
        if (node.TryGetValue("Kids", out object? kids))
        {
            foreach (object? kid in (List<object?>)Resolve(kids)!)
            {
                Walk(Dictionary(kid), resources, box, pages);
            }

            return;
        }

        var content = new MemoryStream();
        object? contents = Resolve(node.GetValueOrDefault("Contents"));
        foreach (object? part in contents as List<object?> ?? [contents])
        {
            if (Resolve(part) is PdfStream stream)
            {
                content.Write(Decode(stream));
                content.WriteByte((byte)'\n');
            }
        }

        var page = new PdfPage([], []);
        Run(content.ToArray(), resources ?? [], [1, 0, 0, 1, 0, 0], (double)Resolve(box![3])!, page, 0, new State());
        pages.Add(page);
    }

    private static double[] Multiply(double[] a, double[] b)
    {
        return
        [
            (a[0] * b[0]) + (a[1] * b[2]),
            (a[0] * b[1]) + (a[1] * b[3]),
            (a[2] * b[0]) + (a[3] * b[2]),
            (a[2] * b[1]) + (a[3] * b[3]),
            (a[4] * b[0]) + (a[5] * b[2]) + b[4],
            (a[4] * b[1]) + (a[5] * b[3]) + b[5],
        ];
    }

    private void Run(byte[] content, Dictionary<string, object?> resources, double[] ctm, double pageHeight, PdfPage page, int depth, State state)
    {
        Dictionary<string, object?> fonts = Dictionary(resources.GetValueOrDefault("Font"));
        var lexer = new PdfLexer(content, 0);
        var operands = new List<object?>();
        var saved = new Stack<(double[] Matrix, State State)>();
        var figures = new List<List<(double X, double Y)>>();
        bool clips = false;
        double[] matrix = [1, 0, 0, 1, 0, 0];
        double[] lineMatrix = [1, 0, 0, 1, 0, 0];

        (double X, double Y) Point(double x, double y)
        {
            return ((x * ctm[0]) + (y * ctm[2]) + ctm[4], pageHeight - ((x * ctm[1]) + (y * ctm[3]) + ctm[5]));
        }

        void Add(params double[] values)
        {
            for (int i = 0; i + 1 < values.Length && figures.Count > 0; i += 2)
            {
                figures[^1].Add(Point(values[i], values[i + 1]));
            }
        }

        void Paint(bool fill, bool stroke)
        {
            figures.RemoveAll(static f => f.Count < 2);
            if (figures.Count > 0 && fill)
            {
                page.Paths.Add(new PdfPath(false, state.Fill, 0, figures, state.Clip));
            }

            if (figures.Count > 0 && stroke)
            {
                page.Paths.Add(new PdfPath(true, state.Line, state.LineWidth * Math.Sqrt(Math.Abs((ctm[0] * ctm[3]) - (ctm[1] * ctm[2]))), figures, state.Clip));
            }

            if (clips && figures.Count > 0)
            {
                double[] next = new PdfPath(false, string.Empty, 0, figures, []).Bounds;
                state = state with { Clip = [Math.Max(next[0], state.Clip[0]), Math.Max(next[1], state.Clip[1]), Math.Min(next[2], state.Clip[2]), Math.Min(next[3], state.Clip[3])] };
            }

            clips = false;
            figures = [];
        }

        string Color()
        {
            return string.Join(' ', operands.OfType<double>().Select(static v => v.ToString("0.###", CultureInfo.InvariantCulture)));
        }

        double Number(int index)
        {
            return (double)operands[index]!;
        }

        void MoveLine(double x, double y)
        {
            lineMatrix = Multiply([1, 0, 0, 1, x, y], lineMatrix);
            matrix = lineMatrix;
        }

        void Show(object? shown)
        {
            if (state.Font is null || shown is not byte[] bytes)
            {
                return;
            }

            for (int i = 0; i + state.Font.CodeLength <= bytes.Length; i += state.Font.CodeLength)
            {
                int code = state.Font.CodeLength == 2 ? (bytes[i] << 8) | bytes[i + 1] : bytes[i];
                double[] at = Multiply(Multiply([1, 0, 0, 1, 0, state.Rise], matrix), ctm);
                double height = state.Size * Math.Sqrt((at[2] * at[2]) + (at[3] * at[3]));
                double advance = ((state.Font.Widths.GetValueOrDefault(code, state.Font.DefaultWidth) / 1000 * state.Size) + state.Spacing + (state.Font.CodeLength == 1 && code == 32 ? state.WordSpacing : 0)) * state.Scale;
                page.Glyphs.Add(new PdfGlyph(at[4], pageHeight - at[5], height, state.Font.Text.GetValueOrDefault(code, "\uFFFD"))
                {
                    Font = state.Font.Name,
                    Advance = advance * Math.Sqrt((at[0] * at[0]) + (at[1] * at[1])),
                    Matrix = [state.Size * at[0], -state.Size * at[1], state.Size * at[2], -state.Size * at[3]],
                    Stroke = state.Mode is 1 or 2 ? state.LineWidth * Math.Sqrt(Math.Abs((ctm[0] * ctm[3]) - (ctm[1] * ctm[2]))) : 0,
                    Clip = state.Clip,
                });
                matrix = Multiply([1, 0, 0, 1, advance, 0], matrix);
            }
        }

        while (!lexer.AtEnd)
        {
            object? token = lexer.Read();
            if (token is not PdfKeyword keyword)
            {
                operands.Add(token);
                continue;
            }

            switch (keyword.Name)
            {
                case "q":
                    saved.Push((ctm, state));
                    break;
                case "Q" when saved.Count > 0:
                    (ctm, state) = saved.Pop();
                    break;
                case "cm":
                    ctm = Multiply([Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)], ctm);
                    break;
                case "w":
                    state = state with { LineWidth = Number(0) };
                    break;
                case "Tr":
                    state = state with { Mode = (int)Number(0) };
                    break;
                case "g" or "rg" or "k" or "sc" or "scn":
                    state = state with { Fill = Color() };
                    break;
                case "G" or "RG" or "K" or "SC" or "SCN":
                    state = state with { Line = Color() };
                    break;
                case "m":
                    figures.Add([Point(Number(0), Number(1))]);
                    break;
                case "l":
                    Add(Number(0), Number(1));
                    break;
                case "c":
                    Add(Number(0), Number(1), Number(2), Number(3), Number(4), Number(5));
                    break;
                case "v" or "y":
                    Add(Number(0), Number(1), Number(2), Number(3));
                    break;
                case "re":
                    figures.Add([Point(Number(0), Number(1))]);
                    Add(Number(0) + Number(2), Number(1), Number(0) + Number(2), Number(1) + Number(3), Number(0), Number(1) + Number(3));
                    break;
                case "W" or "W*":
                    clips = true;
                    break;
                case "f" or "F" or "f*":
                    Paint(fill: true, stroke: false);
                    break;
                case "S" or "s":
                    Paint(fill: false, stroke: true);
                    break;
                case "B" or "B*" or "b" or "b*":
                    Paint(fill: true, stroke: true);
                    break;
                case "n":
                    Paint(fill: false, stroke: false);
                    break;
                case "BT":
                    matrix = lineMatrix = [1, 0, 0, 1, 0, 0];
                    break;
                case "Tf":
                    state = state with { Size = Number(1) };
                    state = state with { Font = Font(fonts.GetValueOrDefault(((string)operands[0]!)[1..])) };
                    break;
                case "Tc":
                    state = state with { Spacing = Number(0) };
                    break;
                case "Tw":
                    state = state with { WordSpacing = Number(0) };
                    break;
                case "Tz":
                    state = state with { Scale = Number(0) / 100 };
                    break;
                case "TL":
                    state = state with { Leading = Number(0) };
                    break;
                case "Ts":
                    state = state with { Rise = Number(0) };
                    break;
                case "Tm":
                    matrix = lineMatrix = [Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)];
                    break;
                case "Td":
                    MoveLine(Number(0), Number(1));
                    break;
                case "TD":
                    state = state with { Leading = -Number(1) };
                    MoveLine(Number(0), Number(1));
                    break;
                case "T*":
                    MoveLine(0, -state.Leading);
                    break;
                case "Tj":
                    Show(operands[0]);
                    break;
                case "'":
                    MoveLine(0, -state.Leading);
                    Show(operands[0]);
                    break;
                case "\"":
                    state = state with { WordSpacing = Number(0) };
                    state = state with { Spacing = Number(1) };
                    MoveLine(0, -state.Leading);
                    Show(operands[2]);
                    break;
                case "TJ":
                    foreach (object? part in (List<object?>)operands[0]!)
                    {
                        if (part is double adjust)
                        {
                            matrix = Multiply([1, 0, 0, 1, -adjust / 1000 * state.Size * state.Scale, 0], matrix);
                        }
                        else
                        {
                            Show(part);
                        }
                    }

                    break;
                case "Do" when depth < 8 && Resolve(Dictionary(resources.GetValueOrDefault("XObject")).GetValueOrDefault(((string)operands[0]!)[1..])) is PdfStream form
                    && form.Dictionary.GetValueOrDefault("Subtype") is "/Form":
                    double[] formMatrix = Resolve(form.Dictionary.GetValueOrDefault("Matrix")) is List<object?> m ? [.. m.Select(static v => (double)v!)] : [1, 0, 0, 1, 0, 0];
                    Run(Decode(form), Dictionary(form.Dictionary.GetValueOrDefault("Resources")), Multiply(formMatrix, ctm), pageHeight, page, depth + 1, state);
                    break;
                default:
                    break;
            }

            operands.Clear();
        }
    }

    private PdfFont Font(object? reference)
    {
        return reference is PdfReference { Number: int number } ? _fonts.TryGetValue(number, out PdfFont? known) ? known : _fonts[number] = ReadFont(reference) : ReadFont(reference);
    }

    private PdfFont ReadFont(object? reference)
    {
        Dictionary<string, object?> font = Dictionary(reference);
        string name = Resolve(font.GetValueOrDefault("BaseFont")) as string ?? "/";
        var result = new PdfFont { Name = name[(name.IndexOf('+', StringComparison.Ordinal) is var tag and > 0 ? tag + 1 : 1)..], CodeLength = font.GetValueOrDefault("Subtype") is "/Type0" ? 2 : 1 };
        if (result.CodeLength == 2)
        {
            Dictionary<string, object?> descendant = Dictionary(((List<object?>)Resolve(font["DescendantFonts"])!)[0]);
            result.DefaultWidth = Resolve(descendant.GetValueOrDefault("DW")) as double? ?? 1000;
            List<object?> widths = Resolve(descendant.GetValueOrDefault("W")) as List<object?> ?? [];
            for (int i = 0; i + 1 < widths.Count;)
            {
                int first = (int)(double)widths[i]!;
                if (Resolve(widths[i + 1]) is List<object?> list)
                {
                    for (int k = 0; k < list.Count; k++)
                    {
                        result.Widths[first + k] = (double)list[k]!;
                    }

                    i += 2;
                }
                else
                {
                    for (int code = first; code <= (int)(double)widths[i + 1]!; code++)
                    {
                        result.Widths[code] = (double)widths[i + 2]!;
                    }

                    i += 3;
                }
            }
        }
        else if (Resolve(font.GetValueOrDefault("Widths")) is List<object?> simple)
        {
            int first = (int)(double)Resolve(font["FirstChar"])!;
            for (int k = 0; k < simple.Count; k++)
            {
                result.Widths[first + k] = (double)Resolve(simple[k])!;
                result.Text[first + k] = ((char)(first + k)).ToString();
            }
        }

        if (Resolve(font.GetValueOrDefault("ToUnicode")) is PdfStream map)
        {
            ReadUnicodeMap(Decode(map), result.Text);
        }

        return result;
    }

    private static void ReadUnicodeMap(byte[] data, Dictionary<int, string> text)
    {
        static int Code(object? value)
        {
            return ((byte[])value!).Aggregate(0, static (code, b) => (code << 8) | b);
        }

        static string Unicode(object? value)
        {
            return Encoding.BigEndianUnicode.GetString((byte[])value!);
        }

        var lexer = new PdfLexer(data, 0);
        var operands = new List<object?>();
        while (!lexer.AtEnd)
        {
            object? token = lexer.Read();
            if (token is not PdfKeyword keyword)
            {
                operands.Add(token);
                continue;
            }

            if (keyword.Name == "endbfchar")
            {
                for (int i = 0; i + 1 < operands.Count; i += 2)
                {
                    text[Code(operands[i])] = Unicode(operands[i + 1]);
                }
            }
            else if (keyword.Name == "endbfrange")
            {
                for (int i = 0; i + 2 < operands.Count; i += 3)
                {
                    int from = Code(operands[i]);
                    for (int code = from; code <= Code(operands[i + 1]); code++)
                    {
                        if (operands[i + 2] is List<object?> list)
                        {
                            text[code] = Unicode(list[code - from]);
                        }
                        else
                        {
                            string first = Unicode(operands[i + 2]);
                            text[code] = first[..^1] + (char)(first[^1] + code - from);
                        }
                    }
                }
            }

            operands.Clear();
        }
    }

    // The part of the graphics state that this reader follows.
    private sealed record State
    {
        public PdfFont? Font { get; init; }

        public double Size { get; init; }

        public double Spacing { get; init; }

        public double WordSpacing { get; init; }

        public double Scale { get; init; } = 1;

        public double Leading { get; init; }

        public double Rise { get; init; }

        public int Mode { get; init; }

        public double LineWidth { get; init; } = 1;

        public string Fill { get; init; } = "0";

        public string Line { get; init; } = "0";

        public double[] Clip { get; init; } = [double.MinValue, double.MinValue, double.MaxValue, double.MaxValue];
    }

    private sealed class PdfFont
    {
        public string Name { get; init; } = string.Empty;

        public int CodeLength { get; init; }

        public double DefaultWidth { get; set; }

        public Dictionary<int, double> Widths { get; } = [];

        public Dictionary<int, string> Text { get; } = [];
    }
}

internal sealed record PdfReference(int Number);

internal sealed record PdfKeyword(string Name);

internal sealed record PdfStream(Dictionary<string, object?> Dictionary, byte[] Data);

/// <summary>The objects of PDF syntax: numbers as double, names as "/Name", strings as bytes, arrays, dictionaries and keywords.</summary>
internal sealed class PdfLexer(byte[] data, int position)
{
    public int Position { get; private set; } = position;

    public bool AtEnd
    {
        get
        {
            Skip();
            return Position >= data.Length;
        }
    }

    public object? Read()
    {
        if (AtEnd)
        {
            return new PdfKeyword(string.Empty);
        }

        byte c = data[Position];
        if (c == '/')
        {
            Position++;
            return "/" + Word();
        }

        if (c == '(')
        {
            return Literal();
        }

        if (c == '<' && Position + 1 < data.Length && data[Position + 1] == '<')
        {
            Position += 2;
            var dictionary = new Dictionary<string, object?>(StringComparer.Ordinal);
            while (Read() is string name && name.StartsWith('/'))
            {
                dictionary[name[1..]] = Read();
            }

            return dictionary;
        }

        if (c == '<')
        {
            int end = Array.IndexOf(data, (byte)'>', Position);
            string hex = new([.. Encoding.ASCII.GetString(data, Position + 1, end - Position - 1).Where(char.IsAsciiHexDigit)]);
            Position = end + 1;
            return Convert.FromHexString(hex.Length % 2 == 0 ? hex : hex + "0");
        }

        if (c == '[')
        {
            Position++;
            var list = new List<object?>();
            while (!AtEnd && data[Position] != ']')
            {
                list.Add(Read());
            }

            Position++;
            return list;
        }

        if (c is (byte)'>' or (byte)']' or (byte)'{' or (byte)'}' or (byte)')')
        {
            Position += c == '>' && Position + 1 < data.Length && data[Position + 1] == '>' ? 2 : 1;
            return new PdfKeyword(">>");
        }

        string word = Word();
        if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            return word switch { "true" => true, "false" => false, "null" => null, _ => new PdfKeyword(word) };
        }

        // "12 0 R" is a reference.
        int after = Position;
        Skip();
        string generation = Word();
        Skip();
        if (generation.Length > 0 && generation.All(char.IsAsciiDigit) && Word() == "R")
        {
            return new PdfReference((int)number);
        }

        Position = after;
        return number;
    }

    private void Skip()
    {
        while (Position < data.Length)
        {
            if (data[Position] == '%')
            {
                while (Position < data.Length && data[Position] is not ((byte)'\r' or (byte)'\n'))
                {
                    Position++;
                }
            }
            else if (data[Position] is 0 or 9 or 10 or 12 or 13 or 32)
            {
                Position++;
            }
            else
            {
                return;
            }
        }
    }

    private string Word()
    {
        int start = Position;
        while (Position < data.Length && data[Position] is not (0 or 9 or 10 or 12 or 13 or 32 or (byte)'/' or (byte)'[' or (byte)']' or (byte)'<' or (byte)'>' or (byte)'(' or (byte)')' or (byte)'{' or (byte)'}' or (byte)'%'))
        {
            Position++;
        }

        return Encoding.ASCII.GetString(data, start, Position - start);
    }

    private byte[] Literal()
    {
        var bytes = new List<byte>();
        int depth = 0;
        while (Position < data.Length)
        {
            byte c = data[Position++];
            if (c == '(' && depth++ == 0)
            {
                continue;
            }

            if (c == ')' && --depth == 0)
            {
                break;
            }

            if (c == '\\')
            {
                c = data[Position++];
                if (c is >= (byte)'0' and <= (byte)'7')
                {
                    int value = c - '0';
                    for (int i = 0; i < 2 && data[Position] is >= (byte)'0' and <= (byte)'7'; i++)
                    {
                        value = (value * 8) + data[Position++] - '0';
                    }

                    c = (byte)value;
                }
                else if (c is (byte)'\r' or (byte)'\n')
                {
                    continue;
                }
                else
                {
                    c = c switch { (byte)'n' => 10, (byte)'r' => 13, (byte)'t' => 9, (byte)'b' => 8, (byte)'f' => 12, _ => c };
                }
            }

            bytes.Add(c);
        }

        return [.. bytes];
    }
}
