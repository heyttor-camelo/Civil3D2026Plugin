namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>
/// Linha longitudinal continua em estaca/afastamento: divisa de faixa (sinalizacao) ou bordo do pavimento (GUIA).
/// Montada de varios pedacos do desenho; os vaos entre pedacos sao ligados seguindo o eixo e ficam anotados.
/// </summary>
public sealed class Cadeia
{
    public const string Divisa = "divisa";
    public const string Guia = "guia";

    public int Id { get; internal set; }
    public string Tipo { get; }
    public List<EstAf> Pontos { get; } = new();
    /// <summary>Vaos ligados (estaca inicial, estaca final).</summary>
    public List<(double De, double Ate)> Vaos { get; } = new();

    public Cadeia(string tipo, IEnumerable<EstAf> pontos)
    {
        Tipo = tipo;
        Pontos.AddRange(pontos);
    }

    public double Inicio => Pontos[0].Estaca;
    public double Fim => Pontos[^1].Estaca;
    public bool Cobre(double s) => s >= Inicio && s <= Fim;

    public double Afast(double s)
    {
        var p = Pontos;
        if (s <= p[0].Estaca) return p[0].Afast;
        if (s >= p[^1].Estaca) return p[^1].Afast;
        int lo = 0, hi = p.Count - 1;
        while (hi - lo > 1)
        {
            int m = (lo + hi) / 2;
            if (p[m].Estaca <= s) lo = m; else hi = m;
        }
        double ds = p[hi].Estaca - p[lo].Estaca;
        if (ds < 1e-9) return p[lo].Afast;
        return p[lo].Afast + (s - p[lo].Estaca) / ds * (p[hi].Afast - p[lo].Afast);
    }

    public double AfastMedio()
    {
        double soma = 0, peso = 0;
        for (int i = 1; i < Pontos.Count; i++)
        {
            double ds = Pontos[i].Estaca - Pontos[i - 1].Estaca;
            soma += ds * 0.5 * (Pontos[i].Afast + Pontos[i - 1].Afast); peso += ds;
        }
        return peso > 0 ? soma / peso : Pontos[0].Afast;
    }
}

public sealed class OpcoesCadeia
{
    /// <summary>Maior inclinacao (afastamento por metro de estaca) para um trecho contar como longitudinal.</summary>
    public double DeclivMax { get; set; } = 0.5;
    /// <summary>Pedaco longitudinal mais curto que isto e descartado (m).</summary>
    public double CompMin { get; set; } = 2.0;
    /// <summary>Diferenca de afastamento aceita para emendar dois pedacos (m).</summary>
    public double TolAfast { get; set; } = 0.6;
    /// <summary>Maior vao ligado seguindo o eixo (m).</summary>
    public double VaoMax { get; set; } = 150;
    /// <summary>
    /// Vao maior que isto (m) so e ligado se nenhuma outra cadeia do mesmo tipo correr ali do mesmo lado do eixo, a menos de
    /// <see cref="VaoLongoPerto"/> da ligacao, em metade do vao ou mais: a linha que acabou nao e a que comeca la na frente,
    /// porque quem faz o bordo nesse meio e a outra. 0 = sem esta conferencia.
    /// </summary>
    public double VaoLongo { get; set; } = 0;
    public double VaoLongoPerto { get; set; } = 4.0;
    /// <summary>Pontos mais longe do eixo que isto sao ignorados (m).</summary>
    public double AfastMax { get; set; } = 80;
    /// <summary>Uma linha so entra inteira: se menos desta fracao dela for longitudinal, e descartada (curvas de esquina).</summary>
    public double FracaoLongitudinalMin { get; set; } = 0;
    /// <summary>Passo para densificar segmentos longos antes de projetar (m).</summary>
    public double Passo { get; set; } = 1.0;
}

