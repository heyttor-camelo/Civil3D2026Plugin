using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Utilitarios.Referencias;

/// <summary>
/// Janela do C3DREFERENCIAS (padrao §8.1, Windows Forms): desenhos de origem das referencias (data
/// shortcuts) em cima, objetos referenciados embaixo. Trocar origem (com a sugestao da revisao do desenho
/// atual) e remover duplicadas ("RUA 01 (1)"). Roda dentro do comando (modal), entao cada acao mexe no
/// desenho na hora.
/// </summary>
internal sealed class DataRefWindow
{
    // Database guardado como object: a janela pode ser montada (e fotografada) fora do Civil.
    private readonly object? _db;
    private readonly string? _desenho;
    private readonly DialogoNativo _d;

    private readonly WF.ListView _origens;
    private readonly WF.ListView _objetos;
    private readonly WF.Label _status;
    private readonly WF.Button _btTrocar, _btSugestao, _btDuplicadas;

    // Sem inicializar aqui: List<DataRefItem> carrega o AutoCAD (fora do Civil a janela abre vazia).
    private List<DataRefItem>? _itensLidos;
    private List<DataRefSource>? _fontesLidas;
    private List<DataRefItem> _itens => _itensLidos ?? new();
    private List<DataRefSource> _fontes => _fontesLidas ?? new();

    public WF.Form Form => _d.Form;

    public static void Abrir(AcadDb.Database db, string? desenho)
    {
        DataRefWindow w = new(db, desenho);
        using (w.Form)
            AcApp.ShowModalDialog(w.Form);
    }

