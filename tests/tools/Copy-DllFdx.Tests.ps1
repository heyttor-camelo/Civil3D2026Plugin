<#
  Ensaio do tools\Copy-DllFdx.ps1 com pastas de mentira (nao toca no G: nem na pasta da FDX).
  Confere que uma DLL versionada antiga so sai da pasta depois de guardada nas copias por versao.
  Rode com o Civil 3D fechado: com o acad.exe aberto o script nao limpa nada, de proposito.
  Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tests\tools\Copy-DllFdx.Tests.ps1
  Termina em "=== FIM | FALHA 0".
#>
param([string]$Script = (Join-Path $PSScriptRoot '../../tools/Copy-DllFdx.ps1'))
$ErrorActionPreference = 'Stop'
if (Get-Process acad -ErrorAction SilentlyContinue) {
    'Civil 3D aberto (acad.exe): o Copy-DllFdx.ps1 nao limpa nada. Rode este ensaio com o Civil fechado.'
    exit 0
}
$t = Join-Path ([IO.Path]::GetTempPath()) ("fdx-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$dest = Join-Path $t 'dll'; $arq = Join-Path $t 'versoes'; $novo = Join-Path $t 'nova.dll'
New-Item -ItemType Directory -Force $dest, $arq | Out-Null
'nova' | Set-Content $novo
$falhas = 0
function Confere($nome, $ok) { if ($ok) { "OK    $nome" } else { $script:falhas++; "FALHA $nome" } }

# 1. Duas antigas, uma ja guardada (com outro conteudo: nao pode ser trocada) e uma nao.
'v100' | Set-Content (Join-Path $dest 'Civil3D2026Plugin-1.0.0.dll'); (Get-Item (Join-Path $dest 'Civil3D2026Plugin-1.0.0.dll')).LastWriteTime = (Get-Date).AddDays(-3)
'v101' | Set-Content (Join-Path $dest 'Civil3D2026Plugin-1.0.1.dll'); (Get-Item (Join-Path $dest 'Civil3D2026Plugin-1.0.1.dll')).LastWriteTime = (Get-Date).AddDays(-2)
'outro' | Set-Content (Join-Path $dest 'OutraCoisa-1.0.0.dll')
New-Item -ItemType Directory -Force (Join-Path $arq '1.0.0') | Out-Null
'ja guardada' | Set-Content (Join-Path $arq '1.0.0/Civil3D2026Plugin.dll')
& $Script -Dll $novo -Version 1.0.2 -Versoes $arq -Destino $dest | Out-Host
Confere 'a nova ficou com numero e sem numero' ((Get-Content (Join-Path $dest 'Civil3D2026Plugin-1.0.2.dll')) -eq 'nova' -and (Get-Content (Join-Path $dest 'Civil3D2026Plugin.dll')) -eq 'nova')
Confere 'as antigas sairam da pasta' (-not (Test-Path (Join-Path $dest 'Civil3D2026Plugin-1.0.0.dll')) -and -not (Test-Path (Join-Path $dest 'Civil3D2026Plugin-1.0.1.dll')))
Confere 'a que faltava foi guardada' ((Get-Content (Join-Path $arq '1.0.1/Civil3D2026Plugin.dll')) -eq 'v101')
Confere 'a ja guardada nao foi trocada' ((Get-Content (Join-Path $arq '1.0.0/Civil3D2026Plugin.dll')) -eq 'ja guardada')
Confere 'arquivo de outro nome ficou' (Test-Path (Join-Path $dest 'OutraCoisa-1.0.0.dll'))

# 2. Sem a pasta das copias por versao: a antiga fica.
$sem = Join-Path $t 'nao-existe'
'nova3' | Set-Content $novo
& $Script -Dll $novo -Version 1.0.3 -Versoes $sem -Destino $dest | Out-Host
Confere 'sem onde guardar, a antiga fica' ((Test-Path (Join-Path $dest 'Civil3D2026Plugin-1.0.2.dll')) -and (Test-Path (Join-Path $dest 'Civil3D2026Plugin-1.0.3.dll')) -and -not (Test-Path $sem))

# 3. Com a pasta de volta, as duas antigas saem guardadas.
'nova4' | Set-Content $novo
& $Script -Dll $novo -Version 1.0.4 -Versoes $arq -Destino $dest | Out-Host
Confere 'na entrega seguinte as que ficaram sao guardadas e saem' ((Get-Content (Join-Path $arq '1.0.2/Civil3D2026Plugin.dll')) -eq 'nova' -and (Get-Content (Join-Path $arq '1.0.3/Civil3D2026Plugin.dll')) -eq 'nova3' -and @(Get-ChildItem $dest -Filter 'Civil3D2026Plugin-*.dll').Count -eq 1)

# 4. A DLL avulsa guarda em versoes\<nome>\<versao>.
'r1' | Set-Content (Join-Path $dest 'C3DPassagemRampa-1.0.0.dll'); (Get-Item (Join-Path $dest 'C3DPassagemRampa-1.0.0.dll')).LastWriteTime = (Get-Date).AddDays(-1)
& $Script -Dll $novo -Version 1.0.1 -Name C3DPassagemRampa -Versoes $arq -Destino $dest | Out-Host
Confere 'a avulsa guarda na pasta com o nome dela' ((Get-Content (Join-Path $arq 'C3DPassagemRampa/1.0.0/C3DPassagemRampa.dll')) -eq 'r1' -and -not (Test-Path (Join-Path $dest 'C3DPassagemRampa-1.0.0.dll')) -and (Test-Path (Join-Path $dest 'Civil3D2026Plugin-1.0.4.dll')))
Remove-Item $t -Recurse -Force
"=== FIM | FALHA $falhas"
