using System.Text;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class PadraoPatTests
{
    private const string Pat =
        ";;\r\n;; comentario\r\n" +
        "*SOLID, Solid fill\r\n45, 0,0, 0,.125\r\n" +
        "*ANSI31, ANSI Iron, Brick, Stone masonry\r\n45, 0,0, 0,3.175\r\n" +
        "*AR-HBONE, standard brick herringbone pattern @ 45 degrees\r\n" +
        "45, 0, 0, 101.6, 101.6, 304.8, -101.6 \r\n" +
        "135, 71.842, 71.842, 101.6, -101.6, 304.8, -101.6 ; fim\r\n" +
        "*SEMDESC\r\nlixo, x\r\n0, 0,0, 0,10, 5,-5\r\n";

    [Fact]
    public void LeNomesDescricoesELinhas()
    {
        List<PadraoPat> l = LeitorPat.Ler(Pat);
        Assert.Equal(new[] { "SOLID", "ANSI31", "AR-HBONE", "SEMDESC" }, l.Select(p => p.Nome));
        Assert.Equal("ANSI Iron, Brick, Stone masonry", l[1].Descricao);
        Assert.Equal("", l[3].Descricao);
        PadraoPat hb = l[2];
        Assert.Equal(2, hb.Linhas.Count);
        Assert.Equal(135, hb.Linhas[1].Angulo);
        Assert.Equal(new[] { 304.8, -101.6 }, hb.Linhas[1].Tracos);
        Assert.Single(l[3].Linhas); // linha com lixo e ignorada
    }

    [Fact]
    public void TextoAceitaAnsiUtf8EUtf16()
    {
        string s = "*JIS_LC_20A, LC JIS A 0150(@20°)\n0,0,0,0,1\n";
        Assert.Contains("°", LeitorPat.Texto(Encoding.Latin1.GetBytes(s)));
        Assert.Contains("°", LeitorPat.Texto(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(s)).ToArray()));
        Assert.Contains("°", LeitorPat.Texto(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(s)).ToArray()));
        Assert.Single(LeitorPat.Ler(LeitorPat.Texto(Encoding.Latin1.GetBytes(s))));
    }

    [Fact]
    public void AmostraFicaDentroDaCaixaETemTracosEFolgas()
    {
        PadraoPat hb = LeitorPat.Ler(Pat)[2];
        List<SegPat> s = LeitorPat.Amostra(hb, 64);
        Assert.True(s.Count > 6);
        foreach (SegPat g in s)
            foreach (double v in new[] { g.X1, g.Y1, g.X2, g.Y2 })
                Assert.InRange(v, -1e-6, 64 + 1e-6);
        // tracos de 304.8 com folga de 101.6: nenhum segmento passa de 3/4 do periodo na escala da amostra
        double escala = 64 / (3 * LeitorPat.Modulo(hb));
        Assert.All(s, g => Assert.True(Math.Sqrt(Math.Pow(g.X2 - g.X1, 2) + Math.Pow(g.Y2 - g.Y1, 2)) <= 304.8 * escala + 1e-6));
    }

    [Fact]
    public void LinhaContinuaAtravessaACaixa()
    {
        PadraoPat a = LeitorPat.Ler(Pat)[1];
        List<SegPat> s = LeitorPat.Segmentos(a, 0, 0, 10, 10, 1);
        Assert.NotEmpty(s);
        // a diagonal que passa pela origem vai de canto a canto
        Assert.Contains(s, g => Math.Abs(g.X1 - g.Y1) < 1e-9 && Math.Abs(Math.Abs(g.X2 - g.X1) - 10) < 1e-9);
    }

    [Fact]
    public void LimiteDeSegmentos()
    {
        PadraoPat a = LeitorPat.Ler(Pat)[1];
        Assert.True(LeitorPat.Segmentos(a, 0, 0, 1000, 1000, 0.01, limite: 50).Count <= 50);
    }
}
