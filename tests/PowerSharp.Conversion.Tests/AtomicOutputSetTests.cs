// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AtomicOutputSetTests
{
    // A conversion that ends takes its temporary name away. Another one that was just refused that name has to go on to the next, although nothing has the name any more. One that takes the
    // name afterwards must keep its file when the first is disposed, and the names of replaced files must not meet either. The 4,000 conversions of each kind are in four parts, because a
    // file system with a virus scanner needs milliseconds for each file.
    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, 1)]
    [DataRow(false, 2)]
    [DataRow(false, 3)]
    [DataRow(true, 0)]
    [DataRow(true, 1)]
    [DataRow(true, 2)]
    [DataRow(true, 3)]
    [Requirement("FR-LOW-025")]
    [Requirement("FR-LOW-033")]
    public void ManyConversionsIntoOneFolder_DoNotMeet(bool overwrite, int part)
    {
        const int Files = 1_000;
        string folder = Directory.CreateTempSubdirectory($"powersharp-outputs-{part}-").FullName;
        try
        {
            if (overwrite)
            {
                for (int i = 0; i < Files; i++)
                {
                    File.WriteAllText(Path.Combine(folder, $"{i}.txt"), "old");
                }
            }

            _ = Parallel.For(0, Files, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                using var outputs = new AtomicOutputSet(folder, overwrite);
                using (Stream file = outputs.CreateFile($"{i}.txt", "text/plain"))
                {
                    file.WriteByte((byte)i);
                }

                outputs.Commit();
            });

            string[] files = Directory.GetFiles(folder);
            Assert.HasCount(Files, files);
            Assert.IsTrue(files.All(static file => File.ReadAllBytes(file) is [var value] && value == (byte)int.Parse(Path.GetFileNameWithoutExtension(file), System.Globalization.CultureInfo.InvariantCulture)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
