using Clipper2Lib;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Tudo o que a leitura do desenho entrega para a logica: so numeros e pontos.</summary>
public sealed class EntradaPavimento
{
    /// <summary>Eixo de referencia amostrado (estaca em metros, x, y).</summary>
    public List<(double Estaca, double X, double Y)> Eixo { get; set; } = new();
    /// <summary>Quadrilateros do topo do pavimento entre secoes consecutivas do corredor (4 pontos cada).</summary>
    public List<IReadOnlyList<Pt>> Quads { get; set; } = new();
    /// <summary>Linhas do bordo do pavimento (GUIA/Flange), uma por baseline e Region.</summary>
    public List<IReadOnlyList<Pt>> Guias { get; set; } = new();
    /// <summary>Linhas de divisa de faixa (sinalizacao).</summary>
    public List<IReadOnlyList<Pt>> Divisas { get; set; } = new();
    /// <summary>Linhas do bordo existente (cadastro).</summary>
    public List<IReadOnlyList<Pt>> Existente { get; set; } = new();
    /// <summary>Numeros de faixa definidos pelo usuario (ponto de referencia dentro da faixa).</summary>
    public List<AjusteFaixa> Numeros { get; set; } = new();
    /// <summary>Areas a parte unidas a uma faixa pelo usuario (ponto de referencia dentro da area; faixa 0 = isolada).</summary>
    public List<AjusteArea> Unioes { get; set; } = new();
}

public sealed record AjusteFaixa(double Estaca, double Afast, int Numero);
public sealed record AjusteArea(double Estaca, double Afast, int Faixa);

public sealed class OpcoesModelo
{
    /// <summary>Distancia do eixo ate onde se procura pavimento (m).</summary>
    public double LarguraBusca { get; set; } = 60;
    /// <summary>Fracao minima coberta por pavimento para uma tira entre duas linhas contar como faixa.</summary>
    public double CoberturaFaixa { get; set; } = 0.6;
    public double LarguraMinFaixa { get; set; } = 1.8;
    /// <summary>Area a parte menor que isto e ignorada (m2).</summary>
    public double AreaMinParte { get; set; } = 2.0;
    /// <summary>Largura media minima de uma area a parte ou fatia (m).</summary>
    public double LarguraMinParte { get; set; } = 0.30;
    public double LarguraMinFatia { get; set; } = 0.05;
    public double Passo { get; set; } = 1.0;
    /// <summary>Fresta entre pedacos de pavimento fechada na uniao, por lado (m).</summary>
    public double FechamentoFresta { get; set; } = 0.15;
    /// <summary>Vao ligado sozinho sem virar pendencia (m).</summary>
    public double ToleranciaVao { get; set; } = 1.0;
    public OpcoesCadeia Divisas { get; set; } = new() { TolAfast = 0.6 };
    public OpcoesCadeia Guias { get; set; } = new() { TolAfast = 1.0, VaoMax = 1e9, FracaoLongitudinalMin = 0.9 };
}

/// <summary>Espaco entre duas linhas longitudinais vizinhas, num intervalo de estacas.</summary>
public sealed class Tira
{
    public int Id { get; internal set; }
    /// <summary>Linha da esquerda (null = limite de busca, fora do bordo).</summary>
    public Cadeia? Esq { get; internal set; }
    public Cadeia? Dir { get; internal set; }
    public double De { get; internal set; }
    public double Ate { get; internal set; }
    public bool EhFaixa { get; internal set; }
    /// <summary>Numero da faixa (o da nota de servico). 0 quando nao e faixa.</summary>
    public int Numero { get; internal set; }
    public Regiao Area { get; internal set; } = null!;
    public double LarguraMedia { get; internal set; }
    public double Cobertura { get; internal set; }
    internal double Busca;

    public double AfastEsq(double s) => Esq?.Afast(s) ?? -Busca;
    public double AfastDir(double s) => Dir?.Afast(s) ?? Busca;
    public bool Cobre(double s) => s >= De && s <= Ate;
}

