using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>O que aparece na vista 3D da rede.</summary>
internal sealed class OpcoesCena
{
    /// <summary>Triangulos da malha.</summary>
    public bool Malha { get; set; }

    /// <summary>Curvas de nivel da pista e da sarjeta.</summary>
    public bool Curvas { get; set; }

    /// <summary>Distancia entre curvas (0 = conforme o desnivel).</summary>
    public double Intervalo { get; set; }

    public bool Sinalizacao { get; set; } = true;

    public double Exagero { get; set; } = 1.0;
}

/// <summary>Monta a cena 3D a partir da malha da rede (C# puro, sem AutoCAD).</summary>
internal static class ViarioCena3D
{
    public static int Cor(MaterialMalha m) => m switch
    {
        MaterialMalha.Asfalto => 0x63676D,
        MaterialMalha.Sarjeta => 0xA5A39C,
        MaterialMalha.MeioFio => 0xD9D7D0,
        MaterialMalha.Calcada => 0xBCB09A,
        MaterialMalha.Canteiro => 0x7E9A5B,
        MaterialMalha.Ilha => 0xB5AE9F,
        _ => 0x4A453C
    };

    public static string Nome(MaterialMalha m) => m switch
    {
        MaterialMalha.Asfalto => "Pista",
        MaterialMalha.Sarjeta => "Sarjeta",
        MaterialMalha.MeioFio => "Meio-fio",
        MaterialMalha.Calcada => "Calcada",
        MaterialMalha.Canteiro => "Canteiro",
        MaterialMalha.Ilha => "Ilha",
        _ => ""
    };

    private const int CorTerra = 0x6A5C4A;
    private const int CorMalha = 0x34373B;
    private const int CorBorda = 0x4B4A46;
    private const int CorEixo = 0xE0A030;
    private const int CorCurva = 0x59B7E8;

    public static Cena3D Montar(ViarioMalha malha, OpcoesCena op, IReadOnlyList<MarkLine>? sinalizacao = null)
    {
        Triangulacao t = malha.Triangulos;
        Cena3D cena = new() { Exagero = Math.Max(op.Exagero, 0.1) };

        // Origem no meio da via, na elevacao mais baixa: numeros pequenos na cena.
        Box2 caixa = Box2.Empty;
        double menor = double.MaxValue;
        for (int i = 0; i < t.Triangulos; i++)
        {
            if (!ViarioMalha.DaVia(malha.Materiais[i]))
                continue;
            (int a, int b, int c) = t.Triangulo(i);
            foreach (int v in new[] { a, b, c })
            {
                caixa = caixa.Add(t.Ponto(v));
                menor = Math.Min(menor, malha.Baixo(v));
            }
        }

        if (caixa.IsEmpty)
            return cena;
        cena.Origem = new V2((caixa.MinX + caixa.MaxX) / 2.0, (caixa.MinY + caixa.MaxY) / 2.0);
        cena.Base = menor;

        // Cada vertice da malha vira ate dois na cena: embaixo e em cima do meio-fio.
        int[] baixo = Enumerable.Repeat(-1, t.Vertices).ToArray(), alto = Enumerable.Repeat(-1, t.Vertices).ToArray();
        int Baixo(int v) => baixo[v] >= 0 ? baixo[v] : baixo[v] = cena.Vertice(t.Ponto(v), malha.Baixo(v));
        int Alto(int v) => alto[v] >= 0 ? alto[v] : alto[v] = cena.Vertice(t.Ponto(v), malha.Alto(v));

        for (int i = 0; i < t.Triangulos; i++)
        {
            MaterialMalha m = malha.Materiais[i];
            if (!ViarioMalha.DaVia(m))
                continue;
            (int a, int b, int c) = t.Triangulo(i);
            bool cima = ViarioMalha.NoAlto(m);
            int va = cima ? Alto(a) : Baixo(a), vb = cima ? Alto(b) : Baixo(b), vc = cima ? Alto(c) : Baixo(c);
            cena.Triangulo(va, vb, vc, Cor(m), i);
            if (!op.Malha)
                continue;
            int[] v = { a, b, c }, w = { va, vb, vc };
            for (int k = 0; k < 3; k++)
            {
                int o = t.Vizinho(i, k);
                if (o < i || malha.Materiais[o] != m)
                    cena.Linhas.Add((w[k], w[(k + 1) % 3], CorMalha, 0.7f, 0));
            }
        }

        // A face em pe tem dono (o triangulo de cima): com o cursor nela a vista tambem diz onde ele esta.
        foreach ((int a, int b, int deCima) in malha.Degraus())
        {
            int a0 = Baixo(a), b0 = Baixo(b), a1 = Alto(a), b1 = Alto(b);
            cena.Triangulo(a0, b0, b1, Cena3D.Tom(Cor(MaterialMalha.MeioFio), 0.92f), deCima);
            cena.Triangulo(a0, b1, a1, Cena3D.Tom(Cor(MaterialMalha.MeioFio), 0.92f), deCima);
            cena.Linhas.Add((a1, b1, CorBorda, 0.8f, 1));
            cena.Linhas.Add((a0, b0, CorBorda, 0.8f, 1));
        }

        // Saia de terra em volta, para a via ter corpo.
        double saia = 0.45 / cena.Exagero;
        Dictionary<int, int> fundo = new();
        int Fundo(int v)
        {
            if (!fundo.TryGetValue(v, out int f))
                fundo[v] = f = cena.Vertice(t.Ponto(v), malha.Baixo(v) - saia);
            return f;
        }

        foreach ((int a, int b, MaterialMalha m) in malha.Contorno())
        {
            int a1 = ViarioMalha.NoAlto(m) ? Alto(a) : Baixo(a), b1 = ViarioMalha.NoAlto(m) ? Alto(b) : Baixo(b);
            cena.Triangulo(Fundo(a), Fundo(b), b1, CorTerra);
            cena.Triangulo(Fundo(a), b1, a1, CorTerra);
        }

        foreach (LinhaMalha linha in malha.Linhas)
        {
            bool eixo = linha.Tipo == TipoLinhaMalha.Eixo;
            if (eixo ? !op.Malha : linha.Tipo is not (TipoLinhaMalha.Pista or TipoLinhaMalha.Costas))
                continue;
            int anterior = -1;
            foreach ((V2 p, double b, double a) in linha.Pontos)
            {
                int v = cena.Vertice(p, linha.Tipo == TipoLinhaMalha.Costas ? a : b);
                if (anterior >= 0)
                    cena.Linhas.Add((anterior, v, eixo ? CorEixo : CorBorda, eixo ? 1.3f : 0.7f, eixo ? 3 : 1));
                anterior = v;
            }
        }

        if (op.Curvas)
            Curvas(cena, malha, op.Intervalo);
        if (op.Sinalizacao && sinalizacao is not null)
            Pintura(cena, malha, sinalizacao);
        return cena;
    }

