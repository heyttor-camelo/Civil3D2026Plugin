using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Profiles que o plugin grava no Civil: greide amarrado na principal e curb returns, em PVIs com curvas verticais.</summary>
public class PerfisTests
{
    private readonly ITestOutputHelper _out;

    public PerfisTests(ITestOutputHelper output) => _out = output;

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

    /// <summary>Greide como o plugin le do Civil: pontas dos trechos e as curvas de 2 em 2 m.</summary>
    private static Greide Ler(List<Pvi> pvis)
    {
        SortedSet<double> s = new(Quebras(pvis));
        foreach (Pvi p in pvis.Where(p => p.Curva > 0))
        {
            for (double x = p.S - p.Antes; x < p.S + p.Depois; x += 2.0)
                s.Add(x);
        }

        return new Greide(s.Select(x => (x, ViarioPerfis.Elevacao(pvis, x))), FonteGreide.Civil);
    }

    private static IEnumerable<double> Quebras(List<Pvi> pvis) => pvis.SelectMany(p => new[] { p.S - p.Antes, p.S, p.S + p.Depois });

    private static ViarioRelevo Relevo(List<AxisInput> eixos, Dictionary<string, List<Pvi>> greides, RelevoOpcoes? op = null) =>
        ViarioRelevo.Calcular(ViarioEngine.Compute(eixos, new EngineSettings()), greides.ToDictionary(g => g.Key, g => Ler(g.Value)), op ?? new RelevoOpcoes());

    private static List<Pvi>? Amarrado(ViarioRelevo relevo, List<AxisInput> eixos, Dictionary<string, List<Pvi>> greides, string eixo) =>
        ViarioPerfis.Amarrado(relevo, eixos.First(a => a.Key == eixo), s => ViarioPerfis.Elevacao(greides[eixo], s), Quebras(greides[eixo]));

    private static void Iguais(IEnumerable<Pvi> espera, IReadOnlyList<Pvi>? pvis)
    {
        Assert.NotNull(pvis);
        Assert.Equal(espera.Select(p => (Math.Round(p.S, 2), Math.Round(p.Z, 3), Math.Round(p.Antes, 2), Math.Round(p.Depois, 2))),
            pvis!.Select(p => (Math.Round(p.S, 2), Math.Round(p.Z, 3), Math.Round(p.Antes, 2), Math.Round(p.Depois, 2))));
    }

    [Fact]
    public void Transversal_em_T_sai_do_bordo_com_duas_curvas_verticais()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        Dictionary<string, List<Pvi>> greides = new()
        {
            ["A"] = new() { new(0, 100), new(160, 100) },
            ["B"] = new() { new(0, 100.65), new(70, 100.65) }
        };
        ViarioRelevo relevo = Relevo(eixos, greides);

