using System.Globalization;

using Autodesk.AutoCAD.ApplicationServices;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;
using WF = System.Windows.Forms;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Painel da solucao de pavimentacao por faixas (C3DPAVIMENTO), no padrao do painel do Viario (docs/DEVELOPMENT.md §8):
/// categorias, barra de comandos com icones, visor (planta e diagrama linear) com legenda, lista com menu do botao
/// direito e barra de status. So mostra e chama: o que mexe no desenho roda dentro de comando (C3DPAVTRECHO, C3DPAVEXEC...).
/// </summary>
internal sealed class PavimentoPanel : SW.Window
{
    public const string Trechos = "trechos", Faixas = "faixas", Solucoes = "solucoes", Planilha = "planilha", Pendencias = "pendencias", Config = "config";
    private const string Modulo = "PAVIMENTO";
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static PavimentoPanel? _instance;
    private static (string Categoria, List<string> Chaves)? _pendente;

    private readonly ToolTheme T = TemaClaro ? ToolTheme.Light : ToolTheme.Dark;
    private readonly Dictionary<string, WC.Button> _abas = new();
    private readonly Dictionary<string, SW.FrameworkElement> _barras = new();
    private readonly Dictionary<string, WC.ListView> _listas = new();
    /// <summary>O que aparece na area das listas em cada categoria (a propria lista; na Planilha, as duas tabelas lado a lado).</summary>
    private readonly Dictionary<string, SW.FrameworkElement> _vistas = new();
    private readonly Dictionary<string, WM.ImageSource> _icones = new();
    private string _categoria = Trechos;
    private Document? _doc;
    private PavSessao? _s;
    private bool _carregando, _doVisor;

    private readonly WC.TextBlock _status = new();
    private readonly WC.TextBlock _info = new();
    // dois visores sobre os mesmos objetos: a planta em cima e o diagrama linear embaixo; cada um pode ser ocultado
    private readonly PavimentoVisor _visor = new();
    private readonly PavimentoVisor _linear = new() { Retificada = true, VerLegenda = false };
    private IEnumerable<PavimentoVisor> Visores { get { yield return _visor; yield return _linear; } }
    /// <summary>Visor em que foi dado o clique que mudou a selecao (ele nao muda de vista; o outro vai ate o objeto).</summary>
    private PavimentoVisor? _origem;
    private bool _verPlanta = LerPreferencia("ver_planta") != "0", _verLinear = LerPreferencia("ver_diagrama") != "0", _verLegenda = true;
    // divisoes deixadas pelo usuario nas duas barras (proporcoes; lembradas entre aberturas do Civil)
    private double _pesoPlanta = Peso("peso_planta", 1), _pesoLinear = Peso("peso_diagrama", 1), _pesoVisores = Peso("peso_visores", 5), _pesoLista = Peso("peso_lista", 4);
    private readonly WC.RowDefinition _linhaPlanta = new(), _linhaLinear = new();
    private SW.FrameworkElement _camadaPlanta = null!, _camadaLinear = null!;
    private WC.GridSplitter _divisorVisor = null!;
    private readonly WC.RowDefinition _linhaVisores = new(), _linhaLista = new() { MinHeight = 80 };
    private readonly System.Windows.Shapes.Line _cursorPlanta = new(), _cursorLinear = new();
    private readonly WC.Grid _centro = new();
    private SW.FrameworkElement _areaVisor = null!, _divisor = null!, _areaListas = null!, _proximo = null!;
    private WC.CheckBox _cxPlanta = null!, _cxLinear = null!;
    private WC.Button _btExibir = null!, _btEnquadrar = null!;
    private Dictionary<string, VisorItem> _porChave = new();

    private readonly WC.ListView _lvTrechos = new(), _lvFaixas = new(), _lvSolucoes = new(), _lvPend = new(), _lvNota = new(), _lvQuant = new();
    private readonly WC.ComboBox _cbSolucao = new();
    private readonly WC.ComboBox _cbLimite = new();
    private interface ILinha { string Chave { get; } }
    private sealed record LinhaTrecho(string Chave, PavTrecho Trecho, WM.Brush Pincel, string Id, string Solucao, string Alvo, string Inicio, string Fim,
        string Extensao, string Area, string Limite) : ILinha;
    private sealed record LinhaFaixa(string Chave, int Faixa, AreaAParte? AreaObj, string Tipo, string Nome, string Inicio, string Fim, string Largura,
        string Area, string Trechos, string Unida) : ILinha;
    private sealed record LinhaSolucao(string Chave, PavSolucao Sol, WM.Brush Pincel, string Nome, string Descricao, string Cor, string Padrao,
        string Trechos, string Area, string Layer, string Espessura, string Camadas) : ILinha;
    /// <summary>Linha da nota de servico (Trecho nulo = linha do total).</summary>
    private sealed record LinhaNota(string Chave, PavTrecho? Trecho, WM.Brush Pincel, string Faixa, string Inicio, string Fim, string Extensao, string Solucao,
        string Area, string Largura, string Limite, string InicioM, string FimM, string Descricao) : ILinha;
    /// <summary>Quantidade de uma camada de uma solucao, ou o total de um material (Sol nulo, varias solucoes).</summary>
    private sealed record LinhaQuant(string Chave, PavSolucao? Sol, List<string> Solucoes, WM.Brush Pincel, string Solucao, string Camada, string Espessura,
        string Area, string Volume) : ILinha;
    private sealed record LinhaPend(string Chave, Pendencia P, string Tipo, string Inicio, string Fim, string Comprimento, string Texto) : ILinha;

    private PavimentoPanel()
    {
        LogView.Atalho(this, Modulo);
        Estilos();
        Title = Nome;
        Width = 1120; Height = 680; MinWidth = 620; MinHeight = 420;
        FontFamily = new WM.FontFamily("Segoe UI");
        FontSize = 12;
        Background = T.Back; Foreground = T.Text;
        ShowInTaskbar = false;
        WindowStartupLocation = SW.WindowStartupLocation.CenterScreen;
        Content = Montar();
        PreviewKeyDown += (_, e) => { if (e.Key == WI.Key.F1) { Ajuda(); e.Handled = true; } };
        // o highlight no desenho espera o cursor parar um instante: passar por varias linhas nao redesenha o Civil a cada uma
        _relogioRealce.Tick += (_, _) =>
        {
            _relogioRealce.Stop();
            PavimentoDestaque.Mostrar(PavimentoDestaque.Cursor, _doc, Contornos(_realcePendente));
        };
        Closed += (_, _) => _relogioRealce.Stop();
    }

    private readonly SW.Threading.DispatcherTimer _relogioRealce = new() { Interval = TimeSpan.FromMilliseconds(45) };
    private List<string> _realcePendente = new();

    private static string Nome => "Pavimentação por faixas v" + C3DVersions.Pavimento;

    private static Action<PavimentoPanel>? _aoCriar;

