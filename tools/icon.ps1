# Render the paths from the original project SVG as a Windows icon.
Add-Type -AssemblyName PresentationCore,WindowsBase
[xml]$svg = Get-Content -Raw (Join-Path $PSScriptRoot ../key88.svg)
$visual = [Windows.Media.DrawingVisual]::new()
$dc = $visual.RenderOpen()
$dc.PushTransform([Windows.Media.ScaleTransform]::new(0.5,0.5))
$dc.DrawRoundedRectangle([Windows.Media.Brushes]::Black,$null,[Windows.Rect]::new(0,0,512,512),112,112)
foreach ($path in $svg.svg.g.path) {
  $dc.DrawGeometry([Windows.Media.Brushes]::White,$null,[Windows.Media.Geometry]::Parse($path.d))
}
$dc.Close()
$bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(256,256,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$bitmap.Render($visual)
$encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
$buffer = [IO.MemoryStream]::new()
$encoder.Save($buffer)
$directory = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot ../Assets))
$file = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $directory.FullName key88.ico)))
$file.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
$file.Write([int]$buffer.Length)
$file.Write([int]22)
$file.Write($buffer.ToArray())
$file.Dispose()
