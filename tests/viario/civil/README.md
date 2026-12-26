# Testes do Viário dentro do Civil, sem tela

Comandos `ZZV3D*` em C# que criam Surface, alinhamentos e Profiles por código e conferem as elevações da vista 3D.
Não entram na DLL do plugin: são compilados junto com os fontes dele numa cópia (a "bancada", no CAMELO em
`C:\Temp\hydro-build\teste-viario`; o `montar.sh` de lá copia esta pasta) e rodados pelo `accoreconsole`.

1. Desenho novo.
2. `ZZV3DMONTAR`, `ZZV3DCONFERIR`, `ZZV3DSUBIR`, `U`, `ZZV3DVOLTOU`, `ZZV3DTEMPO`.
3. Relatório com OK / FALHA no arquivo da variável `ZZOUT` ou em `%TEMP%\viario-3d.txt`.

Sem `[assembly: CommandClass]` aqui: um só faria o AutoCAD ignorar os outros comandos da bancada.
