# Offline structural review of the eight F02 samples. No Office installation or network access required.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$folder = Join-Path $PSScriptRoot '..\docs\samples\v1-f02'
foreach ($kind in 'Cases','Assessments','Referrals','Payments') {
    $base = Join-Path $folder "$kind-sample"
    $archive = [IO.Compression.ZipFile]::OpenRead("$base.xlsx")
    try {
        $reader = [IO.StreamReader]::new($archive.GetEntry('xl/worksheets/sheet1.xml').Open())
        try { [xml]$sheet = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $rows = $sheet.worksheet.sheetData.row
        if ($rows.Count -ne 67 -or $sheet.worksheet.sheetViews.sheetView.rightToLeft -ne '1' -or
            $sheet.SelectNodes("//*[local-name()='f' or local-name()='hyperlink']").Count -or
            $sheet.SelectNodes("//*[local-name()='c' and @t!='inlineStr']").Count -or
            ($sheet.OuterXml.Contains('1234567890123456789') -ne ($kind -eq 'Payments'))) {
            throw "Invalid $kind workbook"
        }
    } finally { $archive.Dispose() }
    $pdf = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$base.pdf"))
    if (!$pdf.StartsWith('%PDF-') -or !$pdf.Contains('Vazirmatn') -or !$pdf.Contains('/ToUnicode') -or
        !$pdf.Contains('/CharProcs') -or $pdf -notmatch '/Count [2-9]' -or $pdf -match '/JavaScript|/Launch\b') {
        throw "Unexpected $kind sample structure"
    }
    Write-Output "$kind XLSX and PDF structural checks PASS"
}
