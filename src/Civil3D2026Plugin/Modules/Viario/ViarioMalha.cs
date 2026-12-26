using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Malha 3D da rede viaria (C# puro, sem AutoCAD): as linhas do motor com as
// elevacoes do relevo, trianguladas como uma Surface com breaklines.
//
// Cada vertice tem duas elevacoes: embaixo (pista e sarjeta) e em cima
// (meio-fio, calcada, canteiro, ilha). A face do meio-fio e o degrau entre elas.
//
// O material de cada triangulo vem das linhas em volta: cada uma sabe o que tem
// do lado da pista e do lado da quadra.
// =============================================================================

internal enum MaterialMalha
{
    Asfalto = 0,
    Sarjeta = 1,
    MeioFio = 2,
    Calcada = 3,

    /// <summary>Fora da via, cercado por ela.</summary>
    Quadra = 4,

    /// <summary>Fora de tudo.</summary>
    Fora = 5,
    Canteiro = 6,
    Ilha = 7
}

internal enum TipoLinhaMalha
{
    /// <summary>Eixo (coroamento da pista).</summary>
    Eixo,

    /// <summary>Bordo da principal atravessando a boca da outra via.</summary>
    Boca,
    Pista,
    Face,
    Costas,
    Alinhamento,
    Canteiro,
    Ilha,

    /// <summary>Fechamento nas pontas soltas (ou no corte da janela).</summary>
    Ponta
}

/// <summary>Linha 3D da malha: pontos com as duas elevacoes.</summary>
internal sealed record LinhaMalha(TipoLinhaMalha Tipo, IReadOnlyList<(V2 P, double Baixo, double Alto)> Pontos);

internal sealed class ViarioMalha
{
    /// <summary>O que uma linha diz dos dois lados dela (Dentro nulo = nao sabe). Sem barreira, nao separa nada.</summary>
    private readonly record struct Regra(bool Barreira, MaterialMalha? Dentro, MaterialMalha Fora, bool DentroAEsquerda);

    private readonly ViarioRelevo _relevo;
    private readonly ViarioResult _rede;
    private readonly RelevoOpcoes _op;
    private readonly Triangulacao _t;
    private readonly List<double> _baixo = new() { 0, 0, 0, 0 };
    private readonly List<double> _alto = new() { 0, 0, 0, 0 };
    private readonly List<Regra> _regras = new();
    private readonly List<(int A, int B, int Regra)> _trechos = new();
    private readonly Dictionary<string, double[]> _estacas = new();

    /// <summary>Tangencias das esquinas em cada lado de cada via.</summary>
    private readonly Dictionary<(string Eixo, int Lado), List<(EdgeLevel Level, double S, V2 P)>> _tangencias = new();

    /// <summary>
    /// Trechos (inicio e comprimento) em que uma faixa que a via nao tem ainda existe, trazida pela esquina: a calcada
    /// da outra via vai afinando ate sumir.
    /// </summary>
    private readonly Dictionary<(string Eixo, int Lado), List<(int Faixa, double S, double Comprimento)>> _finais = new();
    private readonly Dictionary<string, List<(double A, double B)>>? _janela;
    private readonly HashSet<int>? _nosDaJanela;

    /// <summary>Material de cada triangulo da triangulacao.</summary>
    public MaterialMalha[] Materiais { get; private set; } = Array.Empty<MaterialMalha>();

    public List<LinhaMalha> Linhas { get; } = new();

    /// <summary>Pontos em que duas linhas pediram elevacoes diferentes por mais de 1 cm (diagnostico).</summary>
    public int Desencontros { get; private set; }

    /// <summary>Regioes em que as linhas em volta se contradizem, com um ponto dentro (diagnostico: contorno aberto).</summary>
    public List<(V2 Ponto, double Area)> Abertas { get; } = new();

    public int Falhas => _t.Falhas;

    public ViarioRelevo Relevo => _relevo;

    public Triangulacao Triangulos => _t;

    /// <summary>Se a intersecao (indice do no) entrou na malha.</summary>
    public bool TemNo(int no) => _nosDaJanela is null || _nosDaJanela.Contains(no);

    public double Baixo(int v) => _baixo[v];

    public double Alto(int v) => _alto[v];

    /// <summary>Se o material fica em cima do meio-fio.</summary>
    public static bool NoAlto(MaterialMalha m) => m >= MaterialMalha.MeioFio;

    /// <summary>Se faz parte da via (e nao da quadra nem do lado de fora).</summary>
    public static bool DaVia(MaterialMalha m) => m is not (MaterialMalha.Fora or MaterialMalha.Quadra);

    /// <summary>
    /// Malha da rede toda, so do que passa pela janela (as vias sao cortadas nela, sem cortar intersecao) ou so dos eixos
    /// dados, com as intersecoes deles inteiras.
    /// </summary>
    public static ViarioMalha? Montar(ViarioRelevo relevo, Box2? janela = null, IReadOnlyCollection<string>? eixos = null)
    {
        if (relevo.Rede.Axes.Count == 0)
            return null;
        ViarioMalha m = new(relevo, janela, eixos);
        if (m._janela is { Count: 0 })
            return null;
        m.Lancar();
        m._t.Inserir();
        for (int i = 0; i < m._trechos.Count; i++)
            m._t.Linha(m._trechos[i].A, m._trechos[i].B, m._trechos[i].Regra);
        m.Ilhas();
        m.Classificar();
        return m;
    }

    private ViarioMalha(ViarioRelevo relevo, Box2? janela, IReadOnlyCollection<string>? eixos)
    {
        _relevo = relevo;
        _rede = relevo.Rede;
        _op = relevo.Opcoes;
        if (janela is not null || eixos is not null)
            (_janela, _nosDaJanela) = Recortar(janela, eixos);

        Box2 limites = Box2.Empty;
        foreach (AxisInput axis in _rede.Axes)
        {
            double folga = axis.Section.EdgeOffset(EdgeLevel.Alinhamento) + 30.0;
            if (_janela is null)
            {
                limites = limites.Union(axis.Path.Bounds().Inflate(folga));
            }
            else if (_janela.TryGetValue(axis.Key, out List<(double A, double B)>? partes))
            {
                foreach ((double a, double b) in partes)
                    limites = limites.Union(axis.Path.Sub(a, b).Bounds().Inflate(folga));
            }
        }

        _t = new Triangulacao(limites.IsEmpty ? new Box2(0, 0, 1, 1) : limites);
        _t.Cruzou = (v, u, w, a, b) =>
        {
            double f = V2.Dist(_t.Ponto(u), _t.Ponto(v)) / Math.Max(V2.Dist(_t.Ponto(u), _t.Ponto(w)), 1e-9);
            _baixo.Add(_baixo[u] + ((_baixo[w] - _baixo[u]) * f));
            _alto.Add(_alto[u] + ((_alto[w] - _alto[u]) * f));
        };
    }

    // ------------------------------------------------------------------
    // Janela
    // ------------------------------------------------------------------

    /// <summary>
    /// Trechos de eixo que passam pela janela, ou os eixos escolhidos inteiros. Uma intersecao entra inteira ou nao
    /// entra: a zona das esquinas dela puxa os outros eixos do no.
    /// </summary>
    private (Dictionary<string, List<(double A, double B)>>, HashSet<int>) Recortar(Box2? janela, IReadOnlyCollection<string>? escolhidos)
    {
        // So os nos por perto contam: a zona de um no nao passa de umas centenas de metros.
        HashSet<string>? so = escolhidos?.ToHashSet();
        Box2 perto = (janela ?? _rede.Axes.Where(a => so!.Contains(a.Key)).Aggregate(Box2.Empty, (b, a) => b.Union(a.Path.Bounds()))).Inflate(500.0);
        bool Longe(int no)
        {
            V2 p = _rede.Nodes[no].Point;
            return p.X < perto.MinX || p.X > perto.MaxX || p.Y < perto.MinY || p.Y > perto.MaxY;
        }

        // Zona de cada no em cada eixo: ate a ultima tangencia, com folga.
        Dictionary<string, AxisInput> eixos = _rede.Axes.ToDictionary(a => a.Key);
        Dictionary<(int No, string Eixo), (double A, double B)> zonas = new();
        void Zona(int no, string eixo, double s)
        {
            GPath path = eixos[eixo].Path;
            foreach (LegInfo ramo in _rede.Nodes[no].Legs.Where(l => l.AxisKey == eixo))
            {
                double d = s - ramo.S;
                if (path.Closed)
                    d -= Math.Round(d / path.Length) * path.Length;
                (double a, double b) = zonas.TryGetValue((no, eixo), out (double A, double B) z) ? z : (0.0, 0.0);
                zonas[(no, eixo)] = (Math.Min(a, d - 1.0), Math.Max(b, d + 1.0));
            }
        }

        foreach (VoltaVertical v in _relevo.Voltas)
        {
            if (Longe(v.Volta.Node))
                continue;
            Zona(v.Volta.Node, v.Volta.AxisA, v.EstacaA);
            Zona(v.Volta.Node, v.Volta.AxisB, v.EstacaB);
        }

        foreach (NoVertical v in _relevo.Nos)
        {
            if (Longe(v.Indice))
                continue;
            foreach (Amarracao a in v.Amarracoes)
                Zona(v.Indice, a.Eixo, a.Estaca);
            foreach (string eixo in _rede.Nodes[v.Indice].Legs.Select(l => l.AxisKey).Distinct())
            {
                if (!zonas.ContainsKey((v.Indice, eixo)))
                    zonas[(v.Indice, eixo)] = (-10.0, 10.0);
            }
        }

        Dictionary<string, List<(double A, double B)>> partes = new();
        bool Juntar(string eixo, double a, double b)
        {
            GPath path = eixos[eixo].Path;
            if (path.Closed)
            {
                a = 0;
                b = path.Length;
            }

            a = Math.Max(a, 0);
            b = Math.Min(b, path.Length);
            if (b - a < 1e-6)
                return false;
            if (!partes.TryGetValue(eixo, out List<(double A, double B)>? lista))
                partes[eixo] = lista = new List<(double, double)>();
            if (lista.Any(p => p.A <= a + 1e-9 && p.B >= b - 1e-9))
                return false;
            foreach ((double A, double B) p in lista.Where(p => p.A <= b && p.B >= a).ToList())
            {
                a = Math.Min(a, p.A);
                b = Math.Max(b, p.B);
                lista.Remove(p);
            }

            lista.Add((a, b));
            return true;
        }

        foreach (AxisInput axis in _rede.Axes.Where(a => so is null || so.Contains(a.Key)))
        {
            if (janela is not Box2 caixa)
            {
                Juntar(axis.Key, 0, axis.Path.Length);
                continue;
            }

            Box2 larga = caixa.Inflate(axis.Section.EdgeOffset(EdgeLevel.Alinhamento));
            if (!axis.Path.Bounds().Intersects(larga))
                continue;
            double passo = Math.Min(5.0, axis.Path.Length / 4.0);
            int n = (int)Math.Ceiling(axis.Path.Length / passo);
            double inicio = -1, fim = -1;
            for (int i = 0; i <= n; i++)
            {
                double s = axis.Path.Length * i / n;
                V2 p = axis.Path.PointAt(s);
                if (p.X >= larga.MinX && p.X <= larga.MaxX && p.Y >= larga.MinY && p.Y <= larga.MaxY)
                {
                    if (inicio < 0)
                        inicio = s;
                    fim = s;
                }
                else if (inicio >= 0)
                {
                    Juntar(axis.Key, inicio - passo, fim + passo);
                    inicio = -1;
                }
            }

            if (inicio >= 0)
                Juntar(axis.Key, inicio - passo, fim + passo);
        }

        HashSet<int> nos = new();
        for (bool mudou = true; mudou;)
        {
            mudou = false;
            for (int i = 0; i < _rede.Nodes.Count; i++)
            {
                if (Longe(i))
                    continue;
                NodeInfo no = _rede.Nodes[i];
                bool toca = no.Legs.Any(l => partes.TryGetValue(l.AxisKey, out List<(double A, double B)>? lista) &&
                    zonas.TryGetValue((i, l.AxisKey), out (double A, double B) z) && lista.Any(p => p.A < l.S + z.B && p.B > l.S + z.A));
                if (!toca)
                    continue;
                mudou |= nos.Add(i);
                foreach (LegInfo l in no.Legs)
                {
                    (double a, double b) = zonas[(i, l.AxisKey)];
                    mudou |= Juntar(l.AxisKey, l.S + a - 0.5, l.S + b + 0.5);
                }
            }
        }

        foreach (List<(double A, double B)> lista in partes.Values)
            lista.Sort((x, y) => x.A.CompareTo(y.A));
        return (partes, nos);
    }

    public bool NaJanela(string eixo, double s)
    {
        if (_janela is null)
            return true;
        if (!_janela.TryGetValue(eixo, out List<(double A, double B)>? partes))
            return false;
        foreach ((double a, double b) in partes)
        {
            if (s >= a - 1e-6 && s <= b + 1e-6)
                return true;
        }

        return false;
    }

    // ------------------------------------------------------------------
    // Vertices e linhas
    // ------------------------------------------------------------------

    private int Vertice(V2 p, double baixo, double alto)
    {
        int v = _t.Vertice(p, out bool novo);
        if (novo)
        {
            _baixo.Add(baixo);
            _alto.Add(alto);
        }
        else if (Math.Abs(_baixo[v] - baixo) > 0.01 && Math.Abs(_alto[v] - alto) > 0.01)
        {
            Desencontros++;
        }

        return v;
    }

    private int NovaRegra(bool barreira, MaterialMalha? dentro = null, MaterialMalha fora = MaterialMalha.Asfalto, bool dentroAEsquerda = true)
    {
        _regras.Add(new Regra(barreira, dentro, fora, dentroAEsquerda));
        return _regras.Count - 1;
    }

    private void Trecho(int a, int b, int regra)
    {
        if (a != b)
            _trechos.Add((a, b, regra));
    }

    /// <summary>Faixas que a secao tem do lado dado, um bit para cada (bit 1 = sarjeta, 2 = meio-fio, 3 = calcada).</summary>
    private static int Faixas(RoadSection sec, int lado) =>
        1 | (sec.SarjetaEm(lado) > 1e-3 ? 2 : 0) | (sec.MeioFioEm(lado) > 1e-3 ? 4 : 0) | (sec.CalcadaEm(lado) > 1e-3 ? 8 : 0);

    /// <summary>O que ha de cada lado da linha: pista (dentro) e quadra (fora), pulando as faixas que nao existem.</summary>
    private static (MaterialMalha Dentro, MaterialMalha Fora) Lados(EdgeLevel level, int faixas)
    {
        int d = (int)level, f = d + 1; // Pista = 0 ... Alinhamento = 3, na ordem dos materiais
        while (d > 0 && (faixas & (1 << d)) == 0)
            d--;
        while (f < 4 && (faixas & (1 << f)) == 0)
            f++;
        return ((MaterialMalha)d, f < 4 ? (MaterialMalha)f : MaterialMalha.Fora);
    }

    private static TipoLinhaMalha Tipo(EdgeLevel level) => level switch
    {
        EdgeLevel.Pista => TipoLinhaMalha.Pista,
        EdgeLevel.FaceMF => TipoLinhaMalha.Face,
        EdgeLevel.CostasMF => TipoLinhaMalha.Costas,
        EdgeLevel.Alinhamento => TipoLinhaMalha.Alinhamento,
        EdgeLevel.Canteiro => TipoLinhaMalha.Canteiro,
        _ => TipoLinhaMalha.Ilha
    };

    /// <summary>As duas elevacoes de um ponto de linha, dada a dela e a altura do meio-fio.</summary>
    private static (double Baixo, double Alto) Degrau(EdgeLevel level, double z, double meioFio) =>
        level <= EdgeLevel.FaceMF ? (z, z + meioFio) : (z - meioFio, z);

    // ------------------------------------------------------------------
    // Estacas
    // ------------------------------------------------------------------

    /// <summary>
    /// Estacas em que todas as linhas do eixo tem ponto: vertices dele, passo de 5 m (2,5 m perto das intersecoes),
    /// curvas com flecha de ate 2 cm, dobras do greide, estacas em que o caimento muda, e encontros.
    /// </summary>
    private double[] EstacasDe(AxisInput axis)
    {
        if (_estacas.TryGetValue(axis.Key, out double[]? pronta))
            return pronta;

        GPath path = axis.Path;
        double comprimento = path.Length;
        List<double> perto = new(), fixas = new() { 0.0, comprimento };
        foreach (NoVertical v in _relevo.Nos)
        {
            foreach (Amarracao a in v.Amarracoes)
            {
                if (a.Eixo == axis.Key)
                {
                    perto.Add(a.Estaca);
                    fixas.Add(a.Estaca);
                }

                if (a.Principal == axis.Key)
                {
                    perto.Add(a.EstacaPrincipal);
                    fixas.Add(a.EstacaPrincipal);
                }
            }
        }

        fixas.AddRange(_relevo.Super(axis.Key).Estacas.Select(e => e.S).Where(s => s > 0 && s < comprimento));

        if (_janela is not null && _janela.TryGetValue(axis.Key, out List<(double A, double B)>? partes))
        {
            foreach ((double a, double b) in partes)
            {
                fixas.Add(a);
                fixas.Add(b);
            }
        }

        double inicio = 0;
        foreach (Seg seg in path.Segs)
        {
            double fim = inicio + seg.Length;
            fixas.Add(fim);
            double passoArco = seg.IsArc ? Math.Clamp(Math.Sqrt(8.0 * seg.Radius * 0.02), 0.6, 5.0) : 5.0;
            for (double s = inicio; s < fim;)
            {
                double distancia = perto.Count == 0 ? double.MaxValue : perto.Min(x => Math.Abs(x - s));
                double passo = Math.Min(passoArco, distancia < _op.Transicao + 5.0 ? 2.5 : 5.0);
                int partesDoTrecho = Math.Max(1, (int)Math.Ceiling((fim - s) / passo));
                s = partesDoTrecho == 1 ? fim : s + ((fim - s) / partesDoTrecho);
                fixas.Add(s);
            }

            inicio = fim;
        }

        Greide g = _relevo.GreideDe(axis.Key);
        if (g.Fonte == FonteGreide.Vizinhos)
            fixas.AddRange(g.Estacas.Where(s => s > 0 && s < comprimento));

        fixas.Sort();
        List<double> estacas = new();
        foreach (double s in fixas)
        {
            if (estacas.Count == 0 || s - estacas[^1] > 0.02)
                estacas.Add(s);
        }

        return _estacas[axis.Key] = ComAsDobras(axis.Key, estacas).ToArray();
    }

    /// <summary>
    /// Mais estacas onde a reta entre duas vizinhas passaria longe do eixo: rampa que muda sem curva vertical, curva
    /// vertical curta, chegada numa intersecao. O sobe e desce do terreno (via sem Profile) nao conta.
    /// </summary>
    private List<double> ComAsDobras(string eixo, List<double> estacas)
    {
        const double flecha = 0.005, minimo = 0.25;
        Greide g = _relevo.GreideDe(eixo);
        bool deProjeto = g.Fonte == FonteGreide.Civil;
        double[] dobras = _relevo.Quebras(eixo).Concat(deProjeto ? g.Estacas : Array.Empty<double>()).OrderBy(s => s).ToArray();
        double Z(double s) => deProjeto ? _relevo.Eixo(eixo, s) : _relevo.Ajuste(eixo, s);

        List<double> todas = new(estacas.Count);
        void Entre(double a, double za, double b, double zb)
        {
            if (b - a < minimo)
                return;
            double pior = flecha, onde = 0, zOnde = 0;
            void Olha(double s)
            {
                double z = Z(s), d = Math.Abs(z - za - ((zb - za) * (s - a) / (b - a)));
                if (d > pior)
                    (pior, onde, zOnde) = (d, s, z);
            }

            int i = Array.BinarySearch(dobras, a + 0.02);
            for (i = i < 0 ? ~i : i; i < dobras.Length && dobras[i] < b - 0.02; i++)
                Olha(dobras[i]);
            for (int k = 1; k < 4; k++)
                Olha(a + ((b - a) * k / 4.0));
            if (pior <= flecha)
                return;
            Entre(a, za, onde, zOnde);
            todas.Add(onde);
            Entre(onde, zOnde, b, zb);
        }

        double antes = 0;
        for (int i = 0; i < estacas.Count; i++)
        {
            double z = Z(estacas[i]);
            if (i > 0)
                Entre(estacas[i - 1], antes, estacas[i], z);
            todas.Add(estacas[i]);
            antes = z;
        }

        return todas;
    }

    // ------------------------------------------------------------------
    // Lancamento
    // ------------------------------------------------------------------

    private void Lancar()
    {
        Dictionary<string, AxisInput> eixos = _rede.Axes.ToDictionary(a => a.Key);
        List<LinePiece> fechos = Tangencias(eixos);

        // A principal primeiro: onde linhas se encontram, vale a elevacao dela.
        HashSet<string> principais = _relevo.Nos.SelectMany(n => new[] { n.Principal, n.Par }).ToHashSet();
        foreach (LinePiece piece in _rede.Pieces.Concat(fechos).OrderByDescending(p => principais.Contains(p.AxisKey)))
            Paralela(eixos[piece.AxisKey], piece);

        foreach (IGrouping<(int, string), VoltaVertical> esquina in _relevo.Voltas.Where(v => TemNo(v.Volta.Node)).GroupBy(v => (v.Volta.Node, v.Volta.Key)))
            Esquina(eixos, esquina.ToList());
        foreach (NoVertical no in _relevo.Nos)
            Bocas(eixos, no);
        foreach (AxisInput axis in _rede.Axes)
            Coroamento(axis);
        foreach (AxisInput axis in _rede.Axes)
            Pontas(axis);
    }

    /// <summary>
    /// Onde as linhas das esquinas encostam em cada via. Se a via nao tem uma faixa (sarjeta, calcada), duas linhas da
    /// esquina morrem na mesma linha dela, cada uma na sua estaca: entre as duas, a faixa da outra via ainda existe.
    /// Devolve o pedaco de linha que falta quando a que a via nao tem encosta antes da que ela tem.
    /// </summary>
    private List<LinePiece> Tangencias(Dictionary<string, AxisInput> eixos)
    {
        List<LinePiece> fechos = new();
        foreach (IGrouping<(int, string), TurnPiece> esquina in _rede.Turns.Where(t => t.Visible && TemNo(t.Node)).GroupBy(t => (t.Node, t.Key)))
        {
            TurnPiece t = esquina.First();
            Ramo(eixos[t.AxisA], t.SideA, t.DirA, esquina.Select(x => (x.Level, x.Seg?.A ?? x.Point)));
            Ramo(eixos[t.AxisB], t.SideB, t.DirB, esquina.Select(x => (x.Level, x.Seg?.B ?? x.Point)));
        }

        return fechos;

        void Ramo(AxisInput axis, int lado, int sentido, IEnumerable<(EdgeLevel Level, V2 P)> pontas)
        {
            List<(EdgeLevel Level, double S, V2 P)> aqui = pontas
                .Select(x => (x.Level, _relevo.Estaca(axis.Key, lado, x.Level, x.P), x.P)).OrderBy(x => x.Level).ToList();
            if (!_tangencias.TryGetValue((axis.Key, lado), out List<(EdgeLevel Level, double S, V2 P)>? lista))
                _tangencias[(axis.Key, lado)] = lista = new List<(EdgeLevel, double, V2)>();
            lista.AddRange(aqui);

            int faixas = Faixas(axis.Section, lado);
            for (int i = 1; i < aqui.Count; i++)
            {
                int faixa = (int)aqui[i].Level;
                if ((faixas & (1 << faixa)) != 0)
                    continue;
                double d = DoNo(axis.Path, aqui[i - 1].S, aqui[i].S);
                if (!_finais.TryGetValue((axis.Key, lado), out List<(int Faixa, double S, double Comprimento)>? finais))
                    _finais[(axis.Key, lado)] = finais = new List<(int, double, double)>();
                finais.Add((faixa, d < 0 ? aqui[i].S : aqui[i - 1].S, Math.Abs(d)));
            }

            foreach ((EdgeLevel level, double s, V2 p) in aqui.Where(x => !axis.Section.Shows(x.Level, lado)))
            {
                double recuo = axis.Section.EdgeOffset(level, lado);
                int k = aqui.FindIndex(x => axis.Section.Shows(x.Level, lado) && Math.Abs(axis.Section.EdgeOffset(x.Level, lado) - recuo) < 1e-3);
                if (k < 0)
                    continue;
                double d = DoNo(axis.Path, s, aqui[k].S);
                if (d * sentido < 1e-4 || V2.Dist(p, aqui[k].P) < 1e-3)
                    continue;

                // Do encontro desta ate o da que a via tem, no sentido do eixo.
                (double de, double ate, V2 a, V2 b) = d > 0 ? (s, s + d, p, aqui[k].P) : (s + d, s, aqui[k].P, p);
                List<V2> pontos = new() { a };
                Func<double, double> linha = _rede.Offsets[(axis.Key, lado, level)];
                foreach (double e in EstacasDe(axis).Select(x => de + DoNo(axis.Path, de, x)).Where(x => x > de + 0.02 && x < ate - 0.02).OrderBy(x => x))
                {
                    double w = axis.Path.Wrap(e);
                    pontos.Add(axis.Path.PointAt(w) + (axis.Path.TangentAt(w).Left * linha(w)));
                }

                pontos.Add(b);
                fechos.Add(new LinePiece(level, axis.Key, lado, pontos.Zip(pontos.Skip(1), Seg.Line).ToList()));
            }
        }
    }

    /// <summary>Faixas que existem de verdade na estaca: as da secao e as que ainda estao morrendo na linha dela.</summary>
    private int FaixasEm(AxisInput axis, int lado, double s)
    {
        int faixas = Faixas(axis.Section, lado);
        if (!_finais.TryGetValue((axis.Key, lado), out List<(int Faixa, double S, double Comprimento)>? finais))
            return faixas;
        foreach ((int faixa, double inicio, double comprimento) in finais)
        {
            double d = s - inicio;
            if (axis.Path.Closed)
                d -= Math.Floor(d / axis.Path.Length) * axis.Path.Length;
            if (d > 0 && d < comprimento)
                faixas |= 1 << faixa;
        }

        return faixas;
    }

    private void Paralela(AxisInput axis, LinePiece piece)
    {
        if (_janela is not null && !_janela.ContainsKey(axis.Key))
            return;

        double[] estacas = EstacasDe(axis);
        double volta = axis.Path.Closed ? axis.Path.Length : 0;
        double meioFio = _relevo.AlturaMeioFio(axis.Key, piece.Side);
        bool miolo = axis.Path.Closed && EhMiolo(axis, piece.Side);
        double recuo = axis.Section.EdgeOffset(piece.Level, piece.Side);
        List<(double S, V2 P)> tangencias = _tangencias.TryGetValue((axis.Key, piece.Side), out List<(EdgeLevel Level, double S, V2 P)>? todas)
            ? todas.Where(t => t.Level != piece.Level && Math.Abs(axis.Section.EdgeOffset(t.Level, piece.Side) - recuo) < 1e-3).Select(t => (t.S, t.P)).ToList()
            : new List<(double, V2)>();
        bool concordado = _rede.Livres.ContainsKey((axis.Key, piece.Side, piece.Level));
        Dictionary<int, int> regras = new();
        List<(V2 P, double Baixo, double Alto)> pontos = new();
        int anterior = -1;
        double estacaAnterior = 0;

        int RegraEm(double s)
        {
            int faixas = FaixasEm(axis, piece.Side, s);
            if (regras.TryGetValue(faixas, out int regra))
                return regra;
            (MaterialMalha dentro, MaterialMalha fora) = Lados(piece.Level, faixas);
            if (fora == MaterialMalha.Fora && miolo)
                fora = MaterialMalha.Canteiro;

            // A esquerda do eixo a pista fica a direita da linha.
            return regras[faixas] = NovaRegra(true, dentro, fora, dentroAEsquerda: piece.Side < 0);
        }

        void Fechar()
        {
            if (pontos.Count > 1)
                Linhas.Add(new LinhaMalha(Tipo(piece.Level), pontos));
            pontos = new List<(V2, double, double)>();
            anterior = -1;
        }

        void Ponto(V2 p, double estaca)
        {
            double s = volta > 0 ? axis.Path.Wrap(estaca) : estaca;
            if (!NaJanela(axis.Key, s))
            {
                Fechar();
                return;
            }

            (double baixo, double alto) = Degrau(piece.Level, _relevo.Linha(axis.Key, piece.Side, piece.Level, s), meioFio);
            int v = Vertice(p, baixo, alto);
            if (anterior >= 0)
                Trecho(anterior, v, RegraEm((estacaAnterior + estaca) / 2.0));
            anterior = v;
            estacaAnterior = estaca;
            pontos.Add((p, baixo, alto));
        }

        // No meio-fio com pontos arrastados a linha nao segue o eixo: o ponto da estaca e o da perpendicular (a nao ser
        // numa quina do eixo, que tem duas).
        V2? NaLinha(double estaca, Seg seg)
        {
            if (!concordado)
                return null;
            double s = axis.Path.Wrap(estaca);
            V2 p = axis.Path.PointAt(s) + (axis.Path.TangentAt(s).Left * _rede.Offsets[(axis.Key, piece.Side, piece.Level)](s));
            return seg.Closest(p).Dist < 1e-4 ? p : null;
        }

        double s0 = _relevo.Estaca(axis.Key, piece.Side, piece.Level, piece.Segs[0].A);
        Ponto(piece.Segs[0].A, s0);
        foreach (Seg seg in piece.Segs)
        {
            double s1 = _relevo.Estaca(axis.Key, piece.Side, piece.Level, seg.B);
            if (volta > 0)
            {
                while (s1 < s0 - (volta / 2.0))
                    s1 += volta;
                while (s1 > s0 + (volta / 2.0) && seg.Length < volta / 4.0)
                    s1 -= volta;
            }

            // Pontos nas estacas do eixo e onde outra linha morre nesta; no canto em leque (varias direcoes na mesma
            // estaca), por angulo.
            List<(double S, V2 P)> cortes = new();
            if (s1 - s0 > 1e-4)
            {
                for (double k = volta > 0 ? Math.Floor(s0 / volta) : 0; k * volta <= s1 && k < 3; k++)
                {
                    int fixos = cortes.Count;
                    foreach ((double st, V2 p) in tangencias)
                    {
                        double s = st + (k * volta);
                        if (s > s0 && s < s1 && seg.Closest(p).Dist < 0.05)
                            cortes.Add((s, p));
                    }

                    int ate = cortes.Count, i = Array.BinarySearch(estacas, s0 - (k * volta));
                    for (i = i < 0 ? ~i : i; i < estacas.Length && estacas[i] + (k * volta) < s1; i++)
                    {
                        double s = estacas[i] + (k * volta);
                        bool livre = s > s0 + 0.01 && s < s1 - 0.01;
                        for (int j = fixos; livre && j < ate; j++)
                            livre = Math.Abs(cortes[j].S - s) > 0.02;
                        if (livre)
                            cortes.Add((s, NaLinha(s, seg) ?? seg.PointAt((s - s0) / (s1 - s0))));
                    }

                    if (volta <= 0)
                        break;
                }

                if (tangencias.Count > 0)
                    cortes.Sort((x, y) => x.S.CompareTo(y.S));
            }

            if (seg.IsArc && (cortes.Count == 0 || concordado))
                Arredondar(seg, s0, s1, cortes);

            foreach ((double s, V2 p) in cortes)
                Ponto(p, s);
            Ponto(seg.B, s1);
            s0 = s1;
        }

        Fechar();
    }

    /// <summary>Completa os pontos de um arco (em ordem) para que nenhum lado vire mais de 10 graus.</summary>
    private static void Arredondar(Seg arco, double s0, double s1, List<(double S, V2 P)> pontos)
    {
        List<(double S, V2 P)> todos = new();
        double sa = s0, ta = 0;
        foreach ((double s, V2 p, double t) in pontos.Select(c => (c.S, c.P, arco.ParamOf(c.P))).Append((s1, arco.B, 1.0)))
        {
            int n = (int)Math.Ceiling(Math.Abs(arco.Sweep) * (t - ta) / (Math.PI / 18.0));
            for (int i = 1; i < n; i++)
                todos.Add((sa + ((s - sa) * i / n), arco.PointAt(ta + ((t - ta) * i / n))));
            todos.Add((s, p));
            (sa, ta) = (s, t);
        }

        todos.RemoveAt(todos.Count - 1);
        pontos.Clear();
        pontos.AddRange(todos);
    }

    /// <summary>Lado de dentro de uma rotatoria (e nao de um quarteirao cercado por uma via em anel).</summary>
    private static bool EhMiolo(AxisInput axis, int lado)
    {
        Box2 b = axis.Path.Bounds();
        if (Math.Max(b.MaxX - b.MinX, b.MaxY - b.MinY) > 90.0)
            return false;
        V2 centro = new((b.MinX + b.MaxX) / 2.0, (b.MinY + b.MaxY) / 2.0);
        return V2.Cross(axis.Path.TangentAt(0), centro - axis.Path.PointAt(0)) * lado > 0;
    }

    private static int Divisoes(Seg seg) =>
        Math.Max(seg.IsArc ? (int)Math.Ceiling(Math.Abs(seg.Sweep) / (Math.PI / 24.0)) : 1, (int)Math.Ceiling(seg.Length / 2.5));

    /// <summary>As linhas de uma esquina, todas com o mesmo numero de pontos: a malha sai em faixas.</summary>
    private void Esquina(Dictionary<string, AxisInput> eixos, List<VoltaVertical> voltas)
    {
        List<VoltaVertical> visiveis = voltas.Where(v => v.Volta.Visible).ToList();
        if (visiveis.Count == 0)
            return;

        int n = Math.Max(2, voltas.Max(v => Divisoes(v.Volta.Seg!)));
        TurnPiece t = voltas[0].Volta;
        int faixas = Faixas(eixos[t.AxisA].Section, t.SideA) | Faixas(eixos[t.AxisB].Section, t.SideB);
        foreach (VoltaVertical v in visiveis)
        {
            (MaterialMalha dentro, MaterialMalha fora) = Lados(v.Volta.Level, faixas);
            int regra = NovaRegra(true, dentro, fora);
            List<(V2 P, double Baixo, double Alto)> pontos = new();
            int anterior = -1;
            for (int i = 0; i <= n; i++)
            {
                double u = (double)i / n;
                (double baixo, double alto) = Degrau(v.Volta.Level, v.Em(u), v.Altura(u));
                V2 p = v.Volta.Seg!.PointAt(u);
                int vertice = Vertice(p, baixo, alto);
                if (anterior >= 0)
                    Trecho(anterior, vertice, regra);
                anterior = vertice;
                pontos.Add((p, baixo, alto));
            }

            Linhas.Add(new LinhaMalha(Tipo(v.Volta.Level), pontos));
        }
    }

    /// <summary>Bordo da pista da principal atravessando a boca das outras vias (ligacao no bordo).</summary>
    private void Bocas(Dictionary<string, AxisInput> eixos, NoVertical no)
    {
        if (no.Ligacao != LigacaoNo.Bordo || !TemNo(no.Indice))
            return;

        NodeInfo info = _rede.Nodes[no.Indice];
        foreach (string k in no.Par == no.Principal ? new[] { no.Principal } : new[] { no.Principal, no.Par })
        {
            GPath path = eixos[k].Path;
            LegInfo ramo = info.Legs.First(l => l.AxisKey == k);
            foreach (int lado in new[] { 1, -1 })
            {
                // Tangencias das esquinas neste bordo, medidas a partir do no.
                List<double> d = new();
                foreach (TurnPiece t in _rede.Turns.Where(t => t.Node == no.Indice && t.Level == EdgeLevel.Pista && t.Concave))
                {
                    if (t.AxisA == k && t.SideA == lado)
                        d.Add(DoNo(path, ramo.S, _relevo.Estaca(k, lado, t.Level, t.Seg?.A ?? t.Point)));
                    if (t.AxisB == k && t.SideB == lado)
                        d.Add(DoNo(path, ramo.S, _relevo.Estaca(k, lado, t.Level, t.Seg?.B ?? t.Point)));
                }

                if (d.Count == 0)
                    continue;
                if (info.Legs.Count(l => l.AxisKey == k) < 2)
                    d.Add(0.0); // a principal termina no no: a outra metade e do par
                double de = d.Min(), ate = d.Max();
                if (ate - de < 0.05)
                    continue;

                List<double> estacas = new() { de };
                estacas.AddRange(EstacasDe(eixos[k]).Select(s => DoNo(path, ramo.S, s)).Where(x => x > de + 0.01 && x < ate - 0.01).OrderBy(x => x));
                estacas.Add(ate);
                Func<double, double> bordo = _rede.Offsets[(k, lado, EdgeLevel.Pista)];
                Solta(TipoLinhaMalha.Boca, estacas.Select(x =>
                {
                    double s = path.Wrap(ramo.S + x);
                    return (path.PointAt(s) + (path.TangentAt(s).Left * bordo(s)), _relevo.Linha(k, lado, EdgeLevel.Pista, s));
                }));
            }
        }
    }

    /// <summary>Estaca medida a partir do no (no eixo fechado, pelo lado mais curto).</summary>
    private static double DoNo(GPath path, double no, double s)
    {
        double d = s - no;
        return path.Closed ? d - (Math.Round(d / path.Length) * path.Length) : d;
    }

    /// <summary>Breakline que nao separa materiais.</summary>
    private void Solta(TipoLinhaMalha tipo, IEnumerable<(V2 P, double Z)> pontos)
    {
        int regra = NovaRegra(false);
        List<(V2 P, double Baixo, double Alto)> lista = new();
        int anterior = -1;
        foreach ((V2 p, double z) in pontos)
        {
            int v = Vertice(p, z, z + _op.Canteiro);
            if (anterior >= 0)
                Trecho(anterior, v, regra);
            anterior = v;
            lista.Add((p, z, z + _op.Canteiro));
        }

        if (lista.Count > 1)
            Linhas.Add(new LinhaMalha(tipo, lista));
    }

    /// <summary>Linha do eixo: some dentro da pista da principal quando a ligacao e no bordo dela.</summary>
    private void Coroamento(AxisInput axis)
    {
        if (_janela is not null && !_janela.ContainsKey(axis.Key))
            return;

        GPath path = axis.Path;
        List<(double A, double B)> cortes = new();
        foreach (NoVertical no in _relevo.Nos.Where(n => n.Ligacao == LigacaoNo.Bordo))
        {
            double s = double.NaN;
            foreach (Amarracao a in no.Amarracoes.Where(a => a.Eixo == axis.Key && a.NoBordo))
            {
                if (double.IsNaN(s))
                    s = _rede.Nodes[no.Indice].Legs.First(l => l.AxisKey == axis.Key).S;
                double d = DoNo(path, s, a.Estaca);
                cortes.Add((s + Math.Min(0, d), s + Math.Max(0, d)));
                if (path.Closed)
                    cortes.Add((s + Math.Min(0, d) + path.Length, s + Math.Max(0, d) + path.Length));
            }
        }

        List<(V2, double)> trecho = new();
        void Fechar()
        {
            if (trecho.Count > 1)
                Solta(TipoLinhaMalha.Eixo, trecho);
            trecho = new List<(V2, double)>();
        }

        foreach (double s in EstacasDe(axis))
        {
            // As pontas dos cortes sao estacas da lista: ficam, e o que esta entre elas sai.
            bool dentro = cortes.Any(c => s > c.A + 0.03 && s < c.B - 0.03);
            if (dentro || !NaJanela(axis.Key, s))
            {
                Fechar();
                continue;
            }

            bool pula = trecho.Count > 0 && cortes.Any(c => c.A < s - 0.03 && c.B > s - 0.03 && c.B <= s + 0.03);
            if (pula)
                Fechar();
            trecho.Add((path.PointAt(s), _relevo.Eixo(axis.Key, s)));
        }

        Fechar();
    }

    /// <summary>Fecha a secao nas pontas soltas do eixo e no corte da janela.</summary>
    private void Pontas(AxisInput axis)
    {
        if (axis.Path.Closed)
            return;
        HashSet<double> pontas = new();
        double fim = axis.Path.Length;
        bool NoNo(double s) => _rede.Nodes.Any(n => n.Legs.Any(l => l.AxisKey == axis.Key && Math.Abs(l.S - s) < 0.5));
        if (_janela is null)
        {
            pontas.Add(0.0);
            pontas.Add(fim);
        }
        else if (_janela.TryGetValue(axis.Key, out List<(double A, double B)>? partes))
        {
            foreach ((double a, double b) in partes)
            {
                pontas.Add(a);
                pontas.Add(b);
            }
        }

        foreach (double s in pontas.Where(s => (s > 1e-6 && s < fim - 1e-6) || !NoNo(s)))
        {
            V2 p = axis.Path.PointAt(s), esquerda = axis.Path.TangentAt(s).Left;
            bool inicio = s <= 1e-6 || (_janela is not null && _janela[axis.Key].Any(x => Math.Abs(x.A - s) < 1e-6));
            double eixo = _relevo.Eixo(axis.Key, s);
            foreach (int lado in new[] { 1, -1 })
            {
                double meioFio = _relevo.AlturaMeioFio(axis.Key, lado);
                List<(V2 P, double Baixo, double Alto)> pontos = new() { (p, eixo, eixo + _op.Canteiro) };
                int anterior = Vertice(p, eixo, eixo + _op.Canteiro);
                double ultimo = 0;
                foreach (EdgeLevel level in ViarioEngine.EdgeLevels)
                {
                    double d = _rede.Offsets.TryGetValue((axis.Key, lado, level), out Func<double, double>? f)
                        ? f(s)
                        : lado * axis.Section.EdgeOffset(level, lado);
                    if (Math.Abs(d) - ultimo < 1e-3)
                        continue;
                    ultimo = Math.Abs(d);
                    (double baixo, double alto) = Degrau(level, _relevo.Linha(axis.Key, lado, level, s), meioFio);
                    V2 q = p + (esquerda * d);
                    int v = Vertice(q, baixo, alto);

                    // Para a esquerda do eixo, o corpo da via (adiante no comeco, atras no fim) fica a direita do corte.
                    Trecho(anterior, v, NovaRegra(true, null, MaterialMalha.Fora, dentroAEsquerda: inicio != (lado > 0)));
                    anterior = v;
                    pontos.Add((q, baixo, alto));
                }

                Linhas.Add(new LinhaMalha(TipoLinhaMalha.Ponta, pontos));
            }
        }
    }

    // ------------------------------------------------------------------
    // Canteiros e ilhas: apoiados na pista ja triangulada
    // ------------------------------------------------------------------

    private void Ilhas()
    {
        List<(int A, int B, int Regra)> trechos = new();
        List<(AxisInput Axis, Box2 Caixa, List<(double A, double B)> Partes)> vias = _janela is null
            ? new()
            : _rede.Axes.Where(a => _janela.ContainsKey(a.Key)).Select(a => (a, a.Path.Bounds().Inflate(a.Section.EdgeOffset(EdgeLevel.Pista)), _janela[a.Key])).ToList();
        foreach (OutputLine linha in _rede.Lines.Where(l => l.Closed && l.Level is EdgeLevel.Canteiro or EdgeLevel.Ilha))
        {
            GPath anel = new(linha.Segs);
            if (anel.IsEmpty)
                continue;
            if (_janela is not null)
            {
                Box2 caixa = anel.Bounds();
                if (!vias.Any(v => v.Caixa.Intersects(caixa)))
                    continue;
            }

            bool canteiro = linha.Level == EdgeLevel.Canteiro;
            bool antiHorario = Orientado(linha.Segs);
            MaterialMalha miolo = canteiro ? MaterialMalha.Canteiro : MaterialMalha.Ilha;
            GPath? interno = canteiro ? Interno(anel, antiHorario ? 0.15 : -0.15) : null;
            Anel(anel, antiHorario, interno is null ? miolo : MaterialMalha.MeioFio, MaterialMalha.Asfalto, linha.Level);
            if (interno is not null)
                Anel(interno, antiHorario, miolo, MaterialMalha.MeioFio, null);
        }

        _t.Inserir();
        foreach ((int a, int b, int regra) in trechos)
            _t.Linha(a, b, regra);

        // Se o ponto cai na parte da rede que foi montada (a janela pode ter cortado o canteiro).
        bool DentroDaVia(V2 p) => vias.Any(v =>
        {
            if (p.X < v.Caixa.MinX || p.X > v.Caixa.MaxX || p.Y < v.Caixa.MinY || p.Y > v.Caixa.MaxY)
                return false;
            (double s, _, double dist) = v.Axis.Path.Project(p);
            return dist < v.Axis.Section.EdgeOffset(EdgeLevel.Pista) && v.Partes.Any(x => s >= x.A && s <= x.B);
        });

        void Anel(GPath anel, bool antiHorario, MaterialMalha dentro, MaterialMalha fora, EdgeLevel? level)
        {
            List<(V2 P, double Baixo, double Alto)> pontos = new();
            int anterior = -1;
            bool dentroAntes = false;
            int regra = NovaRegra(true, dentro, fora, antiHorario);
            foreach (Seg seg in anel.Segs)
            {
                int n = seg.IsArc ? Math.Max(Divisoes(seg), (int)Math.Ceiling(Math.Abs(seg.Sweep) / (Math.PI / 12.0))) : Math.Max(1, (int)Math.Ceiling(seg.Length / 5.0));
                for (int i = 0; i <= n; i++)
                {
                    // Cada trecho repete a ponta do anterior (o vertice e o mesmo).
                    double u = (double)i / n;
                    bool aqui = _janela is null || DentroDaVia(seg.PointAt(u));
                    if (i > 0 && aqui != dentroAntes)
                    {
                        // A janela corta o anel: ele vai ate o corte, que fecha a area.
                        double a = (double)(i - 1) / n, b = u;
                        for (int k = 0; k < 40; k++)
                        {
                            double meio = (a + b) / 2.0;
                            if (DentroDaVia(seg.PointAt(meio)) == dentroAntes)
                                a = meio;
                            else
                                b = meio;
                        }

                        if (!dentroAntes)
                            Fechar();
                        Ponto(seg.PointAt(dentroAntes ? a : b));
                    }

                    dentroAntes = aqui;
                    if (aqui)
                        Ponto(seg.PointAt(u));
                    else
                        Fechar();
                }
            }

            Fechar();

            void Ponto(V2 p)
            {
                double z = ElevacaoDaPista(p);
                int v = Vertice(p, z, z + _op.Canteiro);
                if (anterior == v)
                    return;
                if (anterior >= 0)
                    trechos.Add((anterior, v, regra));
                anterior = v;
                pontos.Add((p, z, z + _op.Canteiro));
            }

            void Fechar()
            {
                if (level is EdgeLevel l && pontos.Count > 1)
                    Linhas.Add(new LinhaMalha(Tipo(l), pontos));
                pontos = new List<(V2, double, double)>();
                anterior = -1;
            }
        }
    }

    /// <summary>Anel recuado para dentro, quando ele cabe inteiro.</summary>
    private static GPath? Interno(GPath anel, double recuo)
    {
        GPath r = anel.Offset(recuo);
        if (r.IsEmpty || !r.Closed)
            return null;
        double d = Math.Abs(recuo) * 0.9;
        return r.Segs.All(s => anel.Project(s.PointAt(0.0)).Dist > d && anel.Project(s.PointAt(0.5)).Dist > d) ? r : null;
    }

    private static bool Orientado(IReadOnlyList<Seg> segs)
    {
        double area = 0;
        V2 o = segs[0].A;
        foreach (Seg s in segs)
        {
            int n = s.IsArc ? 8 : 1;
            for (int i = 0; i < n; i++)
                area += V2.Cross(s.PointAt((double)i / n) - o, s.PointAt((i + 1.0) / n) - o);
        }

        return area > 0;
    }

    /// <summary>Elevacao da pista no ponto, pela triangulacao.</summary>
    private double ElevacaoDaPista(V2 p)
    {
        int t = _t.Localizar(p);
        (int a, int b, int c) = _t.Triangulo(t);
        if (_t.NaCaixa(t))
            return new[] { a, b, c }.Where(v => v >= Triangulacao.DaCaixa).Select(v => _baixo[v]).DefaultIfEmpty(0).First();
        (double wa, double wb, double wc) = _t.Baricentro(t, p);
        return (_baixo[a] * wa) + (_baixo[b] * wb) + (_baixo[c] * wc);
    }

    // ------------------------------------------------------------------
    // Materiais
    // ------------------------------------------------------------------

    /// <summary>
    /// Regioes separadas pelas linhas: vale o que a maior parte do contorno diz. Se o contorno se contradiz (uma
    /// linha aberta em algum lugar), cada triangulo fica com o que diz a linha mais perto dele.
    /// </summary>
    private void Classificar()
    {
        int n = _t.Triangulos;
        Materiais = new MaterialMalha[n];
        int[] regiao = Enumerable.Repeat(-1, n).ToArray();
        (bool Barreira, MaterialMalha? Material)[] voto = new (bool, MaterialMalha?)[3 * n];
        Stack<int> pilha = new();
        List<int> membros = new();
        double[] pesos = new double[8];
        for (int inicio = 0; inicio < n; inicio++)
        {
            if (regiao[inicio] >= 0)
                continue;
            membros.Clear();
            Array.Clear(pesos);
            bool caixa = false;
            regiao[inicio] = inicio;
            pilha.Push(inicio);
            while (pilha.Count > 0)
            {
                int t = pilha.Pop();
                membros.Add(t);
                caixa |= _t.NaCaixa(t);
                (int a, int b, int c) = _t.Triangulo(t);
                for (int k = 0; k < 3; k++)
                {
                    (bool barreira, MaterialMalha? material) = voto[(3 * t) + k] = Voto(t, k);
                    if (material is MaterialMalha m)
                    {
                        (int u, int w) = k == 0 ? (a, b) : k == 1 ? (b, c) : (c, a);
                        pesos[(int)m] += V2.Dist(_t.Ponto(u), _t.Ponto(w));
                    }

                    if (barreira)
                        continue;

                    int o = _t.Vizinho(t, k);
                    if (o >= 0 && regiao[o] < 0)
                    {
                        regiao[o] = inicio;
                        pilha.Push(o);
                    }
                }
            }

            double total = pesos.Sum(), maior = pesos.Max();
            MaterialMalha dominante = total <= 0 ? MaterialMalha.Fora : (MaterialMalha)Array.IndexOf(pesos, maior);
            if (total <= 0 || maior >= 0.97 * total)
            {
                if (caixa)
                    dominante = MaterialMalha.Fora;
                else if (dominante == MaterialMalha.Fora)
                    dominante = MaterialMalha.Quadra;
                foreach (int t in membros)
                    Materiais[t] = dominante;
            }
            else
            {
                double area = 0, maiorArea = -1;
                V2 ponto = default;
                foreach (int t in membros)
                {
                    (int a, int b, int c) = _t.Triangulo(t);
                    double at = V2.Cross(_t.Ponto(b) - _t.Ponto(a), _t.Ponto(c) - _t.Ponto(a)) / 2.0;
                    area += at;
                    if (at > maiorArea)
                        (maiorArea, ponto) = (at, (_t.Ponto(a) + _t.Ponto(b) + _t.Ponto(c)) / 3.0);
                }

                Abertas.Add((ponto, area));
                PelaLinhaMaisPerto(membros, voto);
            }
        }
    }

    /// <summary>Se alguma linha da aresta separa materiais e o que elas dizem deste lado.</summary>
    private (bool Barreira, MaterialMalha? Material) Voto(int t, int k)
    {
        if (!_t.Marcada(t, k))
            return (false, null);
        bool barreira = false;
        MaterialMalha? dentro = null, fora = null;
        foreach ((int linha, bool aEsquerda) in _t.Linhas(t, k))
        {
            Regra r = _regras[linha];
            if (!r.Barreira)
                continue;
            barreira = true;

            // Linhas sobrepostas: do lado da pista vale a mais perto dela; do lado da quadra, a mais longe.
            if (r.DentroAEsquerda != aEsquerda)
                fora = fora is MaterialMalha f && f >= r.Fora ? f : r.Fora;
            else if (r.Dentro is MaterialMalha d)
                dentro = dentro is MaterialMalha m && m <= d ? m : d;
        }

        return (barreira, dentro ?? fora);
    }

    private void PelaLinhaMaisPerto(List<int> membros, (bool Barreira, MaterialMalha? Material)[] voto)
    {
        V2 Centro(int t)
        {
            (int a, int b, int c) = _t.Triangulo(t);
            return (_t.Ponto(a) + _t.Ponto(b) + _t.Ponto(c)) / 3.0;
        }

        PriorityQueue<(int T, MaterialMalha M, double D), double> fila = new();
        HashSet<int> falta = new(membros);
        foreach (int t in membros)
        {
            Materiais[t] = MaterialMalha.Fora;
            if (_t.NaCaixa(t))
            {
                falta.Remove(t);
                continue;
            }

            (int a, int b, int c) = _t.Triangulo(t);
            V2 centro = Centro(t);
            for (int k = 0; k < 3; k++)
            {
                if (voto[(3 * t) + k].Material is not MaterialMalha m)
                    continue;
                (int u, int w) = k == 0 ? (a, b) : k == 1 ? (b, c) : (c, a);
                double d = Seg.Line(_t.Ponto(u), _t.Ponto(w)).Closest(centro).Dist;
                fila.Enqueue((t, m, d), d);
            }
        }

        while (fila.Count > 0)
        {
            (int t, MaterialMalha m, double d) = fila.Dequeue();
            if (!falta.Remove(t))
                continue;
            Materiais[t] = m;
            for (int k = 0; k < 3; k++)
            {
                int o = _t.Vizinho(t, k);
                if (o >= 0 && !voto[(3 * t) + k].Barreira && falta.Contains(o))
                {
                    double passo = d + V2.Dist(Centro(t), Centro(o));
                    fila.Enqueue((o, m, passo), passo);
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Leitura
    // ------------------------------------------------------------------

    /// <summary>Elevacao do que se pisa no ponto (nulo fora da via).</summary>
    public double? Elevacao(V2 p) => Piso(p)?.Z;

    /// <summary>Elevacao do que se pisa no ponto e o triangulo da via em que ele cai (nulo fora da via).</summary>
    public (double Z, int Triangulo)? Piso(V2 p)
    {
        int t = _t.Localizar(p);
        if (_t.NaCaixa(t) || !DaVia(Materiais[t]))
            return null;
        (int a, int b, int c) = _t.Triangulo(t);
        (double wa, double wb, double wc) = _t.Baricentro(t, p);
        List<double> z = NoAlto(Materiais[t]) ? _alto : _baixo;
        return ((z[a] * wa) + (z[b] * wb) + (z[c] * wc), t);
    }

    /// <summary>
    /// Faces verticais: arestas em que de um lado e pista e do outro e meio-fio, canteiro ou ilha. Alto e o triangulo de
    /// cima, o dono da face.
    /// </summary>
    public IEnumerable<(int A, int B, int Alto)> Degraus()
    {
        for (int t = 0; t < _t.Triangulos; t++)
        {
            if (!DaVia(Materiais[t]) || NoAlto(Materiais[t]))
                continue;
            (int a, int b, int c) = _t.Triangulo(t);
            for (int k = 0; k < 3; k++)
            {
                int o = _t.Vizinho(t, k);
                if (o < 0 || !DaVia(Materiais[o]) || !NoAlto(Materiais[o]))
                    continue;
                (int u, int w) = k == 0 ? (a, b) : k == 1 ? (b, c) : (c, a);
                if (_alto[u] - _baixo[u] > 1e-4 || _alto[w] - _baixo[w] > 1e-4)
                    yield return (u, w, o);
            }
        }
    }

    /// <summary>Contorno de fora da via (a via fica a esquerda de A-B).</summary>
    public IEnumerable<(int A, int B, MaterialMalha Material)> Contorno()
    {
        for (int t = 0; t < _t.Triangulos; t++)
        {
            if (!DaVia(Materiais[t]))
                continue;
            (int a, int b, int c) = _t.Triangulo(t);
            for (int k = 0; k < 3; k++)
            {
                int o = _t.Vizinho(t, k);
                if (o >= 0 && DaVia(Materiais[o]))
                    continue;
                (int u, int w) = k == 0 ? (a, b) : k == 1 ? (b, c) : (c, a);
                yield return (u, w, Materiais[t]);
            }
        }
    }
}
