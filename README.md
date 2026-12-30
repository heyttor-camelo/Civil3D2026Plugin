# Civil3D2026Plugin

```
- Feature
- Rebaixos como elementos separados (ligado por padrao): cada rebaixo do MFREBAIXO (estaca inicial a final, com as rampas) vira elemento proprio no .ifc para cada peca da subassembly de meio-fio/sarjeta (guia, sarjeta, base), com nome `<peca> - Rebaixo R01`, a mesma classe, estilo e property sets da peca, e o property set `C3D_REBAIXO` (codigo, lado, baseline, estacas, comprimento, altura final, rampas). O resto da peca fica como estava. Corte invalido (solido que o AutoCAD nao corta bem) mantem a peca inteira e aparece no resumo. O resumo mostra `Rebaixos separados: N`.
  Secao tipica com a mesma peca de meio-fio dos dois lados: o rebaixo so corta a peca do lado dele (2.149.0); o painel de rebaixos tambem le so o meio-fio do lado do rebaixo. Meio-fio curvo de canto (uma peca so): cada rebaixo sai com o seu trecho (2.150.0).
- A correcao de pecas compara tambem o volume (meio-fio estreito: faixa faltando muda pouco a area em planta), recria do solido a peca que a exportacao omitiu (`Problem generating fallback geometry`; property set `C3D_PECA`) e, quando o corte do solido falha, corta a malha. Classes IFC: tipo **Code da peca** (`CodeName`) da classe pelo code quando a peca nao tem estilo de shape (padrao: SARJETA -> IfcKerb; os rebaixos herdam a classe). Cascas de link com estilo excluido nas Classes IFC (e as sem estilo, quando Uncoded esta excluido) saem do .ifc. Alinhamento usado por mais de um corredor (ex.: KM_01 e KM_02 por referencia) entra se qualquer um deles estiver marcado. lines (2.128.0): **`FLORIGEM`** - numa feature line fechada, a estaca 0 passa para o ponto clicado (vertice mais proximo, ou opcao Livre para criar um vertice ali). Geometria, elevacoes, sentido e o objeto (handle) nao mudam; no corredor, regioes, transicoes/rebaixos do MFREBAIXO, secoes extras e overrides vao para a estaca nova e ficam no mesmo lugar fisico. Confere se a feature line e fechada de verdade: se as pontas estao coladas (ate a tolerancia, padrao 1 cm) avisa que "parece fechada mas esta aberta" e oferece fechar. Origem no meio de uma regiao ou transicao parcial: recusa (escolha a divisa entre regioes). **`FLFECHADAS`** lista as feature lines que parecem fechadas mas estao abertas e oferece fechar todas (mesmo objeto; U desfaz).
- Feature lines (2.127.0): **`FLCOPIARGEOMETRIA`** - a feature line existente passa a ter a geometria em planta de uma polilinha (LWPOLYLINE, 2D ou 3D), com arcos de verdade em aberta e fechada, **sem perder a identidade** (mesmo handle: baselines de corredor, alvos e site continuam ligados). Elevacao: vertice a vertice se o numero de vertices for igual, senao a da feature line antiga no ponto mais proximo; pontos de elevacao recolocados no ponto mais proximo e enxugados (tolerancia pedida, padrao 1 mm, 0 = todos). Mantem o sentido da feature line; a ultima regiao do corredor vai ate o novo fim e as outras voltam as estacas de antes. Resumo e confirmacao; pergunta se reconstroi os corredores e se apaga a polilinha; U desfaz.
- MFTRAVESSIA (MFREBAIXO v1.39.0): rebaixos desalinhados perguntam a **forma** da travessia: **Perpendicular** (plato retangular cobrindo os dois rebaixos, faixa reta), Obliqua, Mista (so a faixa inclinada) ou Alinhar (rebaixos no mesmo eixo). Opcao `Forma` (antes `esConsa`); no painel, lista Forma.
- MFREBAIXO v1.36.0: `MFREBAIXOSEMALVO` (botao "Ignorar alvo do topo do meio-fio" do painel): nas regioes do corredor da inicial ate a final, o meio-fio deixa de seguir o alvo de elevacao do topo e fica com a altura da subassembly. Restaurar devolve o alvo.
- MFREBAIXO v1.35.0: **numero fixo do rebaixo** (R07 dado na insercao e gravado no comentario do Transition Set; nao muda quando outros entram ou saem; os antigos ficam com o numero que ja tinham) e `MFREBAIXORENUMERAR` (botao "Renumerar rebaixos": por ordem de insercao ou por posicao, a partir de um numero; as travessias trocam o rotulo junto). Correcoes: secao tipica com a peca de meio-fio com o MESMO nome dos dois lados (o meio-fio "seguia" e a hachura caia no outro lado) e rebaixo que passa para outra baseline com folga de alguns cm na emenda (erro "Station is out of range of the transition set").
- MFREBAIXO v1.34.0: **Rebuild do corredor automatico ou manual**. No manual o rebaixo grava so as transicoes e as secoes e fica pendente; `MFREBAIXORECONSTRUIR` (ou o botao Reconstruir pendentes do painel) faz um Rebuild por corredor e finaliza todos. Troca pela opcao Rebuild do MFREBAIXO, pelo botao do painel ou por `MFREBAIXOMODOREBUILD`.
- MFREBAIXO v1.33.1: solido da uniao de lombofaixas pelos triangulos reais da superficie de topo (sem leque nem lascas, costura com as rampas conferida); travessia simples de meio-fio a meio-fio.
- MFREBAIXO v1.32.0: lombofaixa (simples e uniao) **paralela a superficie de topo**: altura do rebaixo no miolo e faixa de transicao de 1 m (Configuracao) ate o meio-fio rebaixado e as rampas.
- MFREBAIXO v1.31.0: **Redesenhar** (MFTRAVESSIAREFAZER) acerta os rebaixos que nao cobrem a plataforma da lombofaixa (com confirmacao; U desfaz); uniao com grelha so no meio-fio rebaixado (opcao na Configuracao para os cantos); coluna **Desnivel MF** e aviso no painel.
- MFREBAIXO v1.30.0: **uniao das lombofaixas nivelada**: plato = superficie de topo + altura de cada travessia (sem altura media), rampas dos bracos saindo da borda do plato, borda encostando no topo do meio-fio rebaixado (tolerancia 1 cm, ajuste ate 4 cm na Configuracao); grelha/tampa so na plataforma (sem a ponta sobre a rampa).
- MFREBAIXO v1.29.0: **uma declividade para cada rampa** (entrada e saida) e caixinha **A prumo** em cada lado (sem rampa, o meio-fio desce na vertical: degrau de 1 cm de transicao; nao acessivel, sem aviso de 8,33%). Painel: dois campos e duas caixinhas em Propriedades > Tamanho e rampas; na lista, colunas **Rampa entrada** e **Rampa saida** (% ou `prumo`; varias linhas com Ctrl/Shift). `MFREBAIXO` > Declividade pergunta as duas (`Prumo` ou `8.33/6` ainda valem). A escolha fica no rebaixo e passa por Reaplicar, Acertar altura final, Reposicionar, travessia e cadeia de regions. Rampa de rebaixo novo nao entra mais noutro rebaixo do mesmo lado (2.120.1).
- MFREBAIXO v1.28.0: **altura final exata**. A altura pedida (inclusive 0 e meio-fio levantado) sai igual em todas as secoes do trecho rebaixado, mesmo com alvos de topo e de flowline (antes o REB era um so, calculado na ponta: pedia 0 e ficava 1,9 / 7,7 cm). Com o **MFSARJETA 1.27** a altura vai direta na peca (REB_K + ALT_FINAL); com peca antiga o REB e acertado secao por secao (um Rebuild a mais, so quando precisa). Painel: altura pedida / obtida nas Propriedades, aviso quando diferem mais de 2 mm e botao **Acertar altura final** (tambem MFREBAIXOACERTAR) para os rebaixos ja feitos.
- C3DIFC v1.8.0: camadas do pavimento por faixas (C3DPAVIMENTO): solidos criados so para a exportacao, com Property Set, e apagados em seguida.
- C3DIFC v1.5.1: desenho sem zona (Units and Zone) nao sai mais "invisivel": o C3DIFC acrescenta o georreferenciamento que a Autodesk nao grava; a janela avisa "desenho sem zona".
- C3DIFC v1.5.0: **ponto base** no IFC (marcador vermelho PONTO BASE no IFC Project Base Point do desenho) e SRC pelo EPSG (padrao 31983); opcao de gerar o DWG do ponto base.
- C3DIFC v1.4.1: meio-fio corrigido pelo volume, pecas omitidas recriadas do solido, sarjeta como IfcKerb pelo code, cascas de link retiradas, alinhamentos compartilhados entre corredores marcados.
- C3DIFC v1.4.0: rebaixos do MFREBAIXO como elementos separados no IFC (property set C3D_REBAIXO).
- C3DIFC v1.3.0: corrige pecas do corredor que a exportacao da Autodesk grava incompletas (curvas fechadas de meio-fio, bico de ilha), com a malha do solido do corredor.
- C3DIFC v1.2.0: um caminho so (lembrado), Selecionar no desenho marca as caixas (alinhamentos tambem), Classes IFC em tabela com listas, sem arquivo de texto, so o .ifc na pasta, textos da janela revistos.
- C3DIFC v1.1.0: **janela** com caixas de marcar (corredores, eixos, pecas da lombofaixa, travessias, superficies, redes, selecionados a mao) e **Selecionar no desenho**; -C3DIFC na linha de comando; corredor de referencia (data shortcut) fora por padrao; eixos principais/todos/nenhum; grelha simplificada no IFC (opcao). **C3DCODESETIFC**: da estilo SARJETA a sarjeta no Code Set (IFC sem pecas genericas).
- C3DIFC v1.0.0: exportar IFC 4.3 com criterios (classes por layer/estilo, sem as cascas do corredor, eixos, nome do projeto, resumo). Lombofaixa com os dados do plugin em todas as pecas e viga 3 cm abaixo do topo.
- MFREBAIXO v1.25.0: etiquetas arrastaveis (guardadas no desenho; Textos > Repor etiquetas), etiqueta das travessias (T01...), **Selecionar no desenho** no painel e `MFTRAVESSIASELECIONAR` (filtro de pecas; depois `IFCInfraExportSelected` exporta IFC 4.3).
- MFREBAIXO v1.24.1: o pedaco do rebaixo na baseline vizinha tambem tem hachura em planta (Redesenhar/Remover/MFREBAIXOAPAGAR incluem).
- MFREBAIXO v1.24.0: o rebaixo inteiro (rampas **e trecho rebaixado**) pode atravessar a divisa: continua nas regions coladas e, onde a baseline acaba, na **baseline vizinha** cujo meio-fio encosta na ponta e segue no mesmo sentido (sarjeta da esquina; o retorno que vira de lado nao entra), com a altura continua na divisa e gravado como um rebaixo so. O 2o clique do MFREBAIXO pode cair noutra region da mesma baseline. Sem continuacao, a rampa e cortada com aviso. Novos: `MFREBAIXOAPAGAR` e `MFTRAVESSIAAPAGAR` (apagar clicando no desenho), `MFTRAVESSIAPLANTA` (ocultar/mostrar as lombofaixas em planta; o 3D fica); Ctrl/Shift + clique no monitor do painel soma a selecao.
- Painel de rebaixos (MFREBAIXO v1.23.0): **edicao direto na lista** (duplo clique na celula ou F2; Enter aplica, Esc cancela; varias linhas selecionadas = muda todas, com confirmacao): rebaixos (nome, comprimento, altura final, rampa) e travessias (tipo, altura, plataforma, rampas, sarjeta). **Declividade das rampas do meio-fio editavel** por rebaixo (uma para as duas ou entrada/saida, ex. 8.33/6; acima de 8,33 % so avisa), tambem no MFREBAIXO (opcao `Declividade`, fica gravada). Propriedades sem estacas, selecionaveis (Ctrl+C) e botao **Copiar tudo**. Rampa que passa da ponta da region **continua na region vizinha** colada (sem vizinha: rampa cortada na divisa com aviso, sem erro).
- Paineis (Rebaixo, Hydro, Viario, Secao): sem a faixa escura entre a vista e a lista ao arrastar o divisor; no 3D a ajuda do mouse fica numa faixa propria e nao cobre o cartao; legenda de cores com fundo.
- MFTRAVESSIA (MFREBAIXO v1.21.0): travessia **esconsa** entre rebaixos desalinhados (opcao `esConsa`; padrao acima de 0,30 m de desalinhamento), **grelha em X** como na planta, 1 cm alem do pe do meio-fio. Painel: duplo clique na roda enquadra tudo.
- MFTRAVESSIA (MFREBAIXO v1.19.0): na semi-elevada o valor pedido e a **altura livre final do meio-fio** (do fundo da sarjeta ao topo, padrao 0,12 m) e a lombofaixa chega no topo do meio-fio em cada lado; grelha metalica **vazada** (barras de 2 cm, vaos de 3 cm); funciona atravessando a divisa entre regions do corredor.
- MFTRAVESSIA (MFREBAIXO v1.18.0): a sarjeta da plataforma leva **grelha metalica** (padrao, 3 cm; ou tampa de concreto, ou nada: opcao `cObertura`) e as duas pontas da lombofaixa levam **vigas baldrame** de borda a borda da pista (padrao 15 x 30 cm, 15 cm enterrados, **no comeco da plataforma**, a parte de cima ate onde a lombofaixa deixa; opcao `Vigas`: Plataforma/Pe/Medida). Editar/redesenhar mantem os mesmos objetos (handles). O comando nao recusa medidas: avisa e segue.
- Painel de rebaixos (MFREBAIXO v1.16): categoria **Travessias** com a lista das travessias do desenho (rebaixos, tipo, altura, plataforma, rampas, tampa, volume, uniao). Selecionar mostra a travessia em amarelo no desenho e leva a planta/3D do painel ate ela; aba Propriedades para **editar** as medidas e **Aplicar e redesenhar**; botoes Nova travessia, Redesenhar a selecionada / todas, Unir, **Separar a uniao**, **Apagar** (com confirmacao; U desfaz) e Zoom. As travessias aparecem na planta geral, na planta do rebaixo e no **3D** do painel (plato, tampas, faixa e triangulos).

# Civil3D2026Plugin

Projeto unificado para Civil 3D 2026.2 (**.NET 8 / x64**) e Civil 3D 2027 (**.NET 10 / x64**), mesmo codigo-fonte.

## Baixar pronto (sem compilar)

A DLL compilada de cada versao fica em **Releases** no GitHub:
https://github.com/heyttor-camelo/Civil3D2026Plugin/releases

Baixe o `.zip` da versao mais recente, descompacte, copie `Civil3D2026Plugin.dll` para uma pasta fixa
(ex.: `C:\Civil3D2026Plugin\`) e rode `NETLOAD` no Civil 3D 2026. A DLL e compilada para .NET 8 e
carrega tambem nas instalacoes do 2026 que rodam em .NET 10. Se o Windows bloquear o arquivo,
use Propriedades > Desbloquear antes do `NETLOAD`.

## Abrir e compilar

Abra `Civil3D2026Plugin.sln` no Visual Studio e use **Recompilar Solucao**.

A DLL resultante fica sempre em um caminho curto e fixo:

```text
NETLOAD\Civil3D2026Plugin.dll        (Civil 3D 2026 - configuracoes Debug/Release)
NETLOAD\2027\Civil3D2026Plugin.dll   (Civil 3D 2027 - configuracoes Debug2027/Release2027)
```

### Civil 3D 2027

O 2027 nao carrega a DLL do 2026 (mudou para .NET 10 e nao ha compatibilidade binaria). O
alvo e escolhido pela propriedade `Acad` do `.csproj`: configuracao `Debug2027`/`Release2027`
no Visual Studio, `tools\Build.ps1 -Acad 2027`, ou `dotnet build -p:Acad=2027`. O alvo 2027
procura as DLLs em `C:\Program Files\Autodesk\AutoCAD 2027\` e exige **Visual Studio 2026**
(o VS 2022 nao compila .NET 10). No codigo, `#if ACAD2027` / `#if ACAD2026` separam o que
mudar de API entre versoes.

