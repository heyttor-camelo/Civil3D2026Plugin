using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Pontos de alargamento pegos com o cursor, na planta e na vista 3D (sem dependencia do AutoCAD).
// =============================================================================

/// <summary>Ponto de alargamento na mao do usuario: um que ja existe, ou um que nasce onde ele clicou.</summary>
internal sealed record PontoPego
{
    public AxisInput Eixo { get; init; } = null!;

    /// <summary>+1 = esquerda do eixo, -1 = direita.</summary>
    public int Lado { get; init; }

    /// <summary>O elemento como esta gravado no eixo; nulo quando o alargamento nasce agora.</summary>
    public AxisEvent? Gravado { get; init; }

    /// <summary>O elemento com este ponto dentro, antes de arrastar.</summary>
    public AxisEvent Evento { get; init; } = null!;

    /// <summary>Qual dos pontos de Evento.</summary>
    public int Indice { get; init; }

    /// <summary>Se o ponto ja estava no elemento gravado.</summary>
    public bool Existe { get; init; }

    /// <summary>Estaca de onde os pontos do elemento sao medidos.</summary>
    public double Ancora { get; init; }

    /// <summary>Distancia da face ao eixo em cada estaca, sem os pontos.</summary>
    public Func<double, double> Recuo { get; init; } = _ => 0.0;

    /// <summary>Trechos deste lado que ja tem outro alargamento por pontos, nas medidas deste.</summary>
    public IReadOnlyList<(double De, double Ate)> Vizinhos { get; init; } = Array.Empty<(double, double)>();

    public PontoBordo Ponto => Evento.Pontos[Indice];

    /// <summary>Onde o alargamento nasce ou morre: a largura ali e sempre zero.</summary>
    public bool Ponta => Indice == 0 || Indice == Evento.Pontos.Count - 1;

    public double Estaca => ViarioPontos.EstacaDe(this, Ponto.U);

    /// <summary>Lugar do ponto na planta (o canto, antes da concordancia).</summary>
    public V2 Lugar => ViarioPontos.LugarDe(this, Ponto);
}

internal static class ViarioPontos
{
    /// <summary>Distancia de fabrica entre o ponto novo e onde o alargamento nasce e morre (m).</summary>
    public const double Meia = 10.0;

    /// <summary>Menor distancia entre dois pontos vizinhos (m).</summary>
    public const double Folga = 0.5;

    /// <summary>Largura de fabrica do ponto criado sem arrastar (m).</summary>
    public const double LarguraDeFabrica = 3.0;

    private const double LarguraMaxima = 50.0, RaioMaximo = 500.0;

    /// <summary>A largura perto da de um ponto vizinho vira a dele: o trecho fica paralelo ao eixo.</summary>
    private const double Ima = 0.08;

    /// <summary>Um elemento anda com a intersecao que estiver a menos disto (m); e o alcance da ancora no motor.</summary>
    private const double AlcanceDoNo = 60.0;

    public static double EstacaDe(PontoPego pego, double u) => pego.Eixo.Path.Wrap(pego.Ancora + u);

    public static V2 LugarDe(PontoPego pego, PontoBordo ponto)
    {
        double s = EstacaDe(pego, ponto.U);
        GPath path = pego.Eixo.Path;
        return path.PointAt(s) + (path.TangentAt(s).Left * (pego.Lado * (pego.Recuo(s) + ponto.Largura)));
    }

    // ------------------------------------------------------------------
    // Pegar
    // ------------------------------------------------------------------

    /// <summary>
    /// O ponto lancado mais perto de p, ate noPonto; sem nenhum, um ponto novo no meio-fio que passar ate naLinha: dentro de
    /// um alargamento por pontos ele entra na linha; fora, nasce um alargamento.
    /// </summary>
    public static PontoPego? Pegar(ViarioResult rede, V2 p, double noPonto, double naLinha)
    {
        (ContornoInfo C, int I)? perto = null;
        double melhor = noPonto;
        foreach (ContornoInfo c in rede.Contornos)
        {
            for (int i = 0; i < c.Pontos.Count; i++)
            {
                double d = V2.Dist(c.Pontos[i].P, p);
                if (d > melhor)
                    continue;
                (perto, melhor) = ((c, i), d);
            }
        }

        return perto is (ContornoInfo achado, int indice) ? Pegar(rede, achado, indice) : NoMeioFio(rede, p, naLinha);
    }

