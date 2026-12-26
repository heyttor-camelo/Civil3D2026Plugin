using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Pontos, breaklines e contornos da Surface da rede, conferidos com uma TIN montada so com eles.</summary>
public class SuperficieTests
{
    private readonly ITestOutputHelper _out;

    public SuperficieTests(ITestOutputHelper output) => _out = output;

    private static readonly RoadSection Local = new()
    {
        Id = "L", Name = "Local", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static readonly RoadSection Coletora = new()
    {
        Id = "C", Name = "Coletora", Tipo = "Coletora", Pista = 10.0, Faixas = 2, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 3.0, Raio = 8.0
    };

    private static readonly RoadSection Arterial = new()
    {
        Id = "A", Name = "Arterial", Tipo = "Arterial", Pista = 14.0, Canteiro = 3.0, Faixas = 4, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 3.5, Raio = 10.0
    };

    private static AxisInput Reta(string key, double x0, double y0, double x1, double y1, RoadSection section) =>
        new(key, new GPath(new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }), section);

    private static AxisInput Circulo(string key, double cx, double cy, double r, RoadSection section)
    {
        double b = Math.Tan(Math.PI / 8.0);
        V2 e = new(cx + r, cy), n = new(cx, cy + r), w = new(cx - r, cy), s = new(cx, cy - r);
        return new AxisInput(key, new GPath(new[] { new Seg(e, n, b), new Seg(n, w, b), new Seg(w, s, b), new Seg(s, e, b) }), section);
    }

    private static double Ladeira(V2 p) => 180.0 + (0.03 * p.X) + (0.04 * p.Y);

    private static (ViarioMalha Malha, SuperficieDaRede S) Montar(List<AxisInput> eixos, RelevoOpcoes? op = null, bool plano = false)
    {
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        Dictionary<string, Greide>? greides = plano ? null
            : eixos.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => Ladeira(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!);
        ViarioMalha malha = ViarioMalha.Montar(ViarioRelevo.Calcular(rede, greides, op ?? new RelevoOpcoes()))!;
        return (malha, SuperficieDaRede.De(malha));
    }

    /// <summary>
    /// Do mesmo jeito que o Civil: so os pontos e as breaklines entram, e os contornos decidem o que aparece. Outer e
    /// Show so valem para o triangulo que nao e cortado por eles, e Hide tambem so tira o que fica inteiro dentro.
    /// </summary>
    private sealed class Tin
    {
        private readonly SuperficieDaRede _s;
        private readonly double[] _z;
        private readonly int[] _de;
        public readonly Triangulacao T;
        public readonly bool[] Visivel;
        public int Cruzadas, Soldados, Cortados;
        public double Area;