No Civil 3D, execute `NETLOAD` nessa DLL. Ao carregar, o plugin mostra:

- versao geral;
- caminho exato da DLL carregada;
- arvore atual dos modulos e comandos;
- versoes dos modulos versionados;
- aba **C3D Tools** na Ribbon.

Use `C3DHELP` a qualquer momento para repetir a arvore, com descricoes.

## CORRSPLIT v1.8.0 (teste)

Execute CORRSPLIT e selecione o corredor de origem. Na janela em arvore, marque as regioes por baseline ou use Selecionar regiao no desenho: o contorno da regiao sob o cursor aparece em azul, cada clique marca/desmarca a regiao (mensagem na linha de comando) e Enter volta para a janela;
informe o novo nome e escolha entre Copiar e Transferir. O comando cria so as
baselines necessarias e tenta reproduzir assemblies, frequencias, estacas adicionais,
targets, transitions compativeis e overrides de parametro por estaca. No modo Transferir, remove as regioes da origem
somente apos criar e validar o corredor novo.

A versao atual nao replica Corridor Surfaces, boundaries, offset baselines e
geometria editada no Section Editor (avisa e pede confirmacao). Consulte Modules/CorridorTools/CorridorSplit/README.md para limitacoes
e roteiro de testes. Teste primeiro em uma copia do DWG e use Copiar.

## Ribbon

A Ribbon e criada automaticamente apos o `NETLOAD`.

Comandos de manutencao:

```text
C3DRIBBON       -> cria/ativa a aba C3D Tools
C3DRIBBONRESET  -> remove e recria a aba a partir do catalogo central
```

Os botoes, grupos e tooltips sao gerados de `Infrastructure/CommandCatalog.cs`.
O primeiro comando de cada modulo e exibido como botao grande e os demais como botoes padrao.

Os icones sao vetoriais, gerados em memoria (sem arquivos externos): o desenho fica em `UI/Common/IconArt.cs`, o mesmo para os paineis e a Ribbon, gerado de `tools/icones` (fonte em Python com previa em PNG; ver `tools/icones/LEIAME.md`). Na Ribbon, o pictograma vai direto no fundo (cores pelo tema do AutoCAD, detalhes na cor do modulo); variantes (ajuda, configurar, atualizar...) ganham um selo ambar quadrado.

## Estrutura

```text
C3DPlugin/
├─ Civil3D2026Plugin.sln
├─ NETLOAD/                     <- DLL pronta para NETLOAD apos compilar
├─ src/
│  └─ Civil3D2026Plugin/
│     ├─ Infrastructure/        <- nomes, versoes, registro, catalogo e inicializacao
│     ├─ Modules/
│     │  ├─ CorridorTools/
│     │  ├─ Drenagem/
│     │  ├─ FeatureLines/
│     │  ├─ Geometry/
│     │  ├─ QTO/
│     │  └─ Surfaces/
│     ├─ Diagnostics/
│     └─ UI/
│        └─ Ribbon/             <- Ribbon e base para futuras interfaces
├─ docs/
└─ tools/
```

## Pontos centrais do projeto

- **`Infrastructure/CommandNames.cs`**: unica fonte dos nomes publicos dos comandos.
- **`Infrastructure/PluginVersions.cs`**: versoes exibidas dos modulos.
- **`Infrastructure/CommandCatalog.cs`**: fonte unica de titulo, descricao, agrupamento e visibilidade na Ribbon.
- **`Infrastructure/CommandRegistration.cs`**: classes que expoem comandos ao AutoCAD.
- **`Infrastructure/PluginApplication.cs`**: unico `IExtensionApplication`; controla banner e inicializacao da UI.
- **`Infrastructure/GlobalUsings.cs`**: aliases padronizados (`AcadDb`, `CivilDb`) para evitar colisao de namespaces.
- **`UI/Ribbon/RibbonUiManager.cs`**: gera a aba C3D Tools a partir do catalogo.
- **`UI/Ribbon/RibbonIconFactory.cs`**: monta os icones da Ribbon (pictograma de `IconArt` nas cores do tema + selo).
- **`UI/Ribbon/RibbonCommandHandler.cs`**: envia o clique dos botoes para os comandos normais do Civil 3D.

Consulte `docs/DEVELOPMENT.md` antes de adicionar um novo modulo.


## DLL avulsa do rebaixo de meio-fio (C3DPassagemRampa) - desativada

> **Desde 18/12/2026 o build da solucao nao gera nem copia mais esta DLL** (so a `Civil3D2026Plugin.dll`, que ja
> tem todos esses comandos). O projeto continua no repositorio; para gerar de novo, compile
> `src\C3DPassagemRampa\C3DPassagemRampa.csproj` a parte. As copias antigas no Drive nao foram apagadas.

Para quem precisa so do fluxo do rebaixo de meio-fio, sem o resto do plugin (Ribbon, Viario, Hydro,
Layouts...). Projeto `src/C3DPassagemRampa` (fora da solucao desde 18/12/2026); saida `NETLOAD\C3DPassagemRampa.dll`
e copia no Drive (`G:\Meu Drive\Civil3D2026Plugin\atual\C3DPassagemRampa-<versao>.dll` e na pasta `dll` da FDX).
Carregue esta DLL OU o plugin completo, nunca as duas (os comandos sao os mesmos).

- Nao tem codigo proprio dos modulos: compila os mesmos arquivos de `Modules/CorridorTools/MFRebaixo`,
  `Modules/Ifc` e tres arquivos de `Modules/FeatureLines`. Corrigiu la, a DLL avulsa sai corrigida no proximo build.
- Comandos (v1.28.0):
  - Rebaixo: `MFREBAIXO`, `MFREBAIXOPAINEL`, `MFREBAIXOHACHURA`, `MFREBAIXOACERTAR`, `MFREBAIXOMODOREBUILD`,
    `MFREBAIXORECONSTRUIR`, `MFREBAIXORENUMERAR`, `MFREBAIXOSEMALVO`, `MFREBAIXOAPAGAR`, `MFREBAIXOLIMPAR`, `MFREBAIXOSELECIONARPAINEL`, `MFREBAIXOCFG`, `MFREBAIXOHELP`.
  - Travessia (lombofaixa): `MFTRAVESSIA`, `MFTRAVESSIACRUZAMENTO`, `MFTRAVESSIAUNIR`, `MFTRAVESSIAREFAZER`, `MFTRAVESSIAAPAGAR`,
    `MFTRAVESSIAPLANTA`, `MFTRAVESSIASELECIONAR`.
  - IFC: `C3DIFC`, `-C3DIFC`, `C3DIFCRELATORIO`, `C3DCODESETIFC`.
  - Feature lines do meio-fio/ilha usadas como baseline: `FLCOPIARGEOMETRIA`, `FLORIGEM`, `FLFECHADAS`.
  - `C3DPASSAGEMRAMPA` lista os comandos.
- A passagem semi-elevada antiga (`PASSAGEM*`, 4 Feature Lines) saiu desta DLL na v1.28.0 (o `MFTRAVESSIA` a substitui);
  continua no plugin completo. O nome do arquivo ficou o mesmo para nao atrapalhar quem ja usa.
- `MFTRAVESSIACRUZAMENTO` (MFREBAIXO v1.38, plugin 2.146.0): **cruzamento inteiro pelas bordas clicadas** (padrao).
  Para cada entrada/saida do cruzamento, clique 2 pontos, um em cada meio-fio da via, onde comeca a rampa dos carros
  (o clique encaixa no meio-fio do corredor; linha elastica do 1o ao 2o ponto). Repita para cada braco (3, 4 ou mais) e
  Enter para terminar; Desfazer tira o ultimo braco. A reta clicada e a borda do plato; o plato e a regiao inteira entre
  as bordas, limitada pelo meio-fio (pelas curvas das esquinas), com topo = superficie de topo + altura. Para fora de
  cada borda, a rampa (medida Rampa) de meio-fio a meio-fio, com viga e triangulos ao longo da borda. Faixa de
  pedestres: um retangulo reto por braco, no trecho rebaixado dos rebaixos daquele braco, listras no sentido dos carros
  pela direcao do eixo da via do braco (alinhamento da pista; 2.152.0), mesmo com a borda clicada torta ou no inicio
  da curva da esquina (braco sem rebaixo: sem faixa, com aviso). Grelha so nos trechos de meio-fio rebaixado que encostam no plato. Na
  confirmacao, opcao Triangulos liga/desliga os triangulos de um braco (ex. saida de via de mao unica). A medida
  Plataforma nao vale neste modo. Refazer/Separar/painel/IFC seguem funcionando (os pontos clicados ficam gravados).
  Rua com a mesma peca de meio-fio dos dois lados da baseline (ex. MFSARJETA esquerda e direita): cada lado le so o seu meio-fio (2.148.0).
  Se o trecho rebaixado passa para fora da borda clicada, a faixa comeca na borda e o aviso fica so no log (C3DLOG).
  Modo **Automatico** (o de antes, 2.145.1): no primeiro pedido digite A e clique no meio da
  intersecao: o comando acha os rebaixos de cada braco (cruz de 4 bracos ou T de 3; um rebaixo de esquina pode servir
  dois bracos), marca na tela e lista os pares para conferir (Adicionar/Remover rebaixo, Raio da busca, padrao 25 m).
  Usa as medidas da ultima travessia (Enter segue) e faz **direto a uniao** (mesmo resultado do `MFTRAVESSIAUNIR`):
  plato unico limitado pelo meio-fio, rampa so do lado de fora de cada braco, faixas, triangulos, grelha so onde o
  meio-fio e rebaixado. Cada braco so precisa de meio-fio do lado de fora (o lado de dentro fica sob o plato). Se ja
  houver travessias nos bracos, oferece **Substituir**. U desfaz tudo; `MFTRAVESSIAUNIR` > Separar volta a travessias
  inteiras. Tambem pela opcao **Cruzamento** do `MFTRAVESSIA` e pelo botao "Travessia: cruzamento inteiro" do painel.
- `MFTRAVESSIAUNIR` (MFREBAIXO v1.15): depois de lancar as travessias de um cruzamento, **une todas num plato so**,
  limitado pelo meio-fio (borda da pista lida do corredor; a sarjeta dos cantos fica livre, com tampa de concreto).
  Em cada travessia fica so a rampa de fora, com a faixa, as tampas e os triangulos. Opcao **Separar** desfaz.
- v1.15: o `MFTRAVESSIA` pede primeiro a **superficie de topo** (lista as superficies do desenho; a escolha fica
  como padrao) e gera tambem os **solidos da sinalizacao** (faixa e triangulos, 3 mm por cima do plato).
