using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>
/// Janela do C3DCOPIARLAYERS e dos VP overrides: um xref deste desenho por linha, com caixa de
/// marcar (desmarcado = nao recebe, lista mostra ---), de qual xref da origem vem a formatacao e
/// quantas layers tem o mesmo nome. Explicacoes no botao ? e nos tooltips (pedido de 18/12/2026).
/// </summary>
internal static class LayerCopyWindow
{
    public const string ChaveProprias = "\u0001proprias";
    public const string ChaveNenhuma = "\u0001nenhuma";

    /// <summary>Xref de um desenho: nome do bloco (prefixo das layers), arquivo e caminho.</summary>
    public sealed record Xref(string Nome, string Arquivo, string Caminho);

    /// <summary>De onde pode vir a formatacao: um xref da origem ou as layers proprias dela.</summary>
    public sealed record Fonte(string Chave, string Prefixo, string Texto, string Dica)
    {
        public override string ToString() => Texto;
    }

    /// <summary>Um xref daqui: total de layers, layers em comum com cada fonte e a sugestao.</summary>
    public sealed record Linha(Xref Xref, int Layers, Dictionary<string, int> Comuns, string? Sugestao);

    /// <summary>Escolhas: nome do xref daqui -> chave da fonte (null = nao copiar).</summary>
    public sealed record Resultado(Dictionary<string, string?> Escolhas, bool IncluirProprias);

    private sealed record Item(Fonte? Fonte, string Texto)
    {
        public override string ToString() => Texto;
    }

