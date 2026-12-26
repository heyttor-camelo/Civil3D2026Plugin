using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SW = System.Windows;
using WI = System.Windows.Input;
using WM = System.Windows.Media;
using WMI = System.Windows.Media.Imaging;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>Linha desenhada por cima da vista 3D (via selecionada, corte), em coordenadas do desenho.</summary>
internal sealed record Destaque3D(IReadOnlyList<(V2 P, double Z)> Pontos, double Espessura = 2.0);

/// <summary>
/// Vista 3D da rede no painel: a imagem vem pronta de <see cref="Quadro3D"/> e os rotulos sao desenhados por cima.
/// Arrastar gira, botao do meio (ou Shift) move, a roda aproxima no cursor e dois cliques enquadram.
/// </summary>
internal sealed class Vista3D : SW.FrameworkElement
{
    private static readonly WM.Typeface Fonte = new("Consolas");
    private static readonly WM.Brush Fundo = Pincel(255, 56, 58, 62);
    private static readonly WM.Brush Placa = Pincel(175, 28, 30, 33);
    private static readonly WM.Brush Claro = Pincel(255, 232, 232, 232);
    private static readonly WM.Brush Cinza = Pincel(255, 190, 190, 190);
    private static readonly WM.Brush Ambar = Pincel(255, 255, 190, 60);
    private static readonly WM.Brush Azul = Pincel(255, 125, 200, 255);
    private static readonly WM.Brush Verde = Pincel(255, 185, 225, 135);
    private static readonly WM.Brush Vermelho = Pincel(255, 255, 125, 95);

    private readonly Quadro3D _quadro = new();
    private readonly WT.DispatcherTimer _parado;
    private readonly Dictionary<(string, WM.Brush), WM.FormattedText> _textos = new();
    private readonly List<(SW.Rect Area, Rotulo3D Rotulo)> _raios = new();
    private WMI.WriteableBitmap? _imagem;
    private double _kx = 1, _ky = 1, _dpi = 1;
    private bool _pendente, _mexendo, _desenhou;
    private string _aviso = "", _estado = "";
    private SW.Point? _arrasto;
    private SW.Point _inicio;
    private bool _arrastou, _movendo;

    public Vista3D()
    {
        ClipToBounds = true;
        UseLayoutRounding = true;
        WM.RenderOptions.SetBitmapScalingMode(this, WM.BitmapScalingMode.Linear);
        _parado = new WT.DispatcherTimer(WT.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(160) };
        _parado.Tick += (_, _) =>
        {
            _parado.Stop();
            _mexendo = false;
            Agendar();
            Parou?.Invoke();
        };
        SizeChanged += (_, _) => Agendar();
        Unloaded += (_, _) => _parado.Stop();
    }

    public Navegacao3D Camera { get; } = new();

    public Rede3D? Rede { get; private set; }

    /// <summary>Rotulos que aparecem.</summary>
    public HashSet<TipoRotulo> Tipos { get; set; } = new();

    /// <summary>Esquina com o raio em edicao: o rotulo dela da lugar a caixa.</summary>
    public string? Editando { get; set; }

    public IReadOnlyList<Destaque3D> Destaques { get; private set; } = Array.Empty<Destaque3D>();

    /// <summary>Largura / altura.</summary>
    public double Aspecto => ActualHeight < 1 ? 1.5 : ActualWidth / ActualHeight;

    /// <summary>O que esta debaixo do cursor (nulo fora da via).</summary>
    public event Action<(V2 P, double Z, string Material)?>? Passou;

    /// <summary>Clique no rotulo de um raio, com o lugar dele na vista.</summary>
    public event Action<Rotulo3D, SW.Rect>? RaioClicado;

    public event Action? DoisCliques;

    /// <summary>A camera parou depois de mudar.</summary>
    public event Action? Parou;

    private static WM.Brush Pincel(byte a, byte r, byte g, byte b)
    {
        WM.SolidColorBrush p = new(WM.Color.FromArgb(a, r, g, b));
        p.Freeze();
        return p;
    }

