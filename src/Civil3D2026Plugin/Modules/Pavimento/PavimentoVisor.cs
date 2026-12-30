using System.Globalization;

using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using SW = System.Windows;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Pavimento;

internal enum VisorTipo { Faixa, Area, Trecho, Pendencia }

/// <summary>Um objeto do visor: faixa, area, trecho com solucao ou pendencia.</summary>
internal sealed class VisorItem
{
    public VisorTipo Tipo { get; init; }
    public string Chave { get; init; } = "";
    public string Rotulo { get; init; } = "";
    public string Info { get; init; } = "";
    /// <summary>Aneis em coordenadas do desenho (pendencia: uma linha aberta).</summary>
    public List<List<Pt>> Aneis { get; init; } = new();
    public bool Aberto { get; init; }
    public WM.Color Cor { get; init; }
    public Pt PosRotulo { get; init; }
    public string Solucao { get; init; } = "";
    /// <summary>Hatch pattern da solucao (trecho).</summary>
    public string Padrao { get; init; } = "SOLID";
    public object? Dado { get; init; }

    internal WM.Geometry?[] Geo = new WM.Geometry?[2];
    internal List<List<SW.Point>>?[] Local = new List<List<SW.Point>>?[2];
    internal SW.Rect[] Lim = new SW.Rect[2];
    internal SW.Point[] Pos = new SW.Point[2];

    private double _area = -1, _espessura;
    /// <summary>Area do objeto (m2).</summary>
    internal double AreaM2 { get { Medir(); return _area; } }
    /// <summary>Largura media do objeto (m): 2 x area / perimetro.</summary>
    internal double Espessura { get { Medir(); return _espessura; } }

    private void Medir()
    {
        if (_area >= 0) return;
        double a = 0, p = 0;
        foreach (List<Pt> anel in Aneis)
            for (int i = 0, j = anel.Count - 1; i < anel.Count; j = i++)
            {
                a += anel[j].X * anel[i].Y - anel[i].X * anel[j].Y;
                double dx = anel[i].X - anel[j].X, dy = anel[i].Y - anel[j].Y;
                p += Math.Sqrt(dx * dx + dy * dy);
            }
        _area = Math.Abs(a) / 2;
        _espessura = p > 1e-9 ? 2 * _area / p : 0;
    }
}

/// <summary>Monta os objetos do visor a partir do modelo e dos trechos (so logica pura: serve ao painel e ao teste fora do Civil).</summary>
internal static class VisorItens
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static string N(double v, string formato) => v.ToString(formato, Br);

    public static string ChaveTrecho(PavTrecho t) => "T" + t.Id.ToString(CultureInfo.InvariantCulture);
    public static string ChaveFaixa(int n) => "F" + n.ToString(CultureInfo.InvariantCulture);
    public static string ChaveArea(AreaAParte a) => "A" + a.Codigo;
    public static string ChavePendencia(int i) => "P" + i.ToString(CultureInfo.InvariantCulture);

    public static string TipoDe(Pendencia p) => p.Tipo == Cadeia.Guia ? "Bordo" : p.Tipo == Cadeia.Divisa ? "Divisa" : "Faixa";

    /// <summary>Faixas, areas e pendencias: mudam so quando o modelo muda.</summary>
    public static List<VisorItem> Base(ModeloPavimento m)
    {
        var itens = new List<VisorItem>();
        foreach (int n in m.NumerosDeFaixa)
        {
            var ts = m.Faixas.Where(t => t.Numero == n).ToList();
            double de = ts.Min(t => t.De), ate = ts.Max(t => t.Ate), comp = ts.Sum(t => t.Ate - t.De), area = ts.Sum(t => t.Area.Area);
            itens.Add(new VisorItem
            {
                Tipo = VisorTipo.Faixa, Chave = ChaveFaixa(n), Aneis = ts.SelectMany(t => t.Area.Aneis()).ToList(), Dado = n,
                Info = $"Faixa {n}   {Estaca.Texto(de)} a {Estaca.Texto(ate)}   largura média {N(area / Math.Max(1e-6, comp), "0.00")} m   {N(area, "#,##0.0")} m²",
            });
        }
        foreach (AreaAParte a in m.Areas)
            itens.Add(new VisorItem
            {
                Tipo = VisorTipo.Area, Chave = ChaveArea(a), Aneis = a.Area.Aneis(), Dado = a, PosRotulo = m.Eixo.PontoLivre(a.Referencia),
                Rotulo = a.UnidaAFaixa > 0 ? a.Codigo + "→" + a.UnidaAFaixa : a.Codigo,
                Info = $"Área {a.Codigo}   {Estaca.Texto(a.De)} a {Estaca.Texto(a.Ate)}   {N(a.Area.Area, "#,##0.0")} m²" +
                    (a.UnidaAFaixa > 0 ? $"   unida à faixa {a.UnidaAFaixa}" : ""),
            });
        for (int i = 0; i < m.Pendencias.Count; i++)
        {
            Pendencia p = m.Pendencias[i];
            // a linha da pendencia e a propria ligacao: segue a divisa ou o bordo que foi ligado naquele vao
            Cadeia? c = m.Cadeias.FirstOrDefault(c => c.Tipo == p.Tipo && c.Vaos.Any(v => Math.Abs(v.De - p.De) < 1e-6 && Math.Abs(v.Ate - p.Ate) < 1e-6));
            double Af(double x) => c != null && c.Cobre(x) ? c.Afast(x) : p.Afast;
            var linha = new List<Pt>();
            for (double x = p.De; x < p.Ate; x += 2) linha.Add(m.Eixo.Ponto(x, Af(x)));
            linha.Add(m.Eixo.Ponto(p.Ate, Af(p.Ate)));
            if (linha.Count < 2) linha.Add(m.Eixo.Ponto(p.Ate + 0.5, p.Afast));
            itens.Add(new VisorItem
            {
                Tipo = VisorTipo.Pendencia, Chave = ChavePendencia(i), Aberto = true, Aneis = new List<List<Pt>> { linha }, Dado = p,
                Info = $"Pendência   {TipoDe(p)}   {Estaca.Texto(p.De)} a {Estaca.Texto(p.Ate)}   vão {N(p.Ate - p.De, "0.0")} m",
            });
        }
        return itens;
    }

    /// <summary>Trecho com solucao, na cor dela.</summary>
    public static VisorItem Trecho(PavTrecho t, Regiao r, WM.Color cor, string padrao = "SOLID") => new()
    {
        Tipo = VisorTipo.Trecho, Chave = ChaveTrecho(t), Aneis = r.Aneis(), Dado = t, Solucao = t.Solucao, Cor = cor, Padrao = padrao,
        Rotulo = t.Solucao, PosRotulo = r.PontoInterno(),
        Info = $"Trecho {t.Id}   {t.Solucao}   {t.AlvoTexto}   {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}   " +
            $"{N(t.Fim - t.Inicio, "0.00")} m   {N(t.Area, "#,##0.0")} m²",
    };
}

/// <summary>Linha da legenda: uma solucao com a cor da hachura e o total lancado.</summary>
internal sealed record VisorLegenda(string Nome, string Descricao, WM.Color Cor, double Area, int Trechos, string Padrao = "SOLID");

