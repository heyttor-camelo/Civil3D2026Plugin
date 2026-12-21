using System.Globalization;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Trecho com solucao, como o diagrama precisa dele.</summary>
public sealed record TrechoDiagrama(int Id, int Faixa, string AreaCodigo, double Inicio, double Fim, bool Alargamento, string Solucao, double Area);

/// <summary>Medidas do diagrama desenhado no DWG. As demais acompanham a altura do texto (referencia: texto de 1,5).</summary>
public sealed class OpcoesDiagrama
{
    /// <summary>Altura do texto, em unidades do desenho.</summary>
    public double Texto { get; set; } = 1.5;
    /// <summary>Altura de cada linha (faixa), em unidades do desenho.</summary>
    public double AlturaLinha { get; set; } = 8.0;
    /// <summary>Unidades do desenho por metro de via (1 = estaca em verdadeira grandeza, como o diagrama das pranchas).</summary>
    public double EscalaH { get; set; } = 1.0;
    /// <summary>Texto do cabecalho.</summary>
    public string Titulo { get; set; } = "";
    /// <summary>Prefixo do titulo de cada linha de faixa (prefixo + numero).</summary>
    public string PrefixoFaixa { get; set; } = "FAIXA ";
}

/// <summary>Linha do diagrama. Camada: MOLDURA, ESTACAS ou GRADE.</summary>
public sealed record LinhaDiagrama(Pt A, Pt B, string Camada);

/// <summary>Retangulo sem preenchimento (onde a faixa ou a area existe). Camada GRADE.</summary>
public sealed record QuadroDiagrama(double X1, double X2, double YCima, double YBaixo);

/// <summary>
/// Texto do diagrama. Centro: true = centrado no ponto; false = comeca no ponto (meio da altura). Fundo: texto sobre a
/// hachura de uma barra, que precisa de mascara de fundo para ser lido. Vao: largura maxima que o texto (com a mascara)
/// pode ocupar; quem desenha mede o texto de verdade e, se nao couber, usa Medio, depois Curto, depois nenhum.
/// </summary>
public sealed record TextoDiagrama(Pt Posicao, string Texto, double Altura, bool Centro, string Camada, bool Fundo = false,
    double Vao = 0, string Medio = "", string Curto = "");

/// <summary>Barra de um trecho, da estaca inicial a final, na linha da faixa ou da area dele.</summary>
public sealed record BarraDiagrama(int Trecho, string Solucao, int Linha, double X1, double X2, double YCima, double YBaixo, bool Alargamento);

/// <summary>
/// Diagrama linear do pavimento para desenhar no DWG, no formato das pranchas (LISP DIAGLIN): coluna de titulos a
/// esquerda, regua de estacas em cima e embaixo, uma linha por faixa (e as das areas) e a barra de cada trecho.
/// Coordenadas locais: origem no canto de cima da primeira linha, na estaca inicial da via; x cresce com a estaca, y
/// cresce para cima (as linhas ficam em y negativo). So contas: nao conhece o AutoCAD.
/// </summary>
public sealed class DiagramaLinear
{
    public const string Moldura = "MOLDURA", Estacas = "ESTACAS", Grade = "GRADE", Texto = "TEXTO";
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public List<string> Titulos { get; } = new();
    public List<LinhaDiagrama> Linhas { get; } = new();
    public List<QuadroDiagrama> Quadros { get; } = new();
    public List<TextoDiagrama> Textos { get; } = new();
    public List<BarraDiagrama> Barras { get; } = new();

    /// <summary>Estaca (m) do inicio e do fim do diagrama.</summary>
    public double Inicio { get; private set; }
    public double Fim { get; private set; }
    public double EscalaH { get; private set; } = 1;
    public double AlturaLinha { get; private set; }
    /// <summary>Largura da coluna dos titulos (a esquerda de x = 0).</summary>
    public double LarguraTitulos { get; private set; }
    /// <summary>Comprimento das linhas (x de 0 a Largura).</summary>
    public double Largura { get; private set; }
    /// <summary>Altura da regua de cima (y de 0 a ReguaCima) e da de baixo.</summary>
    public double ReguaCima { get; private set; }
    public double ReguaBaixo { get; private set; }
    /// <summary>De quantas em quantas estacas a regua tem numero.</summary>
    public int CadaEstaca { get; private set; } = 5;