        // A principal nao muda. B: do eixo ao bordo de A desce 3%; dali volta ao greide dela em 20 m.
        Assert.Null(Amarrado(relevo, eixos, greides, "A"));
        Iguais(new Pvi[] { new(0, 100), new(5, 99.85), new(10, 99.85, 5, 5), new(20, 100.65, 5, 5), new(70, 100.65) }, Amarrado(relevo, eixos, greides, "B"));
    }

    [Fact]
    public void Transversal_que_cruza_passa_pelo_coroamento_e_guarda_a_curva_do_projeto()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, -100, 80, 100, Local) };
        Dictionary<string, List<Pvi>> greides = new()
        {
            ["A"] = new() { new(0, 100), new(160, 100) },
            ["B"] = new() { new(0, 99), new(50, 99.5, 15, 15), new(200, 99.5) }
        };
        ViarioRelevo relevo = Relevo(eixos, greides);
        Iguais(new Pvi[]
        {
            new(0, 99), new(50, 99.5, 15, 15), new(80, 99.5, 5, 5), new(90, 99.85, 5, 5), new(95, 99.85), new(100, 100), new(105, 99.85),
            new(110, 99.85, 5, 5), new(120, 99.5, 5, 5), new(200, 99.5)
        }, Amarrado(relevo, eixos, greides, "B"));
    }

    [Fact]
    public void Ligacao_no_eixo_nao_tem_bico()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        Dictionary<string, List<Pvi>> greides = new()
        {
            ["A"] = new() { new(0, 100), new(160, 100) },
            ["B"] = new() { new(0, 101), new(70, 101) }
        };
        Iguais(new Pvi[] { new(0, 100), new(5, 100, 5, 5), new(15, 101, 5, 5), new(70, 101) },
            Amarrado(Relevo(eixos, greides, new RelevoOpcoes { Ligacao = LigacaoNo.Eixo }), eixos, greides, "B"));
    }

    [Fact]
    public void Principal_so_ganha_profile_quando_pedido_e_ele_e_o_greide_dela()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        Dictionary<string, List<Pvi>> greides = new()
        {
            ["A"] = new() { new(0, 100), new(60, 101.5, 20, 20), new(160, 100) },
            ["B"] = new() { new(0, 101), new(70, 101) }
        };
        ViarioRelevo relevo = Relevo(eixos, greides);
        Assert.Null(Amarrado(relevo, eixos, greides, "A"));
        Iguais(greides["A"], ViarioPerfis.Amarrado(relevo, eixos[0], s => ViarioPerfis.Elevacao(greides["A"], s), Quebras(greides["A"]), sempre: true));
    }

    [Fact]
    public void Sem_curvas_verticais_o_profile_e_o_mesmo_em_pontos()
    {
        List<Pvi> pvis = new() { new(0, 99), new(50, 99.5, 15, 15), new(80, 99.5, 5, 5), new(90, 99.85, 5, 5), new(95, 99.85), new(100, 100), new(200, 98) };
        List<Pvi> retas = ViarioPerfis.SemCurvas(pvis);
        Assert.Equal((0.0, 200.0), (retas[0].S, retas[^1].S));
        Assert.All(retas, p => Assert.Equal(0.0, p.Curva));
        Assert.All(retas.Zip(retas.Skip(1)), p => Assert.True(p.Second.S - p.First.S > 0.02));
        for (int i = 0; i <= 2000; i++)
            Assert.InRange(ViarioPerfis.Elevacao(retas, i / 10.0) - ViarioPerfis.Elevacao(pvis, i / 10.0), -0.002, 0.002);
    }

    [Fact]
    public void Curb_return_tem_as_rampas_das_vias_nas_pontas()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, -100, 80, 100, Local) };
        Dictionary<string, List<Pvi>> greides = new()
        {
            ["A"] = new() { new(0, 100), new(160, 103.2) },
            ["B"] = new() { new(0, 100), new(200, 104) }
        };
        ViarioRelevo relevo = Relevo(eixos, greides);
        foreach (VoltaVertical v in relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF))
        {
            List<Pvi> pvis = ViarioPerfis.Esquina(relevo, v, 0.5, 0.5);
            _out.WriteLine(string.Join("  ", pvis.Select(p => $"{p.S:0.000};{p.Z:0.000};{p.Curva:0.00}")));
            Assert.InRange(pvis.Count, 2, 6);
            double arco = v.Volta.Seg!.Length;
            for (int i = 0; i <= 40; i++)
                Assert.Equal(v.Em(i / 40.0), ViarioPerfis.Elevacao(pvis, 0.5 + (arco * i / 40.0)), 3);
            Assert.Equal(relevo.Linha(v.Volta.AxisA, v.Volta.SideA, EdgeLevel.FaceMF, v.EstacaA + (0.5 * v.Volta.DirA)), pvis[0].Z, 6);
            Assert.Equal(relevo.Linha(v.Volta.AxisB, v.Volta.SideB, EdgeLevel.FaceMF, v.EstacaB + (0.5 * v.Volta.DirB)), pvis[^1].Z, 6);

            // Lido do outro sentido.
            List<Pvi> volta = ViarioPerfis.Inverter(pvis);
            for (int i = 0; i <= 40; i++)
                Assert.Equal(ViarioPerfis.Elevacao(pvis, (arco + 1) * i / 40.0), ViarioPerfis.Elevacao(volta, (arco + 1) * (1 - (i / 40.0))), 9);
        }
    }

    [Fact]
    public void Redes_ao_acaso_cabem_exatas_nas_PVIs()
    {
        RoadSection[] tipos = { Local, Coletora, Arterial };
        Random rnd = new(5);
        double piorEixo = 0, piorEsquina = 0;
        int perfis = 0, esquinas = 0, maisPvis = 0, maisNaEsquina = 0, sobrepostas = 0;
        for (int caso = 0; caso < 60; caso++)
        {
            RoadSection T() => tipos[rnd.Next(tipos.Length)];
            double l = 160 + rnd.Next(120), ang = (rnd.NextDouble() * 0.8) - 0.4;
            List<AxisInput> eixos = new()
            {
                new("A", new GPath(new[] { Seg.Line(new V2(0, 0), new V2(l, 0)), Seg.Line(new V2(l, 0), new V2(l + 120, 40)) }), T()),
                Reta("B", (l / 2) - (90 * Math.Tan(ang)), -90, (l / 2) + (90 * Math.Tan(ang)), 90, T()),
                Reta("C", l - 20, 0, l - 20, -100, T()),
                new("D", new GPath(new[] { new Seg(new V2(l + 100, 30), new V2(l + 60, 130), 0.2) }), T()),
                Circulo("R", -18, 0, 18, tipos[caso % 2])
            };
            Dictionary<string, List<Pvi>> greides = new();
            foreach (AxisInput a in eixos)
            {
                double fim = a.Path.Length, z = 100 + (rnd.NextDouble() * 1.5), meio = fim * (0.35 + (0.3 * rnd.NextDouble()));
                double alto = z + ((rnd.NextDouble() - 0.5) * 4);
                greides[a.Key] = a.Path.Closed
                    ? new() { new(0, z), new(fim, z) }
                    : new() { new(0, z), new(meio, alto, fim * 0.1, fim * (caso % 2 == 0 ? 0.1 : 0.06)), new(fim, z + rnd.NextDouble()) };
            }

            ViarioRelevo relevo = Relevo(eixos, greides, new RelevoOpcoes { Ligacao = caso % 3 == 0 ? LigacaoNo.Eixo : LigacaoNo.Bordo, Transicao = 5 + rnd.Next(30) });
            void Conferir(List<Pvi> pvis)
            {
                for (int i = 1; i < pvis.Count; i++)
                {
                    Assert.True(pvis[i].S - pvis[i - 1].S > 0.019, $"caso {caso}: PVIs em {pvis[i - 1].S:0.000} e {pvis[i].S:0.000}");
                    if (pvis[i].S - pvis[i].Antes - (pvis[i - 1].S + pvis[i - 1].Depois) < -1e-6)
                        sobrepostas++;
                }
            }

            foreach (AxisInput a in eixos)
            {
                List<Pvi>? pvis = Amarrado(relevo, eixos, greides, a.Key);
                if (pvis is null)
                    continue;
                perfis++;
                maisPvis = Math.Max(maisPvis, pvis.Count);
                Conferir(pvis);
                List<Travessia> travessias = relevo.Travessias(a.Key);
                for (int i = 0; i < 200; i++)
                {
                    double s = a.Path.Length * rnd.NextDouble();
                    Travessia? t = travessias.Where(x => s > x.De && s < x.Ate).Select(x => (Travessia?)x).FirstOrDefault();
                    double quer = t is { } dentro ? relevo.NaPrincipal(dentro.No, a.Path.PointAt(s)) : ViarioPerfis.Elevacao(greides[a.Key], s) + relevo.Ajuste(a.Key, s);
                    double erro = Math.Abs(quer - ViarioPerfis.Elevacao(pvis, s));
                    if (erro > 0.003 && piorEixo <= 0.003)
                        _out.WriteLine($"caso {caso}, eixo {a.Key}, estaca {s:0.00} (dentro: {t is not null}): {quer:0.0000} x {ViarioPerfis.Elevacao(pvis, s):0.0000}\n  " +
                                       string.Join("  ", pvis.Select(p => $"{p.S:0.00};{p.Z:0.000};{p.Antes:0.0}+{p.Depois:0.0}")));
                    piorEixo = Math.Max(piorEixo, erro);
                }
            }

            foreach (VoltaVertical v in relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Seg!.Length > 1))
            {
                List<Pvi> pvis = ViarioPerfis.Esquina(relevo, v, 0.5, 0.5);
                esquinas++;
                maisNaEsquina = Math.Max(maisNaEsquina, pvis.Count);
                Conferir(pvis);
                for (int i = 0; i <= 30; i++)
                    piorEsquina = Math.Max(piorEsquina, Math.Abs(v.Em(i / 30.0) - ViarioPerfis.Elevacao(pvis, 0.5 + (v.Volta.Seg!.Length * i / 30.0))));
            }
        }

        _out.WriteLine($"{perfis} greides amarrados, ate {maisPvis} PVIs, maior diferenca {piorEixo * 1000:0.0} mm; {esquinas} curb returns, ate {maisNaEsquina} PVIs, {piorEsquina * 1000:0.00} mm; {sobrepostas} curvas sobrepostas");
        Assert.Equal(0, sobrepostas);
        Assert.True(piorEixo < 0.003 && piorEsquina < 0.001);
        Assert.InRange(maisPvis, 4, 40);
        Assert.InRange(maisNaEsquina, 3, 8);
    }

    [Fact]
    public void Malha_so_dos_eixos_escolhidos_tem_as_intersecoes_inteiras()
    {
        List<AxisInput> eixos = new()
        {
            Reta("A", 0, 0, 300, 0, Coletora), Reta("B", 80, -100, 80, 100, Local), Reta("C", 220, -100, 220, 100, Local), Reta("D", 0, 90, 300, 90, Local)
        };
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, null, new RelevoOpcoes());
        ViarioMalha tudo = ViarioMalha.Montar(relevo)!, parte = ViarioMalha.Montar(relevo, eixos: new[] { "B" })!;
        Assert.Equal((0, 0), (parte.Falhas, parte.Abertas.Count));

        // B inteira, com as esquinas de A e de D; o resto da rede fica de fora.
        foreach (V2 p in new V2[] { new(80, -95), new(82, 50), new(80, 98), new(88, -9), new(74, 0), new(88, 85), new(80, 90) })
            Assert.Equal(tudo.Elevacao(p)!.Value, parte.Elevacao(p)!.Value, 3);
        foreach (V2 p in new V2[] { new(150, 0), new(220, 0), new(220, 50), new(150, 90), new(10, 0) })
        {
            Assert.NotNull(tudo.Elevacao(p));
            Assert.Null(parte.Elevacao(p));
        }

        SuperficieDaRede a = SuperficieDaRede.De(parte), b = SuperficieDaRede.De(ViarioMalha.Montar(relevo, eixos: new[] { "B" })!), c = SuperficieDaRede.De(tudo);
        Assert.Equal(0, a.Falhas);
        Assert.Equal(a.Marca(), b.Marca());
        Assert.NotEqual(a.Marca(), c.Marca());
        Assert.InRange(a.Area, 0.2 * c.Area, 0.5 * c.Area);
    }
}
