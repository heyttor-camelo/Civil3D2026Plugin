using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using static Civil3D2026Plugin.Modules.Viario.PainelAberto;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste do painel com a vista 3D dentro do Civil com tela, sem clique nem tecla: os passos correm num timer, sem
/// comando ativo, como no uso real. NAO faz parte do plugin (ver README da pasta de cima).
/// Num desenho novo: ZZV3DMONTAR e ZZV3DROTEIRO. Termina com a linha "=== FIM" no relatorio e as fotos ao lado dele.
/// </summary>
public sealed class Painel3D
{
    private sealed record Etapa(string Nome, Action Acao, Func<bool> Pronto, int LimiteMs = 15000, Func<string>? Detalhe = null, string? Foto = null);

    private static readonly List<string> Linhas = new();
    private static readonly Queue<Etapa> Fila = new();
    private static readonly Stopwatch Relogio = new();
    private static WT.DispatcherTimer? _timer;
    private static Etapa? _etapa;
    private static int _ok, _falha;
    private static string _pasta = "";

    private static Document Doc => AcApp.DocumentManager.MdiActiveDocument;

    private static string T(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

    /// <summary>Elevacao da RUA A na estaca 160, como esta na vista.</summary>
    private static double NaVista()
    {
        if (Vista.Rede?.Relevo is not ViarioRelevo r)
            return double.NaN;
        Dictionary<string, string> nomes = ViarioSync.AxisNames(Doc.Database, r.Rede.Axes.Select(e => e.Key));
        AxisInput? a = r.Rede.Axes.FirstOrDefault(e => nomes.TryGetValue(e.Key, out string? n) && n == "RUA A");
        return a is null ? double.NaN : r.Eixo(a.Key, 160);
    }

    // ------------------------------------------------------------------
    // Roteiro
    // ------------------------------------------------------------------

    [CommandMethod("ZZV3DROTEIRO", CommandFlags.Modal)]
    public void Roteiro()
    {
        _pasta = Path.Combine(Path.GetTempPath(), "viario-3d-tela");
        Directory.CreateDirectory(_pasta);
        Fila.Clear();
        double antes = 0;
        List<double> tempos = new();

        void Envia(string comando) => Doc.SendStringToExecute(comando, true, false, false);

        Fila.Enqueue(new Etapa("Painel aberto com a vista 3D", () => ViarioPanel.Vista3DCommand(Doc), () => Pronta, Detalhe: () => $"{Estado} | {T(NaVista())}", Foto: "1-aberto"));

        // Uma via sendo desenhada: a mesma chamada que os comandos de eixo fazem a cada movimento.
        for (int i = 0; i <= 10; i++)
        {
            double y = -80 + (i * 8);
            ViarioResult? rede = null;
            Fila.Enqueue(new Etapa($"Ao vivo, ponta em y = {y:0}", () =>
            {
                List<AxisInput> eixos = new(De<List<AxisInput>>(P!, "_axes")!);
                eixos.Add(new AxisInput("__NOVO__", new GPath(new[] { Seg.Line(new V2(50, -85), new V2(56, y)) }), eixos[0].Section));
                rede = ViarioEngine.Compute(eixos, De<EngineSettings>(P!, "_engine")!);
                ViarioPanel.AoVivo(rede);
            }, () => Pronta && ReferenceEquals(Vista.Rede!.Relevo.Rede, rede), 5000, () =>
            {
                tempos.Add(Relogio.Elapsed.TotalMilliseconds);
                return $"{Relogio.ElapsedMilliseconds} ms";
            }, i == 10 ? "2-ao-vivo" : null));
        }

        Fila.Enqueue(new Etapa("Comando cancelado: volta a rede gravada", () => ViarioPanel.FimAoVivo(true), () => Pronta && ReferenceEquals(Vista.Rede!.Relevo.Rede, Rede), 5000,
            () => $"ao vivo: mediana {tempos.OrderBy(t => t).ElementAt(tempos.Count / 2):0} ms, maior {tempos.Max():0} ms"));

        // Profile e Surface mudados por comando: a vista se refaz sozinha.
        Fila.Enqueue(new Etapa("Profile novo por cima da RUA A refaz a vista", () =>
        {
            antes = NaVista();
            Envia("ZZV3DCONFERIR ");
        }, () => Pronta && Math.Abs(NaVista() - antes) > 0.1, 30000, () => $"{T(antes)} -> {T(NaVista())} | {Estado}", "3-profile"));
        Fila.Enqueue(new Etapa("PVI editada refaz a vista", () =>
        {
            antes = NaVista();
            Envia("ZZV3DSUBIR ");
        }, () => Pronta && NaVista() > antes + 0.5, 15000, () => $"{T(antes)} -> {T(NaVista())}"));
        Fila.Enqueue(new Etapa("U refaz a vista", () => Envia("_.U "), () => Pronta && Math.Abs(NaVista() - antes) < 0.005, 15000, () => $"{T(NaVista())}, esperado {T(antes)}"));

        // Raio editado no proprio 3D.
        string esquina = "";
        WC.TextBox? caixa = null;
        Fila.Enqueue(new Etapa("Raio digitado no 3D: previa", () =>
        {
            Rotulo3D raio = Vista.Rede!.Rotulos.First(r => r.Tipo == TipoRotulo.Raio);
            esquina = raio.Chave;
            Chama("EditarRaio3D", raio, new SW.Rect(120, 90, 60, 16));
            caixa = De<WC.Canvas>(P!, "_edicao3D")!.Children.OfType<WC.TextBox>().First();
            caixa.Text = "9";
        }, () => Pronta && Vista.Rede!.Relevo.Rede.Corners.Any(c => c.Key == esquina && Math.Abs(c.Radius - 9) < 0.01), 8000, () => $"caixa com foco: {caixa!.IsKeyboardFocused}", "4-raio-previa"));
        Fila.Enqueue(new Etapa("Enter grava o raio e a rede e refeita", () =>
        {
            caixa!.RaiseEvent(new WI.KeyEventArgs(WI.Keyboard.PrimaryDevice, SW.PresentationSource.FromVisual(caixa), 0, WI.Key.Enter) { RoutedEvent = WI.Keyboard.PreviewKeyDownEvent });
        }, () => Pronta && ReferenceEquals(Vista.Rede!.Relevo.Rede, Rede) && Rede.Corners.Any(c => c.Key == esquina && Math.Abs(c.Radius - 9) < 0.01), 15000,
            () => "gravado no desenho: " + (ViarioStore.LoadCornerRadii(Doc.Database).TryGetValue(esquina, out double r) ? T(r) : "nao"), "5-raio-gravado"));

        // Ligacao da intersecao pelo mesmo caminho do menu do 3D.
        string no = "";
        Fila.Enqueue(new Etapa("Ligacao All Crowns Maintained numa intersecao", () =>
        {
            NodeInfo n = Rede.Nodes[0];
            no = n.Key;
            Chama("GravarLigacao", n, LigacaoNo.Eixo);
        }, () => Pronta && Vista.Rede!.Relevo.Nos.Any(n => n.Chave == no && n.Ligacao == LigacaoNo.Eixo), 8000,
            () => "gravado no desenho: " + (ViarioStore.LoadRelevo(Doc.Database).Nos.TryGetValue(no, out NoRelevo? o) ? o.ToString() : "nao"), "6-eixo"));
        Fila.Enqueue(new Etapa("U desfaz a ligacao", () => Envia("_.U "), () => Pronta && Vista.Rede!.Relevo.Nos.Any(n => n.Chave == no && n.Ligacao == LigacaoNo.Bordo), 15000, () => Estado));

        // Troca de desenho.
        Document primeiro = Doc;
        Fila.Enqueue(new Etapa("Outro desenho, sem rede", () => AcApp.DocumentManager.Add(""), () => Doc != primeiro && Parada && Vista.Rede is null, 60000, () => Estado, "7-outro-desenho"));
        Fila.Enqueue(new Etapa("De volta ao primeiro", () => AcApp.DocumentManager.MdiActiveDocument = primeiro, () => Doc == primeiro && Pronta, 30000, () => Estado, "8-de-volta"));

        // Desenho parado nao pode ficar refazendo a vista.
        int vezes = 0;
        Rede3D? ultima = null;
        Stopwatch parado = new();
        TimeSpan cpu = TimeSpan.Zero;
        Fila.Enqueue(new Etapa("Parado 5 s: nada e refeito", () =>
        {
            ultima = Vista.Rede;
            cpu = Process.GetCurrentProcess().TotalProcessorTime;
            parado.Restart();
        }, () =>
        {
            if (!ReferenceEquals(ultima, Vista.Rede))
            {
                vezes++;
                ultima = Vista.Rede;
            }

            return vezes == 0 && parado.ElapsedMilliseconds > 5000;
        }, 8000, () => $"vista refeita {vezes} vez(es); CPU do Civil {(Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / parado.ElapsedMilliseconds * 100:0}% de um nucleo"));

        // O mesmo com o relogio deste roteiro parado: cada batida dele (200 por segundo) acorda o Idle do AutoCAD, e a
        // conta de cima mede tambem o que os modulos fazem a cada Idle. Esta mede o Civil quieto de verdade.
        bool medido = false;
        string quieto = "";
        Fila.Enqueue(new Etapa("Parado 5 s com o relogio do roteiro parado", () =>
        {
            TimeSpan antes = Process.GetCurrentProcess().TotalProcessorTime;
            Stopwatch relogio = Stopwatch.StartNew();
            _timer!.Stop();
            WT.DispatcherTimer volta = new() { Interval = TimeSpan.FromSeconds(5) };
            volta.Tick += (_, _) =>
            {
                volta.Stop();
                quieto = $"CPU do Civil {(Process.GetCurrentProcess().TotalProcessorTime - antes).TotalMilliseconds / relogio.ElapsedMilliseconds * 100:0}% de um nucleo em {relogio.ElapsedMilliseconds} ms";
                medido = true;
                _timer.Start();
            };
            volta.Start();
        }, () => medido, 12000, () => quieto + "; " + CustoDoIdle()));

        _timer = new WT.DispatcherTimer(TimeSpan.FromMilliseconds(5), WT.DispatcherPriority.Background, Passo, WT.Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    /// <summary>Quanto custa uma volta do Idle do Viario com o desenho parado (media de 200 voltas).</summary>
    private static string CustoDoIdle()
    {
        try
        {
            MethodInfo idle = typeof(ViarioSync).GetMethod("OnIdle", BindingFlags.Static | BindingFlags.NonPublic)!;
            object?[] argumentos = { null, EventArgs.Empty };
            Stopwatch relogio = Stopwatch.StartNew();
            for (int i = 0; i < 200; i++)
                idle.Invoke(null, argumentos);
            return $"uma volta do Idle do Viario custa {(relogio.Elapsed.TotalMilliseconds / 200).ToString("0.000", CultureInfo.InvariantCulture)} ms";
        }
        catch (System.Exception ex)
        {
            return "Idle do Viario nao medido: " + (ex is TargetInvocationException { InnerException: System.Exception de } ? de.Message : ex.Message);
        }
    }

    private static void Passo(object? sender, EventArgs e)
    {
        try
        {
            if (_etapa is Etapa atual)
            {
                bool pronto = atual.Pronto();
                if (!pronto && Relogio.ElapsedMilliseconds < atual.LimiteMs)
                    return;
                long tempo = Relogio.ElapsedMilliseconds;
                Resultado(atual.Nome, pronto, $"{tempo} ms" + (atual.Detalhe is null ? "" : " | " + atual.Detalhe()));
                if (atual.Foto is not null)
                    Foto(_pasta, atual.Foto);
            }

            _etapa = null;
            if (Fila.Count == 0)
            {
                Terminar();
                return;
            }

            _etapa = Fila.Dequeue();
            Relogio.Restart();
            _etapa.Acao();
        }
        catch (System.Exception ex)
        {
            Resultado(_etapa?.Nome ?? "roteiro", false, "excecao: " + (ex is TargetInvocationException { InnerException: System.Exception de } ? de : ex));
            _etapa = null;
        }
    }

    private static void Resultado(string nome, bool certo, string detalhe)
    {
        if (certo) _ok++; else _falha++;
        Linhas.Add($"{(certo ? "OK   " : "FALHA")} {nome} | {detalhe}");
        File.WriteAllLines(Path.Combine(_pasta, "relatorio.txt"), Linhas);
    }

    private static void Terminar()
    {
        _timer?.Stop();
        Linhas.Add($"=== FIM | OK {_ok} | FALHA {_falha} | {DateTime.Now:HH:mm:ss}");
        File.WriteAllLines(Path.Combine(_pasta, "relatorio.txt"), Linhas);
        Doc.Editor.WriteMessage($"\n=== FIM | OK {_ok} | FALHA {_falha} | {_pasta}\n");
        Arraste.Sair();
    }
}
