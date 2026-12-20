using Clipper2Lib;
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

    /// <summary>
    /// Alargamento da faixa com a area da esquina unida a ela: cortar o trecho em qualquer estaca nao muda a soma
    /// (achado do notebook na 2.189.0: cortado dentro da esquina, a rua existente passava a contar como nova).
    /// </summary>
    [Fact]
    public void AlargamentoCortadoNaEsquina_SomaIgual()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        var m0 = ModeloPavimento.Montar(e);
        var a6 = m0.Areas.Single(a => a.De > 580 && a.De < 590 && a.AfastMax < 0);
        e.Unioes.Add(new AjusteArea(a6.Referencia.Estaca, a6.Referencia.Afast, 1));
        var m = ModeloPavimento.Montar(e);
        e.Unioes.RemoveAt(e.Unioes.Count - 1);
        Assert.Equal(1, m.Areas.Single(a => a.De > 580 && a.De < 590 && a.AfastMax < 0).UnidaAFaixa);

        double s1 = 555, s2 = 640;
        double total = m.FatiaNovaFaixa(1, s1, s2).Area;
        _out.WriteLine($"faixa 1 {s1}-{s2}: {total:0.0} m2");
        Assert.InRange(total, 140, 200);
        for (double corte = 560; corte < 640; corte += 5)
        {
            double a = m.FatiaNovaFaixa(1, s1, corte).Area, b = m.FatiaNovaFaixa(1, corte, s2).Area;
            _out.WriteLine($"corte {corte}: {a:0.0} + {b:0.0} = {a + b:0.0}");
            Assert.InRange(a + b, total - 0.5, total + 0.5);
        }
    }

    /// <summary>
    /// O Alargamento prevalece sobre a faixa inteira no mesmo lugar: a faixa fica so com a parte existente e as duas areas
    /// somam a da faixa (exemplo do Heyvid de 19/12, 16:16: a solucao da faixa para onde comeca o alargamento).
    /// </summary>
    [Fact]
    public void AlargamentoPrevaleceSobreAFaixaInteira()
    {
        var m = Modelo.Value;
        if (m == null) return;
        Regiao inteira = m.RegiaoFaixa(1, 555.4, 584.0), nova = m.FatiaNovaFaixa(1, 555.4, 584.0);
        Regiao resto = m.Menos(inteira, new[] { nova });
        _out.WriteLine($"faixa {inteira.Area:0.00}, alargamento {nova.Area:0.00}, resto {resto.Area:0.00}, partes {resto.Partes().Count}");
        Assert.InRange(nova.Area, 30, 36);
        Assert.InRange(resto.Area + nova.Area, inteira.Area - 0.3, inteira.Area + 0.01);
        Assert.Single(resto.Partes());
        Assert.False(m.Sobrepoe(resto, nova));
        Assert.True(m.Sobrepoe(inteira, nova));
        // sem alargamento por perto, nada muda
        Regiao a = m.RegiaoFaixa(2, 100, 140);
        Assert.Equal(a.Area, m.Menos(a, new[] { m.FatiaNovaFaixa(2, 100, 140) }).Area, 6);
    }

    /// <summary>
    /// Na boca da rua lateral a borda da faixa segue a linha de continuidade pintada (ficava 18 cm aquem dela, com uma
    /// tira sem hachura entre a faixa e a linha); depois da boca segue o bordo desenhado, que nao entra na cadeia porque
    /// vira a esquina na mesma polilinha. Pedido do Heyvid de 19/12, 16:49 ("vao da sarjeta").
    /// </summary>
    [Fact]
    public void NaBocaDaRuaAFaixaVaiAteALinhaDeContinuidade()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var t = m.Faixas.Single(f => f.Numero == 4 && f.Cobre(575));
        // linha branca do cadastro: 569,2 -> 8,91; 579,7 -> 9,38; 581,4 -> 9,43
        Assert.Equal(8.97, t.AfastDir(570.2), 2);
        Assert.Equal(9.38, t.AfastDir(579.7), 2);
        // bordo desenhado depois da boca: 590,5 -> 9,43
        Assert.Equal(9.43, t.AfastDir(590.5), 2);
        // a area da boca comeca na linha: nao sobra pavimento entre a faixa e a linha
        var boca = m.Areas.Single(a => a.De > 565 && a.Ate < 585 && a.AfastMax > 12);
        Assert.False(boca.Area.Contem(m.Eixo.Ponto(575, 9.15)));
        Assert.True(m.RegiaoFaixa(4, 570, 580).Contem(m.Eixo.Ponto(575, 9.15)));
        // sem a regra, a faixa fica na ligacao paralela a divisa vizinha
        var e = WaldyrTests.Carregar()!;
        var m0 = ModeloPavimento.Montar(e, new OpcoesModelo { ColarNaLinha = 0 });
        Assert.Equal(9.03, m0.Faixas.Single(f => f.Numero == 4 && f.Cobre(575)).AfastDir(575), 2);
    }

    /// <summary>
    /// Seguir o bordo desenhado no vao nao pode deixar dente: o rabo da curva do meio-fio (que se afasta da ligacao ate sair
    /// da tolerancia) fica fora. Achado do notebook no teste da 2.189.5: faixa 1, borda esquerda, 584 a 587, degrau de 0,47 m.
    /// </summary>
    [Fact]
    public void BordaNoVaoNaoSegueOMeioFioQueViraAEsquina()
    {
        var m = Modelo.Value;
        if (m == null) return;
        var m0 = ModeloPavimento.Montar(WaldyrTests.Carregar()!, new OpcoesModelo { ColarNaLinha = 0 });
        Tira t = m.Faixas.Single(f => f.Numero == 1 && f.Cobre(586)), t0 = m0.Faixas.Single(f => f.Numero == 1 && f.Cobre(586));
        double maior = 0;
        for (double s = 584; s <= 588; s += 0.25) maior = Math.Max(maior, Math.Abs(t.AfastEsq(s) - t0.AfastEsq(s)));
        _out.WriteLine($"faixa 1, borda esquerda de 584 a 588: maior desvio da ligacao {maior:0.00} m");
        Assert.InRange(maior, 0, 0.15);
        // nenhum degrau de mais de 25 cm em menos de meio metro nas bordas das faixas 1 a 4 (fora da ponta do canteiro, em 612 a 614)
        foreach (Tira f in m.Faixas.Where(f => f.Numero <= 4))
            for (double s = Math.Max(f.De, 80) + 0.5; s < Math.Min(f.Ate, 700); s += 0.25)
            {
                if (s > 611 && s < 615) continue;
                Assert.InRange(Math.Abs(f.AfastEsq(s) - f.AfastEsq(s - 0.5)), 0, 0.25);
                Assert.InRange(Math.Abs(f.AfastDir(s) - f.AfastDir(s - 0.5)), 0, 0.25);
            }
    }

    /// <summary>
    /// Com a largura minima da faixa em 0,50 m (como no desenho do Heyvid), a ligacao de vao de uma linha de continuidade
    /// (de uma boca de rua a outra, sem linha desenhada) virava divisa: nascia uma "faixa 7" de 0,67 m junto do bordo, de
    /// 462 a 506, tirada da faixa 4, e sobrava pavimento sem faixa de 522 a 564. Achado do notebook em 19/12/2026.
    /// Os trechos ja lancados acompanham a faixa pelo ponto de referencia quando a numeracao muda.
    /// </summary>
    [Fact]
    public void LigacaoDeVaoJuntoDoBordoNaoCriaFaixa()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        var antes = ModeloPavimento.Montar(e, new OpcoesModelo { LarguraMinFaixa = 0.5, LigacaoPertoDoBordo = 0 });
        var m = ModeloPavimento.Montar(WaldyrTests.Carregar()!, new OpcoesModelo { LarguraMinFaixa = 0.5 });
        Assert.Equal(8, antes.NumerosDeFaixa.Count);
        Assert.Contains(antes.Faixas, t => t.LarguraMedia < 1.0);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, m.NumerosDeFaixa);
        Assert.DoesNotContain(m.Faixas, t => t.LarguraMedia < 1.0);
        // a faixa 4 vai ate o bordo de 420 a 700, numa tira so, e recupera a area
        Assert.Single(m.Faixas, t => t.Numero == 4 && t.Ate > 420 && t.De < 700);
        double a0 = antes.RegiaoFaixa(4, 440, 580).Area, a1 = m.RegiaoFaixa(4, 440, 580).Area;
        _out.WriteLine($"faixa 4 de 440 a 580: {a0:0.0} -> {a1:0.0} m2");
        Assert.InRange(a1 - a0, 28, 31);
        // trecho lancado na faixa do canteiro (8 antes, 7 agora): o ponto de referencia leva ao numero novo
        EstAf r = antes.ReferenciaDaFaixa(8, 555.4, 604.0)!.Value;
        Assert.Equal(8, antes.FaixaEm(r.Estaca, r.Afast)!.Numero);
        Assert.Equal(7, m.FaixaEm(r.Estaca, r.Afast)!.Numero);
        Assert.Equal(antes.RegiaoFaixa(8, 555.4, 604.0).Area, m.RegiaoFaixa(7, 555.4, 604.0).Area, 2);
        // quem estava nas faixas 1 a 4 continua nelas
        foreach (int n in new[] { 1, 2, 3, 4 })
        {
            EstAf q = antes.ReferenciaDaFaixa(n, 100, 300)!.Value;
            Assert.Equal(n, m.FaixaEm(q.Estaca, q.Afast)!.Numero);
        }
        // com a largura padrao (1,80 m) nada muda
        var p0 = ModeloPavimento.Montar(WaldyrTests.Carregar()!, new OpcoesModelo { LigacaoPertoDoBordo = 0 });
        var p1 = Modelo.Value!;
        Assert.Equal(p0.NumerosDeFaixa, p1.NumerosDeFaixa);
        foreach (int n in p1.NumerosDeFaixa)
            Assert.Equal(p0.RegiaoFaixa(n, 0, 1000).Area, p1.RegiaoFaixa(n, 0, 1000).Area, 3);
    }

    /// <summary>
    /// Abertura do canteiro depois da 30+0 (pedido do Heyvid, 19/12/2026: "a hachura nao consegue vir ate aqui"). A faixa do
    /// canteiro acaba onde a linha pintada dela acaba (30+4,91); dali ate o nariz do canteiro seguinte o pavimento novo fica
    /// na area da abertura. Unida a faixa, o trecho vai ate o fim da area e o Alargamento e a soma das duas partes novas:
    /// a metade da abertura que e asfalto existente da pista contraria nao entra (entrava: 22,5 m2 em vez de 11,3).
    /// </summary>
    [Fact]
    public void AberturaDeCanteiroUnidaAFaixaContaSoAParteNova()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        var op = new OpcoesModelo { LarguraMinFaixa = 0.5 };
        var solta = ModeloPavimento.Montar(e, op);
        AreaAParte a = solta.AreaEm(solta.Eixo.Ponto(606, 0.2))!;
        Assert.InRange(a.De, 599, 602); Assert.InRange(a.Ate, 612, 615);
        Tira canteiro = solta.Faixas.Single(t => t.De > 540 && t.Ate > 600 && t.Ate < 610 && t.LarguraMedia < 2.5);
        int n = canteiro.Numero;
        Assert.InRange(canteiro.Ate, 604, 606);
        double novaFaixa = solta.FatiaNovaFaixa(n, 0, 2000).Area, novaArea = solta.FatiaNovaArea(a).Area;
        Assert.InRange(novaArea, 9, 13);
        Assert.True(novaArea < 0.6 * a.Area.Area, "so parte da abertura e pavimento novo");
        Assert.Equal(canteiro.Ate, solta.ExtensaoDaFaixa(n)!.Value.Ate, 6);

        var e2 = WaldyrTests.Carregar()!;
        e2.Unioes.Add(new AjusteArea(a.Referencia.Estaca, a.Referencia.Afast, n));
        var m = ModeloPavimento.Montar(e2, op);
        AreaAParte unida = m.Areas.Single(x => x.UnidaAFaixa == n);
        Assert.Equal(unida.Ate, m.ExtensaoDaFaixa(n)!.Value.Ate, 6);
        Assert.True(unida.Ate > canteiro.Ate + 5);
        double tudo = m.FatiaNovaFaixa(n, 0, 2000).Area;
        _out.WriteLine($"faixa {n}: nova {novaFaixa:0.00} + abertura {novaArea:0.00} = {novaFaixa + novaArea:0.00}; unida {tudo:0.00}; abertura inteira {a.Area.Area:0.00}");
        Assert.Equal(novaFaixa + novaArea, tudo, 1);
        // o trecho esticado ate o fim da abertura leva a parte nova dela
        double ateFaixa = m.FatiaNovaFaixa(n, canteiro.De, canteiro.Ate).Area, ateArea = m.FatiaNovaFaixa(n, canteiro.De, unida.Ate).Area;
        Assert.True(ateArea > ateFaixa + 3, $"{ateFaixa:0.00} -> {ateArea:0.00}");
        // as outras unioes continuam iguais a soma das partes (esquina da area A6 com a faixa 1)
        foreach (AreaAParte o in solta.Areas.Where(x => x.FaixaVizinha > 0 && x.Id != a.Id))
        {
            var e3 = WaldyrTests.Carregar()!;
            e3.Unioes.Add(new AjusteArea(o.Referencia.Estaca, o.Referencia.Afast, o.FaixaVizinha));
            var m3 = ModeloPavimento.Montar(e3, op);
            Assert.Equal(solta.FatiaNovaFaixa(o.FaixaVizinha, 0, 2000).Area + solta.FatiaNovaArea(o).Area, m3.FatiaNovaFaixa(o.FaixaVizinha, 0, 2000).Area, 1);
        }
    }

    /// <summary>
    /// A parte nova de uma faixa com area unida sai sem aneis de emenda (fiapos de area quase zero entre a parte da faixa
    /// e a da area): com eles o Hatch nasce com contornos internos degenerados e Hatch.Area deixa de responder.
    /// </summary>
    [Fact]
    public void AlargamentoDeFaixaComAreaUnidaNaoTemAnelDeEmenda()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        var op = new OpcoesModelo { LarguraMinFaixa = 0.5 };
        var solta = ModeloPavimento.Montar(e, op);
        int casos = 0;
        foreach (AreaAParte o in solta.Areas.Where(x => x.FaixaVizinha > 0))
        {
            var e2 = WaldyrTests.Carregar()!;
            e2.Unioes.Add(new AjusteArea(o.Referencia.Estaca, o.Referencia.Afast, o.FaixaVizinha));
            var m = ModeloPavimento.Montar(e2, op);
            var (de, ate) = m.ExtensaoDaFaixa(o.FaixaVizinha)!.Value;
            foreach (var (a, b) in new[] { (de, ate), (o.De - 15, o.Ate + 15), (o.De - 15, 0.5 * (o.De + o.Ate)) })
            {
                Regiao r = m.FatiaNovaFaixa(o.FaixaVizinha, a, b);
                if (r.Vazia) continue;
                casos++;
                var areas = r.Caminhos.Select(c => Clipper.Area(c) / (Regiao.Escala * Regiao.Escala)).ToList();
                _out.WriteLine($"A{o.Id} + faixa {o.FaixaVizinha} [{a:0.0} a {b:0.0}]: {r.Area:0.00} m2, aneis {string.Join(" ", areas.Select(x => x.ToString("0.0000")))}");
                Assert.DoesNotContain(areas, x => Math.Abs(x) < 0.02);
            }
        }
        Assert.True(casos >= 6);
    }
}
