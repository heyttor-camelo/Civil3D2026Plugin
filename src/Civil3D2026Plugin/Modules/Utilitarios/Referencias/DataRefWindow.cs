using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WD = System.Windows.Data;

namespace Civil3D2026Plugin.Modules.Utilitarios.Referencias;

/// <summary>
/// Janela do C3DREFERENCIAS: desenhos de origem das referencias (data shortcuts) em cima, objetos
/// referenciados embaixo. Trocar origem (com a sugestao da revisao do desenho atual) e remover
/// duplicadas ("RUA 01 (1)"). Roda dentro do comando (modal), entao cada acao mexe no desenho na hora.
/// </summary>
internal sealed class DataRefWindow : SW.Window
{
    private readonly ToolTheme T = ToolTheme.Current;
    private readonly AcadDb.Database _db;
    private readonly string? _desenho;

    private readonly WC.ListView _origens = new();
    private readonly WC.ListView _objetos = new();
    private readonly WC.TextBlock _status = new();
    private readonly WC.Button _btTrocar, _btSugestao, _btDuplicadas;

    private List<DataRefItem> _itens = new();
    private List<DataRefSource> _fontes = new();

    public static void Abrir(AcadDb.Database db, string? desenho)
    {
        DataRefWindow w = new(db, desenho);
        AcApp.ShowModalWindow(w);
    }

