# E37 — Out-of-scope list

- Status: todo
- Milestones: M4, M6
- Priority: P1
- Spec: [37-out-of-scope.md](../spec/37-out-of-scope.md)
- Depends on: E00, E01, E16, E38
- Goal: Requests for out-of-scope capabilities fail clearly and name the alternatives.

## Scope

The out-of-scope register and its runtime behaviour (APIs, operations, tools), the map-chart geodata boundary, and the documentation of alternatives. The features themselves belong to their area epics.

## Exit criteria

1. Every register item has tested runtime behaviour and documentation generated from one data file.
2. The guides show the alternatives to vendor AI clients and to XAML for .NET MAUI and WinUI.

## Stories

### S37.01 — Out-of-scope register and runtime behaviour

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S01.09, T38.03.07
- Spec: FR-CMP-001..003, FR-CMP-011, FR-CMP-090, FR-CMP-091, TR-CMP-003
- Story: As a developer or an agent asking for an unsupported capability, I want a clear error that names the alternatives, so that I can switch to a supported path immediately.
- Acceptance criteria:
  1. Saving to `.swf` and saving as PowerPoint 95 fail with the documented exceptions and alternatives.
  2. Operations and tools return `PSA3701` or `PSA3702` with alternatives in `hint` and `expected`.

#### T37.01.01 — Register data file and page

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-CMP-001
- Files: docs/out-of-scope/register.json, schemas/out-of-scope-register.schema.json, tools/OutOfScope/RegisterGen.cs, docs/out-of-scope.md
- Done when: The register of spec §3.4 is a schema-validated JSON file, and `docs/out-of-scope.md` is generated from it.
- Tests: tools/OutOfScope.Tests/RegisterGenTests.cs validates the file and snapshots the page.

#### T37.01.02 — Runtime alternatives table

- Status: done
- Estimate: S
- Depends on: T37.01.01
- Spec: FR-CMP-001, FR-CMP-011
- Files: src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs, tools/OutOfScope/RegisterCodeGen.cs
- Done when: A generated internal table maps formats and features to their alternative texts, used by exceptions and operation errors.
- Tests: tests/PowerSharp.Tests/OutOfScope/RegisterTableTests.cs compares the table with the JSON.

#### T37.01.03 — SWF and PowerPoint 95 behaviour

- Status: done
- Estimate: S
- Depends on: T37.01.02, T01.09.02
- Spec: FR-CMP-002, FR-CMP-003
- Files: src/PowerSharp/Formats/FormatTable.cs, src/PowerSharp/Formats/DocumentFormat.cs
- Done when: No SWF or PowerPoint 95 save format exists; `.swf` saves and PowerPoint 95 loads throw `UnsupportedFormatException` with the register alternatives.
- Tests: tests/PowerSharp.Tests/OutOfScope/FormatBehaviourTests.cs.

#### T37.01.04 — Operation and tool errors

- Status: done
- Estimate: S
- Depends on: T37.01.02, T38.03.07
- Spec: FR-CMP-090, FR-CMP-091
- Files: src/PowerSharp/Agent/Errors/OutOfScopeErrors.cs
- Done when: `PSA3701` and `PSA3702` are registered with messages, hints and `expected` alternatives, and the export and chart operations use them.
- Tests: tests/PowerSharp.Tests/OutOfScope/OutOfScopeErrorTests.cs asserts codes, hints and alternatives.

#### T37.01.05 — Register behaviour suite

- Status: done
- Estimate: S
- Depends on: T37.01.03, T37.01.04
- Spec: TR-CMP-003
- Files: tests/PowerSharp.Integration.Tests/OutOfScope/RegisterBehaviourTests.cs
- Done when: Every register item with runtime behaviour has an integration test through the API, the operations engine and, when present, the AI tools.
- Tests: The suite itself.

### S37.03 — Map-chart geodata boundary

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S16.01
- Spec: FR-CMP-008
- Story: As a user of decks with map charts, I want them preserved and rendered from their cached data and a clear error when new geodata would be needed, so that map charts never silently break.
- Acceptance criteria:
  1. Map charts round-trip and render from cached geography.
  2. Changes that need new geodata fail with the documented exception.

#### T37.03.01 — Cached geography round trip

- Status: done
- Estimate: S
- Depends on: T16.02.01
- Spec: FR-CMP-008
- Files: tests/PowerSharp.Conformance/Charts/MapChartRoundTripTests.cs
- Done when: Map chart fixtures keep `cx:geography` and `cx:geoCache` byte-equivalent after round trip and render from the cache.
- Tests: The round-trip suite with visual comparison.

#### T37.03.02 — Geodata-required detection

- Status: done
- Estimate: S
- Depends on: T16.17.05
- Spec: FR-CMP-008
- Files: src/PowerSharp/Charts/MapChartGeodataGuard.cs
- Done when: Edits that add regions or change the map's region level without caller geometry throw `FeatureNotSupportedException` with the register alternative.
- Tests: tests/PowerSharp.Tests/Charts/MapChartGeodataGuardTests.cs.

#### T37.03.03 — Map-chart guidance

- Status: done
- Estimate: XS
- Depends on: T37.03.02
- Spec: FR-CMP-008
- Files: docs/guides/map-charts.md
- Done when: The guide explains cached geography and how to supply geometry.
- Tests: The docs build with link checking.

### S37.04 — Alternatives for vendor AI clients and for XAML in apps

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S39.06, T30.24.02
- Spec: FR-CMP-009, FR-CMP-010
- Story: As an application developer, I want documented ways to connect a model of my choice and to show slides in WPF, .NET MAUI and WinUI apps, so that I can build those parts of my app with supported means.
- Acceptance criteria:
  1. Guides show vendor `IChatClient` adapters and local models with PowerSharp.Ai, and the MCP prompts that let a client's own model drive the tools.
  2. A guide shows XAML output in WPF apps and slides in .NET MAUI and WinUI apps.

#### T37.04.01 — Chat client alternatives guide

- Status: done
- Estimate: S
- Depends on: S39.06
- Spec: FR-CMP-009
- Files: docs/guides/ai-clients.md
- Done when: The guide shows vendor adapters and a local model feeding PowerSharp.Ai features, and an MCP host using the server's prompts with its own model, with no vendor code in PowerSharp.
- Tests: The guide's snippets compile in the snippet job.

#### T37.04.02 — XAML embedding guide

- Status: done
- Estimate: S
- Depends on: T30.24.02
- Spec: FR-CMP-010
- Files: docs/guides/xaml-in-apps.md
- Done when: The guide shows XAML output used in WPF apps, and slides shown in .NET MAUI and WinUI apps, which cannot load the WPF dialect of the export (D-077).
- Tests: The guide's snippets compile in the snippet job.

#### T37.04.03 — Architecture check for vendor clients

- Status: done
- Estimate: XS
- Depends on: T01.02.01
- Spec: FR-CMP-009
- Files: tests/PowerSharp.Architecture.Tests/NoVendorClientsTests.cs
- Done when: The test fails if any PowerSharp package assembly references a vendor AI SDK or defines an HTTP client for an AI service, and if the application `PowerSharp.AgentServer` references a vendor AI SDK; the generic OpenAI-compatible client of spec 41 FR-AGT-359 is allowed in the application only, and the test asserts that no package assembly contains it.
- Tests: The test with one fixture violation per rule.