        public Tin(SuperficieDaRede s)
        {
            _s = s;
            Box2 caixa = Box2.Empty;
            foreach ((V2 p, _) in s.Pontos)
                caixa = caixa.Add(p);
            T = new Triangulacao(caixa.Inflate(30.0)) { Cruzou = (_, _, _, _, _) => Cruzadas++ };
            _de = new int[s.Pontos.Count];
            for (int i = 0; i < _de.Length; i++)
            {
                _de[i] = T.Vertice(s.Pontos[i].P, out bool novo);
                if (!novo)
                    Soldados++;
            }

            T.Inserir();
            for (int i = 0; i < s.Breaklines.Count; i++)
                T.Linha(_de[s.Breaklines[i].A], _de[s.Breaklines[i].B], i);
            _z = new double[T.Vertices];
            for (int i = 0; i < _de.Length; i++)
                _z[_de[i]] = s.Pontos[i].Z;

            // Lados dos contornos numa grade, para achar os que passam por perto de cada triangulo.
            const double lado = 5.0;
            Dictionary<(int, int), List<(V2 A, V2 B, int Contorno)>> grade = new();
            for (int qual = 0; qual < s.Contornos.Count; qual++)
            {
                ContornoDaRede c = s.Contornos[qual];
                for (int i = 0; i < c.Pontos.Count; i++)
                {
                    V2 a = c.Pontos[i], b = c.Pontos[(i + 1) % c.Pontos.Count];
                    int n = Math.Max(1, (int)Math.Ceiling(V2.Dist(a, b) / lado));
                    for (int k = 0; k < n; k++)
                    {
                        V2 p = a + ((b - a) * ((double)k / n)), q = a + ((b - a) * ((k + 1.0) / n));
                        for (int x = (int)Math.Floor(Math.Min(p.X, q.X) / lado); x <= (int)Math.Floor(Math.Max(p.X, q.X) / lado); x++)
                        {
                            for (int y = (int)Math.Floor(Math.Min(p.Y, q.Y) / lado); y <= (int)Math.Floor(Math.Max(p.Y, q.Y) / lado); y++)
                            {
                                if (!grade.TryGetValue((x, y), out List<(V2, V2, int)>? lista))
                                    grade[(x, y)] = lista = new List<(V2, V2, int)>();
                                lista.Add((p, q, qual));
                            }
                        }
                    }
                }
            }

            Visivel = new bool[T.Triangulos];
            for (int t = 0; t < T.Triangulos; t++)
            {
                if (T.NaCaixa(t))
                    continue;
                (int a, int b, int c) = T.Triangulo(t);
                V2 pa = T.Ponto(a), pb = T.Ponto(b), pc = T.Ponto(c);
                HashSet<int> cortam = new();
                int x0 = (int)Math.Floor(Math.Min(pa.X, Math.Min(pb.X, pc.X)) / lado), x1 = (int)Math.Floor(Math.Max(pa.X, Math.Max(pb.X, pc.X)) / lado);
                int y0 = (int)Math.Floor(Math.Min(pa.Y, Math.Min(pb.Y, pc.Y)) / lado), y1 = (int)Math.Floor(Math.Max(pa.Y, Math.Max(pb.Y, pc.Y)) / lado);
                for (int x = x0; x <= x1; x++)
                {
                    for (int y = y0; y <= y1; y++)
                    {
                        if (grade.TryGetValue((x, y), out List<(V2 A, V2 B, int Contorno)>? lista))
                            cortam.UnionWith(lista.Where(l => !cortam.Contains(l.Contorno) && Passa(l.A, l.B, pa, pb, pc)).Select(l => l.Contorno));
                    }
                }

                V2 centro = (pa + pb + pc) / 3.0;
                Visivel[t] = Dentro(centro, cortam);
                if (Visivel[t] != Dentro(centro, new HashSet<int>()))
                    Cortados++;
                if (Visivel[t])
                    Area += V2.Cross(pb - pa, pc - pa) / 2.0;
            }
        }

        private bool Dentro(V2 p, HashSet<int> menos)
        {
            bool sim = false;
            for (int qual = 0; qual < _s.Contornos.Count; qual++)
            {
                if (menos.Contains(qual))
                    continue;
                ContornoDaRede c = _s.Contornos[qual];
                bool aqui = false;
                for (int i = 0, j = c.Pontos.Count - 1; i < c.Pontos.Count; j = i++)
                {
                    V2 a = c.Pontos[i], b = c.Pontos[j];
                    if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X)
                        aqui = !aqui;
                }

                if (aqui)
                    sim = !c.Furo;
            }

            return sim;
        }

        /// <summary>Se o segmento entra no triangulo.</summary>
        private static bool Passa(V2 p, V2 q, V2 a, V2 b, V2 c)
        {
            double u = 0, v = 1;
            foreach ((V2 m, V2 n) in new[] { (a, b), (b, c), (c, a) })
            {
                double dp = V2.Cross(n - m, p - m), dq = V2.Cross(n - m, q - m);
                if (dp <= 0 && dq <= 0)
                    return false;
                if (dp < 0)
                    u = Math.Max(u, dp / (dp - dq));
                else if (dq < 0)
                    v = Math.Min(v, dp / (dp - dq));
            }

            return v - u > 1e-9;
        }

