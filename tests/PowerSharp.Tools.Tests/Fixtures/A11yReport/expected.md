# Report of 1.2.0

Commit abc123, 2027-01-31.

| Check | Tests | Result |
|---|---|---|
| good | `Suite.GoodTests` | 3 passed |
| broken | `Suite.BrokenTests.Pages` | 1 failed, 1 passed |
| open | `Suite.OpenTests.WithTool` `Suite.GoodTests.One` | 1 passed, 1 not run |
| gone | `Suite.GoneTests` | 1 not run |
| unused | `Suite.OpenTests.OfCorpus` | 1 not run |

| Clause | Level | Note |
|---|---|---|
| 10.1.1.1 | Supports (good) | A note by hand |
| 10.1.3.1 | **Does not support**: broken failed | |
| 10.1.3.2 | Not evaluated: open did not run | |
| 10.3.1.1 | Not evaluated: gone did not run | |
| 10.2.1.1 | Not evaluated | |
