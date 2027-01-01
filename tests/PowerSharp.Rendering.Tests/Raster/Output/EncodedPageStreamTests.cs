// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

/// <summary>The file of a page in a rented buffer (NFR-NFR-105).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-105")]
public sealed class EncodedPageStreamTests
{
    [TestMethod]
    public void Write_BeyondTheCapacity_KeepsAllBytes()
    {
        byte[] expected = new byte[100_000];
        new Random(3).NextBytes(expected);
        using var stream = new EncodedPageStream(16);

        int written = 0;
        for (int size = 1; written < expected.Length; size = (size * 3) + 1)
        {
            int count = Math.Min(size, expected.Length - written);
            stream.Write(expected.AsSpan(written, count));
            written += count;
        }

        stream.WriteByte(42);

        Assert.AreEqual(expected.Length + 1, stream.Length);
        Assert.AreEqual(stream.Length, stream.Position);
        Assert.IsTrue(stream.Written[..^1].SequenceEqual(expected));
        Assert.AreEqual(42, stream.Written[^1]);
    }

    [TestMethod]
    public void AfterDispose_NothingCanBeWrittenOrRead()
    {
        var stream = new EncodedPageStream(0);
        stream.Write([1, 2, 3], 1, 2);
        Assert.IsTrue(stream.Written.SequenceEqual((byte[])[2, 3]));

        stream.Dispose();
        stream.Dispose();

        Assert.IsFalse(stream.CanWrite);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.WriteByte(1));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Written.Length);
    }
}
