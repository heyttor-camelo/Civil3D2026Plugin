using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>Arraste do trecho tomando o lugar dos vizinhos (faixa toda preenchida: 0-100, 100-200, 200-300).</summary>
public class ArrasteTests
{
    private static readonly (int, double, double)[] Cheia = { (1, 0, 100), (2, 100, 200), (3, 200, 300) };

    private static List<(int Id, double Inicio, double Fim)> Calc(int grip, double ds)
        => ArrasteTrecho.Calcular(2, 100, 200, 0, 300, grip, ds, Cheia);

    [Fact]
    public void FimAvancaSobreOVizinho()
    {
        var r = Calc(1, 30);
        Assert.Equal(new[] { (2, 100.0, 230.0), (3, 230.0, 300.0) }, r);
    }

    [Fact]
    public void InicioRecuaSobreOVizinho()
    {
        var r = Calc(0, -40);
        Assert.Equal(new[] { (2, 60.0, 200.0), (1, 0.0, 60.0) }, r);
    }

    [Fact]
    public void EncolherNaoMexeNoVizinho()
    {
        Assert.Equal(new[] { (2, 100.0, 170.0) }, Calc(1, -30));
        Assert.Equal(new[] { (2, 130.0, 200.0) }, Calc(0, 30));
    }

    [Fact]
    public void MoverTomaOLugarDaFrenteEQuemEstavaAtrasAcompanha()
    {
        var r = Calc(2, 50);
        Assert.Equal(new[] { (2, 150.0, 250.0), (1, 0.0, 150.0), (3, 250.0, 300.0) }, r);
        r = Calc(2, -50);
        Assert.Equal(new[] { (2, 50.0, 150.0), (1, 0.0, 50.0), (3, 150.0, 300.0) }, r);
    }

    [Fact]
    public void VizinhoCobertoInteiroSai()
    {
        // o fim vai ate a ponta da faixa: o trecho 3 some (Inicio = Fim)
        var r = Calc(1, 500);
        Assert.Equal(new[] { (2, 100.0, 300.0), (3, 200.0, 200.0) }, r);
        // sobra menor que o minimo tambem sai
        r = Calc(1, 99.95);
        Assert.Equal((3, 200.0, 200.0), r[1]);
    }

    [Fact]
    public void ParaNaPontaDaFaixa()
    {
        var r = Calc(2, 1000);
        Assert.Equal((2, 200.0, 300.0), r[0]);
        Assert.Contains((1, 0.0, 200.0), r);
        Assert.Contains((3, 200.0, 200.0), r);
    }

    [Fact]
    public void VizinhoAfastadoSoMudaQuandoAlcancado()
    {
        var outros = new[] { (1, 0.0, 50.0), (3, 250.0, 300.0) };
        Assert.Equal(new[] { (2, 100.0, 240.0) }, ArrasteTrecho.Calcular(2, 100, 200, 0, 300, 1, 40, outros));
        Assert.Equal(new[] { (2, 100.0, 260.0), (3, 260.0, 300.0) }, ArrasteTrecho.Calcular(2, 100, 200, 0, 300, 1, 60, outros));
        // ao mover, vizinho que nao estava encostado nao acompanha
        Assert.Equal(new[] { (2, 120.0, 220.0) }, ArrasteTrecho.Calcular(2, 100, 200, 0, 300, 2, 20, outros));
    }

    [Fact]
    public void TrechoJaSobrepostoFicaComoEsta()
    {
        var outros = new[] { (5, 150.0, 260.0) };
        Assert.Equal(new[] { (2, 100.0, 280.0) }, ArrasteTrecho.Calcular(2, 100, 200, 0, 300, 1, 80, outros));
    }
}
