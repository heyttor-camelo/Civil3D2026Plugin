using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Corte transversal da via (C# puro, testavel fora do Civil).
//
// Nominal: as medidas da secao. Na estaca: as linhas geradas da rede cortadas pela
// normal do eixo, entao alargamentos, conversoes no canteiro, ilhas e esquinas
// aparecem com a largura que tem naquele ponto.
// =============================================================================

/// <summary>Peca do corte. Os seis primeiros valores sao os mesmos de <see cref="TipoFaixa"/>.</summary>
internal enum TipoPeca
{
    Rolamento = 0,
    Onibus = 1,
    Ciclofaixa = 2,
    Estacionamento = 3,
    Canteiro = 4,
    Calcada = 5,
    Sarjeta = 6,
    MeioFio = 7,

    /// <summary>Pavimento alem das faixas da secao (alargamento, conversao, abertura, esquina).</summary>
    Sobra = 8,
    Ilha = 9
}

/// <summary>
/// Trecho do corte: afastamentos do eixo, esquerda positiva (De = borda esquerda, Ate = borda direita).
/// Indice = linha na composicao da secao (-1 = nenhuma). Nota = o que e a sobra.
/// </summary>
internal readonly record struct PecaPerfil(TipoPeca Tipo, double De, double Ate, int Sentido = 0, int Indice = -1, string Nota = "")
{
    public double Largura => De - Ate;
    public double Meio => (De + Ate) / 2.0;

    /// <summary>Faixa da pista ou pavimento extra (no nivel do pavimento, sem a sarjeta).</summary>
    public bool NaPista => Tipo is TipoPeca.Rolamento or TipoPeca.Onibus or TipoPeca.Ciclofaixa or TipoPeca.Estacionamento or TipoPeca.Sobra;

    /// <summary>Faixa em que carros ou onibus andam.</summary>
    public bool Motor => Tipo is TipoPeca.Rolamento or TipoPeca.Onibus;
}

/// <summary>Corte transversal pronto para desenhar: pecas encostadas, da esquerda para a direita.</summary>
internal sealed class PerfilVia
{
    public PerfilVia(RoadSection secao) => Secao = secao;

    public RoadSection Secao { get; }
    public List<PecaPerfil> Pecas { get; } = new();

    /// <summary>Lado sem meio-fio nesta estaca (cruzamento, boca de esquina).</summary>
    public bool AbertoEsquerda { get; set; }
    public bool AbertoDireita { get; set; }

    /// <summary>Estaca do corte (null = secao tipo).</summary>
    public double? Estaca { get; set; }

    /// <summary>Do eixo ate a ponta esquerda e ate a ponta direita (positivos).</summary>
    public double Esquerda => Pecas.Count > 0 ? Pecas[0].De : 0.0;
    public double Direita => Pecas.Count > 0 ? -Pecas[^1].Ate : 0.0;
    public double Total => Esquerda + Direita;

    /// <summary>Pavimento, sem sarjeta (as faixas e as sobras).</summary>
    public double Pista => Pecas.Where(p => p.NaPista).Sum(p => p.Largura);
}

/// <summary>Linhas da rede com caixa em cache, para cortar centenas de vias a cada movimento do cursor.</summary>
internal sealed class IndiceDeLinhas
{
    private readonly List<(EdgeLevel Level, GPath Path, Box2 Box)> _linhas = new();

    public IndiceDeLinhas(ViarioResult result)
    {
        Resultado = result;
        foreach (OutputLine line in result.Lines)
        {
            GPath path = new(line.Segs);
            if (!path.IsEmpty)
                _linhas.Add((line.Level, path, path.Bounds()));
        }
    }

    public ViarioResult Resultado { get; }

    private static readonly ConditionalWeakTable<ViarioResult, IndiceDeLinhas> Prontos = new();

    /// <summary>Indice desta rede, montado uma vez por calculo.</summary>
    public static IndiceDeLinhas De(ViarioResult result) => Prontos.GetValue(result, r => new IndiceDeLinhas(r));

    /// <summary>Cruzamentos da reta com as linhas: numero da linha, elemento, ponto e direcao da linha ali.</summary>
    public IEnumerable<(int Linha, EdgeLevel Level, V2 Ponto, V2 Direcao)> Cortar(GPath reta)
    {
        Box2 janela = reta.Bounds().Inflate(0.01);
        for (int i = 0; i < _linhas.Count; i++)
        {
            (EdgeLevel level, GPath path, Box2 box) = _linhas[i];
            if (!box.Intersects(janela))
                continue;
            foreach ((_, double s, V2 p) in reta.Intersections(path))
                yield return (i, level, p, path.TangentAt(s));
        }
    }
}

internal static class ViarioCorte
{
    /// <summary>Quanto o bordo real pode se afastar do nominal (alargamentos, inicio de esquina).</summary>
    private const double Folga = 8.0;

    /// <summary>Bordo a mais de 45 graus do eixo ja e a curva da esquina: o lado conta como aberto.</summary>
    private const double CosBordo = 0.70;

    private const double Eps = 0.005;

    /// <summary>Afastamentos de um lado do eixo (positivos).</summary>
    private sealed class Lado
    {
        public bool Aberto;
        public double Pista, Face, Costas, Alinhamento;
        public string Nota = "";
    }

    /// <summary>Corte com as medidas da secao.</summary>
    public static PerfilVia Nominal(RoadSection s)
    {
        double c = s.Canteiro / 2.0;
        return Montar(s, LadoNominal(s, RoadSection.Esquerda), LadoNominal(s, RoadSection.Direita), c > 1e-3 ? (c, c) : null, null,
            Array.Empty<(double, double)>());
    }

    private static Lado LadoNominal(RoadSection s, int side) => new()
    {
        Pista = s.EdgeOffset(EdgeLevel.Pista, side),
        Face = s.EdgeOffset(EdgeLevel.FaceMF, side),
        Costas = s.EdgeOffset(EdgeLevel.CostasMF, side),
        Alinhamento = s.EdgeOffset(EdgeLevel.Alinhamento, side)
    };

    /// <summary>Corte medido nas linhas da rede, na estaca s do eixo.</summary>
    public static PerfilVia NaEstaca(AxisInput axis, double s, IndiceDeLinhas linhas)
    {
        RoadSection sec = axis.Section;
        s = Math.Clamp(s, 0.0, axis.Path.Length);
        V2 p0 = axis.Path.PointAt(s);
        V2 frente = axis.Path.TangentAt(s).Unit();
        V2 n = frente.Left;

        // Alargamento por pontos: quanto ele abre nesta estaca, em cada lado.
        double Abre(int side) => linhas.Resultado.Contornos.Where(c => c.AxisKey == axis.Key && c.Side == side)
            .Select(c => ViarioPontos.LarguraEm(c, axis.Path, s)).DefaultIfEmpty(0.0).Max();
        (double abreEsq, double abreDir) = (Abre(RoadSection.Esquerda), Abre(RoadSection.Direita));
        double alcance = sec.EdgeOffset(EdgeLevel.Alinhamento) + Folga + Math.Max(abreEsq, abreDir);
        GPath reta = new(new[] { Seg.Line(p0 + (n * alcance), p0 - (n * alcance)) });

        Dictionary<(int Side, EdgeLevel Level), List<double>> bordos = new();
        Dictionary<int, (EdgeLevel Level, List<double> Offs)> aneis = new();
        foreach ((int linha, EdgeLevel level, V2 ponto, V2 direcao) in linhas.Cortar(reta))
        {
            double off = V2.Dot(ponto - p0, n);
            if (level is EdgeLevel.Canteiro or EdgeLevel.Ilha)
            {
                if (!aneis.TryGetValue(linha, out (EdgeLevel Level, List<double> Offs) anel))
                    aneis[linha] = anel = (level, new List<double>());
                anel.Offs.Add(off);
                continue;
            }

            // Linha atravessada (via transversal, fim da curva da esquina): nao e bordo desta via.
            if (Math.Abs(V2.Dot(direcao.Unit(), frente)) < CosBordo)
                continue;
            int side = off >= 0 ? RoadSection.Esquerda : RoadSection.Direita;
            if (!bordos.TryGetValue((side, level), out List<double>? lista))
                bordos[(side, level)] = lista = new List<double>();
            lista.Add(Math.Abs(off));
        }

        // Canteiro e ilhas: os intervalos em que a reta anda por dentro do anel.
        (double, double)? canteiro = null, ilhaNoEixo = null;
        List<(double De, double Ate)> ilhas = new();
        foreach ((EdgeLevel level, List<double> offs) in aneis.Values)
        {
            offs.Sort();
            if (offs.Count % 2 != 0)
                offs.Add(offs[^1] >= 0 ? alcance : -alcance);
            offs.Sort();
            for (int i = 0; i + 1 < offs.Count; i += 2)
            {
                double ate = offs[i], de = offs[i + 1];
                if (de - ate < Eps)
                    continue;
                bool noEixo = de > 0 && ate < 0;
                if (level == EdgeLevel.Canteiro)
                {
                    if (noEixo && sec.Canteiro > 1e-3)
                        canteiro = (de, -ate);
                }
                else if (noEixo)
                {
                    ilhaNoEixo = (de, -ate);
                }
                else
                {
                    ilhas.Add((de, ate));
                }
            }
        }

        Lado Medir(int side)
        {
            Lado nominal = LadoNominal(sec, side);
            double? Perto(EdgeLevel level, double alvo, double tolerancia, double minimo)
            {
                if (!bordos.TryGetValue((side, level), out List<double>? lista))
                    return null;
                double? melhor = null;
                foreach (double v in lista)
                {
                    if (v >= minimo - Eps && Math.Abs(v - alvo) <= tolerancia && (melhor is null || Math.Abs(v - alvo) < Math.Abs(melhor.Value - alvo)))
                        melhor = v;
                }

                return melhor;
            }

            double abre = side == RoadSection.Esquerda ? abreEsq : abreDir;
            if (Perto(EdgeLevel.FaceMF, nominal.Face + abre, Folga, 0.0) is not double face)
                return new Lado { Aberto = true, Pista = nominal.Pista, Face = nominal.Face, Costas = nominal.Face, Alinhamento = nominal.Face };

            double sarjeta = sec.SarjetaEm(side), meioFio = sec.MeioFioEm(side), calcada = sec.CalcadaEm(side);
            double pista = sarjeta > 1e-3 ? Math.Min(Perto(EdgeLevel.Pista, face - sarjeta, 1.0, 0.0) ?? (face - sarjeta), face) : face;
            double costas = meioFio > 1e-3 ? Perto(EdgeLevel.CostasMF, face + meioFio, 1.0, face) ?? (face + meioFio) : face;
            double alinhamento = calcada > 1e-3 ? Perto(EdgeLevel.Alinhamento, costas + calcada, 3.0, costas) ?? (costas + calcada) : costas;

            // Alargamento lancado no eixo (lado do Civil: +1 direita) ou a curva da esquina.
            bool alargamento = abre > 0.02 || linhas.Resultado.Widenings.Any(w => w.AxisKey == axis.Key && w.Side == -side && w.ValueAt(s) > 0.02);
            return new Lado
            {
                Pista = pista, Face = face, Costas = costas, Alinhamento = alinhamento,
                Nota = alargamento ? "ALARGAMENTO" : "ESQUINA"
            };
        }

        PerfilVia perfil = Montar(sec, Medir(RoadSection.Esquerda), Medir(RoadSection.Direita), canteiro, ilhaNoEixo, ilhas);
        perfil.Estaca = s;
        return perfil;
    }

    /// <summary>
    /// Encosta as pecas da esquerda para a direita. <paramref name="canteiro"/> e <paramref name="ilha"/>
    /// = meias larguras reais (esquerda, direita) do que esta no eixo; null = nao ha nesta estaca.
    /// </summary>
    private static PerfilVia Montar(RoadSection s, Lado esq, Lado dir, (double Esq, double Dir)? canteiro, (double Esq, double Dir)? ilha,
        IReadOnlyList<(double De, double Ate)> ilhas)
    {
        PerfilVia r = new(s) { AbertoEsquerda = esq.Aberto, AbertoDireita = dir.Aberto };
        List<PecaPerfil> pecas = r.Pecas;
        double c = s.Canteiro / 2.0;

        // Ilha no eixo (gota): as faixas de cada lado andam para fora.
        double abreEsq = ilha is null ? 0.0 : Math.Max(0.0, ilha.Value.Esq - c);
        double abreDir = ilha is null ? 0.0 : Math.Max(0.0, ilha.Value.Dir - c);

        double fimEsq = esq.Aberto ? double.MaxValue : esq.Pista;
        double fimDir = dir.Aberto ? double.MaxValue : dir.Pista;
        void Por(TipoPeca tipo, double de, double ate, int sentido = 0, int indice = -1, string nota = "")
        {
            de = Math.Min(de, fimEsq);
            ate = Math.Max(ate, -fimDir);
            if (de - ate > Eps)
                pecas.Add(new PecaPerfil(tipo, de, ate, sentido, indice, nota));
        }

        List<FaixaPosta> faixas = s.FaixasPostas();
        double bordoEsq = faixas[0].De + abreEsq, bordoDir = -faixas[^1].Ate + abreDir;

        // Lado esquerdo, de fora para dentro.
        if (!esq.Aberto)
        {
            Fora(esq, true);
            Por(TipoPeca.Sobra, esq.Pista, bordoEsq, nota: esq.Nota);
        }

        bool centro = false;
        void Centro()
        {
            if (centro)
                return;
            centro = true;
            if (ilha is not null)
            {
                Por(TipoPeca.Ilha, ilha.Value.Esq, -ilha.Value.Dir);
            }
            else if (canteiro is not null)
            {
                double esquerda = Math.Min(canteiro.Value.Esq, c), direita = Math.Min(canteiro.Value.Dir, c);
                Por(TipoPeca.Sobra, c, esquerda, nota: "CONVERSÃO");
                Por(TipoPeca.Canteiro, esquerda, -direita, indice: IndiceDoCanteiro(faixas));
                Por(TipoPeca.Sobra, -direita, -c, nota: "CONVERSÃO");
            }
            else if (c > 1e-3)
            {
                Por(TipoPeca.Sobra, c, -c, nota: "ABERTURA");
            }
        }

        foreach (FaixaPosta f in faixas)
        {
            if (f.Faixa.Tipo == TipoFaixa.Canteiro)
            {
                Centro();
                continue;
            }

            TipoPeca tipo = (TipoPeca)(int)f.Faixa.Tipo;
            if (f.Ate >= -1e-9)
            {
                Por(tipo, f.De + abreEsq, f.Ate + abreEsq, f.Faixa.Sentido, f.Indice);
            }
            else if (f.De <= 1e-9)
            {
                Centro();
                Por(tipo, f.De - abreDir, f.Ate - abreDir, f.Faixa.Sentido, f.Indice);
            }
            else if (ilha is null)
            {
                // Faixa em cima do eixo (numero impar de faixas).
                Por(tipo, f.De, f.Ate, f.Faixa.Sentido, f.Indice);
            }
            else
            {
                Por(tipo, f.De + abreEsq, abreEsq, f.Faixa.Sentido, f.Indice);
                Centro();
                Por(tipo, -abreDir, f.Ate - abreDir, f.Faixa.Sentido, f.Indice);
            }
        }

        // Lado direito, de dentro para fora.
        if (!dir.Aberto)
        {
            Por(TipoPeca.Sobra, -bordoDir, -dir.Pista, nota: dir.Nota);
            Fora(dir, false);
        }

        foreach ((double de, double ate) in ilhas.OrderByDescending(i => i.De))
            Encaixar(pecas, de, ate);
        return r;

        void Fora(Lado l, bool esquerdo)
        {
            List<PecaPerfil> lista = new();
            void Junta(TipoPeca tipo, double de, double ate, int indice = -1)
            {
                if (ate - de > 1e-3)
                    lista.Add(esquerdo ? new PecaPerfil(tipo, ate, de, 0, indice) : new PecaPerfil(tipo, -de, -ate, 0, indice));
            }

            int calcada = !s.PorFaixas ? -1 : esquerdo ? 0 : s.Composicao.Count - 1;
            Junta(TipoPeca.Sarjeta, l.Pista, l.Face);
            Junta(TipoPeca.MeioFio, l.Face, l.Costas);
            Junta(TipoPeca.Calcada, l.Costas, l.Alinhamento, calcada);
            if (esquerdo)
                lista.Reverse();
            pecas.AddRange(lista);
        }
    }

    private static int IndiceDoCanteiro(List<FaixaPosta> faixas)
    {
        foreach (FaixaPosta f in faixas)
        {
            if (f.Faixa.Tipo == TipoFaixa.Canteiro)
                return f.Indice;
        }

        return -1;
    }

    /// <summary>Poe uma ilha fora do eixo por cima das pecas; alem da ultima peca, o vao vira pavimento.</summary>
    private static void Encaixar(List<PecaPerfil> pecas, double de, double ate)
    {
        List<PecaPerfil> r = new();
        PecaPerfil nova = new(TipoPeca.Ilha, de, ate);
        bool posta = false;
        void Poe()
        {
            if (posta)
                return;
            posta = true;
            if (r.Count > 0 && r[^1].Ate - de > Eps)
                r.Add(new PecaPerfil(TipoPeca.Sobra, r[^1].Ate, de, Nota: "ESQUINA"));
            r.Add(nova);
        }

        foreach (PecaPerfil p in pecas)
        {
            if (p.Ate >= de - Eps)
            {
                r.Add(p);
                continue;
            }

            if (p.De > de + Eps)
                r.Add(p with { Ate = de });
            Poe();
            if (p.De <= ate + Eps)
            {
                // Peca toda a direita da ilha: se a ilha ficou solta a esquerda, o vao vira pavimento.
                if (r[^1].Ate - p.De > Eps)
                    r.Add(new PecaPerfil(TipoPeca.Sobra, r[^1].Ate, p.De, Nota: "ESQUINA"));
                r.Add(p);
            }
            else if (p.Ate < ate - Eps)
            {
                r.Add(p with { De = ate });
            }
        }

        Poe();
        pecas.Clear();
        pecas.AddRange(r);
    }

    // ------------------------------------------------------------------
    // Eixo e estaca do cursor
    // ------------------------------------------------------------------

    /// <summary>
    /// Via debaixo de um ponto: o eixo mais perto dentro da secao dele. Num cruzamento, fica no eixo
    /// <paramref name="anterior"/> enquanto o ponto continuar na pista dele.
    /// </summary>
    public static (AxisInput Eixo, double S, double Afastamento)? NoPonto(IReadOnlyList<AxisInput> axes, V2 p, string? anterior, double margem = 2.0)
    {
        (AxisInput Eixo, double S, double Afastamento)? melhor = null;
        double nota = double.MaxValue;
        foreach (AxisInput a in axes)
        {
            if (a.Path.IsEmpty)
                continue;
            double alcance = a.Section.EdgeOffset(EdgeLevel.Alinhamento) + margem;
            Box2 b = a.Path.Bounds();
            if (p.X < b.MinX - alcance || p.X > b.MaxX + alcance || p.Y < b.MinY - alcance || p.Y > b.MaxY + alcance)
                continue;

            (double s, V2 q, double dist) = a.Path.Project(p);
            if (dist > alcance)
                continue;
            double pista = Math.Max(a.Section.EdgeOffset(EdgeLevel.FaceMF), 1.0);
            double valor = dist / pista;
            if (a.Key == anterior && dist <= pista)
                valor *= 0.5;
            if (valor >= nota)
                continue;

            nota = valor;
            double lado = V2.Dot(p - q, a.Path.TangentAt(s).Unit().Left);
            melhor = (a, s, lado >= 0 ? dist : -dist);
        }

        return melhor;
    }
}
