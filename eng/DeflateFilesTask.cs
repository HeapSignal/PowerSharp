// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Inline task of eng/CompressedResources.targets (RoslynCodeTaskFactory, so C# that compiles against netstandard2.0 only).

using System;
using System.IO;
using System.IO.Compression;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>Writes each file compressed with deflate (RFC 1951), without a header, so that nothing but the content decides the bytes.</summary>
public sealed class PowerSharpDeflateFiles : Task
{
    /// <summary>The files to compress.</summary>
    [Required]
    public ITaskItem[] SourceFiles { get; set; }

    /// <summary>The compressed file of each one.</summary>
    [Required]
    public ITaskItem[] DestinationFiles { get; set; }

    /// <inheritdoc/>
    public override bool Execute()
    {
        // CompressionLevel.SmallestSize, which netstandard2.0 has no name for.
        const CompressionLevel Smallest = (CompressionLevel)3;
        for (int i = 0; i < SourceFiles.Length; i++)
        {
            string destination = DestinationFiles[i].GetMetadata("FullPath");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            using (FileStream source = File.OpenRead(SourceFiles[i].GetMetadata("FullPath")))
            using (var output = new DeflateStream(File.Create(destination), Smallest))
            {
                source.CopyTo(output);
            }
        }

        return !Log.HasLoggedErrors;
    }
}
