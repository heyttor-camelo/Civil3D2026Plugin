<#
  Limpa as DLLs versionadas antigas (Civil3D2026Plugin-2.x.y.dll e C3DPassagemRampa-*.dll), deixando as N mais novas,
  em G:\Meu Drive\Civil3D2026Plugin\atual e C:\Temp\hydro-build.
  TRAVA (pedido do Heyvid, 03/12/2026): com o Civil 3D aberto (acad.exe) NAO apaga nada. O Civil pode estar usando
  uma versionada antiga; no G: apagar/trocar a DLL em uso quebra o plugin ("invalid program", 11/11/2026).
  Use sempre este script para limpar (nunca Remove-Item na mao nessas pastas).
  Uso: tools\Limpar-DllsAntigas.ps1 [-Manter 5] [-SoPrevia]
#>
param(
    [int]$Manter = 5,
    [switch]$SoPrevia
)

if (Get-Process acad -ErrorAction SilentlyContinue) {
    Write-Host 'Civil 3D aberto (acad.exe): nenhuma DLL apagada. Rode de novo com o Civil fechado.'
    exit 0
}
if ($Manter -lt 1) { throw 'Manter tem de ser pelo menos 1.' }

$pastas = @('G:\Meu Drive\Civil3D2026Plugin\atual', 'C:\Temp\hydro-build')
foreach ($p in $pastas) {
    if (-not (Test-Path $p)) { continue }
    foreach ($nome in 'Civil3D2026Plugin', 'C3DPassagemRampa') {
        $velhas = Get-ChildItem $p -File -Filter "$nome-*.dll" |
            Sort-Object { try { [version]($_.BaseName.Substring($nome.Length + 1)) } catch { [version]'0.0' } } -Descending |
            Select-Object -Skip $Manter
        foreach ($f in $velhas) {
            if ($SoPrevia) { Write-Host "apagaria $($f.FullName)" }
            else { Remove-Item $f.FullName -ErrorAction SilentlyContinue; Write-Host "apagada $($f.FullName)" }
        }
    }
}
