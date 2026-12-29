# Budgets that a release may miss

A release needs every budget of [spec 35](../spec/35-nfr-performance.md) section 9 met on R1. The owner can accept that a budget is missed
for a time. `powersharp-bench release-gate` reads this table (FR-NFR-072, T35.09.04) and writes the rows it used into the release notes.

A row without a reason, without the role that approved it, or without a date fails the gate, and after its last day it counts no more. Only the
owner adds a row, in a commit of its own.

| Budget | Reason | Approved by | Until |
|---|---|---|---|

There is none now.
