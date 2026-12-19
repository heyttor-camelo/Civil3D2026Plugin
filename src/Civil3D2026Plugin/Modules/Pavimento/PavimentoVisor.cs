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
    public object? Dado { get; init; }

    internal WM.Geometry?[] Geo = new WM.Geometry?[2];
    internal List<List<SW.Point>>?[] Local = new List<List<SW.Point>>?[2];
    internal SW.Rect[] Lim = new SW.Rect[2];
    internal SW.Point[] Pos = new SW.Point[2];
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
    public static VisorItem Trecho(PavTrecho t, Regiao r, WM.Color cor) => new()
    {
        Tipo = VisorTipo.Trecho, Chave = ChaveTrecho(t), Aneis = r.Aneis(), Dado = t, Solucao = t.Solucao, Cor = cor,
        Rotulo = t.Solucao, PosRotulo = r.PontoInterno(),
        Info = $"Trecho {t.Id}   {t.Solucao}   {t.AlvoTexto}   {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}   " +
            $"{N(t.Fim - t.Inicio, "0.00")} m   {N(t.Area, "#,##0.0")} m²",
    };
}

/// <summary>Linha da legenda: uma solucao com a cor da hachura e o total lancado.</summary>
internal sealed record VisorLegenda(string Nome, string Descricao, WM.Color Cor, double Area, int Trechos);

