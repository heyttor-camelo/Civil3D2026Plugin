using Civil3D2026Plugin.Modules.Viario;
using Xunit;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>O greide do usuario quando a geometria do eixo muda: as PVIs ficam no mesmo lugar da rua.</summary>
public class EixoNovoTests
{
    private static readonly Func<V2, double?> SemTerreno = _ => null;

    /// <summary>Terreno inclinado: 0,05 m por metro em X e 0,02 em Y.</summary>
    private static double? Terreno(V2 p) => 200.0 + (0.05 * p.X) + (0.02 * p.Y);

    private static GPath Linha(params (double X, double Y)[] v) =>
        new(v.Skip(1).Select((b, i) => Seg.Line(new V2(v[i].X, v[i].Y), new V2(b.X, b.Y))));

    /// <summary>Reta para leste, curva a esquerda com este raio e reta para norte, com as duas pontas sempre no mesmo lugar.</summary>
    private static GPath Curva(double raio)
    {
        V2 pc = new(150.0 - raio, 0.0), pt = new(150.0, raio);
        return new GPath(new[] { Seg.Line(new V2(0, 0), pc), new Seg(pc, pt, Math.Tan(Math.PI / 8.0)), Seg.Line(pt, new V2(150.0, 200.0)) });
    }

    /// <summary>Greide editado: duas curvas verticais, uma delas assimetrica.</summary>
    private static List<Pvi> Editado(double comprimento) => new()
    {
        new Pvi(0, 100.0), new Pvi(40, 102.0, 15, 15), new Pvi(comprimento - 45.0, 97.0, 12, 20), new Pvi(comprimento, 99.0)
    };

    private static void Iguais(IReadOnlyList<Pvi> espera, IReadOnlyList<Pvi> veio)
    {
        Assert.Equal(espera.Count, veio.Count);
        foreach ((Pvi e, Pvi v) in espera.Zip(veio))
        {
            Assert.Equal(e.S, v.S, 6);
            Assert.Equal(e.Z, v.Z, 6);
            Assert.Equal(e.Antes, v.Antes, 6);
            Assert.Equal(e.Depois, v.Depois, 6);
        }
    }

    /// <summary>Cada ponto da rua que continua no eixo tem a elevacao que tinha.</summary>
    private static void MesmaElevacao(IReadOnlyList<Pvi> tinha, GPath antes, IReadOnlyList<Pvi> tem, GPath agora)
    {
        int vistos = 0;
        for (double s = 0; s <= antes.Length; s += 0.5)
        {
            (double onde, _, double fora) = agora.Project(antes.PointAt(s));
            if (fora > 1e-6)
                continue;
            Assert.Equal(ViarioPerfis.Elevacao(tinha, s), ViarioPerfis.Elevacao(tem, onde), 6);
            vistos++;
        }

        Assert.True(vistos > 100, $"so {vistos} pontos em comum");
    }

    [Fact]
    public void Eixo_igual_nao_mexe_no_greide()
    {
        GPath eixo = Curva(45);
        List<Pvi> greide = Editado(eixo.Length);
        Iguais(greide, ViarioPerfis.NoEixoNovo(greide, eixo, Curva(45), false, Terreno));
    }

    [Theory]
    [InlineData(218.0)]
    [InlineData(185.0)]
    public void Fim_puxado_leva_a_ultima_PVI_pela_rampa_dela(double x)
    {
        GPath antes = Linha((0, 0), (120, 0), (200, 0)), agora = Linha((0, 0), (120, 0), (x, 0));
        List<Pvi> greide = Editado(200), novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Iguais(greide.Take(3).Append(new Pvi(x, 99.0 + (2.0 / 45.0 * (x - 200.0)))).ToList(), novo);
        MesmaElevacao(greide, antes, novo, agora);
    }

