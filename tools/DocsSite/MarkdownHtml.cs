// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using PowerSharp.Import.Markdown.Highlighting;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.DocsSite;

/// <summary>A heading that the list "On this page" shows.</summary>
internal sealed record Heading(int Level, string Id, string Text);

/// <summary>A page in HTML with what the lists and the search need of it.</summary>
internal sealed record Article(string Title, string Html, string Lead, IReadOnlyList<Heading> Headings, string Text);

/// <summary>Writes a Markdown document as HTML. Raw HTML is left out except comments, which nobody sees, so a page can hold nothing that the site did not write.</summary>
internal sealed class MarkdownHtml
{
    private readonly StringBuilder _html = new();
    private readonly StringBuilder _text = new();
    private readonly List<Heading> _headings = [];
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly Func<string, string> _link;
    private readonly Func<string, string?> _term;
    private string _title = "";
    private string _lead = "";

    private MarkdownHtml(Func<string, string> link, Func<string, string?> term)
    {
        (_link, _term) = (link, term);
    }

    /// <param name="markdown">The document. Its first heading is the title of the page.</param>
    /// <param name="link">Turns the destination of a link or picture into the address on the site.</param>
    /// <param name="term">Gives the address of the page about a type or code that stands in the text, or nothing.</param>
    public static Article Convert(string markdown, Func<string, string> link, Func<string, string?>? term = null)
    {
        var writer = new MarkdownHtml(link, term ?? (static _ => null));
        foreach (MarkdownNode node in MarkdownParser.Parse(XmlDocs.ProjectNotes().Replace(markdown.ReplaceLineEndings("\n"), "")).Document.Children)
        {
            writer.Block(node);
        }

        return new Article(writer._title, writer._html.ToString(), writer._lead, writer._headings, writer._text.ToString());
    }

    public static string Escape(string text)
    {
        return WebUtility.HtmlEncode(text);
    }

