using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// RENUMERARLAYOUT: renomeia todas as abas de layout, na ordem das abas, para prefixo + numero
/// (ex. "PLA-" com 3 algarismos a partir de 1: PLA-001, PLA-002...). So pergunta na linha de comando;
/// U desfaz. Pedido do Heyvid em 09/12/2026.
/// </summary>
internal static class LayoutRenumerar
{
    private static string _prefixo = "";
    private static int _digitos = 2, _inicio = 1;

    public static void Executar(Document doc)
    {
        Editor ed = doc.Editor;

        var ps = new PromptStringOptions($"\nPrefixo das abas <{(_prefixo.Length == 0 ? "nenhum" : _prefixo)}>: ") { AllowSpaces = true };
        PromptResult rp = ed.GetString(ps);
        if (rp.Status != PromptStatus.OK)
            return;
        string prefixo = rp.StringResult.Length > 0 ? rp.StringResult : _prefixo;

        var pd = new PromptIntegerOptions("\nQuantidade de algarismos") { DefaultValue = _digitos, UseDefaultValue = true, LowerLimit = 1, UpperLimit = 5 };
        PromptIntegerResult rd = ed.GetInteger(pd);
        if (rd.Status != PromptStatus.OK)
            return;

        var pi = new PromptIntegerOptions("\nNumero da primeira aba") { DefaultValue = _inicio, UseDefaultValue = true, LowerLimit = 0, AllowZero = true };
        PromptIntegerResult ri = ed.GetInteger(pi);
        if (ri.Status != PromptStatus.OK)
            return;

        _prefixo = prefixo;
        _digitos = rd.Value;
        _inicio = ri.Value;
        string fmt = new('0', _digitos);

        var plano = new List<(string Antigo, string Novo)>();
        using (doc.LockDocument())
        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var dic = (DBDictionary)tr.GetObject(doc.Database.LayoutDictionaryId, OpenMode.ForRead);
            var abas = new List<(string Nome, int Ordem)>();
            foreach (DBDictionaryEntry e in dic)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (!lay.ModelType)
                    abas.Add((lay.LayoutName, lay.TabOrder));
            }
            int n = _inicio;
            foreach (var a in abas.OrderBy(a => a.Ordem))
                plano.Add((a.Nome, prefixo + (n++).ToString(fmt, CultureInfo.InvariantCulture)));
            tr.Commit();
        }
        if (plano.Count == 0)
        {
            ed.WriteMessage("\nNenhuma aba de layout no desenho.");
            return;
        }
        plano.RemoveAll(p => p.Antigo == p.Novo);
        if (plano.Count == 0)
        {
            ed.WriteMessage("\nAs abas ja estao com esses nomes.");
            return;
        }

        ed.WriteMessage($"\n{plano.Count} aba(s): {plano[0].Antigo} -> {plano[0].Novo}" +
            (plano.Count > 1 ? $" ... {plano[^1].Antigo} -> {plano[^1].Novo}" : ""));
        var pk = new PromptKeywordOptions("\nRenomear as abas? U desfaz. [Sim/Nao] <Sim>: ", "Sim Nao") { AllowNone = true };
        PromptResult rk = ed.GetKeywords(pk);
        if (rk.Status == PromptStatus.Cancel || rk.Status == PromptStatus.Error || rk.StringResult == "Nao")
            return;

        var falhas = new List<string>();
        int ok;
        using (doc.LockDocument())
            ok = LayoutSheetCode.Renomear(plano, falhas);
        ed.WriteMessage($"\n{ok} aba(s) renomeada(s).");
        foreach (string f in falhas)
            ed.WriteMessage("\n  Falhou: " + f);
        PluginLog.Info("Layouts", $"RENUMERARLAYOUT: prefixo \"{prefixo}\", {_digitos} algarismo(s), inicio {_inicio}: {ok} renomeada(s), {falhas.Count} falha(s)");
    }
}