    [Theory]
    [InlineData(18.0)]
    [InlineData(-15.0)]
    public void Comeco_puxado_leva_o_greide_inteiro(double cresce)
    {
        GPath antes = Linha((0, 0), (120, 0), (120, 80)), agora = Linha((-cresce, 0), (120, 0), (120, 80));
        List<Pvi> greide = Editado(200), novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Assert.Equal(new[] { 0.0, 40.0 + cresce, 155.0 + cresce, 200.0 + cresce }, novo.Select(p => p.S));
        MesmaElevacao(greide, antes, novo, agora);
    }

    [Fact]
    public void Eixo_que_cresce_muito_ganha_uma_PVI_no_terreno_da_ponta_nova()
    {
        GPath antes = Linha((0, 0), (200, 0));
        List<Pvi> greide = Editado(200);

        GPath fim = Linha((0, 0), (290, 0));
        Iguais(greide.Append(new Pvi(290, 214.5)).ToList(), ViarioPerfis.NoEixoNovo(greide, antes, fim, false, Terreno));
        Iguais(greide.Append(new Pvi(290, 99.0)).ToList(), ViarioPerfis.NoEixoNovo(greide, antes, fim, false, SemTerreno));

        GPath comeco = Linha((-50, 0), (200, 0));
        List<Pvi> novo = ViarioPerfis.NoEixoNovo(greide, antes, comeco, false, Terreno);
        Iguais(greide.Select(p => p with { S = p.S + 50 }).Prepend(new Pvi(0, 197.5)).ToList(), novo);
        MesmaElevacao(greide, antes, novo, comeco);
    }

    [Fact]
    public void Eixo_encurtado_para_dentro_das_PVIs_nao_perde_o_que_passou_do_fim()
    {
        List<Pvi> greide = Editado(200);
        Iguais(greide, ViarioPerfis.NoEixoNovo(greide, Linha((0, 0), (200, 0)), Linha((0, 0), (160, 0)), false, Terreno));
    }

    [Theory]
    [InlineData(12.0)]
    [InlineData(30.0)]
    [InlineData(47.0)]
    [InlineData(70.0)]
    public void Eixo_encurtado_no_comeco_guarda_a_mesma_parabola_no_que_sobrou(double sai)
    {
        GPath antes = Linha((0, 0), (200, 0)), agora = Linha((sai, 0), (200, 0));
        List<Pvi> greide = Editado(200), novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Assert.Equal(0.0, novo[0].S);
        Assert.Equal(200.0 - sai, novo[^1].S, 9);
        Assert.Equal(sai < 55 ? 4 : 3, novo.Count);
        MesmaElevacao(greide, antes, novo, agora);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(22.0)]
    [InlineData(75.0)]
    public void Eixo_invertido_leva_o_greide_junto(double cresce)
    {
        GPath antes = Curva(45), agora = new GPath(antes.Segs.Take(2).Append(Seg.Line(antes.Segs[2].A, new V2(150, 200 + cresce)))).Reverse();
        List<Pvi> greide = Editado(antes.Length), novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Assert.Equal(cresce > ViarioPerfis.Esticar ? 5 : 4, novo.Count);
        Assert.Equal((20.0, 12.0), (novo[^3].Antes, novo[^3].Depois));
        MesmaElevacao(greide, antes, novo, agora);

        // De volta, e o de antes.
        Iguais(greide, ViarioPerfis.NoEixoNovo(ViarioPerfis.NoEixoNovo(greide, antes, antes.Reverse(), false, Terreno), antes.Reverse(), antes, false, Terreno));
    }

