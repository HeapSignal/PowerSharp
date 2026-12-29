// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Loading;

/// <summary>A library that is cut off has to be found before the loader of Linux maps it, because that one kills the process.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-156")]
public sealed class ElfFileTests
{
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void AFile_IsCutOff_WhenALoadedSegmentReachesBehindItsEnd(bool wide, bool bigEndian)
    {
        byte[] file = Create(wide, bigEndian, segmentOffset: 0x1000, segmentBytes: 0x234, length: 0x1300);

        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream(file)));
        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream(file[..0x1234])), "What follows the last segment, such as the table of the sections, is not loaded.");
        foreach (int length in new[] { 0x1233, 0x1000, 0x800, 0x60, 0x20, 4 })
        {
            Assert.IsTrue(ElfFile.IsCutOff(new MemoryStream(file[..length])), "cut at " + length);
        }
    }

    [TestMethod]
    public void AnotherSegment_MayReachBehindTheEnd()
    {
        byte[] file = Create(wide: true, bigEndian: false, segmentOffset: 0x1000, segmentBytes: 0x234, length: 0x800);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(64), 6);

        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream(file)));
    }

    [TestMethod]
    public void OtherContent_IsLeftToTheLoader()
    {
        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream([])));
        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream([0x7f, 0x45])));
        Assert.IsFalse(ElfFile.IsCutOff(new MemoryStream(new byte[200])));
        Assert.IsFalse(ElfFile.IsCutOff("powersharp_render"));
        using var directory = new TestTempDirectory();
        Assert.IsFalse(ElfFile.IsCutOff(directory.GetPath("missing.so")));
    }

    [TestMethod]
    public void ACutOffFile_IsNoCandidate()
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("cut.so");
        File.WriteAllBytes(path, Create(wide: true, bigEndian: false, segmentOffset: 0x1000, segmentBytes: 0x234, length: 0x800));

        Assert.IsTrue(ElfFile.IsCutOff(path));
        NativeLoadResult result = new NativeLibraryLoader().Load([path]);

        Assert.IsFalse(result.Loaded);
        Assert.AreEqual("PS2601", result.Diagnostic!.Code.ToString());
    }

    // The header and one segment to load, with the field offsets of the ELF specification (e_phoff, e_phentsize, e_phnum, p_type, p_offset, p_filesz).
    private static byte[] Create(bool wide, bool bigEndian, uint segmentOffset, uint segmentBytes, int length)
    {
        int headerBytes = wide ? 64 : 52;
        byte[] file = new byte[length];
        "\u007fELF"u8.CopyTo(file);
        file[4] = (byte)(wide ? 2 : 1);
        file[5] = (byte)(bigEndian ? 2 : 1);
        Address(wide ? 32 : 28, (uint)headerBytes);
        Half(wide ? 54 : 42, (ushort)(wide ? 56 : 32));
        Half(wide ? 56 : 44, 1);
        Word(headerBytes, 1);
        Address(headerBytes + (wide ? 8 : 4), segmentOffset);
        Address(headerBytes + (wide ? 32 : 16), segmentBytes);
        return file;

        void Half(int at, ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value);
        }

        void Word(int at, uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), bigEndian ? BinaryPrimitives.ReverseEndianness(value) : value);
        }

        void Address(int at, uint value)
        {
            if (!wide)
            {
                Word(at, value);
            }
            else if (bigEndian)
            {
                Word(at + 4, value);
            }
            else
            {
                Word(at, value);
            }
        }
    }
}
