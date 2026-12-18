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
/// Janela do C3DCOPIARLAYERS: um xref deste desenho por linha e, ao lado, de qual xref do
/// arquivo de origem vem a formatacao das layers. Mostra quantas layers tem o mesmo nome.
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
        ToolTheme t = ToolTheme.Current;
        var w = new SW.Window
        {
            Title = modoViewport ? "VP overrides de outro DWG: correspondencia de xrefs" : "Propriedades de layer de outro DWG",
            Width = 860,
            Height = Math.Min(640, 250 + 30 * Math.Max(1, linhas.Count)),
            MinWidth = 640,
            MinHeight = 260,
            ShowInTaskbar = false,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen,
            FontFamily = new System.Windows.Media.FontFamily("Arial"),
            FontSize = 12,
            Background = t.Back,
            Foreground = t.Text
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.DockPanel { Margin = new SW.Thickness(12) };

        var dica = new WC.TextBlock
        {
            Text = modoViewport
                ? $"Origem: {arquivoOrigem}. Para cada xref deste desenho, escolha de qual xref da origem vem o VP Freeze e os VP overrides. " +
                  "Xrefs de arquivos diferentes servem, desde que as layers tenham o mesmo nome."
                : $"Origem: {arquivoOrigem}. Para cada xref deste desenho, escolha de qual xref da origem vem a formatacao das layers. " +
                  "Xrefs de arquivos diferentes servem, desde que as layers tenham o mesmo nome.",
            TextWrapping = SW.TextWrapping.Wrap,
            Foreground = t.Muted,
            Margin = new SW.Thickness(0, 0, 0, 8)
        };
        WC.DockPanel.SetDock(dica, WC.Dock.Top);
        raiz.Children.Add(dica);

        // Rodape: layers proprias + botoes.
        var rodape = new WC.DockPanel { Margin = new SW.Thickness(0, 10, 0, 0) };
        var cProprias = new WC.CheckBox
        {
            Content = "Layers deste desenho (pelo nome)",
            IsChecked = incluirProprias,
            VerticalAlignment = SW.VerticalAlignment.Center,
            ToolTip = $"Copia tambem as layers que nao sao de xref, casando pelo nome com as layers proprias de {arquivoOrigem}. " +
                      $"Mesmo nome nos dois: {propriasEmComum}."
        };
        var botoes = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        var ok = new WC.Button { Content = modoViewport ? "Aplicar" : "Copiar layers", Padding = new SW.Thickness(14, 4, 14, 4), Margin = new SW.Thickness(0, 0, 6, 0), IsDefault = true,
            ToolTip = modoViewport
                ? "Aplica nas viewports marcadas o VP Freeze e os VP overrides (cor, linetype, lineweight, plot style, transparencia) da viewport de origem."
                : "Aplica On, Freeze, Lock, Color, Linetype, Lineweight, Transparency e Plot. U desfaz." };
        var cancelar = new WC.Button { Content = "Cancelar", Padding = new SW.Thickness(14, 4, 14, 4), IsCancel = true };
        botoes.Children.Add(ok);
        botoes.Children.Add(cancelar);
        WC.DockPanel.SetDock(botoes, WC.Dock.Right);
        rodape.Children.Add(botoes);
        if (!modoViewport)
            rodape.Children.Add(cProprias);
        WC.DockPanel.SetDock(rodape, WC.Dock.Bottom);
        raiz.Children.Add(rodape);

        // Tabela: xref daqui | copiar de | layers em comum.
        var grid = new WC.Grid();
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1.4, SW.GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(120) });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        Celula(grid, Cabecalho("Xref neste desenho", t), 0, 0);
        Celula(grid, Cabecalho("Copiar formatacao de", t), 0, 1);
        Celula(grid, Cabecalho("Layers em comum", t), 0, 2);

        var combos = new List<(Linha Linha, WC.ComboBox Combo)>();
        int r = 1;
        foreach (Linha l in linhas)
        {
            grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            var nome = new WC.TextBlock
            {
                Text = l.Xref.Nome,
                VerticalAlignment = SW.VerticalAlignment.Center,
                TextTrimming = SW.TextTrimming.CharacterEllipsis,
                ToolTip = $"{l.Xref.Caminho}\n{l.Layers} layers"
            };
            Celula(grid, nome, r, 0);

            var itens = new List<Item> { new(null, "Nao copiar") };
            itens.AddRange(fontes.Select(f => new Item(f, f.Texto)));
            var combo = new WC.ComboBox { ItemsSource = itens, Margin = new SW.Thickness(0, 2, 8, 2) };
            combo.SelectedItem = itens.FirstOrDefault(i => i.Fonte?.Chave == l.Sugestao) ?? itens[0];
            Celula(grid, combo, r, 1);

            var comum = new WC.TextBlock { VerticalAlignment = SW.VerticalAlignment.Center };
            void Atualizar()
            {
                var item = combo.SelectedItem as Item;
                if (item?.Fonte is null)
                {
                    comum.Text = "";
                    combo.ToolTip = modoViewport ? "VP Freeze e VP overrides das layers deste xref ficam como estao." : "As propriedades das layers deste xref nao mudam.";
                    return;
                }
                int n = l.Comuns.TryGetValue(item.Fonte.Chave, out int c) ? c : 0;
                comum.Text = $"{n} de {l.Layers}";
                comum.Foreground = n == 0 ? t.Muted : t.Text;
                combo.ToolTip = item.Fonte.Dica;
            }
            combo.SelectionChanged += (_, _) => Atualizar();
            Atualizar();
            Celula(grid, comum, r, 2);

            combos.Add((l, combo));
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
            foreach ((Linha l, WC.ComboBox c) in combos)
                escolhas[l.Xref.Nome] = (c.SelectedItem as Item)?.Fonte?.Chave;
            resultado = new Resultado(escolhas, cProprias.IsChecked == true);
            w.DialogResult = true;
        };

        return AcApp.ShowModalWindow(w) == true ? resultado : null;
    }

    private static WC.TextBlock Cabecalho(string texto, ToolTheme t) => new()
    {
        Text = texto,
        FontWeight = SW.FontWeights.Bold,
        Foreground = t.Text,
        Margin = new SW.Thickness(0, 0, 8, 4)
    };

    private static void Celula(WC.Grid g, SW.UIElement e, int linha, int coluna)
    {
        WC.Grid.SetRow(e, linha);
        WC.Grid.SetColumn(e, coluna);
        g.Children.Add(e);
    }
}
