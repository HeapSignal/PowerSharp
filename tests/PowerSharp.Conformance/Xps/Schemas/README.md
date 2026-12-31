# XPS schemas

`XpsSchemaTests` validates exported packages against the XML schemas of the two XPS variants (spec 28 TR-XPS-002). The schemas are not
kept in the repository.

| Variant | Where the schemas come from |
|---|---|
| OpenXPS | The schema archive that Ecma publishes with ECMA-388, the suite `ecma-388-openxps-schemas` of `tests/external-suites.json`. Fetch it with `dotnet run tools/suites/FetchSuites.cs` |
| XPS 1.0 | The schemas that Microsoft publishes under the MIT license in the repository of WPF, the suite `microsoft-xps-1.0-schemas` of the same file. Fetched in the same way. A directory that the variable `POWERSHARP_XPS_SCHEMAS` names is used instead of them |

Without the files of a variant its tests are inconclusive. The test of the validator itself needs no schema files.
