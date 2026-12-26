using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Elementos de intersecao ligados aos eixos (sem dependencia do AutoCAD).
//
// Os elementos ficam gravados no proprio eixo (XData) e sao ancorados no no
// mais proximo da estaca gravada: se o eixo ou o cruzamento se move, o
// elemento acompanha.
// =============================================================================

internal enum AxisEventKind
{
    /// <summary>Alargamento de pista (faixa de conversao a direita/esquerda) com taper.</summary>
    Alargamento,

    /// <summary>Ilha em gota na aproximacao do no (pista alarga dos dois lados).</summary>
    Gota,

    /// <summary>Faixa de conversao a esquerda tirada do canteiro central.</summary>
    Baia,

    /// <summary>Abertura do canteiro central (retorno), no meio da quadra.</summary>
    Abertura,

    /// <summary>Alargamento por pontos arrastados no meio-fio, ligados entre si e concordados.</summary>
    Pontos,

    /// <summary>Superelevacao de uma curva do eixo (ViarioSuper.cs).</summary>
    Superelevacao
}

/// <summary>
/// Ponto arrastado no meio-fio: estaca a partir da ancora do elemento, largura a mais que a da secao e raio da
/// concordancia, medido na face.
/// </summary>
internal readonly record struct PontoBordo(double U, double Largura, double Raio);

internal sealed class AxisEvent
{
    public AxisEventKind Kind { get; set; }

    /// <summary>Estaca de ancoragem (no mais proximo; na Abertura, o centro).</summary>
    public double S { get; set; }

    /// <summary>Lado do no em que o elemento fica: -1 = estacas menores, +1 = maiores.</summary>
    public int Dir { get; set; } = -1;

    /// <summary>Lado para quem chega no no: +1 direita, -1 esquerda, 0 ambos.</summary>
    public int Side { get; set; } = 1;

    public double Width { get; set; } = 3.0;

    /// <summary>Trecho com largura total (armazenamento / comprimento da ilha).</summary>
    public double Length { get; set; } = 30.0;

    /// <summary>Taper de saida (longe do no): a largura volta a zero ao fim do armazenamento.</summary>
    public double Taper { get; set; } = 20.0;

    /// <summary>
    /// Taper de entrada (junto ao no): a largura cresce de zero, a partir da pista
    /// transversal, ate a largura total. 0 = comeca ja com a largura total (padrao).
    /// Com Taper = 0 e TaperIn > 0 o alargamento comeca na intersecao e segue ate o fim.
    /// </summary>
    public double TaperIn { get; set; }

    /// <summary>Recuo da ponta da gota em relacao a pista transversal.</summary>
    public double Gap { get; set; } = 1.5;

    /// <summary>Taper em curva suave (reversa) em vez de reto.</summary>
    public bool Smooth { get; set; } = true;

    /// <summary>
    /// Alargamento por pontos: em ordem de estaca, o primeiro e o ultimo com largura 0 (onde ele nasce e morre). Side e o
    /// lado do eixo (+1 esquerda, -1 direita), e nao o de quem chega.
    /// </summary>
    public IReadOnlyList<PontoBordo> Pontos { get; set; } = Array.Empty<PontoBordo>();

    /// <summary>Alargamento por pontos: S e a estaca de uma intersecao, e o elemento anda com ela.</summary>
    public bool Preso { get; set; }

    /// <summary>
    /// Superelevacao: taxa cheia (0.04 = 4%). S e o meio da curva, Side para onde ela vira (+1 esquerda), Width e Length o
    /// raio e o comprimento dela quando foi gravada.
    /// </summary>
    public double Taxa { get; set; }

    /// <summary>Superelevacao: transicao no comeco e no fim da curva, no sentido do eixo (nulo = automatica).</summary>
    public TransicaoSuper? Entrada { get; set; }
    public TransicaoSuper? Saida { get; set; }

    /// <summary>Concordancia de fabrica dos pontos do meio-fio (m).</summary>
    public const double RaioDoPonto = 3.0;

    /// <summary>Se o elemento cabe no texto gravado no eixo (255 letras): e o limite de pontos.</summary>
    public bool Cabe => Serialize().Length <= 255;

    /// <summary>Alargamento por pontos com estes pontos: Width e Length sao a maior largura e o comprimento.</summary>
    public AxisEvent ComPontos(IEnumerable<PontoBordo> pontos)
    {
        AxisEvent e = Clone();

        // Sem o zero negativo que sobra de arredondar -0.003: ele seria gravado como "-0".
        e.Pontos = pontos.Select(p => p.U == 0.0 ? p with { U = 0.0 } : p).OrderBy(p => p.U).ToList();
        e.Width = e.Pontos.Count == 0 ? 0 : e.Pontos.Max(p => p.Largura);
        e.Length = e.Pontos.Count == 0 ? 0 : e.Pontos[^1].U - e.Pontos[0].U;
        return e;
    }

    /// <summary>Estaca do meio do elemento.</summary>
    public double Meio => Kind switch
    {
        AxisEventKind.Abertura or AxisEventKind.Superelevacao => S,
        AxisEventKind.Pontos => Pontos.Count == 0 ? S : S + ((Pontos[0].U + Pontos[^1].U) / 2.0),
        _ => S + (Dir * (Gap + (Length / 2.0)))
    };

    public AxisEvent Clone() => (AxisEvent)MemberwiseClone();

    /// <summary>O eixo deste comprimento mudou de sentido: o elemento fica no mesmo lugar.</summary>
    public void Inverter(double comprimento)
    {
        S = Math.Max(0.0, comprimento - S);
        if (Kind == AxisEventKind.Superelevacao)
        {
            Side = -Side;
            (Entrada, Saida) = (Saida, Entrada);
            return;
        }

        Dir = -Dir;
        if (Kind != AxisEventKind.Pontos)
            return;
        Side = -Side;
        Pontos = Pontos.Reverse().Select(p => p with { U = 0.0 - p.U }).ToList();
    }

