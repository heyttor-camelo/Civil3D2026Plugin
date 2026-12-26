using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Elevacoes da rede viaria (C# puro, sem AutoCAD).
//
// 1. Cada eixo tem um greide: o Profile do Civil, o terreno suavizado ou, sem
//    nenhum dos dois, o que os eixos vizinhos impoem.
// 2. Em cada intersecao uma via e a principal: o greide e o caimento dela nao
//    mudam. As outras chegam nela no bordo da pista ou no eixo (coroamento), com
//    a diferenca de greide diluida ao longo da transicao.
// 3. A partir do eixo, a secao da as linhas: pista (com o caimento de cada estaca,
//    ver ViarioSuper), sarjeta, meio-fio, calcada.
// 4. Nas esquinas, o curb return sai com a rampa de uma via e chega com a da outra.
//
// Transicoes e esquinas sao feitas de parabolas, como as curvas verticais do Civil:
// o que se ve no 3D cabe exato num Profile (ViarioPerfis).
// =============================================================================

/// <summary>De onde veio o greide de um eixo.</summary>
internal enum FonteGreide
{
    /// <summary>Sem dado nenhum (rede plana).</summary>
    Nenhuma = 0,

    /// <summary>Ligado aos eixos vizinhos que tem greide.</summary>
    Vizinhos = 1,

    /// <summary>Superficie de terreno, suavizada.</summary>
    Terreno = 2,

    /// <summary>Layout profile do Civil.</summary>
    Civil = 3
}

/// <summary>Greide de um eixo: elevacao por estaca (as curvas verticais ja amostradas).</summary>
internal sealed class Greide
{
    private readonly double[] _s;
    private readonly double[] _z;

    public Greide(IEnumerable<(double S, double Z)> pontos, FonteGreide fonte)
    {
        List<double> s = new(), z = new();
        foreach ((double sp, double zp) in pontos.Where(p => double.IsFinite(p.S) && double.IsFinite(p.Z)).OrderBy(p => p.S))
        {
            if (s.Count > 0 && sp - s[^1] < 1e-6)
                continue;
            s.Add(sp);
            z.Add(zp);
        }

        if (s.Count == 0)
        {
            s.Add(0.0);
            z.Add(0.0);
        }

        _s = s.ToArray();
        _z = z.ToArray();
        Fonte = fonte;
    }

    public FonteGreide Fonte { get; }

    /// <summary>Se o greide veio de projeto ou do terreno (e nao dos vizinhos).</summary>
    public bool Proprio => Fonte is FonteGreide.Civil or FonteGreide.Terreno;

    public IReadOnlyList<double> Estacas => _s;

    /// <summary>Elevacao na estaca; fora das pontas segue a rampa da ponta.</summary>
    public double Em(double s)
    {
        int n = _s.Length;
        if (n == 1)
            return _z[0];
        int i = Array.BinarySearch(_s, s);
        if (i >= 0)
            return _z[i];
        i = Math.Clamp(~i, 1, n - 1);
        double t = (s - _s[i - 1]) / (_s[i] - _s[i - 1]);
        return _z[i - 1] + ((_z[i] - _z[i - 1]) * t);
    }

    /// <summary>
    /// Greide a partir do terreno: amostra o eixo e suaviza (media ponderada de uns 40 m), sem mexer nas pontas.
    /// Onde a superficie nao tem dado, liga os trechos vizinhos. Nulo se ela nao cobre nem dois pontos do eixo.
    /// </summary>
    public static Greide? DoTerreno(Func<double, double?> terreno, double comprimento, bool fechado)
    {
        int n = Math.Clamp((int)Math.Ceiling(comprimento / 4.0), 2, 4000);
        double passo = comprimento / n;
        double[] z = new double[n + 1];
        List<int> com = new();
        for (int i = 0; i <= n; i++)
        {
            if (terreno(i * passo) is double v && double.IsFinite(v))
            {
                z[i] = v;
                com.Add(i);
            }
        }

        if (com.Count < 2)
            return null;
        for (int i = 0; i < com[0]; i++)
            z[i] = z[com[0]];
        for (int i = com[^1] + 1; i <= n; i++)
            z[i] = z[com[^1]];
        for (int k = 0; k + 1 < com.Count; k++)
        {
            for (int i = com[k] + 1; i < com[k + 1]; i++)
                z[i] = z[com[k]] + ((z[com[k + 1]] - z[com[k]]) * (i - com[k]) / (com[k + 1] - com[k]));
        }

        const double sigma = 12.0;
        int meia = Math.Min((int)Math.Ceiling(3.0 * sigma / passo), n);
        double Fora(int i)
        {
            // Espelha pela ponta (mantem a elevacao e a rampa dela); no fechado, da a volta.
            if (i >= 0 && i <= n)
                return z[i];
            if (fechado)
                return z[((i % n) + n) % n];
            return i < 0 ? (2.0 * z[0]) - z[Math.Min(-i, n)] : (2.0 * z[n]) - z[Math.Max((2 * n) - i, 0)];
        }

        List<(double, double)> pontos = new(n + 1);
        for (int i = 0; i <= n; i++)
        {
            double soma = 0, peso = 0;
            for (int k = -meia; k <= meia; k++)
            {
                double w = Math.Exp(-0.5 * (k * passo / sigma) * (k * passo / sigma));
                soma += w * Fora(i + k);
                peso += w;
            }

            pontos.Add((i * passo, soma / peso));
        }

        return new Greide(pontos, FonteGreide.Terreno);
    }

    /// <summary>
    /// Greide lido de um Profile. Onde ele nao cobre o eixo, a rampa da ponta segue por uns 30 m e dali em diante fica
    /// em nivel (esticada ate o fim, ela levaria a via para longe do resto da rede). Nulo com menos de dois pontos.
    /// </summary>
    public static Greide? DoProfile(IEnumerable<(double S, double Z)> pontos, double comprimento)
    {
        const double segue = 30.0;
        Greide g = new(pontos, FonteGreide.Civil);
        if (g._s.Length < 2)
            return null;
        List<(double S, double Z)> todos = g._s.Zip(g._z).ToList();
        (double S, double Z) a = todos[0], b = todos[1], y = todos[^2], z = todos[^1];
        if (a.S > 1.0)
        {
            double d = Math.Min(segue, a.S), nivel = a.Z - ((b.Z - a.Z) / (b.S - a.S) * d);
            todos.Add((a.S - d, nivel));
            todos.Add((a.S - d - 1.0, nivel));
        }

        if (comprimento - z.S > 1.0)
        {
            double d = Math.Min(segue, comprimento - z.S), nivel = z.Z + ((z.Z - y.Z) / (z.S - y.S) * d);
            todos.Add((z.S + d, nivel));
            todos.Add((z.S + d + 1.0, nivel));
        }

        return new Greide(todos, FonteGreide.Civil);
    }
}

/// <summary>Reconhece pelo nome a Surface que serve de terreno.</summary>
internal static class NomeDeTerreno
{
    private static readonly string[] Siglas = { "TN", "EG", "MDT", "DTM", "MNT" };
    private static readonly string[] Palavras =
        { "TERRENO", "NATURAL", "PRIMITIVO", "EXISTENTE", "EXISTING", "TOPOGRAF", "LEVANTAMENTO", "LIDAR", "GROUND", "CADASTRO", "SRTM" };
    private static readonly string[] SiglasDeProjeto = { "FG", "PG", "TOP", "PAV", "VOL", "BOT", "BASE" };
    private static readonly string[] PalavrasDeProjeto =
        { "PROJET", "PROPOS", "DATUM", "PAVIM", "TERRAPLEN", "CORRIDOR", "CORREDOR", "GREIDE", "VOLUME", "ATERRO", "CORTE", "SUBLEITO", "FINISHED", "DESIGN", "VIARIO" };

    /// <summary>2 = nome de terreno, 0 = nao diz (ou diz as duas coisas), -1 = superficie de projeto (nunca escolhida sozinha).</summary>
    public static int Nota(string nome)
    {
        string limpo = new(nome.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToUpperInvariant).ToArray());

        // Siglas so valem inteiras (TN, TN01, TN_R02), nunca no meio de outra palavra.
        List<string> partes = new(System.Text.RegularExpressions.Regex.Matches(limpo, "[A-Z]+").Select(m => m.Value));
        bool projeto = partes.Any(SiglasDeProjeto.Contains) || PalavrasDeProjeto.Any(limpo.Contains);
        bool terreno = partes.Any(Siglas.Contains) || Palavras.Any(limpo.Contains);
        return terreno == projeto ? 0 : terreno ? 2 : -1;
    }
}

