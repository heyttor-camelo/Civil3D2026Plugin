using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Janela do mapa-chave (C3DMAPACHAVE > Janela): tudo num lugar so. Previa desenhada na janela, com
/// rotacao e encaixe (zoom e arrastar) ao vivo, titulo e seta do norte arrastaveis, e botoes para a
/// base, o corredor, a mascara, a espessura e o lugar no papel (esses pedem cliques no desenho: a
/// janela fecha, o comando faz a pergunta e a janela volta com os ajustes que estavam nela).
/// A previa usa a mesma conta de encaixe do desenho (LayoutKeyMap.Encaixe).
/// </summary>
internal static class KeyMapJanela
{
    private const string Mod = "Layouts";

    /// <summary>Ajustes da janela ainda nao aplicados nas pranchas.</summary>
    private sealed class Ajuste
    {
        public double Rot, Zoom = 1, PanX, PanY, TitX = -1, TitY = -1, NorX = -1, NorY = -1;
        public bool Norte, LayersOriginais = true;
        /// <summary>Numeracao das folhas: numero/total proprios do mapa ou nome da aba; total (0 = automatico), algarismos e inicio.</summary>
        public bool NomeAba;
        public int TotalManual, Digitos = 2, Inicio = 1;

        /// <summary>Cor da hachura que marca a folha (ACI e RGB; Rgb -1 = usa o ACI). CorMudou = escolhida nesta janela.</summary>
        public short CorAci = 1;
        public int CorRgb = -1;
        public bool CorMudou;

        /// <summary>Cor RGB da base toda (-1 = cores dos objetos) e por layer.</summary>
        public int CorBase = -1;
        public Dictionary<string, int> CoresLayer = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> TranspLayer = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> EspLayer = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Numeros de folha arrastados na previa (nome do layout -> posicao no Model) e pedido de voltar ao padrao.</summary>
        public Dictionary<string, Point2d> Textos = new(StringComparer.OrdinalIgnoreCase);
        public bool LimparTextos;

        public static Ajuste De(KeyMapConfig c) => new()
        {
            Rot = Normalizar(c.Rotacao), Zoom = Math.Clamp(c.Tamanho, ZoomMin, ZoomMax), PanX = c.PanX, PanY = c.PanY,
            TitX = c.TitX, TitY = c.TitY, NorX = c.NorX, NorY = c.NorY, Norte = c.Norte,
            NomeAba = c.NomeAba, TotalManual = c.TotalManual, Digitos = c.Digitos, Inicio = c.Inicio,
            LayersOriginais = c.LayersOriginais, CorAci = c.CorDestaque, CorRgb = c.CorDestaqueRgb,
            CorBase = c.CorBaseRgb, CoresLayer = new Dictionary<string, int>(c.CoresLayer, StringComparer.OrdinalIgnoreCase),
            TranspLayer = new Dictionary<string, int>(c.TranspLayer, StringComparer.OrdinalIgnoreCase),
            EspLayer = new Dictionary<string, int>(c.EspLayer, StringComparer.OrdinalIgnoreCase)
        };

        public void Passar(KeyMapConfig c)
        {
            c.Rotacao = Rot; c.Tamanho = Zoom; c.PanX = PanX; c.PanY = PanY;
            c.TitX = TitX; c.TitY = TitY; c.NorX = NorX; c.NorY = NorY; c.Norte = Norte;
            c.NomeAba = NomeAba; c.TotalManual = TotalManual; c.Digitos = Digitos; c.Inicio = Inicio;
            c.LayersOriginais = LayersOriginais;
            c.CorBaseRgb = CorBase;
            c.CoresLayer.Clear();
            foreach (KeyValuePair<string, int> kv in CoresLayer)
                c.CoresLayer[kv.Key] = kv.Value;
            c.TranspLayer.Clear();
            foreach (KeyValuePair<string, int> kv in TranspLayer)
                c.TranspLayer[kv.Key] = kv.Value;
            c.EspLayer.Clear();
            foreach (KeyValuePair<string, int> kv in EspLayer)
                c.EspLayer[kv.Key] = kv.Value;
            if (LimparTextos)
            {
                c.PosTexto.Clear();
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.PosTexto.Clear();
            }
            // Numero arrastado na janela vale para todas as pranchas, inclusive as de aparencia propria.
            foreach (KeyValuePair<string, Point2d> kv in Textos)
            {
                c.PosTexto[kv.Key] = kv.Value;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.PosTexto[kv.Key] = kv.Value;
            }
            if (CorMudou)
            {
                // Cor escolhida na janela vale para todas as pranchas, inclusive as de aparencia propria.
                c.CorDestaque = CorAci;
                c.CorDestaqueRgb = CorRgb;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                {
                    e.CorDestaque = CorAci;
                    e.CorDestaqueRgb = CorRgb;
                }
            }
        }
    }

    private const double ZoomMin = 0.25, ZoomMax = 8;

    /// <summary>Ajustes guardados enquanto a janela fecha para uma pergunta no desenho (mesmo desenho).</summary>
    private static Ajuste? _pendente;
    private static Document? _pendenteDoc;

    /// <summary>Janela aberta (sem travar o AutoCAD nem o explorador de pranchas) e acao pedida por ela.</summary>
    private static SW.Window? _aberta;
    private static Document? _abertaDoc;
    private static string _acao = "";

    /// <summary>Acao que a janela pediu ao fechar ("Base", "Mascara"...); "" = nenhuma. Le e limpa.</summary>
    public static string TirarAcao()
    {
        string a = _acao;
        _acao = "";
        return a;
    }

    /// <summary>A base ou a mascara mudou: os ajustes guardados voltam ao encaixe automatico (zoom 100 %, centrado).</summary>
    public static void Reenquadrar()
    {
        if (_pendente is null)
            return;
        _pendente.Zoom = 1;
        _pendente.PanX = 0;
        _pendente.PanY = 0;
    }

