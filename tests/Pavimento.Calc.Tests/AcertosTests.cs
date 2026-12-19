using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>Casos apontados pelo Heyvid no teste de tela da 2.188.0 (19/12/2026), com a geometria real do KM 01.</summary>
public class AcertosTests
{
    private readonly ITestOutputHelper _out;
    public AcertosTests(ITestOutputHelper o) => _out = o;

    private static readonly Lazy<ModeloPavimento?> Modelo = new(() =>
    {
        var e = WaldyrTests.Carregar();
        return e == null ? null : ModeloPavimento.Montar(e);
    });

    /// <summary>
    /// Esquina com raio aumentado (Rua Olaria do Barreiro, area A6): no Alargamento vale so o pedaco entre a curva nova e o
    /// meio-fio antigo (109,7 m2 mais a sarjeta existente); a rua existente (182 m2) fica fora. Saia so a sarjeta (7 m2).
    /// </summary>
    [Fact]
    public void EsquinaComRaioAumentado_SoAParteNova()
    {
        var m = Modelo.Value;
        if (m == null) return;
        foreach (var a in m.Areas)
            _out.WriteLine($"{a.Codigo} {a.De:0.0}-{a.Ate:0.0} area {a.Area.Area:0.0} | alargamento {m.FatiaNovaArea(a).Area:0.0}");
        var a6 = m.Areas.Single(a => a.De > 580 && a.De < 590 && a.AfastMax < 0);
        Assert.InRange(a6.Area.Area, 285, 300);
        var nova = m.FatiaNovaArea(a6);
        Assert.InRange(nova.Area, 105, 125);
        Assert.Single(nova.Partes());
        // areas de cruzamento sem alargamento continuam sem parte nova
        Assert.True(m.FatiaNovaArea(m.Areas[0]).Vazia);
    }

    /// <summary>Sem pedaco novo ao lado, a sarjeta existente fica como esta: o Alargamento nao devolve so a sarjeta.</summary>
    [Fact]
    public void SemAlargamento_NaoContaSoASarjeta()
    {
        var m = Modelo.Value;
        if (m == null) return;
        foreach (int n in m.NumerosDeFaixa)
        {
            double s1 = 100, s2 = 140;
            double inteira = m.RegiaoFaixa(n, s1, s2).Area, nova = m.FatiaNovaFaixa(n, s1, s2).Area;
            _out.WriteLine($"faixa {n} {s1}-{s2}: inteira {inteira:0.0}, alargamento {nova:0.00}");
            Assert.True(nova <= inteira + 1e-6);
        }
    }

    /// <summary>Dente no bordo perto da 12+05 (troca do meio-fio Kassel pelo comum): o pavimento fecha a fresta transversal.</summary>
    [Fact]
    public void DenteNoBordo_Fechado()
    {
        var m = Modelo.Value;
        if (m == null) return;
        foreach (double af in new[] { -4.3, -4.6, -4.9, -11.2, -10.9, -10.6 })
            for (double s = 244.0; s <= 247.0; s += 0.05)
                Assert.True(m.Pavimento.Contem(m.Eixo.Ponto(s, af)), $"sem pavimento em {s:0.00} / {af:0.00}");
        // a faixa 1 nao tem mais o dente: area igual a largura media x extensao, sem buraco
        double a = m.RegiaoFaixa(1, 240, 250).Area, b = m.RegiaoFaixa(1, 230, 240).Area;
        _out.WriteLine($"faixa 1 240-250: {a:0.00} m2; 230-240: {b:0.00} m2");
        Assert.InRange(a / b, 0.97, 1.03);
    }

    /// <summary>Links de topo em ordem trocada entre duas secoes: os quadros nao se cruzam.</summary>
    [Fact]
    public void LinksEmOrdemTrocada_CasamPeloMaisProximo()
    {
        var anterior = new List<(Pt A, Pt B)> { (new Pt(0, 0), new Pt(0, 3.5)), (new Pt(0, 3.5), new Pt(0, 7)) };
        var trocada = new List<(Pt A, Pt B)> { (new Pt(1, 3.5), new Pt(1, 7)), (new Pt(1, 0), new Pt(1, 3.5)) };
        var pares = SecaoLinks.Casar(anterior, trocada);
        Assert.Equal(2, pares.Count);
        Assert.Equal(new Pt(1, 0), pares[0].Para.A);
        Assert.Equal(new Pt(1, 3.5), pares[0].Para.B);
        Assert.Equal(new Pt(1, 7), pares[1].Para.B);
        // link com as pontas invertidas volta para o mesmo sentido
        var invertida = new List<(Pt A, Pt B)> { (new Pt(1, 3.5), new Pt(1, 0)) };
        var par = Assert.Single(SecaoLinks.Casar(anterior.Take(1).ToList(), invertida));
        Assert.Equal(new Pt(1, 0), par.Para.A);
    }

    /// <summary>Linhas das pontas do trecho (Osnap): uma na estaca inicial e outra na final, de um lado ao outro da faixa.</summary>
    [Fact]
    public void PontasDoTrecho()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var reg = m.RegiaoFaixa(4, 555.4, 584.0);
        var pontas = m.Pontas(reg, 555.4, 584.0);
        foreach (var (a, b) in pontas)
            _out.WriteLine($"ponta estaca {m.Eixo.Projetar(a).Estaca:0.000} a {m.Eixo.Projetar(b).Estaca:0.000}, {Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)):0.00} m");
        Assert.Equal(2, pontas.Count);
        foreach (var (a, b) in pontas)
            Assert.InRange(Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)), 2.5, 4.0);
        // area inteira, sem corte por estaca, nao tem pontas
        var a6 = m.Areas.Single(x => x.De > 580 && x.De < 590 && x.AfastMax < 0);
        Assert.Empty(m.Pontas(a6.Area, a6.De, a6.Ate));
    }
}
