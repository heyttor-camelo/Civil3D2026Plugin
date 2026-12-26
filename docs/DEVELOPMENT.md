# Padrao de desenvolvimento do Civil3D2026Plugin

## 1. Regra de namespaces Autodesk

O problema recorrente de `DBObject`, `Entity`, `Erase`, `IsErased` etc. nasce quando um arquivo importa simultaneamente:

```csharp
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.DatabaseServices;
```

e depois usa nomes ambiguos sem qualificacao.

Para **todo codigo novo**, use os aliases globais ja definidos:

```csharp
AcadDb.DBObject
AcadDb.Entity
AcadDb.Solid3d
CivilDb.FeatureLine
CivilDb.Corridor
```

Ou crie aliases especificos no proprio arquivo:

```csharp
using AutoCorridorFeatureLine = Autodesk.Civil.DatabaseServices.AutoCorridorFeatureLine;
using CivilCorridor = Autodesk.Civil.DatabaseServices.Corridor;
```

**Nao adicione um segundo `IExtensionApplication`.** Existe apenas um: `Infrastructure/PluginApplication.cs`.

## 2. Como adicionar um comando

1. Coloque a classe no diretorio correto em `Modules/<Categoria>/...`.
2. Adicione o nome publico em `Infrastructure/CommandNames.cs`.
3. No `[CommandMethod]`, use a constante, nunca uma string literal.
4. Se for uma nova classe de comandos, registre-a uma vez em `Infrastructure/CommandRegistration.cs`.
5. Adicione o comando/modulo em `Infrastructure/CommandCatalog.cs`.
6. Se o modulo tiver versao propria, adicione/atualize em `Infrastructure/PluginVersions.cs`.
7. Defina `ShowInRibbon: false` somente se o comando for tecnico/interno e nao deva aparecer na aba.
8. Execute `tools/ValidateProject.ps1`.
9. Recompile e faca `NETLOAD` da DLL em `NETLOAD\Civil3D2026Plugin.dll`.

Exemplo:

```csharp
[CommandMethod(C3DCommands.Corridor.SolidArray, CommandFlags.Modal)]
public void CriarArray()
{
    // ...
}
```

## 3. Renomear um comando

Altere a constante correspondente em:

```text
Infrastructure/CommandNames.cs
```

Os `CommandMethod`, a arvore do plugin e a Ribbon consomem essas constantes.

Evite escrever o nome do comando diretamente em novos textos de ajuda; use tambem `C3DCommands...`.

## 4. Banner e arvore no NETLOAD

A inicializacao e centralizada em `PluginApplication`.

O banner usa `CommandCatalog`, portanto modulos/comandos devem ser cadastrados nele.

O banner sempre imprime o caminho real de `Assembly.GetExecutingAssembly().Location`, permitindo conferir qual DLL esta realmente carregada.

## 5. Ribbon / interface grafica

A aba atual se chama:

```text
C3D Tools
```

Ela e gerada em runtime por:

```text
UI/Ribbon/RibbonUiManager.cs
```

e consome diretamente `CommandCatalog`.

Regras:

- nao manter uma segunda lista de comandos dentro da UI;
- `Category`/`ModuleDefinition` definem agrupamento;
- `CommandDefinition.Name` e o comando enviado ao AutoCAD;
- `Title` e o texto do botao;
- `Description` alimenta tooltip e tooltip expandido;
- `ShowInRibbon` controla se o item aparece;
- o primeiro comando visivel de cada modulo e botao grande;
- os demais sao botoes padrao;
- os icones atuais sao gerados por `RibbonIconFactory`.

Comandos de manutencao:

```text
C3DRIBBON
C3DRIBBONRESET
```

Uma futura PaletteSet, janela WPF ou outra GUI deve consumir o mesmo `CommandCatalog`.

## 6. Build

Configuracao oficial atual:

```text
TargetFramework: net8.0-windows OU net10.0-windows (escolhido pelo csproj, ver abaixo)
Platform: x64
Civil 3D: 2026.2
UI: WPF habilitado
```

**Alvo .NET (desde 2.61.1).** As atualizacoes do Civil 3D 2026 a partir do build 25.1.179 rodam
em .NET 10 e suas DLLs exigem `System.Runtime 10`: compilar para net8 contra elas da CS1705. O
csproj le `acdbmgd.runtimeconfig.json` da pasta de referencia (`AcadDir`, padrao
`C:\Program Files\Autodesk\AutoCAD 2026`) e escolhe `net10.0-windows` ou `net8.0-windows` sozinho,
tanto no Visual Studio quanto no `dotnet build`. Regras:

- Uma DLL **net8** (compilada contra DLLs .NET 8) carrega em qualquer Civil 3D 2026; uma **net10**
  so nas instalacoes .NET 10. A Release publicada no GitHub e sempre net8.
- Para gerar a net8 numa maquina cujo Civil 3D e .NET 10, aponte para uma copia .NET 8 das DLLs da
  Autodesk (nao versionada):
  `dotnet build -c Release -p:AcadDir=C:\Users\urgor\source\repos\heyttor-camelo\DeviceModeler\refs\acad2026`
- No .NET 10 o WinForms voltou a ter `System.Windows.Forms.MenuItem`; em codigo que usa o menu de
  contexto do AutoCAD, fixe `using MenuItem = Autodesk.AutoCAD.Windows.MenuItem;` (ver HydroContextMenu).

A saida e fixa:

```text
NETLOAD\Civil3D2026Plugin.dll
```

As DLLs Autodesk continuam com `Private=False` e nao sao copiadas para a saida.

A Ribbon usa `AdWindows.dll`, tambem com `Private=False`.

## 7. Regra de namespaces de modulos

Nao use como segmento de namespace interno nomes de tipos centrais do AutoCAD/Civil 3D.

**Errado:**

```csharp
namespace Civil3D2026Plugin.Modules.Corridor;
```

Isso pode sombrear `Autodesk.Civil.DatabaseServices.Corridor` em namespaces irmaos.

**Correto:**

```csharp
namespace Civil3D2026Plugin.Modules.CorridorTools;
```

Para tipos Autodesk sujeitos a colisao, prefira alias explicito:

```csharp
using CivilCorridor = Autodesk.Civil.DatabaseServices.Corridor;
using AcadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
```

O script `tools/ValidateProject.ps1` bloqueia segmentos de modulo reservados e avisa quando um arquivo importa simultaneamente os dois `DatabaseServices` de forma ampla.

## 7.1 Ler o desenho no meio de uma gravacao

Funcao que recebe so o `Database` e le registros, layers ou entidades nao abre `StartOpenCloseTransaction` por conta propria se puder ser chamada de dentro de outra transacao: ao sair sem `Commit`, ela cancela, sem erro nem aviso, o que a transacao de fora ja mudou nos objetos lidos (registro novo no dicionario sumia: Viario 2.226.0, `SaveRelevo`). Use `Infrastructure/LeituraCurta.cs`, que le pela transacao aberta quando ha uma:

```csharp
using LeituraCurta leitura = new(db);
AcadDb.Transaction tr = leitura.Tr;
```

O defeito so aparece com a gravacao de Undo ligada, como num desenho aberto: teste feito num `Database` a parte passa por engano, a nao ser com `DisableUndoRecording(false)`. Teste de como cada jeito de ler se comporta: `tests/viario/civil/Transacoes.cs` (`ZZTRANSACOES`).

## 7.2 Clique que so escolhe o que esta debaixo do cursor

`GetPoint` e `AcquirePoint` devolvem o ponto do Object Snap, nao o do cursor. Com ele ligado, o cursor em cima de
um arco vira o ponto de Object Snap mais proximo (o meio ou a ponta do arco, ou o centro dele; medido na tela, a 10 m do
clique): o comando nao acha a via ou pega outra. Quando o clique
so escolhe (uma via, uma curva, um meio-fio, uma ilha), use `SemOsnap.GetPoint` e `SemOsnap.Drag`
(`Infrastructure/SemOsnap.cs`), que desligam o Object Snap enquanto a resposta nao vem. Quando o ponto e a resposta (onde
comeca um eixo, onde fica um ponto), use os do Editor. Sem tela isto nao aparece: ponto digitado nao passa pelo Object Snap.

## 7.3 Desenho durante o arraste (jig): preenchimento sai a 50%

Dentro do `WorldDraw` de um jig o AutoCAD mostra a 50% tudo que e preenchimento: `Polygon` com `FillType.FillAlways`,
polilinha com largura (texto TrueType tambem e preenchimento, mas nao foi medido). O desenho aparece por tras, e uma caixa clara em fundo escuro
vira cinza. As linhas e o texto de traco (SHX) saem inteiros, e o que e desenhado depois tapa o que veio antes. Medido pela
cor dos pixels num Civil 3D 2026 com janela (26/12/2026), em 2D Wireframe. Para marca, caixa e rotulo que tem de tapar o
desenho, use `Tela` (`Modules/Viario/ViarioPontosCommands.cs`): ela pinta a area com linhas coladas, mede a caixa pelo texto
(`TextStyle.ExtentsBox`, nao pelo numero de letras) e fixa Linetype continuo e Lineweight fino, que no jig vem do desenho.
Sem tela isto nao aparece: o roteiro `ZZARRASTE` confere lendo os pixels (`RotuloNaTela`).