    /// <summary>Um ponto que ja existe.</summary>
    public static PontoPego? Pegar(ViarioResult rede, ContornoInfo c, int indice)
    {
        if (rede.Axes.FirstOrDefault(a => a.Key == c.AxisKey) is not AxisInput eixo || !rede.Recuos.TryGetValue((c.AxisKey, c.Side), out Func<double, double>? recuo) ||
            indice < 0 || indice >= c.Evento.Pontos.Count)
        {
            return null;
        }

        return new PontoPego
        {
            Eixo = eixo, Lado = c.Side, Gravado = c.Evento, Evento = c.Evento, Indice = indice, Existe = true, Ancora = c.Ancora, Recuo = recuo
        };
    }

    private static PontoPego? NoMeioFio(ViarioResult rede, V2 p, double alcance)
    {
        LinePiece? trecho = null;
        double melhor = alcance;
        Box2 perto = Box2.Empty.Add(p).Inflate(alcance);
        foreach (LinePiece t in rede.Pieces)
        {
            if (t.Level != EdgeLevel.FaceMF)
                continue;
            foreach (Seg seg in t.Segs)
            {
                if (!seg.Bounds().Intersects(perto))
                    continue;
                double d = seg.Closest(p).Dist;
                if (d <= melhor)
                    (trecho, melhor) = (t, d);
            }
        }

        if (trecho is null || rede.Axes.FirstOrDefault(a => a.Key == trecho.AxisKey) is not AxisInput eixo ||
            !rede.Recuos.TryGetValue((eixo.Key, trecho.Side), out Func<double, double>? recuo))
        {
            return null;
        }

        GPath path = eixo.Path;
        double s = Estaca(rede, eixo, trecho.Side, p);

        // Medida mais curta de a ate s, dando a volta se o eixo e fechado.
        double De(double a) => !path.Closed ? s - a : Math.IEEERemainder(s - a, path.Length);

        List<ContornoInfo> lado = rede.Contornos.Where(c => c.AxisKey == eixo.Key && c.Side == trecho.Side && c.Evento.Pontos.Count > 1).ToList();
        foreach (ContornoInfo c in lado)
        {
            if (Trecho(c, path, s) is not (int depois, double u))
                continue;
            IReadOnlyList<PontoBordo> pontos = c.Evento.Pontos;
            (PontoBordo a, PontoBordo b) = (pontos[depois - 1], pontos[depois]);
            if (b.U - a.U < 2.0 * Folga)
                return Pegar(rede, c, u - a.U < b.U - u ? depois - 1 : depois);
            u = Math.Round(Math.Clamp(u, a.U + Folga, b.U - Folga), 2);
            double largura = Math.Round(Entre(a, b, u), 2);
            return new PontoPego
            {
                Eixo = eixo, Lado = trecho.Side, Gravado = c.Evento, Evento = c.Evento.ComPontos(pontos.Append(new PontoBordo(u, largura, AxisEvent.RaioDoPonto))),
                Indice = depois, Ancora = c.Ancora, Recuo = recuo
            };
        }

        // Alargamento novo: preso na intersecao mais perto, se houver.
        double? no = rede.Nodes.SelectMany(n => n.Legs).Where(l => l.AxisKey == eixo.Key && Math.Abs(De(l.S)) <= AlcanceDoNo)
            .OrderBy(l => Math.Abs(De(l.S))).Select(l => (double?)l.S).FirstOrDefault();
        double ancora = Math.Round(no ?? s, 4), onde = Math.Round(De(ancora), 2);
        PontoPego novo = new()
        {
            Eixo = eixo, Lado = trecho.Side, Ancora = ancora, Recuo = recuo, Indice = 1,
            Evento = new AxisEvent { Kind = AxisEventKind.Pontos, S = ancora, Side = trecho.Side, Preso = no is not null, Dir = 1, Taper = 0, Gap = 0 },
            Vizinhos = lado.Select(c =>
            {
                (double u0, double u1) = (c.Evento.Pontos[0].U, c.Evento.Pontos[^1].U);
                double centro = c.Ancora + ((u0 + u1) / 2.0), u = onde - De(centro);
                return (u - ((u1 - u0) / 2.0), u + ((u1 - u0) / 2.0));
            }).ToList()
        };
        return novo with { Evento = Mover(novo, onde, 0.0) };
    }

