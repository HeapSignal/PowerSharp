# ADR-0001: Own API, designed for modern .NET

Status: Accepted (2026-11-07), revised 2026-12-31. The owner may revisit before E01 API review closes.

## Context

PowerSharp needs a public API for documents, rendering, export and import. The API decides whether the library works with NativeAOT and trimming, how much it allocates, how clearly nullability and units are expressed, and whether agents and people find their way in it.

## Decision

PowerSharp defines its own API following [01-architecture](../01-architecture.md#12-public-api-rules): sealed model classes without an interface for each, `Length` and `Angle` value types, records for options, exporters and importers as extension methods, nullable annotations, spans and asynchronous I/O where they help. Names follow the Framework Design Guidelines and the vocabulary of the file formats. The scope is what the chapters of the specification require; each chapter lists its public types with their requirements.

## Consequences

- The API can use current language and runtime features and has no `System.Drawing` types.
- Scope and progress are tracked through requirement IDs and the backlog.
- Every public type passes the API review of E01 before it is frozen.

## Alternatives considered

- An interface for each class: rejected; it doubles the surface and blocks additions without breaking changes.
- `float` points and `System.Drawing` types for geometry and color: rejected; they lose precision and hide the unit.
- The element classes of the file format as the public API: rejected; users would have to know the XML.
