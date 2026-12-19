using System;
using System.Collections.Generic;
using System.Linq;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.UI.Common;

/// <summary>
/// Base das janelas de dialogo do plugin no padrao do docs/DEVELOPMENT.md §8.1 (pedido do Heyvid em
/// 18/12/2026): Windows Forms com aparencia nativa (clara, Segoe UI 9, FlatStyle.System), redimensionavel,
/// abre do tamanho do conteudo, ajuda no "?" da barra de titulo (e F1), dica em cada controle, botao da
/// acao + Cancelar no rodape a direita e opcoes gerais no rodape a esquerda.
/// Nao toca em nada do AutoCAD: a janela pode ser montada e fotografada fora do Civil.
/// Uso: new DialogoNativo(...), Adicionar(...) no corpo, Validar (opcional), depois Mostrar(...) do
/// proprio comando (AcApp.ShowModalDialog(d.Form)).
/// </summary>
internal sealed class DialogoNativo
{
    public WF.Form Form { get; }
    public WF.ToolTip Dicas { get; }
    public WF.Button Acao { get; }
    public WF.Button Cancelar { get; }

    /// <summary>Corpo: uma coluna que estica com a janela; cada Adicionar vira uma linha.</summary>
    public WF.TableLayoutPanel Corpo { get; }

    /// <summary>Rodape a esquerda: opcoes gerais (caixas de marcar) ou um resumo curto.</summary>
    public WF.FlowLayoutPanel RodapeEsquerda { get; }

    /// <summary>Chamado no clique da acao; false (ou excecao com mensagem) mantem a janela aberta.</summary>
    public Func<bool>? Validar { get; set; }

    /// <summary>Largura minima do corpo (px a 96 dpi), para listas e caixas de texto.</summary>
    public int LarguraMinima { get; set; } = 300;

    /// <summary>Canto superior esquerdo na tela (null = centro da tela).</summary>
    public SD.Point? Posicao { get; set; }

    private readonly WF.Panel _rolagem;
    private readonly WF.TableLayoutPanel _rodape;

    public DialogoNativo(string titulo, string ajuda, string acao, string dicaAcao, string cancelar = "Cancelar")
    {
        Form = new WF.Form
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
        Dicas = new WF.ToolTip { AutoPopDelay = 20000 };

        Corpo = new WF.TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = WF.AutoSizeMode.GrowAndShrink,
            Dock = WF.DockStyle.Top,
            Margin = new WF.Padding(0)
        };
        Corpo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        _rolagem = new WF.Panel { AutoScroll = true, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        _rolagem.Controls.Add(Corpo);

        RodapeEsquerda = new WF.FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = WF.AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Anchor = WF.AnchorStyles.Left,
            Margin = new WF.Padding(0)
        };
        Acao = new WF.Button { Text = acao, AutoSize = true, MinimumSize = new SD.Size(80, 0), FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Right };
        Cancelar = new WF.Button { Text = cancelar, AutoSize = true, MinimumSize = new SD.Size(80, 0), FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Right, DialogResult = WF.DialogResult.Cancel };
        Dicas.SetToolTip(Acao, dicaAcao);
        Dicas.SetToolTip(Cancelar, "Fecha a janela sem aplicar nada.");