    /// <summary>
    /// Trecho do alargamento em que a estaca do eixo cai: o ponto que vem logo depois dela, e ela nas medidas do elemento.
    /// Nulo fora dele.
    /// </summary>
    private static (int Depois, double U)? Trecho(ContornoInfo c, GPath eixo, double s)
    {
        IReadOnlyList<PontoBordo> pontos = c.Evento.Pontos;
        if (pontos.Count < 2)
            return null;
        double u = s - c.Ancora;
        if (eixo.Closed)
        {
            double meio = (pontos[0].U + pontos[^1].U) / 2.0;
            u = meio + Math.IEEERemainder(u - meio, eixo.Length);
        }

        return u <= pontos[0].U || u >= pontos[^1].U ? null : (Enumerable.Range(1, pontos.Count - 1).First(i => pontos[i].U >= u), u);
    }

    private static double Entre(PontoBordo a, PontoBordo b, double u) => a.Largura + ((b.Largura - a.Largura) * (u - a.U) / (b.U - a.U));

    /// <summary>Largura a mais numa estaca do eixo, de ponto a ponto (sem a concordancia); 0 fora do alargamento.</summary>
    public static double LarguraEm(ContornoInfo c, GPath eixo, double s) =>
        Trecho(c, eixo, s) is (int depois, double u) ? Entre(c.Evento.Pontos[depois - 1], c.Evento.Pontos[depois], u) : 0.0;

    /// <summary>Estaca do eixo em que a face passa por p. O eixo pode passar perto dele mesmo: vale a que tem a face ali.</summary>
    private static double Estaca(ViarioResult rede, AxisInput eixo, int lado, V2 p)
    {
        GPath path = eixo.Path;
        double melhor = path.Project(p).S;
        if (!rede.Offsets.TryGetValue((eixo.Key, lado, EdgeLevel.FaceMF), out Func<double, double>? face))
            return melhor;
        double Erro(double s) => V2.Dist(path.PointAt(s) + (path.TangentAt(s).Left * face(s)), p);
        double erro = Erro(melhor), cum = 0;
        if (erro < 0.5)
            return melhor;
        foreach (Seg seg in path.Segs)
        {
            double s = cum + (seg.Closest(p).T * seg.Length);
            cum += seg.Length;
            if (Erro(s) < erro)
                (melhor, erro) = (s, Erro(s));
        }

        return melhor;
    }

    // ------------------------------------------------------------------
    // Arrastar
    // ------------------------------------------------------------------

    /// <summary>Ate onde o ponto pode ir, nas medidas do elemento: entre os vizinhos dele, sem sair do eixo.</summary>
    public static (double De, double Ate) Curso(PontoPego pego)
    {
        GPath path = pego.Eixo.Path;
        IReadOnlyList<PontoBordo> pontos = pego.Evento.Pontos;
        double u = pego.Ponto.U, volta = path.Length;
        double de = path.Closed ? u - (volta / 2.0) + 0.01 : -pego.Ancora, ate = path.Closed ? u + (volta / 2.0) - 0.01 : volta - pego.Ancora;
        if (pego.Gravado is null)
            return (de, ate);
        if (path.Closed)
        {
            // As pontas nao se passam do outro lado da volta.
            de = Math.Max(de, pontos[^1].U - volta + 1.0);
            ate = Math.Min(ate, pontos[0].U + volta - 1.0);
        }

        if (pego.Indice > 0)
            de = Math.Max(de, pontos[pego.Indice - 1].U + Folga);
        if (pego.Indice < pontos.Count - 1)
            ate = Math.Min(ate, pontos[pego.Indice + 1].U - Folga);
        return de < ate ? (de, ate) : (u, u);
    }