/// <summary>Onde o greide da via secundaria encontra a principal.</summary>
internal enum LigacaoNo
{
    /// <summary>O padrao da rede.</summary>
    Padrao = 0,

    /// <summary>No bordo da pista: a secao da principal passa inteira pela intersecao.</summary>
    Bordo = 1,

    /// <summary>No eixo (coroamento) da principal.</summary>
    Eixo = 2
}

/// <summary>Opcoes de uma intersecao (principal vazia = escolha automatica).</summary>
internal sealed record NoRelevo(string Principal, LigacaoNo Ligacao)
{
    public bool Vazio => Principal.Length == 0 && Ligacao == LigacaoNo.Padrao;
}

/// <summary>Caimentos, degraus e ligacao da rede.</summary>
internal sealed class RelevoOpcoes
{
    /// <summary>Caimento da pista, do eixo para o bordo.</summary>
    public double Pista { get; set; } = 0.03;

    /// <summary>Caimento da sarjeta, do bordo da pista para o meio-fio.</summary>
    public double Sarjeta { get; set; } = 0.10;

    /// <summary>Altura do meio-fio na face.</summary>
    public double MeioFio { get; set; } = 0.15;

    /// <summary>Caimento da calcada, do alinhamento para o meio-fio.</summary>
    public double Calcada { get; set; } = 0.02;

    /// <summary>Altura do canteiro e das ilhas acima da pista.</summary>
    public double Canteiro { get; set; } = 0.15;

    public LigacaoNo Ligacao { get; set; } = LigacaoNo.Bordo;

    /// <summary>Comprimento em que a via secundaria volta ao greide dela.</summary>
    public double Transicao { get; set; } = 20.0;

    /// <summary>Surface do terreno: vazio = a que parece ser o terreno, <see cref="SemSuperficie"/> = nenhuma, ou o nome dela.</summary>
    public string Superficie { get; set; } = "";

    public const string SemSuperficie = "-";

    /// <summary>Opcoes por intersecao (chave de NodeInfo).</summary>
    public Dictionary<string, NoRelevo> Nos { get; set; } = new();

    /// <summary>Texto que muda quando qualquer opcao muda.</summary>
    public string Marca() => string.Create(CultureInfo.InvariantCulture, $"{Pista}|{Sarjeta}|{MeioFio}|{Calcada}|{Canteiro}|{Ligacao}|{Transicao}|{Superficie}|") +
        string.Join(";", Nos.OrderBy(n => n.Key, StringComparer.Ordinal).Select(n => $"{n.Key}={n.Value.Principal},{n.Value.Ligacao}"));

