using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using static Civil3D2026Plugin.Modules.Viario.Espera;
using static Civil3D2026Plugin.Modules.Viario.PainelAberto;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WF = System.Windows.Forms;
using WM = System.Windows.Media;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>O que o roteiro pede ao desenho. No ensaio, fora do Civil, quem responde e a rede do proprio painel.</summary>
internal interface IDesenhoDoRoteiro
{
    /// <summary>O painel aberto no lugar dele, com a vista 3D ligada.</summary>
    IEnumerable<Espera> Abrir();

    /// <summary>As vias, os elementos e os raios de esquina, como estao gravados.</summary>
    string Gravado();

    /// <summary>A rede contra os objetos do Civil.</summary>
    void Conferir();

    /// <summary>Um comando digitado, ate acabar.</summary>
    IEnumerable<Espera> Comando(string texto);

    /// <summary>Cancela o comando que tiver ficado aberto.</summary>
    void Cancelar();

    /// <summary>
    /// As vezes que o documento foi travado ou destravado desde a ultima pergunta, e se a conferencia de fundo do plugin
    /// rodou. Cada trava fora de um comando e um passo do Undo, mesmo sem gravar nada.
    /// </summary>
    string Travas();

    /// <summary>Trava e destrava o documento sem gravar nada.</summary>
    void TravaVazia();

    /// <summary>As ultimas linhas da linha de comando: o que o AutoCAD disse do U.</summary>
    string Dito();
}