    // ------------------------------------------------------------------
    // Curvas de nivel
    // ------------------------------------------------------------------

    /// <summary>Intervalo redondo que da umas 25 curvas no desnivel da pista.</summary>
    public static double IntervaloAutomatico(ViarioMalha malha)
    {
        double min = double.MaxValue, max = double.MinValue;
        Triangulacao t = malha.Triangulos;
        for (int i = 0; i < t.Triangulos; i++)
        {
            if (malha.Materiais[i] is not (MaterialMalha.Asfalto or MaterialMalha.Sarjeta))
                continue;
            (int a, int b, int c) = t.Triangulo(i);
            foreach (int v in new[] { a, b, c })
            {
                min = Math.Min(min, malha.Baixo(v));
                max = Math.Max(max, malha.Baixo(v));
            }
        }

        double faixa = max - min;
        foreach (double d in new[] { 0.01, 0.02, 0.05, 0.10, 0.20, 0.50, 1.0, 2.0, 5.0 })
        {
            if (faixa / d <= 30.0)
                return d;
        }

        return 10.0;
    }

    private static void Curvas(Cena3D cena, ViarioMalha malha, double intervalo)
    {
        if (intervalo <= 0)
            intervalo = IntervaloAutomatico(malha);
        Triangulacao t = malha.Triangulos;
        for (int i = 0; i < t.Triangulos; i++)
        {
            if (malha.Materiais[i] is not (MaterialMalha.Asfalto or MaterialMalha.Sarjeta))
                continue;
            (int a, int b, int c) = t.Triangulo(i);
            (V2 P, double Z)[] v = { (t.Ponto(a), malha.Baixo(a)), (t.Ponto(b), malha.Baixo(b)), (t.Ponto(c), malha.Baixo(c)) };
            double min = Math.Min(v[0].Z, Math.Min(v[1].Z, v[2].Z)), max = Math.Max(v[0].Z, Math.Max(v[1].Z, v[2].Z));
            for (double n = Math.Ceiling(min / intervalo); n * intervalo < max; n++)
            {
                double z = n * intervalo;
                int anterior = -1;
                for (int k = 0; k < 3; k++)
                {
                    (V2 p, double zp) = v[k];
                    (V2 q, double zq) = v[(k + 1) % 3];
                    if ((zp > z) == (zq > z))
                        continue;
                    int x = cena.Vertice(p + ((q - p) * ((z - zp) / (zq - zp))), z);
                    if (anterior >= 0)
                        cena.Linhas.Add((anterior, x, CorCurva, Math.Abs(n % 5) < 0.5 ? 1.8f : 1.0f, 2));
                    anterior = x;
                }
            }
        }
    }

    // ------------------------------------------------------------------
    // Pintura da pista
    // ------------------------------------------------------------------

    private static void Pintura(Cena3D cena, ViarioMalha malha, IReadOnlyList<MarkLine> sinalizacao)
    {
        foreach (MarkLine marca in sinalizacao)
        {
            int cor = marca.Red ? 0xB04A3A : marca.Yellow ? 0xE8B830 : 0xF2F2EE;
            double meia = marca.Width / 2.0;
            foreach (Seg seg in marca.Segs)
            {
                int n = Math.Max(1, Math.Max((int)Math.Ceiling(seg.Length / 1.5), (int)Math.Ceiling(Math.Abs(seg.Sweep) / 0.12)));
                (int A, int B)? anterior = null;
                for (int i = 0; i <= n; i++)
                {
                    double u = (double)i / n;
                    V2 lado = seg.TangentAt(u).Left * meia, p = seg.PointAt(u);
                    if (malha.Piso(p + lado) is not (double z1, int dono) || malha.Elevacao(p - lado) is not double z2)
                    {
                        anterior = null;
                        continue;
                    }

                    // O dono da pintura e a pista debaixo dela: o cursor em cima da faixa pintada continua na via.
                    (int A, int B) aqui = (cena.Vertice(p + lado, z1 + (0.012 / cena.Exagero)), cena.Vertice(p - lado, z2 + (0.012 / cena.Exagero)));
                    if (anterior is (int a, int b))
                    {
                        cena.Triangulo(a, b, aqui.B, cor, dono);
                        cena.Triangulo(a, aqui.B, aqui.A, cor, dono);
                    }

                    anterior = aqui;
                }
            }
        }
    }
}