    public RelevoOpcoes Clone()
    {
        RelevoOpcoes c = (RelevoOpcoes)MemberwiseClone();
        c.Nos = new Dictionary<string, NoRelevo>(Nos);
        return c;
    }
}

/// <summary>Encontro do greide de uma via com a principal.</summary>
internal sealed class Amarracao
{
    public string Eixo { get; init; } = "";

    /// <summary>Sentido em que a via sai da intersecao (+1 = estacas crescentes).</summary>
    public int Sentido { get; init; }

    public double Estaca { get; init; }

    /// <summary>Estaca da intersecao na via e distancia dela ate o encontro.</summary>
    public double EstacaNo { get; init; }
    public double Distancia { get; init; }

    public V2 Ponto { get; init; }

    /// <summary>Encontro no bordo da pista da principal (falso = no eixo).</summary>
    public bool NoBordo { get; init; }

    /// <summary>Onde na principal: eixo, estaca e lado.</summary>
    public string Principal { get; init; } = "";
    public double EstacaPrincipal { get; init; }
    public int LadoPrincipal { get; init; }

    public double Elevacao { get; set; }

    /// <summary>Quanto o greide da via mudou no encontro.</summary>
    public double Ajuste { get; set; }
}

/// <summary>Como as vias se encontram numa intersecao.</summary>
internal sealed class NoVertical
{
    public int Indice { get; init; }
    public string Chave { get; init; } = "";
    public V2 Ponto { get; init; }

    /// <summary>Via principal e a que continua ela do outro lado (a mesma, quando o eixo passa direto).</summary>
    public string Principal { get; init; } = "";
    public string Par { get; init; } = "";

    /// <summary>Se a principal segue pela intersecao (sem isso so ha ligacao no eixo).</summary>
    public bool Continua { get; init; }

    public LigacaoNo Ligacao { get; init; }
    public List<Amarracao> Amarracoes { get; } = new();

    public bool EhPrincipal(string eixo) => eixo == Principal || (Continua && eixo == Par);
}

/// <summary>
/// Pedaco de uma via dentro da pista da principal: inicio, eixo da principal e fim (na via fechada, sem dar a volta).
/// </summary>
internal readonly record struct Travessia(NoVertical No, double De, double Meio, double Ate);

/// <summary>Volta de uma linha na esquina com as elevacoes (u de 0 a 1 ao longo dela).</summary>
internal sealed class VoltaVertical
{
    public TurnPiece Volta { get; init; } = null!;

    /// <summary>Estacas em que ela encosta nas linhas das duas vias.</summary>
    public double EstacaA { get; init; }
    public double EstacaB { get; init; }

    /// <summary>Elevacoes nas pontas e rampas de saida e de chegada (vezes o comprimento do curb return).</summary>
    public double Z0 { get; init; }
    public double Z1 { get; init; }
    public double M0 { get; init; }
    public double M1 { get; init; }

    /// <summary>Altura do meio-fio nas pontas.</summary>
    public double H0 { get; init; }
    public double H1 { get; init; }

    /// <summary>Metade da curvatura na primeira e na segunda metade da volta.</summary>
    private double Curva0 => (2 * (Z1 - Z0)) - (((3 * M0) + M1) / 2.0);
    private double Curva1 => ((M0 + (3 * M1)) / 2.0) - (2 * (Z1 - Z0));

    /// <summary>Duas curvas verticais seguidas, cada uma com meia volta: sem quebra nas pontas nem no meio.</summary>
    public double Em(double u) =>
        u < 0.5 ? Z0 + (u * (M0 + (u * Curva0))) : Z1 - ((1 - u) * (M1 - ((1 - u) * Curva1)));

    public double Altura(double u) => H0 + ((H1 - H0) * u);

    /// <summary>Ponto baixo no meio da volta (onde a agua para), se houver.</summary>
    public double? PontoBaixo()
    {
        List<double> pontos = new();
        if (Curva0 > 0 && -M0 / (2 * Curva0) is double u0 && u0 <= 0.5)
            pontos.Add(u0);
        if (Curva1 > 0 && M1 / (2 * Curva1) is double u1 && u1 <= 0.5)
            pontos.Add(1 - u1);
        foreach (double u in pontos.Where(u => u > 0.02 && u < 0.98))
        {
            if (Math.Min(Z0, Z1) - Em(u) > 0.003)
                return u;
        }

        return null;
    }
}

internal sealed class ViarioRelevo
{
    private sealed class EixoV
    {
        public AxisInput Axis = null!;
        public Greide Greide = null!;
        public bool Fechado;

        /// <summary>Orientacao do eixo fechado (+1 = anti-horario): a pista cai para fora.</summary>
        public int Giro;

        public SuperDoEixo Super = null!;

        public List<Amarracao> Encontros = new();
    }

    private readonly ViarioResult _rede;
    private readonly RelevoOpcoes _op;
    private readonly Dictionary<string, EixoV> _eixos = new();
    private readonly Dictionary<(string, int, EdgeLevel), List<(double S, int Dir, double Delta)>> _cantos = new();

    private ViarioRelevo(ViarioResult rede, RelevoOpcoes op)
    {
        _rede = rede;
        _op = op;
    }

    public ViarioResult Rede => _rede;

    public RelevoOpcoes Opcoes => _op;

    /// <summary>Uma por no da rede, na mesma ordem.</summary>
    public List<NoVertical> Nos { get; } = new();

    public List<VoltaVertical> Voltas { get; } = new();

    /// <summary>Se algum eixo tem greide de projeto ou de terreno (senao a rede sai plana, na elevacao zero).</summary>
    public bool TemElevacao { get; private set; }

    public Greide GreideDe(string eixo) => _eixos[eixo].Greide;

