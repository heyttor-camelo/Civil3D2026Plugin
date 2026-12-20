using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.CorridorTools.FillOrder;

/// <summary>Um fill (Material Area Fill) encontrado no desenho dos Corridors escolhidos.</summary>
internal sealed class FillLinha
{
    public string Assinatura { get; init; } = "";
    public string Nome { get; set; } = "";
    public string Layer { get; init; } = "";
    public string Codes { get; set; } = "";
    public SD.Color Cor { get; init; } = SD.Color.Gray;

    /// <summary>Ultima posicao em que o Civil desenha este fill (maior = mais por cima).</summary>
    public int Topo { get; set; }
}

/// <summary>
/// C3DORDEMFILL: escolhe a ordem dos Material Area Fill (Code Set Style) de um ou mais Corridors em planta.
/// O Civil nao deixa mudar essa ordem (ela sai da baseline, da region e do offset da borda de cada link);
/// o plugin redesenha o Corridor na tela e na plotagem com os fills na ordem da lista. Nada no Corridor nem
/// no Code Set Style muda; a ordem fica gravada no DWG (um U desfaz) e vale so com o plugin carregado.
/// </summary>
public sealed class FillOrderCommands
{
    private const string Titulo = "Ordem dos fills";

    private const string Ajuda =
        "Escolhe qual Material Area Fill do Code Set Style fica por cima em planta.\n\n" +
        "A lista vai de cima (desenhado por ultimo, fica por cima) para baixo. Selecione uma linha e use Topo, Subir, " +
        "Descer e Fundo (ou Ctrl+setas).\n\n" +
        "O Civil decide a ordem sozinho (baseline, region e offset da borda de cada link) e nao tem opcao para mudar. " +
        "O plugin redesenha o Corridor com os fills na ordem da lista, na tela e na plotagem. O Corridor e o Code Set " +
        "Style nao mudam. Depois de um rebuild o desenho e refeito sozinho.\n\n" +
        "Vale so com o plugin carregado: em xref, em outro computador sem o plugin ou num PDF gerado sem ele aparece a " +
        "ordem do Civil.\n\n" +
        "Linhas por cima: feature lines e links do Corridor desenhados depois de todos os fills.\n" +
        "Ordem do Civil: tira a ordem propria dos Corridors escolhidos.\n\n" +
        "Um U desfaz. Ctrl+Shift+L abre o log.";

    [CommandMethod(C3DCommands.Corridor.OrdemFill, CommandFlags.Modal | CommandFlags.UsePickSet)]
    public void OrdemFill()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;

        try
        {
            ed.WriteMessage("\n" + C3DCommands.Corridor.OrdemFill + " v" + C3DVersions.FillOrder + " - ordem dos Material Area Fill dos Corridors em planta.");

            List<AcadDb.ObjectId> ids = Selecionar(ed);
            if (ids.Count == 0)
                return;

            List<FillLinha> linhas;
            FillOrderConfig? atual = null;
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                linhas = LerFills(tr, db, ids);
                foreach (var id in ids)
                {
                    var c = (CivilDb.Corridor)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                    atual ??= FillOrderStore.Obter(db, c.Handle.Value);
                }
                tr.Abort(); // so leitura (o Code Set Style e aberto para escrita so para listar os links)
            }

            if (linhas.Count == 0)
            {
                ed.WriteMessage("\nNenhum Material Area Fill aparece em planta nos Corridors escolhidos (Code Set Style sem fill nos links ou Corridor fora de data).");
                return;
            }

            // Ordem inicial: a gravada; o que nao esta nela entra na ordem do Civil (de cima para baixo).
            var porCivil = linhas.OrderByDescending(l => l.Topo).ToList();
            var inicial = new List<FillLinha>();
            if (atual is not null)
                inicial.AddRange(atual.Ordem.Select(s => porCivil.FirstOrDefault(l => l.Assinatura == s)).OfType<FillLinha>());
            inicial.AddRange(porCivil.Where(l => !inicial.Contains(l)));

