# Poe as fotos de uma pasta no registro do GitHub, em texto: quem so tem acesso ao registro tambem as ve.
#   fotos-no-registro.ps1 PASTA [FILTRO]
param([Parameter(Mandatory)][string]$Pasta, [string]$Filtro = '*.png')
Add-Type -AssemblyName System.Drawing
$jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
$quanto = New-Object System.Drawing.Imaging.EncoderParameters 1
$quanto.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 70L
foreach ($foto in Get-ChildItem $Pasta -Filter $Filtro | Sort-Object Name) {
    $imagem = [System.Drawing.Image]::FromFile($foto.FullName)
    $menor = [Math]::Min(1, 1400 / $imagem.Width)
    $copia = New-Object System.Drawing.Bitmap $imagem, ([int]($imagem.Width * $menor)), ([int]($imagem.Height * $menor))
    $memoria = New-Object IO.MemoryStream
    $copia.Save($memoria, $jpeg, $quanto)
    $texto = [Convert]::ToBase64String($memoria.ToArray())
    $linhas = [Text.StringBuilder]::new("FOTO $($foto.BaseName)`n")
    for ($i = 0; $i -lt $texto.Length; $i += 4000) { [void]$linhas.Append('|').Append($texto, $i, [Math]::Min(4000, $texto.Length - $i)).Append("`n") }
    Write-Host ($linhas.Append('FIM').ToString())
    $imagem.Dispose(); $copia.Dispose()
}
