using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Clipper2Lib;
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
    public void PontaTortaDeMilimetrosNaoDaCotaDiagonal()
    {
        // print do Heyvid (22/12/2026, SL13, PED na baia): ponta da regiao torta de 3 mm; a secao 1 mm para dentro pegava so
        // parte da largura e a ultima cota ia do bordo externo a um ponto no meio da ponta
        var eixo = new EixoRef(new[] { (0.0, 0.0, 0.0), (100.0, 100.0, 0.0) });
        Paths64 Q(params (double X, double Y)[] p) => new() { new Path64(p.Select(q => new Point64((long)Math.Round(q.X * 1000), (long)Math.Round(q.Y * 1000)))) };
        // eixo ao longo de X; afastamento + = Y menor (lado direito). Placa de 3 m entre -7 e -10 (Y), de 40 a 60; ponta final torta
        var reg = new Regiao(Q((40, -7), (40, -10), (59.997, -10), (60, -7)), 0, 0);
        var p = PlacasPed.Calcular(eixo, reg, 40, 60, new OpcoesPlacas { Placa = 5.0 })!;
        Assert.Equal(4, p.Placas);
        foreach (CotaPed c in p.Cotas.Take(4))
        {
            Assert.InRange(D(c.A, c.B), 4.99, 5.01);
            Assert.Equal(-10.0, c.A.Y, 2);
            Assert.Equal(-10.0, c.B.Y, 2);
        }
        Assert.InRange(D(p.Cotas[4].A, p.Cotas[4].B), 2.99, 3.01);
    }

    [Fact]
    public void PedDe19mNaFaixaDaDireita()
    {
        // via de teste: faixa 4 entre os afastamentos 5,5 (divisa) e 10 (bordo), eixo ao longo de X, afastamento + = Y menor
        var m = ModeloPavimento.Montar(ModeloTests.Via());
        Regiao reg = m.RegiaoFaixa(4, 100, 119);
        var p = PlacasPed.Calcular(m.Eixo, reg, 100, 119, new OpcoesPlacas { Placa = 5.0 })!;
        Assert.Equal(4, p.Placas);
        Assert.Equal(4.75, p.Comprimento, 3);
        Assert.Equal(4.75, p.ComprimentoEixo, 6);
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
            Assert.InRange(D(c.A, c.B), 4.7495, 4.7505);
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

    // faixa de 3 m numa curva de raio 100 m no eixo, do afastamento "o1" ao "o2", da estaca s1 a s2
    private static (EixoRef Eixo, Regiao Regiao) Curva(double s1, double s2, double o1, double o2)
    {
        var am = new List<(double, double, double)>();
        for (int i = 0; i <= 600; i++) { double s = i * 0.1, a = s / 100.0; am.Add((s, 100 * Math.Sin(a), 100 - 100 * Math.Cos(a))); }
        var eixo = new EixoRef(am);
        var anel = new Clipper2Lib.Path64();
        void P(double s, double o) { Pt p = eixo.Ponto(s, o); anel.Add(new Clipper2Lib.Point64((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000))); }
        int n = (int)Math.Round((s2 - s1) / 0.25);
        for (int i = 0; i <= n; i++) P(s1 + (s2 - s1) * i / n, o1);
        for (int i = n; i >= 0; i--) P(s1 + (s2 - s1) * i / n, o2);
        if (Clipper2Lib.Clipper.Area(anel) < 0) anel.Reverse();
        return (eixo, new Regiao(new Clipper2Lib.Paths64 { anel }, 0, 0));
    }

    /// <summary>
    /// Em curva a placa nao mede o mesmo que no eixo. Teste do notebook na 2.190.0: PED de 19,00 m em estaca, faixa 11,4 m
    /// por fora da curva, cotas de 4,88 m e mensagem dizendo 4,75 m. O comprimento informado e o das cotas (bordo externo) e
    /// o numero de placas vem do comprimento pelo meio da faixa.
    /// </summary>
    [Fact]
    public void EmCurvaOComprimentoEODaCotaNoBordoExterno()
    {
        // lado de fora da curva: o eixo vira para a esquerda (Y cresce), afastamento + e a direita
        Pt c0 = Curva(0, 1, 0, 1).Eixo.Ponto(10, 10);
        double rExt = Math.Sqrt(c0.X * c0.X + (c0.Y - 100) * (c0.Y - 100));
        int sinal = rExt > 100 ? 1 : -1;
        var (eixo, reg) = Curva(10, 29, sinal * 10, sinal * 13);
        var p = PlacasPed.Calcular(eixo, reg, 10, 29, new OpcoesPlacas { Placa = 5 })!;
        Assert.Equal(sinal, p.Lado);
        Assert.Equal(4, p.Placas);
        Assert.Equal(4.75, p.ComprimentoEixo, 6);
        // meio da faixa no raio 111,5: 19 x 1,115 = 21,19 m; bordo externo no raio 113: 4,75 x 1,13 = 5,37 m por placa
        Assert.InRange(p.ComprimentoFaixa, 21.15, 21.22);
        Assert.InRange(p.Comprimento, 5.36, 5.37);
        Assert.All(p.Cotas.Take(4), c => Assert.InRange(D(c.A, c.B), p.Comprimento - 0.002, p.Comprimento + 0.002));
        // 22 m no eixo seriam 4 placas; pelo meio da faixa sao 24,5 m = 5 placas
        var (eixo2, reg2) = Curva(10, 32, sinal * 10, sinal * 13);
        Assert.Equal(5, PlacasPed.Calcular(eixo2, reg2, 10, 32, new OpcoesPlacas { Placa = 5 })!.Placas);
        Assert.Equal(4, PlacasPed.Dividir(22, 5));
    }

    [Theory]
    [InlineData("33+18,87", 678.87)]
    [InlineData("33+18.87", 678.87)]
    [InlineData("33+18,87+20", 698.87)]
    [InlineData("33+18,87 + 20", 698.87)]
    [InlineData("33+18.87-5,5", 673.37)]
    [InlineData("33+18,87+20+1,13", 700.0)]
    [InlineData("555,40m", 555.40)]
    [InlineData("555,40m+20", 575.40)]
    [InlineData("27", 540.0)]
    public void EstacaComSoma(string texto, double esperado)
    {
        Assert.True(NotaImport.LerEstaca(texto, out double s));
        Assert.Equal(esperado, s, 6);
    }

    [Theory]
    [InlineData("33+")]
    [InlineData("33+18,87+")]
    [InlineData("33+18,87+x")]
    public void EstacaInvalida(string texto) => Assert.False(NotaImport.LerEstaca(texto, out _));
}
