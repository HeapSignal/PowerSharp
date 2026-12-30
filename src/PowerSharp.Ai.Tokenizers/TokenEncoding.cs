// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai.Tokenizers;

/// <summary>A byte pair encoding whose vocabulary is published (FR-AIS-154). The documentation of a model names its encoding.</summary>
public enum TokenEncoding
{
    /// <summary><c>r50k_base</c>, with 50,256 tokens; also known as the vocabulary of GPT-2.</summary>
    R50kBase,

    /// <summary><c>cl100k_base</c>, with 100,256 tokens.</summary>
    Cl100kBase,

    /// <summary><c>o200k_base</c>, with 199,998 tokens.</summary>
    O200kBase,
}
