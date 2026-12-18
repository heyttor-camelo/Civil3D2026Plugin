using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Replicar objetos nas pranchas (C3DREPLICAR): copia os objetos selecionados no layout atual para
/// os layouts escolhidos, na mesma posicao do papel ou deslocados (ponto base -> ponto de destino).
/// Cada copia recebe um XData com a chave do grupo de origem; assim "Substituir copias anteriores"
/// troca as copias feitas antes com os mesmos objetos, e Remover apaga so o que o plugin inseriu.
/// </summary>
internal static class LayoutReplicar
{
    private const string Mod = "Layouts";
    public const string RegApp = "C3DREPLICAR";

    /// <summary>Layouts marcados no explorador, para a janela ja vir com eles marcados.</summary>
    public static Func<List<string>>? MarcadosNoPainel { get; set; }

    /// <summary>Um layout na janela de escolha.</summary>
    internal sealed record Alvo(string Nome, int Ordem, bool JaTemCopia, bool EhOrigem);

    /// <summary>
    /// Chave do grupo: hash dos handles dos objetos de origem. Se um objeto selecionado for ele mesmo
    /// uma copia do plugin, a chave e a do grupo original (replicar a partir de uma copia continua
    /// o mesmo grupo).
    /// </summary>
    public static string Chave(Database db, IEnumerable<ObjectId> ids)
    {
        var handles = new SortedSet<string>(StringComparer.Ordinal);
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in ids)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity e)
                    continue;
                string? origem = ChaveGravada(e);
                handles.Add(origem is null ? e.Handle.ToString() : "G:" + origem);
            }
            tr.Commit();
        }
        if (handles.Count == 1 && handles.First().StartsWith("G:", StringComparison.Ordinal))
            return handles.First().Substring(2);
        byte[] h = SHA1.HashData(Encoding.UTF8.GetBytes(string.Join("|", handles)));
        return Convert.ToHexString(h, 0, 10);
    }

    /// <summary>Chave gravada no XData de uma copia do plugin (null = objeto comum).</summary>
    public static string? ChaveGravada(Entity e)
    {
        using ResultBuffer? rb = e.GetXDataForApplication(RegApp);
        if (rb is null)
            return null;
        foreach (TypedValue tv in rb)
        {
            if (tv.TypeCode == (int)DxfCode.ExtendedDataAsciiString && tv.Value is string s && s.Length > 0)
                return s;
        }
        return null;
    }

    /// <summary>Layouts do desenho na ordem das abas, com a informacao de ja terem copia do grupo.</summary>
    public static List<Alvo> Alvos(Database db, string chave, string? layoutOrigem)
    {
        var lista = new List<Alvo>();
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach ((AcadDb.Layout layout, BlockTableRecord btr) in Layouts(tr, db))
            {
                bool tem = false;
                foreach (ObjectId id in btr)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is Entity e && ChaveGravada(e) == chave)
                    {
                        tem = true;
                        break;
                    }
                }
                lista.Add(new Alvo(layout.LayoutName, layout.TabOrder, tem,
                    layoutOrigem is not null && layout.LayoutName.Equals(layoutOrigem, StringComparison.OrdinalIgnoreCase)));
            }
            tr.Commit();
        }
        return lista.OrderBy(a => a.Ordem).ToList();
    }

    /// <summary>
    /// Copia os objetos para cada layout, aplica o deslocamento e grava o XData. Com
    /// <paramref name="substituir"/>, as copias anteriores do mesmo grupo nesses layouts sao apagadas.
    /// </summary>
    public static OpResult Replicar(Document doc, IList<ObjectId> objetos, IList<string> layouts, Vector3d deslocamento, bool substituir)
    {
        Database db = doc.Database;
        if (objetos.Count == 0)
            return new OpResult(0, 0, "Nenhum objeto para replicar.") { Mudou = false };
        if (layouts.Count == 0)
            return new OpResult(0, 0, "Nenhum layout escolhido.") { Mudou = false };

        string chave = Chave(db, objetos);
        var alvo = new HashSet<string>(layouts, StringComparer.OrdinalIgnoreCase);
        int ok = 0, falhas = 0, copiados = 0, apagados = 0;
        var erros = new List<string>();

        using (doc.LockDocument())
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            GarantirRegApp(tr, db);
            var ids = new ObjectIdCollection(objetos.ToArray());

            foreach ((AcadDb.Layout layout, BlockTableRecord btr) in Layouts(tr, db))
            {
                if (!alvo.Contains(layout.LayoutName))
                    continue;
                try
                {
                    if (substituir)
                        apagados += ApagarCopias(tr, btr, chave, objetos);

                    var map = new IdMapping();
                    db.DeepCloneObjects(ids, btr.ObjectId, map, false);
                    var mat = Matrix3d.Displacement(deslocamento);
                    foreach (IdPair par in map)
                    {
                        if (!par.IsPrimary || !par.IsCloned)
                            continue;
                        if (tr.GetObject(par.Value, OpenMode.ForWrite) is not Entity e)
                            continue;
                        if (!deslocamento.IsZeroLength())
                            e.TransformBy(mat);
                        e.XData = new ResultBuffer(
                            new TypedValue((int)DxfCode.ExtendedDataRegAppName, RegApp),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, chave));
                        copiados++;
                    }
                    ok++;
                }
                catch (System.Exception ex)
                {
                    falhas++;
                    erros.Add($"{layout.LayoutName}: {ex.Message}");
                    PluginLog.Erro(Mod, $"Replicar em {layout.LayoutName}: {ex.Message}", ex);
                }
            }
            tr.Commit();
        }

        var sb = new StringBuilder();
        sb.Append($"Replicado em {ok} de {layouts.Count} layouts: {copiados} objetos copiados");
        if (apagados > 0)
            sb.Append($", {apagados} copias anteriores substituidas");
        if (!deslocamento.IsZeroLength())
            sb.Append($", deslocamento {deslocamento.X.ToString("0.##", CultureInfo.InvariantCulture)}, {deslocamento.Y.ToString("0.##", CultureInfo.InvariantCulture)} mm");
        sb.Append('.');
        if (erros.Count > 0)
            sb.Append(" Falhas: " + string.Join("; ", erros.Take(5)));
        return new OpResult(ok, falhas, sb.ToString());
    }

    /// <summary>Apaga, nos layouts escolhidos, as copias do grupo dos objetos selecionados.</summary>
    public static OpResult Remover(Document doc, IList<ObjectId> objetos, IList<string> layouts)
    {
        Database db = doc.Database;
        string chave = Chave(db, objetos);
        var alvo = new HashSet<string>(layouts, StringComparer.OrdinalIgnoreCase);
        int ok = 0, apagados = 0;
        using (doc.LockDocument())
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach ((AcadDb.Layout layout, BlockTableRecord btr) in Layouts(tr, db))
            {
                if (!alvo.Contains(layout.LayoutName))
                    continue;
                int n = ApagarCopias(tr, btr, chave, objetos);
                apagados += n;
                if (n > 0)
                    ok++;
            }
            tr.Commit();
        }
        return new OpResult(ok, 0, $"Removidas {apagados} copias em {ok} layouts. Os objetos selecionados ficaram.") { Mudou = apagados > 0 };
    }

    private static int ApagarCopias(Transaction tr, BlockTableRecord btr, string chave, IList<ObjectId> preservar)
    {
        int n = 0;
        var manter = new HashSet<ObjectId>(preservar);
        foreach (ObjectId id in btr)
        {
            if (manter.Contains(id))
                continue;
            if (tr.GetObject(id, OpenMode.ForRead) is Entity e && ChaveGravada(e) == chave)
            {
                e.UpgradeOpen();
                e.Erase();
                n++;
            }
        }
        return n;
    }

    private static void GarantirRegApp(Transaction tr, Database db)
    {
        var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (rat.Has(RegApp))
            return;
        rat.UpgradeOpen();
        var r = new RegAppTableRecord { Name = RegApp };
        rat.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    private static IEnumerable<(AcadDb.Layout Layout, BlockTableRecord Btr)> Layouts(Transaction tr, Database db)
    {
        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry e in dic)
        {
            var layout = (AcadDb.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
            if (layout.ModelType)
                continue;
            yield return (layout, (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForRead));
        }
    }

    // ------------------------------------------------------------------
    // Janela de escolha das pranchas
    // ------------------------------------------------------------------

    /// <summary>Escolha feita na janela.</summary>
    internal sealed record Escolha(List<string> Layouts, bool Substituir);

    /// <summary>
    /// Janela com a lista de layouts para marcar. <paramref name="remover"/> muda os textos para o
    /// modo Remover (so layouts que ja tem copia podem ser marcados).
    /// </summary>
    public static Escolha? Escolher(List<Alvo> alvos, int objetos, string posicao, bool remover)
    {
        (WF.Form f, Func<Escolha?> resultado) = Criar(alvos, objetos, posicao, remover, MarcadosNoPainel);
        using (f)
            return AcApp.ShowModalDialog(f) == WF.DialogResult.OK ? resultado() : null;
    }

    /// <summary>Janela de escolha (padrao §8.1, sem AutoCAD).</summary>
    internal static (WF.Form Janela, Func<Escolha?> Resultado) Criar(List<Alvo> alvos, int objetos, string posicao, bool remover,
        Func<List<string>>? marcadosNoPainel)
    {
        var d = new DialogoNativo(remover ? "Remover copias das pranchas" : "Replicar nas pranchas",
            remover
                ? "Marque as pranchas de onde sair a copia destes objetos. So as copias feitas pelo plugin sao apagadas; os objetos selecionados ficam.\n\n" +
                  "So pranchas que ja tem copia podem ser marcadas."
                : "Marque as pranchas que recebem a copia dos objetos selecionados.\n\n" +
                  "Substituir: nas pranchas marcadas, as copias feitas antes pelo plugin com estes mesmos objetos sao apagadas antes de copiar de novo. Desmarque para acumular.\n\n" +
                  "Do painel: marca as pranchas marcadas no explorador de layouts (C3DLAYOUT).\n\nShift/Ctrl seleciona varias linhas; Espaco marca todas as selecionadas.",
            remover ? "Remover" : "Replicar",
            remover ? "Apaga as copias nas pranchas marcadas. Ctrl+Z desfaz." : "Copia os objetos nas pranchas marcadas. Ctrl+Z desfaz.");

        var bTodas = d.Botao("Todas", "Marca todas as pranchas da lista.");
        var bNenhuma = d.Botao("Nenhuma", "Desmarca todas.");
        var bPainel = d.Botao("Do painel", "Marca as pranchas que estao marcadas no explorador de layouts (C3DLAYOUT).");
        d.Adicionar(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, bTodas, bNenhuma, bPainel));

        WF.ListView lista = d.Dica(d.ListaMarcar("Layout", "Situacao"), "Pranchas do desenho, na ordem das abas.");
        List<string> doPainel = marcadosNoPainel?.Invoke() ?? new List<string>();
        foreach (Alvo a in alvos)
        {
            var it = new WF.ListViewItem(a.Nome);
            it.SubItems.Add(a.EhOrigem ? "Origem" : a.JaTemCopia ? "Ja tem copia" : "");
            it.ToolTipText = a.EhOrigem ? "Prancha onde os objetos selecionados estao."
                : a.JaTemCopia ? (remover ? "Tem copia destes objetos feita pelo plugin." : "Ja recebeu uma copia destes objetos; com Substituir marcado, ela e refeita.")
                : remover ? "Sem copia destes objetos nesta prancha." : "";
            it.Checked = !a.EhOrigem && (remover ? a.JaTemCopia : doPainel.Contains(a.Nome, StringComparer.OrdinalIgnoreCase));
            if (a.EhOrigem || (remover && !a.JaTemCopia))
                DialogoNativo.Bloquear(it);
            lista.Items.Add(it);
        }
        lista.ShowItemToolTips = true;
        DialogoNativo.AjustarLista(lista);
        d.Adicionar(lista);

        var substituir = d.NoRodape(d.Caixa("Substituir", true,
            "Nas pranchas marcadas, as copias feitas antes pelo plugin com estes mesmos objetos sao apagadas antes de copiar de novo. Desmarque para acumular."));
        substituir.Visible = !remover;
        d.NoRodape(d.Rotulo($"{objetos} objeto(s)" + (remover ? "" : $", {posicao}"),
            remover ? "Objetos selecionados; eles ficam, so as copias saem." : "Objetos selecionados e posicao no papel."));

        void Marcar(Func<WF.ListViewItem, bool> m)
        {
            foreach (WF.ListViewItem it in lista.Items)
                if (!DialogoNativo.Bloqueado(it))
                    it.Checked = m(it);
        }
        bTodas.Click += (_, _) => Marcar(_ => true);
        bNenhuma.Click += (_, _) => Marcar(_ => false);
        bPainel.Click += (_, _) =>
        {
            List<string> m = marcadosNoPainel?.Invoke() ?? new List<string>();
            if (m.Count == 0)
            {
                d.Aviso("O explorador de layouts nao esta aberto ou nao tem pranchas marcadas.");
                return;
            }
            Marcar(it => m.Contains(it.Text, StringComparer.OrdinalIgnoreCase));
        };

        Escolha? resultado = null;
        d.Validar = () =>
        {
            var sel = lista.Items.Cast<WF.ListViewItem>().Where(it => it.Checked && !DialogoNativo.Bloqueado(it)).Select(it => it.Text).ToList();
            if (sel.Count == 0)
            {
                d.Aviso("Marque pelo menos uma prancha.");
                return false;
            }
            resultado = new Escolha(sel, substituir.Checked);
            return true;
        };
        return (d.Form, () => resultado);
    }
}