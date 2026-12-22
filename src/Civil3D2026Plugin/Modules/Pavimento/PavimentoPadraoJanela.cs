using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>Hatch pattern disponivel para a janela de escolha: o pattern e o grupo (ANSI, ISO, Other Predefined, Custom).</summary>
internal sealed record ItemPadrao(PadraoPat Padrao, string Grupo);

/// <summary>
/// Janela de escolha do Hatch pattern, no jeito da Hatch Pattern Palette do AutoCAD: abas por grupo, amostras
/// desenhadas a partir do .pat, busca pelo nome ou pela descricao. Monta sem tocar no AutoCAD (fotografavel fora do Civil).
/// </summary>
internal static class PavimentoPadraoJanela
{
    internal const string Todos = "All";
    internal static readonly string[] Grupos = { Todos, "ANSI", "ISO", "Other Predefined", "Custom" };

    // amostras ja desenhadas (abrir a janela de novo nao redesenha)
    private static readonly Dictionary<string, SD.Bitmap> Amostras = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Grupo do pattern pelo nome, como na Hatch Pattern Palette.</summary>
    internal static string GrupoDe(string nome, bool custom)
    {
        if (custom) return "Custom";
        if (nome.StartsWith("ANSI", StringComparison.OrdinalIgnoreCase)) return "ANSI";
        if (nome.StartsWith("ISO", StringComparison.OrdinalIgnoreCase) || nome.StartsWith("ACAD_ISO", StringComparison.OrdinalIgnoreCase)) return "ISO";
        return "Other Predefined";
    }

    /// <summary>Amostra do pattern (quadrado de <paramref name="lado"/> px), em cache.</summary>
    internal static SD.Bitmap Amostra(ItemPadrao it, int lado)
    {
        string chave = it.Grupo + "|" + it.Padrao.Nome + "|" + lado;
        if (Amostras.TryGetValue(chave, out SD.Bitmap? b)) return b;
        b = new SD.Bitmap(lado, lado);
        using (SD.Graphics g = SD.Graphics.FromImage(b))
        {
            g.Clear(SD.Color.White);
            g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            if (it.Padrao.Linhas.Count == 0)
            {
                using var f = new SD.SolidBrush(SD.Color.FromArgb(70, 70, 70));
                g.FillRectangle(f, 3, 3, lado - 6, lado - 6);
            }
            else
            {
                using var p = new SD.Pen(SD.Color.FromArgb(30, 30, 30), 1f);
                double m = 2, l = lado - 2 * m;
                foreach (SegPat s in LeitorPat.Amostra(it.Padrao, l))
                {
                    float x1 = (float)(m + s.X1), y1 = (float)(lado - m - s.Y1), x2 = (float)(m + s.X2), y2 = (float)(lado - m - s.Y2);
                    if (Math.Abs(x2 - x1) + Math.Abs(y2 - y1) < 0.5f) g.FillRectangle(SD.Brushes.Black, x1 - 0.5f, y1 - 0.5f, 1.2f, 1.2f);
                    else g.DrawLine(p, x1, y1, x2, y2);
                }
            }
            using var borda = new SD.Pen(SD.Color.FromArgb(190, 190, 190));
            g.DrawRectangle(borda, 0, 0, lado - 1, lado - 1);
        }
        Amostras[chave] = b;
        return b;
    }

    /// <summary>Monta a janela. <paramref name="atual"/> vem marcado; o resultado e o nome escolhido (nulo = cancelou).</summary>
    internal static (WF.Form Janela, Func<string?> Resultado) Criar(IReadOnlyList<ItemPadrao> itens, string atual, string? falha = null)
    {
        var d = new DialogoNativo("Hatch pattern",
            "Hatch pattern da solução, como na Hatch Pattern Palette do AutoCAD.\n\n" +
            "As abas separam os patterns do acad.pat ou acadiso.pat (conforme o MEASUREMENT do desenho) em ANSI, ISO e " +
            "Other Predefined. Custom são os arquivos .pat das pastas de Support (Options > Files), um pattern por arquivo, " +
            "com o mesmo nome do arquivo.\n\n" +
            "Search procura no nome e na descrição. Duplo clique escolhe.",
            "OK", "Usa o pattern marcado.");
        float esc = d.Form.DeviceDpi / 96f;
        int lado = (int)Math.Round(64 * esc);

        var busca = d.Dica(new WF.TextBox { Width = (int)(220 * esc) }, "Procura no nome e na descrição do pattern.");
        WF.FlowLayoutPanel linhaBusca = DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight,
            d.Rotulo("Search", "Procura no nome e na descrição do pattern."), busca);
        d.Adicionar(linhaBusca);

