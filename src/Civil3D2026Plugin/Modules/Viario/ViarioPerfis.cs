using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Perfis longitudinais da rede como o Civil os guarda: PVIs com curvas verticais
// (C# puro, sem AutoCAD).
//
// Tudo o que o relevo calcula ao longo de uma linha e feito de retas e parabolas:
// o greide, a transicao ate a principal e a volta da esquina. O Profile sai exato,
// com poucas PVIs, e nao como uma linha quebrada.
// =============================================================================

/// <summary>PVI de um Profile: a curva vertical (parabola) comeca Antes metros antes dela e acaba Depois metros depois.</summary>
internal readonly record struct Pvi(double S, double Z, double Antes = 0, double Depois = 0)
{
    public double Curva => Antes + Depois;
}

internal static class ViarioPerfis
{
    /// <summary>Distancia minima entre duas PVIs (m).</summary>
    private const double Minimo = 0.02;

    /// <summary>Flecha abaixo da qual o trecho e uma reta (m).</summary>
    private const double Reta = 0.0005;

    /// <summary>Erro aceito ao trocar um trecho por uma parabola (m).</summary>
    private const double Erro = 0.002;

    // ------------------------------------------------------------------
    // Perfis da rede
    // ------------------------------------------------------------------

    /// <summary>
    /// Greide de uma via ja amarrado nas principais: o dela fora das transicoes, a secao da principal no pedaco que passa
    /// por dentro da pista dela. Nulo quando nao muda nada (a via que passa direto em todas as intersecoes).
    /// </summary>
    /// <param name="greide">Elevacao do greide na estaca, onde ele existe (nulo = o que o relevo leu).</param>
    /// <param name="quebras">Estacas em que o greide muda de reta para curva.</param>
    /// <param name="sempre">Devolve as PVIs tambem quando nada muda.</param>
    public static List<Pvi>? Amarrado(ViarioRelevo relevo, AxisInput axis, Func<double, double?>? greide = null, IEnumerable<double>? quebras = null, bool sempre = false)
    {
        GPath path = axis.Path;
        Greide lido = relevo.GreideDe(axis.Key);
        List<Travessia> travessias = relevo.Travessias(axis.Key);
        double Proprio(double s) => greide?.Invoke(s) ?? lido.Em(s);
        double Amarrada(double s)
        {
            foreach (Travessia t in travessias)
            {
                double d = s - t.Meio;
                if (path.Closed)
                    d -= Math.Round(d / path.Length) * path.Length;
                if (d >= t.De - t.Meio - 1e-9 && d <= t.Ate - t.Meio + 1e-9)
                    return relevo.NaPrincipal(t.No, path.PointAt(s));
            }

            return Proprio(s) + relevo.Ajuste(axis.Key, s);
        }

        List<double> estacas = new(relevo.Quebras(axis.Key));
        estacas.AddRange(travessias.SelectMany(t => new[] { t.De, t.Meio, t.Ate }).Select(s => path.Closed ? path.Wrap(s) : s));
        List<double> doGreide = quebras?.Where(s => s > 0 && s < path.Length).ToList() ?? new List<double>();
        estacas.AddRange(doGreide);
        estacas.AddRange(greide is null ? lido.Estacas : lido.Estacas.Where(s => greide(s) is null));

        // Mudou alguma coisa? Olha nas quebras e no meio delas.
        List<double> onde = estacas.Append(0.0).Append(path.Length).Where(s => s >= 0 && s <= path.Length).Distinct().OrderBy(s => s).ToList();
        if (!sempre && !onde.Concat(onde.Zip(onde.Skip(1), (a, b) => (a + b) / 2.0)).Any(s => Math.Abs(Amarrada(s) - Proprio(s)) > 0.001))
            return null;

        // Sem o greide do Civil, o que ha e uma linha de pontos: sai mais simples.
        return Ajustar(Amarrada, estacas, path.Length, greide is null ? Erro : Erro / 20.0);
    }

    /// <summary>
    /// Profile de um curb return no pe do meio-fio: sai com a rampa de uma via e chega com a da outra, em duas curvas
    /// verticais. As sobras sao os pedacos do alinhamento em cima dos bordos das vias, antes e depois da volta.
    /// </summary>
    public static List<Pvi> Esquina(ViarioRelevo relevo, VoltaVertical volta, double antes, double depois)
    {
        TurnPiece t = volta.Volta;
        double arco = t.Seg!.Length;
        return Ajustar(s =>
                s < antes ? relevo.Linha(t.AxisA, t.SideA, t.Level, volta.EstacaA + (t.DirA * (antes - s)))
                : s > antes + arco ? relevo.Linha(t.AxisB, t.SideB, t.Level, volta.EstacaB + (t.DirB * (s - antes - arco)))
                : volta.Em((s - antes) / arco),
            new[] { antes, antes + (arco / 2.0), antes + arco }, antes + arco + depois, Erro / 20.0);
    }

