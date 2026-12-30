using Clipper2Lib;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Faixa cuja linha de fora (meio-fio) acaba antes do pavimento: continua pela paralela ao eixo.</summary>
public sealed record Prolongamento(int Faixa, double De, double Ate, double Afast, string AreaCodigo, double M2, List<Pt> Linha);

/// <summary>
/// Ponta da via (embocadura com os raios de esquina) entre o comeco ou o fim das faixas e o fim do pavimento: as linhas das
/// faixas seguem pela paralela ate o fim do pavimento e as faixas de fora levam o alargamento dos raios.
/// </summary>
public sealed record PontaVia(bool Inicio, double De, double Ate, List<int> Faixas, List<List<Pt>> Linhas, List<string> Areas, double M2)
{
    /// <summary>Regiao que a faixa ganha (escolha interativa): so as sobras (raios) dentro dela vao para a faixa.</summary>
    public Regiao? Ganho { get; init; }
}

/// <summary>Baia (pista de parada e chanfros) encostada numa faixa sem meio-fio entre elas: a area passa a ser da faixa.</summary>
public sealed record UniaoBaia(string AreaCodigo, int Faixa, double M2, double Contato, EstAf Referencia);

/// <summary>
/// "Prolongar faixas" (pedido de 22/12/2026): areas que para o Heyvid sao faixa. So propoe; quem aplica e o comando,
/// com confirmacao. Fica de fora o que tem meio-fio entre a area e a faixa (tiras por fora do meio-fio, bocas de rua,
/// retornos, ciclovia) e a area por fora da linha de bordo encostada numa faixa principal (A2 do SL21).
/// </summary>
/// <summary>
/// O que uma faixa ganharia com uma area encostada nela (Prolongar faixas interativo): na ponta da faixa as linhas dela
/// seguem pela paralela ate o fim da area (e os raios vao junto); do lado, a area inteira passa a ser da faixa.
/// </summary>
public sealed record GanhoFaixa(string AreaCodigo, int Faixa, bool Ponta, bool ComMeioFio, double M2, Regiao Regiao, PontaVia? Plano, UniaoBaia? Uniao);

public static class ProlongarFaixas
{
    /// <summary>
    /// Areas encostadas na faixa (1 m de contato ou mais) e o que ela ganharia com cada uma. As da ponta seguem a faixa pela
    /// paralela; as do lado entram inteiras (as com meio-fio entre a area e a faixa vem marcadas: so entram se clicadas).
    /// </summary>
    public static List<GanhoFaixa> Candidatas(ModeloPavimento m, int faixa)
    {
        var r = new List<GanhoFaixa>();
        var tiras = m.Faixas.Where(t => t.Numero == faixa && t.Esq != null && t.Dir != null).ToList();
        if (tiras.Count == 0) return r;
        double fDe = tiras.Min(t => t.De), fAte = tiras.Max(t => t.Ate);
        foreach (AreaAParte a in m.Areas)
        {
            if (a.UnidaAFaixa > 0) continue;
            var gorda = Clipper.InflatePaths(a.Area.Caminhos, 0.10 * Regiao.Escala, JoinType.Miter, EndType.Polygon);
            Tira? toque = null; double contato = 0;
            foreach (Tira t in tiras)
            {
                double c = Math.Abs(Clipper.Area(Clipper.Intersect(gorda, t.Area.Caminhos, FillRule.NonZero))) / (Regiao.Escala * Regiao.Escala) / 0.10;
                if (c > contato) { contato = c; toque = t; }
            }
            if (toque == null || contato < 1) continue;
            bool depois = a.De >= fAte - 1.0, antes = a.Ate <= fDe + 1.0;
            if (depois || antes)
            {
                Tira tp = depois ? tiras.OrderBy(t => t.Ate).Last() : tiras.OrderBy(t => t.De).First();
                if (PlanoDaPonta(m, a, tp, depois) is { } g) r.Add(g with { Faixa = faixa });
                continue;
            }
            double sm = 0.5 * (Math.Max(a.De, toque.De) + Math.Min(a.Ate, toque.Ate));
            double centro = 0.5 * (toque.AfastEsq(sm) + toque.AfastDir(sm));
            double ac = m.Eixo.Projetar(a.Area.PontoInterno()).Afast;
            Cadeia? entre = ac < centro ? toque.Esq : toque.Dir;
            bool meioFio = entre != null && entre.Tipo == Cadeia.Guia;
            r.Add(new GanhoFaixa(a.Codigo, faixa, false, meioFio, a.Area.Area, a.Area, null,
                new UniaoBaia(a.Codigo, faixa, a.Area.Area, contato, a.Referencia)));
        }
        return r;
    }