/// <summary>
/// Arraste com o mouse e o teclado de verdade: na vista 3D do painel, a seta da superelevacao, as pontas da transicao, o
/// alargamento no meio-fio e os valores digitados; em planta, com o Object Snap e o Dynamic Input ligados, C3DVIARIOSUPER,
/// C3DVIARIOPONTO (clicado e digitado), C3DVIARIOCOTAR, um grip e C3DVIARIOEIXO, com o 3D acompanhando. Depois de cada um,
/// o que ficou gravado e os objetos do Civil. NAO faz parte do plugin (ver README da pasta de cima).
/// Num Civil so para isto, na rede do ZZV3UMONTAR com o ZZV3UPREPARAR: ZZARRASTE. Quem mexer no mouse interrompe o roteiro.
/// Relatorio e fotos em %TEMP%\viario-3d-tela; acaba na linha "=== FIM".
/// </summary>
public sealed class Arraste
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>O que estava gravado antes de cada mudanca, para o Undo.</summary>
    private static readonly Stack<string> Historico = new();
    private static readonly ConcurrentQueue<string> Erros = new();
    private static Quadros? _quadros;

    internal static IDesenhoDoRoteiro Desenho { get; set; } = new NoCivil();

    /// <summary>Quando o Panorama do Civil apareceu na tela (nulo = nao apareceu).</summary>
    private static string? _panorama;

    /// <summary>As janelas do Civil que estavam na tela quando o roteiro comecou.</summary>
    private static readonly HashSet<string> NoComeco = new();
    internal static string Pasta { get; set; } = Path.Combine(Path.GetTempPath(), "viario-3d-tela");

    /// <summary>As partes que so usam o painel; servem tambem no ensaio.</summary>
    internal static readonly (string Nome, Func<IEnumerable<Espera>> Passos)[] NoPainel =
    {
        ("ABRIR", () => Desenho.Abrir()),
        ("SETA", SetaDaTaxa),
        ("TRANSICAO", PontaDaTransicao),
        ("ALARGAMENTO", Alargamento),
        ("TAXA DIGITADA", TaxaDigitada),
        ("RAIO DIGITADO", RaioDigitado),
        ("PREVIA DE COMANDO", PreviaDeComando),
        ("U", Desfazer)
    };

    // ------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------

    private static Dictionary<string, string> Nomes => De<Dictionary<string, string>>(P!, "_ownNames")!;
    private static List<AxisInput> Desenhados => De<List<AxisInput>>(P!, "_axes")!;
    private static Dictionary<string, double> Raios => De<EngineSettings>(P!, "_engine")!.CornerRadius;
    private static int Atualizacoes => De<int>(P!, "_refreshCount");
    private static ViarioRelevo Relevo => Vista.Rede!.Relevo;

    private static (CurvaPega Curva, AxisEvent? Novo, PontaSuper? Ponta)? MudaSuper => De<(CurvaPega, AxisEvent?, PontaSuper?)?>(P!, "_mudaSuper");
    private static (PontoPego Pego, AxisEvent? Novo)? MudaPonto => De<(PontoPego, AxisEvent?)?>(P!, "_muda3D");
    private static WC.TextBox? Caixa => De<WC.Canvas>(P!, "_edicao3D")!.Children.OfType<WC.TextBox>().FirstOrDefault();

    private static AxisInput Rua(string nome) => Rede.Axes.First(a => Nomes.TryGetValue(a.Key, out string? n) && n == nome);

    private static CurvaPega Curva(string rua, int i) => ViarioSuper.Listar(Rua(rua), De<RelevoOpcoes>(P!, "_relevoOpcoes")!.Pista)[i];

    /// <summary>A vista 3D ja mostra a ultima previa pedida.</summary>
    private static bool NaPrevia => Pronta && AoVivo is ViarioResult r && ReferenceEquals(Relevo.Rede, r);

    /// <summary>A rede gravada esta no painel e na vista, sem previa nenhuma.</summary>
    private static bool Assentada => Pronta && AoVivo is null && ReferenceEquals(Relevo.Rede, Rede);

    /// <summary>Uma linha por via, com o comprimento e os elementos, e os raios proprios das esquinas.</summary>
    internal static string Gravado(IEnumerable<AxisInput> eixos, IReadOnlyDictionary<string, double> raios, IReadOnlyDictionary<string, string> nomes) =>
        string.Join("\n", eixos.Select(a => $"{(nomes.TryGetValue(a.Key, out string? n) ? n : a.Key)} {a.Path.Length.ToString("0.000", Inv)} m: " +
                                            string.Join(" + ", a.Events.Select(e => e.Serialize()).OrderBy(e => e, StringComparer.Ordinal))).OrderBy(l => l, StringComparer.Ordinal)
            .Concat(raios.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => $"raio {r.Key} {r.Value.ToString("0.###", Inv)}")));

    private static string Com(string eixo, AxisEvent? antes, AxisEvent? novo) => Gravado(ViarioPontos.Trocar(Desenhados, eixo, antes, novo), Raios, Nomes);

    /// <summary>O que ha de diferente entre os dois, linha por linha.</summary>
    private static string Diferenca(string ha, string esperado)
    {
        string[] a = ha.Split('\n'), b = esperado.Split('\n');
        return $"ha [{string.Join(" | ", a.Except(b))}], esperado [{string.Join(" | ", b.Except(a))}]";
    }

    /// <summary>Foto nenhuma interrompe o roteiro.</summary>
    private static void Tirar(string nome)
    {
        try
        {
            PainelAberto.Foto(Pasta, nome);
        }
        catch (System.Exception ex)
        {
            Diz($"      foto {nome}: {ex.Message}");
        }
    }

    /// <summary>Um ponto da curva, a esta fracao do comprimento dela: longe do meio e das pontas, que o Object Snap tambem pega.</summary>
    private static V2 NaCurva(CurvaPega c, double f) => c.Eixo.Path.PointAt(c.Curva.S0 + ((c.Curva.S1 - c.Curva.S0) * f));

    private static void Contar() => _quadros = new Quadros(Vista.Rede);

    /// <summary>O cursor ate um ponto da tela, no ritmo de um mouse.</summary>
    private static IEnumerable<Espera> Levar(SW.Point destino, int passos)
    {
        SW.Point de = Mao.Onde;
        for (int i = 1; i <= passos; i++)
        {
            Mao.Em(new SW.Point(de.X + ((destino.X - de.X) * i / passos), de.Y + ((destino.Y - de.Y) * i / passos)));
            yield return Ms(12);
        }
    }

    private static SW.Point NaTela(SW.Point naVista) => Vista.PointToScreen(naVista);

    private static SW.Point Meio(SW.Rect r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static IEnumerable<Espera> Olhar(Box2 caixa, double z)
    {
        Vista.Camera.Enquadrar(caixa, z - 0.5, z + 1.5, Vista.Aspecto, 1.0);
        Vista.Agendar();
        Chama("Agendar3D", false);
        yield return Ms(150);
        yield return Ate(() => Pronta && !De<bool>(Vista, "_pendente") && !De<bool>(Vista, "_mexendo"), 20000, "A vista 3D fica pronta");
        yield return Ms(150);
    }

    private static IEnumerable<Espera> OlharCurva(CurvaPega c) =>
        Olhar(c.Eixo.Path.Sub(Math.Max(0, c.Curva.S0 - 14), Math.Min(c.Eixo.Path.Length, c.Curva.S1 + 14)).Bounds().Inflate(7), Relevo.Eixo(c.Eixo.Key, c.Curva.Meio));

    /// <summary>O centro de uma alca na tela; nulo se ela nao esta na vista.</summary>
    private static SW.Point? Alca(Func<Alca3D, bool> qual)
    {
        foreach ((SW.Rect area, Alca3D alca) in De<List<(SW.Rect Area, Alca3D Alca)>>(Vista, "_lugares")!)
        {
            if (qual(alca))
                return NaTela(Meio(area));
        }

        return null;
    }

    private static SW.Point? Seta(CurvaPega c) => Alca(a => a.Dado is CurvaPega x && x.Eixo.Key == c.Eixo.Key && Math.Abs(x.Curva.Meio - c.Curva.Meio) < 0.01);

    private static SW.Point? Quadradinho(CurvaPega c, PontaSuper ponta) => c.Super is SuperDaCurva s
        ? Alca(a => a.Haste is null && a.Texto == ViarioSuper.Rotulo(s, ponta) && V2.Dist(a.P, Relevo.Lugar(c.Eixo.Key, c.Curva.Fora, EdgeLevel.Pista, ViarioSuper.EstacaDa(s, ponta))) < 0.05)
        : null;

    private static SW.Point? NoBordo(string eixo, int lado, EdgeLevel nivel, double s) =>
        NaVista(Relevo.Lugar(eixo, lado, nivel, s), Relevo.Linha(eixo, lado, nivel, s)) is SW.Point p ? NaTela(p) : null;

    /// <summary>
    /// Solta (ou confirma) a mudanca e espera a rede gravada: tem de ser o que a previa mostrava. Os objetos do Civil sao
    /// conferidos na hora, sem comando nenhum depois do arraste, e de novo no fim de um comando.
    /// </summary>
    private static IEnumerable<Espera> Gravar(string nome, string esperado, Action soltar, bool conferir = true)
    {
        int vezes = Atualizacoes;
        string antes = Desenho.Gravado();
        System.Diagnostics.Stopwatch r = System.Diagnostics.Stopwatch.StartNew();
        Desenho.Travas();
        soltar();
        yield return Ate(() => Atualizacoes > vezes && Assentada, 60000, nome + ": a rede gravada chega ao painel");
        long ms = r.ElapsedMilliseconds;
        Historico.Push(antes);
        string ha = Desenho.Gravado();
        Passo(nome + ": gravou o que a previa mostrava", ha == esperado && !Status.Contains("Erro", StringComparison.Ordinal),
            $"{ms} ms ate a vista, \"{Status}\"" + (ha == esperado ? "" : ", " + Diferenca(ha, esperado)));
        if (!conferir)
            yield break;
        Diz("      logo depois de soltar, sem comando:");
        Desenho.Conferir();

        // Com o desenho parado, o plugin nao pode travar o documento de novo: sobraria um passo vazio no Undo.
        yield return Ms(1200);
        Diz("      da mudanca ate o desenho parado: " + Desenho.Travas());
        OlharPanorama("depois de " + nome);
        Diz("      no fim de um comando:");
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
        Diz("      no comando: " + Desenho.Travas());
    }

    /// <summary>
    /// O Panorama (Event Viewer) abre sozinho, por cima do desenho, quando o Civil registra um aviso: se apareceu, o
    /// plugin fez o Civil reclamar de alguma coisa. Reprova uma vez so, com a foto da tela.
    /// </summary>
    private static void OlharPanorama(string quando)
    {
        if (_panorama is not null || Janelas.Com("panorama") is not { } janela)
            return;
        _panorama = $"apareceu {quando}: {janela}";
        Passo("O Civil nao abriu o Panorama (Event Viewer) por cima do desenho", false, _panorama);
        FotoDaTela("panorama");
    }

    // ------------------------------------------------------------------
    // Vista 3D
    // ------------------------------------------------------------------

    /// <summary>A seta da segunda curva da RUA S, puxada de "sem superelevacao" ate perto de 4%.</summary>
    private static IEnumerable<Espera> SetaDaTaxa()
    {
        CurvaPega c = Curva("RUA S", 1);
        foreach (Espera e in OlharCurva(c))
            yield return e;
        if (Seta(c) is not SW.Point seta)
        {
            Passo("A curva sem superelevacao tem a seta na vista", false, $"escala {Vista.Escala:0.0} px/m, {Vista.Alcas.Count} alcas | {Estado}");
            Tirar("seta-0");
            yield break;
        }

        foreach (Espera e in Levar(new SW.Point(seta.X - 70, seta.Y + 40), 12).Concat(Levar(seta, 12)))
            yield return e;
        yield return Ate(() => Vista.AlcaSobre?.Dado is CurvaPega, 3000, "A seta acende com o cursor em cima");
        Passo("A seta acende com o cursor em cima", true, Vista.AlcaSobre!.Texto);
        Tirar("seta-1-sobre");

        double k = WM.VisualTreeHelper.GetDpi(Vista).DpiScaleY;
        Mao.Aperta();
        yield return Ms(60);
        Contar();
        foreach (Espera e in Levar(new SW.Point(seta.X + 4, seta.Y - (49 * k)), 45))
            yield return e;
        yield return Ate(() => NaPrevia, 5000, "A vista chega na ultima previa da seta");
        _quadros!.Parar();
        AxisEvent? novo = MudaSuper?.Novo;
        Passo("A seta puxada muda a taxa e o 3D acompanha", Vista.Arrastando && novo is not null && Math.Abs(novo.Taxa - 0.04) < 0.0051 && _quadros.Quantos >= 3,
            $"{ViarioSuper.Porcento(novo?.Taxa ?? 0, false)}, {_quadros}");
        Tirar("seta-2-puxando");
        foreach (Espera e in Gravar("Seta solta", Com(c.Eixo.Key, c.Gravado, novo), Mao.Solta))
            yield return e;
        Tirar("seta-3-gravada");
    }

    /// <summary>Onde a secao comeca a girar: Esc no meio do arraste nao grava; o segundo arraste grava.</summary>
    private static IEnumerable<Espera> PontaDaTransicao()
    {
        CurvaPega c = Curva("RUA S", 1);
        if (c.Super is not SuperDaCurva s)
        {
            Passo("Ha uma curva superelevada para mudar a transicao", false, ViarioSuper.Rotulo(c));
            yield break;
        }

        foreach (Espera e in OlharCurva(c))
            yield return e;
        if (Quadradinho(c, PontaSuper.Inicio) is not SW.Point ponta || NoBordo(c.Eixo.Key, c.Curva.Fora, EdgeLevel.Pista, s.Inicio - 6) is not SW.Point destino)
        {
            Passo("O quadradinho do End normal crown esta na vista", false, $"escala {Vista.Escala:0.0} px/m, alcas: {string.Join(" / ", Vista.Alcas.Select(a => a.Texto))}");
            yield break;
        }

        string antes = Desenho.Gravado();
        foreach (Espera e in Levar(ponta, 15))
            yield return e;
        yield return Ms(80);
        Mao.Aperta();
        yield return Ms(60);
        foreach (Espera e in Levar(destino, 20))
            yield return e;
        yield return Ate(() => MudaSuper is { Ponta: PontaSuper.Inicio }, 3000, "O quadradinho arrastado muda a transicao");
        Mao.Tecla(Mao.Esc);
        yield return Ate(() => !Vista.Arrastando && Assentada, 5000, "Esc no meio do arraste volta a rede gravada");
        foreach (Espera e in Levar(new SW.Point(destino.X - 15, destino.Y - 10), 5))
            yield return e;
        Mao.Solta();
        yield return Ms(300);
        Passo("Esc no meio do arraste nao grava nada", Desenho.Gravado() == antes && MudaSuper is null && AoVivo is null, $"\"{Status}\"");

        foreach (Espera e in Levar(ponta, 15))
            yield return e;
        yield return Ms(700);
        Mao.Aperta();
        yield return Ms(60);
        Contar();
        foreach (Espera e in Levar(destino, 35))
            yield return e;
        yield return Ate(() => NaPrevia && MudaSuper is not null, 5000, "A vista chega na ultima previa da transicao");
        _quadros!.Parar();
        AxisEvent? novo = MudaSuper?.Novo;
        double puxou = (novo?.Entrada?.Fora ?? 0) - s.Entrada.Fora;
        Passo("O quadradinho segue o cursor", Math.Abs(puxou - 6) <= 1.0, $"entrada de {s.Entrada.Fora.ToString("0.##", Inv)} para {(novo?.Entrada?.Fora ?? 0).ToString("0.##", Inv)} m, {_quadros}");
        Tirar("transicao");
        foreach (Espera e in Gravar("Transicao solta", Com(c.Eixo.Key, c.Gravado, novo), Mao.Solta))
            yield return e;
    }

    /// <summary>Botao direito no meio-fio, "Alargar o meio-fio aqui", clique; depois o ponto arrastado mais para fora.</summary>
    /// <summary>O que a vista 3D guardou no pixel da tela: o dono (-1 = nada da via), a profundidade e a cor.</summary>
    private static string NoPixel(SW.Point naTela)
    {
        try
        {
            SW.Point q = Vista.PointFromScreen(naTela);
            object quadro = De<object>(Vista, "_quadro")!;
            int ss = De<int>(quadro, "_ss"), w = De<int>(quadro, "_w");
            int i = ((int)(q.Y * De<double>(Vista, "_ky") * ss) * w) + (int)(q.X * De<double>(Vista, "_kx") * ss);
            return $"no pixel: dono {De<int[]>(quadro, "_dono")![i]}, profundidade {De<float[]>(quadro, "_prof")![i].ToString("0.####", Inv)}, cor {De<int[]>(quadro, "_cor")![i]:X6}";
        }
        catch (System.Exception ex)
        {
            return "no pixel: " + ex.GetType().Name;
        }
    }

    /// <summary>
    /// O que um comando em planta faz com a vista 3D: com a camera noutro lugar, a previa de um alargamento no meio-fio da
    /// AV M tem de aparecer na vista. A caixa do alargamento nao alcanca o eixo da avenida, e e do eixo que sai a elevacao.
    /// </summary>
    private static IEnumerable<Espera> PreviaDeComando()
    {
        foreach (Espera e in OlharCurva(Curva("RUA S", 1)))
            yield return e;
        AxisInput av = Rua("AV M");
        const double s = 28;
        V2 lado = av.Path.TangentAt(s).Left, meioFio = av.Path.PointAt(s) + (lado * Rede.Offsets[(av.Key, 1, EdgeLevel.FaceMF)](s));
        if (ViarioPontos.Pegar(Rede, meioFio, 0.0, 1.5) is not PontoPego pego)
        {
            Passo("O meio-fio da AV M aceita um alargamento", false, $"{meioFio}");
            yield break;
        }

        ViarioResult previa = ViarioEngine.Compute(ViarioPontos.Trocar(Desenhados, pego, ViarioPontos.Mover(pego, pego.Ponto.U, 2.4)), De<EngineSettings>(P!, "_engine")!);
        ViarioPanel.AoVivo(previa);
        yield return Ate(() => NaPrevia, 8000, "A previa do comando chega na vista 3D");
        yield return Ms(300);
        Navegacao3D camera = Vista.Camera;
        double z = Relevo.Eixo(av.Key, s);
        SW.Point? q = NaVista(meioFio + (lado * 1.2), z);
        bool dentro = q is SW.Point p && p.X > 0 && p.X < Vista.ActualWidth && p.Y > 0 && p.Y < Vista.ActualHeight;
        Passo("A previa de um comando em planta aparece na vista 3D", dentro && Math.Abs(camera.Elevacao - z) < 5,
            $"alargamento em {(q is SW.Point v ? $"{v.X:0},{v.Y:0}" : "fora")} de {Vista.ActualWidth:0}x{Vista.ActualHeight:0}, camera na elevacao {camera.Elevacao.ToString("0.00", Inv)}, via na {z.ToString("0.00", Inv)}" +
            (q is SW.Point t && dentro ? ", " + NoPixel(NaTela(t)) : ""));
        Tirar("previa-de-comando");
        ViarioPanel.FimAoVivo(true);
        yield return Ate(() => Assentada, 8000, "Sem o comando, a vista volta para a rede gravada");
    }

    private static IEnumerable<Espera> Alargamento()
    {
        const string item = "Alargar o meio-fio aqui";
        const double s = 45;
        AxisInput rua = Rua("RUA S");
        foreach (Espera e in Olhar(Box2.Empty.Add(rua.Path.PointAt(s)).Inflate(17), Relevo.Eixo(rua.Key, s)))
            yield return e;

        // Do meio-fio de agora para fora, no nivel do topo dele, que e onde o ponto anda.
        double recuo = Rede.Offsets[(rua.Key, 1, EdgeLevel.FaceMF)](s), z = Relevo.Linha(rua.Key, 1, EdgeLevel.FaceMF, s) + Relevo.AlturaMeioFio(rua.Key, 1);
        SW.Point? Fora(double estaca, double metros) => NaVista(rua.Path.PointAt(estaca) + (rua.Path.TangentAt(estaca).Left * (recuo + metros)), z) is SW.Point p ? NaTela(p) : null;
        if (Fora(s, 0) is not SW.Point meioFio || Fora(s, 2.5) is not SW.Point fora)
        {
            Passo("O meio-fio esta na vista", false, Estado);
            yield break;
        }

        foreach (Espera e in Levar(meioFio, 15))
            yield return e;
        yield return Ms(120);

        // O alvo e a quina de cima do meio-fio: conforme a vista, o pixel cai no topo ou na face em pe, e os dois respondem.
        V2 quina = rua.Path.PointAt(s) + (rua.Path.TangentAt(s).Left * recuo);
        double longe = De<V2?>(P!, "_sob3D") is V2 sob ? V2.Dist(sob, quina) : double.NaN;
        Passo("Com o cursor no meio-fio a vista diz onde ele esta", longe < Math.Max(0.3, 4.0 / Vista.Escala),
            $"a {longe.ToString("0.00", Inv)} m da quina, \"{De<WC.TextBlock>(P!, "_coords")!.Text}\", {NoPixel(meioFio)}");
        Mao.ClicaDireito();
        yield return Ate(() => Itens().Any(m => m.ActualHeight > 0), 3000);
        yield return Ms(150);
        Diz("      menu: " + string.Join(" / ", Itens().Select(m => m.Header)));
        if (Itens().FirstOrDefault(m => m.Header as string == item) is not WC.MenuItem alargar)
        {
            Passo($"O botao direito no meio-fio oferece \"{item}\"", false,
                $"sob o cursor {De<V2?>(P!, "_sob3D")}, meio-fio em {quina}, previa {AoVivo is not null}, alca {Vista.AlcaSobre?.Texto}, escala {Vista.Escala:0.0} px/m, {NoPixel(meioFio)} | {Estado}");
            Tirar("alargamento-0-menu");
            yield break;
        }

        foreach (Espera e in Levar(alargar.PointToScreen(new SW.Point(alargar.ActualWidth / 2, alargar.ActualHeight / 2)), 8))
            yield return e;
        yield return Ms(80);
        Mao.Clica();
        yield return Ate(() => Vista.Arrastando, 3000, "O ponto novo segue o cursor");
        Contar();
        foreach (Espera e in Levar(fora, 35))
            yield return e;
        yield return Ate(() => NaPrevia && MudaPonto?.Novo is not null, 5000, "A vista chega na ultima previa do alargamento");
        _quadros!.Parar();
        AxisEvent? novo = MudaPonto?.Novo;
        double largura = novo?.Pontos.Max(p => p.Largura) ?? 0;
        Passo("O alargamento novo segue o cursor", Math.Abs(largura - 2.5) < 0.16, $"{largura.ToString("0.00", Inv)} m, {_quadros}");
        Tirar("alargamento-1-novo");
        foreach (Espera e in Gravar("Alargamento clicado", Com(rua.Key, null, novo), Mao.Clica))
            yield return e;

        // O ponto que ja existe, 1,5 m mais para fora.
        if (Rede.Contornos.FirstOrDefault(x => x.AxisKey == rua.Key) is not ContornoInfo c)
        {
            Passo("O alargamento esta na rede", false, $"{Rede.Contornos.Count} contornos");
            yield break;
        }

        int i = Enumerable.Range(0, c.Pontos.Count).MaxBy(n => c.Pontos[n].Largura);
        if (Alca(a => a.Dado is (ContornoInfo x, int n) && x.AxisKey == c.AxisKey && n == i) is not SW.Point quadrado || Fora(c.Pontos[i].S, c.Pontos[i].Largura + 1.5) is not SW.Point maisFora)
        {
            Passo("O quadradinho do ponto esta na vista", false, $"alcas: {string.Join(" / ", Vista.Alcas.Select(a => a.Texto))}");
            yield break;
        }

        foreach (Espera e in Levar(quadrado, 15))
            yield return e;
        yield return Ms(700);
        Mao.Aperta();
        yield return Ms(60);
        Contar();
        foreach (Espera e in Levar(maisFora, 30))
            yield return e;
        yield return Ate(() => NaPrevia && MudaPonto is not null, 5000, "A vista chega na ultima previa do ponto");
        _quadros!.Parar();
        novo = MudaPonto?.Novo;
        Passo("O ponto segue o cursor", novo is not null && Math.Abs(novo.Pontos[i].Largura - c.Pontos[i].Largura - 1.5) < 0.16,
            $"de {c.Pontos[i].Largura.ToString("0.00", Inv)} para {(novo?.Pontos[i].Largura ?? 0).ToString("0.00", Inv)} m, {_quadros}");
        Tirar("alargamento-2-ponto");
        foreach (Espera e in Gravar("Ponto solto", Com(rua.Key, c.Evento, novo), Mao.Solta))
            yield return e;
    }

    /// <summary>Clique na seta da primeira curva: a taxa digitada com o teclado.</summary>
    private static IEnumerable<Espera> TaxaDigitada()
    {
        CurvaPega c = Curva("RUA S", 0);
        foreach (Espera e in OlharCurva(c))
            yield return e;
        if (Seta(c) is not SW.Point seta)
        {
            Passo("A seta da primeira curva esta na vista", false, Estado);
            yield break;
        }

        foreach (Espera e in Levar(seta, 15).Append(Ms(700)))
            yield return e;
        Mao.Clica();
        foreach (Espera e in Digitar("5", "Taxa"))
            yield return e;
        AxisEvent? novo = MudaSuper?.Novo;
        Passo("A taxa digitada aparece no 3D antes do Enter", novo is not null && Math.Abs(novo.Taxa - 0.05) < 1e-6, ViarioSuper.Porcento(novo?.Taxa ?? 0, false));
        Tirar("taxa-digitada");
        foreach (Espera e in Gravar("Enter na taxa", Com(c.Eixo.Key, c.Gravado, novo), () => Mao.Tecla(Mao.Enter)))
            yield return e;
    }

    /// <summary>Clique no rotulo do raio, na intersecao da RUA R com a RUA S: 9 e Enter.</summary>
    private static IEnumerable<Espera> RaioDigitado()
    {
        AxisInput r = Rua("RUA R"), s = Rua("RUA S");
        NodeInfo no = Rede.Nodes.First(n => n.AxisKeys.Contains(r.Key) && n.AxisKeys.Contains(s.Key));
        foreach (Espera e in Olhar(Box2.Empty.Add(no.Point).Inflate(15), Relevo.Eixo(r.Key, r.Path.Project(no.Point).S)))
            yield return e;
        List<(SW.Rect Area, Rotulo3D Rotulo)> raios = De<List<(SW.Rect Area, Rotulo3D Rotulo)>>(Vista, "_raios")!;
        if (raios.Count == 0)
        {
            Passo("O raio da esquina esta escrito na vista", false, $"itens: {string.Join(",", De<HashSet<string>>(P!, "_3dItens")!)} | {Estado}");
            yield break;
        }

        (SW.Rect area, Rotulo3D rotulo) = raios[0];
        foreach (Espera e in Levar(NaTela(Meio(area)), 15).Append(Ms(700)))
            yield return e;
        Mao.Clica();
        foreach (Espera e in Digitar("9", "Raio"))
            yield return e;
        CornerInfo? previa = AoVivo?.Corners.FirstOrDefault(x => x.Key == rotulo.Chave && Math.Abs(x.Radius - 9) < 0.01);
        Passo("O raio digitado aparece no 3D antes do Enter", previa is not null, $"esquina {rotulo.Chave}, era {rotulo.Texto}");
        Tirar("raio-digitado");
        Dictionary<string, double> com = new(Raios) { [rotulo.Chave] = 9 };
        foreach (Espera e in Gravar("Enter no raio", Gravado(Desenhados, com, Nomes), () => Mao.Tecla(Mao.Enter)))
            yield return e;
    }

    /// <summary>A caixa aberta por um clique na vista recebe o que se digita.</summary>
    private static IEnumerable<Espera> Digitar(string texto, string nome)
    {
        yield return Ate(() => Caixa is not null, 3000, nome + ": o clique abre a caixa");
        yield return Ms(200);
        string era = Caixa?.Text ?? "";
        bool foco = Caixa?.IsKeyboardFocused == true;
        if (foco)
            Mao.Escreve(texto);
        yield return Ate(() => Caixa?.Text == texto, 2500);
        Passo(nome + ": a caixa recebe o teclado", Caixa?.Text == texto, $"era \"{era}\", ficou \"{Caixa?.Text}\", com foco: {foco}");
        if (Caixa?.Text != texto)
        {
            // O que foi digitado pode ter ido para a linha de comando: sai de la antes do proximo comando.
            Enviar("\x03\x03");
            throw new InvalidOperationException("sem o texto na caixa, o Enter iria para a linha de comando");
        }
        yield return Ate(() => NaPrevia, 5000, nome + ": a previa do que foi digitado");
    }

    /// <summary>Um U, ate a vista voltar.</summary>
    private static IEnumerable<Espera> UmU(string nome)
    {
        foreach (Espera e in Desenho.Comando("_.U"))
            yield return e;
        yield return Ate(() => Assentada, 30000, nome + ": a vista volta");
        yield return Ms(250);
    }

    /// <summary>Um U para cada mudanca feita na vista, ate a rede do comeco.</summary>
    private static IEnumerable<Espera> Desfazer()
    {
        Desenho.Travas();
        for (int n = 1; Historico.Count > 0; n++)
        {
            string antes = Historico.Pop(), estava = Desenho.Gravado(), ha = estava;

            // Um U que nao desfaz nada gastou um passo vazio: segue ate desfazer alguma coisa, para o resto nao sair do lugar.
            int dados = 0;
            List<string> ditos = new();
            while (ha == estava && dados < 3)
            {
                dados++;
                foreach (Espera e in UmU($"U {n}"))
                    yield return e;
                ditos.Add(Desenho.Dito());
                ha = Desenho.Gravado();
            }

            Passo($"U {n}: desfez uma mudanca, e so ela", ha == antes && dados == 1,
                (dados == 1 ? "" : $"foram precisos {dados} U (os primeiros nao desfizeram nada); ") + (ha == antes ? $"\"{Status}\"" : Diferenca(ha, antes)) + "; " + Desenho.Travas());
            if (ditos.Any(d => d.Length > 0))
                Diz("      a linha de comando em cada U: " + string.Join(" // ", ditos));
        }

        Desenho.Conferir();
        foreach (Espera e in PassosDoUndo())
            yield return e;
    }

    /// <summary>
    /// O que conta como um passo do Undo. Um raio de esquina mudado pelo painel e o U logo depois, com o desenho parado e sem
    /// comando nenhum no meio: tem de desfazer. Depois o mesmo com uma trava vazia do documento antes do U, que e o que um
    /// servico de fundo deixaria ao travar sem ter o que gravar: so mede como o AutoCAD conta.
    /// </summary>
    private static IEnumerable<Espera> PassosDoUndo()
    {
        if (Desenho is not NoCivil)
            yield break;
        string esquina = Rede.Corners.First(c => c.Arc is not null).Key;
        foreach (bool vazia in new[] { false, true })
        {
            CornerInfo c = Rede.Corners.First(x => x.Key == esquina);
            string antes = Desenho.Gravado();
            int vezes = Atualizacoes;
            Desenho.Travas();
            Chama("SetCornerRadius", c, (double?)(c.Radius + (vazia ? 1.0 : 0.5)));
            yield return Ate(() => Atualizacoes > vezes && Assentada, 60000, "Raio pelo painel: a rede gravada chega ao painel");
            string mudado = Desenho.Gravado();
            yield return Ms(1500);
            string travas = Desenho.Travas();
            if (vazia)
                Desenho.TravaVazia();
            foreach (Espera e in UmU("U logo depois"))
                yield return e;
            string ha = Desenho.Gravado(), dito = Desenho.Dito();
            string deu = ha == antes ? "desfez a mudanca" : ha == mudado ? "nao desfez nada" : "deu outra coisa: " + Diferenca(ha, antes);
            if (vazia)
                Diz($"      com uma trava vazia do documento antes do U, o U {deu} ({(ha == mudado ? "a trava vazia e um passo do Undo" : "a trava vazia nao conta")}); {travas}; a linha de comando: {dito}");
            else
                Passo("U logo depois de uma mudanca no painel, sem comando no meio: desfez", mudado != antes && ha == antes, $"{deu}; {travas}; a linha de comando: {dito}");

            // De volta ao comeco, para o que vem depois.
            for (int i = 0; i < 2 && Desenho.Gravado() != antes; i++)
            {
                foreach (Espera e in UmU("U de volta"))
                    yield return e;
            }

            Diz("      depois do U: " + Desenho.Travas());
        }
    }

    // ------------------------------------------------------------------
    // Planta
    // ------------------------------------------------------------------

    private static readonly (string Nome, Func<IEnumerable<Espera>> Passos)[] EmPlanta =
    {
        ("PLANTA: OSNAP", ObjectSnap),
        ("PLANTA: SUPER", SuperEmPlanta),
        ("PLANTA: PONTO", PontoEmPlanta),
        ("PLANTA: PONTO DIGITADO", PontoDigitado),
        ("PLANTA: COTA", CotaEmPlanta),
        ("PLANTA: GRIP", GripEmPlanta),
        ("PLANTA: EIXO", EixoEmPlanta),
        ("NO FIM", NoFim)
    };

    private static bool Ocupado => Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE"), Inv) != 0 || Doc.CommandInProgress is { Length: > 0 };

    private static bool Rodando(string comando) => Doc.CommandInProgress?.Contains(comando, StringComparison.OrdinalIgnoreCase) == true;

    private static void Enviar(string texto) => Doc.SendStringToExecute(texto, true, false, false);

    /// <summary>So com o comando ainda aberto: na linha de comando vazia, Enter repetiria o ultimo.</summary>
    private static void EnterNoComando()
    {
        if (Ocupado)
            Mao.Tecla(Mao.Enter);
    }

    /// <summary>Espera o comando acabar e a rede nova chegar ao painel.</summary>
    private static IEnumerable<Espera> Acabou(string comando)
    {
        yield return Ate(() => !Ocupado, 60000, comando + " termina");
        yield return Ms(300);
        yield return Ate(() => Assentada, 30000, comando + ": a rede gravada chega ao painel");
        yield return Ms(200);
    }

    private static V2? _clicado;

    private static V2? Lido(PromptPointResult r) => r.Status == PromptStatus.OK ? new V2(r.Value.X, r.Value.Y) : null;

    /// <summary>O ponto que o GetPoint comum devolve, para o roteiro medir o que o Object Snap faz com o clique.</summary>
    [CommandMethod("ZZARRASTEPONTO", CommandFlags.NoUndoMarker)]
    public void PontoComum() => _clicado = Lido(Doc.Editor.GetPoint("\nPonto: "));

    /// <summary>O mesmo, pelo clique que so escolhe.</summary>
    [CommandMethod("ZZARRASTEESCOLHA", CommandFlags.NoUndoMarker)]
    public void PontoEscolhido() => _clicado = Lido(SemOsnap.GetPoint(Doc.Editor, "\nPonto: "));

    /// <summary>Clique em cima de uma curva com o Object Snap ligado: o GetPoint comum e o clique que so escolhe.</summary>
    private static IEnumerable<Espera> ObjectSnap()
    {
        CurvaPega c = Curva("RUA S", 1);
        double s = c.Curva.S0 + ((c.Curva.S1 - c.Curva.S0) * 0.3);
        V2 alvo = c.Eixo.Path.PointAt(s), ao_lado = alvo + (c.Eixo.Path.TangentAt(s).Left * 6.0);
        foreach (Espera e in Planta.Enquadrar(c.Eixo.Path.PointAt(c.Curva.Meio), 60))
            yield return e;
        List<double> longe = new();
        foreach (string comando in new[] { "ZZARRASTEPONTO", "ZZARRASTEESCOLHA" })
        {
            _clicado = null;
            Enviar(comando + " ");
            yield return Ate(() => Rodando(comando), 15000, comando + " comeca");
            yield return Ms(400);
            foreach (Espera e in Planta.Ir(ao_lado, 12).Concat(Planta.Ir(alvo, 12)))
                yield return e;
            yield return Ms(800);
            if (longe.Count == 0)
                FotoDaTela("planta-osnap");
            Planta.Clicar();
            yield return Ate(() => !Ocupado, 10000, comando + " termina");
            yield return Ms(200);
            longe.Add(_clicado is V2 p ? V2.Dist(p, alvo) : double.NaN);
        }

        Diz($"      PREMISSA da 2.229.1: com o Object Snap ligado, o GetPoint comum devolveu um ponto a {longe[0].ToString("0.00", Inv)} m do cursor " +
            $"(o centro do arco fica a {c.Curva.Raio.ToString("0.00", Inv)} m)");
        Passo("Com o Object Snap ligado, o clique que so escolhe devolve o ponto do cursor", longe[1] < 3 * Planta.Pixel, $"a {longe[1].ToString("0.000", Inv)} m, pixel de {Planta.Pixel.ToString("0.000", Inv)} m");
    }

    /// <summary>C3DVIARIOSUPER: clique na primeira curva da AV M, fora do meio dela, 4 e Enter; Enter termina.</summary>
    private static IEnumerable<Espera> SuperEmPlanta()
    {
        CurvaPega c = Curva("AV M", 0);
        V2 meio = c.Eixo.Path.PointAt(c.Curva.Meio);
        foreach (Espera e in Planta.Enquadrar(meio, 110))
            yield return e;
        string esperado = Com(c.Eixo.Key, c.Gravado, ViarioSuper.ComTaxa(c, 0.04));
        Enviar("C3DVIARIOSUPER ");
        yield return Ate(() => Rodando("C3DVIARIOSUPER"), 15000, "C3DVIARIOSUPER comeca");
        yield return Ms(500);
        foreach (Espera e in Planta.Ir(NaCurva(c, 0.3), 25))
            yield return e;
        yield return Ms(600);
        FotoDaTela("planta-super-1");
        RotuloNaTela("C3DVIARIOSUPER");
        Planta.Clicar();
        yield return Ate(() => AoVivo is not null, 5000, "O clique na curva abre a previa no 3D");
        Mao.Escreve("4");
        Mao.Tecla(Mao.Enter);
        yield return Ms(2500);
        FotoDaTela("planta-super-2");
        EnterNoComando();
        foreach (Espera e in Acabou("C3DVIARIOSUPER"))
            yield return e;
        string ha = Desenho.Gravado();
        Passo("C3DVIARIOSUPER com o mouse: 4% na curva clicada", ha == esperado, ha == esperado ? $"\"{Status}\"" : Diferenca(ha, esperado));
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
    }

    /// <summary>C3DVIARIOPONTO: clique no meio-fio da AV M e outro 2,4 m para fora; Enter termina.</summary>
    private static IEnumerable<Espera> PontoEmPlanta()
    {
        AxisInput av = Rua("AV M");
        const double s = 28;
        V2 Bordo(double alem) => av.Path.PointAt(s) + (av.Path.TangentAt(s).Left * (Rede.Offsets[(av.Key, 1, EdgeLevel.FaceMF)](s) + alem));
        V2 meioFio = Bordo(0), fora = Bordo(2.4);
        foreach (Espera e in Planta.Enquadrar(meioFio, 45))
            yield return e;
        Enviar("C3DVIARIOPONTO ");
        yield return Ate(() => Rodando("C3DVIARIOPONTO"), 15000, "C3DVIARIOPONTO comeca");
        yield return Ms(500);
        foreach (Espera e in Planta.Ir(meioFio, 20))
            yield return e;
        yield return Ms(200);
        Planta.Clicar();
        yield return Ms(400);
        Contar();
        foreach (Espera e in Planta.Ir(fora, 30))
            yield return e;
        yield return Ate(() => NaPrevia && AoVivo!.Contornos.Any(x => x.AxisKey == av.Key), 6000, "O 3D mostra o alargamento antes do segundo clique");
        _quadros!.Parar();
        AxisEvent previa = AoVivo!.Contornos.First(x => x.AxisKey == av.Key).Evento;
        double largura = previa.Pontos.Max(p => p.Largura);
        Passo("O alargamento em planta segue o cursor, com o 3D junto", Math.Abs(largura - 2.4) < 0.2 + Planta.Alcance, $"{largura.ToString("0.00", Inv)} m, {_quadros}");
        FotoDaTela("planta-ponto");
        RotuloNaTela("C3DVIARIOPONTO");
        MarcaNaTela(AoVivo!.Contornos.First(x => x.AxisKey == av.Key).Pontos[0].P);
        string esperado = Com(av.Key, null, previa);
        Planta.Clicar();
        yield return Ms(3000);
        EnterNoComando();
        foreach (Espera e in Acabou("C3DVIARIOPONTO"))
            yield return e;
        string ha = Desenho.Gravado();
        Passo("C3DVIARIOPONTO com o mouse: gravou o que a previa mostrava", ha == esperado, ha == esperado ? $"\"{Status}\"" : Diferenca(ha, esperado));
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
    }

    /// <summary>C3DVIARIOPONTO do outro lado da AV M: clique no meio-fio, 3 e Enter, com o Dynamic Input ligado.</summary>
    private static IEnumerable<Espera> PontoDigitado()
    {
        AxisInput av = Rua("AV M");
        const double s = 28;
        V2 Bordo(double alem) => av.Path.PointAt(s) + (av.Path.TangentAt(s).Left * (Rede.Offsets[(av.Key, -1, EdgeLevel.FaceMF)](s) - alem));
        V2 meioFio = Bordo(0), fora = Bordo(1.2);
        string antes = Desenho.Gravado();
        foreach (Espera e in Planta.Enquadrar(meioFio, 45))
            yield return e;
        Enviar("C3DVIARIOPONTO ");
        yield return Ate(() => Rodando("C3DVIARIOPONTO"), 15000, "C3DVIARIOPONTO comeca");
        yield return Ms(500);
        foreach (Espera e in Planta.Ir(meioFio, 20))
            yield return e;
        yield return Ms(200);
        Planta.Clicar();
        yield return Ms(400);
        foreach (Espera e in Planta.Ir(fora, 12))
            yield return e;
        yield return Ms(400);
        Mao.Escreve("3");
        yield return Ms(300);
        FotoDaTela("planta-ponto-digitado");
        RotuloNaTela("C3DVIARIOPONTO com a medida sendo digitada");
        Mao.Tecla(Mao.Enter);
        yield return Ms(3000);
        EnterNoComando();
        foreach (Espera e in Acabou("C3DVIARIOPONTO"))
            yield return e;
        AxisEvent? novo = Rua("AV M").Events.FirstOrDefault(x => x.Kind == AxisEventKind.Pontos && x.Side == -1);
        double largura = novo?.Pontos.Max(p => p.Largura) ?? 0;
        Passo("C3DVIARIOPONTO com a largura digitada: 3 m", Math.Abs(largura - 3) < 0.001, $"{largura.ToString("0.000", Inv)} m, \"{Status}\"");
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;

        // Um U so desfaz o comando inteiro, com os objetos do Civil junto.
        Desenho.Travas();
        foreach (Espera e in UmU("U depois do comando"))
            yield return e;
        string voltou = Desenho.Gravado();
        Passo("Um U desfaz o C3DVIARIOPONTO inteiro", voltou == antes, (voltou == antes ? $"\"{Status}\"" : Diferenca(voltou, antes)) + "; " + Desenho.Travas() + "; a linha de comando: " + Desenho.Dito());
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
    }

    /// <summary>C3DVIARIOCOTAR no meio de uma curva: com o Center ligado, o clique nao pode ir parar no centro do arco.</summary>
    private static IEnumerable<Espera> CotaEmPlanta()
    {
        CurvaPega c = Curva("RUA S", 1);
        double alvo = c.Curva.S0 + ((c.Curva.S1 - c.Curva.S0) * 0.3);
        foreach (Espera e in Planta.Enquadrar(c.Eixo.Path.PointAt(c.Curva.Meio), 60))
            yield return e;
        Enviar("C3DVIARIOCOTAR ");
        yield return Ate(() => Rodando("C3DVIARIOCOTAR"), 15000, "C3DVIARIOCOTAR comeca");
        yield return Ms(500);
        foreach (Espera e in Planta.Ir(c.Eixo.Path.PointAt(alvo), 20))
            yield return e;
        yield return Ms(600);
        FotoDaTela("planta-cota");
        Planta.Clicar();
        yield return Ms(1000);
        EnterNoComando();
        foreach (Espera e in Acabou("C3DVIARIOCOTAR"))
            yield return e;
        List<double> estacas = Cotas(c.Eixo.Key);
        Passo("C3DVIARIOCOTAR numa curva: as cotas ficam onde foi o clique", estacas.Count >= 5 && estacas.All(s => Math.Abs(s - alvo) < 0.5),
            $"{estacas.Count} cotas, estaca {(estacas.Count == 0 ? "nenhuma" : estacas[0].ToString("0.00", Inv))}, clique na {alvo.ToString("0.00", Inv)}");
    }

    /// <summary>A estaca de cada cota da via.</summary>
    private static List<double> Cotas(string eixo)
    {
        using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartOpenCloseTransaction();
        AcadDb.BlockTable blocos = (AcadDb.BlockTable)tr.GetObject(Doc.Database.BlockTableId, AcadDb.OpenMode.ForRead);
        AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(blocos[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        return ms.Cast<AcadDb.ObjectId>().Select(id => tr.GetObject(id, AcadDb.OpenMode.ForRead)).OfType<AcadDb.Dimension>().Select(ViarioStore.ReadValues)
            .Where(v => v is { Count: > 2 } && v[0] == ViarioDimensions.TagDim && v[1] == eixo).Select(v => double.Parse(v![2], Inv)).ToList();
    }

    /// <summary>A ponta livre da RUA R puxada 12 m pelo grip.</summary>
    private static IEnumerable<Espera> GripEmPlanta()
    {
        AxisInput r = Rua("RUA R");
        V2 ponta = r.Path.Segs[0].A, rumo = r.Path.TangentAt(0), destino = ponta - (rumo * 12);
        double antes = r.Path.Length;
        foreach (Espera e in Planta.Enquadrar(ponta + (rumo * 12), 75))
            yield return e;
        AcadDb.ObjectId id = Doc.Database.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(r.Key, 16)), 0);
        using (Doc.LockDocument())
        {
            Doc.Editor.SetImpliedSelection(new[] { id });
            Doc.Editor.UpdateScreen();
        }

        yield return Ms(700);
        foreach (Espera e in Planta.Ir(ponta, 20))
            yield return e;
        yield return Ms(120);
        Planta.Clicar();
        yield return Ate(() => Ocupado, 4000, "O clique no grip comeca o arraste");
        Diz("      comando do grip: " + Doc.CommandInProgress);
        Contar();
        foreach (Espera e in Planta.Ir(destino, 35))
            yield return e;
        yield return Ate(() => NaPrevia, 6000, "O 3D mostra a via esticada antes de soltar");
        _quadros!.Parar();
        double naPrevia = AoVivo!.Axes.FirstOrDefault(a => a.Key == r.Key)?.Path.Length ?? 0;
        Passo("O 3D acompanha o grip", Math.Abs(naPrevia - antes - 12) < 0.3 + Planta.Alcance, $"de {antes.ToString("0.00", Inv)} para {naPrevia.ToString("0.00", Inv)} m, {_quadros}");
        FotoDaTela("planta-grip");
        Planta.Clicar();

        // Parado em cima do grip, o cursor abre o menu dele (Stretch Vertex, Add Vertex...), e com o menu aberto o AutoCAD
        // nao comeca o comando seguinte: sai de cima logo, como quem esta desenhando.
        foreach (Espera e in Planta.Ir(destino + (rumo * 6) + (rumo.Left * 5), 5))
            yield return e;
        yield return Ms(300);
        foreach (Espera e in Acabou("O grip"))
            yield return e;
        double agora = Rua("RUA R").Path.Length;
        Passo("Grip solto: a via ficou como na previa", Math.Abs(agora - naPrevia) < 0.01, $"{agora.ToString("0.000", Inv)} m, previa {naPrevia.ToString("0.000", Inv)} m");

        // Esc Esc tira a selecao e os grips.
        Desenho.Cancelar();
        yield return Ms(500);
        if (Mao.FecharMenu())
            Diz("      o menu do grip abriu mesmo assim: fechado");
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
    }

    /// <summary>C3DVIARIOEIXO: uma via nova que encosta na RUA S; o cruzamento tem de nascer no 3D antes do clique.</summary>
    private static IEnumerable<Espera> EixoEmPlanta()
    {
        AxisInput s = Rua("RUA S");
        V2 chega = s.Path.PointAt(40), sai = chega - (s.Path.TangentAt(40).Left * 45);
        int eixos = Desenhados.Count, nos = Rede.Nodes.Count;
        foreach (Espera e in Planta.Enquadrar(sai + ((chega - sai) * 0.5), 70))
            yield return e;
        Enviar("C3DVIARIOEIXO ");
        yield return Ate(() => Rodando("C3DVIARIOEIXO"), 15000, "C3DVIARIOEIXO comeca");
        yield return Ms(500);
        foreach (Espera e in Planta.Ir(sai, 20))
            yield return e;
        yield return Ms(150);
        Planta.Clicar();
        yield return Ms(500);
        Contar();
        foreach (Espera e in Planta.Ir(chega, 60))
            yield return e;
        yield return Ate(() => NaPrevia && AoVivo!.Nodes.Count > nos, 6000, "O cruzamento nasce no 3D antes do clique");
        _quadros!.Parar();
        Passo("O cruzamento nasce no 3D com a via encostando", true, $"{nos} -> {AoVivo!.Nodes.Count} nos, {_quadros}");
        FotoDaTela("planta-eixo");
        Tirar("planta-eixo-painel");
        Planta.Clicar();
        yield return Ms(500);
        EnterNoComando();
        yield return Ms(4000);
        EnterNoComando();
        foreach (Espera e in Acabou("C3DVIARIOEIXO"))
            yield return e;
        AxisInput? nova = Rede.Axes.FirstOrDefault(a => V2.Dist(a.Path.Segs[0].A, sai) < 0.3 + Planta.Alcance);
        double folga = nova is null ? double.NaN : Rua("RUA S").Path.Project(nova.Path.End).Dist;
        Passo("C3DVIARIOEIXO com o mouse: a via e a intersecao ficaram", Desenhados.Count == eixos + 1 && Rede.Nodes.Count == nos + 1 && folga < 0.02,
            $"{Desenhados.Count} eixos, {Rede.Nodes.Count} nos, ponta a {T(folga)} m da RUA S, \"{Status}\"");
    }

    private static IEnumerable<Espera> NoFim() => Desenho.Comando("ZZARRASTEFIM");

    /// <summary>Alinhamento e perfil tambem para a via nova, e tudo contra tudo pela ultima vez.</summary>
    [CommandMethod("ZZARRASTEFIM")]
    public void Fim()
    {
        Parte("No fim", () =>
        {
            Diz("      " + ViarioCivil.Sync(Doc, create: true, religar: true));
            TesteSuper.Conferir();
            foreach ((string nome, int valor) in Ambiente)
                Passo(nome + " como estava", Convert.ToInt32(AcApp.GetSystemVariable(nome), Inv) == valor, $"{AcApp.GetSystemVariable(nome)}");
        });
        Teste3D.Gravar("ARRASTE FIM");
    }

    /// <summary>A parte da area de desenho sem o painel, paleta nem linha de comando por cima.</summary>
    private static class Planta
    {
        /// <summary>Lado do quadriculado em que se ve qual janela esta por cima (pixels).</summary>
        private const int Malha = 20;

        private static V2? _lido;
        private static double _x0, _kx = 1, _y0, _ky;
        private static IntPtr _janela;
        private static SW.Rect _livre;

        /// <summary>Um pixel da tela, no desenho (m).</summary>
        internal static double Pixel => 1 / Math.Abs(_kx);

        /// <summary>Ate onde o Object Snap puxa o cursor, no desenho (m).</summary>
        internal static double Alcance => 14 * Pixel;

        internal static SW.Rect Livre => _livre;

        /// <summary>Se outra janela esta por cima deste ponto da area de desenho; nulo se nao, senao a classe dela.</summary>
        internal static string? PorCima(SW.Point naTela) => Mao.Debaixo(naTela) is IntPtr h && h != _janela ? Mao.Classe(h) : null;

        private static void Ouvir(object sender, PointMonitorEventArgs e) => _lido = new V2(e.Context.RawPoint.X, e.Context.RawPoint.Y);

        private static SW.Point Em(V2 p) => new(_x0 + (_kx * p.X), _y0 + (_ky * p.Y));

        /// <summary>Onde um ponto do desenho aparece na tela (pixels).</summary>
        internal static SW.Point NaTela(V2 p) => Em(p);

        internal static IEnumerable<Espera> Ir(V2 p, int passos) => _livre.Contains(Em(p))
            ? Levar(Em(p), passos)
            : throw new InvalidOperationException($"o ponto {p} cairia em {Em(p)}, fora da area livre {_livre}");

        /// <summary>Clica, se quem esta debaixo do cursor e mesmo a area de desenho.</summary>
        internal static void Clicar()
        {
            IntPtr debaixo = Mao.Debaixo(Mao.Onde);
            if (debaixo != _janela)
                throw new InvalidOperationException("outra janela por cima da area de desenho: " + Mao.Classe(debaixo));
            Mao.Clica();
        }

        /// <summary>O maior espaco livre, olhando qual janela esta debaixo de cada ponto da tela.</summary>
        internal static void Procurar()
        {
            SW.Rect d = Mao.Janela(Doc.Window.Handle);
            IntPtr painel = P is null ? IntPtr.Zero : JanelaDoPainel;
            int nx = (int)(d.Width / Malha), ny = (int)(d.Height / Malha);
            IntPtr[,] quem = new IntPtr[nx, ny];
            Dictionary<IntPtr, int> vezes = new();
            for (int i = 0; i < nx; i++)
            {
                for (int j = 0; j < ny; j++)
                {
                    IntPtr h = Mao.Debaixo(new SW.Point(d.X + ((i + 0.5) * Malha), d.Y + ((j + 0.5) * Malha)));
                    if (h == painel || !Mao.Nossa(h))
                        continue;
                    quem[i, j] = h;
                    vezes[h] = vezes.GetValueOrDefault(h) + 1;
                }
            }

            // A area de desenho e a janela que mais aparece dentro da janela do desenho; sem nenhuma, a que mais aparece.
            List<KeyValuePair<IntPtr, int>> dentro = vezes.Where(v => Mao.Dentro(Doc.Window.Handle, v.Key)).ToList();
            if (vezes.Count == 0)
                throw new InvalidOperationException($"a area de desenho {d} esta toda coberta: no meio dela ha {Mao.Classe(Mao.Debaixo(Meio(d)))}");
            _janela = (dentro.Count > 0 ? dentro : vezes.ToList()).MaxBy(v => v.Value).Key;
            _livre = SW.Rect.Empty;
            double melhor = 0;
            int[] acima = new int[nx];
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                    acima[i] = quem[i, j] == _janela ? acima[i] + 1 : 0;
                for (int i = 0; i < nx; i++)
                {
                    for (int k = i, menor = int.MaxValue; k < nx && acima[k] > 0; k++)
                    {
                        menor = Math.Min(menor, acima[k]);
                        int largura = k - i + 1;
                        double nota = (Math.Min(largura, menor) * 10000.0) + (largura * menor);
                        if (nota <= melhor)
                            continue;
                        melhor = nota;
                        _livre = new SW.Rect(d.X + (i * Malha), d.Y + ((j - menor + 1) * Malha), largura * Malha, menor * Malha);
                    }
                }
            }
        }

        /// <summary>Zoom com o ponto no meio da parte livre, estes metros no lado menor dela, e a escala medida com o proprio cursor.</summary>
        internal static IEnumerable<Espera> Enquadrar(V2 centro, double metros)
        {
            Procurar();
            SW.Rect d = Mao.Janela(_janela);
            SW.Point meio = Meio(_livre), doMeio = Meio(d);
            double px = Math.Min(_livre.Width, _livre.Height) / metros;
            using (Doc.LockDocument())
            using (AcadDb.ViewTableRecord v = Doc.Editor.GetCurrentView())
            {
                v.Height = d.Height / px;
                v.Width = d.Width / px;
                v.CenterPoint = new Point2d(centro.X - v.Target.X - ((meio.X - doMeio.X) / px), centro.Y - v.Target.Y + ((meio.Y - doMeio.Y) / px));
                Doc.Editor.SetCurrentView(v);
            }

            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            yield return Ms(700);
            Doc.Editor.PointMonitor += Ouvir;
            try
            {
                List<(SW.Point Tela, V2 Desenho)> lidos = new();
                foreach (double f in new[] { 0.3, 0.7 })
                {
                    SW.Point p = new(Math.Round(_livre.X + (_livre.Width * f)), Math.Round(_livre.Y + (_livre.Height * f)));
                    foreach (Espera e in Levar(new SW.Point(p.X - 6, p.Y - 6), 10))
                        yield return e;
                    _lido = null;
                    foreach (Espera e in Levar(p, 3))
                        yield return e;
                    yield return Ate(() => _lido is not null, 4000);
                    yield return Ms(150);
                    if (_lido is not V2 q)
                    {
                        throw new InvalidOperationException($"o AutoCAD nao viu o cursor em {p}: debaixo dele ha {Mao.Classe(Mao.Debaixo(p))}, desenho {d}, livre {_livre}");
                    }

                    lidos.Add((p, q));
                }

                (_kx, _ky) = ((lidos[1].Tela.X - lidos[0].Tela.X) / (lidos[1].Desenho.X - lidos[0].Desenho.X), (lidos[1].Tela.Y - lidos[0].Tela.Y) / (lidos[1].Desenho.Y - lidos[0].Desenho.Y));
                (_x0, _y0) = (lidos[0].Tela.X - (_kx * lidos[0].Desenho.X), lidos[0].Tela.Y - (_ky * lidos[0].Desenho.Y));
            }
            finally
            {
                Doc.Editor.PointMonitor -= Ouvir;
            }

            if (Math.Abs(_kx + _ky) > 0.03 * Math.Abs(_kx))
                throw new InvalidOperationException($"escala da planta estranha: {_kx:0.000} x {_ky:0.000} px/m");
            Diz($"      planta: {_kx.ToString("0.0", Inv)} px/m, livre {_livre} em {Mao.Classe(_janela)}, o centro caiu em {Em(centro)}");
        }
    }

    // ------------------------------------------------------------------
    // No Civil
    // ------------------------------------------------------------------

    private static IntPtr JanelaDoPainel => new SW.Interop.WindowInteropHelper(P!).Handle;

    /// <summary>Os pixels de um retangulo da tela.</summary>
    private static System.Drawing.Bitmap Pixels(int x, int y, int largura, int altura)
    {
        System.Drawing.Bitmap b = new(largura, altura);
        using System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b);
        g.CopyFromScreen(x, y, 0, 0, b.Size);
        return b;
    }

    /// <summary>
    /// O rotulo que o comando desenha ao lado do cursor, lido nos pixels da tela: o fundo tapa o desenho (durante o
    /// arraste o AutoCAD mostra a 50% tudo que e preenchimento) e o texto cabe na caixa.
    /// </summary>
    private static void RotuloNaTela(string onde)
    {
        string passo = onde + ": o rotulo ao lado do cursor tapa o desenho e o texto cabe nele";
        if (Tela.UltimoRotulo is not { } r)
        {
            Passo(passo, false, "o comando nao desenhou rotulo");
            return;
        }

        try
        {
            // Tres pixels para dentro da moldura: o que a conta do lugar do rotulo pode errar.
            const int dentro = 3;
            SW.Point o = Planta.NaTela(r.Ponto);
            int inteira = (int)Math.Round(r.Largura), altura = (int)Math.Round(r.Altura), x0 = (int)Math.Round(o.X + r.X), y0 = (int)Math.Round(o.Y - r.Y) - altura;

            // So a parte do rotulo que esta mesmo sobre a area de desenho: outra janela por cima dele nao e defeito dele.
            int largura = inteira;
            string? tapado = null;
            for (int x = 0; x < inteira && tapado is null; x += 4)
            {
                if (Planta.PorCima(new SW.Point(x0 + x, y0 + (altura / 2))) is string classe)
                    (largura, tapado) = (x, classe);
            }

            if (largura < 100)
            {
                Passo(passo, false, $"\"{r.Texto}\", caixa de {inteira}x{altura} px, so {largura} px a vista (o resto debaixo de {tapado})");
                return;
            }

            using System.Drawing.Bitmap b = Pixels(x0, y0, largura, altura);
            int claros = 0, letra = 0, desenho = 0, total = 0, primeira = int.MaxValue, ultima = -1;
            long vermelho = 0, verde = 0, azul = 0;
            for (int x = dentro; x < largura - dentro; x++)
            {
                for (int y = dentro; y < altura - dentro; y++)
                {
                    System.Drawing.Color c = b.GetPixel(x, y);
                    int maior = Math.Max(c.R, Math.Max(c.G, c.B)), menor = Math.Min(c.R, Math.Min(c.G, c.B));
                    total++;
                    if (maior - menor > 24)
                    {
                        desenho++;
                    }
                    else if (menor >= 215)
                    {
                        claros++;
                        (vermelho, verde, azul) = (vermelho + c.R, verde + c.G, azul + c.B);
                    }
                    else if (maior <= 120)
                    {
                        letra++;
                        (primeira, ultima) = (Math.Min(primeira, x), Math.Max(ultima, x));
                    }
                }
            }

            // Com parte dele debaixo de outra janela, a folga da direita nao da para ver.
            int esquerda = letra == 0 ? 0 : primeira, direita = letra == 0 ? 0 : largura - 1 - ultima;
            string fundo = claros == 0 ? "nenhum pixel claro" : $"fundo {vermelho / claros},{verde / claros},{azul / claros} em {100 * claros / total}% dos pixels";
            Passo(passo, claros >= 0.55 * total && desenho <= 0.01 * total && letra >= 40 && esquerda >= 4 && (direita >= 4 || tapado is not null),
                $"\"{r.Texto}\", caixa de {inteira}x{altura} px, {fundo}, {letra} pixels de letra com {esquerda} px livres a esquerda e {direita} a direita, {desenho} pixels do desenho aparecendo" +
                (tapado is null ? "" : $"; so os {largura} px da esquerda estao a vista (o resto debaixo de {tapado}): a folga da direita nao foi conferida"));
        }
        catch (System.Exception ex)
        {
            Passo(passo, false, ex.Message);
        }
    }

    /// <summary>Um quadradinho laranja de ponto de alargamento, na planta: sai na cor cheia, sem o desenho por tras.</summary>
    private static void MarcaNaTela(V2 ponto)
    {
        const string passo = "Os quadradinhos laranja da planta saem na cor cheia";
        try
        {
            SW.Point o = Planta.NaTela(ponto);
            using System.Drawing.Bitmap b = Pixels((int)Math.Round(o.X) - 1, (int)Math.Round(o.Y) - 1, 3, 3);
            int vermelho = 0, verde = 0, azul = 0;
            for (int x = 0; x < 3; x++)
            {
                for (int y = 0; y < 3; y++)
                {
                    System.Drawing.Color c = b.GetPixel(x, y);
                    (vermelho, verde, azul) = (vermelho + c.R, verde + c.G, azul + c.B);
                }
            }

            (vermelho, verde, azul) = (vermelho / 9, verde / 9, azul / 9);
            Passo(passo, Math.Abs(vermelho - Tela.Laranja.Red) <= 30 && Math.Abs(verde - Tela.Laranja.Green) <= 30 && Math.Abs(azul - Tela.Laranja.Blue) <= 30,
                $"{vermelho},{verde},{azul} no meio do quadradinho; a cor pedida e {Tela.Laranja.Red},{Tela.Laranja.Green},{Tela.Laranja.Blue}");
        }
        catch (System.Exception ex)
        {
            Passo(passo, false, ex.Message);
        }
    }

    /// <summary>A janela do desenho como esta na tela, com o painel por cima; so essa area.</summary>
    private static void FotoDaTela(string nome)
    {
        try
        {
            SW.Rect r = Mao.Janela(Doc.Window.Handle);
            using System.Drawing.Bitmap b = new((int)r.Width, (int)r.Height);
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
                g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, b.Size);
            b.Save(Path.Combine(Pasta, nome + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        catch (System.Exception ex)
        {
            Diz($"      foto {nome}: {ex.Message}");
        }
    }

    /// <summary>O Object Snap do Heyvid (com Center, Midpoint, Perpendicular...) e o Dynamic Input de fabrica; voltam no fim.</summary>
    private static readonly (string Nome, int Valor)[] Ambiente = { ("OSMODE", 7407), ("DYNMODE", 3) };
    private static readonly Dictionary<string, object> DeAntes = new();

    private static void Preparar()
    {
        foreach ((string nome, int valor) in Ambiente)
        {
            object antes = AcApp.GetSystemVariable(nome);
            DeAntes[nome] = antes;
            AcApp.SetSystemVariable(nome, Convert.ChangeType(valor, antes.GetType(), Inv));
        }
    }

    private static void Devolver()
    {
        foreach ((string nome, object antes) in DeAntes)
        {
            try
            {
                AcApp.SetSystemVariable(nome, antes);
            }
            catch (System.Exception ex)
            {
                Diz($"FALHA: {nome} nao voltou para {antes}: {ex.Message}");
            }
        }

        DeAntes.Clear();
    }

    /// <summary>A janela do Civil maximizada no monitor principal.</summary>
    private static void Maximizar()
    {
        Autodesk.AutoCAD.Windows.Window j = AcApp.MainWindow;
        if (j.WindowState != Autodesk.AutoCAD.Windows.Window.State.Maximized || !WF.Screen.FromHandle(j.Handle).Primary)
        {
            j.WindowState = Autodesk.AutoCAD.Windows.Window.State.Normal;
            Mao.Por(j.Handle, new SW.Rect(60, 40, 1200, 700));
            j.WindowState = Autodesk.AutoCAD.Windows.Window.State.Maximized;
        }

        Mao.Trazer(j.Handle);
    }

    private sealed class NoCivil : IDesenhoDoRoteiro
    {
        private readonly List<string> _travas = new();
        private readonly System.Diagnostics.Stopwatch _relogio = System.Diagnostics.Stopwatch.StartNew();
        private int _comecados, _acabados;
        private DateTime _fundo;

        internal void Seguir(Document doc)
        {
            doc.CommandWillStart += (_, _) => _comecados++;
            doc.CommandEnded += (_, _) => _acabados++;
            doc.CommandCancelled += (_, _) => _acabados++;
            doc.CommandFailed += (_, _) => _acabados++;
            AcApp.DocumentManager.DocumentLockModeChanged += (_, e) =>
            {
                if (e.Document == doc)
                    _travas.Add($"{_relogio.ElapsedMilliseconds} ms \"{e.GlobalCommandName}\" {e.MyPreviousMode}>{e.MyCurrentMode}" +
                                (e.GlobalCommandName.Length == 0 ? " por " + Quem() + (TesteSuper.Lendo is string rua ? $" (lendo as curvas de {rua})" : "") : ""));
            };
            _fundo = Fundo();
        }

        /// <summary>
        /// Quem pediu a trava fora de um comando: os metodos .NET por baixo do pedido, do mais de dentro para fora. Sem
        /// nenhum do plugin na lista, a trava veio do proprio AutoCAD ou do Civil.
        /// </summary>
        private static string Quem()
        {
            List<string> nomes = new();
            foreach (System.Diagnostics.StackFrame quadro in new System.Diagnostics.StackTrace(1, false).GetFrames())
            {
                if (quadro.GetMethod() is not { DeclaringType: Type tipo } metodo || tipo == typeof(NoCivil) || tipo.DeclaringType == typeof(NoCivil))
                    continue;

                // Lambdas e iteradores levam o nome da classe em que foram escritos.
                string nome = (tipo.Name.StartsWith('<') && tipo.DeclaringType is Type de ? de.Name : tipo.Name) + "." + metodo.Name;
                if (tipo.Namespace?.StartsWith("System", StringComparison.Ordinal) == true || nomes.LastOrDefault() == nome)
                    continue;
                nomes.Add(nome);
                if (nomes.Count == 8)
                    break;
            }

            return nomes.Count == 0 ? "codigo que nao e .NET" : string.Join(" < ", nomes);
        }

        /// <summary>Quando a conferencia de fundo das elevacoes rodou pela ultima vez (passou do "nada mudou").</summary>
        private static DateTime Fundo()
        {
            object a = typeof(ViarioCivilRelevo).GetMethod("De", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { Doc.Database })!;
            return De<DateTime>(a, "Fim");
        }

        public string Travas()
        {
            DateTime fundo = Fundo();
            string s = (_travas.Count == 0 ? "nenhuma trava do documento" : $"{_travas.Count} mudanca(s) de trava: " + string.Join(" | ", _travas)) +
                       (fundo != _fundo ? "; a conferencia de fundo do plugin rodou" : "");
            _travas.Clear();
            _fundo = fundo;
            return s;
        }

        public void TravaVazia()
        {
            using (Doc.LockDocument())
            {
            }
        }

        public string Dito()
        {
            try
            {
                return string.Join(" | ", Autodesk.AutoCAD.Internal.Utils.GetLastCommandLines(3, true).Select(l => l.Trim()).Where(l => l.Length > 0));
            }
            catch (System.Exception ex)
            {
                return "(linha de comando nao lida: " + ex.Message + ")";
            }
        }

        public IEnumerable<Espera> Abrir()
        {
            yield return Ate(() => !Ocupado, 60000, "O desenho fica livre");

            Maximizar();
            yield return Ms(2000);
            System.Diagnostics.Stopwatch r = System.Diagnostics.Stopwatch.StartNew();
            ViarioPanel.Vista3DCommand(Doc);
            yield return Ate(() => Pronta, 90000, "O painel abre com a vista 3D");
            Passo("O painel abre com a vista 3D", true, $"{r.ElapsedMilliseconds} ms | {Estado}");

            // So a planta, o 3D e o corte, na metade direita da area de desenho.
            Chama("ToggleFullMonitor");
            P!.WindowState = SW.WindowState.Normal;
            yield return Ms(300);
            SW.Rect d = Mao.Janela(Doc.Window.Handle);
            double de = Math.Round(d.Width * 0.44);
            Mao.Por(JanelaDoPainel, new SW.Rect(d.X + de, d.Y + 4, d.Width - de - 4, d.Height - 8));

            // Com o tamanho minimo dele, pode passar da borda: encosta na direita.
            SW.Rect ficou = Mao.Janela(JanelaDoPainel);
            Mao.Por(JanelaDoPainel, new SW.Rect(Math.Max(d.X, d.Right - ficou.Width - 4), d.Y + 4, ficou.Width, ficou.Height));
            Mao.Trazer(JanelaDoPainel);
            HashSet<string> itens = De<HashSet<string>>(P!, "_3dItens")!;
            itens.Add("raio");
            Vista.Tipos = (HashSet<TipoRotulo>)typeof(ViarioPanel).GetMethod("TiposNa3D", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
            Chama("Agendar3D", true);
            yield return Ms(500);
            yield return Ate(() => Assentada, 30000, "A vista 3D fica pronta no tamanho novo");
            List<string> porCima = new[] { 0.1, 0.5, 0.9 }.SelectMany(x => new[] { 0.1, 0.5, 0.9 }, (x, y) => NaTela(new SW.Point(Vista.ActualWidth * x, Vista.ActualHeight * y)))
                .Select(Mao.Debaixo).Where(h => h != JanelaDoPainel).Select(Mao.Classe).Distinct().ToList();
            Passo("Nenhuma janela por cima da vista 3D", porCima.Count == 0, string.Join(", ", porCima));
            Planta.Procurar();
            Passo("Ha area de desenho livre ao lado do painel", Planta.Livre.Width >= 400 && Planta.Livre.Height >= 400, $"{Planta.Livre}");

            // O Panorama aberto antes de qualquer mudanca nao e do roteiro: fica dito, e nao e cobrado de novo.
            Janelas.Janela? panorama = Janelas.Com("panorama");
            Passo("O Panorama (Event Viewer) do Civil esta fechado no comeco", panorama is null, panorama?.ToString() ?? "");
            _panorama = panorama is null ? null : "ja estava aberto no comeco";
            List<Janelas.Janela> janelas = Janelas.DeCima();
            NoComeco.UnionWith(janelas.Select(j => j.Classe + " " + j.Titulo));
            Diz("      janelas do Civil na tela: " + string.Join("; ", janelas));
            string V(string nome) => $"{nome} {Convert.ToString(AcApp.GetSystemVariable(nome), Inv)}";
            Diz($"      plugin {PluginVersions.Plugin}, escala da tela {WM.VisualTreeHelper.GetDpi(P!).DpiScaleX.ToString("0.##", Inv)}, desenho {d}, painel {Mao.Janela(JanelaDoPainel)}, " +
                $"vista 3D {Vista.ActualWidth:0}x{Vista.ActualHeight:0}, {string.Join(", ", new[] { "OSMODE", "AUTOSNAP", "ORTHOMODE", "SNAPMODE", "DYNMODE", "GRIPS", "PICKFIRST", "_VERNUM" }.Select(V))}");
            string Seguro(string nome)
            {
                try
                {
                    return V(nome);
                }
                catch (System.Exception)
                {
                    return nome + " ?";
                }
            }

            Diz("      " + string.Join(", ", new[] { "CLAYER", "CETRANSPARENCY", "TRANSPARENCYDISPLAY", "LINESMOOTHING", "LWDISPLAY", "CURSORSIZE", "PICKBOX", "GRIPSIZE", "SELECTIONEFFECT", "VIEWSIZE", "SCREENSIZE" }.Select(Seguro)));

            // A primeira leitura das curvas de superelevacao de um Alignment pela API faz o Civil travar o desenho por conta
            // propria (no construtor de SuperelevationCurveCollection) e deixa um passo no Undo. A conferencia do roteiro le
            // essas curvas depois de cada mudanca, tambem em alinhamentos em que o plugin nao mexeu: lidas todas aqui, antes
            // da primeira mudanca, as leituras do proprio roteiro ficam fora da conta dos U. A linha diz qual delas travou.
            Travas();
            List<string> lidas = new();
            using (AcadDb.Transaction tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (AcadDb.ObjectId id in Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(Doc.Database).GetAlignmentIds())
                {
                    CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                    int curvas = al.SuperelevationCurves.Count;
                    lidas.Add($"{al.Name}: {curvas} curva(s), {Travas()}");
                }
            }

            Diz("      curvas de superelevacao lidas antes da primeira mudanca: " + (lidas.Count == 0 ? "nenhum alinhamento" : string.Join(" // ", lidas)));
            Tirar("aberto");
            FotoDaTela("tela");
        }

        public string Gravado()
        {
            (List<AxisInput> eixos, _, _) = ViarioSync.ComputeCurrent(Doc.Database);
            return Arraste.Gravado(eixos, ViarioStore.LoadCornerRadii(Doc.Database), ViarioSync.AxisNames(Doc.Database, eixos.Select(e => e.Key)));
        }

        public void Conferir() => TesteSuper.Conferir();

        public IEnumerable<Espera> Comando(string texto)
        {
            int antes = _comecados;
            Enviar(texto + " ");
            yield return Ate(() =>
            {
                if (Mao.FecharMenu())
                    Diz("      um menu do AutoCAD estava aberto e segurava o comando: fechado");
                return _comecados > antes && _acabados >= _comecados && !Ocupado;
            }, 90000, texto + " termina");
            yield return Ms(150);
        }

        /// <summary>Esc Esc, tambem sem comando: tira uma janela de selecao comecada e o que ficou digitado.</summary>
        public void Cancelar() => Enviar("\x03\x03");
    }

    // ------------------------------------------------------------------
    // Comeco e fim
    // ------------------------------------------------------------------

    /// <summary>Deixa tudo livre entre uma parte e outra.</summary>
    internal static void Limpar()
    {
        while (Erros.TryDequeue(out string? erro))
            Diz("FALHA NO LOG: " + erro);
        _quadros = null;
        if (Mao.FecharMenu())
            Diz("      um menu do AutoCAD tinha ficado aberto: fechado");
        Desenho.Cancelar();
        if (P is null)
            return;
        foreach (WC.ContextMenu menu in Itens().Select(WC.ItemsControl.ItemsControlFromItemContainer).OfType<WC.ContextMenu>().ToList())
            menu.IsOpen = false;
        Chama("FecharEdicao3D");
        if (AoVivo is not null)
            Chama("LargarPrevia");
    }

    /// <summary>A cada batida do roteiro.</summary>
    internal static void Bateu()
    {
        if (_quadros is not null && P is not null)
            _quadros.Olhar(Vista.Rede);
    }

    private static string? _preferencias;

    private static string ArquivoDePreferencias => (string)typeof(ViarioPanel).GetMethod("PreferencesPath", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;

    private static void Ouviu(LogEntrada e)
    {
        if (e.Nivel == LogNivel.Erro)
            Erros.Enqueue(e.Linha);
    }

    /// <summary>ZZPARTES escolhe as partes ("SETA;U"); com ZZSAIR=1 o Civil fecha no fim, sem salvar.</summary>
    [CommandMethod("ZZARRASTE", CommandFlags.Modal)]
    public void Comecar()
    {
        Directory.CreateDirectory(Pasta);
        string relatorio = Path.Combine(Pasta, "arraste.txt");
        File.Delete(relatorio);
        Environment.SetEnvironmentVariable("ZZOUT", relatorio);
        _preferencias = File.Exists(ArquivoDePreferencias) ? File.ReadAllText(ArquivoDePreferencias) : null;

        // Se este Civil for encerrado no meio, e daqui que as preferencias do painel voltam.
        if (_preferencias is not null)
            File.WriteAllText(Path.Combine(Pasta, "viario_painel.antes.txt"), _preferencias);
        PluginLog.Novo += Ouviu;
        if (Desenho is NoCivil civil)
        {
            civil.Seguir(Doc);

            // Estas duas ficam no desenho, que e descartado; as do Ambiente ficam no registro e voltam no fim.
            AcApp.SetSystemVariable("ORTHOMODE", (short)0);
            AcApp.SetSystemVariable("SNAPMODE", (short)0);
            Preparar();
        }

        string[] so = (Environment.GetEnvironmentVariable("ZZPARTES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Calado = true;
        _panorama = null;
        NoComeco.Clear();
        Compasso.ACada = Bateu;
        Compasso.AoFechar = parte => OlharPanorama("ate o fim da parte " + parte);
        Compasso.Tocar(NoPainel.Concat(EmPlanta).Where(p => so.Length == 0 || p.Nome == "ABRIR" || so.Contains(p.Nome, StringComparer.OrdinalIgnoreCase)), 20 * 60000, Limpar, Terminar);
    }

    private static void Terminar(string? motivo)
    {
        Limpar();
        if (motivo is not null)
            Passo("Roteiro inteiro", false, motivo);
        OlharPanorama("no fim do roteiro");
        if (_panorama is null)
            Passo("O Civil nao abriu o Panorama (Event Viewer) por cima do desenho", true, "nenhuma janela com esse nome na tela ate o fim");
        List<string> novas = Janelas.DeCima().Where(j => !NoComeco.Contains(j.Classe + " " + j.Titulo)).Select(j => j.ToString()).ToList();
        if (NoComeco.Count > 0 && novas.Count > 0)
            Diz("      janelas do Civil que nao estavam na tela no comeco: " + string.Join("; ", novas));
        Teste3D.Gravar("ARRASTE");
        PluginLog.Novo -= Ouviu;
        Compasso.ACada = null;
        Compasso.AoFechar = null;
        Calado = false;

        Devolver();
        P?.Close();
        if (_preferencias is not null)
            File.WriteAllText(ArquivoDePreferencias, _preferencias);
        else
            File.Delete(ArquivoDePreferencias);

        string fim = $"=== FIM | OK {Total.Ok} | FALHA {Total.Falha} | {DateTime.Now:HH:mm:ss}{(motivo is null ? "" : " | INTERROMPIDO: " + motivo)}";
        File.AppendAllLines(Path.Combine(Pasta, "arraste.txt"), new[] { fim });
        Doc.Editor.WriteMessage("\n" + fim + "\n");
        Sair();
    }

    /// <summary>Com ZZSAIR=1, fecha os desenhos sem salvar e este Civil.</summary>
    internal static void Sair()
    {
        if (Environment.GetEnvironmentVariable("ZZSAIR") != "1")
            return;

        // Um comando cancelado agora mesmo ainda pode estar acabando.
        int vezes = 0;
        WT.DispatcherTimer sair = new() { Interval = TimeSpan.FromSeconds(1) };
        sair.Tick += (_, _) =>
        {
            if (Ocupado && ++vezes < 30)
                return;
            sair.Stop();
            foreach (Document d in AcApp.DocumentManager.Cast<Document>().ToList())
                d.CloseAndDiscard();
            AcApp.Quit();
        };
        sair.Start();
    }
}
