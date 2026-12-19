# Diretrizes das janelas e painéis do plugin

Resumo para criar telas novas ou ajustar as antigas. Detalhes de código em `docs/DEVELOPMENT.md`, §8 (painéis) e §8.1 (janelas).

## Qual usar

| | Painel | Janela de diálogo |
|---|---|---|
| Para quê | Trabalhar com o módulo aberto ao lado do desenho | Escolher opções de um comando e confirmar |
| Exemplos | C3DVIARIO, C3DLAYOUT, C3DSECAO | C3DWEEDFEATURES, cópia de layers entre xrefs |
| Tecnologia | WPF | Windows Forms nativo |
| Tema | Escuro ou claro, conforme a preferência | Sempre claro |
| Trava o Civil | Não | Sim |
| Ajuda | Botão "?" ao lado de Localizar, e F1 | "?" na barra de título, e F1 |
| Esc | Não fecha | Não fecha (só Cancelar ou o X) |

O mapa-chave é um caso misto: segue o padrão de diálogo, mas não trava o Civil e tem uma prévia interativa dentro.

## Textos (vale para os dois)

1. Interface em português, com os termos do AutoCAD/Civil em inglês: Layer state, VP overrides, Page setup, Viewport, Linetype, Lineweight, Title block, North arrow, Plot style.
2. Rótulos de uma ou duas palavras, sem parênteses explicativos.
3. Nada de parágrafo de explicação na tela. A explicação vai para o "?", e o detalhe de cada campo vai para a dica ao pousar o cursor.
4. Sem contagens entre colchetes e sem frases de "debug".
5. O botão diz o efeito: "Copiar", "Aplicar nas pranchas", "Reler". Nunca "OK" ou um "Atualizar" ambíguo.
6. "Elevação" é a altura de um ponto. "Cota" é só a dimensão que mede distância.

## Janelas de diálogo

1. Aparência nativa do Windows: clara, fonte Segoe UI 9, botões e caixas do sistema.
2. Abre do tamanho do conteúdo: tudo visível, nomes inteiros, sem espaço vazio.
3. Redimensionável, com tamanho mínimo. A lista principal estica junto com a janela.
4. Barra de rolagem só quando a lista é longa demais para a tela.
5. Escolher o que entra é com uma caixa de marcar por linha. Marcada: entra na ação. Desmarcada: a lista da linha fica desabilitada e mostra `---`. Nunca uma opção "Não copiar" ou "Nenhum" dentro da lista.
6. O plugin já preenche cada linha com a melhor sugestão e lembra a última escolha enquanto o Civil está aberto.
7. Opções gerais no rodapé, à esquerda. Botão da ação e "Cancelar" no rodapé, à direita.
8. Enter executa a ação. Esc não fecha nem cancela: só o botão Cancelar ou o X. Exceção do Enter: em janela com campos numéricos e prévia, Enter só confirma o número digitado.
9. O título é o nome do comando na Ribbon.

## Painéis

De cima para baixo:

1. Barra de categorias, com ícone e nome.
2. Barra de comandos, só com ícones. A dica traz nome, descrição, passos e comando. À direita, Localizar e "?".
3. Vista gráfica de fundo escuro: roda dá zoom, arrastar move, e a seleção acompanha a lista.
4. Lista com filtro por coluna, caixas de marcar para ação em lote e ações no botão direito.
5. Abas do item selecionado, começando por Propriedades.
6. Barra de status com o último resultado.

Ícones com linhas no estilo do AutoCAD, sem placas arredondadas de aplicativo de celular.

## Segurança

1. Ação em lote (várias pranchas, viewports ou peças) pede confirmação dizendo o que vai mudar, e tem como desfazer.
2. Erro numa janela do plugin vai para o log (`C3DLOG`) e mostra um aviso curto.
3. Operação demorada mostra progresso.

## Antes de entregar

- [ ] Abre sem nada cortado ou sobreposto, com poucos e com muitos itens
- [ ] Sem rolagem desnecessária no tamanho inicial
- [ ] "?" e F1 abrem a ajuda
- [ ] Todo campo e botão tem dica
- [ ] Nenhum parágrafo de explicação na tela
- [ ] Termos do AutoCAD/Civil em inglês
- [ ] Enter executa a ação; Esc não fecha
- [ ] Ação em lote confirma e desfaz