    /// <summary>Onde o cursor poe o ponto: lugar ao longo do eixo (nas medidas do elemento) e largura a mais.</summary>
    /// <param name="passo">A largura sai em multiplos disto.</param>
    public static (double U, double Largura) Medir(PontoPego pego, V2 p, double passo = 0.01)
    {
        GPath path = pego.Eixo.Path;
        (double de, double ate) = Curso(pego);
        double u = pego.Ponto.U;
        if (ate > de)
        {
            GPath trecho = path.SubWrap(path.Wrap(pego.Ancora + de), path.Wrap(pego.Ancora + ate));
            if (!trecho.IsEmpty)
                u = de + trecho.Project(p).S;
        }

        return (Math.Round(u, 2), pego.Ponta ? 0.0 : Largura(pego, u, p, passo));
    }

    /// <summary>Largura a mais para a face passar por p na estaca dada.</summary>
    private static double Largura(PontoPego pego, double u, V2 p, double passo)
    {
        double s = EstacaDe(pego, u);
        GPath path = pego.Eixo.Path;
        double largura = (V2.Dot(p - path.PointAt(s), path.TangentAt(s).Left) * pego.Lado) - pego.Recuo(s);
        foreach (int i in new[] { pego.Indice - 1, pego.Indice + 1 })
        {
            double vizinho = i >= 0 && i < pego.Evento.Pontos.Count ? pego.Evento.Pontos[i].Largura : 0.0;
            if (Math.Abs(largura - vizinho) < Ima)
                return vizinho;
        }

        return Math.Clamp(Math.Round(largura / passo) * passo, 0.0, LarguraMaxima);
    }

    /// <summary>
    /// O elemento com o ponto noutro lugar. Num alargamento que esta nascendo, as pontas vao junto, a 10 m de cada lado ou
    /// onde comeca o alargamento vizinho.
    /// </summary>
    public static AxisEvent Mover(PontoPego pego, double u, double largura)
    {
        u = Math.Round(u, 2);
        largura = Math.Round(Math.Clamp(largura, 0.0, LarguraMaxima), 3);
        if (pego.Gravado is null)
        {
            double antes = Meia, depois = Meia, raio = pego.Evento.Pontos.Count > 1 ? pego.Ponto.Raio : AxisEvent.RaioDoPonto;
            foreach ((double de, double ate) in pego.Vizinhos)
            {
                if (ate <= u)
                    antes = Math.Min(antes, u - ate);
                if (de >= u)
                    depois = Math.Min(depois, de - u);
            }

            return pego.Evento.ComPontos(new[]
            {
                new PontoBordo(Math.Round(u - Math.Max(antes, Folga), 2), 0, AxisEvent.RaioDoPonto), new PontoBordo(u, largura, raio),
                new PontoBordo(Math.Round(u + Math.Max(depois, Folga), 2), 0, AxisEvent.RaioDoPonto)
            });
        }

        (double inicio, double fim) = Curso(pego);
        PontoBordo ponto = pego.Ponto with { U = Math.Round(Math.Clamp(u, inicio, fim), 2), Largura = pego.Ponta ? 0.0 : largura };
        return pego.Evento.ComPontos(pego.Evento.Pontos.Select((p, i) => i == pego.Indice ? ponto : p));
    }

    /// <summary>Ponta levada a esta distancia do ponto vizinho dela.</summary>
    public static AxisEvent MoverPonta(PontoPego pego, double distancia)
    {
        bool primeira = pego.Indice == 0;
        double vizinho = pego.Evento.Pontos[primeira ? 1 : pego.Indice - 1].U;
        return Mover(pego, primeira ? vizinho - distancia : vizinho + distancia, 0.0);
    }