/// <summary>Area de pavimento fora das faixas: entrada de rua transversal (limpa-rodas), abertura de canteiro.</summary>
public sealed class AreaAParte
{
    public int Id { get; internal set; }
    public string Codigo { get; internal set; } = "";
    public Regiao Area { get; internal set; } = null!;
    public Tira Tira { get; internal set; } = null!;
    public double De { get; internal set; }
    public double Ate { get; internal set; }
    public double AfastMin { get; internal set; }
    public double AfastMax { get; internal set; }
    /// <summary>Ponto de referencia dentro da area (estaca/afastamento), usado para guardar a escolha do usuario.</summary>
    public EstAf Referencia { get; internal set; }
    /// <summary>Faixa vizinha sugerida para unir.</summary>
    public int FaixaVizinha { get; internal set; }
    /// <summary>Faixa a que a area esta unida (0 = isolada, com solucao propria).</summary>
    public int UnidaAFaixa { get; internal set; }
}

public sealed record Pendencia(string Tipo, double De, double Ate, double Afast, string Texto);

/// <summary>
/// Modelo geometrico do pavimento: area de pavimento do corredor, linhas longitudinais, faixas numeradas e areas a
/// parte. Responde "qual e a area da faixa N entre as estacas s1 e s2".
/// </summary>
public sealed class ModeloPavimento
{
    public EixoRef Eixo { get; private set; } = null!;
    public Regiao Pavimento { get; private set; } = null!;
    public List<Cadeia> Cadeias { get; } = new();
    public List<Tira> Tiras { get; } = new();
    public List<AreaAParte> Areas { get; } = new();
    public List<Pendencia> Pendencias { get; } = new();
    public OpcoesModelo Opcoes { get; private set; } = new();

    private double _ox, _oy;
    private Paths64? _corteExistente;
    private List<IReadOnlyList<Pt>> _existente = new();

    public IEnumerable<Tira> Faixas => Tiras.Where(t => t.EhFaixa);
    public List<int> NumerosDeFaixa => Faixas.Select(t => t.Numero).Distinct().OrderBy(n => n).ToList();

    // ------------------------------------------------------------------ montagem

    public static ModeloPavimento Montar(EntradaPavimento e, OpcoesModelo? opcoes = null)
    {
        var m = new ModeloPavimento { Opcoes = opcoes ?? new OpcoesModelo() };
        var op = m.Opcoes;
        m.Eixo = new EixoRef(e.Eixo);
        var p0 = m.Eixo.Ponto(m.Eixo.Inicio, 0);
        m._ox = Math.Round(p0.X); m._oy = Math.Round(p0.Y);
        m._existente = e.Existente;

        m.Pavimento = m.UnirQuads(e.Quads);

        var guias = CadeiaBuilder.Montar(m.Eixo, e.Guias, Cadeia.Guia, op.Guias);
        var divisas = CadeiaBuilder.Montar(m.Eixo, e.Divisas, Cadeia.Divisa, op.Divisas);
        m.Cadeias.AddRange(guias); m.Cadeias.AddRange(divisas);
        m.Cadeias.Sort((a, b) => a.AfastMedio().CompareTo(b.AfastMedio()));
        for (int i = 0; i < m.Cadeias.Count; i++) m.Cadeias[i].Id = i + 1;

        m.MontarTiras();
        m.Numerar(e.Numeros);
        m.MontarAreas(e.Unioes);
        m.ListarPendencias();
        return m;
    }

    private Point64 P64(Pt p) => new((long)Math.Round((p.X - _ox) * Regiao.Escala), (long)Math.Round((p.Y - _oy) * Regiao.Escala));
    private Regiao R(Paths64 c) => new(c, _ox, _oy);
    private Regiao Vazia() => R(new Paths64());

    private Regiao UnirQuads(List<IReadOnlyList<Pt>> quads)
    {
        var subj = new Paths64(quads.Count);
        foreach (var q in quads)
        {
            if (q == null || q.Count < 3) continue;
            var c = new Path64(q.Count);
            foreach (var p in q) c.Add(P64(p));
            double a = Clipper.Area(c);
            if (Math.Abs(a) < 1) continue;
            if (a < 0) c.Reverse();
            subj.Add(c);
        }
        if (subj.Count == 0) return Vazia();
        var uni = Clipper.Union(subj, FillRule.NonZero);
        // fecha as frestas entre secoes vizinhas e entre pista e esquina (medido na Waldyr: 2 a 24 cm) sem mudar o contorno
        double f = Opcoes.FechamentoFresta * Regiao.Escala;
        uni = Clipper.InflatePaths(uni, f, JoinType.Miter, EndType.Polygon);
        uni = Clipper.InflatePaths(uni, -f, JoinType.Miter, EndType.Polygon);
        uni = Clipper.SimplifyPaths(uni, 2);
        return R(uni);
    }

