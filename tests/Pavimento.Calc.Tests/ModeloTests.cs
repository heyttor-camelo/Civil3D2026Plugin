using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class ModeloTests
{
    // Via reta de 200 m no eixo X. Afastamento + = direita = Y negativo.
    // Pista esquerda -10..-1, canteiro -1..+1 (aberto de 90 a 110), pista direita +1..+10,
    // boca de rua do lado direito entre 50 e 60, indo ate o afastamento 30.
    private static Pt P(double s, double o) => new(1000 + s, 5000 - o);

    private static IReadOnlyList<Pt> Quad(double s1, double s2, double o1, double o2)
        => new[] { P(s1, o1), P(s2, o1), P(s2, o2), P(s1, o2) };

    private static IReadOnlyList<Pt> Linha(double s1, double s2, double o, double passo = 5)
    {
        var l = new List<Pt>();
        for (double s = s1; s < s2; s += passo) l.Add(P(s, o));
        l.Add(P(s2, o));
        return l;
    }

    internal static EntradaPavimento Via()
    {
        var e = new EntradaPavimento();
        for (double s = 0; s <= 200; s += 2) e.Eixo.Add((s, 1000 + s, 5000));
        for (double s = 0; s < 200; s += 5)
        {
            e.Quads.Add(Quad(s, s + 5, -10, -1));
            e.Quads.Add(Quad(s, s + 5, 1, 10));
            if (s >= 90 && s < 110) e.Quads.Add(Quad(s, s + 5, -1, 1));
        }
        for (double o = 10; o < 30; o += 5) e.Quads.Add(Quad(50, 60, o, o + 5));
        e.Guias.Add(Linha(0, 200, -10));
        e.Guias.Add(Linha(0, 90, -1)); e.Guias.Add(Linha(110, 200, -1));
        e.Guias.Add(Linha(0, 90, 1)); e.Guias.Add(Linha(110, 200, 1));
        e.Guias.Add(Linha(0, 50, 10)); e.Guias.Add(Linha(60, 200, 10));
        // curva de esquina (nao e longitudinal): tem de ser ignorada como bordo
        e.Guias.Add(new[] { P(50, 10), P(50.5, 12), P(50, 30) });
        e.Divisas.Add(Linha(0, 95, -5.5)); e.Divisas.Add(Linha(105, 200, -5.5));
        e.Divisas.Add(Linha(0, 200, 5.5));
        return e;
    }

    [Fact]
    public void EixoProjetaEVolta()
    {
        // eixo em curva (raio 80 m)
        var am = new List<(double, double, double)>();
        for (int i = 0; i <= 100; i++) { double a = i * 0.0125; am.Add((i * 1.0, 80 * Math.Sin(a), 80 - 80 * Math.Cos(a))); }
        var eixo = new EixoRef(am);
        foreach (double s in new[] { 3.3, 20.0, 47.25, 99.0 })
            foreach (double o in new[] { -12.0, -0.4, 0, 7.5, 15 })
            {
                var p = eixo.Ponto(s, o);
                var ea = eixo.Projetar(p);
                Assert.InRange(ea.Estaca, s - 1e-6, s + 1e-6);
                Assert.InRange(ea.Afast, o - 1e-6, o + 1e-6);
            }
    }

    [Fact]
    public void QuatroFaixasNumeradasDaEsquerdaParaADireita()
    {
        var m = ModeloPavimento.Montar(Via());
        Assert.Equal(new[] { 1, 2, 3, 4 }, m.NumerosDeFaixa);
        foreach (int n in new[] { 1, 2, 3, 4 })
            Assert.InRange(m.RegiaoFaixa(n, 0, 200).Area, 899, 901);
        Assert.Equal(1, m.FaixaEm(P(30, -8))!.Numero);
        Assert.Equal(2, m.FaixaEm(P(30, -3))!.Numero);
        Assert.Equal(3, m.FaixaEm(P(30, 3))!.Numero);
        Assert.Equal(4, m.FaixaEm(P(30, 8))!.Numero);
        Assert.Null(m.FaixaEm(P(30, 0)));   // canteiro
        Assert.Null(m.FaixaEm(P(30, 15)));  // calcada
    }

    [Fact]
    public void DivisaLigadaNoVaoViraPendencia()
    {
        var m = ModeloPavimento.Montar(Via());
        Assert.Contains(m.Pendencias, p => p.Tipo == Cadeia.Divisa && Math.Abs(p.De - 95) < 0.01 && Math.Abs(p.Ate - 105) < 0.01);
        Assert.Contains(m.Pendencias, p => p.Tipo == Cadeia.Guia && Math.Abs(p.De - 50) < 0.01 && Math.Abs(p.Ate - 60) < 0.01);
    }

    [Fact]
    public void BocaDeRuaEAberturaDeCanteiroSaoAreasAParte()
    {
        var m = ModeloPavimento.Montar(Via());
        Assert.Equal(2, m.Areas.Count);
        var boca = m.Areas.Single(a => a.AfastMax > 20);
        var canteiro = m.Areas.Single(a => a.AfastMax < 2);
        Assert.InRange(boca.Area.Area, 199, 201);
        Assert.InRange(canteiro.Area.Area, 39, 41);
        Assert.Equal(4, boca.FaixaVizinha);
        Assert.Equal(0, boca.UnidaAFaixa);
        // isolada: a faixa 4 passa direto pela boca
        Assert.InRange(m.RegiaoFaixa(4, 40, 70).Area, 134.5, 135.5);
        Assert.Same(boca, m.AreaEm(P(55, 20)));
    }

    [Fact]
    public void LinhaDeContinuidadeNaBocaEABordaDaFaixa()
    {
        // linha pintada atravessando a boca, 20 cm alem do alinhamento do bordo
        var e = Via();
        e.Divisas.Add(Linha(50, 60, 10.2, 1));
        var m = ModeloPavimento.Montar(e);
        Assert.Equal(new[] { 1, 2, 3, 4 }, m.NumerosDeFaixa);
        var t = m.FaixaEm(P(55, 8))!;
        Assert.Equal(10.2, t.AfastDir(55), 3);
        Assert.Equal(10.0, t.AfastDir(45), 3);
        // 4,5 m x 30 m + 20 cm ao longo da boca (com as duas pontas em rampa de 1 m)
        Assert.InRange(m.RegiaoFaixa(4, 40, 70).Area, 136.7, 136.9);
        var boca = m.Areas.Single(a => a.AfastMax > 20);
        Assert.InRange(boca.Area.Area, 198.1, 198.3);
        // linha longe da ligacao (mais de 60 cm) nao e continuidade do bordo: fica como estava
        var e2 = Via();
        e2.Divisas.Add(Linha(50, 60, 11.0, 1));
        var m2 = ModeloPavimento.Montar(e2);
        Assert.Equal(10.0, m2.FaixaEm(P(55, 8))!.AfastDir(55), 3);
    }

    [Fact]
    public void AreaUnidaEntraNaFaixa()
    {
        var e = Via();
        e.Unioes.Add(new AjusteArea(55, 20, 4));
        var m = ModeloPavimento.Montar(e);
        Assert.Equal(4, m.Areas.Single(a => a.AfastMax > 20).UnidaAFaixa);
        Assert.InRange(m.RegiaoFaixa(4, 40, 70).Area, 334, 336);
        // recorte linear: so metade da boca
        Assert.InRange(m.RegiaoFaixa(4, 40, 55).Area, 4.5 * 15 + 99, 4.5 * 15 + 101);
        Assert.Single(m.RegiaoFaixa(4, 40, 70).Partes());
    }

    [Fact]
    public void NumeroDefinidoPeloUsuario()
    {
        var e = Via();
        e.Numeros.Add(new AjusteFaixa(30, 8, 7));
        var m = ModeloPavimento.Montar(e);
        Assert.Equal(7, m.FaixaEm(P(30, 8))!.Numero);
        Assert.InRange(m.RegiaoFaixa(7, 10, 20).Area, 44.9, 45.1);
    }

    [Fact]
    public void FatiaNovaFicaEntreOBordoExistenteEOBordoDoPavimento()
    {
        var e = Via();
        // existente 1 m para dentro do projeto de 0 a 120; depois coincide com o projeto
        e.Existente.Add(new[] { P(0, 9), P(100, 9), P(120, 9), P(125, 10), P(200, 10) });
        var m = ModeloPavimento.Montar(e, new OpcoesModelo { LarguraSarjetaExistente = 0 });
        Assert.InRange(m.FatiaNovaFaixa(4, 70, 100).Area, 29.5, 30.5);
        Assert.InRange(m.FatiaNovaFaixa(4, 150, 180).Area, 0, 0.5);
        // faixa do meio nao tem fatia nova
        Assert.InRange(m.FatiaNovaFaixa(3, 70, 100).Area, 0, 0.01);
    }

    [Fact]
    public void FatiaNovaContaASarjetaExistentePelaLarguraDasOpcoes()
    {
        var e = Via();
        // bordo existente 1 m para dentro do projeto; o cadastro nao tem o contorno da sarjeta
        e.Existente.Add(Linha(0, 200, 9));
        var m = ModeloPavimento.Montar(e, new OpcoesModelo { LarguraSarjetaExistente = 0.40 });
        // 1,00 m novo + 0,40 m da sarjeta existente, em 30 m
        Regiao f = m.FatiaNovaFaixa(4, 70, 100);
        Assert.InRange(f.Area, 41.5, 42.5);
        Assert.Single(f.Partes());
        Assert.InRange(m.FatiaNovaFaixa(3, 70, 100).Area, 0, 0.01);
    }

    [Fact]
    public void FatiaNovaContaASarjetaExistentePeloContornoDoCadastro()
    {
        var e = Via();
        e.Existente.Add(Linha(0, 200, 9));
        // contorno do meio-fio + sarjeta: face da sarjeta a 0,30 m do bordo existente (lado da pista) e fundo do meio-fio a 0,15 m (lado de fora);
        // de 0 a 140 so: dali em diante o cadastro nao tem o contorno
        e.Sarjeta.Add(new[] { P(0, 8.70), P(140, 8.70), P(140, 9.15), P(0, 9.15), P(0, 8.70) });
        // segunda linha, 0,50 m para dentro da pista: nao e sarjeta
        e.Sarjeta.Add(Linha(0, 140, 8.20));
        var m = ModeloPavimento.Montar(e, new OpcoesModelo { LarguraSarjetaExistente = 0.50 });
        // com contorno: 1,00 + 0,30 em 30 m (a largura das opcoes nao entra)
        Regiao f = m.FatiaNovaFaixa(4, 70, 100);
        Assert.InRange(f.Area, 38.5, 39.5);
        Assert.Single(f.Partes());
        // sem contorno no trecho: 1,00 + 0,50 em 30 m
        Assert.InRange(m.FatiaNovaFaixa(4, 150, 180).Area, 44.5, 45.5);
    }

    [Fact]
    public void LinhaDuplaViraUmaDivisaSo()
    {
        var e = Via();
        e.Divisas.Add(Linha(0, 200, 5.7));
        var m = ModeloPavimento.Montar(e);
        Assert.Equal(new[] { 1, 2, 3, 4 }, m.NumerosDeFaixa);
        Assert.Equal(2, m.Cadeias.Count(c => c.Tipo == Cadeia.Divisa));
    }

    /// <summary>
    /// Esquina em que o bordo novo coincide com o existente e o pavimento novo cobre a sarjeta existente (decisao do Heyvid,
    /// 19/12/2026): na area da esquina a sarjeta do contorno do cadastro conta sozinha; ao longo da via, nao.
    /// Aqui a borda da boca e reta: o raio maximo da esquina fica solto para testar o resto da regra.
    /// </summary>
    [Fact]
    public void NaEsquinaASarjetaExistenteCobertaContaSozinha()
    {
        EntradaPavimento Entrada()
        {
            var e = Via();
            // bordo existente igual ao do projeto: ao longo da via e nos dois lados da boca de rua
            e.Existente.Add(Linha(0, 50, 10)); e.Existente.Add(Linha(60, 200, 10));
            e.Existente.Add(new[] { P(50, 10), P(50, 30) });
            e.Existente.Add(new[] { P(60, 10), P(60, 30) });
            // contorno do meio-fio + sarjeta existentes so no lado 50 da boca: sarjeta de 0,35 m dentro do pavimento novo
            e.Sarjeta.Add(new[] { P(49.85, 10), P(50.35, 10), P(50.35, 30), P(49.85, 30), P(49.85, 10) });
            return e;
        }
        var m = ModeloPavimento.Montar(Entrada(), new OpcoesModelo { LarguraSarjetaExistente = 0.35, RaioMaxEsquina = double.PositiveInfinity });
        var boca = m.Areas.Single(a => a.AfastMax > 20);
        Regiao f = m.FatiaNovaArea(boca);
        // 0,35 x 20 m no lado que tem o contorno; o outro lado (sem contorno, so a largura das opcoes) nao conta sozinho
        Assert.InRange(f.Area, 6.6, 7.2);
        Assert.Single(f.Partes());
        // ao longo da via nada muda
        Assert.InRange(m.FatiaNovaFaixa(4, 0, 200).Area, 0, 0.01);

        // area unida a faixa: o alargamento da faixa leva a sarjeta da esquina
        var e2 = Entrada();
        e2.Unioes.Add(new AjusteArea(55, 20, 4));
        var m2 = ModeloPavimento.Montar(e2, new OpcoesModelo { LarguraSarjetaExistente = 0.35, RaioMaxEsquina = double.PositiveInfinity });
        Assert.InRange(m2.FatiaNovaFaixa(4, 0, 200).Area, 6.6, 7.2);
        Assert.InRange(m2.FatiaNovaFaixa(4, 0, 50.1).Area + m2.FatiaNovaFaixa(4, 50.1, 200).Area, 6.6, 7.2);

        // desligado nas opcoes: como antes
        var m3 = ModeloPavimento.Montar(Entrada(), new OpcoesModelo { LarguraSarjetaExistente = 0.35, SarjetaSozinhaMin = 0, RaioMaxEsquina = double.PositiveInfinity });
        Assert.True(m3.FatiaNovaArea(m3.Areas.Single(a => a.AfastMax > 20)).Vazia);
        // borda reta com o raio padrao (30 m): nao e curva de esquina, nao conta (achado do notebook na area A2)
        var m4 = ModeloPavimento.Montar(Entrada(), new OpcoesModelo { LarguraSarjetaExistente = 0.35 });
        Assert.True(m4.FatiaNovaArea(m4.Areas.Single(a => a.AfastMax > 20)).Vazia);
    }

    /// <summary>Raio do pedaco de sarjeta: curva de esquina tem raio pequeno; tira reta ou de largura variavel, infinito.</summary>
    [Fact]
    public void AlargamentoNaoDeixaVaoAteAFaixaVizinha()
    {
        // faixa 4 de 5,50 a 10; bordo existente perto da divisa, com 0,30 m de sarjeta do lado dela
        ModeloPavimento M(double existente, double vao)
        {
            var e = Via();
            e.Existente.Add(Linha(0, 200, existente));
            e.Sarjeta.Add(Linha(0, 200, existente - 0.30));
            return ModeloPavimento.Montar(e, new OpcoesModelo { VaoAteFaixaVizinha = vao });
        }
        // sobra de 0,40 m entre a sarjeta e a divisa: entra, o Alargamento encosta na faixa 3 (4,50 x 30 m)
        Assert.InRange(M(6.20, 0.50).FatiaNovaFaixa(4, 70, 100).Area, 134.5, 135.5);
        // desligado: para na sarjeta, que conta mesmo com as sementes (30 cm da divisa) perto dela
        Assert.InRange(M(6.20, 0).FatiaNovaFaixa(4, 70, 100).Area, 122.5, 123.5);
        Assert.InRange(M(5.85, 0).FatiaNovaFaixa(4, 70, 100).Area, 133, 134);
        // asfalto existente de 1,00 m ate a divisa: continua fora
        Assert.InRange(M(6.80, 0.50).FatiaNovaFaixa(4, 70, 100).Area, 104.5, 105.5);
        // a faixa vizinha nao ganha nada
        Assert.InRange(M(6.20, 0.50).FatiaNovaFaixa(3, 70, 100).Area, 0, 0.01);
    }

    [Fact]
    public void RaioDaTiraDeSarjeta()
    {
        static List<Pt> Arco(double raio, double comprimento, double largura)
        {
            var r = new List<Pt>(); int n = 24; double ang = comprimento / raio;
            for (int i = 0; i <= n; i++) { double a = ang * i / n; r.Add(new Pt(raio * Math.Sin(a), raio - raio * Math.Cos(a))); }
            for (int i = n; i >= 0; i--) { double a = ang * i / n; r.Add(new Pt((raio - largura) * Math.Sin(a), raio - (raio - largura) * Math.Cos(a))); }
            return r;
        }
        // canto da esquina: 4 m de sarjeta de 0,30 m com raio 6 m e com raio 12 m
        Assert.InRange(ModeloPavimento.RaioDaTira(Arco(6, 4, 0.30), 0.30), 4, 9);
        Assert.InRange(ModeloPavimento.RaioDaTira(Arco(12, 5, 0.30), 0.30), 8, 18);
        // borda reta de 18 m e de 3 m; a de 3 m com a largura variando de 0,30 a 0,37 (cadastro)
        Assert.True(double.IsPositiveInfinity(ModeloPavimento.RaioDaTira(new[] { new Pt(0, 0), new Pt(18, 0), new Pt(18, 0.3), new Pt(0, 0.3) }, 0.30)));
        Assert.True(double.IsPositiveInfinity(ModeloPavimento.RaioDaTira(new[] { new Pt(0, 0), new Pt(3, 0), new Pt(3, 0.37), new Pt(0, 0.30) }, 0.335)));
        // curva aberta da propria via (raio 150 m, 18 m de comprimento): fora do limite de 30 m
        Assert.True(ModeloPavimento.RaioDaTira(Arco(150, 18, 0.30), 0.30) > 30);
    }
}
