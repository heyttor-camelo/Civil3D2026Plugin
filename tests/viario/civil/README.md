# Testes do Viário dentro do Civil, sem tela

Comandos `ZZV3D*` em C# que criam Surface, alinhamentos e Profiles por código e conferem as elevações da vista 3D.
Não entram na DLL do plugin: são compilados junto com os fontes dele numa cópia (a "bancada", no CAMELO em
`C:\Temp\hydro-build\teste-viario`; o `montar.sh` de lá copia esta pasta) e rodados pelo `accoreconsole`.

1. Desenho novo.
2. `ZZV3DMONTAR`, `ZZV3DCONFERIR`, `ZZV3DSUBIR`, `U`, `ZZV3DVOLTOU`, `ZZV3DTEMPO`, `ZZV3DGRAVAR` (registros gravados e
   lidos na mesma transação), `ZZV3DCOPIAR` (o que o `C3DVIARIOCOPIAR` leva, para um desenho vazio e para um com rede).
3. Relatório com OK / FALHA no arquivo da variável `ZZOUT` ou em `%TEMP%\viario-3d.txt`.

`ZZTRANSACOES` (`Transacoes.cs`) não usa o plugin: mostra o que cada jeito de ler faz com o que uma transação aberta já
gravou (ver `docs/DEVELOPMENT.md` 7.1).

Sem `[assembly: CommandClass]` aqui: um só faria o AutoCAD ignorar os outros comandos da bancada.

## Painel com tela (`tela/`)

`Painel3D.cs` abre o painel de verdade e passa por ele sem clique nem tecla: vista 3D, via sendo desenhada, Profile e
PVI mudados por comando, Undo, raio editado no 3D, ligação da interseção e troca de desenho. Compile os fontes inteiros
do plugin com esta pasta (`Teste3D.cs` e `tela/`) numa DLL à parte, com outro nome, e carregue num segundo Civil:
desenho novo, `ZZV3DMONTAR`, `ZZV3DROTEIRO`. Relatório e fotos em `%TEMP%\viario-3d-tela`; acaba na linha `=== FIM`.