    // ------------------------------------------------------------------
    // Calculo
    // ------------------------------------------------------------------

    public static ViarioRelevo Calcular(ViarioResult rede, IReadOnlyDictionary<string, Greide>? greides, RelevoOpcoes opcoes)
    {
        ViarioRelevo r = new(rede, opcoes);
        foreach (AxisInput axis in rede.Axes)
        {
            r._eixos[axis.Key] = new EixoV
            {
                Axis = axis,
                Fechado = axis.Path.Closed,
                Giro = axis.Path.Closed ? Orientacao(axis.Path) : 0,
                Super = SuperDoEixo.Calcular(axis, opcoes.Pista),
                Greide = greides is not null && greides.TryGetValue(axis.Key, out Greide? g) ? g : new Greide(Array.Empty<(double, double)>(), FonteGreide.Nenhuma)
            };
        }

        r.TemElevacao = r._eixos.Values.Any(e => e.Greide.Proprio);
        r.EscolherPrincipais();
        r.GreidesDosVizinhos();
        r.Amarrar();
        r.LigarVoltas();
        return r;
    }

    private static int Orientacao(GPath path)
    {
        double area = 0;
        const int n = 48;
        V2 ant = path.PointAt(0), origem = ant;
        for (int i = 1; i <= n; i++)
        {
            V2 p = path.PointAt(path.Length * i / n);
            area += V2.Cross(ant - origem, p - origem);
            ant = p;
        }

        return area >= 0 ? 1 : -1;
    }

    // ------------------------------------------------------------------
    // Via principal
    // ------------------------------------------------------------------

    private static int Hierarquia(string tipo)
    {
        string t = tipo.ToLowerInvariant();
        return t.StartsWith("tr", StringComparison.Ordinal) || t.StartsWith("expr", StringComparison.Ordinal) ? 3
            : t.StartsWith("art", StringComparison.Ordinal) ? 2
            : t.StartsWith("col", StringComparison.Ordinal) ? 1 : 0;
    }

    /// <summary>Direcao em que o ramo sai do no.</summary>
    private V2 Saida(LegInfo ramo)
    {
        GPath path = _eixos[ramo.AxisKey].Axis.Path;
        double s = path.Wrap(ramo.S + (ramo.Dir * 0.05));
        return path.TangentAt(Math.Clamp(s, 0.0, path.Length)) * ramo.Dir;
    }

    /// <summary>
    /// Eixo que continua este do outro lado do no: ele mesmo quando passa direto, ou o que comeca quase em frente
    /// (rua desenhada em pedacos).
    /// </summary>
    private string? Continuacao(NodeInfo no, string eixo, double maxDesvio)
    {
        List<LegInfo> meus = no.Legs.Where(l => l.AxisKey == eixo).ToList();
        if (meus.Count >= 2 || _eixos[eixo].Fechado)
            return eixo;
        if (meus.Count == 0)
            return null;

        V2 d = Saida(meus[0]);
        string? melhor = null;
        double desvio = maxDesvio;
        foreach (LegInfo outro in no.Legs.Where(l => l.AxisKey != eixo && !l.Through))
        {
            V2 o = Saida(outro);
            double giro = Math.Abs(Math.Atan2(V2.Cross(-d, o), V2.Dot(-d, o)));
            if (giro < desvio)
            {
                desvio = giro;
                melhor = outro.AxisKey;
            }
        }

        return melhor;
    }

    private void EscolherPrincipais()
    {
        const double emFrente = 30.0 * Math.PI / 180.0;
        for (int i = 0; i < _rede.Nodes.Count; i++)
        {
            NodeInfo no = _rede.Nodes[i];
            NoRelevo? pedido = _op.Nos.TryGetValue(no.Key, out NoRelevo? p) ? p : null;
            List<string> eixos = no.Legs.Select(l => l.AxisKey).Distinct().ToList();

            string principal;
            string? par;
            if (pedido is not null && eixos.Contains(pedido.Principal))
            {
                principal = pedido.Principal;
                par = Continuacao(no, principal, 2.0 * emFrente);
            }
            else
            {
                (principal, par) = eixos
                    .Select(k => (Eixo: k, Par: Continuacao(no, k, emFrente)))
                    .OrderByDescending(x => _eixos[x.Eixo].Fechado)
                    .ThenByDescending(x => x.Par is not null)
                    .ThenByDescending(x => Hierarquia(_eixos[x.Eixo].Axis.Section.Tipo))
                    .ThenByDescending(x => Math.Round(_eixos[x.Eixo].Axis.Section.Pista + _eixos[x.Eixo].Axis.Section.Canteiro, 2))
                    .ThenByDescending(x => x.Par == x.Eixo)
                    .ThenByDescending(x => Math.Round(_eixos[x.Eixo].Axis.Path.Length, 1))
                    .ThenBy(x => x.Eixo, StringComparer.Ordinal)
                    .First();
            }

            LigacaoNo ligacao = pedido is not null && pedido.Ligacao != LigacaoNo.Padrao ? pedido.Ligacao : _op.Ligacao;
            bool secundaria = eixos.Any(k => k != principal && k != par);
            if (par is null || !secundaria || ligacao == LigacaoNo.Padrao)
                ligacao = LigacaoNo.Eixo;
            Nos.Add(new NoVertical
            {
                Indice = i, Chave = no.Key, Ponto = no.Point, Principal = principal, Par = par ?? principal,
                Continua = par is not null, Ligacao = ligacao
            });
        }
    }

    // ------------------------------------------------------------------
    // Greide sem dado: o que os vizinhos impoem
    // ------------------------------------------------------------------

