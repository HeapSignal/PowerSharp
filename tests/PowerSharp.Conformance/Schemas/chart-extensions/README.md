# Schemas of the chart extensions

`ChartSchemaTests` checks every written part of a chart against the schemas of the seven extension namespaces of charts. Microsoft publishes them only as the listings of [MS-ODRAWXML], so there is no copy here: `OpenSpecificationSchemas` in `tests/PowerSharp.TestUtilities/Conformance` takes them out of the document of the standards cache when the tests run.

| What | Value |
|---|---|
| Document | [MS-ODRAWXML], Office Drawing Extensions to Office Open XML Structure |
| Revision | `revision 35.0 (2026-10-06)` |
| SHA-256 | `9ac266dbf6ebeccb23ba562614430531cba581dec118479a07ec819328f8d681` |
| Fetched as | suite `ms-odrawxml-extension-schemas` of `tests/external-suites.json` |

`TheRevisionOfTheExtensionSchemas_IsRecorded` fails when the suite has another revision than this table, so that a new revision is looked at (`docs/standards/recheck-charts.md`).

| Prefix | Namespace | Used in |
|---|---|---|
| `c14` | `http://schemas.microsoft.com/office/drawing/2007/8/2/chart` | charts |
| `c15` | `http://schemas.microsoft.com/office/drawing/2012/chart` | charts |
| `c16` | `http://schemas.microsoft.com/office/drawing/2014/chart` | charts |
| `c16r2` | `http://schemas.microsoft.com/office/drawing/2015/06/chart` | charts |
| `c16r3` | `http://schemas.microsoft.com/office/drawing/2017/03/chart` | charts |
| `cs` | `http://schemas.microsoft.com/office/drawing/2012/chartStyle` | chart styles and color styles |
| `cx` | `http://schemas.microsoft.com/office/drawing/2014/chartex` | extended charts |

Four forms that PowerPoint writes and accepts differ from the listings; `PrintedChartSchema` changes these, and only these, in a copy before the check.
