using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Meio-fio com pontos arrastados: concordancias, linhas paralelas, afastamento por estaca, esquinas e malha 3D.</summary>
public class ContornoTests
{
    private readonly ITestOutputHelper _out;

    public ContornoTests(ITestOutputHelper output) => _out = output;

    private static readonly RoadSection Local = new()
    {
        Id = "L", Name = "Local", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static readonly RoadSection Coletora = new()
    {
        Id = "C", Name = "Coletora", Tipo = "Coletora", Pista = 10.0, Faixas = 2, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 3.0, Raio = 8.0
    };

    private static AxisEvent Pontos(double s, int lado, params (double U, double Largura)[] pontos) =>
        new AxisEvent { Kind = AxisEventKind.Pontos, S = s, Side = lado }.ComPontos(pontos.Select(p => new PontoBordo(p.U, p.Largura, AxisEvent.RaioDoPonto)));

    private static AxisInput Eixo(string key, RoadSection section, IEnumerable<Seg> segs, params AxisEvent[] eventos) =>
        new(key, new GPath(segs), section, null, eventos);

    private static AxisInput Reta(string key, double x0, double y0, double x1, double y1, RoadSection section, params AxisEvent[] eventos) =>
        Eixo(key, section, new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }, eventos);

    private static Seg[] Circulo(double cx, double cy, double r)
    {
        double b = Math.Tan(Math.PI / 8.0);
        V2 e = new(cx + r, cy), n = new(cx, cy + r), w = new(cx - r, cy), s = new(cx, cy - r);
        return new[] { new Seg(e, n, b), new Seg(n, w, b), new Seg(w, s, b), new Seg(s, e, b) };
    }

    private static ViarioResult Rede(params AxisInput[] eixos) => ViarioEngine.Compute(eixos, new EngineSettings());

    /// <summary>As linhas de um lado sao continuas e o afastamento de cada estaca e o ponto em que a perpendicular as corta.</summary>
    private void Conferir(ViarioResult rede, AxisInput axis, int lado, double tolerancia = 1e-6)
    {
        foreach (EdgeLevel level in ViarioEngine.EdgeLevels)
        {
            if (!rede.Livres.TryGetValue((axis.Key, lado, level), out GPath? linha))
                continue;
            for (int i = 1; i < linha.Segs.Count; i++)
                Assert.True(V2.Dist(linha.Segs[i - 1].B, linha.Segs[i].A) < 1e-6, $"{level}: linha aberta em {linha.Segs[i].A}");
            Func<double, double> f = rede.Offsets[(axis.Key, lado, level)];
            for (double s = 0.05; s < axis.Path.Length; s += 0.13)
            {
                V2 p = axis.Path.PointAt(s) + (axis.Path.TangentAt(s).Left * f(s));
                double d = linha.Project(p).Dist;
                Assert.True(d < tolerancia, $"{axis.Key} {level} lado {lado}, estaca {s:0.00}: a linha passa a {d:0.0000} m do afastamento");
            }
        }
    }

    // ------------------------------------------------------------------
    // Geometria
    // ------------------------------------------------------------------