        _rodape = new WF.TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 10, 0, 0) };
        _rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        _rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        _rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        _rodape.Controls.Add(RodapeEsquerda, 0, 0);
        _rodape.Controls.Add(Acao, 1, 0);
        _rodape.Controls.Add(Cancelar, 2, 0);

        var raiz = new WF.TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        raiz.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        raiz.Controls.Add(_rolagem, 0, 0);
        raiz.Controls.Add(_rodape, 0, 1);
        Form.Controls.Add(raiz);
        Form.AcceptButton = Acao;
        // Sem CancelButton: Esc nao fecha nenhuma janela (decisao do Heyvid, 19/12/2026); so Cancelar ou o X.

        Form.Load += (_, _) => AjustarTamanho();

        void Ajuda() => WF.MessageBox.Show(Form, ajuda, titulo, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
        Form.HelpButtonClicked += (_, e) =>
        {
            e.Cancel = true;
            Ajuda();
        };
        Form.HelpRequested += (_, e) =>
        {
            e.Handled = true;
            Ajuda();
        };

        Acao.Click += (_, _) =>
        {
            try
            {
                if (Validar is not null && !Validar())
                    return;
            }
            catch (Exception ex)
            {
                // erro dentro da janela nao derruba nada: vai para o log e o usuario ve so o aviso (§8.1, regra 13)
                Registrar("JANELA", "Falha ao validar a janela \"" + titulo + "\"", ex);
                Aviso(ex.Message);
                return;
            }
            Form.DialogResult = WF.DialogResult.OK;
            Form.Close();
        };
    }

    /// <summary>
    /// Manda uma falha de evento da janela para o log do plugin. Fora do Civil (janela montada so para fotografar) o
    /// log nao existe: por isso a chamada fica isolada em dois metodos e qualquer erro dela e ignorado.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static void Registrar(string modulo, string texto, Exception? ex)
    {
        try { NoLog(modulo, texto, ex); }
        catch (Exception) { /* sem AutoCAD carregado nao ha log */ }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void NoLog(string modulo, string texto, Exception? ex)
    {
        if (ex != null) Infrastructure.PluginLog.Erro(modulo, texto, ex);
        else Infrastructure.PluginLog.Aviso(modulo, texto);
    }

    /// <summary>Mensagem de aviso sobre a janela (validacao).</summary>
    public void Aviso(string texto) =>
        WF.MessageBox.Show(Form, texto, Form.Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Warning);

    /// <summary>Poe a dica no controle e devolve o proprio controle.</summary>
    public T Dica<T>(T c, string? dica) where T : WF.Control
    {
        if (!string.IsNullOrEmpty(dica))
            Dicas.SetToolTip(c, dica);
        return c;
    }

    /// <summary>Nova linha do corpo (estica na largura).</summary>
    public T Adicionar<T>(T c) where T : WF.Control
    {
        c.Dock = WF.DockStyle.Fill;
        Corpo.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        Corpo.Controls.Add(c, 0, Corpo.Controls.Count);
        return c;
    }

    /// <summary>
    /// Linha do corpo que cresce com a janela (lista grande, vista grafica). O corpo passa a ocupar a
    /// janela toda, sem rolagem: o tamanho inicial continua sendo o preferido (MinimumSize do controle).
    /// </summary>
    public T Esticar<T>(T c) where T : WF.Control
    {
        c.Dock = WF.DockStyle.Fill;
        _rolagem.AutoScroll = false;
        Corpo.AutoSize = false;
        Corpo.Dock = WF.DockStyle.Fill;
        Corpo.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        Corpo.Controls.Add(c, 0, Corpo.Controls.Count);
        return c;
    }

    /// <summary>Opcao geral no rodape, a esquerda.</summary>
    public T NoRodape<T>(T c) where T : WF.Control
    {
        c.Anchor = WF.AnchorStyles.Left;
        RodapeEsquerda.Controls.Add(c);
        return c;
    }

    // ---------------------------------------------------------------- fabricas de controles

    public WF.CheckBox Caixa(string texto, bool marcada, string? dica) =>
        Dica(new WF.CheckBox { Text = texto, Checked = marcada, AutoSize = true, FlatStyle = WF.FlatStyle.System, Margin = new WF.Padding(3, 2, 3, 2) }, dica);

    public WF.RadioButton Opcao(string texto, bool marcada, string? dica) =>
        Dica(new WF.RadioButton { Text = texto, Checked = marcada, AutoSize = true, FlatStyle = WF.FlatStyle.System, Margin = new WF.Padding(3, 2, 3, 2) }, dica);

    public WF.Label Rotulo(string texto, string? dica = null) =>
        Dica(new WF.Label { Text = texto, AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 4, 6, 4) }, dica);

    public WF.Button Botao(string texto, string? dica) =>
        Dica(new WF.Button { Text = texto, AutoSize = true, FlatStyle = WF.FlatStyle.System, Margin = new WF.Padding(3, 2, 3, 2) }, dica);

    /// <summary>Grupo com titulo; os controles entram um embaixo do outro (FlowLayoutPanel interno).</summary>
    public WF.GroupBox Grupo(string titulo, params WF.Control[] controles)
    {
        var g = new WF.GroupBox { Text = titulo, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Padding = new WF.Padding(6, 4, 6, 4), Margin = new WF.Padding(0, 0, 0, 8) };
        var fluxo = Fluxo(WF.FlowDirection.TopDown);
        fluxo.Dock = WF.DockStyle.Fill;
        fluxo.Controls.AddRange(controles);
        g.Controls.Add(fluxo);
        return g;
    }

    /// <summary>Linha ou coluna de controles, do tamanho do conteudo.</summary>
    public static WF.FlowLayoutPanel Fluxo(WF.FlowDirection direcao, params WF.Control[] controles)
    {
        var f = new WF.FlowLayoutPanel { FlowDirection = direcao, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new WF.Padding(0) };
        f.Controls.AddRange(controles);
        return f;
    }

    /// <summary>
    /// Tabela de duas colunas (rotulo | controle que estica), para formularios de campos.
    /// Cada par vira uma linha.
    /// </summary>
    public static WF.TableLayoutPanel Campos(params (WF.Control Rotulo, WF.Control Campo)[] pares)
    {
        var t = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        foreach ((WF.Control r, WF.Control c) in pares)
        {
            t.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
            r.Anchor = WF.AnchorStyles.Left;
            if (c is not WF.CheckBox && c is not WF.RadioButton && c is not WF.Label)
                c.Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right;
            t.Controls.Add(r);
            t.Controls.Add(c);
        }
        return t;
    }

    /// <summary>
    /// Lista com caixa de marcar por linha (ListView em Details). Itens com <see cref="Bloquear"/> nao
    /// mudam de marcacao. Depois de preencher, chame <see cref="AjustarLista"/>.
    /// </summary>
    public WF.ListView ListaMarcar(params string[] colunas)
    {
        var lv = new WF.ListView
        {
            View = WF.View.Details,
            CheckBoxes = colunas.Length > 0,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = true,
            HeaderStyle = WF.ColumnHeaderStyle.Nonclickable,
            Margin = new WF.Padding(3, 2, 3, 2)
        };
        foreach (string c in colunas)
            lv.Columns.Add(c);
        lv.ItemCheck += (_, e) =>
        {
            if (e.Index < lv.Items.Count && lv.Items[e.Index]?.Tag is BloqueadoTag)
                e.NewValue = e.CurrentValue;
        };
        // Espaco marca/desmarca todas as linhas selecionadas.
        lv.KeyDown += (_, e) =>
        {
            if (e.KeyCode != WF.Keys.Space || lv.SelectedItems.Count < 2)
                return;
            bool marcar = !lv.SelectedItems[0].Checked;
            foreach (WF.ListViewItem it in lv.SelectedItems)
                it.Checked = marcar;
            e.Handled = e.SuppressKeyPress = true;
        };
        return lv;
    }

    private sealed class BloqueadoTag
    {
    }

    /// <summary>Linha que nao pode ser marcada/desmarcada (cinza).</summary>
    public static void Bloquear(WF.ListViewItem it)
    {
        it.ForeColor = SD.SystemColors.GrayText;
        it.Tag = new BloqueadoTag();
    }

    public static bool Bloqueado(WF.ListViewItem it) => it.Tag is BloqueadoTag;

    /// <summary>Colunas na largura do conteudo e lista do tamanho das linhas (ate <paramref name="maxLinhas"/>).</summary>
    public static void AjustarLista(WF.ListView lv, int maxLinhas = 18, int minLinhas = 4)
    {
        int largura = 0;
        foreach (WF.ColumnHeader c in lv.Columns)
        {
            int w = WF.TextRenderer.MeasureText(c.Text, lv.Font).Width + 16;
            foreach (WF.ListViewItem it in lv.Items)
            {
                string s = c.Index < it.SubItems.Count ? it.SubItems[c.Index].Text : "";
                w = Math.Max(w, WF.TextRenderer.MeasureText(s, lv.Font).Width + (c.Index == 0 ? (lv.CheckBoxes ? 36 : 16) : 16));
            }
            c.Width = w;
            largura += w;
        }
        int linha = lv.Font.Height + 6;
        int linhas = Math.Min(Math.Max(lv.Items.Count, minLinhas), maxLinhas);
        lv.MinimumSize = new SD.Size(Math.Min(largura + 26, 900), linhas * linha + lv.Font.Height + 14);
    }

    /// <summary>Tamanho inicial: tudo visivel sem rolagem (limitado a 90% x 80% da tela).</summary>
    private void AjustarTamanho()
    {
        float esc = Form.DeviceDpi / 96f;
        SD.Size corpo = Corpo.GetPreferredSize(SD.Size.Empty);
        SD.Size rodape = _rodape.GetPreferredSize(SD.Size.Empty);
        int w = Math.Max(Math.Max(corpo.Width, rodape.Width), (int)(LarguraMinima * esc)) + Form.Padding.Horizontal + (int)(4 * esc);
        int h = Corpo.GetPreferredSize(new SD.Size(w, 0)).Height + rodape.Height + _rodape.Margin.Vertical + Form.Padding.Vertical + (int)(4 * esc);
        SD.Rectangle tela = WF.Screen.FromControl(Form).WorkingArea;
        int cw = Math.Min(w, (int)(tela.Width * 0.9));
        int ch = Math.Min(h, (int)(tela.Height * 0.8));
        Form.ClientSize = new SD.Size(cw, ch);
        Form.MinimumSize = new SD.Size(Math.Min(Form.Width, (int)(320 * esc)), Math.Min(Form.Height, (int)(160 * esc)));
        Form.Location = Posicao is SD.Point p
            ? new SD.Point(Math.Max(tela.Left, Math.Min(p.X, tela.Right - Form.Width)), Math.Max(tela.Top, Math.Min(p.Y, tela.Bottom - Form.Height)))
            : new SD.Point(tela.Left + (tela.Width - Form.Width) / 2, tela.Top + (tela.Height - Form.Height) / 2);
    }

    /// <summary>Textos de todos os controles (para conferencia/log).</summary>
    public IEnumerable<WF.Control> Todos() => Todos(Form);

    private static IEnumerable<WF.Control> Todos(WF.Control c)
    {
        foreach (WF.Control x in c.Controls)
        {
            yield return x;
            foreach (WF.Control y in Todos(x))
                yield return y;
        }
    }
}
