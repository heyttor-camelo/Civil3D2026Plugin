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
using WM = System.Windows.Media;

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
}

/// <summary>
/// Arraste com o mouse e o teclado de verdade: na vista 3D do painel, a seta da superelevacao, as pontas da transicao, o
/// alargamento no meio-fio e os valores digitados; em planta, C3DVIARIOSUPER, C3DVIARIOPONTO, um grip e C3DVIARIOEIXO, com o
/// 3D acompanhando. Depois de cada um, o que ficou gravado e os objetos do Civil. NAO faz parte do plugin (ver README da
/// pasta de cima).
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

    private static void Tirar(string nome) => PainelAberto.Foto(Pasta, nome);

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
        Diz("      no fim de um comando:");
        foreach (Espera e in Desenho.Comando("ZZV3UVIU"))
            yield return e;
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
        Mao.ClicaDireito();
        yield return Ate(() => Itens().Any(m => m.Header as string == item && m.ActualHeight > 0), 3000, $"O botao direito no meio-fio oferece \"{item}\"");
        yield return Ms(150);
        WC.MenuItem alargar = Itens().First(m => m.Header as string == item);
        Diz("      menu: " + string.Join(" / ", Itens().Select(m => m.Header)));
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
            throw new InvalidOperationException("sem o texto na caixa, o Enter iria para a linha de comando");
        yield return Ate(() => NaPrevia, 5000, nome + ": a previa do que foi digitado");
    }

    /// <summary>Um U para cada mudanca feita na vista, ate a rede do comeco.</summary>
    private static IEnumerable<Espera> Desfazer()
    {
        for (int n = 1; Historico.Count > 0; n++)
        {
            string antes = Historico.Pop();
            foreach (Espera e in Desenho.Comando("_.U"))
                yield return e;
            yield return Ate(() => Assentada, 30000, $"U {n}: a vista volta");
            yield return Ms(250);
            string ha = Desenho.Gravado();
            Passo($"U {n}: desfez uma mudanca, e so ela", ha == antes, ha == antes ? $"\"{Status}\"" : Diferenca(ha, antes));
        }

        Desenho.Conferir();
    }

    // ------------------------------------------------------------------
    // Planta
    // ------------------------------------------------------------------

    private static readonly (string Nome, Func<IEnumerable<Espera>> Passos)[] EmPlanta =
    {
        ("PLANTA: SUPER", SuperEmPlanta),
        ("PLANTA: PONTO", PontoEmPlanta),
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

    /// <summary>C3DVIARIOSUPER: clique na primeira curva da AV M, 4 e Enter; Enter termina.</summary>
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
        foreach (Espera e in Planta.Ir(meio, 25))
            yield return e;
        yield return Ms(250);
        FotoDaTela("planta-super-1");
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
        Passo("O alargamento em planta segue o cursor, com o 3D junto", Math.Abs(largura - 2.4) < 0.4, $"{largura.ToString("0.00", Inv)} m, {_quadros}");
        FotoDaTela("planta-ponto");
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

    /// <summary>A ponta livre da RUA R puxada 12 m pelo grip.</summary>
    private static IEnumerable<Espera> GripEmPlanta()
    {
        AxisInput r = Rua("RUA R");
        V2 ponta = r.Path.Segs[0].A, rumo = r.Path.TangentAt(0), destino = ponta - (rumo * 12);
        double antes = r.Path.Length;
        foreach (Espera e in Planta.Enquadrar(ponta + (rumo * 12), 75))
            yield return e;
        AcadDb.ObjectId id = Doc.Database.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(r.Key, 16)), 0);
        Doc.Editor.SetImpliedSelection(new[] { id });
        Doc.Editor.UpdateScreen();
        yield return Ms(700);
        foreach (Espera e in Planta.Ir(ponta, 20))
            yield return e;
        yield return Ms(120);
        Planta.Clicar();
        yield return Ate(() => Rodando("GRIP"), 4000, "O clique no grip comeca o arraste");
        Contar();
        foreach (Espera e in Planta.Ir(destino, 35))
            yield return e;
        yield return Ate(() => NaPrevia, 6000, "O 3D mostra a via esticada antes de soltar");
        _quadros!.Parar();
        double naPrevia = AoVivo!.Axes.FirstOrDefault(a => a.Key == r.Key)?.Path.Length ?? 0;
        Passo("O 3D acompanha o grip", Math.Abs(naPrevia - antes - 12) < 0.6, $"de {antes.ToString("0.00", Inv)} para {naPrevia.ToString("0.00", Inv)} m, {_quadros}");
        FotoDaTela("planta-grip");
        Planta.Clicar();
        yield return Ms(300);
        foreach (Espera e in Acabou("O grip"))
            yield return e;
        double agora = Rua("RUA R").Path.Length;
        Passo("Grip solto: a via ficou como na previa", Math.Abs(agora - naPrevia) < 0.01, $"{agora.ToString("0.000", Inv)} m, previa {naPrevia.ToString("0.000", Inv)} m");
        Doc.Editor.SetImpliedSelection(Array.Empty<AcadDb.ObjectId>());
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
        AxisInput? nova = Rede.Axes.FirstOrDefault(a => V2.Dist(a.Path.Segs[0].A, sai) < 0.5);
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
        });
        Teste3D.Gravar("ARRASTE FIM");
    }

    /// <summary>A area de desenho livre, a esquerda do painel.</summary>
    private static class Planta
    {
        private static V2? _lido;
        private static double _x0, _kx, _y0, _ky;
        private static IntPtr _janela;

        private static void Ouvir(object sender, PointMonitorEventArgs e) => _lido = new V2(e.Context.RawPoint.X, e.Context.RawPoint.Y);

        private static SW.Point Em(V2 p) => new(_x0 + (_kx * p.X), _y0 + (_ky * p.Y));

        internal static IEnumerable<Espera> Ir(V2 p, int passos) => Levar(Em(p), passos);

        /// <summary>Clica, se quem esta debaixo do cursor e mesmo a area de desenho.</summary>
        internal static void Clicar()
        {
            IntPtr debaixo = Mao.Debaixo(Mao.Onde);
            if (debaixo != _janela)
                throw new InvalidOperationException("outra janela por cima da area de desenho: " + Mao.Classe(debaixo));
            Mao.Clica();
        }

        /// <summary>Zoom com o ponto no meio da parte livre, e a escala medida com o proprio cursor.</summary>
        internal static IEnumerable<Espera> Enquadrar(V2 centro, double metros)
        {
            SW.Rect d = Mao.Janela(Doc.Window.Handle), painel = Mao.Janela(JanelaDoPainel);
            double livre = Math.Max(painel.X - d.X, 50), altura = metros * d.Height / livre, largura = altura * d.Width / d.Height;
            using (Doc.LockDocument())
            using (AcadDb.ViewTableRecord v = Doc.Editor.GetCurrentView())
            {
                v.Height = altura;
                v.Width = largura;
                v.CenterPoint = new Point2d(centro.X + (largura * (0.5 - (livre / 2 / d.Width))), centro.Y);
                Doc.Editor.SetCurrentView(v);
            }

            Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            yield return Ms(700);
            Doc.Editor.PointMonitor += Ouvir;
            try
            {
                List<(SW.Point Tela, V2 Desenho)> lidos = new();
                foreach (double f in new[] { 0.35, 0.65 })
                {
                    SW.Point p = new(Math.Round(d.X + (livre * f)), Math.Round(d.Y + (d.Height * (0.2 + (0.5 * f)))));
                    foreach (Espera e in Levar(new SW.Point(p.X - 6, p.Y - 6), 10))
                        yield return e;
                    _lido = null;
                    foreach (Espera e in Levar(p, 3))
                        yield return e;
                    yield return Ate(() => _lido is not null, 4000);
                    yield return Ms(150);
                    if (_lido is not V2 q)
                    {
                        throw new InvalidOperationException($"o AutoCAD nao viu o cursor em {p}: debaixo dele ha {Mao.Classe(Mao.Debaixo(p))}, desenho {d}, painel {painel}");
                    }

                    lidos.Add((p, q));
                }

                (_kx, _ky) = ((lidos[1].Tela.X - lidos[0].Tela.X) / (lidos[1].Desenho.X - lidos[0].Desenho.X), (lidos[1].Tela.Y - lidos[0].Tela.Y) / (lidos[1].Desenho.Y - lidos[0].Desenho.Y));
                (_x0, _y0) = (lidos[0].Tela.X - (_kx * lidos[0].Desenho.X), lidos[0].Tela.Y - (_ky * lidos[0].Desenho.Y));
                _janela = Mao.Debaixo(lidos[1].Tela);
            }
            finally
            {
                Doc.Editor.PointMonitor -= Ouvir;
            }

            if (Math.Abs(_kx + _ky) > 0.03 * Math.Abs(_kx))
                throw new InvalidOperationException($"escala da planta estranha: {_kx:0.000} x {_ky:0.000} px/m");
            Diz($"      planta: {_kx.ToString("0.0", Inv)} px/m, {Mao.Classe(_janela)}");
        }
    }

    // ------------------------------------------------------------------
    // No Civil
    // ------------------------------------------------------------------

    private static IntPtr JanelaDoPainel => new SW.Interop.WindowInteropHelper(P!).Handle;

    /// <summary>A janela do desenho como esta na tela, com o painel por cima; so essa area.</summary>
    private static void FotoDaTela(string nome)
    {
        SW.Rect r = Mao.Janela(Doc.Window.Handle);
        using System.Drawing.Bitmap b = new((int)r.Width, (int)r.Height);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
            g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, b.Size);
        b.Save(Path.Combine(Pasta, nome + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private sealed class NoCivil : IDesenhoDoRoteiro
    {
        private int _acabados;

        internal void Seguir(Document doc)
        {
            doc.CommandEnded += (_, _) => _acabados++;
            doc.CommandCancelled += (_, _) => _acabados++;
            doc.CommandFailed += (_, _) => _acabados++;
        }

        public IEnumerable<Espera> Abrir()
        {
            yield return Ate(() => !Ocupado, 60000, "O desenho fica livre");

            // Estas duas ficam no desenho, que e descartado; as que ficam no registro (OSMODE e outras) nao se tocam.
            AcApp.SetSystemVariable("ORTHOMODE", (short)0);
            AcApp.SetSystemVariable("SNAPMODE", (short)0);
            Mao.Trazer(AcApp.MainWindow.Handle);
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
            HashSet<string> itens = De<HashSet<string>>(P!, "_3dItens")!;
            itens.Add("raio");
            Vista.Tipos = (HashSet<TipoRotulo>)typeof(ViarioPanel).GetMethod("TiposNa3D", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null)!;
            Chama("Agendar3D", true);
            yield return Ms(500);
            yield return Ate(() => Assentada, 30000, "A vista 3D fica pronta no tamanho novo");
            string V(string nome) => $"{nome} {Convert.ToString(AcApp.GetSystemVariable(nome), Inv)}";
            Diz($"      plugin {PluginVersions.Plugin}, escala da tela {WM.VisualTreeHelper.GetDpi(P!).DpiScaleX.ToString("0.##", Inv)}, desenho {d}, painel {Mao.Janela(JanelaDoPainel)}, " +
                $"vista 3D {Vista.ActualWidth:0}x{Vista.ActualHeight:0}, {string.Join(", ", new[] { "OSMODE", "ORTHOMODE", "SNAPMODE", "DYNMODE", "GRIPS", "PICKFIRST", "_VERNUM" }.Select(V))}");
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
            int antes = _acabados;
            Enviar(texto + " ");
            yield return Ate(() => _acabados > antes && !Ocupado, 90000, texto + " termina");
            yield return Ms(150);
        }

        public void Cancelar()
        {
            if (Ocupado)
                Enviar("\x03\x03");
        }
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
        PluginLog.Novo += Ouviu;
        if (Desenho is NoCivil civil)
            civil.Seguir(Doc);

        string[] so = (Environment.GetEnvironmentVariable("ZZPARTES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Calado = true;
        Compasso.ACada = Bateu;
        Compasso.Tocar(NoPainel.Concat(EmPlanta).Where(p => so.Length == 0 || p.Nome == "ABRIR" || so.Contains(p.Nome, StringComparer.OrdinalIgnoreCase)), 20 * 60000, Limpar, Terminar);
    }

    private static void Terminar(string? motivo)
    {
        Limpar();
        if (motivo is not null)
            Passo("Roteiro inteiro", false, motivo);
        Teste3D.Gravar("ARRASTE");
        PluginLog.Novo -= Ouviu;
        Compasso.ACada = null;
        Calado = false;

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
        foreach (Document d in AcApp.DocumentManager.Cast<Document>().ToList())
            d.CloseAndDiscard();
        AcApp.Quit();
    }
}
