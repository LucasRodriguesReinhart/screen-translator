# Baixa para models\ os modelos de OCR (PaddleOCR, licenca Apache-2.0, do Hugging Face) e o idioma que vai com o
# programa, ingles para portugues (Mozilla, licenca MPL 2.0). Cerca de 240 MB. Necessario antes de compilar; sem o
# idioma o programa tambem funciona, e o baixa na primeira traducao.
# So aceita os arquivos com que esta versao foi testada: a soma SHA-256 de cada um esta na tabela.
# -SoIdioma baixa so o idioma (36 MB): e o que os testes automaticos usam.
param([switch]$SoIdioma)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot
$from = 'https://huggingface.co/PaddlePaddle'
# Modelo -> soma de inference.onnx, soma de inference.yml
$models = [ordered]@{
    'PP-OCRv6_small_det' = 'd73e0058b7a8086bbd57f3d10b8bcd4ff95363f67e06e2762b5e814fe9c9410e',
        '193f435274bf9f0b5f71a929bbfbcf148282df7e633b34e7c373e8f44741b516'
    'PP-OCRv6_small_rec' = '5435fd747c9e0efe15a96d0b378d5bd157e9492ed8fd80edf08f30d02fa24634',
        'ab078671bb49f06228eadccd34f1bb501e157f7a047095ffb943ba81512c77d1'
    'PP-OCRv6_medium_det' = 'eb13b44b25bb36f89528b68720af8a61d9cf381176107f465db1757b65d086e1',
        '7298d5ead546584af2504d03355f881ac7a7bc0eb1e282d3e159277c1d0af871'
    'PP-OCRv6_medium_rec' = '9c09abf0957f7968c7586464b7397b84ad2387a0497a351af40e9acc71b673ba',
        '991b700facf5b50a7de193468207d5f4255b538dde0d312ae3b7c7a9b6873129'
    'korean_PP-OCRv5_mobile_rec' = '92f0b7785e64fc9090106a241cf4c1eb97472824558272751b88a2a4476d3a08',
        'f757fa1c40e99edcf27e9cce879b93eb2a51fa46f5ef39095689b8c37dd75998'
    'eslav_PP-OCRv5_mobile_rec' = 'b3018ef2b09a0250b6e0c8e871c927098363e5fd4df890cc68e8358eb0aaf1bd',
        '025039bac23eb4a308efcefa4d58eab3af440767815c6ba6938468bf6353ee5a'
    'arabic_PP-OCRv5_mobile_rec' = '799113ebf267fbe742deb99eb36e8d42c9ddc5291ceacf92add41b4d52a59110',
        '21368419e6c016c31db55d316d59e11c128e1913e6e6fe10287084710043d3a6'
}
$files = 'inference.onnx', 'inference.yml'
if ($SoIdioma) { $models.Clear() }
foreach ($name in @($models.Keys)) {
    $dir = Join-Path $root "models\$name"
    New-Item -ItemType Directory -Force $dir | Out-Null
    for ($i = 0; $i -lt $files.Count; $i++) {
        $target = Join-Path $dir $files[$i]
        $sum = $models[$name][$i]
        if ((Test-Path $target) -and (Get-FileHash $target -Algorithm SHA256).Hash -eq $sum) { continue }
        # Nome provisorio ate conferir: um download interrompido nunca fica no lugar do arquivo bom.
        $temp = "$target.parte"
        Invoke-WebRequest "$from/${name}_onnx/resolve/main/$($files[$i])" -OutFile $temp -UseBasicParsing
        if ((Get-FileHash $temp -Algorithm SHA256).Hash -ne $sum) {
            Remove-Item $temp
            throw "$name/$($files[$i]) veio diferente do arquivo testado (soma SHA-256). Se nao foi falha na rede, o modelo mudou na origem."
        }
        Move-Item $temp $target -Force
        '{0}/{1}  {2:N1} MB' -f $name, $files[$i], ((Get-Item $target).Length / 1MB)
    }
}
# O idioma vem comprimido (.gz); a soma e a do arquivo aberto. Os mesmos arquivos estao em LanguagePacks.cs.
$from = 'https://storage.googleapis.com/moz-fx-translations-data--303e-prod-translations-data/models/en-pt/retrain_hr_fix_names_Vnb0RUXTTd67hR-oLHM3eg/exported'
$language = [ordered]@{
    'model.enpt.intgemm.alphas.bin' = '07892fd2544ee79dcb643615d8f2debb9793fae16842e87c328e27a3dd26a770'
    'vocab.enpt.spm' = 'd9f46182823d5bbc84201252b2dfcac28f63e561f0ec827ed858f241864c9def'
    'lex.50.50.enpt.s2t.bin' = 'ccb4c31c9e1899d77a200e71a86958e6ef6c8649627d0bbf3f873b57d9f236bd'
}
$dir = Join-Path $root 'models\idiomas\en-pt'
New-Item -ItemType Directory -Force $dir | Out-Null
foreach ($name in $language.Keys) {
    $target = Join-Path $dir $name
    if ((Test-Path $target) -and (Get-FileHash $target -Algorithm SHA256).Hash -eq $language[$name]) { continue }
    $temp = "$target.parte"
    Invoke-WebRequest "$from/$name.gz" -OutFile "$temp.gz" -UseBasicParsing
    $in = New-Object IO.Compression.GZipStream([IO.File]::OpenRead("$temp.gz"), [IO.Compression.CompressionMode]::Decompress)
    $out = [IO.File]::Create($temp)
    try { $in.CopyTo($out) } finally { $out.Dispose(); $in.Dispose() }
    Remove-Item "$temp.gz"
    if ((Get-FileHash $temp -Algorithm SHA256).Hash -ne $language[$name]) {
        Remove-Item $temp
        throw "en-pt/$name veio diferente do arquivo testado (soma SHA-256)."
    }
    Move-Item $temp $target -Force
    '{0}/{1}  {2:N1} MB' -f 'en-pt', $name, ((Get-Item $target).Length / 1MB)
}
'Modelos prontos em ' + (Join-Path $root 'models')
