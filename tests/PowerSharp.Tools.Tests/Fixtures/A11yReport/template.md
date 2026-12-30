# Report of {{version}}

Commit {{commit}}, {{date}}.

| Check | Tests | Result |
|---|---|---|
| good | `Suite.GoodTests` | {{result:good}} |
| broken | `Suite.BrokenTests.Pages` | {{result:broken}} |
| open | `Suite.OpenTests.WithTool` `Suite.GoodTests.One` | {{result:open}} |
| gone | `Suite.GoneTests` | {{result:gone}} |
| unused | `Suite.OpenTests.OfCorpus` | {{result:unused}} |

| Clause | Level | Note |
|---|---|---|
| 10.1.1.1 | {{level:good=Supports}} | A note by hand |
| 10.1.3.1 | {{level:good,broken=Supports}} | |
| 10.1.3.2 | {{level:good,open=Partially supports}} | |
| 10.3.1.1 | {{level:gone=Supports}} | |
| 10.2.1.1 | Not evaluated | |
