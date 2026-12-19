using System.Globalization;

using Autodesk.AutoCAD.ApplicationServices;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Painel da solucao de pavimentacao por faixas (C3DPAVIMENTO). So mostra e chama: o que mexe no desenho roda
/// dentro de comando (C3DPAVTRECHO, C3DPAVEXEC...). Categorias: Trechos, Faixas, Solucoes, Pendencias, Configuracao.
/// </summary>
internal sealed class PavimentoPanel : SW.Window
{
    public const string Trechos = "trechos", Faixas = "faixas", Solucoes = "solucoes", Pendencias = "pendencias", Config = "config";
    private const string Modulo = "PAVIMENTO";
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static PavimentoPanel? _instance;

    private readonly ToolTheme T = ToolTheme.Current;
    private readonly Dictionary<string, WC.Button> _abas = new();
    private readonly Dictionary<string, SW.FrameworkElement> _vistas = new();
    private string _categoria = Trechos;
    private Document? _doc;
    private PavSessao? _s;
    private bool _carregando;

    private readonly WC.TextBlock _desenho = new();
    private readonly WC.TextBlock _status = new();

    // Trechos
    private readonly WC.ListView _lvTrechos = new();
    private readonly WC.ComboBox _cbSolucao = new();
    private readonly WC.ComboBox _cbLimite = new();
    // Faixas
    private readonly WC.ListView _lvFaixas = new();
    // Solucoes
    private readonly WC.ListView _lvSolucoes = new();
    private readonly WC.TextBox _solNome = new(), _solDesc = new(), _solCor = new(), _solEscala = new(), _solAngulo = new();
    private readonly WC.ComboBox _solPadrao = new() { IsEditable = true };
    // Pendencias
    private readonly WC.ListView _lvPend = new();
    // Configuracao
    private readonly WC.ComboBox _cfgCorridor = new(), _cfgAlignment = new();
    private readonly WC.TextBox _cfgLink = new(), _cfgGuia = new(), _cfgDivisa = new(), _cfgIgnorar = new(), _cfgExistente = new(),
        _cfgVao = new(), _cfgLargura = new(), _cfgDivisaMin = new(), _cfgLayer = new(), _cfgTransp = new();
    private readonly WC.TextBlock _cfgResumo = new();

    private sealed record LinhaTrecho(PavTrecho Trecho, string Id, string Solucao, string Alvo, string Inicio, string Fim, string Extensao, string Area, string Limite);
    private sealed record LinhaFaixa(int Faixa, AreaAParte? AreaObj, string Tipo, string Nome, string Inicio, string Fim, string Largura, string Area, string Obs, double De, double Ate);
    private sealed record LinhaSolucao(PavSolucao Sol, string Nome, string Descricao, string Cor, string Padrao, string Trechos, string Area);
    private sealed record LinhaPend(Pendencia P, string Tipo, string Inicio, string Fim, string Comprimento, string Texto);

    private PavimentoPanel()
    {
        LogView.Atalho(this, Modulo);
        Estilos();
        Title = "Pavimentação por faixas v" + C3DVersions.Pavimento;
        Width = 760; Height = 560; MinWidth = 560; MinHeight = 380;
        FontFamily = new WM.FontFamily("Arial");
        FontSize = 12;
        Background = T.Back; Foreground = T.Text;
        ShowInTaskbar = false;
        WindowStartupLocation = SW.WindowStartupLocation.CenterScreen;
        Content = Montar();
        PreviewKeyDown += (_, e) => { if (e.Key == WI.Key.F1) { Ajuda(); e.Handled = true; } };
    }

