// Logica pura do modulo Pavimento (sem tipos da Autodesk): roda nos testes em tests/Pavimento.Calc.Tests.
namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Ponto em planta (coordenadas do desenho, metros).</summary>
public readonly record struct Pt(double X, double Y);

/// <summary>Posicao em relacao ao eixo de referencia: estaca (m ao longo do eixo) e afastamento (+ = direita).</summary>
public readonly record struct EstAf(double Estaca, double Afast);

/// <summary>
/// Eixo de referencia amostrado (Alignment do centro). Converte ponto em planta para estaca/afastamento e de volta.
/// Entre duas amostras a normal e interpolada, de modo que Projetar e Ponto sao inversos exatos um do outro
/// (uma divisa projetada e reconstruida cai no mesmo lugar).
/// </summary>
public sealed class EixoRef
{
    private readonly double[] _s, _x, _y, _nx, _ny;

    public EixoRef(IReadOnlyList<(double Estaca, double X, double Y)> amostras)
    {
        var lista = new List<(double Estaca, double X, double Y)>();
        foreach (var a in amostras)
        {
            if (lista.Count > 0)
            {
                var u = lista[^1];
                if (a.Estaca - u.Estaca < 1e-6 || Math.Abs(a.X - u.X) + Math.Abs(a.Y - u.Y) < 1e-9) continue;
            }
            lista.Add(a);
        }
        if (lista.Count < 2) throw new ArgumentException("O eixo de referencia precisa de pelo menos dois pontos.");
        int n = lista.Count;
        _s = new double[n]; _x = new double[n]; _y = new double[n]; _nx = new double[n]; _ny = new double[n];
        for (int i = 0; i < n; i++) { _s[i] = lista[i].Estaca; _x[i] = lista[i].X; _y[i] = lista[i].Y; }
        // normal (para a direita) de cada trecho e a media nos vertices
        var tx = new double[n - 1]; var ty = new double[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            double dx = _x[i + 1] - _x[i], dy = _y[i + 1] - _y[i], l = Math.Sqrt(dx * dx + dy * dy);
            tx[i] = dx / l; ty[i] = dy / l;
        }
        for (int i = 0; i < n; i++)
        {
            double ax = i == 0 ? tx[0] : i == n - 1 ? tx[n - 2] : tx[i - 1] + tx[i];
            double ay = i == 0 ? ty[0] : i == n - 1 ? ty[n - 2] : ty[i - 1] + ty[i];
            double l = Math.Sqrt(ax * ax + ay * ay);
            if (l < 1e-12) { ax = tx[Math.Min(i, n - 2)]; ay = ty[Math.Min(i, n - 2)]; l = 1; }
            _nx[i] = ay / l; _ny[i] = -ax / l; // direita = tangente girada -90 graus
        }
    }

    public double Inicio => _s[0];
    public double Fim => _s[^1];
    public int Amostras => _s.Length;

    private int Trecho(double s)
    {
        int lo = 0, hi = _s.Length - 2;
        if (s <= _s[0]) return 0;
        if (s >= _s[^1]) return hi;
        while (lo < hi)
        {
            int m = (lo + hi + 1) / 2;
            if (_s[m] <= s) lo = m; else hi = m - 1;
        }
        return lo;
    }

    /// <summary>Ponto em planta na estaca e no afastamento dados (estaca fora do eixo e presa nas pontas).</summary>
    public Pt Ponto(double estaca, double afast)
    {
        double s = Math.Max(_s[0], Math.Min(_s[^1], estaca));
        int i = Trecho(s);
        double t = (s - _s[i]) / (_s[i + 1] - _s[i]);
        double px = _x[i] + t * (_x[i + 1] - _x[i]), py = _y[i] + t * (_y[i + 1] - _y[i]);
        double nx = _nx[i] + t * (_nx[i + 1] - _nx[i]), ny = _ny[i] + t * (_ny[i + 1] - _ny[i]);
        return new Pt(px + afast * nx, py + afast * ny);
    }

    public Pt Ponto(EstAf p) => Ponto(p.Estaca, p.Afast);

    /// <summary>
    /// Como <see cref="Ponto(double, double)"/>, mas estaca antes do inicio ou depois do fim do eixo segue reto pela
    /// tangente da ponta (para o ponto guardado de uma area alem do eixo, ex. a rotatoria no fim da via).
    /// </summary>
    public Pt PontoLivre(double estaca, double afast)
    {
        if (estaca >= _s[0] && estaca <= _s[^1]) return Ponto(estaca, afast);
        bool fim = estaca > _s[^1];
        int i = fim ? _s.Length - 1 : 0, j = fim ? i - 1 : 1;
        double tx = _x[i] - _x[j], ty = _y[i] - _y[j], n = Math.Sqrt(tx * tx + ty * ty);
        if (n < 1e-12) return Ponto(estaca, afast);
        tx /= n; ty /= n;
        double d = fim ? estaca - _s[^1] : _s[0] - estaca;
        return new Pt(_x[i] + d * tx + afast * _nx[i], _y[i] + d * ty + afast * _ny[i]);
    }

    public Pt PontoLivre(EstAf p) => PontoLivre(p.Estaca, p.Afast);

