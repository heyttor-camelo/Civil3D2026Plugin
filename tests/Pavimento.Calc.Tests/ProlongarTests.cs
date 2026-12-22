using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class ProlongarTests
{
    private static Pt P(double s, double o) => new(1000 + s, 5000 - o);
    private static IReadOnlyList<Pt> Quad(double s1, double s2, double o1, double o2) => new[] { P(s1, o1), P(s2, o1), P(s2, o2), P(s1, o2) };
    private static IReadOnlyList<Pt> Linha(double s1, double s2, double o)
    {
        var l = new List<Pt>();
        for (double s = s1; s < s2; s += 5) l.Add(P(s, o));
        l.Add(P(s2, o));
        return l;
    }

    // via de 100 m com duas faixas (-4..0 e 0..4); os meios-fios e a divisa so comecam na estaca 10 e a embocadura
    // (0 a 5) abre para -8..8 com os raios de esquina
    private static EntradaPavimento Embocadura()
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 100; s += 2) e.Eixo.Add((s, 1000 + s, 5000));
        for (double s = 0; s < 100; s += 5) e.Quads.Add(Quad(s, s + 5, -4, 4));
        e.Quads.Add(Quad(0, 5, -8, -4)); e.Quads.Add(Quad(0, 5, 4, 8));
        e.Guias.Add(Linha(10, 100, -4)); e.Guias.Add(Linha(10, 100, 4));
        e.Divisas.Add(Linha(10, 100, 0));
        return e;
    }

    [Fact]
    public void ViaSemPontaNemBaiaNaoMuda()
    {
        var m = ModeloPavimento.Montar(ModeloTests.Via());
        var (pro, uni, pon) = ProlongarFaixas.Propor(m);
        Assert.Empty(pro);
        Assert.Empty(uni);
        Assert.Empty(pon);
    }

    [Fact]
    public void EmbocaduraEntraNasFaixas()
    {
        var e = Embocadura();
        var m = ModeloPavimento.Montar(e);
        double faixas0 = m.Faixas.Sum(t => t.Area.Area);
        Assert.InRange(faixas0, 715, 725); // 90 m x 8 m
        var (pro, uni, pon) = ProlongarFaixas.Propor(m);
        Assert.Empty(pro);
        Assert.Empty(uni);
        PontaVia p = Assert.Single(pon);
        Assert.True(p.Inicio);
        Assert.Equal(new[] { 1, 2 }, p.Faixas);
        Assert.Equal(3, p.Linhas.Count);
        Assert.InRange(p.M2, 115, 125); // 10 x 8 + os raios 2 x 5 x 4

        // o que o comando faz: divisas manuais pela paralela, rele, e os raios vao para a faixa vizinha
        foreach (var l in p.Linhas) e.DivisasManuais.Add(l);
        var m2 = ModeloPavimento.Montar(e);
        Assert.Equal(new[] { 1, 2 }, m2.NumerosDeFaixa.ToArray());
        foreach (AreaAParte a in m2.Areas.Where(a => ProlongarFaixas.EhRaio(a, p)))
            e.Unioes.Add(new AjusteArea(a.Referencia.Estaca, a.Referencia.Afast, a.FaixaVizinha));
        var m3 = ModeloPavimento.Montar(e);
        Assert.InRange(m3.Faixas.Sum(t => t.Area.Area), 795, 805); // a via inteira (0 a 100) nas faixas
        Assert.All(m3.Areas, a => Assert.True(a.UnidaAFaixa > 0));
        Assert.Empty(ProlongarFaixas.Propor(m3).Pontas);
    }

    [Fact]
    public void CliqueNaFaixaMostraAEmbocadura()
    {
        var m = ModeloPavimento.Montar(Embocadura());
        GanhoFaixa g = Assert.Single(ProlongarFaixas.Candidatas(m, 1));
        Assert.True(g.Ponta);
        Assert.False(g.ComMeioFio);
        Assert.NotNull(g.Plano);
        // a Faixa 1 (-4..0) leva a parte dela da embocadura (10 x 4) e o raio do lado dela (5 x 4)
        Assert.InRange(g.M2, 55, 65);
        // via sem ponta: as bocas de rua tem meio-fio entre a area e a faixa (so entram clicadas)
        var v = ModeloPavimento.Montar(ModeloTests.Via());
        foreach (int f in v.NumerosDeFaixa)
            Assert.All(ProlongarFaixas.Candidatas(v, f).Where(c => !c.Ponta), c => Assert.True(c.ComMeioFio || c.M2 < 1000));
    }
}
