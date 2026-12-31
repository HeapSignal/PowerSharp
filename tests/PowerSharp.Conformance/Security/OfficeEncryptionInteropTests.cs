// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Security;

/// <summary>
/// Encrypted PPTX files both ways with LibreOffice (T32.15.02, TR-SEC-002). <c>eng/interop/office-encryption-both-ways.sh</c>, which the nightly job runs, names the folders: PowerSharp writes files
/// that LibreOffice opens with the password, and PowerSharp opens the files that LibreOffice encrypted. The same with PowerPoint is in <c>Security/Interop</c> of <c>tests/PowerSharp.Tests</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SEC-002")]
public sealed class OfficeEncryptionInteropTests
{
    private const string OutputVariable = "POWERSHARP_ENCRYPTED_OUTPUT";
    private const string InputVariable = "POWERSHARP_LIBREOFFICE_ENCRYPTED";
    private const string Password = "powersharp"; // The password of the script; it protects nothing.

    // The variants that LibreOffice 26.8 opens. It refuses the other eight pairs of hash and key length before it looks at the password, although the files follow [MS-OFFCRYPTO], and every
    // encrypted PPT, also one that PowerPoint wrote (docs/corpus/security.md).
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(EncryptionKind.Agile, "SHA1", 128)]
    [DataRow(EncryptionKind.Agile, "SHA384", 128)]
    [DataRow(EncryptionKind.Agile, "SHA384", 192)]
    [DataRow(EncryptionKind.Agile, "SHA512", 256)]
    [DataRow(EncryptionKind.Standard, "SHA1", 128)]
    public void FileOfPowerSharp_OpensHereAndIsKeptForLibreOffice(EncryptionKind kind, string hash, int keyBits)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        Keep("plain", "deck.pptx", Save(deck));
        EncryptionSettings settings = kind == EncryptionKind.Standard ? new() { Kind = kind } : new() { Hash = new HashAlgorithmName(hash), KeyBits = keyBits };
        deck.Security.SetPassword(SecretValue.FromChars(Password), settings);

        byte[] content = Save(deck);

        Keep("encrypted", $"{kind}-{hash}-{keyBits}.pptx", content);
        using Presentation loaded = Load(content, Password);
        Assert.AreEqual(kind, loaded.Security.Encryption!.Kind);
        Assert.AreEqual(hash, loaded.Security.Encryption.Hash);
        Assert.AreEqual(keyBits, loaded.Security.Encryption.KeyBits);
        Assert.HasCount(1, loaded.Slides);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void FilesOfTheInstalledLibreOffice_OpenWithThePasswordOnly()
    {
        if (Environment.GetEnvironmentVariable(InputVariable) is not { Length: > 0 } folder)
        {
            Assert.Inconclusive(InputVariable + " names no folder; eng/interop/office-encryption-both-ways.sh makes the files.");
            return;
        }

        string[] files = Directory.GetFiles(folder, "*.pptx");
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            byte[] content = File.ReadAllBytes(file);
            using Presentation deck = Load(content, Password);

            Assert.IsNotNull(deck.Security.Encryption, file);
            Assert.HasCount(1, deck.Slides, file);
            _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(content)), file);
            _ = Assert.ThrowsExactly<WrongPasswordException>(() => Load(content, "other"), file);
        }
    }

    private static Presentation Load(byte[] content, string password)
    {
        return Presentation.Load(new MemoryStream(content), new LoadOptions { Password = SecretValue.FromChars(password) });
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static void Keep(string group, string name, byte[] content)
    {
        if (Environment.GetEnvironmentVariable(OutputVariable) is { Length: > 0 } root)
        {
            string folder = Path.Combine(root, group);
            _ = Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name), content);
        }
    }
}
