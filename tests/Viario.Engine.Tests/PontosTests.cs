using Civil3D2026Plugin.Modules.Viario;
using Xunit;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Ponto de alargamento pego e arrastado com o cursor (planta e 3D): onde ele nasce, ate onde anda e o que fica gravado.</summary>
public class PontosTests
{
    private static readonly RoadSection Local = new()
    {
        Id = "L", Name = "Local", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    /// <summary>Distancia da face ao eixo na secao Local.</summary>
    private const double Face = 3.8;

    private static AxisInput Eixo(string key, IEnumerable<Seg> segs, params AxisEvent[] eventos) => new(key, new GPath(segs), Local, null, eventos);

    private static AxisInput Reta(string key, double x0, double y0, double x1, double y1, params AxisEvent[] eventos) =>
        Eixo(key, new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }, eventos);

    private static AxisInput Anel(string key, double r, params AxisEvent[] eventos)
    {
        double b = Math.Tan(Math.PI / 8.0);
        V2 e = new(r, 0), n = new(0, r), w = new(-r, 0), s = new(0, -r);
        return Eixo(key, new[] { new Seg(e, n, b), new Seg(n, w, b), new Seg(w, s, b), new Seg(s, e, b) }, eventos);
    }

    private static AxisEvent Pontos(double s, int lado, params (double U, double Largura)[] pontos) =>
        new AxisEvent { Kind = AxisEventKind.Pontos, S = s, Side = lado }.ComPontos(pontos.Select(p => new PontoBordo(p.U, p.Largura, AxisEvent.RaioDoPonto)));

    private static ViarioResult Rede(params AxisInput[] eixos) => ViarioEngine.Compute(eixos, new EngineSettings());

    private static ViarioResult Depois(ViarioResult rede, PontoPego pego, AxisEvent? novo) =>
        ViarioEngine.Compute(ViarioPontos.Trocar(rede.Axes, pego, novo), new EngineSettings());

    /// <summary>Clica num lugar e solta em outro.</summary>
    private static (PontoPego Pego, AxisEvent Novo, ViarioResult Rede) Arrastar(ViarioResult rede, V2 de, V2 ate)
    {
        PontoPego? pego = ViarioPontos.Pegar(rede, de, 0.5, 1.0);
        Assert.NotNull(pego);
        (double u, double largura) = ViarioPontos.Medir(pego!, ate);
        AxisEvent novo = ViarioPontos.Mover(pego!, u, largura);
        return (pego!, novo, Depois(rede, pego!, novo));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Clique_no_meio_fio_e_arraste_criam_o_alargamento_onde_o_cursor_soltou(int lado)
    {
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0));
        V2 fim = new(103, lado * (Face + 2.4));
        (PontoPego pego, AxisEvent novo, ViarioResult depois) = Arrastar(rede, new V2(100, lado * Face), fim);
        Assert.Null(pego.Gravado);
        Assert.False(pego.Existe);
        Assert.False(novo.Preso);
        Assert.Equal(lado, novo.Side);
        Assert.Equal(new[] { (-7.0, 0.0), (3.0, 2.4), (13.0, 0.0) }, novo.Pontos.Select(p => (p.U, p.Largura)).ToArray());
        ContornoInfo c = Assert.Single(depois.Contornos);
        Assert.True(V2.Dist(c.Pontos[1].P, fim) < 1e-6);
        Assert.Equal(new[] { 93.0, 103.0, 113.0 }, c.Pontos.Select(p => p.S).ToArray());

