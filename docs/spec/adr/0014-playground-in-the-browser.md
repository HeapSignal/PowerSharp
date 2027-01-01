# ADR-0014: A playground in the browser, with the C# compiler

Status: Accepted (owner, 2026-12-30; D-211)

## Context

The documentation site shows what PowerSharp makes, but a visitor has to install .NET to change anything. PowerSharp runs in WebAssembly without native code of its own, so an example can run in the page. C# needs a compiler there. The only one is Roslyn, `Microsoft.CodeAnalysis.CSharp`, which section 2.1 of spec 02 allows as a build-time reference only.

## Decision

- The site has two pages: `playground/csharp/` compiles and runs C#, and `playground/operations/` applies JSON operations or imports Markdown. Both have the same examples.
- `tools/DocsPlayground` is the program that both start. It references `Microsoft.CodeAnalysis.CSharp`, which the page for C# downloads and the other page does not. It is a tool of the site: no NuGet package references or contains it.
- Nothing of .NET is downloaded before the visitor has read what it costs (size, time, memory) and pressed the button that names the size. Until then the page shows the slides that were made while the site was built.
- The code of a visitor runs in a Web Worker on their computer. Nothing of it is sent anywhere. Stop ends the worker. The slide show that comes of it is in a frame with an origin of its own, without access to the page.
- Every example runs while the site is built, with the code that runs it in the browser, and a build with an example that fails is refused. The JSON of an example is written from the deck that its C# makes, applied, and compared with that deck. A check in a headless Chromium runs all examples as a visitor does.
- The large files (.NET as WebAssembly, the compiler and its references, 57 MB) come from a bucket of Cloudflare R2, `powersharp-assets.balusu.dev`, and the page says so. `eng/release/playground-files.sh` moves them there before a deployment. The bucket has `next` and a folder for each major version, and a build overwrites the one before (owner, 2027-01-01); each folder has two places that take turns, because the pages of the build before are on the web until the new ones are deployed. The scripts stay on GitHub Pages, and the hash of every file is checked, so the bucket cannot run other code in the page. Only pages of the site may read the bucket (CORS and a rule of the firewall).

## Consequences

- A version of the site has about 170 MB, of which the playground is 65 MB when nothing is in the bucket. GitHub Pages allows 1 GB for all versions together, so the playground is only in `next` and in `latest`, and the pages of the other versions lead to that of `latest` (`eng/release/docs-sites.sh`). After about six major versions the oldest sites have to go.
- A first visit to the C# page downloads about 25 MB, and to the page for operations about 13 MB. From GitHub Pages, with its soft limit of 100 GB a month, that would be about 4,000 first runs of C#. R2 does not charge for traffic. It is free up to 10 GB and 10 million reads a month, and a first run is about 80 reads as long as nothing is in the cache of Cloudflare.
- The bucket is a second service that has to work. A fork without its key keeps all files in its site, and so do the site on a computer and the check in CI.
- No special headers are needed: there are no threads, so the page does not have to be isolated from other origins, and GitHub Pages sends no content security policy that forbids WebAssembly.
- The browser has no Brotli, AES or RSA in .NET. What needs them, such as encrypted decks and signatures, has no example, and the servers, the command line and the native renderer have none either.
- One thread: a long run cannot be interrupted, only ended.

## Alternatives considered

- **A server that runs the code.** Fast on every device. It needs a sandbox, an operator and money, and code would leave the computer of the visitor.
- **JSON operations only.** Half of the download and no compiler. Developers come for the C# API, and the owner wanted both.
- **An online editor of somebody else (.NET Fiddle, try.dot.net).** No own code, but another host gets the visitors and their code, and the version of PowerSharp would not be that of the page.
