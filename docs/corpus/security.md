# Security fixtures

Which files with encryption, protection, signatures and labels exist that PowerPoint wrote (spec 32, TR-SEC-001), which are missing, and what was checked in both directions (TR-SEC-002, TR-SEC-004).

[corpus/security/manifest.json](../../corpus/security/manifest.json) is the list. It names each file by its corpus id with its hash and its made-up test passwords. The files are in the corpus store and not in git, see [corpus.md](../testing/corpus.md). `SecurityFixtureTests` in `tests/PowerSharp.Conformance` keeps the list complete, and checks that each file opens with its password only and has the protection that the list gives. Its test `EveryRequiredVariant_HasAFileOfPowerPoint` is inconclusive as long as a variant is missing, and prints the reasons.

## Files of PowerPoint

| Variant | PPTX | PPT |
|---|---|---|
| Agile, SHA-512 and AES-256 | yes | not applicable |
| Agile, SHA-256 and AES-256; SHA-1 and AES-128 | no: PowerPoint 16.0 writes them only after a change of the Office policy | not applicable |
| Standard, AES-128 | no: needs PowerPoint 2007 | not applicable |
| RC4, 128-bit | not applicable | yes |
| RC4, 40-bit; encrypted document properties | not applicable | no: needs PowerPoint 2003 or a change of the Office policy |
| Password to modify | yes, legacy attributes. The ISO attributes are missing: PowerPoint 16.0 does not write them in a PPTX | yes |
| Marked as final | yes | yes |
| Read-only recommended | no: made by hand | no: made by hand |
| Signature, RSA with SHA-256 | yes | yes |
| Signatures, five other algorithms | no: made by hand | not asked for |
| Sensitivity labels, two forms | no: made by hand with a work account | not asked for |

The files come from two builds of PowerPoint 16.0 on Windows: 20625 and 20729.

## What the files show

- A PPT with a password to modify and none to open is encrypted all the same, with the fixed password of [MS-OFFCRYPTO] 2.4.2.3. PowerSharp opens it without a question and gives no `Encryption` for it.
- In a PPT the password to modify is plain text. PowerSharp does not read it yet (FR-SEC-095), so `WriteProtection` is `null` for a PPT, and a deck that is loaded and saved loses it.
- PowerPoint signs every part of a PPTX except `docProps/core.xml`, `docProps/app.xml` and `docProps/thumbnail.jpeg`. In a PPT it signs `Current User`, as if it were empty, `Pictures` and `PowerPoint Document`.
- PowerPoint 16.0 writes the password to modify of a PPTX with the legacy attributes, SHA-512 and 100,000 rounds. `VerifyWriteProtectionPassword` accepts the right password and refuses another one.

## Both directions

| Files | PowerPoint 16.0 build 20729 | LibreOffice 26.8.3 |
|---|---|---|
| PPTX that PowerSharp encrypts | Opens agile SHA-512/AES-256, SHA-384/AES-192, SHA-256/AES-128 and SHA-1/AES-128, and a password with other characters than ASCII | Opens agile SHA-512/AES-256, SHA-384/AES-128, SHA-384/AES-192 and SHA-1/AES-128, and standard AES-128, with the password only |
| PPT that PowerSharp encrypts | Opens RC4 with 40, 56, 96 and 128 bits | Does not open it. It does not open the encrypted PPT files of PowerPoint either |
| Encrypted files that PowerSharp opens | PPTX and PPT of the list | PPTX (standard AES-128). Its PPT is not encrypted, although a password was given |
| Decks that PowerSharp signs | The content is valid for RSA with SHA-256, SHA-384 and SHA-512, and for ECDSA on P-256, P-384 and P-521, at every XAdES level; decks that were changed after signing are reported as modified (`SignatureDeckTests`). The certificate was a test certificate and so not trusted | PPTX: the content is valid for RSA with SHA-256, SHA-384 and SHA-512, and for ECDSA on P-256 with SHA-256, P-384 with SHA-384 and P-521 with SHA-512. Two decks that were edited after signing are invalid. The test certificate is not trusted |
| Decks that PowerPoint signs (RSA with SHA-256) | PPTX and PPT: PowerSharp finds the content intact and the certificate not trusted, finds a change to each signed part, and signs the same deck with the same references, transforms and digests (`PowerPointSignatureTests`) | Not applicable |

LibreOffice supports only some pairs of hash and key length, and the files of PowerSharp are right. Of the twelve pairs of SHA-1, SHA-256, SHA-384 and SHA-512 with AES-128, AES-192 and AES-256 it opens four: SHA-1/AES-128, SHA-384/AES-128, SHA-384/AES-192 and SHA-512/AES-256. What was measured on 2026-12-31:

- A decrypter that shares no code with PowerSharp, written from [MS-OFFCRYPTO] 2.3.4.10 to 2.3.4.15 with OpenSSL for AES, opens all twelve files: the password verifier, the HMAC and the package are right. It opens a file of PowerPoint too.
- The `EncryptionInfo` of a file with SHA-512 and AES-256 has the same elements, attributes and order as that of PowerPoint; the other pairs differ from it only in `hashAlgorithm`, `hashSize` and `keyBits`.
- With a wrong password LibreOffice aborts the load of SHA-512/AES-256 ("type detection aborted"). For SHA-256/AES-128 and SHA-256/AES-256 it says that the file is no presentation, with a wrong password and with the right one. So it refuses these files because of their parameters, before it checks the password.
- PowerPoint opens SHA-256/AES-128.

| Check | Where |
|---|---|
| PowerPoint opens encrypted files | Steps `security-tests` and `signatures` of `eng/windows/Run-WindowsTasks.ps1`, see [windows-tasks.md](../dev/windows-tasks.md) |
| LibreOffice, both directions | `eng/interop/office-encryption-both-ways.sh`, in the nightly job |

## Adding a missing file

1. Make the file, with a made-up password and without personal information.
2. Add it to the store with `tools/corpus`, group `team-authored`.
3. Add it to `files` in the manifest, name it under `fixtures` of its variant and remove `missing`.
4. Extend `SecurityFixtureTests` when the kind is new, such as the first label.
