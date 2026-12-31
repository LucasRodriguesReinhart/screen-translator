# Prova o programa publicado numa area de trabalho do Windows, como a pessoa o usa: abre, ve a abertura, liga pelo
# atalho por cima de um navegador e confere. Feito para a maquina do GitHub (muda a resolucao da tela dela).
#   provar-programa.ps1 CAMINHO_DO_EXE PASTA_DAS_FOTOS
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Fotos)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
New-Item -ItemType Directory -Force $Fotos | Out-Null
$falhas = @()

function Confere([bool]$certo, [string]$que) {
    Write-Host ($(if ($certo) { 'ok      ' } else { 'FALHOU  ' }) + $que)
    if (-not $certo) { $script:falhas += $que }
}
function Foto([string]$nome) {
    $tela = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $imagem = New-Object System.Drawing.Bitmap $tela.Width, $tela.Height
    $lapis = [System.Drawing.Graphics]::FromImage($imagem)
    $lapis.CopyFromScreen($tela.Location, [System.Drawing.Point]::Empty, $tela.Size)
    $lapis.Dispose()
    $imagem.Save((Join-Path $Fotos "$nome.png"))
    $imagem.Dispose()
}
# A janela do programa: a camada das legendas tambem e uma janela dele, mas nao tem nada dentro.
function Janela($processo) {
    $dele = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::ProcessIdProperty), $processo.Id
    $maior = $null; $mais = 0
    foreach ($uma in [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $dele)) {
        $tem = $uma.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition).Count
        if ($tem -gt $mais) { $maior = $uma; $mais = $tem }
    }
    return $maior
}
# O que esta escrito nela, como um leitor de tela o le.
function Textos($processo) {
    $janela = Janela $processo
    if (-not $janela) { return @() }
    $janela.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }
}
# Aperta o que tem este nome; se o nome e so o texto dentro do botao, o botao em volta dele.
function Aperta($processo, [string]$nome) {
    $janela = Janela $processo
    if (-not $janela) { return $false }
    $condicao = New-Object System.Windows.Automation.PropertyCondition ([System.Windows.Automation.AutomationElement]::NameProperty), $nome
    foreach ($achada in $janela.FindAll('Descendants', $condicao)) {
        $peca = $achada
        for ($n = 0; $n -lt 5 -and $peca -and $peca -ne $janela; $n++) {
            foreach ($jeito in [System.Windows.Automation.SelectionItemPattern]::Pattern, [System.Windows.Automation.InvokePattern]::Pattern, [System.Windows.Automation.TogglePattern]::Pattern) {
                $forma = $null
                if ($peca.TryGetCurrentPattern($jeito, [ref]$forma)) {
                    if ($forma -is [System.Windows.Automation.SelectionItemPattern]) { $forma.Select() } elseif ($forma -is [System.Windows.Automation.InvokePattern]) { $forma.Invoke() } else { $forma.Toggle() }
                    return $true
                }
            }
            $peca = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($peca)
        }
    }
    return $false
}

