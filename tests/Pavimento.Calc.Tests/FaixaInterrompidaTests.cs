using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// Faixa da esquerda interrompida por avanco de calcada e boca de rua larga (diagnostico da Sinfronio, 30/12/2026).
/// Via reta de 300 m, 3 faixas de 3 m (bordos -4,5 e +4,5; linhas -1,5 e +1,5, continuas).
/// </summary>
public class FaixaInterrompidaTests
{
    private static Pt P(double s, double o) => new(1000 + s, 5000 - o);

    private static IReadOnlyList<Pt> Linha(double s1, double s2, double o, double passo = 5)
    {
        var l = new List<Pt>();
        for (double s = s1; s < s2 - 1e-9; s += passo) l.Add(P(s, o));
        l.Add(P(s2, o));
        return l;
    }

    /// <summary>Avanco de calcada do lado esquerdo de <paramref name="de"/> a <paramref name="ate"/> (pavimento a partir de -3).</summary>
    private static EntradaPavimento Via(double de, double ate, bool rua = false)
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 2) e.Eixo.Add((s, 1000 + s, 5000));
        var cortes = new SortedSet<double> { de, ate, 300 };
        for (double s = 0; s < 300; s += 5) cortes.Add(s);
        double a = 0;
        foreach (double b in cortes)
        {
            if (b <= a) continue;
            double esq = a >= de && b <= ate ? -3.0 : -4.5;
            e.Quads.Add(new[] { P(a, esq), P(b, esq), P(b, 4.5), P(a, 4.5) });
            a = b;
        }
        if (rua)
        {
            // rua lateral a esquerda entre 200 e 215 (mais larga que comprida), com um meio-fio dela paralelo ao eixo (afastamento -22)
            for (double s = 200; s < 215; s += 5) e.Quads.Add(new[] { P(s, -25), P(s + 5, -25), P(s + 5, -4.5), P(s, -4.5) });
            e.Guias.Add(Linha(0, de, -4.5)); e.Guias.Add(Linha(ate, 200, -4.5)); e.Guias.Add(Linha(215, 300, -4.5));
            e.Guias.Add(Linha(202, 213, -22, 1));
        }
        else { e.Guias.Add(Linha(0, de, -4.5)); e.Guias.Add(Linha(ate, 300, -4.5)); }
        e.Guias.Add(Linha(de, ate, -3.0, 1));
        e.Guias.Add(Linha(0, 300, 4.5));
        e.Divisas.Add(Linha(0, 300, -1.5)); e.Divisas.Add(Linha(0, 300, 1.5));
        return e;
    }

    [Fact]
    public void FaixaInterrompidaPeloAvancoTemOMesmoNumero()
    {
        var m = ModeloPavimento.Montar(Via(140.4, 152.6));
        Assert.Equal(new[] { 1, 2, 3 }, m.NumerosDeFaixa);
        var antes = m.FaixaEm(P(100, -3))!; var depois = m.FaixaEm(P(200, -3))!;
        Assert.Equal(1, antes.Numero); Assert.Equal(1, depois.Numero);
        Assert.Equal(antes.Sequencia, depois.Sequencia);
        foreach (double s in new[] { 100, 146, 200 }) Assert.Equal(2, m.FaixaEm(P(s, 0))!.Numero);
        foreach (double s in new[] { 100, 146, 200 }) Assert.Equal(3, m.FaixaEm(P(s, 3))!.Numero);
        // a divisa acaba onde o avanco comeca, sem tira de centimetros atravessando duas faixas
        Assert.DoesNotContain(m.Faixas, t => t.Ate - t.De < 0.3);
    }

    [Fact]
    public void BocaDeRuaLargaNaoViraFaixa()
    {
        var m = ModeloPavimento.Montar(Via(140.4, 152.6, rua: true));
        Assert.Null(m.FaixaEm(P(207, -13)));
        Assert.NotNull(m.AreaEm(P(207, -13)));
        Assert.Equal(new[] { 1, 2, 3 }, m.NumerosDeFaixa);
    }

    [Fact]
    public void FaixasQueAcabamNaoSaoLigadasAOutraLonge()
    {
        // avanco mais longo que o vao maximo: os dois pedacos ficam separados
        var m = ModeloPavimento.Montar(Via(100, 160));
        Assert.NotEqual(m.FaixaEm(P(50, -3))!.Sequencia, m.FaixaEm(P(250, -3))!.Sequencia);
    }
}
