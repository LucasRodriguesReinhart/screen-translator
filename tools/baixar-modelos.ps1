# Baixa os modelos de OCR (PaddleOCR, licenca Apache-2.0) do Hugging Face para models\.
# Cerca de 200 MB. Necessario antes de compilar.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot
$names = 'PP-OCRv6_small_det', 'PP-OCRv6_small_rec', 'PP-OCRv6_medium_det', 'PP-OCRv6_medium_rec',
         'korean_PP-OCRv5_mobile_rec', 'eslav_PP-OCRv5_mobile_rec', 'arabic_PP-OCRv5_mobile_rec'
foreach ($name in $names) {
    $dir = Join-Path $root "models\$name"
    New-Item -ItemType Directory -Force $dir | Out-Null
    foreach ($file in 'inference.onnx', 'inference.yml') {
        $target = Join-Path $dir $file
        if (Test-Path $target) { continue }
        Invoke-WebRequest "https://huggingface.co/PaddlePaddle/${name}_onnx/resolve/main/$file" -OutFile $target
        '{0}/{1}  {2:N1} MB' -f $name, $file, ((Get-Item $target).Length / 1MB)
    }
}
'Modelos prontos em ' + (Join-Path $root 'models')
