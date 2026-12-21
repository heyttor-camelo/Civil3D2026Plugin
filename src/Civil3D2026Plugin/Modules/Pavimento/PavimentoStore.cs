using System.Text;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>Grava e le os dados do modulo no proprio DWG (Named Objects Dictionary, uma Xrecord com o JSON em pedacos).</summary>
internal static class PavimentoStore
{
    private const string Dicionario = "C3D_PAVIMENTO_V1";
    private const string Registro = "DADOS";
    private const int Pedaco = 240;

    /// <summary>O desenho ja tem dados do modulo gravados?</summary>
    public static bool TemDados(AcadDb.Database db)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        return nod.Contains(Dicionario);
    }

    public static PavDados Ler(AcadDb.Database db)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        if (!nod.Contains(Dicionario)) return PavDados.DeJson(null);
        var dic = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(Dicionario), AcadDb.OpenMode.ForRead);
        if (!dic.Contains(Registro)) return PavDados.DeJson(null);
        var rec = tr.GetObject(dic.GetAt(Registro), AcadDb.OpenMode.ForRead) as AcadDb.Xrecord;
        var sb = new StringBuilder();
        using (AcadDb.ResultBuffer? rb = rec?.Data)
        {
            if (rb != null)
                foreach (AcadDb.TypedValue v in rb)
                    if (v.TypeCode == (short)AcadDb.DxfCode.Text && v.Value is string s) sb.Append(s);
        }
        try { return PavDados.DeJson(Encoding.UTF8.GetString(Convert.FromBase64String(sb.ToString()))); }
        catch (FormatException) { return PavDados.DeJson(null); }
    }

    /// <summary>
    /// Grava dentro da transacao dada (o documento ja deve estar travado) e poe em dia o Property Set das hachuras e o
    /// diagrama linear. Com <paramref name="trechos"/>, o Property Set so e acertado nesses trechos (edicao de um trecho:
    /// percorrer todos levava 15 s no VR742).
    /// </summary>
    public static void Gravar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, IReadOnlyCollection<int>? trechos = null)
    {
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        PavimentoPropriedades.Atualizar(db, tr, dados, trechos);
        long prop = relogio.ElapsedMilliseconds;
        PavimentoDiagramaDwg.Atualizar(db, tr, dados);
        long diag = relogio.ElapsedMilliseconds;
        PavimentoAnotacoes.Atualizar(db, tr, dados);
        Civil3D2026Plugin.Infrastructure.PluginLog.Diag("PAVIMENTO", $"Gravar: Property Set {prop} ms, diagrama {diag - prop} ms, textos e legenda {relogio.ElapsedMilliseconds - diag} ms");
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        AcadDb.DBDictionary dic;
        if (nod.Contains(Dicionario))
            dic = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(Dicionario), AcadDb.OpenMode.ForWrite);
        else
        {
            nod.UpgradeOpen();
            dic = new AcadDb.DBDictionary();
            nod.SetAt(Dicionario, dic);
            tr.AddNewlyCreatedDBObject(dic, true);
        }

        // base64: so letras e numeros na Xrecord (acentos e barras do JSON nao passam pelo DXF sem risco)
        string json = Convert.ToBase64String(Encoding.UTF8.GetBytes(dados.ParaJson()));
        using var rb = new AcadDb.ResultBuffer();
        for (int i = 0; i < json.Length; i += Pedaco)
            rb.Add(new AcadDb.TypedValue((int)AcadDb.DxfCode.Text, json.Substring(i, Math.Min(Pedaco, json.Length - i))));

        if (dic.Contains(Registro))
        {
            var rec = (AcadDb.Xrecord)tr.GetObject(dic.GetAt(Registro), AcadDb.OpenMode.ForWrite);
            rec.Data = rb;
        }
        else
        {
            var rec = new AcadDb.Xrecord { Data = rb };
            dic.SetAt(Registro, rec);
            tr.AddNewlyCreatedDBObject(rec, true);
        }
    }
}
