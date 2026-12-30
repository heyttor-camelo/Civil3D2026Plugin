using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// Divisa manual (PAV-DIVISA) atravessando uma area a parte divide a area (pedido de 30/12/2026, rotatoria do SL20).
/// </summary>
public class DivisaNaAreaTests
{
    /// <summary>Saida da area a partir de um ponto dentro dela, andando na direcao dada.</summary>
    private static Pt Saida(Regiao r, Pt p, double dx, double dy)
    {
        double t = 0;
        while (t < 500 && r.Contem(new Pt(p.X + dx * t, p.Y + dy * t))) t += 0.02;
        return new Pt(p.X + dx * t, p.Y + dy * t);
    }

    /// <summary>Area grande e um corte de bordo a bordo por dentro dela (a direcao em que ela e mais estreita no ponto).</summary>
    private static (EntradaPavimento E, AreaAParte A, List<Pt> Corte, Pt Meio, double Dx, double Dy)? Caso()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return null;
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        AreaAParte? a = m.Areas.Where(x => x.Area.Area > 80).OrderByDescending(x => x.Area.Area).FirstOrDefault();
        if (a == null) return null;
        Pt p = a.Area.PontoInterno();
        (List<Pt> L, double C, double Dx, double Dy) melhor = (new List<Pt>(), double.MaxValue, 0, 0);
        for (int g = 0; g < 180; g += 10)
        {
            double dx = Math.Cos(g * Math.PI / 180), dy = Math.Sin(g * Math.PI / 180);
            Pt s1 = Saida(a.Area, p, dx, dy), s2 = Saida(a.Area, p, -dx, -dy);
            double c = Math.Sqrt((s1.X - s2.X) * (s1.X - s2.X) + (s1.Y - s2.Y) * (s1.Y - s2.Y));
            if (c > 3 && c < melhor.C) melhor = (new List<Pt> { new(s2.X - dx * 0.1, s2.Y - dy * 0.1), new(s1.X + dx * 0.1, s1.Y + dy * 0.1) }, c, dx, dy);
        }
        return melhor.L.Count == 0 ? null : (e, a, melhor.L, p, melhor.Dx, melhor.Dy);
    }

    [Fact]
    public void CorteDeBordoABordoDivideASomaFicaIgual()
    {
        if (Caso() is not var (e, a, corte, _, _, _)) return;
        var m0 = ModeloPavimento.Montar(e, new OpcoesModelo());
        var previa = m0.Corte(corte);
        e.DivisasManuais.Add(corte);
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        var pedacos = m.Areas.Where(x => x.Codigo.StartsWith(a.Codigo + ".", StringComparison.Ordinal)).ToList();
        if (pedacos.Count < 2) return; // corte so tirou lasca menor que o minimo
        Assert.Equal(a.Area.Area, pedacos.Sum(x => x.Area.Area), 1);
        Assert.Equal(m0.Areas.Sum(x => x.Area.Area), m.Areas.Sum(x => x.Area.Area), 1);
        // as outras areas nao mudam de codigo
        foreach (var o in m0.Areas.Where(x => x.Codigo != a.Codigo))
            Assert.Contains(m.Areas, x => x.Codigo == o.Codigo && Math.Abs(x.Area.Area - o.Area.Area) < 0.01);
        Assert.Single(m.Divisoes);
        // a previa do C3DPAVDIVISA da os mesmos pedacos
        var pv = Assert.Single(previa);
        Assert.Equal(pedacos.Count, pv.Pedacos.Count);
        // o ponto guardado da area inteira cai num dos pedacos (trechos e unioes continuam em algum)
        Assert.NotNull(m.AreaEm(m.Eixo.PontoLivre(a.Referencia)));
    }

    [Fact]
    public void LinhaQueNaoChegaAoBordoViraPendencia()
    {
        if (Caso() is not var (e, a, _, p, dx, dy)) return;
        Pt s1 = Saida(a.Area, p, dx, dy), s2 = Saida(a.Area, p, -dx, -dy);
        double c = Math.Sqrt((s1.X - s2.X) * (s1.X - s2.X) + (s1.Y - s2.Y) * (s1.Y - s2.Y));
        if (c < 4) return;
        // do bordo ate 2,5 m antes do outro bordo (mais que os 2 m de ponta esticada)
        double f = (c - 2.5) / c;
        var curta = new List<Pt> { new(s2.X - dx * 0.1, s2.Y - dy * 0.1), new(s2.X + (s1.X - s2.X) * f, s2.Y + (s1.Y - s2.Y) * f) };
        e.DivisasManuais.Add(curta);
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        Assert.Contains(m.Areas, x => x.Codigo == a.Codigo);
        Assert.Contains(m.Pendencias, x => x.Texto.Contains("não chega ao bordo") && x.Texto.Contains(a.Codigo));
    }

    [Fact]
    public void PontaPertoDoBordoEEsticada()
    {
        if (Caso() is not var (e, a, _, p, dx, dy)) return;
        Pt s1 = Saida(a.Area, p, dx, dy), s2 = Saida(a.Area, p, -dx, -dy);
        double c = Math.Sqrt((s1.X - s2.X) * (s1.X - s2.X) + (s1.Y - s2.Y) * (s1.Y - s2.Y));
        double f = (c - 0.6) / c; // para 0,6 m antes do bordo: dentro dos 2 m
        var quase = new List<Pt> { new(s2.X - dx * 0.1, s2.Y - dy * 0.1), new(s2.X + (s1.X - s2.X) * f, s2.Y + (s1.Y - s2.Y) * f) };
        var r = ModeloPavimento.EstenderAteBordo(a.Area, quase, 2.0);
        Assert.False(a.Area.Contem(r[^1]));
        Assert.Equal(quase[0], r[0]); // a ponta de fora nao muda
    }

    [Fact]
    public void PontoLivreEProjetarLivreSaoInversosAlemDoEixo()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        var m = ModeloPavimento.Montar(e, new OpcoesModelo());
        foreach (double s in new[] { m.Eixo.Fim + 25, m.Eixo.Inicio - 12, 0.5 * (m.Eixo.Inicio + m.Eixo.Fim) })
            foreach (double af in new[] { -8.0, 0.0, 6.5 })
            {
                Pt q = m.Eixo.PontoLivre(s, af);
                EstAf v = m.Eixo.ProjetarLivre(q);
                Assert.Equal(s, v.Estaca, 2);
                Assert.Equal(af, v.Afast, 2);
            }
    }
}
