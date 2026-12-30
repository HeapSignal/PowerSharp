#!/usr/bin/env dotnet
// A11yReport: the accessibility conformance report of a release (T35.13.05, NFR-NFR-210, TR-NFR-008).
//
//   dotnet run tools/A11yReport/A11yReport.cs -- --results <dir> --version <version> --commit <sha> --date <yyyy-mm-dd> --out <file> [--template <file>] [--complete]
//
//   --results <dir>    the folder with the TRX files of the accessibility tests, searched with its subfolders
//   --template <file>  the clauses, their checks and the manual notes; default docs/accessibility/conformance-template.md
//   --complete         a check that a clause needs and that did not run is an error too, as in a release
//
// Exit codes: 0 no check failed, 1 a check failed (or did not run, with --complete), 2 usage error or an unreadable file.
#:property PublishAot=false
#:property RestorePackagesWithLockFile=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:include ConformanceReport.cs

return PowerSharp.Tools.Accessibility.ConformanceReport.Run(args, Console.Out, Console.Error);
