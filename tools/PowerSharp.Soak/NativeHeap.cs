// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace PowerSharp.Soak;

/// <summary>
/// The heap of the C library, from which the runtime takes the buffers of compression and encryption. The GNU library keeps what was freed in up to eight arenas for each processor and gives it back only
/// from their ends, so the working set rises with the number of threads that ever compressed something at the same time, without anything being kept.
/// </summary>
internal static class NativeHeap
{
    private static readonly TrimFunction? s_trim = Find<TrimFunction>("malloc_trim");

    private static readonly InfoFunction? s_info = Find<InfoFunction>("mallinfo2");

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int TrimFunction(nuint pad);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate Info InfoFunction();

    /// <summary>Gives the free pages back to the system. Only the GNU library has the function; elsewhere nothing happens.</summary>
    /// <returns>The bytes that are in use, or 0 when the library does not say so.</returns>
    public static long Trim()
    {
        _ = s_trim?.Invoke(0);
        return s_info?.Invoke() is { } info ? (long)(info.InUse + info.Mapped) : 0;
    }

    private static T? Find<T>(string name)
        where T : Delegate
    {
        return OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libc.so.6", out nint library) && NativeLibrary.TryGetExport(library, name, out nint function)
            ? Marshal.GetDelegateForFunctionPointer<T>(function)
            : null;
    }

    /// <summary>The structure <c>mallinfo2</c> of malloc.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Info
    {
        public readonly nuint Arena;
        public readonly nuint FreeChunks;
        public readonly nuint FastChunks;
        public readonly nuint MappedRegions;
        public readonly nuint Mapped;
        public readonly nuint MostInUse;
        public readonly nuint FastFree;
        public readonly nuint InUse;
        public readonly nuint Free;
        public readonly nuint Trimmable;
    }
}