    /// <summary>Numero para gravar ou mostrar. Um valor negativo que arredonda para zero sairia "-0".</summary>
    private static string N(double v, string formato = "0.####")
    {
        string texto = v.ToString(formato, CultureInfo.InvariantCulture);
        return texto == "-0" ? "0" : texto;
    }

    public string Serialize()
    {
        string texto = string.Join(";", new[]
        {
            "EV1", Kind.ToString(), N(S), Dir.ToString(CultureInfo.InvariantCulture),
            Side.ToString(CultureInfo.InvariantCulture), N(Width), N(Length), N(Taper), N(Gap), Smooth ? "1" : "0", N(TaperIn)
        });
        static string T(TransicaoSuper? t) => t is TransicaoSuper x ? N(x.Fora, "0.##") + ":" + N(x.Dentro, "0.##") : "";
        return Kind switch
        {
            AxisEventKind.Superelevacao => texto + ";" + N(Taxa) + ";" + T(Entrada) + ";" + T(Saida),
            AxisEventKind.Pontos => texto + ";" + (Preso ? "N" : "E") + ";" +
                string.Join("|", Pontos.Select(p => N(p.U, "0.##") + ":" + N(p.Largura, "0.###") + (p.Raio == RaioDoPonto ? "" : ":" + N(p.Raio, "0.##")))),
            _ => texto
        };
    }

    public static AxisEvent? Parse(string text)
    {
        string[] p = text.Split(';');
        if (p.Length < 10 || p[0] != "EV1" || !Enum.TryParse(p[1], out AxisEventKind kind))
            return null;

        // "-0", gravado por versoes antigas, e lido como zero.
        static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v != 0.0 ? v : 0.0;
        static int I(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

        static TransicaoSuper? T(string s) => s.Split(':') is { Length: 2 } t ? new TransicaoSuper(D(t[0]), D(t[1])) : null;

        AxisEvent e = new()
        {
            Kind = kind,
            S = D(p[2]),
            Dir = I(p[3]) >= 0 ? 1 : -1,
            Side = Math.Sign(I(p[4])),
            Width = D(p[5]),
            Length = D(p[6]),
            Taper = D(p[7]),
            Gap = D(p[8]),
            Smooth = p[9] == "1",
            TaperIn = p.Length > 10 ? D(p[10]) : 0.0
        };
        if (kind == AxisEventKind.Superelevacao)
        {
            e.Taxa = p.Length > 11 ? D(p[11]) : 0.0;
            e.Entrada = p.Length > 12 ? T(p[12]) : null;
            e.Saida = p.Length > 13 ? T(p[13]) : null;
        }
        else if (kind == AxisEventKind.Pontos)
        {
            e.Preso = p.Length > 11 && p[11] == "N";
            e.Pontos = p.Length <= 12
                ? Array.Empty<PontoBordo>()
                : p[12].Split('|', StringSplitOptions.RemoveEmptyEntries).Select(t => t.Split(':')).Where(t => t.Length > 1)
                    .Select(t => new PontoBordo(D(t[0]), D(t[1]), t.Length > 2 ? D(t[2]) : RaioDoPonto)).OrderBy(t => t.U).ToList();
        }

        return e;
    }

    /// <summary>Onde fica o taper: longe do no (saida), junto ao no (entrada) ou nos dois.</summary>
    public string TaperMode => TaperIn > 1e-9 ? (Taper > 1e-9 ? "ambos" : "junto") : "longe";

    private string Tapers() =>
        (TaperIn > 1e-9 ? $" + taper de entrada {N(TaperIn)} m" : "") + (Taper > 1e-9 ? $" + taper {N(Taper)} m" : "");

    public string Describe() => Kind switch
    {
        AxisEventKind.Alargamento =>
            $"alargamento {(Side > 0 ? "a direita" : Side < 0 ? "a esquerda" : "dos dois lados")} {N(Width)} m, {N(Length)} m{Tapers()}",
        AxisEventKind.Gota => $"gota {N(Width)} x {N(Length)} m, recuo {N(Gap)} m, taper {N(Taper)} m",
        AxisEventKind.Baia => $"baia no canteiro {N(Width)} m, {N(Length)} m{Tapers()}",
        AxisEventKind.Superelevacao => $"superelevacao de {ViarioSuper.Porcento(Taxa, false)}, curva de R {N(Width)} m",
        AxisEventKind.Pontos => $"alargamento por pontos a {(Side > 0 ? "esquerda" : "direita")} do eixo, ate {N(Width)} m em {N(Length)} m",
        _ => $"abertura do canteiro {N(Length)} m"
    };
}

/// <summary>Esquina com faixa livre de conversao a direita e ilha triangular.</summary>
internal sealed class SlipLane
{
    /// <summary>Raio do meio-fio externo da faixa livre (face).</summary>
    public double Radius { get; set; } = 25.0;

    /// <summary>Largura da faixa livre.</summary>
    public double Width { get; set; } = 5.0;

    /// <summary>Afastamento da ilha em relacao aos bordos das vias.</summary>
    public double Setback { get; set; } = 0.6;

    private static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public string Serialize() => string.Join(";", N(Radius), N(Width), N(Setback));

    public static SlipLane? Parse(string text)
    {
        string[] p = text.Split(';');
        if (p.Length < 3)
            return null;

        static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0.0;
        return new SlipLane { Radius = D(p[0]), Width = D(p[1]), Setback = D(p[2]) };
    }
}