- `MFTRAVESSIA` (MFREBAIXO v1.14): **travessia elevada ou semi-elevada (lombofaixa) entre dois rebaixos** frente a
  frente. Clique nos dois rebaixos no desenho (comando ou botao "Travessia entre rebaixos" do painel). Padroes do detalhe de lombofaixa: plataforma 5,00 m, rampas de
  1,50 m, semi-elevada a 12 cm acima da borda da pista (elevada = nivel da calcada). Gera o **plato em solido 3D**
  (layer `MF-TRAVESSIA-3D`, Property Set `C3D_TRAVESSIA`) sobre a **superficie de topo do corredor** (sem ela,
  reta entre as bordas), a **tampa de concreto sobre a sarjeta** (sarjeta livre, agua por baixo; `MF-TRAVESSIA-TAMPA`)
  e a planta: plato e rampas em cinza (`MF-TRAVESSIA`), faixa zebrada e triangulos brancos nas rampas
  (`MF-TRAVESSIA-SINALIZACAO`). Na semi-elevada, os dois rebaixos vao para o eixo da travessia e a altura final
  deles passa a deixar o topo do meio-fio no nivel do plato (pede confirmacao; U desfaz).
  `MFTRAVESSIAREFAZER` redesenha as travessias depois de mexer no corredor.
- `MFREBAIXO` (v1.9): alem das Corridor Transitions e das secoes, desenha a **hachura do rebaixo em planta**
  (layer `MF-REBAIXO`, vermelho solido com 20% de transparencia, cobrindo sarjeta + meio-fio de S0 a S3),
  sem depender do Code Set Style. Layer, cor, padroes e transparencia ficam na Configuracao do painel.
- `MFREBAIXOACERTAR` (v1.28): refaz os rebaixos cuja altura obtida no trecho rebaixado difere da pedida (mais de 2 mm), ou todos (opcao Todos). Mostra a lista (hoje x pedida), pede Acertar; U desfaz. Com o MFSARJETA 1.27 no corredor converte para a altura final direta. Para trocar a peca: Prospector > Subassemblies > MFSARJETA_ESQ/DIR > Properties > Parameters > Change Subassembly... > `MFSARJETA_v1.27.pkt` (em `G:\Meu Drive\Civil3D2026Plugin\atual`); os alvos, os parametros e as Corridor Transitions ficam (conferido numa copia). Meio-fio Kassel nao rebaixa (o aviso mostra).
- `MFREBAIXOMODOREBUILD` (v1.34): troca o Rebuild do corredor entre Automatico (padrao: cada rebaixo faz o Rebuild, acerta a altura e desenha a hachura) e Manual (o rebaixo fica pendente, sem Rebuild; a altura normal das pontas vem da ultima reconstrucao). No manual, se o corredor estiver com o Rebuild automatico do Civil ligado, oferece desligar. Tambem pela opcao Rebuild do MFREBAIXO e pelo botao do painel (o modo e os pendentes aparecem no titulo do painel).
- `MFREBAIXORENUMERAR` (v1.35): cada rebaixo tem numero fixo (R01, R02... na ordem de insercao, gravado no comentario do set principal: "REBAIXO MF #07 | nome"). O comando renumera por **Insercao** (fecha os buracos, mantendo a ordem) ou **Posicao** (corredor, baseline, estaca: a ordem antiga), a partir de um numero inicial; lista antes/depois, pede confirmacao; as travessias/unioes ligadas trocam o rotulo; U desfaz. Botao "Renumerar rebaixos" no painel.
- `MFREBAIXOSEMALVO` (v1.36): o meio-fio ignora o alvo de elevacao do topo (`Topo do meio-fio`, `TOPO_ELEV` do MFSARJETA) e fica com a altura da subassembly (`AMF_LIVRE`). Selecione o corredor, clique dentro da regiao inicial e da final (mesma baseline; Enter = so a inicial), confirme o lado (padrao: o do clique; Ambos vale para os dois). Lista as pecas e o objeto-alvo de cada uma e pede confirmacao. So o alvo do topo sai do Target Mapping; flowline e calcada continuam. O mapeamento antigo fica guardado no desenho (`C3D_MFREBAIXO_ALVOTOPO`): a opcao **Restaurar** (no primeiro pedido) devolve os alvos nas regioes escolhidas. Faz o Rebuild do corredor (no modo de Rebuild manual, nao). U desfaz.
- `MFREBAIXORECONSTRUIR` (v1.34): finaliza os pendentes do modo manual: um Rebuild por corredor, acerto da altura final dos que sairem diferentes, hachuras e aviso das travessias ligadas. Lista e pede confirmacao; U desfaz. MFTRAVESSIA e Refazer oferecem reconstruir antes; salvar/fechar com pendentes avisa na linha de comando. Teste no KM_01: 5 rebaixos em 59 s no automatico, 37 s no manual (25 s lancando + 11 s reconstruindo).
- `MFREBAIXOLIMPAR` (v1.10): apaga de vez os Transition Sets de rebaixos removidos (desligados) e os presos a
  uma peca que nao existe mais na assembly. Desde a v1.10 o Remover do painel ja apaga o set de vez; so fica
  desligado quando e o unico set da baseline (o Civil nao deixa a lista vazia).
- v1.10: avisos (NBR 9050) desligados por padrao (Configuracao > Mostrar avisos); layer da hachura trancada;
  destaque no desenho com espessura fixa na tela; altura final lida no proprio trecho rebaixado.
- v1.11: o painel ganhou tres vistas do rebaixo selecionado, ao lado de Planta geral e Planta do rebaixo:
  **Perfil** (topo do meio-fio e linha d'agua da sarjeta ao longo do trecho, rampas e trecho rebaixado em cores,
  altura do meio-fio em cm), **Secao** (secao transversal numa estaca, com a secao normal tracejada por baixo;
  links anterior/proxima) e **3D** (arraste para girar, botao do meio para mover, roda para aproximar, exagero
  de altura 1x/3x/10x; clique numa face mostra peca, codes, estaca, offsets, elevacoes, largura e inclinacao).
- `MFREBAIXOPAINEL` (v1.13): botao **Tema escuro / Tema claro** no topo; 3D com as pecas **solidas** (shapes do
  corredor), mover com o botao do meio como no AutoCAD, zoom no cursor, vistas prontas (topo, frente, inclinada);
  clique num rebaixo no 3D **seleciona o rebaixo** e mostra so o nome e o centro (X, Y, elevacao); vista Secao com
  zoom, arrasto, grade de elevacao/afastamento, cota da altura do meio-fio e chamadas que podem ser arrastadas;
  Perfil com a parte enterrada do meio-fio e a linha d'agua em azul.
- `MFREBAIXOPAINEL` (v1.12): o 3D colore todos os rebaixos do trecho e tem a opcao **tudo** (todos os corredores);
  clicar num rebaixo no 3D mostra a **ficha do rebaixo** (tipo de meio-fio, rampas, inclinacao, alturas e
  coordenadas dos marcos); a aba Secoes leva a vista Secao para a linha clicada; a vista Secao mostra as
  elevacoes do topo do meio-fio, linha d'agua e borda da pista. Altura final maior que a das pontas so avisa.
- `MFREBAIXOHACHURA` (v1.9.1): refaz a hachura em planta de todos os rebaixos pela linha de comando e lista
  quantas secoes do meio-fio foram lidas em cada um.
- `MFREBAIXOPAINEL` (v1.9.1): a planta geral mostra **todos os corredores inteiros** (pista, sarjeta, meio-fio,
  calcada, como na planta do rebaixo), com os rebaixos em cima do proprio meio-fio (nao da baseline), as
  rampas em laranja e o trecho rebaixado em vermelho; clicar num rebaixo (lista ou planta) **destaca-o no
  desenho** (contorno amarelo temporario); um rebaixo novo e selecionado sozinho. Aba Propriedades: inicio,
  comprimento, fim, rebaixo (quanto desce) ou altura livre final, e **Reposicionar no desenho** (clique o novo
  inicio). Botoes **Ligar/desligar a representacao em planta** e **Redesenhar hachuras**.
- Altura final livre (v1.17.0): qualquer valor a partir de 0. Acima da altura normal o meio-fio **sobe** no
  trecho (precisa do `MFSARJETA_v1.25.pkt`; com peca mais antiga so rebaixa).
- Use com o `MFSARJETA_v1.25.pkt` (`subassemblies/MFSARJETA`): sem links de sobreposicao e com os codes dos
  shapes fixos (o solido do meio-fio nao fica mais com buraco nas rampas do rebaixo).
- Sem Ribbon: use pela linha de comando. O log continua em `%LOCALAPPDATA%\Civil3D2026Plugin\logs`
  (Ctrl+Shift+L no painel do MFREBAIXO).
- **Carregue uma DLL ou a outra**, nao as duas: o plugin completo ja tem esses comandos. Se as duas
  estiverem carregadas, as duas avisam na linha de comando.
- Desenhos feitos com uma funcionam com a outra (mesmo Property Set `C3D_PASSAGEM`, mesmos dados).

## Passagem semi-elevada (v1.1.0)

Modulo em `Modules/CorridorTools/RaisedCrossing`. A PASSAGEM gera **um unico `Solid3d`** para uma travessia sobre duas vias separadas por canteiro central.

Ordem transversal de selecao:

```text
FL1 externa VIA 1 -> FL2 interna VIA 1 -> FL3 interna VIA 2 -> FL4 externa VIA 2
```

Regras principais:

- cada via recebe `rampa + plato + rampa`;
- o canteiro recebe apenas o plato, sem rampa veicular;
- o conector central inicia depois da extensao interna da VIA 1 e termina antes da extensao interna da VIA 2;
- a base acompanha as cotas das quatro Feature Lines;
- o topo e `base + H`, sendo `H` informado pelo usuario e constante;
- o comprimento informado e apenas o plato;
- o comprimento padrao de cada rampa veicular e 1,00 m;
- a geometria tenta acompanhar as Feature Lines por loft amostrado;
- VIA 1 + canteiro + VIA 2 sao unidos por Boolean Unite em um unico Solid3d.

```text
PASSAGEM            -> cria a passagem
PASSAGEMEDITAR      -> edicao individual
PASSAGEMGRUPO       -> edicao/atualizacao de varias passagens
PASSAGEMATUALIZAR   -> reconstrucao apos alterar Feature Lines
PASSAGEMCFG         -> extensao, rampa e amostragem do loft
PASSAGEMHELP        -> ajuda do modulo
```

O Solid3d final recebe, quando a API AEC estiver disponivel, o Property Set `C3D_PASSAGEM`, com parametros geometricos, handles FL1-FL4, cotas das quatro Feature Lines no CG e larguras VIA1/CANTEIRO/VIA2 no CG. Falha na camada de Property Set nao cancela a geracao geometrica.

## Ligacao tubular entre linhas (C3DSOLIDLIGAR v1.3.0)

Classe `C3DSolidLinkCommands`, em `Modules/CorridorTools/SolidArray`. Liga duas linhas quaisquer (Line, Arc, Polyline, Polyline 2D/3D, Spline, Feature Line ou AutoCorridorFeatureLine) com barras tubulares `Solid3d`.

```text
C3DSOLIDLIGAR           -> linha 1, linha 2, N pontos, diametro, previa [Inverter/Aceitar]
C3DSOLIDLIGAREDITAR     -> altera N, diametro ou sentido de um conjunto
C3DSOLIDLIGARATUALIZAR  -> [Existentes] atualiza no proprio objeto, apagados ficam fora | [Recriar] recria tudo
C3DSOLIDLIGARTOOLTIP    -> liga/desliga o tooltip com os dados do estai sob o cursor
C3DSOLIDLIGARHELP       -> ajuda do comando
```

- N pontos igualmente espacados pelo comprimento 3D de cada linha, incluindo inicio e fim;
- ponto i da linha 1 liga ao ponto i da linha 2 (ou ao oposto, se invertido na previa);
- desconto % no inicio e no fim de cada linha: os pontos ficam no trecho util restante;
- um `Solid3d` por estai, em layer proprio (padrao `C3D-ESTAIS`), persistido como conjunto no DWG;
- material de catalogo (CP190, A416, CA50, ST85, INOX) ou personalizado, e area metalica efetiva;
- Property Set `C3D_ESTAI` com codigo, material, comprimento, massa, cargas de escoamento/ruptura, inclinacao e cotas.

## Solidos so no 3D (C3DOCULTARPLANTA v1.0.0)

Modulo em `Modules/CorridorTools/PlanVisibility`. Solidos e bodies cujo layer comeca com um dos prefixos configurados (ex.: solidos extraidos do corredor) nao sao desenhados em vistas de planta e aparecem normalmente nas vistas 3D, viewport por viewport.

```text
C3DOCULTARPLANTA  -> [Ligar/Desligar/Prefixos]; prefixos separados por ;
```

Combine com um estilo de corredor que mostre links/shapes/feature lines apenas na aba Plan para ter o corredor em planta e os solidos no 3D.

## Ordem dos fills do Corridor (C3DORDEMFILL v1.0.0)

Modulo em `Modules/CorridorTools/FillOrder`. Escolhe qual Material Area Fill do Code Set Style fica por cima em planta. O Civil decide essa ordem sozinho (baseline, region e offset da borda de cada link, sem opcao para mudar); o plugin redesenha o Corridor na tela e na plotagem com os fills na ordem da lista. O Corridor e o Code Set Style nao mudam.

