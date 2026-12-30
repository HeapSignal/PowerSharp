# ADR-0013: Angular for the documentation site

Status: Accepted (owner, 2026-12-30; D-203)

## Context

`tools/DocsSite` wrote the documentation site as complete HTML files with a style sheet and one script. The owner prefers Angular for the site, with every page written as a static file so that GitHub Pages can serve it. Spec 02 section 2.4 allowed npm packages only under `apps/web`, whose framework is Svelte (ADR-0010).

## Decision

- The site is an Angular app in `apps/docs`. All pages are prerendered (`outputMode: static`); there is no server. The pages can be read without scripts, and with scripts a link changes the page without loading the site again.
- `tools/DocsSite` keeps everything that needs PowerSharp: it reads the guides, the assemblies, the codes and the schemas, makes and draws the slides, and writes the content as JSON files. The app reads them while it is built and when a page is opened. Afterwards the tool puts both together and checks the links and the accessibility of the written pages.
- `apps/docs` is the second place where npm packages are allowed. The policy of section 2.4 holds for it with an allow-list of its own (`apps/docs/policy/allowlist.json`), checked by the script of `apps/web`. Shipped to the browser are `@angular/common`, `@angular/core`, `@angular/platform-browser`, `@angular/router`, `rxjs` and `tslib`, all MIT, Apache-2.0 or 0BSD.
- No .NET project runs npm, and no NuGet package contains anything of the app.

## Consequences

- The build of the site needs Node.js beside the .NET SDK, and takes longer, because thousands of pages are rendered.
- Angular and its tools have to be kept up to date. Dependabot proposes the versions, and the policy check refuses a package that is not listed.
- The repository has two web frameworks. They share no code: the web app is part of the product, the site is not.

## Alternatives considered

- **Keep the own generator for the pages too.** No dependency and the fastest build. The owner prefers a framework with components.
- **Svelte, as in `apps/web`.** One framework less. The owner chose Angular.
- **Let the generator write Angular components.** 3,800 components would be compiled for text that has no behavior.
