# PowerSharp

PowerSharp is an MIT-licensed .NET 10 library for creating, reading, editing, converting and rendering presentations in PPTX, PPT and ODP, and in PDF, XPS, SVG, images, HTML and Markdown. It uses only .NET and Microsoft-published packages, with an optional Rust rendering core. On top of the library sit an agent host, an agent server and a Svelte web app, so a person can build decks with an agent over AG-UI, A2A and MCP.

**Status: pre-release.** The library is in `src/`, and its API can still change before 1.0. Not every part of the specification is implemented yet; [STATUS.md](docs/backlog/STATUS.md) shows what is left.

## Packages

To convert files, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`. Each folder of [src](src) has a readme that says what its package does, and [docs/guides](docs/guides) explains the features.

```shell
dotnet new console -o FirstDeck
cd FirstDeck
dotnet add package PowerSharp.Conversion --prerelease
```

Put this into `Program.cs` and start it with `dotnet run`:

```csharp
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using var deck = Presentation.Create();
Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.FindByName("Blank")!);
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1));
slide.Shapes.Shapes.AddTextBox(bounds, "Hello from C#");
deck.Save("first.pptx");
deck.SaveAsPdf("first.pdf");
```

Start with [Get started](docs/guides/getting-started.md). [Everyday tasks](docs/guides/everyday-tasks.md) has short code for charts and tables from data, templates, logos, merging, pictures, notes, themes and passwords. The [command line](docs/guides/cli.md) and the [MCP server](docs/mcp/clients.md) are .NET tools, and the [agent server](docs/guides/agent-server-deployment.md) is an archive of each release.

## Documentation

- [Specification](docs/spec/README.md): chapters 00 to 41, architecture decisions and the standards baseline.
- [Backlog](docs/backlog/README.md): epics, stories and tasks. Progress and the next ready tasks are in [STATUS.md](docs/backlog/STATUS.md).
- [AGENTS.md](AGENTS.md): rules and the starting point for people and agents who implement the project.
- [Decisions](docs/decisions.md): owner decisions, made and pending.

## License

PowerSharp is licensed under the MIT License. See [LICENSE](LICENSE). What it contains of others, and under which licenses, is in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

PowerSharp is an independent project. It is not affiliated with, endorsed by or sponsored by Microsoft or The Document Foundation. Microsoft, Office and PowerPoint are trademarks of the Microsoft group of companies, and LibreOffice is a trademark of The Document Foundation. The names only say what PowerSharp works with.

## Build

The build needs the .NET 11 SDK, which targets `net10.0` (decision [D-112](docs/decisions.md)), and the ASP.NET Core runtime 10, because generators of the build and the tests run on .NET 10. Run:

```bash
dotnet build PowerSharp.slnx -c Release
dotnet test PowerSharp.slnx
```
