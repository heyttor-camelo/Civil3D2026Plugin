using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// Cruzamento sem sinalizacao entre 2 faixas antes e 3 depois (Sinfronio 59+00, 30/12/2026). Via reta de 300 m entre
/// meios-fios a -4,5 e +4,5: linha no eixo ate 120, nada de 120 a 150, linhas a -1,5 e +1,5 depois de 150.
/// </summary>
public class CruzamentoTests
{
    private static Pt P(double s, double o) => new(1000 + s, 5000 - o);

    private static IReadOnlyList<Pt> Linha(double s1, double s2, double o, double passo = 5)
    {
        var l = new List<Pt>();
        for (double s = s1; s < s2 - 1e-9; s += passo) l.Add(P(s, o));
        l.Add(P(s2, o));
        return l;
    }

    private static EntradaPavimento Via(double fimAntes = 120, double iniDepois = 150)
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 2) e.Eixo.Add((s, 1000 + s, 5000));
        for (double s = 0; s < 300; s += 5) e.Quads.Add(new[] { P(s, -4.5), P(s + 5, -4.5), P(s + 5, 4.5), P(s, 4.5) });
        e.Guias.Add(Linha(0, 300, -4.5)); e.Guias.Add(Linha(0, 300, 4.5));
        e.Divisas.Add(Linha(0, fimAntes, 0));
        e.Divisas.Add(Linha(iniDepois, 300, -1.5)); e.Divisas.Add(Linha(iniDepois, 300, 1.5));
        return e;
    }

    [Fact]
    public void CadaFaixaSegueDoSeuLadoNoCruzamento()
    {
        var m = ModeloPavimento.Montar(Via());
        Assert.Equal(3, m.NumerosDeFaixa.Count);
        Assert.Equal(m.FaixaEm(P(60, -2.25))!.Sequencia, m.FaixaEm(P(250, -3))!.Sequencia);
        Assert.Equal(m.FaixaEm(P(60, 2.25))!.Sequencia, m.FaixaEm(P(250, 3))!.Sequencia);
        Assert.Equal(m.FaixaEm(P(60, -2.25))!.Numero, m.FaixaEm(P(250, -3))!.Numero);
        Assert.Equal(m.FaixaEm(P(60, 2.25))!.Numero, m.FaixaEm(P(250, 3))!.Numero);
        // o cruzamento, de meio-fio a meio-fio e sem linhas, e area a parte
        Assert.Null(m.FaixaEm(P(135, 0)));
        Assert.NotNull(m.AreaEm(P(135, 0)));
    }

    [Fact]
    public void MudancaDeFaixaEntreLinhasNaoECruzamento()
    {
        // trecho sem linha so do lado esquerdo: a tira tem a linha +1,5 de um lado, nao e de meio-fio a meio-fio
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 2) e.Eixo.Add((s, 1000 + s, 5000));
        for (double s = 0; s < 300; s += 5) e.Quads.Add(new[] { P(s, -4.5), P(s + 5, -4.5), P(s + 5, 4.5), P(s, 4.5) });
        e.Guias.Add(Linha(0, 300, -4.5)); e.Guias.Add(Linha(0, 300, 4.5));
        e.Divisas.Add(Linha(0, 120, -1.5)); e.Divisas.Add(Linha(150, 300, -1.5)); e.Divisas.Add(Linha(0, 300, 1.5));
        var m = ModeloPavimento.Montar(e);
        Assert.NotNull(m.FaixaEm(P(135, -1.5)));
    }
}
