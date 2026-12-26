using System;
using System.Collections.Generic;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Triangulacao de Delaunay com linhas obrigatorias (C# puro, sem AutoCAD): a
// mesma ideia da Surface do Civil com breaklines.
//
// Os pontos vao para uma grade inteira (0,01 mm num cruzamento, 0,1 mm numa rede de
// 13 km): os testes de lado e de circulo saem exatos e a triangulacao nunca se perde
// em pontos alinhados, que numa rede viaria sao quase todos.
//
// Uso: Vertice (solda pontos a menos de 1 mm) -> Inserir -> Linha. Depois disso,
// Localizar/Baricentro para ler elevacoes e novos Vertice/Inserir/Linha (ilhas).
// =============================================================================

internal sealed class Triangulacao
{
    /// <summary>Metade do tamanho maximo dos dados, em unidades da grade.</summary>
    private const double MeioDados = 1 << 26;

    /// <summary>Metade da caixa que envolve tudo (os testes cabem em 128 bits).</summary>
    private const long MeiaCaixa = 1L << 28;

    /// <summary>Vertices da caixa: os quatro primeiros.</summary>
    public const int DaCaixa = 4;

    private readonly double _ox, _oy, _unidade;
    private readonly double _solda;
    private readonly Dictionary<(long, long), List<int>> _celulas = new();

    // Vertices (grade inteira e posicao original).
    private readonly List<long> _x = new(), _y = new();
    private readonly List<V2> _p = new();
    private readonly List<int> _saida = new(); // uma meia aresta que sai do vertice (-1 = ainda fora)
    private readonly List<int> _pendentes = new();

    // Meias arestas: a i-esima sai de _v[i]; as tres de um triangulo sao 3t, 3t+1, 3t+2 (anti-horario).
    private int[] _v = new int[96];
    private int[] _g = new int[96]; // gemea do outro lado (-1 = borda da caixa)
    private int[] _m = new int[96]; // marca da linha (0 = nenhuma)
    private int _n;                 // meias arestas em uso
    private int _ultimo;

    private readonly Stack<int> _pilha = new();
    private readonly List<(int Linha, int Outra, double Dx, double Dy)> _marcas = new() { (0, 0, 0, 0) };

    /// <summary>
    /// Duas linhas se cruzaram fora de um vertice: (vertice novo, u, w, a, b) - u-w e a aresta que ja existia
    /// e a-b o trecho que esta entrando. Quem usa define a elevacao do vertice novo.
    /// </summary>
    public Action<int, int, int, int, int>? Cruzou { get; set; }

    /// <summary>Trechos de linha que nao puderam entrar (dados degenerados).</summary>
    public int Falhas { get; private set; }

    public Triangulacao(Box2 limites, double solda = 0.001)
    {
        _ox = (limites.MinX + limites.MaxX) / 2.0;
        _oy = (limites.MinY + limites.MaxY) / 2.0;
        double meio = Math.Max(Math.Max(limites.MaxX - limites.MinX, limites.MaxY - limites.MinY) / 2.0, 1.0);
        _unidade = Math.Max(1e-5, meio * 1.01 / MeioDados);
        _solda = Math.Max(solda / _unidade, 1.0);

        foreach ((long x, long y) in new[] { (-MeiaCaixa, -MeiaCaixa), (MeiaCaixa, -MeiaCaixa), (MeiaCaixa, MeiaCaixa), (-MeiaCaixa, MeiaCaixa) })
        {
            _x.Add(x);
            _y.Add(y);
            _p.Add(new V2(_ox + (x * _unidade), _oy + (y * _unidade)));
            _saida.Add(-1);
        }

        int a = Novo(0, 1, 2), b = Novo(0, 2, 3);
        Ligar(a + 2, b);
        _saida[0] = a;
        _saida[1] = a + 1;
        _saida[2] = a + 2;
        _saida[3] = b + 2;
    }

    public int Vertices => _p.Count;

    /// <summary>Quantos triangulos (inclui os da caixa).</summary>
    public int Triangulos => _n / 3;

    public V2 Ponto(int v) => _p[v];

    public (int A, int B, int C) Triangulo(int t) => (_v[3 * t], _v[(3 * t) + 1], _v[(3 * t) + 2]);

    /// <summary>Se o triangulo encosta na caixa (esta fora dos dados).</summary>
    public bool NaCaixa(int t) => _v[3 * t] < DaCaixa || _v[(3 * t) + 1] < DaCaixa || _v[(3 * t) + 2] < DaCaixa;

    /// <summary>Triangulo do outro lado da aresta k (que sai do vertice k), ou -1.</summary>
    public int Vizinho(int t, int k) => _g[(3 * t) + k] < 0 ? -1 : _g[(3 * t) + k] / 3;

    /// <summary>Se a aresta k do triangulo e de alguma linha.</summary>
    public bool Marcada(int t, int k) => _m[(3 * t) + k] != 0;

    /// <summary>
    /// Linhas que passam pela aresta k do triangulo: numero dado em Linha e se o triangulo esta a esquerda dela.
    /// </summary>
    public IEnumerable<(int Linha, bool AEsquerda)> Linhas(int t, int k)
    {
        int e = (3 * t) + k;
        int u = _v[e], w = _v[Prox(e)];
        double dx = _x[w] - _x[u], dy = _y[w] - _y[u];
        for (int m = _m[e]; m != 0; m = _marcas[m].Outra)
            yield return (_marcas[m].Linha, (dx * _marcas[m].Dx) + (dy * _marcas[m].Dy) > 0);
    }

    // ------------------------------------------------------------------
    // Vertices
    // ------------------------------------------------------------------

    /// <summary>Vertice neste ponto: o que ja existe a menos de 1 mm, ou um novo (que entra no proximo Inserir).</summary>
    public int Vertice(V2 p) => Vertice(p, out _);

    public int Vertice(V2 p, out bool novo)
    {
        long x = (long)Math.Round((p.X - _ox) / _unidade), y = (long)Math.Round((p.Y - _oy) / _unidade);
        int perto = Perto(x, y);
        novo = perto < 0;
        if (!novo)
            return perto;

        int id = Guardar(x, y, p);
        _pendentes.Add(id);
        return id;
    }

    /// <summary>Vertice mais proximo a ate 1 mm do ponto da grade, ou -1.</summary>
    private int Perto(long x, long y)
    {
        double lado = _solda * 2.0;
        long cx = (long)Math.Floor(x / lado), cy = (long)Math.Floor(y / lado);
        int perto = -1;
        double melhor = _solda * _solda;
        for (long i = cx - 1; i <= cx + 1; i++)
        {
            for (long j = cy - 1; j <= cy + 1; j++)
            {
                if (!_celulas.TryGetValue((i, j), out List<int>? lista))
                    continue;
                foreach (int v in lista)
                {
                    double dx = _x[v] - x, dy = _y[v] - y, d = (dx * dx) + (dy * dy);
                    if (d <= melhor)
                    {
                        melhor = d;
                        perto = v;
                    }
                }
            }
        }

        return perto;
    }

    private int Guardar(long x, long y, V2 p)
    {
        int id = _p.Count;
        _x.Add(x);
        _y.Add(y);
        _p.Add(p);
        _saida.Add(-1);
        double lado = _solda * 2.0;
        (long, long) celula = ((long)Math.Floor(x / lado), (long)Math.Floor(y / lado));
        if (!_celulas.TryGetValue(celula, out List<int>? aqui))
            _celulas[celula] = aqui = new List<int>(2);
        aqui.Add(id);
        return id;
    }

    /// <summary>Poe na triangulacao os vertices criados desde a ultima vez, em ordem espacial.</summary>
    public void Inserir()
    {
        if (_pendentes.Count > 200)
            Ordenar(_pendentes);
        foreach (int v in _pendentes)
            Inserir(v);
        _pendentes.Clear();
    }

    /// <summary>Faixas em zigue-zague: cada ponto fica perto do anterior e a busca do triangulo e curta.</summary>
    private void Ordenar(List<int> lista)
    {
        long minX = long.MaxValue, maxX = long.MinValue, minY = long.MaxValue, maxY = long.MinValue;
        foreach (int v in lista)
        {
            minX = Math.Min(minX, _x[v]);
            maxX = Math.Max(maxX, _x[v]);
            minY = Math.Min(minY, _y[v]);
            maxY = Math.Max(maxY, _y[v]);
        }

        double lado = Math.Max(Math.Sqrt((double)(maxX - minX + 1) * (maxY - minY + 1) / Math.Max(lista.Count / 4.0, 1.0)), 1.0);
        Dictionary<int, (long, long)> chave = new(lista.Count);
        foreach (int v in lista)
        {
            long faixa = (long)((_y[v] - minY) / lado);
            chave[v] = (faixa, faixa % 2 == 0 ? _x[v] : -_x[v]);
        }

        lista.Sort((a, b) => chave[a].CompareTo(chave[b]));
    }

    private void Inserir(int v)
    {
        if (_saida[v] >= 0)
            return;

        (int t, int aresta, int vertice) = Achar(_x[v], _y[v]);
        if (vertice >= 0)
        {
            // So com pontos a menos de uma unidade da grade: usa o que ja esta la.
            _saida[v] = _saida[vertice];
            return;
        }

        if (aresta >= 0)
            PartirAresta(aresta, v);
        else
            PartirTriangulo(t, v);
    }

    // ------------------------------------------------------------------
    // Testes exatos
    // ------------------------------------------------------------------

    /// <summary>Dobro da area de a-b-c, exata (positiva = anti-horario).</summary>
    private long Lado(int a, int b, int c) => Lado(_x[a], _y[a], _x[b], _y[b], _x[c], _y[c]);

    private static long Lado(long ax, long ay, long bx, long by, long cx, long cy) =>
        ((ax - cx) * (by - cy)) - ((ay - cy) * (bx - cx));

    /// <summary>Se d esta dentro do circulo de a-b-c (anti-horario).</summary>
    private bool NoCirculo(int a, int b, int c, int d)
    {
        double adx = _x[a] - _x[d], ady = _y[a] - _y[d];
        double bdx = _x[b] - _x[d], bdy = _y[b] - _y[d];
        double cdx = _x[c] - _x[d], cdy = _y[c] - _y[d];
        double bc = bdx * cdy, cb = cdx * bdy, ca = cdx * ady, ac = adx * cdy, ab = adx * bdy, ba = bdx * ady;
        double la = (adx * adx) + (ady * ady), lb = (bdx * bdx) + (bdy * bdy), lc = (cdx * cdx) + (cdy * cdy);
        double det = (la * (bc - cb)) + (lb * (ca - ac)) + (lc * (ab - ba));
        double total = (la * (Math.Abs(bc) + Math.Abs(cb))) + (lb * (Math.Abs(ca) + Math.Abs(ac))) + (lc * (Math.Abs(ab) + Math.Abs(ba)));
        if (Math.Abs(det) > 1.2e-15 * total)
            return det > 0;

        // Perto demais para o double: conta inteira de 128 bits.
        long ax = _x[a] - _x[d], ay = _y[a] - _y[d], bx = _x[b] - _x[d], by = _y[b] - _y[d], cx = _x[c] - _x[d], cy = _y[c] - _y[d];
        Int128 exato = ((Int128)((ax * ax) + (ay * ay)) * ((bx * cy) - (cx * by))) +
                       ((Int128)((bx * bx) + (by * by)) * ((cx * ay) - (ax * cy))) +
                       ((Int128)((cx * cx) + (cy * cy)) * ((ax * by) - (bx * ay)));
        return exato > 0;
    }

    // ------------------------------------------------------------------
    // Estrutura
    // ------------------------------------------------------------------

    private static int Prox(int e) => e % 3 == 2 ? e - 2 : e + 1;

    private static int Ant(int e) => e % 3 == 0 ? e + 2 : e - 1;

    private int Novo(int a, int b, int c)
    {
        if (_n + 3 > _v.Length)
        {
            int tamanho = _v.Length * 2;
            Array.Resize(ref _v, tamanho);
            Array.Resize(ref _g, tamanho);
            Array.Resize(ref _m, tamanho);
        }

        int e = _n;
        _v[e] = a;
        _v[e + 1] = b;
        _v[e + 2] = c;
        _g[e] = _g[e + 1] = _g[e + 2] = -1;
        _m[e] = _m[e + 1] = _m[e + 2] = 0;
        _n += 3;
        return e;
    }

    private void Ligar(int e, int o)
    {
        if (e >= 0)
            _g[e] = o;
        if (o >= 0)
            _g[o] = e;
    }

    /// <summary>Meia aresta com origem, gemea e marca.</summary>
    private void Por(int e, int origem, int gemea, int marca)
    {
        _v[e] = origem;
        _g[e] = gemea;
        _m[e] = marca;
        if (gemea >= 0)
            _g[gemea] = e;
        _saida[origem] = e;
    }

    private void PartirTriangulo(int t, int p)
    {
        int e = 3 * t;
        int a = _v[e], b = _v[e + 1], c = _v[e + 2];
        int gab = _g[e], gbc = _g[e + 1], gca = _g[e + 2];
        int mab = _m[e], mbc = _m[e + 1], mca = _m[e + 2];
        int f = Novo(b, c, p), h = Novo(c, a, p);

        // (a, b, p), (b, c, p), (c, a, p)
        Por(e, a, gab, mab);
        Por(e + 1, b, f + 2, 0);
        Por(e + 2, p, h + 1, 0);
        Por(f, b, gbc, mbc);
        Por(f + 1, c, h + 2, 0);
        Por(f + 2, p, e + 1, 0);
        Por(h, c, gca, mca);
        Por(h + 1, a, e + 2, 0);
        Por(h + 2, p, f + 1, 0);
        _ultimo = t;

        _pilha.Push(e);
        _pilha.Push(f);
        _pilha.Push(h);
        Legalizar(p);
    }

    /// <summary>Poe p sobre a aresta e (a-b): cada metade fica com as linhas dela.</summary>
    private void PartirAresta(int e, int p)
    {
        int o = _g[e];
        int en = Prox(e), ep = Ant(e), on = Prox(o), op = Ant(o);
        int a = _v[e], b = _v[en], c = _v[ep], d = _v[op];
        int gbc = _g[en], gca = _g[ep], gad = _g[on], gdb = _g[op];
        int mbc = _m[en], mca = _m[ep], mad = _m[on], mdb = _m[op], me = _m[e], mo = _m[o];
        int f = Novo(p, b, c), h = Novo(p, a, d);

        // (a, p, c) no lugar de (a, b, c); (p, b, c) novo; (b, p, d) no lugar de (b, a, d); (p, a, d) novo.
        Por(e, a, h, me);
        Por(en, p, f + 2, 0);
        Por(ep, c, gca, mca);
        Por(f, p, o, me);
        Por(f + 1, b, gbc, mbc);
        Por(f + 2, c, en, 0);
        Por(o, b, f, mo);
        Por(on, p, h + 2, 0);
        Por(op, d, gdb, mdb);
        Por(h, p, e, mo);
        Por(h + 1, a, gad, mad);
        Por(h + 2, d, on, 0);
        _ultimo = e / 3;

        _pilha.Push(ep);
        _pilha.Push(f + 1);
        _pilha.Push(op);
        _pilha.Push(h + 1);
        Legalizar(p);
    }

    /// <summary>Vira as arestas da pilha (opostas a p) ate o circulo de cada triangulo ficar vazio.</summary>
    private void Legalizar(int p)
    {
        while (_pilha.Count > 0)
        {
            int e = _pilha.Pop();
            int o = _g[e];
            if (o < 0 || _m[e] != 0)
                continue;

            int d = _v[Ant(o)];
            if (!NoCirculo(_v[e], _v[Prox(e)], _v[Ant(e)], d))
                continue;

            // p e o vertice oposto a e; depois de virar, as duas arestas de d continuam opostas a p.
            bool pEmA = _v[Ant(e)] == p;
            Virar(e);
            if (!pEmA)
                continue;
            _pilha.Push(e);
            _pilha.Push(o);
        }
    }

    /// <summary>
    /// Troca a diagonal do quadrilatero a-d-b-c: a aresta a-b (e) vira d-c. Depois: e = a-d, Prox(e) = d-c,
    /// Ant(e) = c-a; o = d-b, Prox(o) = b-c, Ant(o) = c-d.
    /// </summary>
    private void Virar(int e)
    {
        int o = _g[e];
        int en = Prox(e), ep = Ant(e), on = Prox(o), op = Ant(o);
        int a = _v[e], b = _v[en], c = _v[ep], d = _v[op];
        int gbc = _g[en], gca = _g[ep], gad = _g[on], gdb = _g[op];
        int mbc = _m[en], mca = _m[ep], mad = _m[on], mdb = _m[op];

        Por(e, a, gad, mad);
        Por(en, d, op, 0);
        Por(ep, c, gca, mca);
        Por(o, d, gdb, mdb);
        Por(on, b, gbc, mbc);
        Por(op, c, en, 0);
    }

    // ------------------------------------------------------------------
    // Busca
    // ------------------------------------------------------------------

    /// <summary>Triangulo do ponto; aresta ou vertice quando ele cai em cima de um.</summary>
    private (int T, int Aresta, int Vertice) Achar(long px, long py)
    {
        int t = _ultimo;
        int limite = (_n / 3 * 2) + 16;
        int gira = 0;
        while (limite-- > 0)
        {
            int e = 3 * t, sai = -1, zero = -1, zeros = 0;
            for (int k = 0; k < 3; k++)
            {
                int i = e + ((k + gira) % 3);
                int u = _v[i], w = _v[Prox(i)];
                long s = Lado(_x[u], _y[u], _x[w], _y[w], px, py);
                if (s < 0)
                {
                    sai = i;
                    break;
                }

                if (s == 0)
                {
                    zero = i;
                    zeros++;
                }
            }

            if (sai >= 0)
            {
                int o = _g[sai];
                if (o < 0)
                    break; // fora da caixa: nao acontece com dados dentro dos limites
                t = o / 3;
                gira = (gira + 1) % 3;
                continue;
            }

            _ultimo = t;
            if (zeros >= 2)
            {
                for (int k = 0; k < 3; k++)
                {
                    if (_x[_v[e + k]] == px && _y[_v[e + k]] == py)
                        return (t, -1, _v[e + k]);
                }
            }

            return (t, zero, -1);
        }

        return Varrer(px, py);
    }

    /// <summary>Busca em todos os triangulos (so se a caminhada nao chegar).</summary>
    private (int T, int Aresta, int Vertice) Varrer(long px, long py)
    {
        for (int t = 0; t < _n / 3; t++)
        {
            int e = 3 * t, zero = -1;
            bool dentro = true;
            for (int k = 0; k < 3 && dentro; k++)
            {
                int u = _v[e + k], w = _v[Prox(e + k)];
                if (_x[u] == px && _y[u] == py)
                    return (t, -1, u);
                long s = Lado(_x[u], _y[u], _x[w], _y[w], px, py);
                dentro = s >= 0;
                if (s == 0)
                    zero = e + k;
            }

            if (dentro)
            {
                _ultimo = t;
                return (t, zero, -1);
            }
        }

        return (0, -1, -1);
    }

    /// <summary>Triangulo que contem o ponto (pode ser um da caixa: ver NaCaixa).</summary>
    public int Localizar(V2 p)
    {
        long x = Math.Clamp((long)Math.Round((p.X - _ox) / _unidade), -MeiaCaixa + 1, MeiaCaixa - 1);
        long y = Math.Clamp((long)Math.Round((p.Y - _oy) / _unidade), -MeiaCaixa + 1, MeiaCaixa - 1);
        return Achar(x, y).T;
    }

    /// <summary>Pesos dos tres vertices do triangulo no ponto (somam 1).</summary>
    public (double A, double B, double C) Baricentro(int t, V2 p)
    {
        V2 a = _p[_v[3 * t]], b = _p[_v[(3 * t) + 1]], c = _p[_v[(3 * t) + 2]];
        double area = V2.Cross(b - a, c - a);
        if (Math.Abs(area) < 1e-14)
            return (1.0 / 3.0, 1.0 / 3.0, 1.0 / 3.0);
        double wa = V2.Cross(b - p, c - p) / area, wb = V2.Cross(c - p, a - p) / area;
        return (wa, wb, 1.0 - wa - wb);
    }

    /// <summary>Meia aresta u-w, ou -1.</summary>
    private int Aresta(int u, int w)
    {
        int inicio = _saida[u], e = inicio;
        if (inicio < 0)
            return -1;
        do
        {
            if (_v[Prox(e)] == w)
                return e;
            e = _g[Ant(e)];
        }
        while (e != inicio && e >= 0);

        if (e >= 0)
            return -1;

        // Vertice na borda da caixa: gira para o outro lado.
        e = inicio;
        while (_g[e] >= 0)
        {
            e = Prox(_g[e]);
            if (e == inicio)
                return -1;
            if (_v[Prox(e)] == w)
                return e;
            if (_v[Prox(Prox(e))] == w)
                return -1; // so existe como w-u na borda
        }

        return -1;
    }

    // ------------------------------------------------------------------
    // Linhas obrigatorias
    // ------------------------------------------------------------------

    /// <summary>Trecho de linha a colocar: falta de A ate B, dentro da reta Inicio-Fim; (Dx, Dy) = sentido da linha.</summary>
    private readonly record struct Trecho(int A, int B, int Linha, double Dx, double Dy, int Inicio, int Fim);

    private const int Falhou = -1, Refazer = -2;

    private readonly Stack<Trecho> _trechos = new();

    /// <summary>
    /// Obriga a triangulacao a passar pelo trecho a-b, marcado com o numero da linha (>= 0). Onde ele cruza
    /// outra linha nasce um vertice; onde passa a menos de 1 mm de um vertice, passa por ele.
    /// </summary>
    public void Linha(int a, int b, int linha)
    {
        if (a == b || _saida[a] < 0 || _saida[b] < 0)
            return;
        _trechos.Push(new Trecho(a, b, linha, _x[b] - _x[a], _y[b] - _y[a], a, b));
        int passos = 0;
        while (_trechos.Count > 0)
        {
            Trecho t = _trechos.Pop();
            int c = passos++ < 20000 ? Avancar(t) : Falhou;
            if (c == Falhou)
                Falhas++;
            else if (c != Refazer && c != t.B)
                _trechos.Push(t with { A = c });
        }
    }

    private void Marcar(int e, int linha, double dx, double dy)
    {
        for (int m = _m[e]; m != 0; m = _marcas[m].Outra)
        {
            if (_marcas[m].Linha == linha)
                return;
        }

        _marcas.Add((linha, _m[e], dx, dy));
        _m[e] = _marcas.Count - 1;
        if (_g[e] >= 0)
            _m[_g[e]] = _m[e];
    }

    /// <summary>Faz o primeiro pedaco do trecho virar aresta e devolve o vertice em que ele parou.</summary>
    private int Avancar(Trecho t)
    {
        int a = t.A, b = t.B;
        if (Aresta(a, b) is int pronta and >= 0)
            return Pronto(pronta, b);

        double abx = _x[b] - _x[a], aby = _y[b] - _y[a], ab2 = (abx * abx) + (aby * aby);
        double tolerancia = _solda * Tamanho(t.Inicio, t.Fim);

        // Vertice praticamente em cima da reta original (para o desvio nao se somar) e entre a e b.
        bool EmCima(int c, long lado)
        {
            if (lado != 0 && Math.Abs((double)Lado(t.Inicio, t.Fim, c)) > tolerancia)
                return false;
            double s = ((_x[c] - _x[a]) * abx) + ((_y[c] - _y[a]) * aby);
            return s > 0 && s < ab2;
        }

        // Triangulo em volta de a por onde a-b sai.
        int saindo = -1;
        int inicio = _saida[a], e = inicio;
        do
        {
            int u = _v[Prox(e)], w = _v[Ant(e)];
            long lu = Lado(a, b, u), lw = Lado(a, b, w);
            if (EmCima(u, lu))
                return Pronto(e, u);
            if (EmCima(w, lw))
                return Pronto(Ant(e), w);
            if (lu < 0 && lw > 0)
            {
                saindo = Prox(e);
                break;
            }

            e = _g[Ant(e)];
        }
        while (e >= 0 && e != inicio);
        if (saindo < 0)
            return Falhou;

        // Caminha ate b, juntando as arestas que a-b corta.
        List<(int U, int W)> corta = new();
        int fim = -1;
        int limite = _n;
        while (limite-- > 0)
        {
            int u = _v[saindo], w = _v[Prox(saindo)]; // u a direita, w a esquerda de a-b
            if (_m[saindo] != 0)
                return Cruzar(t, saindo);
            corta.Add((u, w));
            int o = _g[saindo];
            if (o < 0)
                return Falhou;
            int c = _v[Ant(o)];
            long lc = Lado(a, b, c);
            if (c == b || EmCima(c, lc))
            {
                fim = c;
                break;
            }

            // o vai de w para u: segue pela aresta em que c fica do lado oposto.
            saindo = lc > 0 ? Prox(o) : Ant(o);
        }

        return fim >= 0 && Abrir(a, fim, corta) && Aresta(a, fim) is int nova and >= 0 ? Pronto(nova, fim) : Falhou;

        int Pronto(int aresta, int c)
        {
            Marcar(aresta, t.Linha, t.Dx, t.Dy);
            return c;
        }
    }

    private double Tamanho(int a, int b)
    {
        double dx = _x[b] - _x[a], dy = _y[b] - _y[a];
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// O trecho encontra a aresta e, de outra linha: nasce um vertice no cruzamento (ou vale o que ja existe
    /// a menos de 1 mm) e as duas linhas passam por ele.
    /// </summary>
    private int Cruzar(Trecho t, int e)
    {
        int a = t.A, b = t.B, u = _v[e], w = _v[Prox(e)], o = _g[e];
        if (o < 0)
            return Falhou;
        double la = Math.Abs((double)Lado(u, w, a)), lb = Math.Abs((double)Lado(u, w, b));
        double f = la / Math.Max(la + lb, 1.0);
        double x = _x[a] + ((_x[b] - _x[a]) * f), y = _y[a] + ((_y[b] - _y[a]) * f);
        long gx = (long)Math.Round(x), gy = (long)Math.Round(y);

        int perto = Perto(gx, gy);
        if (perto < 0)
        {
            int c = _v[Ant(e)], d = _v[Ant(o)];
            int novo = Guardar(gx, gy, new V2(_ox + (x * _unidade), _oy + (y * _unidade)));

            // Arredondado para a grade, o ponto costuma continuar dentro dos dois triangulos da aresta.
            if (Lado(w, c, novo) > 0 && Lado(c, u, novo) > 0 && Lado(u, d, novo) > 0 && Lado(d, w, novo) > 0)
            {
                PartirAresta(e, novo);
                Cruzou?.Invoke(novo, u, w, a, b);
                _trechos.Push(t);
                _trechos.Push(t with { B = novo });
                return Refazer;
            }

            Inserir(novo);
            Cruzou?.Invoke(novo, u, w, a, b);
            perto = novo;
        }

        if (perto == u || perto == w)
        {
            // A outra linha ja passa por ali.
            _trechos.Push(t with { A = perto });
            _trechos.Push(t with { B = perto, Fim = perto, Inicio = a });
            return a == perto ? Falhou : Refazer;
        }

        // A aresta da outra linha sai e volta em dois pedacos, passando pelo vertice.
        int aresta = Aresta(u, w);
        if (aresta >= 0)
        {
            int marca = _m[aresta];
            _m[aresta] = 0;
            if (_g[aresta] >= 0)
                _m[_g[aresta]] = 0;
            for (int m = marca; m != 0; m = _marcas[m].Outra)
            {
                (int linha, _, double dx, double dy) = _marcas[m];
                _trechos.Push(new Trecho(u, perto, linha, dx, dy, u, perto));
                _trechos.Push(new Trecho(perto, w, linha, dx, dy, perto, w));
            }
        }

        _trechos.Push(t);
        return Refazer;
    }

    /// <summary>Vira as arestas cortadas ate a-b existir e refaz o Delaunay em volta.</summary>
    private bool Abrir(int a, int b, List<(int U, int W)> corta)
    {
        Queue<(int U, int W)> fila = new(corta);
        List<(int U, int W)> novas = new();
        long limite = 200L + ((long)corta.Count * corta.Count * 4);
        while (fila.Count > 0)
        {
            if (limite-- < 0)
                return false;
            (int u, int w) = fila.Dequeue();
            int e = Aresta(u, w);
            if (e < 0)
                return false;
            int o = _g[e];
            int c = _v[Ant(e)], d = _v[Ant(o)];

            // So vira quadrilatero convexo.
            long lu = Lado(c, d, u), lw = Lado(c, d, w);
            if (lu == 0 || lw == 0 || (lu > 0) == (lw > 0))
            {
                fila.Enqueue((u, w));
                continue;
            }

            Virar(e);
            bool naPonta = c == a || c == b || d == a || d == b;
            if (!naPonta && (Lado(a, b, c) > 0) != (Lado(a, b, d) > 0))
                fila.Enqueue((c, d));
            else
                novas.Add((c, d));
        }

        // Delaunay de novo nas arestas novas (menos a propria linha).
        bool mudou = true;
        int passadas = 0;
        while (mudou && passadas++ < 50)
        {
            mudou = false;
            for (int i = 0; i < novas.Count; i++)
            {
                (int u, int w) = novas[i];
                if ((u == a && w == b) || (u == b && w == a))
                    continue;
                int e = Aresta(u, w);
                if (e < 0 || _m[e] != 0 || _g[e] < 0)
                    continue;
                int c = _v[Ant(e)], d = _v[Ant(_g[e])];
                if (!NoCirculo(u, w, c, d))
                    continue;
                Virar(e);
                novas[i] = (c, d);
                mudou = true;
            }
        }

        return true;
    }
}