    /// <summary>Como <see cref="Projetar(Pt)"/>, mas fora das pontas a estaca continua (inversa de <see cref="PontoLivre(double, double)"/>).</summary>
    public EstAf ProjetarLivre(Pt p)
    {
        EstAf r = Projetar(p, out bool fora);
        if (!fora) return r;
        bool fim = Math.Abs(r.Estaca - _s[^1]) < Math.Abs(r.Estaca - _s[0]);
        int i = fim ? _s.Length - 1 : 0, j = fim ? i - 1 : 1;
        double tx = _x[i] - _x[j], ty = _y[i] - _y[j], n = Math.Sqrt(tx * tx + ty * ty);
        if (n < 1e-12) return r;
        tx /= n; ty /= n;
        double dx = p.X - _x[i], dy = p.Y - _y[i];
        double nx = _nx[i], ny = _ny[i], nn = nx * nx + ny * ny;
        // p = ponta + d*t + a*n (t e n podem nao ser perpendiculares por causa da normal interpolada): resolve o sistema 2x2
        double det = tx * ny - ty * nx;
        if (Math.Abs(det) < 1e-9 || nn < 1e-12) return r;
        double d = (dx * ny - dy * nx) / det, a = (tx * dy - ty * dx) / det;
        if (d <= 0) return r;
        return new EstAf(fim ? _s[^1] + d : _s[0] - d, a);
    }


    /// <summary>Direcao do eixo (radianos) na estaca.</summary>
    public double Direcao(double estaca)
    {
        int i = Trecho(Math.Max(_s[0], Math.Min(_s[^1], estaca)));
        return Math.Atan2(_y[i + 1] - _y[i], _x[i + 1] - _x[i]);
    }

    /// <summary>Estaca e afastamento do ponto. Fora das pontas do eixo, a estaca fica presa na ponta.</summary>
    public EstAf Projetar(Pt p) => Projetar(p, out _);

    /// <summary>Como Projetar; "fora" diz se o ponto cai antes do inicio ou depois do fim do eixo.</summary>
    public EstAf Projetar(Pt p, out bool fora)
    {
        // trecho mais proximo
        int melhor = 0; double dMelhor = double.MaxValue;
        for (int i = 0; i < _s.Length - 1; i++)
        {
            double dx = _x[i + 1] - _x[i], dy = _y[i + 1] - _y[i];
            double t = ((p.X - _x[i]) * dx + (p.Y - _y[i]) * dy) / (dx * dx + dy * dy);
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            double ex = p.X - (_x[i] + t * dx), ey = p.Y - (_y[i] + t * dy), d = ex * ex + ey * ey;
            if (d < dMelhor) { dMelhor = d; melhor = i; }
        }
        // resolve no trecho (com a normal interpolada); anda para o vizinho se o parametro sair de [0,1]
        int k = melhor; double tk = 0;
        for (int volta = 0; volta < 8; volta++)
        {
            tk = Parametro(k, p);
            if (tk < 0 && k > 0) { k--; continue; }
            if (tk > 1 && k < _s.Length - 2) { k++; continue; }
            break;
        }
        fora = tk < -1e-9 || tk > 1 + 1e-9;
        tk = tk < 0 ? 0 : tk > 1 ? 1 : tk;
        double px = _x[k] + tk * (_x[k + 1] - _x[k]), py = _y[k] + tk * (_y[k + 1] - _y[k]);
        double nx = _nx[k] + tk * (_nx[k + 1] - _nx[k]), ny = _ny[k] + tk * (_ny[k + 1] - _ny[k]);
        double afast = ((p.X - px) * nx + (p.Y - py) * ny) / (nx * nx + ny * ny);
        return new EstAf(_s[k] + tk * (_s[k + 1] - _s[k]), afast);
    }

    // t tal que (p - A - t d) fica paralelo a normal interpolada n0 + t dn: equacao do 2o grau em t
    private double Parametro(int i, Pt p)
    {
        double ax = p.X - _x[i], ay = p.Y - _y[i];
        double dx = _x[i + 1] - _x[i], dy = _y[i + 1] - _y[i];
        double n0x = _nx[i], n0y = _ny[i], dnx = _nx[i + 1] - _nx[i], dny = _ny[i + 1] - _ny[i];
        // cross(a - t d, n0 + t dn) = 0
        double c0 = ax * n0y - ay * n0x;
        double c1 = ax * dny - ay * dnx - (dx * n0y - dy * n0x);
        double c2 = -(dx * dny - dy * dnx);
        if (Math.Abs(c2) < 1e-12 * (Math.Abs(c1) + 1e-12)) return Math.Abs(c1) < 1e-15 ? 0 : -c0 / c1;
        double disc = c1 * c1 - 4 * c2 * c0;
        if (disc < 0) return -c0 / c1;
        double r = Math.Sqrt(disc);
        double t1 = (-c1 + r) / (2 * c2), t2 = (-c1 - r) / (2 * c2);
        // a raiz mais perto de [0,1]
        static double Fora(double t) => t < 0 ? -t : t > 1 ? t - 1 : 0;
        return Fora(t1) <= Fora(t2) ? t1 : t2;
    }
}
