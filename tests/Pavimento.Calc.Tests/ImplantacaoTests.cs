using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class ImplantacaoTests
{
    private readonly ITestOutputHelper _out;
    public ImplantacaoTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void ViaTodaPropoeOsIntervalosDePavimentoNovo()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        List<ItemImport> itens = Implantacao.Conferir(m, Array.Empty<TrechoExistente>(), "Implantação");
        _out.WriteLine($"{itens.Count} itens em {sw.ElapsedMilliseconds} ms");
        double total = 0;
        foreach (ItemImport i in itens)
        {
            Regiao r = i.Area != null ? m.FatiaNovaArea(i.Area) : m.FatiaNovaFaixa(i.Faixa, i.Inicio, i.Fim);
            total += r.Area;
            _out.WriteLine($"{(i.Area != null ? i.Area.Codigo : "F" + i.Faixa)} {NotaServico.Estaca(i.Inicio)} a {NotaServico.Estaca(i.Fim)} {r.Area:0.00} m2");
            Assert.True(i.Pode);
            Assert.Equal(Math.Round(r.Area, 2) >= Implantacao.AreaMarcar, i.Marcar);
            // area a parte: as estacas do item sao as do pavimento novo e o recorte por elas da a mesma area
            if (i.Area != null) Assert.InRange(m.FatiaNovaArea(i.Area, i.Inicio, i.Fim).Area, r.Area - 0.05, r.Area + 0.001);
            Assert.Equal(NotaImport.Fatia, i.Origem.Modo);
            Assert.True(r.Area >= Implantacao.AreaMin);
        }
        _out.WriteLine($"total {total:0.00} m2");
        Assert.NotEmpty(itens);
        // a soma dos intervalos de cada faixa = toda a parte nova da faixa (fora os fiapos abaixo do minimo)
        foreach (int n in m.NumerosDeFaixa)
        {
            (double de, double ate) = m.ExtensaoDaFaixa(n)!.Value;
            double toda = m.FatiaNovaFaixa(n, de, ate).Area;
            double soma = itens.Where(i => i.Area == null && i.Faixa == n).Sum(i => m.FatiaNovaFaixa(n, i.Inicio, i.Fim).Area);
            Assert.InRange(soma, toda - 1.0, toda + 0.05);
        }
        // com tudo lancado, nada mais e proposto
        var ja = itens.Select((i, k) => new TrechoExistente(k + 1, i.Faixa, i.Area?.Codigo ?? "", i.Inicio, i.Fim, NotaImport.Fatia, "Implantação"));
        Assert.Empty(Implantacao.Conferir(m, ja, "Implantação"));
    }
}
