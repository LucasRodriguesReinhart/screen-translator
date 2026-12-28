# Gera src\TelaTradutor.App\app.ico: o simbolo LN da LN STUDIOS (L branco, N aceso em Azul LN) sobre o
# quadrado Noite. As hastes caem em pixel inteiro em cada tamanho; so a diagonal do N e suavizada.
Add-Type -AssemblyName System.Drawing
$night = [Drawing.Color]::FromArgb(255, 0x05, 0x08, 0x1A)
$light = [Drawing.Color]::FromArgb(255, 0x2A, 0x4D, 0xFF)

# As medidas dos dois desenhos da marca, na caixa de 120: haste e pe do L, haste do N, quanto a diagonal
# entra no topo alem da haste, e a inclinacao dela. O pequeno (N mais grosso) e o de simbolos ate 32 px.
$small = @{ Stem = 30; Foot = 30; Bar = 22.5; Notch = 5.39; Lean = 0.69 }
$normal = @{ Stem = 33; Foot = 31; Bar = 16.5; Notch = 4.46; Lean = 0.742 }

# Tamanho do icone -> lado do simbolo. Todos deixam uma borda Noite, nem que seja de 1 px (o de 16): sem ela, sobre
# fundo claro (lista do Explorador, barra de tarefas pequena no tema claro) o L branco some e fica so o N.
$sizes = [ordered]@{ 16 = 14; 20 = 16; 24 = 20; 32 = 28; 40 = 32; 48 = 40; 64 = 54; 128 = 80; 256 = 160 }

function Get-Pixel([double]$value) { [math]::Round($value, [MidpointRounding]::AwayFromZero) }

$images = foreach ($size in $sizes.Keys) {
  $side = $sizes[[object]$size]
  $draw = if ($side -le 32) { $small } else { $normal }
  $k = $side / 120
  $stem = Get-Pixel ($draw.Stem * $k); $floor = $side - (Get-Pixel ($draw.Foot * $k)); $bar = Get-Pixel ($draw.Bar * $k)
  # A diagonal: da ponta de cima, ao lado da haste esquerda, a de baixo, ao lado da direita.
  $left = $stem + $bar; $right = $side - $bar; $notch = $draw.Notch * $k
  $fall = ($right - $left - $notch) / $draw.Lean

  $bmp = New-Object Drawing.Bitmap $size, $size
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'Half'; $g.Clear($night)
  $margin = ($size - $side) / 2
  $g.TranslateTransform($margin, $margin)
  # O N primeiro e o L por cima.
  $n = foreach ($p in @($stem, 0), @(($left + $notch), 0), @($right, $fall), @($right, 0), @($side, 0), @($side, $floor),
    @(($right - $notch), $floor), @($left, ($floor - $fall)), @($left, $floor), @($stem, $floor)) { New-Object Drawing.PointF $p[0], $p[1] }
  $g.FillPolygon((New-Object Drawing.SolidBrush $light), [Drawing.PointF[]]$n)
  $g.FillRectangle([Drawing.Brushes]::White, 0, 0, $stem, $side)
  $g.FillRectangle([Drawing.Brushes]::White, 0, $floor, $side, $side - $floor)
  $g.Dispose(); $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); , $ms.ToArray()
}

$out = New-Object IO.MemoryStream; $wr = New-Object IO.BinaryWriter $out
$wr.Write([uint16]0); $wr.Write([uint16]1); $wr.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count; $i = 0
foreach ($size in $sizes.Keys) {
  $d = if ($size -ge 256) { 0 } else { $size }
  $wr.Write([byte]$d); $wr.Write([byte]$d); $wr.Write([byte]0); $wr.Write([byte]0); $wr.Write([uint16]1); $wr.Write([uint16]32)
  $wr.Write([uint32]$images[$i].Length); $wr.Write([uint32]$offset); $offset += $images[$i].Length; $i++ }
foreach ($img in $images) { $wr.Write($img) }
$target = Join-Path $PSScriptRoot '..\src\TelaTradutor.App\app.ico'
[IO.File]::WriteAllBytes($target, $out.ToArray())
"icone salvo: $((Get-Item $target).Length) bytes, $($sizes.Count) tamanhos"
