# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes more workbooks that the import of spreadsheets is tested with (T31.29.06): runs in a cell, defined names, chart sheets, the date system of 1904, and a chart of every type with
# the picture that Excel draws of it. <name>.json beside each workbook has what Excel itself says about it; excel-chart-types-reference.zip has the pictures. All data is made up.
param($app, [string] $out, [string] $only = 'richtext,names,chartsheets,dates1904,charts')
$ErrorActionPreference = 'Stop'
$parts = $only -split ','
$missing = [Type]::Missing

function Write-Facts([string] $name, $facts) {
    $all = [ordered]@{ producer = "Excel $($app.Version) build $($app.Build)" }
    foreach ($key in $facts.Keys) { $all[$key] = $facts[$key] }
    [IO.File]::WriteAllText((Join-Path $out "$name.json"), (ConvertTo-Json -Depth 8 -InputObject $all).Replace("`r`n", "`n") + "`n")
}
function Save-Book($book, [string] $name) {
    $book.RemovePersonalInformation = $true
    $book.SaveAs((Join-Path $out "$name.xlsx"), 51)
    $book.Close($false)
}
function Read-Cells($sheet) {
    @(foreach ($cell in $sheet.UsedRange.Cells) { if ($cell.Text -ne '') { [ordered]@{ sheet = $sheet.Name; cell = $cell.Address($false, $false); text = $cell.Text; hidden = $false } } })
}
# A number that went through a pipeline is wrapped, and Excel refuses it: the cast gives a plain one.
function Write-Rows($sheet, $rows) {
    $r = 1
    foreach ($row in $rows) { $c = 1; foreach ($value in $row) { if ($value -is [int]) { $value = [double] $value }; Set-CellValue $sheet.Cells.Item($r, $c) $value; $c++ }; $r++ }
}
# The texts of the cells of a range as far as the sheet is used, row by row.
function Read-Used($range) {
    $sheet = $range.Worksheet; $used = $sheet.UsedRange
    $lastRow = [Math]::Min($range.Row + $range.Rows.Count, $used.Row + $used.Rows.Count) - 1
    $lastColumn = [Math]::Min($range.Column + $range.Columns.Count, $used.Column + $used.Columns.Count) - 1
    for ($r = $range.Row; $r -le $lastRow; $r++) { for ($c = $range.Column; $c -le $lastColumn; $c++) { $sheet.Cells.Item($r, $c).Text } }
}
function Add-Name($owner, [string] $name, [string] $refersTo, [bool] $visible = $true) {
    try { $null = $owner.Names.Add($name, $refersTo, $visible) } catch { throw "$name $refersTo`: $($_.Exception.Message)" }
}

if ($parts -contains 'richtext') {
    $book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1); $sheet.Name = 'Runs'
    $texts = 'Plain bold plain', 'Italic and underlined', 'Double struck line', 'H2O and m2', 'Big Small', 'Red theme tint', 'Arial in Calibri', "Two`nlines bold", 'Bold cell light', '  blanks  kept  ', 'All of one look'
    for ($i = 0; $i -lt $texts.Count; $i++) { Set-CellValue ($sheet.Cells.Item($i + 1, 1)) $texts[$i] }
    $sheet.Range('A1').Characters(7, 4).Font.Bold = $true
    $sheet.Range('A2').Characters(1, 6).Font.Italic = $true; $sheet.Range('A2').Characters(12, 10).Font.Underline = 2
    $sheet.Range('A3').Characters(1, 6).Font.Underline = -4119; $sheet.Range('A3').Characters(8, 6).Font.Strikethrough = $true
    $sheet.Range('A4').Characters(2, 1).Font.Subscript = $true; $sheet.Range('A4').Characters(10, 1).Font.Superscript = $true
    $sheet.Range('A5').Characters(1, 3).Font.Size = 20; $sheet.Range('A5').Characters(5, 5).Font.Size = 8
    $sheet.Range('A6').Characters(1, 3).Font.Color = 255; $sheet.Range('A6').Characters(5, 5).Font.ThemeColor = 5
    $sheet.Range('A6').Characters(11, 4).Font.ThemeColor = 6; $sheet.Range('A6').Characters(11, 4).Font.TintAndShade = 0.4
    $sheet.Range('A7').Characters(1, 5).Font.Name = 'Arial'
    $sheet.Range('A8').WrapText = $true; $sheet.Range('A8').Characters(5, 5).Font.Bold = $true
    $sheet.Range('A9').Font.Bold = $true; $sheet.Range('A9').Font.Color = 16711680; $sheet.Range('A9').Characters(11, 5).Font.Bold = $false
    $sheet.Range('A10').Characters(3, 6).Font.Italic = $true
    $sheet.Range('A11').Characters(1, 15).Font.Bold = $true
    $cells = @(foreach ($row in 1..$texts.Count) {
        $cell = $sheet.Cells.Item($row, 1); $text = [string] $cell.Value2
        $letters = @(foreach ($i in 1..$text.Length) {
            $font = $cell.Characters($i, 1).Font
            [ordered]@{ look = (@($font.Name, $font.Size, [bool] $font.Bold, [bool] $font.Italic, $font.Underline, [bool] $font.Strikethrough, [bool] $font.Subscript, [bool] $font.Superscript, ('{0:X2}{1:X2}{2:X2}' -f ([int] $font.Color -band 255), (([int] $font.Color -shr 8) -band 255), (([int] $font.Color -shr 16) -band 255))) -join '|'); letter = $text.Substring($i - 1, 1) }
        })
        # Letters that look the same one after the other are a run.
        $runs = @(); foreach ($letter in $letters) { if ($runs.Count -and $runs[-1].look -eq $letter.look) { $runs[-1].text += $letter.letter } else { $runs += [ordered]@{ text = $letter.letter; look = $letter.look } } }
        [ordered]@{ cell = "A$row"; runs = $runs }
    })
    Save-Book $book 'excel-richtext'
    Write-Facts 'excel-richtext' ([ordered]@{ look = 'name|size|bold|italic|underline (-4142 none, 2 single, -4119 double)|strikethrough|subscript|superscript|color'; cells = $cells })
    "excel-richtext $($cells.Count) cells"
}