    /// <summary>
    /// Profile de um bordo que tem linha propria (pontos arrastados no meio-fio), nas estacas dele: o greide em frente,
    /// menos o caimento vezes a distancia ate o eixo.
    /// </summary>
    /// <param name="bordo">Linha no sentido do eixo, de ponta a ponta.</param>
    /// <param name="caimento">Caimento do eixo para o bordo na estaca do eixo (positivo = desce).</param>
    /// <param name="greide">Elevacao do greide na estaca do eixo.</param>
    /// <param name="quebras">Estacas do eixo em que o greide muda de reta para curva, ou o caimento muda.</param>
    public static List<Pvi> Bordo(GPath eixo, GPath bordo, Func<double, double> caimento, Func<double, double> greide, IEnumerable<double> quebras)
    {
        List<TrechoDoBordo> trechos = EmFrente(eixo, bordo);
        double fim = bordo.Length;
        TrechoDoBordo Em(double x) => trechos[Math.Max(trechos.FindLastIndex(t => t.S <= x), 0)];
        double Z(double x)
        {
            TrechoDoBordo t = Em(x);
            double estaca = t.Estaca.Em((x - t.S) / t.Comprimento);
            return greide(estaca) - (caimento(estaca) * t.Distancia.Em((x - t.S) / t.Comprimento));
        }

        // Estaca do bordo em frente a uma do eixo.
        double NoBordo(double q)
        {
            double a = 0, b = fim;
            for (int i = 0; i < 40; i++)
            {
                double m = (a + b) / 2.0;
                TrechoDoBordo t = Em(m);
                if (t.Estaca.Em((m - t.S) / t.Comprimento) < q)
                    a = m;
                else
                    b = m;
            }

            return b;
        }

        // Concordancia pequena do meio-fio: em vez de uma curva vertical de um metro e poucos milimetros, uma quina no meio dela.
        List<double> estacas = quebras.Where(q => q > 0 && q < eixo.Length).Select(NoBordo).ToList();
        Dictionary<TrechoDoBordo, double> quinas = new();
        foreach (TrechoDoBordo t in trechos.Where(t => t.Concorda))
        {
            double meio = Z(t.S + (t.Comprimento / 2.0)), corda = (Z(t.S) + Z(t.S + t.Comprimento)) / 2.0;
            if (Math.Abs(meio - corda) < Erro)
                quinas[t] = (2.0 * meio) - corda;
        }

        for (int i = 0; i < trechos.Count; i++)
        {
            if (quinas.ContainsKey(trechos[i]))
                estacas.Add(trechos[i].S + (trechos[i].Comprimento / 2.0));
            else if (i == 0 || !quinas.ContainsKey(trechos[i - 1]))
                estacas.Add(trechos[i].S);
        }

        return Ajustar(x =>
        {
            TrechoDoBordo t = Em(x);
            if (!quinas.TryGetValue(t, out double quina))
                return Z(x);
            double u = 2.0 * (x - t.S) / t.Comprimento;
            return u < 1 ? Z(t.S) + ((quina - Z(t.S)) * u) : quina + ((Z(t.S + t.Comprimento) - quina) * (u - 1));
        }, estacas, fim, Erro / 20.0);
    }

    /// <summary>Medida que vai de uma ponta a outra de um trecho (u de 0 a 1), reta ou com uma flecha no meio.</summary>
    private readonly record struct Rampa(double De, double Ate, double Flecha)
    {
        public double Em(double u) => De + ((Ate - De) * u) + (4.0 * Flecha * u * (1.0 - u));
    }

    /// <summary>Um trecho do bordo: a estaca do eixo em frente e a distancia ate ele. Concorda = arco que muda o rumo do bordo em relacao ao eixo.</summary>
    private sealed record TrechoDoBordo(double S, double Comprimento, Rampa Estaca, Rampa Distancia, bool Concorda);

