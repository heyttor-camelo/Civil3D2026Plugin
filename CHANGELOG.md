## 2.239.0 - PAVIMENTO v0.45.0: grips do trecho pela viewport do layout

- Pedido do Heyvid (30/12): usar os grips do trecho tambem dentro da viewport do layout. Antes as marcas apareciam, mas o clique nelas so era tratado na aba Model: na viewport o clique ia para o AutoCAD e o arraste do plugin nao comecava.
- Agora, dentro de uma viewport ativa (MSPACE), valem como no Model: clique na marca por cima de qualquer objeto, arraste com previa, campos Estaca/Extensao junto ao cursor, um U desfaz. Vale para os grips da planta, do diagrama linear e da moldura, para o clique na barra do diagrama e para a dica do cursor (Tracking).
- Viewport com a vista girada (twist): a area de clique de cada marca segue os eixos da tela.
- No paper space (fora da viewport) os grips do Model nao aparecem.

## 2.238.0 - PAVIMENTO v0.44.0: montagem das faixas nao cai por uma linha

- Pedido do Heyvid (30/12, SL11 Sinfronio, painel vazio depois de desenhar 6 linhas no PAV-DIVISA): "Nao foi possivel montar as faixas". Causa: no corte exato da divisa perto do bordo (2.236.0), dois pontos da linha a 1-3 mm um do outro faziam a conta do ponto de corte cair (`Math.Clamp` com minimo maior que o maximo) e a montagem inteira falhava. Corrigido: sem ponto de corte entre pontos a menos de 3 mm.
- Protecao geral: se a montagem falhar com uma linha do PAV-DIVISA, as linhas que derrubam a conta saem (uma a uma), as faixas montam com o resto e cada linha tirada vai para Pendencias ("Linha do PAV-DIVISA nao usada"); o erro fica no log.
- Sinfronio com as linhas dele: faixas 1, 2, 3; no cruzamento da 59+00 as divisas manuais mandam (o cruzamento nao vira area): a faixa 1 segue pela esquerda, a 2 vai da direita para a do meio pela linha dele e a 3 nasce na direita depois do cruzamento.
- Outras vias iguais a 2.237.0.

## 2.237.0 - PAVIMENTO v0.43.0: layer congelado nao divide faixa, cruzamento sem linhas, barra do Alargamento so onde ha parte nova

- Pedido do Heyvid (30/12, SL11 Sinfronio, 2 prints): "duas no comeco, tres depois / abriu o arquivo certo?". Diagnostico numa copia com o PAV das 09:35 e a sinalizacao convertida (XREF SINALIZACAO das 09:39, polylines sinC-SH):
  - Linha em layer congelado ou desligado no desenho nao conta mais como divisa (nem bloco/xref inserido em layer congelado). O xref da GPA, com a sinalizacao antiga congelada no PAV, dava divisas que nao aparecem na tela.
  - Cruzamento sem sinalizacao (tira de meio-fio a meio-fio, bem mais larga que as faixas, com duas ou mais faixas chegando e saindo): vira area a parte e cada faixa segue do seu lado (liga a que chega a que sai com o centro a ate 1,5 m, `DifCruzamento`). Antes a faixa da direita passava para a esquerda depois do cruzamento da 59+00 e a do meio saia como 4.
  - Com a dupla amarela (`*SH_LFO*`) na lista de divisa da Configuracao, a Sinfronio sai com 2 faixas ate 58+11 e 3 de 60+07 a 74+10 (1 esquerda, 2 direita, 3 a do meio). Sem ela, 2 faixas a via toda.
- Pedido do Heyvid (30/12, SL20 Levindo): "levindo esta acusando implantacao em todo o estaqueamento". Os trechos de Implantacao das faixas 2 e 3 estao no modo Alargamento com inicio e fim na faixa inteira (2+07 a 35+05); a area (51,0 e 45,7 m2) ja era so a parte nova (avanco da pista sobre o canteiro em 12+14 a 16+13 e 23+18).
  - Diagrama linear (painel e DWG): a barra do Alargamento de faixa aparece so nos pedacos com parte nova; o texto vai no maior pedaco, com a soma das extensoes.
  - Trecho de Alargamento novo lancado na faixa nasce com inicio e fim onde a parte nova esta (a linha de comando avisa). Os trechos ja lancados e a nota de servico nao mudam.
- Outras vias (VR742, SL13, SL15, SL20, SL21, Boa Ventura, Levindo, SL11 antiga), montadas do zero antes e depois: faixas, areas e trechos iguais.
- 2 testes novos do calculo (cruzamento) (112).

## 2.236.0 - PAVIMENTO v0.42.0: numeracao das faixas da Sinfronio (avanco de calcada, boca de rua)

- Pedido do Heyvid (30/12, SL11 Sinfronio): "vai ver um monte de problemas na organizacao delas". Diagnostico numa copia: as faixas saiam numeradas ate 7, e os numeros trocavam a cada avanco de calcada (8+04, 26+12, 54+03); a boca da rua lateral em 1+05 virava faixa.
- Corrigido:
  - A divisa que chega perto do meio-fio (linha colada no bordo, que nao divide faixa) agora e cortada no ponto exato, nao de metro em metro. Antes sobrava uma tira de 0,1 a 0,5 m atravessando duas faixas, e a numeracao seguia pela faixa errada.
  - Faixa interrompida (avanco de calcada, parada) que volta no mesmo lugar ate 30 m adiante e a mesma faixa: mesmo numero dos dois lados (`VaoFaixaInterrompida`).
  - Tira mais larga que 12 m e mais larga que comprida, que nao continua nenhuma faixa (boca da rua lateral entre dois bordos), e area a parte (`LarguraMaxFaixa`). A tira larga que continua uma faixa (ponta da via sem linhas) ou corre ao longo da via (rua sem sinalizacao) segue faixa.
- Sinfronio: faixas 1, 2, 3 de ponta a ponta (antes 1 a 7). Ficam para o Heyvid decidir: as pontas sem linha (0+13 e 74+10, uma faixa so de 7,3 e 9 m), a linha de bordo a 1,2-1,8 m do meio-fio depois da 58+07 (nao divide pela Largura minima), a area A5 de 3,5 m2 (chanfro em 8+04).
- Diferencas nas outras vias (montadas do zero, antes e depois): Boa Ventura e SL20 iguais. VR742, SL13 e SL15: numeros e areas iguais; algumas pontas de faixa andam de 0,04 a 0,40 m (corte exato) e passa ate 1,4 m2 de uma faixa para a vizinha; trecho que termina numa dessas pontas pode ganhar ou perder ate ~1,5 m2 ao ser redesenhado. SL21: a faixa 5 acaba 0,54 m depois em 5+06 (0,6 m2 da faixa 2 para a 5; o trecho Faixa 2 Tipo 2 perde ~0,6 m2 ao redesenhar). Copia antiga do Levindo (sem trechos): o pedaco 19+11 a 26+14 passa de faixa 5 para 4 (continua a 4 depois de 12 m), 6 e 7 viram 5 e 6. Nenhum trecho lancado troca de faixa.
- 3 testes novos do calculo com via sintetica (110).

## 2.235.0 - PAVIMENTO v0.41.0: divisa manual (PAV-DIVISA) divide area a parte

- Pedido do Heyvid (30/12, SL20, rotatoria A10 alem do fim do eixo com 5 polylines no PAV-DIVISA): "nao divide a area?". Causa: a divisa manual so entrava nas linhas que dividem faixa (cadeias ao longo do eixo); a area a parte (pavimento menos faixas) nunca era cortada por ela.
- Agora a linha do PAV-DIVISA (desenhada a mao ou pelo `C3DPAVDIVISA`) que atravessa uma area a parte de bordo a bordo divide a area, em qualquer direcao (nao depende do eixo). Ponta dentro da area a ate o Gap tolerance do bordo (no maximo 2 m) e esticada ate ele. A tira do corte volta para os pedacos: a soma dos m2 fica igual a da area inteira.
  - Numeracao: as outras areas mantem o numero; os pedacos ficam com o numero da area e um sufixo (A10.1, A10.2...), do comeco para o fim do eixo.
  - Trechos e unioes ja lancados na area ficam no pedaco onde esta o ponto guardado deles; a linha de comando (e o log) diz, na releitura, os pedacos com m2 e onde ficou cada trecho e uniao. Apagar a linha junta a area de novo.
  - Linha que entra na area e nao chega ao bordo, ou que a atravessa sem separar pedacos (um corte so num anel), vai para Pendencias com o motivo. Linha que corre pelo bordo da area ou quase toda pelas faixas (divisa de faixa) nao mexe na area.
  - `C3DPAVDIVISA`: previa ao vivo dos pedacos (preenchidos, cores alternadas) e dos m2 de cada um no cursor, enquanto a linha passa por uma area.
- Corrigido junto: area alem da ponta do eixo (rotatoria no fim da via) nao guardava trecho nem uniao (o ponto guardado voltava preso na ponta do eixo, fora da area). O ponto da area agora segue pela tangente da ponta (`EixoRef.PontoLivre/ProjetarLivre`); os pontos ja guardados dentro do eixo nao mudam.
- Conferido sem tela em copias: SL20 de agora (as 5 linhas dele dividem a A10, 2.917,7 m2, em A10.1 a A10.7: o anel com 1.771,2 m2 e cinco bracos de 165 a 215 m2; soma igual; nenhum trecho ou uniao lancado na A10), cortes de teste (trecho e uniao ficam no pedaco certo, unir pedaco a faixa, apagar a linha volta a A10 com o trecho inteiro, salvar e reabrir), linha curta (Pendencia "nao chega ao bordo, faltam 3,50 m"). VR742, SL11, SL13, SL15, SL21 e o Levindo antigo: nenhuma area muda e nenhuma pendencia nova. Releitura: +24 ms no SL20 (282 ms), +40 ms no VR742 (2,2 s); previa 2 a 9 ms por movimento. 4 testes novos do calculo (107).

## 2.234.0 - PAVIMENTO v0.40.0: trecho com Largura cheia (o PED por cima da Implantacao)

- Pedido do Heyvid (29/12, SL11, parada PED na 70+0): o PED de 20 m ficava com 1,40 m de largura, porque o resto da faixa era da Implantacao (Alargamento prevalece). Nova opcao do trecho, Largura cheia: o trecho fica com a regiao inteira dele e interrompe os outros trechos no mesmo lugar (Alargamento inclusive); fora do intervalo eles nao mudam. Vale para qualquer solucao.
  - Onde: caixa Largura cheia no Editar trecho; item Largura cheia no botao direito do trecho (lista e visor do painel, hachura em planta); opcao Cheia no `C3DPAVTRECHO` (o trecho novo ja nasce assim). Ao ligar ou desligar, a linha de comando mostra o m2 de cada trecho do lugar. U desfaz.
  - O outro trecho continua um trecho so nos dados: o recorte e feito ao gerar a regiao. Desligar devolve a area; mover o trecho de Largura cheia (grip, estacas) leva o recorte junto; apagar devolve tambem.
  - Dois trechos de Largura cheia que se cruzam: vale o mais recente, e o cruzamento entra em Pendencias (tipo Trecho).
  - Placas do PED refeitas na largura cheia; m2 de cada trecho, Planilha, legenda e quantidades ja descontam o intervalo. Com um dos dois em Largura cheia nao ha mais o aviso de "a area conta duas vezes".
- O diagrama linear em DWG ainda mostra a barra do trecho interrompido inteira (com o m2 ja descontado); a planta e o visor mostram o recorte.
- Conferido sem tela em copias: SL11 70+0 (Alargamento 179,37 m2 + PED 180,96 m2: com Largura cheia 120,35 + 239,97, mesma soma; grip de mover leva o recorte; desligar volta; U; dois de Largura cheia cruzados com a Pendencia; salvar e reabrir) e VR742 (PED de Largura cheia sobre a faixa 3 inteira: a faixa perde 60,5 m2, o PED fica com 60,4). 2 testes novos do calculo (103).

## 2.233.0 - PAVIMENTO v0.39.0: sentido do trecho numa area (hachura de parte da area em qualquer direcao)

- Pedido do Heyvid (29/12): na opcao de hachurar so parte de uma area, escolher o sentido em que a hachura percorre a area (os "x e y locais" dela, ou obliquo), com o padrao de sempre. No `C3DPAVTRECHO`, area > Trecho, nova pergunta Sentido:
  - Eixo (padrao, Enter): como antes, entre estacas do eixo, cortes perpendiculares a ele.
  - Pontos: origem e direcao (Osnap, Ortho e Polar valem; @10<45 ou <30 para digitar o angulo).
  - Objeto: a direcao de uma linha, polyline ou arco no ponto clicado, tambem dentro de XREF.
  - Longo e Atravessado: lado maior e lado menor do retangulo justo da propria area. Perto da direcao do eixo o sentido segue as estacas; atravessado a ele (rua lateral) sai da via para fora.
  - Depois, inicio e fim ao longo do sentido: clique (com a previa da parte hachurada, a linha de corte e o m2 ao vivo) ou numero digitado (no inicio, metros desde o comeco da area; no fim, a extensao, negativa para tras).
- O sentido fica gravado no trecho (origem e angulo no desenho, distancias nele): vale de novo depois da releitura dos XREFs e ao reabrir o desenho. Trechos que ja existem nao mudam.
- Grips na planta andam ao longo do sentido (inicio, fim, mover e divisa com o trecho encostado no mesmo sentido); U desfaz. Linhas das pontas (Osnap) nos cortes do sentido. PED: placas e juntas no sentido escolhido (juntas perpendiculares a ele).
- Diagrama linear, planilha e listas mostram o trecho pelas estacas do eixo que o pedaco toca (inicio e fim = menor e maior estaca do pedaco; a extensao mostrada e essa faixa de estacas, nao a distancia no sentido). Mudar estaca, Estender, Dividir e Unir trechos por estaca nao valem para trecho com sentido (o comando avisa; use os grips); Editar muda solucao e limite.
- Conferido sem tela em copias: SL11 (boca de rua da 59+0: Longo pelo comando, obliquo 30 graus, grips de inicio, fim e mover, U, PED com 3 placas e juntas perpendiculares, releitura) e VR742 (Objeto numa linha a 30 graus, Pontos a 45 graus, Atravessado com extensao negativa, Eixo como antes; salvar e reabrir). 4 testes novos do calculo (101).

## 2.232.0 - LAYOUTS v1.47.0: bloco da seta do norte na janela Malha, norte e escala

- Pedido do Heyvid (29/12): escolher o bloco da seta do norte tambem na janela "Malha, norte e escala". O grupo Norte ganhou o campo Bloco: lista com a rosa dos ventos padrao e os blocos do desenho, e o botao "Selecionar <" para clicar o bloco no desenho.
  - E a mesma escolha do painel (Viewports > Norte e escala grafica) e do `C3DNORTE` > Bloco: mudar num lugar muda nos outros. So grava ao clicar Salvar; Valores iniciais volta para a rosa dos ventos padrao.
  - `C3DMNE` > Padrao, ao ler uma viewport pronta, passa a ler tambem o bloco do norte dela.
  - Vale para os proximos lancamentos: nas pranchas prontas, lance de novo nas viewports para trocar a seta.

## 2.231.0 - PAVIMENTO v0.38.0: planta do painel girada, alinhada ao eixo

- Pedido do Heyvid (29/12): "alinhar vista do painel com sentido do alinhamento, ou opcao para rotacionar a planta". A planta do visor agora abre alinhada ao eixo: a via fica deitada e a estaca cresce da esquerda para a direita (o giro que deixa o eixo mais baixo na tela; via reta = a direcao dela).
  - Exibir > Giro da planta: Alinhar ao eixo (padrao), Norte para cima, Seguir a vista do Civil (o View twist da vista corrente, de DVIEW TWist ou PLAN num UCS girado) e Girar... (angulo digitado, em graus a partir do leste, anti-horario). A escolha e lembrada por desenho.
  - Giro livre com o mouse: Alt + arrastar com o botao esquerdo (ou Shift + arrastar com o do meio), em volta do centro do visor; ao soltar, o angulo fica gravado para o desenho. Duplo clique do meio enquadra no giro atual.
  - Clique, selecao, realce sob o cursor, zoom no cursor, pan, enquadrar e escala grafica seguem o giro; textos (estacas, numeros, legenda) ficam sempre em pe. Com a planta girada aparece uma seta de Norte pequena no canto de cima a direita.
- Liso: girar refaz as coordenadas da planta uma vez (VR742: 21 a 63 ms) e o desenho seguinte leva 5 a 22 ms; durante o arrasto e so a matriz da tela. O diagrama linear nao muda.
- Conferido sem tela em copias, em cada modo: VR742 (curvas; 92 objetos clicados no ponto do rotulo acham o mesmo objeto, os 2 restantes sao areas debaixo de um trecho, igual sem giro) e SL11 (34 de 34, inclusive com a vista do Civil girada 30 graus); o ponto do centro vai e volta sem erro.

## 2.230.0 - PAVIMENTO v0.37.0: juntar faixas e areas numa faixa (C3DPAVUNIR) e textos da Configuracao

- Pedido do Heyvid (28/12): o plugin nao deixava juntar faixas, e ele queria "juntar uma area e uma faixa a uma outra faixa". O `C3DPAVUNIR` virou Juntar: 1o clique na faixa de destino (fica com o numero dela); depois cada clique numa area ou numa faixa entra ou sai da selecao, com o m2 na linha de comando e a regiao acesa no desenho; Limpar zera; Enter aplica.
  - Faixa ao lado do destino (com divisa entre as duas): entra inteira ou por trecho de estaca (opcao Trecho, com os campos de estaca e as palavras inicio/fim). A divisa sai so nesse trecho; e gravada como linha em estaca/afastamento, entao vale de novo a cada releitura dos XREFs. A faixa unida fica com o numero do destino.
  - Faixa que continua o destino depois de uma boca de rua (nao corre ao lado dele em estaca nenhuma): passa a ter o numero do destino. Com a area da boca de rua clicada junto, a faixa fica continua (caso da Levindo Coelho: Faixa 4, area A3, Faixa 5, area A8 e Faixa 7 viram uma Faixa 4 de 2+07,39 a 35+05,57).
  - Os numeros das outras faixas nao mudam sozinhos: cada pedaco de faixa guarda o numero que tinha (novo ajuste de numero "so desta tira", que nao vale para a sequencia inteira). Trechos lancados nas faixas juntadas sao listados e o comando pede confirmacao; os que ficam dentro do intervalo passam para a faixa de destino.
  - Desfazer: `U`, ou `C3DPAVUNIR` > Separar e clique na faixa juntada (a divisa volta). Clique primeiro numa area: so a area, unida a uma faixa pelo numero ou isolada, como antes (as unioes ja gravadas nos desenhos continuam).
  - Botao Juntar faixas na barra do painel e item Juntar faixas... no botao direito da faixa. A previa desenha so o item que entra ou sai (abaixo de 10 ms no VR742; refazer tudo a cada clique levava 100 a 250 ms).
- Configuracao, grupo Faixas: as dicas estavam confusas. Gap tolerance nao decide o que emenda (as linhas de divisa e de bordo sao emendadas ate 150 m): vao ate esse valor e emendado sem aviso, maior e emendado e entra em Pendencias. Divisa minima e o comprimento minimo da divisa ja emendada: mais curta e ignorada no desenho todo e as faixas dos dois lados viram uma. As dicas dizem isso agora e apontam o Juntar faixas para juntar num lugar so.
- Conferido sem tela em copias: VR742 (Faixa 5 em 2; Faixa 4 em 3 de 75+00 a 85+00, com trecho lancado mudando de faixa; releitura, Separar e `U` voltam ao original; o comando completo por pontos digitados, marcando e desmarcando) e Levindo Coelho (continuacao com areas). 97 testes do calculo, 2 novos.

## 2.229.3 - VIARIO v0.23.3: a Surface da rede nao faz mais o Civil abrir o Panorama (Event Viewer) a cada mudanca

- Achado nas fotos do teste da 2.229.2 num Civil 3D com janela (CAMELO): com a Surface `VIARIO - Projeto` gravada, a cada mudanca da rede o Civil registrava dois avisos `No triangles are enclosed by boundary 0` no Event Viewer e abria o Panorama por cima do desenho; cada `U` registrava mais tres. Sem tela isso nao aparece (a API nao le os eventos), e as 672 conferencias sem tela passavam. Vem desde a 2.227.0, a primeira com a Surface.
- Causa: para ganhar tempo em rede grande, os contornos da Surface entravam antes dos pontos, sobre um retangulo provisorio em volta da rede. Nesse meio tempo nenhum triangulo ficava dentro do contorno, e o Civil avalia (e registra) cada passo da troca, tambem na volta do `U`.
- Agora cada contorno entra com um triangulo pequeno dentro dele (o apoio provisorio), os pontos da rede passam para a frente e so entao o apoio sai. Em nenhum passo, nem na volta do `U`, um contorno fica sem triangulo dentro dele. O que foi editado na Surface pelo usuario continua depois das operacoes do plugin, na ordem em que estava. Se em algum contorno nao couber o apoio (faixa com poucos centimetros de largura), a troca vai pelo caminho direto: pontos, depois contornos.
- `U` depois de mudar algo na vista 3D: um `U` desfaz cada mudanca, conferido na tela nas seis mudancas do roteiro. A unica que ainda pedia dois `U` no teste da 2.229.2 (a primeira da sessao) era causada pelo proprio teste: a conferencia dele lia `Alignment.SuperelevationCurves` entre a mudanca e o `U`, e a primeira leitura das curvas de cada alinhamento pela API faz o Civil travar o desenho por conta propria e deixar um passo a mais no Undo (`docs/DEVELOPMENT.md` 7.5). O plugin so le essas curvas dentro da propria gravacao ou de um comando; `ViarioCivilSuper.Gravar` passou a le-las tambem no fim, por precaucao. A explicacao dada na 2.229.2 (trava vazia da conferencia de fundo) nao valia para este caso: travar o desenho sem gravar nada nao abre passo no Undo (medido).
- Ponto de alargamento solto a menos de meio centimetro antes do meio do alargamento saia gravado como `-0` (um valor negativo pequeno, arredondado). O desenho era o mesmo; agora o registro gravado e sempre `0`, e um `-0` ja gravado e lido como zero.
- Teste: o `ZZARRASTE` acusa o Panorama aberto (no comeco, depois de cada mudanca e no fim), anota quem pediu cada trava do desenho fora de um comando, confere antes de cada tecla que o teclado esta no Civil de teste e que o Windows deixa mexer no cursor, e julga o rotulo pela parte a vista quando outra janela o tapa. Ele le as curvas de superelevacao de todos os alinhamentos antes da primeira mudanca, para a leitura da propria conferencia nao entrar na conta dos `U`. Sondas novas: `ZZSONDAPASSOS` (a troca da Surface passo a passo, do jeito antigo e do novo) e `ZZSONDAEVENTOS` (o mesmo com uma marca no Event Viewer a cada passo e foto do Panorama). O `ZZV3DROTEIRO` mede o Civil parado sem o relogio do proprio roteiro: 7% de um nucleo, e uma volta do Idle do Viario custa 0,010 ms (os 92 a 106% medidos antes eram do relogio do roteiro).
- Conferida no CAMELO, dentro do Civil: 672 conferencias sem tela e, com o mouse num Civil com janela, 299 no `ZZARRASTE` e 24 no `ZZV3DROTEIRO`, sem falha, sem erro no log do plugin e sem o Panorama abrir. O tempo de gravar a Surface ficou igual ao de antes.

## 2.229.2 - VIARIO v0.23.2: achados do teste com o mouse numa tela de verdade (vista 3D vazia no C3DVIARIOPONTO, rotulo do cursor, aviso do corte)

- A 2.229.1 foi posta a prova num Civil 3D com janela, no CAMELO, por um roteiro que mexe no mouse e no teclado sozinho (`ZZARRASTE`): 259 conferencias certas e 9 falhas, sem erro no log do plugin. Esta versao corrige o que ele achou.
- Vista 3D vazia durante o `C3DVIARIOPONTO`: ao levar um ponto no meio-fio de uma avenida, a caixa do alargamento nao alcancava nenhum eixo e a camera ia para a elevacao zero, com a via a 175 m. Agora ela usa a elevacao do eixo mais perto. Reproduzido fora do Civil, antes e depois.
- Rotulo ao lado do cursor (`C3DVIARIOPONTO` e `C3DVIARIOSUPER`): a caixa era mais estreita que o texto, e o fim da estaca ficava de fora, escuro sobre o fundo escuro. Alem disso o AutoCAD mostra a 50% tudo que e preenchimento enquanto algo e arrastado (medido pela cor dos pixels): a caixa deixava o desenho aparecer por tras das letras e os quadradinhos laranja saiam apagados. Agora a caixa e medida pelo texto, a letra e maior, e a caixa e os quadradinhos sao pintados com linhas, que saem inteiras. No `C3DVIARIOSUPER` o rotulo fica ao lado do cursor (ficava no meio da curva, em cima da via), e a curva acesa ganhou uma linha fina por dentro.
- Painel de corte: o aviso `Passe o cursor sobre uma via, no desenho ou na planta.` saia cortado com o painel estreito. Agora quebra em linhas.
- `U` depois de mudar algo na vista 3D (seta, quadradinho, taxa ou raio digitado): no teste foram precisos dois `U` para desfazer cada mudanca, so em desenho com os objetos do Civil; cada mudanca grava uma vez so, e o primeiro `U` nao desfazia nada. A conferencia de fundo das elevacoes travava o desenho mesmo sem ter o que gravar, o que abre um passo vazio no Undo: agora ela so trava quando vai gravar.
- Teste: o `ZZARRASTE` registra cada trava do desenho e mede o `U` logo depois de uma mudanca; fecha o menu do grip do AutoCAD, que ficava aberto e segurava a fila de comandos (as outras 3 falhas eram do roteiro); confere a vista 3D durante um comando em planta (parte `PREVIA DE COMANDO`); e le os pixels da tela para conferir o rotulo e os quadradinhos.
- Entrega: `tools/Copy-DllFdx.ps1` guarda em `versoes\<versao>\` cada DLL numerada antiga antes de tira-la da pasta `dll` da FDX. As compiladas em outro computador so existiam ali, e a limpeza da entrega as apagava. Ensaio em `tests/tools/Copy-DllFdx.Tests.ps1`.

## 2.229.1 - VIARIO v0.23.1: clique em curva com o Object Snap ligado; cursor no meio-fio da vista 3D

- Defeito achado na revisao do codigo, ao preparar o teste com o mouse: nos comandos em que o clique so escolhe a via, o ponto usado era o do Object Snap. Com ele ligado, o cursor em cima de uma curva ia parar no ponto de Object Snap mais proximo (o meio ou a ponta do arco, ou o centro dele; na tela, a 10,46 m do clique), e o comando nao achava a via ou pegava outra. Atingia `C3DVIARIOSUPER`, o primeiro clique do `C3DVIARIOPONTO`, `C3DVIARIOFAIXAS`, `C3DVIARIOCOTAR`, a escolha de ramo, esquina ou elemento a remover, `C3DVIARIORAIO` e `C3DVIARIOILHA`.
- Agora o Object Snap fica desligado so enquanto esse clique nao vem, e volta como estava. Onde o ponto importa (desenhar eixo, levar o ponto de alargamento, centro da rotatoria) ele continua valendo.
- Vista 3D: com o cursor na face em pe do meio-fio (ou do canteiro e da ilha) ou em cima de uma faixa pintada, a vista nao sabia onde ele estava. As coordenadas do rodape apagavam, o corte ao vivo parava e o botao direito valia para o ultimo ponto por onde o cursor tinha passado, que podia estar longe: o `Alargar o meio-fio aqui` nao aparecia. Achado no ensaio do arraste com o mouse, com a vista bem deitada. Agora a face e a pintura respondem como o resto da via.

## 2.229.0 - VIARIO v0.23.0: superelevacao das curvas, puxada na vista 3D e gravada no Alignment do Civil

- Fecha o que faltava do video do InfraGrid 3D (meta do Heyvid para o Viario): a superelevacao arrastada no 3D, com a rede toda acompanhando.
- Vista 3D: cada curva tem uma seta no bordo de fora (apagada quando ela nao tem superelevacao). Puxe para cima e a pista gira em torno do eixo, de 0,5 em 0,5%, com o corte ao vivo inclinando junto; ou clique na seta e digite a taxa. Os quadradinhos laranja sao as pontas da transicao: arraste, ou clique e digite a medida. Botao direito na curva: superelevar com a taxa da norma ou com outra, transicao automatica, apagar, ver na lista.
- `C3DVIARIOSUPER` (Ribbon; painel > Eixos; `C3DVIARIO > ELementos > Superelevacao`): clique na curva e Enter aceita a taxa da norma, ou digite outra. `Transicao` pede as quatro medidas, `Todas` poe a taxa da norma nas curvas de uma via (lista o que muda e pergunta antes), `Desfazer` volta a ultima mudanca.
- Painel: ficha da curva com taxa, transicao, velocidade que ela atende, tabela dos caimentos por estaca e a rampa da via onde um lado da pista fica plano (Level crown, onde a agua para); no eixo, aba Superelevacao com todas as curvas dele para digitar as taxas ou preencher com a norma.
- Taxa e transicao de fabrica saem do raio, da velocidade e da largura da secao: atrito das vias urbanas ate 70 km/h (AASHTO) e DNIT dali em diante, no maximo 4% na cidade e 6% em transito rapido. Recomendacoes novas: taxa menor que a pedida, curva que nao atende a velocidade da secao, taxa acima do usual, transicao curta.
- A superelevacao e da curva: mudar o raio, esticar, mover ou inverter o eixo nao a tira de la. Se a curva deixa de existir, uma recomendacao avisa.
- Sarjeta, meio-fio e calcada acompanham o bordo que gira, a transversal chega na altura dele, e o corte ao vivo sai inclinado com o caimento de cada lado escrito.
- Objetos do Civil: o alinhamento do eixo recebe a Superelevation nativa (critical stations e caimentos), que aparece no Superelevation Tabular Editor e que as pistas de catalogo (LaneSuperelevationAOR, LaneOutsideSuperWithWidening, LaneOutsideSuperMultiLayer) seguem no Corridor. O Profile do bordo do pavimento continua sendo o mesmo objeto, com um caimento por estaca. Via sem superelevacao na rede nao e tocada.
- Lista de elementos: a coluna Lado virou Detalhe (lado, ou taxa e curva da superelevacao).
- O Greide acompanha o eixo. Defeito antigo, achado nos testes desta versao: ele ficava para tras quando o eixo crescia, era invertido ou ganhava outra estaca inicial, e as elevacoes da rede saiam erradas dali em diante. Agora as PVIs ficam no mesmo lugar da rua. Ao puxar uma ponta, a rampa segue ate ela (acima de 30 m, entra mais uma PVI, no terreno); com outro raio numa curva, com o eixo invertido ou com outra estaca inicial no alinhamento, cada ponto da rua continua com a elevacao que tinha. O Greide que ninguem editou e refeito do terreno de uma ponta ao da outra. Vale tambem para desenhos de versoes anteriores, e o `C3DVIARIOTESTE` avisa quando um Greide nao vai de ponta a ponta do eixo.
- Vista 3D: com o eixo ainda sendo puxado, as elevacoes ja sao as que ficam quando ele e solto.
- A estaca inicial que voce deu ao alinhamento de um eixo continua quando o eixo muda (antes voltava para zero).
- Via desenhada com a ponta quase encostada em outra (a menos de 1 m): o alinhamento, os Profiles e as elevacoes tambem vao ate o eixo dela, como a pista ja ia. Antes as elevacoes daquela via ficavam deslocadas dessa distancia.
- A Surface e a vista 3D passam por toda quebra de rampa, mesmo sem curva vertical, e ficam a menos de 5 mm do Profile nas chegadas das intersecoes (antes, ate 1,5 cm).
- Conferida sem tela dentro do Civil 3D (CAMELO), OK 672, FALHA 0: o comando com respostas digitadas, a Superelevation nativa, o Profile do bordo e um Corridor com pista de catalogo a cada mudanca, o Greide em 12 mudancas seguidas do eixo, salvar e reabrir, e de novo a Surface, os Profiles e os pontos no meio-fio das versoes anteriores. Rede de 11 x 11 vias: 2,0 s para criar a Surface e 2,4 a 2,6 s para acompanhar um raio. Puxar a seta e os quadradinhos com o mouse so pode ser visto na tela.

## 2.228.0 - VIARIO v0.22.0: ponto de alargamento arrastado no meio-fio, na planta e na vista 3D

- Do video do InfraGrid 3D (meta do Heyvid para o Viario): puxar um ponto do meio-fio e a via abre ate ali, concordada com raio de 3 m, com a rede toda refeita na hora.
- `C3DVIARIOPONTO` (Ribbon; painel > Intersecoes; `C3DVIARIO > ELementos > Pontos`): clique no meio-fio e leve o ponto, ou digite a largura a mais. Clicar no mesmo alargamento poe outro ponto nele; clicar num ponto ja lancado pega ele. `Raio` muda a concordancia (0 = canto vivo), `Apagar` tira o ponto, `apagar Todos` tira o alargamento, `Desfazer` volta a ultima mudanca. A rede acompanha o cursor na planta e no 3D.
- Vista 3D: os pontos sao quadradinhos laranja no meio-fio. Arraste para mudar, clique para digitar a medida; botao direito num ponto traz largura, raio e apagar; botao direito no meio-fio, "Alargar o meio-fio aqui".
- Painel, categoria Elementos: a ficha do alargamento tem os pontos numa tabela (estaca, largura a mais e raio) que pode ser editada.
- Sarjeta, meio-fio e calcada ficam com a largura certa tambem nos trechos inclinados, e a esquina concorda com o meio-fio ja alargado. Hachura, sinalizacao, corte ao vivo, malha 3D e Surface acompanham. A ate 60 m de uma intersecao o alargamento anda com ela. Concordancia que nao cabe e reduzida, com aviso nas recomendacoes.
- Objetos do Civil: no lado com pontos, os alinhamentos do bordo (LD/LE e PAV LD/LE) recebem as retas e os arcos do proprio meio-fio, e o Profile do pavimento sai do greide menos o caimento ate o bordo, com poucas PVIs e na mesma elevacao da Surface. Mexer nos pontos muda o mesmo alinhamento e o mesmo Profile: um target de Corridor ligado neles continua valendo. Os outros lados seguem como offset dinamico do eixo. So o primeiro ponto de um lado (e a retirada do ultimo) troca o alinhamento por outro, e ai o target daquele lado tem de ser escolhido de novo.
- Defeito antigo: a lista do painel voltava para a primeira linha a cada mudanca na rede. Agora fica na linha escolhida.
- Conferida sem tela dentro do Civil 3D (CAMELO), OK 158, FALHA 0: o comando com respostas digitadas e o que muda no Civil ao criar, mover e tirar pontos (tambem perto da esquina, na boca de uma via e com o eixo comecando na estaca 1000), com o Profile do bordo a no maximo 4 mm da Surface, Undo devolvendo tudo como era e copia para outro desenho. Rede de 11 x 11 vias: 0,5 s para criar um ponto e 0,4 s para move-lo. O arraste com o mouse so pode ser visto na tela.

## 2.227.0 - VIARIO v0.21.0: Surface da rede e Profiles das intersecoes gravados no Civil, acompanhando a rede

- `C3DVIARIOCIVIL > Surface` (tambem em Objetos do Civil no painel e no botao direito do 3D): TIN Surface `VIARIO - Projeto`, layer `VIARIO-C3D-SURFACE`, com pista, sarjeta, meio-fio, calcada e canteiro da rede inteira ou dos eixos escolhidos, intersecoes amarradas e quadras abertas. Sao as elevacoes da vista 3D, ponto por ponto, com breaklines e contornos.
- Ela acompanha sozinha: mudou um eixo, um raio, a via principal, uma PVI do Greide ou o terreno, a Surface e refeita no fim do comando. Se levar mais de 4 s, passa a ser refeita so no "Atualizar rede" e o painel mostra "atrasada".
- O que for editado nela (Raise, Paste, Swap Edge...) continua por cima quando a rede muda. Com Lock ela nao e tocada. Uma copia comum da Surface fica fora do controle do plugin.
- `C3DVIARIOCIVIL > Perfis` cria tambem os Profiles das intersecoes: `<eixo> - Greide amarrado` nas vias secundarias (o Greide com a chegada na principal, com curvas verticais de verdade) e um em cada curb return, no pe do meio-fio, com a rampa de uma via numa ponta e a da outra na outra. O bordo do pavimento (PAV LD/LE) segue o greide amarrado onde ele existe. O Greide e do usuario: o plugin le e nunca muda.
- Profiles criados em versoes anteriores continuam como estao ate `Perfis > Refazer`. Com Corridor no desenho, o comando pergunta antes de recriar os bordos do pavimento, porque um target ligado neles teria de ser escolhido de novo; sem resposta, ficam.
- Uma Surface que tenha a da rede colada (Paste) nao entra na lista de terrenos: a rede tiraria a elevacao dela mesma.
- Vista 3D: a chegada da secundaria e as esquinas agora sao curvas verticais, as mesmas dos Profiles do Civil.
- `Remover` apaga tambem a Surface da rede. `C3DVIARIOTESTE` confere os Profiles das intersecoes e a Surface contra a malha da vista 3D.
- Conferida sem tela dentro do Civil 3D (CAMELO), OK 97, FALHA 0: a Surface tem os mesmos triangulos da vista 3D (diferenca 0,000 m) ao criar e depois de mudar raio, PVI, terreno e opcoes; Undo, edicao do usuario, Lock, Corridor, Paste, salvar e reabrir, copiar a rede. Rede de 11 x 11 vias (121 intersecoes): 2,0 s para criar a Surface e 2,5 s para acompanhar um raio.

## 2.226.1 - VIARIO v0.20.1 / PEDs v1.4.1: as opcoes de elevacao ficam gravadas; C3DVIARIOCOPIAR nao perde dados

- Defeito da 2.226.0, achado no teste sem tela dentro do Civil: a via principal, a ligacao, os caimentos e a Surface escolhidos nao ficavam no desenho, sem aviso; o Salvar da Configuracao tambem perdia a configuracao quando ela ainda nao existia no desenho. Causa: uma leitura no meio da gravacao desfazia o registro novo. Agora essa leitura usa a mesma transacao.
- `C3DVIARIOCOPIAR`: pelo mesmo motivo, secao nova (e, na 2.226.0, tudo o que vai junto com os eixos) podia nao chegar ao destino. Corrigido. O raio e a faixa livre da segunda intersecao entre as mesmas duas vias tambem sao copiados agora, e os do destino nao saem mais.
- `C3DVIARIOCIVIL > Perfis`: a superficie sugerida passa a ser a mesma que a vista 3D usa como terreno (antes, a primeira em ordem alfabetica, que podia ser a de projeto).
- A planta nao fica mais pendente quando so as opcoes de elevacao ou dos perfis foram gravadas num desenho sem rede.
- `PEDIMPORTAR`: tinha a mesma leitura no meio da gravacao; corrigido do mesmo jeito, sem teste com uma planilha de PEDs.
- 2.226.0 conferida sem tela dentro do Civil 3D (CAMELO): greide pelo Profile (inclusive alinhamento ao contrario e a 5 cm do eixo, com curva vertical), pela Surface automatica e pela escolhida; PVI e Surface editadas; Undo; encontro das vias sem degrau; `C3DVIARIOCIVIL` Gerar e Perfis com OK 28, FALHA 0 no `C3DVIARIOTESTE`.

## 2.226.0 - VIARIO v0.20.0: cruzamento em 3D ao vivo, com as elevacoes da rede

- Referencia do Heyvid (26/12/2026): video do InfraGrid 3D, "isso e o que eu esperaria no civil 3d". Desenhar a via e ver o cruzamento nascer pronto em 3D, com raio, elevacao, rampa e caimento.
- Painel viario: caixa 3D (ligada de fabrica) e comando `C3DVIARIO3D`. Pista com caimento, sarjeta, meio-fio, calcada, canteiro e ilhas em 3D, refeitos a cada mudanca e tambem durante o comando, enquanto o eixo e desenhado ou arrastado.
- Rotulos no 3D: raio de cada esquina (clique para mudar; a previa acompanha a digitacao e Enter grava), elevacao, rampa de cada aproximacao, caimento da pista e ponto baixo do meio-fio (onde a agua para). Rampa acima da recomendada sai em vermelho.
- Elevacoes: greide do layout profile do eixo (o do `C3DVIARIOCIVIL > Perfis` ou o de um alinhamento do projeto por cima do eixo, ate 10 cm); sem profile, a Surface do terreno ao longo do eixo, escolhida pelo nome e pela cobertura da rede ou fixada na Configuracao. Sem nenhum dos dois a rede aparece plana. Mudou a PVI, o alinhamento ou a Surface, o 3D se refaz no fim do comando.
- Encontro das vias: a principal passa direto e a secundaria ajusta o greide nos ultimos metros. Em cada intersecao da para escolher a via principal e a ligacao: `Primary Road Crown Maintained` (a secundaria chega no bordo da pista da principal) ou `All Crowns Maintained` (chega no eixo). Pela ficha da intersecao ou pelo botao direito no 3D; a ficha mostra a elevacao e a rampa de cada chegada, quanto o greide foi ajustado e os pontos baixos. A ficha do eixo mostra de qual Profile ou Surface veio o greide, as elevacoes das pontas e a maior rampa com a estaca.
- Navegacao: arrastar gira, botao do meio (ou Shift) move, roda aproxima, duplo clique enquadra; clique na planta leva o 3D para o lugar. Botao direito: Top e Isometric, Perspective, Contours, Triangles, Vertical exaggeration, rotulos e Surface do terreno.
- Configuracao > Elevacoes: caimento da pista, da sarjeta e da calcada, alturas do meio-fio e do canteiro, transicao do greide da secundaria e ligacao padrao. Gravado no desenho e levado pelo `C3DVIARIOCOPIAR`.
- Rede grande: a vista monta so a regiao em volta do que se olha.
- `C3DVIARIOTESTE` confere tambem as elevacoes: greide de cada eixo contra o Profile do Civil, degrau no encontro das vias e contorno da malha 3D.
- So a vista: nada disto cria objeto no desenho ainda. A planta nao muda (60 redes de teste com resultado identico ao da 2.225.1). Surface e Profile dos curb returns gravados no Civil ficam para a proxima versao.

## 2.225.1 - VIARIO v0.19.1 / UTILITARIOS v1.14.2: hachura com padrao (ANSI31) sem erro; janela de faixas em tela com escala

- `C3DVIARIOHACHURA` > Gerar com padrao de linhas (ANSI31, o de fabrica) parava com `eInvalidInput`: o angulo era definido antes de o padrao existir na hachura nova. Agora o padrao vem primeiro, depois escala e angulo. SOLID ja funcionava. Defeito antigo (de 22/10/2026), achado no teste sem tela da 2.225.0.
- `C3DUNIRHACHURAS`: mesmo erro ao criar a hachura unida, ate com SOLID (o comando nao terminava); corrigido do mesmo jeito.
- Janela da secao por faixas: colunas, campos e desenho acompanham a escala da tela (em 125% e 150% o sentido saia cortado). No corte, o nome da faixa nao encosta mais na moldura do destaque.
- 2.225.0 conferida sem tela dentro do Civil 3D (CAMELO): secao por faixas gravada e relida do DWG, rede refeita com lados de larguras diferentes (6,00 / 8,50 m conferidos nas polilinhas), sinalizacao com a layer vermelha, objetos do Civil (`C3DVIARIOTESTE` OK 17, FALHA 0), cotas por faixa, rede refeita ao mover o vertice e Undo.

## 2.225.0 - VIARIO v0.19.0: secao por faixas e corte ao vivo na estaca do cursor

- Escolha do Heyvid em 26/12/2026, na pesquisa do Autodesk Forma: montar a secao com as faixas em sequencia e ver o corte na estaca do cursor.
- `C3DVIARIOFAIXAS` (Ribbon; painel > Desenho; botao "Faixas..." nas propriedades da secao e do eixo): clique na via e monte a secao da esquerda para a direita com rolamento, onibus, ciclofaixa, estacionamento, canteiro e calcada, cada faixa com largura e sentido. O corte cotado muda enquanto se digita; Adicionar, Remover, subir e descer, Espelhar, Inverter lados; clicar numa faixa do desenho marca a linha dela.
- "So neste eixo" cria uma secao so para a via clicada; desmarcado, o botao mostra quantos eixos mudam. "Voltar a faixas iguais" (propriedades da secao) desfaz a composicao e mantem a largura da pista.
- Largura disponivel por secao (distancia entre os alinhamentos): a janela, o corte e as recomendacoes mostram quanto falta quando a secao nao cabe.
- Eixo no centro da pista, na divisao de sentidos (lados com larguras diferentes) ou, com canteiro, no centro dele.
- `C3DVIARIOCORTE` e a caixa Corte no painel: ao lado da planta, o corte medido na rede na estaca do cursor, com alargamento, conversao, abertura de canteiro, ilha e esquina na largura que tem ali. Vale com o cursor no desenho (Model, sem comando ativo) ou na planta do painel; uma linha atravessada marca a estaca (transiente, nao entra no DWG). Roda, arrasto e duplo clique no corte; botao direito: Faixas..., Zoom no desenho, Enquadrar corte.
- A soma das faixas alimenta a pista, o canteiro e as calcadas que o calculo ja usava: esquinas, hachura, cotas, alinhamentos do Civil e copia para outro desenho funcionam com a secao nova. As secoes atuais nao mudam (60 redes de teste com resultado identico ao da 2.224.3).
- `C3DVIARIOCOTAR` cota cada faixa. Sinalizacao previa pela divisa: LFO entre sentidos, LMS no mesmo sentido, MFE na faixa de onibus (amarela dupla no contrafluxo), MCI na ciclofaixa (branca com vermelha por dentro, layer nova `VIARIO-SH-VERMELHA`) e MER no estacionamento; retencao so nas faixas de quem chega.
- Recomendacoes por faixa: rolamento e estacionamento (IPR-740), onibus (SeMob/WRI, Prioridade ao Onibus), ciclofaixa (MBST Vol. VIII), com a tabela em Consulta.
- Rotatoria e modelos com anel: o raio usa o lado da ilha (esquerda) da secao; so muda em secao com lados diferentes.
- Vista da secao tipo: uma cota por faixa; saiu a cota vertical "h" (mostrava a largura do meio-fio, nao a altura dele); "Cotas (secao)" no menu Textos liga e desliga as cotas inteiras.
- Compilado e testado na nuvem (43 testes da geometria; janela aberta e usada fora do Civil). Conferencia dentro do Civil 3D: ver 2.225.1.

## 2.224.3 - PAVIMENTO v0.36.3: estacas das barras legiveis (a barra da faixa desce); teste na tela do Dynamic Input

- Visto na tela (2o Civil, copia do VR742): na 2.224.2 as estacas cabiam na fresta de 10% entre a moldura e a barra e ficavam minusculas. Com as estacas nas pontas ligadas, a barra da faixa desce (32% a 88% da linha; Alargamento 46% a 76%) e a estaca fica no meio da folga de cima, com a mesma altura dos textos menores do diagrama. Desligadas, a barra volta para 18% a 82%. Linha das areas sem mudanca.
- Visto na tela (copia da Boa Ventura) com a 2.224.1: a previa da hachura acompanha o cursor ao criar o trecho e ao arrastar o grip de ponta (contorno amarelo andando junto), sem cota piscando, so os campos; `end` digitado no campo Estaca final levou o trecho a ponta da faixa (12+08,00); Esc no meio do arraste cancela e limpa a previa.
- Copia do VR742: 0 choques texto-texto e estaca-linha com Height 8 e 5; desenho 103-104 ms.

## 2.224.2 - PAVIMENTO v0.36.2: estacas das barras do diagrama sem cruzar a moldura nem a lateral do quadro

- Conferida a 2.224.0 numa copia do VR742 (diagrama desenhado em SVG, com a caixa real de cada texto e os choques medidos): a estaca ficava em 9% da altura da linha e cruzava a moldura do quadro da faixa (8%); nas pontas soltas a lateral do quadro cortava o texto ao meio.
- Agora a estaca fica no meio da folga entre a moldura (8%) e o topo da barra (18%), com altura ate 10% da linha / 1,15; na ponta inicial o texto vai para dentro da barra (comeca na estaca), na final termina nela; na divisa de dois trechos continua um texto so, centrado. Nao passa por cima do codigo da area.
- Resultado na copia: 0 choques texto-texto e 0 estaca-linha com Height 8 e 6 (antes 7 cruzamentos); com Height 4 as estacas somem (nao cabem); desligar na janela e salvar/reabrir mantem desligado sem redesenhar; desenho do diagrama 85-113 ms.

## 2.224.1 - PAVIMENTO v0.36.1: previa de volta no arraste, sem cota piscando, palavras fim/end e inicio/start

- Retorno do Heyvid sobre a 2.223.0 (22/12/2026): "agora ficou essa merda sem preview com um monte de cota maluca piscando nas estacas, quero poder escrever palavras chave, como fim ou end".
- Previa: a previa ao vivo do grip (planta e barra) pulava movimentos que vinham a menos de 40 ms do anterior; com os campos redesenhando o jig a cada tecla, ela ficava parada longe do cursor. Agora so pula quando o valor nao muda (fica sempre no ultimo ponto). Tempo acima de 10 ms vai para o log.
- Cota piscando: a cota da extensao (da outra ponta ate o cursor, as vezes 170 m) nao e mais desenhada quando os campos estao na tela; a extensao fica so no campo.
- Palavras-chave: `fim`, `final`, `end` = ponta final da faixa; `inicio`, `ini`, `start` = ponta inicial; no campo e na linha de comando (opcoes Inicio/Fim no prompt; os sinonimos ficam escondidos). Sem diferenca de maiuscula/acento. No campo junto ao cursor as letras que formam essas palavras vao para o campo Estaca (o AutoCAD leria "end" como osnap Endpoint); "e" + Enter continua sendo a opcao Estaca. Conferido por script na copia da Boa Ventura: fim/final -> 19+07,13 (ponta final), inicio/start -> 0+00,00. Nao visto na tela.

## 2.224.0 - PAVIMENTO v0.36.0: estaca nas pontas das barras do diagrama linear; sai a band "Estacas dos trechos"

Pedido do Heyvid em 22/12/2026 (print do diagrama na prancha, seta na divisa de duas barras): "podia inserir as estacas aqui tambem no diagrama, sem aquela band extra, serve de nada".

- A estaca onde cada trecho comeca e acaba e escrita na propria linha da faixa, na folga acima da barra (uma so na divisa de dois trechos; estacas coladas: so a primeira; nas pontas do diagrama o texto fica dentro da moldura). Layer DL_ESTACAS, Text style PAV-DIAGRAMA.
- Ligado por padrao, inclusive nos diagramas ja desenhados (ganham as estacas no proximo redesenho). Desliga em Propriedades do diagrama > Station labels.
- A band "Estacas dos trechos" da 2.222.0 foi retirada (quem a ligou deixa de ve-la).
- 95 testes. So compilado na nuvem; conferencia no notebook.

## 2.223.0 - PAVIMENTO v0.35.0: campos Estaca, Extensao e Delta junto ao cursor (Dynamic Input)

- Pedido do Heyvid (22/12/2026): "aqui no dinamic input so aparece coordenadas, nao aparece opcao pra lancar a estaca (final ou inicio, a depender do grip) e nem a opcao de lancar Delta ou distancia absoluta".
- Causa: no Civil dele (13.8, .NET 10) a cota dinamica do jig nao aparece; o Dynamic Input mostrava so o Pointer input (X | Y). O log das 12:56 mostrava o pedido funcionando, sem valor vindo do campo.
- Agora o plugin desenha os proprios campos junto ao cursor, no proprio jig (sem janela: uma janela flutuante travava o cursor do AutoCAD no teste): Estaca inicial/final (conforme a ponta ou o grip), Extensao (da outra ponta) e Delta (no arraste de grip, da posicao atual). Tab troca, Enter aplica, Esc cancela; digitos, virgula, ponto, + e m vao para o campo; letras seguem para a linha de comando. O Pointer input (X | Y) sai enquanto os campos estao na tela e volta no fim.
- Visto na tela (2o Civil, copia da Boa Ventura SL15 GEO): criar trecho, Extensao 10 -> 11+16,66 a 12+06,66; grip da ponta mostra Estaca final, Extensao e Delta, Delta -5 -> 12+03,00; Tab muda o campo ativo; Esc cancela sem criar. Campos abaixo da dica do cursor.

## 2.222.1 - PAVIMENTO v0.34.1: diagrama linear conferido; grip de altura com band de Height proprio; Propriedades no botao direito

- Conferido em copia do VR742 (bancada): diagrama ja existente nao e redesenhado ao gravar sem mudanca (2o gravar: nada, 7 ms); forcado sai com as mesmas 671 entidades, textos no Text style PAV-DIAGRAMA; band Faixa 1 escondida, Faixa 2 e 3 trocadas, Height 12 na Faixa 2, Estacas dos trechos (31 textos girados), regua Bottom desligada, Major interval 5, Bar label so Solucao, Title vazio: 484 entidades, redesenho 18 a 85 ms; salvar e reabrir mantem tudo (lista das bands no JSON) e nao redesenha.
- Grip de altura da moldura: so as linhas na altura padrao acompanham o arraste (antes dividia por todas, e a band com Height proprio fazia a borda de baixo nao seguir o cursor). Arraste de 20: altura total +19,8.
- Botao direito numa barra do diagrama ou hachura de trecho: "Propriedades do diagrama..." abre a janela das bands (C3DPAVDIAGRAMA Propriedades), sem precisar da linha de comando.

## 2.222.0 - PAVIMENTO v0.34.0: diagrama linear do DWG com bands editaveis (janela de propriedades)

Pedido do Heyvid em 22/12/2026, com print de um Profile View: "podemos melhorar o diagrama linear inserido em planta, se baseando nessas bands desse perfil, ele precisa ser mais editavel".

- `C3DPAVDIAGRAMA` > **Propriedades**: janela no molde da aba Bands do Profile View Properties. Lista das bands (uma por faixa, a das areas e a nova "Estacas dos trechos") com caixa de visivel, Title, Height proprio e setas para a ordem; mais Title do diagrama, Text height, Band height, Horizontal scale, Major interval da regua (0 = automatico), regua Top/Bottom e o que o texto das barras mostra (Solucao, Extensao, Area). Com o diagrama ja desenhado, Aplicar redesenha no lugar; U desfaz.
- Band nova **Estacas dos trechos** (desligada por padrao): escreve de pe a estaca onde cada trecho comeca e acaba, como as bands de dados do perfil.
- Todos os textos do diagrama passam a usar o Text style **PAV-DIAGRAMA** (criado em Arial na primeira vez, nunca sobrescrito): editar o estilo no STYLE muda o diagrama. Diagrama antigo pega o estilo no proximo redesenho.
- Sem mexer na janela, o diagrama sai igual ao de antes (mesmas contas e mesmo resumo). Linha nova da via (faixa criada depois) entra no fim da lista, visivel.
- `Calc/DiagramaLinear`: `LinhaOpcao`, `LinhasPadrao`, `Resolver`, alturas por linha (`Y(i, f)`), texto girado. 95 testes.
- So compilado na nuvem; build, foto da janela e conferencia no notebook.

## 2.221.0 - PAVIMENTO v0.33.0: Prolongar faixas interativo (clique na faixa, previa ao vivo, clique nas areas)

- Pedido do Heyvid (22/12/2026, fim da Boa Ventura SL15 GEO): "essa nao prolongou, e o comando precisa me pedir qual faixa quero prolongar, inclusive com o preview in live".
- `C3DPAVPROLONGAR` agora pergunta: "Clique na faixa a prolongar [Todas]". Com o cursor sobre uma faixa aparece preenchido o que ela ganharia (areas encostadas na ponta dela e do lado sem meio-fio) e os m2 na dica. Depois do clique: clique nas areas que entram (marca/desmarca, com destaque e m2 sob o cursor; Limpar desmarca), Enter aplica num comando so (U desfaz). Area com meio-fio entre ela e a faixa (boca de rua, A3 e A4 da Boa Ventura em 6+10) so entra se clicada.
- Na ponta: as linhas da faixa seguem pela paralela ate o fim da area, cada uma do ponto em que acaba (`Calc/ProlongarFaixas.Candidatas`); os raios entram so do lado da faixa (o do outro lado e da faixa vizinha).
- Todas: a lista automatica de antes, com confirmacao. Correcao: a ponta da via anda pelo meio de cada faixa (antes andava junto do meio-fio e saia do pavimento quando ele afina, por isso o fim da Boa Ventura dava "Nada a prolongar") e para onde comeca a rua que cruza.
- Bancada (copias): Boa Ventura GEO fim A5 -> Faixa 1 +45,0 m2 (12+08,00 a 12+17,11), U volta 1652,7 m2; Boa Ventura PAV inicio +63,8 m2 e fim +45,0 m2; SL13, SL21 iguais a 2.220.0; SL11 fim F1 +96,1 m2. Candidatas de todas as faixas calculadas uma vez ao abrir (SL13, 10 faixas: 0,63 s; Boa Ventura 23 ms); a previa ao passar o cursor so le o que ja esta pronto.

## 2.220.0 - PAVIMENTO v0.32.0: Prolongar faixas (baia, linha de fora que acaba antes e pontas da via)

- Pedido do Heyvid (22/12/2026): "alguma forma de extend nas faixas, para evitar classificacao de regioes que sao faixas, como areas"; escolheu "Baia inteira vira Faixa 9" (SL13) e pediu a embocadura toda na faixa no inicio da Boa Ventura.
- Comando novo `C3DPAVPROLONGAR` (botao Prolongar faixas no painel). Nada muda sozinho: lista o que muda (faixa, area, m2), pede confirmacao (Aplicar/Cancelar, padrao Cancelar) e faz tudo num comando so; U desfaz.
- Tres casos (`Calc/ProlongarFaixas.cs`): faixa cuja linha de fora (meio-fio) acaba antes e a divisa de dentro continua segue pela paralela ao eixo (SL13 fim da obra F1 e F4, SL21 inicio da F4); baia encostada numa faixa adicional pela divisa, sem meio-fio entre elas, passa a ser da faixa (SL13 A16 -> F9); ponta da via (embocadura entre o comeco ou o fim das faixas e o fim do pavimento): as linhas seguem ate o fim do pavimento e as faixas de fora levam os raios de esquina (sobra ate 15 m na transversal e 30 m de comprimento; rua que cruza fica area).
- As linhas novas vao para o layer `PAV-DIVISA` (como a divisa manual). Numeros das faixas ficam; areas sao renumeradas; trecho lancado numa area que vira faixa passa para a faixa com as mesmas estacas.
- Ficam de fora: tira por fora do meio-fio, boca de rua lateral, retorno, ciclovia e area por fora do bordo encostada numa faixa principal (A2 do SL21, para C3DPAVUNIR).
- Divisa manual emenda na linha que ja existe sem vao: o corte da divisa automatica perto da manual agora e no ponto exato (antes ia ao metro inteiro seguinte e sobrava 1 m sem linha).
- Depois de U/REDO, se as linhas `PAV-DIVISA`/`PAV-BORDO` mudaram, o desenho e relido (antes a divisa desfeita continuava valendo ate Ler o desenho).
- Conferido em copias: SL13 F1 +245,9 m2, F4 +246,8 m2, A16 (656,3 m2) -> F9 com o trecho dela; SL21 F4 ate 0+03,46 +190,2 m2, A2 intacta; Boa Ventura inicio 0+04,73 a 0+13,25 +63,8 m2 na Faixa 1; SL11 fim da via F1 +105,4 m2 (a rua que cruza fica area); U volta tudo. Testes novos em `ProlongarTests`.

## 2.219.0 - PAVIMENTO v0.31.0: Dynamic Input de estaca e extensao ao criar e editar trechos (planta e diagrama)

- Pedido do Heyvid (22/12/2026): clicar num ponto e entrar com a estaca final ou a extensao, ao criar o trecho e na edicao, em planta e no diagrama.
- Pedido unico de estaca (`PavimentoEntradaEstaca.cs`, DrawJig): depois do primeiro ponto aparece a cota da extensao com o campo do Dynamic Input (editavel); digitar no campo fixa a extensao. Estaca digitada na linha de comando (`33+18,87`, `555,40m`, soma) e a estaca; a opcao Estaca pede so a estaca.
- Com o Dynamic Input desligado tudo vale pela linha de comando: numero puro = extensao (o AutoCAD trata como distancia direta a partir do ponto base, que o plugin poe no LASTPOINT).
- Usado no fim do C3DPAVTRECHO (faixa e area), em Estaca inicial/final e Dividir (botao direito no diagrama) e no arraste dos grips da barra e da planta: ponta = extensao do trecho (a outra ponta fica), mover = deslocamento. As regras de arraste continuam (limite nas pontas da faixa, vizinho encolhe), um U por operacao.
- Tempo por movimento do cursor (estaca + cota): media 0,006 ms no VR742 e 0,003 ms no SL21 (pior 2 ms).

## 2.218.2 - PAVIMENTO v0.30.2: ponta torta de milimetros nao da mais cota diagonal no PED

- Causa real da cota diagonal do print (SL13, baia): a ponta da regiao fica torta de poucos milimetros (contorno arredondado ao mm, bordo da baia). A secao da ponta era tirada 1 mm para dentro e pegava so parte da largura, entao a ultima cota ia do bordo externo a um ponto no meio da ponta (e a da largura saia curta). Agora, nas pontas, a secao tambem e tirada 1 cm e 5 cm para dentro e vale a mais larga.
- Teste novo (PlacasTests.PontaTortaDeMilimetrosNaoDaCotaDiagonal): ponta torta de 3 mm dava cota de 5,39 m na diagonal; agora 4 cotas de 5,00 no bordo e largura 3,00. PED em faixa do SL13 sem mudanca (65 cotas iguais).

## 2.218.1 - PAVIMENTO v0.30.1: cotas das placas do PED em area recortada (baia)

- Print do Heyvid (22/12/2026, SL13, PED na baia de onibus): a ultima cota das placas saia na diagonal, de um canto a outro da placa. Em regiao recortada (baia, area com chanfro) o corte transversal vem em mais de um pedaco e a cota pegava a ponta do ultimo pedaco, que nem sempre e a de fora. Agora as cotas (e a da largura) usam o ponto mais de fora (e o mais de dentro) da secao pela distancia ao eixo, e cota que nao corre ao longo do bordo (mais que o dobro da placa) nao e desenhada.
- PED em faixa nao muda: as cotas das 13 placas de faixa do SL13 sairam iguais as de antes.
- O quadro cinza N 7789032,974 / E 602492,969 do print nao e cota: e a dica de coordenada do Civil ao pousar o cursor num grip.

## 2.218.0 - PAVIMENTO v0.30.0: legenda das solucoes tambem no layout (paper space)

Pedido do Heyvid em 22/12/2026: "as legendas, tem que dar de inserir no layout tambem, e ficar dinamicas la da mesma maneira".

- `C3DPAVLEGENDA` rodado com um layout aberto (no paper space) insere a legenda nesse layout. Cada layout pode ter a sua, alem da do Model; todas sao refeitas juntas quando as solucoes em uso mudam, e cada uma segue o retangulo de fora quando e movida.
- No layout o Text height padrao e 2,5 (unidades do papel). A amostra da hachura usa a Scale da solucao multiplicada pela escala da maior viewport da prancha, para ficar com a aparencia que a hachura tem na planta; se a escala da viewport mudar, a legenda e refeita.
- Apagar (opcao do comando) vale so para a legenda do espaco corrente. Apagar o retangulo de fora, ou o layout, faz aquela legenda deixar de existir. `C3DPAVZERAR` Tudo apaga todas.
- Layout copiado (Move or Copy) leva uma copia parada da legenda: rode o comando no layout novo para ela passar a ser atualizada.
- So compilado na nuvem; build e conferencia no notebook.

## 2.217.0 - PAVIMENTO v0.29.0: Dimension style proprio das cotas das placas (PAV-COTAS)

Pedido do Heyvid em 22/12/2026: "as cotas podem ter um estilo proprio tambem, ai eu edito o estilo e elas ja ajustam automaticamente".

- As cotas das placas do PED usam o Dimension style `PAV-COTAS` e nao levam mais nenhum ajuste proprio (antes cada cota sobrescrevia texto, seta, afastamentos e casas por cima do estilo corrente). Editar o estilo no DIMSTYLE muda todas.
- Text style `PAV-COTAS` (Arial) para o texto das cotas e para as etiquetas de junta (II, IV, V), que tambem acompanham a altura de texto do Dimension style.
- Os dois estilos sao criados so quando nao existem, com as medidas de antes para a altura de texto da Config, e nunca mais sao mexidos pelo plugin. A altura da Config passa a valer so na criacao do estilo.
- Cotas ja desenhadas passam para o estilo quando o trecho e redesenhado ("Redesenhar hachuras").
- So compilado na nuvem; build e conferencia no notebook.

## 2.216.0 - PAVIMENTO v0.28.0: janela para escolher o Hatch pattern pela amostra

- Pedido do Heyvid (22/12/2026): botao `...` ao lado do Hatch pattern na janela da solucao abre a escolha no jeito da Hatch Pattern Palette: abas All, ANSI, ISO, Other Predefined e Custom, amostra desenhada de cada pattern, Search pelo nome e pela descricao, duplo clique escolhe e a descricao do marcado aparece no rodape.
- A lista vem dos arquivos de verdade: acad.pat ou acadiso.pat conforme o MEASUREMENT do desenho, e Custom com os .pat das pastas de Support (um pattern por arquivo, de mesmo nome). Leitor de .pat em Calc (LeitorPat, com testes; aceita ANSI, UTF-8 e UTF-16). Leitura em cache: 13 ms na primeira vez, 2 ms depois; janela aberta em ~0,2 s com 61 amostras.
- Hachuras da planta, do diagrama linear e da legenda aplicam o pattern com o tipo certo (PreDefined ou CustomDefined); nome que nao existe vira SOLID com aviso no log.

## 2.215.0 - PAVIMENTO v0.27.0: cores padrao das solucoes em True Color (RGB)

Pedido do Heyvid em 22/12/2026: "padrao das cores dos diagramas ja em rgb".

- As solucoes padrao (A, B, Tipo 1, Tipo 2, D, PED, Implantacao) nascem com cor True Color, com o mesmo tom do indice que tinham. Vale para o layer, a hachura, a barra do diagrama linear e a legenda.
- Solucao nova pelo painel e solucao criada pela importacao da nota tambem nascem em RGB.
- Desenho que ja tem solucoes gravadas nao muda sozinho: a cor de cada uma continua como esta (troca pelo quadradinho da legenda).
- So compilado na nuvem; build e conferencia no notebook.

## 2.214.5 - LAYOUTS v1.46.5: destaque da folha com uma hachura por viewport no mapa-chave

- Pedido do Heyvid (21/12/2026, prancha 05/05): o destaque da folha da prancha juntava todas as regioes dela (uma por viewport) como lacos de uma hachura so, e onde duas regioes se sobrepunham a regra par/impar do AutoCAD abria um vazio. Agora cada regiao ganha a sua hachura (mesma layer MAPA_CHAVE_DESTAQUE, cor, padrao, escala, angulo, fundo e transparency, com o mesmo corte pela mascara), no mesmo grupo do mapa. A previa da janela faz igual (um destaque por regiao).
- "Copiar de um mapa-chave"/estilo copiado continuam lendo o destaque pela primeira hachura da layer MAPA_CHAVE_DESTAQUE.
## 2.214.4 - LAYOUTS v1.46.4: janela do mapa-chave nao cai mais ao abrir/redimensionar

- A janela do mapa-chave da 2.214.3 caia com NullReferenceException em KeyMapForm.AjustarColunas (Resize da lista de layers): o Windows dispara o Resize tambem enquanto cria ou recria a lista (mudanca de tamanho, de DPI ou de monitor), com linhas ainda nulas, e a 2.214.3 passou a percorrer as linhas nesse momento para medir a coluna Base. Agora a lista e percorrida sem as linhas nulas, o ajuste das colunas nao roda enquanto a lista e recriada e, se algo falhar ali, so fica um aviso no log (a janela continua).
- Testado fora do Civil abrindo a janela de verdade (.NET 10, lista com 300 layers, Separar por base ligado e desligado, 30 trocas de tamanho e recriacoes da lista): a 2.214.3 caia, a 2.214.4 passa.
## 2.214.3 - LAYOUTS v1.46.3: "Separar por base" em coluna, marcar a base toda e Draw order por base no mapa-chave

- Pedidos do Heyvid (21/12/2026, janela C3DMAPACHAVE):
- "Separar por base" volta a ser em coluna: a lista ganha a coluna Base (xref, bloco ou corredor de onde a layer vem) e as linhas ficam juntas por base, sem as linhas de titulo em negrito da 2.212.3.
- Marcar todas as layers de uma base de uma vez: clique na celula Base de qualquer linha (marca; clicando de novo, desmarca) ou botao direito > "Marcar as layers desta base" / "Desmarcar as layers desta base".
- Draw order com "Separar por base" ligado: as setas mexem a layer dentro da base dela; com a base toda marcada, a base inteira passa pela vizinha. Bring to front e Send to back levam as marcadas para o topo ou o fim. As bases aparecem na ordem de desenho (a da layer mais na frente primeiro). A ordem gravada continua uma lista so de layers.
- Corrige o build do master: o commit 2.214.2 levou esta mudanca pela metade (metodo e caixa "BaseToda" com o mesmo nome, CS0102). A DLL 2.214.2 do Drive nao tinha isso.
## 2.214.2 - LAYOUTS v1.46.2: titulo da base marca todas as layers e Draw order com Separar por base

- Pedido do Heyvid (21/12/2026, C3DMAPACHAVE): marcar o titulo de uma base (ex. Xref CADASTRO_COMPLETO) marcava so a primeira layer. Ao marcar a primeira, o titulo era acertado de novo (ainda nao estavam todas marcadas) e desmarcava no meio do caminho. Agora o valor e guardado antes e todas as layers da base sao marcadas ou desmarcadas de uma vez (conferido abrindo a janela fora do Civil).
- Draw order com Separar por base: antes pedia para desmarcar a opcao. Agora as setas, Bring to front e Send to back valem tambem com a lista separada; marcar o titulo leva a base inteira. Os grupos aparecem na ordem de desenho (o da layer mais na frente primeiro) e as layers de cada grupo tambem.

## 2.214.1 - PAVIMENTO v0.26.1: PAV-DIVISA e PAV-BORDO congelam de fato nas viewports

- Conferido em copia do SL21 PAV (3 layouts, 12 viewports): na 2.214.0 o PAV-DIVISA nao congelava em nenhuma viewport, porque o layer criado pelo C3DPAVDIVISA ja nasce sem plotar e isso era lido como ja feito; e o New VP Freeze ficava desligado (ViewportVisibilityDefault = true e que congela em viewport nova, conferido criando viewport na copia).
- Agora o acerto e feito uma vez por layer (marca APOIO no XData do layer): Plot desligado, New VP Freeze ligado e VP Freeze em todas as viewports dos layouts. A segunda leitura nao refaz nada, e o que for descongelado a mao numa viewport fica.
- Copias: SL21 PAV com VP Freeze nas 12 viewports e na viewport nova, faixas lidas iguais (1 a 7, 15.975 m2, 36 divisas), acerto em 10 ms. Text style PAV-FAIXAS (VR742): textos antigos (fonte no texto, estilo Standard) passam para PAV-FAIXAS sem fonte propria na primeira gravacao (78 ms); estilo criado em Arial (arial.ttf); trocar fonte e Width factor no estilo vale para todos e o plugin nao sobrescreve; prefixo e U seguem certos.

## 2.214.0 - PAVIMENTO v0.26.0: Text style proprio dos textos das faixas; PAV-DIVISA sem plotar e com VP Freeze

Pedido do Heyvid em 21/12/2026: "alem de layer proprio para os textos que vao nas faixas, quero que use apenas um estilo de texto, que ai eu posso alterar a vontade com mais facilidade".

- Os textos das faixas (`C3DPAVTEXTOFAIXAS`) passam a usar o Text style `PAV-FAIXAS`, alem do layer `PAV-FAIXAS`. O texto nao leva mais a fonte Arial escrita dentro dele: mudar o Text style (fonte, Width factor, Oblique angle) muda todos de uma vez.
- O plugin cria o Text style em Arial so quando ele nao existe e nunca mais mexe nele; o que for alterado no STYLE fica.
- Textos de desenho antigo sao refeitos com o estilo na proxima gravacao do modulo. A altura continua na opcao Altura do comando. A previa no cursor usa o mesmo estilo.
- Layers de apoio `PAV-DIVISA` e `PAV-BORDO` (pedido: "pav-divisa automaticamente desligado nas viewports, non plottable tambem"): nao plotam, ficam com VP Freeze em todas as viewports das pranchas e ja nascem congelados em viewport nova. Acertado no `C3DPAVRELER` e ao desenhar a divisa manual, uma vez por layer; depois disso o que for descongelado a mao numa viewport fica.
- So compilado na nuvem; build e conferencia no notebook.

## 2.213.2 - PAVIMENTO v0.25.3: clique na marca do grip e sempre do grip

- Pedido do Heyvid (21/12/2026): os grips do Pavimento tem de ter prioridade na selecao sobre qualquer objeto. O clique na marca as vezes pegava a linha, o xref ou o Corridor que passa por baixo, porque so valia o clique dentro da caixa do grip do AutoCAD, menor que a marca.
- Agora, sem comando ativo, o clique em qualquer ponto da marca (barra do diagrama linear, moldura do diagrama ou hachura do trecho em planta) e do grip, seja o que for que esteja embaixo: o arraste e feito pelo plugin, com a mesma previa ao vivo (planta e barra) e num comando so (um U desfaz). Clique e clique, como nos grips do AutoCAD, ou apertar, arrastar e soltar. Shift ou Ctrl seguem para o AutoCAD.
- Copia do VR742: ponta da barra, mover em planta, losango da divisa em planta e na barra, mover e escala da moldura conferidos; U desfaz. O clique com o mouse na tela nao foi visto (o Civil do Heyvid estava em uso).

## 2.213.1 - LAYOUTS v1.46.1: corrige "Aplicar nas pranchas" do mapa-chave depois de mexer no Draw order

- "Aplicar nas pranchas" falhava com "Unable to cast object of type 'System.String' to type 'System.Byte[]'" depois de usar as setas de Draw order: a ordem das layers era gravada no desenho com o codigo DXF 310, que e de dados binarios, e o AutoCAD recusava o texto. Agora usa um codigo de texto. Nada chegou a ser gravado com o codigo errado, entao a config do desenho continua como estava.

## 2.213.0 - LAYOUTS v1.46.0: transparency por layer de xref, lineweight dos textos no Override e Draw order das layers no mapa-chave

- Pedidos do Heyvid (21/12/2026, janela C3DMAPACHAVE):
- Transparency (e cor e lineweight) por layer so pegava nas layers deste desenho: a lista da janela mostra as layers como estao na base ("CADASTRO_COMPLETO|TOP_MURO", do xref), mas dentro do bloco do mapa o objeto copiado vai para uma layer deste desenho (a de mesmo nome sem o prefixo do xref ou a MAPA_CHAVE_BASE), entao o nome nao batia e a escolha era ignorada; so mudando a layer MAPA_CHAVE_BASE no Layer manager aparecia. Agora o plugin guarda a layer de origem de cada objeto do bloco e aplica a transparency, a cor e o lineweight escolhidos por ela, direto no objeto.
- "Override with current settings" e "Copiar de um mapa-chave" leem tambem o lineweight dos numeros das folhas (o mais comum), do titulo e da north arrow, e "Aplicar nas pranchas" desenha com ele em todas.
- Draw order das layers: botoes ▲, ▼, Bring to front e Send to back abaixo da lista de layers mudam a ordem das layers marcadas. A lista mostra a ordem de desenho (a de cima fica na frente; sem escolha, a ordem do Model); a previa e o bloco do mapa seguem a mesma ordem. Com "Separar por base" ligado, desligue para mudar a ordem.
- Log: linhas INFO no draw order (janela e montagem do bloco) e o lineweight lido no Override/Copiar.
## 2.212.4 - PAVIMENTO v0.25.2: pistas presas em offset baseline (SL21 com o GEO aberto)

- O Heyvid viu (21/12/2026, SL21 Tereza Cristina) as faixas 3 e 4 sumirem do outro lado do canteiro, "como se nao existisse pavimento ali". O Corridor estava certo. Na Region SECAO_COMPLETA as subassemblies estao presas em offset baselines (LADO_BH, CONTAGEM): no Corridor nativo (GEO, ou PAV com o GEO aberto no mesmo Civil) a estaca e o afastamento dos pontos sao os do offset baseline, e o leitor convertia pela baseline principal. As pistas iam parar no eixo, umas sobre as outras.
- Agora o leitor ve em que offset baseline cada subassembly esta presa e confere, pela origem dela, se os pontos vem nesse offset baseline ou ja na baseline (data shortcut sozinho), e converte pelo certo. A decisao e feita uma vez por Region (leitura do SL21 em 8,4 s, como antes).
- Copias: GEO do SL21 lido direto de 12.101 para 16.270 m2, com as pistas de 4 a 10 m do eixo; PAV do SL21 sozinho igual (15.975 m2, faixas 1 a 4). VR742 (49.750 m2) e SL11 (20.821 m2) iguais; testes 85 de 85. Nao simulado: PAV com o GEO aberto na mesma sessao (o accoreconsole abre um desenho so).

## 2.212.3 - LAYOUTS v1.45.3: giro dos numeros das folhas, Separar por base e Transparency no mapa-chave

- Pedidos do Heyvid (21/12/2026, janela C3DMAPACHAVE):
- Giro dos numeros das folhas: girar um numero na prancha e usar "Override with current settings" ou "Copiar de um mapa-chave" agora guarda o giro dele (alem da posicao e da altura). "Aplicar nas pranchas" leva o giro para todas; a previa mostra o numero girado; "Posicoes padrao" volta tambem o giro ao automatico. Antes so a altura era copiada e o giro voltava ao automatico.
- "Separar por base" parecia nao fazer nada: a lista usava os grupos do ListView do Windows, que dentro do AutoCAD nao aparecem (a janela roda sem visual styles). Agora cada objeto da base vira uma linha de titulo em negrito, com as layers dele embaixo; marcar o titulo marca as layers dele. Layers de xref (inclusive dentro de um bloco) ficam no grupo do xref.
- Transparency: a previa mostrava as areas (hachuras) sempre meio transparentes e a prancha opacas, entao o % nao batia. Agora a previa usa a mesma transparencia da prancha: a escolhida para a layer ou a original do objeto/layer. Ao clicar numa layer o campo de % mostra a dela; 0 % deixa a layer opaca de proposito (antes 0 apagava a escolha sem avisar); "Originais" volta a original. A coluna mostra o % escolhido.
- Log: linhas INFO em "Separar por base" (grupos), Transparency (layers e %), e o desenho registra em quantos objetos a transparencia foi posta.
## 2.212.2 - LAYOUTS v1.45.2: "Copiar de um mapa-chave" na previa

- Pedido do Heyvid (21/12/2026): na janela de previa do mapa-chave (C3DMAPACHAVE), botao "Copiar de um mapa-chave" (secao Posicao). A janela fecha, pede um clique em qualquer parte do mapa-chave de uma prancha (base, numero, titulo, north arrow) e volta com as settings dele na previa: posicao e altura dos numeros das folhas, posicao do titulo e da north arrow e rotacao (a mesma leitura do Override with current settings, mas do mapa clicado).
- Nada muda no desenho ate "Aplicar nas pranchas" (confirmacao; U desfaz). Se o layout estiver com uma viewport ativa, o clique vai para o papel.
- O Copiar deixa uma linha no log com o que foi lido (o Override ja deixava), para diagnostico.

## 2.212.1 - LAYOUTS v1.45.1: pranchas iguais a previa do mapa-chave

- O Heyvid viu (21/12/2026, SL15 PAV) que o mapa nas pranchas saia diferente da previa da janela, e a previa e a certa. Causa (log do notebook): o mapa da "01" tinha sido copiado ("Copiar do layout atual"), salvo como estilo e aplicado em 4 pranchas. Essas 4 desenhavam o mapa copiado guardado (molde) e nao seguiam a previa.
- Agora "Aplicar nas pranchas", na janela, faz todas as pranchas seguirem a previa: as que tinham aparencia propria ou mapa copiado passam a usar a da janela (a confirmacao diz quantas). O lugar proprio de cada prancha continua. U desfaz.
- A previa nunca usa o mapa copiado: mostra sempre o mapa gerado, com os numeros das folhas.

## 2.212.0 - LAYOUTS v1.45.0: "Override with current settings" na previa do mapa-chave

- Pedido do Heyvid (21/12/2026): na janela de previa do mapa-chave (C3DMAPACHAVE), botao "Override with current settings", como o do VP overrides. Ele le o mapa-chave do layout aberto como foi editado a mao e leva para a previa:
  - posicao de cada numero de folha (o que esta fora da posicao automatica fica guardado; o que esta nela volta ao automatico);
  - altura dos numeros das folhas (mediana da altura atual sobre a automatica, vira o fator de texto);
  - posicao do titulo MAPA CHAVE e da north arrow (fracao do lugar do mapa);
  - rotacao da base.
- Nada muda no desenho ate "Aplicar nas pranchas", que leva isso para todas as pranchas, inclusive as de aparencia propria (confirmacao antes; U desfaz).
- Mapa de layout com molde (mapa copiado com "Copiar do layout atual") nao tem numeros automaticos: o aviso diz isso.

## 2.211.1 - PAVIMENTO v0.25.1: painel e Alargamento rapidos no SL15

- O painel levava 22 a 27 s para reler o SL15 depois de montar as faixas (log do Civil do Heyvid, 21/12/2026). A causa era o Alargamento das areas a parte: cada um cortava a regiao com o cadastro da via toda (1.316 linhas de bordo existente e 2.001 de sarjeta) e fechava os vaos com todas as faixas juntas.
- Agora o corte de 6 mm, a banda da sarjeta e o fechamento de vao usam so as linhas e as faixas em volta da area (folga de 1 m). Na copia do SL15, as regioes dos 76 trechos (20 de Alargamento): de 21,4 s para 2,2 s. Areas iguais (a maior diferenca, 0,003 m2, e arredondamento).
- Conferido tambem o arraste da 2.210.0 numa copia do VR742: vizinho encolhe, coberto sai, mover, Estaca inicial e final digitadas; um U desfaz tudo; previa ~1 ms, soltar 25 a 40 ms. VR742 e SL11 iguais; testes 85 de 85.

## 2.211.0 - PAVIMENTO v0.25.0: ciclovia fora da numeracao das faixas

- A pedido do Heyvid (21/12/2026), a ciclovia do meio da Tereza Cristina fica fora da numeracao: volta a ser area a parte (A3, 1.635 m2), que recebe solucao como as outras areas. Regra: a tira entre dois bordos coberta so em parte pelo pavimento do Corridor nao e faixa. A opcao CoberturaFaixaParcial (desligada) ainda deixa numera-la.
- Conferido na copia do SL21: faixas 1 e 2 de um lado do canteiro, 3 e 4 do outro, ciclovia como area; trecho lancado na area (inteira e entre estacas), textos das faixas (40) e diagrama certos. VR742 e SL11 iguais; testes 85 de 85.

## 2.210.0 - PAVIMENTO v0.24.0: o trecho arrastado toma o lugar do vizinho

Pedido do Heyvid em 21/12/2026: o trecho "poderia ser movido para o lado e automaticamente tomar o lugar da onde estava outra solucao", porque com o diagrama todo preenchido o grip nao servia para nada (o trecho parava no vizinho).

- Grips de inicio, fim e mover (no diagrama linear e na hachura em planta): o trecho so para na ponta da faixa. Ao crescer ou ao ser movido ele avanca sobre os trechos da mesma faixa e limite, que encolhem na mesma medida. Vizinho coberto inteiro e apagado, com aviso na linha de comando.
- Ao mover, o vizinho que estava encostado atras estica e continua encostado: a faixa segue toda preenchida, so a divisa anda. Vizinho que nao estava encostado so muda quando e alcancado. Trecho que ja se sobrepunha fica como esta.
- "Estaca inicial..." e "Estaca final..." do botao direito seguem a mesma regra. "Estender ate o vizinho" e o losango da divisa nao mudaram.
- A previa em planta durante o arraste mostra tambem os vizinhos que encolhem. Um U desfaz tudo, inclusive o vizinho apagado.
- Regra em `Calc/ArrasteTrecho.cs`, com 8 testes novos (85 no total). So compilado na nuvem; build, conferencia e tempos no notebook.

## 2.209.0 - PAVIMENTO v0.23.0: bordos das offset baselines, ciclovia como faixa e divisa manual (C3DPAVDIVISA)

- Tereza Cristina (SL21, 21/12/2026): o canteiro central e a ciclovia vem de offset baselines do Corridor, e o leitor so lia as Feature lines da baseline principal. Sem o meio-fio do meio, as duas pistas viravam uma faixa so de 8,7 m. Agora as Feature lines de bordo das offset baselines tambem entram.
- Tira entre dois bordos coberta so em parte pelo pavimento (ciclovia de 2,4 m junto do canteiro) conta como faixa quando o pavimento dela tem a largura de uma faixa (2 m ou mais) e quase todo numa peca so (opcao CoberturaFaixaParcial). A hachura fica so no pavimento.
- Divisa manual: `C3DPAVDIVISA` (botao na aba Faixas) desenha por cliques, com o trecho seguinte no cursor, uma polyline no layer `PAV-DIVISA` (divide sempre, mesmo curta, e tira a divisa automatica a menos de 0,6 m) ou, pela opcao Bordo, no `PAV-BORDO` (vale como bordo). Os dois layers do proprio desenho sao lidos sempre, sem Configuracao. Voltar tira o ultimo ponto; relê as faixas no fim; apagar a linha desfaz.
- Conferido na copia do SL21: de 4 faixas com uma de 8,7 m para 5 a 6 faixas no trecho (2 de cada lado do canteiro e a ciclovia). VR742 e SL11 iguais; testes 77 de 77 (3 novos). C3DPAVZERAR (2.208.0) conferido: Configuracao e Tudo limpam e U volta tudo.

## 2.208.0 - PAVIMENTO v0.22.0: C3DPAVZERAR, para DWG copiado de outro viario

Pedido do Heyvid em 21/12/2026: "no plugin ta aparecendo alinhamento de dwg antigo ainda, precisa de algo pra resetar geral".

- Causa: os dados do modulo ficam gravados no proprio DWG. Um desenho feito a partir da copia de outro viario herda o Corridor, o Alignment, os layers, os trechos e a numeracao das faixas do desenho de origem.
- `C3DPAVZERAR` (botao "Zerar dados do desenho" no painel, ao lado de Ler Corridor e XREFs). Opcao Configuracao: Corridor, Alignment, codes e layers voltam ao padrao e o desenho e lido de novo do zero; trechos e hachuras ficam. Opcao Tudo: apaga tambem os trechos com as hachuras e os solidos, o diagrama linear, os textos das faixas, a legenda, a numeracao das faixas e as unioes de area. As solucoes (nome, cor, camadas), o layer e a Transparency das hachuras ficam. Mostra o que esta gravado, pede confirmacao (padrao Nao) e um U desfaz. Depois sugere o Corridor e o Alignment unicos do desenho e abre a Configuracao.
- So compilado na nuvem; nada rodou no Civil.

## 2.207.0 - PAVIMENTO v0.21.0: pavimento sem Corridor, pela area entre as polylines de bordo

Segunda parte do pedido do Heyvid de 21/12/2026 (cartao: "As duas formas").

- Configuracao sem nenhum Corridor marcado e com layer em "Bordo do pavimento": o pavimento passa a ser a area entre as polylines de bordo (do desenho ou de xref), com as estacas pelo Alignment. O resto do modulo funciona igual: faixas pelas divisas, trechos, hachuras, diagrama, textos, legenda.
- Como o plugin decide o que e pavimento, a cada metro de via: os bordos que passam ali dividem a secao em intervalos; e pavimento o intervalo que tem linha de divisa de faixa dentro e, se nenhum tiver, o que contem o eixo. Canteiro central (entre dois bordos, sem sinalizacao) e a quadra vizinha (meio-fio de outra rua no mesmo layer) ficam de fora. As duas faces do meio-fio (linhas a menos de 0,60 m) contam como uma, a de dentro. Boca de rua: o bordo atravessa direto, como com Corridor.
- Com Corridor marcado nada muda (as polylines so completam o bordo, como na 2.206.0).
- Sem Corridor, os solidos das camadas e o IFC continuam pedindo a TIN Surface do topo; a Implantacao na via toda usa a area entre os bordos (nao conferida nesse caso).
- So compilado na nuvem (0 erros, 74 testes, 4 novos com geometria sintetica); nada rodou no Civil.

## 2.206.0 - PAVIMENTO v0.20.0: bordo do pavimento por polyline, do desenho ou de xref

- Configuracao ganha a linha "Bordo do pavimento" (Lista... e Selecionar, como as outras; C3DPAVLAYER opcao Bordo): as polylines, lines e arcs desses layers, no proprio desenho ou dentro dos xrefs, valem como as Feature lines de bordo do Corridor e completam onde elas faltam. Entram so os pedacos ao longo da via, entao a polyline pode dobrar a esquina. Pedido do Heyvid em 21/12/2026.
- Sem layer escolhido nada muda (VR742 e KM02 iguais; testes 70 de 70, 1 novo). Conferido no SL11 com o meio-fio do cadastro (TOP_MF-EXISTENTE, 1325 polylines da cidade inteira): as faixas junto do meio-fio aparecem; leitura 1,3 s e montagem 1,4 s.
- Proxima parte: pavimento so com polylines, sem Corridor.

## 2.205.2 - PAVIMENTO v0.19.2: opcao Apagar atende pelo A

- C3DPAVDIAGRAMA, C3DPAVTEXTOFAIXAS e C3DPAVLEGENDA: Altura e Apagar (e Areas e Apagar) tinham o mesmo atalho "A", que caia sempre em Altura/Areas, e nao dava para apagar digitando (teste do Heyvid em 21/12/2026). Agora A = Apagar, L = aLtura, R = aReas e TR = TRacking (Texto continua T). Conferido rodando os tres comandos por script.

## 2.205.1 - PAVIMENTO v0.19.1: bordo desenhado por quarteirao vira bordo da via

- No SL11 (Sinfronio) cada Feature line de bordo (Flange) e um quarteirao: corre ao longo da via e dobra as duas esquinas para dentro das ruas laterais. A linha inteira era descartada (fracao longitudinal abaixo de 90%), nao sobrava bordo nenhum e as faixas junto do meio-fio nao existiam: so 2 a 3 faixas do meio. Agora o pedaco ao longo da via volta como bordo quando corre no limite do pavimento do Corridor, so no lado da via em que os bordos montados cobrem menos da metade de onde ha pavimento. Onde o bordo ja e continuo (VR742, Waldyr) nada muda.
- Conferido na copia do SL11: de 3 para 15 faixas/trechos de faixa (3 faixas ate a 58+07, 4 da 60+03 a 74+10); VR742 com o mesmo resultado de antes (16 faixas, 73 itens iguais); testes 69 de 69, com 2 novos de geometria sintetica. Montagem das faixas do SL11: +0,1 s.

## 2.205.0 - PAVIMENTO v0.19.0: texto da faixa inserido por clique, com previa ao vivo

Pedido do Heyvid em 21/12/2026, depois de ver a 2.204.0: "quero inserir pontual na faixa, com o preview in live do ponto de insercao, texto sempre no sentido da faixa".

- `C3DPAVTEXTOFAIXAS` agora pede o ponto: o texto acompanha o cursor ja com a identificacao da faixa que esta embaixo dele e girado pelo sentido da faixa naquele ponto; fora das faixas nao aparece texto e o clique e recusado. Cada clique insere um texto; Enter ou Esc encerra. O texto fica exatamente no ponto clicado.
- O texto inserido por clique segue a faixa: muda com a renumeracao e com o prefixo, como os outros. Movido a mao (MOVE, grip), passa a valer no lugar novo e e girado de novo pelo sentido da faixa na proxima gravacao do modulo; se for parar em outra faixa, assume a identificacao dela. Apagado a mao, sai de vez.
- O texto em todas as faixas, um a cada tantos metros (o da 2.204.0), virou a opcao Todas do mesmo comando. Opcoes: Todas, Prefixo, Altura, Espacamento, Apagar (com confirmacao). Prefixo e Altura alterados valem na hora para os textos ja desenhados.
- So compilado na nuvem (0 erros, 67 testes); nada rodou no Civil.

## 2.204.0 - PAVIMENTO v0.18.0: texto das faixas e legenda das solucoes no DWG; prefixo na numeracao

Pedidos do Heyvid em 21/12/2026.

- `C3DPAVTEXTOFAIXAS` (botao "Texto das faixas" no painel): insere no desenho o texto que identifica cada faixa, no meio da largura e ao longo dela, um a cada 100 m (cada faixa tem pelo menos um). Opcoes na linha de comando: Prefixo, Altura, Espacamento, Apagar. MText em Arial no layer `PAV-FAIXAS`. O texto muda sozinho quando a faixa e renumerada (`C3DPAVNUMERAR`), quando o prefixo muda ou quando a geometria das faixas muda: e conferido a cada gravacao do modulo e so e refeito se algo mudou. Apagar todos os textos a mao desliga a atualizacao.
- Prefixo da numeracao das faixas (opcao Prefixo do mesmo comando): a identificacao da faixa no desenho passa a ser prefixo + numero ("FAIXA 1", "FX-1", "F1"; ponto = so o numero). Vale para o texto das faixas e para o titulo das linhas do diagrama linear no DWG, que e refeito junto. Padrao "FAIXA ". Os numeros que aparecem na hora de clicar a faixa e as listas do painel continuam so com o numero.
- `C3DPAVLEGENDA` (botao "Legenda no DWG"): desenha a legenda das solucoes que tem trecho lancado, com a amostra da hachura (no layer da solucao: cor, Hatch pattern e Transparency iguais aos da planta), o nome e a descricao; opcao Areas acrescenta a area total de cada solucao. Layer `PAV-LEGENDA`. Acompanha o projeto: solucao que ganha o primeiro trecho entra, a que fica sem trecho sai, nome, descricao e Hatch pattern alterados sao refeitos. Mover o retangulo de fora leva a legenda para o lugar novo; apagar esse retangulo desliga a legenda.
- Tempo de cada gravacao com textos e legenda vai para o C3DLOG ("textos e legenda N ms").
- So compilado na nuvem (0 erros, 67 testes); nada rodou no Civil.

## 2.203.0 - PAVIMENTO v0.17.0: cotas das placas do PED pelo eixo; estaca digitada com soma

Pedidos do Heyvid em 21/12/2026.

- Placas do pavimento rigido (PED): a cota de cada placa mostra o comprimento pelo eixo, de junta a junta em estaca (5,00 num trecho de 20 m com placa de 5 m), e nao mais o comprimento medido no bordo externo, que em curva dava 5,02 ou 5,03. A linha de cota continua por fora do bordo externo, para nao passar por cima do pavimento. O painel e a linha de comando informam o mesmo comprimento. Vale a partir do proximo Redesenhar hachuras.
- Estaca digitada (janela do trecho, linha de comando, botao direito): depois da estaca, cada + ou - a mais soma ou tira metros. 33+18,87+20 = 34+18,87; 33+18.87-5 = 33+13,87; 555,40m+20 = 575,40 m. Ponto ou virgula nos decimais. Na linha de comando, sem espacos (o espaco encerra a resposta).

## 2.202.2 - PAVIMENTO v0.16.2: linhas do trecho e contornos do diagrama sem grips

- A linha da ponta do trecho (a do Osnap) e as juntas e o contorno das placas do PED nao tem mais grips. O grip do trecho em planta fica no meio da largura, em cima do grip do meio dessa linha; com a linha selecionada junto, o arraste levava a linha (teste do Heyvid em 21/12/2026). O mesmo vale para os contornos das barras e os quadros do diagrama linear, que ficam sob os grips da barra. Tudo isso e refeito pelo plugin com o trecho; o Osnap continua.
- Conferido por script: 0 grips nas 125 linhas e 13 contornos de placa em planta e nas 104 polylines do diagrama; hachuras dos trechos com 4 ou 5 grips; linhas comuns do desenho com os grips normais; 17 ms para tudo.

## 2.202.1 - PAVIMENTO v0.16.1: ordem de desenho mantida na edicao; clique na beirada do grip

- Relato do Heyvid em tela (21/12/2026): depois de usar o grip a hachura ia para tras (draw order) e a linha que passa por baixo do grip acabava selecionada.
- A hachura reaproveitada numa edicao fica na ordem de desenho em que estava; so hachura nova e mandada para tras.
- A marca do grip ficou quase do tamanho da caixa do grip de verdade (GRIPSIZE; para grips maiores, aumente o Grip size nas opcoes do AutoCAD) e o clique na beirada da marca, fora da caixa, nao faz nada, em vez de selecionar a linha de baixo (contorno da barra, linha da ponta do trecho).

## 2.202.0 - PAVIMENTO v0.16.0: os grips do trecho tambem nas hachuras em planta

- Pedido do Heyvid em 20/12/2026 ("a mesma edicao poderia ser feita em planta?"): ao selecionar a hachura de um trecho em planta, no lugar dos grips da Hatch aparecem os do trecho, no meio da largura da faixa e virados para o eixo: triangulo no inicio e no fim, quadrado para mover e, onde dois trechos encostam, losango na divisa (muda os dois) com o triangulo de cada um um pouco para dentro. O ponto arrastado vira estaca pela projecao no eixo; valem as mesmas travas (vizinho e ponta da faixa), a previa do contorno na planta durante o arraste e um U para desfazer.
- Os grips em planta precisam do modelo montado (qualquer comando do modulo monta); sem ele valem os grips normais da hachura.
- Escrito na nuvem (0 erros, 55 testes de calculo); nao rodou no Civil antes da conferencia do notebook.

## 2.201.1 - PAVIMENTO v0.15.1: planta ao vivo sem engasgo; conferencia da 2.201.0 no notebook

- Planta ao vivo no arraste: a uniao das partes da faixa (o que mais pesava em cada passo da previa) fica guardada pelas proprias partes. Cada passo caiu de 150 ms para 7 a 9 ms (losango entre dois trechos e trecho de 332 m, VR742). O mesmo ganho vale para o redesenho: arraste no losango de 275 para 125 ms.
- Conferido por script na copia do VR742: divisa muda os dois trechos e para a 10 cm do fim do vizinho; ponta e mover param no vizinho; um U desfaz arraste, Unir e moldura; Dividir, Estender e Mover/Copiar para a faixa; moldura move, muda escala e altura; barra encostada com 5 grips nos pontos das marcas; 56 barras selecionadas: marcas 5 ms, grips 4 ms; lista de barras do clique 4 ms; overrule em Polyline 6 ms para 118 polylines.
- Sem tela ainda: clique no miolo da barra (PreTranslateMessage), menu e previa na planta aparecendo e sumindo.

## 2.201.0 - PAVIMENTO v0.15.0: edicao pelo diagrama linear: divisa entre trechos, planta ao vivo, mais botao direito, grips da moldura

Pedidos do Heyvid em 20/12/2026, depois de testar a 2.200.3 em tela.

- Grips das barras como nas regioes de um Corridor: onde dois trechos da mesma faixa e do mesmo limite encostam, um losango na divisa altera os dois ao mesmo tempo (fim de um, inicio do outro) e o triangulo de cada trecho fica logo acima, do lado do proprio trecho; na ponta livre, o triangulo fica na ponta. Os triangulos apontam para dentro do trecho. O grip de mover voltou a ser quadrado, na borda de cima da barra.
- O trecho agora para no trecho vizinho (mesma faixa e mesmo limite) e na ponta da faixa, em vez de passar por cima do vizinho.
- Planta ao vivo: durante o arraste no diagrama, o contorno do trecho (e do vizinho, no losango) aparece na planta com as estacas do momento; a barra da previa para onde o trecho vai parar.
- Cores dos grips no esquema do plugin: laranja dos icones do Pavimento com borda clara, ambar com o cursor em cima, vermelho no losango da divisa.
- Clique em qualquer ponto da barra seleciona a barra (o Civil so pega Hatch SOLID pela borda); Shift + clique tira da selecao. Sem comando ativo; clique sobre um grip segue para o grip.
- Botao direito (barra do diagrama e hachura da planta), submenu Pavimento: Estaca inicial..., Estaca final... (clique no diagrama ou na planta, ou estaca digitada), Estender (inicio ou fim ate o vizinho ou a ponta da faixa), Dividir..., Unir (ao anterior ou ao seguinte), Mover para a faixa, Copiar para a faixa, Redesenhar hachura e Novo trecho..., alem de Editar trecho, Solucao, Limite, Marcar no painel, Zoom na planta e Apagar.
- Grips na moldura do diagrama (retangulo de fora): quadrado no canto de cima move o diagrama, triangulo no lado direito muda a escala horizontal e triangulo no lado de baixo muda a altura das linhas. O diagrama e refeito ao soltar; um U desfaz.
- Escrito na nuvem (0 erros, 55 testes de calculo); nada disto rodou no Civil antes do teste do notebook.

## 2.200.3 - PAVIMENTO v0.14.3: grips vermelhos tipo Corridor e texto da barra sempre dentro da barra

- Grips das barras do diagrama linear com a aparencia dos grips de Corridor (pedido do Heyvid em 20/12/2026): triangulo vermelho em cada ponta (estaca inicial e final) e losango vermelho para mover o trecho, com borda clara, maiores que antes; com o cursor em cima, a cor de GRIPHOVER. O losango fica no meio da borda de cima da barra, fora do texto (antes o quadrado caia sobre o texto).
- Texto da barra: a largura passa a ser medida no estilo de texto do desenho (a estimativa deixava o texto de uma barra curta invadir a barra vizinha). Com a mascara, o texto fica dentro da barra com folga nas pontas; se nao couber, encurta (solucao + extensao, depois so a solucao) e, por fim, nao e escrito.

## 2.200.2 - PAVIMENTO v0.14.2: grips do diagrama visiveis, menu Pavimento e edicao rapida

- Grips das barras do diagrama linear visiveis: o Civil 2026 nao desenha GripData de programa numa Hatch (nem o grip padrao; os grips nativos da hachura aparecem), entao as setas das pontas e o quadrado do meio sao desenhados por cima (transient) enquanto a barra esta selecionada, nas cores do AutoCAD (GRIPCOLOR, GRIPHOVER com o cursor em cima) e com o tamanho de GRIPSIZE, refeitos a cada zoom. O arraste continua pelo grip de verdade (dica Stretch, previa, um U desfaz).
- Menu do botao direito: os itens do modulo ficam no submenu Pavimento (antes saiam soltos no menu da Hatch).
- Station tracking: a linha da vista onde o cursor nao esta fica com 1 pixel; antes a do diagrama saia grossa com o cursor na planta.
- Edicao de um trecho (grip, menu, painel) bem mais rapida: o Property Set lia a area da hachura (Hatch.Area, 2 s na bancada e 15 s na tela) sempre que o trecho tinha mais de um objeto, contando as linhas das pontas; agora so le quando o trecho tem mais de uma hachura, e so acerta o Property Set dos trechos mexidos. As hachuras do trecho sao reaproveitadas no redesenho (guardam o Property Set). Na bancada: 2,5 s para 0,04 a 0,1 s por arraste. A primeira edicao num desenho recem-aberto ainda le o Corridor (cerca de 12 s).
- O tempo de cada edicao vai para o log (C3DLOG).

## 2.200.1 - PAVIMENTO v0.14.1: tamanho do grip da barra pelo GetGripPoints; teste em tela da 2.200.0

- Teste em tela da 2.200.0 (notebook, copia do VR742):
  - funcionou o station tracking nos dois sentidos logo ao abrir o desenho, com a secao visivel na planta;
  - funcionou o arraste do grip do inicio: o trecho 36 ficou 18+16,07 a 53+11,90, a barra e a hachura foram refeitas, e um U desfaz;
  - funcionou o menu do botao direito (solucao marcada, troca para B);
  - o texto das barras com mascara ficou legivel.
- Defeito em aberto: os grips da barra existem (o cursor pega e o STRETCH funciona), mas nao aparecem na tela; nem o grip padrao aparece quando o desenho do grip e devolvido ao AutoCAD. Alem disso, clicar dentro da barra as vezes abre a janela de selecao ("Specify opposite corner") em vez de selecionar a barra.
- Nesta versao o tamanho do grip vem do tamanho de pixel que o AutoCAD passa no `GetGripPoints`, e o primeiro desenho do grip vai para o log. Pelo log, o tamanho ja estava certo (1,3 m = 5 px), entao isso nao resolve o defeito.
- Tempo: a primeira edicao num desenho recem-aberto leva cerca de 26 s (le o Corridor, 12 s, e refaz); as seguintes cerca de 15 s.

## 2.200.0 - PAVIMENTO v0.14.0: grips e menu do botao direito no diagrama linear; station tracking ja ao abrir o desenho

- Pedido do Heyvid (20/12/2026, 19h26): melhorar o diagrama linear do Model para editar nele, sem ir ao painel toda hora, com grips "como os dos solidos" e opcoes no botao direito; station tracking do diagrama para a pista e vice-versa.
- Grips nas barras do diagrama (`PavimentoDiagramaGrips`, GripOverrule nas Hatch do diagrama): seta em cada ponta (estaca inicial e final) e quadrado no meio (move o trecho pela via, sem mudar o comprimento), nas cores de grip do AutoCAD (GRIPCOLOR, GRIPHOVER, GRIPHOT). Arrastar muda o trecho: a estaca fica presa nas pontas da faixa (ou da area), a hachura da planta e a barra sao refeitas e a linha de comando diz as estacas novas. Vale o Osnap nas marcas da regua. Um U desfaz.
- Menu "Pavimento" no botao direito (`PavimentoMenuContexto`) com barra do diagrama ou hachura de trecho da planta selecionada: Editar trecho (a janela do painel), Solucao (lista), Limite (Faixa inteira / Alargamento), Marcar no painel, Zoom na planta, Apagar trecho. So entra no menu enquanto a selecao tem algo do modulo.
- Station tracking: ligado ao carregar o plugin e ao abrir desenho que ja tem diagrama, sem precisar abrir o painel nem rodar comando (antes de o desenho ser lido, usa o Alignment de referencia direto). A secao marcada na planta passa do pavimento o bastante para ser vista com a via inteira na tela.
- Texto das barras com mascara de fundo (era pouco legivel sobre o verde e o laranja no teste em tela).
- So compilado na nuvem (0 erros, 55 testes); nada rodou no Civil.

## 2.199.1 - PAVIMENTO v0.13.1: barra do diagrama linear vale como o trecho na selecao

- `C3DPAVSELECIONAR` com uma barra do diagrama linear pre-selecionada marca o trecho dela no painel (antes pedia o clique, porque so reconhecia a hachura da planta); o mesmo no apagar trechos pela selecao. Teste do diagrama na copia do VR742: 56 barras no lugar e com o Property Set certo; refeito sozinho ao alterar, criar ou apagar trecho (20 a 36 ms por gravacao), nao refeito sem mudanca, segue o MOVE, some se o retangulo de fora for apagado, U e reabrir o DWG coerentes.

## 2.199.0 - PAVIMENTO v0.13.0: diagrama linear dinamico no DWG, com Property Set e station tracking

- Pedido do Heyvid (20/12/2026, 17h30). Novo `C3DPAVDIAGRAMA` e botao "Diagrama linear no DWG" na aba Trechos: desenha o diagrama linear do pavimento no desenho, no formato das pranchas (medidas da LISP DIAGLIN): cabecalho, coluna de titulos, regua de estacas em cima e embaixo (marca a cada estaca, numero a cada 100 m), uma linha por faixa mais as das areas, e a barra de cada trecho da estaca inicial a final, com o nome da solucao, a extensao e a area quando cabem. Layers `DL_MOLDURA`, `DL_TEXTO`, `DL_ESTACAS`, `DL_GRADE`; as barras sao Hatch no layer da solucao (mesma cor e padrao da planta). Opcoes na linha de comando: Texto (altura, padrao 1,5), Altura (da linha, padrao 8), Escala (unidades por metro de via, padrao 1), Tracking, Apagar. Um U desfaz.
- Dinamico: o diagrama e conferido a cada gravacao do modulo (`PavimentoStore.Gravar`) e refeito quando muda trecho, solucao, camada, area ou faixa. Se o diagrama for movido (MOVE no conjunto), e refeito no lugar novo; se o retangulo de fora for apagado, deixa de existir.
- Property Set `C3D_PAVIMENTO_DIAGRAMA` em cada barra, com os campos do trecho (solucao, faixa, limite, estacas, extensao, camadas, espessura, area e volume do trecho inteiro). E um conjunto separado do das hachuras para a soma das hachuras nao contar em dobro. Selecionar a barra e rodar `C3DPAVSELECIONAR` marca o trecho no painel.
- Station tracking (`PavimentoTracking`): com o cursor sobre a via, uma linha marca a mesma estaca no diagrama; com o cursor no diagrama, a secao e marcada na planta e a dica mostra a estaca e os dados do trecho da barra. Transiente, liga e desliga em `C3DPAVDIAGRAMA` > Tracking. Vale depois que o modulo leu o desenho (painel aberto ou um comando do modulo).
- Contas em `Calc/DiagramaLinear.cs` (2 testes novos, 55 no total). So compilado na nuvem; nada rodou no Civil.

## 2.198.1 - PAVIMENTO v0.12.1: Esc interrompe a criacao dos solidos

- `C3DIFC` (camadas do pavimento) e `C3DPAVSOLIDOS`: o Esc nao era visto enquanto os solidos eram criados (teste na tela de 20/12/2026: 12 trechos foram ate o fim). Agora o Esc e lido da fila de teclas do Civil entre um trecho e outro; no `C3DIFC` nada e exportado e os solidos ja criados saem do desenho.

## 2.198.0 - PAVIMENTO v0.12.0, IFC v1.8.0: dados nas hachuras; solidos das camadas so na exportacao IFC

- Property Set `C3D_PAVIMENTO_TRECHO` na hachura de cada trecho: trecho, solucao, descricao, faixa, limite, estacas, extensao, camadas, espessura, area e volume (area e volume sao da hachura; ha trecho com mais de uma). E conferido a cada gravacao do modulo (trecho novo, editado, importado, Implantacao, redesenho, mudanca na solucao ou nas camadas). Desenho antigo: as hachuras recebem na primeira alteracao ou em Redesenhar hachuras.
- `C3DIFC`: grupo "Camadas do pavimento" na janela, com uma caixa por solucao. Os solidos das camadas sao criados so para a exportacao, saem como `IfcCourse.PAVEMENT` com o Property Set `C3D_PAVIMENTO` e sao apagados em seguida, com os layers deles; o desenho fica so com as hachuras. A classe pode ser trocada em Classes IFC pelo layer. Desligado por padrao. Esc cancela.
- `C3DPAVSOLIDOS` continua para quem precisa do solido no desenho e avisa antes que o DWG fica bem maior.
- Property Set dos solidos com numeros arredondados (area 0,01 m2; volume 0,001 m3).

## 2.197.1 - PAVIMENTO v0.11.1: solidos das camadas na altura certa e em todos os trechos

- Primeiro teste do `C3DPAVSOLIDOS` (copia do VR742-PLA-001, sem tela). `CreateSolidsAtDepth` com valor positivo sobe a partir da surface: a capa ficava acima do topo do pavimento e as camadas se sobrepunham. Agora a surface temporaria desce primeiro a espessura da camada.
- Com o contorno completo (um vertice a cada poucos centimetros) 17 dos 56 trechos nao geravam solido e 2 saiam com volume muito maior, sem aviso. O contorno vai simplificado (desvio maximo de 5 mm) e o volume de cada camada e conferido com area x espessura; se nao bater, tenta outra simplificacao, depois recua o contorno de 2 a 5 mm e, por fim, divide o pedaco ao meio na estaca (`ModeloPavimento.DividirNoMeio`).
- Os avisos dizem quantos m2 do trecho ficaram sem solido, ou fora das surfaces de topo.

## 2.197.0 - PAVIMENTO v0.11.0: solidos 3D das camadas com Property Set

- Pedido do Heyvid (19/12/2026, 23h37). Novo `C3DPAVSOLIDOS` e botao "Solidos das camadas" na aba Trechos: gera um Solid3d por camada de cada trecho (os marcados no painel, as hachuras selecionadas ou todos), abaixo da TIN Surface do topo do pavimento (pode ser por data shortcut; no desenho da Waldyr Soeiro, TOPO-WALDYR_SOEIRO_KM_01/02/03). Um U desfaz. Opcoes na linha de comando: Marcados, Todos, Surfaces (troca a surface), Apagar.
- Como e feito (`PavimentoSolidos.Gerar`): surface temporaria por parte do trecho (cola a de topo, recorta pelo contorno com boundary nao destrutivo, furos com Hide), `CreateSolidsAtDepth` na espessura da camada de cima, abaixa a surface e repete; a temporaria e apagada. Receita conferida no Civil 3D 2026 pelo notebook.
- Camadas: so as que tem espessura; fresagem, remocao, demolicao e escavacao sao servicos e nao viram solido; a ultima camada da lista da solucao e a de cima (capa). Layer `<layer da solucao>-3D-<material>`, cor da solucao. Leituras da implementacao, a confirmar com o Heyvid.
- Property Set `C3D_PAVIMENTO` em cada solido: Trecho, Solucao, Descricao, Faixa, Limite, Estaca_inicial, Estaca_final, Camada, Ordem, Espessura_cm, Profundidade_topo_cm, Area_m2, Volume_m3.
- Os solidos ficam gravados no trecho (`PavTrecho.Solidos`): gerar de novo troca; apagar o trecho apaga os solidos. As surfaces escolhidas ficam na Configuracao do DWG (`PavConfig.SurfacesTopo`).
- Painel: janela padrao mais larga (1120) para a lista caber ao lado do quadro Propriedades. Implantacao: 3,00 m2 arredondado ja vem marcado.

## 2.196.0 - CORRIDOR C3DORDEMFILL v1.0.0: ordem dos Material Area Fill em planta

- Pedido do Heyvid (20/12/2026): controlar qual Material Area Fill do Code Set Style fica por cima (viaduto de Indaiatuba: vigas `pre-laje` listrando a laje e barreira New Jersey coberta).
- Regra do Civil medida antes (copia do C3D_PB_VIA_5_GEO_V0_ e 34 corredores de teste): baseline, region, offset da borda do link mais perto do eixo, elevacao, ordem da subassembly; nao ha opcao no Civil.
- Novo `C3DORDEMFILL`: janela com os fills encontrados no desenho dos Corridors escolhidos (nome do estilo, layer, codes, cor), Topo/Subir/Descer/Fundo, Linhas por cima e Ordem do Civil. Um DrawableOverrule redesenha o Corridor com as pecas do EXPLODE (em memoria, nada e gravado no Corridor) e os fills na ordem da lista, na tela e na plotagem. Refeito sozinho depois do rebuild. Ordem gravada no DWG (NOD `C3D_ORDEMFILL`); um U desfaz.
- So com o plugin carregado; xref e outro PC sem o plugin mostram a ordem do Civil.
- Linhas do Corridor na Defpoints continuam plotando, como no desenho do Civil (o EXPLODE as devolve como objeto solto, que nao plota nessa layer). Fill em layer com transparencia deixa ver o de baixo, mesmo na ordem certa.

## 2.195.1 - PAVIMENTO v0.10.1: acertos do teste da Implantacao e do quadro Propriedades

- Implantacao na via toda: avisa na linha de comando e mostra o cursor de espera enquanto procura (ate ~45 s com tres Corridors). Area fora das faixas entra com as estacas do pavimento novo, nao as da area inteira (a Extensao da planilha saia errada). Intervalo com menos de 3 m2 vem desmarcado. A janela mostra a coluna "Area (m2)".
- Parte nova de area a parte: fendas e pescocos de menos de 4 mm sao fechados ou tirados (`OpcoesModelo.LimpezaDaFatia`). Em duas esquinas (A25 e A38 do KM 02/03) o contorno quase encostava em si mesmo e o Hatch ficava sem Area.
- Painel: quadro Propriedades com 260 de largura, coluna Valor acompanha o quadro, sem barra horizontal; as somas usam os valores exatos dos trechos; com filtro ligado a linha Total some (a soma das marcadas esta em Propriedades).

## 2.195.0 - PAVIMENTO v0.10.0: filtro e ordem por coluna, quadro Propriedades / Camadas

- Pedido do Heyvid (19/12/2026, 23h37: acabamento do painel; abas de propriedades e filtro por coluna estavam na fila desde 19/12 14h46).
- Listas do painel: clique no cabecalho ordena (de novo inverte, a terceira vez tira); botao direito no cabecalho abre Filtrar..., "So" com os valores da coluna (ate 15), Limpar filtro, Limpar filtros e ordem, Ordenar crescente/decrescente. Numeros e estacas ordenam como numero. As linhas de Total ficam sempre no fim. O cabecalho mostra a seta da ordem e a lupa do filtro.
- Quadro ao lado das listas, com duas abas: Propriedades (uma linha marcada: todos os campos, mais perimetro, largura media, descricao, layer, Hatch pattern e camadas; varias: quantidade e somas de extensao, area e volume) e Camadas (por solucao dos trechos marcados: area e volume de cada camada). Em trecho de pavimento rigido mostra o numero de placas e o comprimento das juntas. Ctrl+C ou botao direito copia. Exibir > Propriedades liga e desliga; lembrado neste computador.

## 2.194.0 - PAVIMENTO v0.9.0: Implantacao na via toda

- Pedido do Heyvid (19/12/2026, 23h37). A nota de servico nao tem linha de Implantacao (ela prevalece sobre a solucao da faixa), entao cada Alargamento era lancado a mao.
- Novo `C3DPAVIMPLANTAR` e botao "Implantacao na via toda" na aba Trechos: acha, faixa por faixa e nas areas fora das faixas, os intervalos de estaca com pavimento novo (`Calc/Implantacao.Conferir`; minimo 0,5 m2; pedacos a menos de 1 m um do outro viram um trecho) e mostra a lista de marcar com a area de cada um. Lancar cria os trechos de Alargamento com a solucao Implantacao numa transacao so (um U desfaz) e desconta a parte nova dos trechos de faixa inteira que estao por baixo.
- Onde a faixa ja tem trecho de Alargamento, so e proposto o que sobra; area que ja tem, nao e proposta. FILEDIA = 0: lista e confirmacao pela linha de comando.
- Icone novo `pav-implantar`.

## 2.193.2 - PAVIMENTO v0.8.2: faixas certas ao juntar Corridors

- Com o KM 01 e o KM 02 marcados, o bordo direito que acabava no meio do KM 01 era ligado a um bordo do KM 02 quase 950 m adiante. A faixa 6 perdia o fim dela para a faixa 4 (uns 13 m2 perto da 20+0), e a faixa 4 ficava larga demais de 57+15 a 60+04, com um pedaco da boca da rua e uma segunda hachura de 1 m2 no mesmo trecho.
- Vao de bordo com mais de 150 m so e ligado quando nenhum outro bordo corre ali, do mesmo lado do eixo, a ate 4 m da ligacao, em metade do vao ou mais (`OpcoesCadeia.VaoLongo`, `VaoLongoPerto`). Os vaos verdadeiros (172 e 313 m na Waldyr) continuam ligados.
- O bordo que acaba numa boca de rua emenda na linha de sinalizacao que o continua ate 60 m adiante (era 20 m), se nenhuma outra linha correr a menos de 1 m dali (`OpcoesModelo.VaoEntreTipos`).
- Com um Corridor so (KM 01) as faixas e as areas nao mudam. Desenho que ja tenha trechos lancados com dois ou mais Corridors: rodar `C3DPAVHACHURA`.
- Importar nota de servico: quando so ha trecho continuado, a mensagem diz quais e quanto a area mudou, em vez de "0 trecho(s) importado(s)".
- Teste novo com os dados do KM 01 + KM 02, por variavel de ambiente (`PAVIMENTO_KM02`): os dados nao vao para o git.

## 2.193.1 - PAVIMENTO v0.8.1: importacao so continua trecho que cabe na linha da planilha

- Na 2.193.0 um trecho lancado a mao que passava do comeco da linha (PED de 10+13,44 a 12+00,56 contra a linha de 20 m) era esticado ate o fim dela e ficava maior que o pedido. Agora so continua o trecho que esta dentro das estacas da linha (o que nasceu dela, cortado no fim da via antiga); nos outros casos vale a regra da 2.192.1 (pedaco pequeno vem desmarcado).

## 2.193.0 - PAVIMENTO v0.8.0: varios Corridors do mesmo viario

- Pedido do Heyvid (19/12/2026, 21h58): o viario vai ganhar mais Corridors (um por trecho da via, por data shortcut), todos no mesmo Alignment de referencia.
- Configuracao: o campo Corridor virou a lista "Corridors" com caixa de marcar. Os marcados sao lidos juntos, como uma via so, nas estacas do mesmo Alignment (`PavConfig.Corridors`, `ListaCorridors`). Desenho gravado em versao anterior continua com o Corridor que tinha. Corridor marcado que nao esta mais no desenho, ou sem link de topo do pavimento, vira aviso; os outros sao lidos.
- Importar nota de servico depois de a via crescer: a linha que tinha entrado cortada no fim da via antiga agora continua o MESMO trecho ("Continua o trecho N" na Situacao, vem marcada), em vez de virar um pedaco novo desmarcado. Vale quando a solucao, a faixa e o limite sao os mesmos e o pedaco encosta no trecho. Um U desfaz.
- Nada muda na leitura de um Corridor so.

## 2.192.1 - PAVIMENTO v0.7.1: importacao corta a linha em volta de trecho ja lancado

- Na 2.192.0 um trecho ja lancado derrubava a linha inteira da planilha (no desenho do Heyvid, um PED de 27 m na faixa 4 tirava 180 m de solucao D). Agora a linha e cortada em volta dos trechos do mesmo limite ja lancados e das linhas anteriores da planilha: entra cada pedaco que sobra (minimo 0,5 m), com "sobre o trecho N" na Situacao. Pedaco menor que metade da linha vem desmarcado (ex.: resto de um PED da planilha ao lado de um PED ja lancado). Linha toda coberta continua de fora.
- Janela de importacao: as linhas que entram vem primeiro, as cinzas depois.
- FILEDIA = 0: a linha de comando lista os cortes e so importa os pedacos que viriam marcados.

## 2.192.0 - PAVIMENTO v0.7.0: importar a nota de servico (planilha .xlsx)

- Pedido do Heyvid (19/12/2026, 21h25): reproduzir no desenho as solucoes da planilha da Av. Waldyr Soeiro, ou ter como importa-la.
- Novo `C3DPAVIMPORTAR` e botao "Importar nota de servico" nas abas Trechos e Planilha. Le o .xlsx sem biblioteca externa (`Calc/XlsxLeitor`), acha a tabela pela linha de titulos (Faixa, Estaca inicial, Estaca final, Solucao; opcionais Descricao da solucao, Limite, Inicio (m), Fim (m)) e para na linha Total. Serve para a planilha de projeto e para a que o painel exporta (nesta as estacas sao formula: valem os metros; Faixa pode ser o codigo de uma area).
- Antes de lancar, a janela mostra cada linha com caixa de marcar e a Situacao (`Calc/NotaImport.Conferir`): linha que passa do comeco ou do fim da faixa neste desenho entra cortada; fica de fora a que cai fora da via, numa faixa que nao existe, sem area de pavimento, em cima de um trecho do mesmo limite ja lancado ou de uma linha anterior da planilha, e a que nao foi entendida.
- Importar cria os trechos e as hachuras numa transacao so (um U desfaz tudo); os de Alargamento primeiro, para os de faixa inteira ja nascerem com o desconto. Solucao que nao existe no desenho e criada com a descricao da planilha, as camadas padrao do nome e a primeira cor livre.
- Com FILEDIA = 0 (script, teste sem tela) o caminho do arquivo e a confirmacao vao pela linha de comando.
- Icone `pav-importar`. Testes da logica: 51 (leitor de .xlsx, tabela da nota, ida e volta com a planilha exportada, conferencia com as faixas).

## 2.191.2 - PAVIMENTO v0.6.2: emenda da hachura entre faixa e area unida, icones redesenhados

- Defeito da 2.191.1 achado no teste do notebook: o Alargamento de uma faixa com area unida saia com contornos internos de area quase zero na emenda entre a parte da faixa e a da area (ate 12 contornos), e o AutoCAD deixava de dar a Area dessa hachura. A area calculada pelo plugin estava certa. Corrigido: a emenda e fechada depois de juntar as duas partes (`OpcoesModelo.EmendaDaAreaUnida`, 15 mm) e aneis menores que 0,01 m2 sao descartados (`AreaMinAnel`); a hachura tambem deixa de receber furo menor que isso, em qualquer trecho.
- Icones redesenhados: numerar faixas (algarismos 1 e 2 na pista), unir e isolar area (faixa com a esquina cheia x faixa com a esquina so em contorno), ler o desenho (pista com a seta de reler), editar trecho (grip no limite com a seta de esticar), pendencias (triangulo maior). Novo `pav-apagar` para o `C3DPAVAPAGAR` na Ribbon; `C3DPAVIMENTO` e `C3DPAVAPAGAR` sem selo no canto (cobria o desenho em 16 px).
- Tema claro do painel: a marca ambar dos icones fica mais escura (`ToolIcons.AmbarNoClaro`); a clara sumia no fundo branco.
- Testes da logica: 46 (novo: a parte nova de faixa com area unida sai sem anel de emenda).

## 2.191.1 - PAVIMENTO v0.6.1: abertura de canteiro unida a faixa, apagar clicando no trecho, solucao em lista, icones de pavimentacao

- Pedidos do Heyvid no teste em tela de 19/12/2026 (19h43 a 19h48).
- "Investigar por que a hachura nao consegue vir ate aqui" (faixa do canteiro, depois da 30+0): a faixa acaba onde a linha pintada dela acaba (30+4,91); dali ate o nariz do canteiro seguinte o pavimento novo fica na area da abertura do canteiro (A7) e numa ponta da faixa 3. Com a area unida a faixa (Faixas > Unir a faixa), o trecho agora pode ir ate o fim da area (`ModeloPavimento.ExtensaoDaFaixa`, no comando e em Editar trecho), e o Alargamento da area unida e o que ela tem como area isolada. Antes, a metade da abertura que e asfalto existente da pista contraria contava como nova (22,5 m2 em vez de 11,3 nos dados do cadastro). As outras unioes (esquinas, bocas de rua) dao o mesmo numero de antes.
- `C3DPAVAPAGAR`: clique dentro do trecho no desenho (o contorno acende; clicar de novo desmarca; Enter apaga, com a confirmacao de sempre). A opcao `Hachuras` abre a selecao de objetos; hachuras ja selecionadas continuam valendo. O botao Apagar do painel, sem trecho marcado, chama o comando.
- `C3DPAVTRECHO` > Solucao: lista de opcoes na linha de comando (clique ou digite), no lugar do nome digitado. Nome com espaco ou acento aparece sem espaco (Tipo1, Implantacao).
- Icones proprios do modulo (`tools/icones`, 23 desenhos): corte do pavimento com roda e carga, camadas, placas com juntas, faixa em planta com estacas. Ligados nas abas, nos botoes do painel e na Ribbon (placa da categoria Pavimento).
- Testes da logica: 45.

## 2.191.0 - PAVIMENTO v0.6.0: Configuracao em janela do Windows, tema claro, caixas de marcar, barra divisoria e linhas do diagrama

- Configuracao deixa de ser uma aba e vira janela Windows Forms nativa (diretrizes das janelas): grupos Corridor, Layers dos XREFs, Faixas e Hachuras. Numeros com ponto ou virgula. Valor invalido avisa e mantem a janela aberta.
- Layers dos XREFs: "Lista..." abre os layers do desenho com caixa de marcar e busca (marcado = usado); os nomes com * continuam valendo. "Selecionar" pega o layer de uma linha clicada no desenho e a janela volta.
- "Tema claro" no alto do painel: controles do proprio Windows. Lembrado por usuario; sem escolha, segue o tema dos outros paineis. A planta e o diagrama seguem com fundo escuro, como nos outros paineis.
- Caixa de marcar por linha nas listas de trechos, faixas e nota de servico, e uma no cabecalho para todas.
- Saiu o resumo do rodape (faixas, areas, pendencias): ali fica so o resultado da ultima acao ou o que falta para trabalhar. O nome do desenho foi para a barra de titulo.
- Barra divisoria entre a planta e o diagrama: ao arrastar, o diagrama mantinha o centro da vista e as linhas de cima sumiam ou desciam. Agora as linhas ficam logo abaixo da regua e dividem a altura. A posicao das duas barras e lembrada.
- Planta e Diagrama linear podem ser ocultados os dois: a lista usa a altura toda.
- Linhas do diagrama: em Exibir, ou com o botao direito no titulo da linha, escolhe-se quais aparecem (Estacas, cada faixa, Areas, Pendencias). Lembrado por usuario.

## 2.190.3 - PAVIMENTO v0.5.3: aviso quando o trecho muda de faixa e fica por cima de outro

- Do teste da 2.190.2 no notebook: um trecho lancado na faixa estreita que deixou de existir passa para a faixa 4 e, ao redesenhar, ocupa a largura toda; se ja havia trecho da faixa 4 ali, a area contava duas vezes sem aviso (62,16 m2 na copia de teste). O desenho salvo do Heyvid nao tem trecho nessa situacao.
- A linha de comando agora diz, uma vez, quais trechos acompanharam a mudanca de numero ("Numeracao das faixas mudou: trecho 10 da Faixa 8 para a Faixa 7") e avisa os que com isso sobrepoem outro trecho do mesmo limite.
- "Redesenhar hachuras" (e o redesenho depois de reler o desenho) avisa cada par de trechos do mesmo limite no mesmo lugar.

## 2.190.2 - PAVIMENTO v0.5.2: faixa estreita indevida junto do bordo; trecho acompanha a faixa quando o numero muda

- Achado do notebook na copia do VR742-PLA-001 (Largura minima da faixa = 0,50 m na Configuracao): entre as estacas 23+2 e 25+6 aparecia uma "faixa 7" de 0,5 a 0,7 m de largura (29,5 m2), colada no bordo, tirada da faixa 4. Ali nao ha linha desenhada: era a ligacao de um vao da linha de divisa (a linha para e so volta adiante), que valia como divisa.
- A ligacao de um vao de divisa nao divide mais faixa quando passa a menos de 1,80 m do bordo (`OpcoesModelo.LigacaoPertoDoBordo`), nem quando a linha ja esta colada no bordo numa das pontas do vao. Linha desenhada continua valendo pela Largura minima da faixa da Configuracao, como antes. Com a largura padrao (1,80 m) nada muda.
- Nos dados de teste com largura minima 0,50: 8 faixas viram 7; a faixa 4 volta a ir ate o bordo numa tira so (1962,8 -> 1992,3 m2); a faixa do canteiro, que era a 8, passa a ser a 7, com a mesma area.
- Para a mudanca de numero nao tirar trecho do lugar: cada trecho de faixa guarda um ponto no meio da faixa em que foi lancado (`PavTrecho.RefEstaca`/`RefAfast`) e, ao montar o modelo, passa para o numero da faixa que esta nesse ponto. Em desenho gravado ate a 2.190.1 o ponto e calculado com as faixas como eram. A troca fica registrada no C3DLOG. As hachuras ja desenhadas nao mudam; "Redesenhar hachuras" refaz as da faixa 4 com a tira recuperada.
- Testes da logica: 44.

## 2.190.1 - PAVIMENTO v0.5.1: comprimento da placa do PED em curva

- Do teste da 2.190.0 no notebook (PED da faixa 1, 11+06,89 a 12+05,88, 11,4 m por fora da curva): as cotas mostravam 4,88 m, que e a medida real no bordo externo, e a linha de comando dizia "4 placa(s) de 4,75 m", que e a divisao em estaca no eixo.
- As juntas continuam igualmente espacadas (placas iguais). O numero de placas passa a vir do comprimento pelo meio da faixa, nao do eixo, e o comprimento informado e o que as cotas mostram ("4 placa(s) de 4,88 m no bordo externo").
- As cotas das duas pontas medem ate o canto da placa (ficavam 1 mm aquem).
- Testes da logica: 43.

## 2.190.0 - PAVIMENTO v0.5.0: PED lancado com juntas, cotas e etiquetas; borda da faixa sem dente no vao do bordo

- Pedido do Heyvid de 19/12/2026 (15:42): "o PED ja tem que ser lancado com as juntas de dilatacao, ja que e pavimento rigido, como estava naqueles projetos que te mandei, ja podia lancar ate cotado".
- Solucao com `Placa (m)` maior que zero (janela da solucao; PED nasce com 5 m, as outras com 0): o trecho e dividido em placas iguais ao longo do eixo, no numero mais proximo do comprimento pedido (19 m = 4 placas de 4,75 m; 20 m = 4 de 5,00 m).
- No desenho, alem da hachura: contorno das placas e juntas transversais no layer `<layer da solucao>-JUNTAS`; no layer `<layer da solucao>-COTAS`, uma cota por placa por fora do bordo externo (a 0,55 m), a cota da largura antes do inicio (a 0,60 m) e as etiquetas do tipo de junta em circulo: II nas juntas internas, V nas duas pontas, IV nos bordos. Cotas sao Dimension de verdade (medida real, 2 casas, virgula). Medidas das pranchas PAV-PLA de referencia (LISP LOTE_PED), para texto de 0,30 m; acompanham o `Text height` novo da Configuracao.
- Juntas, cotas e etiquetas pertencem ao trecho: sao apagadas e refeitas com a hachura (mudar estacas, Redesenhar hachuras, apagar o trecho). No trecho de PED o contorno substitui as duas linhas das pontas.
- Borda da faixa no vao do bordo (do teste da 2.189.5 no notebook): a faixa seguia o meio-fio que vira a esquina ate ele sair da tolerancia de 0,60 m e voltava de uma vez (dente de 0,47 m na faixa 1 perto de 29+7). Agora cada linha vale num intervalo seguido e das pontas dele sai o pedaco que se afasta da ligacao a mais de 10 cm por metro (`OpcoesModelo.ColarDesvioMax`); buraco de ate 1,5 m entre duas linhas e ligado direto.
- Nuvem: compilacao (0 erros) e 42 testes da logica. O desenho das placas no DWG ainda nao rodou no Civil.

## 2.189.5 - PAVIMENTO v0.4.5: na boca da rua a faixa vai ate a linha de continuidade

- Segunda imagem do pedido do Heyvid de 19/12/2026 (16:49): na boca da rua lateral sobrava uma tira fina sem hachura entre a faixa e a linha branca de continuidade.
- No vao do bordo (boca de rua, abertura de canteiro) a borda da faixa passa a seguir a linha desenhada que estiver a ate 0,60 m da ligacao do vao (`OpcoesModelo.ColarNaLinha`): a linha de continuidade pintada, ou o bordo que ficava fora por virar a esquina na mesma polilinha. Sem linha por perto, continua paralela a divisa vizinha.
- Dados do KM 01 da Waldyr: na boca da area A5 a faixa 4 ficava 18 cm aquem da linha branca; depois da boca, 6 a 9 cm aquem do bordo desenhado. Faixa 4 de 27+15,40 a 30+4,00: 143,0 para 146,5 m2; a area A5 perde a tira (82,9 para 80,7 m2).
- Testes da logica: 33.

## 2.189.4 - PAVIMENTO v0.4.4: Alargamento sem vao de sarjeta ate a faixa vizinha

- Pedido do Heyvid em 19/12/2026 (16:49), com prints da estaca 29: sobrava uma tira sem hachura entre o Alargamento e a faixa ao lado.
- Faixa estreita junto do canteiro: a sarjeta existente do lado da divisa era descartada, porque o ponto usado para reconhecer o asfalto existente (30 cm para dentro da divisa) caia em cima dela. Agora entra no Alargamento.
- A tira de pavimento existente de ate 0,50 m entre a parte nova e a faixa vizinha entra no Alargamento (`OpcoesModelo.VaoAteFaixaVizinha`), na faixa e nas areas de esquina e de canteiro. So onde a tira encosta nas duas; onde o asfalto existente e mais largo, continua fora.
- VR742-PLA-001: faixa do canteiro 81,5 para 101,8 m2; A3 86,6 para 90,3; A4 65,5 para 68,0; A5 6,3 para 7,3; A7 10,2 para 10,6. Faixa 1 e A6 iguais; faixas 1 a 4 de 5+0 a 7+0 seguem em 0.
- Testes da logica: 31.

## 2.189.3 - PAVIMENTO v0.4.3: sarjeta sozinha so em curva de esquina, rotulos do diagrama e aviso de sobreposicao

- Do teste da 2.189.2 no notebook.
- A sarjeta existente coberta pelo pavimento novo so conta sozinha em curva de esquina (raio do pedaco ate 30 m). Borda reta fica fora: na area A2 do VR742-PLA-001 a regra da 2.189.2 tinha pego 5,9 m2 ao longo da borda reta do canteiro triangular, sem aumento de raio.
- Diagrama linear com faixa inteira e Alargamento no mesmo lugar: cada barra com o seu texto. O da faixa vai para o maior pedaco dela que continua a vista (antes caia sobre a barra do Alargamento, que ficava sem texto). Texto da barra so quando cabe inteiro na altura.
- Aviso na linha de comando (e no log) quando uma mudanca de limite ou de estacas deixa dois trechos do mesmo limite sobrepostos na mesma faixa ou area (area em dobro); antes so ao criar.
- Testes da logica: 30.

## 2.189.2 - PAVIMENTO v0.4.2: na esquina, a sarjeta existente coberta pelo pavimento novo conta como Alargamento

- Decisao do Heyvid em 19/12/2026 (cartao, "Contar nas esquinas"): canto em que o bordo novo quase coincide com o existente e o asfalto so toma o lugar da sarjeta antiga.
- Nas areas de esquina (e nas faixas com a area unida), a sarjeta existente coberta pelo pavimento novo entra no Alargamento mesmo sem parte nova ao lado, a partir de 0,5 m2 por pedaco. Vale so onde o cadastro tem o contorno do meio-fio e sarjeta (`TOP_BORDO`); a largura fixa da Configuracao nao conta sozinha. Ao longo da via continua como antes: sem alargamento ao lado, a sarjeta existente nao conta.
- Testes da logica: 29.

## 2.189.1 - PAVIMENTO v0.4.1: Alargamento prevalece sobre a faixa inteira, corte no meio da esquina e planta mais leve

- Do teste da 2.189.0 no notebook e do exemplo do Heyvid de 19/12/2026 (16:16) para as regioes de aumento de raio.
- O Alargamento prevalece: um trecho de faixa (ou area) inteira no mesmo lugar de um trecho de Alargamento fica so com a parte existente; a area nao conta duas vezes e a hachura da solucao da faixa para onde comeca o alargamento. Criar, alterar ou apagar o Alargamento redesenha os trechos de faixa inteira afetados. No visor o Alargamento fica por cima. O aviso de sobreposicao vale so para dois trechos do mesmo limite na mesma faixa.
- Alargamento de faixa com esquina unida, cortado por estaca no meio da esquina, contava rua existente como nova (171,9 m2 viravam 184,7 ou 225,8 conforme o corte). A parte nova passa a ser calculada para a faixa inteira e so depois cortada pelas estacas: a soma e a mesma em qualquer corte. O mesmo para area isolada.
- Sarjeta existente pela largura da Configuracao: vale so onde o cadastro nao tem o contorno por perto (antes, por trecho).
- Planta inteira mais leve: de longe o bordo existente e desenhado simplificado (so os vertices que desviam a linha mais que meio pixel), em cinco niveis conforme o zoom. De perto continua completo.
- Diagrama linear: Enquadrar usa a extensao das faixas, nao o Alignment inteiro (que pode ser bem mais longo que o Corridor do desenho); diagrama baixo fica so com a regua de cima e as linhas encolhem ate 10 px; texto da barra so quando cabe inteiro.
- Legenda: o simbolo do bordo existente nao some com a Transparency alta.
- Testes da logica: 28.

## 2.189.0 - PAVIMENTO v0.4.0: Planilha com exportacao para Excel, diagrama linear como nas pranchas, esquina alargada e visor mais leve

- Pedidos de 19/12/2026, do teste da 2.188.0 na tela (VR742-PB-SL15-PAV-PLA-001-R00).
- Categoria Planilha: nota de servico dos trechos (faixa, estaca inicial e final, extensao, largura media, area, solucao, descricao, limite) e quantidades por camada (area e volume). "Exportar para Excel" grava um .xlsx ja com as formulas (extensao pelas estacas, largura media, volume = area x espessura, somas por solucao e por camada); "Copiar" (ou Ctrl+C) leva as tabelas para colar no Excel.
- Solucao: Camadas (material e espessura em cm), na janela Camadas (botao direito na solucao, ou na Planilha). As solucoes iniciais ja vem com as camadas tiradas da descricao da nota de referencia; o volume sai delas.
- Diagrama linear refeito no formato das pranchas e da LISP antiga: uma linha por faixa (e por area), titulo da linha a esquerda, regua de ESTACAS em cima e embaixo, barras dos trechos na cor e no padrao da solucao com nome, extensao e area. Passar o cursor ou marcar um trecho traca os limites e escreve a estaca inicial e a final nas reguas. Linhas por pista (PD/PE), segmentos, corte das camadas, IGG/IRI e sondagens entram numa etapa seguinte.
- Planta: as ligacoes que mantem a continuidade das faixas (vaos da sinalizacao) saem no estilo das divisas, tracejadas, sem o magenta. "Exibir > Bordo existente: Transparency" (0 a 90 %) e botao direito no simbolo da legenda.
- Alargamento em esquina com raio aumentado: a area unida a faixa conta so a parte nova (antes somava pedacos do pavimento existente). Exemplo (area da Rua Olaria do Barreiro, dados do KM 01): de 9,9 para 114,9 m2. O meio-fio e a sarjeta existentes so contam onde ha alargamento ao lado: faixa sem alargamento da 0 (antes dava a tira da sarjeta). Alargamento com menos de 10 cm de largura nao conta.
- No comando de trecho com o limite Alargamento, o cursor acende so a parte nova (o contorno da faixa fica fino) e a dica mostra a area nova na vista. Area unida a uma faixa responde como a faixa.
- Dente na hachura na troca de tipo de meio-fio (inicio de Region do Corridor): duas causas corrigidas. Na leitura, os links do topo do pavimento de secoes vizinhas passam a ser casados pelo mais proximo (na primeira secao de uma Region a ordem vem trocada); no modelo, fendas transversais de ate 1 m no pavimento sao fechadas.
- Hachura do trecho: uma linha no inicio e outra no fim (transversais, no layer da solucao, ByLayer), para o osnap. Sao apagadas e redesenhadas junto com a hachura.
- Destaque no desenho: o realce passa a aparecer na hora com o foco no painel (antes so depois de clicar no Civil). Contornos longos sao simplificados conforme o zoom.
- Visor mais leve: fundo desenhado uma vez e realce numa camada propria (mover o cursor nao redesenha a planta); bordo existente em blocos de 80 m, so os visiveis, com versao simplificada de longe; o realce no desenho espera o cursor parar (45 ms).
- Botao direito no visor: abre sempre (a janela e ativada antes); sobre um trecho abre o menu daquele trecho, mesmo sem estar marcado; em vazio abre Enquadrar e Exibir.
- Janelas do modulo (Solucao, Trecho, Numero da faixa, Camadas, Apagar) nas diretrizes de 19/12 (`docs/DIRETRIZES-JANELAS.md`): Esc nao fecha, dicas em todos os campos, falhas no log.
- Testes da logica: 26 (nota de servico, planilha, esquina, dente, casamento dos links, linhas de ponta).

## 2.188.1 - LAYOUTS v1.44.1, UTILITARIOS v1.14.1, IFC v1.7.1: Esc nao fecha nenhuma janela de dialogo

- Decisao do Heyvid em 19/12/2026: vale nos dialogos a mesma regra dos paineis. Esc nao fecha nem cancela; so o botao Cancelar (ou Fechar) e o X. Enter continua no botao da acao.
- Muda na base comum (`DialogoNativo`: Layouts, Viario, Pavimento, ByBlock, Modulos, Referencias, Classes IFC, corredor do mapa-chave), no C3DIFC, na copia de layers entre xrefs e no mapa-chave. Diretrizes corrigidas (DEVELOPMENT 8.1, DIRETRIZES-JANELAS).
- Continuam fechando com Esc: C3DWEEDFEATURES (copia do comando nativo) e duas janelas do Hydro (numeracao e pergunta de valor), fora deste pedido.

## 2.188.0 - PAVIMENTO v0.3.0: diagrama linear, sarjeta existente no alargamento, Lineweight e acertos do visor

- Pedidos de 19/12/2026, depois das fotos do visor da 2.187.0.
- Diagrama linear abaixo da planta: estaca na horizontal e as faixas em linhas, com a regua de estacas na base. Mesmos objetos, highlight, clique e menu do botao direito da planta. Botoes "Planta" e "Diagrama linear" ocultam um ou outro (um fica sempre). O cursor num deles marca a mesma estaca no outro. No diagrama a roda aproxima ao longo da via e Ctrl + roda muda a altura das faixas. O botao "Retificada" saiu (virou o diagrama).
- Limite Alargamento: o meio-fio e a sarjeta existentes entram na area (sao demolidos e viram pavimento). Vale o contorno deles no cadastro (layer `TOP_BORDO`, novo campo "Layer da sarjeta existente"): a area comeca na primeira linha desse contorno a partir do bordo existente, no sentido da pista. Onde o cadastro nao tem o contorno, vale a largura "Sarjeta existente (m)" da Configuracao (0,35; 0 = como antes). Exemplo real (faixa 1, 27+15,40 a 29+04,00): de 22,8 para 33,2 m2. Trechos de Alargamento ja lancados mudam ao redesenhar a hachura.
- As linhas do cadastro (bordo e sarjeta existentes) tambem sao lidas quando estao no proprio desenho, nao so em XREF.
- Solucao: Lineweight (do layer, como a cor: mudar no Layer Properties muda no painel) e Hatch pattern trocados pelo botao direito na lista ou na legenda, alem da janela Solucao. O visor e a legenda mostram o padrao da hachura (cheio, diagonal, cruzado, malha ou pontos).
- Visor: nenhum rotulo cobre outro, nem a legenda, nem a escala (o que nao cabe some e volta com o zoom); numero de faixa e nome de trecho so aparecem onde ha largura na tela; numeros das estacas em placa; Enquadrar desconta a legenda; marcar uma linha aproxima o objeto quando ele ocupa menos de 1/5 do visor; pendencia em magenta (o amarelo e so do realce); tracejado das areas por cima do bordo.
- Janela Solucao: descricao em duas linhas (cabia cortada). Desenho gravado pela versao anterior aberto com o painel ja na tela tambem passa as hachuras para ByLayer.

## 2.187.0 - PAVIMENTO v0.2.0: painel no padrao do Viario, com visor, legenda, highlight e cor pelo layer

- Pedidos de 19/12/2026. O painel `C3DPAVIMENTO` segue o padrao do Viario: categorias com icone, barra de comandos so com icones (dica com titulo, descricao e comando), visor, divisor, lista e barra de status.
- Visor: planta do pavimento com as faixas numeradas, as areas, os trechos na cor da solucao, as pendencias, o estaqueamento e a escala. Botao Retificada: estaca na horizontal e largura ampliada. Roda = zoom, arrastar = pan, clique marca na lista, duplo clique = zoom no desenho, botao direito = menu do item. "Exibir" liga e desliga cada informacao. A barra do visor mostra estaca, afastamento e o item sob o cursor.
- Legenda das solucoes dentro do visor, com o total lancado de cada uma. Clique no nome = solucao corrente; clique no quadro da cor = janela de cor do AutoCAD (Index Color ou True Color).
- A cor da solucao passou a ser a cor do LAYER dela: as hachuras sao ByLayer. Trocar a cor no painel muda o layer; trocar no Layer Properties muda a legenda. Hachuras de desenhos da versao anterior passam a ByLayer ao abrir o painel.
- Highlight: passar o cursor numa linha da lista, num objeto do visor ou numa solucao da legenda destaca o item no desenho (amarelo); o que esta marcado fica em ciano.
- Botao direito nas linhas: zoom, selecionar hachuras, editar, trocar solucao ou limite, redesenhar, apagar (trechos); novo trecho direto na faixa ou area, numerar, unir a faixa, isolar (faixas); solucao corrente, editar, Color, remover (solucoes).
- `C3DPAVSELECIONAR` (Selecionar em planta): clique nos trechos, faixas ou areas no desenho para marca-los no painel; com hachuras ja selecionadas, marca os trechos delas. "Selecionar hachuras" faz o caminho contrario.
- Janelas em Windows Forms (DEVELOPMENT 8.1): Solucao, Trecho (solucao, limite e estacas) e Numero da faixa. Apagar confirma em janela, com a lista do que sai.
- Solucoes iniciais com a descricao da nota de servico de referencia (A, B, Tipo 1, Tipo 2, D, PED, Implantacao); desenhos ja gravados ganham a descricao nas que estavam sem.
- Numeros das faixas em Arial, no desenho e no visor. Nomes revistos: limite "Alargamento" (antes "Do bordo existente"), "Area" (antes "area a parte"), "Ler Corridor e XREFs". Saiu o texto solto da Configuracao (a ultima leitura esta no "?").
- `tests/Pavimento.Visor.Foto`: grava PNGs do visor fora do Civil, com os dados reais da Waldyr, para conferir antes de entregar.

## 2.186.1 - PAVIMENTO v0.1.1: escolha do Corridor e numeros com virgula

- Com mais de um Corridor no desenho, o modulo ja propoe o unico que nao e data shortcut (antes pedia para escolher na Configuracao).
- Extensao e area na linha de comando e nas dicas saem sempre com virgula decimal, qualquer que seja o idioma do Civil.

## 2.186.0 - PAVIMENTO v0.1.0: solucao de pavimentacao por faixa (C3DPAVIMENTO), etapa 1, e MFREBAIXO v1.40.1

- Modulo novo, pedido de 19/12/2026. Etapa 1 = delimitar as areas das solucoes. Painel `C3DPAVIMENTO` (Trechos, Faixas, Solucoes, Pendencias, Configuracao; "?" e F1).
- `C3DPAVTRECHO`: os numeros das faixas aparecem em pe na vista atual; a faixa acende ao passar o cursor; clique nela, depois inicio e fim (ou digite a estaca: 27+15,40 ou 555,40m). A area fecha ao vivo enquanto o cursor anda e vira hachura na cor e no Hatch pattern da solucao, num layer por solucao.
- As faixas saem do desenho, sem alterar nada: topo do pavimento (link Pave1/PAVIMENTO1) e bordo (feature line Flange/GUIA) do Corridor, inclusive por data shortcut, e divisas da sinalizacao e bordo existente nos xrefs. Canteiros e ilhas ficam fora. Onde a divisa ou o bordo nao tem linha (travessia, cruzamento, boca de rua) as pontas sao ligadas e o vao entra em Pendencias.
- Bocas de rua, aberturas de canteiro e esquinas viram areas a parte (A1, A2...): solucao propria, ou unidas a faixa vizinha (`C3DPAVUNIR`). Limite "Do bordo existente": so a parte nova, entre o bordo existente e o bordo do pavimento.
- `C3DPAVNUMERAR` troca o numero de uma faixa; `C3DPAVAPAGAR`, `C3DPAVHACHURA`, `C3DPAVRELER`, `C3DPAVLAYER` (layer do xref por clique). Tudo gravado no proprio DWG.
- Os nomes de code mudam com o perfil do Civil (Metric x Brasil): a configuracao guarda a lista de equivalentes.
- MFREBAIXO v1.40.1: o calculo reserva da altura livre procurava os pontos so pelos nomes em ingles (Flowline_Gutter, Back_Curb); agora aceita FLUXO_SARJETA e FIM_GUIA (Corridor reconstruido no Civil 3D Brasil).
- Logica em `Modules/Pavimento/Calc` (sem AutoCAD) com testes em `tests/Pavimento.Calc.Tests`, incluindo a geometria real do KM 01 da Av. Waldyr Soeiro. Poligonos com a biblioteca Clipper2 (codigo em `Vendor/Clipper2`, licenca Boost).

## 2.185.0 - LAYOUTS v1.44.0: mapa-chave no padrao das janelas Windows e protecao contra erro em janela

- Pedido de 19/12/2026: a janela da previa do mapa-chave e a "Corredor no mapa-chave" seguem o padrao dos dialogos (DEVELOPMENT 8.1): Windows Forms nativo, abre do tamanho do conteudo, "?" na barra de titulo e F1, botoes no rodape a direita. A previa interativa e a mesma (arrastar, roda, titulo, north arrow, numeros), hospedada na janela nova (`KeyMapDialogos.cs`).
- Cores por layer: lista com caixa de marcar (os botoes valem para as marcadas), colunas Transparency e Lineweight; clique no quadrado de cor ou botao direito para uma layer so. "Base toda" e "Total" viraram caixas de marcar.
- Rotacao aceita angulo exato (antes arredondava para 0,5 grau); a numeracao das folhas aparece na previa na hora; a janela lembra tamanho e lugar ao fechar e reabrir.
- Corredor: uma lista por tipo (Feature lines, Links, Shapes) com "Todos".
- Erro em evento de janela do plugin (Windows Forms) vai para o log com a pilha e mostra um aviso curto, em vez da caixa "Microsoft .NET". Listas de marcar protegidas contra o aviso de marcacao que o Windows manda antes de a lista estar completa.

## 2.184.0 - LISPTOOLS v1.3.0: painel C3DLISP com ajuda no "?"

- Pedido de 18/12/2026 (lote 5). Nenhum comando nem comportamento mudou.
- Botao "?" ao lado de Localizar (e F1): como localizar, rodar (Enter/duplo clique), escolher entre comandos (botao direito) e o que e a marca LISP. Saiu do topo a contagem "n ferramentas" (vai na ajuda) e da dica o "(botao direito para escolher)".

## 2.183.0 - MFREBAIXO v1.40.0: painel de rebaixos com ajuda no "?" e nomes curtos

- Pedido de 18/12/2026 (lote 5). Nenhum comando nem comportamento mudou.
- Botao "?" ao lado de Localizar (e F1): uso da lista, da vista e as explicacoes da aba aberta (edicao do rebaixo, configuracao, avisos, travessias). Os paragrafos de explicacao sairam das abas.
- Nomes: Reler (era "Atualizar"), Rebuild automatico/manual, Hachuras em planta: ligar/desligar, Ajuda do calculo (linha de comando), Ate a borda da calcada, Lock na layer da hachura, Mostrar avisos, Grelha nos cantos sem rebaixo, Medidas, Forma, Viga no comeco da plataforma; detalhes nas dicas.

## 2.182.0 - SECAO v0.4.0: visualizador de secao com ajuda no "?" e nomes curtos

- Pedido de 18/12/2026 (lote 5). Nenhum comando nem comportamento mudou.
- Botao "?" ao lado de Localizar (e F1): uso da vista e da lista e as explicacoes da categoria aberta. Os paragrafos de explicacao das abas (cortes, comparacao, vista 3D, configuracao) foram para essa ajuda; o item informativo "Ctrl + arrastar" saiu do menu de rotulos.
- Nomes: Reler (era "Atualizar"), Profundidade dos fantasmas, Incluir fantasmas, Perspectiva, Automatica, Isolar, "Ocultos: n"; sem parenteses explicativos.

## 2.181.0 - VIARIO v0.18.0: painel com nomes tecnicos e ajuda no "?"

- Pedido de 18/12/2026 (lote 5): ajuda num botao e nomes curtos. Nenhum comando nem comportamento mudou.
- Botao "?" ao lado de Localizar (e F1): uso da vista, da lista, das recomendacoes, da concordancia vinculada e da atualizacao automatica. Sairam do painel o texto fixo da aba Recomendacoes, o "roda: zoom / arrastar / duplo clique" da barra da vista e o item informativo do menu de concordancia.
- Nomes: Consulta; Placas verticais SinC; Atrativos turisticos; Alargamento e taper; Dimension style; DIMSCALE; "Arrumar por clique..." (opcoes na dica).

## 2.180.0 - LAYOUTS v1.43.0: janelas do mapa-chave claras, nomes tecnicos e ajuda no "?"

- Decisao do Heyvid em 18/12/2026 ("So tema claro e textos"): as janelas do mapa-chave continuam em WPF com a previa interativa intacta (arrastar, roda, rotacao); so mudam cores, textos e ajuda.
- Janela do mapa-chave (Preview) e "Corredor no mapa-chave": tema claro fixo e Segoe UI; a previa mantem o fundo de desenho.
- Nomes: Lineweight, Transparency, North arrow, Posicao no papel, Viewport, Links, Shapes; sem parenteses de estado nos botoes ("Mascara (definida)", "Lugar no papel (falta)").
- Explicacoes da lateral foram para o botao "?" (e F1) e para as dicas; os avisos ficaram curtos, com o detalhe na dica.

## 2.179.0 - LAYOUTS v1.42.0: Explorador de layouts com nomes tecnicos e ajuda no "?"

- Pedido de 18/12/2026: termos do AutoCAD/Civil em ingles, nomes curtos sem parenteses explicativos, explicacao num botao de ajuda. Nenhum comando nem comportamento mudou.
- Botao "?" ao lado de Localizar (e F1): mostra os comandos da categoria e as notas da aba aberta. Os paragrafos de explicacao sairam das abas e foram para essa ajuda ou para as dicas dos campos.
- Categorias: "Pranchas do eixo" -> "Plan Production"; "Carimbo" -> "Title block". Abas: "Named page setup", "Plot settings", "Norte e escala", "Prancha", "Busca", "Title block".
- Nomes: North arrow, Annotation scale, Plot style table, Paper size, Display locked, VP Freeze, VP overrides, Importar layer properties, Importar/Copiar draw order, Lineweight, Preview; rodape "Atualizar" -> "Reler"; botoes sem contagem ("Inserir nas marcadas"); legenda da vista: Unlocked, Display locked, Off, Vista 3D, Marcada.
- Regra registrada no CLAUDE.md e em `docs/DEVELOPMENT.md` §8 e §8.1.

## 2.178.0 - IFC v1.7.0: janela do C3DIFC no padrao Windows (lote 4)

- Continuacao do pedido de 18/12/2026 (padrao `docs/DEVELOPMENT.md` §8.1). Exportacao, regras de marcacao e o JSON do projeto nao mudaram.
- `C3DIFC`: janela Windows Forms clara. Campos no alto (Arquivo, Projeto, Local, Alinhamentos, Data shortcuts, Opcoes em uma linha, Georreferenciamento com EPSG e ponto base), arvore com caixa por item (vazia, marcada ou parcial; clique na caixa, Espaco ou duplo clique no item), botoes Selecionar no desenho / Limpar outros objetos / Classes IFC..., Layers extras, resumo no rodape com Exportar e Cancelar. Explicacoes no `?` e nas dicas.
- Mapa-chave (KeyMapJanela, KeyMapCorredor) ficou como estava: a vista interativa e WPF; converter exige refazer o desenho e a edicao da vista (aguarda aval).

## 2.177.0 - REFERENCIAS v1.1.0 / IFC v1.6.0 / VIARIO v0.17.0: janelas no padrao Windows (lote 3)

- Continuacao do pedido de 18/12/2026 (padrao `docs/DEVELOPMENT.md` §8.1). Comportamento dos comandos nao mudou.
- `C3DREFERENCIAS`: janela Windows Forms com "Desenhos de origem" (Trocar origem..., Usar sugestao) e "Objetos referenciados" (Remover duplicadas); resumo e Reler no rodape; explicacao no `?`. Confirmacoes iguais as de antes.
- Classes IFC (botao do C3DIFC): tabela Windows (Exportar, Tipo, Nome, Classe IFC, Descricao, Observacao); Nome e Classe IFC sao listas que aceitam digitar; colunas na largura do conteudo.
- Viario: filtro de texto da coluna e "Nomear eixos pelos textos" viraram janelas nativas (layers com caixa e quantidade, opcoes com rotulos curtos e dicas, previa com caixa por eixo, botao Nomear). Enter na distancia procura.
- Log do plugin (C3DLOG / Ctrl+Shift+L) e janela de progresso: tema claro e fonte Segoe UI (escuro so nos paineis).

## 2.176.0 - LAYOUTS v1.41.0 / VIARIO v0.16.0 / CORRSPLIT v1.8.0 / DRENNUM v3.1: janelas no padrao Windows (lote 2)

- Continuacao do pedido de 18/12/2026 (padrao `docs/DEVELOPMENT.md` §8.1). Comportamento dos comandos nao mudou.
- `C3DREPLICAR` (e Remover): lista nativa com caixa por prancha e coluna Situacao (Origem / Ja tem copia); botoes Todas, Nenhuma, Do painel; Substituir e o resumo dos objetos no rodape. Shift/Ctrl + Espaco marca varias linhas.
- Malha, norte e escala (padrao do C3DMNE e do explorador): janela nativa com um grupo por item (caixa no titulo liga/desliga), rotulos curtos, explicacoes no `?`; botao Salvar.
- Filtro de coluna do painel de layouts: janela nativa abaixo do cabecalho (A → Z, Z → A, Localizar, lista com quantidade, Todos/Nenhum, Limpar filtro, Filtrar).
- Modelos de intersecao do Viario: Windows Forms (lista, vista do resultado, Secoes e Parametros); legenda das cores e instrucoes no `?`.
- `CORRSPLIT`: aparencia nativa, colunas em ingles como no Corridor Properties (Name, Start/End Station), botoes curtos, acao com o nome do modo (Copiar/Transferir), avisos de Corridor Surfaces no rodape e no `?`. Janela abre do tamanho da tabela.
- `DRENNUM`/`DRENNUMPREVIEW`: aparencia nativa, "Numero inicial" em grupo compacto, botao Recalcular, explicacao do diagrama no `?`.
- Base: `DialogoNativo` ganhou lista com caixas (`ListaMarcar`), linha que cresce com a janela (`Esticar`) e posicao inicial.

## 2.175.0 - UTILITARIOS v1.14.0 / LAYOUTS v1.40.0: janelas no padrao Windows (lote 1)

- Pedido do Heyvid em 18/12/2026: janelas de dialogo no padrao do `docs/DEVELOPMENT.md` §8.1 (Windows Forms nativa, clara, redimensionavel, do tamanho do conteudo, ajuda no `?` da barra de titulo, dica em cada controle), exceto Hydro, QTO e PEDs.
- Base comum nova: `UI/Common/DialogoNativo.cs` (monta a janela sem AutoCAD, para ser fotografada fora do Civil antes de entregar).
- `C3DBYBLOCK`: grupos Propriedades (Color, MTEXT color, Linetype, Lineweight, Transparency, Plot Style), Layer e Abrangencia; o resumo do que muda foi para o rodape (detalhe na dica); avisos de validacao em caixa de mensagem.
- `C3DMODULOS`: janela clara em duas colunas por categoria; contagem de comandos saiu do rotulo e foi para a dica (com a lista dos comandos); botoes Todos/Nenhum no rodape. Aplicar continua gravando e reconstruindo a Ribbon; agora ha Cancelar.
- C3DLAYOUT: lista de escolha (viewport de origem, layer state etc.), confirmacao de acao em lote ("O que vai acontecer", Executar/Cancelar, "Nao perguntar de novo"; Enter continua = Cancelar) e Desfazer (pontos de restauracao) viraram janelas nativas (`Modules/Layouts/LayoutDialogos.cs`). A explicacao do ponto de restauracao foi para o `?`.
- Comportamento dos comandos nao mudou.

## 2.174.3 - UTILITARIOS v1.13.3: coluna Origem da janela de xrefs na largura do nome mais comprido

- Conferencia da janela fora do Civil (2 e 12 xrefs): sem barras de rolagem, cabecalho, Comuns e botoes inteiros; so o nome longo da origem (ex. `Xref VR742-AP-SL22-...-R00_DLM (....dwg)`) aparecia cortado na lista. A coluna Origem agora abre com a largura do nome mais comprido (ate metade da tela).

## 2.174.2 - UTILITARIOS v1.13.2: janela de xrefs redimensionavel

- Pedido do Heyvid em 18/12/2026: a janela era fixa e pequena, com barras de rolagem e o cabecalho cortado. Agora abre do tamanho do conteudo (todos os xrefs e os nomes inteiros visiveis, ate o limite da tela) e pode ser redimensionada; a coluna `Origem` estica junto. A rolagem so aparece se houver xrefs demais para a tela.
- A caixa do rodape passou a se chamar "Non-XREF layers".

## 2.174.1 - UTILITARIOS v1.13.1: janela de xrefs, caixa marcada = copiar

- Correcao pedida pelo Heyvid em 18/12/2026: "marco so o que eu quero trazer". A coluna `Ignorar` virou `Copiar`: marcado, o xref recebe a formatacao da origem escolhida; desmarcado, a lista mostra `---` e as layers do xref ficam como estao. Xref sem sugestao de origem comeca desmarcado.

## 2.174.0 - UTILITARIOS v1.13.0: janela de xrefs em Windows Forms, aparencia nativa do Windows

- Pedido do Heyvid em 18/12/2026: "janela branca mesmo, modo escuro e pros menus"; "a janela do weed features funciona bem, quanto mais windows forms, melhor".
- A janela de correspondencia de xrefs (C3DCOPIARLAYERS e Importar VP overrides do C3DLAYOUT) foi refeita em Windows Forms, com controles nativos do Windows, tamanho ajustado ao conteudo e sem texto de explicacao solto. A explicacao completa abre no `?` da barra de titulo (ou F1); cada coluna e cada controle tem dica ao pousar o cursor.
- Colunas: `Ignorar` (caixa de marcar; marcada, a lista mostra `---` e as layers do xref ficam como estao), `Xref`, `Origem`, `Comuns`. Rodape: "Incluir layers sem xref" e os botoes Copiar/Aplicar e Cancelar.
- Regra para janelas novas de dialogo: Windows Forms com aparencia nativa; o tema escuro fica para os paineis.

## 2.173.1 - UTILITARIOS v1.12.1: janela de xrefs sempre clara

- Pedido do Heyvid em 18/12/2026: janela de dialogo branca; o tema escuro fica so para os paineis/menus. A janela do C3DCOPIARLAYERS e dos VP overrides usa sempre o tema claro.

## 2.173.0 - UTILITARIOS v1.12.0: janela de xrefs mais enxuta, com caixa de marcar por xref

- Pedido do Heyvid em 18/12/2026: a janela do C3DCOPIARLAYERS e dos VP overrides do C3DLAYOUT estava grande demais para o que faz.
- Saiu o paragrafo de explicacao do topo: a explicacao fica no botao `?` (clique ou cursor em cima) e nos tooltips dos cabecalhos. A janela se ajusta a quantidade de xrefs (altura pelo conteudo, ate 560).
- "Nao copiar" saiu da lista: cada xref tem uma caixa de marcar; desmarcado, a lista mostra `---` e o xref fica como esta. Marcado, volta a ultima origem escolhida.
- Cabecalhos: "Xref neste desenho", "Origem", "Em comum". A caixa das layers proprias virou "Incluir layers nao-xref".

## 2.172.0 - LAYOUTS v1.39.0 / UTILITARIOS v1.11.0: Importar VP overrides com correspondencia de xrefs; nomes tecnicos para os dois comandos

- Pedido do Heyvid em 18/12/2026: a mesma lista de escolha de xref do C3DCOPIARLAYERS no "Importar layer state de outro DWG" do C3DLAYOUT, e nomes que deixem clara a diferenca entre os dois, em termos tecnicos.
- "Importar layer state de outro DWG" passa a se chamar **Importar VP overrides de outro DWG** (VP Freeze e VP overrides de uma viewport, aplicados nas viewports marcadas). Depois de escolher o arquivo e a viewport de origem, se este desenho tiver xrefs abre a janela de correspondencia: cada xref daqui escolhe de qual xref da origem vem o VP Freeze e os VP overrides (ou "Nao copiar"). O layer state do AutoCAD so casa layers de nome igual (`XREF|LAYER`); para xrefs de nomes diferentes o plugin grava o VP Freeze e os overrides (Color, Linetype, Lineweight, Plot Style, Transparency) layer a layer, depois do layer state. Xrefs marcados "Nao copiar" voltam ao que eram antes.
- "Estado das layers de outro DWG" passa a se chamar **Importar propriedades de layer de outro DWG** (C3DCOPIARLAYERS: propriedades globais do Layer Properties Manager; VP overrides nao mudam). Dicas e janela com os mesmos termos.
- A logica da correspondencia saiu do comando para `Utilitarios/XrefMapeamento.cs` (usada pelos dois); a escolha de cada xref e lembrada pelos dois comandos enquanto o Civil esta aberto.

## 2.171.0 - UTILITARIOS v1.10.0: C3DCOPIARLAYERS copia a formatacao entre xrefs diferentes, com lista

- Pedido do Heyvid em 18/12/2026: um DWG usa um xref e outro DWG usa outro xref, com as mesmas layers; antes o comando so casava xrefs que apontassem para o mesmo arquivo.
- Depois de escolher o arquivo de origem abre uma janela: cada xref deste desenho numa linha, com uma lista "Copiar formatacao de" (os xrefs da origem, as layers proprias do arquivo de origem ou "Nao copiar") e quantas layers tem o mesmo nome. Sugestao: a escolha anterior; senao o xref do mesmo arquivo; senao o xref da origem com mais layers de mesmo nome (30% ou mais). `BASE|EIXO` na origem vale para `OUTRO|EIXO` aqui; linetypes de xref seguem a mesma troca.
- "Layers proprias do arquivo de origem" serve para pegar a formatacao direto do DWG do xref (layer `EIXO` de la vale para `XREF|EIXO` aqui).
- A pergunta `[Xrefs/Todas]` da linha de comando virou a caixa "Layers deste desenho (pelo nome)" na janela.

## Build 18/12/2026 - C3DPassagemRampa.dll deixa de ser gerada

- Pedido do Heyvid em 18/12/2026: parar de gerar a DLL avulsa do rebaixo a cada entrega.
- O projeto `src/C3DPassagemRampa` saiu do `Civil3D2026Plugin.sln`: `dotnet build Civil3D2026Plugin.sln` (e `tools\Build.ps1`) agora compila e entrega so a `Civil3D2026Plugin.dll`. Nada muda dentro do plugin (versao continua 2.170.0).
- O projeto continua no repositorio (pode ser compilado a parte) e as copias antigas no Drive e na pasta `dll` da FDX nao foram apagadas.

## 2.170.0 - FEATURE LINES: C3DELEVPERFIL, concordancia vertical por tangentes com previa ao vivo

- Pedido do Heyvid em 16/12/2026: "determinar as tangentes, clicar na tela e puxar o cursor, com um preview ao vivo de como vai ficar a feature".
- A opcao `Curve` saiu de `Specify option` e foi para o primeiro prompt (`Specify the start point or [All/Curve/Undo]`), no lugar da versao da 2.169.0 (PIV dentro do trecho e comprimento digitado). Agora: duas tangentes, cada uma por dois pontos da linha clicados no perfil; o encontro e o PIV. Puxando o cursor, a distancia ate o PIV e a metade do comprimento da curva (parabola simetrica, limitada aos extremos das tangentes); a previa amarela acompanha o cursor e as marcas vermelhas mostram onde cada ponto vai parar. Clique aplica; `Length` digita o comprimento.
- Ao aplicar, os pontos entre os extremos das tangentes vao para tangente + curva + tangente, e a curva ganha pontos de elevacao novos no intervalo pedido (padrao 1 m; 0 = nenhum), inclusive no inicio e no fim dela. O `Undo` do comando desfaz tudo.

## 2.169.0 - FEATURE LINES: C3DELEVPERFIL ganha a opcao Curve (concordancia vertical)

- Pedido do Heyvid em 16/12/2026: fazer concordancias no perfil da feature line.
- Nova opcao `Curve` em `Specify option`: dentro do trecho escolhido, o PIV e o ponto com a maior mudanca de rampa (Enter) ou o clicado. Inicio, PIV e fim mantem a elevacao; as rampas de entrada e saida viram tangentes retas e, numa extensao L centrada no PIV, os pontos seguem a parabola simetrica. Pede o comprimento L (ou `K`; padrao = o ultimo usado ou o maior que cabe) e o espacamento dos pontos novos; cria pontos de elevacao no PCV, no PTV e a cada espacamento. Mostra rampas, A, concava/convexa, K e elevacoes do PCV/PTV.
- O `Undo` dentro do comando agora desfaz tambem edicoes que criaram pontos.

## 2.168.0 - FEATURE LINES: C3DELEVPERFIL ganha a opcao Profile (trecho paralelo ao greide de referencia)

- Pedido do Heyvid em 16/12/2026: no QUICKPROFILE de um bordo existente ele desenha o greide de projeto no mesmo profile view e quer que o trecho escolhido da feature line siga esse greide com declividade constante.
- Nova opcao `Profile` em `Specify option`: escolhe o perfil de referencia (padrao: o unico perfil de layout do profile view, ou o ultimo usado), pede a declividade (%) da referencia ate a feature line e a distancia horizontal entre as duas, ou `Difference` para digitar a diferenca de elevacao direto. Cada ponto do trecho = elevacao da referencia na mesma estaca + diferenca. Mostra a diferenca atual no ponto inicial; pontos fora da referencia ficam como estao e sao avisados. Undo do comando vale.

## 2.167.0 - REFERENCIAS v1.0.0: C3DREFERENCIAS troca a origem dos data shortcuts e remove duplicadas

- Pedido do Heyvid em 16/12/2026: ao copiar o desenho para uma nova revisao (ex. RTA_CBMT_GEO_SEC_R00 -> R02), as referencias continuam apontando para o arquivo da revisao anterior (..._IMP_R00.dwg) e ficam quebradas; criar as referencias de novo faz o Civil gerar copias "RUA 01 (1)", "RUA 02 (1)"...
- Novo comando `C3DREFERENCIAS` (janela): lista os desenhos de origem das referencias (encontrado ou nao, quantos objetos) e os objetos referenciados (situacao, origem, perfis).
- **Trocar origem...** aponta todas as referencias de um desenho de origem para outro DWG de uma vez (RepairBrokenDRef do Civil). **Usar sugestao** faz isso com o arquivo da revisao do desenho atual (..._IMP_R00 vira ..._IMP_R02, na pasta do desenho, na da origem ou na pasta irma R02).
- **Remover duplicadas**: acha as copias com "(n)" do mesmo objeto; fica a que tem algo ligado (corredor, sample lines, profile view...) e sai a outra, com os perfis dela; a que fica volta ao nome sem "(n)". Se as duas tem objetos ligados, nao mexe e diz o que esta ligado em cada uma. Confirmacao antes; U desfaz.
- Tudo registrado no log (C3DLOG): origem, handle e situacao de cada referencia e o que esta ligado a cada copia.

## 2.166.0 - MFREBAIXO v1.39.0 / PassagemRampa v1.37.0: travessia perpendicular entre rebaixos desalinhados

- Pedido do Heyvid em 15/12/2026: com os rebaixos desalinhados ao longo da pista, o `MFTRAVESSIA` so fazia a travessia obliqua (ou levava os rebaixos para o mesmo eixo pela opcao escondida `esConsa`). Agora, logo depois do clique no segundo rebaixo, o comando pergunta a forma: **Perpendicular** (plato retangular perpendicular a pista, cobrindo os dois rebaixos, faixa de pedestres reta; os rebaixos ficam onde estao), **Obliqua** (eixo de um rebaixo ao outro, como antes), **Mista** (rampas perpendiculares, so a faixa inclinada; a antiga "esconsa com rampas perpendiculares") ou **Alinhar** (os rebaixos vao para o mesmo eixo, o corredor muda). A ultima escolha fica como padrao. Rebaixos alinhados (ate 0,30 m) seguem sem a pergunta.
- Na lista de opcoes, `esConsa` virou `Forma`. A forma fica gravada na travessia (Refazer e o painel mantem); no painel, a caixa "rampas perpendiculares" virou a lista **Forma** (perpendicular/obliqua/mista).
- Painel: "Aplicar e redesenhar" mantem triangulos e os dados do braco de cruzamento pelos cliques (antes se perdiam ao aplicar).

## 2.165.0 - LAYOUTS v1.38.0: numeros das folhas na previa do mapa-chave, arrastaveis

- Pedido do Heyvid em 11/12/2026: os numeros 001/002 e 002/002 saiam encavalados e, movidos no layout, voltavam ao lugar padrao quando o mapa atualizava. Agora a previa da janela mostra os numeros das folhas onde vao sair; arraste cada um para o lugar certo e "Aplicar nas pranchas" grava a posicao (no Model, vale em todas as pranchas e nas atualizacoes). "Posicoes padrao" volta titulo, seta e numeros ao automatico.

## 2.164.5 - LAYOUTS v1.37.9: botao Fechar do mapa-chave volta a fechar

- Relato do Heyvid em 11/12/2026: o botao "Fechar" da janela do mapa-chave nao fazia nada. Desde que a janela ficou sem modo (2.158.0), o "IsCancel" do WPF nao fecha mais sozinho. Agora Fechar e Esc fecham a janela. Os botoes Aplicar/Apagar/Fechar ficam fixos embaixo da lateral, sempre visiveis mesmo com a janela baixa.

## 2.164.4 - LAYOUTS v1.37.8: numero da folha no mapa-chave vai na viewport de planta

- Relato do Heyvid em 11/12/2026 (Nelio Cerqueira): o numero das folhas continuava sem sair. O log mostrou a causa: cada prancha tem a viewport do perfil, que tambem e "em planta" (olha o profile view no Model) e era maior que a da planta; o numero ia para ela, longe do mapa, e era descartado. Agora o numero vai na maior viewport que aparece dentro do mapa.

## 2.164.3 - LAYOUTS v1.37.7: numero da folha no mapa-chave quando a folha passa da mascara

- Relato do Heyvid em 11/12/2026 (Nelio Cerqueira): o mapa-chave nao punha o numero das folhas. O numero so entrava se o centro da viewport ficasse dentro da mascara; folha em parte fora ficava sem numero. Agora o numero vai na parte da folha que fica dentro da mascara; folha toda fora continua sem numero e o log avisa (sinal de mascara de outra area, ex. desenho copiado de outro projeto).

## 2.164.2 - LAYOUTS v1.37.6: feature lines do corredor no mapa-chave nao atravessam mais a hachura

- Relato do Heyvid em 11/12/2026 (Levindo Coelho): no mapa-chave as feature lines do corredor atravessavam a hachura do pavimento. A linha ligava o ultimo ponto de uma regiao ao primeiro da proxima, cruzando o vao entre elas (cruzamentos). Agora a linha quebra onde nao ha regiao entre dois pontos seguidos (pela estaca no alinhamento da baseline) e onde o salto e muito maior que o espacamento normal dos pontos.

## 2.164.1 - LAYOUTS v1.37.5: explorador mostra a parte do nome que muda entre as pranchas

- Relato do Heyvid em 11/12/2026 (Levindo Coelho): na lista de viewports todas as linhas pareciam a mesma prancha, porque os nomes longos (VR742-PB-SL20-GEO-PLA-001-R00, -002-R00...) cortavam na coluna. Agora a coluna Layout mostra so o que muda depois do comeco comum (ex. "...001-R00  #1"); o nome inteiro continua no cabecalho e nas propriedades.

## 2.164.0 - FEATURE LINES: C3DELEVPERFIL, elevacoes de varios pontos da feature line pelo perfil

- Pedido do Heyvid em 10/12/2026: editar de uma vez a elevacao de varios pontos de uma feature line, escolhendo o trecho no profile view (o do `QUICKPROFILE` ou outro), com a selecao do Set Grade/Slope Between Points e as marcas do preview do `C3DWEEDFEATURES`.
- `C3DELEVPERFIL` (Ribbon, grupo Feature Lines): clique no profile view (ou no perfil, ou na feature line); a feature line que segue o alinhamento do profile view e achada sozinha. Depois `Specify the start point or [All/Undo]` e `Specify the end point`, clicando no perfil (vale o ponto de estaca mais proxima) ou em planta. Todos os pontos ganham a marca (triangulo = PI, circulo = ponto de elevacao; verde, e vermelho no trecho), no perfil e em planta, e o trecho acompanha o cursor.
- Opcoes do trecho: `Grade` (igual ao `SETFEATUREGRADE`: elevacao do inicio, depois rampa em %, `Slope`, `Elevation` ou `Difference` do fim, com os pontos do meio interpolados pela distancia em planta), `Elevation` (todos na mesma elevacao), `Raise` (sobe/desce), `Flatten` (`Elevation` ou `Grade` constante, como no Elevation Editor) e `Surface` (elevacoes da superficie). Prompts e linhas de situacao copiados do recurso do Civil (`AeccLandCoreRes.dll`).
- Conferido sem tela (accoreconsole): 4 casos do `SETFEATUREGRADE` nativo e o plugin deram o mesmo resultado; tambem trecho invertido, clique em planta, linha com arco, linha fechada, feature line que nao segue o alinhamento (projetada), `Undo` dentro do comando e `U` depois (desfaz tudo).
- Rapido: `SetPointElevation` um por um leva 21 s numa linha de 800 pontos de elevacao; os pontos de elevacao do trecho saem e voltam em lote com a elevacao nova (805 pontos em 0,09 s, mesma posicao) e so os PIs sao gravados um por um. Erro no meio aborta a transacao: a feature line fica como estava.

## 2.163.1 - FEATURE LINES: C3DWEEDFEATURES apaga os pontos de elevacao de uma vez (era lento)

- Heyvid em 10/12/2026: "ficou identico", "so ta lento mesmo". No desenho dele (34 feature lines, 5576 vertices) o OK levou 8 minutos para tirar 3562 vertices: apagando um por um, o Civil refaz a feature line inteira a cada ponto.
- Os pontos de elevacao de cada feature line agora saem numa chamada so (`DeleteElevationPoints`): no teste, 400 pontos de uma linha de 800 cairam de 15 s para 0,04 s. Os PIs (so com a caixa "Weed only elevation points" desligada) continuam um por um, porque a API nao tem remocao de PI em lote.
- PI e ponto de elevacao passam a ser separados pela posicao em planta; casando as duas listas em sequencia, em algumas linhas os PIs eram tratados como ponto de elevacao e o Civil recusava apagar (49 vertices recusados no desenho dele, nada apagado errado).
- O log registra o tempo da remocao.

## 2.163.0 - FEATURE LINES: C3DWEEDFEATURES, copia do Weed nativo com "Weed only elevation points"

- Pedido do Heyvid em 10/12/2026: "uma copia, fiel e exata" do `WEEDFEATURES`, so com uma opcao a mais para tirar apenas pontos de elevacao (o nativo trata PI e ponto de elevacao juntos).
- `C3DWEEDFEATURES`: mesmos prompts (um objeto, Multiple, Partial), janela Weed Vertices com as medidas e os textos do recurso do proprio Civil, contagem ao vivo, botao de medir o comprimento no desenho, Help, e o preview do nativo (triangulo = PI, circulo = ponto de elevacao; verde fica, vermelho sai). Vale para feature lines, polilinhas e polilinhas 3D.
- A regra de remocao foi medida no comando nativo (rodado sem tela em ~60 casos) e a do plugin da o mesmo resultado em todos: Close Point Removal primeiro (PIs entre si; depois os pontos de elevacao de cada trecho, que perdem para o PI vizinho), depois os fatores marcados, todos juntos (deflexao em planta, diferenca de rampa pela corda, distancia em planta entre o vertice mantido anterior e o seguinte). Arco conta como corda.
- Caixa **Weed only elevation points** (ligada por padrao, lembrada): nenhum PI sai. Valores iniciais lidos dos settings do comando nativo no desenho e gravados la no OK. `U` desfaz.
- Na Ribbon, grupo Feature Lines.

## 2.162.4 - LAYOUTS v1.37.4: codigo da prancha aceita a faixa de pranchas no nome do arquivo

- Pedido do Heyvid em 10/12/2026: o DWG que guarda todas as pranchas leva a faixa antes da revisao (`VR742-PB-SL11-GEO-PLA-001-006-R00`), e o carimbo de cada prancha mostra o codigo so com o numero dela (`...-PLA-005-R00`). O `C3DPRANCHACODIGO` agora troca a faixa pelo numero da prancha; antes sairia `...-001-005-R00`.

## 2.162.3 - IFC v1.5.4: sarjeta recriada do solido nao sai mais como Camada (IfcCourse)

- Revisao do `VR742-PB-SL11-GEO-PLA-R00.ifc` (Sinfronio, 10/12/2026): a exportacao da Autodesk descartou as 55 sarjetas (code Sarjeta com estilo de shape "Basic" no Code Set); o plugin recriou 51 do solido do corredor, mas 12 sairam IfcCourse na cor da base, porque sem peca do mesmo code no .ifc a classe era copiada da peca vizinha (a BASE).
- `IfcSolidFix`: peca acrescentada sem outra do mesmo code no .ifc recebe a classe do mapeamento por code (SARJETA = IfcKerb) e a cor de uma peca dessa classe na mesma subassembly; ao trocar de classe o PredefinedType e zerado.
- Resumo da exportacao: lista as pecas acrescentadas por code e sugere o `C3DCODESETIFC` quando um code foi omitido em muitas pecas.
- C3DPassagemRampa v1.36.5 (compila os mesmos arquivos do IFC).

## 2.162.2 - LAYOUTS v1.37.3: numeracao do mapa-chave independente do NP

- Pedido do Heyvid em 09/12/2026: o mapa-chave e a numeracao das pranchas (NP) sao comandos distintos; o mapa nao le mais nada do carimbo nem dos textos marcados pelo NP.
- Janela do mapa-chave, "Numeracao das folhas": "Numero e total" (sequencia propria do mapa, com Total, Algarismos e Primeira folha) ou "Nome da aba". A opcao do painel "Numero/total vindos dos textos marcados do carimbo" saiu.

## 2.162.1 - LAYOUTS v1.37.2: mapa-chave le so os numeros do texto do carimbo

- Relato do Heyvid em 09/12/2026: com "Do carimbo do layout", a folha saia "PRANCHA: 005/006/006". O texto marcado pela numeracao (NP > Configurar sem terminar) era o texto inteiro do carimbo, e o mapa usava ele todo como numero e ainda somava o total. Agora o mapa pega so os numeros do texto (005 e 006); o Total digitado na janela vale sobre o do carimbo.

## 2.162.0 - LAYOUTS v1.37.1: mapa-chave nao estraga mais o DWG com xref (erros ao abrir / RECOVER)

Relato do Heyvid em 09/12/2026: o DWG da Sinfronio abria sempre com "2096 errors were found in the drawing file during open"; o RECOVER achava 326 erros e apagava 1048 objetos.

- Causa: o mapa-chave copiava para o bloco `C3D_MAPACHAVE` hachuras e curvas explodidas dos xrefs ainda ligadas ao desenho do xref (layer `XREF|nome`, linetype, contorno da hachura). O arquivo salvo assim ficava com 1048 hachuras ilegiveis e outras com layer invalida. Os objetos apagados pelo RECOVER eram so desses, dentro do bloco do mapa; nada do projeto se perdia.
- Correcao: toda hachura da base e refeita no bloco so com os lacos, o padrao e a cor (`HachuraLimpa`); layer e linetype de xref ou de outro desenho sao trocados por uma layer daqui (mesmo nome sem o prefixo do xref, ou a `MAPA_CHAVE_BASE`), mantendo a cor que o objeto tinha pela layer do xref (`AcertarLayer`, `Sanear`). O teste antigo pelo banco de dados do id nao pegava as pecas explodidas de xref.
- Para consertar um DWG ja afetado: abrir com RECOVER, carregar esta versao, refazer o mapa-chave (Aplicar) e salvar.
## 2.161.0 - LAYOUTS v1.37.0: numeracao das folhas do mapa-chave na janela; comando RENUMERARLAYOUT

Pedidos do Heyvid em 09/12/2026.

- Mapa-chave: a numeracao propria pulava numeros (usava a posicao da aba entre todos os layouts, inclusive os que nao aparecem no mapa). Agora numera 1, 2, 3... so as folhas que aparecem no mapa, na ordem das abas.
- Janela do mapa-chave, secao "Numeracao das folhas": "Do carimbo do layout" (numero e total dos textos marcados no carimbo) ou "Propria"; Total (vazio = automatico, numero da ultima folha); Algarismos (1 a 4: 1/4, 01/04, 001/004); Primeira folha. Vale ao "Aplicar nas pranchas".
- Novo `RENUMERARLAYOUT`: sem janela, pergunta o prefixo, a quantidade de algarismos e o numero inicial e renomeia todas as abas na ordem (ex. PLA-001, PLA-002...). Mostra a primeira e a ultima troca e pede confirmacao; U desfaz.

## 2.160.0 - LAYOUTS v1.36.0: codigo de cada prancha no carimbo (C3DPRANCHACODIGO)

Pedido do Heyvid em 09/12/2026 (BRT Amazonas, codificacao `VR742-PB-SL11-GEO-PLA-001-R00`): o campo ao lado do carimbo mostrava o nome do arquivo, igual em todas as pranchas; deve mostrar o codigo de cada prancha, copiado do nome da aba.

- Novo comando `C3DPRANCHACODIGO` (Ribbon, Layouts > Codigo da prancha): acha em todas as pranchas o texto do carimbo com o campo do nome do arquivo (ou pede um clique nele, e pega o texto na mesma posicao das outras pranchas) e troca por um campo ligado ao nome da aba daquela prancha. O campo aponta para a propria aba, entao fica certo em todas mesmo com outra aba aberta, e acompanha se a aba for renomeada.
- Abas ainda sem o codigo (ex.: `01`, `02`): o comando lista o que vai mudar e oferece renomear para o nome do arquivo com o sequencial antes da revisao (arquivo `VR742-PB-SL11-GEO-PLA-R00`, aba `01` vira `VR742-PB-SL11-GEO-PLA-001-R00`). Responder `Nao` liga o campo sem renomear.
- Funciona com o carimbo em layer travada. Tudo numa operacao: `U` desfaz.
## 2.159.0 - PERFIS v1.0.0: copiar perfil para outro alinhamento (C3DCOPIARPERFIL)

Pedido do Heyvid em 09/12/2026: copiar o perfil de um alinhamento para outro ja editavel (o perfil sobreposto nativo nao e editavel).

- Novo comando `C3DCOPIARPERFIL` (Ribbon, Geral > Copiar perfil, icone novo): clique no perfil de origem (na vista de perfil; ou na vista/alinhamento e escolha o perfil na lista), depois no alinhamento de destino (ou numa vista de perfil dele).
- Cria um perfil de layout comum no destino, com os PVIs e as curvas verticais (parabola simetrica, assimetrica e circular), mesmo estilo e layer da origem. Perfis de superficie/sobrepostos sem PVIs viram PVIs nos vertices.
- Correspondencia das estacas: `Projecao` (padrao; ponto da origem em planta levado ao destino, para bordos, offsets e paralelos), `Estaca` (mesma estaca, com diferenca opcional) ou `Proporcional` (estica no comprimento do destino). Opcao de somar uma diferenca de elevacao.
- Corta no inicio/fim do alinhamento de destino com um PVI na elevacao da origem; curva que ficaria cortada vira PVI simples (avisado no fim e no `C3DLOG`). Tudo numa operacao: `U` desfaz.

## 2.158.1 - LAYOUTS v1.35.1: seta do norte do mapa-chave em layer propria

- Pedido do Heyvid em 04/12/2026: a seta do norte do mapa-chave vai para a layer `MAPA_CHAVE_NORTE` (antes ficava na `MAPA_CHAVE_TEXTO`, junto com o titulo e os textos das folhas). Vale ao aplicar o mapa de novo.

## 2.158.0 - LAYOUTS v1.35.0: mapa-chave sem zoom fugindo, espessura por layer, ordem do desenho, janela livre

Pedidos do Heyvid em 04/12/2026 depois da 2.157.0.

- Zoom out ainda ia longe: o log mostrava a base indo ate a origem do Model no papel (um ponto em 0,0 que a extensao do objeto nao acusava). A limpeza do bloco da base agora confere tambem os vertices de polilinhas e os lacos das hachuras; e, se a base inserida ainda passar do lugar no papel, o plugin tira do bloco o que esta longe e registra no log o tipo e a layer (antes so avisava).
- Espessura de linha por layer: na secao "Cores", escolha a espessura (mm) e clique "Espessura" para as layers selecionadas. Vale sobre a espessura da base toda; "Originais" e o "x" voltam ao original.
- Ordem de desenho: corredor e objetos da base entram no mapa na mesma ordem de desenho (o que fica por cima) do Model. Antes o corredor ia sempre para tras.
- A janela do mapa-chave nao trava mais o AutoCAD: o explorador de pranchas e o desenho continuam usaveis com ela aberta. Os botoes que pedem clique no desenho (Base, Corredor, Mascara, Espessura, Lugar, Vista) fecham a janela, fazem a pergunta e ela volta sozinha.

## 2.157.0 - LAYOUTS v1.34.0: base do mapa-chave igual a vista escolhida (Model ou viewport)

Pedido do Heyvid em 04/12/2026: a base deve ir para o mapa identica ao que ele ve na vista escolhida (Model, viewports), inclusive xref com cores de layer trocadas, layers desligadas e congeladas; depois ele ajusta.

- Janela do mapa-chave, botao "Vista: Model..." / "Vista: viewport...": clique na borda de uma viewport (ou Model). A base copia essa vista: objetos em layer desligada ou congelada (e congelada so naquela viewport) ficam fora do mapa e da previa; cor, linetype, espessura e transparencia trocadas so na viewport (VP overrides) passam para os objetos. Cores de layer do xref trocadas no desenho ja valiam (layers do xref ficam na cor do desenho). Depois disso a secao "Cores" ajusta o que quiser.
- O log conta quantos objetos ficaram de fora por layer oculta.

## 2.156.0 - LAYOUTS v1.33.1: selecionar no desenho o bloco da seta do norte

Pedido do Heyvid em 04/12/2026 (feito pelo Gemini): poder clicar no bloco desejado direto no desenho, com um botao igual ao do Civil 3D (caixa de selecao verde + cursor), em vez de procurar o nome na lista.

- Explorador de layouts > Viewports > Norte e escala grafica: botao com icone de selecao verde e cursor ao lado do campo "Bloco". Ao clicar nele, basta clicar no bloco no desenho (funciona com bloco normal ou dinamico; se clicar numa rosa dos ventos padrao volta ao padrao; rejeita xref e bloco anonimo). O nome ja entra selecionado no campo do painel e fica lembrado.
- Comando `C3DNORTE` tambem ganhou as opcoes `[Bloco]` (selecionar no desenho) e `[Padrao]` (voltar a rosa dos ventos).

## 2.155.0 - LAYOUTS v1.33.0: seta do norte com bloco proprio

Pedido do Heyvid em 04/12/2026 (feito pelo Gemini): poder cadastrar um bloco dele como seta do norte, no lugar da rosa dos ventos Arrow10 padrao.

- Explorador de layouts > Viewports > Norte e escala grafica: novo campo "Bloco" com "Rosa dos ventos padrao" e os blocos do desenho aberto. A escolha fica lembrada (`norte_bloco` em `%APPDATA%\Civil3D2026Plugin\layouts_painel.txt`) e vale para o C3DNORTE, "Inserir nas viewports marcadas", o conjunto norte/escala/malha e a seta do mapa-chave.
- O bloco dele nao e alterado: o plugin cria um envelope `C3D_NORTE_<nome>` com o bloco escalado para 1 de altura e centrado, entao a Altura (mm), o canto, o afastamento e o "Girar todos pelas viewports" funcionam igual. Se ele editar o bloco, o envelope e reajustado na proxima insercao.
- A seta deve estar desenhada apontando para cima (+Y) no bloco. Se o desenho aberto nao tem o bloco escolhido, entra a rosa dos ventos padrao e a mensagem avisa.
- A previa da janela do mapa-chave continua mostrando a seta padrao (so o desenho usa o bloco).

## 2.154.0 - LAYOUTS v1.32.1: mascara do mapa-chave corta hachuras e objetos em layer travada

Pedido do Heyvid em 03/12/2026: hachuras do mapa-chave apareciam muito longe ("conteudo longe do lugar do mapa", base ate 1.100 km no papel).

- Causa 1: hachura da base (ex. do xref) entrava inteira quando o centro dela estava dentro da mascara, mesmo passando muito do contorno. Agora a hachura que passa do contorno e cortada laco a laco; so a parte de dentro vai para o mapa.
- Causa 2: objetos copiados em layers travadas (ex. layers do xref) nao podiam ser abertos para escrita, entao a varredura que tira o que fica fora do contorno e a pintura das cores escolhidas pulavam esses objetos em silencio. Agora abrem mesmo em layer travada (some o que esta longe e as cores por layer pegam em todos).

## 2.153.0 - LAYOUTS v1.32.0: mapa-chave, lista de layers com Shift/Ctrl e separada por base

Pedido do Heyvid em 03/12/2026.

- Lista de layers da secao "Cores" agora seleciona varias com Shift/Ctrl (e "Selecionar todas" / Ctrl+A), no lugar das caixinhas.
- Botao "Separar por base": mostra as layers agrupadas por objeto da base (xref, bloco, corredor). A cor e a transparencia continuam valendo para a layer inteira.
- Botoes mais curtos: "Cor...", "% transparencia", "Originais" (valem para as layers selecionadas).

## 2.152.0 - MFREBAIXO v1.38.3 / PassagemRampa v1.36.4: faixa do cruzamento alinhada com o eixo da via

Cruzamento da Boaventura (03/12/2026): a faixa do braco norte (R07/R08) saia girada 15,5 graus em relacao a via.

- Causa: a direcao das listras vinha do meio-fio medido 0,5 m antes e depois do clique. No braco norte os dois cliques caem bem no inicio do meio-fio da Jose Goncalves, onde ele emenda na curva da esquina; a medida pegava a curva e a faixa inteira girava.
- Agora, no MFTRAVESSIACRUZAMENTO (cliques), a direcao do braco vem do eixo da via: o alinhamento principal da pista (baseline do proprio meio-fio, se for de alinhamento; senao o alinhamento de corredor mais perto do clique, ate 15 m, na mesma direcao). Sem alinhamento, a baseline do meio-fio. A faixa fica um retangulo reto na via, listras no sentido dos carros, e so e recortada pela borda clicada. O log mostra de onde veio a direcao e quanto ela difere da antiga.
- Conferido numa copia do desenho com os 8 cliques dele (listra x perpendicular da borda): braco norte de 15,5 para -0,1 grau; os outros 3 bracos ficaram como estavam (-0,1 / 0,7 / 0,8 grau). Rampas, triangulos, plato e grelhas sem mudanca.
- CORRSPLIT 1.7.0 (da 2.151.0, feita na nuvem) nao compilava aqui (`IsValidStation` nao existe na API do Civil 2026): agora a estaca do override e procurada so na lista de estacas da regiao. Esta e a primeira DLL com o CORRSPLIT 1.7.0.

## 2.151.0 - CORRSPLIT v1.7.0: regioes com overrides de secao

CORRSPLIT do Heyvid em 03/12/2026 cancelou porque a regiao 'TRECHO - 01' tinha overrides de secao.

- Overrides de parametro por estaca (valores de subassembly mudados no Section Editor / Corridor Properties) agora sao copiados para o corredor novo, na mesma estaca e na mesma subassembly. Depois do Rebuild o comando confere cada valor; o que nao ficar igual vai para o aviso e para o log. No modo Transferir, qualquer override que nao copie cancela tudo (nada e removido da origem).
- Geometria editada no Section Editor nao tem como ser recriada pela API: a janela avisa quais regioes tem e pede confirmacao; essas estacas ficam com a secao calculada no corredor novo.
- Janela: coluna Overrides (estacas com override por regiao).
- Selecionar regiao no desenho: agora fica no desenho ate Enter/ESC, cada clique mostra na linha de comando "Marcada"/"Desmarcada" com o nome da regiao (e os overrides dela), e clique fora de um contorno avisa. Antes cada clique voltava para a janela sem mensagem e repetir o clique na mesma regiao a desmarcava.
- Erro de cancelamento mais curto na linha de comando (detalhes no C3DLOG).

## 2.150.0 - IFC v1.5.3 / PassagemRampa v1.36.3: rebaixo no meio-fio curvo do canto e exportacao depois de Substituir

IFC da Boaventura reexportado pelo Heyvid em 03/12/2026 (15:53): o R05 (canto oeste) saiu sem a peca do meio-fio (GUIA, MF_T30) separada como rebaixo; e a primeira tentativa (15:52) parou com "eInvalidInput".

- Rebaixo no meio-fio do canto: a peca do meio-fio do canto e um solido so (126 a 147 m, curva da esquina). O plano na estaca exata do fim do R05 (138,123) caia em cima de uma secao do corredor e o AutoCAD recusava o corte; o trecho do R05 ficava grudado no vizinho, o centro caia fora do rebaixo e a peca saia sem marca (ja acontecia no IFC das 15:29). Agora, se o plano passa dentro do pedaco e nao corta, tenta 2 mm e 1 cm ao lado; e cada parte solta depois do corte e classificada sozinha. Conferido numa copia do desenho dele (gravado as 14:49): GUIA separada nos 8 rebaixos do cruzamento (antes faltava o R05).
- Exportacao: objeto apagado ou substituido na lista (ex. logo depois de refazer o cruzamento com Substituir, ou selecionado antes do comando) fazia a selecao da Autodesk falhar com "eInvalidInput" e o C3DIFC parava. Agora esses objetos ficam de fora (aviso na linha de comando e no log) e o resto e exportado.
## 2.149.0 - MFREBAIXO v1.38.2 / IFC v1.5.2 / PassagemRampa v1.36.2: painel e IFC com a mesma peca de meio-fio dos dois lados

Continuacao da 2.148.0 (pedido de 03/12/2026): varredura do MFRebaixo/MFTravessia/IFC por leituras que juntavam os dois lados pelo nome da peca.

- Painel de rebaixos (alturas obtidas, aba Secoes, aviso "altura obtida difere da pedida"): os valores do meio-fio eram lidos da primeira peca com o nome em cada secao, que podia ser a do outro lado. Agora so a do lado do rebaixo (sets _ESQ_/_DIR_) e, havendo mais de uma do lado, a mais perto do rebaixo. Conferido na copia da Visconde de Ibituruna (DLM_MFSARJETA dos dois lados): R01 (direito) passou a ler a peca do offset +4,69 m (antes a do outro lado).
- Painel, 3D/secao: a peca do meio-fio do rebaixo era procurada pelo code "Curb", que o MFSARJETA nao tem (ficava "nenhuma"); agora Curb, GUIA* ou MF_*, do lado do rebaixo e a mais perto dele.
- IFC (Separar rebaixos): o corte do solido do corredor casava o rebaixo so por baseline + nome da peca; o solido do meio-fio do OUTRO lado era cortado e marcado como rebaixo. Agora o rebaixo so corta o solido do lado dele (log quando ignora).
- Sem mudanca nos desenhos em que cada rebaixo tem peca propria (conferido na copia da Boaventura: R03/R04/R07/R08 iguais antes e depois).
- Conferidos e ja corretos: hachura e emenda entre baselines (lado desde a 2.142.0), meio-fio da travessia e grelha da uniao (2.148.0), meio-fio em volta do cruzamento (por peca), alvos do topo (por regiao, os dois lados de proposito).
## 2.148.0 - MFREBAIXO v1.38.1 / PassagemRampa v1.36.1: cruzamento com a mesma peca de meio-fio dos dois lados

Cruzamento da Boaventura x Jose Goncalves emitido pelo Heyvid em 03/12/2026 (pasta EMISSAO 12.03.26): saiu com 3 bracos; o braco norte (R07/R08) deu "R07 e R08 estao no mesmo lugar: nao ha largura para o plato".

- Causa: nessa rua os dois meios-fios estao na mesma baseline com a mesma peca (MFSARJETA). A leitura do meio-fio da travessia juntava as pecas de mesmo nome da baseline (para emendar regions) e misturava os dois lados: os dois lados do braco caiam no mesmo meio-fio. O mesmo erro deixava o plato da uniao escapar para o norte, o braco leste afunilado e o R03 quase sem grelha. Agora so fica o lado do meio-fio mais perto do rebaixo/clique (lado pela peca; log quando difere do gravado). Mesmo tipo de erro corrigido no MFREBAIXO na 2.142.0.
- Grelha da uniao: o meio-fio so conta como rebaixado se o rebaixo for do mesmo lado (antes bastava o nome da peca e a estaca).
- Vale para MFTRAVESSIA, MFTRAVESSIAREFAZER, uniao e MFTRAVESSIACRUZAMENTO (cliques e automatico).
- Conferido numa copia do desenho com os mesmos 8 cliques dele: 4 bracos, faixa em todos, grelha nos 8 rebaixos.
- Cliques: o aviso "o trecho rebaixado passa X m para fora da borda clicada" saiu da linha de comando e fica so no log (resposta do Heyvid: "so comecar na borda").
- tools/Limpar-DllsAntigas.ps1: limpeza das DLLs versionadas antigas (atual\ e C:\Temp\hydro-build) que nao apaga nada com o Civil aberto.
## 2.147.0 - LAYOUTS v1.31.0: mapa-chave, cor e transparencia em varias layers de uma vez

Pedido do Heyvid em 03/12/2026.

- Janela do mapa-chave, secao "Cores": caixinha de marcar em cada layer da base e "Marcar todas". "Cor nas marcadas..." aplica uma cor (RGB) em todas as marcadas; "% transparencia nas marcadas" aplica a transparencia digitada (0 a 90 %, 0 tira); "Originais nas marcadas" volta cor e transparencia. A lista mostra a transparencia de cada layer e a previa ja mostra o resultado. Transparencia e gravada por objeto no bloco da base.

## 2.146.0 - MFREBAIXO v1.38.0 / PassagemRampa v1.36.0: cruzamento pelas bordas clicadas

Pedido do Heyvid em 03/12/2026, depois de ver o cruzamento da 2.145.1 (bracos esconsos, faixa torta, grelha so em parte): "eu delimito onde ficam as rampas, clicando em dois pontos nos meio-fios, um em cada lado da via; entao serao 8 cliques (2 para cada saida/entrada do cruzamento); dai basta fechar a regiao e inserir as faixas nas posicoes dos rebaixos".

- `MFTRAVESSIACRUZAMENTO` agora comeca pelos cliques (padrao): 2 pontos por braco, um em cada meio-fio, encaixados no meio-fio do corredor (ate 3 m do clique), linha elastica e borda provisoria na tela; Enter termina (2 ou mais bracos), Desfazer tira o ultimo. A reta clicada e a borda do plato (comeco da rampa); nada de perpendicular forcada.
- Plato = a regiao entre as bordas fechada pelo meio-fio real (curvas das esquinas, outras baselines), topo = superficie de topo + altura (motor da uniao). Rampa de cada braco para fora da borda, de meio-fio a meio-fio; viga e triangulos acompanham a borda.
- Faixa de pedestres de cada braco: retangulo reto alinhado com a via, no trecho rebaixado (S1-S2) dos rebaixos que encostam no meio-fio do braco, listras no sentido dos carros, sem sair do meio-fio. Braco sem rebaixo: sem faixa, com aviso.
- Grelha so nos trechos de meio-fio rebaixado que encostam no plato (tambem nos bracos do modo automatico e no Refazer de membros de uniao). Grelha dos cantos da uniao agora com o pe do meio-fio de frente para a borda (antes saia em cunha) e sem pontos colados (uma virava malha em vez de solido).
- Opcao por braco na confirmacao: Triangulos Sim/Nao (padrao Sim), para saida de via de mao unica. Gravada no braco.
- Confirmacao explica o que cada medida e neste modo (borda, rampa, plato, faixa, sarjeta; a Plataforma nao vale aqui). Travessias que ja estejam dentro do cruzamento: Substituir.
- O modo de um clique no meio continua como opcao Automatico. Pontos clicados, faixa e triangulos ficam gravados no braco: MFTRAVESSIAREFAZER, Separar, painel e IFC seguem funcionando.
- Conferido em copia (Boaventura x Jose Goncalves, 8 cliques simulados no console): 4 bracos, bordas retas nos cliques, plato encostando no meio-fio em volta, faixas retas nos rebaixos R01-R08, 8 grelhas solidas so nos trechos rebaixados, braco sem triangulos, Refazer igual ao criado. Imagens em `G:\Meu Drive\Civil3D2026Plugin\diag\cruzamento_cliques_*.png`.
## 2.145.1 - MFREBAIXO v1.37.1 / PassagemRampa v1.35.1: travessia do cruzamento inteiro com um clique

Pedido do Heyvid em 02/12/2026: "o lancamento de travessia pode ter um pre-set para cruzamento de vias com rebaixos de todos os lados, formando um cruciforme, dai eu com apenas um clique fechava a uniao toda da intersecao". A 2.145.0 saiu so como DLL de teste e falhou no teste dele (03/12, Boaventura x Jose Goncalves); a 2.145.1 corrige.

- Novo `MFTRAVESSIACRUZAMENTO`, opcao **Cruzamento** no primeiro clique do `MFTRAVESSIA` e botao "Travessia: cruzamento inteiro" no painel (categoria Travessias). Um clique no meio da intersecao: acha os pares de rebaixos frente a frente de cada braco (linha atravessando a rua, meios-fios paralelos; cruz ou T; rebaixo de esquina pode servir dois bracos), destaca na tela, lista e pede confirmacao com Adicionar/Remover/Raio. Usa as medidas da ultima travessia (Enter segue direto). Gera a uniao direto (mesmo motor do `MFTRAVESSIAUNIR`), sem gravar antes travessias soltas. Travessias que ja estejam nos bracos: opcao Substituir (apagadas so depois do Sim final). U desfaz tudo.
- Correcao do teste do Heyvid ("passa do meio-fio que existe no corredor em R01"): no cruzamento, cada braco so precisa de meio-fio do lado de fora; a fileira do lado de dentro sem meio-fio (rampa interna, esconsa na esquina) segue reta no sentido da pista e fica sob o plato. Fora faltando meio-fio: aviso em vez de abortar; braco impossivel sai da lista com o motivo. Vale tambem para Refazer/redesenhar membros de uniao.
- Altura normal do meio-fio do rebaixo: agora a maior entre a secao logo antes de S0 e a logo depois de S3 (so a de antes caia na rampa de outro rebaixo ou na esquina e dava 0,3 / 1,0 cm, gerando o aviso falso "o meio-fio sobe no trecho").
- Conferido em copias: Boaventura (4 bracos, plataforma 4,00 m + rampas 1,00 m): uniao com degrau rampa x plato 0,0 cm e meio-fio rebaixado x plato 0,0 cm; KM_01 (T de 3 bracos) igual a uniao feita pelo caminho antigo. Imagens em `G:\Meu Drive\Civil3D2026Plugin\diag\cruzamento_*.png`.

## 2.144.0 - MFREBAIXO v1.36.0 / PassagemRampa v1.34.0: meio-fio ignora o alvo do topo por regioes

Pedido do Heyvid em 02/12/2026: "fazer o meio-fio ignorar o target de elevacao que o topo do mf possui, fazendo assim com que ele tenha a altura setada no subassembly! regiao de inicio e fim".

- Novo `MFREBAIXOSEMALVO` e botao "Ignorar alvo do topo do meio-fio" no painel de rebaixos (grupo Corredor). Selecione o corredor, clique dentro da regiao inicial e da final (mesma baseline; Enter = so a inicial) e confirme o lado (padrao: o lado do clique; Ambos). Em cada regiao do trecho, tira do Target Mapping o objeto do alvo "Topo do meio-fio" (`TOPO_ELEV`) das pecas de meio-fio do lado escolhido; sem alvo o MFSARJETA usa a altura da subassembly (`AMF_LIVRE`). Flowline e calcada nao mudam.
- Lista regiao, peca e objeto-alvo antes e pede confirmacao. O mapeamento tirado fica guardado no desenho (dicionario `C3D_MFREBAIXO_ALVOTOPO`); a opcao Restaurar devolve os alvos nas regioes escolhidas. Confere depois o que o Civil gravou e avisa peca a peca se nao aceitou. Rebuild do corredor no fim (no modo de Rebuild manual fica para depois). U desfaz.

## 2.143.2 - LispTools v1.2.1: JPLUS 2.5.1 corrige "bad function" da 2.5.0

- A 2.5.0 parava logo no inicio com `Erro na etapa [fast-path-endpoint-join]: bad function: #<SUBR ... JP:FAST-ENDPOINT-CYCLE>`: o embrulho do cache guardava a funcao original numa variavel e chamava com `APPLY`, o que o AutoCAD 2026 recusa. As versoes originais agora tem nome proprio (`jp:<nome>--core`) e os embrulhos chamam esses nomes diretamente, sem `APPLY` e sem funcao guardada em variavel. A otimizacao da 2.5.0 continua igual.

## 2.143.1 - IFC v1.5.1 / PassagemRampa v1.33.1: IFC de desenho sem zona nao sai mais invisivel

Heyvid em 01/12/2026, Visconde de Ibituruna: "ifc ... exportou tudo invisivel".

- Causa (Autodesk, nao o pos-processamento): o DWG nao tem zona em Units and Zone. Sem zona, a extensao IFC nao grava IfcMapConversion/IfcProjectedCRS e poe o ponto base no posicionamento do IfcSite em UTM absoluto (602902 / 7791268 / 918); o log dela diz "Model not georeferenced to projected coordinate system". O modelo fica a 7,8 milhoes de metros da origem e os visualizadores nao mostram nada. A exportacao direta da Autodesk (sem C3DIFC) sai igual.
- Agora, quando falta a IfcMapConversion e o IfcSite esta em coordenada absoluta, o C3DIFC deixa o IFC como o de um desenho com zona: os posicionamentos de topo perdem o ponto base (o site vai para 0,0,0), entram o IfcProjectedCRS pelo EPSG da janela e uma IfcMapConversion por contexto (3D e 2D) com o ponto base, e depois o marcador PONTO BASE. A geometria local nao muda. O resumo explica e recomenda definir a zona.
- Janela: "desenho sem zona" em laranja ao lado das coordenadas do ponto base. Nota do resumo sem IfcMapConversion agora manda definir a zona (antes mandava rodar o Set IFC Base Point).

## 2.143.0 - IFC v1.5.0 / PassagemRampa v1.33.0: ponto base e SRC direto na exportacao do C3DIFC

Pedido do Heyvid em 01/12/2026: "o ifc ja sai corrigido ou ainda vou precisar ficar mandando pra vc?". Ate aqui o ponto base era acertado a mao em cada IFC (Afonso Vaz de Melo em 23/11, Sinfronio Brochado em 26/11).

- O C3DIFC faz sozinho o mesmo ajuste: troca o IfcProjectedCRS ('WKT', EPSG 'Unknown') pelo codigo EPSG (padrao 31983, SIRGAS 2000 / UTM 23S; vale para todas as IfcMapConversion, inclusive a do contexto 2D) e acrescenta o marcador vermelho PONTO BASE (IfcBuildingElementProxy no IfcSite: piramide invertida com a ponta no ponto, haste ate 6 m, cruz de 6 m; property set FDX_PontoBase com E, N, elevacao, lat/long e SRC). Nenhuma entidade existente sai nem muda de numero; exportar de novo nao duplica o marcador.
- O ponto e o "IFC Project Base Point" do desenho (Set IFC Base Point da Autodesk), que a exportacao ja usa como origem. A janela mostra as coordenadas dele, ou "Ponto base nao definido" em vermelho. O resumo avisa se o ponto do desenho diferir do gravado no IFC ou se a lat/long do IFC cair fora do Brasil (zona do Drawing Settings errada).
- Janela: linha "Georreferenciamento" com "Ponto base e SRC" (ligado) e o EPSG; "Gerar DWG do ponto base" (desligado) grava "<ifc> - PONTO BASE.dwg" ao lado do .ifc, so com o ponto em coordenadas reais na layer PONTO_BASE (inserir em 0,0,0).

## 2.142.0 - MFREBAIXO v1.35.0 / PassagemRampa v1.32.0: lado certo com peca de mesmo nome, emenda entre baselines e numero fixo dos rebaixos

Pedidos do Heyvid em 01/12/2026 (Visconde de Ibituruna, secao tipica DLM_TIPO completa): "ate setando na mao o lado esquerdo, acaba caindo no outro lado"; "Station is out of range of the transition set" na troca de baseline; "que sistema de numeracao e esse? nao e por ordem de insercao? pode ter opcao para resetar".

- Lado: a secao tipica tem a peca de meio-fio com o MESMO nome dos dois lados (DLM_MFSARJETA). O Transition Set ja ia para o lado certo, mas a leitura da faixa do meio-fio por nome juntava as secoes dos dois lados: a continuacao do meio-fio na baseline vizinha era procurada pelo lado errado (na estaca 131,7 o rebaixo DIREITO e o ESQUERDO iam os dois para a SARJETAS-2) e a hachura/painel/travessia podiam cair no outro meio-fio. Agora a faixa e filtrada pelo lado do rebaixo (MFRebaixoHatch.Edges, partes em outra baseline, painel e travessias). Conferido na copia: esquerdo segue para a SARJETAS-2 e direito para a SARJETAS-1; o rebaixo forcado a esquerda mexe so na peca da esquerda (offset -4,52 m).
- Emenda entre baselines: o meio-fio da SARJETAS-4 (ilha) continua no da pista (R_VISCONDE, lado esquerdo, sentido contrario), mas a emenda cai 1,9 cm alem do fim da Region; o pedaco passava da Region e o Civil soltava "Station is out of range of the transition set". Agora o pedaco ate 0,50 m alem da ponta e aparado nela (log), as secoes extras idem, e alem disso o comando explica em portugues e nao grava nada. O log registra a continuacao escolhida (estaca, offset, lado, sentido). Conferido: rebaixo 38,076 na SARJETAS-4 com rampa na pista, hachura nos dois pedacos.
- Numero fixo: o R07 e dado na insercao (proximo livre do desenho) e gravado no comentario do set principal ("REBAIXO MF #07"); editar, acertar altura, mover pela travessia ou mudar a origem da feature line mantem o numero. Rebaixos antigos sem numero ficam com o que ja tinham na tela (gravado na proxima vez que o MFREBAIXO roda). Lista e painel em ordem de numero.
- MFREBAIXORENUMERAR (e botao "Renumerar rebaixos" no painel): por Insercao (fecha os buracos) ou por Posicao (corredor, baseline, estaca), a partir de um numero inicial; lista antes/depois, confirmacao; travessias/unioes trocam o rotulo; U desfaz.
- Achado: com a peca DLM_MFSARJETA desse desenho o rebaixo grava AMF_LIVRE = 0 mas o meio-fio nao desce (EXPOSTO continua ~0,14 a 0,23 m): a peca nao usa AMF_LIVRE para a altura do meio-fio (os avisos "altura obtida difere da pedida" no log dele). Pergunta aberta para o Heyvid.
## 2.141.0 - LispTools v1.2.0: JPLUS 2.5.0 mais rapido em selecoes grandes

Pedido do Heyvid em 01/12/2026: entender por que o JPLUS demora tanto.

- Causa: a cada tentativa de JOIN a rotina relia as pontas de todos os objetos pelo COM e comparava todas com todas (custo cubico, por causa do `nth` dentro de laco), montando a chave texto de cada par (handle via COM e comparacao letra a letra) antes de testar a distancia. Alem disso, a lista de pares recusados era zerada a cada JOIN bem sucedido, e os mesmos pares eram tentados de novo em varias etapas (no reforco sao 7 comandos por par).
- JPLUS 2.5.0: pontas ordenadas por X e comparadas so dentro da janela da tolerancia; a chave do par so e montada para pares ja proximos; pares recusados ficam guardados ate uma correcao real de geometria; pontas de cada objeto ficam em cache durante as passadas de JOIN (o cache do objeto e descartado quando ele muda). O resultado no desenho e o mesmo; empates continuam resolvidos na mesma ordem. Vale para JPLUS, JPLUSA e, nas buscas de pontas, JPLUSX.

## 2.140.0 - LAYOUTS v1.30.0: cores do mapa-chave num clique (base toda, por layer e destaque)

Pedido do Heyvid em 01/12/2026: escolher as cores do mapa clicando, em RGB, para a base toda, para os objetos da base e para a hachura que marca a folha.

- Janela do mapa-chave, secao "Cores": quadradinho clicavel para o destaque da folha, para a base toda e um para cada layer que aparece na base (inclusive feature lines e hachuras do corredor). O clique abre o seletor de cores do AutoCAD (indice ou RGB); a cor vai para o mapa em RGB. "x" volta a cor original. Cor por layer vale sobre a da base toda. A previa ja mostra as cores escolhidas; "Aplicar nas pranchas" grava e redesenha.

## 2.139.0 - LAYOUTS v1.29.0: mapa-chave com layers e cores originais (ou uma layer so) e cor RGB no destaque

Pedido do Heyvid em 01/12/2026.

- Conserto: a base do mapa-chave ia para a layer 0. Os estilos do Civil desenham os componentes na layer 0 (= "layer do objeto") e com cor ByBlock; ao simplificar objetos do Civil e blocos, as pecas agora herdam a layer e a cor do objeto de origem, como num bloco. Pecas com layer de outro desenho voltam pela layer de mesmo nome.
- Opcao "Manter layers e cores originais" (janela do mapa-chave, padrao ligado): cada objeto da base fica na layer e cor dele no Model; feature lines do corredor na layer e cor do estilo delas (layer 0 do estilo = layer do corredor). Desligada: tudo da base (inclusive corredor) numa layer so, `MAPA_CHAVE_BASE`, com a cor da layer. Hachuras de links/shapes continuam nas layers por code quando a opcao esta ligada.
- "Cor do destaque..." na janela: escolhe a cor da hachura que marca a folha no seletor de cores do AutoCAD, por indice (ACI) ou RGB (True Color); vale para todas as pranchas ao aplicar, inclusive as de aparencia propria. "Copiar do layout atual" passa a guardar tambem cor RGB.

## 2.138.2 - LAYOUTS v1.28.2: nada do mapa-chave fica longe do lugar (zoom extents da prancha)

- Pedido do Heyvid (30/11/2026): com objetos da base perto da origem, a prancha sumia ao afastar o zoom. Garantia final ao montar o bloco da base: todo objeto fora do contorno do mapa (mascara/lugar; sem corte, a extensao da base) ou com extensao invalida (ex. hachura que nao fechou, que fica com extensao em 0,0) e tirado, com aviso no log. No papel, objeto do mapa que ficar longe do lugar tambem e tirado.

## 2.138.1 - LAYOUTS v1.28.1: linhas da base voltam ao mapa-chave cortado

- Teste do Heyvid (30/11/2026): previa certa, mas no desenho as linhas da base sumiam quando havia mascara ou zoom (sobravam so hachuras). As polilinhas cortadas recebiam as propriedades do original antes de entrar no desenho e a copia falhava em silencio. Agora a polilinha entra no bloco primeiro e depois recebe layer, cor e tipo de linha; o log conta os trechos e avisa se algum objeto nao pode ser cortado.

## 2.138.0 - LAYOUTS v1.28.0: mapa-chave todo na janela de previa; mascara corta de verdade; cores do corredor

Pedido do Heyvid em 30/11/2026: a area delimitadora nao era respeitada; passar o comando todo para a janela com a previa (mascara, rotacao, encaixe do mapa na regiao, posicao do titulo e da seta do norte); feature lines do corredor com as cores da planta.

- Mascara (area delimitadora) agora corta de verdade: saiu o XCLIP da referencia do bloco e entrou corte geometrico proprio (`KeyMapRecorte.cs`). Linhas, feature lines e hachuras do corredor, contornos e numeros das folhas e o destaque sao cortados pelo contorno antes de irem para o desenho; nada fica fora nem aparece a borda da mascara. O bloco da base e refeito sozinho quando o corte muda.
- Janela "Mapa-chave" (`C3DMAPACHAVE` > Janela) concentra tudo: botoes Base, Corredor, Mascara, Espessura e Lugar no papel (a janela fecha para os cliques no desenho e volta com os ajustes que estavam nela); rotacao; encaixe; titulo e norte; Aplicar nas pranchas; Apagar mapa-chave.
- Encaixe: o lugar no papel fica fixo e o mapa se mexe dentro dele. Controle deslizante de 25 a 800 % (100 % = mapa ou mascara inteiros no lugar), roda do mouse aproxima em torno do cursor, arrastar o mapa na previa posiciona; "Enquadrar" volta ao automatico. O que passa do lugar e cortado. (Antes o "Tamanho" aumentava a caixa; o valor gravado passa a valer como zoom.)
- Titulo "MAPA CHAVE" e seta do norte arrastaveis na previa; a posicao e guardada em fracao do lugar (vale em pranchas com lugar proprio); "Posicoes padrao" volta ao topo e ao canto superior direito.
- Feature lines do corredor saem com a cor que tem na planta (estilo da feature line do Civil; ByLayer resolvido pela layer do estilo). Sem estilo legivel, cor da layer `MAPA_CHAVE_FL_<code>` como antes. Hachuras de links/shapes continuam com a cor da layer do code (`MAPA_CHAVE_LINK_/SHAPE_<code>`).
- A previa le a base direto do Model (sem corte e sem mexer no desenho), com as cores dos objetos, e mostra o contorno da mascara tracejado (so na previa).
- Conserto: `ePermanentlyErased` ao refazer o bloco da base depois de AUDIT/PURGE.

## 2.137.0 - LAYOUTS v1.27.0: janela do mapa-chave com previa, rotacao e tamanho ao vivo, seta do norte e apagar

Pedido do Heyvid em 30/11/2026: reformular o mapa-chave com previa, rotacao ao vivo, seta do norte, controle deslizante de tamanho e opcao de apagar.

- Nova janela "Mapa-chave" (`C3DMAPACHAVE` > Janela, agora a opcao padrao; Ribbon: Mapa-chave > Previa e ajuste; painel: "Previa e ajuste..."): previa desenhada na janela com a base (linhas, hachuras do corredor, recorte da mascara), as folhas e o destaque da folha do layout atual, na caixa do papel.
- Rotacao: controle deslizante de -180 a 180 graus (passo 0,5) com previa ao vivo, campo para digitar, "0" e "Igual a viewport" (giro da maior viewport de planta do layout atual). O mapa inteiro gira no papel (base, folhas, numeros, molde copiado); o encaixe considera a base girada.
- Tamanho: controle deslizante de 25 a 300 % do lugar escolhido, crescendo em torno do centro; a previa mostra o lugar original tracejado.
- Seta do norte (bloco C3D_NORTE) no canto superior direito do mapa, girada com o mapa; faz parte do mapa (sai no Remover, entra no grupo) e o "Girar nortes" nao mexe nela.
- "Aplicar nas pranchas" (com confirmacao; U desfaz) grava rotacao, tamanho e norte e redesenha; "Apagar mapa-chave" (com confirmacao) apaga de todas as pranchas mantendo base, corredor e mascara. O Remover da linha de comando/Ribbon agora pede confirmacao.
- "Copiar do layout atual" (estilo) passa a desfazer tambem o giro da base ao levar o mapa para o molde.
- Conserto importante (AUDIT do Heyvid com 245 mil erros "Invalid layer/linetype eWrongDatabase"): o corredor na base, sem escolha de codes, era explodido pelo Explode do Civil, que devolve milhares de linhas com layer e linetype de outro banco de dados. Agora o corredor nunca e explodido (sem escolha, fica fora do mapa com aviso no log) e todo objeto que entra no bloco da base ou no mapa tem layer/linetype/material conferidos e corrigidos para os deste desenho.

## 2.136.1 - LAYOUTS v1.26.1: corredor volta a aparecer no mapa-chave; borda da mascara escondida

Teste do Heyvid em 30/11/2026: o corredor nao aparecia no mapa-chave e a borda da mascara aparecia.

- Causa (log): a transparencia da layer nova das hachuras era aplicada antes de a layer entrar no desenho (eNoDatabase) e o erro cancelava o desenho do corredor inteiro. Agora a transparencia e aplicada depois; feature lines e hachuras sao desenhadas de forma independente (uma falha nao apaga a outra).
- Mascara: a borda do recorte nao aparece nem plota (XCLIPFRAME = 0 no desenho ao gerar o mapa com mascara).

## 2.136.0 - LAYOUTS v1.26.0: mapa-chave com mascara, espessura de linha e submenu na Ribbon

Pedido do Heyvid em 30/11/2026: delimitar mascara no mapa-chave, definir a espessura de linha dos objetos e transformar o mapa-chave num submenu.

- Mascara (`C3DMAPACHAVE` > MAscara [Selecionar/Desenhar/Limpar]): contorno no Model, por polilinha fechada (arcos viram segmentos) ou pontos clicados. A base do mapa e recortada pelo contorno (XCLIP na referencia da base) e o mapa enquadra o contorno; folhas fora dele ficam fora do mapa. Limpar volta a base inteira.
- Espessura (`C3DMAPACHAVE` > Espessura): em mm para as linhas da base (objetos do Model e do corredor, via ByBlock) e para o contorno das folhas, em todas as pranchas; "Layer" mantem a espessura das layers, como antes. Valor arredondado para a espessura valida mais proxima. LWDISPLAY para ver na tela.
- Ribbon: o botao Mapa-chave virou um botao com lista (painel, base, corredor, mascara, espessura, lugar, previa, reler, redesenhar, remover). Catalogo ganhou `SubmenuItem` (item = comando + palavra-chave), reaproveitavel por outros comandos.
- Painel (aba Mapa-chave): botoes "Mascara..." e "Espessura das linhas...".

## 2.135.0 - LAYOUTS v1.25.0: corredor no mapa-chave (feature lines e hachuras por code)

Pedido do Heyvid em 30/11/2026: usar o corredor no mapa-chave escolhendo quais feature lines e hachuras (links) aparecem, junto com os demais objetos da base.

- Ao escolher a base (`C3DMAPACHAVE` > Base), se houver corredor na selecao abre a janela "Corredor no mapa-chave" com tres listas de codes: Feature lines (codes de ponto), Hachura por link e Hachura por shape. Os demais objetos selecionados continuam entrando como antes.
- Feature lines: polilinhas pelas feature lines do corredor (baseline principal e offsets). Hachuras: faixa em planta de cada link/shape do code, da menor a maior distancia ao eixo, secao a secao; quebra quando o link some numa secao.
- Cada code vai para uma layer propria criada com cor da paleta (`MAPA_CHAVE_FL_<code>`, `MAPA_CHAVE_LINK_<code>`, `MAPA_CHAVE_SHAPE_<code>`, hachuras com 50% de transparencia); depois da criacao a cor e a transparencia sao as da layer, ajustaveis pelo usuario. Hachuras ficam atras das linhas.
- Nova opcao `Corredor` no `C3DMAPACHAVE` e botao "Corredor no mapa..." no painel (aba Mapa-chave) para refazer a escolha. "Reler a base do Model" redesenha com o corredor atual. Escolha guardada no desenho (vale para todos os corredores da base); sem escolha, o corredor e explodido como antes.

## 2.134.0 - LAYOUTS v1.24.0: C3DGIRARLEADERS (leaders horizontais na viewport girada)

Pedido do Heyvid em 30/11/2026: rotacionar leaders (todos ou selecionados) na viewport, de acordo com a visualizacao.

- Novo comando `C3DGIRARLEADERS` (Ribbon, grupo Layouts: "Leaders pela viewport"). Gira o texto dos leaders do Model para ficar horizontal na viewport cuja vista esta girada (DVIEW TWist, VIEWTWIST, vista alinhada ao eixo). Angulo no Model = -giro da viewport.
- De onde vem o angulo: dentro da viewport (MSPACE) usa a viewport atual; no papel pede um clique dentro da viewport (ou usa a viewport selecionada antes do comando); na aba Model usa a vista atual.
- Quais leaders: [Todos na viewport/Selecionar] <Todos>. Todos = leaders do Model com o texto ou a seta dentro do contorno da viewport (inclusive recorte nao retangular), em layers ligadas e nao congeladas nela. Selecionar entra na viewport para a selecao e volta ao papel. Leaders ja selecionados antes do comando sao usados direto.
- MLEADER: gira texto e patamar juntos (como o ROTATE) em torno do ponto onde a linha chega ao patamar, e as setas e vertices intermediarios voltam ao lugar: a seta continua no mesmo objeto. Conteudo de bloco tambem gira. LEADER antigo: o MTEXT gira no proprio ponto de insercao e o leader se reavalia.
- Pede confirmacao quando sao varios (quantos giram, quantos ja estao alinhados, em layer travada ou sem texto); layers travadas ficam de fora. Tudo numa transacao: Ctrl+Z desfaz. Resumo na linha de comando e no C3DLOG.
## 2.133.0 - UTILITARIOS v1.9.0: C3DBYBLOCK (conteudo do bloco em ByBlock)

Pedido do Heyvid em 30/11/2026: blocos colados de outro DWG vem com varios blocos dentro de blocos; converter tudo o que esta dentro para ByBlock, escolhendo as propriedades e a layer.

- Novo comando `C3DBYBLOCK` (lista do C3DLISP e Ribbon, grupo Utilitarios). Seleciona um ou mais blocos e abre uma janela com:
  - **Propriedades em ByBlock**: cor (com opcao de tirar as cores escritas dentro de MTEXT), tipo de linha, espessura, transparencia e estilo de plotagem (so em desenho STB; em CTB fica desabilitado). Botoes Todas/Nenhuma.
  - **Layer dos objetos**: manter a de cada objeto, layer 0 ou outra (lista das layers; nome novo cria a layer).
  - **Abrangencia**: incluir blocos aninhados (todos os niveis), explodir blocos aninhados e atributos das insercoes existentes.
  - Resumo do que muda (definicoes, objetos, insercoes afetadas e blocos de dentro que tambem estao inseridos em outros lugares).
- Mexe na definicao do bloco: todas as insercoes mudam juntas. Blocos dinamicos: a definicao e as copias anonimas. Xrefs ficam de fora.
- Explodir: os blocos de dentro sao desfeitos na definicao; o que era ByBlock ou layer 0 neles recebe o valor da insercao (o desenho nao muda antes da conversao), atributos visiveis viram texto, blocos dinamicos nao sao explodidos.
- Tudo numa transacao: um UNDO desfaz. Resumo na linha de comando e no C3DLOG.
## 2.132.2 - LAYOUTS v1.23.2: C3DREPLICAR pede a selecao logo de inicio

- O comando comecava com a pergunta [Inserir/Remover]; clicar nos objetos nesse momento nao selecionava nada. Agora a selecao e o primeiro passo (como o usuario espera), e "Remover" virou palavra-chave dentro da selecao. Tambem saiu o UsePickSet: a selecao e sempre pedida, mesmo com algo selecionado antes do comando.
## 2.132.1 - LAYOUTS v1.23.1: C3DREPLICAR, selecao sem filtro

Retorno do Heyvid em 23/11/2026: o comando nao deixava selecionar os objetos.

- A selecao deixou de usar o filtro `<not VIEWPORT not>` do AutoCAD; agora aceita qualquer objeto do papel e as viewports sao tiradas depois, com aviso. Mensagem quando nada e selecionado. Log de diagnostico (layout, TILEMODE, CVPORT, status e quantidade da selecao) no C3DLOG.
## 2.132.0 - LAYOUTS v1.23.0: replicar objetos nas pranchas

Pedido do Heyvid em 22/11/2026: inserir um mesmo objeto em determinadas pranchas, numa posicao.

- Novo comando `C3DREPLICAR` [Inserir/Remover] e botao "Replicar nas pranchas" na categoria Layouts do explorador. Seleciona objetos do layout atual (viewports nao entram), escolhe a posicao (Mesma = mesmas coordenadas do papel; Deslocar = ponto base e ponto de destino) e marca as pranchas numa janela (ja vem com os layouts marcados no explorador; botoes Marcar todas / Desmarcar / Marcadas no explorador; a prancha de origem e as que ja tem copia ficam indicadas).
- Cada copia recebe um XData `C3DREPLICAR` com a chave do grupo de objetos. "Substituir copias anteriores" (ligado por padrao) refaz as copias do mesmo grupo nas pranchas marcadas, em vez de acumular. Remover apaga so as copias do plugin nas pranchas marcadas, mantendo os objetos selecionados. Ctrl+Z tambem desfaz.
- A copia e feita por `DeepCloneObjects` no bloco de cada layout, sem abrir as pranchas; blocos com atributos, textos, cotas e hachuras vao inteiros, na mesma layer.
## 2.131.1 - IFC v1.4.1: meio-fio sem buracos, sarjeta com classe, alinhamentos dos corredores marcados

Retorno do Heyvid em 19/11/2026 (KM_01 na 2.131.0: restavam buracos no meio-fio, sarjeta como IfcBuiltElement, nenhum alinhamento exportado).

- Meio-fio: a correcao de pecas tambem compara o volume (peca >= 0,5% e 0,002 m3 menor que o solido e trocada). A peca estreita perde pouca area em planta com uma faixa faltando, por isso escapava do criterio por area. Teste: 30 pecas a mais corrigidas pelo volume (guia e sarjeta das SARJETA 12 a 16 e trechos ST).
- Peca que a exportacao nao gravou (erro da Autodesk "Problem generating fallback geometry"): criada do solido, na regiao/subassembly de uma peca vizinha e com a classe/estilo de uma peca do mesmo code; property set `C3D_PECA`. Resumo: `Pecas acrescentadas: N`.
- Corte do rebaixo que o AutoCAD nao consegue fazer no solido (base/guia dobrada): agora cortado pela malha do solido (triangulos divididos pelos planos; os pedacos se encostam no corte). Teste: os 6 cortes invalidos da 2.131.0 passaram a separar.
- Sarjeta como IfcKerb: a extensao classifica so pelo estilo de shape e o code Sarjeta deste desenho nao tem estilo no Code Set. Novo tipo **Code da peca** (`CodeName`) nas Classes IFC, aplicado pelo plugin depois da exportacao (IfcBuiltElement -> classe pedida); sem linha para SARJETA, a sarjeta vira IfcKerb. Os rebaixos herdam a classe. Resumo: `Pecas classificadas pelo code: N`.
- Cascas de link com estilo excluido nas Classes IFC saem do .ifc (a extensao as gravava quando o link nao tinha estilo, ex. "Sarjeta" e "Sarjeta, Top, TOPO"); link sem estilo conta como "Uncoded". Resumo: `Cascas de link retiradas: N`.
- Alinhamentos: um alinhamento usado por dois corredores (KM_01 e o KM_02 por data shortcut) ficava ligado so ao primeiro encontrado; com o KM_02 de fora, os eixos do KM_01 ficavam desmarcados. Agora o alinhamento fica ligado a todos os corredores e entra se qualquer um estiver marcado. As marcacoes de eixos gravadas com a regra antiga sao zeradas uma vez (`VersaoMarcas`).
- Resumo: as referencias externas nao exportadas em linha propria (antes quebravam o parenteses de Objetos); rebaixos agrupados na lista de elementos sem classe.
- Teste (copia do KM_01, exportacao nova + pos-processamento): 0 m2 de pavimento faltando no cruzamento e 1,0 m2 no corredor todo (frestas), 75 pecas corrigidas (30 pelo volume), 42 rebaixos separados em 119 elementos (6 pela malha, 0 inteiros), 50 sarjetas classificadas como IfcKerb, nenhuma referencia quebrada.
- Erros da extensao no KM_01 (Event Viewer do Civil): "Corridor is out of date" (corredor sem Rebuild), "GUIA, MF_T30: Problem generating fallback geometry" (2 pecas, agora trocadas pelo solido) e "Locked Entities encountered when saving IFC attributes" (layers travadas: a extensao nao grava o GUID nesses objetos; inofensivo).
- C3DPassagemRampa 1.31.1 (mesmos arquivos do IFC).
## 2.131.0 - IFC v1.4.0: rebaixos como elementos separados no IFC

Pedido do Heyvid em 19/11/2026.

- Nova opcao na janela, ligada por padrao: **Rebaixos como elementos separados** (`SepararRebaixos` nos criterios). Os rebaixos do MFREBAIXO dos corredores exportados (estaca inicial a final, com as rampas) sao lidos do desenho; os solidos da subassembly de meio-fio/sarjeta deles (guia, sarjeta, base), gerados no banco temporario da correcao de pecas, sao cortados por planos verticais perpendiculares a baseline nas estacas inicial e final (baseline por alinhamento ou por feature line). O pedaco de dentro vira elemento novo no .ifc: mesma classe, posicionamento, estilo, contencao e property sets da peca, GUID novo, nome `<peca> - Rebaixo R01` e property set `C3D_REBAIXO` (Codigo, Rebaixo, Lado, Baseline, EstacaInicial, InicioRebaixado, FimRebaixado, EstacaFinal, ComprimentoTotal, AlturaFinal, RampaEntrada, RampaSaida). A peca original fica com o resto. O desenho nao muda.
- Cada corte e conferido (pedacos dentro do solido e mesma area em planta, 1%); corte invalido mantem a peca inteira e entra no resumo e no log.
- Resumo: `Rebaixos separados: N (M elementos, property set C3D_REBAIXO)`.
- Pecas com a mesma identificacao: o solido inteiro escolhe a peca antes do corte (os pedacos vao juntos).
- Teste (copia do KM_01 no console do AutoCAD, sobre a exportacao do corredor): 42 rebaixos lidos e todos separados, 106 elementos novos (guia, sarjeta e base), 6 solidos mantidos inteiros por corte invalido (4 de base, 2 de guia); area em planta das pecas com rebaixo 2496,5 -> 2497,8 m2 (maior diferenca por peca 0,45 m2), sobreposicao nova 0,17 m2; demais pecas iguais; nenhuma referencia quebrada e GUIDs unicos; +46 s junto com a correcao de pecas; .ifc de 16,7 para 19,6 MB.
- C3DPassagemRampa 1.31.0 (mesmos arquivos do IFC).
## 2.130.0 - IFC v1.3.0: pecas cortadas pela exportacao corrigidas com o solido do corredor

Pedido do Heyvid em 19/11/2026 (KM_01: buracos triangulares no pavimento das SARJETA 12 a 15 no BIMvision; acontece tambem com a extensao IFC 4.3 da Autodesk sozinha).

- Causa: a extensao da Autodesk monta a malha de cada peca faixa a faixa entre secoes e descarta, sem aviso no log, as faixas em que secoes vizinhas se cruzam (curvas fechadas de meio-fio e bico de ilha com pavimento mais largo que o raio). O solido do corredor (Extract Corridor Solids) nao tem o defeito.
- Nova opcao na janela, ligada por padrao: **Corrigir pecas cortadas pela exportacao** (`CorrigirPecasCortadas` nos criterios). Depois da exportacao, os solidos dos corredores exportados sao gerados num banco temporario (`Corridor.ExportSolids`; o desenho nao muda), casados com as pecas do .ifc pelas mesmas propriedades (corredor, baseline, regiao, subassembly, codigo, lado; regiao repetida pela sobreposicao em planta) e, onde a peca do .ifc cobre em planta menos que o solido (diferenca >= 0,5 m2, ou >= 2% e >= 0,05 m2), a malha dela vira a do solido (facetada, fechada, normais para fora). GUID, nome, classe, estilos e propriedades ficam.
- Resumo: `Pecas corrigidas: N (x m2 em planta recuperados do solido do corredor)`; detalhes por peca no log do plugin.
- Teste (copia do KM_01 no console do AutoCAD, exportacao nova do corredor pela extensao + correcao): 250 solidos casados, 62 pecas corrigidas, 562 m2 em planta recuperados (pavimento e base), +16 s (a exportacao leva 60 s); .ifc do corredor de 16,7 para 18,6 MB. Pavimento que existe no solido e faltava no .ifc: 83,4 -> 0 m2 no corredor todo (81,5 -> 0 m2 no cruzamento das SARJETA 12 a 15). So mudaram as 62 malhas (IfcTriangulatedFaceSet e a lista de pontos de cada uma).
- C3DPassagemRampa 1.30.0 (mesmos arquivos do IFC).
## 2.129.0 - IFC v1.2.0: um caminho so (lembrado), selecao marca as caixas, Classes IFC sem arquivo de texto, so o .ifc na pasta

Pedidos do Heyvid em 19/11/2026.

- Dois caminhos por exportacao: o segundo era o "Salvar como" da propria extensao da Autodesk, que com FILEDIA=1 ignora o caminho recebido. Agora a exportacao e chamada direto na classe da extensao (ExportSelectedIfcCommand.Export, por reflexao), sem janela; se nao der, pelo comando com FILEDIA=0 (restaurado no fim).
- Arquivo na propria janela (campo + Procurar...), lembrado por desenho (`UltimoArquivoIfc`) e, para desenho novo, a ultima pasta usada. Pergunta antes de substituir.
- Selecionar no desenho (e a selecao feita antes do comando): corredor, alinhamento, superficie e rede que ja estao na lista ficam marcados; o resto entra em "Outros objetos", um por linha com tipo e nome. Caixa marcada = sai (alinhamento marcado sai mesmo com o corredor desmarcado; marcar/desmarcar corredor leva os alinhamentos dele).
- Classes IFC... (antes Mapeamento...): tabela com listas (tipo, nome do desenho, classe com descricao), Adicionar/Remover, Restaurar padrao, Definir como padrao. Sairam Criterios avancados... e Reler (Bloco de Notas); -C3DIFC nao abre mais o JSON.
- So o .ifc na pasta de saida: planilha de mapeamento apagada no fim; log da Autodesk (`_log.json`) e resumo em `%LOCALAPPDATA%\Civil3D2026Plugin\logs\ifc`.
- Textos da janela, das mensagens e do resumo reescritos (rotulos curtos, explicacoes nas dicas, sem contagens entre colchetes).
- C3DPassagemRampa 1.29.0 (mesmos arquivos do IFC).

## 2.128.1 - PassagemRampa v1.28.0: a DLL avulsa passa a ter todas as ferramentas do rebaixo; sai a passagem antiga

Pedido do Heyvid em 19/11/2026 ("quero que essa dll tenha todas as ferramentas relacionadas a esse rebaixo; tem um comando antigo de travessia la que nao vai precisar").

- C3DPassagemRampa.dll agora junta todo o fluxo do rebaixo: MFREBAIXO* (rebaixo, painel, hachura, acertar, rebuild manual/reconstruir, apagar, limpar), MFTRAVESSIA* (lombofaixas, unir, refazer, apagar, planta, selecionar), IFC (C3DIFC, -C3DIFC, C3DIFCRELATORIO, C3DCODESETIFC) e as feature lines usadas como baseline do meio-fio/ilha (FLCOPIARGEOMETRIA, FLORIGEM, FLFECHADAS; o FLORIGEM leva os rebaixos junto quando muda a origem).
- Saiu da DLL avulsa a passagem semi-elevada antiga por 4 Feature Lines (PASSAGEM, PASSAGEMEDITAR, PASSAGEMGRUPO, PASSAGEMATUALIZAR, PASSAGEMCFG, PASSAGEMHELP), substituida pelo MFTRAVESSIA. Continua no plugin completo.
- Lista de comandos do C3DPASSAGEMRAMPA agrupada (Rebaixo, Travessia, IFC, Feature line); entram tambem os que ja estavam na DLL e nao apareciam na lista (MFREBAIXOACERTAR, MFREBAIXOMODOREBUILD, MFREBAIXORECONSTRUIR, C3DCODESETIFC, C3DIFCRELATORIO, -C3DIFC).
- O nome do arquivo continua C3DPassagemRampa.dll (quem ja usa nao precisa mudar nada). Plugin completo sem mudanca de comportamento.

## 2.128.0 - FEATURE LINES / PassagemRampa v1.27.2: FLORIGEM (nova origem da feature line fechada sem mexer no corredor) e FLFECHADAS

Pedido do Heyvid em 18/11/2026 ("setar novo ponto de origem de feature line, mas sem f* todo o corredor"; "garantir que esteja fechada, as features as vezes parecem fechadas mas nao estao").

- FLORIGEM: seleciona a feature line fechada e clica o novo ponto de origem (vai para o vertice mais proximo; opcao Livre cria um vertice no ponto, com o arco dividido no mesmo raio). Geometria, elevacoes, pontos de elevacao, sentido e o objeto (mesmo handle, pela troca de identidade do FLCOPIARGEOMETRIA) nao mudam.
- Corredor: cada regiao vai para (estaca - deslocamento) mod comprimento (a de volta inteira fica 0-fim); os conjuntos de transicao (inclusive os rebaixos do MFREBAIXO, com o token de estacas do comentario) sao recriados na estaca nova, na regiao certa, com os mesmos parametros, valores e tipos; as secoes extras o Civil leva sozinho; os overrides voltam com as transicoes. Origem que cairia no meio de uma regiao ou transicao parcial: recusa e pede outro ponto.
- Fechada de verdade: se a feature line e aberta mas as pontas estao coladas (tolerancia pedida, padrao 1 cm), avisa "parece fechada mas esta aberta" (distancia e diferenca de elevacao das pontas) e oferece fechar (mesmo objeto); pontas longe: recusa dizendo a distancia. Depois confere e informa que ficou fechada.
- FLFECHADAS: lista as feature lines que parecem fechadas mas estao abertas e oferece fechar todas (confirmacao; U desfaz). O FLCOPIARGEOMETRIA passa a apontar esse comando quando a polilinha e fechada e a feature line so parece fechada.
- Teste na copia do KM_01: SARJETA 12 (2 regioes, 6 rebaixos, 26 overrides) com a origem na estaca 45: regioes, secoes extras e as 14 transicoes no mesmo lugar fisico (0,0 mm), overrides mantidos, Rebuild sem erro, salvar/reabrir com AUDIT sem erros; SARJETA 16 (regiao de volta inteira, 71 overrides) e 17 (2 regioes parciais) ok; feature line com as pontas a 3,6 mm fechada de verdade com o mesmo handle e o arco.
- C3DPassagemRampa 1.27.2: sem os arquivos de teste (ZZ*.cs agora no .gitignore).
- Limites: nao divide regiao que atravessa a nova origem (recusa); dentro de site, ilha com muitos vertices/pontos de elevacao pode levar minutos (mesma limitacao do FLCOPIARGEOMETRIA).
## 2.127.0 - FEATURE LINES / PassagemRampa v1.27.1: FLCOPIARGEOMETRIA (feature line copia a geometria de uma polilinha sem perder a identidade)

Pedido do Heyvid em 18/11/2026 (canteiros e ilhas usados como baseline de corredor).

- Novo comando FLCOPIARGEOMETRIA: seleciona a feature line e a polilinha (LWPOLYLINE, 2D ou 3D). A feature line passa a ter exatamente a geometria em planta da polilinha, com arcos de verdade, aberta ou fechada, e continua o MESMO objeto (mesmo handle/ObjectId): baselines, alvos e site seguem ligados.
- Como: a API da feature line nao move PI nem cria arco em trecho reto (SetBulge so muda arco existente; COM SetBulgeAtPoint nao faz nada; fechada nao estende). O comando cria por baixo uma feature line nova com a geometria certa, no mesmo site, com layer/estilo e as elevacoes, e troca a identidade com a antiga (SwapIdWith); a sobra com a geometria antiga e apagada.
- Elevacao: mesmo numero de vertices = vertice a vertice; senao, a da feature line antiga no ponto mais proximo (interpolada). Polilinha 3D: opcao de usar as elevacoes dela. Pontos de elevacao recolocados no ponto mais proximo da geometria nova (ate 1 m) e enxugados pela tolerancia pedida (padrao 1 mm; 0 = manter todos).
- Sentido e inicio da feature line mantidos (estacas nao invertem). Regioes: a ultima vai ate o novo fim (com a mesma folga, se terminava perto do fim); as outras voltam as estacas de antes (o Civil remapeia na troca). Resumo com vertices, comprimentos, elevacoes, pontos de elevacao, corredores e regioes; confirmacao; pergunta se reconstroi os corredores e se apaga a polilinha; U desfaz tudo.
- Teste na copia do KM_01 (ilhas SARJETA 11, 16, 17 fechadas e SARJETA 03 aberta, com arco e numero de vertices diferente): handle igual, geometria a 0,0 mm da polilinha, arco de verdade, elevacao ate 2,4 mm da antiga, baseline intacta, Rebuild sem erro, regioes da 17 (duas regioes parciais) restauradas, salvar/reabrir com AUDIT sem erros, U desfaz.
- C3DPassagemRampa 1.27.1: sem arquivos de teste que tinham entrado por engano no build.
- Limite: feature line dentro de site com muitos pontos de elevacao leva minutos (ex. 4 min com 300 pontos); feature line de referencia (data shortcut/xref) e recusada.
## 2.126.0 - MFREBAIXO v1.34.0 / PassagemRampa v1.27.0: Rebuild do corredor automatico ou manual

Pedido do Heyvid em 18/11/2026 ("o comando pode ter um modo de rebuild automatico ... ou outro manual, onde eu lanco os rebaixos e so quando eu quiser dou rebuild").

- Configuracao "Rebuild do corredor": Automatico (padrao, como antes) ou Manual. Troca pela opcao Rebuild do MFREBAIXO, pelo botao "Rebuild automatico / manual" do painel ou pelo comando MFREBAIXOMODOREBUILD.
- Manual: o rebaixo grava so os Transition Sets e as secoes (sem Rebuild, hachura nem acerto da altura final) e entra na lista de pendentes guardada no desenho (o U tira junto). A altura normal das pontas vem das secoes da ultima reconstrucao (a mensagem diz de onde).
- MFREBAIXORECONSTRUIR (botao "Reconstruir pendentes" e opcao Reconstruir do MFREBAIXO): um Rebuild por corredor, acerto da altura final dos que sairem diferentes da pedida (peca sem REB_K), hachuras e aviso das travessias ligadas. Lista e confirmacao; U desfaz.
- O painel mostra o modo e os pendentes no titulo e no rodape; salvar ou fechar com pendentes avisa na linha de comando. MFTRAVESSIA e MFTRAVESSIAREFAZER oferecem reconstruir antes; as travessias e o Acertar altura final sempre fazem o Rebuild (precisam do meio-fio pronto).
- No manual, corredor com o "Rebuild automatico" do Civil ligado: avisa e oferece desligar (com confirmacao; U desfaz).
- Tempo na copia do KM_01 (5 rebaixos de 3 m, altura 12 cm): automatico 59 s; manual 25 s lancando + 11 s reconstruindo = 37 s. Os 5 sairam com 12,0 cm, hachuras desenhadas, nenhum pendente sobrando.
## 2.125.1 - MFREBAIXO v1.33.1 / PassagemRampa v1.26.1: acabamento das lombofaixas (uniao e travessia simples)

Retorno do Heyvid em 17/11/2026 ("agora o acabamento das lombofaixas ficaram ruins"; "verificar interface da rampa com a travessia tambem").

- Travessia simples: a altura volta a ir de um meio-fio rebaixado ao outro em linha reta (a 2.124.0 punha 12 cm no meio e fazia um "travesseiro" junto do meio-fio, que fica ~5-9 cm acima da pista). Solido passa por CleanBody (faces planas vizinhas fundidas).
- Uniao: o topo usa os triangulos reais da superficie de topo recortados pelo contorno (sem leque e sem aneis). As arestas da superficie que cortam o contorno sao cortadas nele (sem lascas na borda); pontos quase repetidos (menos de 5 mm) viram um so; pontos alinhados do contorno (menos de 3 mm) saem; triangulos que a TIN temporaria deixava de fora junto da borda sao repostos (era isso que travava a U10 no ConvertToSolid). Altura: na borda a do meio-fio rebaixado / topo de cada travessia, por dentro media ponderada (paralela a superficie, sem almofada).
- Conferido na copia do KM_01 (imagens em G:\Meu Drive\Civil3D2026Plugin\diag): U10 saiu pelos triangulos da superficie (antes caia no leque), 334 triangulos no topo, 792 faces; U09 99 triangulos, 243 faces. Costura rampa x plato da uniao: afastamento em planta ate 0,9 mm, degrau de altura ate 3,8 mm (medio 0,2-1,4 mm). Nenhuma superficie temporaria sobrando.
## 2.125.0 - MFREBAIXO v1.33.0 / PassagemRampa v1.26.0: solido da uniao pela triangulacao da superficie de topo

Pedido do Heyvid em 17/11/2026 ("o solido ... fica todo torto, com uma caralhada de triangulos; nao tem como recortar e aproveitar a triangulacao da superficie?").

- O plato da uniao deixou de ser um leque (centenas de raios x aneis). Uma TIN temporaria recebe os vertices da propria superficie de topo dentro do miolo (elevados da altura do rebaixo), dois aneis da faixa de transicao e o contorno (breakline e limite externo); os triangulos dela viram um prisma fechado (topo, fundo na superficie/borda da pista, laterais verticais). A TIN temporaria e apagada no fim; se algo falhar, fica o solido em leque.
- Teste (copia do KM_01 salvo hoje): U10 de ~25.900 para 1.128 faces (496 triangulos no topo, 0,4 s); U09 de ~9.600 para 244 faces; nenhuma superficie temporaria sobrando; borda rente ao meio-fio rebaixado (0,0 cm); Property Set e handles como antes.
## 2.124.1 - MFREBAIXO v1.32.1 / PassagemRampa v1.25.1: uniao sem a grelha perimetrica

Retorno do Heyvid em 17/11/2026 ("ainda esta desenhando a grelha perimetrica").

- Causa: na 2.123.0/2.124.0 o meio-fio "rebaixado" da borda da uniao era decidido pela altura (ate 4 cm da altura do plato); o meio-fio normal dos cantos (~15 cm contra 12 cm) passava por rebaixado e ganhava grelha (a U10 do KM_01 saia com 7 coberturas de canto) e o plato subia ate ele.
- Agora so conta como rebaixado o meio-fio dentro do trecho rebaixado (S1-S2) de um rebaixo da mesma peca e baseline. Teste na copia do KM_01: U10 com 0 coberturas de canto (antes 7), U09 com 1 (antes 4); miolo 12,0 cm acima da superficie; borda rente ao meio-fio rebaixado (0,0 cm).
## 2.124.0 - MFREBAIXO v1.32.0 / PassagemRampa v1.25.0: lombofaixa paralela a superficie de topo (altura do rebaixo no miolo, faixa de transicao de 1 m nas bordas)

Pedido do Heyvid em 17/11/2026 ("segue a superficie, com a mesma altura do rebaixo de preferencia ... ou seja, fica paralela").

- **Uniao**: o miolo do plato fica exatamente na superficie de topo + altura da lombofaixa/rebaixo (a de cada travessia, passando de uma para a outra pelo angulo); so uma faixa junto das bordas (padrao 1 m, `TravessiaFaixaTransicao`, na Configuracao) faz a transicao suave ate o topo do meio-fio rebaixado e ate a borda de entrada de cada travessia (antes a altura ia em linha reta do centro ate a borda).
- **Travessia simples (semi-elevada)**: o mesmo no meio da pista (antes a altura ia em linha reta de um meio-fio ao outro).
- Teste (copia do KM_01 salvo hoje): U10 e U09 com o miolo a 12,0 cm acima da superficie (antes da 2.122.0: altura unica de 12,1 / 14,2 cm sobre a pista, e na 2.123.0 7,9 cm no centro da U10), degrau rampa x plato 0,0 cm, borda rente ao meio-fio rebaixado (0,0 cm).
## 2.123.0 - MFREBAIXO v1.31.0 / PassagemRampa v1.24.0: Redesenhar acerta os rebaixos a plataforma, grelha da uniao so no meio-fio rebaixado, desnivel lombofaixa x meio-fio no painel

Pedidos do Heyvid em 17/11/2026 ("a altura nos pontos de rampa"; "remover a grelha que circunda a uniao ... manter apenas a grelha onde fica o rebaixo").

- **Redesenhar (MFTRAVESSIAREFAZER)**: antes de redesenhar, confere se os rebaixos de cada semi-elevada cobrem a plataforma (+10 cm em cada ponta) e estao na altura da lombofaixa; os que nao estao sao listados e, com confirmacao (U desfaz), acertados (rebaixo de duas travessias cobre as duas). Assim o meio-fio nao sobe mais nas pontas da plataforma.
- **Uniao**: grelha/tampa dos cantos so onde o meio-fio e rebaixado; nos cantos com meio-fio nao rebaixado o plato termina na borda da pista, sem cobrir a sarjeta. Configuracao: "Uniao de lombofaixas: grelha tambem nos cantos sem rebaixo" (desligada). Redesenhar remove as grelhas de canto antigas.
- **Painel**: coluna "Desnivel MF" na lista de travessias (uniao inclusive; "!" acima da tolerancia), aviso na aba Avisos com o que fazer; tolerancia e ajuste maximo da borda na Configuracao.
- Teste (copia do KM_01 salvo hoje): Redesenhar acertou 11 rebaixos (ex. R28 10,9 -> 12 cm, R14 12,9 -> 12 cm, R17/R18 2,0/2,5 m -> 5,2 m); depois, todas as 8 travessias com o meio-fio rente a lombofaixa (0 a 1 cm), so R02 com 1,4 cm na ponta da plataforma; Separar/Unir/Redesenhar sem sobra de peca.
## 2.122.0 - MFREBAIXO v1.30.0 / PassagemRampa v1.23.0: uniao das lombofaixas nivelada (superficie de topo + altura de cada travessia, meio-fio rebaixado, rampas presas ao plato), grelha so na plataforma

Pedidos do Heyvid em 17/11/2026 ("as lombofaixas devem ficar na altura do meio-fio rebaixado ... especialmente quando faco a uniao"; "na uniao ... as rampas de acesso as lombofaixas ficam desconexas"; "o solido so precisa atender estritamente as alturas nas regioes de rebaixo"; "eliminar essa pontinha da grelha que fica na rampa").

- **Uniao**: o plato deixou de usar uma altura unica (a media das travessias). Em cada ponto: superficie de topo + altura; na borda de cada travessia, o topo da plataforma dela ponto a ponto (a rampa do braco sai da mesma aresta, sem degrau); entre as travessias a altura vai de uma para a outra; na borda com meio-fio rebaixado, o topo do meio-fio (ate 4 cm de ajuste, `TravessiaAjusteMaxMeioFio`); na borda com meio-fio nao rebaixado (cantos), superficie + altura, so informa. Grelhas/tampas dos cantos na altura da borda ali.
- Conferencia do nivel com o meio-fio rebaixado na uniao (tolerancia 1 cm, `TravessiaToleranciaMeioFio`), no resumo do Unir/Redesenhar, gravada nas travessias (XData) e no Property Set do plato (`Desnivel_MeioFio_Max`); travessia simples grava o menor/maior desnivel da plataforma.
- **Grelha/tampa so na plataforma**: nao passa mais sobre a rampa (o "alem da plataforma" fica sem efeito; padrao 0). Vale ao Redesenhar os desenhos existentes.
- Rebaixo: quando o arquivo .pkt da peca nao existe mais (ex. MFSARJETA_v1.24.pkt apagado da pasta do projeto), a mensagem diz isso e o caminho, em vez de "Parameter name doesn't exist in subassembly".
- Teste (copia do KM_01 salvo hoje, pecas v1.27): U10 (R02-R01, R06-R05, R06-R08) antes: degrau rampa x plato 9,2 cm e meio-fio rebaixado x plato 12,1 cm; agora 0,0 cm e de -0,6 a 0,0 cm. U09 (R12-R11, R13-R14) antes 4,7 e 5,6 cm; agora 0,0 e 0,0 cm.
- Fica para a proxima: coluna "Desnivel p/ meio-fio" no painel e aviso na aba Avisos; grelha limitada ao trecho rebaixado quando ele for menor que a plataforma; altura da plataforma nos pontos de rampa do rebaixo.
## 2.121.0 - MFREBAIXO v1.29.0 / PassagemRampa v1.22.0: declividade por rampa e "a prumo" em cada lado

Pedido do Heyvid em 17/11/2026 ("queria poder setar a inclinacao da rampa em cada lado, e tambem, para cada lado, marcar uma caixinha para fazer o rebaixo 'a prumo'").

- **Declividade por rampa**: Propriedades > Tamanho e rampas com "Declividade da rampa de entrada" e "... de saida" (%); na lista, colunas editaveis **Rampa entrada** e **Rampa saida** (tambem em lote com Ctrl/Shift e confirmacao). "8.33/6" no campo/coluna da entrada continua valendo para as duas. `MFREBAIXO` > Declividade pergunta a entrada e a saida, com a ultima usada como padrao (`UltimaDeclividadeSaida` na configuracao).
- **A prumo** (caixinha por lado no painel; `prumo` na lista; `Prumo` no MFREBAIXO): aquele lado fica sem rampa, o meio-fio desce na vertical. A transicao desse lado tem 1 cm (`PlumbLength`); a calcada acompanha. Fica gravado no token do rebaixo (`P=10`, `P=01`, `P=11`) e passa por Reaplicar, Acertar altura final, Reposicionar, edicao na lista, travessia (Centralizar/Seguir) e cadeia de regions/baselines (no lancamento vai como a declividade marcador `PlumbSlope`). Sem aviso de NBR 9050 de declividade nesse lado; aviso proprio "a prumo: nao acessivel desse lado" na aba Avisos, e Propriedades e ficha do 3D mostram "a prumo (degrau vertical; nao acessivel deste lado)".
- Teste (copia, peca 1.27): entrada 8,33% / saida 6% (rampas 2,26 m e 3,11 m), entrada a prumo / saida 8,33% e os dois a prumo, alturas 0 / 5 / 0 cm exatas; Acertar altura final em todos manteve as escolhas; 15 hachuras validas; solidos do corredor exportados (ExportSolids): mesma quantidade de solidos do meio-fio (117 / 33) com e sem os rebaixos a prumo, ou seja, nenhum solido partido; travessia em cima do rebaixo a prumo: as escolhas ficam e o meio-fio fica rente a lombofaixa (0,3 cm).
## 2.120.1 - MFREBAIXO v1.28.1 / PassagemRampa v1.21.1: altura do meio-fio no perfil e no 3D do painel; rebaixo encostado em ponta ja rebaixada

Pergunta do Heyvid em 17/11/2026 ("o que quer dizer esse 4,6 ai?"): no trecho rebaixado a 0 cm o perfil mostrava 4,6 cm e a ficha do 3D "rebaixado 5,3 cm", embora a altura obtida fosse 0.

- Painel: o topo do meio-fio no perfil, no 3D e na ficha passou a ignorar o topo da sarjeta. Com o meio-fio a 0 a borda da pista (lado alto da sarjeta) era o ponto mais alto e o rotulo mostrava a queda da sarjeta, nao o meio-fio. So a exibicao mudou; o corredor e os rebaixos nao mudam.
- MFREBAIXO: o erro "A diferenca entre a altura normal efetiva e a altura final e insuficiente para gerar uma rampa" deixou de existir. Ele aparecia quando, num dos lados do trecho, o meio-fio ja estava na altura final (encostado em outro rebaixo, ou altura pedida igual a normal). Agora a rampa desse lado fica com 5 cm (quase nao desce) e a linha de comando avisa.
- Painel (conferido na copia): o 4,6 cm vinha tambem do arredondamento da quina do meio-fio (raio 5 cm), que com o meio-fio a 0 desce abaixo da linha d'agua; a linha d'agua passou a ser a ponta do topo da sarjeta encostada no meio-fio (P2). O mesmo filtro vale para as marcas de topo/linha d'agua nas vistas Secao e Planta do rebaixo. Na copia, a altura do painel ficou igual a saida EXPOSTO da peca em todas as secoes de 8 rebaixos (0, 5, 11,8, 18, 25 cm e normais).
- MFREBAIXO: rampa de um rebaixo novo nao entra mais noutro rebaixo do mesmo lado. Antes a altura normal era lida antes do vizinho e a rampa caia por cima do trecho rebaixado dele (dois Transition Sets no mesmo trecho: o vizinho a 0 passava a sair de 0,8 a 18,8 cm, e o Acertar nao resolvia). Agora a rampa e cortada na ponta do vizinho (fica mais inclinada, com aviso de NBR 9050) e, sem lugar nem para a rampa minima, um erro diz onde comecar/terminar o trecho ou que basta editar o comprimento do rebaixo existente para juntar os dois.

## 2.120.0 - MFREBAIXO v1.28.0 / PassagemRampa v1.21.0: altura final do rebaixo exata (MFSARJETA 1.27 ou REB secao por secao) e Acertar altura final

Pedido do Heyvid em 17/11/2026 ("as vezes, mesmo colocando altura 0 do meio-fio, ele ainda fica com uma altura final, talvez seja por que a sarjeta em target vertical"). Causa: o REB (quanto o meio-fio desce) era um valor so, calculado com a altura normal lida antes do rebaixo; com alvos de topo do meio-fio e de flowline a altura normal varia no trecho e sobrava altura (1,9 / 7,7 cm na imagem dele).

- **Altura final direta com o MFSARJETA 1.27** (parametros `ALT_FINAL` e `REB_K`, feitos na frente do meio-fio): o rebaixo grava dois Transition Sets, `REB_K` 0 -> 1 -> 1 -> 0 em S0..S3 e `ALT_FINAL` constante (set `..._ALTFINAL`); a peca faz exposto = (1 - REB_K) x normal + REB_K x ALT_FINAL em cada secao. Nomes dos parametros so em `MFRebaixoCommands` (constantes).
- **Peca antiga (ate 1.26)**: depois do Rebuild o plugin le o exposto de cada secao do trecho rebaixado e grava o REB secao por secao (REB novo = exposto + REB - pedida), com UM Rebuild a mais e so quando alguma secao difere (cerca de 3 s no teste; o 1o Rebuild leva 6 a 10 s).
- O lancamento escolhe sozinho (peca com REB_K/ALT_FINAL = direta). Vale no MFREBAIXO, no painel (Aplicar, edicao na lista, reposicionar), na travessia e na cadeia de regions/baselines. O set principal guarda a altura pedida no comentario (`F=`).
- **Acertar altura final** (botao no painel e comando `MFREBAIXOACERTAR`): refaz os rebaixos desviados (ou os selecionados / Todos) com a altura pedida, mesmas estacas e declividades; lista "hoje x pedida", pede confirmacao, U desfaz. Com a peca 1.27 converte o rebaixo antigo para a altura direta.
- Painel: Propriedades mostram "Altura final pedida / obtida no trecho" (min. a max. nas secoes de S1 a S2); aviso na aba Avisos quando diferem mais de 2 mm. Edicoes usam a altura pedida (antes, a lida no meio do trecho).
- Teste (copia do DWG): peca 1.24 com o acerto secao por secao: pedidas 0 / 5 / 0 cm saem 0 / 5,0 / 0 cm em todas as secoes (R04 com o codigo antigo daria 4,1 a 4,8 cm); rebaixo antigo R01 (pedida 11,8, obtida 11,3 a 11,8 cm) acertado para 11,8. Peca 1.27: 0 / 5 / 0 cm e meio-fio levantado a 25 cm exatos; rebaixos antigos por REB nao mudam ate o Acertar; travessia com o meio-fio rente a lombofaixa (0,3 cm) antes e depois. Meio-fio Kassel continua sem rebaixar (aviso).
- Troca da peca 1.24 -> 1.27 numa copia (equivalente ao Change Subassembly pela API): 250 de 250 alvos, todos os parametros e as 4 Corridor Transitions mantidos; nenhuma das 4.011 secoes mudou. `MFSARJETA_v1.27.pkt` em G:\Meu Drive\Civil3D2026Plugin\atual.
## 2.119.0 - IFC v1.1.0 / MFREBAIXO v1.27.0 / PassagemRampa v1.20.0: janela do C3DIFC, C3DCODESETIFC (sarjeta com classe), corredor de referencia, eixos principais, grelha simplificada

Pedidos do Heyvid em 17/11/2026 ("pode ter uma janela me perguntando o que desejo exportar (caixinha para marca os objetos), alem de poder selecionar objetos, como o ifcinfraexportselected"; o KM_02 "e um corredor referenciado por datashortcut"; eixos: "um corredor pode ser construido utilizando-se multiplos alinhamentos").

- **`C3DIFC` agora abre uma janela**: nome do projeto e do local, eixos (principais/todos/nenhum), corredor de referencia, grelha simplificada e uma arvore com caixas de marcar e contagens: corredores (os de referencia vem desmarcados e identificados), eixos de cada corredor (eixo central marcado, bordos/offset desmarcados), pecas da lombofaixa (plato, grelhas/tampas, vigas, sinalizacao, planta) e cada travessia/uniao, superficies, redes de tubos e os objetos escolhidos a mao. Botoes **Selecionar no desenho** (como o IFCInfraExportSelected; tambem pega o que ja estava selecionado ao chamar o comando), Limpar selecionados, **Mapeamento...** (tabela de classes), **Criterios avancados...** (JSON), Reler, **Exportar...** e Cancelar. As marcacoes ficam gravadas nos criterios do projeto. Corredor desatualizado: pergunta antes do Rebuild (corredor de referencia nunca entra no Rebuild). No fim mostra o resumo.
- **`-C3DIFC`**: a versao de linha de comando (sem janela), para scripts.
- **`C3DCODESETIFC`** (novo): acerta o Code Set Style dos corredores para o IFC: cria o estilo de shape SARJETA (cinza concreto) e da estilo aos codes que estavam sem item (shape Sarjeta/SARJETA -> SARJETA, link Sarjeta -> BASICO, que nao e exportado), com o Render Material de concreto. Mostra a lista antes, pede Aplicar/Cancelar, tudo numa operacao (U desfaz). Depois: Rebuild dos corredores e C3DIFC. O que a API do Civil 3D 2026 nao grava aparece como passo manual.
- **Corredor de referencia (data shortcut)**: criterio `CorredoresReferenciados` = "Nao" (padrao; fica de fora, com os eixos so dele, porque e exportado no desenho de origem), "Sim" ou "Perguntar". O resumo diz qual corredor ficou de fora.
- **Eixos**: criterio `Eixos` = "principais" (padrao: so os eixos centrais, Centerline, das baselines; ficam de fora bordos/offset, retornos e diversos), "todos" ou "nenhum". O JSON antigo (`EixosDosCorredores`) continua valendo. O resumo diz quantos entraram e quantos ficaram de fora.
- **Grelha simplificada** (opcao, desligada por padrao): no .ifc cada grelha em X vira uma chapa com o contorno e a mesma espessura; o desenho nao muda.
- **Lombofaixa**: a tampa dos cantos de cruzamento (uniao) com grelha agora sai em X como a grelha normal; Unir/Separar/Redesenhar mantem os handles das pecas e o Property Set C3D_TRAVESSIA.
- Teste (copia do DWG): uniao com 8 pecas, mesmos handles depois de Redesenhar/Unir/Separar, sem faixa duplicada nem triangulo oco (nao reproduziu). Grelha simplificada: vertices das 7 grelhas 61.596 -> 188, IFC 27,7 -> 23,5 MB. Com o KM_02 (2.118.0): 2 corredores, 36 eixos, 24,2 MB; sem ele (padrao): 1 corredor, 1 eixo principal (2 de bordo de fora), 14,9 MB. C3DCODESETIFC + Rebuild: 3 de 3 mudancas gravadas, IFC **sem nenhuma peca generica** (eram 200 de Sarjeta; IfcKerb 124 -> 170).
## 2.118.0 - IFC v1.0.0 (novo) / MFREBAIXO v1.26.0 / PassagemRampa v1.19.0: exportar IFC 4.3 com criterios (C3DIFC)

Pedidos do Heyvid em 13/11/2026 ("identifique os problemas desse ifc"; "ve se e possivel e se compensa um comando nosso para exportacao de ifc, de acordo com criterios que podemos definir").

- **`C3DIFC`** (novo modulo Ifc, tambem na DLL avulsa): exporta IFC 4.3 pela extensao IFC da Autodesk (IFCInfraExportSelected, sem janela), com criterios nossos num JSON por projeto ao lado do DWG (`<desenho>-C3DIFC.json`, criado do padrao em `%APPDATA%\Civil3D2026Plugin\Ifc\criterios-padrao.json`; opcao Criterios abre no Bloco de Notas): nome do projeto e do local, o que entra (corredores, eixos dos corredores, pecas da lombofaixa, superficies, layers extras) e a planilha de mapeamento (classe IFC por layer / estilo de shape / estilo de link; o que nao sai). O comando avisa corredor desatualizado e pergunta antes de fazer Rebuild, pergunta antes de substituir um .ifc, grava a planilha ao lado do .ifc (a extensao le sozinha, a configuracao global dela nao muda), seleciona e exporta, poe o nome do projeto/local no .ifc (a extensao gravava "Unknown"/"UnknownName") e grava um resumo em portugues ao lado do .ifc (pecas por classe, eixos, pecas com os dados do plugin, o que ainda saiu generico).
- Mapeamento padrao: MF-TRAVESSIA-3D -> IfcPavement.RIGID, -GRELHA/-TAMPA -> IfcPlate.COVER_PLATE, -VIGA -> IfcFooting.FOOTING_BEAM, -SINALIZACAO -> IfcSurfaceFeature.PAVEMENTSURFACEMARKING; shapes GUIA -> IfcKerb, PAVIMENTO 1/2 -> IfcPavement, Ref_SubLeito -> IfcEarthworksFill.SUBGRADE, SARJETA -> IfcKerb; nao exportar: hachuras (MF-TRAVESSIA, MF-REBAIXO), shapes Basic, links BASICO/PISTA/SECAO DATUM/Uncoded (as cascas por cima dos solidos). Planilha pronta tambem em G:\Meu Drive\Civil3D2026Plugin\ifc\ e gerador `tools/ifc/Make-IfcMapping.ps1`.
- Lombofaixa no IFC: Property Set C3D_TRAVESSIA tambem na faixa e nos triangulos (Objeto, Material "Pintura / termoplastico"); em todas as pecas os campos novos Peca, Classe_IFC e Codigo_Travessia (T01...). Viga baldrame com o topo pelo menos 3 cm abaixo do topo do plato, ponto a ponto (`VigaCobrimento`; antes encostava e aparecia como linha laranja na superficie).
- Diagnostico do IFC do Heyvid (13/11): nome do projeto/local nao vem das propriedades do desenho (a extensao grava "Unknown"; agora o C3DIFC corrige no arquivo); sem eixo e sem o KM_02 porque a exportacao do selecionado so leva o que foi selecionado (o C3DIFC seleciona os corredores e os eixos deles); 897 cascas e laterais vinham dos links sem estilo mapeado; material "Asfalto" vem do Render Material do Code Set.
- Teste (copia do DWG, 2 corredores + 1 travessia): sem janela, caminho com espaco; 2 corredores e 36 eixos; IfcKerb 119, IfcPavement 101, IfcCourse 134, IfcSurfaceFeature 22, IfcPlate 2, IfcFooting 2; genericos 200 (todos "Sarjeta": o code Sarjeta nao tem estilo de shape no Code Set; no IFC do Heyvid eram 1313 genericos); 27 pecas da lombofaixa com C3D_TRAVESSIA; nome do projeto e do local gravados.
- Pendente: sarjeta com classe (precisa do estilo de shape SARJETA no Code Set do corredor); grelha dos cantos de cruzamento ainda como chapa simples; opcao de grelha simplificada para deixar o IFC mais leve.
## 2.117.1 - QTO v0.18.1: aviso de volume sem formula e folga de arredondamento na conferencia

Resultado do teste sem tela da 2.117.0 (copia de C3D_PB_VIA_SS_GEO_V0, 5 corredores, 16/11/2026): QTOTODOS fechou 9 de 9 servicos com o total do proprio Civil (349 itens, todos pelo Handle do corredor) e os totais por corredor bateram com o "Takeoff Desenho" do QTOESTUDO.

- **Aviso de volume sem formula**: quando um Pay Item em m3 vem do Civil sem formula (origem "Corridor Link Code: ..." sem "Formula"), o valor e a AREA do link, nao o volume (caso do 03.01.02 Reforco de subleito no teste: 5844,17 "m3" igual a area). `QTOESTUDO` e `QTOTODOS` avisam na linha de comando; o `QTOTODOS` marca tambem na coluna "Observacao" da aba Total do Desenho. A correcao e no QTO Manager do DWG (formula do Pay Item).
- **Conferencia do QTOTODOS com folga de arredondamento**: o Civil arredonda cada item do relatorio a 2 casas, entao a soma pode diferir do total dele em ate 0,005 por item. O limite do FECHA passou a ser o maior entre 0,001, 0,01% do total e 0,005 x numero de itens (antes um servico pequeno com muitos itens podia sair CONFERIR sem motivo). Coluna nova "Itens" na planilha; a formula do Excel usa a mesma regra.

## 2.117.0 - QTO v0.18: painel C3DQTO, total de todos os corredores (QTOTODOS), tolerancia ajustavel

Respostas do Heyvid em 16/11/2026: comando para todos os corredores ("minha maior preocupacao e a certeza de que ele esta exportando corretamente os valores"), menu de opcoes com a tolerancia ajustavel (padrao 5%), tirar os testes da Ribbon, painel no lugar da linha de comando. Um eixo por vez na memoria por estaca continua como esta. Tubos/blocos com Pay Item ficam para o futuro.

- **`C3DQTO` (painel novo)**: lista os corredores do desenho com caixa de marcar e o eixo das estacas de cada um (lista suspensa quando o corredor tem mais de um), campos Intervalo e Tolerancia, "Abrir a pasta no fim" e os botoes **Gerar por estaca (marcados)**, **Total de todos os corredores** e Ajuda. Os botoes mandam os comandos `QTOESTUDO` / `QTOTODOS` ja com tudo escolhido (o trabalho roda dentro do comando). "Reler corredores" so le o desenho. Com varios marcados, gera uma memoria por corredor em sequencia; Esc para tudo.
- **`QTOTODOS` (comando novo)**: quantitativos de todos os corredores de uma vez. Pede ao Civil UM relatorio do desenho inteiro (sem dividir por estaca e sem nenhuma correcao) e reparte cada item pelo corredor dono (identificador do objeto; item sem identificador entra pelo nome do eixo, so quando o nome e de um unico corredor). Saida em `QTO_<DWG>__TODOS`: planilha `...__QUANTITATIVOS.xlsx` (abas "Por Corredor", "Total do Desenho" e "Metadados") e `...__RESUMO_ORCAMENTO.csv`.
- **Conferencia de fechamento** no QTOTODOS, por servico: soma dos corredores + "Fora de corredor" comparada com o total do Pay Item informado pelo proprio Civil no relatorio; sai FECHA ou CONFERIR (limite 0,01%). Nada some: o que nao e de corredor nenhum (tubos, blocos, item sem identificacao) aparece na coluna "Fora de corredor" e e avisado na linha de comando.
- **Alerta de quantidade fora do eixo** no `QTOESTUDO`: quando o total do corredor no desenho inteiro e diferente do total do eixo escolhido (corredor com outro eixo ou trecho fora das estacas), o resultado avisa quantos servicos estao nessa situacao e indica o `QTOTODOS`. Quando bate, diz que nada ficou fora do eixo.
- **Opcoes guardadas** em `%APPDATA%\Civil3D2026Plugin\qto.txt`: intervalo, tolerancia (padrao 5%) e abrir pasta. A tolerancia deixou de ser fixa no codigo; a linha de comando usa e guarda o ultimo intervalo.
- `TESTEQTO` e `QTOGEOTESTE` sairam da Ribbon (continuam funcionando pela linha de comando).

## 2.116.0 - QTO v0.17: eixo escolhido sozinho, trechos em estacas inteiras, Esc cancela, abre a pasta no fim

Pedido do Heyvid em 16/11/2026 ("consegue entender o que faz o comando do QTO? ... ja aproveita para melhorar, aprimorar e resolver possiveis problemas"). Revisao do `QTOESTUDO`; o motor (Takeoff nativo do Civil filtrado pelo corredor) nao mudou.

- **Eixo de referencia sem clicar**: depois de escolher o Corridor, o comando usa o Alignment da baseline dele. Se o corredor tem mais de um eixo, lista os nomes numerados e pede o numero (antes era preciso clicar no Alignment no desenho, por baixo do corredor, e dava erro se clicasse num eixo de fora).
- **Trechos fechando em estacas inteiras**: os limites passam a ser multiplos do intervalo contados da estacao 0. Eixo que comeca em 0+7,35 gera 0+7,35 -> 1+0,00, depois 1+0,00 -> 2+0,00... (antes saia 0+7,35 -> 1+7,35, 1+7,35 -> 2+7,35...). Eixo que comeca em estaca inteira nao muda. Os totais sao os mesmos; muda so a divisao por trecho.
- Limites calculados por indice, sem somar o intervalo repetidamente (com intervalo quebrado, ex. 0,1 m, podia sobrar um trecho final minusculo).
- **Esc cancela** entre um trecho e outro (o Civil gera um relatorio por trecho e em eixo longo demora). Cancelado, nao grava memoria parcial.
- No fim pergunta se abre a pasta (Enter = Sim) ja com a planilha selecionada.
- Avisa quando o desenho nao foi salvo (a saida vai para a pasta temporaria do Windows).
- Erros e resumo da execucao vao para o log do plugin (`C3DLOG`), com o detalhe tecnico do erro.
- Textos de resultado e do RESUMO.txt mostram a versao real do modulo (estavam fixos em "v0.16").
- README ganhou a secao do QTO (nao tinha).

## 2.115.0 - MFREBAIXO v1.25.0 / PassagemRampa v1.18.0: etiquetas arrastaveis, etiqueta das travessias, selecionar no desenho, IFC 4.3

Pedidos do Heyvid em 13/11/2026 ("arrastar a label da identificacao do rebaixo"; "selecionar pelo painel os elementos que bem entender"; "label para as travessias tambem"; pergunta sobre o IFC 4.3).

- **Etiquetas arrastaveis** (R01... e T01...) na planta geral e na planta do rebaixo: arrastar com o mouse muda o lugar; a posicao fica guardada no desenho (dicionario C3D_MFREBAIXO_ETIQUETAS, em metros a partir do rebaixo/travessia, entao acompanha o zoom); afastada, aparece uma linha fina ligando ao rebaixo. Clique continua selecionando, duplo clique abre a planta do rebaixo (ou o 3D da travessia). Textos > **Repor etiquetas** volta todas para a posicao automatica. Posicao automatica melhor: primeiro do lado de fora (calcada) e nunca em cima de uma travessia.
- **Etiqueta das travessias** na planta (T01 R19-R20, azul), ligada/desligada em Textos > Etiqueta das travessias. Codigo curto T01, T02... (na ordem dos rebaixos; uniao = U..) tambem na lista de travessias.
- **Selecionar no desenho** (o painel pede e o comando **`MFREBAIXOSELECIONARPAINEL`** faz a selecao dentro de comando, o jeito seguro do AutoCAD): botao nas Propriedades do rebaixo (hachuras dos rebaixos selecionados) e da travessia (menu: tudo, so solidos 3D, plato, grelhas/tampas, vigas, sinalizacao 3D, planta). Seleciona no Civil com grips (pickfirst) o que esta selecionado no painel (Ctrl/Shift soma), para usar em qualquer comando (IFC, mudar layer, isolar, propriedades). Avisa se a layer das hachuras esta trancada. Comando novo **`MFTRAVESSIASELECIONAR`** (Todas/Clicar + filtro de pecas) para usar sem o painel.
- **IFC 4.3**: conferido nesta maquina: a extensao IFC do Civil 3D 2026 esta instalada (comandos IFCInfraExport e IFCInfraExportSelected; mapeamento IFC4X3_ADD2). Exportacao de teste (copia do DWG): MFTRAVESSIASELECIONAR > Solidos e depois IFCInfraExportSelected -> 18 solidos da lombofaixa como IfcBuiltElement (nome = layer, malha triangulada) e o Property Set C3D_TRAVESSIA saiu como Pset (Material, Objeto, Tipo, Rebaixo_A/B...) no plato, grelhas e vigas. A classe IFC vem da planilha de mapeamento por nome de layer (pode ficar ao lado do DWG: "<desenho>-IfcInfraExportMapping-IFC4X3_ADD2.xlsx"); proposta: MF-TRAVESSIA-3D -> IfcPavement.RIGID, -GRELHA/-TAMPA -> IfcPlate.COVER_PLATE, -VIGA -> IfcFooting.FOOTING_BEAM, -SINALIZACAO -> IfcSurfaceFeature.PAVEMENTSURFACEMARKING, hachuras (MF-TRAVESSIA, MF-REBAIXO) fora.
- Propriedades do rebaixo: elevacao do centro lida do modelo do rebaixo (na planta geral saia 0.000); "Declividade padrao da peca (parametro iRampa)"; rotulos dos campos com largura e quebra de linha (nao cortam mais).
- Altura normal de referencia: as secoes que caem dentro de outro rebaixo do mesmo lado sao puladas (senao a rampa sumia: "Rampa de saida 0,00 m" com REB -0 cm, caso do R19). Vale para rebaixos lancados ou reaplicados a partir desta versao; os ja lancados mudam ao reaplicar (Aplicar, edicao na lista, travessia).
- Teste (copia do DWG): etiqueta R03 arrastada 3 m x 4 m (mudou ~267 x 252 px no zoom do teste), gravada no desenho e de volta com Repor etiquetas; lista de travessias com "T01  R03 - R04"; selecao pelo painel -> MFREBAIXOSELECIONARPAINEL selecionou 18 solidos; MFTRAVESSIASELECIONAR > Solidos + IFCInfraExportSelected gerou o .ifc (18 IfcBuiltElement, Pset C3D_TRAVESSIA no plato, grelhas e vigas).
## 2.114.1 - MFREBAIXO v1.24.1 / PassagemRampa v1.17.1: hachura tambem no pedaco do rebaixo na baseline vizinha

- O pedaco do rebaixo que continua na baseline vizinha (ex. "SARJETA 15", "SARJETA 14" das esquinas) ganha a hachura em planta com as mesmas regras (layer MF-REBAIXO, rampa ou trecho rebaixado conforme a Transition do pedaco), lendo a faixa daquela baseline. Redesenhar hachuras (MFREBAIXOHACHURA e painel), Remover e MFREBAIXOAPAGAR tratam o pedaco junto (a hachura dele leva o nome do rebaixo).
- Teste (copia do DWG): estaca 358,079 com altura 0: 4 hachuras (antes 3; a rampa na "SARJETA 15" agora tem a dela); trecho 356,8-360,2 atravessando a divisa: 4 (antes 2); travessia R01-R02 com centralizar: R01 e R02 com 4 cada (pedacos na "SARJETA 14" e "SARJETA 08"); MFREBAIXOHACHURA redesenhou 8; Remover apagou as 4.
## 2.114.0 - MFREBAIXO v1.24.0 / PassagemRampa v1.17.0: rebaixo atravessando regions e baselines, apagar clicando, selecao com Ctrl no monitor, lombofaixas ocultas em planta

Pedidos do Heyvid em 13/11/2026 ("e so invadir a outra regiao tambem"; "selecao multipla com ctrl no monitor"; "comando para deletar rebaixo clicando em cima pelo model"; "funcionar entre duas regioes tambem"; "botao para ocultar representacao da lombofaixa em planta").

- **Rebaixo sobre a cadeia de meio-fio**: o rebaixo inteiro (rampas **e trecho rebaixado**) pode atravessar a divisa. A cadeia e a Region do rebaixo, as Regions coladas da mesma baseline e, onde a baseline acaba, a **baseline vizinha** cujo meio-fio encosta na ponta (ate 2 m) e segue no mesmo sentido (ate ~30 graus; o retorno da esquina, que vira de lado, nao entra), por exemplo as baselines "SARJETA xx" das esquinas. Cada pedaco vira um Transition Set na Region dele (`..._PARTE_ENTRADA`, `_PARTE_SAIDA`, `_BL` quando e outra baseline) com a altura continua na divisa; o set principal guarda as estacas e valores do rebaixo inteiro no comentario, e painel, lista, Reaplicar, Renomear, Remover e travessia tratam tudo como um rebaixo so. A altura normal de referencia e lida na secao mais proxima antes/depois do trecho em qualquer pedaco da cadeia. So sem continuacao a rampa e cortada, com aviso.
- O 2o clique do `MFREBAIXO` pode cair noutra Region da mesma baseline (antes: erro "deve estar na mesma Region").
- Travessia: o "centralizar" agora estica o trecho rebaixado alem da divisa. R01-R02 da copia do DWG: R01 vai de 48,633 a 53,833 (passa 0,66 m para a "SARJETA 14"); conferencia meio-fio x lombofaixa: R02 de 5,7-11,2 cm para -0,6 a 0,1 cm (rente), R01 de -0,1 a 1,7 cm.
- **`MFREBAIXOAPAGAR`** (novo; botao "Apagar clicando no desenho" no painel): clique em cima de um ou mais rebaixos (hachura ou meio-fio; clicar de novo tira), Enter, ve a lista e as travessias que usam esses rebaixos e escolhe Sim (so rebaixos), Tambem (rebaixos e travessias) ou Nao. Sai tudo, inclusive os pedacos nas regions/baselines vizinhas. U desfaz.
- **Ocultar lombofaixas em planta** (botao no painel, grupo Travessia, e comando novo **`MFTRAVESSIAPLANTA`**): oculta ou mostra so a representacao em planta das travessias (hachuras do plato, rampas, faixa e triangulos, inclusive da uniao), sem apagar nada e sem mexer nos solidos 3D (plato, grelha, vigas, faixa 3D). O estado fica gravado na configuracao; travessias novas e Redesenhar seguem o estado. Clique de novo para voltar.
- **`MFTRAVESSIAAPAGAR`** (novo): clique num solido da lombofaixa (plato, grelha, viga, faixa) de uma ou mais travessias e confirme; os rebaixos ficam.
- **Monitor do painel**: Ctrl (ou Shift) + clique num rebaixo ou travessia na planta geral ou no 3D soma/tira da selecao da lista; o destaque amarelo no desenho mostra todos os selecionados; a edicao em lote da lista e o Remover valem para todos.
- Prompts do `MFREBAIXO` sem as opcoes/padrao repetidos ("[Reducao/AlturaFinal] <AlturaFinal> [Reducao/AlturaFinal]").
- Teste (copia do DWG): estaca 358,079 com altura 0 (o caso do Heyvid): a rampa de entrada continua na "SARJETA 15" (altura continua na divisa); trecho de 356,8 a 360,2 atravessando a divisa da baseline; rebaixos dos dois lados centrados na divisa entre regions 208,396 divididos com REB continuo; Renomear mantem o rebaixo inteiro; Remover tira todas as partes; MFREBAIXOAPAGAR marca/tira/remove pelo clique.
- Divisa entre duas regions da mesma baseline (caso da imagem do Heyvid): rebaixos dos dois lados centrados na divisa 208,396 da copia sao divididos em um set por region, com a altura continua; quando as regions tem meio-fio de altura normal diferente, cada pedaco rebaixa a partir da altura dele (antes: profundidade interpolada de uma ponta a outra, sobrava degrau). Travessia em cima da divisa: lado esquerdo rente (-0,7 a 0 cm). No lado direito da copia, a region "190 [Copy]" (assembly ST_LD_KASSEL) tem o meio-fio a 25 cm e ele nao desce com o REB (algo no corredor fixa o topo, provavelmente um target): ali sobra degrau e o painel avisa; e da montagem do corredor, nao do plugin.
- Limite: a hachura em planta so cobre a parte na baseline do rebaixo (o pedaco na baseline vizinha fica sem hachura); o pedaco na outra baseline, quando e o unico set dela, fica so desligado ao remover (o Civil nao apaga o ultimo set; use Limpar removidos).
## 2.113.0 - MFREBAIXO v1.23.0 / PassagemRampa v1.16.0 / Hydro v0.19.7 / Viario v0.15.6 / Secao v0.3.1: monitor dos paineis, lista editavel, declividade editavel, rampa na region vizinha

Pedidos do Heyvid em 13/11/2026.

- **Monitor dos paineis** (Rebaixo, Hydro, Viario, Secao): ao arrastar o divisor entre a vista e a lista abria uma faixa escura vazia (o divisor esticava a linha da barra das vistas, ou uma linha vazia escondida). Agora a vista e a barra ficam na mesma linha e o divisor so troca o tamanho da vista e da lista. No 3D do painel de rebaixos a ajuda do mouse fica numa faixa propria embaixo e nao cobre mais o cartao; a legenda de cores da planta tem fundo e fica por cima do desenho.
- **Propriedades** do rebaixo sem estacas (so codigo e comprimentos: rampa de entrada, trecho rebaixado, rampa de saida, total, com a declividade de cada rampa). Todos os valores podem ser selecionados e copiados (Ctrl+C), tambem no cartao do 3D; botao **Copiar tudo** (rebaixo e travessia).
- **Declividade das rampas do meio-fio editavel** por rebaixo (antes fixa no iRampa da peca, 8,33 %): nas propriedades e na lista, um valor para as duas rampas ou entrada/saida (`8.33/6`). O comprimento das rampas sai do desnivel dividido pela declividade e o rebaixo e reaplicado. Acima de 8,33 % so avisa (NBR 9050). No `MFREBAIXO`: opcao `Declividade` no primeiro clique (0 = iRampa da peca), a ultima fica gravada. Reaplicar (painel, travessia centralizada) mantem a declividade de cada rebaixo.
- **Lista editavel**: duplo clique na celula (ou F2) abre a caixa em cima dela; Enter aplica pelo mesmo caminho do Aplicar, Esc cancela, valor invalido avisa na barra de baixo e nada muda. Rebaixos: Nome, Comprimento, Altura final (cm ou m), Rampa (%). Travessias: Tipo, Altura, Plataforma, Rampas, Sarjeta. Varias linhas selecionadas (Ctrl/Shift) = o valor vai para todas, depois de confirmar quantas mudam (U desfaz); se uma falhar, ela volta como estava e as outras seguem. Duplo clique nas outras colunas continua dando zoom.
- **Rampa que passa da ponta da Region** ("e so invadir a outra regiao"): em vez do erro "a rampa ... ultrapassa o inicio da Region", o pedaco de fora vira um Transition Set na Region vizinha colada da mesma baseline (`..._PARTE_ENTRADA` / `_PARTE_SAIDA`), com a altura continua na divisa; painel, lista, hachura, Remover e reaplicar tratam tudo como um rebaixo so. A altura normal de referencia e lida na region vizinha quando a secao cai bem na divisa. Sem region vizinha colada (ou sem a peca MF do mesmo lado), a rampa e cortada na divisa com aviso, sem erro.
- Hachura e faixa do rebaixo juntam as secoes de todas as regions do trecho (cada region tem a sua copia da peca com o mesmo nome).
- Teste (copia do DWG): faixa vazia some com o divisor arrastado (1100x780 e 1920x1080); rebaixo na divisa da region 203 (estaca 358,079, altura 0): sem region colada antes, rampa cortada na divisa (0,51 m) com aviso; rebaixos na divisa 190 / 190 [Copy]: rampa de entrada e de saida continuam na region vizinha (REB 0,155 dos dois lados da divisa), 3 hachuras, Remover tira as 3 partes; declividade 5 % e 10/6 % recalculam as rampas; lote de 2 rebaixos com altura 10 cm; celula com valor invalido nao muda nada.
- Pendente: rampa que passa para uma baseline vizinha (outra baseline) e trecho rebaixado atravessando a divisa ainda nao.
## 2.112.0 - MFREBAIXO v1.22.0 / PassagemRampa v1.15.0: esconsa com rampas paralelas ao eixo ou perpendiculares a pista

Escolha do Heyvid em 12/11/2026 ("deixar as duas como opcao").

- Esconsa: opcao **Rampas da esconsa** [Paralelas/Perpendiculares] no comando (dentro de `esConsa`) e no painel. **Paralelas** (padrao, como na 2.111.0): linhas transversais do plato paralelas ao eixo inclinado. **Perpendiculares**: rampas, vigas e triangulos transversais a pista (o carro sobe de frente); so a faixa de pedestre fica inclinada; a plataforma cresce o desalinhamento entre os rebaixos; cada grelha fica no seu rebaixo. Guardada na travessia e como ultimo padrao.
- Corrigido: perguntas com explicacao dentro dos colchetes (posicao da viga, desde a 2.108.1, e as da esconsa) faziam o AutoCAD recusar qualquer resposta ("Invalid option keyword"). Agora a explicacao vem antes e os colchetes so tem as opcoes.
- Teste (copia do DWG, rebaixos desalinhados 2 m, 5 + 2x1,5 m): paralelas 6,58 m3; perpendiculares 8,22 m3 (plataforma 2 m mais comprida), Refazer igual.
## 2.111.0 - MFREBAIXO v1.21.0 / PassagemRampa v1.14.0: lombofaixa esconsa, grelha em X, grelha 1 cm alem do pe do meio-fio, duplo clique na roda

Pedidos do Heyvid em 12/11/2026 (teste da 2.110.0).

- **Lombofaixa esconsa**: os dois rebaixos nao precisam estar frente a frente. Se estiverem desalinhados mais de 0,30 m ao longo da pista, a travessia sai esconsa por padrao (opcao `esConsa` [Esconsa/Reta]): o eixo liga o centro de um rebaixo ao do outro e as linhas transversais (pes e topos das rampas, vigas, faixa, triangulos) ficam paralelas a ele; a plataforma vira um paralelogramo, as listras da faixa seguem o sentido dos carros com as pontas no eixo inclinado, e cada rebaixo (e a grelha dele) fica no proprio centro. Esconsidade em graus nas propriedades (Property Set) e no painel; Refazer, editar e uniao usam os pontos guardados de cada lado.
- **Grelha em X**, como a hachura da planta (barras a +-45 graus com a sarjeta, vaos em losango), num solido so por grelha (chapa menos os vaos numa subtracao so); se a subtracao falhar, fica a de barras transversais. Custa ~3 s por grelha no desenho.
- **Grelha 1 cm alem do pe do meio-fio** (encosta na face): parametro "grelha alem do pe do meio-fio", padrao 0,01 m, editavel; hachura em planta junto.
- Trecho rebaixado com 10 cm de folga em cada ponta alem da plataforma (o meio-fio comecava a subir exatamente na ponta).
- **Duplo clique na roda (botao do meio)** enquadra tudo nas vistas do painel (3D, planta, perfil, secao), como no AutoCAD; o duplo clique esquerdo nao mexe mais na vista.
- Teste (copia do DWG): rebaixos desalinhados 2 m (est. 100 e 102), 5 + 2x1,5 m: travessia esconsa, plato 6,58 m3, refeita igual; grelha em X com 185 barras e 0,91 m2 de area livre.
## 2.110.0 - MFREBAIXO v1.20.0 / PassagemRampa v1.13.0: lombofaixa rente ao meio-fio em toda a plataforma, clique no 3D, grelha mais longa, sem cunha na esquina

Pedidos do Heyvid em 12/11/2026 (teste da 2.109.0 no DWG dele).

- **Encontro com o meio-fio rebaixado**: a altura do plato sobre a pista passa a ser calculada linha a linha (topo do meio-fio = fundo da sarjeta + altura livre, em cada ponto), e nao uma so por lado: com o fundo da sarjeta nao paralelo a borda da pista a lombofaixa descolava ate 14 cm do meio-fio na ponta da plataforma. Com "centralizar", o trecho rebaixado fica pelo menos do tamanho da plataforma (se a rampa do rebaixo nao couber na region, fica o comprimento original, com aviso). Conferencia no comando e no painel (botao **Conferir meio-fio x lombofaixa**): topo do meio-fio x lombofaixa ao longo da plataforma, aviso acima de 1 cm.
- **Sem cunha na esquina**: a rampa que acompanha a curva da esquina para quando a curva vira mais de ~50 graus e nao se afasta mais de 1 m do alinhamento do meio-fio (antes formava um triangulo comprido sobre a rua transversal, no 3D e na hachura).
- **Grelha mais longa**: passa 0,50 m da plataforma em cada ponta (editavel, "extensao"), descendo com a rampa; hachura em planta junto.
- **Clique no 3D do painel** (nas duas categorias): clicar na lombofaixa (plato, rampa, grelha, viga, faixa) seleciona a travessia, mostra a ficha dela e da peca clicada no quadro do 3D e as Propriedades embaixo; clicar num rebaixo continua mostrando o rebaixo.
- Reaplicar os rebaixos nao para a travessia: se um rebaixo nao couber, o comando tenta o comprimento original e, se precisar, mantem o antigo, com aviso.
- Alturas estranhas nos rebaixos do DWG dele (R05/R06/R08 com 1 a 2 cm): vieram da 2.108.1 (correcao de altura que subia o valor pedido) e do corredor ainda com o MFSARJETA v1.24, que nao deixa o meio-fio subir acima do normal (o log avisa). Na 2.109.0 em diante a correcao nao existe mais; para o meio-fio subir, importar o MFSARJETA v1.25 no desenho.
## 2.109.0 - MFREBAIXO v1.19.0 / PassagemRampa v1.12.0: lombofaixa ate o topo do meio-fio, grelha com barras, regions, mais rapida

Pedidos do Heyvid em 12/11/2026 (depois de testar a 2.108.1). Inclui a 2.108.2 da outra frente (dois pontos do rebaixo em qualquer ordem), compilada e testada aqui.

- **Lombofaixa ate o topo do meio-fio**: na semi-elevada, o valor pedido e a **altura livre final** do meio-fio (do fundo da sarjeta ao topo, padrao 0,12 m), a mesma que o MFREBAIXO aplica; a lombofaixa chega no topo do meio-fio que resulta (fundo da sarjeta + altura livre), em cada lado, e nao e mais "borda da pista + 12 cm" com o rebaixo corrigido depois. O resumo mostra a elevacao do topo do meio-fio e a altura do plato sobre a pista em cada lado. Refazer, uniao e painel seguem a altura livre real de cada rebaixo.
- **Grelha metalica modelada**: solido vazado de verdade (quadro + barras transversais a sarjeta, vaos abertos), num solido so por grelha; padrao barra 2 cm, vao 3 cm, espessura 3 cm (editaveis no comando e no painel). Propriedades: numero de barras e area livre.
- **Lombofaixa entre regions**: o meio-fio da mesma peca em regions vizinhas (outra assembly, mesmo nome) e lido como um so (antes ficava so o de uma region e o contorno falhava na divisa); ponto da superficie de topo que cai num buraco na divisa usa os vizinhos (0,3 m) antes da reta. O log diz quantos trechos foram juntados.
- **Mais rapida**: tempos no log por etapa (`tempo:`). R01-R02 no DWG da Waldir: 49 s -> 36 s quando os rebaixos mudam (sem a correcao de altura; os rebaixos sao removidos com um Rebuild so); sem mudar os rebaixos, ~4 s. Sem o Regen do desenho inteiro no fim. O que sobra e o Rebuild do corredor ao reaplicar rebaixos.
- MFREBAIXO: inicio e fim do trecho em qualquer ordem tambem pelo painel e pelo reposicionar (so a mesma estaca e recusada).
## 2.108.2 - MFREBAIXO v1.18.2 / PassagemRampa v1.11.2: os dois pontos do rebaixo em qualquer ordem

Pedido do Heyvid em 12/11/2026 ("o programa pode se virar pra aceitar qualquer sentido do lancamento dos intervalos").

- `MFREBAIXO`: o 2o ponto pode ser clicado antes ou depois do 1o no sentido da baseline; o comando troca sozinho. Saiu o erro "O 2o ponto deve estar depois do 1o ponto no sentido crescente da Baseline". So recusa quando os dois cliques caem na mesma estaca.
- A linha de comando diz que a altura livre final e medida do fundo da sarjeta (pe do meio-fio) ate o topo do meio-fio. A conta ja era essa; so o texto mudou.

## 2.108.1 - MFREBAIXO v1.18.1 / PassagemRampa v1.11.1: viga baldrame no comeco da plataforma

Escolha do Heyvid em 12/11/2026.

- A viga baldrame passa a ficar, por padrao, no **comeco da plataforma** (encontro rampa/plataforma, nas duas pontas), acompanhando a rampa se o comprimento dela mudar. Ali ela entra a altura toda do plato (12 cm na semi-elevada), com 15 cm enterrados; no pe da rampa entrava so 0,5 a 1,6 cm.
- Comando (opcao `Vigas`): posicao [Plataforma/Pe/Medida]; painel: caixa "Viga no comeco da plataforma (acompanha a rampa)" ou recuo em metros a partir do pe da rampa. Na uniao, a viga fica no comeco da plataforma do lado da rampa que existe.
- Travessias ja desenhadas guardam a posicao delas; so mudam se forem editadas.
- Teste (copia do DWG, R01-R02 5 + 2x1,5 m): vigas de 10,10 e 9,57 m, 15 x 27 cm (15 cm enterrados, 12 cm dentro da lombofaixa), cerca de 0,41 m3 cada; editar a rampa para 1,0 m levou as vigas junto, com os mesmos handles.
## 2.108.0 - MFREBAIXO v1.18.0 / PassagemRampa v1.11.0: grelha metalica na sarjeta, vigas baldrame, editar a travessia sem recriar

Pedidos do Heyvid em 11/11/2026, depois de testar a 2.106.0.

- **Grelha metalica** sobre a sarjeta (padrao no lugar da tampa de concreto, que ficava sem espaco para a agua): solido de 3 cm (editavel) no nivel do plato, layer `MF-TRAVESSIA-GRELHA`, mesma hachura em planta. Opcao `cObertura` no MFTRAVESSIA [Grelha/Concreto/Nenhuma] e no painel. Property Set com material, comprimento, largura, espessura, area, volume e quantidade.
- **Vigas baldrame** nas duas pontas da lombofaixa (pes das rampas), transversais a rua, de borda a borda da pista: padrao 15 cm de largura x 30 cm de altura, 15 cm enterrados abaixo da superficie de topo. A parte de cima vai ate onde a lombofaixa deixa, ponto a ponto (nunca passa do topo); o comando e o painel dizem quanto ficou dentro. Recuo a partir do pe da rampa editavel (padrao 0). Layer `MF-TRAVESSIA-VIGA`, Property Set com comprimento, secao real e volume. Opcao `Vigas` no comando e no painel.
- **Editar sem recriar**: redesenhar/editar uma travessia (painel, MFTRAVESSIAREFAZER, uniao) troca o corpo das pecas existentes e mantem o mesmo objeto (handle) e o Property Set, como no C3DSOLIDLIGAR (`SwapIdWith`); so cria ou apaga o que sobra ou falta.
- **Sem recusas na insercao de travessias**: plataforma, rampa, altura, rebaixos fora de frente, plato acima/abaixo do meio-fio e meio-fio que acaba viram aviso e o comando segue (limitado pelo alinhamento do meio-fio quando ele acaba). So para quando nao ha largura nenhuma para o plato.
- Painel, aba Propriedades da travessia: quantidades lidas do desenho (lombofaixa, grelhas, vigas com secao real e volume, total de concreto) e os campos novos (cobertura, espessuras, vigas, largura, altura, parte enterrada, recuo). Coluna "Sarjeta" na lista.
- Teste (copia do DWG, R01-R02 com 5 + 2x1,5 m): plato 7,73 m3, grelhas 4,0 x 0,5 m (3,5 cm livres para a agua no R01, contra -3,5 cm da tampa de concreto), vigas de 10,24 e 9,47 m; editar para 4 + 2x1,0 m com recuo 0,30 manteve os 52 handles.
## 2.107.0 - MFREBAIXO v1.17.0 / PassagemRampa v1.10.0 / MFSARJETA v1.25: meio-fio com qualquer altura final (tambem acima da normal)

Pedido do Heyvid em 11/11/2026 ("permitir meio-fio com alturas superiores, ou melhor, qualquer altura que eu bem entender").

- `MFREBAIXO` e painel de rebaixos: a altura final nao tem mais teto. Acima da altura normal o meio-fio **sobe** no trecho (rampas de subida e descida com a mesma declividade `iRampa`); abaixo continua rebaixando. So nao aceita altura negativa. Na linha de comando, no modo "quanto abaixar", valor negativo sobe.
- **MFSARJETA v1.25** (`subassemblies/MFSARJETA/MFSARJETA_v1.25.pkt`): `REB` negativo sobe o meio-fio. A peca estica assim que o enterrado ficaria menor que o minimo (`EMB`), sem salto ao longo das rampas; se a secao normal ja tinha enterrado menor, ele e mantido (corrigido no teste de 11/11/2026: antes so esticava quando o exposto passava da altura da peca e na rampa sobravam 9 mm enterrados). Com calcada, a rampa desce do topo levantado ate a calcada normal com `iRampa`. **Para subir, o corredor precisa estar com a v1.25**; com a peca antiga o meio-fio nao sobe (rebaixar continua igual).
- Vista Secao: o texto da elevacao do topo do meio-fio nasce acima da cota "topo" (antes ficava por cima dela).

## 2.106.0 - MFREBAIXO v1.16.0 / PassagemRampa v1.9.0: menu de travessias no painel e travessias no 3D

Pedido do Heyvid em 11/11/2026 ("nao tem menu para ela no painel; falta aparecer no 3d").

- Painel de rebaixos: categoria nova **Travessias**. A lista mostra cada travessia (rebaixos A-B, tipo, altura, plataforma, rampas, tampa, volume do plato, uniao) e as unioes de cruzamento. Selecionar destaca o contorno do plato no desenho (amarelo, temporario) e leva a planta/3D do painel para o rebaixo de um lado. Duplo clique da zoom.
- Aba Propriedades da travessia: id, objetos gravados, elevacao, volume, rebaixos, superficie de topo; **editar** tipo, altura, plataforma, rampas e tampa e **Aplicar e redesenhar** (os dados ficam guardados no solido; a uniao e refeita junto). A altura final dos rebaixos nao muda pelo painel (o aviso explica).
- Barra de comandos, grupo Travessia: Nova travessia, Editar travessia, Redesenhar a selecionada, Redesenhar todas, Unir travessias do cruzamento, **Separar a uniao**, **Apagar travessia** (confirmacao dizendo o que sai e que os rebaixos nao mudam; U desfaz) e Zoom na travessia.
- **Planta geral e planta do rebaixo**: travessias desenhadas por cima (plato, rampas, tampas, faixa e triangulos), a selecionada com contorno.
- **3D do painel**: os solidos das travessias (plato, tampas e a pintura de 3 mm) aparecem junto com o corredor, lidos do proprio desenho (Brep do AutoCAD). Clicar no plato mostra a elevacao do ponto.
- O painel se atualiza sozinho depois de MFTRAVESSIA, MFTRAVESSIAREFAZER e MFTRAVESSIAUNIR.
- Teste (copia do DWG, painel fora da tela): travessia R01-R02 lida com 50 objetos, 2540 triangulos, 26 contornos, 7,73 m3; editar para 4 + 2x1,0 m redesenhou (5,91 m3); apagar tirou tudo.
## 2.105.3 - MFREBAIXO v1.15.3 / PassagemRampa v1.8.3: rampa acompanha a curva da esquina; lombofaixa que "nao aparecia"

- **Lombofaixa nao gerada no teste do Heyvid (15:06)**: o log mostrava `Common Language Runtime detected an invalid program` no desenho da travessia. Causa: a entrega da 2.105.2 sobrescreveu `atual\Civil3D2026Plugin.dll` no Google Drive 10 s antes, com o Civil aberto usando esse arquivo (no G: o Windows nao trava a DLL carregada; o .NET le cada metodo do arquivo so na primeira vez que ele roda). A mesma 2.105.1 desenha normalmente no Civil 3D aberto do zero (conferido no acad.exe, com e sem o painel aberto). **A entrega agora nao troca nem apaga DLL com o Civil aberto**: so grava as copias com a versao no nome e avisa (`tools/CivilAberto.targets`, `Copy-DllFdx.ps1`).
- Se o desenho da travessia falhar depois de os rebaixos terem sido reaplicados, a mensagem diz isso e que U volta. No fim do MFTRAVESSIA, do Refazer e da uniao, o comando rele o desenho e diz o que ficou gravado: objetos por layer (avisa layer desligada/congelada) e a caixa e elevacao do plato.
- **Rampa acompanha a curva da esquina** (escolha do Heyvid): quando o meio-fio reto acaba e a continuacao e o retorno da esquina (outra baseline), a borda da travessia segue a curva ate ela ficar de lado; depois disso (boca da rua transversal), a borda e o prolongamento do alinhamento do meio-fio, com aviso. O sentido da linha vizinha e lido no ponto mais perto da ponta (a SARJETA 14 da Waldir sai para tras e depois vira).
- Waldir Soeiro, R01-R02 com 5 m + 2 x 1,5 m: agora cabe. Do lado do R01 a rampa segue a curva da SARJETA 14; do lado do R02 emenda na SARJETA 08. Solido de 7,73 m3, topo no centro 949,851, planta 49,0 m2 (plato) + 16,7 / 14,3 m2 (rampas).
## 2.105.2 - MFREBAIXO v1.15.2 / PassagemRampa v1.8.2: travessia continua no meio-fio da baseline vizinha

Pedido do Heyvid em 11/11/2026 ("o corredor nao acaba, so troca de baseline naquela regiao").

- A leitura do meio-fio da travessia (MFTRAVESSIA, MFTRAVESSIAREFAZER e uniao) so olhava a baseline do rebaixo. Agora, quando o trecho lido nao cobre a travessia, emenda o meio-fio de outra baseline/corredor que passa a menos de 1,5 m da ponta (encostando ou sobreposta) e segue no mesmo sentido; fica so a parte alem da ponta, com o XYZ absoluto. Retorno de esquina e o outro lado da rua ficam de fora. O log diz o que foi emendado, a distancia e a diferenca de elevacao na emenda.
- Waldir Soeiro: do lado do R02 o meio-fio continua na SARJETA 08 (sobreposta 0,40 m, 1,3 cm de diferenca, sem degrau). Do lado do R01 a ponta (est. 49,106) e o comeco do retorno da esquina (SARJETA 14, vira para a rua transversal): ali a travessia de 5 + 2x1,5 m continua sem caber; a mensagem agora explica e sugere afastar os rebaixos ou unir as travessias do cruzamento.
## 2.105.1 - MFREBAIXO v1.15.1 / PassagemRampa v1.8.1: travessia compilada e testada no DWG da Waldir Soeiro

Build e teste no LAPTOP-11TNS6P8 (accoreconsole, copia do DWG, 11/11/2026).

- Nao compilava: `Color` ambiguo em `MFTravessia.cs` (AutoCAD x System.Drawing).
- **Topo do meio-fio nao era lido**: o MFSARJETA marca o meio-fio com GUIA / MF_T30, sem "Curb". A travessia elevada nao funcionava e o aviso de altura ficava sem base. Agora vale a mesma regra do painel (Curb, GUIA*, MF_*).
- **Lado errado no Refazer e na uniao**: os dois lados da rua costumam estar na mesma baseline (MFSARJETA_ESQ/DIR); o rebaixo de cada lado era procurado sem olhar o lado, entao os dois lados pegavam o mesmo rebaixo (aviso falso de altura e, na elevada, altura do meio-fio do outro lado). Agora filtra pelo lado.
- **Altura final acertada no eixo**: o REB e um so no trecho e o meio-fio muda de altura ao longo dele (no R01 o topo ficava 2,3 cm abaixo do plato). Depois de reaplicar, o comando confere o topo do meio-fio no eixo e, se nao bateu (mais de 0,5 cm), reaplica uma vez compensando. O Refazer avisa pela mesma conta (topo do meio-fio x plato).
- Travessia que passa do comeco/fim do corredor: a mensagem diz as estacas que a travessia precisa e onde o meio-fio existe.
- Tampas dos cantos da uniao com o Property Set `C3D_TRAVESSIA`.
## 2.105.0 - MFREBAIXO v1.15.0 / PassagemRampa v1.8.0: unir travessias do cruzamento, superficie de topo escolhida, solidos da sinalizacao

Pedidos do Heyvid de 11/11/2026, logo depois do 2.104.0.

- Comando novo **`MFTRAVESSIAUNIR`** (botao **Unir travessias do cruzamento** no painel): lance as travessias do cruzamento (ex. as 3 de um T), selecione todas e o plugin faz **um plato so**, limitado pelo meio-fio. Do centro do cruzamento saem raios (a cada 3 graus e na direcao de cada vertice); cada um para na primeira linha: a borda da pista lida do corredor (todas as pecas MF/MFSARJETA em volta, inclusive os cantos) ou a borda de fora da plataforma de uma travessia. O plato e um solido em leque/aneis de 1 m sobre a superficie de topo, na altura das travessias. Em cada travessia fica so a **rampa de fora** (o plato e a rampa de dentro saem), com faixa, tampas e triangulos. Nos cantos a sarjeta fica livre com **tampa de concreto** por cima, como nas travessias. Contorno aberto (falta meio-fio num canto ou faltou uma travessia) da erro explicando. Opcao **Separar** devolve as travessias inteiras. O `MFTRAVESSIAREFAZER` refaz tambem as unioes.
- **Superficie de topo escolhida**: o `MFTRAVESSIA` lista as superficies do desenho e pede a de topo antes de tudo; a escolha fica como padrao (so pergunta de novo se a superficie nao existir no desenho) e pode ser trocada na opcao `sUperficie`. Fica guardada na travessia para o Refazer. "0 = automatica" continua usando a de topo do corredor.
- **Solidos da sinalizacao**: cada listra da faixa e cada triangulo das rampas sai tambem como solido de 3 mm por cima do plato (layer `MF-TRAVESSIA-SINALIZACAO`), acompanhando o topo.
- Os dois rebaixos da travessia sao sempre escolhidos por clique (saiu a escolha automatica do par).

## 2.104.1 - MFREBAIXO v1.14.1 / PassagemRampa v1.7.1: clicar num ponto para ver a elevacao

Pedido do Heyvid em 11/11/2026 ("clicar no ponto e ver a elevacao, principalmente do topo do mf").

- **Vista Secao**: clique (sem arrastar) num ponto da peca gruda no vertice mais proximo e mostra a elevacao dele, com o nome quando e um ponto conhecido (topo/fundo do meio-fio, linha d'agua, borda da pista); clique de novo no ponto para tirar; o texto pode ser arrastado. Link **elevacao do topo** deixa a elevacao do topo do meio-fio ligada em todas as secoes; **limpar pontos** tira tudo.
- **3D**: clicar em qualquer ponto acrescenta ao quadro "Ponto clicado: elevacao ..." (clicar num rebaixo continua selecionando o rebaixo).

## 2.104.0 - MFREBAIXO v1.14.0 / PassagemRampa v1.7.0: travessia elevada/semi-elevada entre rebaixos (MFTRAVESSIA)

Segunda parte do plugin de rebaixos, pedida pelo Heyvid em 11/11/2026, com a planta GPAA (Drawing1.dxf) e o detalhe de lombofaixa como referencia.

- Comando novo **`MFTRAVESSIA`**: liga dois rebaixos frente a frente com uma lombofaixa. Clique nos **dois rebaixos** no desenho (comando ou botao **Travessia entre rebaixos** no painel); nao ha escolha automatica do par, a pedido do Heyvid. Tipo **semi-elevada** (padrao, 12 cm acima da borda da pista) ou **elevada** (nivel da calcada, lido da altura do meio-fio); plataforma 5,00 m e rampas de 1,50 m (detalhe de lombofaixa), tudo ajustavel e lembrado.
- **Plato em solido 3D** de borda a borda da pista, perpendicular a ela no eixo entre os dois rebaixos: a base segue a **superficie de topo do corredor** (nome com TOP; sem superficie, reta entre as bordas) a cada 0,5 m, o topo e base + altura e nas rampas cresce de 0 ate a altura. Malha de triangulos convertida em Solid3d (montada perto da origem por causa das coordenadas UTM); layer `MF-TRAVESSIA-3D`, Property Set `C3D_TRAVESSIA` (tipo, altura, plataforma, rampa, extensao, elevacao do topo, tampa, rebaixos) para a federacao BIM.
- **Sarjeta livre com tampa de concreto** por cima (pedido do Heyvid): solido de 10 cm (ajustavel) da borda da pista ao pe do meio-fio, ao longo da plataforma, com o topo no nivel do plato; o comando informa quanto fica livre para a agua (`MF-TRAVESSIA-TAMPA`).
- **Planta**: plato em cinza e rampas em cinza claro (`MF-TRAVESSIA`), faixa zebrada e triangulos brancos nas rampas com a ponta para o plato (`MF-TRAVESSIA-SINALIZACAO`), hachura da tampa.
- **Rebaixos acertados** (semi-elevada): os dois rebaixos vao para o eixo da travessia e a altura final deles passa a deixar o topo do meio-fio no nivel do plato. Antes de mexer, o comando lista o que muda em cada rebaixo e pede confirmacao (U desfaz). Se o rebaixo nao voltar, o antigo e mantido.
- **`MFTRAVESSIAREFAZER`**: redesenha as travessias (todas ou selecionadas) com o corredor atual, pelos dados guardados no solido do plato, e avisa se a altura de um rebaixo nao bate mais com o plato.

## 2.103.2 - MFREBAIXO v1.13.2 / PassagemRampa v1.6.2: elevacao absoluta no painel, cota da sarjeta abaixo da peca

Conferido no DWG da Waldir Soeiro (copia, 11/11/2026).

- **Elevacao errada (-0,094 no R01, 0,220 no R02)**: a elevacao dos pontos do corredor (`StationOffsetElevationToBaseline.Z`) e **relativa ao perfil da baseline**, e o painel jogava fora a parte do perfil. Agora o modelo do painel guarda a elevacao absoluta (perfil + relativa, igual ao `CalculatedPoint.XYZ`): centro do rebaixo, grade e cursor da Secao, Perfil e 3D. R01: 949,605 (feature line TOPO_GUIA do corredor 949,602; superficie TOPO 949,604). R02: 949,962 (TOPO_GUIA 949,947 no meio).
- **Secao**: a cota da sarjeta passa abaixo do ponto mais baixo da sarjeta/base (cortava a base na rampa e no trecho rebaixado); rotulos da grade nao encostam mais no cabecalho.

## 2.103.1 - MFREBAIXO v1.13.1 / PassagemRampa v1.6.1: cotas na secao, ficha do rebaixo de volta no 3D

Retorno do Heyvid em 11/11/2026 sobre o 2.103.0.

- **Vista Secao**: as chamadas de elevacao viraram **cotas** em cm (altura do meio-fio, altura total da peca, largura do topo, largura e caimento da sarjeta); os textos continuam arrastaveis. A linha de dicas no alto da vista saiu (informacao desnecessaria). Textos > "Cotas na secao" liga/desliga.
- **3D**: a ficha do rebaixo voltou (identificacao, corredor, lado, peca, tipo de meio-fio, rampas com inclinacao, trecho rebaixado, alturas). O que era demais era so o bloco de coordenadas dos marcos e do ponto clicado; no lugar dele fica a coordenada do centro do rebaixo.

## 2.103.0 - MFREBAIXO v1.13.0 / PassagemRampa v1.6.0: tema escuro no painel, 3D solido e mais facil de mexer, secao com zoom/grade/chamadas moveis

Pedidos do Heyvid de 11/11/2026, testando o 2.102.0 na tela.

- **Tema escuro**: o painel ja seguia o tema do painel viario, mas nao tinha onde trocar. Agora tem o link **Tema escuro / Tema claro** ao lado das categorias (`ToolTheme.SaveDark`, mesma preferencia do viario); a tela e remontada na hora.
- **3D com solidos**: as pecas passam a ser prismas fechados feitos das shapes calculadas do corredor (`ModelSection.Shapes`, contorno encadeado dos links da shape; tampas por corte de orelhas), no lugar das faces soltas dos links. Links que nao sao borda de shape (calcada, taludes) continuam como face.
- **3D mais facil de mexer**: botao do meio (ou direito) move no plano da tela, com o ponto agarrado acompanhando o cursor, como o PAN do AutoCAD (antes o arrasto vertical so mexia na elevacao); Shift + botao do meio gira; a roda aproxima **no cursor**; duplo clique centraliza no ponto clicado (no vazio, enquadra); links **enquadrar**, **ir ao rebaixo**, **topo**, **frente** e **inclinada**.
- **Clique no 3D seleciona o rebaixo inteiro** (nao mais a face): ele acende, vira o selecionado da lista/propriedades e o quadro mostra so o nome e o **centro do rebaixo** (X, Y, elevacao), para identificacao. A ficha longa e as medidas de face sairam. O centro tambem aparece na aba Propriedades.
- **Vista Secao**: zoom na roda (no cursor) e arrasto; **grade** com a elevacao na esquerda e o afastamento do eixo embaixo (Textos > Grade na secao); pecas preenchidas (meio-fio e sarjeta mais fortes, laranja/vermelho nas rampas e no rebaixo); **cota da altura do meio-fio**; chamadas com o texto completo ("Topo do meio-fio: elevacao 0.257 m") que podem ser **arrastadas** e ficam onde foram deixadas; duplo clique volta a vista e as chamadas.
- **Perfil**: parte enterrada do meio-fio (da linha d'agua ate a base) na mesma cor, transparente, com a base tracejada; linha d'agua em azul e topo mais grosso.
- Ajustes do teste no PC (11/11/2026, ainda 2.103.0): nao compilava (`SelectRebaixo` duplicado, agora um so, que volta para a categoria Rebaixos se preciso); o **centro do rebaixo** caia ~1 km fora (conta do centroide com coordenadas UTM perdia precisao, agora relativa ao 1o ponto); o **meio-fio** em si ficava cinza no 3D e na secao (as shapes do MFSARJETA tem codes GUIA/MF_T30, sem "Curb"), agora fica laranja/vermelho como a sarjeta; o **perfil** nao mostrava a parte enterrada (a base vinha so de links "Curb"; agora do fundo da shape do meio-fio); selecionado no 3D aceso na propria cor (antes o vermelho parecia laranja e o laranja, amarelo); dicas do 3D com fundo; chamada da linha d'agua mais alta (caia sobre a sarjeta); grade sem "-0.0".

## 2.102.0 - MFREBAIXO v1.12.0 / PassagemRampa v1.5.0: 3D com todos os rebaixos, ficha do rebaixo no clique, elevacoes na secao

Pedidos do Heyvid de 10/11/2026 (fim da tarde), testando o 2.101.0.

- **3D com todos os rebaixos**: no 3D do trecho, os outros rebaixos que caem no trecho tambem saem coloridos (antes so o selecionado). Opcao nova **tudo**: 3D de todos os corredores com todos os rebaixos (`MFRebaixoData.ModelsAll`; acima de 4000 secoes fica so o entorno dos rebaixos); escolher um rebaixo na lista leva a camera ate ele, e **enquadrar** volta a mostrar tudo.
- **Clique num rebaixo no 3D = ficha do rebaixo** (para a federacao do modelo BIM), no lugar das medidas da face: identificacao, corredor/baseline/lado, peca, **tipo do meio-fio** (code da shape `MF_T30`/`MF_T40`/`MF_KASSEL`/`MF_PERS`), comprimento e inclinacao real de cada rampa, trecho rebaixado, altura normal e rebaixada, e as **coordenadas X, Y e elevacao** do topo do meio-fio em S0, S1, S2 e S3. Clique fora de um rebaixo continua mostrando as medidas da face.
- **Aba Secoes ligada a vista Secao**: clicar numa linha da tabela mostra aquela secao (e marca a estaca no Perfil); duplo clique abre a vista Secao; andar com anterior/proxima marca a linha na tabela.
- **Elevacoes na vista Secao**: topo do meio-fio, fundo do meio-fio, linha d'agua e borda da pista, com ponto e chamada (liga/desliga em Textos > Elevacoes na secao).
- **Altura final "invalida" ao editar**: o painel removia o rebaixo antigo sem Rebuild e o comando lia a altura normal ainda dentro da rampa antiga (0,135 em vez de 0,23), recusando 0,18. Agora o Reaplicar faz Rebuild antes de ler. Alem disso, altura final maior que a de uma das pontas deixou de ser erro: vira aviso (linha de comando e C3DLOG) e o rebaixo e criado.
- Ajustes do teste no LAPTOP-11TNS6P8 (copia do DWG da Waldir Soeiro, painel renderizado fora da tela):
  - Altura final maior que a do meio-fio nas **duas** pontas (ex. 0,18 num meio-fio de 13,5 cm) continua recusada, agora com mensagem clara ("nao ha o que rebaixar"): o REB ficava 0 dos dois lados, o set nao fazia nada no corredor e o rebaixo sumia da lista do painel (tratado como removido; o Limpar removidos o apagaria). Entre as duas pontas: aviso e cria.
  - Vista Secao: rotulos das elevacoes para os lados (topo e linha d'agua para o lado da pista, fundo para o lado da calcada); antes topo e fundo se empilhavam e a linha d'agua caia em cima das linhas do meio-fio.
  - 3D **tudo**/**enquadrar**: enquadra pelos pontos vistos da camera, na altura e na largura da vista (antes so pela largura, e a parte de perto ficava fora da tela).
  - Perfil: alturas em cm ao lado da linha do marco (o tracejado de S0/S3 cortava o numero).

## 2.101.0 - MFREBAIXO v1.11.0 / PassagemRampa v1.4.0: vistas em perfil, secao e 3D interativo no painel

Segundo bloco da lista do Heyvid de 10/11/2026 (`MFRebaixoPanel.Views.cs`, classe parcial do painel).

- **Perfil**: topo do meio-fio e linha d'agua da sarjeta ao longo do trecho, faixa entre eles colorida (rampas em laranja, rebaixado em vermelho), marcos S0..S3, altura do meio-fio em cm, exagero vertical automatico (ate 30x).
- **Secao**: secao transversal do meio-fio numa estaca (comeca no meio do trecho rebaixado; links anterior/proxima), em escala 1:1, com a secao normal tracejada por baixo e as alturas das duas.
- **3D interativo** (Viewport3D do WPF, sem dependencia nova): arrastar gira, botao do meio/direito move, roda aproxima, exagero de altura 1x/3x/10x. **Clique numa face**: destaca e mostra peca, codes, estaca e trecho, offsets, elevacoes, largura, desnivel, inclinacao e a altura do meio-fio na secao.
- Modelo do trecho (`RebaixoModel`) passou a guardar estaca/offset/elevacao dos pontos (`ModelLink.Soe`), a origem de cada subassembly na secao (`ModelSection.Origins`) e os nomes das subassemblies (`Names`).
- Ajustes depois do teste no desenho da Oficina BH: a linha d'agua do perfil/secao e o pe da face do meio-fio (ponto FLUXO_SARJETA), nao mais a borda da pista no inicio da sarjeta (a altura no trecho rebaixado dava 13,3 cm em vez dos 11,5 cm reais); o 3D abre olhando do lado da pista, um pouco antes do rebaixo (antes a camera ficava atras do meio-fio); no perfil os rotulos S0..S3 colados nao se sobrepoem e as alturas ficam dentro do grafico.

## 2.100.0 - MFREBAIXO v1.10.0 / PassagemRampa v1.3.0: avisos opcionais, limpar removidos, layer trancada, destaque fixo na tela

Lista do Heyvid de 10/11/2026 (primeiro bloco; perfil, secoes e 3D interativo ficam para o proximo).

- **Avisos opcionais**, desligados por padrao (`AvisosAtivos`; Configuracao > Mostrar avisos).
- **Remover apaga de vez** o Transition Set quando ha outros na baseline (nao sobra mais set "REMOVIDO"). So continua apenas desligado quando e o unico set da baseline, porque o Civil nao deixa a lista vazia pela API.
- Novo comando **`MFREBAIXOLIMPAR`** e botao **Limpar removidos** no painel (`MFRebaixoData.PurgeRemoved`): apaga os sets que ficaram desligados e os presos a uma subassembly que nao existe mais. E o mesmo efeito de importar um CSV sem eles no Corridor Transition, direto pela API.
- **Layer da hachura trancada** (`HachuraTrancada`, padrao ligado): o plugin destranca para desenhar/apagar e tranca de novo.
- **Destaque no desenho com espessura fixa na tela** (como lineweight): a largura e recalculada a cada mudanca de vista (`Document.ViewChanged`, `VIEWSIZE`).
- **Altura final** na lista: passa a ser o exposto lido no trecho rebaixado. Antes era "altura normal da secao anterior - REB" e, como a altura normal varia ao longo do meio-fio, mostrava 11,2 cm num rebaixo de 12 cm.

## 2.99.3 - MFREBAIXO v1.9.3 / PassagemRampa v1.2.3: icone do rebaixo como rampa de calcada

- O icone do rebaixo parecia uma calha (pedido do Heyvid). Agora e a rampa de calcada em planta: guia, rampa central, abas laterais e piso tatil (`tools/icones/icones.py`, `IconArt.cs` regenerado).
- `MFREBAIXOHACHURA` ganhou icone; `DRENNUMCLASSICO` voltou para o `ribbon.py` (estava so no `IconArt.cs`).
- Primeira versao entregue com o conserto de **remover rebaixo antigo** e as hachuras da 2.99.2 (a 2.99.2 nao chegou a ser lancada no Drive).

## 2.99.2 - MFREBAIXO v1.9.2 / PassagemRampa v1.2.2: hachura do rebaixo com a forma certa, lista sem estacas

- **Hachura**: as rampas saiam como triangulos e o trecho rebaixado com um canto cortado. O laco da hachura agora e fechado (primeiro ponto repetido) e marcado como externo; a hachura vai para a frente na ordem de desenho (`HachuraNaFrente`). O log confere a area da hachura com a area do poligono e avisa quando difere.
- **Lista de rebaixos**: saiu a coluna de estacas (pedido do Heyvid); ficou Rebaixo, Corredor, Lado, Comprimento, Altura final, Rampa, Avisos.
- **Propriedades**: nova linha "Nome no Corridor Transition" (nome do Transition Set, para achar o rebaixo no dialogo do Civil).
- Erros das acoes do painel (remover, reaplicar, redesenhar) passam a ir para o log.
- **Remover rebaixo antigo** (parametro `AMF_LIVRE`): falhava com "Subassembly is failed to find by name", porque o Transition Set aponta para a subassembly `MF_DIR`/`MF_ESQ`, que nao existe mais no corredor (trocada pelo `MFSARJETA`), e o plugin tentava recria-lo com valores neutros. Agora esse set orfao (que ja nao agia no corredor) e apagado de vez: o `SetTransitions` com a lista sem ele o remove. Os demais rebaixos continuam sendo desligados como antes.
- Conferido sem abrir o Civil (accoreconsole, copia do desenho da Oficina BH): as 36 hachuras com area igual a do poligono e sem cruzamentos; remover o 1o rebaixo apagou 1 set (6 -> 5), o rebaixo saiu da lista e continuou fora depois de salvar e reabrir.

## 2.99.1 - MFREBAIXO v1.9.1 / PassagemRampa v1.2.1: rebaixo no lugar certo, hachura e destaque que nao saiam

- **Causa** (achada no log do Heyvid, "so 0 secao(oes) com os codes Flange/Back_Curb"): a leitura da faixa do meio-fio dependia do id da subassembly e dos codes dos PONTOS, e nao achava nada no corredor dele. Sem a faixa, a hachura nao era desenhada, o destaque no desenho nao aparecia e o painel deixava o rebaixo em cima da baseline.
- **Leitura refeita** (`MFRebaixoHatch.EdgesBySubassembly`): subassembly pelo nome (como o painel ja fazia para os valores) e bordas pelos codes dos LINKS (`Curb`, `Sarjeta`), os mesmos que a planta do rebaixo ja usava; borda interna = origem da subassembly (borda da pista). Se o nome nao bater, usa o MF do trecho do lado do rebaixo. O aviso do log agora diz o que foi encontrado.
- **Planta geral com todos os corredores inteiros** (`MFRebaixoData.PlanStrips`): pista, sarjeta, meio-fio e calcada como na planta do rebaixo, com os rebaixos coloridos em cima do meio-fio. Acima de 8000 secoes fica so com os meios-fios.
- **Destaque no desenho sempre**: sem a faixa, mostra uma linha amarela no eixo do rebaixo; a tela e atualizada depois de mostrar.
- Novo comando **`MFREBAIXOHACHURA`**: redesenha as hachuras de todos os rebaixos pela linha de comando e lista quantas secoes foram lidas em cada um.

## 2.99.0 - MFREBAIXO v1.9.0 / PassagemRampa v1.2.0 / MFSARJETA v1.24: painel de rebaixos refeito em cima do meio-fio

- **Planta geral pelo meio-fio real**: o painel lê a faixa borda da pista -> fundo do meio-fio de cada corredor (`MFRebaixoData.Curbs`) e desenha os rebaixos em cima dela, rampas em laranja e trecho rebaixado em vermelho, selecionado com contorno amarelo. As baselines viram só referência (tracejado). Etiquetas, clique e leitura do cursor passam a seguir o meio-fio (antes ficavam na baseline, longe do rebaixo quando o meio-fio não está sobre ela). A planta do rebaixo ganha as mesmas cores.
- **Destaque no desenho**: selecionar um rebaixo na lista ou na planta mostra um contorno amarelo temporário no desenho (gráfico transiente, não grava nada). Rebaixo novo lançado com o painel aberto é selecionado e destacado sozinho.
- **Editar**: início, comprimento e fim ligados entre si; rebaixo (quanto desce) e altura livre final ligados; botão **Reposicionar no desenho** (clique o novo início, comprimento e altura mantidos).
- **Hachura em planta**: novos padrões a pedido do Heyvid - vermelho sólido, 20% de transparência, cobrindo só sarjeta + meio-fio. `config.json` antigo é trazido para esses padrões uma vez (`HachuraVersao`). Botão **Ligar/desligar a representação em planta** (liga/desliga a layer; nada é apagado).
- `subassemblies/MFSARJETA` **v1.24**: os codes dos shapes ficam fixos (saem `MF_NORMAL`/`MF_REBAIXADO` e `REBAIXO` dos shapes da sarjeta, do meio-fio e da rampa da calçada). Era a causa provável dos buracos no sólido do meio-fio nas rampas do rebaixo: a extração de sólidos só liga shapes com os mesmos codes entre seções. Nenhum parâmetro mudou.

## 2.98.1 - LAYOUTS v1.22.1: estilo do mapa-chave leva o proprio lugar

- O estilo salvo guarda tambem o lugar do mapa no papel. "Copiar do layout atual" pega o lugar onde o mapa esta naquele layout (mesmo movido a mao) e "Salvar estilo" grava junto.
- Ao escolher um estilo salvo, a caixinha "Aplicar tambem o lugar do mapa deste estilo" vem ligada: "Aplicar nos marcados" poe o mapa nesse lugar em cada layout marcado (sem marcados, vira o lugar geral). Desligada, cada layout mantem o lugar que ja tem.

## 2.98.0 - LAYOUTS v1.22.0: mapa-chave copiado "como esta", agrupado, e conserto do lugar

- Conserto: trocar o lugar do mapa pelo painel (lugar geral, lugar da prancha, voltar ao geral) nao pegava nas pranchas que ja tinham mapa. O plugin via o mapa antigo no lugar antigo, achava que tinha sido movido a mao e guardava o lugar antigo de novo. Agora a base do mapa leva gravado onde foi desenhada, e so MOVE/SCALE de verdade conta como "movido a mao".
- "Copiar do layout atual" guarda o mapa inteiro como esta no layout (bloco-molde no desenho): o que foi apagado nao volta, e o que foi movido, redimensionado, recolorido ou reescrito fica assim. A hachura do destaque continua sendo refeita em cada prancha (se foi apagada, o estilo fica sem destaque) e o numero das folhas continua automatico nos textos que nao foram reescritos. A caixinha "Usar o mapa copiado como esta" liga/desliga isso no estilo.
- O mapa de cada prancha sai num grupo do AutoCAD (opcao "Agrupar o mapa de cada prancha", ligada por padrao): seleciona e move tudo junto.
- Botoes de lugar com nome direto, juntos no passo 1: "Lugar do mapa em todas as pranchas..." (as pranchas com lugar proprio voltam ao geral) e "Lugar so nesta prancha...".
- Lista: a coluna "Aparencia" (geral/propria) virou "Estilo", com o nome do estilo salvo aplicado no layout. Nova opcao "Destacar com hachura a folha da propria prancha".

## 2.97.0 - LAYOUTS v1.21.0: mapa-chave com "Copiar do layout atual" e estilos salvos

- "Copiar do layout atual" le a aparencia do mapa como esta desenhado no layout aberto, depois de editado a mao: hachura do destaque (padrao, escala, angulo, cor, fundo, transparencia), tamanho dos textos, se ha titulo e os textos de folha que foram movidos. O resultado vai para os campos da aba.
- "Salvar estilo" guarda os campos com um nome na lista "Estilo salvo" (fica no desenho); escolher um nome da lista carrega o estilo nos campos; "Excluir estilo" tira da lista. Depois e so marcar os layouts e "Aplicar nos marcados".
- Texto de folha movido a mao passa a ser guardado no estilo (em coordenadas do Model), entao vale nos outros layouts e nao se perde quando o mapa e refeito.
- Para ler textos movidos, o mapa precisa ter sido refeito por esta versao (um Aplicar): os textos de mapas anteriores nao dizem de qual folha sao.

## 2.96.0 - LAYOUTS v1.20.0: aba Mapa-chave refeita, com aparencia por layouts marcados

- Aba em tres passos: 1) base e lugar, 2) aparencia, 3) aplicar. Sairam os botoes "Salvar e gerar", "Atualizar", "Previa", "So nos layouts marcados", "Todas as pranchas", "Posicao geral" e os paragrafos de explicacao.
- A aparencia (texto das folhas, titulo, tamanho do texto, cor, transparencia e hachura do destaque) vale para os layouts marcados na lista: "Aplicar nos marcados" grava so neles e os outros ficam como estao. Sem nenhum marcado, vale para todas. Uma frase na aba diz sempre para quem vai valer. Nova opcao de texto "Sem texto".
- "Tirar o mapa dos marcados" apaga o mapa desses layouts e eles ficam sem mapa ate aplicar de novo. Prancha sem viewport (capa) recebe o mapa quando marcada e aplicada.
- "Lugar proprio no layout atual..." substitui Inserir/Mover; "Reler a base do Model" refaz a base quando os objetos mudaram.
- Lista: colunas "Mapa" (sim / tirado) e "Aparencia" (geral / propria). Botao direito na linha ou na viewport: por, tirar, lugar proprio, voltar ao lugar geral.
- Com titulo, a base do mapa fica abaixo da faixa do titulo: o texto da folha de cima nao cai mais sobre "MAPA CHAVE".
- Desenhos com a lista antiga "so nestes layouts" sao convertidos sozinhos.

## 2.95.4 - LAYOUTS v1.19.4: mapa-chave em prancha sem viewport e escolha de pranchas pela lista

- Uma prancha sem viewport sobre a base (capa, indice) recebe o mapa-chave inteiro, sem destaque, quando e escolhida de proposito (lista de pranchas, "Mapa-chave so em..." ou "Inserir no layout atual..."). Antes era pulada em silencio e parecia que "nao ia".
- A lista da aba Mapa-chave ganhou caixinhas para marcar pranchas, e o botao direito numa linha oferece: previa, "so em...", "tambem em..." (soma as marcadas as que ja tem mapa), remover e mover.
- "Inserir no layout atual..." (botao e palavra Inserir do C3DMAPACHAVE) agora insere so no layout atual, na caixa clicada, e guarda essa caixa so para ele; antes refazia o mapa em todas as pranchas. Se nao havia caixa geral, essa vira a geral.

## 2.95.3 - LAYOUTS v1.19.3: painel cabe em janela estreita

- As linhas de botoes e de campos das abas (Renomear, Numeracao, Carimbo, Prancha, Modo leve, Mapa-chave...) quebram em mais de uma linha quando o painel e estreito, em vez de sumirem pela borda. As frases de status (acima da lista e abaixo da vista grafica) tambem quebram.
- Lista do Mapa-chave: colunas "Areas" e "Mapa-chave" mais estreitas (o sim/nao ficava escondido atras da rolagem).

## 2.95.2 - LAYOUTS v1.19.2: Remover do mapa-chave tambem apaga mapas antigos (LISP / versoes anteriores)

- Remover (de um layout, dos marcados ou de todos) e a regeneracao agora apagam tambem o que esta nas layers `MAPA_CHAVE_*` sem a marca do plugin: mapas feitos pela LISP MAPACHAVE ou inseridos por versoes antigas. Antes so saia o que a versao atual tinha criado, e o mapa antigo ficava na prancha.
- Causa de fundo: o XData que o plugin gravava nos objetos do mapa so tinha o nome do regapp, e o AutoCAD trata isso como "apagar o XData"; por isso nenhum mapa gerado ate a 2.95.1 tinha marca e o Remover achava 0 objetos. Agora a marca leva um valor ("mapa" ou "previa").
- A coluna "Mapa-chave" da lista passa a reconhecer esses mapas antigos. O log registra quantos objetos sairam de cada layout.

## 2.95.1 - LAYOUTS v1.19.1: mapa-chave com posicao propria por prancha

- Cada prancha pode ter o mapa-chave em outro lugar/tamanho: `C3DMAPACHAVE Mover` (ou botao direito na viewport > "Mapa-chave: mover neste layout") pede a nova caixa so para o layout atual; "voltar a posicao geral" desfaz. A caixa propria fica gravada no desenho.
- MOVE/SCALE do AutoCAD na base do mapa tambem valem: na proxima atualizacao o plugin percebe que a base saiu do lugar, guarda a nova caixa para a prancha e redesenha ali (antes o mapa voltava para a caixa geral).

## 2.95.0 - LAYOUTS v1.19.0: mapa-chave com previa, escolha de pranchas e remocao por prancha

- `C3DMAPACHAVE preVia`: desenha o mapa-chave completo em qualquer caixa do layout atual, so para ver; nao grava a area nem mexe nas outras pranchas. As previas ficam marcadas e a atualizacao normal nao as toca; "Remover previas" tira todas.
- O mapa-chave passa a ter a lista de pranchas em que fica (gravada no desenho; vazia = todas as que mostram a base). Pranchas fora da lista perdem o mapa na proxima geracao/atualizacao.
- Botao direito na viewport (abaixo de malha/norte/escala) e aba Mapa-chave: Previa neste layout, Mapa-chave so neste layout / so nos marcados / em todas, Remover deste layout / dos marcados, Remover previas. Acoes em lote pedem confirmacao e geram ponto de restauracao.

## 2.94.2 - LAYOUTS v1.18.2: 10 mm de folga entre os textos da malha e o norte/escala

- Os textos E= / N= da malha ficam a pelo menos 10 mm (papel) do norte e da escala grafica (era 1 mm).

## 2.94.1 - LAYOUTS v1.18.1: Renomear em lote so numera, sem repetir o nome antigo

- Renomear em lote com "Numerar em sequencia" e Base vazia: o nome vira so prefixo + numero + sufixo (antes o nome antigo ficava no meio: "001 (2)" -> "001 (2)001"). Sem numerar, Base vazia continua mantendo o nome atual.
- O titulo e a previa da aba Renomear acompanham a marcacao atual (contavam os layouts do momento em que a aba foi aberta), e a confirmacao mostra os nomes na ordem das abas, a mesma usada para renomear.

## 2.94.0 - UTILITARIOS v1.8.0 / LAYOUTS v1.18.0: ordem de desenho do Model ou de outro layout do proprio desenho

- `C3DORDEMDESENHO` pergunta antes a origem: `[Arquivo/Model/Layout]`. Arquivo e o de sempre (outro DWG/DWT). Model ou Layout pegam a ordem das layers do proprio desenho e aplicam no layout atual, em todos os layouts ou (origem layout) no Model.
- Painel de layouts, grupo Geral: nova acao **Ordem de desenho do Model ou de outro layout**, que leva a ordem para os layouts marcados (com confirmacao).
- Por layer: cada objeto vai para a posicao da sua layer na origem; layers que nao existem na origem ficam onde estao.

## 2.93.0 - LAYOUTS v1.17.0: malha, norte e escala sem sobreposicao, agrupados e malha para tras

- Malha, norte e escala (padrao): o norte e a escala grafica sao inseridos antes, e os textos E= / N= da malha desviam do retangulo deles (com 10 mm de folga).
- Os tres itens de cada viewport ficam num **grupo** (`C3D_MNE_<viewport>`), ligado por padrao; nova opcao "Agrupar" na janela de configuracao. Remover/inserir de novo apaga o grupo que ficou vazio.
- A malha vai sempre **para tras** do desenho do layout (draw order).

## 2.92.1 - LAYOUTS v1.16.2: malha, norte e escala nao passam mais de uma prancha para a outra

- Causa da "troca" entre pranchas: ao copiar um layout (Move or Copy do AutoCAD, Ctrl+arrastar a aba ou Copiar do painel), a copia levava a malha como referencia ao **mesmo bloco** `C3D_MALHA_<viewport>` da prancha de origem, e malha/norte/escala com a marca da viewport de origem. Inserir de novo na origem redefinia esse bloco e a copia passava a mostrar as coordenadas da origem; inserir na copia nao apagava os itens herdados (ficavam dois de cada).
- Agora a malha so redefine o bloco se nenhuma outra prancha usa ele; senao vai para um bloco novo (`C3D_MALHA_<viewport>_2`...). Inserir/remover numa viewport tambem apaga os itens herdados da copia (marca de uma viewport que nao esta no layout, pela posicao). Remover apaga o bloco de malha que ficou sem uso.
- Depois de inserir, o painel avisa quais pranchas ainda tem malha/norte/escala copiados de outra (para marcar e inserir de novo nelas). Nada e mexido nessas pranchas sem voce pedir.

## 2.92.0 - MFREBAIXO v1.8.0 / PassagemRampa v1.1.0 / MFSARJETA v1.23: hachura do rebaixo desenhada pelo plugin

- **Hachura em planta pelo plugin** (`MFRebaixoHatch.cs`): depois do Rebuild, o `MFREBAIXO` lê os pontos calculados do corredor entre S0 e S3 (`Flange` -> `Calcada_Ext`, ou `Back_Curb` sem calçada) e grava 3 HATCH na layer `MF-REBAIXO` (rampa de entrada, trecho rebaixado, rampa de saída), com XData do Transition Set. Não depende mais de Code Set Style.
- Painel: Remover apaga a hachura junto; Editar reaplica e redesenha; novo botão **Redesenhar hachuras** (todos os rebaixos); aviso "Sem hachura em planta" no lugar do aviso do DESTAQUE; Configuração com layer, cor, padrões (rampas/trecho), escala, transparência e "até a calçada".
- O comando **não cria mais as seções a +-1 mm** de S0/S3 (eram só para a hachura por code); Remover ainda as apaga em rebaixos antigos. A Transition do `DESTAQUE` continua sendo gravada (PKTs 1.13 a 1.22).
- `subassemblies/MFSARJETA` **v1.23**: saem os links de sobreposição (L201, L211-216, L221-230, L241) que viravam cascas (BODY) na extração de sólidos do corredor (diagnóstico no DXF do Heyvid: 424 BODY em 717 peças, todos do MFSARJETA); a rampa da calçada volta a ter sempre o code `Calcada`; **Kassel com sarjeta** (mesma `LS`/alvo de offset: faces alinhadas na troca T30/T40 -> Kassel). Nenhum parâmetro mudou de tipo.
- DLL avulsa `C3DPassagemRampa` 1.1.0 (mesmos arquivos).

## MFSARJETA v1.22 (só o PKT; a DLL não muda): alvo de offset na flowline

- `subassemblies/MFSARJETA`: novo alvo **Flowline (offset)** (`FLOWLINE_OFFSET`). Com ele a largura da sarjeta passa a ser a distância horizontal da borda da pista até o alvo; sem alvo continua valendo `LS`. Sem sarjeta (ou Kassel) o alvo é ignorado.
- Nova saída `LS_REAL` (largura real da sarjeta); `ISA_REAL` passa a usar essa largura.
- Nenhum parâmetro existente mudou de tipo: o "change subassembly .pkt" da v1.21 para a v1.22 mantém os valores.

## 2.91.0 - PassagemRampa v1.0.0: DLL avulsa so com passagem semi-elevada e rampa de meio-fio

- Nova DLL `C3DPassagemRampa.dll` (projeto `src/C3DPassagemRampa`, na mesma solucao): so os comandos `PASSAGEM*` (passagem semi-elevada) e `MFREBAIXO*` (rebaixo/rampa de meio-fio por Corridor Transition), sem Ribbon e sem os outros modulos. Usa os mesmos arquivos-fonte do plugin completo (nada duplicado). `C3DPASSAGEMRAMPA` lista os comandos.
- Entrega igual a do plugin: `NETLOAD\C3DPassagemRampa.dll`, `G:\Meu Drive\Civil3D2026Plugin\atual\` (+ copia com a versao no nome e `versoes\C3DPassagemRampa\<versao>\`), pasta `dll` da FDX e `C:\Temp\hydro-build`. `tools\Copy-DllFdx.ps1` ganhou `-Name`.
- Plugin completo: avisa na carga se a DLL avulsa tambem estiver carregada (comandos repetidos). Nada mudou nos comandos.

## 2.90.5 - Viario v0.15.5: copiar limpa raios de esquina de eixos que nao existem mais

- `C3DVIARIOCOPIAR`: ao gravar raios de esquina e faixas livres no destino, chaves de eixos que nao existem mais la (copia desfeita, eixo apagado) sao descartadas; o retrato do desenho de teste tinha 3 jogos de raios para 1 jogo de eixos.
- Diagnostico fechado da hachura "vazando" (02/11): o retrato da rede refeito fora do Civil nao gera cunha nenhuma; o vazamento veio da copia dupla (26 eixos sobrepostos), que a 2.90.3 ja impede.

## 2.90.4 - Viario v0.15.4: retrato da rede para diagnosticar a hachura fora do Civil

- `C3DVIARIOHACHURA > Gerar` grava um retrato da entrada do calculo (eixos, secoes, eventos, raios, opcoes) em `%LOCALAPPDATA%\Civil3D2026Plugin\diag\viario-<desenho>.json` e, se existir, em `G:\Meu Drive\Civil3D2026Plugin\diag\` (caminho no C3DLOG). Novo harness `tests/Viario.Engine.Tests` refaz a rede e o contorno da hachura a partir desse arquivo, sem Civil (`VIARIO_DUMP=<json> dotnet test tests/Viario.Engine.Tests`), e testa a rede do `teste_rede.scr` contra cunhas (retas longas fora da grade de blocos).

## 2.90.3 - Viario v0.15.3: copiar nao duplica eixo que ja esta no destino

- `C3DVIARIOCOPIAR`: eixo que ja existe no desenho de destino com a mesma geometria (mesmo lugar) e pulado, com aviso de quantos foram pulados; copiar duas vezes para o mesmo desenho duplicava os eixos e bagunçava a rede.

## 2.90.2 - Viario v0.15.2: botao "Reler o painel" e log da rede refeita

- O botao do rodape do explorador chamava-se "Atualizar" e so relia o painel (confundiu com "Atualizar rede"): agora "Reler o painel".
- `C3DVIARIOCOPIAR`: o estado da rede no destino e zerado antes de refazer (varredura e leitura dos eixos do zero, sem cache), igual ao que um MOVE dos eixos provocava.
- Toda rede refeita grava uma linha no `C3DLOG` (desenho, eixos, nos, linhas criadas/removidas, tempo), para diagnosticar "nao desenhou nada" em outro desenho.

## 2.90.1 - Viario v0.15.1: rede copiada era refeita so no painel, nao no desenho

- `C3DVIARIOCOPIAR`: os eixos clonados nao ficavam marcados como pendentes no destino (na hora do evento de insercao a XData do clone ainda nao e legivel), entao o painel mostrava a rede certa mas as linhas em planta nao eram desenhadas. Agora os eixos sao registrados a mao e, com a atualizacao automatica ligada, a rede e refeita no destino na hora, dentro do proprio comando.

## 2.90.0 - Viario v0.15.0: copiar rede para outro desenho (C3DVIARIOCOPIAR) e hachura revisada

- Novo `C3DVIARIOCOPIAR` (tambem `C3DVIARIO > COPiar`): leva eixos escolhidos (ou todos) para outro desenho aberto, junto com as secoes usadas, raios de esquina, faixas livres, ilhas eliminadas e, se o destino ainda nao tem rede, a configuracao e o modo automatico. Secoes iguais sao reaproveitadas; secao com mesmo numero e medidas diferentes entra como copia (" (copiada)"). A rede e refeita no destino (ao ativar o desenho, se automatico; senao `ATUalizar`). Nao copia hachura, sinalizacao, cotas, placas nem objetos do Civil: gere de novo la.
- Hachura revisada: a hachura nova vai para o fundo da ordem de desenho (DRAWORDER) para nao cobrir eixos, meio-fio e textos; avisos de contorno aberto gerados ao acompanhar a rede nao se perdem mais (vao para o `C3DLOG`, com resumo na linha de comando); mensagem do contorno aberto explica a causa provavel (face de meio-fio interrompida ou ponta de eixo sem tampa); protecao contra hachura com XData vazia; lista de avisos longa resumida na tela.

## 2.89.1 - Viario v0.14.1: perfil do bordo do pavimento sai dinamico de verdade

- O offset dinamico e criado pelo metodo do proprio greide (`Profile.CreateOffsetProfileBySlope`), conferido na API do Civil 2026 instalado; a 2.89.0 procurava um metodo estatico que nao existe e caia sempre no perfil calculado pelo plugin.
- Estaca das PVIs lida por `RawStation` (a `Station` esta obsoleta na API).

## 2.89.0 - Viario v0.14.0: perfis no eixo e no bordo do pavimento (C3DVIARIOCIVIL > Perfis)

Etapa 2 dos objetos do Civil. `C3DVIARIOCIVIL > Perfis` (botao "Criar perfis" no explorador) pede a superficie do terreno (ou nenhuma) e a declividade transversal do pavimento (padrao 3%) e cria, em cada eixo com alinhamento:

- **no eixo**: perfil do terreno `<eixo> - Terreno` (da superficie) e um greide de projeto `<eixo> - Greide` (perfil por layout, uma reta do inicio ao fim na elevacao do terreno) para editar as PVIs no Civil;
- **bordo do pavimento**: um alinhamento offset novo por lado no encontro do pavimento com a sarjeta (`<eixo> - PAV LD/LE`, layer `VIARIO-C3D-PAV`; onde a secao nao tem sarjeta, o proprio bordo LD/LE) com o perfil `... - Perfil`: offset dinamico do Civil ligado ao greide pela declividade (mexeu no greide, o bordo acompanha). Se a build do Civil instalado nao criar o offset dinamico, o plugin calcula o perfil (greide - i x afastamento, nas estacas correspondentes) e o refaz quando o greide ou a declividade mudam;
- tudo acompanha a rede como os demais objetos do Civil (bordo refeito ganha o perfil de novo; respeita a geracao por selecao). Perfis com XData do modulo, layer `VIARIO-C3D-PERFIL`; greides editados nao sao tocados.
- `Perfis > Ajustar` troca superficie/declividade; `Desligar` apaga perfis e bordos do pavimento (com confirmacao); `Remover` dos objetos do Civil tambem desliga. `C3DVIARIOTESTE` confere a contagem de perfis.
- Fora por enquanto: perfis dos curb returns e amarracao dos greides nos cruzamentos.

## 2.88.0 - Viario v0.13.0: objetos do Civil revisados para o desenho em planta novo

Revisao do `C3DVIARIOCIVIL` (eixos, bordos LD/LE e curb returns do Civil) depois das mudancas da planta (cache por eixo, atualizacao manual, hachura em blocos, placas). O que gerava alinhamentos continuava igual ao v0.9; o que mudou foi o jeito de a rede chegar ate ele.

- **Rede pendente** (atualizacao automatica desligada): o Gerar passava a geometria nova dos eixos para o Civil enquanto as linhas da planta ainda eram as antigas, e so avisava. Agora pergunta se atualiza a rede antes (padrao Sim) e so entao gera: planta e Civil saem iguais.
- **Gerar por selecao** (`C3DVIARIOCIVIL > Gerar > Selecionar`, botao "Gerar por selecao" no explorador): alinhamentos so dos eixos escolhidos (bordos deles e curb returns entre dois eixos escolhidos). Chamar de novo acrescenta eixos; a escolha fica gravada no desenho e os "Atualizar rede" seguintes atualizam so esses. `Tudo` volta para a rede inteira. Rede com mais de 150 eixos recebe o aviso para fazer por partes.
- **Mais leve ao acompanhar a rede**: curb returns cujos eixos e bordos nao mudaram nao sao mais reconferidos ponto a ponto no Civil a cada atualizacao (so no Gerar); a lista de nomes de todos os alinhamentos do desenho so e lida quando algo vai ser criado; o painel guarda os ids dos alinhamentos dos eixos em vez de varrer o Model a cada leitura.
- **Desfazer**: `U` depois de Gerar deixava o painel dizendo "Civil ativo" sem nenhum alinhamento no desenho; agora o estado e relido.
- Explorador: botoes "Gerar tudo"/"Refazer tudo", "Gerar por selecao" e "Remover" (sem o "Atualizar" ambiguo); mostra a abrangencia (rede inteira ou N eixos; se o eixo atual esta incluso) e avisa quando a rede esta pendente.
- Mensagens do Gerar: ate 12 na linha de comando, todas no log (`C3DLOG`); o diagnostico das regioes de alargamento (`[v0]: R[...]`) deixa de aparecer para o usuario.
- `C3DVIARIOTESTE` confere so os eixos escolhidos quando a geracao foi por selecao.

## 2.87.0 - DRENNUM 3.0: numeracao da rede em janela nova (estilo HYDRO)

- DRENNUM (e o botao Numerar do painel HYDRO) abre uma janela com a planta da rede: tubos com seta do fluxo, estruturas na cor do tipo, nome novo em destaque e o atual pequeno embaixo, atualizando enquanto voce digita.
- Um contador por prefixo: tipos de estrutura diferentes podem usar o mesmo prefixo (PV- para caixa e poco) e seguem uma numeracao so, sem repetir. Numeros que ja existem em pecas que ficam (outras redes, tipos desmarcados, pecas tiradas) sao pulados.
- Numerar so estruturas, so tubos ou so um tipo (caixinha por tipo, botoes So estruturas / So tubos / Tudo); opcao de separar os tipos pelo tamanho; digitos 1 a 4.
- Clique numa peca da planta tira/poe ela do lote; "Selecionar no desenho" numera so a parte da rede ligada aos objetos escolhidos.
- Aplicar renomeia tudo numa transacao (um U desfaz). Prefixos e opcoes ficam lembrados no desenho durante a sessao. A janela antiga continua em DRENNUMCLASSICO.

## 2.86.6 - HYDRO v0.19.6: HYMEDIDAS volta com as cotas do Dynamic Input, sem fatal error; HYTROCAR com medidas novas

- HYMEDIDAS volta a editar direto na cota (Dynamic Input), a pedido. Causa real do fatal error: a cada Tab/valor o jig criava uma colecao nova de cotas dinamicas que "possuia" a cota (ownsDimension = true); o coletor de lixo apagava a cota nativa que o AutoCAD ainda editava. Agora a colecao e criada uma vez, guardada ate o fim do arrasto, e nao possui as cotas.
- Corrigido: HYTROCAR com "Novo tamanho (comprimento x largura)" montava a peca com as medidas da primeira linha da familia. O comprimento e a largura digitados agora sao gravados direto em cada estrutura trocada.

## 2.86.5 - HYDRO v0.19.5: a troca do HYMEDIDAS por perguntas (a 2.86.4 saiu sem ela)

- A mudanca descrita na 2.86.4 nao tinha entrado no codigo; entra aqui.
## 2.86.4 - HYDRO v0.19.4: HYMEDIDAS por perguntas de valor

- O fatal error continuou na 2.86.3: o HYMEDIDAS deixa de usar as cotas dinamicas do jig e pergunta comprimento e largura internos (valor atual como padrao, faixa no texto); com o Dynamic Input ligado a pergunta aparece junto ao cursor. O grip de cota escolhe qual medida vem primeiro.
## 2.86.3 - HYDRO v0.19.3: HYMEDIDAS nao derruba mais o Civil

- Corrigido: o Civil 3D fechava (fatal error) ao digitar o valor na cota do HYMEDIDAS. As cotas dinamicas eram criadas sem SetDatabaseDefaults (sem estilo de cota) e eram movidas dentro do aviso de valor do Dynamic Input. Agora tem o estilo do desenho, e so mudam de lugar no ciclo do jig.
## 2.86.2 - HYDRO v0.19.2: troca peca a peca

- HYTROCAR/troca de familia: a peca que o Civil recusar e pulada (com o motivo na linha de comando) e as outras seguem; antes um erro desfazia o lote inteiro.
## 2.86.1 - HYDRO v0.19.1: HYTROCAR com familia fora do catalogo

- Corrigido: HYTROCAR (e as listas de familias) parava com "Part Family is invalid" quando a parts list do desenho tinha uma familia que saiu do catalogo (ex. as _IPE removidas) ou a peca era dessa familia. A familia invalida e pulada com aviso, e a troca segue.
## 2.86.0 - HYDRO v0.19.0: selecao sincronizada monitor, painel e desenho; Editar medidas na lista

- Selecao no desenho a partir do painel (clique no monitor, "Selecionar no desenho") agora por comando (HYSELECIONAR): os grips aparecem (e as cotas editaveis da estrutura) e ha zoom so se a peca estiver fora da vista. Antes era SetImpliedSelection direto da paleta, que nem sempre mostrava a selecao.
- Selecionar uma peca da rede no desenho seleciona a linha no painel e acende no monitor.
- Botao direito numa estrutura da lista do painel: "Editar medidas no desenho (comprimento, largura)" abre direto as cotas editaveis, sem a Peca 3D.
- Log do clique no monitor (o que foi clicado), para diagnostico.
## 2.85.0 - HYDRO v0.18.0: vazao estimada pela capacidade quando nao ha bacia

- Calculo (HYCALCULAR): bocas de lobo e pontas de montante sem bacia nem vazao conhecida recebem uma vazao propria estimada pela capacidade. Comeca na capacidade do tubo de saida (Manning na lamina maxima dos criterios); a cada volta, se algum trecho a jusante passa da capacidade, as estimativas a montante dele caem na mesma proporcao; para com variacao < 1% (ate 50 voltas). A peca fica com o aviso "vazao estimada pela capacidade" no Property Set; o log diz quantas e em quantas iteracoes.
- Configuracao "calc.estimar" (padrao: sim). Testes em Hydro.Calc.Tests (59 verdes).
## 2.84.0 - HYDRO v0.17.0: cotas ao selecionar, listas em vez de digitar, clique na planta do monitor

- Selecionar uma estrutura no desenho mostra as cotas de comprimento e largura internos (grips com a cota desenhada); clicar numa abre o campo de valor do Dynamic Input naquela medida (Tab: a outra, Enter: grava, Esc: cancela). Configuracao "cotas.grips" (padrao: sim).
- HYMEDIDAS liga o Dynamic Input (DYNMODE/DYNDIGRIP) durante a edicao e devolve como estava: com o DYNMODE desligado as cotas editaveis nao apareciam.
- HYREGRA: a medida e escolhida numa lista clicavel (nomes em portugues + elevacao da tampa/fundo), sem digitar o nome.
- Planta do monitor: o clique pega a estrutura em qualquer ponto da caixa (antes so perto do ponto de insercao), seleciona tambem no desenho, e Ctrl+clique soma a selecao.
## 2.83.1 - HYDRO v0.16.1: recusa avisada, sem troca de tamanho

- Valor fora da faixa da familia: aviso na linha de comando em portugues e em metros (ex. "Largura interna 1,50 m fora da faixa da familia (0,30 a 1,20 m...)"), tambem quando a edicao vem do painel ou das regras. Antes so ia para o log.
- Desfeito o redimensionamento por troca de tamanho da 2.82.1: no teste no Civil o comprimento mudou so com o PartData (2.82.0), entao a troca era desnecessaria e criava tamanhos na parts list. O limite de 1,20 m da largura era a faixa do catalogo.
## 2.83.0 - HYDRO v0.16.0: Peca 3D dentro do painel

- Estruturas: aba "Peca 3D" no painel com o editor 3D (modelo em cima, medidas embaixo, divisoria arrastavel), acompanhando a estrutura selecionada; a aba fica escolhida ao trocar de linha. Botao "Abrir em janela" leva para a janela separada, que continua existindo (HydroPart3DView e o controle comum).
## 2.82.1 - HYDRO v0.15.1: medidas da peca passam a refazer o solido

- Corrigido: editar comprimento, largura, parede etc. (painel, Peca 3D, HYMEDIDAS, regras) gravava o valor no PartData, mas o Civil nao refazia o solido das pecas do Part Builder; o setter so guarda o dado, e o redimensionamento (ApplyResizing) e interno. Agora, depois do PartData, a peca e trocada para um tamanho da parts list com os valores novos (um igual e reaproveitado; senao e criado), mantendo tampa, fundo e as ligacoes dos tubos. A profundidade (SRS) continua pela tampa/fundo.
## 2.82.0 - HYDRO v0.15.0: HYMEDIDAS (editar medidas no desenho)

- HYMEDIDAS e botao direito na estrutura > "Editar medidas (comprimento, largura)...": cotas dinamicas editaveis (Dynamic Input) sobre as arestas internas da caixa em planta. Tab passa de cota, a previa do contorno interno e externo acompanha o valor, Enter/clique grava no PartData (um UNDO), Esc cancela. Respeita a rotacao e o ponto de insercao na face (a face fica parada e a caixa cresce para dentro). Valores fora da faixa do catalogo sao limitados a ela.
## 2.81.2 - HYDRO v0.14.2: Peca 3D mais clara

- Botoes "Aplicar no desenho (Enter)" e "Desfazer previa (Esc)"; Esc num campo desfaz a previa (nao fecha a janela). Ajuda e status em portugues claro, com exemplo de valor.
## 2.81.1 - HYDRO v0.14.1: HYREGRA em portugues

- HYREGRA: lista as medidas pelo nome em portugues (comprimento, largura, parede, espfundo, laje...) com o codigo entre colchetes; a pergunta aceita o nome em portugues ou o codigo (SIL, SIW...).
- Regras: os nomes em portugues tambem sao variaveis nas formulas (ex. comprimento + 2*parede).
## 2.81.0 - HYDRO v0.14.0: Peca 3D com cotas no lugar, nomes em portugues, tubos so nas pecas de face

- Peca 3D: o modelo pelas medidas usa o mesmo sistema do solido real (comprimento em X, largura em Y; antes estavam trocados) e fica no centro do solido, que nas bocas de lobo de calcada nao e o ponto de insercao. As cotas ficam sobre as arestas e a previa nao "muda outra coisa".
- Nomes em portugues pelo contexto do catalogo (comprimento, largura, parede, espessura do fundo, profundidade, laje, moldura...) no painel, na Peca 3D e nas cotas. A Peca 3D lista so as medidas editaveis; os valores fixos da familia ficam num grupo fechado, e Barrel/Cone/Frame Diameter das caixas somem.
- Tubos dentro: so quando o ponto de insercao esta na face externa da peca. PV com chamine fora do centro e dissipador nao sao mais mexidos.
## 2.80.1 - HYDRO v0.13.1: botao Tubos dentro no painel

- Categoria Estruturas, grupo Medidas: botao "Tubos dentro da boca de lobo (liga/desliga)", salvo no desenho, ligado por padrao. A aba de regras mostra o estado.
## 2.80.0 - HYDRO v0.13.0: tubos entram nas bocas de lobo de calcada (automatico)

- No fim de cada comando (HydroSync, no Idle), nas estruturas cujo ponto de insercao fica fora do centro da caixa (bocas de lobo de calcada do CSBIM, base point na face da guia), as pontas de tubo que estao no ponto de insercao vao para o centro da caixa em planta, com a mesma cota. Ponta posta em outro lugar pelo usuario nao e mexida; UNDO desfaz.
- Configuracao `tubos.dentro` (Configuracao do painel; padrao: sim), independente da atualizacao automatica das regras.
- HYENTRAR continua como comando manual para uma estrutura (leva todas as pontas ligadas).
## 2.79.0 - HYDRO v0.12.0: HYENTRAR (tubo para dentro da boca de lobo)

- HYENTRAR (teste): nas bocas de lobo de calcada do CSBIM o ponto de insercao e a face da guia. O comando leva a ponta de cada tubo ligado a estrutura escolhida para o centro da caixa em planta (centro do retangulo envolvente do solido, vale com a peca girada), mantendo a cota. Depois de gravar, rele e informa se o Civil manteve a ponta e a ligacao. Ainda nao e automatico.
## 2.78.1 - HYDRO v0.11.1: HYFUNDO grava o SRS nas tabelas com index 0 por contexto

- A trava do SRS (2.77.1) tratava como conflito qualquer campo com o mesmo index, mesmo de outro contexto. Nas tabelas em que cada contexto tem index 0 (as _IPE, por exemplo), o HYFUNDO nunca gravava a altura tampa-fundo (log: "campo 'SRS' conflita com 'WTh'"). Agora o index so conta dentro do mesmo contexto; o id de coluna duplicado continua barrado pelo nome.
## 2.78.0 - HYDRO v0.11.0: campos com cara de campo, peca 3D real, 3D em lote

- Aba Propriedades: os campos de valor agora tem borda, fundo branco (escuro no tema escuro), "digite aqui" quando vazios e borda azul no foco.
- Peca 3D: mostra o solido real da peca no desenho (geometria do Part Builder, via Solid3dBody ou explode); enquanto ha medida digitada e nao aplicada, mostra a previa pelo modelo simplificado. Se a peca nao tiver solido legivel, fica o modelo simplificado.
- Edicao em lote: botao "Peca 3D (lote)" abre o editor 3D com a primeira marcada como previa; Aplicar grava em todas as marcadas.
## 2.77.4 - HYDRO v0.10.4: valores no lote

- Edicao em lote (aba Propriedades): as medidas comuns (SIL, SIW, AC...) mostram o valor atual quando todas as marcadas tem o mesmo; quando variam, o rotulo mostra a faixa. So o que for digitado e gravado (Enter ou Aplicar nos marcados).
## 2.77.3 - HYDRO v0.10.3: opcoes de menu sem "_"

- Listas na linha de comando (HYTROCAR, tamanhos etc.): as opcoes agora usam so letras e numeros (PVdnit, BLDCsul, POcodevisitapv). Com "_" no nome o AutoCAD lia o clique como Enter e ficava a opcao padrao: escolher PV_dnit trocava para a boca de lobo BLDC_sul.
## 2.77.2 - HYDRO v0.10.2: edicao em lote no painel

- Ctrl+clique e Shift+clique tambem nas celulas editaveis (Tampa, Fundo, Prof., medidas): antes a caixa de texto engolia o clique e zerava a selecao multipla.
- Selecao multipla (ou linha marcada com outras marcadas) sempre abre a edicao em lote na aba Propriedades, com as medidas da peca comuns (SIL, SIW, AC, SRS...) e as fixas da familia. Antes, com algum item marcado, a selecao multipla era ignorada.
- Editar uma celula numa linha que faz parte da selecao/marcados grava em todos.
- Ctrl+A seleciona todas as linhas mesmo com o cursor numa celula; a barra de status mostra "EDICAO EM LOTE: N estrutura(s)/tubo(s)".
## 2.77.1 - HYDRO v0.10.1: trava do SRS, tipo do catalogo no painel, ids de coluna no catalogo

**Trava da altura tampa-fundo (SRS)**
- Ao mudar o fundo, a altura do PartData so e gravada se o campo for mesmo o SRS (nome SRS, ou nome/indice que nenhum outro campo repete). Em catalogo com id de coluna duplicado (ex. SIL e SRS ambos CCR1) a gravacao e pulada com aviso no log, em vez de escrever no comprimento interno.

**Painel**
- O rotulo "Tipo" virou "Tipo hidraulico" e, logo abaixo, "Tipo no catalogo" mostra o tipo da peca no Part Builder (Juncao, Entrada/saida, Geral...).

**Ferramentas de catalogo**
- 	ools/Sanitize-CsbimCatalog.ps1: ao converter lista em faixa usa o proximo id CCR livre do arquivo (antes CCL1 virava CCR1 e colidia com o SRS).
- Novo 	ools/Fix-DuplicateColumnIds.ps1: lista (padrao) e corrige com -Apply os ids de coluna repetidos nos .xml de um catalogo, com backup .zip da pasta antes de gravar; so o atributo id muda. Depois rodar PARTCATALOGREGEN.
## 2.77.0 - HYDRO v0.10.0: HYFUNDO por cota/deslocamento/altura, listas em menu, realce no desenho

**HYFUNDO**
- Primeiro escolhe como definir o fundo: [Cota/Deslocamento/Altura]. Altura = tampa - fundo.
- Depois: "O tubo acompanha o fundo? [Sim/Nao]" (padrao Sim). Com Nao os tubos ficam onde estao.
- A tampa nao muda: o fundo anda e a altura da peca acompanha.

**Profundidade e tampa (painel)**
- Corrigido: profundidade digitada no painel (Prof.) nao aplicava na segunda vez e a tampa subia. A profundidade agora e medida na tampa do desenho na hora de gravar. Ao mudar o fundo, a altura tampa-fundo do PartData (SRS) e gravada junto e a tampa e reposta se o Civil a mover.

**Listas em menu, nunca numero**
- HYTROCAR, HYINSERIR e HYLANCAR: familia, tamanho e rede escolhidos num menu clicavel (cursor e linha de comando), cada opcao com o seu atalho em maiusculas. Listas com mais de 30 itens abrem uma janela com filtro.
- HYTC: Kerby e Kirpich tinham a mesma letra; agora `kErby` (E).

**Tamanhos da parts list**
- HYTROCAR / HYINSERIR em estruturas com comprimento e largura em faixa (ex. PV DNIT): opcao "Novo tamanho (comprimento x largura)" cria o tamanho na parts list e ja troca as pecas para ele.

**Realce no desenho**
- O que e selecionado na lista do painel (ou pelo clique no monitor) fica realcado no desenho, como a selecao do Civil.

**Lancamento pelas Network Layout Tools**
- Para o caso "primeira estrutura vai para a origem": a dica do cursor nao le mais pecas durante comandos que nao sao do HYDRO, as regras automaticas so rodam com o AutoCAD livre (antes rodavam no fim de comandos aninhados) e o painel so rele a rede quando o comando termina.
- `HYDICA` liga/desliga a dica do HYDRO no cursor (para isolar problemas).
## 2.76.1 - Layouts v1.16.1: rotulos da malha de coordenadas sem corte nem sobreposicao

- Malha/norte/escala (`C3DMNE`): os rotulos `E=` / `N=` da malha **nao saem mais cortados pela borda da viewport**. Cada texto tem a largura medida e desliza ao longo da sua linha, a partir da borda, ate caber inteiro dentro da viewport (vale para viewport girada, onde as linhas chegam inclinadas na borda).
- Rotulos **nao ficam mais um em cima do outro** (por exemplo `E=` e `N=` de linhas que se cruzam perto da borda): se a posicao esta ocupada, o texto anda mais para dentro.
- Linha curta, cortando um canto da viewport, ganha **um rotulo so** (antes saia o mesmo valor duas vezes, colado). Linha onde o texto nao cabe fica sem rotulo.
- Para refazer a malha das pranchas ja montadas, rode o `C3DMNE` de novo nelas.

## 2.76.0 - Utilitarios v1.7.0: C3DUNIRHACHURAS (contorno original de hachuras picadas)

- `C3DUNIRHACHURAS` (lista do `C3DLISP`): DWGs exportados do Revit trazem cada filled region como varias hachuras SOLID encostadas, nao associativas. O comando le os lacos de cada hachura selecionada, funde os vertices pela tolerancia (0,001 por padrao), quebra as bordas nos vertices das pecas vizinhas (juncoes em T) e cancela as divisas percorridas nos dois sentidos: o que sobra e o contorno original, encadeado em polilinhas fechadas (externo + furos), com os vertices alinhados removidos e os arcos mantidos. Pecas encostadas so por um canto, ou separadas, ficam contornos distintos.
- Resultado [Hachura/Contorno]: Hachura (padrao) troca as pecas por uma hachura associativa por contorno, com padrao, escala, angulo, layer, cor e transparencia da maior peca (ou cor ByLayer em [Cor]), mandada para o fundo ou deixada onde estavam as pecas ([Ordem]). Contorno so desenha as polilinhas e deixa as hachuras.
- Agrupar [Iguais/Layer/Tudo]: pecas se unem so com mesma layer, cor e padrao (padrao), so mesma layer, ou todas juntas. Sempre por espaco e plano.
- Confere a area: se o contorno montado difere da soma das pecas (sobreposicao ou folga maior que a tolerancia), avisa na linha de comando e indica aumentar a [Tolerancia]. Layers travadas sao ignoradas.
- Geometria pura em `Modules/Utilitarios/Contorno/ContornoUniao.cs`, com testes em `tests/Contorno.Tests` (`dotnet test tests/Contorno.Tests`).

## 2.75.0 - Layouts v1.16.0: viewports ligadas que apareciam desligadas; legenda das cores

- Corrigido: viewports **ligadas apareciam como desligadas** (hachura cinza tracejada) em alguns layouts. O `Viewport.On` da API devolve false para viewports de layouts que ainda nao foram abertos na sessao (ou alem do MAXACTVP); agora vale a flag gravada no desenho (DXF 90, bit 0x20000 = desligada), lida pelo `acdbEntGet` (`ViewportStatus.cs`). Vale para o painel, o modo leve e os pontos de restauracao (que antes podiam desligar essas viewports ao restaurar). Quando a API e a flag discordam, o log (Ctrl+Shift+L) registra.
- Cores das viewports revistas: travada = verde cheio, desligada = hachura cinza com contorno tracejado, vista 3D/inclinada = laranja cheio, marcada = azul. **Legenda** embaixo da vista, com dica de cada estado e dos cliques.

## 2.74.0 - Layouts v1.15.0: confirmacao antes das acoes em lote, Desfazer (pontos de restauracao), Shift/Ctrl

**Nada mais muda as pranchas sem avisar**
- **Confirmacao "O que vai acontecer"** antes de toda acao que mexe em varias pranchas/viewports ou em todas as abas: ordenar pelo nome, copiar, renomear (com a lista nome antigo -> novo), escala, travar/destravar/ligar/desligar varias, malha/norte/escala, norte e escala grafica em lote, girar nortes, layer state em varias viewports (aplicar, colar, importar), numerar, carimbo, page setup, prancha nos marcados, mapa-chave, e as pranchas do eixo (gerar, realinhar, reaplicar layout base, passo 3). A janela diz quantas viewports/layouts e quais, e se a VISTA muda ou nao. "Nao perguntar de novo" vale ate fechar o Civil.
- **Desfazer / pontos de restauracao** (botao com a seta para tras, grupo Geral): antes de cada acao do painel, e antes da atualizacao automatica das pranchas do eixo, o plugin guarda a vista de todas as viewports (centro, escala, giro, posicao e tamanho no papel, travada, ligada) e o nome e a ordem das abas. A janela lista os pontos, mostra o que volta (quantas vistas, ordem, nomes, layouts criados depois) e restaura; os layouts criados depois podem ser excluidos junto. Ultimos 30 pontos por arquivo, em `%AppData%\Civil3D2026Plugin\restauracao` (sobrevivem a fechar o Civil). Restaurar tambem guarda um ponto antes.
- "Atualizar pranchas do eixo" (mesmo icone do "Atualizar" do painel) virou **"Realinhar as pranchas do eixo pelos frames"**, com outro icone e aviso de que MUDA A VISTA das viewports; "Atualizar" virou **"Reler o painel"** (nao muda o desenho). Na aba das pranchas do eixo, "Atualizar" virou "Realinhar pelos frames" e "Atualizar sheet" virou "Realinhar esta sheet".
- **Auto-update das pranchas do eixo desligado por padrao** nas series novas (as existentes mantem o que estava gravado); a dica explica que ligado ele realinha as vistas sozinho.

**Marcar varios**
- Lista: **Ctrl+clique e Shift+clique selecionam e marcam** as linhas (Ctrl+clique de novo desmarca); clique simples so mostra. Botao direito: marcar/desmarcar as selecionadas (todas as categorias).
- Viewports na miniatura: **Shift+clique marca todas entre a ultima clicada e esta** (na ordem das abas); clique e Ctrl+clique marcam/desmarcam.
- Cartoes da vista Todos: **Ctrl+clique marca/desmarca o layout, Shift+clique marca do ultimo clicado ate este**.
- Descricoes dos botoes reescritas dizendo o que cada um muda.

## 2.73.0 - Viario v0.12.0: esticar placa + linha de chamada; chamada explodida acompanha

- `C3DVIARIOPLACAS > ARrumar > Esticar` (e "Esticar chamada" no painel): clique a nova ponta da chamada; a placa vai junto, o suporte e a saida da chamada ficam. A ponta fica gravada na placa (XData) e vale para Rotacionar, Mover, Alinhar, Girar180, Lado e Escalar. `Padrao` volta a chamada do SinC.
- Linha de chamada **explodida** (polilinha ou linhas na layer `sinC_LinhaDeChamada` ou `0`, encadeadas a partir da origem da placa) agora gira, move e escala junto com a placa e o suporte, sem deformar, e a ponta encosta na placa. Bloco `sinC_LDC` esticado vira polilinha (o bloco nao estica).
- Chamada explodida achada pela **saida do suporte** (onde ela nasce), nao so pela ponta na placa: no desenho de teste (VIAS_CHAPADA) as 121 chamadas explodidas estavam com metade da escala da placa (escala 5 x 10) e a ponta ate 60 m longe da placa; todas sao reconhecidas. Ao arrumar/escalar, a ponta volta a encostar na placa e a posicao atual da placa (movida a mao) e mantida.
- `COordenadas` com chamada explodida: o ponto sai da ponta da chamada oposta a placa e a rotacao e a da placa; a chamada esticada a mao no CAD e lida e mantida.
- Corrigido: atributo `Área` com 2 casas fixas, como o SinC (5,6 m2 -> `560`; antes `56`, e 0,975 m2 saia `0975`), o que fazia o quantitativo do SinC somar areas absurdas (424.622 m2). Escalar/Arrumar regravam o atributo nas placas ja inseridas.
- Corrigido: contorno da chamada no monitor nao seguia a escala da placa.

- Ordem de desenho (`C3DORDEMDESENHO`, por layer) nos layouts: um layout sem nome igual na origem usava so a ordem do Model da origem, onde carimbo e malha nao existem, e esses objetos ficavam onde estavam. Agora vale o layout de mesmo nome, depois a media dos layouts da origem e por ultimo o Model; a origem e lida inteira.
- Renomear layouts em lote: duas passadas (nome temporario e depois o final), entao deslocar a numeracao (PR-02 -> PR-01 com o PR-01 tambem no lote), trocar nomes e mudar so maiusculas funciona; conflito dentro do lote e com layout de fora sao avisados antes de mexer; numera sempre na ordem das abas (nao na ordenacao da lista); os layouts renomeados continuam marcados no painel.

## 2.72.0 - Layouts v1.14.0: janela do padrao de malha, norte e escala; layers padrao

- **Janela de configuracao** (`C3DMNE > Configurar`, botao "Configurar malha, norte e escala" na barra do explorador, grupo Viewports, e no botao direito da viewport): liga/desliga malha, norte e escala grafica; **intervalo fixo da malha em metros** e **total fixo da escala grafica em metros** (vazio = automatico pela escala de cada viewport, como antes); altura do norte e dos textos; canto e deslocamento; layers com lista das layers do desenho; botao "Valores iniciais".
- **Layers padrao**: malha em `C3D_MALHA`, norte em `C3D_NORTE`, escala grafica em `C3D_ESCALAGRAF` (criadas se faltarem). Vale tambem para os comandos avulsos de norte e escala grafica. Padroes antigos salvos com layer vazia passam a usar essas.
- Linhas (e cruzes) da malha com **50% de transparencia** por padrao, ajustavel na janela (0 a 90); os textos E= / N= ficam opacos.
- Salvar o padrao lendo uma viewport nao troca a layer quando o item esta na layer `0`; com total fixo da escala, o total lido vira o novo total.

## 2.71.0 - Layouts v1.13.0: C3DMNE (malha, norte e escala de uma vez) e escala grafica em escala grande

- **Escala grafica** (`ESCALAGRAF` e aba Norte e escala grafica): as divisoes eram sempre de 10 m, entao em 1:5000 com centenas de metros saiam dezenas de blocos e rotulos amontoados. Agora o passo e 10 m quando cabe (igual a LISP) e sobe para 20, 25, 50, 100, 200, 250, 500... ate os rotulos caberem com folga e haver no maximo 12 divisoes; o padrao preto (1/4, 1/4, 1/2 do primeiro bloco) segue o passo. Rotulo que encostaria no final some (fica o traco). Os blocos novos levam `_v2` no nome para nao reaproveitar os antigos.
- **`C3DMNE` - malha, norte e escala** (comando, Ribbon, barra do explorador no grupo Viewports e botao direito da viewport):
  - insere de uma vez, direto no layout, a **malha de coordenadas** (linhas ou cruzes com tracos na borda, cortadas no retangulo da viewport, `E=` / `N=` com separador de milhar ao longo das linhas nas duas pontas, girando junto com a viewport), o **norte** (girado pela viewport) e a **escala grafica**;
  - **padrao aprendido**: lance os tres numa viewport, ajuste a mao (mover, escalar, layer) e use `C3DMNE > Padrao` (ou "Salvar o padrao..." no botao direito). Fica guardado o canto mais proximo e o deslocamento de cada item, o tamanho do norte, o comprimento e o texto da escala grafica no papel e as layers. Sem itens do conjunto, le o norte e a escala grafica do plugin mais perto da viewport (ate 50 mm);
  - tamanhos em mm de papel, entao o padrao serve para qualquer escala: o intervalo da malha e o total da escala grafica saem redondos (malha 1, 2, 5 x 10^n m mais perto da distancia escolhida; escala o maior 1, 2, 2,5, 5 x 10^n m que cabe);
  - `C3DMNE > Configurar`: liga/desliga cada item, distancia e texto da malha, linhas ou cruzes, layer, tamanho do norte, comprimento e texto da escala;
  - viewports: clicadas, todas do layout atual ou todas dos layouts; inserir de novo troca os itens daquela viewport (XData `C3D_MNE` com o handle da viewport); `Remover` apaga. A malha e um bloco `C3D_MALHA_<handle>` por viewport.
## 2.70.0 - Viario v0.11.0: placas de sinalizacao vertical no padrao do SinC (C3DVIARIOPLACAS)

**Placas verticais**
- `C3DVIARIOPLACAS` (tambem em `C3DVIARIO > PLacas` e no explorador, categoria **Placas** e botao com menu): importa um catalogo JSON/CSV de placas (id, coordenadas UTM, mensagens, arquivo do SinC, dimensoes) e insere cada placa como o SinC insere: bloco `T-xxx_SV` (geometria do `T-xxx_SV.dwg` da pasta `Placas 2D`, em escala 5) com os 15 atributos do SinC nas mesmas posicoes (Codigo, Situacao, Nort, Est visiveis a direita; Area em dm2, Dimensao, Eixo, Estaca/KM, Lado, Pelicula_Fundo, Pelicula_Orla, SI, Substrato, Suporte, Handle_Suporte invisiveis), bloco `sinC_LDC` da linha de chamada no ponto de implantacao e a placa na ponta dela (offset local 5,657; -6,432), rotacao perpendicular a via. Layers `sinC_VERTICALP`, `sinC_ATT_Placa`, `sinC_LinhaDeChamada`.
- Cada placa e amarrada ao eixo mais proximo da rede (distancia maxima configuravel): eixo, estaca de 20 m, km e lado (LD/LE no sentido do eixo) vao para os atributos e ficam no XData (`C3DVIARIO` / `PLACA`). `ATualizar` recalcula depois de editar ou nomear eixos, sem mexer na geometria.
- `NOmear`: da aos eixos (so os sem nome, ou todos) a rota e o trecho do projeto das placas amarradas, e regrava o atributo Eixo.
- O suporte (`*_SVS`) nao e inserido: Suporte vem do codigo do projeto (CS/CD2 -> Coluna Simples/Dupla) e Handle_Suporte fica vazio para o SinC completar.
- Explorador: categoria Placas (id, arquivo, eixo, estaca, lado, afastamento, trecho, mensagens), propriedades com zoom, vinculo e acoes; marcador e eixo realcado na vista.
- `docs/VIARIO-PLACAS.md`: formato do catalogo e o que foi observado no desenho do SinC.
- **Suportes** pela area da placa (ate 2,00 m2 coluna simples; 2,01-6,00 m2 coluna dupla; acima semi-portico, ou portico quando a placa e mais larga que 6 m): bloco `Coluna Simples_SVS` / `Coluna Dupla_SVS` / `Semi-Portico_SVS` / `Portico_SVS_<vao>` gerado em codigo no molde do SinC (geometria em `sinC_Suporte`; atributos Altura, Tipo, Nort, Est visiveis e Eixo, Estaca/KM, Lado, Material, Secao, Situacao invisiveis em `sinC_ATT_Suporte`), inserido no ponto de implantacao com a rotacao da placa; `Handle_Suporte` e `Suporte` da placa apontam para ele. Opcional na importacao.
- Nort/Est das placas e dos suportes com prefixo: `N: 8334137,17` / `E: 622959,92`.
- `PAsta`: importa direto da pasta do SinC (le os `.pla`: codigo, dimensoes, textos e, quando ha, coordenadas na descricao) e completa com o catalogo JSON/CSV do projeto pelo codigo (coordenadas, trecho, suporte); arquivos que servem a mais de uma placa viram copias.
- **Monitor da placa** no explorador: planta a direita (eixos com nome em volta do ponto, eixo vinculado realcado, marcador) e, a esquerda, o desenho da placa lido das hachuras do bloco `T-xxx_SV`, com id, dimensoes, eixo/estaca/lado e mensagens. Atrativos a ate 2 km listados nas propriedades.

- Suportes v2: os blocos sao os **do proprio SinC** (`Coluna Simples_SVS`, `Coluna Dupla_SVS`, `Coluna Tripla_SVS`, `Braço Projetado_SVS`, `Semi Pórtico Simples_SVS`, `Pórtico_SVS`... com visibilidade Implantar/Retirar/Remanejar/Manter), copiados de um DXF gerado pelo SinC embutido na DLL (`Modules/Viario/Resources/sinC_suportes.dxf.gz`, extraido em %TEMP%); a linha de chamada sai do ponto certo de cada tipo (coluna 0;-0,275; braco -3,36;-0,17; semi-portico -3,74;-0,39; portico 2,42;-0,39). A regra de area usa a **area do projeto** quando existe (senao a do SinC); Altura 2,0 m nas colunas e 5,5 m nos porticos/bracos quando o projeto nao informa. `Área` no formato do SinC (m2 sem a virgula: 9,18 -> 918).
- Importar nao duplica: placas cujo id ja esta no desenho sao puladas (Remover antes para reinserir).
- Navegacao por dialogos (pasta e arquivo), lembrando os ultimos caminhos por usuario em `%AppData%\Civil3D2026Plugin\viario-placas.txt`; a pasta do SinC so e pedida se a do catalogo nao existir na maquina.
- Explorador: colunas Area SinC / Area projeto / Suporte; no monitor, os nomes dos eixos em volta do ponto (sempre), o id/codigo da placa selecionada e os codigos das placas vizinhas, os nomes dos atrativos; vista geral da categoria com todas as placas (ou atrativos) rotuladas.

- `EScalar` (comando e painel: esta/selecionadas na lista, ou todas): escala absoluta para placa, linha de chamada e suporte, a partir do ponto de implantacao; atributos reposicionados.
- Lista do explorador: clique no cabecalho ordena (numeros e estacas como numeros), botao direito filtra a coluna (e limpa filtros/ordenacao). Vale para todas as categorias.
- Monitor mais leve: as hachuras de cada placa viram geometrias congeladas por codigo (uma por cor), com matriz por placa; lacos simplificados; letras/simbolos so quando a placa tem 90 px ou mais; vizinhas limitadas a 40 num raio de 400 m. Rotulo da placa na planta so com o codigo (T-xxx).

- `SUbstituir`: troca a geometria dos blocos `T-xxx_SV` pela dos `.dwg` corrigidos da pasta (atributos ficam e seguem a largura nova; Dimensao/Area regravadas; imagem e cache atualizados).
- `COordenadas`: recalcula E/N e rotacao de cada placa pelo que esta no desenho - suporte do conjunto, bloco da chamada, chamada explodida (polilinha/linha na layer `sinC_LinhaDeChamada` cuja ponta cai na origem da placa) ou o bloco `*_SVS` mais proximo - e reamarra ao eixo.
- `ARrumar`: clique perto do conjunto (placa, chamada ou suporte) e escolha Rotacionar (arrastando), Mover (novo ponto do suporte), Alinhar com a via, Girar180, Lado (espelha para o outro lado do eixo) ou Outra; os tres blocos e os atributos acompanham. Tambem pelo painel (placa selecionada).
- Painel: botao Google Maps na placa (UTM -> lat/lon pelo fuso do Civil 3D, ou 21S) e no atrativo; monitor em tela cheia (⛶) e redesenho correto ao redimensionar.

**Atrativos turisticos**
- `C3DVIARIOATRATIVOS` (`C3DVIARIO > ATRativos`, categoria **Atrativos** no explorador): importa os pontos de um KML/KMZ (pasta do KML = categoria; coordenadas DMS coladas no nome sao tiradas) e insere cada um como bloco `VIARIO-ATRATIVO` - circulo unitario com hachura solida 70% transparente e ponto central, escala do bloco = raio (padrao 25 m, `Raio` muda todos), atributos NOME (visivel, acompanha a escala), CATEGORIA, LAT, LON, FONTE (invisiveis), layer `VIARIO-ATRATIVOS`. Lat/lon -> E/N pela geolocalizacao do desenho, pelo sistema do Civil ou pelo fuso UTM informado (mesmo criterio dos PEDs). No painel: eixo mais proximo (distancia e estaca) e as placas cujas mensagens citam o atrativo.

## 2.69.0 - HYDRO v0.9.0: monitor refeito (perfil no estilo do Project Explorer, nomes legiveis)

**Perfil do caminho**
- Faixa de nomes no topo (com ordenada ate a tampa) e faixa de dados embaixo: Dist., Terreno, Tampa, Fundo, Prof. de cada estrutura (some em monitores baixos).
- Solo sombreado abaixo do terreno e faixa de recobrimento minimo (criterio do calculo) tracejada.
- Tubo com parede (diametro externo), interior escuro, lamina calculada (y/D) em azul, linha piezometrica tracejada e seta do fluxo.
- Estruturas na largura real (minimo legivel), tampa marcada. Rotulo de cada tubo (nome, D, i, L) acima da geratriz, quando cabe.
- Exagero vertical automatico arredondado (1, 2, 2,5, 5, 10, 20...) e **Shift+roda** para trocar; Shift+duplo clique volta ao automatico.
- Hover e clique no perfil (como na planta). Clicar num item do mesmo caminho nao reinicia o perfil.
- Corrigido: a cota mostrada sob o cursor saia multiplicada pelo exagero.

**Planta**
- Nomes com fundo, sem sobrepor uns aos outros nem os simbolos; nome do tubo ao longo do tubo; prioridade para o item realcado, depois estruturas, depois os tubos mais longos.
- Com zoom, mais dados: profundidade das estruturas e D/i dos tubos longos.
- Tubos e setas desenhados em lote (uma geometria por cor), textos em cache: redes grandes redesenham mais rapido.

**Docs**
- `docs/REF-PROJECT-EXPLORER.md`: como a Network View do Project Explorer desenha perfil e planta (referencia usada aqui).
## 2.68.0 - Viario v0.10.0: painel leve em redes grandes e hachura em blocos

Para redes de municipio inteiro (centenas de vias de quilometros), com a atualizacao automatica ligada ou desligada.

**Painel e desenho**
- Os eixos ficam guardados depois de lidos (geometria, XData e nome). So os eixos mexidos sao lidos de novo; antes, cada atualizacao do painel relia todas as polilinhas e os nomes.
- A vista grafica desenha cada linha com o detalhe que cabe no zoom: com a rede inteira na tela, uma via de quilometros vira dezenas de pontos, e o que fica menor que um pixel nao e desenhado. Clicar numa linha da lista ou dar zoom nao redesenha mais milhoes de pontos.
- Editar um eixo nao reamostra a rede inteira na vista, so aquele eixo. Estacas so sao percorridas nos eixos que aparecem na tela.
- As recomendacoes DNIT so sao recalculadas quando a rede, os eixos ou as secoes mudam. As listas (eixos, nos, esquinas, avisos) usam indices em vez de varrer tudo por linha.
- Lista virtualizada (so as linhas visiveis sao montadas) e Localizar espera a digitacao parar.
- O preview da rede no arraste de grips (overrule) so fica ligado durante comandos de arraste. Antes ele passava por todas as polilinhas do modulo a cada regen, zoom ou pan do AutoCAD, mesmo com a atualizacao automatica desligada. Com ela desligada, o arraste nao le mais as linhas geradas.
- Uma edicao pelo painel atualizava o painel duas vezes; agora uma.
- Recomendacoes DNIT: nos de cada eixo agrupados uma vez (rede de teste com 800 vias: 470 ms para 110 ms).

**Hachura do pavimento (C3DVIARIOHACHURA)**
- Calculo do contorno refeito com grade espacial: encadeamento, tampas, cruzamentos e classificacao de furos nao crescem mais com o quadrado da rede. Rede de teste com 800 vias e 2.900 km: 146 s para 8 s, com os mesmos lacos, ponto a ponto.
- **Blocos**: a hachura e recortada numa grade (padrao 500 m; `C3DVIARIOHACHURA > Blocos`, menu da hachura no painel ou Config). Cada bloco vira hachuras pequenas, com poucos furos (na rede de teste, no maximo 23 furos e 350 vertices por hachura, contra uma hachura com 6.000 furos). Area total conferida igual a da hachura sem recorte. Rede de teste: 1,5 s.
- A hachura acompanha a rede refazendo **so os blocos que mudaram** (assinatura da geometria gravada em cada hachura). Bloco com hachura apagada a mao e refeito.
- Trocar padrao, escala, angulo ou transparencia so troca o estilo das hachuras existentes, sem recalcular a rede.
- `0` em Blocos volta ao comportamento anterior (uma hachura por contorno externo).

## 2.67.2 - Layouts v1.12.2: colar/importar layer state guarda o nome original

- ao colar ou importar o layer state de uma viewport, o registro leva o nome do layer state que estava gravado nela, ex. "WALDYR (copiado de 04 #1)", em vez de so "copia de 04 #1" (que fica quando a origem nao tem registro). Colar de uma copia continua apontando para o nome original.

## 2.67.1 - Layouts v1.12.1: Colar layer state aparece na vista

- o menu do botao direito das viewports na vista grafica era montado so ao desenhar a vista; depois de "Copiar layer state", as outras viewports nao mostravam "Colar". Agora o menu e montado ao abrir.

## 2.67.0 - Layouts v1.12.0: visual no estilo do Project Explorer

- Explorador de layouts: as categorias saem da faixa de cima e viram a **navegacao na coluna da esquerda** (icone, nome e quantidade alinhada a direita, marca de destaque na selecionada), com divisor arrastavel e largura lembrada;
- cabecalho da categoria aberta (icone, nome e quantidade de itens) acima da barra de comandos;
- lista com **linhas alternadas**, linhas mais altas e cabecalho em negrito com grade;
- aba Propriedades como **grade de propriedades**: nome numa coluna fixa, valor ao lado, linha fina entre os itens e titulos de secao em faixa;
- o monitor (vista dos layouts) nao mudou.

## 2.66.1 - Correcao de compilacao

- `LayoutOps.ResumoCamadas`: `LayerTableRecord.HasOverrides` e propriedade (qualquer viewport); o override de cada viewport vem de `GetViewportOverrides` (CS1955).

## 2.66.0 - Utilitarios v1.6.0: C3DCOPIARLAYERS; Layouts v1.11.0: layer state registrado na viewport

- `C3DCOPIARLAYERS` (Ribbon, lista do `C3DLISP` e barra do explorador de layouts, grupo Layer state): copia on/off, freeze, lock, plot, cor, linetype, lineweight e transparencia das layers de outro DWG/DWT. As layers de xref casam pelo **arquivo** do xref, nao pelo nome (`BASE|EIXO` na origem vale para `BASE_v2|EIXO` aqui); linetypes de xref sao trocados do mesmo jeito. Modo Xrefs (padrao) so mexe nas layers dos xrefs; Todas inclui as do proprio desenho, pelo nome. A layer atual nao e congelada. Com VISRETAIN = 0 passa para 1, para o estado nao voltar ao recarregar o xref.
- Explorador de layouts: o layer state aplicado pelo plugin (aplicar, colar, importar de outro DWG ou layout base das pranchas) fica gravado na viewport (XData `C3D_LAYERSTATE`, nome e data) e aparece nas Propriedades da viewport, na coluna Aplicado e na miniatura, tambem depois de fechar e abrir o desenho. As Propriedades mostram ainda quantas layers estao congeladas e quantas tem override naquela viewport agora.

## 2.65.0 - Layouts v1.10.0: importar layer state de viewport de outro DWG; Utilitarios v1.5.0: botao da ordem de desenho

- Explorador de layouts: **Importar layer state de viewport de outro DWG** no botao direito da viewport (vista grafica e linhas da categoria Viewports) e na barra (grupo Layer state, aplica nas viewports marcadas). Escolhe o DWG/DWT e a viewport dele numa lista (layout, numero, escala, tamanho); o VP freeze e os overrides de layer dela viram um layer state temporario, trazido para este desenho (`ImportLayerStateFromDb`, ou por um .las temporario), restaurado nas viewports e apagado dos dois desenhos. Se o arquivo estiver aberto no editor, le direto dele.
- Botao **Ordem de desenho de outro DWG** (`C3DORDEMDESENHO`) na barra do explorador de layouts (grupo Geral) e na Ribbon, num painel proprio dos Utilitarios (os demais utilitarios continuam fora da Ribbon).
- Os navegadores de arquivo de `C3DORDEMDESENHO`, `C3DOBJLAYERS`, importar page setups, layout base e layer state abrem na pasta do desenho atual.

## 2.64.1 - Layouts v1.9.1: viewport do papel contada como viewport nos layouts nao ativos

- nos layouts que nao sao o ativo, o AutoCAD nao devolve a lista de viewports e a do papel vem sem o numero 1; se ela nao tinha o tamanho da folha (layout salvo com zoom), o explorador a mostrava como mais uma viewport. Agora a primeira viewport do bloco do layout e tratada como a do papel quando mostra o proprio papel em 1:1, tem o tamanho da folha ou cobre as outras; o log (Ctrl+Shift+L) diz qual foi escolhida. Vale tambem para ligar/desligar viewports e para o giro da seta do norte.

## 2.64.0 - Utilitarios v1.4.0: C3DORDEMDESENHO; Layouts v1.9.0: copiar/colar layer state

- Explorador de layouts: **Copiar layer state desta viewport** e **Colar layer state** no botao direito da viewport na vista grafica e nas linhas da categoria Viewports (como o copiar/colar targets do Civil). Colar leva o VP freeze e os overrides de layer (cor, linetype, lineweight, plot style, transparencia) da viewport copiada para a viewport clicada, para as linhas selecionadas (Shift/Ctrl) ou para as viewports marcadas. A coluna Aplicado mostra "copia de ...".
- `C3DORDEMDESENHO` (tambem na lista do `C3DLISP`): escolha no navegador o DWG/DWT que tem a ordem de desenho (draw order) desejada e ela e aplicada no desenho atual, no Model, nos layouts ou nos dois. Modo **Layers** (padrao): cada layer vai para a posicao que tem na origem (mediana das posicoes dos objetos dela), entre quaisquer desenhos com os mesmos nomes de layer; layout sem par de mesmo nome na origem usa a ordem do Model dela. Modo **Objetos**: cada objeto vai para a posicao do objeto de mesmo handle e mesmo tipo na origem, para quando um desenho e copia do outro (Save As); avisa quando poucos objetos casam. Objetos sem correspondencia nao saem do lugar. Se a origem estiver aberta no editor, le direto dela. Um UNDO desfaz tudo.
- `tools/icones/ribbon.py`: volta a ter o `PEDCAMPOS`, que so existia no `IconArt.cs` gerado.

## 2.63.0 - HYDRO v0.8.0: controle total das pecas, edicao na lista, peca 3D e monitor rapido

- **Monitor** redesenhado numa superficie so (DrawingContext em vez de milhares de Shapes): pan/zoom sem travar em rede grande, redesenho agrupado por quadro, so desenha o que esta na tela; **setas** novas (cabeca cheia com contorno, uma a cada ~110 px, tamanho pela espessura do tubo); **hover** destaca a peca e mostra os dados na barra; **clique** seleciona a peca na lista; botao **Cor** pinta os tubos por lamina (y/D), velocidade, recobrimento ou declividade, com legenda; estruturas com regra tem um ponto;
- o painel **nao rele mais a rede no fim de todo comando** (zoom, pan, selecao...): so quando um objeto da rede, bacia ou dado do HYDRO mudou (era a causa principal do travamento);
- **todas as medidas da peca** (PartData): alem das de faixa/lista, as fixas da familia (WTh, FTh, SVPC...) ficam editaveis ("fixo no catalogo"; o Civil pode recusar) e as internas do desenho do modelo (Geometry_*, BodyGeometry_*) aparecem so leitura, recolhidas; nos **tubos** as medidas da peca aparecem e gravam na aba (uma ou em lote);
- **Todas as propriedades do objeto** (aba Propriedades, estruturas e tubos, uma ou em lote): toda propriedade publica do objeto Civil lida por reflexao (descricao, estilo, rule set, superficie e alinhamento de referencia, rotacao em graus, posicao X;Y;Z, controle do fundo, ajuste de superficie, enums...) e camada/cor/tipo de linha; Enter ou escolha grava na hora (um UNDO), recusas com o motivo na linha de comando;
- **edicao direto na lista** (colunas com lapis): Estruturas = nome, tampa, fundo, profundidade e as colunas da peca escolhidas; Tubos = nome, D, i, fundos; Bacias = C, Tc; Calculo = valor. Aceita valor, `+0,10`/`-0,30` e `=regra` nas medidas; se a linha esta marcada (ou selecionada junto com outras), grava em todas;
- **Peca 3D** (botao na aba da estrutura): janela com a estrutura em 3D montada pelas medidas (fundo, paredes, laje, cone, chamine, tampa) e os tubos ligados nas cotas reais; cada medida cotada no modelo (clique na cota leva ao campo, campo focado destaca a cota); digitar mostra a previa na hora e "Aplicar no desenho" grava pelo mesmo caminho da aba;
- `docs/HYDRO-PARTDATA-FDX.md`: todos os campos de PartData das 255 familias do FDX Metric Structures (`tools/Export-PartData.ps1 -All`).

## 2.62.0 - HYDRO v0.7.0 (§9): medidas das estruturas como variaveis, em lote e associativas

- Painel, Estruturas > Propriedades: todas as medidas editaveis da peca (PartData) em **metros** (catalogo em mm convertido), com a faixa ou a lista do catalogo no rotulo. Cada campo aceita numero (valor fixo), `+0,10`/`-0,30` (relativo ao atual) ou `=expressao` (**regra associativa**, ex. `=dmax + 2*0,15`); tampa e fundo tambem. Campo com regra aparece em destaque e o rotulo mostra o valor atual e "(modelo)" quando a regra vem do modelo. Numero digitado numa medida com regra vira valor fixo (tira a regra);
- edicao em lote nos marcados com o mesmo campo (medidas comuns as marcadas): valor, relativo ou `=regra` para todas;
- regras guardadas na propria estrutura (Extension Dictionary `HYDRO_REGRAS`); variaveis em m: medidas da peca pelo nome (SIL, SIW, AC...), `tampa`, `fundo`, `prof`, `sup`, dos tubos ligados `dmax`, `dmin`, `dext`, `fundo_min`, `fundo_max`, `fundo_saida`, `d_saida`, `ntubos`; funcoes `max`, `min`, `abs`, `raiz`, `arred(x;n)`, `teto(x;passo)`, `piso(x;passo)`, `limitar(x;a;b)`, `se(cond;a;b)`; decimal com virgula, argumentos com `;`. Uma regra pode usar outra (`SIL = SIW`); ciclo vira aviso;
- **associativo** (`HydroSync`, no molde do `ViarioSync`): mexeu num tubo, na estrutura ou na paleta de propriedades, as estruturas ligadas com regra sao recalculadas no fim do comando (nunca dentro do evento) e refeitas; mudanca de fundo/tampa recalcula as vizinhas (ate 4 voltas); UNDO/REDO nao disparam. Liga/desliga por desenho: botao "Regras automaticas" na barra de Estruturas, `HYREGRASAUTO` ou Calculo > "Regras das estruturas";
- lista fechada no catalogo (CSBIM sem saneamento): a regra escolhe o menor valor da lista que atende (nunca menor) e avisa quando passa do maior; faixa: fora dela, limita e avisa;
- **modelos de regra por familia** no desenho (NOD `C3D_HYDRO/MODELOS`): "Salvar as regras como modelo" a partir de uma estrutura e "Modelo de regras" para aplicar a uma ou varias (adotar o modelo tira as regras proprias das mesmas medidas). Mudar o modelo atualiza todas as pecas que o usam no proximo recalculo;
- lista de Estruturas: coluna **Regras** (modelo e quantas) e **colunas da peca** a escolher (botao direito > Colunas da peca);
- comandos: `HYREGRA` (clica a estrutura, ve medidas, regras e variaveis, digita a regra de uma medida), `HYREGRAS` (recalcula selecionadas ou todas), `HYREGRASAUTO`; tambem no botao direito das estruturas e no botao "Atualizar regras" do painel;
- calculo das expressoes em classe pura (`Calc/HydroExpr.cs`: `HydroExpr`, `HydroRuleEngine`) com 37 testes novos;
- ficou para a proxima rodada: **grips de medida** no desenho (§9.5) e a janela de lancamento (§8).

## 2.61.1 - Build: alvo net8/net10 escolhido pelo runtime do Civil 3D instalado

- csproj (Acad=2026) le `acdbmgd.runtimeconfig.json` de `AcadDir` e compila para `net10.0-windows` quando o Civil 3D instalado roda em .NET 10 (builds 25.1.179+), senao `net8.0-windows`; `AcadDir` pode vir de fora (`-p:AcadDir=...`) para gerar a net8 numa maquina .NET 10. Antes, no Visual Studio desta maquina, dava CS1705 em todas as DLLs da Autodesk;
- `HydroContextMenu`: `MenuItem` fixado em `Autodesk.AutoCAD.Windows.MenuItem` (no .NET 10 o WinForms voltou a ter um `MenuItem`);
- `docs/DEVELOPMENT.md` par. 6 explica as regras (qual DLL carrega onde).

## 2.61.0 - HYDRO v0.6.0 (fase H5): catalogo de pecas CSBIM

- `HYCATALOGO` (tambem na barra de Redes): lista os catalogos de `Pipes Catalog` (dominio, nome, pecas, capitulos, CSBIM saneado ou nao) e os ativos no desenho; `Definir` abre o `SETPIPENETWORKCATALOG` nativo, `Regenerar` manda `PARTCATALOGREGEN`, `Importar` cria/usa uma parts list (padrao "CSBIM") e importa as familias dos capitulos escolhidos com os tamanhos (um por diametro da lista; um com os padroes quando a peca so tem faixas), relatando familias, tamanhos, pulados e falhas;
- parametros de faixa das pecas (`SIL`/`SIW` do PV, `SVPC`/`SHBW`/`SID`... das bocas) na aba Propriedades de cada estrutura e, em lote, os comuns as marcadas; validacao no Min/Max antes de gravar e um UNDO por operacao;
- `HYLANCAR`: a familia/tamanho escolhida fica como padrao do desenho (Calculo > Lancamento, `Familia | Tamanho`) e e proposta na proxima vez; com a parts list CSBIM na rede, sao as familias CSBIM;
- aviso "CATALOGO: ..." nas propriedades da rede e na barra de status quando a parts list esta vazia, tem familia que nao vem dos catalogos CSBIM (pelo GUID) ou o catalogo desta maquina nao esta saneado, com o botao que abre o `HYCATALOGO`;
- `docs/HYDRO-CATALOGO.md`: o que o saneamento faz, como repetir em outra maquina (`tools/Sanitize-CsbimCatalog.ps1 -Apply`, backup, `PARTCATALOGREGEN`) e o roteiro de teste da fase (tambem em `docs/HYDRO-TESTE.md`);
- API confirmada no ILSpy (AeccDbMgd 25.1.60): `PartsList.GetAvailablePartFamilies(DomainType)` -> `DataPartFamily[]` (GUID, Description, PartType), `PartsList.AddPartFamilyByGuid(DomainType, string)`, `PartFamily.AddPartSize(SizeFilterRecord)` com `new SizeFilterRecord(PartFamily)` (a propriedade `PartSizeFilter` esta obsoleta), `SizeFilterField : PartDataField` com `DataSource` (`PartDataSourceType`: FixedList, RangeList...), `PartDataField.Value` com setter, `Part.PartData` com setter, `PartDataRange.RangeMin/Max/IsValidValue`, `PartDataList.Count/this[i]/IsValidValue`. **Nao existe** API para ler ou mudar o caminho do catalogo ativo (`NetworkCatalogDef` so declara parametros): o ativo e deduzido pelos GUIDs de `GetAvailablePartFamilies` contra os `.apc`, e a troca e pelo comando nativo;
- decisoes: (1) parametros sao gravados por `PartData` (nao por `SwapPartFamilyAndSize`), porque as faixas aceitam qualquer valor por peca; se no CAD o solido nao regenerar, a alternativa e trocar o tamanho; (2) a importacao so aceita pecas do catalogo ativo do desenho (as outras sao listadas como "fora do catalogo ativo"), porque `AddPartFamilyByGuid` so enxerga o catalogo ativo; (3) o saneamento e reconhecido pela presenca de `_saneamento_CSBIM_*.md` e `_quarentena`.

## 2.60.4 - HYDRO v0.5.0 (fase H4): lancamento em cadeia

- `HYLANCAR`: escolhe a rede (ativa no painel, a unica, ou por numero; sem rede, cria uma com a primeira parts list), a familia/tamanho da estrutura e do tubo (padrao: as ultimas usadas na rede), a declividade (padrao: minima dos criterios) e a profundidade da primeira estrutura; cada clique cria a estrutura e o tubo ate ela (linha elastica a partir da ultima estrutura como previa), sentido montante > jusante, fundo de montante no fundo da estrutura anterior, fundo de jusante pela declividade, tampa pela superficie da rede (ou fundo + profundidade). [Desfazer] apaga o ultimo par; Enter termina. Um UNDO para a cadeia inteira;
- Numerar pelo fluxo (`DRENNUM`) e Importar planilha (`DRENEXCEL`) viraram acoes da categoria Redes do painel (os comandos continuam existindo); trocar tipo e `HYTROCAR`;
- alvos: o HYDRO foi compilado e verificado so para o Civil 3D 2026 (.NET 8, contra a copia das DLLs 25.1.60 em `refs/acad2026`). O alvo 2027 (.NET 10, `-p:Acad=2027`) ficou **fora do escopo desta rodada** por decisao do usuario (o Civil 3D 2027 foi cancelado): nenhum build 2027 foi feito, a API 2027 nao foi conferida no ILSpy e nao ha `#if ACAD2027` novo no modulo. O codigo-fonte e unico e so usa recursos do .NET 8, entao o build 2027 deve ser so uma questao de compilar e conferir quando houver uma instalacao com `C3D\AeccDbMgd.dll`;
- decisoes: (1) a previa do lancamento e a linha elastica do `GetPoint` com ponto base, nao um jig com a geometria do tubo: suficiente para ver o alinhamento e sem risco de instabilidade com objetos do Civil em jig; (2) a estrutura e o tubo nascem sem `applyRules` (o fundo e a declividade sao definidos pelo comando); use "Aplicar regras" no painel se quiser as regras do rule set.

## 2.60.3 - HYDRO v0.4.0 (fase H3): calculo, verificacao, dimensionamento e saidas

- `HYCALCULAR`: metodo racional acumulado de montante para jusante (Q = C i A / 360, **m3/s**; C medio ponderado; Tc do no = max(Tc local, Tc de montante + tempo de percurso), nunca abaixo do minimo), IDF da categoria Calculo, Manning em secao circular (lamina normal, velocidade, Q plena). Grava nos campos nativos de cada tubo `FlowRate`, `HydraulicGradeLineUp/Down` (fundo + lamina), `EnergyGradeLineUp/Down` (HGL + V2/2g) e `ReturnPeriod`, e em cada estrutura `HydraulicGradeLine`/`EnergyGradeLine` (maior dos tubos ligados); o que nao tem campo nativo (area, C, Tc, i, y/D, V, Q plena, tempo de percurso, avisos, IDF, versao) vai para o Property Set `HYDRO`. Os resultados tambem ficam no NOD para o painel reabrir sem recalcular;
- `HYVERIFICAR` (e categoria Verificacao): sentido do fluxo, contra-declive, declividade min/max, recobrimento (criterio e regra do Civil `MinimumCover`), capacidade/lamina, velocidade min/max, degrau negativo/maximo nas estruturas, fundo da estrutura acima do menor fundo de tubo, estrutura isolada, bacia sem destino ou com C zero. "Corrigir ▾" oferece: declividade minima/maxima segurando montante, menor diametro que atende, baixar o tubo mantendo a declividade, fundo da estrutura = menor fundo de tubo, baixar o fundo de montante do tubo de saida, inverter sentido, aplicar regras do Civil;
- `HYDIMENSIONAR`: menor diametro comercial (lista em Calculo) que atende lamina e velocidades, trecho a trecho, com previa na linha de comando; aplica so os que precisam aumentar (padrao) ou todos, pelo tamanho mais proximo da familia, e recalcula; matriz diametro x declividade (y/D e V para a vazao de projeto) na aba Hidraulica de cada tubo;
- Saidas: planilha de dimensionamento (categoria Saidas), exportacao XLSX (OpenXML minimo, sem dependencias; abas Dimensionamento e Verificacao) e HTML, `HYTABELA` (tabela AutoCAD com a planilha, altura de texto e ponto de insercao), "Rotulos ▾" com os rotulos de planta nativos da rede nos tubos/estruturas sem rotulo;
- categoria Calculo: IDF da biblioteca ou coeficientes proprios (K, a, b, c), Tr, Tc minimo, n padrao, criterios (y/D, V, recobrimento, declividades, degrau), diametros comerciais e o que os tubos seguram ao mudar o fundo da estrutura; "Salvar no desenho" grava no NOD (`C3D_HYDRO`); o monitor desenha as curvas IDF (Tr 2 a 50, o Tr escolhido em destaque);
- decisoes: (1) sem solver de HGL por perdas (o Civil tambem nao tem; e o Hydraflow que faz): a HGL gravada e a lamina normal, o suficiente para rotulos e perfis mostrarem o nivel d'agua; (2) estruturas com mais de um tubo de saida recebem a vazao inteira em cada um (hipotese conservadora, com aviso no log); (3) a tabela no desenho nao e associativa (insere de novo quando mudar); (4) os coeficientes IDF da biblioteca sao pontos de partida: confira com a fonte local antes de usar em projeto.

## 2.60.2 - HYDRO v0.3.0 (fase H2): bacias

- `HYBACIA`: cria catchments a partir de polilinhas fechadas (varias de uma vez), com grupo (criado se nao existir), C, Tc e, opcionalmente, a estrutura de engolimento; nomes `Bacia-NN`;
- `HYLIGARBACIA`: clique a bacia e a estrutura (Enter desliga), repetindo ate Enter; pelo menu de contexto numa estrutura, ela ja vem escolhida;
- `HYTC`: Kirpich, Ven Te Chow, Dooge ou Kerby pelo comprimento do talvegue (padrao: o do catchment) e o desnivel digitado, com o minimo de projeto; grava `TimeOfConcentration` com metodo "definido pelo usuario". No painel, "Calcular Tc ▾" manda o comando com as bacias marcadas;
- painel: categoria Bacias (area, C, Tc, estrutura, rede) com edicao de C, Tc e estrutura de destino nas Propriedades; aba Contribuicao (trechos a jusante com area acumulada e Q); a planta mostra o poligono de cada bacia e a linha ate a estrutura; Estruturas e Tubos ganham a coluna "A acum. [ha]" (soma das bacias a montante mesmo sem calcular; depois do calculo, o valor calculado);
- decisao: a area usada e `Catchment.Area2d` (m2) convertida para ha; o Tc e o C sao sempre os do catchment (o Civil nao recalcula sozinho o Tc "definido pelo usuario").

## 2.60.1 - HYDRO v0.2.0 (fase H1): edicao em lote e edicao direta no model

- **edicao em lote no painel** (Estruturas e Tubos): marque as linhas (caixinha, Espaco, menu do botao direito) e as Propriedades viram lote: tampa e fundo (valor ou +0.10 / -0.30), fundos de montante/jusante e declividade dos tubos, renomear com prefixo + numero, inverter sentido, aplicar regras, selecionar no desenho. Campo editado + Enter aplica; cada operacao e um UNDO (via `HYAPLICAR`). O menu "Editar em lote ▾" leva ao `HYTROCAR` com os marcados pre-selecionados;
- **comandos de um clique no model** (aceitam a selecao previa): `HYFUNDO` (fundo da estrutura, tubos ligados seguram a outra ponta ou a declividade), `HYTAMPA` (pela superficie, por valor ou rebaixar X, em varias estruturas), `HYDECLIV` (declividade segurando montante ou jusante), `HYTROCAR` (familia/tamanho pela parts list da rede, numerado na linha de comando; `Part.SwapPartFamilyAndSize` mantem as conexoes e o plugin repoe os fundos), `HYIGUALAR` (match properties: Tudo / Declividade ou Profundidade / Familia / Regras), `HYCONECTAR` (liga a ponta clicada a uma estrutura; Enter desliga), `HYINVERTER`, `HYMOVER` (arrasta a estrutura com linha elastica; tubos mantem declividade ou fundos), `HYINSERIR` (estrutura no meio do tubo por `Network.BreakPipe`, fundo no menor fundo dos tubos, sentido do fluxo copiado), `HYREMOVER` (remove a estrutura com 2 tubos e emenda: o tubo que entra e esticado ate a estrutura seguinte, o outro e apagado) e `HYCAMINHO` (caminho mais curto entre duas estruturas por `Network.FindShortestNetworkPath`, selecionado no desenho e pre-selecionado para o proximo comando/painel);
- **dica no cursor** (`HydroTooltip`, PointMonitor) sobre tubo/estrutura: nome, familia/tamanho, diametro, comprimento, declividade, fundos, recobrimento, tampa/profundidade e, quando calculado, Q, area, lamina, velocidade e avisos do Property Set HYDRO;
- **menu de contexto HYDRO** no botao direito sobre tubo ou estrutura (`ContextMenuExtension` por classe): fundo, tampa, declividade, trocar, inverter, conectar, inserir/remover estrutura, mover, ligar bacia, igualar, calcular, mostrar no painel;
- decisoes: (1) os grips extras de fundo/tampa (GripOverrule sobre objetos nativos do Civil) ficaram de fora desta fase: os objetos nativos ja tem grips proprios e sobrepor overrules neles e o ponto mais arriscado de instabilidade; os mesmos ajustes estao em `HYFUNDO`/`HYTAMPA` e no painel. Fica como ideia pendente no plano; (2) "clicar um ponto no perfil" para o fundo nao entrou: o valor e digitado (ou relativo); (3) `HYREMOVER` so trata estruturas com exatamente 2 tubos; (4) `Pipe.GetClosestPointTo(Point3d)` esta obsoleto na 2026, usa-se a sobrecarga de `Curve` com `extend = false`.

## 2.60.0 - HYDRO v0.1.0 (fase H0): painel de apoio a Pipe Network

Modulo novo `Modules/Hydro` (plano em `docs/HYDRO-PLANO.md`). Nada escreve no desenho nesta fase alem do que o painel pede pelo `HYAPLICAR`.

- `C3DHYDRO` (e `C3DHYDROREDES`, `...ESTRUTURAS`, `...TUBOS`, `...BACIAS`, `...CALCULO`, `...VERIFICAR`, `...SAIDAS` abrindo direto na categoria): painel nao modal no molde do viario, com as 7 categorias e contagem, barra de comandos por categoria (icones 32x32 em `HydroIcons`, tooltip rico), monitor (planta esquematica das redes com setas do fluxo, bacias e linha ate a estrutura; "Perfil do caminho" mostra o perfil de montante para jusante do item selecionado, com fundo, geratriz superior, lamina calculada e as estruturas), lista com caixinhas para lote, abas (Propriedades, Conexoes, Hidraulica, Regras, Lista de pecas, Contribuicao), tema claro/escuro, log comum (Ctrl+Shift+L) e barra de status;
- leitura das Pipe Networks (`HydroReader`): estruturas e tubos de montante para jusante pelo `FlowDirection`, fundos = eixo da ponta - InnerHeight/2 (mesma convencao do DRENEXCEL), recobrimentos, Manning e HGL/EGL nativos, bacias (catchments) com area, C, Tc e estrutura de destino. Tubos sem sentido ou soltos e estruturas isoladas aparecem com aviso;
- **Ribbon**: painel "Hydro" com um botao por categoria; cor propria da categoria em `IconArt.Categorias`; os pictogramas do HYDRO entram na Ribbon pelo mesmo caminho dos do viario (`RibbonIconFactory`);
- base de calculo pura, sem AutoCAD, em `Modules/Hydro/Calc` (ja entra nesta fase porque as categorias Calculo/Verificacao/Saidas a usam): `Rational` (Q = C i A / 360, **m3/s**), `IdfEquation`/`HydroIdf` (i = K Tr^a / (t + b)^c, biblioteca editavel; os coeficientes de Cuiaba sao um ponto de partida a conferir com a fonte local), `TimeOfConcentration` (Kirpich, Ven Te Chow, Dooge, Kerby + minimo), `Manning` em secao circular (Q plena, lamina normal por bissecao, velocidade, tempo de percurso, menor diametro que atende) e `NetworkCalc` (racional acumulado de montante para jusante com Tc = max(local, montante + percurso)). **Testes**: `tests/Hydro.Calc.Tests` (xUnit, 19 testes; `dotnet test tests/Hydro.Calc.Tests`). O projeto de teste compila os `.cs` de `Calc` por link e fica fora da solucao principal de proposito (o `Build.ps1` continua gerando uma DLL so, sem restaurar pacotes de teste);
- parametros e resultados gravados no proprio DWG (`HydroStore`: dicionario `C3D_HYDRO` no NOD), Property Set `HYDRO` em tubos e estruturas (`HydroPropertySet`), verificacoes (`HydroChecker`), planilha de dimensionamento (`HydroSizing`), exportacao XLSX/HTML (`HydroExport`) e as edicoes (`HydroEditor`), todas prontas para as fases H1-H3; os comandos de linha de comando de cada fase entram nos proximos commits;
- decisoes: (1) o painel nunca escreve no desenho direto: enfileira a acao em `HydroApply` e manda `HYAPLICAR`, que roda em contexto de comando e vira um UNDO por operacao; (2) `Pipe.FlowDirection` nao tem setter na API 2026, o sentido e trocado por `FlowDirectionMethod` (StartToEnd/EndToStart); (3) `Catchment.ReferencePipeNetworkStructureId` esta obsoleto na 2026 e foi trocado por `ReferenceDischargeObjectId` (o mesmo para `FlowPathLength` e `GetAvailableStructureLabelIds`), para compilar sem avisos novos; (4) ao digitar a tampa com o ajuste automatico pela superficie ligado, o ajuste e desligado (senao o Civil desfaz o valor); ao digitar o fundo, `ControlSumpBy` passa a ByElevation; (5) `tools/Build.ps1` ganhou `-AcadDir` para compilar contra uma copia .NET 8 das DLLs da Autodesk quando a instalacao local roda em .NET 10 (as DLLs nunca sao versionadas).

## 2.59.0 - Utilitarios v1.3.0: C3DOBJLAYERS

- `C3DOBJLAYERS`: copia so a aba **Object Layers** das Drawing Settings de outro DWG ou DWT para o desenho atual (layer, modifier, value e locked de cada tipo de objeto, mais "Immediate and independent layer on/off control"). Layers que faltam vem da origem com as propriedades dela; as que ja existem nao mudam. Unidades, zona, transformacao, abreviacoes e ambient settings ficam como estao. Se a origem estiver aberta no editor, le direto dela (inclusive o que nao foi salvo). Objetos ja desenhados nao mudam de layer.

## 2.58.1 - Esc nao fecha mais nenhuma janela

- nenhum painel ou dialogo do plugin fecha com Esc (Layouts, Rebaixos, Visualizador de secao, PEDs, LISPs, e os dialogos de modelos do viario, filtro de coluna, importar layout, campos do PED, divisao de corredor e numeracao de drenagem). Fecham so pelo X ou pelo botao. Regra registrada no padrao de interface (`docs/DEVELOPMENT.md`).

## 2.58.0 - PEDs v1.4.0 / placa de ônibus, N e E, itens da ficha

- bloco `PED` novo: **placa de ponto de ônibus** (poste, placa azul com borda, quadro claro com o ônibus de frente) com o código "PED XX" em vermelho na faixa azul. Ponto de inserção no pé do poste;
- atributos **N** e **E** ao lado da placa, como **campos** com o ponto de inserção do próprio bloco (atualizam ao mover + REGEN/salvar, sem o plugin);
- saem os atributos invisíveis com os dados da ficha (a ficha fica só no multileader); hyperlink para a foto continua;
- `PEDCAMPOS`: janela para escolher quais linhas da ficha aparecem (cabeçalho, cada largura, complementares, distâncias, obs) e se entram foto e mapa; refaz todas as fichas com os dados gravados no DWG, sem mexer na posição;
- blocos da 1.3 são redesenhados e os inseridos ressincronizados no próximo `PEDIMPORTAR`/`PEDATUALIZAR`; a seta do multileader vai para a borda da placa.

## 2.57.1 - Ribbon sem placa

- icones da Ribbon sem a placa arredondada: o pictograma vai direto no fundo da Ribbon, como os do AutoCAD, com os detalhes na cor do modulo e a marca ambar; o selo das variantes virou um quadrado ambar no canto. As cores seguem o tema do AutoCAD (COLORTHEME escuro ou claro; depois de trocar o tema, `C3DRIBBONRESET`). Os pictogramas da rede viaria trocam o branco pelo tom escuro no tema claro. Os icones dos paineis nao mudaram.

## 2.57.0 - Icones novos (paineis e Ribbon) / Layouts v1.8.1: diagnostico dos blocos da miniatura

- **icones novos em todo o plugin**, um desenho so para os paineis e a Ribbon (`UI/Common/IconArt.cs`, gerado de `tools/icones`): estilo "prancheta", com traco no tom do texto, detalhes na cor de destaque, a massa principal do simbolo preenchida e uma marca ambar (o "piquete") como assinatura; 72 simbolos (os antigos redesenhados e novos: norte, escala grafica, pranchas do eixo, drenagem, QTO, estais, passagem, superficie, PED, LISP, log, modulos...). Funciona nos temas claro e escuro;
- **Ribbon com pictogramas** no lugar das letras: placa arredondada na cor do modulo (degrade, grade de prancheta bem leve e brilho no topo), o simbolo do comando em branco e na tinta do modulo, e as variantes (ajuda, configurar, atualizar, editar, previa, teste...) com um selo ambar no canto. A rede viaria usa os pictogramas dela sobre a placa nova. `C3DRIBBONRESET` refaz a Ribbon com os icones novos;
- **miniatura**: bloco que a vista nao consegue desenhar aparece ao menos como o contorno dele (antes sumia); botao "Diagnosticar os blocos da miniatura" nas Propriedades do layout escreve no log o que a miniatura le de cada bloco (definicao, tipos de objeto, dinamico/representacao, layer, pontos pela definicao e explodindo).

## 2.56.0 - C3DVIARIO v0.9.0 / atualizacao automatica liga/desliga e redes grandes mais leves

- **atualizacao automatica liga/desliga** (botao "Auto" ao lado de "Atualizar rede" no explorador, ou `C3DVIARIO > AUtomatico`): desligada, mexer nos eixos (grips, comandos, edicao em lote no explorador, nomes, secoes) nao refaz a rede; ela fica pendente (botao "Manual (pendente)", aviso no rodape e uma linha na linha de comando) ate "Atualizar rede" (`C3DVIARIO > ATUalizar`), que sempre recalcula do zero. A concordancia dos eixos que a mantem continua sendo refeita ao fim de cada comando (barato); a previa da rede no arraste de grips some. Fica salvo no desenho; desenho aberto com a atualizacao desligada comeca como pendente (a pendencia nao fica no DWG) e religar sempre refaz a rede. Com ela desligada, as recomendacoes DNIT que os comandos escrevem ao terminar ficam so no painel (pediam a rede inteira) e Civil/sinalizacao/hachura/cotas avisam que a rede esta pendente. Linha gerada apagada a mao ou um "Atualizar rede" desfeito tambem deixam a rede pendente. Rede que leva mais de 4 s para ser refeita sugere desligar (uma vez por desenho);
- **motor ate 13x mais rapido em redes grandes**, com o mesmo resultado (conferido linha a linha nos casos de teste e numa rede sintetica de 800 vias com 2.400 km e 160 mil segmentos: de 98 s para 7 s). Intersecoes e projecoes por blocos de segmentos com caixas guardadas (eixos de GIS com milhares de vertices), paralelas das esquinas so no trecho perto da esquina (antes refazia o eixo inteiro a cada raio tentado), nos agrupados por grade e buscas por eixo em vez de varrer todos os nos;
- **sem calculo repetido**: a ultima rede calculada fica guardada enquanto nem os eixos nem os registros do modulo (secoes, raios, configuracao...) mudam. Antes cada edicao pelo explorador calculava a rede tres vezes (regeneracao + duas atualizacoes do painel); lancar eixo, modelos, elementos e a previa de grips calculavam a rede inteira so para ler os eixos. A previa ao arrastar um raio usa so os eixos perto (redes com mais de 150 eixos);
- **vista do explorador mais leve**: linhas seguidas do mesmo estilo num desenho so (mesma ordem de antes; ilhas preenchidas uma a uma), so o que aparece na tela e sem pontos a menos de 0,7 px; as linhas ja amostradas sao guardadas entre um zoom/arraste e outro.

## 2.55.0 - Layouts v1.8.0: seta do norte e escala grafica

- **seta do norte** (`C3DNORTE` e aba "Norte e escala grafica" da categoria Viewports): a rosa dos ventos Arrow10 do Civil 3D como bloco `C3D_NORTE` (altura total em mm no papel, cor e layer da insercao). Clicando o ponto no layout ou em cada viewport marcada (canto e afastamento escolhidos), girada pelo giro da viewport em que esta (o norte do Model, +Y, como aparece no papel). "Girar" (C3DNORTE > Girar ou botao) acerta todos os nortes dos layouts; nas sheets do Plan & Profile o Atualizar gira o norte de cada sheet pela viewport de planta (a seta posta no layout base vem nas copias). No Model, entra norte para cima no tamanho da escala de anotacao;
- **escala grafica** (`ESCALAGRAF`, mesmo nome e fluxo da ESCALAGRAF_V2.LSP, agora em C#): viewport, ate quantos metros, altura do texto e o canto inferior esquerdo da barra; mesmo desenho (barra em duas faixas com o padrao preto, metragem a cada 10 m e no fim, "ESCALA GRAFICA", 1:N, ROMANS, 0,25). Diferencas: sai como um bloco (`C3D_ESCALAGRAF_1-500_25m_4`, move e apaga de uma vez), lembra os ultimos valores e vale para desenho em outra unidade alem de metros (INSUNITS). Na aba do explorador, tambem nas viewports marcadas de uma vez (canto inferior esquerdo, por dentro).

## 2.54.0 - Layouts v1.7.0: inicio do grafico do perfil, editar o passo 3 nas sheets existentes, numeracao por texto modelo

- **inicio do grafico do profile view** (passo 3, padrao 20 mm): a origem do profile view fica a essa distancia, no papel, da borda esquerda da viewport de perfil; os titulos das bandas e as cotas da esquerda cabem nesse espaco (antes o alinhamento usava as extensoes do profile view, que nao incluem os titulos, e a borda cortava). A direita continuam 10 mm depois das cotas, medidas na calibracao. Vale ao Atualizar; os metros por sheet mudam so ao gerar de novo;
- **editar os profile views ja gerados**: "Aplicar o passo 3 nos profile views existentes" leva estilo, band set, Draw e labels dos profiles, Profile1/Profile2, elevations e inicio do grafico para todos os profile views da serie (so os criados pelo plugin). Estilo ou band set novo: mede o profile view de novo antes (exagero e altura das bandas) e importa o band set;
- **auto-update quieto**: abrir um layout fazia o Civil "mexer" no alignment ao regenerar os profile views, e o plugin realinhava todas as sheets (regenerando o Model e escrevendo "6 sheet(s) alinhadas" na linha de comando). Agora so segue se a geometria do alignment mudou de verdade; sem nada mudado, a linha de comando fica quieta (o log registra). As match lines so sao refeitas quando mudam;
- **numeracao por texto modelo**: "PRANCHA: {000}/{T000}" vira "PRANCHA: 008/012" ({000} = numero com 3 algarismos, {T000} = total; {0} e {T} sem zeros). Numero e total no mesmo texto; o total separado continua com o seu modelo. O formato fica gravado no desenho e vale tambem para o NP e a numeracao automatica das sheets;
- **numerar pelos textos escolhidos**: na Busca, selecionar varias linhas (Shift/Ctrl) e marcar a caixinha de uma marca todas (barra de espaco tambem; vale em todas as listas do explorador). A aba Numerar usa os textos marcados, na ordem das abas, e ja sabe o total (layouts com texto escolhido); mostra a previa por layout. Os escolhidos ficam gravados como NUMERO. Texto MTEXT com cor/fonte no proprio texto mantem a formatacao;
- **corrigido**: numerar nao escrevia o total quando havia um texto so por prancha, e os digitos digitados nao valiam quando a numeracao automatica das sheets rodava depois (usava os digitos do nome da sheet).
- **vista grafica com a folha do page setup**: papel branco no tamanho do papel (girado pela rotacao da plotagem), area de impressao tracejada (margens do dispositivo) e o desenho escuro sobre ele, como o layout do AutoCAD; opcao "Folha" na barra da vista (vale tambem nos cartoes de "Todos");
- **corrigido**: blocos dinamicos (e outros blocos) que nao apareciam na vista grafica. Bloco sem geometria pela definicao e explodido (respeita o estado de visibilidade); blocos aninhados ate 8 niveis (eram 3); um objeto ilegivel dentro do bloco nao apaga o resto; limite de pontos maior e, passado o limite, os objetos aparecem como o retangulo das extensoes (antes sumiam os que vinham depois no desenho, como um bloco inserido por ultimo); wipeouts nao viram moldura de imagem; regioes, faces, malhas e proxies tambem sao desenhados. A aba Propriedades do layout lista os blocos que continuaram sem geometria (e o log tambem).
## 2.53.0 - C3DVIARIO v0.8.0 / eixos marcados em lote, nome do eixo e nomes pelos textos proximos

- **marcar varios eixos** na lista do explorador (categoria Eixos): caixinha em cada linha e no cabecalho (marca todos os da lista, respeitando o Localizar), Espaco marca/desmarca os selecionados, Ctrl/Shift+clique seleciona varios, botao direito com marcar/desmarcar/inverter. Com eixos marcados (ou varios selecionados) as Propriedades viram **edicao em lote**: secao, raio de esquina do eixo (numero, "secao" ou vazio = manter), concordancia, nome; Zoom, Selecionar no desenho, Inverter sentido, Limpar nomes e **Remover da rede** valem para todos (com confirmacao). A marcacao sobrevive aos recalculos;
- **nome do eixo**: campo Nome nas propriedades (Enter grava; vazio volta ao automatico). Fica no proprio eixo (XData `C3DVIARIONOME`, separado do da rede: inverter, trocar secao ou tirar da rede nao apagam) e aparece na lista, nos nos, esquinas e na vista. Alinhamentos do Civil novos nascem com o nome do eixo; os ja gerados com nome automatico ("Eixo VIARIO n") ou com o nome anterior do eixo sao renomeados, junto com os bordos LD/LE e os curb returns;
- **nomes pelos textos proximos** (botao "Nomear pelos textos..." no lote, "Nome pelo texto proximo..." num eixo, ou botao direito na lista): le os TEXT/MTEXT do model space, filtra por **layer** (com a contagem de textos de cada uma) e por **distancia maxima** ao eixo, prefere textos **alinhados com o eixo** (rotulos de rua; um rotulo perto de cruzamento fica com a via a que esta alinhado), ignora textos so com numeros (cotas, lotes, estacas) e soma as repeticoes ao longo da via. Previa com o nome proposto, quantas vezes apareceu, distancia, nome atual e outros textos perto; marque o que aplicar (duplo clique da zoom no eixo). Escopo: marcados/selecionados ou todos; opcao "so eixos sem nome".

## 2.52.0 - Log comum (C3DLOG) / Layouts v1.6.0: profiles nos profile views, progresso, folga do perfil, Model mais leve

- **log comum a todos os plugins**: comandos (inicio, fim, falha e tempo), avisos, erros com a pilha e tempos das etapas, na memoria e num arquivo por dia e por sessao do AutoCAD em `%LOCALAPPDATA%\Civil3D2026Plugin\logs` (14 dias). `C3DLOG` abre a janela; em qualquer janela do plugin, Ctrl+Shift+L abre o log do modulo (no explorador de layouts, liga uma aba Log escondida). Copiar leva o log filtrado com as versoes (plugin, AutoCAD, Civil, .NET); "Diagnostico detalhado" registra tambem as excecoes tratadas dentro do plugin. Erro nao tratado numa janela do plugin e registrado e a janela continua aberta;
- **barra de progresso** nas operacoes longas do explorador (gerar/completar/atualizar sheets, opcoes dos profiles, reaplicar layout base, remover serie, modo leve, copiar/excluir layouts, numerar, mapa-chave): janela propria que continua desenhando enquanto o AutoCAD trabalha, com a etapa ("Sheet PP-03 (3 de 12): profile view"), o tempo e uma estimativa; Cancelar para depois da etapa atual (o que ja foi feito fica; "Completar" termina as sheets que faltam);
- **geracao mais rapida**: o profile view nasce com as estacas da sheet, o Draw dos profiles, as bandas e as elevations numa transacao so (antes nascia com o alignment inteiro e regenerava quatro vezes); as elevations saem dos profiles desenhados no trecho, sem passar pelo automatico do Civil; atualizar so escreve o que mudou (frames, rotulos, viewports e profile views sem mudanca nao regeneram); o encaixe dos frames guarda os pontos do alignment ja calculados (de 2 a 6 vezes menos chamadas a API do Civil, mesmos frames); "Completar" alinha so as sheets novas. O tempo de cada etapa fica no log;
- **profiles nos profile views** (passo 3 do Plan & Profile): Draw de cada profile do alignment, label set de cada um ("labels do Civil", "sem labels" ou um label set do desenho) e Profile1/Profile2 das bandas do band set. Vale so para os profile views criados pelo plugin, ao gerar e no botao "Aplicar nos profile views";
- **viewport de perfil com 10 mm de folga**: o profile view comeca a 10 mm da borda esquerda; os metros por sheet e a altura das elevations descontam 10 mm de cada lado. Profile view mais alto que a viewport (escala ou exagero vertical grandes) fica encostado embaixo, com as bandas visiveis e o topo cortado, e a sheet avisa;
- **escala das viewports do layout base** direto no passo 1 (custom scale; escolher na lista ou Enter aplica; escalas como 1:750 vao exatas, sem arredondar). A aba Escala tambem passou a usar o 1:N exato;
- **corrigido**: escala, travar/destravar e ligar/desligar viewports, e o modo leve, falhavam em viewport numa layer travada (aparecia so "1 falha(s)"); agora aplicam e, quando falham, dizem o motivo. Numeracao, carimbo, mapa-chave e bloco de prancha tambem escrevem em layer travada;
- **corrigido**: "Ordenar pelo nome" grava a ordem pelo ActiveX (as abas mudam na hora), confere o resultado e registra no log o que aconteceu; se ja esta em ordem, avisa;
- **modo leve do Model**: ao desligar as viewports, opcoes para congelar layers (padrao F-VT-NOTAVEL; lista com curingas) e ocultar todas as labels do Civil 3D no Model; "Religar todas" desfaz so o que o plugin mexeu (marcas C3D_LEVE). Com o modo leve ativo, o rodape do explorador avisa e PLOT/PUBLISH/EXPORTPDF escrevem um alerta na linha de comando (viewports desligadas ou labels ocultas sairiam na prancha);
- **removida** a categoria View frames (view frames do Civil) e o comando `C3DLAYOUTVF`: as Pranchas do eixo fazem o mesmo com frames proprios.

## 2.51.0 - Layouts v1.5.0 / Plan & Profile: estilos do profile view, layout base completo, estacas em lista, filtros por coluna

- **corrigido**: profile views nao eram criados ("An object id of type ProfileViewBandSetStyle is expected") e as listas de estilo/band set vinham vazias. Os estilos agora sao lidos pela API tipada (`CivilDocument.Styles.ProfileViewStyles` / `ProfileViewBandSetStyles`, como o Viario faz com os estilos de alignment); a reflexao que sobrou nao quebra mais com propriedades redeclaradas nos tipos do Civil;
- **ComboBox no tema escuro**: template proprio (o do Windows ignorava a cor de fundo e o texto ficava invisivel); vale para todas as listas do explorador, editaveis ou nao;
- **layout base completo nas sheets**: page setup (o do layout base ou um nomeado) e camadas das viewports de planta e perfil (overrides e VP freeze do layout base, por layer state temporario, ou um layer state nomeado para cada viewport); botao "Reaplicar layout base" para as sheets existentes;
- **importar layout base de DWG/DWT**: le os layouts do arquivo, escolhe um e importa pelo proprio LAYOUT > Template do AutoCAD; se o nome ja existir, oferece renomear o existente;
- **estaca inicial/final em lista** (editavel): estacas inteiras e pontos notaveis do alignment (PC, PT, TS, SC, CS, ST, PCC), tambem na aba Sheet;
- **ultima sheet cheia**: contada do fim do alignment para tras, com overlap sobre a anterior (a match line continua no fim da penultima); opcao "Curta" mantem o comportamento antigo;
- **profile views lado a lado** (horizontal) ou empilhados (vertical) no Model;
- termos do Civil na aba (Layout base, Alignment, Match lines, Overlap, Profile view style, Band set, Elevations, Sheets) e explicacoes nos tooltips;
- **filtro por coluna em todas as categorias**: clicar no cabecalho abre a lista de valores com caixas, busca, contagem e ordenar A-Z/Z-A (como o autofiltro do Excel); cabecalho filtrado em destaque; rodape mostra quantas linhas estao visiveis; "Marcar todos"/"Desmarcar" agem so nas linhas visiveis.

## 2.50.1 - Layouts v1.4.1 / Pranchas do eixo: correcoes da revisao

- viewports, frames, rotulos e linhas de corte em layer travada sao atualizados (antes a atualizacao inteira abortava); uma folha com erro nao derruba as outras; linha de corte que nao pode ser apagada continua na lista (nao duplica);
- desfazer (U) depois de uma atualizacao automatica nao dispara outra atualizacao; U/REDO de Gerar/Remover religa a observacao da serie; desenho fechado deixa de ser observado;
- esticar uma ponta do frame nao mexe mais no corte da outra ponta (corte guardado como distancia a ponta; frames do formato anterior sao convertidos);
- sobra pequena no fim do eixo nao aborta mais a geracao (o ultimo frame estica ate o fim ou recua uma estaca);
- "Ajustar as cotas" desligado nao mexe nas cotas do profile view;
- "Completar folhas" recria perfil apagado e reaproveita o perfil quando so o layout foi apagado; pranchas repostas entram na ordem certa das abas;
- linhas de corte sempre com o nome das duas folhas; estacas encaixadas no multiplo de 20 m (sem "11+20,00"); rotulo de frame apagado e removido;
- profile views do desenho lidos pelos eixos (Alignment.GetProfileViewIds): o palpite da viewport de perfil e o vinculo de perfil da categoria View frames passam a encontrar os perfis; o vinculo escolhe o profile view com maior area dentro da viewport (nao exige mais o centro dentro);
- zoom no frame correto com UCS girado; estaca invalida no assistente e avisada; calibracao do perfil mostrada na linha de comando.

## 2.50.0 - Layouts v1.4.0 / Pranchas do eixo (C3DPRANCHAS): frames proprios, perfil no tamanho da viewport, atualizacao automatica

Substitui o caminho pelos view frames do Civil (a API nao cria nem move view frames) por frames proprios do plugin:

- **categoria "Pranchas do eixo"** no explorador (`C3DPRANCHAS`), com assistente em 4 passos: (1) layout modelo e viewports de planta e perfil (palpite automatico; a vista grafica mostra PLANTA/PERFIL; botao direito na viewport tambem define), (2) eixo, trecho, cortes em multiplos de 20 m e folga alem do corte, planta girada pelo eixo ou norte para cima, (3) estilo e band set do profile view e ajuste de cotas, (4) nome/numero das pranchas, numeracao pelos textos marcados e atualizacao automatica. Resumo ao vivo: quantos metros cabem por folha na planta e no perfil e quantas folhas;
- **frames**: polilinhas na layer PRANCHA_FRAME (nao plota) do tamanho da viewport de planta / escala; cada frame vai o mais longe possivel com o eixo dentro da area util e sem passar do que cabe no perfil; rotulo com nome e estacas;
- **perfil no tamanho da viewport de perfil**: antes de gerar, um profile view de teste mede a margem dos eixos/rotulos, as bandas e o exagero vertical do estilo escolhido; com isso o comprimento das folhas respeita a largura da viewport de perfil e as cotas abrem ate encher a altura (ou avisam quando o perfil nao cabe);
- **pranchas**: um layout por frame copiado do modelo (logo depois dele), viewport de planta centrada e girada no frame, um profile view por folha com o intervalo de estacas do frame (empilhados abaixo do desenho ou a partir de um ponto escolhido), viewport de perfil com o inicio na borda esquerda; numeracao e mapa-chave refeitos;
- **linhas de corte** na layer PRANCHA_CORTE com estaca e "VER FOLHA";
- **atualizacao automatica**: mover, girar ou esticar um frame, ou editar o eixo, realinha a viewport de planta, as estacas e cotas do perfil, a viewport de perfil e as linhas de corte (no Idle, fora de comando). Botao Atualizar e `C3DPRANCHAS Atualizar` para fazer na mao;
- **aba Folha**: mudar as estacas de uma folha (os cortes andam dentro do frame), zoom no frame, abrir a prancha; a lista mostra lacunas e sobreposicoes entre folhas, folhas sem prancha/perfil e perfis que nao cabem;
- coluna "Viewports vinculadas" da categoria View frames voltou a aparecer (a lista so tinha 5 colunas ligadas);
- ao trocar de categoria o painel abre na aba principal dela.

## 2.49.1 - Layouts v1.3.1 / aba View frames enxuta, perfil alinhado pelo inicio

- aba View frames com 4 botoes (vincular automaticamente, vincular marcados, desvincular, atualizar): "vincular marcados" decide sozinho planta ou perfil por viewport; rotulos e zoom ficaram so na barra de comandos; sem combo de modo: atualizar sempre centra, gira e redimensiona a viewport de planta pelo frame na escala atual;
- perfil: a estaca inicial do frame encosta na borda esquerda da viewport (antes centrava no meio do profile view); erros do profile view (propriedades nao expostas, intervalo recusado) saem na linha de comando;
- a divisao entre vista e lista comeca mais baixa e a posicao do divisor fica gravada.

## 2.49.0 - Layouts v1.3.0 / hachura visivel, tema da lista suspensa, prancha por formato e nos layouts marcados, modo leve, ajuste da viewport ao frame

- **hachura por estado da viewport** agora e hachura de verdade (linhas a 45 graus, leve) em vez de um tom quase invisivel: desligada cinza, 3D laranja, travada verde;
- **tema escuro**: lista suspensa dos ComboBox (formato, escala, page setup...) com fundo e texto do tema;
- **Numerar pranchas** sem texto marcado: leva para a aba Busca e explica os passos (antes so a linha de status mudava);
- **Prancha**: quantidade e modulo de estendimento guardados por formato (A0..A4, personalizado) e lembrados entre sessoes; inserir nos layouts marcados sem abrir cada um (na origem ou em X,Y) ou no layout aberto (clicando o ponto);
- **Modo leve** (Viewports > Modo leve, `C3DLAYOUT`): desliga as viewports de todos os layouts (ou dos marcados), marcando-as em XData C3D_VPOFF, para a troca de layout nao regenerar o Model; "Religar" liga de volta so essas. Opcao automatica (ao sair de um layout desliga as dele, ao entrar religa) e atalhos para LAYOUTREGENCTL;
- **View frames**: ao atualizar, alem do centro e giro, a viewport pode ser redimensionada para o frame na escala atual (reduzindo a escala se nao couber no papel) ou manter o tamanho e ajustar a escala para o frame caber (escala padrao 1:N mais proxima). O retangulo do frame vem da explosao do ViewFrame ou da caixa envolvente desfeita pela tangente; perfil usa a extensao do profile view;
- **miniatura**: pontos nao finitos sao ignorados (layout nao ficava em branco), leitura por entidade protegida contra erro, viewport do papel so e descartada quando tem o tamanho do papel (layout criado pelo Civil e nunca aberto nao perde uma viewport), e a aba Propriedades do layout mostra um diagnostico (entidades por tipo, ignoradas, erros).

## 2.48.0 - Layouts v1.2.0 / numeracao abrangente, menu da viewport, prancha, mapa-chave configuravel, view frame -> viewport

- **divisor da janela** (vista grafica x lista) corrigido: a barra da vista entrou na mesma linha da grade e o splitter passou a redimensionar as duas linhas vizinhas;
- **escala no formato Custom scale** do AutoCAD (unidades de papel por unidade de desenho, ex.: 2 = 1:500 em metros): lista, dica, propriedades e aba Escala; aceita 2, 0.5, 1:500, 1/500 ou 4:1, convertido pelo fator de unidade (INSUNITS, editavel);
- **zoom na vista "Todos"** (Ctrl+roda muda o tamanho dos cartoes) alem do zoom/pan na vista de um layout;
- **hachura da viewport por estado**: travada (verde), desligada (cinza, tracejada), vista 3D/inclinada (laranja), marcada (azul);
- **miniatura** tambem mostra imagens raster e OLE (moldura com diagonal), multileaders e leaders (alem de cotas e tabelas);
- **botao direito na viewport**: informacoes, marcar, repetir nos demais, travar/destravar, ligar/desligar, escala, aplicar o layer state escolhido, abrir o layout com zoom na viewport, selecionar no desenho, propriedades;
- **Numeracao abrangente** (categoria Numeracao): busca de textos em todos os layouts (TEXT, MTEXT e atributos, inclusive dentro do carimbo) com filtros de layer (curinga), conteudo (texto ou regex), altura, quantidade de caracteres, "cara de numero" e tipo; marcar como NUMERO/TOTAL (marca em XData C3D_PRANCHA e, opcionalmente, layer PRANCHA_*); regra com prefixo, sufixo, inicio, digitos (zeros a esquerda), total sugerido pela quantidade de layouts e editavel, formato do total (/NN, NN, de NN), numerar so os marcados; aba Editar texto, com "aplicar nos layouts marcados" para trocar um campo do carimbo em varias pranchas. NP [Configurar/Atualizar] usa as mesmas marcas;
- **Inserir prancha** (`C3DPRANCHA` e aba Prancha): bloco A0..A4 ou tamanho livre, estendimentos (quantidade e tamanho), margens, marcas de dobra, retrato; na origem ou no ponto clicado;
- **Carimbo**: quando o desenho nao tem bloco com atributos, a aba explica e leva para a busca de textos;
- **Mapa-chave**: hachura com padrao (SOLID, ANSI31...), escala, angulo (somado ao giro da folha, como na LISP), cor, cor de fundo e transparencia; rotulo como na LISP (MTEXT acima da aresta superior da folha, centralizado, girado com a folha, altura pelas proporcoes da viewport, com fator de ajuste); numero/total dos textos marcados do carimbo (ou ordem das abas), total informado a mao, titulo MAPA CHAVE; `C3DMAPACHAVE Inserir` e botao "Inserir no layout atual";
- **View frames -> viewports**: vincular viewport existente a um view frame (automatico pela folha do Civil e pela geometria, ou marcando frame + viewports; planta ou perfil); atualizar: planta recebe centro (e giro pela tangente) do eixo no meio do frame; perfil recebe o intervalo de estacas do frame no profile view mostrado e a viewport e recentrada. Coluna "Viewports vinculadas" na lista.

## 2.47.0 - Layouts v1.1.0 / montagem de pranchas: todos os layouts, page setup em lote, mapa-chave automatico, view frames

- **vista "Todos"** no explorador (C3DLAYOUT): todos os layouts lado a lado como cartoes (numero, nome, viewports marcadas, caixa para marcar o layout), com as viewports clicaveis; clique escolhe o layout, duplo clique abre na vista grande. Cada cartao vira bitmap em cache para rolar sem travar;
- **miniatura mais completa**: alem de linhas, arcos e blocos, agora textos, MTEXT, atributos visiveis, cotas, tabelas, hachuras solidas (preenchidas) e de padrao (contorno) e solids 2D. A geometria e montada uma vez por layout; o traco fica com espessura constante em pixels. Na vista "Todos" so os textos grandes (titulos, numero da prancha); caixa "Textos" liga/desliga;
- **zoom e pan** na vista de um layout: roda do mouse, arrastar com o botao do meio ou no fundo, duplo clique enquadra;
- **Page setup em lote** (categoria nova, `C3DLAYOUTPS`): aplicar page setup nomeado nos layouts marcados; configuracao direta (plotter/PC3, papel do plotter, CTB, opcao area Layout 1:1); importar page setups de DWG/DWT; salvar a configuracao de um layout como page setup;
- **Mapa-chave automatico** (`C3DMAPACHAVE [Base/Area/Gerar/Atualizar/Remover]` e categoria no explorador): a base escolhida no Model vira o bloco C3D_MAPACHAVE (objetos do Civil e blocos sao explodidos em curvas); em cada layout com viewport sobre a base, o plugin insere a base na area escolhida, desenha o contorno e o numero (ou nome) de todas as folhas e hachura a area da propria folha (cor e transparencia configuraveis). Viewports de perfil/detalhe que nao mostram a base ficam de fora; viewport girada ou com recorte poligonal sai certa. Atualizacao automatica (opcional) quando viewports ou layouts mudam; tudo nas layers MAPA_CHAVE_* com XData, refeito a cada atualizacao;
- **View frames** (categoria nova, `C3DLAYOUTVF`): grupos, frames e match lines do Civil com eixo, estacas (20 m) e o layout ligado pela folha do Civil; zoom no Model; ligar/desligar rotulos em lote. Criar ou mover view frames nao e exposto pela API do Civil;
- numeracao de pranchas pelo painel agora roda `NP > Configurar` na linha de comando (escolha dos textos em contexto de comando);
- o painel se rele sozinho depois de NP, C3DMAPACHAVE, LAYOUT, MVIEW, PAGESETUP, UNDO e edicoes comuns.

## 2.46.0 - Visualizador de secao v0.3.0 / elevacao, textos arrastaveis, contorno verdadeiro, profundidade e 3D recortado na caixa

- **"cota" virou "elevacao"** em toda a janela, nas propriedades, no diagnostico e no desenho (cota fica para medidas de distancia);
- **menu Textos ▾** (barra abaixo da vista, como no viario): liga/desliga nomes de superficies e corredores, nomes de tubos/estruturas/solidos/blocos (tubo com diametro), nomes das linhas cortadas, pontos COGO, elevacao junto dos rotulos, rotulos dos fantasmas, reguas, titulo e legenda. Vale na janela e no desenho exportado;
- **Ctrl + arrastar move um rotulo**: o deslocamento fica salvo por secao e por item, aparece uma linha de chamada ate o objeto e o desenho exportado usa a mesma posicao. Botao direito sobre o rotulo volta a posicao automatica (ou todos da secao);
- **contorno do corredor verdadeiro**: o boundary agora e o contorno externo dos links (grafo plano: junta pontas, parte nos cruzamentos e nos "T", tira pontas soltas e percorre a face externa). Segue vigas I, abas e consolos de subassemblies genericos (multilink) em vez de preencher entre a mesa e o tabuleiro; regioes ocas separadas viram furo na hachura. Se os links nao fecham nenhuma regiao, cai na envoltoria antiga;
- **profundidade funcionando para solidos**: solidos, corpos, superficies e malhas do AutoCAD dentro da profundidade aparecem projetados (arestas do Brep + silhuetas das faces curvas, como as geratrizes de um cilindro), com contorno hachuravel. **Blocos** com solidos/malhas tambem entram, no corte e na profundidade (xrefs ficam de fora);
- **linhas longitudinais do corredor** na profundidade: cada ponto dos links ligado estaca a estaca e projetado - aparece num corte longitudinal ou obliquo mesmo sem estaca dentro da caixa;
- **faixa de vista por elemento** (aba Conteudo): para corredores, tubos/estruturas, solidos/blocos, linhas 3D e pontos, escolher **Corte** (so o que cruza o plano), **Faixa** (corte + profundidade da caixa) ou **Tudo** (ignora a profundidade e projeta o que cai na largura da linha);
- **vista 3D limitada a caixa** (como a section box do Model Viewer): tudo e recortado exatamente nas laterais, nas juncoes entre trechos (bissetriz, o mesmo contorno da planta) e, com a faixa de elevacao fixada, em cima e embaixo. Entram tambem **solidos, corpos, superficies, malhas e blocos** (malha do Brep + arestas);
- **barra da vista 3D**: vistas prontas (Iso, Topo, Frente = olhando como a secao, Lado), estilos (sombreado, com arestas, so arestas, raio-x), perspectiva/ortogonal, plano do corte liga/desliga e **imagem** (copiar ou salvar PNG). Na lista da categoria, cada objeto da cena com Mostrar sim/nao: clique duplo oculta/mostra, botao direito isola ou mostra todos;
- **malhas e superficies do AutoCAD**: polyface meshes e 3D faces (comuns em blocos importados) tambem entram; superficies sao reconhecidas pela classe (NURBS, blend, patch, offset...). Em blocos, so o que esta visivel (estado de visibilidade de blocos dinamicos, layers ligadas e descongeladas);
- o corte por malha acompanha as dobras da linha de corte (um trecho por segmento da linha) e pega arestas deitadas no plano; em "Tudo" so entra o que cai na largura da linha (sem abrir o desenho inteiro);
- o contorno dos fantasmas so e calculado quando a hachura e pedida, e o teste do cursor descarta os itens pela envolvente: mover o mouse e os grips nao paga por objetos detalhados;
- **Atualizar** agora esquece todos os caches (extents, malhas, blocos, corredores) e le o desenho de novo; o encadeamento dos trechos do corte ficou linear (grade nas pontas), sem travar em cortes com muitos triangulos; os caches de um desenho sao soltos quando ele fecha.

## 2.45.0 - Visualizador de secao v0.2.0 / comparar, vista 3D, destacar e hachurar, contorno do corredor

- **Comparar secoes** (categoria nova): botao **Fixar na comparacao** guarda a secao mostrada (corte ou estaca); as fixadas aparecem sobrepostas, cada uma com sua cor e legenda, alinhadas pelo **eixo** (estacas), pelo **centro** ou pelo **inicio**. Duplo clique mostra/oculta; botao direito: so esta, todas, cor, remover. Nas Propriedades, a **diferenca de topo** entre as duas primeiras visiveis (maior e media, a cada 5 cm). As fixadas sao copias: nao sao recalculadas;
- **Vista 3D** (categoria nova): isometrica dentro da janela, camera ortografica, com superficies amostradas numa grade alinhada a caixa (TIN: uma amostragem por linha), o corredor entre as estacas que tocam a caixa, tubos, estruturas, feature lines, polilinhas 3D e pontos, o plano do corte translucido e o contorno da caixa. Arrastar orbita, botao direito move, roda aproxima, duplo clique volta a isometrica; exagero vertical vale tambem. So e montada com a categoria aberta;
- **destacar / hachurar / ocultar** qualquer item: botao direito na vista ou na lista (ou botoes nas Propriedades). Hachura nas regioes fechadas do item (contorno do corredor, solidos, estruturas, tubos). A escolha fica guardada por item e vale tambem no desenho exportado (destaque = espessura 0,50, hachura ANSI31);
- **corredor so pelo contorno (boundary)**: na aba Conteudo, corredor com todos os links, so o contorno (envoltoria superior e inferior, com as paredes do meio-fio) ou so os links com os codigos dados (ex.: TOP, DATUM). O contorno e sempre calculado, entao o corredor pode ser hachurado em qualquer modo;
- **textos na exportacao**: altura pelo papel - escala do desenho 1:N e texto em mm (padrao 1:100, 2 mm); o passo das cotas e das distancias se ajusta para os textos nao encavalarem; rotulos de pontos e linhas sobem quando colidem. `C3DSECAODESENHAR` aceita [Escala/Texto/eXagero] e, na comparacao, desenha as secoes visiveis sobrepostas com legenda;
- **desempenho da vista**: cada item vira uma geometria congelada em coordenadas do mundo, posicionada por transformacao (zoom e pan nao refazem a geometria); grade num unico traco. A janela roda na mesma thread do Civil, entao desenhar menos objetos WPF tambem deixa o desenho livre mais rapido.
## 2.44.3 - MFREBAIXO v1.7.2 / menu Textos abre com um clique

- o menu **Textos ▾** abria no apertar do botao e o soltar (fora do menu) ja o fechava; agora abre ao soltar e fica aberto ate clicar fora. Clicar de novo em Textos fecha.

## 2.44.2 - MFREBAIXO v1.7.1 / escolher os textos da vista

- botao **Textos ▾** na barra da vista do painel: liga/desliga cada texto - etiqueta do rebaixo (codigo, nome, estacas, em todos ou so no selecionado, linha de chamada), planta (nome do corredor, nome das baselines, marcos S0-S3, legenda, escala) e barra de baixo (resumo, o que esta sob o cursor). Atalhos Tudo / Nada / Padrao; a escolha fica salva;
- por padrao as **estacas nao aparecem mais** na etiqueta nem na leitura do cursor (eram os numeros que pareciam coordenadas); o rebaixo sem nome mostra so o codigo.

## 2.43.1 - Visualizador de secao v0.1.1 / desempenho

- **corredores lidos uma vez**: a leitura estaca a estaca (a parte cara) fica em cache e so e refeita quando o corredor muda (rebuild); antes era refeita a cada grip ou mudanca de profundidade;
- **objetos nao sao reabertos**: tipo e caixa envolvente de cada objeto do model space ficam guardados; nos recalculos seguintes so abre o que esta perto da caixa (objetos modificados/apagados saem do cache). Superficies tambem passam pelo filtro de extents;
- **sem REGEN**: criar a caixa e mudar frente/atras/cotas nao regenera mais o desenho inteiro (a polilinha alterada ja e redesenhada); a lista de cortes e atualizada so para as polilinhas que mudaram, sem varrer o model space;
- o diagnostico mostra quantos objetos foram abertos e quantos descartados pela caixa.

## 2.44.0 - MFREBAIXO v1.7.0 / painel sem 3D, planta geral com nomes

- **saiu a vista 3D** do painel (`MFREBAIXOPAINEL`) e as cameras no desenho (Camera 3D / Vista de cima); ficam so as plantas: geral e do rebaixo;
- **rebaixos com codigo e nome**: cada rebaixo ganha um codigo (R01, R02... por corredor, baseline e estaca) e pode receber um **nome** na aba Propriedades (botao Salvar nome). O nome vai no comentario do Transition Set ("REBAIXO MF | nome") e e mantido ao editar;
- **planta geral reorganizada**: etiqueta colorida em cada rebaixo com codigo + nome (clicavel, com linha de chamada), rotulos sem sobreposicao, nome do corredor ao longo do eixo (nome da baseline ao aproximar), corredor selecionado em destaque, legenda e escala com espaco reservado;
- a barra de baixo mostra **o que esta sob o cursor** (rebaixo / corredor, ou estaca e trecho na planta do rebaixo) em vez de coordenadas E/N;
- lista e avisos identificam o rebaixo pelo codigo e nome ("R03 Garagem 12 (Corredor)"), com colunas Rebaixo e Estacas.

## 2.43.0 - Visualizador de secao v0.1.0 (C3DSECAO) - primeira versao

- **C3DSECAO**: janela propria, no molde do explorador do viario (categorias, barra de icones, vista grafica escura, lista e abas), que mostra a secao de uma **caixa de corte** sem ocupar a viewport: pode ficar em outro monitor enquanto o desenho segue livre;
- **caixa de corte** (`C3DSECAOCORTE`, botao Nova caixa): linha em planta por pontos ou polilinha existente (um ou mais trechos) + profundidade a frente e atras + faixa de cotas (automatica ou fixa) + exagero vertical. Fica numa polilinha na layer SECAO-CORTE com os parametros em XData; em planta aparece o contorno da caixa (tracejado) e uma seta no sentido de quem olha; mover os grips refaz a secao quando o AutoCAD fica livre. Inverter sentido, excluir, "Cotas da vista atual";
- **o que entra no corte** (traco cheio): superficies (amostradas ao longo da linha), **corredores** (fitas entre estacas vizinhas cortadas pelo plano, interpolacao igual a da superficie do corredor), tubos (circulo externo/interno onde o eixo cruza), solidos 3D (secao pelo plano), feature lines e polilinhas 3D (marca onde cruzam);
- **o que esta na profundidade** (fantasmas, tracejado apagado): estacas do corredor dentro da caixa (links projetados), tubos e estruturas, feature lines, polilinhas 3D e pontos COGO; cada classe liga/desliga na aba Conteudo, superficies uma a uma na categoria Configuracao;
- **Corredor por estaca**: lista das regioes (corredor/baseline/regiao/estacas); ao selecionar, a linha de corte vira a perpendicular ao eixo na estaca e a janela funciona como o viewport do Section Editor (setas e slider trocam de estaca, vizinhas na profundidade como fantasma, parametros e subassemblies nas Propriedades);
- vista com zoom na roda, pan arrastando, duplo clique enquadra, reguas de cota e distancia, grade, rotulos, leitura S/Z e do objeto sob o cursor; conteudo em lista (tipo, nome, layer, cortado/na profundidade, afastamento) com propriedades do item;
- **C3DSECAODESENHAR** (botao Desenhar): leva a secao mostrada para o model space como polilinhas 2D (moldura, cotas, distancias, exagero), na layer SECAO-DESENHO;
- limites desta versao: entre estacas o corredor e interpolado linearmente; solidos nao entram como fantasma; a vista e de consulta (nao edita o corredor).
## 2.42.2 - MFREBAIXO v1.6.2 / remover = desligar o rebaixo

- confirmado no Civil 3D: a API nao apaga Transition Set (`SetTransitions` e `ImportTransitions` so acrescentam/atualizam pelo nome). Remover no painel agora **desliga** o rebaixo: os dois sets ficam com o mesmo nome, as mesmas estacas e valores neutros (REB = 0, DESTAQUE = 0; no rebaixo antigo por AMF_LIVRE, altura constante), comentario "REMOVIDO"; as secoes criadas saem. Se o Civil nao aceitar a troca, nada e gravado;
- o painel nao lista mais os sets desligados e avisa quantos ha para apagar a mao no Edit Corridor Transition;
- saiu a tentativa pelo CSV (Export/ImportTransitions), que tambem nao apaga.

## 2.42.1 - MFREBAIXO v1.6.1 / remover rebaixo pelo CSV das transitions

- o `SetTransitions` do Civil so acrescenta/atualiza sets (nao apaga). Para remover, o painel agora exporta as transitions da baseline em CSV, tira as linhas do rebaixo e importa de volta (`Baseline.ExportTransitions/ImportTransitions`, por reflexao). Os CSVs ficam em `%TEMP%\MFREBAIXO`;
- trava de seguranca: se depois disso a quantidade dos outros Transition Sets mudar, nada e gravado (a transacao e desfeita);
- se nao der, a mensagem aponta o caminho manual: Edit Corridor Transition.

## 2.42.0 - MFREBAIXO v1.6.0 / planta geral, cameras e remover rebaixo

- **Planta geral** no painel (`MFREBAIXOPAINEL`): baselines de todos os corredores e todos os rebaixos (vermelho; laranja com aviso; amarelo o selecionado). Clique num rebaixo seleciona, duplo clique abre a planta do rebaixo. Botoes de modo: Planta geral / Planta do rebaixo / 3D;
- **Cameras**: no 3D do painel, "da rua" e "da calcada" (olho a 1,6 m olhando o rebaixo) e "orbita"; no desenho, **Camera 3D no desenho** poe a vista em perspectiva (estilo Realistic) olhando o rebaixo, e **Vista de cima** volta a vista anterior;
- **Remover rebaixo**: se o Civil mantiver o Transition Set depois do `SetTransitions`, o painel refaz a lista com copias dos sets que ficam (como o CORRSPLIT). A mensagem diz quantos sets e secoes sairam; se ainda assim nao sair, explica e aponta o Corridor Transitions.

## 2.41.0 - PEDs v1.3.0 / ficha em multileader, tudo nativo do AutoCAD

- a ficha (tabela) com a **foto e o mapa** passa a ser um bloco por PED (`PED_FICHA_código`) usado como conteúdo de um **multileader** com a seta na borda do símbolo: arrastar o grip move a ficha e a linha de chamada acompanha. Reimportar refaz o conteúdo mas mantém onde a ficha foi deixada;
- **layers por PED**: `PED-FICHA-código` (multileader + tabela) e `PED-FOTO-código` (imagens). Esconder um PED: LAYOFF/LAYFRZ clicando na ficha; todos: filtros de layer "PED - fichas" e "PED - fotos" (criados pelo plugin). Nada disso precisa do plugin;
- o bloco `PED` volta a ser só o símbolo (com os dados em atributos invisíveis); o da 1.2 (tabela dentro) é redesenhado e as imagens soltas/grupos da 1.2 são removidos no próximo `PEDIMPORTAR`/`PEDATUALIZAR`;
- `PEDVISTA` agora liga/desliga as layers de cada PED; `PEDLOCAR` leva a seta da ficha junto ao mover/girar o símbolo;
- sai o `PEDMODELO` (não há mais bloco dinâmico).

## 2.40.0 - MFREBAIXO v1.5.0 / painel de rebaixos (MFREBAIXOPAINEL)

- **`MFREBAIXOPAINEL`**: explorador dos rebaixos no molde do painel viario (mesmo tema claro/escuro):
  - categorias **Rebaixos**, **Corredores**, **Avisos (NBR 9050)** e **Configuracao**, com contagem e Localizar;
  - barra de comandos: novo rebaixo, editar, remover, zoom no desenho, secoes, selecionar corredor, Rebuild, atualizar, ajuda;
  - vista grafica em **planta** (faixas do corredor entre secoes, coloridas pelos codes como a hachura: REBAIXO, meio-fio, sarjeta, calcada, pista; marcos S0..S3, baseline, escala, zoom/arrasto) ou **3D** (malha do trecho com exagero vertical 1x/2x/5x, girar/arrastar/zoom) com trecho de +3/+6/+15 m;
  - aba **Propriedades**: dados do rebaixo e edicao de S1, S2 e altura livre final com reaplicacao (o antigo e removido; se a nova falhar, o antigo volta);
  - aba **Secoes**: REB, DESTAQUE, altura exposta, AMF_LIVRE, Rampa OK e faixa livre em cada secao do trecho;
  - aba **Avisos**: rampa > 8,33%, rebaixo < 1,50 m, desnivel final, rampa da calcada que nao cabe, faixa livre < 1,20 m, rebaixos sobrepostos, falta do destaque, rebaixo antigo por AMF_LIVRE;
  - atualiza sozinho quando MFREBAIXO, UNDO/REDO ou comandos de corredor terminam;
- remover rebaixo tira os dois Transition Sets e as secoes que o comando criou;
- o calculo do rebaixo foi separado num nucleo (`ApplyRebaixoCore`) usado pelo comando e pelo painel.

## 2.39.0 - PEDs v1.2.0 / ficha em tabela no bloco, foto e mapa, PEDVISTA e PEDMODELO

- o bloco `PED` gerado passa a ter a **ficha em tabela** ao lado do símbolo, no arranjo da aba "Ficha para desenhos" (cabeçalho, larguras atual x proposta com total, informações complementares, embarques, distâncias, obs). Linhas e textos na layer `PED-FICHA`; os valores são atributos (continuam legíveis sem o plugin). Blocos `PED` da 1.0/1.1 são redesenhados e os inseridos ressincronizados no próximo `PEDIMPORTAR`/`PEDATUALIZAR`;
- **foto do local e mapa** como imagens raster ao lado da ficha (layer `PED-FOTO`), com XData do PED e num grupo `PED_código` junto com o bloco (mover o bloco leva as imagens). `PEDLOCAR` recoloca as imagens ao mover/girar;
- `PEDVISTA`: Ponto / Ficha / Foto para todos ou os selecionados. A tabela troca pelo estado de visibilidade do bloco dinâmico (a API .NET não cria parâmetros dinâmicos: a visibilidade é criada uma vez no BEDIT); as imagens ligam/desligam por objeto;
- `PEDMODELO`: guarda o bloco `PED` do desenho (já com a visibilidade) em `%APPDATA%\Civil3D2026Plugin\PED_modelo.dwg`; desenhos sem o bloco recebem o modelo no `PEDIMPORTAR`/`PEDLOCAR`. Bloco dinâmico nunca é redesenhado pelo plugin.

## 2.38.0 - PEDs v1.1.0 / dados da ficha dentro do bloco

- o bloco `PED` ganha **atributos invisíveis** com os campos da ficha (via, referência, quadra, sentido, larguras atual/proposta de cada componente e total, abrigo, faixa exclusiva, ciclovia, alterações, embarques PM/PT, PED anterior/posterior e distâncias, obs, avaliação, trecho, escalonado, remanejamento, arquivos da foto e do mapa). Quem abrir o DWG **sem o plugin** vê tudo no Properties, no duplo clique (EATTEDIT), no ATTOUT e na Data Extraction;
- **hyperlink** no bloco para a foto do local (Ctrl+clique abre). O caminho é relativo ao DWG (`PEDs_img\...`) quando a pasta está ao lado dele: copiar o DWG junto com a pasta `PEDs_img` mantém o link;
- `PEDIMPORTAR`/`PEDATUALIZAR` criam os atributos que faltarem na definição do bloco (inclusive num bloco `PED` próprio do desenho) e completam os blocos já inseridos; `PEDLOCAR` preenche o bloco novo.

## 2.37.2 - MFREBAIXO v1.4.3 / MFSARJETA v1.21

- MFSARJETA v1.21: o fundo do piso da calçada passa a ter o code `Calcada_Fundo` (antes `Calcada`). Em planta ele fica embaixo da rampa e a hachura do `Calcada` cobria a do `REBAIXO`;

- seções extras a +-1 mm de S0 e S3 (antes 2 cm); `DESTAQUE` começa 0,5 mm antes de S0.

## 2.37.1 - MFREBAIXO v1.4.2 / seções a +-2 cm de S0 e S3

- o comando cria seções extras 2 cm antes e depois de S0 e de S3. A troca de code (DESTAQUE e rampa da calçada) fica num trecho de 2 cm, então a hachura em planta começa e termina em S0 e S3, qualquer que seja a seção que o Civil 3D usa para colorir a faixa;
- `subassemblies/MFSARJETA`: PKT v1.20 (volta a tirar o `Calcada` do link da rampa no rebaixo, para o `REBAIXO` ficar por cima).

## 2.37.0 - PEDs v1.0.0 / locação de PEDs com ficha ao clicar

Módulo novo `Modules/PEDs` (categoria **PEDs** na Ribbon), para a planilha de proposta de PEDs (BRT) e o KMZ com os pontos:

- `PEDIMPORTAR`: lê a planilha (.xlsx, aba com cabeçalho "Código" na coluna A, valores em cache das fórmulas) e o KMZ/KML. Grava os dados no DWG (NOD `C3D_PED_V1`), extrai as imagens "dentro da célula" (foto do local e mapa) para `PEDs_img\` ao lado do DWG em JPEG reduzido, e insere o bloco `PED` (8 x 3, hachura 45°, texto "PED XX" → "PED TC01") na layer `PED` em cada ponto. Lon/lat vão para o desenho pela geolocalização, pelo sistema de coordenadas do Civil 3D (fuso UTM) ou por fuso informado;
- `PEDFICHA`: janela que acompanha a seleção: clicar num bloco PED mostra a ficha no arranjo da aba "Ficha para desenhos" (larguras atual x proposta, abrigo, faixa exclusiva, ciclovia, alterações, embarques, PED anterior/posterior, obs), a avaliação, a foto e o mapa; aba "Todos os campos" com as ~60 colunas; zoom e abrir imagem;
- `PEDATUALIZAR`: relê a planilha gravada (nova revisão) sem mover os blocos;
- `PEDLOCAR`: insere ou move um PED clicando (com rotação opcional);
- `GeoConversion.GeographicToUtm` (lat/lon → UTM, Snyder/GRS80).

Se o DWG já tiver um bloco `PED`, ele é usado: atributos com "XX" no valor padrão recebem o código.

## 2.36.2 - MFSARJETA v1.16/v1.17 / hachura do rebaixo nas abas e na rampa da calçada

- v1.19: desfaz a v1.17 (o link da rampa volta a ter sempre `Calcada`). Trocar o code de um link entre seções muda a ordem dos links com aquele code e a planta liga links diferentes (gravata). Só os links de sobreposição variam de code;
- v1.18: a rampa da calçada (e o resto dela) nunca fica com menos de 5 cm. Com 1 mm fora do rebaixo, o link sumia na planta e a ligação entre S0/S3 e a seção vizinha saía trocada (gravata na hachura);
- v1.17: no rebaixo, o link da rampa da calçada perde o code `Calcada` (a hachura da calçada era desenhada por cima da do `REBAIXO`); continua com `Top`/`TOPO`.

- o berço passa a ser gerado por último no PKT. Ele muda a quantidade de links quando o MF desce (camada dentro/abaixo do MF); vindo antes, os links da calçada e de sobreposição mudavam de posição entre S0 e S1, e em planta o Civil 3D ligava links diferentes entre as duas seções (hachura errada nas abas, mesmo com o 3D certo).

## 2.36.1 - MFREBAIXO v1.4.1 / aba de entrada sem hachura

- na estaca exata em que a Transition começa, o Civil 3D usa o valor de antes: a seção S0 ficava com `DESTAQUE` = 0 e o trecho S0-S1 (aba de entrada do MF, sarjeta e rampa da calçada) não recebia o code `REBAIXO`. O `DESTAQUE` agora começa 1 cm antes de S0.

## 2.36.0 - MFREBAIXO v1.4.0 / calçada com rampa no MFSARJETA

- `subassemblies/MFSARJETA`: PKT v1.15 (a 1.14 não compilava no Composer: IF misturando Grade e Double):
  - **calçada** no mesmo PKT (`Calçada` = Yes): largura, declividade, espessura do piso e da base, alvos opcionais de offset e cota na borda externa. A borda externa fica na cota normal; no rebaixo, a rampa sai do topo rebaixado do MF com a declividade máxima (`iRampa`) até encontrar a calçada normal. Saídas `Rampa OK` e `Faixa livre`;
  - parâmetro **`REB`** (profundidade do rebaixo): o MF desce `REB` a partir da altura normal, e a calçada sabe onde fica o topo normal;
  - code `REBAIXO` agora vai em **links de sobreposição** (criados por último, por cima do topo da sarjeta, do MF e da rampa da calçada) e nos **shapes** da sarjeta, do MF e da rampa da calçada. Os links originais não levam mais o `REBAIXO`;
- MFREBAIXO: com o PKT 1.14+ (parâmetro `REB`) grava a Transition na profundidade (0 -> d -> d -> 0) em vez da altura livre. PKTs antigos continuam pela altura livre.

## 2.35.3 - MFREBAIXO v1.3.3 / um code só para o rebaixo

- `subassemblies/MFSARJETA`: PKT v1.13. Volta o `DESTAQUE` numérico (o `CODE_REB` de texto da v1.12 saiu) e agora há **um code só**, `REBAIXO`, no topo do MF e da sarjeta, de S0 a S3: exatamente o mesmo intervalo da geometria (rampa de entrada + trecho rebaixado + rampa de saída);
- MFREBAIXO: mensagens atualizadas (as Transitions continuam as mesmas).

## 2.35.2 - MFREBAIXO v1.3.2 / lado da MF automático em assembly de um lado só

- no modo AUTO, se a Assembly da Region só tem MF de um lado (caso da baseline de feature line do meio-fio), o comando usa esse lado, mesmo com o clique do outro lado ou em cima da baseline. Antes dava "Não foi encontrada a subassembly MF ... no lado ESQUERDO";
- quando a MF não é achada, a mensagem lista as subassemblies da Assembly com classe, lado e se foram reconhecidas como MF;
- `subassemblies/MFSARJETA`: PKT v1.12 (Kassel com dimensões fixas; o `DESTAQUE` numérico virou o parâmetro de texto `CODE_REB`: o texto digitado é um code único nos links do topo do MF e da sarjeta).

## 2.35.1 - MFREBAIXO v1.3.1 / baselines de feature line

- o clique passa a achar estaca e offset também em **baselines de feature line** (antes eram ignoradas e o comando dizia "Não foi encontrada Baseline/Region válida"). A estaca vem da inversão numérica de `Baseline.StationOffsetElevationToXYZ` (varredura de ~0,5 m + refino), a mesma função que o CorridorSplit já usa nesse tipo de baseline; offset positivo à direita do sentido da baseline;
- a identidade da baseline entre o 1º e o 2º clique deixou de depender do `AlignmentId` (que feature line não tem).

## 2.35.0 - MFREBAIXO v1.3.0 / suporte ao MFSARJETA e destaque do rebaixo em planta

- **MFREBAIXO reconhece o MFSARJETA** (classe `Subassembly.MFSARJETA`, ou pela assinatura AMF_LIVRE/LS/ESar/EMB) além do PKT antigo `Subassembly.MF`;
- altura livre nominal: `AMF_LIVRE_NORMAL` quando existe; sem ele, o valor de projeto de `AMF_LIVRE`. Altura efetiva também pela saída `EXPOSTO`;
- sem `iRampa` na subassembly, as rampas do MF usam 8,33% (com aviso);
- **destaque em planta**: se a subassembly tiver o parâmetro `DESTAQUE`, o comando cria um segundo Corridor Transition (1->2 aba de entrada, 2->3 rebaixo pleno, 3->4 aba de saída) nas mesmas estacas S0..S3. As faixas crescem sempre, então a estaca de emenda já recebe o code do trecho que começa e a hachura não atrasa uma seção;
- `subassemblies/MFSARJETA`: PKT v1.10 (parâmetros `DESTAQUE` e `iRampa`; codes `MF_ABA`/`MF_REB`/`SJ_ABA`/`SJ_REB` nos links do topo) e o gerador em Python.

## 2.34.3 - C3DVIARIO v0.7.11 / editar o arco do eixo concordante; botao Concordancia com desvincular

- **arco manda quando e ele que foi editado**: num eixo com concordancia vinculada, arrastar o grip do meio do arco (ou mudar o bulge por PEDIT/propriedades) era desfeito - a cadeia refazia o arco pelas tangentes. Agora, quando so o arco mudou (pontas e demais vertices no lugar), o arco vira a concordancia entre as duas retas vizinhas com o raio que poe o meio do arco onde ele foi solto: as retas mantem a direcao (mesmo PI) e os pontos de tangencia andam sobre elas; o resto do eixo nao muda. Arco no fim do eixo ou seguido de outro arco: mantem o inicio e a tangente de chegada, troca o raio e preserva o angulo central. Mover vertice continua como antes (as tangentes mandam). Vale no preview do grip e na atualizacao;
- **botao Concordancia** (antigo Reconcordar) abre um menu: Vincular concordancia (selecionar eixos), **Desvincular concordancia** (selecionar eixos), modo dos proximos eixos (concordantes/livres) e Reconcordar trecho. Na linha de comando, `C3DVIARIOEIXO > COncordancia` ganhou [VIncular/DEsvincular]. Na aba Propriedades do eixo continua a escolha Concordancia mantida/livre.

## 2.34.2 - C3DVIARIO v0.7.10 / arco nao passa do arco da esquina vizinha; alvo Civil 3D 2027

- **esquinas vizinhas num ramo curto** (alca): o arco de uma esquina podia passar do arco da esquina do outro no na mesma face - a face ficava cruzando a si mesma (1 m sobreposto), o que atrapalhava a hachura e sairia errado nos alinhamentos. O FitsInLeg limitava so pelo comprimento do ramo; agora a tangencia tambem nao pode passar da tangencia ja colocada pelo no vizinho (o raio reduz e o motivo aparece: "o arco se sobreporia ao arco da esquina vizinha");
- **compilacao para Civil 3D 2027**: `.csproj` com alvo por propriedade `Acad` (2026 = .NET 8, pastas `AutoCAD 2026`, saida `NETLOAD\`; 2027 = .NET 10, pastas `AutoCAD 2027`, saida `NETLOAD\2027\`), configuracoes `Debug2027`/`Release2027` na solucao, `tools\Build.ps1 -Acad 2027`, simbolos `ACAD2026`/`ACAD2027`, erro claro se a pasta do AutoCAD do alvo nao existir. O 2027 exige VS 2026; nada muda para quem compila o 2026.

## 2.34.1 - C3DVIARIO v0.7.9 / menus no tema escuro, hachura por contorno com conferencia de area

- **menus do painel no tema escuro**: o cromado padrao do WPF traz cores fixas (coluna de icones branca, submenus em cinza claro, texto desabilitado #707070), e as listas de estilo/escala/padrao ficavam ilegiveis. ContextMenu, MenuItem (com marca, seta e submenu) e Separator ganharam modelos proprios pintados com o tema;
- **hachura do pavimento**: uma HATCH por contorno externo com os seus furos (antes um objeto unico com todos os lacos: quando dois contornos se tocam o AutoCAD perde a paridade e some com regioes). Lacos que cruzam a si mesmos - duas faces de meio-fio que se encostam, dois arcos de esquina sobrepostos - sao desatados no cruzamento: a lasca e descartada e as partes seguem como lacos simples (duas vias tangentes passam a dividir a quadra em dois furos). Vertices repetidos e trechos nulos sao limpos;
- **conferencia de boundary**: depois de avaliar cada hachura, a area obtida e comparada com a esperada (contorno menos furos); diferencas, contornos abertos e cruzamentos saem na linha de comando com a coordenada do problema ("[HACHURA] ..."); sem problemas, o comando diz isso.

## 2.34.0 - Layouts v1.0.0 / explorador de layouts (C3DLAYOUT)

- **novo modulo Layouts** (`Modules/Layouts`), no mesmo molde do explorador da rede viaria: barra de categorias com contagem (Layouts, Viewports, Numeracao, Layer state, Carimbo), barra de comandos com icones e dica, vista grafica escura com a miniatura do layout e as viewports clicaveis, lista em colunas com caixa de marcacao e abas de detalhe (Propriedades, Renomear, Escala, Numeracao, Aplicar, Carimbo);
- **Layouts**: abrir, renomear em lote (prefixo, base, numero sequencial, sufixo, previa), mover para a esquerda/direita, ordenar pelo nome (ordem natural), copiar, excluir (com confirmacao);
- **Viewports**: travar/destravar, ligar/desligar, escala 1:N (com escala de anotacao quando existe no desenho); marcacao na miniatura, na lista ou pelo "repetir nos demais";
- **Numeracao de pranchas** (ex-NP, em C#): `NP [Configurar/Atualizar]` na linha de comando e a aba Numeracao no painel; textos e atributos das layers PRANCHA_NUMERO/PRANCHA_TOTAL, ordem das abas;
- **Layer state nas viewports**: o LSLAYOUTS agora abre o explorador nessa categoria (`C3DLAYOUTLS`);
- **Carimbo em lote** (`C3DLAYOUTCARIMBO`): lista os blocos com atributos dos layouts, mostra as tags e escreve os valores preenchidos em todos os layouts marcados (substitui o JOBEPLACE sem valores fixos no codigo);
- comandos: `C3DLAYOUT`, `C3DLAYOUTVP`, `C3DLAYOUTLS`, `C3DLAYOUTCARIMBO`, `NP`; `NPRANCHAS.LSP` sai da DLL;
- `ToolTheme` e `ToolIcons` movidos para `UI/Common` (compartilhados entre os paineis);
- plotagem em PDF (`LayoutOps.PlotarPdf`) pronta no codigo, sem botao ate a v2.
## 2.33.0 - C3DMODULOS / escolha dos modulos na Ribbon

- **C3DMODULOS** (botao "Modulos" no painel Plugin da Ribbon): janela com todos os modulos do catalogo, por categoria, para marcar quais aparecem na Ribbon e na lista de comandos (C3DHELP). Aplicar grava em `%APPDATA%\Civil3D2026Plugin\modulos.txt` e reconstroi a Ribbon na hora. Modulos desmarcados tambem deixam de iniciar seus servicos de fundo (reatores do viario, tooltip dos estais, solidos so no 3D, autoload das LISPs) na proxima carga da DLL. Os comandos continuam registrados - digitar o nome funciona - porque a DLL .NET nao descarrega por partes; o modulo Geral (ajuda, Ribbon, modulos) e fixo.

## 2.32.8 - C3DVIARIO v0.7.8 / hachura do pavimento, raio da alca, contorno nas esquinas obliquas

- **C3DVIARIOHACHURA** (tambem `C3DVIARIO > HAchura` e botao com menu no painel): uma HATCH unica so da regiao de pavimento - contorno pelas faces de meio-fio, tampas nas pontas livres dos eixos, quadras fechadas, canteiros, ilhas e ilha central de rotatoria como furos (estilo par/impar). Padrao (ANSI31...), escala, angulo ou SOLID com transparencia, gravados no desenho (Config); layer VIARIO-PAVIMENTO; [Ocultar/Mostrar/Remover]; acompanha a rede a cada atualizacao; o autoteste confere;
- **raio da esquina ao lado de uma alca** (caso do DXF enviado): o ramo passou a ser medido por lado - um no em que outro eixo so chega pelo lado oposto nao interrompe a face deste lado, entao o arco pode passar dele. A esquina que ficava em 3,3 m aceita 17 m;
- **contorno das quadras em cruzamentos obliquos**: quando o bordo da via transversal cruza a face alem do no, as duas tangencias caem do mesmo lado e a regra "do no ate a tangencia" apagava um pedaco do contorno; a remocao passou a ser entre as duas tangencias. Corrige o buraco no contorno interno do anel ao lado da diagonal.

## 2.32.7 - C3DVIARIO v0.7.7 / busca do centro da esquina mais robusta

- o arco da esquina testa todos os encontros das paralelas (do mais perto ao mais longe da esquina) e fica com o primeiro que tangencia as duas linhas depois da esquina e cabe nos ramos; antes so o mais proximo era considerado, o que em alcas e curvas podia descartar o certo. Os motivos de "nao coube" ficaram mais especificos.

## 2.32.6 - C3DVIARIO v0.7.6 / reconcordar pela tangente, ocultar sinalizacao

- **Reconcordar trechos** ganhou a opcao **[Arco/Tangente]**: Arco refaz o arco pela direcao da reta (como antes); **Tangente** mantem o arco (mesmo circulo) e move a reta vizinha ate tangencia-lo - o vertice vai para o ponto de tangencia tirado da ponta fixa da reta e o arco e encurtado/prolongado no mesmo circulo. Entre dois arcos continua Seguinte/Anterior;
- **sinalizacao**: `C3DVIARIOSINAL` tem [Ocultar/Mostrar] (desliga/liga as layers VIARIO-SH-*; o bloco fica acompanhando a rede) e o botao do painel abre um menu: gerar/atualizar, ocultar, mostrar, remover, opcoes.

## 2.32.5 - C3DVIARIO v0.7.5 / menu do botao Cotar faixas, cotas sem sobreposicao, remover por clique

- **botao Cotar faixas** no painel abre um menu para clicar: Cotar faixas..., estilo de cota (lista dos estilos do desenho), escala DIMSCALE (lista: do estilo, 0.25 ... 1000, Outro... em Config), sarjeta e meio-fio separados, remover cota (clique perto) e remover todas; layer VIARIO-COTAS;
- **cotas sobrepostas**: a altura do texto passou a vir do estilo de cota escolhido (DIMTXT x DIMSCALE, ou a escala de anotacao corrente se o estilo for anotativo), e a largura total fica uma fileira inteira acima da cadeia;
- **[Remover]** do C3DVIARIOCOTAR: clique perto da cadeia (apaga eixo + estaca daquela cadeia) ou [Todas].

## 2.32.4 - C3DVIARIO v0.7.4 / por que o raio nao coube

- quando o raio pedido numa esquina nao cabe, o aviso (linha de comando, `C3DVIARIORAIO` e painel > Esquina > Limite) diz o motivo: "a curva do eixo X se afasta da esquina: nao existe arco tangente aos dois com esse raio" (alca que ja sai curvando do no - estique a tangente antes do no ou aumente o raio da alca) ou "a tangente do arco passaria do no vizinho (ramo curto)". O `C3DVIARIORAIO` tambem informa, logo apos aplicar, o raio que de fato ficou.

## 2.32.3 - C3DVIARIO v0.7.3 / inverter eixo, taper nos dois sentidos, reconcordar, cotas interativas, textos e zoom do corte

- **Inverter sentido do eixo** (`C3DVIARIOEIXO > Inverter`, botao no painel): geometria revertida, elementos reancorados (estaca L - s, lado do no trocado) e raios/faixas livres das esquinas reescritos; avisa quando a secao tem lados diferentes (esquerda/direita trocam);
- **taper nos dois sentidos**: alargamento e conversao perguntam onde fica o taper - Longe do no (saida, como antes), Junto ao no (o alargamento comeca na intersecao e cresce) ou Ambos; editavel no painel (Elementos > Taper fica);
- **reconcordar trechos** (`C3DVIARIOEIXO > COncordancia > Vertice`, botao Reconcordar): clique perto de um vertice e o arco vizinho e refeito tangente ao outro trecho (Seguinte/Anterior); entre duas retas, Raio no vertice insere o arco;
- **C3DVIARIOCOTAR interativo**: a cadeia de cotas segue o cursor ao longo do eixo antes de clicar; opcoes [Estilo] (lista os estilos de cota do desenho) e [Escala] (DIMSCALE), gravadas no desenho e no painel (Config > Cotas das faixas); layer VIARIO-COTAS criada com as demais; botao "Cotar faixas..." nas propriedades do eixo;
- explorador: **Textos** virou lista do que mostrar (nomes dos eixos, estacas, PF, reguas, escala e norte, titulo, nomes dos componentes, textos das cotas), lembrada entre sessoes; **zoom e arrasto no corte da secao** (roda/arrastar, offset sob o cursor); **escala grafica cartografica** (duas fileiras alternadas, primeiro trecho subdividido, valores nos tracos maiores).

## 2.32.2 - C3DVIARIO v0.7.2 / narizes de ilha em bicos agudos

- **bicos agudos** (ramos que se separam em angulo pequeno, como os narizes das ilhas entre pistas que se bifurcam) ficavam em canto vivo e nao aceitavam raio: a esquina fica longe do no (a 3,8 m / sen(angulo/2)) e a regra "metade do ramo" nao deixava o arco caber. Agora o ramo cede ate o que o outro no precisa, o centro e procurado onde um bico agudo o poe, e a busca do raio e mais fina (reduz de 20 em 20%);
- **raio de nariz**: bicos com menos de 35 graus recebem por padrao 1,00 m (IPR-718, narizes de ilha 0,5-1,0 m) em vez do raio de esquina da secao; `C3DVIARIORAIO` continua valendo por esquina. Com o nariz arredondado, as linhas de sarjeta/pista deixam de formar o "espeto" que parecia uma sarjeta maior.

## 2.32.1 - C3DVIARIO v0.7.1 / cotar faixas com um clique

- **C3DVIARIOCOTAR** (tambem `C3DVIARIO > COtar` e no painel): clique sobre o eixo e a secao e cotada naquela estaca, em planta, com cotas alinhadas perpendiculares ao eixo em cadeia (calcada, meio-fio+sarjeta, cada faixa, canteiro) e a largura total numa segunda linha. As posicoes vem das linhas geradas na estaca (alargamentos entram); as faixas, da secao. Estilo de cota corrente, layer VIARIO-COTAS; [Detalhe] separa sarjeta e meio-fio; [Remover] apaga todas as cotas do viario.

## 2.32.0 - C3DVIARIO v0.7.0 / eixo tipo Vehicle Tracking, preview nos grips, secao por lado, monitor tecnico

- **C3DVIARIOEIXO no modelo do Vehicle Tracking**: `Tangent` (reta na direcao corrente, o clique da o comprimento), `Arc` (arco tangente que passa pelo ponto), `Undo`; clicar em cima do ultimo vertice desfaz o ultimo trecho; todos os trechos concordantes. `Free`/`Chain` alterna o lancamento livre (como antes). Eixo lancado assim fica com **concordancia mantida**: mover um vertice (grip, STRETCH, MOVE) refaz a cadeia a jusante; `C3DVIARIOEIXO > COncordancia` (Manter/Liberar, tambem por selecao) e a propriedade do eixo no painel liberam/religam;
- **preview durante o arraste de grips**: ao mover um vertice do eixo a rede recalculada (e o eixo concordado) aparece antes de soltar;
- **pontas quase encostadas**: ponta de eixo a ate a distancia de captura de outro eixo (Config, 1 m) vale como ligada - cobre EXTEND/grip que para antes ou passa um pouco do eixo transversal;
- **secao tipo por lado**: sarjeta, meio-fio e calcada em ambos os lados, so a esquerda, so a direita ou nenhum (no sentido do eixo); linha de comando (`Secao > Nova/Editar`: Ambos/Esquerda/Direita/Detalhar), painel (Sarjeta em / Meio-fio em / Calcada em) e corte;
- **monitor tecnico**: reguas de coordenadas E/N, grade maior/menor, estacas de 20 m ao longo dos eixos (14+15.00, PF na ponta), escala grafica, norte e escala aproximada; corte da secao com cotas de desenho (linhas de chamada, tracos obliquos, texto na cota, cadeia por componente / meia pista / total), regua de offsets, nomes dos componentes, LE/LD e altura do meio-fio;
- explorador: fontes Tahoma (interface) e Consolas (numeros, coordenadas, cotas); colunas numericas alinhadas a direita com unidade no cabecalho; aba **Geometria** do eixo (trecho, tipo, comprimento, raio, estacas e coordenadas iniciais/finais); colunas Est. final, R min, Concord. nos eixos; Lados nas secoes;
- autoteste: linha "Concordancia mantida" (confere a continuidade) e lados das secoes.

## 2.31.0 - Utilitarios v1.1.0 / LSLAYOUTS com janela, ALLTORGB com layers

- **LSLAYOUTS** sem digitacao: janela com a lista dos layer states do desenho (nome e descricao) e uma miniatura de cada layout (margem, carimbo e viewports, desenhados a partir do papel). Clique nas viewports para marcar; por layout, "todas" e "repetir nos demais" (marca nos outros layouts as viewports na mesma posicao e tamanho, para pranchas do mesmo modelo); filtro de layouts com curinga; Todas/Nenhuma. Aplicar restaura o layer state como override nas marcadas e a janela continua aberta para aplicar outro layer state em outras viewports; a miniatura mostra o layer state aplicado. REGENALL ao fechar;
- **ALLTORGB**: opcao [Objetos/Layers/Ambos]; em Layers converte a cor das layers dos objetos selecionados (layers de xref sao ignoradas; layer travada pode ter a cor convertida).

## 2.30.0 - Utilitarios v1.0.0 (LISPs leves em C#) / LispTools v1.1.0 (lista com icones)

- **8 LISPs convertidas para C#** (`Modules/Utilitarios`), com o mesmo nome de comando: ALLTORGB, TLEN, JOBECOUNT, SMARTHATCH, LSLAYOUTS, MOFF/MOFFSET, SEPARA_CURVAS_RAIO, KB/PP. Os `.lsp` sairam da DLL (ficam no historico do git);
  - TLEN soma qualquer curva (inclui polilinha 3D e feature line);
  - SMARTHATCH cria a hachura com as ilhas e permite mudar o gap ([Tolerancia]);
  - KB nao faz mais PURGE de layers nem reinicia a lista de escalas do desenho;
  - Enter repete os ultimos valores (distancia, quantidade, raio, largura, layer state, layouts);
- **C3DLISP** virou uma lista unica (nativas e LISPs): icone pequeno, nome em destaque, comando e uma linha de descricao; duplo clique ou Enter executa, a dica mostra o passo a passo, botao direito escolhe entre varios comandos; as que ainda sao LISP tem a marca "LISP";
- cabecalho `;;@ICONE` nas LISPs (icones vetoriais em `ToolIcons.cs`).

## 2.29.1 - LispTools v1.0.1 / sem aviso de seguranca

- a pasta das LISPs (`%LOCALAPPDATA%\Civil3D2026Plugin\Lisp`) passa a ser incluida em TRUSTEDPATHS ao carregar o plugin; antes o SECURELOAD mostrava "Unsigned Executable File" para o MALHA.VLX ao abrir o desenho e para cada LISP no primeiro uso. So essa pasta e acrescentada; o resto da variavel fica como estava.

## 2.29.0 - LispTools v1.0.0 / LISPs distribuidas dentro da DLL

- **novo modulo LispTools** (`Modules/LispTools`): 24 LISPs passam a ir dentro da DLL e ficam disponiveis em todo desenho, sem APPLOAD nem Startup Suite;
- **C3DLISP**: janela com a lista por categoria (hachuras, polilinhas, vias e meio-fio, pranchas e layouts, blocos e textos, tabelas, 3D), explicacao de cada rotina, passo a passo e botao para executar cada comando; localizar por nome, comando ou descricao; segue o tema claro/escuro do painel viario;
- **C3DLISPLIST** (mesma lista na linha de comando) e **C3DLISPCARREGAR** (regrava e registra de novo);
- carregamento sob demanda com `autoload`: a rotina so e carregada no primeiro uso do comando (evita, por exemplo, que o NP crie as layers PRANCHA_* em todo desenho aberto); VLX/FAS carregados inteiros;
- a arvore do banner/C3DHELP lista as LISPs por categoria; aba LISPs na Ribbon;
- novo: **LSLAYOUTS**, restaura um layer state como override de viewport em todos os viewports dos layouts escolhidos;
- `VIAU.lsp` (v0.1) ficou de fora: o `VIAU_v0.4.lsp` define os mesmos comandos e funcoes.

## 2.28.3 - C3DVIARIO v0.6.3 / sinalizacao redesenha certo, botoes no tema escuro

- **sinalizacao com desenho antigo na tela**: depois de UNDO o bloco tinha as marcas certas, mas a insercao mostrava a versao anterior (faixas de pedestre dentro do canteiro). A insercao agora e recriada a cada atualizacao e fica por baixo das linhas da rede;
- explorador: botoes com modelo proprio (o hover azul claro do Windows apagava o texto no tema escuro); recomendacoes "info" com icone proprio; botao "Remover da rede".

## 2.28.2 - C3DVIARIO v0.6.2 / sinalizacao volta a gerar

- **sinalizacao nao gerava** (eNoDatabase): a transparencia da layer VIARIO-SH-CONTORNO era aplicada antes de a layer entrar no desenho;
- secao criada/editada pela linha de comando: ao mudar pista ou canteiro, o numero de faixas volta ao automatico;
- explorador: selecao das listas legivel no tema escuro, barra de comandos sem as setas de excesso, rotulos dos eixos sem sobreposicao.

## 2.28.1 - C3DVIARIO v0.6.1 / explorador no molde do Project Explorer, tema escuro, consulta DNIT

- C3DVIARIOPAINEL no molde do Project Explorer do Civil: barra de categorias com contagem (secoes, eixos, elementos, intersecoes, esquinas, ilhas, sinalizacao, Civil, recomendacoes, consulta, config), barra de comandos com Localizar, vista grafica escura com grade, coordenadas, zoom pela roda e arrastar, lista de objetos em colunas e abas (Propriedades, Recomendacoes e itens relacionados);
- **tema escuro** (Preferencias...), fonte Arial;
- **consulta**: a fonte de cada recomendacao abre a tabela resumida do manual (raio de esquina, faixa de conversao, armazenamento, taper, ilhas, canteiro, aberturas/retornos, giro livre, angulo, rotatorias, larguras de faixa e passeio, sinalizacao MBST); categoria Consulta lista todas;
- zoom das recomendacoes corrigido (converte para as coordenadas da vista) e aviso sem local faz zoom no eixo/secao;
- **Soltar** passa a se chamar **Desvincular** (e Restaurar -> **Revincular**): `C3DVIARIO > DEsvincular`.

## 2.28.0 - C3DVIARIO v0.6.0 / explorador, recomendacoes DNIT, sinalizacao vazada

- **C3DVIARIOPAINEL** refeito no estilo do Project Explorer: barra de ferramentas com os icones (dica com ilustracao e passos), arvore (Secoes, Eixos > elementos, Intersecoes > esquinas, Ilhas, Sinalizacao, Civil, Config), grafico do item em fundo branco com grade (corte transversal cotado para secoes, planta com destaque para eixos, esquinas, ilhas e elementos), propriedades editaveis e acoes do item;
- **recomendacoes dos manuais do DNIT** (IPR-718 Intersecoes e IPR-740 Travessias Urbanas), discretas como no TQS: largura de faixa por tipo de via, sarjeta, calcada, canteiro, velocidade, raio de esquina pelo angulo de giro (Tab.39), faixas de conversao (largura, taper, armazenamento, sobra de canteiro), gota, abertura/retorno, faixa livre (largura x raio, Tab.45), area minima de ilha, angulo entre vias, intersecoes muito proximas, rotatoria. Aparecem no painel (por item, com zoom) e, quando um comando cria algo novo fora da recomendacao, uma linha [DNIT] na linha de comando; o autoteste lista tambem;
- sinalizacao: opcao **Vazada** (so contornos cinza com transparencia, nada pintado, layer VIARIO-SH-CONTORNO); divisao de faixas continua antes da retencao (LMS-1); LRE comeca depois da divisoria/gota e vai ate o bordo; listras da faixa de pedestres centradas em cada meia pista; entradas de rotatoria com linha de 'De a preferencia' e travessia a >= 20 m.

## 2.27.1 - C3DVIARIO v0.5.1 / ajustes do painel e da sinalizacao (testado no Civil)

- painel: o desenho e redesenhado logo apos editar secoes/eixos (antes so atualizava ao mexer no zoom); mapa da aba Rede nao corta mais a parte de baixo; lista de secoes sem rolagem lateral;
- sinalizacao: ramo curto entre dois nos (ou ate a ponta) nao recebe faixa de pedestres nem retencao sobrepostas; listras que cairiam dentro de uma gota nao sao pintadas.

## 2.27.0 - C3DVIARIO v0.5.0 / painel flutuante, sinalizacao previa, secoes com tipo

- **C3DVIARIOPAINEL**: janela flutuante (nao modal) com abas:
  - Comandos: todos os comandos da rede com icone, ilustracao grande, descricao e passo a passo; clique roda o comando;
  - Secoes: lista, edicao (nome, tipo de via, pista, faixas, canteiro, sarjeta, meio-fio, calcada, raio, velocidade), nova/duplicar/excluir/corrente, aplicar aos eixos selecionados e corte transversal ao vivo;
  - Rede: mapa da rede, lista de eixos (nome do Civil, secao, comprimento, raio, elementos), zoom/selecionar, trocar secao, tirar da rede, remover elementos;
  - Sinalizacao: opcoes com preview ao vivo, gerar/atualizar e remover o bloco;
  - Civil: gerar/remover/autoteste; Config: tolerancias.
- **C3DVIARIOSINAL**: sinalizacao horizontal previa (divisoria, divisao de faixas, bordo, faixa de pedestres, retencao) num bloco unico que acompanha a rede;
- secoes com **tipo de via, faixas e velocidade**; listas mostram o nome (o codigo P1... fica interno); desenho novo traz Local, Coletora e Arterial com canteiro;
- icones vetoriais proprios para os comandos da rede viaria (painel e Ribbon - use C3DRIBBONRESET para atualizar a aba);
- autoteste confere tambem o bloco de sinalizacao.

## 2.26.7 - C3DVIARIO v0.4.7 / conversao no canteiro do lado certo, alinhamentos sem site

- **C3DVIARIOCONVERSAO**: a baia de conversao a esquerda cortava o canteiro do lado da pista oposta; agora corta junto da pista de quem chega (os modelos com conversao no canteiro tambem). Desenhos com conversao ja lancada mudam de lado ao regenerar;
- alinhamentos do Civil (eixos, bordos, curb returns) criados **sem site**: no site "VIARIO" eles fechavam as quadras e o Civil criava lotes (parcels) com rotulo de area. Para limpar um desenho antigo: C3DVIARIOCIVIL > Remover e Gerar de novo;
- roteiro `teste_comandos.scr` rodado no Civil: 16 etapas, 0 falhas.

## 2.26.6 - C3DVIARIO v0.4.6 / roteiro de teste dos demais comandos

- `tests/viario/teste_comandos.scr`: secao nova/corrente/editar/excluir, conversao no canteiro, abertura, remover elemento, raio de esquina e Limpar, atribuir secao, soltar/restaurar linhas, remover/adicionar eixo, config, atualizar e desfazer;
- C3DVIARIOTESTE confere tambem as linhas desenhadas contra a rede (faltando/sobrando) e resume elementos, secoes, faixas livres, raios e linhas soltas.

## 2.26.5 - C3DVIARIO v0.4.5 / raio em vertice do eixo, eliminar ilhas

- **C3DVIARIORAIO** tambem concorda vertices do proprio eixo (canto de quadra, curva de uma via em polilinha): clique perto do vertice, do lado que interessa; o raio digitado/arrastado e o da face do meio-fio desse lado (dentro da curva: eixo = R + meia largura; fora: R - meia largura). A polilinha do eixo ganha o arco (os bordos ficam concentricos e os alinhamentos do Civil acompanham). Clicar de novo edita o raio; [Padrao] ou 0 volta ao canto vivo;
- **C3DVIARIOILHA** (e ELementos > Ilha): clique dentro de uma ilha (anel fechado de meio-fio, canteiro ou gota) e ela some - vira pavimento; [Restaurar] traz de volta a ilha clicada, [Todas] restaura todas. Anel grande (> 5000 m2, cara de quadra) pede confirmacao. Gravado no DWG (ILHASOFF);
- C3DVIARIORAIO > Ilha tambem concorda os cantos do proprio eixo em volta da ilha (quadra desenhada como polilinha fechada), alem das esquinas dos nos; [Padrao] volta esses cantos a canto vivo;
- **raio dos cantos das ilhas canalizadoras** (rosa: gota e ilha triangular da faixa livre): em C3DVIARIORAIO clique dentro da ilha (ou Ilha > clique dentro) e arraste/digite o raio; todos os cantos da ilha sao concordados pelo lado de dentro (raio que nao cabe e reduzido). [Padrao] volta a cantos vivos. Gravado no DWG (ILHARAIO);
- script de teste cobre o raio em vertice, o raio da ilha, o raio da gota e eliminar/restaurar ilha.

## 2.26.4 - C3DVIARIO v0.4.4 / testado no Civil 3D (roteiro automatico)

Rodado no Civil 3D 2026 com `tests/viario/teste_rede.scr` (cruzamento, T, eixo curvo, rotatoria com ramos, quadra fechada; alargamento, gota, raio, mover eixo, faixa livre, apagar, desfazer, remover e gerar de novo), conferido por `C3DVIARIOTESTE`:

- **C3DVIARIOTESTE**: autoteste somente leitura; cada eixo, bordo e curb return sai OK/FALHA (trechos fora do eixo, bordo fora da rede nos patamares, desvio maximo nos tapers, arco do curb return, objetos sobrando). Relatorio em `%TEMP%\C3DVIARIOTESTE.txt` e, com a DLL na pasta NETLOAD do repositorio, em `tests/viario/out/`;
- curb return conectado: o Civil exige sobreposicao > 0 (antes todos caiam em "simples"); agora 0,5 m e todos saem conectados aos bordos;
- alargamento/gota: transicoes do offset gravadas por estaca inicial/final (o Civil cria com comprimento zero = degrau); regiao inicial/final sem transicao de entrada/saida tratada; taper suave = curva reversa simetrica (desvio de poucos cm do taper do motor);
- motor: esquina perto de um no que e so continuacao reta (dois eixos alinhados) pode usar o ramo inteiro - antes o raio era reduzido sem necessidade;
- nomes de curb return nao repetem numero quando parte deles e mantida;
- conferencia ignora vertices de polilinha sem curva (o offset do lado de dentro e cortado ali).

## 2.26.3 - C3DVIARIO v0.4.3 / raio de esquina em eixos que se cruzam mais de uma vez

- quando dois eixos se encontram em mais de um no com a mesma orientacao (ex.: via em curva que cruza outra duas vezes), as esquinas tinham a mesma chave e o editor de raio mudava as duas juntas. Agora a segunda ocorrencia em diante recebe sufixo (`#2`, `#3`, pela ordem ao longo do eixo); chaves que nao se repetem continuam iguais, entao raios ja gravados em desenhos antigos nao mudam.

## 2.26.2 - C3DVIARIO v0.4.2 / bordos inteiros e ligados ao eixo

- bordos: um alinhamento offset por lado (`<eixo> - LD` e `- LE`) no comprimento inteiro do eixo, como o Civil faz; os curb returns passam por cima nas esquinas (antes eram varios trechos cortados);
- bordo e sempre offset dinamico do Civil (ligado ao eixo, sem PIs proprios). A geometria fixa amostrada (muitos PIs) foi removida; se o alargamento nao conferir, o offset fica assim mesmo e o console avisa;
- conferencia de arcos usa as propriedades reais do Civil (centro, raio, sentido, deflexao). Antes a leitura do comprimento falhava e o arco caia no recurso de "duas metades", criando PIs extras;
- curb returns: com os bordos inteiros, os pais do alinhamento conectado se cruzam de fato (condicao do Civil).

## 2.26.1 - C3DVIARIO v0.4.1 / correcoes dos alinhamentos do Civil

- arcos saiam espelhados (curva para o lado contrario): a sobrecarga usada pelo Civil toma a direcao no ponto final. Agora cada arco e criado pela forma "direcao no segundo ponto", conferido (centro e comprimento) e, se nao bater, desfeito e refeito por outra forma (direcao inicial, raio + sentido, ou duas metades). Vale para eixos, curb returns simples e bordos fixos; o console avisa se algum trecho do alinhamento nao confere com o eixo;
- alargamentos/tapers: o bordo LD/LE ganha regiao de alargamento do proprio offset (AddWidening) com transicoes no comprimento do taper (linear, ou curva reversa no taper suave). O plugin confere o bordo nos patamares e trechos normais; se o Civil nao representar (forma do valor, ou taper cortado pela esquina), cria o bordo com geometria fixa igual a da rede e avisa;
- curb returns encostados em trecho alargado usam a distancia real (com alargamento) nas tentativas de alinhamento conectado;
- bordos sao refeitos quando o alargamento muda.

## 2.26.0 - C3DVIARIO v0.4.0 / objetos do Civil (etapa 1: alinhamentos)

- **C3DVIARIOCIVIL** (e C3DVIARIO > CIvil): gera alinhamentos do Civil a partir da rede, no site `VIARIO`:
  - eixo: alinhamento com retas e arcos fixos (`Eixo VIARIO n`, layer `VIARIO-C3D-EIXO`);
  - bordos: alinhamentos offset dinamicos na face do meio-fio, um por trecho entre esquinas (`<eixo> - LD1/LE1...`, layer `VIARIO-C3D-BORDO`); anel de rotatoria quebrado na estaca zero quando preciso;
  - curb returns: tenta alinhamento conectado do Civil (pais = bordos ou eixos com offset) e confere a geometria; se nao conferir, cria alinhamento tipo CurbReturn com o arco fixo (layer `VIARIO-C3D-CR`). O console informa quantos ficaram de cada tipo e por que;
  - [Remover] apaga tudo o que foi gerado no Civil (a rede em polilinhas continua);
- atualizacao automatica: depois de gerados, os alinhamentos acompanham a rede a cada edicao. Eixo alterado tem as entidades refeitas no proprio alinhamento (mesmo objeto, perfis continuam ligados); trechos de bordo e curb returns sao mantidos quando nao mudaram e refeitos quando mudaram;
- objetos identificados por XData `C3DVIARIO`/`CIVIL`; nomes podem ser trocados no Civil;
- planejador puro (`ViarioCivilPlan`) testado fora do Civil (cruz, T, L, Y, curvas, canteiro, rotatoria, quadra fechada, malha, angulo agudo);
- C3DVIARIODIAG passa a listar tambem entidades de alinhamento (linhas/arcos) para a proxima etapa;
- limitacoes desta etapa: alargamentos/baias ainda nao viram regioes de alargamento no offset (o bordo segue a largura nominal); bordos do canteiro central ainda nao sao gerados; trecho de bordo editado a mao e refeito quando o eixo muda;
- compilacao e teste no Civil 3D pendentes (checado contra stubs com as assinaturas do C3DVIARIODIAG).

## 2.25.0 - C3DVIARIO v0.3.0 / modelos de intersecao, alargamentos, gotas, faixas livres, canteiro

- corrige o menu do C3DVIARIO: "Rotatoria" abria o editor de raio porque as opcoes tinham o mesmo atalho ("R"); atalhos unicos em todos os menus (Raio/ROtatoria/REmover, ADicionar/ATribuir/ATUalizar, Editar/eXcluir...);
- **C3DVIARIOMODELOS**: janela (estilo Vehicle Tracking) com 12 modelos parametrizados, secoes principal/secundaria/anel e pre-visualizacao desenhada pelo motor; insercao com ponto e rotacao e preview ao vivo da rede;
- largura variavel no motor: linhas com distancia variavel ao eixo (patamar + taper reto ou suave); as esquinas concordam com a borda real (alargada);
- elementos gravados no eixo e ancorados no no mais proximo: **alargamento** (C3DVIARIOALARGAR), **gota** (C3DVIARIOGOTA), **conversao no canteiro** (C3DVIARIOCONVERSAO), **abertura de canteiro** (C3DVIARIOABERTURA); comprimento arrastavel com preview;
- **faixa livre a direita** (C3DVIARIOLIVRE): meio-fio externo com raio grande e ilha triangular concentrica, raio arrastavel;
- C3DVIARIOELEMREMOVER remove qualquer elemento clicando perto; C3DVIARIO > ELementos reune os comandos;
- novo layer `VIARIO-ILHA` (cor 6);
- compilacao e teste no Civil 3D pendentes (janela WPF checada so contra stubs).

## 2.24.0 - C3DVIARIO v0.2.0 / secao completa, canteiro, rotatoria, raios ao vivo

- "perfil" vira **secao**: pista, canteiro central, sarjeta, meio-fio e calcada, alem do raio de esquina (medido na face do meio-fio, demais linhas concentricas). Perfis da v0.1 sao lidos como secoes sem sarjeta/meio-fio;
- uma linha por elemento, cada uma no seu layer e cor: `VIARIO-PISTA` (7), `VIARIO-MF-FACE` (4), `VIARIO-MF-COSTAS` (3), `VIARIO-ALINHAMENTO` (8), `VIARIO-CANTEIRO` (30); componente com largura 0 nao gera linha;
- canteiro central: ilhas entre os nos, cortadas antes da pista transversal (recuo configuravel, padrao 1 m) com nariz semicircular;
- eixos fechados (circulo e polilinha fechada) no motor; opcao **Rotatoria** cria o anel pelo centro e raio da ilha central; os ramos encostados formam as entradas sozinhos;
- **C3DVIARIORAIO**: raio de uma esquina (clique perto), de todas as esquinas de uma ilha (clique dentro) ou de um eixo, arrastando o mouse (distancia = raio) ou digitando, com a rede recalculada ao vivo; [Padrao] volta ao raio da secao; Limpar apaga os especificos. Prioridade: esquina > eixo > secao;
- C3DVIARIOEIXO: opcao [Arco/Linha] para trechos em arco tangente;
- **Soltar**: linhas geradas viram polilinhas comuns e o plugin nao as recria (Soltar > Restaurar desfaz);
- linhas geradas fora do layer do seu elemento sao refeitas no layer certo;
- compilacao e teste no Civil 3D pendentes.

## 2.23.0 - C3DVIARIO v0.1.0 / rede viaria (etapa 1)

- novo modulo `Modules/Viario`: comandos `C3DVIARIOEIXO` (lancar eixo) e `C3DVIARIO` [Eixo/Adicionar/Perfil/Atribuir/Remover/Atualizar/Config];
- perfis de via (pista, calcada de cada lado, raio de esquina) guardados no DWG (`C3D_VIARIO_V1`); perfil padrao "Local" 7 / 2,5 / 6 m;
- eixos identificados por XData `C3DVIARIO` (EIXO + perfil): polilinha com retas e arcos, linha ou arco; copia de eixo ja entra na rede;
- motor 2D proprio (sem AutoCAD): paralelas com juntas, intersecoes reta/arco, deteccao de nos (cruzamento e ponta encostada, tolerancia configuravel), ramos ordenados por angulo, esquinas concavas concordadas com o raio do perfil (alinhamento concentrico), setores maiores que 180 graus em canto vivo, continuacao reta entre eixos, sobra de eixo que passou do outro ignorada, raio reduzido automaticamente quando nao cabe (com aviso), encadeamento em polilinhas (quadras fechadas);
- preview ao lancar o eixo (jig): bordos, alinhamentos e esquinas que vao mudar aparecem a cada movimento do mouse; pontas capturadas no eixo vizinho (distancia configuravel);
- edicao associativa: eventos do DWG marcam a rede como pendente; atualizacao ao fim do comando (ou no Idle para a paleta de propriedades), so cria/apaga as linhas cuja geometria mudou; UNDO/REDO nao disparam atualizacao;
- testado fora do Civil 3D (cruz, T, Y, L, 5 ramos, eixos curvos e em arco, malha, nos proximos, angulos agudos, sobra de eixo); malha 15 x 15 (225 nos) recalculada em ~25 ms;
- compilacao e teste no Civil 3D pendentes.

## 2.22.0 - C3DQUADRORUAS v1.0.0 / quadro de ruas em .xlsx

- novo modulo `Modules/Quadros`: comando `C3DQUADRORUAS` [Adicionar/Listar/Remover/Exportar/Config] para atender ao item "quadro de ruas" (denominacao, dimensoes e coordenadas geograficas DMS);
- ruas guardadas no DWG (`C3D_QUADRO_RUAS_V1`), ligadas aos eixos; a exportacao rele a geometria atual;
- eixo: polilinha, linha, arco, spline, polilinha 3D, feature line ou alinhamento (alinhamento usa as proprias estacas); sentido do estaqueamento escolhido com marcador temporario [Manter/Inverter];
- nome: TEXT/MTEXT selecionado (relido na exportacao) ou digitado;
- largura da pista: cotas selecionadas (somadas, relidas na exportacao, gravadas como formula `=a+b`) ou valor/expressao digitada (ex.: `3.2*2`, gravada como formula);
- estaqueamento automatico pela extensao em planta (intervalo configuravel, padrao 20 m), estaca inicial em `E+m` ou metros;
- coordenadas geograficas de inicio e fim em DD°MM'SS.ss": pela geolocalizacao do desenho; senao, UTM pelo fuso do sistema de coordenadas do Civil 3D; senao, fuso informado (padrao 21S). Conversao UTM->geografica propria (GRS80/SIRGAS 2000), validada contra PROJ: erro maximo 0,18 mm no fuso 21; pontos da planilha modelo reproduzidos exatamente;
- .xlsx gerado sem dependencias externas (`StreetTableXlsx`), no layout da planilha modelo (colunas D..Q, mesclagens, bordas, formulas de extensao pelas estacas e area = largura x extensao), com linha de TOTAL e bloco de assinatura do responsavel tecnico opcionais, pagina A4 paisagem ajustada a largura;
- hemisferio exibido por formato de texto (`"S"@`, `"W"@`); no modelo original o formato `"S"General` nao aparecia em celulas de texto;
- compilacao e teste no Civil 3D pendentes.

## 2.21.0 - C3DSOLIDARRAY v1.3.0 / C3DSOLIDLIGAR v1.4.0 / conjuntos agrupados

- cada conjunto vira um GROUP nativo do AutoCAD: `C3DARRAY_xxxxxxxx` (array) e `C3DLIGAR_xxxxxxxx` (estais), com descricao (comando, material, diametro, quantidade);
- grupo e nao bloco: cada solido continua sendo um objeto proprio (property sets, tooltip, atualizacao no proprio objeto, apagar individual);
- membros sincronizados a cada criacao/edicao/atualizacao (`SaveSet`): apagados e desassociados (C3DSOLIDITEM) saem; recriados entram; grupo desfeito com UNGROUP e recriado na proxima atualizacao;
- grupo selecionavel: com PICKSTYLE ligado um clique seleciona o conjunto; Ctrl+H alterna para selecao individual;
- falha no agrupamento nunca cancela a operacao principal (`SolidSetGroup`);
- conjuntos existentes ganham o grupo na proxima edicao/atualizacao;
- compilacao e teste no Civil 3D pendentes.

## 2.20.0 - C3DOCULTARPLANTA v1.5.0 / sem redesenho do proprio objeto (crash na orbita)

- causa provavel do crash na orbita (nos modos Ocultar e Exato): fora da planta o overrule redesenhava o proprio solido de dentro do callback de desenho dele (`Geometry.Draw(self)`); com a vista mudando a cada quadro, o cache grafico nativo podia entrar em ciclo. Esse redesenho foi eliminado:
  - estilos visuais 3D (qualquer regeneracao diferente de 2D Wireframe): o plugin nao interfere, o solido e desenhado nativamente e a orbita fica tao leve quanto sem o plugin;
  - 2D Wireframe em planta: oculto (Ocultar) ou arestas visiveis (Exato), como antes;
  - 2D Wireframe fora da planta: arestas do solido desenhadas a partir de um cache em memoria (montado no Idle a partir do Brep);
  - insercoes de bloco: conteudo desenhado pelo proprio AutoCAD; o plugin so acrescenta as linhas de planta; os solidos internos se tratam sozinhos (alvo pelo proprio layer ou pela insercao em layer-alvo, via `PlanLayerIndex`);
- a atualizacao automatica e a montagem de caches nunca rodam durante interacao: exige editor ocioso, `CMDACTIVE = 0` e nenhum botao do mouse pressionado (o log mostrava uma atualizacao com Regen no meio da orbita);
- durante o arraste (MOVE/COPY) em 2D Wireframe os solidos-alvo nao aparecem na pre-visualizacao;
- compilacao e teste no Civil 3D pendentes.

## 2.19.0 - C3DOCULTARPLANTA v1.4.0 / correcao de crash na orbita 3D

- corrige fechamento do Civil 3D ao orbitar o modelo com a funcao ligada. O overrule roda dentro do motor grafico nativo, e tres pontos eram frageis nesse cenario:
  - excecoes dentro de SetAttributes/WorldDraw/ViewportDraw podiam escapar para o codigo nativo; agora todo callback e protegido e, em erro, o objeto simplesmente nao e desenhado naquela vista;
  - o filtro lia `entity.Layer`, que abre a tabela de layers do DWG durante o desenho (inseguro nas threads de graficos). Agora usa `LayerId` contra um indice de layers (`PlanLayerIndex`) montado fora da regeneracao e mantido pelos eventos de layer (criar/renomear/apagar) e de abertura/fechamento de desenhos;
  - a trava de recursao do "desenhar normalmente" era por thread; agora e por objeto nativo e vale entre threads;
- linhas da representacao desenhadas como segmentos (`WorldLine`);
- compilacao e teste no Civil 3D pendentes.

## 2.18.0 - C3DOCULTARPLANTA v1.3.0 / correcao de travamento ao trocar layers

- corrige travamento ao trocar o layer de varios solidos com o modo Exato ativo:
  - a regiao incremental era UMA caixa envolvendo todas as alteracoes; com solidos espalhados (ex.: ao longo do corredor) virava o desenho inteiro e recalculava tudo, sem possibilidade de cancelar. Agora cada alteracao tem a propria caixa e so os vizinhos reais entram;
  - a regeneracao da tela nao abre mais o DWG: o overrule le apenas o cache em memoria, carregado no Idle (antes, uma transacao era aberta durante o desenho a cada solido ainda nao lido);
- atualizacao automatica com limite: acima de 300 solidos envolvidos ela e adiada com aviso (pendentes aparecem completos ate `C3DPLANTAATUALIZAR`);
- ESC cancela qualquer calculo (manual ou automatico), com barra de progresso; nada e gravado ao cancelar;
- Idle so atua com o editor ocioso (`IsQuiescent`) e regenera dentro do bloqueio do documento;
- solidos cujo layer sai dos prefixos tem a representacao removida (antes ficava gravada);
- malha com tolerancia proporcional ao tamanho do solido (limita triangulos em lofts/sweeps grandes);
- segmentos longos processados em trechos do tamanho da grade (consultas locais); resultado identico ao anterior no teste de 3000 solidos;
- compilacao e teste no Civil 3D pendentes.

## 2.17.0 - C3DOCULTARPLANTA v1.2.0 / solidos dentro de blocos

- insercoes de bloco (BlockReference) que contem Solid3d/Body, inclusive em blocos aninhados, passam a ser alvos;
- cada insercao tem a propria representacao (mesmo bloco em lugares diferentes tem vizinhos diferentes); os solidos internos entram com a transformacao acumulada da insercao, e as silhuetas sao calculadas ja em WCS;
- filtro: entram todos os solidos do bloco se o layer da insercao casar com os prefixos; senao, so os solidos internos cujo layer casa;
- em planta o bloco desenha as linhas visiveis dos solidos e o restante do conteudo (linhas, textos, atributos) normalmente, com os solidos internos suprimidos; no modo Ocultar, idem sem as linhas;
- mover/copiar/apagar insercoes no model space dispara a atualizacao automatica; editar a definicao do bloco (BEDIT/REFEDIT) pede `C3DPLANTAATUALIZAR`;
- compilacao e teste no Civil 3D pendentes.

## 2.16.0 - C3DOCULTARPLANTA v1.1.0 / modo Exato: linhas ocultas em 2D Wireframe

- novo modo `Exato`: em planta os solidos aparecem so com as arestas visiveis de cima, com remocao de linhas ocultas entre TODOS os solidos-alvo, continuando em 2D Wireframe; como o viewport do layout usa o mesmo desenho, a prancha plota igual;
- motor proprio (`PlanHiddenLineEngine`): Brep -> malha (Mesh2d) -> grade XY de triangulos; candidatas = arestas do Brep + silhuetas da malha (cilindros/curvas); cada segmento e cortado nos cruzamentos com arestas de triangulos e nos atravessamentos de plano, com teste do ponto medio (exato nas transicoes);
- representacao gravada no DWG (`C3D_PLANREP_V1` no NOD, uma Xrecord por handle), sem modificar os solidos; cache em memoria por desenho;
- solidos criados/alterados/apagados ficam pendentes (aparecem completos em planta ate atualizar); com `Auto` ligado, ao ficar ocioso o plugin recalcula os pendentes e os vizinhos da regiao afetada e redesenha;
- prefixo `*` = todos os solidos e bodies;
- `C3DOCULTARPLANTA` ganhou [Modo/Auto/Atualizar]; novo `C3DPLANTAATUALIZAR` (recalculo completo);
- modo Pintor (mascara por cota) avaliado e descartado: a mascara nao tem como acompanhar a cor de fundo da tela e do papel;
- compilacao e teste no Civil 3D pendentes.

## 2.15.0 - C3DOCULTARPLANTA v1.0.0 / solidos so no 3D

- novo modulo `CorridorTools/PlanVisibility`: `DrawableOverrule` para `Solid3d` e `Body` (links extraidos do corredor saem como Body);
- objetos cujo layer comeca com um dos prefixos configurados nao sao desenhados em viewports com camera olhando para baixo (planta, tolerancia ~1 grau) e sao desenhados normalmente em qualquer vista 3D;
- decisao por viewport: planta e 3D lado a lado no model space funcionam ao mesmo tempo; vale tambem para viewports de layout e plotagem;
- nao altera o DWG: sem o plugin (ou em Navisworks/IFC) os solidos aparecem normalmente;
- comando `C3DOCULTARPLANTA` [Ligar/Desligar/Prefixos]; varios prefixos separados por `;`; configuracao salva no registro do usuario (HKCU) e reativada ao carregar o plugin;
- os objetos filtrados deixam de usar o cache grafico do AutoCAD (desenho dependente da vista): em modelos muito grandes a orbita 3D pode ficar mais lenta;
- compilacao e teste no Civil 3D pendentes.

## 2.14.0 - C3DSOLIDARRAY v1.2.0 / atualizar somente solidos existentes

- `C3DSOLIDATUALIZAR` pergunta `[Existentes/Recriar] <Existentes>`;
- Existentes: cada solido restante e reposicionado no proprio objeto. O solido novo e gerado do modelo e assume, via `SwapIdWith`, o handle, o xdata e o dicionario de extensao (tag do array e Property Sets) do antigo; layer, cor, material etc. sao copiados com `SetPropertiesFrom`. Solidos apagados manualmente continuam fora;
- Recriar: comportamento anterior (apaga e recria; apagados voltam);
- se a feature line mudar a quantidade de vertices (rebuild do Corridor), a numeracao dos itens deixa de corresponder e o conjunto e recriado com aviso. A contagem passa a ser gravada no conjunto (`#POINTCOUNT#`); conjuntos antigos sem contagem sao atualizados por indice na primeira vez;
- `C3DSOLIDEDITAR` (offsets gerais) atualiza somente os existentes;
- `C3DSOLIDITEM` (Editar/Resetar/Reassociar) mantem o mesmo objeto em vez de apagar e criar;
- validacao antes de alterar: layer travado cancela a atualizacao do conjunto sem mudancas;
- corrige leitura de conjuntos v1.0 com solido apagado em `EnsureLegacyItemTags`;
- compilacao e teste no Civil 3D pendentes.

## 2.13.0 - C3DSOLIDLIGAR v1.3.0 / tooltip dos estais

- ao passar o cursor sobre um estai, o tooltip do AutoCAD mostra os principais campos do Property Set `C3D_ESTAI`: codigo, material, diametro, area metalica, comprimento, massa, inclinacao e cargas de escoamento/ruptura;
- implementado em `C3DSolidLinkTooltip.cs` via `Editor.PointMonitor`, registrado em todos os documentos abertos/novos a partir do `PluginApplication` (sem novo `IExtensionApplication`);
- leitura por `OpenCloseTransaction`, cache do ultimo estai sob o cursor limpo ao fim de cada comando; falhas sao silenciosas;
- novo comando `C3DSOLIDLIGARTOOLTIP` [Ligar/Desligar] (ligado por padrao a cada sessao);
- compilacao e teste no Civil 3D pendentes.

## 2.12.0 - C3DSOLIDLIGAR v1.2.0 / atualizar somente estais existentes

- `C3DSOLIDLIGARATUALIZAR` pergunta `[Existentes/Recriar] <Existentes>`;
- Existentes: a geometria de cada estai restante e refeita no proprio Solid3d (CreateFrustum substitui o corpo), preservando handle, cor e demais edicoes manuais; estais apagados manualmente nao sao recriados e o resumo informa quantos ficaram fora;
- Recriar: comportamento anterior, apaga e recria todos (os apagados voltam);
- `C3DSOLIDLIGAREDITAR` com o mesmo N atualiza somente os existentes (e aplica o layer escolhido); com N diferente avisa que a numeracao muda e recria o conjunto;
- Property Set `C3D_ESTAI` atualizado no mesmo objeto, mantendo o codigo E01... de cada posicao;
- em ATUALIZAR > Existentes o layer de cada estai nao e alterado (mudancas manuais de layer sao respeitadas);
- compilacao e teste no Civil 3D pendentes.

## 2.11.0 - C3DSOLIDLIGAR v1.1.0 / descontos nas pontas, material, layer e Property Set

- desconto percentual no inicio e no fim de cada linha, separado por linha (Enter na linha 2 repete a linha 1); os N pontos ficam no trecho util restante, incluindo seus extremos;
- material por catalogo (CP190, A416, CA50, ST85, INOX) ou `Outro` com nome, densidade, fyk, fuk e E; valores do catalogo sao nominais de referencia;
- area metalica efetiva por estai em cm2 (Enter/0 = pi.D2/4 do solido); para cordoalhas informe a area nominal real;
- layer proprio (padrao `C3D-ESTAIS`, ciano), criado se nao existir; atualizacao bloqueada com aviso se o layer estiver travado;
- Property Set AEC `C3D_ESTAI` em cada estai: codigo (E01...), material, diametro, area, comprimento, massa linear, massa, densidade, fyk, fuk, E, cargas de escoamento/ruptura, inclinacao, cotas, pontos de ancoragem, descontos e handles das linhas;
- conversao de unidades por INSUNITS (indefinido = metro); resumo com comprimento e massa totais ao final;
- falha de Property Set nao cancela a geometria (mesmo padrao do C3D_PASSAGEM);
- conjuntos e padroes da v1.0.0 continuam legiveis (registro V2 com leitura do V1);
- novo codigo em `C3DSolidLinkMaterials.cs` e `C3DSolidLinkPropertySet.cs`; compilacao e teste no Civil 3D pendentes.

## 2.10.0 - C3DSOLIDLIGAR v1.0.0 / barras tubulares entre duas linhas

- novo comando `C3DSOLIDLIGAR` no modulo `CorridorTools/SolidArray` (classe separada `C3DSolidLinkCommands`; `C3DSolidArrayCommands` nao foi alterado);
- seleciona duas linhas quaisquer: Line, Arc, Polyline, Polyline 2D/3D, Spline, Feature Line ou AutoCorridorFeatureLine; Alignments e demais objetos Civil 3D sao recusados;
- N pontos igualmente espacados pelo comprimento 3D de cada linha, incluindo inicio e fim; ponto i de uma linha liga ao ponto i da outra;
- previa temporaria das ligacoes (Transient Graphics, primeira ligacao em vermelho) com opcao `[Inverter/Aceitar]`; o sentido inicial sugerido evita barras cruzadas;
- um `Solid3d` por barra, cilindro de diametro informado com eixo entre os dois pontos; ligacoes de comprimento nulo sao ignoradas e avisadas;
- Feature Lines: usa a API de Curve somente se ela passar pelos vertices 3D (com cotas); caso contrario usa a polilinha 3D dos vertices;
- conjunto persistido no DWG (`C3D_SOLID_LIGAR_V1`) com handles das linhas, N, diametro e sentido; ultimos N/diametro viram padrao do desenho;
- `C3DSOLIDLIGAREDITAR` (N, diametro, sentido), `C3DSOLIDLIGARATUALIZAR` (selecao ou Todos) e `C3DSOLIDLIGARHELP`;
- cadastrado em `CommandNames`, `CommandRegistration`, `CommandCatalog`, `PluginVersions` e Ribbon (icone `LG`);
- compilacao e teste no Civil 3D 2026.2 pendentes.

## 2.9.6 - CORRSPLIT v1.6.0 / selecao grafica de regiao ao estilo Civil 3D

- Seletor de regioes refeito: usa geometria de AppliedAssembly.Points e os limites de offset por estaca, sem a tolerancia arbitraria de 35 unidades ao eixo.
- Contorno azul temporario da regiao sob o cursor com tooltip do nome e baseline durante a selecao no DWG.
- Clique dentro da faixa da regiao marca/desmarca e devolve o foco a janela; ESC cancela a escolha atual.
- Clique na linha da tabela realca visualmente o contorno; duplo clique marca/desmarca.
- As regioes marcadas ficam realcadas por TransientManager ate fechar a janela, sem criar polylines permanentes.
- Regioes sem secoes calculadas devem ser selecionadas na tabela; em sobreposicoes usa a menor area geometrica.
- Motor CORRSPLIT v1.5, comprovado pelo usuario em Copiar e Transferir, nao foi modificado. MFREBAIXO tambem nao foi alterado.
- Nota: a silhueta e calculada pelas secoes amostradas, nao a selecao nativa privada do Civil 3D. Compilacao e teste da nova interface pendentes.

## 2.9.5 - CORRSPLIT v1.5.0 / estacas adicionais apos Rebuild

- Corrige erro de verificacao "Estacas adicionais divergiram" na regiao TRECHO - _CURB - 210: agora frequencias e estacas adicionais sao verificadas separadamente.
- Em vez de definir AdditionalAppliedAssemblies durante criacao da regiao, restaura usando ClearAdditionalStations + AddStation apos o primeiro Rebuild.
- Valida sem depender da ordem das estacas, mantendo estacas e descricoes (comparacao de estacas com tolerancia 1e-6).
- Se o Rebuild apos targets alterar a lista, tenta uma restauracao e rebuild adicionais, com no maximo uma tentativa.
- Divergencias persistentes ainda bloqueiam a transferencia, mas mensagem passa a listar contagem, estacas e descricoes de origem/destino.
- MFREBAIXO nao alterado. Teste local e compilacao Autodesk ainda pendentes.

## 2.9.4 - CORRSPLIT v1.4.0 / checar tipo do target em UseSameSideTarget

- O erro em PAV_ESQ / Outside Elevation (Elevation, 2 TargetIds) mostrou que UseSameSideTarget exige nao so >=2 IDs, mas tambem exclusivamente o TargetType Offset; OffsetPipe tambem e rejeitado.
- Novo predicado CanReadSameSideTarget protege todos os GET/SET de UseSameSideTarget (CopyTargets e verificacoes imediata/pos-rebuild), exigindo Offset nos dois lados e >=2 TargetIds em ambos.
- Continuam sendo copiados os TargetIds de Elevation e demais tipos, sem consultar UseSameSideTarget.
- MFREBAIXO nao foi modificado. Compilacao e ensaio com Civil 3D pendentes.

## 2.9.3 - CORRSPLIT v1.3.0 / corrigir getter UseSameSideTarget com 1 ID

- O stack trace no parâmetro 'PAV_DIR / Lane Width' revelou que a API Autodesk valida TargetIds.Count >= 2 também no **getter** UseSameSideTarget;
- CopyTargets não lê nem grava UseSameSideTarget com menos de 2 IDs no parâmetro de origem ou destino;
- corrigidas as comparações após SetTargets e no VerifyTargets depois do Rebuild, que também invocavam o getter sem checar a quantidade;
- TargetToOption também passa a conferir a contagem >= 2 nas duas coleções antes de ler;
- preserva TargetIds de parâmetros com apenas 1 ID (um target horizontal e um vertical são parâmetros independentes);
- sem alterações no MFREBAIXO; compilação e ensaio no Civil 3D 2026.2 pendentes.

## 2.9.2 - CORRSPLIT v1.2.0 / targets por parametro e validacao por etapas

- 0/1 TargetId tratado por parametro de subassembly (horizontal e vertical sao parametros distintos);
- targets aplicados somente depois da criacao de todas as baselines e regioes do destino;
- rebuild inicial sem targets, aplicacao dos mapeamentos e rebuild final antes de remover qualquer regiao de origem;
- evita chamadas desnecessarias a TargetToOption e SetTargets para parametros sem alteracoes;
- ao falhar, informa baseline/region, subassembly, nome e tipo de parametro, numero de IDs e etapa exata com stack trace;
- selecao grafica e highlighing ainda carecem de aperfeicoamento; prioridade desta revisao e validacao do motor de copia.
- requer recompilar e reiniciar Civil 3D para carregar a DLL atualizada e fazer primeiro teste no modo Copiar em copia do DWG.

## 2.9.1 - CORRSPLIT v1.1.0 / TargetIds e interface semelhante a Corridor Properties

- corrige atribuicao de TargetToOption quando TargetIds.Count < 2, prevenindo InvalidOperationException;
- acrescenta janela hierarquica de baselines/regioes com colunas de eixo horizontal/vertical, assembly, estacas e resumo de targets;
- selecao por regiao, baseline, todas, inverter, expandir/recolher, inclusive selecao pela proximidade de um clique no desenho;
- pictograma CORRSPLIT e estilo de icones CAD na Ribbon, preservando estrutura e comandos anteriores;
- CORRSPLIT compilacao e ensaio no Civil 3D ainda pendentes.

## 2.9.0 - CORRSPLIT v1.0.0 (primeira versao para testes)

- novo comando CORRSPLIT para copiar ou transferir regioes selecionadas de Corridor entre corredores no mesmo DWG;
- baselines necessarias criadas conforme origem (Alignment/Profile e Feature Line);
- recriacao de Assembly, frequencias, estacas adicionais, targets e transitions compativeis;
- interface visual com selecao multipla, modo copiar e modo transferir;
- protecao para transitions que cruzam regioes e para overrides e offset baselines;
- copia e exclusao, quando solicitada, na mesma transacao, apos validacoes e rebuild do destino;
- Corridor Surfaces e outras configuracoes avancadas nao sao clonadas nesta primeira versao;
- MFREBAIXO mantido integralmente sem alteracoes de codigo; sua versao declarada nao foi alterada.
- exige build e testes em ambiente com Civil 3D 2026.2 antes do uso em producao.

# Changelog

## 2.8.0 - PASSAGEM v1.1.0 / duas vias + canteiro + Property Set

- PASSAGEM passa de 2 para 4 Feature Lines: FL1 externa VIA 1, FL2 interna VIA 1, FL3 interna VIA 2 e FL4 externa VIA 2;
- gera VIA 1 e VIA 2 com rampas veiculares, ligadas por um trecho sobre o canteiro sem rampas;
- o conector central inicia depois das extensoes internas configuradas;
- resultado final e um unico `Solid3d`, obtido por lofts + `BooleanOperation(BoolUnite)`;
- base usa as cotas locais das quatro Feature Lines e topo = base + H;
- H passa a ser manual como regra principal e fica persistido por passagem;
- Property Set AEC `C3D_PASSAGEM` criado/anexado ao Solid3d final;
- Property Set registra ID, versao, H, plato, rampa, extensao, handles FL1-FL4, cotas FL1-FL4 no CG e larguras VIA1/CANTEIRO/VIA2 no CG;
- `PASSAGEMEDITAR`, `PASSAGEMGRUPO` e `PASSAGEMATUALIZAR` atualizam a geometria e o Property Set;
- registros antigos de PASSAGEM com apenas duas Feature Lines continuam legiveis, mas precisam ser recriados para usar a geometria v1.1.0.

## 2.7.0 - passagem semi-elevada parametrizada

- adiciona o modulo `CorridorTools/RaisedCrossing` v1.0.0;
- novo `PASSAGEM`: Solid3d entre duas Feature Lines, com `Meio/Inicio/Fim`, comprimento por clique ou extensao digitada e acrescimo lateral nos dois lados;
- topo usa os Z reais das Feature Lines; fundo permanece paralelo ao topo e H abaixo em vertical;
- loft longitudinal amostrado para acompanhar curvas, com fallbacks internos;
- leitura automatica de `DIST_P4_P1_Y` em `Subassembly.MF` na AppliedAssembly mais proxima da estaca do CG;
- resolucao de Corridor/Baseline por identidade da AutoCorridorFeatureLine e proximidade, com escolha pelo usuario quando ambiguo;
- fallback para altura manual quando nao houver contexto de Corridor/Subassembly utilizavel;
- persistencia no DWG para edicao e atualizacao futuras;
- comandos `PASSAGEMEDITAR`, `PASSAGEMGRUPO`, `PASSAGEMATUALIZAR`, `PASSAGEMCFG` e `PASSAGEMHELP`;
- modulo integrado ao `CommandNames`, `CommandCatalog`, banner, C3DHELP e Ribbon `C3D Tools`;
- versao exibida do MFREBAIXO sincronizada com o codigo atual: v1.1.3.

## 2.6.1 - correção de namespaces WPF/WinForms

- Corrige CS0104 em `RibbonIconFactory.cs` para `Color`, `Point`, `FlowDirection`, `FontFamily` e `Brushes`.
- A Ribbon passa a usar aliases WPF explícitos, mantendo WinForms e WPF no mesmo projeto sem colisões.
- Remove `FrameworkReference` explícito para `Microsoft.WindowsDesktop.App`, que era redundante com `UseWPF`/`UseWindowsForms` e gerava `NETSDK1086`.
- Reforça o validador para alertar sobre tipos WPF potencialmente ambíguos em futuras alterações da Ribbon.

# CHANGELOG

## 2.6.0 - Ribbon C3D Tools

- criada a aba `C3D Tools` automaticamente apos `NETLOAD`;
- Ribbon gerada diretamente de `CommandCatalog`, sem duplicar lista de comandos;
- agrupamento por modulo, com primeiro comando em destaque;
- tooltips simples e expandidos com titulo, descricao, comando, grupo, modulo e versao;
- icones gerados em memoria, sem arquivos externos;
- comandos `C3DRIBBON` e `C3DRIBBONRESET`;
- `AdWindows.dll` adicionada como referencia Autodesk com `Private=False`;
- WPF habilitado no projeto para a camada de UI;
- infraestrutura pronta para trocar os icones por recursos proprios e para receber futuras PaletteSet/janelas WPF.

## 2.5.1 - correção estrutural de namespace

- Renomeado o agrupamento interno `Modules.Corridor` para `Modules.CorridorTools`.
- Elimina a colisão entre o namespace do projeto e o tipo `Autodesk.Civil.DatabaseServices.Corridor`.
- QTO passa a usar alias explícito `CivilCorridor` nos pontos em que recebe o tipo Corridor.
- Validador reforçado para impedir namespace de módulo chamado `Corridor` e detectar colisões críticas semelhantes.
- Nenhum nome de comando do Civil 3D foi alterado.
- Nenhuma lógica funcional de QTO, MFREBAIXO ou C3DSOLIDARRAY foi alterada.

# Changelog

## 2.5.0 - reorganização estrutural

- raiz do projeto reduzida para `C3DPlugin/`;
- removidos do pacote `.vs`, `bin`, `obj` e históricos soltos;
- saída de compilação fixada em `NETLOAD\Civil3D2026Plugin.dll`;
- solução simplificada para `x64`;
- módulos reorganizados em `Modules/Drenagem`, `Modules/Corridor`, `Modules/QTO`, `Modules/FeatureLines`, `Modules/Surfaces` e `Modules/Geometry`;
- namespaces internos antigos (`ClassLibrary2`, `Civil3DTools`, etc.) normalizados;
- um único `IExtensionApplication` em `Infrastructure/PluginApplication.cs`;
- registro das classes de comandos centralizado em `CommandRegistration.cs`;
- nomes públicos dos comandos centralizados em `CommandNames.cs`;
- versões exibidas centralizadas em `PluginVersions.cs`;
- árvore de comandos centralizada em `CommandCatalog.cs` e exibida no `NETLOAD`;
- banner passa a mostrar o caminho exato da DLL carregada;
- criado `C3DHELP` para repetir a árvore de comandos;
- catálogo preparado para servir de fonte à futura Ribbon/GUI;
- aliases globais `AcadDb` e `CivilDb` adicionados como padrão para novos módulos;
- `FLDESCARREGAR` deixou de afirmar incorretamente que descarrega uma DLL .NET;
- adicionados scripts de build, limpeza e validação estrutural.

Nenhuma regra funcional dos módulos DRENEXCEL, DRENNUM, QTO, MFREBAIXO ou C3DSOLIDARRAY foi intencionalmente alterada nesta reorganização.
