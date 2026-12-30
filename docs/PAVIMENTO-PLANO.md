# PAVIMENTO — painel de solução de pavimentação por faixas (plano)

Escrito em 19/12/2026, a partir da discussão com o Heyvid (thread "Criar painel de pavimentação por
faixas"). **Nada foi implementado ainda.** Ele pediu para fechar a modelagem antes de qualquer código;
este arquivo é o registro do que ficou decidido e do que ainda está em aberto. Atualize aqui antes de
mudar de rumo.

Siga `CLAUDE.md` e `docs/DEVELOPMENT.md` (§2 comandos, §8 painel, §8.1 janelas). Módulo sugerido:
`Modules/Pavimento`, comando `C3DPAVIMENTO` (nome ainda não confirmado por ele).

## 1. Objetivo

Delimitar, numa via já modelada, **as áreas de cada solução de pavimentação**: por faixa de rodagem,
por trecho de estaqueamento e por tipo de tratamento. A delimitação é a parte difícil e é a prioridade
da primeira entrega. Desenhos, relatórios, quantitativos e sólidos saem depois, dos mesmos dados.

Exemplo real usado na discussão: BRT Amazonas, Av. Waldyr Soeiro (nota de serviço em Excel e pranchas
`VR742-PB-SL15-PAV-PLA-001..010`). A nota tem as colunas Faixa, Estaca inicial, Estaca final, Extensão,
Solução, Descrição, Pista/posição, Início (m), Fim (m), Segmento(s); soluções A, B, Tipo 1, Tipo 2, D e
PED; e "implantação" que prevalece sobre a solução da faixa em alguns trechos.

## 2. De onde vêm os dados (decisões do Heyvid)

| Dado | Origem | Observação |
|---|---|---|
| Via | Corridor já modelado, com superfície de topo | No uso real chega por **data shortcut** no desenho de pavimentação. Só leitura: o plugin nunca altera nem reconstrói o Corridor. |
| Referência de estacas | Alignment **do centro** da via | Existem também os Alignments de cada pista; usa-se o central para uniformizar. |
| Limite externo da faixa | Feature line do Corridor, point code da **interface pavimento/sarjeta** | `GUIA` (perfil Brasil) = `Flange` (Metric), ver §7.2. É **sempre** o limite externo, em qualquer solução. |
| Limite externo por polyline (opcional) | Layers "Bordo do pavimento" da Configuração, do desenho ou de xref | Desde a 2.206.0. Valem junto com as Feature lines; entram só os pedaços ao longo da via (a polyline pode dobrar a esquina). Sem Corridor: ver a parte 2. |
| Correcao manual | Layers `PAV-DIVISA` (divisa obrigatoria) e `PAV-BORDO` (bordo) do proprio desenho, lidos sempre | Desde a 2.209.0 (`C3DPAVDIVISA`). A divisa manual nao passa pela divisa minima nem pela folga do bordo e tira a automatica que estiver a menos de 0,6 m. |
| Bordo de projeto (para comparar com o existente) | Feature line de point code **Flowline** | No corredor lido chama-se `Flowline_Gutter`. |
| Bordo existente | Layer do **xref do cadastro** (linha vermelha tracejada) | Na Waldyr: `TOP_SARJETA`. |
| Divisas de faixa | Polilinhas do **xref da sinalização** | Na Waldyr: `LMS`, `LCO`, `sinC-SH_MFP(0.20)`. **Desconsiderar `LBO`.** |

**Nada de nome fixo no código.** Point codes e layers mudam de projeto para projeto (e de versão para
versão do mesmo corredor): o painel deixa escolher e guarda a escolha no desenho.

Só a **via principal**. Ruas transversais e acessos são curtos: entram como área à parte ou unidos à
faixa adjacente (ver §4.3).

## 3. Ideia central: estaca e afastamento

Tudo é projetado sobre o Alignment de referência. Cada linha (bordo, divisa de faixa, bordo existente)
vira uma função "na estaca X, afastamento Y do eixo". A faixa é o espaço entre duas dessas funções.
Uma descontinuidade deixa de ser um problema de join em planta e vira **um vão de estacas sem dado**,
que se detecta, mede, fecha por regra ou lista para o usuário decidir.

**Limite dessa ideia (medido na Waldyr):** em esquinas, pontas de canteiro e ilhas a mesma linha cruza a
mesma estaca duas ou mais vezes (baselines SARJETA 02, 08, 10, 15, 16, 17). Ali a função estaca→afastamento
não vale: a lógica precisa de **polígonos em planta**. A função serve para a pista corrida e para as divisas.

A área real de cada trecho é calculada no polígono em planta (não em largura × extensão). A extensão é
medida no eixo de referência.

## 4. Regras de delimitação

### 4.1 Bordo (feature lines do Corridor)

- Juntar todas as feature lines do código escolhido, de todas as baselines e Regions, num bordo por lado
  (bordo externo e bordo do canteiro central, em cada pista).
- Vão até a **tolerância de 1 m** (ajustável): fecha sozinho, ligando as pontas.
- Sobreposição entre Regions: vale a Region dona da estaca.
- Vão maior: vai para a **lista de pendências** do painel (com zoom). O usuário escolhe: ligar reto,
  seguir outra linha que ele clica, ou "sem bordo aqui".
- **Reta falsa do Civil:** onde a pista fica sem Region (cruzamentos), a feature line do Civil liga as
  duas pontas com uma reta, sem avisar. O plugin tem de reconhecer (trecho sem Region na baseline) e
  cortar essa reta, tratando o trecho como vão de cruzamento.

### 4.2 Divisas de faixa (sinalização)

- O usuário escolhe os layers (ou clica as linhas). Uma mesma divisa troca de layer no caminho, então a
  divisa é montada por continuidade em estaca/afastamento, não por layer.
- No cruzamento e nas travessias de pedestre a pintura some: o plugin **liga seguindo o Alignment**
  (interpola o afastamento entre a ponta de antes e a de depois) e o usuário confirma na lista. Aqui a
  tolerância de 1 m não serve: os vãos típicos são de 7 m e chegam a dezenas de metros.
- **No cruzamento as faixas da via principal atravessam direto.**
- **Numeração das faixas:** o plugin sugere da esquerda para a direita no sentido crescente das estacas
  (como na nota: 1 = PE ônibus, 2 = PE geral, 3 = PD geral, 4 = PD ônibus) e o usuário confirma ou
  renomeia. Faixa que nasce ou morre no meio (faixa adicional, taper) é decisão dele.

### 4.3 Entradas de rua transversal ("limpa-rodas") e esquinas

"Limpa-rodas" = entradas das ruas transversais (as modeladas com as baselines SARJETA). Duas opções,
escolhidas caso a caso:

- **área à parte**, com solução própria; ou
- **unida à faixa adjacente** (a faixa de bordo "engole" a área).

Na esquina com aumento de raio de concordância, o correto é **unir à faixa**.

### 4.4 Ilhas

A delimitação vale para toda a geometria, **inclusive ilhas**: o que está dentro de um bordo fechado
(canteiro, ilha de canalização) não é pavimento e fica fora das áreas. *(Confirmar com ele o que mais
entra em "ilhas".)*

### 4.5 Área de implantação (pavimento novo)

Compara-se o bordo de **projeto** (Flowline) com o bordo **existente** (cadastro), com sinal:

- Só conta quando o projeto fica **para fora** do existente (alargamento). Estreitamento não é implantação.
- **Tolerância de afastamento** (ajustável; ele citou 45 cm): até ela, não é implantação.
- Acima dela é implantação, e a área **não é só a fatia entre as duas linhas**: pega a faixa inteira
  naquele trecho, da linha de divisão de fluxos até a interface pavimento/sarjeta. Se o alargamento
  alcançar mais de uma faixa, todas as tocadas acima da tolerância viram implantação.
- **Início e fim do trecho:** onde as linhas **começam a se abrir**, não onde passam do limite. A partir
  do ponto que passa da tolerância, recuar até o afastamento cair abaixo da abertura mínima (10 cm),
  limitado a **20 m (uma estaca)**. O mesmo no fim.
- **Trecho curto** (menos de ~5 m acima da tolerância): não vira implantação sozinho, vai para a lista
  de pendências.
- Vale também do lado do **canteiro central**.
- A implantação **prevalece** sobre a solução da faixa (como na nota).

### 4.6 Áreas pontuais (PED e semelhantes)

Trechos curtos que prevalecem sobre a faixa (ex.: parada de ônibus em concreto, 20 m). Entrada de duas
formas, como no Civil: **digitar as estacas** ou **botão ao lado do campo para clicar início e fim no
desenho**.

## 5. Solução, segmento e trecho

- **Solução:** nome, descrição, cor e hachura; e as **camadas** (o que remove, o que recompõe, material
  e espessura). As camadas servem para quantitativo e, mais adiante, para extrudar sólidos a partir da
  superfície de topo, com property sets. Isso é etapa futura, mas o cadastro já nasce preparado.
- **Segmento homogêneo** (PE-01, PD-03...): por pista, com os dados de FWD (DC, D/Dadm). O painel guarda.
- **Trecho:** faixa + estaca inicial + estaca final + solução (+ segmento). É a linha da nota de serviço.

## 6. Interação (prioridade da primeira entrega)

Delimitar a área de uma solução **com prévia ao vivo**: o usuário marca o primeiro ponto e, enquanto
move o cursor para o segundo, o plugin puxa o estaqueamento e mostra a área fechando na tela (faixa,
bordo, ilhas e implantação já resolvidos). Toda ação em lote pede confirmação e tem como desfazer.

## 7. O que o levantamento da Waldyr Soeiro mostrou (19/12/2026)

Leitura sem tela, em cópia, do geométrico salvo em 10/12 (`PB_OFICINA_WALDYR_SOEIRO_KM_01_R00_V01.dwg`).
Relatório, CSV e JSON em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento` (comece por
`waldyr-diagnostico.md`).

- **Bordo:** entre Regions vizinhas o vão é zero; nos 22 encontros pista × esquina o maior é 0,745 m
  (`Flange`) / 0,807 m (`Flowline_Gutter`): **1 m fecha todos**. Sobram 20 pontas abertas de 5 a 9 m
  (bocas de rua). Trechos sem Region nos cruzamentos: LD 272–362 m e 566–620 m; LE 305–343 m e
  584–626 m (reta falsa, §4.1).
- **Códigos (corrigido no §7.2: era só o nome traduzido pelo perfil):** na primeira leitura parecia que no corredor salvo em 10/12 não existia `BORDO_PAVIMENTO1`; a interface pavimento/sarjeta
  é o `Flange`, a 0,50 m do `Flowline_Gutter`. O Heyvid vê `BORDO_PAVIMENTO1` na subassembly `PAV_DIR`
  v0.3 do desenho aberto (não salvo).
- **Sinalização:** polilinhas contínuas com Linetype. 8 vãos no LD (maior 12,8 m) e 10 no LE (maior
  36,7 m); típico 7 m.
- **Cadastro:** `TOP_SARJETA` tem 266 polilinhas, a ~5 cm da `TOP_MF-EXISTENTE`, e cobre a avenida
  toda (medido até 95+0, fim do corredor KM 02; a primeira leitura pegou só 22 e parou em 59+0 por engano). Fora das áreas de obra, projeto e existente coincidem (87 a 90% das estacas dentro
  de 5 cm).
- **Implantação × nota de serviço:** com limite fixo de 0,45 m as Faixas 4 e 2 começariam 11 a 14 m
  antes do que a nota diz (na nota o afastamento no início é ~1,0 a 1,3 m). Entre 30+0 e 30+13 o
  canteiro é removido e não há Flowline para medir, mas é implantação.
  Trechos com mais de 5 m que a regra acha (abertura contada a partir de 5 cm; começa a abrir / passa de
  45 cm / termina): LE externo 26+13,30 / 27+4,40 / 29+14,30 (esquina); canteiro LD 26+13,60 / 27+4,50 /
  30+0,20 (canteiro abre); canteiro LE 31+18,70 / 32+4,80 / 33+16,00; canteiro LD 33+10,90 / 33+18,50 /
  35+8,30; canteiro LD 50+3,90 / 50+11,70 / 51+16,70. Maior distância entre a primeira abertura e os
  45 cm: 11,1 m. Os dois trechos da Faixa 1 na estaca 28 (esquina) têm 3 a 5 m e estão na nota: o mínimo
  de 5 m não deve valer em esquina. Sugestão do levantamento: decidir
  por **área** (dentro do bordo de projeto e fora do existente), não só por afastamento. **Em aberto.**
- **Data shortcut:** as feature lines lidas pela referência são idênticas às da origem (613 no KM 02).
  A referência **não traz a superfície de topo nem o Assembly**; a superfície precisa do data shortcut
  dela. Ler o Corridor direto do DWG de origem (banco lateral, só leitura) também funciona, ~1 min,
  testado só sem tela.
- **Desenho de pavimentação R02:** o Corridor KM 01 dele é uma cópia antiga (não é data shortcut) e a
  sinalização nova (15/12) está inserida ~5 km ao lado.

## 7.1 Mudança de rumo (19/12/2026, 11h18): delimitação manual, sem detecção automática

O Heyvid simplificou: **o plugin não precisa achar a implantação sozinho.** A regra de 45 cm / recuo /
comprimento mínimo do §4.5 deixa de ser detecção automática (no máximo vira um aviso visual, a confirmar).
O fluxo é:

1. O usuário escolhe a solução (inclusive "Implantação", que é uma função como as outras).
2. **Escolhe a faixa clicando nela:** os números das faixas aparecem no desenho, legíveis na vista em que
   ele está; ao passar o cursor, o número da faixa dá highlight; ele clica.
3. Define **início e fim de forma linear** (estaca digitada ou clicada), com a prévia ao vivo.
4. **O plugin resolve toda a geometria complicada** para fechar o perímetro e a área: divisas, bordo do
   pavimento, bordo existente, canteiros e ilhas de canalização (ficam fora), entradas de rua.

Outros esclarecimentos dele:
- A feature line do bordo compõe **todo o corredor**, inclusive onde o canteiro é aberto (30+0 a 30+13).
- A estaca 59 é só uma interseção (descontinuidade entre quadras); o cadastro do resto da via fica em
  outro arquivo, e ele trabalha em arquivos separados.
- `PAV_ESQ` e `PAV_DIR` usam as mesmas subassemblies (`LANE_BRT_v0.3_SAIDAS.pkt` e `MFSARJETA_v1.27.pkt`).
- **O nome do point code muda conforme o Civil** (Civil 3D Brasil × Civil 3D Metric). O `LANE_BRT` usa os
  códigos padrão (`ETW`, `Pave1`...), que o Civil traduz pelo arquivo de códigos do perfil: o
  `ETW_Pave1` lido no arquivo salvo e o `BORDO_PAVIMENTO1` que ele vê na tela são, muito provavelmente,
  o mesmo ponto com nome traduzido (a confirmar). O painel deve guardar **uma lista de nomes
  equivalentes** para cada papel (bordo do pavimento, flowline) e nunca depender de um nome só.

## 7.2 Fechamento da modelagem (19/12/2026, 11h30)

- **Nomes de point code por perfil do Civil** (mesmo ponto, nome traduzido; confirmado abrindo a mesma
  cópia nos dois perfis): Metric `ETW_Pave1` = Brasil `BORDO_PAVIMENTO1`; `Flange` = `GUIA`;
  `Flowline_Gutter` = `FLUXO_SARJETA`; `Back_Curb` = `FIM_GUIA`. O painel aceita os dois nomes de cada
  papel. (O MFREBAIXO tem um cálculo reserva que procura `Flowline_Gutter`/`Back_Curb` só em inglês:
  corrigir junto, com o aval dele.)
- **Limite do pavimento = `GUIA`/`Flange`** (ponto da subassembly do meio-fio) em todo o Corridor. Na pista
  coincide com o `BORDO_PAVIMENTO1`/`ETW_Pave1` (ponto da subassembly do pavimento); em esquinas e pontas
  de canteiro o `BORDO_PAVIMENTO1` cai no meio da pista, por isso não serve como limite.
- **Implantação, limite interno:** duas opções. (a) a faixa inteira, da divisa até o limite do pavimento;
  (b) só a fatia nova, usando o **bordo existente** (cadastro) como limite interno, por exemplo no aumento
  de raio de uma esquina.
- **Sem aviso dos 45 cm.** Nenhuma detecção nem pintura automática de implantação.
- **Numeração na tela:** os números são os definitivos da faixa (os da nota), desenhados sempre em pé e
  legíveis na vista atual, mesmo girada.
- **Abertura de canteiro e esquinas (limpa-rodas):** as linhas do canteiro param numa ponta e recomeçam na
  outra. Duas opções, caso a caso: **ligar as duas pontas no começo da esquina** (isola a região do
  limpa-rodas, que vira área à parte) ou **abranger o limpa-rodas** (a faixa engole a área).

## 7.3 Como ficou no codigo (etapa 1, plugin 2.186.0)

- **Pavimento P** = uniao (Clipper2) dos quadros do link de topo (`Pave1`/`PAVIMENTO1`) entre secoes vizinhas de cada Region. Nao depende de emendar feature lines; fecha frestas de ate 15 cm.
- **Cadeias**: linhas longitudinais em estaca/afastamento. Bordo = feature line `Flange`/`GUIA` (curvas de esquina saem sozinhas por nao serem longitudinais); divisa = polilinhas dos layers escolhidos nos xrefs. Pedacos sao emendados; o vao fica anotado (pendencia acima da tolerancia).
- No vao do **bordo** (boca de rua, abertura de canteiro, cruzamento sem Region) ele atravessa **paralelo a divisa vizinha** (largura da faixa interpolada), nao em reta pelo eixo: na Waldyr a faixa 4 continua com 3 m na frente das bocas de rua.
- Linha pintada a menos da largura minima de faixa do bordo (linha de continuidade, bordo em outro layer) nao divide faixa. Divisa com menos de 15 m tambem nao. Bordo que acaba e continua como linha pintada vira uma linha so.
- **Faixa** = tira entre duas cadeias vizinhas com pavimento. Tiras seguidas que dividem uma linha sao a mesma faixa (sequencia). Sequencias longas sao numeradas da esquerda para a direita; as curtas (conversao, baia) recebem os numeros seguintes. O usuario troca qualquer numero.
- **Area a parte** = P menos as faixas (boca de rua, abertura de canteiro, esquina, rotatoria). Solucao propria ou unida a uma faixa.
- **So a parte nova**: a regiao e cortada pelas linhas do bordo existente; fica o que nao encosta no lado de dentro.
- Conferido com a geometria real do KM 01 (teste `WaldyrTests`): faixas 1 a 4 continuas da estaca 3+1 a 35+10, adicionais 5 (conversao a esquerda, 16+1 a 19+15), 6 (baia, 18+2 a 20+1) e 7 (28+7 a 30+5), 7 areas a parte, faixas + areas = 99,97% do pavimento.

## 7.4 Painel no padrao do Viario (plugin 2.187.0, Pavimento 0.2.0)

Pedidos do Heyvid em 19/12/2026 (tarde), depois do primeiro teste na tela ("funcionou bem legal"):

- Painel no molde do Viario (DEVELOPMENT §8): categorias, barra de icones, **visor** (`PavimentoVisor.cs`: planta ou via retificada, faixas numeradas, areas, trechos na cor da solucao, estaqueamento, escala), lista, status. Dialogos em Windows Forms (`PavimentoDialogos.cs`).
- **Legenda** das solucoes no proprio visor. Clique no nome = solucao corrente; clique no quadro = janela de cor do AutoCAD.
- **A cor da solucao e a cor do layer dela** (`PAV-SOL-<solucao>`), Index Color ou True Color; hachuras ByLayer. `PavSolucao.Rgb` guarda o True Color; `PavDados.Versao` 2 = hachuras ByLayer (desenho antigo e convertido ao abrir o painel). O painel le a cor do layer a cada recarga, entao mudar no Layer Properties tambem vale.
- **Highlight** no desenho (transiente, `PavimentoDestaque.cs`): cursor em amarelo, selecao em ciano.
- Menu do botao direito nas linhas e nos objetos do visor; `C3DPAVSELECIONAR` (selecionar em planta); novo trecho direto na faixa/area marcada (`PavimentoCommands.AlvoTrecho`).
- Tudo "o maximo interativo e tecnico possivel", sem texto solto e sem nomes estranhos: limite **Alargamento** (antes "Do bordo existente"), **Area** (antes "area a parte"), numeros das faixas em Arial.
- Solucoes iniciais = as da nota de servico da Waldyr, com descricao.
- O visor so depende da logica pura: `tests/Pavimento.Visor.Foto` grava PNGs dele fora do Civil.

## 8. Em aberto

1. Nome do comando e do módulo (sugestão: `C3DPAVIMENTO`, módulo Pavimento).
2. A leitura do Corridor por data shortcut e a leitura direta do DWG de origem só foram testadas sem
   tela; a superfície de topo por data shortcut não foi testada.

## 9. Ordem de trabalho proposta

1. Lógica pura (sem tipos da Autodesk) em `Modules/Pavimento/Calc` + `tests/Pavimento.Calc.Tests`:
   projeção estaca/afastamento, junção com tolerância, vãos, numeração, regra de implantação, polígonos.
   Roda na nuvem.
2. Leitura do desenho: Corridor por data shortcut, xrefs (com a transformação do xref), Alignment.
3. Painel (padrão do Viário): faixas, pendências, soluções, trechos; prévia ao vivo no desenho.
4. Saídas: hachura em planta por solução, nota de serviço em Excel no formato dele.
5. Depois: diagrama unifilar das pranchas, quantitativos, sólidos extrudados, property sets.

## 7.5 Diagrama linear e sarjeta existente (plugin 2.188.0, Pavimento 0.3.0)

Decisoes do Heyvid em 19/12/2026 (tarde), depois das fotos do visor da 2.187.0.

- **Sarjeta existente no Alargamento.** "De fato": a sarjeta existente e demolida e vira pavimento, entao entra na area de
  Implantacao. O cadastro tem o contorno do conjunto meio-fio + sarjeta no layer `TOP_BORDO`; a `TOP_SARJETA` (bordo
  existente) corre por dentro dele. Medido no cadastro da Waldyr: sarjeta existente de 0,30 a 0,37 m (mediana), nunca 0,50.
  Regra no codigo (`ModeloPavimento.Fatia`): o bordo existente corta a regiao; do lado de dentro, o contorno `TOP_BORDO`
  corta de novo, e o pedaco colado no bordo existente (largura media ate 0,70 m) e a sarjeta: entra. Nos canteiros ha uma
  segunda linha `TOP_BORDO` a 0,50 m da primeira, ja na pista: nao e colada no bordo existente, fica fora. Sem contorno no
  trecho, vale a largura da Configuracao ("pode ser um campo atribuido"), padrao 0,35 m. Fiapos com menos de 10 cm saem.
  Faixa 1, 27+15,40 a 29+04,00: 22,8 m2 sem a sarjeta; 33,1 m2 medidos com o `TOP_BORDO`; 33,2 m2 com a largura 0,35.
- **Diagrama linear** abaixo da planta, "com highlight in live, interativo", botao direito com informacao e opcoes, e opcao
  de ocultar o diagrama ou a planta. Feito como um segundo `PavimentoVisor` (modo retificado) sobre os mesmos objetos; no
  diagrama a escala vertical e independente da horizontal.
- **Lineweight e Hatch pattern** da solucao trocados na legenda, como a cor. O Lineweight e do layer.
- Ficou para depois, com o aval dele ("sim, faca depois"): abas de propriedades do item, filtro por coluna e caixas de marcar
  na lista.

## 7.6 Planilha, diagrama das pranchas e acertos do teste em tela (plugin 2.189.0, Pavimento 0.4.0)

Pedidos do Heyvid em 19/12/2026, das 15:07 as 15:53, testando a 2.188.0 no VR742-PB-SL15-PAV-PLA-001-R00.

- **Planilha** ("aba com planilha de excel, com formula ja, para o calculo dos volumes, estacas, areas"). `Calc/NotaServico`
  monta a nota (uma linha por trecho) e as quantidades por camada; `Calc/NotaXlsx` grava o .xlsx com formulas, sem biblioteca
  de fora. Volume = area x espessura da camada; as camadas ficam na solucao (`PavSolucao.Camadas`) e as iniciais saem da
  descricao da nota de referencia (o Heyvid ajusta).
- **Diagrama linear** ("e outra coisa, e parecido com o que uma antiga lisp nossa fazia"). Referencia: LISP DIAGLIN e as
  pranchas PAV-PLA (linhas ESTACAS, SEGMENTOS PD/PE, CORTE PD/PE, IGG/IRI, SONDAGENS, SOLUCAO SUGERIDA PD/PE, ESTACAS).
  Nesta versao: linhas com titulo a esquerda, reguas de estacas em cima e embaixo e as barras da solucao, uma linha por FAIXA
  (leitura minha; nas pranchas e por pista). Segmentos, corte, IGG/IRI, sondagens e o diagrama desenhado no DWG ficam para as
  etapas seguintes.
- **Ligacoes de continuidade das faixas**: mesmo estilo das divisas, tracejadas ("para nao se destacar tanto").
- **Esquina com raio aumentado.** A area unida a faixa era cortada pelo bordo existente e os pedacos eram classificados pelas
  sementes da faixa, que nao servem para a area. Agora (`FatiaNovaArea`): existente = o que esta dentro do pavimento
  existente junto da area (uniao da area com as faixas vizinhas, cortada pelo bordo existente, do lado das divisas); o resto
  e parte nova. A sarjeta existente so entra onde encosta numa parte nova; parte nova com menos de 10 cm de largura
  (`AlargamentoMin`) sai. Faixa sem alargamento da 0.
- **Dente na troca de meio-fio** (PED da faixa 1, 11+06,89 a 12+05,88). Na primeira secao de uma Region os links do topo do
  pavimento vem em ordem trocada e os quadrilateros cruzavam: `SecaoLinks.Casar` casa pelo mais proximo. Alem disso
  `FecharDentes` fecha fendas transversais de ate `DenteMax` (1 m) no pavimento unido.
- **Linhas de ponta** ("so no inicio e fim eu acho"): `ModeloPavimento.Pontas` da as arestas do contorno nas estacas de
  inicio e fim; viram `Line` no layer da solucao, com o mesmo XData da hachura.
- **Desempenho e foco.** Visor em duas camadas (fundo e realce); bordo existente (83 mil vertices no arquivo dele, 113 a
  139 ms por pintura) em blocos de 80 m com versao leve; realce no desenho com atraso de 45 ms e `Editor.UpdateScreen()`
  (sem isso o transiente so aparecia depois de clicar no Civil). Menu do botao direito ativa a janela antes de abrir.
- **Transparencia do bordo existente** no visor (Exibir e legenda), gravada em `%APPDATA%\Civil3D2026Plugin\pavimento_visor.txt`.
- **Proxima versao (2.190.0):** PED lancado com as juntas e cotado ("pavimento rigido"), pelas pranchas e pela LISP PED
  (placas de 5,00 m, layers PAV_PED_CONCRETO_ARMADO, PAV_PED_JUNTAS, PAV_PED_COTAS).

## 7.7 Alargamento prevalece sobre a faixa inteira (plugin 2.189.1, Pavimento 0.4.1)

- Exemplo do Heyvid (19/12/2026, 16:16, "regioes de aumento de raio tambem, como devem funcionar, apenas exemplificando"):
  uma solucao de implantacao cobrindo a cunha de cada esquina com raio aumentado e a tira de alargamento junto do canteiro;
  a solucao da faixa para onde comeca o alargamento; a rua existente entre as cunhas fica sem hachura.
- Regra no codigo (`PavSessao.RegiaoDoTrecho`, `ModeloPavimento.Menos`): do trecho de limite "Faixa inteira" sai o que os
  trechos de limite "Alargamento" cobrem nas mesmas estacas (leitura minha do desenho dele e da nota de servico de
  referencia, em que "implantacao" prevalece sobre a faixa). `PavSessao.Dependentes` da os trechos a redesenhar quando um
  Alargamento e criado, alterado ou apagado.
- A parte nova (`FatiaNovaFaixa`, `FatiaNovaArea`) e calculada uma vez para a faixa ou area inteira e cortada depois pelas
  estacas: cortar o trecho em qualquer ponto nao muda a soma (achado do notebook na 2.189.0).
- Canto em que o bordo novo quase coincide com o existente e o asfalto so toma o lugar da sarjeta antiga (canto esquerdo da
  area A5 no VR742-PLA-001: 0,10 m2 alem do bordo existente, cerca de 1,3 m2 sobre a sarjeta). Decisao do Heyvid (cartao,
  19/12/2026 16:21): **contar nas esquinas**. Plugin 2.189.2: na area de esquina (`FatiaNovaArea`, e na faixa com a area
  unida) o pedaco de sarjeta existente do contorno `TOP_BORDO` coberto pelo pavimento novo conta sozinho a partir de 0,5 m2
  (`OpcoesModelo.SarjetaSozinhaMin`). Ao longo da via nao muda; a largura fixa da Configuracao nao conta sozinha.
- Plugin 2.189.3: a sarjeta so conta sozinha em CURVA de esquina (`OpcoesModelo.RaioMaxEsquina` = 30 m, raio estimado do
  pedaco por `ModeloPavimento.RaioDaTira`). Motivo: na 2.189.2 a regra pegou 5,9 m2 na borda reta do canteiro triangular
  da area A2, onde o bordo novo coincide com o existente e nao ha aumento de raio (leitura minha do pedido: "regioes de
  aumento de raio"; o Heyvid foi avisado na thread).
- Plugin 2.189.4: pedido do Heyvid (19/12/2026 16:49, "vao da sarjeta, se repete em mais casos"): entre o Alargamento e a faixa
  vizinha nao fica tira sem solucao. A tira existente de ate 0,50 m que encosta nas duas entra na parte nova
  (`OpcoesModelo.VaoAteFaixaVizinha`, `ModeloPavimento.FecharVao`), e a sarjeta do lado da divisa deixou de ser descartada em
  faixa estreita. O limite de 0,50 m e escolha minha (sarjeta de 0,30 a 0,35 m mais a sobra de asfalto medida, 0,05 a 0,31 m).
- Plugin 2.189.5: segunda imagem do mesmo pedido (boca da rua lateral abaixo da faixa 4). No vao do bordo a ligacao era
  paralela a divisa vizinha e passava 18 cm aquem da linha branca de continuidade; a tira entre a faixa e a linha ficava na
  area da boca, sem hachura. Agora, em cada estaca do vao, a borda da faixa segue a linha desenhada mais proxima a ate 0,60 m
  da ligacao (`OpcoesModelo.ColarNaLinha`, `ModeloPavimento.AjustarVaosDasGuias`): divisa pintada (continuidade) ou pedaco
  longitudinal de bordo descartado pela `FracaoLongitudinalMin` (polilinha que vira a esquina; `CadeiaBuilder.Montar` devolve
  esses pedacos em `soltas`). Vao da propria linha (ligado pelo eixo) nao vale. O limite de 0,60 m e escolha minha (igual a
  tolerancia de emenda das divisas; linha de faixa de verdade fica a mais de 1,80 m do bordo).
- Plugin 2.190.0, borda sem dente: achado do notebook no teste da 2.189.5. Seguir a linha so pela distancia (0,60 m) fazia a
  faixa acompanhar o rabo da curva do meio-fio e voltar de uma vez. Agora, por linha, vale o intervalo seguido de estacas dentro
  da tolerancia, aparado nas duas pontas enquanto a distancia a ligacao varia mais de 0,10 m/m (`ColarDesvioMax`), com pelo
  menos 1 m; no meio do intervalo nao ha corte (a borda nao fica indo e voltando). Buraco de ate 1,5 m entre duas linhas e
  ligado direto. Fica um degrau de verdade na ponta do canteiro (o flanco da ilha comeca 0,6 m para dentro da ligacao).

## 7.8 PED com juntas e cotas (plugin 2.190.0, Pavimento 0.5.0)

Pedido do Heyvid em 19/12/2026 (15:42): o PED "ja tem que ser lancado com as juntas de dilatacao ... ate cotado", "como estava
naqueles projetos" (pranchas PAV-PLA, geradas pela LISP LOTE_PED do escritorio).

- Referencia (LISP): modulo de 20 m = 4 placas de 5,00 x 3,20 m; contorno e juntas no layer PAV_PED_JUNTAS, cotas em
  PAV_PED_COTAS; linha de cota a 0,55 m por fora, linhas de chamada de 0,35 a 0,75 m, texto de 0,30 m; cota da largura 0,60 m
  antes do inicio; etiquetas em circulo de raio 0,32 m: II (transversal de retracao serrada, com barras de transferencia) nas
  juntas internas, V (transversal de construcao) nas pontas, IV (longitudinal de construcao) nos bordos.
- Leituras minhas, a confirmar com ele: (1) trecho que nao e multiplo de 5 m (o PED dele tem 19,00 m) = placas IGUAIS, no
  numero mais proximo de comprimento/placa (19 m = 4 x 4,75); (2) layers por solucao (`<layer da solucao>-JUNTAS` e `-COTAS`,
  cor 7), em vez dos nomes fixos da LISP; (3) "Placa (m)" e campo da solucao (qualquer solucao pode ter placas), com 5 m no PED;
  (4) lado das cotas = lado do bordo do pavimento (meio-fio); entre duas divisas, o mais longe do eixo.
- Codigo: `Calc/PlacasPed.cs` (logica pura: divisao, secoes da regiao por estaca com `Regiao.Corte`, cotas, etiquetas),
  `PavSessao.PlacasDoTrecho`, `PavimentoHatch.DesenharPlacas` (Polyline, Line, AlignedDimension com overrides e sem escala
  anotativa, Circle + MText). Tudo com o XData do trecho e os handles em `PavTrecho.Hachuras`.
- Ainda nao: barras de transferencia e detalhes de junta, juntas no visor do painel, quantidade de juntas na Planilha.
- Plugin 2.190.1, placa em curva: as juntas ficam em estacas igualmente espacadas, entao as placas sao iguais, mas o comprimento
  delas depende de onde se mede. Escolha minha (avisada ao Heyvid): o numero de placas vem do comprimento pelo meio da faixa
  (`PlacasPed.ComprimentoFaixa`); a cota mede o bordo externo e a mensagem do comando usa o mesmo numero
  (`PlacasPed.Comprimento`); o comprimento em estaca fica em `ComprimentoEixo`.

## 7.9 Ligacao de vao de divisa junto do bordo; trecho segue a faixa (plugin 2.190.2, Pavimento 0.5.2)

- Linha de divisa com vao (a pintura para e volta adiante) e ligada de ponta a ponta para a faixa nao se desfazer. Essa
  ligacao nao e linha desenhada: quando passa a menos de 1,80 m do bordo (`OpcoesModelo.LigacaoPertoDoBordo`), ou quando a
  linha ja esta colada no bordo numa das pontas do vao, ela nao divide faixa. A linha desenhada continua pela Largura minima
  da faixa da Configuracao.
- Trecho de faixa guarda um ponto no meio da faixa (`RefEstaca`, `RefAfast`). Se o numero da faixa nesse ponto mudar (regra
  nova, Largura minima alterada, C3DPAVNUMERAR), o trecho passa para o numero novo e continua no mesmo lugar. O ponto e
  atualizado sempre que o trecho e desenhado.

## 7.10 Area unida a faixa: extensao do trecho e Alargamento (plugin 2.191.1, Pavimento 0.6.1)

- A faixa acaba onde a linha de divisa dela acaba. Numa abertura de canteiro, o pavimento novo depois desse ponto fica na
  area a parte da abertura. Unida a faixa, a area estica o alcance do trecho: `ExtensaoDaFaixa(numero)` = tiras mais areas
  unidas.
- Alargamento com area unida = parte nova das tiras da faixa mais `FatiaNovaArea` de cada area. Dentro da area, "existente" e
  o asfalto ligado a qualquer faixa vizinha, nao so a faixa a que ela foi unida (na abertura de canteiro, metade e da pista
  contraria).
- Linhas de canalizacao (LCA) continuam ignoradas: testado contar a LCA que continua a divisa do canteiro, o ganho foi de 1 m2
  e as outras LCA criavam faixas falsas entre as estacas 14+15 e 16.

## 7.11 Importar a nota de servico (plugin 2.192.0, Pavimento 0.7.0)

- Entrada: .xlsx com a tabela Faixa / Estaca inicial / Estaca final / Solucao (planilha de projeto, ou a exportada pelo
  painel). A linha de titulos e achada pelo nome das colunas, em qualquer aba; a tabela acaba na linha "Total".
- Estaca: o texto digitado ("27+15,40") vale mais que a coluna de metros; se a estaca e formula (planilha exportada), valem os
  metros. Coluna Limite com "Alargamento" = so a parte nova; sem a coluna, faixa inteira. Faixa com o codigo de uma area (A6)
  = trecho da area.
- Conferencia com o desenho (`NotaImport.Conferir`): corta no comeco e no fim da faixa (`ExtensaoDaFaixa`); recusa fora da
  via, faixa que nao existe, sem area, sobre trecho do mesmo limite ja lancado e sobre linha anterior da planilha. Quem decide
  o que entra e o usuario, na lista de marcar; nada e lancado sem a janela (ou, com FILEDIA = 0, sem o Sim na linha de comando).
- A importacao nao apaga nem altera trecho existente. Um U desfaz tudo (uma transacao, um comando).
- A Implantacao das observacoes da nota (pavimento novo que prevalece sobre a solucao da faixa) nao tem linha na planilha:
  continua sendo lancada como Alargamento, que desconta a area dos trechos importados.

## 7.12 Varios Corridors do mesmo viario (plugin 2.193.0, Pavimento 0.8.0)

- O viario pode ter um Corridor por trecho da via (cada um num DWG, trazido por data shortcut), todos referidos ao mesmo
  Alignment. `PavConfig.Corridors` guarda os nomes marcados na Configuracao; `PavimentoReader.Ler` le um por um e soma
  quadros de pavimento e linhas de bordo na mesma entrada: para o modelo, a emenda entre dois Corridors e igual a emenda
  entre duas Regions de um Corridor.
- Os trechos ja lancados nao mudam: guardam estaca e ponto de referencia e seguem a faixa se o numero dela mudar (7.9).
- Reimportar a nota depois de marcar mais um Corridor: pedaco de linha que encosta num trecho da mesma solucao, faixa e
  limite, criado da mesma linha, estica esse trecho (`ItemImport.Estende`), em vez de criar outro.
- Conferido em 19/12/2026 numa copia do DWG do KM 02, que tem os KMs 01, 02 e 03: faixas 1 a 4 seguidas de ~3+0 a ~143+0.
- Ligacao de bordos (2.193.2, Pavimento 0.8.2): vao maior que `OpcoesCadeia.VaoLongo` (150 m) so e ligado se nenhum outro
  bordo correr no meio, do mesmo lado do eixo, a ate `VaoLongoPerto` (4 m) da ligacao, em metade do vao ou mais. Sem isso um
  bordo que acabava no KM 01 ia ate outro no KM 02, 948 m adiante, e a linha desse vao trocava a ordem das faixas. Limite
  fixo mais baixo nao serve: ha vaos verdadeiros de 172 e 313 m.
- Bordo que acaba numa boca de rua e volta so como linha de sinalizacao (o bordo volta adiante, do lado de fora de uma faixa
  adicional): emenda ate `OpcoesModelo.VaoEntreTipos` (60 m); acima de 20 m, so sem outra linha a menos de 1 m.

## 7.13 Implantacao na via toda (plugin 2.194.0, Pavimento 0.9.0)

- `C3DPAVIMPLANTAR`: para cada faixa, `FatiaNovaFaixa` na extensao toda; cada parte ligada com 0,5 m2 ou mais da um
  intervalo de estacas (projecao dos vertices no eixo); intervalos a menos de 1 m sao juntados; sai o que ja tem trecho
  de Alargamento. Areas fora das faixas (nao unidas) entram inteiras. Solucao: Implantacao. Limites 0,5 m2 e 1 m sao
  escolhas da implementacao, nao do Heyvid.
- A lista de conferencia e a mesma janela da importacao da nota; criar passa por `ImportarItens`.

## 7.14 Solidos 3D das camadas (plugin 2.197.0, Pavimento 0.11.0)

- Decisao pendente do Heyvid no cartao de 20/12/2026 (elevacao pela surface do topo x solido plano); feito pela surface do
  topo, que era a recomendada. Topo = TIN Surface escolhida pelo usuario (`PavConfig.SurfacesTopo`), nao a Corridor
  Surface: Corridor por data shortcut mostra CorridorSurfaces = 0.
- Receita e limites em `PavimentoSolidos.cs`. Nao usar `CreateSolidsAtSurface` (falha com recorte nao destrutivo) nem
  `CreateByCropping` (nao aceita o proprio DWG).
- Em aberto: ordem das camadas e o que e servico (fresagem) sao leitura da implementacao; solidos em planta cobrem a
  hachura (usar C3DOCULTARPLANTA com o prefixo do layer); barras de transferencia do PED.
- Decisao do Heyvid em 20/12/2026 (plugin 2.198.0, Pavimento 0.12.0): no DWG fica so a hachura, com Property Set
  (`C3D_PAVIMENTO_TRECHO`); solido em ultimo caso. Para o IFC, o `C3DIFC` cria os solidos, exporta e apaga
  (`PavimentoIfc.cs`). A extensao de IFC da Autodesk nao exporta Hatch, por isso o solido e necessario ali.

## 7.15 Diagrama linear no DWG (plugin 2.199.0, Pavimento 0.13.0)

- Pedido do Heyvid em 20/12/2026: "criacao do diagrama linear, dinamico, no dwg, com property sets para facilitar
  conferencia, station tracking tambem".
- Formato: o da LISP DIAGLIN e das pranchas PAV-PLA (horizontal 1:1, texto 1,5, regua com numero a cada 100 m, layers
  `DL_*`). Diferenca: uma linha por FAIXA (e as das areas), nao por pista (PD/PE). As linhas SEGMENTOS, CORTE, IGG/IRI
  e SONDAGENS das pranchas ainda nao existem: dependem dos segmentos homogeneos/FWD, que o modulo nao tem.
- Entidades soltas (nao bloco), para o Property Set de cada barra aparecer na paleta Properties. O retangulo de fora e a
  ancora: a posicao dele diz onde o diagrama esta (segue o MOVE do usuario).
- `PavDados.Diagrama` guarda posicao, medidas, handles e um resumo (SHA-256) do conteudo; `PavimentoDiagramaDwg.Atualizar`
  roda em toda gravacao e so redesenha quando o resumo muda. Precisa do modelo montado: sem ele (desenho aberto e modulo
  ainda nao usado) nada e refeito nem ha tracking.
- Station tracking: `Editor.PointMonitor` por documento (ligado quando a sessao do modulo nasce) e duas polylines
  transientes. A API do Civil nao expoe o Station Tracker nativo. So em Model (TILEMODE 1).
- Em aberto: rotacao do diagrama (so translacao), diagrama em pedacos por prancha, linhas por pista.

## 7.16 Edicao pelo diagrama: grips e botao direito (plugin 2.200.0, Pavimento 0.14.0)

- Pedido do Heyvid em 20/12/2026: "o diagrama linear do model poderia ter GRIPS, para edicao no proprio model, opcao ao
  apertar botao direito... ficaria melhor do que acessar o painel toda hora"; "como os solidos, que tem os proprios grips".
- Grips: `GripOverrule` na classe Hatch com filtro pelo XData `C3D_PAV_DIAGRAMA`. No arraste so a copia e esticada
  (`MoveGripPointsAt` com ObjectId nulo); na barra de verdade o deslocamento fica pendente e e aplicado no `CommandEnded`,
  pelo comando interno `C3DPAVEXEC` (`PavimentoEdicao.Arrastar`), para a mudanca do trecho, da hachura e do diagrama ficar
  num passo so de U. A barra nao e alterada pelo GRIP_STRETCH.
- Menu de contexto: `ContextMenuExtension` na classe Hatch, registrado e remontado a cada mudanca da selecao
  (`ImpliedSelectionChanged`) e retirado quando a selecao nao tem nada do modulo.
- Tracking sem modelo: `PavimentoReader.EixoDe` le so o Alignment (amostras a cada 2 m); a sessao do modulo nasce ao abrir
  o desenho que tem diagrama (`PavimentoTracking.Iniciar`, chamado no `PluginApplication`).
- Nao feito: arrastar a barra para a linha de outra faixa; grips nas hachuras da planta; criar trecho pelo diagrama.

## 7.17 Edicao pelo diagrama, segunda rodada (plugin 2.201.0, Pavimento 0.15.0)

Pedidos do Heyvid em 20/12/2026 depois de usar a 2.200.3 em tela ("ter o maximo de edicoes diretamente do model, ao inves do painel").

- **Grips como os das regioes de Corridor** (`PavimentoGripMarcas.Pontos`): ponta livre = triangulo na ponta; ponta encostada em outro trecho da mesma faixa e do mesmo limite = losango na divisa (grip 3 ou 4, muda os dois trechos) e o triangulo do trecho logo acima, do lado dele; quadrado na borda de cima = mover. O Civil 2026 nao desenha GripData de programa em Hatch: o que se ve sao marcas transientes nas mesmas posicoes.
- **Travas** (`PavimentoEdicao.Calcular`): o trecho para no vizinho da mesma faixa e do mesmo limite e na ponta da faixa. Decisao minha (ele nao respondeu se preferia empurrar o vizinho); o losango cobre o caso de mexer nos dois.
- **Planta ao vivo**: na copia de arraste, `PavimentoDiagramaGrips.AoVivo` calcula as estacas e mostra o contorno em planta (`PavimentoDestaque`, agora tambem durante comando).
- **Cores**: laranja dos icones do Pavimento, ambar no hover, vermelho no losango da divisa (pedido dele: esquema do plugin, com vermelho onde precisar).
- **Clique no miolo da barra** (`PavimentoCliqueBarra`): o Civil so pega Hatch SOLID pela borda; `Application.PreTranslateMessage` seleciona a barra sob o cursor quando nao ha comando.
- **Botao direito**: estaca inicial/final, estender, dividir, unir, mover/copiar para a faixa, redesenhar hachura, novo trecho.
- **Moldura** (retangulo de fora, grips 10 a 12): mover, escala horizontal, altura das linhas (`PavimentoEdicao.Redimensionar`).
- Fica para a versao seguinte (pedido dele as 23:53): os mesmos grips nas hachuras em planta.

## 7.18 Grips do trecho nas hachuras em planta (plugin 2.202.0, Pavimento 0.16.0)

- `PavimentoPlantaGrips` (GripOverrule em Hatch, filtro de XData `C3D_PAVIMENTO`): pontos de `PavimentoEdicao.PontosEmPlanta` (meio da largura da faixa na estaca; area a parte = meio dos afastamentos dela), mesmos tipos do diagrama (0, 1, 2, 3, 4).
- Arraste: estaca = projecao no eixo do ponto do grip mais o deslocamento; `PavimentoDiagramaGrips.AoVivoEmPlanta` (previa) e `PendenteEmPlanta` -> `PavimentoEdicao.ArrastarEstaca` dentro do comando interno.
- Marcas: `PavimentoGripMarcas` gira a forma pelo sentido do eixo no ponto.
- Sem modelo montado nao ha grips proprios (valem os da Hatch).

## 7.19 Texto das faixas, prefixo e legenda no DWG (plugin 2.204.0, Pavimento 0.18.0)

Pedidos de 21/12/2026: botao para inserir o texto que identifica as faixas (alterado quando a identificacao muda), opcao de
prefixo na numeracao e botao para inserir legenda automatica, atualizada conforme o projeto.

- `PavimentoAnotacoes.cs`: as duas anotacoes sao entidades soltas com XData RegApp `C3D_PAV_ANOTACAO` (marcas FAIXA,
  LEGENDA, ANCORA), guardadas em `PavDados.Rotulos` (`PavRotulos`) e `PavDados.Legenda` (`PavLegenda`) com os handles e um
  resumo SHA-256. `PavimentoStore.Gravar` chama `PavimentoAnotacoes.Atualizar` depois do diagrama: so refaz se o resumo mudou.
- Texto das faixas: posicoes de `ModeloPavimento.Rotulos` (meio da largura, um a cada Passo), girado pelo eixo e sempre
  legivel; precisa do modelo montado. Todos os textos apagados a mao = deixa de existir.
- Prefixo: `PavConfig.PrefixoFaixa` (nulo = "FAIXA "), `PavConfig.NomeDaFaixa`. Usado no texto das faixas e em
  `OpcoesDiagrama.PrefixoFaixa` (titulo das linhas do diagrama no DWG). Escolha minha: os numeros transientes de
  `PavimentoTela` e as listas do painel continuam so com o numero.
- Legenda: uma linha por solucao com trecho (ordem da lista de solucoes); amostra = Hatch + contorno no layer da solucao;
  largura das colunas medida com `MText.ActualWidth`; ancora = retangulo de fora (vertice 0 = canto de cima a esquerda),
  como no diagrama. Nao precisa do modelo.
- Nao feito: campo do prefixo na aba Configuracao (so pelo comando); legenda com simbolos de bordo existente, juntas do PED;
  texto das areas fora das faixas.

## 7.20 Texto da faixa por clique (plugin 2.205.0, Pavimento 0.19.0)

- `PavimentoTextoFaixaJig` (DrawJig): MText fora do desenho, com `Conteudo`/`Giro` de `PavimentoAnotacoes`; faixa por
  `Eixo.Projetar` + `FaixaEm` a cada amostra do cursor. Keywords no proprio jig.
- `PavRotulos.Pontos` (`PavPontoRotulo`: estaca, afastamento, handle) e `PavRotulos.Automatico` (nulo = ligado, desenho da
  2.204.0). `LerPontos` roda antes de cada conferencia: handle apagado tira o ponto; MText movido atualiza estaca e afastamento.
- A conferir no Civil: ponto do jig em WCS com UCS girado; MText fora do banco desenhado pelo `WorldDraw`; tempo da previa.

## 7.21 Pavimento sem Corridor (plugin 2.207.0, Pavimento 0.21.0)

- `PavConfig.CorridorDispensado` (gravado ao aplicar a Configuracao sem Corridor marcado) + `SemCorridor`;
  `PavSessao.Configurado` aceita Alignment + layers de bordo; `SugerirConfig` nao sugere Corridor nesse caso.
- `ModeloPavimento.QuadsEntreBordos`: roda so quando nao ha quadro de pavimento e ha 2 ou mais cadeias de bordo; gera um
  quadro por metro e por intervalo e passa pelo mesmo `UnirQuads`. `PavimentoPorBordos` marca o caso.
- Regra do intervalo (escolha minha, a conferir em desenho real): com divisa dentro = pavimento; nenhum com divisa = o que
  contem o eixo; largura minima 2 m; bordos a menos de 0,6 m = um so.
- Limites conhecidos: via sem sinalizacao e com canteiro no eixo sai errada (o canteiro vira pavimento); ilha de
  canalizacao sem divisa por perto pode abrir ou fechar pavimento; pontas de esquina seguem a ligacao de vao dos bordos.

## 7.22 Arraste que toma o lugar do vizinho (plugin 2.210.0, Pavimento 0.24.0)

Pedido de 21/12/2026. Troca a regra da 7.17 ("o trecho para no vizinho"), que era escolha do Claude.

- Grips 0, 1 e 2 (inicio, fim, mover), no diagrama e em planta, e as estacas digitadas pelo botao direito: limite = pontas da faixa.
- Outros trechos da mesma faixa (ou area) e do mesmo limite: o que estava a frente encolhe quando o trecho avanca sobre ele, o que estava atras idem. Sobra menor que 0,10 m: o vizinho e apagado (hachura, solido e Property Set vao junto).
- Mover: o vizinho encostado do lado de onde o trecho saiu estica e continua encostado.
- Trecho que ja se sobrepunha ao arrastado nao e mexido. Trechos de outro limite (Alargamento sobre faixa inteira) tambem nao.
- Losango (grips 3 e 4) e "Estender ate o vizinho" continuam como eram.
- Contas em `Calc/ArrasteTrecho.cs` (`ArrasteTests`); `PavimentoEdicao.Calcular` so traduz para os trechos e `ArrastarEstaca` apaga os cobertos antes de alterar os demais, no mesmo comando (um U).

## 7.23 Dynamic Input de estaca e extensao (plugin 2.219.0, Pavimento 0.31.0)

Pedido de 22/12/2026: "clicar em determinado ponto e entrar com estaca final, ou extensao, na edicao a mesma coisa", em planta e no diagrama.

- `EntradaEstaca` (`PavimentoEntradaEstaca.cs`): DrawJig com uma AlignedDimension dinamica (Editable, Focal) da estaca fixa (Base) ate a do cursor. A cota fica no espaco do cursor: em planta no afastamento do cursor, no diagrama na horizontal da barra (EscalaH). Dimlfac = extensao / corda, para mostrar a medida ao longo do eixo.
- Campo digitado: `OnDimensionValueChanged` so guarda o valor (Base + sentido x valor; sentido pelo lado do cursor). A cota e mexida so no Sampler (mexer nela no evento derruba o Civil, como no HYMEDIDAS). Colecao das cotas criada uma vez, `GC.KeepAlive` depois do Drag. DYNMODE nao e forcado.
- Linha de comando: texto com `+` ou `m` = estaca (`Estaca.Ler`); numero puro = extensao. O AutoCAD entrega numero puro como distancia direta a partir do LASTPOINT: o plugin poe o ponto base no LASTPOINT e um ponto a distancia redonda (2 casas) dele volta como extensao. Texto que o Drag nao entrega e pedido de novo na linha de comando.
- Onde: fim do `C3DPAVTRECHO` (Base = inicio); `PavimentoEdicao.PedirEstaca` (estaca inicial/final com Base = a outra ponta, dividir com Base = inicio); `PavimentoCliqueBarra` grips 0/1/3/4 da barra e da planta (Base = outra ponta) e 2 (mover, campo = deslocamento). Todos acabam em `ArrastarEstaca` / `Alterar`: mesmas regras e um U.
- Teste por script (bancada, VR742): 20 -> extensao 20; -5 -> 5 para tras; 33+18,87; 555,40m; 33+18,87+20; opcao Estaca; 9999 -> limite da faixa; U desfaz. Tempo por movimento: 0,006 ms (VR742), 0,003 ms (SL21).

## 7.24 Prolongar faixas (plugin 2.220.0, Pavimento 0.32.0)

Pedido de 22/12/2026: "alguma forma de extend nas faixas, para evitar classificacao de regioes que sao faixas, como areas" (cota estranha no SL13), "Baia inteira vira Faixa 9" e, na Boa Ventura, "a embocadura toda deveria estar amarela, como consta na nota de servico".

- `C3DPAVPROLONGAR` (botao no painel). `Calc/ProlongarFaixas.Propor` so propoe; o comando lista, pede confirmacao e aplica num comando so (U desfaz).
- Prolongamento: faixa cuja linha de fora e meio-fio (guia) e acaba onde a divisa de dentro continua (15 m ou mais): uma divisa manual (PAV-DIVISA) pela paralela ao eixo, no afastamento em que o meio-fio acabou, enquanto o meio da faixa tem pavimento e nao e outra faixa. m2 = pavimento entre a divisa de dentro e a paralela.
- Baia: area com largura media ate 8 m encostada (10 m ou mais) numa faixa adicional pela divisa, sem meio-fio entre elas: uniao a faixa (`AjusteArea`, como C3DPAVUNIR).
- Ponta da via: areas antes do comeco (ou depois do fim) de todas as faixas. As linhas das faixas que comecam ali seguem pela paralela ate 1 m alem do fim do pavimento, entrando 2 m na linha existente (emenda sem vao). A sobra fora das paralelas vai para a faixa vizinha quando tem ate 15 m na transversal e 30 m ao longo do eixo (raio de esquina); maior que isso e a rua que cruza e fica area. O m2 listado sai de uma simulacao (modelo montado com as linhas novas e desfeito antes da pergunta).
- Ficam de fora: tira por fora do meio-fio, boca de rua lateral, retorno, ciclovia, area por fora do bordo encostada numa faixa principal (A2 do SL21).
- Ajustes no modelo: o corte da divisa automatica perto da manual e no ponto exato (`AfastarDe(..., preciso: true)`); U/REDO que muda as linhas PAV-DIVISA/PAV-BORDO rele o desenho (`PavSessao.AssinaturaManuais`).
- Conferencia em copias (bancada): SL13 F1 141+19,92 a 148+18,42 +245,9 m2, F4 ate 146+16,42 +246,8 m2, A16 656,3 m2 -> F9 (trecho de Implantacao da A16 passa para a F9); SL21 F4 desde 0+03,46 +190,2 m2, A2 intacta; Boa Ventura (copia, Corridor 15_RBC_16_RJG_SPLIT) inicio 0+04,73 a 0+13,25 +63,8 m2 na F1, com 2 raios; SL11 fim da via F1 +105,4 m2, cruzamento de 807 m2 fica area; U volta tudo. Testes `ProlongarTests` (via sem ponta nao muda; embocadura com duas faixas e raios entra inteira).

## 7.25 Prolongar faixas interativo (plugin 2.221.0, Pavimento 0.33.0)

Pedido de 22/12/2026 (fim da Boa Ventura, SL15 GEO): "o comando precisa me pedir qual faixa quero prolongar, inclusive com o preview in live".

- Fase 1: "Clique na faixa a prolongar [Todas]" com os numeros das faixas (`PavimentoTela`, fase Escolha). `PavimentoTela.Extra` mostra, preenchido sob o cursor, o que a faixa ganharia (so areas sem meio-fio entre elas e a faixa) e os m2 na dica.
- Fase 2: clique nas areas (marca/desmarca; `PavimentoTela.Fixas` mostra as marcadas), Limpar, Enter aplica. Area com meio-fio entre ela e a faixa aparece com o aviso e so entra clicada.
- `Calc/ProlongarFaixas.Candidatas(m, faixa)`: areas com 1 m ou mais de contato com a faixa. Na ponta (`PlanoDaPonta`): anda pelo meio da faixa enquanto ha a area e nao comeca a rua que cruza (pavimento a mais de 15 m alem da faixa); as linhas da faixa que acabam antes do fim da area seguem pela paralela (`Paralela`) do ponto em que acabam; ganho = pavimento entre as paralelas + raios do lado da faixa (o do lado de outra faixa e dela). Do lado: a area inteira (`UniaoBaia`).
- Aplicar reusa o fluxo de antes (divisas em PAV-DIVISA, simulacao dos raios limitada a regiao ganha, unioes, trechos de area para faixa).
- Todas: `Propor` de antes; a ponta da via agora anda pelo meio de cada faixa (`Andar`) e cada linha segue do proprio fim (antes: so a linha que acabava no limite, e o passo junto do meio-fio saia do pavimento quando ele afina).
- Desempenho: candidatas de todas as faixas no inicio (SL13 0,63 s; Boa Ventura 23 ms), previa so le o cache.
- A3 e A4 da Boa Ventura GEO (6+06 a 6+16, 59,0 e 40,3 m2): pavimento alem do meio-fio dos dois lados, boca de rua/rebaixo; ficam area salvo clique.

## 7.26 Juntar faixas e areas (plugin 2.230.0, Pavimento 0.37.0)

Pedido de 28/12/2026 (Levindo Coelho): "o plugin nao permite juntar faixas hoje"; "eu gostaria de juntar uma area e uma faixa a uma outra faixa".

- `C3DPAVUNIR`: clique na faixa de destino; depois areas e faixas (marca/desmarca, `PavimentoTela.Fixa/TirarFixa` por chave: so o item que muda e redesenhado, abaixo de 10 ms no VR742), Limpar, Enter aplica. Clique primeiro numa area: fluxo antigo (numero da faixa ou 0).
- Faixa ao lado (`DivisasEntre`: tiras das duas faixas com a mesma Cadeia de divisa como Esq/Dir): Inteira ou Trecho. Grava `PavDados.Juncoes` (`JuncaoFaixas`: a linha da divisa em estaca/afastamento, passo 2 m). No `Montar`, depois do filtro `DivisaMin`, `AfastarDe(divisas, juncoes, 0.8, preciso: true)` tira a divisa automatica que corre junto da linha, so no intervalo.
- Faixa que continua o destino (`Continuacao`: nenhuma estaca em comum): so troca o numero; area da boca de rua clicada junto vira uniao (`AjusteArea`).
- Numeros: a juncao muda as sequencias de `Numerar`. Depois de montar, `PrenderNumeros` compara cada tira nova com o modelo de antes no mesmo ponto e grava `AjusteFaixa(..., SoTira: true)` onde o numero mudou (o destino nas tiras juntadas). Os `SoTira` valem por ultimo e so para a tira do ponto. Custa uma montagem a mais (VR742: ~2,2 s cada).
- Separar: tira as juncoes que passam no ponto e os `SoTira` do intervalo. `Renumerar` ja tirava todos os ajustes da sequencia.
- Levindo Coelho (copia, 28/12): Divisa minima 30 so tira a divisa de 16,97 m (22+02,90 a 22+19,87, afast. 5,67): a Faixa 6 (57 m2) vira parte da 3. A faixa de fora do lado direito sai em tres (4: 2+07,39 a 18+19,90; 5: 19+11,55 a 26+14,44; 7: 27+07,28 a 35+05,57) cortada pelas bocas de rua A3 e A8: com o Juntar, 4 + A3 + 5 + A8 + 7 = Faixa 4.

## 7.27 Giro da planta do visor (plugin 2.231.0, Pavimento 0.38.0)

Pedido de 29/12/2026: "alinhar vista do painel com sentido do alinhamento, ou opcao para rotacionar a planta".

- `PavimentoVisor._giro` (rad) = direcao do desenho que aparece para a direita. Entra em `Local` do modo 0 (`R(-giro)` sobre o ponto menos a origem); `Mundo` e o inverso (estacas visiveis, cursor). `Girar(graus)` mantem o ponto do centro e a escala e zera os caches do modo 0 (as locais sao refeitas uma vez).
- Arrasto (Alt + esquerdo ou Shift + meio): `_giroTela` (graus) vai so em `Matriz` (`RotateAt` no centro) e em `Tela`/`DaTela`; `Visivel` usa os quatro cantos; ao soltar, `Girar(giro + arrasto)` e `GiroMudou`.
- `GiroDoEixo`: angulo (0,5 grau e depois 0,02) que da a menor altura ao eixo, mais 180 se o fim do eixo ficar a esquerda. Maximizar a escala do enquadrar deixava a via reta da SL11 inclinada 5,5 graus.
- Vista do Civil: `-ViewTwist` (DCS -> WCS e `Rotation(-twist)` em volta da direcao de vista; conferido com `PointToScreen`: twist 30 = leste do desenho a 30 graus na tela).
- Painel: preferencia `giro:<nome do dwg>` = eixo / norte / civil / a:<graus> em `pavimento_visor.txt`; `GiroAoAbrir` aplica quando chega uma via nova.

## 7.28 Sentido do trecho numa area (plugin 2.233.0, Pavimento 0.39.0)

Pedido de 29/12/2026: escolher o sentido em que a hachura de parte de uma area percorre a area (x e y locais ou obliquo), padrao como antes.

- `Calc/SentidoArea` (origem + angulo; `Medir`, `Lateral`, `Ponto`, `Limites`, `ComoEixo`, `DaArea` = retangulo de menor area pelo fecho convexo). `ModeloPavimento.RegiaoArea/FatiaNovaArea(a, sentido, d1, d2)` cortam por um retangulo perpendicular ao sentido; `EstacasDa` da as estacas que o pedaco toca.
- `PavTrecho.SentidoAng/SentidoX/SentidoY/DistIni/DistFim` (nulo = eixo). `RegiaoBase` usa as distancias e reescreve Inicio/Fim com as estacas do pedaco (diagrama, planilha).
- Edicao: `PavimentoEdicao.Pos/PorPos` trocam estaca por distancia; `MesmoAlvo` exige o mesmo sentido; grips em planta (`PontosNoSentido`, `MoveGripPointsAt` mede o deslocamento no sentido). Mudar estaca/Estender/Dividir/Unir recusam trecho com sentido.
- Placas: `PlacasDoTrecho` passa `SentidoArea.ComoEixo` ao `PlacasPed`. Pontas (Osnap): `Pontas(..., medir)`.
- Objeto: `GetFirstDerivative(ponto)` deu eInvalidInput no ponto do `GetClosestPointTo`; vai pelo parametro (`Tangente`).

## 7.29 Largura cheia (plugin 2.234.0, Pavimento 0.40.0)

Pedido de 29/12/2026 (SL11, PED na 70+0 com 1,40 m porque a Implantacao tinha o resto da faixa): o PED deve ficar com a largura cheia e a Implantacao ser interrompida ali.

- `PavTrecho.LarguraCheia`. `PavSessao.RegiaoDoTrecho`: trecho de Largura cheia ignora o Alargamento que prevalece; de todo trecho sai a `RegiaoBase` dos trechos de Largura cheia no mesmo lugar (`Cheios`; entre dois de Largura cheia so os de Id maior; trecho sem Id, sendo criado, e o mais recente).
- `Dependentes` inclui os trechos que um de Largura cheia cobre (antes e depois da mudanca, como o Alargamento); `Criar` redesenha os dependentes tambem quando o trecho novo e de Largura cheia. `Sobrepostos` ignora pares com Largura cheia.
- `ConflitosDeLarguraCheia` vai para a lista de Pendencias do painel (chave PC<n>, sem item no visor).
- Pendente: barra do diagrama em DWG partida no intervalo (hoje a barra fica inteira, com o m2 descontado).

## 7.30 Divisa manual divide area a parte (plugin 2.235.0, Pavimento 0.41.0)

Pedido de 30/12/2026 (SL20, rotatoria A10 alem do fim do eixo, 5 polylines no PAV-DIVISA): a area deve ser dividida pelas linhas.

- `ModeloPavimento.MontarAreas` numera as areas como antes e chama `DividirAreas(e.DivisasManuais)`. Para cada area, as linhas candidatas: passam pela caixa, tem pelo menos 0,5 m com area dos dois lados (`Interior`; a linha que corre pelo bordo nao conta) e pelo menos metade do caminho delas no pavimento cai dentro da area (a divisa de faixa nao conta). Ponta dentro da area e esticada ate o bordo se ele estiver ate `PontaAteOBordo` (Gap tolerance, no maximo 2 m; o Gap tolerance do SL20 e 40 m).
- Corte: tira de 2 mm ao longo de todas as candidatas juntas (`Faixa`), `Cortar` separa os pedacos e devolve a tira a eles (soma igual); pedaco menor que `AreaMinParte` fica com o maior. Codigo do pedaco: codigo da area + ".n", em ordem de estaca. `Divisoes` guarda o que foi dividido (mensagem da releitura em `PavimentoCommands.AvisarDivisoes`).
- Linha candidata que nao separa pedacos (`Separa`, amostras dos dois lados) vai para Pendencias: "nao chega ao bordo (faltam x m)" ou "nao separa pedacos (falta outra linha)".
- Previa do `C3DPAVDIVISA`: `ModeloPavimento.Corte(linha)` no PointMonitor, pedacos via `PavimentoTela.Fixa`, m2 no tooltip.
- Area alem da ponta do eixo: `AreaAParte.Referencia` vem de `EixoRef.ProjetarLivre` e as buscas da area pelo ponto guardado (trecho, uniao) usam `EixoRef.PontoLivre` (reta pela tangente da ponta); dentro do eixo e igual a `Ponto`.

## 7.34 Grips pela viewport (plugin 2.239.0, Pavimento 0.45.0)

- `PavimentoGripMarcas.NoModel(doc)`: TILEMODE = 1 ou CVPORT > 1 (viewport ativa do layout). Substitui o `TileMode` no clique (`PavimentoCliqueBarra`), no Tracking e nas marcas (paper space sem marcas).
- Area de clique das marcas nos eixos da tela: delta girado por VIEWTWIST (`NaTela`). Pontos continuam em WCS (o PointMonitor da viewport ja da WCS do Model).

## 7.33 Montagem que nao cai por uma linha (plugin 2.238.0, Pavimento 0.44.0)

- `CadeiaBuilder.AfastarDe` (preciso): ponto de corte so entre estacas a mais de 3 mm (o Clamp com min > max derrubava a montagem da Sinfronio).
- `ModeloPavimento.MontarSeguro`: falhou com divisa manual, tira as linhas que derrubam a conta (uma a uma, ate 30; mais, todas), monta com o resto e poe cada uma em Pendencias. Usado pela sessao (`PavSessao.MontarModelo`).

## 7.32 Layer congelado, cruzamento sem linhas e barra do Alargamento (plugin 2.237.0, Pavimento 0.43.0)

Sinfronio com a sinalizacao convertida e Levindo (30/12/2026).

- `PavimentoReader.Andar`: divisa em layer congelado ou desligado (do desenho, com o nome do xref) e o que estiver dentro de bloco/xref inserido em layer congelado nao entram (`PavLeitura.Ocultas` conta). Bordo, cadastro e sarjeta seguem como antes.
- `Numerar` 0: tira de meio-fio a meio-fio (Esq e Dir guias), ate 2 x `VaoFaixaInterrompida` de comprimento, com 2+ faixas chegando e 2+ saindo e largura >= 1,5 x a maior delas, sai das faixas (area); cada que chega liga a que sai com o centro a ate `DifCruzamento` (1,5 m), pela menor diferenca.
- `ModeloPavimento.IntervalosDoAlargamento(faixa, s1, s2)`: pedacos de estaca com parte nova (`Implantacao.Intervalos`). Usado na barra do diagrama (painel e DWG: uma barra por pedaco, texto no maior com a soma das extensoes) e no lancamento de trecho de Alargamento de faixa (inicio e fim cortados no primeiro e no ultimo pedaco).
- Testes: `CruzamentoTests`.

## 7.31 Numeracao com faixa interrompida e boca de rua (plugin 2.236.0, Pavimento 0.42.0)

Diagnostico da Sinfronio (30/12/2026): numeros 1 a 7 trocando a cada avanco de calcada.

- `AfastarDe(divisas, guias, ...)` com `preciso: true`: a divisa colada no bordo acaba onde o bordo chega a menos de `LarguraMinFaixa` (bissecao), sem a tira de centimetros que ligava a faixa da esquerda a do meio.
- `Numerar` 1a: sequencia so de tiras mais largas que `LarguraMaxFaixa` (12 m) e mais larga que comprida sai das faixas (vira area).
- `Numerar` 1b: sequencia que acaba e outra que comeca ate `VaoFaixaInterrompida` (30 m) depois, com o centro a ate 0,8 m (medido 5 m para dentro de cada uma) e sem outra faixa no mesmo lugar no meio do vao, viram uma sequencia so (pares pela menor nota vao + 10 x diferenca).
- Testes: `FaixaInterrompidaTests` (via sintetica de 3 faixas com avanco de calcada e rua lateral).
