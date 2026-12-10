using System;
using System.Collections.Generic;

namespace Civil3D2026Plugin.Modules.FeatureLines;

/// <summary>Um vertice da linha para o weed: posicao e se e PI (false = ponto de elevacao).</summary>
public readonly struct WeedPoint
{
    public WeedPoint(double x, double y, double z, bool isPi)
    {
        X = x;
        Y = y;
        Z = z;
        IsPi = isPi;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    public bool IsPi { get; }
}

/// <summary>Fatores da janela Weed Vertices. Angulo em radianos, rampa em fracao (0.01 = 1%).</summary>
public sealed class WeedOptions
{
    public bool UseAngle { get; set; }
    public double Angle { get; set; }
    public bool UseGrade { get; set; }
    public double Grade { get; set; }
    public bool UseLength { get; set; }
    public double Length { get; set; }
    public bool UseDistance3D { get; set; }
    public double Distance3D { get; set; }

    /// <summary>A unica diferenca para o nativo: com isto ligado nenhum PI sai.</summary>
    public bool OnlyElevationPoints { get; set; }

    public WeedOptions Clone() => (WeedOptions)MemberwiseClone();
}

/// <summary>
/// Regra do WEEDFEATURES nativo, medida no proprio Civil 3D 2026 (10/12/2026, ~60 casos rodados no comando nativo
/// sem tela e comparados ponto a ponto; ver docs/DIARIO.md). Sem tipos do AutoCAD para poder ser conferida fora dele.
///
/// 1) Close Point Removal (distancia 3D), sempre antes dos fatores:
///    a) entre os PIs, em ordem: sai o PI a menos de D (3D, estrito) do ultimo PI mantido; o ultimo PI nunca sai
///       (sai o anterior no lugar dele);
///    b) em cada trecho entre dois PIs mantidos, os pontos de elevacao em ordem: sai o que esta a menos de D do
///       ultimo ponto mantido; no fim do trecho saem os que ficaram a menos de D do PI final.
/// 2) Fatores (Angle, Grade, Length), numa passada em ordem sobre o que sobrou; o vertice sai quando TODOS os
///    fatores marcados sao atendidos, medidos entre o ultimo vertice mantido, o vertice e o seguinte:
///    - Angle: deflexao em planta menor que o angulo;
///    - Grade: diferenca de rampa (dz / distancia em planta, pela corda) menor que a rampa;
///    - Length: distancia em planta do ultimo mantido ao seguinte menor ou igual ao comprimento.
///    Arco conta como corda. Primeiro e ultimo vertice nunca saem.
/// </summary>
public static class FeatureLineWeedCalc
{
    private const double Eps = 1e-9;

    /// <summary>Devolve, para cada vertice, true se ele sai.</summary>
    public static bool[] Weed(IReadOnlyList<WeedPoint> pts, WeedOptions o) => Weed(pts, o, 0, pts.Count - 1);

    /// <summary>Weed so do trecho [first, last] (opcao Partial): as duas pontas do trecho ficam.</summary>
    public static bool[] Weed(IReadOnlyList<WeedPoint> pts, WeedOptions o, int first, int last)
    {
        var removed = new bool[pts.Count];
        first = Math.Max(0, first);
        last = Math.Min(pts.Count - 1, last);
        if (last - first < 2)
            return removed;

        if (o.UseDistance3D && o.Distance3D > 0)
            ClosePoints(pts, o, first, last, removed);
        if (o.UseAngle || o.UseGrade || o.UseLength)
            Factors(pts, o, first, last, removed);
        return removed;
    }

    private static bool Anchor(IReadOnlyList<WeedPoint> pts, int i, int first, int last) =>
        pts[i].IsPi || i == first || i == last;

    private static void ClosePoints(IReadOnlyList<WeedPoint> pts, WeedOptions o, int first, int last, bool[] removed)
    {
        double d = o.Distance3D;

        // a) PIs entre si (as pontas do trecho contam como PI).
        var kept = new List<int> { first };
        for (int i = first + 1; i < last; i++)
        {
            if (!pts[i].IsPi)
                continue;
            if (!o.OnlyElevationPoints && Dist3(pts[kept[^1]], pts[i]) < d)
                removed[i] = true;
            else
                kept.Add(i);
        }

        if (!o.OnlyElevationPoints)
        {
            while (kept.Count > 1 && Dist3(pts[kept[^1]], pts[last]) < d)
            {
                removed[kept[^1]] = true;
                kept.RemoveAt(kept.Count - 1);
            }
        }

        kept.Add(last);

        // b) pontos de elevacao de cada trecho entre PIs mantidos.
        var run = new List<int>();
        for (int k = 0; k + 1 < kept.Count; k++)
        {
            int a = kept[k], b = kept[k + 1];
            run.Clear();
            int lastKept = a;
            for (int i = a + 1; i < b; i++)
            {
                if (removed[i] || pts[i].IsPi)
                    continue;
                if (Dist3(pts[lastKept], pts[i]) < d)
                {
                    removed[i] = true;
                }
                else
                {
                    run.Add(i);
                    lastKept = i;
                }
            }

            while (run.Count > 0 && Dist3(pts[run[^1]], pts[b]) < d)
            {
                removed[run[^1]] = true;
                run.RemoveAt(run.Count - 1);
            }
        }
    }

    private static void Factors(IReadOnlyList<WeedPoint> pts, WeedOptions o, int first, int last, bool[] removed)
    {
        var alive = new List<int>();
        for (int i = first; i <= last; i++)
        {
            if (!removed[i])
                alive.Add(i);
        }

        int prev = alive[0];
        for (int k = 1; k + 1 < alive.Count; k++)
        {
            int cur = alive[k], next = alive[k + 1];
            bool canGo = !(o.OnlyElevationPoints && Anchor(pts, cur, first, last));
            if (canGo && Meets(pts[prev], pts[cur], pts[next], o))
                removed[cur] = true;
            else
                prev = cur;
        }
    }

    private static bool Meets(WeedPoint a, WeedPoint p, WeedPoint b, WeedOptions o)
    {
        double l1 = Dist2(a, p), l2 = Dist2(p, b);
        if (o.UseLength && !(Dist2(a, b) <= o.Length + Eps))
            return false;

        if (o.UseAngle)
        {
            double defl = 0;
            if (l1 > Eps && l2 > Eps)
            {
                double cross = ((p.X - a.X) * (b.Y - p.Y)) - ((p.Y - a.Y) * (b.X - p.X));
                double dot = ((p.X - a.X) * (b.X - p.X)) + ((p.Y - a.Y) * (b.Y - p.Y));
                defl = Math.Abs(Math.Atan2(cross, dot));
            }

            if (!(defl < o.Angle))
                return false;
        }

        if (o.UseGrade)
        {
            double g1 = l1 > Eps ? (p.Z - a.Z) / l1 : 0;
            double g2 = l2 > Eps ? (b.Z - p.Z) / l2 : 0;
            if (!(Math.Abs(g2 - g1) < o.Grade))
                return false;
        }

        return true;
    }

    private static double Dist2(WeedPoint a, WeedPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static double Dist3(WeedPoint a, WeedPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }
}
