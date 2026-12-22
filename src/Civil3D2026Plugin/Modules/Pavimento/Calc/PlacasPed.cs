namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Medidas do desenho das placas de concreto (PED), em metros do desenho.</summary>
public sealed class OpcoesPlacas
{
    /// <summary>Comprimento da placa pedido (m). O trecho e dividido em placas iguais, no numero mais proximo deste comprimento.</summary>
    public double Placa { get; set; } = 5.0;
    /// <summary>Distancia da linha de cota ao bordo externo (m).</summary>
    public double DistCota { get; set; } = 0.55;
    /// <summary>Distancia da cota de largura ao inicio do trecho (m).</summary>
    public double DistLargura { get; set; } = 0.60;
    /// <summary>Distancia do centro da etiqueta de junta ao bordo interno (m).</summary>
    public double DistEtiqueta { get; set; } = 0.60;
    /// <summary>Distancia do centro da etiqueta da junta longitudinal externa ao bordo externo (m).</summary>
    public double DistEtiquetaExterna { get; set; } = 1.50;
    /// <summary>Lado externo (meio-fio): +1 = afastamento maior, -1 = menor, 0 = o mais longe do eixo.</summary>
    public int LadoExterno { get; set; }
}

/// <summary>Junta transversal: A no lado interno (pista), B no lado externo (meio-fio).</summary>
public readonly record struct JuntaPed(Pt A, Pt B, string Tipo);

/// <summary>
/// Cota alinhada entre A e B, com a linha de cota passando por Linha. Valor &gt; 0: numero que a cota mostra, no lugar da
/// distancia entre A e B (comprimento da placa pelo eixo; a cota fica no bordo externo, onde nao atrapalha o desenho).
/// </summary>
public readonly record struct CotaPed(Pt A, Pt B, Pt Linha, double Valor = 0);

/// <summary>Etiqueta de tipo de junta (texto dentro de um circulo), com a direcao do texto em radianos.</summary>
public readonly record struct EtiquetaPed(Pt Centro, string Texto, double Direcao);

/// <summary>
/// Placas de concreto de um trecho de pavimento rigido (PED): juntas transversais, cotas e etiquetas das juntas, como nas
/// pranchas PAV-PLA de referencia (LISP LOTE_PED). O trecho e dividido em placas iguais ao longo do eixo.
/// Tipos de junta: II = transversal de retracao serrada (internas); V = transversal de construcao (pontas do trecho);
/// IV = longitudinal de construcao (bordos).
/// </summary>
public sealed class PlacasPed
{
    public const string Transversal = "II";
    public const string Longitudinal = "IV";
    public const string Construcao = "V";

    public int Placas { get; private set; }
    /// <summary>
    /// Comprimento de cada placa (m) medido no bordo externo, onde ficam as cotas: e o numero que as cotas mostram. Em
    /// curva e diferente do comprimento no eixo (a faixa fica por fora ou por dentro da curva).
    /// </summary>
    public double Comprimento { get; private set; }
    /// <summary>Comprimento de cada placa em estaca, ao longo do eixo (m).</summary>
    public double ComprimentoEixo { get; private set; }
    /// <summary>Comprimento do trecho ao longo do meio da faixa (m): e o que define o numero de placas.</summary>
    public double ComprimentoFaixa { get; private set; }
    public double Inicio { get; private set; }
    public double Fim { get; private set; }
    /// <summary>+1 = lado externo no afastamento maior; -1 = no menor.</summary>
    public int Lado { get; private set; }
    /// <summary>Juntas transversais internas (entre placas).</summary>
    public List<JuntaPed> Juntas { get; } = new();
    /// <summary>Uma cota por placa ao longo do bordo externo, mais a cota da largura no inicio.</summary>
    public List<CotaPed> Cotas { get; } = new();
    public List<EtiquetaPed> Etiquetas { get; } = new();
    /// <summary>Contorno das placas (o da regiao do trecho).</summary>
    public List<List<Pt>> Contorno { get; } = new();

    /// <summary>Numero de placas iguais para um comprimento de trecho.</summary>
    public static int Dividir(double comprimento, double placa)
        => placa < 0.1 || comprimento < 0.1 ? 0 : Math.Max(1, (int)Math.Round(comprimento / placa, MidpointRounding.AwayFromZero));

