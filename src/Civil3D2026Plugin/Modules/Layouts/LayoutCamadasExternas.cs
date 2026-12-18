using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>Viewport de outro desenho, para a lista de escolha.</summary>
internal sealed record ViewportExterna(string Rotulo, long Handle);

/// <summary>
/// Importar VP overrides de uma viewport de outro DWG: o VP Freeze e os VP overrides dela viram
/// um layer state temporario na origem, que e trazido para o desenho atual, restaurado nas
/// viewports escolhidas e apagado dos dois desenhos. O layer state casa as layers pelo nome
/// completo (XREF|LAYER); para xrefs de nomes diferentes a correspondencia escolhida na janela
/// (XrefMapeamento) e aplicada depois, layer a layer, direto na viewport.
/// </summary>
internal static class LayoutCamadasExternas
{
    private const string Mod = "Layouts";

    /// <summary>Viewports de modelo de todos os layouts do arquivo, na ordem das abas.</summary>
    public static List<ViewportExterna> Viewports(string arquivo)
    {
        var lista = new List<(int Tab, ViewportExterna Vp)>();
        Abrir(arquivo, (db, _) =>
        {
            double fator = LayoutReader.FatorUnidade(db);
            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dic)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (lay.ModelType)
                    continue;
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead);
                HashSet<ObjectId> papel = LayoutReader.ViewportsDoPapel(tr, lay, btr);
                int n = 0;
                foreach (ObjectId id in btr)
                {
                    if (papel.Contains(id) || tr.GetObject(id, OpenMode.ForRead) is not Viewport vp)
                        continue;
                    n++;
                    string escala = LayoutOps.EscalaTexto(vp.CustomScale, fator);
                    lista.Add((lay.TabOrder, new ViewportExterna(
                        $"{lay.LayoutName}  #{n}   {escala}   {vp.Width:0.#} x {vp.Height:0.#}", id.Handle.Value)));
                }
            }
            tr.Commit();
        });
        return lista.OrderBy(x => x.Tab).Select(x => x.Vp).ToList();
    }

    /// <summary>
    /// Janela de correspondencia de xrefs (so se este desenho tiver xrefs). Devolve o mapa
    /// xref daqui -> prefixo da origem (null = nao mexer); vazio se nao ha xrefs; null se cancelou.
    /// </summary>
    public static Dictionary<string, string?>? EscolherXrefs(Document doc, string arquivo)
    {
        if (Civil3D2026Plugin.Modules.Utilitarios.XrefMapeamento.Xrefs(doc.Database).Count == 0)
            return new Dictionary<string, string?>();
        Dictionary<string, string?>? mapa = null;
        bool semUso = false;
        Abrir(arquivo, (src, _) =>
            mapa = Civil3D2026Plugin.Modules.Utilitarios.XrefMapeamento.Escolher(src, doc.Database, Path.GetFileName(arquivo), true, ref semUso));
        return mapa;
    }

    /// <summary>VP Freeze e VP overrides de uma layer numa viewport (null = propriedade sem override).</summary>
    private sealed record VpLayer(bool Congelada, Autodesk.AutoCAD.Colors.Color? Cor, string? Linetype,
        LineWeight? Peso, string? PlotStyle, Autodesk.AutoCAD.Colors.Transparency? Transparencia);

    public static OpResult Importar(Document doc, string arquivo, ViewportExterna origem, IReadOnlyList<ObjectId> destinos,
        Dictionary<string, string?>? mapaXrefs = null)
    {
        if (destinos.Count == 0)
            throw new InvalidOperationException("Escolha as viewports que recebem o layer state.");

        string tmp = "C3D_TMP_IMPORT_" + origem.Handle.ToString("X");
        Database db = doc.Database;
        var avisos = new List<string>();
        string? original = null;

        // Xrefs com outro nome na origem (ou "nao mexer"): tratados layer a layer depois do layer state.
        mapaXrefs ??= new Dictionary<string, string?>();
        var trocados = mapaXrefs.Where(kv => kv.Value is not null && !string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(kv => kv.Key, kv => kv.Value!, StringComparer.OrdinalIgnoreCase);
        var intocados = new HashSet<string>(mapaXrefs.Where(kv => kv.Value is null).Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, VpLayer> estadoOrigem = new(StringComparer.OrdinalIgnoreCase);

        using (doc.LockDocument())
        {
            LayerStateManager destino = db.LayerStateManager;
            try
            {
                Abrir(arquivo, (src, srcDoc) =>
                {
                    using DocumentLock? trava = srcDoc?.LockDocument();
                    if (!src.TryGetObjectId(new Handle(origem.Handle), out ObjectId vpId) || vpId.IsErased)
                        throw new InvalidOperationException("A viewport nao existe mais no arquivo de origem.");

                    using (Transaction trSrc = src.TransactionManager.StartOpenCloseTransaction())
                    {
                        original = LayoutOps.NomeRegistrado(trSrc, vpId);
                        trSrc.Commit();
                    }
                    if (trocados.Count > 0)
                    {
                        var prefixosOrigem = new HashSet<string>(trocados.Values, StringComparer.OrdinalIgnoreCase);
                        estadoOrigem = LerVp(src, vpId, nome => prefixosOrigem.Contains(Prefixo(nome)));
                    }
                    LayerStateManager lsm = src.LayerStateManager;
                    if (lsm.HasLayerState(tmp))
                        lsm.DeleteLayerState(tmp);
                    lsm.SaveLayerState(tmp, LayerStateMasks.CurrentViewport | LayerStateMasks.Color | LayerStateMasks.LineType |
                                            LayerStateMasks.LineWeight | LayerStateMasks.PlotStyle | LayerStateMasks.Transparency, vpId);
                    try
                    {
                        if (destino.HasLayerState(tmp))
                            destino.DeleteLayerState(tmp);
                        Trazer(destino, lsm, tmp, src);
                    }
                    finally
                    {
                        lsm.DeleteLayerState(tmp);
                    }
                });

                // Viewports daqui antes do layer state, para devolver os xrefs marcados "nao copiar".
                var antes = new Dictionary<ObjectId, Dictionary<string, VpLayer>>();
                if (intocados.Count > 0)
                    foreach (ObjectId vp in destinos)
                        antes[vp] = LerVp(db, vp, nome => intocados.Contains(Prefixo(nome)));

                LayoutSheetSeries.Camadas(db, tmp, ObjectId.Null, destinos, "importada", avisos,
                    LayoutOps.TextoHerdado(original, $"{Path.GetFileName(arquivo)} {origem.Rotulo.Split("   ")[0]}"));

                foreach (KeyValuePair<ObjectId, Dictionary<string, VpLayer>> kv in antes)
                    EscreverVp(db, kv.Key, kv.Value.ToDictionary(x => x.Key, x => (VpLayer?)x.Value, StringComparer.OrdinalIgnoreCase),
                        nome => intocados.Contains(Prefixo(nome)), avisos);

                if (trocados.Count > 0)
                {
                    // Layer daqui "AQUI|X" recebe o estado de "ORIGEM|X" (ou "X", se a origem sao as layers proprias).
                    var mapeado = new Dictionary<string, VpLayer?>(StringComparer.OrdinalIgnoreCase);
                    foreach (string nome in Civil3D2026Plugin.Modules.Utilitarios.XrefMapeamento.NomesLayers(db))
                    {
                        int bar = nome.IndexOf('|');
                        if (bar < 0 || !trocados.TryGetValue(nome.Substring(0, bar), out string? p))
                            continue;
                        string resto = nome.Substring(bar + 1);
                        if (estadoOrigem.TryGetValue(p.Length == 0 ? resto : p + "|" + resto, out VpLayer? e))
                            mapeado[nome] = e;
                    }
                    foreach (ObjectId vp in destinos)
                        EscreverVp(db, vp, mapeado, _ => true, avisos, trocados);
                }
            }
            finally
            {
                try
                {
                    if (destino.HasLayerState(tmp))
                        destino.DeleteLayerState(tmp);
                }
                catch (System.Exception)
                {
                }
            }
        }

        foreach (string a in avisos)
            PluginLog.Aviso(Mod, "Importar layer state: " + a);
        return new OpResult(destinos.Count - avisos.Count, avisos.Count,
            $"VP overrides de {Path.GetFileName(arquivo)} ({origem.Rotulo.Split("   ")[0]}) aplicados em {destinos.Count} viewport(s)" +
            (trocados.Count > 0 ? $"; xrefs: {string.Join(", ", trocados.Select(kv => kv.Value.Length == 0 ? $"{kv.Key} <- layers proprias" : $"{kv.Key} <- {kv.Value}"))}" : "") +
            (avisos.Count > 0 ? $"; {avisos.Count} aviso(s) no log (Ctrl+Shift+L)." : "."));
    }

    private static string Prefixo(string nomeLayer)
    {
        int bar = nomeLayer.IndexOf('|');
        return bar < 0 ? "" : nomeLayer.Substring(0, bar);
    }

    /// <summary>VP Freeze e VP overrides das layers aceitas pelo filtro, numa viewport.</summary>
    private static Dictionary<string, VpLayer> LerVp(Database db, ObjectId vpId, Func<string, bool> filtro)
    {
        var result = new Dictionary<string, VpLayer>(StringComparer.OrdinalIgnoreCase);
        using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(vpId, OpenMode.ForRead) is not Viewport vp)
            return result;
        var congeladas = new HashSet<ObjectId>(vp.GetFrozenLayers().Cast<ObjectId>());
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId id in lt)
        {
            var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
            if (!filtro(ltr.Name))
                continue;
            Autodesk.AutoCAD.Colors.Color? cor = null;
            string? linetype = null, plot = null;
            LineWeight? peso = null;
            Autodesk.AutoCAD.Colors.Transparency? transp = null;
            if (ltr.HasViewportOverrides(vpId))
            {
                LayerViewportProperties o = ltr.GetViewportOverrides(vpId);
                if (o.IsColorOverridden)
                    cor = o.Color;
                if (o.IsLinetypeOverridden && tr.GetObject(o.LinetypeObjectId, OpenMode.ForRead) is LinetypeTableRecord lttr)
                    linetype = lttr.Name;
                if (o.IsLineWeightOverridden)
                    peso = o.LineWeight;
                if (o.IsPlotStyleOverridden)
                    plot = o.PlotStyleName;
                if (o.IsTransparencyOverridden)
                    transp = o.Transparency;
            }
            result[ltr.Name] = new VpLayer(congeladas.Contains(id), cor, linetype, peso, plot, transp);
        }
        tr.Commit();
        return result;
    }

    /// <summary>
    /// Grava VP Freeze e VP overrides nas layers da viewport. Layer aceita pelo filtro e sem estado
    /// (null) fica descongelada e sem override; layer fora do mapa nao muda. trocados: xref daqui ->
    /// prefixo da origem, para achar o linetype com o prefixo daqui.
    /// </summary>
    private static void EscreverVp(Database db, ObjectId vpId, Dictionary<string, VpLayer?> estados,
        Func<string, bool> filtro, List<string> avisos, Dictionary<string, string>? trocados = null)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(vpId, OpenMode.ForWrite) is not Viewport vp)
            return;
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
        var congelar = new ObjectIdCollection();
        var descongelar = new ObjectIdCollection();
        foreach (ObjectId id in lt)
        {
            var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
            if (!estados.TryGetValue(ltr.Name, out VpLayer? e) || !filtro(ltr.Name))
                continue;
            bool congelada = vp.IsLayerFrozenInViewport(id);
            if (e?.Congelada == true && !congelada)
                congelar.Add(id);
            else if (e?.Congelada != true && congelada)
                descongelar.Add(id);

            try
            {
                bool temAgora = ltr.HasViewportOverrides(vpId);
                bool quer = e is not null && (e.Cor is not null || e.Linetype is not null || e.Peso is not null ||
                                              e.PlotStyle is not null || e.Transparencia is not null);
                if (!temAgora && !quer)
                    continue;
                ltr.UpgradeOpen();
                LayerViewportProperties o = ltr.GetViewportOverrides(vpId);
                if (!quer)
                {
                    o.RemoveOverrides();
                    continue;
                }
                if (e!.Cor is not null)
                    o.Color = e.Cor;
                else
                    o.IsColorOverridden = false;
                ObjectId ltId = LinetypeAqui(e.Linetype, ltr.Name, trocados, ltt);
                if (!ltId.IsNull)
                    o.LinetypeObjectId = ltId;
                else
                    o.IsLinetypeOverridden = false;
                if (e.Peso is LineWeight peso)
                    o.LineWeight = peso;
                else
                    o.IsLineWeightOverridden = false;
                if (e.Transparencia is Autodesk.AutoCAD.Colors.Transparency transp)
                    o.Transparency = transp;
                else
                    o.IsTransparencyOverridden = false;
                if (!string.IsNullOrEmpty(e.PlotStyle) && db.PlotStyleMode == false)
                {
                    try
                    {
                        o.PlotStyleName = e.PlotStyle;
                    }
                    catch (System.Exception)
                    {
                        avisos.Add($"{ltr.Name}: plot style {e.PlotStyle} nao existe aqui");
                    }
                }
                else
                {
                    o.IsPlotStyleOverridden = false;
                }
            }
            catch (System.Exception ex)
            {
                avisos.Add($"{ltr.Name}: {ex.Message}");
            }
        }
        try
        {
            if (congelar.Count > 0)
                vp.FreezeLayersInViewport(congelar.GetEnumerator());
            if (descongelar.Count > 0)
                vp.ThawLayersInViewport(descongelar.GetEnumerator());
        }
        catch (System.Exception ex)
        {
            avisos.Add($"VP Freeze: {ex.Message}");
        }
        tr.Commit();
    }

    /// <summary>Linetype da origem com o prefixo do xref trocado pelo da layer daqui; Null se nao existe aqui.</summary>
    private static ObjectId LinetypeAqui(string? linetype, string layerAqui, Dictionary<string, string>? trocados, LinetypeTable ltt)
    {
        if (string.IsNullOrEmpty(linetype))
            return ObjectId.Null;
        var candidatos = new List<string>();
        string prefixoAqui = Prefixo(layerAqui);
        int bar = linetype.IndexOf('|');
        if (trocados is not null && prefixoAqui.Length > 0 && trocados.TryGetValue(prefixoAqui, out string? p))
        {
            if (bar >= 0 && string.Equals(linetype.Substring(0, bar), p, StringComparison.OrdinalIgnoreCase))
                candidatos.Add(prefixoAqui + linetype.Substring(bar));
            else if (bar < 0 && p.Length == 0)
                candidatos.Add(prefixoAqui + "|" + linetype);
        }
        candidatos.Add(linetype);
        string? achado = candidatos.FirstOrDefault(ltt.Has);
        return achado is null ? ObjectId.Null : ltt[achado];
    }

    /// <summary>Traz o layer state da origem; se o import direto falhar, passa por um arquivo .las temporario.</summary>
    private static void Trazer(LayerStateManager destino, LayerStateManager origem, string nome, Database src)
    {
        try
        {
            destino.ImportLayerStateFromDb(nome, src);
            if (destino.HasLayerState(nome))
                return;
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag(Mod, $"ImportLayerStateFromDb falhou ({ex.Message}); usando arquivo .las");
        }

        string las = Path.Combine(Path.GetTempPath(), nome + ".las");
        try
        {
            origem.ExportLayerState(nome, las);
            destino.ImportLayerState(las);
        }
        finally
        {
            try
            {
                File.Delete(las);
            }
            catch (System.Exception)
            {
            }
        }
        if (!destino.HasLayerState(nome))
            throw new InvalidOperationException("O layer state da viewport nao pode ser trazido do outro desenho.");
    }

    /// <summary>
    /// Database do arquivo: a do documento, se ele estiver aberto no editor (le o que esta na tela),
    /// senao uma copia lida do disco, descartada no fim.
    /// </summary>
    private static void Abrir(string arquivo, Action<Database, Document?> acao)
    {
        foreach (Document d in AcApp.DocumentManager)
        {
            if (string.Equals(Path.GetFullPath(d.Name), Path.GetFullPath(arquivo), StringComparison.OrdinalIgnoreCase))
            {
                acao(d.Database, d);
                return;
            }
        }
        using var db = new Database(false, true);
        db.ReadDwgFile(arquivo, FileOpenMode.OpenForReadAndAllShare, true, null);
        db.CloseInput(true);
        acao(db, null);
    }
}
