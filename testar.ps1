# Testes do TelaTradutor.
#   .\testar.ps1                -> testes de logica (nao abrem janelas)
#   .\testar.ps1 -Simulado      -> ciclo ao vivo com quadros simulados (nao abre janelas)
#   .\testar.ps1 -Tela          -> todos os cenarios na tela (cerca de 3 minutos)
#   .\testar.ps1 -Tela -Cenarios muitos,video,jogo,escala,trocas,estabilidade
# Os cenarios mostram uma janela de teste no canto superior esquerdo do monitor
# principal: nao cubra essa janela enquanto rodam. Somente o texto dela e lido; nos
# cenarios "japones" e "navegador" esse texto vai ao Google para traducao.
param([switch]$Tela, [switch]$Simulado, [string[]]$Cenarios = @())
$root = $PSScriptRoot
$local = Join-Path $root '.tools\dotnet\dotnet.exe'
$dotnet = if (Test-Path $local) { $local } else { 'dotnet' }
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:NUGET_PACKAGES = Join-Path $root '.tools\nuget'
if (Test-Path $local) { $env:DOTNET_ROOT = Split-Path $local }
[Console]::OutputEncoding = [Text.Encoding]::UTF8

& $dotnet build (Join-Path $root 'tests\TelaTradutor.Tests') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao.' }
$exe = Join-Path $root 'tests\TelaTradutor.Tests\bin\Release\net10.0-windows\TelaTradutor.Tests.exe'

if ($Simulado) {
    & $exe --offline
    exit $LASTEXITCODE
}

if (-not $Tela) {
    & $exe
    exit $LASTEXITCODE
}

$Cenarios = @($Cenarios | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$argumentos = @('--integration')
$sufixo = ''
if ($Cenarios.Count -gt 0) {
    $argumentos += '--only', ($Cenarios -join ',')
    $sufixo = '-' + ($Cenarios -join '-')
}
$processo = Start-Process $exe -ArgumentList $argumentos -Wait -PassThru -WindowStyle Hidden
Get-Content (Join-Path $root "docs\evidencias\resultado-integracao$sufixo.txt") -Encoding UTF8
exit $processo.ExitCode
