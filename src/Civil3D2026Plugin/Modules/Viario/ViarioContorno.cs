using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Meio-fio com pontos arrastados (alargamento por pontos), sem dependencia do AutoCAD.
//
// A face do meio-fio e a linha de referencia: vai de ponto a ponto (reta, ou a curva
// do eixo quando a largura nao muda) e cada ponto e concordado com o raio dele. As
// outras linhas sao paralelas da face, entao sarjeta, meio-fio e calcada ficam com a
// largura certa tambem nos trechos inclinados. Fora do alargamento nada muda.
// =============================================================================

/// <summary>Ponto do alargamento na rede: estaca do eixo, largura a mais, raio pedido e o que coube, e o lugar na planta.</summary>
internal sealed record PontoContorno(double S, double Largura, double Raio, double RaioUsado, V2 P);

/// <summary>Alargamento por pontos como saiu na rede.</summary>
internal sealed class ContornoInfo
{
    public string AxisKey { get; init; } = "";

    /// <summary>+1 = esquerda do eixo, -1 = direita.</summary>
    public int Side { get; init; }

    public AxisEvent Evento { get; init; } = null!;

    /// <summary>Estaca de onde os pontos do elemento sao medidos.</summary>
    public double Ancora { get; init; }

    public IReadOnlyList<PontoContorno> Pontos { get; init; } = Array.Empty<PontoContorno>();
}

/// <summary>Um lado de um eixo com alargamentos por pontos.</summary>
internal sealed class ViarioContorno
{
    /// <summary>Ponto da quebrada, em estacas do eixo prolongado.</summary>
    internal readonly record struct Vertice(double S, double Largura, double Raio);

    private sealed record Grupo(double De, double Ate);

    // Eixo prolongado, com a emenda (se ele e fechado) longe dos alargamentos.
    private readonly GPath _eixo;
    private readonly double _inicio;
    private readonly double _giro;
    private readonly int _lado;
    private readonly List<Grupo> _grupos = new();
    private readonly Dictionary<double, double> _raios = new();
    private GPath _face = null!;

    private ViarioContorno(GPath eixo, double inicio, double giro, int lado)
    {
        _eixo = eixo;
        _inicio = inicio;
        _giro = giro;
        _lado = lado;
    }

    /// <summary>Raio que coube no ponto desta estaca do eixo (0 = canto vivo).</summary>
    public double RaioEm(double s) => _raios.TryGetValue(Chave(Aqui(s)), out double r) ? r : 0.0;

    private static double Chave(double s) => Math.Round(s, 4);

    /// <summary>Estaca do eixo na contagem daqui, e a volta.</summary>
    private double Aqui(double s) => _giro == 0 ? s + _inicio : _eixo.Wrap(s - _giro);

    private double DoEixo(double u) => _giro == 0 ? u - _inicio : _eixo.Wrap(u + _giro);