    [Theory]
    [InlineData(45.0, 60.0)]
    [InlineData(60.0, 20.0)]
    public void Raio_novo_na_curva_deixa_as_PVIs_no_mesmo_ponto_da_rua(double de, double para)
    {
        GPath antes = Curva(de), agora = Curva(para);
        double MeioDaCurva(GPath eixo) => eixo.SAt(1, 0.5);
        Assert.True(Math.Abs(agora.Length - antes.Length) > 5);
        List<Pvi> greide = new() { new(0, 100), new(60, 103, 20, 20), new(MeioDaCurva(antes), 100, 5, 5), new(antes.Length - 70.0, 98, 15, 15), new(antes.Length, 101) };
        List<Pvi> novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        foreach (int i in new[] { 0, 1, 3, 4 })
        {
            Assert.True(V2.Dist(antes.PointAt(greide[i].S), agora.PointAt(novo[i].S)) < 0.001, $"PVI {i} andou");
            Assert.Equal((greide[i].Z, greide[i].Antes, greide[i].Depois), (novo[i].Z, novo[i].Antes, novo[i].Depois));
        }

        // A de dentro da curva continua no meio dela.
        Assert.InRange(novo[2].S, MeioDaCurva(agora) - 1.0, MeioDaCurva(agora) + 1.0);
        Assert.Equal(100.0, novo[2].Z);
    }

    [Fact]
    public void Curva_vertical_encurta_quando_o_eixo_novo_nao_tem_mais_espaco()
    {
        GPath antes = Linha((0, 0), (100, 0), (100, 60), (160, 60), (160, 0), (260, 0)), agora = Linha((0, 0), (260, 0));
        List<Pvi> greide = new() { new(0, 100), new(60, 103, 40, 40), new(180, 99, 60, 60), new(310, 101, 60, 60), new(antes.Length, 100) };
        List<Pvi> novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Assert.Equal(260.0, novo[^1].S, 9);
        SemSobreposicao(novo);
        Assert.All(novo.Skip(1).Take(3), p => Assert.True(p.Curva > 10));
    }

    [Fact]
    public void Greide_que_o_plugin_lancou_vai_de_novo_do_terreno_ao_terreno()
    {
        List<Pvi> greide = new() { new(0, 200), new(200, 210) };
        GPath antes = Linha((0, 0), (200, 0)), agora = Linha((0, 40), (100, 0), (320, 0));
        Iguais(new List<Pvi> { new(0, 200.8), new(agora.Length, 216) }, ViarioPerfis.NoEixoNovo(greide, antes, agora, true, Terreno));
        Iguais(new List<Pvi> { new(0, 200), new(agora.Length, 210) }, ViarioPerfis.NoEixoNovo(greide, antes, agora, true, SemTerreno));
        Iguais(new List<Pvi> { new(0, 210), new(200, 200) }, ViarioPerfis.NoEixoNovo(greide, antes, antes.Reverse(), true, SemTerreno));
    }

    [Fact]
    public void Greide_que_o_usuario_fez_acabar_antes_da_ponta_continua_acabando_ali()
    {
        List<Pvi> greide = new() { new(20, 100), new(90, 103, 20, 20), new(170, 101) };
        GPath antes = Linha((0, 0), (200, 0));
        Iguais(greide, ViarioPerfis.NoEixoNovo(greide, antes, Linha((0, 0), (215, 0)), false, Terreno));
        Iguais(greide.Select(p => p with { S = p.S + 15 }).ToList(), ViarioPerfis.NoEixoNovo(greide, antes, Linha((-15, 0), (200, 0)), false, Terreno));
        Iguais(new List<Pvi> { new(30, 101), new(110, 103, 20, 20), new(180, 100) }, ViarioPerfis.NoEixoNovo(greide, antes, antes.Reverse(), false, Terreno));
    }

