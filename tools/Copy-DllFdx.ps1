<#
  Copia a DLL compilada para a pasta "dll" da FDX no Google Drive (pedido do Heyvid, 29/10/2026).
  A pasta compartilhada aparece em caminhos diferentes em cada PC:
    - G:\Meu Drive\1 FDX ENGENHARIA\2 - Arquivos de Engenharia\dll           (notebook)
    - G:\.shortcut-targets-by-id\<id>\1 FDX ENGENHARIA\2 - Arquivos de Engenharia\dll  (atalho compartilhado)
  O script procura sozinho; se nao achar, so avisa (nao falha o build).
  Uso: tools\Copy-DllFdx.ps1 -Dll <caminho da dll> -Version 2.x.y [-Name C3DPassagemRampa]
  -Name: nome base da DLL na pasta (padrao Civil3D2026Plugin; a avulsa usa C3DPassagemRampa).
  -Versoes: onde ficam as copias por versao. Uma versionada antiga so sai da pasta da FDX depois de guardada ali:
    as compiladas em outro PC (outra conta do Drive) so existem nesta pasta (26/12/2026).
  -Destino: so para teste, uma pasta no lugar da "dll" da FDX.
#>
param(
    [Parameter(Mandatory = $true)][string]$Dll,
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Name = 'Civil3D2026Plugin',
    [string]$Versoes = 'G:\Meu Drive\Civil3D2026Plugin\versoes',
    [string]$Destino = ''
)

$sub = '1 FDX ENGENHARIA\2 - Arquivos de Engenharia'
$bases = @()
if ($Destino -eq '') {
    foreach ($root in @('G:\Meu Drive', 'G:\My Drive')) {
        if (Test-Path (Join-Path $root $sub)) { $bases += (Join-Path $root $sub) }
    }
    if ($bases.Count -eq 0 -and (Test-Path 'G:\.shortcut-targets-by-id')) {
        Get-ChildItem 'G:\.shortcut-targets-by-id' -Directory -ErrorAction SilentlyContinue | ForEach-Object {
            $p = Join-Path $_.FullName $sub
            if (Test-Path $p) { $bases += $p }
        }
    }

    if ($bases.Count -eq 0) {
        Write-Host "AVISO: pasta '$sub' nao encontrada no G: (Google Drive). DLL nao copiada para a pasta dll da FDX."
        exit 0
    }
}

$dest = if ($Destino -ne '') { $Destino } else { Join-Path $bases[0] 'dll' }
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item $Dll (Join-Path $dest "$Name-$Version.dll") -Force
# No G: o Windows nao trava a DLL carregada: com o Civil aberto, trocar/apagar a DLL em uso corrompe o plugin
# ("invalid program", 11/11/2026). Entao so a versionada; a sem numero e as antigas ficam.
if (Get-Process acad -ErrorAction SilentlyContinue) {
    Write-Host "AVISO: Civil 3D aberto: em $dest so foi gravada a $Name-$Version.dll (a $Name.dll e as antigas ficam ate a proxima entrega com o Civil fechado)."
    exit 0
}
try {
    Copy-Item $Dll (Join-Path $dest "$Name.dll") -Force -ErrorAction Stop
} catch {
    Write-Host "AVISO: $Name.dll em uso em $dest; ficou a $Name-$Version.dll."
}
# So a versionada mais nova fica (as antigas confundem). Cada antiga vai antes para as copias por versao, se ainda nao
# estiver la; a que nao puder ser guardada fica na pasta.
$raiz = if ($Name -eq 'Civil3D2026Plugin') { $Versoes } else { Join-Path $Versoes $Name }
$ficaram = 0
foreach ($velha in @(Get-ChildItem $dest -Filter "$Name-*.dll" | Sort-Object LastWriteTime -Descending | Select-Object -Skip 1)) {
    $guardada = Join-Path (Join-Path $raiz $velha.BaseName.Substring($Name.Length + 1)) "$Name.dll"
    if (-not (Test-Path $guardada)) {
        try {
            if (-not (Test-Path $Versoes)) { throw "sem a pasta $Versoes" }
            New-Item -ItemType Directory -Force (Split-Path $guardada) -ErrorAction Stop | Out-Null
            Copy-Item $velha.FullName $guardada -ErrorAction Stop
        } catch {
            $ficaram++
            continue
        }
    }
    Remove-Item $velha.FullName -ErrorAction SilentlyContinue
}
if ($ficaram -gt 0) {
    Write-Host "AVISO: $ficaram versionada(s) antiga(s) ficaram em $dest (nao foi possivel guarda-las em $Versoes)."
}
Write-Host "$Name $Version copiada para $dest"