            bool linhasPorCima = atual?.LinhasPorCima ?? true;
            Resultado? r = SemJanela()
                ? PelaLinhaDeComando(ed, inicial, linhasPorCima)
                : PelaJanela(inicial, linhasPorCima, atual is not null);
            if (r is null)
                return;

            Aplicar(doc, ids, r);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro("ORDEMFILL", "Falha no " + C3DCommands.Corridor.OrdemFill + ".", ex);
            ed.WriteMessage("\nErro: " + ex.Message + " (detalhes no C3DLOG)");
        }
    }

    private sealed record Resultado(bool Civil, List<string> Ordem, bool LinhasPorCima);

    private static List<AcadDb.ObjectId> Selecionar(Editor ed)
    {
        var filtro = new SelectionFilter(new[] { new AcadDb.TypedValue((int)AcadDb.DxfCode.Start, "AECC_CORRIDOR") });
        PromptSelectionResult implied = ed.SelectImplied();
        if (implied.Status == PromptStatus.OK && implied.Value is not null)
        {
            var ja = implied.Value.GetObjectIds().Where(i => i.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(CivilDb.Corridor)))).ToList();
            if (ja.Count > 0)
                return ja;
        }

        var opt = new PromptSelectionOptions { MessageForAdding = "\nSelecione os Corridors: " };
        PromptSelectionResult res = ed.GetSelection(opt, filtro);
        return res.Status == PromptStatus.OK && res.Value is not null
            ? res.Value.GetObjectIds().ToList()
            : new List<AcadDb.ObjectId>();
    }

    /// <summary>Fills que aparecem no desenho dos Corridors, com nome do estilo e codes do Code Set Style.</summary>
    private static List<FillLinha> LerFills(AcadDb.Transaction tr, AcadDb.Database db, List<AcadDb.ObjectId> ids)
    {
        var porAss = new Dictionary<string, FillLinha>(StringComparer.OrdinalIgnoreCase);
        var nomesPorLayer = new Dictionary<string, (SortedSet<string> Estilos, SortedSet<string> Codes)>(StringComparer.OrdinalIgnoreCase);
        var codeSets = new HashSet<AcadDb.ObjectId>();
        int deslocamento = 0;

        foreach (var id in ids)
        {
            var corr = (CivilDb.Corridor)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            if (!corr.CodeSetStyleId.IsNull && codeSets.Add(corr.CodeSetStyleId))
                LerCodeSet(tr, corr.CodeSetStyleId, nomesPorLayer);

            List<FillPeca> pecas = FillOrderCache.Explodir(corr);
            try
            {
                foreach (var p in pecas.Where(p => p.Hachura))
                {
                    var h = (AcadDb.Hatch)p.Entidade;
                    if (!porAss.TryGetValue(p.Assinatura, out FillLinha? l))
                    {
                        l = new FillLinha { Assinatura = p.Assinatura, Layer = h.Layer, Cor = CorDe(tr, h) };
                        porAss.Add(p.Assinatura, l);
                    }
                    l.Topo = Math.Max(l.Topo, deslocamento + p.Indice);
                }
                deslocamento += pecas.Count;
            }
            finally
            {
                foreach (var p in pecas)
                    p.Entidade.Dispose();
            }
        }

        foreach (FillLinha l in porAss.Values)
        {
            string padrao = l.Assinatura.Split('|').ElementAtOrDefault(1) ?? "";
            if (nomesPorLayer.TryGetValue(l.Layer, out var n) && n.Estilos.Count > 0)
            {
                l.Nome = string.Join(", ", n.Estilos);
                l.Codes = string.Join(", ", n.Codes);
            }
            else
            {
                l.Nome = l.Layer;
            }
            if (porAss.Values.Count(o => o.Layer.Equals(l.Layer, StringComparison.OrdinalIgnoreCase)) > 1)
                l.Nome += " (" + padrao + ")";
        }
        return porAss.Values.ToList();
    }

    private static void LerCodeSet(AcadDb.Transaction tr, AcadDb.ObjectId codeSetId,
        Dictionary<string, (SortedSet<string> Estilos, SortedSet<string> Codes)> nomesPorLayer)
    {
        try
        {
            // SubentityStyleType filtra a lista (links); exige abrir para escrita. A transacao e abortada.
            var css = (Autodesk.Civil.DatabaseServices.Styles.CodeSetStyle)tr.GetObject(codeSetId, AcadDb.OpenMode.ForWrite);
            css.SubentityStyleType = Autodesk.Civil.DatabaseServices.Styles.SubassemblySubentityStyleType.LinkType;
            foreach (Autodesk.Civil.DatabaseServices.Styles.CodeSetStyleItem it in css)
            {
                AcadDb.ObjectId fill;
                try { fill = it.MaterialAreaFillStyleId; }
                catch { continue; }
                if (fill.IsNull)
                    continue;
                var estilo = tr.GetObject(fill, AcadDb.OpenMode.ForRead);
                string nome = (estilo as Autodesk.Civil.DatabaseServices.Styles.StyleBase)?.Name ?? "";
                string? layer = LayerDoFill(estilo);
                if (string.IsNullOrEmpty(layer))
                    continue;
                if (!nomesPorLayer.TryGetValue(layer, out var n))
                    nomesPorLayer[layer] = n = (new SortedSet<string>(StringComparer.OrdinalIgnoreCase), new SortedSet<string>(StringComparer.OrdinalIgnoreCase));
                if (nome.Length > 0)
                    n.Estilos.Add(nome);
                string code = it.Code ?? "";
                if (code.Length > 0)
                    n.Codes.Add(code);
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("ORDEMFILL", "Nao consegui ler os nomes do Code Set Style: " + ex.Message);
        }
    }

    /// <summary>
    /// Layer da area em planta do Shape Style usado como Material Area Fill. Por reflexao: os nomes do
    /// metodo e do enum (GetDisplayStylePlan + Area/Fill) variam entre versoes da API.
    /// </summary>
    private static string? LayerDoFill(object estilo)
    {
        try
        {
            foreach (var m in estilo.GetType().GetMethods())
            {
                if (!m.Name.StartsWith("GetDisplayStylePlan", StringComparison.Ordinal))
                    continue;
                var ps = m.GetParameters();
                if (ps.Length != 1 || !ps[0].ParameterType.IsEnum)
                    continue;
                foreach (string valor in Enum.GetNames(ps[0].ParameterType))
                {
                    if (valor.IndexOf("Area", StringComparison.OrdinalIgnoreCase) < 0 &&
                        valor.IndexOf("Fill", StringComparison.OrdinalIgnoreCase) < 0 &&
                        valor.IndexOf("Hatch", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    object? ds = m.Invoke(estilo, new[] { Enum.Parse(ps[0].ParameterType, valor) });
                    if (ds?.GetType().GetProperty("Layer")?.GetValue(ds) is string layer && layer.Length > 0)
                        return layer;
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static SD.Color CorDe(AcadDb.Transaction tr, AcadDb.Hatch h)
    {
        try
        {
            Autodesk.AutoCAD.Colors.Color c = h.Color;
            if (c.IsByLayer && tr.GetObject(h.LayerId, AcadDb.OpenMode.ForRead) is AcadDb.LayerTableRecord ltr)
                c = ltr.Color;
            return c.ColorValue;
        }
        catch
        {
            return SD.Color.Gray;
        }
    }

    private static void Aplicar(Document doc, List<AcadDb.ObjectId> ids, Resultado r)
    {
        AcadDb.Database db = doc.Database;
        Editor ed = doc.Editor;
        var cfg = r.Civil ? null : new FillOrderConfig { Ordem = r.Ordem, LinhasPorCima = r.LinhasPorCima };

        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (var id in ids)
            {
                var c = (CivilDb.Corridor)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                FillOrderStore.Gravar(tr, db, c.Handle.Value, cfg);
            }
            tr.Commit();
        }
        FillOrderStore.Carregar(db);

        foreach (var id in ids)
            FillOrderCache.Invalidar(id);
        if (cfg is not null)
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            foreach (var id in ids)
                FillOrderCache.Montar(tr, id);
            tr.Commit();
        }
        ed.Regen();
        FillOrderCache.Descartar();

        string txt = r.Civil
            ? ids.Count + " Corridor(s) de volta a ordem do Civil."
            : ids.Count + " Corridor(s) com os fills na ordem escolhida (de cima para baixo): " + string.Join(" > ", r.Ordem.Select(s => s.Split('|')[0])) + ".";
        ed.WriteMessage("\n" + txt + " Um U desfaz.");
        PluginLog.Info("ORDEMFILL", txt);
    }

    // ------------------------------------------------------------------ linha de comando (FILEDIA = 0)

    private static bool SemJanela()
    {
        try { return Convert.ToInt32(AcApp.GetSystemVariable("FILEDIA")) == 0; }
        catch { return false; }
    }

    private static Resultado? PelaLinhaDeComando(Editor ed, List<FillLinha> linhas, bool linhasPorCima)
    {
        ed.WriteMessage("\nFills, de cima (por cima de tudo) para baixo:");
        for (int i = 0; i < linhas.Count; i++)
            ed.WriteMessage("\n  " + (i + 1) + ". " + linhas[i].Nome + "  [" + linhas[i].Layer + "]" + (linhas[i].Codes.Length > 0 ? "  " + linhas[i].Codes : ""));

        var opt = new PromptStringOptions("\nNova ordem de cima para baixo (ex. 2,1,3), Civil, ou Enter para aplicar a lista: ") { AllowSpaces = false };
        PromptResult pr = ed.GetString(opt);
        if (pr.Status != PromptStatus.OK)
            return null;
        string s = (pr.StringResult ?? "").Trim();
        if (s.Equals("Civil", StringComparison.OrdinalIgnoreCase) || s.Equals("C", StringComparison.OrdinalIgnoreCase))
            return new Resultado(true, new List<string>(), linhasPorCima);

        var ordem = new List<FillLinha>();
        if (s.Length > 0)
        {
            foreach (string parte in s.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(parte.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= linhas.Count && !ordem.Contains(linhas[n - 1]))
                    ordem.Add(linhas[n - 1]);
            }
        }
        ordem.AddRange(linhas.Where(l => !ordem.Contains(l)));
        return new Resultado(false, ordem.Select(l => l.Assinatura).ToList(), linhasPorCima);
    }

    // ------------------------------------------------------------------ janela

    private static Resultado? PelaJanela(List<FillLinha> inicial, bool linhasPorCima, bool temOrdem)
    {
        var linhas = inicial.ToList();
        var d = new DialogoNativo(Titulo, Ajuda, "Aplicar ordem",
            "Redesenha os fills dos Corridors escolhidos na ordem da lista: o de cima fica por cima de todos.");
        LogView.Atalho(d.Form, "ORDEMFILL");
        d.LarguraMinima = 420;

        var imagens = new WF.ImageList { ImageSize = new SD.Size(16, 16), ColorDepth = WF.ColorDepth.Depth32Bit };
        var lista = new WF.ListView
        {
            View = WF.View.Details,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = false,
            HeaderStyle = WF.ColumnHeaderStyle.Nonclickable,
            SmallImageList = imagens,
            Margin = new WF.Padding(3, 2, 3, 2)
        };
        lista.Columns.Add("Fill style");
        lista.Columns.Add("Layer");
        lista.Columns.Add("Codes");
        d.Dica(lista, "De cima para baixo: o primeiro fill fica por cima de todos. Selecione uma linha e mova com os botoes ou Ctrl+setas.");

        for (int i = 0; i < linhas.Count; i++)
        {
            var bmp = new SD.Bitmap(16, 16);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.Clear(SD.Color.Transparent);
                using var b = new SD.SolidBrush(linhas[i].Cor);
                g.FillRectangle(b, 2, 2, 12, 12);
                g.DrawRectangle(SD.Pens.DimGray, 2, 2, 11, 11);
            }
            imagens.Images.Add(linhas[i].Assinatura, bmp);
        }

        void Preencher(FillLinha? selecionar)
        {
            lista.BeginUpdate();
            lista.Items.Clear();
            foreach (FillLinha l in linhas)
            {
                var it = new WF.ListViewItem(l.Nome, l.Assinatura) { Tag = l, ToolTipText = l.Assinatura.Replace("|", "  ") };
                it.SubItems.Add(l.Layer);
                it.SubItems.Add(l.Codes);
                lista.Items.Add(it);
                if (l == selecionar)
                {
                    it.Selected = true;
                    it.Focused = true;
                }
            }
            lista.EndUpdate();
            lista.SelectedItems.Cast<WF.ListViewItem>().FirstOrDefault()?.EnsureVisible();
        }

        void Mover(int para)
        {
            if (lista.SelectedItems.Count == 0 || lista.SelectedItems[0].Tag is not FillLinha l)
                return;
            int de = linhas.IndexOf(l);
            int alvo = para switch
            {
                int.MinValue => 0,
                int.MaxValue => linhas.Count - 1,
                _ => Math.Max(0, Math.Min(linhas.Count - 1, de + para))
            };
            if (alvo == de)
                return;
            linhas.RemoveAt(de);
            linhas.Insert(alvo, l);
            Preencher(l);
        }

        Preencher(linhas.FirstOrDefault());
        DialogoNativo.AjustarLista(lista, 14, 4);
        lista.ShowItemToolTips = true;

        lista.KeyDown += (_, e) =>
        {
            if (!e.Control)
                return;
            if (e.KeyCode == WF.Keys.Up) { Mover(e.Shift ? int.MinValue : -1); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == WF.Keys.Down) { Mover(e.Shift ? int.MaxValue : 1); e.Handled = e.SuppressKeyPress = true; }
        };

        WF.Button topo = d.Botao("Topo", "Leva o fill selecionado para cima de todos.");
        WF.Button subir = d.Botao("Subir", "Sobe uma posicao (Ctrl+seta para cima).");
        WF.Button descer = d.Botao("Descer", "Desce uma posicao (Ctrl+seta para baixo).");
        WF.Button fundo = d.Botao("Fundo", "Leva o fill selecionado para baixo de todos.");
        topo.Click += (_, _) => Mover(int.MinValue);
        subir.Click += (_, _) => Mover(-1);
        descer.Click += (_, _) => Mover(1);
        fundo.Click += (_, _) => Mover(int.MaxValue);
        foreach (var b in new[] { topo, subir, descer, fundo })
        {
            b.MinimumSize = new SD.Size(80, 0);
            b.Dock = WF.DockStyle.Top;
        }

        var botoes = DialogoNativo.Fluxo(WF.FlowDirection.TopDown, topo, subir, descer, fundo);
        botoes.Dock = WF.DockStyle.Fill;
        var corpo = new WF.TableLayoutPanel { ColumnCount = 2, RowCount = 1, Margin = new WF.Padding(0) };
        corpo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        corpo.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        corpo.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        lista.Dock = WF.DockStyle.Fill;
        corpo.Controls.Add(lista, 0, 0);
        corpo.Controls.Add(botoes, 1, 0);
        corpo.MinimumSize = new SD.Size(lista.MinimumSize.Width + 100, lista.MinimumSize.Height);
        d.Esticar(corpo);

        WF.CheckBox porCima = d.NoRodape(d.Caixa("Linhas por cima", linhasPorCima,
            "Feature lines e links do Corridor desenhados depois de todos os fills."));
        bool civil = false;
        WF.Button ordemCivil = d.NoRodape(d.Botao("Ordem do Civil",
            "Tira a ordem propria dos Corridors escolhidos: volta o desenho do Civil."));
        ordemCivil.Enabled = temOrdem;
        ordemCivil.Click += (_, _) =>
        {
            civil = true;
            d.Form.DialogResult = WF.DialogResult.OK;
            d.Form.Close();
        };

        if (AcApp.ShowModalDialog(d.Form) != WF.DialogResult.OK)
            return null;
        return new Resultado(civil, linhas.Select(l => l.Assinatura).ToList(), porCima.Checked);
    }
}