        var abas = new WF.TabControl { Margin = new WF.Padding(0, 4, 0, 0) };
        foreach (string g in Grupos) abas.TabPages.Add(new WF.TabPage(g) { UseVisualStyleBackColor = true, Padding = new WF.Padding(2) });
        var imagens = new WF.ImageList { ImageSize = new SD.Size(lado, lado), ColorDepth = WF.ColorDepth.Depth24Bit };
        var lista = new WF.ListView
        {
            View = WF.View.LargeIcon, LargeImageList = imagens, MultiSelect = false, HideSelection = false,
            ShowItemToolTips = true, Dock = WF.DockStyle.Fill, BorderStyle = WF.BorderStyle.None,
        };
        abas.MinimumSize = new SD.Size((int)(560 * esc), (int)(380 * esc));
        d.Esticar(abas);

        var status = new WF.Label { AutoSize = true, ForeColor = SD.SystemColors.GrayText, Font = new SD.Font("Segoe UI", 8f), Margin = new WF.Padding(0, 6, 8, 0) };
        d.NoRodape(status);

        var indice = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int Imagem(ItemPadrao it)
        {
            string k = it.Grupo + "|" + it.Padrao.Nome;
            if (indice.TryGetValue(k, out int i)) return i;
            SD.Bitmap b;
            try { b = Amostra(it, lado); }
            catch (Exception ex)
            {
                DialogoNativo.Registrar("PAVIMENTO", "Amostra do Hatch pattern " + it.Padrao.Nome, ex);
                b = new SD.Bitmap(lado, lado);
            }
            imagens.Images.Add(b);
            indice[k] = imagens.Images.Count - 1;
            return indice[k];
        }

        string? escolhido = null;
        void Mostrar()
        {
            string grupo = Grupos[Math.Max(0, abas.SelectedIndex)];
            string q = busca.Text.Trim();
            string? marcado = lista.SelectedItems.Count > 0 ? lista.SelectedItems[0].Text : atual;
            lista.BeginUpdate();
            try
            {
                lista.Items.Clear();
                foreach (ItemPadrao it in itens)
                {
                    if (grupo != Todos && it.Grupo != grupo) continue;
                    if (q.Length > 0 && it.Padrao.Nome.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                        && it.Padrao.Descricao.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var li = new WF.ListViewItem(it.Padrao.Nome, Imagem(it))
                    {
                        Tag = it,
                        ToolTipText = it.Padrao.Descricao.Length > 0 ? it.Padrao.Nome + ": " + it.Padrao.Descricao : it.Padrao.Nome,
                    };
                    lista.Items.Add(li);
                    if (string.Equals(it.Padrao.Nome, marcado, StringComparison.OrdinalIgnoreCase)) li.Selected = true;
                }
            }
            finally { lista.EndUpdate(); }
            if (lista.SelectedItems.Count > 0) lista.SelectedItems[0].EnsureVisible();
            abas.SelectedTab?.Controls.Add(lista);
            Status();
        }
        void Status()
        {
            if (lista.SelectedItems.Count > 0 && lista.SelectedItems[0].Tag is ItemPadrao it)
                status.Text = it.Padrao.Descricao.Length > 0 ? it.Padrao.Nome + ": " + it.Padrao.Descricao : it.Padrao.Nome;
            else
                status.Text = falha ?? (lista.Items.Count == 0 ? "Nenhum pattern." : "");
        }

        ItemPadrao? doAtual = itens.FirstOrDefault(i => string.Equals(i.Padrao.Nome, atual, StringComparison.OrdinalIgnoreCase));
        abas.SelectedIndex = Math.Max(0, Array.IndexOf(Grupos, doAtual?.Grupo ?? Todos));
        abas.SelectedIndexChanged += (_, _) => Mostrar();
        busca.TextChanged += (_, _) => Mostrar();
        lista.SelectedIndexChanged += (_, _) => Status();
        lista.ItemActivate += (_, _) => d.Acao.PerformClick();

        d.Validar = () =>
        {
            if (lista.SelectedItems.Count == 0 || lista.SelectedItems[0].Tag is not ItemPadrao it) { d.Aviso("Marque um pattern."); return false; }
            escolhido = it.Padrao.Nome;
            return true;
        };
        d.Form.Load += (_, _) => Mostrar();
        d.Form.Shown += (_, _) => { if (lista.SelectedItems.Count > 0) lista.SelectedItems[0].EnsureVisible(); lista.Focus(); };
        d.Form.FormClosed += (_, _) => imagens.Dispose();
        return (d.Form, () => escolhido);
    }
}