public static class CadeiaBuilder
{
    /// <param name="soltas">Recebe os pedacos longitudinais das linhas descartadas por <see cref="OpcoesCadeia.FracaoLongitudinalMin"/>
    /// (ex.: bordo que vira a esquina e sobe a rua lateral na mesma polilinha), um por cadeia, sem emenda.</param>
    public static List<Cadeia> Montar(EixoRef eixo, IEnumerable<IReadOnlyList<Pt>> linhas, string tipo, OpcoesCadeia? opcoes = null,
        List<Cadeia>? soltas = null)
    {
        var op = opcoes ?? new OpcoesCadeia();
        var pedacos = new List<List<EstAf>>();
        foreach (var linha in linhas)
        {
            if (linha == null || linha.Count < 2) continue;
            var doLinha = Pedacos(eixo, linha, op, out double total, out double longitudinal);
            if (op.FracaoLongitudinalMin > 0 && total > 0 && longitudinal / total < op.FracaoLongitudinalMin)
            {
                soltas?.AddRange(doLinha.Select(p => new Cadeia(tipo, p)));
                continue;
            }
            pedacos.AddRange(doLinha);
        }
        var cadeias = pedacos.Select(p => new Cadeia(tipo, p)).ToList();
        FundirSobrepostas(cadeias, op);
        EmendarSeguidas(cadeias, op);
        FundirSobrepostas(cadeias, op);
        cadeias.Sort((a, b) => a.AfastMedio().CompareTo(b.AfastMedio()));
        return cadeias;
    }

    /// <summary>Pedacos longitudinais das linhas (em estaca/afastamento), sem o filtro da fracao longitudinal e sem emenda.</summary>
    public static List<List<EstAf>> Longitudinais(EixoRef eixo, IEnumerable<IReadOnlyList<Pt>> linhas, OpcoesCadeia? opcoes = null)
    {
        var op = opcoes ?? new OpcoesCadeia();
        return linhas.Where(l => l != null && l.Count >= 2).SelectMany(l => Pedacos(eixo, l, op, out _, out _)).ToList();
    }

    /// <summary>
    /// Tira de cada cadeia os trechos em que ela corre a menos de "dist" de alguma das outras (ex.: divisa colada no bordo).
    /// O que sobra vira cadeias separadas; sobras mais curtas que compMin saem.
    /// No vao de uma cadeia nao ha linha desenhada, so a ligacao pelo eixo: ali vale a distancia <paramref name="distVao"/>
    /// (maior), e a ligacao inteira sai quando a linha desenhada numa das pontas dela ja esta perto. Sem isso a ligacao de uma
    /// linha de continuidade, de uma boca de rua a outra, virava divisa e criava uma faixa de centimetros junto do bordo.
    /// </summary>
    /// <param name="preciso">Corta no ponto exato em que a outra linha comeca ou acaba (e nao no metro inteiro seguinte):
    /// usado com as divisas manuais, que emendam na linha que ja existe (Prolongar faixas) sem deixar vao.</param>
    public static List<Cadeia> AfastarDe(List<Cadeia> cadeias, List<Cadeia> outras, double dist, double compMin, double distVao = 0, bool preciso = false)
    {
        var saida = new List<Cadeia>();
        foreach (var c in cadeias)
        {
            var est = new SortedSet<double>(c.Pontos.Select(p => p.Estaca));
            for (double s = Math.Ceiling(c.Inicio); s < c.Fim; s += 1) est.Add(s);
            var atual = new List<EstAf>(); bool cortou = false;
            var pedacos = new List<List<EstAf>>();
            bool Perto(double s, double d) { double o = c.Afast(s); return outras.Any(g => g.Cobre(s) && Math.Abs(g.Afast(s) - o) < d); }
            var vaosFora = distVao > 0
                ? c.Vaos.Where(x => x.Ate - x.De > 1e-6 && (Perto(x.De, dist) || Perto(x.Ate, dist))).ToList()
                : new List<(double De, double Ate)>();
            double? antes = null; bool pertoAntes = false;
            // ponto entre a e b em que o "perto" muda (a e b com estados diferentes)
            double Limite(double a, double b, bool pertoEmA)
            {
                for (int k = 0; k < 20; k++) { double q = 0.5 * (a + b); if (Perto(q, dist) == pertoEmA) a = q; else b = q; }
                return pertoEmA ? b : a;
            }
            foreach (double s in est)
            {
                double o = c.Afast(s);
                bool noVao = distVao > 0 && c.Vaos.Any(x => s > x.De + 1e-6 && s < x.Ate - 1e-6);
                bool perto = Perto(s, noVao ? Math.Max(dist, distVao) : dist)
                    || (noVao && vaosFora.Any(x => s > x.De + 1e-6 && s < x.Ate - 1e-6));
                // (pontos a menos de 3 mm um do outro: sem ponto no meio; o Clamp com min > max derrubava a montagem inteira,
                // Sinfronio com 6 divisas manuais, 30/12/2026)
                if (preciso && antes is double sa && perto != pertoAntes && s - sa > 3e-3)
                {
                    double b = Limite(sa, s, pertoAntes);
                    b = Math.Clamp(b, sa + 1e-3, s - 1e-3);
                    if (b > sa && b < s) atual.Add(new EstAf(b, c.Afast(b)));
                }
                if (perto) { cortou = true; if (atual.Count >= 2) pedacos.Add(atual); atual = new List<EstAf>(); }
                else atual.Add(new EstAf(s, o));
                antes = s; pertoAntes = perto;
            }
            if (atual.Count >= 2) pedacos.Add(atual);
            if (!cortou) { saida.Add(c); continue; }
            foreach (var p in pedacos)
            {
                if (p[^1].Estaca - p[0].Estaca < compMin) continue;
                var n = new Cadeia(c.Tipo, p);
                n.Vaos.AddRange(c.Vaos.Where(v => v.De >= p[0].Estaca - 1e-6 && v.Ate <= p[^1].Estaca + 1e-6));
                saida.Add(n);
            }
        }
        saida.Sort((a, b) => a.AfastMedio().CompareTo(b.AfastMedio()));
        return saida;
    }