    /// <summary>
    /// "Espessura", "Area", "Vista") fecham a janela e rodam C3DMAPACHAVE Janela, que pergunta e reabre.
    /// "Espessura", "Area") para o comando executar e reabrir a janela; "" = fechou.
    /// </summary>
    public static void Abrir(Document doc)
    {
        if (_aberta is not null)
        {
            if (ReferenceEquals(_abertaDoc, doc))
            {
                _aberta.Activate();
                return;
            }
            _aberta.Close();
        }
        LayoutKeyMap.DadosPrevia? d = LayoutKeyMap.LerPrevia(doc, out string erro);
        if (d is null)
        {
            doc.Editor.WriteMessage("\n[Mapa-chave] " + erro);
            _pendente = null;
            return;
        }

        KeyMapConfig cfg = d.Cfg;
        Ajuste aj = _pendente is not null && ReferenceEquals(_pendenteDoc, doc) ? _pendente : Ajuste.De(cfg);
        _pendente = null;
        _pendenteDoc = null;

        // Janela de opcoes: sempre clara (pedido de 18/12/2026); a previa continua com o fundo de desenho.
        ToolTheme t = ToolTheme.Light;
        var w = new SW.Window
        {
            Title = "Mapa-chave",
            FontFamily = new WM.FontFamily("Segoe UI"),
            FontSize = 12,
            Width = 1040,
            Height = 720,
            MinWidth = 760,
            MinHeight = 520,
            ShowInTaskbar = false,
            Background = t.Back,
            Foreground = t.Text,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.DockPanel { Margin = new SW.Thickness(10), LastChildFill = true };

        // ---- Lateral: controles
        var lado = new WC.StackPanel { Width = 280, Margin = new SW.Thickness(10, 0, 4, 0) };
        var rolagem = new WC.ScrollViewer { Content = lado, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto };
        // Botoes finais fixos embaixo da lateral: ficam sempre visiveis, mesmo com a janela baixa.
        var rodape = new WC.StackPanel { Width = 280, Margin = new SW.Thickness(10, 4, 4, 0) };
        var coluna = new WC.DockPanel { LastChildFill = true };
        WC.DockPanel.SetDock(rodape, WC.Dock.Bottom);
        coluna.Children.Add(rodape);
        coluna.Children.Add(rolagem);
        WC.DockPanel.SetDock(coluna, WC.Dock.Right);
        raiz.Children.Add(coluna);

        WC.TextBlock Titulo(string texto) => new() { Text = texto, FontWeight = SW.FontWeights.SemiBold, Foreground = t.Text, Margin = new SW.Thickness(0, 10, 0, 4) };
        WC.TextBlock Dica(string texto) => new() { Text = texto, TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Muted, Margin = new SW.Thickness(0, 3, 0, 0) };
        WC.Button Botao(string texto, string dica) => new() { Content = texto, Padding = new SW.Thickness(8, 3, 8, 3), Margin = new SW.Thickness(0, 0, 4, 4), ToolTip = dica };

        // Conteudo: o que precisa de clique no desenho fecha a janela, pergunta e volta.
        lado.Children.Add(Titulo("Conteudo"));
        var grade = new WC.Primitives.UniformGrid { Columns = 2 };
        WC.Button bBase = Botao("Base...", "Escolhe no Model os objetos que formam o mapa. A janela fecha para a selecao e volta em seguida.");
        WC.Button bCor = Botao("Corredor...", "Escolhe quais feature lines e hachuras do corredor entram no mapa.");
        WC.Button bMasc = Botao("Mascara...", (cfg.TemMascara ? "Mascara definida. " : "") + "Area delimitadora: so o que esta dentro do contorno aparece e o mapa se encaixa nele. Selecionar polilinha, desenhar ou limpar.");
        WC.Button bEsp = Botao("Lineweight...", "Espessura das linhas da base e do contorno das folhas.");
        WC.Button bLugar = Botao("Posicao no papel...", "Dois cantos no papel: a regiao da prancha onde o mapa fica, igual em todas as pranchas.");
        WC.Button bVista = Botao(string.IsNullOrEmpty(cfg.VistaVp) ? "Vista: Model..." : "Vista: viewport...", "Vista que a base copia: Model ou uma viewport (clique na borda dela). Layers desligadas/congeladas (e congeladas so na viewport) ficam fora do mapa e as cores trocadas na viewport valem. Depois ajuste as cores aqui.");
        foreach (WC.Button b in new[] { bBase, bCor, bMasc, bEsp, bLugar, bVista })
            grade.Children.Add(b);
        lado.Children.Add(grade);
        string resumo = $"{cfg.Base.Count(i => !i.IsNull && !i.IsErased)} objeto(s) na base" +
                        (cfg.CorEscolhido ? $"; corredor com {cfg.CorPontos.Count} feature line(s) e {cfg.CorLinks.Count + cfg.CorShapes.Count} hachura(s)" : "") +
                        $"; {d.Folhas.Count} folha(s).";
        lado.Children.Add(Dica(resumo));
        var cLayers = new WC.CheckBox { Content = "Manter layers e cores originais", IsChecked = aj.LayersOriginais, Foreground = t.Text, Margin = new SW.Thickness(0, 6, 0, 0),
            ToolTip = "Marcado: cada objeto da base fica na layer e na cor dele no Model; feature lines do corredor na layer e na cor do estilo delas. Desmarcado: tudo numa layer so (MAPA_CHAVE_BASE), com a cor da layer." };
        lado.Children.Add(cLayers);
        // ---- Cores: clique no quadradinho para escolher (RGB); x volta a cor original.
        lado.Children.Add(Titulo("Cores"));
        WS.Rectangle Quadro(string dica) => new() { Width = 26, Height = 16, Stroke = t.Line, StrokeThickness = 1, Margin = new SW.Thickness(0, 0, 6, 0), VerticalAlignment = SW.VerticalAlignment.Center, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = dica };
        WC.Button Limpar(string dica) => new() { Content = "x", Padding = new SW.Thickness(5, 0, 5, 0), Margin = new SW.Thickness(4, 0, 0, 0), VerticalAlignment = SW.VerticalAlignment.Center, ToolTip = dica };
        WC.DockPanel Linha(WS.Rectangle q, string texto, WC.Button? x)
        {
            var dp = new WC.DockPanel { Margin = new SW.Thickness(0, 2, 0, 2) };
            WC.DockPanel.SetDock(q, WC.Dock.Left);
            dp.Children.Add(q);
            if (x is not null)
            {
                WC.DockPanel.SetDock(x, WC.Dock.Right);
                dp.Children.Add(x);
            }
            dp.Children.Add(new WC.TextBlock { Text = texto, Foreground = t.Text, VerticalAlignment = SW.VerticalAlignment.Center, TextTrimming = SW.TextTrimming.CharacterEllipsis, ToolTip = texto });
            return dp;
        }
        var amostra = Quadro("Cor da hachura que marca a folha da prancha. Clique para escolher (indice ou RGB).");
        var bCorDest = new WC.Button { Visibility = SW.Visibility.Collapsed };
        lado.Children.Add(Linha(amostra, "Destaque da folha", null));
        var qBase = Quadro("Uma cor para toda a base. Clique para escolher (RGB).");
        var xBase = Limpar("Volta as cores dos objetos.");
        lado.Children.Add(Linha(qBase, "Base toda", xBase));
        // Lista de layers: Shift/Ctrl seleciona varias; os botoes valem para as selecionadas.
        lado.Children.Add(new WC.TextBlock { Text = "Por layer", Foreground = t.Muted, Margin = new SW.Thickness(0, 4, 0, 2), ToolTip = "Vale sobre a base toda. Shift/Ctrl seleciona varias." });
        var barraSel = new WC.WrapPanel { Margin = new SW.Thickness(0, 0, 0, 2) };
        var bTodas = new WC.Button { Content = "Selecionar todas", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Seleciona todas as layers da lista (Ctrl+A na lista tambem)." };
        var cPorBase = new WC.Primitives.ToggleButton { Content = "Separar por base", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Mostra as layers separadas por objeto da base (xref, bloco, corredor). A cor/transparencia continua valendo para a layer inteira." };
        barraSel.Children.Add(bTodas);
        barraSel.Children.Add(cPorBase);
        lado.Children.Add(barraSel);
        var barraLote = new WC.WrapPanel { Margin = new SW.Thickness(0, 0, 0, 4) };
        var bCorLote = new WC.Button { Content = "Cor...", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Escolhe uma cor (RGB) e aplica em todas as layers selecionadas." };
        var tTransp = new WC.TextBox { Width = 40, Text = "50", Margin = new SW.Thickness(0, 0, 2, 2), VerticalContentAlignment = SW.VerticalAlignment.Center, ToolTip = "Transparencia em % (0 a 90)." };
        var bTranspLote = new WC.Button { Content = "Transparency", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Aplica a transparencia digitada (0 a 90 %) nas layers selecionadas. 0 tira a transparencia." };
        var bOrigLote = new WC.Button { Content = "Originais", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Volta a cor, a transparencia e a espessura originais das layers selecionadas." };
        var cEsp = new WC.ComboBox { Width = 64, Margin = new SW.Thickness(0, 0, 2, 2), ToolTip = "Espessura de linha em mm." };
        foreach (LineWeight lwv in Enum.GetValues(typeof(LineWeight)).Cast<LineWeight>().Where(v => (int)v >= 0).Distinct().OrderBy(v => (int)v))
            cEsp.Items.Add(new WC.ComboBoxItem { Content = ((int)lwv / 100.0).ToString("0.00", System.Globalization.CultureInfo.CurrentCulture), Tag = (int)lwv });
        cEsp.SelectedIndex = Math.Max(0, cEsp.Items.Cast<WC.ComboBoxItem>().ToList().FindIndex(i => (int)i.Tag == 35));
        var bEspLote = new WC.Button { Content = "Lineweight", Padding = new SW.Thickness(6, 1, 6, 1), Margin = new SW.Thickness(0, 0, 4, 2), ToolTip = "Aplica a espessura escolhida (mm) nas layers selecionadas. Vale sobre a espessura da base toda." };
        barraLote.Children.Add(bCorLote);
        barraLote.Children.Add(tTransp);
        barraLote.Children.Add(bTranspLote);
        barraLote.Children.Add(cEsp);
        barraLote.Children.Add(bEspLote);
        barraLote.Children.Add(bOrigLote);
        lado.Children.Add(barraLote);
        var listaLayers = new WC.ListBox
        {
            SelectionMode = WC.SelectionMode.Extended,
            MaxHeight = 240,
            Background = WM.Brushes.Transparent,
            BorderBrush = t.Line,
            Foreground = t.Text,
            HorizontalContentAlignment = SW.HorizontalAlignment.Stretch
        };
        WC.ScrollViewer.SetHorizontalScrollBarVisibility(listaLayers, WC.ScrollBarVisibility.Disabled);
        lado.Children.Add(listaLayers);
        if (d.CorredoresSemEscolha > 0)
            lado.Children.Add(new WC.TextBlock { Text = "Corredor sem feature lines escolhidas.", ToolTip = "O corredor da base so aparece depois de escolher as feature lines e hachuras em Corredor...", TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Accent, Margin = new SW.Thickness(0, 4, 0, 0) });
        if (!cfg.TemCaixa)
            lado.Children.Add(new WC.TextBlock { Text = "Posicao no papel nao definida.", ToolTip = "A previa usa uma caixa de 120 x 90 ate escolher a posicao no papel.", TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Accent, Margin = new SW.Thickness(0, 4, 0, 0) });

        lado.Children.Add(Titulo("Rotacao"));
        var sRot = new WC.Slider { Minimum = -180, Maximum = 180, Value = aj.Rot, SmallChange = 0.5, LargeChange = 15, TickFrequency = 45, TickPlacement = WC.Primitives.TickPlacement.BottomRight, ToolTip = "Gira o mapa no papel (graus, anti-horario). Setas do teclado: 0,5 grau." };
        var tRot = new WC.TextBox { Width = 70, Margin = new SW.Thickness(0, 0, 6, 0), ToolTip = "Angulo em graus; Enter aplica na previa." };
        var linhaRot = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 4, 0, 0) };
        var bZero = new WC.Button { Content = "0", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(0, 0, 6, 0), ToolTip = "Norte do Model para cima." };
        var bVp = new WC.Button { Content = "Viewport", Padding = new SW.Thickness(8, 1, 8, 1), IsEnabled = d.GiroViewport.HasValue, ToolTip = d.GiroViewport.HasValue ? $"Gira o mapa como a maior viewport do layout atual ({d.GiroViewport.Value:0.##} graus)." : "Abra um layout com viewport de planta para usar o giro dela." };
        linhaRot.Children.Add(tRot);
        linhaRot.Children.Add(new WC.TextBlock { Text = "graus", Foreground = t.Muted, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 10, 0) });
        linhaRot.Children.Add(bZero);
        linhaRot.Children.Add(bVp);
        lado.Children.Add(sRot);
        lado.Children.Add(linhaRot);

        lado.Children.Add(Titulo("Encaixe"));
        var sZoom = new WC.Slider { Minimum = ZoomMin * 100, Maximum = ZoomMax * 100, Value = aj.Zoom * 100, SmallChange = 1, LargeChange = 10, ToolTip = "Aproxima ou afasta o mapa dentro do lugar. 100 % = o mapa (ou a mascara) inteiro no lugar." };
        var linhaZoom = new WC.DockPanel { Margin = new SW.Thickness(0, 4, 0, 0) };
        var bEnquadrar = new WC.Button { Content = "Enquadrar", Padding = new SW.Thickness(8, 1, 8, 1), ToolTip = "Volta ao encaixe automatico: mapa inteiro e centrado no lugar." };
        WC.DockPanel.SetDock(bEnquadrar, WC.Dock.Right);
        var tZoom = new WC.TextBlock { Foreground = t.Muted, VerticalAlignment = SW.VerticalAlignment.Center };
        linhaZoom.Children.Add(bEnquadrar);
        linhaZoom.Children.Add(tZoom);
        lado.Children.Add(sZoom);
        lado.Children.Add(linhaZoom);


        lado.Children.Add(Titulo("Titulo e north arrow"));
        var cNorte = new WC.CheckBox { Content = "North arrow", IsChecked = aj.Norte, Foreground = t.Text, ToolTip = "Seta do norte no mapa, girada junto com ele." };
        var bPadrao = new WC.Button { Content = "Posicoes padrao", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(0, 6, 0, 0), HorizontalAlignment = SW.HorizontalAlignment.Left, ToolTip = "Titulo no topo, seta no canto superior direito do lugar e numeros das folhas na posicao automatica." };
        lado.Children.Add(cNorte);
        lado.Children.Add(bPadrao);


        // ---- Numeracao das folhas
        lado.Children.Add(Titulo("Numeracao das folhas"));
        var rPropria = new WC.RadioButton { Content = "Numero e total", GroupName = "kmNum", IsChecked = !aj.NomeAba, Foreground = t.Text,
            ToolTip = "Numera as folhas que aparecem no mapa em sequencia, na ordem das abas (ex. 01/06). Independe da numeracao do carimbo (NP)." };
        var rAba = new WC.RadioButton { Content = "Nome da aba", GroupName = "kmNum", IsChecked = aj.NomeAba, Foreground = t.Text, Margin = new SW.Thickness(0, 2, 0, 0),
            ToolTip = "Cada folha mostra o nome da aba do layout." };
        lado.Children.Add(rPropria);
        lado.Children.Add(rAba);
        var gNum = new WC.Grid { Margin = new SW.Thickness(0, 4, 0, 0) };
        gNum.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        gNum.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        for (int i = 0; i < 3; i++)
            gNum.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        WC.TextBlock Rot(string s, int linha)
        {
            var tb = new WC.TextBlock { Text = s, Foreground = t.Text, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 8, 3) };
            WC.Grid.SetRow(tb, linha);
            gNum.Children.Add(tb);
            return tb;
        }
        Rot("Total", 0);
        Rot("Algarismos", 1);
        Rot("Primeira folha", 2);
        var tTotal = new WC.TextBox { Width = 60, Text = aj.TotalManual > 0 ? aj.TotalManual.ToString(CultureInfo.InvariantCulture) : "", Margin = new SW.Thickness(0, 0, 0, 3),
            ToolTip = "Total de folhas mostrado depois da barra. Vazio = automatico (numero da ultima folha do mapa)." };
        var cDig = new WC.ComboBox { Width = 60, Margin = new SW.Thickness(0, 0, 0, 3), ToolTip = "Quantidade de algarismos: 1 = 1/4, 2 = 01/04, 3 = 001/004." };
        for (int i = 1; i <= 4; i++)
            cDig.Items.Add(i.ToString(CultureInfo.InvariantCulture));
        cDig.SelectedIndex = Math.Clamp(aj.Digitos, 1, 4) - 1;
        var tInicio = new WC.TextBox { Width = 60, Text = aj.Inicio.ToString(CultureInfo.InvariantCulture), Margin = new SW.Thickness(0, 0, 0, 3),
            ToolTip = "Numero da primeira folha na numeracao propria." };
        WC.Grid.SetColumn(tTotal, 1); WC.Grid.SetRow(tTotal, 0);
        WC.Grid.SetColumn(cDig, 1); WC.Grid.SetRow(cDig, 1);
        WC.Grid.SetColumn(tInicio, 1); WC.Grid.SetRow(tInicio, 2);
        gNum.Children.Add(tTotal);
        gNum.Children.Add(cDig);
        gNum.Children.Add(tInicio);
        lado.Children.Add(gNum);
        void LerNumeracao()
        {
            aj.NomeAba = rAba.IsChecked == true;
            aj.TotalManual = int.TryParse(tTotal.Text.Trim(), out int tt) && tt > 0 ? tt : 0;
            aj.Digitos = cDig.SelectedIndex + 1;
            aj.Inicio = int.TryParse(tInicio.Text.Trim(), out int ii) && ii >= 0 ? ii : 1;
        }
        rAba.Click += (_, _) => LerNumeracao();
        rPropria.Click += (_, _) => LerNumeracao();
        cDig.SelectionChanged += (_, _) => LerNumeracao();
        tTotal.LostFocus += (_, _) => LerNumeracao();
        tInicio.LostFocus += (_, _) => LerNumeracao();

        var status = new WC.TextBlock { TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Accent, Margin = new SW.Thickness(0, 10, 0, 0) };
        var bAplicar = new WC.Button { Content = "Aplicar nas pranchas", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 6, 0, 0), IsEnabled = cfg.TemCaixa, ToolTip = "Grava os ajustes e redesenha o mapa-chave em todas as pranchas que o recebem. U desfaz." };
        var bApagar = new WC.Button { Content = "Apagar mapa-chave", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 6, 0, 0), ToolTip = "Apaga o mapa-chave de todas as pranchas. A configuracao (base, corredor, mascara) fica guardada para gerar de novo. U desfaz." };
        var bFechar = new WC.Button { Content = "Fechar", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 6, 0, 0), IsCancel = true, ToolTip = "Fecha sem aplicar os ajustes que ainda nao foram aplicados." };
        var bAjuda = new WC.Button { Content = "?", Width = 26, Padding = new SW.Thickness(0, 2, 0, 2), Margin = new SW.Thickness(0, 6, 0, 0), HorizontalAlignment = SW.HorizontalAlignment.Left, FontWeight = SW.FontWeights.Bold, ToolTip = "Ajuda (F1)" };
        void Ajuda() => SW.MessageBox.Show(w,
            "Conteudo: Base, Corredor, Mascara, Posicao no papel e Vista pedem clique no desenho; a janela fecha, pergunta e volta.\n" +
            "Cores: clique no quadrado para escolher a cor; x volta a original. Por layer: vale sobre a base toda; Shift/Ctrl seleciona varias.\n" +
            "Previa: arraste o mapa para posicionar e use a roda do mouse para aproximar. " +
            (d.Titulo ? "Arraste tambem o texto MAPA CHAVE, a north arrow e os numeros das folhas.\n" : "Arraste tambem a north arrow e os numeros das folhas (esta prancha esta sem titulo no estilo).\n") +
            "Aplicar nas pranchas grava e redesenha o mapa em todas as pranchas que o recebem; Apagar mapa-chave apaga o desenho e guarda a configuracao. U desfaz.",
            "Mapa-chave", SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
        bAjuda.Click += (_, _) => Ajuda();
        rodape.Children.Add(bAjuda);
        rodape.Children.Add(bAplicar);
        rodape.Children.Add(bApagar);
        rodape.Children.Add(bFechar);
        rodape.Children.Add(status);
        // Janela sem modo (modeless): IsCancel nao fecha sozinho, entao Fechar e Esc fecham aqui.
        bFechar.Click += (_, _) => w.Close();
        w.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; w.Close(); }
            if (e.Key == System.Windows.Input.Key.F1) { e.Handled = true; Ajuda(); }
        };

        // ---- Previa
        var borda = new WC.Border { Background = ToolTheme.GraphicBack, BorderBrush = t.Line, BorderThickness = new SW.Thickness(1) };
        var tela = new WC.Canvas { ClipToBounds = true, Background = WM.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll };
        borda.Child = tela;
        raiz.Children.Add(borda);
        w.Content = raiz;

        Vista? vista = null;
        bool lendo = false;
        void Redesenhar()
        {
            if (tela.ActualWidth < 10 || tela.ActualHeight < 10)
                return;
            aj.Passar(cfg);
            vista = Desenhar(tela, d, PincelDestaque(aj, 110), (rgb, layer) => aj.CoresLayer.TryGetValue(layer, out int cl) ? cl : aj.CorBase >= 0 ? aj.CorBase : rgb,
                layer => aj.TranspLayer.TryGetValue(layer, out int tp) ? tp : 0);
            lendo = true;
            tRot.Text = aj.Rot.ToString("0.##", CultureInfo.InvariantCulture);
            tZoom.Text = $"{aj.Zoom * 100:0} %";
            if (Math.Abs(sZoom.Value - aj.Zoom * 100) > 0.5)
                sZoom.Value = aj.Zoom * 100;
            lendo = false;
        }

        sRot.ValueChanged += (_, e) => { aj.Rot = Math.Round(e.NewValue * 2) / 2; Redesenhar(); };
        sZoom.ValueChanged += (_, e) =>
        {
            if (lendo)
                return;
            aj.Zoom = Math.Clamp(Math.Round(e.NewValue) / 100.0, ZoomMin, ZoomMax);
            Redesenhar();
        };
        cNorte.Click += (_, _) => { aj.Norte = cNorte.IsChecked == true; Redesenhar(); };
        cLayers.Click += (_, _) => aj.LayersOriginais = cLayers.IsChecked == true;
        void Amostra() => amostra.Fill = PincelDestaque(aj, 255);
        Amostra();
        amostra.MouseLeftButtonUp += (_, _) => bCorDest.RaiseEvent(new SW.RoutedEventArgs(WC.Primitives.ButtonBase.ClickEvent));

        // Cor original de cada layer na previa (primeira encontrada) para o quadradinho.
        var originais = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in d.Linhas.Concat(d.Areas))
            if (!originais.ContainsKey(it.Layer) || originais[it.Layer] < 0)
                originais[it.Layer] = it.Rgb;
        int? Escolher(int atual)
        {
            try
            {
                var dlg = new Autodesk.AutoCAD.Windows.ColorDialog
                {
                    Color = atual >= 0
                        ? Autodesk.AutoCAD.Colors.Color.FromRgb((byte)(atual >> 16), (byte)(atual >> 8), (byte)atual)
                        : Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 7),
                    IncludeByBlockByLayer = false
                };
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return null;
                Autodesk.AutoCAD.Colors.Color c = dlg.Color;
                if (c.IsByAci)
                {
                    var v = c.ColorValue;
                    return (v.R << 16) | (v.G << 8) | v.B;
                }
                return (c.Red << 16) | (c.Green << 8) | c.Blue;
            }
            catch (System.Exception ex)
            {
                status.Text = "Cor nao escolhida: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): escolha de cor falhou", ex);
                return null;
            }
        }
        var marcadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Layers de cada objeto da base (para "Separar por base").
        var porOrigem = new SortedDictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in d.Linhas.Concat(d.Areas))
        {
            if (!porOrigem.TryGetValue(it.Origem, out SortedSet<string>? ls))
                porOrigem[it.Origem] = ls = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            ls.Add(it.Layer);
        }
        bool lendoLista = false;
        listaLayers.SelectionChanged += (_, _) =>
        {
            if (lendoLista)
                return;
            marcadas.Clear();
            foreach (object o in listaLayers.SelectedItems)
                if (o is WC.ListBoxItem { Tag: string n })
                    marcadas.Add(n);
        };
        void Cores()
        {
            qBase.Fill = aj.CorBase >= 0 ? Pincel(aj.CorBase, 255, CorBase) : null;
            xBase.IsEnabled = aj.CorBase >= 0;
            lendoLista = true;
            listaLayers.Items.Clear();
            IEnumerable<(string? Grupo, IEnumerable<string> Layers)> grupos = cPorBase.IsChecked == true && porOrigem.Count > 0
                ? porOrigem.Select(g => ((string?)g.Key, (IEnumerable<string>)g.Value))
                : new[] { ((string?)null, (IEnumerable<string>)originais.Keys) };
            foreach ((string? grupo, IEnumerable<string> layers) in grupos)
            {
                if (grupo is not null)
                    listaLayers.Items.Add(new WC.ListBoxItem
                    {
                        Content = new WC.TextBlock { Text = grupo, FontWeight = SW.FontWeights.SemiBold, Foreground = t.Accent, TextTrimming = SW.TextTrimming.CharacterEllipsis, ToolTip = grupo },
                        IsEnabled = false,
                        Focusable = false,
                        Margin = new SW.Thickness(0, 4, 0, 0)
                    });
            foreach (string nome in layers)
            {
                var kv = new KeyValuePair<string, int>(nome, originais.TryGetValue(nome, out int orig) ? orig : -1);
                int efetiva = aj.CoresLayer.TryGetValue(nome, out int cl) ? cl : aj.CorBase >= 0 ? aj.CorBase : kv.Value;
                var q = Quadro("Cor dos objetos da layer " + nome + " no mapa. Clique para escolher (RGB).");
                q.Fill = Pincel(efetiva, 255, CorBase);
                var x = Limpar("Volta a cor original desta layer.");
                x.IsEnabled = aj.CoresLayer.ContainsKey(nome);
                q.MouseLeftButtonUp += (_, _) =>
                {
                    if (Escolher(aj.CoresLayer.TryGetValue(nome, out int a) ? a : kv.Value) is int nova)
                    {
                        aj.CoresLayer[nome] = nova;
                        Cores();
                        Redesenhar();
                    }
                };
                x.IsEnabled = aj.CoresLayer.ContainsKey(nome) || aj.TranspLayer.ContainsKey(nome) || aj.EspLayer.ContainsKey(nome);
                x.ToolTip = "Volta a cor, a transparencia e a espessura originais desta layer.";
                x.Click += (_, _) => { aj.CoresLayer.Remove(nome); aj.TranspLayer.Remove(nome); aj.EspLayer.Remove(nome); Cores(); Redesenhar(); };
                var extras = new List<string>();
                if (aj.TranspLayer.TryGetValue(nome, out int tp) && tp > 0)
                    extras.Add($"{tp} %");
                if (aj.EspLayer.TryGetValue(nome, out int lwL))
                    extras.Add((lwL / 100.0).ToString("0.00", System.Globalization.CultureInfo.CurrentCulture) + " mm");
                string rotulo = extras.Count > 0 ? $"{nome}  ({string.Join(", ", extras)})" : nome;
                var item = new WC.ListBoxItem { Content = Linha(q, rotulo, x), Tag = nome, Padding = new SW.Thickness(grupo is null ? 2 : 12, 1, 2, 1) };
                listaLayers.Items.Add(item);
                if (marcadas.Contains(nome))
                    listaLayers.SelectedItems.Add(item);
            }
            }
            lendoLista = false;
        }
        qBase.MouseLeftButtonUp += (_, _) =>
        {
            if (Escolher(aj.CorBase) is int nova)
            {
                aj.CorBase = nova;
                Cores();
                Redesenhar();
            }
        };
        xBase.Click += (_, _) => { aj.CorBase = -1; Cores(); Redesenhar(); };
        bTodas.Click += (_, _) => listaLayers.SelectAll();
        cPorBase.Click += (_, _) => Cores();
        bool TemMarcada()
        {
            if (marcadas.Count > 0)
                return true;
            status.Text = "Selecione uma ou mais layers na lista (Shift/Ctrl).";
            return false;
        }
        bCorLote.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            string primeira = marcadas.First();
            int atual = aj.CoresLayer.TryGetValue(primeira, out int a) ? a : originais.TryGetValue(primeira, out int o) ? o : -1;
            if (Escolher(atual) is not int nova)
                return;
            foreach (string n in marcadas)
                aj.CoresLayer[n] = nova;
            status.Text = $"Cor aplicada em {marcadas.Count} layer(s). Falta \"Aplicar nas pranchas\".";
            Cores();
            Redesenhar();
        };
        bTranspLote.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            if (!int.TryParse(tTransp.Text.Trim().TrimEnd('%'), out int v) || v < 0 || v > 90)
            {
                status.Text = "Transparencia: digite um numero de 0 a 90.";
                return;
            }
            foreach (string n in marcadas)
            {
                if (v == 0)
                    aj.TranspLayer.Remove(n);
                else
                    aj.TranspLayer[n] = v;
            }
            status.Text = $"Transparencia {v} % em {marcadas.Count} layer(s). Falta \"Aplicar nas pranchas\".";
            Cores();
            Redesenhar();
        };
        bEspLote.Click += (_, _) =>
        {
            if (!TemMarcada() || cEsp.SelectedItem is not WC.ComboBoxItem ci)
                return;
            foreach (string n in marcadas)
                aj.EspLayer[n] = (int)ci.Tag;
            status.Text = $"Espessura {ci.Content} mm em {marcadas.Count} layer(s). Falta \"Aplicar nas pranchas\".";
            Cores();
        };
        bOrigLote.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            foreach (string n in marcadas)
            {
                aj.CoresLayer.Remove(n);
                aj.TranspLayer.Remove(n);
                aj.EspLayer.Remove(n);
            }
            Cores();
            Redesenhar();
        };
        Cores();
        bCorDest.Click += (_, _) =>
        {
            try
            {
                var dlg = new Autodesk.AutoCAD.Windows.ColorDialog
                {
                    Color = aj.CorRgb >= 0
                        ? Autodesk.AutoCAD.Colors.Color.FromRgb((byte)(aj.CorRgb >> 16), (byte)(aj.CorRgb >> 8), (byte)aj.CorRgb)
                        : Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aj.CorAci),
                    IncludeByBlockByLayer = false
                };
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return;
                Autodesk.AutoCAD.Colors.Color c = dlg.Color;
                if (c.IsByAci)
                {
                    aj.CorAci = c.ColorIndex;
                    aj.CorRgb = -1;
                }
                else
                {
                    aj.CorRgb = (c.Red << 16) | (c.Green << 8) | c.Blue;
                }
                aj.CorMudou = true;
                Amostra();
                Redesenhar();
            }
            catch (System.Exception ex)
            {
                status.Text = "Cor nao escolhida: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): escolha de cor falhou", ex);
            }
        };
        bZero.Click += (_, _) => sRot.Value = 0;
        bVp.Click += (_, _) => { if (d.GiroViewport is double g) sRot.Value = Normalizar(g); };
        bEnquadrar.Click += (_, _) => { aj.Zoom = 1; aj.PanX = 0; aj.PanY = 0; Redesenhar(); };
        bPadrao.Click += (_, _) => { aj.TitX = aj.TitY = aj.NorX = aj.NorY = -1; aj.Textos.Clear(); aj.LimparTextos = true; Redesenhar(); };
        tRot.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || lendo)
                return;
            if (double.TryParse(tRot.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                sRot.Value = Normalizar(v);
            e.Handled = true;
        };
        tela.SizeChanged += (_, _) => Redesenhar();

        // ---- Mouse na previa: arrastar o mapa, o titulo ou a seta; roda = zoom em torno do cursor.
        int alvo = 0; // 0 nada, 1 mapa, 2 titulo, 3 norte, 4 numero de folha
        string folhaArrastada = "";
        Point2d ultimo = default;
        tela.MouseLeftButtonDown += (_, e) =>
        {
            if (vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            LayoutKeyMap.Encaixe enc = vista.Enc;
            double m = Math.Min(enc.Bw, enc.Bh), alt = m * 0.05, tamN = m * 0.14;
            Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc), pn = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
            LayoutKeyMap.RotuloPrevia? rot = vista.Rotulos.LastOrDefault(r => SobreRotulo(r, p));
            if (aj.Norte && p.GetDistanceTo(pn) < tamN * 0.7)
                alvo = 3;
            else if (rot is not null)
            {
                alvo = 4;
                folhaArrastada = rot.Nome;
            }
            else if (d.Titulo && Math.Abs(p.X - pt.X) < alt * 5 && p.Y < pt.Y + alt * 0.5 && p.Y > pt.Y - alt * 2)
                alvo = 2;
            else
                alvo = 1;
            ultimo = p;
            tela.CaptureMouse();
        };
        tela.MouseMove += (_, e) =>
        {
            if (alvo == 0 || vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            LayoutKeyMap.Encaixe enc = vista.Enc;
            double fx = (p.X - ultimo.X) / Math.Max(1e-9, enc.Bw), fy = (p.Y - ultimo.Y) / Math.Max(1e-9, enc.Bh);
            double x0 = Math.Min(enc.C0.X, enc.C1.X), y0 = Math.Min(enc.C0.Y, enc.C1.Y);
            switch (alvo)
            {
                case 1:
                    aj.PanX = Math.Clamp(aj.PanX + fx, -20, 20);
                    aj.PanY = Math.Clamp(aj.PanY + fy, -20, 20);
                    break;
                case 2:
                {
                    Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc);
                    aj.TitX = Math.Clamp((pt.X - x0) / enc.Bw + fx, 0, 1);
                    aj.TitY = Math.Clamp((pt.Y - y0) / enc.Bh + fy, 0, 1);
                    break;
                }
                case 3:
                {
                    Point2d pn = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
                    aj.NorX = Math.Clamp((pn.X - x0) / enc.Bw + fx, 0, 1);
                    aj.NorY = Math.Clamp((pn.Y - y0) / enc.Bh + fy, 0, 1);
                    break;
                }
                case 4:
                {
                    LayoutKeyMap.RotuloPrevia? rot = vista.Rotulos.FirstOrDefault(r => r.Nome.Equals(folhaArrastada, StringComparison.OrdinalIgnoreCase));
                    if (rot is not null)
                        aj.Textos[folhaArrastada] = enc.Model(new Point2d(rot.Pos.X + p.X - ultimo.X, rot.Pos.Y + p.Y - ultimo.Y));
                    break;
                }
            }
            ultimo = p;
            Redesenhar();
        };
        void Soltar()
        {
            alvo = 0;
            tela.ReleaseMouseCapture();
        }
        tela.MouseLeftButtonUp += (_, _) => Soltar();
        tela.LostMouseCapture += (_, _) => alvo = 0;
        tela.MouseWheel += (_, e) =>
        {
            if (vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            Point2d noModel = vista.Enc.Model(p);
            aj.Zoom = Math.Clamp(aj.Zoom * Math.Pow(1.1, e.Delta / 120.0), ZoomMin, ZoomMax);
            aj.Passar(cfg);
            // Mantem sob o cursor o mesmo ponto do mapa.
            LayoutKeyMap.Encaixe novo = LayoutKeyMap.Encaixe.De(d.CaixaMin, d.CaixaMax, d.Ext, d.Titulo, cfg);
            Point2d q = novo.Papel(noModel);
            aj.PanX = Math.Clamp(aj.PanX + (p.X - q.X) / Math.Max(1e-9, novo.Bw), -20, 20);
            aj.PanY = Math.Clamp(aj.PanY + (p.Y - q.Y) / Math.Max(1e-9, novo.Bh), -20, 20);
            Redesenhar();
            e.Handled = true;
        };

        // ---- Acoes que pedem cliques no desenho: guarda os ajustes, fecha e o comando reabre.
        void Sair(string qual)
        {
            _acao = qual;
            _pendente = aj;
            _pendenteDoc = doc;
            w.Close();
            // A pergunta roda como comando; ao terminar, o comando reabre a janela.
            doc.SendStringToExecute("\x03\x03" + C3DCommands.Layouts.MapaChave + " Janela ", true, false, true);
            try
            {
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            }
            catch
            {
                // O comando roda mesmo sem foco.
            }
        }
        bBase.Click += (_, _) => Sair("Base");
        bCor.Click += (_, _) => Sair("Corredor");
        bMasc.Click += (_, _) => Sair("Mascara");
        bEsp.Click += (_, _) => Sair("Espessura");
        bLugar.Click += (_, _) => Sair("Area");
        bVista.Click += (_, _) => Sair("Vista");

        bAplicar.Click += (_, _) =>
        {
            int pranchas = d.Folhas.Count + cfg.Extras.Count;
            if (SW.MessageBox.Show(w,
                    $"Redesenhar o mapa-chave nas pranchas (cerca de {pranchas}) com os ajustes desta janela?\n\nRotacao {aj.Rot:0.##} graus, encaixe {aj.Zoom * 100:0} %{(aj.Norte ? ", com seta do norte" : "")}{(cfg.TemMascara ? ", cortado pela mascara" : "")}.\nAs viewports nao mudam. U (desfazer) volta ao mapa anterior.",
                    "Mapa-chave", SW.MessageBoxButton.OKCancel, SW.MessageBoxImage.Question) != SW.MessageBoxResult.OK)
                return;
            try
            {
                LerNumeracao();
                KeyMapConfig atual = LayoutKeyMap.Ler(doc.Database);
                aj.Passar(atual);
                if (!atual.Automatico)
                    atual.Automatico = true; // depois de apagar, aplicar religa a atualizacao automatica
                LayoutKeyMap.Gravar(doc, atual);
                OpResult r = LayoutKeyMap.Gerar(doc, true);
                status.Text = r.Mensagem;
                PluginLog.Info(Mod, $"Mapa-chave (janela): rotacao {aj.Rot:0.##}, zoom {aj.Zoom:0.##}, desloc. {aj.PanX:0.###};{aj.PanY:0.###}, titulo {aj.TitX:0.###};{aj.TitY:0.###}, norte {aj.Norte} {aj.NorX:0.###};{aj.NorY:0.###}. {r.Mensagem}");
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                status.Text = "Falhou: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): aplicar falhou", ex);
            }
        };

        bApagar.Click += (_, _) =>
        {
            if (SW.MessageBox.Show(w,
                    "Apagar o mapa-chave de TODAS as pranchas?\n\nA base, o corredor e a mascara ficam guardados: \"Aplicar nas pranchas\" gera de novo. U (desfazer) tambem volta.",
                    "Mapa-chave", SW.MessageBoxButton.OKCancel, SW.MessageBoxImage.Warning) != SW.MessageBoxResult.OK)
                return;
            try
            {
                OpResult r = LayoutKeyMap.Remover(doc);
                status.Text = r.Mensagem;
                bAplicar.IsEnabled = LayoutKeyMap.Ler(doc.Database).TemCaixa;
                PluginLog.Info(Mod, "Mapa-chave (janela): " + r.Mensagem);
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                status.Text = "Falhou: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): apagar falhou", ex);
            }
        };

        w.Loaded += (_, _) => Redesenhar();
        // Sem travar: o explorador de pranchas e o desenho continuam usaveis com a janela aberta.
        void TrocouDesenho(object? _, DocumentCollectionEventArgs e)
        {
            if (!ReferenceEquals(e.Document, doc))
                w.Close();
        }
        void FechandoDesenho(object? _, DocumentCollectionEventArgs e)
        {
            if (ReferenceEquals(e.Document, doc))
                w.Close();
        }
        AcApp.DocumentManager.DocumentActivated += TrocouDesenho;
        AcApp.DocumentManager.DocumentToBeDestroyed += FechandoDesenho;
        w.Closed += (_, _) =>
        {
            AcApp.DocumentManager.DocumentActivated -= TrocouDesenho;
            AcApp.DocumentManager.DocumentToBeDestroyed -= FechandoDesenho;
            if (ReferenceEquals(_aberta, w))
            {
                _aberta = null;
                _abertaDoc = null;
            }
            LayoutKeyMap.AvisarMudanca();
        };
        _aberta = w;
        _abertaDoc = doc;
        AcApp.ShowModelessWindow(w);
    }

    private static double Normalizar(double g)
    {
        double r = Math.IEEERemainder(g, 360);
        return Math.Round(r * 100) / 100;
    }

    // ------------------------------------------------------------------
    // Desenho da previa
    // ------------------------------------------------------------------

    private static readonly WM.Brush CorBase = Congelado(WM.Color.FromRgb(200, 200, 200));
    private static readonly WM.Brush CorArea = Congelado(WM.Color.FromArgb(110, 120, 150, 190));
    private static readonly WM.Brush CorFolha = Congelado(WM.Color.FromRgb(240, 200, 80));
    private static readonly WM.Brush CorDestaque = Congelado(WM.Color.FromArgb(90, 230, 70, 70));
    private static readonly WM.Brush CorPapel = Congelado(WM.Color.FromRgb(36, 38, 42));
    private static readonly WM.Brush CorCaixa = Congelado(WM.Color.FromRgb(235, 235, 235));
    private static readonly WM.Brush CorRef = Congelado(WM.Color.FromRgb(120, 120, 120));

    private static WM.Brush Congelado(WM.Color c)
    {
        var b = new WM.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>Cor do desenho (0xRRGGBB) como pincel; cores muito escuras clareiam para aparecer no fundo escuro.</summary>
    private static WM.Brush Pincel(int rgb, byte alfa, WM.Brush padrao)
    {
        if (rgb < 0)
        {
            // Sem cor propria: cor padrao da previa, com a transparencia pedida.
            if (alfa != 255 && alfa != 130 && padrao is WM.SolidColorBrush sb)
                return Congelado(WM.Color.FromArgb((byte)(sb.Color.A * alfa / 255), sb.Color.R, sb.Color.G, sb.Color.B));
            return padrao;
        }
        byte r = (byte)(rgb >> 16), g = (byte)(rgb >> 8), b = (byte)rgb;
        if (r < 60 && g < 60 && b < 60)
            r = g = b = 200;
        return Congelado(WM.Color.FromArgb(alfa, r, g, b));
    }

    /// <summary>Como a previa foi desenhada: encaixe usado e conversao tela -> papel (para o mouse).</summary>
    private sealed class Vista
    {
        public LayoutKeyMap.Encaixe Enc = null!;
        public double W, H, E;
        public Point2d Meio;
        public List<LayoutKeyMap.RotuloPrevia> Rotulos = new();

        public Point2d Papel(SW.Point t) => new(Meio.X + (t.X - W / 2) / E, Meio.Y - (t.Y - H / 2) / E);
    }

    /// <summary>Pincel com a cor do destaque (RGB ou ACI convertido).</summary>
    private static WM.Brush PincelDestaque(Ajuste aj, byte alfa)
    {
        try
        {
            if (aj.CorRgb >= 0)
                return Congelado(WM.Color.FromArgb(alfa, (byte)(aj.CorRgb >> 16), (byte)(aj.CorRgb >> 8), (byte)aj.CorRgb));
            var v = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aj.CorAci).ColorValue;
            return Congelado(WM.Color.FromArgb(alfa, v.R, v.G, v.B));
        }
        catch (System.Exception)
        {
            return CorDestaque;
        }
    }

    private static Vista Desenhar(WC.Canvas tela, LayoutKeyMap.DadosPrevia d, WM.Brush destaque, Func<int, string, int> cor, Func<string, int> transp)
    {
        tela.Children.Clear();
        KeyMapConfig cfg = d.Cfg;
        Point2d c0 = d.CaixaMin, c1 = d.CaixaMax;
        var enc = LayoutKeyMap.Encaixe.De(c0, c1, d.Ext, d.Titulo, cfg);

        // Papel -> tela: o lugar (caixa) e fixo e ocupa a previa; o mapa se mexe dentro dele.
        var mid = new Point2d((c0.X + c1.X) / 2, (c0.Y + c1.Y) / 2);
        double W = tela.ActualWidth, H = tela.ActualHeight, mg = 24;
        double e = Math.Min((W - 2 * mg) / Math.Max(1e-9, enc.Bw), (H - 2 * mg) / Math.Max(1e-9, enc.Bh));
        SW.Point Tela(Point2d p) => new(W / 2 + (p.X - mid.X) * e, H / 2 - (p.Y - mid.Y) * e);
        SW.Point Mod2Tela(Point2d p) => Tela(enc.Papel(p));

        SW.Point ta = Tela(c0), tb2 = Tela(c1);
        var caixaRet = new SW.Rect(ta, tb2);
        tela.Children.Add(Retangulo(ta, tb2, CorCaixa, CorPapel, false));

        // Corte igual ao do desenho: so aparece o que esta dentro do lugar e, havendo, da mascara.
        WM.Geometry recorte = new WM.RectangleGeometry(caixaRet);
        if (cfg.TemMascara)
        {
            WM.Geometry masc = Geometria(new[] { cfg.Mascara.ToArray() }, Mod2Tela, fechado: true, preencher: true);
            recorte = new WM.CombinedGeometry(WM.GeometryCombineMode.Intersect, recorte, masc);
            // Contorno da mascara so na previa (tracejado), para ver onde ela corta; nao vai para a prancha.
            tela.Children.Add(new WS.Path { Data = masc, Stroke = CorRef, StrokeThickness = 1, StrokeDashArray = new WM.DoubleCollection { 4, 3 }, Clip = new WM.RectangleGeometry(caixaRet), IsHitTestVisible = false });
        }

        var baseGrupo = new WC.Canvas { Width = W, Height = H, Clip = recorte, IsHitTestVisible = false };
        byte Alfa(int baseAlfa, int tp) => (byte)Math.Round(baseAlfa * (100 - Math.Clamp(tp, 0, 90)) / 100.0);
        foreach (var g in d.Areas.GroupBy(a => (Cor: cor(a.Rgb, a.Layer), Tp: transp(a.Layer))))
            baseGrupo.Children.Add(new WS.Path { Data = Geometria(g.Select(a => a.Pts), Mod2Tela, true, true), Fill = Pincel(g.Key.Cor, Alfa(130, g.Key.Tp), CorArea) });
        foreach (var g in d.Linhas.GroupBy(l => (Cor: cor(l.Rgb, l.Layer), Tp: transp(l.Layer))))
            baseGrupo.Children.Add(new WS.Path { Data = Geometria(g.Select(l => l.Pts), Mod2Tela, false, false), Stroke = Pincel(g.Key.Cor, Alfa(255, g.Key.Tp), CorBase), StrokeThickness = 0.9 });

        // Folhas: contorno de todas; destaque da folha do layout atual.
        foreach ((string nome, List<Point2d[]> regioes) in d.Folhas)
        {
            bool atual = nome.Equals(d.LayoutAtual, StringComparison.OrdinalIgnoreCase);
            baseGrupo.Children.Add(new WS.Path
            {
                Data = Geometria(regioes, Mod2Tela, true, atual),
                Stroke = CorFolha,
                StrokeThickness = 1,
                Fill = atual ? destaque : null
            });
        }
        tela.Children.Add(baseGrupo);

        // Numeros das folhas, onde vao sair na prancha (arrastaveis para desencavalar).
        List<LayoutKeyMap.RotuloPrevia> rotulos = LayoutKeyMap.RotulosPrevia(d, cfg, enc);
        foreach (LayoutKeyMap.RotuloPrevia r in rotulos)
        {
            var tb = new WC.TextBlock { Text = r.Texto, Foreground = CorCaixa, FontSize = Math.Max(5, r.Alt * e * 1.3), TextAlignment = SW.TextAlignment.Center, IsHitTestVisible = false, ToolTip = r.Nome };
            tb.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point ponto = Tela(r.Pos); // ponto de insercao = centro da base do texto
            WC.Canvas.SetLeft(tb, ponto.X - tb.DesiredSize.Width / 2);
            WC.Canvas.SetTop(tb, ponto.Y - tb.DesiredSize.Height);
            tb.RenderTransform = new WM.RotateTransform(-r.Ang * 180 / Math.PI, tb.DesiredSize.Width / 2, tb.DesiredSize.Height);
            tela.Children.Add(tb);
        }

        // Titulo (ponto = topo-centro do texto, como no desenho).
        double bw = enc.Bw, bh = enc.Bh, m = Math.Min(bw, bh);
        if (d.Titulo)
        {
            double alt = m * 0.05;
            Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc);
            var tb = new WC.TextBlock { Text = "MAPA CHAVE", Foreground = CorCaixa, FontSize = Math.Max(6, alt * e * 1.3), IsHitTestVisible = false };
            tb.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point topo = Tela(pt);
            WC.Canvas.SetLeft(tb, topo.X - tb.DesiredSize.Width / 2);
            WC.Canvas.SetTop(tb, topo.Y);
            tela.Children.Add(tb);
            SW.Point l0 = Tela(new Point2d(pt.X - Math.Min(bw * 0.31, alt * 7), pt.Y - alt * 1.45));
            SW.Point l1 = Tela(new Point2d(pt.X + Math.Min(bw * 0.31, alt * 7), pt.Y - alt * 1.45));
            tela.Children.Add(new WS.Line { X1 = l0.X, Y1 = l0.Y, X2 = l1.X, Y2 = l1.Y, Stroke = CorCaixa, StrokeThickness = 1, IsHitTestVisible = false });
        }

        // Seta do norte: mesma posicao e tamanho do desenho, girada com o mapa.
        if (cfg.Norte)
        {
            double tam = m * 0.14;
            Point2d centro = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
            double a = enc.Ang;
            Point2d R(double x, double y) => new(centro.X + (x * Math.Cos(a) - y * Math.Sin(a)) * tam, centro.Y + (x * Math.Sin(a) + y * Math.Cos(a)) * tam);
            var seta = new[] { R(0, 0.39), R(0.09, -0.1), R(0, 0), R(-0.09, -0.1) };
            tela.Children.Add(new WS.Path { Data = Geometria(new[] { seta }, Tela, true, true), Fill = CorCaixa, Stroke = CorCaixa, StrokeThickness = 1, IsHitTestVisible = false });
            var n = new WC.TextBlock { Text = "N", Foreground = CorCaixa, FontSize = Math.Max(7, tam * 0.16 * e), FontWeight = SW.FontWeights.Bold, IsHitTestVisible = false };
            n.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point pn = Tela(R(0, 0.47));
            WC.Canvas.SetLeft(n, pn.X - n.DesiredSize.Width / 2);
            WC.Canvas.SetTop(n, pn.Y - n.DesiredSize.Height / 2);
            n.RenderTransform = new WM.RotateTransform(-a * 180 / Math.PI, n.DesiredSize.Width / 2, n.DesiredSize.Height / 2);
            tela.Children.Add(n);
        }
        return new Vista { Enc = enc, W = W, H = H, E = e, Meio = mid, Rotulos = rotulos };
    }

    /// <summary>Clique (papel) em cima do numero de folha: na faixa do texto, no giro dele.</summary>
    private static bool SobreRotulo(LayoutKeyMap.RotuloPrevia r, Point2d p)
    {
        double dx = p.X - r.Pos.X, dy = p.Y - r.Pos.Y, c = Math.Cos(-r.Ang), sn = Math.Sin(-r.Ang);
        double x = dx * c - dy * sn, y = dx * sn + dy * c;
        string[] linhas = r.Texto.Split('\n');
        double meiaLarg = Math.Max(1, linhas.Max(l => l.Length)) * r.Alt * 0.45 + r.Alt * 0.3;
        return Math.Abs(x) <= meiaLarg && y >= -r.Alt * 0.4 && y <= r.Alt * (1.5 * linhas.Length + 0.2);
    }

    private static WS.Rectangle Retangulo(SW.Point a, SW.Point b, WM.Brush borda, WM.Brush? fundo, bool tracejado)
    {
        var r = new WS.Rectangle
        {
            Width = Math.Abs(b.X - a.X),
            Height = Math.Abs(b.Y - a.Y),
            Stroke = borda,
            StrokeThickness = 1,
            Fill = fundo
        };
        if (tracejado)
            r.StrokeDashArray = new WM.DoubleCollection { 4, 3 };
        WC.Canvas.SetLeft(r, Math.Min(a.X, b.X));
        WC.Canvas.SetTop(r, Math.Min(a.Y, b.Y));
        return r;
    }

    private static WM.Geometry Geometria(IEnumerable<Point2d[]> listas, Func<Point2d, SW.Point> f, bool fechado, bool preencher)
    {
        var g = new WM.StreamGeometry { FillRule = WM.FillRule.EvenOdd };
        using (WM.StreamGeometryContext ctx = g.Open())
        {
            foreach (Point2d[] p in listas)
            {
                if (p.Length < 2)
                    continue;
                ctx.BeginFigure(f(p[0]), preencher, fechado);
                ctx.PolyLineTo(p.Skip(1).Select(f).ToList(), true, false);
            }
        }
        g.Freeze();
        return g;
    }
}