    private static List<TrechoDoBordo> EmFrente(GPath eixo, GPath bordo)
    {
        List<double> acertos = Acertos(eixo);

        // So o pedaco do eixo logo a frente: ele pode passar de novo ao lado do bordo.
        List<(Seg Seg, double De, double Ate, GPath Eixo, double Inicio)> frente = new();
        double em = 0;
        foreach (Seg seg in bordo.Segs)
        {
            double inicio = Math.Max(em - 1.0, 0.0);
            GPath perto = eixo.Sub(inicio, em + (4.0 * seg.Length) + 20.0);

            // Um fio para dentro das pontas: numa quina do eixo sem curva cada lado tem a sua perpendicular.
            double fio = Math.Min(1e-4 / seg.Length, 0.25), de = inicio + perto.Project(seg.PointAt(fio)).S, ate = Math.Max(de, inicio + perto.Project(seg.PointAt(1.0 - fio)).S);
            perto = eixo.Sub(inicio, ate + 1.0);
            double u = 0;
            foreach (double q in acertos.Where(q => q > de && q < ate))
            {
                double a = u, b = 1;
                for (int i = 0; i < 30; i++)
                {
                    double m = (a + b) / 2.0;
                    if (inicio + perto.Project(seg.PointAt(m)).S < q)
                        a = m;
                    else
                        b = m;
                }

                if (Math.Min(b - u, 1.0 - b) * seg.Length < 0.5)
                    continue;
                frente.Add((seg.Sub(u, b), de, q, perto, inicio));
                (u, de) = (b, q);
            }

            frente.Add((u > 0 ? seg.Sub(u, 1.0) : seg, de, ate, perto, inicio));
            em = ate;
        }

        List<TrechoDoBordo> trechos = new();
        double s = 0;
        for (int i = 0; i < frente.Count; i++)
        {
            // Na quina vale o meio das duas: a estaca anda sempre para a frente, sem salto.
            (Seg seg, double de, double ate, GPath perto, double inicio) = frente[i];
            (double s0, _, double d0) = perto.Project(seg.A);
            (double s1, _, double d1) = perto.Project(seg.B);
            double e0 = i == 0 ? inicio + s0 : (frente[i - 1].Ate + de) / 2.0, e1 = i == frente.Count - 1 ? inicio + s1 : (ate + frente[i + 1].De) / 2.0;
            bool concorda = false;
            if (seg.IsArc)
            {
                V2 a = eixo.TangentAt(de), b = eixo.TangentAt(ate);
                concorda = Math.Abs(seg.Sweep - Math.Atan2(V2.Cross(a, b), V2.Dot(a, b))) > Math.Abs(seg.Sweep) / 2.0;
            }

            (double sm, _, double dm) = perto.Project(seg.PointAt(0.5));
            trechos.Add(new TrechoDoBordo(s, seg.Length, new Rampa(e0, e1, concorda ? Math.Clamp(inicio + sm, e0, e1) - ((e0 + e1) / 2.0) : 0),
                new Rampa(d0, d1, concorda ? dm - ((d0 + d1) / 2.0) : 0), concorda));
            s += seg.Length;
        }

        return trechos;
    }

    /// <summary>
    /// Estacas do eixo a 5 m de cada quina sem curva, o passo da malha: a elevacao do bordo se acerta dali ate a quina, e o
    /// Profile da o mesmo que a Surface. Entre quinas proximas nao ha nenhuma.
    /// </summary>
    private static List<double> Acertos(GPath eixo)
    {
        const double passo = 5.0;
        List<double> quinas = new(), acertos = new();
        for (int i = 1; i < eixo.Segs.Count; i++)
        {
            if (Math.Abs(V2.Cross(eixo.Segs[i - 1].TangentAt(1.0), eixo.Segs[i].TangentAt(0.0))) > 0.02)
                quinas.Add(eixo.SAt(i, 0.0));
        }

        for (int i = 0; i < quinas.Count; i++)
        {
            if (i == 0 || quinas[i] - quinas[i - 1] > 2.0 * passo)
                acertos.Add(quinas[i] - passo);
            if (i == quinas.Count - 1 || quinas[i + 1] - quinas[i] > 2.0 * passo)
                acertos.Add(quinas[i] + passo);
        }

        return acertos;
    }

    /// <summary>O mesmo profile visto do outro sentido.</summary>
    /// <param name="comprimento">Do eixo, quando o profile nao vai ate a ponta dele (nulo = acaba na ultima PVI).</param>
    public static List<Pvi> Inverter(IReadOnlyList<Pvi> pvis, double? comprimento = null)
    {
        double fim = comprimento ?? pvis[^1].S;
        return pvis.Reverse().Select(p => new Pvi(fim - p.S, p.Z, p.Depois, p.Antes)).ToList();
    }