    /// <summary>Emenda o fim de uma cadeia com o comeco de outra de TIPO diferente (bordo que continua como linha pintada).</summary>
    /// <param name="vaoLivre">Vao maior que <paramref name="vaoMax"/>, ate este valor (m), so e emendado se nenhuma outra linha
    /// correr a menos de 1 m da ligacao em metade do vao ou mais.</param>
    public static void EmendarTipos(List<Cadeia> cadeias, double vaoMax, double tol, double vaoLivre = 0)
    {
        while (true)
        {
            int mi = -1, mj = -1; double melhor = double.MaxValue;
            for (int i = 0; i < cadeias.Count; i++)
                for (int j = 0; j < cadeias.Count; j++)
                {
                    var a = cadeias[i]; var b = cadeias[j];
                    if (i == j || a.Tipo == b.Tipo) continue;
                    double vao = b.Inicio - a.Fim;
                    if (vao < -0.05 || vao > Math.Max(vaoMax, vaoLivre)) continue;
                    double dif = Math.Abs(b.Pontos[0].Afast - a.Pontos[^1].Afast);
                    if (dif > tol) continue;
                    if (vao > vaoMax && VaoOcupado(cadeias, a, b, 1.0)) continue;
                    double nota = dif * 20 + Math.Max(0, vao);
                    if (nota < melhor) { melhor = nota; mi = i; mj = j; }
                }
            if (mi < 0) return;
            var x = cadeias[mi]; var y = cadeias[mj];
            var pts = new List<EstAf>(x.Pontos);
            double g = y.Inicio - x.Fim;
            foreach (var p in y.Pontos) if (p.Estaca > pts[^1].Estaca + 1e-9) pts.Add(p);
            var c = new Cadeia(Cadeia.Guia, pts);
            c.Vaos.AddRange(x.Vaos); c.Vaos.AddRange(y.Vaos);
            if (g > 0.05) c.Vaos.Add((x.Fim, y.Inicio));
            cadeias[mi] = c;
            cadeias.RemoveAt(mj);
        }
    }