if ($parts -contains 'names') {
    $book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1); $sheet.Name = 'Sales'
    Write-Rows $sheet @(@('Region', 'Q1', 'Q2', 'Q3'), @('North', 11, 12, 13), @('South', 21, 22, 23), @('West', 31, 32, 33), @('East', 41, 42, 43))
    $other = $book.Worksheets.Add($missing, $sheet); $other.Name = "Year's end"
    Write-Rows $other @(@('Part', 'Share'), @('One', 0.25), @('Two', 0.75))
    $table = $other.ListObjects.Add(1, $other.Range('A1:B3'), $null, 1); $table.Name = 'Shares'
    Add-Name $book 'All_Sales' '=Sales!$A$1:$D$5'
    Add-Name $book 'Total.Row' '=Sales!$5:$5'
    Add-Name $book 'First' '=Sales!$A:$A'
    Add-Name $book 'OneCell' "='Year''s end'!`$B`$3"
    Add-Name $book 'Moving' '=OFFSET(Sales!$A$1,1,0,2,COUNTA(Sales!$1:$1))'
    Add-Name $book 'TwoAreas' '=Sales!$A$1:$A$5,Sales!$C$1:$C$5'
    Add-Name $book 'Rate' '=0.19'
    Add-Name $book 'Hidden_Name' '=Sales!$B$2:$B$3' $false
    Add-Name $book 'OfTable' '=Shares[[#Data],[Share]]'
    Add-Name $book 'WholeTable' '=Shares[#All]'
    Add-Name $book 'Same' '=Sales!$B$2'
    Add-Name $other 'Same' "='Year''s end'!`$A`$2:`$B`$2"
    Add-Name $book 'Chained' '=All_Sales'
    $names = @(foreach ($name in $book.Names) {
        $range = $null; try { $range = $name.RefersToRange } catch { }
        if (-not $range) { try { $range = $app.Evaluate($name.Name) ; if ($range -isnot [__ComObject]) { $range = $null } } catch { $range = $null } }
        $facts = [ordered]@{ name = $name.Name; refersTo = $name.RefersTo; visible = [bool] $name.Visible; areas = 0; sheet = ''; address = ''; texts = '' }
        if ($range) {
            $facts.areas = $range.Areas.Count; $facts.sheet = $range.Worksheet.Name; $facts.address = $range.Address($false, $false)
            if ($range.Areas.Count -eq 1) { $facts.texts = (Read-Used $range) -join '|' }
        }
        $facts
    })
    $cells = @(Read-Cells $sheet) + @(Read-Cells $other)
    Save-Book $book 'excel-names'
    Write-Facts 'excel-names' ([ordered]@{ names = $names; cells = $cells })
    "excel-names $($names.Count) names"
}

