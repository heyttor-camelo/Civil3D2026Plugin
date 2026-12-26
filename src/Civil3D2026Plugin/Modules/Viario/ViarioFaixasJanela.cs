using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Janela "Secao por faixas" (C3DVIARIOFAIXAS): monta a secao faixa a faixa, com o corte cotado ao vivo.
/// Padrao das janelas do plugin (docs/DIRETRIZES-JANELAS.md). Criar nao toca no AutoCAD.
/// A lista aberta forma sempre uma secao valida: o que quebraria a regra e recusado, com o motivo no rodape.
/// </summary>
internal static class ViarioFaixasJanela
{
    private const string SemSentido = "---";
    private const string NoCentro = "Centro da pista";
    private const string NaDivisao = "Divisão de sentidos";
    private const string NoCanteiro = "Centro do canteiro";

    /// <summary>Secao montada. SoEsteEixo = vira uma secao nova, so do eixo escolhido.</summary>
    internal sealed record Resultado(RoadSection Secao, bool SoEsteEixo);

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static bool Ler(string? texto, out double v) =>
        double.TryParse((texto ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v);

    /// <summary>
    /// Monta a janela. <paramref name="eixos"/> = quantos eixos usam a secao; <paramref name="nomeSoEste"/> = nome
    /// sugerido para a secao so do eixo escolhido (null = a propria secao esta em edicao, sem essa opcao).
    /// </summary>
    internal static (WF.Form Janela, Func<Resultado?> Resultado) Criar(RoadSection secao, int eixos, string? nomeSoEste)
    {
        var d = new DialogoNativo("Seção por faixas",
            "Monte a seção com as faixas em sequência, da esquerda para a direita, olhando no sentido do eixo (estacas crescentes).\n\n" +
            "Adicionar: inclui a faixa à direita da linha marcada. A calçada vai para a ponta livre, e o canteiro para a divisão de sentidos.\n" +
            "Largura: digite na lista; o corte muda na hora. Clique numa faixa do corte para marcar a linha dela.\n" +
            "Sentido: Crescente anda para as estacas maiores (seta para cima), Decrescente vem no sentido contrário, e Duplo vale para os dois.\n" +
            "Espelhar: repete no outro lado as faixas do lado da linha marcada, com o sentido contrário.\n\n" +
            "Eixo: o eixo da via passa no centro da pista ou na divisão de sentidos. Com canteiro, passa no centro dele.\n" +
            "Largura disponível: distância entre os alinhamentos. O corte e as recomendações avisam quando a seção não cabe.\n\n" +
            "Sarjeta, meio-fio, raio e velocidade ficam nas propriedades da seção, no painel do viário.",
            "Aplicar", "Grava a seção e refaz a rede. U desfaz.");
        d.Form.AcceptButton = null; // Enter so confirma o numero digitado
        LogViewAtalho(d.Form);
        float esc = d.Form.DeviceDpi / 96f;
        int Px(int v) => (int)Math.Round(v * esc);

        // ---------------------------------------------------------------- estado
        List<Faixa> faixas = ViarioFaixas.DaSecao(secao);
        if (ViarioFaixas.Validar(faixas) is not null)
            faixas = ViarioFaixas.DaSecao(new RoadSection());
        bool divisao = secao.EixoNaDivisao;
        double disponivel = secao.LarguraDisponivel;
        bool montando = false;

        RoadSection Montada()
        {
            RoadSection s = secao.Clone();
            s.Compor(faixas, divisao);
            s.LarguraDisponivel = disponivel;
            return s;
        }

        // ---------------------------------------------------------------- controles
        var vista = new Vista { MinimumSize = new SD.Size(Px(700), Px(215)), Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 0, 0, 8) };
        d.Dica(vista, "Corte da seção, no sentido do eixo. Clique numa faixa para marcar a linha dela.");

        var grade = new WF.DataGridView
        {
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, AllowUserToOrderColumns = false,
            RowHeadersVisible = false, MultiSelect = false, ShowCellToolTips = true,
            ColumnHeadersHeightSizeMode = WF.DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            BackgroundColor = SD.SystemColors.Window, BorderStyle = WF.BorderStyle.Fixed3D,
            SelectionMode = WF.DataGridViewSelectionMode.FullRowSelect, EditMode = WF.DataGridViewEditMode.EditOnKeystrokeOrF2,
            MinimumSize = new SD.Size(Px(340), Px(218)), Margin = new WF.Padding(0), Dock = WF.DockStyle.Fill
        };
        var colFaixa = new WF.DataGridViewComboBoxColumn
        {
            Name = "faixa", HeaderText = "Faixa", FlatStyle = WF.FlatStyle.Flat, DisplayStyleForCurrentCellOnly = true,
            AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill, SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Uso da faixa. De cima para baixo = da esquerda para a direita."
        };
        foreach (TipoFaixa t in ViarioFaixas.Tipos)
            colFaixa.Items.Add(ViarioFaixas.Nome(t));
        var colLargura = new WF.DataGridViewTextBoxColumn
        {
            Name = "largura", HeaderText = "Largura (m)", Width = Px(84), SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Largura da faixa."
        };
        colLargura.DefaultCellStyle.Alignment = WF.DataGridViewContentAlignment.MiddleRight;
        var colSentido = new WF.DataGridViewComboBoxColumn
        {
            Name = "sentido", HeaderText = "Sentido", Width = Px(104), FlatStyle = WF.FlatStyle.Flat, DisplayStyleForCurrentCellOnly = true,
            SortMode = WF.DataGridViewColumnSortMode.NotSortable, ToolTipText = "Sentido do tráfego em relação às estacas do eixo."
        };
        foreach (int s in new[] { 1, -1, 0 })
            colSentido.Items.Add(ViarioFaixas.NomeSentido(s));
        colSentido.Items.Add(SemSentido);
        grade.Columns.AddRange(colFaixa, colLargura, colSentido);
        grade.DataError += (_, e) =>
        {
            e.ThrowException = false;
            DialogoNativo.Registrar("VIARIO", "Janela de faixas: " + e.Exception?.Message, null);
        };
        d.Dica(grade, "Faixas da esquerda para a direita, no sentido do eixo.");

        WF.Button adicionar = d.Botao("Adicionar ▾", "Inclui uma faixa à direita da linha marcada.");
        WF.Button remover = d.Botao("Remover", "Tira a faixa marcada (Delete).");
        WF.Button subir = d.Botao("▲", "Move a faixa para a esquerda.");
        WF.Button descer = d.Botao("▼", "Move a faixa para a direita.");
        WF.Button espelhar = d.Botao("Espelhar", "Repete no outro lado as faixas do lado da linha marcada, com o sentido contrário.");
        WF.Button inverter = d.Botao("Inverter lados", "Troca a esquerda pela direita, com os sentidos.");
        var setas = new WF.TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        setas.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        setas.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        setas.Controls.Add(subir);
        setas.Controls.Add(descer);
        var botoes = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(6, 0, 12, 0) };
        foreach (WF.Control c in new WF.Control[] { adicionar, remover, setas, espelhar, inverter })
        {
            botoes.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
            botoes.Controls.Add(c);
        }