    /// <param name="eixo">Eixo prolongado nas pontas que chegam em intersecao.</param>
    /// <param name="inicio">Quanto ele foi prolongado no comeco.</param>
    /// <param name="paralela">A face sem estes alargamentos (com os outros elementos).</param>
    /// <param name="recuo">Distancia da face ao eixo na estaca do eixo prolongado, sem estes alargamentos.</param>
    /// <param name="quebras">Estacas em que o recuo muda de lei.</param>
    /// <returns>Nulo quando nenhum ponto alarga.</returns>
    public static ViarioContorno? Montar(GPath eixo, double inicio, int lado, GPath paralela, Func<double, double> recuo, IEnumerable<double> quebras,
        IEnumerable<IReadOnlyList<Vertice>> alargamentos)
    {
        double fim = eixo.Length, giro = 0;
        List<List<Vertice>> pedidos = alargamentos.Select(Arrumar).Where(p => p.Count > 1 && p.Any(v => v.Largura >= 1e-6)).ToList();
        if (pedidos.Count > 0 && eixo.Closed && !paralela.IsEmpty)
        {
            // Conta de um lugar sem alargamento: nenhum fica partido na emenda do eixo.
            giro = MeioDoVao(pedidos.Select(p => (eixo.Wrap(p[0].S), p[^1].S - p[0].S)), fim);
            (GPath original, Func<double, double> doOriginal, double g) = (eixo, recuo, giro);
            paralela = Girar(paralela, paralela.Project(original.PointAt(g) + (original.TangentAt(g).Left * (lado * recuo(g)))).S);
            eixo = Girar(original, g);
            recuo = u => doOriginal(original.Wrap(u + g));
            quebras = quebras.Select(q => original.Wrap(q - g));
            pedidos = pedidos.Select(p =>
            {
                double muda = original.Wrap(p[0].S - g) - p[0].S;
                return p.Select(v => v with { S = v.S + muda }).ToList();
            }).ToList();
        }

        // Alargamentos dando a volta inteira: o que passa da emenda aparece nas duas pontas.
        List<IReadOnlyList<Vertice>> todos = new();
        foreach (List<Vertice> pontos in pedidos)
        {
            foreach (double volta in eixo.Closed ? new[] { -fim, 0.0 } : new[] { 0.0 })
            {
                if (pontos[^1].S + volta > 0.01 && pontos[0].S + volta < fim - 0.01)
                    todos.Add(pontos.Select(v => v with { S = v.S + volta }).ToList());
            }
        }

        if (todos.Count == 0 || paralela.IsEmpty)
            return null;

        ViarioContorno c = new(eixo, inicio, giro, lado);
        List<double> cortes = quebras.Where(q => q > 0 && q < fim).ToList();
        List<Seg> face = new();
        double feito = 0;
        foreach (List<IReadOnlyList<Vertice>> grupo in Agrupar(todos))
        {
            double de = Math.Max(0.0, grupo.Min(a => a[0].S)), ate = Math.Min(fim, grupo.Max(a => a[^1].S));
            double pa = de <= 0 ? 0 : paralela.Project(c.Ponto(de, recuo(de))).S, pb = ate >= fim ? paralela.Length : paralela.Project(c.Ponto(ate, recuo(ate))).S;
            List<Seg> antes = pa > feito ? paralela.Sub(feito, pa).Segs.ToList() : new();
            List<Seg> depois = pb < paralela.Length ? paralela.Sub(pb, paralela.Length).Segs.ToList() : new();
            c.Alargar(face, antes, depois, grupo, de, ate, recuo, cortes);
            feito = pb;

            // O resto da paralela volta inteiro para o proximo grupo; so o comeco dela pode ter sido aparado.
            if (depois.Count > 0)
                feito = paralela.Project(depois[0].A).S;
        }

        if (feito < paralela.Length - 1e-9)
            Emendar(face, paralela.Sub(feito, paralela.Length).Segs);

        // Nos tapers dos outros elementos deste lado as linhas tambem sao paralelas da face.
        if (cortes.Count > 1)
            c._grupos.Add(new Grupo(cortes.Min(), cortes.Max()));
        c._face = new GPath(face);
        return c;
    }

    /// <summary>Caminho fechado comecando em outro ponto dele.</summary>
    private static GPath Girar(GPath linha, double s) => s <= 1e-9 || s >= linha.Length - 1e-9 ? linha : new GPath(linha.Sub(s, linha.Length).Segs.Concat(linha.Sub(0, s).Segs));

    /// <summary>Meio do maior trecho livre de um eixo fechado.</summary>
    private static double MeioDoVao(IEnumerable<(double De, double Comprimento)> ocupados, double volta)
    {
        List<(double De, double Comprimento)> lista = ocupados.OrderBy(o => o.De).ToList();
        lista.Add((lista[0].De + volta, 0));
        double ate = lista[0].De, melhor = 0, meio = lista[0].De;
        foreach ((double de, double comprimento) in lista)
        {
            if (de - ate > melhor)
                (melhor, meio) = (de - ate, (de + ate) / 2.0);
            ate = Math.Max(ate, de + comprimento);
        }

        meio %= volta;
        return meio < 1e-6 ? volta / 1e6 : meio;
    }