if ($parts -contains 'chartsheets') {
    $book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1); $sheet.Name = 'Numbers'
    Write-Rows $sheet @(@('', 'North', 'South'), @('a', 1, 4), @('b', 3, 2), @('c', 2, 5))
    $made = @()
    foreach ($one in @(@('Columns', 51, -1), @('Away', 5, 0), @('Far away', 4, 2))) {
        $chart = $book.Charts.Add($missing, $book.Sheets.Item($book.Sheets.Count))
        $chart.Name = $one[0]; $chart.ChartType = $one[1]; $chart.SetSourceData($sheet.Range('A1:C4')); $chart.HasTitle = $true; $chart.ChartTitle.Text = "Sheet $($one[0])"
        $made += , @($chart, $one[2])
    }
    $last = $book.Worksheets.Add($missing, $book.Sheets.Item($book.Sheets.Count)); $last.Name = 'Secret'; Set-CellValue $last.Range('A1') 'hidden'; $last.Visible = 2
    $null = $sheet.Activate()
    foreach ($one in $made) { $one[0].Visible = $one[1] }
    $sheets = @(foreach ($one in $book.Sheets) { [ordered]@{ name = $one.Name; visible = [int] $one.Visible; chart = ($one.Type -eq 3 -or $one.Type -eq -4109 -or -not ($one | Get-Member -Name UsedRange)); title = $(try { $one.ChartTitle.Text } catch { '' }) } })
    Save-Book $book 'excel-chartsheets'
    Write-Facts 'excel-chartsheets' ([ordered]@{ sheets = $sheets })
    "excel-chartsheets $($sheets.Count) sheets"
}

if ($parts -contains 'dates1904') {
    $book = $app.Workbooks.Add(-4167); $book.Date1904 = $true; $sheet = $book.Worksheets.Item(1)
    $row = 0
    foreach ($value in 0, 0.5, 1, 59, 60, 365, 1462, 44196.25) {
        $row++; $column = 0
        foreach ($code in 'General', 'yyyy-mm-dd', 'd mmm yy', 'dddd', 'yyyy-mm-dd hh:mm:ss', '[h]:mm') { $column++; $cell = $sheet.Cells.Item($row, $column); Set-CellValue $cell $value; $cell.NumberFormat = $code }
    }
    $sheet.Columns.ColumnWidth = 25
    $cells = Read-Cells $sheet
    Save-Book $book 'excel-dates1904'
    Write-Facts 'excel-dates1904' ([ordered]@{ cells = $cells })
    "excel-dates1904 $($cells.Count) cells"
}