    private void GreidesDosVizinhos()
    {
        if (!TemElevacao)
            return;

        // De vizinho em vizinho: cada volta liga os eixos sem greide que tocam um que ja tem.
        while (true)
        {
            Dictionary<string, List<(double S, double Z)>> novos = new();
            foreach (NodeInfo no in _rede.Nodes)
            {
                double soma = 0;
                int n = 0;
                foreach (LegInfo ramo in no.Legs.DistinctBy(l => l.AxisKey))
                {
                    EixoV e = _eixos[ramo.AxisKey];
                    if (e.Greide.Fonte == FonteGreide.Nenhuma)
                        continue;
                    soma += e.Greide.Em(ramo.S);
                    n++;
                }

                if (n == 0)
                    continue;
                foreach (LegInfo ramo in no.Legs.DistinctBy(l => l.AxisKey))
                {
                    if (_eixos[ramo.AxisKey].Greide.Fonte != FonteGreide.Nenhuma)
                        continue;
                    if (!novos.TryGetValue(ramo.AxisKey, out List<(double, double)>? lista))
                        novos[ramo.AxisKey] = lista = new List<(double, double)>();
                    lista.Add((ramo.S, soma / n));
                }
            }

            if (novos.Count == 0)
                return;
            foreach ((string eixo, List<(double S, double Z)> pontos) in novos)
            {
                EixoV e = _eixos[eixo];
                double fim = e.Axis.Path.Length;
                List<(double S, double Z)> ordem = pontos.OrderBy(x => x.S).ToList();
                if (e.Fechado)
                {
                    ordem.Insert(0, (ordem[^1].S - fim, ordem[^1].Z));
                    ordem.Add((ordem[1].S + fim, ordem[1].Z));
                }
                else
                {
                    // Pontas soltas: em nivel.
                    ordem.Insert(0, (Math.Min(0.0, ordem[0].S - 1.0), ordem[0].Z));
                    ordem.Add((Math.Max(fim, ordem[^1].S + 1.0), ordem[^1].Z));
                }

                e.Greide = new Greide(ordem, FonteGreide.Vizinhos);
            }
        }
    }

    // ------------------------------------------------------------------
    // Encontro dos greides
    // ------------------------------------------------------------------

    private IEnumerable<string> VigasDe(NoVertical no) =>
        no.Par == no.Principal ? new[] { no.Principal } : new[] { no.Principal, no.Par };

    /// <summary>Distancia do ponto ao bordo da pista da principal (negativa = dentro dela).</summary>
    private (double D, string Eixo, double S, int Lado) Faixa(NoVertical no, V2 p)
    {
        (double D, string Eixo, double S, int Lado) melhor = (double.MaxValue, "", 0, 1);
        foreach (string k in VigasDe(no))
        {
            GPath path = _eixos[k].Axis.Path;
            (double s, V2 q, double dist) = path.Project(p);
            int lado = V2.Cross(path.TangentAt(s), p - q) >= 0 ? 1 : -1;
            double d = dist - Math.Abs(Afastamento(k, lado, EdgeLevel.Pista, s));
            if (d < melhor.D)
                melhor = (d, k, s, lado);
        }

        return melhor;
    }

    private double Afastamento(string eixo, int lado, EdgeLevel level, double s) =>
        _rede.Offsets.TryGetValue((eixo, lado, level), out Func<double, double>? f)
            ? f(Math.Clamp(s, 0.0, _eixos[eixo].Axis.Path.Length))
            : lado * _eixos[eixo].Axis.Section.EdgeOffset(level, lado);

    /// <summary>Lugar em planta de uma linha da secao numa estaca.</summary>
    public V2 Lugar(string eixo, int lado, EdgeLevel level, double s)
    {
        GPath path = _eixos[eixo].Axis.Path;
        s = path.Wrap(s);
        return path.PointAt(s) + (path.TangentAt(s).Left * (lado * Math.Abs(Afastamento(eixo, lado, level, s))));
    }

    private void Amarrar()
    {
        // Estacas dos nos em cada eixo: o encontro nao passa do no vizinho.
        Dictionary<string, List<double>> nos = new();
        foreach (NodeInfo no in _rede.Nodes)
        {
            foreach (LegInfo ramo in no.Legs)
            {
                if (!nos.TryGetValue(ramo.AxisKey, out List<double>? lista))
                    nos[ramo.AxisKey] = lista = new List<double>();
                lista.Add(ramo.S);
            }
        }

        foreach (NoVertical v in Nos)
        {
            NodeInfo no = _rede.Nodes[v.Indice];
            foreach (LegInfo ramo in no.Legs)
            {
                if (ramo.AxisKey == v.Principal)
                    continue;
                Amarracao? a = null;
                if (v.Ligacao == LigacaoNo.Bordo && ramo.AxisKey != v.Par)
                    a = NoBordo(v, ramo, nos[ramo.AxisKey]);
                a ??= NoEixo(v, ramo);
                v.Amarracoes.Add(a);
                _eixos[ramo.AxisKey].Encontros.Add(a);
            }
        }

        foreach (EixoV e in _eixos.Values)
            e.Encontros.Sort((x, y) => x.Estaca != y.Estaca ? x.Estaca.CompareTo(y.Estaca) : x.Sentido.CompareTo(y.Sentido));

        // O greide de uma via muda o encontro das que chegam nela: repete ate parar de mudar.
        for (int volta = 0; volta < 12; volta++)
        {
            double maior = 0;
            foreach (NoVertical v in Nos)
            {
                foreach (Amarracao a in v.Amarracoes)
                {
                    double z = a.NoBordo
                        ? Linha(a.Principal, a.LadoPrincipal, EdgeLevel.Pista, a.EstacaPrincipal)
                        : Eixo(a.Principal, a.EstacaPrincipal);
                    double ajuste = z - _eixos[a.Eixo].Greide.Em(a.Estaca);
                    maior = Math.Max(maior, Math.Abs(ajuste - a.Ajuste));
                    a.Elevacao = z;
                    a.Ajuste = ajuste;
                }
            }

            if (maior < 2e-4)
                break;
        }
    }

