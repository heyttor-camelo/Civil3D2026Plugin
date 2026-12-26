using Civil3D2026Plugin.Modules.Viario;
using Xunit;

namespace Viario.Engine.Tests;

/// <summary>Greide lido do desenho (Profile) e escolha da Surface que serve de terreno.</summary>
public sealed class GreideTests
{
    [Fact]
    public void ProfileInteiroFicaComoEsta()
    {
        Greide g = Greide.DoProfile(new[] { (0.0, 100.0), (50.0, 102.0), (120.0, 101.0) }, 120.0)!;
        Assert.Equal(FonteGreide.Civil, g.Fonte);
        Assert.Equal(new[] { 0.0, 50.0, 120.0 }, g.Estacas);
        Assert.Equal(101.0, g.Em(25.0), 9);
        Assert.Equal(101.5, g.Em(85.0), 9);
    }

    [Fact]
    public void ForaDoProfileARampaSegueTrintaMetrosEDepoisFicaEmNivel()
    {
        // Profile da estaca 100 a 200 num eixo de 400 m, subindo 4%.
        Greide g = Greide.DoProfile(new[] { (100.0, 50.0), (200.0, 54.0) }, 400.0)!;
        Assert.Equal(52.0, g.Em(150.0), 9);
        Assert.Equal(54.8, g.Em(220.0), 9);
        Assert.Equal(55.2, g.Em(230.0), 9);
        Assert.Equal(55.2, g.Em(400.0), 9);
        Assert.Equal(49.2, g.Em(80.0), 9);
        Assert.Equal(48.8, g.Em(70.0), 9);
        Assert.Equal(48.8, g.Em(0.0), 9);
    }

    [Fact]
    public void ProfileComUmPontoSoNaoServe()
    {
        Assert.Null(Greide.DoProfile(new[] { (10.0, 50.0) }, 100.0));
        Assert.Null(Greide.DoProfile(System.Array.Empty<(double, double)>(), 100.0));
    }

    [Theory]
    [InlineData("TN", 2)]
    [InlineData("TN_R02", 2)]
    [InlineData("tn01", 2)]
    [InlineData("EG", 2)]
    [InlineData("Existing Ground", 2)]
    [InlineData("Terreno Natural", 2)]
    [InlineData("MDT-LIDAR", 2)]
    [InlineData("Superfície topográfica", 2)]
    [InlineData("SUPERFICIE 1", 0)]
    [InlineData("Superficie (2)", 0)]
    [InlineData("Datum TN", 0)]
    [InlineData("TOPO", 0)]
    [InlineData("ESTACIONAMENTO", 0)]
    [InlineData("TOP", -1)]
    [InlineData("KM_01 - Datum", -1)]
    [InlineData("Projeto de pavimentação", -1)]
    [InlineData("FG", -1)]
    [InlineData("VIARIO 3D", -1)]
    public void NomeDaSurface(string nome, int nota) => Assert.Equal(nota, NomeDeTerreno.Nota(nome));

    [Fact]
    public void MarcaMudaComASurfaceEComAsOpcoesDaIntersecao()
    {
        RelevoOpcoes a = new(), b = a.Clone();
        Assert.Equal(a.Marca(), b.Marca());
        b.Superficie = "TN";
        Assert.NotEqual(a.Marca(), b.Marca());
        b = a.Clone();
        b.Nos["2A1|2A2"] = new NoRelevo("2A2", LigacaoNo.Eixo);
        Assert.NotEqual(a.Marca(), b.Marca());
        Assert.Empty(a.Nos);
    }
}
