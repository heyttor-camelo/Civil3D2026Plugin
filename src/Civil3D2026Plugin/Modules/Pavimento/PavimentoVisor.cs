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
                Tipo = VisorTipo.Area, Chave = ChaveArea(a), Aneis = a.Area.Aneis(), Dado = a, PosRotulo = m.Eixo.Ponto(a.Referencia),
                Rotulo = a.UnidaAFaixa > 0 ? a.Codigo + "→" + a.UnidaAFaixa : a.Codigo,
                Info = $"Área {a.Codigo}   {Estaca.Texto(a.De)} a {Estaca.Texto(a.Ate)}   {N(a.Area.Area, "#,##0.0")} m²" +
                    (a.UnidaAFaixa > 0 ? $"   unida à faixa {a.UnidaAFaixa}" : ""),
            });
        for (int i = 0; i < m.Pendencias.Count; i++)
        {
            Pendencia p = m.Pendencias[i];
            var linha = new List<Pt>();
            for (double x = p.De; x < p.Ate; x += 2) linha.Add(m.Eixo.Ponto(x, p.Afast));
            linha.Add(m.Eixo.Ponto(p.Ate, p.Afast));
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
/// Vista grafica do painel: planta do pavimento ou diagrama linear (a via retificada, estaca x afastamento) com as faixas numeradas,
/// as areas, os trechos na cor da solucao, as pendencias, o estaqueamento e a legenda das solucoes.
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
    // pendencia em magenta: o amarelo e do realce (objeto sob o cursor)
    private static readonly WM.Brush Magenta = ToolTheme.Brush(236, 92, 214);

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
    // continua (sem traco): sao milhares de segmentos e o tracejado do WPF pesa no pan
    private static readonly WM.Pen PExistente = Caneta(ToolTheme.Brush(235, 80, 80, 210), 1);
    private static readonly WM.Pen PPend = Caneta(Magenta, 3);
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
    private readonly WM.Geometry?[] _geoExistente = new WM.Geometry?[2];
    private readonly WM.Geometry?[] _geoPav = new WM.Geometry?[2];
    private readonly SW.Rect[] _limPav = new SW.Rect[2];
    private double _ox, _oy;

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
    /// <summary>Texto da barra de informacao (estaca e afastamento do cursor, objeto sob ele).</summary>
    public event Action<string>? Informar;
    /// <summary>Estaca sob o cursor (null = cursor fora da via ou do visor).</summary>
    public event Action<double?>? EstacaSobre;

    public PavimentoVisor()
    {
        ClipToBounds = true;
        Focusable = false;
        MinHeight = 60;
        SizeChanged += (_, _) =>
        {
            if (_enquadrarAoMedir && ActualWidth > 20 && ActualHeight > 20) Enquadrar();
            else InvalidateVisual();
        };
    }

    private int Modo => _retificada ? 1 : 0;

    // ------------------------------------------------------------------ dados

    public void Definir(ModeloPavimento? m, List<VisorItem> itens, List<VisorLegenda> legenda, IReadOnlyList<IReadOnlyList<Pt>>? existente)
    {
        bool novo = !ReferenceEquals(m, _m);
        bool outraVia = _m == null || m == null || Math.Abs(m.Eixo.Inicio - _m.Eixo.Inicio) > 0.01 || Math.Abs(m.Eixo.Fim - _m.Eixo.Fim) > 0.01
            || Dist(m.Eixo.Ponto(m.Eixo.Inicio, 0), _m.Eixo.Ponto(_m.Eixo.Inicio, 0)) > 0.01;
        _m = m; _itens = itens; _legenda = legenda;
        _existente = existente ?? Array.Empty<IReadOnlyList<Pt>>();
        _sobre = null; _sobreLegenda = null;
        if (novo)
        {
            _geoPav[0] = _geoPav[1] = null; _geoExistente[0] = _geoExistente[1] = null;
            if (m != null && outraVia) { Pt o = m.Eixo.Ponto(m.Eixo.Inicio, 0); _ox = o.X; _oy = o.Y; }
        }
        if (m == null) { _temVista = false; InvalidateVisual(); return; }
        if (outraVia || !_temVista) Enquadrar();
        else InvalidateVisual();
    }

    private static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Ponto do desenho em coordenadas locais do modo atual (planta: metros a partir da origem; retificada: estaca, -afastamento).</summary>
    private SW.Point Local(Pt p, int modo)
    {
        if (modo == 0 || _m == null) return new SW.Point(p.X - _ox, p.Y - _oy);
        EstAf ea = _m.Eixo.Projetar(p);
        return new SW.Point(ea.Estaca, -ea.Afast);
    }

    private (WM.Geometry Geo, List<List<SW.Point>> Local, SW.Rect Lim) Montar(IEnumerable<IReadOnlyList<Pt>> aneis, bool aberto, int modo)
    {
        var local = new List<List<SW.Point>>();
        var g = new WM.StreamGeometry { FillRule = WM.FillRule.EvenOdd };
        double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
        using (WM.StreamGeometryContext c = g.Open())
            foreach (IReadOnlyList<Pt> anel in aneis)
            {
                if (anel.Count < 2) continue;
                var l = new List<SW.Point>(anel.Count);
                foreach (Pt p in anel)
                {
                    SW.Point q = Local(p, modo);
                    l.Add(q);
                    x1 = Math.Min(x1, q.X); x2 = Math.Max(x2, q.X); y1 = Math.Min(y1, q.Y); y2 = Math.Max(y2, q.Y);
                }
                c.BeginFigure(l[0], !aberto, !aberto);
                c.PolyLineTo(l.GetRange(1, l.Count - 1), true, true);
                local.Add(l);
            }
        g.Freeze();
        SW.Rect lim = local.Count == 0 ? SW.Rect.Empty : new SW.Rect(x1, y1, Math.Max(1e-6, x2 - x1), Math.Max(1e-6, y2 - y1));
        return (g, local, lim);
    }

    private void Garantir(VisorItem it)
    {
        int modo = Modo;
        if (it.Geo[modo] != null) return;
        var (g, local, lim) = Montar(it.Aneis, it.Aberto, modo);
        it.Geo[modo] = g; it.Local[modo] = local; it.Lim[modo] = lim; it.Pos[modo] = Local(it.PosRotulo, modo);
    }

    private void GarantirBase()
    {
        int modo = Modo;
        if (_m == null) return;
        if (_geoPav[modo] == null)
        {
            var (g, _, lim) = Montar(_m.Pavimento.Aneis(), false, modo);
            _geoPav[modo] = g; _limPav[modo] = lim;
        }
        if (VerExistente && _geoExistente[modo] == null)
            _geoExistente[modo] = Montar(_existente, true, modo).Geo;
    }

    // ------------------------------------------------------------------ vista

    private WM.Matrix Matriz()
        => new(_k, 0, 0, -_k * _e, ActualWidth / 2 - _cx * _k, ActualHeight / 2 + _cy * _k * _e);

    private SW.Point Tela(SW.Point local) => new(ActualWidth / 2 + (local.X - _cx) * _k, ActualHeight / 2 - (local.Y - _cy) * _k * _e);
    private SW.Point DaTela(SW.Point tela) => new(_cx + (tela.X - ActualWidth / 2) / _k, _cy - (tela.Y - ActualHeight / 2) / (_k * _e));

    /// <summary>Parte do visor livre da legenda: e nela que a via e os objetos sao enquadrados.</summary>
    private SW.Rect Util()
    {
        double w = ActualWidth, h = ActualHeight;
        LayoutLegenda? l = MedirLegenda();
        if (l == null) return new SW.Rect(0, 0, w, h);
        double x = l.Ret.Right + 6;
        // legenda larga demais para o visor: a vista usa o visor todo
        return w - x < w * 0.55 ? new SW.Rect(0, 0, w, h) : new SW.Rect(x, 0, w - x, h);
    }

    /// <summary>Mostra o pavimento inteiro.</summary>
    public void Enquadrar()
    {
        if (_m == null) { InvalidateVisual(); return; }
        if (ActualWidth < 20 || ActualHeight < 20) { _enquadrarAoMedir = true; return; }
        _enquadrarAoMedir = false;
        GarantirBase();
        SW.Rect r = _limPav[Modo];
        if (r.IsEmpty) { InvalidateVisual(); return; }
        if (_retificada)
        {
            // na retificada a altura e a das faixas (com folga): as bocas das transversais sairiam achatando a via
            SW.Rect f = SW.Rect.Empty;
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Faixa))
            {
                Garantir(it);
                if (!it.Lim[1].IsEmpty) f.Union(it.Lim[1]);
            }
            if (!f.IsEmpty)
            {
                double folga = 0.15 * f.Height;
                double y1 = Math.Max(r.Top, f.Top - folga), y2 = Math.Min(r.Bottom, f.Bottom + folga);
                if (y2 - y1 > 1) r = new SW.Rect(r.X, y1, r.Width, y2 - y1);
            }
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
            // diagrama linear: a escala vertical (px por metro de afastamento) e independente da horizontal. Ir ate um objeto
            // muda so a horizontal; as faixas continuam todas na altura do visor.
            double ky = _k * _e;
            _k = Math.Clamp(u.Width * folga / w, 1e-4, kMax);
            if (recalcularExagero || !_temVista) ky = u.Height * 0.86 / h;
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
        Ajustar(r, 0.9, false, 30);
    }

    /// <summary>Linha, na tela, que atravessa a via na estaca dada (para marcar nela o cursor de outro visor); null se a estaca nao aparece.</summary>
    public (SW.Point A, SW.Point B)? LinhaDaEstaca(double s)
    {
        if (_m == null || !_temVista || ActualWidth < 20 || s < _m.Eixo.Inicio - 1e-6 || s > _m.Eixo.Fim + 1e-6) return null;
        if (_retificada)
        {
            double x = Tela(new SW.Point(s, 0)).X;
            return x < 0 || x > ActualWidth ? null : (new SW.Point(x, 0), new SW.Point(x, ActualHeight));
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

    protected override void OnRender(WM.DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(ToolTheme.GraphicBack, null, new SW.Rect(0, 0, w, h));
        _areasLegenda.Clear();
        if (_m == null || !_temVista || w < 20 || h < 20) return;
        int modo = Modo;
        GarantirBase();
        var mt = new WM.MatrixTransform(Matriz());
        mt.Freeze();
        SW.Rect visivel = new(DaTela(new SW.Point(0, h)), DaTela(new SW.Point(w, 0)));

        if (_geoPav[modo] != null) dc.DrawGeometry(FundoPav, null, Em(_geoPav[modo]!, mt));

        bool Ve(VisorItem it)
        {
            Garantir(it);
            return !it.Lim[modo].IsEmpty && it.Lim[modo].IntersectsWith(visivel);
        }

        if (VerTrechos)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Trecho && Ve(i)))
                dc.DrawGeometry(Hachura(it.Cor, it.Padrao), PTrecho, Em(it.Geo[modo]!, mt));
        foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Faixa && Ve(i)))
            dc.DrawGeometry(null, PFaixa, Em(it.Geo[modo]!, mt));
        if (_geoPav[modo] != null) dc.DrawGeometry(null, PPav, Em(_geoPav[modo]!, mt));
        if (VerExistente && _geoExistente[modo] != null) dc.DrawGeometry(null, PExistente, Em(_geoExistente[modo]!, mt));
        // areas por cima do bordo: o tracejado delas corre junto dele
        if (VerAreas)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Area && Ve(i)))
                dc.DrawGeometry(LaranjaFraco, PArea, Em(it.Geo[modo]!, mt));

        (double sMin, double sMax) = EstacasVisiveis();
        var estacas = VerEstacas ? DesenharEixo(dc, sMin, sMax) : new List<(SW.Point, string)>();

        if (VerPendencias)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Pendencia && Ve(i)))
                dc.DrawGeometry(null, PPend, Em(it.Geo[modo]!, mt));

        // realces: solucao da legenda, linha da lista, objeto sob o cursor e selecao
        bool Realcado(VisorItem it) => ReferenceEquals(it, _sobre) || Realce.Contains(it.Chave)
            || (_sobreLegenda != null && it.Tipo == VisorTipo.Trecho && it.Solucao.Equals(_sobreLegenda, StringComparison.CurrentCultureIgnoreCase));
        foreach (VisorItem it in _itens)
        {
            bool sel = Selecionados.Contains(it.Chave);
            bool sobre = Realcado(it);
            if ((!sel && !sobre) || !Ve(it)) continue;
            if (sel) dc.DrawGeometry(null, PSel, Em(it.Geo[modo]!, mt));
            if (sobre) dc.DrawGeometry(null, PSobre, Em(it.Geo[modo]!, mt));
        }

        // textos: nenhum cobre outro, nem a legenda, nem a escala. Ordem de preferencia: trechos (marcados primeiro),
        // areas, estacas e numeros das faixas. O que nao cabe some e volta com o zoom.
        var ocupado = new List<SW.Rect> { DesenharEscala(dc) };
        LayoutLegenda? legenda = MedirLegenda();
        if (legenda != null) ocupado.Add(legenda.Ret);
        double transversal = modo == 1 ? _e : 1;

        var comRotulo = new List<VisorItem>();
        foreach (VisorItem it in _itens)
        {
            if (it.Rotulo.Length == 0 || it.Tipo == VisorTipo.Faixa || it.Tipo == VisorTipo.Pendencia) continue;
            if (it.Tipo == VisorTipo.Area && !VerAreas) continue;
            if (it.Tipo == VisorTipo.Trecho && !VerTrechos) continue;
            if (Ve(it)) comRotulo.Add(it);
        }
        int Ordem(VisorItem it) => (it.Tipo == VisorTipo.Trecho ? 0 : 2) + (Selecionados.Contains(it.Chave) || Realcado(it) ? 0 : 1);
        foreach (VisorItem it in comRotulo.OrderBy(Ordem).ThenByDescending(i => i.AreaM2))
        {
            WM.FormattedText ft = Texto(it.Rotulo, 11, it.Tipo == VisorTipo.Area ? Laranja : Branco, it.Tipo == VisorTipo.Trecho);
            // so rotula o que e maior que a placa: objeto fino (faixa vista de longe) fica so com a cor
            double alturaPlaca = ft.Height + 2, areaPlaca = (ft.Width + 6) * alturaPlaca;
            if (it.Espessura * _k * transversal < 0.6 * alturaPlaca || it.AreaM2 * _k * _k * transversal < 2 * areaPlaca) continue;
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
                if ((faixa.AfastDir(s) - faixa.AfastEsq(s)) * _k * transversal < 11) continue;
                SW.Point p = modo == 0 ? Tela(Local(pos, 0)) : Tela(new SW.Point(s, -0.5 * (faixa.AfastEsq(s) + faixa.AfastDir(s))));
                if (p.X < 0 || p.Y < 0 || p.X > w || p.Y > h) continue;
                Rotular(dc, Texto(faixa.Numero.ToString(Br), 11, Branco, true), p, ocupado);
            }
        }

        if (legenda != null) DesenharLegenda(dc, legenda);
    }

    private (double, double) EstacasVisiveis()
    {
        if (_m == null) return (0, 0);
        double w = ActualWidth, h = ActualHeight;
        if (_retificada)
            return (Math.Max(_m.Eixo.Inicio, DaTela(new SW.Point(0, 0)).X), Math.Min(_m.Eixo.Fim, DaTela(new SW.Point(w, 0)).X));
        double a = double.MaxValue, b = double.MinValue;
        // a vista em planta pode pegar so um pedaco da via: projeta uma malha de pontos da tela no eixo
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 2; j++)
            {
                SW.Point l = DaTela(new SW.Point(w * i / 4, h * j / 2));
                double s = _m.Eixo.Projetar(new Pt(l.X + _ox, l.Y + _oy)).Estaca;
                a = Math.Min(a, s); b = Math.Max(b, s);
            }
        double folga = 60 / _k;
        return (Math.Max(_m.Eixo.Inicio, a - folga), Math.Min(_m.Eixo.Fim, b + folga));
    }

    /// <summary>Desenha o eixo e as marcas de estaca; devolve os numeros das estacas (posicao na tela e texto) para a fase dos textos.</summary>
    private List<(SW.Point, string)> DesenharEixo(WM.DrawingContext dc, double sMin, double sMax)
    {
        var numeros = new List<(SW.Point, string)>();
        if (_m == null || sMax - sMin < 0.5) return numeros;
        int modo = Modo;
        SW.Point P(double s, double afast) => modo == 0 ? Tela(Local(_m.Eixo.Ponto(s, afast), 0)) : Tela(new SW.Point(s, -afast));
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
        double pxEstaca = 20 * _k;
        int cada = 1;
        foreach (int n in new[] { 1, 2, 5, 10, 20, 50, 100 }) { cada = n; if (pxEstaca * n >= 46) break; }
        int marcaCada = pxEstaca >= 7 ? 1 : cada;
        int e0 = (int)Math.Ceiling(sMin / 20 - 1e-9), e1 = (int)Math.Floor(sMax / 20 + 1e-9);
        var caneta = Caneta(Vermelho, 1);
        for (int e = e0; e <= e1; e++)
        {
            if (e % marcaCada != 0) continue;
            double s = e * 20.0;
            bool comNumero = e % cada == 0;
            double meia = (comNumero ? 5 : 3) / (_k * _e);
            SW.Point a = P(s, -meia), b = P(s, meia);
            dc.DrawLine(caneta, a, b);
            if (!comNumero) continue;
            if (modo == 1)
            {
                // diagrama linear: os numeros das estacas correm na base do visor, como numa regua
                dc.DrawLine(caneta, new SW.Point(a.X, ActualHeight - 3), new SW.Point(a.X, ActualHeight));
                numeros.Add((new SW.Point(a.X, ActualHeight - 10), e.ToString(Br)));
                continue;
            }
            // planta: numero do lado esquerdo da via, afastado da marca
            SW.Point d = new(a.X - b.X, a.Y - b.Y);
            double l = Math.Max(1e-6, Math.Sqrt(d.X * d.X + d.Y * d.Y));
            numeros.Add((new SW.Point(a.X + d.X / l * 11, a.Y + d.Y / l * 11), e.ToString(Br)));
        }
        return numeros;
    }

    /// <summary>Barra de escala no canto inferior direito; devolve o retangulo que ela ocupa.</summary>
    private SW.Rect DesenharEscala(WM.DrawingContext dc)
    {
        double alvo = 90 / _k, valor = 1;
        foreach (double v in new[] { 1.0, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }) { valor = v; if (v >= alvo) break; }
        double px = valor * _k, x2 = ActualWidth - 10, y = ActualHeight - 10;
        var p = Caneta(ToolTheme.GraphicText, 1);
        dc.DrawLine(p, new SW.Point(x2 - px, y), new SW.Point(x2, y));
        dc.DrawLine(p, new SW.Point(x2 - px, y - 4), new SW.Point(x2 - px, y));
        dc.DrawLine(p, new SW.Point(x2, y - 4), new SW.Point(x2, y));
        string t = valor.ToString("0", Br) + " m" + (_retificada && Math.Abs(_e - 1) > 0.05 ? "   transversal " + _e.ToString(_e < 1 ? "0.##" : "0.#", Br) + "×" : "");
        WM.FormattedText ft = Texto(t, 10, ToolTheme.GraphicText);
        dc.DrawText(ft, new SW.Point(x2 - ft.Width, y - 6 - ft.Height));
        double larg = Math.Max(px, ft.Width) + 8;
        return new SW.Rect(x2 - larg + 4, y - 10 - ft.Height, larg, ft.Height + 14);
    }

    /// <summary>Tamanho e textos da legenda (canto superior esquerdo); nulo quando ela esta desligada ou nao cabe no visor.</summary>
    private sealed record LayoutLegenda(SW.Rect Ret, List<WM.FormattedText> Nomes, List<WM.FormattedText> Areas, List<(WM.Pen Caneta, WM.FormattedText Texto)> Simbolos);

    private const double LegLinha = 17, LegMargem = 7, LegQuadro = 11;

    private LayoutLegenda? MedirLegenda()
    {
        if (!VerLegenda || _legenda.Count == 0) return null;
        var nomes = _legenda.Select(l => Texto(l.Nome, 11, Branco, l.Nome.Equals(SolucaoAtual, StringComparison.CurrentCultureIgnoreCase))).ToList();
        var areas = _legenda.Select(l => Texto(l.Trechos > 0 ? l.Area.ToString("#,##0.0", Br) + " m²" : "", 11, ToolTheme.GraphicText)).ToList();
        double wNome = nomes.Max(t => t.Width), wArea = areas.Max(t => t.Width);
        var simbolos = new (string Nome, WM.Pen Caneta, bool Ligado)[]
        {
            ("Eixo", PEixo, VerEstacas), ("Bordo do pavimento", PPav, true), ("Bordo existente", PExistente, VerExistente),
            ("Área", PArea, VerAreas), ("Pendência", PPend, VerPendencias),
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
            if (l.Nome == _sobreLegenda) dc.DrawRectangle(ToolTheme.Brush(255, 255, 255, 28), null, linha);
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
        if (mudou) InvalidateVisual();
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
        EstAf ea = _retificada ? new EstAf(loc.X, -loc.Y) : _m.Eixo.Projetar(new Pt(loc.X + _ox, loc.Y + _oy));
        string lado = ea.Afast < -0.005 ? " E" : ea.Afast > 0.005 ? " D" : "";
        EstacaSobre?.Invoke(ea.Estaca >= _m.Eixo.Inicio && ea.Estaca <= _m.Eixo.Fim ? ea.Estaca : null);
        Informar?.Invoke($"{Estaca.Texto(ea.Estaca)}   {Math.Abs(ea.Afast).ToString("0.00", Br)} m{lado}" + (it != null ? "   ·   " + it.Info : ""));
    }

    protected override void OnMouseMove(WI.MouseEventArgs e)
    {
        SW.Point p = e.GetPosition(this);
        if (_apertado && e.LeftButton == WI.MouseButtonState.Pressed)
        {
            if (!_arrastando && (Math.Abs(p.X - _baixou.X) > 4 || Math.Abs(p.Y - _baixou.Y) > 4)) { _arrastando = true; Cursor = WI.Cursors.SizeAll; }
            if (_arrastando)
            {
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
        InvalidateVisual();
    }

    protected override void OnMouseWheel(WI.MouseWheelEventArgs e)
    {
        if (_m == null || !_temVista) return;
        SW.Point p = e.GetPosition(this);
        SW.Point antes = DaTela(p);
        double fator = e.Delta > 0 ? 1.25 : 0.8;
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

    protected override void OnMouseLeftButtonDown(WI.MouseButtonEventArgs e)
    {
        SW.Point p = e.GetPosition(this);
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
        string? leg = VerLegenda ? LegendaEm(p) : null;
        Menu?.Invoke(leg == null ? ItemEm(p) : null, leg);
        e.Handled = true;
    }
}
