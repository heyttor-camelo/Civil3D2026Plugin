using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

using SW = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>O painel aberto, para os testes com tela: o que ele guarda para si, por reflexao, e a foto dele.</summary>
internal static class PainelAberto
{
    private const BindingFlags Tudo = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static ViarioPanel? P => (ViarioPanel?)typeof(ViarioPanel).GetField("_instance", Tudo)!.GetValue(null);

    internal static T? De<T>(object alvo, string campo) => (T?)alvo.GetType().GetField(campo, Tudo)!.GetValue(alvo);

    internal static void Chama(string metodo, params object[] args) => typeof(ViarioPanel).GetMethod(metodo, Tudo)!.Invoke(P, args);

    internal static Vista3D Vista => De<Vista3D>(P!, "_vista3D")!;

    /// <summary>A rede gravada no desenho, como o painel a leu.</summary>
    internal static ViarioResult Rede => De<ViarioResult>(P!, "_result")!;

    /// <summary>A rede da previa, com uma mudanca em andamento.</summary>
    internal static ViarioResult? AoVivo => P is null ? null : De<ViarioResult>(P, "_aoVivo");

    internal static bool Parada => P is not null && !De<bool>(P, "_ocupado3D") && !De<bool>(P, "_pendente3D") && !De<bool>(P, "_outra3D");

    internal static bool Pronta => Parada && Vista.Rede is not null;

    internal static string Estado => De<string>(Vista, "_estado") + " | " + De<string>(Vista, "_aviso");

    /// <summary>A linha discreta do rodape.</summary>
    internal static string Status => De<WC.TextBlock>(P!, "_status")!.Text;

    /// <summary>Onde um ponto da rede aparece na vista 3D; nulo fora dela.</summary>
    internal static SW.Point? NaVista(V2 p, double z) =>
        ((SW.Point P, bool Visivel)?)typeof(Vista3D).GetMethod("NaVista", Tudo)!.Invoke(Vista, new object[] { p, z }) is (SW.Point q, _) ? q : null;

    /// <summary>O painel como esta na tela, em PNG (sem capturar a tela).</summary>
    internal static void Foto(string pasta, string nome)
    {
        const double k = 1.5;
        SW.FrameworkElement c = (SW.FrameworkElement)P!.Content;
        c.UpdateLayout();
        SW.Rect area = new(0, 0, c.ActualWidth, c.ActualHeight);
        WM.DrawingVisual d = new();
        using (WM.DrawingContext dc = d.RenderOpen())
        {
            dc.DrawRectangle(P.Background ?? WM.Brushes.White, null, area);
            dc.DrawRectangle(new WM.VisualBrush(c) { Stretch = WM.Stretch.None, AlignmentX = WM.AlignmentX.Left, AlignmentY = WM.AlignmentY.Top }, null, area);
        }

        WM.Imaging.RenderTargetBitmap b = new((int)(c.ActualWidth * k), (int)(c.ActualHeight * k), 96 * k, 96 * k, WM.PixelFormats.Pbgra32);
        b.Render(d);
        WM.Imaging.PngBitmapEncoder e = new();
        e.Frames.Add(WM.Imaging.BitmapFrame.Create(b));
        using FileStream f = File.Create(Path.Combine(pasta, nome + ".png"));
        e.Save(f);
    }

    /// <summary>Os itens de menu abertos neste momento.</summary>
    internal static List<WC.MenuItem> Itens()
    {
        List<WC.MenuItem> itens = new();
        void Descer(SW.DependencyObject d)
        {
            for (int i = 0; i < WM.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                SW.DependencyObject filho = WM.VisualTreeHelper.GetChild(d, i);
                if (filho is WC.MenuItem mi)
                    itens.Add(mi);
                Descer(filho);
            }
        }

        foreach (SW.PresentationSource fonte in SW.PresentationSource.CurrentSources)
        {
            if (fonte.RootVisual is { } raiz && raiz.GetType().Name == "PopupRoot")
                Descer(raiz);
        }

        return itens;
    }
}

