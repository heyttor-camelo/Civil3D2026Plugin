using Civil3D2026Plugin.Modules.Viario;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Viario.Tests;

/// <summary>Triangulacao com linhas obrigatorias (malha 3D e Surface do Viario).</summary>
public class TriangulacaoTests
{
    private readonly ITestOutputHelper _out;

    public TriangulacaoTests(ITestOutputHelper output) => _out = output;

    /// <summary>
    /// O que toda malha tem de cumprir: triangulos anti-horarios que cobrem a caixa sem buraco nem sobra,
    /// vizinhos coerentes e Delaunay em toda aresta que nao e de linha.
    /// </summary>
    internal static void Conferir(Triangulacao t, Box2 dados)
    {
        double area = 0;
        double maior = 0;
        for (int i = 0; i < t.Triangulos; i++)
        {
            (int a, int b, int c) = t.Triangulo(i);
            V2 pa = t.Ponto(a), pb = t.Ponto(b), pc = t.Ponto(c);
            double dobro = V2.Cross(pb - pa, pc - pa);
            Assert.True(dobro > -1e-3, $"triangulo {i} virado: {dobro}");
            area += dobro / 2.0;
            int[] v = { a, b, c };
            for (int k = 0; k < 3; k++)
            {
                int o = t.Vizinho(i, k);
                if (o < 0)
                {
                    Assert.True(v[k] < Triangulacao.DaCaixa && v[(k + 1) % 3] < Triangulacao.DaCaixa, "borda fora da caixa");
                    continue;
                }

                (int oa, int ob, int oc) = t.Triangulo(o);
                int[] w = { oa, ob, oc };
                int volta = Enumerable.Range(0, 3).Single(j => w[j] == v[(k + 1) % 3] && w[(j + 1) % 3] == v[k]);
                Assert.Equal(i, t.Vizinho(o, volta));
                Assert.Equal(t.Marcada(i, k), t.Marcada(o, volta));
                if (t.Marcada(i, k) || t.NaCaixa(i) || t.NaCaixa(o))
                    continue;

                // Circulo vazio, com folga para os empates (pontos em grade) e para o arredondamento da grade.
                V2 d = t.Ponto(w[(volta + 2) % 3]);
                double fora = ForaDoCirculo(pa, pb, pc, d);
                maior = Math.Max(maior, -fora);
                Assert.True(fora > -2e-3, $"aresta {v[k]}-{v[(k + 1) % 3]} nao e Delaunay ({fora:0.######} m)");
            }
        }

        V2 p0 = t.Ponto(0), p2 = t.Ponto(2);
        double caixa = (p2.X - p0.X) * (p2.Y - p0.Y);
        Assert.InRange(area / caixa, 1 - 1e-9, 1 + 1e-9);
    }

    /// <summary>Quanto o ponto fica fora (+) ou dentro (-) do circulo dos tres.</summary>
    private static double ForaDoCirculo(V2 a, V2 b, V2 c, V2 p)
    {
        V2 u = b - a, v = c - a;
        double d = 2.0 * V2.Cross(u, v);
        if (Math.Abs(d) < 0.05)
            return 0; // triangulo fino demais para medir com double
        V2 centro = a + (new V2((v.Y * V2.Dot(u, u)) - (u.Y * V2.Dot(v, v)), (u.X * V2.Dot(v, v)) - (v.X * V2.Dot(u, u))) / d);
        double r = V2.Dist(centro, a);
        return r > 1e4 ? 0 : V2.Dist(centro, p) - r;
    }

    /// <summary>Comprimento marcado com a linha (a soma dos pedacos tem de dar o trecho inteiro).</summary>
    private static double Marcado(Triangulacao t, int linha)
    {
        double total = 0;
        for (int i = 0; i < t.Triangulos; i++)
        {
            (int a, int b, int c) = t.Triangulo(i);
            int[] v = { a, b, c };
            for (int k = 0; k < 3; k++)
            {
                int u = v[k], w = v[(k + 1) % 3];
                if (u < w && t.Linhas(i, k).Any(l => l.Linha == linha))
                    total += V2.Dist(t.Ponto(u), t.Ponto(w));
            }
        }

        return total;
    }

    [Theory]
    [InlineData(1, 400, 60)]
    [InlineData(2, 60, 200)]
    [InlineData(3, 3000, 300)]
    [InlineData(4, 0, 120)]
    public void Pontos_e_linhas_ao_acaso(int semente, int pontos, int linhas)
    {
        Random rnd = new(semente);
        Box2 dados = new(612000, 8278000, 612500, 8278400); // coordenadas UTM
        V2 P() => new(dados.MinX + (rnd.NextDouble() * 500), dados.MinY + (rnd.NextDouble() * 400));
        Triangulacao t = new(dados);
        for (int i = 0; i < pontos; i++)
            t.Vertice(P());
        List<(int A, int B)> trechos = new();
        for (int i = 0; i < linhas; i++)
        {
            V2 a = P();
            V2 b = a + (V2.FromAngle(rnd.NextDouble() * 6.3) * (1 + (rnd.NextDouble() * 120)));
            b = new V2(Math.Clamp(b.X, dados.MinX, dados.MaxX), Math.Clamp(b.Y, dados.MinY, dados.MaxY));
            trechos.Add((t.Vertice(a), t.Vertice(b)));
        }

        t.Inserir();
        Conferir(t, dados);
        for (int i = 0; i < trechos.Count; i++)
            t.Linha(trechos[i].A, trechos[i].B, i);
        Assert.Equal(0, t.Falhas);
        Conferir(t, dados);
        for (int i = 0; i < trechos.Count; i++)
            Assert.InRange(Marcado(t, i) - V2.Dist(t.Ponto(trechos[i].A), t.Ponto(trechos[i].B)), -1e-3, 0.02);
    }

