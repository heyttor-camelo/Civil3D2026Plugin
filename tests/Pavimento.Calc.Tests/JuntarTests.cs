using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class JuntarTests
{
    private static JuncaoFaixas Linha(double s1, double s2, double o)
    {
        var l = new List<EstAf>();
        for (double s = s1; s < s2; s += 2) l.Add(new EstAf(s, o));
        l.Add(new EstAf(s2, o));
        return new JuncaoFaixas(l);
    }

    [Fact]
    public void JuncaoTiraADivisaSoNoTrecho()
    {
        var e = ModeloTests.Via();
        var antes = ModeloPavimento.Montar(e, new OpcoesModelo());
        Assert.NotEqual(antes.FaixaEm(150, 3)!.Numero, antes.FaixaEm(150, 8)!.Numero);

        e.Juncoes.Add(Linha(120, 180, 5.5));
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        Tira? a = m.FaixaEm(150, 3), b = m.FaixaEm(150, 8);
        Assert.NotNull(a); Assert.Same(a, b);
        Assert.InRange(a!.LarguraMedia, 8.5, 9.5);
        // fora do trecho a divisa continua
        Assert.NotEqual(m.FaixaEm(50, 3)!.Numero, m.FaixaEm(50, 8)!.Numero);
        Assert.NotEqual(m.FaixaEm(190, 3)!.Numero, m.FaixaEm(190, 8)!.Numero);
        // a divisa da outra pista nao muda
        Assert.NotEqual(m.FaixaEm(150, -3)!.Numero, m.FaixaEm(150, -8)!.Numero);
    }

    [Fact]
    public void JuncaoLongeDaDivisaNaoMudaNada()
    {
        var e = ModeloTests.Via();
        e.Juncoes.Add(Linha(120, 180, 3.0));
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        Assert.NotEqual(m.FaixaEm(150, 3)!.Numero, m.FaixaEm(150, 8)!.Numero);
    }
}