/// <summary>
/// O mouse e o teclado de verdade, so dentro das janelas deste programa. Se o cursor aparece onde o roteiro nao o deixou,
/// alguem mexeu no mouse: o roteiro para na hora.
/// </summary>
internal static class Mao
{
    private const uint Moveu = 0x1, EsquerdoDesce = 0x2, EsquerdoSobe = 0x4, DireitoDesce = 0x8, DireitoSobe = 0x10;
    private const uint SemTamanho = 0x1, SemLugar = 0x2, SemOrdem = 0x4, SemAtivar = 0x10;

    internal const byte Enter = 0x0D, Esc = 0x1B;

    private static readonly uint Eu = (uint)Environment.ProcessId;
    private static (int X, int Y)? _deixado;
    private static bool _esquerdo, _direito;

    [StructLayout(LayoutKind.Sequential)]
    private struct Ponto
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Borda
    {
        public int Esquerda, Topo, Direita, Base;
    }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Ponto p);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Ponto p);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr janela, out uint processo);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr janela);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr janela, out Borda b);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr pai, IntPtr janela);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr janela, IntPtr depoisDe, int x, int y, int largura, int altura, uint como);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr janela, StringBuilder nome, int tamanho);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScan(char c);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint tecla, uint como);
    [DllImport("user32.dll")] private static extern void mouse_event(uint oque, int dx, int dy, uint dados, UIntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte tecla, byte codigo, uint oque, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr pai, IntPtr depoisDe, string classe, string? titulo);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr janela);
    [DllImport("user32.dll")] private static extern bool EndMenu();

    /// <summary>Por que o roteiro tem de parar; nulo enquanto esta tudo certo.</summary>
    internal static string? Motivo { get; private set; }

    internal static void Comecar()
    {
        _deixado = null;
        Motivo = null;
    }

    private static void Parar(string motivo)
    {
        Motivo ??= motivo;
        SoltarTudo();
    }

    /// <summary>Falso, e o roteiro para, quando o cursor saiu de onde foi deixado.</summary>
    internal static bool Vigiar()
    {
        if (Motivo is null && _deixado is (int x, int y) && GetCursorPos(out Ponto c) && (Math.Abs(c.X - x) > 4 || Math.Abs(c.Y - y) > 4))
            Parar($"alguem mexeu no mouse (deixado em {x},{y}, achado em {c.X},{c.Y})");
        return Motivo is null;
    }

    internal static SW.Point Onde => GetCursorPos(out Ponto c) ? new SW.Point(c.X, c.Y) : new SW.Point(0, 0);

    /// <summary>O cursor num ponto da tela (pixels), como um movimento do mouse.</summary>
    internal static void Em(SW.Point p)
    {
        if (!Vigiar())
            return;
        int x = (int)Math.Round(p.X), y = (int)Math.Round(p.Y);
        if (!SetCursorPos(x, y))
        {
            Parar("o Windows nao deixou mover o cursor (tela bloqueada?)");
            return;
        }

        _deixado = (x, y);
        mouse_event(Moveu, 0, 0, 0, UIntPtr.Zero);
    }

    internal static void Aperta()
    {
        if (!PodeClicar())
            return;
        _esquerdo = true;
        mouse_event(EsquerdoDesce, 0, 0, 0, UIntPtr.Zero);
    }

    internal static void Solta()
    {
        if (_esquerdo)
            mouse_event(EsquerdoSobe, 0, 0, 0, UIntPtr.Zero);
        _esquerdo = false;
    }

    internal static void Clica()
    {
        Aperta();
        Solta();
    }

    internal static void ClicaDireito()
    {
        if (!PodeClicar())
            return;
        _direito = true;
        mouse_event(DireitoDesce, 0, 0, 0, UIntPtr.Zero);
        mouse_event(DireitoSobe, 0, 0, 0, UIntPtr.Zero);
        _direito = false;
    }

    internal static void SoltarTudo()
    {
        Solta();
        if (_direito)
            mouse_event(DireitoSobe, 0, 0, 0, UIntPtr.Zero);
        _direito = false;
    }

    /// <summary>
    /// Antes de cada tecla, o Windows tem de deixar o roteiro por o cursor onde ele esta. Com o mouse e o teclado
    /// levados para outro computador (Mouse Without Borders) ou com a tela bloqueada ele recusa: a tecla iria parar em
    /// outro lugar, e o roteiro para.
    /// </summary>
    private static bool TecladoAqui()
    {
        if (!GetCursorPos(out Ponto c) || !SetCursorPos(c.X, c.Y) || !GetCursorPos(out Ponto d) || d.X != c.X || d.Y != c.Y)
            Parar("o Windows nao deixou conferir o cursor antes de uma tecla (mouse em outro computador ou tela bloqueada?)");
        return Motivo is null;
    }

    /// <summary>Uma tecla, para a janela que esta na frente, que tem de ser deste programa.</summary>
    internal static void Tecla(byte tecla)
    {
        if (!Vigiar() || !TecladoAqui())
            return;
        if (!Nossa(GetForegroundWindow()))
        {
            Parar("outra janela veio para a frente: " + Classe(GetForegroundWindow()));
            return;
        }

        byte codigo = (byte)MapVirtualKey(tecla, 0);
        keybd_event(tecla, codigo, 0, UIntPtr.Zero);
        keybd_event(tecla, codigo, 2, UIntPtr.Zero);
    }

    /// <summary>Algarismos e ponto, um por um.</summary>
    internal static void Escreve(string texto)
    {
        foreach (char c in texto)
            Tecla((byte)(VkKeyScan(c) & 0xFF));
    }

    private static bool PodeClicar()
    {
        if (!Vigiar())
            return false;
        IntPtr debaixo = Debaixo(Onde);
        if (Nossa(debaixo))
            return true;
        Parar("outra janela por cima: " + Classe(debaixo));
        return false;
    }

    internal static IntPtr Debaixo(SW.Point p) => WindowFromPoint(new Ponto { X = (int)Math.Round(p.X), Y = (int)Math.Round(p.Y) });

    internal static bool Dentro(IntPtr pai, IntPtr janela) => janela == pai || IsChild(pai, janela);

    /// <summary>A janela e deste programa.</summary>
    internal static bool Nossa(IntPtr janela) => janela != IntPtr.Zero && GetWindowThreadProcessId(janela, out uint processo) != 0 && processo == Eu;

    internal static string Classe(IntPtr janela)
    {
        StringBuilder nome = new(256);
        return janela == IntPtr.Zero || GetClassName(janela, nome, nome.Capacity) == 0 ? "nenhuma janela" : nome.ToString();
    }

    internal static SW.Rect Janela(IntPtr janela) =>
        GetWindowRect(janela, out Borda b) ? new SW.Rect(b.Esquerda, b.Topo, Math.Max(0, b.Direita - b.Esquerda), Math.Max(0, b.Base - b.Topo)) : SW.Rect.Empty;

    /// <summary>A janela num retangulo da tela (pixels).</summary>
    internal static void Por(IntPtr janela, SW.Rect r) => SetWindowPos(janela, IntPtr.Zero, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height, SemOrdem | SemAtivar);

    /// <summary>A janela por cima das outras, sem ficar presa na frente.</summary>
    internal static void Trazer(IntPtr janela)
    {
        SetWindowPos(janela, new IntPtr(-1), 0, 0, 0, 0, SemTamanho | SemLugar | SemAtivar);
        SetWindowPos(janela, new IntPtr(-2), 0, 0, 0, 0, SemTamanho | SemLugar | SemAtivar);
        SetForegroundWindow(janela);
    }

    internal static bool NaFrente => Nossa(GetForegroundWindow());

    /// <summary>
    /// Fecha um menu do Windows deste programa que tenha ficado aberto (o do grip, com o cursor parado em cima dele):
    /// enquanto ele esta aberto, o AutoCAD nao comeca o comando seguinte. Verdadeiro se havia um.
    /// </summary>
    internal static bool FecharMenu()
    {
        for (IntPtr j = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "#32768", null); j != IntPtr.Zero; j = FindWindowEx(IntPtr.Zero, j, "#32768", null))
        {
            if (!Nossa(j) || !IsWindowVisible(j))
                continue;
            EndMenu();
            return true;
        }

        return false;
    }
}

