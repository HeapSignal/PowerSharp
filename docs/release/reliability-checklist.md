# Reliability checklist

Go through the list before each release ([release.md](../dev/release.md)), and add a record at the end. One "no" means that the release waits (NFR-NFR-154, NFR-NFR-158).

| # | Question | Where to look | Needed for |
|---|---|---|---|
| 1 | Did the fuzzing campaign run clean on the last 30 nights? | The job `fuzz` of the release run ([fuzzing.md](../testing/fuzzing.md)); it refuses without | A stable release |
| 2 | Is every finding of the campaign fixed and in the regression corpus? | Issues with `[fuzz]` in the title and the draft advisories | Every release |
| 3 | Is there no open defect P0: lost or changed content, a crash, a hang, a vulnerability? | Issues with the label `P0` | Every release |
| 4 | Was every crash that fuzzing found fixed within 7 days of its discovery? | The dates of the issues with `[fuzz]`. Write the longest time into the record | Every release |
| 5 | Did the soak run of 24 hours end within its limits? | The workflow `soak` on this version | A stable release |
| 6 | Did the last `nightly` and `weekly` run pass on this commit or a later one of `main`? | The runs on GitHub | Every release |
| 7 | Is every quarantined test one that has an owner and a date that has not passed? | `tests/quarantine.json` | Every release |
| 8 | Does every budget hold, or is there an accepted exception? | The job `performance`, [exceptions.md](../perf/exceptions.md) | A stable release |

## Record

| Version | Date | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | Signed off by (role) | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|

There has been no release.
