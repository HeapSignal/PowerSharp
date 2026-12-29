// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Starts the single-threaded .NET WebAssembly runtime and runs Program.cs with the arguments of the address: ?arg=hash&arg=--scalar. The program writes to the console, which
// tools/WasmHeadlessRunner reads.

import { dotnet } from './_framework/dotnet.js';

try {
    const runtime = await dotnet.withDiagnosticTracing(false).withApplicationArgumentsFromQuery().create();
    const code = await runtime.runMain();
    if (code !== 0) {
        console.log(`FAILED the program ended with ${code}`);
    }
} catch (error) {
    console.log(`FAILED ${String(error).replace(/\s+/g, ' ')}`);
}
