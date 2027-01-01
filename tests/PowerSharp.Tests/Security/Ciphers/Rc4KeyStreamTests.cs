// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Security.Ciphers;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Tests.Security.Ciphers;

/// <summary>Tests that the kept bytes of an RC4 stream give what a new cipher for each piece gives.</summary>
[TestClass]
public sealed class Rc4KeyStreamTests
{
    private static readonly byte[] s_key = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];

    /// <summary>Pieces of any length and order, also those longer than what is kept, start at the first byte of the stream.</summary>
    [TestMethod]
    public void Process_PiecesOfAnyLength_AreThoseOfANewCipher()
    {
        using var stream = new Rc4KeyStream(s_key);
        foreach (int length in new[] { 0, 1, 8, 7, 100, 33, 5000, 4096, Rc4KeyStream.MaximumKept + 1234, 9, Rc4KeyStream.MaximumKept + 50_000, Rc4KeyStream.MaximumKept })
        {
            byte[] plain = new byte[length];
            for (int i = 0; i < length; i++)
            {
                plain[i] = (byte)((i * 7) + (i >> 8));
            }

            byte[] expected = new byte[length];
            Rc4Cipher.Transform(s_key, plain, expected);
            stream.Process(plain);
            Assert.IsTrue(plain.AsSpan().SequenceEqual(expected), "length " + length);
        }
    }

    /// <summary>A disposed stream gives nothing.</summary>
    [TestMethod]
    public void Process_AfterDispose_Throws()
    {
        var stream = new Rc4KeyStream(s_key);
        stream.Process(new byte[20]);
        stream.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Process(new byte[20]));
    }
}
