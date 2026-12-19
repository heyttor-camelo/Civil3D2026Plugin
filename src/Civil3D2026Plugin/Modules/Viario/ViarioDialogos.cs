using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Janelas de dialogo do painel do Viario no padrao §8.1 (Windows Forms nativa, clara, ajuda no ?).
/// Nao tocam no AutoCAD: o painel passa os dados e as acoes (procurar, zoom, aplicar) como funcoes.
/// </summary>
internal static class ViarioDialogos
{
    /// <summary>Filtro de texto de uma coluna da lista (contem). Resultado "" = limpar; null = cancelado.</summary>
    internal static (WF.Form Janela, Func<string?> Resultado) CriarFiltroTexto(string coluna, string atual)
    {
        var d = new DialogoNativo("Filtro: " + coluna,
            $"Mostra so as linhas em que {coluna} contem o texto (sem diferenciar maiusculas). Limpar tira o filtro desta coluna.",
            "Filtrar", "Mostra so as linhas que contem o texto.");
        var box = d.Dica(new WF.TextBox { Text = atual, Width = 260 }, $"Texto procurado em {coluna}.");
        d.Adicionar(DialogoNativo.Campos((d.Rotulo("Contem", $"Texto procurado em {coluna}."), box)));
        string? resultado = null;
        var limpar = d.NoRodape(d.Botao("Limpar", "Tira o filtro desta coluna."));
        limpar.Click += (_, _) =>
        {
            resultado = "";
            d.Form.DialogResult = WF.DialogResult.OK;
            d.Form.Close();
        };
        d.Validar = () =>
        {
            resultado = box.Text.Trim();
            return true;
        };
        d.Form.Shown += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return (d.Form, () => resultado);
    }

    /// <summary>Opcoes da busca de nomes pelos textos.</summary>
    internal sealed record OpcoesNomes(HashSet<string> Layers, double Distancia, bool Alinhados, bool IgnorarNumeros,
        bool SoSemNome, bool SoMarcados, bool Civil);

    /// <summary>Linha da previa: celulas, dado do painel e marcacao.</summary>
    internal sealed class LinhaNome
    {
        public string[] Celulas { get; init; } = Array.Empty<string>();
        public object? Dado { get; init; }
        public bool Marcada { get; set; }
    }

