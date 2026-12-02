using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// MFREBAIXOSEMALVO (2.144.0, pedido do Heyvid em 02/12/2026): o meio-fio passa a ignorar o alvo de elevacao do topo
/// (TOPO_ELEV, "Topo do meio-fio" do MFSARJETA) nas regioes do corredor da inicial ate a final, e fica com a altura
/// definida na subassembly (AMF_LIVRE). Faz isso tirando o objeto do Target Mapping desse parametro, so nas pecas de
/// meio-fio do lado escolhido. O mapeamento antigo fica guardado no desenho (dicionario C3D_MFREBAIXO_ALVOTOPO):
/// a opcao Restaurar devolve os alvos nas regioes escolhidas. Lista e confirmacao; U desfaz.
/// </summary>
public sealed partial class MFRebaixoCommands
{
    private const string TopTargetLogicalName = "TOPO_ELEV";
    private const string TopTargetDisplayName = "Topo do meio-fio";
    private const string TopTargetDictName = "C3D_MFREBAIXO_ALVOTOPO";

    private sealed record TopTargetHit(
        int RegionIndex,
        string RegionName,
        double RegionStart,
        double RegionEnd,
        string Group,
        string Subassembly,
        string Logical,
        string Display,
        string SideLabel,
        List<AcadDb.ObjectId> Ids,
        int Option);

    [CommandMethod(C3DCommands.Corridor.MfRebaixoSemAlvo, CommandFlags.Modal)]
    public void SemAlvoTopo()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        try
        {
            bool restore = false;
            AcadDb.ObjectId corridorId;
            while (true)
            {
                var peo = new PromptEntityOptions(restore
                    ? "\nRESTAURAR o alvo do topo do meio-fio. Selecione o corredor [Ignorar]: "
                    : "\nIgnorar o alvo do topo do meio-fio. Selecione o corredor [Restaurar]: ", restore ? "Ignorar" : "Restaurar");
                peo.SetRejectMessage("\nSelecione um corredor do Civil 3D.");
                peo.AddAllowedClass(typeof(CivilDb.Corridor), exactMatch: true);
                PromptEntityResult per = ed.GetEntity(peo);
                if (per.Status == PromptStatus.Keyword)
                {
                    restore = per.StringResult == "Restaurar";
                    continue;
                }
                if (per.Status != PromptStatus.OK)
                    return;
                corridorId = per.ObjectId;
                break;
            }

            PromptPointResult p1 = ed.GetPoint(new PromptPointOptions("\nClique dentro da regiao INICIAL, do lado do meio-fio: "));
            if (p1.Status != PromptStatus.OK)
                return;
            var o2 = new PromptPointOptions("\nClique dentro da regiao FINAL <so a inicial>: ") { AllowNone = true, UseBasePoint = true, BasePoint = p1.Value };
            PromptPointResult p2 = ed.GetPoint(o2);
            if (p2.Status == PromptStatus.Cancel)
                return;
            Point3d a = p1.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            Point3d b = p2.Status == PromptStatus.OK ? p2.Value.TransformBy(ed.CurrentUserCoordinateSystem) : a;

            string baselineKey, baselineName;
            int i1, i2;
            double offset1;
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                var corridor = (CivilDb.Corridor)tr.GetObject(corridorId, AcadDb.OpenMode.ForRead);
                var h1 = FindBestBaselineAndRegion(tr, corridor, a, 0.0)
                    ?? throw new InvalidOperationException("O 1o clique nao caiu em nenhuma regiao do corredor.");
                var h2 = FindBestBaselineAndRegion(tr, corridor, b, 0.0)
                    ?? throw new InvalidOperationException("O 2o clique nao caiu em nenhuma regiao do corredor.");
                baselineKey = GetBaselineKey(h1.Baseline);
                baselineName = h1.Baseline.Name;
                if (GetBaselineKey(h2.Baseline) != baselineKey)
                    throw new InvalidOperationException($"Os dois cliques precisam estar na mesma baseline ('{h1.Baseline.Name}' e '{h2.Baseline.Name}').");
                i1 = RegionIndexOf(h1.Baseline, h1.Region);
                i2 = RegionIndexOf(h2.Baseline, h2.Region);
                offset1 = h1.Offset;
                tr.Commit();
            }
            if (i1 > i2)
                (i1, i2) = (i2, i1);

