param([ValidateSet('MicrosoftOffice','LibreOffice')][string]$Engine = 'MicrosoftOffice')
$ErrorActionPreference = 'Stop'
if (Get-Process WINWORD,EXCEL,POWERPNT -ErrorAction SilentlyContinue) {
    throw 'Close Office before generating smoke-test fixtures.'
}
$dir = Join-Path "$env:TEMP\opencode" ("office-test-" + [guid]::NewGuid())
New-Item -ItemType Directory $dir | Out-Null
try {
    $word = New-Object -ComObject Word.Application
    try {
        $doc = $word.Documents.Add()
        $doc.Content.Text = 'Sample document'
        $file = "$dir\sample.docx"
        $doc.SaveAs2([ref]$file)
        $doc.Close([ref]0)
    } finally { $word.Quit([ref]0) }
    $excel = New-Object -ComObject Excel.Application
    try {
        $book = $excel.Workbooks.Add()
        $book.Worksheets.Item(1).Cells.Item(1,1) = 'Sample spreadsheet'
        $book.SaveAs("$dir\workbook.xlsx",51)
        $book.Close($false)
    } finally { $excel.Quit() }
    $powerpoint = New-Object -ComObject PowerPoint.Application
    try {
        $slides = $powerpoint.Presentations.Add(0)
        $slide = $slides.Slides.Add(1,1)
        $slide.Shapes.Title.TextFrame.TextRange.Text = 'Sample slides'
        $slides.SaveAs("$dir\slides.pptx",24)
        $slides.Close()
    } finally { $powerpoint.Quit() }
    $env:COVERTIARCH_OFFICE_FIXTURES = $dir
    $env:COVERTIARCH_OFFICE_ENGINE = $Engine
    & "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test "$PSScriptRoot\..\CovertiArch.slnx" --filter FullyQualifiedName~OfficeIntegration
    if ($LASTEXITCODE) { throw 'Office test failed' }
} finally {
    Remove-Item Env:COVERTIARCH_OFFICE_FIXTURES,Env:COVERTIARCH_OFFICE_ENGINE -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $dir -Recurse -Force
}