    private List<double> Estacas(double de, double ate, Cadeia? a, Cadeia? b)
    {
        var l = new List<double> { de };
        double passo = Opcoes.Passo;
        for (double s = Math.Ceiling(de / passo) * passo; s < ate; s += passo) if (s > de + 1e-6) l.Add(s);
        foreach (var c in new[] { a, b })
            if (c != null)
                foreach (var p in c.Pontos)
                    if (p.Estaca > de + 1e-6 && p.Estaca < ate - 1e-6) l.Add(p.Estaca);
        l.Add(ate);
        l.Sort();
        var r = new List<double>(l.Count);
        foreach (double s in l) if (r.Count == 0 || s - r[^1] > 1e-4) r.Add(s);
        return r;
    }

    /// <summary>Poligono entre dois afastamentos (funcoes da estaca), de uma estaca a outra.</summary>
    private Paths64 Banda(Func<double, double> esq, Func<double, double> dir, double de, double ate, Cadeia? a = null, Cadeia? b = null)
    {
        if (ate - de < 1e-4) return new Paths64();
        var est = Estacas(de, ate, a, b);
        var c = new Path64(est.Count * 2);
        foreach (double s in est) c.Add(P64(Eixo.Ponto(s, esq(s))));
        for (int i = est.Count - 1; i >= 0; i--) c.Add(P64(Eixo.Ponto(est[i], dir(est[i]))));
        if (Clipper.Area(c) < 0) c.Reverse();
        return new Paths64 { c };
    }

    private void MontarTiras()
    {
        var op = Opcoes;
        double ini = Eixo.Inicio, fim = Eixo.Fim;
        var cortes = new List<double> { ini, fim };
        foreach (var c in Cadeias) { cortes.Add(Math.Max(ini, c.Inicio)); cortes.Add(Math.Min(fim, c.Fim)); }
        cortes.Sort();
        var abertos = new Dictionary<(int, int), Tira>();
        for (int i = 0; i + 1 < cortes.Count; i++)
        {
            double a = cortes[i], b = cortes[i + 1];
            if (b - a < 0.01) continue;
            double meio = 0.5 * (a + b);
            var ativas = Cadeias.Where(c => c.Cobre(meio)).OrderBy(c => c.Afast(meio)).ToList();
            var novos = new Dictionary<(int, int), Tira>();
            for (int k = 0; k <= ativas.Count; k++)
            {
                var esq = k == 0 ? null : ativas[k - 1];
                var dir = k == ativas.Count ? null : ativas[k];
                var chave = (esq?.Id ?? -1, dir?.Id ?? -2);
                if (abertos.TryGetValue(chave, out var t) && Math.Abs(t.Ate - a) < 0.011) t.Ate = b;
                else { t = new Tira { Esq = esq, Dir = dir, De = a, Ate = b, Busca = op.LarguraBusca }; Tiras.Add(t); }
                novos[chave] = t;
            }
            abertos = novos;
        }
        int id = 0;
        foreach (var t in Tiras)
        {
            t.Id = ++id;
            var banda = Banda(t.AfastEsq, t.AfastDir, t.De, t.Ate, t.Esq, t.Dir);
            double areaBanda = Math.Abs(Clipper.Area(banda)) / (Regiao.Escala * Regiao.Escala);
            t.Area = R(Clipper.Intersect(banda, Pavimento.Caminhos, FillRule.NonZero));
            t.LarguraMedia = areaBanda / Math.Max(1e-6, t.Ate - t.De);
            t.Cobertura = areaBanda > 1e-6 ? t.Area.Area / areaBanda : 0;
            t.EhFaixa = t.Esq != null && t.Dir != null && t.Cobertura >= op.CoberturaFaixa && t.LarguraMedia >= op.LarguraMinFaixa;
        }
    }

    private void Numerar(List<AjusteFaixa> ajustes)
    {
        var faixas = Faixas.ToList();
        foreach (var t in faixas)
        {
            double s = 0.5 * (t.De + t.Ate);
            double o = 0.5 * (t.AfastEsq(s) + t.AfastDir(s));
            t.Numero = 1 + faixas.Count(u => u != t && u.Cobre(s) && 0.5 * (u.AfastEsq(s) + u.AfastDir(s)) < o);
        }
        foreach (var a in ajustes)
        {
            var t = FaixaEm(a.Estaca, a.Afast);
            if (t != null && a.Numero > 0) t.Numero = a.Numero;
        }
    }

