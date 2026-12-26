# Testes do Viário dentro do Civil, sem tela

Comandos `ZZV3D*`, `ZZV3S*`, `ZZV3P*`, `ZZV3U*` e `ZZV3G*` em C# que criam terreno, alinhamentos e Profiles por código e conferem as elevações da
vista 3D e o que o plugin grava no Civil (Surface da rede, greide amarrado, curb returns, bordo do pavimento).
Não entram na DLL do plugin: são compilados junto com os fontes dele numa cópia (a "bancada", no CAMELO em
`C:\Temp\hydro-build\teste-viario`; o `montar.sh` de lá copia esta pasta) e rodados pelo `accoreconsole`.

Um desenho novo, em processo próprio, para cada linha:

- **Elevações** (`Teste3D.cs`): `ZZV3DMONTAR`, `ZZV3DCONFERIR`, `ZZV3DSUBIR`, `U`, `ZZV3DVOLTOU`, `ZZV3DTEMPO`,
  `ZZV3DGRAVAR` (registros gravados e lidos na mesma transação), `ZZV3DCOPIAR` (o que o `C3DVIARIOCOPIAR` leva, para um
  desenho vazio e para um com rede).
- **Surface e perfis** (`TesteSurface.cs`): `ZZV3DMONTAR`, `ZZV3SGRAVAR`, `ZZV3STERRENO`, `ZZV3SSEGUIU`, `ZZV3SPERFIS`,
  `ZZV3SPVI`, `ZZV3SSEGUIU`, `U`, `ZZV3SVOLTOU`, `ZZV3SRAIO`, `ZZV3SOPCOES`, `ZZV3SMEXER`, `ZZV3SESCOPO`,
  `ZZV3SCORREDOR`, `ZZV3SCOLAR`, `ZZV3SSALVAR`, `ZZV3SAPAGAR`, `U`, `ZZV3SVOLTOU`.
- **Pontos no meio-fio, comando digitado** (`TestePontos.cs`): `ZZV3DMONTAR`, `ZZV3PPREPARAR` e o `C3DVIARIOPONTO` com as
  respostas de `pontos-comando.scr`, com `ZZV3PVIU` (tudo acompanhou) e `ZZV3PDEVE` (ficou o que foi digitado) depois
  de cada um.
- **Pontos no meio-fio, objetos do Civil**: `ZZV3DMONTAR`, `ZZV3PPREPARAR`, `ZZV3PCRIAR`, `ZZV3PMOVER`, `U`,
  `ZZV3SVOLTOU`, `ZZV3PTIRAR`, `U`, `ZZV3PVIU`, `ZZV3PGREIDE`, `ZZV3SSEGUIU`, `ZZV3PESQUINA`, `ZZV3PCOPIAR`,
  `ZZV3PESTACA`.
- **Superelevação, comando digitado** (`TesteSuper.cs`): `ZZV3UMONTAR` (outra rede: vias com curvas, uma chegada por fora de
  uma delas e uma avenida com canteiro), `ZZV3UPREPARAR` e o `C3DVIARIOSUPER` com as respostas de `super-comando.scr`, com
  `ZZV3UVIU` (Alignment, Profiles e Surface contra a rede) e `ZZV3UDEVE` (ficou o que foi digitado) depois de cada um.
- **Superelevação, objetos do Civil**, com `ZZV3UVIU` depois de cada passo: `ZZV3UMONTAR`, `ZZV3UPREPARAR`, `ZZV3UCRIAR`,
  `ZZV3UNORMAL`, `U`, `ZZV3URAIO`, `ZZV3UINVERTER`, `ZZV3UESTACA`, `ZZV3UCORREDOR`, `ZZV3USALVAR`, `ZZV3UTIRAR`.