/// <summary>
/// As janelas deste programa que estao na tela: para ver se o Civil abriu alguma por conta propria. O Panorama (Event
/// Viewer) abre sozinho quando o Civil registra um aviso, e fica por cima do desenho.
/// </summary>
internal static class Janelas
{
    private delegate bool Cada(IntPtr janela, IntPtr dado);

    [DllImport("user32.dll")] private static extern bool EnumWindows(Cada cada, IntPtr dado);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr pai, Cada cada, IntPtr dado);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr janela);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr janela, StringBuilder texto, int tamanho);

    internal sealed record Janela(IntPtr Handle, string Titulo, string Classe, SW.Rect Lugar)
    {
        public override string ToString() => $"\"{Titulo}\" ({Classe}) em {Lugar.X:0},{Lugar.Y:0},{Lugar.Width:0},{Lugar.Height:0}";
    }

    private static string Titulo(IntPtr janela)
    {
        StringBuilder texto = new(256);
        return GetWindowText(janela, texto, texto.Capacity) > 0 ? texto.ToString() : "";
    }

    private static Janela? Vista(IntPtr h) =>
        IsWindowVisible(h) && Mao.Janela(h) is { IsEmpty: false, Width: > 1, Height: > 1 } lugar ? new Janela(h, Titulo(h), Mao.Classe(h), lugar) : null;

    /// <summary>As janelas de cima deste programa que estao visiveis.</summary>
    internal static List<Janela> DeCima()
    {
        List<Janela> lista = new();
        EnumWindows((h, _) =>
        {
            if (Mao.Nossa(h) && Vista(h) is Janela j)
                lista.Add(j);
            return true;
        }, IntPtr.Zero);
        return lista;
    }

    /// <summary>A primeira janela visivel deste programa, de cima ou dentro de outra, com este trecho no titulo.</summary>
    internal static Janela? Com(string trecho)
    {
        Janela? achada = null;
        bool Olha(IntPtr h, IntPtr dado)
        {
            if (Vista(h) is Janela j && j.Titulo.Contains(trecho, StringComparison.OrdinalIgnoreCase))
                achada = j;
            return achada is null;
        }

        foreach (Janela j in DeCima())
        {
            if (Olha(j.Handle, IntPtr.Zero))
                EnumChildWindows(j.Handle, Olha, IntPtr.Zero);
            if (achada is not null)
                break;
        }

        return achada;
    }
}

