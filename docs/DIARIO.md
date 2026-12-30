# Diário de trabalho

Resumo do que foi feito em cada sessão, por máquina, para quem continua em outro computador sem o
histórico da conversa. **Entradas mais recentes no topo.** Ao encerrar uma sessão, acrescente a sua.

Máquinas: **trabalho** (Civil 3D 2026 build 25.1.179, .NET 10) · **PC de casa** (2026.2, .NET 8) ·
**notebook** (2026, .NET 8).

---

## 30/12/2026 - LAPTOP-11TNS6P8 - 2.237.0 (Pavimento 0.43.0): Sinfronio com a sinalizacao certa, Levindo

- Sinfronio: a 2.236.0 tinha sido conferida com a sinalizacao antiga (hachuras SI-HZ, da madrugada). Com a convertida (XREF SINALIZACAO das 09:39, polylines sinC-SH) e o PAV das 09:35 (copia em teste-pavimento/sin/OB2): 2 faixas no comeco; 3 depois do cruzamento so com `*SH_LFO*` na lista de divisa. Corrigido: layer congelado/desligado nao da divisa (xref GPA), cruzamento de meio-fio a meio-fio sem linhas vira area e cada faixa segue do seu lado.
- Levindo (copia em teste-pavimento/lev2): Implantacao das faixas 2 e 3 lancada no modo Alargamento na faixa inteira; area certa (so a parte nova), barra e extensao mostravam 658 m. Agora a barra so nos pedacos com parte nova e o Alargamento novo nasce cortado. Nota de servico nao muda. Achado junto: trechos A (inteira) das faixas 2 e 4 sobrepoem B/PED/Tipo 1 (aviso de area contada duas vezes).
- Outras 8 vias iguais antes/depois. Bancada: ZZFX addlayer, tjson, fatia, diag (srcui/Teste37.cs).
- Pendente (Heyvid): por `*SH_LFO*` na Configuracao da Sinfronio; extensao dos Alargamentos ja lancados na nota.

## 30/12/2026 - LAPTOP-11TNS6P8 - 2.236.0 (Pavimento 0.42.0): faixas da Sinfronio

- Diagnostico numa copia do PAV solto da Sinfronio (VR742-PB-SL11-PAV-PLA-001-003-R00, 30/12 03:58) com GEO e xrefs copiados (o de sinalizacao aponta para C:\Users\camelo\Desktop; usada a copia da pasta da via). Banco `srcui/Teste37.cs` (ZZFX: lista, secoes, foto/fotos girados ao longo do eixo, brutas). Fotos antes/depois em `G:\Meu Drive\Civil3D2026Plugin\diag\sinfronio-2026-12-30`.
- Corrigido: corte exato da divisa colada no bordo (`preciso`), faixa interrompida ate 30 m volta com o mesmo numero, boca de rua larga e curta vira area. Sinfronio: 1, 2, 3 de ponta a ponta.
- Comparacao antes/depois (`teste-pavimento/cmp.sh`): Boa Ventura e SL20 iguais; VR742/SL13/SL15/SL21 so pontas 0,04-0,54 m e ate 1,4 m2; Levindo antigo 5->4. VR742: redesenhar os 56 trechos muda 3 (-0,04 a -0,21 m2) e o U volta tudo.
- Pendente (decisao do Heyvid): pontas sem linha da Sinfronio (0+13, 74+10), linha de bordo a 1,2-1,8 m depois da 58+07, area A5 de 3,5 m2.

## 30/12/2026 - LAPTOP-11TNS6P8 - 2.235.0 (Pavimento 0.41.0): divisa manual divide area a parte

- Pedido do SL20 (rotatoria A10 alem do fim do eixo, 5 polylines no PAV-DIVISA). A divisa manual so dividia faixa. Agora corta a area de bordo a bordo, pedacos A10.1, A10.2...; previa no C3DPAVDIVISA; linha que nao fecha vai para Pendencias. Ponta esticada ate o bordo: Gap tolerance no maximo 2 m (o do SL20 e 40 m).
- Achado junto: area alem da ponta do eixo nao guardava trecho nem uniao; corrigido com EixoRef.PontoLivre/ProjetarLivre.
- Bancada `ZZDIVA` (srcui/Teste36.cs: estado, raio, linha, foto em PNG, prever, tempo). Copia do SL20 em lev/L/PAV/sl20.dwg (tirada do Drive as 04:04 de 30/12, ja com as 5 linhas dele). VR742, SL11, SL13, SL15, SL21 e Levindo antigo sem mudanca.
- Pendente: barra do diagrama DWG partida no intervalo da Largura cheia; teste na tela da previa do C3DPAVDIVISA.

## 28-29/12/2026 - LAPTOP-11TNS6P8 - 2.230.0 a 2.234.0 (Pavimento 0.37.0 a 0.40.0): juntar faixas; planta girada; sentido na area; Largura cheia

- 2.230.0: `C3DPAVUNIR` virou Juntar faixas e areas (faixa ao lado inteira ou por trecho, continuacao depois de boca de rua, numeros presos por tira, Separar e U). Dicas da Configuracao (Gap tolerance, Divisa minima) reescritas. Conferido em copias do VR742 e da Levindo Coelho.
- Engano no caminho: um build Release antes de subir a versao gravou por cima da 2.229.3 numerada no Drive/FDX; refeita do commit limpo. Regra: subir a versao antes do primeiro build.
- 2.231.0: planta do visor abre alinhada ao eixo; Exibir > Giro da planta (eixo, norte, vista do Civil, Girar...), Alt + arrastar gira, duplo clique do meio enquadra; Norte no canto; lembrado por desenho. Bancada `ZZGIRO` (srcui/Teste32.cs) fotografa e confere o clique em cada modo: VR742 e SL11 ok. As copias da Boa Ventura e da SL21 (SIN) na bancada nao tem Pavimento montado: sem foto delas.
- 2.233.0: sentido do trecho numa area (Eixo, Pontos, Objeto, Longo, Atravessado), bancada `ZZSEN` (srcui/Teste34.cs). 2.234.0: Largura cheia (PED por cima da Implantacao), bancada `ZZCHE` (srcui/Teste35.cs). Conferidos em copias da SL11 e do VR742.
- Civil do Heyvid aberto o tempo todo: so DLLs numeradas, sem mouse.
- Pendente: terraplenagem (esperando as respostas dele); aplicar do Juntar em ~4,5 s no VR742 (da para tirar a segunda montagem); teste na tela do giro com o mouse (Alt + arrastar dentro da paleta do Civil); barra do diagrama DWG partida no intervalo da Largura cheia.

## 26/12/2026 - nuvem e CAMELO - 2.229.3 (Viario 0.23.3): Surface da rede sem avisos no Event Viewer; teste na tela sem falha

- A 2.229.2 nao foi entregue. Na tela (CAMELO, 17h36, em duas sessoes porque o mouse foi mexido no meio da primeira) deu 316 OK e 4 FALHA, sem erro no log do plugin, e as fotos mostraram o que os testes sem tela nao veem: com a Surface `VIARIO - Projeto` gravada, a cada mudanca da rede o Civil registrava `No triangles are enclosed by boundary 0` no Event Viewer (duas vezes, e mais tres a cada `U`) e abria o Panorama por cima do desenho. Vinha desde a 2.227.0. As quatro falhas: o rotulo do `C3DVIARIOPONTO` tapado por outra janela do Civil (duas), `-0` gravado no ponto de alargamento e dois `U` para desfazer a primeira mudanca da sessao.
- 2.229.3 (fd272d3 e 8202620; 59b323a so mexe no teste e no guia): `ViarioCivilSurface.Lancar` lanca os contornos sobre um apoio provisorio (um triangulo pequeno dentro de cada contorno, `SuperficieDaRede.Sementes`), passa os pontos para a frente e so entao tira o apoio; o que e do usuario vai para o fim com `MoveToBottom`. Em nenhum passo um contorno fica sem triangulo dentro dele (DEVELOPMENT 7.4). `AxisEvent` nao grava mais `-0`.
- Medido com `ZZSONDAPASSOS` (`tests/viario/civil/Sonda.cs`): o Civil avalia a definicao da Surface a cada operacao acrescentada; `Remove` e `MoveToTop` so a deixam atrasada ate o `Rebuild`. No jeito antigo, depois dos contornos sobre o retangulo, a Surface ficava sem triangulo nenhum. O jeito novo custa o mesmo: grade 11x11 (156 mil triangulos), 678 ms para criar e 1160 ms para trocar, contra 707 e 1225.
- Os dois `U` eram do proprio teste. A primeira leitura de `Alignment.SuperelevationCurves` de cada alinhamento pela API faz o Civil travar o desenho por conta propria e deixar um passo no Undo (DEVELOPMENT 7.5), e a conferencia do roteiro lia essas curvas entre a mudanca e o `U`. Quem mostrou foi a pilha .NET de cada trava de fora de comando, que o roteiro passou a escrever. Com as curvas lidas no ABRIR, antes da primeira mudanca, cada mudanca sai com um `U` so. O plugin so le essas curvas dentro da propria gravacao ou de um comando. A leitura a mais posta no fim de `ViarioCivilSuper.Gravar` (8202620) e precaucao: sozinha nao mudou o resultado.
- Rodadas no CAMELO: sem tela, 672 OK e 0 FALHA em fd272d3, e de novo as tres rodadas da superelevacao em 8202620 (509 OK); com o mouse, `ZZARRASTE` com 299 OK e 0 FALHA (59b323a) e `ZZV3DROTEIRO` com 24 OK. O Panorama nao abriu em nenhum relatorio nem foto. Fotos em `G:\Meu Drive\Civil3D2026Plugin\diag\viario-tela\2.229.3-*`.
- Entregue as 18h59 com o Civil fechado, compilada de 8202620: `atual\Civil3D2026Plugin.dll` com 7.680.512 bytes, SHA-256 `1cb6efb44256ba125319ff52ff0b2eba99ca3127868d3a3ec1b7dfde3fac7622`. A 2.229.1, oficial ate entao, esta em `versoes\2.229.1`. As 48 DLLs numeradas antigas que so existiam na pasta `dll` da FDX foram guardadas em `versoes\<versao>\` (as outras 7 ja estavam la). Com isso a copia de guarda feita antes da entrega da 2.229.1, em `C:\Temp\hydro-build\teste-viario\guardado\dll-fdx-antes-2.229.1`, foi desfeita: as 6 DLLs de outros plugins que restavam nela conferiam, por nome e SHA-256, com as da pasta da FDX.
- Roteiro: acusa o Panorama (no comeco, depois de cada mudanca e no fim), escreve quem pediu cada trava de fora de comando, confere antes de cada tecla que o Windows deixa mexer no cursor e julga o rotulo pela parte a vista. `ZZV3DROTEIRO`: com o relogio do roteiro parado o Civil fica em 7% de um nucleo e uma volta do Idle do Viario custa 0,010 ms; os 92 a 106% de antes eram do relogio do proprio roteiro.
- Achados: o Civil nao reabre o Panorama de uma sessao para a outra; `Event.Log` escreve no Event Viewer, mas nao ha API para ler os eventos; no CAMELO um desenho novo leva 40 s para abrir, sem nenhuma linha do plugin no log nesse tempo; o mouse e o teclado do CAMELO tambem controlam outro computador (Mouse Without Borders), e com o cursor la o Windows recusa `SetCursorPos`: o roteiro para sem clicar nem digitar.
- Em 26/12 as 17h30 o Heyvid deixou usar o mouse e a tela do CAMELO para teste sempre que precisar. Nao cobre mexer em configuracao dele nem fechar um Civil dele com desenho por salvar.
- Bancada do CAMELO (`C:\Temp\hydro-build\teste-viario`, 264 MB): ficou montada para a proxima vez. Em `tela\resultado` ficaram a ultima rodada (`190823-arraste`) e sete antigas, das 16h12 as 17h40, cujos relatorios so existem ali; as fotos, quase todas, estao tambem no G:, em `diag\viario-tela`.
- Pendencias: nenhuma nesta frente. Do relatorio do Autodesk Forma, ele ainda nao aprovou: parada de onibus e avanco de calcada, varredura de veiculo, comparar alternativas e importar vias de GIS.

---

## 26/12/2026 - nuvem e CAMELO - 2.229.1 e 2.229.2 (Viario 0.23.2): teste com o mouse num Civil com janela

- Quem testa na tela e o Claude. O `ZZARRASTE` (`tests/viario/civil/tela/Arraste.cs`, README ao lado) mexe no mouse e no teclado de verdade num Civil aberto so para isso no CAMELO, pela sessao Remote Control, com o computador parado. O Heyvid liberou o PC para este teste em 26/12 ("pode usar a vontade, fechar etc"); vale para esta vez, nao e permissao permanente. As partes do painel tambem rodam sem o Civil, no Wine (`ensaio.sh` da bancada da nuvem: 24 OK).
- 2.229.1 (a86601c): dois defeitos achados ao preparar o roteiro. Clique que so escolhe usava o ponto do Object Snap (`Infrastructure/SemOsnap.cs`, DEVELOPMENT 7.2), e a face em pe do meio-fio da vista 3D nao tinha dono.
- Rodada na tela da 2.229.1 (CAMELO, 16h05): 259 OK e 9 FALHA, sem erro no log do plugin. (1) Seis falhas: cada mudanca feita no painel 3D pedia dois `U`, so no desenho com os objetos do Civil; cada mudanca grava uma vez so e o primeiro `U` nao desfaz nada. (2) Tres falhas eram do roteiro: o menu do grip multifuncional do AutoCAD abria com o cursor parado em cima do grip e segurava a fila de comandos. (3) Vista 3D vazia durante o `C3DVIARIOPONTO`. (4) Rotulo do cursor cortado e apagado.
- 2.229.2 (6bb52ad): `ViarioPanel.Relevo.Enquadrar` usa a elevacao do eixo mais perto quando a caixa da previa nao alcanca nenhum eixo. `Tela` (`ViarioPontosCommands.cs`) pinta com linhas e mede a caixa pelo texto, porque no jig o AutoCAD mostra a 50% o que e preenchimento (DEVELOPMENT 7.3). `ViarioCivilRelevo.Conferir` so trava o documento quando ha o que gravar (`EmDia`, e `ViarioCivilProfiles.Acompanhar` com `olhar: true`): a trava vazia fora de um comando e a suspeita do passo vazio do Undo. O aviso do corte quebra em linhas. `tools/Copy-DllFdx.ps1` guarda as versionadas antigas em `versoes` antes de tira-las da pasta da FDX (a entrega da 2.229.1 tirou 62 de la; a copia de guarda feita no CAMELO ja foi desfeita, ver a entrada de cima).
- Roteiro: anota cada `DocumentLockModeChanged` entre a mudanca e o `U`, le a linha de comando depois de cada `U` (`Internal.Utils.GetLastCommandLines`), mede o `U` logo depois de uma mudanca e com uma trava vazia antes, fecha um menu `#32768` aberto, e le os pixels da tela (`RotuloNaTela`, `MarcaNaTela`).
- Achados: o Object Snap do Heyvid e 7407 e o Dynamic Input fica ligado; a sessao Remote Control enxerga um registro virtual (la o OSMODE vem 0), entao o roteiro liga as variaveis por conta propria e devolve no fim. `DocumentLockModeChangedEventArgs` tem `MyPreviousMode` e `MyCurrentMode` (nao existe `MyNewMode`).
- Pendencias: nenhuma aqui. A 2.229.2 nao foi entregue: ver a entrada de cima.

---

## 26/12/2026 - nuvem - 2.229.0 (Viario 0.23.0): superelevacao das curvas