    // ------------------------------------------------------------------
    // O greide do usuario quando o eixo muda
    // ------------------------------------------------------------------

    /// <summary>Ate onde a rampa da ponta de um greide segue quando o eixo cresce (m); mais que isso e via nova, no terreno.</summary>
    public const double Esticar = 30.0;

    /// <summary>Distancia ate a qual dois pontos do eixo, ou duas estacas, sao a mesma (m).</summary>
    private const double Junto = 0.01;

    /// <summary>
    /// O greide de um eixo cuja geometria mudou, com as estacas contadas do comeco do eixo. As PVIs continuam no mesmo lugar
    /// da rua, tambem com o eixo invertido, puxado pelo comeco ou com outro raio numa curva. Na ponta que andou, a rampa segue
    /// ate ela; se o eixo cresceu muito, ela ganha uma PVI no terreno. O greide que ainda e a reta lancada pelo plugin vai de
    /// novo do terreno de uma ponta ao da outra.
    /// </summary>
    /// <param name="terreno">Elevacao do terreno num ponto (nulo = sem terreno ali).</param>
    public static List<Pvi> NoEixoNovo(IReadOnlyList<Pvi> pvis, GPath antes, GPath agora, bool lancado, Func<V2, double?> terreno)
    {
        if (pvis.Count < 2)
            return pvis.ToList();
        double de = antes.Length, para = agora.Length;
        GPath volta = antes.Reverse(), agoraVolta = agora.Reverse();
        double comeco = Comum(antes, agora), fim = Comum(volta, agoraVolta);
        if (Comum(volta, agora) + Comum(antes, agoraVolta) > comeco + fim)
            return NoEixoNovo(Inverter(pvis, de), volta, agora, lancado, terreno);
        if (lancado)
            return new List<Pvi> { new(0.0, terreno(agora.Start) ?? pvis[0].Z), new(para, terreno(agora.End) ?? pvis[^1].Z) };

        bool mesmoComeco = V2.Dist(antes.Start, agora.Start) < Junto, mesmoFim = V2.Dist(antes.End, agora.End) < Junto;
        List<Pvi> novas = agora.Closed || (mesmoComeco && mesmoFim) ? NoMeio(pvis, de, para, comeco, fim)
            : mesmoFim ? Inverter(NaPonta(Inverter(pvis, de), de, para, terreno(agora.Start)), para)
            : NaPonta(pvis, de, para, terreno(agora.End));
        return DoComeco(novas);
    }

    /// <summary>Ate que estaca os dois caminhos sao o mesmo, contando do comeco.</summary>
    private static double Comum(GPath a, GPath b)
    {
        double fim = Math.Min(a.Length, b.Length), s = 0;
        if (V2.Dist(a.Start, b.Start) >= Junto)
            return 0;
        while (s < fim && V2.Dist(a.PointAt(Math.Min(s + 1.0, fim)), b.PointAt(Math.Min(s + 1.0, fim))) < Junto)
            s = Math.Min(s + 1.0, fim);
        return s;
    }

    /// <summary>
    /// As pontas nao sairam do lugar (mudou um raio, um vertice do meio): o que vem depois do pedaco mudado anda com ele, e as
    /// PVIs de dentro dele se repartem. Onde o eixo encurtou, a curva vertical encurta o que faltar de espaco.
    /// </summary>
    private static List<Pvi> NoMeio(IReadOnlyList<Pvi> pvis, double de, double para, double comeco, double fim)
    {
        fim = Math.Min(fim, Math.Min(de, para) - comeco);
        double Em(double s) => s <= comeco ? s : s >= de - fim ? s + para - de : comeco + ((s - comeco) * (para - fim - comeco) / (de - fim - comeco));
        List<Pvi> novas = pvis.Select(p => p with { S = Em(p.S) }).ToList();
        double Cabe(int i)
        {
            double curvas = i < 0 || i + 1 >= pvis.Count ? 0 : pvis[i].Depois + pvis[i + 1].Antes;
            return curvas > 0 ? Math.Min(1.0, (novas[i + 1].S - novas[i].S) / curvas) : 1.0;
        }

        return novas.Select((p, i) => Math.Min(Cabe(i - 1), Cabe(i)) is < 1.0 and double k ? p with { Antes = p.Antes * k, Depois = p.Depois * k } : p).ToList();
    }

