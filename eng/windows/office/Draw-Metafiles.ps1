# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Draws metafiles as Windows does, at 150 dots an inch (T14.26.02): <name>.png for each .emf and .wmf of a folder. list.json there has the size in pixels and what is to be played for some of
# them; the others get the size of their header. GDI draws edges without gray, so each file is drawn four times as large and reduced by averaging; <name>-plain.png is the direct picture.
# It needs no Office.
param([Parameter(Mandatory)] [string] $Folder)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class MetafilePlayer
{
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetEnhMetaFileW(string path);
    [DllImport("gdi32.dll")] private static extern bool PlayEnhMetaFile(IntPtr context, IntPtr file, ref Box box);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(IntPtr file);

    // The size in pixels at 150 dots an inch.
    public static int[] Measure(string path)
    {
        using (var file = new Metafile(path)) { SizeF size = file.PhysicalDimension; return new[] { (int)Math.Round(size.Width / 2540 * 150), (int)Math.Round(size.Height / 2540 * 150) }; }
    }

    public static string Draw(string path, string target, int width, int height, int scale, bool plainRecords)
    {
        using (var picture = new Bitmap(width * scale, height * scale, PixelFormat.Format24bppRgb))
        {
            picture.SetResolution(150 * scale, 150 * scale);
            string kind;
            using (Graphics graphics = Graphics.FromImage(picture))
            {
                graphics.Clear(Color.White);
                using (var file = new Metafile(path))
                {
                    kind = file.GetMetafileHeader().Type.ToString();
                    // GDI+ turns a WMF without the placeable header into an EMF in memory and calls it one, but the file stays a WMF.
                    bool old = kind.StartsWith("Wmf", StringComparison.Ordinal) || path.EndsWith(".wmf", StringComparison.OrdinalIgnoreCase);
                    if (old || (!plainRecords && kind != "Emf")) { graphics.DrawImage(file, new Rectangle(0, 0, picture.Width, picture.Height)); }
                    else { plainRecords = true; }
                    if (old) { plainRecords = false; }
                }
                if (plainRecords)
                {
                    IntPtr handle = GetEnhMetaFileW(path);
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
        $plain = $entry -and $entry.playAs -eq 'emf'
        $kind = [MetafilePlayer]::Draw($file.FullName, "$($file.FullName).png", $size[0], $size[1], 4, $plain)
        $null = [MetafilePlayer]::Draw($file.FullName, (Join-Path $Folder "$($file.BaseName)-plain.png"), $size[0], $size[1], 1, $plain)
        "$($file.Name) $kind $($size[0]) x $($size[1])"
        $drawn++
    }
    catch { "FAILED $($file.Name): $($_.Exception.Message)"; $failed++ }
}
"$drawn drawn, $failed failed"
if ($failed -or -not $drawn) { exit 1 }
