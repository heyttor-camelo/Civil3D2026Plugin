using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Desenho 3D em memoria (C# puro): triangulos sombreados e linhas com teste de
// profundidade, sem placa de video. O painel mostra o resultado como imagem; os
// testes gravam a mesma imagem em arquivo.
//
// Coordenadas da cena: metros, relativas a uma origem, X leste, Y norte, Z para
// cima (ja com o exagero vertical).
// =============================================================================

/// <summary>Triangulos e linhas prontos para desenhar.</summary>
internal sealed class Cena3D
{
    public List<float> X { get; } = new();
    public List<float> Y { get; } = new();
    public List<float> Z { get; } = new();

    /// <summary>Tres vertices por triangulo.</summary>
    public List<int> Triangulos { get; } = new();

    /// <summary>Cor (0xRRGGBB) de cada triangulo, ja sombreada.</summary>
    public List<int> Cores { get; } = new();

    /// <summary>Numero de quem usa a cena para achar o que esta sob o cursor (-1 = nada).</summary>
    public List<int> Donos { get; } = new();

    /// <summary>Trechos de linha: vertices, cor, espessura em pixels e ordem (onde coincidem, aparece a maior).</summary>
    public List<(int A, int B, int Cor, float Espessura, int Ordem)> Linhas { get; } = new();

    /// <summary>Quanto a inclinacao conta a mais na sombra: os caimentos de 2 a 4% aparecem sem exagerar o relevo.</summary>
    public float Realce { get; set; } = 5f;

    /// <summary>Ponto da cena que fica na origem (0, 0, 0).</summary>
    public V2 Origem { get; set; }
    public double Base { get; set; }
    public double Exagero { get; set; } = 1.0;

    public int Vertice(double x, double y, double z)
    {
        X.Add((float)x);
        Y.Add((float)y);
        Z.Add((float)z);
        return X.Count - 1;
    }

    /// <summary>Vertice a partir do desenho (elevacao real).</summary>
    public int Vertice(V2 p, double elevacao) => Vertice(p.X - Origem.X, p.Y - Origem.Y, (elevacao - Base) * Exagero);

    /// <summary>Triangulo com a cor do material escurecida conforme a inclinacao e o lado da luz.</summary>
    public void Triangulo(int a, int b, int c, int cor, int dono = -1)
    {
        float ux = X[b] - X[a], uy = Y[b] - Y[a], uz = Z[b] - Z[a];
        float vx = X[c] - X[a], vy = Y[c] - Y[a], vz = Z[c] - Z[a];
        float nx = (uy * vz) - (uz * vy), ny = (uz * vx) - (ux * vz), nz = (ux * vy) - (uy * vx);
        float n = MathF.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
        if (n < 1e-12f)
            return;
        if (nz < 0)
        {
            nx = -nx;
            ny = -ny;
            nz = -nz;
        }

        // Luz de noroeste, alta: planos horizontais ficam na cor do material.
        if (nz > 0.5f * n)
        {
            nx *= Realce;
            ny *= Realce;
            n = MathF.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
        }

        float luz = ((nx * -0.42f) + (ny * 0.38f) + (nz * 0.82f)) / n;
        Triangulos.Add(a);
        Triangulos.Add(b);
        Triangulos.Add(c);
        Cores.Add(Tom(cor, Math.Clamp(0.45f + (0.67f * luz), 0.35f, 1.25f)));
        Donos.Add(dono);
    }

    public static int Tom(int cor, float k)
    {
        int r = Math.Clamp((int)(((cor >> 16) & 255) * k), 0, 255), g = Math.Clamp((int)(((cor >> 8) & 255) * k), 0, 255), b = Math.Clamp((int)((cor & 255) * k), 0, 255);
        return (r << 16) | (g << 8) | b;
    }
}

/// <summary>Ponto de vista: olha para o alvo, girando em volta dele.</summary>
internal sealed class Camera3D
{
    /// <summary>Alvo, em coordenadas da cena.</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }

    /// <summary>De que lado se olha: 0 = do sul para o norte, crescendo no sentido anti-horario.</summary>
    public double Giro { get; set; } = -25.0 * Math.PI / 180.0;

    /// <summary>Altura do olho acima do horizonte (90 graus = de cima).</summary>
    public double Inclinacao { get; set; } = 38.0 * Math.PI / 180.0;

    /// <summary>Metros visiveis na altura da vista, no plano do alvo.</summary>
    public double Altura { get; set; } = 60.0;

    public bool Perspectiva { get; set; } = true;

    private const double MeioAngulo = 16.0 * Math.PI / 180.0;

    public Camera3D Clone() => (Camera3D)MemberwiseClone();

    /// <summary>Distancia do olho ao alvo.</summary>
    public double Distancia => Altura / 2.0 / Math.Tan(MeioAngulo);

    internal Projecao Projetar(int largura, int altura)
    {
        double cg = Math.Cos(Giro), sg = Math.Sin(Giro), ci = Math.Cos(Inclinacao), si = Math.Sin(Inclinacao);

        // Frente: para onde se olha; direita e cima completam a vista.
        (double X, double Y, double Z) frente = (-sg * ci, cg * ci, -si), direita = (cg, sg, 0), cima = (-sg * si, cg * si, ci);
        return new Projecao(this, largura, altura, frente, direita, cima);
    }
}

/// <summary>Conta de uma vista: da cena para a tela e de volta.</summary>
internal readonly struct Projecao
{
    private readonly double _x, _y, _z, _escala, _cx, _cy, _distancia;
    private readonly bool _perspectiva;
    private readonly (double X, double Y, double Z) _f, _d, _c;

    public Projecao(Camera3D cam, int largura, int altura, (double X, double Y, double Z) f, (double X, double Y, double Z) d, (double X, double Y, double Z) c)
    {
        _x = cam.X;
        _y = cam.Y;
        _z = cam.Z;
        _f = f;
        _d = d;
        _c = c;
        _escala = altura / cam.Altura;
        _cx = largura / 2.0;
        _cy = altura / 2.0;
        _distancia = cam.Distancia;
        _perspectiva = cam.Perspectiva;
    }

    /// <summary>Menor distancia a frente do olho que ainda se desenha (fracao da distancia ao alvo).</summary>
    public const double Perto = 0.03;

    /// <summary>Sem perspectiva: ate quantas vezes a distancia do alvo se desenha para la e para ca dele.</summary>
    private const double Longe = 40.0;

    public bool Perspectiva => _perspectiva;

    /// <summary>
    /// Tela (pixels, Y para baixo) e proximidade (maior = mais perto do olho). Atras do olho a proximidade sai
    /// negativa na perspectiva.
    /// </summary>
    public (float X, float Y, float P) Ponto(double x, double y, double z)
    {
        x -= _x;
        y -= _y;
        z -= _z;
        double u = (x * _d.X) + (y * _d.Y) + (z * _d.Z), v = (x * _c.X) + (y * _c.Y) + (z * _c.Z), w = (x * _f.X) + (y * _f.Y) + (z * _f.Z);
        if (!_perspectiva)
            return ((float)(_cx + (u * _escala)), (float)(_cy - (v * _escala)), (float)(Longe - (w / _distancia)));
        double fundo = (w / _distancia) + 1.0;
        if (fundo < Perto)
            return (0, 0, -1);
        double k = _escala / fundo;
        return ((float)(_cx + (u * k)), (float)(_cy - (v * k)), (float)(1.0 / fundo));
    }

    /// <summary>Ponto da cena num pixel, dada a proximidade gravada nele.</summary>
    public (double X, double Y, double Z) Volta(double px, double py, double p)
    {
        double fundo = _perspectiva ? 1.0 / p : 1.0, w = _perspectiva ? (fundo - 1.0) * _distancia : (Longe - p) * _distancia;
        double u = (px - _cx) / _escala * fundo, v = (_cy - py) / _escala * fundo;
        return (_x + (u * _d.X) + (v * _c.X) + (w * _f.X), _y + (u * _d.Y) + (v * _c.Y) + (w * _f.Y), _z + (u * _d.Z) + (v * _c.Z) + (w * _f.Z));
    }

    /// <summary>Ponto em que a linha de visada do pixel fura o plano horizontal na elevacao dada (cena).</summary>
    public (double X, double Y)? NoPlano(double px, double py, double z)
    {
        (double X, double Y, double Z) a = Volta(px, py, _perspectiva ? 1.0 : Longe), b = Volta(px, py, _perspectiva ? 0.5 : Longe - 1.0);
        double dz = b.Z - a.Z;
        if (Math.Abs(dz) < 1e-9)
            return null;
        double t = (z - a.Z) / dz;
        return (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }
}

/// <summary>Imagem com profundidade. Reaproveita a memoria de um desenho para o outro.</summary>
internal sealed class Quadro3D
{
    private const int AlturaFaixa = 32;
    private const int DeLinha = -2;

    /// <summary>Quanto uma linha passa na frente da superficie em que esta (fracao da distancia do olho).</summary>
    private const float Folga = 0.0007f;

    private struct Tela
    {
        public float X0, Y0, P0, X1, Y1, P1, X2, Y2, P2;
        public int Cor, Dono;
    }

    private float[] _sx = Array.Empty<float>(), _sy = Array.Empty<float>(), _sp = Array.Empty<float>();
    private Tela[] _tri = Array.Empty<Tela>();
    private int _n;
    private float[] _prof = Array.Empty<float>();
    private int[] _cor = Array.Empty<int>(), _dono = Array.Empty<int>();
    private int _w, _h, _ss = 1;
    private Projecao _vista;

    public int Largura { get; private set; }

    public int Altura { get; private set; }

    /// <summary>Pixels 0xAARRGGBB da ultima imagem.</summary>
    public int[] Pixels { get; private set; } = Array.Empty<int>();

    /// <summary>Cor do fundo, em cima e embaixo.</summary>
    public (int Cima, int Baixo) Fundo { get; set; } = (0x3A3C40, 0x2B2D30);

    /// <summary>Desenha a cena. Amostras = 2 suaviza as bordas (quatro vezes o trabalho); 1 serve durante o arrasto.</summary>
    public void Desenhar(Cena3D cena, Camera3D camera, int largura, int altura, int amostras)
    {
        Largura = Math.Max(1, largura);
        Altura = Math.Max(1, altura);
        _ss = Math.Clamp(amostras, 1, 3);
        _w = Largura * _ss;
        _h = Altura * _ss;
        _vista = camera.Projetar(_w, _h);

        if (_prof.Length < _w * _h)
        {
            _prof = new float[_w * _h];
            _cor = new int[_w * _h];
            _dono = new int[_w * _h];
        }

        if (Pixels.Length != Largura * Altura)
            Pixels = new int[Largura * Altura];

        Projetar(cena);
        Montar(cena);

        // Faixas horizontais independentes, uma por vez em cada nucleo.
        int faixas = (_h + AlturaFaixa - 1) / AlturaFaixa;
        int[] quantos = new int[faixas + 1];
        for (int i = 0; i < _n; i++)
        {
            (int a, int b) = Faixas(i, faixas);
            for (int f = a; f <= b; f++)
                quantos[f + 1]++;
        }

        for (int f = 0; f < faixas; f++)
            quantos[f + 1] += quantos[f];
        int[] ordem = new int[quantos[faixas]], onde = (int[])quantos.Clone();
        for (int i = 0; i < _n; i++)
        {
            (int a, int b) = Faixas(i, faixas);
            for (int f = a; f <= b; f++)
                ordem[onde[f]++] = i;
        }

        Parallel.For(0, faixas, f =>
        {
            int y0 = f * AlturaFaixa, y1 = Math.Min(_h, y0 + AlturaFaixa);
            Array.Fill(_prof, float.MinValue, y0 * _w, (y1 - y0) * _w);
            Array.Fill(_dono, -1, y0 * _w, (y1 - y0) * _w);
            for (int y = y0; y < y1; y++)
                Array.Fill(_cor, Meio(Fundo.Cima, Fundo.Baixo, (double)y / _h), y * _w, _w);
            for (int k = quantos[f]; k < quantos[f + 1]; k++)
                Pintar(ref _tri[ordem[k]], y0, y1);
        });
        Reduzir();
    }

    private static int Meio(int a, int b, double t)
    {
        int C(int d) => (int)((((a >> d) & 255) * (1 - t)) + (((b >> d) & 255) * t));
        return (C(16) << 16) | (C(8) << 8) | C(0);
    }

    private (int, int) Faixas(int i, int faixas)
    {
        ref Tela t = ref _tri[i];
        float min = Math.Min(t.Y0, Math.Min(t.Y1, t.Y2)), max = Math.Max(t.Y0, Math.Max(t.Y1, t.Y2));
        return (Math.Clamp((int)min / AlturaFaixa, 0, faixas - 1), Math.Clamp((int)max / AlturaFaixa, 0, faixas - 1));
    }

    private void Projetar(Cena3D cena)
    {
        int n = cena.X.Count;
        if (_sx.Length < n)
        {
            _sx = new float[n + (n / 4)];
            _sy = new float[_sx.Length];
            _sp = new float[_sx.Length];
        }

        Projecao vista = _vista;
        void Faixa(int a, int b)
        {
            for (int i = a; i < b; i++)
                (_sx[i], _sy[i], _sp[i]) = vista.Ponto(cena.X[i], cena.Y[i], cena.Z[i]);
        }

        if (n < 8000)
            Faixa(0, n);
        else
            Parallel.For(0, (n + 3999) / 4000, k => Faixa(k * 4000, Math.Min(n, (k + 1) * 4000)));
    }

    private void Montar(Cena3D cena)
    {
        int max = cena.Cores.Count + (cena.Linhas.Count * 2);
        if (_tri.Length < max)
            _tri = new Tela[max + (max / 4)];
        _n = 0;
        for (int t = 0; t < cena.Cores.Count; t++)
        {
            int a = cena.Triangulos[3 * t], b = cena.Triangulos[(3 * t) + 1], c = cena.Triangulos[(3 * t) + 2];
            if (_sp[a] < 0 || _sp[b] < 0 || _sp[c] < 0)
                continue; // atras do olho
            Guardar(_sx[a], _sy[a], _sp[a], _sx[b], _sy[b], _sp[b], _sx[c], _sy[c], _sp[c], cena.Cores[t], cena.Donos[t]);
        }

        // Linhas: retangulos na tela; onde duas coincidem, a de ordem maior sai por ultimo.
        foreach ((int a, int b, int cor, float espessura, _) in cena.Linhas.OrderBy(l => l.Ordem))
        {
            if (_sp[a] < 0 || _sp[b] < 0)
                continue;
            float dx = _sx[b] - _sx[a], dy = _sy[b] - _sy[a], d = MathF.Sqrt((dx * dx) + (dy * dy));
            float meia = espessura * _ss / 2f;
            if (d < 1e-3f)
                continue;
            float nx = -dy / d * meia, ny = dx / d * meia, ex = dx / d * meia * 0.5f, ey = dy / d * meia * 0.5f;
            float pa = _sp[a], pb = _sp[b];
            float ax = _sx[a] - ex, ay = _sy[a] - ey, bx = _sx[b] + ex, by = _sy[b] + ey;
            Guardar(ax + nx, ay + ny, pa, ax - nx, ay - ny, pa, bx - nx, by - ny, pb, cor, DeLinha);
            Guardar(ax + nx, ay + ny, pa, bx - nx, by - ny, pb, bx + nx, by + ny, pb, cor, DeLinha);
        }
    }

    private void Guardar(float x0, float y0, float p0, float x1, float y1, float p1, float x2, float y2, float p2, int cor, int dono)
    {
        if ((x0 < 0 && x1 < 0 && x2 < 0) || (y0 < 0 && y1 < 0 && y2 < 0) || (x0 >= _w && x1 >= _w && x2 >= _w) || (y0 >= _h && y1 >= _h && y2 >= _h))
            return;
        _tri[_n++] = new Tela { X0 = x0, Y0 = y0, P0 = p0, X1 = x1, Y1 = y1, P1 = p1, X2 = x2, Y2 = y2, P2 = p2, Cor = cor, Dono = dono };
    }

    /// <summary>Preenche o triangulo entre as linhas y0 e y1, por linha de varredura.</summary>
    private void Pintar(ref Tela t, int y0, int y1)
    {
        double ax = t.X0, ay = t.Y0, bx = t.X1, by = t.Y1, cx = t.X2, cy = t.Y2;
        double area = ((bx - ax) * (cy - ay)) - ((by - ay) * (cx - ax));
        if (Math.Abs(area) < 1e-9)
            return;

        // Proximidade: plano na tela (exato na perspectiva, porque guarda 1/distancia).
        double dpx = (((t.P1 - (double)t.P0) * (cy - ay)) - ((t.P2 - (double)t.P0) * (by - ay))) / area;
        double dpy = (((t.P2 - (double)t.P0) * (bx - ax)) - ((t.P1 - (double)t.P0) * (cx - ax))) / area;
        double topo = Math.Min(ay, Math.Min(by, cy)), fundo = Math.Max(ay, Math.Max(by, cy));
        int de = Math.Max(y0, (int)Math.Ceiling(topo - 0.5)), ate = Math.Min(y1 - 1, (int)Math.Ceiling(fundo - 0.5) - 1);
        float maior = Math.Max(t.P0, Math.Max(t.P1, t.P2)), menor = Math.Min(t.P0, Math.Min(t.P1, t.P2));
        for (int y = de; y <= ate; y++)
        {
            double yc = y + 0.5, esq = double.MaxValue, dir = double.MinValue;
            Aresta(ax, ay, bx, by);
            Aresta(bx, by, cx, cy);
            Aresta(cx, cy, ax, ay);
            void Aresta(double xa, double ya, double xb, double yb)
            {
                if ((ya <= yc) == (yb <= yc))
                    return;
                double x = xa + ((xb - xa) * (yc - ya) / (yb - ya));
                if (x < esq)
                    esq = x;
                if (x > dir)
                    dir = x;
            }

            int xi = Math.Max(0, (int)Math.Ceiling(esq - 0.5)), xf = Math.Min(_w, (int)Math.Ceiling(dir - 0.5));
            if (xi >= xf)
                continue;
            float p = (float)(t.P0 + ((xi + 0.5 - ax) * dpx) + ((yc - ay) * dpy)), passo = (float)dpx;
            int linha = y * _w;
            for (int i = linha + xi; i < linha + xf; i++, p += passo)
            {
                float q = p > maior ? maior : p < menor ? menor : p;
                if (t.Dono == DeLinha)
                {
                    // A linha nao muda o que esta sob o cursor nem a profundidade dele.
                    if ((_vista.Perspectiva ? q * (1f + Folga) : q + Folga) > _prof[i])
                        _cor[i] = t.Cor;
                }
                else if (q > _prof[i])
                {
                    _prof[i] = q;
                    _cor[i] = t.Cor;
                    _dono[i] = t.Dono;
                }
            }
        }
    }

    private void Reduzir()
    {
        int ss = _ss, w = _w;
        if (ss == 1)
        {
            for (int i = 0; i < Pixels.Length; i++)
                Pixels[i] = _cor[i] | unchecked((int)0xFF000000);
            return;
        }

        int n = ss * ss;
        Parallel.For(0, Altura, y =>
        {
            for (int x = 0; x < Largura; x++)
            {
                int r = 0, g = 0, b = 0;
                for (int j = 0; j < ss; j++)
                {
                    int i = (((y * ss) + j) * w) + (x * ss);
                    for (int k = 0; k < ss; k++, i++)
                    {
                        int c = _cor[i];
                        r += (c >> 16) & 255;
                        g += (c >> 8) & 255;
                        b += c & 255;
                    }
                }

                Pixels[(y * Largura) + x] = unchecked((int)0xFF000000) | (r / n << 16) | (g / n << 8) | (b / n);
            }
        });
    }

    // ------------------------------------------------------------------
    // Da tela para a cena
    // ------------------------------------------------------------------

    /// <summary>O que esta sob o pixel (dono do triangulo e ponto da cena), ou nulo no fundo.</summary>
    public (int Dono, double X, double Y, double Z)? Sob(double x, double y)
    {
        int px = (int)(x * _ss), py = (int)(y * _ss);
        if (px < 0 || py < 0 || px >= _w || py >= _h)
            return null;
        int i = (py * _w) + px;
        if (_prof[i] == float.MinValue || _dono[i] < 0)
            return null;
        (double cx, double cy, double cz) = _vista.Volta(px + 0.5, py + 0.5, _prof[i]);
        return (_dono[i], cx, cy, cz);
    }

    /// <summary>Posicao na imagem de um ponto da cena e se ele esta a vista (nada na frente).</summary>
    public (double X, double Y, bool Visivel)? NaImagem(double x, double y, double z)
    {
        (float sx, float sy, float p) = _vista.Ponto(x, y, z);
        if (p < 0)
            return null;
        int px = (int)sx, py = (int)sy;
        bool dentro = px >= 0 && py >= 0 && px < _w && py < _h;
        bool visivel = dentro && (_vista.Perspectiva ? p * 1.002f : p + 0.002f) >= _prof[(py * _w) + px];
        return (sx / _ss, sy / _ss, visivel);
    }

    /// <summary>Ponto do plano horizontal (elevacao da cena) sob o pixel.</summary>
    public (double X, double Y)? NoPlano(double x, double y, double z) => _vista.NoPlano(x * _ss, y * _ss, z);
}
