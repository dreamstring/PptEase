# Rebuild the embedded application icon with Windows PowerShell on an STA thread.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
function New-PptEaseIconFrame([int]$Size) {
    $layer = [Windows.Media.DrawingVisual]::new()
    $drawing = $layer.RenderOpen()
    $drawing.PushTransform([Windows.Media.ScaleTransform]::new($Size/64, $Size/64))
    $back = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#9C2F18'))
    $front = [Windows.Media.LinearGradientBrush]::new(
        [Windows.Media.ColorConverter]::ConvertFromString('#EE6534'),
        [Windows.Media.ColorConverter]::ConvertFromString('#C63A18'), 65.0)
    $drawing.DrawRoundedRectangle($back, $null, [Windows.Rect]::new(11,13,51,47),8,8)
    $drawing.DrawRoundedRectangle($front, $null, [Windows.Rect]::new(2,4,53,48),8,8)
    $drawing.DrawGeometry([Windows.Media.Brushes]::White, $null,
        [Windows.Media.Geometry]::Parse('F0 M13,42 L13,14 H25 C39,14 39,34 25,34 H20 V42 Z M20,20 V28 H25 C31,28 31,20 25,20 Z'))
    foreach ($y in 14,25,36) {
        $width = if ($y -eq 36) { 20 } else { 8 }
        $drawing.DrawRoundedRectangle([Windows.Media.Brushes]::White,$null,[Windows.Rect]::new(46-$width,$y,$width,6),1,1)
    }
    $drawing.Pop()
    $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size,$Size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($layer)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    try { $encoder.Save($stream); return ,$stream.ToArray() } finally { $stream.Dispose() }
}
$sizes = 256,128,96,64,48,40,36,32,24,20,16
$frames = foreach ($size in $sizes) { New-PptEaseIconFrame $size }
$dest = Join-Path $PSScriptRoot '..\App\PptEase.ico'
$icon = [IO.BinaryWriter]::new([IO.File]::Create($dest))
try {
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $icon.Write([byte]($sizes[$i] % 256))
        $icon.Write([byte]($sizes[$i] % 256))
        $icon.Write([uint16]0)
        $icon.Write([uint16]1)
        $icon.Write([uint16]32)
        $icon.Write([int]$frames[$i].Length)
        $icon.Write([int]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $icon.Write([byte[]]$frame) }
} finally { $icon.Dispose() }
