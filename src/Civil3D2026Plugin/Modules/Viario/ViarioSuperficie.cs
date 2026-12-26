using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Surface da rede (C# puro, sem AutoCAD): a malha 3D do jeito que uma TIN aceita.
//
// Uma TIN nao tem face vertical: o topo do meio-fio (e do canteiro) recua 1 cm da
// face, e a face vira uma faixa bem inclinada entre as duas linhas.
//
// Contornos do jeito que o Civil os usa (medido nele): por fora, some todo
// triangulo que o contorno corta, e por isso ele passa 5 mm fora da via; em volta
// de uma quadra, so some o que fica inteiro dentro dele, e por isso ele entra
// 1 mm na via.
// =============================================================================

/// <summary>Borda da via: por fora (furo = falso) ou em volta de uma quadra.</summary>
internal sealed record ContornoDaRede(bool Furo, IReadOnlyList<V2> Pontos, double Area);

/// <summary>Resumo curto de uma lista de numeros (FNV-1a de 64 bits), que nao muda de uma sessao para outra.</summary>
internal sealed class Impressao
{
    private ulong _soma = 14695981039346656037UL;

    public Impressao Junta(long valor)
    {
        for (int i = 0; i < 8; i++)
            _soma = (_soma ^ ((ulong)(valor >> (8 * i)) & 0xFF)) * 1099511628211UL;
        return this;
    }

    /// <summary>Medida em metros, em decimos de milimetro.</summary>
    public Impressao Junta(double metros) => Junta((long)Math.Round(metros * 1e4));

    public override string ToString() => _soma.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
}

internal sealed class SuperficieDaRede
{
    /// <summary>Quanto o topo do meio-fio recua da face (m).</summary>
    public const double Recuo = 0.01;

    /// <summary>Quanto o contorno de fora passa da via (m).</summary>
    public const double Folga = 0.005;

    /// <summary>Quanto o contorno de uma quadra entra na via (m).</summary>
    public const double FolgaDoFuro = 0.001;

    /// <summary>Furo menor que isto e tapado (m2).</summary>
    private const double FuroMinimo = 0.05;

    private readonly ViarioMalha _malha;
    private readonly Triangulacao _t;

    /// <summary>Ponto de cada canto (3 por triangulo da malha), ou -1 fora da via.</summary>
    private readonly int[] _canto;

    /// <summary>Topos recuados: vertice da malha, ponto de baixo, deslocamento e quanto dele vale.</summary>
    private readonly Dictionary<int, (int V, int Baixo, V2 Desvio, double Parte)> _topos = new();

    public List<(V2 P, double Z)> Pontos { get; } = new();

    public List<(int A, int B, int C)> Triangulos { get; } = new();

    /// <summary>Arestas que a Surface tem de respeitar (linhas da rede, topo e pe do meio-fio, bordas e diagonais).</summary>
    public List<(int A, int B)> Breaklines { get; } = new();

    /// <summary>Do maior para o menor: o de dentro vem sempre depois do que o cerca.</summary>
    public List<ContornoDaRede> Contornos { get; } = new();

    /// <summary>Area da via em planta (m2).</summary>
    public double Area { get; private set; }

    /// <summary>Pontos em que o meio-fio some, por falta de largura para recuar o topo.</summary>
    public int Colados { get; private set; }

    /// <summary>Furos pequenos demais, tapados.</summary>
    public int Tapados { get; private set; }

    /// <summary>Arestas com mais de um triangulo do mesmo lado (diagnostico: tem de ser zero).</summary>
    public int Falhas { get; private set; }

    public static SuperficieDaRede De(ViarioMalha malha)
    {
        SuperficieDaRede s = new(malha);
        s.Cantos();
        s.Encolher();
        s.Lancar();
        Dictionary<(int, int), int> lados = s.Lados();
        s.Diagonais(lados);
        s.Contornar(lados);
        return s;
    }

    private SuperficieDaRede(ViarioMalha malha)
    {
        _malha = malha;
        _t = malha.Triangulos;
        _canto = new int[3 * _t.Triangulos];
        Array.Fill(_canto, -1);
    }

    /// <summary>
    /// Impressao digital do que vai para a Surface (pontos, breaklines e contornos, em decimos de milimetro): igual
    /// quando nada mudou, tambem em outra sessao.
    /// </summary>
    public string Marca()
    {
        Impressao m = new();
        foreach ((V2 p, double z) in Pontos)
            m.Junta(p.X).Junta(p.Y).Junta(z);
        foreach ((int a, int b) in Breaklines)
            m.Junta(a).Junta(b);
        foreach (ContornoDaRede c in Contornos)
        {
            m.Junta(c.Furo ? 1L : 0L).Junta((long)c.Pontos.Count);
            foreach (V2 p in c.Pontos)
                m.Junta(p.X).Junta(p.Y);
        }

        return m.ToString();
    }

    private bool DaVia(int t) => t >= 0 && ViarioMalha.DaVia(_malha.Materiais[t]);

    private bool NoAlto(int t) => t >= 0 && ViarioMalha.DaVia(_malha.Materiais[t]) && ViarioMalha.NoAlto(_malha.Materiais[t]);

    private bool Embaixo(int t) => t >= 0 && ViarioMalha.DaVia(_malha.Materiais[t]) && !ViarioMalha.NoAlto(_malha.Materiais[t]);

    private int VerticeDe(int t, int k)
    {
        (int a, int b, int c) = _t.Triangulo(t);
        return k == 0 ? a : k == 1 ? b : c;
    }

    /// <summary>Canto do vertice no triangulo.</summary>
    private int CantoDe(int t, int v)
    {
        (int a, int b, _) = _t.Triangulo(t);
        return a == v ? 0 : b == v ? 1 : 2;
    }

    private int Ponto(V2 p, double z)
    {
        Pontos.Add((p, z));
        return Pontos.Count - 1;
    }

    // ------------------------------------------------------------------
    // Pontos: um por vertice embaixo e um por leque de triangulos em cima
    // ------------------------------------------------------------------

    private void Cantos()
    {
        int n = _t.Triangulos;
        int[] baixo = new int[_t.Vertices], alto = new int[_t.Vertices];
        Array.Fill(baixo, -1);
        Array.Fill(alto, -1);
        for (int t = 0; t < n; t++)
        {
            if (!Embaixo(t))
                continue;
            for (int k = 0; k < 3; k++)
            {
                int v = VerticeDe(t, k);
                if (baixo[v] < 0)
                    baixo[v] = Ponto(_t.Ponto(v), _malha.Baixo(v));
                _canto[(3 * t) + k] = baixo[v];
            }
        }

        List<int> leque = new();
        for (int t = 0; t < n; t++)
        {
            if (!NoAlto(t))
                continue;
            for (int k = 0; k < 3; k++)
            {
                if (_canto[(3 * t) + k] >= 0)
                    continue;
                int v = VerticeDe(t, k);
                (bool inteiro, bool daDireita, bool daEsquerda) = Leque(t, v, leque);
                int ponto;
                if (baixo[v] < 0)
                {
                    // Sem pista em volta: um ponto so, no topo.
                    if (alto[v] < 0)
                        alto[v] = Ponto(_t.Ponto(v), _malha.Alto(v));
                    ponto = alto[v];
                }
                else if (inteiro || _malha.Alto(v) - _malha.Baixo(v) < 1e-3)
                {
                    ponto = baixo[v];
                }
                else
                {
                    ponto = Ponto(_t.Ponto(v), _malha.Alto(v));
                    _topos[ponto] = (v, baixo[v], Desvio(leque, v, daDireita, daEsquerda), 1.0);
                }

                foreach (int x in leque)
                    _canto[(3 * x) + CantoDe(x, v)] = ponto;
            }
        }
    }

    /// <summary>
    /// Triangulos do alto em volta do vertice, ligados entre si, no sentido anti-horario; se dao a volta toda e se do
    /// outro lado da primeira e da ultima aresta ha pista (senao, e fora da via).
    /// </summary>
    private (bool Inteiro, bool PistaNoComeco, bool PistaNoFim) Leque(int t, int v, List<int> leque)
    {
        leque.Clear();
        int primeiro = t;
        while (true)
        {
            int antes = _t.Vizinho(primeiro, CantoDe(primeiro, v));
            if (!NoAlto(antes))
                break;
            primeiro = antes;
            if (primeiro == t)
                break;
        }

        int atual = primeiro;
        while (true)
        {
            leque.Add(atual);
            int depois = _t.Vizinho(atual, (CantoDe(atual, v) + 2) % 3);
            if (!NoAlto(depois))
                return (false, Embaixo(_t.Vizinho(primeiro, CantoDe(primeiro, v))), Embaixo(depois));
            if (depois == primeiro)
                return (true, false, false);
            atual = depois;
        }
    }

    /// <summary>Para onde vai o topo: paralelo as faces do meio-fio que chegam no vertice, ou ao longo da borda da via.</summary>
    private V2 Desvio(List<int> leque, int v, bool pistaNoComeco, bool pistaNoFim)
    {
        V2 p = _t.Ponto(v);
        int primeiro = leque[0], ultimo = leque[^1];
        V2 d1 = (_t.Ponto(VerticeDe(primeiro, (CantoDe(primeiro, v) + 1) % 3)) - p).Unit();
        V2 d2 = (_t.Ponto(VerticeDe(ultimo, (CantoDe(ultimo, v) + 2) % 3)) - p).Unit();
        double abertura = 0;
        foreach (int t in leque)
        {
            int k = CantoDe(t, v);
            V2 a = _t.Ponto(VerticeDe(t, (k + 1) % 3)) - p, b = _t.Ponto(VerticeDe(t, (k + 2) % 3)) - p;
            abertura += Math.Atan2(V2.Cross(a, b), V2.Dot(a, b));
        }

        if (pistaNoComeco != pistaNoFim && abertura > 0.35 && abertura < Math.PI - 0.35)
            return (pistaNoComeco ? d2 : d1) * (Recuo / Math.Sin(abertura));

        double meia = abertura / 2.0, c = Math.Cos(meia), s = Math.Sin(meia);
        V2 meio = new((d1.X * c) - (d1.Y * s), (d1.X * s) + (d1.Y * c));
        return meio * Math.Min(Recuo / Math.Max(Math.Abs(s), 1e-6), 3.0 * Recuo);
    }

    /// <summary>
    /// Onde a faixa de cima e mais estreita que o recuo (a calcada que afina ate sumir), o topo recua menos; sem espaco
    /// nenhum, volta para o ponto de baixo.
    /// </summary>
    private void Encolher()
    {
        V2 Em(int ponto, int v) => _topos.TryGetValue(ponto, out (int V, int Baixo, V2 Desvio, double Parte) x) ? _t.Ponto(x.V) + (x.Desvio * x.Parte) : _t.Ponto(v);

        List<int> com = new();
        for (int t = 0; t < _t.Triangulos; t++)
        {
            if (NoAlto(t) && (_topos.ContainsKey(_canto[3 * t]) || _topos.ContainsKey(_canto[(3 * t) + 1]) || _topos.ContainsKey(_canto[(3 * t) + 2])))
                com.Add(t);
        }

        for (bool mudou = true; mudou;)
        {
            mudou = false;
            foreach (int t in com)
            {
                (int a, int b, int c) = _t.Triangulo(t);
                V2 pa = Em(_canto[3 * t], a), pb = Em(_canto[(3 * t) + 1], b), pc = Em(_canto[(3 * t) + 2], c);
                double antes = V2.Cross(_t.Ponto(b) - _t.Ponto(a), _t.Ponto(c) - _t.Ponto(a));
                if (V2.Cross(pb - pa, pc - pa) >= 0.25 * antes)
                    continue;
                for (int k = 0; k < 3; k++)
                {
                    int ponto = _canto[(3 * t) + k];
                    if (!_topos.TryGetValue(ponto, out (int V, int Baixo, V2 Desvio, double Parte) x) || x.Parte <= 0)
                        continue;
                    x.Parte = x.Parte > 0.3 ? x.Parte / 2.0 : 0.0;
                    _topos[ponto] = x;
                    mudou = true;
                }
            }
        }

        foreach (int ponto in _topos.Keys.ToList())
        {
            (int v, _, V2 desvio, double parte) = _topos[ponto];
            Pontos[ponto] = (_t.Ponto(v) + (desvio * parte), Pontos[ponto].Z);
            if (parte <= 0)
                Colados++;
        }

        for (int i = 0; i < _canto.Length; i++)
        {
            if (_canto[i] >= 0 && _topos.TryGetValue(_canto[i], out (int V, int Baixo, V2 Desvio, double Parte) x) && x.Parte <= 0)
                _canto[i] = x.Baixo;
        }
    }

    // ------------------------------------------------------------------
    // Triangulos e breaklines
    // ------------------------------------------------------------------

    private void Lancar()
    {
        HashSet<(int, int)> feitas = new();
        void Breakline(int a, int b)
        {
            if (a != b && feitas.Add(a < b ? (a, b) : (b, a)))
                Breaklines.Add((a, b));
        }

        void Triangulo(int a, int b, int c)
        {
            if (a == b || b == c || c == a)
                return;
            Triangulos.Add((a, b, c));
            Area += V2.Cross(Pontos[b].P - Pontos[a].P, Pontos[c].P - Pontos[a].P) / 2.0;
        }

        for (int t = 0; t < _t.Triangulos; t++)
        {
            if (!DaVia(t))
                continue;
            Triangulo(_canto[3 * t], _canto[(3 * t) + 1], _canto[(3 * t) + 2]);
            for (int k = 0; k < 3; k++)
            {
                int a = _canto[(3 * t) + k], b = _canto[(3 * t) + ((k + 1) % 3)], o = _t.Vizinho(t, k);
                if (_t.Marcada(t, k) || !DaVia(o) || NoAlto(o) != NoAlto(t))
                    Breakline(a, b);
                if (!Embaixo(t) || !NoAlto(o))
                    continue;

                // Face do meio-fio: a pista a esquerda de a-b, o topo do outro lado.
                int topoA = _canto[(3 * o) + CantoDe(o, VerticeDe(t, k))], topoB = _canto[(3 * o) + CantoDe(o, VerticeDe(t, (k + 1) % 3))];
                Triangulo(b, a, topoA);
                Triangulo(b, topoA, topoB);
            }
        }

        // Pontos que sobraram dos topos colados saem da lista.
        int[] novo = new int[Pontos.Count];
        Array.Fill(novo, -1);
        List<(V2, double)> usados = new(Pontos.Count);
        int Novo(int p)
        {
            if (novo[p] < 0)
            {
                novo[p] = usados.Count;
                usados.Add(Pontos[p]);
            }

            return novo[p];
        }

        for (int i = 0; i < Triangulos.Count; i++)
            Triangulos[i] = (Novo(Triangulos[i].A), Novo(Triangulos[i].B), Novo(Triangulos[i].C));
        for (int i = 0; i < Breaklines.Count; i++)
            Breaklines[i] = (Novo(Breaklines[i].A), Novo(Breaklines[i].B));
        Pontos.Clear();
        Pontos.AddRange(usados);
    }

    /// <summary>Cada lado de triangulo, no sentido dele, com o canto oposto.</summary>
    private Dictionary<(int, int), int> Lados()
    {
        Dictionary<(int, int), int> lados = new(3 * Triangulos.Count);
        for (int t = 0; t < Triangulos.Count; t++)
        {
            (int a, int b, int c) = Triangulos[t];
            if (!lados.TryAdd((a, b), c) | !lados.TryAdd((b, c), a) | !lados.TryAdd((c, a), b))
                Falhas++;
        }

        return lados;
    }

    /// <summary>
    /// Quatro pontos num circulo so (dois cortes seguidos da via) aceitam as duas diagonais, e o Civil pode escolher a
    /// outra. Onde isso muda a elevacao, a diagonal da malha vira breakline.
    /// </summary>
    private void Diagonais(Dictionary<(int, int), int> lados)
    {
        HashSet<(int, int)> linhas = new(Breaklines);
        foreach ((int A, int B, int C) t in Triangulos)
        {
            foreach ((int a, int b, int c) in new[] { t, (t.B, t.C, t.A), (t.C, t.A, t.B) })
            {
                if (a > b || !lados.TryGetValue((b, a), out int d) || linhas.Contains((a, b)) || linhas.Contains((b, a)))
                    continue;

                // So a diagonal obrigatoria (angulos opostos somando menos de 180 graus, com folga) sai igual em qualquer TIN.
                V2 pa = Pontos[a].P, pb = Pontos[b].P, pc = Pontos[c].P, pd = Pontos[d].P;
                if (Angulo(pc, pa, pb) + Angulo(pd, pa, pb) < Math.PI - 0.01)
                    continue;

                // Onde as duas diagonais se cruzam, a diferenca de elevacao entre elas.
                V2 ab = pb - pa, cd = pd - pc;
                double cruz = V2.Cross(ab, cd), u = V2.Cross(pc - pa, cd) / cruz, v = V2.Cross(pc - pa, ab) / cruz;
                if (u > 0 && u < 1 && Math.Abs(Pontos[a].Z + ((Pontos[b].Z - Pontos[a].Z) * u) - Pontos[c].Z - ((Pontos[d].Z - Pontos[c].Z) * v)) > 0.0005)
                    Breaklines.Add((a, b));
            }
        }
    }

    private static double Angulo(V2 em, V2 a, V2 b) => Math.Abs(Math.Atan2(V2.Cross(a - em, b - em), V2.Dot(a - em, b - em)));

    // ------------------------------------------------------------------
    // Contornos
    // ------------------------------------------------------------------

    private void Contornar(Dictionary<(int, int), int> lados)
    {
        HashSet<(int, int)> feitas = new();
        foreach ((int a, int b) in lados.Keys)
        {
            if (lados.ContainsKey((b, a)) || feitas.Contains((a, b)))
                continue;
            List<V2> volta = new();
            (int A, int B) lado = (a, b);
            while (feitas.Add(lado))
            {
                volta.Add(Pontos[lado.A].P);

                // Proxima borda: gira em torno da ponta por dentro da via.
                (int u, int w) = lado;
                int proximo = lados[(u, w)];
                for (int i = 0; i < 1000 && lados.TryGetValue((proximo, w), out int outro); i++)
                    proximo = outro;
                lado = (w, proximo);
                if (!lados.ContainsKey(lado) || lados.ContainsKey((lado.B, lado.A)))
                {
                    Falhas++;
                    break;
                }
            }

            Contorno(volta);
        }

        Contornos.Sort((x, y) => y.Area.CompareTo(x.Area));
    }

    private void Contorno(List<V2> volta)
    {
        double area = AreaDe(volta);
        bool furo = area < 0;
        if (furo && -area < FuroMinimo)
        {
            Tapados++;
            return;
        }

        // A via fica a esquerda: por fora e a direita.
        double folga = furo ? -FolgaDoFuro : Folga;
        List<V2> limpa = SemRetas(volta), fora = new(limpa.Count);
        for (int i = 0; i < limpa.Count; i++)
        {
            V2 p = limpa[i], antes = (p - limpa[(i + limpa.Count - 1) % limpa.Count]).Unit(), depois = (limpa[(i + 1) % limpa.Count] - p).Unit();
            V2 normal = antes.Left + depois.Left;
            double giro = V2.Dot(normal, normal) / 2.0;
            fora.Add(giro < 1e-9 ? p : p - (normal.Unit() * folga * Math.Min(normal.Length / giro, 3.0)));
        }

        if (fora.Count < 3 || (AreaDe(fora) < 0) != furo)
        {
            Tapados++;
            return;
        }

        Contornos.Add(new ContornoDaRede(furo, fora, Math.Abs(area)));
    }

    private static double AreaDe(List<V2> p)
    {
        double area = 0;
        for (int i = 1; i + 1 < p.Count; i++)
            area += V2.Cross(p[i] - p[0], p[i + 1] - p[0]) / 2.0;
        return area;
    }

    /// <summary>Tira os pontos do meio das retas (0,5 mm).</summary>
    private static List<V2> SemRetas(List<V2> p)
    {
        int n = p.Count;
        if (n < 4)
            return p;

        // Comeca num canto de verdade: o ponto mais longe do primeiro.
        int inicio = 0;
        for (int i = 1; i < n; i++)
        {
            if (V2.Dist(p[i], p[0]) > V2.Dist(p[inicio], p[0]))
                inicio = i;
        }

        List<V2> r = new() { p[inicio] };
        int de = 0;
        for (int i = 2; i <= n; i++)
        {
            V2 a = p[(inicio + de) % n], b = p[(inicio + i) % n];
            Seg reta = Seg.Line(a, b);
            bool cabe = V2.Dist(a, b) > 1e-9;
            for (int j = de + 1; cabe && j < i; j++)
                cabe = reta.Closest(p[(inicio + j) % n]).Dist < 0.0005;
            if (cabe && i - de < 200)
                continue;
            de = i - 1;
            r.Add(p[(inicio + de) % n]);
        }

        return r;
    }
}
