using System;
using System.Collections.Generic;
using System.Linq;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>
/// Janela de correspondencia de xrefs (C3DCOPIARLAYERS e Importar VP overrides do C3DLAYOUT): um
/// xref deste desenho por linha, a caixa Copiar, o xref da origem e quantas layers tem o mesmo nome.
/// Redimensionavel: a coluna Origem estica com a janela (pedido de 18/12/2026, 2.174.2).
/// Windows Forms com aparencia nativa do Windows (janela clara, compacta), de proposito: pedido do
/// Heyvid em 18/12/2026 (como a do C3DWEEDFEATURES); a explicacao fica no "?" da barra de titulo e
/// nas dicas ao pousar o cursor, nao em texto solto na janela.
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
        (WF.Form f, Func<Resultado?> resultado) = Criar(arquivoOrigem, fontes, linhas, incluirProprias, propriasEmComum, modoViewport);
        using (f)
            return AcApp.ShowModalDialog(f) == WF.DialogResult.OK ? resultado() : null;
    }

    /// <summary>
    /// Monta a janela sem depender do AutoCAD, para poder ser aberta e fotografada fora do Civil
    /// (conferencia do layout por script). O segundo item devolve as escolhas depois do OK.
    /// </summary>
    internal static (WF.Form Janela, Func<Resultado?> Resultado) Criar(string arquivoOrigem, List<Fonte> fontes, List<Linha> linhas,
        bool incluirProprias, int propriasEmComum, bool modoViewport = false)
    {
        string titulo = modoViewport ? "VP overrides de outro DWG" : "Propriedades de layer de outro DWG";
        string ajuda = (modoViewport
                           ? "Para cada xref deste desenho, escolha de qual xref da origem vem o VP Freeze e os VP overrides (Color, Linetype, Lineweight, Plot Style, Transparency)."
                           : "Para cada xref deste desenho, escolha de qual xref da origem vem as propriedades das layers (On, Freeze, Lock, Color, Linetype, Lineweight, Transparency, Plot).") +
                       "\n\nXrefs de arquivos diferentes servem, desde que as layers tenham o mesmo nome: XREF_A|EIXO na origem vale para XREF_B|EIXO aqui." +
                       "\n\nCopiar: marque os xrefs que recebem a formatacao; desmarcado, as layers do xref ficam como estao." +
                       "\nComuns: layers do xref com o mesmo nome na origem." +
                       (modoViewport ? "" : "\nNon-XREF layers: copia tambem as layers do proprio desenho, pelo nome.") +
                       $"\n\nOrigem: {arquivoOrigem}";

        var f = new WF.Form
        {
            Text = titulo,
            Font = new SD.Font("Segoe UI", 9f),
            AutoScaleMode = WF.AutoScaleMode.Dpi,
            AutoScaleDimensions = new SD.SizeF(96f, 96f),
            FormBorderStyle = WF.FormBorderStyle.Sizable,
            SizeGripStyle = WF.SizeGripStyle.Show,
            MaximizeBox = false,
            MinimizeBox = false,
            HelpButton = true,
            ShowIcon = false,
            ShowInTaskbar = false,
            StartPosition = WF.FormStartPosition.CenterParent,
            Padding = new WF.Padding(8)
        };
        var dicas = new WF.ToolTip { AutoPopDelay = 20000 };

        // Tabela: copiar | xref daqui | origem | layers em comum.
        var tabela = new WF.TableLayoutPanel
        {
            ColumnCount = 4,
            AutoSize = true,
            AutoSizeMode = WF.AutoSizeMode.GrowAndShrink,
            Dock = WF.DockStyle.Top,
            Margin = new WF.Padding(0)
        };
        // A coluna da origem estica com a janela; as outras ficam do tamanho do conteudo.
        for (int i = 0; i < 4; i++)
            tabela.ColumnStyles.Add(i == 2 ? new WF.ColumnStyle(WF.SizeType.Percent, 100f) : new WF.ColumnStyle(WF.SizeType.AutoSize));

        WF.Label Titulo(string texto, string dica)
        {
            var l = new WF.Label { Text = texto, AutoSize = true, Margin = new WF.Padding(3, 0, 8, 4) };
            dicas.SetToolTip(l, dica);
            return l;
        }
        tabela.Controls.Add(Titulo("Copiar", "Marque os xrefs que recebem a formatacao. Desmarcado: as layers do xref ficam como estao."), 0, 0);
        tabela.Controls.Add(Titulo("Xref", "Xrefs deste desenho."), 1, 0);
        tabela.Controls.Add(Titulo("Origem", $"Xref de {arquivoOrigem} de onde vem a formatacao."), 2, 0);
        tabela.Controls.Add(Titulo("Comuns", "Layers do xref com o mesmo nome na origem."), 3, 0);

        int larguraLista = 300;
        foreach (Fonte fonte in fontes)
            larguraLista = Math.Max(larguraLista, WF.TextRenderer.MeasureText(fonte.Texto, f.Font).Width + 24);

        var Vazio = new Item(null, "---");
        var combos = new List<(Linha Linha, WF.ComboBox Combo, WF.CheckBox Copiar)>();
        int r = 1;
        foreach (Linha l in linhas)
        {
            List<Item> itens = fontes.Select(x => new Item(x, x.Texto)).ToList();
            Item? sugerido = itens.FirstOrDefault(i => i.Fonte!.Chave == l.Sugestao);
            Item? ultimo = sugerido ?? itens.OrderByDescending(i => l.Comuns.TryGetValue(i.Fonte!.Chave, out int n) ? n : 0).FirstOrDefault();

            var copiar = new WF.CheckBox { AutoSize = true, Anchor = WF.AnchorStyles.None, Margin = new WF.Padding(3, 3, 3, 0) };
            dicas.SetToolTip(copiar, "Marcado: este xref recebe a formatacao da origem escolhida.");

            var nome = new WF.Label { Text = l.Xref.Nome, AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 0, 8, 0) };
            dicas.SetToolTip(nome, $"{l.Xref.Caminho}\n{l.Layers} layers");

            var combo = new WF.ComboBox
            {
                DropDownStyle = WF.ComboBoxStyle.DropDownList,
                DropDownWidth = Math.Min(larguraLista, 700),
                Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right,
                Margin = new WF.Padding(3, 2, 8, 2)
            };
            var comum = new WF.Label { AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 0, 3, 0) };

            void Atualizar()
            {
                if (combo.SelectedItem is not Item { Fonte: not null } item)
                {
                    comum.Text = "";
                    dicas.SetToolTip(combo, null);
                    return;
                }
                ultimo = item;
                int n = l.Comuns.TryGetValue(item.Fonte.Chave, out int c) ? c : 0;
                comum.Text = $"{n} de {l.Layers}";
                dicas.SetToolTip(combo, item.Fonte.Dica);
            }
            void Marcar(bool ignora)
            {
                combo.Items.Clear();
                if (ignora || ultimo is null)
                {
                    combo.Items.Add(Vazio);
                    combo.SelectedIndex = 0;
                    combo.Enabled = false;
                }
                else
                {
                    combo.Items.AddRange(itens.Cast<object>().ToArray());
                    combo.SelectedItem = ultimo;
                    combo.Enabled = true;
                }
                Atualizar();
            }
            combo.SelectedIndexChanged += (_, _) => Atualizar();
            copiar.Checked = sugerido is not null;
            Marcar(!copiar.Checked);
            copiar.CheckedChanged += (_, _) => Marcar(!copiar.Checked);

            tabela.Controls.Add(copiar, 0, r);
            tabela.Controls.Add(nome, 1, r);
            tabela.Controls.Add(combo, 2, r);
            tabela.Controls.Add(comum, 3, r);
            combos.Add((l, combo, copiar));
            r++;
        }

        if (linhas.Count == 0)
        {
            var vazio = new WF.Label { Text = "Este desenho nao tem xrefs.", AutoSize = true, Margin = new WF.Padding(3, 4, 3, 4) };
            tabela.Controls.Add(vazio, 0, 1);
            tabela.SetColumnSpan(vazio, 4);
        }

        // A tabela ocupa a janela (redimensionavel); so rola se houver xrefs demais para a tela.
        var painel = new WF.Panel { AutoScroll = true, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        painel.Controls.Add(tabela);

        // Rodape: layers sem xref a esquerda, botoes a direita.
        var cProprias = new WF.CheckBox
        {
            Text = "Non-XREF layers",
            AutoSize = true,
            Checked = incluirProprias || linhas.Count == 0,
            Anchor = WF.AnchorStyles.Left,
            Visible = !modoViewport
        };
        dicas.SetToolTip(cProprias, $"Copia tambem as layers que nao sao de xref, pelo nome, das layers de {arquivoOrigem}.\nMesmo nome nos dois: {propriasEmComum}.");
        var ok = new WF.Button { Text = modoViewport ? "Aplicar" : "Copiar", AutoSize = true, MinimumSize = new SD.Size(80, 0), FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Right };
        var cancelar = new WF.Button { Text = "Cancelar", AutoSize = true, MinimumSize = new SD.Size(80, 0), FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Right, DialogResult = WF.DialogResult.Cancel };
        dicas.SetToolTip(ok, modoViewport
            ? "Aplica nas viewports marcadas o VP Freeze e os VP overrides da viewport de origem."
            : "Aplica as propriedades das layers. U desfaz.");

        var rodape = new WF.TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 10, 0, 0) };
        rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        rodape.Controls.Add(cProprias, 0, 0);
        rodape.Controls.Add(ok, 1, 0);
        rodape.Controls.Add(cancelar, 2, 0);

        var raiz = new WF.TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        raiz.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        raiz.Controls.Add(painel, 0, 0);
        raiz.Controls.Add(rodape, 0, 1);
        f.Controls.Add(raiz);

        // Tamanho inicial: tudo visivel sem rolagem (limitado a tela); depois o usuario redimensiona.
        f.Load += (_, _) =>
        {
            float esc = f.DeviceDpi / 96f;
            int[] largura = new int[4];
            foreach (WF.Control c in tabela.Controls)
            {
                int col = tabela.GetColumn(c);
                if (tabela.GetColumnSpan(c) == 1 && col != 2)
                    largura[col] = Math.Max(largura[col], c.PreferredSize.Width + c.Margin.Horizontal);
            }
            // Origem: larga o bastante para o nome mais comprido da lista (+ seta), ate metade da tela.
            int maior = fontes.Count == 0 ? 0 : fontes.Max(x => WF.TextRenderer.MeasureText(x.Texto, f.Font).Width);
            largura[2] = Math.Max((int)(360 * esc), Math.Min(maior + (int)(40 * esc), WF.Screen.FromControl(f).WorkingArea.Width / 2));
            largura[3] = Math.Max(largura[3], (int)(80 * esc));
            int w = largura.Sum() + f.Padding.Horizontal + (int)(12 * esc);
            int h = tabela.GetPreferredSize(new SD.Size(w, 0)).Height + rodape.PreferredSize.Height + rodape.Margin.Vertical +
                    f.Padding.Vertical + (int)(8 * esc);
            SD.Rectangle tela = WF.Screen.FromControl(f).WorkingArea;
            f.MinimumSize = new SD.Size((int)(480 * esc), (int)(170 * esc));
            f.ClientSize = new SD.Size(Math.Min(w, (int)(tela.Width * 0.9)), Math.Min(h, (int)(tela.Height * 0.8)));
            f.Location = new SD.Point(tela.Left + (tela.Width - f.Width) / 2, tela.Top + (tela.Height - f.Height) / 2);
        };
        f.AcceptButton = ok;
        // Sem CancelButton: Esc nao fecha nenhuma janela (decisao do Heyvid, 19/12/2026); so Cancelar ou o X.

        // "?" da barra de titulo (e F1): a explicacao completa.
        void Ajuda() => WF.MessageBox.Show(f, ajuda, titulo, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
        f.HelpButtonClicked += (_, e) =>
        {
            e.Cancel = true;
            Ajuda();
        };
        f.HelpRequested += (_, e) =>
        {
            e.Handled = true;
            Ajuda();
        };

        Resultado? resultado = null;
        ok.Click += (_, _) =>
        {
            var escolhas = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach ((Linha l, WF.ComboBox c, WF.CheckBox cp) in combos)
                escolhas[l.Xref.Nome] = cp.Checked ? (c.SelectedItem as Item)?.Fonte?.Chave : null;
            resultado = new Resultado(escolhas, cProprias.Checked && !modoViewport);
            f.DialogResult = WF.DialogResult.OK;
            f.Close();
        };

        return (f, () => resultado);
    }
}