    /// <summary>y do pe do diagrama (negativo): linhas mais a regua de baixo.</summary>
    public double Pe => -(Titulos.Count * AlturaLinha + ReguaBaixo);

    public double X(double estaca) => (estaca - Inicio) * EscalaH;

    /// <summary>Estaca no ponto local dado; null fora do quadro das linhas e das reguas.</summary>
    public double? EstacaEm(double x, double y)
        => x < 0 || x > Largura || y > ReguaCima || y < Pe ? null : Inicio + x / EscalaH;

    /// <summary>Barra sob o ponto local (a de Alargamento, que fica por cima, primeiro).</summary>
    public BarraDiagrama? BarraEm(double x, double y)
    {
        BarraDiagrama? r = null;
        foreach (BarraDiagrama b in Barras)
        {
            if (x < b.X1 || x > b.X2 || y > b.YCima || y < b.YBaixo) continue;
            if (b.Alargamento) return b;
            r ??= b;
        }
        return r;
    }

    private static int Passo(double porEstaca, double minimo)
    {
        foreach (int n in new[] { 1, 2, 5, 10, 20, 50, 100, 200, 500 })
            if (n * porEstaca >= minimo) return n;
        return 1000;
    }

    private static double LarguraDoTexto(string t, double altura) => 0.8 * altura * t.Length;