    private static List<List<EstAf>> Pedacos(EixoRef eixo, IReadOnlyList<Pt> linha, OpcoesCadeia op, out double total, out double longitudinal)
    {
        // densifica e projeta
        var proj = new List<EstAf>();
        var comp = new List<double>(); // comprimento em planta ate o ponto
        var fora = new List<bool>();
        double acum = 0;
        for (int i = 0; i < linha.Count; i++)
        {
            if (i > 0)
            {
                double dx = linha[i].X - linha[i - 1].X, dy = linha[i].Y - linha[i - 1].Y, l = Math.Sqrt(dx * dx + dy * dy);
                int n = Math.Max(1, (int)Math.Ceiling(l / op.Passo));
                for (int k = 1; k <= n; k++)
                {
                    double t = (double)k / n;
                    proj.Add(eixo.Projetar(new Pt(linha[i - 1].X + t * dx, linha[i - 1].Y + t * dy), out bool f)); fora.Add(f);
                    comp.Add(acum + t * l);
                }
                acum += l;
            }
            else { proj.Add(eixo.Projetar(linha[0], out bool f0)); fora.Add(f0); comp.Add(0); }
        }
        total = acum; longitudinal = 0;
        var saida = new List<List<EstAf>>();
        var atual = new List<EstAf>(); int sentido = 0;
        void Fechar()
        {
            if (atual.Count >= 2)
            {
                if (atual[0].Estaca > atual[^1].Estaca) atual.Reverse();
                if (atual[^1].Estaca - atual[0].Estaca >= op.CompMin) saida.Add(atual);
            }
            atual = new List<EstAf>(); sentido = 0;
        }
        for (int i = 0; i < proj.Count; i++)
        {
            var p = proj[i];
            bool valido = Math.Abs(p.Afast) <= op.AfastMax && !fora[i];
            if (!valido) { Fechar(); continue; }
            if (atual.Count == 0) { atual.Add(p); continue; }
            var u = atual[^1];
            double ds = p.Estaca - u.Estaca, doo = p.Afast - u.Afast;
            int sg = ds > 1e-6 ? 1 : ds < -1e-6 ? -1 : 0;
            bool longit = sg != 0 && Math.Abs(doo) <= op.DeclivMax * Math.Abs(ds) && (sentido == 0 || sg == sentido);
            if (!longit) { Fechar(); atual.Add(p); continue; }
            sentido = sg; atual.Add(p); longitudinal += comp[i] - comp[i - 1];
        }
        Fechar();
        return saida;
    }

    // Duas cadeias que correm juntas (linha dupla, pedacos repetidos) viram uma so.
    private static void FundirSobrepostas(List<Cadeia> cadeias, OpcoesCadeia op)
    {
        bool mudou = true;
        while (mudou)
        {
            mudou = false;
            for (int i = 0; i < cadeias.Count && !mudou; i++)
                for (int j = i + 1; j < cadeias.Count && !mudou; j++)
                {
                    var a = cadeias[i]; var b = cadeias[j];
                    double de = Math.Max(a.Inicio, b.Inicio), ate = Math.Min(a.Fim, b.Fim);
                    if (ate - de < 0.05) continue;
                    double maior = 0;
                    int n = Math.Max(2, (int)Math.Ceiling((ate - de) / 1.0));
                    for (int k = 0; k <= n; k++)
                    {
                        double s = de + (ate - de) * k / n;
                        maior = Math.Max(maior, Math.Abs(a.Afast(s) - b.Afast(s)));
                    }
                    if (maior > op.TolAfast) continue;
                    cadeias[i] = Fundir(a, b);
                    cadeias.RemoveAt(j);
                    mudou = true;
                }
        }
    }