        // Longe do meio-fio nao ha o que pegar.
        Assert.Null(ViarioPontos.Pegar(rede, new V2(100, 0), 0.5, 1.0));
        Assert.Null(ViarioPontos.Pegar(rede, new V2(100, lado * (Face + 1.5)), 0.5, 1.0));
    }

    [Fact]
    public void Perto_de_uma_intersecao_o_alargamento_anda_com_ela()
    {
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0), Reta("B", 80, 0, 80, 90));
        (_, AxisEvent novo, ViarioResult depois) = Arrastar(rede, new V2(120, Face), new V2(120, Face + 3));
        Assert.True(novo.Preso);
        Assert.Equal(80, novo.S, 6);
        Assert.Equal(40, novo.Pontos[1].U, 6);
        Assert.Equal(120, depois.Contornos[0].Pontos[1].S, 6);

        // A transversal anda 7 m: o alargamento vai junto.
        AxisInput a = depois.Axes.First(x => x.Key == "A");
        ViarioResult mudou = Rede(a, Reta("B", 87, 0, 87, 90));
        Assert.Equal(127, mudou.Contornos[0].Pontos[1].S, 6);

        // Gravar e ler de volta nao muda nada.
        AxisEvent lido = AxisEvent.Parse(novo.Serialize())!;
        Assert.Equal(novo.Serialize(), lido.Serialize());

        // Longe de qualquer intersecao ele fica na estaca.
        (_, novo, _) = Arrastar(rede, new V2(160, Face), new V2(160, Face + 3));
        Assert.False(novo.Preso);
        Assert.Equal(160, novo.S, 6);
    }

    [Fact]
    public void Ponto_novo_dentro_de_um_alargamento_entra_na_linha_dele()
    {
        AxisEvent ev = Pontos(100, 1, (-20, 0), (-10, 3), (10, 3), (20, 0));
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0, ev));

        // No taper, na metade: entra com metade da largura, e antes de arrastar a linha e a mesma.
        PontoPego pego = ViarioPontos.Pegar(rede, new V2(85, Face + 1.5), 0.5, 1.0)!;
        Assert.Same(ev, pego.Gravado);
        Assert.False(pego.Existe);
        Assert.Equal(1, pego.Indice);
        Assert.Equal(-15, pego.Ponto.U, 1);
        Assert.Equal(1.5, pego.Ponto.Largura, 1);
        Assert.Equal(5, pego.Evento.Pontos.Count);
        ViarioResult mesma = Depois(rede, pego, pego.Evento);
        for (double s = 0; s <= 200; s += 0.5)
            Assert.Equal(rede.Offsets[("A", 1, EdgeLevel.FaceMF)](s), mesma.Offsets[("A", 1, EdgeLevel.FaceMF)](s), 0.011);

        // Arrastado, so ele muda.
        AxisEvent novo = ViarioPontos.Mover(pego, -16, 2.75);
        Assert.Equal(new[] { (-20.0, 0.0), (-16.0, 2.75), (-10.0, 3.0), (10.0, 3.0), (20.0, 0.0) }, novo.Pontos.Select(p => (p.U, p.Largura)).ToArray());
        Assert.Equal(3, novo.Width);
        Assert.Equal(40, novo.Length);

        // Encostado num ponto que ja existe nao cabe outro: o clique pega o que existe.
        rede = Rede(Reta("A", 0, 0, 200, 0, Pontos(100, 1, (-0.9, 0), (0, 1), (0.9, 0))));
        pego = ViarioPontos.Pegar(rede, new V2(100.35, Face + 0.61), 0.05, 1.0)!;
        Assert.True(pego.Existe);
        Assert.Equal(1, pego.Indice);
    }

    [Fact]
    public void Ponto_anda_entre_os_vizinhos_e_a_ponta_fica_no_meio_fio()
    {
        AxisEvent ev = Pontos(100, -1, (-20, 0), (-10, 3), (10, 2), (20, 0));
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0, ev));

        // Passar por cima do vizinho nao pode.
        (PontoPego pego, AxisEvent novo, _) = Arrastar(rede, new V2(90, -Face - 3), new V2(150, -Face - 4));
        Assert.True(pego.Existe);
        Assert.Equal((9.5, 4.0), (novo.Pontos[1].U, novo.Pontos[1].Largura));

        // Para dentro da via a largura para em zero.
        (_, novo, _) = Arrastar(rede, new V2(90, -Face - 3), new V2(90, 0));
        Assert.Equal(0, novo.Pontos[1].Largura);

        // Perto da largura do vizinho, o trecho fica paralelo.
        (_, novo, _) = Arrastar(rede, new V2(90, -Face - 3), new V2(92, -Face - 2.05));
        Assert.Equal((-8.0, 2.0), (novo.Pontos[1].U, novo.Pontos[1].Largura));

        // A ponta corre so ao longo do meio-fio.
        (pego, novo, _) = Arrastar(rede, new V2(120, -Face), new V2(135, -Face - 5));
        Assert.True(pego.Ponta);
        Assert.Equal((35.0, 0.0), (novo.Pontos[3].U, novo.Pontos[3].Largura));
        Assert.Equal(18.0, ViarioPontos.MoverPonta(pego, 8).Pontos[3].U);
        Assert.Equal(-25.0, ViarioPontos.MoverPonta(ViarioPontos.Pegar(rede, new V2(80, -Face), 0.5, 1)!, 15).Pontos[0].U);

        // E nao sai do eixo.
        (_, novo, _) = Arrastar(rede, new V2(120, -Face), new V2(400, -Face));
        Assert.Equal(100.0, novo.Pontos[3].U);
    }

    [Fact]
    public void Alargamento_novo_para_onde_comeca_o_vizinho()
    {
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0, Pontos(60, 1, (-10, 0), (0, 2), (6, 0)), Pontos(80, 1, (-2, 0), (5, 2), (10, 0))));
        (_, AxisEvent novo, _) = Arrastar(rede, new V2(72, Face), new V2(73, Face + 1));
        Assert.Equal(new[] { 66.0, 73.0, 78.0 }, novo.Pontos.Select(p => Math.Round(novo.S + p.U, 6)).ToArray());

        // Do outro lado da via nao ha vizinho.
        (_, novo, _) = Arrastar(rede, new V2(72, -Face), new V2(73, -Face - 1));
        Assert.Equal(new[] { 63.0, 73.0, 83.0 }, novo.Pontos.Select(p => Math.Round(novo.S + p.U, 6)).ToArray());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Rotatoria_curva_e_lado_de_dentro(int lado)
    {
        // Em volta da estaca zero de um anel.
        AxisInput anel = Anel("R", 30);
        double volta = anel.Path.Length;
        ViarioResult rede = Rede(anel);
        V2 Em(double graus, double fora) => new V2(Math.Cos(graus * Math.PI / 180), Math.Sin(graus * Math.PI / 180)) * (30 - (lado * (Face + fora)));
        (_, AxisEvent novo, ViarioResult depois) = Arrastar(rede, Em(-3, 0), Em(4, 1.7));
        Assert.True(V2.Dist(depois.Contornos[0].Pontos[1].P, Em(4, 1.7)) < 0.01);
        Assert.Equal(volta - 1.571, novo.S, 0.01);

        // O ponto gravado antes da emenda e levado para depois dela, e a ponta da a volta sem passar da outra.
        (PontoPego pego, novo, depois) = Arrastar(depois, Em(4, 1.7), Em(-9, 2.2));
        Assert.True(pego.Existe);
        Assert.True(V2.Dist(depois.Contornos[0].Pontos[1].P, Em(-9, 2.2)) < 0.01);
        pego = ViarioPontos.Pegar(depois, depois.Contornos[0].Pontos[2].P, 0.5, 1)!;
        Assert.Equal(2, pego.Indice);
        (double de, double ate) = ViarioPontos.Curso(pego);
        Assert.True(ate - pego.Evento.Pontos[0].U <= volta - 0.99 && de > pego.Evento.Pontos[1].U);

        // Numa curva a estaca e a do eixo.
        AxisInput curva = Eixo("A", new[] { Seg.Line(new V2(0, 0), new V2(30, 0)), Seg.FromArc(new V2(30, 40), 40, -Math.PI / 2, Math.PI / 2), Seg.Line(new V2(70, 40), new V2(70, 90)) });
        rede = Rede(curva);
        V2 Lugar(double s, double largura) => curva.Path.PointAt(s) + (curva.Path.TangentAt(s).Left * (lado * (Face + largura)));
        (_, novo, depois) = Arrastar(rede, Lugar(60, 0), Lugar(64, 2.5));
        Assert.Equal((4.0, 2.5), (Math.Round(novo.Pontos[1].U, 1), novo.Pontos[1].Largura));
        Assert.True(V2.Dist(depois.Contornos[0].Pontos[1].P, Lugar(64, 2.5)) < 0.01);
    }

    [Fact]
    public void Apagar_raio_e_troca_no_eixo()
    {
        AxisEvent ev = Pontos(100, 1, (-20, 0), (-10, 3), (10, 3), (20, 0)), outro = new() { Kind = AxisEventKind.Abertura, S = 40, Length = 12 };
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0, outro, ev));
        PontoPego meio = ViarioPontos.Pegar(rede, new V2(90, Face + 3), 0.5, 1)!, ponta = ViarioPontos.Pegar(rede, new V2(80, Face), 0.5, 1)!;
        AxisEvent sem = ViarioPontos.SemPonto(meio)!;
        Assert.Equal(new[] { -20.0, 10.0, 20.0 }, sem.Pontos.Select(p => p.U).ToArray());
        Assert.Null(ViarioPontos.SemPonto(ponta));

        List<AxisEvent> eventos = new() { outro, AxisEvent.Parse(ev.Serialize())! };
        Assert.True(ViarioPontos.Trocar(eventos, meio.Gravado, sem));
        Assert.Equal(2, eventos.Count);
        Assert.Same(sem, eventos[1]);
        Assert.False(ViarioPontos.Trocar(eventos, meio.Gravado, sem));
        ViarioResult depois = Depois(rede, meio, sem);
        PontoPego unico = ViarioPontos.Pegar(depois, new V2(110, Face + 3), 0.5, 1)!;
        Assert.Null(ViarioPontos.SemPonto(unico));
        Assert.True(ViarioPontos.Trocar(eventos, unico.Gravado, null));
        Assert.Same(outro, Assert.Single(eventos));
        Assert.Empty(Depois(rede, meio, null).Contornos);

        PontoPego vivo = ViarioPontos.ComRaio(meio, 0);
        Assert.Equal(new[] { 3.0, 0.0, 3.0, 3.0 }, vivo.Evento.Pontos.Select(p => p.Raio).ToArray());
        AxisEvent movido = ViarioPontos.Mover(vivo, -9, 2);
        Assert.Equal((-9.0, 2.0, 0.0), (movido.Pontos[1].U, movido.Pontos[1].Largura, movido.Pontos[1].Raio));

        // Num alargamento novo o raio escolhido vai com o ponto.
        PontoPego novo = ViarioPontos.ComRaio(ViarioPontos.Pegar(Rede(Reta("A", 0, 0, 200, 0)), new V2(50, Face), 0.5, 1)!, 8);
        Assert.Equal(new[] { 3.0, 8.0, 3.0 }, ViarioPontos.Mover(novo, 5, 2).Pontos.Select(p => p.Raio).ToArray());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Inverter_o_eixo_nao_muda_o_desenho(int lado)
    {
        AxisEvent ev = Pontos(80, lado, (12, 0), (20, 2), (35, 3), (40, 0));
        AxisInput a = Reta("A", 0, 0, 200, 0, ev), b = Reta("B", 80, 0, 80, 90);
        ViarioResult antes = Rede(a, b);
        AxisEvent inverso = ev.Clone();
        inverso.Inverter(200);
        ViarioResult depois = Rede(Eixo("A", a.Path.Reverse().Segs, inverso), b);
        V2[] Lugares(ViarioResult r) => r.Contornos[0].Pontos.Select(p => p.P).OrderBy(p => p.X).ToArray();
        Assert.All(Lugares(antes).Zip(Lugares(depois)), x => Assert.True(V2.Dist(x.First, x.Second) < 1e-6));
        GPath face = depois.Livres[("A", -lado, EdgeLevel.FaceMF)];
        GPath original = antes.Livres[("A", lado, EdgeLevel.FaceMF)];
        for (double l = 0; l < original.Length; l += 0.7)
            Assert.True(face.Project(original.PointAt(l)).Dist < 1e-6);
    }

    /// <summary>Em redes sorteadas: cada ponto e pego no lugar dele e, solto ali mesmo, o elemento nao muda.</summary>
    [Fact]
    public void Ponto_solto_onde_estava_nao_muda_nada()
    {
        Random sorte = new(7);
        int pegos = 0;
        for (int caso = 0; caso < 60; caso++)
        {
            double curva = 25 + (sorte.NextDouble() * 60);
            Seg[] segs = { Seg.Line(new V2(0, 0), new V2(60, 0)), Seg.FromArc(new V2(60, curva), curva, -Math.PI / 2, sorte.NextDouble() * 2.0) };
            GPath path = new(segs);
            List<(double, double)> pontos = new() { (0, 0) };
            for (int i = 0, n = 1 + sorte.Next(4); i <= n; i++)
                pontos.Add((Math.Round(pontos[^1].Item1 + 3 + (sorte.NextDouble() * 12), 2), i == n ? 0 : Math.Round(sorte.NextDouble() * 4, 2)));
            int lado = sorte.Next(2) == 0 ? 1 : -1;
            ViarioResult rede = Rede(Eixo("A", segs, Pontos(Math.Round(sorte.NextDouble() * 30, 2), lado, pontos.ToArray())), Reta("B", 45, 0, 45, -lado * 70));
            foreach (ContornoInfo c in rede.Contornos)
            {
                for (int i = 0; i < c.Pontos.Count; i++)
                {
                    if (c.Ancora + c.Evento.Pontos[i].U > path.Length)
                        continue;
                    PontoPego pego = ViarioPontos.Pegar(rede, c.Pontos[i].P, 0.01, 0.0)!;
                    Assert.Equal(i, pego.Indice);
                    Assert.True(V2.Dist(pego.Lugar, c.Pontos[i].P) < 1e-9);
                    (double u, double largura) = ViarioPontos.Medir(pego, c.Pontos[i].P);
                    AxisEvent novo = ViarioPontos.Mover(pego, u, largura);
                    Assert.Equal(c.Evento.Pontos[i].U, novo.Pontos[i].U, 0.011);

                    // A largura quase igual a do vizinho vira a dele.
                    Assert.Equal(c.Evento.Pontos[i].Largura, novo.Pontos[i].Largura, 0.081);
                    pegos++;
                }
            }
        }

        Assert.True(pegos > 150);
    }

    // ------------------------------------------------------------------
    // Ficha do painel e textos
    // ------------------------------------------------------------------

    [Fact]
    public void Tabela_da_ficha_vira_elemento_e_recusa_o_que_nao_da()
    {
        AxisEvent ev = Pontos(100, 1, (-20, 0), (-10, 3), (10, 3), (20, 0));
        GPath eixo = Reta("A", 0, 0, 200, 0).Path;
        AxisEvent? De(out string motivo, params (double, double, double)[] linhas) => ViarioPontos.DaTabela(eixo, ev, 100, linhas, out motivo);

        // As estacas voltam a ser medidas do elemento; a largura das pontas nao conta.
        AxisEvent novo = De(out string motivo, (82, 9, 3), (90, 2.5, 4), (112.5, 3, 0), (125, 0, 3))!;
        Assert.Equal("", motivo);
        Assert.Equal(new[] { (-18.0, 0.0, 3.0), (-10.0, 2.5, 4.0), (12.5, 3.0, 0.0), (25.0, 0.0, 3.0) }, novo.Pontos.Select(p => (p.U, p.Largura, p.Raio)).ToArray());
        Assert.Equal((ev.S, ev.Side, ev.Preso), (novo.S, novo.Side, novo.Preso));

        foreach (((double, double, double)[] linhas, string trecho) in new[]
        {
            (new[] { (82.0, 0.0, 3.0), (110, 2, 3), (95, 2, 3), (125, 0, 3) }, "ordem do eixo"),
            (new[] { (82.0, 0.0, 3.0), (90, 2, 3), (90.2, 2, 3), (125, 0, 3) }, "0.5 m ou mais"),
            (new[] { (-3.0, 0.0, 3.0), (90, 2, 3), (125, 0, 3) }, "ponta do eixo"),
            (new[] { (82.0, 0.0, 3.0), (90, -1, 3), (125, 0, 3) }, "largura"),
            (new[] { (82.0, 0.0, 3.0), (90, 2, 900), (125, 0, 3) }, "raio"),
            (Enumerable.Range(0, 30).Select(i => (40.125 + (i * 5.117), 1.234, 12.34)).ToArray(), "Pontos demais")
        })
        {
            Assert.Null(De(out motivo, linhas));
            Assert.Contains(trecho, motivo);
        }
    }

    [Fact]
    public void Tabela_num_anel_passa_da_emenda_e_nao_da_a_volta_inteira()
    {
        AxisEvent ev = Pontos(0, 1, (100, 0), (110, 2), (120, 0));
        GPath anel = Anel("R", 18).Path;
        AxisEvent novo = ViarioPontos.DaTabela(anel, ev, 0, new[] { (101.0, 0.0, 3.0), (112, 2, 3), (125 - anel.Length, 0, 3) }, out string motivo)!;
        Assert.Equal("", motivo);
        Assert.Equal(new[] { 101.0, 112.0, 125.0 }, novo.Pontos.Select(p => p.U).ToArray());

        AxisEvent grande = Pontos(0, 1, (10, 0), (60, 2), (115, 0));
        Assert.Null(ViarioPontos.DaTabela(anel, grande, 0, new[] { (5.0, 0.0, 3.0), (60, 2, 3), (4.5, 0, 3) }, out motivo));
        Assert.Contains("volta inteira", motivo);
    }

    [Fact]
    public void Largura_em_cada_estaca_e_a_reta_entre_os_pontos()
    {
        AxisInput a = Reta("A", 0, 0, 200, 0, Pontos(100, 1, (-20, 0), (-10, 3), (10, 1), (20, 0)));
        ContornoInfo c = Rede(a).Contornos[0];
        foreach ((double s, double largura) in new[] { (79.0, 0.0), (80, 0), (85, 1.5), (90, 3), (100, 2), (110, 1), (115, 0.5), (121, 0) })
            Assert.Equal(largura, ViarioPontos.LarguraEm(c, a.Path, s), 9);

        // No anel, tambem do outro lado da emenda.
        AxisInput anel = Anel("R", 18, Pontos(0, 1, (105, 0), (112, 2), (120, 0)));
        c = Rede(anel).Contornos[0];
        double volta = anel.Path.Length;
        Assert.Equal(1.0, ViarioPontos.LarguraEm(c, anel.Path, 116 - volta), 6);
        Assert.Equal(0.0, ViarioPontos.LarguraEm(c, anel.Path, 60), 9);
    }

    [Fact]
    public void Numero_digitado_nao_se_confunde_com_clique_nem_com_coordenada()
    {
        V2 origem = new(60, 3.8);
        V2 Na(double d, V2 cursor) => origem + ((cursor - origem).Unit() * d);

        // Com o cursor ja mostrado: o numero vem na direcao dele; o clique, no lugar de um cursor que veio de outro lado.
        V2 cursor = new(62.31, 7.77);
        V2 p = Na(3.5, cursor);
        Assert.Equal(3.5, ViarioPontos.Digitada(origem, p, cursor, p));
        Assert.Null(ViarioPontos.Digitada(origem, p, new V2(61.0, 9.0), p));
        Assert.Null(ViarioPontos.Digitada(origem, new V2(60.4567, 6.1234), new V2(60.46, 6.12), new V2(60.4567, 6.1234)));

        // Sem cursor antes (script, ou digitado depressa): numero, ate para dentro da via; coordenada redonda e um lugar.
        p = Na(3.5, new V2(0, -10.3));
        Assert.Equal(3.5, ViarioPontos.Digitada(origem, p, null, p));
        Assert.Equal(0.0, ViarioPontos.Digitada(origem, origem, null, origem));
        Assert.Null(ViarioPontos.Digitada(origem, new V2(63, 7.8), null, new V2(63, 7.8)));
        Assert.Null(ViarioPontos.Digitada(origem, new V2(60, 6.3), null, new V2(60, 6.3)));

        // Em coordenada de levantamento, com o UCS do desenho girado.
        V2 longe = new(601234.567, 8267890.123), girado = new(12.3, 45.6);
        p = longe + (new V2(0.6123, -0.7906).Unit() * 2.25);
        Assert.Equal(2.25, ViarioPontos.Digitada(longe, p, null, p));
        Assert.Null(ViarioPontos.Digitada(longe, p, null, girado));
    }

    [Fact]
    public void Textos_dizem_a_medida_e_o_raio_que_coube()
    {
        AxisEvent ev = Pontos(100, 1, (-20, 0), (-10, 3), (10, 3), (20, 0));
        Assert.Equal("a 10.00 m do ponto   est. 4", ViarioPontos.Rotulo(ev, 0, 80));
        Assert.Equal("3.00 m a mais   est. 4+10.00", ViarioPontos.Rotulo(ev, 1, 90));

        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0, ev));
        PontoPego pego = ViarioPontos.Pegar(rede, rede.Contornos[0], 1)!;
        Assert.Equal("3 m a mais na estaca 4+10.00, concordancia de 3 m.", ViarioPontos.Contar(rede, pego, ev));
        Assert.Equal("Alargamento apagado.", ViarioPontos.Contar(rede, pego, null));
        AxisEvent menos = ViarioPontos.SemPonto(pego)!;
        Assert.Equal("Ponto apagado: o alargamento vai ate 3 m em 40 m.", ViarioPontos.Contar(Depois(rede, pego, menos), pego, menos));

        // Sem lugar para os 3 m, o texto e o aviso dizem o raio que ficou.
        AxisEvent justo = Pontos(100, 1, (-1, 0), (0, 2.5), (1, 0));
        rede = Rede(Reta("A", 0, 0, 200, 0, justo));
        pego = ViarioPontos.Pegar(rede, rede.Contornos[0], 1)!;
        Assert.Matches(@"^2\.5 m a mais na estaca 5, concordancia de \d(\.\d+)? m \(os 3 m pedidos nao couberam\)\.$", ViarioPontos.Contar(rede, pego, justo));
        Hint aviso = Assert.Single(ViarioNorms.Check(rede.Axes, rede, new EngineSettings(), new[] { Local }, 0.03), h => h.Message.StartsWith("Alargamento por pontos"));
        Assert.Equal((HintLevel.Info, "A"), (aviso.Level, aviso.Target));
        Assert.Contains("nao couberam", aviso.Message);

        // Zerado, ele deixa de existir.
        Assert.Null(ViarioPontos.OuNada(Pontos(100, 1, (-10, 0), (0, 0), (10, 0))));
        Assert.Same(justo, ViarioPontos.OuNada(justo));
    }

    /// <summary>
    /// Um ponto solto 3 mm antes do meio do alargamento arredonda para zero com o sinal de menos: o texto gravado no
    /// desenho tem de ser o mesmo "0" de quem soltou 3 mm depois.
    /// </summary>
    [Theory]
    [InlineData(-0.003)]
    [InlineData(0.003)]
    public void Ponto_no_meio_e_gravado_como_zero_sem_sinal(double u)
    {
        ViarioResult rede = Rede(Reta("A", 0, 0, 200, 0));
        AxisEvent novo = ViarioPontos.Mover(ViarioPontos.Pegar(rede, new V2(50, Face), 0.5, 1)!, u, 3.65);
        Assert.EndsWith(";E;-10:0|0:3.65|10:0", novo.Serialize());
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(novo.Pontos[1].U));

        // Eixo invertido: o ponto do meio continua em zero. E o "-0" de um desenho antigo e lido como zero.
        AxisEvent inverso = novo.Clone();
        inverso.Inverter(200);
        Assert.EndsWith(";E;-10:0|0:3.65|10:0", inverso.Serialize());
        AxisEvent antigo = AxisEvent.Parse(novo.Serialize().Replace("|0:3.65|", "|-0:3.65|"))!;
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(antigo.Pontos[1].U));
        Assert.Equal(novo.Serialize(), antigo.Serialize());
    }

    /// <summary>A transicao da superelevacao tambem nao grava "-0".</summary>
    [Fact]
    public void Numeros_gravados_nunca_saem_como_zero_negativo()
    {
        AxisEvent super = new() { Kind = AxisEventKind.Superelevacao, S = 100, Side = 1, Width = 60, Taxa = 0.04, Entrada = new TransicaoSuper(-0.001, 41) };
        Assert.DoesNotContain("-0", super.Serialize().Replace("-0.", ""));
    }
}
