using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Autodesk.AutoCAD.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Vista 3D no painel: a rede com elevacoes, refeita a cada mudanca e tambem enquanto um eixo e desenhado ou
/// arrastado. A malha e montada em segundo plano; em rede grande, so a regiao que aparece.
/// </summary>
internal sealed partial class ViarioPanel
{
    /// <summary>Ate aqui a rede entra inteira na vista; acima, so a regiao em volta do que se olha.</summary>
    private const int NosDeUmaVez = 60;
    private const double MetrosDeUmaVez = 10000.0;

    /// <summary>Maior lado da regiao montada, parada e durante a edicao (m).</summary>
    private const double RegiaoParada = 900.0, RegiaoAoVivo = 400.0;

    private static readonly (string Key, string Title, bool Padrao)[] Itens3D =
    {
        ("nome", "Nomes dos eixos", true),
        ("raio", "Raios", true),
        ("elevacao", "Elevacoes", true),
        ("rampa", "Rampas", true),
        ("caimento", "Caimentos", true),
        ("pb", "Ponto baixo", true),
        ("sinal", "Sinalizacao horizontal", true),
        ("curvas", "Contours", false),
        ("malha", "Triangles", false)
    };

    private static bool _3dLigado = !ReadPreferences().TryGetValue("3d", out string? ligado) || ligado != "0";
    private static bool _3dPerspectiva = !ReadPreferences().TryGetValue("3d.perspective", out string? persp) || persp != "0";
    private static readonly HashSet<string> _3dItens = LerItens3D();

    private WC.CheckBox _caixa3D = new();
    private WC.Border _borda3D = new();
    private Vista3D _vista3D = new();

    /// <summary>Por cima da vista: a caixa de editar o raio.</summary>
    private WC.Canvas _edicao3D = new();
    private double _3dExagero = 1.0;

    /// <summary>Greide de cada via, lido do desenho (nulo = sem leitura ainda).</summary>
    private Func<AxisInput, Greide?>? _greideDe;
    private string _greideMarca = "", _greideOrigem = "";
    private ViarioRelevoFonte? _fonte;

    /// <summary>Estado do desenho na ultima leitura das elevacoes.</summary>
    private (int, int, int) _fonteVista;
    private RelevoOpcoes _relevoOpcoes = new();

    /// <summary>Alem da regiao montada, ate onde os greides sao lidos numa rede grande (m).</summary>
    private const double FolgaDaLeitura = 500.0;

    /// <summary>Refaz as linhas de elevacao da ficha aberta quando a vista fica pronta.</summary>
    private Action? _fichaRelevo;

    /// <summary>Ponto da rede sob o cursor no 3D.</summary>
    private V2? _sob3D;

    /// <summary>Via principal que cada intersecao teria sem opcao gravada.</summary>
    private (ViarioResult Rede, ViarioRelevo Relevo)? _automatico;

    private sealed record Pedido3D(ViarioResult Rede, string Relevo, string Cena, Box2? Janela);

    private Pedido3D? _pronto3D;
    private bool _pendente3D, _ocupado3D, _outra3D, _enquadrar3D = true;

    /// <summary>Muda quando o desenho ativo muda: o que ainda estiver sendo montado para o outro nao vale.</summary>
    private int _vez3D;

    /// <summary>Rede da edicao em andamento (eixo sendo desenhado ou arrastado) e a do quadro anterior.</summary>
    private ViarioResult? _aoVivo, _antes3D;
    private string? _seguido3D;
    private WT.DispatcherTimer? _fimAoVivo;

    /// <summary>Caixa que a planta esta enquadrando.</summary>
    private Box2? _foco;
    private string _focoLinha = "";

    private static HashSet<string> LerItens3D() =>
        ReadPreferences().TryGetValue("3d.mostrar", out string? lista)
            ? new HashSet<string>(lista.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(Itens3D.Where(i => i.Padrao).Select(i => i.Key), StringComparer.OrdinalIgnoreCase);

    /// <summary>C3DVIARIO3D: abre o painel com a vista 3D ligada.</summary>
    public static void Vista3DCommand(Document doc)
    {
        ShowPanel();
        if (_instance is null)
            return;
        if (!_3dLigado)
        {
            _instance._caixa3D.IsChecked = true;
            _instance.Ligar3D(true);
        }

        _instance.Agendar3D(enquadrar: true);
        _instance.Say("Desenhe ou arraste um eixo: o cruzamento aparece em 3D durante a edicao.");
    }

    // ------------------------------------------------------------------
    // Montagem da tela
    // ------------------------------------------------------------------

    private WC.Border MontarVista3D()
    {
        Navegacao3D antes = _vista3D.Camera;
        _vista3D = new Vista3D();
        _vista3D.Camera.Copiar(antes);
        _vista3D.Camera.Perspectiva = _3dPerspectiva;
        _vista3D.Tipos = TiposNa3D();
        _vista3D.SizeChanged += (_, _) => Agendar3D();
        _vista3D.Parou += () => Agendar3D();
        _vista3D.DoisCliques += () => Agendar3D(enquadrar: true);
        _vista3D.RaioClicado += EditarRaio3D;
        _vista3D.Passou += Passou3D;
        _vista3D.MouseRightButtonUp += (_, e) =>
        {
            AbrirMenu3D();
            e.Handled = true;
        };
        _edicao3D = new WC.Canvas { ClipToBounds = true };
        WC.Grid grade = new();
        grade.Children.Add(_vista3D);
        grade.Children.Add(_edicao3D);
        _pronto3D = null;
        return _borda3D = new WC.Border { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1), Background = GraphicBack, Child = grade };
    }

    private void Ligar3D(bool ligado)
    {
        _3dLigado = ligado;
        WritePreference("3d", ligado ? "1" : "0");
        FecharEdicao3D();
        ArrumarMonitor(refazer: true);
        Agendar3D();
    }

    private static HashSet<TipoRotulo> TiposNa3D()
    {
        HashSet<TipoRotulo> tipos = new();
        foreach ((string chave, TipoRotulo tipo) in new[]
                 {
                     ("nome", TipoRotulo.Nome), ("raio", TipoRotulo.Raio), ("elevacao", TipoRotulo.Elevacao), ("rampa", TipoRotulo.Rampa), ("caimento", TipoRotulo.Caimento),
                     ("pb", TipoRotulo.PontoBaixo)
                 })
        {
            if (_3dItens.Contains(chave))
                tipos.Add(tipo);
        }

        return tipos;
    }

    // ------------------------------------------------------------------
    // Edicao ao vivo
    // ------------------------------------------------------------------