    /// <summary>Linhas da faixa pela paralela ate o fim da area da ponta, e o que a faixa ganha (com os raios).</summary>
    private static GanhoFaixa? PlanoDaPonta(ModeloPavimento m, AreaAParte a, Tira t, bool depois)
    {
        double lim = depois ? t.Ate : t.De;
        int passo = depois ? 1 : -1;
        double sm = lim - 0.3 * passo;
        double sAte = Andar(m, lim, passo, 0.5 * (t.AfastEsq(sm) + t.AfastDir(sm)), t.AfastEsq(sm), t.AfastDir(sm), x => ReferenceEquals(x, a));
        if (Math.Abs(sAte - lim) < 1) return null;
        double longe = sAte + 1.0 * passo;
        var linhas = new List<List<Pt>>();
        foreach (Cadeia c in new[] { t.Esq!, t.Dir! })
        {
            double fimC = depois ? c.Fim : c.Inicio;
            if (depois ? fimC >= a.Ate - 0.5 : fimC <= a.De + 0.5) continue; // a linha ja atravessa a area
            double s0 = depois ? Math.Max(fimC, lim) : Math.Min(fimC, lim);
            linhas.Add(Paralela(m, c, s0, longe, passo));
        }
        if (linhas.Count == 0) return null;
        // ganho: a area entre as linhas da faixa (paralelas) mais as sobras estreitas e curtas (raios)
        double a1 = Math.Min(t.AfastEsq(sm), t.AfastDir(sm)), a2 = Math.Max(t.AfastEsq(sm), t.AfastDir(sm));
        double b1 = Math.Min(lim, longe), b2 = Math.Max(lim, longe);
        var banda = new List<Pt>();
        int nb = Math.Max(1, (int)Math.Ceiling((b2 - b1) / 1.0));
        for (int k = 0; k <= nb; k++) banda.Add(m.Eixo.Ponto(b1 + (b2 - b1) * k / nb, a1));
        for (int k = nb; k >= 0; k--) banda.Add(m.Eixo.Ponto(b1 + (b2 - b1) * k / nb, a2));
        Path64 pb = Caminho(a.Area, banda);
        Paths64 dentro = Clipper.Intersect(a.Area.Caminhos, new Paths64 { pb }, FillRule.NonZero);
        // lado com outra faixa na ponta: a sobra dele e da outra faixa (embocadura de varias faixas)
        bool outraAbaixo = m.FaixaEm(sm, a1 - 0.5) != null, outraAcima = m.FaixaEm(sm, a2 + 0.5) != null;
        var junta = new Paths64(dentro);
        foreach (Path64 c in Clipper.Difference(a.Area.Caminhos, new Paths64 { pb }, FillRule.NonZero))
        {
            double ar = Clipper.Area(c) / (Regiao.Escala * Regiao.Escala);
            if (ar <= 0.01) continue;
            var ps = c.Select(q => m.Eixo.Projetar(new Pt(q.X / Regiao.Escala + a.Area.Ox, q.Y / Regiao.Escala + a.Area.Oy))).ToList();
            double mediaAf = ps.Average(p => p.Afast);
            if ((mediaAf < a1 && outraAbaixo) || (mediaAf > a2 && outraAcima)) continue;
            if (ps.Max(p => p.Afast) - ps.Min(p => p.Afast) <= RaioLarguraMax && ps.Max(p => p.Estaca) - ps.Min(p => p.Estaca) <= RaioComprimentoMax)
                junta.Add(c);
        }
        var reg = new Regiao(Clipper.Union(junta, FillRule.NonZero), a.Area.Ox, a.Area.Oy);
        if (reg.Area < 0.5) return null;
        var plano = new PontaVia(!depois, a.De, a.Ate, new List<int> { t.Numero }, linhas, new List<string> { a.Codigo }, reg.Area) { Ganho = reg };
        return new GanhoFaixa(a.Codigo, t.Numero, true, false, reg.Area, reg, plano, null);
    }

