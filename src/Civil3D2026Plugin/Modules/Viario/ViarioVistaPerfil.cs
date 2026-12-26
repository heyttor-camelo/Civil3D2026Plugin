using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SW = System.Windows;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Pinta um <see cref="PerfilDesenho"/> no WPF, com os mesmos tracos da janela de faixas. Desenho direto
/// (sem um controle por traco): o corte ao vivo e refeito a cada movimento do cursor.
/// </summary>
internal sealed class VistaPerfil : SW.FrameworkElement
{
    private static readonly WM.Typeface Fonte = new("Consolas");
    private static readonly Dictionary<CorTela, WM.SolidColorBrush> Pinceis = new();
    private static readonly Dictionary<string, WM.Pen> Canetas = new();

    private string _aviso = "";

    public PerfilDesenho? Desenho { get; private set; }

    /// <summary>Troca o desenho; sem desenho, a vista mostra so o aviso.</summary>
    public void Mostrar(PerfilDesenho? desenho, string aviso = "")
    {
        Desenho = desenho;
        _aviso = aviso;
        InvalidateVisual();
    }

    private static WM.SolidColorBrush Pincel(CorTela c)
    {
        if (!Pinceis.TryGetValue(c, out WM.SolidColorBrush? b))
        {
            Pinceis[c] = b = new WM.SolidColorBrush(WM.Color.FromRgb(c.R, c.G, c.B));
            b.Freeze();
        }

        return b;
    }

    private static WM.Pen Caneta(TracoReta r)
    {
        string chave = string.Create(CultureInfo.InvariantCulture, $"{r.Cor.R},{r.Cor.G},{r.Cor.B},{r.Espessura}") +
                       (r.Tracejado is null ? "" : "|" + string.Join("|", r.Tracejado.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        if (Canetas.TryGetValue(chave, out WM.Pen? p))
            return p;

        p = new WM.Pen(Pincel(r.Cor), r.Espessura);
        if (r.Tracejado is not null)
        {
            p.DashStyle = new WM.DashStyle(r.Tracejado, 0);
            p.DashCap = WM.PenLineCap.Flat;
        }

        p.Freeze();
        return Canetas[chave] = p;
    }

    protected override void OnRender(WM.DrawingContext dc)
    {
        // Fundo cheio: a vista toda recebe o cursor.
        dc.DrawRectangle(Pincel(PerfilDesenho.Fundo), null, new SW.Rect(RenderSize));
        double ppd = WM.VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (Desenho is null)
        {
            // Quebra em linhas: numa vista estreita o aviso saia cortado na borda.
            if (_aviso.Length > 0)
                Escrever(dc, new TracoTexto(_aviso, 10, 10, 11, new CorTela(190, 190, 190), Alinhado.Esquerda), ppd, Math.Max(40.0, RenderSize.Width - 20.0));
            return;
        }

        foreach (Traco t in Desenho.Tracos)
        {
            switch (t)
            {
                case TracoReta r:
                    dc.DrawLine(Caneta(r), new SW.Point(r.X1, r.Y1), new SW.Point(r.X2, r.Y2));
                    break;

                case TracoArea a:
                    WM.StreamGeometry g = new();
                    using (WM.StreamGeometryContext c = g.Open())
                    {
                        c.BeginFigure(new SW.Point(a.Pontos[0].X, a.Pontos[0].Y), true, true);
                        c.PolyLineTo(a.Pontos.Skip(1).Select(p => new SW.Point(p.X, p.Y)).ToList(), false, false);
                    }

                    g.Freeze();
                    dc.DrawGeometry(Pincel(a.Cor), null, g);
                    break;

                case TracoTexto x:
                    Escrever(dc, x, ppd);
                    break;
            }
        }
    }

    /// <param name="largura">Maior que zero: o texto quebra em linhas nesta largura.</param>
    private static void Escrever(WM.DrawingContext dc, TracoTexto x, double ppd, double largura = 0.0)
    {
        WM.FormattedText f = new(x.Texto, CultureInfo.InvariantCulture, SW.FlowDirection.LeftToRight, Fonte, x.Tamanho,
            Pincel(x.Cor), null, WM.TextFormattingMode.Display, ppd);
        if (largura > 0.0)
            f.MaxTextWidth = largura;
        double dx = x.Lado switch
        {
            Alinhado.Centro => f.Width / 2.0,
            Alinhado.Direita => f.Width,
            _ => 0.0
        };
        dc.DrawText(f, new SW.Point(Math.Round(x.X - dx), Math.Round(x.Y)));
    }
}
