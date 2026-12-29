using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>Trecho de area com sentido proprio (pedido de 29/12/2026): cortes perpendiculares a uma direcao escolhida.</summary>
public class SentidoTests
{
    private static readonly Lazy<ModeloPavimento?> Modelo = new(() =>
    {
        var e = WaldyrTests.Carregar();
        return e == null ? null : ModeloPavimento.Montar(e, new OpcoesModelo());
    });

    [Fact]
    public void MedirEPontoSaoInversos()
    {
        var s = new SentidoArea(100, 50, 30 * Math.PI / 180);
        Pt p = s.Ponto(12.5, -3.25);
        Assert.Equal(12.5, s.Medir(p), 9);
        Assert.Equal(-3.25, s.Lateral(p), 9);
        // + = a direita de quem anda no sentido
        Assert.True(s.Lateral(new Pt(100 + Math.Cos(-60 * Math.PI / 180), 50 + Math.Sin(-60 * Math.PI / 180))) > 0.99);
        var eixo = s.ComoEixo(-10, 40);
        Assert.Equal(12.5, eixo.Projetar(p).Estaca, 6);
        Assert.Equal(-3.25, eixo.Projetar(p).Afast, 6);
    }

    [Fact]
    public void CorteNoSentidoRepartiAArea()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var boca = m.Areas.Single(a => a.De > 565 && a.Ate < 585 && a.AfastMax > 12);
        foreach (double graus in new[] { 0.0, 30.0, 90.0, 137.0 })
        {
            var s = new SentidoArea(boca.Area.PontoInterno().X, boca.Area.PontoInterno().Y, graus * Math.PI / 180);
            var (d0, d9, _, _) = s.Limites(boca.Area);
            double meio = 0.4 * d0 + 0.6 * d9;
            Regiao a = m.RegiaoArea(boca, s, d0, meio), b = m.RegiaoArea(boca, s, meio, d9);
            Assert.Equal(boca.Area.Area, a.Area + b.Area, 2);
            // o corte e perpendicular ao sentido: o primeiro pedaco fica todo antes da distancia do corte
            Assert.True(a.Aneis().SelectMany(x => x).All(p => s.Medir(p) <= meio + 0.01));
            Assert.True(b.Aneis().SelectMany(x => x).All(p => s.Medir(p) >= meio - 0.01));
            // ordem das distancias nao importa
            Assert.Equal(a.Area, m.RegiaoArea(boca, s, meio, d0).Area, 6);
        }
    }

    [Fact]
    public void AoLongoEAtravessadoDaArea()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var boca = m.Areas.Single(a => a.De > 565 && a.Ate < 585 && a.AfastMax > 12);
        Pt Dir(Pt p) { double d = m.Eixo.Direcao(m.Eixo.Projetar(p).Estaca); return new Pt(Math.Cos(d), Math.Sin(d)); }
        Pt Eixo0(Pt p) => m.Eixo.Ponto(m.Eixo.Projetar(p).Estaca, 0);
        var longo = SentidoArea.DaArea(boca.Area, true, Dir, Eixo0);
        var trav = SentidoArea.DaArea(boca.Area, false, Dir, Eixo0);
        // as duas direcoes sao perpendiculares e o percurso comeca do zero
        Assert.Equal(0, Math.Cos(longo.Angulo - trav.Angulo), 6);
        Assert.Equal(0, longo.Limites(boca.Area).DMin, 3);
        Assert.Equal(0, trav.Limites(boca.Area).DMin, 3);
        var l = longo.Limites(boca.Area); var t = trav.Limites(boca.Area);
        Assert.True(l.DMax - l.DMin >= t.DMax - t.DMin);
        // o retangulo das duas e o menor que contem a area: nenhum outro angulo da menos
        double Ret(double ang) { var s = new SentidoArea(0, 0, ang); var x = s.Limites(boca.Area); return (x.DMax - x.DMin) * (x.LMax - x.LMin); }
        double minimo = Ret(longo.Angulo);
        for (int g = 0; g < 180; g++) Assert.True(Ret(g * Math.PI / 180) >= minimo - 0.01);
        // perto da direcao do eixo: no sentido das estacas; atravessado a ele (rua lateral): saindo do eixo
        Pt c = boca.Area.PontoInterno(); Pt e = Dir(c), q = Eixo0(c);
        foreach (var x in new[] { longo, trav })
        {
            double ce = Math.Cos(x.Angulo) * e.X + Math.Sin(x.Angulo) * e.Y;
            if (Math.Abs(ce) >= 0.5) Assert.True(ce > 0);
            else Assert.True(Math.Cos(x.Angulo) * (c.X - q.X) + Math.Sin(x.Angulo) * (c.Y - q.Y) > 0);
        }
    }

    [Fact]
    public void PlacasSeguemOSentido()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var boca = m.Areas.Single(a => a.De > 565 && a.Ate < 585 && a.AfastMax > 12);
        Pt Dir(Pt p) { double d = m.Eixo.Direcao(m.Eixo.Projetar(p).Estaca); return new Pt(Math.Cos(d), Math.Sin(d)); }
        Pt Eixo0(Pt p) => m.Eixo.Ponto(m.Eixo.Projetar(p).Estaca, 0);
        var trav = SentidoArea.DaArea(boca.Area, false, Dir, Eixo0);
        var (d0, d9, _, _) = trav.Limites(boca.Area);
        Regiao r = m.RegiaoArea(boca, trav, d0, d9);
        var p = PlacasPed.Calcular(trav.ComoEixo(d0 - 50, d9 + 50), r, d0, d9, new OpcoesPlacas { Placa = 2.0 });
        Assert.NotNull(p);
        // juntas transversais perpendiculares ao sentido: as duas pontas de cada junta na mesma distancia
        foreach (var j in p!.Juntas) Assert.Equal(trav.Medir(j.A), trav.Medir(j.B), 2);
    }
}