    /// <summary>Grade regular (tudo alinhado e quatro pontos por circulo) com linhas em cima dos pontos e das diagonais.</summary>
    [Fact]
    public void Grade_alinhada_com_linhas_por_cima()
    {
        Box2 dados = new(0, 0, 60, 60);
        Triangulacao t = new(dados);
        int[,] v = new int[13, 13];
        for (int i = 0; i <= 12; i++)
            for (int j = 0; j <= 12; j++)
                v[i, j] = t.Vertice(new V2(i * 5, j * 5));
        t.Inserir();
        t.Linha(v[0, 6], v[12, 6], 1);   // passa por todos os pontos do meio
        t.Linha(v[0, 0], v[12, 12], 2);  // diagonal
        t.Linha(v[0, 12], v[12, 0], 3);  // outra diagonal: cruza num vertice
        t.Linha(v[0, 1], v[12, 4], 4);   // corta as outras fora dos vertices
        t.Linha(v[12, 6], v[0, 6], 5);   // por cima da primeira, ao contrario
        Assert.Equal(0, t.Falhas);
        Conferir(t, dados);
        Assert.Equal(60, Marcado(t, 1), 3);
        Assert.Equal(60, Marcado(t, 5), 3);
        Assert.Equal(60 * Math.Sqrt(2), Marcado(t, 2), 3);
        Assert.Equal(60 * Math.Sqrt(2), Marcado(t, 3), 3);

        // Lado: a linha 1 vai para leste e a 5 para oeste; acima dela e a esquerda da 1 e a direita da 5.
        int acima = t.Localizar(new V2(31, 30.5));
        for (int k = 0; k < 3; k++)
        {
            foreach ((int linha, bool esquerda) in t.Linhas(acima, k))
            {
                if (linha is 1 or 5)
                    Assert.Equal(linha == 1, esquerda);
            }
        }
    }

    [Fact]
    public void Cruzamento_avisa_para_a_elevacao_e_pontos_novos_respeitam_as_linhas()
    {
        Box2 dados = new(0, 0, 20, 20);
        Triangulacao t = new(dados);
        int a = t.Vertice(new V2(0, 0)), b = t.Vertice(new V2(20, 20)), c = t.Vertice(new V2(0, 20)), d = t.Vertice(new V2(20, 0));
        t.Inserir();
        Dictionary<int, double> z = new() { [a] = 0, [b] = 2, [c] = 5, [d] = 5 };
        List<int> novos = new();
        t.Cruzou = (v, u, w, p, q) =>
        {
            novos.Add(v);
            double f = V2.Dist(t.Ponto(u), t.Ponto(v)) / V2.Dist(t.Ponto(u), t.Ponto(w));
            z[v] = z[u] + ((z[w] - z[u]) * f);
        };
        t.Linha(a, b, 0);
        t.Linha(c, d, 1);
        int x = Assert.Single(novos);
        Assert.Equal(1.0, z[x], 6);
        Assert.Equal(x, t.Vertice(new V2(10.0004, 10)));

        // Ponto novo em cima de uma linha: ela continua inteira, em dois pedacos.
        int e = t.Vertice(new V2(5, 5));
        t.Vertice(new V2(3, 11));
        t.Inserir();
        Assert.Equal(20 * Math.Sqrt(2), Marcado(t, 0), 6);
        Conferir(t, dados);
        int onde = t.Localizar(new V2(5, 5.0001));
        (int i, int j, int k) = t.Triangulo(onde);
        Assert.Contains(e, new[] { i, j, k });
        (double wa, double wb, double wc) = t.Baricentro(onde, new V2(5, 5.0001));
        Assert.Equal(1.0, wa + wb + wc, 9);
    }

    [Fact]
    public void Linhas_quase_encostadas_nao_travam()
    {
        // Feixe de retas quase paralelas e quase no mesmo ponto (bicos de ilha, curvas emendadas).
        Box2 dados = new(0, 0, 100, 10);
        Triangulacao t = new(dados);
        List<(int, int)> trechos = new();
        for (int i = 0; i < 40; i++)
            trechos.Add((t.Vertice(new V2(0, 5 + (i * 0.0013))), t.Vertice(new V2(100, 5.05 - (i * 0.0017)))));
        for (int i = 0; i < 30; i++)
            trechos.Add((t.Vertice(new V2(i * 0.002, 0)), t.Vertice(new V2(100 - (i * 3), 10))));
        t.Inserir();
        for (int i = 0; i < trechos.Count; i++)
            t.Linha(trechos[i].Item1, trechos[i].Item2, i);
        _out.WriteLine($"{t.Vertices} vertices, {t.Triangulos} triangulos, {t.Falhas} falhas");
        Assert.Equal(0, t.Falhas);
        Conferir(t, dados);
    }
}