    /// <summary>
    /// A ponta do fim andou, e as estacas contam da outra. Greide que o usuario fez acabar noutro lugar fica como esta; o do
    /// eixo que encurtou para dentro das PVIs tambem: passar da ponta nao atrapalha, e nada do que ele fez se perde.
    /// </summary>
    private static List<Pvi> NaPonta(IReadOnlyList<Pvi> pvis, double de, double para, double? terreno)
    {
        Pvi ultima = pvis[^1], vizinha = pvis[^2];
        if (Math.Abs(ultima.S - de) > Junto)
            return pvis.ToList();
        if (para - de > Esticar)
            return pvis.Append(new Pvi(para, terreno ?? ultima.Z)).ToList();
        if (para < vizinha.S + vizinha.Depois + 1.0)
            return pvis.ToList();
        double rampa = (ultima.Z - vizinha.Z) / (ultima.S - vizinha.S);
        return pvis.Take(pvis.Count - 1).Append(new Pvi(para, ultima.Z + (rampa * (para - ultima.S)))).ToList();
    }

    /// <summary>
    /// Sem o que ficou antes do comeco do eixo, onde o Civil nao aceita PVI. Da curva vertical que passa por ali fica o pedaco
    /// de dentro, que e a mesma parabola.
    /// </summary>
    private static List<Pvi> DoComeco(List<Pvi> pvis)
    {
        List<Pvi> dentro = pvis.Where(p => p.S - p.Antes > Minimo).ToList();
        if (pvis[0].S > -1e-6 || dentro.Count == 0)
            return pvis;
        List<Pvi> feito = new() { new Pvi(0.0, Elevacao(pvis, 0.0)) };
        int corta = pvis.FindIndex(p => p.Curva > 0 && p.S - p.Antes <= Minimo && p.S + p.Depois > 2.0 * Minimo);
        if (corta > 0)
        {
            Pvi p = pvis[corta], seguinte = pvis[corta + 1];
            double meio = (p.S + p.Depois) / 2.0;
            feito.Add(new Pvi(meio, p.Z + ((seguinte.Z - p.Z) / (seguinte.S - p.S) * (meio - p.S)), meio, meio));
        }

        feito.AddRange(dentro);
        return feito;
    }

    /// <summary>Greide destas PVIs num eixo com este comprimento, com as curvas verticais amostradas de 2 em 2 m. Nulo com menos de duas.</summary>
    public static Greide? ParaGreide(IReadOnlyList<Pvi> pvis, double comprimento)
    {
        List<double> estacas = new();
        foreach (Pvi p in pvis)
        {
            int n = p.Curva > 0 ? Math.Clamp((int)Math.Ceiling(p.Curva / 2.0), 2, 2000) : 0;
            for (int i = 0; i <= n; i++)
                estacas.Add(n == 0 ? p.S : p.S - p.Antes + (p.Curva * i / n));
        }

        return pvis.Count < 2 ? null : Greide.DoProfile(estacas.Select(s => (s, Elevacao(pvis, s))), comprimento);
    }

    /// <summary>O mesmo profile so com retas, para quando o Civil recusa uma curva vertical: as curvas viram pontos de metro em metro.</summary>
    public static List<Pvi> SemCurvas(IReadOnlyList<Pvi> pvis)
    {
        List<Pvi> retas = new();
        void Junta(double s)
        {
            if (retas.Count == 0 || s - retas[^1].S > Minimo)
                retas.Add(new Pvi(s, Elevacao(pvis, s)));
        }

        foreach (Pvi p in pvis)
        {
            int n = p.Curva > 0 ? Math.Clamp((int)Math.Ceiling(p.Curva), 2, 200) : 0;
            for (int i = 0; i <= n; i++)
                Junta(n == 0 ? p.S : p.S - p.Antes + (p.Curva * i / n));
        }

        return retas;
    }

    /// <summary>Impressao digital das PVIs (decimos de milimetro).</summary>
    public static string Marca(IEnumerable<Pvi> pvis)
    {
        Impressao m = new();
        foreach (Pvi p in pvis)
            m.Junta(p.S).Junta(p.Z).Junta(p.Antes).Junta(p.Depois);
        return m.ToString();
    }

    // ------------------------------------------------------------------
    // De uma funcao para PVIs
    // ------------------------------------------------------------------

