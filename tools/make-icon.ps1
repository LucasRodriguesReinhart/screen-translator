# Gera src\TelaTradutor.App\app.ico com o mascote em pixel-art sobre fundo creme.
Add-Type -AssemblyName System.Drawing
$shape = @(
  '..BBBBBBBBBB..',
  '..BBBBBBBBBB..',
  '..BBEBBBBEBB..',
  'BBBBEBBBBEBBBB',
  'BBBBBBBBBBBBBB',
  '..BBBBBBBBBB..',
  '..BBBBBBBBBB..',
  '...B.B..B.B...',
  '...B.B..B.B...')
$orange = [Drawing.Color]::FromArgb(255, 0xD9, 0x77, 0x57)
$ink = [Drawing.Color]::FromArgb(255, 0x1F, 0x1E, 0x1B)
$cream = [Drawing.Color]::FromArgb(255, 0xFA, 0xF9, 0xF5)
$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($s in $sizes) {
  $bmp = New-Object Drawing.Bitmap $s, $s
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
  $r = [float]($s * 0.22); $path = New-Object Drawing.Drawing2D.GraphicsPath
  $w = [float]($s - 1)
  $path.AddArc(0, 0, $r, $r, 180, 90); $path.AddArc($w - $r, 0, $r, $r, 270, 90)
  $path.AddArc($w - $r, $w - $r, $r, $r, 0, 90); $path.AddArc(0, $w - $r, $r, $r, 90, 90); $path.CloseFigure()
  $g.FillPath((New-Object Drawing.SolidBrush $cream), $path)
  $g.SmoothingMode = 'None'
  $cell = [math]::Floor($s * 0.86 / 14); if ($cell -lt 1) { $cell = 1 }
  $ox = [math]::Floor(($s - 14 * $cell) / 2); $oy = [math]::Floor(($s - 9 * $cell) / 2)
  for ($y = 0; $y -lt 9; $y++) { for ($x = 0; $x -lt 14; $x++) {
    $c = $shape[$y][$x]; if ($c -eq '.') { continue }
    $color = if ($c -eq 'E') { $ink } else { $orange }
    $g.FillRectangle((New-Object Drawing.SolidBrush $color), $ox + $x * $cell, $oy + $y * $cell, $cell, $cell) } }
  $g.Dispose(); $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $wr = New-Object IO.BinaryWriter $out
$wr.Write([uint16]0); $wr.Write([uint16]1); $wr.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $d = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
  $wr.Write([byte]$d); $wr.Write([byte]$d); $wr.Write([byte]0); $wr.Write([byte]0); $wr.Write([uint16]1); $wr.Write([uint16]32)
  $wr.Write([uint32]$images[$i].Length); $wr.Write([uint32]$offset); $offset += $images[$i].Length }
foreach ($img in $images) { $wr.Write($img) }
$target = Join-Path $PSScriptRoot '..\src\TelaTradutor.App\app.ico'
[IO.File]::WriteAllBytes($target, $out.ToArray())
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\.tools\icone-256.png'), $images[-1])
"icone salvo: $((Get-Item $target).Length) bytes"
