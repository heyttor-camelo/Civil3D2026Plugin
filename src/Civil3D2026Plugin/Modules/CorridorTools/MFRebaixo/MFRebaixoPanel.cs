using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// Explorador dos rebaixos de meio-fio (MFREBAIXOPAINEL), no molde do explorador da rede
/// viaria: categorias com contagem, barra de comandos, vista grafica (planta geral com os
/// rebaixos identificados por codigo/nome ou planta do trecho), lista em colunas e abas de
/// detalhe (propriedades editaveis, nome, secoes, avisos).
/// Segue o tema claro/escuro do painel viario.
/// </summary>
internal sealed partial class MFRebaixoPanel : SW.Window
{
    private static MFRebaixoPanel? _instance;

    private ToolTheme T = ToolTheme.Current;
    private static readonly WM.FontFamily UiFont = new("Arial");
    private static readonly WM.FontFamily MonoFont = new("Consolas");

    // ------------------------------------------------------------------
    // Dados
    // ------------------------------------------------------------------

    private List<RebaixoInfo> _items = new();
    private List<CorridorSummary> _corridors = new();
    private List<RebaixoWarning> _warnings = new();
    private MFRebaixoSettings _settings = MFRebaixoSettingsStore.Load();

    private string _category = "REBAIXOS";
    private string _tab = "Propriedades";
    private RebaixoInfo? _current;
    private CorridorSummary? _currentCorridor;
    private RebaixoModel? _model;
    private List<(AcadDb.ObjectId Corridor, string Name, List<Point3d> Points)> _overview = new();
    // Meios-fios reais dos corredores (faixa borda da pista -> fundo do MF), para a planta geral.
    private List<(AcadDb.ObjectId Corridor, List<(double Station, Point3d Inner, Point3d Outer)> Band)> _curbs = new();

    // Planta de todos os corredores (pista, sarjeta, meio-fio, calcada), como na planta do rebaixo.
    private List<List<ModelSection>> _strips = new();
    private (double MinX, double MinY, double MaxX, double MaxY)? _stripBounds;
    // Rebaixos ja vistos: um rebaixo novo (lancado pelo MFREBAIXO) e selecionado e destacado sozinho.
    private HashSet<string>? _knownSets;

    // Rotulos ja colocados na planta (para nao sobrepor textos).
    private readonly List<SW.Rect> _labelRects = new();

    private SW.Point _downPlan;
    private string Mode => _settings.PainelModo is "PLANTA" or "PERFIL" or "SECAO" or "3D" ? _settings.PainelModo : "GERAL";
    private string? _modelKey;
    private bool _refreshQueued;
    private Document? _watched;
    private (AcadDb.ObjectId Corridor, string Baseline, double S1)? _pending;

    // ------------------------------------------------------------------
    // Controles
    // ------------------------------------------------------------------

    private WC.WrapPanel _categoryBar = new();
    private WC.StackPanel _commandBar = new();
    private WC.Grid _graphicHost = new();
    private WC.Canvas _plan = new();
    private WC.TextBlock _graphicInfo = new();
    private WC.TextBlock _coords = new();
    private WC.StackPanel _viewToggles = new();
    private WC.ListView _list = new();
    private WC.TextBox _find = new();
    private WC.StackPanel _tabStrip = new();
    private WC.ContentControl _tabContent = new();
    private WC.TextBlock _status = new();
    private readonly Dictionary<string, WM.ImageSource> _icons = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WC.TextBox> _fields = new();

    // Caixinhas "A prumo" da aba Propriedades (entrada e saida), 2.121.0.
    private readonly Dictionary<string, WC.CheckBox> _checks = new();

    // Transformacao da planta (zoom e arrasto).
    private double _scale, _cx, _cy, _ox, _oy, _zoom = 1, _panX, _panY;
    private SW.Point? _dragFrom;

    // ------------------------------------------------------------------
    // Categorias e comandos
    // ------------------------------------------------------------------

    private static readonly (string Id, string Icon, string Title)[] Categories =
    {
        ("REBAIXOS", "rebaixo", "Rebaixos"),
        ("TRAVESSIAS", "passagem", "Travessias"),
        ("CORREDORES", "corredor", "Corredores"),
        ("AVISOS", "aviso", "Avisos"),
        ("CONFIG", "config", "Configuracao")
    };

    private sealed record Cmd(string Key, string Icon, string Title, string Group, string Description, string[] Steps, Action<MFRebaixoPanel> Run);

    private static readonly Cmd[] Commands =
    {
        new("NOVO", "rebaixo", "Novo rebaixo", "Rebaixo",
            "Lanca um rebaixo por dois cliques no trecho que fica totalmente rebaixado (MFREBAIXO). As rampas e as secoes saem calculadas.",
            new[] { "Selecione o corredor.", "Clique o inicio e o fim do trecho rebaixado.", "Informe a altura livre final ou a reducao." },
            p => p.Send(C3DCommands.Corridor.MfRebaixo + " ", "Novo rebaixo: siga a linha de comando.")),
        new("EDITAR", "renomear", "Editar rebaixo", "Rebaixo",
            "Muda o inicio, o fim ou a altura final do rebaixo selecionado e reaplica (Transitions e secoes refeitas).",
            new[] { "Selecione o rebaixo.", "Altere os valores na aba Propriedades.", "Aplicar." }, p => p.SelectTab("Propriedades")),
        new("REMOVER", "excluir", "Remover rebaixo", "Rebaixo",
            "Tira os Transition Sets do rebaixo (geometria e destaque), as secoes que o comando criou e a hachura em planta. Pede confirmacao.",
            new[] { "Selecione o rebaixo e clique." }, p => p.RemoveCurrent()),
        new("HACHURAS", "hachura", "Redesenhar hachuras", "Rebaixo",
            "Apaga e desenha de novo a hachura em planta de todos os rebaixos (layer MF-REBAIXO), lendo o corredor atual. Use depois de um Rebuild que mudou o corredor.",
            new[] { "Sem perguntas: refaz as hachuras de todos os rebaixos listados." }, p => p.RedrawHatches()),
        new("ACERTARALTURA", "rebaixo", "Acertar altura final", "Rebaixo",
            "Refaz os rebaixos cuja altura obtida no trecho rebaixado difere da pedida (mais de 2 mm; ex. pediu 0 e ficou 1,9 a 7,7 cm porque a altura normal varia com os alvos). Com o MFSARJETA 1.27+ grava a altura final direta; com peca antiga acerta o REB secao por secao. Mostra a lista e pede confirmacao; U desfaz.",
            new[] { "Selecione os rebaixos (Ctrl/Shift) ou nenhum para todos os desviados.", "Confira a lista e confirme." }, p => p.FixFinalHeights()),
        new("LIMPAR", "excluir", "Limpar removidos", "Corredor",
            "Apaga de vez do corredor os Transition Sets de rebaixos que ficaram so desligados (REMOVIDO) e os presos a uma peca que nao existe mais. Pede confirmacao.",
            new[] { "Sem selecao: vale para todos os corredores do desenho.", "Confirme." }, p => p.PurgeRemoved()),
        new("SEMALVO", "z", "Ignorar alvo do topo do meio-fio", "Corredor",
            "O meio-fio deixa de seguir o alvo de elevacao do topo (Topo do meio-fio, TOPO_ELEV) e fica com a altura da subassembly, nas regioes da inicial ate a final. So o alvo do topo sai; flowline e calcada continuam. O mapeamento antigo fica guardado no desenho: Restaurar devolve. Lista e confirmacao; U desfaz.",
            new[] { "Selecione o corredor (ou Restaurar).", "Clique dentro da regiao inicial e da final, do lado do meio-fio.", "Confirme o lado, confira a lista e confirme." },
            p => p.Send(C3DCommands.Corridor.MfRebaixoSemAlvo + " ", "Ignorar alvo do topo: siga a linha de comando.")),
        new("PLANTA", "planta", "Hachuras em planta: ligar/desligar", "Rebaixo",
            "Mostra ou esconde no desenho as hachuras vermelhas dos rebaixos (liga/desliga a layer das hachuras). Nada e apagado: clique de novo para voltar.",
            new[] { "Sem perguntas." }, p => p.TogglePlanHatches()),
        new("ZOOM", "zoom", "Zoom no desenho", "Rebaixo",
            "Aproxima o desenho no rebaixo selecionado (duplo clique na lista faz o mesmo).", new[] { "Selecione o rebaixo." }, p => p.ZoomCurrent()),
        new("SECOES", "secoes", "Secoes do rebaixo", "Rebaixo",
            "Valores do meio-fio em cada secao do corredor no trecho: REB, DESTAQUE, altura exposta, rampa e faixa livre da calcada.",
            new[] { "Selecione o rebaixo." }, p => p.SelectTab("Secoes")),
        new("SELECIONAR", "corredor", "Selecionar corredor", "Corredor",
            "Seleciona no desenho o corredor do item escolhido (para Propriedades, Corridor Transitions, Section Editor).",
            new[] { "Selecione um rebaixo ou corredor." }, p => p.SelectCorridor()),
        new("REBUILD", "reconstruir", "Rebuild do corredor", "Corredor",
            "Reconstroi o corredor do item escolhido e le tudo de novo.", new[] { "Selecione um rebaixo ou corredor." }, p => p.RebuildCurrent()),
        new("MODOREBUILD", "atualizar", "Rebuild automatico/manual", "Rebaixo",
            "Troca o modo de Rebuild dos rebaixos. Automatico (padrao): cada rebaixo faz o Rebuild e fica pronto. Manual: o rebaixo grava so as transicoes e as secoes e fica pendente; quando quiser, Reconstruir pendentes faz um Rebuild por corredor e finaliza todos. O modo atual aparece no titulo do painel.",
            new[] { "Sem selecao: vale para os proximos rebaixos.", "No manual, se o corredor estiver com o Rebuild automatico do Civil ligado, o comando oferece desligar." },
            p => p.Send(C3DCommands.Corridor.MfRebaixoModoRebuild + " ", "Trocando o modo de Rebuild: veja a linha de comando.")),
        new("RENUMERAR", "renomear", "Renumerar rebaixos", "Rebaixo",
            "Cada rebaixo tem numero fixo, dado na insercao (nao muda quando outros entram ou saem). Renumera por ordem de insercao (fecha os buracos) ou por posicao (corredor, baseline, estaca), a partir de um numero inicial; as travessias ligadas trocam o rotulo. Lista e confirmacao; U desfaz.",
            new[] { "Escolha Insercao ou Posicao e o numero inicial na linha de comando.", "Confira a lista e confirme." },
            p => p.Send(C3DCommands.Corridor.MfRebaixoRenumerar + " ", "Renumerar rebaixos: siga a linha de comando.")),
        new("RECONSTRUIRPENDENTES", "reconstruir", "Reconstruir pendentes", "Rebaixo",
            "Modo manual: um Rebuild por corredor dos rebaixos lancados sem Rebuild e a finalizacao deles (acerto da altura final, hachuras, aviso das travessias). Mostra a lista e pede confirmacao; U desfaz.",
            new[] { "Sem selecao: vale para todos os pendentes do desenho.", "Confirme na linha de comando." },
            p => p.Send(C3DCommands.Corridor.MfRebaixoReconstruir + " ", "Reconstruir pendentes: confirme na linha de comando.")),
        new("NOVATRAVESSIA", "passagem", "Nova travessia", "Travessia",
            "Lombofaixa elevada ou semi-elevada ligando dois rebaixos frente a frente (MFTRAVESSIA): plato 3D sobre a superficie de topo, tampa de concreto na sarjeta, hachura, faixa e triangulos. Na semi-elevada, centraliza os dois rebaixos e acerta a altura final deles.",
            new[] { "Escolha a superficie de topo (so na primeira vez).", "Clique no primeiro rebaixo e no do outro lado da rua.", "Ajuste tipo, altura, plataforma e rampas e confirme." },
            p => p.NewTravessia()),
        new("CRUZAMENTO", "solido3d", "Travessia: cruzamento inteiro", "Travessia",
            "Um clique no meio da intersecao (MFTRAVESSIACRUZAMENTO): acha os rebaixos de cada braco (cruz ou T), mostra a lista para conferir (da para tirar/por rebaixos ou mudar o raio) e faz direto a uniao num plato so, limitado pelo meio-fio. U desfaz.",
            new[] { "Clique no meio do cruzamento.", "Confira os bracos achados (Adicionar/Remover/Raio se precisar).", "Ajuste as medidas e confirme." },
            p => p.Send(C3DCommands.Corridor.MfTravessiaCruzamento + " ", "Cruzamento inteiro: clique no meio da intersecao.")),
        new("EDITARTRAVESSIA", "renomear", "Editar travessia", "Travessia",
            "Muda tipo, altura, plataforma, rampas e tampa da travessia selecionada (categoria Travessias, aba Propriedades) e redesenha.",
            new[] { "Selecione a travessia na lista.", "Mude as medidas.", "Aplicar e redesenhar." }, p => p.EditTrav()),
        new("REDESENHARTRAVESSIA", "atualizar", "Redesenhar a travessia selecionada", "Travessia",
            "Desenha de novo a travessia selecionada com o corredor atual (depois de mexer no corredor ou nos rebaixos).",
            new[] { "Selecione a travessia na lista." }, p => p.RedrawTrav(null)),
        new("REDESENHARTODAS", "reconstruir", "Redesenhar todas as travessias", "Travessia",
            "Desenha de novo todas as travessias e unioes do desenho (MFTRAVESSIAREFAZER > Todas).",
            new[] { "Sem perguntas." }, p => p.Send(C3DCommands.Corridor.MfTravessiaRefazer + " Todas ", "Redesenhando todas as travessias.")),
        new("UNIRTRAVESSIAS", "solido3d", "Unir travessias do cruzamento", "Travessia",
            "Une as travessias de um cruzamento num plato so, limitado pelo meio-fio (MFTRAVESSIAUNIR). Em cada travessia fica so a rampa de fora.",
            new[] { "Lance antes as travessias do cruzamento.", "Selecione todas no desenho e confirme." },
            p => p.Send(C3DCommands.Corridor.MfTravessiaUnir + " Unir ", "Unir travessias: selecione as travessias do cruzamento no desenho.")),
        new("SEPARARUNIAO", "corte", "Separar a uniao", "Travessia",
            "Desfaz a uniao da travessia selecionada: o plato do cruzamento sai e as travessias voltam inteiras. Pede confirmacao.",
            new[] { "Selecione a uniao ou uma travessia dela." },
            p =>
            {
                string? u = p._currentTrav is { IsUnion: true } t ? t.Id : p._currentTrav?.Data?.UnionId;
                if (string.IsNullOrEmpty(u))
                    p.Say("A travessia selecionada nao esta numa uniao.");
                else
                    p.SeparateUnion(u);
            }),
        new("PLANTATRAVESSIA", "planta", "Ocultar/mostrar lombofaixas em planta", "Travessia",
            "Oculta ou mostra a representacao das travessias em planta (hachuras do plato, rampas, faixa e triangulos). Nada e apagado e os solidos 3D (plato, grelha, vigas, faixa 3D) ficam. Travessias novas e Redesenhar seguem o estado. Clique de novo para voltar.",
            new[] { "Sem perguntas." }, p => p.ToggleTravPlan()),
        new("APAGARTRAVESSIA", "excluir", "Apagar travessia", "Travessia",
            "Apaga a travessia selecionada (plato, tampas, hachuras, faixa e triangulos). Os rebaixos nao mudam. Pede confirmacao; U desfaz.",
            new[] { "Selecione a travessia na lista." }, p => p.DeleteTrav()),
        new("ZOOMTRAVESSIA", "zoom", "Zoom na travessia", "Travessia",
            "Aproxima o desenho na travessia selecionada (duplo clique na lista faz o mesmo).", new[] { "Selecione a travessia." }, p => p.ZoomTrav()),
        new("ATUALIZAR", "atualizar", "Reler", "Geral",
            "Le os rebaixos do desenho de novo.", new[] { "Sem perguntas." }, p => p.Refresh()),
        new("AJUDA", "ajuda", "Ajuda do calculo (linha de comando)", "Geral",
            "Mostra na linha de comando como o rebaixo e calculado.", new[] { "Sem perguntas." },
            p => p.Send(C3DCommands.Corridor.MfRebaixoHelp + " ", "Ajuda na linha de comando."))
    };

    // ------------------------------------------------------------------
    // Abrir / atualizar
    // ------------------------------------------------------------------

    public static void ShowPanel(string? category = null)
    {
        if (_instance is null)
        {
            _instance = new MFRebaixoPanel();
            _instance.Closed += (_, _) =>
            {
                _instance?.Unwatch();
                _instance = null;
                MFRebaixoHighlight.Clear();
                AcApp.DocumentManager.DocumentActivated -= OnDocumentActivated;
            };
            AcApp.DocumentManager.DocumentActivated += OnDocumentActivated;
            AcApp.ShowModelessWindow(_instance);
        }
        else
        {
            _instance.Show();
            _instance.Activate();
        }

        if (category is not null)
            _instance._category = category;
        _instance.Refresh();
    }

    private static void OnDocumentActivated(object? sender, DocumentCollectionEventArgs e) => _instance?.QueueRefresh();

