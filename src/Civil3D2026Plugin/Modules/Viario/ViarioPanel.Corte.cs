using System;
using System.Collections.Generic;
using System.Linq;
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
    private WC.GridSplitter _divisor = new(), _divisor2 = new();
    private WC.CheckBox _caixaCorte = new();
    private VistaPerfil _vistaCorte = new();

    /// <summary>Por cima da planta: a linha do corte, movida sem redesenhar a rede.</summary>
    private WC.Canvas _marca = new();
    private Arranjo? _arranjo;

    /// <summary>Como as vistas dividem o monitor: em colunas, em linhas ou o 3D ao lado das outras duas.</summary>
    private enum Arranjo
    {
        Colunas,
        Linhas,
        Misto
    }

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
    // Monitor: planta | 3D | corte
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
        _divisor2 = new WC.GridSplitter { Background = T.Back, ResizeBehavior = WC.GridResizeBehavior.PreviousAndNext };

        _monitor = new WC.Grid { Margin = new SW.Thickness(4, 0, 4, 0) };
        foreach (SW.UIElement e in new SW.UIElement[] { _bordaPlanta, _divisor, MontarVista3D(), _divisor2, _bordaCorte })
            _monitor.Children.Add(e);
        _monitor.SizeChanged += (_, _) => ArrumarMonitor();
        _arranjo = null;
        ArrumarMonitor();
        return _monitor;
    }

    /// <summary>
    /// Divide o monitor entre as vistas ligadas. Baixo e largo, uma ao lado da outra; com espaco (tela cheia), o 3D
    /// fica grande ao lado da planta e do corte.
    /// </summary>
    private void ArrumarMonitor(bool refazer = false)
    {
        double w = _monitor.ActualWidth, h = _monitor.ActualHeight;
        bool largo = h < 1 || w > h * 1.9;
        Arranjo arranjo = _3dLigado && _corteLigado
            ? w > h * 1.1 && h > 420 ? Arranjo.Misto : largo ? Arranjo.Colunas : Arranjo.Linhas
            : largo || (_3dLigado && w > h * 1.1) ? Arranjo.Colunas : Arranjo.Linhas;
        if (!refazer && _arranjo == arranjo)
            return;
        _arranjo = arranjo;

        _monitor.ColumnDefinitions.Clear();
        _monitor.RowDefinitions.Clear();
        foreach (SW.UIElement e in _monitor.Children)
        {
            WC.Grid.SetColumn(e, 0);
            WC.Grid.SetRow(e, 0);
            WC.Grid.SetRowSpan(e, 1);
        }

        _borda3D.Visibility = _3dLigado ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _bordaCorte.Visibility = _corteLigado ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _divisor.Visibility = _3dLigado || _corteLigado ? SW.Visibility.Visible : SW.Visibility.Collapsed;
        _divisor2.Visibility = _3dLigado && _corteLigado ? SW.Visibility.Visible : SW.Visibility.Collapsed;

        void Coluna(double parte) => _monitor.ColumnDefinitions.Add(new WC.ColumnDefinition
        {
            Width = parte > 0 ? new SW.GridLength(parte, SW.GridUnitType.Star) : new SW.GridLength(5), MinWidth = parte > 0 ? 140 : 0
        });
        void Linha(double parte) => _monitor.RowDefinitions.Add(new WC.RowDefinition
        {
            Height = parte > 0 ? new SW.GridLength(parte, SW.GridUnitType.Star) : new SW.GridLength(5), MinHeight = parte > 0 ? 90 : 0
        });
        void Divisor(WC.GridSplitter d, bool entreColunas)
        {
            d.ResizeDirection = entreColunas ? WC.GridResizeDirection.Columns : WC.GridResizeDirection.Rows;
            d.Width = entreColunas ? 5 : double.NaN;
            d.Height = entreColunas ? double.NaN : 5;
            d.HorizontalAlignment = SW.HorizontalAlignment.Stretch;
            d.VerticalAlignment = SW.VerticalAlignment.Stretch;
        }

        if (arranjo == Arranjo.Misto)
        {
            Coluna(1.0);
            Coluna(0);
            Coluna(1.45);
            Linha(1.0);
            Linha(0);
            Linha(0.8);
            Divisor(_divisor, true);
            Divisor(_divisor2, false);
            WC.Grid.SetColumn(_divisor, 1);
            WC.Grid.SetRowSpan(_divisor, 3);
            WC.Grid.SetRow(_divisor2, 1);
            WC.Grid.SetRow(_bordaCorte, 2);
            WC.Grid.SetColumn(_borda3D, 2);
            WC.Grid.SetRowSpan(_borda3D, 3);
            return;
        }

        // Em fila: planta, 3D e corte, os que estiverem ligados.
        bool colunas = arranjo == Arranjo.Colunas;
        List<(SW.UIElement Vista, double Parte)> fila = new() { (_bordaPlanta, 1.0) };
        if (_3dLigado)
            fila.Add((_borda3D, 1.35));
        if (_corteLigado)
            fila.Add((_bordaCorte, 1.0));
        WC.GridSplitter[] divisores = { _divisor, _divisor2 };
        for (int k = 0; k < fila.Count; k++)
        {
            if (k > 0)
            {
                if (colunas)
                    Coluna(0);
                else
                    Linha(0);
                Divisor(divisores[k - 1], colunas);
                (colunas ? (Action<SW.UIElement, int>)WC.Grid.SetColumn : WC.Grid.SetRow)(divisores[k - 1], (2 * k) - 1);
            }

            if (fila.Count == 1)
                break;
            if (colunas)
                Coluna(fila[k].Parte);
            else
                Linha(fila[k].Parte);
            (colunas ? (Action<SW.UIElement, int>)WC.Grid.SetColumn : WC.Grid.SetRow)(fila[k].Vista, 2 * k);
        }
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
        CorteNaEstaca(onde.Eixo, onde.S);
        return true;
    }

    private void CorteNaEstaca(AxisInput eixo, double s)
    {
        if (!_corteLigado || (_cortePerfil is not null && eixo.Key == _corteEixo && Math.Abs(s - _corteS) <= 0.004))
            return;
        _corteEixo = eixo.Key;
        _corteS = s;
        _cortePerfil = ViarioCorte.NaEstaca(eixo, s, IndiceDeLinhas.De(_result));
        AgendarCorte();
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

        // Via com curva superelevada: o corte inclina, em qualquer estaca dela.
        SuperDoEixo? super = EixoDoCorte() is AxisInput via ? SuperDoEixo.Calcular(via, _relevoOpcoes.Pista) : null;
        SuperDaCurva? curva = super?.Curvas.FirstOrDefault(c => _corteS > c.Inicio && _corteS < c.Fim);
        string texto = $"ESTACA {Estaca(_corteS, true)}   {AxisLabel(_corteEixo).ToUpperInvariant()}   {p.Secao.Name.ToUpperInvariant()} [{p.Secao.Id}]" +
                       (p.AbertoEsquerda || p.AbertoDireita ? "" : $"   LARGURA {N(p.Total)} m") +
                       (curva is null ? "" : _corteS >= curva.CheiaDe && _corteS <= curva.CheiaAte ? $"   SUPERELEVAÇÃO {ViarioSuper.Porcento(curva.Taxa, false)}" : "   TRANSIÇÃO") +
                       (_stale ? "   REDE PENDENTE" : "");
        _vistaCorte.Mostrar(PerfilDesenho.Montar(p, w, h,
            Opcoes(texto, _corteZoom, _corteCentro, super is { Curvas.Count: > 0 } ? (super.Caimento(1, _corteS), super.Caimento(-1, _corteS)) : null)));
    }

    /// <summary>A via do corte; com a superelevacao dela mudando, como esta ficando.</summary>
    private AxisInput? EixoDoCorte()
    {
        if (_corteEixo is null || !_axisIndex.TryGetValue(_corteEixo, out int i))
            return null;
        AxisInput via = _axes[i];
        return _aoVivo?.Axes.FirstOrDefault(a => a.Key == _corteEixo && Math.Abs(a.Path.Length - via.Path.Length) < 1e-6) ?? via;
    }

    private PerfilOpcoes Opcoes(string cabecalho, double zoom, double centro, (double, double)? caimentos = null) => new()
    {
        Grade = _showGrid, Eixo = _showAxes, Titulo = Show("titulo"), Nomes = Show("componentes"), Cotas = Show("cotas"),
        Cabecalho = cabecalho, Zoom = zoom, Centro = centro, Caimentos = caimentos
    };

    /// <summary>Linha do corte por cima da planta, com a estaca.</summary>
    private void MarcarCorte()
    {
        Destacar3D();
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