- `C3DVIARIOSUPER` na planta, seta e quadradinhos na vista 3D, ficha da curva e aba do eixo no painel. E mais um elemento gravado no eixo (`AxisEventKind.Superelevacao`), preso a curva e nao a estaca: `ViarioSuper.Prender` casa as gravadas com as curvas que o eixo tem agora (ordem, lado, raio e lugar).
- C# puro, com testes: `ViarioSuper.cs` (taxa e transicao pela norma, estacas criticas, caimento de cada lado em qualquer estaca). `ViarioRelevo.Caimento` e o unico lugar que as elevacoes perguntam, entao malha, Surface, Profiles, intersecoes, rotulos e corte acompanham. `ViarioResult.ComSuper` troca so a superelevacao, sem refazer a planta (numa rede de 800 vias a planta leva 0,3 s; assim o arraste no 3D nao espera).
- No Civil: `ViarioCivilSuper.cs` (Superelevation nativa) e `ViarioCivilProfiles` (Profile do bordo com um caimento por estaca).
- Greide que acompanha o eixo: a conta e `ViarioPerfis.NoEixoNovo` (C# puro: compara o caminho antigo com o novo, pelas duas pontas), e quem grava e `ViarioCivilProfiles.Acompanhar`, chamado pelo `ViarioCivilRelevo.Gravar` antes de ler as elevacoes. `ViarioCivil.Sync` guarda o caminho e as PVIs antes de refazer o alinhamento (`Report.Antes`), e a marca do Greide guarda a estaca inicial e a impressao das PVIs que o plugin lancou. Com o eixo sendo puxado, a vista 3D pergunta ao `ViarioCivilProfiles.Previsto`.
- Os eixos dos objetos do Civil e das elevacoes sao sempre os de `ViarioResult.Axes` (com a ponta quase encostada levada ate o outro eixo), nunca os desenhados: a estaca de um ponto tem de ser a mesma na rede, no alinhamento e no Profile. As funcoes nem recebem mais os desenhados.
- `Entities.Clear()` num Alignment volta a estaca inicial para zero; `BuildEntities` devolve a que ele tinha.
- Achados da API do Civil 2026, medidos com `tests/viario/civil/SondaSuper.cs` e `SondaCorredor.cs`: caimento e fracao, negativo quando desce do eixo para o bordo; o Civil cria sozinho uma curva por arco e as estacas Begin e End alignment, com zero; refazer a geometria apaga as outras, e a colecao vem vazia ate alguem ler `SuperelevationCurves.Count`; `Profile.OffsetParameters.Stations` aceita um caimento por estaca (a estaca e a do eixo pai) e o perfil so acompanha no fim do comando; LaneSuperelevationAOR, LaneOutsideSuperMultiLayer e LaneOutsideSuperWithWidening seguem o Alignment com diferenca 0,00000, e a BasicLane ignora.
- Conferida sem tela no CAMELO (`tests/viario/civil`, nove rodadas em e08baad: 672 OK, 0 falhas) e entregue so como DLL numerada (Civil dele aberto).
- Pendencias: teste do Heyvid na tela (puxar a seta e os quadradinhos com o mouse; previa na planta).

---

## 26/12/2026 - nuvem - 2.228.0 (Viario 0.22.0): ponto de alargamento arrastado no meio-fio

- `C3DVIARIOPONTO` na planta, quadradinhos laranja na vista 3D e tabela na ficha do painel. O alargamento e mais um elemento gravado no eixo (`AxisEventKind.Pontos`), entao hachura, cotas, sinalizacao, malha 3D e Surface acompanham sem codigo proprio.
- C# puro, com testes: `ViarioContorno.cs` (a linha do meio-fio com as retas e os arcos concordados, e as paralelas dela), `ViarioPontos.cs` (pegar, mover, ler numero digitado) e `ViarioPerfis.Bordo` (Profile de um bordo cuja distancia ao eixo varia).
- No Civil, um lado com pontos deixa de ser offset dinamico (as regioes de alargamento do Civil nao dao conta de qualquer forma) e vira alinhamento com a linha propria, refeito no mesmo objeto: Profile e target de Corridor continuam ligados. Metodo `LINHA` na marca do alinhamento.
- Achados do AutoCAD, para outros comandos com jig de ponto: um numero digitado volta como ponto clicado a essa distancia da base, na direcao do cursor; se for a primeira resposta (script, ou digitado antes de o cursor mexer) nao ha direcao para comparar. A conta que separa numero, clique e coordenada esta em `ViarioPontos.Digitada`. "3,5" vira a coordenada (3, 5). Texto livre so chega com `AcceptOtherInputString`, como `PromptStatus.Other`, dentro do Sampler.
- Conferida sem tela no CAMELO (`tests/viario/civil`: casos dos pontos mais a regressao das versoes anteriores, 158 OK, 0 falhas) e entregue so como DLL numerada (Civil dele aberto).
- Pendencias: teste do Heyvid na tela (arraste com o mouse na planta e no 3D).

---

## 26/12/2026 - nuvem - 2.227.0 (Viario 0.21.0): Surface da rede e Profiles das intersecoes no Civil

- `C3DVIARIOCIVIL > Surface` grava a rede em 3D numa TIN Surface, e `Perfis` ganhou o greide amarrado nas principais e os curb returns. Tudo sai da mesma conta da vista 3D (`ViarioRelevo`) e acompanha a rede, o Greide e o terreno.
- C# puro, com testes: `ViarioPerfis.cs` (PVIs com curva vertical) e `ViarioSuperficie.cs` (pontos, breaklines e contornos). No Civil: `ViarioCivilRelevo.cs` (quando gravar e o que), `ViarioCivilSurface.cs` e `ViarioCivilProfiles.cs` (`Sync` = terreno e Greide, junto com os alinhamentos; `Amarrar` = o que depende das elevacoes).
- Achados da API do Civil 2026, medidos com `tests/viario/civil/Sonda.cs`: contorno Hide encostado na borda nao abre o furo (entra 1 mm na pista); contorno lancado com a Surface cheia recorta a malha a cada um, entao os contornos entram antes, sobre um retangulo provisorio, e os pontos por ultimo com `MoveToTop` (2,5 vezes mais rapido); o Civil recusa curva vertical numa PVI em linha com as vizinhas, entao entram todas as PVIs e so depois as curvas (`AddFreeSymmetricParabolaByPVIAndCurveLength`), e para reescrever o perfil as curvas saem antes das PVIs (com a curva presa, `RemoveAt` falha com "Cound not remove the first or the last PVI", que engana); quatro pontos num circulo so (dois cortes seguidos da via) deixam a TIN escolher a diagonal, e as que mudam a elevacao viram breakline (a diferenca chegava a 1 cm); o perfil offset dinamico so acompanha o pai no comando seguinte.
- `ViarioRelevoFonte` e uma so por desenho; o que o modulo calcula (perfis, bordos, a Surface dele) nao conta como mudanca do terreno nem do greide, senao a conta andaria em circulo.
- Conferida em tres rodadas sem tela no CAMELO (`tests/viario/civil`, casos A a D, 0 falhas em edff17f) e entregue so como DLL numerada (Civil dele aberto).
- Pendencias: teste do Heyvid na tela; depois, ponto de alargamento arrastado no bordo e superelevacao.

---

## 26/12/2026 - nuvem - 2.226.1 (Viario 0.20.1, PEDs 1.4.1): gravacao das opcoes de elevacao

- O teste sem tela da 2.226.0 no CAMELO (`tests/viario/civil/Teste3D.cs`) conferiu as elevacoes por Profile e Surface, o Undo e o encontro das vias, e achou um defeito: `StartOpenCloseTransaction` aberta para ler no meio de uma gravacao, e encerrada sem `Commit`, desfaz o registro novo da transacao de fora. Perdia o `RELEVO` (sempre que ele ainda nao existia), o `CONFIG` gravado junto e, no `C3DVIARIOCOPIAR`, a secao nova.
- Correcao: `Infrastructure/LeituraCurta.cs` (le pela transacao aberta; regra em `docs/DEVELOPMENT.md` 7.1), usada em `ViarioStore` e em `PedStore`. Varredura no plugin inteiro: o mesmo padrao so existia no Viario e no `PEDIMPORTAR`.
- `ViarioTransfer.CopyNetwork` separado do comando, para testar a copia sem tela. Testes novos: `ZZV3DGRAVAR`, `ZZV3DCOPIAR` e `ZZTRANSACOES`.
- Pendencias: teste do painel 3D na tela; versao seguinte = TinSurface e Profile dos curb returns acompanhando a rede.

---

## 26/12/2026 - nuvem - 2.226.0 (Viario 0.20.0): cruzamento em 3D ao vivo

- Continuacao da meta do Heyvid para o Viario (video do InfraGrid 3D). Painel com a vista 3D da rede (caixa 3D, `C3DVIARIO3D`), refeita durante o desenho e o arraste dos eixos, com raio, elevacao, rampa, caimento e ponto baixo; raio editavel no proprio 3D; via principal e ligacao (bordo ou eixo) por intersecao.
- C# puro (sem Civil, com testes): `ViarioRelevo.cs` (greides, encontro das vias, elevacao de cada linha), `ViarioTriangulacao.cs` (Delaunay com breaklines), `ViarioMalha.cs` (malha fechada com degraus do meio-fio), `ViarioCena3D.cs`, `ViarioRede3D.cs` (pacote pronto, rotulos, camera) e `ViarioQuadro3D.cs` (desenho por software com profundidade). WPF: `ViarioVista3D.cs`, `ViarioPanel.Relevo.cs`.
- Leitura do Civil em `ViarioRelevoFonte.cs`: layout profile do alinhamento do modulo ou de um alinhamento do projeto por cima do eixo; sem profile, Surface do terreno. Eventos em `ViarioSync` marcam o que mudou (alinhamento, profile, surface).
- Opcoes gravadas no Xrecord `RELEVO` do dicionario do modulo (fora da assinatura da rede: mudar nao refaz a planta).
- `ViarioEngine` passou a guardar a origem de cada linha (`LinePiece`, `TurnPiece`) sem mudar o resultado: 60 redes de teste identicas.
- Conferido na nuvem: 100 testes, painel aberto e usado fora do Civil (Wine), 80 redes ao acaso sem contorno aberto.
- Pendencias: teste sem tela dentro do Civil (Profile, Surface, gravacao); teste do Heyvid na tela; proxima versao = TinSurface e Profile dos curb returns acompanhando a rede; depois ponto de alargamento arrastado no bordo e superelevacao.

---

## 26/12/2026 - nuvem - 2.225.0 (Viario 0.19.0): secao por faixas e corte ao vivo

- Pesquisa do Autodesk Forma (Street Design) feita a pedido do Heyvid; ele escolheu comecar por "Secao por faixas + corte ao vivo". Meta dele para o Viario: video do InfraGrid 3D (cruzamento 3D que nasce ao desenhar a via); depois desta entrega vem o cruzamento em 3D ao vivo (elevacoes da rede pelo greide de cada eixo, amarracao no bordo ou no eixo da principal, Profile dos curb returns, Surface).
- Comandos `C3DVIARIOFAIXAS` e `C3DVIARIOCORTE`; painel com a caixa Corte. Codigo puro em `ViarioFaixas.cs` (modelo), `ViarioCorte.cs` (corte na estaca) e `ViarioPerfilDesenho.cs` (desenho cotado, usado pelo painel WPF e pela janela WinForms); `ViarioCorteAoVivo.cs` (PointMonitor + linha transiente), `ViarioPanel.Corte.cs` (painel).
- Gravacao: a composicao vai em campos novos no Xrecord da secao; versoes antigas do plugin leem a secao pela soma (pista, canteiro, calcada).
- Conferido na nuvem: compila sem erro e sem aviso novo; 43 testes em `tests/Viario.Engine.Tests`; 60 redes de teste com resultado identico ao da 2.224.3; janela de faixas aberta e usada fora do Civil (Wine) e o desenho do corte do painel fotografado.
- Pendencias: teste do Heyvid na tela (corte ao vivo no desenho, janela pelo comando, sinalizacao da secao por faixas).

---

## 22/12/2026 (tarde) - notebook (LAPTOP-11TNS6P8) - 2.221.0 e 2.222.1 (Pavimento 0.33.0 e 0.34.1)

- 2.221.0: `C3DPAVPROLONGAR` interativo (clique na faixa com previa ao vivo dos ganhos, clique nas areas, Enter; Todas = lista automatica). Corrigido o fim da Boa Ventura SL15 GEO (A5 +45,0 m2): a ponta anda pelo meio da faixa e cada linha segue do proprio fim; para onde comeca a rua que cruza. Conferido em copias (Boa Ventura GEO/PAV, SL13, SL21, SL11).
- 2.222.1: conferida a 2.222.0 da nuvem (diagrama com bands) na copia do VR742 pela bancada; grip de altura com band de Height proprio; "Propriedades do diagrama..." no botao direito. Foto da janela tirada fora do Civil (DrawToBitmap na bancada, `ZZKPB`).
- Pendente: campos proprios do Dynamic Input (Estaca/Extensao/Delta, `PavimentoCamposDyn.cs`) estao escritos e compilam, SEM commit, aguardando teste na tela. Tentativa as 13:58 falhou: o 2o Civil abriu noutro monitor e o clique/texto do teste cairam no Explorador de Layouts do Civil do Heyvid (sem efeito visivel no log). Proximo teste so quando ele disser que largou o computador, levando a janela de teste para o monitor certo e tirando um screenshot de tela cheia antes do primeiro clique.
- Bancada: `ZZKNB` (candidatas do prolongar por faixa), `ZZKOB` (diagrama: info/gravar/forcar/mudar/gripN), `ZZKPB` (foto da janela do diagrama); `srcold` = bancada compilada com o codigo antigo (para comparar).

---

## 22/12/2026 - notebook (LAPTOP-11TNS6P8) - 2.218.1 a 2.220.0 (Pavimento 0.30.1 a 0.32.0)

- 2.218.1/2.218.2: cota diagonal no PED de baia (SL13). Causa: corte da ponta torta em milimetros, tomado 1 mm para dentro; agora a secao da ponta e a mais larga entre 0,01 e 0,05 m. Teste `PontaTortaDeMilimetrosNaoDaCotaDiagonal`.
- 2.219.0: Dynamic Input de estaca e extensao ao criar e editar trechos, em planta e no diagrama (`PavimentoEntradaEstaca.cs`). Conferido por script; o campo visual do DYN na tela ainda nao foi visto (o Heyvid estava usando o PC).
- 2.220.0: `C3DPAVPROLONGAR` (Prolongar faixas): prolongamento pela paralela (SL13 fim da obra, SL21 inicio da F4), baia inteira na faixa adicional (SL13 A16 -> F9) e pontas da via com os raios (Boa Ventura inicio, SL11 fim). Numeros em CHANGELOG e PAVIMENTO-PLANO 7.24.
- Bancada: copias com xrefs em `C:\Temp\hydro-build\teste-pavimento\mir` (SL13, SL11, Boa Ventura em `mir\bv`, com a sinalizacao copiada) e `tc\w\4` (SL21). A copia da Boa Ventura (`7 BOAVENTURA\VR742-PB-SL12-PAV-PLA-001-R00.dwg`) estava com a Configuracao do Visconde de Ibituruna; na bancada foi trocada para o Corridor 15_RBC_16_RJG_SPLIT e o Alignment 2_R_BOA_VENTURA_C.
- Pendencias: teste visual do campo DYN num segundo Civil; "Ignorar linha" (clicar numa linha do xref para ela nao dividir); "fora da numeracao" manual pelo botao direito.

---

## 21/12/2026 (tarde) - nuvem - 2.214.0 (Pavimento 0.26.0): Text style dos textos das faixas

- Textos das faixas com Text style `PAV-FAIXAS` (criado em Arial se nao existir, nunca sobrescrito) e sem fonte dentro do conteudo. So `PavimentoAnotacoes.cs`.
- `PAV-DIVISA` e `PAV-BORDO` sem plotar e com VP Freeze em todas as viewports (`PavimentoCommands.LayersDeApoio`, chamado no Reler).
- Pendencias: build, conferencia na copia (textos antigos refeitos uma vez, mudar o estilo muda todos, previa do jig) e entrega no notebook.

## 21/12/2026 (fim da manha) - nuvem - 2.210.0 (Pavimento 0.24.0): arraste toma o lugar do vizinho

- Pedido do Heyvid: com a via toda preenchida o grip nao servia. Agora inicio, fim e mover so param na ponta da faixa e os vizinhos da mesma faixa e limite encolhem; coberto inteiro e apagado; ao mover, o encostado de tras acompanha. Vale tambem para a estaca digitada no botao direito.
- Regra em `Calc/ArrasteTrecho.cs` (8 testes, 85 no total). So compilado na nuvem.
- Pendencias: build, conferencia na copia (diagrama e planta, U, tempos do arraste) e entrega no notebook. O notebook esta com a ciclovia fora da numeracao e o "Ignorar linha" (versao seguinte).

## 21/12/2026 (manha) - nuvem - 2.203.0 e 2.204.0 (Pavimento 0.17.0 e 0.18.0)

- 2.203.0: cotas das placas do PED pelo eixo e estaca digitada com soma (33+18,87+20). Entregue pelo notebook, so numerada (Civil dele aberto).
- 2.204.0: `C3DPAVTEXTOFAIXAS` (texto das faixas no DWG, com prefixo na numeracao, refeito quando a faixa e renumerada) e `C3DPAVLEGENDA` (legenda das solucoes em uso, refeita com os trechos). Arquivo novo `PavimentoAnotacoes.cs`. Detalhes em docs/PAVIMENTO-PLANO.md 7.19.
- 2.204.0 entregue pelo notebook, so numerada. 2.205.0: texto da faixa inserido por clique com previa no cursor (`PavimentoTextoFaixaJig`), opcao Todas para o automatico.
- Pendencias: 2.205.0 so compilada na nuvem; falta build, conferencia do jig (tempo da previa) e entrega no notebook. Sem resposta dele: o que e o "dr back"; placas de 5,00 exatos com sobra x placas iguais.

## 20/12/2026 (noite, 3) - nuvem - 2.200.3 e 2.201.0 (Pavimento 0.14.3 e 0.15.0): edicao pelo diagrama

- 2.200.3: grips vermelhos tipo Corridor e texto da barra medido no desenho (entregue pelo notebook, DLL oficial).
- 2.201.0: losango na divisa de trechos vizinhos, trecho para no vizinho, planta ao vivo no arraste, cores do plugin nos grips, clique em qualquer ponto da barra, mais itens no botao direito, grips na moldura do diagrama. Detalhes no CHANGELOG e em docs/PAVIMENTO-PLANO.md 7.17.
- So compilado e com os 55 testes de calculo na nuvem; build, conferencia e teste em tela ficam com o notebook.
- Pendente: os mesmos grips nas hachuras em planta (pedido do Heyvid, versao seguinte).


## 20/12/2026 (noite, 2) - LAPTOP-11TNS6P8 - 2.200.2 (Pavimento 0.14.2): grips visiveis e edicao rapida

- Grips do diagrama: provado em tela (4 modos de teste) que o Civil 2026 nao desenha GripData de programa numa Hatch, nem com o desenho padrao; os grips funcionam (hover Stretch, arraste) mas ficam invisiveis. Solucao: `PavimentoGripMarcas.cs` desenha setas e quadrado como transient enquanto a barra esta selecionada (GRIPCOLOR/GRIPHOVER/GRIPSIZE, refeitos no zoom).
- Menu do botao direito agora dentro do submenu Pavimento; linha do tracking fina (1 px) na vista onde o cursor nao esta.
- Lentidao: log mostrou 27 s por edicao, 15 s no Property Set (Hatch.Area lido porque a lista do trecho conta as linhas das pontas). Corrigido: so le a area com mais de uma hachura, so atualiza trechos mexidos, hachuras reaproveitadas no redesenho. Bancada: 2,5 s para 0,04-0,1 s por arraste. Tempos vao para o log.
- Prints em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-tela-2.200.2`. Entregue so numerada (Civil dele aberto), sha 93a9d114785b.
- Pendente: print do arraste com previa (Shift preso na automacao travou os cliques); confirmar em tela o tempo novo; clique dentro da barra nao selecionou no teste; quadrado do meio fica sobre o texto da barra; regra do vizinho (parar ou empurrar) espera o Heyvid.

## 20/12/2026 (noite) - LAPTOP-11TNS6P8 - teste em tela da 2.200.0 (diagrama: grips, menu, tracking) e 2.200.1

- O teste foi feito num Civil meu, aberto so com uma copia do VR742 em C:\Temp. Fotos em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-tela-2.200.0`.
- Funcionou: station tracking logo ao abrir, nos dois sentidos; arraste do grip com previa, U desfaz; menu do botao direito com troca de solucao; mascara dos textos.
- Defeito aberto: os grips da barra nao aparecem na tela (o hit e o STRETCH funcionam). Tamanho (log: 1,311 = 5 px), escala de DPI e `return false` no ViewportDraw foram testados e nenhum fez o grip aparecer. Tambem testei registrar o menu uma vez e preencher no Popup, sem efeito nos grips.
  - Os experimentos estao guardados fora do git, em scratchpad/Edicao-experimentos.cs.
  - Proxima ideia: testar sem o GripOverrule (os grips padrao da Hatch aparecem?) e com o `GripData` sem `ViewportDraw`.
- Outros pontos: clicar na barra as vezes abre a janela de selecao; cada edicao leva 15 a 26 s; o menu fica sem titulo; a linha do tracking fica grossa no diagrama com o cursor na planta.
- 2.200.1 (so o tamanho do grip pelo GetGripPoints e o log): entregue numerada (sha 05df13806deb), commit 729aaad.
- Pendente com o Heyvid: o grip para no vizinho ou empurra o vizinho; a origem dos dados FWD e a linha CORTE.

---

## 20/12/2026 (noite) - nuvem - 2.200.0 Pavimento 0.14.0: grips e botao direito no diagrama linear

- Pedido do Heyvid (19h26). Novo `PavimentoDiagramaEdicao.cs` (`PavimentoEdicao`, `PavimentoDiagramaGrips`,
  `PavimentoMenuContexto`); tracking ligado ao abrir o desenho (`PavimentoTracking.Iniciar`, `PavimentoReader.EixoDe`,
  `PavimentoStore.TemDados`); mascara de fundo no texto das barras; gancho no `PluginApplication`.
- Nuvem: 0 erros, 55 testes. NADA rodou no Civil, e grip e menu so se testam com tela. Pendente no notebook: build, teste em
  tela (arrastar cada grip, previa da copia, U, Osnap, menu do botao direito na barra e na hachura, tracking ao abrir o
  DWG sem comando) e entrega.


## 20/12/2026 (noite, 2) - LAPTOP-11TNS6P8 - teste na tela do diagrama linear (2.199.1)

- Abri um Civil só com a cópia `C:\Temp\hydro-build\teste-pavimento\vr\TELA3-VR742.dwg` e a 2.199.1 (o Civil do Heyvid estava fechado). Fechei só esse processo no fim.
- Fotos em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-tela-2.199.1` (1 a 7):
  - 1: o diagrama inteiro;
  - 2, 4: zoom de ~30 estacas;
  - 3, 6: as dicas do tracking;
  - 5: a linha magenta no diagrama com o cursor na via;
  - 7: o Property Set na paleta Properties.
- Visto e ok:
  - título, régua ESTACAS em cima e embaixo, FAIXA 1-9 e ÁREAS, barras SOLID nas cores das soluções;
  - Station tracking: o cursor na planta põe a linha magenta fina no diagrama; o cursor no diagrama mostra a dica com a estaca e o trecho (solução, faixa, limite, estacas, extensão e área). Não pesou;
  - Property Set `C3D_PAVIMENTO_DIAGRAMA` completo no hatch da barra, com valores coerentes.
- Gosto (só relatado):
  - o texto 1.5 das barras e os códigos das áreas ficam pequenos e com pouco contraste sobre o verde e o laranja;
  - na paleta, Descricao e Camadas ficam cortadas.
- Não deu para ver: o botão do painel e o ícone (o mouse passou a ser movido por outra mão e parei), Alargamento sobre faixa inteira de perto e a convivência com C3DPAVTRECHO.
- Nenhum defeito para corrigir; sem versão nova.

## 20/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - teste do diagrama linear (2.199.0, nuvem) e 2.199.1

- Diagrama linear no DWG (`C3DPAVDIAGRAMA`, código da nuvem) testado na bancada (cópia do VR742, sem tela): 672 entidades, 12 linhas (9 faixas + 3 de áreas), 56 barras com o Property Set `C3D_PAVIMENTO_DIAGRAMA` iguais aos trechos e todas na estaca e na linha certas; MText MiddleLeft centrado na altura.
- Dinâmico: alterar estaca final, trocar solução, apagar e criar trecho refazem o diagrama em 20 a 36 ms por gravação; gravação sem mudança não refaz (handles iguais). MOVE do diagrama + alteração redesenha no lugar novo; apagar o retângulo de fora + alteração apaga o resto e zera `Diagrama`; U volta dados e desenho juntos; reabrir o DWG mantém os handles e Enter no comando redesenha. O DWG não cresce visivelmente (71,9 MB salvo contra 74,4 MB do original).
- Atenção para teste: a gravação só refaz o diagrama com o modelo das faixas lido (`Garantir`); no fluxo normal (painel, comandos) ele já está lido.
- Tracking: só a lógica (Projetar 2000 pontos em 6 ms, BarraEm 2000 em 9 ms). Sem tela: linha transiente, dica, peso do cursor e convivência com `C3DPAVTRECHO` não vistos. Foto também não (PNGOUT e plot em PNG saem em branco no Civil sem janela).
- 2.199.1 / Pavimento 0.13.1: `C3DPAVSELECIONAR` (e apagar pela seleção) aceita a barra do diagrama (`TrechoDaBarra`); antes só a hachura da planta. Conferido na bancada. Entregue (Civil fechado: também a oficial e a FDX).
- Bancada: `srcui/Teste18.cs` (ZZD1 conferência, ZZD2 alterações, ZZD4 apaga âncora, ZZD5 relê, ZZD6 pré-seleciona barra, ZZD8 plot PNG, ZZD9 custo do tracking).

## 20/12/2026 (tarde) - nuvem - 2.199.0 Pavimento 0.13.0: diagrama linear no DWG

- Pedido do Heyvid (17h30): diagrama linear dinamico no DWG, com Property Set e station tracking. Escrito na nuvem:
  `Calc/DiagramaLinear.cs`, `PavimentoDiagramaDwg.cs`, `PavimentoTracking.cs`, comando `C3DPAVDIAGRAMA`, botao no painel,
  icone `pav-diagrama-dwg`, gancho em `PavimentoStore.Gravar`. Medidas da LISP DIAGLIN (levantadas pelo notebook).
- Nuvem: 0 erros, 55 testes. NADA rodou no Civil. Pendente no notebook: build, teste na copia (desenhar, mudar um trecho e
  ver a barra mudar, mover o diagrama, U, Property Set da barra, tracking em tela) e entrega da DLL.
- Nao feito: linhas SEGMENTOS/CORTE/IGG/SONDAGENS (faltam os segmentos homogeneos no modulo), divisao por pista.


## 20/12/2026 (tarde) - trabalho (LAPTOP-11TNS6P8) - teste na tela da 2.198.0 e 2.198.1 (Esc nos solidos)

- Teste com mouse num Civil aberto só com a cópia `C:\Temp\hydro-build\teste-pavimento\vr\TELA2-VR742.dwg` (o Civil do Heyvid estava fechado; o original não foi tocado). Fotos em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-tela-2.198.0`.
- OK: `C3DPAVHACHURA` + Property Set `C3D_PAVIMENTO_TRECHO` na paleta Properties (aba Extended Data); `C3DIFC` com o grupo "Camadas do pavimento" (Tipo 1: 6 sólidos, 1,8 MB, ~50 s; A: 12 sólidos, 7,6 MB, ~6 min), nada sobra no desenho; painel: ordenar coluna, seleção leva visor e diagrama, Propriedades.
- Defeito: Esc não interrompia a criação dos sólidos (UserBreak não via a tecla). 2.198.1 / Pavimento 0.12.1: `PavimentoEsc` lê o Esc da fila de teclas entre trechos. Testado: cancela em ~5 s, nada exportado, sem sólido nem layer. Entregue (Civil fechado: também a DLL oficial do `atual` e da FDX).
- Visto e não corrigido: depois do `C3DIFC` a paleta Properties continua mostrando "3D Solid (n)" dos sólidos já apagados (é o IFCEXPORT da Autodesk que os seleciona; some ao selecionar outra coisa). As mensagens "k/n: trecho..." não aparecem na linha de comando durante a criação (o Civil não redesenha).
- Pendente: ele escolher o próximo item (segmentos FWD, detalhes do PED, quantitativos, diagrama no DWG).

## 20/12/2026 (madrugada) - trabalho (LAPTOP-11TNS6P8) - 2.198.0 Pavimento 0.12.0 / IFC 1.8.0: dados nas hachuras, solido so no IFC

- Pedido do Heyvid: no DWG so a hachura, com as propriedades nela; solido em ultimo caso e na exportacao do IFC.
- Property Set `C3D_PAVIMENTO_TRECHO` nas hachuras, conferido em `PavimentoStore.Gravar` (`PavimentoPropriedades.cs`). Copia do VR742-PLA-001: 56 de 56 hachuras, dados iguais aos do painel, 1 a 2 ms por gravacao; U desfaz.
- `C3DIFC`: grupo "Camadas do pavimento" (`PavimentoIfc.cs`). Os 56 trechos: 103 solidos, 103 IfcCourse com `C3D_PAVIMENTO`, 4858,07 m3, IFC de 25 MB, uns 9 minutos (3,5 dos solidos e 5,5 da extensao da Autodesk). Depois: nenhum solido, surface temporaria ou layer novo no desenho. Cancelar no meio deixa o desenho como estava.
- A extensao da Autodesk NAO exporta Hatch (73 objetos dos layers das hachuras: nenhum elemento no .ifc).
- Espessuras de D e PED eram de teste, so na copia. Civil aberto: so a DLL com numero. Saidas em `diag\pavimento\teste-2.198.0`. **Nao testado:** no Civil com mouse (janela ate Exportar, tecla Esc, Properties e Schedule Table com a hachura); IFC aberto num visualizador.

## 20/12/2026 (madrugada) - trabalho (LAPTOP-11TNS6P8) - 2.197.1 Pavimento 0.11.1: solidos das camadas testados, corrigidos e entregues

- A 2.197.0 criava os solidos na altura errada (`CreateSolidsAtDepth` positivo SOBE a partir da surface), nao gerava 17 dos 56 trechos e em 2 dava volume muito maior sem avisar (contorno com vertice a cada poucos centimetros). Corrigido na 2.197.1 (ver CHANGELOG). A receita que o notebook passou antes nao tinha conferido a altura.
- Copia do VR742-PLA-001 das 23h33, com camadas de teste em PED, D e Implantacao (so na copia): 56 trechos, 103 solidos, 4858,07 m3 contra 4858,99 esperados, 209 s. Pior trecho: T47, 0,35 % a menos (contorno recuado 5 mm). 19 trechos de Alargamento: 54 solidos, volume certo, 14 s.
- Gerar de novo troca, Apagar apaga, U desfaz solidos, layers e definicao do Property Set; nenhuma surface temporaria fica.
- **O DWG cresce muito:** 72 MB para 268 MB com os 103 solidos (as faces seguem os triangulos da TOPO).
- 0 erros, 53 de 53. Civil aberto: so a DLL com numero. Saidas em `diag\pavimento\teste-2.197.1`. **Nao testado:** com mouse no Civil; aspecto em planta e com C3DOCULTARPLANTA; Esc no meio; janela de surfaces dentro do comando.

## 20/12/2026 - nuvem (Claude) - 2.197.0 Pavimento 0.11.0: solidos 3D das camadas

- `PavimentoSolidos.cs` (gerador + Property Set), `PavimentoCommands.Solidos/GerarSolidos`, `PavimentoDialogos.CriarSurfaces`, botao e icone `pav-solidos`. Receita vinda da pesquisa do notebook (teste-2.195.1\console-solidos.txt).
- Nuvem: so compilacao (0 erros) e 53 testes. NADA rodou no Civil. Pontos de risco a testar: contorno nao fechado no AddBoundaries, furo com Hide, RaiseSurface na mesma surface temporaria, trecho que cruza duas surfaces (cola as duas), Erase da temporaria, tempo total, Property Set.
- No desenho dele D, PED e Implantacao nao tem camadas com espessura: esses trechos nao geram solido ate ele cadastrar.

## 20/12/2026 (madrugada) - CAMELO - 2.196.0 C3DORDEMFILL testado sem tela e entregue

- Build Release x64 net8: 0 erros, 11 avisos antigos, nenhum no modulo. `ValidateProject` OK. `LayerDoFill` certo (`ShapeStyle.GetDisplayStylePlan(ShapeDisplayStyleType.AreaFill).Layer`).
- Teste no accoreconsole com DLL so do modulo (a principal nao carrega la), em copias do viaduto em `C:\Temp\hydro-build\teste-ordem-fill` (`src\mod`, `run196.sh`). Ordem AZUL > P-PAV > HATCH > VERMELHO: barreira azul por cima dos dois lados, pre-laje embaixo da laje. Ordem invertida, U, rebuild e salvar/reabrir certos; `Civil` volta igual ao original, pixel a pixel.
- Corrigido: as 712 linhas do Corridor na Defpoints sumiam do plot (o EXPLODE as devolve como objeto solto nessa layer; o Civil plota mesmo com ela desligada, congelada ou sem plotagem). Passam para a layer do Corridor.
- As faixas da pre-laje ainda aparecem atraves da laje: a layer P-PAV tem 50% de transparencia. Com 0 somem (conferido na copia; DWG do Heyvid nao mexido).
- Ao reabrir, o desenho reordenado entra no Idle; plot antes disso sai na ordem do Civil. No console o Idle foi chamado na mao.
- No teste, o osnap pegou pontos diferentes no Corridor redesenhado: conferir em tela.
- Entrega com o Civil aberto: so DLLs numeradas. Nao testado: janela, Idle real, selecao/osnap na tela, viewport de prancha, Publish. Imagens em `G:\Meu Drive\Civil3D2026Plugin\diag\ordem-fill`.

## 20/12/2026 (madrugada) - trabalho (LAPTOP-11TNS6P8) - 2.195.1 Pavimento 0.10.1 testado sem tela e entregue

- Copia do VR742-PLA-001 das 23h33: 29 itens, 18 marcados e 11 desmarcados (menos de 3 m2). Lancados 18 trechos, 560,8 m2; soma 34516,99 m2 = 34160,68 + 254,63 (areas) + 101,77 (faixa 7), com 0,09 de diferenca. Todas as hachuras com Area, inclusive A25 e A38. De novo: so os 11 desmarcados. U volta aos 56 / 34160,68.
- Estacas das areas agora curtas (A16: 79+02,57 a 79+05,88; A12: 58+14,83 a 58+17,73). LimpezaDaFatia 0,002 basta; 0,005, 0,01 e 0,02 tambem resolvem. Maior mudanca de area: 0,03 m2 (A6).
- A conta continua levando 44 s com os tres Corridors.
- Painel: quadro de 260, sem barra horizontal nele; na largura padrao (900) a Extensao voltou a caber, Area e Limite ainda nao. Com filtro, a linha Total some.
- 0 erros, 53 de 53. Civil aberto: so a DLL com numero. Saidas em `diag\pavimento\teste-2.195.1`. **Nao testado:** com mouse no Civil; cursor de espera.
- Para os solidos das camadas (experiencia em copia, nada no plugin): o DWG tem TOPO-WALDYR_SOEIRO_KM_01, 02 e 03, TinSurface por data shortcut. Copiar a TOPO numa TinSurface nova com PasteSurface, recortar com boundary Outer **nao destrutivo** e usar CreateSolidsAtDepth funcionou no PED 14 (3,029 m3, igual a area x 5 cm).

## 20/12/2026 - nuvem (Claude) - 2.195.1 Pavimento 0.10.1: acertos do teste da 2.195.0

- Do relato do notebook: espera sem aviso (43 s), Hatch sem Area na A25 e A38, estacas das areas, fiapos, quadro largo demais, tres totais diferentes. Corrigido como no CHANGELOG. A lentidao em si nao foi atacada (FatiaNovaArea 0,5 a 2 s por area).
- Nuvem: 0 erros, 53 testes (KM 01: 8 itens, 313,04 m2). A25 e A38 so conferiveis no notebook.

## 20/12/2026 (madrugada) - trabalho (LAPTOP-11TNS6P8) - 2.195.0 Pavimento 0.10.0 (com a 2.194.0) testado sem tela e entregue

- **Implantacao na via toda** (codigo da 2.194.0), copia do VR742-PLA-001 salvo as 23h33: 29 trechos, 585,06 m2. Soma final 34536,66 m2 = 34160,68 + 274,32 (areas) + 101,77 (faixa 7), com 0,11 de diferenca. De novo: nada a propor. U volta aos 56 trechos. So KM 01: 9 trechos, 458,84 m2.
- A corrigir: (1) a conta leva 43 s com os tres Corridors, com o Civil parado; (2) as hachuras da A25 e da A38 ficam sem Area no AutoCAD (contorno que quase encosta em si mesmo, 0 a 0,9 mm), e C3DPAVHACHURA nao resolve; (3) na area a parte o trecho usa as estacas da area inteira, nao as do pavimento novo (A16: 111 m de trecho para ~6 m de pavimento novo); (4) ha fiapos nas bocas de rua (A12 1,33 m2; A24 1,98 m2).
- **Painel** (2.195.0), janela real fora da tela, nos dois temas: ordem, filtro, Total no fim, Propriedades e Camadas certos. Na largura padrao (900) o quadro esconde Extensao, Area e Limite da lista. As solucoes D, PED e Implantacao nao tem camadas: sem volume.
- 0 erros, 53 de 53. Civil aberto: so a DLL com numero (2.195.0; a 2.194.0 nao foi entregue separada). Saidas em `diag\pavimento\teste-2.195.0`. **Nao testado:** com mouse no Civil; menu Exibir > Propriedades; copiar do quadro.

## 20/12/2026 - nuvem (Claude) - 2.195.0 Pavimento 0.10.0: filtro por coluna e quadro Propriedades / Camadas

- So `PavimentoPanel.cs`: `LigarCabecalhos`, `MenuDoCabecalho`, `AplicarFiltros` (ListCollectionView: Filter + CustomSort), `MontarPropriedades`, `MostrarPropriedades`, `JuntasDosTrechos`. O filtro de texto usa `ViarioDialogos.CriarFiltroTexto`.
- Nuvem: so compilacao (0 erros). NADA de tela foi visto: escrito as cegas. Pendente: build, fotos do painel (tema claro e escuro, com filtro, ordem e o quadro), entrega.
- Nao feito do "acabamento": juntas na Planilha/Excel e barras de transferencia (falta a especificacao dele: diametro e espacamento).

## 20/12/2026 - nuvem (Claude) - 2.194.0 Pavimento 0.9.0: Implantacao na via toda

- Heyvid confirmou em tela (19/12 23h31) os tres Corridors e a importacao (56 trechos, 34.160,68 m2) e escolheu os proximos passos: Implantacao automatica, acabamento do painel, solidos 3D.
- `C3DPAVIMPLANTAR` (`Calc/Implantacao.cs`, `PavimentoCommands.Implantar`, `PavimentoDialogos.CriarImplantacao`, reaproveita `ImportarItens`). Dados do KM 01: 8 itens, 313,07 m2 (F1 63,86; F2 11,62; F3 22,38 e 1,17; F7 82,74; A5 5,15; A6 114,87; A7 11,29), 3,3 s.
- Nuvem: 0 erros, 53 testes. Nada rodou no Civil. Pendente: build, teste sem tela (KM 01 e tres Corridors) e entrega.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.193.2 Pavimento 0.8.2: faixas certas ao juntar Corridors

- Corrigida a ligacao falsa de 948 m entre bordos (CHANGELOG 2.193.2 e PAVIMENTO-PLANO 7.12). Com 2 e com 3 Corridors: F6 acaba em 20+01,00, trecho 14 da F4 = 843,62 m2, F4 com borda no bordo do pavimento de 57+15 a 60+04, faixas 1 a 9, F1 a F4 seguidas.
- So KM 01: numeros fixos iguais no DWG do Heyvid.
- Planilha inteira com os tres: 56 linhas = 56 trechos, 33846,95 m2 (era 33918,89). A diferenca de 71,94 m2 e toda na solucao A, nos trechos 42 e 48 da importacao. O 48 sai com uma hachura, com um furo de ~1,7 x 1,7 m em 60+06,34: falta pavimento do Corridor ali.
- Testes: 52. O novo le `waldyr-km01-km02-reduzido.json` pela variavel `PAVIMENTO_KM02` (arquivo em `diag\pavimento\teste-2.193.2`, fora do git); falha com o calculo da 2.193.1 e passa com o novo.
- Civil aberto: so a DLL com numero; a oficial segue 2.192.0. **Nao testado:** com mouse no Civil; a prancha dele com os novos data shortcuts.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.193.1 Pavimento 0.8.1 entregue; causa da F6/F4 achada

- Copia do VR742-PLA-001 (trechos 11 e 12 a mao): o PED 12 fica de 10+13,44 a 12+00,56; o resto da linha 45 (12+00,56 a 12+09,30) vem desmarcado. Entram 16 trechos, 8522,7 m2. Encurtados 20 m, os das linhas 39 e 50 continuam ate 35+10,86 e U desfaz.
- **Causa da F6/F4 (nao corrigida):** `OpcoesModelo.Guias.VaoMax = 1e9`. Com o KM 02, o bordo direito que parava em 271,73 e ligado a um bordo do KM 02 que comeca em 1219,99 (vao de 948 m). So com o KM 01 esse bordo emendava na divisa que vai ate 401,00. Em 395,34 a linha do vao cruza o bordo verdadeiro no meio da tira, e a F6 passa para a F4 (~13 m2).
- O mesmo vao alarga a F4 de 57+15,16 a 60+04,29 (6,30 m; o pavimento da pista vai ate ~7,1 de afastamento): entra um pedaco da boca da rua, e dali vem a 2a hachura (1,14 m2) do trecho 48.
- Conta refeita fora do Civil: com VaoMax 400 a F6 volta a 401,00, mas a F4 fica sem tira de 57+15 a 60+04; com 200 ou 100 a numeracao quebra nos vaos longos verdadeiros (172 e 313 m). Baixar o limite nao basta.
- 0 erros, 51 de 51. Civil aberto: so a DLL com numero; a oficial segue 2.192.0. Saidas e JSON reduzido em `diag\pavimento\teste-2.193.1`. **Nao testado:** com mouse no Civil.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.193.0 Pavimento 0.8.0: varios Corridors testado sem tela e entregue

- Copia do VR742-PLA-001 (salvo as 20h41, 2 trechos): numeros fixos iguais. Trechos encurtados 20 m em F3 e F4: a importacao os estica de volta, sem trecho novo, mesma area total (8639,85 m2 nas duas vezes), e U desfaz.
- **KM 01 + 02 + 03 juntos**, em copia do `PB_OFICINA_WALDYR_SOEIRO_KM_02_R00_V00.dwg` (tem os 3 Corridors, o Alignment `1_WALDIR_SOEIRO` e os mesmos 2 xrefs): faixas 1 a 4 seguidas de ~3+0 a ~142+0, sem vao, largura continua na emenda da 35+10, numeracao igual. Planilha inteira: 56 linhas = 56 trechos, 33918,9 m2, 8 s (leitura 9 s). KM por KM: 17, depois 15 novos + 4 continuados, depois 24 novos + 4 continuados.
- Ao somar o KM 02, a faixa 6 perdeu 13,0 m2 (fim de 20+01,00 para 19+15,34) e a faixa 4 ganhou 13,2 m2 ali; a hachura do trecho 14 ficou com a area antiga (843,62; agora 856,80) ate redesenhar. Causa nao investigada.
- 0 erros, nenhum aviso novo, 51 de 51 testes. Civil aberto: so a DLL com numero; a oficial segue 2.192.0. Saidas em `diag\pavimento\teste-2.193.0`.
- **Nao testado:** com mouse no Civil; a prancha dele com os novos Corridors por data shortcut.

## 20/12/2026 - nuvem (Claude) - 2.193.0 Pavimento 0.8.0: varios Corridors do mesmo viario

- Pedido do Heyvid: mais Corridors do mesmo viario (data shortcut), no mesmo Alignment. Configuracao com lista de marcar
  Corridors; o leitor soma todos. Importacao: pedaco que encosta em trecho da mesma linha/solucao continua o trecho.
- Nuvem: 0 erros, 51 testes. Nada rodou no Civil e nao ha DWG com dois Corridors para testar. Pendente: build, teste de
  nao regressao na copia do VR742-PLA-001 e entrega; teste real quando ele referenciar o segundo Corridor.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.192.1 Pavimento 0.7.1: testado sem tela e entregue

- Copia do VR742-PLA-001 com os 2 trechos dele, planilha real, accoreconsole: 16 trechos, 8522,7 m2. Linha 44 (D, faixa 4) entra cortada de 2+16,96 a 10+13,44 (462,4 m2). Linha 45 (PED) sobra so de 12+00,56 a 12+09,30 e vem desmarcada: esses 8,74 m da faixa 4 ficam sem solucao.
- U logo depois devolve os 2 trechos; importar de novo nao cria nada. Numeros fixos iguais. Janela com as linhas que entram primeiro, fotografada fora do Civil.
- 0 erros, nenhum aviso novo, 51 de 51 testes. Civil aberto: so a DLL com numero; a oficial segue 2.192.0. Saidas em `diag\pavimento\teste-2.192.1`.
- **Nao testado:** com mouse dentro do Civil.

## 20/12/2026 - nuvem (Claude) - 2.192.1 Pavimento 0.7.1: importacao corta em volta de trecho existente

- Achado do notebook no teste da 2.192.0: o trecho 12 do desenho (PED, faixa 4) derrubava as linhas 44 e 45 inteiras.
  `NotaImport.Conferir` agora tira da linha o que ja esta coberto e devolve os pedacos (`ItemImport.Marcar` = falso no pedaco
  menor que metade da linha). Janela com as linhas que entram primeiro.
- Nuvem: 0 erros, 51 testes. Nada rodou no Civil. Pendente: build, teste na copia com os 2 trechos dele e entrega.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.192.0 Pavimento 0.7.0: importacao da nota testada sem tela e entregue

- Copia do VR742-PLA-001 salvo as 20h41 (ja com 2 trechos dele: 11 Alargamento A na faixa 2 e 12 PED na faixa 4, 10+13,44 a 12+00,56), accoreconsole, FILEDIA 0, copia da planilha real.
- Como esta: 15 trechos, 8060,3 m2, em 0,5 s. Linhas 44 (D, 2+09,50 a 11+09,30) e 45 (PED, 11+09,30 a 12+09,30) ficam fora inteiras por causa do trecho 12. Sem os 2 trechos: 17 linhas, 8639,9 m2 (A 2665,4; D 5741,4; PED 233,1), 8 cortadas, 39 fora da via.
- PED sai com placas, juntas e cotas. U logo depois devolve tudo. Importar de novo: nada entra. Exportar, apagar e importar volta com as mesmas faixas, estacas, solucoes e limites (areas a 0,01 m2).
- 0 erros, nenhum aviso novo, 51 de 51 testes. Civil fechado: entrega normal, a DLL oficial agora e a 2.192.0. Saidas em `diag\pavimento\teste-2.192.0`.
- **Nao testado:** escolha do arquivo e janela dentro do Civil com mouse (a janela foi aberta e acionada por codigo, fora do Civil); criacao de solucao nova.

## 20/12/2026 - nuvem (Claude) - 2.192.0 Pavimento 0.7.0: importar a nota de servico

- Heyvid (19/12, 21h25): "consegue controlar o computador e reproduzir as solucoes que estao naquela planilha da waldyr soeiro? ou
  entao, ter uma forma de importar". Feita a importacao (controlar o Civil dele por cliques seria lento e mexeria no Civil em uso).
- `C3DPAVIMPORTAR` + botao no painel + janela de conferencia (WinForms, lista de marcar). Logica em `Calc/XlsxLeitor.cs` e
  `Calc/NotaImport.cs`; comando em `PavimentoCommands.cs` (`Importar`, `ImportarItens`); janela em `PavimentoDialogos.CriarImportacao`.
- Planilha real da Waldyr (56 linhas, 2+9,50 a 143+4,60, faixas 1 a 4) contra os dados do KM 01: 17 linhas entram (5 cortadas no
  comeco ou no fim da via, que vai de ~3+0 a 35+10), 39 ficam fora da via deste desenho. A planilha nao vai para o git
  (teste `PlanilhaReal` so roda com NOTA_XLSX=caminho).
- Conferido na nuvem: 0 erros de compilacao, sem aviso novo, 51 testes. Nada rodou no Civil: nem a janela, nem a criacao dos
  trechos. Pendente: build, teste sem tela (FILEDIA 0) na copia do VR742-PLA-001 com a planilha do Drive, foto da janela e entrega.
- Decisoes minhas, a confirmar com ele no uso: linha em cima de trecho ja lancado (mesmo limite) nao entra; a Implantacao da
  observacao 2 da planilha continua sendo lancada a mao como Alargamento (a planilha nao tem linha para ela).

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.191.2 Pavimento 0.6.2: testado sem tela e entregue

- Defeito da 2.191.1 corrigido, conferido no accoreconsole com copia do VR742-PLA-001: F7 29+10 a 30+13,23 com A7 unida = 1 contorno, Area 38,507; F1 27+15 a 31+00 com A6 = 1 contorno, Area 172,045. Igual depois de `C3DPAVHACHURA`.
- Numeros fixos iguais (PED 58,26 e 4 placas de 4,88; F1 33,23; A6 114,24; 7 areas; 30 pendencias; 13441,79).
- Icones redesenhados e ambar do tema claro fotografados nos dois temas: melhores e legiveis em 18 px.
- 0 erros, nenhum aviso novo, 46 de 46 testes. Civil aberto: so a DLL com numero; a oficial segue 2.190.3. Saidas em `diag\pavimento\teste-2.191.2`.
- **Nao testado:** nada com mouse dentro do Civil. Hachura feita na 2.191.1 com area unida so se corrige ao redesenhar (`C3DPAVHACHURA`).

## 20/12/2026 - nuvem (Claude) - 2.191.2 Pavimento 0.6.2: emenda da hachura com area unida, icones redesenhados

- Defeito achado pelo notebook na 2.191.1 (contornos internos de area quase zero no Alargamento de faixa com area unida; o
  AutoCAD nao dava a Area da hachura): reproduzido na nuvem com os dados do KM 01 (A6 unida a faixa 1 = 5 aneis de emenda).
  Corrigido em `FatiaNovaFaixa` (fecha 15 mm depois de juntar, corta pela faixa com as areas, descarta anel menor que 0,01 m2) e,
  por seguranca, em `PavimentoHatch` (furo menor que 0,01 m2 nao entra na hachura). Teste novo exige que nao sobre anel de emenda.
- Icones fracos em 16 px (opiniao do notebook) redesenhados: numerar, unir, isolar, ler, editar trecho, pendencias; `pav-apagar`
  novo; selo tirado de `C3DPAVIMENTO` e `C3DPAVAPAGAR` na Ribbon; ambar mais escuro no tema claro do painel.
- Conferido na nuvem: 0 erros de compilacao, 46 testes, previa dos icones nos dois temas. Nada rodou no Civil.
- Nao mexido: digitar so "T" na lista de solucoes escolhe Tipo1 sem avisar do Tipo2 (visto no accoreconsole; conferir em tela).
- Pendente: build, teste da hachura com area unida (1 contorno, Area do AutoCAD respondendo) e entrega pelo notebook.

## 19/12/2026 (noite) - trabalho (LAPTOP-11TNS6P8) - 2.191.1 Pavimento 0.6.1: testado sem tela e entregue, com um defeito na hachura

- Copia do VR742-PLA-001 no accoreconsole. A7 unida a F7, F3 ou F2 soma so a parte nova dela (10,79 de 22,57 m2); trecho da F7 vai ate 30+13,23 no comando e em Editar trecho; sem uniao o teto segue 30+04,91. Numeros fixos iguais aos da 2.190.3.
- `C3DPAVAPAGAR`: clique, desmarcar, ponto fora, opcao Hachuras, confirmacao Sim e Nao, e U: certos. Solucao em lista funciona; digitar so "T" escolhe Tipo1 sem avisar que ha Tipo2 (no accoreconsole).
- **Defeito novo (regressao):** Alargamento de faixa com area unida sai com contornos internos de area quase zero na emenda faixa/area (F7+A7 4 contornos, F1+A6 12) e o AutoCAD nao da mais a Area dessa hachura (na 2.190.3 dava: F1 27+15 a 31+00 = 172,05). A area do plugin esta certa. Causa em `FatiaNovaFaixa` (uniao sem fechar a emenda); na bancada, fechar 15 mm resolveu. Correcao com a nuvem.
- 0 erros, nenhum aviso novo, 45 de 45 testes. Civil aberto: so a DLL com numero; a oficial segue 2.190.3. Fotos e saidas em `diag\pavimento\teste-2.191.1`.
- **Nao testado:** nada com mouse dentro do Civil (contorno aceso ao clicar, lista de solucoes por clique, Ribbon).

## 20/12/2026 - nuvem (Claude) - 2.191.1 Pavimento 0.6.1: abertura de canteiro, apagar no desenho, solucao em lista, icones

- Pedidos do Heyvid das 19h43 a 19h48 de 19/12 (os de painel sairam na 2.191.0, pelo notebook).
- Hachura que nao passava da 30+0: a faixa do canteiro acaba em 30+4,91 (fim da linha pintada); o resto ate o canteiro seguinte e
  a area A7. Corrigido: trecho de faixa vai ate o fim da area unida (`ExtensaoDaFaixa`); Alargamento da area unida = o da area
  isolada (contava a abertura inteira). O notebook chegou ao mesmo diagnostico no DWG (A7 nova 10,8 de 22,6 m2; ponta de 1,2 m2
  na faixa 3, de 30+4,91 a 30+7,63, que continua sendo da faixa 3).
- `C3DPAVAPAGAR` por clique dentro do trecho; Solucao em lista de opcoes; icones proprios (`tools/icones`, `IconArt.cs` gerado).
- Conferido na nuvem: 0 erros de compilacao, 45 testes, previa dos icones nos dois temas. Nada rodou no Civil. Pendente: build,
  fotos do painel com os icones, teste do apagar e da lista de solucoes, e entrega pelo notebook.
- Nao feito: o Alargamento seguir sozinho pela parte nova alem da faixa (sugestao do notebook); a uniao da area continua sendo
  escolha do usuario, como ele decidiu.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.191.0 Pavimento 0.6.0: painel no padrao do Windows, barra divisoria e linhas do diagrama

- Feito no notebook, a pedido do Heyvid: Configuracao em janela Windows Forms, tema claro, caixas de marcar, rodape sem o resumo, barra divisoria, ocultar os dois visores, escolher as linhas do diagrama. Detalhe no CHANGELOG.
- Painel real aberto no accoreconsole, em area de trabalho invisivel, com copia do VR742-PLA-001 (6 trechos): fotos dos dois temas e das janelas; "1.75" e "0,25" digitados por mensagem de teclado, aceitos e gravados no DWG; valor invalido avisa e a janela fica; caixas de marcar, barras, linhas do diagrama e preferencias conferidas.
- Barra divisoria: defeito reproduzido na 2.190.3 (o topo das linhas ia de 17 px para 47 e -3 px ao arrastar). A leitura de numeros ja aceitava ponto antes; a tecla perdida no painel dentro do Civil nao foi reproduzida.
- 0 erros, nenhum aviso novo; `Pavimento.Calc.Tests` 44 de 44. Civil aberto: entrega so com numero no nome; a oficial segue 2.190.3.
- **Nao testado** (precisa do Civil com tela): "Selecionar" layer no desenho e a volta da janela, menus e botao direito com mouse, arrastar as barras com mouse. Saidas em `diag\pavimento\teste-2.191.0`.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.190.3 Pavimento 0.5.3: avisos de troca de faixa e de sobreposicao, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 44 de 44.
- Copia com 6 trechos gravados pela 2.190.1: `C3DPAVRELER` avisa uma vez que o trecho 10 foi da Faixa 8 para a 7 e o 15 da 7 para a 4, e que o 15 sobrepoe o 13; o segundo comando nao repete. `C3DPAVHACHURA` avisa o par de novo, uma vez por comando. Depois de U a troca volta a ser avisada.
- Se `C3DPAVHACHURA` for o primeiro comando, o aviso do par sai duas vezes no mesmo comando (na troca e depois do redesenho).
- Desenho sem troca de faixa e sem sobreposicao: nenhuma mensagem nova. Areas e bordas identicas as da 2.190.2; PED com 4 cotas de 4,88 e 24 entidades depois de redesenhado.
- Entrega com o Civil fechado: a oficial passou a ser a 2.190.3. Saidas em `diag\pavimento\teste-2.190.3` no Drive.
- **Nao testado** (precisa de tela): painel, menus, highlight.

## 19/12/2026 - nuvem (Claude) - 2.190.3 Pavimento 0.5.3: aviso de trecho que mudou de faixa e sobrepoe outro

- Caso de borda achado pelo notebook na 2.190.2 (trecho da faixa estreita extinta vai para a faixa 4, por cima de outro, sem
  aviso). Agora a linha de comando avisa a troca de faixa uma vez (`PavSessao.Trocas`, `PavimentoCommands.AvisarTrocas`) e a
  sobreposicao; "Redesenhar hachuras" avisa todos os pares sobrepostos (`AvisarSobrepostosTodos`). Nao junta nem apaga nada.
- Conferido na nuvem: 0 erros de compilacao; logica (44 testes) sem mudanca. Nada rodou no Civil. Pendente: build, teste na
  copia (mensagens aparecem; nenhum numero muda) e entrega pelo notebook.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.190.2 Pavimento 0.5.2: fim da faixa estreita, trecho acompanha a faixa, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 44 de 44.
- Copia nova do VR742-PLA-001, 2.190.1 x 2.190.2: 8 -> 7 faixas, 16 -> 13 tiras. A faixa estreita de 462 a 506 (29,50 m2) sumiu e foi para a faixa 4 (1965,92 -> 1995,42), agora uma tira so de 412,56 a 710,86. A faixa do canteiro passou de 8 para 7 com os mesmos 109,81 m2 (Alargamento 101,77). Areas a parte, pendencias (30) e pavimento (13441,79) iguais. Nenhum degrau novo na borda.
- O desenho salvo nao tem trechos; lancei 6 com a 2.190.1 e abri com a 2.190.2: o da faixa 8 virou 7, mesma area e hachura no mesmo lugar; faixas 1, 2 e 6 iguais; faixa 4 de 450 a 520 ganhou a tira (186,92 -> 216,42). Redesenhar, salvar, reabrir, U e renumerar (4 -> 14) OK.
- **Atencao:** trecho lancado na propria faixa estreita vai para a faixa 4 e, ao redesenhar, ocupa a largura toda (14,01 -> 62,16 m2), por cima de outro trecho que ja esteja ali, sem aviso no teste.
- Entrega com o Civil fechado: a oficial passou a ser a 2.190.2. Saidas em `diag\pavimento\teste-2.190.2` no Drive.
- **Nao testado** (precisa de tela): painel, menus, highlight.

## 19/12/2026 - nuvem (Claude) - 2.190.2 Pavimento 0.5.2: faixa estreita indevida junto do bordo

- Do relatorio do notebook (degraus em 462 e 506 da faixa 4): a ligacao de um vao da linha de divisa criava uma "faixa 7" de
  0,5 a 0,7 m junto do bordo, porque o desenho do Heyvid esta com Largura minima da faixa = 0,50 m (nao sei se foi ele que pos).
  Corrigido: ligacao de vao a menos de 1,80 m do bordo nao divide faixa (`LigacaoPertoDoBordo`, em `Cadeia.AfastarDe`).
- Efeito no desenho dele: a faixa do canteiro deixa de ser a 8 e vira a 7. Os trechos acompanham sozinhos pelo ponto de
  referencia novo (`PavTrecho.RefEstaca/RefAfast`, `PavSessao.SeguirFaixas`); a troca vai para o C3DLOG.
- Conferido na nuvem: 0 erros de compilacao, 44 testes. Nada rodou no Civil. Pendente: build, teste na copia do DWG (faixa 7
  some, faixa 4 ganha ~29,5 m2, trechos do canteiro passam de Faixa 8 para 7 sem mudar de area) e entrega pelo notebook.
- Degraus que ficam, por desenho: F3 esq 549,7, F2 dir 404, F4 dir 412,6 (a divisa desenhada e cortada a menos da Largura
  minima da faixa do bordo); F3 604,9, F2 321,3 e F3 57,0 (onde a linha comeca ou acaba no DWG).

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.190.1 Pavimento 0.5.1: medida das placas do PED, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `Pavimento.Calc.Tests` 43 de 43.
- PED da faixa 1 (11+06,89 a 12+05,88) na copia do VR742-PLA-001: 4 placas, cotas 4,88 x4, largura 2,92; a linha de comando agora diz "4 placa(s) de 4,88 m no bordo externo". 24 entidades; apagar e U OK.
- Degraus antigos da borda das faixas (so leitura): F3 604,9, F2 321,3 e F3 57,0 sao onde a divisa comeca ou acaba no DWG. F3 549,7, F2 404, F4 412,6, 462 e 506 (0,51 a 0,53 m) sao do programa: a divisa e cortada quando chega a menos de 0,50 m da guia, que e a Largura minima da faixa gravada neste desenho (o padrao e 1,80). Em 462 a 506 nao ha divisa desenhada: e a ligacao de um vao, e dela sai uma "faixa 7" de 0,5 a 0,7 m.
- Entrega com o Civil fechado: a oficial passou a ser a 2.190.1. Saidas em `diag\pavimento\teste-2.190.1` no Drive.
- **Nao testado** (precisa de tela): painel, menus, highlight.

## 19/12/2026 - nuvem (Claude) - 2.190.1 Pavimento 0.5.1: comprimento da placa do PED em curva

- Teste do notebook na 2.190.0: o PED desenhou certo (24 entidades, salvar, alterar, apagar, U), mas em curva a cota mostrava
  4,88 m e a mensagem dizia 4,75 m. Numero de placas agora pelo meio da faixa; comprimento informado = o das cotas.
- Conferido na nuvem: 0 erros de compilacao, 43 testes. Pendente: build e entrega pelo notebook; teste em tela do Heyvid.
- Degraus antigos nas bordas, iguais na 2.189.5 e na 2.190.0, que o notebook listou e ninguem investigou: F3 esq 549,5 e
  604,75; F2 dir 321 e 403,5; F3 dir 56,75; F4 dir 412,5, 462 e 505,5.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.190.0 Pavimento 0.5.0: PED com juntas e cotas, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 42 de 42.
- PED da faixa 1 (11+06,89 a 12+05,88) na copia do VR742-PLA-001: 4 placas; 1 Hatch, 1 Polyline e 3 Line em `-JUNTAS`, 5 AlignedDimension, 7 Circle e 7 MText em `-COTAS`; cotas do lado do meio-fio, etiquetas do lado da pista.
- **As cotas das placas mostram 4,88 e nao 4,75:** a divisao em partes iguais e na estaca (eixo) e a cota mede o bordo externo, a 11,4 m do eixo, por fora da curva. A linha de comando fala em placas de 4,75 m. Decidir onde a placa deve ser igual (eixo, meio da faixa ou bordo).
- Salvar e reabrir, mudar o fim (3 placas, sem duplicar), apagar (some tudo) e U (da mudanca e do apagar) OK. Solucao A continua so com as duas linhas de ponta. PED gravado na 2.189.5 abre com Placa = 5 e ganha as juntas ao redesenhar.
- Dentes da 2.189.5 sumiram em 29+07 e na faixa 5; resta a rampa na faixa 2 em 612-613,5 (0,21 m a cada 0,5 m). Pavimento fora de faixa e de area: 0,80 -> 1,25 m2 (era 3,78 na 2.189.4). Boca da A5 igual.
- Entrega com o Civil fechado: a oficial passou a ser a 2.190.0. Saidas em `diag\pavimento\teste-2.190.0` no Drive.
- **Nao testado** (precisa de tela): painel, gravar o campo Placa (m) pela janela, menus, highlight.

## 19/12/2026 - nuvem (Claude) - 2.190.0 Pavimento 0.5.0: PED com juntas e cotas; borda sem dente no vao

- PED (pedido do Heyvid, 15:42): solucao com "Placa (m)" > 0 lanca o trecho em placas iguais, com contorno e juntas no layer
  `-JUNTAS` e cotas (Dimension) e etiquetas II/IV/V no layer `-COTAS`. Logica em `Calc/PlacasPed.cs`, desenho em
  `PavimentoHatch.DesenharPlacas`. Decisoes e leituras a confirmar em `docs/PAVIMENTO-PLANO.md` 7.8.
- Dentes da 2.189.5 (relatorio do notebook): a borda da faixa no vao do bordo so segue a linha enquanto ela corre junto da
  ligacao (`ColarDesvioMax`); teste novo com os dados do KM 01.
- Conferido na nuvem: compilacao do plugin (0 erros, sem aviso novo) e 42 testes. NADA do desenho das placas rodou no Civil.
- Pendente: build, teste sem tela do PED na copia do VR742-PLA-001 (faixa 1, 11+06,89 a 12+05,88) e entrega pelo notebook;
  teste em tela do Heyvid; confirmar com ele as leituras do PED.
## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.189.4 e 2.189.5 Pavimento: vao da sarjeta e boca da rua, testado sem tela e entregue

- **2.189.4** (feita aqui): `FecharVao` leva o Alargamento ate a faixa vizinha quando o que sobra tem menos de 0,50 m. Faixa 8 81,53 -> 101,77 m2, faixa 4 6,34 -> 7,33, A3 86,55 -> 90,31, A4 65,47 -> 68,04, A5 6,34 -> 7,32, A7 10,17 -> 10,64. Nao mudaram: faixa 1 178,10 (27+15,40 a 29+04 = 33,23), A1 e A2 0, A6 114,28.
- **Correcao da entrada da 2.189.2:** la eu disse que 81,53 na faixa 8 estava certo e a conta antiga errada. Estava errado: faltava a sarjeta do lado da faixa 3.
- **2.189.5** (nuvem), na copia do VR742-PLA-001: na boca da A5 a borda da faixa 4 ficou a 0,00-0,03 m da linha de continuidade (antes 0,17). Faixa 4 de 27+15,40 a 30+4: 143,03 -> 146,54 m2; Alargamento da A5 7,32 -> 6,54. Pavimento fora de faixa e de area, via inteira: 3,78 -> 0,80 m2.
- Numeros que mudaram um pouco: Alargamento da faixa 1 178,10 -> 178,39; A6 114,28 -> 113,82; A3 +0,04; A4 +0,10.
- **Pendente (nuvem):** onde a borda larga o meio-fio fica um dente: faixa 1 em 29+07 (0,47 m), faixa 5 em 16+14 (0,52) e 16+19,75 (0,27). Nas pontas da boca da A5 sobram duas cunhas de 0,07 e 0,09 m2, e uma de 0,39 m2 em 13+18 a 14+1.
- Entrega: no build da 2.189.4 o Civil estava fechado, entao o build trocou a DLL oficial (era a 2.184.0, guardada em `versoes\2.184.0`) pela 2.189.4 e tirou as numeradas antigas da pasta da FDX e de `C:\Temp\hydro-build` (todas em `versoes`). A 2.189.5 saiu so numerada.
- **Nao testado** (precisa de tela): painel, menus, highlight. Saidas em `diag\pavimento\teste-2.189.4` e `teste-2.189.5` no Drive.

## 19/12/2026 - nuvem (Claude) - 2.189.5 Pavimento 0.4.5: faixa ate a linha de continuidade na boca da rua

- Pedido do Heyvid (16:49, "vao da sarjeta, se repete em mais casos", duas imagens). A primeira (tira entre o Alargamento da
  faixa do canteiro e a faixa vizinha) foi corrigida pela sessao do notebook na 2.189.4 (`FecharVao`), testada na copia do DWG.
- A segunda e outro caso: na boca da rua lateral a borda da faixa 4 atravessava o vao do bordo paralela a divisa vizinha e
  ficava 18 cm aquem da linha branca de continuidade. `AjustarVaosDasGuias` agora segue a linha desenhada a ate 0,60 m da
  ligacao (continuidade pintada ou bordo solto que vira a esquina). Detalhes em `docs/PAVIMENTO-PLANO.md` 7.7.
- Conferido na nuvem: compilacao do plugin contra as referencias NuGet (0 erros) e 33 testes da logica. Nada de tela.
- Pendente: build, teste na copia do VR742-PLA-001 e entrega numerada pelo notebook; depois, PED com juntas e cotas (2.190.0).

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.189.3 Pavimento 0.4.3: compilado, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 30 de 30.
- Alargamento na copia do VR742-PLA-001: A1 0, A2 0 (era 5,94, borda reta), A3 86,55, A4 65,47, A5 6,34 (canto esquerdo 1,20 m2, raio estimado 3,5 m), A6 114,28, A7 10,17. Faixa 4 = 6,34; faixas 1 a 4 de 5+0 a 7+0 = 0.
- Aviso de sobreposicao confirmado ao mudar um trecho de Alargamento para Faixa inteira sobre outro (copia da logica do AlterarTrechos; o painel nao foi testado).
- Diagrama: rotulo do Alargamento na barra dele e o da faixa inteira no pedaco visivel, em 170 e 250 px. Com 170 px o realce ainda cobre a parte de cima do texto da barra realcada.
- **Nao testado** (precisa de tela): painel, menus, highlight. Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.189.3.dll`; a oficial nao foi trocada. Saidas em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-2.189.3`.

## 19/12/2026 - nuvem (Claude) - 2.189.3 Pavimento 0.4.3: sarjeta sozinha so em curva, rotulos do diagrama, aviso de sobreposicao

- Acertos dos tres pontos do relatorio do notebook da 2.189.2 (A: borda reta da A2; B: rotulo do diagrama; C: aviso de dois trechos de faixa inteira sobrepostos). CHANGELOG e `docs/PAVIMENTO-PLANO.md` 7.7.
- Conferido na nuvem: 0 erros, nenhum aviso novo, 30 testes. A conferir no notebook com o `TOP_BORDO` real: A2 volta a 0 e o canto esquerdo da A5 continua saindo (1,2 m2).

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.189.2 Pavimento 0.4.2: compilado, testado sem tela e entregue (inclui a 2.189.1)

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 29 de 29.
- Corte no meio da esquina corrigido: faixa 1, 27+15 a 32+0 = 171,95 m2 cortada em qualquer estaca (de 5 em 5 m); faixa 4 (A5) = 6,34 em todos os cortes. Faixas 1 a 4 de 5+0 a 7+0 = 0; faixa 1, 27+15,40 a 29+04,00 = 33,23.
- Alargamento prevalece, com DWG: faixa inteira 532,58 m2 passa a 360,61 + 171,95, sem sobreposicao, nas duas ordens; apagar, mudar o limite, U (criar, apagar e mudar limite), salvar e reabrir certos. Dois trechos de faixa inteira no mesmo lugar, por mudanca de limite, ficam sobrepostos sem aviso.
- Canto esquerdo da A5 agora sai (1,20 m2; A5 6,34). **A decidir:** a A2 ganhou 5,94 m2 de sarjeta numa borda RETA do canteiro triangular (estacas 316 a 337, 0,3 m de largura), sem aumento de raio.
- Faixa do canteiro (29+0): 100,75 para 81,53 m2; a nova bate com o desenho, a antiga pegava rua existente.
- Visor: fundo da planta inteira com bordo existente 47 ms (era 112), zoom intermediario 19 a 24, de perto 17. Diagrama ocupa a largura. Falha: no diagrama o rotulo do trecho de baixo cai em cima da barra do Alargamento, que fica sem rotulo.
- Primeira conta de Alargamento por faixa: 0,6 a 1,4 s; seguintes ate 28 ms.
- **Nao testado** (precisa de tela): painel, menus, highlight. Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.189.2.dll`; a oficial nao foi trocada. Saidas em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-2.189.2`.

## 19/12/2026 - nuvem (Claude) - 2.189.2 Pavimento 0.4.2: sarjeta existente coberta conta sozinha na esquina

- Decisao do Heyvid no cartao das 16:21 ("Contar nas esquinas"). Regra e detalhes no CHANGELOG e em `docs/PAVIMENTO-PLANO.md` 7.7.
- Conferido na nuvem: 0 erros, nenhum aviso novo, 29 testes. O caso real (canto esquerdo da A5, cerca de 1,3 m2) so pode ser conferido no notebook: os dados de teste da nuvem nao tem o contorno `TOP_BORDO`.

## 19/12/2026 - nuvem (Claude) - 2.189.1 Pavimento 0.4.1: Alargamento prevalece, corte na esquina, planta mais leve

- Correcoes do relatorio do notebook da 2.189.0 (soma do Alargamento cortado no meio da esquina, planta inteira pesada, enquadramento e altura pequena do diagrama, legenda com Transparency 90) e a regra nova do exemplo do Heyvid das 16:16: o Alargamento prevalece sobre a faixa inteira. Detalhes no CHANGELOG e em `docs/PAVIMENTO-PLANO.md` 7.7.
- Conferido na nuvem: 0 erros, nenhum aviso novo, 28 testes (soma igual em qualquer corte de 5 em 5 m entre 555 e 640 m; faixa 1, 27+15,40 a 29+04,00: 86,6 m2 = 33,2 de Alargamento + 53,5 de existente).
- **Nada de tela nem de DWG foi executado**: o redesenho dos trechos dependentes (criar, alterar, apagar Alargamento) e os niveis do bordo existente dependem do teste no notebook.
- Em aberto com o Heyvid: canto esquerdo da A5, em que o asfalto so toma o lugar da sarjeta existente.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.189.0 Pavimento 0.4.0: compilado, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 26 de 26.
- Copia do VR742-PB-SL15-PAV-PLA-001-R00: dente da 12+05 sumiu (PED faixa 1, 11+06,89 a 12+05,88 = 58,26 m2; pavimento 13440,64 para 13441,79). Alargamento: A3 86,6, A4 65,5, A5 5,1, A6 **114,3**, A7 10,2 m2; faixa 1, 27+15,40 a 29+04,00 = 33,2; faixas 1 a 4 de 5+0 a 7+0 = 0.
- **Defeito a corrigir:** trecho de Alargamento da faixa 1 que TERMINA dentro da A6 (entre 29+10 e 30+10, aprox.) conta rua existente como nova: 27+15 a 30+0 da 206 m2 e 30+0 a 32+0 da 19,7 (soma 225,8; o certo e 171,9); terminando em 30+5 da 272,3. O corte na estaca separa a rua das sementes da faixa. Faixa 4 cortada em 28+12: 2 m2 a mais. A fatia da AREA (isolada) cortada em qualquer estaca soma certo. Sugestao: calcular a fatia inteira e so depois cortar pela janela de estacas.
- Linhas de ponta: criadas no layer da solucao, ByLayer, com XData; apagar, redesenhar sem duplicar, U, salvar e reabrir certos. Desenho da 2.188.0 abre, ganha Camadas e, no redesenhar, as linhas de ponta.
- Planilha no Excel: abre sem reparo, formulas sem erro e iguais aos valores do plugin.
- Visor (pintura por software): passar o mouse caiu para ~5 ms na planta e ~1 ms no diagrama; fundo do diagrama 4 ms (era ~90). Fundo da planta INTEIRA com bordo existente continua ~112 ms (19 sem ele); de perto, 16.
- Diagrama: a regua vai ate a estaca 147 e a via so ate a 35, sobrando 3/4 vazio; a placa da estaca do trecho cobre numeros da regua; com 120 px de altura o texto da barra e a ultima linha saem cortados.
- Janelas: Esc nao fecha, Enter na acao, nada cortado. Nao fotografado: Apagar (MessageBox do Windows).
- **Nao testado** (precisa de tela): painel, highlight no desenho com o foco no painel, menus de botao direito, aba Planilha. A DLL completa nao foi carregada no Civil aqui.
- Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.189.0.dll`; a oficial sem numero nao foi trocada. Saidas em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-2.189.0`.

## 19/12/2026 - nuvem (Claude) - 2.189.0 Pavimento 0.4.0: Planilha, diagrama das pranchas, esquina, dente, visor leve

- Escrito na nuvem a partir do teste do Heyvid na tela com a 2.188.0 (VR742-PB-SL15-PAV-PLA-001-R00). Lista completa no CHANGELOG; decisoes em `docs/PAVIMENTO-PLANO.md` 7.6.
- Conferido na nuvem: compilacao do plugin contra as referencias do NuGet (0 erros, nenhum aviso novo), 26 testes da logica, exportacao do Excel aberta no LibreOffice (formulas batem com os valores). Com os dados do KM 01: area da esquina da Olaria do Barreiro em Alargamento = 114,9 m2 (era 9,9); faixa 1, 27+15,40 a 29+04,00 = 33,2 m2 (igual); faixas sem alargamento = 0; pavimento continuo na estaca 12+05.
- **Nada de tela foi executado**: visor em camadas, diagrama novo, menus, transparencia, realce com foco no painel, linhas de ponta no DWG e a leitura corrigida do Corridor dependem do build no notebook e do teste do Heyvid.
- A conferir no notebook: areas A5 e A7 em Alargamento (5,1 e 10,7 m2 na nuvem, sem conferencia visual).
- Proxima: 2.190.0 com o PED lancado com juntas e cotas; depois abas de propriedades, filtro por coluna e caixas de marcar.

## 19/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.188.1 Esc nao fecha nenhuma janela

- Decisao do Heyvid (cartao): Esc nao fecha nenhuma janela. CancelButton retirado do DialogoNativo, IfcExportWindow e LayerCopyWindow; Escape retirado do mapa-chave (janela e previa). DEVELOPMENT 8.1 item 8 e DIRETRIZES-JANELAS (repo e Drive) corrigidos.
- Teste fora do Civil, janela invisivel: Esc enviado a todas as janelas fotografaveis nao fecha e Cancelar/Fechar fecha (janela de controle com CancelButton fecha). C3DIFC e copia de layers entre xrefs so por leitura do codigo.
- Ficaram com Esc: FeatureLineWeedDialog (copia do nativo), HydroNumberWindow e HydroPrompt (Hydro fora do pedido).
- Entrega: numeradas em atual, versoes\2.188.1, C:\Temp\hydro-build e dll da FDX. Nada apagado.
## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.188.0 Pavimento 0.3.0: compilado, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 15 de 15.
- Alargamento com a `TOP_BORDO` real (copia do KM_01, 2001 linhas de sarjeta lidas): faixa 1, 27+15,40 a 29+04,00 = **33,2 m2**, uma parte so (medicao independente: 33,1). Sem o contorno e largura 0,35: 33,2; largura 0: 22,8. Varredura de 20 em 20 m, estacas 2+0 a 59+0, nas 7 faixas: area nova so entre 27+0 e 35+0, sempre uma parte por trecho, sem fiapo; a segunda linha `TOP_BORDO` dos canteiros (a 0,50 m) nao entra.
- Linhas `TOP_SARJETA`/`TOP_BORDO` no proprio desenho tambem sao lidas. Lineweight (layer, gravar, reabrir, mudanca por fora), Hatch pattern, cor, Renumerar e Uniao certos.
- Fotos do visor, do diagrama e da janela Solucao, e as saidas dos testes, em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-2.188.0`. Sem rotulo sobreposto nem texto cortado. Detalhes a melhorar: no visor, a placa da estaca cai sobre a faixa 1 (longe do eixo); no diagrama, a escala esconde as ultimas estacas da regua e, baixo, perde quase todos os numeros de faixa.
- **Nao testado** (precisa de tela): painel com os dois visores, botoes de ocultar, linha da estaca, roda e Ctrl+roda, menus. A DLL completa nao foi carregada no Civil aqui.
- Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.188.0.dll`; a oficial sem numero nao foi trocada.

## 19/12/2026 - nuvem (Claude, projeto) - 2.188.0 Pavimento 0.3.0: diagrama linear, sarjeta existente, acertos do visor

- As fotos do visor da 2.187.0 (notebook) mostraram rotulos sobrepostos com a via inteira, legenda cobrindo o comeco da via, realce amarelo confundindo com a pendencia e a descricao da solucao cortada na janela. Corrigido em `PavimentoVisor.cs` (rotulos sem sobreposicao por ordem de preferencia, Enquadrar descontando a legenda, Mostrar aproximando o objeto pequeno) e `PavimentoDialogos.cs`.
- Pedidos do Heyvid durante a tarde: sarjeta existente no Alargamento pelo contorno `TOP_BORDO` (ou largura da Configuracao), Lineweight e Hatch pattern pela legenda, diagrama linear abaixo da planta com opcao de ocultar um ou outro. Decisoes em `docs/PAVIMENTO-PLANO.md` 7.5.
- Logica nova em `Calc/ModeloPavimento.cs` (`Fatia`, `SarjetaExistente`, `EntradaPavimento.Sarjeta`, `OpcoesModelo.LarguraSarjetaExistente`), com 3 testes novos (15 de 15). O arquivo de teste da Waldyr nao tem o `TOP_BORDO`: o teste real usa a largura 0,35 (33,2 m2 contra 33,1 medidos no notebook com a linha).
- O leitor passou a aceitar linhas do cadastro (bordo e sarjeta existentes) que estao no proprio desenho, nao so em XREF: no DWG de pavimentacao do Heyvid a `TOP_BORDO` aparece sem prefixo de XREF.
- A nuvem so confere a COMPILACAO: 0 erros, nenhum aviso novo. Nada de tela foi executado aqui (dois visores, divisor, linha da estaca, menus de Lineweight e Hatch pattern).
- Pendente: compilar, fotografar de novo (`tests/Pavimento.Visor.Foto` grava agora 9 fotos: planta e diagrama), medir a faixa 1 com o `TOP_BORDO` real, entregar; teste do Heyvid na tela. Depois: abas de propriedades, filtro por coluna e caixas de marcar na lista.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.187.0 Pavimento 0.2.0: compilado, testado sem tela e entregue

- Build Release x64 net8: 0 erros, nenhum aviso em `Modules\Pavimento`; `ValidateProject` OK; `Pavimento.Calc.Tests` 12 de 12.
- Teste sem tela (DLL so do modulo, copias em `C:\Temp\hydro-build\teste-pavimento`): hachura ByLayer e layer na cor da solucao; `TrocarCor` com Index (92) e True Color (30,144,255) muda o layer, grava e volta ao reabrir; cor mudada no `-LAYER` passa para a solucao; DWG da 2.186 com cor na hachura vira ByLayer ao abrir o `C3DPAVIMENTO` (Versao 1 para 2) e ganha as descricoes; renumerar, unir/isolar area e trecho com alvo ja escolhido certos.
- Fotos do visor e das 3 janelas em `G:\Meu Drive\Civil3D2026Plugin\diag\pavimento\teste-2.187.0`. Janelas sem corte nem rolagem. No visor com zoom de trabalho esta bom; com a via inteira os rotulos se sobrepoem (faixas 1/2, 3/4/7, "Implantacao") e a legenda cobre o inicio da via.
- **Nao testado** (precisa de tela): painel, legenda clicavel e janela de cor, menus do botao direito, highlight no desenho. A DLL completa nao foi carregada no Civil aqui.
- Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.187.0.dll`; a oficial sem numero nao foi trocada.

## 19/12/2026 - nuvem (Claude, projeto) - 2.187.0 Pavimento 0.2.0: painel no padrao do Viario

- Heyvid testou a 2.186.1 na tela ("funcionou bem legal") e pediu: painel no padrao do Viario com visor, legenda no proprio plugin, highlight ao passar nas linhas, menu do botao direito, selecionar em planta, janelas Windows Forms, solucoes da planilha ja cadastradas, numeros das faixas em Arial, cor pelo quadro da legenda (Index ou RGB, como no AutoCAD) mudando direto a cor do layer. "Tudo o maximo interativo e tecnico possivel, sem textos jogados e sem nomes esquisitos."
- Escrito na nuvem: `PavimentoPanel.cs` refeito; novos `PavimentoVisor.cs`, `PavimentoDestaque.cs`, `PavimentoDialogos.cs`; `C3DPAVSELECIONAR`; cor da solucao = cor do layer (hachura ByLayer, `PavSolucao.Rgb`, `PavDados.Versao` 2); `ToolStyles.Menus` (estilo de menu do Viario, agora comum). Resumo em docs/PAVIMENTO-PLANO.md §7.4.
- A nuvem so confere a COMPILACAO: 0 erros, nenhum aviso novo; `Pavimento.Calc.Tests` 12 de 12. Nada de tela foi executado aqui (visor, menus, highlight, janela de cor).
- `tests/Pavimento.Visor.Foto` (novo): grava PNGs do visor fora do Civil com os dados da Waldyr. Compila na nuvem, so roda no Windows.
- Pendente: compilar, fotografar o visor e as janelas, testar sem tela (hachura ByLayer, cor index e RGB no layer, salvar e reabrir, DWG da versao anterior), entregar; teste do Heyvid na tela. Ainda sem resposta dele: no limite Alargamento, incluir ou nao os 50 cm da sarjeta existente.

## 19/12/2026 - trabalho (LAPTOP-11TNS6P8) - 2.186.0 Pavimento: compilado, testado sem tela e entregue

- Build Release x64 net8 (contra `DeviceModeler\refs\acad2026`): 0 erros, 11 avisos antigos, nenhum em `Modules\Pavimento`. `ValidateProject` OK e `Pavimento.Calc.Tests` 12 de 12.
- A DLL principal nao carrega no accoreconsole (cai em `HydroContextMenu.Initialize`, que precisa da janela do AutoCAD). Teste feito com DLL so do modulo: mesmos fontes, trocando o `Application` de tela pelo `Core.Application` e com o painel vazio. Tudo em copias em `C:\Temp\hydro-build\teste-pavimento` (`srcpav`, `binpav`, `km\t1..t3.dwg`).
- **Leitura** (KM_01 nativo): 3071 secoes, 37 bordos, 94 divisas, 1425 linhas de bordo existente, faixas 1 a 7, 7 areas a parte, 30 pendencias, 13337 m2. Leitura 1,2 s + montagem 0,8 s. A copia tem dois Corridors (KM_02 por data shortcut), entao o modulo pede para escolher; com o Corridor escolhido, o Alignment 1_WALDIR_SOEIRO e sugerido sozinho.
- **Trechos**: faixa 4, 27+15,40 a 30+04,00 = 48,60 m e 143,0 m2; area A5 inteira = 82,9 m2; hachuras no layer PAV-SOL-A com XData e area igual a do trecho. Salvar, reabrir e `C3DPAVHACHURA` devolvem os trechos do DWG. `U` desfaz trecho e hachura.
- **Limite Existente**: faixa 4 no mesmo trecho = "sem area nova" (certo: ali o bordo coincide com o existente); faixa 1, 27+15,40 a 29+04,00 = 22,8 m2 (faixa inteira 86,6 m2). Duvida aberta: a `TOP_SARJETA` e a linha de fora da sarjeta existente e o limite de projeto e a GUIA (dentro da sarjeta nova); a fatia deixa de fora os 0,50 m da sarjeta existente que viram pavimento (cerca de 14 m2 nesse trecho).
- **Data shortcut** (KM_01 visto pelo DWG do KM_02): 3093 secoes, 13428 m2, mesmo trecho com os mesmos 143,0 m2. A diferenca para o nativo esta toda na area A1 (0 a 61 m).
- **Nao testado** (precisa de tela): numeros das faixas, destaque, area ao vivo, painel e a DLL completa carregada no Civil.
- Entrega com o Civil aberto: so a `Civil3D2026Plugin-2.186.0.dll` (Drive `atual`, `versoes\2.186.0`, FDX e `C:\Temp\hydro-build`). A `atual\Civil3D2026Plugin.dll` sem numero continua a antiga; trocar na proxima entrega com o Civil fechado.
- **2.186.1** (Pavimento 0.1.1): build e 12 testes OK; na copia do KM_01 sem configuracao o `C3DPAVRELER` escolheu sozinho WALDYR_SOEIRO_KM_01 e 1_WALDIR_SOEIRO, e o trecho da faixa 4 saiu "48,60 m, 143,0 m²". Entregue so com numero no nome (Civil aberto); a oficial sem numero nao foi trocada.

## 19/12/2026 - nuvem (Claude, projeto) - 2.186.0 modulo Pavimento, etapa 1 (C3DPAVIMENTO)

- Modulo novo: solucao de pavimentacao por faixa. Modelagem discutida e fechada com o Heyvid antes do codigo (docs/PAVIMENTO-PLANO.md; como ficou no codigo: §7.3).
- Escrito na nuvem: Modules/Pavimento (Calc = logica pura; Reader, Sessao, Store, Hatch, Tela, Commands, Panel) + Vendor/Clipper2 + tests/Pavimento.Calc.Tests (12 testes, 4 deles com a geometria real do KM 01 da Waldyr em tests/Pavimento.Calc.Tests/dados).
- A nuvem so confere a COMPILACAO (referencias do NuGet, sem Civil): 0 erros, nenhum aviso novo. Nada do que desenha na tela (numeros, destaque, area ao vivo), le o Corridor/xrefs ou cria hachura foi executado ainda: primeiro teste e no notebook (accoreconsole na copia da Waldyr) e depois o Heyvid na tela.
- MFREBAIXO 1.40.1: calculo reserva aceita FLUXO_SARJETA/FIM_GUIA (perfil Brasil).
- Pendente: compilar, testar sem tela, entregar; teste do Heyvid. Etapas seguintes: nota de servico em Excel com segmentos/FWD, diagrama unifilar, camadas e solidos.
## 19/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.185.0 mapa-chave em Windows Forms e protecao contra erro em janela

- Pedido do Heyvid: a janela da previa do mapa-chave no padrao dos dialogos (8.1). KeyMapForm e KeyMapCorredorDialogo em KeyMapDialogos.cs (sem tipos do AutoCAD, fotografaveis); previa WPF intacta num ElementHost. Continua sem modo e fecha/reabre nas perguntas no desenho.
- Caixa "Microsoft .NET" que ele viu as 08:22: era o exe de teste do Claude abrindo a KeyMapForm (ainda nao entregue) na tela dele, nao o Civil. Causa: ListView.ItemChecked disparado na criacao do handle com linhas nulas (KeyMapDialogos.cs:341, it.Tag). Corrigido (_carregando ate o Shown); DialogoNativo e ViarioDialogos tambem protegidos. O exe de teste agora roda invisivel e com ThrowException; as 26 fotos de janelas passaram sem excecao.
- PluginLog: Application.ThreadException leva erro de janela WinForms para o log + aviso curto. Nao testado dentro do Civil.
- Civil ABERTO: so numeradas (hash 08D9DC5F8EE7C0CD...) em atual, versoes\2.185.0, C:\Temp\hydro-build, dll da FDX. atual\Civil3D2026Plugin.dll continua a 2.184.0. Nada apagado.
- Pendente: Heyvid testar no Civil a previa (arrastar, roda), Esc/Fechar e os botoes que perguntam no desenho.
## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.176.0 a 2.184.0 janelas no padrao Windows (lotes 2 a 5)

- Lote 2 (2.176.0): Replicar, Malha/norte/escala, filtro de coluna, modelos do Viario, CORRSPLIT, DRENNUM em WinForms nativo (DialogoNativo). Lote 3 (2.177.0): Referencias, Classes IFC, dialogos do Viario; Log e Progresso claros. Lote 4 (2.178.0): janela do C3DIFC em WinForms (arvore com caixas de 3 estados).
- Lote 5 (pedido: nomes tecnicos em ingles e ajuda num botao), um painel por versao, tema escuro e leiaute mantidos: C3DLAYOUT 2.179.0, mapa-chave (KeyMapJanela/KeyMapCorredor em tema claro, previa intacta, decisao do Heyvid) 2.180.0, C3DVIARIO 2.181.0, C3DSECAO 2.182.0, painel do MFREBAIXO 2.183.0, C3DLISP 2.184.0. Padrao: botao "?" ao lado de Localizar + F1 com MostrarAjuda(); paragrafos das abas viram Nota(...) (escondida, vai para a ajuda); detalhes dos nomes nas dicas. Regra registrada no CLAUDE.md e no DEVELOPMENT 8/8.1.
- Paineis e janelas do lote 4/5 nao abrem fora do Civil: conferidos so por build e leitura do codigo.
- Civil FECHADO nas entregas 2.178 a 2.184: cada uma virou a oficial em atual\Civil3D2026Plugin.dll (ultima 2.184.0, hash 28DC3ADB9E34C3A6...), mais numeradas em atual, versoes, C:\Temp\hydro-build e dll da FDX. Nada apagado.
- Pendente: Heyvid testar os paineis (nomes, "?"/F1) e as janelas convertidas. Hydro, QTO e PEDs ficaram de fora por pedido dele.
## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.175.0 janelas no padrao Windows, lote 1

- Conversao das janelas de dialogo para o §8.1 (pedido do Heyvid; exceto Hydro/QTO/PEDs), feita nesta maquina por lotes. Base comum UI/Common/DialogoNativo.cs. Lote 1: C3DBYBLOCK, C3DMODULOS, lista/confirmacao/Desfazer do C3DLAYOUT (LayoutDialogos.cs).
- Conferencia fora do Civil: exe descartavel no scratchpad carrega a DLL e chama os Criar(...) por reflexao (tipos aninhados por nome completo, Tipo+Aninhado, para nao puxar o acdbmgd); fotos em C:\Temp\hydro-build\janelas. So 96 dpi.
- Civil ABERTO: so numeradas (hash 683ECF772D404EEA...). Nada apagado.
- Proximo: lotes 2 a 4 (janelas) e lote 5 (nomes tecnicos e ? nos paineis).

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.174.3 janela de xrefs conferida fora do Civil

- 2.174.2 (081b894) compilou. Janela aberta fora do Civil por um exe descartavel (scratchpad, LayerCopyWindow.Criar por reflexao), PNG em C:\Temp\hydro-build\janela-xrefs.png e janela-xrefs-12.png: sem barras de rolagem, cabecalho/Comuns/botoes inteiros; so o nome longo da origem cortado no combo. Corrigido na 2.174.3 (coluna Origem na largura do nome mais comprido, ate metade da tela). Teste a 96 dpi apenas.
- Civil ABERTO: so numeradas (hash C49049868E5E6D37...) em atual, versoes\2.174.3, C:\Temp\hydro-build, dll da FDX. A 2.174.2 tambem ficou nessas pastas (o build entrega sozinho). Nada apagado.
- Pendente: Heyvid testar a janela (redimensionar, Non-XREF layers).

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.174.1 compilada e entregue (caixa marcada = copiar)

- Commit 4c8b714 compilou como veio: Release x64 net8, sem erro; ValidateProject OK.
- Civil ABERTO: so numeradas (hash 7883A089A14C10CD...) em atual, versoes\2.174.1, C:\Temp\hydro-build, dll da FDX. Nada apagado.
- Pendente: Heyvid testar a janela de xrefs (marcar so os xrefs que recebem).

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.174.0 compilada e entregue (janela de xrefs em WinForms)

- Commit e24cbb1 compilou como veio: Release x64 net8, sem erro; ValidateProject OK.
- Civil ABERTO: so numeradas (hash C1D51E6B3BADEB7E...) em atual, versoes\2.174.0, C:\Temp\hydro-build, dll da FDX. Nada apagado.
- Meu rascunho local da mesma janela ficou no git stash, sem uso (codigo agora so na nuvem; aqui so compila e entrega).
- Pendente: Heyvid testar a janela WinForms no C3DCOPIARLAYERS e nos VP overrides.

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.173.1 janela de xrefs sempre clara

- Pedido do Heyvid: dialogos em tema claro, escuro so nos paineis. LayerCopyWindow usa ToolTheme.Light.
- Build net8 sem erro, ValidateProject OK. Civil ABERTO: so numeradas (hash DA0F81935124A8C9...) em atual, versoes\2.173.1, C:\Temp\hydro-build, dll da FDX. Nada apagado.
- Pendente: Heyvid testar; perguntar se as outras janelas de dialogo do plugin tambem devem ficar sempre claras.

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.173.0 janela de xrefs enxuta

- Pedido do Heyvid: janela do C3DCOPIARLAYERS/VP overrides grande demais. Explicacao foi para o botao `?` e tooltips; altura pelo conteudo; "Nao copiar" virou caixa de marcar por xref (desmarcado = `---`); "Incluir layers nao-xref".
- Build Release net8 sem erro, ValidateProject OK. Civil ABERTO: so numeradas (hash B5A06A9F627AED11...) em `atual`, `versoes\2.173.0`, `C:\Temp\hydro-build`, dll da FDX. Nada apagado.
- Pendente: Heyvid testar a janela nova nos dois comandos.

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.172.0 compilada e entregue (Importar VP overrides com xrefs de nomes diferentes)

- Commit c92497c compilou como veio: Release x64 net8, sem erro, 11 avisos antigos; ValidateProject OK.
- Civil ABERTO: so numeradas, hash SHA256 E5236FE555A9C378...: `atual\Civil3D2026Plugin-2.172.0.dll`, `versoes\2.172.0`, `C:\Temp\hydro-build`, dll da FDX. Nada apagado.
- Eu tinha comecado aqui uma versao local da mesma funcao; ficou de lado no `git stash` ("rascunho local VP overrides xref"), nao foi usada.
- Pendente: Heyvid testar Importar VP overrides com xrefs de nomes diferentes e o C3DCOPIARLAYERS.

## 18/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.171.0 compilada e entregue (C3DCOPIARLAYERS entre xrefs diferentes)

- Commit 21a0d72 compilou como veio: Release x64 net8 (com `-p:AcadDir=...DeviceModeler\refs\acad2026`), sem erro, 11 avisos antigos; ValidateProject OK. Nada corrigido.
- Civil ABERTO (acad.exe): so numeradas, hash SHA256 AF3A047AB2B7E47B...: `G:\Meu Drive\Civil3D2026Plugin\atual\Civil3D2026Plugin-2.171.0.dll`, `versoes\2.171.0`, `C:\Temp\hydro-build\Civil3D2026Plugin-2.171.0.dll`, dll da FDX. `atual\Civil3D2026Plugin.dll` NAO trocada; nada apagado.
- Pendente: Heyvid testar C3DCOPIARLAYERS com dois DWGs de xrefs diferentes e mesmas layers (escolha do xref na lista); trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 16/12/2026 - CAMELO (Claude, Remote Control) - 2.170.0 compilada e entregue (C3DELEVPERFIL Curve por tangentes com previa ao vivo)

- Commit 41cfc5d (escrito na nuvem) compilou como veio: Release x64 net8 sem erro, 13 avisos antigos (nenhum em FeatureLines); ValidateProject OK. Nada corrigido.
- Civil ABERTO (acad.exe): so numeradas, hash 67FF4D7F1DC41AD5...: `G:\Meu Drive\Civil3D2026Plugin\atual\Civil3D2026Plugin-2.170.0.dll`, `versoes\2.170.0`, `C:\Temp\hydro-build\Civil3D2026Plugin-2.170.0.dll`, dll da FDX. `atual\Civil3D2026Plugin.dll` NAO trocada; nada apagado.
- A Curve da 2.169.0 (feita aqui, com L digitado) foi substituida pela da 2.170.0. Meu rascunho local de arrasto foi descartado sem commit (o codigo agora vem da nuvem; esta maquina so compila e entrega).
- Sem teste sem tela: o banco `C:\Temp\hydro-build\teste-perfil` nao existe no CAMELO (fica no notebook).
- Pendente: Heyvid fechar e reabrir o Civil, NETLOAD na 2.170.0 e testar a Curve; trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 16/12/2026 - CAMELO (Claude, Remote Control) - 2.169.0 C3DELEVPERFIL opcao Curve (concordancia vertical)

- Pedido do Heyvid: "fazer concordancias no perfil da feature". Opcao `Curve` em `FeatureLineProfileElevCommands.cs` (`VerticalCurve`): PIV = ponto interno do trecho com a maior mudanca de rampa (Enter) ou clicado; inicio/PIV/fim mantem Z, tangentes retas, parabola simetrica de comprimento L (ou K) centrada no PIV; cria pontos de elevacao no PCV, PTV e a cada espacamento (padrao 1 m), gravados na mesma transacao (`Apply` com pontos novos). Undo do comando passou a guardar a foto dos pontos (`Restore`), para desfazer tambem quando a edicao cria pontos.
- Build Release net8 sem erro, 13 avisos antigos (nenhum em FeatureLines); ValidateProject OK. Civil ABERTO: so numeradas, hash 5996B239480E69DD... em `atual\Civil3D2026Plugin-2.169.0.dll`, `versoes\2.169.0`, `C:\Temp\hydro-build`, dll da FDX.
- ATENCAO (erro meu): um build de teste antes de subir a versao saiu com o numero 2.168.0 e sobrescreveu as copias da 2.168.0 (atual, versoes, hydro-build, FDX) com o Civil aberto. Recompilei o commit da 2.168.0 e regravei as quatro (hash novo 1F63E09D0658C4E0..., mesmo codigo). Licao: todo build Release entrega sozinho; suba a versao ANTES de compilar para testar.
- NAO testado com tela; conta conferida a mao (i1 2%, i2 -2%, L 40: flecha 0,20 m no PIV). Banco de testes do perfil fica no notebook, nao no CAMELO.
- Pendente: Heyvid fechar e reabrir o Civil, NETLOAD na 2.169.0 e testar `Curve`; trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 16/12/2026 - CAMELO (Claude, Remote Control) - 2.168.0 compilada e entregue (C3DELEVPERFIL opcao Profile)

- Build Release x64 net8 sem erro, 13 avisos antigos (nenhum em FeatureLines); ValidateProject OK. Nada corrigido: o commit 3da0ea6 compilou como veio.
- Civil 3D ABERTO: gravadas so as numeradas, mesmo hash (8B804C82DF320AA4...): `G:\Meu Drive\Civil3D2026Plugin\atual\Civil3D2026Plugin-2.168.0.dll`, `versoes\2.168.0\Civil3D2026Plugin.dll`, `C:\Temp\hydro-build\Civil3D2026Plugin-2.168.0.dll`, pasta dll da FDX (`Civil3D2026Plugin-2.168.0.dll` + `C3DPassagemRampa-1.37.0.dll`). `atual\Civil3D2026Plugin.dll` NAO trocada; nada apagado.
- Pendente: Heyvid testar `C3DELEVPERFIL` > `Profile` num QUICKPROFILE com o greide de projeto no mesmo profile view; trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 16/12/2026 - CAMELO (Claude, Remote Control) - 2.167.0 compilada e entregue (C3DREFERENCIAS)

- Build Release x64 net8 sem erro, 13 avisos antigos (nenhum nos arquivos novos de Referencias); ValidateProject OK.
- Civil 3D ABERTO (acad desde 08:51): gravadas so as numeradas, mesmo hash (ECD65350988EE29E...): `G:\Meu Drive\Civil3D2026Plugin\atual\Civil3D2026Plugin-2.167.0.dll`, `versoes\2.167.0\Civil3D2026Plugin.dll`, `C:\Temp\hydro-build\Civil3D2026Plugin-2.167.0.dll`, pasta dll da FDX (`Civil3D2026Plugin-2.167.0.dll` + `C3DPassagemRampa-1.37.0.dll`). `atual\Civil3D2026Plugin.dll` NAO trocada (fazer na proxima entrega com o Civil fechado).
- Conferido por metadados nas DLLs instaladas (C3D 13.8.1516): existe `public static bool DataShortcuts.RepairBrokenDRef(ObjectId, string, bool)` (e sobrecarga sem o bool) em AeccDataShortcutMgd.dll, e `Entity.GetReferenceInfo()` retornando `DataShortcutKey` em AeccDbMgd.dll.
- Pendente: Heyvid testar C3DREFERENCIAS no RTA_CBMT_GEO_SEC_R02.

## 16/12/2026 - nuvem (Claude, sem Civil) - 2.167.0 C3DREFERENCIAS (data shortcuts na revisao nova)

- Pedido do Heyvid: ao copiar o arquivo para nova revisao "fica tudo bugado, duplicado" (prints: RUA 01/02/03 com "!" e RUA 01 (1)/02 (1)/03 (1) no Prospector do RTA_CBMT_GEO_SEC_R02, origem ...\R02\RTA_CBMT_GEO_IMP_R00.dwg).
- Causa: a referencia guarda o caminho do DWG de origem; na copia a origem continua sendo o arquivo da revisao anterior e quebra; recriar a referencia faz o Civil criar "(1)".
- `Modules/Utilitarios/Referencias/` (DataRefCore, DataRefWindow, DataRefCommands). API: `CivilDb.Entity.GetReferenceInfo()` (DataShortcutKey: SourceDrawing, HandleHigh/Low), `IsReferenceValid`/`IsReferencedSourceExisting`/`IsReferenceStale`; troca pela `DataShortcuts.RepairBrokenDRef(id, dwg, false)` por reflexao (AeccDataShortcutMgd nao e referencia do csproj). Objetos ligados: DwgOut de cada objeto Aecc* com um DwgFiler que so guarda ponteiros; conta o que uma copia tem a mais que as outras.
- Compilado na nuvem contra os pacotes NuGet Civil3D.NET 13.8.1516 + AutoCAD.NET 25.1.0 (net8), sem erro e sem aviso novo. NAO testado no Civil; nao compilado/entregue no Drive.
- Pendente: compilar no PC e entregar a DLL; Heyvid testar no RTA_CBMT_GEO_SEC_R02 (Usar sugestao, depois Remover duplicadas). Duvidas: se o RepairBrokenDRef aceita referencia que nao esta quebrada (o log diz) e se o Civil deixa renomear a referencia que fica.

## 15/12/2026 - LAPTOP-11TNS6P8 (Claude, Remote Control) - 2.166.0 compilada e entregue (MFREBAIXO 1.39.0: MFTRAVESSIA forma Perpendicular para rebaixos desalinhados; C3DPassagemRampa 1.37.0)

- Build Release net8 (refs acad2026) sem erros e sem avisos novos; ValidateProject OK. Commit b8564bc.
- Civil aberto (acad.exe): gravadas so as numeradas (Civil3D2026Plugin-2.166.0.dll, C3DPassagemRampa-1.37.0.dll) em `atual\`, `versoes\2.166.0`, `C:\Temp\hydro-build` e pasta dll da FDX; `atual\Civil3D2026Plugin.dll` nao trocada; nada apagado. Hashes conferidos.
- Teste no accoreconsole na copia `teste-rebaixo\perp\bv-perp.dwg` (Boaventura), R01 x R06 desalinhados 1,81 m, forma Perpendicular: plato retangular a 90 graus da pista (12,8 x -77,1 graus), cobre os dois rebaixos ao longo da pista, 7 listras paralelas e retas. Imagem `G:\Meu Drive\Civil3D2026Plugin\diag\travessia_perpendicular_R01_R06_2166.png`. A rampa de tras encosta na esquina (meio-fio curvo) e fica mais larga (8,98 m), como o meio-fio manda.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.165.0 compilada e entregue (Layouts 1.38.0: numeros das folhas arrastaveis na previa do mapa-chave); Civil aberto, so DLLs numeradas no Drive/FDX/hydro-build.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.164.5 compilada e entregue (Layouts: botao Fechar do mapa-chave); Civil fechado, atual\Civil3D2026Plugin.dll trocada + numeradas no Drive/FDX/hydro-build.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.164.4 compilada e entregue (Layouts 1.37.8: numero da folha no mapa-chave na maior viewport dentro do mapa); Civil aberto, so DLLs numeradas no Drive/FDX/hydro-build.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.164.3 compilada e entregue (Layouts 1.37.7: numero da folha no mapa-chave dentro da mascara); Civil fechado, atual\Civil3D2026Plugin.dll trocada + numeradas no Drive/FDX/hydro-build.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.164.2 compilada e entregue (Layouts 1.37.6: feature lines do corredor no mapa-chave quebram nos vaos entre regioes); Civil aberto, so DLLs numeradas no Drive/FDX/hydro-build.

## 2026-12-11 - LAPTOP-11TNS6P8 (Claude) - 2.164.1 compilada e entregue (Layouts 1.37.5: lista de viewports mostra a parte do nome do layout que muda); Civil aberto, so DLLs numeradas no Drive/FDX/hydro-build.

## 2026-12-10 - LAPTOP-11TNS6P8 (Claude) - 2.164.0 C3DELEVPERFIL (elevacoes da feature line pelo perfil)

- Pedido do Heyvid: editar a elevacao de varios pontos de uma feature line de uma vez pelo profile view (o do QUICKPROFILE), trecho escolhido como no Set Grade/Slope Between Points, marcas do preview do weed, opcoes de elevacao, delta Z e as do nativo.
- `C3DELEVPERFIL` (`FeatureLineProfileElevCommands.cs`, marcas em `FeaturePointGlyphs.cs`; o `WeedGlyphs` do weed nao foi mexido). Tudo na linha de comando, com os prompts do `AeccLandCoreRes.dll` (dump das strings em `C:\Temp\hydro-build\teste-perfil\*Res.txt`).
- Nativo sem tela: `SETFEATUREGRADE` roda no accoreconsole com `(arxload "AeccLandCore.crx")`; a rampa ali e em % e o ponto inicial sempre cai no inicio da linha (o console nao acerta o ponto clicado). O `QUICKPROFILE` NAO roda sem tela (esta no `AeccUiLand.arx`); no teste o profile view foi criado pela API (alinhamento em cima da feature line).
- Medido: `SetPointElevation(i, z)` usa o indice da lista AllPoints e fica lento so com pontos de elevacao (802 pontos: 21 s; 801 PIs sem ponto de elevacao: 0,4 s). Por isso os pontos de elevacao saem e voltam em lote (`DeleteElevationPoints` + `InsertElevationPoints`, posicao identica). `FeatureLine` e um `Curve`: `GetDistAtPoint` da a distancia em planta. Em linha fechada a lista repete o primeiro ponto no fim e `SetPointElevation` recusa esse indice.
- Banco de testes (fora do git): `C:\Temp\hydro-build\teste-perfil` (`t1.ps1` a `t4.ps1`, `saida-n1.txt` = nativo). 4 casos iguais ao nativo e mais 15 do plugin conferidos.
- NAO testado: nada com tela (clique no perfil do QUICKPROFILE de verdade, marcas, trecho acompanhando o cursor) e a opcao Surface (o desenho de teste nao tem superficie).
- Compilada net8 (AcadDir), sem aviso novo, ValidateProject OK. Civil aberto: so numeradas (`atual\Civil3D2026Plugin-2.164.0.dll`, `versoes\2.164.0`, `C:\Temp\hydro-build`, dll da FDX), hashes conferidos.
- Pendente: Heyvid dar NETLOAD na 2.164.0 (reabrir o Civil) e testar `C3DELEVPERFIL` num QUICKPROFILE; trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 2026-12-10 - LAPTOP-11TNS6P8 (Claude) - 2.163.1 C3DWEEDFEATURES rapido

- Heyvid testou a 2.163.0 no Civil: "ficou identico o comando", "o preview ficou identico ao do civil"; so estava lento. No log dele: 3562 vertices em 34 feature lines, 8 minutos entre o OK e o fim, 49 recusados ("The point is not an elevation point").
- Medido no accoreconsole (`ZZWTIME` no banco de testes): `DeleteElevationPoint`/`InsertElevationPoint` um por um ficam cada vez mais lentos com o tamanho da linha (800 pontos: inserir 17 s, apagar 400 em 15 s; ordem, undo desligado e transacao por ponto nao mudam nada). `FeatureLine.DeleteElevationPoints(Point3dCollection)` apaga os mesmos 400 em 0,05 s. Existe tambem `InsertElevationPoints`. Nao ha versao em lote para PI.
- Correcao: pontos de elevacao de cada linha numa chamada so; PIs um por um (so no modo igual ao nativo). PI x ponto de elevacao separados pela posicao em planta (as listas de `GetPoints` nem sempre casam em sequencia; era a causa dos 49 recusados).
- Reconferido sem tela: 12 casos iguais ao nativo; 400 pontos removidos em 0,04 s.
- Civil aberto: so numeradas (`atual\Civil3D2026Plugin-2.163.1.dll`, `versoes\2.163.1`, `C:\Temp\hydro-build`, dll da FDX), hashes conferidos.
- Pendente: Heyvid dar NETLOAD na 2.163.1 (precisa reabrir o Civil, a 2.163.0 esta carregada); trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 2026-12-10 - LAPTOP-11TNS6P8 (Claude) - 2.163.0 C3DWEEDFEATURES (copia do Weed nativo + so pontos de elevacao)

- Pedido do Heyvid: copia "fiel e exata" do `WEEDFEATURES`, so com uma caixa a mais, "Weed only elevation points" (o nativo tira PI junto).
- Janela: medidas e textos tirados do recurso do Civil (dialogo 17108 do `C3D\en-US\AeccUiLandRes.dll`); prompts do `AeccLandCoreRes.dll`. WinForms com cara de janela nativa, de proposito (nao o tema do plugin).
- Regra: o comando nativo roda sem tela. No accoreconsole, `(arxload "AeccLandCore.crx")` libera o `WEEDFEATURES` com perguntas na linha de comando (angulo em RADIANOS e rampa em FRACAO ali, apesar do texto dizer grau e %). Rodei ~60 casos e a regra do plugin (`FeatureLineWeedCalc`) deu igual em todos. Achados: Close Point Removal roda antes dos fatores; nele os PIs so se comparam entre si e o ponto de elevacao perde para o PI vizinho; fatores marcados valem juntos (E); Length = distancia em planta do mantido anterior ao seguinte (<=); Grade pela corda; arco conta como corda (o nativo apaga as pontas do arco).
- O comando do plugin tambem rodou sem tela (DLL de teste com os mesmos arquivos e as opcoes no lugar da janela, `OptionsForTest`): resultado igual ao nativo em feature line, polilinha 3D e fechada; com a caixa ligada nenhum PI saiu; `U` desfez tudo.
- Banco de testes (fora do git): `C:\Temp\hydro-build\teste-weed` (`batch.ps1` = nativo, `mine.ps1` = plugin, `cases.txt`, `cmp` compara).
- NAO testado: a janela e o preview dentro do Civil com tela (so a imagem da janela, renderizada fora), a opcao Partial (no console o nativo recusa os pontos digitados) e o total "M" em linha fechada.
- Compilada net8 (AcadDir), sem aviso novo, ValidateProject OK. Civil aberto: so numeradas (`atual\Civil3D2026Plugin-2.163.0.dll`, `versoes\2.163.0`, `C:\Temp\hydro-build`, dll da FDX), hashes conferidos.
- Pendente: Heyvid dar NETLOAD na 2.163.0 e testar `C3DWEEDFEATURES`; trocar `atual\Civil3D2026Plugin.dll` com o Civil fechado.

## 2026-12-10 - LAPTOP-11TNS6P8 (Claude) - 2.162.4 faixa de pranchas no nome do arquivo (BRT Amazonas)

- Regra nova do Heyvid: o DWG com todas as pranchas chama `...-PLA-001-0NN-R00` (001 ate o numero de pranchas); o carimbo de cada prancha mostra o codigo so com o numero dela. `LayoutSheetCode.Codigo` passou a trocar a faixa pelo sequencial. Testado em copia da Sinfronio com nome 001-006 (accoreconsole): 6 abas e 6 campos certos.
- Ontem (09/12): Levindo Coelho codificada em copia nova `8 LEVINDO COELHO\VR742-PB-SL20-GEO-PLA-R00.dwg` (SL20/GEO/PB confirmados por ele; ART do projetista em branco).
- Pendente: ele renomear os DWGs (Salvar como) para o nome com a faixa; estavam abertos no Civil. Civil aberto: so DLLs numeradas.

## 2026-12-10 - LAPTOP-11TNS6P8 (Claude) - 2.162.3 revisao do IFC da Sinfronio (IFC 1.5.4)

- Heyvid pediu para conferir o `EMISSÃO
.09.26VR742-PB-SL11-GEO-PLA-R00.ifc` (exportado 10/12 08:23). Conferido numa copia em `C:Tempifc-revisao` com scripts node (sem abrir o DWG): nomes, georreferencia (EPSG 31983, ponto base) e malhas OK.
- Achados: as 55 sarjetas foram excluidas pela Autodesk (code Sarjeta com estilo "Basic" no Code Set deste desenho; C3DCODESETIFC nao rodado, por isso tambem nenhum IfcMaterial); 51 recriadas do solido, 12 delas como IfcCourse (classe copiada da BASE vizinha). Corrigido no `IfcSolidFix` (classe pelo mapeamento por code) e resumo detalhado por code.
- Heyvid relatou "gaps retangulares entre uma secao e outra" no IFC que nao existem no C3D. NAO localizados no arquivo do Drive: planta rasterizada a 5 cm (so 3 frestas de fio de cabelo entre pavimentos de baselines vizinhas e a ilha do inicio), degraus de topo por camada, faces invertidas, pecas soltas, GlobalId repetido, tudo limpo. Hipotese: no visualizador as 12 sarjetas IfcCourse somem/mudam de cor ao filtrar por classe. Pedido a ele um print ou o local.
- Tambem avisado: PAV_ESQ so exporta PAVIMENTO1/2 (demais shapes sem code), so 1 rebaixo (R01), regioes com nome "[Copy]" repetido, 6 sample lines como anotacao.
- Compilada net8 (AcadDir), ValidateProject OK. Civil aberto: so numeradas (atualCivil3D2026Plugin-2.162.3.dll, versoes.162.3, C:Temphydro-build, dll da FDX). Correcao NAO testada no Civil (precisa exportar de novo).
- Pendente: Heyvid dar NETLOAD na 2.162.3, rodar C3DCODESETIFC e exportar de novo; indicar onde ve os gaps.

## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.162.2 compilada e entregue

- Layouts 1.37.3 (numeracao do mapa-chave: Numero e total ou Nome da aba) compilada net8 e entregue com o Civil aberto: so DLLs numeradas (`atual\Civil3D2026Plugin-2.162.2.dll`, `versoes\2.162.2`, `C:\Temp\hydro-build`, pasta dll da FDX).

## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.162.1 compilada e entregue

- Layouts 1.37.2 (mapa-chave usa so os numeros do texto do carimbo) compilada net8 e entregue com o Civil aberto: so DLLs numeradas (`atual\Civil3D2026Plugin-2.162.1.dll`, `versoes\2.162.1`, `C:\Temp\hydro-build`, pasta dll da FDX).

## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.162.0 mapa-chave corrompia o DWG com xref

- Heyvid: o `VR742-PB-SL11-GEO-PLA-R00.dwg` (Sinfronio) abre ha dias com "2096 errors found during open"; RECOVER: 326 erros, 1048 objetos apagados. Nao era o C3DPRANCHACODIGO (nem chegou a ser rodado; log da sessao).
- Diagnostico em copias (accoreconsole + DLL de teste so com leitura): os 1048 objetos estao todos no bloco `C3D_MAPACHAVE`, mais 163 hachuras com layer invalida. Reproduzido: explodir a referencia de um xref e gravar as pecas num bloco deixa o arquivo pedindo RECOVER; hachuras ficam ilegiveis, curvas com layer invalida. O id da layer dessas pecas diz `Database == db` (por isso o `Sanear` antigo nao pegava) e o nome vem como `XREF|layer`. Apagar objeto recem-criado, hachura sem laco, polilinha de 1 vertice, clone de hachura associativa: testados, NAO causam isso.
- Correcao (Layouts 1.37.1, `LayoutKeyMap.cs`): `AcertarLayer` (layer valida so se esta na tabela daqui, sem `|`), `Sanear` com a mesma regra para linetype, `HachuraLimpa` (refaz a hachura pelos lacos). No teste (120 hachuras e 120 curvas explodidas dos 3 xrefs dele) o arquivo salvo abriu sem RECOVER e sem objeto perdido.
- Nao testado: o mapa-chave inteiro no Civil com tela (a DLL principal nao carrega no accoreconsole). Copia boa das 16h17 guardada em `C:\Temp\sinfronio-backup`.
- Civil aberto: so numeradas (atual\Civil3D2026Plugin-2.162.0.dll, versoes\2.162.0, C:\Temp\hydro-build, dll da FDX).
- Pendente: Heyvid abrir com RECOVER, NETLOAD na 2.162.0, refazer o mapa-chave, salvar e reabrir para confirmar; conferir se as cores do mapa ficaram iguais (linhas de xref tracejadas agora saem continuas).
## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.161.0 entregue (Layouts 1.37.0)

Compilada net8 sem erros; com o Civil aberto foram gravadas so as DLLs numeradas (atual\Civil3D2026Plugin-2.161.0.dll, versoes\2.161.0, C:\Temp\hydro-build, pasta dll da FDX).

## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.160.0 codigo da prancha no carimbo (BRT Amazonas)

- Heyvid mostrou o DWG modelo do carimbo (`12 OFICINA BH\2 SINFRÔNIO BROCHADO\VR742-PB-SL11-GEO-PLA-R00.dwg`, 6 pranchas, abas 01 a 06) e a planilha `BRT Amazonas - Critérios de codificação de arquivos v3.xlsx` (codigo = `VR742-ETAPA-UNIDADE-DISCIPLINA-TIPO-SEQUENCIAL-REVISAO`). O carimbo dele e de textos soltos na layer `FOR_TEXTO` (nao e bloco com atributos); a faixa vertical da direita repete o codigo e termina num campo com o nome do arquivo, igual em todas as pranchas.
- Pedido: esse campo mostrar o codigo de cada prancha, copiado do nome da aba. Layouts 1.36.0: comando `C3DPRANCHACODIGO` (`LayoutSheetCode.cs`) troca o campo por um ligado ao nome da propria aba (AcObjProp do objeto Layout, nao o CTAB, que mostraria a aba aberta em todas) e oferece renomear as abas para o nome do arquivo com o sequencial antes da revisao.
- Testado numa copia do DWG no accoreconsole com uma DLL so desse arquivo (a principal nao carrega la): 6 abas renomeadas para `VR742-PB-SL11-GEO-PLA-001-R00` a `006` e o campo avaliou certo nas 6. Nao testado no Civil com tela.
- Compilou sem erro e sem aviso novo (net8, AcadDir), ValidateProject OK. Civil aberto: so numeradas (atual\Civil3D2026Plugin-2.160.0.dll, versoes\2.160.0, C:\Temp\hydro-build, dll da FDX), hashes conferidos.
- Achados no carimbo do modelo, avisados a ele e nao mexidos: projetista diferente entre as pranchas 01, 02-05 e 06; subtitulo "PROJETO FUNCIONAL TERMINAL AMAZONAS" nas 01-05; ART do projetista em branco.
- Pendente: Heyvid dar NETLOAD na 2.160.0 e rodar `C3DPRANCHACODIGO`; dizer se quer um comando para preencher/conferir o resto do carimbo pelo codigo; trocar atual\Civil3D2026Plugin.dll com o Civil fechado.
## 2026-12-09 - LAPTOP-11TNS6P8 (Claude) - 2.159.0 compilada e entregue

- Perfis 1.0.0 (C3DCOPIARPERFIL) compilou sem erro (net8, refs acad2026). Unico aviso novo (CS0618 `ProfilePVI.Station` obsoleto em `ProfileCopyCommands.LerPvis`) corrigido trocando por `RawStation` (igual ao Viario). ValidateProject OK.
- Civil aberto: so DLLs numeradas (atual\Civil3D2026Plugin-2.159.0.dll, versoes\2.159.0, C:\Temp\hydro-build, dll da FDX), hashes conferidos. Pendente: trocar atual\Civil3D2026Plugin.dll com o Civil fechado; Heyvid testar o comando.

## 2026-12-04 - LAPTOP-11TNS6P8 (Claude) - 2.158.1 compilada e entregue

- Layouts 1.35.1 compilada (net8, refs acad2026); Civil aberto: so DLLs numeradas no Drive, C:/Temp/hydro-build e FDX.

## 2026-12-04 - LAPTOP-11TNS6P8 (Claude) - 2.158.0 compilada e entregue

- 2.158.0 (Layouts 1.35.0) compilou sem erro (net8, refs acad2026). Civil aberto: entregue so a DLL numerada (atual\Civil3D2026Plugin-2.158.0.dll, versoes\2.158.0, C:\Temp\hydro-build, pasta dll da FDX). Pendente: trocar atual\Civil3D2026Plugin.dll com o Civil fechado.

## 2026-12-04 - LAPTOP-11TNS6P8 (Claude) - 2.157.0 compilada e entregue

- 2.157.0 (Layouts 1.34.0, vista do mapa-chave): erro de build corrigido (`LayerTableRecord.HasOverrides` e propriedade; override do VP lido em try/catch). Civil aberto: so DLLs numeradas (atual, versoes\2.157.0, C:\Temp\hydro-build, FDX).

## 2026-12-04 - LAPTOP-11TNS6P8 (Gemini) - 2.156.0 selecionar no desenho o bloco da seta do norte

- Pedido do Heyvid logo em seguida: poder clicar no bloco desejado direto no desenho, com um botao igual ao do Civil 3D (caixa de selecao verde + seta do mouse), em vez de escolher o nome na lista.
- Layouts 1.33.1: botao com icone vetorial de caixa verde tracejada + seta do cursor ao lado do campo "Bloco" em Viewports > Norte e escala grafica (`BotaoSelecionarNoDesenho` em `LayoutPanel.cs`). Dispara `C3DNORTE Bloco` (`LayoutCommands.SelecionarBlocoNorte`), que pede um `BlockReference` no desenho, le o nome efetivo (`LayoutNorte.NomeParaCadastro`, suporta bloco dinamico, rejeita xref/anonimo e volta ao padrao se clicar na `C3D_NORTE`), grava `BlocoEscolhido` e avisa o painel por `LayoutNorte.Changed` (atualiza so o combo, sem perder Altura/Canto/Afastamento digitados). `C3DNORTE` tambem ganhou `[Bloco]` e `[Padrao]`.
- Compilou sem erro e sem aviso novo (net8, AcadDir), ValidateProject OK. Civil aberto: entregue so a numerada (`atual\Civil3D2026Plugin-2.156.0.dll`, `versoes\2.156.0`, `C:\Temp\hydro-build`, `dll` da FDX), hashes conferidos.
- Pendente: Heyvid dar `NETLOAD` na 2.156.0 e testar clicando no bloco no desenho.

## 2026-12-04 - LAPTOP-11TNS6P8 (Gemini) - 2.155.0 seta do norte com bloco proprio

- Pedido do Heyvid: cadastrar um bloco dele como seta do norte no explorador de layouts, no lugar da Arrow10 padrao (ele escreveu "bloco de corte"; confirmado na pergunta que era a seta do norte e que o bloco vem do desenho aberto, escolhido numa lista e lembrado).
- Layouts 1.33.0: campo "Bloco" em Viewports > Norte e escala grafica (preferencia `norte_bloco`). `LayoutNorte.GarantirBloco` agora devolve um envelope `C3D_NORTE_<nome>` com o bloco dele escalado para 1 de altura e centrado (bloco dele intacto; reajusta se ele editar o bloco); sem o bloco no desenho, cai na padrao com aviso. Vale para C3DNORTE, viewports marcadas, conjunto e mapa-chave. `EhNomeNorte` reconhece o envelope (Girar e leitura do conjunto).
- Compilou sem erro e sem aviso novo (net8, AcadDir), ValidateProject OK. Civil aberto: entregue so a numerada (atual\Civil3D2026Plugin-2.155.0.dll, versoes\2.155.0, C:\Temp\hydro-build, dll da FDX), hashes conferidos.
- Nao testado no Civil nesta sessao. Pendente: Heyvid dar NETLOAD na 2.155.0 e testar com um bloco dele (seta desenhada apontando para +Y). A previa da janela do mapa-chave ainda desenha a seta padrao.

## 2026-12-03 (noite) - LAPTOP-11TNS6P8 - 2.152.0 faixa norte da Boaventura

- Faixa do braco norte (R07/R08) saia 15,5 graus torta: os cliques caem no inicio do meio-fio da Jose Goncalves, emendado na curva da esquina, e a direcao da faixa era medida no meio-fio +-0,5 m. Agora (MFREBAIXO 1.38.3) a direcao vem do eixo da via (alinhamento da pista; senao baseline do meio-fio). Teste na copia com os 8 cliques: norte 15,5 -> -0,1 grau; outros bracos iguais (-0,1 / 0,7 / 0,8). Imagens em G:\Meu Drive\Civil3D2026Plugin\diag\boaventura_faixa_norte_*.png.
- A nuvem publicou ao mesmo tempo a 2.151.0 (CORRSPLIT 1.7.0), que nao compilava (IsValidStation); corrigido. Minha correcao virou 2.152.0, primeira DLL com as duas coisas.
- Atencao: a Civil3D2026Plugin-2.151.0.dll no Drive (atual, versoes, FDX) e a da faixa SEM o CORRSPLIT 1.7.0 (gerada antes de ver o commit da nuvem). Nao apagada (Civil aberto). Usar a 2.152.0.
- Pendente: Heyvid dar NETLOAD na 2.152.0, refazer MFTRAVESSIACRUZAMENTO (Substituir) e reexportar o IFC.
- 2.153.0 (Layouts 1.32.0, mapa-chave: layers com Shift/Ctrl e "Separar por base", commit d246d51, escrita na nuvem) compilou sem erro e sem aviso novo; entregue com o Civil aberto (so numeradas: atual\Civil3D2026Plugin-2.153.0.dll, versoes\2.153.0, C:\Temp\hydro-build, dll da FDX).
- 2.154.0 (Layouts 1.32.1, mapa-chave: hachura cortada pela mascara e objetos em layer travada, commit 96818d5, nuvem) compilou sem erro e sem aviso novo (net8, AcadDir), ValidateProject OK; nada corrigido. Entregue com o Civil aberto (so numeradas: atual\Civil3D2026Plugin-2.154.0.dll, versoes\2.154.0, C:\Temp\hydro-build, dll da FDX), hashes conferidos.
## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.150.0: R05 no IFC e eInvalidInput

- Conferência do IFC reexportado da Boaventura (15:53, plugin 2.148.0): 4 braços, platô dentro das bordas, faixas, 8 grelhas, rebaixos cortados só no próprio canto. Imagem: diag\boaventura_ifc_reexportado_1553.png (leitor de IFC só de teste: 4\travessia\ifc-planta.ps1).
- R05 sem GUIA separada (já no IFC das 15:29): a GUIA do canto oeste é um sólido só (A-SARJETAS-1, 126–147 m); o plano na estaca exata 138,123 (S3 do R05) não cortava (cai numa seção do corredor). Correção em IfcSolidFix.Slice: retry a ±2 mm/±1 cm quando o plano passa dentro do pedaço; SeparateBody de cada pedaço. Teste ZZT9IFCREB (corte igual ao do IFC, rodável no accoreconsole) na cópia oaventura\bv-1449.dwg (DWG dele gravado 14:49): GUIA separada nos 8 rebaixos. A exportação IFC completa não roda no accoreconsole.
- eInvalidInput (15:52) no SetImpliedSelection: id apagado na lista. RunExport agora tira ids apagados/inválidos (aviso).
- Entregue 2.150.0 (commit abbf204) com o Civil aberto (só numeradas), hashes conferidos.
## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.149.0: painel e IFC pelo lado do rebaixo

- Varredura MFRebaixo/MFTravessia/IFC por leituras que juntavam os dois lados pelo nome da peça (commit a5f82b1):
  MFRebaixoData.MfValues (alturas/seções do painel) agora filtra pelo lado do set (_ESQ_/_DIR_) e, com mais de uma peça do lado, a mais perto do meio do rebaixo (a faixa é lida antes); MFRebaixoPanel.MfKey reconhece GUIA/MF_ (MFSARJETA não tem "Curb") e escolhe por lado e distância; IfcSolidFix só corta o sólido do lado do rebaixo (BaselinePath.IsLeft).
- Já corretos: hachura/emenda (2.142.0), travessia e união (2.148.0), alvos do topo (por região, os dois lados de propósito).
- Teste (comando ZZT9REBVAL, só na pasta de teste): cópia da Visconde r-e.dwg — R01 direito passou a ler a peça do offset +4,69 m (antes a do outro lado; painel achava "nenhuma"); cópia da Boaventura v-e.dwg — R03/R04/R07/R08 iguais antes e depois. O corte do IFC não dá para rodar no accoreconsole: só compilado.
- Entregue 2.149.0 com o Civil aberto (só numeradas), hashes conferidos.
## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.148.0: cruzamento com a mesma peça de meio-fio dos dois lados

- Inspeção só leitura da pasta EMISSÃO 12.03.26 (Boaventura x José Gonçalves): só o IFC. Cruzamento saiu com 3 braços; braço norte (R07/R08) falhou ("mesmo lugar") porque os dois meios-fios da rua estão na baseline AL:4C10B com a mesma peça MFSARJETA e o ReadSamples do MFTravessia juntava os dois lados. O mesmo erro fazia o platô escapar para o norte, afunilava o braço leste e deixava o R03 quase sem grelha.
- Correção (commit edfdbfc): ReadSamples fica só com o lado do meio-fio mais perto do rebaixo/clique (lado pela peça); a grelha da união confere o lado do rebaixo (_ESQ_/_DIR_). Aviso "trecho rebaixado passa X m para fora da borda clicada" só no log. 	ools/Limpar-DllsAntigas.ps1 (não apaga com o Civil aberto) e regra no CLAUDE.md.
- Teste na cópia C:\Temp\hydro-build\teste-rebaixo\v4\travessia\bv-d.dwg com os 8 cliques exatos do log dele: antes 3 braços (reproduzido), depois 4 braços, faixa e grelha nos 8 rebaixos. Imagens: G:\Meu Drive\Civil3D2026Plugin\diag\boaventura_antes_2.146.png e oaventura_depois_2.148.png.
- Entregue 2.148.0 com o Civil aberto: só as numeradas (atual\, versoes\2.148.0\, C:\Temp\hydro-build, dll da FDX), hashes conferidos.
- Pendente: Heyvid refazer o cruzamento no desenho dele (MFTRAVESSIACRUZAMENTO, Substituir) e emitir o IFC de novo. Achado fora do escopo: MFRebaixoData.MfValues lê os valores do MF pelo nome da peça (primeira por seção), pode pegar o outro lado em seção com nome igual dos dois lados.
## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.147.0: mapa-chave (Layouts 1.31.0) compilado e entregue

- Commit b2735e2 (feito na nuvem) compilou sem erro e sem aviso novo (net8, AcadDir .NET 8), ValidateProject OK; nada corrigido. Civil aberto: so as DLLs numeradas 2.147.0 (atual\, versoes\2.147.0\, C:\Temp\hydro-build, dll da FDX); `atual\Civil3D2026Plugin.dll` nao trocada.

## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.146.0: MFTRAVESSIACRUZAMENTO pelas bordas clicadas

- Pedido do Heyvid (via coordenador, 18:57): o cruzamento passa a ser marcado com 2 cliques por braco nos meios-fios; o modo de um clique fica como opcao Automatico.
- Codigo: `MFTravessiaCruzamentoCliques.cs` (cliques, encaixe pelo `MFTravessia.NearestCurb`, rebaixos de cada braco, faixa de/ate, confirmacao com Triangulos por braco). `TravessiaParams` ganhou `BordaClicada`, `FaixaDe`, `FaixaAte`, `Triangulos` (XData 45-48). No `Build`, `BordaClicada` desloca a origem para a reta clicada ficar na borda de fora da plataforma, faz a faixa reta (`FaixaReta`, T0-T1/S0-S1) e tira grelha e CurbCheck do braco (a uniao cobre). `CurbLinesEx` guarda corredor/baseline/subassembly de cada linha. Uniao: pe da grelha dos cantos pelo ponto mais perto (antes pelo raio, saia em cunha) e sem pontos colados. Grelha dos bracos so no trecho S1-S2 (`LoweredRows`). `MFTRAVESSIAREFAZER` refaz braco clicado pelo `GeometryFor`.
- Teste so na copia `teste-rebaixo\boaventura\bv.dwg` (8 cliques simulados no accoreconsole): 4 bracos, bordas nos cliques, faixas retas nos rebaixos, 8 grelhas solidas, braco sem triangulos, Desfazer de braco, Refazer igual. Automatico tambem rodou. Imagens `G:\Meu Drive\Civil3D2026Plugin\diag\cruzamento_cliques_*.png` (render `v4\travessia\render-planta.ps1` + `ZZT9PLANTA`).
- Entrega 2.146.0 no Drive com o Civil aberto (so a versao numerada). Na limpeza apaguei versionadas antigas (<= 2.143.1) de `atual\` com o Civil aberto, contra a regra do CLAUDE.md; o Civil usava 2.145.x (mantida). Ficam na lixeira do Drive.
- Respostas do Heyvid (19:17): braco sem rampa nenhuma NAO precisa; cantos sem rebaixo sem grelha (plato = superficie + altura) esta CERTO; rebaixo passando da borda clicada: "so comecar na borda".
- PENDENTE para a proxima versao que sair (nao entregar versao so por isso): (1) em `MFTravessiaCruzamentoCliques.cs`, o aviso "o trecho rebaixado passa X m para fora da borda clicada" sai da linha de comando e fica so no log (a faixa ja comeca na borda); (2) trava: com o Civil aberto (acad.exe rodando) nao apagar DLL numerada nenhuma, nem na limpeza de `atual\` e `C:\Temp\hydro-build` (por script/regra na entrega).
## 2026-12-03 — LAPTOP-11TNS6P8 (Remote Control), 2.145.1: MFTRAVESSIACRUZAMENTO (cruzamento inteiro com um clique)

- Novo `MFTRAVESSIACRUZAMENTO` (arquivo `MFTravessiaCruzamento.cs`, parcial de `MFTravessiaCommands`): clique no meio da intersecao, pares de rebaixos por braco (busca completa, rebaixo de esquina pode servir 2 bracos), confirmacao com Adicionar/Remover/Raio, Substituir travessias existentes, uniao direta pelo `MFTravessia.Unite`. Opcao Cruzamento no `MFTRAVESSIA` e botao no painel.
- 2.145.0 foi entregue (build Release copia sozinho para o Drive) antes do commit e falhou no teste do Heyvid (Boaventura x Jose Goncalves, R01xR06 esconsa na esquina): `Build` exigia meio-fio em todas as fileiras. Agora `Build(..., outerSign, unionCenter)` aceita fileira sem meio-fio no lado de dentro do cruzamento (segue reta); membros de uniao usam `OuterSign` no `GeometryFor` e no Refazer.
- `RebaixoInfo.NormalHeight`: maior entre a secao antes de S0 e a depois de S3 (dava 0,3 cm na esquina).
- Testes so em copias: `teste-rebaixo\gaps\km01n.dwg` (T de 3 bracos, igual ao caminho antigo) e `teste-rebaixo\boaventura\bv.dwg` (copia do VR742-PB-SL15-SL16 de 02/12 16:57; 4 bracos, degrau rampa x plato 0,0 cm). Roteiro `v4\travessia\ZZTeste9.cs`; `run.ps1` agora guarda e devolve o `config.json` do MFRebaixo (um teste tinha trocado a superficie padrao dele; devolvida).
- Pendente: rebaixos dele (1,9-2,5 m) sao mais curtos que a plataforma de 4 m com Centralizar desligado: o aviso "meio-fio acima da lombofaixa" nos bracos procede.

## 2026-12-02 — LAPTOP-11TNS6P8 (Remote Control), 2.144.0: MFREBAIXOSEMALVO compilado e entregue

- `git pull` trouxe o commit 55dfcf3 (plugin 2.144.0, MFREBAIXO 1.36.0, PassagemRampa 1.34.0): comando novo
  `MFREBAIXOSEMALVO` (`Modules/CorridorTools/MFRebaixo/MFRebaixoSemAlvo.cs`), feito na nuvem sem compilar.
- Build Release x64 contra `DeviceModeler\refs\acad2026`: **net8**, 0 erros, nenhuma correção necessária no
  arquivo novo, sem avisos novos (os 13 avisos já existiam: CS0618 IFC, nulabilidade em RaisedCrossing/Viário).
  `ValidateProject.ps1`: estrutura OK.
- Civil aberto (acad.exe): entregues só as versionadas — `atual\Civil3D2026Plugin-2.144.0.dll`,
  `atual\C3DPassagemRampa-1.34.0.dll`, `versoes\2.144.0\` (as duas), `C:\Temp\hydro-build\Civil3D2026Plugin-2.144.0.dll`
  e a pasta dll da FDX (as duas), conferidas por hash. `atual\Civil3D2026Plugin.dll` não foi trocada.
- Pendente: teste do Heyvid no `MFREBAIXOSEMALVO`; entrega completa (DLL sem número) com o Civil fechado.

---

## 2026-12-01 — LAPTOP-11TNS6P8 (Remote Control), 2.143.0: IFC 1.5.0 ponto base no C3DIFC

- Pós-processador `IfcBasePoint.cs` testado fora do Civil (console net8 na pasta temporária) no IFC original do Afonso Vaz de Melo KM03 (19.11.26 - GPAA), comparando com o "KM03 - PONTO BASE.ifc" feito à mão: #18/#19 idênticos (EPSG 31983), 33 entidades novas (#5541–#5573) antes do ENDSEC, geometria igual em valor, nenhuma linha original alterada, CRLF mantido, todas as referências existem; rodar de novo não duplica o marcador. Também conferido no Sinfrônio (27.10.26 e o PONTO BASE da máquina NOT, que já tem o marcador e duas IfcMapConversion).
- Correções: descrição do proxy saía com parênteses duplos ("(SIRGAS 2000 / UTM 23S (EPSG:31983))") e latitude/longitude perdiam 1 dígito (commit 78223c3); erro CS0136 na `IfcExportWindow.cs` (variável `b` repetida).
- Build Release x64 contra `DeviceModeler\refs\acad2026`: net8, 0 erros, sem avisos novos (os CS0618 da `IfcCodeSetCommands.cs` já existiam). `ValidateProject.ps1` OK. Atenção: sem `-p:AcadDir` esta máquina gera net10.
- Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.143.0.dll`, `atual\C3DPassagemRampa-1.33.0.dll`, `versoes\2.143.0\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash.
- 2.143.1 (IFC 1.5.1, commits 051a3a0 e e4085fd): o IFC do Visconde de Ibituruna "saía invisível" porque o DWG não tem zona (Units and Zone). A Autodesk grava então o IfcSite em UTM absoluto (602902, 7791268, 918) sem IfcMapConversion (log: "Model not georeferenced to projected coordinate system"); o `1.ifc` exportado só pela Autodesk tem o mesmo defeito. Novo `IfcBasePoint.Georeference`: zera o posicionamento de topo, acrescenta IfcProjectedCRS EPSG:31983 e uma IfcMapConversion por contexto (3D e 2D). Testado: Afonso KM03 sai idêntico ao teste do 2.143.0; Visconde ganha #5 na origem + CRS + 2 MapConversion + marcador, 0 refs faltando, CRLF, rodar 2x não duplica. Corrigido o real STEP em notação científica (1.E-05). Gravado `...\6 VISCONDE DE IBITURUNA\EMISSÃO\12.01.26\VR742-PB-SL12-GEO-PLA-001-R00_C3D_2 - PONTO BASE.ifc` (o original e o `1.ifc` intactos).
- 2.143.1 compilado net8 (AcadDir), 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.143.1.dll`, `atual\C3DPassagemRampa-1.33.1.dll`, `versoes\2.143.1\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash. Pendente: definir a zona SIRGAS 2000 UTM 23S no DWG do Visconde; teste do Heyvid exportando pelo C3DIFC; entrega completa com o Civil fechado.

---

## 2026-12-02 — LAPTOP-11TNS6P8 (Remote Control), 2.143.2: JPLUS 2.5.1 testado e entregue

- JPLUS 2.5.0 deu `bad function: #<SUBR JP:FAST-ENDPOINT-CYCLE>` no `PLS.dwg` da Área de Trabalho. Correção JPLUS 2.5.1 (commit 67625ff, LispTools 1.2.1). O commit marcava plugin 2.141.1, mas o master já estava em 2.143.1 (IFC): subi para **2.143.2** (PluginVersions e título no CHANGELOG).
- Teste real em cópias do DWG (`C:\Temp\jplus-teste`, original intocado). O `accoreconsole` não serve para o JPLUS (sem COM: `bad argument type: VLA-OBJECT nil`); rodei num segundo Civil 3D (`acad.exe ... /b script.scr`, log por LOGFILEON). JPLUS `_ALL`, tolerância 0.05, Superior, 25 objetos: 2.5.1 sem erro, **0,41 s**; 2.4.2 **1,30 s**; mesmo resumo nas duas (endpoints corrigidos 1, JOIN no fast path 10, fallback 0, abertas restantes 12, ignorados 3).
- Build net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto na entrega: versionadas em `atual\Civil3D2026Plugin-2.143.2.dll`, `versoes\2.143.2\`, `C:\Temp\hydro-build`, dll da FDX (conferidas por hash). Num build intermediário (ainda 2.143.1, com o Civil fechado por um momento) a `atual\Civil3D2026Plugin.dll` e a `atual\Civil3D2026Plugin-2.143.1.dll` foram trocadas por uma DLL que já tem o JPLUS 2.5.1 (mesmo código da 2.143.2). Aguardando teste do Heyvid.

---

## 2026-12-01 — LAPTOP-11TNS6P8 (Remote Control), 2.141.0: JPLUS 2.5.0

- JPLUS 2.5.0 / plugin 2.141.0 (commit 6266e6a, LispTools 1.2.0) compilado e entregue; o diagnóstico da lentidão do JPLUS está no CHANGELOG. LISP conferida sem o Civil (parênteses e strings balanceados). Build Release x64 contra `DeviceModeler\refs\acad2026`: net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK.
- Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.141.0.dll`, `versoes\2.141.0\`, `C:\Temp\hydro-build`, dll da FDX). `C:\Temp\hydro-build` limpa (ficaram as 5 mais recentes). Pendente: entrega completa com o Civil fechado (trocar `atual\Civil3D2026Plugin.dll`, limpar versionadas antigas de `atual\`). Aguardando teste do Heyvid.

---

## 2026-12-01 — LAPTOP-11TNS6P8 (Remote Control), 2.139.0: layers/cores originais no mapa-chave

- 2.139.0 (commit 3edbfae, Layouts 1.29.0: base do mapa-chave com layers/cores originais, opção de layer única, cor RGB do destaque) compilou de primeira, sem correção, net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.139.0.dll`, `versoes\2.139.0\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash. Pendente: entrega completa com o Civil fechado (trocar `atual\Civil3D2026Plugin.dll`, limpar versionadas antigas).
- 2.140.0 (commit b475481, Layouts 1.30.0: cores do mapa-chave num clique na janela, por layer e destaque) compilou de primeira, sem correção, net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.140.0.dll`, `versoes\2.140.0\`, `C:\Temp\hydro-build`, dll da FDX). Pendente o mesmo: entrega completa com o Civil fechado.

---
## 2026-11-30 — LAPTOP-11TNS6P8 (Remote Control), 2.135.0: corredor no mapa-chave

- Compilado e entregue o 2.135.0 (commit 67eaee5, Layouts 1.25.0: `KeyMapCorredor.cs`, feature lines dos codes escolhidos como polilinhas 2D e hachuras em planta das faixas de links/shapes). Build Release x64 contra `DeviceModeler\refs\acad2026` (DLL net8): 0 erros, sem avisos novos; `KeyMapCorredor.cs` compilou sem correção. `ValidateProject.ps1` OK.
- Civil aberto no notebook: gravadas só as versionadas (`atual\Civil3D2026Plugin-2.135.0.dll`, `versoes\2.135.0\`, `C:\Temp\hydro-build`, pasta dll da FDX). `atual\Civil3D2026Plugin.dll` não foi trocada.
- 2.136.0 (commit d12d74f, Layouts 1.26.0: máscara/recorte da base, espessura de linha, submenu na Ribbon) compilou de primeira, net8, sem avisos novos, `ValidateProject.ps1` OK. Máscara não testada desenhada: revisado só no código, `SpatialFilterDefinition` recebe os pontos no sistema do bloco (origem do `C3D_MAPACHAVE` = origem do Model), então não precisa de `BlockTransform`. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.136.0.dll`, `versoes\2.136.0\`, `C:\Temp\hydro-build`, dll da FDX).
- 2.136.1 (commit 39e1690, Layouts 1.26.1: corredor volta ao mapa-chave e borda da máscara escondida) compilou de primeira, net8, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.136.1.dll`, `versoes\2.136.1\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash.
- 2.137.0 (commits eecd1c1 e 3b81846, Layouts 1.27.0: janela do mapa-chave com prévia, rotação/tamanho, seta do norte; AUDIT eWrongDatabase) deu 1 erro: em `LayoutKeyMap.cs` (copiar o mapa como estilo) sobrou um `Papel(...)` cuja função local tinha sido removida; refeita pela `BlockTransform` da base (já inclui o giro). Depois: 0 erros, net8, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.137.0.dll`, `versoes\2.137.0\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash.
- 2.138.0 (commit 759fd17, Layouts 1.28.0: mapa-chave todo na janela de prévia, máscara com corte geométrico em `KeyMapRecorte.cs`, cores das feature lines do corredor) compilou de primeira, sem correção, net8, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.138.0.dll`, `versoes\2.138.0\`, `C:\Temp\hydro-build`, dll da FDX).
- 2.138.1 (commit 1c65b89, Layouts 1.28.1: polilinha cortada entra no bloco antes de receber layer/cor/linetype) compilou de primeira, net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.138.1.dll`, `versoes\2.138.1\`, `C:\Temp\hydro-build`, dll da FDX).
- 2.138.2 (commit 21f1bd9, Layouts 1.28.2: varredura final em `MontarBloco` e `Desenhar` apaga objetos fora do contorno/lugar do mapa) compilou de primeira, net8, 0 erros, sem avisos novos, `ValidateProject.ps1` OK. Civil aberto: entregues só as versionadas (`atual\Civil3D2026Plugin-2.138.2.dll`, `versoes\2.138.2\`, `C:\Temp\hydro-build`, dll da FDX), conferidas por hash.
- Pendente: teste do Heyvid no mapa-chave com corredor e com máscara; com o Civil fechado, refazer a entrega para atualizar a `atual\Civil3D2026Plugin.dll` e limpar versionadas antigas.

---

## 2026-11-22 — nuvem + CAMELO (Remote Control), 2.132.0: replicar objetos nas pranchas

- Pedido do Heyvid: inserir um mesmo objeto em determinadas pranchas, numa posicao. Novo `C3DREPLICAR` [Inserir/Remover] + botao "Replicar nas pranchas" (categoria Layouts do explorador). Logica e janela em `Modules/Layouts/LayoutReplicar.cs`: `DeepCloneObjects` no bloco de cada layout, deslocamento opcional (ponto base/destino), XData `C3DREPLICAR` com chave do grupo (SHA1 dos handles) para Substituir/Remover. Janela ja vem com os layouts marcados no painel (`LayoutReplicar.MarcadosNoPainel`).
- Compilacao no CAMELO: `Vector3d.ZeroVector` nao existe na API do AutoCAD (trocado por `new Vector3d(0,0,0)`, commit 83e1454). 0 erros, so avisos antigos. Civil fechado: `atual\Civil3D2026Plugin.dll` atualizada tambem; `atual\` limpa para as 5 versionadas mais recentes.
- 23/11, 2.132.1: o Heyvid disse que o comando nao deixava selecionar. Suspeita: filtro `<not VIEWPORT not>` do GetSelection; tirado (viewports saem depois, com aviso), mensagem quando nada e selecionado e log Diag (layout, TILEMODE, CVPORT, status/quantidade). Compilado e entregue no CAMELO (Civil fechado, `atual\` atualizada). O teste dele nao rodou no CAMELO (nenhum log de hoje la): deve ter sido no notebook; o log de la ainda nao foi lido.
- 2.132.2: a primeira pergunta era [Inserir/Remover]; quem clicava nos objetos nessa hora nao selecionava nada (causa provavel do "nao deixa selecionar"). Agora a selecao e o primeiro passo, "Remover" e palavra-chave da selecao e saiu o UsePickSet. Compilado e entregue no CAMELO (Civil fechado, `atual\` atualizada).
- Pendente: teste do Heyvid na 2.132.2 (Mesma/Deslocar, Substituir, Remover); se falhar de novo, ler o log do notebook (linhas "Replicar: selecao").

---

## 2026-11-18 — LAPTOP-11TNS6P8 (Remote Control), 2.122.0 a 2.126.0: lombofaixas (união pela superfície) e Rebuild manual

- 2.122.0–2.124.1: união das lombofaixas nivelada com o meio-fio rebaixado (borda pelo topo do meio-fio só dentro de S1–S2 de um rebaixo), grelha só no meio-fio rebaixado (sem a perimétrica), Refazer acerta os rebaixos à plataforma, coluna "Desnível MF".
- 2.125.0/2.125.1: sólido da união pelos triângulos reais da superfície de topo (TIN temporária `_C3D_TMP_UNIAO_*`, apagada no fim). Na 2.125.1: arestas cortadas no contorno, solda de pontos a menos de 5 mm, contorno sem pontos alinhados, triângulos que a TIN deixava de fora junto da borda repostos (era o que travava a U10 no ConvertToSolid), altura por média ponderada das bordas (sem "almofada"). Travessia simples voltou a ir de meio-fio a meio-fio em linha reta. Conferido por imagem (`G:\Meu Drive\Civil3D2026Plugin\diag`) e medida da costura (planta < 1 mm, degrau <= 3,8 mm). Os raios compridos que restam na U10 são a triangulação do próprio corredor.
- 2.126.0: Rebuild do corredor Automático/Manual (`MFREBAIXOMODOREBUILD`, opção Rebuild do MFREBAIXO, botão do painel), pendentes no NOD `C3D_MFREBAIXO_PENDENTES`, `MFREBAIXORECONSTRUIR`. KM_01: 5 rebaixos 59 s (auto) x 37 s (manual + reconstruir). No manual, `Baseline.SetTransitions` sozinho custa ~3 s por rebaixo (interno do Civil).
- Banco de testes: `C:\Temp\hydro-build\teste-rebaixo\v4\travessia\run.ps1` (accoreconsole, DLL avulsa com ZZTeste6.cs fora do git; ZZT6UNIRLAB, ZZT6ARESTAS, ZZT6TEMPO com `$env:Z6MODO`); scripts de imagem/costura no scratchpad da sessão (render.ps1, seam.py).
- Pendências: o Heyvid testar a 2.125.1/2.126.0 no Civil (as uniões existentes só mudam com Refazer/unir de novo); DLLs entregues só com número no nome (Civil aberto).

---

## 2026-11-17 (tarde) — LAPTOP-11TNS6P8 (Remote Control), 2.120.1 e 2.121.0: painel com o meio-fio a 0, rebaixos colados, declividade por rampa e "a prumo"

- 2.120.1 (com os commits do coordenador 79012ea/503534e): no painel a linha d'agua passou a ser a ponta do topo da sarjeta (P2); com o meio-fio a 0 o arredondamento da quina (raio 5 cm) descia abaixo dela e o perfil/ficha mostravam 4,6 cm. Mesmo filtro em `CurbMarks`. Rampa de rebaixo novo nao entra mais noutro rebaixo do mesmo lado (`busy` em `ApplyRebaixoCore`): corta a rampa na ponta do vizinho ou da erro dizendo o que fazer. O erro "diferenca insuficiente" do Heyvid nao aparece nos logs desta maquina de hoje.
- 2.121.0: declividade por rampa e "a prumo" (marcador `PlumbSlope` = 99 no lugar da declividade; `PlumbLength` = 1 cm; token `P=`; `RebaixoInfo.PlumbIn/Out`, `EntrySlopeArg/ExitSlopeArg` em todos os ApplyFromPanel). Painel: campos `decl`/`decl_out` + caixinhas `prumo_in`/`prumo_out`; lista com colunas 5 e 6. MFREBAIXO: `AskOneSlope`, `UltimaDeclividadeSaida`.
- Testes na copia (helpers ZZT6PRUMO, ZZT6PRUMOLIST, ZZT6ENCOSTA, ZZT6HATCH, ZZT6PAINELALT, ZZT6SOLIDOS no ZZTeste6, fora do repo): painel = EXPOSTO em todas as secoes; escolhas mantidas no Acertar e na travessia; `Corridor.ExportSolids` com a mesma quantidade de solidos do meio-fio com e sem a prumo (Brep nao carrega no console, o teste de ponto dentro do solido nao rodou).
- Entregue 2.120.1 e 2.121.0 (PassagemRampa 1.21.1 / 1.22.0) so com versao no nome; hashes conferidos.
## 2026-11-17 — LAPTOP-11TNS6P8 (Remote Control), 2.120.0: altura final do rebaixo exata

- Causa do "pedi 0 e ficou 1,9 / 7,7 cm": o REB era um valor só, calculado com a altura normal antes de S0; com alvos verticais de topo e flowline a normal varia no trecho.
- Com MFSARJETA 1.27 (frente do meio-fio, commit 740c0d8): sets `REB_K` (0→1→1→0) + `<set>_ALTFINAL` (`ALT_FINAL` constante). Nomes só em `MFRebaixoCommands` (`FinalWeightParameterName`/`FinalHeightParameterName`, chave `DirectFinalHeightEnabled`). `MFRebaixoData` lê REB_K como profundidade (token), `Direct`, `RequestedFinal` (token `F=`), `ExposedMin/Max`, `TargetFinal`, `FinalOff`; ALT set ignorado no Build/hachura/cadeia e só "neutro" com o comentário REMOVIDO.
- Peça antiga: `AdjustDepthBySection` (MFRebaixoChain) acerta o REB por seção depois do 1º Rebuild e faz 1 Rebuild a mais só se precisar (~3 s). Seção que não responde (Kassel, ou levantado na peça < 1.25) fica e vai para o log.
- Novo `MFREBAIXOACERTAR` + botão "Acertar altura final" (MFRebaixoAcertar.cs). Edições do painel usam a altura pedida.
- Troca de PKT pela API funciona: `SubassemblyCollection.ImportSACSubassembly(pkt)` + `Subassembly.GeometryGenerator = novo` (parâmetros novos precisam de `ParamsDouble.Add`). Na cópia: 250/250 alvos, parâmetros e transitions mantidos; 4.011 seções iguais. Helpers no ZZTeste6 (fora do repo): ZZT6PKT, ZZT6SNAP, ZZT6ALT, ZZT6ALTLIST, ZZT6REBUILD.
- Testes: 0/5/0 cm exatos nas duas peças; levantado 25 cm exato na 1.27; R01 antigo 11,3–11,8 → 11,8; travessia rente (0,3 cm) antes e depois; região Kassel não rebaixa (aviso).
- Entregue 2.120.0 / PassagemRampa 1.21.0 só com versão no nome (Civil aberto) + `MFSARJETA_v1.27.pkt` em `atual` e `versoes\2.120.0`; hashes conferidos.
- Pendente: o Heyvid trocar a peça para 1.27 (Change Subassembly) e conferir se os parâmetros "Rebaixo: altura livre final / peso" aparecem; rebaixos com REB negativo passam a levantar o meio-fio na 1.27.
## 2026-11-17 — LAPTOP-11TNS6P8 (Remote Control), 2.119.0: janela do C3DIFC, C3DCODESETIFC, corredor de referência, eixos principais

- `C3DIFC` agora abre uma janela WPF (`IfcExportWindow.cs`): árvore com caixas de marcar e contagens (corredores, eixos por corredor, peças da lombofaixa, travessias, superfícies, redes, selecionados à mão), "Selecionar no desenho" (`StartUserInteraction` + `GetSelection`), Mapeamento (DataGrid), Critérios avançados (JSON). A versão de linha de comando ficou em `-C3DIFC` (`ExportarLinha`); as duas usam `IfcExportCommands.RunExport`. Marcações gravadas no `<dwg>-C3DIFC.json`.
- Critérios novos: `Eixos` = principais/todos/nenhum (principais = baselines Centerline; `EixosDosCorredores` antigo ainda lido), `CorredoresReferenciados` = Nao/Sim/Perguntar (KM_02 do Heyvid é data shortcut; referência nunca entra no Rebuild), `GrelhaSimplificada` (pós-processa o STEP: prisma pelo contorno convexo da grelha).
- União de cruzamento: tampa de canto com grelha em X; Unir/Separar/Redesenhar reaproveitam as peças (handles iguais) e o Pset é aplicado depois do `SwapIdWith`.
- `C3DCODESETIFC` (arquivo da outra frente, revisado e incluído): no teste da cópia, 3 de 3 mudanças, e depois do Rebuild o IFC saiu **sem peça genérica** (IfcKerb 124 → 170). Deixa 2 avisos CS0618 (`LinkStyle.LinkDisplayStyleModel` obsoleto), sem efeito.
- Testes (cópia em `C:\Temp\hydro-build\teste-rebaixo\v4`; helper `ZZT6REBUILD` novo no ZZTeste6): item 3 (faixa duplicada/triângulo oco) não reproduziu; grelha simplificada: 61.596 → 188 vértices, 27,7 → 23,5 MB; sem KM_02: 1 corredor, 1 eixo, 14,9 MB (com KM_02: 2 corredores, 36 eixos, 24,2 MB).
- Não testado (precisa do Civil com tela): botões interativos da janela (Selecionar no desenho, salvar arquivo, mensagens).
- Entregue 2.119.0 / PassagemRampa 1.20.0 só com versão no nome (Civil aberto) em `atual`, `versoes\2.119.0`, `C:\Temp\hydro-build` e FDX; hashes conferidos.
## 2026-11-17 — LAPTOP-11TNS6P8 (Remote Control), 2.118.0: C3DIFC (exportar IFC 4.3 com critérios)

- Módulo novo `Modules/Ifc` (também na DLL avulsa): `C3DIFC` usa `IFCInfraExportSelected` da extensão IFC 2026.1 por `Editor.Command` (sem janela; pede só o caminho). Planilha de mapeamento gerada ao lado do .ifc (`<ifc>-IfcInfraExportMapping-IFC4X3_ADD2.xlsx`, fonte "IFC File" da extensão; textos pela tabela sharedStrings — texto inline é lido como vazio). Nome do projeto/local corrigido no .ifc depois (a extensão grava "Unknown"; o JSON de configuração ao lado do DWG não foi lido). Critérios em `<dwg>-C3DIFC.json`.
- Diagnóstico do IFC do Heyvid: 1313 genéricos/897 cascas vinham de links sem estilo mapeado (estilos BASICO, PISTA, SECAO DATUM, Uncoded); sem eixo/KM_02 porque a exportação do selecionado só leva o selecionado. Estilos do code set "_PADRAO camelo": shapes GUIA, PAVIMENTO 1/2, BASE, SUBBASE, Ref_SubLeito, Basic; "Sarjeta" sem estilo (fica genérica).
- Quedas do accoreconsole (meus testes) abriam o relatório de erro da Autodesk na tela dele; run.ps1 agora fecha o cer_dialog do teste se o acad.exe dele segue vivo. A DLL completa não carrega no console (UI): testes pela avulsa.
- Teste: 2 corredores + 36 eixos, IfcKerb 119, IfcPavement 101, IfcCourse 134, genéricos 200 (só Sarjeta), 27 peças da lombofaixa com Pset.
- Pendente: estilo SARJETA no code set (frente do meio-fio); grelha dos cantos de união como chapa; grelha simplificada para IFC leve; listras/triângulo da imagem do BIMvision não conferidos.
- Entregue 2.118.0 / PassagemRampa 1.19.0 só com versão no nome (Civil aberto); hashes conferidos; planilha em G:\Meu Drive\Civil3D2026Plugin\ifc\.

## 2026-11-16 — nuvem + CAMELO (Remote Control), 2.117.1: painel C3DQTO, QTOTODOS, teste sem tela do QTO

- QTO 0.18/0.18.1: painel `C3DQTO` (`QtoPanel.cs`, manda `QTOESTUDO`/`QTOTODOS` via `QtoCommands.PedidoDoPainel`), opções em `QtoConfig.cs` (`%APPDATA%\Civil3D2026Plugin\qto.txt`, tolerância padrão 5%), `QTOTODOS` (um relatório DrawingExtent repartido por corredor pelo Handle, conferência contra o `estimatedQuantity` do Civil com folga de 0,005 por item), alerta de quantidade fora do eixo e de Pay Item em m³ sem fórmula, testes fora da Ribbon.
- Contexto antigo do QTO (handoff do Heyvid) guardado nos arquivos do projeto: `qto/CONTEXTO_QTO_PARA_CLAUDE.md`. Não regredir filtro por Handle nem reparo LT/RT; "OK <= 5%" é só consistência interna.
- **Teste sem tela do QTO** (funciona): a DLL principal derruba o accoreconsole (inicializa janelas), então montar uma DLL de teste só com os arquivos de `Modules/QTO` + `PluginLog` fora do repo, cópia do DWG em `C:\Temp\hydro-build\teste-qto`, `QTOTODOS` e `QTOESTUDO` por script. Saídas guardadas lá (`QTO_via__TODOS`, `QTO_via__MARGINAL DIREITA`, `reteste.txt`).
- Resultado na cópia de `C3D_PB_VIA_SS_GEO_V0 - Copia(1).dwg` (5 corredores): QTOTODOS 9 de 9 FECHA (349 itens, todos pelo Handle); totais por corredor iguais ao "Takeoff Desenho" do QTOESTUDO; planilhas abrem e recalculam sem reparo. No relatório do desenho inteiro `baselineName`/`side`/estacas vêm vazios (só o Handle identifica o corredor).
- Achados do desenho (não do plugin): 03.01.02 Reforço de subleito em m³ sem fórmula (sai a área, 5844,17); Limpeza do MARGINAL DIREITA diverge 16,4% entre soma por estaca (3595,89) e total (4300,19): link Datum LT offset 0 de 738 m² perto de 238 m, e trecho 280–300 zerado.
- Entrega: 2.117.0 em `atual` (Civil fechado); 2.117.1 só com número no nome (Civil aberto) em `atual`, `versoes\2.117.1`, `C:\Temp\hydro-build` e FDX.
- Pendências: teste do painel pelo Heyvid; ele ficou de mandar as memórias isoladas (`referencias_isoladas`) e dizer o DWG do Viaduto/Acessos e a espessura de Pave1/2/3; ideia de botão "Comparar com memória anterior"; tubos/blocos com Pay Item ficam para o futuro.

## 2026-11-16 — nuvem + CAMELO (Remote Control), 2.116.0: revisão do QTO (QTO 0.17)

- `Modules/QTO/QTOCommands.cs` (`QTOESTUDO`): eixo de referência vem das baselines do corredor (lista numerada se houver mais de um, não clica mais no Alignment); limites dos trechos em múltiplos do intervalo (estacas inteiras), por índice (`MontarLimitesIntervalos`); Esc cancela entre trechos sem gravar memória parcial; pergunta se abre a pasta no fim; aviso de desenho não salvo; erros e resumo no `PluginLog` (módulo "QTO"). Motor nativo e filtro por corredor iguais à 0.16. README ganhou a seção do QTO.
- Compilado na CAMELO (net8, sem avisos novos, ValidateProject OK), Civil fechado: entregue em `atual` (com e sem número), `versoes\2.116.0`, `C:\Temp\hydro-build` e pasta dll da FDX.
- Pendências: não testado no Civil (aguarda teste do Heyvid). Perguntas em aberto para ele: memória por eixo em corredor com vários eixos, vários corredores de uma vez com resumo único, incluir tubos/blocos com Pay Item, tolerância de 5% configurável, tirar `TESTEQTO`/`QTOGEOTESTE` da Ribbon, painel no lugar da linha de comando.

## 2026-11-13 — LAPTOP-11TNS6P8 (Remote Control), 2.115.0: etiquetas arrastáveis, selecionar no desenho, IFC 4.3

- `MFRebaixoPanel.Labels.cs`: etiquetas arrastáveis (posição em metros no dicionário do desenho C3D_MFREBAIXO_ETIQUETAS), posição padrão do lado da calçada, travessias reservam a área; etiquetas T01 das travessias (código também na lista). "Selecionar no desenho": painel guarda `MFRebaixoCommands.PendingSelection` e manda `MFREBAIXOSELECIONARPAINEL` (SetImpliedSelection dentro de comando; direto da janela + SetFocusToDwgView derrubou o accoreconsole). `MFTRAVESSIASELECIONAR` (Todas/Clicar + filtro).
- IFC 4.3: extensão instalada (`Civil3D_IFC-2026.bundle`: IFCInfraExport, IFCInfraExportSelected, mapeamento por layer em xlsx, pode ficar ao lado do DWG). Teste exportou 18 sólidos como IfcBuiltElement com Pset C3D_TRAVESSIA (só plato/grelhas/vigas; a sinalização 3D sai sem pset). Proposta de mapeamento por layer no CHANGELOG.
- Referência de altura normal pula seções dentro de outros rebaixos do mesmo lado (caso "rampa de saída 0,00" do R19).
- Entregue 2.115.0 / PassagemRampa 1.18.0 só com versão no nome; hashes conferidos.## 2026-11-13 — LAPTOP-11TNS6P8 (Remote Control), 2.114.1: hachura do pedaço na baseline vizinha

- `MFRebaixoHatch.DrawOtherBaselineParts`: sets `..._PARTE_..._BL` em qualquer corredor/baseline ganham hachura (Edges daquela baseline; Transition com valor igual nas pontas = trecho rebaixado, senão rampa). Hachura leva o nome do rebaixo, então Erase/Remover/MFREBAIXOAPAGAR/MFREBAIXOHACHURA já incluem.
- Teste (cópia): 358,079 → 4 hachuras (antes 3); trecho atravessando → 4 (antes 2); R01/R02 centralizados → 4 cada; MFREBAIXOHACHURA 8.
- Entregue 2.114.1 / PassagemRampa 1.17.1 só com versão no nome; hashes conferidos.
## 2026-11-13 — LAPTOP-11TNS6P8 (Remote Control), 2.114.0: cadeia de meio-fio, apagar clicando, Ctrl no monitor, lombofaixa oculta em planta

- `MFRebaixoChain.cs`: `ApplyRebaixoCore` reescrito sobre uma cadeia (Region do rebaixo + Regions coladas + baseline vizinha cujo meio-fio encosta na ponta ≤ 2 m e segue no mesmo sentido, |cos| ≥ 0,85). Rampas e trecho rebaixado atravessam; um set por pedaço (`_PARTE_ENTRADA/_SAIDA[_BL]`), set principal com token `{S=s0;s1;s2;s3;V=...}` no comentário (lido em `MFRebaixoData.Build`, mantido no Rename). Profundidade por pedaço a partir da altura normal dele. `Remove` tira partes em outras baselines e as seções nas pontas de todas as transitions.
- Achado: na cópia, a region "190 [Copy]" (assembly ST_LD_KASSEL) lado direito tem MF a 25 cm e não responde ao REB (target?); degrau lá é do corredor. As divisas 358,079 (→ SARJETA 15) e 49,106 (→ SARJETA 14) são baselines de sarjeta de esquina.
- R01-R02 com centralizar: R02 de 5,7–11,2 cm de degrau para rente; R01 até 1,7 cm.
- Novos: `MFREBAIXOAPAGAR` (clique na faixa/hachura; avisa travessias), `MFTRAVESSIAAPAGAR` (clique no platô/rampa em planta), `MFTRAVESSIAPLANTA` (Visible das hachuras com XData da travessia; `TravessiaPlantaOculta` na config; Draw/união respeitam). Ctrl/Shift + clique no monitor soma seleção; destaque amarelo com vários contornos.
- Teste: ZZTeste6.cs local (ZZT6CADEIA, ZZT6DIV, ZZT6CONF, ZZT6VIS). Config do Heyvid ficou com `TravessiaPlantaOculta=false`.
- Pendente: hachura do pedaço na outra baseline; pedaço que é o único set da baseline vizinha fica só desligado ao remover.
- Entregue 2.114.0 / PassagemRampa 1.17.0 só com versão no nome (Civil aberto); hashes conferidos.## 2026-11-13 — LAPTOP-11TNS6P8 (Remote Control), 2.113.0: monitor dos painéis, lista editável, declividade, rampa na region vizinha

- Faixa escura vazia entre a vista e a lista (Rebaixo, Hydro, Viário, Seção): o GridSplitter redimensionava a linha da barra das vistas (Auto) ou uma linha vazia de altura 0, não a vista. Vista + barra agora num DockPanel na mesma linha estrela. No 3D do rebaixo a ajuda fica numa linha própria (não cobre o cartão); cartão do 3D é TextBox só leitura (copiável); legenda de cores com fundo (`ColorLegend`).
- Propriedades sem estacas; valores em TextBox só leitura (`Prop`/`SelectableText`), botão Copiar tudo. Declividade das rampas editável (`slopeIn/slopeOut` em `ApplyRebaixoCore`/`ApplyFromPanel`; lida de volta das Transitions: `RebaixoInfo.EntrySlope/ExitSlope`); opção `Declividade` no MFREBAIXO (`UltimaDeclividade`). Lista editável: `MFRebaixoPanel.ListEdit.cs` (popup em cima da célula, lote com confirmação).
- Rampa que passa da ponta da region: set `_PARTE_ENTRADA/_PARTE_SAIDA` na region colada (`NeighborRegion`, folga 5 cm), altura de referência lida na vizinha (`TryReferenceHeightNearBoundary`); sem vizinha: rampa cortada na divisa com aviso. Hachura/faixa juntam seções de todas as regions (mesmo nome de peça).
- Teste (cópia `v4\travessia`, ZZTeste6.cs local): divisa 203 sem region colada antes (267 → 357,569): corta com aviso; divisa 190/190 [Copy]: entrada e saída continuam (REB 0,155 dos dois lados), 3 hachuras, Remover tira 3 sets; PNGs `z6-*.png`.
- Pendente: rampa para outra baseline (caso do 203 do Heyvid, se a esquina for de outra baseline) e trecho rebaixado atravessando a divisa (degrau do R01-R02 ao centralizar).
- Entregue 2.113.0 / PassagemRampa 1.16.0 só com versão no nome (Civil aberto); hashes conferidos (Drive, versões, FDX, hydro-build).## 2026-11-12 — LAPTOP-11TNS6P8 (Remote Control), 2.112.0: esconsa com rampas paralelas ou perpendiculares

- Opção "Rampas da esconsa" [Paralelas/Perpendiculares] (escolha do Heyvid: as duas). Perpendiculares: linhas do platô transversais à pista, plataforma + desalinhamento, faixa no eixo inclinado (`FaixaAxis`), grelhas e conferência centradas em cada rebaixo (`CenterA/B`).
- Achado no teste: prompts com explicação dentro dos colchetes travavam ("Invalid option keyword" em laço) — o da posição da viga estava assim desde a 2.108.1. Corrigido nos três.
- Teste (cópia, rebaixos desalinhados 2 m): paralelas 6,58 m³; perpendiculares 8,22 m³; planta `planta-perp-*.png`; Refazer igual.
- Entregue 2.112.0 / PassagemRampa 1.15.0 só com versão no nome (Civil aberto); hashes conferidos.
## 2026-11-12 — LAPTOP-11TNS6P8 (Remote Control), 2.111.0: esconsa, grelha em X, duplo clique na roda

- Pedidos do Heyvid de 12/11 15h09. Lombofaixa esconsa (eixo de um rebaixo ao outro, linhas transversais paralelas ao eixo, coordenadas oblíquas `MFTravessia.Oblique`; pontos de cada lado guardados no XData para Refazer/união); padrão quando o desalinhamento passa de 0,30 m, opção `esConsa`. Grelha em X (chapa − losangos numa subtração só, ~3 s por grelha). Grelha +1 cm além do pé do MF. Duplo clique na roda = enquadrar (o esquerdo não mexe mais na vista). Trecho rebaixado = plataforma + 20 cm.
- Teste (cópia, `v4\travessia`): rebaixos de teste desalinhados 2 m (est. 100/102): esconsa ok em planta (`planta-esc-*.png`), platô 6,58 m³, Refazer igual; grelha em X 185 barras / 0,91 m² livres.
- Entregue 2.111.0 / PassagemRampa 1.14.0 só com versão no nome (Civil aberto); hashes conferidos.
## 2026-11-12 — LAPTOP-11TNS6P8 (Remote Control), 2.110.0: encontro com o meio-fio, cunha na esquina, clique no 3D

- Teste do Heyvid da 2.109.0 no DWG real (travessias R02-R01, R06-R05, R06-R08). Log dele: as alturas finais estranhas (R05/R06/R08 1–2 cm) vieram da 2.108.1 (correção que subia a altura) + corredor com MFSARJETA v1.24 (não sobe acima do normal) + altura normal ~0 lida nas pontas; os códigos R0x mudam de dono quando entram rebaixos novos.
- Corrigido: altura do platô linha a linha (topo do MF = fundo da sarjeta + altura livre em cada ponto; antes uma só por lado descolava até 14 cm); trecho rebaixado ≥ plataforma ao centralizar (com volta ao comprimento original se não couber na region); conferência MF x lombofaixa (comando e botão no painel); cunha na esquina (para a curva em ~50° e limita a 1 m do alinhamento); grelha +0,50 m em cada ponta; clique no 3D seleciona a travessia e mostra a ficha (peça clicada) nas duas categorias.
- Teste (cópia, `v4\travessia`): R01-R02 5 + 2×1,5 m: dentro da plataforma o MF fica rente (R01 −2,5 a +1,6 cm; R02 até 11,3 cm só onde o rebaixo não pôde crescer por causa da region); planta sem cunha; clique 3D na grelha mostrou a ficha (121 barras, 1,68 m² livres).
- Entregue 2.110.0 / PassagemRampa 1.13.0 só com versão no nome (Civil aberto); hashes conferidos.
- Pendência: o Heyvid importar o MFSARJETA v1.25 no desenho dele (sem isso o meio-fio não sobe acima do normal).
## 2026-11-12 — LAPTOP-11TNS6P8 (Remote Control), 2.109.0: lombofaixa até o topo do meio-fio, grelha vazada, regions, tempo

- Pedidos do Heyvid de 12/11 14h02. Compilado junto com o 4f23ef4 da outra frente (2.108.2, pontos do MFREBAIXO em qualquer ordem, feito na nuvem): compilou de primeira; completei a troca no núcleo (painel/reposicionar) e testei (150,5 → 148,0 gravou 148,00–150,50; mesma estaca recusada).
- Semi-elevada: valor = altura livre final do meio-fio (fundo da sarjeta → topo); a lombofaixa chega no topo do meio-fio (sem a correção de altura). R01-R02: topo do MF x platô −0,1/−0,6 cm; platô sobre a pista 19,7 cm (R01) e 5,2 cm (R02).
- Grelha vazada (quadro + barras 2 cm, vãos 3 cm, um sólido por grelha): 100 barras, 0,034 m³ de aço, área livre 1,39 m² (5 m de plataforma).
- Regions: meio-fio da mesma peça em regions vizinhas juntado (antes ficava só uma). Teste com rebaixos de teste na est. ~205 e a travessia passando da divisa 208,396: sólido 4,29 m³, topo do MF +0,3/+0,1 cm.
- Tempo (log `tempo:`): 49 s → 36 s com rebaixos reaplicados (30 s são Rebuild do corredor); ~4 s quando os rebaixos já estão certos. Desenho 5 s com as grelhas vazadas.
- Entregue 2.109.0 / PassagemRampa 1.12.0 só com versão no nome (Civil aberto); hashes conferidos.
- Pendências: teste do Heyvid; um Rebuild só ao reaplicar os dois rebaixos (exige mexer no MFREBAIXO: a hachura é desenhada depois de cada Rebuild).
## 2026-11-12 — LAPTOP-11TNS6P8 (Remote Control), 2.108.1: viga baldrame no começo da plataforma

- Escolha do Heyvid (12/11): viga baldrame por padrão no encontro rampa/plataforma (`VigaRecuo = -1`, acompanha a rampa); comando com posição [Plataforma/Pe/Medida], painel com caixa + recuo. Travessias já desenhadas não mudam sozinhas.
- Teste (cópia do DWG, `v4\travessia`): R01-R02 5 + 2×1,5 m, vigas 10,10 / 9,57 m, 15 × 27 cm (15 enterrados + 12 dentro da lombofaixa), ~0,41 m³ cada; editar a rampa para 1,0 m moveu as vigas e manteve os handles.
- Entregue 2.108.1 / PassagemRampa 1.11.1 só com versão no nome (Civil aberto); hashes conferidos.
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), 2.108.0: grelha metálica, vigas baldrame, editar sem recriar

- Pedidos do Heyvid depois do teste da 2.106.0 (trava da altura final do rebaixo ficou com a outra frente, 2.107.0 / MFSARJETA v1.25).
- Grelha metálica na sarjeta (padrão, 3 cm, layer `MF-TRAVESSIA-GRELHA`); vigas baldrame 15 x 30 cm nas pontas (15 cm enterrados, parte de cima até o topo da lombofaixa ponto a ponto, recuo editável); editar/redesenhar mantém os handles (`Reuse` + `SwapIdWith`, como no C3DSOLIDLIGAR); MFTRAVESSIA não recusa medidas (avisos); painel com quantidades (grelhas, vigas com seção real, total de concreto) e campos novos.
- Teste (cópia do DWG, `v4\travessia`, `ZZTeste5*.cs` não commitados): R01-R02 5 + 2×1,5 m: platô 7,73 m³, grelhas 4,0 × 0,5 m (3,5 cm livres no R01), vigas 10,24 / 9,56 m com só 0,5–1,6 cm dentro da lombofaixa no pé da rampa; editar para 4 + 2×1,0 m e recuo 0,30 manteve os 52 handles (vigas com 3,8–5,5 cm dentro). Platô de 0,25 m: rebaixo reaplicado acima da altura normal sem erro (o meio-fio só sobe com MFSARJETA v1.25 no corredor; a cópia tem a v1.24).
- Entregue 2.108.0 / PassagemRampa 1.11.0 só com versão no nome (Civil aberto): Drive `atual` e `versoes`, `C:\Temp\hydro-build`, FDX; hashes conferidos.
- Pendências: Heyvid decidir se a viga fica no pé da rampa (quase toda enterrada) ou mais para dentro (recuo); teste dele na tela.
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), 2.107.0: meio-fio com qualquer altura (compilado e testado)

- O commit 038e1b9 (feito na nuvem sem compilar) compilou sem erro nem aviso novo; `ValidateProject` ok.
- Teste sem tela numa cópia nova do DWG da Waldir Soeiro (`C:\Temp\hydro-build\teste-rebaixo\v5-altura\w.dwg`, versão de 11/11 15:14), accoreconsole + `C3DPassagemRampa.dll` com `ZZTeste6.cs` (só na pasta v5-altura, não commitado). Original não aberto; `MFRebaixo\config.json` restaurado.
- O DWG usa o MFSARJETA v1.24 lido de `G:\...\7 - 2026\12 OFICINA BH\MFSARJETA_v1.24.pkt` (`UseEmbeddedProject = False`). Dá para trocar o pkt sem tela: `Subassembly.GeometryGenerator.ProjectOrAssemblyName` + gravar o gerador de volta na peça + Rebuild.
- **Peça antiga (v1.24)**, R01 (normal 13,5 cm) com final 0,18: sem erro, REB −0,045/−0,039 gravado, R01 continua na lista (não vira "removido"), meio-fio fica em 13,5 (peça ignora REB negativo), aviso no log pedindo a v1.25. Rebaixar normal (R03 com 0,02): EXPOSTO 0,020, igual a antes.
- **Peça v1.25** (pkt trocado na cópia): sem mexer em nada, valores iguais à v1.24. R01 com 0,18: EXPOSTO 0,175–0,180 no trecho; com a calçada ligada (na cópia CALCADA estava "Não") a rampa desce 3,4 cm em 0,41 m (8,3%) até a calçada normal, RAMPA_OK 1, FAIXA_LIVRE 1,09. R03 (T30) com 0,35: EXPOSTO 0,350, calçada não cabe a rampa (RAMPA_OK 0, desce reta).
- **Defeito achado e corrigido no gerador**: o HR só esticava a peça quando o exposto passava de H; nas rampas de transição sobravam 9 mm enterrados e o enterrado saltava para EMB no trecho. Agora estica quando o enterrado ficaria menor que EMB e mantém o enterrado da seção normal se ele já era menor (o fundo não sobe). Novo teste R03 0,35: enterrado constante 0,112, H_REAL 0,300 → 0,368 → 0,403 → 0,462 sem salto. pkt gerado de novo (`py gen_mfsarjeta.py`, não há `python` no PATH desta máquina).
- O 0,02 no R01 e o 0,35 no R01 dão "rampa ultrapassa o início da Region" (R01 fica perto do começo da Region): limite que já existia; no painel o rebaixo antigo volta sozinho.
- Entrega com o Civil aberto: só `Civil3D2026Plugin-2.107.0.dll` e `C3DPassagemRampa-1.10.0.dll` (Drive `atual`, `versoes\2.107.0`, `C:\Temp\hydro-build`, FDX `dll`). `MFSARJETA_v1.25.pkt` em `G:\Meu Drive\Civil3D2026Plugin\atual\` e ao lado do v1.24 em `G:\...\7 - 2026\12 OFICINA BH\`.
- Pendências: com o Civil fechado, rodar a entrega de novo (DLL sem número e limpar versionadas antigas); no DWG real, trocar a peça para a v1.25 (o pkt fica ao lado do v1.24) e testar na tela.

## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), 2.106.0: menu de travessias no painel e travessias no 3D

- Categoria **Travessias** no painel de rebaixos (`MFRebaixoPanel.Travessias.cs`) e leitura das travessias do desenho para o painel (`MFTravessiaView.cs`: hachuras de planta e sólidos em triângulos via Brep).
- O que tem: lista; Propriedades com edição e **Aplicar e redesenhar**; Redesenhar selecionada/todas, Unir, Separar a união, Apagar (confirmação), Zoom; travessias na planta geral, na planta do rebaixo e no 3D. O painel se atualiza depois dos comandos MFTRAVESSIA*.
- Testado fora da tela (accoreconsole + `ZZTeste5P.cs`, só em `v4\travessia`): R01-R02 com 5 + 2×1,5 m lida com 50 objetos, 2540 triângulos, 7,73 m³; editar para 4 + 2×1,0 redesenhou (5,91 m³); apagar tirou tudo. PNGs em `v4\travessia\painel-trav-*.png`.
- Entregue 2.106.0 / PassagemRampa 1.9.0 completa (o Civil estava fechado): Drive `atual` e `versoes`, `C:\Temp\hydro-build`, FDX; hashes conferidos (74965C180536…, B12B9565B9CC…).
- Pendências: teste do Heyvid na tela (botões, edição, 3D); decidir a tampa onde a sarjeta sobe para o meio-fio (sem espaço para a água).
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), 2.105.3: causa da "lombofaixa que não aparece" + rampa na curva da esquina

- O Heyvid testou às 15:05 (sessão PID 9152, plugin 2.105.1) e a lombofaixa não saiu. Log: `InvalidProgramException` em `MFTravessia.Draw`, 10 s depois de eu sobrescrever `atual\Civil3D2026Plugin.dll` no Drive com a 2.105.2 (15:06:08). No G: o Windows não trava a DLL carregada. Reproduzido o contrário: a mesma 2.105.1 desenha normalmente no `acad.exe` aberto do zero (minimizado, cópia do DWG, com e sem o painel). Os rebaixos dele já tinham sido reaplicados antes do erro.
- Correção na entrega: `tools/CivilAberto.targets` (importado nos dois csproj) e `Copy-DllFdx.ps1`: com `acad.exe` aberto, não troca a DLL sem número nem apaga versionadas antigas. CLAUDE.md atualizado. A 2.105.3 foi entregue assim (só versionadas; a sem número continua a 2.105.2 até a próxima entrega com o Civil fechado).
- MFTRAVESSIA: diz o que ficou gravado (objetos por layer, layer desligada/congelada, caixa do platô) e avisa quando o desenho falha depois de reaplicar os rebaixos.
- Rampa acompanha a curva da esquina (escolha do Heyvid): R01-R02 com 5 + 2×1,5 m agora cabe (7,73 m³, topo no centro 949,851); R01 segue a SARJETA 14, R02 emenda na SARJETA 08.
- Entregue 2.105.3 / PassagemRampa 1.8.3 só com versão no nome (Drive `atual` e `versoes`, `C:\Temp\hydro-build`, FDX), hashes conferidos (634625734025…, BF483AB83062…).
- Próximo: menu próprio de travessias no painel e travessias na vista 3D/planta do painel (pedido do Heyvid).
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), 2.105.2: travessia emenda o meio-fio da baseline vizinha

- O Heyvid avisou que o corredor perto do R01/R02 não acaba, só troca de baseline. Agora a leitura do meio-fio da travessia emenda a outra baseline quando o trecho lido não cobre a travessia (`MFTravessia.ExtendAcrossBaselines`, usa `CurbLines`). Só emenda linha a menos de 1,5 m, no mesmo sentido, e só a parte além da ponta; retorno de esquina fica de fora.
- No DWG (cópia, `v4\travessia`, `ZZT5NEAR` lista o que há perto da ponta): do lado do R02 a SARJETA 08 se sobrepõe 0,40 m à Waldir e foi emendada (1,3 cm de diferença de elevação, sem degrau). Do lado do R01, a ponta (est. 49,106) é o começo da SARJETA 14, que vira para a rua transversal (retorno da esquina). Por isso 5 + 2×1,5 m continua sem caber ali; a mensagem agora explica. Com a emenda, R01-R02 aceita 4 + 2×0,6 m: Solid3d 5,42 m³, topo do MF no eixo +0,9 / −0,5 cm do platô, Refazer igual.
- Entregue 2.105.2 / PassagemRampa 1.8.2 (Drive `atual` e `versoes`, `C:\Temp\hydro-build`, pasta dll da FDX; hashes conferidos: 3D863875FC50…, DF006903BF93…).
- Pendência: decidir com o Heyvid se a travessia R01-R02 deve avançar sobre o retorno da esquina (hoje recusa) ou se ali vale unir as travessias do cruzamento.
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), build e teste da travessia (2.104.0 → 2.105.0 → entregue 2.105.1)

- Compilado o master até 97f9fca (2.105.0, escrito na nuvem): só 1 erro, `Color` ambíguo em `MFTravessia.cs`. 15 avisos antigos, nenhum novo; `ValidateProject.ps1` OK.
- Teste sem o Heyvid numa cópia do DWG da Waldir Soeiro (`teste-rebaixo\v4\w.dwg`, versão de 11/11 13:47), accoreconsole + `C3DPassagemRampa.dll` com `ZZTeste5.cs`/`ZZTeste5P.cs` (só em `v4\travessia`, não commitados). Os comandos reais (`MFTRAVESSIA`, `MFTRAVESSIAREFAZER`, `MFTRAVESSIAUNIR`) rodaram por script, com os cliques passados como coordenadas. O original não foi salvo; `MFRebaixo\config.json` restaurado.
- **Achados e correções (2.105.1 / MFREBAIXO 1.15.1 / PassagemRampa 1.8.1, d50cff9):**
  - o topo do meio-fio não era lido (o MFSARJETA usa GUIA/MF_T30, sem "Curb"), então a elevada não funcionava;
  - no Refazer e na união, os dois lados (ESQ/DIR estão na mesma baseline) pegavam o mesmo rebaixo (aviso falso e altura do lado errado na elevada);
  - o REB é um só no trecho e o MF muda de altura: no R01 o topo ficava 2,3 cm abaixo do platô. Agora o comando confere no eixo e reaplica uma vez compensando (R01 +0,9 cm, R02 −0,5 cm);
  - mensagem com as estacas quando a travessia passa do começo do corredor; Property Set nas tampas dos cantos da união.
- **R01/R02 com 5 + 2×1,5 m não cabe**: o corredor (region TRECHO - ST - 190) começa na est. 49,106 (esquina) e a travessia centrada em 52,05 precisaria de 48,05. O erro é correto. Testado com 4 + 2×0,5: Solid3d de 5,32 m³, largura 9,79 m, topo no centro 949,851, base pela superfície TOPO-WALDYR_SOEIRO_KM_01 (209 pontos), 11 listras + 10 triângulos em Solid3d.
- Pares criados só no teste (R03/R04 na est. ~100, R05/R06 na ~116), semi 5 + 2×1,5 com 0,12: Solid3d 6,37 m³ (8,14 m × 6,5 m × 0,12 ≈ 6,35), elevação ~951,7; tampas 0,25 m³; hachuras plato 40,7 m², rampas 12,4/12,0 m², tampas 2,5 m²; 9 listras + 8 triângulos em Solid3d, apoiados no topo (TopAt = nós da grade, diferença 0,0000). Elevada 5 + 2×1,5 em R05/R06: 5,93 m³. Refazer: nada muda, sem aviso.
- **União** (não há cruzamento utilizável no DWG: perto da est. 49 só a Waldir tem rebaixos; os outros ramos são baselines SARJETA sem rebaixo): testada com 2 travessias vizinhas na mesma rua (est. 100 e 116). Contorno fechado (321 raios), platô Solid3d 15,3 m³, 160,7 m² em planta, 2 tampas nos cantos, cada travessia ficou só com a rampa de fora. O Refazer refaz a união igual e o Separar devolve as 84 peças originais.
- **Painel (4151a9e)**: o link "elevação do topo" aparece nas 5 seções de R01 e R02; clicar no topo mostra "Topo do meio-fio: elevacao 949.602" com ponto e linha, e o segundo clique tira. O texto fica um pouco por cima da cota "topo" (dá para arrastar).
- **Atenção (decisão do Heyvid):** onde a sarjeta sobe para o meio-fio (R01, R04, R06), a tampa de 10 cm com o platô de 12 cm fica **sem espaço para a água** (−3,5 a −6,4 cm). O comando avisa na confirmação. Precisa decidir: tampa mais fina, platô mais alto ou outro detalhe.
- Saídas: `C:\Temp\hydro-build\teste-rebaixo\v4\travessia\` (`saida-*.txt`, `planta-*.png`, `secao-eixo-*.png`, `painel-*.png`, `travessia-*.dxf`).
- Entregue: 2.105.1 e PassagemRampa 1.8.1 no Drive (`atual`, `versoes`), `C:\Temp\hydro-build` e pasta dll da FDX (hashes conferidos: plugin 4ED077F96791…, avulsa 84266B966211…).
- Pendência: teste do Heyvid na tela (cliques reais, união num cruzamento de verdade, tampa x água).
## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), build e teste do 2.103.1, elevação corrigida no 2.103.2

- O 694ed31 (2.103.1, nuvem) compilou de primeira (net8, `-p:AcadDir=...\DeviceModeler\refs\acad2026`), sem avisos novos.
- Teste numa cópia nova do DWG da Waldir Soeiro (versão de 11/11 13:47) em `C:\Temp\hydro-build\teste-rebaixo\v4`, accoreconsole + `C3DPassagemRampa.dll` com `ZZTeste4.cs` (só na pasta v4, não commitado). Original não tocado; preferências restauradas.
- **Elevação errada no painel: confirmada.** `CalculatedPoint.StationOffsetElevationToBaseline.Z` é **relativo ao perfil da baseline** (perfil "Grid from DEM ... (66)" da AV. WALDYR SOEIRO LD, ~949,7). Ex. R01 est. 51,233: SOE.Z −0,180 + perfil 949,691 = 949,512 = `cp.XYZ.Z`. `MFRebaixoData.Xyz` jogava fora o Z de `StationOffsetElevationToXYZ`. Corrigido na raiz (2.103.2): Soe/Origins/Points do modelo com elevação absoluta. Centro R01 −0,094 → **949,605** (feature line TOPO_GUIA 949,602, superfície TOPO 949,604); R02 0,220 → **949,962** (TOPO_GUIA 949,947 no meio).
- Seção (cotas): altura/peça/topo/sarjeta nos lugares certos nos dois lados; a cota da sarjeta cortava a base na rampa (R01) e no rebaixado (R02): agora passa abaixo do ponto mais baixo. Grade não encosta mais no cabeçalho. Teste automático: 0 sobreposições, 0 cotas sobre a peça nas 6 seções.
- 3D: ficha sem S0..S3, com "Centro do rebaixo"; ocupa ~25% da largura no canto direito.
- PNGs: `v4\*.png` (depois da correção) e `v4\antes\*.png`; saída `v4\saida.txt`.
- Entregue: 2.103.2 e PassagemRampa 1.6.2 no Drive (`atual`, `versoes\2.103.2`), `C:\Temp\hydro-build` e pasta dll da FDX (hashes conferidos).
- Pendência: teste do Heyvid na tela.

## 2026-11-11 — LAPTOP-11TNS6P8 (Remote Control), build e teste do 2.103.0 / MFREBAIXO 1.13.0

- O f8987e5 (nuvem, sem compilar) **não compilava**: `SelectRebaixo` duplicado (CS0111). Ficou um só (volta para a categoria Rebaixos se preciso e marca na lista). `CalculatedShape.CalculatedLinks` existe e funciona; o resto compilou sem avisos novos (net8, `-p:AcadDir=...\DeviceModeler\refs\acad2026`); `ValidateProject.ps1` OK.
- Teste sozinho numa cópia do DWG da Waldir Soeiro (versão de 10/11 16:55, R01 ESQ e R02 DIR) em `C:\Temp\hydro-build\teste-rebaixo\v3`, accoreconsole + `C3DPassagemRampa.dll` com `ZZTeste3.cs` (só na pasta v3, não commitado). Original não tocado; preferências (`viario_painel.txt`, `MFRebaixo\config.json`) restauradas depois.
- Shapes: 16 por seção em todas as seções (18 no R01, 20 no R02); MF = GUIA/MF_T30 (9 pontos), sarjeta, base, camadas do pavimento. A BASE do MF muda de 4 para 6 pontos em 3 seções (ali vira face, não prisma).
- Corrigido (commit 051a468): **centro do rebaixo ~1 km fora** (centroide com coordenadas UTM perdia precisão); **meio-fio cinza** no 3D/seção (codes da shape são GUIA/MF_T30, sem "Curb"); **perfil sem a parte enterrada** (base só por link "Curb"; agora pelo fundo da shape GUIA); selecionado no 3D acendia em amarelo (vermelho parecia laranja); dicas do 3D sem fundo; chamada da linha d'água sobre a sarjeta; "-0.0" na grade.
- Conferido: tema escuro/claro 4 trocas sem exceção, 3D não duplica, 79 textos e nenhum com contraste < 3; clique no outro rebaixo seleciona na lista sem mexer a câmera; pan/zoom/duplo clique pela mesma conta dos eventos (o mouse em si não dá para simular no console). PNGs em `v3\*.png` (rodadas antigas em `v3\rodada1`, `rodada2`), saída em `v3\saida.txt`.
- Entregue: 2.103.0 e PassagemRampa 1.6.0 no Drive (`atual`, `versoes`), `C:\Temp\hydro-build` e pasta dll da FDX (hashes conferidos).
- Pendência: teste do Heyvid na tela (arrastar de verdade com o mouse, sensação do pan/zoom).

## 2026-11-10 — LAPTOP-11TNS6P8 (Remote Control), build e teste do 2.102.0 / MFREBAIXO 1.12.0

- O 206cd8c (escrito na nuvem sem compilar) compilou de primeira (net8, `-p:AcadDir=...\DeviceModeler\refs\acad2026`), 15 avisos antigos, nenhum novo; `ValidateProject.ps1` OK.
- Teste numa cópia do DWG que o Heyvid salvou às 16:55 no Drive (`...\1 WALDIR SOEIRO\PB_OFICINA_WALDYR_SOEIRO_KM_01_R00_V01.dwg`, com R01 ESQ 50,147–52,613 e R02 DIR 51,878–53,905), em `C:\Temp\hydro-build\teste-rebaixo\v2`, accoreconsole + `C3DPassagemRampa.dll` com comando de teste local (`ZZTeste.cs`, guardado só em `v2\`, não commitado). Original não foi tocado.
- OK: `ShapeCodes` vêm preenchidos (MF_T30 nas duas peças) e a ficha mostra "SUDECAP 30 (MF_T30)"; inclinações 8,33%/9,08% e 8,33%/8,38%; alturas 13,5→11,5 e 23,4→18 cm; coordenadas S0..S3 coerentes com as seções. 3D do trecho colore R01 e R02; clique num rebaixo dá a ficha, fora dá as medidas da face. `GoToSection` troca a seção e marca o Perfil. Corredor com mais de 4000 seções: o "tudo" mostra só o entorno dos rebaixos.
- Corrigido (commit 0bd87a3, ainda 2.102.0): altura final acima das **duas** pontas (o 0,18 que o Heyvid tentou no R01 de 13,5 cm) gravava REB 0 e o rebaixo sumia do painel como "removido" — agora erro claro e o antigo volta; entre as pontas, aviso e cria. Rótulos da Seção para os lados; 3D tudo/enquadrar pela altura da vista; alturas do Perfil ao lado das linhas S0/S3.
- Detalhe visto: o Reaplicar que falha e volta o antigo regrava com a altura medida (0,116 → 0,113), as rampas andam ~3 cm.
- PNGs: `C:\Temp\hydro-build\teste-rebaixo\v2\*.png`; saída em `saida-vistas.txt` e `saida-reap.txt`.
- Entregue: 2.102.0 e PassagemRampa 1.5.0 no Drive (`atual`, `versoes`), `C:\Temp\hydro-build` e pasta dll da FDX (hashes conferidos).

## 2026-11-10 — LAPTOP-11TNS6P8 (Remote Control), build e teste do 2.101.0 / MFREBAIXO 1.11.0 (vistas)

- Compilou de primeira (net8, `-p:AcadDir=...\DeviceModeler\refs\acad2026`), sem avisos novos; C3DPassagemRampa 1.4.0 também; `ValidateProject.ps1` OK.
- Teste numa cópia nova do DWG da Waldir Soeiro (sem salvar; cópia apagada depois), rebaixo criado por `ApplyFromPanel` (128,751–131,751, baseline `1_WALDIR_SOEIRO-Left`, MFSARJETA_DIR), comando de teste local não commitado. `Model(db, r, 6)`: 20 seções, `Soe` do mesmo tamanho de `Points` em todos os 1520 links, `Origins` em todas, `Names` com MFSARJETA_DIR.
- Achado: a "linha d'água" de `CurbOf` pegava o ponto mais baixo dos links Top incluindo a sarjeta, que é a borda da pista (altura 13,3 cm no rebaixado). Corrigido para o pé da face do meio-fio (FLUXO_SARJETA): agora 11,5 cm, igual ao `FinalHeight` (11,48). O 3D abria atrás do meio-fio: câmera passou a vir do lado da pista. Rótulos S2/S3 colados no perfil se sobrepunham: agora descem uma linha.
- Vistas renderizadas fora da tela (janela do painel em -20000, `RenderTargetBitmap`): PNGs em `C:\Temp\hydro-build\teste-rebaixo\vista-*.png`.
- Entregue: 2.101.0 e PassagemRampa 1.4.0 no Drive (`atual`, `versoes\2.101.0`), `C:\Temp\hydro-build` e pasta dll da FDX (hash da Civil3D2026Plugin.dll da FDX = da 2.101.0).

## 2026-11-10 — LAPTOP-11TNS6P8 (Remote Control), build e teste do 2.100.0 / MFREBAIXO 1.10.0

- Compilou de primeira (net8 com `-p:AcadDir=...\DeviceModeler\refs\acad2026`), sem avisos novos; `ValidateProject.ps1` OK.
- O DWG da Waldir Soeiro (versão salva às 12:07) **não tem mais nenhum Transition Set**. Teste numa cópia (`C:\Temp\hydro-build\teste-rebaixo\base.dwg`, sem salvar) com rebaixos criados por `ApplyFromPanel` na region `TRECHO - ST - 190` (baseline `1_WALDIR_SOEIRO-Right`, MFSARJETA_DIR), comandos de teste locais não commitados.
- Resultados: `MFREBAIXOHACHURA` 2x com a layer trancada = "3 apagada(s), 3 desenhada(s)" por rebaixo, sem erro, layer termina trancada, áreas iguais. Remover com outro rebaixo na baseline apaga os 2 sets (4 -> 2); sendo o único da baseline, fica desligado (REMOVIDO). `MFREBAIXOLIMPAR`: com removido + ativo apaga o removido (4 -> 2); só removidos mantém 1 set. `FinalHeight == ExposedAtMiddle` em todos. `MFRebaixoHighlight.ShowLine/Clear` sem exceção no console.
- Entregue: 2.100.0 e PassagemRampa 1.3.0 no Drive (`atual`, `versoes`), `C:\Temp\hydro-build` e pasta dll da FDX.

## 2026-11-10 — nuvem (Claude), rebaixo de meio-fio; build por Remote Control no LAPTOP-11TNS6P8

- Heyvid achou o painel de rebaixos ruim (representação por baseline não ajuda: o meio-fio muitas vezes não está em cima de uma baseline) e mostrou sólidos do corredor com buracos nas transições altura normal -> rebaixada.
- **2.99.0 / MFREBAIXO 1.9.0 / PassagemRampa 1.2.0**: painel refeito em cima do meio-fio real (`MFRebaixoData.Curbs`, faixa borda da pista -> fundo do MF), rampas laranja e trecho rebaixado vermelho; destaque amarelo transiente no desenho ao selecionar (`MFRebaixoHighlight`); campos início/comprimento/fim e rebaixo/altura livre ligados; "Reposicionar no desenho" (`MFRebaixoCommands.TryStationAt`); hachura padrão vermelha sólida 20% só em sarjeta + MF (`HachuraVersao` migra config antigo uma vez); botão que liga/desliga a layer `MF-REBAIXO`. Rebaixos antigos: usar "Redesenhar hachuras".
- **MFSARJETA v1.24**: códigos de shape (S1, S2, S3, S31) deixaram de mudar ao longo da rampa (`Dst` e `MFStatusCode` saíram dos shapes; `MFStatusCode` continua no ponto P7). Hipótese para os buracos: o Civil só liga sólidos entre seções com o mesmo código de shape. **Não confirmado no Civil**: depende de ele reimportar o pkt e reextrair os sólidos.
- **2.99.1 / MFREBAIXO 1.9.1 / PassagemRampa 1.2.1**: no teste dele a hachura não saía, não havia destaque e o rebaixo ficava na baseline. Log (`%LOCALAPPDATA%\Civil3D2026Plugin\logs`): "so 0 secao(oes) com os codes Flange/Back_Curb". A leitura da faixa (`Edges`) usava id da subassembly + codes dos pontos e não achava nada. Refeita em `EdgesBySubassembly`: subassembly pelo nome, bordas pelos codes dos links (`Curb`/`Sarjeta`), interna = origem da subassembly. Planta geral passou a desenhar os corredores inteiros (`PlanStrips`, mesmas faixas da planta do rebaixo). Comando novo `MFREBAIXOHACHURA`. **Lição: ler geometria do corredor pelo caminho que já funciona (links + nome), e conferir no log antes de entregar.**
- **2.99.2**: hachuras saíam em triângulo nas rampas: laço da hachura aberto (o AutoCAD nem calculava a área). Agora fecha o laço (primeiro ponto repetido, `External | Polyline`), manda para a frente e confere área da hachura x polígono no log. Lista sem a coluna de estacas; "Nome no Corridor Transition" nas propriedades.
- **2.99.3**: ícone do rebaixo como rampa de calçada. **Remover** não funcionava nos rebaixos antigos: os Transition Sets (AMF_LIVRE) apontam para `MF_DIR`/`MF_ESQ`, que não existem mais nas assemblies (hoje `MFSARJETA_DIR/ESQ`), e o Civil recusava recriar o set zerado ("Subassembly is failed to find by name"). `MFRebaixoData.Remove` agora apaga de vez o set órfão (o Civil aceita `SetTransitions` sem ele, desde que a lista não fique vazia). Esses 12 rebaixos antigos da Waldir Soeiro não fazem mais efeito no corredor.
- **Teste sem o Heyvid** (funciona): copiar o DWG para `C:\Temp\hydro-build\teste-rebaixo`, `accoreconsole /product C3D`, NETLOAD da `C3DPassagemRampa.dll`, `MFREBAIXOHACHURA`, ler o log. Painel (janela) não abre no console.
- Pendência: teste único do Heyvid (painel, hachura, reposicionar, sólidos com v1.24, Kassel com sarjeta).

## 2026-11-10 — nuvem (Claude) + build no CAMELO (Remote Control)

- **Bug da "troca de viewports" entre pranchas (Layouts)**: era a malha. Copiar um layout leva junto a referência ao mesmo bloco `C3D_MALHA_<handle>` e os itens marcados com a viewport de origem; inserir de novo na origem redefinia o bloco e a cópia passava a mostrar as coordenadas da outra prancha. **2.92.1** (`LayoutConjunto.cs`): bloco só é redefinido se nenhuma outra referência viva o usa (senão `_2`, `_3`...); inserir/remover apaga os itens herdados da cópia (handle de viewport que não está no layout, dono pela posição); aviso no fim listando pranchas que ainda têm itens copiados.
- **2.93.0**: norte e escala entram antes da malha e os textos E=/N= desviam deles; os três ficam num grupo `C3D_MNE_<handle>` (opção "Agrupar", padrão ligado); malha vai para trás (DrawOrderTable.MoveToBottom).
- **2.94.0**: `C3DORDEMDESENHO` pergunta a origem `[Arquivo/Model/Layout]`; painel Geral ganhou "Ordem de desenho do Model ou de outro layout" para os layouts marcados (`DrawOrderCommands.CopiarDoDesenho`).
- **2.94.1**: Renomear em lote com Base vazia + numerar = só prefixo+número+sufixo (antes repetia o nome antigo); título/prévia da aba acompanham a marcação.
- Build no CAMELO: 0 erros, 15 avisos antigos; DLL 2.94.1 no Drive (`atual`, `versoes`), `C:\Temp\hydro-build` e pasta dll da FDX. Pendência: no CAMELO a permissão não deixa apagar as DLLs antigas numeradas (sobrou também uma 2.92.2 de uma compilação paralela descartada); apagar à mão.
- **2.94.2**: folga dos textos da malha ao norte/escala passou para 10 mm (pedido dele).
- **2.95.0**: mapa-chave com `preVia` (caixa em qualquer lugar do layout atual, marcada no XData, fora da atualização normal), lista de pranchas na config (`KeyMapConfig.Layouts`, code 3 no Xrecord; vazia = todas), `DefinirLayouts`/`RemoverDe`/`RemoverPrevias`, menu do botão direito na viewport e botões na aba Mapa-chave. `Gerar` refatorado em `Preparar`/`Desenhar`/`Encaixe`.
- **2.95.1**: caixa própria por prancha (`KeyMapConfig.Caixas`, codes 4/12/13 no Xrecord); `Gerar` detecta MOVE/SCALE na base do mapa (`DetectarMovimento`) e guarda a nova caixa; `C3DMAPACHAVE Mover`, `MoverEm`/`PosicaoPadrao`, itens no menu da viewport e na aba.
- **2.95.2**: bug de origem do mapa-chave: `Adicionar` gravava XData só com o 1001 (regapp), que o AutoCAD trata como "apagar XData" → nenhum mapa tinha marca, Remover achava 0 objetos e cada Gerar podia duplicar. Agora 1000 "mapa"/"previa"; Limpar/Resumo também reconhecem pelas layers `MAPA_CHAVE_*` (LISP e versões antigas). **Lição: XData marcador precisa de pelo menos um valor além do regapp.**
- **2.95.3**: abas do painel com `WrapPanel` no lugar dos `StackPanel` horizontais (botões/campos quebram linha em janela estreita), status com quebra, colunas da lista do mapa-chave mais curtas.
- **2.95.4**: prancha sem viewport sobre a base (capa 000) recebe o mapa-chave inteiro quando escolhida de propósito (`Gerar` só pula quem não foi escolhido); lista da aba Mapa-chave com caixinhas e menu do botão direito (previa / só em / também em / remover / mover; `DefinirLayouts(..., somar)`); `C3DMAPACHAVE Inserir` virou `InserirEm` (só o layout atual, caixa própria), antes refazia em todas.
- **2.96.0**: Heyvid achou a aba Mapa-chave uma bagunça (botões ambíguos). Refeita em três passos (base e lugar / aparência / aplicar). Aparência por layout (`KeyMapEstilo`, `KeyMapConfig.Estilos`, code 6 + 7/42/43/51/64/65/76/77/78 no Xrecord): "Aplicar nos marcados" grava só nos layouts marcados; sem marcados = geral. Lista "só nestes" (code 3) trocada por `Fora` (code 8, mapa tirado) e `Extras` (code 9, incluído mesmo sem viewport), com conversão ao ler. `Encaixe.De(..., titulo)` reserva a faixa do título (texto da folha de cima caía sobre "MAPA CHAVE"). Prévia saiu do painel (palavra `preVia` do comando continua).
- **2.97.0**: mapa-chave com `LerDoLayout` ("Copiar do layout atual": lê hachura, tamanho e posição dos textos do mapa editado à mão; textos marcados no XData com `folha:<layout>` / `titulo`), `KeyMapEstilo.PosTexto` (texto movido, em coordenadas do Model; codes 301+14) e estilos salvos no desenho (`KeyMapConfig.Presets`, code 300; `SalvarPreset`/`ExcluirPreset`).
- **2.98.0**: (a) bug do lugar do mapa: `Gerar` rodava `DetectarMovimento` contra a caixa NOVA, então trocar o lugar pelo painel era lido como "movido à mão" e o lugar antigo era regravado em `Caixas` (achado pelo log no CAMELO). Agora a base leva no XData (`lugar` + 7 reais 1040: posição, escala, caixa) de onde foi desenhada e a comparação é com isso. (b) `LerDoLayout` cria um bloco-molde `C3D_MAPACHAVE_M<n>` com os itens do mapa em coordenadas do Model (`KeyMapEstilo.Molde`, code 305); `Desenhar` clona o molde em vez de gerar contornos/textos/título; `Destaque` (code 79), `Nome` (302). (c) grupo `C3D_MAPACHAVE_<handle do layout>` (`Agrupar`, code 280). (d) coluna "Estilo" no lugar de "Aparência"; botões de lugar renomeados; "Lugar em todas" limpa `Caixas`.
- **2.98.1**: estilo leva o lugar do mapa (`KeyMapEstilo.Caixa`, codes 15/16; `LugarDe`); `Aplicar` grava `Caixas[layout]` (ou o lugar geral, sem marcados) quando o estilo tem lugar; caixinha "Aplicar também o lugar" na aba.
- Aguardando teste do Heyvid de tudo (2.92.1 a 2.98.1).

## 2026-11-09 — nuvem (Claude); build pendente

- Heyvid pediu o último pkt do meio-fio: `subassemblies/MFSARJETA/MFSARJETA_v1.21.pkt` (16/10). Conferido também no LAPTOP-11TNS6P8 (sem versão mais nova).
- **MFSARJETA v1.22**: alvo de offset na flowline (`FLOWLINE_OFFSET`; largura da sarjeta = distância até o alvo, senão `LS`), saída `LS_REAL`. Só o pkt, a DLL não mudou. Ele deixou claro que o comando NÃO deve usar esse alvo.
- Ele mandou um DWG/DXF de sólidos extraídos do corredor (`PB_OFICINA_WALDYR_SOEIRO_KM_01_R00_V01`, 314 MB em `/mnt/project-files/`) reclamando das transições nos sólidos e da visualização dos rebaixos em planta. Lido com `ezdxf` (ACIS/ASM via `ezdxf.acis`): 717 peças, 293 3DSOLID e 424 BODY (cascas), todos os BODY no MFSARJETA; andam em grupos de 6 com a mesma extensão/altura do MF = os links de sobreposição da hachura por code. Mais 8 fatias de 2 mm (seções a +-1 mm de S0/S3).
- **Plugin 2.92.0 / MFREBAIXO 1.8.0 / PassagemRampa 1.1.0** (não compilado na nuvem, sem dotnet/Autodesk): hachura do rebaixo desenhada pelo plugin (`MFRebaixoHatch.cs`, layer `MF-REBAIXO`, XData `C3D_MFREBAIXO`), painel com Redesenhar hachuras e Configuração da hachura, sem seções de +-1 mm. **MFSARJETA v1.23**: sem links de sobreposição, rampa sempre `Calcada`, Kassel com sarjeta (pedido dele: faces alinhadas na troca T30/T40 -> Kassel).
- Pendências: compilar no PC (Release x64 net8), ValidateProject, entregar nas pastas do Drive/FDX; Heyvid testar MFREBAIXO + v1.23 num desenho (hachura, sólidos sem BODY, Kassel com sarjeta no Composer). Depois: reformular o comando de rebaixo como ele quiser (ainda não disse como).

## 2026-11-07 — nuvem (Claude) + CAMELO (build)

- Pedido do Heyvid: DLL à parte só com a passagem semi-elevada e a transição de rampa (Corridor Transition) → entendido como RaisedCrossing (`PASSAGEM*`) + MFRebaixo (`MFREBAIXO*`).
- Novo projeto `src/C3DPassagemRampa` (`C3DPassagemRampa.dll`, v1.0.0, plugin 2.91.0) na mesma solução. Não duplica código: compila por link os arquivos dos dois módulos + GlobalUsings, CommandNames, PluginVersions, PluginLog (`#if PASSAGEM_RAMPA` tira o CommandCatalog) + UI/Common (ToolTheme, ToolStyles, ToolIcons, IconArt, LogView). Ponto de entrada próprio (`PassagemRampaApplication`, comando `C3DPASSAGEMRAMPA` lista os comandos). Plugin completo e DLL avulsa avisam se carregados juntos.
- Entrega igual à do plugin (targets no csproj): `atual\C3DPassagemRampa.dll` (+ versionada), `versoes\C3DPassagemRampa\1.0.0`, pasta `dll` da FDX (`Copy-DllFdx.ps1 -Name`), `C:\Temp\hydro-build`.
- Build no CAMELO (Release x64, net8): faltava um `using` no projeto novo (commit a4103ab); sem avisos novos. ValidateProject OK. Todas as cópias conferidas no Drive e na FDX.
- Pendência: Heyvid testar `NETLOAD` da `C3DPassagemRampa.dll` sozinha (sem a Civil3D2026Plugin.dll) num desenho com passagem/rebaixo.

## 2026-11-01 — nuvem (Claude) + CAMELO (build)

- **Viario 0.13.0 / plugin 2.88.0** (commit `1a47d77`): revisao do `C3DVIARIOCIVIL` depois das mudancas
  da planta (cache por eixo, atualizacao manual, hachura em blocos, placas). A geracao em si (eixos,
  bordos LD/LE offset, curb returns) nao tinha quebrado; ajustes foram no caminho ate ela:
  Gerar com rede pendente oferece "Atualizar rede" antes; `Gerar [Tudo/Selecionar]` (escopo gravado
  no NOD, chave `CIVILESCOPO`, fora da assinatura da rede); acompanhar a rede mais leve (sem reconferir
  curb returns mantidos, nomes lidos so ao criar, cache de ids para o painel); `U` depois do Gerar
  relê o estado; botoes do explorador renomeados; `DebugWidening` desligado.
- Build Release x64 na CAMELO: net8, 0 erros, 9 avisos antigos de nulabilidade; ValidateProject OK.
  DLL em `atual\`, `versoes\2.88.0`, `C:\Temp\hydro-build` e pasta dll da FDX.
- **Viario 0.14.0 / plugin 2.89.0** (mesma noite, pedido do Heyvid): etapa 2 = perfis. `C3DVIARIOCIVIL > Perfis`
  (`ViarioCivilProfiles.cs`): terreno (superficie escolhida) + greide por layout no eixo; alinhamento offset
  novo por lado no **bordo do pavimento** (nivel Pista, `PAV LD/LE`, so com sarjeta) com perfil offset
  dinamico ligado ao greide pela declividade transversal (padrao 3%). A sobrecarga `Profile.CreateOffsetProfile*`
  nao foi conferida na nuvem (PC fora da ponte): e chamada por reflexao, com fallback calculado pelo plugin
  (PVIs do greide projetadas no bordo, refeitas quando o greide muda). Opcoes no NOD `CIVILPERFIS`.
- **2.89.1**: a API real (AeccDbMgd 13.8.1516, lida por metadados na CAMELO) e o metodo de instancia do perfil pai
  `Profile.CreateOffsetProfileBySlope(string profileName, ObjectId offsetAlignmentId, ObjectId profileStyleId, double slope)`
  (nao ha estatico `CreateOffsetProfile*`); `OffsetProfileParameters.Stations` (lista de Station/Slope/Description) permite
  declividade por estaca, ainda nao usada. `ProfilePVI.Station` esta obsoleta: usar `RawStation`. Build na CAMELO: net8,
  0 erros, 9 avisos antigos; DLL 2.89.1 em atual\, versoes\, hydro-build e dll da FDX.
- **Viario 0.15.0 / plugin 2.90.0** (02/11, pedido "quero copiar o dwg, e da uma revisada no processo de hachuras"):
  novo `C3DVIARIOCOPIAR` (`ViarioTransfer.cs`): WblockCloneObjects dos eixos para o ModelSpace do outro desenho aberto,
  reaplica XData (EIXO/NOME) via mapa de handles, mescla secoes (iguais reaproveitadas; conflito de id vira copia),
  RAIOS/LIVRES/SOLTAS remapeados pela chave de esquina, ILHASOFF/ILHARAIO mesclados, CONFIG/AUTO so se o destino
  nao tinha rede; `ViarioSync.Forget(destino)` para a rede ser refeita la. Hachura revisada: pipeline estava certo;
  corrigidos ordem de desenho (MoveToBottom das hachuras novas), avisos do acompanhar-rede que sumiam (agora C3DLOG +
  resumo), guarda de XData vazia, texto do aviso de contorno aberto. Build Release x64 na CAMELO: net8, 0 erros, 9 avisos antigos;
  DLL 2.90.0 em atual\, versoes\2.90.0, hydro-build e dll da FDX.
- **2.90.1**: teste do Heyvid do `C3DVIARIOCOPIAR`: painel certo no destino, planta sem as linhas novas. Causa: no
  `ObjectAppended` do clone (WblockCloneObjects) a XData ainda nao e legivel, o eixo nao era marcado pendente e o Idle
  nao refazia a rede. Agora `ViarioSync.NotifyImported(db, ids)` registra os eixos e, com automatico ligado, a rede e
  refeita no destino dentro do proprio comando (`Regenerate(dest, quiet, force)` sob LockDocument).
- **2.90.2 / 2.90.3** (02/11 noite): Heyvid moveu os eixos no destino e "apareceu tudo" (leitura dos eixos do zero). 2.90.2:
  `NotifyImported` zera o estado do destino (cache, varredura) antes de refazer; linha DIAG no log a cada rede refeita;
  botao do painel "Atualizar" -> "Reler o painel". 2.90.3: o log mostrou duas copias para o mesmo DWG (18:42 e 18:48) -
  o copiar agora pula eixo com a mesma geometria ja presente no destino (`AxisSignature`). Builds na CAMELO.
- **2.90.4 / 2.90.5**: hachura "vazando" (cunhas com lado reto) no DWG de destino. Montado `tests/Viario.Engine.Tests` (motor +
  hachura puros, por link) e `ViarioDump` (retrato JSON gravado pelo HACHURA > Gerar em %LOCALAPPDATA% e no Drive `diag\`).
  Replay do retrato real na CAMELO: 19 nos, 60 linhas, 47 esquinas, 9 lacos, **nenhuma cunha** - o vazamento foi da copia dupla
  (26 eixos sobrepostos), nao do contorno. 2.90.5 limpa chaves de raio orfas (o retrato tinha 123 raios para 41 esquinas).
  Builds 2.90.4 e 2.90.5 na CAMELO: 0 erros, 9 avisos antigos; DLLs em atual\, versoes\, hydro-build e dll da FDX.
  Lembrete: o `Copy-DllFdx.ps1` tenta apagar versoes antigas e a exclusao e bloqueada na sessao remota (copias feitas a mao).
- **Pendente**: teste no Civil (roteiro: C3DVIARIOCIVIL > Gerar > Tudo numa rede pequena; Selecionar em
  rede grande com atualizacao manual; `U` depois do Gerar; `Perfis` com uma superficie; `C3DVIARIOTESTE`).
  Conferir no `C3DLOG` se o offset dinamico saiu ou se caiu no calculado ("Perfil offset nao criado").
  Fora: perfis dos curb returns e amarracao dos greides nos cruzamentos.

---

## 2026-10-21 — CAMELO (Civil 3D R25.1.60, .NET 8 e 10)

- `git pull` do master (c8990b8 → 9ef223d). `dotnet build -c Release` OK: 0 erros, 9 avisos de
  nulabilidade (`RaisedCrossingCommands.cs`, `ViarioCivilPlan.cs`, `ViarioCivil.cs`); DLL em
  `NETLOAD\Civil3D2026Plugin.dll`. `Hydro.Calc.Tests`: 19/19.
- `docs/HYDRO-PARTDATA.md`: medidas que o PartData expõe por família (nome, descrição, contexto,
  unidade, faixa/lista) do CSBIM e do Metric Structures instalados aqui, gerado por
  `tools/Export-PartData.ps1` (novo, só leitura).
- Nesta máquina o **FDX Metric Structures não está instalado** e o CSBIM em `Pipes Catalog` é o
  original, **não saneado** (com `.bak`/`.dwl` e listas). A pasta do Drive com o FDX não está
  sincronizada aqui.

---

## 2026-10-21 — trabalho

### Plugin / HYDRO
- Módulo **HYDRO** criado do zero a partir de `docs/HYDRO-PLANO.md`, fases H0–H5, em commits
  `e2d470b` … `0f181e7` (plugin 2.61.0, Hydro 0.6.0): painel `C3DHYDRO`, edição em lote da Pipe
  Network, bacias, racional/Manning/verificação, `HYLANCAR` em cadeia, `HYCATALOGO` e parâmetros de
  faixa do catálogo. 19 testes verdes, `ValidateProject` OK. **Nada testado dentro do Civil 3D**
  (roteiros: `docs/HYDRO-TESTE.md`, `docs/HYDRO-CATALOGO.md`). Alvo 2027 ficou fora do escopo.
- **Release v2.61.0** no GitHub com a DLL pronta para `NETLOAD` (compilada para .NET 8; carrega
  também no 2026 que roda em .NET 10). README ganhou a seção "Baixar pronto".
- **Build nesta máquina:** o Civil 3D instalado é .NET 10 e o csproj mira .NET 8, então compile com
  `-p:AcadDir=C:\Users\urgor\source\repos\heyttor-camelo\DeviceModeler\refs\acad2026` (cópia .NET 8
  das DLLs da Autodesk, fora do git). Em casa, `dotnet build` normal.

### Catálogo de peças (Pipe Network)
- Análise do catálogo **CSBIM** (53 estruturas, 23 tubos): bocas com medidas travadas (listas
  fechadas e independentes), contextos da Autodesk usados fora do significado, listas ocultas e
  arquivos órfãos. Detalhes em `tools/Sanitize-CsbimCatalog.ps1` (cabeçalho) e no relatório gerado.
- `tools/Sanitize-CsbimCatalog.ps1` aplicado (listas → faixas, contextos → `Geometry_ModelParameter`
  nas bocas, DN 700/900, quarentena). Depois, um reset do Civil 3D apagou os catálogos custom e os
  backups; o CSBIM saneado foi restaurado a partir do Drive.
- `tools/Merge-PartCatalogs.ps1` criou **FDX Metric Structures** (251 peças = Country Kit BRA +
  CSBIM saneado, capítulos `CSBIM-*`) e **FDX Metric Pipes** (91), em
  `C:\ProgramData\Autodesk\C3D 2026\enu\Pipes Catalog\`. Originais intactos.
- **Drive** (`G:\Meu Drive\1 FDX ENGENHARIA\2 - Arquivos de Engenharia\Windows\c0ca45ed-…\`):
  `CSBIM-saneado-2026-10-21\` e `FDX-Catalogo-2026-10-21\`, cada uma com LEIA-ME de instalação.

### Civil 3D (instalação)
- O 2027 foi cancelado (sem extensão IFC 4.3). A reinstalação do 2026.2 deixou os pacotes de idioma
  na versão antiga (13.8.280) com módulos 13.8.1809 → crash no Hydrology ao abrir. Um reset/reinstalação
  completo resolveu (módulos e recursos em 13.8.1809). O Country Kit BRA 2026 voltou limpo.

- 2.61.1: csproj passa a escolher net8/net10 pelo runtime do Civil 3D instalado (o Visual Studio
  desta maquina dava CS1705); `MenuItem` fixado no HydroContextMenu. `docs/DEVELOPMENT.md` par. 6.

### Pendente
1. No Civil 3D: `PARTCATALOGREGEN`; `SETPIPENETWORKCATALOG` → FDX Metric Structures/Pipes.
2. Testar HYDRO com `docs/HYDRO-TESTE.md` e `docs/HYDRO-CATALOGO.md`; corrigir o que aparecer.
3. Testar as peças CSBIM saneadas (boca `CSBIM-ALAS\BDCC`, `CSBIM-DRENAGEM\PV DNIT`).
4. Instalar o catálogo FDX nas máquinas de casa (LEIA-ME no Drive).

---

## 2026-10-22 — sessao na nuvem (Claude), sem Civil 3D

- **Viario v0.11.0 / plugin 2.70.0**: novo comando `C3DVIARIOPLACAS` (placas de sinalizacao vertical no
  padrao do SinC) em `Modules/Viario/ViarioPlacas.cs` + `ViarioPlacaSync.cs`; categoria **Placas** e botao com
  menu no explorador; entrada `PLacas` no `C3DVIARIO`; catalogo, Ribbon, README, CHANGELOG e `docs/VIARIO-PLACAS.md`.
- Origem: projeto de sinalizacao turistica de Chapada dos Guimaraes (Volume I-C, 121 placas, 15 trechos),
  extraido do PDF para `placas_chapada.json` / `placas_projeto_x_sinc.csv` (em `C:\sinC\Local\Placas\Placas 2D\_PROJETO\`),
  casado com os 118 arquivos `T-xxx` do SinC. A estrutura dos blocos/atributos foi lida de um DXF gerado pelo SinC.
- **Nao compilado nem testado no Civil 3D** (sem DLLs da Autodesk na nuvem). Sintaxe conferida; API usada e a mesma
  dos modulos vizinhos (PedBlock, ViarioSignageSync, ViarioStore).

### Pendente
1. Compilar (`dotnet build -c Release`, na maquina de trabalho com `-p:AcadDir=...`), `tools/ValidateProject.ps1`, NETLOAD.
2. Testar `C3DVIARIOPLACAS > Importar` com `placas_chapada.json` no DWG das vias de Chapada; conferir no SinC se
   ele reconhece as placas inseridas (atributos/handles) e o formato que ele espera em Nort/Est.
3. Conferir rotacao/lado das placas em campo (a direcao vem dos eixos; sem eixo perto, a placa fica sem vinculo).

- (mesma sessao, depois) suportes pela area, prefixo N:/E:, importacao direta da pasta do SinC (`PAsta`), monitor da
  placa no explorador (desenho da placa + planta com nomes dos eixos) e **atrativos turisticos** (`C3DVIARIOATRATIVOS`,
  KMZ da prefeitura: 105 pontos em 5 pastas). Tambem sem compilar.

---

## 2026-10-28 - notebook (LAPTOP-11TNS6P8)

- Pecas de receita (_IPE): grupo 1 montado e instalado, depois abandonado a pedido do usuario. O FDX
  voltou ao estado de 27/10 17:26; os arquivos ficaram em `C:\Temp\_arquivo-catalogo-ipe-20261028`.
  Aprendizado em `docs/CATALOGO-PONTOS-CONEXAO.md`.
- HYDRO 0.12 a 0.16 (plugin 2.79.0 a 2.83.0):
  - Tubos levados para dentro das bocas de lobo de calcada (base point na face), no automatico, com
    botao no painel.
  - Medidas da peca refazem o solido: o setter do PartData nao redimensiona, entao a peca e trocada
    para um tamanho da parts list com os valores novos.
  - HYMEDIDAS (cotas dinamicas no desenho), aba Peca 3D no painel, nomes em portugues (HydroNames),
    HYREGRA em portugues.
- Nada testado no Civil nesta sessao: o accoreconsole nao carrega DLL de pasta nao confiavel.
- DLL de teste em `C:\Temp\hydro-build`.

### Pendente
1. Rodar `C:\Temp\Ampliar-Faixas-FDX.ps1` (Civil fechado) para medidas livres e depois PARTCATALOGREGEN.
2. Testar no Civil: edicao de comprimento/largura (troca de tamanho), HYMEDIDAS, aba Peca 3D e os tubos dentro.
