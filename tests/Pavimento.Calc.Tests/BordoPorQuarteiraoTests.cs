using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// Bordo desenhado por quarteirao (SL11, 21/12/2026): cada Feature line de bordo corre ao longo da via e dobra as duas
/// esquinas para dentro das ruas laterais. Pela fracao longitudinal a linha inteira saia, nao sobrava bordo nenhum e as
/// faixas junto do meio-fio nao existiam. Geometria sintetica: via reta de 12 m com 4 faixas e quarteiroes de 60 m.
/// </summary>
public class BordoPorQuarteiraoTests
{
    private static EntradaPavimento Entrada()
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 5) e.Eixo.Add((s, s, 0));
        for (double s = 0; s < 300; s += 5)
            e.Quads.Add(new List<Pt> { new(s, -6), new(s + 5, -6), new(s + 5, 6), new(s, 6) });
        foreach (double y in new[] { -3.0, 0.0, 3.0 })
            e.Divisas.Add(new List<Pt> { new(0, y), new(300, y) });
        // quarteiroes de 60 m com rua lateral de 12 m entre eles, dos dois lados
        for (double x0 = 6; x0 + 60 <= 300; x0 += 72)
            foreach (double lado in new[] { -1.0, 1.0 })
                e.Guias.Add(new List<Pt> { new(x0, 30 * lado), new(x0, 6 * lado), new(x0 + 60, 6 * lado), new(x0 + 60, 30 * lado) });
        return e;
    }

    [Fact]
    public void FaixasDeFora_Existem()
    {
        var m = ModeloPavimento.Montar(Entrada());
        Assert.Contains(m.Cadeias, c => c.Tipo == Cadeia.Guia && c.AfastMedio() < -5);
        Assert.Contains(m.Cadeias, c => c.Tipo == Cadeia.Guia && c.AfastMedio() > 5);
        foreach (double a in new[] { -4.5, -1.5, 1.5, 4.5 })
        {
            Tira? f = m.FaixaEm(150, a);
            Assert.NotNull(f);
            Assert.InRange(f!.AfastDir(150) - f.AfastEsq(150), 2.9, 3.1);
        }
        Assert.Equal(4, m.NumerosDeFaixa.Count);
    }

    [Fact]
    public void BordoContinuo_NaoMuda()
    {
        // com bordo continuo dos dois lados nao ha resgate: o resultado e o mesmo com e sem ele
        var e = Entrada();
        e.Guias = new List<IReadOnlyList<Pt>> { new List<Pt> { new(0, -6), new(300, -6) }, new List<Pt> { new(0, 6), new(300, 6) } };
        var a = ModeloPavimento.Montar(e, new OpcoesModelo());
        var b = ModeloPavimento.Montar(e, new OpcoesModelo { BordoResgatadoMin = 1e9 });
        Assert.Equal(b.Tiras.Select(t => (t.De, t.Ate, t.EhFaixa)), a.Tiras.Select(t => (t.De, t.Ate, t.EhFaixa)));
    }
}

/// <summary>Polylines de bordo (layers "Bordo do pavimento" da Configuracao, 21/12/2026): valem como as Feature lines.</summary>
public class BordoPorPolylineTests
{
    [Fact]
    public void PolylineQueDobraAEsquina_ViraBordo()
    {
        // so polylines de bordo, sem Feature line nenhuma: dobram as esquinas como as do SL11
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 5) e.Eixo.Add((s, s, 0));
        for (double s = 0; s < 300; s += 5)
            e.Quads.Add(new List<Pt> { new(s, -6), new(s + 5, -6), new(s + 5, 6), new(s, 6) });
        foreach (double y in new[] { -3.0, 0.0, 3.0 })
            e.Divisas.Add(new List<Pt> { new(0, y), new(300, y) });
        foreach (double lado in new[] { -1.0, 1.0 })
            e.Bordos.Add(new List<Pt> { new(140, 30 * lado), new(140, 6 * lado), new(0, 6 * lado) });
        foreach (double lado in new[] { -1.0, 1.0 })
            e.Bordos.Add(new List<Pt> { new(300, 6 * lado), new(152, 6 * lado), new(152, 30 * lado) });
        var m = ModeloPavimento.Montar(e, new OpcoesModelo { BordoResgatadoMin = 1e9 });
        Assert.Equal(4, m.NumerosDeFaixa.Count);
        foreach (double s in new[] { 50.0, 250.0 })
            foreach (double a in new[] { -4.5, 4.5 })
            {
                Tira? f = m.FaixaEm(s, a);
                Assert.NotNull(f);
                Assert.InRange(f!.AfastDir(s) - f.AfastEsq(s), 2.9, 3.1);
            }
    }
}