    private Amarracao NoEixo(NoVertical v, LegInfo ramo)
    {
        double s = _eixos[v.Principal].Axis.Path.Project(v.Ponto).S;
        return new Amarracao
        {
            Eixo = ramo.AxisKey, Sentido = ramo.Dir, Estaca = ramo.S, EstacaNo = ramo.S, Ponto = v.Ponto, NoBordo = false,
            Principal = v.Principal, EstacaPrincipal = s
        };
    }

    /// <summary>Onde o eixo da via sai da pista da principal.</summary>
    private Amarracao? NoBordo(NoVertical v, LegInfo ramo, List<double> nos)
    {
        EixoV e = _eixos[ramo.AxisKey];
        GPath path = e.Axis.Path;
        double livre = e.Fechado
            ? path.Length / 2.0
            : ramo.Dir > 0
                ? nos.Where(s => s > ramo.S + 0.1).DefaultIfEmpty(path.Length).Min() - ramo.S
                : ramo.S - nos.Where(s => s < ramo.S - 0.1).DefaultIfEmpty(0.0).Max();
        livre = Math.Min(livre, 120.0);

        V2 Em(double u) => path.PointAt(path.Wrap(ramo.S + (ramo.Dir * u)));
        double a = 0, b = -1;
        for (double u = 0.5; u <= livre; u += 0.5)
        {
            if (Faixa(v, Em(u)).D > 0)
            {
                b = u;
                break;
            }

            a = u;
        }

        if (b < 0)
            return null;
        for (int i = 0; i < 40 && b - a > 1e-6; i++)
        {
            double m = (a + b) / 2.0;
            if (Faixa(v, Em(m)).D > 0)
                b = m;
            else
                a = m;
        }

        V2 p = Em(b);
        (_, string principal, double s, int lado) = Faixa(v, p);
        return new Amarracao
        {
            Eixo = ramo.AxisKey, Sentido = ramo.Dir, Estaca = path.Wrap(ramo.S + (ramo.Dir * b)), EstacaNo = ramo.S, Distancia = b, Ponto = p, NoBordo = true,
            Principal = principal, EstacaPrincipal = s, LadoPrincipal = lado
        };
    }

    // ------------------------------------------------------------------
    // Elevacoes
    // ------------------------------------------------------------------

    /// <summary>
    /// Peso da diferenca de greide: 1 no encontro, 0 no fim da transicao, sem quebra nas pontas. Sao duas parabolas, como
    /// duas curvas verticais seguidas com meia transicao cada.
    /// </summary>
    private static double Peso(double u) => u <= 0 ? 1.0 : u >= 1 ? 0.0 : u < 0.5 ? 1.0 - (2.0 * u * u) : 2.0 * (1.0 - u) * (1.0 - u);

    /// <summary>Elevacao do eixo (greide com os encontros).</summary>
    public double Eixo(string eixo, double s)
    {
        EixoV e = _eixos[eixo];
        s = e.Axis.Path.Wrap(s);
        return e.Greide.Em(s) + Correcao(e, s);
    }

    /// <summary>Quanto o eixo se afasta do greide dele por causa dos encontros.</summary>
    public double Ajuste(string eixo, double s) => Correcao(_eixos[eixo], _eixos[eixo].Axis.Path.Wrap(s));

    /// <summary>Trecho do eixo entre dois encontros vizinhos, com as estacas deles sem dar a volta (nulo = dali ate a ponta).</summary>
    private readonly record struct Vao(Amarracao? P, Amarracao? Q, double Sp, double Sq);

    /// <summary>Vao que termina no encontro dado (o numero de encontros = o que vem depois do ultimo).</summary>
    private static Vao VaoAntes(EixoV e, int encontro)
    {
        List<Amarracao> lista = e.Encontros;
        int n = lista.Count;
        double volta = e.Axis.Path.Length;
        Amarracao? p = encontro > 0 ? lista[encontro - 1] : e.Fechado ? lista[n - 1] : null;
        Amarracao? q = encontro < n ? lista[encontro] : e.Fechado ? lista[0] : null;
        return new Vao(p, q, p is null ? 0 : p.Estaca - (encontro > 0 ? 0 : volta), q is null ? 0 : q.Estaca + (encontro < n ? 0 : volta));
    }

    /// <summary>
    /// Transicoes do vao, depois do primeiro encontro e antes do segundo. As duas zero: dentro da intersecao, ou sem greide
    /// proprio, a diferenca vai reta de um encontro ao outro.
    /// </summary>
    private (double DepoisDeP, double AntesDeQ) Transicoes(EixoV e, Vao v)
    {
        if (!e.Greide.Proprio)
            return (0, 0);
        double t = Math.Max(_op.Transicao, 0.5);
        if (v.P is null)
            return (0, v.Q!.Sentido < 0 ? t : 0);
        if (v.Q is null)
            return (v.P.Sentido > 0 ? t : 0, 0);
        t = Math.Min(t, v.Sq - v.Sp);
        return v.P.Sentido > 0 && v.Q.Sentido < 0 && t > 1e-6 ? (t, t) : (0, 0);
    }

