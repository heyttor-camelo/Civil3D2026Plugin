using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Superelevacao das curvas do eixo (C# puro, sem AutoCAD).
//
// A taxa fica gravada no eixo como um elemento preso a curva: o lado que sobe sai
// da propria curva. A secao gira em torno do eixo: o lado de fora vai em linha
// reta do caimento normal ate a taxa cheia; o de dentro so acompanha depois que
// os dois lados ficam no mesmo plano (Reverse crown).
//
// Aqui caimento positivo desce do eixo para o bordo, como no relevo. Para o
// usuario e para o Civil o sinal e o contrario (-3% = desce).
// =============================================================================

/// <summary>Curva do eixo: um arco, ou arcos seguidos para o mesmo lado (o raio e o menor deles).</summary>
/// <param name="Giro">+1 = para a esquerda, -1 = para a direita.</param>
internal sealed record CurvaDoEixo(double S0, double S1, double Raio, int Giro)
{
    public double Comprimento => S1 - S0;

    public double Meio => (S0 + S1) / 2.0;

    /// <summary>Lado de fora da curva, o que sobe (+1 = esquerda do eixo).</summary>
    public int Fora => -Giro;
}

/// <summary>Transicao numa ponta da curva (m): o pedaco antes dela e o pedaco dentro dela ate a taxa cheia.</summary>
internal readonly record struct TransicaoSuper(double Fora, double Dentro)
{
    public double Comprimento => Fora + Dentro;
}

/// <summary>Estacas em que o caimento muda, com os nomes do Civil.</summary>
internal enum EstacaCritica
{
    EndNormalCrown,
    LevelCrown,
    ReverseCrown,
    BeginFullSuper,
    EndFullSuper,
    BeginNormalCrown
}

/// <summary>Caimento dos dois lados numa estaca (positivo = desce do eixo para o bordo).</summary>
internal readonly record struct EstacaSuper(double S, EstacaCritica Tipo, double Esquerda, double Direita)
{
    public double Em(int lado) => lado > 0 ? Esquerda : Direita;

    public string Nome => Tipo switch
    {
        EstacaCritica.EndNormalCrown => "End normal crown",
        EstacaCritica.LevelCrown => "Level crown",
        EstacaCritica.ReverseCrown => "Reverse crown",
        EstacaCritica.BeginFullSuper => "Begin full super",
        EstacaCritica.EndFullSuper => "End full super",
        _ => "Begin normal crown"
    };
}

/// <summary>Superelevacao de uma curva com a transicao ja resolvida.</summary>
internal sealed record SuperDaCurva(AxisEvent Evento, CurvaDoEixo Curva, TransicaoSuper Entrada, TransicaoSuper Saida)
{
    public double Taxa => Evento.Taxa;

    /// <summary>Onde a secao sai do caimento normal e onde volta a ele (dentro da transicao da vizinha, quando elas se emendam).</summary>
    public double Inicio => Curva.S0 - Entrada.Fora;
    public double Fim => Curva.S1 + Saida.Fora;

    /// <summary>Trecho com a taxa cheia.</summary>
    public double CheiaDe => Curva.S0 + Entrada.Dentro;
    public double CheiaAte => Curva.S1 - Saida.Dentro;
}

/// <summary>Superelevacao de um eixo inteiro: o caimento de cada lado em qualquer estaca.</summary>
internal sealed class SuperDoEixo
{
    private readonly double _normal;

    private SuperDoEixo(double normal, IReadOnlyList<SuperDaCurva> curvas, IReadOnlyList<EstacaSuper> estacas, IReadOnlyList<AxisEvent> soltas)
    {
        _normal = normal;
        Curvas = curvas;
        Estacas = estacas;
        Soltas = soltas;
    }

    /// <summary>Curvas superelevadas, em ordem de estaca.</summary>
    public IReadOnlyList<SuperDaCurva> Curvas { get; }

    /// <summary>Estacas em que o caimento muda, em ordem; entre duas seguidas ele varia em linha reta.</summary>
    public IReadOnlyList<EstacaSuper> Estacas { get; }

    /// <summary>Elementos gravados que ficaram sem curva.</summary>
    public IReadOnlyList<AxisEvent> Soltas { get; }

    /// <summary>Caimento para o lado dado (+1 = esquerda; positivo = desce do eixo para o bordo).</summary>
    public double Caimento(int lado, double s)
    {
        if (Estacas.Count == 0)
            return _normal;
        int depois = 0, fim = Estacas.Count;
        while (depois < fim)
        {
            int meio = (depois + fim) / 2;
            if (Estacas[meio].S <= s)
                depois = meio + 1;
            else
                fim = meio;
        }

        if (depois == 0 || depois == Estacas.Count)
            return Estacas[Math.Max(depois - 1, 0)].Em(lado);
        EstacaSuper a = Estacas[depois - 1], b = Estacas[depois];
        return a.Em(lado) + ((b.Em(lado) - a.Em(lado)) * (s - a.S) / (b.S - a.S));
    }

    /// <summary>Se a secao em alguma estaca do trecho nao e a de caimento normal.</summary>
    public bool Muda(double de, double ate) => Curvas.Any(c => c.Inicio < ate && c.Fim > de);

    /// <param name="normal">Caimento da pista fora das curvas superelevadas.</param>
    public static SuperDoEixo Calcular(AxisInput axis, double normal)
    {
        List<AxisEvent> eventos = axis.Events.Where(e => e.Kind == AxisEventKind.Superelevacao).ToList();
        if (eventos.Count == 0)
            return new SuperDoEixo(normal, Array.Empty<SuperDaCurva>(), Array.Empty<EstacaSuper>(), eventos);

        List<CurvaDoEixo> todas = ViarioSuper.Curvas(axis.Path);
        Dictionary<CurvaDoEixo, AxisEvent> presas = ViarioSuper.Prender(eventos, todas);
        List<SuperDaCurva> curvas = new();
        double largura = axis.Section.EdgeOffset(EdgeLevel.Pista);
        for (int i = 0; i < todas.Count; i++)
        {
            if (!presas.TryGetValue(todas[i], out AxisEvent? ev))
                continue;

            // A transicao nao entra na curva vizinha nem passa da ponta do eixo.
            CurvaDoEixo c = todas[i];
            CurvaDoEixo? antes = i > 0 ? todas[i - 1] : null, depois = i + 1 < todas.Count ? todas[i + 1] : null;
            TransicaoSuper Ponta(TransicaoSuper? pedida, double reta, CurvaDoEixo? vizinha)
            {
                TransicaoSuper t = pedida ?? ViarioSuper.Automatica(ev.Taxa, normal, largura, axis.Section.Velocidade, c.Comprimento, reta,
                    vizinha is not null && presas.ContainsKey(vizinha));
                double fora = Math.Clamp(t.Fora, 0, reta), dentro = Math.Clamp(t.Dentro, 0, c.Comprimento / 2.0);

                // Sem comprimento nenhum a secao daria um salto; na ponta do eixo nao ha o que saltar.
                if (reta > 0.01 && fora + dentro < ViarioSuper.Minima)
                    dentro = Math.Min(ViarioSuper.Minima - fora, c.Comprimento / 2.0);
                return new TransicaoSuper(fora, dentro);
            }

            curvas.Add(new SuperDaCurva(ev, c, Ponta(ev.Entrada, c.S0 - (antes?.S1 ?? 0), antes), Ponta(ev.Saida, (depois?.S0 ?? axis.Path.Length) - c.S1, depois)));
        }

        return new SuperDoEixo(normal, curvas, Emendar(curvas, normal), eventos.Except(presas.Values).ToList());
    }

    private static List<EstacaSuper> Emendar(List<SuperDaCurva> curvas, double normal)
    {
        List<EstacaSuper> estacas = new();
        void Junta(double s, EstacaCritica tipo, int fora, double externo, double interno)
        {
            if (estacas.Count == 0 || s - estacas[^1].S > 0.01)
                estacas.Add(new EstacaSuper(s, tipo, fora > 0 ? externo : interno, fora > 0 ? interno : externo));
        }

        for (int i = 0; i < curvas.Count; i++)
        {
            SuperDaCurva c = curvas[i];
            int fora = c.Curva.Fora;
            double e = c.Taxa, interno = Math.Max(normal, e), de = c.CheiaDe, ate = c.CheiaAte;
            bool emendaAntes = i > 0 && curvas[i - 1].Fim > c.Inicio, emendaDepois = i + 1 < curvas.Count && c.Fim > curvas[i + 1].Inicio;

            // Curvas coladas com a taxa cheia ate a ponta: cada uma cede um pouco.
            if (emendaAntes && de - curvas[i - 1].CheiaAte < ViarioSuper.Minima)
                de = Math.Min(de + (ViarioSuper.Minima / 2.0), Math.Max(c.Curva.Meio, de));
            if (emendaDepois && curvas[i + 1].CheiaDe - ate < ViarioSuper.Minima)
                ate = Math.Max(ate - (ViarioSuper.Minima / 2.0), Math.Min(c.Curva.Meio, ate));

            // Do caimento normal ate a taxa, o lado de fora passa pelo nivel e depois pelo plano do outro lado.
            double nivel = normal + e > 1e-9 ? normal / (normal + e) : 1;
            if (!emendaAntes)
            {
                double comprimento = de - c.Inicio;
                if (comprimento > 0.01)
                    Junta(c.Inicio, EstacaCritica.EndNormalCrown, fora, normal, normal);
                if (e > 1e-9 && comprimento > 0.01)
                    Junta(c.Inicio + (comprimento * nivel), EstacaCritica.LevelCrown, fora, 0, normal);
                if (e > normal + 1e-9 && comprimento > 0.01)
                    Junta(c.Inicio + (2 * comprimento * nivel), EstacaCritica.ReverseCrown, fora, -normal, normal);
            }

            Fechar(de);
            Junta(de, EstacaCritica.BeginFullSuper, fora, -e, interno);
            Junta(ate, EstacaCritica.EndFullSuper, fora, -e, interno);
            if (!emendaDepois)
            {
                double comprimento = c.Fim - ate;
                if (comprimento <= 0.01)
                    continue;
                if (e > normal + 1e-9)
                    Junta(c.Fim - (2 * comprimento * nivel), EstacaCritica.ReverseCrown, fora, -normal, normal);
                if (e > 1e-9)
                    Junta(c.Fim - (comprimento * nivel), EstacaCritica.LevelCrown, fora, 0, normal);
                Fechar(c.Fim);
                Junta(c.Fim, EstacaCritica.BeginNormalCrown, fora, normal, normal);
            }
        }

        return estacas;

        // A estaca que fecha o trecho vale mais que uma do meio dele a um centimetro dela.
        void Fechar(double s)
        {
            while (estacas.Count > 0 && s - estacas[^1].S <= 0.01 && estacas[^1].Tipo is EstacaCritica.LevelCrown or EstacaCritica.ReverseCrown)
                estacas.RemoveAt(estacas.Count - 1);
        }
    }
}

/// <summary>Curva de uma via com a superelevacao que ela tem (nula = nenhuma), para mostrar e mudar.</summary>
internal sealed record CurvaPega(AxisInput Eixo, CurvaDoEixo Curva, SuperDaCurva? Super, double Normal)
{
    public AxisEvent? Gravado => Super?.Evento;

    /// <summary>Taxa que a curva pede (0 = o caimento normal basta).</summary>
    public double Pedida => ViarioSuper.Recomendada(Curva.Raio, Eixo.Section, Normal);

    /// <summary>A taxa gravada ou, sem nenhuma, a que se propoe para ela.</summary>
    public double Taxa => Super?.Taxa ?? Math.Max(Pedida, Normal);
}

/// <summary>Estacas da transicao que se arrastam.</summary>
internal enum PontaSuper
{
    Inicio,
    CheiaDe,
    CheiaAte,
    Fim
}

internal static class ViarioSuper
{
    /// <summary>Menor transicao entre duas secoes diferentes (m).</summary>
    public const double Minima = 2.0;

    /// <summary>Maior taxa aceita.</summary>
    public const double TaxaMaxima = 0.12;

    /// <summary>Passo da taxa quando ela e arrastada.</summary>
    public const double Passo = 0.005;

    /// <summary>Ate onde a curva pode andar com a superelevacao presa nela (m), como nos outros elementos do eixo.</summary>
    private const double Alcance = 60.0;

    // ------------------------------------------------------------------
    // Curvas
    // ------------------------------------------------------------------

    /// <summary>
    /// Curvas do eixo em ordem de estaca. Arcos seguidos para o mesmo lado, colados ou com ate 5 m de reta entre eles, sao
    /// uma curva so. Eixo fechado nao tem nenhuma: a rotatoria ja cai para fora.
    /// </summary>
    public static List<CurvaDoEixo> Curvas(GPath path)
    {
        const double junta = 5.0, minimo = 2.0, giro = 2.0 * Math.PI / 180.0;
        List<(CurvaDoEixo Curva, double Deflexao)> curvas = new();
        if (path.Closed)
            return new List<CurvaDoEixo>();
        for (int i = 0; i < path.Segs.Count; i++)
        {
            Seg seg = path.Segs[i];
            if (!seg.IsArc)
                continue;
            double s0 = path.SAt(i, 0), s1 = path.SAt(i, 1);
            int lado = Math.Sign(seg.Sweep);
            if (curvas.Count > 0 && curvas[^1].Curva is CurvaDoEixo ultima && ultima.Giro == lado && s0 - ultima.S1 <= junta)
                curvas[^1] = (ultima with { S1 = s1, Raio = Math.Min(ultima.Raio, seg.Radius) }, curvas[^1].Deflexao + Math.Abs(seg.Sweep));
            else
                curvas.Add((new CurvaDoEixo(s0, s1, seg.Radius, lado), Math.Abs(seg.Sweep)));
        }

        return curvas.Where(c => c.Curva.Comprimento >= minimo && c.Deflexao >= giro).Select(c => c.Curva).ToList();
    }

    /// <summary>Reta livre antes e depois de uma curva, ate a vizinha ou a ponta do eixo (m).</summary>
    public static (double Antes, double Depois) Retas(GPath path, CurvaDoEixo curva)
    {
        List<CurvaDoEixo> curvas = Curvas(path);
        int i = curvas.IndexOf(curva);
        return (curva.S0 - (i > 0 ? curvas[i - 1].S1 : 0), (i >= 0 && i + 1 < curvas.Count ? curvas[i + 1].S0 : path.Length) - curva.S1);
    }

    /// <summary>A curva em que a estaca cai, ou a mais perto dela ate o alcance dado.</summary>
    public static CurvaDoEixo? CurvaEm(IEnumerable<CurvaDoEixo> curvas, double s, double alcance) => curvas
        .Where(c => Distancia(c, s) <= alcance)
        .OrderBy(c => Distancia(c, s)).ThenBy(c => Math.Abs(c.Meio - s)).FirstOrDefault();

    private static double Distancia(CurvaDoEixo c, double s) => Math.Max(Math.Max(c.S0 - s, s - c.S1), 0);

    private static bool Mesma(CurvaDoEixo c, AxisEvent ev) =>
        Math.Abs(c.Raio - ev.Width) <= 0.02 * c.Raio && Math.Abs(c.Comprimento - ev.Length) <= 0.02 * c.Comprimento;

    /// <summary>
    /// De qual curva e cada superelevacao gravada. O eixo pode ter mudado: a ordem se mantem, e entre as possiveis vale a que
    /// continua no lugar, depois a que tem o mesmo raio e comprimento, depois a mais perto.
    /// </summary>
    public static Dictionary<CurvaDoEixo, AxisEvent> Prender(IEnumerable<AxisEvent> eventos, IReadOnlyList<CurvaDoEixo> curvas)
    {
        const double solta = 200.0, impossivel = 1e9;
        List<AxisEvent> lista = eventos.Where(e => e.Kind == AxisEventKind.Superelevacao).OrderBy(e => e.S).ToList();
        double Custo(AxisEvent ev, CurvaDoEixo c)
        {
            if (ev.Side != c.Giro)
                return impossivel;
            double d = Distancia(c, ev.S);
            return Mesma(c, ev)
                ? d <= 0 ? -1000.0 : Math.Min(d, Alcance) + 10.0
                : d <= Alcance ? d + (d <= 0 ? 0.0 : 40.0) : impossivel;
        }

        double[,] custo = new double[lista.Count + 1, curvas.Count + 1];
        for (int i = 1; i <= lista.Count; i++)
        {
            custo[i, 0] = i * solta;
            for (int j = 1; j <= curvas.Count; j++)
                custo[i, j] = Math.Min(Math.Min(custo[i - 1, j] + solta, custo[i, j - 1]), custo[i - 1, j - 1] + Custo(lista[i - 1], curvas[j - 1]));
        }

        Dictionary<CurvaDoEixo, AxisEvent> presas = new();
        for (int i = lista.Count, j = curvas.Count; i > 0 && j > 0;)
        {
            if (custo[i, j] == custo[i, j - 1])
                j--;
            else if (custo[i, j] == custo[i - 1, j] + solta)
                i--;
            else
                presas[curvas[--j]] = lista[--i];
        }

        return presas;
    }

    // ------------------------------------------------------------------
    // Taxa e transicao pelas normas
    // ------------------------------------------------------------------

    private static double Tabela(double v, params (double V, double Valor)[] linhas)
    {
        if (v <= linhas[0].V)
            return linhas[0].Valor;
        for (int i = 1; i < linhas.Length; i++)
        {
            if (v <= linhas[i].V)
                return linhas[i - 1].Valor + ((linhas[i].Valor - linhas[i - 1].Valor) * (v - linhas[i - 1].V) / (linhas[i].V - linhas[i - 1].V));
        }

        return linhas[^1].Valor;
    }

    /// <summary>Atrito transversal: vias urbanas de baixa velocidade ate 70 km/h, o do DNIT dali em diante.</summary>
    public static double Atrito(double velocidade) => Tabela(velocidade,
        (20, 0.35), (30, 0.28), (40, 0.23), (50, 0.19), (60, 0.17), (70, 0.15), (80, 0.14), (90, 0.14), (100, 0.13), (110, 0.12), (120, 0.11));

    /// <summary>Quanto o bordo pode subir em relacao ao eixo, por metro de via.</summary>
    public static double RampaRelativa(double velocidade) => Tabela(velocidade,
        (20, 0.0080), (30, 0.0075), (40, 0.0070), (50, 0.0065), (60, 0.0060), (70, 0.0055), (80, 0.0050), (90, 0.0047), (100, 0.0044), (110, 0.0041), (120, 0.0038));

    /// <summary>Maior taxa usual: 4% na cidade, 6% em via de transito rapido.</summary>
    public static double Usual(RoadSection secao) => secao.Tipo.StartsWith("Tr", StringComparison.OrdinalIgnoreCase) ? 0.06 : 0.04;

    /// <summary>
    /// Taxa que a curva pede (0 = o caimento normal basta). Ate 70 km/h o atrito responde primeiro, como em via urbana; dai
    /// em diante, a distribuicao parabolica do DNIT.
    /// </summary>
    public static double Recomendada(double raio, RoadSection secao, double normal)
    {
        double v = secao.Velocidade, maxima = Usual(secao);
        double pedida;
        if (v < 80)
        {
            pedida = (v * v / (127.0 * raio)) - Atrito(v);
            if (pedida <= -normal + 1e-9)
                return 0;
        }
        else
        {
            double dispensa = Tabela(v, (80, 3200), (90, 4050), (100, 5000)), minimo = v * v / (127.0 * (maxima + Atrito(v)));
            if (raio >= dispensa)
                return 0;
            pedida = raio <= minimo ? maxima : maxima * ((2.0 * minimo / raio) - (minimo * minimo / (raio * raio)));
        }

        return Math.Min(Math.Max(Math.Ceiling((pedida - 1e-9) / Passo) * Passo, normal), Math.Max(maxima, normal));
    }

    /// <summary>Velocidade que a curva atende com esta taxa (negativa = o lado de fora desce para fora), em km/h inteiros.</summary>
    public static double Atende(double raio, double taxa)
    {
        double v = 10;
        while (v < 130 && (v + 1) * (v + 1) <= 127.0 * raio * (taxa + Atrito(v + 1) + 1e-8))
            v++;
        return v;
    }

    /// <summary>Largura que gira, com o desconto usual quando e mais de uma faixa.</summary>
    private static double LarguraQueGira(double largura) => largura <= 3.5 ? largura : 3.5 + ((largura - 3.5) / 2.0);

    /// <summary>Comprimento que a rampa relativa pede para o caimento de um lado variar isto.</summary>
    public static double Pede(double variacao, double largura, double velocidade) => variacao * LarguraQueGira(largura) / RampaRelativa(velocidade);

    /// <summary>
    /// Transicao de fabrica: do caimento normal ao nivel na reta, e dali ate a taxa cheia com dois tercos na reta e um terco
    /// na curva. Com reta curta, o resto entra na curva, ate um terco dela.
    /// </summary>
    /// <param name="reta">Reta ate a curva vizinha ou a ponta do eixo.</param>
    /// <param name="vizinha">A curva do outro lado da reta tambem e superelevada: cada uma fica com metade.</param>
    public static TransicaoSuper Automatica(double taxa, double normal, double largura, double velocidade, double curva, double reta, bool vizinha)
    {
        double ate = Pede(normal, largura, velocidade), dali = Pede(taxa, largura, velocidade);
        double fora = Math.Min(Math.Ceiling(ate + (2.0 * dali / 3.0)), reta);
        double falta = vizinha ? dali - (reta / 2.0) : ate + dali - fora;
        return new TransicaoSuper(fora, Math.Min(Math.Ceiling(Math.Max(dali / 3.0, falta)), curva / 3.0));
    }

    // ------------------------------------------------------------------
    // Elemento gravado
    // ------------------------------------------------------------------

    /// <summary>O elemento desta curva com esta taxa; a transicao do que ja existia fica.</summary>
    public static AxisEvent Evento(CurvaDoEixo curva, double taxa, AxisEvent? antes = null)
    {
        AxisEvent e = antes?.Clone() ?? new AxisEvent { Kind = AxisEventKind.Superelevacao, Taper = 0, Gap = 0 };
        e.S = curva.Meio;
        e.Dir = 1;
        e.Side = curva.Giro;
        e.Width = curva.Raio;
        e.Length = curva.Comprimento;
        e.Taxa = Math.Clamp(Math.Round(taxa, 4), 0, TaxaMaxima);
        return e;
    }

    public static AxisEvent ComTransicao(AxisEvent evento, TransicaoSuper? entrada, TransicaoSuper? saida)
    {
        static TransicaoSuper? Limpa(TransicaoSuper? t) =>
            t is TransicaoSuper x ? new TransicaoSuper(Math.Round(Math.Max(x.Fora, 0), 2), Math.Round(Math.Max(x.Dentro, 0), 2)) : null;
        AxisEvent e = evento.Clone();
        e.Entrada = Limpa(entrada);
        e.Saida = Limpa(saida);
        return e;
    }

    // ------------------------------------------------------------------
    // Escolher e mudar
    // ------------------------------------------------------------------

    /// <summary>As curvas de uma via, com a superelevacao de cada uma.</summary>
    public static List<CurvaPega> Listar(AxisInput eixo, double normal)
    {
        SuperDoEixo super = SuperDoEixo.Calcular(eixo, normal);
        return Curvas(eixo.Path).Select(c => new CurvaPega(eixo, c, super.Curvas.FirstOrDefault(x => x.Curva == c), normal)).ToList();
    }

    /// <summary>
    /// A curva debaixo do ponto: a da via que passa ali, na estaca dele ou ate <paramref name="adiante"/> metros dela. Nulo
    /// fora das vias e nas retas.
    /// </summary>
    /// <param name="folga">Quanto o ponto pode ficar fora da via (m).</param>
    public static CurvaPega? Pegar(IEnumerable<AxisInput> eixos, V2 p, double folga, double adiante, double normal)
    {
        double menor = double.MaxValue;
        (AxisInput Eixo, CurvaDoEixo Curva)? achada = null;
        foreach (AxisInput eixo in eixos)
        {
            double alcance = eixo.Section.EdgeOffset(EdgeLevel.Alinhamento) + folga;
            if (!eixo.Path.Bounds().Inflate(alcance).Intersects(Box2.Empty.Add(p)))
                continue;
            (double s, _, double d) = eixo.Path.Project(p);
            if (d <= alcance && d < menor && CurvaEm(Curvas(eixo.Path), s, adiante) is CurvaDoEixo curva)
                (menor, achada) = (d, (eixo, curva));
        }

        return achada is (AxisInput via, CurvaDoEixo dela) ? Listar(via, normal).First(c => c.Curva == dela) : null;
    }

    /// <summary>A curva com outra taxa; nulo com taxa zero, que e ficar sem superelevacao.</summary>
    public static AxisEvent? ComTaxa(CurvaPega c, double taxa) => taxa < 5e-4 ? null : Evento(c.Curva, taxa, c.Gravado);

    /// <summary>A mesma curva com outro elemento gravado nela (nulo = sem nenhum).</summary>
    public static CurvaPega Com(CurvaPega c, AxisEvent? novo) =>
        Listar(ViarioPontos.Trocar(new[] { c.Eixo }, c.Eixo.Key, c.Gravado, novo)[0], c.Normal).First(x => x.Curva == c.Curva);

    public static double EstacaDa(SuperDaCurva s, PontaSuper ponta) => ponta switch
    {
        PontaSuper.Inicio => s.Inicio,
        PontaSuper.CheiaDe => s.CheiaDe,
        PontaSuper.CheiaAte => s.CheiaAte,
        _ => s.Fim
    };

    /// <summary>Quanto esta ponta da transicao fica fora ou dentro da curva (m).</summary>
    public static double MedidaDa(SuperDaCurva s, PontaSuper ponta) => ponta switch
    {
        PontaSuper.Inicio => s.Entrada.Fora,
        PontaSuper.CheiaDe => s.Entrada.Dentro,
        PontaSuper.CheiaAte => s.Saida.Dentro,
        _ => s.Saida.Fora
    };

    /// <summary>Se a transicao desta ponta se emenda com a da curva vizinha: ali a secao nao volta ao caimento normal.</summary>
    public static bool Emendada(SuperDoEixo super, SuperDaCurva s, PontaSuper ponta) => ponta switch
    {
        PontaSuper.Inicio => super.Curvas.Any(c => c.Curva.S1 <= s.Curva.S0 && c.Fim > s.Inicio),
        PontaSuper.Fim => super.Curvas.Any(c => c.Curva.S0 >= s.Curva.S1 && c.Inicio < s.Fim),
        _ => false
    };

    /// <summary>A transicao no que cabe na curva: a reta ate a vizinha (ou a ponta do eixo) e metade dela.</summary>
    public static TransicaoSuper NoQueCabe(CurvaPega c, bool entrada, TransicaoSuper t)
    {
        (double antes, double depois) = Retas(c.Eixo.Path, c.Curva);
        return new TransicaoSuper(Math.Clamp(t.Fora, 0, entrada ? antes : depois), Math.Clamp(t.Dentro, 0, c.Curva.Comprimento / 2.0));
    }

    /// <summary>A curva superelevada com outra medida nesta ponta da transicao. A outra ponta da curva continua como estava.</summary>
    public static AxisEvent ComMedida(CurvaPega c, PontaSuper ponta, double medida)
    {
        SuperDaCurva s = c.Super!;
        return ponta switch
        {
            PontaSuper.Inicio => ComTransicao(s.Evento, NoQueCabe(c, true, s.Entrada with { Fora = medida }), s.Evento.Saida),
            PontaSuper.CheiaDe => ComTransicao(s.Evento, NoQueCabe(c, true, s.Entrada with { Dentro = medida }), s.Evento.Saida),
            PontaSuper.CheiaAte => ComTransicao(s.Evento, s.Evento.Entrada, NoQueCabe(c, false, s.Saida with { Dentro = medida })),
            _ => ComTransicao(s.Evento, s.Evento.Entrada, NoQueCabe(c, false, s.Saida with { Fora = medida }))
        };
    }

    /// <summary>Leva uma ponta da transicao para perto do ponto, de meio em meio metro a partir da ponta da curva.</summary>
    public static AxisEvent ComPonta(CurvaPega c, PontaSuper ponta, V2 p)
    {
        (double antes, double depois) = Retas(c.Eixo.Path, c.Curva);
        (double de, double ate) = ponta switch
        {
            PontaSuper.Inicio => (c.Curva.S0 - antes, c.Curva.S0),
            PontaSuper.CheiaDe => (c.Curva.S0, c.Curva.Meio),
            PontaSuper.CheiaAte => (c.Curva.Meio, c.Curva.S1),
            _ => (c.Curva.S1, c.Curva.S1 + depois)
        };

        // So o pedaco em que ela pode ficar: outra parte do eixo mais perto do cursor nao conta.
        double s = ate - de < 0.01 ? de : de + c.Eixo.Path.Sub(de, ate).Project(p).S;
        double medida = ponta is PontaSuper.Inicio or PontaSuper.CheiaDe ? Math.Abs(s - c.Curva.S0) : Math.Abs(s - c.Curva.S1);
        return ComMedida(c, ponta, Math.Round(medida * 2.0) / 2.0);
    }

    private static string M(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>"R 60 m a direita".</summary>
    public static string Nome(CurvaDoEixo c) => $"R {M(c.Raio)} m {(c.Giro > 0 ? "a esquerda" : "a direita")}";

    /// <summary>"40 km/h pede 4%" ou "40 km/h dispensa".</summary>
    public static string Norma(CurvaPega c) =>
        $"{M(c.Eixo.Section.Velocidade)} km/h " + (c.Pedida > 0 ? "pede " + Pedido(c.Curva.Raio, c.Eixo.Section, c.Pedida) : "dispensa");

    /// <summary>A taxa pedida, por escrito: num raio pequeno demais para a velocidade, a maior taxa usual ainda e pouca.</summary>
    private static string Pedido(double raio, RoadSection secao, double pedida) =>
        (Atende(raio, pedida) < Math.Floor(secao.Velocidade) ? "mais de " : "") + Porcento(pedida, false);

    /// <summary>Texto da curva na vista.</summary>
    public static string Rotulo(CurvaPega c) =>
        (c.Super is null ? "Sem superelevacao" : "Superelevacao " + Porcento(c.Super.Taxa, false)) + $"   R {M(c.Curva.Raio)}   {Norma(c)}";

    /// <summary>Texto de uma ponta da transicao na vista.</summary>
    public static string Rotulo(SuperDaCurva s, PontaSuper ponta) => ponta switch
    {
        PontaSuper.Inicio => $"End normal crown   {M(s.Entrada.Fora)} m antes da curva",
        PontaSuper.CheiaDe => $"Begin full super   {M(s.Entrada.Dentro)} m dentro da curva",
        PontaSuper.CheiaAte => $"End full super   {M(s.Saida.Dentro)} m dentro da curva",
        _ => $"Begin normal crown   {M(s.Saida.Fora)} m depois da curva"
    };

    /// <summary>O que ficou na curva, numa linha.</summary>
    public static string Contar(CurvaPega c) => c.Super is null
        ? $"Curva de {Nome(c.Curva)} sem superelevacao: caimento normal de {Porcento(c.Normal, false)}."
        : $"Superelevacao de {Porcento(c.Super.Taxa, false)} na curva de {Nome(c.Curva)}, transicao de {M(c.Super.Entrada.Comprimento)} m na entrada e {M(c.Super.Saida.Comprimento)} m na saida.";

    /// <summary>Caimento como o usuario le (negativo = desce para o bordo), em %.</summary>
    public static string Porcento(double caimento, bool comSinal = true)
    {
        double v = Math.Round(caimento * 100.0, 2) + 0.0;
        return (comSinal && v > 0 ? "+" : "") + v.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }

    // ------------------------------------------------------------------
    // Avisos
    // ------------------------------------------------------------------

    /// <summary>Recomendacoes de um eixo com superelevacao.</summary>
    public static IEnumerable<(HintLevel Nivel, double S, string Texto, string Fonte)> Avisos(AxisInput axis, double normal)
    {
        SuperDoEixo super = SuperDoEixo.Calcular(axis, normal);
        foreach (AxisEvent solta in super.Soltas)
        {
            yield return (HintLevel.Atencao, solta.S, axis.Path.Closed
                ? $"Superelevacao de {Porcento(solta.Taxa, false)} sem efeito: eixo fechado cai para fora"
                : $"Superelevacao de {Porcento(solta.Taxa, false)} sem curva (era de R {solta.Width.ToString("0.##", CultureInfo.InvariantCulture)} m): apague ou lance de novo", "");
        }

        const string urbana = "AASHTO, vias urbanas", dnit = "DNIT, projeto geometrico";
        double v = axis.Section.Velocidade, largura = axis.Section.EdgeOffset(EdgeLevel.Pista);
        for (int i = 0; i < super.Curvas.Count; i++)
        {
            SuperDaCurva c = super.Curvas[i];
            string nome = $"Superelevacao de {Porcento(c.Taxa, false)}, R {c.Curva.Raio.ToString("0.##", CultureInfo.InvariantCulture)} m";
            double pede = Recomendada(c.Curva.Raio, axis.Section, normal), atende = Atende(c.Curva.Raio, c.Taxa);
            if (c.Taxa < pede - 1e-6)
                yield return (HintLevel.Atencao, c.Curva.Meio, $"{nome}: {v:0} km/h pede {Pedido(c.Curva.Raio, axis.Section, pede)}", v < 80 ? urbana : dnit);
            else if (atende < v - 1)
                yield return (HintLevel.Info, c.Curva.Meio, $"{nome}: atende ate {atende:0} km/h, a secao e de {v:0} km/h", v < 80 ? urbana : dnit);
            if (c.Taxa > 0.06 + 1e-6)
                yield return (HintLevel.Atencao, c.Curva.Meio, $"{nome}: em area urbana o usual e ate 4%, no maximo 6%", dnit);
            else if (c.Taxa > 0.04 + 1e-6 && Usual(axis.Section) < 0.05)
                yield return (HintLevel.Info, c.Curva.Meio, $"{nome}: em area urbana o usual e ate 4%", dnit);

            // A transicao entre duas curvas emendadas entra uma vez, na saida da primeira.
            bool emendaAntes = i > 0 && super.Curvas[i - 1].Fim > c.Inicio;
            SuperDaCurva? proxima = i + 1 < super.Curvas.Count && c.Fim > super.Curvas[i + 1].Inicio ? super.Curvas[i + 1] : null;
            double sozinha = Pede(normal + c.Taxa, largura, v);
            if (!emendaAntes && c.Curva.S0 > 0.01 && c.Entrada.Comprimento < (0.95 * sozinha) - 0.5)
                yield return (HintLevel.Info, c.Curva.S0, $"{nome}: transicao de {c.Entrada.Comprimento:0} m na entrada; {v:0} km/h pede {sozinha:0} m", dnit);
            double tem = proxima is null ? c.Saida.Comprimento : proxima.CheiaDe - c.CheiaAte;
            double precisa = proxima is null ? sozinha
                : Pede(proxima.Curva.Giro == c.Curva.Giro ? Math.Abs(proxima.Taxa - c.Taxa) : proxima.Taxa + c.Taxa, largura, v);
            if (axis.Path.Length - c.Curva.S1 > 0.01 && tem < (0.95 * precisa) - 0.5)
                yield return (HintLevel.Info, c.Curva.S1, $"{nome}: transicao de {tem:0} m {(proxima is null ? "na saida" : "ate a curva seguinte")}; {v:0} km/h pede {precisa:0} m", dnit);
        }
    }
}
