# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Draws metafiles as Windows does, at 150 dots an inch (T14.26.02): <name>.png for each .emf and .wmf of a folder. list.json there has the size in pixels and what is to be played for some of
# them; the others get the size of their header. What is to be played is emf for the plain records and gdi+ for a plain EMF that PowerPoint draws by the rules of GDI+ (spec 14 section 6.7.3);
# without it GDI plays a plain EMF, and GDI+ all other files. GDI draws edges without gray, so each file is drawn four times as large, or as the list says, and reduced by averaging; <name>-plain.png is the direct picture.
# It needs no Office.
param([Parameter(Mandatory)] [string] $Folder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class MetafilePlayer
{
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll")] private static extern IntPtr SetEnhMetaFileBits(int size, byte[] data);
    [DllImport("gdi32.dll")] private static extern bool PlayEnhMetaFile(IntPtr context, IntPtr file, ref Box box);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr file);

    // The bytes that are played. Letters get no gray either: smoothing is a setting of the screen, and it makes them bolder (measured: 3 percent more ink in a black text, 13 percent in one with colors).
    // GDI+ takes a WMF without the placeable header for one of the size of the screen and stretches it, letters too. With a header around its window it plays it as it is.
    private static byte[] Prepare(string path)
    {
        const byte NoSmoothing = 3;
        byte[] data = File.ReadAllBytes(path);
        if (!path.EndsWith(".wmf", StringComparison.OrdinalIgnoreCase))
        {
            for (int at = 0; at + 8 <= data.Length; at += Math.Max(8, BitConverter.ToInt32(data, at + 4))) { if (BitConverter.ToInt32(data, at) == 82) { data[at + 38] = NoSmoothing; } }
            return data;
        }
        bool placeable = BitConverter.ToUInt32(data, 0) == 0x9AC6CDD7;
        short[] box = new short[4];
        bool sized = false;
        int start = placeable ? 22 : 0;
        for (int at = start + (BitConverter.ToUInt16(data, start + 2) * 2); at + 6 <= data.Length; at += Math.Max(3, BitConverter.ToInt32(data, at)) * 2)
        {
            int function = BitConverter.ToUInt16(data, at + 4);
            if (function == 0x02FB) { data[at + 22] = NoSmoothing; }
            if (!sized && (function == 0x020B || function == 0x020C)) { int i = function == 0x020B ? 0 : 2; box[i] = BitConverter.ToInt16(data, at + 8); box[i + 1] = BitConverter.ToInt16(data, at + 6); sized = i == 2; }
        }
        if (placeable || !sized) { return data; }
        var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        short[] words = { unchecked((short)0xCDD7), unchecked((short)0x9AC6), 0, box[0], box[1], (short)(box[0] + box[2]), (short)(box[1] + box[3]), 1440, 0, 0 };
        short sum = 0;
        foreach (short word in words) { writer.Write(word); sum ^= word; }
        writer.Write(sum);
        writer.Write(data);
        return stream.ToArray();
    }

    // The size in pixels at 150 dots an inch.
    public static int[] Measure(string path)
    {
        using (var file = new Metafile(new MemoryStream(Prepare(path)))) { SizeF size = file.PhysicalDimension; return new[] { (int)Math.Round(size.Width / 2540 * 150), (int)Math.Round(size.Height / 2540 * 150) }; }
    }

    public static string Draw(string path, string target, int width, int height, int scale, string playAs)
    {
        using (var picture = new Bitmap(width * scale, height * scale, PixelFormat.Format24bppRgb))
        {
            picture.SetResolution(150 * scale, 150 * scale);
            string kind;
            using (Graphics graphics = Graphics.FromImage(picture))
            {
                graphics.Clear(Color.White);
                bool plainRecords = playAs == "emf";
                using (var file = new Metafile(new MemoryStream(Prepare(path))))
                {
                    kind = file.GetMetafileHeader().Type.ToString();
                    // GDI+ turns a WMF without the placeable header into an EMF in memory and calls it one, but the file stays a WMF.
                    bool old = kind.StartsWith("Wmf", StringComparison.Ordinal) || path.EndsWith(".wmf", StringComparison.OrdinalIgnoreCase);
                    if (old || (!plainRecords && (kind != "Emf" || playAs == "gdi+"))) { graphics.DrawImage(file, new Rectangle(0, 0, picture.Width, picture.Height)); }
                    else { plainRecords = true; }
                    if (old) { plainRecords = false; }
                }
                if (plainRecords)
                {
                    byte[] data = Prepare(path);
                    IntPtr handle = SetEnhMetaFileBits(data.Length, data);
                    if (handle == IntPtr.Zero) { throw new InvalidOperationException("GDI does not read the file."); }
                    IntPtr context = graphics.GetHdc();
                    var box = new Box { Right = picture.Width, Bottom = picture.Height };
                    PlayEnhMetaFile(context, handle, ref box);
                    graphics.ReleaseHdc(context);
                    DeleteEnhMetaFile(handle);
                }
            }
            if (scale == 1) { picture.Save(target, ImageFormat.Png); return kind; }
            using (Bitmap small = Reduce(picture, width, height, scale)) { small.Save(target, ImageFormat.Png); }
            return kind;
        }
    }

    private static Bitmap Reduce(Bitmap large, int width, int height, int scale)
    {
        BitmapData from = large.LockBits(new Rectangle(0, 0, large.Width, large.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        byte[] source = new byte[from.Stride * large.Height];
        Marshal.Copy(from.Scan0, source, 0, source.Length);
        large.UnlockBits(from);
        var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        BitmapData to = small.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        byte[] target = new byte[to.Stride * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width * 3; x++)
            {
                int sum = 0;
                for (int j = 0; j < scale; j++) { for (int i = 0; i < scale; i++) { sum += source[(((y * scale) + j) * from.Stride) + (((x / 3 * scale) + i) * 3) + (x % 3)]; } }
                target[(y * to.Stride) + x] = (byte)((sum + (scale * scale / 2)) / (scale * scale));
            }
        }
        Marshal.Copy(target, 0, to.Scan0, target.Length);
        small.UnlockBits(to);
        return small;
    }
}
'@

$known = @{}
$list = Join-Path $Folder 'list.json'
if (Test-Path -LiteralPath $list) { foreach ($one in (ConvertFrom-Json ([IO.File]::ReadAllText($list)))) { $known[$one.name] = $one } }
$drawn = 0; $failed = 0
foreach ($file in @(Get-ChildItem -LiteralPath $Folder -File | Where-Object { '.emf', '.wmf' -contains $_.Extension } | Sort-Object Name)) {
    try {
        $entry = $known[$file.Name]
        $size = if ($entry) { @([int] $entry.width, [int] $entry.height) } else { [MetafilePlayer]::Measure($file.FullName) }
        $scale = if ($entry -and $entry.scale) { [int] $entry.scale } else { 4 }
        $playAs = if ($entry) { [string] $entry.playAs } else { '' }
        $kind = [MetafilePlayer]::Draw($file.FullName, "$($file.FullName).png", $size[0], $size[1], $scale, $playAs)
        $null = [MetafilePlayer]::Draw($file.FullName, (Join-Path $Folder "$($file.BaseName)-plain.png"), $size[0], $size[1], 1, $playAs)
        "$($file.Name) $kind $($size[0]) x $($size[1])"
        $drawn++
    }
    catch { "FAILED $($file.Name): $($_.Exception.Message)"; $failed++ }
}
"$drawn drawn, $failed failed"
if ($failed -or -not $drawn) { exit 1 }
