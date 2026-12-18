using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;
using Civil3D2026Plugin.UI.Ribbon;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.UI;

/// <summary>
/// C3DMODULOS: janela para marcar quais modulos aparecem na Ribbon (e iniciam seus servicos na
/// proxima carga). Aplicar grava e reconstroi a Ribbon. Janela no padrao §8.1 (Windows Forms nativa).
/// </summary>
public static class ModulesWindow
{
    public static void Open()
    {
        (WF.Form f, Func<Dictionary<CommandCatalog.ModuleDefinition, bool>?> resultado) =
            Criar(CommandCatalog.Modules, ModuleSettings.IsEnabled, ModuleSettings.Path);
        Dictionary<CommandCatalog.ModuleDefinition, bool>? escolha;
        using (f)
            escolha = AcApp.ShowModalDialog(f) == WF.DialogResult.OK ? resultado() : null;
        if (escolha is null)
            return;

        foreach (KeyValuePair<CommandCatalog.ModuleDefinition, bool> kv in escolha)
            ModuleSettings.SetEnabled(kv.Key, kv.Value);
        ModuleSettings.Save();

        bool rebuilt = RibbonUiManager.RebuildRibbon(activate: true);
        try
        {
            AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                $"\n[C3DMODULOS] {escolha.Count - ModuleSettings.DisabledCount} de {escolha.Count} modulo(s) ativos; " +
                (rebuilt ? "Ribbon reconstruida." : "a Ribbon sera refeita quando estiver disponivel.") +
                (ModuleSettings.DisabledCount > 0 ? " Servicos dos modulos desativados param na proxima carga da DLL." : ""));
        }
        catch
        {
            // Sem documento ativo.
        }
    }

    /// <summary>Monta a janela sem AutoCAD (pode ser fotografada fora do Civil).</summary>
    internal static (WF.Form Janela, Func<Dictionary<CommandCatalog.ModuleDefinition, bool>?> Resultado) Criar(
        IReadOnlyList<CommandCatalog.ModuleDefinition> modulos, Func<CommandCatalog.ModuleDefinition, bool> ativo, string arquivo)
    {
        var d = new DialogoNativo("Modulos do plugin",
            "Marque os modulos que aparecem na Ribbon e na lista de comandos.\n\n" +
            "Os desmarcados nao iniciam seus servicos na proxima vez que a DLL carregar; digitar o comando continua funcionando. " +
            "Os modulos de Geral ficam sempre ativos.\n\nPasse o cursor sobre um modulo para ver os comandos dele.\n\nArquivo: " + arquivo,
            "Aplicar", "Grava a escolha e reconstroi a Ribbon.");

        var caixas = new List<(WF.CheckBox Caixa, CommandCatalog.ModuleDefinition Modulo)>();
        var grupos = new List<(WF.GroupBox Grupo, int Itens)>();
        foreach (IGrouping<string, CommandCatalog.ModuleDefinition> categoria in modulos.GroupBy(m => m.Category))
        {
            var itens = new List<WF.Control>();
            foreach (CommandCatalog.ModuleDefinition m in categoria)
            {
                bool fixo = string.Equals(m.Category, "Geral", StringComparison.OrdinalIgnoreCase);
                string versao = string.IsNullOrWhiteSpace(m.Version) ? "" : "  v" + m.Version;
                string dica = string.Join("\n", m.Commands.Select(c => c.Name + " - " + c.Title)) +
                              (m.ShowInRibbon ? "" : "\nSo linha de comando (fora da Ribbon).");
                var cb = d.Caixa(m.Name + versao, ativo(m), dica);
                cb.Enabled = !fixo;
                caixas.Add((cb, m));
                itens.Add(cb);
            }
            WF.GroupBox g = d.Grupo(categoria.Key, itens.ToArray());
            g.Dock = WF.DockStyle.Fill;
            grupos.Add((g, itens.Count + 2));
        }

        // Duas colunas equilibradas pela quantidade de itens (a janela fica larga, nao alta).
        var colunas = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        colunas.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        colunas.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        var pilhas = new[] { Pilha(), Pilha() };
        int[] altura = new int[2];
        int total = grupos.Sum(g => g.Itens);
        foreach ((WF.GroupBox g, int n) in grupos)
        {
            int col = altura[0] + n <= (total + 1) / 2 || altura[0] <= altura[1] ? 0 : 1;
            pilhas[col].Controls.Add(g);
            altura[col] += n;
        }
        static WF.TableLayoutPanel Pilha()
        {
            var p = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 0, 8, 0) };
            p.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
            return p;
        }
        colunas.Controls.Add(pilhas[0], 0, 0);
        colunas.Controls.Add(pilhas[1], 1, 0);
        d.Adicionar(colunas);

        var bTodos = d.NoRodape(d.Botao("Todos", "Marca todos os modulos."));
        var bNenhum = d.NoRodape(d.Botao("Nenhum", "Desmarca todos os modulos (os de Geral ficam)."));
        bTodos.Click += (_, _) => { foreach ((WF.CheckBox c, _) in caixas) if (c.Enabled) c.Checked = true; };
        bNenhum.Click += (_, _) => { foreach ((WF.CheckBox c, _) in caixas) if (c.Enabled) c.Checked = false; };

        Dictionary<CommandCatalog.ModuleDefinition, bool>? resultado = null;
        d.Validar = () =>
        {
            resultado = caixas.ToDictionary(x => x.Modulo, x => x.Caixa.Checked);
            return true;
        };
        return (d.Form, () => resultado);
    }
}