    /// <summary>Em ordem, sem dois pontos na mesma estaca e com largura 0 nas pontas.</summary>
    private static List<Vertice> Arrumar(IReadOnlyList<Vertice> pontos)
    {
        List<Vertice> r = new();
        foreach (Vertice v in pontos.OrderBy(p => p.S))
        {
            if (r.Count > 0 && v.S - r[^1].S < 0.01)
            {
                if (v.Largura > r[^1].Largura)
                    r[^1] = v;
                continue;
            }

            r.Add(v with { Largura = Math.Max(v.Largura, 0.0) });
        }

        if (r.Count > 0 && r[0].Largura > 0)
            r.Insert(0, new Vertice(r[0].S - 0.01, 0, 0));
        if (r.Count > 0 && r[^1].Largura > 0)
            r.Add(new Vertice(r[^1].S + 0.01, 0, 0));
        return r;
    }

    /// <summary>Junta os alargamentos que se tocam, ou tao perto que as concordancias se tocariam; em ordem ao longo do eixo.</summary>
    private static List<List<IReadOnlyList<Vertice>>> Agrupar(List<IReadOnlyList<Vertice>> todos)
    {
        List<List<IReadOnlyList<Vertice>>> grupos = new();
        double ate = double.MinValue;
        foreach (IReadOnlyList<Vertice> a in todos.OrderBy(a => a[0].S))
        {
            if (grupos.Count == 0 || a[0].S > ate + (2.0 * todos.Max(x => x.Max(v => v.Raio))) + 0.5)
                grupos.Add(new List<IReadOnlyList<Vertice>>());
            grupos[^1].Add(a);
            ate = Math.Max(ate, a[^1].S);
        }

        return grupos;
    }

    private static double Largura(IReadOnlyList<Vertice> a, double s)
    {
        if (s <= a[0].S || s >= a[^1].S)
            return s == a[0].S ? a[0].Largura : s == a[^1].S ? a[^1].Largura : 0.0;
        int i = 1;
        while (a[i].S < s)
            i++;
        double t = (s - a[i - 1].S) / (a[i].S - a[i - 1].S);
        return a[i - 1].Largura + ((a[i].Largura - a[i - 1].Largura) * t);
    }

    private V2 Ponto(double s, double afastamento) => _eixo.PointAt(s) + (_eixo.TangentAt(s).Left * (_lado * afastamento));

    /// <summary>Estaca de um ponto que se sabe estar por perto de outra (o eixo pode passar de novo ao lado).</summary>
    private double EstacaPerto(V2 p, double s)
    {
        double de = Math.Max(s - 30.0, 0.0);
        return de + _eixo.Sub(de, Math.Min(s + 30.0, _eixo.Length)).Project(p).S;
    }

    // ------------------------------------------------------------------
    // Um alargamento
    // ------------------------------------------------------------------