            string defSide = Math.Abs(offset1) <= AutoSideOffsetTolerance ? "Ambos" : offset1 > 0 ? "Direita" : "Esquerda";
            var os = new PromptKeywordOptions($"\nLado do meio-fio [Esquerda/Direita/Ambos] <{defSide}>: ", "Esquerda Direita Ambos") { AllowNone = true };
            os.Keywords.Default = defSide;
            PromptResult rs = ed.GetKeywords(os);
            if (rs.Status == PromptStatus.Cancel)
                return;
            string side = rs.Status == PromptStatus.OK ? rs.StringResult : defSide;

            Dictionary<string, List<AcadDb.ObjectId>> saved = restore ? ReadSavedTopTargets(db, corridorId, baselineKey) : new();
            List<TopTargetHit> hits = CollectTopTargets(db, corridorId, baselineKey, i1, i2, side, out List<string> regionNames, out List<string> notes);
            foreach (string n in notes)
                ed.WriteMessage("\n  " + n);

            List<TopTargetHit> todo = restore
                ? hits.Where(h => h.Ids.Count == 0 && saved.ContainsKey(SavedKey(corridorId, baselineKey, h))).ToList()
                : hits.Where(h => h.Ids.Count > 0).ToList();
            string trecho = regionNames.Count == 1 ? $"regiao {regionNames[0]}" : $"regioes {regionNames[0]} a {regionNames[^1]} ({regionNames.Count})";
            if (todo.Count == 0)
            {
                string why = hits.Count == 0
                    ? "nenhuma peca de meio-fio com o alvo 'Topo do meio-fio' (TOPO_ELEV) nesse lado."
                    : restore ? "nada guardado para restaurar (o alvo ja esta mapeado ou foi tirado fora deste comando)."
                              : "o alvo do topo ja esta vazio (o meio-fio ja usa a altura da subassembly).";
                ed.WriteMessage($"\n{baselineName}, {trecho}, lado {side}: {why} Nada mudou.\n");
                return;
            }

            AcadDb.ObjectId[] objs = todo.SelectMany(h => restore ? saved[SavedKey(corridorId, baselineKey, h)] : h.Ids).Distinct().ToArray();
            Dictionary<AcadDb.ObjectId, string> names = TargetNames(db, objs);
            ed.WriteMessage(restore
                ? $"\nRestaurar o alvo do topo do meio-fio em {baselineName}, {trecho}, lado {side}:"
                : $"\nIgnorar o alvo do topo do meio-fio em {baselineName}, {trecho}, lado {side}:");
            foreach (TopTargetHit h in todo.Take(60))
            {
                IEnumerable<AcadDb.ObjectId> ids = restore ? saved[SavedKey(corridorId, baselineKey, h)] : h.Ids;
                ed.WriteMessage($"\n  {h.RegionName} ({RebaixoInfo.Num(h.RegionStart)}-{RebaixoInfo.Num(h.RegionEnd)}) | {h.Subassembly} ({h.SideLabel}) | alvo: {string.Join(", ", ids.Select(id => names.TryGetValue(id, out string? s) ? s : "?"))}");
            }
            if (todo.Count > 60)
                ed.WriteMessage($"\n  ... e mais {todo.Count - 60}");
            ed.WriteMessage(restore
                ? "\nO meio-fio volta a seguir o alvo. U desfaz."
                : "\nO meio-fio passa a ter a altura da subassembly (AMF_LIVRE). Os outros alvos (flowline, calcada) nao mudam. O mapeamento fica guardado no desenho: Restaurar devolve. U desfaz.");
            string verb = restore ? "Restaurar" : "Ignorar";
            var ok = new PromptKeywordOptions($"\n{verb}? [{verb}/Cancelar] <Cancelar>: ", $"{verb} Cancelar") { AllowNone = true };
            ok.Keywords.Default = "Cancelar";
            PromptResult ro = ed.GetKeywords(ok);
            if (ro.Status != PromptStatus.OK || ro.StringResult != verb)
            {
                ed.WriteMessage("\nCancelado. Nada mudou.\n");
                return;
            }