    private DataRefWindow(AcadDb.Database db, string? desenho)
    {
        _db = db;
        _desenho = desenho;

        Title = "Referencias de data shortcuts";
        Width = 980;
        Height = 640;
        MinWidth = 700;
        MinHeight = 420;
        ShowInTaskbar = false;
        WindowStartupLocation = SW.WindowStartupLocation.CenterScreen;
        FontFamily = new System.Windows.Media.FontFamily("Arial");
        FontSize = 12;
        Background = T.Back;
        Foreground = T.Text;
        ToolStyles.Aplicar(Resources, T);
        LogView.Atalho(this, DataRefCore.Modulo);

        _btTrocar = Btn("Trocar origem...", TrocarOrigem,
            "Aponta todas as referencias do desenho de origem selecionado para outro DWG (o Repair Broken References do Civil, de uma vez).");
        _btSugestao = Btn("Usar sugestao", UsarSugestao,
            "Troca a origem pelo DWG sugerido: o mesmo arquivo com a revisao do desenho atual (ex. ..._IMP_R00 vira ..._IMP_R02). Sem selecao, vale para todas as origens com sugestao.");
        _btDuplicadas = Btn("Remover duplicadas", RemoverDuplicadas,
            "Apaga as copias repetidas da mesma referencia (ex. \"RUA 01 (1)\") que nao tem nada ligado; a que tem corredor, sample lines ou profile view fica e volta ao nome original.");

        WC.DockPanel root = new() { Margin = new SW.Thickness(12) };

        WC.TextBlock hint = new()
        {
            Text = "Ao copiar o desenho para uma nova revisao, as referencias continuam apontando para o arquivo da revisao anterior. " +
                   "Troque a origem aqui em vez de criar as referencias de novo; se ja ficaram copias com (1), remova as duplicadas.",
            TextWrapping = SW.TextWrapping.Wrap,
            Foreground = T.Muted,
            Margin = new SW.Thickness(0, 0, 0, 8)
        };
        WC.DockPanel.SetDock(hint, WC.Dock.Top);
        root.Children.Add(hint);

        WC.DockPanel rodape = new() { Margin = new SW.Thickness(0, 8, 0, 0), LastChildFill = true };
        WC.Button fechar = Btn("Fechar", Close, "Fecha a janela. U (desfazer) depois de fechar volta a remocao das duplicadas.");
        fechar.IsCancel = true;
        WC.Button reler = Btn("Reler", Reler, "Le de novo as referencias do desenho.");
        WC.DockPanel.SetDock(fechar, WC.Dock.Right);
        WC.DockPanel.SetDock(reler, WC.Dock.Right);
        WC.DockPanel.SetDock(_btDuplicadas, WC.Dock.Left);
        rodape.Children.Add(fechar);
        rodape.Children.Add(reler);
        rodape.Children.Add(_btDuplicadas);
        _status.Foreground = T.Muted;
        _status.VerticalAlignment = SW.VerticalAlignment.Center;
        _status.TextTrimming = SW.TextTrimming.CharacterEllipsis;
        _status.Margin = new SW.Thickness(8, 0, 8, 0);
        rodape.Children.Add(_status);
        WC.DockPanel.SetDock(rodape, WC.Dock.Bottom);
        root.Children.Add(rodape);

        WC.Grid grid = new();
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = new SW.GridLength(2, SW.GridUnitType.Star) });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
        grid.RowDefinitions.Add(new WC.RowDefinition { Height = new SW.GridLength(3, SW.GridUnitType.Star) });

        grid.Children.Add(Rotulo("Desenhos de origem", 0));
        Lista(_origens,
            ("Arquivo", "Arquivo", 230),
            ("Situacao", "SituacaoTexto", 130),
            ("Objetos", "Quantidade", 70),
            ("Sugestao", "SugestaoTexto", 230),
            ("Pasta", "Pasta", 400));
        _origens.SelectionMode = WC.SelectionMode.Single;
        _origens.SelectionChanged += (_, _) => Botoes();
        WC.Grid.SetRow(_origens, 1);
        grid.Children.Add(_origens);

        WC.StackPanel acoes = new() { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 6, 0, 0) };
        acoes.Children.Add(_btTrocar);
        acoes.Children.Add(_btSugestao);
        WC.Grid.SetRow(acoes, 2);
        grid.Children.Add(acoes);

        grid.Children.Add(Rotulo("Objetos referenciados", 3));
        Lista(_objetos,
            ("Tipo", "Tipo", 130),
            ("Nome", "Nome", 200),
            ("Situacao", "Situacao", 150),
            ("Origem", "Arquivo", 250),
            ("Perfis", "PerfisTexto", 220));
        WC.Grid.SetRow(_objetos, 4);
        grid.Children.Add(_objetos);

        root.Children.Add(grid);
        Content = root;

        Loaded += (_, _) => Reler();
    }

    // ------------------------------------------------------------------ dados

    private void Reler()
    {
        try
        {
            _itens = DataRefCore.Ler(_db);
            _fontes = DataRefCore.Origens(_itens, _desenho);
        }
        catch (Exception ex)
        {
            PluginLog.Erro(DataRefCore.Modulo, "leitura das referencias", ex);
            _status.Text = "Falha ao ler as referencias (detalhes no log, Ctrl+Shift+L).";
            return;
        }

        _origens.ItemsSource = _fontes.Select(f => new LinhaOrigem(f)).ToList();
        _objetos.ItemsSource = _itens.Select(i => new LinhaObjeto(i)).ToList();

        int quebradas = _itens.Count(i => i.Quebrada);
        int dup = _itens.Count(i => i.DuplicataDe != null);
        _status.Text = _itens.Count == 0
            ? "Nenhuma referencia de data shortcut neste desenho."
            : $"{_itens.Count} referencias, {quebradas} com origem nao encontrada, {dup} duplicadas.";
        PluginLog.Info(DataRefCore.Modulo, _status.Text);
        Botoes();
    }

    private void Botoes()
    {
        _btTrocar.IsEnabled = _origens.SelectedItem is LinhaOrigem;
        _btSugestao.IsEnabled = _origens.SelectedItem is LinhaOrigem l ? l.Fonte.Sugestao != null : _fontes.Any(f => f.Sugestao != null);
        _btDuplicadas.IsEnabled = _itens.Any(i => i.DuplicataDe != null);
    }

    // ------------------------------------------------------------------ acoes

    private void TrocarOrigem()
    {
        if (_origens.SelectedItem is not LinhaOrigem l)
            return;

        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Novo desenho de origem",
            Filter = "Desenhos (*.dwg)|*.dwg",
            CheckFileExists = true
        };
        string? pasta = l.Fonte.Sugestao != null ? Path.GetDirectoryName(l.Fonte.Sugestao)
                       : Directory.Exists(l.Fonte.Pasta) ? l.Fonte.Pasta
                       : Path.GetDirectoryName(_desenho ?? "");
        if (!string.IsNullOrEmpty(pasta) && Directory.Exists(pasta))
            dlg.InitialDirectory = pasta;
        if (l.Fonte.Sugestao != null)
            dlg.FileName = Path.GetFileName(l.Fonte.Sugestao);

        if (dlg.ShowDialog(this) != true)
            return;

        Aplicar(new[] { (l.Fonte, dlg.FileName) });
    }

    private void UsarSugestao()
    {
        IEnumerable<DataRefSource> alvo = _origens.SelectedItem is LinhaOrigem l
            ? new[] { l.Fonte }
            : _fontes;
        var pares = alvo.Where(f => f.Sugestao != null).Select(f => (f, f.Sugestao!)).ToList();
        if (pares.Count > 0)
            Aplicar(pares);
    }

    private void Aplicar(IEnumerable<(DataRefSource Fonte, string Novo)> pares)
    {
        var lista = pares.Where(p => !p.Novo.Equals(p.Fonte.Caminho, StringComparison.OrdinalIgnoreCase)).ToList();
        if (lista.Count == 0)
            return;

        var sb = new StringBuilder();
        foreach ((DataRefSource f, string novo) in lista)
        {
            sb.AppendLine($"{f.Itens.Count} referencias de {f.Arquivo}");
            sb.AppendLine($"    passam a apontar para {novo}");
            sb.AppendLine($"    ({string.Join(", ", f.Itens.Select(i => i.Nome).Take(12))}{(f.Itens.Count > 12 ? ", ..." : "")})");
        }

        sb.AppendLine();
        sb.AppendLine("Nada e apagado: os objetos ligados (corredores, sample lines, profile views, rotulos) continuam nas mesmas referencias.");
        sb.AppendLine("Para voltar: Trocar origem de novo apontando para o arquivo antigo, ou fechar o desenho sem salvar.");

        if (SW.MessageBox.Show(this, sb.ToString(), "Trocar origem das referencias",
                SW.MessageBoxButton.OKCancel, SW.MessageBoxImage.Question) != SW.MessageBoxResult.OK)
            return;

        int ok = 0;
        var falhas = new List<string>();
        using (PluginLog.Medir(DataRefCore.Modulo, "troca de origem"))
        {
            foreach ((DataRefSource f, string novo) in lista)
            {
                (int o, List<string> fl) = DataRefCore.TrocarOrigem(f.Itens, novo);
                ok += o;
                falhas.AddRange(fl);
            }
        }

        Reler();
        string msg = $"{ok} referencias apontadas para a nova origem.";
        if (falhas.Count > 0)
        {
            msg += $"\n\nNao trocadas ({falhas.Count}):\n" + string.Join("\n", falhas.Take(15)) +
                   (falhas.Count > 15 ? "\n..." : "") +
                   "\n\nO Civil so troca a origem de referencia que esta quebrada. Detalhes no log (Ctrl+Shift+L).";
        }

        SW.MessageBox.Show(this, msg, "Trocar origem das referencias", SW.MessageBoxButton.OK,
            falhas.Count > 0 ? SW.MessageBoxImage.Warning : SW.MessageBoxImage.Information);
    }

    private void RemoverDuplicadas()
    {
        List<DataRefDupGroup> planos;
        try
        {
            Cursor = System.Windows.Input.Cursors.Wait;
            planos = DataRefCore.PlanejarRemocao(_db, _itens);
        }
        catch (Exception ex)
        {
            PluginLog.Erro(DataRefCore.Modulo, "analise das duplicadas", ex);
            SW.MessageBox.Show(this, "Falha ao analisar as duplicadas. Detalhes no log (Ctrl+Shift+L).", Title);
            return;
        }
        finally
        {
            Cursor = null;
        }

        if (planos.Count == 0)
            return;

        List<DataRefDupGroup> ok = planos.Where(p => p.Bloqueio == null).ToList();
        List<DataRefDupGroup> bloq = planos.Where(p => p.Bloqueio != null).ToList();

        var sb = new StringBuilder();
        if (ok.Count > 0)
        {
            sb.AppendLine("Serao apagadas:");
            foreach (DataRefDupGroup p in ok)
            {
                foreach (DataRefItem r in p.Remover)
                    sb.AppendLine($"    {r.Tipo} \"{r.Nome}\" ({r.Arquivo}){(r.Filhos.Count > 0 ? $", com {r.Filhos.Count} perfis" : "")}");
            }

            sb.AppendLine();
            sb.AppendLine("Ficam (com o que esta ligado a elas):");
            foreach (DataRefDupGroup p in ok)
            {
                DataRefItem m = p.Manter!;
                string extra = m.Dependentes.Count > 0 ? " - ligados: " + DataRefCore.Resumo(m.Dependentes) : "";
                string nome = m.Nome != m.NomeBase ? $"\"{m.Nome}\", volta a se chamar \"{m.NomeBase}\"" : $"\"{m.Nome}\"";
                sb.AppendLine($"    {m.Tipo} {nome} ({m.Arquivo}){extra}");
                if (m.Quebrada)
                    sb.AppendLine("        origem nao encontrada: troque a origem depois");
            }
        }

        if (bloq.Count > 0)
        {
            if (sb.Length > 0)
                sb.AppendLine();
            sb.AppendLine("Ficam como estao (as duas copias tem objetos ligados; junte a mao):");
            foreach (DataRefDupGroup p in bloq)
                sb.AppendLine($"    {p.Itens[0].NomeBase}: {p.Bloqueio}");
        }

        if (ok.Count == 0)
        {
            SW.MessageBox.Show(this, sb.ToString(), "Remover duplicadas", SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
            return;
        }

        sb.AppendLine();
        sb.AppendLine("Para desfazer: U depois de fechar esta janela.");
        if (SW.MessageBox.Show(this, sb.ToString(), "Remover duplicadas", SW.MessageBoxButton.OKCancel,
                SW.MessageBoxImage.Question) != SW.MessageBoxResult.OK)
            return;

        (int apagados, List<string> erros) = DataRefCore.Remover(_db, ok);
        Reler();
        string msg = $"{apagados} duplicadas apagadas.";
        if (erros.Count > 0)
            msg += "\n\nNao apagadas:\n" + string.Join("\n", erros.Take(15)) + "\n\nDetalhes no log (Ctrl+Shift+L).";
        SW.MessageBox.Show(this, msg, "Remover duplicadas", SW.MessageBoxButton.OK,
            erros.Count > 0 ? SW.MessageBoxImage.Warning : SW.MessageBoxImage.Information);
    }

    // ------------------------------------------------------------------ interface

    private WC.TextBlock Rotulo(string texto, int linha)
    {
        WC.TextBlock t = new()
        {
            Text = texto,
            FontWeight = SW.FontWeights.Bold,
            Foreground = T.Text,
            Margin = new SW.Thickness(0, linha == 0 ? 0 : 10, 0, 4)
        };
        WC.Grid.SetRow(t, linha);
        return t;
    }

    private void Lista(WC.ListView lv, params (string Titulo, string Campo, double Largura)[] colunas)
    {
        WC.GridView gv = new();
        foreach ((string titulo, string campo, double largura) in colunas)
            gv.Columns.Add(new WC.GridViewColumn { Header = titulo, Width = largura, DisplayMemberBinding = new WD.Binding(campo) });
        lv.View = gv;
        lv.Background = T.Pane;
        lv.Foreground = T.Text;
        lv.BorderBrush = T.Line;

        SW.Style item = new(typeof(WC.ListViewItem));
        item.Setters.Add(new SW.Setter(WC.Control.ForegroundProperty, T.Text));
        item.Setters.Add(new SW.Setter(SW.FrameworkElement.ToolTipProperty, new WD.Binding("Dica")));
        lv.ItemContainerStyle = item;
    }

    private WC.Button Btn(string text, Action action, string dica)
    {
        WC.Button b = new()
        {
            Content = text,
            MinWidth = 90,
            Padding = new SW.Thickness(10, 3, 10, 3),
            Margin = new SW.Thickness(0, 0, 6, 0),
            ToolTip = dica
        };
        b.Click += (_, _) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                PluginLog.Erro(DataRefCore.Modulo, text, ex);
                SW.MessageBox.Show(this, ex.Message + "\n\nDetalhes no log (Ctrl+Shift+L).", Title, SW.MessageBoxButton.OK, SW.MessageBoxImage.Error);
            }
        };
        return b;
    }

    // Linhas das listas (propriedades para o binding).

    private sealed class LinhaOrigem
    {
        public LinhaOrigem(DataRefSource f) => Fonte = f;
        public DataRefSource Fonte { get; }
        public string Arquivo => string.IsNullOrEmpty(Fonte.Caminho) ? "(sem caminho)" : Fonte.Arquivo;
        public string Pasta => Fonte.Pasta;
        public int Quantidade => Fonte.Itens.Count;
        public string SituacaoTexto => Fonte.Existe ? "Encontrado" : "Nao encontrado";
        public string SugestaoTexto => Fonte.Sugestao is null ? "" : Path.GetFileName(Fonte.Sugestao);
        public string Dica => Fonte.Caminho + (Fonte.Sugestao is null ? "" : "\nSugestao: " + Fonte.Sugestao);
    }

    private sealed class LinhaObjeto
    {
        private readonly DataRefItem _i;
        public LinhaObjeto(DataRefItem i) => _i = i;
        public string Tipo => _i.Tipo;
        public string Nome => _i.Nome;
        public string Situacao => _i.DuplicataDe != null ? $"Duplicada de {_i.DuplicataDe}" : _i.Situacao;
        public string Arquivo => _i.Arquivo;
        public string PerfisTexto => string.Join(", ", _i.NomesFilhos);
        public string Dica => _i.Origem + (_i.Desatualizada ? "\nDesatualizada: use Synchronize References do Civil." : "");
    }
}
