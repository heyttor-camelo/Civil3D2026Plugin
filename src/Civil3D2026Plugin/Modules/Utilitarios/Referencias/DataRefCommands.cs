using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Utilitarios.Referencias;

/// <summary>
/// C3DREFERENCIAS: confere as referencias de data shortcut do desenho, troca o desenho de origem
/// (revisao nova) e remove as copias duplicadas ("RUA 01 (1)").
/// </summary>
public sealed class DataRefCommands
{
    [CommandMethod(C3DCommands.Referencias.Painel, CommandFlags.Modal)]
    public void Referencias()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;

        PluginLog.Info(DataRefCore.Modulo, $"aberto em {doc.Name}");
        DataRefWindow.Abrir(doc.Database, doc.IsNamedDrawing ? doc.Name : null);
    }
}
