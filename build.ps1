# Compila, testa e (com -Publish) gera o executavel.
# Usa o SDK local em .tools\dotnet se existir; senao, o dotnet do PATH.
param([switch]$Publish, [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$local = Join-Path $root '.tools\dotnet\dotnet.exe'
$dotnet = if (Test-Path $local) { $local } else { 'dotnet' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_PACKAGES = Join-Path $root '.tools\nuget'
if (Test-Path $local) { $env:DOTNET_ROOT = Split-Path $local }

& $dotnet build (Join-Path $root 'src\TelaTradutor.App\TelaTradutor.App.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Falha na compilacao.' }

if ($Test) {
    & $dotnet run --project (Join-Path $root 'tests\TelaTradutor.Tests') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Testes falharam.' }
}

if ($Publish) {
    $out = Join-Path $root 'dist'
    & $dotnet publish (Join-Path $root 'src\TelaTradutor.App\TelaTradutor.App.csproj') -c Release -r win-x64 --self-contained true -o $out
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar.' }
    # As licencas de terceiros precisam acompanhar o .exe.
    New-Item -ItemType Directory -Force (Join-Path $out 'licencas') | Out-Null
    Copy-Item (Join-Path $root 'licencas\*'), (Join-Path $root 'docs\AVISOS_DE_TERCEIROS.md') (Join-Path $out 'licencas') -Force
    Get-ChildItem $out | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
}