if ($parts -contains 'charts') {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $book = $app.Workbooks.Add(-4167); $sheet = $book.Worksheets.Item(1); $sheet.Name = 'Data'
    # The font that the machines of the tests have, as in the decks with charts.
    $fonts = $book.Theme.ThemeFontScheme; $fonts.MajorFont.Item(1).Name = 'Arial'; $fonts.MinorFont.Item(1).Name = 'Arial'
    Write-Rows $sheet @(@('', 'North', 'South', 'West'), @('Jan', 12, 7, 5), @('Feb', 15, 9, 8), @('Mar', 9, 14, 6), @('Apr', 18, 11, 10), @('May', 14, 16, 7))
    $points = $book.Worksheets.Add($missing, $sheet); $points.Name = 'Points'
    Write-Rows $points @(@('X', 'Height', 'Size'), @(1, 4, 10), @(2.5, 7, 22), @(4, 5, 15), @(5.5, 9, 30), @(7, 6, 12))
    $stock = $book.Worksheets.Add($missing, $points); $stock.Name = 'Stock'
    Write-Rows $stock @(@('Day', 'Volume', 'Open', 'High', 'Low', 'Close'), @('Mon', 700, 44, 55, 11, 25), @('Tue', 1000, 25, 57, 12, 38), @('Wed', 1500, 38, 57, 13, 50), @('Thu', 850, 50, 58, 11, 35), @('Fri', 1200, 34, 58, 25, 43))
    $tree = $book.Worksheets.Add($missing, $stock); $tree.Name = 'Tree'
    Write-Rows $tree @(@('Branch', 'Leaf', 'Value'), @('One', 'a', 10), @('One', 'b', 14), @('Two', 'c', 22), @('Two', 'd', 6), @('Three', 'e', 9))
    $steps = $book.Worksheets.Add($missing, $tree); $steps.Name = 'Steps'
    Write-Rows $steps @(@('Step', 'Amount'), @('Start', 100), @('Gain', 30), @('Loss', -45), @('More', 20), @('End', 105))
    $raw = $book.Worksheets.Add($missing, $steps); $raw.Name = 'Raw'
    Write-Rows $raw @(, @('Measured') + @(3, 5, 5, 6, 7, 8, 8, 9, 9, 10, 11, 12, 14, 15, 19, 23 | ForEach-Object { , @($_) }))
    $sources = @{ data = $sheet.Range('A1:D6'); single = $sheet.Range('A1:B6'); xy = $points.Range('A1:B6'); bubble = $points.Range('A1:C6'); hlc = $stock.Range('A1:A6,D1:F6'); ohlc = $stock.Range('A1:A6,C1:F6'); vhlc = $stock.Range('A1:B6,D1:F6'); vohlc = $stock.Range('A1:F6'); tree = $tree.Range('A1:C6'); steps = $steps.Range('A1:B6'); raw = $raw.Range('A1:A17') }
    $types = @(foreach ($type in 51, 52, 53, 54, 55, 56, -4100, 57, 58, 59, 60, 61, 62, 4, 63, 64, 65, 66, 67, -4101) { , @($type, 'data') })
    $types += @(foreach ($type in 5, 69, -4102, 70, 68, 71) { , @($type, 'single') })
    $types += @(foreach ($type in -4120, 80, 1, 76, 77, -4098, 78, 79) { , @($type, 'data') })
    $types += @(foreach ($type in -4169, 72, 73, 74, 75) { , @($type, 'xy') })
    $types += @(15, 'bubble'), @(87, 'bubble'), @(88, 'hlc'), @(89, 'ohlc'), @(90, 'vhlc'), @(91, 'vohlc')
    $types += @(foreach ($type in @(83..86) + @(-4151, 81, 82) + @(92..112)) { , @($type, 'data') })
    $types += @(117, 'tree'), @(120, 'tree'), @(119, 'steps'), @(123, 'steps'), @(122, 'steps'), @(118, 'raw'), @(121, 'raw')
    $board = $book.Worksheets.Add($missing, $raw); $board.Name = 'Charts'
    $pictures = Join-Path $out 'excel-chart-types'
    $null = New-Item -ItemType Directory -Force $pictures; Get-ChildItem -LiteralPath $pictures -Filter *.png | Remove-Item
    $list = @(); $index = 0
    foreach ($one in $types) {
        $type = $one[0]; $source = $sources[$one[1]]
        $top = 10 + 255 * [Math]::Floor($index / 4); $left = 10 + 375 * ($index % 4)
        $shape = $null; $refused = ''
        try {
            if ($type -ge 117 -and $type -le 123) {
                # The newer types take their data from the selection only, and the chart stays on that sheet.
                $target = $source.Worksheet
                $null = $target.Activate(); $null = $source.Select()
                $shape = $target.Shapes.AddChart2(-1, $type, 300, 10 + 255 * @($target.Shapes).Count, 360, 240, $true)
            }
            else {
                # Stock and surface charts exist only with the right data, so each chart begins with columns.
                $target = $board
                $null = $board.Activate(); $null = $board.Range('A1').Select()
                $shape = $board.Shapes.AddChart2(-1, 51, $left, $top, 360, 240, $true)
                $shape.Chart.SetSourceData($source, 2)
                if ($type -ne 51) { $shape.Chart.ChartType = $type }
            }
            $shape.Chart.HasTitle = $true; $shape.Chart.ChartTitle.Text = "Type $type"
            $shape.Name = "Chart $type"
        }
        catch { $refused = ($_.Exception.Message -replace '\s+', ' ') }
        $facts = [ordered]@{ type = $type; source = $one[1]; refused = $refused }
        if ($shape) {
            $facts.isNow = $shape.Chart.ChartType; $facts.name = $shape.Name; $facts.sheet = $target.Name; $facts.left = $shape.Left; $facts.top = $shape.Top; $facts.width = $shape.Width; $facts.height = $shape.Height
            $index++
        }
        $list += $facts
    }
    $app.Calculate()
    # Excel draws a chart into a file only when it was on the screen.
    foreach ($facts in $list) {
        if ($facts.refused -and -not $facts.name) { continue }
        $target = $book.Worksheets.Item($facts.sheet)
        $shape = $target.Shapes.Item($facts.name)
        $app.Goto($target.Range($shape.TopLeftCell.Address()), $true) | Out-Null
        $facts.picture = [bool] $shape.Chart.Export((Join-Path $pictures "$($facts.name).png"), 'PNG')
        $facts.series = @(foreach ($i in 1..$shape.Chart.FullSeriesCollection().Count) {
            $series = $shape.Chart.FullSeriesCollection($i)
            try { "$($series.Name): $(@($series.Values | ForEach-Object { if ($null -eq $_) { '-' } else { ([double] $_).ToString('R', [cultureinfo]::InvariantCulture) } }) -join ',')" } catch { '' }
        })
    }
    $null = $sheet.Activate()
    Save-Book $book 'excel-chart-types'
    Write-Facts 'excel-chart-types' ([ordered]@{ charts = $list })
    $zip = Join-Path $out 'excel-chart-types-reference.zip'
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
    [IO.Compression.ZipFile]::CreateFromDirectory($pictures, $zip)
    "excel-chart-types $($list.Count) types, $(@($list | Where-Object { $_.refused }).Count) refused"
}