        public double? Elevacao(V2 p)
        {
            int t = T.Localizar(p);
            if (!Visivel[t])
                return null;
            (int a, int b, int c) = T.Triangulo(t);
            (double wa, double wb, double wc) = T.Baricentro(t, p);
            return (_z[a] * wa) + (_z[b] * wb) + (_z[c] * wc);
        }
    }

    /// <summary>
    /// A semente de cada contorno, que e o que ele cerca no Civil antes de os pontos da rede entrarem: inteira dentro
    /// dele, longe de todos os contornos e das outras sementes; por fora da via, dentro de um triangulo so da malha e
    /// na elevacao dele (nao cruza breakline nenhuma); numa quadra, fora da via.
    /// </summary>
    private static void ConfereSementes(SuperficieDaRede s, Tin tin)
    {
        List<(V2 P, double Z)[]>? sementes = s.Sementes();
        Assert.NotNull(sementes);
        Assert.Equal(s.Contornos.Count, sementes!.Count);
        for (int i = 0; i < sementes.Count; i++)
        {
            ContornoDaRede c = s.Contornos[i];
            (V2 P, double Z)[] semente = sementes[i];
            Assert.Equal(3, semente.Length);
            Assert.True(Math.Abs(V2.Cross(semente[1].P - semente[0].P, semente[2].P - semente[0].P)) > 5e-4, $"semente {i} sem area");
            foreach ((V2 p, double z) in semente)
            {
                Assert.True(c.Dentro(p), $"semente {i} fora do contorno dela");
                Assert.All(s.Contornos, outro => Assert.True(outro.Livre(p, 0.01), $"semente {i} encostada num contorno"));
                if (c.Furo)
                    Assert.Null(tin.Elevacao(p));
                else
                    Assert.Equal(tin.Elevacao(p)!.Value, z, 3);
            }

            if (!c.Furo)
            {
                // Os tres cantos dentro do mesmo triangulo da malha, com folga.
                Assert.Contains(s.Triangulos, t => semente.All(x => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) }.All(l =>
                    V2.Cross(s.Pontos[l.Item2].P - s.Pontos[l.Item1].P, x.P - s.Pontos[l.Item1].P) / V2.Dist(s.Pontos[l.Item1].P, s.Pontos[l.Item2].P) > 0.01)));
            }

            for (int j = 0; j < i; j++)
                Assert.True(V2.Dist(semente[0].P, sementes[j][0].P) > 0.3, $"sementes {j} e {i} juntas");
        }
    }

    private static double AreaDaVia(ViarioMalha m)
    {
        double area = 0;
        for (int t = 0; t < m.Triangulos.Triangulos; t++)
        {
            if (!ViarioMalha.DaVia(m.Materiais[t]))
                continue;
            (int a, int b, int c) = m.Triangulos.Triangulo(t);
            area += V2.Cross(m.Triangulos.Ponto(b) - m.Triangulos.Ponto(a), m.Triangulos.Ponto(c) - m.Triangulos.Ponto(a)) / 2.0;
        }

        return area;
    }

    [Fact]
    public void Rua_sozinha_vira_um_retangulo_com_o_topo_do_meio_fio_a_1_cm_da_face()
    {
        (ViarioMalha malha, SuperficieDaRede s) = Montar(new List<AxisInput> { Reta("A", 0, 0, 100, 0, Coletora) }, plano: true);
        ContornoDaRede c = Assert.Single(s.Contornos);
        Assert.False(c.Furo);
        Assert.Equal(4, c.Pontos.Count);
        Assert.Equal(100.0 * 17.2, c.Area, 6);
        Assert.Equal(100.0 * 17.2, s.Area, 6);
        Assert.Equal(new[] { -0.005, 100.005 }, new[] { c.Pontos.Min(p => p.X), c.Pontos.Max(p => p.X) }.Select(x => Math.Round(x, 6)).ToArray());
        Assert.Equal(new[] { -8.605, 8.605 }, new[] { c.Pontos.Min(p => p.Y), c.Pontos.Max(p => p.Y) }.Select(x => Math.Round(x, 6)).ToArray());

        // Pe da face em 5,45 e topo em 5,46, inclusive nas pontas da rua.
        double sarjeta = -(0.03 * 5) - (0.10 * 0.45);
        List<(V2 P, double Z)> topo = s.Pontos.Where(p => Math.Abs(p.P.Y - 5.46) < 1e-9).ToList(), pe = s.Pontos.Where(p => Math.Abs(p.P.Y - 5.45) < 1e-9).ToList();
        Assert.Equal(pe.Count, topo.Count);
        Assert.All(topo, p => Assert.Equal(sarjeta + 0.15, p.Z, 6));
        Assert.All(pe, p => Assert.Equal(sarjeta, p.Z, 6));
        Assert.Contains(topo, p => Math.Abs(p.P.X) < 1e-9);
        Assert.Contains(topo, p => Math.Abs(p.P.X - 100) < 1e-9);
        Assert.Equal((0, 0), (s.Falhas, s.Colados));
        _ = malha;
    }

    [Fact]
    public void Quarteirao_vira_furo_e_via_solta_dentro_dele_volta_a_aparecer()
    {
        List<AxisInput> eixos = new()
        {
            Reta("N", -20, 120, 180, 120, Local), Reta("S", -20, 0, 180, 0, Local), Reta("O", 0, -20, 0, 140, Local), Reta("L", 160, -20, 160, 140, Local),
            Reta("I", 40, 60, 120, 60, Local)
        };
        (_, SuperficieDaRede s) = Montar(eixos);
        Assert.Equal(new[] { false, true, false }, s.Contornos.Select(c => c.Furo).ToArray());
        double meia = Local.EdgeOffset(EdgeLevel.Alinhamento), raio = Local.Raio - Local.MeioFio - Local.Calcada;
        Assert.InRange(s.Contornos[1].Area - (((160 - (2 * meia)) * (120 - (2 * meia))) - ((4 - Math.PI) * raio * raio)), -0.15, 0.0);
        Assert.Equal(80 * 2 * meia, s.Contornos[2].Area, 6);
        Tin tin = new(s);
        Assert.Equal(s.Area, tin.Area, 3);
        Assert.Null(tin.Elevacao(new V2(80, 30)));
        Assert.NotNull(tin.Elevacao(new V2(80, 60)));
        Assert.NotNull(tin.Elevacao(new V2(80, 0)));
        ConfereSementes(s, tin);
    }

    /// <summary>
    /// Sem triangulo nenhum dentro dele, o contorno faz o Civil registrar um aviso no Event Viewer e abrir o Panorama.
    /// A semente e esse triangulo; onde ela nao cabe, a Surface vai pelo caminho direto (os pontos antes dos contornos).
    /// </summary>
    [Fact]
    public void Semente_do_contorno_fica_dentro_dele_e_nao_existe_onde_nao_cabe()
    {
        ContornoDaRede Quadra(params (double X, double Y)[] p) => new(true, p.Select(x => new V2(x.X, x.Y)).ToList(), 0);

        // Nos dois sentidos, e numa quadra em L: sempre do lado de dentro.
        foreach (ContornoDaRede c in new[]
                 {
                     Quadra((0, 0), (0, 60), (100, 60), (100, 0)), Quadra((0, 0), (100, 0), (100, 60), (0, 60)),
                     Quadra((0, 0), (0, 60), (30, 60), (30, 20), (100, 20), (100, 0)), Quadra((500000, 8000000), (500000, 8000001), (500001.2, 8000001), (500001.2, 8000000))
                 })
        {
            V2[]? s = c.Semente();
            Assert.NotNull(s);
            Assert.All(s!, p => Assert.True(c.Dentro(p) && c.Livre(p, 0.02)));
        }

        // Tira de 4 cm: nao cabe.
        Assert.Null(Quadra((0, 0), (0, 0.04), (10, 0.04), (10, 0)).Semente());
        Assert.Null(Quadra((0, 0), (1, 0)).Semente());

        // Uma rua so, sem quadra: a semente do contorno de fora sai de um triangulo da malha.
        (_, SuperficieDaRede rua) = Montar(new List<AxisInput> { Reta("A", 0, 0, 100, 0, Coletora) });
        ConfereSementes(rua, new Tin(rua));
    }

    [Fact]
    public void Redes_ao_acaso_dao_uma_tin_igual_a_malha()
    {
        RoadSection[] tipos =
        {
            Local, Coletora, Arterial,
            new() { Id = "4", Pista = 21.3, Faixas = 6, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 1.1, Raio = 9.0 },
            new() { Id = "5", Pista = 10.1, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.0, Raio = 7.0, LadosSarjeta = Lados.Direita, LadosCalcada = Lados.Esquerda },
            new() { Id = "6", Pista = 7.7, Canteiro = 1.1, Sarjeta = 0.0, MeioFio = 0.15, Calcada = 0.0, Raio = 5.0, LadosMeioFio = Lados.Esquerda },
            new() { Id = "7", Pista = 21.0, Canteiro = 6.0, Faixas = 6, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 4.0, Raio = 12.0 }
        };
        Random rnd = new(11);
        int pontos = 0, erros = 0, colados = 0, soldados = 0, cruzadas = 0, cortados = 0, virados = 0, tapados = 0;
        double piorArea = 0, piorTin = 0, piorZ = 0;
        for (int caso = 0; caso < 80; caso++)
        {
            RoadSection T() => tipos[rnd.Next(tipos.Length)];
            double l = 160 + rnd.Next(120), ang = (rnd.NextDouble() * 0.8) - 0.4;
            List<AxisInput> eixos = new()
            {
                new("A", new GPath(new[] { Seg.Line(new V2(0, 0), new V2(l, 0)), Seg.Line(new V2(l, 0), new V2(l + 120, 40)) }), T(), null,
                    caso % 3 == 0 ? new[] { new AxisEvent { Kind = AxisEventKind.Alargamento, S = l / 2, Dir = -1, Side = 1, Width = 3.2, Length = 30, Taper = 20 } } : null),
                Reta("B", (l / 2) - (90 * Math.Tan(ang)), -90, (l / 2) + (90 * Math.Tan(ang)), 90, T()),
                Reta("C", l - 20, 0, l - 20, -100, T()),
                Circulo("R", -18, 0, 18, tipos[caso % 2])
            };
            (ViarioMalha malha, SuperficieDaRede s) = Montar(eixos, new RelevoOpcoes { Ligacao = caso % 2 == 0 ? LigacaoNo.Bordo : LigacaoNo.Eixo });
            Assert.Equal(0, s.Falhas);
            colados += s.Colados;
            tapados += s.Tapados;
            virados += s.Triangulos.Count(t => V2.Cross(s.Pontos[t.B].P - s.Pontos[t.A].P, s.Pontos[t.C].P - s.Pontos[t.A].P) <= 0);
            piorArea = Math.Max(piorArea, Math.Abs(s.Area - AreaDaVia(malha)));

            Tin tin = new(s);
            Assert.Equal(0, tin.T.Falhas);
            ConfereSementes(s, tin);
            soldados += tin.Soldados;
            cruzadas += tin.Cruzadas;
            cortados += tin.Cortados;
            piorTin = Math.Max(piorTin, Math.Abs(tin.Area - s.Area));
            if (Math.Abs(tin.Area - s.Area) > 0.05)
                _out.WriteLine($"caso {caso}: area {s.Area:0.000}, na TIN {tin.Area:0.000}, cortados {tin.Cortados}, tapados {s.Tapados}");
            for (int i = 0; i < 1500; i++)
            {
                V2 p = new(-60 + (rnd.NextDouble() * (l + 200)), -110 + (rnd.NextDouble() * 220));
                double? a = malha.Elevacao(p), b = tin.Elevacao(p);
                pontos++;
                if (a.HasValue == b.HasValue && (a is null || Math.Abs(a.Value - b!.Value) < 0.03))
                {
                    if (a is not null)
                        piorZ = Math.Max(piorZ, Math.Abs(a.Value - b!.Value));
                    continue;
                }

                // Na faixa de 1 cm do meio-fio a diferenca e esperada.
                if (new[] { 0.02, -0.02 }.Any(d => malha.Elevacao(p + new V2(d, 0)) != null != (a != null) || malha.Elevacao(p + new V2(0, d)) != null != (a != null) ||
                    Math.Abs((malha.Elevacao(p + new V2(d, 0)) ?? 0) - (a ?? 0)) > 0.05 || Math.Abs((malha.Elevacao(p + new V2(0, d)) ?? 0) - (a ?? 0)) > 0.05))
                {
                    continue;
                }

                erros++;
                if (erros < 12)
                    _out.WriteLine($"caso {caso}: {p} malha {a:0.000} TIN {b:0.000}");
            }
        }

        _out.WriteLine($"{erros} erros em {pontos} pontos; colados {colados}, soldados {soldados}, breaklines cruzadas {cruzadas}, cortados {cortados}, virados {virados}, tapados {tapados}; " +
                       $"area {piorArea:0.0000} (malha), {piorTin:0.0000} (TIN); z {piorZ:0.0000}");
        Assert.Equal((0, 0, 0, 0), (erros, soldados, cruzadas, virados));
        Assert.True(piorArea < 0.001 && piorTin < 0.05);
    }

    /// <summary>
    /// Dois cortes seguidos da via formam quatro pontos num circulo so, e qualquer uma das duas diagonais serve para uma
    /// TIN: aqui, a outra. A elevacao nao pode depender da escolha.
    /// </summary>
    [Fact]
    public void A_outra_diagonal_nao_muda_a_elevacao()
    {
        // A mesma rede do teste dentro do Civil (tests/viario/civil), com uma curva vertical de 40 m perto do cruzamento.
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 300, 0, Local), Reta("B", 120, -90, 120, 90, Local), Reta("C", 220, 0, 220, -90, Local) };
        double i1 = (184.1246 - 180.5) / 90.0, i2 = (185.3493 - 184.1246) / 210.0;
        IEnumerable<(double, double)> curva = Enumerable.Range(0, 21).Select(k => (70.0 + (2.0 * k), 180.5 + (i1 * (70.0 + (2.0 * k))) + ((i2 - i1) / 80.0 * 4.0 * k * k)));
        Dictionary<string, Greide> greides = new()
        {
            ["A"] = Greide.DoProfile(curva.Append((0.0, 180.5)).Append((300.0, 185.3493)), 300)!,
            ["B"] = Greide.DoProfile(new[] { (0.0, 181.5459), (180.0, 184.0459) }, 180)!,
            ["C"] = Greide.DoProfile(new[] { (0.0, 184.2985), (90.0, 184.2503) }, 90)!
        };
        ViarioMalha malha = ViarioMalha.Montar(ViarioRelevo.Calcular(ViarioEngine.Compute(eixos, new EngineSettings()), greides, new RelevoOpcoes()))!;
        SuperficieDaRede s = SuperficieDaRede.De(malha);
        HashSet<(int, int)> linhas = s.Breaklines.Select(b => b.A < b.B ? b : (b.B, b.A)).ToHashSet();
        Dictionary<(int, int), int> lados = new();
        foreach ((int a, int b, int c) in s.Triangulos)
            (lados[(a, b)], lados[(b, c)], lados[(c, a)]) = (c, a, b);
        int ambiguas = 0;
        double pior = 0;
        foreach (((int a, int b), int c) in lados)
        {
            if (a > b || linhas.Contains((a, b)) || !lados.TryGetValue((b, a), out int d))
                continue;
            Seg ab = Seg.Line(s.Pontos[a].P, s.Pontos[b].P), cd = Seg.Line(s.Pontos[c].P, s.Pontos[d].P);
            if (Seg.Intersect(ab, cd).Count == 0)
                continue;

            // Centro e raio do circulo por a, b e c: d em cima dele (1 decimo de milimetro) = as duas servem.
            V2 p = s.Pontos[a].P, q = s.Pontos[b].P - p, r = s.Pontos[c].P - p;
            double k = 2 * V2.Cross(q, r);
            V2 centro = p + new V2(((r.Y * V2.Dot(q, q)) - (q.Y * V2.Dot(r, r))) / k, ((q.X * V2.Dot(r, r)) - (r.X * V2.Dot(q, q))) / k);
            if (V2.Dist(centro, s.Pontos[d].P) - V2.Dist(centro, p) > 0.0001)
                continue;
            ambiguas++;
            (double u, double v, _) = Seg.Intersect(ab, cd)[0];
            pior = Math.Max(pior, Math.Abs(s.Pontos[a].Z + ((s.Pontos[b].Z - s.Pontos[a].Z) * u) - s.Pontos[c].Z - ((s.Pontos[d].Z - s.Pontos[c].Z) * v)));
        }

        _out.WriteLine($"{s.Triangulos.Count} triangulos, {s.Breaklines.Count} breaklines, {ambiguas} quadrilateros com as duas diagonais; diferenca {pior:0.00000}");
        Assert.True(ambiguas > 20);
        Assert.True(pior < 0.001);
    }

    [Fact]
    public void Faixa_que_afina_ate_sumir_nao_vira_triangulo_do_avesso()
    {
        static RoadSection Secao(string id, int faixas, double raio) => new()
        {
            Id = id, Pista = 7.0, Raio = raio,
            Sarjeta = (faixas & 1) != 0 ? 0.45 : 0, MeioFio = (faixas & 2) != 0 ? 0.15 : 0, Calcada = (faixas & 4) != 0 ? 2.5 : 0
        };
        int colados = 0;
        for (int a = 0; a < 8; a++)
        {
            for (int b = 0; b < 8; b++)
            {
                List<AxisInput> eixos = new()
                {
                    Reta("A", 0, 0, 160, 0, Secao("A", a, 6)),
                    Reta("B", 60, -60, 80, 60, Secao("B", b, 5)),
                    new("C", new GPath(new[] { new Seg(new V2(130, 0), new V2(150, 60), 0.12) }), Secao("C", b, 7))
                };
                (ViarioMalha malha, SuperficieDaRede s) = Montar(eixos);
                Tin tin = new(s);
                int virados = s.Triangulos.Count(t => V2.Cross(s.Pontos[t.B].P - s.Pontos[t.A].P, s.Pontos[t.C].P - s.Pontos[t.A].P) <= 0);
                if (s.Falhas + virados + tin.Cruzadas + tin.Soldados > 0 || Math.Abs(tin.Area - AreaDaVia(malha)) > 0.02)
                    _out.WriteLine($"faixas {a} x {b}: falhas {s.Falhas}, virados {virados}, cruzadas {tin.Cruzadas}, soldados {tin.Soldados}, area {AreaDaVia(malha):0.000} / {tin.Area:0.000}");
                Assert.Equal((0, 0, 0, 0), (s.Falhas, virados, tin.Cruzadas, tin.Soldados));
                Assert.Equal(AreaDaVia(malha), tin.Area, 1);
                colados += s.Colados;
            }
        }

        _out.WriteLine($"{colados} pontos sem espaco para o recuo");
    }
}
