using System.Globalization;
using System.Text;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Familia de linhas de um Hatch pattern (.pat): angulo (graus), origem, deslocamento e tracos.</summary>
public sealed record LinhaPat(double Angulo, double X, double Y, double Dx, double Dy, double[] Tracos);

/// <summary>Um Hatch pattern lido de um arquivo .pat. Sem linhas = SOLID.</summary>
public sealed record PadraoPat(string Nome, string Descricao, IReadOnlyList<LinhaPat> Linhas);

/// <summary>Segmento da amostra do pattern (pontos iguais = ponto).</summary>
public readonly record struct SegPat(double X1, double Y1, double X2, double Y2);

/// <summary>
/// Leitor de arquivos .pat do AutoCAD (acad.pat, acadiso.pat e os avulsos das pastas de Support) e gerador da amostra
/// desenhada na janela de escolha do Hatch pattern. Logica pura, sem AutoCAD (testada em Pavimento.Calc.Tests).
/// </summary>
public static class LeitorPat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Le o texto de um .pat: UTF-8 ou UTF-16 com BOM, UTF-8 valido sem BOM, senao Windows-1252 (Latin-1).</summary>
    public static string Texto(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    /// <summary>Patterns do texto de um .pat, na ordem do arquivo. Linhas com erro sao ignoradas.</summary>
    public static List<PadraoPat> Ler(string texto)
    {
        var lista = new List<PadraoPat>();
        string? nome = null, desc = null;
        List<LinhaPat>? linhas = null;
        void Fechar()
        {
            if (nome != null) lista.Add(new PadraoPat(nome, desc ?? "", linhas ?? new List<LinhaPat>()));
            nome = null; desc = null; linhas = null;
        }
        foreach (string bruta in texto.Split('\n'))
        {
            string l = bruta.Trim().TrimEnd('\r');
            int c = l.IndexOf(';');
            if (c >= 0) l = l.Substring(0, c).Trim();
            if (l.Length == 0) continue;
            if (l[0] == '*')
            {
                Fechar();
                int v = l.IndexOf(',');
                nome = (v < 0 ? l.Substring(1) : l.Substring(1, v - 1)).Trim();
                desc = v < 0 ? "" : l.Substring(v + 1).Trim();
                linhas = new List<LinhaPat>();
                if (nome.Length == 0) nome = null;
                continue;
            }
            if (nome == null || linhas == null) continue;
            string[] p = l.Split(',');
            if (p.Length < 5) continue;
            var n = new double[p.Length];
            bool ok = true;
            for (int i = 0; i < p.Length && ok; i++) ok = double.TryParse(p[i].Trim(), NumberStyles.Float, Inv, out n[i]);
            if (!ok) continue;
            linhas.Add(new LinhaPat(n[0], n[1], n[2], n[3], n[4], n.Skip(5).ToArray()));
        }
        Fechar();
        return lista;
    }

    /// <summary>Tamanho de uma repeticao do pattern (maior espacamento entre linhas ou comprimento de traco), sem escala.</summary>
    public static double Modulo(PadraoPat p)
    {
        double m = 0;
        foreach (LinhaPat f in p.Linhas)
        {
            m = Math.Max(m, Math.Abs(f.Dy));
            m = Math.Max(m, f.Tracos.Sum(t => Math.Abs(t)));
        }
        return m;
    }

    /// <summary>
    /// Segmentos do pattern dentro da caixa [0,lado]x[0,lado], com a escala que mostra umas <paramref name="repeticoes"/>
    /// repeticoes. Para no limite de segmentos (amostra leve). Vazio para SOLID.
    /// </summary>
    public static List<SegPat> Amostra(PadraoPat p, double lado, double repeticoes = 3, int limite = 6000)
    {
        double mod = Modulo(p);
        double escala = mod > 1e-9 ? lado / (repeticoes * mod) : 1;
        return Segmentos(p, 0, 0, lado, lado, escala, limite);
    }

    /// <summary>Segmentos do pattern na escala dada, cortados pela caixa (x0,y0)-(x1,y1).</summary>
    public static List<SegPat> Segmentos(PadraoPat p, double x0, double y0, double x1, double y1, double escala, int limite = 6000)
    {
        var r = new List<SegPat>();
        var cantos = new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1) };
        foreach (LinhaPat f in p.Linhas)
        {
            double a = f.Angulo * Math.PI / 180.0;
            double ux = Math.Cos(a), uy = Math.Sin(a), vx = -uy, vy = ux;
            double ox = f.X * escala, oy = f.Y * escala, dx = f.Dx * escala, dy = f.Dy * escala;
            double[] tr = f.Tracos.Select(t => t * escala).ToArray();
            double periodo = tr.Sum(t => Math.Abs(t));
            // linhas da familia: k = 0, +-1, ...; a linha k passa por O + k(dx u + dy v)
            int kMin = 0, kMax = 0;
            if (Math.Abs(dy) > 1e-12)
            {
                double dMin = double.MaxValue, dMax = double.MinValue;
                foreach (var (cx, cy) in cantos)
                {
                    double d = (cx - ox) * vx + (cy - oy) * vy;
                    dMin = Math.Min(dMin, d); dMax = Math.Max(dMax, d);
                }
                double k1 = dMin / dy, k2 = dMax / dy;
                kMin = (int)Math.Floor(Math.Min(k1, k2)) - 1;
                kMax = (int)Math.Ceiling(Math.Max(k1, k2)) + 1;
                if ((long)kMax - kMin > 4000) continue;
            }
            for (int k = kMin; k <= kMax; k++)
            {
                double px = ox + k * (dx * ux + dy * vx), py = oy + k * (dx * uy + dy * vy);
                double tMin = double.MaxValue, tMax = double.MinValue;
                foreach (var (cx, cy) in cantos)
                {
                    double t = (cx - px) * ux + (cy - py) * uy;
                    tMin = Math.Min(tMin, t); tMax = Math.Max(tMax, t);
                }
                if (tr.Length == 0 || periodo < 1e-12)
                {
                    Adicionar(r, px, py, ux, uy, tMin, tMax, x0, y0, x1, y1);
                    if (r.Count >= limite) return r;
                    continue;
                }
                double t0 = Math.Floor(tMin / periodo) * periodo;
                for (double t = t0; t < tMax;)
                {
                    foreach (double d in tr)
                    {
                        double c = Math.Abs(d);
                        if (d >= 0 && t + c >= tMin && t <= tMax)
                        {
                            Adicionar(r, px, py, ux, uy, t, t + c, x0, y0, x1, y1);
                            if (r.Count >= limite) return r;
                        }
                        t += c;
                    }
                }
            }
        }
        return r;
    }

    // corte do segmento P + t u, t em [ta,tb], pela caixa (Liang-Barsky)
    private static void Adicionar(List<SegPat> r, double px, double py, double ux, double uy, double ta, double tb,
        double x0, double y0, double x1, double y1)
    {
        double ax = px + ta * ux, ay = py + ta * uy, bx = px + tb * ux, by = py + tb * uy;
        double ddx = bx - ax, ddy = by - ay, u1 = 0, u2 = 1;
        bool Corta(double pp, double q)
        {
            if (Math.Abs(pp) < 1e-15) return q >= 0;
            double t = q / pp;
            if (pp < 0) { if (t > u2) return false; if (t > u1) u1 = t; }
            else { if (t < u1) return false; if (t < u2) u2 = t; }
            return true;
        }
        if (!Corta(-ddx, ax - x0) || !Corta(ddx, x1 - ax) || !Corta(-ddy, ay - y0) || !Corta(ddy, y1 - ay)) return;
        r.Add(new SegPat(ax + u1 * ddx, ay + u1 * ddy, ax + u2 * ddx, ay + u2 * ddy));
    }
}