Write-Host "tela: $([System.Windows.Forms.Screen]::PrimaryScreen.Bounds)"
$pagina = Join-Path $env:TEMP 'pagina.html'
@'
<!doctype html><meta charset="utf-8"><title>The lighthouse keeper</title>
<body style="margin:60px 80px;background:#fbf8f1;color:#24211c;font:21px/1.6 Georgia,serif;max-width:620px">
<h1 style="font:700 36px/1.3 Arial">The lighthouse keeper</h1>
<p>Every evening, when the last ships had gone home, the keeper climbed the stairs with a lamp in his hand and looked out at the sea.</p>
<p>He had lived there for thirty years. The village thought he was a lonely man, but he had never felt alone, because the light always answered him.</p>
<p>One night the wind broke the window, and the lamp went out. For the first time, the whole coast was dark.</p>
<p>He waited until morning. Then he wrote a letter to his daughter, who lived on the other side of the ocean, and asked her to come back.</p>
'@ | Set-Content -Encoding utf8 $pagina
$perfil = Join-Path $env:TEMP 'navegador-de-prova'
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
# So a pagina e o programa na tela: o terminal que roda isto tambem seria lido.
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep 1
Start-Process $edge "--no-first-run --no-default-browser-check --user-data-dir=`"$perfil`" --window-position=1080,0 --window-size=830,1030 --app=file:///$($pagina -replace '\\', '/')"
Start-Sleep 6

$relogio = [Diagnostics.Stopwatch]::StartNew()
$programa = Start-Process $Exe -PassThru
while ($programa.MainWindowHandle -eq 0 -and $relogio.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 50; $programa.Refresh() }
Write-Host "a primeira janela apareceu em $($relogio.ElapsedMilliseconds) ms"
Start-Sleep -Milliseconds 1400
Foto 'programa-abertura'
Start-Sleep 12
Foto 'programa-termos'
$escrito = Textos $programa
Confere ($escrito -contains 'Leitor') 'a janela principal aparece depois da abertura'
Confere ($escrito -contains 'Concordar e começar') 'na primeira vez, os termos sao perguntados'
[System.Windows.Forms.SendKeys]::SendWait('^%t')
Start-Sleep 2
Confere (-not ((Textos $programa) -contains 'Desligar')) 'sem concordar, o atalho nao liga'
Confere (Aperta $programa 'Política de privacidade') 'a politica abre inteira'
Start-Sleep 1
Foto 'programa-politica'
Confere (Aperta $programa 'Fechar o texto') 'e fecha'
Start-Sleep 1
Confere (Aperta $programa 'Concordar e começar') 'concorda com os termos'
Start-Sleep 1
Foto 'programa-inicio'

# Ao lado da pagina, e nao em cima dela.
$lugarDela = $null
if ((Janela $programa).TryGetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern, [ref]$lugarDela)) { $lugarDela.Move(40, 120) }
Start-Sleep 1

[System.Windows.Forms.SendKeys]::SendWait('^%t')
Start-Sleep 6
Foto 'programa-traduzindo'
Confere (Aperta $programa 'Histórico') 'abre Histórico'
$fim = (Get-Date).AddSeconds(60)
$traduzido = @()
while (-not $traduzido -and (Get-Date) -lt $fim) {
    Start-Sleep 2
    $traduzido = @(Textos $programa | Where-Object { $_ -match 'farol|escada|aldeia|vila' })
}
Confere ([bool]$traduzido) 'o atalho liga, e a pagina do navegador e traduzida'
$traduzido | Select-Object -First 4 | ForEach-Object { Write-Host "   $_" }
Foto 'programa-historico'
foreach ($lugar in 'Leitor', 'Nomes e contexto', 'Ajustes', 'Diagnóstico') {
    Confere (Aperta $programa $lugar) "abre $lugar"
    Start-Sleep 2
    Foto ('programa-' + ($lugar -replace ' .*', '').ToLowerInvariant().Normalize('FormD') -replace '\p{M}', '')
}
# Para o registro: quanto levou cada etapa da primeira traducao da tela inteira, e o que o programa anotou.
foreach ($aba in 'Desempenho', 'Registro') {
    if (Aperta $programa $aba) { Start-Sleep 1; Write-Host "-- $aba"; (@(Textos $programa) -join ' | ') -replace '^.*Registro \| ', '' | Write-Host }
}
$programa.Refresh()
Write-Host "memoria: $([int]($programa.PrivateMemorySize64 / 1MB)) MB privada, $([int]($programa.WorkingSet64 / 1MB)) MB em uso"
Confere (-not $programa.HasExited) 'o programa continua aberto'
$erros = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 2; StartTime = (Get-Date).AddMinutes(-10) } -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'TelaTradutor' }
Confere (-not $erros) 'nenhum erro registrado no Windows'
$erros | Select-Object -First 2 | ForEach-Object { Write-Host $_.Message }
$relogio.Restart()
(Janela $programa).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
Confere ($programa.WaitForExit(15000)) 'fechar a janela encerra o programa'
Write-Host "fechou em $($relogio.ElapsedMilliseconds) ms"

Write-Host "`nfalhas: $(if ($falhas) { $falhas -join '; ' } else { 'nenhuma' })"
exit $falhas.Count