    [Fact]
    public void Linhas_seguem_paralelas_a_face_com_concordancia_de_3_m()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, Local, Pontos(0, 1, (30, 0), (40, 2.5), (60, 2.5), (70, 0)));
        ViarioResult rede = Rede(a);
        Assert.Empty(rede.Warnings);
        Conferir(rede, a, 1);

        // Os quatro pontos couberam com 3 m, e estao na face do meio-fio (3,50 + 0,30 + largura).
        ContornoInfo c = Assert.Single(rede.Contornos);
        Assert.Equal(new[] { 3.0, 3.0, 3.0, 3.0 }, c.Pontos.Select(p => p.RaioUsado).ToArray());
        Assert.Equal(new[] { 3.8, 6.3, 6.3, 3.8 }, c.Pontos.Select(p => Math.Round(p.P.Y, 6)).ToArray());

        GPath face = rede.Livres[("A", 1, EdgeLevel.FaceMF)];
        Assert.Equal(4, face.Segs.Count(s => s.IsArc));
        Assert.All(face.Segs.Where(s => s.IsArc), s => Assert.Equal(3.0, s.Radius, 6));
        for (int i = 1; i < face.Segs.Count; i++)
            Assert.True(V2.Dot(face.Segs[i - 1].TangentAt(1), face.Segs[i].TangentAt(0)) > 1 - 1e-9, "concordancia sem quina");

        // Sarjeta, meio-fio e calcada com a largura da secao tambem no trecho inclinado, e a calcada por fora.
        foreach ((EdgeLevel level, double largura) in new[] { (EdgeLevel.Pista, 0.30), (EdgeLevel.CostasMF, 0.15), (EdgeLevel.Alinhamento, 2.65) })
        {
            GPath linha = rede.Livres[("A", 1, level)];
            for (double l = 1; l < linha.Length - 1; l += 0.37)
                Assert.Equal(largura, face.Project(linha.PointAt(l)).Dist, 6);
        }

        // Do outro lado nada muda.
        Assert.False(rede.Livres.ContainsKey(("A", -1, EdgeLevel.FaceMF)));
        Assert.Equal(-3.8, rede.Offsets[("A", -1, EdgeLevel.FaceMF)](50), 9);
        Assert.Equal(3.8, rede.Offsets[("A", 1, EdgeLevel.FaceMF)](10), 9);
        Assert.Equal(6.3, rede.Offsets[("A", 1, EdgeLevel.FaceMF)](50), 9);
    }

    [Fact]
    public void Raio_que_nao_cabe_e_reduzido_e_a_calcada_nao_da_laco()
    {
        AxisInput a = Reta("A", 0, 0, 60, 0, Local, Pontos(0, -1, (20, 0), (20.5, 2.2), (21.5, 0)));
        ViarioResult rede = Rede(a);
        Conferir(rede, a, -1);
        Assert.All(rede.Contornos[0].Pontos, p => Assert.InRange(p.RaioUsado, 0.1, 2.9));
        foreach (EdgeLevel level in new[] { EdgeLevel.Pista, EdgeLevel.FaceMF, EdgeLevel.CostasMF, EdgeLevel.Alinhamento })
        {
            GPath linha = rede.Livres[("A", -1, level)];
            for (double l = 0.1; l < linha.Length; l += 0.1)
                Assert.True(linha.PointAt(l).X >= linha.PointAt(l - 0.1).X - 1e-9, $"{level} volta para tras em {linha.PointAt(l)}");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Curva_quina_e_circulo_tem_o_afastamento_certo(int lado)
    {
        AxisInput curva = Eixo("A", Local,
            new[] { Seg.Line(new V2(0, 0), new V2(30, 0)), Seg.FromArc(new V2(30, 40), 40, -Math.PI / 2, Math.PI / 2), Seg.Line(new V2(70, 40), new V2(70, 80)) },
            Pontos(0, lado, (20, 0), (30, 2), (60, 2), (70, 0)));
        ViarioResult rede = Rede(curva);
        Conferir(rede, curva, lado);

        // No patamar, na curva, a face e um arco paralelo ao eixo.
        Assert.Contains(rede.Livres[("A", lado, EdgeLevel.FaceMF)].Segs, s => s.IsArc && Math.Abs(s.Radius - (40 - (lado * 5.8))) < 1e-6 && s.Length > 20);

        AxisInput quina = Eixo("A", Local, new[] { Seg.Line(new V2(0, 0), new V2(50, 0)), Seg.Line(new V2(50, 0), new V2(90, 25)) },
            Pontos(0, lado, (35, 0), (45, 2), (60, 2), (70, 0)));
        rede = Rede(quina);
        GPath face = rede.Livres[("A", lado, EdgeLevel.FaceMF)];
        foreach (double s in new[] { 40.0, 47, 56, 65, 80 })
        {
            V2 p = quina.Path.PointAt(s) + (quina.Path.TangentAt(s).Left * rede.Offsets[("A", lado, EdgeLevel.FaceMF)](s));
            Assert.True(face.Project(p).Dist < 1e-6);
        }

        // Num eixo fechado o alargamento pode passar pela estaca zero.
        AxisInput circulo = Eixo("R", Local, Circulo(0, 0, 25), Pontos(150, lado, (-6, 0), (0, 1.5), (12, 1.5), (18, 0)));
        rede = Rede(circulo);
        Assert.True(rede.Livres[("R", lado, EdgeLevel.FaceMF)].Closed);
        Conferir(rede, circulo, lado);
        double r = 25 - (lado * 5.3);
        Assert.Equal(lado * 5.3, rede.Offsets[("R", lado, EdgeLevel.FaceMF)](1.0), 6);
        Assert.Equal(lado * 5.3, rede.Offsets[("R", lado, EdgeLevel.FaceMF)](circulo.Path.Length - 1.0), 6);
        Assert.Contains(rede.Livres[("R", lado, EdgeLevel.FaceMF)].Segs, s => Math.Abs(s.Radius - r) < 1e-6);
    }

    [Fact]
    public void Dois_alargamentos_juntos_valem_o_maior_e_somam_com_o_taper_da_secao()
    {
        AxisInput a = Reta("A", 0, 0, 120, 0, Local, Pontos(0, 1, (20, 0), (30, 2), (50, 2), (60, 0)), Pontos(0, 1, (45, 0), (55, 3), (70, 3), (80, 0)));
        ViarioResult rede = Rede(a);
        Conferir(rede, a, 1);
        Func<double, double> f = rede.Offsets[("A", 1, EdgeLevel.FaceMF)];
        Assert.Equal(5.8, f(40), 6);
        Assert.Equal(6.8, f(62), 6);

        // O alargamento da chegada (faixa a mais) continua valendo por baixo dos pontos.
        AxisInput b = Reta("A", 0, 0, 120, 0, Local,
            new AxisEvent { Kind = AxisEventKind.Alargamento, S = 120, Dir = -1, Side = -1, Width = 3, Length = 40, Taper = 20 }, Pontos(0, 1, (90, 0), (95, 1), (105, 1), (110, 0)));
        rede = Rede(b);
        Conferir(rede, b, 1);
        Assert.Equal(3.8 + 3 + 1, rede.Offsets[("A", 1, EdgeLevel.FaceMF)](100), 6);
    }

    [Fact]
    public void Esquina_nasce_do_bordo_alargado_e_guarda_o_raio()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, Local);
        AxisInput b = Reta("B", 50, 0, 50, 60, Local, Pontos(0, 1, (0, 0), (6, 3), (30, 3), (40, 0)));
        ViarioResult rede = Rede(a, b);
        Assert.Empty(rede.Warnings);
        Conferir(rede, b, 1);
        TurnPiece t = Assert.Single(rede.Turns, x => x.Level == EdgeLevel.FaceMF && (x.AxisA == "B" ? x.SideA : x.SideB) == 1 && x.Seg is not null && x.Seg.Center.X < 50 && x.Concave);
        Assert.Equal(6.0, t.Seg!.Radius, 3);

        // Tangente ao bordo de A (3,80) e ao de B alargado (3,80 + 3,00), e as linhas comecam onde a esquina acaba.
        Assert.Equal(3.8 + 6.0, t.Seg.Center.Y, 3);
        Assert.Equal(50 - 6.8 - 6.0, t.Seg.Center.X, 3);
        LinePiece piece = Assert.Single(rede.Pieces, p => p.AxisKey == "B" && p.Side == 1 && p.Level == EdgeLevel.FaceMF);
        Assert.True(Math.Min(V2.Dist(piece.Segs[0].A, t.Seg.A), V2.Dist(piece.Segs[0].A, t.Seg.B)) < 1e-6);
    }

    [Fact]
    public void Na_ponta_da_via_as_linhas_acabam_na_perpendicular()
    {
        foreach ((double fim, double largura) in new[] { (110.0, 0.0), (99.9, 0.0), (100.0, 2.0) })
        {
            AxisInput a = Reta("A", 0, 0, 100, 0, Local, Pontos(0, 1, (80, 0), (92, 3), (fim, largura)), Pontos(0, -1, (-6, 0), (4, 2), (12, 0)));
            ViarioResult rede = Rede(a);
            Conferir(rede, a, 1);
            Conferir(rede, a, -1);
            foreach (EdgeLevel level in ViarioEngine.EdgeLevels)
            {
                if (!rede.Livres.TryGetValue(("A", 1, level), out GPath? linha))
                    continue;
                Assert.Equal(100.0, linha.End.X, 6);
                Assert.Equal(0.0, rede.Livres[("A", -1, level)].Start.X, 6);
                Assert.Equal(linha.End.Y, rede.Offsets[("A", 1, level)](100), 6);
            }

            Assert.Empty(Malha(rede).Abertas);
        }
    }

    [Fact]
    public void Elementos_quase_encostados_dividem_as_concordancias()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, Local, Pontos(0, 1, (20, 0), (27, 3.3), (30, 0)), Pontos(0, 1, (30.5, 0), (34, 3), (45, 0)));
        ViarioResult rede = Rede(a);
        Conferir(rede, a, 1);
        Assert.Equal(3.8, rede.Offsets[("A", 1, EdgeLevel.FaceMF)](30.25), 1);
        Assert.Empty(Malha(rede).Abertas);
    }

    [Fact]
    public void Elemento_preso_anda_com_a_intersecao()
    {
        ViarioResult Em(double x, bool preso)
        {
            AxisEvent ev = Pontos(50, -1, (-20, 0), (-10, 2), (10, 2), (20, 0));
            ev.Preso = preso;
            return Rede(Reta("A", 0, 0, 100, 0, Local, ev), Reta("B", x, 0, x, 60, Local));
        }

        Assert.Equal(new[] { 30.0, 40, 60, 70 }, Em(50, true).Contornos[0].Pontos.Select(p => p.S).ToArray());
        Assert.Equal(new[] { 34.0, 44, 64, 74 }, Em(54, true).Contornos[0].Pontos.Select(p => p.S).ToArray());
        Assert.Equal(new[] { 30.0, 40, 60, 70 }, Em(54, false).Contornos[0].Pontos.Select(p => p.S).ToArray());
        Assert.Equal(54.0, Em(54, true).Contornos[0].Ancora, 6);
    }

    [Fact]
    public void Texto_gravado_no_eixo_cabe_e_volta_igual()
    {
        AxisEvent ev = new AxisEvent { Kind = AxisEventKind.Pontos, S = 12345.6789, Side = -1, Preso = true }
            .ComPontos(Enumerable.Range(0, 12).Select(i => new PontoBordo(-123.45 + (i * 20.25), i is 0 or 11 ? 0 : 1.125 + i, i == 3 ? 12.25 : 3)));
        string texto = ev.Serialize();
        _out.WriteLine($"{texto.Length}: {texto}");
        Assert.True(ev.Cabe);
        Assert.False(ev.ComPontos(Enumerable.Range(0, 30).Select(i => new PontoBordo(-123.45 + (i * 20.25), 1.125, 3))).Cabe);
        AxisEvent volta = AxisEvent.Parse(texto)!;
        Assert.Equal(texto, volta.Serialize());
        Assert.Equal(ev.Pontos.Count, volta.Pontos.Count);
        Assert.True(volta.Preso);
        Assert.Equal(-1, volta.Side);
        Assert.Equal(new[] { 3.0, 12.25, 3.0 }, volta.Pontos.Skip(2).Take(3).Select(p => p.Raio).ToArray());

        // Os elementos de sempre continuam com o texto de sempre.
        AxisEvent faixa = new() { Kind = AxisEventKind.Alargamento, S = 10, Dir = -1, Side = 1, Width = 3, Length = 30, Taper = 20 };
        Assert.Equal("EV1;Alargamento;10;-1;1;3;30;20;1.5;1;0", faixa.Serialize());
        Assert.Empty(AxisEvent.Parse(faixa.Serialize())!.Pontos);
    }

    // ------------------------------------------------------------------
    // 3D
    // ------------------------------------------------------------------

    private static double Ladeira(V2 p) => 180.0 + (0.03 * p.X) + (0.04 * p.Y);

    private static ViarioMalha Malha(ViarioResult rede, bool plano = false, LigacaoNo ligacao = LigacaoNo.Bordo)
    {
        Dictionary<string, Greide>? greides = plano
            ? null
            : rede.Axes.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => Ladeira(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!);
        ViarioMalha malha = ViarioMalha.Montar(ViarioRelevo.Calcular(rede, greides, new RelevoOpcoes { Ligacao = ligacao }))!;
        Assert.Equal(0, malha.Falhas);
        return malha;
    }

    [Fact]
    public void Malha_acompanha_o_alargamento()
    {
        AxisInput a = Reta("A", 0, 0, 100, 0, Local, Pontos(0, 1, (30, 0), (40, 2.5), (60, 2.5), (70, 0)));
        ViarioResult rede = Rede(a);
        ViarioMalha malha = Malha(rede, plano: true);
        Assert.Equal(0, malha.Desencontros);
        Assert.Empty(malha.Abertas);

        double Area(MaterialMalha m) => Enumerable.Range(0, malha.Triangulos.Triangulos).Where(i => malha.Materiais[i] == m).Sum(i =>
        {
            (int x, int y, int z) = malha.Triangulos.Triangulo(i);
            return V2.Cross(malha.Triangulos.Ponto(y) - malha.Triangulos.Ponto(x), malha.Triangulos.Ponto(z) - malha.Triangulos.Ponto(x)) / 2.0;
        });

        // 700 m2 de pista mais o alargamento: 20 x 2,5 m e duas pontas de 10 m (as concordancias mexem em centimetros).
        Assert.InRange(Area(MaterialMalha.Asfalto), 774.8, 775.2);

        // Sarjeta, meio-fio e calcada: largura constante ao longo de uma linha mais comprida que o eixo.
        double extra = 2 * (Math.Sqrt(100 + 6.25) - 10);
        Assert.Equal(0.30 * (200 + extra), Area(MaterialMalha.Sarjeta), 1);
        Assert.Equal(0.15 * (200 + extra), Area(MaterialMalha.MeioFio), 1);
        Assert.InRange(Area(MaterialMalha.Calcada) - (2.50 * (200 + extra)), -0.2, 0.2);

        // O caimento da pista segue ate o bordo novo: 3% de 6 m, mais 10% de 0,30 m na sarjeta, e o meio-fio de 15 cm.
        Assert.Equal(-0.03 * 5.9, malha.Elevacao(new V2(50, 5.9))!.Value, 4);
        Assert.Equal(-(0.03 * 6.0) - 0.03 + 0.15, malha.Elevacao(new V2(50, 6.38))!.Value, 4);

        // As concordancias sao curvas de verdade: nenhum lado vira mais de 10 graus.
        foreach (LinhaMalha linha in malha.Linhas.Where(l => l.Tipo != TipoLinhaMalha.Eixo && l.Tipo != TipoLinhaMalha.Ponta))
        {
            for (int i = 2; i < linha.Pontos.Count; i++)
            {
                V2 u = linha.Pontos[i - 1].P - linha.Pontos[i - 2].P, v = linha.Pontos[i].P - linha.Pontos[i - 1].P;
                double giro = Math.Abs(Math.Atan2(V2.Cross(u, v), V2.Dot(u, v))) * 180 / Math.PI;
                Assert.True(giro < 10.1, $"{linha.Tipo} vira {giro:0.0} graus em {linha.Pontos[i - 1].P}");
            }
        }
    }

    [Fact]
    public void Redes_ao_acaso_com_pontos_nao_vazam()
    {
        RoadSection[] tipos =
        {
            Local, Coletora,
            new() { Id = "A", Pista = 14.0, Canteiro = 3.0, Faixas = 4, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 3.5, Raio = 10.0 },
            new() { Id = "5", Pista = 10.1, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.0, Raio = 7.0, LadosSarjeta = Lados.Direita, LadosCalcada = Lados.Esquerda },
            new() { Id = "6", Pista = 7.7, Canteiro = 1.1, Sarjeta = 0.0, MeioFio = 0.15, Calcada = 0.0, Raio = 5.0, LadosMeioFio = Lados.Esquerda }
        };
        Random rnd = new(5);
        int elementos = 0, abertas = 0, falhas = 0, avisos = 0;
        double pior = 0;
        for (int caso = 0; caso < 120; caso++)
        {
            RoadSection T() => tipos[rnd.Next(tipos.Length)];
            double l = 160 + rnd.Next(120), ang = (rnd.NextDouble() * 0.8) - 0.4;
            AxisEvent[] Sorteio(double comprimento, double no)
            {
                List<AxisEvent> lista = new();
                for (int k = rnd.Next(3); k > 0; k--)
                {
                    bool preso = rnd.Next(2) == 0;
                    double centro = preso ? 0 : rnd.NextDouble() * comprimento, u = -8 - (rnd.NextDouble() * 20);
                    List<(double, double)> p = new() { (centro + u, 0) };
                    for (int m = 1 + rnd.Next(3); m > 0; m--)
                        p.Add((centro + (u += 2 + (rnd.NextDouble() * 14)), 0.3 + (rnd.NextDouble() * 4)));
                    p.Add((centro + u + 2 + (rnd.NextDouble() * 14), 0));
                    AxisEvent ev = Pontos(preso ? no : 0, rnd.Next(2) == 0 ? 1 : -1, p.ToArray());
                    ev.Preso = preso;
                    lista.Add(ev);
                }

                return lista.ToArray();
            }

            double lb = 180 / Math.Cos(ang), lc = 100;
            AxisInput[] eixos =
            {
                Eixo("A", T(), new[] { Seg.Line(new V2(0, 0), new V2(l, 0)), Seg.Line(new V2(l, 0), new V2(l + 120, 40)) }, Sorteio(l, l / 2)),
                Reta("B", (l / 2) - (90 * Math.Tan(ang)), -90, (l / 2) + (90 * Math.Tan(ang)), 90, T(), Sorteio(lb, lb / 2)),
                Reta("C", l - 20, 0, l - 20, -lc, T(), Sorteio(lc, 0)),
                Eixo("R", tipos[caso % 2], Circulo(-18, 0, 18), Sorteio(113, 0))
            };
            elementos += eixos.Sum(e => e.Events.Count);
            ViarioResult rede = Rede(eixos);
            avisos += rede.Warnings.Count;
            foreach (AxisInput axis in eixos)
            {
                foreach (int lado in new[] { 1, -1 })
                {
                    if (!rede.Livres.TryGetValue((axis.Key, lado, EdgeLevel.FaceMF), out GPath? face))
                        continue;
                    foreach (EdgeLevel level in ViarioEngine.EdgeLevels)
                    {
                        if (!rede.Livres.TryGetValue((axis.Key, lado, level), out GPath? linha))
                            continue;
                        for (int i = 1; i < linha.Segs.Count; i++)
                            Assert.True(V2.Dist(linha.Segs[i - 1].B, linha.Segs[i].A) < 1e-5, $"caso {caso} {axis.Key} {level}: linha aberta");
                        Func<double, double> f = rede.Offsets[(axis.Key, lado, level)];
                        for (double s = 0.1; s < axis.Path.Length; s += 1.7)
                        {
                            // Perto da quina do eixo a perpendicular da um salto; fora dela o afastamento cai na linha.
                            if (axis.Key == "A" && Math.Abs(s - l) < 4)
                                continue;
                            V2 p = axis.Path.PointAt(s) + (axis.Path.TangentAt(s).Left * f(s));
                            double d = linha.Project(p).Dist;
                            if (d > pior && d > 1e-4)
                                _out.WriteLine($"caso {caso} {axis.Key} {level} lado {lado} estaca {s:0.00}: {d:0.0000}");
                            pior = Math.Max(pior, d);
                        }
                    }
                }
            }

            ViarioMalha malha = ViarioMalha.Montar(ViarioRelevo.Calcular(rede,
                rede.Axes.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => Ladeira(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!),
                new RelevoOpcoes { Ligacao = caso % 2 == 0 ? LigacaoNo.Bordo : LigacaoNo.Eixo }))!;
            falhas += malha.Falhas;
            foreach ((V2 p, double area) in malha.Abertas)
                _out.WriteLine($"caso {caso}: contorno aberto em ({p.X:0.00}; {p.Y:0.00}), {area:0.000} m2; avisos {string.Join(" / ", rede.Warnings)}");

            // Esquina entre secoes de larguras diferentes, com o bordo inclinado: as linhas podem se cruzar por centimetros.
            abertas += malha.Abertas.Count(x => x.Area > 0.1);
        }

        _out.WriteLine($"{elementos} elementos, {avisos} avisos, pior afastamento {pior:0.0000} m, {falhas} falhas, {abertas} contornos abertos");
        Assert.True(pior < 1e-3);
        Assert.Equal(0, falhas);
        Assert.Equal(0, abertas);
    }
}
