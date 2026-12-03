using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Civil3D2026Plugin.Infrastructure;
using System.Windows.Forms;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.CorridorTools.CorridorSplit;

/// <summary>
/// CORRSPLIT: copia/move regioes entre dois corredores do mesmo DWG.
/// As alteracoes so sao confirmadas apos recriacao, verificacao e rebuild.
/// </summary>
public sealed class CorridorSplitCommands
{
    [CommandMethod(C3DCommands.Corridor.Split, CommandFlags.Modal)]
    public void Split()
    {
        var doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return;
        var ed = doc.Editor;

        var prompt = new PromptEntityOptions("\nSelecione o Corridor de origem: ");
        prompt.SetRejectMessage("\nSelecione um objeto Corridor do Civil 3D.");
        prompt.AddAllowedClass(typeof(CivilDb.Corridor), true);
        var result = ed.GetEntity(prompt);
        if (result.Status != PromptStatus.OK) return;

        try
        {
            var choices = new List<RegionChoice>();
            string originalName;
            int surfaces;
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var source = (CivilDb.Corridor)tr.GetObject(result.ObjectId, AcadDb.OpenMode.ForRead);
                originalName = source.Name;
                surfaces = source.CorridorSurfaces.Count;
                for (int b = 0; b < source.Baselines.Count; b++)
                {
                    var baseline = source.Baselines[b];
                    for (int r = 0; r < baseline.BaselineRegions.Count; r++)
                    {
                        var reg = baseline.BaselineRegions[r];
                        var targets = reg.GetTargets();
                        var (paramOverrides, geometryOverrides) = CorridorSplitOverrides.Count(reg);
                        int assigned = 0;
                        foreach (CivilDb.SubassemblyTargetInfo t in targets)
                            if (t.TargetIds.Count > 0) assigned++;

                        choices.Add(new RegionChoice(b, r, FormatChoice(baseline, reg))
                        {
                            BaselineName = baseline.Name,
                            RegionName = reg.Name,
                            Horizontal = baseline.IsFeatureLineBased()
                                ? ReadName(tr, baseline.FeatureLineId)
                                : ReadName(tr, baseline.AlignmentId),
                            Vertical = baseline.IsFeatureLineBased()
                                ? "(Feature Line)"
                                : ReadName(tr, baseline.ProfileId),
                            Assembly = ReadName(tr, reg.AssemblyId),
                            StartStation = reg.StartStation,
                            EndStation = reg.EndStation,
                            TargetSummary = assigned.ToString(CultureInfo.InvariantCulture) + "/" +
                                targets.Count.ToString(CultureInfo.InvariantCulture),
                            HasMissingTargets = targets.Count > assigned,
                            ParameterOverrides = paramOverrides,
                            GeometryOverrides = geometryOverrides
                        });
                    }
                }
                tr.Commit();
            }

            if (choices.Count == 0)
            {
                ed.WriteMessage("\n[CORRSPLIT] O corredor nao possui regioes.");
                return;
            }

            using var form = new CorridorSplitDialog(originalName, choices, surfaces, doc, result.ObjectId);
            if (AcApp.ShowModalDialog(form) != DialogResult.OK) return;

            CorridorSplitService.SplitResult outcome;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var source = (CivilDb.Corridor)tr.GetObject(result.ObjectId, AcadDb.OpenMode.ForWrite);
                // Impede executar com indices obsoletos se o corredor tiver mudado.
                foreach (var choice in form.Selected)
                {
                    if (choice.BaselineIndex >= source.Baselines.Count ||
                        choice.RegionIndex >= source.Baselines[choice.BaselineIndex].BaselineRegions.Count ||
                        choice.Label != FormatChoice(source.Baselines[choice.BaselineIndex],
                            source.Baselines[choice.BaselineIndex].BaselineRegions[choice.RegionIndex]))
                        throw new InvalidOperationException("O Corridor foi alterado desde a selecao. Execute o comando novamente.");
                }

                outcome = CorridorSplitService.Execute(
                    CivilApplication.ActiveDocument, tr, source, form.TargetName,
                    form.Selected, form.RemoveFromOriginal, form.AllowGeometryLoss);
                tr.Commit();
            }

            ed.WriteMessage("\n[CORRSPLIT v" + C3DVersions.CorridorSplit + "] " + outcome.Regions +
                " regiao(oes) em " + outcome.Baselines + " baseline(s) criadas no corredor '" +
                form.TargetName + "'.");
            if (outcome.OverridesCopied > 0)
                ed.WriteMessage("\nOverrides de parametro copiados: " + outcome.OverridesCopied + ".");
            if (outcome.GeometrySkipped > 0)
                ed.WriteMessage("\nAVISO: " + outcome.GeometrySkipped +
                    " secao(oes) com geometria editada ficaram com a secao calculada.");
            foreach (var warning in outcome.Warnings.Take(10))
                ed.WriteMessage("\n  " + warning);
            if (outcome.Warnings.Count > 10)
                ed.WriteMessage("\n  ... +" + (outcome.Warnings.Count - 10) + " (lista completa no C3DLOG).");
            foreach (var warning in outcome.Warnings)
                PluginLog.Aviso("CORRSPLIT", warning);
            PluginLog.Info("CORRSPLIT", "Corredor '" + form.TargetName + "': " + outcome.Regions +
                " regioes, " + outcome.OverridesCopied + " overrides copiados, " +
                outcome.GeometrySkipped + " geometrias nao copiadas.");
            ed.WriteMessage(form.RemoveFromOriginal
                ? "\nTransferencia concluida. Regioes removidas da origem."
                : "\nCopia concluida. Corredor original mantido.");
            if (surfaces > 0)
                ed.WriteMessage("\nAVISO: Corridor Surfaces da origem NAO foram copiadas para o destino.");
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro("CORRSPLIT", "Operacao cancelada: " + ex.Message, ex);
            ed.WriteMessage("\n[CORRSPLIT v" + C3DVersions.CorridorSplit +
                "] Operacao cancelada, nada foi alterado: " + ex.Message +
                "\nDetalhes no log (C3DLOG).");
        }
    }

    private static string ReadName(AcadDb.Transaction tr, AcadDb.ObjectId id)
    {
        if (id.IsNull) return "(nenhum)";
        try
        {
            var obj = tr.GetObject(id, AcadDb.OpenMode.ForRead);
            if (obj is CivilDb.Alignment alignment) return alignment.Name;
            if (obj is CivilDb.Profile profile) return profile.Name;
            if (obj is CivilDb.FeatureLine line) return line.Name;
            if (obj is CivilDb.Assembly assembly) return assembly.Name;
            return obj.GetType().Name;
        }
        catch (System.Exception)
        {
            return "(referencia indisponivel)";
        }
    }

    private static string FormatChoice(CivilDb.Baseline b, CivilDb.BaselineRegion r) =>
        b.Name + " [" + (b.IsFeatureLineBased() ? "Feature Line" : "Alignment") +
        "]  /  " + r.Name + "  (" +
        r.StartStation.ToString("F3", CultureInfo.InvariantCulture) + " - " +
        r.EndStation.ToString("F3", CultureInfo.InvariantCulture) + ")";
}