/// <summary>
/// Vista grafica do painel: planta do pavimento (ou a via retificada, estaca x afastamento) com as faixas numeradas,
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
    private static readonly WM.Brush Ambar = ToolTheme.Brush(255, 194, 74);

    private static WM.Pen Caneta(WM.Brush b, double esp, params double[] traco)
    {
        var p = new WM.Pen(b, esp) { LineJoin = WM.PenLineJoin.Round };
        if (traco.Length > 0) p.DashStyle = new WM.DashStyle(traco, 0);
        p.Freeze();
        return p;
    }

    private static readonly WM.Pen PFaixa = Caneta(ToolTheme.GraphicLine, 1);
    private static readonly WM.Pen PPav = Caneta(Ciano, 1.2);
    private static readonly WM.Pen PArea = Caneta(Laranja, 1, 4, 3);
    private static readonly WM.Pen PEixo = Caneta(Vermelho, 1, 10, 3, 2, 3);
    // continua (sem traco): sao milhares de segmentos e o tracejado do WPF pesa no pan
    private static readonly WM.Pen PExistente = Caneta(ToolTheme.Brush(235, 80, 80, 210), 1);
    private static readonly WM.Pen PPend = Caneta(Ambar, 3);
    private static readonly WM.Pen PSobre = Caneta(Amarelo, 2.4);
    private static readonly WM.Pen PSel = Caneta(Branco, 2);
    private static readonly WM.Pen PTrecho = Caneta(ToolTheme.Brush(20, 20, 20, 160), 0.8);
    private static readonly WM.Pen PMoldura = Caneta(ToolTheme.Brush(95, 97, 102), 1);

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

    /// <summary>Mostra o pavimento inteiro.</summary>
    public void Enquadrar()
    {
        if (_m == null) { InvalidateVisual(); return; }
        if (ActualWidth < 20 || ActualHeight < 20) { _enquadrarAoMedir = true; return; }
        _enquadrarAoMedir = false;
        GarantirBase();
        SW.Rect r = _limPav[Modo];
        if (r.IsEmpty) { InvalidateVisual(); return; }
        Ajustar(r, 0.94, true);
    }

    private void Ajustar(SW.Rect r, double folga, bool recalcularExagero)
    {
        _cx = r.X + r.Width / 2; _cy = r.Y + r.Height / 2;
        double w = Math.Max(r.Width, 1), h = Math.Max(r.Height, 1);
        if (_retificada)
        {
            _k = ActualWidth * folga / w;
            if (recalcularExagero) _e = Math.Clamp(ActualHeight * 0.78 / (h * _k), 1, 12);
            else if (h * _k * _e > ActualHeight * folga) _k = ActualHeight * folga / (h * _e);
        }
        else
        {
            _e = 1;
            _k = Math.Min(ActualWidth * folga / w, ActualHeight * folga / h);
        }
        _k = Math.Clamp(_k, 1e-4, 400);
        _temVista = true;
        InvalidateVisual();
    }

    /// <summary>Leva a vista ate os objetos dados, se nao estiverem inteiros e legiveis na tela.</summary>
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
        var janela = new SW.Rect(0, 0, ActualWidth, ActualHeight);
        bool legivel = Math.Max(naTela.Width, naTela.Height) >= 40;
        if (janela.Contains(naTela) && legivel) { InvalidateVisual(); return; }
        double margem = Math.Max(10, 0.35 * Math.Max(r.Width, r.Height));
        r.Inflate(margem, _retificada ? 0 : margem);
        Ajustar(r, 0.9, false);
        if (_k > 30) _k = 30;
        InvalidateVisual();
    }

    // ------------------------------------------------------------------ desenho

    private WM.FormattedText Texto(string t, double tam, WM.Brush cor, bool forte = false)
        => new(t, Br, SW.FlowDirection.LeftToRight, forte ? FonteForte : Fonte, tam, cor, WM.VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Centrado(WM.DrawingContext dc, string t, SW.Point p, double tam, WM.Brush cor, bool placa, bool forte = true)
    {
        WM.FormattedText ft = Texto(t, tam, cor, forte);
        var o = new SW.Point(p.X - ft.Width / 2, p.Y - ft.Height / 2);
        if (placa) dc.DrawRoundedRectangle(FundoRotulo, null, new SW.Rect(o.X - 3, o.Y - 1, ft.Width + 6, ft.Height + 2), 2, 2);
        dc.DrawText(ft, o);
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
            {
                var b = new WM.SolidColorBrush(WM.Color.FromArgb(185, it.Cor.R, it.Cor.G, it.Cor.B));
                b.Freeze();
                dc.DrawGeometry(b, PTrecho, Em(it.Geo[modo]!, mt));
            }
        foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Faixa && Ve(i)))
            dc.DrawGeometry(null, PFaixa, Em(it.Geo[modo]!, mt));
        if (VerAreas)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Area && Ve(i)))
                dc.DrawGeometry(LaranjaFraco, PArea, Em(it.Geo[modo]!, mt));
        if (_geoPav[modo] != null) dc.DrawGeometry(null, PPav, Em(_geoPav[modo]!, mt));
        if (VerExistente && _geoExistente[modo] != null) dc.DrawGeometry(null, PExistente, Em(_geoExistente[modo]!, mt));

        (double sMin, double sMax) = EstacasVisiveis();
        if (VerEstacas) DesenharEixo(dc, sMin, sMax);

        if (VerPendencias)
            foreach (VisorItem it in _itens.Where(i => i.Tipo == VisorTipo.Pendencia && Ve(i)))
                dc.DrawGeometry(null, PPend, Em(it.Geo[modo]!, mt));

        // realces: solucao da legenda, linha da lista, objeto sob o cursor e selecao
        foreach (VisorItem it in _itens)
        {
            bool sel = Selecionados.Contains(it.Chave);
            bool sobre = ReferenceEquals(it, _sobre) || Realce.Contains(it.Chave)
                || (_sobreLegenda != null && it.Tipo == VisorTipo.Trecho && it.Solucao.Equals(_sobreLegenda, StringComparison.CurrentCultureIgnoreCase));
            if ((!sel && !sobre) || !Ve(it)) continue;
            if (sel) dc.DrawGeometry(null, PSel, Em(it.Geo[modo]!, mt));
            if (sobre) dc.DrawGeometry(null, PSobre, Em(it.Geo[modo]!, mt));
        }

        // textos
        if (VerNumeros && sMax > sMin)
        {
            double passo = Math.Max(150 / _k, (sMax - sMin) / 40);
            foreach (var (faixa, pos, s) in _m.Rotulos(sMin, sMax, passo))
            {
                SW.Point p = modo == 0 ? Tela(Local(pos, 0)) : Tela(new SW.Point(s, -0.5 * (faixa.AfastEsq(s) + faixa.AfastDir(s))));
                if (p.X < -20 || p.Y < -20 || p.X > w + 20 || p.Y > h + 20) continue;
                Centrado(dc, faixa.Numero.ToString(Br), p, 12, Branco, placa: true);
            }
        }
        foreach (VisorItem it in _itens)
        {
            if (it.Tipo == VisorTipo.Faixa || it.Rotulo.Length == 0) continue;
            if (it.Tipo == VisorTipo.Area && !VerAreas) continue;
            if (it.Tipo == VisorTipo.Trecho && !VerTrechos) continue;
            if (it.Tipo == VisorTipo.Pendencia) continue;
            if (!Ve(it)) continue;
            SW.Rect lim = it.Lim[modo];
            double larg = lim.Width * _k, alt = lim.Height * _k * _e;
            if (Math.Max(larg, alt) < 46) continue;
            Centrado(dc, it.Rotulo, Tela(it.Pos[modo]), 11, it.Tipo == VisorTipo.Area ? Laranja : Branco, placa: true, forte: it.Tipo == VisorTipo.Trecho);
        }

        DesenharEscala(dc);
        if (VerLegenda) DesenharLegenda(dc);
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

    private void DesenharEixo(WM.DrawingContext dc, double sMin, double sMax)
    {
        if (_m == null || sMax - sMin < 0.5) return;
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
            // numero do lado esquerdo da via, afastado da marca
            SW.Point d = new(a.X - b.X, a.Y - b.Y);
            double l = Math.Max(1e-6, Math.Sqrt(d.X * d.X + d.Y * d.Y));
            Centrado(dc, e.ToString(Br), new SW.Point(a.X + d.X / l * 9, a.Y + d.Y / l * 9), 10, Vermelho, placa: false, forte: false);
        }
    }

    private void DesenharEscala(WM.DrawingContext dc)
    {
        double alvo = 90 / _k, valor = 1;
        foreach (double v in new[] { 1.0, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000 }) { valor = v; if (v >= alvo) break; }
        double px = valor * _k, x2 = ActualWidth - 10, y = ActualHeight - 10;
        var p = Caneta(ToolTheme.GraphicText, 1);
        dc.DrawLine(p, new SW.Point(x2 - px, y), new SW.Point(x2, y));
        dc.DrawLine(p, new SW.Point(x2 - px, y - 4), new SW.Point(x2 - px, y));
        dc.DrawLine(p, new SW.Point(x2, y - 4), new SW.Point(x2, y));
        string t = valor.ToString("0", Br) + " m" + (_retificada && _e > 1.05 ? "   transversal " + _e.ToString("0.#", Br) + "×" : "");
        WM.FormattedText ft = Texto(t, 10, ToolTheme.GraphicText);
        dc.DrawText(ft, new SW.Point(x2 - ft.Width, y - 6 - ft.Height));
    }

    private void DesenharLegenda(WM.DrawingContext dc)
    {
        if (_legenda.Count == 0) return;
        const double lin = 17, margem = 7, quadro = 11;
        var nomes = _legenda.Select(l => Texto(l.Nome, 11, Branco, l.Nome.Equals(SolucaoAtual, StringComparison.CurrentCultureIgnoreCase))).ToList();
        var areas = _legenda.Select(l => Texto(l.Trechos > 0 ? l.Area.ToString("#,##0.0", Br) + " m²" : "", 11, ToolTheme.GraphicText)).ToList();
        double wNome = nomes.Max(t => t.Width), wArea = areas.Max(t => t.Width);
        var simbolos = new (string Nome, WM.Pen Caneta, bool Ligado)[]
        {
            ("Eixo", PEixo, VerEstacas), ("Bordo do pavimento", PPav, true), ("Bordo existente", PExistente, VerExistente),
            ("Área", PArea, VerAreas), ("Pendência", PPend, VerPendencias),
        };
        var txtSimb = simbolos.Where(s => s.Ligado).Select(s => (s.Caneta, Texto: Texto(s.Nome, 10, ToolTheme.GraphicText))).ToList();
        double largura = Math.Max(margem * 2 + quadro + 6 + wNome + (wArea > 0 ? 12 + wArea : 0), margem * 2 + 26 + (txtSimb.Count > 0 ? txtSimb.Max(t => t.Texto.Width) : 0));
        double altura = margem * 2 + _legenda.Count * lin + (txtSimb.Count > 0 ? 6 + txtSimb.Count * 14 : 0);
        if (altura > ActualHeight - 30 && txtSimb.Count > 0)
        {
            // visor baixo: ficam so as solucoes
            txtSimb.Clear();
            altura = margem * 2 + _legenda.Count * lin;
            largura = margem * 2 + quadro + 6 + wNome + (wArea > 0 ? 12 + wArea : 0);
        }
        if (altura > ActualHeight - 12 || largura > ActualWidth * 0.6) return;
        double x = 8, y = 8;
        dc.DrawRectangle(FundoLegenda, PMoldura, new SW.Rect(x, y, largura, altura));
        double yy = y + margem;
        for (int i = 0; i < _legenda.Count; i++)
        {
            VisorLegenda l = _legenda[i];
            var linha = new SW.Rect(x + 1, yy - 1, largura - 2, lin);
            bool atual = l.Nome.Equals(SolucaoAtual, StringComparison.CurrentCultureIgnoreCase);
            if (l.Nome == _sobreLegenda) dc.DrawRectangle(ToolTheme.Brush(255, 255, 255, 28), null, linha);
            var cor = new WM.SolidColorBrush(l.Cor); cor.Freeze();
            var rq = new SW.Rect(x + margem, yy + 2, quadro, quadro);
            dc.DrawRectangle(cor, atual ? PSel : PMoldura, rq);
            dc.DrawText(nomes[i], new SW.Point(x + margem + quadro + 6, yy));
            if (areas[i].Width > 0) dc.DrawText(areas[i], new SW.Point(x + largura - margem - areas[i].Width, yy));
            _areasLegenda.Add((linha, new SW.Rect(rq.X - 3, linha.Y, rq.Width + 6, linha.Height), l.Nome));
            yy += lin;
        }
        if (txtSimb.Count > 0)
        {
            yy += 3;
            dc.DrawLine(PMoldura, new SW.Point(x + margem, yy), new SW.Point(x + largura - margem, yy));
            yy += 3;
            foreach (var (caneta, texto) in txtSimb)
            {
                dc.DrawLine(caneta, new SW.Point(x + margem, yy + 7), new SW.Point(x + margem + 20, yy + 7));
                dc.DrawText(texto, new SW.Point(x + margem + 26, yy));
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
            return;
        }
        if (!_arrastando) Cursor = null;
        SW.Point loc = DaTela(tela);
        EstAf ea = _retificada ? new EstAf(loc.X, -loc.Y) : _m.Eixo.Projetar(new Pt(loc.X + _ox, loc.Y + _oy));
        string lado = ea.Afast < -0.005 ? " E" : ea.Afast > 0.005 ? " D" : "";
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
        InvalidateVisual();
    }

    protected override void OnMouseWheel(WI.MouseWheelEventArgs e)
    {
        if (_m == null || !_temVista) return;
        SW.Point p = e.GetPosition(this);
        SW.Point antes = DaTela(p);
        _k = Math.Clamp(_k * (e.Delta > 0 ? 1.25 : 0.8), 1e-4, 400);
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
