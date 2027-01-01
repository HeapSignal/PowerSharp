# The documentation site

An Angular app whose pages are all written as static files ([ADR-0013](../spec/adr/0013-angular-docs-site.md)). It has the guides, the reference of the public API from the built assemblies and their XML documentation, every diagnostic code, the JSON schemas, `llms.txt`, the changelog and a search. The slides on the first page are made and drawn by PowerSharp while the site is built, by the code that the page shows.

Install the packages once, with the Node.js version of `apps/docs/.nvmrc`:

```bash
npm ci --prefix apps/docs --ignore-scripts
```

Write the site:

```bash
bash eng/ci/docs-site.sh artifacts/docs-site next
```

It works in three steps. `tools/DocsSite content` writes what is on the pages as JSON files, with the slides and files beside them. `npm run build` in `apps/docs` renders every page. `tools/DocsSite finish` puts both together. The last step ends with exit code 1 and names the page when a link, a picture or a place on a page does not exist, or when a page breaks one of the accessibility rules that `AccessibilityChecker` reads from the files. [The record of the audits](../accessibility/site-audit.md) says what a person checks before a release.

The base of every page is relative, so the site works in any folder of any web server.

| File | What |
|---|---|
| `docs/site/site.json` | The contents: which documents are guides, and in which order. A test fails when a file of `docs/guides` is missing here |
| `docs/site/404.html` | The page for an address that does not exist |
| `docs/site/assets` | The icon, and the fonts Archivo and JetBrains Mono from Google Fonts under the SIL Open Font License 1.1, with their licenses. The `.woff2` files are for the browser, the `.ttf` files for the slides that PowerSharp draws |
| `docs/site/playground` | The examples of the playground. `playground.json` lists them; see below |
| `apps/docs/src/app` | The parts of the pages. `content.ts` has the shapes of the JSON files, which `tools/DocsSite/PageData.cs` writes |
| `apps/docs/src/styles.css` | How the site looks. No request goes to another host |
| `apps/docs/policy/allowlist.json` | The npm packages that are allowed |

`licenses.txt` of the finished site has the licenses of PowerSharp, of the fonts and of the packages in the scripts. Every page links to it.

## The first page

The visitor plays with slides there, without WebAssembly. Each part is a class in `tools/DocsSite/Slides` that builds a deck. `tools/DocsSite content` draws its slides and saves the deck beside them, and the page only shows them:

| Class | What the visitor does |
|---|---|
| `HouseSlides` | Turns the 48 slides of a day in a house, and clicks on what is odd. `Stories` has the places and times |
| `MixSlides` | Ends a sentence with a topic, a teller and a look. There is a slide for every way to end it |
| `MeetingGame` | Escapes from a meeting. The links and triggers of the deck are the game, and the HTML5 player plays it |

The examples of the playground are not shown there, so the two do not repeat each other.

## The playground

`playground/csharp/` and `playground/operations/` run PowerSharp in the browser ([ADR-0014](../spec/adr/0014-playground-in-the-browser.md)). The program is `tools/DocsPlayground`: `dotnet publish` makes it, and `eng/ci/docs-site.sh` does that first.

To add an example, write a file in `docs/site/playground/csharp` and an entry in `playground.json`: its name, its theme, one sentence that says what to change, the guide that it belongs to, and what its first slide shows, for people who cannot see it. The JSON of the example is made from its deck. Then run it and look at the picture and the show, whose paths are printed:

```bash
dotnet run --project tools/DocsSite -c Release -- examples . artifacts/docs-site/next my-example
```

The code has to be able to do without files, network, threads, Brotli, AES and RSA, and has the fonts Archivo and JetBrains Mono. When the site is written, a check runs all examples in a browser:

```bash
node tools/DocsPlayground/e2e/run-headless.mjs --browser "$(command -v google-chrome)"
```

On the web the large files come from a bucket of Cloudflare R2: `eng/release/playground-files.sh` moves them there when the site is deployed, and says so in `playground/app/program.json`. The bucket has `next` and one folder for each major version, and a new build overwrites the one before; each folder has two places, so the pages that are on the web keep their files until the new ones are deployed. On your computer they are in the site. The `docs` workflow has the key in the secrets `R2_ACCESS_KEY_ID` and `R2_SECRET_ACCESS_KEY`, and the variables `R2_ACCOUNT_ID` and `R2_BUCKET` say where. Without the key everything stays in the site. What a build replaced also leaves the cache of Cloudflare, with the secret `CLOUDFLARE_API_TOKEN` (only "Zone, Cache Purge" for the zone) and the variable `CLOUDFLARE_ZONE_ID`.

## Versions

Every push to `main` deploys the site of `main` as the version `next`, and each page of it says so. Only major versions are kept: the newest release of each has its site in the folder `v<major>`, where the next release of the same major version overwrites it, and the newest of all is also in `latest`, where the first page leads. Until there is a release the first page leads to `next`. `versions.json` lists the versions for the choice in the header.

A release keeps its site as `docs-site.zip` and then starts the `docs` workflow of `main`. [`_docs.yml`](../../.github/workflows/_docs.yml) puts the sites of all releases beside `next` and deploys them to GitHub Pages. The one setting that this needs is in [release.md](../dev/release.md#settings-of-the-repository).

## What is not on it

The specification, the decision records, the backlog and the research notes are for the people who build PowerSharp and stay in the repository. References to them in parentheses, such as requirement numbers, are left out of the text of the pages.
