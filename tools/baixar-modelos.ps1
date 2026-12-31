# Baixa para models\ os modelos de OCR (PaddleOCR, licenca Apache-2.0, do Hugging Face). Cerca de 190 MB. Necessario antes de
# compilar. O tradutor do ingles para o portugues ja esta no repositorio, em dados\idiomas.
# So aceita os arquivos com que esta versao foi testada: a soma SHA-256 de cada um esta na tabela.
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
'Modelos prontos em ' + (Join-Path $root 'models')