    /// <summary>
    /// PVIs de uma funcao feita de retas e parabolas, de 0 ate o fim: entre duas quebras, uma reta ou uma parabola so.
    /// Trechos vizinhos que cabem na mesma viram um; onde uma nao basta, o trecho e dividido.
    /// </summary>
    private static List<Pvi> Ajustar(Func<double, double> z, IEnumerable<double> quebras, double fim, double folga)
    {
        List<double> s = new() { 0.0 };
        foreach (double q in quebras.OrderBy(q => q))
        {
            if (q - s[^1] > Minimo && fim - q > Minimo)
                s.Add(q);
        }

        s.Add(fim);
        Dictionary<double, double> feitas = new();
        double Z(double x)
        {
            if (!feitas.TryGetValue(x, out double v))
                feitas[x] = v = z(x);
            return v;
        }

        // Parabola por tres pontos: as pontas e o meio.
        double Parabola(double a, double b, double x)
        {
            double u = (x - a) / (b - a), za = Z(a), zb = Z(b), flecha = Z((a + b) / 2.0) - ((za + zb) / 2.0);
            return za + ((zb - za) * u) + (4.0 * flecha * u * (1.0 - u));
        }

        for (int i = 0; i + 1 < s.Count;)
        {
            double a = s[i], b = s[i + 1];
            if (b - a > 1.0 && s.Count < 5000 && new[] { 0.25, 0.75 }.Any(u => Math.Abs(Z(a + ((b - a) * u)) - Parabola(a, b, a + ((b - a) * u))) > Erro))
                s.Insert(i + 1, (a + b) / 2.0);
            else
                i++;
        }

        bool Cabe(int de, int ate)
        {
            for (int i = de; i < ate; i++)
            {
                double meio = (s[i] + s[i + 1]) / 2.0;
                if (Math.Abs(Z(meio) - Parabola(s[de], s[ate], meio)) > folga || (i > de && Math.Abs(Z(s[i]) - Parabola(s[de], s[ate], s[i])) > folga))
                    return false;
            }

            return true;
        }

        List<Pvi> pvis = new() { new Pvi(0.0, Z(0.0)) };
        double rampa = double.NaN;
        for (int de = 0, ate; de < s.Count - 1; de = ate)
        {
            ate = de + 1;
            while (ate < s.Count - 1 && Cabe(de, ate + 1))
                ate++;

            // As tangentes das pontas de uma parabola se cruzam no meio dela: a PVI da curva.
            double a = s[de], b = s[ate], h = b - a, media = (Z(b) - Z(a)) / h, flecha = Z((a + b) / 2.0) - ((Z(a) + Z(b)) / 2.0);
            bool curva = Math.Abs(flecha) > Reta && h > 0.2;
            double entra = curva ? media + (4.0 * flecha / h) : media;
            if (de > 0 && Math.Abs(entra - rampa) > 1e-5)
                pvis.Add(new Pvi(a, Z(a)));
            if (curva)
                pvis.Add(new Pvi((a + b) / 2.0, Z(a) + (entra * h / 2.0), h / 2.0, h / 2.0));
            rampa = curva ? media - (4.0 * flecha / h) : media;
        }

        pvis.Add(new Pvi(fim, Z(fim)));
        return pvis;
    }

    // ------------------------------------------------------------------
    // De PVIs para elevacoes
    // ------------------------------------------------------------------

    /// <summary>Elevacao de um Profile na estaca, com as curvas verticais.</summary>
    public static double Elevacao(IReadOnlyList<Pvi> p, double s)
    {
        if (p.Count < 2)
            return p.Count == 0 ? 0.0 : p[0].Z;
        int i = 1;
        while (i < p.Count - 1 && p[i].S < s)
            i++;

        double Rampa(int k) => (p[k].Z - p[k - 1].Z) / (p[k].S - p[k - 1].S);
        double z = p[i - 1].Z + (Rampa(i) * (s - p[i - 1].S));

        // Afastamento da parabola: cresce com o quadrado da distancia ate a ponta da curva.
        double Curva(int k, double distancia, double lado) =>
            (Rampa(k + 1) - Rampa(k)) * p[k].Antes * p[k].Depois / (2.0 * p[k].Curva) * (distancia / lado) * (distancia / lado);
        if (i < p.Count - 1 && p[i].Antes > 0 && s > p[i].S - p[i].Antes)
            z += Curva(i, s - p[i].S + p[i].Antes, p[i].Antes);
        if (i > 1 && p[i - 1].Depois > 0 && s < p[i - 1].S + p[i - 1].Depois)
            z += Curva(i - 1, p[i - 1].S + p[i - 1].Depois - s, p[i - 1].Depois);
        return z;
    }
}