/// <summary>O que esperar antes do proximo passo; com o texto da falha, passar do limite reprova e encerra a parte.</summary>
internal sealed record Espera(Func<bool> Pronto, int LimiteMs, string? Falha = null)
{
    internal static Espera Ms(int ms)
    {
        long ate = Environment.TickCount64 + ms;
        return new Espera(() => Environment.TickCount64 >= ate, ms + 5000);
    }

    internal static Espera Ate(Func<bool> pronto, int limiteMs, string? falha = null) => new(pronto, limiteMs, falha);
}

/// <summary>
/// Toca um roteiro num timer, sem comando ativo e sem prender a tela. Cada parte e um iterador que devolve o que esperar;
/// uma parte que quebra nao impede as outras.
/// </summary>
internal static class Compasso
{
    private static readonly Queue<(string Nome, Func<IEnumerable<Espera>> Passos)> Fila = new();
    private static readonly Stopwatch DaEspera = new(), DoTodo = new();
    private static IEnumerator<Espera>? _parte;
    private static string _nome = "";
    private static Espera? _espera;
    private static WT.DispatcherTimer? _timer;
    private static Action _entrePartes = () => { };
    private static Action<string?> _fim = _ => { };
    private static int _limiteMs;
    private static bool _dentro;

    /// <summary>Chamada a cada batida (conta os quadros da vista).</summary>
    internal static Action? ACada { get; set; }

    /// <summary>Chamada no fim de cada parte, com o nome dela, antes de o bloco dela ir para o relatorio.</summary>
    internal static Action<string>? AoFechar { get; set; }

