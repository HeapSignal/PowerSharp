# Releasing

`.github/workflows/release.yml` makes a release from a tag: it runs the tests and gates, builds every file, checks and attests them, and publishes them after a
person has agreed. The logic is in `powersharp-eng` and in `eng/release`; both can be tried on any computer.

**Nothing has been released yet.** The workflow has not run on GitHub so far. While D-001 (license) or D-011 (legal review) in [decisions.md](../decisions.md) is open,
`powersharp-eng release-gate` stops a run that would publish, before any other job starts, and `release-push` refuses once more.

## Procedure

1. Go through the [reliability checklist](../release/reliability-checklist.md) and [audit the documentation site](../accessibility/site-audit.md). Commit both records. Measure the AI features (`dotnet run --project eval/PowerSharp.Eval -c Release -- measure 1.2.3`) and commit the two files that it writes: [quality.md](../ai/quality.md) compares the release with the one before.
2. Start the workflow by hand on `main` with the tag and `dry-run` (the default). It makes every file, needs no secret and publishes nothing. Read the summary: a line `Skipped` names what
   was not done, such as signing.
3. When the gate of the native core says that a default changes, commit the two files of the artifact `native-gate` and start again. It measures the commit that is released, and counts no result from before the last change of `native/`.
4. Tag the commit and push the tag: `git tag v1.2.3 && git push origin v1.2.3`. The run publishes. It waits before each job of the environment `release`; look at the artifacts
   `release-files`, `notes` and `validation`, and then approve.
5. After a stable release merge the pull request with the new baseline.

A run by hand publishes only when it is started from the tag itself with `dry-run` off. Use that to repeat a run that failed half-way: a package that is on nuget.org already is left alone. Delete a GitHub
release that is incomplete before.

To see that a failure stops the publication, start a dry run with `fail-validation`: `assemble` fails, and every job after it is skipped.

## Settings of the repository

| Where | Name | What |
|---|---|---|
| Environment `release` | Required reviewers; only tags `v*` | Nobody publishes alone |
| Environment `release` | Variable `NUGET_USER` | The account on nuget.org that owns the policy for trusted publishing: this repository, `release.yml`, environment `release` |
| Environment `release` | Secret `NUGET_API_KEY` | Only without trusted publishing: a key for new versions of `PowerSharp.*` |
| Environment `release` | Secrets `SIGNING_CERTIFICATE`, `SIGNING_CERTIFICATE_PASSWORD` | The certificate for packages and Windows files, PKCS #12 in Base64 (D-005) |
| Environment `release` | Secrets `APPLE_CERTIFICATE`, `APPLE_CERTIFICATE_PASSWORD`, `APPLE_SIGNING_IDENTITY`, `APPLE_NOTARY_KEY`, `APPLE_NOTARY_KEY_ID`, `APPLE_NOTARY_ISSUER` | Developer ID and notary service |
| Repository | Settings, Pages, source "GitHub Actions" | The [documentation site](../site/README.md) is deployed: `next` after every push to `main`, and a numbered version for each release. Without it the site is only an artifact of the run |
| Repository | Variable `R1_RUNNER` | `true` when the [reference computer](../perf/r1-runbook.md) exists. A stable release is refused without it |

While D-005 is open or a certificate is missing, the files stay unsigned; the notes and the summary say so.

## What is made

| Files | By |
|---|---|
| Packages and symbol packages, with the native libraries of `native.yml` | `Build.cs package`: packs twice and compares, verifies content, API and SBOMs, installs the tools |
| `powersharp-mcp-<version>-<rid>`, `powersharp-<version>-<rid>` | `eng/release/binaries.sh`: one NativeAOT file each, started before it is archived. There is none for linux-arm |
| `powersharp-agent-server-<version>-<rid>` | `eng/release/AgentServerArchive.proj`: the server and the web app |
| `*.spdx.json`, `*.cdx.json`, `SHA256SUMS` | For every package and archive |

## The commands

```bash
dotnet build tools/PowerSharp.Eng -c Release
```

| Command of `powersharp-eng` | What |
|---|---|
| `release-gate` | The owner decisions |
| `sign` | Signs packages, Windows or macOS files, or says why not; `--verify` checks files that were signed before |
| `release-archive`, `release-checksums` | An archive with its SBOMs; `SHA256SUMS` |
| `verify-sbom` | The SBOMs against their schemas and the allow-lists |
| `verify-provenance` | The attestation of every file, with the GitHub CLI |
| `release-validate` | All of it: the gate before the publication |
| `release-push` | Pushes to nuget.org, or names the packages with `--dry-run` |

`powersharp-bench release-gate` and `release-report` compare the results of R1 with [the budgets](../perf/README.md), and `native-gate` decides [where the native core is on](../perf/native-gate.md).

## Hotfix

Branch from the tag, not from `main`: `git switch -c release/1.2 v1.2.3`. Fix on `main` first and pick the commit into the branch. Tag `v1.2.4` there; a tag is accepted on `main` and on
`release/*`. The gates are the same.

## A bad release

A version on nuget.org cannot be replaced or deleted.

1. Unlist the version of every package (nuget.org, Manage package, Listing). Existing projects still restore it, and nobody finds it any more.
2. For a vulnerability also deprecate the version with the reason, and publish an advisory ([SECURITY.md](../../SECURITY.md)).
3. Mark the GitHub release as a pre-release and write at the top what is wrong and which version to take. Keep the files: people compare checksums.
4. Release a fixed version. Never move or use a tag again.

## Tags and versions

A release tag is `vMAJOR.MINOR.PATCH`, `vMAJOR.MINOR.PATCH-alpha.N`, `vMAJOR.MINOR.PATCH-preview.N` or `vMAJOR.MINOR.PATCH-rc.N` on a commit of `main` or of a
`release/*` branch. `powersharp-eng release-version <tag>` checks both and prints version, prerelease flag and channel
(`.github/workflows/_release-version.yml`). After a stable release the same workflow opens a pull request that sets
`eng/ReleaseBaseline.props`; the repository must allow GitHub Actions to create pull requests.

## Release notes

`powersharp-eng release-notes <from-tag> <to-tag>` groups the merged pull requests by the epic of the task ID in their titles, lists the
breaking changes of the API baselines and package-validation suppressions, and states that the artifacts are unsigned unless `--signed` is
given. `--first` is for a release that none came before. It needs a checkout with the history between the tags.

`eng/release/notes.sh` adds the state of the signatures and the notes of the performance gate. GitHub takes at most 125,000 characters as the text of a
release: longer notes keep only the number of changes of each epic there, and the whole becomes the file `release-notes.md` of the release.

## Provenance

`.github/workflows/_attest.yml` creates SLSA build-provenance attestations for every package, symbol package, binary archive, checksum file
and SBOM of a release. Anyone can verify a downloaded file with the GitHub CLI:

`gh attestation verify <file> --repo <owner>/<repo>`

The command fails when the file was not built by a workflow of that repository, or was changed afterwards. nuget.org adds its own repository
signature to a package it serves, which changes the file: verify the copy of the package attached to the GitHub release, not the one from
the feed.

## After publishing

`.github/workflows/_verify-release.yml` restores `PowerSharp.All` from nuget.org into a new project, installs both tools, checks a binary
archive against `SHA256SUMS`, sends it `server/discover` and verifies the attestations. The release workflow attaches the packages, the
archives, the SBOMs and `SHA256SUMS` to the GitHub release.
