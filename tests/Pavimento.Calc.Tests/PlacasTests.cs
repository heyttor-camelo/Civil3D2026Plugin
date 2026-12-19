using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class PlacasTests
{
    private static double D(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    [Theory]
    [InlineData(20.0, 5.0, 4)]
    [InlineData(19.0, 5.0, 4)]   // PED de 19 m do Heyvid: 4 placas de 4,75 m
    [InlineData(22.4, 5.0, 4)]
    [InlineData(22.6, 5.0, 5)]
    [InlineData(3.0, 5.0, 1)]
    [InlineData(19.0, 0.0, 0)]
    public void DivideEmPlacasIguais(double comprimento, double placa, int esperado)
        => Assert.Equal(esperado, PlacasPed.Dividir(comprimento, placa));

    [Fact]
    public void PedDe19mNaFaixaDaDireita()
    {
        // via de teste: faixa 4 entre os afastamentos 5,5 (divisa) e 10 (bordo), eixo ao longo de X, afastamento + = Y menor
        var m = ModeloPavimento.Montar(ModeloTests.Via());
        Regiao reg = m.RegiaoFaixa(4, 100, 119);
        var p = PlacasPed.Calcular(m.Eixo, reg, 100, 119, new OpcoesPlacas { Placa = 5.0 })!;
        Assert.Equal(4, p.Placas);
        Assert.Equal(4.75, p.Comprimento, 6);
        Assert.Equal(1, p.Lado);
        // 3 juntas internas, da divisa ao bordo
        Assert.Equal(3, p.Juntas.Count);
        for (int k = 0; k < 3; k++)
        {
            JuntaPed j = p.Juntas[k];
            Assert.Equal(PlacasPed.Transversal, j.Tipo);
            Assert.Equal(1000 + 100 + 4.75 * (k + 1), j.A.X, 3);
            Assert.Equal(5000 - 5.5, j.A.Y, 3);
            Assert.Equal(5000 - 10.0, j.B.Y, 3);
        }
        // 4 cotas de 4,75 m no bordo externo, linha de cota 0,55 m para fora; 1 cota de largura (4,50 m) 0,60 m antes do inicio
        Assert.Equal(5, p.Cotas.Count);
        foreach (CotaPed c in p.Cotas.Take(4))
        {
            Assert.InRange(D(c.A, c.B), 4.748, 4.751);
            Assert.Equal(5000 - 10.0, c.A.Y, 3);
            Assert.Equal(5000 - 10.55, c.Linha.Y, 3);
        }
        CotaPed larg = p.Cotas[4];
        Assert.InRange(D(larg.A, larg.B), 4.499, 4.501);
        Assert.Equal(1000 + 100 - 0.6, larg.Linha.X, 2);
        // etiquetas: V, II, II, II, V do lado da pista (0,60 m para dentro da divisa) + IV nos dois bordos
        Assert.Equal(new[] { "V", "II", "II", "II", "V", "IV", "IV" }, p.Etiquetas.Select(e => e.Texto).ToArray());
        Assert.All(p.Etiquetas.Take(6), e => Assert.Equal(5000 - 4.9, e.Centro.Y, 3));
        Assert.Equal(1000 + 100 + 4.75 * 0.5, p.Etiquetas[5].Centro.X, 3);
        Assert.Equal(5000 - 11.5, p.Etiquetas[6].Centro.Y, 3);
        Assert.Equal(1000 + 100 + 4.75 * 1.5, p.Etiquetas[6].Centro.X, 3);
        Assert.Single(p.Contorno);
    }

    [Fact]
    public void LadoExternoNaPistaEsquerdaEForaDoEixo()
    {
        var m = ModeloPavimento.Montar(ModeloTests.Via());
        // faixa 1: afastamentos -10 (bordo) a -5,5 (divisa)
        var p = PlacasPed.Calcular(m.Eixo, m.RegiaoFaixa(1, 20, 40), 20, 40, new OpcoesPlacas())!;
        Assert.Equal(-1, p.Lado);
        Assert.Equal(4, p.Placas);
        Assert.All(p.Juntas, j => { Assert.Equal(5000 + 5.5, j.A.Y, 3); Assert.Equal(5000 + 10.0, j.B.Y, 3); });
        Assert.All(p.Cotas.Take(4), c => Assert.Equal(5000 + 10.55, c.Linha.Y, 3));
        // trecho pedido maior que a regiao: vale a extensao da regiao
        var q = PlacasPed.Calcular(m.Eixo, m.RegiaoFaixa(1, 20, 40), 0, 60, new OpcoesPlacas())!;
        Assert.Equal(20, q.Inicio, 2); Assert.Equal(40, q.Fim, 2);
        // sem placa definida, nada
        Assert.Null(PlacasPed.Calcular(m.Eixo, m.RegiaoFaixa(1, 20, 40), 20, 40, new OpcoesPlacas { Placa = 0 }));
    }
}
