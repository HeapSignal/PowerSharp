# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Reads the text that Excel shows for each pair of a file of corpus/charts/numfmt (T31.26.06). $same gets the pairs that agree, in the form of the files in numfmt/excel, and $other
# those that do not, with Excel's text. Only the culture Invariant, the mode Cell and the numbers, texts and truth values are asked for. A person looks at $other before it is used.
param($app, [string] $pairs, [string] $same, [string] $other)
$ErrorActionPreference = 'Stop'
$source = "excel-$($app.Version).$($app.Build)"
$system = $app.UseSystemSeparators; $decimal = $app.DecimalSeparator; $thousands = $app.ThousandsSeparator
$app.UseSystemSeparators = $false; $app.DecimalSeparator = '.'; $app.ThousandsSeparator = ','
$agree = @("# Pairs of $([IO.Path]::GetFileName($pairs)) measured with $($source -replace '^excel-', 'Excel ') by automation (T31.26.06); see ../README.md for the columns.", "code`tvalue`tdate_system`tculture`tmode`texpected`tsource")
$differ = @($agree[0], $agree[1])
$refused = 0
try {
    $book = $app.Workbooks.Add(-4167)
    $cell = $book.Worksheets.Item(1).Range('A1')
    $cell.ColumnWidth = 60
    foreach ($line in [IO.File]::ReadAllLines($pairs)) {
        $fields = $line -split "`t"
        if ($fields.Count -lt 7 -or $fields[0] -eq 'code' -or $fields[3] -ne 'Invariant' -or $fields[4] -ne 'Cell') { continue }
        $code = $fields[0].Replace('\\', [string][char]1).Replace('\t', "`t").Replace('\n', "`n").Replace('\r', "`r").Replace([string][char]1, '\')
        $value = $fields[1]
        $book.Date1904 = $fields[2] -eq '1904'
        $null = $cell.Clear()
        try {
            if ($value -match '^t:(.*)$') { $cell.NumberFormat = '@'; Set-CellValue ($cell) ($Matches[1]) }
            elseif ($value -match '^b:(.*)$') { Set-CellValue ($cell) ($Matches[1] -eq 'TRUE') }
            elseif ($value -match '^(?:n:)?(-?[0-9.].*)$') { Set-CellValue ($cell) ([double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture)) }
            else { continue }
            $cell.NumberFormat = $code
        }
        catch { $refused++; continue }
        $text = ([string] $cell.Text).Replace('\', '\\').Replace("`t", '\t').Replace("`n", '\n').Replace("`r", '\r')
        $row = (@($fields[0..4]) + $text + $source) -join "`t"
        if ($text -ceq $fields[5]) { $agree += $row } else { $differ += $row }
    }
    $book.Close($false)
}
finally { $app.DecimalSeparator = $decimal; $app.ThousandsSeparator = $thousands; $app.UseSystemSeparators = $system }
[IO.File]::WriteAllText($same, ($agree -join "`n") + "`n")
[IO.File]::WriteAllText($other, ($differ -join "`n") + "`n")
"$($agree.Count - 2) agree, $($differ.Count - 2) differ, $refused refused by Excel"
