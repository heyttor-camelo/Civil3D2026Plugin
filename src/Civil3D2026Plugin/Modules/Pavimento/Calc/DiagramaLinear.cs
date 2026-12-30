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
    /// <summary>Regua de estacas em cima e embaixo.</summary>
    public bool ReguaCima { get; set; } = true;
    public bool ReguaBaixo { get; set; } = true;
    /// <summary>De quantas em quantas estacas a regua tem numero; 0 = o plugin escolhe pelo tamanho do texto.</summary>
    public int CadaEstaca { get; set; }
    /// <summary>O que o texto de cada barra mostra (quando cabe).</summary>
    public bool TextoSolucao { get; set; } = true;
    public bool TextoExtensao { get; set; } = true;
    public bool TextoArea { get; set; } = true;
    /// <summary>Escreve a estaca nas pontas de cada barra, na folga de cima da propria linha.</summary>
    public bool EstacasNasBarras { get; set; }
    /// <summary>
    /// Linhas (bands) na ordem em que aparecem, com visibilidade, titulo e altura proprios. Nulo = todas as faixas e as
    /// areas, na ordem padrao. Linha que existe na via e nao esta na lista entra no fim, visivel.
    /// </summary>
    public List<LinhaOpcao>? Linhas { get; set; }
}

/// <summary>
/// Uma linha (band) do diagrama. Chave: "F" + numero da faixa ou <see cref="DiagramaLinear.ChaveAreas"/>. Titulo vazio = o padrao; Altura 0 = a altura geral das linhas.
/// </summary>
public sealed record LinhaOpcao(string Chave, bool Visivel = true, string Titulo = "", double Altura = 0);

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
    double Vao = 0, string Medio = "", string Curto = "", double Giro = 0);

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
    /// <summary>Chave da linha das areas a parte (as das faixas sao "F" + numero).</summary>
    public const string ChaveAreas = "AREAS";
    public const string TituloAreas = "ÁREAS";
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public List<string> Titulos { get; } = new();
    /// <summary>Chave da linha de cada titulo (as areas podem ocupar varias linhas com a mesma chave).</summary>
    public List<string> Chaves { get; } = new();
    /// <summary>Altura de cada linha e a soma delas.</summary>
    public List<double> Alturas { get; } = new();
    public double AlturaTotal { get; private set; }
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
    public double Pe => -(AlturaTotal + ReguaBaixo);

    /// <summary>y local na linha i, na fracao f da altura dela (0 = borda de cima, 1 = a de baixo).</summary>
    public double Y(int i, double f)
    {
        double y = 0;
        for (int j = 0; j < i && j < Alturas.Count; j++) y += Alturas[j];
        return -(y + f * (i < Alturas.Count ? Alturas[i] : 0));
    }

    /// <summary>Chave da linha de uma faixa.</summary>
    public static string ChaveFaixa(int numero) => "F" + numero.ToString(CultureInfo.InvariantCulture);

    /// <summary>As linhas que a via tem, na ordem padrao, com o titulo padrao de cada uma (para a janela de propriedades).</summary>
    public static List<LinhaOpcao> LinhasPadrao(ModeloPavimento m, string prefixoFaixa)
    {
        var r = new List<LinhaOpcao>();
        foreach (int n in m.NumerosDeFaixa) r.Add(new LinhaOpcao(ChaveFaixa(n), true, (prefixoFaixa + n.ToString(Br)).Trim()));
        if (m.Areas.Count > 0) r.Add(new LinhaOpcao(ChaveAreas, true, TituloAreas));
        return r;
    }

    /// <summary>Junta a lista gravada com as linhas que a via tem: ordem e ajustes do usuario, depois as que faltam.</summary>
    public static List<LinhaOpcao> Resolver(List<LinhaOpcao> padrao, List<LinhaOpcao>? gravadas)
    {
        if (gravadas == null) return padrao;
        var r = new List<LinhaOpcao>();
        foreach (LinhaOpcao g in gravadas)
            if (padrao.Any(p => p.Chave == g.Chave) && r.All(x => x.Chave != g.Chave)) r.Add(g);
        foreach (LinhaOpcao p in padrao)
            if (r.All(x => x.Chave != p.Chave)) r.Add(p);
        return r;
    }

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
            ReguaCima = o.ReguaCima ? 5.14 * k : 0, ReguaBaixo = o.ReguaBaixo ? 5.14 * k : 0,
        };
        double H = d.AlturaLinha;

        // extensao da via: onde ha faixa ou area
        double ini = double.MaxValue, fim = double.MinValue;
        foreach (Tira t in m.Faixas) { ini = Math.Min(ini, t.De); fim = Math.Max(fim, t.Ate); }
        foreach (AreaAParte a in m.Areas) { ini = Math.Min(ini, a.De); fim = Math.Max(fim, a.Ate); }
        if (fim <= ini) { ini = m.Eixo.Inicio; fim = m.Eixo.Fim; }
        d.Inicio = ini; d.Fim = fim;
        d.Largura = (fim - ini) * d.EscalaH;

        // linhas (bands): uma por faixa; as areas, em tantas linhas quantas precisarem para nao se sobrepor. Ordem, visibilidade, titulo e altura vem das opcoes
        double hMenor = 0.667 * h;
        var fins = new List<double>();
        var faixaArea = new Dictionary<string, int>();
        foreach (AreaAParte a in m.Areas.OrderBy(a => a.De))
        {
            int i = fins.FindIndex(f => f <= a.De + 0.01);
            if (i < 0) { i = fins.Count; fins.Add(a.Ate); } else fins[i] = a.Ate;
            faixaArea[a.Codigo] = i;
        }
        var linhaFaixa = new Dictionary<int, int>();
        var linhaArea = new Dictionary<string, int>();
        foreach (LinhaOpcao l in Resolver(LinhasPadrao(m, o.PrefixoFaixa), o.Linhas))
        {
            if (!l.Visivel) continue;
            double alt = l.Altura > 0 ? Math.Max(l.Altura, 2.2 * h) : H;
            if (l.Chave == ChaveAreas)
            {
                int primeira = d.Titulos.Count;
                foreach ((string codigo, int i) in faixaArea) linhaArea[codigo] = primeira + i;
                for (int i = 0; i < fins.Count; i++)
                {
                    d.Titulos.Add(i > 0 ? "" : l.Titulo.Length > 0 ? l.Titulo : TituloAreas);
                    d.Chaves.Add(l.Chave); d.Alturas.Add(alt);
                }
            }
            else
            {
                int n = m.NumerosDeFaixa.FirstOrDefault(x => ChaveFaixa(x) == l.Chave, -1);
                if (n < 0) continue;
                linhaFaixa[n] = d.Titulos.Count;
                d.Titulos.Add(l.Titulo.Length > 0 ? l.Titulo : (o.PrefixoFaixa + n.ToString(Br)).Trim());
                d.Chaves.Add(l.Chave); d.Alturas.Add(alt);
            }
        }
        int linhas = d.Titulos.Count;
        d.AlturaTotal = d.Alturas.Sum();
        double pe = -d.AlturaTotal;

        d.LarguraTitulos = Math.Max(12 * k, d.Titulos.Append("ESTACAS").Max(t => LarguraDoTexto(t, h)) + 2.5 * h);
        double Y(int i, double f) => d.Y(i, f);
        double xe = -d.LarguraTitulos, xd = d.Largura;

        // moldura interna (o retangulo de fora e desenhado a parte: e a ancora do diagrama no desenho)
        for (int i = 0; i <= linhas; i++) d.Linhas.Add(new LinhaDiagrama(new Pt(xe, Y(i, 0)), new Pt(xd, Y(i, 0)), Moldura));
        d.Linhas.Add(new LinhaDiagrama(new Pt(0, d.ReguaCima), new Pt(0, d.Pe), Moldura));
        for (int i = 0; i < linhas; i++)
            if (d.Titulos[i].Length > 0)
                d.Textos.Add(new TextoDiagrama(new Pt(xe + h, Y(i, 0.5)), d.Titulos[i], h, false, Texto));
        if (o.ReguaCima) d.Textos.Add(new TextoDiagrama(new Pt(xe + h, 0.5 * d.ReguaCima), "ESTACAS", h, false, Texto));
        if (o.ReguaBaixo) d.Textos.Add(new TextoDiagrama(new Pt(xe + h, pe - 0.5 * d.ReguaBaixo), "ESTACAS", h, false, Texto));
        if (o.Titulo.Length > 0)
            d.Textos.Add(new TextoDiagrama(new Pt(xe, d.ReguaCima + 3.6 * k), o.Titulo, 2.667 * h, false, Texto));

        // regua: marca a cada estaca, marca maior e numero a cada N estacas; grade pelas linhas nas numeradas
        double porEstaca = 20.0 * d.EscalaH;
        d.CadaEstaca = o.CadaEstaca > 0 ? o.CadaEstaca : Passo(porEstaca, 40 * h);
        bool menores = porEstaca >= h;
        int e0 = (int)Math.Ceiling(ini / 20.0 - 1e-9), e1 = (int)Math.Floor(fim / 20.0 + 1e-9);
        for (int e = e0; e <= e1; e++)
        {
            bool numerada = e % d.CadaEstaca == 0;
            if (!numerada && !menores) continue;
            double x = d.X(e * 20.0), t = (numerada ? 2.57 : 1.285) * k;
            if (o.ReguaCima) d.Linhas.Add(new LinhaDiagrama(new Pt(x, 0), new Pt(x, t), Estacas));
            if (o.ReguaBaixo) d.Linhas.Add(new LinhaDiagrama(new Pt(x, pe), new Pt(x, pe - t), Estacas));
            if (!numerada) continue;
            string numero = e.ToString(Br);
            if (o.ReguaCima) d.Textos.Add(new TextoDiagrama(new Pt(x, 3.75 * k), numero, h, true, Estacas));
            if (o.ReguaBaixo) d.Textos.Add(new TextoDiagrama(new Pt(x, pe - 3.75 * k), numero, h, true, Estacas));
            if (x > 1e-6 && x < xd - 1e-6) d.Linhas.Add(new LinhaDiagrama(new Pt(x, 0), new Pt(x, pe), Grade));
        }

        // onde cada faixa existe (tiras seguidas viram um quadro so) e cada area, com o codigo dela
        foreach ((int numero, int linha) in linhaFaixa)
        {
            double? s1 = null; double s2 = 0;
            void Fechar()
            {
                if (s1 is double a && s2 > a)
                    d.Quadros.Add(new QuadroDiagrama(d.X(a), d.X(s2), Y(linha, 0.08), Y(linha, 0.92)));
            }
            foreach (Tira t in m.Faixas.Where(t => t.Numero == numero).OrderBy(t => t.De))
            {
                if (s1 != null && t.De <= s2 + 0.05) { s2 = Math.Max(s2, t.Ate); continue; }
                Fechar();
                s1 = t.De; s2 = t.Ate;
            }
            Fechar();
        }
        foreach (AreaAParte a in m.Areas)
        {
            if (!linhaArea.TryGetValue(a.Codigo, out int linha)) continue;
            double x1 = d.X(a.De), x2 = Math.Max(d.X(a.Ate), x1 + 0.05);
            d.Quadros.Add(new QuadroDiagrama(x1, x2, Y(linha, 0.08), Y(linha, 0.92)));
        }

        // barras: a do Alargamento e mais baixa e fica por cima da de faixa inteira
        var lista = trechos.OrderBy(t => t.Alargamento ? 1 : 0).ThenBy(t => t.Inicio).ToList();
        // Alargamento de faixa: uma barra por pedaco com parte nova (lancado na faixa inteira com parte nova so em 45 m, aparecia
        // com 658 m; Levindo, 30/12/2026). O texto vai no maior pedaco, com a soma das extensoes
        var pontas = new Dictionary<BarraDiagrama, (double De, double Ate)>();
        var extensao = new Dictionary<int, double>();
        var principal = new Dictionary<int, BarraDiagrama>();
        foreach (TrechoDiagrama t in lista)
        {
            int linha;
            if (t.Faixa > 0 ? !linhaFaixa.TryGetValue(t.Faixa, out linha) : !linhaArea.TryGetValue(t.AreaCodigo, out linha)) continue;
            IReadOnlyList<(double De, double Ate)> pedacos = t.Alargamento && t.Faixa > 0 ? m.IntervalosDoAlargamento(t.Faixa, t.Inicio, t.Fim) : Array.Empty<(double, double)>();
            if (pedacos.Count == 0) pedacos = new[] { (t.Inicio, t.Fim) };
            extensao[t.Id] = pedacos.Sum(p => p.De < p.Ate ? p.Ate - p.De : 0);
            foreach ((double p1, double p2) in pedacos)
            {
                double x1 = d.X(Math.Max(p1, ini)), x2 = d.X(Math.Min(p2, fim));
                if (x2 < x1 + 0.05) x2 = x1 + 0.05;
                // na linha das areas a barra desce um pouco: em cima dela vai o codigo da area
                // com as estacas nas pontas, a barra da faixa desce para abrir espaco legivel para elas em cima
                (double c, double b) = t.Faixa > 0
                    ? (o.EstacasNasBarras ? (t.Alargamento ? (0.46, 0.76) : (0.32, 0.88)) : (t.Alargamento ? (0.34, 0.66) : (0.18, 0.82)))
                    : (t.Alargamento ? (0.48, 0.76) : (0.36, 0.88));
                var barra = new BarraDiagrama(t.Id, t.Solucao, linha, x1, x2, Y(linha, c), Y(linha, b), t.Alargamento);
                d.Barras.Add(barra);
                pontas[barra] = (p1, p2);
                if (!principal.TryGetValue(t.Id, out var pr) || pr.X2 - pr.X1 < x2 - x1) principal[t.Id] = barra;
            }
        }

        // texto de cada barra: solucao, extensao e area quando cabem; so a solucao quando a barra e curta. O da barra de
        // faixa inteira vai para o maior pedaco dela que nao esta debaixo de um Alargamento
        var porId = lista.ToDictionary(t => t.Id);
        foreach (BarraDiagrama b in d.Barras)
        {
            TrechoDiagrama t = porId[b.Trecho];
            if (!ReferenceEquals(principal[b.Trecho], b)) continue;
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
            // partes escolhidas nas opcoes; quando nao cabem, cai a ultima, depois a do meio
            var partes = new List<string>();
            if (o.TextoSolucao) partes.Add(t.Solucao);
            if (o.TextoExtensao) partes.Add(extensao[t.Id].ToString("0.00", Br) + " m");
            if (o.TextoArea) partes.Add(t.Area.ToString("#,##0.00", Br) + " m²");
            if (partes.Count == 0) continue;
            string curto = partes[0];
            string medio = partes.Count > 1 ? partes[0] + "   " + partes[1] : curto;
            string longo = string.Join("   ", partes);
            string texto = LarguraDoTexto(longo, alt) <= vao ? longo : LarguraDoTexto(medio, alt) <= vao ? medio
                : LarguraDoTexto(curto, alt) <= vao ? curto : "";
            if (texto.Length == 0) continue;
            d.Textos.Add(new TextoDiagrama(new Pt(0.5 * (a1 + a2), 0.5 * (b.YCima + b.YBaixo)), texto, alt, true, Texto, Fundo: true,
                Vao: vao, Medio: texto == longo && medio != longo ? medio : texto != curto ? curto : "",
                Curto: texto == longo && medio != longo && curto != medio ? curto : ""));
        }

        // codigo de cada area, na folga de cima do quadro dela, quando ha altura para ele
        foreach (AreaAParte a in m.Areas)
            {
                if (!linhaArea.TryGetValue(a.Codigo, out int linha)) continue;
                if (0.26 * d.Alturas[linha] < hMenor * 1.15) continue;
                double x1 = d.X(a.De), x2 = Math.Max(d.X(a.Ate), x1 + 0.05);
                if (LarguraDoTexto(a.Codigo, hMenor) > x2 - x1 - 0.4 * hMenor) continue;
                d.Textos.Add(new TextoDiagrama(new Pt(0.5 * (x1 + x2), Y(linha, 0.22)), a.Codigo, hMenor, true, Grade));
            }

        // estaca nas pontas de cada barra, na folga de cima da linha dela (divisa de dois trechos: uma so); quando duas
        // ficam coladas, so a primeira tem texto
        if (o.EstacasNasBarras)
            for (int linha = 0; linha < linhas; linha++)
            {
                // entre a moldura do quadro (8% da linha) e o topo da barra (32% na faixa, 36% nas areas): no meio dessa
                // folga nao cruza nenhuma linha
                bool deFaixa = linhaFaixa.ContainsValue(linha);
                double topoBarra = deFaixa ? 0.32 : 0.36;
                double folga = (topoBarra - 0.08 - 0.02) * d.Alturas[linha];
                double ht = Math.Min(hMenor, folga / 1.15);
                if (ht < 0.3 * h) continue;
                // 1 = inicio de barra, 2 = fim, 3 = divisa de duas (inicio de uma e fim de outra)
                var vistas = new SortedDictionary<double, int>();
                foreach (BarraDiagrama b in d.Barras.Where(b => b.Linha == linha))
                {
                    (double pi, double pf) = pontas[b];
                    double a = Math.Round(Math.Clamp(pi, ini, fim), 2), z = Math.Round(Math.Clamp(pf, ini, fim), 2);
                    vistas[a] = vistas.GetValueOrDefault(a) | 1;
                    vistas[z] = vistas.GetValueOrDefault(z) | 2;
                }
                double livre = double.MinValue, y = Y(linha, 0.5 * (0.08 + topoBarra));
                // codigos das areas ja escritos nesta linha: a estaca nao passa por cima deles
                double yTopo = Y(linha, 0), yPe = Y(linha, 1);
                var ocupados = d.Textos.Where(x => x.Posicao.Y <= Math.Max(yTopo, yPe) && x.Posicao.Y >= Math.Min(yTopo, yPe))
                    .Select(x => (x.Posicao.X - 0.5 * LarguraDoTexto(x.Texto, x.Altura), x.Posicao.X + 0.5 * LarguraDoTexto(x.Texto, x.Altura),
                        x.Posicao.Y - 0.5 * x.Altura, x.Posicao.Y + 0.5 * x.Altura)).ToList();
                foreach ((double e, int lado) in vistas)
                {
                    int inteira = (int)Math.Floor(e / 20.0 + 1e-9);
                    string texto = inteira.ToString(Br) + "+" + (e - inteira * 20.0).ToString("00.00", Br);
                    double w = LarguraDoTexto(texto, ht);
                    if (w > d.Largura) continue;
                    // ponta solta: o texto vai para dentro da barra (a lateral do quadro nao corta o texto); divisa: centrado
                    double x = d.X(e) + (lado == 1 ? 0.5 * w + 0.3 * ht : lado == 2 ? -(0.5 * w + 0.3 * ht) : 0);
                    x = Math.Clamp(x, 0.5 * w + 0.2 * ht, d.Largura - 0.5 * w - 0.2 * ht);
                    if (x - 0.5 * w < livre) continue;
                    if (ocupados.Any(o => x - 0.5 * w < o.Item2 + 0.3 * ht && x + 0.5 * w > o.Item1 - 0.3 * ht
                            && y - 0.5 * ht < o.Item4 && y + 0.5 * ht > o.Item3)) continue;
                    livre = x + 0.5 * w + 0.6 * ht;
                    d.Textos.Add(new TextoDiagrama(new Pt(x, y), texto, ht, true, Estacas));
                }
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
        // so entra quando difere do diagrama padrao: o resumo dos diagramas ja desenhados continua o mesmo
        if (Math.Abs(AlturaTotal - Titulos.Count * AlturaLinha) > 1e-6 || Math.Abs(ReguaBaixo - ReguaCima) > 1e-9)
            sb.Append("|P").Append(N(Pe)).Append(string.Concat(Alturas.Select(a => "," + N(a))));
        foreach (string t in Titulos) sb.Append(";T").Append(t);
        foreach (QuadroDiagrama q in Quadros) sb.Append(";Q").Append(N(q.X1)).Append(',').Append(N(q.X2)).Append(',').Append(N(q.YCima));
        foreach (BarraDiagrama b in Barras)
            sb.Append(";B").Append(b.Trecho).Append(',').Append(b.Solucao).Append(',').Append(b.Linha).Append(',').Append(N(b.X1)).Append(',')
                .Append(N(b.X2)).Append(',').Append(b.Alargamento ? 'a' : 'i');
        foreach (TextoDiagrama t in Textos) sb.Append(";X").Append(N(t.Posicao.X)).Append(',').Append(N(t.Posicao.Y)).Append(',').Append(t.Texto);
        return sb.ToString();
    }
}