    public static void ShowPanel(string? categoria = null)
    {
        if (_instance is null)
        {
            _instance = new PavimentoPanel();
            _instance.Closed += (_, _) =>
            {
                AcApp.DocumentManager.DocumentActivated -= OnDocumentActivated;
                PavSessao.Mudou -= OnMudou;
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

    private static void OnDocumentActivated(object? sender, DocumentCollectionEventArgs e) => OnMudou();

    private static void OnMudou()
    {
        PavimentoPanel? p = _instance;
        p?.Dispatcher.BeginInvoke(new Action(() => { if (_instance == p) p.Recarregar(); }), SW.Threading.DispatcherPriority.Background);
    }

    // ------------------------------------------------------------------ estilos e montagem

    private void Estilos()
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
    }

    private SW.UIElement Montar()
    {
        var root = new WC.DockPanel { Margin = new SW.Thickness(8) };

        // 1) categorias + "?"
        var topo = new WC.DockPanel { Margin = new SW.Thickness(0, 0, 0, 6) };
        WC.Button ajuda = Botao("?", "Ajuda desta categoria (F1).");
        ajuda.Width = 26; ajuda.Margin = new SW.Thickness(6, 0, 0, 0);
        ajuda.Click += (_, _) => Ajuda();
        WC.DockPanel.SetDock(ajuda, WC.Dock.Right);
        topo.Children.Add(ajuda);
        _desenho.VerticalAlignment = SW.VerticalAlignment.Center;
        _desenho.Foreground = T.Muted;
        _desenho.TextTrimming = SW.TextTrimming.CharacterEllipsis;
        _desenho.Margin = new SW.Thickness(10, 0, 0, 0);
        WC.DockPanel.SetDock(_desenho, WC.Dock.Right);
        topo.Children.Add(_desenho);
        var cats = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        foreach (var (chave, nome, dica) in new[]
        {
            (Trechos, "Trechos", "Trechos com solução: faixa ou área, estaca inicial e final."),
            (Faixas, "Faixas", "Faixas numeradas e áreas à parte montadas a partir do desenho."),
            (Solucoes, "Soluções", "Tipos de tratamento e a aparência da hachura de cada um."),
            (Pendencias, "Pendências", "Vãos de divisa e de bordo ligados pelo plugin, para conferir."),
            (Config, "Configuração", "Corridor, Alignment de referência, codes e layers dos xrefs."),
        })
        {
            WC.Button b = Botao(nome, dica);
            b.Margin = new SW.Thickness(0, 0, 2, 0);
            string k = chave;
            b.Click += (_, _) => Abrir(k);
            _abas[chave] = b;
            cats.Children.Add(b);
        }
        topo.Children.Add(cats);
        WC.DockPanel.SetDock(topo, WC.Dock.Top);
        root.Children.Add(topo);

        // 7) status
        _status.Foreground = T.Muted; _status.Margin = new SW.Thickness(0, 6, 0, 0);
        _status.TextTrimming = SW.TextTrimming.CharacterEllipsis;
        WC.DockPanel.SetDock(_status, WC.Dock.Bottom);
        root.Children.Add(_status);

        var centro = new WC.Grid();
        _vistas[Trechos] = VistaTrechos();
        _vistas[Faixas] = VistaFaixas();
        _vistas[Solucoes] = VistaSolucoes();
        _vistas[Pendencias] = VistaPendencias();
        _vistas[Config] = VistaConfig();
        foreach (SW.FrameworkElement v in _vistas.Values) centro.Children.Add(v);
        root.Children.Add(centro);
        Abrir(Trechos);
        return root;
    }

    private void Abrir(string categoria)
    {
        if (!_vistas.ContainsKey(categoria)) categoria = Trechos;
        _categoria = categoria;
        foreach (var (k, v) in _vistas) v.Visibility = k == categoria ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        foreach (var (k, b) in _abas)
        {
            b.Background = k == categoria ? T.Selected : T.Hover;
            b.FontWeight = k == categoria ? SW.FontWeights.Bold : SW.FontWeights.Normal;
        }
    }

    private WC.Button Botao(string texto, string? dica) => new()
    {
        Content = texto, ToolTip = dica, Padding = new SW.Thickness(9, 3, 9, 3), Margin = new SW.Thickness(0, 0, 5, 0), MinHeight = 24,
    };

    private WC.TextBlock Rotulo(string texto, string? dica = null) => new()
    {
        Text = texto, ToolTip = dica, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 6, 0),
    };

    private WC.ListView Lista(WC.ListView lv, params (string Titulo, string Campo, double Largura)[] colunas)
    {
        var gv = new WC.GridView();
        foreach (var (titulo, campo, largura) in colunas)
            gv.Columns.Add(new WC.GridViewColumn { Header = titulo, Width = largura, DisplayMemberBinding = new WD.Binding(campo) });
        lv.View = gv;
        lv.Background = T.Pane; lv.Foreground = T.Text; lv.BorderBrush = T.Line;
        lv.SelectionMode = WC.SelectionMode.Extended;
        return lv;
    }

    private static WC.DockPanel Vista(SW.UIElement barra, SW.UIElement corpo, SW.UIElement? rodape = null)
    {
        var d = new WC.DockPanel();
        WC.DockPanel.SetDock(barra, WC.Dock.Top);
        d.Children.Add(barra);
        if (rodape != null) { WC.DockPanel.SetDock(rodape, WC.Dock.Bottom); d.Children.Add(rodape); }
        d.Children.Add(corpo);
        return d;
    }

    private static WC.WrapPanel Barra() => new() { Margin = new SW.Thickness(0, 0, 0, 6) };

    private SW.FrameworkElement VistaTrechos()
    {
        WC.WrapPanel barra = Barra();
        barra.Children.Add(Rotulo("Solução"));
        _cbSolucao.MinWidth = 110; _cbSolucao.Margin = new SW.Thickness(0, 0, 8, 0);
        _cbSolucao.ToolTip = "Solução do próximo trecho.";
        _cbSolucao.SelectionChanged += (_, _) => { if (!_carregando && _s != null && _cbSolucao.SelectedItem is string n) _s.SolucaoAtual = n; };
        barra.Children.Add(_cbSolucao);
        barra.Children.Add(Rotulo("Limite"));
        _cbLimite.Items.Add("Faixa inteira"); _cbLimite.Items.Add("Do bordo existente");
        _cbLimite.MinWidth = 140; _cbLimite.Margin = new SW.Thickness(0, 0, 8, 0);
        _cbLimite.ToolTip = "Faixa inteira: da divisa ao bordo do pavimento. Do bordo existente: só a parte nova, do bordo existente ao bordo do pavimento.";
        _cbLimite.SelectionChanged += (_, _) => { if (!_carregando && _s != null) _s.ModoAtual = _cbLimite.SelectedIndex == 1 ? PavTrecho.Fatia : PavTrecho.Inteira; };
        barra.Children.Add(_cbLimite);
        WC.Button novo = Botao("Novo trecho", "Clique na faixa (ou na área) no desenho e marque início e fim. Comando C3DPAVTRECHO.");
        novo.FontWeight = SW.FontWeights.Bold;
        novo.Click += (_, _) => Enviar(C3DCommands.Pavimento.Trecho);
        barra.Children.Add(novo);
        WC.Button apagar = Botao("Apagar", "Apaga os trechos marcados na lista e as hachuras deles, com confirmação.");
        apagar.Click += (_, _) =>
        {
            var lista = _lvTrechos.SelectedItems.Cast<LinhaTrecho>().Select(l => l.Trecho.Id).ToList();
            if (lista.Count == 0) { Status("Marque os trechos na lista."); return; }
            Acao((doc, s) => PavimentoCommands.ApagarTrechos(doc, s, s.Dados.Trechos.Where(t => lista.Contains(t.Id)).ToList(), confirmar: true));
        };
        barra.Children.Add(apagar);
        WC.Button zoom = Botao("Zoom", "Mostra no desenho o trecho marcado.");
        zoom.Click += (_, _) => { if (_lvTrechos.SelectedItem is LinhaTrecho l) ZoomTrecho(l.Trecho); };
        barra.Children.Add(zoom);
        WC.Button hach = Botao("Redesenhar hachuras", "Refaz a hachura de todos os trechos. Comando C3DPAVHACHURA.");
        hach.Click += (_, _) => Enviar(C3DCommands.Pavimento.Hachuras);
        barra.Children.Add(hach);

        Lista(_lvTrechos, ("Nº", "Id", 40), ("Solução", "Solucao", 100), ("Faixa / área", "Alvo", 90), ("Estaca inicial", "Inicio", 95),
            ("Estaca final", "Fim", 95), ("Extensão (m)", "Extensao", 85), ("Área (m²)", "Area", 80), ("Limite", "Limite", 110));
        _lvTrechos.MouseDoubleClick += (_, _) => { if (_lvTrechos.SelectedItem is LinhaTrecho l) ZoomTrecho(l.Trecho); };
        return Vista(barra, _lvTrechos);
    }

    private SW.FrameworkElement VistaFaixas()
    {
        WC.WrapPanel barra = Barra();
        WC.Button ler = Botao("Ler o desenho", "Lê de novo o Corridor e os xrefs e remonta as faixas. Não altera o Corridor. Comando C3DPAVRELER.");
        ler.Click += (_, _) => Enviar(C3DCommands.Pavimento.Reler);
        barra.Children.Add(ler);
        WC.Button num = Botao("Numerar", "Clique numa faixa no desenho para trocar o número dela. Comando C3DPAVNUMERAR.");
        num.Click += (_, _) => Enviar(C3DCommands.Pavimento.Numerar);
        barra.Children.Add(num);
        WC.Button unir = Botao("Unir área", "Clique numa área à parte para a faixa vizinha abranger a área, ou para isolá-la. Comando C3DPAVUNIR.");
        unir.Click += (_, _) => Enviar(C3DCommands.Pavimento.Unir);
        barra.Children.Add(unir);
        WC.Button zoom = Botao("Zoom", "Mostra no desenho a faixa ou a área marcada.");
        zoom.Click += (_, _) => { if (_lvFaixas.SelectedItem is LinhaFaixa l) ZoomFaixa(l); };
        barra.Children.Add(zoom);
        Lista(_lvFaixas, ("Tipo", "Tipo", 60), ("Nº", "Nome", 50), ("Estaca inicial", "Inicio", 95), ("Estaca final", "Fim", 95),
            ("Largura (m)", "Largura", 80), ("Área (m²)", "Area", 85), ("Situação", "Obs", 190));
        _lvFaixas.MouseDoubleClick += (_, _) => { if (_lvFaixas.SelectedItem is LinhaFaixa l) ZoomFaixa(l); };
        return Vista(barra, _lvFaixas);
    }

    private SW.FrameworkElement VistaSolucoes()
    {
        WC.WrapPanel barra = Barra();
        WC.Button nova = Botao("Nova", "Limpa os campos para cadastrar outra solução.");
        nova.Click += (_, _) => { _lvSolucoes.SelectedItem = null; PreencherSolucao(new PavSolucao { Cor = 2 }); _solNome.Focus(); };
        barra.Children.Add(nova);
        WC.Button gravar = Botao("Gravar", "Grava a solução dos campos (nova, ou a marcada na lista).");
        gravar.FontWeight = SW.FontWeights.Bold;
        gravar.Click += (_, _) => GravarSolucao();
        barra.Children.Add(gravar);
        WC.Button remover = Botao("Remover", "Remove a solução marcada. Só se nenhum trecho usar.");
        remover.Click += (_, _) => RemoverSolucao();
        barra.Children.Add(remover);

        Lista(_lvSolucoes, ("Solução", "Nome", 110), ("Descrição", "Descricao", 220), ("Cor", "Cor", 45), ("Hatch pattern", "Padrao", 95),
            ("Trechos", "Trechos", 60), ("Área (m²)", "Area", 85));
        _lvSolucoes.SelectionMode = WC.SelectionMode.Single;
        _lvSolucoes.SelectionChanged += (_, _) => { if (!_carregando && _lvSolucoes.SelectedItem is LinhaSolucao l) PreencherSolucao(l.Sol); };

        var campos = new WC.WrapPanel { Margin = new SW.Thickness(0, 6, 0, 0) };
        void Campo(string rot, SW.FrameworkElement c, double larg, string dica)
        {
            var sp = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 2, 12, 2) };
            sp.Children.Add(Rotulo(rot, dica));
            c.Width = larg; c.ToolTip = dica; c.Height = 22;
            sp.Children.Add(c);
            campos.Children.Add(sp);
        }
        Campo("Nome", _solNome, 110, "Nome curto da solução, como aparece na nota de serviço.");
        Campo("Descrição", _solDesc, 220, "Descrição do tratamento.");
        Campo("Cor", _solCor, 40, "Cor ACI da hachura (1 a 255).");
        WC.Button cor = Botao("...", "Escolher a cor.");
        cor.Margin = new SW.Thickness(-8, 2, 12, 2); cor.Padding = new SW.Thickness(5, 1, 5, 1);
        cor.Click += (_, _) => EscolherCor();
        campos.Children.Add(cor);
        foreach (string p in new[] { "SOLID", "ANSI31", "ANSI32", "ANSI37", "AR-CONC", "AR-SAND", "DOTS", "HEX", "NET", "CROSS" }) _solPadrao.Items.Add(p);
        Campo("Hatch pattern", _solPadrao, 95, "Padrão da hachura (SOLID, ANSI31...).");
        Campo("Scale", _solEscala, 50, "Pattern scale (não vale para SOLID).");
        Campo("Angle", _solAngulo, 45, "Pattern angle em graus.");
        return Vista(barra, _lvSolucoes, campos);
    }

    private SW.FrameworkElement VistaPendencias()
    {
        WC.WrapPanel barra = Barra();
        WC.Button zoom = Botao("Zoom", "Mostra a pendência marcada no desenho.");
        zoom.Click += (_, _) => { if (_lvPend.SelectedItem is LinhaPend l) ZoomPend(l.P); };
        barra.Children.Add(zoom);
        Lista(_lvPend, ("Tipo", "Tipo", 60), ("Estaca inicial", "Inicio", 95), ("Estaca final", "Fim", 95), ("Vão (m)", "Comprimento", 65), ("O que foi feito", "Texto", 360));
        _lvPend.SelectionMode = WC.SelectionMode.Single;
        _lvPend.MouseDoubleClick += (_, _) => { if (_lvPend.SelectedItem is LinhaPend l) ZoomPend(l.P); };
        return Vista(barra, _lvPend);
    }

    private SW.FrameworkElement VistaConfig()
    {
        WC.WrapPanel barra = Barra();
        WC.Button gravar = Botao("Gravar e ler o desenho", "Grava a configuração no DWG e lê o Corridor e os xrefs. Não altera o Corridor.");
        gravar.FontWeight = SW.FontWeights.Bold;
        gravar.Click += (_, _) => { if (GravarConfig()) Enviar(C3DCommands.Pavimento.Reler); };
        barra.Children.Add(gravar);
        WC.Button soGravar = Botao("Gravar", "Grava a configuração no DWG sem ler o desenho.");
        soGravar.Click += (_, _) => GravarConfig();
        barra.Children.Add(soGravar);

        var g = new WC.Grid();
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
        g.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        int linha = 0;
        void Campo(string rot, SW.FrameworkElement c, string dica, SW.UIElement? extra = null)
        {
            g.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            WC.TextBlock r = Rotulo(rot, dica);
            r.Margin = new SW.Thickness(0, 3, 10, 3);
            WC.Grid.SetRow(r, linha); g.Children.Add(r);
            c.ToolTip = dica; c.Margin = new SW.Thickness(0, 3, 0, 3); c.MinHeight = 22;
            WC.Grid.SetRow(c, linha); WC.Grid.SetColumn(c, 1); g.Children.Add(c);
            if (extra != null) { WC.Grid.SetRow(extra, linha); WC.Grid.SetColumn(extra, 2); g.Children.Add(extra); }
            linha++;
        }
        WC.Button Sel(string alvo)
        {
            WC.Button b = Botao("Selecionar", "Clique numa linha do xref no desenho para usar o layer dela. Comando C3DPAVLAYER.");
            b.Margin = new SW.Thickness(6, 3, 0, 3);
            b.Click += (_, _) => { if (GravarConfig()) { PavimentoCommands.AlvoLayer = alvo; Enviar(C3DCommands.Pavimento.Layer); } };
            return b;
        }
        Campo("Corridor", _cfgCorridor, "Corridor do projeto (pode ser por data shortcut; é só lido).");
        Campo("Alignment", _cfgAlignment, "Alignment de referência das estacas: o do centro da via.");
        Campo("Link code", _cfgLink, "Link code do topo do pavimento. O nome muda com o perfil do Civil: liste os equivalentes separados por ponto e vírgula (Pave1; PAVIMENTO1).");
        Campo("Feature line code", _cfgGuia, "Point code da feature line que limita o pavimento (Flange; GUIA).");
        Campo("Layers de divisa", _cfgDivisa, "Layers das divisas de faixa nos xrefs. Aceita * e ?; separe por ponto e vírgula.", Sel("Divisa"));
        Campo("Layers ignorados", _cfgIgnorar, "Layers que casam com os de divisa mas não dividem faixa (bordo, retenção, canalização).", Sel("Ignorar"));
        Campo("Layer do bordo existente", _cfgExistente, "Layer do bordo existente no xref do cadastro (TOP_SARJETA).", Sel("Existente"));
        Campo("Gap tolerance (m)", _cfgVao, "Vão de divisa ou de bordo ligado sem aviso. Acima disso também é ligado, e entra em Pendências.");
        Campo("Largura mínima da faixa (m)", _cfgLargura, "Tira mais estreita que isto não é faixa; linha pintada mais perto do bordo que isto não divide faixa.");
        Campo("Comprimento mínimo da divisa (m)", _cfgDivisaMin, "Linha de sinalização mais curta que isto não divide faixa.");
        Campo("Layer da hachura", _cfgLayer, "Prefixo do layer das hachuras; cada solução ganha o seu (PAV-SOL-A...).");
        Campo("Transparency (%)", _cfgTransp, "Transparency das hachuras, de 0 a 90.");
        g.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        _cfgResumo.Foreground = T.Muted; _cfgResumo.TextWrapping = SW.TextWrapping.Wrap; _cfgResumo.Margin = new SW.Thickness(0, 8, 0, 0);
        WC.Grid.SetRow(_cfgResumo, linha); WC.Grid.SetColumnSpan(_cfgResumo, 3); g.Children.Add(_cfgResumo);
        var rolagem = new WC.ScrollViewer { VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto, Content = g };
        return Vista(barra, rolagem);
    }

    // ------------------------------------------------------------------ dados

    private void Status(string texto) => _status.Text = texto;

    private void Recarregar()
    {
        _carregando = true;
        try
        {
            _doc = AcApp.DocumentManager.MdiActiveDocument;
            if (_doc == null)
            {
                _s = null; _desenho.Text = "";
                _lvTrechos.ItemsSource = null; _lvFaixas.ItemsSource = null; _lvSolucoes.ItemsSource = null; _lvPend.ItemsSource = null;
                Status("Nenhum desenho aberto.");
                return;
            }
            _desenho.Text = System.IO.Path.GetFileName(_doc.Name);
            _s = PavSessao.De(_doc);
            PavSessao s = _s;
            PavDados d = s.Dados;
            ModeloPavimento? m = s.Modelo;

            // solucao / limite
            string atual = d.Solucao(s.SolucaoAtual)?.Nome ?? d.Solucoes.FirstOrDefault()?.Nome ?? "";
            s.SolucaoAtual = atual;
            _cbSolucao.Items.Clear();
            foreach (PavSolucao x in d.Solucoes) _cbSolucao.Items.Add(x.Nome);
            _cbSolucao.SelectedItem = atual.Length > 0 ? atual : null;
            _cbLimite.SelectedIndex = s.ModoAtual == PavTrecho.Fatia ? 1 : 0;

            // trechos
            _lvTrechos.ItemsSource = d.Trechos
                .OrderBy(t => t.DeArea ? 999 : t.Faixa).ThenBy(t => t.Inicio)
                .Select(t => new LinhaTrecho(t, t.Id.ToString(Br), t.Solucao, t.AlvoTexto, Estaca.Texto(t.Inicio), Estaca.Texto(t.Fim),
                    (t.Fim - t.Inicio).ToString("0.00", Br), t.Area.ToString("0.0", Br), t.Modo == PavTrecho.Fatia ? "Do bordo existente" : "Faixa inteira"))
                .ToList();

            // faixas e areas
            var linhas = new List<LinhaFaixa>();
            if (m != null)
            {
                foreach (int n in m.NumerosDeFaixa)
                {
                    var ts = m.Faixas.Where(t => t.Numero == n).ToList();
                    double de = ts.Min(t => t.De), ate = ts.Max(t => t.Ate), comp = ts.Sum(t => t.Ate - t.De), area = ts.Sum(t => t.Area.Area);
                    int nt = d.Trechos.Count(t => !t.DeArea && t.Faixa == n);
                    linhas.Add(new LinhaFaixa(n, null, "Faixa", n.ToString(Br), Estaca.Texto(de), Estaca.Texto(ate),
                        (area / Math.Max(1e-6, comp)).ToString("0.00", Br), area.ToString("0.0", Br), nt > 0 ? nt + " trechos" : "", de, ate));
                }
                foreach (AreaAParte a in m.Areas)
                    linhas.Add(new LinhaFaixa(0, a, "Área", a.Codigo, Estaca.Texto(a.De), Estaca.Texto(a.Ate), "", a.Area.Area.ToString("0.0", Br),
                        a.UnidaAFaixa > 0 ? "Unida à faixa " + a.UnidaAFaixa : "Isolada, junto da faixa " + a.FaixaVizinha, a.De, a.Ate));
            }
            _lvFaixas.ItemsSource = linhas;

            // solucoes
            PavSolucao? marcada = (_lvSolucoes.SelectedItem as LinhaSolucao)?.Sol;
            var ls = d.Solucoes.Select(x =>
            {
                var ts = d.Trechos.Where(t => t.Solucao.Equals(x.Nome, StringComparison.CurrentCultureIgnoreCase)).ToList();
                return new LinhaSolucao(x, x.Nome, x.Descricao, x.Cor.ToString(Br), x.Padrao, ts.Count.ToString(Br), ts.Sum(t => t.Area).ToString("0.0", Br));
            }).ToList();
            _lvSolucoes.ItemsSource = ls;
            _lvSolucoes.SelectedItem = ls.FirstOrDefault(l => marcada != null && l.Nome == marcada.Nome);

            // pendencias
            _lvPend.ItemsSource = m == null ? null : m.Pendencias.Select(p => new LinhaPend(p,
                p.Tipo == Cadeia.Guia ? "Bordo" : p.Tipo == Cadeia.Divisa ? "Divisa" : "Faixa",
                Estaca.Texto(p.De), Estaca.Texto(p.Ate), (p.Ate - p.De).ToString("0.0", Br), p.Texto)).ToList();

            CarregarConfig(s);

            if (!s.Configurado) Status("Escolha o Corridor e o Alignment em Configuração.");
            else if (m == null) Status("Desenho ainda não lido: use Faixas > Ler o desenho, ou comece um trecho.");
            else Status($"Faixas {string.Join(", ", m.NumerosDeFaixa)}  ·  {m.Areas.Count} áreas à parte  ·  {m.Pendencias.Count} pendências  ·  " +
                $"{d.Trechos.Count} trechos, {d.Trechos.Sum(t => t.Area).ToString("0.0", Br)} m²");
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Painel: falha ao recarregar", ex);
            Status("Não foi possível ler os dados deste desenho (detalhe no log, Ctrl+Shift+L).");
        }
        finally { _carregando = false; }
    }

    private static string Juntar(IEnumerable<string> l) => string.Join("; ", l);
    private static List<string> Separar(string t)
        => t.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    private void CarregarConfig(PavSessao s)
    {
        PavConfig c = s.Dados.Config;
        // nao troca o que o usuario esta digitando: so recarrega quando a aba nao esta aberta ou o desenho mudou
        if (_categoria == Config && ReferenceEquals(_cfgCorridor.Tag, s) && IsKeyboardFocusWithin) { Resumo(s); return; }
        _cfgCorridor.Tag = s;
        try
        {
            PavInventario inv;
            using (_doc!.LockDocument()) inv = PavimentoReader.Inventario(_doc.Database);
            _cfgCorridor.Items.Clear(); foreach (string n in inv.Corridors) _cfgCorridor.Items.Add(n);
            _cfgAlignment.Items.Clear(); foreach (string n in inv.Alignments) _cfgAlignment.Items.Add(n);
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: lista de Corridors/Alignments: " + ex.Message); }
        _cfgCorridor.SelectedItem = c.Corridor.Length > 0 && _cfgCorridor.Items.Contains(c.Corridor) ? c.Corridor : null;
        _cfgAlignment.SelectedItem = c.Alignment.Length > 0 && _cfgAlignment.Items.Contains(c.Alignment) ? c.Alignment : null;
        _cfgLink.Text = Juntar(c.CodesPavimento); _cfgGuia.Text = Juntar(c.CodesGuia);
        _cfgDivisa.Text = Juntar(c.LayersDivisa); _cfgIgnorar.Text = Juntar(c.LayersIgnorar); _cfgExistente.Text = Juntar(c.LayersExistente);
        _cfgVao.Text = c.ToleranciaVao.ToString("0.##", Br); _cfgLargura.Text = c.LarguraMinFaixa.ToString("0.##", Br);
        _cfgDivisaMin.Text = c.DivisaMin.ToString("0.##", Br); _cfgLayer.Text = c.LayerHachura; _cfgTransp.Text = c.Transparencia.ToString(Br);
        Resumo(s);
    }

    private void Resumo(PavSessao s)
    {
        PavLeitura? l = s.Leitura;
        _cfgResumo.Text = l == null ? "" :
            $"Última leitura: {l.Secoes} seções, {l.Quads} quadros de pavimento, {l.Guias} linhas de bordo, {l.Divisas} divisas, " +
            $"{l.Existente} linhas de bordo existente, {l.Xrefs} xrefs" + (l.CorridorPorReferencia ? ", Corridor por data shortcut." : ".") +
            (l.Avisos.Count > 0 ? "\n" + string.Join("\n", l.Avisos) : "");
    }

    private static bool Num(string t, out double v)
        => double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private bool GravarConfig()
    {
        if (_s == null || _doc == null) return false;
        if (!ReferenceEquals(_doc, AcApp.DocumentManager.MdiActiveDocument)) { Recarregar(); Status("O desenho ativo mudou; confira e grave de novo."); return false; }
        if (!Num(_cfgVao.Text, out double vao) || vao < 0 || vao > 50) { Status("Gap tolerance inválida (0 a 50 m)."); _cfgVao.Focus(); return false; }
        if (!Num(_cfgLargura.Text, out double larg) || larg < 0.5 || larg > 6) { Status("Largura mínima da faixa inválida (0,5 a 6 m)."); _cfgLargura.Focus(); return false; }
        if (!Num(_cfgDivisaMin.Text, out double dmin) || dmin < 0 || dmin > 500) { Status("Comprimento mínimo da divisa inválido (0 a 500 m)."); _cfgDivisaMin.Focus(); return false; }
        if (!Num(_cfgTransp.Text, out double tr) || tr < 0 || tr > 90) { Status("Transparency inválida (0 a 90)."); _cfgTransp.Focus(); return false; }
        if (Separar(_cfgLink.Text).Count == 0 || Separar(_cfgGuia.Text).Count == 0) { Status("Informe o Link code e o Feature line code."); return false; }
        PavConfig c = _s.Dados.Config;
        c.Corridor = _cfgCorridor.SelectedItem as string ?? "";
        c.Alignment = _cfgAlignment.SelectedItem as string ?? "";
        c.CodesPavimento = Separar(_cfgLink.Text); c.CodesGuia = Separar(_cfgGuia.Text);
        c.LayersDivisa = Separar(_cfgDivisa.Text); c.LayersIgnorar = Separar(_cfgIgnorar.Text); c.LayersExistente = Separar(_cfgExistente.Text);
        c.ToleranciaVao = vao; c.LarguraMinFaixa = larg; c.DivisaMin = dmin; c.Transparencia = (int)Math.Round(tr);
        c.LayerHachura = _cfgLayer.Text.Trim().Length == 0 ? "PAV-SOL" : _cfgLayer.Text.Trim();
        if (!Salvar()) return false;
        _cfgCorridor.Tag = null;
        Status("Configuração gravada no desenho.");
        return true;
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
            Status("Não foi possível gravar no desenho (detalhe no log, Ctrl+Shift+L).");
            return false;
        }
    }

    // ------------------------------------------------------------------ solucoes

    private void PreencherSolucao(PavSolucao x)
    {
        _solNome.Text = x.Nome; _solDesc.Text = x.Descricao; _solCor.Text = x.Cor.ToString(Br);
        _solPadrao.Text = x.Padrao; _solEscala.Text = x.Escala.ToString("0.###", Br); _solAngulo.Text = x.Angulo.ToString("0.#", Br);
    }

    private void EscolherCor()
    {
        try
        {
            int.TryParse(_solCor.Text.Trim(), out int atual);
            var dlg = new Autodesk.AutoCAD.Windows.ColorDialog
            {
                Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, (short)Math.Clamp(atual, 1, 255)),
                IncludeByBlockByLayer = false,
            };
            if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            if (dlg.Color.IsByAci) _solCor.Text = dlg.Color.ColorIndex.ToString(Br);
            else Status("Escolha uma cor da aba Index Color (ACI).");
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Painel: janela de cor: " + ex.Message); }
    }

    private void GravarSolucao()
    {
        if (_s == null) return;
        string nome = _solNome.Text.Trim();
        if (nome.Length == 0) { Status("Dê um nome à solução."); _solNome.Focus(); return; }
        if (!int.TryParse(_solCor.Text.Trim(), out int cor) || cor < 1 || cor > 255) { Status("Cor inválida (ACI de 1 a 255)."); _solCor.Focus(); return; }
        if (!Num(_solEscala.Text, out double esc) || esc <= 0) { Status("Scale inválida."); _solEscala.Focus(); return; }
        if (!Num(_solAngulo.Text, out double ang)) { Status("Angle inválido."); _solAngulo.Focus(); return; }
        PavDados d = _s.Dados;
        PavSolucao? marcada = (_lvSolucoes.SelectedItem as LinhaSolucao)?.Sol;
        PavSolucao? mesmoNome = d.Solucao(nome);
        if (mesmoNome != null && !ReferenceEquals(mesmoNome, marcada)) { Status("Já existe uma solução com esse nome."); return; }
        bool aparencia = false;
        if (marcada == null) { marcada = new PavSolucao(); d.Solucoes.Add(marcada); }
        else
        {
            aparencia = marcada.Cor != cor || marcada.Padrao != _solPadrao.Text.Trim() || marcada.Escala != esc || marcada.Angulo != ang || marcada.Nome != nome;
            if (marcada.Nome != nome)
            {
                foreach (PavTrecho t in d.Trechos.Where(t => t.Solucao.Equals(marcada.Nome, StringComparison.CurrentCultureIgnoreCase))) t.Solucao = nome;
                if (_s.SolucaoAtual == marcada.Nome) _s.SolucaoAtual = nome;
            }
        }
        marcada.Nome = nome; marcada.Descricao = _solDesc.Text.Trim(); marcada.Cor = cor;
        marcada.Padrao = _solPadrao.Text.Trim().Length == 0 ? "SOLID" : _solPadrao.Text.Trim().ToUpperInvariant();
        marcada.Escala = esc; marcada.Angulo = ang;
        if (!Salvar()) return;
        var usados = d.Trechos.Where(t => t.Solucao.Equals(nome, StringComparison.CurrentCultureIgnoreCase)).Select(t => t.Id).ToList();
        Recarregar();
        Status("Solução gravada.");
        if (aparencia && usados.Count > 0)
            Acao((doc, s) =>
            {
                if (PavimentoCommands.Garantir(s, doc.Editor))
                    PavimentoCommands.Redesenhar(doc, s, s.Dados.Trechos.Where(t => usados.Contains(t.Id)));
            });
    }

    private void RemoverSolucao()
    {
        if (_s == null || _lvSolucoes.SelectedItem is not LinhaSolucao l) { Status("Marque a solução na lista."); return; }
        if (_s.Dados.Trechos.Any(t => t.Solucao.Equals(l.Sol.Nome, StringComparison.CurrentCultureIgnoreCase)))
        { Status("Há trechos com esta solução: apague os trechos antes."); return; }
        _s.Dados.Solucoes.Remove(l.Sol);
        if (Salvar()) { Recarregar(); Status("Solução removida."); }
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
        doc.SendStringToExecute("\x03\x03" + comando + " ", true, false, true);
        try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); }
        catch (System.Exception) { /* o comando roda mesmo sem foco */ }
    }

    private void ZoomEstacas(double de, double ate, double oMin, double oMax)
    {
        ModeloPavimento? m = _s?.Modelo;
        if (m == null) { Status("Leia o desenho primeiro (Faixas > Ler o desenho)."); return; }
        double folga = Math.Max(5, 0.15 * (ate - de));
        var pts = new List<Pt>();
        for (double x = de - folga; x <= ate + folga + 1e-6; x += Math.Max(1, (ate - de + 2 * folga) / 20))
        { pts.Add(m.Eixo.Ponto(x, oMin - 3)); pts.Add(m.Eixo.Ponto(x, oMax + 3)); }
        double x1 = pts.Min(p => p.X), x2 = pts.Max(p => p.X), y1 = pts.Min(p => p.Y), y2 = pts.Max(p => p.Y);
        Acao((doc, _) =>
        {
            using AcadDb.ViewTableRecord v = doc.Editor.GetCurrentView();
            // janela em coordenadas do mundo; vale para vista em planta sem giro (o caso normal de trabalho)
            v.CenterPoint = new Autodesk.AutoCAD.Geometry.Point2d(0.5 * (x1 + x2) - v.Target.X, 0.5 * (y1 + y2) - v.Target.Y);
            double razao = v.Width / Math.Max(1e-9, v.Height);
            double h = Math.Max(y2 - y1, (x2 - x1) / Math.Max(1e-9, razao));
            v.Height = h; v.Width = h * razao;
            doc.Editor.SetCurrentView(v);
        });
    }

    private void ZoomTrecho(PavTrecho t)
    {
        ModeloPavimento? m = _s?.Modelo;
        if (m == null) { Status("Leia o desenho primeiro (Faixas > Ler o desenho)."); return; }
        double oMin = -8, oMax = 8;
        if (!t.DeArea)
        {
            var ts = m.Faixas.Where(x => x.Numero == t.Faixa && x.De < t.Fim && x.Ate > t.Inicio).ToList();
            if (ts.Count > 0)
            {
                double meio = 0.5 * (t.Inicio + t.Fim);
                oMin = ts.Min(x => x.AfastEsq(Math.Clamp(meio, x.De, x.Ate))); oMax = ts.Max(x => x.AfastDir(Math.Clamp(meio, x.De, x.Ate)));
            }
        }
        else { oMin = t.AreaAfast - 8; oMax = t.AreaAfast + 8; }
        ZoomEstacas(t.Inicio, t.Fim, oMin, oMax);
    }

    private void ZoomFaixa(LinhaFaixa l)
    {
        if (l.AreaObj != null) ZoomEstacas(l.De, l.Ate, l.AreaObj.AfastMin, l.AreaObj.AfastMax);
        else ZoomEstacas(l.De, Math.Min(l.Ate, l.De + 120), -15, 15);
    }

    private void ZoomPend(Pendencia p) => ZoomEstacas(p.De, p.Ate, p.Afast - 4, p.Afast + 4);

    // ------------------------------------------------------------------ ajuda

    private void Ajuda()
    {
        string texto = _categoria switch
        {
            Trechos =>
                "TRECHOS\n\n" +
                "Novo trecho (C3DPAVTRECHO): escolha a Solução e o Limite, clique em Novo trecho e, no desenho:\n" +
                "  1. os números das faixas aparecem na vista; passe o cursor (a faixa acende) e clique nela;\n" +
                "  2. clique o início e o fim. A área fecha ao vivo enquanto o cursor anda;\n" +
                "  3. para digitar a estaca em vez de clicar, use a opção Estaca (27+15,40 ou 555,40m).\n" +
                "O comando continua pedindo a próxima faixa; Enter termina.\n\n" +
                "Limite: Faixa inteira vai da divisa ao bordo do pavimento. Do bordo existente pega só a parte nova, " +
                "entre o bordo existente do cadastro e o bordo do pavimento (implantação de alargamento).\n\n" +
                "Área à parte (boca de rua, abertura de canteiro, esquina): clique nela e escolha Inteira, Trecho ou Unir.\n\n" +
                "Apagar pede confirmação e U desfaz. Duplo clique na lista dá zoom no trecho.",
            Faixas =>
                "FAIXAS\n\n" +
                "As faixas são as tiras de pavimento entre as divisas da sinalização (xref) e o bordo do pavimento do Corridor. " +
                "O que é pavimento e não é faixa vira área à parte (A1, A2...).\n\n" +
                "Ler o desenho (C3DPAVRELER): lê de novo o Corridor e os xrefs. O Corridor nunca é alterado nem reconstruído.\n" +
                "Numerar (C3DPAVNUMERAR): clique na faixa e informe o número; os trechos já lançados acompanham.\n" +
                "Unir área (C3DPAVUNIR): a faixa passa a abranger a área (limpa-rodas, abertura de canteiro); 0 isola de novo.\n\n" +
                "Faixas adicionais curtas (conversão, baia) recebem os números depois das principais.",
            Solucoes =>
                "SOLUÇÕES\n\n" +
                "Cada solução tem nome, descrição e a aparência da hachura (cor ACI, Hatch pattern, Scale, Angle). " +
                "As hachuras ficam num layer por solução.\n\n" +
                "Marque uma linha para editar e clique em Gravar; Nova limpa os campos. " +
                "Mudou a aparência de uma solução em uso: as hachuras dela são redesenhadas.",
            Pendencias =>
                "PENDÊNCIAS\n\n" +
                "Onde uma divisa ou o bordo não tem linha (travessia de pedestres, cruzamento, boca de rua), o plugin liga as pontas: " +
                "a divisa segue o eixo e o bordo segue paralelo à divisa vizinha. Vãos acima da Gap tolerance ficam nesta lista para conferência.\n\n" +
                "Duplo clique dá zoom no local.",
            _ =>
                "CONFIGURAÇÃO\n\n" +
                "Corridor: o do projeto (por data shortcut também). Alignment: o do centro da via, referência das estacas.\n" +
                "Link code: topo do pavimento. Feature line code: bordo do pavimento. Os nomes mudam entre o Civil 3D Metric e o Brasil " +
                "(Pave1 = PAVIMENTO1, Flange = GUIA): deixe os dois, separados por ponto e vírgula.\n" +
                "Layers: nomes dentro dos xrefs, sem o prefixo do xref; aceitam * e ?. O botão Selecionar pega o layer de uma linha clicada.\n\n" +
                "Tudo fica gravado no próprio DWG.",
        };
        SW.MessageBox.Show(this, texto, "Ajuda - " + Title, SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
    }
}
