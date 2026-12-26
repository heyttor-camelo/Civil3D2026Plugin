using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Superelevacao das curvas do eixo: curvas, taxa, transicao, caimento por estaca e o que a rede faz com ele.</summary>
public class SuperTests
{
    private const double Nc = 0.03;

    private readonly ITestOutputHelper _out;

    public SuperTests(ITestOutputHelper output) => _out = output;

    private static RoadSection Secao(double v = 40, string tipo = "Local", double pista = 7, double canteiro = 0) => new()
    {
        Id = "L", Name = tipo, Tipo = tipo, Pista = pista, Canteiro = canteiro, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6, Velocidade = v
    };

    /// <summary>Eixo tangente: (comprimento, 0) = reta; (raio, graus) = arco, positivo para a esquerda.</summary>
    internal static GPath Caminho(params (double Medida, double Graus)[] trechos)
    {
        List<Seg> segs = new();
        V2 p = new(0, 0);
        double rumo = 0;
        foreach ((double m, double graus) in trechos)
        {
            V2 q;
            if (graus == 0)
            {
                q = p + (V2.FromAngle(rumo) * m);
                segs.Add(Seg.Line(p, q));
            }
            else
            {
                double giro = graus * Math.PI / 180.0, lado = Math.Sign(giro);
                V2 centro = p + (V2.FromAngle(rumo).Left * (m * lado));
                rumo += giro;
                q = centro - (V2.FromAngle(rumo).Left * (m * lado));
                segs.Add(new Seg(p, q, Math.Tan(giro / 4.0)));
            }

            p = q;
        }

        return new GPath(segs);
    }

    private static AxisInput Eixo(GPath path, RoadSection secao, params (int Curva, double Taxa)[] taxas)
    {
        List<CurvaDoEixo> curvas = ViarioSuper.Curvas(path);
        return new AxisInput("A", path, secao, null, taxas.Select(t => ViarioSuper.Evento(curvas[t.Curva], t.Taxa)).ToList());
    }

    // ------------------------------------------------------------------
    // Curvas
    // ------------------------------------------------------------------

    [Fact]
    public void Curvas_do_eixo()
    {
        // Esquerda; composta (dois raios) com 3 m de reta no meio; direita; um arco de 1 grau, que nao conta.
        List<CurvaDoEixo> c = ViarioSuper.Curvas(Caminho((100, 0), (60, 60), (50, 0), (80, 30), (3, 0), (40, 30), (20, 0), (50, -45), (40, 0), (400, 1), (30, 0)));
        Assert.Equal(new[] { 1, 1, -1 }, c.Select(x => x.Giro));
        Assert.Equal(new[] { 60.0, 40.0, 50.0 }, c.Select(x => Math.Round(x.Raio, 6)));
        Assert.Equal(100, c[0].S0, 6);
        Assert.Equal(100 + (60 * Math.PI / 3), c[0].S1, 6);
        Assert.Equal((80 * Math.PI / 6) + 3 + (40 * Math.PI / 6), c[1].Comprimento, 6);
        Assert.Equal(1, c[2].Fora);

        // Rotatoria nao tem curva para superelevar.
        double b = Math.Tan(Math.PI / 8);
        Assert.Empty(ViarioSuper.Curvas(new GPath(new[] { new Seg(new(20, 0), new(0, 20), b), new Seg(new(0, 20), new(-20, 0), b), new Seg(new(-20, 0), new(0, -20), b), new Seg(new(0, -20), new(20, 0), b) })));
    }

