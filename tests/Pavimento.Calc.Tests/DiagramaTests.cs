using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class DiagramaTests
{
    private readonly ITestOutputHelper _out;
    public DiagramaTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void DiagramaDaViaTemLinhasReguaEBarras()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        int f1 = m.NumerosDeFaixa[0];
        (double de, double ate) = m.ExtensaoDaFaixa(f1)!.Value;
        double meio = 0.5 * (de + ate);
        var trechos = new List<TrechoDiagrama>
        {
            new(1, f1, "", de, meio, false, "A", 1234.5),
            new(2, f1, "", de + 20, de + 60, true, "Implantação", 55.25),
            new(3, 0, m.Areas[0].Codigo, m.Areas[0].De, m.Areas[0].Ate, false, "D", 10),
            new(4, 999, "", de, ate, false, "A", 1),   // faixa que nao existe: sem barra
        };
        DiagramaLinear d = DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama { Titulo = "DIAGRAMA" });
        _out.WriteLine($"{d.Titulos.Count} linhas, {d.Linhas.Count} retas, {d.Quadros.Count} quadros, {d.Textos.Count} textos, {d.Barras.Count} barras; " +
            $"largura {d.Largura:0.00}, titulos {d.LarguraTitulos:0.00}, pe {d.Pe:0.00}, numero a cada {d.CadaEstaca} estacas");

        Assert.Equal(m.NumerosDeFaixa.Count, d.Titulos.Count(t => t.StartsWith("FAIXA")));
        Assert.Contains("ÁREAS", d.Titulos);
        Assert.Equal(3, d.Barras.Count);
        Assert.Equal(d.Fim - d.Inicio, d.Largura, 6);
        Assert.Equal(5, d.CadaEstaca);   // texto 1,5 e escala 1: numero a cada 100 m, como na LISP

        // a barra do trecho 1 vai da estaca inicial ao meio, na linha da faixa
        BarraDiagrama b1 = d.Barras.Single(b => b.Trecho == 1);
        Assert.Equal(d.X(de), b1.X1, 6);
        Assert.Equal(d.X(meio), b1.X2, 6);
        Assert.Equal(0, b1.Linha);
        // o Alargamento fica por cima, dentro da altura da barra de faixa inteira
        BarraDiagrama b2 = d.Barras.Single(b => b.Trecho == 2);
        Assert.True(b2.YCima < b1.YCima && b2.YBaixo > b1.YBaixo);
        Assert.Equal(2, d.BarraEm(d.X(de + 40), 0.5 * (b2.YCima + b2.YBaixo))!.Trecho);
        Assert.Equal(1, d.BarraEm(d.X(de + 5), 0.5 * (b1.YCima + b1.YBaixo))!.Trecho);
        Assert.Null(d.BarraEm(d.X(ate) - 1, 0.5 * (b1.YCima + b1.YBaixo)));

        // texto da barra de faixa inteira: no maior pedaco livre (depois do Alargamento), com extensao e area
        TextoDiagrama t1 = d.Textos.Single(t => t.Texto.StartsWith("A   "));
        Assert.Contains("1.234,50 m²", t1.Texto);
        Assert.True(t1.Posicao.X > b2.X2);

        // estaca sob o cursor: ida e volta; fora do quadro, nada
        Assert.Equal(de + 33.3, d.EstacaEm(d.X(de + 33.3), -1)!.Value, 6);
        Assert.Null(d.EstacaEm(-1, -1));
        Assert.Null(d.EstacaEm(10, d.Pe - 0.1));
        Assert.Null(d.EstacaEm(10, d.ReguaCima + 0.1));

        // tudo dentro do retangulo de fora
        foreach (LinhaDiagrama l in d.Linhas)
            foreach (Pt p in new[] { l.A, l.B })
            {
                Assert.InRange(p.X, -d.LarguraTitulos - 1e-6, d.Largura + 1e-6);
                Assert.InRange(p.Y, d.Pe - 1e-6, d.ReguaCima + 1e-6);
            }
        foreach (BarraDiagrama b in d.Barras) Assert.InRange(b.X2, b.X1 + 0.049, d.Largura + 1e-6);

        // a assinatura muda quando um trecho muda e so entao
        string a = d.Assinatura();
        Assert.Equal(a, DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama { Titulo = "DIAGRAMA" }).Assinatura());
        // prefixo da numeracao das faixas: muda o titulo das linhas e a assinatura
        DiagramaLinear fx = DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama { Titulo = "DIAGRAMA", PrefixoFaixa = "FX-" });
        Assert.Contains("FX-" + f1, fx.Titulos);
        Assert.Contains("FAIXA " + f1, d.Titulos);
        Assert.NotEqual(a, fx.Assinatura());
        Assert.Contains(f1.ToString(), DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama { PrefixoFaixa = "" }).Titulos);
        trechos[0] = trechos[0] with { Fim = meio + 20 };
        Assert.NotEqual(a, DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama { Titulo = "DIAGRAMA" }).Assinatura());
    }

    [Fact]
    public void EscalaReduzidaEspacaOsNumerosDaRegua()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        DiagramaLinear d = DiagramaLinear.Montar(m, Array.Empty<TrechoDiagrama>(), new OpcoesDiagrama { EscalaH = 0.1, Texto = 1.5 });
        Assert.Equal((d.Fim - d.Inicio) * 0.1, d.Largura, 6);
        Assert.True(d.CadaEstaca * 20 * 0.1 >= 40 * 1.5);
        Assert.Empty(d.Barras);
    }

    [Fact]
    public void BandsMudamOrdemVisibilidadeTituloEAltura()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        int f1 = m.NumerosDeFaixa[0], f2 = m.NumerosDeFaixa[1];
        (double de, double ate) = m.ExtensaoDaFaixa(f1)!.Value;
        var trechos = new List<TrechoDiagrama> { new(1, f1, "", de, de + 100, false, "A", 700), new(2, f2, "", de, de + 50, false, "B", 300) };
        DiagramaLinear padrao = DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama());
        Assert.Equal(padrao.Titulos.Count * padrao.AlturaLinha, padrao.AlturaTotal, 9);
        Assert.DoesNotContain(padrao.Textos, t => t.Texto.Contains('+'));

        // a faixa 2 primeiro, com titulo e altura proprios; a faixa 1 escondida; estacas nas pontas das barras; o resto segue
        var o = new OpcoesDiagrama
        {
            ReguaBaixo = false, CadaEstaca = 3, TextoArea = false, EstacasNasBarras = true,
            Linhas = new List<LinhaOpcao>
            {
                new(DiagramaLinear.ChaveFaixa(f2), true, "PISTA X", 20),
                new(DiagramaLinear.ChaveFaixa(f1), false),
            },
        };
        DiagramaLinear d = DiagramaLinear.Montar(m, trechos, o);
        Assert.Equal("PISTA X", d.Titulos[0]);
        Assert.Equal(20, d.Alturas[0], 9);
        Assert.DoesNotContain(DiagramaLinear.ChaveFaixa(f1), d.Chaves);
        Assert.Equal(padrao.Titulos.Count - 1, d.Titulos.Count);   // saiu uma faixa
        Assert.Equal(0, d.ReguaBaixo, 9);
        Assert.Equal(3, d.CadaEstaca);
        Assert.Equal(-d.AlturaTotal, d.Pe, 9);
        // so o trecho da faixa visivel tem barra, na linha 0, e o texto dela nao traz a area
        BarraDiagrama b = Assert.Single(d.Barras);
        Assert.Equal(2, b.Trecho);
        Assert.Equal(d.Y(0, 0.32), b.YCima, 9);   // com as estacas nas pontas a barra desce (0.18 sem elas)
        Assert.DoesNotContain(d.Textos, t => t.Texto.Contains("m²"));
        // estacas do trecho escritas na folga de cima da linha da barra, sem passar da moldura
        var nasPontas = d.Textos.Where(x => x.Camada == DiagramaLinear.Estacas && x.Texto.Contains('+')).ToList();
        Assert.Equal(2, nasPontas.Count);
        Assert.All(nasPontas, x => Assert.InRange(x.Posicao.Y, b.YCima + 0.5 * x.Altura, d.Y(0, 0.08) - 0.5 * x.Altura));
        Assert.All(nasPontas, x => Assert.InRange(x.Posicao.X, 0, d.Largura));
        Assert.NotEqual(padrao.Assinatura(), d.Assinatura());
        // linha nova na via (nao citada na lista) continua aparecendo
        Assert.Equal(DiagramaLinear.LinhasPadrao(m, "FAIXA ").Count, DiagramaLinear.Resolver(DiagramaLinear.LinhasPadrao(m, "FAIXA "), o.Linhas).Count);
    }
}