    [Fact]
    public void Anel_que_muda_de_raio_continua_fechando_na_mesma_elevacao()
    {
        static GPath Anel(double r)
        {
            double b = Math.Tan(Math.PI / 8.0);
            V2 e = new(r, 0), n = new(0, r), w = new(-r, 0), s = new(0, -r);
            return new GPath(new[] { new Seg(e, n, b), new Seg(n, w, b), new Seg(w, s, b), new Seg(s, e, b) });
        }

        GPath antes = Anel(20), agora = Anel(24);
        List<Pvi> greide = new() { new(0, 100), new(60, 101, 10, 10), new(antes.Length, 100) }, novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, Terreno);
        Assert.Equal(new[] { 0.0, 72.0, agora.Length }, novo.Select(p => Math.Round(p.S, 9)).Zip(new[] { 0.0, 72.0, agora.Length }, (a, b) => Math.Abs(a - b) < 1e-6 ? b : a));
        Assert.Equal(new[] { 100.0, 101.0, 100.0 }, novo.Select(p => p.Z));
        Iguais(greide, ViarioPerfis.NoEixoNovo(ViarioPerfis.NoEixoNovo(greide, antes, antes.Reverse(), false, Terreno), antes.Reverse(), antes, false, Terreno));
    }

    [Fact]
    public void Mudancas_ao_acaso_dao_um_greide_que_o_Civil_aceita_e_que_cobre_o_eixo()
    {
        Random r = new(20261226);
        double Entre(double a, double b) => a + (r.NextDouble() * (b - a));
        for (int caso = 0; caso < 3000; caso++)
        {
            // Eixo de 2 a 6 vertices que anda sempre para leste, e uma mudanca nele.
            List<(double X, double Y)> v = new() { (0, 0) };
            for (int i = r.Next(1, 6); i > 0; i--)
                v.Add((v[^1].X + Entre(25, 120), Entre(-40, 40)));
            GPath antes = Linha(v.ToArray());
            int mexe = r.Next(v.Count);
            v[mexe] = (v[mexe].X + Entre(-20, 20), v[mexe].Y + Entre(-30, 30));
            if (r.Next(4) == 0)
                v[^1] = (v[^1].X + Entre(0, 90), v[^1].Y);
            GPath agora = r.Next(4) == 0 ? Linha(v.ToArray()).Reverse() : Linha(v.ToArray());

            List<Pvi> greide = new() { new(0, Entre(90, 110)) };
            while (greide[^1].S + greide[^1].Depois + 12 < antes.Length)
            {
                double antesDela = r.Next(3) == 0 ? 0 : Entre(1, 25), s = greide[^1].S + greide[^1].Depois + antesDela + Entre(0, 30);
                if (s + antesDela + 1 > antes.Length)
                    break;
                if (s - greide[^1].S > 0.5)
                    greide.Add(new Pvi(s, Entre(90, 110), antesDela, antesDela));
            }

            greide.Add(new Pvi(antes.Length, Entre(90, 110)));
            List<Pvi> novo = ViarioPerfis.NoEixoNovo(greide, antes, agora, false, r.Next(2) == 0 ? Terreno : SemTerreno);
            SemSobreposicao(novo);
            Assert.True(Math.Abs(novo[0].S) < 1e-6, $"caso {caso}: comeca em {novo[0].S}");
            Assert.True(novo[^1].S > agora.Length - 1e-6, $"caso {caso}: acaba em {novo[^1].S}, eixo {agora.Length}");
        }
    }

    [Fact]
    public void Greide_das_PVIs_segue_o_Profile()
    {
        // A vista 3D mostra o eixo que ainda esta sendo puxado por aqui. De 2 em 2 m, a curva mais fechada daqui tem 2,3 mm de flecha.
        List<Pvi> pvis = Editado(200);
        Greide g = ViarioPerfis.ParaGreide(pvis, 200)!;
        Assert.Equal(FonteGreide.Civil, g.Fonte);
        for (double s = 0; s <= 200; s += 0.5)
            Assert.InRange(Math.Abs(g.Em(s) - ViarioPerfis.Elevacao(pvis, s)), 0, 0.0025);
        Assert.Null(ViarioPerfis.ParaGreide(pvis.Take(1).ToList(), 200));
    }

    private static void SemSobreposicao(List<Pvi> pvis)
    {
        for (int i = 1; i < pvis.Count; i++)
        {
            Assert.True(pvis[i].S > pvis[i - 1].S + 1e-3, $"PVI {i} em {pvis[i].S}, a anterior em {pvis[i - 1].S}");
            Assert.True(pvis[i].S - pvis[i].Antes > pvis[i - 1].S + pvis[i - 1].Depois - 1e-6, $"curvas {i - 1} e {i} sobrepostas");
        }
    }
}