    /// <summary>Poe na face o que vem antes, o alargamento e devolve em depois o que sobra da paralela.</summary>
    private void Alargar(List<Seg> face, List<Seg> antes, List<Seg> depois, List<IReadOnlyList<Vertice>> grupo, double de, double ate,
        Func<double, double> recuo, List<double> quebras)
    {
        double W(double s) => grupo.Max(a => Largura(a, s));

        // Pontos de quem manda em cada estaca e onde um alargamento passa a frente do outro.
        List<Vertice> pontos = grupo.SelectMany(a => a).Where(v => v.S >= de && v.S <= ate && v.Largura >= W(v.S) - 1e-9).ToList();
        for (int i = 0; i < grupo.Count; i++)
        {
            for (int j = i + 1; j < grupo.Count; j++)
            {
                List<double> s = grupo[i].Concat(grupo[j]).Select(v => v.S).Where(v => v >= de && v <= ate).Distinct().OrderBy(v => v).ToList();
                for (int k = 1; k < s.Count; k++)
                {
                    double d0 = Largura(grupo[i], s[k - 1] + 1e-9) - Largura(grupo[j], s[k - 1] + 1e-9), d1 = Largura(grupo[i], s[k] - 1e-9) - Largura(grupo[j], s[k] - 1e-9);
                    if (d0 * d1 >= -1e-12)
                        continue;
                    double x = s[k - 1] + ((s[k] - s[k - 1]) * d0 / (d0 - d1));
                    pontos.Add(new Vertice(x, W(x), Math.Min(grupo[i].Max(v => v.Raio), grupo[j].Max(v => v.Raio))));
                }
            }
        }

        pontos = pontos.GroupBy(v => Chave(v.S)).Select(g => g.MaxBy(v => v.Raio)).OrderBy(v => v.S).ToList();
        List<double> estacas = pontos.Select(v => v.S).Concat(quebras.Where(q => q > de && q < ate)).Append(de).Append(ate)
            .OrderBy(s => s).Aggregate(new List<double>(), (l, s) =>
            {
                if (l.Count == 0 || s - l[^1] > 1e-6)
                    l.Add(s);
                return l;
            });

        // Uma perna entre cada dois pontos.
        List<List<Seg>> pernas = new() { antes };
        List<Vertice> cantos = new();
        for (int i = 0; i < estacas.Count; i++)
        {
            Vertice? canto = pontos.Where(v => Math.Abs(v.S - estacas[i]) <= 1e-6).Select(v => (Vertice?)v).FirstOrDefault();
            if (i == 0 || canto is not null || i == estacas.Count - 1)
            {
                cantos.Add(canto ?? new Vertice(estacas[i], 0, 0));
                pernas.Add(i == estacas.Count - 1 ? depois : new List<Seg>());
            }

            if (i + 1 < estacas.Count)
                Perna(pernas[^1], estacas[i], estacas[i + 1], s => recuo(s) + W(s));
        }

        double[] raios = Caber(pernas, cantos.Select(v => v.Raio).ToArray());
        double primeira = de, ultima = ate;
        for (int i = 0; i < cantos.Count; i++)
        {
            (double raio, Seg? arco) = Concordar(pernas[i], pernas[i + 1], raios[i]);
            _raios[Chave(cantos[i].S)] = raio;
            if (arco is not null)
            {
                // O arco abre a perna seguinte; a proxima concordancia so mexe no fim dela.
                if (i == 0 && pernas[0].Count > 0)
                    primeira = Math.Min(primeira, EstacaPerto(arco.A, cantos[0].S));
                if (i == cantos.Count - 1 && pernas[^1].Count > 0)
                    ultima = Math.Max(ultima, EstacaPerto(arco.B, cantos[^1].S));
            }

            Emendar(face, pernas[i]);
            if (arco is not null)
                Emendar(face, new[] { arco });
        }

        _grupos.Add(new Grupo(Math.Max(primeira - 0.05, 0.0), Math.Min(ultima + 0.05, _eixo.Length)));
    }