## 7.4 Surface: contorno so entra com triangulo dentro dele (Event Viewer)

O Civil avalia a definicao inteira de uma Surface a cada operacao acrescentada (`AddVertices`, `AddBoundaries`,
`AddFrom3DFaces`): depois de cada uma `IsOutOfDate` e falso. `Operations.Remove`, `MoveToTop` e `MoveToBottom` so a deixam
atrasada, ate o `Rebuild()`. Um contorno avaliado sem triangulo nenhum dentro dele faz o Civil registrar
`No triangles are enclosed by boundary N` no Event Viewer e abrir o Panorama por cima do desenho, tambem na volta do `U`.
A API nao le os eventos e sem tela nada aparece: da 2.227.0 a 2.229.2 a Surface da rede fazia isso a cada mudanca e os
testes sem tela passavam.

Por isso `ViarioCivilSurface.Lancar` troca as operacoes numa ordem em que todo contorno, em qualquer passo, tem antes dele
um dado com triangulo dentro: o apoio provisorio (um triangulo pequeno por contorno, `SuperficieDaRede.Sementes`), os
contornos, os pontos, os pontos para a frente e so entao o apoio sai. Custa o mesmo que lancar os contornos sobre a
Surface vazia e bem menos que lanca-los sobre a malha cheia (ai o Civil recorta a malha a cada contorno).

Ao mexer nessa ordem: `ZZSONDAPASSOS` (sem tela) da o tempo, o `IsOutOfDate` e os triangulos depois de cada passo;
`ZZSONDAEVENTOS` (com tela) marca cada passo no Event Viewer e fotografa o Panorama; e o `ZZARRASTE` reprova se o
Panorama abrir durante o roteiro. Medido num Civil 3D 2026 com janela em 26/12/2026.

## 7.5 Ler `Alignment.SuperelevationCurves` fora de uma gravacao deixa um passo no Undo

A primeira leitura de `Alignment.SuperelevationCurves` de cada alinhamento pela API .NET faz o Civil travar o desenho por
conta propria, no construtor de `SuperelevationCurveCollection` (aparece como `DocumentLockModeChanged` sem comando), e
deixa um passo a mais no Undo: o `U` seguinte nao desfaz nada que se veja. Vale para qualquer alinhamento, com curvas ou
sem (os 26 do desenho de teste), e so na primeira leitura de cada um. Feita com o documento ja travado pela gravacao do
plugin, ela nao cria passo a parte. Ja uma trava vazia (`LockDocument` sem gravar nada) nao conta como passo.

Por isso essas curvas so sao lidas dentro de uma gravacao do plugin ou de um comando (`ViarioCivilSuper` e chamado so por
`ViarioCivil.Sync` e pelo `Conferir`), nunca no Idle, em servico de fundo ou em resposta a um evento do painel. Nos testes
com tela, o `ZZARRASTE` le todas no ABRIR, antes da primeira mudanca, e escreve quem pediu cada trava de fora de comando
(a pilha .NET): foi assim que se viu que os dois `U` da primeira mudanca vinham da conferencia do proprio teste. Medido
num Civil 3D 2026 com janela em 26/12/2026.

## 8. Padrao de interface: o painel do Viario

Decisao do David (out/2026): **o painel da rede viaria (`C3DVIARIO`, `Modules/Viario/ViarioPanel.cs` + `ViarioIcons.cs`) e o padrao para todos os plugins/modulos novos** - icones, estruturacao do modulo, monitor (vista grafica), painel e menus. Antes de criar uma tela nova, abrir esses dois arquivos e seguir o mesmo molde; nao inventar outro layout. (Explorador de layouts, MFREBAIXO e Visualizador de secao ja seguem a mesma estrutura de janela.)