    /// <summary>The words of an identifier for an address: letters and digits, everything else as a hyphen.</summary>
    public static string Slug(string text)
    {
        var slug = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                _ = slug.Append(char.ToLowerInvariant(c));
            }
            else if (c is ' ' or '-')
            {
                _ = slug.Append('-');
            }
            else if (c == '_')
            {
                _ = slug.Append('_');
            }
        }

        return slug.ToString();
    }

    /// <summary>Colors code at build time, so no page needs a script for it.</summary>
    public static string Code(string code, string language)
    {
        ICodeLexer? lexer = CodeLanguages.Find(language is "shell" ? "bash" : language);
        if (lexer is null)
        {
            return Escape(code);
        }

        var html = new StringBuilder(code.Length * 2);
        int at = 0;
        foreach (CodeToken token in lexer.Read(code))
        {
            _ = html.Append(Escape(code[at..token.Start]));
            _ = html.Append(CultureInfo.InvariantCulture, $"<span class=\"{token.Class switch { TokenClass.Keyword => "k", TokenClass.String => "s", TokenClass.Comment => "c", _ => "n" }}\">");
            _ = html.Append(Escape(code.Substring(token.Start, token.Length))).Append("</span>");
            at = token.Start + token.Length;
        }

        return html.Append(Escape(code[at..])).ToString();
    }

    /// <summary>A block of code with its language and a button that copies it.</summary>
    public static string CodeBlock(string code, string language)
    {
        string name = language switch
        {
            "csharp" => "C#",
            "bash" or "shell" => "Shell",
            "json" => "JSON",
            "xml" => "XML",
            "yaml" => "YAML",
            "js" => "JavaScript",
            "text" or "" => "Text",
            _ => char.ToUpperInvariant(language[0]) + language[1..],
        };
        return $"<figure class=\"code\"><figcaption>{Escape(name)}</figcaption><button type=\"button\" class=\"copy\">Copy</button><pre tabindex=\"0\"><code>{Code(code.TrimEnd('\n'), language)}</code></pre></figure>\n";
    }

    /// <summary>The start of a table in a box that scrolls sideways. The box takes the focus, so that the keyboard can scroll it too, and has the names of the columns.</summary>
    public static string TableStart(params IEnumerable<string> columns)
    {
        return $"<div class=\"table\" tabindex=\"0\" role=\"region\" aria-label=\"Table: {Escape(string.Join(", ", columns))}\"><table>";
    }

    private void Block(MarkdownNode node)
    {
        switch (node)
        {
            case HeadingNode heading:
                WriteHeading(heading);
                break;
            case ParagraphNode when node.Parent is ListItemNode { Parent: ListNode { IsTight: true } }:
                Inlines(node);
                break;
            case ParagraphNode:
                if (_lead.Length == 0)
                {
                    _lead = Plain(node);
                }

                Wrap("p", node);
                _ = _text.Append('\n');
                break;
            case FencedCodeBlockNode code:
                _ = _html.Append(CodeBlock(code.Literal, code.Language));
                break;
            case CodeBlockNode code:
                _ = _html.Append(CodeBlock(code.Literal, "text"));
                break;
            case ListNode list:
                WriteList(list);
                break;
            case BlockQuoteNode:
                _ = _html.Append("<blockquote>");
                Blocks(node);
                _ = _html.Append("</blockquote>\n");
                break;
            case TableNode table:
                WriteTable(table);
                break;
            case ThematicBreakNode:
                _ = _html.Append("<hr>\n");
                break;
            case HtmlBlockNode html when !html.Literal.TrimStart().StartsWith("<!--", StringComparison.Ordinal):
                throw new InvalidDataException($"line {node.Span.StartLine}: raw HTML is not written: {html.Literal.Trim()}");
        }
    }

    private void Blocks(MarkdownNode node)
    {
        foreach (MarkdownNode child in node.Children)
        {
            Block(child);
        }
    }

    private void WriteHeading(HeadingNode heading)
    {
        string text = Plain(heading);
        if (heading.Level == 1 && _title.Length == 0)
        {
            _title = text;
            return;
        }

        string id = Slug(text);
        for (int n = 1; !_ids.Add(id); n++)
        {
            id = string.Create(CultureInfo.InvariantCulture, $"{Slug(text)}-{n}");
        }

        _headings.Add(new Heading(heading.Level, id, text));
        _ = _html.Append(CultureInfo.InvariantCulture, $"<h{heading.Level} id=\"{Escape(id)}\">");
        Inlines(heading);
        _ = _html.Append(CultureInfo.InvariantCulture, $"<a class=\"anchor\" href=\"#{Escape(id)}\" aria-label=\"Link to {Escape(text)}\"></a></h{heading.Level}>\n");
        _ = _text.Append('\n');
    }

    private void WriteList(ListNode list)
    {
        string tag = list.Kind == ListKind.Ordered ? "ol" : "ul";
        _ = _html.Append('<').Append(tag);
        if (list.Kind == ListKind.Ordered && list.StartNumber != 1)
        {
            _ = _html.Append(CultureInfo.InvariantCulture, $" start=\"{list.StartNumber}\"");
        }

        _ = _html.Append(">\n");
        foreach (MarkdownNode item in list.Children)
        {
            _ = _html.Append("<li>");
            Blocks(item);
            _ = _html.Append("</li>\n");
            _ = _text.Append('\n');
        }

        _ = _html.Append("</").Append(tag).Append(">\n");
    }

    private void WriteTable(TableNode table)
    {
        _ = _html.Append(TableStart(table.Children.Cast<TableRowNode>().Where(static row => row.IsHeader).SelectMany(static row => row.Children).Select(Plain)));
        bool body = false;
        foreach (TableRowNode row in table.Children.Cast<TableRowNode>())
        {
            if (!row.IsHeader && !body)
            {
                _ = _html.Append("<tbody>");
                body = true;
            }

            _ = _html.Append(row.IsHeader ? "<thead><tr>" : "<tr>");
            foreach (TableCellNode cell in row.Children.Cast<TableCellNode>())
            {
                string tag = row.IsHeader ? "th" : "td";
                string align = cell.Alignment switch { TableAlignment.Right => " class=\"right\"", TableAlignment.Center => " class=\"center\"", _ => "" };
                _ = _html.Append(CultureInfo.InvariantCulture, $"<{tag}{align}{(row.IsHeader ? " scope=\"col\"" : "")}>");
                Inlines(cell);
                _ = _html.Append(CultureInfo.InvariantCulture, $"</{tag}>");
                _ = _text.Append(' ');
            }

            _ = _html.Append(row.IsHeader ? "</tr></thead>" : "</tr>\n");
        }

        _ = _html.Append(body ? "</tbody></table></div>\n" : "</table></div>\n");
    }

    private void Wrap(string tag, MarkdownNode node)
    {
        _ = _html.Append('<').Append(tag).Append('>');
        Inlines(node);
        _ = _html.Append("</").Append(tag).Append(">\n");
    }

    private void Inlines(MarkdownNode node)
    {
        foreach (MarkdownNode child in node.Children)
        {
            Inline(child);
        }
    }

    private void Inline(MarkdownNode node)
    {
        switch (node)
        {
            case TextNode text:
                Text(text.Literal);
                break;
            case CodeSpanNode code:
                string? target = node.Parent is LinkNode or HeadingNode ? null : _term(code.Literal);
                _ = _html.Append(target is null ? "<code>" : $"<a class=\"term\" href=\"{Escape(target)}\"><code>");
                Text(code.Literal);
                _ = _html.Append(target is null ? "</code>" : "</code></a>");
                break;
            case EmphasisNode:
                Wrapped("em", node);
                break;
            case StrongNode:
                Wrapped("strong", node);
                break;
            case StrikethroughNode:
                Wrapped("del", node);
                break;
            case LinkNode link:
                _ = _html.Append(CultureInfo.InvariantCulture, $"<a href=\"{Escape(_link(link.Destination))}\">");
                Inlines(link);
                _ = _html.Append("</a>");
                break;
            case AutolinkNode link:
                _ = _html.Append(CultureInfo.InvariantCulture, $"<a href=\"{Escape(link.Destination)}\">{Escape(link.Text)}</a>");
                break;
            case ImageNode image:
                _ = _html.Append(CultureInfo.InvariantCulture, $"<img src=\"{Escape(_link(image.Destination))}\" alt=\"{Escape(Plain(image))}\" loading=\"lazy\">");
                break;
            case SoftBreakNode:
                Text(" ");
                break;
            case HardBreakNode:
                _ = _html.Append("<br>");
                break;
            case RawHtmlNode html when !html.Literal.StartsWith("<!--", StringComparison.Ordinal):
                Text(html.Literal);
                break;
        }
    }

    private void Wrapped(string tag, MarkdownNode node)
    {
        _ = _html.Append('<').Append(tag).Append('>');
        Inlines(node);
        _ = _html.Append("</").Append(tag).Append('>');
    }

    private void Text(string text)
    {
        _ = _html.Append(Escape(text));
        _ = _text.Append(text);
    }

    private static string Plain(MarkdownNode node)
    {
        return string.Concat(node.Descendants().Select(static n => n switch
    {
        TextNode text => text.Literal,
        CodeSpanNode code => code.Literal,
        AutolinkNode link => link.Text,
        SoftBreakNode => " ",
        _ => "",
    }));
    }
}
