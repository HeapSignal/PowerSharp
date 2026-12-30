# The documentation site

`tools/DocsSite` writes the site as static files: the guides, the reference of the public API from the built assemblies and their XML documentation, every diagnostic code, the JSON schemas, `llms.txt`, the changelog and a search. The slides on the first page are made and drawn by PowerSharp while the site is built, by the code that the page shows.

```bash
dotnet run --project tools/DocsSite -c Release -- . artifacts/docs-site next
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

Every push to `main` deploys the site of `main` as the version `next`, and each page of it says so. A release has its own site in the folder `v<major.minor>`, and the newest release is also in `latest`, where the first page leads. Until there is a release the first page leads to `next`. `versions.json` lists the versions for the choice in the header.

A release keeps its site as `docs-site.zip` and then starts the `docs` workflow of `main`. [`_docs.yml`](../../.github/workflows/_docs.yml) puts the sites of all releases beside `next` and deploys them to GitHub Pages. The one setting that this needs is in [release.md](../dev/release.md#settings-of-the-repository).

## What is not on it

The specification, the decision records, the backlog and the research notes are for the people who build PowerSharp and stay in the repository. References to them in parentheses, such as requirement numbers, are left out of the text of the pages.
