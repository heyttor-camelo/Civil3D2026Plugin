using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Desenho cotado do corte transversal (C# puro): vira uma lista de retas, areas e
// textos em px, que o painel (WPF) e a janela de faixas (GDI+) so pintam.
// Assim as duas vistas sao iguais e o desenho pode ser conferido fora do Civil.
// =============================================================================

internal readonly record struct CorTela(byte R, byte G, byte B);

internal enum Alinhado
{
    Esquerda,
    Centro,
    Direita
}

/// <summary>Elemento do desenho, em px da vista (Y para baixo).</summary>
internal abstract record Traco(CorTela Cor);

/// <summary>Reta; o tracejado e em multiplos da espessura (como no WPF e no GDI+).</summary>
internal sealed record TracoReta(double X1, double Y1, double X2, double Y2, CorTela Cor, double Espessura, double[]? Tracejado = null) : Traco(Cor);

internal sealed record TracoArea((double X, double Y)[] Pontos, CorTela Cor) : Traco(Cor);

/// <summary>Texto em Consolas; Y = topo.</summary>
internal sealed record TracoTexto(string Texto, double X, double Y, double Tamanho, CorTela Cor, Alinhado Lado) : Traco(Cor);

/// <summary>O que aparece no desenho e como ele e enquadrado.</summary>
internal sealed class PerfilOpcoes
{
    public bool Grade { get; init; } = true;
    public bool Eixo { get; init; } = true;
    public bool Titulo { get; init; } = true;
    public bool Nomes { get; init; } = true;
    public bool Cotas { get; init; } = true;
    public bool Regua { get; init; } = true;

    /// <summary>Texto do alto da vista.</summary>
    public string Cabecalho { get; init; } = "";

    /// <summary>Ampliacao sobre o enquadramento e deslocamento do centro (m, positivo para a direita).</summary>
    public double Zoom { get; init; } = 1.0;
    public double Centro { get; init; }

    /// <summary>Faixa em destaque (linha da composicao; -1 = nenhuma).</summary>
    public int Marcada { get; init; } = -1;

    /// <summary>
    /// Caimento da pista em cada lado do eixo (positivo = desce para o bordo): o corte sai inclinado, com o valor escrito.
    /// Nulo = plano.
    /// </summary>
    public (double Esquerda, double Direita)? Caimentos { get; init; }
}

/// <summary>Corte transversal cotado, sem escala vertical.</summary>
internal sealed class PerfilDesenho
{
    /// <summary>Altura da regua de afastamentos embaixo da vista (px).</summary>
    public const double AlturaRegua = 16;

    public static readonly CorTela Fundo = new(56, 58, 62);
    private static readonly CorTela GradeMenor = new(66, 68, 73);
    private static readonly CorTela GradeMaior = new(86, 88, 94);
    private static readonly CorTela FundoRegua = new(44, 46, 50);
    private static readonly CorTela Tinta = new(225, 225, 225);
    private static readonly CorTela TintaMedia = new(190, 190, 190);
    private static readonly CorTela TintaLeve = new(140, 140, 140);
    private static readonly CorTela Texto = new(205, 205, 205);
    private static readonly CorTela CorEixo = new(220, 80, 80);
    private static readonly CorTela Amarela = new(240, 190, 30);
    private static readonly CorTela Branca = new(245, 245, 245);
    private static readonly CorTela Verde = new(110, 170, 110);
    private static readonly CorTela Destaque = new(255, 176, 0);
    private static readonly CorTela Falta = new(255, 110, 90);

    /// <summary>Largura de uma letra da Consolas em relacao ao tamanho da fonte.</summary>
    private const double Letra = 0.55;

    private readonly List<Traco> _tracos = new();
    private readonly PerfilVia _perfil;
    private readonly (double Esquerda, double Direita)? _caimentos;
    private readonly double _bordoE, _bordoD;

    /// <summary>
    /// Quanto o bordo da pista sobe ou desce no desenho por unidade de caimento (px): 9 px com 4%. Numa vista baixa, menos,
    /// para as cotas caberem embaixo.
    /// </summary>
    private double _inclinacao = 225;

    private PerfilDesenho(PerfilVia perfil, PerfilOpcoes o)
    {
        _perfil = perfil;
        _caimentos = o.Caimentos;
        _bordoE = perfil.Pecas.Where(x => x.NaPista).Select(x => x.De).DefaultIfEmpty(0.0).Max();
        _bordoD = perfil.Pecas.Where(x => x.NaPista).Select(x => -x.Ate).DefaultIfEmpty(0.0).Max();
    }

    /// <summary>
    /// Quanto o corte desce num afastamento (direita positiva), em px: reto do eixo ao bordo da pista, e dali em diante o
    /// mesmo.
    /// </summary>
    private double Desce(double afastamento)
    {
        if (_caimentos is not (double esquerda, double direita))
            return 0;
        (double caimento, double bordo) = afastamento < 0 ? (esquerda, _bordoE) : (direita, _bordoD);
        return bordo < 0.1 ? 0 : caimento * _inclinacao * Math.Min(Math.Abs(afastamento) / bordo, 1.0);
    }

    public IReadOnlyList<Traco> Tracos => _tracos;

    /// <summary>Px por metro e o afastamento (direita positiva) no meio da vista.</summary>
    public double Escala { get; private set; }
    public double Centro { get; private set; }
    public double Largura { get; private set; }

    /// <summary>Afastamento do eixo (direita positiva, como na regua) para px e de volta.</summary>
    public double Px(double afastamento) => (Largura / 2.0) + ((afastamento - Centro) * Escala);
    public double Afastamento(double px) => Centro + ((px - (Largura / 2.0)) / Escala);

    /// <summary>Linha da composicao debaixo de um ponto da vista (-1 = nenhuma).</summary>
    public int FaixaEm(double px)
    {
        double esquerda = -Afastamento(px);
        foreach (PecaPerfil p in _perfil.Pecas)
        {
            if (esquerda <= p.De && esquerda >= p.Ate)
                return p.Indice;
        }

        return -1;
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Nome(PecaPerfil p) => p.Tipo switch
    {
        TipoPeca.Sarjeta => "SARJETA",
        TipoPeca.MeioFio => "MEIO-FIO",
        TipoPeca.Sobra => p.Nota,
        TipoPeca.Ilha => "ILHA",
        _ => ViarioFaixas.Nome((TipoFaixa)(int)p.Tipo).ToUpperInvariant()
    };

    private static string NomeCurto(PecaPerfil p) => p.Tipo switch
    {
        TipoPeca.Rolamento => "ROL.",
        TipoPeca.Onibus => "ÔNIB.",
        TipoPeca.Ciclofaixa => "CICLO",
        TipoPeca.Estacionamento => "ESTAC.",
        TipoPeca.Canteiro => "CANT.",
        TipoPeca.Calcada => "CALÇ.",
        TipoPeca.Sobra => p.Nota switch
        {
            "ALARGAMENTO" => "ALARG.",
            "CONVERSÃO" => "CONV.",
            "ABERTURA" => "ABERT.",
            _ => "ESQ."
        },
        _ => ""
    };

    private static CorTela Preenchimento(TipoPeca tipo) => tipo switch
    {
        TipoPeca.Onibus => new CorTela(38, 62, 98),
        TipoPeca.Ciclofaixa => new CorTela(122, 50, 44),
        TipoPeca.Estacionamento => new CorTela(66, 60, 80),
        TipoPeca.Canteiro => new CorTela(56, 84, 52),
        TipoPeca.Calcada => new CorTela(98, 95, 88),
        TipoPeca.Sarjeta => new CorTela(92, 95, 98),
        TipoPeca.MeioFio => new CorTela(132, 134, 136),
        TipoPeca.Sobra => new CorTela(82, 70, 38),
        TipoPeca.Ilha => new CorTela(90, 60, 90),
        _ => new CorTela(38, 40, 44)
    };

    // ------------------------------------------------------------------
    // Pincel
    // ------------------------------------------------------------------

    private void Reta(double x1, double y1, double x2, double y2, CorTela cor, double espessura = 1.0, double[]? tracejado = null) =>
        _tracos.Add(new TracoReta(x1, y1, x2, y2, cor, espessura, tracejado));

    private void Area(CorTela cor, params (double X, double Y)[] pontos) => _tracos.Add(new TracoArea(pontos, cor));

    private void Escrever(string texto, double x, double y, double tamanho, CorTela cor, Alinhado lado = Alinhado.Centro) =>
        _tracos.Add(new TracoTexto(texto, x, y, tamanho, cor, lado));

    private static double LarguraDe(string texto, double tamanho) => texto.Length * tamanho * Letra;

    // ------------------------------------------------------------------
    // Montagem
    // ------------------------------------------------------------------

    /// <summary>Desenha o corte numa vista de <paramref name="w"/> x <paramref name="h"/> px.</summary>
    public static PerfilDesenho Montar(PerfilVia perfil, double w, double h, PerfilOpcoes o)
    {
        PerfilDesenho d = new(perfil, o);
        d.Desenhar(w, h, o);
        return d;
    }

    private void Desenhar(double w, double h, PerfilOpcoes o)
    {
        PerfilVia p = _perfil;
        RoadSection s = p.Secao;
        List<PecaPerfil> pecas = p.Pecas;

        // Enquadramento pela secao tipo: a escala nao pula quando um lado abre num cruzamento.
        double aL = Math.Max(p.Esquerda, s.EdgeOffset(EdgeLevel.Alinhamento, RoadSection.Esquerda));
        double aR = Math.Max(p.Direita, s.EdgeOffset(EdgeLevel.Alinhamento, RoadSection.Direita));
        bool fechado = !p.AbertoEsquerda && !p.AbertoDireita && pecas.Count > 0;
        double disponivel = fechado ? s.LarguraDisponivel : 0.0;
        double meioSecao = (p.Direita - p.Esquerda) / 2.0;
        if (disponivel > p.Total)
        {
            double folga = Math.Min(disponivel, p.Total * 1.3) / 2.0;
            aL = Math.Max(aL, folga - meioSecao);
            aR = Math.Max(aR, folga + meioSecao);
        }

        double margem = Math.Max(1.5, (aL + aR) * 0.08);
        Largura = w;
        Escala = Math.Max(w - 60, 20) / (aL + aR + (2 * margem)) * o.Zoom;
        Centro = ((aR - aL) / 2.0) + o.Centro;

        // Alturas (px): pista, topo do meio-fio e base do corte; linhas de cota embaixo.
        double fundo = h - (o.Regua ? AlturaRegua : 0.0);
        int linhas = disponivel > 1e-3 ? 4 : 3;
        double maior = Math.Max(Math.Abs(Desce(-_bordoE)), Math.Abs(Desce(_bordoD))), cabe = Math.Max(4, fundo - 94 - ((linhas - 1) * 15));
        if (maior > cabe)
            _inclinacao *= cabe / maior;
        double queda = Math.Max(0, Math.Max(Desce(-_bordoE), Desce(_bordoD)));
        double via = Math.Round(Math.Max(54, Math.Min(h * 0.40, fundo - (50 + ((linhas - 1) * 15))) - (queda / 2.0)));
        double guia = via - 10, chao = via + 14;

        double x0 = 0, x1 = w;
        if (o.Regua || o.Grade)
            Regua(x0, x1, h, fundo, o);

        // Terreno e eixo.
        Reta(Px(-aL - (margem * 0.7)), chao + 0.5, Px(aR + (margem * 0.7)), chao + 0.5, TintaLeve, 1, new[] { 6.0, 3.0 });

        for (int i = 0; i < pecas.Count; i++)
            Corpo(pecas, i, via, guia, chao);
        for (int i = 0; i < pecas.Count; i++)
            Contorno(pecas, i, via, guia, chao);
        if (p.AbertoEsquerda)
            Aberto(-p.Esquerda, -1, via, chao, o.Nomes);
        if (p.AbertoDireita)
            Aberto(p.Direita, 1, via, chao, o.Nomes);

        if (o.Eixo)
        {
            bool rotulo = o.Titulo && via >= 84;
            Reta(Px(0), rotulo ? 34 : 20, Px(0), chao + 8, CorEixo, 0.9, new[] { 14.0, 4.0, 2.0, 4.0 });
            if (rotulo)
                Escrever("EIXO", Px(0), 22, 9, CorEixo);
        }

        foreach (PecaPerfil peca in pecas)
            Rotulo(peca, via, o);
        if (_caimentos is (double cE, double cD))
        {
            Caimento(-_bordoE / 2.0, cE, via);
            Caimento(_bordoD / 2.0, cD, via);
        }

        if (o.Marcada >= 0)
            Marcar(pecas.Where(x => x.Indice == o.Marcada).ToList(), via, chao);

        if (o.Cotas)
            Cotar(p, disponivel, meioSecao, chao, queda, fundo, linhas);

        if (o.Titulo)
        {
            if (o.Cabecalho.Length > 0)
                Escrever(o.Cabecalho, 8, 6, 9.5, Texto, Alinhado.Esquerda);
            Escrever("LE", Px(-aL - (margem * 0.6)), via - 7, 9, TintaLeve);
            Escrever("LD", Px(aR + (margem * 0.6)), via - 7, 9, TintaLeve);
        }
    }

    /// <summary>Regua de afastamentos embaixo e grade vertical a cada metro.</summary>
    private void Regua(double x0, double x1, double h, double fundo, PerfilOpcoes o)
    {
        if (o.Regua)
        {
            Area(FundoRegua, (x0, fundo), (x1, fundo), (x1, h), (x0, h));
            Reta(x0, fundo + 0.5, x1, fundo + 0.5, GradeMaior);
        }

        double passoTexto = Escala >= 40 ? 1 : Escala >= 18 ? 2 : Escala >= 8 ? 5 : 10;
        double passo = Escala >= 4 ? 1 : passoTexto;
        double ate = Afastamento(x1);
        for (double x = Math.Ceiling(Afastamento(x0) / passo) * passo; x <= ate; x += passo)
        {
            double px = Math.Round(Px(x)) + 0.5;
            bool maior = Math.Abs((x / passoTexto) - Math.Round(x / passoTexto)) < 1e-9;
            if (o.Grade)
                Reta(px, 0, px, fundo, maior ? GradeMaior : GradeMenor);
            if (!o.Regua)
                continue;
            Reta(px, fundo, px, fundo + (maior ? 5 : 3), Texto);
            if (maior)
                Escrever(x.ToString("+0;-0;0", CultureInfo.InvariantCulture), px, fundo + 2, 9.5, Texto);
        }
    }

    /// <summary>Se ha meio-fio encostado na peca do lado de dentro (a calcada fica na altura dele).</summary>
    private static bool ComGuia(List<PecaPerfil> pecas, int i) =>
        (i > 0 && pecas[i - 1].Tipo == TipoPeca.MeioFio) || (i + 1 < pecas.Count && pecas[i + 1].Tipo == TipoPeca.MeioFio);

    /// <summary>Alturas do topo da peca na borda esquerda e na borda direita.</summary>
    private static (double De, double Ate) Topo(List<PecaPerfil> pecas, int i, double via, double guia)
    {
        PecaPerfil p = pecas[i];
        switch (p.Tipo)
        {
            case TipoPeca.Sarjeta:
                return p.Meio > 0 ? (via + 3.5, via + 0.5) : (via + 0.5, via + 3.5);
            case TipoPeca.Calcada when !ComGuia(pecas, i):
                return (via - 2, via - 2);
            case TipoPeca.Calcada or TipoPeca.MeioFio or TipoPeca.Canteiro or TipoPeca.Ilha:
                return (guia + 0.5, guia + 0.5);
            default:
                return (via + 0.5, via + 0.5);
        }
    }

    private void Corpo(List<PecaPerfil> pecas, int i, double via, double guia, double chao)
    {
        PecaPerfil p = pecas[i];
        (double de, double ate) = Topo(pecas, i, via, guia);
        double a = Px(-p.De), b = Px(-p.Ate), da = Desce(-p.De), db = Desce(-p.Ate);
        if (Quebra(p))
            Area(Preenchimento(p.Tipo), (a, de + da), (Px(0), (de + ate) / 2.0), (b, ate + db), (b, chao + db), (Px(0), chao), (a, chao + da));
        else
            Area(Preenchimento(p.Tipo), (a, de + da), (b, ate + db), (b, chao + db), (a, chao + da));
    }

    /// <summary>A peca passa por cima do eixo, onde o caimento muda.</summary>
    private bool Quebra(PecaPerfil p) => _caimentos is not null && p.De > 0.01 && p.Ate < -0.01;

    /// <summary>Linha do topo, degraus entre as pecas, textura e a marca da divisa com a faixa seguinte.</summary>
    private void Contorno(List<PecaPerfil> pecas, int i, double via, double guia, double chao)
    {
        PecaPerfil p = pecas[i];
        (double de, double ate) = Topo(pecas, i, via, guia);
        double a = Px(-p.De), b = Px(-p.Ate), da = Desce(-p.De), db = Desce(-p.Ate);
        if (Quebra(p))
        {
            Reta(a, de + da, Px(0), (de + ate) / 2.0, Tinta, 1.4);
            Reta(Px(0), (de + ate) / 2.0, b, ate + db, Tinta, 1.4);
        }
        else
        {
            Reta(a, de + da, b, ate + db, Tinta, 1.4);
        }

        if (p.Tipo == TipoPeca.Calcada)
        {
            for (double x = a + 6; x < b - 3; x += 9)
                Reta(x, de + da + 3, x + 1.5, de + da + 4.5, new CorTela(150, 148, 140), 0.8);
        }
        else if (p.Tipo == TipoPeca.Canteiro)
        {
            for (double x = a + 5; x < b - 3; x += 8)
            {
                double d = Desce(Afastamento(x));
                Reta(x, de + d - 3.5, x + 1, de + d - 0.5, Verde, 0.9);
            }
        }
        else if (p.Tipo == TipoPeca.MeioFio)
        {
            Reta(a, de + da, a, chao + da, TintaMedia, 0.8);
            Reta(b, ate + db, b, chao + db, TintaMedia, 0.8);
        }

        // Pontas do corte: calcada desce na vertical; bordo livre tem uma pequena saia.
        if (i == 0 && !_perfil.AbertoEsquerda)
            Ponta(p, a, de + da, -1, chao + da);
        if (i == pecas.Count - 1 && !_perfil.AbertoDireita)
            Ponta(p, b, ate + db, 1, chao + db);
        if (i == pecas.Count - 1)
            return;

        PecaPerfil q = pecas[i + 1];
        double proximo = Topo(pecas, i + 1, via, guia).De;
        if (Math.Abs(proximo - ate) > 0.1)
            Reta(b, ate + db, b, proximo + db, Tinta, 1.4);
        if (p.NaPista && q.NaPista)
        {
            // Amarela entre sentidos opostos de carros; branca tracejada entre faixas iguais; branca cheia no resto.
            bool contrarios = p.Sentido * q.Sentido < 0;
            bool divide = contrarios && p.Motor && q.Motor;
            Reta(b, via + db - 6, b, via + db, divide ? Amarela : Branca, divide ? 1.8 : 1.3, p.Tipo == q.Tipo && !contrarios ? new[] { 1.6, 1.4 } : null);
        }
    }

    private void Ponta(PecaPerfil p, double x, double topo, int lado, double chao)
    {
        if (p.Tipo is TipoPeca.Calcada or TipoPeca.MeioFio)
            Reta(x, topo, x, chao, TintaMedia, 0.8);
        else
            Reta(x, topo, x + (lado * 0.6 * Escala), chao, TintaMedia, 0.9);
    }

    /// <summary>Lado sem meio-fio nesta estaca: a pista segue pela transversal (linha de quebra).</summary>
    private void Aberto(double afastamento, int lado, double via, double chao, bool nome)
    {
        double x = Px(afastamento), fim = x + (lado * 34), desce = Desce(afastamento);
        (via, chao) = (via + desce, chao + desce);
        Reta(x, via + 0.5, fim, via + 0.5, TintaMedia, 1.2, new[] { 5.0, 3.0 });
        double z = x + (lado * 20), m = (via + chao) / 2.0;
        Reta(z, via - 6, z, m - 5, TintaMedia);
        Reta(z, m - 5, z - 4, m - 1.5, TintaMedia);
        Reta(z - 4, m - 1.5, z + 4, m + 1.5, TintaMedia);
        Reta(z + 4, m + 1.5, z, m + 5, TintaMedia);
        Reta(z, m + 5, z, chao + 4, TintaMedia);
        if (nome)
            Escrever("CRUZAMENTO", x + (lado * 6), via - 42, 9, TintaMedia, lado > 0 ? Alinhado.Esquerda : Alinhado.Direita);
    }

    /// <summary>Nome da peca e seta do sentido (para cima = estacas crescentes, afastando de quem olha).</summary>
    private void Rotulo(PecaPerfil p, double via, PerfilOpcoes o)
    {
        double px = p.Largura * Escala;
        double x = Px(-p.Meio);
        via += Desce(-p.Meio);

        bool seta = p.Tipo is TipoPeca.Rolamento or TipoPeca.Onibus or TipoPeca.Ciclofaixa;
        if (seta && px >= 12)
        {
            // Faixa em cima do eixo: a seta sai da linha dele.
            double xs = o.Eixo && Math.Abs(x - Px(0)) < 7 && px > 40 ? x + 12 : x;
            double pe = via - 11, ponta = via - 26;
            Reta(xs, pe, xs, ponta, TintaMedia, 1.2);
            if (p.Sentido >= 0)
            {
                Reta(xs - 3.5, ponta + 5, xs, ponta, TintaMedia, 1.2);
                Reta(xs, ponta, xs + 3.5, ponta + 5, TintaMedia, 1.2);
            }

            if (p.Sentido <= 0)
            {
                Reta(xs - 3.5, pe - 5, xs, pe, TintaMedia, 1.2);
                Reta(xs, pe, xs + 3.5, pe - 5, TintaMedia, 1.2);
            }
        }

        if (!o.Nomes || p.Tipo is TipoPeca.Sarjeta or TipoPeca.MeioFio)
            return;
        string nome = Nome(p);
        if (LarguraDe(nome, 9) > px - 10)
            nome = NomeCurto(p);
        double largura = LarguraDe(nome, 9);
        if (nome.Length == 0 || largura > px - 2)
            return;

        // Nome em cima da linha do eixo: apaga a linha atras dele.
        double y = _caimentos is null ? via - 42 : Math.Max(via - 42, 18);
        if (o.Eixo && Math.Abs(x - Px(0)) < (largura / 2.0) + 2)
            Area(Fundo, (x - (largura / 2.0) - 2, y), (x + (largura / 2.0) + 2, y), (x + (largura / 2.0) + 2, y + 11), (x - (largura / 2.0) - 2, y + 11));
        Escrever(nome, x, y, 9, p.Tipo == TipoPeca.Sobra ? Amarela : TintaMedia);
    }

    /// <summary>Caimento de um lado, dentro da pista, com a seta para onde a agua corre.</summary>
    private void Caimento(double afastamento, double caimento, double via)
    {
        string valor = ViarioSuper.Porcento(Math.Abs(caimento), false);
        bool paraDireita = caimento > 0 == afastamento > 0;
        string texto = Math.Abs(caimento) < 5e-5 ? valor : paraDireita ? valor + " \u2192" : "\u2190 " + valor;
        if (LarguraDe(texto, 9) < 2.0 * Math.Abs(afastamento) * Escala)
            Escrever(texto, Px(afastamento), via + Desce(afastamento) + 2, 9, Destaque);
    }

    /// <summary>Contorno da faixa marcada na lista.</summary>
    private void Marcar(List<PecaPerfil> marcadas, double via, double chao)
    {
        foreach (PecaPerfil p in marcadas)
        {
            double a = Px(-p.De) + 1, b = Px(-p.Ate) - 1, y0 = via - 47, y1 = chao + 2;
            Reta(a, y0, b, y0, Destaque, 1.6);
            Reta(b, y0, b, y1, Destaque, 1.6);
            Reta(b, y1, a, y1, Destaque, 1.6);
            Reta(a, y1, a, y0, Destaque, 1.6);
        }
    }

    // ------------------------------------------------------------------
    // Cotas
    // ------------------------------------------------------------------

    /// <summary>Cotas como no CAD: cada peca, meias pistas (ou pistas e canteiro), total e largura disponivel.</summary>
    /// <param name="queda">Quanto o lado mais baixo do corte desce (px): as cotas ficam abaixo dele.</param>
    private void Cotar(PerfilVia p, double disponivel, double meioSecao, double chao, double queda, double fundo, int linhas)
    {
        if (p.Pecas.Count == 0)
            return;

        double passo = 18, y = chao + queda + 26;
        if (y + ((linhas - 1) * passo) > fundo - 6)
        {
            passo = 15;
            y = chao + queda + 20;
        }

        double yPecas = y, yPistas = y + passo, yTotal = y + (2 * passo), yDisponivel = y + (3 * passo);
        bool fechado = !p.AbertoEsquerda && !p.AbertoDireita;

        // Do eixo (ou do canteiro/ilha do eixo) ate cada bordo da pista.
        double cE = 0.0, cD = 0.0;
        foreach (PecaPerfil m in p.Pecas)
        {
            if (m.Tipo is not (TipoPeca.Canteiro or TipoPeca.Ilha) || m.De <= 0 || m.Ate >= 0)
                continue;
            cE = m.De;
            cD = -m.Ate;
        }

        double pE = _bordoE, pD = _bordoD;

        // Linhas de chamada: cada uma desce ate a ultima cadeia que usa aquele ponto.
        void Chamada(double x, double y) => Reta(Px(x), chao + Desce(x) + 4, Px(x), y + 4, TintaMedia, 0.6);
        List<double> pistas = new() { -cE, cD };
        if (!p.AbertoEsquerda)
            pistas.Add(-pE);
        if (!p.AbertoDireita)
            pistas.Add(pD);
        foreach (double x in p.Pecas.Select(x => -x.De).Append(p.Direita))
        {
            if (Math.Abs(x + p.Esquerda) > 1e-6 && Math.Abs(x - p.Direita) > 1e-6 && !pistas.Any(v => Math.Abs(v - x) < 1e-6))
                Chamada(x, yPecas);
        }

        foreach (double x in pistas.Distinct())
            Chamada(x, yPistas);
        Chamada(-p.Esquerda, fechado ? yTotal : yPecas);
        Chamada(p.Direita, fechado ? yTotal : yPecas);

        foreach (PecaPerfil peca in p.Pecas)
            Cota(-peca.De, -peca.Ate, yPecas, Tinta);
        if (!p.AbertoEsquerda)
            Cota(-pE, -cE, yPistas, Tinta);
        Cota(-cE, cD, yPistas, Tinta);
        if (!p.AbertoDireita)
            Cota(cD, pD, yPistas, Tinta);

        if (!fechado)
            return;
        double passa = disponivel > 1e-3 ? p.Total - disponivel : 0.0;
        bool naoCabe = passa > 0.005;
        Cota(-p.Esquerda, p.Direita, yTotal, naoCabe ? Falta : Tinta);
        if (disponivel > 1e-3)
        {
            string texto = naoCabe ? $"DISPONÍVEL {N(disponivel)}, FALTA {N(passa)}"
                : -passa > 0.005 ? $"DISPONÍVEL {N(disponivel)}, SOBRA {N(-passa)}" : $"DISPONÍVEL {N(disponivel)}";
            Cota(meioSecao - (disponivel / 2.0), meioSecao + (disponivel / 2.0), yDisponivel, naoCabe ? Falta : Verde, texto);
        }
    }

    private void Cota(double a, double b, double y, CorTela cor, string? texto = null)
    {
        if (b - a < 1e-4)
            return;
        double xa = Px(a), xb = Px(b);
        Reta(xa, y + 0.5, xb, y + 0.5, cor, 0.9);
        foreach (double x in new[] { xa, xb })
            Reta(x - 3, y + 3.5, x + 3, y - 2.5, cor);
        texto ??= N(b - a);
        if (LarguraDe(texto, 9.5) <= xb - xa - 2)
            Escrever(texto, (xa + xb) / 2.0, y - 12, 9.5, cor);
    }
}
