using Civil3D2026Plugin.Modules.Viario;
using Xunit;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>O que vai para o Civil quando o meio-fio tem pontos arrastados: linha de cada bordo, curb returns e Profile do bordo.</summary>
public class PlanoCivilTests
{
    private static readonly RoadSection Local = new()
    {
        Id = "L", Name = "Local", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static readonly RoadSection SemSarjeta = new()
    {
        Id = "S", Name = "Sem sarjeta", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static AxisEvent Pontos(double s, int lado, params (double U, double Largura)[] pontos) =>
        new AxisEvent { Kind = AxisEventKind.Pontos, S = s, Side = lado }.ComPontos(pontos.Select(p => new PontoBordo(p.U, p.Largura, AxisEvent.RaioDoPonto)));

    private static AxisInput Eixo(string key, RoadSection section, IEnumerable<Seg> segs, params AxisEvent[] eventos) => new(key, new GPath(segs), section, null, eventos);

    private static AxisInput Reta(string key, double x0, double y0, double x1, double y1, RoadSection section, params AxisEvent[] eventos) =>
        Eixo(key, section, new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }, eventos);

    private static Seg[] Circulo(double r)
    {
        double b = Math.Tan(Math.PI / 8.0);
        V2 e = new(r, 0), n = new(0, r), w = new(-r, 0), s = new(0, -r);
        return new[] { new Seg(e, n, b), new Seg(n, w, b), new Seg(w, s, b), new Seg(s, e, b) };
    }

    private static CivilPlan Plano(params AxisInput[] eixos) => ViarioCivilPlanner.Build(ViarioEngine.Compute(eixos, new EngineSettings()), pavement: true);

    private static CivilEdgePlan Bordo(CivilPlan plano, string eixo, int lado, EdgeLevel level) =>
        Assert.Single(plano.Edges, e => e.AxisKey == eixo && e.Side == lado && e.Level == level);

    // ------------------------------------------------------------------
    // Alinhamentos
    // ------------------------------------------------------------------

    [Fact]
    public void Lado_com_pontos_leva_a_linha_do_meio_fio_e_os_outros_seguem_offset()
    {
        AxisInput Via(double largura) => Reta("A", 0, 0, 100, 0, Local, Pontos(0, RoadSection.Esquerda, (30, 0), (40, largura), (60, largura), (70, 0)));
        CivilPlan plano = Plano(Via(2.5));
        Assert.Equal(4, plano.Edges.Count);

        // No Civil a direita e +1: os pontos estao no LE.
        foreach ((EdgeLevel level, double fora) in new[] { (EdgeLevel.FaceMF, 3.8), (EdgeLevel.Pista, 3.5) })
        {
            CivilEdgePlan le = Bordo(plano, "A", -1, level), ld = Bordo(plano, "A", 1, level);
            Assert.Null(ld.Linha);
            Assert.Equal("", ld.WidenKey);
            GPath linha = Assert.IsType<GPath>(le.Linha);
            Assert.True(V2.Dist(new V2(0, fora), linha.Start) < 1e-9 && V2.Dist(new V2(100, fora), linha.End) < 1e-9);
            Assert.Equal(9, linha.Segs.Count);
            Assert.Equal(4, linha.Segs.Count(s => s.IsArc));
            Assert.StartsWith("LINHA|", le.WidenKey);
            Assert.InRange(le.WidenKey.Length, 10, 40);
            Assert.Empty(le.Widenings);
            Assert.Equal(-fora, le.Offset, 9);
        }

        // Mesma rede, mesma marca; um centimetro a mais, outra.
        string marca = Bordo(plano, "A", -1, EdgeLevel.FaceMF).WidenKey;
        Assert.Equal(marca, Bordo(Plano(Via(2.5)), "A", -1, EdgeLevel.FaceMF).WidenKey);
        Assert.NotEqual(marca, Bordo(Plano(Via(2.51)), "A", -1, EdgeLevel.FaceMF).WidenKey);
        Assert.Null(Bordo(Plano(Via(0)), "A", -1, EdgeLevel.FaceMF).Linha);
    }

    [Theory]
    [InlineData(0.6)]
    [InlineData(-0.6)]
    public void Ponta_quase_encostada_vai_ate_o_outro_eixo_como_na_rede(double y)
    {
        // Desenhada para antes do eixo da A ou um pouco depois dele: as elevacoes e as estacas contam do eixo da A.
        ViarioResult rede = ViarioEngine.Compute(new[] { Reta("A", 0, 0, 200, 0, Local), Reta("B", 90, y, 90, 80, Local) }, new EngineSettings());
        CivilPlan plano = ViarioCivilPlanner.Build(rede, pavement: true);
        Assert.Equal(rede.Axes, plano.Axes);
        AxisInput b = Assert.Single(plano.Axes, x => x.Key == "B");
        Assert.True(V2.Dist(b.Path.Start, new V2(90, 0)) < 1e-9);
        Assert.All(plano.Edges.Where(e => e.AxisKey == "B"), e => Assert.Equal((0.0, 80.0), (e.S0, Math.Round(e.S1, 9))));
        Assert.All(plano.Curbs, c => Assert.Equal(3.8 + 6.0, c.AxisIn == "B" ? c.StationIn : c.StationOut, 6));
    }

    [Fact]
    public void Outro_alargamento_do_mesmo_lado_entra_na_linha()
    {
        AxisEvent baia = new() { Kind = AxisEventKind.Alargamento, S = 120, Side = 1, Dir = 1, Length = 20, Taper = 10, Width = 2.0 };
        AxisInput a = Reta("A", 0, 0, 200, 0, Local, Pontos(0, 1, (30, 0), (40, 3), (60, 0)), baia);
        ViarioResult rede = ViarioEngine.Compute(new[] { a }, new EngineSettings());
        Assert.NotEmpty(rede.Widenings);
        CivilEdgePlan e = Assert.Single(ViarioCivilPlanner.Build(rede).Edges, x => x.Side == -1);
        Assert.Empty(e.Widenings);
        Assert.Equal("", e.ForceFixed ? "fixo" : "");
        double meio = rede.Offsets[("A", 1, EdgeLevel.FaceMF)](130);
        Assert.True(meio > 5.7);
        Assert.True(e.Linha!.Project(new V2(130, meio)).Dist < 1e-6);
    }

    [Fact]
    public void Curb_return_no_trecho_alargado_sai_da_distancia_de_verdade()
    {
        // B chega no meio do patamar, com o meio-fio 3 m para fora.
        AxisInput a = Reta("A", 0, 0, 200, 0, Local, Pontos(0, 1, (50, 0), (60, 3), (120, 3), (130, 0))), b = Reta("B", 90, 0, 90, 80, Local);
        CivilPlan plano = Plano(a, b);
        Assert.Empty(plano.Warnings);
        Assert.Equal(2, plano.Curbs.Count);
        Dictionary<string, GPath> eixos = new() { ["A"] = a.Path, ["B"] = b.Path };
        foreach (CivilCurbPlan c in plano.Curbs)
        {
            Assert.Equal(new[] { "A", "B" }, new[] { c.AxisIn, c.AxisOut }.OrderBy(x => x).ToArray());
            Assert.Equal(eixos[c.AxisIn].Project(c.Arc.A).Dist, Math.Abs(c.OffsetIn), 6);
            Assert.Equal(eixos[c.AxisOut].Project(c.Arc.B).Dist, Math.Abs(c.OffsetOut), 6);
            Assert.Equal(-6.8, c.AxisIn == "A" ? c.OffsetIn : c.OffsetOut, 6);
            Assert.NotNull((c.AxisIn == "A" ? c.EdgeIn : c.EdgeOut)?.Linha);
            Assert.Null((c.AxisIn == "B" ? c.EdgeIn : c.EdgeOut)?.Linha);
        }
    }

    // ------------------------------------------------------------------
    // Profile do bordo
    // ------------------------------------------------------------------

    private static double Greide(List<Pvi> pvis, double s) => ViarioPerfis.Elevacao(pvis, s);

    /// <summary>O Profile bate com greide - caimento x distancia em cada estaca do bordo.</summary>
    private static List<Pvi> Conferir(AxisInput eixo, int lado, List<Pvi> greide, double caimento, double tolerancia = 0.0025)
    {
        GPath linha = Bordo(Plano(eixo), eixo.Key, lado, EdgeLevel.Pista).Linha!;
        List<Pvi> pvis = ViarioPerfis.Bordo(eixo.Path, linha, _ => caimento, s => Greide(greide, s), greide.SelectMany(p => new[] { p.S - p.Antes, p.S + p.Depois }));
        Assert.Equal(linha.Length, pvis[^1].S, 6);
        for (double s = 0; s <= linha.Length; s += 0.21)
        {
            (double estaca, _, double distancia) = eixo.Path.Project(linha.PointAt(s));
            double espera = Greide(greide, estaca) - (caimento * distancia), veio = ViarioPerfis.Elevacao(pvis, s);
            Assert.True(Math.Abs(espera - veio) < tolerancia, $"estaca {s:0.00} do bordo: {veio:0.0000}, esperado {espera:0.0000}");
        }

        return pvis;
    }

    [Fact]
    public void Profile_desce_mais_onde_o_bordo_abre_e_sai_com_poucas_pvis()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, Local, Pontos(0, 1, (30, 0), (40, 2.5), (60, 2.5), (70, 0)));
        List<Pvi> pvis = Conferir(a, -1, new() { new(0, 100), new(100, 102) }, 0.03);

