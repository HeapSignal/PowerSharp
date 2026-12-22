// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Builder;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Says what a layout is good for (FR-AIX-121, spec 07 section 12.1).</summary>
/// <remarks>
/// <para>The type of the layout decides:</para>
/// <list type="table">
/// <listheader><term>Type</term><description>Hint</description></listheader>
/// <item><term><c>title</c></term><description>title</description></item>
/// <item><term><c>secHead</c></term><description>section</description></item>
/// <item><term><c>twoObj</c>, <c>twoColTx</c></term><description>twoColumn</description></item>
/// <item><term><c>twoTxTwoObj</c></term><description>comparison</description></item>
/// <item><term><c>picTx</c></term><description>picture</description></item>
/// <item><term><c>chart</c>, <c>txAndChart</c>, <c>chartAndTx</c></term><description>chart</description></item>
/// <item><term><c>tbl</c></term><description>table</description></item>
/// <item><term><c>objTx</c></term><description>quote</description></item>
/// <item><term><c>blank</c></term><description>blank</description></item>
/// <item><term><c>titleOnly</c></term><description>closing</description></item>
/// <item><term>other known types</term><description>bullets</description></item>
/// </list>
/// <para>
/// A layout that a person made has the type <c>cust</c> or none, so its placeholders decide. Date, footer, slide number and header do not count. The first
/// rule that holds wins: no placeholder is blank; a centered title or subtitle is title; two texts and two objects are comparison; a chart is chart; a table is
/// table; a picture is picture; two content placeholders are twoColumn; one is bullets; a title alone is closing.
/// </para>
/// </remarks>
internal static class UsageHintRules
{
    /// <summary>Gets the hint of a layout.</summary>
    /// <param name="type">The type of the layout.</param>
    /// <param name="roles">The roles of its placeholders.</param>
    internal static SlideKind GetHint(SlideLayoutKind type, IEnumerable<PlaceholderRole> roles)
    {
        return type switch
        {
            SlideLayoutKind.Title => SlideKind.Title,
            SlideLayoutKind.SectionHeader => SlideKind.Section,
            SlideLayoutKind.TwoObjects or SlideLayoutKind.TwoColumnText => SlideKind.TwoColumn,
            SlideLayoutKind.TwoTextAndTwoObjects => SlideKind.Comparison,
            SlideLayoutKind.PictureWithCaption => SlideKind.Picture,
            SlideLayoutKind.Chart or SlideLayoutKind.TextAndChart or SlideLayoutKind.ChartAndText => SlideKind.Chart,
            SlideLayoutKind.Table => SlideKind.Table,
            SlideLayoutKind.ObjectWithCaption => SlideKind.Quote,
            SlideLayoutKind.Blank => SlideKind.Blank,
            SlideLayoutKind.TitleOnly => SlideKind.Closing,
            SlideLayoutKind.Custom or SlideLayoutKind.Unknown => FromRoles(roles),
            _ => SlideKind.Bullets,
        };
    }

    private static SlideKind FromRoles(IEnumerable<PlaceholderRole> roles)
    {
        int titles = 0;
        int texts = 0;
        int objects = 0;
        bool opens = false;
        bool chart = false;
        bool table = false;
        bool picture = false;
        foreach (PlaceholderRole role in roles)
        {
            switch (role)
            {
                case PlaceholderRole.DateTime or PlaceholderRole.Footer or PlaceholderRole.SlideNumber or PlaceholderRole.Header:
                    break;
                case PlaceholderRole.Title:
                    titles++;
                    break;
                case PlaceholderRole.CenteredTitle or PlaceholderRole.Subtitle:
                    opens = true;
                    break;
                case PlaceholderRole.Body:
                    texts++;
                    break;
                default:
                    objects++;
                    chart |= role == PlaceholderRole.Chart;
                    table |= role == PlaceholderRole.Table;
                    picture |= role is PlaceholderRole.Picture or PlaceholderRole.ClipArt;
                    break;
            }
        }

        return opens ? SlideKind.Title
            : texts >= 2 && objects >= 2 ? SlideKind.Comparison
            : chart ? SlideKind.Chart
            : table ? SlideKind.Table
            : picture ? SlideKind.Picture
            : texts + objects >= 2 ? SlideKind.TwoColumn
            : texts + objects == 1 ? SlideKind.Bullets
            : titles > 0 ? SlideKind.Closing
            : SlideKind.Blank;
    }
}