    /// <summary>
    /// Rede com a mudanca em andamento (eixo sendo desenhado ou arrastado, raio, modelo): a vista 3D acompanha. Vale a
    /// ultima; as que chegam enquanto uma e montada sao puladas.
    /// </summary>
    public static void AoVivo(ViarioResult rede)
    {
        ViarioPanel? painel = _instance;
        if (painel is null || !_3dLigado || !painel.IsVisible || painel.WindowState == SW.WindowState.Minimized)
            return;
        painel._fimAoVivo?.Stop();
        painel._aoVivo = rede;
        painel.Agendar3D();
    }

    /// <summary>
    /// O comando terminou. A rede gravada costuma chegar logo depois (e o painel a mostra direto, sem piscar a
    /// antiga); se nao chegar, a vista volta para ela.
    /// </summary>
    public static void FimAoVivo(bool cancelado)
    {
        ViarioPanel? painel = _instance;
        if (painel?._aoVivo is null)
            return;
        if (cancelado)
        {
            painel.LargarAoVivo();
            painel.Agendar3D();
            return;
        }

        if (painel._fimAoVivo is null)
        {
            painel._fimAoVivo = new WT.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            painel._fimAoVivo.Tick += (_, _) =>
            {
                painel.LargarAoVivo();
                painel.Agendar3D();
            };
        }

        painel._fimAoVivo.Stop();
        painel._fimAoVivo.Start();
    }

    private void LargarAoVivo()
    {
        _fimAoVivo?.Stop();
        _aoVivo = null;
        _antes3D = null;
        _seguido3D = null;
    }

    // ------------------------------------------------------------------
    // Montagem da rede
    // ------------------------------------------------------------------

