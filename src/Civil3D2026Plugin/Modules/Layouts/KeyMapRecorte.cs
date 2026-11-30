using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Geometry;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Recorte geometrico do mapa-chave (sem XCLIP): tudo o que entra no mapa e cortado pelo contorno
/// (mascara e/ou janela do lugar no papel) antes de ser desenhado. Contas so com pontos 2D.
/// </summary>
internal static class KeyMapRecorte
{
    private const double Eps = 1e-9;

    public static double Area(IReadOnlyList<Point2d> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++)
        {
            Point2d u = p[i], v = p[(i + 1) % p.Count];
            a += u.X * v.Y - v.X * u.Y;
        }
        return a / 2;
    }

    /// <summary>Ponto dentro do poligono (par-impar).</summary>
    public static bool Dentro(Point2d q, IReadOnlyList<Point2d> poly)
    {
        bool d = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Point2d a = poly[i], b = poly[j];
            if ((a.Y > q.Y) != (b.Y > q.Y) && q.X < (b.X - a.X) * (q.Y - a.Y) / (b.Y - a.Y) + a.X)
                d = !d;
        }
        return d;
    }

    /// <summary>Partes de uma polilinha (aberta) que ficam dentro do poligono (qualquer poligono simples).</summary>
    public static List<Point2d[]> Linha(IReadOnlyList<Point2d> pts, IReadOnlyList<Point2d> poly)
    {
        var saida = new List<Point2d[]>();
        var atual = new List<Point2d>();
        void Fechar()
        {
            if (atual.Count >= 2)
                saida.Add(atual.ToArray());
            atual = new List<Point2d>();
        }
        void Por(Point2d p)
        {
            if (atual.Count == 0 || atual[^1].GetDistanceTo(p) > 1e-7)
                atual.Add(p);
        }

        for (int i = 0; i + 1 < pts.Count; i++)
        {
            Point2d a = pts[i], b = pts[i + 1];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            if (Math.Abs(dx) < Eps && Math.Abs(dy) < Eps)
                continue;
            // Parametros onde o segmento cruza as arestas do poligono.
            var ts = new List<double> { 0, 1 };
            for (int k = 0, j = poly.Count - 1; k < poly.Count; j = k++)
            {
                Point2d c = poly[j], d = poly[k];
                double ex = d.X - c.X, ey = d.Y - c.Y;
                double den = dx * ey - dy * ex;
                if (Math.Abs(den) < Eps)
                    continue;
                double t = ((c.X - a.X) * ey - (c.Y - a.Y) * ex) / den;
                double u = ((c.X - a.X) * dy - (c.Y - a.Y) * dx) / den;
                if (t > 0 && t < 1 && u >= 0 && u <= 1)
                    ts.Add(t);
            }
            ts.Sort();
            for (int k = 0; k + 1 < ts.Count; k++)
            {
                double t0 = ts[k], t1 = ts[k + 1];
                if (t1 - t0 < 1e-12)
                    continue;
                double tm = (t0 + t1) / 2;
                bool dentro = Dentro(new Point2d(a.X + dx * tm, a.Y + dy * tm), poly);
                if (dentro)
                {
                    Por(new Point2d(a.X + dx * t0, a.Y + dy * t0));
                    Por(new Point2d(a.X + dx * t1, a.Y + dy * t1));
                }
                else
                {
                    Fechar();
                }
            }
        }
        Fechar();
        return saida;
    }

    /// <summary>
    /// Intersecao de um poligono qualquer (sujeito) com um poligono CONVEXO (recorte), por
    /// Sutherland-Hodgman. Devolve o contorno resultante (vazio se nao ha intersecao).
    /// </summary>
    public static Point2d[] PorConvexo(IReadOnlyList<Point2d> sujeito, IReadOnlyList<Point2d> convexo)
    {
        if (sujeito.Count < 3 || convexo.Count < 3)
            return Array.Empty<Point2d>();
        double sinal = Area(convexo) >= 0 ? 1 : -1;
        List<Point2d> saida = sujeito.ToList();
        for (int i = 0; i < convexo.Count && saida.Count > 0; i++)
        {
            Point2d a = convexo[i], b = convexo[(i + 1) % convexo.Count];
            double ex = b.X - a.X, ey = b.Y - a.Y;
            if (Math.Abs(ex) < Eps && Math.Abs(ey) < Eps)
                continue;
            double Lado(Point2d p) => sinal * (ex * (p.Y - a.Y) - ey * (p.X - a.X));
            var entrada = saida;
            saida = new List<Point2d>(entrada.Count + 4);
            for (int k = 0; k < entrada.Count; k++)
            {
                Point2d p = entrada[k], q = entrada[(k + 1) % entrada.Count];
                double lp = Lado(p), lq = Lado(q);
                if (lp >= 0)
                    saida.Add(p);
                if ((lp >= 0) != (lq >= 0))
                {
                    double t = lp / (lp - lq);
                    saida.Add(new Point2d(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t));
                }
            }
        }
        // Tira pontos repetidos.
        var limpo = new List<Point2d>();
        foreach (Point2d p in saida)
            if (limpo.Count == 0 || limpo[^1].GetDistanceTo(p) > 1e-7)
                limpo.Add(p);
        if (limpo.Count > 1 && limpo[0].GetDistanceTo(limpo[^1]) < 1e-7)
            limpo.RemoveAt(limpo.Count - 1);
        return limpo.Count >= 3 && Math.Abs(Area(limpo)) > 1e-9 ? limpo.ToArray() : Array.Empty<Point2d>();
    }

    /// <summary>Quadrilatero e convexo (e nao degenerado)?</summary>
    public static bool Convexo(IReadOnlyList<Point2d> p)
    {
        int sinal = 0;
        for (int i = 0; i < p.Count; i++)
        {
            Point2d a = p[i], b = p[(i + 1) % p.Count], c = p[(i + 2) % p.Count];
            double z = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (Math.Abs(z) < 1e-12)
                continue;
            int s = z > 0 ? 1 : -1;
            if (sinal == 0)
                sinal = s;
            else if (s != sinal)
                return false;
        }
        return sinal != 0;
    }
}