    /// <summary>O mesmo ponto com outra concordancia (0 = canto vivo).</summary>
    public static PontoPego ComRaio(PontoPego pego, double raio) => pego with
    {
        Evento = pego.Evento.ComPontos(pego.Evento.Pontos.Select((p, i) => i == pego.Indice ? p with { Raio = Math.Round(Math.Clamp(raio, 0.0, RaioMaximo), 2) } : p))
    };

    /// <summary>O elemento sem o ponto; nulo quando nao sobra alargamento.</summary>
    public static AxisEvent? SemPonto(PontoPego pego)
    {
        List<PontoBordo> resto = pego.Evento.Pontos.Where((_, i) => i != pego.Indice).ToList();
        return pego.Ponta || resto.Count < 3 ? null : pego.Evento.ComPontos(resto);
    }

    /// <summary>
    /// O elemento com os pontos digitados numa tabela (estaca do eixo, largura a mais e raio, na ordem do eixo); a largura
    /// das pontas nao conta. Nulo quando nao da para montar, com o motivo.
    /// </summary>
    public static AxisEvent? DaTabela(GPath eixo, AxisEvent evento, double ancora, IReadOnlyList<(double Estaca, double Largura, double Raio)> linhas, out string motivo)
    {
        motivo = "";
        List<PontoBordo> pontos = new();
        for (int i = 0; i < linhas.Count; i++)
        {
            (double s, double largura, double raio) = linhas[i];
            double antes = i < evento.Pontos.Count ? evento.Pontos[i].U : 0.0, u = s - ancora;
            if (eixo.Closed)
                u = antes + Math.IEEERemainder(u - antes, eixo.Length);
            else if (s < -0.005 || s > eixo.Length + 0.005)
                motivo = "A estaca passa da ponta do eixo.";
            if (i > 0 && u < pontos[^1].U + Folga - 0.001)
                motivo = $"Os pontos ficam na ordem do eixo, a {N(Folga)} m ou mais um do outro.";
            if (largura is < 0 or > LarguraMaxima)
                motivo = $"A largura a mais vai de 0 a {N(LarguraMaxima)} m.";
            if (raio is < 0 or > RaioMaximo)
                motivo = $"O raio vai de 0 a {N(RaioMaximo)} m.";
            if (motivo.Length > 0)
                return null;
            pontos.Add(new PontoBordo(Math.Round(u, 2), i == 0 || i == linhas.Count - 1 ? 0.0 : Math.Round(largura, 3), Math.Round(raio, 2)));
        }

        if (eixo.Closed && pontos.Count > 1 && pontos[^1].U - pontos[0].U > eixo.Length - 1.0)
            motivo = "O alargamento da a volta inteira no eixo.";
        AxisEvent novo = evento.ComPontos(pontos);
        if (motivo.Length == 0 && !novo.Cabe)
            motivo = "Pontos demais para um alargamento so.";
        return motivo.Length > 0 ? null : novo;
    }

    // ------------------------------------------------------------------
    // Textos
    // ------------------------------------------------------------------

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Medida do ponto para mostrar ao lado dele: largura a mais, ou a distancia ate o vizinho numa ponta, e a estaca.</summary>
    public static string Rotulo(AxisEvent evento, int indice, double estaca)
    {
        IReadOnlyList<PontoBordo> p = evento.Pontos;
        bool ponta = indice == 0 || indice == p.Count - 1;
        double medida = !ponta ? p[indice].Largura : p.Count < 2 ? 0.0 : indice == 0 ? p[1].U - p[0].U : p[indice].U - p[indice - 1].U;
        string texto = medida.ToString("0.00", CultureInfo.InvariantCulture);
        return (ponta ? $"a {texto} m do ponto" : $"{texto} m a mais") + "   est. " + ViarioPlacas.Estaca(estaca);
    }

