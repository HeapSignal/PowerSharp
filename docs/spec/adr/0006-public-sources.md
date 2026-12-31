# ADR-0006: Work from public standards and own measurements

Status: Accepted (2026-11-07), revised 2026-12-31

## Context

PowerSharp is published under the MIT license. Its users must be able to rely on the origin of its code and of its built-in content.

## Decision

1. Contributors (people and agents) work from this specification, public standards, the Microsoft open specifications ([MS-PPT], [MS-OI29500], [MS-ODRAW] and others) and their own measurements.
2. Contributors must not use the code, the programs, the documentation or the samples of other presentation libraries as a source. Permissively licensed components that the dependency policy allows are used as dependencies, with their notices.
3. Questions about behaviour are answered from the standards, or by observing files that the team creates in PowerPoint or LibreOffice.
4. Built-in libraries that no standard publishes (SmartArt layout definitions, animation preset templates, default themes, icons, sample templates) are authored by the team, with authorship recorded in the commit history.
5. Every pull request template includes a checkbox by which the contributor confirms these rules for the change.
6. Counsel reviews licenses, patents and the origin of the code before the first public package (FR-GEN-006, D-011).

## Consequences

Some behaviours take longer to match because they are derived from standards and observation.
