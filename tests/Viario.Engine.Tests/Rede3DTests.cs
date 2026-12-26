using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Rotulos, camera e escolha da intersecao da vista 3D.</summary>
public class Rede3DTests
{
    private readonly ITestOutputHelper _out;

    public Rede3DTests(ITestOutputHelper output) => _out = output;

    private static readonly RoadSection Via = new()
    {
        Id = "V", Name = "Via", Tipo = "Coletora", Pista = 10.0, Faixas = 2, Sarjeta = 0.45, MeioFio = 0.15, Calcada = 3.0, Raio = 8.0
    };

    private static readonly RoadSection Local = new()
    {
        Id = "L", Name = "Local", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static AxisInput Reta(string key, double x0, double y0, double x1, double y1, RoadSection s) =>
        new(key, new GPath(new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }), s);

    private static ViarioRelevo Relevo(List<AxisInput> eixos, Func<V2, double>? z, EngineSettings? es = null)
    {
        ViarioResult rede = ViarioEngine.Compute(eixos, es ?? new EngineSettings());
        return ViarioRelevo.Calcular(rede, z is null ? null : eixos.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => z(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!), new RelevoOpcoes());
    }

    [Fact]
    public void Rotulos_de_um_T()
    {
        // A sobe 2% para leste; B sai para o sul descendo 5%.
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 200, 0, Via), Reta("B", 100, 0, 100, -90, Local) };
        Rede3D rede = Rede3D.Montar(Relevo(eixos, p => 100 + (0.02 * p.X) + (0.05 * p.Y)), new OpcoesCena(), new SignageOptions())!;
        foreach (Rotulo3D r in rede.Rotulos)
            _out.WriteLine($"{r.Tipo} {r.Texto} em ({r.P.X:0.0}; {r.P.Y:0.0}) z {r.Z:0.000}{(r.Desce is V2 d ? $" desce ({d.X:0.0}; {d.Y:0.0})" : "")}{(r.Alerta ? " ALERTA" : "")}");

        // Raio da secao da via que chega, nas duas esquinas.
        List<Rotulo3D> raios = rede.Rotulos.Where(r => r.Tipo == TipoRotulo.Raio).ToList();
        Assert.Equal(2, raios.Count);
        Assert.All(raios, r => Assert.StartsWith("R ", r.Texto));
        Assert.Equal(2, raios.Select(r => r.Chave).Distinct().Count());

        // Rampas: A 2% nos dois ramos, descendo para oeste; B avisa que passa de 3% na chegada.
        List<Rotulo3D> rampas = rede.Rotulos.Where(r => r.Tipo == TipoRotulo.Rampa).ToList();
        Assert.Equal(3, rampas.Count);
        Assert.All(rampas.Where(r => Math.Abs(r.P.Y) < 0.01), r => { Assert.Equal("2.0%", r.Texto); Assert.True(r.Desce!.Value.X < 0); Assert.False(r.Alerta); });
        Rotulo3D b = rampas.Single(r => r.P.Y < -1);
        Assert.True(b.Alerta);
        Assert.True(b.Desce!.Value.Y < 0);

        // Caimento: 3% dos dois lados, do eixo para o bordo.
        List<Rotulo3D> caimentos = rede.Rotulos.Where(r => r.Tipo == TipoRotulo.Caimento).ToList();
        Assert.Equal(6, caimentos.Count);
        Assert.All(caimentos, r => Assert.Equal("3.0%", r.Texto));
        Assert.All(caimentos.Where(r => r.P.Y > 0.1), r => Assert.True(r.Desce!.Value.Y > 0));

        // O encontro no bordo leva a elevacao do bordo de A.
        Assert.Contains(rede.Rotulos, r => r.Tipo == TipoRotulo.Elevacao && V2.Dist(r.P, new V2(100, -5)) < 0.01 && r.Texto == "101.850");
    }

    [Fact]
    public void Rede_plana_so_mostra_raio_e_caimento()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 200, 0, Via), Reta("B", 100, 0, 100, -90, Local) };
        Rede3D rede = Rede3D.Montar(Relevo(eixos, null), new OpcoesCena())!;
        Assert.All(rede.Rotulos, r => Assert.True(r.Tipo is TipoRotulo.Raio or TipoRotulo.Caimento));
        Assert.Contains(rede.Rotulos, r => r.Tipo == TipoRotulo.Raio);
    }

    [Fact]
    public void Janela_so_traz_rotulos_das_intersecoes_dela()
    {
        List<AxisInput> eixos = new() { Reta("A", 0, 0, 900, 0, Via) };
        for (int i = 0; i < 8; i++)
            eixos.Add(Reta("B" + i, 60 + (110 * i), 0, 60 + (110 * i), -80, Local));
        Rede3D rede = Rede3D.Montar(Relevo(eixos, p => 100), new OpcoesCena(), new SignageOptions(), new Box2(260, -20, 300, 20))!;
        Assert.Equal(2, rede.Rotulos.Count(r => r.Tipo == TipoRotulo.Raio));
        Assert.True(rede.Rotulos.All(r => r.P.X is > 240 and < 320));
        Assert.True(rede.Cena.Cores.Count > 100);
    }

    [Theory]
    [InlineData(2.0, 40, -25, true)]
    [InlineData(0.6, 12, 70, true)]
    [InlineData(1.4, 90, 0, false)]
    public void Enquadrar_cabe_a_caixa_e_nao_deixa_sobrar(double aspecto, double inclina, double giro, bool perspectiva)
    {
        Navegacao3D nav = new() { Inclinacao = inclina * Math.PI / 180, Giro = giro * Math.PI / 180, Perspectiva = perspectiva };
        Box2 caixa = new(1000, 2000, 1080, 2030);
        nav.Enquadrar(caixa, 50, 54, aspecto);
        Cena3D cena = new() { Origem = new V2(1010, 1990), Base = 48 };
        int h = 600, w = (int)(h * aspecto);
        Projecao vista = nav.Camera(cena).Projetar(w, h);
        double maior = 0;
        foreach (double x in new[] { caixa.MinX, caixa.MaxX })
        {
            foreach (double y in new[] { caixa.MinY, caixa.MaxY })
            {
                foreach (double z in new[] { 50.0, 54.0 })
                {
                    (float sx, float sy, _) = vista.Ponto(x - cena.Origem.X, y - cena.Origem.Y, z - cena.Base);
                    maior = Math.Max(maior, Math.Max(Math.Abs(sx - (w / 2.0)) / (w / 2.0), Math.Abs(sy - (h / 2.0)) / (h / 2.0)));
                }
            }
        }

        Assert.InRange(maior, 0.75, 1.0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Zoom_no_cursor_nao_tira_o_ponto_do_lugar(bool perspectiva)
    {
        Navegacao3D nav = new() { Alvo = new V2(500, 500), Elevacao = 10, Altura = 80, Perspectiva = perspectiva };
        Cena3D cena = new() { Origem = new V2(480, 520), Base = 5 };
        V2 ponto = new(517, 489);
        (float x0, float y0, _) = nav.Camera(cena).Projetar(900, 500).Ponto(ponto.X - 480, ponto.Y - 520, 12.5 - 5);
        nav.Aproximar(0.4, ponto, 12.5);
        (float x1, float y1, _) = nav.Camera(cena).Projetar(900, 500).Ponto(ponto.X - 480, ponto.Y - 520, 12.5 - 5);
        Assert.Equal(32.0, nav.Altura, 6);
        Assert.Equal(x0, x1, 0.01f);
        Assert.Equal(y0, y1, 0.01f);
    }

    [Theory]
    [InlineData(40, 450, 250, 510, 225)]
    [InlineData(40, 120, 80, 300, 410)]
    [InlineData(90, 700, 300, 200, 100)]
    public void Arrasto_leva_o_ponto_agarrado_junto_com_o_cursor(double inclina, double x0, double y0, double x1, double y1)
    {
        Navegacao3D nav = new() { Alvo = new V2(500, 500), Elevacao = 5, Altura = 80, Giro = 0.6, Inclinacao = inclina * Math.PI / 180 };
        Cena3D cena = new() { Origem = new V2(480, 520), Base = 5 };
        (double gx, double gy) = nav.Camera(cena).Projetar(900, 500).NoPlano(x0, y0, 0)!.Value;
        nav.Mover(x0, y0, x1, y1, 900, 500);
        (float x, float y, _) = nav.Camera(cena).Projetar(900, 500).Ponto(gx, gy, 0);
        Assert.Equal(x1, x, 0.05f);
        Assert.Equal(y1, y, 0.05f);
    }

    [Fact]
    public void Arrasto_acima_do_horizonte_nao_dispara()
    {
        Navegacao3D nav = new() { Alvo = new V2(500, 500), Altura = 80, Giro = 0.3, Inclinacao = 0.06 };
        nav.Mover(450, 20, 470, 60, 900, 500);
        Assert.InRange(V2.Dist(nav.Alvo, new V2(500, 500)), 1, 60);
    }

    [Fact]
    public void Foco_vai_para_a_intersecao_nova_e_depois_para_a_mexida()
    {
        EngineSettings es = new();
        List<AxisInput> a = new() { Reta("A", 0, 0, 400, 0, Via), Reta("B", 60, 0, 60, -90, Local) };
        ViarioResult r0 = ViarioEngine.Compute(a, es);
        ViarioResult igual = ViarioEngine.Compute(a, es);
        Assert.Null(Foco3D.Mudou(r0, igual, new V2(0, 0)));

        List<AxisInput> b = new(a) { Reta("__NOVO__", 300, -80, 300, 0, Local) };
        ViarioResult r1 = ViarioEngine.Compute(b, es);
        int novo = Foco3D.Mudou(r0, r1, new V2(0, 0))!.Value;
        Assert.Equal(300, r1.Nodes[novo].Point.X, 3);

        // So o raio de uma esquina de B mudou.
        EngineSettings raio = es.Clone();
        raio.CornerRadius[r0.Corners[0].Key] = 12;
        ViarioResult r2 = ViarioEngine.Compute(a, raio);
        int mexido = Foco3D.Mudou(r0, r2, new V2(400, 0))!.Value;
        Assert.Equal(60, r2.Nodes[mexido].Point.X, 3);
        Assert.Null(Foco3D.Mudou(r0, r2, new V2(400, 0), soNova: true));

        Box2 caixa = Foco3D.Caixa(r2, mexido);
        Assert.InRange(caixa.MaxX - caixa.MinX, 20, 60);
    }
}