    private void Agendar3D(bool enquadrar = false)
    {
        _enquadrar3D |= enquadrar;
        if (!_3dLigado || _pendente3D)
            return;
        _pendente3D = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _pendente3D = false;
            Montar3D();
        }), WT.DispatcherPriority.Render);
    }

    /// <summary>Esquece o que foi montado e volta a enquadrar (outro desenho).</summary>
    private void Limpar3D()
    {
        _vez3D++;
        _pronto3D = null;
        _enquadrar3D = true;
        _greideDe = null;
        _greideMarca = "";
        _fonte = null;
        _automatico = null;
        _sob3D = null;
        LargarAoVivo();
        FecharEdicao3D();
        _vista3D.Mostrar(null, "", "");
    }

    private void Montar3D()
    {
        if (!_3dLigado || _vista3D.ActualWidth < 40 || _vista3D.ActualHeight < 40)
            return;
        ViarioResult rede = _aoVivo ?? _result;
        if (rede.Axes.Count == 0)
        {
            _pronto3D = null;
            _vista3D.Mostrar(null, "Sem eixos na rede.", "");
            return;
        }

        // A camera para esta rede (numa copia): dela sai a regiao a montar.
        bool aoVivo = _aoVivo is not null;
        Navegacao3D camera = _vista3D.Camera.Clone();
        Posicionar(camera, rede, aoVivo, null);
        Box2? janela = null;
        if (rede.Nodes.Count > (aoVivo ? NosDeUmaVez / 3 : NosDeUmaVez) || rede.Axes.Sum(a => a.Path.Length) > (aoVivo ? MetrosDeUmaVez / 3 : MetrosDeUmaVez))
        {
            double lado = (aoVivo ? RegiaoAoVivo : RegiaoParada) / 2.0;
            Box2 regiao = Dentro(camera.Alcance(_vista3D.Aspecto), Box2.Empty.Add(camera.Alvo).Inflate(lado));
            janela = _pronto3D is not null && ReferenceEquals(_pronto3D.Rede, rede) && (_pronto3D.Janela is not Box2 j || Contem(j, regiao))
                ? _pronto3D.Janela
                : regiao.Inflate(aoVivo ? 20.0 : 80.0);
        }

        OpcoesCena cena = new()
        {
            Malha = _3dItens.Contains("malha"), Curvas = _3dItens.Contains("curvas"), Sinalizacao = _3dItens.Contains("sinal"), Exagero = _3dExagero,
            Intervalo = _3dItens.Contains("curvas") ? NiceStep(Math.Clamp(camera.Altura * 0.0012, 0.01, 10.0)) : 0
        };
        if (_ocupado3D)
        {
            _outra3D = true;
            return;
        }

        // Os greides saem do desenho, aqui (em rede grande, so os da regiao); o resto e conta e vai para outra thread.
        LerDoDesenho(rede);
        Dictionary<string, Greide> greides = new();
        if (_greideDe is not null)
        {
            foreach (AxisInput a in janela is Box2 perto ? rede.Axes.Where(a => a.Path.Bounds().Intersects(perto.Inflate(aoVivo ? 100.0 : FolgaDaLeitura))) : rede.Axes)
            {
                if (_greideDe(a) is Greide g)
                    greides[a.Key] = g;
            }

            // O que ja foi lido em outras regioes entra tambem: a rede inteira so muda quando ha algo novo.
            if (janela is not null && _fonte is not null)
            {
                foreach (AxisInput a in rede.Axes.Where(a => !greides.ContainsKey(a.Key)))
                {
                    if (_fonte.JaLido(a) is Greide g)
                        greides[a.Key] = g;
                }
            }
        }

        SignageOptions sinalizacao = _signage.Clone();
        string marcaCena = string.Create(CultureInfo.InvariantCulture, $"{cena.Malha}|{cena.Curvas}|{cena.Intervalo}|{cena.Sinalizacao}|{cena.Exagero}|") +
                           (cena.Sinalizacao ? string.Join(";", SignageLabels.Select(l => typeof(SignageOptions).GetProperty(l.Prop)!.GetValue(sinalizacao))) : "");
        Pedido3D pedido = new(rede, $"{_greideMarca}|{greides.Count}|{_relevoOpcoes.Marca()}", marcaCena, janela);
        if (pedido == _pronto3D)
        {
            if (_enquadrar3D && _vista3D.Rede is not null)
            {
                Posicionar(_vista3D.Camera, rede, aoVivo, _vista3D.Rede.Relevo);
                _enquadrar3D = false;
                _vista3D.Agendar();
            }

            return;
        }

        RelevoOpcoes opcoes = _relevoOpcoes;
        Dictionary<string, string> nomes = rede.Axes.ToDictionary(a => a.Key, a => _axisIndex.ContainsKey(a.Key) ? AxisLabel(a.Key) : "");
        Rede3D? pronta = _pronto3D is not null && ReferenceEquals(_pronto3D.Rede, rede) && _pronto3D.Relevo == pedido.Relevo ? _vista3D.Rede : null;
        bool mesmaMalha = pronta is not null && _pronto3D!.Janela.Equals(janela);
        int vez = _vez3D;
        _ocupado3D = true;
        Task.Run(() =>
        {
            Stopwatch relogio = Stopwatch.StartNew();
            Rede3D? nova = mesmaMalha
                ? pronta!.Recompor(cena, sinalizacao)
                : Rede3D.Montar(pronta?.Relevo ?? ViarioRelevo.Calcular(rede, greides, opcoes), cena, sinalizacao, janela, k => nomes[k]);
            return (nova, relogio.ElapsedMilliseconds);
        }).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => Pronta3D(t, pedido, vez, aoVivo)), WT.DispatcherPriority.Render), TaskScheduler.Default);
    }

    /// <summary>Poe a leitura do desenho em dia: Surface escolhida e o que mudou desde a ultima vez.</summary>
    private void LerDoDesenho(ViarioResult rede)
    {
        if (AcApp.DocumentManager?.MdiActiveDocument is not Document doc)
            return;
        try
        {
            _fonte = ViarioRelevoFonte.Para(doc.Database);
            _fonte.Conferir(_relevoOpcoes.Superficie, rede.Axes);
            _fonteVista = _fonte.Estado;
            (_greideDe, _greideMarca, _greideOrigem) = (_fonte.De, _fonte.Marca, _fonte.Surface);
        }
        catch (Exception ex)
        {
            PluginLog.Erro("Viario", "Leitura das elevacoes", ex);
            _greideDe = null;
        }
    }

    /// <summary>Fim de comando ou desenho parado: Profile, alinhamento ou Surface que mudou refaz o 3D.</summary>
    public static void ConferirRelevo()
    {
        ViarioPanel? painel = _instance;
        if (painel?._fonte is not ViarioRelevoFonte fonte || !_3dLigado || painel._aoVivo is not null || !painel.IsVisible || fonte.Estado == painel._fonteVista)
            return;

        // Cada mudanca pede uma vez so: se a vista nao puder ser refeita agora, o desenho parado nao insiste.
        painel._fonteVista = fonte.Estado;
        painel.Agendar3D();
    }

    private void Pronta3D(Task<(Rede3D? Rede, long Tempo)> tarefa, Pedido3D pedido, int vez, bool aoVivo)
    {
        _ocupado3D = false;
        bool outra = _outra3D;
        _outra3D = false;
        try
        {
            if (vez != _vez3D || !_3dLigado)
                return;
            if (tarefa.Exception is AggregateException erro)
            {
                PluginLog.Erro("Viario", "Vista 3D", erro.GetBaseException());
                _pronto3D = pedido;
                _vista3D.Mostrar(null, "Falha ao montar a vista 3D (veja o log, Ctrl+Shift+L).", "");
                return;
            }

            (Rede3D? rede, long tempo) = tarefa.Result;
            _pronto3D = pedido;
            if (rede is null)
            {
                _vista3D.Mostrar(null, "Nenhuma via nesta regiao.", "");
                return;
            }

            if (tempo > 1500)
                PluginLog.Tempo("Viario", $"Vista 3D: {tempo} ms, {pedido.Rede.Nodes.Count} intersecoes, {rede.Cena.Cores.Count} triangulos");

            // Outras elevacoes (Surface ligada, greide mudado): a camera sobe ou desce junto com o que esta olhando.
            if (_vista3D.Rede is Rede3D antes && !ReferenceEquals(antes.Relevo, rede.Relevo))
                _vista3D.Camera.Elevacao += ElevacaoPerto(rede.Relevo, _vista3D.Camera.Alvo) - ElevacaoPerto(antes.Relevo, _vista3D.Camera.Alvo);

            // Uma edicao que ja acabou nao puxa mais a camera.
            if (aoVivo == (_aoVivo is not null))
            {
                Posicionar(_vista3D.Camera, pedido.Rede, aoVivo, rede.Relevo);
                if (aoVivo)
                {
                    _seguido3D = Seguido(_vista3D.Camera, pedido.Rede) is int no ? pedido.Rede.Nodes[no].Key : null;
                    _antes3D = pedido.Rede;
                }
                else
                {
                    _enquadrar3D = false;
                }
            }

            _vista3D.Mostrar(rede, "", Estado3D(rede), aoVivo);
            Destacar3D();
            if (!aoVivo)
                _fichaRelevo?.Invoke();
        }
        finally
        {
            if (outra)
                Agendar3D();
        }
    }

    private static Box2 Dentro(Box2 a, Box2 limite) =>
        new(Math.Max(a.MinX, limite.MinX), Math.Max(a.MinY, limite.MinY), Math.Min(a.MaxX, limite.MaxX), Math.Min(a.MaxY, limite.MaxY));

    private static bool Contem(Box2 fora, Box2 dentro) =>
        dentro.MinX >= fora.MinX && dentro.MaxX <= fora.MaxX && dentro.MinY >= fora.MinY && dentro.MaxY <= fora.MaxY;

    /// <summary>De onde vieram as elevacoes, numa linha.</summary>
    private string Estado3D(Rede3D rede)
    {
        ViarioRelevo relevo = rede.Relevo;
        if (!relevo.TemElevacao)
            return "Rede plana: sem Profile nem Surface" + (_stale ? "   |   rede pendente" : "");
        int profile = 0, surface = 0, resto = 0;
        foreach (AxisInput a in relevo.Rede.Axes.Where(a => rede.Janela is not Box2 j || a.Path.Bounds().Intersects(j)))
        {
            switch (relevo.GreideDe(a.Key).Fonte)
            {
                case FonteGreide.Civil: profile++; break;
                case FonteGreide.Terreno: surface++; break;
                default: resto++; break;
            }
        }

        List<(string Nome, int Vias)> partes = new() { ("Profile", profile), ("Surface " + _greideOrigem, surface), ("vias vizinhas", resto) };
        partes.RemoveAll(p => p.Vias == 0);
        return "Elevacoes: " + (partes.Count == 1 ? partes[0].Nome : string.Join(", ", partes.Select(p => $"{p.Nome} em {p.Vias}"))) +
               (_3dExagero > 1.01 ? $"   |   vertical {N(_3dExagero)}x" : "") + (_stale ? "   |   rede pendente" : "");
    }

    // ------------------------------------------------------------------
    // Camera
    // ------------------------------------------------------------------

    /// <summary>
    /// Poe a camera onde a rede pede: durante a edicao, atras da intersecao que nasce ou muda; senao, no item
    /// escolhido, so quando ele troca. Fora disso a vista fica como o usuario deixou.
    /// </summary>
    private void Posicionar(Navegacao3D camera, ViarioResult rede, bool aoVivo, ViarioRelevo? relevo)
    {
        if (!aoVivo)
        {
            if (_enquadrar3D)
                Enquadrar(camera, AlvoDaVista(rede), relevo);
            return;
        }

        if (Seguido(camera, rede) is not int no)
        {
            if (_enquadrar3D)
                Enquadrar(camera, AlvoDaVista(rede), relevo);
            return;
        }

        Box2 caixa = Foco3D.Caixa(rede, no);
        double tamanho = Math.Max(caixa.MaxX - caixa.MinX, caixa.MaxY - caixa.MinY);
        int w = (int)Math.Max(_vista3D.ActualWidth, 1), h = (int)Math.Max(_vista3D.ActualHeight, 1);
        V2 p = rede.Nodes[no].Point;
        if (camera.NaTela(p, camera.Elevacao, w, h) is not (double x, double y) || x < -0.3 * w || x > 1.3 * w || y < -0.3 * h || y > 1.3 * h ||
            camera.Altura > 6.0 * tamanho || camera.Altura < 0.25 * tamanho)
        {
            Enquadrar(camera, caixa, relevo);
            return;
        }

        // Ja aparece: a vista so anda quando a intersecao sai do meio dela.
        double cx = Math.Clamp(x, 0.3 * w, 0.7 * w), cy = Math.Clamp(y, 0.35 * h, 0.7 * h);
        if (Math.Abs(cx - x) > 0.5 || Math.Abs(cy - y) > 0.5)
            camera.Mover(x, y, cx, cy, w, h);
    }

    private int? Seguido(Navegacao3D camera, ViarioResult rede)
    {
        int? no = Foco3D.Mudou(_antes3D ?? _result, rede, camera.Alvo, soNova: true);
        if (no is null && _seguido3D is not null)
        {
            int i = rede.Nodes.FindIndex(n => n.Key == _seguido3D);
            if (i >= 0)
                no = i;
        }

        return no ?? (_antes3D is null ? null : Foco3D.Mudou(_antes3D, rede, camera.Alvo));
    }

    /// <summary>
    /// O que enquadrar: o item escolhido na lista (de uma via comprida, a intersecao mais perto do meio dela; a planta
    /// ja mostra a via toda). Sem item, a rede toda ou, se ela e grande, a intersecao mais perto do que esta na tela
    /// do desenho.
    /// </summary>
    private Box2 AlvoDaVista(ViarioResult rede)
    {
        const double perto = 160.0;
        static double Lado(Box2 b) => Math.Max(b.MaxX - b.MinX, b.MaxY - b.MinY);
        Box2 Em(V2 p, IEnumerable<int> nos, double folga)
        {
            int no = nos.DefaultIfEmpty(-1).MinBy(k => k < 0 ? 0 : V2.Dist(rede.Nodes[k].Point, p));
            return no < 0 ? Box2.Empty.Add(p).Inflate(40.0) : Foco3D.Caixa(rede, no).Inflate(folga);
        }

        switch (_current?.Data)
        {
            case NodeInfo n when rede.Nodes.FindIndex(x => x.Key == n.Key) is int i and >= 0:
                return Foco3D.Caixa(rede, i);
            case CornerInfo { Arc: Seg arco }:
                return arco.Bounds().Inflate(8.0);
            case AxisInput a when _category == "EIXOS" && Lado(a.Path.Bounds()) > perto:
                return Em(a.Path.PointAt(a.Path.Length / 2.0), Enumerable.Range(0, rede.Nodes.Count).Where(k => rede.Nodes[k].AxisKeys.Contains(a.Key)), 8.0);
        }

        if (_foco is Box2 foco && !foco.IsEmpty && Lado(foco) <= 2.0 * perto)
            return foco;
        Box2 tudo = Box2.Empty;
        foreach (AxisInput a in rede.Axes)
            tudo = tudo.Union(a.Path.Bounds());
        if (Lado(tudo) <= perto)
            return tudo;
        V2 meio = VistaDoDesenho() is Box2 v && v.Intersects(tudo) ? Centro(v) : Centro(tudo);
        return Em(meio, Enumerable.Range(0, rede.Nodes.Count), 8.0);
    }

    private static V2 Centro(Box2 b) => new((b.MinX + b.MaxX) / 2.0, (b.MinY + b.MaxY) / 2.0);

    /// <summary>O que aparece na tela do desenho (so em vista de cima, no Model).</summary>
    private static Box2? VistaDoDesenho()
    {
        try
        {
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc is null || !doc.Database.TileMode)
                return null;
            using AcadDb.ViewTableRecord v = doc.Editor.GetCurrentView();
            if (!v.ViewDirection.IsParallelTo(Autodesk.AutoCAD.Geometry.Vector3d.ZAxis))
                return null;
            Autodesk.AutoCAD.Geometry.Point2d c = v.CenterPoint.RotateBy(-v.ViewTwist, Autodesk.AutoCAD.Geometry.Point2d.Origin);
            double x = c.X + v.Target.X, y = c.Y + v.Target.Y;
            return new Box2(x - (v.Width / 2), y - (v.Height / 2), x + (v.Width / 2), y + (v.Height / 2));
        }
        catch
        {
            return null;
        }
    }

    private void Enquadrar(Navegacao3D camera, Box2 caixa, ViarioRelevo? relevo)
    {
        double min = double.MaxValue, max = double.MinValue;
        if (relevo is { TemElevacao: true })
        {
            foreach (AxisInput a in relevo.Rede.Axes.Where(a => a.Path.Bounds().Intersects(caixa)))
            {
                for (double s = 0; s <= a.Path.Length; s += 10.0)
                {
                    V2 p = a.Path.PointAt(s);
                    if (p.X < caixa.MinX || p.X > caixa.MaxX || p.Y < caixa.MinY || p.Y > caixa.MaxY)
                        continue;
                    double z = relevo.Eixo(a.Key, s);
                    min = Math.Min(min, z);
                    max = Math.Max(max, z);
                }
            }
        }

        if (min > max)
            min = max = relevo is null ? camera.Elevacao : 0.0;
        camera.Enquadrar(caixa, min, max, _vista3D.Aspecto, _3dExagero);
    }

    /// <summary>Elevacao do eixo mais perto de um ponto.</summary>
    private static double ElevacaoPerto(ViarioRelevo relevo, V2 p)
    {
        double menor = double.MaxValue, z = 0;
        if (!relevo.TemElevacao)
            return z;
        foreach (AxisInput a in relevo.Rede.Axes)
        {
            Box2 b = a.Path.Bounds();
            double dx = Math.Max(Math.Max(b.MinX - p.X, p.X - b.MaxX), 0.0), dy = Math.Max(Math.Max(b.MinY - p.Y, p.Y - b.MaxY), 0.0);
            if (Math.Sqrt((dx * dx) + (dy * dy)) >= menor)
                continue;
            (double s, _, double dist) = a.Path.Project(p);
            if (dist < menor)
                (menor, z) = (dist, relevo.Eixo(a.Key, s));
        }

        return z;
    }

    /// <summary>Clique na planta: o 3D vai para aquele lugar (na intersecao mais perto, se houver uma ali).</summary>
    private void Levar3D(V2 p)
    {
        if (!_3dLigado || _vista3D.Rede is not Rede3D rede)
            return;
        ViarioResult r = rede.Relevo.Rede;
        int no = Enumerable.Range(0, r.Nodes.Count).DefaultIfEmpty(-1).MinBy(k => k < 0 ? 0 : V2.Dist(r.Nodes[k].Point, p));
        if (no >= 0 && V2.Dist(r.Nodes[no].Point, p) < 25.0)
        {
            Enquadrar(_vista3D.Camera, Foco3D.Caixa(r, no), rede.Relevo);
        }
        else
        {
            _vista3D.Camera.Alvo = p;
            _vista3D.Camera.Altura = Math.Min(_vista3D.Camera.Altura, 80.0);
            _vista3D.Camera.Elevacao = ElevacaoPerto(rede.Relevo, p);
        }

        _vista3D.Agendar();
        Agendar3D();
    }

    // ------------------------------------------------------------------
    // Cursor e destaques
    // ------------------------------------------------------------------

    private void Passou3D((V2 P, double Z, string Material)? onde)
    {
        _sob3D = onde?.P ?? _sob3D;
        if (onde is not (V2 p, double z, string material))
        {
            _coords.Text = "";
            return;
        }

        bool elevacao = _vista3D.Rede?.Relevo.TemElevacao == true;
        _coords.Text = $"{material}   E {p.X:0.000}   N {p.Y:0.000}" + (elevacao ? $"   Elev. {z:0.000}" : "");
        if (_aoVivo is null)
            CorteEm(p, 0.5);
    }

    /// <summary>Linha do corte e item escolhido, deitados na rede.</summary>
    private void Destacar3D()
    {
        if (!_3dLigado || _vista3D.Rede is not Rede3D rede)
            return;
        List<Destaque3D> lista = new();
        if (_aoVivo is null)
        {
            switch (_current?.Data)
            {
                case CornerInfo c:
                    foreach (VoltaVertical v in rede.Relevo.Voltas.Where(v => v.Volta.Key == c.Key && v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Seg is not null &&
                                                                             V2.Dist(rede.Relevo.Rede.Nodes[v.Volta.Node].Point, c.Node) < 0.5))
                    {
                        lista.Add(new Destaque3D(Enumerable.Range(0, 25)
                            .Select(i => (v.Volta.Seg!.PointAt(i / 24.0), v.Em(i / 24.0) + v.Altura(i / 24.0))).ToList(), 2.4));
                    }

                    break;
                case AxisInput a when rede.Relevo.Rede.Axes.Any(x => x.Key == a.Key):
                    Box2 alcance = _vista3D.Camera.Alcance(_vista3D.Aspecto);
                    int n = (int)Math.Clamp(a.Path.Length / 2.0, 2, 1500);
                    lista.Add(new Destaque3D(Enumerable.Range(0, n + 1).Select(i => a.Path.Length * i / n)
                        .Select(s => (P: a.Path.PointAt(s), S: s)).Where(x => alcance.Intersects(Box2.Empty.Add(x.P)))
                        .Select(x => (x.P, rede.Malha.Elevacao(x.P) ?? rede.Relevo.Eixo(a.Key, x.S))).ToList(), 1.6));
                    break;
            }

            if (_corteLigado && LinhaDoCorte() is (V2 de, V2 ate))
            {
                List<(V2, double)> pontos = new();
                for (int i = 0; i <= 60; i++)
                {
                    V2 p = de + ((ate - de) * (i / 60.0));
                    if (rede.Malha.Elevacao(p) is double z)
                        pontos.Add((p, z));
                }

                lista.Add(new Destaque3D(pontos, 2.0));
            }
        }

        _vista3D.Destacar(lista);
    }

    // ------------------------------------------------------------------
    // Raio editado no 3D
    // ------------------------------------------------------------------

    private void EditarRaio3D(Rotulo3D rotulo, SW.Rect area)
    {
        FecharEdicao3D();
        CornerInfo? c = _result.Corners.FirstOrDefault(x => x.Key == rotulo.Chave && x.Arc is Seg a && a.Bounds().Inflate(3.0).Intersects(Box2.Empty.Add(rotulo.P)))
            ?? _result.Corners.FirstOrDefault(x => x.Key == rotulo.Chave);
        if (c is null)
            return;
        if (_engine.SlipLanes.ContainsKey(c.Key))
        {
            Say("Esquina com faixa livre: o raio dela se muda na categoria Elementos.");
            return;
        }

        double atual = c.Requested > 0 ? c.Requested : c.Radius;
        _vista3D.Editando = c.Key;
        _vista3D.InvalidateVisual();
        WC.TextBox caixa = new()
        {
            Text = N(atual), Width = 54, Padding = new SW.Thickness(3, 1, 3, 1), Background = T.Input, Foreground = T.Text, BorderBrush = HighlightBrush,
            CaretBrush = T.Text, FontFamily = MonoFont, ToolTip = "Raio na face do meio-fio (m). Enter grava, Esc cancela, a roda do mouse muda de 0,5 em 0,5 m."
        };

        double? Valor() => double.TryParse(caixa.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v is >= 0 and <= 500 ? v : null;

        bool fechada = false;
        void Fechar()
        {
            if (fechada)
                return;
            fechada = true;
            FecharEdicao3D();
            if (_aoVivo is not null)
            {
                LargarAoVivo();
                Agendar3D();
            }
        }

        caixa.TextChanged += (_, _) =>
        {
            if (!fechada && Valor() is double v)
                PreviaDoRaio(c, v);
        };
        caixa.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            caixa.Text = N(Math.Max(0.5, Math.Round(((Valor() ?? atual) + (e.Delta > 0 ? 0.5 : -0.5)) * 2.0) / 2.0));
            caixa.SelectAll();
        };
        caixa.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == WI.Key.Escape)
            {
                e.Handled = true;
                Fechar();
            }
            else if (e.Key == WI.Key.Enter)
            {
                e.Handled = true;
                if (Valor() is not double v)
                {
                    Say("Raio invalido.");
                    return;
                }

                // A previa fica na tela ate a rede gravada chegar.
                fechada = true;
                FecharEdicao3D();
                if (Math.Abs(v - atual) > 1e-6)
                    SetCornerRadius(c, v);
                else
                {
                    LargarAoVivo();
                    Agendar3D();
                }
            }
        };
        caixa.LostKeyboardFocus += (_, _) => Fechar();

        double x = Math.Clamp(area.X - 4, 2, Math.Max(2, _vista3D.ActualWidth - 60)), y = Math.Clamp(area.Y - 2, 2, Math.Max(2, _vista3D.ActualHeight - 26));
        _edicao3D.Children.Add(caixa.At(x, y));
        caixa.Focus();
        WI.Keyboard.Focus(caixa);
        caixa.SelectAll();
    }

    private void FecharEdicao3D()
    {
        _edicao3D.Children.Clear();
        if (_vista3D.Editando is null)
            return;
        _vista3D.Editando = null;
        _vista3D.InvalidateVisual();
    }

    private void PreviaDoRaio(CornerInfo c, double raio)
    {
        try
        {
            EngineSettings opcoes = _engine.Clone();
            opcoes.CornerRadius[c.Key] = raio;
            AoVivo(ViarioEngine.Compute(ViarioPreview.Near(_axes, c.Corner), opcoes));
        }
        catch (Exception ex)
        {
            PluginLog.Erro("Viario", "Previa do raio no 3D", ex);
        }
    }

    // ------------------------------------------------------------------
    // Menu
    // ------------------------------------------------------------------

    private void AbrirMenu3D()
    {
        WC.ContextMenu menu = new() { PlacementTarget = _vista3D };

        WC.MenuItem Item(string texto, Action acao, bool marcavel = false, bool marcado = false)
        {
            WC.MenuItem mi = new() { Header = texto, IsCheckable = marcavel, IsChecked = marcado, StaysOpenOnClick = marcavel };
            mi.Click += (_, _) => acao();
            return mi;
        }

        WC.MenuItem Lista(string texto, IEnumerable<(string Texto, bool Marcado, Action Acao)> itens)
        {
            WC.MenuItem mi = new() { Header = texto };
            foreach ((string t, bool marcado, Action acao) in itens)
            {
                WC.MenuItem filho = Item(t, acao, true, marcado);
                filho.StaysOpenOnClick = false;
                mi.Items.Add(filho);
            }

            return mi;
        }

        // A intersecao sob o cursor: a escolha que muda o cruzamento fica a um clique.
        if (NoSobOCursor() is NodeInfo no)
        {
            NoRelevo opcao = OpcaoDoNo(no);
            List<string> eixos = no.AxisKeys.Distinct().ToList();
            menu.Items.Add(new WC.MenuItem { Header = string.Join(" x ", eixos.Select(AxisLabel)), IsEnabled = false });
            menu.Items.Add(Lista("Via principal", new[] { "" }.Concat(eixos).Select(k => (k.Length == 0 ? NomeAutomatica(no) : AxisLabel(k), k == opcao.Principal, (Action)(() => GravarPrincipal(no, k))))));
            menu.Items.Add(Lista("Ligacao", OpcoesDeLigacao(true).Select(l => (l.Texto, l.Valor == opcao.Ligacao, (Action)(() => GravarLigacao(no, l.Valor))))));
            menu.Items.Add(Item("Ver na lista", () =>
            {
                SelectCategory("NOS");
                if (_list.Items.OfType<Row>().FirstOrDefault(r => r.Data is NodeInfo n && n.Key == no.Key) is Row linha)
                {
                    _list.SelectedItem = linha;
                    _list.ScrollIntoView(linha);
                }
            }));
            menu.Items.Add(new WC.Separator());
        }

        WC.MenuItem enquadrar = Item("Enquadrar", () => Agendar3D(enquadrar: true));
        enquadrar.FontWeight = SW.FontWeights.Bold;
        menu.Items.Add(enquadrar);
        menu.Items.Add(Item("Zoom no desenho", () =>
        {
            Navegacao3D c = _vista3D.Camera;
            ZoomTo(Box2.Empty.Add(c.Alvo).Inflate(Math.Max(c.Altura * 0.6, 10.0)));
        }));
        menu.Items.Add(new WC.Separator());

        void Vista(string nome, double giro, double inclinacao) => menu.Items.Add(Item(nome, () =>
        {
            _vista3D.Camera.Giro = giro * Math.PI / 180.0;
            _vista3D.Camera.Inclinacao = inclinacao * Math.PI / 180.0;
            _vista3D.Agendar();
            Agendar3D();
        }));

        Vista("Top", 0, 90);
        Vista("SW Isometric", -45, 35.264);
        Vista("SE Isometric", 45, 35.264);
        Vista("NE Isometric", 135, 35.264);
        Vista("NW Isometric", -135, 35.264);
        WC.MenuItem perspectiva = Item("Perspective", () =>
        {
            _3dPerspectiva = !_3dPerspectiva;
            WritePreference("3d.perspective", _3dPerspectiva ? "1" : "0");
            _vista3D.Camera.Perspectiva = _3dPerspectiva;
            _vista3D.Agendar();
        }, true, _3dPerspectiva);
        menu.Items.Add(perspectiva);
        menu.Items.Add(new WC.Separator());

        foreach ((string chave, string titulo, _) in Itens3D)
        {
            WC.MenuItem mi = Item(titulo, () => { }, true, _3dItens.Contains(chave));
            mi.Click += (_, _) =>
            {
                if (mi.IsChecked)
                    _3dItens.Add(chave);
                else
                    _3dItens.Remove(chave);
                WritePreference("3d.mostrar", string.Join(",", _3dItens));
                _vista3D.Tipos = TiposNa3D();
                _vista3D.Agendar();
                Agendar3D();
            };
            menu.Items.Add(mi);
        }

        menu.Items.Add(new WC.Separator());
        WC.MenuItem exagero = new() { Header = "Vertical exaggeration" };
        foreach (double k in new[] { 1.0, 2.0, 5.0, 10.0 })
            exagero.Items.Add(Item(N(k), () =>
            {
                _3dExagero = k;
                Agendar3D();
            }, true, Math.Abs(_3dExagero - k) < 0.01));
        menu.Items.Add(exagero);
        menu.Items.Add(Lista("Surface do terreno", Superficies().Select(x => (x.Texto, x.Valor == _relevoOpcoes.Superficie, (Action)(() => GravarSurface(x.Valor, x.Texto))))));
        bool gravada = AcApp.DocumentManager.MdiActiveDocument is Document doc && ViarioCivilRelevo.TemSurface(doc.Database);
        menu.Items.Add(Item(gravada ? "Surface da rede no Civil..." : "Gravar Surface da rede no Civil", () => SendSurface(gravada)));
        menu.IsOpen = true;
    }

    private NodeInfo? NoSobOCursor()
    {
        if (_sob3D is not V2 p || _aoVivo is not null || _result.Nodes.Count == 0)
            return null;
        NodeInfo no = _result.Nodes.MinBy(n => V2.Dist(n.Point, p))!;
        return V2.Dist(no.Point, p) < 30.0 ? no : null;
    }

    // ------------------------------------------------------------------
    // Opcoes de elevacao: por intersecao e da rede
    // ------------------------------------------------------------------

    private const string DicaLigacao =
        "Primary Road Crown Maintained: a secundaria chega no bordo da pista da principal, que passa inteira pela intersecao.\n" +
        "All Crowns Maintained: a secundaria chega no eixo (crown) da principal.";

    private static string NomeDaLigacao(LigacaoNo l) => l == LigacaoNo.Eixo ? "All Crowns Maintained" : "Primary Road Crown Maintained";

    private IEnumerable<(string Texto, LigacaoNo Valor)> OpcoesDeLigacao(bool comPadrao)
    {
        if (comPadrao)
            yield return ("padrao: " + NomeDaLigacao(_relevoOpcoes.Ligacao), LigacaoNo.Padrao);
        yield return (NomeDaLigacao(LigacaoNo.Bordo), LigacaoNo.Bordo);
        yield return (NomeDaLigacao(LigacaoNo.Eixo), LigacaoNo.Eixo);
    }

    /// <summary>Surfaces que podem servir de terreno, com a automatica e nenhuma.</summary>
    private List<(string Texto, string Valor)> Superficies()
    {
        List<(string, string)> lista = new() { ("automatica" + (_relevoOpcoes.Superficie.Length == 0 && _greideOrigem.Length > 0 ? ": " + _greideOrigem : ""), "") };
        if (AcApp.DocumentManager?.MdiActiveDocument is Document doc)
            lista.AddRange(ViarioRelevoFonte.Nomes(doc.Database).Select(n => (n, n)));
        lista.Add(("nenhuma", RelevoOpcoes.SemSuperficie));
        return lista;
    }

    private NoRelevo OpcaoDoNo(NodeInfo no) => _relevoOpcoes.Nos.TryGetValue(no.Key, out NoRelevo? n) ? n : new NoRelevo("", LigacaoNo.Padrao);

    private string NomeAutomatica(NodeInfo no)
    {
        // A escolha automatica nao depende das elevacoes: sai da rede plana.
        if (_automatico is not (ViarioResult rede, ViarioRelevo) || !ReferenceEquals(rede, _result))
            _automatico = (_result, ViarioRelevo.Calcular(_result, null, new RelevoOpcoes()));
        return _automatico.Value.Relevo.Nos.FirstOrDefault(v => v.Chave == no.Key) is NoVertical v ? "automatica: " + AxisLabel(v.Principal) : "automatica";
    }

    private void GravarPrincipal(NodeInfo no, string eixo) =>
        GravarNo(no, o => o with { Principal = eixo }, "Via principal: " + (eixo.Length == 0 ? NomeAutomatica(no) : AxisLabel(eixo)));

    private void GravarLigacao(NodeInfo no, LigacaoNo ligacao) =>
        GravarNo(no, o => o with { Ligacao = ligacao }, "Ligacao: " + OpcoesDeLigacao(true).First(l => l.Valor == ligacao).Texto);

    private void GravarNo(NodeInfo no, Func<NoRelevo, NoRelevo> muda, string oque) => GravarRelevo(oque, op =>
    {
        NoRelevo novo = muda(op.Nos.TryGetValue(no.Key, out NoRelevo? n) ? n : new NoRelevo("", LigacaoNo.Padrao));
        op.Nos.Remove(no.Key);
        if (!novo.Vazio)
            op.Nos[no.Key] = novo;
    });

    private void GravarSurface(string nome, string texto) => GravarRelevo("Surface do terreno: " + texto, op => op.Superficie = nome);

    /// <summary>Grava as opcoes no desenho. A planta nao muda; a vista 3D, os perfis amarrados e a Surface da rede sao refeitos.</summary>
    private void GravarRelevo(string oque, Action<RelevoOpcoes> muda) => Edit(oque, db =>
    {
        RelevoOpcoes op = ViarioStore.LoadRelevo(db);
        muda(op);

        // Intersecoes de eixos que nao existem mais saem.
        foreach (string chave in op.Nos.Keys.Where(k => !k.Split('#')[0].Split('|').All(_axisIndex.ContainsKey)).ToList())
            op.Nos.Remove(chave);
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        ViarioStore.SaveRelevo(tr, db, op);
        tr.Commit();
    }, regenerate: false, relevo: true);

    /// <summary>Ficha da intersecao: via principal, ligacao e como cada via chega.</summary>
    private void FichaDoNo(NodeInfo nd)
    {
        Category("Elevacoes");
        NoRelevo opcao = OpcaoDoNo(nd);
        ChoiceProp("NoPrincipal", "Via principal", new[] { "" }.Concat(nd.AxisKeys.Distinct()).Select(k => (k.Length == 0 ? NomeAutomatica(nd) : AxisLabel(k), k)),
            opcao.Principal, () => GravarPrincipal(nd, Text("NoPrincipal"))).ToolTip = "O greide e o caimento dela passam direto; as outras se ajustam para chegar nela.";
        ChoiceProp("NoLigacao", "Ligacao das secundarias", OpcoesDeLigacao(true).Select(l => (l.Texto, l.Valor.ToString())), opcao.Ligacao.ToString(),
            () => GravarLigacao(nd, Enum.Parse<LigacaoNo>(Text("NoLigacao")))).ToolTip = DicaLigacao;

        LinhasDeElevacao(() => ElevacoesDoNo(nd));
    }

    /// <summary>Ficha do eixo: de onde veio o greide, elevacoes das pontas e a maior rampa.</summary>
    private void FichaDoEixo(AxisInput a)
    {
        Category("Elevacoes");
        LinhasDeElevacao(() => ElevacoesDoEixo(a));
    }

    /// <summary>Linhas que so se sabem com a vista 3D pronta, e mudam com ela.</summary>
    private void LinhasDeElevacao(Func<IEnumerable<(string Rotulo, string Valor)>> quais)
    {
        WC.StackPanel linhas = new();
        _props.Children.Add(linhas);
        _fichaRelevo = () =>
        {
            linhas.Children.Clear();
            foreach ((string rotulo, string valor) in quais())
                linhas.Children.Add(TextRow(rotulo, valor));
        };
        _fichaRelevo();
    }

    private IEnumerable<(string Rotulo, string Valor)> ElevacoesDoEixo(AxisInput a)
    {
        if (!_3dLigado || _vista3D.Rede?.Relevo is not ViarioRelevo relevo || !ReferenceEquals(relevo.Rede, _result) || relevo.Rede.Axes.All(x => x.Key != a.Key))
        {
            yield return ("Greide", _3dLigado ? "-" : "ligue a caixa 3D");
            yield break;
        }

        Greide g = relevo.GreideDe(a.Key);
        yield return ("Greide", g.Fonte switch
        {
            FonteGreide.Civil => "Profile" + (_fonte?.ProfileDe(a) is (_, string nome) ? " " + nome : ""),
            FonteGreide.Terreno => "Surface " + _greideOrigem,
            FonteGreide.Vizinhos => "vias vizinhas",
            _ => "sem Profile nem Surface"
        });
        if (!relevo.TemElevacao)
            yield break;

        double maior = 0, onde = 0, passo = Math.Max(a.Path.Length / 2000.0, 2.0);
        for (double s = 0; s + passo <= a.Path.Length; s += passo)
        {
            double rampa = (relevo.Eixo(a.Key, s + passo) - relevo.Eixo(a.Key, s)) / passo;
            if (Math.Abs(rampa) > Math.Abs(maior))
                (maior, onde) = (rampa, s + (passo / 2.0));
        }

        yield return ("Elevacao nas pontas", $"{N(relevo.Eixo(a.Key, 0), 3)} ; {N(relevo.Eixo(a.Key, a.Path.Length), 3)}");
        yield return ("Maior rampa", $"{N(maior * 100.0, 1)}% na estaca {Estaca(onde, true)}");
    }

    private IEnumerable<(string Rotulo, string Valor)> ElevacoesDoNo(NodeInfo nd)
    {
        if (!_3dLigado || _vista3D.Rede?.Relevo is not { TemElevacao: true } relevo || !ReferenceEquals(relevo.Rede, _result) ||
            relevo.Nos.FirstOrDefault(v => v.Chave == nd.Key) is not NoVertical no)
        {
            yield break;
        }

        AxisInput principal = relevo.Rede.Axes.First(a => a.Key == no.Principal);
        yield return ("Elevacao no eixo", N(relevo.Eixo(no.Principal, principal.Path.Project(no.Ponto).S), 3));
        foreach (Amarracao a in no.Amarracoes)
        {
            GPath path = relevo.Rede.Axes.First(x => x.Key == a.Eixo).Path;
            double rampa = relevo.RampaDeChegada(a) * 100.0;
            yield return ($"{AxisLabel(a.Eixo)}, lado {Rumo(path.TangentAt(a.Estaca) * a.Sentido)}",
                $"{N(a.Elevacao, 3)}, rampa {N(Math.Abs(rampa), 1)}%" + (Math.Abs(rampa) < 0.05 ? "" : rampa > 0 ? " (desce para a principal)" : " (desce da principal)") +
                (relevo.GreideDe(a.Eixo).Proprio && Math.Abs(a.Ajuste) >= 0.005 ? $", greide ajustado {(a.Ajuste > 0 ? "+" : "")}{N(a.Ajuste, 2)} m" : ""));
        }

        foreach (VoltaVertical v in relevo.Voltas.Where(v => v.Volta.Node == no.Indice && v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Concave))
        {
            if (v.PontoBaixo() is double u)
                yield return ("Ponto baixo", $"{N(v.Em(u), 3)} na esquina {AxisLabel(v.Volta.AxisA)} x {AxisLabel(v.Volta.AxisB)}");
        }
    }

    private static string Rumo(V2 direcao) =>
        new[] { "norte", "nordeste", "leste", "sudeste", "sul", "sudoeste", "oeste", "noroeste" }[
            ((int)Math.Round(Math.Atan2(direcao.X, direcao.Y) / (Math.PI / 4.0)) + 8) % 8];

    /// <summary>Caimentos, meio-fio e terreno da rede (na Configuracao).</summary>
    private void FichaDasElevacoes()
    {
        RelevoOpcoes op = _relevoOpcoes;
        Category("Elevacoes (C3DVIARIO3D)");
        ChoiceProp("RelevoSurface", "Surface do terreno", Superficies(), op.Superficie).ToolTip = "Usada nos eixos sem layout profile. Automatica: a que tem nome de terreno e cobre a rede.";
        EditProp("RelevoPista", "Caimento da pista (%)", N(op.Pista * 100.0)).ToolTip = "O mesmo dos perfis gerados no Civil (C3DVIARIOCIVIL).";
        EditProp("RelevoSarjeta", "Caimento da sarjeta (%)", N(op.Sarjeta * 100.0));
        EditProp("RelevoMeioFio", "Altura do meio-fio (m)", N(op.MeioFio));
        EditProp("RelevoCalcada", "Caimento da calcada (%)", N(op.Calcada * 100.0));
        EditProp("RelevoCanteiro", "Altura do canteiro e das ilhas (m)", N(op.Canteiro));
        ChoiceProp("RelevoLigacao", "Ligacao das secundarias", OpcoesDeLigacao(false).Select(l => (l.Texto, l.Valor.ToString())), op.Ligacao.ToString()).ToolTip = DicaLigacao;
        EditProp("RelevoTransicao", "Transicao do greide da secundaria (m)", N(op.Transicao)).ToolTip = "Comprimento em que a secundaria volta ao greide dela.";
    }

    /// <summary>As opcoes digitadas na Configuracao; nulo se algum valor esta errado (fica em vermelho).</summary>
    private RelevoOpcoes? LerElevacoes()
    {
        double? pista = Number("RelevoPista"), sarjeta = Number("RelevoSarjeta"), meioFio = Number("RelevoMeioFio"), calcada = Number("RelevoCalcada", -20),
            canteiro = Number("RelevoCanteiro"), transicao = Number("RelevoTransicao", 1);
        if (pista is null || sarjeta is null || meioFio is null || calcada is null || canteiro is null || transicao is null)
            return null;
        RelevoOpcoes op = _relevoOpcoes.Clone();
        op.Superficie = Text("RelevoSurface");
        op.Pista = Math.Min(pista.Value, 20.0) / 100.0;
        op.Sarjeta = Math.Min(sarjeta.Value, 50.0) / 100.0;
        op.MeioFio = Math.Min(meioFio.Value, 1.0);
        op.Calcada = Math.Min(calcada.Value, 20.0) / 100.0;
        op.Canteiro = Math.Min(canteiro.Value, 2.0);
        op.Transicao = Math.Min(transicao.Value, 500.0);
        op.Ligacao = Enum.Parse<LigacaoNo>(Text("RelevoLigacao"));
        return op;
    }
}