```text
C3DORDEMFILL  -> selecione os Corridors; janela com os fills (Topo/Subir/Descer/Fundo), Linhas por cima, Ordem do Civil
```

- A ordem fica gravada no DWG (um U desfaz) e e refeita sozinha depois de cada rebuild do Corridor.
- Vale so com o plugin carregado: em xref, em outro computador sem o plugin ou em PDF gerado sem ele aparece a ordem do Civil.
- Com `FILEDIA` = 0 a lista e a nova ordem vao pela linha de comando (ex. `2,1,3`, ou `Civil`).

## Quadro de ruas (C3DQUADRORUAS v1.0.0)

Modulo em `Modules/Quadros`. Exporta o quadro de ruas em .xlsx (layout da planilha RTA/TCE): rua, estaqueamento inicial/final, extensao, largura da pista, area e coordenadas geograficas (DD°MM'SS.ss") de inicio e fim.

```text
C3DQUADRORUAS  -> [Adicionar/Listar/Remover/Exportar/Config]
```

As ruas ficam guardadas no DWG; a exportacao rele eixos, textos e cotas. Coordenadas pela geolocalizacao do desenho ou UTM SIRGAS 2000 (fuso do Civil 3D ou informado).

## Quantitativos (C3DQTO, QTO v0.18.1)

Quantitativos dos **Pay Items** dos corredores, usando o Takeoff do proprio Civil 3D (o mesmo do comando Takeoff). So conta o que tem Pay Item atribuido no Code Set Style do corredor (links = area, shapes = volume, feature lines = comprimento). Nao le tubos, blocos nem volumes de terraplenagem. Nao altera o desenho.

**Painel `C3DQTO`**: lista os corredores do desenho, com o eixo das estacas de cada um (lista suspensa quando ha mais de um), Intervalo, Tolerancia (padrao 5%) e "Abrir a pasta no fim". Botoes:

- **Gerar por estaca (marcados)** = comando `QTOESTUDO`: memoria de calculo trecho a trecho de cada corredor marcado. Os trechos fecham em estacas inteiras; Esc cancela. Saida em `QTO_<DWG>__<CORREDOR>`, ao lado do DWG:
  - `...__MEMORIA_CALCULO.xlsx`: aba "QTO por Estaca" (uma linha por trecho e servico, com coluna Chave para PROCX), aba "Resumo QTO" (totais, conferencia e geometria do eixo) e aba "Metadados";
  - `...__RESUMO_ORCAMENTO.csv`, `...__INTERVALOS.csv`, `...__AUDITORIA.csv`, `...__RESUMO.txt` e a pasta `XML` (relatorios originais do Civil).
  - Conferencia: a soma dos trechos e comparada com o Takeoff do eixo inteiro (ate a tolerancia = OK) e com o total do corredor no desenho inteiro; se houver quantidade do corredor fora do eixo escolhido, o comando avisa.
- **Total de todos os corredores** = comando `QTOTODOS`: um relatorio so do Civil para o desenho inteiro, repartido por corredor. Saida em `QTO_<DWG>__TODOS`: `...__QUANTITATIVOS.xlsx` (abas "Por Corredor", "Total do Desenho", "Metadados") e `...__RESUMO_ORCAMENTO.csv`. Conferencia por servico: soma dos corredores + "Fora de corredor" contra o total do proprio Civil (FECHA / CONFERIR).

Pela linha de comando, `QTOESTUDO` pede o corredor (clique), o eixo (se houver mais de um) e o intervalo. Se a planilha estiver aberta no Excel, a nova sai com `__ATUALIZADA_<data_hora>` no nome. Opcoes ficam em `%APPDATA%\Civil3D2026Plugin\qto.txt`.

Outros comandos: `QTOHELP` (ajuda), `QTOGEOTESTE` e `TESTEQTO` (testes de desenvolvimento, fora da Ribbon).

## Pavimentacao por faixas (C3DPAVIMENTO, Pavimento v0.44.0)

Solucao de pavimentacao por faixa de rodagem. Etapa 1: delimitacao das areas das solucoes, com hachura por solucao.
Plano completo e decisoes em `docs/PAVIMENTO-PLANO.md`.

- `C3DPAVIMENTO`: painel no padrao do Viario (Trechos, Faixas, Solucoes, Planilha, Pendencias). Visor com a planta
  em cima e o diagrama linear embaixo; pode-se ocultar um, outro ou os dois. "Tema claro" troca a aparencia do painel. Faixas numeradas, areas, trechos na cor e no padrao da solucao,
  estaqueamento e legenda das solucoes. "Exibir" liga e desliga cada informacao e da a transparencia do bordo existente.
  A planta abre alinhada ao eixo (estaca crescendo para a direita); Exibir > Giro da planta: Alinhar ao eixo, Norte para cima,
  Seguir a vista do Civil ou Girar... (lembrado por desenho). Alt + arrastar gira a planta a mao; duplo clique do meio enquadra.
- Diagrama linear no formato das pranchas: uma linha por faixa, titulo a esquerda, regua de estacas em cima e embaixo, barras
  dos trechos com solucao, extensao e area. Quais linhas aparecem: Exibir > Linhas do diagrama, ou botao direito no titulo da linha. O trecho sob o cursor ou marcado mostra as estacas de inicio e fim nas reguas.
- Planilha: nota de servico dos trechos e quantidades por camada (area e volume). "Exportar para Excel" grava o .xlsx com as
  formulas; "Copiar" leva as tabelas para colar. O volume vem das Camadas da solucao (material e espessura).
  Roda = zoom, arrastar = pan, clique marca na lista, duplo clique = zoom no desenho, botao direito = menu do item.
  Passar o cursor numa linha, num objeto do visor ou numa solucao da legenda destaca o item no desenho.
- Solucoes: nome, descricao, Camadas, layer proprio (`PAV-SOL-<solucao>`) e Hatch pattern. O `...` ao lado do Hatch pattern abre a escolha pela amostra (abas ANSI, ISO, Other Predefined, Custom e Search), com os patterns do acad.pat/acadiso.pat e os .pat das pastas de Support. Color e Lineweight da solucao sao os do layer
  (hachuras ByLayer): clique no quadro da cor (lista ou legenda) abre a janela de cor do AutoCAD, Index Color ou True Color;
  botao direito troca Color, Lineweight e Hatch pattern.
- Configuracao (janela propria; layers por lista com caixa de marcar ou clicando no desenho): Corridors (um ou varios do mesmo viario, com caixa de marcar; podem ser por data shortcut, so sao lidos), Alignment de referencia (o do centro, o mesmo para todos), Link code do topo do
  pavimento (Pave1; PAVIMENTO1), Feature line code do bordo (Flange; GUIA), layers das divisas, do bordo do pavimento por polyline (do desenho ou de xref; valem
  junto com as Feature lines e completam onde elas faltam), do bordo existente (TOP_SARJETA)
  e do contorno do meio-fio e sarjeta existentes (TOP_BORDO), largura da sarjeta existente onde nao ha contorno.
- `C3DPAVTRECHO`: clique na faixa (numeros na tela, a faixa acende sob o cursor), marque inicio e fim; a area fecha ao vivo.
  Com o Dynamic Input ligado aparecem campos junto ao cursor: Estaca inicial ou Estaca final (conforme a ponta), Extensao (a partir
  da outra ponta) e, ao arrastar um grip, Delta (a partir de onde o grip esta). Tab troca de campo, Enter aplica, Esc cancela; o valor
  acompanha o cursor ate ser digitado e fica travado depois. Com o Dynamic Input desligado, numero puro digitado = extensao.
  Numa area, Trecho pergunta o Sentido: Eixo (padrao, pelas estacas), Pontos (origem e direcao), Objeto (linha, polyline ou arco,
  tambem de XREF), Longo ou Atravessado (lados da propria area); inicio e fim ao longo dele, por clique ou distancia digitada.
  Largura cheia (opcao Cheia, Editar trecho ou botao direito): o trecho fica com a largura inteira e interrompe os outros trechos
  no mesmo lugar (ex.: PED por cima da Implantacao); desligar devolve a area.
  Palavras: `fim`, `final` ou `end` levam a estaca para a ponta final da faixa; `inicio`, `ini` ou `start`, para a inicial
  (no campo ou na linha de comando, maiuscula e acento tanto faz).
  Estaca digitada vale sempre (opcao Estaca ou direto: `33+18,87`, `555,40m`, soma `33+18,87+20`).
  O mesmo vale na edicao (estaca inicial/final, dividir) e no arraste dos grips da barra e da planta.
  Estaca digitada: `27+15,40` ou `555,40m`. Opcoes Solucao e Limite (faixa inteira, ou so o alargamento: do asfalto existente ao
  bordo do pavimento, com o meio-fio e a sarjeta existentes dentro).
  Pelo botao direito numa faixa ou area do painel o comando ja comeca nas estacas dela.
  A hachura do trecho sai com uma linha no inicio e outra no fim, no layer da solucao, para o osnap.
  O Alargamento prevalece: o trecho de faixa inteira no mesmo lugar fica so com a parte existente (a area nao conta em dobro).
- Pavimento rigido (PED): a solucao com "Placa (m)" maior que zero (PED = 5 m) lanca o trecho dividido em placas iguais, com o
  contorno e as juntas transversais no layer `PAV-SOL-<solucao>-JUNTAS` e as cotas (Dimension, medida real) e as etiquetas de
  junta (II, IV, V) no layer `PAV-SOL-<solucao>-COTAS`. Ex.: trecho reto de 19 m = 4 placas de 4,75 m; em curva o numero de
  placas vem do comprimento pelo meio da faixa e a cota mostra a medida real no bordo externo. Altura do texto na
  Configuracao (Text height, 0,30 m = 2 mm em 1:150). Juntas e cotas sao refeitas com a hachura.
- `C3DPAVIMPORTAR` (botao "Importar nota de servico" em Trechos e em Planilha): le a nota de servico em .xlsx (colunas Faixa,
  Estaca inicial, Estaca final e Solucao; opcionais Descricao, Limite, Inicio (m) e Fim (m)), tanto a planilha de projeto quanto
  a que o painel exporta. Mostra as linhas com caixa de marcar e a situacao de cada uma (cortada no fim da faixa, fora da via
  deste desenho, faixa que nao existe; onde ja ha trecho do mesmo limite entra so o que sobra da linha) e cria os trechos marcados com as hachuras. Solucao que
  nao existe e criada com a descricao da planilha. Um U desfaz a importacao inteira. Com FILEDIA = 0 o arquivo e a confirmacao
  vao pela linha de comando.
- `C3DPAVSELECIONAR`: clique nos trechos, faixas ou areas no desenho (ou selecione as hachuras antes) para marca-los no painel.
- `C3DPAVNUMERAR` (numero da faixa), `C3DPAVUNIR` (Juntar faixas: clique na faixa de destino e depois nas faixas e areas vizinhas que passam a ser
  dela, com previa e m2, Enter aplica; faixa ao lado entra inteira ou por trecho de estaca e a divisa sai nesse trecho; faixa que
  continua depois de uma boca de rua passa a ter o numero do destino; os outros numeros nao mudam; Separar desfaz. Clique primeiro
  numa area: so a area, unida a uma faixa ou isolada; com a area unida o trecho da faixa pode ir ate o fim dela, ex. abertura de canteiro), `C3DPAVAPAGAR` (clique dentro dos trechos no desenho e Enter; opcao
  Hachuras para selecionar objetos), `C3DPAVHACHURA` (redesenha), `C3DPAVIMPLANTAR` (Implantacao na via toda: propoe um trecho de Alargamento para cada intervalo com pavimento novo, com lista para conferir), `C3DPAVSOLIDOS` (solidos 3D das camadas dos trechos, abaixo da TIN Surface do topo do pavimento, com Property Set `C3D_PAVIMENTO`; deixa o DWG bem maior e nao e necessario para o IFC), `C3DPAVDIAGRAMA` (diagrama linear desenhado no DWG: estacas, uma linha por faixa e a barra de cada trecho, com Property Set `C3D_PAVIMENTO_DIAGRAMA`; acompanha os trechos sozinho e tem station tracking com a planta; as barras tem grips para mudar as estacas, mover o trecho e mover a divisa de dois trechos vizinhos, com a planta acompanhando o arraste; as hachuras dos trechos em planta tem os mesmos grips, no meio da faixa; a moldura tem grips para mover o diagrama e mudar a escala horizontal e a altura das linhas; o botao direito abre o menu Pavimento com editar, estacas, estender, dividir, unir, solucao, limite, faixa, zoom, apagar e Propriedades do diagrama, a janela das bands), `C3DPAVRELER` (le o Corridor e os XREFs de novo),
  `C3DPAVTEXTOFAIXAS` (texto que identifica a faixa, inserido por clique com previa no cursor e no sentido da faixa, ou em todas as faixas pela opcao Todas; prefixo na numeracao; muda sozinho quando a faixa e renumerada), `C3DPAVLEGENDA` (legenda das solucoes com trecho lancado, com amostra da hachura; acompanha os trechos),
  `C3DPAVDIVISA` (divisa manual por cliques, com previa: polyline no layer `PAV-DIVISA`, que divide sempre; opcao Bordo desenha no
  `PAV-BORDO`, que vale como bordo do pavimento; os dois layers do proprio desenho sao lidos sempre, sem Configuracao; apagar a linha desfaz;
  a divisa que atravessa uma area a parte de bordo a bordo divide a area em pedacos A10.1, A10.2..., com previa dos pedacos e m2 no cursor),
  `C3DPAVPROLONGAR` (Prolongar faixas: clique na faixa; ao passar o cursor aparece, preenchido, o que ela ganharia e os m2; depois
  clique nas areas que entram (marca ou desmarca; Limpar desmarca todas) e Enter aplica. Na ponta da faixa as linhas dela seguem
  pela paralela ate o fim da area, com os raios do lado dela; area do lado entra inteira; area com meio-fio entre ela e a faixa so
  entra clicando. Opcao Todas: a lista automatica da via toda (linha de fora que acaba antes, baia sem meio-fio, pontas da via com
  os raios de esquina; rua que cruza fica area), com confirmacao. Desenha as divisas em `PAV-DIVISA`, numeros das faixas ficam,
  areas sao renumeradas, trecho lancado numa area que vira faixa passa para a faixa; U desfaz),
  `C3DPAVZERAR` (DWG copiado de outro viario: volta a Configuracao ao padrao ou apaga tambem trechos, hachuras, diagrama, textos e legenda, com confirmacao),
  `C3DPAVLAYER` (layer do XREF por clique). Em `C3DPAVTRECHO`, Solucao e uma lista de opcoes na linha de comando.
- Listas: clique no cabecalho ordena; botao direito no cabecalho filtra a coluna (texto, ou um valor da propria coluna). Ao lado das listas, o quadro Propriedades / Camadas mostra os dados do que esta marcado (somas quando sao varias linhas, volumes por camada, placas e juntas do PED); Ctrl+C copia; liga e desliga em Exibir.
- Cada hachura leva o Property Set `C3D_PAVIMENTO_TRECHO` (solucao, faixa, estacas, camadas, espessura, area, volume), sempre em dia com o painel. Em desenho antigo, use Redesenhar hachuras.
- IFC: no `C3DIFC`, marque as solucoes em "Camadas do pavimento". Os solidos existem so durante a exportacao.
- Dados no proprio DWG. Nada no Corridor nem nos XREFs e alterado.
- Testes da logica (sem Civil): `dotnet test tests/Pavimento.Calc.Tests`. Fotos do visor fora do Civil (Windows):
  `dotnet run -c Release --project tests/Pavimento.Visor.Foto`.

## Modulos na Ribbon (C3DMODULOS)

`C3DMODULOS` (ou o botao Modulos no painel Plugin) abre a lista dos modulos por categoria; so os marcados aparecem na Ribbon e na arvore do `C3DHELP`, e so eles iniciam seus servicos de fundo na proxima carga da DLL (reatores do viario, tooltip dos estais, solidos so no 3D, autoload das LISPs). A escolha fica em `%APPDATA%\Civil3D2026Plugin\modulos.txt`. Os comandos continuam registrados (digitar o nome funciona): a DLL .NET nao descarrega por partes.

## Log do plugin (C3DLOG)

Log comum a todos os modulos: comandos do plugin (inicio, fim, falha e tempo), avisos, erros com a pilha e o tempo de cada etapa das operacoes longas. Fica na memoria (ultimas 8000 linhas) e num arquivo por dia em `%LOCALAPPDATA%\Civil3D2026Plugin\logs` (guardados por 14 dias).

- `C3DLOG` abre a janela do log; em qualquer janela do plugin, **Ctrl+Shift+L** abre o log daquele modulo (no explorador de layouts, liga uma aba Log escondida);
- **Copiar** leva o log filtrado, com as versoes (plugin, AutoCAD, Civil, .NET) no cabecalho, para colar numa conversa ou num chamado; tambem da para salvar em .txt ou abrir a pasta;
- **Diagnostico detalhado** registra tambem as excecoes tratadas dentro do plugin (falhas silenciosas): ligue para reproduzir um problema e desligue depois;
- erro nao tratado numa janela do plugin e registrado e a janela continua aberta.

Operacoes longas mostram uma janela de progresso (etapa, tempo, estimativa) que continua desenhando enquanto o AutoCAD trabalha; **Cancelar** para depois da etapa atual e o que ja foi feito fica.

## HYDRO - apoio a Pipe Network (C3DHYDRO v0.6.0)

Modulo que deixa a Pipe Network nativa facil de editar, ligar, calcular e verificar; os objetos
continuam sendo os do Civil (Network, Pipe, Structure, Catchment). Plano em `docs/HYDRO-PLANO.md`,
roteiro de teste em `docs/HYDRO-TESTE.md`.

```text
C3DHYDRO              -> painel (Redes, Estruturas, Tubos, Bacias, Calculo, Verificacao, Saidas)
C3DHYDROREDES ...     -> abre o painel direto numa categoria (C3DHYDROESTRUTURAS, C3DHYDROTUBOS,
                         C3DHYDROBACIAS, C3DHYDROCALCULO, C3DHYDROVERIFICAR, C3DHYDROSAIDAS)
HYAPLICAR             -> interno: executa as edicoes pedidas pelo painel (um UNDO por operacao)
HYFUNDO / HYTAMPA     -> fundo (tubos seguram a outra ponta ou a declividade) e tampa (superficie, valor, rebaixar)
HYDECLIV              -> declividade do tubo segurando montante ou jusante
HYTROCAR / HYIGUALAR  -> familia/tamanho pela parts list (conexoes mantidas); match properties de rede
HYCONECTAR / HYINVERTER -> ligar/desligar ponta do tubo; inverter sentido
HYMOVER / HYINSERIR / HYREMOVER -> mover estrutura, inserir estrutura no tubo, remover e emendar
HYCAMINHO             -> seleciona o caminho entre duas estruturas
HYBACIA / HYLIGARBACIA -> bacia por polilinha fechada; ligar bacia a estrutura de engolimento
HYTC                  -> tempo de concentracao (Kirpich, Ven Te Chow, Dooge, Kerby) com minimo de projeto
HYCALCULAR            -> racional acumulado + Manning; grava FlowRate, HGL/EGL e o Property Set HYDRO
HYVERIFICAR           -> violacoes (lamina, V, recobrimento, degrau, declividade, sentido) e abre o painel
HYDIMENSIONAR         -> menor diametro comercial que atende, com previa; aplica e recalcula
HYTABELA              -> tabela AutoCAD com a planilha de dimensionamento
HYLANCAR              -> lancar PV > tubo > PV em cadeia (linha elastica, [Desfazer], Enter termina)
HYCATALOGO            -> catalogos de pecas: ativos, apontar para os CSBIM, regenerar, importar para parts list
```

Catalogo CSBIM saneado (`tools/Sanitize-CsbimCatalog.ps1`): ver `docs/HYDRO-CATALOGO.md`.

Botao direito sobre tubo/estrutura abre o menu **HYDRO** com esses comandos; a dica no cursor mostra
nome, fundos, diametro, declividade, recobrimento e os resultados do calculo.

- O painel le o desenho sem travar o documento e so escreve por comandos.
- Vazoes sempre em **m3/s**; areas das bacias em ha nas planilhas; fundos = geratriz inferior
  interna (eixo da ponta do tubo - InnerHeight/2, como no DRENEXCEL).
- Calculo puro (sem AutoCAD) em `Modules/Hydro/Calc`, testado com `dotnet test tests/Hydro.Calc.Tests`.
- Para compilar numa maquina cujo Civil 3D 2026 roda em .NET 10: `tools\Build.ps1 -AcadDir <pasta com as DLLs .NET 8>`.

## Exportar IFC 4.3 (C3DIFC v1.5.1)

- Precisa da extensao IFC do Civil 3D 2026 (Autodesk Civil 3D IFC).
- `C3DIFC` abre a janela: **Arquivo** (um caminho so; o ultimo usado no desenho e lembrado, e desenho novo abre na ultima pasta usada), Projeto, Local, Alinhamentos (eixos centrais/todos/nenhum), Referencias externas (excluir/perguntar/incluir), **Simplificar grelhas**, **Corrigir pecas cortadas pela exportacao**, **Rebaixos como elementos separados** e a arvore do que exportar: corredores, alinhamentos dos corredores, lombofaixas (componentes e travessias), superficies, redes e **Outros objetos**. Caixa marcada = sai no IFC.
- **Selecionar no desenho**: o que ja esta na lista (corredor, alinhamento, superficie, rede) fica marcado; o resto (alinhamento fora de corredor, solido, bloco) entra em Outros objetos, um por linha. O que ja estava selecionado ao chamar o comando entra do mesmo jeito.
- **Classes IFC...**: tabela com Exportar, Tipo (layer, estilo de shape/link/alinhamento/superficie), Nome (lista do desenho), Classe IFC (lista com a descricao; pode digitar outra). Restaurar padrao e Definir como padrao. Nada mais e editado em arquivo de texto.
- Na pasta do .ifc fica so o .ifc: a planilha de mapeamento e temporaria (apagada no fim) e o log da Autodesk e o resumo vao para `%LOCALAPPDATA%\Civil3D2026Plugin\logs\ifc`. O resumo tambem aparece na tela.
- **Georreferenciamento** (ligado por padrao): o ponto base e o `IFC Project Base Point` que o Set IFC Base Point da Autodesk (Add-ins > IFC Infrastructure) cria no desenho; a janela mostra as coordenadas dele ou avisa se faltar. No .ifc entra um marcador vermelho **PONTO BASE** (ponta da piramide no ponto, haste de 6 m e cruz de 6 m no chao, property set `FDX_PontoBase` com E, N, elevacao, lat/long e SRC) e o SRC passa de "WKT"/EPSG "Unknown" para o codigo **EPSG** da janela (31983 = SIRGAS 2000 / UTM 23S). O resumo avisa se o ponto do desenho diferir do gravado no IFC ou se a lat/long cair fora do Brasil (zona errada no Drawing Settings). Desenho **sem zona**: a Autodesk grava o modelo em UTM absoluto no IfcSite, sem IfcMapConversion, e os visualizadores nao mostram nada; o C3DIFC traz o posicionamento para a origem e acrescenta IfcProjectedCRS e IfcMapConversion com o ponto base (o ideal continua sendo definir a zona SIRGAS 2000 UTM no desenho).
- **Gerar DWG do ponto base** (desligado por padrao): grava ao lado do .ifc `<nome do ifc> - PONTO BASE.dwg`, so com o ponto em coordenadas reais (layer PONTO_BASE); para usar, inserir em 0,0,0.
- `-C3DIFC`: o mesmo sem janela (scripts), com o que foi gravado pela janela.
- Eixos `principais` (padrao) = so os eixos centrais (Centerline) das baselines; bordos/offset ficam de fora.
- Grelha simplificada: cada grelha em X vira, so no .ifc, uma chapa com o contorno (IFC bem mais leve); o desenho nao muda.
- Corrigir pecas cortadas pela exportacao (ligado por padrao): a exportacao da Autodesk omite trechos de pecas do corredor em curvas fechadas de meio-fio e bico de ilha (secoes vizinhas que se cruzam). Depois da exportacao, os solidos do corredor sao gerados num banco temporario (o desenho nao muda), casados com as pecas do .ifc pelas propriedades (corredor, baseline, regiao, subassembly, codigo, lado) e, onde a peca do .ifc cobre menos area em planta que o solido, ela recebe a malha do solido. Classe, nome, GUID e propriedades ficam. O resumo mostra Pecas corrigidas: N.
- `C3DCODESETIFC`: acerta o Code Set Style dos corredores para o IFC (cria o estilo de shape SARJETA e da estilo aos codes sem item; mostra a lista e pede Aplicar; U desfaz). Depois: Rebuild dos corredores e `C3DIFC`. A sarjeta passa a sair como IfcKerb em vez de peca generica.

## Rede viaria (C3DVIARIO v0.23.3)

Modulo em `Modules/Viario`. Linhas da secao (bordo da pista, face e costas do meio-fio, alinhamento, canteiro central, ilhas) geradas a partir dos eixos, com intersecoes automaticas, esquinas concordadas, rotatorias e elementos de canalizacao.

```text
C3DVIARIOPAINEL      -> explorador (estilo Project Explorer): ferramentas, arvore de objetos, grafico, propriedades e recomendacoes DNIT
C3DVIARIOFAIXAS      -> secao faixa a faixa: clique na via (Enter = secao corrente) e monte rolamento, onibus, ciclofaixa, estacionamento, canteiro e calcada com largura e sentido, com o corte cotado na hora
C3DVIARIOCORTE       -> corte ao vivo: o painel mostra o corte da via na estaca do cursor (no desenho ou na planta do painel)
C3DVIARIO3D          -> cruzamento em 3D: o painel mostra a rede em 3D com as elevacoes, refeita enquanto um eixo e desenhado ou arrastado
C3DVIARIOSINAL       -> [Gerar/Remover/Ocultar/Mostrar/Painel] sinalizacao horizontal previa num bloco unico (VIARIO-SINALIZACAO)
C3DVIARIOHACHURA     -> [Gerar/Remover/PAdrao/Escala/SOlido/Blocos/Ocultar/Mostrar] hachura so do pavimento (furos: quadras, canteiros, ilhas), recortada em blocos de 500 m (Blocos); acompanha a rede refazendo so os blocos que mudam; vai para o fundo da ordem de desenho; avisos de contorno no C3DLOG
C3DVIARIOPLACAS      -> [Importar/ATualizar/NOmear/Listar/Remover/Painel] placas de sinalizacao vertical no padrao do SinC (bloco T-xxx_SV com os 15 atributos e linha de chamada), amarradas ao eixo mais proximo (eixo, estaca, lado); nomeia os eixos pela rota/trecho das placas
C3DVIARIOATRATIVOS   -> [Importar/Raio/Listar/Remover/Painel] atrativos turisticos de um KML/KMZ como circulos hachurados transparentes (bloco; escala = raio; nome e categoria em atributos)
C3DVIARIOCOTAR       -> cadeia de cotas da secao segue o cursor sobre o eixo; clique grava (faixas, canteiro, passeio e largura total); [Detalhe/Estilo/Escala/Remover]
C3DVIARIOMODELOS     -> janela com intersecoes parametrizadas + insercao (ponto e rotacao, com preview)
C3DVIARIOEIXO        -> lanca eixos como no Vehicle Tracking: [Tangent/Arc/Undo] (T reta na direcao corrente, A arco tangente pelo ponto, U desfaz; clicar no ultimo vertice desfaz); [Free/Chain] alterna lancamento livre; [COncordancia] Manter/Liberar/Selecionar/Vertice (reconcordar dois trechos); [Inverter] inverte o sentido do eixo
C3DVIARIORAIO        -> raio de uma esquina ou de um vertice do eixo (clique perto), de uma [Ilha] ou de um [Eixo]; arraste ou digite
C3DVIARIOPONTO       -> alarga a via puxando o meio-fio: clique nele, arraste o ponto (ou digite a largura a mais); clique num ponto ja lancado para mudar; [Raio/Apagar/apagar Todos/Desfazer]
C3DVIARIOSUPER       -> superelevacao da curva: clique na curva e Enter aceita a taxa da norma (ou digite outra; 0 = sem ela); [Transicao/Apagar] na curva, [Todas/Desfazer] (Todas = taxa da norma nas curvas de uma via)
C3DVIARIOALARGAR     -> faixa adicional (conversao a direita/esquerda) com armazenamento arrastavel e taper [Longe/Junto/Ambos] do no
C3DVIARIOGOTA        -> ilha em gota na aproximacao (Tipo II)
C3DVIARIOCONVERSAO   -> conversao a esquerda tirada do canteiro (Tipo IV)
C3DVIARIOABERTURA    -> abertura de canteiro para retorno
C3DVIARIOLIVRE       -> faixa livre a direita com ilha triangular (Tipo III)
C3DVIARIOELEMREMOVER -> remove um desses elementos
C3DVIARIOCIVIL       -> [Gerar/Perfis/Surface/Remover] objetos do Civil: Gerar [Tudo/Selecionar] (eixos, bordos LD/LE e curb returns); Perfis (terreno e greide no eixo, chegada nas principais, curb returns e bordo do pavimento); Surface [Tudo/Selecionar/Refazer/Apagar] (a rede em 3D numa TIN Surface)
C3DVIARIOCOPIAR      -> copia eixos escolhidos (ou todos) para outro desenho aberto, com secoes, raios, faixas livres, ilhas eliminadas, via principal e ligacao das intersecoes; configuracao e caimentos so para um desenho sem rede; a rede e refeita la (hachura, sinalizacao, cotas, placas e Civil nao vao: gere de novo)
C3DVIARIOILHA        -> elimina a ilha clicada (vira pavimento); [Restaurar/Todas] desfaz
C3DVIARIOTESTE       -> autoteste: confere eixos, bordos, curb returns, Profiles e Surface do Civil contra a rede, e as elevacoes e a malha da vista 3D (relatorio em %TEMP% e tests/viario/out)
C3DVIARIODIAG        -> diagnostico (somente leitura) da API do Civil instalada
C3DVIARIO            -> [Eixo/MOdelos/ADicionar/Secao/ATribuir/Raio/ROtatoria/ELementos/DEsvincular/REmover/ATUalizar/AUtomatico/CIvil/COPiar/SInalizacao/PLacas/ATRativos/COtar/HAchura/PAinel/Config]
```

- secao: pista, canteiro central, sarjeta, meio-fio, calcada e raio de esquina (na face do meio-fio; demais linhas concentricas); sarjeta, meio-fio e calcada podem existir so a esquerda, so a direita ou nos dois lados (no sentido do eixo);
- secao por faixas (`C3DVIARIOFAIXAS` ou "Faixas..." no painel): a secao vira uma sequencia de faixas da esquerda para a direita, cada uma com tipo, largura e sentido; a soma delas alimenta a pista, o canteiro e as calcadas usadas no calculo da rede. "So neste eixo" cria uma secao so para a via clicada; "Voltar a faixas iguais" desfaz. O eixo fica no centro da pista, na divisao de sentidos ou no centro do canteiro. Largura disponivel (entre os alinhamentos): a janela, o corte e as recomendacoes mostram quanto falta quando a secao nao cabe;
- corte ao vivo (caixa Corte no painel ou `C3DVIARIOCORTE`): corte medido na rede na estaca do cursor, com alargamento, conversao, abertura de canteiro, ilha e esquina na largura que tem ali; uma linha atravessada marca a estaca no desenho sem entrar no DWG; botao direito no corte abre Faixas e Zoom no desenho;
- vista 3D (caixa 3D no painel ou `C3DVIARIO3D`): pista com caimento, sarjeta, meio-fio, calcada, canteiro e ilhas, refeitos a cada mudanca e durante o desenho ou o arraste de um eixo. Rotulos de raio (clique para mudar; Enter grava), elevacao, rampa, caimento e ponto baixo do meio-fio. Arrastar gira, botao do meio (ou Shift) move, roda aproxima, duplo clique enquadra, clique na planta leva o 3D para o lugar; botao direito: vistas, Perspective, Contours, Triangles, Vertical exaggeration e rotulos. Em rede grande so a regiao em volta do que se olha e montada. A vista nao entra no desenho; para gravar no Civil o que ela mostra, `C3DVIARIOCIVIL > Surface` (ou o botao direito no 3D);
- elevacoes do 3D: o layout profile do alinhamento do eixo (o de `C3DVIARIOCIVIL > Perfis` ou o de um alinhamento do projeto que passe a ate 10 cm do eixo); sem profile, a Surface do terreno ao longo do eixo (automatica pelo nome e pela cobertura, ou fixada na Configuracao / botao direito no 3D); sem nenhum dos dois, rede plana. Via sem greide entre vias com greide segue as vizinhas. Editar a PVI, o alinhamento ou a Surface refaz o 3D no fim do comando;
- alargamento por pontos (`C3DVIARIOPONTO`, ou direto na vista 3D): o meio-fio vai de ponto a ponto, cada um com a largura a mais dele e concordancia de 3 m (muda por ponto; 0 = canto vivo; a que nao cabe e reduzida, com aviso). No 3D os pontos sao quadradinhos laranja: arraste, ou clique e digite a medida; botao direito no meio-fio, "Alargar o meio-fio aqui". A ficha do elemento traz a tabela com estaca, largura e raio. A ate 60 m de uma intersecao o alargamento anda com ela; mais longe, fica na estaca do eixo. Sarjeta, meio-fio e calcada acompanham com a largura deles, e a esquina concorda com o meio-fio ja alargado;
- superelevacao das curvas (`C3DVIARIOSUPER`, ou direto na vista 3D): cada curva tem uma seta no bordo de fora; puxe para cima e a pista gira em torno do eixo, de 0,5 em 0,5%, com o corte ao vivo inclinando junto, ou clique na seta e digite a taxa. Os quadradinhos laranja sao as pontas da transicao. Botao direito na curva: superelevar com a taxa da norma ou com outra, transicao automatica, apagar. A ficha do elemento traz taxa, transicao, velocidade que a curva atende e a tabela dos caimentos por estaca; a do eixo, a aba Superelevacao com todas as curvas para digitar as taxas (ou preencher com a norma). Taxa e transicao de fabrica saem da velocidade da secao: atrito das vias urbanas ate 70 km/h (AASHTO) e DNIT dali em diante, no maximo 4% na cidade e 6% em transito rapido; quando nem isso basta, aparece "pede mais de 4%". Ela e da curva: mudar o raio, esticar, mover ou inverter o eixo nao a tira de la; se a curva deixa de existir, uma recomendacao avisa. Meio-fio, sarjeta e calcada acompanham o bordo que gira, e a transversal chega na altura dele. Eixo fechado (rotatoria) nao tem superelevacao;
- encontro das vias no 3D: a principal (a que passa direto, de maior hierarquia e mais larga, ou a escolhida na ficha da intersecao) mantem greide e caimento; a secundaria ajusta o greide dela na transicao (Configuracao, 20 m) para chegar no bordo da pista da principal (`Primary Road Crown Maintained`) ou no eixo (`All Crowns Maintained`). A ficha da intersecao mostra a elevacao e a rampa de cada chegada, o ajuste do greide e os pontos baixos; a do eixo, de onde veio o greide e a maior rampa;
- Surface da rede (`C3DVIARIOCIVIL > Surface`): TIN Surface `VIARIO - Projeto` com pista, sarjeta, meio-fio, calcada e canteiro da rede inteira ou dos eixos escolhidos, quadras abertas, nas elevacoes da vista 3D. Refeita no fim do comando quando muda a rede, o Greide, o terreno ou uma opcao de elevacao; se levar mais de 4 s, so no "Atualizar rede". O que for editado nela (Raise, Paste, Swap Edge) continua por cima; com Lock nao e tocada. Soma perto de 0,06 MB ao DWG por intersecao (pergunta antes acima de 300). Nao serve de terreno para a propria rede, nem colada em outra Surface;
- concordancia: eixo lancado com T/A guarda a marca "concordancia mantida"; ao mover um vertice (grip, STRETCH, MOVE) a cadeia e refeita a jusante (reta segue a direcao, arco tangente passa pelo vertice) e o preview da rede aparece durante o arraste; "Liberar" (comando ou painel) volta a edicao livre;
- pontas: ponta de eixo a ate a distancia de captura (Config) de outro eixo vale como ligada (EXTEND/grip que para um pouco antes ou passa um pouco);
- layers por elemento: `VIARIO-EIXO`, `VIARIO-PISTA`, `VIARIO-MF-FACE`, `VIARIO-MF-COSTAS`, `VIARIO-ALINHAMENTO`, `VIARIO-CANTEIRO`, `VIARIO-ILHA`;
- elementos gravados no eixo (XData) e ancorados no no mais proximo: acompanham o eixo quando ele e editado;
- modelos: cruzamento, T, Y, T/cruz com gotas, T/cruz com faixas livres, cruz com conversao a esquerda (canteiro ou alargamento), T com faixas de conversao, rotatorias de 3, 4 e 5 ramos com gotas;
- raio: faixa livre > especifico da esquina > especifico do eixo > da secao;
- associativo: mexeu, copiou ou apagou um eixo, a rede se refaz ao fim do comando (so as linhas que mudaram);
- atualizacao automatica liga/desliga por desenho (botao "Auto" no explorador ou `C3DVIARIO > AUtomatico`): em redes grandes (centenas de vias de quilometros), desligue; os eixos mudam sem refazer a rede, que fica pendente ate "Atualizar rede" (`C3DVIARIO > ATUalizar`). A ultima rede calculada fica guardada enquanto nada muda (o explorador e os comandos nao recalculam a mesma rede);
- explorador (`C3DVIARIOPAINEL`), categoria Eixos: caixinhas para marcar varios eixos; com marcados (ou varios selecionados) as propriedades viram edicao em lote (secao, raio, concordancia, nome, inverter, selecionar, remover da rede);
- nome do eixo (XData `C3DVIARIONOME`): editavel no explorador ou tirado dos TEXT/MTEXT proximos ("Nomear pelos textos...": filtro por layer e distancia, preferencia por texto alinhado com o eixo, previa antes de aplicar); vai para os alinhamentos do Civil.

Objetos do Civil (etapa 1): `C3DVIARIOCIVIL > Gerar` cria (sem site, para nao formar lotes) um alinhamento por eixo (`Eixo VIARIO n`, layer `VIARIO-C3D-EIXO`), um alinhamento offset dinamico por lado, no eixo inteiro, na face do meio-fio (`<eixo> - LD`, `- LE`, layer `VIARIO-C3D-BORDO`; alargamentos viram regioes do offset; no lado com pontos arrastados o alinhamento tem as retas e os arcos do meio-fio, e mexer nos pontos muda o mesmo alinhamento) e um curb return por esquina (`<eixo A> x <eixo B> - CR1`, layer `VIARIO-C3D-CR`) - alinhamento conectado do Civil quando a geometria confere, senao alinhamento tipo CurbReturn com o arco fixo. Depois disso os alinhamentos acompanham a rede sozinhos: o que nao mudou fica, o que mudou e refeito. Os nomes podem ser trocados no Civil. `Gerar > Selecionar` gera so para os eixos escolhidos (acrescenta aos ja escolhidos; `Tudo` volta para a rede inteira) - recomendado em redes grandes, por partes. Com a atualizacao automatica desligada e a rede pendente, o Gerar oferece atualizar a rede antes, para o Civil bater com a planta. `Perfis` (etapa 2) pede a superficie do terreno (sugere a mesma da vista 3D) e a declividade transversal (padrao 3%) e cria em cada eixo o perfil do terreno e um greide por layout (`<eixo> - Greide`, para editar as PVIs), mais um alinhamento offset por lado no bordo do pavimento (`<eixo> - PAV LD/LE`, encontro com a sarjeta) com perfil offset dinamico ligado ao greide; onde o Civil nao cria o offset dinamico, e nos lados com pontos no meio-fio, o plugin calcula e mantem o perfil. Nas intersecoes, com as elevacoes da vista 3D: `<eixo> - Greide amarrado` nas vias secundarias (o Greide com a chegada na principal, em curva vertical; o bordo do pavimento segue este) e um perfil em cada curb return, no pe do meio-fio. Edite sempre o Greide: o resto acompanha no fim do comando. Quando o eixo muda, as PVIs do Greide ficam no mesmo lugar da rua: puxada uma ponta, a rampa segue ate ela (ou entra mais uma PVI, no terreno, se a via cresceu mais de 30 m); com outro raio, com o eixo invertido ou com outra estaca inicial no alinhamento, cada ponto da rua continua com a elevacao que tinha. O que ainda nao foi editado e refeito do terreno de uma ponta ao da outra. A estaca inicial que voce der ao alinhamento do eixo continua quando ele muda. A ponta desenhada a menos de 1 m de outro eixo vai ate ele no alinhamento, como na pista. Eixo encurtado pelo comeco perde as PVIs do pedaco que saiu; encurtado pelo fim, elas continuam guardadas depois da ponta. Perfis de versoes anteriores a 2.227.0 so ganham as intersecoes com `Perfis > Refazer`; com Corridor no desenho o comando pergunta antes de recriar os bordos do pavimento, porque um target ligado neles teria de ser escolhido de novo. Curva superelevada: o alinhamento do eixo recebe a Superelevation nativa (critical stations e o caimento de cada faixa, as que aparecem no Superelevation Tabular Editor) e o perfil do bordo do pavimento passa a ter um caimento por estaca. As pistas de catalogo LaneSuperelevationAOR, LaneOutsideSuperWithWidening e LaneOutsideSuperMultiLayer seguem a curva no Corridor; a BasicLane nao. Na Frequency do Corridor, deixe "At superelevation critical points" ligado. O que voce editar na Superelevation do alinhamento fica la ate a curva mudar na rede. Ilhas como feature lines vem numa proxima etapa.

Secoes tem nome, tipo de via (Local, Coletora, Arterial, Transito rapido), faixas e velocidade; desenho novo comeca com Local, Coletora e Arterial com canteiro. O codigo P1, P2... e so interno.

Recomendacoes: o modulo confere a rede contra o DNIT IPR-718 (Manual de Projeto de Intersecoes) e IPR-740 (Travessias Urbanas) e mostra avisos discretos (atencao/informacao) com a fonte, no painel e na linha de comando quando um comando cria algo fora da recomendacao. Sao valores de referencia; nao substituem o projeto.

Sinalizacao previa (Manual Brasileiro de Sinalizacao de Transito, Vol. IV): divisoria amarela LFO (seccionada, continua ou dupla, continua antes da retencao), divisao de faixas LMS, linha de bordo LBO opcional, faixa de pedestres zebrada FTP-1 em cada aproximacao com esquina e linha de retencao LRE a 1,60 m. Cadencia pela velocidade da secao (< 60 km/h: 2/4 m; 60-80: 3/6 m; >= 80: 4/12 m e 0,15 m). Na secao por faixas, cada divisa recebe a linha do par de faixas: tambem MFE (onibus), MCI (ciclofaixa, com a vermelha de contraste) e MER (estacionamento). Tudo num bloco na origem, layers VIARIO-SH-BRANCA, VIARIO-SH-AMARELA e VIARIO-SH-VERMELHA; o bloco acompanha a rede.

Placas verticais (`C3DVIARIOPLACAS`, ver `docs/VIARIO-PLACAS.md`): le um catalogo JSON/CSV das placas de um projeto (coordenadas UTM, mensagens, arquivo do SinC, dimensoes), insere cada placa como o SinC faz (bloco `T-xxx_SV` do `C:\sinC\...\Placas 2D` com os atributos Codigo, Situacao, Nort, Est, Area, Dimensao, Eixo, Estaca/KM, Lado, Pelicula_Fundo, Pelicula_Orla, SI, Substrato, Suporte, Handle_Suporte, mais o bloco `sinC_LDC` da linha de chamada, nas layers `sinC_*`) e amarra cada uma ao eixo mais proximo da rede: eixo, estaca (20 m) e lado (LD/LE) vao para os atributos e para o explorador (categoria Placas). "Nomear" da aos eixos ainda sem nome a rota e o trecho do projeto das placas amarradas. Suportes pela area da placa (coluna simples ate 2 m2, dupla ate 6 m2, semi-portico/portico acima), gerados no molde do SinC e ligados pela placa (`Handle_Suporte`). `PAsta` importa direto dos `.pla` do SinC. No explorador, a placa selecionada aparece desenhada (hachuras do bloco) ao lado da planta com os nomes dos eixos.

Atrativos turisticos (`C3DVIARIOATRATIVOS`): pontos de um KML/KMZ viram blocos `VIARIO-ATRATIVO` (circulo com hachura transparente, raio = escala do bloco, nome/categoria/lat/lon em atributos), listados no explorador com o eixo mais proximo e as placas que os indicam.

O motor geometrico (`ViarioGeometry`, `ViarioEngine`, `ViarioElements`, `ViarioContorno`, `ViarioPontos`, `ViarioSuper`, `ViarioTemplates`, `ViarioSignage`, `ViarioFaixas`, `ViarioCorte`, `ViarioPerfilDesenho`, `ViarioRelevo`, `ViarioPerfis`, `ViarioTriangulacao`, `ViarioMalha`, `ViarioSuperficie`, `ViarioRede3D`, `ViarioCena3D`, `ViarioQuadro3D`) e C# puro, testavel fora do Civil 3D (`dotnet test tests/Viario.Engine.Tests`).

## Visualizador de secao (C3DSECAO v0.4.0)

Janela propria (nao ocupa a viewport) com a secao de uma **caixa de corte**: linha em
planta (um ou mais trechos) + profundidade a frente/atras + faixa de elevacao + exagero.

- `C3DSECAOCORTE` (ou botao Nova caixa): clique os pontos da linha, informe as
  profundidades. A caixa fica numa polilinha na layer SECAO-CORTE (XData); em planta
  aparece o contorno e uma seta no sentido de quem olha. Mover os grips refaz a secao.
- No corte (traco cheio): superficies, corredores (interpolados entre estacas), tubos,
  solidos 3D, corpos/malhas/superficies do AutoCAD, blocos com solidos, feature lines e
  polilinhas 3D. Na profundidade (fantasmas): estacas e linhas longitudinais do corredor,
  tubos/estruturas, solidos e blocos (arestas + silhuetas), linhas e pontos COGO.
- **Faixa de vista por elemento** (aba Conteudo): Corte, Faixa (profundidade da caixa) ou
  Tudo (ignora a profundidade), por classe.
- Categoria **Corredor por estaca**: a janela vira o viewport do Section Editor
  (setas/slider trocam de estaca), sem prender o desenho.
- `C3DSECAODESENHAR`: desenha a secao mostrada no model (polilinhas 2D, layer SECAO-DESENHO),
  com texto na escala do desenho (1:N e mm no papel) e reguas sem encavalar.
- **Textos ▾**: escolhe o que aparece escrito (nomes, objetos, linhas, pontos, elevacao,
  fantasmas, reguas, titulo, legenda); **Ctrl + arrastar** move um rotulo (salvo por secao,
  com linha de chamada, tambem no desenho exportado).
- **Comparar secoes**: fixe secoes e sobreponha (alinhadas pelo eixo, centro ou inicio),
  com a diferenca de topo entre duas.
- **Vista 3D**: conteudo da caixa recortado nela (section box), com solidos e blocos,
  vistas prontas, estilos (sombreado, arestas, raio-x), perspectiva, objetos liga/desliga
  e imagem (copiar/salvar PNG).
- Botao direito num item: destacar, hachurar (regioes fechadas) ou ocultar. Corredor pode
  ser mostrado so pelo contorno (boundary verdadeiro dos links) ou por codigos de link.

Convencao: o inicio da linha fica a esquerda da tela; "frente" e o lado esquerdo da
linha (alem do plano), "atras" o direito. Inverter sentido troca os dois.

## Explorador de layouts (C3DLAYOUT, Layouts v1.47.0)

Modulo em `Modules/Layouts`, no mesmo molde do explorador da rede viaria. Categorias: Layouts (abrir, renomear em lote, reordenar, ordenar pelo nome, copiar, excluir, replicar objetos nas pranchas), Viewports (travar, ligar, escala), Page setup (nomeado ou direto, importar de DWG/DWT), Numeracao de pranchas (ex-NP), Layer state nas viewports (ex-LSLAYOUTS; "Importar VP overrides de outro DWG" traz o VP Freeze e os VP overrides de uma viewport de outro DWG/DWT para as viewports marcadas, e "Importar propriedades de layer de outro DWG" chama o `C3DCOPIARLAYERS`, que muda as propriedades globais das layers; nos dois, xrefs de nomes diferentes sao casados na janela de correspondencia de xrefs), Carimbo em lote, Mapa-chave e Pranchas do eixo.

Vista grafica: um layout (miniatura com textos, cotas, tabelas, hachuras e blocos, inclusive dinamicos, sobre a folha branca do page setup com a area de impressao; zoom e pan) ou todos os layouts como cartoes. Clique no cabecalho de uma coluna da lista para filtrar/ordenar (como no Excel). Clique nas viewports para marcar; "repetir nos demais" marca a mesma posicao nos outros layouts; botao direito na viewport abre informacoes e edicoes rapidas (travar, ligar, escala, layer state, zoom, selecionar). Escalas no formato Custom scale do AutoCAD (2 = 1:500 em metros). Zoom na vista "Todos" com Ctrl+roda.

Numeracao: busca de textos (TEXT/MTEXT/atributos, com filtros); selecione na lista os textos que numeram as pranchas (Shift/Ctrl) e marque a caixinha. A aba Numerar usa os escolhidos, na ordem das abas, com um texto modelo: "PRANCHA: {000}/{T000}" vira "PRANCHA: 008/012" ({000} = numero com 3 algarismos, {T000} = total). O formato fica no desenho (o NP e as sheets usam o mesmo). Edicao de texto em lote. Prancha: bloco AX com estendimentos guardados por formato, inserido nos layouts marcados sem abri-los (`C3DPRANCHA` para clicar o ponto). Modo leve: desliga/religa as viewports dos layouts para montar as pranchas sem regenerar; opcionalmente congela layers (ex.: F-VT-NOTAVEL) e oculta as labels do Civil 3D no Model, e "Religar todas" desfaz so o que o plugin mexeu. Mapa-chave em tres passos (base e lugar, aparencia, aplicar): a aparencia vale para os layouts marcados na lista (cada prancha pode ter a sua, ex.: so uma com os textos das folhas); "Tirar o mapa dos marcados"; lugar proprio por prancha; "Copiar do layout atual" guarda o mapa como esta depois de editado a mao (apagados, movidos, alterados) e "Salvar estilo" guarda com nome para aplicar nos demais; mapa de cada prancha agrupado; menu do botao direito na linha ou na viewport. Corredor na base: o mapa pergunta quais feature lines (codes de ponto) e hachuras de links/shapes (por code) desenhar, cada code numa layer propria (`MAPA_CHAVE_FL_`, `MAPA_CHAVE_LINK_`, `MAPA_CHAVE_SHAPE_`); "Corredor no mapa..." refaz a escolha e "Reler a base do Model" redesenha depois de mudar o corredor. Mascara (area delimitadora): contorno no Model (polilinha fechada ou pontos) que corta a base e as folhas e define o enquadramento. Espessura (mm) das linhas da base e do contorno das folhas. Na Ribbon, o botao Mapa-chave abre um submenu com todas as opcoes. "Previa e ajuste" (Janela, padrao do comando) concentra tudo: botoes Base, Corredor, Mascara, Espessura e Lugar no papel (a janela fecha para os cliques no desenho e volta); rotacao ao vivo e "Igual a viewport"; encaixe do mapa no lugar (controle deslizante, roda do mouse e arrastar o mapa na previa; "Enquadrar" volta ao automatico); titulo, seta do norte e numeros das folhas arrastaveis na previa (para desencavalar numeros; a posicao fica gravada e vale ao atualizar; "Posicoes padrao" volta tudo ao automatico; "Override with current settings" le o mapa do layout aberto como foi editado a mao, com numeros das folhas movidos, altura, giro e lineweight deles, titulo e north arrow (com o lineweight) e rotacao, e leva para a previa, para aplicar em todas as pranchas; "Copiar de um mapa-chave" faz o mesmo com o mapa-chave que voce clicar numa prancha); Draw order das layers da base dentro do mapa (setas e Bring to front/Send to back ao lado da lista; a de cima da lista fica na frente; funciona tambem com "Separar por base", que mostra a coluna Base, e um clique na celula Base marca todas as layers daquela base); "Aplicar nas pranchas" e "Apagar mapa-chave". A mascara corta de verdade tudo o que fica fora do contorno (sem XCLIP) e as feature lines do corredor saem com a cor do estilo da planta. "Manter layers e cores originais" (padrao) ou tudo numa layer so (MAPA_CHAVE_BASE); Secao "Cores": clique no quadradinho para escolher a cor (indice ou RGB) do destaque da folha, da base toda ou de cada layer da base; "x" volta a original. Selecione varias layers (Shift/Ctrl) para mudar cor, transparencia (%) ou espessura (mm) de uma vez; a base entra no mapa na ordem de desenho do Model; a janela nao trava o AutoCAD nem o explorador de pranchas; "Separar por base" agrupa a lista por objeto da base. "Vista..." faz a base copiar a aparencia do Model ou de uma viewport (layers desligadas/congeladas ficam de fora, cores trocadas na viewport valem). Ctrl+Shift+L liga a aba Log.

Pranchas do eixo / Plan & Profile (`C3DPRANCHAS`): escolha o layout base (do desenho ou importado de DWG/DWT; viewport de planta e de perfil, layer states e page setup), o alignment e o trecho (lista de estacas com pontos notaveis) e o estilo do profile view; o plugin cria frames no tamanho da viewport de planta, uma prancha por frame e um profile view por folha no tamanho da viewport de perfil (calibrado pelo estilo; a origem do grafico fica a 20 mm da borda esquerda, ajustavel no passo 3, para caberem os titulos das bandas), com linhas de corte. No passo 3 escolhe-se quais profiles aparecem (Draw), o label set de cada um e quem e Profile1/Profile2 nas bandas; vale para os profile views criados pelo plugin, e "Aplicar o passo 3 nos profile views existentes" corrige os ja gerados (inclusive estilo e band set). Mover, girar ou esticar um frame no Model, ou editar o eixo, atualiza planta, estacas e cotas do perfil e as linhas de corte. A geracao mostra o progresso e pode ser cancelada ("Completar" termina depois).

```text
C3DLAYOUT          -> explorador de layouts
C3DLAYOUTVP        -> explorador na categoria Viewports
C3DLAYOUTPS        -> explorador na categoria Page setup
C3DLAYOUTLS        -> explorador na categoria Layer state (LSLAYOUTS faz o mesmo)
C3DLAYOUTCARIMBO   -> explorador na categoria Carimbo
C3DREPLICAR        -> copia os objetos selecionados no layout atual para as pranchas marcadas numa lista, na mesma posicao do papel ou deslocados (ponto base e destino); Substituir refaz as copias anteriores; palavra-chave Remover na selecao apaga so as copias do plugin. No painel: botao "Replicar nas pranchas" (vem com os layouts marcados)
C3DMAPACHAVE       -> [Janela/Base/Corredor/MAscara/Espessura/Area/Inserir/preVia/Mover/Gerar/Atualizar/Remover/Painel] mapa-chave automatico (Inserir/Mover = lugar proprio no layout atual, vale em prancha sem viewport; preVia = so para ver; MOVE/SCALE na base tambem valem). No painel: marque layouts, ajuste a aparencia e "Aplicar nos marcados" (aparencia por layout)
C3DPRANCHAS        -> [Painel/Atualizar/PontoPerfis] pranchas planta e perfil ao longo do eixo (frames proprios)
C3DPRANCHA         -> insere bloco de prancha (A0..A4 ou livre, com estendimentos) na origem ou no ponto clicado
C3DNORTE           -> [Tamanho/Bloco/Padrao/Girar] seta do norte no layout, girada pela viewport (Girar acerta todas); a seta pode ser um bloco seu, clicado no desenho ([Bloco], a janela "Malha, norte e escala" ou o botao verde no painel > Viewports > Norte e escala grafica)
C3DGIRARLEADERS    -> [Todos na viewport/Selecionar] gira o texto dos leaders (MLEADER e LEADER) do Model para ficar horizontal na viewport com vista girada; as setas ficam no lugar. Dentro da viewport usa ela; no papel pede um clique dentro dela (ou use a viewport/leaders ja selecionados). Na aba Model usa a vista atual. Ctrl+Z desfaz
ESCALAGRAF         -> escala grafica pela escala da viewport (ex-ESCALAGRAF_V2.LSP, mesmo fluxo)
NP                 -> [Configurar/Atualizar] numeracao de pranchas na linha de comando
RENUMERARLAYOUT    -> renomeia todas as abas, na ordem, para prefixo + numero (pergunta prefixo, algarismos e numero inicial); U desfaz
C3DPRANCHACODIGO   -> campo do carimbo com o nome da aba de cada prancha; oferece renomear as abas para o codigo (arquivo ...-PLA-R00, aba ...-PLA-001-R00)
```

## Copiar perfil (C3DCOPIARPERFIL, Perfis v1.0.0)

Copia um perfil para outro alinhamento como **perfil de layout editavel**, com PVIs e curvas verticais
(o perfil sobreposto nativo do Civil fica preso a origem e nao e editavel).

1. Clique no perfil de origem (ou na vista de perfil/alinhamento e escolha o perfil pelo numero).
2. Clique no alinhamento de destino (ou numa vista de perfil dele).
3. Estacas: `Projecao` (padrao, pelo ponto em planta; bordos, offsets e paralelos), `Estaca` (mesma
   estaca, com diferenca opcional) ou `Proporcional`. Depois, diferenca de elevacao (0 = igual) e nome.

O perfil e cortado no limite do destino; curvas cortadas viram PVI simples (avisado). `U` desfaz.

## Referencias de data shortcuts (C3DREFERENCIAS, Referencias v1.1.0)

Para quando o desenho e copiado para uma nova revisao e as referencias ficam quebradas ou duplicadas
("RUA 01" com o aviso de origem nao encontrada e "RUA 01 (1)" criada de novo).

1. Abra o desenho da revisao nova (ex. `..._SEC_R02.dwg`) e rode `C3DREFERENCIAS`.
2. Em **Desenhos de origem**, a origem antiga aparece como "Nao encontrado" (ou com a revisao velha) e,
   se existir, com a **Sugestao** do arquivo da revisao atual (`..._IMP_R00` -> `..._IMP_R02`).
   **Usar sugestao** (ou **Trocar origem...** para escolher o DWG) aponta todas as referencias dela
   para o arquivo novo. Os objetos ligados (corredores, sample lines, profile views, rotulos) continuam.
3. **Remover duplicadas** apaga as copias "(n)" que nao tem nada ligado e devolve o nome original a que
   ficou. Se as duas copias tem objetos ligados, nada e apagado e a janela diz o que esta em cada uma.

Confirma antes de mudar; `U` depois de fechar a janela desfaz a remocao. Na proxima revisao, use
**Usar sugestao** em vez de criar as referencias de novo.

## Weed de feature lines so nos pontos de elevacao (C3DWEEDFEATURES)

Copia do `WEEDFEATURES` do Civil 3D: mesmos prompts (`Select a feature line, 3d polyline or polyline or [Multiple/Partial]`),
mesma janela **Weed Vertices** (Angle, Grade, Length com o botao de medir no desenho, Close Point Removal / 3D distance,
contagem "N of M vertices will be weeded", OK / Cancel / Help), mesmo preview no desenho (triangulo = PI, circulo = ponto de
elevacao; verde fica, vermelho sai) e a mesma regra de remocao, medida no comando nativo. Os valores iniciais sao os do
comando nativo no desenho (Settings > Feature Line > Commands > WeedFeatures) e sao gravados la ao dar OK.

A unica diferenca e a caixa **Weed only elevation points**: ligada (padrao), nenhum PI e removido, so pontos de elevacao;
desligada, o resultado e o do comando nativo. `U` desfaz tudo de uma vez.

## Elevacoes da feature line pelo perfil (C3DELEVPERFIL)

Edita de uma vez a elevacao de varios pontos de uma feature line, escolhendo o trecho no profile view (o do `QUICKPROFILE` ou
qualquer outro em que ela apareca).

1. Clique no profile view (ou na feature line). A feature line que segue o alinhamento do profile view e achada sozinha; se
   houver mais de uma, o comando pede `Select a feature line`.
2. `Specify the start point or [All/Curve/Undo]` e `Specify the end point`: clique no perfil (vale o ponto de estaca mais proxima) ou
   em planta. Os pontos ficam marcados como no preview do weed (triangulo = PI, circulo = ponto de elevacao); em vermelho, o trecho.
3. `Specify option [Grade/Elevation/Raise/Flatten/Surface/Profile/eXit]`:
   - `Grade`: igual ao Set Grade/Slope Between Points (elevacao do inicio; depois rampa em %, `Slope`, `Elevation` ou `Difference`
     do fim; os pontos do meio sao interpolados);
   - `Elevation`: todos os pontos do trecho na mesma elevacao;
   - `Raise`: sobe ou desce o trecho por uma diferenca;
   - `Flatten`: elevacao constante (a do ponto inicial) ou rampa constante entre as duas pontas;
   - `Surface`: elevacoes tiradas da superficie;
   - `Profile`: o greide de referencia desenhado no mesmo profile view comanda o trecho. Escolha o perfil (se houver so um
     perfil de layout, ele ja vem como padrao), informe a declividade em % da referencia ate a feature line e a distancia
     horizontal entre as duas (ex. -3% a 3,50 m = 0,105 m abaixo), ou `Difference` para digitar a diferenca de elevacao
     (Enter mantem a diferenca atual no ponto inicial). Cada ponto do trecho fica com a elevacao da referencia na mesma
     estaca mais essa diferenca: o bordo fica paralelo ao greide, com declividade constante.
4. `Curve` (no primeiro prompt) faz a concordancia vertical: clique os dois pontos da primeira tangente e os dois da segunda
   (pontos da feature line, no perfil). O encontro das tangentes e o PIV. Informe o intervalo dos pontos de elevacao novos
   na curva (padrao 1 m; 0 = nenhum) e puxe o cursor: a distancia ate o PIV e a metade do comprimento da curva (parabola
   simetrica) e a previa em amarelo mostra ao vivo como a linha fica. Clique para aplicar, ou `Length` para digitar o
   comprimento. Os pontos entre os extremos das tangentes vao para tangente + curva + tangente e a curva ganha os pontos
   novos (inclusive no inicio e no fim dela). A curva nao passa dos extremos das tangentes.

O comando volta para o ponto inicial para editar outro trecho; Enter encerra. `Undo` desfaz a ultima edicao dentro do comando
e `U`, depois, desfaz tudo.

## Utilitarios e LISPs (C3DLISP, LispTools v1.3.0, Utilitarios v1.14.2)

`Modules/Utilitarios`: rotinas que eram LISP e foram convertidas para C#, com o mesmo comando (ALLTORGB, TLEN, JOBECOUNT, SMARTHATCH, LSLAYOUTS, MOFF/MOFFSET, SEPARA_CURVAS_RAIO, KB/PP), mais o `C3DOBJLAYERS` (copia so a aba Object Layers das Drawing Settings de outro DWG/DWT) o `C3DORDEMDESENHO` (copia a ordem de desenho de outro DWG/DWT, por layer ou por objeto, ou do Model/de um layout do proprio desenho para os layouts; no C3DLAYOUT vai para os layouts marcados) e o `C3DCOPIARLAYERS` (importa as propriedades globais das layers de outro DWG/DWT; numa janela, cada xref deste desenho escolhe de qual xref da origem vem a formatacao: o mesmo arquivo e sugerido, e xrefs de arquivos diferentes servem quando as layers tem o mesmo nome) e o `C3DUNIRHACHURAS` (remonta o contorno original de hachuras picadas, como as filled regions exportadas do Revit, e as troca por uma hachura associativa; geometria em `Utilitarios/Contorno`, testes em `tests/Contorno.Tests`). O `C3DBYBLOCK` passa o conteudo de blocos (inclusive os blocos de dentro, em todos os niveis) para ByBlock: numa janela escolhe-se quais propriedades (cor, tipo de linha, espessura, transparencia, estilo de plotagem), a layer (manter, 0 ou uma layer unica) e se os blocos de dentro sao explodidos; muda a definicao, entao todas as insercoes acompanham, e um UNDO desfaz. As maiores (QHPE, JPLUS, MAPACHAVE...) continuam como LISP embutida ate serem convertidas.

`C3DLISP` mostra tudo numa lista: icone, nome, comando e descricao; duplo clique executa.

### LISPs embutidas

Modulo em `Modules/LispTools`. As LISPs de `Modules/LispTools/Lisp` vao dentro da DLL (EmbeddedResource). Ao carregar o plugin elas sao gravadas em `%LOCALAPPDATA%\Civil3D2026Plugin\Lisp` e, em cada desenho, os comandos sao registrados com o `autoload` do AutoCAD: cada rotina so e carregada no primeiro uso do comando (rotinas que executam codigo ao carregar, como o NP, nao mexem em desenhos onde nao foram usadas). Arquivos compilados (VLX/FAS) sao carregados inteiros. A pasta e incluida em TRUSTEDPATHS para o SECURELOAD nao pedir confirmacao a cada arquivo.

```text
C3DLISP          -> lista de ferramentas (nativas e LISPs) com icone; duplo clique executa
C3DLISPLIST      -> a mesma lista na linha de comando
C3DLISPCARREGAR  -> regrava as LISPs e registra os comandos de novo no desenho atual
```

Para incluir uma LISP: copie o arquivo para `Modules/LispTools/Lisp`, coloque o cabecalho `;;@` (veja o README da pasta) e recompile. A lista, a arvore do C3DHELP e o carregamento se atualizam sozinhos.

## Base oficial de desenvolvimento

A partir da v2.8.0, use esta estrutura como base para todas as novas alteracoes.

Nao crie agrupamentos internos com nomes de tipos Autodesk (por exemplo `Modules.Corridor`).
O agrupamento de ferramentas de corredor e `Modules/CorridorTools`.

Antes de entregar/compilar uma atualizacao, execute `tools/ValidateProject.ps1`.

A DLL de saida continua centralizada em:

```text
NETLOAD\Civil3D2026Plugin.dll
```