    public static Resultado? Mostrar(string arquivoOrigem, List<Fonte> fontes, List<Linha> linhas,
        bool incluirProprias, int propriasEmComum, bool modoViewport = false)
    {
        ToolTheme t = ToolTheme.Light; // janela de dialogo sempre clara; tema escuro so nos paineis (pedido de 18/12/2026)
        string ajuda = modoViewport
            ? $"Origem: {arquivoOrigem}\n\nMarque os xrefs deste desenho que recebem o VP Freeze e os VP overrides e escolha, na lista, " +
              "de qual xref da origem eles vem. Xrefs de arquivos diferentes servem, desde que as layers tenham o mesmo nome " +
              "(BASE|EIXO na origem vale para OUTRO|EIXO aqui).\n\nEm comum: layers de mesmo nome entre o xref daqui e o escolhido."
            : $"Origem: {arquivoOrigem}\n\nMarque os xrefs deste desenho que recebem as propriedades de layer e escolha, na lista, " +
              "de qual xref da origem elas vem. Xrefs de arquivos diferentes servem, desde que as layers tenham o mesmo nome " +
              "(BASE|EIXO na origem vale para OUTRO|EIXO aqui).\n\nEm comum: layers de mesmo nome entre o xref daqui e o escolhido.\n" +
              "Incluir layers nao-xref: copia tambem as layers proprias deste desenho, pelo nome.";
        var w = new SW.Window
        {
            Title = modoViewport ? "VP overrides de outro DWG" : "Propriedades de layer de outro DWG",
            Width = 720,
            SizeToContent = SW.SizeToContent.Height,
            MaxHeight = 560,
            MinWidth = 520,
            ResizeMode = SW.ResizeMode.CanResizeWithGrip,
            ShowInTaskbar = false,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen,
            FontFamily = new System.Windows.Media.FontFamily("Arial"),
            FontSize = 12,
            Background = t.Back,
            Foreground = t.Text
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.DockPanel { Margin = new SW.Thickness(10) };

        // Rodape: ajuda, layers nao-xref e botoes.
        var rodape = new WC.DockPanel { Margin = new SW.Thickness(0, 8, 0, 0) };
        var bAjuda = new WC.Button { Content = "?", Width = 24, Margin = new SW.Thickness(0, 0, 10, 0), ToolTip = ajuda };
        bAjuda.Click += (_, _) => SW.MessageBox.Show(w, ajuda, w.Title, SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
        var cProprias = new WC.CheckBox
        {
            Content = "Incluir layers nao-xref",
            IsChecked = incluirProprias,
            VerticalAlignment = SW.VerticalAlignment.Center,
            ToolTip = $"Copia tambem as layers que nao sao de xref, pelo nome, das layers proprias de {arquivoOrigem}. " +
                      $"Mesmo nome nos dois: {propriasEmComum}."
        };
        var botoes = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        var ok = new WC.Button { Content = modoViewport ? "Aplicar" : "Copiar layers", Padding = new SW.Thickness(14, 3, 14, 3), Margin = new SW.Thickness(0, 0, 6, 0), IsDefault = true,
            ToolTip = modoViewport
                ? "Aplica nas viewports marcadas o VP Freeze e os VP overrides (cor, linetype, lineweight, plot style, transparencia) da viewport de origem."
                : "Aplica On, Freeze, Lock, Color, Linetype, Lineweight, Transparency e Plot. U desfaz." };
        var cancelar = new WC.Button { Content = "Cancelar", Padding = new SW.Thickness(14, 3, 14, 3), IsCancel = true };
        botoes.Children.Add(ok);
        botoes.Children.Add(cancelar);
        WC.DockPanel.SetDock(botoes, WC.Dock.Right);
        rodape.Children.Add(botoes);
        WC.DockPanel.SetDock(bAjuda, WC.Dock.Left);
        rodape.Children.Add(bAjuda);
        if (!modoViewport)
            rodape.Children.Add(cProprias);
        else
            rodape.Children.Add(new WC.Border());
        WC.DockPanel.SetDock(rodape, WC.Dock.Bottom);
        raiz.Children.Add(rodape);

        // Tabela: [x] xref daqui | origem | em comum.
        var grid = new WC.Grid();
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1.3, SW.GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = SW.GridLength.Auto });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        Celula(grid, Cabecalho("Xref neste desenho", t, "Marcado: recebe a formatacao. Desmarcado: fica como esta."), 0, 0);
        Celula(grid, Cabecalho("Origem", t, $"Xref de {arquivoOrigem} de onde vem a formatacao."), 0, 1);
        Celula(grid, Cabecalho("Em comum", t, "Layers de mesmo nome entre o xref daqui e o escolhido."), 0, 2);

        var traco = new Item(null, "---");
        var itens = fontes.Select(f => new Item(f, f.Texto)).ToList();
        var combos = new List<(Linha Linha, WC.CheckBox Marca, WC.ComboBox Combo)>();
        int r = 1;
        foreach (Linha l in linhas)
        {
            grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            var marca = new WC.CheckBox
            {
                Content = new WC.TextBlock { Text = l.Xref.Nome, TextTrimming = SW.TextTrimming.CharacterEllipsis },
                IsChecked = l.Sugestao is not null,
                VerticalAlignment = SW.VerticalAlignment.Center,
                Margin = new SW.Thickness(0, 0, 8, 0),
                ToolTip = $"{l.Xref.Caminho}\n{l.Layers} layers"
            };
            Celula(grid, marca, r, 0);

            // Sugestao; sem sugestao, a fonte com mais layers em comum.
            Item escolhido = itens.FirstOrDefault(i => i.Fonte!.Chave == l.Sugestao)
                             ?? itens.OrderByDescending(i => l.Comuns.TryGetValue(i.Fonte!.Chave, out int n) ? n : 0).First();
            var combo = new WC.ComboBox { Margin = new SW.Thickness(0, 1, 8, 1) };
            Celula(grid, combo, r, 1);

            var comum = new WC.TextBlock { VerticalAlignment = SW.VerticalAlignment.Center, MinWidth = 70 };
            bool ocupado = false;
            void Atualizar()
            {
                if (ocupado)
                    return;
                ocupado = true;
                try
                {
                    Preencher();
                }
                finally
                {
                    ocupado = false;
                }
            }
            void Preencher()
            {
                if (marca.IsChecked != true)
                {
                    if (combo.SelectedItem is Item { Fonte: not null } atual)
                        escolhido = atual;
                    combo.ItemsSource = new[] { traco };
                    combo.SelectedItem = traco;
                    combo.IsEnabled = false;
                    combo.ToolTip = null;
                    comum.Text = "";
                    return;
                }
                if (!combo.IsEnabled || combo.ItemsSource is not List<Item>)
                {
                    combo.ItemsSource = itens;
                    combo.SelectedItem = escolhido;
                    combo.IsEnabled = true;
                }
                var item = combo.SelectedItem as Item;
                if (item?.Fonte is null)
                    return;
                int n = l.Comuns.TryGetValue(item.Fonte.Chave, out int c) ? c : 0;
                comum.Text = $"{n} de {l.Layers}";
                comum.Foreground = n == 0 ? t.Muted : t.Text;
                combo.ToolTip = item.Fonte.Dica;
            }
            marca.Checked += (_, _) => Atualizar();
            marca.Unchecked += (_, _) => Atualizar();
            combo.SelectionChanged += (_, _) => Atualizar();
            Atualizar();
            Celula(grid, comum, r, 2);

            combos.Add((l, marca, combo));
            r++;
        }

        if (linhas.Count == 0)
        {
            grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            var vazio = new WC.TextBlock { Text = "Este desenho nao tem xrefs.", Foreground = t.Muted, Margin = new SW.Thickness(0, 6, 0, 0) };
            WC.Grid.SetColumnSpan(vazio, 3);
            Celula(grid, vazio, 1, 0);
            cProprias.IsChecked = true;
        }

        var rolagem = new WC.ScrollViewer
        {
            Content = grid,
            VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled
        };
        raiz.Children.Add(rolagem);
        w.Content = raiz;
        LogView.Atalho(w, "C3DCOPIARLAYERS");

        Resultado? resultado = null;
        ok.Click += (_, _) =>
        {
            var escolhas = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach ((Linha l, WC.CheckBox m, WC.ComboBox c) in combos)
                escolhas[l.Xref.Nome] = m.IsChecked == true ? (c.SelectedItem as Item)?.Fonte?.Chave : null;
            resultado = new Resultado(escolhas, cProprias.IsChecked == true);
            w.DialogResult = true;
        };

        return AcApp.ShowModalWindow(w) == true ? resultado : null;
    }

    private static WC.TextBlock Cabecalho(string texto, ToolTheme t, string dica) => new()
    {
        Text = texto,
        FontWeight = SW.FontWeights.Bold,
        Foreground = t.Text,
        Margin = new SW.Thickness(0, 0, 8, 4),
        ToolTip = dica
    };
    private static void Celula(WC.Grid g, SW.UIElement e, int linha, int coluna)
    {
        WC.Grid.SetRow(e, linha);
        WC.Grid.SetColumn(e, coluna);
        g.Children.Add(e);
    }
}
