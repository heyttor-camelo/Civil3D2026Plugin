// Logica pura do modulo Pavimento (sem tipos da Autodesk): roda nos testes em tests/Pavimento.Calc.Tests.
namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>
/// Sentido proprio do percurso de um trecho numa area a parte (pedido do Heyvid em 29/12/2026): em vez das estacas do eixo
/// principal, o trecho vai de uma distancia a outra ao longo de uma direcao qualquer, com os cortes perpendiculares a ela.
/// Origem e angulo em coordenadas do desenho, para valer de novo depois da releitura dos XREFs.
/// </summary>
public readonly record struct SentidoArea(double X, double Y, double Angulo)
{
    public Pt Origem => new(X, Y);
    public double Dx => Math.Cos(Angulo);
    public double Dy => Math.Sin(Angulo);

    /// <summary>Distancia do ponto ao longo do sentido, a partir da origem.</summary>
    public double Medir(Pt p) => (p.X - X) * Dx + (p.Y - Y) * Dy;

    /// <summary>Afastamento do ponto (+ = a direita de quem anda no sentido).</summary>
    public double Lateral(Pt p) => (p.X - X) * Dy - (p.Y - Y) * Dx;

    /// <summary>Ponto a distancia d ao longo do sentido e com o afastamento dado (+ = direita).</summary>
    public Pt Ponto(double d, double lateral = 0) => new(X + d * Dx + lateral * Dy, Y + d * Dy - lateral * Dx);

    /// <summary>Menor e maior distancia e afastamento dos pontos.</summary>
    public (double DMin, double DMax, double LMin, double LMax) Limites(IEnumerable<Pt> pontos)
    {
        double a = double.MaxValue, b = double.MinValue, c = double.MaxValue, d = double.MinValue;
        foreach (Pt p in pontos)
        {
            double m = Medir(p), l = Lateral(p);
            a = Math.Min(a, m); b = Math.Max(b, m); c = Math.Min(c, l); d = Math.Max(d, l);
        }
        return (a, b, c, d);
    }

    public (double DMin, double DMax, double LMin, double LMax) Limites(Regiao r) => Limites(r.Aneis().SelectMany(x => x));

    /// <summary>Retangulo entre as distancias d1 e d2, com folga lateral (contorno no sentido anti-horario).</summary>
    public List<Pt> Faixa(double d1, double d2, double lMin, double lMax)
    {
        if (d2 < d1) (d1, d2) = (d2, d1);
        return new List<Pt> { Ponto(d1, lMax), Ponto(d2, lMax), Ponto(d2, lMin), Ponto(d1, lMin) };
    }

    /// <summary>
    /// Eixo reto no sentido (estaca = distancia), da distancia de ate a de ate: e o que as placas do PED seguem num trecho com
    /// sentido proprio.
    /// </summary>
    public EixoRef ComoEixo(double de, double ate)
        => new(new[] { (de, Ponto(de).X, Ponto(de).Y), (ate, Ponto(ate).X, Ponto(ate).Y) });

    /// <summary>Angulo normalizado em (-pi, pi].</summary>
    public static double Normalizar(double a)
    {
        a = Math.IEEERemainder(a, 2 * Math.PI);
        return a <= -Math.PI ? a + 2 * Math.PI : a;
    }

    /// <summary>
    /// Direcoes proprias da area (os "x e y locais" dela): o lado maior e o menor do retangulo de menor area que a contem
    /// (testado nas arestas do fecho convexo). Ao longo = lado maior. Direcao perto da do eixo (ate 60 graus): no sentido das
    /// estacas; mais atravessada que isso (rua lateral): saindo do eixo para fora, o trecho comeca junto da via.
    /// </summary>
    public static SentidoArea DaArea(Regiao area, bool aoLongo, Func<Pt, Pt>? direcaoDoEixo = null, Func<Pt, Pt>? pontoNoEixo = null)
    {
        List<Pt> pts = area.Aneis().SelectMany(x => x).ToList();
        List<Pt> h = Fecho(pts);
        double melhor = double.MaxValue, ang = 0, larg = 0, alt = 0;
        for (int i = 0; i < h.Count; i++)
        {
            Pt a = h[i], b = h[(i + 1) % h.Count];
            double t = Math.Atan2(b.Y - a.Y, b.X - a.X);
            var s = new SentidoArea(0, 0, t);
            var (d1, d2, l1, l2) = s.Limites(h);
            double ar = (d2 - d1) * (l2 - l1);
            if (ar < melhor - 1e-9) { melhor = ar; ang = t; larg = d2 - d1; alt = l2 - l1; }
        }
        // ang acompanha o lado de comprimento larg; o outro lado e ang + 90
        bool primeiroMaior = larg >= alt;
        double dir = aoLongo == primeiroMaior ? ang : ang + Math.PI / 2;
        Pt centro = new(pts.Average(p => p.X), pts.Average(p => p.Y));
        if (direcaoDoEixo != null)
        {
            Pt e = direcaoDoEixo(centro);
            double ce = Math.Cos(dir) * e.X + Math.Sin(dir) * e.Y;
            if (Math.Abs(ce) >= 0.5 || pontoNoEixo == null) { if (ce < 0) dir += Math.PI; }
            else
            {
                Pt q = pontoNoEixo(centro);
                if (Math.Cos(dir) * (centro.X - q.X) + Math.Sin(dir) * (centro.Y - q.Y) < 0) dir += Math.PI;
            }
        }
        dir = Normalizar(dir);
        var sen = new SentidoArea(centro.X, centro.Y, dir);
        // origem no comeco da area, para as distancias comecarem do zero
        var lim = sen.Limites(pts);
        Pt o = sen.Ponto(lim.DMin);
        return new SentidoArea(o.X, o.Y, dir);
    }

    private static List<Pt> Fecho(List<Pt> pts)
    {
        var p = pts.Distinct().OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        if (p.Count < 3) return p;
        static double Cruz(Pt o, Pt a, Pt b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var h = new List<Pt>();
        foreach (Pt q in p) { while (h.Count >= 2 && Cruz(h[^2], h[^1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
        int baixo = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--) { while (h.Count >= baixo && Cruz(h[^2], h[^1], p[i]) <= 0) h.RemoveAt(h.Count - 1); h.Add(p[i]); }
        h.RemoveAt(h.Count - 1);
        return h;
    }
}