    private double Correcao(EixoV e, double s)
    {
        int n = e.Encontros.Count, depois = 0;
        if (n == 0)
            return 0.0;
        while (depois < n && e.Encontros[depois].Estaca <= s)
            depois++;

        Vao v = VaoAntes(e, depois);
        (double aposP, double antesQ) = Transicoes(e, v);
        if (aposP > 0 || antesQ > 0)
        {
            return (aposP > 0 ? v.P!.Ajuste * Peso((s - v.Sp) / aposP) : 0.0) +
                   (antesQ > 0 ? v.Q!.Ajuste * Peso((v.Sq - s) / antesQ) : 0.0);
        }

        if (v.P is null)
            return v.Q!.Ajuste;
        double vao = v.Sq - v.Sp;
        return v.Q is null || vao < 1e-6 ? v.P.Ajuste : v.P.Ajuste + ((v.Q.Ajuste - v.P.Ajuste) * (s - v.Sp) / vao);
    }

    /// <summary>Estacas em que <see cref="Ajuste"/> muda de formula: entre duas seguidas ele e uma reta ou uma parabola.</summary>
    public List<double> Quebras(string eixo)
    {
        EixoV e = _eixos[eixo];
        List<double> estacas = new();
        for (int i = 0; e.Encontros.Count > 0 && i <= e.Encontros.Count; i++)
        {
            Vao v = VaoAntes(e, i);
            (double aposP, double antesQ) = Transicoes(e, v);
            if (v.P is not null)
                estacas.AddRange(new[] { v.Sp, v.Sp + (aposP / 2.0), v.Sp + aposP });
            if (v.Q is not null)
                estacas.AddRange(new[] { v.Sq, v.Sq - (antesQ / 2.0), v.Sq - antesQ });
        }

        double fim = e.Axis.Path.Length;
        return estacas.Select(s => e.Fechado ? e.Axis.Path.Wrap(s) : s).Where(s => s > 0 && s < fim).Distinct().OrderBy(s => s).ToList();
    }

    /// <summary>Pedacos do eixo dentro da pista das principais (ligacao no bordo): ali vale a secao delas.</summary>
    public List<Travessia> Travessias(string eixo)
    {
        EixoV e = _eixos[eixo];
        List<Travessia> lista = new();
        foreach (NoVertical no in Nos)
        {
            foreach (IGrouping<double, Amarracao> aqui in no.Amarracoes.Where(a => a.Eixo == eixo).GroupBy(a => a.EstacaNo).Where(g => g.Any(a => a.NoBordo)))
            {
                Amarracao? antes = aqui.FirstOrDefault(a => a.Sentido < 0), depois = aqui.FirstOrDefault(a => a.Sentido > 0);

                // Sem ramo de um lado, a via acaba ali: a sobra dela tambem esta na pista da principal.
                lista.Add(new Travessia(no, antes is not null ? aqui.Key - antes.Distancia : e.Fechado ? aqui.Key : 0.0, aqui.Key,
                    depois is not null ? aqui.Key + depois.Distancia : e.Fechado ? aqui.Key : e.Axis.Path.Length));
            }
        }

        return lista;
    }

    /// <summary>Elevacao da pista da principal num ponto dela dentro da intersecao.</summary>
    public double NaPrincipal(NoVertical no, V2 p)
    {
        (_, string eixo, double s, int lado) = Faixa(no, p);
        return Eixo(eixo, s) - (Caimento(_eixos[eixo], lado, s) * V2.Dist(p, _eixos[eixo].Axis.Path.PointAt(s)));
    }

    /// <summary>Superelevacao de um eixo, com as estacas em que o caimento dele muda.</summary>
    public SuperDoEixo Super(string eixo) => _eixos[eixo].Super;

    /// <summary>Caimento da pista de um eixo para o lado dado (+1 = esquerda; positivo = desce do eixo para o bordo).</summary>
    public double Caimento(string eixo, int lado, double s) => Caimento(_eixos[eixo], lado, s);

    /// <summary>Caimento da pista para o lado dado (positivo = desce do eixo para o bordo). Rotatoria: cai para fora.</summary>
    private double Caimento(EixoV e, int lado, double s) =>
        e.Giro != 0 ? lado == e.Giro ? -_op.Pista : _op.Pista : e.Super.Caimento(lado, s);

    /// <summary>Altura do meio-fio do lado dado (0 = sem meio-fio).</summary>
    public double AlturaMeioFio(string eixo, int lado) =>
        _eixos[eixo].Axis.Section.MeioFioEm(lado) > 1e-3 ? _op.MeioFio : 0.0;

    /// <summary>
    /// Elevacao de uma linha da secao. A face do meio-fio sai no pe (fundo da sarjeta); costas e alinhamento, no topo.
    /// </summary>
    public double Linha(string eixo, int lado, EdgeLevel level, double s)
    {
        EixoV e = _eixos[eixo];
        RoadSection sec = e.Axis.Section;
        double z = Eixo(eixo, s) - (Caimento(e, lado, s) * Math.Abs(Afastamento(eixo, lado, EdgeLevel.Pista, s)));
        if (level >= EdgeLevel.FaceMF)
            z -= _op.Sarjeta * sec.SarjetaEm(lado);
        if (level >= EdgeLevel.CostasMF)
            z += AlturaMeioFio(eixo, lado);
        if (level >= EdgeLevel.Alinhamento)
            z += _op.Calcada * sec.CalcadaEm(lado);

        if (_cantos.TryGetValue((eixo, lado, level), out List<(double S, int Dir, double Delta)>? cantos))
        {
            foreach ((double sc, int dir, double delta) in cantos)
            {
                double u = (s - sc) * dir;
                if (u < 6.0)
                    z += delta * Peso(u / 6.0);
            }
        }

        return z;
    }

