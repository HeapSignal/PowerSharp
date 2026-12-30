// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.ML.Tokenizers;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai.Tokenizers;

/// <summary>
/// Counts tokens with the vocabulary of a model (FR-AIS-154), where <see cref="HeuristicTokenEstimator"/> only estimates them. Give it to
/// <see cref="DescribeOptions.Tokens"/>, <c>ChunkOptions.Tokens</c> and <see cref="ToolsetOptions.Tokens"/>.
/// </summary>
/// <remarks>
/// The package has no vocabulary and loads none from the network: you bring the file. Text that looks like a special token, such as
/// <c>&lt;|endoftext|&gt;</c>, counts as ordinary text. Loading takes much longer than counting, so make one estimator and keep it; it can be used
/// from several threads at once.
/// </remarks>
public sealed partial class BpeTokenEstimator : ITokenEstimator
{
    // Larger than every published vocabulary; a wrong file is refused before all of it is in memory.
    private const int MaxVocabularyBytes = 16 * 1024 * 1024;

    private readonly Tokenizer _tokenizer;

    /// <summary>Counts with a tokenizer that you made yourself, for a vocabulary that is not in <see cref="TokenEncoding"/>.</summary>
    /// <param name="tokenizer">The tokenizer. It must give the same count each time for the same text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tokenizer"/> is null.</exception>
    public BpeTokenEstimator(Tokenizer tokenizer)
    {
        ArgumentNullException.ThrowIfNull(tokenizer);
        _tokenizer = tokenizer;
    }

    /// <summary>Loads a published vocabulary from a file.</summary>
    /// <param name="encoding">The encoding of the model.</param>
    /// <param name="path">The path of the published file, for example <c>o200k_base.tiktoken</c>.</param>
    /// <returns>The estimator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is not a defined value.</exception>
    /// <exception cref="InvalidDataException">The file is not the published vocabulary of the encoding, so its counts would be wrong.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static BpeTokenEstimator Load(TokenEncoding encoding, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using FileStream stream = File.OpenRead(path);
        return Load(encoding, stream);
    }

    /// <summary>Loads a published vocabulary from a stream, which stays open.</summary>
    /// <param name="encoding">The encoding of the model.</param>
    /// <param name="vocabulary">The content of the published file, from the position of the stream to its end.</param>
    /// <returns>The estimator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is not a defined value.</exception>
    /// <exception cref="InvalidDataException">The content is not the published vocabulary of the encoding, so its counts would be wrong.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    public static BpeTokenEstimator Load(TokenEncoding encoding, Stream vocabulary)
    {
        ArgumentNullException.ThrowIfNull(vocabulary);
        using var content = new MemoryStream();
        byte[] buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = vocabulary.Read(buffer)) > 0)
            {
                if (content.Length + read > MaxVocabularyBytes)
                {
                    throw NotPublished(encoding);
                }

                content.Write(buffer, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return Load(encoding, content.GetBuffer().AsMemory(0, (int)content.Length));
    }

    /// <summary>Loads a published vocabulary from memory.</summary>
    /// <param name="encoding">The encoding of the model.</param>
    /// <param name="vocabulary">The content of the published file.</param>
    /// <returns>The estimator.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encoding"/> is not a defined value.</exception>
    /// <exception cref="InvalidDataException">The content is not the published vocabulary of the encoding, so its counts would be wrong.</exception>
    public static BpeTokenEstimator Load(TokenEncoding encoding, ReadOnlyMemory<byte> vocabulary)
    {
        // The hashes that the publisher gives with the files (tests/external-suites.json has them too).
        (string hash, Regex pieces) = encoding switch
        {
            TokenEncoding.R50kBase => ("306cd27f03c1a714eca7108e03d66b7dc042abe8c258b44c199a7ed9838dd930", R50kPieces()),
            TokenEncoding.Cl100kBase => ("223921b76ee99bde995b7ff738513eef100fb51d18c93597a113bcffe865b2a7", Cl100kPieces()),
            TokenEncoding.O200kBase => ("446a9538cb6c348e3516120d7c08b09f57c36495e2acfffe59a5bf8b0cfb1a2d", O200kPieces()),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "The encoding is not a defined value."),
        };
        if (Convert.ToHexStringLower(SHA256.HashData(vocabulary.Span)) != hash)
        {
            throw NotPublished(encoding);
        }

        using var stream = new MemoryStream(vocabulary.ToArray(), writable: false);
        return new BpeTokenEstimator(TiktokenTokenizer.Create(stream, new RegexPreTokenizer(pieces, null), null));
    }

    /// <inheritdoc/>
    public int Count(ReadOnlySpan<char> text)
    {
        return text.IsEmpty ? 0 : _tokenizer.CountTokens(HasLoneSurrogate(text) ? WellFormed(text) : text);
    }

    private static bool HasLoneSurrogate(ReadOnlySpan<char> text)
    {
        for (int at = text.IndexOfAnyInRange('\uD800', '\uDFFF'); at >= 0; at = text.IndexOfAnyInRange('\uD800', '\uDFFF'))
        {
            if (Rune.DecodeFromUtf16(text[at..], out _, out int length) != OperationStatus.Done)
            {
                return true;
            }

            text = text[(at + length)..];
        }

        return false;
    }

    // Half of a surrogate pair has no UTF-8 form: a model gets U+FFFD in its place, so that is what counts.
    private static string WellFormed(ReadOnlySpan<char> text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            _ = builder.Append(rune);
        }

        return builder.ToString();
    }

    private static InvalidDataException NotPublished(TokenEncoding encoding)
    {
        return new InvalidDataException(
            $"This is not the published vocabulary of {encoding}: its SHA-256 is another one. Make a tokenizer of Microsoft.ML.Tokenizers for a vocabulary of your own.");
    }

    // The patterns that are published with the vocabularies (openai/tiktoken, MIT license): a text is cut into these pieces before pairs are joined.
    [GeneratedRegex(@"'(?:[sdmt]|ll|ve|re)| ?\p{L}+| ?\p{N}+| ?[^\s\p{L}\p{N}]+|\s+(?!\S)|\s+", RegexOptions.CultureInvariant)]
    private static partial Regex R50kPieces();

    [GeneratedRegex(@"'(?i:[sdmt]|ll|ve|re)|[^\r\n\p{L}\p{N}]?\p{L}+|\p{N}{1,3}| ?[^\s\p{L}\p{N}]+[\r\n]*|\s*[\r\n]+|\s+(?!\S)|\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Cl100kPieces();

    [GeneratedRegex(
        @"[^\r\n\p{L}\p{N}]?[\p{Lu}\p{Lt}\p{Lm}\p{Lo}\p{M}]*[\p{Ll}\p{Lm}\p{Lo}\p{M}]+(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
        + @"|[^\r\n\p{L}\p{N}]?[\p{Lu}\p{Lt}\p{Lm}\p{Lo}\p{M}]+[\p{Ll}\p{Lm}\p{Lo}\p{M}]*(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
        + @"|\p{N}{1,3}| ?[^\s\p{L}\p{N}]+[\r\n/]*|\s*[\r\n]+|\s+(?!\S)|\s+",
        RegexOptions.CultureInvariant)]
    private static partial Regex O200kPieces();
}
