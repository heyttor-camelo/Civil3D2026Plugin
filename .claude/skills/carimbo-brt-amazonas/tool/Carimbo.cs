// Utilitario da skill carimbo-brt-amazonas. Comandos para o accoreconsole (sem tela):
//   CARLER   le um DWG sem abrir como documento (variaveis CAR_DWG e CAR_OUT) e lista abas, textos do
//            carimbo, page setup e se o arquivo pede RECOVER. Nao grava nada.
//   CARSUBS  no DWG aberto, troca textos das pranchas conforme o arquivo CAR_SUBS (linhas "de=>para").
//   CARNUM   no DWG aberto, numera "PRANCHA: nnn/ttt" e renomeia as abas para CAR_PRE + nnn + CAR_SUF.
//   CARCAMPO no DWG aberto, religa o campo do carimbo ao nome da aba. Rodar em OUTRA chamada do
//            accoreconsole, depois do CARNUM + QSAVE: na mesma sessao o campo fica com o nome antigo.
// Quem grava e o script (.scr), com _.QSAVE depois dos comandos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices.Core;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

public class CarimboCmds
{
    private static readonly Regex Prancha = new Regex(@"^PRANCHA: \d+/\d+$");

    private static List<Layout> Pranchas(Transaction tr, Database db)
    {
        var lista = new List<Layout>();
        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry en in dic)
        {
            var lay = (Layout)tr.GetObject(en.Value, OpenMode.ForRead);
            if (!lay.ModelType)
                lista.Add(lay);
        }
        lista.Sort((a, b) => a.TabOrder.CompareTo(b.TabOrder));
        return lista;
    }

    [CommandMethod("CARLER")]
    public void Ler()
    {
        string path = Environment.GetEnvironmentVariable("CAR_DWG"), saida = Environment.GetEnvironmentVariable("CAR_OUT");
        using var sw = new StreamWriter(saida, false, new UTF8Encoding(false));
        using var db = new Database(false, true);
        try { db.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, null); }
        catch (System.Exception ex) { sw.WriteLine("#ERRO-LEITURA " + ex.Message); return; }
        sw.WriteLine("#PEDE-RECOVER " + db.NeedsRecovery);
        using var tr = db.TransactionManager.StartOpenCloseTransaction();
        foreach (Layout lay in Pranchas(tr, db))
        {
            sw.WriteLine($"#ABA {lay.TabOrder} | {lay.LayoutName} | {lay.PlotConfigurationName} | {lay.CanonicalMediaName} | {lay.CurrentStyleSheet} | {lay.PlotType}");
            int ruins = 0;
            foreach (ObjectId id in (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead))
            {
                try
                {
                    DBObject o = tr.GetObject(id, OpenMode.ForRead);
                    if (o is DBText t)
                        sw.WriteLine($"{lay.LayoutName}|T|{t.Position.X:0.0}|{t.Position.Y:0.0}|{(t.HasFields ? "CAMPO" : "")}|{t.TextString}");
                    else if (o is MText m)
                        sw.WriteLine($"{lay.LayoutName}|M|{m.Location.X:0.0}|{m.Location.Y:0.0}|{(m.HasFields ? "CAMPO" : "")}|{m.Contents.Replace("\r", "").Replace("\n", " ")}");
                }
                catch (System.Exception) { ruins++; }
            }
            if (ruins > 0)
                sw.WriteLine($"#OBJETOS-ILEGIVEIS {lay.LayoutName} {ruins}");
        }
    }

    [CommandMethod("CARSUBS")]
    public void Substituir()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        Database db = doc.Database;
        var ed = doc.Editor;
        var subs = new List<(string De, string Para)>();
        foreach (string l in File.ReadAllLines(Environment.GetEnvironmentVariable("CAR_SUBS"), Encoding.UTF8))
        {
            int i = l.IndexOf("=>", StringComparison.Ordinal);
            if (i > 0)
                subs.Add((l.Substring(0, i), l.Substring(i + 2)));
        }
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (Layout lay in Pranchas(tr, db))
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead))
                {
                    DBObject o = tr.GetObject(id, OpenMode.ForRead);
                    foreach (var s in subs)
                    {
                        // TEXT: o texto inteiro tem de ser igual. MTEXT: basta conter (tem codigos de formato).
                        if (o is DBText t && !t.HasFields && t.TextString == s.De)
                        {
                            ((DBText)tr.GetObject(id, OpenMode.ForWrite, false, true)).TextString = s.Para;
                            ed.WriteMessage($"\nSUBS {lay.LayoutName}: {s.De} => {s.Para}");
                            break;
                        }
                        if (o is MText m && !m.HasFields && m.Contents.Contains(s.De))
                        {
                            var w = (MText)tr.GetObject(id, OpenMode.ForWrite, false, true);
                            w.Contents = w.Contents.Replace(s.De, s.Para);
                            ed.WriteMessage($"\nSUBS {lay.LayoutName}: {s.De} => {s.Para}");
                            break;
                        }
                    }
                }
            tr.Commit();
        }
        ed.WriteMessage("\nCARSUBS-OK");
    }

    [CommandMethod("CARNUM")]
    public void Numerar()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        Database db = doc.Database;
        var ed = doc.Editor;
        string pre = Environment.GetEnvironmentVariable("CAR_PRE") ?? "", suf = Environment.GetEnvironmentVariable("CAR_SUF") ?? "";
        var nomes = new List<string>();
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            List<Layout> lays = Pranchas(tr, db);
            int k = 0;
            foreach (Layout lay in lays)
            {
                k++;
                nomes.Add(lay.LayoutName);
                string alvo = $"PRANCHA: {k:000}/{lays.Count:000}";
                int n = 0;
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead))
                    if (tr.GetObject(id, OpenMode.ForRead) is DBText t && !t.HasFields && Prancha.IsMatch(t.TextString))
                    {
                        ((DBText)tr.GetObject(id, OpenMode.ForWrite, false, true)).TextString = alvo;
                        n++;
                    }
                ed.WriteMessage($"\nNUM {lay.LayoutName} => {alvo} ({n} texto(s))");
            }
            tr.Commit();
        }
        if (pre.Length == 0)
        {
            ed.WriteMessage("\nCARNUM-OK (abas mantidas: CAR_PRE vazio)");
            return;
        }

        // Duas passadas, para um nome novo nao bater num antigo.
        for (int i = 0; i < nomes.Count; i++)
            LayoutManager.Current.RenameLayout(nomes[i], "car_tmp_" + i);
        for (int i = 0; i < nomes.Count; i++)
        {
            string novo = $"{pre}{i + 1:000}{suf}";
            LayoutManager.Current.RenameLayout("car_tmp_" + i, novo);
            ed.WriteMessage($"\nABA {nomes[i]} => {novo}");
        }

        ed.WriteMessage("\nCARNUM-OK");
    }

    // Comando separado de proposito: na mesma sessao em que a aba foi renomeada o campo continua
    // mostrando o nome antigo. Regrava o campo (Evaluate sozinho tambem mantem o texto antigo).
    [CommandMethod("CARCAMPO")]
    public void Campo()
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        Database db = doc.Database;
        var ed = doc.Editor;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (Layout lay in Pranchas(tr, db))
            {
                int campos = 0;
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead))
                    if (tr.GetObject(id, OpenMode.ForRead) is DBText t && t.HasFields)
                    {
                        var w = (DBText)tr.GetObject(id, OpenMode.ForWrite, false, true);
                        w.TextString = "%<\\AcObjProp Object(%<\\_ObjId " + lay.ObjectId.OldIdPtr.ToInt64() + ">%).Name>%";
                        try { ((Field)tr.GetObject(w.GetField(), OpenMode.ForWrite)).Evaluate(); } catch (System.Exception) { }
                        ed.WriteMessage($"\nCAMPO {lay.LayoutName} -> {w.TextString}");
                        campos++;
                    }
                if (campos != 1)
                    ed.WriteMessage($"\nAVISO {lay.LayoutName}: {campos} texto(s) com campo (esperado 1)");
            }
            tr.Commit();
        }
        ed.WriteMessage("\nCARCAMPO-OK");
    }
}
