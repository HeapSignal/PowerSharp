# OpenSSF Scorecard

The workflow [`scorecard`](../../.github/workflows/scorecard.yml) judges the default branch every Monday (NFR-NFR-202, NFR-TST-010, FR-PLT-057). [`tools/supply-chain`](../../tools/supply-chain/ScorecardGate.cs) applies our rules to the result:

| Rule | What happens |
|---|---|
| The aggregate score is at least 7.0 | Otherwise the job `scorecard gate` fails |
| An applicable check scores at least 5 | Otherwise it has an issue with the label `scorecard`, which closes when the check is better |
| The score is not lower than a week before | Otherwise there is an issue with the checks that fell; a person closes it |

A check without a score (`n/a`) does not apply. The result is in the summary of the run and in its artifact `scorecard`. It is not sent to the public service of Scorecard.

## First run

Not recorded yet. Put the date, the aggregate score and the score of each check here after the first run.