- **Greide que acompanha o eixo** (`TesteGreide.cs`), com `ZZV3GVIU` depois de cada passo (`ZZV3GVIUPASSOU` depois do
  `ZZV3GENCURTAR`): `ZZV3UMONTAR`, `ZZV3GPREPARAR`, `ZZV3GEDITAR`, `ZZV3GCRESCER`, `ZZV3GCOMECO`, `ZZV3GRAIO`, `ZZV3GINVERTER`,
  `U`, `ZZV3SVOLTOU`, `ZZV3GINVERTER`, `ZZV3GCORTAR`, `ZZV3GENCURTAR`, `ZZV3GDEVOLVER`, `ZZV3GESTACA`, `ZZV3GCOMECOESTACA`,
  `ZZV3GANTIGO`, `ZZV3GTEXTO`. O `ZZV3GCOMECOESTACA` deixa a ponta da RUA S a 34 cm do eixo da RUA R, de propósito.
- **Tempo numa rede grande**: `ZZV3STEMPO`, com `ZZGRADE` = ruas de cada lado da grade (11) e `ZZPERFIS=1` para criar
  também alinhamentos e perfis.

Relatório com OK / FALHA no arquivo da variável `ZZOUT` ou em `%TEMP%\viario-3d.txt`.

`Sonda.cs` não testa o plugin: mede como a API do Civil responde (criar, trocar e recortar a Surface, PVIs com curva
vertical). Foi a base das escolhas de `ViarioCivilSurface.cs` e `ViarioCivilProfiles.cs`.
`ZZSONDAPASSOS` troca as operações de uma Surface passo a passo, do jeito de até a 2.229.2 (os contornos sobre um
retângulo em volta da rede) e do jeito de hoje (um triângulo pequeno dentro de cada contorno): tempo de cada passo, se a
Surface ficou atrasada e quantos triângulos tem depois dele, em quatro redes.

`SondaSuper.cs` faz o mesmo com a superelevação nativa do Alignment (curvas, estacas críticas e caimentos por código):
`ZZSONDASUPER`, `ZZSONDASUPERMEXER`, `ZZSONDASUPERLER`, `U`, `ZZSONDASUPERLER`, num desenho novo.
`SondaCorredor.cs` mede o que o resto do Civil faz com ela (Profile de offset com um caimento por estaca, Corridor com
pista de catálogo, gravar e reabrir): `ZZSONDABORDO`, `ZZSONDABORDOMEXER`, `U`, `ZZSONDABORDOLER`, `ZZSONDACORREDOR`,
`ZZSONDASUPERSALVAR`, noutro desenho novo.

`ZZTRANSACOES` (`Transacoes.cs`) não usa o plugin: mostra o que cada jeito de ler faz com o que uma transação aberta já
gravou (ver `docs/DEVELOPMENT.md` 7.1).

Sem `[assembly: CommandClass]` aqui: um só faria o AutoCAD ignorar os outros comandos da bancada.

## Painel com tela (`tela/`)

Precisa do Civil aberto com janela. A DLL é o plugin inteiro com estes testes dentro, com outro nome (em Debug, que não
entrega nada no Drive):

```powershell
dotnet build src\Civil3D2026Plugin\Civil3D2026Plugin.csproj -c Debug -p:Platform=x64 -p:AssemblyName=BancadaTela `
  "-p:CustomAfterMicrosoftCommonTargets=$PWD\tests\viario\civil\tela\Bancada.targets" "-p:OutputPath=C:\Temp\hydro-build\teste-viario\tela\"
