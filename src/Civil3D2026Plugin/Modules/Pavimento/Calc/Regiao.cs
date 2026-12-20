using Clipper2Lib;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Area em planta (um ou mais poligonos, com furos). Guarda os caminhos do Clipper em milimetros.</summary>
public sealed class Regiao
{
    internal const double Escala = 1000.0;
    internal readonly Paths64 Caminhos;
    internal readonly double Ox, Oy;

    internal Regiao(Paths64 caminhos, double ox, double oy) { Caminhos = caminhos; Ox = ox; Oy = oy; }

    public bool Vazia => Caminhos.Count == 0;
    /// <summary>Area em m2 (furos descontados).</summary>
    public double Area => Math.Abs(Clipper.Area(Caminhos)) / (Escala * Escala);

    /// <summary>Aneis em coordenadas do desenho. Contorno externo com area positiva (anti-horario), furo negativa.</summary>
    public List<List<Pt>> Aneis()
    {
        var r = new List<List<Pt>>(Caminhos.Count);
        foreach (var c in Caminhos)
        {
            var a = new List<Pt>(c.Count);
            foreach (var p in c) a.Add(new Pt(p.X / Escala + Ox, p.Y / Escala + Oy));
            r.Add(a);
        }
        return r;
    }

    /// <summary>A mesma regiao recuada para dentro (m).</summary>
    internal Regiao Encolher(double m)
        => new(Clipper.InflatePaths(Caminhos, -m * Escala, JoinType.Miter, EndType.Polygon), Ox, Oy);

    public double Perimetro()
    {
        double t = 0;
        foreach (var c in Caminhos)
            for (int i = 0; i < c.Count; i++)
            {
                var a = c[i]; var b = c[(i + 1) % c.Count];
                double dx = a.X - b.X, dy = a.Y - b.Y;
                t += Math.Sqrt(dx * dx + dy * dy);
            }
        return t / Escala;
    }

    /// <summary>Separa em partes ligadas (cada contorno externo com os seus furos).</summary>
    public List<Regiao> Partes()
    {
        var arvore = new PolyTree64();
        var c = new Clipper64();
        c.AddSubject(Caminhos);
        c.Execute(ClipType.Union, FillRule.NonZero, arvore);
        var r = new List<Regiao>();
        void Descer(PolyPath64 no)
        {
            for (int i = 0; i < no.Count; i++)
            {
                var filho = no[i];
                if (!filho.IsHole && filho.Polygon != null)
                {
                    var ps = new Paths64 { filho.Polygon };
                    for (int k = 0; k < filho.Count; k++) if (filho[k].Polygon != null) ps.Add(filho[k].Polygon!);
                    r.Add(new Regiao(ps, Ox, Oy));
                }
                Descer(filho);
            }
        }
        Descer(arvore);
        return r;
    }

    /// <summary>
    /// Pedacos do segmento a-b que ficam dentro da area, na ordem de a para b (cada um com a ponta mais perto de a primeiro).
    /// </summary>
    public List<(Pt A, Pt B)> Corte(Pt a, Pt b)
    {
        var r = new List<(Pt A, Pt B)>();
        if (Vazia) return r;
        Point64 Q(Pt p) => new((long)Math.Round((p.X - Ox) * Escala), (long)Math.Round((p.Y - Oy) * Escala));
        var c = new Clipper64();
        c.AddOpenSubject(new Path64 { Q(a), Q(b) });
        c.AddClip(Caminhos);
        var fechados = new Paths64(); var abertos = new Paths64();
        c.Execute(ClipType.Intersection, FillRule.NonZero, fechados, abertos);
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double T(Pt p) => (p.X - a.X) * dx + (p.Y - a.Y) * dy;
        foreach (var cam in abertos)
        {
            if (cam.Count < 2) continue;
            var p0 = new Pt(cam[0].X / Escala + Ox, cam[0].Y / Escala + Oy);
            var p1 = new Pt(cam[^1].X / Escala + Ox, cam[^1].Y / Escala + Oy);
            r.Add(T(p0) <= T(p1) ? (p0, p1) : (p1, p0));
        }
        r.Sort((x, y) => T(x.A).CompareTo(T(y.A)));
        return r;
    }

    public bool Contem(Pt p)
    {
        var q = new Point64((long)Math.Round((p.X - Ox) * Escala), (long)Math.Round((p.Y - Oy) * Escala));
        int dentro = 0;
        foreach (var c in Caminhos)
        {
            var res = Clipper.PointInPolygon(q, c);
            if (res == PointInPolygonResult.IsOn) return true;
            if (res == PointInPolygonResult.IsInside) dentro += Clipper.Area(c) >= 0 ? 1 : -1;
        }
        return dentro > 0;
    }

    /// <summary>Ponto dentro da area, bom para rotulo (o mais longe das bordas numa malha grossa).</summary>
    public Pt PontoInterno()
    {
        if (Vazia) return new Pt(Ox, Oy);
        var b = Clipper.GetBounds(Caminhos);
        Pt melhor = new((b.left + b.right) * 0.5 / Escala + Ox, (b.top + b.bottom) * 0.5 / Escala + Oy);
        if (Contem(melhor)) return melhor;
        const int n = 12;
        foreach (int passo in new[] { n, n * 3 })
            for (int i = 1; i < passo; i++)
                for (int j = 1; j < passo; j++)
                {
                    var p = new Pt((b.left + (b.right - b.left) * (double)i / passo) / Escala + Ox,
                                   (b.top + (b.bottom - b.top) * (double)j / passo) / Escala + Oy);
                    if (Contem(p)) return p;
                }
        var v = Caminhos[0][0];
        return new Pt(v.X / Escala + Ox, v.Y / Escala + Oy);
    }
}
