using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Secao montada faixa a faixa (C# puro, sem dependencia do AutoCAD).
//
// As faixas vao da esquerda para a direita, olhando no sentido do eixo (estacas
// crescentes). Calcada so nas pontas; no maximo um canteiro, com pista dos dois
// lados (o motor desenha o canteiro centrado no eixo). Sarjeta e meio-fio
// continuam sendo medidas da secao, entre a pista e a calcada de cada lado.
//
// Secao sem faixas (Composicao vazia) vale como sempre valeu: a pista total
// dividida em faixas iguais. A secao montada por faixas grava tambem os campos
// antigos (Pista, Canteiro, Calcada, Faixas), que uma versao anterior le.
// =============================================================================

/// <summary>Uso de uma faixa da secao.</summary>
internal enum TipoFaixa
{
    Rolamento = 0,
    Onibus = 1,
    Ciclofaixa = 2,
    Estacionamento = 3,
    Canteiro = 4,
    Calcada = 5
}

/// <summary>
/// Faixa da secao. Sentido: +1 = estacas crescentes, -1 = decrescentes, 0 = os dois
/// (ou nao se aplica: estacionamento, canteiro, calcada).
/// </summary>
internal readonly record struct Faixa(TipoFaixa Tipo, double Largura, int Sentido = 0)
{
    /// <summary>Faixa em que carros ou onibus andam.</summary>
    public bool Motor => Tipo is TipoFaixa.Rolamento or TipoFaixa.Onibus;

    /// <summary>Faz parte da pista (entre os meios-fios, fora o canteiro).</summary>
    public bool NaPista => Tipo is not (TipoFaixa.Canteiro or TipoFaixa.Calcada);

    public bool TemSentido => Motor || Tipo == TipoFaixa.Ciclofaixa;
}

/// <summary>Faixa com posicao: afastamentos do eixo, esquerda positiva (De = borda esquerda, Ate = borda direita).</summary>
internal readonly record struct FaixaPosta(Faixa Faixa, double De, double Ate, int Indice)
{
    public double Largura => De - Ate;
    public double Meio => (De + Ate) / 2.0;
}

internal sealed partial class RoadSection
{
    private Faixa[] _faixas = Array.Empty<Faixa>();
    private double _pistaEsq, _pistaDir, _calcadaEsq, _calcadaDir;

    /// <summary>Faixas da esquerda para a direita, no sentido do eixo (vazia = pista em faixas iguais).</summary>
    public IReadOnlyList<Faixa> Composicao => _faixas;

    /// <summary>Se a secao foi montada faixa a faixa.</summary>
    public bool PorFaixas => _faixas.Length > 0;

    /// <summary>
    /// Sem canteiro: eixo na divisao de sentidos (as meias pistas podem ter larguras diferentes) em vez de
    /// no centro da pista. Com canteiro o eixo fica sempre no centro dele.
    /// </summary>
    public bool EixoNaDivisao { get; private set; }

    /// <summary>Largura disponivel entre os alinhamentos (0 = nao conferir).</summary>
    public double LarguraDisponivel { get; set; }

    /// <summary>Quanto a secao passa da largura disponivel (0 = cabe, ou largura nao informada).</summary>
    public double Excesso
    {
        get
        {
            double x = LarguraDisponivel > 1e-3 ? TotalWidth - LarguraDisponivel : 0.0;
            return x > 0.005 ? x : 0.0;
        }
    }

    /// <summary>Largura da pista mais meio canteiro, no lado dado (do eixo ate o bordo da pista).</summary>
    public double PistaEm(int side) =>
        !PorFaixas ? (Canteiro / 2.0) + (Pista / 2.0) : side >= 0 ? _pistaEsq : _pistaDir;

    /// <summary>
    /// Monta a secao com estas faixas. Refaz Pista, Canteiro, Calcada e o numero de faixas; sarjeta,
    /// meio-fio, raio, tipo e velocidade nao mudam. Lanca se as faixas nao formam uma secao.
    /// </summary>
    public void Compor(IEnumerable<Faixa> faixas, bool eixoNaDivisao)
    {
        Faixa[] f = faixas
            .Select(x => new Faixa(x.Tipo, Math.Round(x.Largura, 4), x.TemSentido ? Math.Sign(x.Sentido) : 0))
            .ToArray();
        if (ViarioFaixas.Validar(f) is string erro)
            throw new ArgumentException(erro);

        int canteiro = Array.FindIndex(f, x => x.Tipo == TipoFaixa.Canteiro);
        double pista = f.Where(x => x.NaPista).Sum(x => x.Largura);
        if (canteiro >= 0)
        {
            double meio = f[canteiro].Largura / 2.0;
            _pistaEsq = meio + f.Take(canteiro).Where(x => x.NaPista).Sum(x => x.Largura);
            _pistaDir = meio + f.Skip(canteiro + 1).Where(x => x.NaPista).Sum(x => x.Largura);
        }
        else if (eixoNaDivisao && ViarioFaixas.Divisao(f) is double divisao)
        {
            _pistaEsq = divisao;
            _pistaDir = pista - divisao;
        }
        else
        {
            _pistaEsq = _pistaDir = pista / 2.0;
        }

        _calcadaEsq = f[0].Tipo == TipoFaixa.Calcada ? f[0].Largura : 0.0;
        _calcadaDir = f[^1].Tipo == TipoFaixa.Calcada ? f[^1].Largura : 0.0;
        _faixas = f;
        EixoNaDivisao = eixoNaDivisao;

        // Campos de sempre: rotulos, avisos e versoes anteriores do plugin.
        Pista = pista;
        Canteiro = canteiro >= 0 ? f[canteiro].Largura : 0.0;
        Faixas = f.Count(x => x.Motor);
        Calcada = Math.Max(_calcadaEsq, _calcadaDir);
        LadosCalcada = (_calcadaEsq > 1e-3 ? Lados.Esquerda : Lados.Nenhum) | (_calcadaDir > 1e-3 ? Lados.Direita : Lados.Nenhum);
    }

    /// <summary>
    /// Volta a pista em faixas iguais: ficam a largura total, o canteiro e a maior calcada. O numero de
    /// faixas so fica quando a pista era toda de carros e par; senao volta a sair da largura.
    /// </summary>
    public void FaixasIguais()
    {
        if (_faixas.Any(f => f.NaPista && !f.Motor) || Faixas % 2 != 0)
            Faixas = 0;
        _faixas = Array.Empty<Faixa>();
        EixoNaDivisao = false;
    }

    /// <summary>
    /// Faixas da pista (e o canteiro) com a posicao em relacao ao eixo, da esquerda para a direita.
    /// Vale para os dois tipos de secao: sem composicao, sao as faixas iguais de sempre, as da
    /// esquerda contra o sentido do eixo.
    /// </summary>
    public List<FaixaPosta> FaixasPostas()
    {
        List<FaixaPosta> r = new();
        if (!PorFaixas)
        {
            double c = Canteiro / 2.0;
            int n = FaixasPorSentido;
            double lane = (Pista / 2.0) / n;
            for (int k = n; k >= 1; k--)
                r.Add(new FaixaPosta(new Faixa(TipoFaixa.Rolamento, lane, -1), c + (k * lane), c + ((k - 1) * lane), -1));
            if (c > 1e-3)
                r.Add(new FaixaPosta(new Faixa(TipoFaixa.Canteiro, Canteiro), c, -c, -1));
            for (int k = 1; k <= n; k++)
                r.Add(new FaixaPosta(new Faixa(TipoFaixa.Rolamento, lane, 1), -(c + ((k - 1) * lane)), -(c + (k * lane)), -1));
            return r;
        }

        double x = _pistaEsq;
        for (int i = 0; i < _faixas.Length; i++)
        {
            Faixa f = _faixas[i];
            if (f.Tipo == TipoFaixa.Calcada)
                continue;
            r.Add(new FaixaPosta(f, x, x - f.Largura, i));
            x -= f.Largura;
        }

        return r;
    }

    /// <summary>Lados iguais: mesma sarjeta, meio-fio e calcada e, por faixas, as mesmas faixas com sentido espelhado.</summary>
    public bool Simetrica
    {
        get
        {
            if (LadosSarjeta != Lados.Ambos || LadosMeioFio != Lados.Ambos)
                return false;
            if (!PorFaixas)
                return LadosCalcada == Lados.Ambos;
            return Math.Abs(_pistaEsq - _pistaDir) < 1e-6 && ViarioFaixas.Iguais(_faixas, ViarioFaixas.Inverter(_faixas));
        }
    }

    /// <summary>Resumo curto das faixas, da esquerda para a direita: "2,50 cal | 3,50 rol &lt; | ...".</summary>
    public string FaixasTexto() => string.Join(" | ", _faixas.Select(ViarioFaixas.Resumo));

    private void CopiarFaixasDe(RoadSection s)
    {
        LarguraDisponivel = s.LarguraDisponivel;
        EixoNaDivisao = s.EixoNaDivisao;
        _faixas = s._faixas;
        _pistaEsq = s._pistaEsq;
        _pistaDir = s._pistaDir;
        _calcadaEsq = s._calcadaEsq;
        _calcadaDir = s._calcadaDir;
    }
}

/// <summary>Regras, textos e operacoes das listas de faixas.</summary>
internal static class ViarioFaixas
{
    /// <summary>Maximo de faixas numa secao (o texto gravado cabe num registro do DWG).</summary>
    public const int Maximo = 20;

    /// <summary>Largura maxima aceita numa faixa (m).</summary>
    public const double LarguraMaxima = 100.0;

    private static readonly (TipoFaixa Tipo, string Codigo, string Nome, string Curto)[] Tabela =
    {
        (TipoFaixa.Rolamento, "ROL", "Rolamento", "rol"),
        (TipoFaixa.Onibus, "ONI", "Ônibus", "oni"),
        (TipoFaixa.Ciclofaixa, "CIC", "Ciclofaixa", "cic"),
        (TipoFaixa.Estacionamento, "EST", "Estacionamento", "est"),
        (TipoFaixa.Canteiro, "CAN", "Canteiro", "can"),
        (TipoFaixa.Calcada, "CAL", "Calçada", "cal")
    };

    public static IEnumerable<TipoFaixa> Tipos => Tabela.Select(t => t.Tipo);

    /// <summary>Nome da faixa nas janelas.</summary>
    public static string Nome(TipoFaixa tipo) => Tabela[(int)tipo].Nome;

    public static TipoFaixa TipoDe(string nome) => Tabela.First(t => t.Nome == nome).Tipo;

    /// <summary>Nome do sentido nas janelas (estacas crescentes, decrescentes ou os dois).</summary>
    public static string NomeSentido(int sentido) => sentido > 0 ? "Crescente" : sentido < 0 ? "Decrescente" : "Duplo";

    public static int SentidoDe(string nome) => nome == "Crescente" ? 1 : nome == "Decrescente" ? -1 : 0;

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Faixa em poucas letras, para a linha de comando e relatorios (a seta e o sentido: ^ crescente, v decrescente).</summary>
    public static string Resumo(Faixa f) =>
        $"{Tabela[(int)f.Tipo].Curto} {N(f.Largura)}" + (!f.TemSentido ? "" : f.Sentido > 0 ? " ^" : f.Sentido < 0 ? " v" : " ^v");

    // ------------------------------------------------------------------
    // Regras
    // ------------------------------------------------------------------

    /// <summary>Por que estas faixas nao formam uma secao (null = formam).</summary>
    public static string? Validar(IReadOnlyList<Faixa> faixas)
    {
        if (!faixas.Any(f => f.NaPista))
            return "Falta uma faixa da pista.";
        if (faixas.Count > Maximo)
            return $"No máximo {Maximo} faixas.";

        for (int i = 0; i < faixas.Count; i++)
        {
            Faixa f = faixas[i];
            if (double.IsNaN(f.Largura) || f.Largura < 0.0005 || f.Largura > LarguraMaxima)
                return $"Largura inválida na faixa {i + 1} ({Nome(f.Tipo)}).";
            if (f.Tipo == TipoFaixa.Calcada && i > 0 && i < faixas.Count - 1)
                return "A calçada fica nas pontas da seção.";
        }

        int canteiros = faixas.Count(f => f.Tipo == TipoFaixa.Canteiro);
        if (canteiros > 1)
            return "Só um canteiro por seção.";
        if (canteiros == 1)
        {
            int k = Indice(faixas, f => f.Tipo == TipoFaixa.Canteiro);
            if (!faixas.Take(k).Any(f => f.NaPista) || !faixas.Skip(k + 1).Any(f => f.NaPista))
                return "O canteiro fica entre faixas da pista.";
        }

        return null;
    }

    private static int Indice(IReadOnlyList<Faixa> faixas, Func<Faixa, bool> quem)
    {
        for (int i = 0; i < faixas.Count; i++)
        {
            if (quem(faixas[i]))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Distancia do bordo esquerdo da pista ate a divisao de sentidos: onde a faixa de carros seguinte
    /// anda no outro sentido (null = via de um sentido, ou so faixas de mao dupla).
    /// </summary>
    public static double? Divisao(IReadOnlyList<Faixa> faixas)
    {
        double x = 0.0, fim = 0.0;
        int sentido = 0;
        foreach (Faixa f in faixas.Where(f => f.NaPista))
        {
            if (f.Motor && f.Sentido != 0)
            {
                if (sentido != 0 && f.Sentido != sentido)
                    return fim;
                sentido = f.Sentido;
            }

            x += f.Largura;
            if (f.Motor && f.Sentido != 0)
                fim = x;
        }

        return null;
    }

    /// <summary>Largura da pista (faixas entre os meios-fios, sem o canteiro).</summary>
    public static double Pista(IEnumerable<Faixa> faixas) => faixas.Where(f => f.NaPista).Sum(f => f.Largura);

    public static bool Iguais(IReadOnlyList<Faixa> a, IReadOnlyList<Faixa> b) =>
        a.Count == b.Count && Enumerable.Range(0, a.Count).All(i =>
            a[i].Tipo == b[i].Tipo && a[i].Sentido == b[i].Sentido && Math.Abs(a[i].Largura - b[i].Largura) < 1e-6);

    // ------------------------------------------------------------------
    // Texto gravado no desenho: "CAL2.5;ROL3.5-;ONI3.5+;CIC2.5"
    // ------------------------------------------------------------------

    public static string Texto(IEnumerable<Faixa> faixas) => string.Join(";", faixas.Select(f =>
        Tabela[(int)f.Tipo].Codigo + f.Largura.ToString("0.####", CultureInfo.InvariantCulture) +
        (f.Sentido > 0 ? "+" : f.Sentido < 0 ? "-" : "")));

    /// <summary>Faixas de um texto gravado (null = texto que nao forma uma secao).</summary>
    public static List<Faixa>? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return null;

        List<Faixa> r = new();
        foreach (string p in texto.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (p.Length < 4)
                return null;
            int t = Array.FindIndex(Tabela, x => p.StartsWith(x.Codigo, StringComparison.Ordinal));
            if (t < 0)
                return null;
            int sentido = p[^1] == '+' ? 1 : p[^1] == '-' ? -1 : 0;
            string numero = sentido == 0 ? p[3..] : p[3..^1];
            if (!double.TryParse(numero, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double largura))
                return null;
            r.Add(new Faixa(Tabela[t].Tipo, largura, sentido));
        }

        return Validar(r) is null ? r : null;
    }

    // ------------------------------------------------------------------
    // Operacoes da janela
    // ------------------------------------------------------------------

    /// <summary>Faixas equivalentes a uma secao: as dela, ou a pista em faixas iguais com calcada e canteiro.</summary>
    public static List<Faixa> DaSecao(RoadSection s)
    {
        if (s.PorFaixas)
            return s.Composicao.ToList();

        List<Faixa> r = new();
        if (s.CalcadaEm(RoadSection.Esquerda) > 1e-3)
            r.Add(new Faixa(TipoFaixa.Calcada, s.CalcadaEm(RoadSection.Esquerda)));
        r.AddRange(s.FaixasPostas().Select(p => p.Faixa with { Largura = Math.Round(p.Faixa.Largura, 4) }));
        if (s.CalcadaEm(RoadSection.Direita) > 1e-3)
            r.Add(new Faixa(TipoFaixa.Calcada, s.CalcadaEm(RoadSection.Direita)));
        return r;
    }

    /// <summary>Troca os lados: a primeira faixa vira a ultima e os sentidos se invertem.</summary>
    public static List<Faixa> Inverter(IReadOnlyList<Faixa> faixas) =>
        faixas.Reverse().Select(f => f with { Sentido = -f.Sentido }).ToList();

    /// <summary>
    /// Repete num lado as faixas do outro, com os sentidos invertidos. O centro e o canteiro, a divisao de
    /// sentidos ou, em via de um sentido so, a ponta da pista (a secao dobra).
    /// </summary>
    public static List<Faixa> Espelhar(IReadOnlyList<Faixa> faixas, bool ladoEsquerdo)
    {
        if (ladoEsquerdo)
            return Inverter(Espelhar(Inverter(faixas), false));

        int canteiro = Indice(faixas, f => f.Tipo == TipoFaixa.Canteiro);
        int inicio;
        if (canteiro >= 0)
        {
            inicio = canteiro + 1;
        }
        else
        {
            // Primeira faixa depois da divisao de sentidos.
            inicio = faixas.Count > 0 && faixas[0].Tipo == TipoFaixa.Calcada ? 1 : 0;
            if (Divisao(faixas) is double divisao)
            {
                double x = 0.0;
                for (int i = inicio; i < faixas.Count && x < divisao - 1e-6; i++)
                {
                    x += faixas[i].Largura;
                    inicio = i + 1;
                }
            }
        }

        List<Faixa> direita = faixas.Skip(inicio).ToList();
        List<Faixa> r = Inverter(direita);
        if (canteiro >= 0)
            r.Add(faixas[canteiro]);
        r.AddRange(direita);
        return r;
    }

    /// <summary>Lado (+1 esquerda, -1 direita) de uma faixa em relacao ao centro da secao.</summary>
    public static int LadoDe(IReadOnlyList<Faixa> faixas, int indice)
    {
        int canteiro = Indice(faixas, f => f.Tipo == TipoFaixa.Canteiro);
        if (canteiro >= 0)
            return indice < canteiro ? RoadSection.Esquerda : RoadSection.Direita;
        if (faixas[indice].Tipo == TipoFaixa.Calcada)
            return indice == 0 ? RoadSection.Esquerda : RoadSection.Direita;

        double x = 0.0, pista = Pista(faixas);
        for (int i = 0; i < indice; i++)
            x += faixas[i].NaPista ? faixas[i].Largura : 0.0;
        double meio = x + (faixas[indice].Largura / 2.0);
        return meio < (Divisao(faixas) ?? (pista / 2.0)) ? RoadSection.Esquerda : RoadSection.Direita;
    }

    /// <summary>
    /// Faixa nova com medidas usuais. Rolamento e onibus: desejavel da classe da via; ciclofaixa: util
    /// desejavel do MBST Vol. VIII (1,50 m num sentido, 2,50 m nos dois); estacionamento: IPR-740 Tab.72.
    /// </summary>
    public static Faixa Nova(TipoFaixa tipo, RoadSection s, int sentido) => tipo switch
    {
        TipoFaixa.Rolamento => new Faixa(tipo, s.Tipo switch
        {
            "Transito rapido" => 3.60,
            "Arterial" or "Coletora" => 3.50,
            _ => 3.30
        }, sentido),
        TipoFaixa.Onibus => new Faixa(tipo, 3.50, sentido),
        TipoFaixa.Ciclofaixa => new Faixa(tipo, sentido == 0 ? 2.50 : 1.50, sentido),
        TipoFaixa.Estacionamento => new Faixa(tipo, 2.50),
        TipoFaixa.Canteiro => new Faixa(tipo, 2.00),
        _ => new Faixa(tipo, 2.50)
    };

    /// <summary>
    /// Inclui uma faixa perto da linha marcada e devolve onde ela ficou: calcada vai para a ponta livre,
    /// canteiro para a divisao de sentidos e as demais para a direita da marcada, sem passar da calcada.
    /// </summary>
    public static int Incluir(List<Faixa> faixas, TipoFaixa tipo, int marcada, RoadSection s)
    {
        int ini = faixas.Count > 0 && faixas[0].Tipo == TipoFaixa.Calcada ? 1 : 0;
        int fim = faixas.Count > ini && faixas[^1].Tipo == TipoFaixa.Calcada ? faixas.Count - 1 : faixas.Count;

        int onde;
        int sentido = 1;
        switch (tipo)
        {
            case TipoFaixa.Calcada:
                onde = fim < faixas.Count && ini == 0 ? 0 : faixas.Count;
                break;

            case TipoFaixa.Canteiro:
                onde = Math.Clamp(marcada + 1, ini, fim);
                if (Divisao(faixas) is double divisao)
                {
                    double x = 0.0;
                    for (onde = ini; onde < fim && x < divisao - 1e-6; onde++)
                        x += faixas[onde].Largura;
                }

                break;

            default:
                onde = marcada < 0 ? fim : Math.Clamp(marcada + 1, ini, fim);
                if (marcada >= 0 && marcada < faixas.Count)
                {
                    Faixa f = faixas[marcada];
                    sentido = f.TemSentido && f.Sentido != 0 ? f.Sentido : -LadoDe(faixas, marcada);
                }

                break;
        }

        faixas.Insert(onde, Nova(tipo, s, sentido));
        return onde;
    }
}
