using System;
using Autodesk.AutoCAD.ApplicationServices;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WS = System.Windows.Shapes;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Corte transversal no painel: a secao tipo em edicao e, ao lado da planta, o corte medido na estaca do
/// cursor (no desenho ou na propria planta). O desenho cotado vem pronto de <see cref="PerfilDesenho"/>.
/// </summary>
internal sealed partial class ViarioPanel
{
    private static bool _corteLigado = !ReadPreferences().TryGetValue("corte", out string? corte) || corte != "0";

    private WC.Grid _monitor = new();
    private WC.Border _bordaPlanta = new();
    private WC.Border _bordaCorte = new();
    private WC.GridSplitter _divisor = new();
    private WC.CheckBox _caixaCorte = new();
    private VistaPerfil _vistaCorte = new();

    /// <summary>Por cima da planta: a linha do corte, movida sem redesenhar a rede.</summary>
    private WC.Canvas _marca = new();
    private bool? _ladoALado;

    // Estaca do corte (fica a ultima quando o cursor sai da via).
    private string? _corteEixo;
    private double _corteS;
    private PerfilVia? _cortePerfil;
    private double _corteZoom = 1, _corteCentro;
    private SW.Point? _corteArrasto;
    private bool _cortePendente;

    /// <summary>C3DVIARIOCORTE: abre o painel com o corte ao vivo ligado.</summary>
    public static void CorteCommand(Document doc)
    {
        ShowPanel();
        if (_instance is null)
            return;
        if (!_corteLigado)
        {
            _instance._caixaCorte.IsChecked = true;
            _instance.LigarCorte(true);
        }

        _instance.Say("Passe o cursor sobre uma via, no desenho ou na planta.");
    }

    // ------------------------------------------------------------------
    // Monitor: planta | corte
    // ------------------------------------------------------------------

    private SW.UIElement MontarMonitor()
    {
        _marca = new WC.Canvas { IsHitTestVisible = false, ClipToBounds = true };
        WC.Grid planta = new();
        planta.Children.Add(_graphic);
        planta.Children.Add(_marca);
        _bordaPlanta = new WC.Border { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1), Child = planta };
        _bordaPlanta.SizeChanged += (_, _) => Dispatcher.BeginInvoke(new Action(() => _render?.Invoke()), System.Windows.Threading.DispatcherPriority.Loaded);