    public static DiagramaLinear Montar(ModeloPavimento m, IEnumerable<TrechoDiagrama> trechos, OpcoesDiagrama? opcoes = null)
    {
        OpcoesDiagrama o = opcoes ?? new OpcoesDiagrama();
        double h = Math.Clamp(o.Texto, 0.01, 1000), k = h / 1.5;
        var d = new DiagramaLinear
        {
            EscalaH = Math.Clamp(o.EscalaH, 0.001, 1000),
            AlturaLinha = Math.Max(o.AlturaLinha, 2.2 * h),
            ReguaCima = 5.14 * k, ReguaBaixo = 5.14 * k,
        };
        double H = d.AlturaLinha;

        // extensao da via: onde ha faixa ou area
        double ini = double.MaxValue, fim = double.MinValue;
        foreach (Tira t in m.Faixas) { ini = Math.Min(ini, t.De); fim = Math.Max(fim, t.Ate); }
        foreach (AreaAParte a in m.Areas) { ini = Math.Min(ini, a.De); fim = Math.Max(fim, a.Ate); }
        if (fim <= ini) { ini = m.Eixo.Inicio; fim = m.Eixo.Fim; }
        d.Inicio = ini; d.Fim = fim;
        d.Largura = (fim - ini) * d.EscalaH;

        // linhas: uma por faixa; as areas, em tantas linhas quantas precisarem para nao se sobrepor
        var linhaFaixa = new Dictionary<int, int>();
        foreach (int n in m.NumerosDeFaixa)
        {
            linhaFaixa[n] = d.Titulos.Count;
            d.Titulos.Add((o.PrefixoFaixa + n.ToString(Br)).Trim());
        }
        var linhaArea = new Dictionary<string, int>();
        int primeira = d.Titulos.Count;
        var fins = new List<double>();
        foreach (AreaAParte a in m.Areas.OrderBy(a => a.De))
        {
            int i = fins.FindIndex(f => f <= a.De + 0.01);
            if (i < 0) { i = fins.Count; fins.Add(a.Ate); } else fins[i] = a.Ate;
            linhaArea[a.Codigo] = primeira + i;
        }
        for (int i = 0; i < fins.Count; i++) d.Titulos.Add(i == 0 ? "ÁREAS" : "");
        int linhas = d.Titulos.Count;
        double pe = -linhas * H;

        d.LarguraTitulos = Math.Max(12 * k, d.Titulos.Append("ESTACAS").Max(t => LarguraDoTexto(t, h)) + 2.5 * h);
        double xe = -d.LarguraTitulos, xd = d.Largura;

        // moldura interna (o retangulo de fora e desenhado a parte: e a ancora do diagrama no desenho)
        for (int i = 0; i <= linhas; i++) d.Linhas.Add(new LinhaDiagrama(new Pt(xe, -i * H), new Pt(xd, -i * H), Moldura));
        d.Linhas.Add(new LinhaDiagrama(new Pt(0, d.ReguaCima), new Pt(0, d.Pe), Moldura));
        for (int i = 0; i < linhas; i++)
            if (d.Titulos[i].Length > 0)
                d.Textos.Add(new TextoDiagrama(new Pt(xe + h, -(i + 0.5) * H), d.Titulos[i], h, false, Texto));
        d.Textos.Add(new TextoDiagrama(new Pt(xe + h, 0.5 * d.ReguaCima), "ESTACAS", h, false, Texto));
        d.Textos.Add(new TextoDiagrama(new Pt(xe + h, pe - 0.5 * d.ReguaBaixo), "ESTACAS", h, false, Texto));
        if (o.Titulo.Length > 0)
            d.Textos.Add(new TextoDiagrama(new Pt(xe, d.ReguaCima + 3.6 * k), o.Titulo, 2.667 * h, false, Texto));

        // regua: marca a cada estaca, marca maior e numero a cada N estacas; grade pelas linhas nas numeradas
        double porEstaca = 20.0 * d.EscalaH;
        d.CadaEstaca = Passo(porEstaca, 40 * h);
        bool menores = porEstaca >= h;
        int e0 = (int)Math.Ceiling(ini / 20.0 - 1e-9), e1 = (int)Math.Floor(fim / 20.0 + 1e-9);
        for (int e = e0; e <= e1; e++)
        {
            bool numerada = e % d.CadaEstaca == 0;
            if (!numerada && !menores) continue;
            double x = d.X(e * 20.0), t = (numerada ? 2.57 : 1.285) * k;
            d.Linhas.Add(new LinhaDiagrama(new Pt(x, 0), new Pt(x, t), Estacas));
            d.Linhas.Add(new LinhaDiagrama(new Pt(x, pe), new Pt(x, pe - t), Estacas));
            if (!numerada) continue;
            string numero = e.ToString(Br);
            d.Textos.Add(new TextoDiagrama(new Pt(x, 3.75 * k), numero, h, true, Estacas));
            d.Textos.Add(new TextoDiagrama(new Pt(x, pe - 3.75 * k), numero, h, true, Estacas));
            if (x > 1e-6 && x < xd - 1e-6) d.Linhas.Add(new LinhaDiagrama(new Pt(x, 0), new Pt(x, pe), Grade));
        }

        // onde cada faixa existe (tiras seguidas viram um quadro so) e cada area, com o codigo dela
        foreach ((int numero, int linha) in linhaFaixa)
        {
            double? s1 = null; double s2 = 0;
            void Fechar()
            {
                if (s1 is double a && s2 > a)
                    d.Quadros.Add(new QuadroDiagrama(d.X(a), d.X(s2), -(linha + 0.08) * H, -(linha + 0.92) * H));
            }
            foreach (Tira t in m.Faixas.Where(t => t.Numero == numero).OrderBy(t => t.De))
            {
                if (s1 != null && t.De <= s2 + 0.05) { s2 = Math.Max(s2, t.Ate); continue; }
                Fechar();
                s1 = t.De; s2 = t.Ate;
            }
            Fechar();
        }
        double hMenor = 0.667 * h;
        foreach (AreaAParte a in m.Areas)
        {
            if (!linhaArea.TryGetValue(a.Codigo, out int linha)) continue;
            double x1 = d.X(a.De), x2 = Math.Max(d.X(a.Ate), x1 + 0.05);
            d.Quadros.Add(new QuadroDiagrama(x1, x2, -(linha + 0.08) * H, -(linha + 0.92) * H));
        }

        // barras: a do Alargamento e mais baixa e fica por cima da de faixa inteira
        var lista = trechos.OrderBy(t => t.Alargamento ? 1 : 0).ThenBy(t => t.Inicio).ToList();
        foreach (TrechoDiagrama t in lista)
        {
            int linha;
            if (t.Faixa > 0 ? !linhaFaixa.TryGetValue(t.Faixa, out linha) : !linhaArea.TryGetValue(t.AreaCodigo, out linha)) continue;
            double x1 = d.X(Math.Max(t.Inicio, ini)), x2 = d.X(Math.Min(t.Fim, fim));
            if (x2 < x1 + 0.05) x2 = x1 + 0.05;
            // na linha das areas a barra desce um pouco: em cima dela vai o codigo da area
            (double c, double b) = t.Faixa > 0 ? (t.Alargamento ? (0.34, 0.66) : (0.18, 0.82)) : (t.Alargamento ? (0.48, 0.76) : (0.36, 0.88));
            d.Barras.Add(new BarraDiagrama(t.Id, t.Solucao, linha, x1, x2, -(linha + c) * H, -(linha + b) * H, t.Alargamento));
        }

        // texto de cada barra: solucao, extensao e area quando cabem; so a solucao quando a barra e curta. O da barra de
        // faixa inteira vai para o maior pedaco dela que nao esta debaixo de um Alargamento
        var porId = lista.ToDictionary(t => t.Id);
        foreach (BarraDiagrama b in d.Barras)
        {
            TrechoDiagrama t = porId[b.Trecho];
            double a1 = b.X1, a2 = b.X2;
            if (!b.Alargamento)
            {
                double x = b.X1, melhor = -1;
                foreach (BarraDiagrama c in d.Barras.Where(c => c.Alargamento && c.Linha == b.Linha && c.X1 < b.X2 && c.X2 > b.X1).OrderBy(c => c.X1))
                {
                    if (c.X1 - x > melhor) { melhor = c.X1 - x; a1 = x; a2 = c.X1; }
                    x = Math.Max(x, c.X2);
                }
                if (b.X2 - x > melhor) { melhor = b.X2 - x; a1 = x; a2 = b.X2; }
                if (melhor <= 0) continue;
            }
            // folga de uma altura de texto em cada ponta: a mascara do texto nao encosta na barra vizinha nem nos grips
            double alt = b.Alargamento ? hMenor : h, vao = a2 - a1 - 2.0 * alt;
            string medio = $"{t.Solucao}   {(t.Fim - t.Inicio).ToString("0.00", Br)} m";
            string longo = $"{medio}   {t.Area.ToString("#,##0.00", Br)} m²";
            string texto = LarguraDoTexto(longo, alt) <= vao ? longo : LarguraDoTexto(medio, alt) <= vao ? medio
                : LarguraDoTexto(t.Solucao, alt) <= vao ? t.Solucao : "";
            if (texto.Length == 0) continue;
            d.Textos.Add(new TextoDiagrama(new Pt(0.5 * (a1 + a2), 0.5 * (b.YCima + b.YBaixo)), texto, alt, true, Texto, Fundo: true,
                Vao: vao, Medio: texto == longo ? medio : texto == medio ? t.Solucao : "", Curto: texto == longo ? t.Solucao : ""));
        }

        // codigo de cada area, na folga de cima do quadro dela, quando ha altura para ele
        if (0.26 * H >= hMenor * 1.15)
            foreach (AreaAParte a in m.Areas)
            {
                if (!linhaArea.TryGetValue(a.Codigo, out int linha)) continue;
                double x1 = d.X(a.De), x2 = Math.Max(d.X(a.Ate), x1 + 0.05);
                if (LarguraDoTexto(a.Codigo, hMenor) > x2 - x1 - 0.4 * hMenor) continue;
                d.Textos.Add(new TextoDiagrama(new Pt(0.5 * (x1 + x2), -(linha + 0.22) * H), a.Codigo, hMenor, true, Grade));
            }
        return d;
    }