    /// <summary>
    /// Nomear eixos pelos textos proximos. <paramref name="procurar"/> devolve as linhas da previa e um
    /// resumo curto; <paramref name="aplicar"/> recebe as linhas marcadas e se leva o nome ao Civil.
    /// </summary>
    internal static WF.Form CriarNomes(IReadOnlyList<(string Layer, int Textos)> layers, HashSet<string> layersSalvas, string distSalva,
        int totalTextos, int marcados, int todos,
        Func<OpcoesNomes, (List<LinhaNome> Linhas, string Resumo)> procurar,
        Action<LinhaNome>? zoom,
        Action<List<LinhaNome>, bool> aplicar)
    {
        var d = new DialogoNativo("Nomear eixos pelos textos",
            "Procura, perto de cada eixo, os textos (TEXT/MTEXT do model space) das layers marcadas e propoe o nome da via.\n\n" +
            "1. Marque as layers dos textos e a distancia maxima do texto ao eixo.\n2. Clique Procurar.\n" +
            "3. Na previa, desmarque o que nao quiser (duplo clique numa linha: zoom no eixo) e clique Nomear.\n\n" +
            "Alinhados ao eixo: prefere textos na direcao do eixo (rotulos de rua); resolve os cruzamentos.\n" +
            "Ignorar so numeros: pula cotas, lotes e estacas.\n" +
            "Alinhamentos do Civil: leva o nome aos alinhamentos ja gerados que tem nome automatico.\n\n" +
            "Todos os eixos disputam os textos (um rotulo de cruzamento fica com a via certa); so os do escopo entram na previa. Ctrl+Z desfaz.",
            "Nomear", "Grava o nome proposto nos eixos marcados na previa. Ctrl+Z desfaz.", "Fechar");
        d.Acao.Enabled = false;

        // Layers.
        WF.ListView lvLayers = d.Dica(d.ListaMarcar("Layer", "Textos"), "Layers dos textos usados como nome.");
        foreach ((string layer, int n) in layers)
            lvLayers.Items.Add(new WF.ListViewItem(new[] { layer, n.ToString(CultureInfo.InvariantCulture) })
            {
                Checked = layersSalvas.Count == 0 || layersSalvas.Contains(layer),
                Name = layer
            });
        DialogoNativo.AjustarLista(lvLayers, 8, 6);
        var todasL = d.Botao("Todas", "Marca todas as layers.");
        var nenhumaL = d.Botao("Nenhuma", "Desmarca todas as layers.");
        todasL.Click += (_, _) => { foreach (WF.ListViewItem it in lvLayers.Items) it.Checked = true; };
        nenhumaL.Click += (_, _) => { foreach (WF.ListViewItem it in lvLayers.Items) it.Checked = false; };
        var colLayers = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = WF.DockStyle.Fill, Margin = WF.Padding.Empty };
        lvLayers.Dock = WF.DockStyle.Fill;
        colLayers.Controls.Add(lvLayers, 0, 0);
        colLayers.Controls.Add(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, todasL, nenhumaL), 0, 1);

        // Opcoes.
        var dist = d.Dica(new WF.TextBox { Text = distSalva, Width = 70 }, "Distancia maxima do texto ao eixo, em metros.");
        var alinhados = d.Caixa("Alinhados ao eixo", true, "Prefere textos alinhados com o eixo (rotulos de rua); resolve os cruzamentos.");
        var semNumeros = d.Caixa("Ignorar so numeros", true, "Ignora textos so com numeros (cotas, lotes, estacas).");
        var soSemNome = d.Caixa("So eixos sem nome", true, "Deixa de fora os eixos que ja tem nome.");
        var escMarcados = d.Dica(new WF.RadioButton { Text = "Eixos marcados", AutoSize = true, Checked = marcados > 0, Enabled = marcados > 0 },
            $"Eixos marcados ou selecionados no painel: {marcados}.");
        var escTodos = d.Dica(new WF.RadioButton { Text = "Todos os eixos", AutoSize = true, Checked = marcados == 0 }, $"Todos os eixos da rede: {todos}.");
        var civil = d.Caixa("Alinhamentos do Civil", true, "Leva o nome aos alinhamentos do Civil ja gerados (os que tem nome automatico).");
        var procurarBt = d.Botao("Procurar", "Procura os textos perto dos eixos e mostra a previa.");
        WF.TableLayoutPanel opcoes = DialogoNativo.Campos((d.Rotulo("Distancia (m)", "Distancia maxima do texto ao eixo."), dist));
        var colOpcoes = DialogoNativo.Fluxo(WF.FlowDirection.TopDown, opcoes, alinhados, semNumeros, soSemNome, escMarcados, escTodos, civil, procurarBt);

        var topo = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = WF.Padding.Empty };
        topo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        topo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        topo.Controls.Add(Grupo("Layers dos textos", colLayers), 0, 0);
        topo.Controls.Add(Grupo("Opcoes", colOpcoes), 1, 0);
        d.Adicionar(topo);

        // Previa.
        WF.ListView previa = d.Dica(d.ListaMarcar("Eixo", "Nome proposto", "Vezes", "Dist. (m)", "Nome atual", "Outros textos perto"),
            "Previa: marcado = recebe o nome proposto. Duplo clique: zoom no eixo.");
        previa.MinimumSize = new SD.Size(560, 180);
        foreach (WF.ColumnHeader c in previa.Columns)
            c.Width = WF.TextRenderer.MeasureText(c.Text, previa.Font).Width + 24;
        var gPrevia = Grupo("Previa", previa);
        gPrevia.MinimumSize = new SD.Size(580, 220);
        d.Esticar(gPrevia);

        var resumo = d.NoRodape(d.Rotulo(totalTextos + " texto(s) no desenho", "Resultado da ultima busca."));
        List<LinhaNome> linhas = new();
        previa.ItemChecked += (_, e) =>
        {
            if (e.Item?.Tag is LinhaNome l)
                l.Marcada = e.Item.Checked;
        };
        previa.DoubleClick += (_, _) =>
        {
            if (zoom is not null && previa.SelectedItems.Count > 0 && previa.SelectedItems[0].Tag is LinhaNome l)
                zoom(l);
        };

        procurarBt.Click += (_, _) =>
        {
            if (!double.TryParse(dist.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double maxDist) || maxDist <= 0)
            {
                d.Aviso("Distancia invalida.");
                return;
            }
            var marcadas = new HashSet<string>(lvLayers.Items.Cast<WF.ListViewItem>().Where(i => i.Checked).Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
            try
            {
                d.Form.UseWaitCursor = true;
                (linhas, string texto) = procurar(new OpcoesNomes(marcadas, maxDist, alinhados.Checked, semNumeros.Checked, soSemNome.Checked, escMarcados.Checked, civil.Checked));
                resumo.Text = texto;
            }
            finally
            {
                d.Form.UseWaitCursor = false;
            }
            previa.BeginUpdate();
            previa.Items.Clear();
            foreach (LinhaNome l in linhas)
                previa.Items.Add(new WF.ListViewItem(l.Celulas) { Checked = l.Marcada, Tag = l });
            foreach (WF.ColumnHeader c in previa.Columns)
            {
                int w = WF.TextRenderer.MeasureText(c.Text, previa.Font).Width + 24;
                foreach (LinhaNome l in linhas)
                    w = Math.Max(w, WF.TextRenderer.MeasureText(c.Index < l.Celulas.Length ? l.Celulas[c.Index] : "", previa.Font).Width + (c.Index == 0 ? 36 : 16));
                c.Width = Math.Min(w, 360);
            }
            previa.EndUpdate();
            d.Acao.Enabled = linhas.Count > 0;
        };

        d.Validar = () =>
        {
            List<LinhaNome> escolhidas = linhas.Where(l => l.Marcada).ToList();
            if (escolhidas.Count == 0)
            {
                d.Aviso("Marque pelo menos um eixo na previa.");
                return false;
            }
            aplicar(escolhidas, civil.Checked);
            return true;
        };
        // Enter no campo de distancia procura (nao nomeia).
        dist.KeyDown += (_, e) =>
        {
            if (e.KeyCode == WF.Keys.Enter)
            {
                procurarBt.PerformClick();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        return d.Form;
    }

    private static WF.GroupBox Grupo(string titulo, WF.Control conteudo)
    {
        var g = new WF.GroupBox { Text = titulo, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Padding = new WF.Padding(6, 4, 6, 4), Margin = new WF.Padding(0, 0, 6, 6) };
        conteudo.Dock = WF.DockStyle.Fill;
        g.Controls.Add(conteudo);
        return g;
    }
}