            bool rebuild = !DeferRebuild;
            (int changed, List<string> fails) = ApplyTopTargets(db, corridorId, baselineKey, todo, restore, saved, rebuild);
            foreach (string f in fails)
                ed.WriteMessage("\n  " + f);
            string fim = (restore ? $"Alvo do topo restaurado em {changed} peca(s)" : $"Alvo do topo ignorado em {changed} peca(s)") +
                         $" ({baselineName}, {trecho}, lado {side})." +
                         (changed > 0 ? rebuild ? " Corredor reconstruido." : " Rebuild manual: reconstrua o corredor para ver o resultado." : "") + " U desfaz.";
            ed.WriteMessage("\n" + fim + "\n");
            PluginLog.Info("MFREBAIXO", "MFREBAIXOSEMALVO: " + fim + (fails.Count > 0 ? " Falhas: " + string.Join(" | ", fails) : ""));
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro("MFREBAIXO", "MFREBAIXOSEMALVO falhou: " + ex.Message, ex);
            ed.WriteMessage("\nErro: " + ex.Message + "\n");
        }
    }

    private static int RegionIndexOf(CivilDb.Baseline baseline, CivilDb.BaselineRegion region)
    {
        for (int i = 0; i < baseline.BaselineRegions.Count; i++)
        {
            CivilDb.BaselineRegion r = baseline.BaselineRegions[i];
            if (r.Name == region.Name && Math.Abs(r.StartStation - region.StartStation) < 1e-4)
                return i;
        }
        throw new InvalidOperationException($"Regiao '{region.Name}' nao encontrada na baseline '{baseline.Name}'.");
    }

    private static CivilDb.Baseline FindBaselineByKey(CivilDb.Corridor corridor, string key)
    {
        foreach (CivilDb.Baseline bl in corridor.Baselines)
            if (GetBaselineKey(bl) == key)
                return bl;
        throw new InvalidOperationException("A baseline escolhida nao existe mais no corredor.");
    }

    private static bool IsTopTarget(CivilDb.SubassemblyTargetInfo t)
    {
        if (t.TargetType != CivilDb.SubassemblyLogicalNameType.Elevation)
            return false;
        return string.Equals(t.LogicalName, TopTargetLogicalName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(t.DisplayName, TopTargetLogicalName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals((t.DisplayName ?? "").Trim(), TopTargetDisplayName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lados (Esquerda/Direita) das pecas de meio-fio da Assembly da regiao, por grupo + nome da instancia.</summary>
    private static Dictionary<(string Group, string Name), HashSet<string>> MfSides(AcadDb.Transaction tr, CivilDb.BaselineRegion region)
    {
        var map = new Dictionary<(string, string), HashSet<string>>();
        if (tr.GetObject(region.AssemblyId, AcadDb.OpenMode.ForRead) is not CivilDb.Assembly assembly)
            return map;
        foreach (CivilDb.AssemblyGroup group in assembly.Groups)
        {
            foreach (AcadDb.ObjectId id in group.GetSubassemblyIds())
            {
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not CivilDb.Subassembly sa || !IsMfSubassembly(sa))
                    continue;
                var key = (group.Name ?? "", sa.Name ?? "");
                if (!map.TryGetValue(key, out HashSet<string>? sides))
                    map[key] = sides = new HashSet<string>();
                if (IsSubassemblyOnSide(sa, CivilDb.SubassemblySideType.Left))
                    sides.Add("Esquerda");
                else if (IsSubassemblyOnSide(sa, CivilDb.SubassemblySideType.Right))
                    sides.Add("Direita");
                else
                    sides.Add("sem lado");
            }
        }
        return map;
    }

    private static HashSet<string>? SidesOf(Dictionary<(string Group, string Name), HashSet<string>> map, CivilDb.SubassemblyTargetInfo t)
    {
        if (map.TryGetValue((t.AssemblyGroupName ?? "", t.SubassemblyName ?? ""), out HashSet<string>? s))
            return s;
        // Sem o grupo (nome de grupo diferente na API): pelo nome da instancia.
        var any = map.Where(kv => kv.Key.Name == (t.SubassemblyName ?? "")).SelectMany(kv => kv.Value).ToHashSet();
        return any.Count > 0 ? any : null;
    }

    private static List<TopTargetHit> CollectTopTargets(AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey, int i1, int i2, string side,
        out List<string> regionNames, out List<string> notes)
    {
        var hits = new List<TopTargetHit>();
        regionNames = new List<string>();
        notes = new List<string>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var corridor = (CivilDb.Corridor)tr.GetObject(corridorId, AcadDb.OpenMode.ForRead);
        CivilDb.Baseline baseline = FindBaselineByKey(corridor, baselineKey);
        for (int i = i1; i <= i2; i++)
        {
            CivilDb.BaselineRegion region = baseline.BaselineRegions[i];
            regionNames.Add(region.Name);
            var sides = MfSides(tr, region);
            if (sides.Count == 0)
            {
                notes.Add($"{region.Name}: a assembly nao tem peca de meio-fio (MFSARJETA).");
                continue;
            }
            int before = hits.Count;
            var otherElev = new List<string>();
            foreach (CivilDb.SubassemblyTargetInfo t in region.GetTargets())
            {
                HashSet<string>? s = SidesOf(sides, t);
                if (s is null)
                    continue;
                if (side != "Ambos" && !s.Contains(side))
                    continue;
                if (!IsTopTarget(t))
                {
                    if (t.TargetType == CivilDb.SubassemblyLogicalNameType.Elevation)
                        otherElev.Add($"{t.SubassemblyName}: {t.DisplayName} ({t.LogicalName})");
                    continue;
                }
                var ids = new List<AcadDb.ObjectId>();
                foreach (AcadDb.ObjectId id in t.TargetIds)
                    ids.Add(id);
                int option = 0;
                try
                {
                    if (ids.Count >= 2)
                        option = Convert.ToInt32(t.TargetToOption);
                }
                catch
                {
                }
                hits.Add(new TopTargetHit(i, region.Name, region.StartStation, region.EndStation, t.AssemblyGroupName ?? "", t.SubassemblyName ?? "",
                    t.LogicalName ?? "", t.DisplayName ?? "", string.Join("/", s), ids, option));
            }
            if (hits.Count == before)
                notes.Add($"{region.Name}: meio-fio do lado {side} sem o alvo 'Topo do meio-fio' (TOPO_ELEV)." +
                          (otherElev.Count > 0 ? " Alvos de elevacao da peca: " + string.Join("; ", otherElev) : ""));
        }
        tr.Commit();
        return hits;
    }

    private static (int Changed, List<string> Fails) ApplyTopTargets(AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey,
        List<TopTargetHit> todo, bool restore, Dictionary<string, List<AcadDb.ObjectId>> saved, bool rebuild)
    {
        int changed = 0;
        var fails = new List<string>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var corridor = (CivilDb.Corridor)tr.GetObject(corridorId, AcadDb.OpenMode.ForWrite);
        CivilDb.Baseline baseline = FindBaselineByKey(corridor, baselineKey);
        foreach (IGrouping<int, TopTargetHit> g in todo.GroupBy(h => h.RegionIndex))
        {
            CivilDb.BaselineRegion region = baseline.BaselineRegions[g.Key];
            CivilDb.SubassemblyTargetInfoCollection targets = region.GetTargets();
            var done = new List<TopTargetHit>();
            foreach (TopTargetHit h in g)
            {
                CivilDb.SubassemblyTargetInfo? t = null;
                foreach (CivilDb.SubassemblyTargetInfo x in targets)
                {
                    if ((x.SubassemblyName ?? "") == h.Subassembly && (x.AssemblyGroupName ?? "") == h.Group && (x.LogicalName ?? "") == h.Logical && IsTopTarget(x))
                    {
                        t = x;
                        break;
                    }
                }
                if (t is null)
                {
                    fails.Add($"{h.RegionName} | {h.Subassembly}: alvo nao encontrado de novo.");
                    continue;
                }
                var ids = new AcadDb.ObjectIdCollection();
                if (restore)
                {
                    foreach (AcadDb.ObjectId id in saved[SavedKey(corridorId, baselineKey, h)])
                    {
                        if (id.IsNull || id.IsErased)
                            fails.Add($"{h.RegionName} | {h.Subassembly}: um dos objetos-alvo foi apagado e nao volta.");
                        else
                            ids.Add(id);
                    }
                    if (ids.Count == 0)
                        continue;
                }
                t.TargetIds = ids;
                if (restore && ids.Count >= 2 && SavedOption(db, tr, corridorId, baselineKey, h) is int opt)
                {
                    try
                    {
                        // Tipo do enum lido por reflexao (o nome muda entre versoes da API).
                        System.Reflection.PropertyInfo? prop = t.GetType().GetProperty("TargetToOption");
                        if (prop is not null && prop.PropertyType.IsEnum)
                            prop.SetValue(t, Enum.ToObject(prop.PropertyType, opt));
                    }
                    catch
                    {
                    }
                }
                done.Add(h);
            }
            if (done.Count == 0)
                continue;
            region.SetTargets(targets);

            // Confere o que o Civil gravou.
            CivilDb.SubassemblyTargetInfoCollection after = region.GetTargets();
            foreach (TopTargetHit h in done)
            {
                int count = -1;
                foreach (CivilDb.SubassemblyTargetInfo x in after)
                    if ((x.SubassemblyName ?? "") == h.Subassembly && (x.AssemblyGroupName ?? "") == h.Group && (x.LogicalName ?? "") == h.Logical && IsTopTarget(x))
                        count = x.TargetIds.Count;
                bool ok = restore ? count > 0 : count == 0;
                if (!ok)
                {
                    fails.Add($"{h.RegionName} | {h.Subassembly}: o Civil nao aceitou a mudanca (alvos agora: {count}).");
                    continue;
                }
                changed++;
                if (restore)
                    DeleteSavedTopTarget(tr, db, SavedKey(corridorId, baselineKey, h));
                else
                    SaveTopTarget(tr, db, corridorId, baselineKey, h);
            }
        }
        if (changed > 0 && rebuild)
            corridor.Rebuild();
        tr.Commit();
        return (changed, fails);
    }

    // ------------------------------------------------------------------
    // Mapeamento guardado no desenho (para Restaurar). Entra no U e no salvar.
    // ------------------------------------------------------------------

    private static string SavedKey(AcadDb.ObjectId corridorId, string baselineKey, TopTargetHit h)
    {
        string raw = $"{corridorId.Handle}|{baselineKey}|{h.RegionName}|{RebaixoInfo.Num(h.RegionStart)}|{h.Group}|{h.Subassembly}|{h.Logical}";
        byte[] hash = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(raw));
        return "T" + Convert.ToHexString(hash);
    }

    private static void SaveTopTarget(AcadDb.Transaction tr, AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey, TopTargetHit h)
    {
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        AcadDb.DBDictionary dict;
        if (nod.Contains(TopTargetDictName))
        {
            dict = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(TopTargetDictName), AcadDb.OpenMode.ForWrite);
        }
        else
        {
            nod.UpgradeOpen();
            dict = new AcadDb.DBDictionary();
            nod.SetAt(TopTargetDictName, dict);
            tr.AddNewlyCreatedDBObject(dict, true);
        }
        var values = new List<AcadDb.TypedValue>
        {
            new((int)AcadDb.DxfCode.Text, $"{baselineKey}|{h.RegionName}|{h.Subassembly}|{h.Logical}"),
            new((int)AcadDb.DxfCode.Int32, h.Option)
        };
        foreach (AcadDb.ObjectId id in h.Ids)
            values.Add(new AcadDb.TypedValue((int)AcadDb.DxfCode.SoftPointerId, id));
        string key = SavedKey(corridorId, baselineKey, h);
        if (dict.Contains(key))
        {
            var old = (AcadDb.Xrecord)tr.GetObject(dict.GetAt(key), AcadDb.OpenMode.ForWrite);
            old.Data = new AcadDb.ResultBuffer(values.ToArray());
            return;
        }
        var xr = new AcadDb.Xrecord { Data = new AcadDb.ResultBuffer(values.ToArray()) };
        dict.SetAt(key, xr);
        tr.AddNewlyCreatedDBObject(xr, true);
    }

    private static void DeleteSavedTopTarget(AcadDb.Transaction tr, AcadDb.Database db, string key)
    {
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        if (!nod.Contains(TopTargetDictName))
            return;
        var dict = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(TopTargetDictName), AcadDb.OpenMode.ForRead);
        if (dict.Contains(key))
            tr.GetObject(dict.GetAt(key), AcadDb.OpenMode.ForWrite).Erase();
    }

    private static int? SavedOption(AcadDb.Database db, AcadDb.Transaction tr, AcadDb.ObjectId corridorId, string baselineKey, TopTargetHit h)
    {
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        if (!nod.Contains(TopTargetDictName))
            return null;
        var dict = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(TopTargetDictName), AcadDb.OpenMode.ForRead);
        string key = SavedKey(corridorId, baselineKey, h);
        if (!dict.Contains(key) || tr.GetObject(dict.GetAt(key), AcadDb.OpenMode.ForRead) is not AcadDb.Xrecord xr || xr.Data is null)
            return null;
        foreach (AcadDb.TypedValue v in xr.Data)
            if (v.TypeCode == (int)AcadDb.DxfCode.Int32 && v.Value is int i)
                return i;
        return null;
    }

    /// <summary>Alvos guardados de um corredor/baseline: chave -> objetos.</summary>
    private static Dictionary<string, List<AcadDb.ObjectId>> ReadSavedTopTargets(AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey)
    {
        var result = new Dictionary<string, List<AcadDb.ObjectId>>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        if (nod.Contains(TopTargetDictName))
        {
            var dict = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(TopTargetDictName), AcadDb.OpenMode.ForRead);
            foreach (AcadDb.DBDictionaryEntry e in dict)
            {
                if (tr.GetObject(e.Value, AcadDb.OpenMode.ForRead) is not AcadDb.Xrecord xr || xr.Data is null)
                    continue;
                var ids = new List<AcadDb.ObjectId>();
                foreach (AcadDb.TypedValue v in xr.Data)
                    if (v.TypeCode == (int)AcadDb.DxfCode.SoftPointerId && v.Value is AcadDb.ObjectId id)
                        ids.Add(id);
                result[e.Key] = ids;
            }
        }
        tr.Commit();
        return result;
    }

    private static Dictionary<AcadDb.ObjectId, string> TargetNames(AcadDb.Database db, IEnumerable<AcadDb.ObjectId> ids)
    {
        var names = new Dictionary<AcadDb.ObjectId, string>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        foreach (AcadDb.ObjectId id in ids)
        {
            if (id.IsNull || id.IsErased)
            {
                names[id] = "(apagado)";
                continue;
            }
            try
            {
                AcadDb.DBObject o = tr.GetObject(id, AcadDb.OpenMode.ForRead);
                string? n = o.GetType().GetProperty("Name")?.GetValue(o) as string;
                names[id] = string.IsNullOrWhiteSpace(n) ? $"{o.GetType().Name} {id.Handle}" : n!;
            }
            catch
            {
                names[id] = id.Handle.ToString();
            }
        }
        tr.Commit();
        return names;
    }
}