    // ------------------------------------------------------------------
    // Taxa e transicao
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(50, 80, "Coletora", 0.04)]   // 246/1000 - 0,19 = 5,6%: fica no usual de 4%
    [InlineData(50, 90, "Coletora", 0.03)]   // 2,9%: a pista toda no caimento normal
    [InlineData(50, 120, "Coletora", 0.03)]  // -2,6%: o caimento normal para fora nao basta
    [InlineData(50, 130, "Coletora", 0.0)]   // -3,9%: basta
    [InlineData(30, 30, "Local", 0.0)]
    [InlineData(30, 25, "Local", 0.03)]
    [InlineData(80, 400, "Transito rapido", 0.055)]
    [InlineData(80, 200, "Transito rapido", 0.06)]
    [InlineData(80, 3500, "Transito rapido", 0.0)]
    public void Taxa_recomendada(double v, double raio, string tipo, double taxa) =>
        Assert.Equal(taxa, ViarioSuper.Recomendada(raio, Secao(v, tipo), Nc), 6);

    [Fact]
    public void Velocidade_que_a_curva_atende()
    {
        Assert.Equal(50, ViarioSuper.Atende(90, 0.03));
        Assert.True(ViarioSuper.Atende(12, 0.04) is >= 20 and <= 24);
        Assert.True(ViarioSuper.Atende(200, 0.04) > ViarioSuper.Atende(200, -0.03));
    }

    [Fact]
    public void Transicao_automatica()
    {
        // 50 km/h, 3,5 m, 0,65%: 16,2 m ate o nivel e 21,5 m dali ate 4%.
        TransicaoSuper t = ViarioSuper.Automatica(0.04, Nc, 3.5, 50, 100, 500, false);
        Assert.Equal(new TransicaoSuper(31, 8), t);

        // Reta de 20 m: o que falta entra na curva, ate um terco dela.
        Assert.Equal(new TransicaoSuper(20, 18), ViarioSuper.Automatica(0.04, Nc, 3.5, 50, 100, 20, false));
        Assert.Equal(new TransicaoSuper(20, 10), ViarioSuper.Automatica(0.04, Nc, 3.5, 50, 30, 20, false));

        // Duas curvas superelevadas com 20 m entre elas: cada uma conta com metade da reta e nao precisa voltar ao normal.
        Assert.Equal(new TransicaoSuper(20, 12), ViarioSuper.Automatica(0.04, Nc, 3.5, 50, 100, 20, true));
        Assert.True(ViarioSuper.Pede(0.04, 7, 50) < 2 * ViarioSuper.Pede(0.04, 3.5, 50));
    }

    // ------------------------------------------------------------------
    // Caimento por estaca
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Uma_curva(int giro)
    {
        AxisInput a = Eixo(Caminho((100, 0), (60, 60 * giro), (100, 0)), Secao(50), (0, 0.04));
        SuperDoEixo s = SuperDoEixo.Calcular(a, Nc);
        SuperDaCurva c = Assert.Single(s.Curvas);
        int fora = -giro;
        double l = 39, nivel = 69 + (l * 3 / 7), plano = 69 + (l * 6 / 7);
        Assert.Equal((69, 108), (c.Inicio, c.CheiaDe));
        Assert.Equal(new[] { "End normal crown", "Level crown", "Reverse crown", "Begin full super", "End full super", "Reverse crown", "Level crown", "Begin normal crown" }, s.Estacas.Select(e => e.Nome));
        Assert.Equal(new[] { 69, nivel, plano, 108 }, s.Estacas.Take(4).Select(e => e.S), (x, y) => Math.Abs(x - y) < 1e-9);

        // O lado de fora sobe em linha reta de 3% para baixo ate 4% para cima; o de dentro so depois do plano.
        for (double x = 0; x <= a.Path.Length; x += 0.5)
        {
            double espelho = c.Curva.S0 + c.Curva.S1 - x, u = Math.Clamp((Math.Min(x, espelho) - 69) / l, 0, 1);
            Assert.Equal(Nc - (0.07 * u), s.Caimento(fora, x), 9);
            Assert.Equal(u <= 6.0 / 7.0 ? Nc : Nc + (0.01 * ((u * 7) - 6)), s.Caimento(-fora, x), 9);
        }
    }

    [Fact]
    public void Taxa_igual_menor_e_zero()
    {
        GPath path = Caminho((100, 0), (60, 60), (100, 0));
        SuperDoEixo De(double taxa) => SuperDoEixo.Calcular(Eixo(path, Secao(50), (0, taxa)), Nc);

        // Igual ao normal: no fim da transicao a pista inteira fica num plano so.
        SuperDoEixo s = De(0.03);
        Assert.Equal(6, s.Estacas.Count);
        Assert.Equal((-0.03, 0.03), (s.Caimento(-1, 130), s.Caimento(1, 130)));

        // Menor: o lado de dentro continua no normal.
        s = De(0.01);
        Assert.Equal((-0.01, 0.03), (Math.Round(s.Caimento(-1, 130), 9), Math.Round(s.Caimento(1, 130), 9)));

        // Zero: o lado de fora fica em nivel.
        s = De(0);
        Assert.Equal(new[] { "End normal crown", "Begin full super", "End full super", "Begin normal crown" }, s.Estacas.Select(e => e.Nome));
        Assert.Equal((0, 0.03), (s.Caimento(-1, 130), s.Caimento(1, 130)));
    }

    [Fact]
    public void Curvas_vizinhas_emendam_a_transicao()
    {
        // S com 20 m de reta: vai direto de uma taxa cheia a outra, sem voltar ao normal.
        AxisInput a = Eixo(Caminho((100, 0), (60, 60), (20, 0), (60, -60), (100, 0)), Secao(50), (0, 0.04), (1, 0.04));
        SuperDoEixo s = SuperDoEixo.Calcular(a, Nc);
        SuperDaCurva p = s.Curvas[0], q = s.Curvas[1];
        Assert.Equal(10, s.Estacas.Count);
        double meio = (p.CheiaAte + q.CheiaDe) / 2;
        Assert.Equal((p.Curva.S1 + q.Curva.S0) / 2, meio, 9);
        Assert.Equal(0, s.Caimento(1, meio), 9);
        Assert.Equal(0, s.Caimento(-1, meio), 9);
        Assert.Equal(0.04, s.Caimento(1, p.CheiaAte), 9);
        Assert.Equal(-0.04, s.Caimento(1, q.CheiaDe), 9);

        // Coladas e com a taxa cheia ate a ponta: um pedaco de cada uma vira transicao, sem salto.
        AxisInput b = Eixo(Caminho((100, 0), (60, 60), (60, -60), (100, 0)), Secao(50), (0, 0.04), (1, 0.04));
        b = b.With(b.Events.Select(e => ViarioSuper.ComTransicao(e, new(10, 0), new(0, 0))).ToList());
        s = SuperDoEixo.Calcular(b, Nc);
        Assert.All(s.Estacas.Zip(s.Estacas.Skip(1)), e => Assert.True(e.Second.S - e.First.S > 0.01));
        double maior = 0;
        for (double x = 0.05; x < b.Path.Length; x += 0.05)
            maior = Math.Max(maior, Math.Abs(s.Caimento(1, x) - s.Caimento(1, x - 0.05)));
        Assert.True(maior < 0.0021, maior.ToString());

        // Para o mesmo lado, com taxas diferentes: de uma direto para a outra.
        s = SuperDoEixo.Calcular(Eixo(Caminho((100, 0), (60, 60), (20, 0), (80, 60), (100, 0)), Secao(50), (0, 0.04), (1, 0.035)), Nc);
        for (double x = s.Curvas[0].CheiaDe; x < s.Curvas[1].CheiaAte; x++)
            Assert.InRange(s.Caimento(1, x), 0.035 - 1e-9, 0.04 + 1e-9);
    }

    [Fact]
    public void Curva_na_ponta_do_eixo()
    {
        // Comeca na curva: a transicao automatica cabe nela, e a da ponta gravada em zero comeca com a taxa cheia.
        AxisInput a = Eixo(Caminho((60, 60), (100, 0)), Secao(50), (0, 0.04));
        SuperDoEixo s = SuperDoEixo.Calcular(a, Nc);
        Assert.Equal((0, Nc, Nc), (s.Estacas[0].S, s.Caimento(1, 0), s.Caimento(-1, 0)));
        Assert.Equal(60 * Math.PI / 9, s.Curvas[0].CheiaDe, 6);

        s = SuperDoEixo.Calcular(a.With(a.Events.Select(e => ViarioSuper.ComTransicao(e, new(0, 0), null)).ToList()), Nc);
        Assert.Equal((0.04, -0.04), (s.Caimento(1, 0), s.Caimento(-1, 0)));
        Assert.Equal("Begin full super", s.Estacas[0].Nome);
    }

    [Fact]
    public void Transicao_digitada_vale_ate_onde_cabe()
    {
        AxisInput a = Eixo(Caminho((30, 0), (60, 60), (100, 0)), Secao(50), (0, 0.04));
        SuperDaCurva De(TransicaoSuper entrada, TransicaoSuper? saida = null) =>
            SuperDoEixo.Calcular(a.With(a.Events.Select(e => ViarioSuper.ComTransicao(e, entrada, saida)).ToList()), Nc).Curvas[0];
        Assert.Equal((10, 45), (De(new(20, 15)).Inicio, De(new(20, 15)).CheiaDe));
        Assert.Equal((0, 30 + (10 * Math.PI)), (De(new(80, 90)).Inicio, Math.Round(De(new(80, 90)).CheiaDe, 12)), (x, y) => Math.Abs(x.Item1 - y.Item1) + Math.Abs(x.Item2 - y.Item2) < 1e-9);
        Assert.Equal(ViarioSuper.Minima, De(new(0, 0)).Entrada.Comprimento);
    }

    // ------------------------------------------------------------------
    // Presa a curva
    // ------------------------------------------------------------------

    [Fact]
    public void A_superelevacao_acompanha_a_curva()
    {
        RoadSection secao = Secao(50);
        AxisInput a = Eixo(Caminho((100, 0), (60, 60), (60, 0), (80, -45), (80, 0)), secao, (0, 0.04), (1, 0.05));
        double[] Taxas(GPath path)
        {
            List<CurvaDoEixo> curvas = ViarioSuper.Curvas(path);
            Dictionary<CurvaDoEixo, AxisEvent> p = ViarioSuper.Prender(a.Events, curvas);
            return curvas.Select(c => p.TryGetValue(c, out AxisEvent? e) ? e.Taxa : -1).ToArray();
        }

        Assert.Equal(new[] { 0.04, 0.05 }, Taxas(a.Path));

        // Raio mudado, reta esticada, bem mais esticada (a mesma curva longe dali) e uma curva nova no meio.
        Assert.Equal(new[] { 0.04, 0.05 }, Taxas(Caminho((90, 0), (75, 60), (50, 0), (80, -45), (80, 0))));
        Assert.Equal(new[] { 0.04, 0.05 }, Taxas(Caminho((140, 0), (60, 60), (60, 0), (80, -45), (80, 0))));
        Assert.Equal(new[] { 0.04, 0.05 }, Taxas(Caminho((400, 0), (60, 60), (60, 0), (80, -45), (80, 0))));
        Assert.Equal(new[] { 0.04, -1, 0.05 }, Taxas(Caminho((100, 0), (60, 60), (20, 0), (30, 40), (20, 0), (80, -45), (80, 0))));

        // A primeira virou reta: a dela fica solta e a outra nao sai do lugar.
        Assert.Equal(new[] { 0.05 }, Taxas(Caminho((222.8, 0), (80, -45), (80, 0))));
        SuperDoEixo s = SuperDoEixo.Calcular(a.With(Caminho((222.8, 0), (80, -45), (80, 0))), Nc);
        Assert.Equal(0.04, Assert.Single(s.Soltas).Taxa);

        // Duas na mesma curva: vale uma so.
        s = SuperDoEixo.Calcular(a.With(new[] { a.Events[0], ViarioSuper.Evento(ViarioSuper.Curvas(a.Path)[0], 0.02) }), Nc);
        Assert.Single(s.Curvas);
        Assert.Single(s.Soltas);
    }

    [Fact]
    public void Gravar_ler_e_inverter()
    {
        AxisInput a = Eixo(Caminho((100, 0), (60, 60), (60, 0), (80, -45), (80, 0)), Secao(50), (0, 0.0425), (1, 0.05));
        AxisEvent e = ViarioSuper.ComTransicao(a.Events[0], new(31.257, 8), null);
        Assert.Equal("EV1;Superelevacao;131.4159;1;1;60;62.8319;0;0;1;0;0.0425;31.26:8;", e.Serialize());
        Assert.True(e.Cabe);
        AxisEvent lido = AxisEvent.Parse(e.Serialize())!;
        Assert.Equal((0.0425, new TransicaoSuper(31.26, 8), (TransicaoSuper?)null, 1), (lido.Taxa, lido.Entrada!.Value, lido.Saida, lido.Side));
        Assert.Equal(e.Serialize(), lido.Serialize());
        Assert.Equal("superelevacao de 4.25%, curva de R 60 m", lido.Describe());

        // Eixo desenhado no outro sentido: os lados trocam e cada estaca fica no mesmo lugar.
        SuperDoEixo ida = SuperDoEixo.Calcular(a.With(new[] { e, a.Events[1] }), Nc);
        List<AxisEvent> virados = new() { e.Clone(), a.Events[1].Clone() };
        virados.ForEach(v => v.Inverter(a.Path.Length));
        SuperDoEixo volta = SuperDoEixo.Calcular(new AxisInput("A", a.Path.Reverse(), a.Section, null, virados), Nc);
        Assert.Equal(2, volta.Curvas.Count);
        for (double x = 0; x <= a.Path.Length; x += 1)
            Assert.Equal(ida.Caimento(1, x), volta.Caimento(-1, a.Path.Length - x), 6);
    }

    // ------------------------------------------------------------------
    // Na rede
    // ------------------------------------------------------------------

    private static ViarioRelevo Relevo(params AxisInput[] eixos) => ViarioRelevo.Calcular(ViarioEngine.Compute(eixos, new EngineSettings()),
        eixos.ToDictionary(a => a.Key, a => new Greide(new[] { (0.0, 100.0), (a.Path.Length, 100.0 + (0.01 * a.Path.Length)) }, FonteGreide.Civil)), new RelevoOpcoes());

    [Fact]
    public void Bordos_malha_e_transversal_acompanham()
    {
        AxisInput a = Eixo(Caminho((100, 0), (60, 60), (100, 0)), Secao(50, "Coletora", 9), (0, 0.04));
        CurvaDoEixo c = ViarioSuper.Curvas(a.Path)[0];

        // Transversal que chega no meio da curva, por fora.
        V2 p = a.Path.PointAt(c.Meio), n = a.Path.TangentAt(c.Meio).Left;
        AxisInput b = new("B", new GPath(new[] { Seg.Line(p, p - (n * 80)) }), Secao(30));
        ViarioRelevo r = Relevo(a, b);
        Assert.Single(r.Super("A").Curvas);
        Assert.Empty(r.Super("B").Curvas);

        double eixo = r.Eixo("A", c.Meio);
        Assert.Equal(100 + (0.01 * c.Meio), eixo, 9);
        Assert.Equal(eixo + (0.04 * 4.5), r.Linha("A", -1, EdgeLevel.Pista, c.Meio), 9);
        Assert.Equal(eixo - (0.04 * 4.5), r.Linha("A", 1, EdgeLevel.Pista, c.Meio), 9);

        // Sarjeta, meio-fio e calcada mantem os degraus deles.
        Assert.Equal(eixo + (0.04 * 4.5) - (0.10 * 0.30) + 0.15, r.Linha("A", -1, EdgeLevel.CostasMF, c.Meio), 9);

        // A transversal chega no bordo que subiu.
        Amarracao chega = Assert.Single(Assert.Single(r.Nos).Amarracoes);
        Assert.Equal(eixo + (0.04 * 4.5), chega.Elevacao, 3);
        Assert.Equal(eixo + (0.04 * 2), r.NaPrincipal(r.Nos[0], p - (n * 2)), 6);

        // Na malha, cada ponto do bordo da pista esta na conta da secao, tambem nas transicoes.
        ViarioMalha malha = ViarioMalha.Montar(r)!;
        int vistos = 0;
        double maior = 0;
        foreach (LinhaMalha linha in malha.Linhas.Where(l => l.Tipo == TipoLinhaMalha.Pista))
        {
            foreach ((V2 q, double z, _) in linha.Pontos)
            {
                (double s, V2 pe, double d) = a.Path.Project(q);
                if (Math.Abs(d - 4.5) > 1e-3 || Math.Abs(s - c.Meio) < 14)
                    continue;
                int lado = V2.Cross(a.Path.TangentAt(s), q - pe) > 0 ? 1 : -1;
                maior = Math.Max(maior, Math.Abs(z - (100 + (0.01 * s) - (4.5 * r.Super("A").Caimento(lado, s)))));
                vistos++;
            }
        }

        _out.WriteLine($"{vistos} pontos, maior diferenca {maior:0.00000} m");
        Assert.True(vistos > 60);
        Assert.True(maior < 1e-6);
        foreach (double s in r.Super("A").Estacas.Select(e => e.S))
        {
            V2 q = a.Path.PointAt(s) + (a.Path.TangentAt(s).Left * 4.5);
            Assert.True(malha.Linhas.Any(l => l.Tipo == TipoLinhaMalha.Pista && l.Pontos.Any(x => V2.Dist(x.P, q) < 0.03)), $"sem ponto na estaca {s:0.00}");
        }
    }

    [Fact]
    public void Profile_do_bordo_que_gira()
    {
        AxisInput a = Eixo(Caminho((100, 0), (60, 60), (100, 0)), Secao(50), (0, 0.04));
        SuperDoEixo s = SuperDoEixo.Calcular(a, Nc);
        foreach (int lado in new[] { 1, -1 })
        {
            GPath bordo = a.Path.Offset(lado * 3.5);
            List<Pvi> pvis = ViarioPerfis.Bordo(a.Path, bordo, x => s.Caimento(lado, x), x => 100 + (0.01 * x), s.Estacas.Select(e => e.S));
            double maior = 0;
            for (double x = 0; x <= bordo.Length; x += 0.5)
            {
                double q = a.Path.Project(bordo.PointAt(x)).S;
                maior = Math.Max(maior, Math.Abs(ViarioPerfis.Elevacao(pvis, x) - (100 + (0.01 * q) - (3.5 * s.Caimento(lado, q)))));
            }

            _out.WriteLine($"lado {lado}: {pvis.Count} PVIs, maior diferenca {maior:0.00000} m");
            Assert.InRange(pvis.Count, 6, 14);
            Assert.True(maior < 0.002, maior.ToString());
        }
    }

    [Fact]
    public void Avisos_de_norma()
    {
        List<string> De(AxisInput a) => ViarioSuper.Avisos(a, Nc).Select(h => $"{h.Nivel}: {h.Texto}").ToList();
        GPath path = Caminho((100, 0), (90, 60), (100, 0));
        Assert.Empty(De(Eixo(path, Secao(50))));
        Assert.Empty(De(Eixo(path, Secao(50), (0, 0.03))));
        Assert.Contains("Atencao: Superelevacao de 2%, R 90 m: 50 km/h pede 3%", De(Eixo(path, Secao(50), (0, 0.02))));
        Assert.Contains(De(Eixo(path, Secao(50), (0, 0.08))), t => t.StartsWith("Atencao") && t.Contains("no maximo 6%"));
        Assert.Contains(De(Eixo(Caminho((100, 0), (40, 60), (100, 0)), Secao(50), (0, 0.04))), t => t.StartsWith("Info") && t.Contains("atende ate 3"));
        AxisInput curta = Eixo(path, Secao(50), (0, 0.03));
        curta = curta.With(curta.Events.Select(e => ViarioSuper.ComTransicao(e, new(5, 5), null)).ToList());
        Assert.Contains("Info: Superelevacao de 3%, R 90 m: transicao de 10 m na entrada; 50 km/h pede 32 m", De(curta));
        Assert.Contains(De(Eixo(path, Secao(50), (0, 0.03)).With(Caminho((300, 0)))), t => t.StartsWith("Atencao") && t.Contains("sem curva"));
    }

    // ------------------------------------------------------------------
    // Escolher e mudar
    // ------------------------------------------------------------------

    /// <summary>Esquerda R 60 (100 a 162.8), 40 m de reta, direita R 50 (202.8 a 242.1), 80 m de reta.</summary>
    private static AxisInput DuasCurvas(params (int, double)[] taxas) => Eixo(Caminho((100, 0), (60, 60), (40, 0), (50, -45), (80, 0)), Secao(40), taxas);

    private static CurvaPega Curva(AxisInput a, int i) => ViarioSuper.Listar(a, Nc)[i];

    [Fact]
    public void Curva_debaixo_do_ponto()
    {
        AxisInput a = DuasCurvas((0, 0.05)), b = new("B", new GPath(new[] { Seg.Line(new V2(-50, 30), new V2(50, 30)) }), Secao());
        List<CurvaPega> curvas = ViarioSuper.Listar(a, Nc);
        Assert.Equal(new double?[] { 0.05, null }, curvas.Select(c => c.Super?.Taxa));
        Assert.Equal(new[] { 0.05, 0.03 }, curvas.Select(c => c.Taxa));

        V2 Em(double s, double lado) => a.Path.PointAt(s) + (a.Path.TangentAt(s).Left * lado);
        CurvaPega? Pega(V2 p, double adiante = 0) => ViarioSuper.Pegar(new[] { b, a }, p, 0.5, adiante, Nc);
        Assert.Equal(curvas[0].Curva, Pega(Em(130, 4))!.Curva);
        Assert.Equal(curvas[1].Curva, Pega(Em(220, -6))!.Curva);
        Assert.Null(Pega(Em(130, 9)));      // fora da via
        Assert.Null(Pega(Em(95, 0)));       // na reta
        Assert.Equal(curvas[0].Curva, Pega(Em(95, 0), 10)!.Curva);
        Assert.Null(Pega(new V2(0, 30)));   // via sem curva
    }

    [Fact]
    public void Mudar_a_taxa_guarda_a_transicao()
    {
        CurvaPega c = Curva(DuasCurvas(), 0);
        Assert.Null(ViarioSuper.ComTaxa(c, 0));
        AxisEvent quatro = ViarioSuper.ComTaxa(c, 0.04)!;
        Assert.Equal((0.04, (TransicaoSuper?)null, (TransicaoSuper?)null), (quatro.Taxa, quatro.Entrada, quatro.Saida));
        Assert.Equal(ViarioSuper.TaxaMaxima, ViarioSuper.ComTaxa(c, 0.5)!.Taxa);

        CurvaPega digitada = ViarioSuper.Com(c, ViarioSuper.ComTransicao(quatro, new(20, 5), null));
        Assert.Equal((20, 5), (digitada.Super!.Entrada.Fora, digitada.Super.Entrada.Dentro));
        AxisEvent seis = ViarioSuper.ComTaxa(digitada, 0.06)!;
        Assert.Equal((0.06, new TransicaoSuper(20, 5), (TransicaoSuper?)null), (seis.Taxa, seis.Entrada!.Value, seis.Saida));
        Assert.Null(ViarioSuper.Com(digitada, null).Super);
        Assert.Equal(c.Curva, ViarioSuper.Com(digitada, null).Curva);
    }

    [Fact]
    public void Arrastar_a_transicao()
    {
        AxisInput a = DuasCurvas((0, 0.04));
        CurvaPega c = Curva(a, 0);
        V2 Em(double s, double lado = 4) => a.Path.PointAt(s) + (a.Path.TangentAt(s).Left * lado);
        SuperDaCurva Levar(PontaSuper ponta, V2 p) => ViarioSuper.Com(c, ViarioSuper.ComPonta(c, ponta, p)).Super!;

        // De meio em meio metro, contados da ponta da curva; a saida continua automatica.
        SuperDaCurva s = Levar(PontaSuper.Inicio, Em(100 - 17.2));
        Assert.Equal((17, c.Super!.Entrada.Dentro), (s.Entrada.Fora, s.Entrada.Dentro));
        Assert.Null(s.Evento.Saida);
        Assert.Equal(6.5, Levar(PontaSuper.CheiaDe, Em(106.4)).Entrada.Dentro);
        s = Levar(PontaSuper.CheiaAte, Em(c.Curva.S1 - 9.1));
        Assert.Equal((9, c.Super.Saida.Fora), (s.Saida.Dentro, s.Saida.Fora));
        Assert.Null(s.Evento.Entrada);
        Assert.Equal(25, Levar(PontaSuper.Fim, Em(c.Curva.S1 + 25.1, -7)).Saida.Fora);

        // Para dentro da curva, para la da curva vizinha ou da metade dela: para no limite.
        Assert.Equal(0, Levar(PontaSuper.Inicio, Em(120)).Entrada.Fora);
        Assert.Equal(40, Levar(PontaSuper.Fim, Em(230)).Saida.Fora);
        Assert.Equal(c.Curva.Comprimento / 2, Levar(PontaSuper.CheiaDe, Em(160)).Entrada.Dentro, 2);
        Assert.Equal(100, ViarioSuper.ComMedida(c, PontaSuper.Inicio, 999).Entrada!.Value.Fora);
        Assert.Equal(12.34, ViarioSuper.MedidaDa(ViarioSuper.Com(c, ViarioSuper.ComMedida(c, PontaSuper.Fim, 12.34)).Super!, PontaSuper.Fim));
    }

    [Fact]
    public void Ponta_emendada_com_a_vizinha()
    {
        AxisInput a = DuasCurvas((0, 0.04), (1, 0.04));
        SuperDoEixo super = SuperDoEixo.Calcular(a, Nc);
        bool[] De(int i) => Enum.GetValues<PontaSuper>().Select(p => ViarioSuper.Emendada(super, super.Curvas[i], p)).ToArray();
        Assert.True(super.Curvas[0].Fim > super.Curvas[1].Inicio);
        Assert.Equal(new[] { false, false, false, true }, De(0));
        Assert.Equal(new[] { true, false, false, false }, De(1));

        // Puxadas para longe uma da outra, a secao volta ao normal entre elas.
        CurvaPega c = Curva(a, 0);
        a = a.With(new[] { ViarioSuper.ComMedida(c, PontaSuper.Fim, 5), ViarioSuper.ComMedida(Curva(a, 1), PontaSuper.Inicio, 5) });
        super = SuperDoEixo.Calcular(a, Nc);
        Assert.DoesNotContain(true, De(0).Concat(De(1)));
        Assert.Equal(Nc, super.Caimento(1, c.Curva.S1 + 20), 9);
    }

    [Fact]
    public void Textos_da_curva()
    {
        CurvaPega sem = Curva(DuasCurvas(), 0), com = Curva(DuasCurvas((0, 0.045)), 0);
        Assert.Equal("Sem superelevacao   R 60   40 km/h pede 3%", ViarioSuper.Rotulo(sem));
        Assert.Equal("Superelevacao 4.5%   R 60   40 km/h pede 3%", ViarioSuper.Rotulo(com));

        // R 63 para cima, 40 km/h passa com o caimento normal; abaixo de R 47, nem os 4% da cidade bastam.
        string Norma(double raio) => ViarioSuper.Norma(Curva(Eixo(Caminho((100, 0), (raio, 60), (100, 0)), Secao(40)), 0));
        Assert.Equal(new[] { "40 km/h dispensa", "40 km/h pede 3%", "40 km/h pede 4%", "40 km/h pede mais de 4%" }, new double[] { 63, 62, 47, 46 }.Select(Norma));
        Assert.Equal("Curva de R 60 m a esquerda sem superelevacao: caimento normal de 3%.", ViarioSuper.Contar(sem));
        Assert.Equal("End normal crown   10 m antes da curva", ViarioSuper.Rotulo(ViarioSuper.Com(com, ViarioSuper.ComMedida(com, PontaSuper.Inicio, 10)).Super!, PontaSuper.Inicio));
        Assert.StartsWith("Superelevacao de 4.5% na curva de R 60 m a esquerda, transicao de ", ViarioSuper.Contar(com));
    }

    // ------------------------------------------------------------------
    // Vista 3D e corte
    // ------------------------------------------------------------------

    [Fact]
    public void Previa_no_3D_sem_refazer_a_planta()
    {
        AxisInput a = DuasCurvas();
        ViarioResult rede = ViarioEngine.Compute(new[] { a }, new EngineSettings());
        CurvaPega c = Curva(rede.Axes[0], 0);
        AxisEvent novo = ViarioSuper.ComTaxa(c, 0.04)!;
        ViarioResult previa = rede.ComSuper("A", null, novo);
        Assert.Empty(rede.Axes[0].Events);
        Assert.Same(novo, Assert.Single(previa.Axes[0].Events));
        Assert.Same(rede.Lines, previa.Lines);
        Assert.Same(previa.Axes, previa.ComSuper("A", novo, null).Axes.Count == 1 ? previa.Axes : null);
        Assert.Empty(previa.ComSuper("A", novo, null).Axes[0].Events);

        // A camera vai para a curva que mudou, e so quando ela mudou.
        Assert.Null(Foco3D.Superelevada(rede, rede));
        Assert.Null(Foco3D.Superelevada(previa, previa));
        Box2 foco = Foco3D.Superelevada(rede, previa)!.Value;
        V2 meio = a.Path.PointAt(c.Curva.Meio);
        Assert.True(foco.Intersects(Box2.Empty.Add(meio)) && foco.MaxX - foco.MinX < 160, foco.ToString());

        // No meio da curva, os caimentos dos dois lados: 4%, os dois para dentro dela.
        ViarioRelevo relevo = ViarioRelevo.Calcular(previa, null, new RelevoOpcoes());
        List<Rotulo3D> rotulos = Rede3D.Montar(relevo, new OpcoesCena(), new SignageOptions(), null)!.Rotulos.Where(r => r.Tipo == TipoRotulo.Caimento && V2.Dist(r.P, meio) < 5).ToList();
        Assert.Equal(new[] { "4.0%", "4.0%" }, rotulos.Select(r => r.Texto));
        V2 dentro = a.Path.TangentAt(c.Curva.Meio).Left;
        Assert.All(rotulos, r => Assert.True(V2.Dot(r.Desce!.Value, dentro) > 0.99));

        // As alcas ficam no bordo de fora.
        V2 bordo = relevo.Lugar("A", c.Curva.Fora, EdgeLevel.Pista, c.Curva.Meio);
        Assert.Equal(0, V2.Dist(bordo, meio - (dentro * 3.5)), 6);
        Assert.Equal(0.04 * 3.5, relevo.Linha("A", c.Curva.Fora, EdgeLevel.Pista, c.Curva.Meio), 9);
    }

    [Fact]
    public void Corte_inclina_com_a_pista()
    {
        PerfilVia via = ViarioCorte.Nominal(Secao());
        PerfilDesenho De((double, double)? caimentos) => PerfilDesenho.Montar(via, 600, 240, new PerfilOpcoes { Caimentos = caimentos });
        PerfilDesenho plano = De(null), curva = De((0.04, -0.04)), normal = De((0.03, 0.03));

        // Altura do topo da pista perto de cada bordo: reta do asfalto que passa por ali.
        double Altura(PerfilDesenho d, double afastamento)
        {
            double x = d.Px(afastamento);
            return d.Tracos.OfType<TracoReta>().Where(r => r.Espessura == 1.4 && Math.Min(r.X1, r.X2) < x && Math.Max(r.X1, r.X2) > x)
                .Select(r => r.Y1 + ((r.Y2 - r.Y1) * (x - r.X1) / (r.X2 - r.X1))).Min();
        }

        Assert.Equal(Altura(plano, -3.4), Altura(plano, 3.4), 6);
        Assert.Equal(2 * 9 * 3.4 / 3.5, Altura(curva, -3.4) - Altura(curva, 3.4), 3);     // vira a esquerda: o lado direito sobe
        Assert.Equal(Altura(normal, -3.4), Altura(normal, 3.4), 6);
        Assert.True(Altura(normal, 3.4) > Altura(normal, 0.05));

        string[] Textos(PerfilDesenho d) => d.Tracos.OfType<TracoTexto>().Select(t => t.Texto).Where(t => t.Contains('%')).ToArray();
        Assert.Empty(Textos(plano));
        Assert.Equal(new[] { "\u2190 4%", "\u2190 4%" }, Textos(curva));
        Assert.Equal(new[] { "\u2190 3%", "3% \u2192" }, Textos(normal));
    }
}