    /// <summary>A linha entre duas estacas em que a largura muda de um jeito so.</summary>
    private void Perna(List<Seg> perna, double s0, double s1, Func<double, double> afastamento)
    {
        double cum = 0;
        foreach (Seg eixo in _eixo.Segs)
        {
            double a = Math.Max(s0, cum), b = Math.Min(s1, cum + eixo.Length), comeco = cum;
            cum += eixo.Length;
            if (b - a < 1e-7)
                continue;
            double T(double s) => (s - comeco) / eixo.Length;
            double O(double s) => _lado * afastamento(Math.Clamp(s, a + 1e-8, b - 1e-8));
            V2 P(double s) => eixo.PointAt(T(s)) + (eixo.TangentAt(T(s)).Left * O(s));

            double o0 = O(a), o1 = O(b), quarto = O(a + ((b - a) / 4)), meio = O((a + b) / 2);
            List<Seg> novos = new();
            if (Math.Abs(o0 - o1) < 1e-7 && Math.Abs(o0 - meio) < 1e-7 && Math.Abs(o0 - quarto) < 1e-7)
            {
                if (eixo.Sub(T(a), T(b)).Offset(meio) is Seg paralelo)
                    novos.Add(paralelo);
            }
            else if (Math.Abs(meio - ((o0 + o1) / 2)) < 1e-7 && Math.Abs(quarto - ((3 * o0) + o1) / 4) < 1e-7)
            {
                // Largura variando por igual: reta na reta; na curva, arcos pelos pontos dela.
                int n = eixo.IsArc ? Math.Max(1, (int)Math.Ceiling(Math.Abs(eixo.Sweep) * (b - a) / eixo.Length / (Math.PI / 12))) : 1;
                for (int i = 0; i < n; i++)
                {
                    double u = a + ((b - a) * i / n), v = a + ((b - a) * (i + 1) / n);
                    novos.Add(eixo.IsArc ? Arco(P(u), P((u + v) / 2), P(v)) : Seg.Line(P(u), P(v)));
                }
            }
            else
            {
                int n = Math.Clamp((int)Math.Ceiling((b - a) / 0.5), 4, 400);
                List<V2> pts = ViarioEngine.Simplify(Enumerable.Range(0, n + 1).Select(i => P(a + ((b - a) * i / n))).ToList());
                for (int i = 1; i < pts.Count; i++)
                    novos.Add(Seg.Line(pts[i - 1], pts[i]));
            }

            foreach (Seg novo in novos.Where(x => x.Length > 1e-9))
            {
                if (perna.Count == 0 || V2.Dist(perna[^1].B, novo.A) < 1e-7)
                {
                    perna.Add(novo);
                    continue;
                }

                // Vertice sem curva no eixo: as duas linhas se encontram no canto.
                (Seg antes, Seg? reta, Seg depois) = GPath.Join(perna[^1], novo, eixo.A, Math.Max(Math.Abs(o0) * 10.0, 1.0));
                perna[^1] = antes;
                if (reta is not null)
                    perna.Add(reta);
                perna.Add(depois);
            }
        }
    }

    /// <summary>Arco por tres pontos (reta, se estao alinhados).</summary>
    private static Seg Arco(V2 a, V2 m, V2 b)
    {
        V2 u = a - m, v = b - m;
        double cruz = V2.Cross(u, v), sweep = Math.PI - Math.Atan2(Math.Abs(cruz), V2.Dot(u, v));
        return sweep < 1e-6 ? Seg.Line(a, b) : new Seg(a, b, (cruz < 0 ? 1.0 : -1.0) * Math.Tan(sweep / 2.0));
    }

    // ------------------------------------------------------------------
    // Concordancias
    // ------------------------------------------------------------------

    private static double Virada(List<Seg> antes, List<Seg> depois)
    {
        if (antes.Count == 0 || depois.Count == 0)
            return 0.0;
        V2 a = antes[^1].TangentAt(1.0), b = depois[0].TangentAt(0.0);
        return Math.Atan2(V2.Cross(a, b), V2.Dot(a, b));
    }

    /// <summary>Raios que cabem lado a lado: duas concordancias seguidas dividem a perna entre elas.</summary>
    private static double[] Caber(List<List<Seg>> pernas, double[] raios)
    {
        double[] tangente = raios.Select((r, i) => r * Math.Tan(Math.Min(Math.Abs(Virada(pernas[i], pernas[i + 1])), 3.0) / 2.0)).ToArray();
        for (int i = 0; i + 1 < raios.Length; i++)
        {
            double livre = pernas[i + 1].Sum(s => s.Length) * 0.98, precisa = tangente[i] + tangente[i + 1];
            if (precisa <= livre || precisa < 1e-9)
                continue;
            foreach (int k in new[] { i, i + 1 })
            {
                raios[k] *= livre / precisa;
                tangente[k] *= livre / precisa;
            }
        }

        return raios;
    }

