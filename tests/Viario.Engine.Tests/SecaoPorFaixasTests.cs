using Civil3D2026Plugin.Modules.Viario;
using Xunit;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Secao montada faixa a faixa: medidas derivadas, rede, corte na estaca, cotas, sinalizacao e avisos.</summary>
public class SecaoPorFaixasTests
{
    /// <summary>Calcada, estacionamento, uma faixa por sentido, onibus, ciclofaixa e calcada (14,50 m de pista).</summary>
    private const string Avenida = "CAL2.5;EST2.5;ROL3.5-;ROL3.5+;ONI3.5+;CIC1.5+;CAL3";

    private static RoadSection Secao(string faixas, bool naDivisao = false, string tipo = "Coletora")
    {
        RoadSection s = new() { Id = "P9", Name = "Teste", Tipo = tipo, Sarjeta = 0.30, MeioFio = 0.15, Raio = 6.0, Velocidade = 50 };
        s.Compor(ViarioFaixas.Ler(faixas)!, naDivisao);
        return s;
    }

    private static AxisInput Eixo(string key, RoadSection s, double x0, double y0, double x1, double y1, params AxisEvent[] eventos) =>
        new(key, new GPath(new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }), s, null, eventos);

    private static ViarioResult Rede(params AxisInput[] eixos) => ViarioEngine.Compute(eixos, new EngineSettings());

    private static PerfilVia Corte(AxisInput eixo, double s, params AxisInput[] outros) =>
        ViarioCorte.NaEstaca(eixo, s, new IndiceDeLinhas(Rede(outros.Prepend(eixo).ToArray())));

    private static string Texto(PerfilVia p) => string.Join(" ", p.Pecas.Select(x =>
        $"{x.Tipo}:{x.De.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}/{x.Ate.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}"));

    private static void Encostadas(PerfilVia p)
    {
        for (int i = 1; i < p.Pecas.Count; i++)
            Assert.Equal(p.Pecas[i - 1].Ate, p.Pecas[i].De, 2);
    }

    // ---------------------------------------------------------------- medidas

    [Fact]
    public void ComporRefazOsCamposDeSempre()
    {
        RoadSection s = Secao(Avenida);
        Assert.True(s.PorFaixas);
        Assert.Equal(14.5, s.Pista, 6);
        Assert.Equal(0.0, s.Canteiro);
        Assert.Equal(3, s.Faixas); // rolamento e onibus
        Assert.Equal(3.0, s.Calcada, 6);
        Assert.Equal(Lados.Ambos, s.LadosCalcada);
        Assert.Equal(2.5, s.CalcadaEm(RoadSection.Esquerda), 6);
        Assert.Equal(3.0, s.CalcadaEm(RoadSection.Direita), 6);
        Assert.Equal(7.25, s.PistaEm(RoadSection.Esquerda), 6);
        Assert.Equal(7.25, s.PistaEm(RoadSection.Direita), 6);
        Assert.Equal(14.5 + (2 * 0.45) + 5.5, s.TotalWidth, 6);
        Assert.False(s.Simetrica);
    }

    [Fact]
    public void EixoNaDivisaoDaMeiasPistasDiferentes()
    {
        RoadSection s = Secao(Avenida, naDivisao: true);
        Assert.Equal(6.0, s.PistaEm(RoadSection.Esquerda), 6);
        Assert.Equal(8.5, s.PistaEm(RoadSection.Direita), 6);

        // As linhas da rede saem com cada meia pista.
        AxisInput a = Eixo("A", s, 0, 0, 100, 0);
        double[] faces = Rede(a).Lines.Where(l => l.Level == EdgeLevel.FaceMF).Select(l => Math.Round(l.Segs[0].A.Y, 3)).OrderBy(v => v).ToArray();
        Assert.Equal(new[] { -8.8, 6.3 }, faces);

        // Via de um sentido nao tem divisao: fica no centro.
        RoadSection unica = Secao("ROL3.5+;ROL3.5+;EST2.5", naDivisao: true);
        Assert.Equal(4.75, unica.PistaEm(RoadSection.Esquerda), 6);
        Assert.Equal(4.75, unica.PistaEm(RoadSection.Direita), 6);
    }

    [Fact]
    public void ComCanteiroOEixoFicaNoCentroDele()
    {
        RoadSection s = Secao("CAL2;ROL3.5-;ROL3.5-;CAN4;ROL3.5+;ONI3.5+;CIC2.5;CAL2");
        Assert.Equal(4.0, s.Canteiro, 6);
        Assert.Equal(16.5, s.Pista, 6);
        Assert.Equal(9.0, s.PistaEm(RoadSection.Esquerda), 6);
        Assert.Equal(11.5, s.PistaEm(RoadSection.Direita), 6);
        FaixaPosta canteiro = s.FaixasPostas().Single(f => f.Faixa.Tipo == TipoFaixa.Canteiro);
        Assert.Equal(2.0, canteiro.De, 6);
        Assert.Equal(-2.0, canteiro.Ate, 6);
    }

    [Theory]
    [InlineData("CAL2;CAL2")]                            // sem pista
    [InlineData("ROL3.5+;CAL2;ROL3.5+")]                 // calcada no meio
    [InlineData("CAN2;ROL3.5+;ROL3.5+")]                 // canteiro na ponta
    [InlineData("ROL3-;CAN2;ROL3+;CAN2;ROL3+")]          // dois canteiros
    [InlineData("ROL0+;ROL3.5+")]                        // largura zero
    [InlineData("XXX3")]                                 // texto estranho
    [InlineData("ROLabc+")]
    [InlineData("")]
    public void TextoQueNaoFormaSecaoERecusado(string texto) => Assert.Null(ViarioFaixas.Ler(texto));

    [Fact]
    public void TextoGravadoVaiEVolta()
    {
        List<Faixa> f = ViarioFaixas.Ler(Avenida)!;
        Assert.Equal(Avenida, ViarioFaixas.Texto(f));
        Assert.True(ViarioFaixas.Iguais(f, ViarioFaixas.Ler(ViarioFaixas.Texto(f))!));

        // A secao com o maximo de faixas cabe num texto do DWG (255 letras).
        List<Faixa> cheia = Enumerable.Range(0, ViarioFaixas.Maximo).Select(_ => new Faixa(TipoFaixa.Rolamento, 12.3456, -1)).ToList();
        Assert.True(ViarioFaixas.Texto(cheia).Length <= 255);
        Assert.Equal(ViarioFaixas.Maximo, ViarioFaixas.Ler(ViarioFaixas.Texto(cheia))!.Count);
    }

    [Fact]
    public void CopiaELeituraDoRetratoGuardamAsFaixas()
    {
        RoadSection s = Secao(Avenida, naDivisao: true);
        s.LarguraDisponivel = 22.0;
        RoadSection copia = s.Clone();
        s.FaixasIguais();
        Assert.True(copia.PorFaixas);
        Assert.False(s.PorFaixas);
        Assert.Equal(0, s.Faixas); // pista mista: o numero de faixas volta a sair da largura

        string json = ViarioDump.Serialize("x.dwg", new[] { Eixo("A", copia, 0, 0, 100, 0) }, new EngineSettings(), 0);
        RoadSection lida = ViarioDump.Deserialize(json).Axes[0].Section;
        Assert.Equal(ViarioFaixas.Texto(copia.Composicao), ViarioFaixas.Texto(lida.Composicao));
        Assert.True(lida.EixoNaDivisao);
        Assert.Equal(22.0, lida.LarguraDisponivel);
        Assert.Equal(copia.PistaEm(1), lida.PistaEm(1), 9);
    }

    [Fact]
    public void SecaoDeFaixasIguaisConvertidaNaoMudaARede()
    {
        RoadSection antes = new() { Id = "P3", Pista = 14.0, Canteiro = 4.0, Faixas = 4, Velocidade = 60, Tipo = "Arterial", Calcada = 3.5, Raio = 10.0 };
        RoadSection depois = antes.Clone();
        depois.Compor(ViarioFaixas.DaSecao(antes), false);
        Assert.Equal("CAL3.5;ROL3.5-;ROL3.5-;CAN4;ROL3.5+;ROL3.5+;CAL3.5", ViarioFaixas.Texto(depois.Composicao));
        Assert.True(depois.Simetrica);

        string Linhas(RoadSection s) => string.Join("\n", Rede(Eixo("A", s, 0, 0, 200, 0), Eixo("B", s, 100, -80, 100, 80)).Lines
            .Select(l => $"{l.Level} {string.Join(" ", l.Segs.Select(g => $"{g.A}{g.B}{g.Bulge:0.######}"))}"));
        Assert.Equal(Linhas(antes), Linhas(depois));
    }

    // ---------------------------------------------------------------- operacoes da janela

    [Fact]
    public void EspelharRepeteOLadoComSentidoContrario()
    {
        List<Faixa> f = ViarioFaixas.Ler("CAL1;ROL3-;ROL3.5+;ONI3.5+;CIC1.5+;CAL3")!;
        Assert.Equal("CAL3;CIC1.5-;ONI3.5-;ROL3.5-;ROL3.5+;ONI3.5+;CIC1.5+;CAL3", ViarioFaixas.Texto(ViarioFaixas.Espelhar(f, ladoEsquerdo: false)));
        Assert.Equal("CAL1;ROL3-;ROL3+;CAL1", ViarioFaixas.Texto(ViarioFaixas.Espelhar(f, ladoEsquerdo: true)));

        List<Faixa> c = ViarioFaixas.Ler("ROL3-;CAN2;ROL3.5+;EST2.5;CAL3")!;
        Assert.Equal("CAL3;EST2.5;ROL3.5-;CAN2;ROL3.5+;EST2.5;CAL3", ViarioFaixas.Texto(ViarioFaixas.Espelhar(c, ladoEsquerdo: false)));
        Assert.Equal("CAL3;EST2.5;ROL3.5-;CAN2;ROL3+", ViarioFaixas.Texto(ViarioFaixas.Inverter(c)));
    }

    [Fact]
    public void IncluirPoeCadaTipoNoLugarCerto()
    {
        RoadSection s = new() { Tipo = "Coletora" };
        List<Faixa> f = ViarioFaixas.Ler("CAL2;ROL3-;ROL3+")!;
        Assert.Equal(3, ViarioFaixas.Incluir(f, TipoFaixa.Calcada, 1, s));          // a ponta livre
        Assert.Equal(2, ViarioFaixas.Incluir(f, TipoFaixa.Canteiro, 0, s));         // entre os sentidos
        Assert.Equal(4, ViarioFaixas.Incluir(f, TipoFaixa.Onibus, 3, s));           // a direita da marcada, mesmo sentido
        Assert.Equal(5, ViarioFaixas.Incluir(f, TipoFaixa.Estacionamento, 5, s));   // marcada a calcada: antes dela
        Assert.Equal("CAL2;ROL3-;CAN2;ROL3+;ONI3.5+;EST2.5;CAL2.5", ViarioFaixas.Texto(f));
        Assert.Null(ViarioFaixas.Validar(f));
        Assert.Equal(RoadSection.Esquerda, ViarioFaixas.LadoDe(f, 1));
        Assert.Equal(RoadSection.Direita, ViarioFaixas.LadoDe(f, 3));
    }

    // ---------------------------------------------------------------- corte na estaca

    [Fact]
    public void CorteNoMeioDaQuadraEOMesmoDaSecao()
    {
        foreach (bool naDivisao in new[] { false, true })
        {
            RoadSection s = Secao(Avenida, naDivisao);
            PerfilVia nominal = ViarioCorte.Nominal(s);
            PerfilVia medido = Corte(Eixo("A", s, 0, 0, 100, 0), 40);
            Encostadas(nominal);
            Assert.Equal(Texto(nominal), Texto(medido));
            Assert.Equal(s.TotalWidth, medido.Total, 3);
            Assert.False(medido.AbertoEsquerda || medido.AbertoDireita);
        }

        Assert.Equal("Calcada:10.20/7.70 MeioFio:7.70/7.55 Sarjeta:7.55/7.25 Estacionamento:7.25/4.75 Rolamento:4.75/1.25 " +
                     "Rolamento:1.25/-2.25 Onibus:-2.25/-5.75 Ciclofaixa:-5.75/-7.25 Sarjeta:-7.25/-7.55 MeioFio:-7.55/-7.70 Calcada:-7.70/-10.70",
            Texto(ViarioCorte.Nominal(Secao(Avenida))));
    }

    [Fact]
    public void CorteTambemValeParaSecaoDeFaixasIguais()
    {
        RoadSection s = new() { Pista = 14.0, Canteiro = 4.0, Faixas = 4, Calcada = 2.0, LadosCalcada = Lados.Direita };
        PerfilVia medido = Corte(Eixo("A", s, 0, 0, 100, 0), 50);
        Encostadas(medido);
        Assert.Equal(Texto(ViarioCorte.Nominal(s)), Texto(medido));
        Assert.Equal(new[] { -1, -1, 1, 1 }, medido.Pecas.Where(p => p.Tipo == TipoPeca.Rolamento).Select(p => p.Sentido).ToArray());
    }

    [Fact]
    public void CorteNoCruzamentoEmTFicaAbertoSoDoLadoDaTransversal()
    {
        RoadSection s = Secao(Avenida);
        AxisInput a = Eixo("A", s, 0, 0, 200, 0);
        AxisInput b = Eixo("B", s, 100, 0, 100, -90); // sai para a direita de A
        PerfilVia p = Corte(a, 100, b);
        Assert.True(p.AbertoDireita);
        Assert.False(p.AbertoEsquerda);
        Assert.Equal(TipoPeca.Calcada, p.Pecas[0].Tipo);
        Assert.Equal(TipoPeca.Ciclofaixa, p.Pecas[^1].Tipo); // termina na ultima faixa
        Encostadas(p);
        Assert.False(Corte(a, 60, b).AbertoDireita);
    }

    [Fact]
    public void CorteMostraOAlargamento()
    {
        RoadSection s = Secao(Avenida);
        AxisEvent alarg = new() { Kind = AxisEventKind.Alargamento, S = 100, Dir = -1, Side = 1, Width = 3.0, Length = 30, Taper = 20 };
        AxisInput a = Eixo("A", s, 0, 0, 200, 0, alarg);
        AxisInput b = Eixo("B", s, 100, -90, 100, 90);
        PerfilVia p = Corte(a, 70, b);
        PecaPerfil extra = p.Pecas.Single(x => x.Tipo == TipoPeca.Sobra);
        Assert.Equal(3.0, extra.Largura, 2);
        Assert.Equal("ALARGAMENTO", extra.Nota);
        Assert.True(extra.Meio < 0); // quem chega pela esquerda do no (Dir -1) anda na direita do eixo
        Assert.Equal(s.TotalWidth + 3.0, p.Total, 2);
        Encostadas(p);
    }

    [Fact]
    public void CorteMostraConversaoEAberturaNoCanteiro()
    {
        RoadSection s = Secao("CAL2;ROL3.5-;ROL3.5-;CAN6;ROL3.5+;ROL3.5+;CAL2", tipo: "Arterial");
        // O motor guarda pelo menos 0,30 m de canteiro de cada lado do eixo: 2,5 m cabem em 6 m.
        AxisEvent baia = new() { Kind = AxisEventKind.Baia, S = 100, Dir = -1, Side = -1, Width = 2.5, Length = 30, Taper = 15 };
        AxisEvent abertura = new() { Kind = AxisEventKind.Abertura, S = 160, Length = 14 };
        AxisInput a = Eixo("A", s, 0, 0, 200, 0, baia, abertura);
        AxisInput b = Eixo("B", Secao("ROL3.5-;ROL3.5+"), 100, -90, 100, 90);

        PerfilVia p = Corte(a, 70, b);
        PecaPerfil conversao = p.Pecas.Single(x => x.Tipo == TipoPeca.Sobra);
        Assert.Equal("CONVERSÃO", conversao.Nota);
        Assert.Equal(2.5, conversao.Largura, 2);
        Assert.Equal(3.5, p.Pecas.Single(x => x.Tipo == TipoPeca.Canteiro).Largura, 2);
        Encostadas(p);

        PerfilVia q = Corte(a, 160, b);
        Assert.DoesNotContain(q.Pecas, x => x.Tipo == TipoPeca.Canteiro);
        Assert.Equal("ABERTURA", q.Pecas.Single(x => x.Tipo == TipoPeca.Sobra).Nota);
        Encostadas(q);
    }

    [Fact]
    public void CorteMostraAGotaNoEixo()
    {
        RoadSection s = Secao("ROL3.5-;ROL3.5+");
        AxisEvent gota = new() { Kind = AxisEventKind.Gota, S = 100, Dir = -1, Width = 1.2, Length = 14, Taper = 10, Gap = 1.5 };
        AxisInput a = Eixo("A", s, 0, 0, 200, 0, gota);
        AxisInput b = Eixo("B", s, 100, -90, 100, 90);
        PerfilVia p = Corte(a, 100 - 3.5 - 1.5 - 3.0, b);
        PecaPerfil ilha = p.Pecas.Single(x => x.Tipo == TipoPeca.Ilha);
        Assert.InRange(ilha.Largura, 0.5, 1.2);
        Assert.All(p.Pecas.Where(x => x.Tipo == TipoPeca.Rolamento), x => Assert.Equal(3.5, x.Largura, 2));
        Encostadas(p);
    }

    [Fact]
    public void FaixaEmCimaDoEixoNaoEPartida()
    {
        PerfilVia p = ViarioCorte.Nominal(Secao("ROL3-;ROL3+;ROL3+"));
        Assert.Equal(new[] { 4.5, 1.5, -1.5 }, p.Pecas.Where(x => x.Tipo == TipoPeca.Rolamento).Select(x => Math.Round(x.De, 6)).ToArray());
    }

    [Fact]
    public void CursorFicaNoMesmoEixoDentroDoCruzamento()
    {
        RoadSection s = Secao("ROL3.5-;ROL3.5+");
        AxisInput a = Eixo("A", s, 0, 0, 200, 0), b = Eixo("B", s, 100, -90, 100, 90);
        AxisInput[] eixos = { a, b };
        V2 p = new(101, 1.5); // um pouco mais perto de B
        Assert.Equal("B", ViarioCorte.NoPonto(eixos, p, null)!.Value.Eixo.Key);
        Assert.Equal("A", ViarioCorte.NoPonto(eixos, p, "A")!.Value.Eixo.Key);
        (AxisInput _, double estaca, double off) = ViarioCorte.NoPonto(eixos, new V2(40, 2), "B")!.Value;
        Assert.Equal(40, estaca, 6);
        Assert.Equal(2, off, 6);
        Assert.Null(ViarioCorte.NoPonto(eixos, new V2(40, 30), "A"));
    }

    // ---------------------------------------------------------------- desenho do corte

    private static PerfilDesenho Desenho(PerfilVia p, double w = 600, double h = 240, (double, double)? caimentos = null) =>
        PerfilDesenho.Montar(p, w, h, new PerfilOpcoes { Caimentos = caimentos });

    private static List<string> Escritos(PerfilDesenho d) => d.Tracos.OfType<TracoTexto>().Select(t => t.Texto).ToList();

    [Fact]
    public void PontoDoDesenhoAchaAFaixa()
    {
        PerfilVia p = ViarioCorte.Nominal(Secao(Avenida));
        PerfilDesenho d = Desenho(p);
        Assert.All(p.Pecas, x => Assert.Equal(x.Indice, d.FaixaEm(d.Px(-x.Meio))));
        Assert.Equal(Enumerable.Range(0, 7), p.Pecas.Select(x => x.Indice).Where(i => i >= 0).Distinct());
        Assert.Equal(-1, d.FaixaEm(2)); // fora da via
        Assert.Equal(3.2, d.Afastamento(d.Px(3.2)), 9);
    }

    [Fact]
    public void EscalaDoDesenhoNaoPulaNoCruzamento()
    {
        RoadSection s = Secao(Avenida);
        AxisInput a = Eixo("A", s, 0, 0, 200, 0);
        AxisInput b = Eixo("B", s, 100, 0, 100, -90);
        PerfilDesenho quadra = Desenho(Corte(a, 40, b)), cruzamento = Desenho(Corte(a, 100, b));
        Assert.Equal(quadra.Escala, cruzamento.Escala, 6);
        Assert.Equal(quadra.Centro, cruzamento.Centro, 6);
        Assert.DoesNotContain("CRUZAMENTO", Escritos(quadra));
        Assert.Contains("CRUZAMENTO", Escritos(cruzamento));
    }

    [Fact]
    public void DesenhoCotaOTotalEALarguraDisponivel()
    {
        RoadSection s = Secao(Avenida); // 20,90 m no total
        Assert.Contains("20.9", Escritos(Desenho(ViarioCorte.Nominal(s))));
        Assert.DoesNotContain(Escritos(Desenho(ViarioCorte.Nominal(s))), t => t.StartsWith("DISPON"));
        s.LarguraDisponivel = 20;
        Assert.Contains("DISPONÍVEL 20, FALTA 0.9", Escritos(Desenho(ViarioCorte.Nominal(s))));
        s.LarguraDisponivel = 22;
        Assert.Contains("DISPONÍVEL 22, SOBRA 1.1", Escritos(Desenho(ViarioCorte.Nominal(s))));
    }

    [Theory]
    [InlineData(Avenida)]
    [InlineData("CAL2;ROL3.5-;ROL3.5-;CAN4;ROL3.5+;ONI3.5+;CIC2.5;CAL2")]
    [InlineData("ROL3-;ROL3+")]
    [InlineData(Avenida, 0.03, 0.03)]
    [InlineData(Avenida, -0.04, 0.04)]
    [InlineData("CAL2;ROL3.5-;ROL3.5-;CAN4;ROL3.5+;ONI3.5+;CIC2.5;CAL2", 0.10, -0.10)]
    [InlineData("ROL3-;ROL3+", 0.12, -0.12)]
    public void TextosDoDesenhoNaoSeEncostam(string faixas, double esquerda = 0, double direita = 0)
    {
        RoadSection s = Secao(faixas);
        s.LarguraDisponivel = 18;
        foreach (double w in new[] { 260.0, 420, 700, 1200 })
        {
            foreach (double h in new[] { 170.0, 240, 420 })
            {
                TracoTexto[] textos = Desenho(ViarioCorte.Nominal(s), w, h, esquerda == 0 ? null : (esquerda, direita)).Tracos.OfType<TracoTexto>().ToArray();
                (double X0, double X1, double Y0, double Y1)[] caixas = textos.Select(t =>
                {
                    double largura = t.Texto.Length * t.Tamanho * 0.55;
                    double x0 = t.X - (t.Lado == Alinhado.Centro ? largura / 2 : t.Lado == Alinhado.Direita ? largura : 0);
                    return (x0, x0 + largura, t.Y + 1, t.Y + t.Tamanho);
                }).ToArray();
                for (int i = 0; i < caixas.Length; i++)
                {
                    for (int j = i + 1; j < caixas.Length; j++)
                    {
                        bool encosta = caixas[i].X0 < caixas[j].X1 && caixas[j].X0 < caixas[i].X1 && caixas[i].Y0 < caixas[j].Y1 && caixas[j].Y0 < caixas[i].Y1;
                        Assert.False(encosta, $"{w}x{h}: '{textos[i].Texto}' em cima de '{textos[j].Texto}'");
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- cotas, sinalizacao, avisos

    [Fact]
    public void CotasUsamAsDivisasDasFaixas()
    {
        AxisInput a = Eixo("A", Secao(Avenida), 0, 0, 100, 0);
        ViarioResult r = Rede(a);
        double[] simples = ViarioDimensionPlan.Breaks(a, 50, r, detail: false).Select(v => Math.Round(v, 3)).ToArray();
        Assert.Equal(new[] { -10.7, -7.7, -7.25, -5.75, -2.25, 1.25, 4.75, 7.25, 7.7, 10.2 }, simples);
        double[] detalhe = ViarioDimensionPlan.Breaks(a, 50, r, detail: true).Select(v => Math.Round(v, 3)).ToArray();
        Assert.Equal(simples.Length + 2, detalhe.Length);
        Assert.Contains(-7.55, detalhe);
    }

    private static List<MarkLine> Marcas(SignageOptions o, params AxisInput[] eixos) => ViarioSignage.Build(eixos, Rede(eixos), o);

    private static double[] Offsets(IEnumerable<MarkLine> marcas) =>
        marcas.Select(m => Math.Round(m.Segs[0].A.Y, 3)).Distinct().OrderBy(v => v).ToArray();

    [Fact]
    public void SinalizacaoSegueCadaDivisa()
    {
        List<MarkLine> m = Marcas(new SignageOptions(), Eixo("A", Secao(Avenida), 0, 0, 100, 0));
        MarkLine[] amarelas = m.Where(x => x.Kind == "LFO").ToArray();
        Assert.All(amarelas, x => Assert.True(x.Yellow));
        Assert.Equal(new[] { 1.25 }, Offsets(amarelas));                                        // divisao de sentidos
        Assert.Equal(new[] { 4.75 }, Offsets(m.Where(x => x.Kind == "MER")));                   // estacionamento
        Assert.Equal(new[] { -2.25 }, Offsets(m.Where(x => x.Kind == "MFE")));                  // onibus
        Assert.Equal(new[] { -5.75 }, Offsets(m.Where(x => x.Kind == "MCI" && !x.Red)));        // ciclofaixa: branca
        Assert.Equal(new[] { -5.9 }, Offsets(m.Where(x => x.Kind == "MCI" && x.Red)));          // e vermelha por dentro
        Assert.DoesNotContain(m, x => x.Kind == "LMS");
    }

    [Fact]
    public void ViaDeUmSentidoNaoTemAmarelaNemRetencaoNaSaida()
    {
        RoadSection mao = Secao("CAL2;ROL3.5+;ROL3.5+;EST2.5;CAL2");
        AxisInput a = Eixo("A", mao, 0, 0, 200, 0);
        AxisInput b = Eixo("B", Secao("ROL3.5-;ROL3.5+"), 100, -90, 100, 90);
        List<MarkLine> m = Marcas(new SignageOptions(), a, b);

        // Em A (y perto de zero, longe do no): so branca. A amarela que existe e a de B.
        Assert.DoesNotContain(m, x => x.Kind == "LFO" && x.Segs.All(s => Math.Abs(s.A.X - 100) > 20));
        MarkLine[] retencaoA = m.Where(x => x.Kind == "LRE" && Math.Abs(x.Segs[0].A.X - x.Segs[0].B.X) < 1e-6).ToArray();
        MarkLine unica = Assert.Single(retencaoA);
        Assert.True(unica.Segs[0].A.X < 100);                       // so na chegada (antes do no)
        Assert.Equal(7.0, unica.Segs[0].Length, 3);                 // as duas faixas, sem o estacionamento
        Assert.Contains(m, x => x.Kind == "FTP" && x.Segs[0].A.X > 100 && Math.Abs(x.Segs[0].A.Y) < 4); // pedestres nos dois lados
    }

    [Fact]
    public void OnibusNoContrafluxoTemLinhaAmarelaDupla()
    {
        List<MarkLine> m = Marcas(new SignageOptions(), Eixo("A", Secao("ONI3.5-;ROL3.5+;ROL3.5+"), 0, 0, 100, 0));
        MarkLine[] mfe = m.Where(x => x.Kind == "MFE").ToArray();
        Assert.All(mfe, x => Assert.True(x.Yellow));
        Assert.Equal(new[] { 1.65, 1.85 }, Offsets(mfe));
        Assert.DoesNotContain(m, x => x.Kind == "LFO");
    }

    [Fact]
    public void AvisaLarguraQueNaoCabeEFaixaEstreita()
    {
        RoadSection s = Secao("CAL2.5;EST2;ROL2.9-;ROL3.5+;CIC0.9+;CAL1");
        s.LarguraDisponivel = 13.0;
        Assert.Equal(12.8 + 0.9 - 13.0, s.Excesso, 6);

        AxisInput a = Eixo("A", s, 0, 0, 100, 0);
        List<string> avisos = ViarioNorms.Check(new[] { a }, Rede(a), new EngineSettings(), new[] { s }, 0.03)
            .Where(h => h.Level == HintLevel.Atencao).Select(h => h.Message).ToList();
        Assert.Contains(avisos, m => m.Contains("largura total de 13.7 m passa 0.7 m da largura disponivel"));
        Assert.Contains(avisos, m => m.Contains("rolamento de 2.9 m abaixo do minimo de 3 m"));
        Assert.Contains(avisos, m => m.Contains("ciclofaixa de 0.9 m num sentido"));
        Assert.Contains(avisos, m => m.Contains("estacionamento de 2 m"));
        Assert.Contains(avisos, m => m.Contains("calcada de 1 m"));

        s.LarguraDisponivel = 13.7;
        Assert.Equal(0.0, s.Excesso);
        s.LarguraDisponivel = 0;
        Assert.Equal(0.0, s.Excesso);
    }

    [Fact]
    public void FontesDosAvisosAbremAConsulta()
    {
        foreach (string fonte in new[] { "MBST VIII Tab.4.1", "Prioridade ao Onibus p.16", "IPR-740 Tab.72" })
            Assert.Equal("especiais", ViarioReference.Find(fonte)?.Id);
        Assert.Equal("sinal", ViarioReference.Find("MBST Vol. IV")?.Id);
    }

    [Fact]
    public void CorteAcompanhaOAlargamentoPorPontos()
    {
        AxisEvent pontos = new AxisEvent { Kind = AxisEventKind.Pontos, S = 0, Side = RoadSection.Esquerda }
            .ComPontos(new[] { new PontoBordo(30, 0, 3), new PontoBordo(40, 5, 3), new PontoBordo(60, 5, 3), new PontoBordo(70, 0, 3) });
        AxisInput a = Eixo("A", Secao(Avenida), 0, 0, 100, 0, pontos);
        PerfilVia antes = Corte(a, 10), meio = Corte(a, 50), rampa = Corte(a, 35);

        // Cinco metros a mais de um lado so; o outro e a calcada continuam com a medida da secao.
        Assert.Equal(antes.Esquerda + 5.0, meio.Esquerda, 2);
        Assert.Equal(antes.Direita, meio.Direita, 2);
        Assert.Equal(antes.Pecas[0].Ate - antes.Pecas[0].De, meio.Pecas[0].Ate - meio.Pecas[0].De, 2);
        Assert.InRange(rampa.Esquerda - antes.Esquerda, 2.0, 3.0);
        Encostadas(meio);
        Encostadas(rampa);
    }
}