    internal DataRefWindow(object? db, string? desenho)
    {
        _db = db;
        _desenho = desenho;

        _d = new DialogoNativo("Referencias (data shortcuts)",
            "Ao copiar o desenho para uma nova revisao, as referencias continuam apontando para o arquivo da revisao anterior. " +
            "Troque a origem aqui em vez de criar as referencias de novo; se ja ficaram copias com (1), remova as duplicadas.\n\n" +
            "Trocar origem: aponta todas as referencias do desenho de origem selecionado para outro DWG (o Repair Broken References do Civil, de uma vez).\n\n" +
            "Usar sugestao: troca a origem pelo mesmo arquivo com a revisao do desenho atual (ex. ..._IMP_R00 vira ..._IMP_R02). Sem selecao, vale para todas as origens com sugestao.\n\n" +
            "Remover duplicadas: apaga as copias repetidas da mesma referencia (ex. \"RUA 01 (1)\") que nao tem nada ligado; a que tem corredor, sample lines ou profile view fica e volta ao nome original. " +
            "U (desfazer) depois de fechar a janela volta a remocao.\n\nCtrl+Shift+L abre o log.",
            "OK", "", "Fechar");
        _d.Acao.Visible = false;
        _d.Form.AcceptButton = null;
        LogView.Atalho(_d.Form, DataRefCore.Modulo);

        _btTrocar = Btn("Trocar origem...", TrocarOrigem,
            "Aponta todas as referencias do desenho de origem selecionado para outro DWG (o Repair Broken References do Civil, de uma vez).");
        _btSugestao = Btn("Usar sugestao", UsarSugestao,
            "Troca a origem pelo DWG sugerido: o mesmo arquivo com a revisao do desenho atual. Sem selecao, vale para todas as origens com sugestao.");
        _btDuplicadas = Btn("Remover duplicadas", RemoverDuplicadas,
            "Apaga as copias repetidas da mesma referencia (ex. \"RUA 01 (1)\") que nao tem nada ligado. Pede confirmacao antes.");

        _origens = _d.ListaMarcar();
        foreach (string c in new[] { "Arquivo", "Situacao", "Objetos", "Sugestao", "Pasta" })
            _origens.Columns.Add(c);
        _origens.MultiSelect = false;
        _origens.ShowItemToolTips = true;
        _origens.SelectedIndexChanged += (_, _) => Botoes();
        _d.Dica(_origens, "Desenhos de onde vem as referencias. Passe o cursor numa linha para ver o caminho completo.");

        _objetos = _d.ListaMarcar();
        foreach (string c in new[] { "Tipo", "Nome", "Situacao", "Origem", "Perfis" })
            _objetos.Columns.Add(c);
        _objetos.ShowItemToolTips = true;

        var grade = new WF.TableLayoutPanel { ColumnCount = 1, RowCount = 2, AutoSize = true, Margin = new WF.Padding(0) };
        grade.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        grade.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 40f));
        grade.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 60f));
        grade.Controls.Add(Grupo("Desenhos de origem", _origens, _btTrocar, _btSugestao), 0, 0);
        grade.Controls.Add(Grupo("Objetos referenciados", _objetos, _btDuplicadas), 0, 1);
        _d.Esticar(grade);

        _status = _d.NoRodape(_d.Rotulo("", "Resumo das referencias do desenho."));
        var reler = _d.Botao("Reler", "Le de novo as referencias do desenho.");
        reler.Click += (_, _) => TentarReler();
        _d.RodapeEsquerda.Controls.Add(reler);
        _d.RodapeEsquerda.Controls.SetChildIndex(reler, 0);
        _d.Dicas.SetToolTip(_d.Cancelar, "Fecha a janela. U (desfazer) depois de fechar volta a remocao das duplicadas.");

        TentarReler();
    }

    private void TentarReler()
    {
        try
        {
            Reler();
        }
        catch (Exception ex)
        {
            _status.Text = "Falha ao ler as referencias (log: Ctrl+Shift+L).";
            AjustarListas();
            try
            {
                PluginLog.Erro(DataRefCore.Modulo, "leitura das referencias", ex);
            }
            catch (Exception)
            {
                // Fora do Civil (conferencia da janela) o log nao existe.
            }
        }
    }

    private static WF.GroupBox Grupo(string titulo, WF.ListView lista, params WF.Button[] botoes)
    {
        var t = new WF.TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        t.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        t.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        lista.Dock = WF.DockStyle.Fill;
        t.Controls.Add(lista, 0, 0);
        t.Controls.Add(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, botoes), 0, 1);
        var g = new WF.GroupBox { Text = titulo, Dock = WF.DockStyle.Fill, Padding = new WF.Padding(6, 4, 6, 4), Margin = new WF.Padding(0, 0, 0, 6) };
        g.Controls.Add(t);
        return g;
    }

    /// <summary>Tamanho das listas pelo conteudo (para a janela abrir sem rolagem).</summary>
    internal void AjustarListas()
    {
        DialogoNativo.AjustarLista(_origens, 6, 3);
        DialogoNativo.AjustarLista(_objetos, 12, 4);
        foreach (WF.ListView lv in new[] { _origens, _objetos })
            lv.Parent!.Parent!.MinimumSize = new SD.Size(lv.MinimumSize.Width + 16, lv.MinimumSize.Height + 64);
    }

    // ------------------------------------------------------------------ dados

    private void Reler()
    {
        try
        {
            LerDoDesenho();
        }
        catch (Exception ex)
        {
            PluginLog.Erro(DataRefCore.Modulo, "leitura das referencias", ex);
            _status.Text = "Falha ao ler as referencias (log: Ctrl+Shift+L).";
            AjustarListas();
            return;
        }

        _origens.BeginUpdate();
        _origens.Items.Clear();
        foreach (DataRefSource f in _fontes)
        {
            var it = new WF.ListViewItem(new[]
            {
                string.IsNullOrEmpty(f.Caminho) ? "(sem caminho)" : f.Arquivo,
                f.Existe ? "Encontrado" : "Nao encontrado",
                f.Itens.Count.ToString(),
                f.Sugestao is null ? "" : Path.GetFileName(f.Sugestao),
                f.Pasta
            })
            {
                Tag = f,
                ToolTipText = f.Caminho + (f.Sugestao is null ? "" : "\nSugestao: " + f.Sugestao)
            };
            if (!f.Existe)
                it.ForeColor = SD.Color.DarkRed;
            _origens.Items.Add(it);
        }
        _origens.EndUpdate();

        _objetos.BeginUpdate();
        _objetos.Items.Clear();
        foreach (DataRefItem i in _itens)
        {
            _objetos.Items.Add(new WF.ListViewItem(new[]
            {
                i.Tipo,
                i.Nome,
                i.DuplicataDe != null ? $"Duplicada de {i.DuplicataDe}" : i.Situacao,
                i.Arquivo,
                string.Join(", ", i.NomesFilhos)
            })
            {
                ToolTipText = i.Origem + (i.Desatualizada ? "\nDesatualizada: use Synchronize References do Civil." : "")
            });
        }
        _objetos.EndUpdate();
        AjustarListas();

        int quebradas = _itens.Count(i => i.Quebrada);
        int dup = _itens.Count(i => i.DuplicataDe != null);
        _status.Text = _itens.Count == 0
            ? "Nenhuma referencia de data shortcut."
            : $"{_itens.Count} referencia(s), {quebradas} sem origem, {dup} duplicada(s)";
        PluginLog.Info(DataRefCore.Modulo, _status.Text);
        Botoes();
    }

    // Em metodo separado: so carrega o AutoCAD quando chamado.
    private void LerDoDesenho()
    {
        if (_db is not AcadDb.Database db)
            throw new InvalidOperationException("Sem desenho.");
        _itensLidos = DataRefCore.Ler(db);
        _fontesLidas = DataRefCore.Origens(_itens, _desenho);
    }

    private DataRefSource? Selecionada => _origens.SelectedItems.Count > 0 ? _origens.SelectedItems[0].Tag as DataRefSource : null;

    private void Botoes()
    {
        _btTrocar.Enabled = Selecionada is not null;
        _btSugestao.Enabled = Selecionada is DataRefSource s ? s.Sugestao != null : _fontes.Any(f => f.Sugestao != null);
        _btDuplicadas.Enabled = _itens.Any(i => i.DuplicataDe != null);
    }

    // ------------------------------------------------------------------ acoes

    private void TrocarOrigem()
    {
        if (Selecionada is not DataRefSource fonte)
            return;

        using var dlg = new WF.OpenFileDialog
        {
            Title = "Novo desenho de origem",
            Filter = "Desenhos (*.dwg)|*.dwg",
            CheckFileExists = true
        };
        string? pasta = fonte.Sugestao != null ? Path.GetDirectoryName(fonte.Sugestao)
                       : Directory.Exists(fonte.Pasta) ? fonte.Pasta
                       : Path.GetDirectoryName(_desenho ?? "");
        if (!string.IsNullOrEmpty(pasta) && Directory.Exists(pasta))
            dlg.InitialDirectory = pasta;
        if (fonte.Sugestao != null)
            dlg.FileName = Path.GetFileName(fonte.Sugestao);

        if (dlg.ShowDialog(_d.Form) != WF.DialogResult.OK)
            return;

        Aplicar(new[] { (fonte, dlg.FileName) });
    }

    private void UsarSugestao()
    {
        IEnumerable<DataRefSource> alvo = Selecionada is DataRefSource s ? new[] { s } : _fontes;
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

        if (WF.MessageBox.Show(_d.Form, sb.ToString(), "Trocar origem das referencias",
                WF.MessageBoxButtons.OKCancel, WF.MessageBoxIcon.Question) != WF.DialogResult.OK)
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

        WF.MessageBox.Show(_d.Form, msg, "Trocar origem das referencias", WF.MessageBoxButtons.OK,
            falhas.Count > 0 ? WF.MessageBoxIcon.Warning : WF.MessageBoxIcon.Information);
    }

    private void RemoverDuplicadas()
    {
        List<DataRefDupGroup> planos;
        try
        {
            _d.Form.UseWaitCursor = true;
            planos = DataRefCore.PlanejarRemocao((AcadDb.Database)_db!, _itens);
        }
        catch (Exception ex)
        {
            PluginLog.Erro(DataRefCore.Modulo, "analise das duplicadas", ex);
            WF.MessageBox.Show(_d.Form, "Falha ao analisar as duplicadas. Detalhes no log (Ctrl+Shift+L).", _d.Form.Text);
            return;
        }
        finally
        {
            _d.Form.UseWaitCursor = false;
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
            WF.MessageBox.Show(_d.Form, sb.ToString(), "Remover duplicadas", WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
            return;
        }

        sb.AppendLine();
        sb.AppendLine("Para desfazer: U depois de fechar esta janela.");
        if (WF.MessageBox.Show(_d.Form, sb.ToString(), "Remover duplicadas", WF.MessageBoxButtons.OKCancel,
                WF.MessageBoxIcon.Question) != WF.DialogResult.OK)
            return;

        (int apagados, List<string> erros) = DataRefCore.Remover((AcadDb.Database)_db!, ok);
        Reler();
        string msg = $"{apagados} duplicadas apagadas.";
        if (erros.Count > 0)
            msg += "\n\nNao apagadas:\n" + string.Join("\n", erros.Take(15)) + "\n\nDetalhes no log (Ctrl+Shift+L).";
        WF.MessageBox.Show(_d.Form, msg, "Remover duplicadas", WF.MessageBoxButtons.OK,
            erros.Count > 0 ? WF.MessageBoxIcon.Warning : WF.MessageBoxIcon.Information);
    }

    // ------------------------------------------------------------------ interface

    private WF.Button Btn(string text, Action action, string dica)
    {
        WF.Button b = _d.Botao(text, dica);
        b.Click += (_, _) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                PluginLog.Erro(DataRefCore.Modulo, text, ex);
                WF.MessageBox.Show(_d.Form, ex.Message + "\n\nDetalhes no log (Ctrl+Shift+L).", _d.Form.Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Error);
            }
        };
        return b;
    }
}