    /// <summary>Estaca do eixo em frente a um ponto que esta na linha dada.</summary>
    public double Estaca(string eixo, int lado, EdgeLevel level, V2 p)
    {
        GPath path = _eixos[eixo].Axis.Path;
        (double s, _, double dist) = path.Project(p);
        double esperado = Math.Abs(Afastamento(eixo, lado, level, s));
        if (dist > esperado - 0.05)
            return s;

        // Outro pedaco do mesmo eixo passa mais perto (alca, retorno): procura o que tem a distancia certa.
        double melhor = double.MaxValue;
        for (int i = 0; i < path.Segs.Count; i++)
        {
            (double t, V2 q, double d) = path.Segs[i].Closest(p);
            double si = path.SAt(i, t);
            double erro = Math.Abs(d - Math.Abs(Afastamento(eixo, lado, level, si)));
            if (V2.Cross(path.Segs[i].TangentAt(t), p - q) * lado < 0)
                erro += 1.0;
            if (erro < melhor - 1e-9)
            {
                melhor = erro;
                s = si;
            }
        }

        return s;
    }

    // ------------------------------------------------------------------
    // Esquinas
    // ------------------------------------------------------------------

    private void LigarVoltas()
    {
        // Cantos vivos: as linhas das duas vias se encontram num ponto so, com uma elevacao so.
        foreach (TurnPiece t in _rede.Turns.Where(t => t.Seg is null))
        {
            double sa = Estaca(t.AxisA, t.SideA, t.Level, t.Point), sb = Estaca(t.AxisB, t.SideB, t.Level, t.Point);
            double za = Linha(t.AxisA, t.SideA, t.Level, sa), zb = Linha(t.AxisB, t.SideB, t.Level, sb);
            NoVertical no = Nos[t.Node];
            bool pa = no.EhPrincipal(t.AxisA), pb = no.EhPrincipal(t.AxisB);
            double z = pa == pb ? (za + zb) / 2.0 : pa ? za : zb;
            Canto(t.AxisA, t.SideA, t.Level, sa, t.DirA, z - za);
            Canto(t.AxisB, t.SideB, t.Level, sb, t.DirB, z - zb);
        }

        foreach (IGrouping<(int, string), TurnPiece> esquina in _rede.Turns.Where(t => t.Seg is not null).GroupBy(t => (t.Node, t.Key)))
        {
            // As rampas das pontas vem da face do meio-fio; as outras linhas acompanham (o degrau nao varia).
            TurnPiece guia = esquina.OrderBy(t => Math.Abs((int)t.Level - (int)EdgeLevel.FaceMF)).First();
            double comprimento = guia.Seg!.Length;
            (double m0, double m1) = Rampas(guia);
            foreach (TurnPiece t in esquina)
            {
                double sa = Estaca(t.AxisA, t.SideA, t.Level, t.Seg!.A), sb = Estaca(t.AxisB, t.SideB, t.Level, t.Seg.B);
                double z0 = Linha(t.AxisA, t.SideA, t.Level, sa), z1 = Linha(t.AxisB, t.SideB, t.Level, sb);
                bool reta = !t.Seg.IsArc;
                Voltas.Add(new VoltaVertical
                {
                    Volta = t, EstacaA = sa, EstacaB = sb, Z0 = z0, Z1 = z1,
                    M0 = reta ? z1 - z0 : m0 * comprimento, M1 = reta ? z1 - z0 : m1 * comprimento,
                    H0 = AlturaMeioFio(t.AxisA, t.SideA), H1 = AlturaMeioFio(t.AxisB, t.SideB)
                });
            }
        }
    }

    private void Canto(string eixo, int lado, EdgeLevel level, double s, int dir, double delta)
    {
        if (Math.Abs(delta) < 1e-6)
            return;
        if (!_cantos.TryGetValue((eixo, lado, level), out List<(double, int, double)>? lista))
            _cantos[(eixo, lado, level)] = lista = new List<(double, int, double)>();
        lista.Add((s, dir, delta));
    }

    /// <summary>Rampas da linha nas duas pontas da volta, no sentido dela (chega pela via A, sai pela B).</summary>
    private (double M0, double M1) Rampas(TurnPiece t)
    {
        double Para(string eixo, int lado, int dir, V2 p)
        {
            double s = Estaca(eixo, lado, t.Level, p);
            const double d = 0.5;
            return (Linha(eixo, lado, t.Level, s + (dir * d)) - Linha(eixo, lado, t.Level, s)) / d;
        }

        return (-Para(t.AxisA, t.SideA, t.DirA, t.Seg!.A), Para(t.AxisB, t.SideB, t.DirB, t.Seg.B));
    }

    /// <summary>
    /// Maior rampa da via na chegada (do encontro ate o fim da transicao), com o sinal de quem se afasta da principal:
    /// positiva = sobe.
    /// </summary>
    public double RampaDeChegada(Amarracao a)
    {
        GPath path = _eixos[a.Eixo].Axis.Path;
        double livre = path.Closed ? path.Length / 2.0 : a.Sentido > 0 ? path.Length - a.Estaca : a.Estaca;
        int n = (int)Math.Max(1, Math.Min(_op.Transicao, livre) / 2.0);
        double maior = 0, antes = Eixo(a.Eixo, a.Estaca), passo = Math.Min(2.0, livre / n);
        for (int i = 1; i <= n; i++)
        {
            double z = Eixo(a.Eixo, a.Estaca + (a.Sentido * passo * i)), rampa = passo < 1e-3 ? 0 : (z - antes) / passo;
            if (Math.Abs(rampa) > Math.Abs(maior))
                maior = rampa;
            antes = z;
        }

        return maior;
    }
}