        // Uma PVI por ponto e as duas pontas; as concordancias de 3 m nao viram curva vertical de um metro.
        Assert.Equal(6, pvis.Count);
        Assert.All(pvis, p => Assert.Equal(0.0, p.Curva));
        Assert.Equal(100 - (0.03 * 3.5), pvis[0].Z, 6);
        Assert.Equal(new[] { 100.6 - 0.105, 100.8 - 0.18, 101.2 - 0.18, 101.4 - 0.105 }, pvis.Skip(1).Take(4).Select(p => p.Z).ToArray(), new Perto(0.005));
    }

    [Fact]
    public void Profile_guarda_a_curva_vertical_do_greide_e_a_concordancia_grande()
    {
        AxisEvent aberto = new AxisEvent { Kind = AxisEventKind.Pontos, S = 0, Side = -1 }
            .ComPontos(new[] { new PontoBordo(20, 0, 3), new PontoBordo(40, 6, 40), new PontoBordo(60, 0, 3) });
        AxisInput a = Reta("A", 0, 0, 160, 0, Local, aberto);
        List<Pvi> pvis = Conferir(a, 1, new() { new(0, 100), new(110, 103.3, 20, 20), new(160, 102) }, 0.03);
        Assert.Contains(pvis, p => Math.Abs(p.Curva - 40) < 0.1);
        Assert.Contains(pvis, p => p.Curva is > 5 and < 30);
        Assert.InRange(pvis.Count, 5, 8);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Profile_na_curva_na_quina_e_no_anel(int lado)
    {
        List<Pvi> greide = new() { new(0, 100), new(60, 101.5, 15, 15), new(400, 95) };
        Conferir(Eixo("A", Local,
            new[] { Seg.Line(new V2(0, 0), new V2(30, 0)), Seg.FromArc(new V2(30, 40), 40, -Math.PI / 2, Math.PI / 2), Seg.Line(new V2(70, 40), new V2(70, 80)) },
            Pontos(0, lado, (20, 0), (30, 2), (60, 2), (70, 0))), -lado, greide, 0.03);

        // Quina sem curva: do lado de dentro a perpendicular do eixo pula uns 3 m, e a elevacao nao pode dar degrau.
        // A elevacao do canto fica no meio das duas perpendiculares e chega nela em 5 m.
        List<Pvi> quina = Conferir(Eixo("A", Local, new[] { Seg.Line(new V2(0, 0), new V2(50, 0)), Seg.Line(new V2(50, 0), new V2(90, 25)) },
            Pontos(0, lado, (35, 0), (45, 2), (60, 2), (70, 0))), -lado, greide, 0.03, 0.045);
        Assert.InRange(quina.Count, 6, 16);
        for (int i = 1; i < quina.Count; i++)
            Assert.InRange((quina[i].Z - quina[i - 1].Z) / (quina[i].S - quina[i - 1].S), -0.06, 0.06);

        AxisInput anel = Eixo("R", Local, Circulo(18), Pontos(0, lado, (100, 0), (108, 2), (118, 2), (126, 0)));
        List<Pvi> plano = new() { new(0, 100), new(400, 100) };
        List<Pvi> volta = Conferir(anel, -lado, plano, 0.02);
        Assert.Equal(volta[0].Z, volta[^1].Z, 3);
    }

    [Fact]
    public void Sem_sarjeta_o_profile_vai_na_face_do_meio_fio()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, SemSarjeta, Pontos(0, 1, (30, 0), (50, 2), (70, 0)));
        CivilPlan plano = Plano(a);
        Assert.DoesNotContain(plano.Edges, e => e.IsPavement);
        Assert.NotNull(Bordo(plano, "A", -1, EdgeLevel.FaceMF).Linha);
    }

    private sealed class Perto : IEqualityComparer<double>
    {
        private readonly double _folga;

        public Perto(double folga) => _folga = folga;

        public bool Equals(double a, double b) => Math.Abs(a - b) <= _folga;

        public int GetHashCode(double v) => 0;
    }
}