### Estrutura do modulo
- Uma janela WPF **nao modal** por modulo (`SW.Window`, instancia unica, `ShowPanel(categoria?)` com `AcApp.ShowModelessWindow`), aberta por um comando de painel (`C3D<MODULO>`) e por atalhos que abrem direto numa categoria.
- Comandos de linha de comando continuam existindo para o que pede clique no desenho; o painel manda o comando (`SendStringToExecute`) em vez de duplicar a logica.
- Dados do modulo no proprio DWG (NOD/XData), configuracoes do usuario no arquivo de configuracao do modulo; nada depende de arquivo externo para funcionar.
- Logica (calculo, leitura do desenho) separada da tela: a tela so le, mostra e chama.

### Layout da janela (de cima para baixo)
1. **Barra de categorias**: botoes com icone e contagem entre parenteses (aviso em destaque quando ha atencao); a categoria escolhida fica marcada.
2. **Barra de comandos**: botoes so com icone (20 px), agrupados por assunto com separadores verticais; tooltip rico (titulo, desenho grande do icone, descricao, passos numerados e o nome do comando). Botoes com opcoes abrem **menu suspenso** (ContextMenu no tema). A direita, "Localizar:" filtra a lista.
3. **Monitor (vista grafica)**: Canvas proprio com fundo escuro (`GraphicBack`), roda = zoom, arrastar = pan, duplo clique = zoom no desenho; barra embaixo com informacao do que esta sob o cursor/coordenadas e o menu **"Textos ▾"** para ligar/desligar cada texto da vista. A vista reage a selecao da lista e vice-versa.
4. **GridSplitter** entre o monitor e a parte de baixo.
5. **Lista** (ListView/GridView): coluna de aviso, icone + primeira coluna, numeros a direita em fonte mono; caixas de marcacao para agir em lote (Shift/Ctrl, espaco); filtro por coluna no cabecalho; botao direito com as acoes do item.
6. **Abas** do item selecionado: "Propriedades" (campos editaveis + botoes de acao) sempre; abas de contexto conforme o tipo do item; aba de recomendacoes/avisos com fonte (normas) quando houver.
7. **Barra de status** com o resumo e o ultimo resultado.

### Icones (estilo do Viario)
- Pictogramas vetoriais desenhados em codigo (`ViarioIcons`: grade **32x32**, partes com traco/preenchimento), sem arquivos externos.
- Usados no tamanho pequeno (18-20 px na barra/categorias/lista), grande no tooltip (96 px) e na Ribbon.
- **Cores com significado**, sempre as mesmas: branco = estrutura/geometria principal; ciano = bordo/linha de referencia; verde = meio-fio/elemento construido; vermelho tracejado = eixo; amarelo = destaque/acao; laranja e magenta para elementos secundarios; vermelho para remover/erro.
- Tracos 1,2 a 1,8 na grade 32, pontas e juncoes arredondadas; nada de letras no lugar do desenho.
- Visual de software de engenharia (como os do AutoCAD), nunca de app de celular: **sem placas arredondadas na Ribbon** (decisao de out/2026; na Ribbon o desenho vai direto no fundo, cores pelo tema do AutoCAD).

### Menus e estilos
- Tema claro/escuro (`ToolTheme`), com estilos proprios para ContextMenu, MenuItem (submenu e marca) e Separator, para ficarem legiveis nos dois temas (ver `AddStyles` do ViarioPanel e `UI/Common/ToolStyles.cs`).
- Textos curtos nos botoes, explicacao no tooltip; termos do AutoCAD/Civil em ingles quando o usuario usa assim (alignment, profile view, band set, Layer state, VP overrides, Page setup, Title block, North arrow, Plot style...); "elevacao" para altura de ponto, "cota" so para dimensao.
- **Sem paragrafo de explicacao nas abas** (pedido de 18/12/2026): rotulos e campos so; a explicacao vai para o botao **"?"** do painel (ao lado de "Localizar", e F1), que mostra os comandos da categoria e as notas da aba aberta (no Explorador de layouts: `Nota(...)` em vez de `Label(...)`). Nomes sem parenteses explicativos e sem contagem no texto do botao.
- **Esc nunca fecha janela** (painel ou dialogo): sem `PreviewKeyDown` fechando no Escape, sem `IsCancel = true` em WPF e sem `CancelButton` em WinForms. Fecha so pelo X ou por um botao.
- Operacoes longas com a janela de progresso comum (`Progresso`/`ProgressoJanela`) e tudo registrado no log comum (`PluginLog`, Ctrl+Shift+L).

## 8.1 Padrao de janelas de dialogo (opcoes de um comando)