        foreach (WF.Button b in new[] { adicionar, remover, subir, descer, espelhar, inverter })
        {
            // Do tamanho do texto, todos na mesma largura.
            b.AutoSizeMode = WF.AutoSizeMode.GrowAndShrink;
            b.Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right;
        }

        setas.Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right;

        var nome = d.Dica(new WF.TextBox { Text = secao.Name, Width = Px(190) }, "Nome da seção.");
        var eixo = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = Px(190) }, "Onde o eixo da via passa na seção.");
        var largura = d.Dica(new WF.TextBox { Text = disponivel > 1e-3 ? N(disponivel) : "", Width = Px(80) },
            "Distância entre os alinhamentos, para conferir se a seção cabe. Em branco = não conferir.");
        WF.TableLayoutPanel campos = DialogoNativo.Campos(
            (d.Rotulo("Seção", "Nome da seção."), nome),
            (d.Rotulo("Eixo", "Onde o eixo da via passa na seção."), eixo),
            (d.Rotulo("Largura disponível (m)", "Distância entre os alinhamentos. Em branco = não conferir."), largura));

        var embaixo = new WF.TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0), AutoSize = true };
        embaixo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        embaixo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        embaixo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        embaixo.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        embaixo.Controls.Add(grade, 0, 0);
        embaixo.Controls.Add(botoes, 1, 0);
        embaixo.Controls.Add(campos, 2, 0);

        var corpo = new WF.TableLayoutPanel { ColumnCount = 1, RowCount = 2, AutoSize = true, Margin = new WF.Padding(0) };
        corpo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        corpo.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 50f));
        corpo.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 50f));
        corpo.Controls.Add(vista, 0, 0);
        corpo.Controls.Add(embaixo, 0, 1);
        d.Esticar(corpo);
        d.LarguraMinima = 720;

        // Rodape: opcao geral e a linha discreta com o resultado.
        WF.CheckBox? soEste = null;
        if (nomeSoEste is not null && eixos > 1)
        {
            soEste = d.NoRodape(d.Caixa("Só neste eixo", true, $"Cria uma seção só para o eixo escolhido. Desmarcada: muda os {eixos} eixos desta seção."));
            nome.Text = nomeSoEste;
        }

        var status = d.NoRodape(new WF.Label { AutoSize = true, ForeColor = SD.SystemColors.GrayText, Font = new SD.Font("Segoe UI", 8f), Margin = new WF.Padding(3, 5, 8, 0) });

        // ---------------------------------------------------------------- lista
        int Marcada() => grade.CurrentCell?.RowIndex ?? -1;

        void Linha(int i)
        {
            Faixa f = faixas[i];
            WF.DataGridViewRow r = grade.Rows[i];
            r.Cells[0].Value = ViarioFaixas.Nome(f.Tipo);
            r.Cells[1].Value = N(f.Largura);
            r.Cells[2].Value = f.TemSentido ? ViarioFaixas.NomeSentido(f.Sentido) : SemSentido;
            r.Cells[2].ReadOnly = !f.TemSentido;
            r.Cells[2].Style.ForeColor = f.TemSentido ? SD.SystemColors.ControlText : SD.SystemColors.GrayText;
        }

        void Preencher(int marcada)
        {
            montando = true;
            try
            {
                grade.Rows.Clear();
                if (faixas.Count > 0)
                    grade.Rows.Add(faixas.Count);
                for (int i = 0; i < faixas.Count; i++)
                    Linha(i);
                if (faixas.Count > 0)
                    grade.CurrentCell = grade.Rows[Math.Clamp(marcada, 0, faixas.Count - 1)].Cells[1];
            }
            finally
            {
                montando = false;
            }

            Atualizar();
        }

        /// Troca a lista toda, se ela ainda formar uma secao.
        void Trocar(List<Faixa> novas, int marcada)
        {
            if (ViarioFaixas.Validar(novas) is string motivo)
            {
                Recusar(motivo);
                return;
            }

            faixas = novas;
            Preencher(marcada);
        }

        void Recusar(string motivo)
        {
            status.Text = motivo;
            status.ForeColor = SD.Color.Firebrick;
        }

        // ---------------------------------------------------------------- corte, eixo e rodape
        void Atualizar()
        {
            bool canteiro = faixas.Any(f => f.Tipo == TipoFaixa.Canteiro);
            bool divide = !canteiro && ViarioFaixas.Divisao(faixas) is not null;
            string[] opcoes = canteiro ? new[] { NoCanteiro } : divide ? new[] { NoCentro, NaDivisao } : new[] { NoCentro };
            montando = true;
            if (!eixo.Items.Cast<string>().SequenceEqual(opcoes))
            {
                eixo.Items.Clear();
                eixo.Items.AddRange(opcoes);
            }

            eixo.SelectedIndex = divide && divisao ? 1 : 0;
            eixo.Enabled = divide;
            montando = false;

            RoadSection s = Montada();
            vista.Mostrar(ViarioCorte.Nominal(s), Marcada());

            double falta = s.Excesso, sobra = disponivel - s.TotalWidth;
            status.Text = $"Pista {N(s.Pista)} m, total {N(s.TotalWidth)} m" +
                          (falta > 0 ? $": faltam {N(falta)} m" : disponivel > 1e-3 && sobra > 0.005 ? $": sobram {N(sobra)} m" : "");
            status.ForeColor = falta > 0 ? SD.Color.Firebrick : SD.SystemColors.GrayText;

            bool todos = soEste is null || !soEste.Checked;
            d.Acao.Text = todos && eixos > 1 ? $"Aplicar em {eixos} eixos" : "Aplicar";
            d.Dicas.SetToolTip(d.Acao, todos
                ? eixos > 1 ? $"Grava a seção e refaz a rede: muda os {eixos} eixos que usam esta seção. U desfaz."
                    : eixos == 1 ? "Grava a seção e refaz a rede: muda o eixo que usa esta seção. U desfaz." : "Grava a seção."
                : "Cria uma seção só para o eixo escolhido e refaz a rede. U desfaz.");
        }

        // ---------------------------------------------------------------- edicao na lista
        double larguraAntes = 0;
        grade.CellBeginEdit += (_, e) => larguraAntes = faixas[e.RowIndex].Largura;
        grade.CurrentCellDirtyStateChanged += (_, _) =>
        {
            // A escolha numa lista vale na hora, sem esperar sair da celula.
            if (grade.IsCurrentCellDirty && grade.CurrentCell is WF.DataGridViewComboBoxCell)
                grade.CommitEdit(WF.DataGridViewDataErrorContexts.Commit);
        };
        grade.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || grade.CurrentCell is not WF.DataGridViewComboBoxCell { ReadOnly: false })
                return;
            if (grade.BeginEdit(false) && grade.EditingControl is WF.ComboBox lista)
                lista.DroppedDown = true;
        };

        // O corte acompanha a digitacao da largura.
        void Digitando(object? sender, EventArgs e)
        {
            int i = Marcada();
            if (montando || i < 0 || grade.CurrentCell?.OwningColumn != colLargura || sender is not WF.TextBox caixa)
                return;
            if (Ler(caixa.Text, out double v) && v >= 0.0005 && v <= ViarioFaixas.LarguraMaxima)
            {
                faixas[i] = faixas[i] with { Largura = Math.Round(v, 4) };
                Atualizar();
            }
        }

        grade.EditingControlShowing += (_, e) =>
        {
            e.Control.TextChanged -= Digitando;
            if (e.Control is WF.TextBox)
                e.Control.TextChanged += Digitando;
        };
        grade.CellEndEdit += (_, e) =>
        {
            if (montando || e.RowIndex < 0 || grade.Columns[e.ColumnIndex] != colLargura)
                return;
            bool ok = Ler(grade.Rows[e.RowIndex].Cells[1].Value as string, out double v) && v >= 0.0005 && v <= ViarioFaixas.LarguraMaxima;
            faixas[e.RowIndex] = faixas[e.RowIndex] with { Largura = ok ? Math.Round(v, 4) : larguraAntes };
            montando = true;
            Linha(e.RowIndex);
            montando = false;
            Atualizar();
            if (!ok)
                Recusar("Largura inválida: ficou a anterior.");
        };
        grade.CellValueChanged += (_, e) =>
        {
            if (montando || e.RowIndex < 0 || e.ColumnIndex == colLargura.Index)
                return;

            int i = e.RowIndex;
            Faixa f = faixas[i];
            string valor = grade.Rows[i].Cells[e.ColumnIndex].Value as string ?? "";
            Faixa nova = f;
            if (e.ColumnIndex == colSentido.Index)
            {
                if (!f.TemSentido || valor == SemSentido)
                    nova = f.TemSentido ? f with { Sentido = 0 } : f;
                else
                    nova = f with { Sentido = ViarioFaixas.SentidoDe(valor) };
            }
            else
            {
                // Outro uso: a largura so muda junto se ainda era a usual do uso anterior.
                TipoFaixa tipo = ViarioFaixas.TipoDe(valor);
                int sentido = f.TemSentido ? f.Sentido : -ViarioFaixas.LadoDe(faixas, i);
                nova = ViarioFaixas.Nova(tipo, secao, sentido);
                if (Math.Abs(f.Largura - ViarioFaixas.Nova(f.Tipo, secao, f.Sentido).Largura) > 1e-6)
                    nova = nova with { Largura = f.Largura };
            }

            List<Faixa> novas = faixas.ToList();
            novas[i] = nova;
            string? motivo = ViarioFaixas.Validar(novas);
            if (motivo is null)
                faixas = novas;

            // A linha e reescrita depois que a lista fecha a edicao da celula.
            d.Form.BeginInvoke(new Action(() =>
            {
                if (i >= faixas.Count || i >= grade.Rows.Count)
                    return;
                montando = true;
                grade.EndEdit();
                Linha(i);
                montando = false;
                Atualizar();
                if (motivo is not null)
                    Recusar(motivo);
            }));
        };
        grade.CurrentCellChanged += (_, _) =>
        {
            if (!montando)
                vista.Marcar(Marcada());
        };
        grade.KeyDown += (_, e) =>
        {
            if (e.KeyCode != WF.Keys.Delete || grade.IsCurrentCellInEditMode)
                return;
            e.Handled = true;
            Remover();
        };
        vista.FaixaClicada += i =>
        {
            if (i >= 0 && i < grade.Rows.Count)
                grade.CurrentCell = grade.Rows[i].Cells[1];
        };

        // ---------------------------------------------------------------- botoes
        void Remover()
        {
            int i = Marcada();
            if (i < 0)
                return;
            List<Faixa> novas = faixas.ToList();
            novas.RemoveAt(i);
            Trocar(novas, i);
        }

        void Mover(int passo)
        {
            int i = Marcada(), j = i + passo;
            if (i < 0 || j < 0 || j >= faixas.Count)
                return;
            List<Faixa> novas = faixas.ToList();
            (novas[i], novas[j]) = (novas[j], novas[i]);
            Trocar(novas, j);
        }

        void Acabar()
        {
            if (grade.IsCurrentCellInEditMode)
                grade.EndEdit();
        }

        var menu = new WF.ContextMenuStrip();
        foreach (TipoFaixa tipo in ViarioFaixas.Tipos)
        {
            TipoFaixa t = tipo;
            var item = new WF.ToolStripMenuItem(ViarioFaixas.Nome(t)) { Tag = t };
            item.Click += (_, _) =>
            {
                Acabar();
                List<Faixa> novas = faixas.ToList();
                int onde = ViarioFaixas.Incluir(novas, t, Marcada(), secao);
                Trocar(novas, onde);
            };
            menu.Items.Add(item);
        }

        adicionar.Click += (_, _) =>
        {
            foreach (WF.ToolStripItem item in menu.Items)
            {
                item.Enabled = item.Tag switch
                {
                    TipoFaixa.Calcada => faixas[0].Tipo != TipoFaixa.Calcada || faixas[^1].Tipo != TipoFaixa.Calcada,
                    TipoFaixa.Canteiro => faixas.All(f => f.Tipo != TipoFaixa.Canteiro),
                    _ => true
                };
            }

            menu.Show(adicionar, new SD.Point(0, adicionar.Height));
        };
        remover.Click += (_, _) => { Acabar(); Remover(); };
        subir.Click += (_, _) => { Acabar(); Mover(-1); };
        descer.Click += (_, _) => { Acabar(); Mover(1); };
        espelhar.Click += (_, _) =>
        {
            Acabar();
            int i = Marcada();
            if (i < 0)
                return;
            bool esquerda = ViarioFaixas.LadoDe(faixas, i) == RoadSection.Esquerda;
            List<Faixa> novas = ViarioFaixas.Espelhar(faixas, esquerda);
            Trocar(novas, esquerda ? i : Math.Max(0, novas.Count - (faixas.Count - i)));
        };
        inverter.Click += (_, _) =>
        {
            Acabar();
            Trocar(ViarioFaixas.Inverter(faixas), faixas.Count - 1 - Math.Max(0, Marcada()));
        };

        // ---------------------------------------------------------------- campos
        eixo.SelectedIndexChanged += (_, _) =>
        {
            if (montando)
                return;
            divisao = eixo.SelectedIndex == 1;
            Atualizar();
        };
        largura.TextChanged += (_, _) =>
        {
            bool vazio = largura.Text.Trim().Length == 0;
            double v = 0;
            bool ok = vazio || (Ler(largura.Text, out v) && v <= 1000);
            largura.BackColor = ok ? SD.SystemColors.Window : SD.Color.MistyRose;
            if (!ok)
                return;
            disponivel = vazio ? 0.0 : Math.Round(v, 4);
            Atualizar();
        };
        if (soEste is not null)
        {
            soEste.CheckedChanged += (_, _) =>
            {
                // O nome acompanha a opcao enquanto ninguem o editou.
                if (nome.Text == (soEste.Checked ? secao.Name : nomeSoEste))
                    nome.Text = soEste.Checked ? nomeSoEste : secao.Name;
                Atualizar();
            };
        }

        Resultado? resultado = null;
        d.Validar = () =>
        {
            Acabar();
            RoadSection s = Montada();
            if (nome.Text.Trim().Length > 0)
                s.Name = nome.Text.Trim();
            resultado = new Resultado(s, soEste is { Checked: true });
            return true;
        };
        d.Form.Load += (_, _) => Preencher(Math.Min(1, faixas.Count - 1));
        d.Form.Shown += (_, _) => grade.Focus();
        d.Form.FormClosed += (_, _) => menu.Dispose();
        return (d.Form, () => resultado);
    }

    /// <summary>Ctrl+Shift+L abre o log (fora do Civil o atalho nao existe).</summary>
    private static void LogViewAtalho(WF.Form form)
    {
        try
        {
            LogView.Atalho(form, "Viario");
        }
        catch (Exception)
        {
            // Janela montada so para conferir a aparencia, sem AutoCAD.
        }
    }

    // ------------------------------------------------------------------
    // Vista do corte (GDI+)
    // ------------------------------------------------------------------

    /// <summary>Corte da secao com a faixa marcada em destaque.</summary>
    private sealed class Vista : WF.Panel
    {
        private PerfilVia? _perfil;
        private PerfilDesenho? _desenho;
        private int _marcada = -1;

        public event Action<int>? FaixaClicada;

        public Vista()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Cor(PerfilDesenho.Fundo);
            BorderStyle = WF.BorderStyle.FixedSingle;
        }

        private float Escala => DeviceDpi / 96f;

        public void Mostrar(PerfilVia perfil, int marcada)
        {
            _perfil = perfil;
            _marcada = marcada;
            Invalidate();
        }

        public void Marcar(int marcada)
        {
            _marcada = marcada;
            Invalidate();
        }

        private static SD.Color Cor(CorTela c) => SD.Color.FromArgb(c.R, c.G, c.B);

        protected override void OnMouseDown(WF.MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_desenho is not null && _desenho.FaixaEm(e.X / Escala) is var i and >= 0)
                FaixaClicada?.Invoke(i);
        }

        protected override void OnMouseMove(WF.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = _desenho is not null && _desenho.FaixaEm(e.X / Escala) >= 0 ? WF.Cursors.Hand : WF.Cursors.Default;
        }

        protected override void OnPaint(WF.PaintEventArgs e)
        {
            base.OnPaint(e);
            double w = ClientSize.Width / Escala, h = ClientSize.Height / Escala;
            if (_perfil is null || w < 60 || h < 60)
                return;

            _desenho = PerfilDesenho.Montar(_perfil, w, h, new PerfilOpcoes { Regua = false, Titulo = false, Marcada = _marcada });
            SD.Graphics g = e.Graphics;
            g.ScaleTransform(Escala, Escala);
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            g.PixelOffsetMode = SD.Drawing2D.PixelOffsetMode.Half;
            g.TextRenderingHint = SD.Text.TextRenderingHint.ClearTypeGridFit;
            foreach (Traco t in _desenho.Tracos)
                Pintar(g, t);
        }

        private static void Pintar(SD.Graphics g, Traco t)
        {
            switch (t)
            {
                case TracoReta r:
                    using (var caneta = new SD.Pen(Cor(r.Cor), (float)r.Espessura))
                    {
                        if (r.Tracejado is not null)
                            caneta.DashPattern = r.Tracejado.Select(v => (float)v).ToArray();
                        g.DrawLine(caneta, (float)r.X1, (float)r.Y1, (float)r.X2, (float)r.Y2);
                    }

                    break;

                case TracoArea a:
                    using (var pincel = new SD.SolidBrush(Cor(a.Cor)))
                        g.FillPolygon(pincel, a.Pontos.Select(p => new SD.PointF((float)p.X, (float)p.Y)).ToArray());
                    break;

                case TracoTexto x:
                    using (var fonte = new SD.Font("Consolas", (float)x.Tamanho, SD.GraphicsUnit.Pixel))
                    using (var pincel = new SD.SolidBrush(Cor(x.Cor)))
                    using (var formato = new SD.StringFormat(SD.StringFormat.GenericTypographic))
                    {
                        formato.Alignment = x.Lado switch
                        {
                            Alinhado.Centro => SD.StringAlignment.Center,
                            Alinhado.Direita => SD.StringAlignment.Far,
                            _ => SD.StringAlignment.Near
                        };
                        g.DrawString(x.Texto, fonte, pincel, (float)x.X, (float)x.Y, formato);
                    }

                    break;
            }
        }
    }
}