    /// <summary>Concorda o fim de uma perna com o comeco da outra e apara as duas. Raio que nao cabe e reduzido.</summary>
    private static (double Raio, Seg? Arco) Concordar(List<Seg> antes, List<Seg> depois, double raio)
    {
        double virada = Virada(antes, depois);
        if (raio < 0.05 || Math.Abs(virada) < 0.003)
            return (0.0, null);

        double alcance = (raio * Math.Tan(Math.Min(Math.Abs(virada), 3.0) / 2.0)) + raio + 5.0;
        int na = 0, nb = 0;
        for (double l = 0; na < antes.Count && l < alcance; na++)
            l += antes[^(na + 1)].Length;
        for (double l = 0; nb < depois.Count && l < alcance; nb++)
            l += depois[nb].Length;
        GPath a = new(antes.Skip(antes.Count - na)), b = new(depois.Take(nb));
        V2 canto = b.Start;
        int lado = Math.Sign(virada);
        for (double r = raio; r > 0.05; r *= 0.9)
        {
            GPath oa = a.Offset(lado * r), ob = b.Offset(lado * r);
            if (oa.IsEmpty || ob.IsEmpty)
                continue;
            foreach (V2 c in oa.Intersections(ob).Select(x => x.P).OrderBy(p => V2.Dist(p, canto)))
            {
                (double sa, V2 pa, double da) = a.Project(c);
                (double sb, V2 pb, double db) = b.Project(c);
                if (Math.Abs(da - r) > 1e-3 || Math.Abs(db - r) > 1e-3 || sa < 1e-6 || sb > b.Length - 1e-6)
                    continue;
                double sweep = Math.Atan2(V2.Cross(pa - c, pb - c), V2.Dot(pa - c, pb - c));
                if (Math.Sign(sweep) != lado)
                    continue;
                antes.RemoveRange(antes.Count - na, na);
                antes.AddRange(a.Sub(0, sa).Segs);
                depois.RemoveRange(0, nb);
                depois.InsertRange(0, b.Sub(sb, b.Length).Segs);
                return (r, new Seg(pa, pb, Math.Tan(sweep / 4.0)));
            }
        }

        return (0.0, null);
    }

    private static void Emendar(List<Seg> linha, IEnumerable<Seg> mais)
    {
        foreach (Seg s in mais)
        {
            if (linha.Count > 0 && V2.Dist(linha[^1].B, s.A) > 1e-7)
                linha.Add(Seg.Line(linha[^1].B, s.A));
            linha.Add(s);
        }
    }

    // ------------------------------------------------------------------
    // As outras linhas da secao
    // ------------------------------------------------------------------

    /// <summary>
    /// Paralela da face, para a esquerda do eixo quando d e positivo. Num canto apertado a paralela de fora passa por cima
    /// de si mesma: o laco sai.
    /// </summary>
    public (GPath Linha, Func<double, double> Afastamento) Paralela(double d, Func<double, double> fora)
    {
        GPath linha = Math.Abs(d) < 1e-9 ? _face : NasPontas(SemLacos(_face.Offset(d), Math.Abs(d), fora), Math.Abs(d));
        Func<double, double> afastamento = Afastamento(linha, Math.Abs(d), fora);
        if (_giro == 0)
            return (linha, afastamento);

        // De volta ao comeco do eixo.
        double zero = Aqui(0);
        return (Girar(linha, linha.Project(_eixo.PointAt(zero) + (_eixo.TangentAt(zero).Left * afastamento(0))).S), afastamento);
    }