    private void QueueRefresh()
    {
        if (_refreshQueued)
            return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _refreshQueued = false;
            if (_instance == this)
                Refresh();
        }), SW.Threading.DispatcherPriority.Background);
    }

    /// <summary>Atualiza sozinho quando um comando do rebaixo, UNDO ou REDO termina.</summary>
    private void Watch(Document? doc)
    {
        if (ReferenceEquals(doc, _watched))
            return;
        Unwatch();
        _watched = doc;
        if (doc is not null)
            doc.CommandEnded += OnCommandEnded;
    }

    private void Unwatch()
    {
        if (_watched is not null)
        {
            try
            {
                _watched.CommandEnded -= OnCommandEnded;
            }
            catch
            {
                // Desenho ja fechado.
            }
        }

        _watched = null;
    }

    private void OnCommandEnded(object sender, CommandEventArgs e)
    {
        string name = e.GlobalCommandName ?? "";
        if ((name.StartsWith("MFREBAIXO", StringComparison.OrdinalIgnoreCase) && !name.Equals(C3DCommands.Corridor.MfRebaixoPainel, StringComparison.OrdinalIgnoreCase)) ||
            name.StartsWith("MFTRAVESSIA", StringComparison.OrdinalIgnoreCase) ||
            name is "U" or "UNDO" or "REDO" or "MREDO" ||
            name.Contains("CORRIDOR", StringComparison.OrdinalIgnoreCase))
        {
            _modelKey = null;
            _modelsKey3D = null;
            QueueRefresh();
        }
    }

    private MFRebaixoPanel()
    {
        Civil3D2026Plugin.UI.Common.LogView.Atalho(this, "MFRebaixo");
        Title = "Rebaixos de meio-fio - Explorador";
        Width = 1120;
        Height = 780;
        MinWidth = 780;
        MinHeight = 540;
        ShowInTaskbar = false;
        WindowStartupLocation = SW.WindowStartupLocation.CenterScreen;
        FontFamily = UiFont;
        FontSize = 12;
        Content = BuildUi();
        // Esc nao fecha a janela (decisao do David: nenhum plugin fecha com Esc).
    }

    private static Document? Doc => AcApp.DocumentManager.MdiActiveDocument;

    // ------------------------------------------------------------------
    // Montagem da tela
    // ------------------------------------------------------------------

    private SW.UIElement BuildUi()
    {
        Background = T.Back;
        Foreground = T.Text;
        Resources.Clear();
        AddStyles();

        _categoryBar = new WC.WrapPanel { Margin = new SW.Thickness(4, 4, 4, 0) };
        _plan = new WC.Canvas { Background = ToolTheme.GraphicBack, ClipToBounds = true };
        _graphicHost = new WC.Grid();
        _graphicHost.Children.Add(_plan);
        _graphicHost.Children.Add(Build3DHost());
        _graphicInfo = new WC.TextBlock { Foreground = T.Muted, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(8, 0, 8, 0), TextTrimming = SW.TextTrimming.CharacterEllipsis };
        _coords = new WC.TextBlock { Foreground = T.Text, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(8, 0, 8, 0), MaxWidth = 520, TextTrimming = SW.TextTrimming.CharacterEllipsis };
        _list = new WC.ListView { BorderBrush = T.Line, Background = T.Pane, Foreground = T.Text };
        _find = new WC.TextBox { Width = 160, VerticalContentAlignment = SW.VerticalAlignment.Center };
        _tabStrip = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        _tabContent = new WC.ContentControl();
        _status = new WC.TextBlock { Foreground = T.Muted, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(6, 0, 6, 0) };

        WC.Grid root = new();
        root.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new SW.GridLength(1.0, SW.GridUnitType.Star), MinHeight = 160 });
        // (sem linha vazia entre a vista e o divisor: o divisor a esticava e abria uma faixa escura; 13/11/2026)
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new SW.GridLength(5) });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new SW.GridLength(1, SW.GridUnitType.Star), MinHeight = 160 });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });

        root.Children.Add(_categoryBar);

        WC.DockPanel commandRow = new() { Margin = new SW.Thickness(4, 2, 4, 2) };
        WC.StackPanel findPanel = new() { Orientation = WC.Orientation.Horizontal };
        findPanel.Children.Add(new WC.TextBlock { Text = "Localizar:", Foreground = T.Text, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(8, 0, 4, 0) });
        findPanel.Children.Add(_find);
        _find.TextChanged += (_, _) => FillList();
        var ajuda = new WC.Button { Content = "?", Width = 24, Margin = new SW.Thickness(8, 0, 0, 0), FontWeight = SW.FontWeights.Bold, ToolTip = "Ajuda do painel (F1)" };
        ajuda.Click += (_, _) => MostrarAjuda();
        findPanel.Children.Add(ajuda);
        if (!_f1Ligado)
        {
            _f1Ligado = true;
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.F1)
                {
                    e.Handled = true;
                    MostrarAjuda();
                }
            };
        }
        WC.DockPanel.SetDock(findPanel, WC.Dock.Right);
        commandRow.Children.Add(findPanel);
        _commandBar = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        commandRow.Children.Add(_commandBar);
        WC.Grid.SetRow(commandRow, 1);
        root.Children.Add(commandRow);

        WC.Border graphic = new() { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1), Child = _graphicHost, Margin = new SW.Thickness(4, 0, 4, 0) };
        _plan.SizeChanged += (_, _) => RenderPlan();
        _plan.MouseWheel += OnPlanWheel;
        _plan.MouseMove += OnPlanMove;
        _plan.MouseDown += (_, e) =>
        {
            // Duplo clique na RODA (botao do meio) enquadra tudo, como no AutoCAD; o esquerdo nao (12/11/2026).
            if (e.ClickCount == 2 && e.ChangedButton == WI.MouseButton.Middle)
            {
                _zoom = 1;
                _panX = _panY = 0;
                ResetSectionView(true);
                RenderPlan();
                return;
            }

            _dragFrom = e.GetPosition(_plan);
            _downPlan = _dragFrom.Value;
            _plan.CaptureMouse();
        };
        _plan.MouseUp += (_, e) =>
        {
            bool click = _dragFrom is not null && e.ChangedButton == WI.MouseButton.Left && (e.GetPosition(_plan) - _downPlan).Length < 4;
            _dragFrom = null;
            _plan.ReleaseMouseCapture();
            // Vista Secao: clique (sem arrastar) num ponto da peca mostra a elevacao dele.
            if (click && Mode == "SECAO")
                SectionClick(e.GetPosition(_plan));
        };
        WC.DockPanel graphicBar = new() { Margin = new SW.Thickness(4, 0, 4, 0), Background = T.Hover, Height = 24 };
        _viewToggles = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        WC.DockPanel.SetDock(_viewToggles, WC.Dock.Left);
        graphicBar.Children.Add(_viewToggles);
        WC.DockPanel.SetDock(_coords, WC.Dock.Right);
        graphicBar.Children.Add(_coords);
        graphicBar.Children.Add(_graphicInfo);

        // Grafico e barra juntos na mesma linha: o divisor fica entre duas linhas proporcionais.
        WC.DockPanel graphicPane = new();
        WC.DockPanel.SetDock(graphicBar, WC.Dock.Bottom);
        graphicPane.Children.Add(graphicBar);
        graphicPane.Children.Add(graphic);
        WC.Grid.SetRow(graphicPane, 2);
        root.Children.Add(graphicPane);

        WC.GridSplitter splitH = new() { Height = 5, HorizontalAlignment = SW.HorizontalAlignment.Stretch, Background = T.Back };
        WC.Grid.SetRow(splitH, 3);
        root.Children.Add(splitH);

        WC.Grid bottom = new() { Margin = new SW.Thickness(4, 0, 4, 0) };
        bottom.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1.1, SW.GridUnitType.Star), MinWidth = 280 });
        bottom.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(5) });
        bottom.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star), MinWidth = 300 });
        _list.SelectionChanged += (_, _) => OnRowSelected();
        _list.MouseDoubleClick += (_, e) =>
        {
            // Duplo clique numa celula editavel edita ali mesmo; nas outras, zoom no desenho (13/11/2026).
            if (!TryEditOnDoubleClick(e))
                ZoomCurrent();
        };
        AttachListEditing();
        bottom.Children.Add(_list);
        WC.GridSplitter splitV = new() { Width = 5, HorizontalAlignment = SW.HorizontalAlignment.Stretch, Background = T.Back };
        WC.Grid.SetColumn(splitV, 1);
        bottom.Children.Add(splitV);

        WC.DockPanel right = new();
        WC.Border strip = new() { Child = _tabStrip, BorderBrush = T.Line, BorderThickness = new SW.Thickness(0, 0, 0, 1) };
        WC.DockPanel.SetDock(strip, WC.Dock.Top);
        right.Children.Add(strip);
        right.Children.Add(new WC.Border { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1, 0, 1, 1), Background = T.Pane, Child = _tabContent });
        WC.Grid.SetColumn(right, 2);
        bottom.Children.Add(right);
        WC.Grid.SetRow(bottom, 4);
        root.Children.Add(bottom);

        WC.DockPanel footer = new() { Margin = new SW.Thickness(4, 4, 4, 4) };
        WC.StackPanel leftButtons = new() { Orientation = WC.Orientation.Horizontal };
        leftButtons.Children.Add(FooterButton("Novo rebaixo", () => Send(C3DCommands.Corridor.MfRebaixo + " ", "Novo rebaixo: siga a linha de comando.")));
        leftButtons.Children.Add(FooterButton("Atualizar", Refresh));
        WC.DockPanel.SetDock(leftButtons, WC.Dock.Left);
        footer.Children.Add(leftButtons);
        footer.Children.Add(_status);
        WC.Grid.SetRow(footer, 5);
        root.Children.Add(footer);

        BuildCommandBar();
        BuildViewToggles();
        ShowView();
        return root;
    }

    private void SetTheme(bool dark)
    {
        ToolTheme.SaveDark(dark);
        T = dark ? ToolTheme.Dark : ToolTheme.Light;
        Content = BuildUi();
        Refresh();
    }

    private void AddStyles()
    {
        ToolStyles.Aplicar(Resources, T);

        SW.Style header = new(typeof(WC.GridViewColumnHeader));
        header.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, T.Hover));
        header.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        header.Setters.Add(new SW.Setter(WC.Control.BorderBrushProperty, T.Line));
        header.Setters.Add(new SW.Setter(WC.Control.PaddingProperty, new SW.Thickness(4, 2, 4, 2)));
        header.Setters.Add(new SW.Setter(WC.Control.HorizontalContentAlignmentProperty, SW.HorizontalAlignment.Left));
        Resources[typeof(WC.GridViewColumnHeader)] = header;

        SW.FrameworkElementFactory bd = new(typeof(WC.Border), "Bd");
        bd.SetValue(WC.Border.BackgroundProperty, new SW.TemplateBindingExtension(WC.Control.BackgroundProperty));
        bd.SetValue(WC.Border.PaddingProperty, new SW.Thickness(0, 1, 0, 1));
        SW.FrameworkElementFactory presenter = new(typeof(WC.GridViewRowPresenter));
        presenter.SetValue(WC.GridViewRowPresenter.ColumnsProperty, new SW.TemplateBindingExtension(WC.GridView.ColumnCollectionProperty));
        presenter.SetValue(WC.ContentPresenter.ContentProperty, new SW.TemplateBindingExtension(WC.ContentControl.ContentProperty));
        bd.AppendChild(presenter);
        WC.ControlTemplate rowTemplate = new(typeof(WC.ListViewItem)) { VisualTree = bd };
        SW.Trigger hover = new() { Property = SW.UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new SW.Setter(WC.Border.BackgroundProperty, T.Hover, "Bd"));
        rowTemplate.Triggers.Add(hover);
        SW.Trigger sel = new() { Property = WC.Primitives.Selector.IsSelectedProperty, Value = true };
        sel.Setters.Add(new SW.Setter(WC.Border.BackgroundProperty, T.Selected, "Bd"));
        rowTemplate.Triggers.Add(sel);
        SW.Style item = new(typeof(WC.ListViewItem));
        item.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        item.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, WM.Brushes.Transparent));
        item.Setters.Add(new SW.Setter(WC.Control.TemplateProperty, rowTemplate));
        Resources[typeof(WC.ListViewItem)] = item;

        SW.Style button = new(typeof(WC.Button));
        button.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, T.Hover));
        button.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        button.Setters.Add(new SW.Setter(WC.Control.BorderBrushProperty, T.Line));
        button.Setters.Add(new SW.Setter(WC.Control.BorderThicknessProperty, new SW.Thickness(1)));
        button.Setters.Add(new SW.Setter(WC.Control.HorizontalContentAlignmentProperty, SW.HorizontalAlignment.Center));
        button.Setters.Add(new SW.Setter(WC.Control.VerticalContentAlignmentProperty, SW.VerticalAlignment.Center));
        SW.FrameworkElementFactory bbd = new(typeof(WC.Border), "Bd");
        bbd.SetValue(WC.Border.BackgroundProperty, new SW.TemplateBindingExtension(WC.Control.BackgroundProperty));
        bbd.SetValue(WC.Border.BorderBrushProperty, new SW.TemplateBindingExtension(WC.Control.BorderBrushProperty));
        bbd.SetValue(WC.Border.BorderThicknessProperty, new SW.TemplateBindingExtension(WC.Control.BorderThicknessProperty));
        bbd.SetValue(WC.Border.PaddingProperty, new SW.TemplateBindingExtension(WC.Control.PaddingProperty));
        bbd.SetValue(WC.Border.SnapsToDevicePixelsProperty, true);
        SW.FrameworkElementFactory bcp = new(typeof(WC.ContentPresenter));
        bcp.SetValue(SW.FrameworkElement.HorizontalAlignmentProperty, new SW.TemplateBindingExtension(WC.Control.HorizontalContentAlignmentProperty));
        bcp.SetValue(SW.FrameworkElement.VerticalAlignmentProperty, new SW.TemplateBindingExtension(WC.Control.VerticalContentAlignmentProperty));
        bbd.AppendChild(bcp);
        WC.ControlTemplate buttonTemplate = new(typeof(WC.Button)) { VisualTree = bbd };
        SW.Trigger bHover = new() { Property = SW.UIElement.IsMouseOverProperty, Value = true };
        bHover.Setters.Add(new SW.Setter(WC.Border.BackgroundProperty, T.Selected, "Bd"));
        buttonTemplate.Triggers.Add(bHover);
        SW.Trigger bPressed = new() { Property = WC.Primitives.ButtonBase.IsPressedProperty, Value = true };
        bPressed.Setters.Add(new SW.Setter(WC.Border.BackgroundProperty, T.Line, "Bd"));
        buttonTemplate.Triggers.Add(bPressed);
        SW.Trigger bDisabled = new() { Property = SW.UIElement.IsEnabledProperty, Value = false };
        bDisabled.Setters.Add(new SW.Setter(SW.UIElement.OpacityProperty, 0.45));
        buttonTemplate.Triggers.Add(bDisabled);
        button.Setters.Add(new SW.Setter(WC.Control.TemplateProperty, buttonTemplate));
        Resources[typeof(WC.Button)] = button;

        SW.Style check = new(typeof(WC.CheckBox));
        check.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        Resources[typeof(WC.CheckBox)] = check;

        SW.Style text = new(typeof(WC.TextBox));
        text.Setters.Add(new SW.Setter(WC.Control.BackgroundProperty, T.Input));
        text.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        text.Setters.Add(new SW.Setter(WC.Control.BorderBrushProperty, T.Line));
        text.Setters.Add(new SW.Setter(WC.TextBox.CaretBrushProperty, T.Text));
        text.Setters.Add(new SW.Setter(WC.Control.PaddingProperty, new SW.Thickness(3, 1, 3, 1)));
        Resources[typeof(WC.TextBox)] = text;
    }

    private void BuildCommandBar()
    {
        _commandBar.Children.Clear();
        bool first = true;
        foreach (IGrouping<string, Cmd> group in Commands.GroupBy(c => c.Group))
        {
            if (!first)
                _commandBar.Children.Add(new WC.Border { Width = 1, Background = T.Line, Margin = new SW.Thickness(5, 3, 5, 3) });
            first = false;
            foreach (Cmd cmd in group)
            {
                WC.Button button = new()
                {
                    Content = new WC.Image { Source = IconOf(cmd.Icon), Width = 18, Height = 18 },
                    Padding = new SW.Thickness(3),
                    Background = WM.Brushes.Transparent,
                    BorderBrush = WM.Brushes.Transparent,
                    ToolTip = Tip(cmd)
                };
                WC.ToolTipService.SetInitialShowDelay(button, 250);
                WC.ToolTipService.SetShowDuration(button, 30000);
                Cmd c = cmd;
                button.Click += (_, _) => c.Run(this);
                _commandBar.Children.Add(button);
            }
        }
    }

    private WC.ToolTip Tip(Cmd cmd)
    {
        WC.StackPanel panel = new() { MaxWidth = 360 };
        panel.Children.Add(new WC.TextBlock { Text = cmd.Title, FontWeight = SW.FontWeights.Bold });
        panel.Children.Add(new WC.TextBlock
        {
            Text = cmd.Description + "\n\n" + string.Join("\n", cmd.Steps.Select((s, i) => $"{i + 1}. {s}")),
            TextWrapping = SW.TextWrapping.Wrap,
            Margin = new SW.Thickness(0, 4, 0, 0)
        });
        return new WC.ToolTip { Content = panel };
    }

    private WC.Button FooterButton(string text, Action action)
    {
        WC.Button b = new() { Content = text, MinWidth = 96, Padding = new SW.Thickness(10, 3, 10, 3), Margin = new SW.Thickness(0, 0, 6, 0) };
        b.Click += (_, _) => action();
        return b;
    }

    private WC.TextBlock Link(string text, Action action, string tip, bool active = false)
    {
        var t = new WC.TextBlock
        {
            Text = text,
            Foreground = active ? T.Text : T.Accent,
            FontWeight = active ? SW.FontWeights.Bold : SW.FontWeights.Normal,
            FontSize = 11,
            Cursor = WI.Cursors.Hand,
            ToolTip = tip,
            VerticalAlignment = SW.VerticalAlignment.Center,
            Margin = new SW.Thickness(8, 0, 0, 0)
        };
        t.MouseEnter += (_, _) => t.TextDecorations = SW.TextDecorations.Underline;
        t.MouseLeave += (_, _) => t.TextDecorations = null;
        t.MouseLeftButtonDown += (_, e) =>
        {
            action();
            e.Handled = true;
        };
        return t;
    }

    private WC.TextBlock Sep() => new() { Text = "  |", Foreground = T.Muted, FontSize = 11, VerticalAlignment = SW.VerticalAlignment.Center };

    private WM.ImageSource IconOf(string key)
    {
        if (!_icons.TryGetValue(key, out WM.ImageSource? img))
            _icons[key] = img = ToolIcons.Create(key, T.Text, T.Accent);
        return img;
    }

    private void Say(string text) => _status.Text = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture) + "  " + text;

    private void Send(string command, string message)
    {
        if (Doc is not Document doc)
            return;
        Say(message);
        doc.SendStringToExecute("\x03\x03" + command, true, false, false);
        try
        {
            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
        }
        catch
        {
            // O comando roda mesmo sem foco.
        }
    }

    private static string N(double v, string fmt = "0.000") => v.ToString(fmt, CultureInfo.InvariantCulture);

    private static string N(double? v, string fmt = "0.000") => v.HasValue ? v.Value.ToString(fmt, CultureInfo.InvariantCulture) : "-";

    private static string Cm(double? v) => v.HasValue ? (v.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " cm" : "-";

    private static string Pct(double? v) => v.HasValue ? (Math.Abs(v.Value) * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%" : "-";

    /// <summary>Declividade das rampas para editar, em %: "8.33" ou, separadas, "8.33/6".</summary>
    private static string SlopeText(RebaixoInfo r)
    {
        static string P(double v) => (v * 100).ToString("0.##", CultureInfo.InvariantCulture);
        if (r.SplitSlope && r.EntrySlope is double a && r.ExitSlope is double b)
            return P(a) + "/" + P(b);
        return r.DesignSlope is double s ? P(s) : "";
    }

    /// <summary>Mesma coisa para a lista: "8.33%" ou "8.33% / 6%".</summary>
    private static string SlopeCell(RebaixoInfo r) =>
        r.SplitSlope ? $"{Pct(r.EntrySlope)} / {Pct(r.ExitSlope)}" : Pct(r.DesignSlope);

    /// <summary>Declividade de um lado para a lista e as Propriedades: "8.33%" ou "a prumo" (2.121.0).</summary>
    private static string SideCell(RebaixoInfo r, bool entry) =>
        (entry ? r.PlumbIn : r.PlumbOut) ? "a prumo" : Pct((entry ? r.EntrySlope : r.ExitSlope) ?? r.DesignSlope);

    /// <summary>Declividade de um lado para editar, em % ("8.33"); vazio quando e a prumo.</summary>
    private static string SideText(RebaixoInfo r, bool entry)
    {
        if (entry ? r.PlumbIn : r.PlumbOut)
            return "";
        double? s = (entry ? r.EntrySlope : r.ExitSlope) ?? r.DesignSlope;
        return s is double v ? (v * 100).ToString("0.##", CultureInfo.InvariantCulture) : "";
    }

    /// <summary>Uma declividade digitada: % entre 0,5 e 50, ou "prumo"/"a prumo" (MFRebaixoCommands.PlumbSlope).</summary>
    private static bool TryParseSideSlope(string text, out double? slope, out string why)
    {
        slope = null;
        why = "";
        string t = (text ?? "").Trim().Replace("%", "").Replace(" ", "").ToLowerInvariant();
        if (t.Length == 0)
            return true;
        if (t.Contains("prumo") || t == "p")
        {
            slope = MFRebaixoCommands.PlumbSlope;
            return true;
        }
        if (!double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || v < 0.5 || v > 50)
        {
            why = $"Declividade invalida ({text}): use um valor em % entre 0,5 e 50 (ex. 8.33) ou prumo.";
            return false;
        }
        slope = v / 100.0;
        return true;
    }

    /// <summary>
    /// Le a declividade digitada em % ("8.33", "8,33%", "8.33/6" = entrada/saida). Vazio = manter a atual.
    /// Aceita de 0,5 % a 50 %; acima de 8,33 % so avisa (NBR 9050), quem decide e o projetista.
    /// </summary>
    private static bool TryParseSlopes(string text, out double? slopeIn, out double? slopeOut, out string why)
    {
        slopeIn = slopeOut = null;
        why = "";
        string t = (text ?? "").Trim().Replace("%", "").Replace(" ", "");
        if (t.Length == 0)
            return true;
        string[] parts = t.Split(new[] { '/', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 1 or > 2)
        {
            why = "Declividade invalida: use por exemplo 8.33 ou 8.33/6 (entrada/saida, em %).";
            return false;
        }

        var values = new List<double>();
        foreach (string part in parts)
        {
            if (!double.TryParse(part.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || v < 0.5 || v > 50)
            {
                why = $"Declividade invalida ({part}): use um valor em % entre 0,5 e 50 (ex. 8.33).";
                return false;
            }
            values.Add(v / 100.0);
        }

        slopeIn = values[0];
        slopeOut = values.Count > 1 ? values[1] : values[0];
        return true;
    }

    // ------------------------------------------------------------------
    // Dados
    // ------------------------------------------------------------------

    private void Refresh()
    {
        Document? doc = Doc;
        Watch(doc);
        if (doc is null)
        {
            _items.Clear();
            _corridors.Clear();
            _warnings.Clear();
            Say("Nenhum desenho aberto.");
            FillCategories();
            FillList();
            BuildTabs();
            RenderGraphic();
            return;
        }

        try
        {
            using (doc.LockDocument())
            {
                _items = MFRebaixoData.ReadAll(doc.Database);
                _corridors = MFRebaixoData.Corridors(doc.Database);
                _overview = MFRebaixoData.Overview(doc.Database);
                _curbs = MFRebaixoData.Curbs(doc.Database);
                _strips = MFRebaixoData.PlanStrips(doc.Database);
                _stripBounds = null;
                LoadTravessias(doc.Database);
            }
        }
        catch (System.Exception ex)
        {
            Say("Erro ao ler os rebaixos: " + ex.Message);
            return;
        }

        foreach (CorridorSummary c in _corridors)
            c.Rebaixos = _items.Count(r => r.CorridorId == c.Id);
        HashSet<string>? withHatch = null;
        try
        {
            if (_settings.HachuraAtiva && Doc is Document hatchDoc)
            {
                using (hatchDoc.LockDocument())
                    withHatch = MFRebaixoHatch.SetsWithHatch(hatchDoc.Database);
            }
        }
        catch
        {
            // Sem leitura das hachuras: fica sem o aviso.
        }

        _warnings = _settings.AvisosAtivos ? MFRebaixoData.Check(_items, withHatch) : new List<RebaixoWarning>();
        if (_settings.AvisosAtivos && MFRebaixoData.RemovedSets.Count > 0)
        {
            _warnings.Add(new RebaixoWarning
            {
                Serious = false,
                Text = $"{MFRebaixoData.RemovedSets.Count} Transition Set(s) de rebaixos removidos (desligados, sem efeito): " +
                       string.Join("; ", MFRebaixoData.RemovedSets.Take(6)) + (MFRebaixoData.RemovedSets.Count > 6 ? "; ..." : ""),
                Reference = "Use o botao Limpar removidos (ou o comando MFREBAIXOLIMPAR) para apagar esses sets de vez"
            });
        }

        // Lombofaixa x meio-fio rebaixado (2.123.0): desnivel gravado em cada travessia/uniao acima da tolerancia.
        if (_settings.AvisosAtivos && Doc is Document levelDoc)
        {
            try
            {
                List<(Autodesk.AutoCAD.DatabaseServices.ObjectId Id, MFTravessia.Stored Data)> travs;
                using (levelDoc.LockDocument())
                    travs = MFTravessia.FindAll(levelDoc.Database);
                double tolL = Math.Max(0.001, _settings.TravessiaToleranciaMeioFio);
                foreach (var g in travs.Select(x => x.Data).GroupBy(x => string.IsNullOrEmpty(x.UnionId) ? x.Id : x.UnionId))
                {
                    MFTravessia.Stored d0 = g.First();
                    if (d0.CurbLevelWorst is not double worst || worst <= tolL)
                        continue;
                    string who = string.IsNullOrEmpty(d0.UnionId) ? $"Travessia {d0.LabelA}-{d0.LabelB}" : $"Uniao {d0.UnionId} ({string.Join(", ", g.Select(x => x.LabelA + "-" + x.LabelB))})";
                    _warnings.Add(new RebaixoWarning
                    {
                        Serious = true,
                        Text = $"{who}: lombofaixa x meio-fio rebaixado de {Cm(d0.CurbLevelMin)} a {Cm(d0.CurbLevelMax)} (tolerancia {Cm(tolL)}).",
                        Reference = "Rode Redesenhar a travessia (MFTRAVESSIAREFAZER): ele acerta os rebaixos que nao cobrem a plataforma e refaz a uniao"
                    });
                }
            }
            catch
            {
                // Sem travessias legiveis: fica sem esse aviso.
            }
        }

        if (_pending is { } pend)
        {
            _current = _items.FirstOrDefault(r => r.CorridorId == pend.Corridor && r.BaselineKey == pend.Baseline && Math.Abs(r.S1 - pend.S1) < 0.01) ?? _current;
            _pending = null;
        }

        // Rebaixo novo (lancado pelo MFREBAIXO com o painel aberto): seleciona e destaca sozinho.
        static string SetKey(RebaixoInfo r) => r.CorridorId.Handle.Value + "|" + r.SetName;
        if (_knownSets is not null && _knownSets.Count > 0)
        {
            RebaixoInfo? novo = _items.LastOrDefault(r => !_knownSets.Contains(SetKey(r)));
            if (novo is not null)
                _current = novo;
        }

        _knownSets = new HashSet<string>(_items.Select(SetKey));

        if (_current is not null)
            _current = _items.FirstOrDefault(r => r.CorridorId == _current.CorridorId && r.SetName == _current.SetName)
                       ?? _items.FirstOrDefault(r => r.CorridorId == _current.CorridorId && r.BaselineKey == _current.BaselineKey && Math.Abs(r.S1 - _current.S1) < 0.01);
        _current ??= _items.FirstOrDefault();
        if (_currentCorridor is not null)
            _currentCorridor = _corridors.FirstOrDefault(c => c.Id == _currentCorridor.Id);

        // Rebuild do corredor automatico/manual (2.126.0): modo e pendentes no titulo e no rodape.
        int pendN = 0;
        try
        {
            using (doc.LockDocument())
                pendN = MFRebaixoPending.Count(doc.Database);
        }
        catch
        {
            // Sem leitura: fica 0.
        }
        bool manualMode = MFRebaixoSettingsStore.Load().RebuildManual;
        string rebuildInfo = manualMode || pendN > 0 ? $"  |  Rebuild: {(manualMode ? "Manual" : "Automatico")}, {pendN} pendente(s)" : "";

        Title = $"Rebaixos de meio-fio - Explorador [{System.IO.Path.GetFileName(doc.Name)}]" + rebuildInfo;
        FillCategories();
        FillList();
        BuildTabs();
        RenderGraphic();
        HighlightCurrent();
        Say($"{_items.Count} rebaixo(s) em {_corridors.Count} corredor(es); {_warnings.Count(w => w.Serious)} aviso(s) importante(s)." +
            (pendN > 0 ? $" {pendN} rebaixo(s) pendente(s) de Rebuild: botao Reconstruir pendentes." : ""));
    }

    /// <summary>Destaca no desenho (contorno amarelo temporario) o rebaixo selecionado no painel.</summary>
    private void HighlightCurrent()
    {
        try
        {
            if (_category == "TRAVESSIAS")
            {
                HighlightTrav();
                return;
            }

            RebaixoInfo? r = _category is "CORREDORES" or "CONFIG" ? null : _current;
            MFRebaixoHighlight.Clear();
            if (r is not null && Doc is not null)
            {
                // Todos os selecionados (Ctrl/Shift na lista ou no monitor), o atual primeiro.
                List<RebaixoInfo> all = SelectedRebaixos();
                if (!all.Contains(r))
                    all.Insert(0, r);
                foreach (RebaixoInfo x in all)
                {
                    if (x.Band.Count >= 2)
                        MFRebaixoHighlight.Show(x.Band, append: true);
                    else
                        MFRebaixoHighlight.ShowLine(x.Path, false, append: true); // sem a faixa do meio-fio: linha no eixo
                }
            }
            Autodesk.AutoCAD.ApplicationServices.Core.Application.UpdateScreen();
            Doc?.Editor.UpdateScreen();
        }
        catch
        {
            // Destaque e so visual: nao atrapalha o painel.
        }
    }

    private List<RebaixoInfo> SelectedRebaixos() =>
        _list.SelectedItems.OfType<WC.ListViewItem>().Select(i => (i.Tag as Row)?.Data).OfType<RebaixoInfo>().ToList();

    /// <summary>Ctrl ou Shift apertado: o clique no monitor soma/tira da selecao (13/11/2026).</summary>
    private static bool AddToSelection => (WI.Keyboard.Modifiers & (WI.ModifierKeys.Control | WI.ModifierKeys.Shift)) != 0;

    private int CountFor(string category) => category switch
    {
        "REBAIXOS" => _items.Count,
        "TRAVESSIAS" => _travs.Count,
        "CORREDORES" => _corridors.Count,
        "AVISOS" => _warnings.Count,
        _ => -1
    };

    private void FillCategories()
    {
        _categoryBar.Children.Clear();
        foreach ((string id, string icon, string title) in Categories)
        {
            int count = CountFor(id);
            WC.StackPanel content = new() { Orientation = WC.Orientation.Horizontal };
            content.Children.Add(new WC.Image { Source = IconOf(icon), Width = 18, Height = 18 });
            content.Children.Add(new WC.TextBlock
            {
                Text = " " + title + (count >= 0 ? $" ({count})" : ""),
                Foreground = id == "AVISOS" && _warnings.Any(w => w.Serious) ? ToolTheme.Brush(230, 150, 30) : T.Text,
                VerticalAlignment = SW.VerticalAlignment.Center
            });

            bool selected = id == _category;
            WC.Button button = new()
            {
                Content = content,
                ToolTip = title,
                Padding = new SW.Thickness(5, 2, 7, 2),
                Margin = new SW.Thickness(0, 0, 2, 0),
                Background = selected ? T.Selected : WM.Brushes.Transparent,
                BorderBrush = selected ? T.Accent : WM.Brushes.Transparent,
                BorderThickness = new SW.Thickness(0, 0, 0, 2)
            };
            string cat = id;
            button.Click += (_, _) => SelectCategory(cat);
            _categoryBar.Children.Add(button);
        }

        // Tema claro/escuro (o mesmo do painel viario), trocado aqui mesmo.
        WC.TextBlock theme = Link(T.IsDarkTheme ? "Tema claro" : "Tema escuro", () => SetTheme(!T.IsDarkTheme),
            "Troca o tema da janela (claro/escuro). Vale tambem para as outras janelas do plugin ao reabrir.");
        theme.Margin = new SW.Thickness(18, 0, 0, 0);
        theme.VerticalAlignment = SW.VerticalAlignment.Center;
        _categoryBar.Children.Add(theme);
    }

    private void SelectCategory(string id)
    {
        _category = id;
        _tab = "Propriedades";
        FillCategories();
        FillList();
        BuildTabs();
    }

    private void SelectTab(string tab)
    {
        if (_category is not ("REBAIXOS" or "AVISOS"))
            SelectCategory("REBAIXOS");
        _tab = tab;
        BuildTabs();
    }

    // ------------------------------------------------------------------
    // Lista
    // ------------------------------------------------------------------

    private sealed class Row
    {
        public string Icon { get; init; } = "generico";
        public string[] Cells { get; init; } = Array.Empty<string>();
        public object? Data { get; init; }
    }

    private sealed class RowView
    {
        public RowView(Row row, WM.ImageSource icon)
        {
            IconImage = icon;
            string[] c = row.Cells;
            string At(int i) => c.Length > i ? c[i] : "";
            C0 = At(0);
            C1 = At(1);
            C2 = At(2);
            C3 = At(3);
            C4 = At(4);
            C5 = At(5);
            C6 = At(6);
            C7 = At(7);
        }

        public WM.ImageSource IconImage { get; }
        public string C0 { get; }
        public string C1 { get; }
        public string C2 { get; }
        public string C3 { get; }
        public string C4 { get; }
        public string C5 { get; }
        public string C6 { get; }
        public string C7 { get; }
    }

    private void FillList()
    {
        string filter = _find.Text.Trim();
        bool Match(params string[] s) => filter.Length == 0 || s.Any(x => x.Contains(filter, StringComparison.OrdinalIgnoreCase));

        string[] headers;
        double[] widths;
        List<Row> rows;

        switch (_category)
        {
            case "CORREDORES":
                headers = new[] { "Corredor", "Baselines", "Regions", "Regions com MF", "Rebaixos" };
                widths = new[] { 200.0, 70, 70, 100, 70 };
                rows = _corridors.Where(c => Match(c.Name)).Select(c => new Row
                {
                    Icon = "corredor",
                    Data = c,
                    Cells = new[] { c.Name, c.Baselines.ToString(), c.Regions.ToString(), c.MfRegions.ToString(), c.Rebaixos.ToString() }
                }).ToList();
                break;

            case "AVISOS":
                headers = new[] { "Rebaixo", "Aviso", "Referencia" };
                widths = new[] { 150.0, 330, 260 };
                rows = _warnings.Where(w => Match(w.Text, w.Reference, w.Item?.Label ?? "", w.Item?.CorridorName ?? "")).Select(w => new Row
                {
                    Icon = w.Serious ? "aviso" : "ajuda",
                    Data = w,
                    Cells = new[] { w.Item is null ? "(desenho)" : $"{w.Item.Label} ({w.Item.CorridorName})", w.Text, w.Reference }
                }).ToList();
                break;

            case "TRAVESSIAS":
                headers = new[] { "Travessia", "Tipo", "Altura", "Plataforma", "Rampas", "Sarjeta", "Volume", "Uniao", "Desnivel MF" };
                widths = new[] { 190.0, 90, 70, 75, 65, 95, 70, 100, 85 };
                rows = TravRows(s => Match(s));
                break;

            case "CONFIG":
                headers = new[] { "Opcao", "Valor" };
                widths = new[] { 240.0, 160 };
                rows = new List<Row>
                {
                    new() { Icon = "config", Data = "margem", Cells = new[] { "Trecho mostrado antes/depois do rebaixo", N(_settings.PainelMargem, "0.#") + " m" } },
                    new() { Icon = "config", Data = "altura", Cells = new[] { "Ultima altura livre final (MFREBAIXO)", Cm(_settings.UltimaAlturaFinal) } },
                    new() { Icon = "config", Data = "reducao", Cells = new[] { "Ultima reducao (MFREBAIXO)", Cm(_settings.UltimaReducao) } }
                };
                break;

            default:
                headers = new[] { "Rebaixo", "Corredor", "Lado", "Comprimento", "Altura final", "Rampa entrada", "Rampa saida", "Avisos" };
                widths = new[] { 160.0, 150, 70, 85, 80, 90, 90, 50 };
                rows = _items.Where(r => Match(r.Label, r.Stations, r.CorridorName, r.BaselineName, r.RegionName)).Select(r =>
                {
                    int w = _warnings.Count(x => ReferenceEquals(x.Item, r));
                    bool serious = _warnings.Any(x => ReferenceEquals(x.Item, r) && x.Serious);
                    return new Row
                    {
                        Icon = serious ? "aviso" : "rebaixo",
                        Data = r,
                        Cells = new[]
                        {
                            r.Label, r.CorridorName, r.SideLabel, N(r.LoweredLength, "0.00") + " m",
                            Cm(r.FinalHeight), SideCell(r, true), SideCell(r, false), w == 0 ? "" : w.ToString()
                        }
                    };
                }).ToList();
                break;
        }

        var view = new WC.GridView();
        for (int i = 0; i < headers.Length; i++)
        {
            var col = new WC.GridViewColumn { Header = headers[i], Width = widths[i] };
            if (i == 0)
            {
                var sp = new SW.FrameworkElementFactory(typeof(WC.StackPanel));
                sp.SetValue(WC.StackPanel.OrientationProperty, WC.Orientation.Horizontal);
                var img = new SW.FrameworkElementFactory(typeof(WC.Image));
                img.SetBinding(WC.Image.SourceProperty, new SW.Data.Binding("IconImage"));
                img.SetValue(SW.FrameworkElement.WidthProperty, 16.0);
                img.SetValue(SW.FrameworkElement.HeightProperty, 16.0);
                img.SetValue(SW.FrameworkElement.MarginProperty, new SW.Thickness(0, 0, 5, 0));
                sp.AppendChild(img);
                var tb = new SW.FrameworkElementFactory(typeof(WC.TextBlock));
                tb.SetBinding(WC.TextBlock.TextProperty, new SW.Data.Binding("C0"));
                tb.SetValue(SW.FrameworkElement.VerticalAlignmentProperty, SW.VerticalAlignment.Center);
                sp.AppendChild(tb);
                col.CellTemplate = new SW.DataTemplate { VisualTree = sp };
            }
            else
            {
                col.DisplayMemberBinding = new SW.Data.Binding($"C{i}");
            }

            view.Columns.Add(col);
        }

        _list.View = view;
        _list.Items.Clear();
        WC.ListViewItem? keep = null;
        foreach (Row row in rows)
        {
            var item = new WC.ListViewItem { Content = new RowView(row, IconOf(row.Icon)), Tag = row };
            _list.Items.Add(item);
            if ((row.Data is RebaixoInfo r && ReferenceEquals(r, _current) && _category == "REBAIXOS") ||
                (row.Data is CorridorSummary c && ReferenceEquals(c, _currentCorridor)) ||
                (row.Data is TravessiaView tv && ReferenceEquals(tv, _currentTrav)))
            {
                keep = item;
            }
        }

        if (keep is not null)
        {
            _list.SelectedItem = keep;
            _list.ScrollIntoView(keep);
        }
    }

    private object? SelectedData => (_list.SelectedItem as WC.ListViewItem)?.Tag is Row r ? r.Data : null;

    private void OnRowSelected()
    {
        switch (SelectedData)
        {
            case RebaixoInfo r:
                if (!ReferenceEquals(_current, r))
                    _secMark = null;
                _current = r;
                break;
            case RebaixoWarning { Item: not null } w:
                _current = w.Item;
                break;
            case CorridorSummary c:
                _currentCorridor = c;
                break;
            case TravessiaView t:
                FollowTrav(t);
                break;
        }

        BuildTabs();
        RenderGraphic();
        HighlightCurrent();
    }

    // ------------------------------------------------------------------
    // Vista grafica: planta geral ou planta do rebaixo
    // ------------------------------------------------------------------

    private WC.Button ModeButton(string mode, string icon, string text, string tip)
    {
        bool active = Mode == mode;
        WC.StackPanel content = new() { Orientation = WC.Orientation.Horizontal };
        content.Children.Add(new WC.Image { Source = IconOf(icon), Width = 14, Height = 14 });
        content.Children.Add(new WC.TextBlock { Text = " " + text, Foreground = T.Text, FontSize = 11, VerticalAlignment = SW.VerticalAlignment.Center });
        WC.Button b = new()
        {
            Content = content,
            ToolTip = tip,
            Padding = new SW.Thickness(6, 1, 8, 1),
            Margin = new SW.Thickness(2, 1, 0, 1),
            Background = active ? T.Selected : WM.Brushes.Transparent,
            BorderBrush = active ? T.Accent : WM.Brushes.Transparent,
            BorderThickness = new SW.Thickness(0, 0, 0, 2)
        };
        b.Click += (_, _) => SetMode(mode);
        return b;
    }

    private void BuildViewToggles()
    {
        _viewToggles.Children.Clear();
        _viewToggles.Children.Add(ModeButton("GERAL", "mapa", "Planta geral", "Todos os corredores e rebaixos do desenho; clique num rebaixo para selecionar, duplo clique para abrir"));
        _viewToggles.Children.Add(ModeButton("PLANTA", "planta", "Planta do rebaixo", "Trecho do corredor do rebaixo selecionado, colorido pelos codes"));
        _viewToggles.Children.Add(ModeButton("PERFIL", "corte", "Perfil", "Perfil ao longo do meio-fio: topo do meio-fio e sarjeta, com as rampas e o trecho rebaixado"));
        _viewToggles.Children.Add(ModeButton("SECAO", "secoes", "Secao", "Secao transversal do meio-fio numa estaca do rebaixo, comparada com a secao normal"));
        _viewToggles.Children.Add(ModeButton("3D", "solido3d", "3D", "Trecho em 3D: arraste para girar, roda do mouse para aproximar, clique numa face para ver as medidas"));

        if (Mode == "SECAO")
        {
            _viewToggles.Children.Add(Sep());
            _viewToggles.Children.Add(Link("\u25C0 anterior", () => StepSection(-1), "Secao anterior do corredor"));
            _viewToggles.Children.Add(Link("proxima \u25B6", () => StepSection(+1), "Proxima secao do corredor"));
            _viewToggles.Children.Add(Sep());
            _viewToggles.Children.Add(Link("elevacao do topo", ToggleSectionTop, "Mostra a elevacao do topo do meio-fio em todas as secoes. Para outro ponto, clique nele na vista (clique de novo para tirar).", _secShowTop));
            if (_secPins.Count > 0 || _secShowTop)
                _viewToggles.Children.Add(Link("limpar pontos", ClearSectionPins, "Tira as elevacoes dos pontos clicados"));
        }

        if (Mode == "3D")
        {
            _viewToggles.Children.Add(Sep());
            _viewToggles.Children.Add(Link("so o trecho", () => Set3DAll(false), "3D so do trecho em volta do rebaixo selecionado (os outros rebaixos do trecho tambem aparecem coloridos)", !_tudo3D));
            _viewToggles.Children.Add(Link("tudo", () => Set3DAll(true), "3D de todos os corredores com todos os rebaixos; clicar num rebaixo da lista leva a vista ate ele", _tudo3D));
            _viewToggles.Children.Add(Sep());
            _viewToggles.Children.Add(Link("enquadrar", FitAll3D, "Mostrar tudo o que esta no 3D"));
            _viewToggles.Children.Add(Link("ir ao rebaixo", () => { if (_current is RebaixoInfo cur) Focus3D(cur); }, "Leva a vista ate o rebaixo selecionado"));
            _viewToggles.Children.Add(Link("topo", () => View3D(89), "Olhar de cima"));
            _viewToggles.Children.Add(Link("frente", () => View3D(6), "Olhar de frente, na altura da pista"));
            _viewToggles.Children.Add(Link("inclinada", () => View3D(32), "Vista inclinada"));
            _viewToggles.Children.Add(Sep());
            foreach (double ex in new[] { 1.0, 3.0, 10.0 })
            {
                double exx = ex;
                _viewToggles.Children.Add(Link($"altura {ex:0}x", () =>
                {
                    _exagero3D = exx;
                    _key3D = null;
                    BuildViewToggles();
                    RenderGraphic();
                }, "Exagero vertical do 3D", Math.Abs(_exagero3D - ex) < 1e-6));
            }
        }

        if (Mode != "GERAL")
        {
            _viewToggles.Children.Add(Sep());
            foreach (double m in new[] { 3.0, 6.0, 15.0 })
            {
                double mm = m;
                _viewToggles.Children.Add(Link($"+{m:0} m", () =>
                {
                    _settings.PainelMargem = mm;
                    SaveSettings();
                    _modelKey = null;
                    _modelsKey3D = null;
                    BuildViewToggles();
                    RenderGraphic();
                }, "Trecho mostrado antes e depois do rebaixo", Math.Abs(_settings.PainelMargem - m) < 1e-6));
            }
        }

        _viewToggles.Children.Add(Sep());
        // Abre no SOLTAR do botao: aberto no MouseDown, o MouseUp que vem em seguida caia
        // fora do popup (StaysOpen = false) e o fechava na hora.
        WC.TextBlock textos = Link("Textos \u25BE", () => { }, "Escolher quais textos aparecem na vista e na barra de baixo");
        textos.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_textPopup?.IsOpen == true)
            {
                _textPopup.IsOpen = false;
                return;
            }

            // Clique no proprio link com o menu aberto: o MouseDown ja fechou; nao reabre.
            if ((DateTime.Now - _textPopupClosed).TotalMilliseconds < 250)
                return;
            ShowTextOptions(textos);
        };
        _viewToggles.Children.Add(textos);
    }

    // ------------------------------------------------------------------
    // Textos da vista (liga/desliga)
    // ------------------------------------------------------------------

    /// <summary>Chave, grupo, texto e dica de cada texto que pode ser ligado/desligado.</summary>
    private static readonly (string Key, string Group, string Text, string Tip)[] TextOptions =
    {
        ("CODIGO", "Etiqueta do rebaixo", "Codigo (R01, R02...)", "Codigo automatico do rebaixo"),
        ("NOME", "Etiqueta do rebaixo", "Nome", "Nome dado na aba Propriedades"),
        ("ESTACAS", "Etiqueta do rebaixo", "Estacas", "Estacas inicial e final do trecho rebaixado"),
        ("TODOS", "Etiqueta do rebaixo", "Em todos os rebaixos", "Desligado: etiqueta so no rebaixo selecionado"),
        ("CHAMADA", "Etiqueta do rebaixo", "Linha de chamada", "Linha ligando a etiqueta ao rebaixo (com a etiqueta afastada, aparece sempre)"),
        ("TRAVESSIAS", "Etiqueta da travessia", "Etiqueta das travessias (T01 R19-R20)", "Codigo e rebaixos de cada travessia na planta (arrastavel)"),
        ("CORREDOR", "Planta", "Nome do corredor", "Nome do corredor ao longo do eixo (planta geral)"),
        ("BASELINE", "Planta", "Nome das baselines", "Nome de cada baseline ao longo do eixo (planta geral)"),
        ("MARCOS", "Planta", "Marcos S0-S3", "Inicio/fim das rampas e do trecho rebaixado (planta do rebaixo)"),
        ("LEGENDA", "Planta", "Legenda", "Cores da vista"),
        ("ESCALA", "Planta", "Escala grafica", "Barra de escala no canto"),
        ("GRADE", "Planta", "Grade na secao", "Grade com as elevacoes (esquerda) e o afastamento do eixo (embaixo) na vista Secao"),
        ("COTAS", "Planta", "Cotas na secao", "Cotas do meio-fio e da sarjeta na vista Secao: altura, peca, topo, largura e caimento da sarjeta (os textos podem ser arrastados)"),
        ("RESUMO", "Barra de baixo", "Resumo", "Quantidade de rebaixos / dados do rebaixo selecionado"),
        ("CURSOR", "Barra de baixo", "O que esta sob o cursor", "Rebaixo, corredor ou secao sob o mouse")
    };

    private WC.Primitives.Popup? _textPopup;
    private DateTime _textPopupClosed = DateTime.MinValue;

    private bool Show(string key) => !_settings.PainelTextosOcultos.Contains(key);

    private void SetShow(string key, bool on)
    {
        _settings.PainelTextosOcultos.RemoveAll(x => x == key);
        if (!on)
            _settings.PainelTextosOcultos.Add(key);
        SaveSettings();
        if (!Show("CURSOR"))
            _coords.Text = "";
        RenderGraphic();
    }

    private void ShowTextOptions(SW.UIElement target)
    {
        WC.StackPanel list = new() { Margin = new SW.Thickness(10, 6, 10, 8) };
        List<WC.CheckBox> boxes = new();
        string? group = null;
        foreach ((string key, string g, string text, string tip) in TextOptions)
        {
            if (g != group)
            {
                group = g;
                list.Children.Add(new WC.TextBlock { Text = g, Foreground = T.Muted, FontSize = 11, FontWeight = SW.FontWeights.Bold, Margin = new SW.Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 2) });
            }

            WC.CheckBox box = new() { Content = text, IsChecked = Show(key), ToolTip = tip, Foreground = T.Text, Margin = new SW.Thickness(4, 2, 0, 2), Tag = key };
            string k = key;
            box.Click += (_, _) => SetShow(k, box.IsChecked == true);
            boxes.Add(box);
            list.Children.Add(box);
        }

        void SetAll(Func<string, bool> on)
        {
            _settings.PainelTextosOcultos = TextOptions.Select(o => o.Key).Where(k => !on(k)).ToList();
            foreach (WC.CheckBox b in boxes)
                b.IsChecked = on((string)b.Tag);
            SaveSettings();
            if (!Show("CURSOR"))
                _coords.Text = "";
            RenderGraphic();
        }

        WC.StackPanel quick = new() { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 10, 0, 0) };
        quick.Children.Add(Link("Tudo", () => SetAll(_ => true), "Ligar todos os textos"));
        quick.Children.Add(Link("Nada", () => SetAll(_ => false), "Desligar todos os textos"));
        quick.Children.Add(Link("Padrao", () => SetAll(k => k is not ("ESTACAS" or "BASELINE")), "Codigo, nome, corredor, marcos, legenda, escala e barra"));
        quick.Children.Add(Link("Repor etiquetas", ResetTags, "Etiquetas arrastadas voltam para a posicao automatica"));
        list.Children.Add(quick);

        if (_textPopup is not null)
            _textPopup.IsOpen = false;
        var popup = new WC.Primitives.Popup
        {
            PlacementTarget = target,
            Placement = WC.Primitives.PlacementMode.Top,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = new WC.Border { Background = T.Pane, BorderBrush = T.Line, BorderThickness = new SW.Thickness(1), Child = list }
        };
        popup.Closed += (_, _) => _textPopupClosed = DateTime.Now;
        _textPopup = popup;
        popup.IsOpen = true;
    }

    private void SetMode(string mode)
    {
        _settings.PainelModo = mode;
        SaveSettings();
        _zoom = 1;
        _panX = _panY = 0;
        BuildViewToggles();
        ShowView();
        RenderGraphic();
    }

    private void ShowView()
    {
        bool is3D = Mode == "3D";
        _plan.Visibility = is3D ? SW.Visibility.Collapsed : SW.Visibility.Visible;
        _host3D.Visibility = is3D ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _coords.Text = "";
    }

    private void SaveSettings()
    {
        try
        {
            // Estado mudado pelo comando (MFTRAVESSIAPLANTA) sem o painel: nao volta o valor velho.
            _settings.TravessiaPlantaOculta = MFRebaixoSettingsStore.Load().TravessiaPlantaOculta;
            MFRebaixoSettingsStore.Save(_settings);
        }
        catch
        {
            // Preferencia nao gravada: segue so nesta sessao.
        }
    }

    private RebaixoModel? CurrentModel()
    {
        RebaixoInfo? r = _current;
        if (r is null || Doc is not Document doc)
            return null;

        string key = $"{r.CorridorId.Handle.Value}|{r.SetName}|{N(r.S0)}|{N(r.S3)}|{N(_settings.PainelMargem)}";
        if (_model is not null && key == _modelKey)
            return _model;

        try
        {
            using (doc.LockDocument())
                _model = MFRebaixoData.Model(doc.Database, r, _settings.PainelMargem);
            _modelKey = key;
            _key3D = null; // modelo novo: o 3D e refeito
        }
        catch (System.Exception ex)
        {
            _model = null;
            _modelKey = null;
            _modelsKey3D = null;
            Say("Erro ao ler o corredor: " + ex.Message);
        }

        return _model;
    }

    private void RenderGraphic()
    {
        RebaixoModel? model = Mode == "GERAL" ? null : CurrentModel();
        RenderPlan();

        RebaixoInfo? r = _current;
        _graphicInfo.Text = !Show("RESUMO") ? "" : Mode == "GERAL"
            ? $"{_items.Count} rebaixo(s) em {_curbs.Count} trecho(s) de meio-fio" + (r is null ? "" : $"   |   selecionado: {r.Label}")
            : r is null
                ? "Nenhum rebaixo selecionado."
                : $"{r.Label}   {r.CorridorName} / {r.BaselineName}   lado {r.SideLabel.ToLowerInvariant()}   rampa {N(r.S0, "0.00")}-{N(r.S1, "0.00")}   rebaixado {N(r.S1, "0.00")}-{N(r.S2, "0.00")}   rampa {N(r.S2, "0.00")}-{N(r.S3, "0.00")}" +
                  (model is null ? "" : $"   ({model.Sections.Count} secoes)");
    }

    private SW.Point ToScreen(double x, double y) => new(_ox + ((x - _cx) * _scale), _oy - ((y - _cy) * _scale));

    private (double X, double Y) ToWorld(SW.Point p) => (_cx + ((p.X - _ox) / _scale), _cy - ((p.Y - _oy) / _scale));

    private void RenderPlan()
    {
        switch (Mode)
        {
            case "GERAL":
                RenderOverview();
                break;
            case "PERFIL":
                RenderProfile();
                break;
            case "SECAO":
                RenderCross();
                break;
            case "3D":
                Render3D();
                break;
            default:
                RenderDetail();
                break;
        }
    }

    // ------------------------------------------------------------------
    // Planta geral
    // ------------------------------------------------------------------

    private static readonly WM.Brush HaloBrush = ToolTheme.Brush(40, 42, 46, 215);
    private static readonly WM.Brush RebaixoBrush = ToolTheme.Brush(225, 45, 60);
    private static readonly WM.Brush WarnBrush = ToolTheme.Brush(240, 150, 30);
    private static readonly WM.Brush RampBrush = ToolTheme.Brush(245, 160, 40);
    private static readonly WM.Brush CurbBrush = ToolTheme.Brush(196, 198, 204);
    private static readonly WM.Brush SelectedBrush = ToolTheme.Brush(255, 205, 60);
    private static readonly WM.Brush DarkText = ToolTheme.Brush(25, 25, 25);

    private static (string Corridor, string Baseline) SplitName(string name)
    {
        int k = name.IndexOf(" / ", StringComparison.Ordinal);
        return k < 0 ? (name, "") : (name[..k], name[(k + 3)..]);
    }

    private bool Inside(SW.Rect r) => r.Left >= 0 && r.Top >= 0 && r.Right <= _plan.ActualWidth && r.Bottom <= _plan.ActualHeight;

    /// <summary>Coloca o elemento perto de anchor na primeira posicao livre (sem sobrepor outros textos).</summary>
    private SW.Rect? Place(SW.FrameworkElement el, SW.Point anchor, bool force)
    {
        el.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = el.DesiredSize.Width, h = el.DesiredSize.Height;
        SW.Vector[] offsets =
        {
            new(10, -h - 6), new(10, 6), new(-w - 10, -h - 6), new(-w - 10, 6),
            new(-w / 2, -h - 12), new(-w / 2, 12), new(18, -h / 2), new(-w - 18, -h / 2),
            new(14, -h - 22), new(-w - 14, -h - 22), new(14, 22), new(-w - 14, 22)
        };
        foreach (SW.Vector o in offsets)
        {
            SW.Rect r = new(anchor.X + o.X, anchor.Y + o.Y, w, h);
            if (Inside(r) && !_labelRects.Any(x => x.IntersectsWith(r)))
                return Put(el, r);
        }

        return force ? Put(el, new SW.Rect(anchor.X + offsets[0].X, anchor.Y + offsets[0].Y, w, h)) : null;
    }

    private SW.Rect Put(SW.FrameworkElement el, SW.Rect r)
    {
        WC.Canvas.SetLeft(el, r.Left);
        WC.Canvas.SetTop(el, r.Top);
        _plan.Children.Add(el);
        _labelRects.Add(r);
        return r;
    }

    private static SW.Point Nearest(SW.Rect r, SW.Point p) =>
        new(Math.Clamp(p.X, r.Left, r.Right), Math.Clamp(p.Y, r.Top, r.Bottom));

    /// <summary>Texto ao longo da linha (girado, sempre de pe), com fundo escuro.</summary>
    private void AlongLabel(string text, List<SW.Point> line, double size, WM.Brush fg)
    {
        if (line.Count < 2)
            return;

        // Ponto no meio do comprimento visivel.
        double total = 0;
        for (int k = 1; k < line.Count; k++)
            total += (line[k] - line[k - 1]).Length;
        double half = total / 2, run = 0;
        SW.Point at = line[0];
        SW.Vector dir = line[1] - line[0];
        for (int k = 1; k < line.Count; k++)
        {
            double seg = (line[k] - line[k - 1]).Length;
            if (run + seg >= half && seg > 1e-6)
            {
                dir = line[k] - line[k - 1];
                at = line[k - 1] + (dir * ((half - run) / seg));
                break;
            }

            run += seg;
        }

        double angle = Math.Atan2(dir.Y, dir.X) * 180.0 / Math.PI;
        if (angle > 90) angle -= 180;
        if (angle < -90) angle += 180;

        var t = new WC.TextBlock
        {
            Text = text,
            Foreground = fg,
            FontSize = size,
            Background = HaloBrush,
            Padding = new SW.Thickness(3, 0, 3, 0),
            IsHitTestVisible = false,
            RenderTransformOrigin = new SW.Point(0.5, 0.5),
            RenderTransform = new WM.RotateTransform(angle)
        };
        t.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = t.DesiredSize.Width, h = t.DesiredSize.Height;
        if (w > total * 0.9)
            return; // nao cabe ao longo da linha visivel

        // Caixa que envolve o texto girado.
        double a = Math.Abs(angle * Math.PI / 180.0);
        double bw = (w * Math.Cos(a)) + (h * Math.Sin(a)), bh = (w * Math.Sin(a)) + (h * Math.Cos(a));
        SW.Rect box = new(at.X - (bw / 2), at.Y - (bh / 2), bw, bh);
        if (!Inside(box) || _labelRects.Any(x => x.IntersectsWith(box)))
            return;

        WC.Canvas.SetLeft(t, at.X - (w / 2));
        WC.Canvas.SetTop(t, at.Y - (h / 2));
        _plan.Children.Add(t);
        _labelRects.Add(box);
    }

    /// <summary>Parte da polilinha que aparece na tela (pontos de tela).</summary>
    private List<SW.Point> VisiblePart(List<Point3d> pts, double w, double h)
    {
        List<SW.Point> best = new(), cur = new();
        foreach (Point3d p in pts)
        {
            SW.Point s = ToScreen(p.X, p.Y);
            if (s.X >= 0 && s.Y >= 0 && s.X <= w && s.Y <= h)
            {
                cur.Add(s);
            }
            else
            {
                if (cur.Count > best.Count)
                    best = cur;
                cur = new List<SW.Point>();
            }
        }

        return cur.Count > best.Count ? cur : best;
    }

    /// <summary>
    /// Legenda de cores no canto de cima da vista: caixa com fundo semitransparente, sempre por cima do
    /// desenho (antes o meio-fio passava por cima do texto; 13/11/2026). Reserva o canto para os rotulos.
    /// </summary>
    private void ColorLegend(IEnumerable<(string Text, WM.Brush Brush)> items)
    {
        WC.StackPanel stack = new();
        foreach ((string text, WM.Brush brush) in items)
        {
            WC.StackPanel row = new() { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 1, 0, 1) };
            row.Children.Add(new WS.Rectangle { Width = 14, Height = 8, Fill = brush, Stroke = ToolTheme.GraphicLine, StrokeThickness = 0.5, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 6, 0) });
            row.Children.Add(new WC.TextBlock { Text = text, FontSize = 11, Foreground = ToolTheme.GraphicText, VerticalAlignment = SW.VerticalAlignment.Center });
            stack.Children.Add(row);
        }

        WC.Border box = new()
        {
            Child = stack,
            Background = ToolTheme.Brush(30, 32, 36, 215),
            BorderBrush = ToolTheme.GraphicLine,
            BorderThickness = new SW.Thickness(0.5),
            Padding = new SW.Thickness(6, 4, 8, 4),
            IsHitTestVisible = false
        };
        box.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
        WC.Canvas.SetLeft(box, 6);
        WC.Canvas.SetTop(box, 6);
        WC.Panel.SetZIndex(box, 1000);
        _plan.Children.Add(box);
        _labelRects.Add(new SW.Rect(0, 0, box.DesiredSize.Width + 12, box.DesiredSize.Height + 12));
    }
    /// <summary>Planta geral: baselines dos corredores (com nomes) e os rebaixos identificados por codigo e nome.</summary>
    private void RenderOverview()
    {
        _plan.Children.Clear();
        _labelRects.Clear();
        double w = _plan.ActualWidth, h = _plan.ActualHeight;
        if (w < 20 || h < 20 || !_plan.IsVisible)
            return;

        // Enquadra pelos corredores inteiros; sem eles, pelos meios-fios; sem eles, pelas baselines.
        if (_stripBounds is null)
        {
            List<Point3d> all = _strips.SelectMany(run => run.SelectMany(sec => sec.Subassemblies.SelectMany(a => a.Links.SelectMany(l => l.Points)))).ToList();
            if (all.Count == 0)
                all = _curbs.SelectMany(c => c.Band.SelectMany(e => new[] { e.Inner, e.Outer })).Concat(_items.SelectMany(r => r.Path)).ToList();
            if (all.Count == 0)
                all = _overview.SelectMany(o => o.Points).ToList();
            if (all.Count > 0)
                _stripBounds = (all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y));
        }
        if (_stripBounds is not { } fit)
        {
            _scale = 0;
            PlanLabel("Nenhum corredor no desenho.", 10, 10, 12);
            return;
        }
        double minX = fit.MinX, maxX = fit.MaxX, minY = fit.MinY, maxY = fit.MaxY;
        _scale = 0.9 * Math.Min(w / Math.Max(maxX - minX, 1e-6), h / Math.Max(maxY - minY, 1e-6)) * _zoom;
        _cx = ((minX + maxX) / 2.0) + _panX;
        _cy = ((minY + maxY) / 2.0) + _panY;
        _ox = w / 2.0;
        _oy = h / 2.0;

        // Legenda e escala primeiro: reservam o espaco dos cantos.
        if (Show("LEGENDA"))
            ColorLegend(new[] { ("rampa do rebaixo", RampBrush), ("trecho rebaixado", RebaixoBrush), ("selecionado", SelectedBrush), ("meio-fio", CurbBrush), ("sarjeta", (WM.Brush)new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Sarjeta", "Top" }).Color)), ("calcada", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Calcada" }).Color)), ("pista", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Top" }).Color)) });        if (Show("ESCALA"))
        {
            double step = NiceStep(Math.Max(w, h) / _scale / 8.0);
            double len = step * _scale;
            _plan.Children.Add(new WS.Line { X1 = w - len - 14, Y1 = h - 12, X2 = w - 14, Y2 = h - 12, Stroke = ToolTheme.GraphicText, StrokeThickness = 2, IsHitTestVisible = false });
            PlanLabel($"{step:0.##} m", w - len - 14, h - 28, 10);
            _labelRects.Add(new SW.Rect(w - len - 20, h - 30, len + 20, 30));
        }

        // Corredores inteiros em planta (mesmas faixas da planta do rebaixo).
        if (_strips.Count > 0)
            DrawStrips(_strips);

        // Baselines: so referencia (tracejado fino). O que identifica o rebaixo e o meio-fio.
        AcadDb.ObjectId? selCorridor = _current?.CorridorId;
        WM.Brush baseBrush = ToolTheme.Brush(120, 123, 128, 150);
        foreach ((AcadDb.ObjectId id, string _, List<Point3d> pts) in _overview)
        {
            var line = new WS.Polyline { Stroke = baseBrush, StrokeThickness = 0.8, StrokeDashArray = new WM.DoubleCollection { 8, 5 }, IsHitTestVisible = false };
            foreach (Point3d p in pts)
                line.Points.Add(ToScreen(p.X, p.Y));
            _plan.Children.Add(line);
        }

        // Meios-fios reais (sarjeta + MF) de todos os corredores; os do corredor selecionado mais claros.
        WM.Brush curbDim = ToolTheme.Brush(150, 153, 160);
        foreach ((AcadDb.ObjectId id, List<(double Station, Point3d Inner, Point3d Outer)> band) in _curbs.Where(_ => _strips.Count == 0))
        {
            bool mine = selCorridor is AcadDb.ObjectId sid && sid == id;
            WM.Brush b = mine ? CurbBrush : curbDim;
            if (BandPolygon(band, b, b, mine ? 1.4 : 1.0) is WS.Polygon curb)
                _plan.Children.Add(curb);
        }

        // Rebaixos: em cima do proprio meio-fio, rampas e trecho rebaixado em cores; o selecionado por ultimo.
        foreach (RebaixoInfo r in _items.OrderBy(x => ReferenceEquals(x, _current)))
            DrawRebaixo(r, ReferenceEquals(r, _current), 3.5);

        // Travessias reservam o lugar delas: nenhuma etiqueta de rebaixo cai em cima (13/11/2026).
        ReserveTravAreas();

        // Etiquetas dos rebaixos: o selecionado primeiro (sempre aparece), depois os demais na ordem.
        bool showCode = Show("CODIGO"), showName = Show("NOME"), showStations = Show("ESTACAS");
        foreach (RebaixoInfo r in _items.OrderBy(x => ReferenceEquals(x, _current) ? 0 : 1).ThenBy(x => x.Code))
        {
            if (r.Path.Count == 0)
                continue;
            bool selected = ReferenceEquals(r, _current);
            if (!selected && !Show("TODOS"))
                continue;
            List<string> parts = new();
            if (showCode)
                parts.Add(r.Code);
            if (showName && r.CustomName.Length > 0)
                parts.Add(r.CustomName);
            if (showStations)
                parts.Add(r.Stations);
            if (parts.Count == 0)
                continue;
            bool serious = _warnings.Any(x => ReferenceEquals(x.Item, r) && x.Serious);
            Point3d mid = r.Path[r.Path.Count / 2];
            SW.Point anchor = ToScreen(mid.X, mid.Y);
            if (anchor.X < 0 || anchor.Y < 0 || anchor.X > w || anchor.Y > h)
                continue;

            WC.StackPanel content = new() { Orientation = WC.Orientation.Horizontal };
            for (int k = 0; k < parts.Count; k++)
            {
                bool bold = k == 0 && showCode;
                content.Children.Add(new WC.TextBlock { Text = (k == 0 ? "" : "  ") + parts[k], FontWeight = bold ? SW.FontWeights.Bold : SW.FontWeights.Normal, FontSize = selected ? 12 : bold ? 11 : 10.5, Foreground = DarkText });
            }

            var tag = new WC.Border
            {
                Child = content,
                Background = selected ? SelectedBrush : serious ? WarnBrush : RebaixoBrush,
                BorderBrush = DarkText,
                BorderThickness = new SW.Thickness(selected ? 1.5 : 0.8),
                CornerRadius = new SW.CornerRadius(3),
                Padding = new SW.Thickness(4, 1, 4, 1),
                Cursor = WI.Cursors.Hand,
                ToolTip = $"{r.Label}\n{r.CorridorName} / {r.BaselineName}, lado {r.SideLabel.ToLowerInvariant()}\n" +
                          $"estacas {r.Stations} (rebaixado {N(r.LoweredLength, "0.00")} m, total {N(r.TotalLength, "0.00")} m)\n" +
                          $"altura final {Cm(r.FinalHeight)}\nclique: selecionar   duplo clique: planta do rebaixo"
            };
            RebaixoInfo item = r;
            // Lado de fora (calcada): da borda da pista para o fundo do meio-fio, no meio do rebaixo.
            SW.Vector? outward = null;
            if (r.Band.Count >= 2)
            {
                var e0 = r.Band[r.Band.Count / 2];
                outward = ToScreen(e0.Outer.X, e0.Outer.Y) - ToScreen(e0.Inner.X, e0.Inner.Y);
            }
            // Arrastavel (posicao guardada no desenho); clique seleciona, duplo clique abre a planta do rebaixo.
            PlaceTag(tag, anchor, TagKey(r), selected, outward, e =>
            {
                SelectRebaixo(item);
                if (e.ClickCount == 2)
                    SetMode("PLANTA");
            });
        }

        // Travessias por cima dos rebaixos.
        DrawTravessiasPlan();
        DrawTravLabels();

        // Nomes dos corredores ao longo da baseline mais comprida de cada um (por ultimo: so onde sobra espaco).
        foreach (IGrouping<AcadDb.ObjectId, (AcadDb.ObjectId Corridor, string Name, List<Point3d> Points)> g in _overview.GroupBy(o => o.Corridor))
        {
            var visible = g.Select(o => (o.Name, Line: VisiblePart(o.Points, w, h))).Where(x => x.Line.Count > 1).ToList();
            if (visible.Count == 0)
                continue;
            var longest = visible.OrderByDescending(x => x.Line.Count).First();
            bool mine = selCorridor is AcadDb.ObjectId sid && sid == g.Key;
            if (Show("CORREDOR"))
                AlongLabel(SplitName(longest.Name).Corridor, longest.Line, mine ? 12 : 11, mine ? ToolTheme.GraphicText : ToolTheme.GraphicLine);
            if (Show("BASELINE"))
            {
                foreach (var (name, line) in visible)
                    AlongLabel(SplitName(name).Baseline, line, 9, ToolTheme.GraphicLine);
            }
        }
    }


    /// <summary>Poligono de tela de uma faixa (borda interna na ida, externa na volta).</summary>
    private WS.Polygon? BandPolygon(IReadOnlyList<(double Station, Point3d Inner, Point3d Outer)> band, WM.Brush fill, WM.Brush stroke, double thickness)
    {
        if (band.Count < 2)
            return null;
        var pg = new WS.Polygon { Fill = fill, Stroke = stroke, StrokeThickness = thickness, StrokeLineJoin = WM.PenLineJoin.Round, IsHitTestVisible = false };
        foreach ((_, Point3d inner, _) in band)
            pg.Points.Add(ToScreen(inner.X, inner.Y));
        for (int i = band.Count - 1; i >= 0; i--)
            pg.Points.Add(ToScreen(band[i].Outer.X, band[i].Outer.Y));
        return pg;
    }

    /// <summary>
    /// Desenha o rebaixo sobre o meio-fio real: rampas em laranja, trecho rebaixado em vermelho,
    /// contorno amarelo no selecionado. Sem a faixa lida do corredor, traco grosso no eixo.
    /// </summary>
    private void DrawRebaixo(RebaixoInfo r, bool selected, double thickness)
    {
        if (r.Band.Count < 2)
        {
            if (r.Path.Count == 0)
                return;
            var path = new WS.Polyline
            {
                Stroke = selected ? SelectedBrush : RebaixoBrush,
                StrokeThickness = thickness + 2,
                StrokeStartLineCap = WM.PenLineCap.Round,
                StrokeEndLineCap = WM.PenLineCap.Round,
                IsHitTestVisible = false
            };
            foreach (Point3d p in r.Path)
                path.Points.Add(ToScreen(p.X, p.Y));
            _plan.Children.Add(path);
            return;
        }

        if (selected && BandPolygon(r.Band, WM.Brushes.Transparent, SelectedBrush, thickness + 5) is WS.Polygon halo)
            _plan.Children.Add(halo);
        foreach ((double a, double b, WM.Brush brush) in new[] { (r.S0, r.S1, RampBrush), (r.S1, r.S2, RebaixoBrush), (r.S2, r.S3, RampBrush) })
        {
            if (BandPolygon(r.BandBetween(a, b), brush, brush, thickness) is WS.Polygon part)
                _plan.Children.Add(part);
        }
    }

    /// <summary>
    /// Faixas do corredor em planta (pista, sarjeta, meio-fio, calcada) entre secoes vizinhas,
    /// coloridas pelos codes dos links. Usado na planta do rebaixo e na planta geral.
    /// </summary>
    private void DrawStrips(IEnumerable<List<ModelSection>> runs)
    {
        List<(int Order, WM.Color Color, SW.Point[] Poly)> polys = new();
        foreach (List<ModelSection> sections in runs)
        {
            for (int k = 0; k + 1 < sections.Count; k++)
            {
                ModelSection a = sections[k], b = sections[k + 1];
                foreach ((long key, List<ModelLink> linksA) in a.Subassemblies)
                {
                    List<ModelLink>? linksB = b.Subassemblies.FirstOrDefault(x => x.Key == key).Links;
                    if (linksB is null)
                        continue;
                    int n = Math.Min(linksA.Count, linksB.Count);
                    for (int j = 0; j < n; j++)
                    {
                        ModelLink la = linksA[j], lb = linksB[j];
                        if (la.Points.Length < 2 || la.Points.Length != lb.Points.Length)
                            continue;
                        RebaixoStyle.Look look = RebaixoStyle.Of(la.Codes);
                        if (!look.Plan)
                            continue;
                        for (int p = 0; p + 1 < la.Points.Length; p++)
                        {
                            polys.Add((look.Order, look.Color, new[]
                            {
                                ToScreen(la.Points[p].X, la.Points[p].Y), ToScreen(la.Points[p + 1].X, la.Points[p + 1].Y),
                                ToScreen(lb.Points[p + 1].X, lb.Points[p + 1].Y), ToScreen(lb.Points[p].X, lb.Points[p].Y)
                            }));
                        }
                    }
                }
            }
        }

        Dictionary<WM.Color, WM.SolidColorBrush> brushes = new();
        foreach (var group in polys.GroupBy(x => (x.Order, x.Color)).OrderBy(x => x.Key.Order))
        {
            var geo = new WM.StreamGeometry { FillRule = WM.FillRule.Nonzero };
            using (WM.StreamGeometryContext ctx = geo.Open())
            {
                foreach (var item in group)
                {
                    ctx.BeginFigure(item.Poly[0], true, true);
                    ctx.PolyLineTo(item.Poly.Skip(1).ToList(), true, false);
                }
            }

            geo.Freeze();
            WM.Color color = group.Key.Color;
            if (!brushes.TryGetValue(color, out WM.SolidColorBrush? brush))
            {
                brush = new WM.SolidColorBrush(color);
                brush.Freeze();
                brushes[color] = brush;
            }

            _plan.Children.Add(new WS.Path { Data = geo, Fill = brush, Stroke = brush, StrokeThickness = 0.5, IsHitTestVisible = false });
        }
    }

    private void RenderDetail()
    {
        _plan.Children.Clear();
        double w = _plan.ActualWidth, h = _plan.ActualHeight;
        if (w < 20 || h < 20 || !_plan.IsVisible)
            return;

        RebaixoModel? model = CurrentModel();
        if (model is null || model.Sections.Count < 2)
        {
            _scale = 0;
            PlanLabel(model is null ? "Selecione um rebaixo." : "Sem secoes calculadas neste trecho (Rebuild no corredor?).", 10, 10, 12);
            return;
        }

        List<Point3d> all = model.Sections.SelectMany(s => s.Subassemblies.SelectMany(a => a.Links.SelectMany(l => l.Points))).ToList();
        if (all.Count == 0)
            return;

        double minX = all.Min(p => p.X), maxX = all.Max(p => p.X), minY = all.Min(p => p.Y), maxY = all.Max(p => p.Y);
        _scale = 0.9 * Math.Min(w / Math.Max(maxX - minX, 1e-6), h / Math.Max(maxY - minY, 1e-6)) * _zoom;
        _cx = ((minX + maxX) / 2.0) + _panX;
        _cy = ((minY + maxY) / 2.0) + _panY;
        _ox = w / 2.0;
        _oy = h / 2.0;

        DrawStrips(new[] { model.Sections });

        // Rebaixos em cima do meio-fio: rampas em laranja, trecho rebaixado em vermelho, o selecionado com contorno.
        foreach (RebaixoInfo item in _items.OrderBy(x => ReferenceEquals(x, _current)))
        {
            if (_current is not null && item.CorridorId == _current.CorridorId)
                DrawRebaixo(item, ReferenceEquals(item, _current), 1.0);
        }

        DrawTravessiasPlan();
        DrawTravLabels();

        // Linhas das secoes.
        WM.Brush sectionBrush = ToolTheme.Brush(255, 255, 255, 70);
        foreach (ModelSection s in model.Sections)
        {
            List<Point3d> pts = s.Subassemblies.SelectMany(a => a.Links.SelectMany(l => l.Points)).ToList();
            if (pts.Count < 2)
                continue;
            Point3d p0 = pts[0];
            Point3d far = pts.OrderByDescending(p => p.DistanceTo(p0)).First();
            Point3d near = pts.OrderByDescending(p => p.DistanceTo(far)).First();
            SW.Point a = ToScreen(near.X, near.Y), b = ToScreen(far.X, far.Y);
            _plan.Children.Add(new WS.Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = sectionBrush, StrokeThickness = 0.6, IsHitTestVisible = false });
        }

        // Baseline e marcos S0..S3.
        if (model.Baseline.Count > 1)
        {
            var bl = new WS.Polyline { Stroke = ToolTheme.Brush(220, 80, 80), StrokeThickness = 1, StrokeDashArray = new WM.DoubleCollection { 6, 3 }, IsHitTestVisible = false };
            foreach (Point3d p in model.Baseline)
                bl.Points.Add(ToScreen(p.X, p.Y));
            _plan.Children.Add(bl);
        }

        for (int i = 0; i < model.Marks.Length; i++)
        {
            Point3d m = model.Marks[i];
            if (m == Point3d.Origin)
                continue;
            SW.Point s = ToScreen(m.X, m.Y);
            var dot = new WS.Ellipse { Width = 7, Height = 7, Fill = ToolTheme.Brush(255, 190, 30), IsHitTestVisible = false };
            WC.Canvas.SetLeft(dot, s.X - 3.5);
            WC.Canvas.SetTop(dot, s.Y - 3.5);
            _plan.Children.Add(dot);
            if (Show("MARCOS"))
                PlanLabel(model.MarkNames.Length > i ? model.MarkNames[i] : "", s.X + 5, s.Y - 16, 11, ToolTheme.Brush(255, 205, 80));
        }

        // Legenda (com fundo, por cima do desenho).
        if (Show("LEGENDA"))
            ColorLegend(new[]
            {
                ("Rampa do rebaixo", (WM.Brush)new WM.SolidColorBrush(WM.Color.FromRgb(245, 160, 40))),
                ("Trecho rebaixado", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "REBAIXO" }).Color)),
                ("Meio-fio", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Curb", "Top" }).Color)),
                ("Sarjeta", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Sarjeta", "Top" }).Color)),
                ("Calcada", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Calcada" }).Color)),
                ("Pista", new WM.SolidColorBrush(RebaixoStyle.Of(new[] { "Top" }).Color))
            });
        // Escala grafica.
        if (!Show("ESCALA"))
            return;
        double step = NiceStep(Math.Max(w, h) / _scale / 8.0);
        double len = step * _scale;
        var bar = new WS.Line { X1 = w - len - 14, Y1 = h - 12, X2 = w - 14, Y2 = h - 12, Stroke = ToolTheme.GraphicText, StrokeThickness = 2, IsHitTestVisible = false };
        _plan.Children.Add(bar);
        PlanLabel($"{step:0.##} m", w - len - 14, h - 28, 10);
    }

    private static double NiceStep(double raw)
    {
        double mag = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(raw, 1e-9))));
        return new[] { 1.0, 2.0, 5.0, 10.0 }.Select(k => k * mag).First(v => v >= raw);
    }

    private void PlanLabel(string text, double x, double y, double size, WM.Brush? brush = null)
    {
        var t = new WC.TextBlock { Text = text, Foreground = brush ?? ToolTheme.GraphicText, FontSize = size, IsHitTestVisible = false };
        WC.Canvas.SetLeft(t, x);
        WC.Canvas.SetTop(t, y);
        _plan.Children.Add(t);
    }

    private void OnPlanMove(object sender, WI.MouseEventArgs e)
    {
        if (Mode is "PERFIL" or "SECAO")
        {
            SW.Point cp = e.GetPosition(_plan);
            if (Mode == "SECAO" && _dragFrom is SW.Point df && (e.LeftButton == WI.MouseButtonState.Pressed || e.MiddleButton == WI.MouseButtonState.Pressed))
            {
                SectionDrag(cp - df);
                _dragFrom = cp;
            }

            _coords.Text = Show("CURSOR") ? UnderCursorChart(cp) : "";
            return;
        }

        if (_scale <= 0)
            return;

        SW.Point p = e.GetPosition(_plan);
        (double x, double y) = ToWorld(p);
        _coords.Text = !Show("CURSOR") ? "" : Mode == "GERAL" ? UnderCursorOverview(p) : UnderCursorDetail(x, y);
        if (_dragFrom is SW.Point f && (e.LeftButton == WI.MouseButtonState.Pressed || e.MiddleButton == WI.MouseButtonState.Pressed))
        {
            _panX -= (p.X - f.X) / _scale;
            _panY += (p.Y - f.Y) / _scale;
            _dragFrom = p;
            RenderPlan();
        }
    }

    /// <summary>O que esta sob o cursor na planta geral: rebaixo (nome) ou corredor/baseline.</summary>
    private string UnderCursorOverview(SW.Point p)
    {
        double best = 14;
        RebaixoInfo? hit = null;
        foreach (RebaixoInfo r in _items)
        {
            foreach (Point3d q in r.Path)
            {
                double d = (ToScreen(q.X, q.Y) - p).Length;
                if (d < best)
                {
                    best = d;
                    hit = r;
                }
            }
        }

        if (hit is not null)
            return $"{hit.Label}  -  {hit.CorridorName} / {hit.BaselineName}" + (Show("ESTACAS") ? $"  -  estacas {hit.Stations}" : "") + $"  -  lado {hit.SideLabel.ToLowerInvariant()}";

        best = 10;
        string? name = null;
        foreach ((AcadDb.ObjectId _, string n, List<Point3d> pts) in _overview)
        {
            for (int k = 1; k < pts.Count; k++)
            {
                double d = SegDist(p, ToScreen(pts[k - 1].X, pts[k - 1].Y), ToScreen(pts[k].X, pts[k].Y));
                if (d < best)
                {
                    best = d;
                    name = n;
                }
            }
        }

        return name ?? "";
    }

    /// <summary>Na planta do rebaixo: estaca da secao mais perto do cursor e o trecho.</summary>
    private string UnderCursorDetail(double x, double y)
    {
        RebaixoInfo? r = _current;
        if (r is null || _model is null)
            return "";
        double best = double.MaxValue, station = 0;
        foreach (ModelSection s in _model.Sections)
        {
            foreach ((long _, List<ModelLink> links) in s.Subassemblies)
            {
                foreach (ModelLink l in links)
                {
                    foreach (Point3d q in l.Points)
                    {
                        double d = ((q.X - x) * (q.X - x)) + ((q.Y - y) * (q.Y - y));
                        if (d < best)
                        {
                            best = d;
                            station = s.Station;
                        }
                    }
                }
            }
        }

        if (best == double.MaxValue)
            return "";
        string where = station < r.S0 - 1e-4 ? "antes do rebaixo"
            : station < r.S1 - 1e-4 ? "rampa de entrada"
            : station <= r.S2 + 1e-4 ? "trecho rebaixado"
            : station <= r.S3 + 1e-4 ? "rampa de saida"
            : "depois do rebaixo";
        return $"{r.Label}  -  secao {N(station, "0.00")}  -  {where}";
    }

    private static double SegDist(SW.Point p, SW.Point a, SW.Point b)
    {
        SW.Vector ab = b - a;
        double t = ab.LengthSquared < 1e-9 ? 0 : Math.Clamp(((p - a) * ab) / ab.LengthSquared, 0, 1);
        return (p - (a + (ab * t))).Length;
    }

    private void OnPlanWheel(object sender, WI.MouseWheelEventArgs e)
    {
        if (Mode == "SECAO")
        {
            SectionWheel(e);
            return;
        }

        if (_scale <= 0)
            return;
        SW.Point p = e.GetPosition(_plan);
        (double bx, double by) = ToWorld(p);
        _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.25 : 0.8), 0.2, 400);
        RenderPlan();
        (double ax, double ay) = ToWorld(p);
        _panX += bx - ax;
        _panY += by - ay;
        RenderPlan();
    }

    // ------------------------------------------------------------------
    // Abas de detalhe
    // ------------------------------------------------------------------

    private void BuildTabs()
    {
        _notas.Clear();
        var tabs = new List<(string Key, Func<SW.UIElement> Build)> { ("Propriedades", BuildProperties) };
        if (_category is "REBAIXOS" or "AVISOS")
        {
            tabs.Add(("Secoes", BuildSections));
            tabs.Add(("Avisos", BuildWarnings));
        }

        if (!tabs.Any(t => t.Key == _tab))
            _tab = tabs[0].Key;

        _tabStrip.Children.Clear();
        foreach ((string key, Func<SW.UIElement> build) in tabs)
        {
            bool active = key == _tab;
            WC.Button tab = new()
            {
                Content = key,
                Padding = new SW.Thickness(10, 3, 10, 3),
                Background = active ? T.Pane : T.Back,
                Foreground = active ? T.Text : T.Muted,
                BorderBrush = active ? T.Accent : T.Line,
                BorderThickness = new SW.Thickness(0, active ? 2 : 0, 0, 0),
                FontWeight = active ? SW.FontWeights.Bold : SW.FontWeights.Normal
            };
            string tabKey = key;
            tab.Click += (_, _) =>
            {
                _tab = tabKey;
                BuildTabs();
            };
            _tabStrip.Children.Add(tab);
            if (active)
                _tabContent.Content = new WC.ScrollViewer { Content = build(), VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto };
        }
    }

    private WC.StackPanel Form() => new() { Margin = new SW.Thickness(12, 10, 12, 10) };

    /// <summary>Explicacoes da aba aberta: nao aparecem na aba, vao para a ajuda (botao ? e F1).</summary>
    private readonly List<string> _notas = new();

    private WC.TextBlock Nota(string t)
    {
        _notas.Add(t);
        return new WC.TextBlock { Text = t, Visibility = SW.Visibility.Collapsed };
    }

    private bool _f1Ligado;

    private void MostrarAjuda()
    {
        string titulo = Categories.FirstOrDefault(c => c.Id == _category).Title ?? "Rebaixos";
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Barra de comandos: pouse o cursor em cada botao para ver o que faz e os passos.");
        sb.AppendLine("Lista: duplo clique na celula (ou F2) edita; varias linhas selecionadas mudam juntas, com confirmacao. Botao direito abre as acoes.");
        sb.AppendLine("Vista: roda = zoom, arrastar = mover; Ctrl/Shift + clique soma a selecao.");
        if (_notas.Count > 0)
        {
            sb.AppendLine();
            foreach (string n in _notas)
                sb.Append("- ").AppendLine(n);
        }
        sb.AppendLine();
        sb.Append("Como o rebaixo e calculado: botao Ajuda do calculo (linha de comando). Ctrl+Shift+L mostra o log.");
        SW.MessageBox.Show(this, sb.ToString(), "Ajuda - " + titulo, SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
    }

    private WC.TextBlock Label(string t, bool bold = false) => new()
    {
        Text = t,
        Foreground = bold ? T.Text : T.Muted,
        FontWeight = bold ? SW.FontWeights.Bold : SW.FontWeights.Normal,
        Margin = new SW.Thickness(0, 6, 0, 2),
        TextWrapping = SW.TextWrapping.Wrap
    };

    // Linhas "nome: valor" das propriedades mostradas (botao Copiar tudo).
    private readonly List<string> _propLines = new();

    /// <summary>
    /// Uma propriedade: nome em cinza e o valor numa caixa so de leitura, sem borda, para poder
    /// selecionar com o mouse e copiar (Ctrl+C). Pedido do Heyvid em 13/11/2026.
    /// </summary>
    private SW.FrameworkElement Prop(string name, string value)
    {
        _propLines.Add(name + ": " + value);
        WC.Grid g = new() { Margin = new SW.Thickness(0, 1, 0, 1) };
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
        g.Children.Add(new WC.TextBlock { Text = name + ": ", Foreground = T.Muted, VerticalAlignment = SW.VerticalAlignment.Top, Margin = new SW.Thickness(0, 1, 0, 0) });
        WC.TextBox box = SelectableText(value);
        WC.Grid.SetColumn(box, 1);
        g.Children.Add(box);
        return g;
    }

    /// <summary>Texto que parece rotulo mas pode ser selecionado e copiado.</summary>
    private WC.TextBox SelectableText(string value) => new()
    {
        Text = value,
        IsReadOnly = true,
        IsUndoEnabled = false,
        BorderThickness = new SW.Thickness(0),
        Background = WM.Brushes.Transparent,
        Foreground = T.Text,
        Padding = new SW.Thickness(0),
        Margin = new SW.Thickness(0),
        TextWrapping = SW.TextWrapping.Wrap,
        Cursor = WI.Cursors.IBeam,
        CaretBrush = T.Text
    };

    /// <summary>Copia todas as propriedades mostradas (nome: valor), uma por linha.</summary>
    private void CopyProps(string title)
    {
        try
        {
            SW.Clipboard.SetText(title + Environment.NewLine + string.Join(Environment.NewLine, _propLines));
            Say("Propriedades copiadas (Ctrl+V para colar).");
        }
        catch (System.Exception ex)
        {
            Say("Nao deu para copiar: " + ex.Message);
        }
    }

    private WC.Grid EditRow(string key, string label, string value, string unit)
    {
        WC.Grid g = new() { Margin = new SW.Thickness(0, 3, 0, 3) };
        // Rotulo com largura e quebra de linha: os longos ("Declividade das rampas do meio-fio") nao cortam mais.
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(250) });
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(110) });
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        g.Children.Add(new WC.TextBlock { Text = label, Foreground = T.Muted, VerticalAlignment = SW.VerticalAlignment.Center, TextWrapping = SW.TextWrapping.Wrap, Margin = new SW.Thickness(0, 0, 8, 0) });
        var box = new WC.TextBox { Text = value, VerticalContentAlignment = SW.VerticalAlignment.Center };
        WC.Grid.SetColumn(box, 1);
        g.Children.Add(box);
        var u = new WC.TextBlock { Text = unit, Foreground = T.Muted, Margin = new SW.Thickness(6, 0, 0, 0), VerticalAlignment = SW.VerticalAlignment.Center };
        WC.Grid.SetColumn(u, 2);
        g.Children.Add(u);
        _fields[key] = box;
        return g;
    }

    /// <summary>Caixinha "A prumo" de um lado: marcada, o campo da declividade daquele lado fica desligado.</summary>
    private WC.CheckBox PlumbRow(string key, string label, bool value, string slopeField)
    {
        var box = new WC.CheckBox { Content = label, IsChecked = value, Foreground = T.Text, Margin = new SW.Thickness(250, 0, 0, 4) };
        void Sync()
        {
            if (_fields.TryGetValue(slopeField, out WC.TextBox? f))
                f.IsEnabled = box.IsChecked != true;
        }
        box.Checked += (_, _) => Sync();
        box.Unchecked += (_, _) => Sync();
        box.Loaded += (_, _) => Sync();
        _checks[key] = box;
        return box;
    }

    private double? Number(string key)
    {
        if (!_fields.TryGetValue(key, out WC.TextBox? box))
            return null;
        string t = box.Text.Trim().Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : null;
    }

    private WC.Button ActionButton(string text, Action action, bool primary = false)
    {
        var b = new WC.Button
        {
            Content = text,
            MinWidth = 110,
            Padding = new SW.Thickness(12, 4, 12, 4),
            Margin = new SW.Thickness(0, 10, 6, 0),
            HorizontalAlignment = SW.HorizontalAlignment.Left,
            FontWeight = primary ? SW.FontWeights.Bold : SW.FontWeights.Normal
        };
        b.Click += (_, _) => action();
        return b;
    }

    private SW.UIElement BuildProperties()
    {
        _fields.Clear();
        _checks.Clear();
        _propLines.Clear();
        WC.StackPanel p = Form();

        if (_category == "CORREDORES")
        {
            CorridorSummary? c = _currentCorridor;
            if (c is null)
            {
                p.Children.Add(Label("Selecione um corredor na lista.", true));
                return p;
            }

            p.Children.Add(Label(c.Name, true));
            p.Children.Add(Prop("Baselines", c.Baselines.ToString()));
            p.Children.Add(Prop("Regions", c.Regions.ToString()));
            p.Children.Add(Prop("Regions com meio-fio (MF/MFSARJETA)", c.MfRegions.ToString()));
            p.Children.Add(Prop("Rebaixos", c.Rebaixos.ToString()));
            WC.WrapPanel acts = new();
            acts.Children.Add(ActionButton("Novo rebaixo", () => Send(C3DCommands.Corridor.MfRebaixo + " ", $"Novo rebaixo: selecione o corredor {c.Name}."), true));
            acts.Children.Add(ActionButton("Selecionar", () => SelectCorridor(c.Id)));
            acts.Children.Add(ActionButton("Rebuild", () => Rebuild(c.Id)));
            acts.Children.Add(ActionButton("Ver rebaixos", () =>
            {
                _find.Text = c.Name;
                SelectCategory("REBAIXOS");
            }));
            p.Children.Add(acts);
            return p;
        }

        if (_category == "CONFIG")
            return BuildConfig();

        if (_category == "TRAVESSIAS")
            return BuildTravProperties();

        RebaixoInfo? r = _current;
        if (r is null)
        {
            p.Children.Add(Label(_items.Count == 0
                ? "Nenhum rebaixo no desenho. Use Novo rebaixo (MFREBAIXO): selecione o corredor e clique o inicio e o fim do trecho rebaixado."
                : "Selecione um rebaixo na lista.", true));
            return p;
        }

        p.Children.Add(Label($"Rebaixo {r.Label}", true));
        WC.Grid nameRow = EditRow("nome", "Nome", r.CustomName, "");
        nameRow.ColumnDefinitions[1].Width = new SW.GridLength(220);
        WC.Button saveName = new() { Content = "Salvar nome", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(8, 0, 0, 0) };
        saveName.Click += (_, _) => RenameCurrent(r);
        WC.Grid.SetColumn(saveName, 2);
        nameRow.Children.Add(saveName);
        p.Children.Add(nameRow);
        // Sem estacas (pedido do Heyvid em 13/11/2026): so o codigo e os comprimentos.
        p.Children.Add(Prop("Codigo", r.Code));
        p.Children.Add(Prop("Nome no Corridor Transition", r.SetName + (r.HighlightSetName is null ? "" : "  e  " + r.HighlightSetName)));
        p.Children.Add(Prop("Corredor / baseline / region", $"{r.CorridorName} / {r.BaselineName} / {r.RegionName}"));
        p.Children.Add(Prop("Lado / subassembly", $"{r.SideLabel} / {r.SubassemblyName}"));
        // Elevacao: com o modelo do proprio rebaixo (na planta geral ele ainda nao estava lido e saia 0.000).
        if (RebaixoCenter(r, CurrentModel()) is Point3d cg)
            p.Children.Add(Prop("Centro do rebaixo (X, Y, elevacao)", $"{cg.X:0.000}   {cg.Y:0.000}   {cg.Z:0.000}"));
        p.Children.Add(Prop("Rampa de entrada", r.PlumbIn ? "a prumo (degrau vertical; nao acessivel deste lado)" : $"{N(r.EntryLength, "0.00")} m" + (r.EntrySlope is double se ? $", declividade {Pct(se)}" : "")));
        p.Children.Add(Prop("Trecho rebaixado", $"{N(r.LoweredLength, "0.00")} m"));
        p.Children.Add(Prop("Rampa de saida", r.PlumbOut ? "a prumo (degrau vertical; nao acessivel deste lado)" : $"{N(r.ExitLength, "0.00")} m" + (r.ExitSlope is double sx ? $", declividade {Pct(sx)}" : "")));
        p.Children.Add(Prop("Comprimento total", $"{N(r.TotalLength, "0.00")} m"));
        p.Children.Add(Prop("Altura livre normal / final", $"{Cm(r.NormalHeight)} / {Cm(r.FinalHeight)}"));
        p.Children.Add(Prop("Altura final pedida / obtida no trecho", $"{Cm(r.TargetFinal)} / " + (r.ExposedMin is double gmin && r.ExposedMax is double gmax ? (Math.Abs(gmax - gmin) < 0.0005 ? Cm(gmin) : $"{Cm(gmin)} a {Cm(gmax)}") : Cm(r.FinalHeight)) + (r.FinalOff ? "  (difere mais de 2 mm: Acertar altura final)" : "") + (r.Direct ? "  [altura direta, MFSARJETA 1.27+]" : "")));
        p.Children.Add(Prop("Transition", r.ByDepth
            ? $"REB (profundidade): {Cm(r.ValueIn)} na entrada, {Cm(r.ValueOut)} na saida"
            : $"AMF_LIVRE (altura livre): {Cm(r.ValueStart)} -> {Cm(r.ValueIn)} -> {Cm(r.ValueEnd)}"));
        p.Children.Add(Prop("Destaque (code REBAIXO)", r.HighlightSetName ?? (r.HasHighlightParameter ? "falta o Transition" : "subassembly sem DESTAQUE")));
        if (r.RampSlope is double rs)
            p.Children.Add(Prop("Declividade padrao da peca (parametro iRampa)", Pct(Math.Abs(rs))));
        if (r.RampOk.HasValue || r.FreeWidth.HasValue)
            p.Children.Add(Prop("Calcada", $"rampa {(r.RampOk is double ok && ok > 0.5 ? "ok" : "nao cabe")}, faixa livre {N(r.FreeWidth, "0.00")} m"));

        p.Children.Add(Label("Tamanho e rampas", true));
        p.Children.Add(EditRow("comp", "Comprimento do trecho rebaixado", N(r.LoweredLength, "0.000"), "m"));
        p.Children.Add(EditRow("decl", "Declividade da rampa de entrada", SideText(r, true), "%"));
        p.Children.Add(PlumbRow("prumo_in", "A prumo na entrada (sem rampa, degrau vertical)", r.PlumbIn, "decl"));
        p.Children.Add(EditRow("decl_out", "Declividade da rampa de saida", SideText(r, false), "%"));
        p.Children.Add(PlumbRow("prumo_out", "A prumo na saida (sem rampa, degrau vertical)", r.PlumbOut, "decl_out"));
        p.Children.Add(Label("Valor do rebaixo", true));
        p.Children.Add(EditRow("red", "Rebaixo", r.NormalHeight is double nh0 && r.TargetFinal is double fh0 ? N(nh0 - fh0, "0.000") : "", "m"));
        p.Children.Add(EditRow("h", "Altura livre final", N(r.TargetFinal ?? r.FinalHeight ?? 0, "0.000"), "m"));
        p.Children.Add(Nota("Rebaixo: quanto o meio-fio desce (negativo sobe). Mudou o comprimento: o inicio fica e o fim muda (para mudar de lugar use Reposicionar no desenho). Declividade: uma para cada rampa (no campo da entrada, 8.33/6 ainda vale para as duas). A prumo: aquele lado fica sem rampa (degrau vertical, nao acessivel). Acima de 8,33 % o plugin so avisa (NBR 9050). O comprimento das rampas sai do desnivel dividido pela declividade. Rebaixo e altura livre final andam juntos (altura normal " + Cm(r.NormalHeight) + "). O rebaixo antigo e removido e o novo e aplicado; se der erro, o antigo volta. Tambem da para editar direto na lista (duplo clique na celula ou F2)."));

        // Campos ligados: so reage ao campo que esta sendo digitado.
        bool linking = false;
        void When(string key, Action act)
        {
            if (!_fields.TryGetValue(key, out WC.TextBox? box))
                return;
            box.TextChanged += (_, _) =>
            {
                if (linking || !box.IsKeyboardFocused)
                    return;
                linking = true;
                try
                {
                    act();
                }
                finally
                {
                    linking = false;
                }
            };
        }

        void Put(string key, double v)
        {
            if (_fields.TryGetValue(key, out WC.TextBox? box))
                box.Text = N(v);
        }

        if (r.NormalHeight is double normal)
        {
            When("red", () =>
            {
                if (Number("red") is double d)
                    Put("h", normal - d);
            });
            When("h", () =>
            {
                if (Number("h") is double hh)
                    Put("red", normal - hh);
            });
        }

        WC.WrapPanel actions = new();
        actions.Children.Add(ActionButton("Aplicar", () => ApplyEdit(r), true));
        actions.Children.Add(ActionButton("Reposicionar no desenho", () => MoveInDrawing(r)));
        actions.Children.Add(ActionButton("Zoom no desenho", ZoomCurrent));
        actions.Children.Add(ActionButton("Selecionar corredor", SelectCorridor));
        actions.Children.Add(ActionButton("Remover", RemoveCurrent));
        actions.Children.Add(ActionButton("Selecionar no desenho", () => SelectInDrawing()));
        actions.Children.Add(ActionButton("Apagar clicando no desenho", () => Send(C3DCommands.Corridor.MfRebaixoApagar + " ", "Clique em cima dos rebaixos no desenho e confirme na linha de comando.")));
        actions.Children.Add(ActionButton("Copiar tudo", () => CopyProps($"Rebaixo {r.Label}")));
        p.Children.Add(actions);
        return p;
    }

    private SW.UIElement BuildConfig()
    {
        WC.StackPanel p = Form();
        p.Children.Add(Label("Painel", true));
        p.Children.Add(EditRow("margem", "Trecho antes/depois do rebaixo", N(_settings.PainelMargem, "0.##"), "m"));
        p.Children.Add(Label("Valores padrao do MFREBAIXO", true));
        p.Children.Add(EditRow("altura", "Altura livre final", N(_settings.UltimaAlturaFinal, "0.000"), "m"));
        p.Children.Add(EditRow("reducao", "Reducao", N(_settings.UltimaReducao, "0.000"), "m"));
        p.Children.Add(Label("Hachura em planta", true));
        var hatchOn = new WC.CheckBox { Content = "Desenhar a hachura ao lancar o rebaixo", IsChecked = _settings.HachuraAtiva, Foreground = T.Text, Margin = new SW.Thickness(6, 2, 6, 2) };
        p.Children.Add(hatchOn);
        var toSidewalk = new WC.CheckBox { Content = "Ate a borda da calcada", ToolTip = "Ate a borda externa da calcada; desmarcado, ate o fundo do meio-fio.", IsChecked = _settings.HachuraAteCalcada, Foreground = T.Text, Margin = new SW.Thickness(6, 2, 6, 2) };
        p.Children.Add(toSidewalk);
        var locked = new WC.CheckBox { Content = "Lock na layer da hachura", ToolTip = "A hachura nao e movida nem apagada sem querer.", IsChecked = _settings.HachuraTrancada, Foreground = T.Text, Margin = new SW.Thickness(6, 2, 6, 2) };
        p.Children.Add(locked);
        var warnOn = new WC.CheckBox { Content = "Mostrar avisos", ToolTip = "NBR 9050, hachura faltando, sets removidos.", IsChecked = _settings.AvisosAtivos, Foreground = T.Text, Margin = new SW.Thickness(6, 2, 6, 2) };
        p.Children.Add(warnOn);
        // Lombofaixas (2.123.0): nivel com o meio-fio rebaixado e grelha nos cantos da uniao.
        var cornerLids = new WC.CheckBox { Content = "Grelha nos cantos sem rebaixo", ToolTip = "Uniao de lombofaixas: grelha tambem nos cantos sem rebaixo.", IsChecked = _settings.TravessiaGrelhaCantos, Foreground = T.Text, Margin = new SW.Thickness(6, 2, 6, 2) };
        p.Children.Add(cornerLids);
        p.Children.Add(EditRow("tolmf", "Lombofaixa x meio-fio rebaixado: tolerancia", N(_settings.TravessiaToleranciaMeioFio * 100, "0.#"), "cm"));
        p.Children.Add(EditRow("ajmf", "Uniao: ajuste maximo da borda ate o meio-fio", N(_settings.TravessiaAjusteMaxMeioFio * 100, "0.#"), "cm"));
        p.Children.Add(EditRow("ftmf", "Lombofaixa: faixa de transicao junto das bordas", N(_settings.TravessiaFaixaTransicao, "0.00"), "m"));
        p.Children.Add(EditRow("hlayer", "Layer", _settings.HachuraLayer, ""));
        p.Children.Add(EditRow("hcor", "Cor da layer (indice ACI)", _settings.HachuraCor.ToString(CultureInfo.InvariantCulture), ""));
        p.Children.Add(EditRow("hrampa", "Padrao das rampas", _settings.HachuraPadraoRampa, ""));
        p.Children.Add(EditRow("hreb", "Padrao do trecho rebaixado", _settings.HachuraPadraoRebaixo, ""));
        p.Children.Add(EditRow("hescala", "Escala do padrao", N(_settings.HachuraEscala, "0.###"), ""));
        p.Children.Add(EditRow("htransp", "Transparencia", _settings.HachuraTransparencia.ToString(CultureInfo.InvariantCulture), "%"));
        p.Children.Add(Nota("Mudou aqui: use Redesenhar hachuras para aplicar aos rebaixos que ja existem."));
        p.Children.Add(ActionButton("Salvar", () =>
        {
            _settings.HachuraAtiva = hatchOn.IsChecked == true;
            _settings.HachuraAteCalcada = toSidewalk.IsChecked == true;
            _settings.HachuraTrancada = locked.IsChecked == true;
            _settings.AvisosAtivos = warnOn.IsChecked == true;
            _settings.TravessiaGrelhaCantos = cornerLids.IsChecked == true;
            if (Number("tolmf") is double tm && tm >= 0.1 && tm <= 20)
                _settings.TravessiaToleranciaMeioFio = tm / 100.0;
            if (Number("ajmf") is double am && am >= 0 && am <= 30)
                _settings.TravessiaAjusteMaxMeioFio = am / 100.0;
            if (Number("ftmf") is double fm && fm >= 0.05 && fm <= 10)
                _settings.TravessiaFaixaTransicao = fm;
            if (_fields.TryGetValue("hlayer", out WC.TextBox? lb) && lb.Text.Trim().Length > 0)
                _settings.HachuraLayer = lb.Text.Trim();
            if (Number("hcor") is double hc && hc >= 1 && hc <= 255)
                _settings.HachuraCor = (short)hc;
            if (_fields.TryGetValue("hrampa", out WC.TextBox? pr) && pr.Text.Trim().Length > 0)
                _settings.HachuraPadraoRampa = pr.Text.Trim().ToUpperInvariant();
            if (_fields.TryGetValue("hreb", out WC.TextBox? pb) && pb.Text.Trim().Length > 0)
                _settings.HachuraPadraoRebaixo = pb.Text.Trim().ToUpperInvariant();
            if (Number("hescala") is double he && he > 0)
                _settings.HachuraEscala = he;
            if (Number("htransp") is double ht && ht >= 0 && ht <= 90)
                _settings.HachuraTransparencia = (int)Math.Round(ht);
            if (Number("margem") is double m && m >= 0)
                _settings.PainelMargem = Math.Min(m, 100);
            if (Number("altura") is double h && h >= 0)
                _settings.UltimaAlturaFinal = h;
            if (Number("reducao") is double d && d >= 0)
                _settings.UltimaReducao = d;
            SaveSettings();
            _modelKey = null;
            _modelsKey3D = null;
            BuildViewToggles();
            FillList();
            RenderGraphic();
            Say("Configuracao salva.");
        }, true));
        p.Children.Add(Nota("O tema (claro/escuro) segue as Preferencias do painel viario (C3DVIARIOPAINEL)."));
        return p;
    }

    private SW.UIElement BuildSections()
    {
        RebaixoInfo? r = _current;
        if (r is null || Doc is not Document doc)
            return Label("Selecione um rebaixo.", true);

        List<RebaixoSection> sections;
        try
        {
            using (doc.LockDocument())
                sections = MFRebaixoData.Sections(doc.Database, r, 1.0);
        }
        catch (System.Exception ex)
        {
            return Label("Erro ao ler as secoes: " + ex.Message, true);
        }

        var lv = new WC.ListView { BorderThickness = new SW.Thickness(0), Background = T.Pane, Foreground = T.Text, Margin = new SW.Thickness(4) };
        string[] headers = { "Estaca", "Posicao", "REB", "DESTAQUE", "Exposto", "AMF_LIVRE", "Rampa OK", "Faixa livre" };
        double[] widths = { 80, 130, 60, 75, 65, 75, 65, 75 };
        var view = new WC.GridView();
        for (int i = 0; i < headers.Length; i++)
            view.Columns.Add(new WC.GridViewColumn { Header = headers[i], Width = widths[i], DisplayMemberBinding = new SW.Data.Binding($"C{i}") });
        lv.View = view;
        foreach (RebaixoSection s in sections)
        {
            var row = new Row
            {
                Data = s,
                Cells = new[]
                {
                    N(s.Station), s.Mark, N(s.Reb, "0.000"), N(s.Highlight, "0.###"), N(s.Exposed, "0.000"), N(s.FreeHeight, "0.000"),
                    N(s.RampOk, "0"), N(s.FreeWidth, "0.00")
                }
            };
            lv.Items.Add(new WC.ListViewItem { Content = new RowView(row, IconOf("secoes")), Tag = row });
        }

        // Clique numa linha: a vista Secao (e a marca no Perfil) vai para aquela estaca.
        // Duplo clique: abre a vista Secao naquela estaca.
        _sectionsList = lv;
        lv.SelectionChanged += (_, _) =>
        {
            if (_syncingSections || (lv.SelectedItem as WC.ListViewItem)?.Tag is not Row { Data: RebaixoSection sec })
                return;
            GoToSection(sec.Station, false);
        };
        lv.MouseDoubleClick += (_, _) =>
        {
            if ((lv.SelectedItem as WC.ListViewItem)?.Tag is Row { Data: RebaixoSection sec })
                GoToSection(sec.Station, true);
        };

        WC.StackPanel p = new();
        p.Children.Add(new WC.TextBlock
        {
            Text = $"{sections.Count} secao(oes) de {N(r.S0 - 1)} a {N(r.S3 + 1)}",
            ToolTip = Nota("Secoes: clique numa linha para ver essa secao na vista Secao (duplo clique abre a vista). DESTAQUE em [1,4) da o code REBAIXO; REB e a profundidade do rebaixo.").Text,
            Foreground = T.Muted,
            TextWrapping = SW.TextWrapping.Wrap,
            Margin = new SW.Thickness(8, 6, 8, 2)
        });
        p.Children.Add(lv);
        return p;
    }

    private SW.UIElement BuildWarnings()
    {
        WC.StackPanel p = Form();
        RebaixoInfo? r = _current;
        if (r is null)
        {
            p.Children.Add(Label("Selecione um rebaixo.", true));
            return p;
        }

        if (!_settings.AvisosAtivos)
        {
            p.Children.Add(Label("Avisos desligados.", true));
            p.Children.Add(Nota("Para ligar: Configuracao > Mostrar avisos."));
            return p;
        }
        List<RebaixoWarning> mine = _warnings.Where(w => ReferenceEquals(w.Item, r)).ToList();
        p.Children.Add(Label(mine.Count == 0 ? "Nenhum aviso para este rebaixo." : $"{mine.Count} aviso(s)", true));
        foreach (RebaixoWarning w in mine)
        {
            var tb = new WC.TextBlock { TextWrapping = SW.TextWrapping.Wrap, Margin = new SW.Thickness(0, 4, 0, 4), Foreground = T.Text };
            tb.Inlines.Add(new SW.Documents.Run(w.Serious ? "! " : "i ") { Foreground = w.Serious ? ToolTheme.Brush(230, 150, 30) : T.Accent, FontWeight = SW.FontWeights.Bold });
            tb.Inlines.Add(new SW.Documents.Run(w.Text));
            tb.Inlines.Add(new SW.Documents.LineBreak());
            tb.Inlines.Add(new SW.Documents.Run(w.Reference) { Foreground = T.Muted, FontSize = 11 });
            p.Children.Add(tb);
        }

        p.Children.Add(Nota("Os avisos da NBR 9050 sao recomendacoes para rebaixo de travessia de pedestres; confira na norma vigente. Rebaixo de garagem nao precisa zerar a altura."));
        return p;
    }

    // ------------------------------------------------------------------
    // Acoes
    // ------------------------------------------------------------------

    private void Edit(string done, Action<AcadDb.Database, Editor> action)
    {
        if (Doc is not Document doc)
        {
            Say("Nenhum desenho aberto.");
            return;
        }

        try
        {
            using (doc.LockDocument())
                action(doc.Database, doc.Editor);
            doc.Editor.UpdateScreen();
            AcApp.UpdateScreen();
            _modelKey = null;
            _modelsKey3D = null;
            Refresh();
            Say(done);
        }
        catch (System.Exception ex)
        {
            _modelKey = null;
            _modelsKey3D = null;
            Refresh();
            Civil3D2026Plugin.Infrastructure.PluginLog.Erro("MFREBAIXO", "Painel: " + ex.Message, ex);
            Say("Erro: " + ex.Message);
            doc.Editor.WriteMessage($"\n[{C3DCommands.Corridor.MfRebaixoPainel}] {ex.Message}\n");
        }
    }

    private void RenameCurrent(RebaixoInfo r)
    {
        string name = _fields.TryGetValue("nome", out WC.TextBox? box) ? box.Text.Trim() : "";
        _pending = (r.CorridorId, r.BaselineKey, r.S1);
        Edit(name.Length > 0 ? $"{r.Code} agora se chama \"{name}\"." : $"{r.Code} ficou sem nome.", (db, _) => MFRebaixoData.Rename(db, r, name));
    }

    private void ApplyEdit(RebaixoInfo r)
    {
        double? comp = Number("comp"), h = Number("h");
        if (comp is null || h is null)
        {
            Say("Valores invalidos (use ponto ou virgula).");
            return;
        }

        if (comp < 0.01)
        {
            Say("O comprimento do trecho rebaixado tem que ser maior que zero.");
            return;
        }

        if (h < 0)
        {
            Say("A altura final nao pode ser negativa.");
            return;
        }

        // Uma declividade por rampa (2.121.0); "8.33/6" no campo da entrada ainda vale para as duas.
        string declText = _fields.TryGetValue("decl", out WC.TextBox? db) ? db.Text : "";
        string declOutText = _fields.TryGetValue("decl_out", out WC.TextBox? dbo) ? dbo.Text : "";
        double? sIn, sOut;
        string why;
        if (declText.Contains('/'))
        {
            if (!TryParseSlopes(declText, out sIn, out sOut, out why))
            {
                Say(why);
                return;
            }
        }
        else if (!TryParseSideSlope(declText, out sIn, out why) || !TryParseSideSlope(declOutText, out sOut, out why))
        {
            Say(why);
            return;
        }
        if (_checks.TryGetValue("prumo_in", out WC.CheckBox? pin) && pin.IsChecked == true)
            sIn = MFRebaixoCommands.PlumbSlope;
        if (_checks.TryGetValue("prumo_out", out WC.CheckBox? pout) && pout.IsChecked == true)
            sOut = MFRebaixoCommands.PlumbSlope;
        // Caixinha desmarcada num lado que era a prumo e campo vazio: volta para o iRampa da peca.
        sIn ??= r.PlumbIn ? r.RampSlope is double rsi ? Math.Abs(rsi) : 0.0833 : r.EntrySlopeArg;
        sOut ??= r.PlumbOut ? r.RampSlope is double rso ? Math.Abs(rso) : 0.0833 : r.ExitSlopeArg;

        Reapply(r, r.S1, r.S1 + comp.Value, h.Value, sIn, sOut);
    }

    /// <summary>
    /// Reposiciona pelo desenho: clique o novo inicio do trecho rebaixado; o comprimento e a
    /// altura final ficam. A estaca sai da projecao do clique na baseline do rebaixo.
    /// </summary>
    private void MoveInDrawing(RebaixoInfo r)
    {
        if (Doc is not Document doc)
            return;
        if (r.TargetFinal is not double h)
        {
            Say("Nao deu para ler a altura final atual deste rebaixo (Rebuild no corredor e Atualizar).");
            return;
        }

        double length = r.LoweredLength;
        double station = 0;
        Say($"Clique no desenho o novo inicio do trecho rebaixado de {r.Label} (Esc cancela).");
        try
        {
            try
            {
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            }
            catch
            {
                // Segue sem trocar o foco.
            }

            using (doc.LockDocument())
            {
                var options = new PromptPointOptions(
                    $"\nNovo inicio do trecho rebaixado de {r.Label} (comprimento {N(length, "0.00")} m mantido): ");
                PromptPointResult result = doc.Editor.GetPoint(options);
                if (result.Status != PromptStatus.OK)
                {
                    Say("Reposicionamento cancelado.");
                    return;
                }

                Point3d picked = result.Value.TransformBy(doc.Editor.CurrentUserCoordinateSystem);
                if (!MFRebaixoCommands.TryStationAt(doc.Database, r.CorridorId, r.BaselineKey, picked, out station))
                {
                    Say("O ponto clicado nao caiu na baseline deste rebaixo.");
                    return;
                }
            }
        }
        catch (System.Exception ex)
        {
            Say("Erro ao ler o ponto: " + ex.Message);
            return;
        }

        Activate();
        Reapply(r, station, station + length, h);
    }

    private void Reapply(RebaixoInfo r, double newS1, double newS2, double newH, double? slopeIn = null, double? slopeOut = null)
    {
        // A declividade das rampas fica a do rebaixo (ou a nova, se mudou): o comprimento das rampas sai dela.
        double? sIn = slopeIn ?? r.EntrySlopeArg, sOut = slopeIn is not null && slopeOut is null ? slopeIn : slopeOut ?? r.ExitSlopeArg;
        if (r.TargetFinal is not double oldH)
        {
            Say("Nao deu para ler a altura final atual deste rebaixo (Rebuild no corredor e Atualizar).");
            return;
        }

        _pending = (r.CorridorId, r.BaselineKey, newS1);
        Edit($"Rebaixo reaplicado: {N(newS1)} - {N(newS2)}, altura final {Cm(newH)}.", (db, ed) =>
        {
            // Com Rebuild: sem ele a altura normal do meio-fio era lida ainda com o rebaixo antigo
            // (rampa) e o comando recusava a altura nova ("deve ser <= a menor altura das extremidades").
            MFRebaixoData.Remove(db, r, rebuild: true);
            try
            {
                MFRebaixoCommands.ApplyFromPanel(db, ed, r.CorridorId, r.BaselineKey, r.RegionName, r.Left, newS1, newS2, newH, MFRebaixoData.CommentFor(r), sIn, sOut);
            }
            catch (System.Exception ex)
            {
                // Volta o rebaixo antigo.
                try
                {
                    MFRebaixoCommands.ApplyFromPanel(db, ed, r.CorridorId, r.BaselineKey, r.RegionName, r.Left, r.S1, r.S2, oldH, MFRebaixoData.CommentFor(r), r.EntrySlopeArg, r.ExitSlopeArg);
                }
                catch
                {
                    throw new InvalidOperationException(ex.Message + " (o rebaixo antigo tambem nao voltou; use Novo rebaixo)");
                }

                throw new InvalidOperationException(ex.Message + " (o rebaixo antigo foi mantido)");
            }
        });
    }

    private void RemoveCurrent()
    {
        RebaixoInfo? r = _current;
        if (r is null)
        {
            Say("Selecione um rebaixo.");
            return;
        }

        // Varios selecionados (Ctrl/Shift na lista ou no monitor): remove todos, com uma confirmacao.
        List<RebaixoInfo> all = SelectedRebaixos();
        if (!all.Contains(r))
            all.Insert(0, r);
        if (all.Count > 1)
        {
            SW.MessageBoxResult many = SW.MessageBox.Show(this,
                $"Remover {all.Count} rebaixos ({string.Join(", ", all.Select(x => x.Label))})?\n\nSaem os Transition Sets (inclusive os pedacos nas regions/baselines vizinhas), as secoes que o comando criou e as hachuras. Para desfazer: U no desenho logo em seguida.",
                "Remover rebaixos", SW.MessageBoxButton.YesNo, SW.MessageBoxImage.Warning);
            if (many != SW.MessageBoxResult.Yes)
                return;
            Edit($"{all.Count} rebaixos removidos.", (db, _) =>
            {
                for (int i = 0; i < all.Count; i++)
                    MFRebaixoData.Remove(db, all[i], rebuild: !all.Skip(i + 1).Any(x => x.CorridorId == all[i].CorridorId));
            });
            return;
        }

        SW.MessageBoxResult answer = SW.MessageBox.Show(this,
            $"Remover o rebaixo {r.Label} de {r.CorridorName}?\n\nSaem os Transition Sets ({r.SetName}{(r.HighlightSetName is null ? "" : " e " + r.HighlightSetName)}{(r.PartSetNames.Count > 0 ? " e os pedacos nas regions vizinhas" : "")}), as secoes que o comando criou e a hachura em planta. U desfaz.",
            "Remover rebaixo", SW.MessageBoxButton.YesNo, SW.MessageBoxImage.Warning);
        if (answer != SW.MessageBoxResult.Yes)
            return;

        string summary = "";
        Edit($"Rebaixo {r.Label} removido.", (db, _) => summary = MFRebaixoData.Remove(db, r));
        if (summary.Length > 0)
            Say($"Rebaixo {r.Label} removido: {summary}.");
    }

    /// <summary>Acertar altura final: os selecionados (2 ou mais) ou, sem selecao, todos os desviados.</summary>
    private void FixFinalHeights()
    {
        List<RebaixoInfo> chosen = SelectedRebaixos();
        bool bySelection = chosen.Count > 1;
        List<RebaixoInfo> targets = (bySelection ? chosen : _items.Where(r => r.FinalOff).ToList())
            .Where(r => r.TargetFinal is not null).ToList();
        if (targets.Count == 0 && chosen.Count == 1 && chosen[0].TargetFinal is not null)
            targets = chosen;
        if (targets.Count == 0)
        {
            Say($"Nenhum rebaixo com a altura obtida diferente da pedida (mais de {MFRebaixoCommands.FinalHeightTolerance * 1000:0} mm). Nada mudou.");
            return;
        }

        string lines = string.Join("\n", targets.Take(25).Select(r => "  " + MFRebaixoCommands.DescribeFinalFix(r))) +
                       (targets.Count > 25 ? $"\n  ... e mais {targets.Count - 25}" : "");
        SW.MessageBoxResult answer = SW.MessageBox.Show(this,
            $"Acertar a altura final de {targets.Count} rebaixo(s)?\n\n{lines}\n\n" +
            "Cada um e removido e lancado de novo com a altura pedida, as mesmas estacas e declividades (com o MFSARJETA 1.27+ a altura sai exata; " +
            "com peca antiga o REB e acertado secao por secao). Se um falhar, ele fica como estava. As travessias ligadas a eles: use Redesenhar depois.\n\n" +
            "Para desfazer: U (Ctrl+Z) no desenho logo em seguida.",
            "Acertar altura final", SW.MessageBoxButton.YesNo, SW.MessageBoxImage.Question);
        if (answer != SW.MessageBoxResult.Yes)
        {
            Say("Nada mudou.");
            return;
        }

        (int Done, List<string> Errors) result = (0, new List<string>());
        Edit($"Altura final acertada em {targets.Count} rebaixo(s).", (db, ed) => result = MFRebaixoCommands.FixFinalHeights(db, ed, targets));
        if (result.Errors.Count > 0)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("MFREBAIXO", "Acertar altura final: " + string.Join(" | ", result.Errors));
            Say($"{result.Done} de {targets.Count} acertado(s). Nao deu: " + string.Join("; ", result.Errors));
        }
    }

    private void PurgeRemoved()
    {
        SW.MessageBoxResult answer = SW.MessageBox.Show(this,
            "Apagar de vez, em todos os corredores do desenho:\n\n" +
            "  - os Transition Sets de rebaixos ja removidos (ficaram so desligados);\n" +
            "  - os rebaixos presos a uma peca que nao existe mais na assembly (nao agem no corredor).\n\n" +
            "Os rebaixos ativos nao sao tocados. Para desfazer: Ctrl+Z no desenho logo em seguida.",
            "Limpar removidos", SW.MessageBoxButton.YesNo, SW.MessageBoxImage.Warning);
        if (answer != SW.MessageBoxResult.Yes)
            return;
        (int Deleted, int Kept, int Baselines) result = (0, 0, 0);
        Edit("Removidos limpos.", (db, _) => result = MFRebaixoData.PurgeRemoved(db, orphans: true));
        Say($"{result.Deleted} Transition Set(s) apagado(s) em {result.Baselines} baseline(s)" +
            (result.Kept > 0 ? $"; {result.Kept} ficou(aram) porque era(m) o unico set da baseline (o Civil nao deixa a lista vazia)." : "."));
    }

    private void RedrawHatches()
    {
        if (_items.Count == 0)
        {
            Say("Nenhum rebaixo no desenho.");
            return;
        }

        if (!_settings.HachuraAtiva)
        {
            Say("A hachura em planta esta desligada na Configuracao.");
            return;
        }

        (int Rebaixos, int Hachuras) result = (0, 0);
        List<RebaixoInfo> items = _items.ToList();
        Edit("Hachuras redesenhadas.", (db, _) => result = MFRebaixoHatch.RedrawAll(db, items));
        if (result.Rebaixos > 0)
            Say($"{result.Hachuras} hachura(s) em {result.Rebaixos} rebaixo(s), layer {_settings.HachuraLayer}.");
    }

    /// <summary>Liga/desliga a representacao em planta (layer das hachuras). Sem a layer, desenha as hachuras.</summary>
    private void TogglePlanHatches()
    {
        if (Doc is not Document doc)
        {
            Say("Nenhum desenho aberto.");
            return;
        }

        string layer = _settings.HachuraLayer;
        bool? on;
        try
        {
            using (doc.LockDocument())
                on = MFRebaixoHatch.IsLayerOn(doc.Database, layer);
        }
        catch (System.Exception ex)
        {
            Say("Erro: " + ex.Message);
            return;
        }

        if (on is null)
        {
            if (!_settings.HachuraAtiva)
            {
                _settings.HachuraAtiva = true;
                SaveSettings();
            }

            RedrawHatches();
            return;
        }

        bool turnOn = on == false;
        Edit(turnOn ? $"Representacao em planta ligada (layer {layer})." : $"Representacao em planta desligada (layer {layer} desligada; clique de novo para voltar).", (db, ed) =>
        {
            MFRebaixoHatch.SetLayerOn(db, layer, turnOn);
            ed.Regen();
        });
    }

    private void RebuildCurrent()
    {
        AcadDb.ObjectId? id = _category == "CORREDORES" ? _currentCorridor?.Id : _current?.CorridorId;
        if (id is null)
        {
            Say("Selecione um rebaixo ou corredor.");
            return;
        }

        Rebuild(id.Value);
    }

    private void Rebuild(AcadDb.ObjectId id) => Edit("Corredor reconstruido.", (db, _) => MFRebaixoData.Rebuild(db, id));

    private void SelectCorridor()
    {
        AcadDb.ObjectId? id = _category == "CORREDORES" ? _currentCorridor?.Id : _current?.CorridorId;
        if (id is null)
        {
            Say("Selecione um rebaixo ou corredor.");
            return;
        }

        SelectCorridor(id.Value);
    }

    private void SelectCorridor(AcadDb.ObjectId id)
    {
        if (Doc is not Document doc)
            return;
        try
        {
            using (doc.LockDocument())
                doc.Editor.SetImpliedSelection(new[] { id });
            Say("Corredor selecionado no desenho.");
        }
        catch (System.Exception ex)
        {
            Say("Nao deu para selecionar: " + ex.Message);
        }
    }

    private void ZoomCurrent()
    {
        if (_category == "TRAVESSIAS")
        {
            ZoomTrav();
            return;
        }

        if (_category == "CORREDORES" || _category == "CONFIG")
            return;
        RebaixoInfo? r = _current;
        if (r is null || Doc is not Document doc)
            return;

        Point3d[] pts = new[] { r.P0, r.P1, r.P2, r.P3 }.Where(p => p != Point3d.Origin).ToArray();
        if (pts.Length == 0)
        {
            Say("Sem coordenadas para o zoom.");
            return;
        }

        double pad = Math.Max(6, r.TotalLength * 0.25);
        double minX = pts.Min(p => p.X) - pad, maxX = pts.Max(p => p.X) + pad, minY = pts.Min(p => p.Y) - pad, maxY = pts.Max(p => p.Y) + pad;

        try
        {
            using (doc.LockDocument())
            {
                using AcadDb.ViewTableRecord view = doc.Editor.GetCurrentView();
                Matrix3d dcsToWcs = Matrix3d.Rotation(-view.ViewTwist, view.ViewDirection, view.Target) *
                                    Matrix3d.Displacement(view.Target - Point3d.Origin) *
                                    Matrix3d.PlaneToWorld(view.ViewDirection);
                Matrix3d wcsToDcs = dcsToWcs.Inverse();
                Point3d a = new Point3d(minX, minY, 0).TransformBy(wcsToDcs);
                Point3d b = new Point3d(maxX, maxY, 0).TransformBy(wcsToDcs);
                double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
                double ratio = view.Width / Math.Max(view.Height, 1e-9);
                double width = Math.Max(x1 - x0, 5.0), height = Math.Max(y1 - y0, 5.0);
                if (width / height > ratio)
                    height = width / ratio;
                else
                    width = height * ratio;
                view.CenterPoint = new Point2d((x0 + x1) / 2.0, (y0 + y1) / 2.0);
                view.Width = width * 1.1;
                view.Height = height * 1.1;
                doc.Editor.SetCurrentView(view);
                AcApp.UpdateScreen();
            }

            Say($"Zoom no rebaixo {r.Label}.");
        }
        catch (System.Exception ex)
        {
            Say("Zoom falhou: " + ex.Message);
        }
    }
}
