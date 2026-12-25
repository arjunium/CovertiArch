# Render the layered document mark into PNG-compressed Windows icon frames.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase
function Gradient($a,$b) {
    [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($a),
        [Windows.Media.ColorConverter]::ConvertFromString($b),65)
}
$visual = [Windows.Media.DrawingVisual]::new()
$dc = $visual.RenderOpen()
$dc.PushTransform([Windows.Media.RotateTransform]::new(-12,128,128))
$dc.DrawRoundedRectangle((Gradient '#70E8FA' '#0699AD'),$null,[Windows.Rect]::new(29,34,157,195),26,26)
$dc.Pop()
$dc.DrawGeometry((Gradient '#4097FF' '#3734C9'),$null,[Windows.Media.Geometry]::Parse('M 87,15 H 172 L 228,71 V 211 Q 228,239 200,239 H 87 Q 59,239 59,211 V 43 Q 59,15 87,15 Z'))
$dc.DrawGeometry((Gradient '#ACEBFF' '#DAE6FF'),$null,[Windows.Media.Geometry]::Parse('M 172,15 L 228,71 H 191 Q 172,71 172,52 Z'))
$dc.DrawEllipse([Windows.Media.Brushes]::White,$null,[Windows.Point]::new(110,102),17,17)
$dc.DrawGeometry((Gradient '#FFFFFF' '#C9F8FF'),$null,[Windows.Media.Geometry]::Parse('M 84,172 L 112,140 Q 118,132 125,140 L 137,152 L 165,117 Q 173,108 180,118 L 204,150 V 177 Q 204,184 196,184 H 91 Q 84,184 84,177 Z'))
$dc.DrawRoundedRectangle([Windows.Media.Brushes]::White,$null,[Windows.Rect]::new(84,199,81,10),5,5)
$dc.Close()
$sizes = 16,20,24,32,40,48,64,96,128,256
$frames = foreach ($size in $sizes) {
    $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96*$size/256,96*$size/256,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = [IO.MemoryStream]::new()
    $encoder.Save($ms)
    ,$ms.ToArray()
    $ms.Dispose()
}
[IO.File]::WriteAllBytes("$PSScriptRoot\..\src\CovertiArch.App\Assets\mark.png",$frames[-1])
$file = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\..\src\CovertiArch.App\Assets\app.ico"))
try {
    $file.Write([uint16]0)
    $file.Write([uint16]1)
    $file.Write([uint16]$sizes.Count)
    $pos = 6 + 16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++) {
        $file.Write([byte]($sizes[$i]%256))
        $file.Write([byte]($sizes[$i]%256))
        $file.Write([uint16]0)
        $file.Write([uint16]1)
        $file.Write([uint16]32)
        $file.Write([int]$frames[$i].Length)
        $file.Write([int]$pos)
        $pos += $frames[$i].Length
    }
    foreach($bytes in $frames) { $file.Write([byte[]]$bytes) }
} finally { $file.Dispose() }