    /// <param name="entrePartes">Deixa tudo livre para a parte seguinte, tenha a anterior acabado ou quebrado.</param>
    /// <param name="fim">Recebe o motivo quando o roteiro parou antes da hora.</param>
    internal static void Tocar(IEnumerable<(string Nome, Func<IEnumerable<Espera>> Passos)> partes, int limiteMs, Action entrePartes, Action<string?> fim)
    {
        Fila.Clear();
        foreach ((string Nome, Func<IEnumerable<Espera>> Passos) p in partes)
            Fila.Enqueue(p);
        (_parte, _espera, _limiteMs, _entrePartes, _fim) = (null, null, limiteMs, entrePartes, fim);
        Mao.Comecar();
        DoTodo.Restart();
        _timer?.Stop();
        _timer = new WT.DispatcherTimer(TimeSpan.FromMilliseconds(5), WT.DispatcherPriority.Background, (_, _) => Bater(), WT.Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    private static void Bater()
    {
        if (_dentro)
            return;
        _dentro = true;
        try
        {
            if (!Mao.Vigiar() || DoTodo.ElapsedMilliseconds > _limiteMs)
            {
                Acabar(Mao.Motivo ?? $"passou de {_limiteMs / 60000} min");
                return;
            }

            ACada?.Invoke();
            if (_espera is Espera e)
            {
                bool pronto = e.Pronto();
                if (!pronto && DaEspera.ElapsedMilliseconds < e.LimiteMs)
                    return;
                _espera = null;
                if (!pronto && e.Falha is string falha)
                {
                    Teste3D.Passo(falha, false, $"nao aconteceu em {e.LimiteMs} ms");
                    FecharParte();
                    return;
                }
            }

            if (_parte is null)
            {
                if (Fila.Count == 0)
                {
                    Acabar(null);
                    return;
                }

                (_nome, Func<IEnumerable<Espera>> passos) = Fila.Dequeue();
                _parte = passos().GetEnumerator();
            }

            if (_parte.MoveNext())
            {
                _espera = _parte.Current;
                DaEspera.Restart();
            }
            else
            {
                FecharParte();
            }
        }
        catch (System.Exception ex)
        {
            Teste3D.Passo(_nome, false, "excecao: " + (ex is TargetInvocationException { InnerException: System.Exception dentro } ? dentro : ex));
            FecharParte();
        }
        finally
        {
            _dentro = false;
        }
    }

    private static void FecharParte()
    {
        Mao.SoltarTudo();
        try
        {
            _parte?.Dispose();
            AoFechar?.Invoke(_nome);
        }
        catch (System.Exception ex)
        {
            Teste3D.Passo(_nome, false, "excecao ao fechar: " + ex);
        }

        _parte = null;
        Teste3D.Gravar(_nome);
        _entrePartes();
        _espera = Espera.Ms(700);
        DaEspera.Restart();
    }

    private static void Acabar(string? motivo)
    {
        _timer?.Stop();
        Mao.SoltarTudo();
        _parte?.Dispose();
        _parte = null;
        Fila.Clear();
        _fim(motivo);
    }
}

/// <summary>Os quadros que a vista 3D mostrou durante um arraste.</summary>
internal sealed class Quadros
{
    private readonly Stopwatch _relogio = Stopwatch.StartNew();
    private readonly List<double> _quando = new();
    private object? _ultima;
    private double _fim;

    internal Quadros(object? agora) => _ultima = agora;

    internal int Quantos => _quando.Count;

    internal void Olhar(object? rede)
    {
        if (_fim > 0 || ReferenceEquals(rede, _ultima))
            return;
        _ultima = rede;
        _quando.Add(_relogio.Elapsed.TotalMilliseconds);
    }

    internal void Parar() => _fim = _relogio.Elapsed.TotalMilliseconds;

    public override string ToString()
    {
        double fim = _fim > 0 ? _fim : _relogio.Elapsed.TotalMilliseconds;
        double maior = _quando.Prepend(0).Zip(_quando, (a, b) => b - a).DefaultIfEmpty(0).Max();
        return $"{_quando.Count} quadros no 3D em {fim:0} ms, maior espera {maior:0} ms";
    }
}