/// <summary>Sem Corridor (21/12/2026): o pavimento e a area entre as polylines de bordo.</summary>
public class PavimentoSemCorridorTests
{
    private static EntradaPavimento Entrada(bool canteiro, bool divisas = true)
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 5) e.Eixo.Add((s, s, 0));
        // meio-fio com as duas faces (15 cm) dos dois lados; a de dentro e o limite do pavimento
        foreach (double y in new[] { -7.15, -7.0, 7.0, 7.15 }) e.Bordos.Add(new List<Pt> { new(0, y), new(300, y) });
        // bordo de outra rua, a 40 m, no mesmo layer
        e.Bordos.Add(new List<Pt> { new(0, 40), new(300, 40) });
        if (canteiro) foreach (double y in new[] { -1.0, 1.0 }) e.Bordos.Add(new List<Pt> { new(0, y), new(300, y) });
        if (divisas) foreach (double y in new[] { -4.0, 4.0 }) e.Divisas.Add(new List<Pt> { new(0, y), new(300, y) });
        return e;
    }

    [Fact]
    public void PistaSimples_PavimentoEntreOsBordos()
    {
        var m = ModeloPavimento.Montar(Entrada(canteiro: false));
        Assert.True(m.PavimentoPorBordos);
        Assert.InRange(m.Pavimento.Area, 300 * 14 * 0.98, 300 * 14 * 1.02);
        Assert.Equal(3, m.NumerosDeFaixa.Count);
        Assert.NotNull(m.FaixaEm(150, 5.5));
        Assert.Null(m.FaixaEm(150, 20));
    }

    [Fact]
    public void CanteiroCentral_FicaDeFora()
    {
        var m = ModeloPavimento.Montar(Entrada(canteiro: true));
        Assert.InRange(m.Pavimento.Area, 300 * 12 * 0.98, 300 * 12 * 1.02);
        Assert.False(m.Pavimento.Contem(new Pt(150, 0)));
        Assert.True(m.Pavimento.Contem(new Pt(150, 3)));
        Assert.Equal(4, m.NumerosDeFaixa.Count);
    }

    [Fact]
    public void SemSinalizacao_ValeOIntervaloDoEixo()
    {
        var m = ModeloPavimento.Montar(Entrada(canteiro: false, divisas: false));
        Assert.InRange(m.Pavimento.Area, 300 * 14 * 0.98, 300 * 14 * 1.02);
    }

    [Fact]
    public void ComCorridor_NadaMuda()
    {
        var e = Entrada(canteiro: false);
        for (double s = 0; s < 300; s += 5) e.Quads.Add(new List<Pt> { new(s, -6), new(s + 5, -6), new(s + 5, 6), new(s, 6) });
        var m = ModeloPavimento.Montar(e);
        Assert.False(m.PavimentoPorBordos);
        Assert.InRange(m.Pavimento.Area, 300 * 12 * 0.98, 300 * 12 * 1.02);
    }
}

/// <summary>Divisa manual (layer PAV-DIVISA) e faixa coberta so em parte (ciclovia junto do canteiro), SL21 em 21/12/2026.</summary>
public class DivisaManualTests
{
    private static EntradaPavimento Via()
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 5) e.Eixo.Add((s, s, 0));
        for (double s = 0; s < 300; s += 5)
            e.Quads.Add(new List<Pt> { new(s, -6), new(s + 5, -6), new(s + 5, 6), new(s, 6) });
        e.Guias.Add(new List<Pt> { new(0, -6), new(300, -6) });
        e.Guias.Add(new List<Pt> { new(0, 6), new(300, 6) });
        e.Divisas.Add(new List<Pt> { new(0, 0), new(300, 0) });
        return e;
    }

    [Fact]
    public void DivisaManual_DivideMesmoCurta()
    {
        var e = Via();
        Assert.Equal(2, ModeloPavimento.Montar(e).NumerosDeFaixa.Count);
        // (y positivo = afastamento negativo) 10 m: abaixo da divisa minima (15 m) das linhas dos xrefs, mas a manual divide
        e.DivisasManuais.Add(new List<Pt> { new(100, 3), new(110, 3) });
        var m = ModeloPavimento.Montar(e);
        Tira? f = m.FaixaEm(105, -4.5);
        Assert.NotNull(f);
        Assert.InRange(f!.AfastDir(105) - f.AfastEsq(105), 2.9, 3.1);
    }

    [Fact]
    public void DivisaManual_TomaOLugarDaAutomatica()
    {
        var e = Via();
        e.DivisasManuais.Add(new List<Pt> { new(0, 0.3), new(300, 0.3) });
        var m = ModeloPavimento.Montar(e);
        Assert.Equal(2, m.NumerosDeFaixa.Count);
        Assert.InRange(m.FaixaEm(150, -3)!.AfastDir(150), -0.35, -0.25);
    }

    [Fact]
    public void TiraCobertaEmParte_FicaForaDaNumeracao()
    {
        // entre os bordos de 0 e 6 so ha pavimento de 2,5 a 6 (ciclovia junto do canteiro): 58% da tira
        var e = new EntradaPavimento();
        for (double s = 0; s <= 300; s += 5) e.Eixo.Add((s, s, 0));
        for (double s = 0; s < 300; s += 5)
            e.Quads.Add(new List<Pt> { new(s, 2.5), new(s + 5, 2.5), new(s + 5, 6), new(s, 6) });
        e.Guias.Add(new List<Pt> { new(0, 0), new(300, 0) });
        e.Guias.Add(new List<Pt> { new(0, 6), new(300, 6) });
        // padrao: a ciclovia fica fora da numeracao, como area a parte; com a opcao ligada ela vira faixa
        var m = ModeloPavimento.Montar(e);
        Assert.Empty(m.NumerosDeFaixa);
        Assert.NotEmpty(m.Areas);
        Assert.InRange(m.Areas.Sum(a => a.Area.Area), 0.95 * 3.5 * 300, 1.05 * 3.5 * 300);
        Assert.Single(ModeloPavimento.Montar(e, new OpcoesModelo { CoberturaFaixaParcial = 0.3 }).NumerosDeFaixa);
    }
}
