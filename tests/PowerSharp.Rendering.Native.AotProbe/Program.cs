// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Rendering.Native.Interop;

// The time of NFR-NAT-003: from the first use of the core to its first context.
long start = Stopwatch.GetTimestamp();
var api = NativeApi.TryCreate(out PsStatus status, out string? failure, out string? offered);
if (api is null)
{
    Console.WriteLine($"native core unavailable: {status} {failure} {offered}");
    return 2;
}

PsStatus created = api.CreateContext(default, out nint context);
double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
api.DestroyContext(context);
Console.WriteLine($"native core {api.LibraryVersion}: context_create {created}");

// powersharp-bench startup reads the milliseconds from the marker line (startup.nativecore.aot).
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"POWERSHARP-MARK {elapsed:R} 0"));
return created == PsStatus.Ok ? 0 : 1;
