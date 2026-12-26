using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Elevacoes da rede (greide, encontro no bordo ou no eixo, curb returns) e malha 3D.</summary>
public class MalhaTests
{
    private readonly ITestOutputHelper _out;

    public MalhaTests(ITestOutputHelper output) => _out = output;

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

    private static Dictionary<string, Greide> Terreno(IEnumerable<AxisInput> eixos, Func<V2, double> z) =>
        eixos.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => z(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!);

    private static double Ladeira(V2 p) => 180.0 + (0.03 * p.X) + (0.04 * p.Y);

    private static (ViarioRelevo Relevo, ViarioMalha Malha) Montar(List<AxisInput> eixos, RelevoOpcoes? op = null, Box2? janela = null, bool plano = false)
    {
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, plano ? null : Terreno(eixos, Ladeira), op ?? new RelevoOpcoes());
        ViarioMalha malha = ViarioMalha.Montar(relevo, janela)!;
        Assert.Equal(0, malha.Falhas);
        return (relevo, malha);
    }

    // ------------------------------------------------------------------
    // Encontro dos greides
    // ------------------------------------------------------------------

    [Fact]
    public void T_no_bordo_mantem_a_secao_da_principal()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos);
        NoVertical no = Assert.Single(relevo.Nos);
        Assert.Equal(("A", "A", LigacaoNo.Bordo), (no.Principal, no.Par, no.Ligacao));

        // O eixo de B encontra o bordo da pista de A (5 m) na elevacao dele: greide de A menos 3% de 5 m.
        Amarracao a = Assert.Single(no.Amarracoes);
        Assert.Equal(5.0, a.Estaca, 3);
        Assert.Equal(182.4 - 0.15, a.Elevacao, 3);
        Assert.Equal(a.Elevacao, relevo.Eixo("B", a.Estaca), 3);

        // Longe do encontro, B segue o greide dela; e a pista de A nao muda na boca.
        Assert.Equal(Ladeira(new V2(80, -40)), relevo.Eixo("B", 40), 2);
        foreach (double x in new[] { 60.0, 80.0, 100.0 })
        {
            Assert.Equal(Ladeira(new V2(x, 0)), malha.Elevacao(new V2(x, 0))!.Value, 2);
            Assert.Equal(Ladeira(new V2(x, 0)) - 0.09, malha.Elevacao(new V2(x, 3))!.Value, 2);
            Assert.Equal(Ladeira(new V2(x, 0)) - 0.09, malha.Elevacao(new V2(x, -3))!.Value, 2);
        }
    }

    [Fact]
    public void T_no_eixo_leva_a_transversal_ate_o_coroamento()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos, new RelevoOpcoes { Ligacao = LigacaoNo.Eixo });
        Amarracao a = Assert.Single(relevo.Nos[0].Amarracoes);
        Assert.False(a.NoBordo);
        Assert.Equal(182.4, a.Elevacao, 3);

        // Sobre o eixo de B a pista sobe direto ate o eixo de A, sem a queda para o bordo.
        Assert.Equal(relevo.Eixo("B", 3), malha.Elevacao(new V2(80, -3))!.Value, 3);
        Assert.Equal(Ladeira(new V2(80, 0)) - 0.09, malha.Elevacao(new V2(80, 3))!.Value, 2);
    }

    [Fact]
    public void Principal_automatica_e_escolhida_a_mao()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 200, 0, Local), Reta("B", 100, -80, 100, 80, Arterial) };
        (ViarioRelevo relevo, _) = Montar(eixos);
        Assert.Equal("B", relevo.Nos[0].Principal);
        Assert.Equal(2, relevo.Nos[0].Amarracoes.Count);
        Assert.All(relevo.Nos[0].Amarracoes, x => Assert.Equal("A", x.Eixo));

        // Os dois lados da arterial: canteiro de 3 m + 7 m de pista por sentido.
        Assert.Equal(new[] { 91.5, 108.5 }, relevo.Nos[0].Amarracoes.Select(x => Math.Round(x.Estaca, 3)).OrderBy(x => x).ToArray());

        string chave = relevo.Nos[0].Chave;
        RelevoOpcoes op = new() { Nos = { [chave] = new NoRelevo("A", LigacaoNo.Eixo) } };
        (relevo, _) = Montar(eixos, op);
        Assert.Equal(("A", LigacaoNo.Eixo), (relevo.Nos[0].Principal, relevo.Nos[0].Ligacao));
        Assert.All(relevo.Nos[0].Amarracoes, x => Assert.Equal("B", x.Eixo));
    }

    [Fact]
    public void Rua_desenhada_em_dois_pedacos_continua_principal()
    {
        List<AxisInput> eixos = new()
        {
            Reta("A1", 0, 0, 80, 0, Coletora), Reta("A2", 80, 0, 160, 4, Coletora), Reta("B", 80, 0, 80, -70, Local)
        };
        (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos);
        NoVertical no = Assert.Single(relevo.Nos);
        Assert.True(no.Continua);
        Assert.Equal(new[] { "A1", "A2" }, new[] { no.Principal, no.Par }.OrderBy(x => x).ToArray());
        Assert.Equal(LigacaoNo.Bordo, no.Ligacao);
        Amarracao b = no.Amarracoes.Single(x => x.Eixo == "B");
        Assert.True(b.NoBordo);
        Assert.InRange(b.Estaca, 4.9, 5.1);
        Assert.Equal(0, malha.Desencontros);
    }

    [Fact]
    public void Greide_de_projeto_que_ja_chega_certo_nao_muda()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) };
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        Dictionary<string, Greide> greides = new()
        {
            ["A"] = new Greide(new[] { (0.0, 100.0), (160.0, 100.0) }, FonteGreide.Civil),
            ["B"] = new Greide(new[] { (5.0, 99.85), (70.0, 97.9) }, FonteGreide.Civil)
        };
        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, greides, new RelevoOpcoes());
        Amarracao a = Assert.Single(relevo.Nos[0].Amarracoes);
        Assert.Equal(0.0, a.Ajuste, 6);
        Assert.Equal(-0.03, relevo.RampaDeChegada(a), 4);
    }

    [Fact]
    public void Eixo_sem_greide_segue_os_vizinhos()
    {
        // So A tem greide; B e C recebem dela e C nao toca em A.
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Local), Reta("B", 80, 0, 80, -90, Local), Reta("C", 0, -90, 160, -90, Local) };
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        ViarioRelevo relevo = ViarioRelevo.Calcular(rede,
            new Dictionary<string, Greide> { ["A"] = new(new[] { (0.0, 50.0), (160.0, 58.0) }, FonteGreide.Civil) }, new RelevoOpcoes());
        Assert.Equal(FonteGreide.Vizinhos, relevo.GreideDe("C").Fonte);
        Assert.InRange(relevo.Eixo("C", 80), 53.8, 54.05);
        Assert.InRange(relevo.Eixo("B", 45), 53.8, 54.05);
    }

    [Fact]
    public void Terreno_suavizado_guarda_as_pontas_e_tira_o_ruido()
    {
        Random rnd = new(1);
        Greide g = Greide.DoTerreno(s => s is > 60 and < 80 ? null : 100 + (0.05 * s) + ((rnd.NextDouble() - 0.5) * 0.4), 200, false)!;
        double maior = 0;
        for (double s = 0; s <= 196; s += 4)
        {
            Assert.InRange(g.Em(s) - (100 + (0.05 * s)), -0.25, 0.25);
            maior = Math.Max(maior, Math.Abs(g.Em(s + 4) - g.Em(s) - 0.2));
        }

        Assert.True(maior < 0.06, $"rampa ainda aos saltos: {maior:0.000}");
        Assert.Null(Greide.DoTerreno(_ => null, 200, false));
    }

    // ------------------------------------------------------------------
    // Curb returns
    // ------------------------------------------------------------------

    [Fact]
    public void Curb_return_sai_e_chega_na_rampa_das_vias_e_o_degrau_nao_varia()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 160, 0, Local), Reta("B", 80, 0, 80, -70, Local) };
        (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos);
        List<VoltaVertical> faces = relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF).ToList();
        Assert.Equal(2, faces.Count);
        foreach (VoltaVertical face in faces)
        {
            VoltaVertical costas = relevo.Voltas.Single(v => v.Volta.Key == face.Volta.Key && v.Volta.Level == EdgeLevel.CostasMF);
            for (double u = 0; u <= 1; u += 0.125)
                Assert.Equal(0.15, costas.Em(u) - face.Em(u), 3);

            // Continua a linha da via A: mesma elevacao e mesma rampa na tangencia.
            TurnPiece t = face.Volta;
            Assert.Equal(relevo.Linha(t.AxisA, t.SideA, t.Level, face.EstacaA), face.Em(0), 6);
            double antes = (relevo.Linha(t.AxisA, t.SideA, t.Level, face.EstacaA) - relevo.Linha(t.AxisA, t.SideA, t.Level, face.EstacaA + (t.DirA * 0.5))) / 0.5;
            double depois = (face.Em(0.01) - face.Em(0)) / (0.01 * t.Seg!.Length);
            Assert.Equal(antes, depois, 2);
        }

        Assert.Equal(0, malha.Desencontros);
    }

    [Fact]
    public void Ponto_baixo_no_meio_do_curb_return()
    {
        // A desce para o cruzamento e B tambem: a agua fica presa na esquina.
        VoltaVertical v = new() { Z0 = 10.0, Z1 = 10.0, M0 = -0.4, M1 = 0.4 };
        double u = Assert.NotNull(v.PontoBaixo());
        Assert.Equal(0.5, u, 6);
        Assert.Equal(9.9, v.Em(u), 6);
        Assert.Null(new VoltaVertical { Z0 = 10.0, Z1 = 9.0, M0 = -1.0, M1 = -1.0 }.PontoBaixo());
    }

    // ------------------------------------------------------------------
    // Malha
    // ------------------------------------------------------------------

    [Fact]
    public void Rua_sozinha_tem_as_areas_da_secao()
    {
        (_, ViarioMalha malha) = Montar(new List<AxisInput> { Reta("A", 0, 0, 100, 0, Coletora) }, plano: true);
        Dictionary<MaterialMalha, double> areas = Areas(malha);
        Assert.Equal(1000.0, areas[MaterialMalha.Asfalto], 3);
        Assert.Equal(90.0, areas[MaterialMalha.Sarjeta], 3);
        Assert.Equal(30.0, areas[MaterialMalha.MeioFio], 3);
        Assert.Equal(600.0, areas[MaterialMalha.Calcada], 3);
        Assert.False(areas.ContainsKey(MaterialMalha.Canteiro));

        // Plana: eixo em zero, 3% na pista, 10% na sarjeta, meio-fio de 15 cm, 2% na calcada.
        double sarjeta = -(0.03 * 5) - (0.10 * 0.45);
        Assert.Equal(0.0, malha.Elevacao(new V2(50, 0))!.Value, 6);
        Assert.Equal(-0.15, malha.Elevacao(new V2(51, 5.0))!.Value, 6);
        Assert.Equal(sarjeta + 0.15, malha.Elevacao(new V2(51, 5.5))!.Value, 6);
        Assert.Equal(sarjeta + 0.15 + (0.02 * 3), malha.Elevacao(new V2(51, 8.599))!.Value, 3);
        Assert.Null(malha.Elevacao(new V2(50, 9)));
        Assert.Equal(200.0, malha.Degraus().Sum(d => V2.Dist(malha.Triangulos.Ponto(d.A), malha.Triangulos.Ponto(d.B))), 3);
    }

    [Fact]
    public void Malha_passa_pelas_dobras_do_greide()
    {
        // Na A, uma rampa que muda sem curva vertical, fora do passo da malha, e uma curva vertical curta. A B sai dela com
        // um greide 1,6 m mais alto.
        AxisInput a = Reta("A", 0, 0, 200, 0, Coletora), b = Reta("B", 130, 0, 130, -80, Local);
        ViarioResult rede = ViarioEngine.Compute(new[] { a, b }, new EngineSettings());
        Dictionary<string, Greide> greides = new()
        {
            ["A"] = ViarioPerfis.ParaGreide(new Pvi[] { new(0, 100), new(42.3, 101.6), new(88.7, 99.2, 4, 4), new(200, 101) }, 200)!,
            ["B"] = ViarioPerfis.ParaGreide(new Pvi[] { new(0, 101.5), new(80, 102.4) }, 80)!
        };
        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, greides, new RelevoOpcoes());
        ViarioMalha malha = ViarioMalha.Montar(relevo)!;
        Assert.Equal((0, 0), (malha.Falhas, malha.Desencontros));
        Assert.Equal(101.6, malha.Elevacao(new V2(42.3, 0))!.Value, 4);
        Assert.True(Math.Abs(relevo.Nos[0].Amarracoes[0].Ajuste) > 1.5);

        foreach (AxisInput eixo in new[] { a, b })
        {
            int vistos = 0;
            foreach (LinePiece bordo in rede.Pieces.Where(p => p.AxisKey == eixo.Key && p.Level == EdgeLevel.Pista))
            {
                for (double u = 0.15; u < bordo.Segs.Sum(s => s.Length); u += 0.3, vistos++)
                {
                    V2 p = new GPath(bordo.Segs).PointAt(u);
                    double s = eixo.Path.Project(p).S, quer = relevo.Linha(eixo.Key, bordo.Side, EdgeLevel.Pista, s);
                    Assert.True(Math.Abs(malha.Elevacao(p)!.Value - quer) < 0.0055, $"{eixo.Key} na {s:0.0}: malha {malha.Elevacao(p):0.0000}, greide {quer:0.0000}");
                }
            }

            Assert.True(vistos > 300, $"{eixo.Key}: {vistos} pontos");
        }
    }

    private static Dictionary<MaterialMalha, double> Areas(ViarioMalha malha)
    {
        Dictionary<MaterialMalha, double> areas = new();
        Triangulacao t = malha.Triangulos;
        for (int i = 0; i < t.Triangulos; i++)
        {
            if (!ViarioMalha.DaVia(malha.Materiais[i]))
                continue;
            (int a, int b, int c) = t.Triangulo(i);
            areas[malha.Materiais[i]] = areas.GetValueOrDefault(malha.Materiais[i]) + (V2.Cross(t.Ponto(b) - t.Ponto(a), t.Ponto(c) - t.Ponto(a)) / 2.0);
        }

        return areas;
    }

    [Fact]
    public void Rotatoria_tem_miolo_e_cai_para_fora()
    {
        List<AxisInput> eixos = new() { Circulo("R", 0, 0, 16, Local), Reta("A", -100, 0, -16, 0, Coletora), Reta("B", 16, 0, 100, 10, Coletora) };
        (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos, plano: true);
        Assert.All(relevo.Nos, n => Assert.Equal("R", n.Principal));
        Assert.Equal(MaterialMalha.Canteiro, malha.Materiais[malha.Triangulos.Localizar(new V2(0.5, 0.5))]);
        V2 dentro = V2.FromAngle(1.7) * 13.0, fora = V2.FromAngle(1.7) * 19.0;
        Assert.True(malha.Elevacao(dentro) > 0.05 && malha.Elevacao(fora) < -0.05);
    }

    /// <summary>
    /// Redes ao acaso (as mesmas familias da secao por faixas): nenhum material vaza. Ponto na pista de algum eixo
    /// tem de cair em pista, sarjeta, canteiro ou ilha; ponto longe de todos os eixos, fora da via.
    /// </summary>
    [Fact]
    public void Redes_ao_acaso_nao_vazam()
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
        int pontos = 0, erros = 0, desencontros = 0, abertas = 0;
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
            ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
            ViarioRelevo relevo = ViarioRelevo.Calcular(rede, Terreno(eixos, Ladeira), new RelevoOpcoes { Ligacao = caso % 2 == 0 ? LigacaoNo.Bordo : LigacaoNo.Eixo });
            ViarioMalha malha = ViarioMalha.Montar(relevo)!;
            Assert.Equal(0, malha.Falhas);
            desencontros += malha.Desencontros;
            foreach ((V2 p, double area) in malha.Abertas)
                _out.WriteLine($"caso {caso}: contorno aberto em ({p.X:0.00}; {p.Y:0.00}), {area:0.000} m2; {eixos[0].Section.Id} {eixos[1].Section.Id} {eixos[2].Section.Id} {eixos[3].Section.Id}");
            abertas += malha.Abertas.Count;
            for (int i = 0; i < 1500; i++)
            {
                V2 p = new(-60 + (rnd.NextDouble() * (l + 200)), -110 + (rnd.NextDouble() * 220));
                double folga = double.MaxValue, naPista = double.MaxValue;
                foreach (AxisInput axis in eixos)
                {
                    (double s, V2 q, double d) = axis.Path.Project(p);
                    bool ponta = !axis.Path.Closed && (s < 0.01 || s > axis.Path.Length - 0.01);
                    folga = Math.Min(folga, d - axis.Section.EdgeOffset(EdgeLevel.Alinhamento) - (caso % 3 == 0 ? 3.2 : 0));
                    if (!ponta)
                        naPista = Math.Min(naPista, d - axis.Section.EdgeOffset(EdgeLevel.Pista));
                }

                MaterialMalha m = malha.Materiais[malha.Triangulos.Localizar(p)];
                bool certo = naPista < -0.05 ? m is MaterialMalha.Asfalto or MaterialMalha.Sarjeta or MaterialMalha.Canteiro or MaterialMalha.Ilha or MaterialMalha.MeioFio
                    : folga <= 25 || !ViarioMalha.DaVia(m);
                pontos++;
                if (!certo)
                {
                    erros++;
                    if (erros < 12)
                        _out.WriteLine($"caso {caso}: {p} saiu {m} (na pista {naPista:0.00}, folga {folga:0.00})");
                }
            }
        }

        _out.WriteLine($"{erros} erros em {pontos} pontos, {desencontros} desencontros, {abertas} contornos abertos");
        Assert.Equal(0, erros);
        Assert.Equal(0, abertas);
    }

    [Fact]
    public void Faixa_que_so_uma_via_tem_afina_ate_sumir_na_outra()
    {
        // Todas as combinacoes de sarjeta, meio-fio e calcada (com e sem) nas duas vias, em cruzamento obliquo e em T
        // com a outra via em curva.
        static RoadSection Secao(string id, int faixas, double raio) => new()
        {
            Id = id, Pista = 7.0, Raio = raio,
            Sarjeta = (faixas & 1) != 0 ? 0.45 : 0, MeioFio = (faixas & 2) != 0 ? 0.15 : 0, Calcada = (faixas & 4) != 0 ? 2.5 : 0
        };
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
                (ViarioRelevo relevo, ViarioMalha malha) = Montar(eixos);
                foreach ((V2 p, double area) in malha.Abertas)
                    _out.WriteLine($"faixas {a} x {b}: contorno aberto em ({p.X:0.00}; {p.Y:0.00}), {area:0.0000} m2");
                Assert.Empty(malha.Abertas);

                // A meio caminho das duas tangencias, na via sem calcada, ainda ha a ponta da calcada da outra.
                if (a != 7 || b != 3)
                    continue;
                foreach (IGrouping<string, VoltaVertical> esquina in relevo.Voltas.Where(v => v.Volta.AxisB == "B").GroupBy(v => v.Volta.Key))
                {
                    V2 costas = esquina.First(v => v.Volta.Level == EdgeLevel.CostasMF).Volta.Seg!.PointAt(0.9);
                    V2 alinhamento = esquina.First(v => v.Volta.Level == EdgeLevel.Alinhamento).Volta.Seg!.Closest(costas).Point;
                    V2 meio = (costas + alinhamento) / 2.0;
                    Assert.Equal(MaterialMalha.Calcada, malha.Materiais[malha.Triangulos.Localizar(meio)]);
                }
            }
        }
    }

    [Fact]
    public void Janela_corta_as_vias_e_mantem_a_intersecao_inteira()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 900, 0, Arterial), Reta("B", 300, -80, 300, 80, Local), Reta("C", 700, -80, 700, 80, Local) };
        (_, ViarioMalha toda) = Montar(eixos);
        (_, ViarioMalha malha) = Montar(eixos, janela: new Box2(280, -20, 305, 20));
        Assert.True(malha.Triangulos.Vertices < toda.Triangulos.Vertices / 2);
        for (double x = 280.03; x <= 320; x += 1.7)
        {
            for (double y = -25.02; y <= 25; y += 1.3)
            {
                double? a = toda.Elevacao(new V2(x, y)), b = malha.Elevacao(new V2(x, y));
                Assert.Equal(a.HasValue, b.HasValue);
                if (a is double za && b is double zb)
                    Assert.True(Math.Abs(za - zb) < 0.01, $"({x:0.0}; {y:0.0}): {za:0.000} na rede toda, {zb:0.000} na janela, {toda.Materiais[toda.Triangulos.Localizar(new V2(x, y))]}/{malha.Materiais[malha.Triangulos.Localizar(new V2(x, y))]}");
            }
        }

        Assert.Null(malha.Elevacao(new V2(700, 5)));
    }

    [Fact]
    public void Desenho_mostra_o_que_esta_sob_o_cursor()
    {
        (_, ViarioMalha malha) = Montar(new List<AxisInput> { Reta("A", 0, 0, 160, 0, Coletora), Reta("B", 80, 0, 80, -70, Local) });
        Cena3D cena = ViarioCena3D.Montar(malha, new OpcoesCena { Malha = true, Curvas = true });
        foreach (bool perspectiva in new[] { true, false })
        {
            Camera3D cam = new() { Altura = 40, Perspectiva = perspectiva, X = 80 - cena.Origem.X, Y = -5 - cena.Origem.Y };
            cam.Z = malha.Elevacao(new V2(80, -5))!.Value - cena.Base;
            Quadro3D quadro = new();
            quadro.Desenhar(cena, cam, 400, 300, 2);
            (int dono, double x, double y, double z) = Assert.NotNull(quadro.Sob(200, 150));
            Assert.Equal(MaterialMalha.Asfalto, malha.Materiais[dono]);
            V2 p = new V2(x, y) + cena.Origem;
            Assert.InRange(V2.Dist(p, new V2(80, -5)), 0, 0.3);
            Assert.Equal(malha.Elevacao(p)!.Value, z + cena.Base, 2);
            (double px, double py, bool visivel) = Assert.NotNull(quadro.NaImagem(x, y, z));
            Assert.InRange(Math.Abs(px - 200) + Math.Abs(py - 150), 0, 1.0);
            Assert.True(visivel);
            Assert.Null(quadro.Sob(5, 5));
        }
    }

    [Fact]
    public void Cursor_na_face_do_meio_fio_e_na_pintura_continua_na_via()
    {
        // Ate a 2.229.0 a face em pe do meio-fio e a faixa pintada nao tinham dono: com o cursor nelas a vista nao achava a via.
        (_, ViarioMalha malha) = Montar(new List<AxisInput> { Reta("A", 0, 0, 100, 0, Coletora) }, plano: true);
        foreach ((int a, int b, int alto) in malha.Degraus())
        {
            Assert.Equal(MaterialMalha.MeioFio, malha.Materiais[alto]);
            (int u, int v, int w) = malha.Triangulos.Triangulo(alto);
            Assert.Contains(a, new[] { u, v, w });
            Assert.Contains(b, new[] { u, v, w });
        }

        List<MarkLine> pintura = new() { new MarkLine(new List<Seg> { Seg.Line(new V2(10, 0), new V2(90, 0)) }, 0.12, true, "eixo") };
        Cena3D cena = ViarioCena3D.Montar(malha, new OpcoesCena(), pintura);
        Quadro3D quadro = new();

        // Do sul, com a vista bem deitada, a face do meio-fio do lado norte (y = 5,45, de -0,195 a -0,045) fica de frente.
        Camera3D deitada = new() { Altura = 3, Perspectiva = false, Giro = 0, Inclinacao = 10 * Math.PI / 180, X = 50 - cena.Origem.X, Y = 5.45 - cena.Origem.Y, Z = -0.12 - cena.Base };
        quadro.Desenhar(cena, deitada, 400, 300, 2);
        (int dono, double x, double y, double z) = Assert.NotNull(quadro.Sob(200, 150));
        Assert.Equal(MaterialMalha.MeioFio, malha.Materiais[dono]);
        Assert.Equal(50.0, x + cena.Origem.X, 1);
        Assert.Equal(5.45, y + cena.Origem.Y, 2);
        Assert.InRange(z + cena.Base, -0.195, -0.045);

        // De cima, no meio da faixa pintada do eixo: o dono e o asfalto debaixo dela.
        Camera3D deCima = new() { Altura = 3, Perspectiva = false, Giro = 0, Inclinacao = Math.PI / 2, X = 50 - cena.Origem.X, Y = -cena.Origem.Y, Z = -cena.Base };
        quadro.Desenhar(cena, deCima, 400, 300, 2);
        (dono, x, y, z) = Assert.NotNull(quadro.Sob(200, 150));
        Assert.Equal(MaterialMalha.Asfalto, malha.Materiais[dono]);
        Assert.InRange(V2.Dist(new V2(x, y) + cena.Origem, new V2(50, 0)), 0, 0.02);
        Assert.NotEqual(quadro.Pixels[(150 * 400) + 200], quadro.Pixels[(100 * 400) + 200]);
    }
}