/// <summary>
/// Vista grafica do painel. Planta: o pavimento com as faixas numeradas, as areas, os trechos na cor da solucao, o
/// estaqueamento e a legenda. Diagrama linear (<see cref="Retificada"/>): o diagrama das pranchas de pavimentacao e da
/// antiga QHPE: linhas de altura fixa com o titulo a esquerda (FAIXA 1, FAIXA 2..., AREAS, PENDENCIAS), uma barra na cor da
/// solucao da estaca inicial a final de cada trecho, e a regua de estacas em cima e embaixo, na escala horizontal real.
/// Roda = zoom, arrastar = pan. So depende da logica pura (Calc) e do WPF: pode ser desenhada fora do Civil.
/// </summary>
internal sealed class PavimentoVisor : SW.FrameworkElement
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly WM.Typeface Fonte = new("Arial");
    private static readonly WM.Typeface FonteForte = new(new WM.FontFamily("Arial"), SW.FontStyles.Normal, SW.FontWeights.Bold, SW.FontStretches.Normal);

    private static readonly WM.Brush FundoPav = ToolTheme.Brush(74, 77, 83);
    private static readonly WM.Brush FundoLegenda = ToolTheme.Brush(30, 31, 34, 225);
    private static readonly WM.Brush FundoRotulo = ToolTheme.Brush(30, 31, 34, 200);
    private static readonly WM.Brush Branco = ToolTheme.Brush(245, 245, 245);
    private static readonly WM.Brush Amarelo = ToolTheme.Brush(255, 221, 60);
    private static readonly WM.Brush Ciano = ToolTheme.Brush(70, 210, 255);
    private static readonly WM.Brush Laranja = ToolTheme.Brush(255, 160, 70);
    private static readonly WM.Brush LaranjaFraco = ToolTheme.Brush(255, 160, 70, 34);
    private static readonly WM.Brush Vermelho = ToolTheme.Brush(235, 80, 80);

    private static WM.Pen Caneta(WM.Brush b, double esp, params double[] traco)
    {
        var p = new WM.Pen(b, esp) { LineJoin = WM.PenLineJoin.Round };
        if (traco.Length > 0) p.DashStyle = new WM.DashStyle(traco, 0);
        p.Freeze();
        return p;
    }

    private static readonly WM.Pen PFaixa = Caneta(ToolTheme.GraphicLine, 1);
    private static readonly WM.Pen PPav = Caneta(Ciano, 1.2);
    private static readonly WM.Pen PArea = Caneta(Laranja, 1.4, 4, 3);
    private static readonly WM.Pen PEixo = Caneta(Vermelho, 1, 10, 3, 2, 3);
    // ligacao que mantem a continuidade da faixa onde a divisa ou o bordo nao tem linha: como a divisa, mas tracejada
    // (pedido de 19/12/2026: nao e para se destacar)
    private static readonly WM.Pen PLigacao = Caneta(ToolTheme.GraphicLine, 1, 5, 4);
    private static readonly WM.Pen PEstreita = Caneta(Laranja, 1.6);
    private static readonly WM.Pen PGrade = Caneta(ToolTheme.Brush(120, 122, 127, 70), 1);
    private static readonly WM.Pen PRegua = Caneta(ToolTheme.GraphicText, 1);
    private static readonly WM.Pen PLimite = Caneta(ToolTheme.Brush(245, 245, 245, 170), 1, 3, 3);
    private static readonly WM.Brush FundoLinha = ToolTheme.Brush(47, 49, 53);
    private static readonly WM.Brush FundoRegua = ToolTheme.Brush(42, 43, 47);
    private static readonly WM.Brush SobreTitulo = ToolTheme.Brush(255, 221, 60, 46);
    private static readonly WM.Brush SobreLinhaLegenda = ToolTheme.Brush(255, 255, 255, 28);

    // bordo existente: continuo (sem traco: sao milhares de segmentos e o tracejado do WPF pesa no pan), com a
    // Transparency escolhida no painel
    private static readonly Dictionary<int, WM.Pen> CanetasExistente = new();
    private static WM.Pen CanetaExistente(int transparencia)
    {
        int t = Math.Clamp(transparencia, 0, 90);
        if (!CanetasExistente.TryGetValue(t, out WM.Pen? c))
            CanetasExistente[t] = c = Caneta(ToolTheme.Brush(235, 80, 80, (byte)Math.Round(255 * (100 - t) / 100.0)), 1);
        return c;
    }
    private static readonly WM.Pen PSobre = Caneta(Amarelo, 2.4);
    private static readonly WM.Pen PSel = Caneta(Branco, 2);
    private static readonly WM.Pen PTrecho = Caneta(ToolTheme.Brush(20, 20, 20, 160), 0.8);
    private static readonly WM.Pen PMoldura = Caneta(ToolTheme.Brush(95, 97, 102), 1);

    private static readonly Dictionary<(WM.Color, int, bool), WM.Brush> Hachuras = new();

    /// <summary>
    /// Preenchimento de um trecho no visor conforme o Hatch pattern da solucao: SOLID cheio; os outros num desenho que lembra
    /// o padrao (diagonal, diagonal cruzada, malha ou pontos), sempre no tamanho da tela.
    /// </summary>
    private static WM.Brush Hachura(WM.Color cor, string padrao, bool legenda = false)
    {
        string p = (padrao ?? "").Trim().ToUpperInvariant();
        int tipo = p.Length == 0 || p == "SOLID" ? 0
            : p is "ANSI37" or "ANSI38" ? 2
            : p is "NET" or "CROSS" or "HEX" or "SQUARE" or "ANGLE" ? 3
            : p is "DOTS" or "AR-SAND" or "AR-CONC" ? 4 : 1;
        if (Hachuras.TryGetValue((cor, tipo, legenda), out WM.Brush? pronto)) return pronto;
        WM.Brush b;
        if (tipo == 0) b = new WM.SolidColorBrush(legenda ? cor : WM.Color.FromArgb(185, cor.R, cor.G, cor.B));
        else
        {
            double t = legenda ? 4 : 7;
            var linha = new WM.Pen(new WM.SolidColorBrush(cor), 1);
            var g = new WM.GeometryGroup();
            void L(double x1, double y1, double x2, double y2) => g.Children.Add(new WM.LineGeometry(new SW.Point(x1, y1), new SW.Point(x2, y2)));
            if (tipo is 1 or 2) { L(0, t, t, 0); L(-1, 1, 1, -1); L(t - 1, t + 1, t + 1, t - 1); }
            if (tipo == 2) { L(0, 0, t, t); L(-1, t - 1, 1, t + 1); L(t - 1, -1, t + 1, 1); }
            if (tipo == 3) { L(0, 0.5, t, 0.5); L(0.5, 0, 0.5, t); }
            if (tipo == 4) g.Children.Add(new WM.EllipseGeometry(new SW.Point(t / 2, t / 2), 0.6, 0.6));
            var d = new WM.DrawingGroup();
            d.Children.Add(new WM.GeometryDrawing(new WM.SolidColorBrush(WM.Color.FromArgb(legenda ? (byte)0 : (byte)70, cor.R, cor.G, cor.B)), null,
                new WM.RectangleGeometry(new SW.Rect(0, 0, t, t))));
            d.Children.Add(new WM.GeometryDrawing(null, linha, g));
            b = new WM.DrawingBrush(d)
            {
                TileMode = WM.TileMode.Tile, Stretch = WM.Stretch.None,
                Viewport = new SW.Rect(0, 0, t, t), ViewportUnits = WM.BrushMappingMode.Absolute,
                Viewbox = new SW.Rect(0, 0, t, t), ViewboxUnits = WM.BrushMappingMode.Absolute,
            };
        }
        b.Freeze();
        Hachuras[(cor, tipo, legenda)] = b;
        return b;
    }

    private ModeloPavimento? _m;
    private List<VisorItem> _itens = new();
    private List<VisorLegenda> _legenda = new();
    private IReadOnlyList<IReadOnlyList<Pt>> _existente = Array.Empty<IReadOnlyList<Pt>>();
    private readonly WM.Geometry?[] _geoPav = new WM.Geometry?[2];
    /// <summary>Linhas que limitam as faixas (planta): onde ha linha no desenho e, tracejadas, as ligacoes nos vaos.</summary>
    private WM.Geometry? _geoDivisas, _geoLigacoes;
    /// <summary>Bordo existente (planta) em blocos de 80 m, para desenhar so o que aparece, e uma versao leve para a vista de longe.</summary>
    private sealed record Bloco(WM.Geometry Geo, SW.Rect Lim);
    private List<Bloco>? _blocosExistente;
    // versoes simplificadas do bordo existente para a vista de longe, da mais fina para a mais grossa (tolerancia em m)
    private List<(double Tol, WM.Geometry Geo)>? _existenteLeve;
    /// <summary>Realces (cursor e selecao) numa camada por cima: mudam a cada movimento do cursor sem redesenhar a vista.</summary>
    private readonly WM.DrawingVisual _camada = new();
    private SW.Rect? _retLegenda;
    private readonly List<(SW.Rect Area, string Nome)> _simbolosLegenda = new();
    // diagrama linear: titulo de cada linha, chave da faixa da linha (ou ""), linha de cada faixa e de cada area
    private readonly List<string> _linhas = new();
    private readonly List<string> _linhaChave = new();
    private readonly Dictionary<int, int> _linhaFaixa = new();
    private readonly Dictionary<string, int> _linhaArea = new();
    private int _linhaPend = -1;
    private bool _linhasOk;
    /// <summary>Largura da coluna dos titulos e altura de cada regua de estacas do diagrama (px).</summary>
    private const double DiagCab = 82, DiagRegua = 17;
    private readonly SW.Rect[] _limPav = new SW.Rect[2];
    private double _ox, _oy;
    /// <summary>
    /// Giro da planta (rad): direcao do desenho que aparece para a direita na tela. Entra nas coordenadas locais (montadas uma
    /// vez por giro); o giro livre com o mouse vai so na matriz (<see cref="_giroTela"/>) e e gravado nas locais ao soltar.
    /// </summary>
    private double _giro;
    /// <summary>Giro em curso com Alt + arrastar (graus, sentido horario na tela, em volta do centro do visor).</summary>
    private double _giroTela;
    private bool _girando, _medirDesenho; private double _anguloBaixou;

    // vista: centro em coordenadas locais, px por metro (ao longo) e exagero transversal (so na retificada)
    private double _cx, _cy, _k = 1, _e = 1;
    private bool _temVista, _enquadrarAoMedir;
    private bool _retificada;

    private VisorItem? _sobre;
    private string? _sobreLegenda;
    private readonly List<(SW.Rect Area, SW.Rect Quadro, string Nome)> _areasLegenda = new();
    private SW.Point _baixou; private bool _arrastando, _apertado; private double _cx0, _cy0;

    public HashSet<string> Selecionados { get; } = new();
    /// <summary>Chaves realcadas de fora (linha da lista sob o cursor).</summary>
    public HashSet<string> Realce { get; } = new();
    public string SolucaoAtual { get; set; } = "";
    /// <summary>Ordem em que os tipos sao procurados sob o cursor (muda com a categoria aberta no painel).</summary>
    public VisorTipo[] Prioridade { get; set; } = { VisorTipo.Trecho, VisorTipo.Pendencia, VisorTipo.Area, VisorTipo.Faixa };

    public bool VerNumeros { get; set; } = true;
    public bool VerAreas { get; set; } = true;
    public bool VerTrechos { get; set; } = true;
    public bool VerPendencias { get; set; } = true;
    public bool VerEstacas { get; set; } = true;
    public bool VerExistente { get; set; } = true;
    public bool VerLegenda { get; set; } = true;
    /// <summary>Transparency do bordo existente na planta (0 a 90, como no AutoCAD).</summary>
    public int TransparenciaExistente { get; set; }

    public bool Retificada
    {
        get => _retificada;
        set { if (_retificada == value) return; _retificada = value; Enquadrar(); }
    }

    /// <summary>Objeto sob o cursor mudou (null = nenhum).</summary>
    public event Action<VisorItem?>? Sobre;
    /// <summary>Solucao da legenda sob o cursor mudou (null = nenhuma).</summary>
    public event Action<string?>? SobreLegenda;
    public event Action<VisorItem?, bool>? Clique;
    public event Action<VisorItem?>? DuploClique;
    /// <summary>Clique na legenda: nome da solucao e se foi no quadro da cor.</summary>
    public event Action<string, bool>? CliqueLegenda;
    /// <summary>Botao direito: objeto (ou null) e solucao da legenda (ou null).</summary>
    public event Action<VisorItem?, string?>? Menu;
    /// <summary>Botao direito num simbolo da legenda (ex.: "Bordo existente").</summary>
    public event Action<string>? MenuSimbolo;
    /// <summary>Texto da barra de informacao (estaca e afastamento do cursor, objeto sob ele).</summary>
    public event Action<string>? Informar;
    /// <summary>Estaca sob o cursor (null = cursor fora da via ou do visor).</summary>
    public event Action<double?>? EstacaSobre;

    public PavimentoVisor()
    {
        ClipToBounds = true;
        Focusable = false;
        MinHeight = 60;
        AddVisualChild(_camada);
        SizeChanged += (_, e) => AoMudarTamanho(e.PreviousSize);
    }

    private int Modo => _retificada ? 1 : 0;

    /// <summary>A vista e a do enquadrar (a via inteira), sem zoom nem pan do usuario.</summary>
    private bool _enquadrado;
    /// <summary>Altura das linhas do diagrama escolhida pelo usuario (Ctrl + roda, ou pan na vertical).</summary>
    private bool _alturaManual;

    /// <summary>
    /// Divisoria arrastada ou janela redimensionada. Vista enquadrada continua enquadrada. No diagrama as linhas ficam presas
    /// logo abaixo da regua e dividem a altura nova (antes o centro da vista ficava parado e as linhas de cima sumiam).
    /// </summary>
    private void AoMudarTamanho(SW.Size antes)
    {
        if (ActualWidth < 20 || ActualHeight < 20) return;
        if (_enquadrarAoMedir || (_enquadrado && !(_retificada && _alturaManual))) { Enquadrar(); return; }
        if (_retificada && _m != null && _temVista && antes.Height >= 20)
        {
            GarantirLinhas();
            double ky = _k * _e, topo = antes.Height / 2 + _cy * ky;
            if (!_alturaManual) { ky = AlturaDaLinha(); topo = Util().Top; }
            _e = Math.Clamp(ky / _k, 1e-3, 1e4);
            _cy = (topo - ActualHeight / 2) / (_k * _e);
        }
        InvalidateVisual();
    }

    /// <summary>Altura (px) de cada linha do diagrama: as linhas dividem a altura do visor, de 10 px (da para ler o titulo) a 40 px.</summary>
    private double AlturaDaLinha() => Math.Clamp(Util().Height / Math.Max(1, _linhas.Count), 10, 40);

    // ------------------------------------------------------------------ diagrama linear: linhas a mostrar

    public const string LinhaEstacas = "ESTACAS", LinhaAreas = "AREAS", LinhaPendencias = "PENDENCIAS";
    private HashSet<string> _ocultas = new();

    /// <summary>Linhas do diagrama que nao aparecem: LinhaEstacas (as reguas), "FAIXA n", LinhaAreas e LinhaPendencias.</summary>
    public IReadOnlyCollection<string> LinhasOcultas
    {
        get => _ocultas;
        set
        {
            if (_ocultas.SetEquals(value)) return;
            _ocultas = new HashSet<string>(value);
            _linhasOk = false;
            foreach (VisorItem it in _itens) { it.Geo[1] = null; it.Local[1] = null; it.Lim[1] = SW.Rect.Empty; }
            _sobre = null;
            if (!_retificada || _m == null) return;
            _alturaManual = false;
            if (_enquadrado || !_temVista) { Enquadrar(); return; }
            AoMudarTamanho(new SW.Size(ActualWidth, ActualHeight));
        }
    }

    /// <summary>Linhas que o diagrama pode ter no desenho atual, de cima para baixo.</summary>
    public List<(string Chave, string Titulo)> LinhasPossiveis()
    {
        var r = new List<(string, string)> { (LinhaEstacas, "Estacas") };
        if (_m == null) return r;
        foreach (int n in _m.NumerosDeFaixa.OrderBy(x => x)) r.Add(("FAIXA " + n.ToString(Br), "Faixa " + n.ToString(Br)));
        if (_m.Areas.Count > 0) r.Add((LinhaAreas, "Áreas"));
        if (_m.Pendencias.Count > 0) r.Add((LinhaPendencias, "Pendências"));
        return r;
    }

    /// <summary>Altura de cada regua de estacas (0 = oculta).</summary>
    private double AltRegua => _ocultas.Contains(LinhaEstacas) ? 0 : DiagRegua;

    /// <summary>Botao direito na coluna dos titulos do diagrama: chave da linha ("" = fora das linhas).</summary>
    public event Action<string>? MenuLinhas;

    private string ChaveDaLinha(int i)
        => i < 0 || i >= _linhas.Count ? "" : i == _linhaPend ? LinhaPendencias : _linhaChave[i].Length > 0 ? _linhas[i] : LinhaAreas;

    protected override int VisualChildrenCount => 1;
    protected override WM.Visual GetVisualChild(int index) => _camada;
    protected override WM.HitTestResult HitTestCore(WM.PointHitTestParameters p) => new WM.PointHitTestResult(this, p.HitPoint);

    // ------------------------------------------------------------------ dados

    public void Definir(ModeloPavimento? m, List<VisorItem> itens, List<VisorLegenda> legenda, IReadOnlyList<IReadOnlyList<Pt>>? existente)
    {
        bool novo = !ReferenceEquals(m, _m);
        bool outraVia = _m == null || m == null || Math.Abs(m.Eixo.Inicio - _m.Eixo.Inicio) > 0.01 || Math.Abs(m.Eixo.Fim - _m.Eixo.Fim) > 0.01
            || Dist(m.Eixo.Ponto(m.Eixo.Inicio, 0), _m.Eixo.Ponto(_m.Eixo.Inicio, 0)) > 0.01;
        // o Alargamento prevalece sobre a faixa inteira: os trechos dele sao desenhados (e clicados) por cima
        _m = m; _legenda = legenda;
        _itens = itens.OrderBy(i => i.Tipo == VisorTipo.Trecho && i.Dado is PavTrecho { Modo: PavTrecho.Fatia } ? 1 : 0).ToList();
        _existente = existente ?? Array.Empty<IReadOnlyList<Pt>>();
        _sobre = null; _sobreLegenda = null;
        if (novo)
        {
            _geoPav[0] = _geoPav[1] = null; _blocosExistente = null; _existenteLeve = null;
            _geoDivisas = _geoLigacoes = null; _linhasOk = false;
            if (m != null && outraVia)
            {
                Pt o = m.Eixo.Ponto(m.Eixo.Inicio, 0); _ox = o.X; _oy = o.Y;
                // giro escolhido para este desenho (ou o do eixo): as locais da via nova ja saem giradas
                _giroTela = 0;
                _giro = (GiroAoAbrir?.Invoke(this) ?? 0) * Math.PI / 180;
            }
        }
        if (m == null) { _temVista = false; InvalidateVisual(); return; }
        if (outraVia || !_temVista) Enquadrar();
        else InvalidateVisual();
    }

    private static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Ponto do desenho em coordenadas locais do modo atual (planta: metros a partir da origem; retificada: estaca, -afastamento).</summary>
    private SW.Point Local(Pt p, int modo)
    {
        if (modo == 0 || _m == null)
        {
            double dx = p.X - _ox, dy = p.Y - _oy, c = Math.Cos(_giro), sn = Math.Sin(_giro);
            return new SW.Point(dx * c + dy * sn, -dx * sn + dy * c);
        }
        EstAf ea = _m.Eixo.Projetar(p);
        return new SW.Point(ea.Estaca, -ea.Afast);
    }

    private (WM.Geometry Geo, List<List<SW.Point>> Local, SW.Rect Lim) Montar(IEnumerable<IReadOnlyList<Pt>> aneis, bool aberto, int modo)
    {
        var local = new List<List<SW.Point>>();
        foreach (IReadOnlyList<Pt> anel in aneis)
        {
            if (anel.Count < 2) continue;
            var l = new List<SW.Point>(anel.Count);
            foreach (Pt p in anel) l.Add(Local(p, modo));
            local.Add(l);
        }
        return Geometria(local, aberto);
    }

    /// <summary>Geometria do WPF de aneis (ou linhas abertas) ja em coordenadas locais.</summary>
    private static (WM.Geometry Geo, List<List<SW.Point>> Local, SW.Rect Lim) Geometria(List<List<SW.Point>> local, bool aberto)
    {
        var g = new WM.StreamGeometry { FillRule = WM.FillRule.EvenOdd };
        double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
        using (WM.StreamGeometryContext c = g.Open())
            foreach (List<SW.Point> l in local)
            {
                foreach (SW.Point q in l) { x1 = Math.Min(x1, q.X); x2 = Math.Max(x2, q.X); y1 = Math.Min(y1, q.Y); y2 = Math.Max(y2, q.Y); }
                c.BeginFigure(l[0], !aberto, !aberto);
                c.PolyLineTo(l.GetRange(1, l.Count - 1), true, true);
            }
        g.Freeze();
        SW.Rect lim = local.Count == 0 ? SW.Rect.Empty : new SW.Rect(x1, y1, Math.Max(1e-6, x2 - x1), Math.Max(1e-6, y2 - y1));
        return (g, local, lim);
    }

    private void Garantir(VisorItem it)
    {
        int modo = Modo;
        if (it.Geo[modo] != null) return;
        if (modo == 1)
        {
            // diagrama linear: o objeto vira um retangulo (estaca inicial a final) na linha dele
            var (gd, ld, limd) = Geometria(NoDiagrama(it), it.Aberto);
            it.Geo[1] = gd; it.Local[1] = ld; it.Lim[1] = limd;
            it.Pos[1] = limd.IsEmpty ? default : new SW.Point(limd.X + limd.Width / 2, limd.Y + limd.Height / 2);
            return;
        }
        var (g, local, lim) = Montar(it.Aneis, it.Aberto, modo);
        it.Geo[modo] = g; it.Local[modo] = local; it.Lim[modo] = lim; it.Pos[modo] = Local(it.PosRotulo, modo);
    }

    // ------------------------------------------------------------------ diagrama linear: linhas

    /// <summary>
    /// Linhas do diagrama, de cima para baixo: uma por faixa (em ordem de numero), as das areas fora das faixas (areas que
    /// se sobrepoem em estaca vao para linhas diferentes) e a das pendencias. Em coordenadas locais a linha i vai de
    /// y = -(i + 1) a y = -i e o x e a estaca em metros.
    /// </summary>
    private void GarantirLinhas()
    {
        if (_linhasOk || _m == null) return;
        _linhasOk = true;
        _linhas.Clear(); _linhaChave.Clear(); _linhaFaixa.Clear(); _linhaArea.Clear(); _linhaPend = -1;
        foreach (int n in _m.NumerosDeFaixa.OrderBy(x => x))
        {
            if (_ocultas.Contains("FAIXA " + n.ToString(Br))) continue;
            _linhaFaixa[n] = _linhas.Count;
            _linhas.Add("FAIXA " + n.ToString(Br));
            _linhaChave.Add(VisorItens.ChaveFaixa(n));
        }
        int primeira = _linhas.Count;
        var fim = new List<double>();
        foreach (AreaAParte a in _ocultas.Contains(LinhaAreas) ? Enumerable.Empty<AreaAParte>() : _m.Areas.OrderBy(a => a.De))
        {
            int k = fim.FindIndex(f => f <= a.De + 0.01);
            if (k < 0) { k = fim.Count; fim.Add(a.Ate); } else fim[k] = a.Ate;
            _linhaArea[a.Codigo] = primeira + k;
        }
        for (int k = 0; k < fim.Count; k++) { _linhas.Add(k == 0 ? "ÁREAS" : ""); _linhaChave.Add(""); }
        if (_m.Pendencias.Count > 0 && !_ocultas.Contains(LinhaPendencias)) { _linhaPend = _linhas.Count; _linhas.Add("PENDÊNCIAS"); _linhaChave.Add(""); }
    }

    /// <summary>Objeto no diagrama linear, em coordenadas locais (estaca, -linha).</summary>
    private List<List<SW.Point>> NoDiagrama(VisorItem it)
    {
        GarantirLinhas();
        var r = new List<List<SW.Point>>();
        if (_m == null) return r;
        static List<SW.Point> Ret(double s1, double s2, double cima, double baixo)
            => new() { new SW.Point(s1, -cima), new SW.Point(s2, -cima), new SW.Point(s2, -baixo), new SW.Point(s1, -baixo) };
        int i;
        switch (it.Tipo)
        {
            case VisorTipo.Faixa when it.Dado is int n && _linhaFaixa.TryGetValue(n, out i):
                foreach (Tira t in _m.Faixas.Where(t => t.Numero == n)) r.Add(Ret(t.De, t.Ate, i, i + 1));
                break;
            case VisorTipo.Area when it.Dado is AreaAParte a && _linhaArea.TryGetValue(a.Codigo, out i):
                r.Add(Ret(a.De, Math.Max(a.Ate, a.De + 0.5), i + 0.10, i + 0.90));
                break;
            case VisorTipo.Trecho when it.Dado is PavTrecho t:
                if (t.DeArea ? _linhaArea.TryGetValue(t.AreaCodigo, out i) : _linhaFaixa.TryGetValue(t.Faixa, out i))
                {
                    // Alargamento de faixa: a barra so onde ha parte nova
                    var ints = Pedacos(t);
                    if (ints.Count == 0) r.Add(Ret(t.Inicio, Math.Max(t.Fim, t.Inicio + 0.05), i + 0.18, i + 0.82));
                    else foreach ((double a, double b) in ints) r.Add(Ret(a, Math.Max(b, a + 0.05), i + 0.18, i + 0.82));
                }
                break;
            case VisorTipo.Pendencia when it.Dado is Pendencia p && _linhaPend >= 0:
                r.Add(new List<SW.Point> { new(p.De, -(_linhaPend + 0.5)), new(Math.Max(p.Ate, p.De + 0.5), -(_linhaPend + 0.5)) });
                break;
        }
        return r;
    }

    /// <summary>Extensao mostrada na barra: a soma dos pedacos com parte nova (Alargamento de faixa) ou do inicio ao fim.</summary>
    private double Extensao(PavTrecho t) => Pedacos(t) is { Count: > 0 } p ? p.Sum(x => x.Ate - x.De) : t.Fim - t.Inicio;

    /// <summary>Pedacos de um Alargamento de faixa que tem parte nova (vazio: o trecho todo).</summary>
    private IReadOnlyList<(double De, double Ate)> Pedacos(PavTrecho t)
        => _m == null || t.Modo != PavTrecho.Fatia || t.DeArea || t.Faixa <= 0 ? Array.Empty<(double, double)>()
            : _m.IntervalosDoAlargamento(t.Faixa, t.Inicio, t.Fim);

    /// <summary>
    /// Trecho do Alignment que tem pavimento (faixas e areas): o diagrama e enquadrado nele, nao no Alignment inteiro, que
    /// pode ser bem mais longo que o Corridor do desenho.
    /// </summary>
    private (double Ini, double Fim) ExtensaoDaVia()
    {
        if (_m == null) return (0, 1);
        double ini = double.MaxValue, fim = double.MinValue;
        foreach (Tira t in _m.Faixas) { ini = Math.Min(ini, t.De); fim = Math.Max(fim, t.Ate); }
        foreach (AreaAParte a in _m.Areas) { ini = Math.Min(ini, a.De); fim = Math.Max(fim, a.Ate); }
        return fim > ini ? (ini, fim) : (_m.Eixo.Inicio, _m.Eixo.Fim);
    }

    private void GarantirBase()
    {
        int modo = Modo;
        if (_m == null) return;
        if (modo == 1)
        {
            // diagrama linear: o "pavimento" e o quadro das linhas, do inicio ao fim do eixo
            GarantirLinhas();
            (double ini, double fim) = ExtensaoDaVia();
            _limPav[1] = new SW.Rect(ini, -Math.Max(1, _linhas.Count), Math.Max(1, fim - ini), Math.Max(1, _linhas.Count));
            return;
        }
        if (_geoPav[0] == null)
        {
            var (g, _, lim) = Montar(_m.Pavimento.Aneis(), false, 0);
            _geoPav[0] = g; _limPav[0] = lim;
        }
        if (VerExistente && _blocosExistente == null) MontarExistente();
        if (_geoLigacoes == null)
        {
            var (cheias, ligacoes) = LinhasDasFaixas();
            _geoDivisas = Montar(cheias, true, 0).Geo;
            _geoLigacoes = Montar(ligacoes, true, 0).Geo;
        }
    }

    private void MontarExistente()
    {
        const double celula = 80;
        double[] tolerancias = { 0.05, 0.15, 0.4, 1.0, 2.5 };
        var porCelula = new Dictionary<(int, int), List<List<SW.Point>>>();
        var leves = tolerancias.Select(_ => new List<List<SW.Point>>()).ToArray();
        foreach (IReadOnlyList<Pt> linha in _existente)
        {
            if (linha.Count < 2) continue;
            var l = new List<SW.Point>(linha.Count);
            double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
            foreach (Pt p in linha)
            {
                SW.Point q = Local(p, 0);
                l.Add(q);
                x1 = Math.Min(x1, q.X); x2 = Math.Max(x2, q.X); y1 = Math.Min(y1, q.Y); y2 = Math.Max(y2, q.Y);
            }
            var chave = ((int)Math.Floor((x1 + x2) / 2 / celula), (int)Math.Floor((y1 + y2) / 2 / celula));
            if (!porCelula.TryGetValue(chave, out var lista)) porCelula[chave] = lista = new();
            lista.Add(l);
            // vista de longe: so os vertices que desviam a linha mais que a tolerancia; linha menor que ela some
            List<SW.Point> anterior = l;
            for (int n = 0; n < tolerancias.Length; n++)
            {
                if ((x2 - x1) + (y2 - y1) < tolerancias[n]) break;
                anterior = Simplificar(anterior, tolerancias[n]);
                leves[n].Add(anterior);
            }
        }
        _blocosExistente = new List<Bloco>(porCelula.Count);
        foreach (var lista in porCelula.Values)
        {
            var (g, _, lim) = Geometria(lista, true);
            _blocosExistente.Add(new Bloco(g, lim));
        }
        _existenteLeve = new();
        for (int n = 0; n < tolerancias.Length; n++)
            _existenteLeve.Add((tolerancias[n], Geometria(leves[n], true).Geo));
    }

    /// <summary>Douglas-Peucker: tira os vertices que desviam a linha menos que a tolerancia (as pontas ficam).</summary>
    private static List<SW.Point> Simplificar(List<SW.Point> l, double tol)
    {
        if (l.Count < 3) return l;
        var fica = new bool[l.Count];
        fica[0] = fica[^1] = true;
        var pilha = new Stack<(int, int)>();
        pilha.Push((0, l.Count - 1));
        while (pilha.Count > 0)
        {
            var (a, b) = pilha.Pop();
            if (b - a < 2) continue;
            double dx = l[b].X - l[a].X, dy = l[b].Y - l[a].Y, n = Math.Sqrt(dx * dx + dy * dy);
            double maior = -1; int im = -1;
            for (int i = a + 1; i < b; i++)
            {
                double px = l[i].X - l[a].X, py = l[i].Y - l[a].Y;
                double d = n > 1e-9 ? Math.Abs(px * dy - py * dx) / n : Math.Sqrt(px * px + py * py);
                if (d > maior) { maior = d; im = i; }
            }
            if (maior <= tol) continue;
            fica[im] = true;
            pilha.Push((a, im)); pilha.Push((im, b));
        }
        var r = new List<SW.Point>();
        for (int i = 0; i < l.Count; i++) if (fica[i]) r.Add(l[i]);
        return r;
    }

    /// <summary>
    /// Linhas que limitam as faixas, seguindo a divisa ou o bordo de cada uma: "cheias" onde ha linha no desenho e
    /// "ligacoes" nos vaos em que a linha foi ligada para a faixa continuar (travessia de pedestres, cruzamento, boca de rua).
    /// </summary>
    private (List<List<Pt>> Cheias, List<List<Pt>> Ligacoes) LinhasDasFaixas()
    {
        var cheias = new List<List<Pt>>();
        var ligacoes = new List<List<Pt>>();
        if (_m == null) return (cheias, ligacoes);
        var porCadeia = new Dictionary<Cadeia, List<(double A, double B)>>();
        foreach (Tira t in _m.Faixas)
            foreach (Cadeia? c in new[] { t.Esq, t.Dir })
            {
                if (c == null) continue;
                double a = Math.Max(t.De, c.Inicio), b = Math.Min(t.Ate, c.Fim);
                if (b - a < 0.05) continue;
                if (!porCadeia.TryGetValue(c, out var l)) porCadeia[c] = l = new();
                l.Add((a, b));
            }
        foreach (var (c, intervalos) in porCadeia)
        {
            // a mesma linha limita duas faixas vizinhas: junta os intervalos para nao desenhar duas vezes
            intervalos.Sort();
            var juntos = new List<(double A, double B)>();
            foreach (var i in intervalos)
            {
                if (juntos.Count > 0 && i.A <= juntos[^1].B + 0.01) juntos[^1] = (juntos[^1].A, Math.Max(juntos[^1].B, i.B));
                else juntos.Add(i);
            }
            foreach (var (a, b) in juntos)
            {
                var cortes = new SortedSet<double> { a, b };
                foreach (var v in c.Vaos)
                {
                    if (v.Ate - v.De < 0.3) continue;
                    if (v.De > a && v.De < b) cortes.Add(v.De);
                    if (v.Ate > a && v.Ate < b) cortes.Add(v.Ate);
                }
                double x0 = double.NaN;
                foreach (double x1 in cortes)
                {
                    if (!double.IsNaN(x0) && x1 - x0 > 0.01)
                    {
                        double meio = 0.5 * (x0 + x1);
                        bool vao = c.Vaos.Any(v => v.Ate - v.De >= 0.3 && meio > v.De && meio < v.Ate);
                        var est = new SortedSet<double> { x0, x1 };
                        foreach (EstAf p in c.Pontos) if (p.Estaca > x0 && p.Estaca < x1) est.Add(p.Estaca);
                        // no vao a linha so tem as duas pontas: amostra para acompanhar a curva do eixo
                        if (vao) for (double x = x0 + 2; x < x1; x += 2) est.Add(x);
                        var linha = new List<Pt>(est.Count);
                        foreach (double x in est) linha.Add(_m.Eixo.Ponto(x, c.Afast(x)));
                        (vao ? ligacoes : cheias).Add(linha);
                    }
                    x0 = x1;
                }
            }
        }
        return (cheias, ligacoes);
    }

    // ------------------------------------------------------------------ vista

    private WM.Matrix Matriz()
    {
        var m = new WM.Matrix(_k, 0, 0, -_k * _e, ActualWidth / 2 - _cx * _k, ActualHeight / 2 + _cy * _k * _e);
        if (_giroTela != 0) m.RotateAt(_giroTela, ActualWidth / 2, ActualHeight / 2);
        return m;
    }

    private SW.Point Tela(SW.Point local)
    {
        var t = new SW.Point(ActualWidth / 2 + (local.X - _cx) * _k, ActualHeight / 2 - (local.Y - _cy) * _k * _e);
        return _giroTela == 0 ? t : GirarNaTela(t, _giroTela);
    }

    private SW.Point DaTela(SW.Point tela)
    {
        if (_giroTela != 0) tela = GirarNaTela(tela, -_giroTela);
        return new(_cx + (tela.X - ActualWidth / 2) / _k, _cy - (tela.Y - ActualHeight / 2) / (_k * _e));
    }

    private SW.Point GirarNaTela(SW.Point p, double graus)
    {
        double a = graus * Math.PI / 180, c = Math.Cos(a), sn = Math.Sin(a), x = p.X - ActualWidth / 2, y = p.Y - ActualHeight / 2;
        return new SW.Point(ActualWidth / 2 + x * c - y * sn, ActualHeight / 2 + x * sn + y * c);
    }

    /// <summary>Ponto do desenho de um ponto local da planta (o inverso de <see cref="Local"/> no modo 0).</summary>
    private Pt Mundo(SW.Point l)
    {
        double c = Math.Cos(_giro), sn = Math.Sin(_giro);
        return new Pt(_ox + l.X * c - l.Y * sn, _oy + l.X * sn + l.Y * c);
    }

    /// <summary>Giro da planta em graus (direcao do desenho, a partir do leste, anti-horario, que aparece para a direita).</summary>
    public double GiroGraus => _giro * 180 / Math.PI;

    /// <summary>Giro (graus) da planta quando chega uma via nova; nulo = norte para cima.</summary>
    public Func<PavimentoVisor, double>? GiroAoAbrir { get; set; }

    /// <summary>Parte do desenho que aparece no visor, em coordenadas locais (com o giro do mouse, os quatro cantos).</summary>
    private SW.Rect Visivel(double w, double h)
    {
        var r = new SW.Rect(DaTela(new SW.Point(0, h)), DaTela(new SW.Point(w, 0)));
        if (_giroTela != 0) { r.Union(DaTela(new SW.Point(0, 0))); r.Union(DaTela(new SW.Point(w, h))); }
        return r;
    }

    /// <summary>Seta do norte no canto de cima a direita, so com a planta girada; devolve o retangulo que ela ocupa.</summary>
    private SW.Rect? DesenharNorte(WM.DrawingContext dc, double w)
    {
        double g = Math.IEEERemainder(GiroGraus, 360);
        if (Math.Abs(g) < 0.5 && _giroTela == 0) return null;
        // norte do desenho na tela: (0, 1) do desenho passa por Local e Tela
        SW.Point a = Tela(Local(new Pt(_ox, _oy), 0)), b = Tela(Local(new Pt(_ox, _oy + 1), 0));
        double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
        if (l < 1e-9) return null;
        dx /= l; dy /= l;
        var c = new SW.Point(w - 22, 30);
        SW.Point ponta = new(c.X + dx * 11, c.Y + dy * 11), cauda = new(c.X - dx * 11, c.Y - dy * 11);
        SW.Point e = new(cauda.X - dy * 4, cauda.Y + dx * 4), d = new(cauda.X + dy * 4, cauda.Y - dx * 4);
        // seta de norte classica: contorno inteiro e a metade esquerda cheia
        SW.Point entalhe = new(c.X - dx * 6, c.Y - dy * 6);
        WM.Geometry Poligono(params SW.Point[] q)
        {
            var g = new WM.StreamGeometry();
            using (WM.StreamGeometryContext x = g.Open()) { x.BeginFigure(q[0], true, true); x.PolyLineTo(q[1..], true, true); }
            g.Freeze();
            return g;
        }
        dc.DrawGeometry(ToolTheme.GraphicText, null, Poligono(ponta, entalhe, d));
        dc.DrawGeometry(null, PRegua, Poligono(ponta, e, entalhe, d));
        WM.FormattedText n = Texto("N", 10, ToolTheme.GraphicText, true);
        var pn = new SW.Point(c.X + dx * 19 - n.Width / 2, c.Y + dy * 19 - n.Height / 2);
        dc.DrawText(n, pn);
        return new SW.Rect(c.X - 26, c.Y - 26, 52, 52);
    }

    /// <summary>A planta foi girada com o mouse (Alt + arrastar): novo giro em graus.</summary>
    public event Action<double>? GiroMudou;

    /// <summary>
    /// Gira a planta: o ponto do desenho no centro do visor continua no centro e a escala fica. As coordenadas locais da planta
    /// sao refeitas uma vez (VR742: medido no log); o desenho seguinte so usa a matriz.
    /// </summary>
    public void Girar(double graus, bool enquadrar = false)
    {
        double novo = Math.IEEERemainder(graus, 360) * Math.PI / 180;
        _giroTela = 0;
        if (Math.Abs(novo - _giro) < 1e-9 && !enquadrar) { InvalidateVisual(); return; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Pt centro = Mundo(new SW.Point(_cx, _cy));
        _giro = novo;
        foreach (VisorItem it in _itens) { it.Geo[0] = null; it.Local[0] = null; it.Lim[0] = SW.Rect.Empty; }
        _geoPav[0] = null; _blocosExistente = null; _existenteLeve = null; _geoDivisas = _geoLigacoes = null;
        if (_retificada) return;
        _medirDesenho = true;
        SW.Point c = Local(centro, 0);
        _cx = c.X; _cy = c.Y;
        if (enquadrar || _enquadrado) Enquadrar();
        else InvalidateVisual();
        GarantirBase();
        Civil3D2026Plugin.Infrastructure.PluginLog.Diag("PAVIMENTO", $"Visor: giro {graus:0.0}° em {sw.ElapsedMilliseconds} ms");
    }

    /// <summary>
    /// Giro que deixa a via deitada, com a estaca crescendo da esquerda para a direita: o que da a menor altura ao eixo na tela
    /// (via reta: a direcao dela; em curva, a que mais a achata). Maximizar a escala do enquadrar deixava a via reta inclinada
    /// num visor largo e baixo (SL11: 7 graus a menos), porque ela fica mais curta na horizontal.
    /// </summary>
    public double GiroDoEixo()
    {
        if (_m == null) return 0;
        var pts = new List<Pt>();
        double ini = _m.Eixo.Inicio, fim = _m.Eixo.Fim, passo = Math.Max(1, (fim - ini) / 300);
        for (double s = ini; s <= fim + 1e-6; s += passo) pts.Add(_m.Eixo.Ponto(s, 0));
        double melhor = double.MaxValue, ang = 0;
        // de 0,5 em 0,5 grau e depois de 0,02 em 0,02 em volta do melhor
        double Altura(double a)
        {
            double c = Math.Cos(a), sn = Math.Sin(a), y1 = double.MaxValue, y2 = double.MinValue;
            foreach (Pt p in pts) { double y = -p.X * sn + p.Y * c; y1 = Math.Min(y1, y); y2 = Math.Max(y2, y); }
            return y2 - y1;
        }
        for (double g = 0; g < 180; g += 0.5) { double h = Altura(g * Math.PI / 180); if (h < melhor) { melhor = h; ang = g; } }
        double g0 = ang;
        for (double g = g0 - 0.5; g <= g0 + 0.5; g += 0.02) { double h = Altura(g * Math.PI / 180); if (h < melhor) { melhor = h; ang = g; } }
        ang *= Math.PI / 180;
        // estaca crescendo para a direita
        Pt p0 = _m.Eixo.Ponto(ini, 0), p1 = _m.Eixo.Ponto(fim, 0);
        if ((p1.X - p0.X) * Math.Cos(ang) + (p1.Y - p0.Y) * Math.Sin(ang) < 0) ang += Math.PI;
        return ang * 180 / Math.PI;
    }


    /// <summary>Parte do visor livre da legenda: e nela que a via e os objetos sao enquadrados.</summary>
    private SW.Rect Util()
    {
        double w = ActualWidth, h = ActualHeight;
        // diagrama linear: fora a coluna dos titulos e as duas reguas de estacas
        if (_retificada)
            return w > DiagCab + 40 && h > 2 * DiagRegua + 20
                ? new SW.Rect(DiagCab, AltRegua, w - DiagCab, h - (ReguaDeBaixo ? 2 : 1) * AltRegua) : new SW.Rect(0, 0, w, h);
        LayoutLegenda? l = MedirLegenda();
        if (l == null) return new SW.Rect(0, 0, w, h);
        double x = l.Ret.Right + 6;
        // legenda larga demais para o visor: a vista usa o visor todo
        return w - x < w * 0.55 ? new SW.Rect(0, 0, w, h) : new SW.Rect(x, 0, w - x, h);
    }

    /// <summary>Diagrama baixo: so a regua de estacas de cima, para sobrar altura para as linhas.</summary>
    private bool ReguaDeBaixo => ActualHeight >= 170;

    /// <summary>Mostra o pavimento inteiro.</summary>
    public void Enquadrar()
    {
        if (_m == null) { InvalidateVisual(); return; }
        if (ActualWidth < 20 || ActualHeight < 20) { _enquadrarAoMedir = true; return; }
        _enquadrarAoMedir = false;
        GarantirBase();
        SW.Rect r = _limPav[Modo];
        if (r.IsEmpty) { InvalidateVisual(); return; }
        _enquadrado = true; _alturaManual = false;
        if (_retificada)
        {
            // diagrama linear: a via inteira na largura e as linhas a partir do topo, logo abaixo da regua
            Ajustar(r, 0.985, true);
            _cy = (Util().Top - ActualHeight / 2) / (_k * _e);
            InvalidateVisual();
            return;
        }
        Ajustar(r, 0.94, true);
    }

    private void Ajustar(SW.Rect r, double folga, bool recalcularExagero, double kMax = 400)
    {
        SW.Rect u = Util();
        double w = Math.Max(r.Width, 1), h = Math.Max(r.Height, 1);
        bool centrarY = true;
        if (_retificada)
        {
            // diagrama linear: a altura das linhas (px) e independente da escala horizontal. Ir ate um objeto muda so a
            // horizontal; ao enquadrar, as linhas dividem a altura do visor, de 10 a 40 px.
            double ky = _k * _e;
            _k = Math.Clamp(u.Width * folga / w, 1e-4, kMax);
            if (recalcularExagero || !_temVista) ky = AlturaDaLinha();
            else centrarY = false;
            _e = Math.Clamp(ky / _k, 1e-3, 1e4);
        }
        else
        {
            _e = 1;
            _k = Math.Clamp(Math.Min(u.Width * folga / w, u.Height * folga / h), 1e-4, kMax);
        }
        // o centro do retangulo vai para o centro da parte livre do visor
        _cx = r.X + r.Width / 2 - (u.X + u.Width / 2 - ActualWidth / 2) / _k;
        if (centrarY) _cy = r.Y + r.Height / 2 + (u.Y + u.Height / 2 - ActualHeight / 2) / (_k * _e);
        _temVista = true;
        InvalidateVisual();
    }

    /// <summary>Leva a vista ate os objetos dados, se nao estiverem inteiros e num tamanho bom de ver.</summary>
    public void Mostrar(IEnumerable<string> chaves)
    {
        if (_m == null || ActualWidth < 20) return;
        var set = new HashSet<string>(chaves);
        SW.Rect r = SW.Rect.Empty;
        foreach (VisorItem it in _itens.Where(i => set.Contains(i.Chave)))
        {
            Garantir(it);
            if (!it.Lim[Modo].IsEmpty) r.Union(it.Lim[Modo]);
        }
        if (r.IsEmpty) return;
        SW.Point a = Tela(new SW.Point(r.Left, r.Bottom)), b = Tela(new SW.Point(r.Right, r.Top));
        var naTela = new SW.Rect(a, b);
        SW.Rect u = Util();
        // fica como esta se o objeto ja aparece inteiro, fora da legenda, ocupando pelo menos 1/5 do visor
        bool grande = naTela.Width >= 0.2 * u.Width || naTela.Height >= 0.2 * u.Height;
        if (u.Contains(naTela) && grande) { InvalidateVisual(); return; }
        double margem = Math.Max(10, 0.35 * Math.Max(r.Width, r.Height));
        r.Inflate(margem, _retificada ? 0 : margem);
        _enquadrado = false;
        Ajustar(r, 0.9, false, 30);
    }

    /// <summary>Linha, na tela, que atravessa a via na estaca dada (para marcar nela o cursor de outro visor); null se a estaca nao aparece.</summary>
    public (SW.Point A, SW.Point B)? LinhaDaEstaca(double s)
    {
        if (_m == null || !_temVista || ActualWidth < 20 || s < _m.Eixo.Inicio - 1e-6 || s > _m.Eixo.Fim + 1e-6) return null;
        if (_retificada)
        {
            double x = Tela(new SW.Point(s, 0)).X;
            SW.Rect u = Util();
            return x < u.Left || x > u.Right ? null : (new SW.Point(x, u.Top), new SW.Point(x, u.Bottom));
        }
        // planta: transversal ao eixo, na largura das faixas daquela estaca
        double esq = -10, dir = 10;
        var faixas = _m.Faixas.Where(t => t.Cobre(s)).ToList();
        if (faixas.Count > 0) { esq = faixas.Min(t => t.AfastEsq(s)) - 2; dir = faixas.Max(t => t.AfastDir(s)) + 2; }
        SW.Point a = Tela(Local(_m.Eixo.Ponto(s, esq), 0)), b = Tela(Local(_m.Eixo.Ponto(s, dir), 0));
        var janela = new SW.Rect(0, 0, ActualWidth, ActualHeight);
        return janela.Contains(a) || janela.Contains(b) ? (a, b) : null;
    }

    // ------------------------------------------------------------------ desenho

    private WM.FormattedText Texto(string t, double tam, WM.Brush cor, bool forte = false)
        => new(t, Br, SW.FlowDirection.LeftToRight, forte ? FonteForte : Fonte, tam, cor, WM.VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>
    /// Rotulo numa placa escura, centrado no ponto. Nao desenha (e devolve false) se bater em outro rotulo, na legenda ou
    /// na escala: os retangulos ja usados ficam em <paramref name="ocupado"/>.
    /// </summary>
    private static bool Rotular(WM.DrawingContext dc, WM.FormattedText ft, SW.Point p, List<SW.Rect> ocupado)
    {
        var placa = new SW.Rect(p.X - ft.Width / 2 - 3, p.Y - ft.Height / 2 - 1, ft.Width + 6, ft.Height + 2);
        var comFolga = placa;
        comFolga.Inflate(2, 1);
        foreach (SW.Rect o in ocupado) if (o.IntersectsWith(comFolga)) return false;
        dc.DrawRoundedRectangle(FundoRotulo, null, placa, 2, 2);
        dc.DrawText(ft, new SW.Point(placa.X + 3, placa.Y + 1));
        ocupado.Add(placa);
        return true;
    }

    private static WM.Geometry Em(WM.Geometry g, WM.Transform t)
    {
        var grupo = new WM.GeometryGroup { FillRule = WM.FillRule.EvenOdd, Transform = t };
        grupo.Children.Add(g);
        return grupo;
    }

    private bool Realcado(VisorItem it) => ReferenceEquals(it, _sobre) || Realce.Contains(it.Chave)
        || (_sobreLegenda != null && it.Tipo == VisorTipo.Trecho && it.Solucao.Equals(_sobreLegenda, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>
    /// Vista fixa: tudo menos os realces. So e refeita quando a vista (zoom, pan, tamanho), os dados, a selecao ou o que se
    /// exibe mudam; o cursor passando por cima dos objetos refaz so a camada dos realces (<see cref="Sobrepor"/>).
    /// </summary>
    protected override void OnRender(WM.DrawingContext dc)
    {
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(ToolTheme.GraphicBack, null, new SW.Rect(0, 0, w, h));
        _areasLegenda.Clear(); _simbolosLegenda.Clear(); _retLegenda = null;
        if (_m != null && _temVista && w >= 20 && h >= 20)
        {
            GarantirBase();
            if (_retificada) DesenharDiagrama(dc, w, h);
            else DesenharPlanta(dc, w, h);
        }
        Sobrepor();
        // medido depois de girar (as locais da planta sao refeitas no primeiro desenho) e quando passa de 40 ms
        if (_medirDesenho || relogio.ElapsedMilliseconds > 40)
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("PAVIMENTO", $"Visor: desenho {(_retificada ? "do diagrama" : "da planta")} em {relogio.Elapsed.TotalMilliseconds:0.0} ms{(_medirDesenho ? " (depois do giro)" : "")}");
        _medirDesenho = false;
    }

    /// <summary>Refaz so os realces (objeto sob o cursor, linha da lista sob o cursor, selecao).</summary>
    public void AtualizarRealce() => Sobrepor();

    private void Sobrepor()
    {
        using WM.DrawingContext dc = _camada.RenderOpen();
        double w = ActualWidth, h = ActualHeight;
        if (_m == null || !_temVista || w < 20 || h < 20) return;
        int modo = Modo;
        var mt = new WM.MatrixTransform(Matriz());
        mt.Freeze();
        SW.Rect visivel = Visivel(w, h);
        SW.Rect u = modo == 1 ? Util() : new SW.Rect(0, 0, w, h);
        // os realces nao passam por cima da legenda (planta) nem da coluna dos titulos e das reguas (diagrama)
        WM.Geometry recorte = new WM.RectangleGeometry(u);
        if (modo == 0 && _retLegenda is SW.Rect leg)
            recorte = WM.Geometry.Combine(recorte, new WM.RectangleGeometry(leg), WM.GeometryCombineMode.Exclude, null);
        var limites = new List<PavTrecho>();
        var linhasRealcadas = new HashSet<int>();
        dc.PushClip(recorte);
        foreach (VisorItem it in _itens)
        {
            bool sel = Selecionados.Contains(it.Chave), sobre = Realcado(it);
            if (!sel && !sobre) continue;
            if (it.Tipo == VisorTipo.Trecho && !VerTrechos) continue;
            if (it.Tipo == VisorTipo.Area && !VerAreas) continue;
            if (it.Tipo == VisorTipo.Pendencia && !VerPendencias) continue;
            Garantir(it);
            if (it.Geo[modo] == null || it.Lim[modo].IsEmpty || !it.Lim[modo].IntersectsWith(visivel)) continue;
            if (sel) dc.DrawGeometry(null, PSel, Em(it.Geo[modo]!, mt));
            if (sobre) dc.DrawGeometry(null, PSobre, Em(it.Geo[modo]!, mt));
            if (modo != 1) continue;
            if (it.Dado is PavTrecho t && limites.Count < 12) limites.Add(t);
            if (sobre && it.Dado is int n && _linhaFaixa.TryGetValue(n, out int linha)) linhasRealcadas.Add(linha);
        }
        if (modo == 1)
            foreach (PavTrecho t in limites)
                foreach (double s in new[] { t.Inicio, t.Fim })
                {
                    double x = Tela(new SW.Point(s, 0)).X;
                    dc.DrawLine(PLimite, new SW.Point(x, u.Top), new SW.Point(x, u.Bottom));
                }
        dc.Pop();

        if (modo == 0)
        {
            if (_sobreLegenda != null)
                foreach (var (area, _, nome) in _areasLegenda)
                    if (nome == _sobreLegenda) dc.DrawRectangle(SobreLinhaLegenda, null, area);
            return;
        }
        // diagrama: estaca inicial do trecho na regua de cima e final na de baixo; titulo da faixa sob o cursor aceso
        var ocupado = new List<SW.Rect>();
        if (AltRegua > 0) foreach (PavTrecho t in limites)
        {
            double x1 = Tela(new SW.Point(t.Inicio, 0)).X, x2 = Tela(new SW.Point(t.Fim, 0)).X;
            if (x1 >= u.Left && x1 <= u.Right) Rotular(dc, Texto(Estaca.Texto(t.Inicio), 10, Branco), new SW.Point(x1, u.Top - DiagRegua / 2), ocupado);
            if (x2 >= u.Left && x2 <= u.Right)
                Rotular(dc, Texto(Estaca.Texto(t.Fim), 10, Branco), new SW.Point(x2, ReguaDeBaixo ? u.Bottom + DiagRegua / 2 : u.Top - DiagRegua / 2), ocupado);
        }
        foreach (int i in linhasRealcadas)
        {
            double y1 = Math.Max(u.Top, YLinha(i)), y2 = Math.Min(u.Bottom, YLinha(i + 1));
            if (y2 > y1) dc.DrawRectangle(SobreTitulo, null, new SW.Rect(0, y1, u.Left, y2 - y1));
        }
    }

    // ------------------------------------------------------------------ planta

    private void DesenharPlanta(WM.DrawingContext dc, double w, double h)
    {
        if (_m == null) return;
        const int modo = 0;
        var mt = new WM.MatrixTransform(Matriz());
        mt.Freeze();
        SW.Rect visivel = Visivel(w, h);

        if (_geoPav[0] != null) dc.DrawGeometry(FundoPav, null, Em(_geoPav[0]!, mt));

        bool Ve(VisorItem it)
        {
            Garantir(it);
            return !it.Lim[modo].IsEmpty && it.Lim[modo].IntersectsWith(visivel);
        }

        if (VerTrechos)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Trecho && Ve(i)))
                dc.DrawGeometry(Hachura(it.Cor, it.Padrao), PTrecho, Em(it.Geo[modo]!, mt));
        // limites das faixas: linha cheia onde ha divisa no desenho, tracejada onde ela foi ligada
        if (_geoDivisas != null) dc.DrawGeometry(null, PFaixa, Em(_geoDivisas, mt));
        if (_geoLigacoes != null) dc.DrawGeometry(null, PLigacao, Em(_geoLigacoes, mt));
        if (_geoPav[0] != null) dc.DrawGeometry(null, PPav, Em(_geoPav[0]!, mt));
        if (VerExistente && _blocosExistente != null && TransparenciaExistente < 100)
        {
            WM.Pen caneta = CanetaExistente(TransparenciaExistente);
            // de longe (menos de 2,5 px por metro) uma versao leve inteira, a mais grossa que nao desvia mais de 0,6 px;
            // de perto, so os blocos que aparecem
            if (_k < 2.5 && _existenteLeve is { Count: > 0 })
            {
                WM.Geometry leve = _existenteLeve[0].Geo;
                foreach (var (tol, geo) in _existenteLeve)
                    if (tol * _k <= 0.6) leve = geo;
                dc.DrawGeometry(null, caneta, Em(leve, mt));
            }
            else
                foreach (Bloco b in _blocosExistente)
                    if (!b.Lim.IsEmpty && b.Lim.IntersectsWith(visivel)) dc.DrawGeometry(null, caneta, Em(b.Geo, mt));
        }
        // areas por cima do bordo: o tracejado delas corre junto dele
        if (VerAreas)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Area && Ve(i)))
                dc.DrawGeometry(LaranjaFraco, PArea, Em(it.Geo[modo]!, mt));

        (double sMin, double sMax) = EstacasVisiveis();
        var estacas = VerEstacas ? DesenharEixo(dc, sMin, sMax) : new List<(SW.Point, string)>();

        // pendencia de bordo e de divisa ja aparece como ligacao tracejada; a de tira estreita ganha a linha dela
        if (VerPendencias)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Pendencia && i.Dado is Pendencia { Tipo: "estreita" } && Ve(i)))
                dc.DrawGeometry(null, PEstreita, Em(it.Geo[modo]!, mt));

        // textos: nenhum cobre outro, nem a legenda, nem a escala. Ordem de preferencia: trechos (marcados primeiro),
        // areas, estacas e numeros das faixas. O que nao cabe some e volta com o zoom.
        var ocupado = new List<SW.Rect> { DesenharEscala(dc) };
        if (DesenharNorte(dc, w) is SW.Rect norte) ocupado.Add(norte);
        LayoutLegenda? legenda = MedirLegenda();
        if (legenda != null) { ocupado.Add(legenda.Ret); _retLegenda = legenda.Ret; }

        var comRotulo = new List<VisorItem>();
        foreach (VisorItem it in _itens)
        {
            if (it.Rotulo.Length == 0 || it.Tipo == VisorTipo.Faixa || it.Tipo == VisorTipo.Pendencia) continue;
            if (it.Tipo == VisorTipo.Area && !VerAreas) continue;
            if (it.Tipo == VisorTipo.Trecho && !VerTrechos) continue;
            if (Ve(it)) comRotulo.Add(it);
        }
        int Ordem(VisorItem it) => (it.Tipo == VisorTipo.Trecho ? 0 : 2) + (Selecionados.Contains(it.Chave) ? 0 : 1);
        foreach (VisorItem it in comRotulo.OrderBy(Ordem).ThenByDescending(i => i.AreaM2))
        {
            WM.FormattedText ft = Texto(it.Rotulo, 11, it.Tipo == VisorTipo.Area ? Laranja : Branco, it.Tipo == VisorTipo.Trecho);
            // so rotula o que e maior que a placa: objeto fino (faixa vista de longe) fica so com a cor
            double alturaPlaca = ft.Height + 2, areaPlaca = (ft.Width + 6) * alturaPlaca;
            if (it.Espessura * _k < 0.6 * alturaPlaca || it.AreaM2 * _k * _k < 2 * areaPlaca) continue;
            SW.Point p = Tela(it.Pos[modo]);
            if (p.X < 0 || p.Y < 0 || p.X > w || p.Y > h) continue;
            Rotular(dc, ft, p, ocupado);
        }
        foreach (var (p, texto) in estacas)
            Rotular(dc, Texto(texto, 10, Vermelho), p, ocupado);

        if (VerNumeros && sMax > sMin)
        {
            double passo = Math.Max(150 / _k, (sMax - sMin) / 40);
            foreach (var (faixa, pos, s) in _m.Rotulos(sMin, sMax, passo))
            {
                // numero so em faixa com largura na tela para ele
                if ((faixa.AfastDir(s) - faixa.AfastEsq(s)) * _k < 11) continue;
                SW.Point p = Tela(Local(pos, 0));
                if (p.X < 0 || p.Y < 0 || p.X > w || p.Y > h) continue;
                Rotular(dc, Texto(faixa.Numero.ToString(Br), 11, Branco, true), p, ocupado);
            }
        }

        if (legenda != null) DesenharLegenda(dc, legenda);
    }

    // ------------------------------------------------------------------ diagrama linear

    /// <summary>Posicao vertical, na tela, do topo da linha i do diagrama.</summary>
    private double YLinha(double i) => Tela(new SW.Point(0, -i)).Y;

    private string TituloDaLinha(int i)
    {
        if (i < 0 || i >= _linhas.Count) return "";
        if (_linhas[i].Length > 0) return _linhas[i];
        // linhas seguintes das areas nao repetem o titulo no desenho
        for (int k = i - 1; k >= 0; k--) if (_linhas[k].Length > 0) return _linhas[k];
        return "";
    }

    /// <summary>De quantas em quantas estacas sai o numero e a marca, conforme o zoom.</summary>
    private (int Numero, int Marca) PassoDasEstacas()
    {
        double pxEstaca = 20 * _k;
        int cada = 1;
        foreach (int n in new[] { 1, 2, 5, 10, 20, 50, 100 }) { cada = n; if (pxEstaca * n >= 46) break; }
        return (cada, pxEstaca >= 7 ? 1 : cada);
    }

    /// <summary>
    /// Diagrama linear, como o das pranchas de pavimentacao: titulo de cada linha na coluna da esquerda, regua de estacas
    /// em cima e embaixo, e em cada linha a barra de cada trecho, da estaca inicial a final, com a hachura da solucao.
    /// </summary>
    private void DesenharDiagrama(WM.DrawingContext dc, double w, double h)
    {
        if (_m == null) return;
        GarantirLinhas();
        SW.Rect u = Util();
        int n = _linhas.Count;
        double ky = _k * _e;
        var mt = new WM.MatrixTransform(Matriz());
        mt.Freeze();
        SW.Rect visivel = new(DaTela(new SW.Point(u.Left, u.Bottom)), DaTela(new SW.Point(u.Right, u.Top)));
        (double viaIni, double viaFim) = ExtensaoDaVia();
        double xIni = Tela(new SW.Point(viaIni, 0)).X, xFim = Tela(new SW.Point(viaFim, 0)).X;
        double yTopo = YLinha(0), yBase = YLinha(n);
        (double sMin, double sMax) = EstacasVisiveis();
        (int cadaNumero, _) = PassoDasEstacas();

        bool Ve(VisorItem it)
        {
            Garantir(it);
            return it.Geo[1] != null && !it.Lim[1].IsEmpty && it.Lim[1].IntersectsWith(visivel);
        }

        dc.PushClip(new WM.RectangleGeometry(u));
        if (xFim > xIni && yBase > yTopo)
            dc.DrawRectangle(FundoLinha, null, new SW.Rect(xIni, yTopo, xFim - xIni, yBase - yTopo));
        // a linha da faixa fica mais clara onde a faixa existe
        foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Faixa && Ve(i)))
            dc.DrawGeometry(FundoPav, null, Em(it.Geo[1]!, mt));
        if (VerEstacas && sMax - sMin > 0.5)
        {
            int e0 = (int)Math.Ceiling(sMin / 20 - 1e-9), e1 = (int)Math.Floor(sMax / 20 + 1e-9);
            for (int e = e0; e <= e1; e++)
            {
                if (e % cadaNumero != 0) continue;
                double x = Tela(new SW.Point(e * 20.0, 0)).X;
                dc.DrawLine(PGrade, new SW.Point(x, Math.Max(yTopo, u.Top)), new SW.Point(x, Math.Min(yBase, u.Bottom)));
            }
        }
        if (VerAreas)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Area && Ve(i)))
                dc.DrawGeometry(LaranjaFraco, PArea, Em(it.Geo[1]!, mt));
        if (VerTrechos)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Trecho && Ve(i)))
                dc.DrawGeometry(Hachura(it.Cor, it.Padrao), PTrecho, Em(it.Geo[1]!, mt));
        if (VerPendencias)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Pendencia && Ve(i)))
                dc.DrawGeometry(null, PEstreita, Em(it.Geo[1]!, mt));
        for (int i = 0; i <= n; i++)
        {
            double y = YLinha(i);
            dc.DrawLine(PMoldura, new SW.Point(Math.Max(xIni, u.Left), y), new SW.Point(Math.Min(xFim, u.Right), y));
        }
        dc.DrawLine(PMoldura, new SW.Point(xIni, yTopo), new SW.Point(xIni, yBase));
        dc.DrawLine(PMoldura, new SW.Point(xFim, yTopo), new SW.Point(xFim, yBase));

        // texto de cada barra: solucao, extensao e area quando cabem; so a solucao quando a barra e curta
        if (ky >= 13)
        {
            var ocupado = new List<SW.Rect>();
            // barras de Alargamento, que ficam por cima das de faixa inteira na mesma linha: o texto da barra de baixo vai
            // para o maior pedaco dela que continua a vista
            var porCima = VerTrechos
                ? _itens.Where(i => i.Tipo == VisorTipo.Trecho && i.Dado is PavTrecho { Modo: PavTrecho.Fatia } && Ve(i)).Select(i => i.Lim[1]).ToList()
                : new List<SW.Rect>();
            void NaBarra(VisorItem it, string longo, string curto, WM.Brush cor, bool forte, bool embaixo = false)
            {
                SW.Rect r = it.Lim[1];
                double e1 = r.Left, e2 = r.Right;
                // Alargamento em pedacos: o texto vai no maior
                if (it.Dado is PavTrecho tp && Pedacos(tp) is { Count: > 1 } pd)
                {
                    var maior = pd.OrderByDescending(p => p.Ate - p.De).First();
                    e1 = maior.De; e2 = maior.Ate;
                }
                if (embaixo)
                {
                    // tira da barra os intervalos cobertos e fica com o maior que sobra
                    var cortes = porCima.Where(o => o.Left < r.Right && o.Right > r.Left && o.Top < r.Bottom && o.Bottom > r.Top)
                        .OrderBy(o => o.Left).ToList();
                    double ini = r.Left, melhor = -1;
                    foreach (SW.Rect o in cortes)
                    {
                        if (o.Left - ini > melhor) { melhor = o.Left - ini; e1 = ini; e2 = o.Left; }
                        ini = Math.Max(ini, o.Right);
                    }
                    if (r.Right - ini > melhor) { melhor = r.Right - ini; e1 = ini; e2 = r.Right; }
                    if (melhor <= 0) return;
                }
                double x1 = Math.Max(Tela(new SW.Point(e1, 0)).X, u.Left), x2 = Math.Min(Tela(new SW.Point(e2, 0)).X, u.Right);
                double yc = Tela(new SW.Point(0, r.Y + r.Height / 2)).Y;
                if (x2 - x1 < 12) return;
                WM.FormattedText ft = Texto(longo, 10, cor, forte);
                if (ft.Width + 12 > x2 - x1) ft = Texto(curto, 10, cor, forte);
                if (ft.Width + 8 > x2 - x1) return;
                // so quando o texto cabe inteiro na altura do visor
                if (yc - ft.Height / 2 - 1 < u.Top || yc + ft.Height / 2 + 1 > u.Bottom) return;
                Rotular(dc, ft, new SW.Point((x1 + x2) / 2, yc), ocupado);
            }
            if (VerTrechos)
                foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Trecho && Ve(i))
                    .OrderBy(i => i.Dado is PavTrecho { Modo: PavTrecho.Fatia } ? 0 : 1).ThenBy(i => Selecionados.Contains(i.Chave) ? 0 : 1))
                {
                    string longo = it.Dado is PavTrecho t
                        ? $"{it.Rotulo}   {Extensao(t).ToString("0.00", Br)} m   {t.Area.ToString("#,##0.0", Br)} m²" : it.Rotulo;
                    NaBarra(it, longo, it.Rotulo, Branco, true, embaixo: it.Dado is PavTrecho { Modo: PavTrecho.Inteira });
                }
            if (VerAreas)
                foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Area && i.Rotulo.Length > 0 && Ve(i)))
                    NaBarra(it, it.Rotulo, it.Rotulo, Laranja, false);
        }
        dc.Pop();

        // coluna dos titulos
        dc.DrawRectangle(ToolTheme.GraphicBack, null, new SW.Rect(0, 0, u.Left, h));
        dc.PushClip(new WM.RectangleGeometry(new SW.Rect(0, u.Top, u.Left, u.Height)));
        for (int i = 0; i < n; i++)
        {
            double y1 = YLinha(i), y2 = YLinha(i + 1);
            if (y2 < u.Top || y1 > u.Bottom) continue;
            dc.DrawLine(PMoldura, new SW.Point(0, y1), new SW.Point(u.Left, y1));
            if (_linhas[i].Length == 0 || ky < 10) continue;
            WM.FormattedText ft = Texto(_linhas[i], ky >= 14 ? 10 : 9, ToolTheme.GraphicText, true);
            dc.DrawText(ft, new SW.Point(6, (y1 + y2) / 2 - ft.Height / 2));
        }
        dc.DrawLine(PMoldura, new SW.Point(0, yBase), new SW.Point(u.Left, yBase));
        dc.Pop();

        if (AltRegua > 0) Regua(dc, 0, u, sMin, sMax, emCima: true);
        if (AltRegua > 0 && ReguaDeBaixo) Regua(dc, h - DiagRegua, u, sMin, sMax, emCima: false);
        dc.DrawLine(PMoldura, new SW.Point(u.Left, 0), new SW.Point(u.Left, h));
    }

    /// <summary>Regua de estacas do diagrama: marca a cada estaca e numero de N em N, conforme o zoom.</summary>
    private void Regua(WM.DrawingContext dc, double y, SW.Rect u, double sMin, double sMax, bool emCima)
    {
        double w = ActualWidth;
        dc.DrawRectangle(FundoRegua, null, new SW.Rect(0, y, w, DiagRegua));
        double borda = emCima ? y + DiagRegua : y;
        dc.DrawLine(PMoldura, new SW.Point(0, borda), new SW.Point(w, borda));
        WM.FormattedText titulo = Texto("ESTACAS", 9, ToolTheme.GraphicText, true);
        dc.DrawText(titulo, new SW.Point(6, y + (DiagRegua - titulo.Height) / 2));
        if (!VerEstacas || sMax - sMin < 0.5) return;
        dc.PushClip(new WM.RectangleGeometry(new SW.Rect(u.Left, y, u.Width, DiagRegua)));
        (int cadaNumero, int cadaMarca) = PassoDasEstacas();
        int e0 = (int)Math.Ceiling(sMin / 20 - 1e-9), e1 = (int)Math.Floor(sMax / 20 + 1e-9);
        double ultimo = double.MinValue;
        for (int e = e0; e <= e1; e++)
        {
            if (e % cadaMarca != 0) continue;
            double x = Tela(new SW.Point(e * 20.0, 0)).X;
            bool numero = e % cadaNumero == 0;
            double t = numero ? 5 : 3;
            dc.DrawLine(PRegua, new SW.Point(x, borda), new SW.Point(x, emCima ? borda - t : borda + t));
            if (!numero) continue;
            WM.FormattedText ft = Texto(e.ToString(Br), 10, ToolTheme.GraphicText);
            double tx = x + 3;
            if (tx < ultimo + 6) continue;
            dc.DrawText(ft, new SW.Point(tx, emCima ? y : y + DiagRegua - ft.Height));
            ultimo = tx + ft.Width;
        }
        dc.Pop();
    }

    // ------------------------------------------------------------------ estacas e escala (planta)

    private (double, double) EstacasVisiveis()
    {
        if (_m == null) return (0, 0);
        double w = ActualWidth, h = ActualHeight;
        if (_retificada)
        {
            SW.Rect u = Util();
            return (Math.Max(_m.Eixo.Inicio, DaTela(new SW.Point(u.Left, 0)).X), Math.Min(_m.Eixo.Fim, DaTela(new SW.Point(u.Right, 0)).X));
        }
        double a = double.MaxValue, b = double.MinValue;
        // a vista em planta pode pegar so um pedaco da via: projeta uma malha de pontos da tela no eixo
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 2; j++)
            {
                SW.Point l = DaTela(new SW.Point(w * i / 4, h * j / 2));
                double s = _m.Eixo.Projetar(Mundo(l)).Estaca;
                a = Math.Min(a, s); b = Math.Max(b, s);
            }
        double folga = 60 / _k;
        return (Math.Max(_m.Eixo.Inicio, a - folga), Math.Min(_m.Eixo.Fim, b + folga));
    }

    /// <summary>Planta: desenha o eixo e as marcas de estaca; devolve os numeros das estacas (posicao na tela e texto) para a fase dos textos.</summary>
    private List<(SW.Point, string)> DesenharEixo(WM.DrawingContext dc, double sMin, double sMax)
    {
        var numeros = new List<(SW.Point, string)>();
        if (_m == null || sMax - sMin < 0.5) return numeros;
        SW.Point P(double s, double afast) => Tela(Local(_m.Eixo.Ponto(s, afast), 0));
        double passoLinha = Math.Max(2, (sMax - sMin) / 300);
        var g = new WM.StreamGeometry();
        using (WM.StreamGeometryContext c = g.Open())
        {
            c.BeginFigure(P(sMin, 0), false, false);
            for (double s = sMin + passoLinha; s < sMax; s += passoLinha) c.LineTo(P(s, 0), true, true);
            c.LineTo(P(sMax, 0), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, PEixo, g);

        // marcas a cada estaca (20 m); o numero aparece de N em N estacas conforme o zoom
        (int cada, int marcaCada) = PassoDasEstacas();
        int e0 = (int)Math.Ceiling(sMin / 20 - 1e-9), e1 = (int)Math.Floor(sMax / 20 + 1e-9);
        for (int e = e0; e <= e1; e++)
        {
            if (e % marcaCada != 0) continue;
            double s = e * 20.0;
            bool comNumero = e % cada == 0;
            double meia = (comNumero ? 5 : 3) / _k;
            SW.Point a = P(s, -meia), b = P(s, meia);
            dc.DrawLine(PMarca, a, b);
            if (!comNumero) continue;
            // numero do lado esquerdo, fora do pavimento (nao cobre faixa nem trecho), com uma marca no bordo
            SW.Point d = new(a.X - b.X, a.Y - b.Y);
            double l = Math.Max(1e-6, Math.Sqrt(d.X * d.X + d.Y * d.Y));
            double borda = BordaEsquerda(s);
            SW.Point o = a;
            if (!double.IsNaN(borda) && borda < -meia)
            {
                o = P(s, borda);
                dc.DrawLine(PMarca, o, new SW.Point(o.X + d.X / l * 4, o.Y + d.Y / l * 4));
            }
            numeros.Add((new SW.Point(o.X + d.X / l * 12, o.Y + d.Y / l * 12), e.ToString(Br)));
        }
        return numeros;
    }

    private static readonly WM.Pen PMarca = Caneta(Vermelho, 1);

    /// <summary>Afastamento do limite esquerdo do pavimento numa estaca (o menor entre as faixas que passam ali); NaN sem faixa.</summary>
    private double BordaEsquerda(double s)
    {
        double m = double.NaN;
        if (_m == null) return m;
        foreach (Tira t in _m.Faixas)
        {
            if (t.Esq == null || !t.Cobre(s)) continue;
            double a = t.AfastEsq(s);
            if (double.IsNaN(m) || a < m) m = a;
        }
        return m;
    }

    /// <summary>Barra de escala no canto inferior direito da planta; devolve o retangulo que ela ocupa.</summary>
    private SW.Rect DesenharEscala(WM.DrawingContext dc)
    {
        double alvo = 90 / _k, valor = 1;
        foreach (double v in new[] { 1.0, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }) { valor = v; if (v >= alvo) break; }
        double px = valor * _k, x2 = ActualWidth - 10, y = ActualHeight - 10;
        dc.DrawLine(PRegua, new SW.Point(x2 - px, y), new SW.Point(x2, y));
        dc.DrawLine(PRegua, new SW.Point(x2 - px, y - 4), new SW.Point(x2 - px, y));
        dc.DrawLine(PRegua, new SW.Point(x2, y - 4), new SW.Point(x2, y));
        WM.FormattedText ft = Texto(valor.ToString("0", Br) + " m", 10, ToolTheme.GraphicText);
        dc.DrawText(ft, new SW.Point(x2 - ft.Width, y - 6 - ft.Height));
        double larg = Math.Max(px, ft.Width) + 8;
        return new SW.Rect(x2 - larg + 4, y - 10 - ft.Height, larg, ft.Height + 14);
    }

    /// <summary>Tamanho e textos da legenda (canto superior esquerdo); nulo quando ela esta desligada ou nao cabe no visor.</summary>
    private sealed record LayoutLegenda(SW.Rect Ret, List<WM.FormattedText> Nomes, List<WM.FormattedText> Areas, List<(WM.Pen Caneta, WM.FormattedText Texto)> Simbolos);

    /// <summary>Nome do simbolo do bordo existente na legenda (o painel abre nele o menu da Transparency).</summary>
    public const string SimboloExistente = "Bordo existente";

    private const double LegLinha = 17, LegMargem = 7, LegQuadro = 11;

    private LayoutLegenda? MedirLegenda()
    {
        // a legenda e da planta; o diagrama linear ja traz o nome da solucao em cada barra
        if (!VerLegenda || _retificada || _legenda.Count == 0) return null;
        var nomes = _legenda.Select(l => Texto(l.Nome, 11, Branco, l.Nome.Equals(SolucaoAtual, StringComparison.CurrentCultureIgnoreCase))).ToList();
        var areas = _legenda.Select(l => Texto(l.Trechos > 0 ? l.Area.ToString("#,##0.0", Br) + " m²" : "", 11, ToolTheme.GraphicText)).ToList();
        double wNome = nomes.Max(t => t.Width), wArea = areas.Max(t => t.Width);
        var simbolos = new (string Nome, WM.Pen Caneta, bool Ligado)[]
        {
            ("Eixo", PEixo, VerEstacas), ("Bordo do pavimento", PPav, true),
            // na legenda o simbolo nao some: a Transparency dele para em 60 %
            (SimboloExistente, CanetaExistente(Math.Min(TransparenciaExistente, 60)), VerExistente && _existente.Count > 0),
            ("Área", PArea, VerAreas), ("Ligação de faixa", PLigacao, true),
        };
        var txtSimb = simbolos.Where(s => s.Ligado).Select(s => (s.Caneta, Texto: Texto(s.Nome, 10, ToolTheme.GraphicText))).ToList();
        double soSolucoes = LegMargem * 2 + LegQuadro + 6 + wNome + (wArea > 0 ? 12 + wArea : 0);
        double largura = Math.Max(soSolucoes, LegMargem * 2 + 26 + (txtSimb.Count > 0 ? txtSimb.Max(t => t.Texto.Width) : 0));
        double altura = LegMargem * 2 + _legenda.Count * LegLinha + (txtSimb.Count > 0 ? 6 + txtSimb.Count * 14 : 0);
        if (altura > ActualHeight - 30 && txtSimb.Count > 0)
        {
            // visor baixo: ficam so as solucoes
            txtSimb.Clear();
            altura = LegMargem * 2 + _legenda.Count * LegLinha;
            largura = soSolucoes;
        }
        if (altura > ActualHeight - 12 || largura > ActualWidth * 0.6) return null;
        return new LayoutLegenda(new SW.Rect(8, 8, largura, altura), nomes, areas, txtSimb);
    }

    private void DesenharLegenda(WM.DrawingContext dc, LayoutLegenda lay)
    {
        double x = lay.Ret.X, y = lay.Ret.Y, largura = lay.Ret.Width;
        dc.DrawRectangle(FundoLegenda, PMoldura, lay.Ret);
        double yy = y + LegMargem;
        for (int i = 0; i < _legenda.Count; i++)
        {
            VisorLegenda l = _legenda[i];
            var linha = new SW.Rect(x + 1, yy - 1, largura - 2, LegLinha);
            bool atual = l.Nome.Equals(SolucaoAtual, StringComparison.CurrentCultureIgnoreCase);
            var rq = new SW.Rect(x + LegMargem, yy + 2, LegQuadro, LegQuadro);
            dc.DrawRectangle(Hachura(l.Cor, l.Padrao, legenda: true), atual ? PSel : PMoldura, rq);
            dc.DrawText(lay.Nomes[i], new SW.Point(x + LegMargem + LegQuadro + 6, yy));
            if (lay.Areas[i].Width > 0) dc.DrawText(lay.Areas[i], new SW.Point(x + largura - LegMargem - lay.Areas[i].Width, yy));
            _areasLegenda.Add((linha, new SW.Rect(rq.X - 3, linha.Y, rq.Width + 6, linha.Height), l.Nome));
            yy += LegLinha;
        }
        if (lay.Simbolos.Count > 0)
        {
            yy += 3;
            dc.DrawLine(PMoldura, new SW.Point(x + LegMargem, yy), new SW.Point(x + largura - LegMargem, yy));
            yy += 3;
            foreach (var (caneta, texto) in lay.Simbolos)
            {
                dc.DrawLine(caneta, new SW.Point(x + LegMargem, yy + 7), new SW.Point(x + LegMargem + 20, yy + 7));
                dc.DrawText(texto, new SW.Point(x + LegMargem + 26, yy));
                _simbolosLegenda.Add((new SW.Rect(x + 1, yy, largura - 2, 14), texto.Text));
                yy += 14;
            }
        }
    }

    // ------------------------------------------------------------------ cursor

    private string? LegendaEm(SW.Point p)
    {
        foreach (var (area, _, nome) in _areasLegenda) if (area.Contains(p)) return nome;
        return null;
    }

    private bool NoQuadroDaLegenda(SW.Point p)
    {
        foreach (var (_, quadro, _) in _areasLegenda) if (quadro.Contains(p)) return true;
        return false;
    }

    private static bool Dentro(List<List<SW.Point>> aneis, SW.Point p)
    {
        bool dentro = false;
        foreach (List<SW.Point> a in aneis)
            for (int i = 0, j = a.Count - 1; i < a.Count; j = i++)
                if ((a[i].Y > p.Y) != (a[j].Y > p.Y) && p.X < (a[j].X - a[i].X) * (p.Y - a[i].Y) / (a[j].Y - a[i].Y) + a[i].X)
                    dentro = !dentro;
        return dentro;
    }

    private double DistTela(List<List<SW.Point>> linhas, SW.Point tela)
    {
        double melhor = double.MaxValue;
        foreach (List<SW.Point> l in linhas)
            for (int i = 0; i + 1 < l.Count; i++)
            {
                SW.Point a = Tela(l[i]), b = Tela(l[i + 1]);
                double dx = b.X - a.X, dy = b.Y - a.Y, q = dx * dx + dy * dy;
                double t = q < 1e-9 ? 0 : Math.Clamp(((tela.X - a.X) * dx + (tela.Y - a.Y) * dy) / q, 0, 1);
                double ex = tela.X - (a.X + t * dx), ey = tela.Y - (a.Y + t * dy);
                melhor = Math.Min(melhor, Math.Sqrt(ex * ex + ey * ey));
            }
        return melhor;
    }

    private VisorItem? ItemEm(SW.Point tela)
    {
        if (_m == null || !_temVista) return null;
        int modo = Modo;
        SW.Point l = DaTela(tela);
        if (modo == 1)
        {
            SW.Rect u = Util();
            if (!u.Contains(tela))
            {
                // titulo da linha: vale pela faixa daquela linha
                if (tela.X >= u.Left || tela.Y < u.Top || tela.Y > u.Bottom) return null;
                int i = (int)Math.Floor(-l.Y);
                if (i < 0 || i >= _linhaChave.Count || _linhaChave[i].Length == 0) return null;
                string chave = _linhaChave[i];
                return _itens.FirstOrDefault(x => x.Chave == chave);
            }
        }
        foreach (VisorTipo tipo in Prioridade)
        {
            if (tipo == VisorTipo.Trecho && !VerTrechos) continue;
            if (tipo == VisorTipo.Area && !VerAreas) continue;
            if (tipo == VisorTipo.Pendencia && !VerPendencias) continue;
            // o ultimo desenhado fica por cima: procura de tras para a frente
            for (int i = _itens.Count - 1; i >= 0; i--)
            {
                VisorItem it = _itens[i];
                if (it.Tipo != tipo) continue;
                Garantir(it);
                if (it.Local[modo] == null || it.Lim[modo].IsEmpty) continue;
                if (it.Aberto) { if (DistTela(it.Local[modo]!, tela) <= 6) return it; }
                else if (it.Lim[modo].Contains(l) && Dentro(it.Local[modo]!, l)) return it;
            }
        }
        return null;
    }

    private void AoMover(SW.Point tela)
    {
        string? leg = VerLegenda ? LegendaEm(tela) : null;
        VisorItem? it = leg == null ? ItemEm(tela) : null;
        bool mudou = false;
        if (leg != _sobreLegenda) { _sobreLegenda = leg; SobreLegenda?.Invoke(leg); mudou = true; }
        if (!ReferenceEquals(it, _sobre)) { _sobre = it; Sobre?.Invoke(it); mudou = true; }
        if (mudou) Sobrepor();
        if (_m == null || !_temVista) return;
        if (leg != null)
        {
            VisorLegenda? l = _legenda.FirstOrDefault(x => x.Nome == leg);
            Informar?.Invoke(l == null ? leg : l.Nome + (l.Descricao.Length > 0 ? "  ·  " + l.Descricao : ""));
            Cursor = NoQuadroDaLegenda(tela) ? WI.Cursors.Hand : null;
            EstacaSobre?.Invoke(null);
            return;
        }
        if (!_arrastando) Cursor = null;
        SW.Point loc = DaTela(tela);
        if (_retificada)
        {
            // diagrama linear: estaca do cursor e a linha (faixa, areas, pendencias) em que ele esta
            bool naVia = Util().Contains(tela) && loc.X >= _m.Eixo.Inicio && loc.X <= _m.Eixo.Fim;
            int i = (int)Math.Floor(-loc.Y);
            string linha = i >= 0 && i < _linhas.Count && tela.Y >= Util().Top && tela.Y <= Util().Bottom ? TituloDaLinha(i) : "";
            EstacaSobre?.Invoke(naVia ? loc.X : null);
            Informar?.Invoke((naVia ? Estaca.Texto(loc.X) : "") + (linha.Length > 0 ? "   " + linha : "") + (it != null ? "   ·   " + it.Info : ""));
            return;
        }
        EstAf ea = _m.Eixo.Projetar(Mundo(loc));
        string lado = ea.Afast < -0.005 ? " E" : ea.Afast > 0.005 ? " D" : "";
        EstacaSobre?.Invoke(ea.Estaca >= _m.Eixo.Inicio && ea.Estaca <= _m.Eixo.Fim ? ea.Estaca : null);
        Informar?.Invoke($"{Estaca.Texto(ea.Estaca)}   {Math.Abs(ea.Afast).ToString("0.00", Br)} m{lado}" + (it != null ? "   ·   " + it.Info : ""));
    }

    protected override void OnMouseMove(WI.MouseEventArgs e)
    {
        SW.Point p = e.GetPosition(this);
        if (_girando)
        {
            double a = Math.Atan2(p.Y - ActualHeight / 2, p.X - ActualWidth / 2) * 180 / Math.PI;
            _giroTela = Math.IEEERemainder(a - _anguloBaixou, 360);
            InvalidateVisual();
            return;
        }
        if (_apertado && e.LeftButton == WI.MouseButtonState.Pressed)
        {
            if (!_arrastando && (Math.Abs(p.X - _baixou.X) > 4 || Math.Abs(p.Y - _baixou.Y) > 4)) { _arrastando = true; Cursor = WI.Cursors.SizeAll; }
            if (_arrastando)
            {
                _enquadrado = false;
                if (_retificada && Math.Abs(p.Y - _baixou.Y) > 4) _alturaManual = true;
                _cx = _cx0 - (p.X - _baixou.X) / _k;
                _cy = _cy0 + (p.Y - _baixou.Y) / (_k * _e);
                InvalidateVisual();
                return;
            }
        }
        AoMover(p);
    }

    protected override void OnMouseLeave(WI.MouseEventArgs e)
    {
        if (_sobre != null) { _sobre = null; Sobre?.Invoke(null); }
        if (_sobreLegenda != null) { _sobreLegenda = null; SobreLegenda?.Invoke(null); }
        Informar?.Invoke("");
        EstacaSobre?.Invoke(null);
        Sobrepor();
    }

    protected override void OnMouseWheel(WI.MouseWheelEventArgs e)
    {
        if (_m == null || !_temVista) return;
        SW.Point p = e.GetPosition(this);
        SW.Point antes = DaTela(p);
        double fator = e.Delta > 0 ? 1.25 : 0.8;
        _enquadrado = false;
        if (_retificada && (WI.Keyboard.Modifiers & WI.ModifierKeys.Control) != 0) _alturaManual = true;
        if (!_retificada) _k = Math.Clamp(_k * fator, 1e-4, 400);
        else if ((WI.Keyboard.Modifiers & WI.ModifierKeys.Control) != 0)
            _e = Math.Clamp(_e * fator, 1e-3, 1e4);             // Ctrl + roda: so a altura das faixas
        else
        {
            // diagrama linear: a roda aproxima ao longo da via; a altura das faixas fica
            double ky = _k * _e;
            _k = Math.Clamp(_k * fator, 1e-4, 400);
            _e = Math.Clamp(ky / _k, 1e-3, 1e4);
        }
        SW.Point depois = DaTela(p);
        _cx += antes.X - depois.X; _cy += antes.Y - depois.Y;
        e.Handled = true;
        InvalidateVisual();
        AoMover(p);
    }

    /// <summary>Giro livre: Alt + arrastar com o botao esquerdo, ou Shift + arrastar com o do meio (so na planta).</summary>
    private bool ComecarGiro(SW.Point p)
    {
        if (_retificada || _m == null || !_temVista) return false;
        _girando = true; _giroTela = 0;
        _anguloBaixou = Math.Atan2(p.Y - ActualHeight / 2, p.X - ActualWidth / 2) * 180 / Math.PI;
        Cursor = WI.Cursors.ScrollAll;
        CaptureMouse();
        return true;
    }

    private void AcabarGiro()
    {
        if (!_girando) return;
        _girando = false;
        ReleaseMouseCapture();
        Cursor = null;
        double delta = _giroTela;
        if (Math.Abs(delta) < 0.05) { _giroTela = 0; InvalidateVisual(); return; }
        // horario na tela = o giro (direcao que fica para a direita) cresce
        _enquadrado = false;
        Girar(GiroGraus + delta);
        GiroMudou?.Invoke(GiroGraus);
    }

    protected override void OnMouseDown(WI.MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != WI.MouseButton.Middle) return;
        SW.Point p = e.GetPosition(this);
        e.Handled = true;
        if (e.ClickCount == 2) { Enquadrar(); return; }
        if ((WI.Keyboard.Modifiers & WI.ModifierKeys.Shift) != 0) ComecarGiro(p);
    }

    protected override void OnMouseUp(WI.MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == WI.MouseButton.Middle && _girando) { AcabarGiro(); e.Handled = true; }
    }

    protected override void OnMouseLeftButtonDown(WI.MouseButtonEventArgs e)
    {
        SW.Point p = e.GetPosition(this);
        if (e.ClickCount == 1 && (WI.Keyboard.Modifiers & WI.ModifierKeys.Alt) != 0 && ComecarGiro(p)) { e.Handled = true; return; }
        if (e.ClickCount == 2)
        {
            _apertado = false;
            if (LegendaEm(p) == null) DuploClique?.Invoke(ItemEm(p));
            e.Handled = true;
            return;
        }
        _baixou = p; _cx0 = _cx; _cy0 = _cy; _apertado = true; _arrastando = false;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(WI.MouseButtonEventArgs e)
    {
        if (_girando) { AcabarGiro(); e.Handled = true; return; }
        if (!_apertado) return;
        _apertado = false;
        ReleaseMouseCapture();
        Cursor = null;
        if (_arrastando) { _arrastando = false; return; }
        SW.Point p = e.GetPosition(this);
        string? leg = VerLegenda ? LegendaEm(p) : null;
        if (leg != null) CliqueLegenda?.Invoke(leg, NoQuadroDaLegenda(p));
        else Clique?.Invoke(ItemEm(p), (WI.Keyboard.Modifiers & (WI.ModifierKeys.Control | WI.ModifierKeys.Shift)) != 0);
    }

    protected override void OnMouseRightButtonUp(WI.MouseButtonEventArgs e)
    {
        SW.Point p = e.GetPosition(this);
        e.Handled = true;
        foreach (var (area, nome) in _simbolosLegenda)
            if (area.Contains(p)) { MenuSimbolo?.Invoke(nome); return; }
        if (_retificada && _m != null && _temVista && p.X < Util().Left)
        {
            MenuLinhas?.Invoke(p.Y < Util().Top || p.Y > Util().Bottom ? (AltRegua > 0 ? LinhaEstacas : "") : ChaveDaLinha((int)Math.Floor(-DaTela(p).Y)));
            return;
        }
        string? leg = VerLegenda ? LegendaEm(p) : null;
        Menu?.Invoke(leg == null ? ItemEm(p) : null, leg);
    }
}