    /// <summary>O que ficou na rede depois de mudar um ponto, com o raio que coube.</summary>
    public static string Contar(ViarioResult rede, PontoPego pego, AxisEvent? novo)
    {
        if (novo is null)
            return "Alargamento apagado.";
        if (novo.Pontos.Count < pego.Evento.Pontos.Count)
            return $"Ponto apagado: o alargamento vai ate {N(novo.Width)} m em {N(novo.Length)} m.";
        string texto = novo.Serialize();
        PontoContorno? p = rede.Contornos.FirstOrDefault(c => c.AxisKey == pego.Eixo.Key && c.Evento.Serialize() == texto)?.Pontos.ElementAtOrDefault(pego.Indice);
        if (p is null)
            return "Alargamento gravado.";
        return $"{(pego.Ponta ? "Ponta do alargamento" : N(p.Largura) + " m a mais")} na estaca {ViarioPlacas.Estaca(p.S)}, concordancia de " +
               (p.RaioUsado < p.Raio - 0.01 ? $"{N(p.RaioUsado)} m (os {N(p.Raio)} m pedidos nao couberam)." : $"{N(p.Raio)} m.");
    }

    // ------------------------------------------------------------------
    // Trocar na rede e no eixo
    // ------------------------------------------------------------------

    /// <summary>Sem largura nenhuma nao ha alargamento: o que estava gravado sai, e o que ia nascer nao nasce.</summary>
    public static AxisEvent? OuNada(AxisEvent? novo) => novo is { Width: >= 0.005 } ? novo : null;

    /// <summary>
    /// Numero digitado num pedido de ponto: o AutoCAD o devolve como um ponto a essa distancia da base, na direcao em que o
    /// cursor estava. Nulo quando foi um clique ou uma coordenada. Sem cursor antes (resposta de script, ou digitada antes de
    /// o cursor entrar no desenho) a direcao nao diz nada: e coordenada o ponto de X e Y redondos (em mm, no UCS).
    /// </summary>
    public static double? Digitada(V2 origem, V2 p, V2? antes, V2 noUcs)
    {
        static bool Redondo(double x) => Math.Abs((x * 1000.0) - Math.Round(x * 1000.0)) <= 1e-4;
        V2 v = p - origem;
        double d = v.Length;
        if (!Redondo(d))
            return null;
        if (antes is not V2 a)
            return d > 1e-6 && Redondo(noUcs.X) && Redondo(noUcs.Y) ? null : Math.Round(d, 3);
        if (d < 1e-6)
            return null;
        V2 direcao = a - origem;
        return direcao.Length > 1e-6 && V2.Dist(direcao.Unit(), v / d) > 1e-4 ? null : Math.Round(d, 3);
    }

    /// <summary>Os eixos com o elemento mudado (nulo = sem ele), para a previa.</summary>
    public static List<AxisInput> Trocar(IEnumerable<AxisInput> eixos, PontoPego pego, AxisEvent? novo) => Trocar(eixos, pego.Eixo.Key, pego.Gravado, novo);

    /// <summary>A rede com um elemento trocado num eixo.</summary>
    public static List<AxisInput> Trocar(IEnumerable<AxisInput> eixos, string eixo, AxisEvent? antes, AxisEvent? novo) => eixos.Select(a =>
    {
        if (a.Key != eixo)
            return a;
        List<AxisEvent> eventos = a.Events.ToList();
        Trocar(eventos, antes, novo);
        return a.With(eventos);
    }).ToList();

    /// <summary>Troca, poe (sem antes) ou tira (sem novo) um elemento da lista de um eixo. Falso se ele nao esta mais la.</summary>
    public static bool Trocar(List<AxisEvent> eventos, AxisEvent? antes, AxisEvent? novo)
    {
        if (antes is not null)
        {
            string texto = antes.Serialize();
            int i = eventos.FindIndex(e => e.Kind == antes.Kind && e.Serialize() == texto);
            if (i < 0)
                return false;
            if (novo is null)
                eventos.RemoveAt(i);
            else
                eventos[i] = novo;
        }
        else if (novo is not null)
        {
            eventos.Add(novo);
        }

        return true;
    }
}