    private void MontarAreas(List<AjusteArea> unioes)
    {
        var op = Opcoes;
        foreach (var t in Tiras.Where(t => !t.EhFaixa))
        {
            if (t.Area.Vazia) continue;
            foreach (var parte in t.Area.Partes())
            {
                double area = parte.Area;
                if (area < op.AreaMinParte) continue;
                if (2 * area / Math.Max(1e-6, parte.Perimetro()) < op.LarguraMinParte) continue;
                var a = new AreaAParte { Area = parte, Tira = t };
                double sMin = double.MaxValue, sMax = double.MinValue, oMin = double.MaxValue, oMax = double.MinValue;
                foreach (var anel in parte.Aneis())
                    foreach (var p in anel)
                    {
                        var ea = Eixo.Projetar(p);
                        sMin = Math.Min(sMin, ea.Estaca); sMax = Math.Max(sMax, ea.Estaca);
                        oMin = Math.Min(oMin, ea.Afast); oMax = Math.Max(oMax, ea.Afast);
                    }
                a.De = sMin; a.Ate = sMax; a.AfastMin = oMin; a.AfastMax = oMax;
                a.Referencia = Eixo.Projetar(parte.PontoInterno());
                double sm = 0.5 * (sMin + sMax);
                Tira? viz = null;
                if (t.Dir != null) viz = Faixas.FirstOrDefault(f => f.Esq == t.Dir && f.De <= sMax && f.Ate >= sMin);
                if (viz == null && t.Esq != null) viz = Faixas.FirstOrDefault(f => f.Dir == t.Esq && f.De <= sMax && f.Ate >= sMin);
                a.FaixaVizinha = viz?.Numero ?? 0;
                Areas.Add(a);
            }
        }
        Areas.Sort((x, y) => x.De != y.De ? x.De.CompareTo(y.De) : x.AfastMin.CompareTo(y.AfastMin));
        for (int i = 0; i < Areas.Count; i++) { Areas[i].Id = i + 1; Areas[i].Codigo = "A" + (i + 1); }
        foreach (var u in unioes)
        {
            var a = AreaEm(Eixo.Ponto(u.Estaca, u.Afast));
            if (a != null) a.UnidaAFaixa = Math.Max(0, u.Faixa);
        }
    }

    private void ListarPendencias()
    {
        foreach (var c in Cadeias)
            foreach (var v in c.Vaos)
            {
                double comp = v.Ate - v.De;
                if (comp <= Opcoes.ToleranciaVao) continue;
                string que = c.Tipo == Cadeia.Guia ? "Bordo" : "Divisa";
                Pendencias.Add(new Pendencia(c.Tipo, v.De, v.Ate, c.Afast(0.5 * (v.De + v.Ate)),
                    $"{que} sem linha por {comp:0.0} m: ligado seguindo o eixo."));
            }
        foreach (var t in Tiras)
            if (!t.EhFaixa && t.Esq != null && t.Dir != null && t.Cobertura >= Opcoes.CoberturaFaixa
                && t.LarguraMedia < Opcoes.LarguraMinFaixa && t.LarguraMedia > 0.05 && t.Ate - t.De > 5)
                Pendencias.Add(new Pendencia("estreita", t.De, t.Ate, 0.5 * (t.AfastEsq(t.De) + t.AfastDir(t.De)),
                    $"Tira de pavimento com {t.LarguraMedia:0.00} m entre duas linhas: estreita demais para ser faixa."));
        Pendencias.Sort((a, b) => a.De.CompareTo(b.De));
    }

    // ------------------------------------------------------------------ consultas

    public Tira? FaixaEm(double estaca, double afast)
        => Faixas.FirstOrDefault(t => t.Cobre(estaca) && afast >= t.AfastEsq(estaca) && afast <= t.AfastDir(estaca));

    public Tira? FaixaEm(Pt p)
    {
        var ea = Eixo.Projetar(p);
        return FaixaEm(ea.Estaca, ea.Afast);
    }

    public AreaAParte? AreaEm(Pt p) => Areas.FirstOrDefault(a => a.Area.Contem(p));

    private Paths64 Janela(double s1, double s2, double oMin, double oMax)
        => Banda(_ => oMin, _ => oMax, s1, s2);