    /// <summary>Troca o tema: o painel e montado de novo no mesmo lugar, com a mesma categoria e as mesmas vistas.</summary>
    private void TrocarTema(bool claro)
    {
        if (claro == TemaClaro) return;
        TemaClaro = claro;
        PavimentoPanel velho = this;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_instance != velho) return;
            SW.Rect r = velho.RestoreBounds;
            SW.WindowState estado = velho.WindowState;
            velho.Close();
            _aoCriar = novo =>
            {
                if (!r.IsEmpty)
                {
                    novo.WindowStartupLocation = SW.WindowStartupLocation.Manual;
                    novo.Left = r.Left; novo.Top = r.Top; novo.Width = r.Width; novo.Height = r.Height;
                }
                if (estado == SW.WindowState.Maximized) novo.WindowState = estado;
                novo.CopiarVistas(velho);
            };
            try { ShowPanel(velho._categoria); }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Painel: falha ao trocar o tema", ex); }
            finally { _aoCriar = null; }
        }), SW.Threading.DispatcherPriority.Background);
    }

    private void CopiarVistas(PavimentoPanel o)
    {
        _verPlanta = o._verPlanta; _verLinear = o._verLinear; _verLegenda = o._verLegenda;
        _pesoPlanta = o._pesoPlanta; _pesoLinear = o._pesoLinear; _pesoVisores = o._pesoVisores; _pesoLista = o._pesoLista;
        foreach (PavimentoVisor v in Visores)
        {
            v.VerNumeros = o._visor.VerNumeros; v.VerTrechos = o._visor.VerTrechos; v.VerAreas = o._visor.VerAreas;
            v.VerPendencias = o._visor.VerPendencias; v.VerEstacas = o._visor.VerEstacas; v.VerExistente = o._visor.VerExistente;
        }
        AplicarVistas();
    }

    public static void ShowPanel(string? categoria = null)
    {
        if (_instance is null)
        {
            _instance = new PavimentoPanel();
            _aoCriar?.Invoke(_instance);
            _instance.Closed += (_, _) =>
            {
                AcApp.DocumentManager.DocumentActivated -= OnDocumentActivated;
                PavSessao.Mudou -= OnMudou;
                PavimentoDestaque.Limpar();
                _instance = null;
            };
            AcApp.DocumentManager.DocumentActivated += OnDocumentActivated;
            PavSessao.Mudou += OnMudou;
            AcApp.ShowModelessWindow(_instance);
        }
        else
        {
            _instance.Show();
            _instance.Activate();
        }
        if (categoria != null) _instance.Abrir(categoria);
        _instance.Recarregar();
    }

    /// <summary>Marca no painel (lista e visor) os itens escolhidos no desenho (C3DPAVSELECIONAR).</summary>
    internal static void Selecionar(string categoria, List<string> chaves)
    {
        _pendente = (categoria, chaves);
        OnMudou();
    }

    private static void OnDocumentActivated(object? sender, DocumentCollectionEventArgs e)
    {
        PavimentoDestaque.Limpar();
        OnMudou();
    }

    private static void OnMudou()
    {
        PavimentoPanel? p = _instance;
        p?.Dispatcher.BeginInvoke(new Action(() => { if (_instance == p) { p.Recarregar(); p.VoltarConfig(); } }), SW.Threading.DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ estilos e montagem

    private void Estilos()
    {
        if (!T.IsDarkTheme)
        {
            // tema claro: controles do proprio Windows (botoes, listas, caixas de marcar e menus), sem estilo do plugin
            SW.Style linha = new(typeof(WC.ListViewItem));
            linha.Setters.Add(new SW.Setter(WC.Control.HorizontalContentAlignmentProperty, SW.HorizontalAlignment.Stretch));
            linha.Setters.Add(new SW.EventSetter(SW.UIElement.MouseEnterEvent, new WI.MouseEventHandler(LinhaEntrou)));
            linha.Setters.Add(new SW.EventSetter(SW.UIElement.MouseLeaveEvent, new WI.MouseEventHandler(LinhaSaiu)));
            Resources[typeof(WC.ListViewItem)] = linha;
            return;
        }
        ToolStyles.Aplicar(Resources, T);
        try { Resources.MergedDictionaries.Add(ToolStyles.Menus(T)); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: estilo dos menus: " + ex.Message); }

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
        item.Setters.Add(new SW.Setter(WC.Control.HorizontalContentAlignmentProperty, SW.HorizontalAlignment.Stretch));
        item.Setters.Add(new SW.Setter(WC.Control.TemplateProperty, rowTemplate));
        // highlight no desenho e no visor ao passar o cursor na linha
        item.Setters.Add(new SW.EventSetter(SW.UIElement.MouseEnterEvent, new WI.MouseEventHandler(LinhaEntrou)));
        item.Setters.Add(new SW.EventSetter(SW.UIElement.MouseLeaveEvent, new WI.MouseEventHandler(LinhaSaiu)));
        Resources[typeof(WC.ListViewItem)] = item;
    }

    private WM.ImageSource IconeDe(string chave)
    {
        if (!_icones.TryGetValue(chave, out WM.ImageSource? img))
            _icones[chave] = img = TemaClaro ? ToolIcons.Create(chave, T.Text, T.Accent, ToolIcons.AmbarNoClaro) : ToolIcons.Create(chave, T.Text, T.Accent);
        return img;
    }

    private static WC.ToolTip Dica(string titulo, string descricao, string? comando = null)
    {
        var p = new WC.StackPanel { MaxWidth = 340 };
        p.Children.Add(new WC.TextBlock { Text = titulo, FontWeight = SW.FontWeights.Bold });
        if (descricao.Length > 0)
            p.Children.Add(new WC.TextBlock { Text = descricao, TextWrapping = SW.TextWrapping.Wrap, Margin = new SW.Thickness(0, 4, 0, 0) });
        if (!string.IsNullOrEmpty(comando))
            p.Children.Add(new WC.TextBlock { Text = comando, Opacity = 0.65, Margin = new SW.Thickness(0, 4, 0, 0) });
        return new WC.ToolTip { Content = p };
    }

    /// <summary>Botao so com icone da barra de comandos, com dica (titulo, descricao e comando).</summary>
    private WC.Button Icone(string chave, string titulo, string descricao, string? comando, Action acao)
    {
        var b = new WC.Button
        {
            Content = new WC.Image { Source = IconeDe(chave), Width = 18, Height = 18 },
            Padding = new SW.Thickness(3), Margin = new SW.Thickness(0, 0, 1, 0),
            Background = WM.Brushes.Transparent, BorderBrush = WM.Brushes.Transparent,
            ToolTip = Dica(titulo, descricao, comando),
        };
        WC.ToolTipService.SetInitialShowDelay(b, 250);
        WC.ToolTipService.SetShowDuration(b, 30000);
        b.Click += (_, _) => acao();
        return b;
    }

    private SW.FrameworkElement Separador() => new WC.Border { Width = 1, Background = T.Line, Margin = new SW.Thickness(5, 3, 6, 3) };

    private WC.Button Botao(string texto, string? dica) => new()
    {
        Content = texto, ToolTip = dica, Padding = new SW.Thickness(9, 3, 9, 3), Margin = new SW.Thickness(0, 0, 5, 0), MinHeight = 24,
    };

    private WC.TextBlock Rotulo(string texto, string? dica = null) => new()
    {
        Text = texto, ToolTip = dica, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 6, 0),
    };

    private SW.UIElement Montar()
    {
        var root = new WC.DockPanel { Margin = new SW.Thickness(8) };

        // 1) categorias, desenho e "?"
        var topo = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 6) };
        WC.Button ajuda = Botao("?", "Ajuda da categoria aberta (F1)");
        ajuda.Width = 26; ajuda.Margin = new SW.Thickness(6, 0, 0, 0); ajuda.FontWeight = SW.FontWeights.Bold;
        ajuda.Click += (_, _) => Ajuda();
        WC.DockPanel.SetDock(ajuda, WC.Dock.Right);
        topo.Children.Add(ajuda);
        var tema = new WC.CheckBox
        {
            Content = "Tema claro", IsChecked = TemaClaro, ToolTip = "Aparência clara do Windows neste painel. Lembrada neste computador.",
            VerticalAlignment = SW.VerticalAlignment.Center, VerticalContentAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(10, 0, 4, 0),
        };
        tema.Click += (_, _) => TrocarTema(tema.IsChecked == true);
        WC.DockPanel.SetDock(tema, WC.Dock.Right);
        topo.Children.Add(tema);
        var cats = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        foreach (var (chave, nome, icone, dica) in new[]
        {
            (Trechos, "Trechos", "pav-trechos", "Trechos com solução: faixa ou área, estaca inicial e final."),
            (Faixas, "Faixas", "pav-faixas", "Faixas numeradas e áreas fora das faixas, lidas do Corridor e dos XREFs."),
            (Solucoes, "Soluções", "pav-solucoes", "Tipos de tratamento: descrição, camadas, layer, cor e Hatch pattern."),
            (Planilha, "Planilha", "pav-planilha", "Nota de serviço dos trechos e quantidades por camada, com exportação para Excel já com as fórmulas."),
            (Pendencias, "Pendências", "pav-pendencias", "Vãos de divisa e de bordo ligados na leitura, para conferência."),
            (Config, "Configuração...", "config", "Corridor, Alignment de referência, codes, layers dos XREFs e hachuras."),
        })
        {
            var conteudo = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
            conteudo.Children.Add(new WC.Image { Source = IconeDe(icone), Width = 16, Height = 16, Margin = new SW.Thickness(0, 0, 5, 0) });
            conteudo.Children.Add(new WC.TextBlock { Text = nome, VerticalAlignment = SW.VerticalAlignment.Center });
            var b = new WC.Button { Content = conteudo, ToolTip = dica, Padding = new SW.Thickness(8, 3, 9, 3), Margin = new SW.Thickness(0, 0, 2, 0), MinHeight = 26 };
            string k = chave;
            b.Click += (_, _) => Abrir(k);
            _abas[chave] = b;
            cats.Children.Add(b);
        }
        topo.Children.Add(cats);
        WC.DockPanel.SetDock(topo, WC.Dock.Top);
        root.Children.Add(topo);

        // 2) barra de comandos da categoria + solucao e limite do proximo trecho
        var barra = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 6), LastChildFill = true };
        var proximo = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        proximo.Children.Add(Rotulo("Solução", "Solução do próximo trecho."));
        _cbSolucao.MinWidth = 110; _cbSolucao.Margin = new SW.Thickness(0, 0, 10, 0);
        _cbSolucao.ToolTip = "Solução do próximo trecho. Também troca com um clique no nome, na legenda do visor.";
        _cbSolucao.SelectionChanged += (_, _) =>
        {
            if (_carregando || _s == null || _cbSolucao.SelectedItem is not string n) return;
            _s.SolucaoAtual = n; foreach (PavimentoVisor v in Visores) { v.SolucaoAtual = n; v.InvalidateVisual(); }
        };
        proximo.Children.Add(_cbSolucao);
        proximo.Children.Add(Rotulo("Limite", "Largura tomada pelo próximo trecho."));
        _cbLimite.Items.Add("Faixa inteira"); _cbLimite.Items.Add("Alargamento");
        _cbLimite.MinWidth = 120;
        _cbLimite.ToolTip = "Faixa inteira: da divisa ao bordo do pavimento.\nAlargamento: só a parte nova, do asfalto existente ao bordo do pavimento (meio-fio e sarjeta existentes entram).";
        _cbLimite.SelectionChanged += (_, _) => { if (!_carregando && _s != null) _s.ModoAtual = _cbLimite.SelectedIndex == 1 ? PavTrecho.Fatia : PavTrecho.Inteira; };
        proximo.Children.Add(_cbLimite);
        _proximo = proximo;
        WC.DockPanel.SetDock(proximo, WC.Dock.Right);
        barra.Children.Add(proximo);
        var bandeja = new WC.Grid();
        _barras[Trechos] = BarraTrechos();
        _barras[Faixas] = BarraFaixas();
        _barras[Solucoes] = BarraSolucoes();
        _barras[Planilha] = BarraPlanilha();
        _barras[Pendencias] = BarraPendencias();
        foreach (SW.FrameworkElement b in _barras.Values) bandeja.Children.Add(b);
        barra.Children.Add(bandeja);
        WC.DockPanel.SetDock(barra, WC.Dock.Top);
        root.Children.Add(barra);

        // 7) status
        _status.Foreground = T.Muted; _status.Margin = new SW.Thickness(0, 6, 0, 0);
        _status.TextTrimming = SW.TextTrimming.CharacterEllipsis;
        WC.DockPanel.SetDock(_status, WC.Dock.Bottom);
        root.Children.Add(_status);

        // 3) visor, 4) divisor, 5) lista
        _centro.RowDefinitions.Add(_linhaVisores);
        _centro.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        _centro.RowDefinitions.Add(_linhaLista);
        _areaVisor = MontarVisor();
        _centro.Children.Add(_areaVisor);
        var divisor = new WC.GridSplitter
        {
            Height = 7, HorizontalAlignment = SW.HorizontalAlignment.Stretch, VerticalAlignment = SW.VerticalAlignment.Center, Background = T.Back,
            ResizeDirection = WC.GridResizeDirection.Rows, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext,
        };
        WC.Grid.SetRow(divisor, 1);
        divisor.DragCompleted += (_, _) => GuardarDivisoes();
        _divisor = divisor;
        _centro.Children.Add(divisor);
        var listas = new WC.Grid();
        MontarListas();
        foreach (SW.FrameworkElement v in _vistas.Values) listas.Children.Add(v);
        var baixo = new WC.Grid();
        baixo.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star), MinWidth = 200 });
        baixo.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        _colProps = new WC.ColumnDefinition { Width = new SW.GridLength(260) };
        baixo.ColumnDefinitions.Add(_colProps);
        baixo.Children.Add(listas);
        _divisorProps = new WC.GridSplitter
        {
            Width = 6, HorizontalAlignment = SW.HorizontalAlignment.Center, VerticalAlignment = SW.VerticalAlignment.Stretch, Background = T.Back,
            ResizeDirection = WC.GridResizeDirection.Columns, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext,
        };
        WC.Grid.SetColumn(_divisorProps, 1);
        baixo.Children.Add(_divisorProps);
        _areaProps = MontarPropriedades();
        WC.Grid.SetColumn(_areaProps, 2);
        baixo.Children.Add(_areaProps);
        WC.Grid.SetRow(baixo, 2);
        _areaListas = baixo;
        _centro.Children.Add(baixo);
        AplicarPropriedades();
        root.Children.Add(_centro);
        AplicarVistas();
        Abrir(Trechos);
        return root;
    }

    private static WC.StackPanel Bandeja() => new() { Orientation = WC.Orientation.Horizontal };

    private SW.FrameworkElement BarraTrechos()
    {
        WC.StackPanel b = Bandeja();
        b.Children.Add(Icone("pav-trecho-novo", "Novo trecho", "Clique na faixa ou na área no desenho e marque a estaca inicial e a final. A área fecha ao vivo com o cursor.",
            C3DCommands.Pavimento.Trecho, () => NovoTrecho(null)));
        b.Children.Add(Icone("pav-trecho-editar", "Editar trecho", "Solução, limite e estacas do trecho marcado.", null, EditarTrechoMarcado));
        b.Children.Add(Icone("excluir", "Apagar", "Apaga os trechos marcados e as hachuras deles, com confirmação. Sem trecho marcado, clique nos trechos no desenho. U desfaz.", C3DCommands.Pavimento.Apagar, () => ApagarTrechos(TrechosMarcados())));
        b.Children.Add(Icone("pav-importar", "Importar nota de serviço", "Lê a planilha .xlsx (Faixa, Estaca inicial, Estaca final, Solução) e cria os trechos. Mostra as linhas antes de lançar. U desfaz.",
            C3DCommands.Pavimento.Importar, () => Enviar(C3DCommands.Pavimento.Importar)));
        b.Children.Add(Icone("pav-implantar", "Implantação na via toda", "Propõe um trecho de Alargamento para cada intervalo com pavimento novo, nas faixas e nas áreas. Mostra a lista antes de lançar. U desfaz.",
            C3DCommands.Pavimento.Implantar, () => Enviar(C3DCommands.Pavimento.Implantar)));
        b.Children.Add(Icone("pav-solidos", "Sólidos das camadas", "Gera um sólido 3D por camada dos trechos marcados (ou de todos), abaixo da surface do topo do pavimento, com Property Set. Deixa o DWG bem maior: as hachuras já têm os dados, e o C3DIFC cria os sólidos dele na exportação. U desfaz.",
            C3DCommands.Pavimento.Solidos, () =>
            {
                List<PavTrecho> ts = TrechosMarcados();
                PavimentoCommands.AlvoSolidos = ts.Count > 0 ? ts.Select(t => t.Id).ToList() : null;
                Enviar(C3DCommands.Pavimento.Solidos);
            }));
        b.Children.Add(Icone("pav-diagrama-dwg", "Diagrama linear no DWG", "Desenha o diagrama linear no desenho: estacas, uma linha por faixa e a barra de cada trecho, com Property Set. Acompanha os trechos e marca a estaca do cursor na planta e no diagrama. U desfaz.",
            C3DCommands.Pavimento.Diagrama, () => Enviar(C3DCommands.Pavimento.Diagrama)));
        b.Children.Add(Icone("pav-texto-faixas", "Texto das faixas", "Clique na faixa para inserir o texto que a identifica: a prévia segue o cursor, no sentido da faixa. Opção Todas põe em todas as faixas. Muda sozinho quando a faixa é renumerada. U desfaz.",
            C3DCommands.Pavimento.TextoFaixas, () => Enviar(C3DCommands.Pavimento.TextoFaixas)));
        b.Children.Add(Icone("pav-legenda", "Legenda no DWG", "Desenha a legenda das soluções com trecho lançado: amostra da hachura, nome e descrição. Acompanha os trechos. U desfaz.",
            C3DCommands.Pavimento.Legenda, () => Enviar(C3DCommands.Pavimento.Legenda)));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-selecionar", "Selecionar em planta", "Clique nos trechos, faixas ou áreas no desenho para marcá-los aqui. Com hachuras já selecionadas, marca os trechos delas.",
            C3DCommands.Pavimento.Selecionar, () => Enviar(C3DCommands.Pavimento.Selecionar)));
        b.Children.Add(Icone("pav-hachuras", "Selecionar hachuras", "Seleciona no desenho as hachuras dos trechos marcados.", null, () => SelecionarNoDesenho(TrechosMarcados())));
        b.Children.Add(Icone("zoom", "Zoom", "Mostra no desenho os itens marcados.", null, ZoomMarcados));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-redesenhar", "Redesenhar hachuras", "Refaz a hachura de todos os trechos com a geometria lida.", C3DCommands.Pavimento.Hachuras,
            () => Enviar(C3DCommands.Pavimento.Hachuras)));
        return b;
    }

    private SW.FrameworkElement BarraFaixas()
    {
        WC.StackPanel b = Bandeja();
        b.Children.Add(Icone("pav-ler", "Ler Corridor e XREFs", "Lê de novo o Corridor e os XREFs e remonta as faixas. O Corridor não é alterado nem reconstruído.",
            C3DCommands.Pavimento.Reler, () => Enviar(C3DCommands.Pavimento.Reler)));
        b.Children.Add(Icone("pav-zerar", "Zerar dados do desenho", "Para DWG copiado de outro viário: volta Corridor, Alignment, codes e layers ao padrão, ou apaga também trechos, hachuras, diagrama, textos e legenda. Pede confirmação. U desfaz.",
            C3DCommands.Pavimento.Zerar, () => Enviar(C3DCommands.Pavimento.Zerar)));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-trecho-novo", "Novo trecho", "Novo trecho na faixa ou na área marcada, com a solução corrente.", C3DCommands.Pavimento.Trecho, NovoTrechoNaMarcada));
        b.Children.Add(Icone("pav-divisa", "Divisa manual", "Quando a leitura erra: clique os pontos de uma divisa de faixa (layer PAV-DIVISA, divide sempre) ou, pela opção Bordo, de um bordo (PAV-BORDO). Prévia ao vivo; relê as faixas no fim. Apagar a linha desfaz a divisa.",
            C3DCommands.Pavimento.DivisaManual, () => Enviar(C3DCommands.Pavimento.DivisaManual)));
        b.Children.Add(Icone("pav-prolongar", "Prolongar faixas", "Faixa cuja linha de fora (meio-fio) acaba antes do pavimento segue pela paralela ao eixo; baia encostada numa faixa sem meio-fio entre elas passa a ser da faixa. Mostra o que muda e pede confirmação. U desfaz.",
            C3DCommands.Pavimento.Prolongar, () => Enviar(C3DCommands.Pavimento.Prolongar)));
        b.Children.Add(Icone("pav-numerar", "Numerar", "Troca o número da faixa marcada. Sem faixa marcada, clique na faixa no desenho.", C3DCommands.Pavimento.Numerar, NumerarMarcada));
        b.Children.Add(Icone("pav-unir", "Unir à faixa", "A faixa vizinha passa a abranger a área marcada (boca de rua, abertura de canteiro, esquina).", C3DCommands.Pavimento.Unir,
            () => UnirMarcada(true)));
        b.Children.Add(Icone("pav-juntar", "Juntar faixas", "Clique na faixa de destino e depois nas faixas e áreas vizinhas que passam a ser dela (também a faixa que continua depois de uma boca de rua). Prévia e m² ao vivo; Enter aplica. U desfaz; Separar desfaz depois.",
            C3DCommands.Pavimento.Unir, () => Enviar(C3DCommands.Pavimento.Unir)));
        b.Children.Add(Icone("pav-isolar", "Isolar área", "A área marcada volta a ser separada da faixa.", C3DCommands.Pavimento.Unir, () => UnirMarcada(false)));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-selecionar", "Selecionar em planta", "Clique nos trechos, faixas ou áreas no desenho para marcá-los aqui.",
            C3DCommands.Pavimento.Selecionar, () => Enviar(C3DCommands.Pavimento.Selecionar)));
        b.Children.Add(Icone("zoom", "Zoom", "Mostra no desenho os itens marcados.", null, ZoomMarcados));
        return b;
    }

    private SW.FrameworkElement BarraSolucoes()
    {
        WC.StackPanel b = Bandeja();
        b.Children.Add(Icone("pav-solucao-nova", "Nova solução", "Cadastra outra solução.", null, () => EditarSolucao(null)));
        b.Children.Add(Icone("editar", "Editar solução", "Nome, descrição, cor e Hatch pattern da solução marcada.", null, () => EditarSolucao(SolucaoMarcada())));
        b.Children.Add(Icone("cor", "Color", "Cor do layer da solução marcada: Index Color ou True Color. As hachuras são ByLayer.", null,
            () => { if (SolucaoMarcada() is PavSolucao x) EscolherCor(x); }));
        b.Children.Add(Icone("pav-camadas", "Camadas", "Material e espessura das camadas da solução marcada, para o volume na Planilha.", null,
            () => { if (SolucaoMarcada() is PavSolucao x) EditarCamadas(x); else Status("Nenhuma solução marcada."); }));
        b.Children.Add(Icone("excluir", "Remover", "Remove a solução marcada. Só sem trechos.", null, RemoverSolucao));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-hachuras", "Selecionar hachuras", "Seleciona no desenho as hachuras dos trechos da solução marcada.", null,
            () => { if (SolucaoMarcada() is PavSolucao x) SelecionarNoDesenho(TrechosDa(x.Nome)); }));
        b.Children.Add(Icone("zoom", "Zoom", "Mostra no desenho os trechos da solução marcada.", null, ZoomMarcados));
        return b;
    }

    private SW.FrameworkElement BarraPlanilha()
    {
        WC.StackPanel b = Bandeja();
        b.Children.Add(Icone("excel", "Exportar para Excel", "Grava a nota de serviço em .xlsx com as fórmulas: estacas, extensão, largura média, " +
            "área por solução e volume por camada. Abre o arquivo ao terminar.", null, ExportarExcel));
        b.Children.Add(Icone("pav-importar", "Importar nota de serviço", "Lê a planilha .xlsx (Faixa, Estaca inicial, Estaca final, Solução) e cria os trechos. Mostra as linhas antes de lançar. U desfaz.",
            C3DCommands.Pavimento.Importar, () => Enviar(C3DCommands.Pavimento.Importar)));
        b.Children.Add(Icone("copiar", "Copiar", "Copia as duas tabelas, com os valores, para colar no Excel.", null, CopiarPlanilha));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-camadas", "Camadas", "Material e espessura das camadas da solução da linha marcada: é o que dá o volume.", null, EditarCamadasDaMarcada));
        b.Children.Add(Icone("pav-trecho-editar", "Editar trecho", "Solução, limite e estacas do trecho marcado.", null, EditarTrechoMarcado));
        b.Children.Add(Separador());
        b.Children.Add(Icone("pav-hachuras", "Selecionar hachuras", "Seleciona no desenho as hachuras das linhas marcadas.", null, () => SelecionarNoDesenho(TrechosDaSelecao())));
        b.Children.Add(Icone("zoom", "Zoom", "Mostra no desenho os trechos das linhas marcadas.", null, ZoomMarcados));
        return b;
    }

    private SW.FrameworkElement BarraPendencias()
    {
        WC.StackPanel b = Bandeja();
        b.Children.Add(Icone("zoom", "Zoom", "Mostra a pendência marcada no desenho.", null, ZoomMarcados));
        b.Children.Add(Icone("pav-ler", "Ler Corridor e XREFs", "Lê de novo o Corridor e os XREFs e refaz esta lista.", C3DCommands.Pavimento.Reler,
            () => Enviar(C3DCommands.Pavimento.Reler)));
        return b;
    }

    private SW.FrameworkElement MontarVisor()
    {
        var caixa = new WC.Border { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1) };
        var d = new WC.DockPanel();
        var faixa = new WC.DockPanel { Background = T.Pane, LastChildFill = true };
        var direita = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(4, 1, 2, 1) };
        WC.CheckBox Caixa(string texto, string dica, bool planta)
        {
            var c = new WC.CheckBox
            {
                Content = texto, ToolTip = dica, Margin = new SW.Thickness(0, 0, 10, 0),
                VerticalAlignment = SW.VerticalAlignment.Center, VerticalContentAlignment = SW.VerticalAlignment.Center,
            };
            c.Click += (_, _) => AlternarVista(planta);
            direita.Children.Add(c);
            return c;
        }
        _cxPlanta = Caixa("Planta", "Mostra ou oculta a planta, na posição do desenho.", true);
        _cxLinear = Caixa("Diagrama linear", "Mostra ou oculta o diagrama linear: uma linha por faixa, com a barra de cada trecho da estaca inicial à final e a régua de estacas.", false);
        WC.Button enquadrar = Icone("previa", "Enquadrar", "Mostra o pavimento inteiro na planta e no diagrama linear.", null, EnquadrarVisores);
        enquadrar.Margin = new SW.Thickness(4, 0, 0, 0);
        direita.Children.Add(enquadrar);
        _btEnquadrar = enquadrar;
        WC.Button exibir = Botao("Exibir  ▾", "O que aparece na planta e no diagrama linear.");
        exibir.Margin = new SW.Thickness(4, 0, 0, 0); exibir.Padding = new SW.Thickness(7, 1, 7, 1); exibir.MinHeight = 20;
        exibir.Click += (_, _) => AbrirMenu(MenuExibir(), exibir, WC.Primitives.PlacementMode.Top);
        direita.Children.Add(exibir);
        _btExibir = exibir;
        WC.DockPanel.SetDock(direita, WC.Dock.Right);
        faixa.Children.Add(direita);
        _info.Foreground = T.Text; _info.VerticalAlignment = SW.VerticalAlignment.Center; _info.Margin = new SW.Thickness(6, 0, 0, 0);
        _info.TextTrimming = SW.TextTrimming.CharacterEllipsis;
        _info.FontFamily = new WM.FontFamily("Consolas");
        faixa.Children.Add(_info);
        WC.DockPanel.SetDock(faixa, WC.Dock.Bottom);
        d.Children.Add(faixa);

        // planta | divisor | diagrama linear. Por cima de cada visor, a linha que marca a estaca do cursor no outro.
        var g = new WC.Grid();
        g.RowDefinitions.Add(_linhaPlanta);
        g.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        g.RowDefinitions.Add(_linhaLinear);
        SW.FrameworkElement Camada(PavimentoVisor v, System.Windows.Shapes.Line cursor, int linha)
        {
            var c = new WC.Grid { ClipToBounds = true };
            c.Children.Add(v);
            cursor.Stroke = ToolTheme.Brush(245, 245, 245, 190); cursor.StrokeThickness = 1;
            cursor.StrokeDashArray = new WM.DoubleCollection { 4, 3 };
            cursor.IsHitTestVisible = false; cursor.Visibility = SW.Visibility.Collapsed;
            c.Children.Add(cursor);
            WC.Grid.SetRow(c, linha);
            g.Children.Add(c);
            return c;
        }
        _camadaPlanta = Camada(_visor, _cursorPlanta, 0);
        _divisorVisor = new WC.GridSplitter
        {
            Height = 7, HorizontalAlignment = SW.HorizontalAlignment.Stretch, VerticalAlignment = SW.VerticalAlignment.Center, Background = T.Line,
            ResizeDirection = WC.GridResizeDirection.Rows, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext,
        };
        WC.Grid.SetRow(_divisorVisor, 1);
        _divisorVisor.DragCompleted += (_, _) => GuardarDivisoes();
        g.Children.Add(_divisorVisor);
        _camadaLinear = Camada(_linear, _cursorLinear, 2);
        d.Children.Add(g);
        caixa.Child = d;

        _visor.GiroAoAbrir = v => GiroPara(ModoGiro(), v);
        _visor.GiroMudou += g => GravarPreferencia(ChaveGiro(), "a:" + g.ToString("0.###", CultureInfo.InvariantCulture));
        foreach (PavimentoVisor visor in Visores)
        {
            PavimentoVisor v = visor;
            v.ToolTip = null;
            v.Informar += t => _info.Text = t;
            v.Sobre += it => Realcar(it == null ? Array.Empty<string>() : new[] { it.Chave }, noVisor: false);
            v.SobreLegenda += nome => Realcar(nome == null ? Array.Empty<string>() : TrechosDa(nome).Select(VisorItens.ChaveTrecho).ToArray(), noVisor: false);
            v.Clique += (it, somar) =>
            {
                _origem = v;
                try { AoClicarNoVisor(it, somar); }
                finally { _origem = null; }
            };
            v.DuploClique += it => { if (it != null) ZoomChaves(new[] { it.Chave }); };
            v.CliqueLegenda += (nome, quadro) =>
            {
                PavSolucao? x = _s?.Dados.Solucao(nome);
                if (x == null) return;
                if (quadro) EscolherCor(x);
                else _cbSolucao.SelectedItem = x.Nome;
            };
            v.Menu += (it, legenda) =>
            {
                _origem = v;
                try { AoPedirMenuNoVisor(v, it, legenda); }
                finally { _origem = null; }
            };
            v.MenuLinhas += chave => AbrirMenu(ItensLinhas(chave), v, WC.Primitives.PlacementMode.MousePoint);
            v.EstacaSobre += estaca => MarcarEstaca(v, estaca);
            v.MenuSimbolo += nome =>
            {
                if (nome == PavimentoVisor.SimboloExistente) AbrirMenu(ItensTransparencia(), v, WC.Primitives.PlacementMode.MousePoint);
            };
        }
        return caixa;
    }

    private void EnquadrarVisores()
    {
        foreach (PavimentoVisor v in Visores) v.Enquadrar();
    }

    private static double Peso(string chave, double padrao)
        => double.TryParse(LerPreferencia(chave), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 && v < 1e5 ? v : padrao;

    /// <summary>Barra divisoria solta: guarda a divisao para esta e para as proximas aberturas do painel.</summary>
    private void GuardarDivisoes()
    {
        void Par(WC.RowDefinition a, WC.RowDefinition b, ref double pa, ref double pb, string ca, string cb)
        {
            if (a.ActualHeight < 1 || b.ActualHeight < 1) return;
            pa = a.ActualHeight; pb = b.ActualHeight;
            GravarPreferencia(ca, pa.ToString("0.#", CultureInfo.InvariantCulture));
            GravarPreferencia(cb, pb.ToString("0.#", CultureInfo.InvariantCulture));
        }
        if (_verPlanta && _verLinear) Par(_linhaPlanta, _linhaLinear, ref _pesoPlanta, ref _pesoLinear, "peso_planta", "peso_diagrama");
        if (_verPlanta || _verLinear) Par(_linhaVisores, _linhaLista, ref _pesoVisores, ref _pesoLista, "peso_visores", "peso_lista");
    }

    /// <summary>Mostra ou oculta a planta ou o diagrama linear. Com os dois ocultos, a lista usa a altura toda.</summary>
    private void AlternarVista(bool planta)
    {
        if (planta) _verPlanta = !_verPlanta; else _verLinear = !_verLinear;
        GravarPreferencia("ver_planta", _verPlanta ? "1" : "0");
        GravarPreferencia("ver_diagrama", _verLinear ? "1" : "0");
        AplicarVistas();
        // o que acabou de aparecer se enquadra ao ganhar tamanho
        if (planta && _verPlanta) _visor.Enquadrar();
        if (!planta && _verLinear) _linear.Enquadrar();
    }

    private void AplicarVistas()
    {
        _camadaPlanta.Visibility = _verPlanta ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _camadaLinear.Visibility = _verLinear ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _divisorVisor.Visibility = _verPlanta && _verLinear ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _linhaPlanta.MinHeight = _verPlanta ? 60 : 0;
        _linhaLinear.MinHeight = _verLinear ? 60 : 0;
        // os dois ocultos: da area dos visores fica so a barra com as caixas de marcar
        bool algum = _verPlanta || _verLinear;
        _linhaVisores.MinHeight = algum ? 35 + (_verPlanta ? 60 : 0) + (_verLinear ? 60 : 0) : 0;
        _linhaVisores.Height = algum ? new SW.GridLength(_pesoVisores, SW.GridUnitType.Star) : SW.GridLength.Auto;
        _linhaLista.Height = new SW.GridLength(algum ? _pesoLista : 1, SW.GridUnitType.Star);
        if (_divisor != null) _divisor.IsEnabled = algum;
        if (_btExibir != null) { _btExibir.IsEnabled = _btEnquadrar.IsEnabled = algum; _btEnquadrar.Opacity = algum ? 1 : 0.35; }
        _linear.LinhasOcultas = LinhasOcultas;
        _linhaPlanta.Height = _verPlanta ? new SW.GridLength(_pesoPlanta, SW.GridUnitType.Star) : new SW.GridLength(0);
        _linhaLinear.Height = _verLinear ? new SW.GridLength(_pesoLinear, SW.GridUnitType.Star) : new SW.GridLength(0);
        _cxPlanta.IsChecked = _verPlanta;
        _cxLinear.IsChecked = _verLinear;
        // a legenda fica na planta; com a planta oculta, no diagrama
        _visor.VerLegenda = _verLegenda;
        _linear.VerLegenda = false;
        foreach (PavimentoVisor v in Visores) v.TransparenciaExistente = TransparenciaExistente;
        _cursorPlanta.Visibility = _cursorLinear.Visibility = SW.Visibility.Collapsed;
        foreach (PavimentoVisor v in Visores) v.InvalidateVisual();
    }

    /// <summary>Com o cursor num visor, marca a mesma estaca no outro.</summary>
    private void MarcarEstaca(PavimentoVisor origem, double? estaca)
    {
        foreach (var (v, linha) in new[] { (_visor, _cursorPlanta), (_linear, _cursorLinear) })
        {
            (SW.Point A, SW.Point B)? seg = estaca is double e && !ReferenceEquals(v, origem) && v.IsVisible ? v.LinhaDaEstaca(e) : null;
            if (seg == null) { linha.Visibility = SW.Visibility.Collapsed; continue; }
            linha.X1 = seg.Value.A.X; linha.Y1 = seg.Value.A.Y; linha.X2 = seg.Value.B.X; linha.Y2 = seg.Value.B.Y;
            linha.Visibility = SW.Visibility.Visible;
        }
    }

    private WC.GridViewColumn Coluna(string titulo, string campo, double largura, bool direita = false)
    {
        var f = new SW.FrameworkElementFactory(typeof(WC.TextBlock));
        f.SetBinding(WC.TextBlock.TextProperty, new WD.Binding(campo));
        f.SetValue(WC.TextBlock.TextTrimmingProperty, SW.TextTrimming.CharacterEllipsis);
        if (direita)
        {
            f.SetValue(WC.TextBlock.TextAlignmentProperty, SW.TextAlignment.Right);
            f.SetValue(SW.FrameworkElement.MarginProperty, new SW.Thickness(0, 0, 10, 0));
        }
        var cab = new WC.GridViewColumnHeader { Content = titulo, Tag = (titulo, campo), ToolTip = "Clique: ordenar. Botão direito: filtrar." };
        return new WC.GridViewColumn { Header = cab, Width = largura, CellTemplate = new SW.DataTemplate { VisualTree = f } };
    }

    // ------------------------------------------------------------------ filtro e ordem por coluna

    private readonly Dictionary<(WC.ListView Lista, string Campo), string> _filtros = new();
    private readonly Dictionary<WC.ListView, (string Campo, bool Desc)> _ordens = new();
    private readonly Dictionary<WC.ListView, List<WC.GridViewColumnHeader>> _cabecalhos = new();

    /// <summary>Linha de total (nota de servico, quantidades): fica sempre, no fim.</summary>
    private static bool LinhaFixa(object? o) => o is LinhaNota { Trecho: null } or LinhaQuant { Sol: null };

    private static string Celula(object? o, string campo)
        => o?.GetType().GetProperty(campo)?.GetValue(o) as string ?? "";

    /// <summary>Numero no formato do painel ("8.639,87"), estaca ("27+15,40") ou texto.</summary>
    private static bool NumeroDaCelula(string t, out double v)
    {
        v = 0;
        t = t.Trim();
        if (t.Length == 0) return false;
        if (Estaca.Ler(t, out double est) && t.Contains('+')) { v = est; return true; }
        return double.TryParse(t, NumberStyles.Number, Br, out v);
    }

    private sealed class OrdemDaColuna : System.Collections.IComparer
    {
        private readonly string _campo; private readonly bool _desc;
        public OrdemDaColuna(string campo, bool desc) { _campo = campo; _desc = desc; }
        public int Compare(object? x, object? y)
        {
            bool fx = LinhaFixa(x), fy = LinhaFixa(y);
            if (fx || fy) return fx.CompareTo(fy);
            string a = Celula(x, _campo), b = Celula(y, _campo);
            bool na = NumeroDaCelula(a, out double va), nb = NumeroDaCelula(b, out double vb);
            int c = na && nb ? va.CompareTo(vb)
                : na != nb ? (na ? -1 : 1)
                : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);
            return _desc ? -c : c;
        }
    }

    private void LigarCabecalhos(WC.ListView lv, WC.GridView gv)
    {
        var lista = new List<WC.GridViewColumnHeader>();
        foreach (WC.GridViewColumn c in gv.Columns)
        {
            if (c.Header is not WC.GridViewColumnHeader { Tag: (string, string campo) } h) continue;
            lista.Add(h);
            h.Click += (_, _) =>
            {
                if (_ordens.TryGetValue(lv, out var o) && o.Campo == campo) { if (o.Desc) _ordens.Remove(lv); else _ordens[lv] = (campo, true); }
                else _ordens[lv] = (campo, false);
                AplicarFiltros(lv);
            };
            h.MouseRightButtonUp += (_, e) => { MenuDoCabecalho(lv, h, campo); e.Handled = true; };
        }
        _cabecalhos[lv] = lista;
    }

    private void MenuDoCabecalho(WC.ListView lv, WC.GridViewColumnHeader h, string campo)
    {
        (string titulo, _) = ((string, string))h.Tag;
        var menu = new WC.ContextMenu { PlacementTarget = h, Placement = WC.Primitives.PlacementMode.Bottom };
        bool tem = _filtros.ContainsKey((lv, campo));
        menu.Items.Add(Item("Filtrar...", () =>
        {
            (WF.Form f, Func<string?> r) = Viario.ViarioDialogos.CriarFiltroTexto(titulo, tem ? _filtros[(lv, campo)] : "");
            string? valor;
            using (f) valor = AcApp.ShowModalDialog(f) == WF.DialogResult.OK ? r() : null;
            if (valor == null) return;
            if (valor.Length == 0) _filtros.Remove((lv, campo)); else _filtros[(lv, campo)] = valor;
            AplicarFiltros(lv);
        }));
        // valores da coluna, para filtrar com um clique (ate 15 diferentes)
        var valores = (lv.ItemsSource?.Cast<object>() ?? Array.Empty<object>()).Where(o => !LinhaFixa(o)).Select(o => Celula(o, campo))
            .Where(v => v.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (valores.Count is > 1 and <= 15)
        {
            var sub = new WC.MenuItem { Header = "Só" };
            foreach (string v in valores.OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase))
            {
                string valor = v;
                sub.Items.Add(Item(valor, () => { _filtros[(lv, campo)] = "=" + valor; AplicarFiltros(lv); }));
            }
            menu.Items.Add(sub);
        }
        WC.MenuItem limpar = Item("Limpar filtro", () => { _filtros.Remove((lv, campo)); AplicarFiltros(lv); });
        limpar.IsEnabled = tem;
        menu.Items.Add(limpar);
        WC.MenuItem tudo = Item("Limpar filtros e ordem", () =>
        {
            foreach (var k in _filtros.Keys.Where(k => ReferenceEquals(k.Lista, lv)).ToList()) _filtros.Remove(k);
            _ordens.Remove(lv);
            AplicarFiltros(lv);
        });
        tudo.IsEnabled = _ordens.ContainsKey(lv) || _filtros.Keys.Any(k => ReferenceEquals(k.Lista, lv));
        menu.Items.Add(tudo);
        menu.Items.Add(new WC.Separator());
        menu.Items.Add(Item("Ordenar crescente", () => { _ordens[lv] = (campo, false); AplicarFiltros(lv); }));
        menu.Items.Add(Item("Ordenar decrescente", () => { _ordens[lv] = (campo, true); AplicarFiltros(lv); }));
        menu.IsOpen = true;
    }

    /// <summary>Aplica na lista os filtros e a ordem escolhidos nos cabecalhos ("=valor" = igual; senao, contem).</summary>
    private void AplicarFiltros(WC.ListView lv)
    {
        try
        {
            if (lv.ItemsSource != null && WD.CollectionViewSource.GetDefaultView(lv.ItemsSource) is WD.ListCollectionView v)
            {
                var fs = _filtros.Where(f => ReferenceEquals(f.Key.Lista, lv)).Select(f => (f.Key.Campo, Texto: f.Value)).ToList();
                bool Passa(object o)
                {
                    if (LinhaFixa(o)) return false;   // com filtro o Total (de tudo) confundiria; a soma das marcadas esta em Propriedades
                    foreach ((string campo, string texto) in fs)
                    {
                        string c = Celula(o, campo);
                        bool ok = texto.StartsWith('=') ? c.Equals(texto[1..], StringComparison.CurrentCultureIgnoreCase)
                            : c.Contains(texto, StringComparison.CurrentCultureIgnoreCase);
                        if (!ok) return false;
                    }
                    return true;
                }
                v.Filter = fs.Count == 0 ? null : Passa;
                v.CustomSort = _ordens.TryGetValue(lv, out var o) ? new OrdemDaColuna(o.Campo, o.Desc) : null;
            }
            if (!_cabecalhos.TryGetValue(lv, out List<WC.GridViewColumnHeader>? cabs)) return;
            foreach (WC.GridViewColumnHeader h in cabs)
            {
                (string titulo, string campo) = ((string, string))h.Tag;
                string t = titulo;
                if (_ordens.TryGetValue(lv, out var ord) && ord.Campo == campo) t += ord.Desc ? " ▼" : " ▲";
                if (_filtros.ContainsKey((lv, campo))) t += " ⌕";
                h.Content = t;
            }
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: filtro por coluna: " + ex.Message); }
    }

    // ------------------------------------------------------------------ propriedades do que esta marcado

    private sealed record LinhaProp(string Nome, string Valor);
    private readonly WC.ListView _lvProps = new();
    private readonly WC.Button _btProps = new(), _btCamadas = new();
    private SW.FrameworkElement _areaProps = null!, _divisorProps = null!;
    private WC.ColumnDefinition _colProps = null!;
    private bool _verProps = LerPreferencia("ver_propriedades") != "0", _propsCamadas;

    private SW.FrameworkElement MontarPropriedades()
    {
        var gv = new WC.GridView();
        gv.Columns.Add(new WC.GridViewColumn { Header = "Propriedade", Width = 120, DisplayMemberBinding = new WD.Binding("Nome") });
        var colValor = new WC.GridViewColumn { Header = "Valor", Width = 120, DisplayMemberBinding = new WD.Binding("Valor") };
        gv.Columns.Add(colValor);
        _lvProps.View = gv;
        // a coluna Valor acompanha a largura do quadro: sem barra horizontal
        WC.ScrollViewer.SetHorizontalScrollBarVisibility(_lvProps, WC.ScrollBarVisibility.Disabled);
        _lvProps.SizeChanged += (_, _) => colValor.Width = Math.Max(60, _lvProps.ActualWidth - gv.Columns[0].ActualWidth - 30);
        _lvProps.Background = T.Pane; _lvProps.Foreground = T.Text; _lvProps.BorderBrush = T.Line;
        _lvProps.SelectionMode = WC.SelectionMode.Extended;
        void Copiar()
        {
            var linhas = (_lvProps.SelectedItems.Count > 0 ? _lvProps.SelectedItems.Cast<LinhaProp>() : _lvProps.Items.Cast<LinhaProp>()).ToList();
            if (linhas.Count == 0) return;
            try { SW.Clipboard.SetText(string.Join("\r\n", linhas.Select(l => l.Nome + "\t" + l.Valor))); Status("Propriedades copiadas."); }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: copiar propriedades: " + ex.Message); }
        }
        _lvProps.KeyDown += (_, e) => { if (e.Key == WI.Key.C && WI.Keyboard.Modifiers == WI.ModifierKeys.Control) { Copiar(); e.Handled = true; } };
        _lvProps.ContextMenu = new WC.ContextMenu();
        _lvProps.ContextMenu.Items.Add(Item("Copiar", Copiar));
        var abas = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 0, 0, 3) };
        void Aba(WC.Button b, string texto, string dica, bool camadas)
        {
            b.Content = texto; b.ToolTip = dica; b.Padding = new SW.Thickness(8, 2, 8, 2); b.Margin = new SW.Thickness(0, 0, 2, 0); b.MinHeight = 22;
            b.Click += (_, _) => { _propsCamadas = camadas; MostrarPropriedades(); };
            abas.Children.Add(b);
        }
        Aba(_btProps, "Propriedades", "Dados do que está marcado na lista. Ctrl+C copia.", false);
        Aba(_btCamadas, "Camadas", "Camadas, áreas e volumes dos trechos marcados. Ctrl+C copia.", true);
        var painel = new WC.DockPanel { Margin = new SW.Thickness(0) };
        WC.DockPanel.SetDock(abas, WC.Dock.Top);
        painel.Children.Add(abas);
        painel.Children.Add(_lvProps);
        return painel;
    }

    private void AplicarPropriedades()
    {
        if (_colProps == null) return;
        _areaProps.Visibility = _divisorProps.Visibility = _verProps ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _colProps.Width = _verProps ? new SW.GridLength(260) : new SW.GridLength(0);
        _colProps.MinWidth = _verProps ? 140 : 0;
        if (_verProps) MostrarPropriedades();
    }

    private void MostrarPropriedades()
    {
        if (!_verProps || _colProps == null) return;
        _btProps.FontWeight = _propsCamadas ? SW.FontWeights.Normal : SW.FontWeights.Bold;
        _btCamadas.FontWeight = _propsCamadas ? SW.FontWeights.Bold : SW.FontWeights.Normal;
        var r = new List<LinhaProp>();
        try
        {
            if (_propsCamadas) PropriedadesDeCamadas(r); else PropriedadesDaSelecao(r);
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: propriedades: " + ex.Message); }
        _lvProps.ItemsSource = r;
    }

    private void PropriedadesDaSelecao(List<LinhaProp> r)
    {
        if (_s == null || !_listas.TryGetValue(_categoria, out WC.ListView? lv)) return;
        if (_categoria == Planilha && _lvNota.SelectedItems.Count == 0 && _lvQuant.SelectedItems.Count > 0) lv = _lvQuant;
        var linhas = lv.SelectedItems.Cast<object>().Where(o => !LinhaFixa(o)).ToList();
        if (linhas.Count == 0 || !_cabecalhos.TryGetValue(lv, out List<WC.GridViewColumnHeader>? cabs)) return;
        var colunas = cabs.Select(h => ((string Titulo, string Campo))h.Tag).ToList();
        if (linhas.Count == 1)
        {
            foreach ((string titulo, string campo) in colunas)
            {
                string v = Celula(linhas[0], campo);
                if (v.Length > 0) r.Add(new LinhaProp(titulo, v));
            }
            PavTrecho? t = linhas[0] switch { LinhaTrecho l => l.Trecho, LinhaNota l => l.Trecho, _ => null };
            if (t != null)
            {
                PavSolucao? sol = _s.Dados.Solucao(t.Solucao);
                r.Add(new LinhaProp("Perímetro (m)", N(t.Perimetro, "#,##0.00")));
                if (t.Fim - t.Inicio > 1e-6) r.Add(new LinhaProp("Largura média (m)", N(t.Area / (t.Fim - t.Inicio), "0.00")));
                if (sol != null)
                {
                    if (sol.Descricao.Length > 0) r.Add(new LinhaProp("Descrição", sol.Descricao));
                    r.Add(new LinhaProp("Layer", PavimentoHatch.LayerDe(_s.Dados.Config, sol)));
                    r.Add(new LinhaProp("Hatch pattern", sol.Padrao));
                    string cam = PavCamada.Resumo(sol.Camadas);
                    if (cam.Length > 0) r.Add(new LinhaProp("Camadas (cm)", cam));
                }
                JuntasDosTrechos(new[] { t }, r);
            }
            return;
        }
        r.Add(new LinhaProp("Linhas marcadas", linhas.Count.ToString(Br)));
        // colunas de texto com poucos valores: lista; colunas de extensao, area e volume: soma
        foreach ((string titulo, string campo) in colunas)
        {
            if (campo is "Extensao" or "Area" or "Volume" or "Comprimento")
            {
                double soma = 0; bool tem = false;
                foreach (object o in linhas)
                {
                    // trechos: soma os valores exatos, nao os arredondados das celulas
                    PavTrecho? t = o switch { LinhaTrecho l => l.Trecho, LinhaNota l => l.Trecho, _ => null };
                    if (t != null && campo is "Area" or "Extensao") { soma += campo == "Area" ? t!.Area : t!.Fim - t.Inicio; tem = true; }
                    else if (double.TryParse(Celula(o, campo), NumberStyles.Number, Br, out double v)) { soma += v; tem = true; }
                }
                if (tem) r.Add(new LinhaProp(titulo, N(soma, "#,##0.00")));
            }
            else if (campo is "Solucao" or "Alvo" or "Faixa" or "Limite" or "Tipo")
            {
                var vs = linhas.Select(o => Celula(o, campo)).Where(v => v.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
                if (vs.Count > 0) r.Add(new LinhaProp(titulo, vs.Count <= 8 ? string.Join(", ", vs) : vs.Count.ToString(Br) + " diferentes"));
            }
        }
    }

    private void PropriedadesDeCamadas(List<LinhaProp> r)
    {
        if (_s == null) return;
        List<PavTrecho> ts = _categoria == Solucoes && SolucaoMarcada() is { } sm ? TrechosDa(sm.Nome)
            : _categoria is Trechos or Planilha ? TrechosDaSelecao() : new List<PavTrecho>();
        if (ts.Count == 0) return;
        r.Add(new LinhaProp("Trechos", ts.Count.ToString(Br)));
        r.Add(new LinhaProp("Área (m²)", N(ts.Sum(t => t.Area), "#,##0.00")));
        foreach (var g in ts.GroupBy(t => t.Solucao, StringComparer.CurrentCultureIgnoreCase))
        {
            PavSolucao? sol = _s.Dados.Solucao(g.Key);
            double area = g.Sum(t => t.Area);
            r.Add(new LinhaProp("Solução " + g.Key, N(area, "#,##0.00") + " m²"));
            foreach (PavCamada c in sol?.Camadas ?? new List<PavCamada>())
                r.Add(new LinhaProp("  " + c.Material, c.Espessura > 0
                    ? N(c.Espessura, "0.##") + " cm = " + N(area * c.Espessura / 100.0, "#,##0.00") + " m³"
                    : N(area, "#,##0.00") + " m²"));
        }
        JuntasDosTrechos(ts, r);
    }

    /// <summary>Pavimento rigido (solucao com Placa): numero de placas e comprimento das juntas por tipo, dos trechos dados.</summary>
    private void JuntasDosTrechos(IReadOnlyCollection<PavTrecho> ts, List<LinhaProp> r)
    {
        if (_s == null) return;
        int placas = 0; double comp = 0; int n = 0;
        var porTipo = new SortedDictionary<string, double>(StringComparer.Ordinal);
        foreach (PavTrecho t in ts)
        {
            if ((_s.Dados.Solucao(t.Solucao)?.PlacaM ?? 0) < 0.1) continue;
            PlacasPed? pl = _s.PlacasDoTrecho(t, _s.RegiaoEmCache(t));
            if (pl == null || pl.Placas <= 0) continue;
            n++; placas += pl.Placas; comp = pl.ComprimentoEixo;
            foreach (JuntaPed j in pl.Juntas)
            {
                double d = Math.Sqrt((j.B.X - j.A.X) * (j.B.X - j.A.X) + (j.B.Y - j.A.Y) * (j.B.Y - j.A.Y));
                porTipo[j.Tipo] = porTipo.TryGetValue(j.Tipo, out double v) ? v + d : d;
            }
        }
        if (n == 0) return;
        r.Add(new LinhaProp("Placas", n == 1 ? $"{placas} de {N(comp, "0.00")} m" : placas.ToString(Br)));
        foreach ((string tipo, double m) in porTipo)
            r.Add(new LinhaProp(tipo switch
            {
                PlacasPed.Transversal => "Junta II, transversal serrada (m)",
                PlacasPed.Longitudinal => "Junta IV, longitudinal de construção (m)",
                PlacasPed.Construcao => "Junta V, transversal de construção (m)",
                _ => "Junta " + tipo + " (m)",
            }, N(m, "#,##0.00")));
    }

    /// <summary>Caixa de marcar por linha (marcada = entra na acao). No cabecalho, marca ou desmarca todas.</summary>
    private static WC.GridViewColumn ColunaMarcar(WC.ListView lv)
    {
        var f = new SW.FrameworkElementFactory(typeof(WC.CheckBox));
        f.SetBinding(WC.Primitives.ToggleButton.IsCheckedProperty, new WD.Binding("IsSelected")
        {
            RelativeSource = new WD.RelativeSource(WD.RelativeSourceMode.FindAncestor, typeof(WC.ListViewItem), 1), Mode = WD.BindingMode.TwoWay,
        });
        f.SetValue(SW.UIElement.FocusableProperty, false);
        f.SetValue(SW.FrameworkElement.HorizontalAlignmentProperty, SW.HorizontalAlignment.Center);
        f.SetValue(SW.FrameworkElement.VerticalAlignmentProperty, SW.VerticalAlignment.Center);
        var todas = new WC.CheckBox { ToolTip = "Marca ou desmarca todas as linhas.", Focusable = false, VerticalAlignment = SW.VerticalAlignment.Center };
        todas.Click += (_, _) => { if (todas.IsChecked == true) lv.SelectAll(); else lv.UnselectAll(); };
        lv.SelectionChanged += (_, _) => todas.IsChecked = lv.Items.Count > 0 && lv.SelectedItems.Count == lv.Items.Count;
        return new WC.GridViewColumn { Header = todas, Width = 32, CellTemplate = new SW.DataTemplate { VisualTree = f } };
    }

    /// <summary>Duplo clique numa caixa de marcar (da linha ou do cabecalho) marca e desmarca: nao vale como duplo clique na linha.</summary>
    private static bool NaCaixa(WI.MouseButtonEventArgs e)
    {
        for (SW.DependencyObject? o = e.OriginalSource as SW.DependencyObject; o is WM.Visual; o = WM.VisualTreeHelper.GetParent(o))
            if (o is WC.CheckBox) return true;
        return false;
    }

    /// <summary>Coluna com o quadro da cor da solucao; na lista de solucoes o clique abre a janela de cor.</summary>
    private WC.GridViewColumn ColunaCor(bool clicavel)
    {
        var f = new SW.FrameworkElementFactory(typeof(System.Windows.Shapes.Rectangle));
        f.SetBinding(System.Windows.Shapes.Shape.FillProperty, new WD.Binding("Pincel"));
        f.SetValue(SW.FrameworkElement.WidthProperty, 13.0);
        f.SetValue(SW.FrameworkElement.HeightProperty, 13.0);
        f.SetValue(SW.FrameworkElement.HorizontalAlignmentProperty, SW.HorizontalAlignment.Center);
        f.SetValue(System.Windows.Shapes.Shape.StrokeProperty, T.Line);
        if (clicavel)
        {
            f.SetValue(SW.FrameworkElement.CursorProperty, WI.Cursors.Hand);
            f.SetValue(SW.FrameworkElement.ToolTipProperty, "Color do layer da solução: Index Color ou True Color.");
            f.AddHandler(SW.UIElement.MouseLeftButtonUpEvent, new WI.MouseButtonEventHandler((o, _) =>
            {
                if (o is SW.FrameworkElement { DataContext: LinhaSolucao l }) EscolherCor(l.Sol);
            }));
        }
        return new WC.GridViewColumn { Header = "", Width = 26, CellTemplate = new SW.DataTemplate { VisualTree = f } };
    }

    private void Lista(string categoria, WC.ListView lv, bool varios, Func<List<object>> menu, params WC.GridViewColumn[] colunas)
        => Lista(categoria, lv, varios, true, menu, colunas);

    /// <summary><paramref name="principal"/> = a lista da categoria (a que guarda a selecao e aparece sozinha na area das listas).</summary>
    private void Lista(string categoria, WC.ListView lv, bool varios, bool principal, Func<List<object>> menu, params WC.GridViewColumn[] colunas)
    {
        var gv = new WC.GridView();
        if (varios) gv.Columns.Add(ColunaMarcar(lv));
        foreach (WC.GridViewColumn c in colunas) gv.Columns.Add(c);
        lv.View = gv;
        LigarCabecalhos(lv, gv);
        lv.Background = T.Pane; lv.Foreground = T.Text; lv.BorderBrush = T.Line;
        lv.SelectionMode = varios ? WC.SelectionMode.Extended : WC.SelectionMode.Single;
        lv.SelectionChanged += (_, _) => { if (!_carregando && _categoria == categoria) AoMudarSelecao(); };
        lv.MouseLeave += (_, _) => Realcar(Array.Empty<string>(), noVisor: true);
        lv.ContextMenu = new WC.ContextMenu();
        lv.ContextMenuOpening += (_, e) =>
        {
            List<object> itens = menu();
            if (itens.Count == 0) { e.Handled = true; return; }
            lv.ContextMenu.Items.Clear();
            foreach (object i in itens) lv.ContextMenu.Items.Add(i);
        };
        if (!principal) return;
        _listas[categoria] = lv;
        _vistas[categoria] = lv;
    }

    private void MontarListas()
    {
        Lista(Trechos, _lvTrechos, true, MenuTrechos, ColunaCor(false), Coluna("Nº", "Id", 40, true), Coluna("Solução", "Solucao", 100),
            Coluna("Faixa / área", "Alvo", 90), Coluna("Estaca inicial", "Inicio", 95, true), Coluna("Estaca final", "Fim", 95, true),
            Coluna("Extensão (m)", "Extensao", 95, true), Coluna("Área (m²)", "Area", 90, true), Coluna("Limite", "Limite", 110));
        _lvTrechos.MouseDoubleClick += (_, e) => { if (!NaCaixa(e)) ZoomMarcados(); };
        _lvTrechos.KeyDown += (_, e) =>
        {
            if (e.Key == WI.Key.Delete) { ApagarTrechos(TrechosMarcados()); e.Handled = true; }
            else if (e.Key is WI.Key.F2 or WI.Key.Enter) { EditarTrechoMarcado(); e.Handled = true; }
        };

        Lista(Faixas, _lvFaixas, true, MenuFaixas, Coluna("Tipo", "Tipo", 60), Coluna("Nº", "Nome", 50), Coluna("Estaca inicial", "Inicio", 95, true),
            Coluna("Estaca final", "Fim", 95, true), Coluna("Largura média (m)", "Largura", 120, true), Coluna("Área (m²)", "Area", 90, true),
            Coluna("Trechos", "Trechos", 70, true), Coluna("Unida à faixa", "Unida", 100, true));
        _lvFaixas.MouseDoubleClick += (_, e) => { if (!NaCaixa(e)) ZoomMarcados(); };

        Lista(Solucoes, _lvSolucoes, false, MenuSolucoes, ColunaCor(true), Coluna("Solução", "Nome", 100), Coluna("Descrição", "Descricao", 330),
            Coluna("Camadas (cm)", "Camadas", 230), Coluna("Color", "Cor", 85), Coluna("Lineweight", "Espessura", 80), Coluna("Hatch pattern", "Padrao", 95),
            Coluna("Trechos", "Trechos", 65, true), Coluna("Área (m²)", "Area", 90, true), Coluna("Layer", "Layer", 130));
        _lvSolucoes.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is System.Windows.Shapes.Rectangle) return;
            EditarSolucao(SolucaoMarcada());
        };
        _lvSolucoes.KeyDown += (_, e) => { if (e.Key is WI.Key.F2 or WI.Key.Enter) { EditarSolucao(SolucaoMarcada()); e.Handled = true; } };

        Lista(Pendencias, _lvPend, false, MenuPendencias, Coluna("Tipo", "Tipo", 70), Coluna("Estaca inicial", "Inicio", 95, true),
            Coluna("Estaca final", "Fim", 95, true), Coluna("Vão (m)", "Comprimento", 75, true), Coluna("Descrição", "Texto", 420));
        _lvPend.MouseDoubleClick += (_, _) => ZoomMarcados();

        // Planilha: a nota de servico a esquerda e as quantidades por camada a direita
        Lista(Planilha, _lvNota, true, MenuNota, ColunaCor(false), Coluna("Faixa", "Faixa", 50), Coluna("Estaca inicial", "Inicio", 90, true),
            Coluna("Estaca final", "Fim", 90, true), Coluna("Extensão (m)", "Extensao", 90, true), Coluna("Solução", "Solucao", 90),
            Coluna("Área (m²)", "Area", 85, true), Coluna("Largura média (m)", "Largura", 115, true), Coluna("Limite", "Limite", 95),
            Coluna("Início (m)", "InicioM", 80, true), Coluna("Fim (m)", "FimM", 80, true), Coluna("Descrição da solução", "Descricao", 330));
        _lvNota.MouseDoubleClick += (_, e) => { if (!NaCaixa(e)) ZoomMarcados(); };
        _lvNota.KeyDown += (_, e) =>
        {
            if (e.Key is WI.Key.F2 or WI.Key.Enter) { EditarTrechoMarcado(); e.Handled = true; }
            else if (e.Key == WI.Key.C && WI.Keyboard.Modifiers == WI.ModifierKeys.Control) { CopiarPlanilha(); e.Handled = true; }
        };
        Lista(Planilha, _lvQuant, false, false, MenuQuantidades, ColunaCor(false), Coluna("Solução", "Solucao", 80), Coluna("Camada", "Camada", 150),
            Coluna("Espessura (cm)", "Espessura", 95, true), Coluna("Área (m²)", "Area", 85, true), Coluna("Volume (m³)", "Volume", 90, true));
        _lvQuant.MouseDoubleClick += (_, _) => EditarCamadasDaMarcada();
        _lvQuant.KeyDown += (_, e) =>
        {
            if (e.Key is WI.Key.F2 or WI.Key.Enter) { EditarCamadasDaMarcada(); e.Handled = true; }
            else if (e.Key == WI.Key.C && WI.Keyboard.Modifiers == WI.ModifierKeys.Control) { CopiarPlanilha(); e.Handled = true; }
        };
        // marcar numa tabela desmarca a outra: o realce no visor e o Zoom valem para a ultima marcada
        _lvNota.SelectionChanged += (_, e) => { if (!_carregando && e.AddedItems.Count > 0 && _lvQuant.SelectedItem != null) _lvQuant.SelectedItem = null; };
        _lvQuant.SelectionChanged += (_, e) => { if (!_carregando && e.AddedItems.Count > 0 && _lvNota.SelectedItems.Count > 0) _lvNota.SelectedItems.Clear(); };
        var planilha = new WC.Grid();
        planilha.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(3, SW.GridUnitType.Star), MinWidth = 160 });
        planilha.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        planilha.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(2, SW.GridUnitType.Star), MinWidth = 120 });
        planilha.Children.Add(_lvNota);
        var divisor = new WC.GridSplitter
        {
            Width = 5, HorizontalAlignment = SW.HorizontalAlignment.Center, VerticalAlignment = SW.VerticalAlignment.Stretch, Background = T.Back,
            ResizeDirection = WC.GridResizeDirection.Columns, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext,
        };
        WC.Grid.SetColumn(divisor, 1);
        planilha.Children.Add(divisor);
        WC.Grid.SetColumn(_lvQuant, 2);
        planilha.Children.Add(_lvQuant);
        _vistas[Planilha] = planilha;
    }

    private void Abrir(string categoria)
    {
        if (categoria == Config)
        {
            // janela propria, depois que o comando ou o clique que pediu terminar
            Dispatcher.BeginInvoke(new Action(() => { if (_instance == this) EditarConfig(); }), SW.Threading.DispatcherPriority.Background);
            return;
        }
        if (!_avisoDeEstado) Status("");
        if (!_barras.ContainsKey(categoria)) categoria = Trechos;
        _categoria = categoria;
        foreach (var (k, v) in _barras) v.Visibility = k == categoria ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        foreach (var (k, v) in _vistas) v.Visibility = k == categoria ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _proximo.Visibility = categoria is Pendencias or Planilha ? SW.Visibility.Collapsed : SW.Visibility.Visible;
        foreach (var (k, b) in _abas)
        {
            b.Background = k == categoria ? T.Selected : T.Hover;
            b.FontWeight = k == categoria ? SW.FontWeights.Bold : SW.FontWeights.Normal;
        }
        VisorTipo[] prioridade = categoria switch
        {
            Faixas => new[] { VisorTipo.Area, VisorTipo.Faixa, VisorTipo.Pendencia, VisorTipo.Trecho },
            Pendencias => new[] { VisorTipo.Pendencia, VisorTipo.Trecho, VisorTipo.Area, VisorTipo.Faixa },
            _ => new[] { VisorTipo.Trecho, VisorTipo.Area, VisorTipo.Faixa, VisorTipo.Pendencia },
        };
        foreach (PavimentoVisor v in Visores) v.Prioridade = prioridade;
        if (!_carregando) AoMudarSelecao(mostrar: false);
    }

    // ------------------------------------------------------------------ dados

    /// <summary>Barra de status: so o resultado da ultima acao ou o que falta para trabalhar; vazia, nao ocupa espaco.</summary>
    private void Status(string texto) => Status(texto, false);

    private bool _avisoDeEstado;

    private void Status(string texto, bool estado)
    {
        _avisoDeEstado = estado;
        _status.Text = texto;
        _status.Visibility = texto.Length > 0 ? SW.Visibility.Visible : SW.Visibility.Collapsed;
    }

    private static string N(double v, string formato) => v.ToString(formato, Br);

    private WM.Brush PincelDe(PavSolucao? x)
    {
        if (x == null) return T.Muted;
        var (r, g, b) = PavCor.Rgb(x);
        return ToolTheme.Brush(r, g, b);
    }

    private static WM.Color CorDe(PavSolucao? x)
    {
        if (x == null) return WM.Color.FromRgb(160, 160, 160);
        var (r, g, b) = PavCor.Rgb(x);
        return WM.Color.FromRgb(r, g, b);
    }

    private static List<string> Marcadas(WC.ListView lv) => lv.SelectedItems.Cast<ILinha>().Select(l => l.Chave).ToList();

    private void Remarcar(WC.ListView lv, ICollection<string> chaves)
    {
        if (chaves.Count == 0) return;
        var linhas = lv.Items.Cast<ILinha>().Where(l => chaves.Contains(l.Chave)).ToList();
        if (linhas.Count == 0) return;
        if (lv.SelectionMode == WC.SelectionMode.Single) lv.SelectedItem = linhas[0];
        else foreach (ILinha l in linhas) lv.SelectedItems.Add(l);
    }

    private void Recarregar()
    {
        _carregando = true;
        try
        {
            using var tempo = PluginLog.Medir(Modulo, "Painel: reler listas e visor");
            _doc = AcApp.DocumentManager.MdiActiveDocument;
            if (_doc == null)
            {
                _s = null; Title = Nome;
                foreach (WC.ListView lv in _listas.Values) lv.ItemsSource = null;
                _lvQuant.ItemsSource = null;
                _porChave = new();
                foreach (PavimentoVisor v in Visores) v.Definir(null, new(), new(), null);
                Status("Nenhum desenho aberto.", true);
                return;
            }
            Title = Nome + " - " + System.IO.Path.GetFileName(_doc.Name);
            _s = PavSessao.De(_doc);
            PavSessao s = _s;
            PavDados d = s.Dados;
            ModeloPavimento? m = s.Modelo;
            var marcadas = _listas.ToDictionary(p => p.Key, p => Marcadas(p.Value));

            // desenho gravado por versao anterior aberto com o painel ja na tela: hachuras passam a ByLayer (uma vez)
            if (d.Versao < 2)
                try { using (_doc.LockDocument()) PavimentoCommands.PorLayer(_doc, s); }
                catch (System.Exception ex) { PluginLog.Diag(Modulo, "Painel: hachuras ByLayer: " + ex.Message); }

            // a cor da solucao e a do layer dela: acompanha o que foi mudado no Layer Properties
            try { using (_doc.LockDocument()) PavimentoHatch.LerCoresDosLayers(_doc.Database, d); }
            catch (System.Exception ex) { PluginLog.Diag(Modulo, "Painel: cor dos layers: " + ex.Message); }

            // solucao / limite do proximo trecho
            string atual = d.Solucao(s.SolucaoAtual)?.Nome ?? d.Solucoes.FirstOrDefault()?.Nome ?? "";
            s.SolucaoAtual = atual;
            _cbSolucao.Items.Clear();
            foreach (PavSolucao x in d.Solucoes) _cbSolucao.Items.Add(x.Nome);
            _cbSolucao.SelectedItem = atual.Length > 0 ? atual : null;
            _cbLimite.SelectedIndex = s.ModoAtual == PavTrecho.Fatia ? 1 : 0;

            // faixas, areas e pendencias do visor so mudam com o modelo: aproveita os objetos (e a geometria ja montada)
            if (!ReferenceEquals(m, _modeloBase)) { _modeloBase = m; _itensBase = m == null ? new() : VisorItens.Base(m); }
            var itens = new List<VisorItem>(_itensBase);

            // faixas e areas
            var linhasFaixa = new List<LinhaFaixa>();
            if (m != null)
            {
                foreach (int n in m.NumerosDeFaixa)
                {
                    var ts = m.Faixas.Where(t => t.Numero == n).ToList();
                    double de = ts.Min(t => t.De), ate = ts.Max(t => t.Ate), comp = ts.Sum(t => t.Ate - t.De), area = ts.Sum(t => t.Area.Area);
                    int nt = d.Trechos.Count(t => !t.DeArea && t.Faixa == n);
                    linhasFaixa.Add(new LinhaFaixa(VisorItens.ChaveFaixa(n), n, null, "Faixa", n.ToString(Br), Estaca.Texto(de), Estaca.Texto(ate),
                        N(area / Math.Max(1e-6, comp), "0.00"), N(area, "#,##0.0"), nt > 0 ? nt.ToString(Br) : "", ""));
                }
                foreach (AreaAParte a in m.Areas)
                {
                    int nt = d.Trechos.Count(t => t.DeArea && t.AreaCodigo == a.Codigo);
                    linhasFaixa.Add(new LinhaFaixa(VisorItens.ChaveArea(a), 0, a, "Área", a.Codigo, Estaca.Texto(a.De), Estaca.Texto(a.Ate), "", N(a.Area.Area, "#,##0.0"),
                        nt > 0 ? nt.ToString(Br) : "", a.UnidaAFaixa > 0 ? a.UnidaAFaixa.ToString(Br) : ""));
                }
            }
            _lvFaixas.ItemsSource = linhasFaixa;

            // trechos
            var ordenados = d.Trechos.OrderBy(t => t.DeArea ? 999 : t.Faixa).ThenBy(t => t.Inicio).ToList();
            _lvTrechos.ItemsSource = ordenados
                .Select(t => new LinhaTrecho(VisorItens.ChaveTrecho(t), t, PincelDe(d.Solucao(t.Solucao)), t.Id.ToString(Br), t.Solucao, t.AlvoTexto,
                    Estaca.Texto(t.Inicio), Estaca.Texto(t.Fim), N(t.Fim - t.Inicio, "0.00"), N(t.Area, "#,##0.0"),
                    t.Modo == PavTrecho.Fatia ? "Alargamento" : "Faixa inteira"))
                .ToList();
            if (m != null)
                foreach (PavTrecho t in ordenados)
                {
                    Regiao? r = s.RegiaoEmCache(t);
                    if (r != null && !r.Vazia) itens.Add(VisorItens.Trecho(t, r, CorDe(d.Solucao(t.Solucao)), d.Solucao(t.Solucao)?.Padrao ?? "SOLID"));
                }

            // solucoes
            _lvSolucoes.ItemsSource = d.Solucoes.Select(x =>
            {
                var ts = TrechosDa(x.Nome);
                return new LinhaSolucao("S" + x.Nome, x, PincelDe(x), x.Nome, x.Descricao, x.CorTexto, x.Padrao, ts.Count > 0 ? ts.Count.ToString(Br) : "",
                    ts.Count > 0 ? N(ts.Sum(t => t.Area), "#,##0.0") : "", PavimentoHatch.LayerDe(d.Config, x), x.EspessuraTexto, PavCamada.Resumo(x.Camadas));
            }).ToList();

            // planilha: nota de servico e quantidades por camada (os mesmos numeros que vao para o Excel)
            NotaServico nota = MontarNota(s);
            var porId = d.Trechos.ToDictionary(t => t.Id);
            var linhasNota = nota.Linhas.Select(l =>
            {
                PavTrecho t = porId[l.Trecho.Id];
                return new LinhaNota(VisorItens.ChaveTrecho(t), t, PincelDe(d.Solucao(t.Solucao)), l.Alvo, NotaServico.Estaca(l.Trecho.Inicio), NotaServico.Estaca(l.Trecho.Fim),
                    N(l.Extensao, "0.00"), t.Solucao, N(l.Trecho.Area, "#,##0.00"), N(l.Largura, "0.00"), l.Trecho.Limite, N(l.Trecho.Inicio, "0.00"), N(l.Trecho.Fim, "0.00"), l.Descricao);
            }).ToList();
            if (linhasNota.Count > 0)
                linhasNota.Add(new LinhaNota("", null, WM.Brushes.Transparent, "Total", "", "", N(nota.Extensao, "#,##0.00"), "", N(nota.Area, "#,##0.00"), "", "", "", "", ""));
            _lvNota.ItemsSource = linhasNota;
            var linhasQuant = nota.Quantidades.Select(q =>
            {
                PavSolucao? x = d.Solucao(q.Solucao);
                return new LinhaQuant("Q" + q.Solucao + "|" + q.Material, x, new List<string> { q.Solucao }, PincelDe(x), q.Solucao, q.Material,
                    q.Espessura > 0 ? N(q.Espessura, "0.##") : "", N(q.Area, "#,##0.00"), q.Espessura > 0 ? N(q.Volume, "#,##0.00") : "");
            }).ToList();
            foreach (NotaQuantidade q in nota.Materiais)
                linhasQuant.Add(new LinhaQuant("M" + q.Material, null,
                    nota.Solucoes.Where(x => x.Camadas.Any(c => NotaServico.Mesma(c.Material, q.Material))).Select(x => x.Nome).ToList(),
                    WM.Brushes.Transparent, "Total", q.Material, "", N(q.Area, "#,##0.00"), q.Volume > 0 ? N(q.Volume, "#,##0.00") : ""));
            _lvQuant.ItemsSource = linhasQuant;

            // pendencias
            _lvPend.ItemsSource = m == null ? null : m.Pendencias.Select((p, i) => new LinhaPend(VisorItens.ChavePendencia(i), p, VisorItens.TipoDe(p),
                Estaca.Texto(p.De), Estaca.Texto(p.Ate), N(p.Ate - p.De, "0.0"), p.Texto))
                // trechos de Largura cheia que se cruzam (vale o mais recente)
                .Concat(_s!.ConflitosDeLarguraCheia().Select((p, i) => new LinhaPend("PC" + i.ToString(CultureInfo.InvariantCulture), p, "Trecho",
                    Estaca.Texto(p.De), Estaca.Texto(p.Ate), N(p.Ate - p.De, "0.0"), p.Texto))).ToList();

            _porChave = new();
            foreach (VisorItem it in itens) _porChave[it.Chave] = it;
            var legenda = d.Solucoes.Select(x =>
            {
                var ts = TrechosDa(x.Nome);
                return new VisorLegenda(x.Nome, x.Descricao, CorDe(x), ts.Sum(t => t.Area), ts.Count, x.Padrao);
            }).ToList();
            foreach (PavimentoVisor v in Visores)
            {
                v.SolucaoAtual = atual;
                v.Definir(m, itens, legenda, s.Leitura?.Entrada.Existente);
            }

            // selecao: a que veio do desenho (C3DPAVSELECIONAR) ou a que estava marcada
            if (_pendente is var (cat, chaves) && _listas.ContainsKey(cat))
            {
                _pendente = null;
                _pendenteMostrar = true;
                marcadas[cat] = chaves;
                if (_categoria != cat) Abrir(cat);
            }
            foreach (WC.ListView lv in new[] { _lvTrechos, _lvFaixas, _lvSolucoes, _lvPend, _lvNota, _lvQuant }) AplicarFiltros(lv);
            foreach (var (k, lv) in _listas) Remarcar(lv, marcadas[k]);

            if (!s.Configurado) Status("Alignment e Corridor (ou Bordo do pavimento) não definidos: Configuração.", true);
            else if (m == null) Status("Geometria não lida: Faixas > Ler Corridor e XREFs.", true);
            else if (_avisoDeEstado) Status("");
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Painel: falha ao recarregar", ex);
            Status("Falha ao ler os dados do desenho. Log: Ctrl+Shift+L.");
        }
        finally { _carregando = false; }
        AoMudarSelecao(mostrar: _pendenteMostrar);
        _pendenteMostrar = false;
    }

    private bool _pendenteMostrar;
    private ModeloPavimento? _modeloBase;
    private List<VisorItem> _itensBase = new();

    private List<PavTrecho> TrechosDa(string solucao)
        => _s == null ? new() : _s.Dados.Trechos.Where(t => t.Solucao.Equals(solucao, StringComparison.CurrentCultureIgnoreCase)).ToList();

    // ------------------------------------------------------------------ selecao e highlight

    /// <summary>Chaves do visor que uma linha da lista representa (a solucao representa os trechos dela).</summary>
    private IEnumerable<string> ChavesDe(object? linha) => linha switch
    {
        LinhaSolucao l => TrechosDa(l.Sol.Nome).Select(VisorItens.ChaveTrecho),
        LinhaQuant l => l.Solucoes.SelectMany(TrechosDa).Select(VisorItens.ChaveTrecho),
        LinhaNota { Trecho: null } => Array.Empty<string>(),
        ILinha l => new[] { l.Chave },
        _ => Array.Empty<string>(),
    };

    private List<string> ChavesMarcadas()
    {
        if (!_listas.TryGetValue(_categoria, out WC.ListView? lv)) return new();
        IEnumerable<object> linhas = lv.SelectedItems.Cast<object>();
        if (_categoria == Planilha) linhas = linhas.Concat(_lvQuant.SelectedItems.Cast<object>());
        return linhas.SelectMany(ChavesDe).Distinct().ToList();
    }

    private IEnumerable<(IReadOnlyList<Pt>, bool)> Contornos(IEnumerable<string> chaves)
    {
        foreach (string k in chaves)
            if (_porChave.TryGetValue(k, out VisorItem? it))
                foreach (List<Pt> anel in it.Aneis) yield return (anel, !it.Aberto);
    }

    private void AoMudarSelecao(bool mostrar = true)
    {
        List<string> chaves = ChavesMarcadas();
        foreach (PavimentoVisor v in Visores)
        {
            v.Selecionados.Clear();
            foreach (string k in chaves) v.Selecionados.Add(k);
            // clique num visor: ele fica como esta e o outro vai ate o objeto
            bool daqui = _doVisor && (_origem == null || ReferenceEquals(v, _origem));
            if (mostrar && !daqui && chaves.Count > 0) v.Mostrar(chaves);
            else v.InvalidateVisual();
        }
        PavimentoDestaque.Mostrar(PavimentoDestaque.Selecao, _doc, Contornos(chaves));
        MostrarPropriedades();
    }

    /// <summary>Highlight do que esta sob o cursor (linha da lista, objeto do visor ou solucao da legenda).</summary>
    private void Realcar(IReadOnlyCollection<string> chaves, bool noVisor)
    {
        // o realce vale nos dois visores (o objeto sob o cursor de um acende no outro)
        bool igual = true;
        foreach (PavimentoVisor v in Visores)
        {
            if (v.Realce.SetEquals(chaves)) continue;
            igual = false;
            v.Realce.Clear();
            foreach (string k in chaves) v.Realce.Add(k);
            v.AtualizarRealce();
        }
        if (igual && noVisor) return;
        _realcePendente = chaves.ToList();
        _relogioRealce.Stop();
        _relogioRealce.Start();
    }

    private void LinhaEntrou(object sender, WI.MouseEventArgs e)
    {
        if (sender is WC.ListViewItem { DataContext: { } linha }) Realcar(ChavesDe(linha).ToList(), noVisor: true);
    }

    private void LinhaSaiu(object sender, WI.MouseEventArgs e) => Realcar(Array.Empty<string>(), noVisor: true);

    private void AoClicarNoVisor(VisorItem? it, bool somar)
    {
        if (it == null)
        {
            if (_listas.TryGetValue(_categoria, out WC.ListView? atual)) atual.SelectedItem = null;
            return;
        }
        _doVisor = true;
        try
        {
            if (_categoria == Solucoes && it.Tipo == VisorTipo.Trecho)
            {
                _lvSolucoes.SelectedItem = _lvSolucoes.Items.Cast<LinhaSolucao>().FirstOrDefault(l => l.Nome.Equals(it.Solucao, StringComparison.CurrentCultureIgnoreCase));
                return;
            }
            string cat = it.Tipo switch { VisorTipo.Trecho => Trechos, VisorTipo.Pendencia => Pendencias, _ => Faixas };
            // na Planilha o clique num trecho marca a linha dele na nota, sem trocar de categoria
            if (_categoria == Planilha && it.Tipo == VisorTipo.Trecho) cat = Planilha;
            if (cat != _categoria) Abrir(cat);
            WC.ListView lv = _listas[cat];
            ILinha? linha = lv.Items.Cast<ILinha>().FirstOrDefault(l => l.Chave == it.Chave);
            if (linha == null) return;
            if (lv.SelectionMode == WC.SelectionMode.Single) lv.SelectedItem = linha;
            else if (somar)
            {
                if (lv.SelectedItems.Contains(linha)) lv.SelectedItems.Remove(linha); else lv.SelectedItems.Add(linha);
            }
            else { lv.SelectedItems.Clear(); lv.SelectedItems.Add(linha); }
            lv.ScrollIntoView(linha);
        }
        finally { _doVisor = false; }
    }

    /// <summary>Trechos marcados na lista de trechos; na Planilha, os das linhas marcadas na nota.</summary>
    private List<PavTrecho> TrechosMarcados() => _categoria == Planilha
        ? _lvNota.SelectedItems.Cast<LinhaNota>().Where(l => l.Trecho != null).Select(l => l.Trecho!).ToList()
        : _lvTrechos.SelectedItems.Cast<LinhaTrecho>().Select(l => l.Trecho).ToList();

    /// <summary>Planilha: trechos das linhas marcadas na nota, ou os das solucoes da linha marcada nas quantidades.</summary>
    private List<PavTrecho> TrechosDaSelecao()
    {
        List<PavTrecho> ts = TrechosMarcados();
        if (ts.Count == 0 && _lvQuant.SelectedItem is LinhaQuant q) ts = q.Solucoes.SelectMany(TrechosDa).ToList();
        return ts;
    }
    private PavSolucao? SolucaoMarcada() => (_lvSolucoes.SelectedItem as LinhaSolucao)?.Sol;

    // ------------------------------------------------------------------ menus

    private static WC.MenuItem Item(string texto, Action acao, bool forte = false, bool ligado = true)
    {
        var mi = new WC.MenuItem { Header = texto, IsEnabled = ligado };
        if (forte) mi.FontWeight = SW.FontWeights.Bold;
        mi.Click += (_, _) => acao();
        return mi;
    }

    private static WC.MenuItem Marca(string texto, bool marcada, Action acao)
    {
        var mi = new WC.MenuItem { Header = texto, IsChecked = marcada };
        mi.Click += (_, _) => acao();
        return mi;
    }

    private void AbrirMenu(List<object> itens, SW.UIElement alvo, WC.Primitives.PlacementMode onde)
    {
        if (itens.Count == 0) return;
        // com o Civil ativo (depois de um comando ou de um zoom) o menu abria e fechava em seguida: o painel fica ativo antes
        if (!IsActive) Activate();
        var menu = new WC.ContextMenu { PlacementTarget = alvo, Placement = onde };
        foreach (object i in itens) menu.Items.Add(i);
        menu.IsOpen = true;
    }

    private WC.MenuItem SubmenuSolucoes(string texto, string? marcada, Action<string> acao)
    {
        var sub = new WC.MenuItem { Header = texto };
        if (_s != null)
            foreach (PavSolucao x in _s.Dados.Solucoes)
            {
                string nome = x.Nome;
                sub.Items.Add(Marca(nome, marcada != null && nome.Equals(marcada, StringComparison.CurrentCultureIgnoreCase), () => acao(nome)));
            }
        return sub;
    }

    private List<object> MenuTrechos() => MenuTrechos(null);

    /// <summary>Menu dos trechos marcados na lista ou, com <paramref name="clicados"/>, dos trechos dados (botao direito no visor).</summary>
    private List<object> MenuTrechos(List<PavTrecho>? clicados)
    {
        List<PavTrecho> ts = clicados ?? TrechosMarcados();
        var r = new List<object>();
        if (ts.Count == 0) return r;
        string? sol = ts.Select(t => t.Solucao).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == 1 ? ts[0].Solucao : null;
        string? modo = ts.Select(t => t.Modo).Distinct().Count() == 1 ? ts[0].Modo : null;
        r.Add(Item("Zoom", clicados == null ? ZoomMarcados : () => ZoomChaves(ts.Select(VisorItens.ChaveTrecho).ToList()), forte: true));
        r.Add(Item("Selecionar hachuras", () => SelecionarNoDesenho(ts)));
        r.Add(new WC.Separator());
        r.Add(Item("Editar...", () => EditarTrecho(clicados == null ? null : ts[0]), ligado: ts.Count == 1));
        r.Add(SubmenuSolucoes("Solução", sol, nome => AlterarTrechos(ts, t => t.Solucao = nome)));
        var limite = new WC.MenuItem { Header = "Limite" };
        limite.Items.Add(Marca("Faixa inteira", modo == PavTrecho.Inteira, () => AlterarTrechos(ts, t => t.Modo = PavTrecho.Inteira)));
        limite.Items.Add(Marca("Alargamento", modo == PavTrecho.Fatia, () => AlterarTrechos(ts, t => t.Modo = PavTrecho.Fatia)));
        bool cheios = ts.Count > 0 && ts.All(t => t.LarguraCheia);
        var cheia = Marca("Largura cheia", cheios, () =>
        {
            var ids = ts.Select(t => t.Id).ToList();
            AlterarTrechos(ts, t => t.LarguraCheia = !cheios, (doc, s) => PavimentoEdicao.InformarNoLugar(doc, s, ids));
        });
        cheia.ToolTip = "O trecho fica com a largura inteira e interrompe os outros trechos no mesmo lugar (ex.: PED por cima da Implantação). U desfaz.";
        r.Add(limite);
        r.Add(cheia);
        r.Add(Item("Redesenhar hachura", () => AlterarTrechos(ts, _ => { })));
        r.Add(new WC.Separator());
        r.Add(Item("Apagar", () => ApagarTrechos(ts)));
        return r;
    }

    private List<object> MenuFaixas() => MenuFaixas(null);

    /// <summary>Menu da faixa ou area marcada na lista ou, com <paramref name="clicada"/>, da linha dada (botao direito no visor).</summary>
    private List<object> MenuFaixas(LinhaFaixa? clicada)
    {
        var r = new List<object>();
        if ((clicada ?? _lvFaixas.SelectedItem as LinhaFaixa) is not LinhaFaixa l || _s?.Modelo == null) return r;
        r.Add(Item("Zoom", clicada == null ? ZoomMarcados : () => ZoomChaves(new[] { l.Chave }), forte: true));
        r.Add(new WC.Separator());
        bool unida = l.AreaObj is { UnidaAFaixa: > 0 };
        r.Add(Item("Novo trecho", () => NovoTrecho(l), ligado: !unida));
        r.Add(SubmenuSolucoes("Novo trecho com", null, nome => { _cbSolucao.SelectedItem = nome; NovoTrecho(l); }));
        r.Add(new WC.Separator());
        if (l.AreaObj == null) { r.Add(Item("Numerar...", NumerarMarcada)); r.Add(Item("Juntar faixas...", () => Enviar(C3DCommands.Pavimento.Unir))); }
        else
        {
            AreaAParte a = l.AreaObj;
            var unir = new WC.MenuItem { Header = "Unir à faixa" };
            foreach (int n in _s.Modelo.NumerosDeFaixa.OrderBy(n => n == a.FaixaVizinha ? 0 : 1).ThenBy(n => n))
            {
                int num = n;
                unir.Items.Add(Marca(num.ToString(Br), a.UnidaAFaixa == num, () => Unir(a, num)));
            }
            r.Add(unir);
            r.Add(Item("Isolar", () => Unir(a, 0), ligado: unida));
        }
        return r;
    }

    private List<object> MenuSolucoes()
    {
        var r = new List<object>();
        if (SolucaoMarcada() is not PavSolucao x) return r;
        var ts = TrechosDa(x.Nome);
        r.Add(Item("Novo trecho", () => { _cbSolucao.SelectedItem = x.Nome; NovoTrecho(null); }, forte: true));
        r.Add(Item("Solução corrente", () => _cbSolucao.SelectedItem = x.Nome));
        r.Add(new WC.Separator());
        r.Add(Item("Editar...", () => EditarSolucao(x)));
        r.Add(Item("Camadas...", () => EditarCamadas(x)));
        r.Add(Item("Color...", () => EscolherCor(x)));
        string nome = x.Nome;
        var pesos = new WC.MenuItem { Header = "Lineweight" };
        foreach (int v in PavSolucao.Espessuras)
        {
            int peso = v;
            pesos.Items.Add(Marca(PavSolucao.TextoEspessura(v), v == x.Espessura,
                () => Acao((doc, s) => { if (s.Dados.Solucao(nome) is PavSolucao alvo) PavimentoCommands.TrocarEspessura(doc, s, alvo, peso); })));
        }
        r.Add(pesos);
        var padroes = new WC.MenuItem { Header = "Hatch pattern" };
        foreach (string p in PavimentoDialogos.Padroes)
        {
            string padrao = p;
            padroes.Items.Add(Marca(p, p.Equals(x.Padrao, StringComparison.OrdinalIgnoreCase),
                () => Acao((doc, s) => { if (s.Dados.Solucao(nome) is PavSolucao alvo) PavimentoCommands.TrocarPadrao(doc, s, alvo, padrao); })));
        }
        r.Add(padroes);
        r.Add(new WC.Separator());
        r.Add(Item("Zoom", ZoomMarcados, ligado: ts.Count > 0));
        r.Add(Item("Selecionar hachuras", () => SelecionarNoDesenho(ts), ligado: ts.Count > 0));
        r.Add(new WC.Separator());
        r.Add(Item("Remover", RemoverSolucao, ligado: ts.Count == 0));
        return r;
    }

    private List<object> ItensPlanilha() => new()
    {
        Item("Copiar", CopiarPlanilha),
        Item("Exportar para Excel...", ExportarExcel),
    };

    private List<object> MenuNota()
    {
        List<object> r = MenuTrechos();
        if (r.Count > 0)
        {
            r.Add(new WC.Separator());
            r.Add(Item("Camadas da solução...", EditarCamadasDaMarcada, ligado: SolucaoDaPlanilha() != null));
            r.Add(new WC.Separator());
        }
        if (_lvNota.Items.Count > 0) r.AddRange(ItensPlanilha());
        return r;
    }

    private List<object> MenuQuantidades()
    {
        var r = new List<object>();
        if (_lvQuant.SelectedItem is not LinhaQuant q) return r;
        List<PavTrecho> ts = q.Solucoes.SelectMany(TrechosDa).ToList();
        if (q.Sol != null) r.Add(Item("Camadas...", EditarCamadasDaMarcada, forte: true));
        r.Add(Item("Zoom", ZoomMarcados, forte: q.Sol == null, ligado: ts.Count > 0));
        r.Add(Item("Selecionar hachuras", () => SelecionarNoDesenho(ts), ligado: ts.Count > 0));
        r.Add(new WC.Separator());
        r.AddRange(ItensPlanilha());
        return r;
    }

    private List<object> MenuPendencias()
    {
        var r = new List<object>();
        if (_lvPend.SelectedItem is LinhaPend) r.Add(Item("Zoom", ZoomMarcados, forte: true));
        return r;
    }

    private List<object> MenuExibir()
    {
        var r = new List<object>();
        void Op(string texto, bool valor, Action<bool> por)
            => r.Add(Marca(texto, valor, () => { por(!valor); AplicarVistas(); }));
        void Todos(Action<PavimentoVisor> por) { foreach (PavimentoVisor x in Visores) por(x); }
        Op("Planta", _verPlanta, _ => AlternarVista(planta: true));
        Op("Diagrama linear", _verLinear, _ => AlternarVista(planta: false));
        r.Add(MenuGiro());
        r.Add(new WC.Separator());
        r.Add(Marca("Propriedades", _verProps, () => { _verProps = !_verProps; GravarPreferencia("ver_propriedades", _verProps ? "1" : "0"); AplicarPropriedades(); }));
        Op("Legenda", _verLegenda, v => _verLegenda = v);
        Op("Números das faixas", _visor.VerNumeros, v => Todos(x => x.VerNumeros = v));
        Op("Trechos", _visor.VerTrechos, v => Todos(x => x.VerTrechos = v));
        Op("Áreas", _visor.VerAreas, v => Todos(x => x.VerAreas = v));
        Op("Pendências", _visor.VerPendencias, v => Todos(x => x.VerPendencias = v));
        Op("Estaqueamento", _visor.VerEstacas, v => Todos(x => x.VerEstacas = v));
        Op("Bordo existente", _visor.VerExistente, v => Todos(x => x.VerExistente = v));
        var linhas = new WC.MenuItem { Header = "Linhas do diagrama" };
        foreach (object i in ItensLinhas("")) linhas.Items.Add(i);
        r.Add(linhas);
        var transparencia = new WC.MenuItem { Header = "Bordo existente: Transparency" };
        foreach (object i in ItensTransparencia()) transparencia.Items.Add(i);
        r.Add(transparencia);
        return r;
    }

    // ------------------------------------------------------------------ giro da planta (por desenho)

    private string ChaveGiro() => "giro:" + System.IO.Path.GetFileName(_doc?.Name ?? "").ToLowerInvariant();

    /// <summary>eixo (padrao), norte, civil ou a:graus (Girar... ou giro com o mouse).</summary>
    private string ModoGiro() => LerPreferencia(ChaveGiro()) is { Length: > 0 } m ? m : "eixo";

    private double GiroPara(string modo, PavimentoVisor v)
    {
        if (modo == "norte") return 0;
        if (modo == "civil") return GiroDaVistaDoCivil();
        if (modo.StartsWith("a:", StringComparison.Ordinal)
            && double.TryParse(modo[2..], NumberStyles.Float, CultureInfo.InvariantCulture, out double g)) return g;
        return v.GiroDoEixo();
    }

    /// <summary>
    /// Giro da vista corrente do Civil (View twist, DVIEW TWist ou PLAN num UCS girado): a direcao do desenho que esta para a
    /// direita na tela. Conferido na bancada: twist 30 graus = X da tela na direcao -30 graus do desenho.
    /// </summary>
    private double GiroDaVistaDoCivil()
    {
        try
        {
            if (_doc?.Editor is not Autodesk.AutoCAD.EditorInput.Editor ed) return 0;
            using Autodesk.AutoCAD.DatabaseServices.ViewTableRecord vista = ed.GetCurrentView();
            // DCS -> WCS e Rotation(-ViewTwist) em volta da direcao de vista: o X da tela e a direcao -twist do desenho
            return -vista.ViewTwist * 180 / Math.PI;
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Giro da vista do Civil não lido: " + ex.Message); return 0; }
    }

    private void AplicarGiro(string modo)
    {
        GravarPreferencia(ChaveGiro(), modo);
        _visor.Girar(GiroPara(modo, _visor), enquadrar: true);
    }

    private WC.MenuItem MenuGiro()
    {
        string modo = ModoGiro();
        var m = new WC.MenuItem { Header = "Giro da planta" };
        m.Items.Add(Marca("Alinhar ao eixo", modo == "eixo", () => AplicarGiro("eixo")));
        m.Items.Add(Marca("Norte para cima", modo == "norte", () => AplicarGiro("norte")));
        m.Items.Add(Marca("Seguir a vista do Civil", modo == "civil", () => AplicarGiro("civil")));
        m.Items.Add(Marca("Girar...", modo.StartsWith("a:", StringComparison.Ordinal), PedirGiro));
        m.ToolTip = "Alt + arrastar (ou Shift + arrastar com o botão do meio) gira a planta à mão; duplo clique do meio enquadra. Lembrado por desenho.";
        return m;
    }

    private void PedirGiro()
    {
        var d = new DialogoNativo("Girar a planta",
            "Ângulo, em graus, da direção do desenho que fica para a direita no visor, medido a partir do leste (X do desenho), anti-horário. 0 = norte para cima; 90 = o norte fica à esquerda.",
            "Girar", "Gira a planta do painel. Não muda o desenho.");
        var caixa = d.Dica(new WF.TextBox { Text = _visor.GiroGraus.ToString("0.##", Br), Width = 80 }, "Graus, de -360 a 360.");
        d.Adicionar(DialogoNativo.Campos((d.Rotulo("Ângulo (°)"), caixa)));
        double valor = 0;
        d.Validar = () =>
        {
            if (double.TryParse(caixa.Text.Replace('.', ','), NumberStyles.Float, Br, out valor) && Math.Abs(valor) <= 360) return true;
            d.Aviso("Ângulo: de -360 a 360.");
            return false;
        };
        if (AcApp.ShowModalDialog(d.Form) != WF.DialogResult.OK) return;
        AplicarGiro("a:" + valor.ToString("0.###", CultureInfo.InvariantCulture));
    }

    // Transparency do bordo existente na planta do visor (0 a 90, como no AutoCAD); lembrada entre aberturas do Civil
    private static int? _transparenciaExistente;
    private static bool? _temaClaro;

    private static string ArquivoDoVisor()
        => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Civil3D2026Plugin", "pavimento_visor.txt");

    private static string? LerPreferencia(string chave)
    {
        try
        {
            string arq = ArquivoDoVisor();
            if (System.IO.File.Exists(arq))
                foreach (string linha in System.IO.File.ReadAllLines(arq))
                    if (linha.StartsWith(chave + "=", StringComparison.OrdinalIgnoreCase)) return linha[(chave.Length + 1)..].Trim();
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Preferências do painel não lidas: " + ex.Message); }
        return null;
    }

    private static void GravarPreferencia(string chave, string valor)
    {
        try
        {
            string arq = ArquivoDoVisor();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(arq)!);
            var linhas = System.IO.File.Exists(arq)
                ? System.IO.File.ReadAllLines(arq).Where(l => l.Trim().Length > 0 && !l.StartsWith(chave + "=", StringComparison.OrdinalIgnoreCase)).ToList()
                : new List<string>();
            linhas.Add(chave + "=" + valor);
            System.IO.File.WriteAllLines(arq, linhas);
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Preferências do painel não gravadas: " + ex.Message); }
    }

    /// <summary>Tema deste painel; enquanto o usuario nao escolhe aqui, segue o tema comum dos paineis (o do Viario).</summary>
    private static bool TemaClaro
    {
        get => _temaClaro ??= LerPreferencia("tema") is string t ? t.Equals("claro", StringComparison.OrdinalIgnoreCase) : !ToolTheme.Current.IsDarkTheme;
        set { _temaClaro = value; GravarPreferencia("tema", value ? "claro" : "escuro"); }
    }

    private static int TransparenciaExistente
    {
        get => _transparenciaExistente ??= int.TryParse(LerPreferencia("transparencia_existente"), out int n) ? Math.Clamp(n, 0, 90) : 0;
        set
        {
            _transparenciaExistente = Math.Clamp(value, 0, 90);
            GravarPreferencia("transparencia_existente", _transparenciaExistente.Value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static HashSet<string>? _linhasOcultas;

    /// <summary>Linhas do diagrama linear que o usuario desligou; lembradas entre aberturas do Civil.</summary>
    private static HashSet<string> LinhasOcultas
    {
        get => _linhasOcultas ??= new((LerPreferencia("diagrama_ocultas") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        set { _linhasOcultas = value; GravarPreferencia("diagrama_ocultas", string.Join(";", value.OrderBy(x => x, StringComparer.Ordinal))); }
    }

    /// <summary>Caixas de marcar das linhas do diagrama. O menu fica aberto para marcar varias; <paramref name="clicada"/> = linha do botao direito.</summary>
    private List<object> ItensLinhas(string clicada)
    {
        var r = new List<object>();
        List<(string Chave, string Titulo)> linhas = _linear.LinhasPossiveis();
        var caixas = new List<(WC.MenuItem Item, string Chave)>();
        void Por(HashSet<string> ocultas)
        {
            LinhasOcultas = ocultas;
            _linear.LinhasOcultas = ocultas;
            foreach (var (item, chave) in caixas) item.IsChecked = !ocultas.Contains(chave);
        }
        (string Chave, string Titulo) alvo = linhas.FirstOrDefault(l => l.Chave == clicada);
        if (!string.IsNullOrEmpty(alvo.Chave))
        {
            r.Add(Item("Ocultar " + alvo.Titulo, () => Por(new HashSet<string>(LinhasOcultas) { alvo.Chave }), forte: true));
            r.Add(Item("Só " + alvo.Titulo, () => Por(new HashSet<string>(linhas.Select(l => l.Chave).Where(c => c != alvo.Chave && c != PavimentoVisor.LinhaEstacas)))));
            r.Add(new WC.Separator());
        }
        foreach (var (chave, titulo) in linhas)
        {
            string c = chave;
            WC.MenuItem mi = Marca(titulo, !LinhasOcultas.Contains(c), () =>
            {
                var o = new HashSet<string>(LinhasOcultas);
                if (!o.Remove(c)) o.Add(c);
                Por(o);
            });
            mi.StaysOpenOnClick = true;
            caixas.Add((mi, c));
            r.Add(mi);
        }
        r.Add(new WC.Separator());
        r.Add(Item("Mostrar todas", () => Por(new HashSet<string>())));
        return r;
    }

    private List<object> ItensTransparencia()
    {
        var r = new List<object>();
        foreach (int t in new[] { 0, 25, 50, 75, 90 })
        {
            int valor = t;
            r.Add(Marca(valor.ToString(Br) + " %", TransparenciaExistente == valor, () => { TransparenciaExistente = valor; AplicarVistas(); }));
        }
        return r;
    }

    private void AoPedirMenuNoVisor(PavimentoVisor visor, VisorItem? it, string? legenda)
    {
        List<object> itens;
        if (legenda != null && _s?.Dados.Solucao(legenda) is PavSolucao x)
        {
            _lvSolucoes.SelectedItem = _lvSolucoes.Items.Cast<LinhaSolucao>().FirstOrDefault(l => ReferenceEquals(l.Sol, x));
            itens = MenuSolucoes();
        }
        else if (_categoria == Solucoes && it is { Tipo: VisorTipo.Trecho, Dado: PavTrecho clicado })
        {
            // em Solucoes a lista e de solucoes: o menu e o do trecho clicado, e nao o de um trecho marcado em outra categoria
            AoClicarNoVisor(it, false);
            itens = MenuTrechos(new List<PavTrecho> { clicado });
        }
        else if (it != null)
        {
            // o menu e o da linha: marca a linha (se ainda nao esta entre as marcadas) e abre o menu dela
            string cat = it.Tipo switch { VisorTipo.Trecho => Trechos, VisorTipo.Pendencia => Pendencias, _ => Faixas };
            if (_categoria == Planilha && it.Tipo == VisorTipo.Trecho) cat = Planilha;
            bool jaMarcada = cat == _categoria && _listas[cat].SelectedItems.Cast<ILinha>().Any(l => l.Chave == it.Chave);
            if (!jaMarcada) AoClicarNoVisor(it, false);
            itens = cat == Trechos ? MenuTrechos() : cat == Planilha ? MenuNota() : cat == Pendencias ? MenuPendencias()
                : MenuFaixas(_lvFaixas.Items.Cast<LinhaFaixa>().FirstOrDefault(l => l.Chave == it.Chave));
        }
        else
        {
            itens = new List<object> { Item("Enquadrar", EnquadrarVisores, forte: true), new WC.Separator() };
            itens.AddRange(MenuExibir());
        }
        if (itens.Count == 0)
        {
            // nunca fica sem menu: sem opcoes para o item, abre o da vista
            PluginLog.Diag(Modulo, "Painel: botão direito sem menu para " + (it?.Chave ?? legenda ?? "a vista") + " em " + _categoria);
            itens = new List<object> { Item("Enquadrar", EnquadrarVisores, forte: true), new WC.Separator() };
            itens.AddRange(MenuExibir());
        }
        AbrirMenu(itens, visor, WC.Primitives.PlacementMode.MousePoint);
    }

    // ------------------------------------------------------------------ configuracao

    private bool _configAberta;
    /// <summary>Desenho em que um layer esta sendo escolhido por clique: a janela volta quando o C3DPAVLAYER termina.</summary>
    private Document? _voltarConfig;
    /// <summary>Desenho com layers gravados pelo clique e ainda nao lidos.</summary>
    private Document? _faltaLer;

    /// <summary>Layers dos XREFs, sem o prefixo do XREF.</summary>
    private static List<string> LayersDosXrefs(AcadDb.Database db)
    {
        var r = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var lt = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId id in lt)
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.LayerTableRecord l && l.Name.Contains('|')) r.Add(l.Name.Split('|')[^1]);
        return r.ToList();
    }

    /// <summary>Terminou a escolha de layer por clique no desenho: a janela de configuracao volta com ele na lista.</summary>
    private void VoltarConfig()
    {
        if (_voltarConfig == null || _configAberta || !ReferenceEquals(_voltarConfig, _doc)) return;
        _voltarConfig = null;
        // outro comando em andamento (a escolha foi interrompida): a janela nao abre por cima dele
        if (_doc.Editor.IsQuiescent) Abrir(Config);
    }

    private void EditarConfig()
    {
        if (_configAberta) return;
        if (!ReferenceEquals(_doc, AcApp.DocumentManager.MdiActiveDocument)) Recarregar();
        if (_s == null || _doc == null) return;
        _configAberta = true;
        try
        {
            PavInventario inv = new();
            List<string> layers = new();
            try
            {
                using (_doc.LockDocument()) { inv = PavimentoReader.Inventario(_doc.Database); layers = LayersDosXrefs(_doc.Database); }
            }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: lista de Corridors, Alignments e layers: " + ex.Message); }
            var (janela, resultado) = PavimentoDialogos.CriarConfig(_s.Dados.Config, inv.Corridors, inv.Alignments, layers, UltimaLeitura());
            using (janela)
            {
                if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } e)
                {
                    if (ReferenceEquals(_faltaLer, _doc)) Status("Layers gravados e ainda não lidos: Faixas > Ler Corridor e XREFs.");
                    return;
                }
                PavConfig antes = _s.Dados.Config;
                _s.Dados.Config = e.Config;
                if (!Salvar()) { _s.Dados.Config = antes; return; }
                if (e.Alvo != null)
                {
                    _faltaLer = _voltarConfig = _doc;
                    PavimentoCommands.AlvoLayer = e.Alvo;
                    Enviar(C3DCommands.Pavimento.Layer);
                    return;
                }
                _faltaLer = null;
                Status("Configuração gravada no DWG.");
                Enviar(C3DCommands.Pavimento.Reler);
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Painel: falha na janela de configuração", ex);
            Status("Configuração não gravada. Log: Ctrl+Shift+L.");
        }
        finally { _configAberta = false; }
    }

    private bool Salvar()
    {
        if (_s == null || _doc == null) return false;
        try
        {
            using (_doc.LockDocument()) _s.Gravar();
            return true;
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Painel: falha ao gravar no desenho", ex);
            Status("Falha ao gravar no DWG. Log: Ctrl+Shift+L.");
            return false;
        }
    }

    // ------------------------------------------------------------------ solucoes

    /// <summary>Janela de cor do AutoCAD (Index Color, True Color, Color Books), partindo da cor atual.</summary>
    private Autodesk.AutoCAD.Colors.Color? PedirCor(PavSolucao x)
    {
        try
        {
            var dlg = new Autodesk.AutoCAD.Windows.ColorDialog { Color = PavCor.De(x), IncludeByBlockByLayer = false };
            return dlg.ShowDialog() == WF.DialogResult.OK ? dlg.Color : null;
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso(Modulo, "Painel: janela de cor: " + ex.Message);
            return null;
        }
    }

    /// <summary>Troca a cor da solucao pela janela de cor do AutoCAD: muda a cor do layer dela (hachuras ByLayer).</summary>
    private void EscolherCor(PavSolucao x)
    {
        if (_s == null) return;
        Autodesk.AutoCAD.Colors.Color? cor = PedirCor(x);
        if (cor == null) return;
        string nome = x.Nome;
        Acao((doc, s) => { if (s.Dados.Solucao(nome) is PavSolucao alvo) PavimentoCommands.TrocarCor(doc, s, alvo, cor); });
    }

    private void EditarSolucao(PavSolucao? marcada)
    {
        if (_s == null) return;
        PavDados d = _s.Dados;
        bool nova = marcada == null;
        PavSolucao atual = marcada ?? new PavSolucao { Cor = 2, Rgb = PavCor.RgbDoIndice(2) };
        var (janela, resultado) = PavimentoDialogos.CriarSolucao(atual, nova, d.Solucoes.Where(o => !ReferenceEquals(o, marcada)).Select(o => o.Nome),
            copia =>
            {
                Autodesk.AutoCAD.Colors.Color? c = PedirCor(copia);
                return c != null && PavCor.Por(copia, c);
            },
            copia => { var (r, g, b) = PavCor.Rgb(copia); return System.Drawing.Color.FromArgb(r, g, b); },
            () =>
            {
                var db = (_doc ?? AcApp.DocumentManager.MdiActiveDocument).Database;
                List<ItemPadrao> itens = PavPadroes.Listar(db, out string? falha);
                return (itens, falha);
            });
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } e) return;
            bool corMudou = !nova && (e.Cor != atual.Cor || e.Rgb != atual.Rgb);
            bool pesoMudou = !nova && e.Espessura != atual.Espessura;
            bool aparencia = !nova && (atual.Padrao != e.Padrao || atual.Escala != e.Escala || atual.Angulo != e.Angulo || atual.Nome != e.Nome
                || Math.Abs(atual.PlacaM - e.Placa) > 1e-6);
            if (nova) { d.Solucoes.Add(atual); atual.Cor = e.Cor; atual.Rgb = e.Rgb; atual.Espessura = e.Espessura; atual.Camadas = PavCamada.Padrao(e.Nome); }
            else if (atual.Nome != e.Nome)
            {
                foreach (PavTrecho t in TrechosDa(atual.Nome)) t.Solucao = e.Nome;
                if (_s.SolucaoAtual == atual.Nome) _s.SolucaoAtual = e.Nome;
            }
            atual.Nome = e.Nome; atual.Descricao = e.Descricao; atual.Padrao = e.Padrao; atual.Escala = e.Escala; atual.Angulo = e.Angulo;
            atual.Placa = e.Placa;
            if (!Salvar()) return;
            string nome = e.Nome;
            var usados = TrechosDa(nome).Select(t => t.Id).ToList();
            Recarregar();
            Status("Solução " + nome + " gravada.");
            if (!corMudou && !pesoMudou && !(aparencia && usados.Count > 0)) return;
            // a cor e o Lineweight vao para o layer (dentro de comando); mudou o Hatch pattern, o nome ou a placa: as hachuras
            // (com as juntas e cotas) sao redesenhadas
            var corNova = new PavSolucao { Cor = e.Cor, Rgb = e.Rgb };
            int pesoNovo = e.Espessura;
            Acao((doc, s) =>
            {
                if (s.Dados.Solucao(nome) is not PavSolucao alvo) return;
                if (corMudou) PavimentoCommands.TrocarCor(doc, s, alvo, PavCor.De(corNova));
                if (pesoMudou) PavimentoCommands.TrocarEspessura(doc, s, alvo, pesoNovo);
                if (aparencia && usados.Count > 0 && PavimentoCommands.Garantir(s, doc.Editor))
                    PavimentoCommands.Redesenhar(doc, s, s.Dados.Trechos.Where(t => usados.Contains(t.Id)));
            });
        }
    }

    private void RemoverSolucao()
    {
        if (_s == null || SolucaoMarcada() is not PavSolucao x) { Status("Nenhuma solução marcada."); return; }
        if (TrechosDa(x.Nome).Count > 0) { Status("Solução em uso: apague os trechos dela antes."); return; }
        if (WF.MessageBox.Show($"Remover a solução {x.Nome}?", "Remover solução", WF.MessageBoxButtons.YesNo, WF.MessageBoxIcon.Question,
                WF.MessageBoxDefaultButton.Button2) != WF.DialogResult.Yes) return;
        _s.Dados.Solucoes.Remove(x);
        if (Salvar()) { Recarregar(); Status("Solução " + x.Nome + " removida."); }
    }

    // ------------------------------------------------------------------ planilha

    private NotaServico MontarNota(PavSessao s)
    {
        PavDados d = s.Dados;
        string sub = System.IO.Path.GetFileName(_doc?.Name ?? "") + (d.Config.Alignment.Length > 0 ? "   ·   Alignment " + d.Config.Alignment : "") +
            "   ·   " + DateTime.Now.ToString("dd/MM/yyyy", Br);
        return new NotaServico("Nota de serviço - Soluções de pavimentação", sub,
            d.Solucoes.Select(x => new NotaSolucao(x.Nome, x.Descricao, x.ListaCamadas())),
            d.Trechos.Select(t => new NotaTrecho(t.Id, t.DeArea ? 0 : t.Faixa, t.AreaCodigo.Length > 0 ? t.AreaCodigo : "A", t.Inicio, t.Fim, t.Area, t.Solucao,
                t.Modo == PavTrecho.Fatia ? "Alargamento" : "Faixa inteira")));
    }

    /// <summary>Solucao da linha marcada na Planilha: a da linha das quantidades, ou a (unica) dos trechos marcados na nota.</summary>
    private PavSolucao? SolucaoDaPlanilha()
    {
        if (_s == null) return null;
        if (_lvQuant.SelectedItem is LinhaQuant { Sol: { } x }) return x;
        var nomes = TrechosMarcados().Select(t => t.Solucao).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        return nomes.Count == 1 ? _s.Dados.Solucao(nomes[0]) : null;
    }

    private void EditarCamadasDaMarcada()
    {
        if (SolucaoDaPlanilha() is PavSolucao x) EditarCamadas(x);
        else Status("Marque uma linha de uma solução.");
    }

    /// <summary>Camadas da solucao (material e espessura): so dados do modulo, nada muda no desenho alem do registro.</summary>
    private void EditarCamadas(PavSolucao x)
    {
        if (_s == null) return;
        var (janela, resultado) = PavimentoDialogos.CriarCamadas(x.Nome, x.ListaCamadas(), PavCamada.Padrao(x.Nome));
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } camadas) return;
            x.Camadas = camadas;
            if (!Salvar()) return;
            Recarregar();
            Status("Camadas da solução " + x.Nome + " gravadas.");
        }
    }

    private void CopiarPlanilha()
    {
        if (_s == null || _s.Dados.Trechos.Count == 0) { Status("Sem trechos para copiar."); return; }
        try
        {
            SW.Clipboard.SetText(MontarNota(_s).Tsv());
            Status("Nota de serviço e quantidades copiadas: cole no Excel.");
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso(Modulo, "Painel: copiar a planilha: " + ex.Message);
            Status("Área de transferência ocupada por outro programa: copie de novo.");
        }
    }

    private void ExportarExcel()
    {
        if (_s == null || _doc == null) return;
        if (_s.Dados.Trechos.Count == 0) { Status("Sem trechos para exportar."); return; }
        string dwg = _doc.Name;
        string pasta = "";
        try { pasta = System.IO.Path.IsPathRooted(dwg) ? System.IO.Path.GetDirectoryName(dwg) ?? "" : ""; } catch (System.ArgumentException) { }
        using var dlg = new WF.SaveFileDialog
        {
            Title = "Exportar para Excel",
            Filter = "Excel (*.xlsx)|*.xlsx",
            DefaultExt = "xlsx",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = System.IO.Path.GetFileNameWithoutExtension(dwg) + "-nota-de-servico.xlsx",
        };
        if (pasta.Length > 0 && System.IO.Directory.Exists(pasta)) dlg.InitialDirectory = pasta;
        if (dlg.ShowDialog() != WF.DialogResult.OK) return;
        string arquivo = dlg.FileName;
        try
        {
            NotaServico nota = MontarNota(_s);
            NotaXlsx.Gravar(arquivo, nota);
            PluginLog.Info(Modulo, $"Planilha exportada: {arquivo} ({nota.Linhas.Count} trechos, {N(nota.Area, "0.00")} m2).");
            Status("Exportado: " + arquivo);
        }
        catch (System.IO.IOException ex)
        {
            PluginLog.Aviso(Modulo, "Painel: exportar para Excel: " + ex.Message);
            Status("Arquivo em uso: feche-o no Excel e exporte de novo.");
            return;
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Painel: falha ao exportar para Excel", ex);
            Status("Falha ao exportar. Log: Ctrl+Shift+L.");
            return;
        }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(arquivo) { UseShellExecute = true }); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: abrir a planilha exportada: " + ex.Message); }
    }

    // ------------------------------------------------------------------ acoes no desenho

    private void Acao(Action<Document, PavSessao> acao)
    {
        PavimentoCommands.AcaoDoPainel = acao;
        Enviar(C3DCommands.Pavimento.Executar);
    }

    private void Enviar(string comando)
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null) return;
        if (!ReferenceEquals(doc, _doc)) Recarregar();
        PavimentoDestaque.Limpar();
        doc.SendStringToExecute("\x03\x03" + comando + " ", true, false, true);
        try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); }
        catch (System.Exception) { /* o comando roda mesmo sem foco */ }
    }

    private bool ComModelo()
    {
        if (_s?.Modelo != null) return true;
        Status("Geometria não lida: Faixas > Ler Corridor e XREFs.");
        return false;
    }

    /// <summary>Novo trecho; com uma linha de faixa ou de area, o comando ja comeca nas estacas dela.</summary>
    private void NovoTrecho(LinhaFaixa? alvo)
    {
        PavimentoCommands.AlvoTrecho = alvo == null ? null
            : alvo.AreaObj != null ? (0, alvo.AreaObj.Referencia)
            : (alvo.Faixa, (EstAf?)null);
        Enviar(C3DCommands.Pavimento.Trecho);
    }

    private void NovoTrechoNaMarcada() => NovoTrecho(_lvFaixas.SelectedItem as LinhaFaixa);

    private void EditarTrechoMarcado() => EditarTrecho(null);

    /// <summary>Edita o trecho dado ou, sem ele, o unico marcado na lista.</summary>
    private void EditarTrecho(PavTrecho? dado)
    {
        List<PavTrecho> marcados = dado == null ? TrechosMarcados() : new List<PavTrecho>();
        PavTrecho? unico = dado ?? (marcados.Count == 1 ? marcados[0] : null);
        if (_s == null || unico == null) { Status("Marque um trecho."); return; }
        if (!ComModelo()) return;
        PavTrecho t = unico;
        ModeloPavimento m = _s.Modelo!;
        double de, ate;
        if (!t.DeArea)
        {
            var tiras = m.Faixas.Where(x => x.Numero == t.Faixa).ToList();
            if (tiras.Count == 0) { Status($"A faixa {t.Faixa} não existe na geometria lida."); return; }
            // com area unida (abertura de canteiro, boca de rua) o trecho pode ir ate o fim dela
            (de, ate) = m.ExtensaoDaFaixa(t.Faixa) ?? (tiras.Min(x => x.De), tiras.Max(x => x.Ate));
        }
        else
        {
            AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
            if (a == null) { Status($"A área {t.AreaCodigo} não existe na geometria lida."); return; }
            de = a.De; ate = a.Ate;
        }
        var (janela, resultado) = PavimentoDialogos.CriarTrecho(t, _s.Dados.Solucoes.Select(x => x.Nome).ToList(), de, ate);
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } e) return;
            AlterarTrechos(new List<PavTrecho> { t }, x => { x.Solucao = e.Solucao; x.Modo = e.Modo; x.Inicio = e.Inicio; x.Fim = e.Fim; x.LarguraCheia = e.LarguraCheia; });
        }
    }

    /// <summary>Muda os trechos (solucao, limite, estacas) e redesenha as hachuras deles, dentro de comando (U desfaz).</summary>
    private void AlterarTrechos(List<PavTrecho> trechos, Action<PavTrecho> mudar, Action<Document, PavSessao>? depois = null)
    {
        if (trechos.Count == 0) return;
        var ids = trechos.Select(t => t.Id).ToList();
        Acao((doc, s) =>
        {
            if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
            var alvo = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
            // o Alargamento prevalece sobre a faixa inteira: quem dependia dos trechos antes ou passa a depender depois
            // da mudanca e redesenhado junto
            List<PavTrecho> dep = s.Dependentes(alvo);
            foreach (PavTrecho t in alvo) mudar(t);
            foreach (PavTrecho t in s.Dependentes(alvo)) if (!dep.Contains(t)) dep.Add(t);
            PavimentoCommands.Redesenhar(doc, s, alvo.Concat(dep));
            foreach (PavTrecho t in alvo) PavimentoCommands.AvisarSobrepostos(doc.Editor, t, PavimentoCommands.Sobrepostos(s, t));
            depois?.Invoke(doc, s);
        });
    }

    private void ApagarTrechos(List<PavTrecho> trechos)
    {
        // nada marcado: o comando pede os trechos no desenho (clique dentro do trecho)
        if (trechos.Count == 0) { Enviar(C3DCommands.Pavimento.Apagar); return; }
        if (!PavimentoCommands.ConfirmarApagar(trechos)) return;
        var ids = trechos.Select(t => t.Id).ToList();
        Acao((doc, s) => PavimentoCommands.ApagarTrechos(doc, s, s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList(), confirmar: false));
    }

    private void SelecionarNoDesenho(List<PavTrecho> trechos)
    {
        if (_doc == null) return;
        if (trechos.Count == 0) { Status("Nenhum trecho marcado."); return; }
        try
        {
            int n;
            using (_doc.LockDocument())
            {
                List<AcadDb.ObjectId> ids = PavimentoHatch.Ids(_doc.Database, trechos);
                n = ids.Count;
                if (n == 0) { Status("Sem hachura no desenho para os trechos marcados."); return; }
                PavimentoDestaque.Limpar();
                _doc.Editor.SetImpliedSelection(ids.ToArray());
            }
            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch (System.Exception) { }
            Status(n + " hachuras selecionadas no desenho.");
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso(Modulo, "Painel: seleção das hachuras: " + ex.Message);
            Status("Seleção não aplicada: há um comando em andamento no desenho.");
        }
    }

    private void NumerarMarcada()
    {
        if (_s?.Modelo == null || _lvFaixas.SelectedItem is not LinhaFaixa { AreaObj: null } l)
        {
            Enviar(C3DCommands.Pavimento.Numerar);
            return;
        }
        var (janela, resultado) = PavimentoDialogos.CriarNumero(l.Faixa);
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not int novo || novo == l.Faixa) return;
            int antigo = l.Faixa;
            Acao((doc, s) =>
            {
                if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
                Tira? faixa = s.Modelo!.Faixas.Where(t => t.Numero == antigo).OrderByDescending(t => t.Ate - t.De).FirstOrDefault();
                if (faixa != null) PavimentoCommands.Renumerar(doc, s, faixa, novo);
            });
        }
    }

    private void UnirMarcada(bool unir)
    {
        if (_lvFaixas.SelectedItem is not LinhaFaixa { AreaObj: { } a }) { Enviar(C3DCommands.Pavimento.Unir); return; }
        Unir(a, unir ? a.FaixaVizinha : 0);
    }

    private void Unir(AreaAParte a, int faixa)
    {
        EstAf referencia = a.Referencia;
        Acao((doc, s) =>
        {
            if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
            ModeloPavimento m = s.Modelo!;
            AreaAParte? alvo = m.AreaEm(m.Eixo.PontoLivre(referencia));
            if (alvo != null) PavimentoCommands.AplicarUniao(doc, s, alvo, faixa);
        });
    }

    private void ZoomMarcados()
    {
        List<string> chaves = ChavesMarcadas();
        if (chaves.Count == 0) { Status("Nenhum item marcado."); return; }
        ZoomChaves(chaves);
    }

    /// <summary>Zoom no desenho na janela que contem os itens (vista em planta sem giro, o caso normal de trabalho).</summary>
    private void ZoomChaves(IEnumerable<string> chaves)
    {
        double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
        foreach (var (anel, _) in Contornos(chaves))
            foreach (Pt p in anel)
            {
                x1 = Math.Min(x1, p.X); x2 = Math.Max(x2, p.X); y1 = Math.Min(y1, p.Y); y2 = Math.Max(y2, p.Y);
            }
        if (x2 < x1) { Status("Item sem geometria na leitura atual."); return; }
        double folga = Math.Max(4, 0.12 * Math.Max(x2 - x1, y2 - y1));
        x1 -= folga; x2 += folga; y1 -= folga; y2 += folga;
        Acao((doc, _) =>
        {
            using AcadDb.ViewTableRecord v = doc.Editor.GetCurrentView();
            v.CenterPoint = new Autodesk.AutoCAD.Geometry.Point2d(0.5 * (x1 + x2) - v.Target.X, 0.5 * (y1 + y2) - v.Target.Y);
            double razao = v.Width / Math.Max(1e-9, v.Height);
            double h = Math.Max(y2 - y1, (x2 - x1) / Math.Max(1e-9, razao));
            v.Height = h; v.Width = h * razao;
            doc.Editor.SetCurrentView(v);
        });
    }

    // ------------------------------------------------------------------ ajuda

    private string UltimaLeitura()
    {
        PavLeitura? l = _s?.Leitura;
        return l == null ? "" :
            $"\n\nÚltima leitura: {l.Secoes} seções, {l.Guias} linhas de bordo, {l.Bordos} polylines de bordo, {l.Divisas} divisas, {l.Existente} linhas de bordo existente, " +
            $"{l.Sarjeta} de sarjeta existente, {l.Xrefs} XREFs" + (l.CorridorPorReferencia ? ", Corridor por data shortcut." : ".") +
            (l.Avisos.Count > 0 ? "\n" + string.Join("\n", l.Avisos) : "");
    }

    private void Ajuda()
    {
        const string visor =
            "\n\nVISOR\n" +
            "Roda do mouse = zoom (no diagrama linear aproxima ao longo da via; Ctrl + roda muda a altura das linhas); arrastar = pan; clique = marca na lista; duplo clique = zoom no desenho; botão direito = menu do item.\n" +
            "Planta mostra a via na posição do desenho. O Diagrama linear, embaixo, é o das pranchas: uma linha por faixa, a barra de cada trecho da estaca inicial à final com a hachura da solução, e a régua de estacas em cima e embaixo; o trecho sob o cursor mostra as estacas inicial e final nas réguas. " +
            "As caixas Planta e Diagrama linear ocultam um, outro ou os dois. Linhas do diagrama: em Exibir ou no botão direito sobre o título da linha. O cursor num deles marca a mesma estaca no outro.\n" +
            "Legenda: clique no nome = solução corrente; clique no quadro da cor = Color do layer da solução; botão direito = Color, Lineweight e Hatch pattern. " +
            "Bordo existente: Transparency em Exibir ou no botão direito sobre ele na legenda. Linha tracejada cinza = ligação da divisa ou do bordo onde falta linha no desenho.\n" +
            "Passar o cursor numa linha da lista, num objeto do visor ou numa solução da legenda destaca o item no desenho.";
        string texto = _categoria switch
        {
            Trechos =>
                "TRECHOS\n\n" +
                "Novo trecho (C3DPAVTRECHO): com a Solução e o Limite escolhidos, no desenho:\n" +
                "  1. os números das faixas aparecem na vista; a faixa sob o cursor acende; clique nela;\n" +
                "  2. clique a estaca inicial e a final. A área fecha ao vivo com o cursor;\n" +
                "  3. a estaca também pode ser digitada: 27+15,40 ou 555,40m.\n" +
                "O comando segue pedindo a próxima faixa; Enter termina.\n\n" +
                "Limite: Faixa inteira vai da divisa ao bordo do pavimento. Alargamento pega só a parte nova, entre o asfalto existente " +
                "e o bordo do pavimento: o meio-fio e a sarjeta existentes entram (contorno do cadastro, layer em Configuração; sem o contorno, " +
                "a largura \"Sarjeta existente\").\n\n" +
                "Lista: a caixa de marcar escolhe os trechos que entram na ação; duplo clique = zoom; F2 ou Enter = editar; Delete = apagar; botão direito = menu (solução, limite, hachuras).\n" +
                "Selecionar em planta (C3DPAVSELECIONAR): clique nos trechos no desenho para marcá-los aqui.\n" +
                "Tudo o que altera o desenho é desfeito com U." + visor,
            Faixas =>
                "FAIXAS\n\n" +
                "Faixa: pavimento entre duas divisas da sinalização (XREF), ou entre a divisa e o bordo do pavimento do Corridor. " +
                "Área: pavimento fora das faixas (boca de rua, abertura de canteiro, esquina), com código A1, A2...\n\n" +
                "Ler Corridor e XREFs (C3DPAVRELER): lê a geometria de novo. O Corridor nunca é alterado nem reconstruído.\n" +
                "Numerar: troca o número da faixa; os trechos lançados acompanham.\n" +
                "Unir à faixa: a faixa passa a abranger a área. Isolar desfaz.\n" +
                "Botão direito na linha: novo trecho direto naquela faixa ou área.\n\n" +
                "Faixas adicionais curtas (conversão, baia) recebem os números depois das principais." + visor,
            Solucoes =>
                "SOLUÇÕES\n\n" +
                "Cada solução tem nome, descrição, um layer próprio e o Hatch pattern. Color e Lineweight da solução são os do layer: as hachuras são ByLayer. " +
                "Trocar aqui (quadro da cor, ou botão direito na lista ou na legenda: Color, Lineweight, Hatch pattern) muda o layer; " +
                "trocar no Layer Properties muda aqui.\n\n" +
                "Duplo clique, F2 ou Enter = editar. Mudou o Hatch pattern de uma solução em uso: as hachuras dela são redesenhadas.\n" +
                "Camadas: material e espessura (cm) de cada camada da solução; dão o volume na Planilha.\n" +
                "As soluções iniciais são as da nota de serviço de referência; edite ou remova as que não usar." + visor,
            Planilha =>
                "PLANILHA\n\n" +
                "À esquerda a nota de serviço: um trecho por linha, em ordem de faixa e estaca, com extensão, área e largura média (área / extensão). " +
                "À direita as quantidades: área de cada solução e volume de cada camada (área x espessura), com o total por material.\n\n" +
                "Exportar para Excel: grava um .xlsx com as fórmulas. Na aba Nota de serviço, as estacas, a extensão e a largura saem de Início, Fim e Área; " +
                "a aba Quantidades soma a área por solução (SUMIFS) e calcula o volume; a aba Resumo dá extensão e área por solução e faixa. " +
                "Alterou um valor no Excel, o resto recalcula.\n" +
                "Copiar (Ctrl+C): as duas tabelas com os valores, para colar no Excel.\n" +
                "Camadas: material e espessura da solução da linha marcada. Linha sem espessura é serviço medido só por área.\n\n" +
                "Duplo clique na nota = zoom; F2 ou Enter = editar o trecho; duplo clique nas quantidades = camadas; botão direito = menu." + visor,
            _ =>
                "PENDÊNCIAS\n\n" +
                "Onde uma divisa ou o bordo não tem linha (travessia de pedestres, cruzamento, boca de rua), a leitura liga as pontas: " +
                "a divisa segue o eixo e o bordo segue paralelo à divisa vizinha. Vãos acima da Gap tolerance entram nesta lista para conferência.\n\n" +
                "Duplo clique = zoom no local." + visor,
        };
        SW.MessageBox.Show(this, texto, "Ajuda - " + Nome, SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
    }
}