    private GPath SemLacos(GPath linha, double folga, Func<double, double> fora)
    {
        List<Seg> segs = linha.Segs.ToList();
        for (int k = _grupos.Count - 1; k >= 0; k--)
        {
            (double l0, double l1) = Alcance(linha, _grupos[k], folga, fora);
            int i0 = linha.Locate(l0).Index, i1 = linha.Locate(l1).Index;
            List<Seg> limpo = SemLacos(segs.GetRange(i0, i1 - i0 + 1));
            segs.RemoveRange(i0, i1 - i0 + 1);
            segs.InsertRange(i0, limpo);
        }

        return new GPath(segs);
    }

    private static List<Seg> SemLacos(List<Seg> linha)
    {
        List<Seg> r = new();
        for (int i = 0; i < linha.Count; i++)
        {
            Seg s = linha[i];
            for (int j = linha.Count - 1; j > i + 1; j--)
            {
                if (!s.Bounds().Inflate(1e-6).Intersects(linha[j].Bounds()))
                    continue;
                (double T1, double T2, V2 P)? volta = Seg.Intersect(s, linha[j]).Where(x => x.T1 > 1e-9 && x.T2 < 1 - 1e-9)
                    .OrderBy(x => x.T1).Select(x => ((double, double, V2)?)x).FirstOrDefault();
                if (volta is not (double t1, double t2, _))
                    continue;
                s = s.Sub(0, t1);
                linha[j] = linha[j].Sub(t2, 1);
                i = j - 1;
                break;
            }

            r.Add(s);
        }

        return r;
    }

    /// <summary>A paralela de um trecho inclinado nao acaba no fim da via: leva a linha ate a perpendicular dele.</summary>
    private GPath NasPontas(GPath linha, double folga)
    {
        if (_eixo.Closed)
            return linha;
        if (_grupos.Any(g => g.De <= folga))
            linha = new GPath(ComecarEm(linha.Segs, _eixo.Start, _eixo.TangentAt(0), (3.0 * folga) + 2.0));
        if (_grupos.Any(g => g.Ate >= _eixo.Length - folga))
            linha = new GPath(ComecarEm(linha.Reverse().Segs, _eixo.End, _eixo.TangentAt(_eixo.Length) * -1.0, (3.0 * folga) + 2.0)).Reverse();
        return linha;
    }

    /// <summary>
    /// Apara ou prolonga o comeco da linha ate a perpendicular a t que passa por p. Uma perna curta na ponta tem a paralela
    /// ao contrario: vale onde a linha entra de vez.
    /// </summary>
    private static IEnumerable<Seg> ComecarEm(IReadOnlyList<Seg> linha, V2 p, V2 t, double alcance)
    {
        double Dentro(V2 q) => V2.Dot(q - p, t);
        int corte = -1;
        double andado = 0;
        for (int i = 0; i < linha.Count && andado < alcance; andado += linha[i++].Length)
        {
            if (Dentro(linha[i].A) < -1e-9 && Dentro(linha[i].B) > 0)
                corte = i;
        }

        if (corte >= 0)
        {
            double a = 0, b = 1;
            for (int k = 0; k < 50; k++)
            {
                double m = (a + b) / 2.0;
                if (Dentro(linha[corte].PointAt(m)) < 0)
                    a = m;
                else
                    b = m;
            }

            return linha.Skip(corte + 1).Prepend(linha[corte].Sub(b, 1));
        }

        double falta = Dentro(linha[0].A), rumo = V2.Dot(linha[0].TangentAt(0), t);
        return falta < 1e-9 || rumo < 0.05 ? linha : linha.Prepend(Seg.Line(linha[0].A - (linha[0].TangentAt(0) * (falta / rumo)), linha[0].A));
    }

