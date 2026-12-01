using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// MFREBAIXORENUMERAR (2.142.0, pedido do Heyvid em 01/12/2026): os rebaixos tem numero fixo (dado na insercao, gravado no
/// comentario do Transition Set). Este comando renumera: por ordem de insercao (fecha os buracos) ou por posicao (corredor,
/// baseline, estaca: a ordem antiga), a partir de um numero inicial. Lista antes/depois, pede confirmacao; as travessias
/// ligadas trocam o rotulo junto. U desfaz.
/// </summary>
public sealed partial class MFRebaixoCommands
{
    [CommandMethod(C3DCommands.Corridor.MfRebaixoRenumerar, CommandFlags.Modal)]
    public void Renumerar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        try
        {
            List<RebaixoInfo> all = MFRebaixoData.ReadAll(db);
            if (all.Count == 0)
            {
                ed.WriteMessage("\nNenhum rebaixo no desenho.\n");
                return;
            }
            var om = new PromptKeywordOptions("\nRenumerar os rebaixos por [Insercao/Posicao] <Insercao>: ", "Insercao Posicao")
            {
                AllowNone = true
            };
            om.Keywords.Default = "Insercao";
            PromptResult rm = ed.GetKeywords(om);
            if (rm.Status == PromptStatus.Cancel)
                return;
            bool byPosition = rm.Status == PromptStatus.OK && rm.StringResult == "Posicao";
            var on = new PromptIntegerOptions("\nNumero do primeiro <1>: ")
            {
                AllowNone = true,
                AllowNegative = false,
                AllowZero = false,
                DefaultValue = 1,
                UseDefaultValue = true
            };
            PromptIntegerResult rn = ed.GetInteger(on);
            if (rn.Status == PromptStatus.Cancel)
                return;
            int first = rn.Status == PromptStatus.OK ? rn.Value : 1;

            List<RebaixoInfo> order = byPosition
                ? all.OrderBy(r => r.CorridorName).ThenBy(r => r.BaselineName).ThenBy(r => r.S1).ToList()
                : all.OrderBy(r => r.Number).ToList();
            var plan = order.Select((r, i) => (R: r, New: first + i)).ToList();
            var changes = plan.Where(x => x.New != x.R.Number || x.R.NumberPending).ToList();
            if (changes.Count == 0)
            {
                ed.WriteMessage("\nA numeracao ja esta assim. Nada mudou.\n");
                return;
            }

            ed.WriteMessage($"\nRenumerar {changes.Count} de {all.Count} rebaixo(s) ({(byPosition ? "por posicao: corredor, baseline, estaca" : "por ordem de insercao")}, a partir de {MFRebaixoData.CodeOf(first)}):");
            foreach (var x in plan.Take(60))
                ed.WriteMessage($"\n  {x.R.Code} -> {MFRebaixoData.CodeOf(x.New)}  {x.R.CustomName}  ({x.R.BaselineName}, {x.R.SideLabel}, {x.R.Stations})");
            if (plan.Count > 60)
                ed.WriteMessage($"\n  ... e mais {plan.Count - 60}");
            ed.WriteMessage("\nSo o numero muda (corredor, estacas e alturas nao). As travessias ligadas trocam o rotulo junto. U desfaz.");
            var ok = new PromptKeywordOptions("\nRenumerar? [Renumerar/Cancelar] <Cancelar>: ", "Renumerar Cancelar")
            {
                AllowNone = true
            };
            ok.Keywords.Default = "Cancelar";
            PromptResult ro = ed.GetKeywords(ok);
            if (ro.Status != PromptStatus.OK || ro.StringResult != "Renumerar")
            {
                ed.WriteMessage("\nCancelado. Nada mudou.\n");
                return;
            }

            int written = MFRebaixoData.WriteNumbers(db, plan.Select(x => (x.R, x.New)));
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in plan)
            {
                string newLabel = x.R.CustomName.Length > 0 ? $"{MFRebaixoData.CodeOf(x.New)} {x.R.CustomName}" : MFRebaixoData.CodeOf(x.New);
                if (newLabel != x.R.Label)
                    map[x.R.Label] = newLabel;
            }
            int trav = 0;
            if (map.Count > 0)
            {
                using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
                trav = MFTravessia.Relabel(tr, db, map);
                tr.Commit();
            }
            string fim = $"{written} rebaixo(s) renumerado(s){(trav > 0 ? $", {trav} travessia(s) com o rotulo atualizado" : "")}. U desfaz.";
            ed.WriteMessage("\n" + fim + "\n");
            PluginLog.Info("MFREBAIXO", "MFREBAIXORENUMERAR: " + fim + " " + string.Join(", ", plan.Where(x => x.New != x.R.Number).Select(x => $"{x.R.Code}->{MFRebaixoData.CodeOf(x.New)}")));
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro("MFREBAIXO", "MFREBAIXORENUMERAR falhou: " + ex.Message, ex);
            ed.WriteMessage("\nErro ao renumerar: " + ex.Message + "\n");
        }
    }
}
