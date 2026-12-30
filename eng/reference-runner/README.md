# The PowerPoint reference runner

The Windows computer on which PowerPoint makes the truth baselines and opens the round-trip outputs every night (spec 36 section 4.8, FR-TST-170, FR-TST-172, FR-TST-504, decision D-010). Until one exists, the nightly job `powerpoint` is skipped, and the visual harness reports "truth skipped" (FR-TST-175).

## Setting it up

1. A person installs Windows and PowerPoint, activates PowerPoint with a license that allows this use, and starts it once to answer its first questions. No script does that.
2. As administrator: `powershell -File eng/reference-runner/Provision.ps1 -Step Account`. It creates an account without administrator rights and asks for its password.
3. Sign in with that account, start PowerPoint once, close it, and run `powershell -File eng/reference-runner/Provision.ps1 -Step Profile -ImageVersion 2026.12-1`. With `-RunnerFolder` and `-RepositoryUrl` it also registers the GitHub runner with the label `powerpoint`; GitHub's program asks for the token.
4. Sign out and in, then `powershell -File eng/reference-runner/Provision.ps1 -Step Verify`. Put its output into the pull request. It has no names of people.
5. Start the runner in the signed-in session (`run.cmd`). PowerPoint needs a desktop, so the runner is not a service.
6. Give the account read access to the folder of the corpus store, and set the repository variable `REFERENCE_RUNNER_CORPUS_STORE` to that folder. The job copies the files from there, without the group `hostile`, which must not come to a computer with a network (FR-TST-500).
7. Set the repository variable `REFERENCE_RUNNER` to `true`. The nightly job starts then.

Give the image a new version whenever Windows, PowerPoint, a font or a setting changes; the baselines name it. After a new build of PowerPoint run `powersharp-reference-render regenerate` ([tools/reference-render](../../tools/reference-render/README.md)).

`Profile` switches add-ins off for this account only, those of the whole computer too: the value of an account counts before the one of the computer. `Verify` asks PowerPoint itself which add-ins it loaded, so PowerPoint must be closed.

## Running a script in PowerPoint

`Invoke-PowerPoint.ps1` runs a script against a hidden PowerPoint of its own, one caller at a time, and ends it when the time is over. It never touches a PowerPoint that is open. For the opt-in tests, set
`POWERSHARP_POWERPOINT_WRAPPER` to its path.

## Rules

- The account processes files of the corpus store only, and nobody uses it for anything else.
- A self-hosted runner must never run code of a fork. The job runs for the default branch only, and only on the schedule or by hand.
- Only the bundled test fonts are installed beside those of Windows and Office. `Verify` fails for any other font of the account.
