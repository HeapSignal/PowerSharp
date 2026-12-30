// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.DocsSite;

/// <summary>Text for the head of a page and for the search.</summary>
internal static class Html
{
    public static string Shorten(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        int space = text.LastIndexOf(' ', length - 1);
        return text[..(space > 0 ? space : length)].TrimEnd(' ', ',', '.', ';', ':') + "...";
    }
}