    private static Cadeia Fundir(Cadeia a, Cadeia b)
    {
        var estacas = a.Pontos.Select(p => p.Estaca).Concat(b.Pontos.Select(p => p.Estaca)).Distinct().OrderBy(s => s).ToList();
        var pts = new List<EstAf>(estacas.Count);
        foreach (double s in estacas)
        {
            bool ca = a.Cobre(s), cb = b.Cobre(s);
            double o = ca && cb ? 0.5 * (a.Afast(s) + b.Afast(s)) : ca ? a.Afast(s) : b.Afast(s);
            pts.Add(new EstAf(s, o));
        }
        var c = new Cadeia(a.Tipo, pts);
        c.Vaos.AddRange(a.Vaos.Concat(b.Vaos));
        // um vao de uma que a outra cobre deixa de ser vao
        c.Vaos.RemoveAll(v => DentroDeTrechoReal(a, b, v));
        return c;
    }

    private static bool DentroDeTrechoReal(Cadeia a, Cadeia b, (double De, double Ate) v)
    {
        double m = 0.5 * (v.De + v.Ate);
        bool vaoDeA = a.Vaos.Contains(v);
        var outra = vaoDeA ? b : a;
        return outra.Cobre(m) && !outra.Vaos.Any(o => m >= o.De && m <= o.Ate);
    }

    // Outra cadeia (fora dos vaos dela) corre perto da reta de ligacao, do mesmo lado do eixo, em metade do vao ou mais.
    private static bool VaoOcupado(List<Cadeia> cadeias, Cadeia a, Cadeia b, double perto)
    {
        double de = a.Fim, ate = b.Inicio, o0 = a.Pontos[^1].Afast, o1 = b.Pontos[0].Afast;
        var outras = cadeias.Where(c => c != a && c != b && c.Fim > de && c.Inicio < ate).ToList();
        int n = Math.Max(10, (int)Math.Ceiling((ate - de) / 5)), ocupado = 0;
        for (int k = 0; k < n; k++)
        {
            double t = (k + 0.5) / n, s = de + (ate - de) * t, o = o0 + (o1 - o0) * t;
            if (outras.Any(c => c.Cobre(s) && !c.Vaos.Any(v => s > v.De && s < v.Ate)
                    && c.Afast(s) * o > 0 && Math.Abs(c.Afast(s) - o) <= perto)) ocupado++;
        }
        return 2 * ocupado >= n;
    }

    // Emenda o fim de uma com o comeco da seguinte quando o afastamento bate; o vao fica anotado.
    private static void EmendarSeguidas(List<Cadeia> cadeias, OpcoesCadeia op)
    {
        while (true)
        {
            int mi = -1, mj = -1; double melhor = double.MaxValue;
            for (int i = 0; i < cadeias.Count; i++)
                for (int j = 0; j < cadeias.Count; j++)
                {
                    if (i == j) continue;
                    var a = cadeias[i]; var b = cadeias[j];
                    double vao = b.Inicio - a.Fim;
                    if (vao < -0.05 || vao > op.VaoMax) continue;
                    double dif = Math.Abs(b.Pontos[0].Afast - a.Pontos[^1].Afast);
                    double tol = Math.Min(1.5, op.TolAfast + 0.02 * Math.Max(0, vao));
                    if (dif > tol) continue;
                    if (op.VaoLongo > 0 && vao > op.VaoLongo && VaoOcupado(cadeias, a, b, op.VaoLongoPerto)) continue;
                    double nota = dif * 20 + Math.Max(0, vao); // prefere o afastamento que bate, depois o vao menor
                    if (nota < melhor) { melhor = nota; mi = i; mj = j; }
                }
            if (mi < 0) return;
            var x = cadeias[mi]; var y = cadeias[mj];
            var pts = new List<EstAf>(x.Pontos);
            double g = y.Inicio - x.Fim;
            foreach (var p in y.Pontos) if (p.Estaca > pts[^1].Estaca + 1e-9) pts.Add(p);
            var c = new Cadeia(x.Tipo, pts);
            c.Vaos.AddRange(x.Vaos); c.Vaos.AddRange(y.Vaos);
            if (g > 0.05) c.Vaos.Add((x.Fim, y.Inicio));
            cadeias[mi] = c;
            cadeias.RemoveAt(mj);
        }
    }
}
