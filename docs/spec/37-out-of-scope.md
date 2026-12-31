# 37. Out-of-scope list

Status: Draft 0.1 · Area code: CMP · Epic: [E37](../backlog/E37-out-of-scope.md) · Depends on: [00](00-overview.md), [01](01-architecture.md), [30](30-web-exports.md), [34](34-convenience-apis.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope: the **out-of-scope register**, the capabilities that PowerSharp deliberately does not provide, each with the reason, the alternative, and the exact runtime behaviour when a caller or an agent asks for it: SWF export, licensing and metering APIs, build-version constants, live map geodata, vendor AI clients, PowerPoint 95 write, and Xamarin-specific resources, plus the non-goals of [00](00-overview.md) §3.

Out of scope: the features that serve as alternatives, which their own chapters specify. PowerSharp's license is MIT ([ADR-0009](adr/0009-mit-license.md)); nothing in this chapter adds licensing machinery.

## 2. Normative references

- ADR-0007 (AI-first), ADR-0008 (latest-standards policy), ADR-0009 (MIT license).
- Semantic Versioning 2.0.0 (version strings in assembly metadata).
- Adobe SWF File Format Specification, version 19 — cited only to identify the excluded format.
- ECMA-376-1:2016 with [MS-ODRAWXML] chartex elements for map charts (`cx:geography`, `cx:geoCache` and their cached data), as handled by [16](16-charts-model-data.md) and [17](17-charts-rendering.md).
- [MS-PPT] — its scope (PowerPoint 97 and later) is why no public specification exists for PowerPoint 95.

## 3. Concepts and model

### 3.1 Kinds of item

| Kind | Meaning |
|---|---|
| `format` | A file format that is not read or not written |
| `api` | A group of types that PowerSharp does not have |
| `feature` | A part of a supported feature that needs something PowerSharp cannot obtain |
| `resource` | Embedded content that PowerSharp does not generate |
| `nonGoal` | A non-goal of the product as a whole |

### 3.2 Register file

`docs/out-of-scope/register.json` holds the items in the order of section 3.4. Its schema is `schemas/out-of-scope-register.schema.json`. An item has an ID, a name, a kind, the reason, the alternatives with the chapter that specifies each, the behaviour (a summary, and the exception and operation error code when a request can fail), the request keys by which format dispatch and operations find it, and the requirement IDs.

### 3.3 Generated outputs

A generator writes the page `docs/out-of-scope.md` and the internal runtime table with the alternative texts from the register (FR-CMP-001).

### 3.4 Out-of-scope register

| Item | Reason | Alternative | Behaviour when requested |
|---|---|---|---|
| SWF export | Flash Player reached end of life on 31 December 2020 and browsers removed it; no current consumer plays SWF | HTML5 export with animations and transitions, animated GIF and frame sequences ([30](30-web-exports.md)), PDF ([27](27-pdf-export.md)) | No SWF member in `DocumentFormat`; saving to `.swf` throws `UnsupportedFormatException`; operations and tools return `PSA3701` |
| Licensing APIs | PowerSharp is MIT-licensed: no license keys, activation, evaluation limits or watermarks | None needed | No such types |
| Metering APIs | No usage metering and no network access from library code (C3) | Hosts that need usage accounting read the `Meter("PowerSharp")` counters | No such types |
| Build-version constants | Duplicates standard assembly metadata, and constant fields compile into callers and go stale | `AssemblyInformationalVersionAttribute` (SemVer with source revision) and `AssemblyName.Version` | No dedicated type |
| Live map geodata | Creating or re-gridding map charts needs boundary data from an online service that PowerSharp cannot call or license | Map charts load, save and render from their cached geography; new regions need caller-supplied geometry ([16](16-charts-model-data.md)) | `FeatureNotSupportedException`; operations return `PSA3702` |
| Vendor AI clients | Provider neutrality (ADR-0007), no network code in the library | Any `IChatClient`: vendor adapters and local models ([39](39-ai-services-mcp.md)); MCP hosts can also drive the deterministic tools with their own model through the MCP prompts. The agent server application of [41](41-agent-host-web-app.md) may contain a generic client for the OpenAI-compatible chat-completions format with no default endpoint (D-110); it is part of that application, not of any package | Not present |
| PowerPoint 95 write | Obsolete format without a public specification and without current consumers; reading was dropped (D-100) | PPT 97–2003 ([22](22-ppt-binary-io.md)) or PPTX | No save format; loading throws `UnsupportedFormatException` |
| Xamarin-specific resources | Xamarin support ended on 1 May 2024 | XAML output for WPF, WinUI and .NET MAUI apps without project templates ([30](30-web-exports.md)) | Not generated |
| Product non-goals | A full manual editor UI and a player UI (the agent web app of [41](41-agent-host-web-app.md) is a separate deliverable and no library package depends on it), PowerPoint automation, media transcoding, running VBA or ActiveX, pre-.NET 10 targets, `System.Drawing` in the public API | Documented per item in the register | Not present |

## 4. Functional requirements

### 4.1 Out-of-scope behaviour

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-001 | The out-of-scope register MUST be one data file (`docs/out-of-scope/register.json`) that generates `docs/out-of-scope.md` and the alternative texts used by exceptions and operation errors, so docs and runtime cannot disagree. | P1 | M7 | C |
| FR-CMP-002 | `DocumentFormat` MUST NOT define SWF or PowerPoint 95 save formats, and saving to a path with the `.swf` extension MUST throw `UnsupportedFormatException` naming HTML5, animated GIF and PDF as alternatives. | P1 | M6 | U |
| FR-CMP-003 | Saving as PowerPoint 95 MUST NOT be possible, and loading a PowerPoint 95 file MUST throw `UnsupportedFormatException`, also with `ReadBestEffort` (D-100). | P1 | M5 | U |
| FR-CMP-004 | PowerSharp MUST NOT contain license-key, activation, evaluation-limit, watermark or metering code. | P0 | M7 | A |
| FR-CMP-005 | Library code MUST NOT contact any license, activation or metering service. | P0 | M0 | C |
| FR-CMP-006 | Every assembly MUST carry `AssemblyInformationalVersionAttribute` with the SemVer 2.0.0 version and source revision, and PowerSharp MUST NOT expose version constants as public `const` fields. | P1 | M7 | U |
| FR-CMP-007 | The `ActivitySource` and `Meter` named `PowerSharp` MUST be created with the informational version, so hosts can report it. | P2 | M7 | U |
| FR-CMP-008 | Map charts with cached geography MUST load, save and render from the cache, and any request that needs new geodata MUST throw `FeatureNotSupportedException` naming caller-supplied geometry as the alternative. | P1 | M4 | U |
| FR-CMP-009 | PowerSharp packages MUST NOT ship vendor AI clients (the application-level generic client of [41](41-agent-host-web-app.md) FR-AGT-359 is not part of any package), and the documentation MUST show vendor `IChatClient` adapters, local models and the MCP prompts that let a client's own model drive the tools as the alternatives. | P0 | M6 | A |
| FR-CMP-010 | XAML export MUST NOT generate Xamarin project templates, and the documentation MUST show how to embed XAML output in WPF apps and how to show slides in .NET MAUI and WinUI apps, which cannot load the WPF dialect that the export writes (D-077). | P2 | M6 | M |
| FR-CMP-011 | Exceptions raised for out-of-scope requests MUST include the register's alternatives in their message. | P1 | M6 | U |

## 5. Serialization mapping

Not applicable: this chapter defines no document format. Section 3.2 describes the register file.

## 6. Behaviour and algorithms

Format dispatch (entry points, `PowerSharp.Conversion`, the CLI, AI tools and the MCP server) looks requested formats and features up in the register before failing. A match produces `UnsupportedFormatException` or `FeatureNotSupportedException` for API callers, and `PSA3701` or `PSA3702` with the alternatives for operations and tools. Unknown values that are not in the register keep the generic errors of their chapters.

## 7. Rendering rules

Not applicable: nothing in this chapter renders.

## 8. Errors, limits and security

| Code | Meaning | Hint |
|---|---|---|
| PSA3701 | Requested format or feature is out of scope | Lists the register's alternatives, for example `html5`, `gif` or `pdf` instead of `swf` |
| PSA3702 | Map-chart change needs geodata PowerSharp cannot obtain | Supply region geometry through the chart APIs of [16](16-charts-model-data.md) or keep the cached data |

The register is compiled into the library; nothing is read from disk or network when a request is refused.

## 9. Non-functional requirements

None beyond those of [35](35-nfr-performance.md).

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-CMP-003 | Tests MUST assert the behaviour of every register item: `.swf` saves, PowerPoint 95 load and save, map-chart geodata requests, and operation and tool errors `PSA3701` and `PSA3702`. | P1 | M7 | U |
| TR-CMP-004 | An architecture test MUST fail if any PowerSharp assembly defines types for licensing, activation or metering, or public version constants. | P0 | M7 | U |

Epic exit criteria: the register drives docs and runtime behaviour, and every item with runtime behaviour has a test through the API and the operations engine.

## 11. Public types

This chapter adds no public types. Out-of-scope requests raise `UnsupportedFormatException` or `FeatureNotSupportedException` ([01](01-architecture.md) §10).

## 12. AI surface

This chapter adds no `DeckView` field, ref step or operation. It defines how the agent surface answers requests for out-of-scope capabilities.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CMP-090 | Operations and AI tools asked for an out-of-scope format or feature (for example `export_presentation` with format `swf`) MUST fail with `PSA3701`, whose `hint` and `expected` list the register's alternatives. | P1 | M6 | U |
| FR-CMP-091 | Map-chart operations that need new geodata MUST fail with `PSA3702`. | P2 | M6 | U |

## 13. Open questions

1. Whether PowerPoint 95 read stays P3 or is dropped. Decided: dropped. Tracked as D-100.
2. Interface for caller-supplied map geometry. Resolved by T37.03.02: `RegionMapSettings.SetGeometry`.
3. Register data, found by T37.01.01. The register adds ids, request keys (swf, ppt95 and map-chart-geodata, which T37.01.02 may rename), requirement links and split alternatives to the §3.4 table, and the page gains a Requirements column. The PowerPoint 95 row names no PSA code, though FR-CMP-090 suggests PSA3701 for a request through operations. FR-CMP-001 is M7 while S37.01 is M6.
4. Alternatives table, found by T37.01.02. §3.4 and FR-CMP-011 do not say which code an out-of-scope exception carries; the register's operation code is used when it has one (PSA3701, PSA3702), otherwise the format's existing code. FR-CMP-002 covers only saving .swf, so loading .swf keeps the generic error. Operation errors and the map-chart geodata refusal wait for their operations (T37.01.03, T37.01.04).
5. Out-of-scope behaviour and errors, found by T37.01.03 and T37.01.04. Presentation.Load on a .ppt still stops at PptFormat.Read's not-implemented error, so PowerPoint 95 detection is reached only through PptReader.Open until E22 wires the reader. The register gives ppt95 no operation code although FR-CMP-090 asks for PSA3701; OutOfScopeErrors defaults to PSA3701 while API exceptions keep PSA3102, PSA2102 and PS2218 on load. The ppt95 alternatives read as save targets even on a load. No export or map-chart operation exists yet to call the factory.