    /// <summary>
    /// Ate onde a faixa segue na ponta: pelo meio dela (afast am) enquanto ha area aceita, e para quando a rua que cruza
    /// comeca (pavimento mais de <see cref="RaioLarguraMax"/> alem das faixas, f1..f2, de um dos lados).
    /// </summary>
    private static double Andar(ModeloPavimento m, double lim, int passo, double am, double f1, double f2, Func<AreaAParte, bool> aceita)
    {
        double sFim = lim;
        for (double s = lim + 0.25 * passo; Math.Abs(s - lim) <= 80; s += 0.25 * passo)
        {
            if (m.FaixaEm(s, am) != null) break;
            AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(s, am));
            if (a == null || !aceita(a)) break;
            if (m.Pavimento.Contem(m.Eixo.Ponto(s, f1 - RaioLarguraMax)) || m.Pavimento.Contem(m.Eixo.Ponto(s, f2 + RaioLarguraMax))) break;
            sFim = s;
        }
        return sFim;
    }

    /// <summary>
    /// Linha pela paralela ao eixo no afastamento em que a cadeia acaba (s0), ate a estaca longe; entra 2 m na propria
    /// linha (seguindo-a, pode ser curva) para emendar sem vao.
    /// </summary>
    private static List<Pt> Paralela(ModeloPavimento m, Cadeia c, double s0, double longe, int passo)
    {
        double af = c.Afast(s0);
        double ss = s0 - 2.0 * passo;
        double de = Math.Min(ss, longe), ate = Math.Max(ss, longe);
        var linha = new List<Pt>();
        int n = Math.Max(1, (int)Math.Ceiling((ate - de) / 1.0));
        for (int k = 0; k <= n; k++)
        {
            double s = de + (ate - de) * k / n;
            bool naLinha = passo > 0 ? s <= s0 : s >= s0;
            linha.Add(m.Eixo.Ponto(s, naLinha ? c.Afast(s) : af));
        }
        return linha;
    }
    /// <summary>Menor prolongamento proposto (m): o mesmo minimo de uma divisa que divide faixa.</summary>
    public const double ComprimentoMin = 15;
    /// <summary>Largura media maxima de uma baia (m): acima disso e cruzamento ou boca de rua.</summary>
    public const double LarguraMaxBaia = 8;
    /// <summary>Menor contato da baia com a faixa, ao longo da divisa (m).</summary>
    public const double ContatoMinBaia = 10;
    /// <summary>Maior largura (m, na transversal) e comprimento (m) de um raio de esquina que a faixa de fora leva: alem disso
    /// e a rua que cruza, e fica area.</summary>
    public const double RaioLarguraMax = 15, RaioComprimentoMax = 30;

    /// <summary>Sobra de pavimento na ponta da via, fora das paralelas, que vai para a faixa vizinha (raio de esquina).</summary>
    public static bool EhRaio(AreaAParte a, PontaVia p)
        => a.UnidaAFaixa <= 0 && a.FaixaVizinha > 0 && a.De >= p.De - 1.5 && a.Ate <= p.Ate + 1.5
           && a.AfastMax - a.AfastMin <= RaioLarguraMax && a.Ate - a.De <= RaioComprimentoMax;

    public static (List<Prolongamento> Prolongar, List<UniaoBaia> Unir, List<PontaVia> Pontas) Propor(ModeloPavimento m)
    {
        var pro = Prolongamentos(m);
        var uni = Baias(m);
        var pon = Pontas(m);
        return (pro, uni, pon);
    }

    /// <summary>Areas que estao antes do comeco (ou depois do fim) de todas as faixas: a ponta da via.</summary>
    public static bool NaPonta(ModeloPavimento m, AreaAParte a, bool inicio, double limite)
        => inicio ? a.Ate <= limite + 0.5 : a.De >= limite - 0.5;

    private static List<PontaVia> Pontas(ModeloPavimento m)
    {
        var r = new List<PontaVia>();
        var faixas = m.Faixas.Where(t => t.Esq != null && t.Dir != null).ToList();
        if (faixas.Count == 0) return r;
        foreach (bool inicio in new[] { true, false })
        {
            double lim = inicio ? faixas.Min(t => t.De) : faixas.Max(t => t.Ate);
            var areas = m.Areas.Where(a => a.UnidaAFaixa <= 0 && NaPonta(m, a, inicio, lim)).ToList();
            if (areas.Count == 0) continue;
            double sm = lim + (inicio ? 0.3 : -0.3);
            var naPonta = faixas.Where(t => t.Cobre(sm)).ToList();
            if (naPonta.Count == 0) continue;
            var cadeias = naPonta.SelectMany(t => new[] { t.Esq!, t.Dir! }).Distinct().ToList();
            var linhas = new List<List<Pt>>();
            var afs = new List<double>();
            double alem = lim;
            int passo = inicio ? -1 : 1;
            // ate onde vai: anda pelo meio de cada faixa enquanto ha area da ponta (o meio-fio pode ja ter acabado ou o
            // pavimento afinar junto dele, como no fim da Boa Ventura)
            double sFim = lim;
            double f1 = naPonta.Min(t => t.AfastEsq(sm)), f2 = naPonta.Max(t => t.AfastDir(sm));
            foreach (Tira t in naPonta)
            {
                double am = 0.5 * (t.AfastEsq(sm) + t.AfastDir(sm));
                double s = Andar(m, lim, passo, am, f1, f2, a => areas.Contains(a));
                if (inicio ? s < sFim : s > sFim) sFim = s;
            }
            if (Math.Abs(sFim - lim) < 1) continue;
            double longe = sFim + 1.0 * passo; // passa um pouco da borda: a faixa chega ate o fim do pavimento, sem sobra
            alem = longe;
            foreach (Cadeia c in cadeias)
            {
                // a linha que ja atravessa a ponta nao precisa (ela mesma divide); a que acaba no meio dela segue do fim dela
                double fimC = inicio ? c.Inicio : c.Fim;
                if (inicio ? fimC <= sFim + 0.5 : fimC >= sFim - 0.5) continue;
                double s0 = inicio ? Math.Min(fimC, lim) : Math.Max(fimC, lim);
                afs.Add(c.Afast(s0));
                linhas.Add(Paralela(m, c, s0, longe, passo));
            }
            if (linhas.Count == 0) continue;
            // o que entra: o pavimento entre as paralelas de fora, mais os raios (sobras estreitas e curtas fora delas)
            double a1 = Math.Min(afs.Min(), naPonta.Min(t => t.AfastEsq(sm))), a2 = Math.Max(afs.Max(), naPonta.Max(t => t.AfastDir(sm)));
            double b1 = Math.Min(lim, alem), b2 = Math.Max(lim, alem);
            var banda = new List<Pt>();
            int nb = Math.Max(1, (int)Math.Ceiling((b2 - b1) / 1.0));
            for (int k = 0; k <= nb; k++) banda.Add(m.Eixo.Ponto(b1 + (b2 - b1) * k / nb, a1));
            for (int k = nb; k >= 0; k--) banda.Add(m.Eixo.Ponto(b1 + (b2 - b1) * k / nb, a2));
            double m2 = 0; var codigos = new List<string>();
            foreach (AreaAParte a in areas)
            {
                double dentro = AreaComum(a.Area, banda), raios = 0;
                foreach (var (sx, ax, ar) in Sobras(m, a.Area, banda))
                    if (ax <= RaioLarguraMax && sx <= RaioComprimentoMax) raios += ar;
                if (dentro + raios < 0.5) continue;
                m2 += dentro + raios; codigos.Add(a.Codigo);
            }
            if (m2 < 1) continue;
            r.Add(new PontaVia(inicio, inicio ? areas.Min(a => a.De) : lim, inicio ? lim : areas.Max(a => a.Ate),
                naPonta.Select(t => t.Numero).Distinct().OrderBy(x => x).ToList(), linhas, codigos, m2));
        }
        return r;
    }
    private static List<Prolongamento> Prolongamentos(ModeloPavimento m)
    {
        var r = new List<Prolongamento>();
        var feitas = new HashSet<(int, bool)>();
        foreach (Tira t in m.Faixas)
        {
            if (t.Esq == null || t.Dir == null) continue;
            double meio = 0.5 * (t.De + t.Ate);
            bool foraEsq = Math.Abs(t.AfastEsq(meio)) > Math.Abs(t.AfastDir(meio));
            Cadeia fora = foraEsq ? t.Esq : t.Dir, dentro = foraEsq ? t.Dir : t.Esq;
            if (fora.Tipo != Cadeia.Guia || dentro.Tipo != Cadeia.Divisa) continue;
            foreach (bool frente in new[] { true, false })
            {
                double s0 = frente ? t.Ate : t.De;
                if (Math.Abs((frente ? fora.Fim : fora.Inicio) - s0) > 0.05) continue;
                double limite = frente ? dentro.Fim : dentro.Inicio;
                if ((frente ? limite - s0 : s0 - limite) < ComprimentoMin) continue;
                if (!feitas.Add((fora.Id, frente))) continue;
                double af = fora.Afast(s0);
                int passo = frente ? 1 : -1;
                // anda pela paralela enquanto ha pavimento fora de faixa entre a linha de dentro e a paralela
                double sFim = s0;
                for (double s = s0 + 0.5 * passo; frente ? s <= limite : s >= limite; s += passo)
                {
                    double ad = dentro.Afast(s), am = 0.5 * (ad + af);
                    if (m.FaixaEm(s, am) != null) break;
                    if (!m.Pavimento.Contem(m.Eixo.Ponto(s, am))) break; // a area ganha e so o que tem pavimento (recortada abaixo)
                    sFim = s;
                }
                if (Math.Abs(sFim - s0) < ComprimentoMin) continue;
                double de = Math.Min(s0, sFim), ate = Math.Max(s0, sFim);
                var linha = new List<Pt>();
                int n = Math.Max(1, (int)Math.Ceiling((ate - de) / 2.0));
                for (int k = 0; k <= n; k++) linha.Add(m.Eixo.Ponto(de + (ate - de) * k / n, af));
                if (!frente) linha.Reverse();
                // area ganha: a faixa entre a linha de dentro e a paralela, nas areas
                var banda = new List<Pt>();
                var volta = new List<Pt>();
                for (int k = 0; k <= n; k++)
                {
                    double s = de + (ate - de) * k / n;
                    banda.Add(m.Eixo.Ponto(s, dentro.Afast(s)));
                    volta.Add(m.Eixo.Ponto(s, af));
                }
                volta.Reverse(); banda.AddRange(volta);
                double m2 = 0; string codigo = "";
                Pt ref0 = m.Eixo.Ponto(s0 + passo * 1.0, 0.5 * (dentro.Afast(s0 + passo) + af));
                foreach (AreaAParte a in m.Areas)
                {
                    double ai = AreaComum(a.Area, banda);
                    if (ai > 0.01) { m2 += ai; if (codigo.Length == 0 || a.Area.Contem(ref0)) codigo = a.Codigo; }
                }
                if (m2 < 1) continue;
                r.Add(new Prolongamento(t.Numero, de, ate, af, codigo, m2, linha));
            }
        }
        return r;
    }

    private static List<UniaoBaia> Baias(ModeloPavimento m)
    {
        var r = new List<UniaoBaia>();
        var faixas = m.Faixas.ToList();
        if (faixas.Count == 0) return r;
        var seq = faixas.GroupBy(t => t.Sequencia).ToDictionary(g => g.Key, g => g.Sum(t => t.Ate - t.De));
        double maior = seq.Values.Max();
        foreach (AreaAParte a in m.Areas)
        {
            if (a.UnidaAFaixa > 0) continue;
            double comp = a.Ate - a.De;
            if (comp < 1 || a.Area.Area / comp > LarguraMaxBaia) continue;
            var gorda = Clipper.InflatePaths(a.Area.Caminhos, 0.10 * Regiao.Escala, JoinType.Miter, EndType.Polygon);
            UniaoBaia? melhor = null;
            foreach (Tira t in faixas)
            {
                if (seq[t.Sequencia] >= m.Opcoes.FracaoFaixaAdicional * maior) continue; // so faixa adicional (a da baia)
                double sob = Math.Min(a.Ate, t.Ate) - Math.Max(a.De, t.De);
                if (sob < 1) continue;
                double contato = Math.Abs(Clipper.Area(Clipper.Intersect(gorda, t.Area.Caminhos, FillRule.NonZero))) / (Regiao.Escala * Regiao.Escala) / 0.10;
                if (contato < ContatoMinBaia) continue;
                double sm = 0.5 * (Math.Max(a.De, t.De) + Math.Min(a.Ate, t.Ate));
                double centro = 0.5 * (t.AfastEsq(sm) + t.AfastDir(sm));
                double ac = m.Eixo.Projetar(a.Area.PontoInterno()).Afast;
                Cadeia? entre = ac < centro ? t.Esq : t.Dir;
                if (entre == null || entre.Tipo != Cadeia.Divisa) continue;
                if (melhor == null || contato > melhor.Contato) melhor = new UniaoBaia(a.Codigo, t.Numero, a.Area.Area, contato, a.Referencia);
            }
            if (melhor != null) r.Add(melhor);
        }
        return r;
    }

    private static Path64 Caminho(Regiao reg, List<Pt> poligono)
        => new(poligono.Select(q => new Point64((long)Math.Round((q.X - reg.Ox) * Regiao.Escala), (long)Math.Round((q.Y - reg.Oy) * Regiao.Escala))));

    private static double AreaComum(Regiao reg, List<Pt> poligono)
    {
        var i = Clipper.Intersect(reg.Caminhos, new Paths64 { Caminho(reg, poligono) }, FillRule.NonZero);
        return Math.Abs(Clipper.Area(i)) / (Regiao.Escala * Regiao.Escala);
    }

    /// <summary>Pedacos da regiao fora do poligono: extensao ao longo do eixo, na transversal (m) e area (m2) de cada um.</summary>
    private static IEnumerable<(double Comp, double Larg, double M2)> Sobras(ModeloPavimento m, Regiao reg, List<Pt> poligono)
    {
        var d = Clipper.Difference(reg.Caminhos, new Paths64 { Caminho(reg, poligono) }, FillRule.NonZero);
        foreach (Path64 c in d)
        {
            double ar = Clipper.Area(c) / (Regiao.Escala * Regiao.Escala);
            if (ar <= 0.01) continue; // furo ou farelo
            var ps = c.Select(q => m.Eixo.Projetar(new Pt(q.X / Regiao.Escala + reg.Ox, q.Y / Regiao.Escala + reg.Oy))).ToList();
            yield return (ps.Max(p => p.Estaca) - ps.Min(p => p.Estaca), ps.Max(p => p.Afast) - ps.Min(p => p.Afast), ar);
        }
    }
}
