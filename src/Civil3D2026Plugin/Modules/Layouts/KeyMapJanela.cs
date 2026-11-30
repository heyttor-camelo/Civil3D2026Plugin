using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Janela do mapa-chave (C3DMAPACHAVE > Janela): previa desenhada na janela com rotacao e tamanho
/// ao vivo (controles deslizantes), seta do norte, aplicar nas pranchas e apagar o mapa-chave.
/// A previa usa a mesma conta de encaixe do desenho (LayoutKeyMap.Encaixe).
/// </summary>
internal static class KeyMapJanela
{
    private const string Mod = "Layouts";

    public static void Abrir(Document doc)
    {
        LayoutKeyMap.DadosPrevia? d = LayoutKeyMap.LerPrevia(doc, out string erro);
        if (d is null)
        {
            doc.Editor.WriteMessage("\n[Mapa-chave] " + erro);
            return;
        }

        ToolTheme t = ToolTheme.Current;
        var w = new SW.Window
        {
            Title = "Mapa-chave",
            Width = 980,
            Height = 640,
            MinWidth = 720,
            MinHeight = 460,
            ShowInTaskbar = false,
            Background = t.Back,
            Foreground = t.Text,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.DockPanel { Margin = new SW.Thickness(10), LastChildFill = true };

        // ---- Lateral: controles
        var lado = new WC.StackPanel { Width = 270, Margin = new SW.Thickness(10, 0, 0, 0) };
        WC.DockPanel.SetDock(lado, WC.Dock.Right);
        raiz.Children.Add(lado);

        WC.TextBlock Titulo(string texto) => new() { Text = texto, FontWeight = SW.FontWeights.SemiBold, Foreground = t.Text, Margin = new SW.Thickness(0, 10, 0, 4) };

        KeyMapConfig cfg = d.Cfg;
        double rot = Normalizar(cfg.Rotacao);
        double tam = Math.Clamp(cfg.Tamanho, 0.25, 3.0);
        bool norte = cfg.Norte;

        lado.Children.Add(Titulo("Rotacao"));
        var sRot = new WC.Slider { Minimum = -180, Maximum = 180, Value = rot, SmallChange = 0.5, LargeChange = 15, TickFrequency = 45, TickPlacement = WC.Primitives.TickPlacement.BottomRight, ToolTip = "Gira o mapa no papel (graus, anti-horario). Setas do teclado: 0,5 grau." };
        var tRot = new WC.TextBox { Width = 70, Margin = new SW.Thickness(0, 0, 6, 0), ToolTip = "Angulo em graus; Enter aplica na previa." };
        var linhaRot = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 4, 0, 0) };
        var bZero = new WC.Button { Content = "0", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(0, 0, 6, 0), ToolTip = "Norte do Model para cima." };
        var bVp = new WC.Button { Content = "Igual a viewport", Padding = new SW.Thickness(8, 1, 8, 1), IsEnabled = d.GiroViewport.HasValue, ToolTip = d.GiroViewport.HasValue ? $"Gira o mapa como a maior viewport do layout atual ({d.GiroViewport.Value:0.##} graus)." : "Abra um layout com viewport de planta para usar o giro dela." };
        linhaRot.Children.Add(tRot);
        linhaRot.Children.Add(new WC.TextBlock { Text = "graus", Foreground = t.Muted, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 10, 0) });
        linhaRot.Children.Add(bZero);
        linhaRot.Children.Add(bVp);
        lado.Children.Add(sRot);
        lado.Children.Add(linhaRot);

        lado.Children.Add(Titulo("Tamanho"));
        var sTam = new WC.Slider { Minimum = 25, Maximum = 300, Value = tam * 100, SmallChange = 1, LargeChange = 10, TickFrequency = 25, TickPlacement = WC.Primitives.TickPlacement.BottomRight, ToolTip = "Tamanho do mapa no papel, em % do lugar escolhido (cresce em torno do centro)." };
        var tTam = new WC.TextBlock { Foreground = t.Muted, Margin = new SW.Thickness(0, 2, 0, 0) };
        lado.Children.Add(sTam);
        lado.Children.Add(tTam);

        lado.Children.Add(Titulo("Elementos"));
        var cNorte = new WC.CheckBox { Content = "Seta do norte", IsChecked = norte, Foreground = t.Text, ToolTip = "Seta do norte no canto superior direito do mapa, girada junto com ele." };
        lado.Children.Add(cNorte);

        string resumo = $"Base: {cfg.Base.Count(i => !i.IsNull && !i.IsErased)} objeto(s)" +
                        (cfg.CorEscolhido ? $"; corredor: {cfg.CorPontos.Count} feature line(s), {cfg.CorLinks.Count + cfg.CorShapes.Count} hachura(s)" : "") +
                        (cfg.TemMascara ? "; com mascara" : "") +
                        $". Folhas sobre a base: {d.Folhas.Count}.";
        lado.Children.Add(new WC.TextBlock { Text = resumo, TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Muted, Margin = new SW.Thickness(0, 12, 0, 0) });
        if (!cfg.TemCaixa)
            lado.Children.Add(new WC.TextBlock { Text = "Lugar do mapa no papel ainda nao escolhido: a previa usa uma caixa de 120 x 90.", TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Accent, Margin = new SW.Thickness(0, 6, 0, 0) });

        var status = new WC.TextBlock { TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Accent, Margin = new SW.Thickness(0, 12, 0, 0) };

        var bAplicar = new WC.Button { Content = "Aplicar nas pranchas", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 16, 0, 0), IsEnabled = cfg.TemCaixa, ToolTip = "Grava rotacao, tamanho e norte e redesenha o mapa-chave em todas as pranchas que o recebem. U desfaz." };
        var bApagar = new WC.Button { Content = "Apagar mapa-chave", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 6, 0, 0), ToolTip = "Apaga o mapa-chave de todas as pranchas. A configuracao (base, corredor, mascara) fica guardada para gerar de novo. U desfaz." };
        var bFechar = new WC.Button { Content = "Fechar", Padding = new SW.Thickness(12, 4, 12, 4), Margin = new SW.Thickness(0, 6, 0, 0), IsCancel = true };
        lado.Children.Add(bAplicar);
        lado.Children.Add(bApagar);
        lado.Children.Add(bFechar);
        lado.Children.Add(status);

        // ---- Previa
        var borda = new WC.Border { Background = ToolTheme.GraphicBack, BorderBrush = t.Line, BorderThickness = new SW.Thickness(1) };
        var tela = new WC.Canvas { ClipToBounds = true };
        borda.Child = tela;
        raiz.Children.Add(borda);
        w.Content = raiz;

        bool lendo = false;
        void Redesenhar()
        {
            if (tela.ActualWidth < 10 || tela.ActualHeight < 10)
                return;
            Desenhar(tela, d, rot, tam, norte);
            lendo = true;
            tRot.Text = rot.ToString("0.##", CultureInfo.InvariantCulture);
            tTam.Text = $"{tam * 100:0} % do lugar escolhido";
            lendo = false;
        }

        sRot.ValueChanged += (_, e) => { rot = Math.Round(e.NewValue * 2) / 2; Redesenhar(); };
        sTam.ValueChanged += (_, e) => { tam = Math.Round(e.NewValue) / 100.0; Redesenhar(); };
        cNorte.Click += (_, _) => { norte = cNorte.IsChecked == true; Redesenhar(); };
        bZero.Click += (_, _) => sRot.Value = 0;
        bVp.Click += (_, _) => { if (d.GiroViewport is double g) sRot.Value = Normalizar(g); };
        tRot.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || lendo)
                return;
            if (double.TryParse(tRot.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                sRot.Value = Normalizar(v);
            e.Handled = true;
        };
        tela.SizeChanged += (_, _) => Redesenhar();

        bAplicar.Click += (_, _) =>
        {
            int pranchas = d.Folhas.Count + cfg.Extras.Count;
            if (SW.MessageBox.Show(w,
                    $"Redesenhar o mapa-chave nas pranchas (cerca de {pranchas}) com rotacao {rot:0.##} graus, tamanho {tam * 100:0} %{(norte ? " e seta do norte" : "")}?\n\nAs viewports nao mudam. U (desfazer) volta ao mapa anterior.",
                    "Mapa-chave", SW.MessageBoxButton.OKCancel, SW.MessageBoxImage.Question) != SW.MessageBoxResult.OK)
                return;
            try
            {
                KeyMapConfig atual = LayoutKeyMap.Ler(doc.Database);
                atual.Rotacao = rot;
                atual.Tamanho = tam;
                atual.Norte = norte;
                if (!atual.Automatico)
                    atual.Automatico = true; // depois de apagar, aplicar religa a atualizacao automatica
                LayoutKeyMap.Gravar(doc, atual);
                OpResult r = LayoutKeyMap.Gerar(doc, false);
                status.Text = r.Mensagem;
                PluginLog.Info(Mod, $"Mapa-chave (janela): rotacao {rot:0.##}, tamanho {tam:0.##}, norte {norte}. {r.Mensagem}");
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                status.Text = "Falhou: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): aplicar falhou", ex);
            }
        };

        bApagar.Click += (_, _) =>
        {
            if (SW.MessageBox.Show(w,
                    "Apagar o mapa-chave de TODAS as pranchas?\n\nA base, o corredor e a mascara ficam guardados: \"Aplicar nas pranchas\" gera de novo. U (desfazer) tambem volta.",
                    "Mapa-chave", SW.MessageBoxButton.OKCancel, SW.MessageBoxImage.Warning) != SW.MessageBoxResult.OK)
                return;
            try
            {
                OpResult r = LayoutKeyMap.Remover(doc);
                status.Text = r.Mensagem;
                bAplicar.IsEnabled = LayoutKeyMap.Ler(doc.Database).TemCaixa;
                PluginLog.Info(Mod, "Mapa-chave (janela): " + r.Mensagem);
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                status.Text = "Falhou: " + ex.Message;
                PluginLog.Erro(Mod, "Mapa-chave (janela): apagar falhou", ex);
            }
        };

        w.Loaded += (_, _) => Redesenhar();
        AcApp.ShowModalWindow(w);
        LayoutKeyMap.AvisarMudanca();
    }

    private static double Normalizar(double g)
    {
        double r = Math.IEEERemainder(g, 360);
        return Math.Round(r * 100) / 100;
    }

    // ------------------------------------------------------------------
    // Desenho da previa
    // ------------------------------------------------------------------

    private static readonly WM.Brush CorBase = Congelado(WM.Color.FromRgb(200, 200, 200));
    private static readonly WM.Brush CorArea = Congelado(WM.Color.FromArgb(110, 120, 150, 190));
    private static readonly WM.Brush CorFolha = Congelado(WM.Color.FromRgb(240, 200, 80));
    private static readonly WM.Brush CorDestaque = Congelado(WM.Color.FromArgb(90, 230, 70, 70));
    private static readonly WM.Brush CorPapel = Congelado(WM.Color.FromRgb(36, 38, 42));
    private static readonly WM.Brush CorCaixa = Congelado(WM.Color.FromRgb(235, 235, 235));
    private static readonly WM.Brush CorRef = Congelado(WM.Color.FromRgb(120, 120, 120));

    private static WM.Brush Congelado(WM.Color c)
    {
        var b = new WM.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static void Desenhar(WC.Canvas tela, LayoutKeyMap.DadosPrevia d, double graus, double tamanho, bool norte)
    {
        tela.Children.Clear();
        Point2d c0 = d.CaixaMin, c1 = d.CaixaMax;
        var enc = LayoutKeyMap.Encaixe.De(c0, c1, d.Ext, d.Titulo, graus, tamanho);

        // Papel -> tela: cabe a caixa no maior tamanho entre o original e o atual.
        double k = Math.Max(1, tamanho);
        var mid = new Point2d((c0.X + c1.X) / 2, (c0.Y + c1.Y) / 2);
        double vw = Math.Abs(c1.X - c0.X) * k, vh = Math.Abs(c1.Y - c0.Y) * k;
        double W = tela.ActualWidth, H = tela.ActualHeight, mg = 16;
        double e = Math.Min((W - 2 * mg) / Math.Max(1e-9, vw), (H - 2 * mg) / Math.Max(1e-9, vh));
        SW.Point Tela(Point2d p) => new(W / 2 + (p.X - mid.X) * e, H / 2 - (p.Y - mid.Y) * e);
        SW.Point Mod2Tela(Point2d p) => Tela(enc.Papel(p));

        // Caixa original (tracejada) e caixa atual (fundo do papel).
        if (Math.Abs(tamanho - 1) > 1e-6)
            tela.Children.Add(Retangulo(Tela(c0), Tela(c1), CorRef, null, true));
        tela.Children.Add(Retangulo(Tela(enc.C0), Tela(enc.C1), CorCaixa, CorPapel, false));

        // Mascara: recorta a base.
        WM.Geometry? recorte = null;
        if (d.Cfg.TemMascara)
            recorte = Geometria(new[] { d.Cfg.Mascara.ToArray() }, Mod2Tela, fechado: true, preencher: true);

        var baseGrupo = new WC.Canvas { Width = W, Height = H, Clip = recorte };
        if (d.Areas.Count > 0)
            baseGrupo.Children.Add(new WS.Path { Data = Geometria(d.Areas, Mod2Tela, true, true), Fill = CorArea });
        if (d.Linhas.Count > 0)
            baseGrupo.Children.Add(new WS.Path { Data = Geometria(d.Linhas, Mod2Tela, false, false), Stroke = CorBase, StrokeThickness = 0.8 });
        tela.Children.Add(baseGrupo);

        // Folhas: contorno de todas; destaque da folha do layout atual.
        foreach ((string nome, List<Point2d[]> regioes) in d.Folhas)
        {
            bool atual = nome.Equals(d.LayoutAtual, StringComparison.OrdinalIgnoreCase);
            tela.Children.Add(new WS.Path
            {
                Data = Geometria(regioes, Mod2Tela, true, atual),
                Stroke = CorFolha,
                StrokeThickness = 1,
                Fill = atual ? CorDestaque : null,
                ToolTip = nome
            });
        }

        // Titulo.
        double bw = enc.Bw, bh = enc.Bh;
        if (d.Titulo)
        {
            double alt = Math.Min(bw, bh) * 0.05 * e;
            var tb = new WC.TextBlock { Text = "MAPA CHAVE", Foreground = CorCaixa, FontSize = Math.Max(6, alt) };
            SW.Point topo = Tela(new Point2d((enc.C0.X + enc.C1.X) / 2, Math.Max(enc.C0.Y, enc.C1.Y)));
            tb.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            WC.Canvas.SetLeft(tb, topo.X - tb.DesiredSize.Width / 2);
            WC.Canvas.SetTop(tb, topo.Y + alt * 0.2);
            tela.Children.Add(tb);
        }

        // Seta do norte: mesma posicao e tamanho do desenho, girada com o mapa.
        if (norte)
        {
            double tam = Math.Min(bw, bh) * 0.14;
            double topo = Math.Max(enc.C0.Y, enc.C1.Y) - (d.Titulo ? Math.Min(bw, bh) * 0.05 * 1.9 : 0);
            var centro = new Point2d(Math.Max(enc.C0.X, enc.C1.X) - tam * 0.6, topo - tam * 0.6);
            double a = enc.Ang;
            Point2d R(double x, double y) => new(centro.X + (x * Math.Cos(a) - y * Math.Sin(a)) * tam, centro.Y + (x * Math.Sin(a) + y * Math.Cos(a)) * tam);
            var seta = new[] { R(0, 0.39), R(0.09, -0.1), R(0, 0), R(-0.09, -0.1) };
            tela.Children.Add(new WS.Path { Data = Geometria(new[] { seta }, Tela, true, true), Fill = CorCaixa, Stroke = CorCaixa, StrokeThickness = 1 });
            var n = new WC.TextBlock { Text = "N", Foreground = CorCaixa, FontSize = Math.Max(7, tam * 0.16 * e), FontWeight = SW.FontWeights.Bold };
            n.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point pn = Tela(R(0, 0.47));
            WC.Canvas.SetLeft(n, pn.X - n.DesiredSize.Width / 2);
            WC.Canvas.SetTop(n, pn.Y - n.DesiredSize.Height / 2);
            n.RenderTransform = new WM.RotateTransform(-a * 180 / Math.PI, n.DesiredSize.Width / 2, n.DesiredSize.Height / 2);
            tela.Children.Add(n);
        }
    }

    private static WS.Rectangle Retangulo(SW.Point a, SW.Point b, WM.Brush borda, WM.Brush? fundo, bool tracejado)
    {
        var r = new WS.Rectangle
        {
            Width = Math.Abs(b.X - a.X),
            Height = Math.Abs(b.Y - a.Y),
            Stroke = borda,
            StrokeThickness = 1,
            Fill = fundo
        };
        if (tracejado)
            r.StrokeDashArray = new WM.DoubleCollection { 4, 3 };
        WC.Canvas.SetLeft(r, Math.Min(a.X, b.X));
        WC.Canvas.SetTop(r, Math.Min(a.Y, b.Y));
        return r;
    }

    private static WM.Geometry Geometria(IEnumerable<Point2d[]> listas, Func<Point2d, SW.Point> f, bool fechado, bool preencher)
    {
        var g = new WM.StreamGeometry { FillRule = WM.FillRule.EvenOdd };
        using (WM.StreamGeometryContext ctx = g.Open())
        {
            foreach (Point2d[] p in listas)
            {
                if (p.Length < 2)
                    continue;
                ctx.BeginFigure(f(p[0]), preencher, fechado);
                ctx.PolyLineTo(p.Skip(1).Select(f).ToList(), true, false);
            }
        }
        g.Freeze();
        return g;
    }
}
