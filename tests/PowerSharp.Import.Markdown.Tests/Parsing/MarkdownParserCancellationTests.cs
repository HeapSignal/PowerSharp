// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

/// <summary>Both phases of the parser look at the token, so that a long document can be cancelled while it is read (NFR-NFR-152).</summary>
[TestClass]
[Requirement("NFR-NFR-152")]
public sealed class MarkdownParserCancellationTests
{
    private const string Markdown = "# Title\n\nA *text*.\n";

    [TestMethod]
    public void Parse_CanceledToken_StopsInTheBlockPhase()
    {
        _ = Assert.Throws<OperationCanceledException>(static () => BlockParser.Parse(Markdown, cancellationToken: new CancellationToken(canceled: true)));
        _ = Assert.Throws<OperationCanceledException>(static () => MarkdownParser.Parse(Markdown, cancellationToken: new CancellationToken(canceled: true)));
    }

    [TestMethod]
    public void ParseDocument_CanceledToken_StopsInTheInlinePhase()
    {
        BlockParseResult blocks = BlockParser.Parse(Markdown);

        _ = Assert.Throws<OperationCanceledException>(() => InlineParser.ParseDocument(blocks.Document, blocks.References, InlineExtensions.All, cancellationToken: new CancellationToken(canceled: true)));
    }
}
