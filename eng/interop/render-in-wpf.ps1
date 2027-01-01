# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
#
# Loads XAML pages and the pages of an XPS document in WPF and draws both, so that they can be compared (T30.24.03, RR-WEB-006, TR-WEB-012).
#
#   powershell -NoProfile -STA -File eng/interop/render-in-wpf.ps1 -Xaml <folder of slide-N.xaml> -Xps <file.xps> -Output <folder>
#
# It needs Windows PowerShell, which has WPF, and nothing else. For slide N it writes N.xaml.png and N.xps.png at 96 dots per inch on white, and N.xaml.error.txt or
# N.xps.error.txt with the message when WPF does not load the page. The pages are those of the test suite: XamlReader runs what a page asks for, so never give it a page of others.
param([Parameter(Mandatory)][string]$Xaml, [Parameter(Mandatory)][string]$Xps, [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase, ReachFramework

function Save-Visual($visual, [double]$width, [double]$height, [string]$path) {
    $size = [System.Windows.Size]::new($width, $height)
    if ($visual -is [System.Windows.UIElement]) {
        $visual.Measure($size)
        $visual.Arrange([System.Windows.Rect]::new($size))
        $visual.UpdateLayout()
    }

    $bitmap = [System.Windows.Media.Imaging.RenderTargetBitmap]::new([int][Math]::Round($width), [int][Math]::Round($height), 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
    $paper = [System.Windows.Media.DrawingVisual]::new()
    $context = $paper.RenderOpen()
    $context.DrawRectangle([System.Windows.Media.Brushes]::White, $null, [System.Windows.Rect]::new($size))
    $context.Close()
    $bitmap.Render($paper)
    $bitmap.Render($visual)

    # Nothing at all, not even the white paper, is what WPF draws in a session that nobody is connected to.
    $corner = [byte[]]::new(4)
    $bitmap.CopyPixels([System.Windows.Int32Rect]::new(0, 0, 1, 1), $corner, 4, 0)
    if ($corner[3] -eq 0) { throw 'WPF drew nothing. It needs a session that somebody is connected to, at the PC or with Remote Desktop.' }
    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $file = [System.IO.File]::Create($path)
    try { $encoder.Save($file) } finally { $file.Dispose() }
}

function Get-Message($record) {
    $message = $record.Exception
    while ($message.InnerException) { $message = $message.InnerException }
    return $message.GetType().Name + ': ' + $message.Message
}

# A page has the number of its slide, and a hidden slide has no page in either form.
$numbers = @(Get-ChildItem -LiteralPath $Xaml -Filter 'slide-*.xaml' | ForEach-Object { [int]$_.BaseName.Substring(6) } | Sort-Object)
$document = [System.Windows.Xps.Packaging.XpsDocument]::new($Xps, [System.IO.FileAccess]::Read)
try {
    $pages = $document.GetFixedDocumentSequence().DocumentPaginator
    for ($index = 0; $index -lt $numbers.Count; $index++) {
        $number = $numbers[$index]
        try {
            $path = Join-Path $Xaml "slide-$number.xaml"
            $context = [System.Windows.Markup.ParserContext]::new()
            $context.BaseUri = [Uri]::new($path)
            $stream = [System.IO.File]::OpenRead($path)
            try { $canvas = [System.Windows.Markup.XamlReader]::Load($stream, $context) } finally { $stream.Dispose() }
            Save-Visual $canvas $canvas.Width $canvas.Height (Join-Path $Output "$number.xaml.png")
        }
        catch { [System.IO.File]::WriteAllText((Join-Path $Output "$number.xaml.error.txt"), (Get-Message $_)) }

        try {
            $page = $pages.GetPage($index)
            Save-Visual $page.Visual $page.Size.Width $page.Size.Height (Join-Path $Output "$number.xps.png")
        }
        catch { [System.IO.File]::WriteAllText((Join-Path $Output "$number.xps.error.txt"), (Get-Message $_)) }
    }
}
finally { $document.Close() }
"$($numbers.Count) pages"