    private static WM.Pen Caneta(WM.Brush cor, double espessura)
    {
        WM.Pen p = new(cor, espessura) { StartLineCap = WM.PenLineCap.Round, EndLineCap = WM.PenLineCap.Round, LineJoin = WM.PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    /// <summary>Troca a rede sem mexer na camera; sem rede, aparece so o aviso.</summary>
    public void Mostrar(Rede3D? rede, string aviso, string estado, bool emEdicao = false)
    {
        Rede = rede;
        _aviso = aviso;
        _estado = estado;
        if (emEdicao)
            Mexendo();
        Agendar();
    }

    public void Destacar(IReadOnlyList<Destaque3D> destaques)
    {
        Destaques = destaques;
        InvalidateVisual();
    }

    /// <summary>Refaz a imagem na proxima vez que o Windows desenhar (varios pedidos viram um).</summary>
    public void Agendar()
    {
        if (_pendente)
            return;
        _pendente = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _pendente = false;
            Desenhar();
            InvalidateVisual();
        }), WT.DispatcherPriority.Render);
    }

    /// <summary>Durante o movimento a imagem sai mais simples; ao parar, com as bordas suaves.</summary>
    private void Mexendo()
    {
        _mexendo = true;
        _parado.Stop();
        _parado.Start();
    }

    private void Mexeu()
    {
        Mexendo();
        Agendar();
    }

    // ------------------------------------------------------------------
    // Imagem
    // ------------------------------------------------------------------

    private void Desenhar()
    {
        _desenhou = false;
        double w = ActualWidth, h = ActualHeight;
        if (Rede is null || w < 40 || h < 40 || Rede.Cena.Cores.Count == 0)
            return;

        double dpi = WM.VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (Math.Abs(dpi - _dpi) > 1e-6)
            _textos.Clear();
        _dpi = dpi;
        int lw = Math.Max(1, (int)Math.Round(w * _dpi)), lh = Math.Max(1, (int)Math.Round(h * _dpi));
        long pixels = (long)lw * lh;
        int amostras = _mexendo || pixels > 4_000_000 ? 1 : 2;
        if (_mexendo && pixels > 2_500_000)
        {
            lw /= 2;
            lh /= 2;
        }

        _quadro.Desenhar(Rede.Cena, Camera.Camera(Rede.Cena), lw, lh, amostras);
        if (_imagem is null || _imagem.PixelWidth != lw || _imagem.PixelHeight != lh)
            _imagem = new WMI.WriteableBitmap(lw, lh, 96, 96, WM.PixelFormats.Bgr32, null);
        _imagem.WritePixels(new SW.Int32Rect(0, 0, lw, lh), _quadro.Pixels, lw * 4, 0);
        _kx = lw / w;
        _ky = lh / h;
        _desenhou = true;
    }

    protected override void OnRender(WM.DrawingContext dc)
    {
        // Fundo cheio: a vista toda recebe o cursor.
        dc.DrawRectangle(Fundo, null, new SW.Rect(RenderSize));
        _raios.Clear();
        if (!_desenhou || Rede is null || _imagem is null)
        {
            if (_aviso.Length > 0)
                dc.DrawText(Texto(_aviso, Cinza), new SW.Point(10, 10));
            return;
        }

        dc.DrawImage(_imagem, new SW.Rect(0, 0, ActualWidth, ActualHeight));
        foreach (Destaque3D d in Destaques)
            Contorno(dc, d);
        Rotulos(dc);
        Norte(dc);
        if (_estado.Length > 0)
        {
            WM.FormattedText f = Escrita(_estado, Cinza);
            f.MaxTextWidth = Math.Max(ActualWidth - 14, 20);
            f.MaxLineCount = 1;
            f.Trimming = SW.TextTrimming.CharacterEllipsis;
            dc.DrawText(f, new SW.Point(8, ActualHeight - 18));
        }
    }

    /// <summary>Ponto do desenho na vista; nulo atras do observador.</summary>
    private (SW.Point P, bool Visivel)? NaVista(V2 p, double z)
    {
        Cena3D cena = Rede!.Cena;
        return _quadro.NaImagem(p.X - cena.Origem.X, p.Y - cena.Origem.Y, (z - cena.Base) * cena.Exagero) is (double x, double y, bool visivel)
            ? (new SW.Point(x / _kx, y / _ky), visivel)
            : null;
    }

    private WM.FormattedText Texto(string texto, WM.Brush cor)
    {
        if (_textos.TryGetValue((texto, cor), out WM.FormattedText? f))
            return f;
        if (_textos.Count > 600)
            _textos.Clear();
        return _textos[(texto, cor)] = Escrita(texto, cor);
    }

    private WM.FormattedText Escrita(string texto, WM.Brush cor) =>
        new(texto, CultureInfo.InvariantCulture, SW.FlowDirection.LeftToRight, Fonte, 11, cor, null, WM.TextFormattingMode.Display, _dpi);

    private void Contorno(WM.DrawingContext dc, Destaque3D d)
    {
        WM.StreamGeometry g = new();
        using (WM.StreamGeometryContext c = g.Open())
        {
            bool aberta = false;
            foreach ((V2 p, double z) in d.Pontos)
            {
                if (NaVista(p, z + 0.03) is not (SW.Point q, bool visivel) || !visivel)
                {
                    aberta = false;
                    continue;
                }

                if (aberta)
                    c.LineTo(q, true, true);
                else
                    c.BeginFigure(q, false, false);
                aberta = true;
            }
        }

        g.Freeze();
        dc.DrawGeometry(null, Caneta(Ambar, d.Espessura), g);
    }

    // ------------------------------------------------------------------
    // Rotulos
    // ------------------------------------------------------------------

    /// <summary>A partir de quantos pixels por metro cada rotulo aparece: de longe, so nomes e raios.</summary>
    private static double EscalaMinima(TipoRotulo tipo) => tipo switch
    {
        TipoRotulo.Raio or TipoRotulo.Nome => 0.9,
        TipoRotulo.Rampa => 3.0,
        TipoRotulo.PontoBaixo => 3.5,
        TipoRotulo.Caimento => 5.0,
        _ => 5.5
    };

    private void Rotulos(WM.DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, escala = h / Camera.Altura;
        List<SW.Rect> ocupado = new() { new SW.Rect(w - 44, 0, 44, 56), new SW.Rect(0, h - 20, w, 20) };
        IEnumerable<Rotulo3D> rotulos = Rede!.Rotulos
            .Where(r => Tipos.Contains(r.Tipo) && escala > EscalaMinima(r.Tipo) &&
                        (r.Tipo != TipoRotulo.Raio || Editando is null || r.Chave != Editando))
            .OrderBy(r => r.Tipo).ThenBy(r => V2.Dist(r.P, Camera.Alvo));
        foreach (Rotulo3D r in rotulos)
        {
            if (NaVista(r.P, r.Z) is not (SW.Point p, bool visivel) || !visivel || p.X < 0 || p.Y < 0 || p.X > w || p.Y > h)
                continue;

            WM.Brush cor = r.Alerta ? Vermelho : r.Tipo switch
            {
                TipoRotulo.Raio => Ambar,
                TipoRotulo.PontoBaixo => Azul,
                TipoRotulo.Rampa => Verde,
                TipoRotulo.Caimento => Cinza,
                _ => Claro
            };
            WM.FormattedText f = Texto(r.Texto, cor);
            SW.Size t = new(f.Width + 6, f.Height + 1);
            SW.Point[] lugares = r.Tipo == TipoRotulo.Nome
                ? new SW.Point[] { new(p.X - (t.Width / 2), p.Y - (t.Height / 2)) }
                : r.Tipo == TipoRotulo.Raio
                ? new SW.Point[] { new(p.X - (t.Width / 2), p.Y - 18 - t.Height), new(p.X + 14, p.Y - 10 - t.Height), new(p.X - 14 - t.Width, p.Y - 10 - t.Height), new(p.X - (t.Width / 2), p.Y + 16) }
                : new SW.Point[] { new(p.X + 7, p.Y - 3 - t.Height), new(p.X - 7 - t.Width, p.Y - 3 - t.Height), new(p.X + 7, p.Y + 4), new(p.X - 7 - t.Width, p.Y + 4) };
            SW.Rect? livre = null;
            foreach (SW.Point lugar in lugares)
            {
                SW.Rect area = new(lugar, t);
                if (area.Left < 2 || area.Top < 2 || area.Right > w - 2 || area.Bottom > h - 2 || ocupado.Any(o => o.IntersectsWith(area)))
                    continue;
                livre = area;
                break;
            }

            if (livre is not SW.Rect caixa)
                continue;

            switch (r.Tipo)
            {
                case TipoRotulo.Raio:
                    dc.DrawLine(Caneta(cor, 1), p, new SW.Point(Math.Clamp(p.X, caixa.Left + 3, caixa.Right - 3), p.Y < caixa.Top ? caixa.Top : caixa.Bottom));
                    dc.DrawEllipse(cor, null, p, 2, 2);
                    _raios.Add((SW.Rect.Inflate(caixa, 3, 3), r));
                    break;
                case TipoRotulo.Rampa:
                case TipoRotulo.Caimento:
                    if (!Seta(dc, r, p, cor, r.Tipo == TipoRotulo.Rampa ? Math.Clamp(40.0 / escala, 1.5, 6.0) : Math.Clamp(24.0 / escala, 0.9, 2.4)))
                        continue;
                    break;
                case TipoRotulo.PontoBaixo:
                    dc.DrawEllipse(cor, null, p, 3, 3);
                    break;
                case TipoRotulo.Nome:
                    break;
                default:
                    WM.Pen cruz = Caneta(cor, 1);
                    dc.DrawLine(cruz, new SW.Point(p.X - 3, p.Y), new SW.Point(p.X + 3, p.Y));
                    dc.DrawLine(cruz, new SW.Point(p.X, p.Y - 3), new SW.Point(p.X, p.Y + 3));
                    break;
            }

            dc.DrawRectangle(Placa, null, caixa);
            dc.DrawText(f, new SW.Point(caixa.X + 3, caixa.Y));
            ocupado.Add(caixa);
        }
    }

    /// <summary>Seta deitada na pista, para onde desce. Falso quando ela sai pequena demais ou some atras de algo.</summary>
    private bool Seta(WM.DrawingContext dc, Rotulo3D r, SW.Point meio, WM.Brush cor, double comprimento)
    {
        if (r.Desce is not V2 d)
        {
            dc.DrawEllipse(null, Caneta(cor, 1.2), meio, 2.5, 2.5);
            return true;
        }

        if (NaVista(r.P - (d * (comprimento / 2)), r.Z) is not (SW.Point a, bool va) || NaVista(r.P + (d * (comprimento / 2)), r.Z) is not (SW.Point b, bool vb))
            return false;
        SW.Vector v = b - a;
        if ((!va && !vb) || v.Length < 9)
            return false;
        WM.Pen caneta = Caneta(cor, 1.4);
        dc.DrawLine(caneta, a, b);

        // A ponta tambem deitada na pista.
        V2 lado = d.Left * (comprimento * 0.13), recuo = r.P + (d * (comprimento * 0.24));
        if (NaVista(recuo + lado, r.Z) is (SW.Point e, _) && NaVista(recuo - lado, r.Z) is (SW.Point f, _))
        {
            WM.StreamGeometry g = new();
            using (WM.StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(b, true, true);
                c.LineTo(e, true, true);
                c.LineTo(f, true, true);
            }

            g.Freeze();
            dc.DrawGeometry(cor, caneta, g);
        }

        return true;
    }

    /// <summary>Seta do norte, que gira com a vista.</summary>
    private void Norte(WM.DrawingContext dc)
    {
        SW.Point c = new(ActualWidth - 24, 30);
        SW.Vector n = new(Math.Sin(Camera.Giro) * 16, -Math.Cos(Camera.Giro) * Math.Max(Math.Sin(Camera.Inclinacao), 0.15) * 16);
        SW.Vector lado = new(-n.Y, n.X);
        if (lado.Length > 0.1)
            lado *= 3.6 / lado.Length;
        dc.DrawLine(Caneta(Claro, 1), c - n, c + n);
        WM.StreamGeometry g = new();
        using (WM.StreamGeometryContext x = g.Open())
        {
            x.BeginFigure(c + n, true, true);
            x.LineTo(c + (n * 0.35) + lado, true, true);
            x.LineTo(c + (n * 0.35) - lado, true, true);
        }

        g.Freeze();
        dc.DrawGeometry(Claro, null, g);
        WM.FormattedText t = Texto("N", Claro);
        SW.Point p = c - (n * 1.0);
        double folga = n.Length < 0.1 ? 0 : 8.0 / n.Length;
        p -= n * folga;
        dc.DrawText(t, new SW.Point(p.X - (t.Width / 2), p.Y - (t.Height / 2)));
    }

    // ------------------------------------------------------------------
    // Mouse
    // ------------------------------------------------------------------

    /// <summary>Ponto da rede debaixo do cursor.</summary>
    private (V2 P, double Z, int Dono)? Sob(SW.Point p)
    {
        if (!_desenhou || Rede is null || _quadro.Sob(p.X * _kx, p.Y * _ky) is not (int dono, double x, double y, double z))
            return null;
        Cena3D cena = Rede.Cena;
        return (new V2(x + cena.Origem.X, y + cena.Origem.Y), (z / cena.Exagero) + cena.Base, dono);
    }

    protected override void OnMouseDown(WI.MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_desenhou || e.ChangedButton is not (WI.MouseButton.Left or WI.MouseButton.Middle))
            return;
        e.Handled = true;
        if (e.ClickCount == 2)
        {
            _arrasto = null;
            ReleaseMouseCapture();
            DoisCliques?.Invoke();
            return;
        }

        _inicio = e.GetPosition(this);
        _arrasto = _inicio;
        _arrastou = false;
        _movendo = e.ChangedButton == WI.MouseButton.Middle || (WI.Keyboard.Modifiers & WI.ModifierKeys.Shift) != 0;
        CaptureMouse();
    }

    protected override void OnMouseUp(WI.MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_arrasto is null || e.ChangedButton is not (WI.MouseButton.Left or WI.MouseButton.Middle))
            return;
        bool clique = !_arrastou && e.ChangedButton == WI.MouseButton.Left;
        SW.Point p = _inicio;
        ReleaseMouseCapture();
        e.Handled = true;
        if (clique && _raios.FirstOrDefault(r => r.Area.Contains(p)) is { Rotulo: not null } alvo)
            RaioClicado?.Invoke(alvo.Rotulo, alvo.Area);
    }

    protected override void OnLostMouseCapture(WI.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _arrasto = null;
    }

    protected override void OnMouseMove(WI.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SW.Point p = e.GetPosition(this);
        if (_arrasto is SW.Point de)
        {
            if (!_arrastou && (p - _inicio).Length < 3)
                return;
            _arrastou = true;
            _arrasto = p;
            if (_movendo)
                Camera.Mover(de.X, de.Y, p.X, p.Y, (int)ActualWidth, (int)ActualHeight);
            else
                Camera.Girar(p.X - de.X, p.Y - de.Y);
            Mexeu();
            return;
        }

        Cursor = _raios.Any(r => r.Area.Contains(p)) ? WI.Cursors.Hand : null;
        if (Passou is null)
            return;
        if (Sob(p) is not (V2 q, double z, int dono))
        {
            Passou(null);
            return;
        }

        MaterialMalha[] materiais = Rede!.Malha.Materiais;
        string material = dono >= 0 && dono < materiais.Length ? ViarioCena3D.Nome(materiais[dono]) : "";
        Passou((q, z, material));
    }

    protected override void OnMouseLeave(WI.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Passou?.Invoke(null);
    }

    protected override void OnMouseWheel(WI.MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!_desenhou || Rede is null)
            return;
        e.Handled = true;
        double fator = e.Delta > 0 ? 0.8 : 1.25;
        SW.Point p = e.GetPosition(this);
        Cena3D cena = Rede.Cena;
        if (Sob(p) is (V2 q, double z, _))
        {
            Camera.Aproximar(fator, q, z);
        }
        else if (_quadro.NoPlano(p.X * _kx, p.Y * _ky, (Camera.Elevacao - cena.Base) * cena.Exagero) is (double x, double y) &&
                 V2.Dist(new V2(x, y) + cena.Origem, Camera.Alvo) < 2.0 * Camera.Altura)
        {
            Camera.Aproximar(fator, new V2(x, y) + cena.Origem, Camera.Elevacao);
        }
        else
        {
            Camera.Aproximar(fator, Camera.Alvo, Camera.Elevacao);
        }

        Mexeu();
    }
}
