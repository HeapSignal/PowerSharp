// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The styles that a shape and its text had in the file, by the names that they have in the part that is written.</summary>
/// <param name="StyleName">The style of the shape, or <see langword="null"/> when it had none.</param>
/// <param name="IsPresentation">Whether the style is a presentation style.</param>
/// <param name="TextStyleName"><c>draw:text-style-name</c>, or <see langword="null"/>.</param>
/// <param name="Names">The styles of the paragraphs and of their items; one without a style is not in it.</param>
internal sealed record OdfKeptLook(string? StyleName, bool IsPresentation, string? TextStyleName, OdfKeptNames Names);

/// <summary>The names of the styles of the paragraphs, the runs and the lists of a text that is as it was loaded.</summary>
internal sealed class OdfKeptNames() : Dictionary<ModelNode, string>(ReferenceEqualityComparer.Instance)
{
    /// <summary>Gets the list items around each paragraph that is in a list.</summary>
    internal Dictionary<ModelNode, IReadOnlyList<OdfSourceListItem>> Lists { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Gets the names in the new document of the list styles that the lists use.</summary>
    internal Dictionary<string, string> ListStyles { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Gives a shape that has not changed since the load the automatic styles that it had in the ODF file (FR-ODP-371). They say more than the model holds: which values are stated and which are inherited, and the
/// properties that have no place in it. It is all or nothing for a shape, because the styles of its text count on the style of the shape. A shape whose text has a formula as its content, or whose style names something that the file does not have, gets new styles.
/// </summary>
/// <param name="shapes">The shapes of the file.</param>
/// <param name="kept">The styles of the file.</param>
/// <param name="part">The part of the file that the shapes come from.</param>
/// <param name="styles">The automatic styles of the part that is written.</param>
/// <param name="graphics">Writes the gradients and the like.</param>
/// <param name="hasPresentationStyle">Tells whether a presentation style is written.</param>
internal sealed class OdfStyleKeeper(
    OdfSourceShapes shapes, OdfKeptStyles kept, OdfStyleSource part, AutomaticStyleTable styles, OdfGraphicStyleWriter graphics, Func<string, bool> hasPresentationStyle)
{
    private const string CellFamily = "table-cell";

    private readonly Dictionary<(string Family, string Name, string? Page), string?> _written = [];

    /// <summary>Finds the styles of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="page">The presentation styles of the master page that the shape is written for, when that is not the one of the file: the notes master is written into each.</param>
    /// <returns>The styles, or <see langword="null"/> when the shape needs new ones.</returns>
    internal OdfKeptLook? Find(Shape shape, OutlineStyleSet? page = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (kept.Index is null || !shapes.IsUnchanged(shape)
            || StyleNameMemory.TryGet(shape, OdfNamespace.Draw, "class-names", out _) || StyleNameMemory.TryGet(shape, OdfNamespace.Presentation, "class-names", out _))
        {
            return null;
        }

        bool isPresentation = StyleNameMemory.TryGet(shape, OdfNamespace.Presentation, "style-name", out string source);
        string? name = null;
        if ((isPresentation || StyleNameMemory.TryGet(shape, OdfNamespace.Draw, "style-name", out source))
            && (name = Write(isPresentation ? "presentation" : "graphic", source, page)) is null)
        {
            return null;
        }

        string? textStyle = null;
        if (StyleNameMemory.TryGet(shape, OdfNamespace.Draw, "text-style-name", out source) && (textStyle = Write("paragraph", source)) is null)
        {
            return null;
        }

        // The text of a formula is an object of its own.
        return (shapes.FindContent(shape) is null ? NamesOf((shape as VectorShape)?.TextBody) : new OdfKeptNames()) is { } names ? new OdfKeptLook(name, isPresentation, textStyle, names) : null;
    }

    /// <summary>Finds the styles of a cell that has an automatic style of its own. The look of the others comes from the template of the table, which is written as the model has it.</summary>
    /// <param name="table">The table.</param>
    /// <param name="cell">The cell.</param>
    /// <returns>The styles, or <see langword="null"/> when the cell needs new ones.</returns>
    internal OdfKeptLook? Find(Table table, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(cell);
        return kept.Index is not null && shapes.IsUnchanged(table)
            && StyleNameMemory.TryGet(cell, OdfNamespace.Table, "style-name", out string source)
            && Write(CellFamily, source) is { } name
            && NamesOf(cell.TextBody) is { } names
            ? new OdfKeptLook(name, IsPresentation: false, null, names)
            : null;
    }

    /// <summary>Finds the styles of an unchanged table with a template, or with rows and columns that give their cells a style.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The table as the file had it, with the names that the styles have in the part, or <see langword="null"/> when a style cannot be written.</returns>
    internal OdfSourceTable? FindTable(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (kept.Index is null || shapes.FindTable(table) is not { } source || (source.TemplateName is { } template && !kept.HasTemplate(template)))
        {
            return null;
        }

        bool isWhole = true;
        string? styleName = Name("table", source.StyleName);
        OdfSourceColumn[] columns = [.. source.Columns.Select(column => column with { StyleName = Name("table-column", column.StyleName), CellStyleName = Name(CellFamily, column.CellStyleName) })];
        OdfSourceRow[] rows = [.. source.Rows.Select(row => row with
        {
            StyleName = Name("table-row", row.StyleName),
            CellStyleName = Name(CellFamily, row.CellStyleName),
            Cells = [.. row.Cells.Select(cell => cell with { StyleName = Name(CellFamily, cell.StyleName) })],
        })];
        return isWhole ? source with { StyleName = styleName, Columns = columns, Rows = rows } : null;

        string? Name(string family, string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            string? written = Write(family, name);
            isWhole &= written is not null;
            return written;
        }
    }

    /// <summary>Tells whether an unchanged table had a name in the file. That of its frame is the name of the table in the model.</summary>
    /// <param name="table">The table.</param>
    /// <returns><see langword="true"/> also for a table that is new or has changed.</returns>
    internal bool HasTableName(Table table)
    {
        return shapes.FindTable(table) is not { HasName: false };
    }

    /// <summary>Finds the styles of the text of a cell of a table that <see cref="FindTable"/> found.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="styleName">The style that the element of the cell names, or <see langword="null"/>.</param>
    /// <returns>The styles, or <see langword="null"/> when the text needs new ones.</returns>
    internal OdfKeptLook? FindCell(TableCell cell, string? styleName)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return NamesOf(cell.TextBody) is { } names ? new OdfKeptLook(styleName, IsPresentation: false, null, names) : null;
    }

    /// <summary>Gives the name of a style of a master page that is as it was loaded.</summary>
    /// <param name="family">The family, or <c>list</c> for a list style.</param>
    /// <param name="name">The name in the file.</param>
    /// <returns>The name in the new document, or <see langword="null"/>.</returns>
    internal string? FindStyle(string family, string name)
    {
        return kept.Index is null || !shapes.IsCurrent ? null : family == "list" ? FindList(name) : Write(family, name);
    }

    /// <summary>Finds the data style of a date or a time.</summary>
    /// <param name="name">The name of the style in the file.</param>
    /// <returns>The element, or <see langword="null"/> when the file has none or it cannot stand alone.</returns>
    internal OdfStyleElement? FindDataStyle(string name)
    {
        return kept.Index is { } index && index.TryFindResource(OdfNamespace.Number, name, part, out OdfStyleResource style) && style.Element.LocalName is "date-style" or "time-style"
            && !style.Element.Children.Any(static child => child.LocalName == "map") ? style.Element : null;
    }

    private OdfKeptNames? NamesOf(TextBody? body)
    {
        var names = new OdfKeptNames();
        foreach (Paragraph paragraph in body?.Paragraphs ?? Enumerable.Empty<Paragraph>())
        {
            if (!TryAdd(names, paragraph, "paragraph") || !TryAddLists(names, paragraph))
            {
                return null;
            }

            // An empty paragraph has the height that the span in it gives it.
            if (paragraph.Items.Count == 0 && !TryAdd(names, paragraph.EndProperties, "text"))
            {
                return null;
            }

            foreach (InlineItem item in paragraph.Items)
            {
                if (item is EquationItem math && shapes.FindInlineFrame(math) is { } frame)
                {
                    if (frame.GetAttribute(OdfNamespace.Draw, "style-name") is { Length: > 0 } look)
                    {
                        if (Write("graphic", look) is not { } written)
                        {
                            return null;
                        }

                        names.Add(item, written);
                    }

                    continue;
                }

                if (item is not (Run or LineBreak or TextField) || !TryAdd(names, item, "text"))
                {
                    return null;
                }
            }
        }

        return names;
    }

    /// <summary>Finds the style of a slide or a notes page on which nothing has changed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The name of the style in the part, or <see langword="null"/> when the page needs a new one.</returns>
    internal string? FindPageStyle(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return kept.Index is not null && shapes.IsUntouched(page) && StyleNameMemory.TryGet(page, OdfNamespace.Draw, "style-name", out string source) ? Write("drawing-page", source) : null;
    }

    /// <summary>Finds the style of a master page of a presentation whose masters have not changed.</summary>
    /// <param name="name">The name of the style in the file.</param>
    /// <returns>The name of the style in the part, or <see langword="null"/> when the page needs a new one.</returns>
    internal string? FindMasterPageStyle(string? name)
    {
        return kept.Index is not null && shapes.IsCurrent && name is not null ? Write("drawing-page", name) : null;
    }

    private bool TryAddLists(OdfKeptNames names, Paragraph paragraph)
    {
        if (shapes.FindLists(paragraph) is not { } path)
        {
            return true;
        }

        names.Lists.Add(paragraph, path);
        foreach (OdfSourceListItem item in path)
        {
            // The list that goes on is in this text, or the item says its number itself. The lists of other shapes can have changed.
            if (item.List.ContinueNumbering?.Trim() == "true" && item.StartValue is null && !(item.List.StyleName is { } continued && names.ListStyles.ContainsKey(continued)))
            {
                return false;
            }

            foreach (string? source in (ReadOnlySpan<string?>)[item.List.StyleName, item.StyleOverride])
            {
                if (string.IsNullOrEmpty(source) || names.ListStyles.ContainsKey(source))
                {
                    continue;
                }

                if (FindList(source) is not { } written)
                {
                    return false;
                }

                names.ListStyles.Add(source, written);
            }
        }

        return true;
    }

    private bool TryAdd(Dictionary<ModelNode, string> names, ModelNode node, string family)
    {
        if (shapes.HasOtherStyles(node) || StyleNameMemory.TryGet(node, OdfNamespace.Text, "class-names", out _) || StyleNameMemory.TryGet(node, OdfNamespace.Text, "cond-style-name", out _))
        {
            return false;
        }

        if (!StyleNameMemory.TryGet(node, OdfNamespace.Text, "style-name", out string source))
        {
            return true;
        }

        if (Write(family, source) is not { } name)
        {
            return false;
        }

        names.Add(node, name);
        return true;
    }

    // Puts a style into the part, once, and gives the name that it has there.
    private string? Write(string family, string name, OutlineStyleSet? page = null)
    {
        if (!_written.TryGetValue((family, name, page?.BaseName), out string? written))
        {
            written = Create(family, name, page);
            _written.Add((family, name, page?.BaseName), written);
        }

        return written;
    }

    private string? Create(string family, string name, OutlineStyleSet? page)
    {
        OdfStyleIndex index = kept.Index!;
        if (!index.TryFindAutomatic(family, name, part, out OdfStyle style))
        {
            return HasCommon(family, name) ? OnPage(family, name, page) : null;
        }

        if ((style.ParentName is { } parent && !HasCommon(family, parent)) || !kept.IsSelfContained(style.Element, part, graphics.Use))
        {
            return null;
        }

        OdfStyleElement element = graphics.WithPictures(style.Element);
        if (style.ListStyleName is { } list)
        {
            if (FindList(list) is not { } listName)
            {
                return null;
            }

            element = new OdfStyleElement(
                element.NamespaceUri,
                element.LocalName,
                element.Prefix,
                [.. element.Attributes.Select(attribute => attribute is { Namespace: OdfNamespace.Style, LocalName: "list-style-name" } ? attribute with { Value = listName } : attribute)],
                element.Children,
                element.Text);
        }

        OdfStyle copy = style.With(element, OnPage(family, style.ParentName, page));
        AutomaticStyleFamily target = family switch
        {
            "graphic" => AutomaticStyleFamily.Graphic,
            "presentation" => AutomaticStyleFamily.Presentation,
            "paragraph" => AutomaticStyleFamily.Paragraph,
            "drawing-page" => AutomaticStyleFamily.DrawingPage,
            CellFamily => AutomaticStyleFamily.TableCell,
            "table" => AutomaticStyleFamily.Table,
            "table-column" => AutomaticStyleFamily.TableColumn,
            "table-row" => AutomaticStyleFamily.TableRow,
            _ => AutomaticStyleFamily.Text,
        };
        // PowerPoint gives each paragraph of a cell a style, also one that says nothing. A page style that says nothing leaves the flags of the page at what ODF has for them.
        return styles.GetName(target, AutomaticStyleSpec.FromStyle(copy), isEmptyKept: true);
    }

    private bool HasCommon(string family, string name)
    {
        return family switch
        {
            "graphic" => kept.Has(name),
            "presentation" => hasPresentationStyle(name),
            CellFamily => kept.HasCellStyle(name),
            _ => false,
        };
    }

    // The style of another master page for the same purpose.
    private string? OnPage(string family, string? name, OutlineStyleSet? page)
    {
        return page is not null && family == "presentation" && name?.LastIndexOf('-') is { } at and > 0 && page.BaseName + name[at..] is { } other && hasPresentationStyle(other) ? other : name;
    }

    private string? FindList(string name)
    {
        return kept.Index!.TryFindResource(OdfNamespace.Text, "list-style", name, part, out OdfStyleResource list) && list.Kind == OdfStyleKind.Automatic && kept.IsSelfContained(list.Element, part, graphics.Use)
            ? styles.GetName(AutomaticStyleFamily.List, AutomaticStyleSpec.FromListStyle(graphics.WithPictures(list.Element)), isEmptyKept: true)
            : null;
    }
}