    /// <summary>Area da faixa de numero dado entre duas estacas (com as areas a parte unidas a ela).</summary>
    public Regiao RegiaoFaixa(int numero, double s1, double s2, bool comAreasUnidas = true)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        s1 = Math.Max(s1, Eixo.Inicio); s2 = Math.Min(s2, Eixo.Fim);
        if (s2 - s1 < 1e-3) return Vazia();
        var soma = new Paths64(); double oMin = double.MaxValue, oMax = double.MinValue;
        foreach (var t in Faixas.Where(t => t.Numero == numero && t.De < s2 && t.Ate > s1))
        {
            soma.AddRange(t.Area.Caminhos);
            double a = Math.Max(s1, t.De), b = Math.Min(s2, t.Ate);
            foreach (double s in Estacas(a, b, t.Esq, t.Dir))
            {
                oMin = Math.Min(oMin, t.AfastEsq(s)); oMax = Math.Max(oMax, t.AfastDir(s));
            }
        }
        if (comAreasUnidas)
            foreach (var ar in Areas.Where(ar => ar.UnidaAFaixa == numero && ar.De < s2 && ar.Ate > s1))
            {
                soma.AddRange(ar.Area.Caminhos);
                oMin = Math.Min(oMin, ar.AfastMin); oMax = Math.Max(oMax, ar.AfastMax);
            }
        if (soma.Count == 0) return Vazia();
        var uni = Clipper.Union(soma, FillRule.NonZero);
        // as partes se tocam por uma aresta: fecha a fresta de 1 mm entre elas
        uni = Clipper.InflatePaths(uni, 2, JoinType.Miter, EndType.Polygon);
        uni = Clipper.InflatePaths(uni, -2, JoinType.Miter, EndType.Polygon);
        var jan = Janela(s1, s2, oMin - 0.5, oMax + 0.5);
        return R(Clipper.Intersect(uni, jan, FillRule.NonZero));
    }

    /// <summary>Area a parte inteira, ou so o pedaco entre duas estacas.</summary>
    public Regiao RegiaoArea(AreaAParte a, double? s1 = null, double? s2 = null)
    {
        if (s1 == null || s2 == null) return a.Area;
        double x = Math.Max(Math.Min(s1.Value, s2.Value), Eixo.Inicio), y = Math.Min(Math.Max(s1.Value, s2.Value), Eixo.Fim);
        if (y - x < 1e-3) return Vazia();
        var jan = Janela(x, y, a.AfastMin - 0.5, a.AfastMax + 0.5);
        return R(Clipper.Intersect(a.Area.Caminhos, jan, FillRule.NonZero));
    }

    /// <summary>
    /// Implantacao "so a fatia nova": o que sobra da regiao do lado de fora do bordo existente. O bordo existente
    /// corta a regiao em pedacos; saem os pedacos que encostam no lado de dentro da faixa (as sementes).
    /// </summary>
    public Regiao FatiaNova(Regiao regiao, IEnumerable<Pt> sementes)
    {
        if (regiao.Vazia) return regiao;
        _corteExistente ??= CorteExistente();
        if (_corteExistente.Count == 0) return Vazia();
        var resto = R(Clipper.Difference(regiao.Caminhos, _corteExistente, FillRule.NonZero));
        var sem = sementes.ToList();
        var fica = new Paths64();
        foreach (var parte in resto.Partes())
        {
            if (sem.Any(parte.Contem)) continue;
            if (2 * parte.Area / Math.Max(1e-6, parte.Perimetro()) < Opcoes.LarguraMinFatia) continue;
            fica.AddRange(parte.Caminhos);
        }
        return R(fica);
    }

    /// <summary>Fatia nova da faixa entre duas estacas (do bordo existente ate o bordo do pavimento).</summary>
    public Regiao FatiaNovaFaixa(int numero, double s1, double s2)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        var reg = RegiaoFaixa(numero, s1, s2);
        var sem = new List<Pt>();
        foreach (var t in Faixas.Where(t => t.Numero == numero && t.De < s2 && t.Ate > s1))
            sem.AddRange(Sementes(t, Math.Max(s1, t.De), Math.Min(s2, t.Ate), soDivisa: true));
        return FatiaNova(reg, sem);
    }

    /// <summary>Fatia nova de uma area a parte (isolada).</summary>
    public Regiao FatiaNovaArea(AreaAParte a, double? s1 = null, double? s2 = null)
    {
        var reg = RegiaoArea(a, s1, s2);
        double x = Math.Max(a.De, s1 ?? a.De), y = Math.Min(a.Ate, s2 ?? a.Ate);
        return FatiaNova(reg, Sementes(a.Tira, Math.Max(x, a.Tira.De), Math.Min(y, a.Tira.Ate), soDivisa: false));
    }

    // pontos 30 cm para dentro da tira, junto das linhas do "lado de dentro"
    private List<Pt> Sementes(Tira t, double de, double ate, bool soDivisa)
    {
        var r = new List<Pt>();
        if (ate - de < 1e-3) return r;
        bool esqOk = t.Esq != null && (!soDivisa || t.Esq.Tipo == Cadeia.Divisa);
        bool dirOk = t.Dir != null && (!soDivisa || t.Dir.Tipo == Cadeia.Divisa);
        int n = Math.Max(1, (int)Math.Ceiling((ate - de) / 2.0));
        for (int i = 0; i <= n; i++)
        {
            double s = de + (ate - de) * i / n;
            double e = t.AfastEsq(s), d = t.AfastDir(s);
            double folga = Math.Min(0.3, 0.25 * (d - e));
            if (esqOk) r.Add(Eixo.Ponto(s, e + folga));
            if (dirOk) r.Add(Eixo.Ponto(s, d - folga));
            if (!esqOk && !dirOk) r.Add(Eixo.Ponto(s, 0.5 * (e + d)));
        }
        return r;
    }

    private Paths64 CorteExistente()
    {
        var abertas = new Paths64();
        var pontas = new List<Point64>();
        foreach (var l in _existente)
        {
            if (l == null || l.Count < 2) continue;
            var c = new Path64(l.Count);
            foreach (var p in l) c.Add(P64(p));
            abertas.Add(c);
            pontas.Add(c[0]); pontas.Add(c[^1]);
        }
        // liga pontas de linhas diferentes a menos de 1 m (quebras do cadastro)
        long tol = (long)(Opcoes.ToleranciaVao * Regiao.Escala);
        for (int i = 0; i < pontas.Count; i++)
            for (int j = i + 1; j < pontas.Count; j++)
            {
                if (i / 2 == j / 2) continue;
                long dx = pontas[i].X - pontas[j].X, dy = pontas[i].Y - pontas[j].Y;
                if (Math.Abs(dx) > tol || Math.Abs(dy) > tol) continue;
                if ((double)dx * dx + (double)dy * dy > (double)tol * tol || (dx == 0 && dy == 0)) continue;
                abertas.Add(new Path64 { pontas[i], pontas[j] });
            }
        if (abertas.Count == 0) return new Paths64();
        return Clipper.InflatePaths(abertas, 3, JoinType.Square, EndType.Square);
    }

    /// <summary>Posicao do numero de cada faixa dentro de um intervalo de estacas (um rotulo por faixa a cada passo).</summary>
    public List<(Tira Faixa, Pt Posicao, double Estaca)> Rotulos(double sMin, double sMax, double passo)
    {
        var r = new List<(Tira, Pt, double)>();
        foreach (var t in Faixas)
        {
            double a = Math.Max(sMin, t.De), b = Math.Min(sMax, t.Ate);
            if (b - a < 0.5) continue;
            int n = Math.Max(1, (int)Math.Round((b - a) / Math.Max(1, passo)));
            for (int i = 0; i < n; i++)
            {
                double s = a + (b - a) * (i + 0.5) / n;
                r.Add((t, Eixo.Ponto(s, 0.5 * (t.AfastEsq(s) + t.AfastDir(s))), s));
            }
        }
        return r;
    }

    /// <summary>Contorno de uma faixa (tira) entre duas estacas, sem recorte pelo pavimento: para destaque rapido na tela.</summary>
    public List<Pt> ContornoTira(Tira t, double s1, double s2)
    {
        double a = Math.Max(Math.Min(s1, s2), t.De), b = Math.Min(Math.Max(s1, s2), t.Ate);
        var r = new List<Pt>();
        if (b - a < 1e-3) return r;
        var est = Estacas(a, b, t.Esq, t.Dir);
        foreach (double s in est) r.Add(Eixo.Ponto(s, t.AfastEsq(s)));
        for (int i = est.Count - 1; i >= 0; i--) r.Add(Eixo.Ponto(est[i], t.AfastDir(est[i])));
        return r;
    }
}