        _vistaCorte = new VistaPerfil { ClipToBounds = true };
        _vistaCorte.SizeChanged += (_, _) => AgendarCorte();
        _vistaCorte.MouseWheel += OnCorteWheel;
        _vistaCorte.MouseMove += OnCorteMouseMove;
        _vistaCorte.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                EnquadrarCorte();
                return;
            }

            _corteArrasto = e.GetPosition(_vistaCorte);
            _vistaCorte.CaptureMouse();
        };
        _vistaCorte.MouseLeftButtonUp += (_, _) =>
        {
            _corteArrasto = null;
            _vistaCorte.ReleaseMouseCapture();
        };
        _vistaCorte.MouseRightButtonUp += (_, e) =>
        {
            OpenCorteMenu();
            e.Handled = true;
        };
        _bordaCorte = new WC.Border { BorderBrush = T.Line, BorderThickness = new SW.Thickness(1), Background = GraphicBack, Child = _vistaCorte };
        _divisor = new WC.GridSplitter { Background = T.Back, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext };

        _monitor = new WC.Grid { Margin = new SW.Thickness(4, 0, 4, 0) };
        _monitor.Children.Add(_bordaPlanta);
        _monitor.Children.Add(_divisor);
        _monitor.Children.Add(_bordaCorte);
        _monitor.SizeChanged += (_, _) => ArrumarMonitor();
        _ladoALado = null;
        ArrumarMonitor();
        return _monitor;
    }

    /// <summary>Corte ao lado da planta; com a vista alta (tela cheia), embaixo dela.</summary>
    private void ArrumarMonitor(bool refazer = false)
    {
        bool lado = _monitor.ActualHeight < 1 || _monitor.ActualWidth > _monitor.ActualHeight * 1.9;
        if (!refazer && _ladoALado == lado)
            return;
        _ladoALado = lado;

        _monitor.ColumnDefinitions.Clear();
        _monitor.RowDefinitions.Clear();
        _divisor.Visibility = _bordaCorte.Visibility = _corteLigado ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        int c = 0, r = 0;
        if (_corteLigado)
        {
            SW.GridLength[] partes = { new(1, SW.GridUnitType.Star), new(5), new(1, SW.GridUnitType.Star) };
            foreach (SW.GridLength p in partes)
            {
                if (lado)
                    _monitor.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = p, MinWidth = p.IsStar ? 160 : 0 });
                else
                    _monitor.RowDefinitions.Add(new WC.RowDefinition { Height = p, MinHeight = p.IsStar ? 120 : 0 });
            }

            _divisor.ResizeDirection = lado ? WC.GridResizeDirection.Columns : WC.GridResizeDirection.Rows;
            _divisor.Width = lado ? 5 : double.NaN;
            _divisor.Height = lado ? double.NaN : 5;
            _divisor.HorizontalAlignment = SW.HorizontalAlignment.Stretch;
            _divisor.VerticalAlignment = SW.VerticalAlignment.Stretch;
            c = lado ? 1 : 0;
            r = lado ? 0 : 1;
        }

        WC.Grid.SetColumn(_divisor, c);
        WC.Grid.SetRow(_divisor, r);
        WC.Grid.SetColumn(_bordaCorte, 2 * c);
        WC.Grid.SetRow(_bordaCorte, 2 * r);
    }

    private void LigarCorte(bool ligado)
    {
        _corteLigado = ligado;
        WritePreference("corte", ligado ? "1" : "0");
        ArrumarMonitor(refazer: true);
        AcompanharCursor();
        RefazerCorte();
    }

    /// <summary>Com o corte ligado, o cursor do desenho tambem escolhe a estaca.</summary>
    private void AcompanharCursor()
    {
        if (_corteLigado)
            ViarioCorteAoVivo.Ligar(CorteNoDesenho);
        else
            ViarioCorteAoVivo.Desligar();
    }

    // ------------------------------------------------------------------
    // Estaca do corte
    // ------------------------------------------------------------------

    private (V2 De, V2 Ate)? CorteNoDesenho(Document doc, V2 ponto, double margem) =>
        ReferenceEquals(doc, AcApp.DocumentManager.MdiActiveDocument) && CorteEm(ponto, margem) ? LinhaDoCorte() : null;

    /// <summary>Passa o corte para a via debaixo do ponto; fora das vias, fica o ultimo.</summary>
    private bool CorteEm(V2 ponto, double margem)
    {
        if (!_corteLigado || ViarioCorte.NoPonto(_axes, ponto, _corteEixo, margem) is not { } onde)
            return false;
        if (_cortePerfil is null || onde.Eixo.Key != _corteEixo || Math.Abs(onde.S - _corteS) > 0.004)
        {
            _corteEixo = onde.Eixo.Key;
            _corteS = onde.S;
            _cortePerfil = ViarioCorte.NaEstaca(onde.Eixo, onde.S, IndiceDeLinhas.De(_result));
            AgendarCorte();
        }

        return true;
    }

    /// <summary>Rede relida: o corte e medido de novo na mesma estaca.</summary>
    private void RefazerCorte()
    {
        AxisInput? a = _corteEixo is not null && _axisIndex.TryGetValue(_corteEixo, out int i) ? _axes[i] : null;
        if (a is null)
            _corteEixo = null;
        _corteS = a is null ? 0.0 : Math.Min(_corteS, a.Path.Length);
        _cortePerfil = a is null || !_corteLigado ? null : ViarioCorte.NaEstaca(a, _corteS, IndiceDeLinhas.De(_result));
        AgendarCorte();
    }

    /// <summary>Do bordo esquerdo ao direito da via, com 1 m de sobra.</summary>
    private (V2 De, V2 Ate)? LinhaDoCorte()
    {
        if (_cortePerfil is null || _corteEixo is null || !_axisIndex.TryGetValue(_corteEixo, out int i))
            return null;
        GPath path = _axes[i].Path;
        V2 p = path.PointAt(_corteS), n = path.TangentAt(_corteS).Unit().Left;
        return (p + (n * (_cortePerfil.Esquerda + 1.0)), p - (n * (_cortePerfil.Direita + 1.0)));
    }

    // ------------------------------------------------------------------
    // Desenho
    // ------------------------------------------------------------------

    private void AgendarCorte()
    {
        if (_cortePendente)
            return;
        _cortePendente = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _cortePendente = false;
            DesenharCorte();
        }), System.Windows.Threading.DispatcherPriority.Render);
    }

    private void DesenharCorte()
    {
        MarcarCorte();
        double w = _vistaCorte.ActualWidth, h = _vistaCorte.ActualHeight;
        if (!_corteLigado || w < 60 || h < 60)
            return;
        if (_cortePerfil is null || _corteEixo is null)
        {
            _vistaCorte.Mostrar(null, "Passe o cursor sobre uma via, no desenho ou na planta.");
            return;
        }

        PerfilVia p = _cortePerfil;
        string texto = $"ESTACA {Estaca(_corteS, true)}   {AxisLabel(_corteEixo).ToUpperInvariant()}   {p.Secao.Name.ToUpperInvariant()} [{p.Secao.Id}]" +
                       (p.AbertoEsquerda || p.AbertoDireita ? "" : $"   LARGURA {N(p.Total)} m") +
                       (_stale ? "   REDE PENDENTE" : "");
        _vistaCorte.Mostrar(PerfilDesenho.Montar(p, w, h, Opcoes(texto, _corteZoom, _corteCentro)));
    }

    private PerfilOpcoes Opcoes(string cabecalho, double zoom, double centro) => new()
    {
        Grade = _showGrid, Eixo = _showAxes, Titulo = Show("titulo"), Nomes = Show("componentes"), Cotas = Show("cotas"),
        Cabecalho = cabecalho, Zoom = zoom, Centro = centro
    };

    /// <summary>Linha do corte por cima da planta, com a estaca.</summary>
    private void MarcarCorte()
    {
        _marca.Children.Clear();
        if (!_corteLigado || _sectionView || _vScale <= 0 || LinhaDoCorte() is not (V2 de, V2 ate))
            return;

        SW.Point a = ToScreen(de), b = ToScreen(ate);
        double comprimento = Math.Max(Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y))), 1e-6);
        if (comprimento < 24)
        {
            // Via fina na tela: a marca continua visivel.
            double mx = (a.X + b.X) / 2.0, my = (a.Y + b.Y) / 2.0, f = 12.0 / comprimento;
            (a, b) = (new SW.Point(mx + ((a.X - b.X) * f), my + ((a.Y - b.Y) * f)), new SW.Point(mx + ((b.X - a.X) * f), my + ((b.Y - a.Y) * f)));
        }

        _marca.Children.Add(new WS.Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = HighlightBrush, StrokeThickness = 1.8 });
        SW.Point alto = a.Y < b.Y ? a : b;
        _marca.Children.Add(Mono(Estaca(_corteS, true), 10, HighlightBrush).At(alto.X + 5, alto.Y - 13));
    }

    /// <summary>Secao tipo (a que esta sendo editada nas propriedades) na vista grafica.</summary>
    private void RenderSection(RoadSection s)
    {
        _graphic.Children.Clear();
        double w = _graphic.ActualWidth, h = _graphic.ActualHeight;
        if (w < 60 || h < 60)
            return;

        int n = QuantasFaixas(s);
        string texto = $"SEÇÃO TIPO  {s.Name.ToUpperInvariant()} [{s.Id}]   {s.Tipo.ToUpperInvariant()}   " +
                       $"{n} FAIXA{(n == 1 ? "" : "S")}   {N(s.Velocidade)} km/h   R ESQ. {N(s.Raio)} m   LARGURA {N(s.TotalWidth)} m";
        PerfilDesenho d = PerfilDesenho.Montar(ViarioCorte.Nominal(s), w, h, Opcoes(texto, _zoom, _pan.X));
        VistaPerfil vista = new() { Width = w, Height = h };
        vista.Mostrar(d);
        _graphic.Children.Add(vista);

        // Roda e arrasto valem tambem aqui (so na horizontal): a vista guarda escala e centro.
        _vScale = d.Escala;
        _vCx = d.Centro;
        _vCy = 0;
        _vOx = w / 2.0;
        _vOy = h / 2.0;
        _vW = w;
        _vH = h;
        _graphicInfo.Text = "Corte transversal, offsets em m (esquerda negativa); sem escala vertical";
        _sectionView = true;
        MarcarCorte();
    }

    /// <summary>Faixas de carros e onibus da secao.</summary>
    private static int QuantasFaixas(RoadSection s) => s.PorFaixas ? s.Faixas : s.FaixasPorSentido * 2;

    // ------------------------------------------------------------------
    // Cursor na vista do corte
    // ------------------------------------------------------------------

    private void EnquadrarCorte()
    {
        _corteZoom = 1;
        _corteCentro = 0;
        DesenharCorte();
    }

    private void OnCorteWheel(object sender, WI.MouseWheelEventArgs e)
    {
        if (_vistaCorte.Desenho is not PerfilDesenho antes)
            return;
        double x = e.GetPosition(_vistaCorte).X, alvo = antes.Afastamento(x);
        _corteZoom = Math.Clamp(_corteZoom * (e.Delta > 0 ? 1.25 : 0.8), 0.2, 50);
        DesenharCorte();
        if (_vistaCorte.Desenho is PerfilDesenho depois)
            _corteCentro += alvo - depois.Afastamento(x);
        DesenharCorte();
    }

    private void OnCorteMouseMove(object sender, WI.MouseEventArgs e)
    {
        if (_vistaCorte.Desenho is not PerfilDesenho d)
            return;
        double x = e.GetPosition(_vistaCorte).X;
        _coords.Text = $"offset {d.Afastamento(x),8:0.000} m";
        if (_corteArrasto is not SW.Point de || e.LeftButton != WI.MouseButtonState.Pressed)
            return;
        _corteCentro -= (x - de.X) / d.Escala;
        _corteArrasto = e.GetPosition(_vistaCorte);
        DesenharCorte();
    }

    private void OpenCorteMenu()
    {
        AxisInput? a = _corteEixo is not null && _axisIndex.TryGetValue(_corteEixo, out int i) ? _axes[i] : null;
        WC.ContextMenu menu = new() { PlacementTarget = _vistaCorte };
        WC.MenuItem faixas = new() { Header = "Faixas...", FontWeight = SW.FontWeights.Bold, IsEnabled = a is not null };
        faixas.Click += (_, _) => EditarFaixas(a!.Section, a);
        menu.Items.Add(faixas);
        WC.MenuItem zoom = new() { Header = "Zoom no desenho", IsEnabled = a is not null };
        zoom.Click += (_, _) =>
        {
            V2 p = a!.Path.PointAt(_corteS);
            double raio = Math.Max(20.0, a.Section.TotalWidth);
            ZoomTo(new Box2(p.X - raio, p.Y - raio, p.X + raio, p.Y + raio));
        };
        menu.Items.Add(zoom);
        menu.Items.Add(new WC.Separator());
        WC.MenuItem enquadrar = new() { Header = "Enquadrar corte" };
        enquadrar.Click += (_, _) => EnquadrarCorte();
        menu.Items.Add(enquadrar);
        menu.IsOpen = true;
    }

    // ------------------------------------------------------------------
    // Secao por faixas
    // ------------------------------------------------------------------

    /// <summary>Janela de faixas da secao; com a via escolhida, pode mudar so ela.</summary>
    private void EditarFaixas(RoadSection s, AxisInput? eixo)
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null || ViarioFaixasCommands.Perguntar(doc.Database, s, eixo, _axes, _sections) is not { } resultado)
            return;

        string feito = "";
        Edit("Secao gravada.", db => feito = ViarioFaixasCommands.Gravar(db, resultado, eixo, _sections));
        if (feito.Length > 0)
            Say(feito);
    }

    /// <summary>Volta a pista em faixas iguais (a largura total fica).</summary>
    private void VoltarFaixasIguais(RoadSection basis)
    {
        RoadSection s = basis.Clone();
        s.FaixasIguais();
        Edit("Secao com faixas iguais: " + s.Name, db =>
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            ViarioStore.SaveSection(tr, db, s);
            tr.Commit();
        });
    }
}