    /// <summary>Trecho da linha (nas medidas dela) que um grupo de alargamentos mexe, com folga.</summary>
    private (double De, double Ate) Alcance(GPath linha, Grupo g, double folga, Func<double, double> fora)
    {
        double de = g.De - folga, ate = g.Ate + folga;
        V2 Em(double u) => _eixo.PointAt(u) + (_eixo.TangentAt(u).Left * fora(DoEixo(u)));
        return (de <= 0 ? 0 : linha.Project(Em(de)).S, ate >= _eixo.Length ? linha.Length : linha.Project(Em(ate)).S);
    }

    /// <summary>
    /// Distancia com sinal da linha ao eixo, medida na perpendicular dele em cada estaca. Longe dos alargamentos vale a
    /// conta de sempre.
    /// </summary>
    private Func<double, double> Afastamento(GPath linha, double folga, Func<double, double> fora)
    {
        List<(double De, double Ate, List<Seg> Segs, double[] Estacas)> trechos = new();
        foreach (Grupo g in _grupos)
        {
            double inicio = Math.Max(g.De - folga, 0.0), fim = Math.Min(g.Ate + folga, _eixo.Length);
            double de = Math.Max(inicio - 5.0, 0.0), ate = Math.Min(fim + 5.0, _eixo.Length);
            GPath eixo = _eixo.Sub(de, ate);
            (double l0, double l1) = Alcance(linha, g, folga, fora);
            List<Seg> segs = linha.Sub(l0, l1).Segs.ToList();
            double[] estacas = new double[segs.Count];
            double ultima = inicio;
            for (int i = 0; i < segs.Count; i++)
                estacas[i] = ultima = i == 0 ? inicio : Math.Max(ultima, de + eixo.Project(segs[i].A).S);
            if (segs.Count > 0)
                trechos.Add((inicio, fim, segs, estacas));
        }

        return s =>
        {
            double u = Aqui(s);
            foreach ((double de, double ate, List<Seg> segs, double[] estacas) in trechos)
            {
                if (u < de || u > ate)
                    continue;
                V2 p = _eixo.PointAt(u), n = _eixo.TangentAt(u).Left;
                int i = Array.BinarySearch(estacas, u);
                i = Math.Max(i < 0 ? ~i - 1 : i, 0);
                double? melhor = null;
                double erro = double.MaxValue;
                foreach (int k in new[] { i, i - 1, i + 1 })
                {
                    if (k < 0 || k >= segs.Count || Cruza(segs[k], p, n) is not (double x, double sobra) || sobra >= erro - 1e-9)
                        continue;
                    (melhor, erro) = (x, sobra);
                }

                return melhor ?? fora(s);
            }

            return fora(s);
        };
    }

    /// <summary>Onde a perpendicular do eixo (de p, na direcao n) corta o trecho; sobra = quanto passa das pontas dele (m).</summary>
    private (double X, double Sobra)? Cruza(Seg seg, V2 p, V2 n)
    {
        double Sobra(double t) => (t < 0 ? -t : t > 1 ? t - 1 : 0) * seg.Length;
        if (!seg.IsArc)
        {
            V2 d = seg.B - seg.A;
            double cruz = V2.Cross(d, n);
            if (Math.Abs(cruz) < 1e-9 * seg.Length)
                return null;
            double t = V2.Cross(p - seg.A, n) / cruz;
            return (V2.Dot(seg.PointAt(t) - p, n), Sobra(t));
        }

        V2 q = p - seg.Center;
        double b = V2.Dot(n, q), delta = (b * b) - V2.Dot(q, q) + (seg.Radius * seg.Radius);
        if (delta < 0)
            return null;
        (double X, double Sobra)? melhor = null;
        foreach (double x in new[] { -b - Math.Sqrt(delta), -b + Math.Sqrt(delta) })
        {
            double sobra = Sobra(seg.ParamOf(p + (n * x)));
            if (x * _lado > 0 && (melhor is null || sobra < melhor.Value.Sobra))
                melhor = (x, sobra);
        }

        return melhor;
    }
}