    /// <summary>Resumo do conteudo, para saber se o diagrama desenhado ainda vale.</summary>
    public string Assinatura()
    {
        var sb = new System.Text.StringBuilder();
        static string N(double v) => Math.Round(v, 3).ToString("R", CultureInfo.InvariantCulture);
        sb.Append(N(Inicio)).Append('|').Append(N(Fim)).Append('|').Append(N(EscalaH)).Append('|').Append(N(AlturaLinha)).Append('|')
            .Append(N(LarguraTitulos)).Append('|').Append(N(ReguaCima)).Append('|').Append(CadaEstaca);
        foreach (string t in Titulos) sb.Append(";T").Append(t);
        foreach (QuadroDiagrama q in Quadros) sb.Append(";Q").Append(N(q.X1)).Append(',').Append(N(q.X2)).Append(',').Append(N(q.YCima));
        foreach (BarraDiagrama b in Barras)
            sb.Append(";B").Append(b.Trecho).Append(',').Append(b.Solucao).Append(',').Append(b.Linha).Append(',').Append(N(b.X1)).Append(',')
                .Append(N(b.X2)).Append(',').Append(b.Alargamento ? 'a' : 'i');
        foreach (TextoDiagrama t in Textos) sb.Append(";X").Append(N(t.Posicao.X)).Append(',').Append(N(t.Posicao.Y)).Append(',').Append(t.Texto);
        return sb.ToString();
    }
}