```

- `Painel3D.cs`, sem clique nem tecla: vista 3D, via sendo desenhada, Profile e PVI mudados por comando, Undo, raio
  editado no 3D, ligação da interseção e troca de desenho. Desenho novo, `ZZV3DMONTAR`, `ZZV3DROTEIRO`.
- `Arraste.cs`, com o mouse e o teclado de verdade: na vista 3D, a seta da superelevação, a ponta da transição (com Esc no
  meio), o cursor na face do meio-fio, o alargamento pelo botão direito, o ponto arrastado, taxa e raio digitados, e um
  `U` para cada um; em planta, com o Object Snap e o Dynamic Input ligados, o clique que só escolhe (o ponto tem de ser o
  do cursor, não o do Object Snap), `C3DVIARIOSUPER`, `C3DVIARIOPONTO` arrastado e com a largura digitada,
  `C3DVIARIOCOTAR`, um grip e `C3DVIARIOEIXO`, com o 3D acompanhando. Depois de cada mudança, o que ficou gravado e os
  objetos do Civil, na hora de soltar e no fim de um comando. `ZZV3UMONTAR`, `ZZV3UPREPARAR`, `ZZARRASTE`.
  O relatório diz também cada trava do desenho entre uma mudança e o `U`, com os métodos .NET que a pediram quando ela
  vem de fora de um comando, mede o `U` logo depois de uma mudança no painel e depois de um comando em planta, e lê os
  pixels da tela para conferir o rótulo ao lado do cursor e os quadradinhos (no arraste o AutoCAD mostra a 50% o que é
  preenchimento; se outra janela tapa parte do rótulo, vale a parte à vista).
  No ABRIR ele lê as curvas de superelevação de todos os alinhamentos: a primeira leitura de cada um pela API faz o Civil
  travar o desenho e deixar um passo no Undo (`docs/DEVELOPMENT.md` 7.5), e a conferência do roteiro, que lê essas curvas
  depois de cada mudança, não pode ser quem cria o passo a mais que o `U` vai contar.
  Ele acusa o Panorama (Event Viewer) do Civil: tem de estar fechado no começo e não pode abrir até o fim. O Civil o
  abre por cima do desenho quando registra um aviso, e foi assim que se achou que a Surface da rede fazia o Civil
  registrar `No triangles are enclosed by boundary` a cada mudança (2.229.2). Não há API para ler os eventos: só a foto.
- `Painel3D.cs` mede também o Civil parado com o relógio do próprio roteiro parado (o relógio acorda o Idle do AutoCAD
  200 vezes por segundo e suja a medida) e quanto custa uma volta do Idle do Viário.
- `Eventos.cs`, só para diagnóstico: `ZZSONDAEVENTOS`, num desenho novo, faz a troca passo a passo de `ZZSONDAPASSOS`
  numa rede com os três tipos de contorno, escreve uma linha no Event Viewer antes de cada passo e fotografa o Panorama.
  As linhas que o Civil puser entre duas marcas dizem em qual passo ele reclama. Roda o jeito de hoje; `ZZJEITO=antigo`
  roda o de até a 2.229.2, que serve de prova de que as marcas funcionam.

Relatório e fotos em `%TEMP%\viario-3d-tela`; acaba na linha `=== FIM`. `ZZPARTES` escolhe as partes do `ZZARRASTE`
(`SETA;U`); com `ZZSAIR=1` o Civil fecha sozinho no fim, sem salvar. As partes: `SETA`, `TRANSICAO`, `ALARGAMENTO`,
`TAXA DIGITADA`, `RAIO DIGITADO`, `PREVIA DE COMANDO`, `U`, `PLANTA: OSNAP`, `PLANTA: SUPER`, `PLANTA: PONTO`,
`PLANTA: PONTO DIGITADO`, `PLANTA: COTA`, `PLANTA: GRIP`, `PLANTA: EIXO` e `NO FIM`.

O roteiro maximiza o Civil no monitor principal, põe o painel à direita e trabalha na área de desenho que sobra livre.
Liga `OSMODE` 7407 e `DYNMODE` 3 (como o Heyvid usa) e devolve os de antes no fim. As partes da vista 3D também rodam sem
o Civil, no Wine (`ensaio.sh` da bancada da nuvem): ensaie lá antes de mandar o roteiro para um Civil com janela.

O `ZZARRASTE` mexe no cursor: só com o computador parado e num Civil aberto para isso. Ele só clica e digita nas janelas
deste Civil, e para na hora se alguém mexer no mouse. Antes de cada tecla confere de novo que a janela da frente é deste
Civil e que o Windows o deixa mexer no cursor (com o mouse em outro computador, pelo Mouse Without Borders, não deixa): se
não, para sem digitar. As opções do painel voltam ao que eram.