Vale para toda janela que um comando abre para o usuario escolher algo e confirmar (nao para os paineis,
que seguem o §8). Pedido do Heyvid em 18/12/2026. Modelos: `Modules/Utilitarios/LayerCopyWindow.cs`
(correspondencia de xrefs) e `Modules/FeatureLines/FeatureLineWeedDialog.cs`.

1. **Windows Forms, aparencia nativa do Windows.** Janela clara, fonte Segoe UI 9, botoes e caixas com
   `FlatStyle.System`. Nada de WPF nem do tema do plugin: o tema escuro fica so nos paineis.
2. **Compacta.** Abre do tamanho do conteudo: tudo visivel, nomes inteiros, sem espaco vazio. O tamanho
   inicial e calculado no `Load` (soma das colunas e linhas), limitado a 90% x 80% da tela.
3. **Redimensionavel.** `FormBorderStyle.Sizable`, com tamanho minimo. A coluna ou lista principal estica
   com a janela (`Dock`/`Anchor`, coluna em `Percent`). Barra de rolagem so quando o conteudo nao cabe na tela;
   nunca no tamanho inicial.
4. **Sem texto de explicacao dentro da janela.** A explicacao completa abre no `?` da barra de titulo
   (`HelpButton = true`, `MaximizeBox`/`MinimizeBox = false`, eventos `HelpButtonClicked` e `HelpRequested`
   para o F1). Cada rotulo, coluna e controle tem dica curta ao pousar o cursor (`ToolTip`).
5. **Rotulos curtos e tecnicos.** Uma ou duas palavras, nos termos do AutoCAD/Civil quando existem
   ("VP overrides", "Non-XREF layers", "Linetype", "Title block", "Plot style table"). Texto em portugues,
   termo tecnico do AutoCAD/Civil em ingles (pedido de 18/12/2026). Sem parenteses explicativos, sem
   contagens entre colchetes, sem frases de "debug".
6. **Escolher o que entra = caixa de marcar por linha.** Marcada = o item entra na acao. Desmarcada = a lista
   da linha fica desabilitada mostrando `---`. Nunca uma opcao "Nao copiar"/"Nenhum" dentro da lista.
7. **O plugin sugere, o usuario confere.** Cada linha ja vem preenchida com a melhor sugestao (e a ultima
   escolha e lembrada enquanto o Civil esta aberto); quando ajuda a conferir, uma coluna curta de numero
   ("Comuns: 108 de 217").
8. **Botoes no rodape, a direita.** O da acao diz o efeito ("Copiar", "Aplicar"), nunca "OK" ou "Atualizar";
   depois "Cancelar". Enter = acao (`AcceptButton`). **Esc nao fecha nem cancela** (decisao do Heyvid, 19/12/2026,
   a mesma regra dos paineis): sem `CancelButton`; so o botao Cancelar ou o X. O Cancelar leva
   `DialogResult.Cancel` explicito. Opcoes gerais (caixas de marcar) no rodape, a esquerda.
9. **Titulo = nome do comando na Ribbon/painel**, para o usuario saber onde esta.
10. **Montagem separada da exibicao.** Um metodo `Criar(...)` monta o `Form` sem tocar em nada do AutoCAD e
    `Mostrar(...)` chama `AcApp.ShowModalDialog`. Assim a janela pode ser aberta e fotografada fora do Civil
    (`DrawToBitmap`) antes de entregar: conferir cabecalho inteiro, nada cortado ou sobreposto, sem rolagem,
    com poucos e com muitos itens.
11. Acao em lote continua pedindo confirmacao e tendo como desfazer (CLAUDE.md).
12. **`ListView` com caixas:** ao abrir, o Windows dispara `ItemChecked` com a lista incompleta (linhas nulas). Ignore o
    evento ate o `Shown` da janela e use `it?.Tag` (erro de 19/12/2026, `KeyMapForm._carregando`). Previa interativa em
    WPF pode ficar num `ElementHost` (ver `KeyMapDialogos.cs`). Teste fora do Civil sempre com a janela invisivel.

## 9. Diario entre maquinas

O usuario alterna entre tres maquinas sem o historico da conversa do Claude Code. Ao encerrar uma
sessao (ou um bloco grande de trabalho), acrescente uma entrada em `docs/DIARIO.md`: data, maquina,
o que foi feito (commits, releases), decisoes e pendencias; commit "Diario: <data> <maquina>" e push.
Ao comecar em outra maquina, leia o `docs/DIARIO.md` antes de qualquer coisa.
