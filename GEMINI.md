# GEMINI.md — contexto do Civil3D2026Plugin para o Gemini

Arquivo lido automaticamente pelo **Gemini CLI** (e pelo Gemini Code Assist no modo agente) quando ele é
aberto na pasta deste repositório. O Heyvid trabalha neste plugin com o Claude e com o Gemini, no mesmo
repositório: quem pegar o trabalho continua do ponto em que o outro parou.

**As regras e o contexto ficam num lugar só, o `CLAUDE.md`, importado logo abaixo.** Tudo o que lá diz
"o Claude" vale igual para você, Gemini. Não copie regras para cá: mude o `CLAUDE.md` (assim os dois
arquivos nunca ficam diferentes). Se a importação abaixo não funcionar, leia o `CLAUDE.md` inteiro antes
de qualquer coisa.

@./CLAUDE.md

---

## Antes de começar (obrigatório)

1. `git pull --rebase origin master` — o Claude (na nuvem e nos PCs) também dá push no `master`.
2. Leia as entradas do topo de `docs/DIARIO.md` (o que foi feito por último e o que ficou pendente) e,
   se for mexer num módulo, as últimas entradas do `CHANGELOG.md` sobre ele.
3. Confirme a máquina (`$env:COMPUTERNAME`) e se o Civil 3D está aberto (`Get-Process acad`) antes de
   entregar DLL: com o Civil aberto, só DLL com número no nome, nada apagado.

## Resumo das regras que mais pesam

- Português sempre, com o Heyvid e nos textos do plugin. Ele é engenheiro civil, leigo em programação e git.
- Git: **só `master`**, sem branches nem pull requests; `pull --rebase` antes, `push origin master` depois.
- Toda mudança no plugin: sobe `PluginVersions.cs` (plugin + módulo), entrada no topo do `CHANGELOG.md`,
  `README.md` se mudou comando/uso, compila (`dotnet build ... -c Release -p:Platform=x64`, DLL net8) e
  entrega no Drive (`G:\Meu Drive\Civil3D2026Plugin\atual` e `versoes\<v>`) e na pasta `dll` da FDX.
  Detalhes na seção "Build e entrega" do `CLAUDE.md`.
- Nunca troque `atual\Civil3D2026Plugin.dll` com o Civil aberto; entregue a numerada.
- Catálogo FDX mudou: sincronize com o Drive guardando a cópia antiga como backup.
- Lote em várias pranchas/peças: confirmação + jeito de desfazer.
- Diagnostique sozinho (log em `%LOCALAPPDATA%\Civil3D2026Plugin\logs`) e só peça teste a ele no fim.

## Ao terminar

Acrescente uma entrada no topo de `docs/DIARIO.md` dizendo que foi feita pelo **Gemini** (data, máquina,
o que mudou, versão entregue, pendências), commit `Diario: <data> <maquina> (Gemini)` e push no `master`.
Assim o Claude sabe o que você fez quando pegar de novo.
