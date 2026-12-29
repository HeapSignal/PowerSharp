#!/usr/bin/env dotnet
// Scorecard: the rules of this project for the result of OpenSSF Scorecard (T36.22.03, NFR-TST-010, NFR-NFR-202, FR-PLT-057).
//
//   dotnet run tools/supply-chain/Scorecard.cs -- --results <file> --out <dir> [--previous <file>]
//
//   --results <file>   the result as JSON (scorecard-action with results_format: json)
//   --previous <file>  the result of the run before; a missing file is skipped
//   --out <dir>        gets summary.md, and issues.json with the texts of the issues for eng/ci/sync-issues.sh
//
// Exit codes: 0 the aggregate score is at least 7.0, 1 it is below, 2 usage error or an unreadable result.
#:property PublishAot=false
#:property RestorePackagesWithLockFile=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include ScorecardGate.cs

return PowerSharp.Tools.SupplyChain.ScorecardGate.Run(args, Console.Out, Console.Error);
