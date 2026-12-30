# The documentation site

`tools/DocsSite` writes the site as static files: the guides, the reference of the public API from the built assemblies and their XML documentation, every diagnostic code, the JSON schemas, `llms.txt`, the changelog and a search. The slides on the first page are made and drawn by PowerSharp while the site is built, by the code that the page shows.

```bash
dotnet run --project tools/DocsSite -c Release -- . artifacts/docs-site 0.1
```

It ends with exit code 1 and names the page when a link, a picture or a place on a page does not exist, or when a page breaks one of the accessibility rules that `AccessibilityChecker` reads from the files. [The record of the audits](../accessibility/site-audit.md) says what a person checks before a release. The search needs a web server; everything else also works from the files.

| File | What |
|---|---|
| `site.json` | The contents: which documents are guides, and in which order. A test fails when a file of `docs/guides` is missing here |
| `assets/site.css`, `assets/site.js` | How it looks and what moves. No framework, no request to another host |
| `assets/theme.js` | The chosen theme, before the page is painted |
| `404.html` | The page for an address that does not exist |
| `assets/fonts` | Archivo and JetBrains Mono from Google Fonts under the SIL Open Font License 1.1, with their licenses. The `.woff2` files are for the browser, the `.ttf` files for the slides that PowerSharp draws |

## Versions

The site of a version is in the folder `v<major.minor>`, and the newest one is also in `latest`. `versions.json` lists them for the choice in the header. A release keeps its site as `docs-site.zip`; [`_docs.yml`](../../.github/workflows/_docs.yml) puts the sites of all releases together and deploys them to GitHub Pages. The settings that this needs are in [release.md](../dev/release.md#settings-of-the-repository).

## What is not on it

The specification, the decision records, the backlog and the research notes are for the people who build PowerSharp and stay in the repository. References to them in parentheses, such as requirement numbers, are left out of the text of the pages.
