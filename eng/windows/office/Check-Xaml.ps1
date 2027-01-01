# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Loads XAML pages in WPF and compares them with the same pages of an XPS file (T30.24.03, RR-WEB-006). Run it in Windows PowerShell with -STA; it needs no Office.
# A picture in which WPF drew nothing, as it does in a disconnected session, is an error of its page and has no similarity: two of them would be equal.
# Jobs: { "name", "xaml": [<file of slide 1>, ...], "xps": <file> }. The report has for each page whether it loaded and the similarity (SSIM of the gray picture in windows of 8 pixels).
param([Parameter(Mandatory)] [string] $JobsPath, [Parameter(Mandatory)] [string] $Out, [int] $Width = 960)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../Common.ps1')
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, ReachFramework, System.Printing
Add-Type -TypeDefinition @'
public static class Similarity
{
    // Both pictures are BGRA with the same size, over white.
    public static double Of(byte[] a, byte[] b, int width, int height)
    {
        double sum = 0; int windows = 0;
        for (int y = 0; y + 8 <= height; y += 4)
        {
            for (int x = 0; x + 8 <= width; x += 4)
            {
                double ma = 0, mb = 0, aa = 0, bb = 0, ab = 0;
                for (int j = 0; j < 8; j++)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        int at = ((((y + j) * width) + x) + i) * 4;
                        double p = (0.0722 * a[at]) + (0.7152 * a[at + 1]) + (0.2126 * a[at + 2]);
                        double q = (0.0722 * b[at]) + (0.7152 * b[at + 1]) + (0.2126 * b[at + 2]);
                        ma += p; mb += q; aa += p * p; bb += q * q; ab += p * q;
                    }
                }
                ma /= 64; mb /= 64;
                double va = (aa / 64) - (ma * ma), vb = (bb / 64) - (mb * mb), c = (ab / 64) - (ma * mb);
                sum += ((2 * ma * mb) + 6.5025) * ((2 * c) + 58.5225) / (((ma * ma) + (mb * mb) + 6.5025) * (va + vb + 58.5225));
                windows++;
            }
        }
        return windows == 0 ? 0 : sum / windows;
    }
}
'@

function ConvertTo-Bitmap($visual, [double] $visualWidth, [double] $visualHeight, [string] $png) {
    $height = [int] [Math]::Round($Width * $visualHeight / $visualWidth)
    $drawing = New-Object Windows.Media.DrawingVisual
    $context = $drawing.RenderOpen()
    $area = New-Object Windows.Rect 0, 0, $Width, $height
    $context.DrawRectangle([Windows.Media.Brushes]::White, $null, $area)
    $brush = New-Object Windows.Media.VisualBrush $visual
    $brush.ViewboxUnits = 'Absolute'; $brush.Viewbox = New-Object Windows.Rect 0, 0, $visualWidth, $visualHeight
    $context.DrawRectangle($brush, $null, $area)
    $context.Close()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $Width, $height, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($drawing)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create($png)
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
    $pixels = New-Object byte[] ($Width * $height * 4)
    $bitmap.CopyPixels($pixels, $Width * 4, 0)
    # The white area is opaque, so a picture with a transparent corner has not even that.
    if ($pixels[3] -eq 0) {
        $session = Get-SessionInfo
        throw "WPF drew nothing in this session ($($session.session), $($session.dpi) dpi). It needs a session that somebody is connected to: sign in at the PC or connect with Remote Desktop, and run it again."
    }
    [pscustomobject]@{ Pixels = $pixels; Height = $height }
}

$pages = @()
foreach ($job in @(ConvertFrom-Json ([IO.File]::ReadAllText($JobsPath)) | ForEach-Object { $_ })) {
    $document = $null; $paginator = $null
    try { $document = New-Object Windows.Xps.Packaging.XpsDocument $job.xps, ([IO.FileAccess]::Read); $paginator = $document.GetFixedDocumentSequence().DocumentPaginator } catch { $xpsProblem = $_.Exception.Message }
    $number = 0
    foreach ($file in $job.xaml) {
        $number++
        $page = [ordered]@{ deck = $job.name; page = $number; loaded = $false; ssim = $null; error = '' }
        try {
            $context = New-Object Windows.Markup.ParserContext
            $context.BaseUri = New-Object Uri ((Split-Path -Parent $file) + '\')
            $stream = [IO.File]::OpenRead($file)
            try { $element = [Windows.Markup.XamlReader]::Load($stream, $context) } finally { $stream.Dispose() }
            $page.loaded = $true
            $size = New-Object Windows.Size $element.Width, $element.Height
            $element.Measure($size); $element.Arrange((New-Object Windows.Rect $size)); $element.UpdateLayout()
            $ours = ConvertTo-Bitmap $element $element.Width $element.Height (Join-Path $Out "$($job.name)-$number-xaml.png")
            if (-not $paginator) { throw "The XPS file did not load: $xpsProblem" }
            $other = $paginator.GetPage($number - 1)
            # WPF measures the picture of a VisualBrush in its layout queue and not in GetPage. Without this the tiles of a page can be empty, and which pages lose them depends on what ran before.
            $other.Visual.UpdateLayout()
            $theirs = ConvertTo-Bitmap $other.Visual $other.Size.Width $other.Size.Height (Join-Path $Out "$($job.name)-$number-xps.png")
            if ($ours.Height -ne $theirs.Height) { throw "The heights differ: $($ours.Height) and $($theirs.Height)." }
            $page.ssim = [Math]::Round([Similarity]::Of($ours.Pixels, $theirs.Pixels, $Width, $ours.Height), 4)
        }
        catch { $page.error = $_.Exception.Message }
        $pages += $page
    }
    if ($document) { $document.Close() }
}
[IO.File]::WriteAllText((Join-Path $Out 'xaml.json'), (ConvertTo-Json -Depth 4 -InputObject $pages) + "`n")
"$(@($pages | Where-Object { $_.loaded }).Count) of $($pages.Count) pages loaded"
