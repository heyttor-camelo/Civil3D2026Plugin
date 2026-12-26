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

    /// <summary>O mesmo profile visto do outro sentido.</summary>
    public static List<Pvi> Inverter(IReadOnlyList<Pvi> pvis)
    {
        double fim = pvis[^1].S;
        return pvis.Reverse().Select(p => new Pvi(fim - p.S, p.Z, p.Depois, p.Antes)).ToList();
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