    public static PlacasPed? Calcular(EixoRef eixo, Regiao regiao, double s1, double s2, OpcoesPlacas op)
    {
        if (regiao.Vazia || op.Placa < 0.1) return null;
        if (s2 < s1) (s1, s2) = (s2, s1);
        // extensao real da regiao (a faixa pode comecar depois da estaca pedida)
        double sMin = double.MaxValue, sMax = double.MinValue, oMin = double.MaxValue, oMax = double.MinValue;
        foreach (var anel in regiao.Aneis())
            foreach (var p in anel)
            {
                var ea = eixo.Projetar(p);
                sMin = Math.Min(sMin, ea.Estaca); sMax = Math.Max(sMax, ea.Estaca);
                oMin = Math.Min(oMin, ea.Afast); oMax = Math.Max(oMax, ea.Afast);
            }
        s1 = Math.Max(s1, sMin); s2 = Math.Min(s2, sMax);
        double comp = s2 - s1;
        if (comp < 0.5) return null;
        int lado = op.LadoExterno != 0 ? Math.Sign(op.LadoExterno) : (oMin + oMax >= 0 ? 1 : -1);

        // secao da regiao numa estaca: pedacos do lado interno para o externo
        List<(Pt Int, Pt Ext)> Secao(double s)
        {
            Pt a = eixo.Ponto(s, oMin - 2), b = eixo.Ponto(s, oMax + 2);
            var cortes = lado > 0 ? regiao.Corte(a, b) : regiao.Corte(b, a);
            return cortes.Where(c => Dist(c.A, c.B) > 0.02).Select(c => (c.A, c.B)).ToList();
        }
        // para fora (lado do meio-fio) e para a frente (estaca crescente), na estaca
        (double X, double Y) Fora(double s)
        {
            Pt p0 = eixo.Ponto(s, 0), p1 = eixo.Ponto(s, lado);
            double dx = p1.X - p0.X, dy = p1.Y - p0.Y, l = Math.Sqrt(dx * dx + dy * dy);
            return l < 1e-9 ? (0, 0) : (dx / l, dy / l);
        }
        double Texto(double s)
        {
            double d = eixo.Direcao(s);
            while (d > Math.PI / 2 + 1e-9) d -= Math.PI;
            while (d <= -Math.PI / 2 + 1e-9) d += Math.PI;
            return d;
        }

        // as pontas do trecho ficam sobre o contorno da regiao: a secao e tirada 1 mm para dentro
        const double dentro = 0.001;
        // o numero de placas vem do comprimento da propria faixa (pelo meio dela), nao do eixo: em curva os dois diferem
        double compFaixa = 0;
        {
            int m = Math.Max(2, (int)Math.Ceiling(comp));
            Pt? ant = null;
            for (int k = 0; k <= m; k++)
            {
                var c = Secao(k == 0 ? s1 + dentro : k == m ? s2 - dentro : s1 + comp * k / m);
                if (c.Count == 0) { compFaixa = 0; break; }
                var meio = new Pt(0.5 * (c[0].Int.X + c[^1].Ext.X), 0.5 * (c[0].Int.Y + c[^1].Ext.Y));
                if (ant is Pt a) compFaixa += Dist(a, meio);
                ant = meio;
            }
            if (compFaixa < 0.5) compFaixa = comp;
        }
        int n = Dividir(compFaixa, op.Placa);
        if (n < 1) return null;
        var r = new PlacasPed { Placas = n, Comprimento = compFaixa / n, ComprimentoEixo = comp / n, ComprimentoFaixa = compFaixa, Inicio = s1, Fim = s2, Lado = lado };
        r.Contorno.AddRange(regiao.Aneis());
        // largura de uma secao (soma dos pedacos)
        static double Largura(List<(Pt Int, Pt Ext)> c) => c.Sum(x => Dist(x.Int, x.Ext));
        var secoes = new List<(double S, List<(Pt Int, Pt Ext)> Cortes)>();
        for (int k = 0; k <= n; k++)
        {
            double s = s1 + comp * k / n;
            double sc = k == 0 ? s + dentro : k == n ? s - dentro : s;
            var cortes = Secao(sc);
            if (k == 0 || k == n)
            {
                // ponta quase perpendicular mas torta de milimetros (contorno arredondado ao mm, bordo da baia): 1 mm para
                // dentro a secao pode pegar so parte da largura e a cota da ultima placa sai na diagonal; tenta mais fundo
                foreach (double fundo in new[] { 0.01, 0.05 })
                {
                    double sf = k == 0 ? Math.Min(s + fundo, s2) : Math.Max(s - fundo, s1);
                    var c2 = Secao(sf);
                    if (Largura(c2) > Largura(cortes) + 0.01) { cortes = c2; sc = sf; }
                }
            }
            if (sc != s)
            {
                // de volta para a estaca da ponta: as cotas medem ate o canto da placa
                double d = eixo.Direcao(s), dx = Math.Cos(d) * (s - sc), dy = Math.Sin(d) * (s - sc);
                cortes = cortes.Select(c => (new Pt(c.Int.X + dx, c.Int.Y + dy), new Pt(c.Ext.X + dx, c.Ext.Y + dy))).ToList();
            }
            secoes.Add((s, cortes));
        }
        for (int k = 1; k < n; k++)
            foreach (var c in secoes[k].Cortes) r.Juntas.Add(new JuntaPed(c.Int, c.Ext, Transversal));

        // ponto mais de fora (e mais de dentro) da secao: em regiao recortada (baia, area com chanfro) o corte pode vir em
        // mais de um pedaco e o ultimo pedaco nao e o de fora; pela distancia ao eixo nao ha engano
        Pt Extremo(List<(Pt Int, Pt Ext)> cortes, int sinal)
        {
            Pt melhor = cortes[0].Int; double mv = double.MinValue;
            foreach (var (i, e) in cortes)
                foreach (Pt p in new[] { i, e })
                {
                    double v = sinal * lado * eixo.Projetar(p).Afast;
                    if (v > mv) { mv = v; melhor = p; }
                }
            return melhor;
        }

        // cotas das placas, por fora do bordo externo
        for (int k = 0; k < n; k++)
        {
            if (secoes[k].Cortes.Count == 0 || secoes[k + 1].Cortes.Count == 0) continue;
            Pt a = Extremo(secoes[k].Cortes, 1), b = Extremo(secoes[k + 1].Cortes, 1);
            double l = Dist(a, b);
            if (l < 0.05) continue;
            // cota que nao vai ao longo do bordo (ponta em outro canto da regiao): fica de fora
            if (l > 2.0 * Math.Max(r.Comprimento, r.ComprimentoEixo) + 0.5) continue;
            var f = Fora(0.5 * (secoes[k].S + secoes[k + 1].S));
            double nx = -(b.Y - a.Y) / l, ny = (b.X - a.X) / l;
            if (nx * f.X + ny * f.Y < 0) { nx = -nx; ny = -ny; }
            r.Cotas.Add(new CotaPed(a, b, new Pt(0.5 * (a.X + b.X) + nx * op.DistCota, 0.5 * (a.Y + b.Y) + ny * op.DistCota), r.ComprimentoEixo));
        }
        // o comprimento informado e o que as cotas das placas mostram
        if (r.Cotas.Count > 0) r.Comprimento = r.Cotas.Average(c => Dist(c.A, c.B));
        // cota da largura, antes do inicio
        if (secoes[0].Cortes.Count > 0)
        {
            Pt a = Extremo(secoes[0].Cortes, -1), b = Extremo(secoes[0].Cortes, 1);
            double d = eixo.Direcao(s1);
            if (Dist(a, b) > 0.05)
                r.Cotas.Add(new CotaPed(a, b, new Pt(0.5 * (a.X + b.X) - Math.Cos(d) * op.DistLargura, 0.5 * (a.Y + b.Y) - Math.Sin(d) * op.DistLargura)));
        }

        // etiquetas: V nas pontas, II nas juntas internas, do lado da pista; IV nos dois bordos
        for (int k = 0; k <= n; k++)
        {
            if (secoes[k].Cortes.Count == 0) continue;
            Pt i = secoes[k].Cortes[0].Int;
            var f = Fora(secoes[k].S);
            r.Etiquetas.Add(new EtiquetaPed(new Pt(i.X - f.X * op.DistEtiqueta, i.Y - f.Y * op.DistEtiqueta),
                k == 0 || k == n ? Construcao : Transversal, Texto(secoes[k].S)));
        }
        double sInt = s1 + 0.5 * comp / n, sExt = s1 + (n >= 2 ? 1.5 : 0.5) * comp / n;
        var meioInt = Secao(sInt);
        if (meioInt.Count > 0)
        {
            Pt i = meioInt[0].Int; var f = Fora(sInt);
            r.Etiquetas.Add(new EtiquetaPed(new Pt(i.X - f.X * op.DistEtiqueta, i.Y - f.Y * op.DistEtiqueta), Longitudinal, Texto(sInt)));
        }
        var meioExt = Secao(sExt);
        if (meioExt.Count > 0)
        {
            Pt e = meioExt[^1].Ext; var f = Fora(sExt);
            r.Etiquetas.Add(new EtiquetaPed(new Pt(e.X + f.X * op.DistEtiquetaExterna, e.Y + f.Y * op.DistEtiquetaExterna), Longitudinal, Texto(sExt)));
        }
        return r;
    }

    private static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
