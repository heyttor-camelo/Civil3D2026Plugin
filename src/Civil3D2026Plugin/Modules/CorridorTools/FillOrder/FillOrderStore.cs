using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Civil3D2026Plugin.Modules.CorridorTools.FillOrder;

/// <summary>Ordem escolhida para os Material Area Fill de um Corridor.</summary>
internal sealed class FillOrderConfig
{
    /// <summary>Assinaturas dos fills (layer|pattern|cor), de cima (por cima de tudo) para baixo.</summary>
    public List<string> Ordem { get; init; } = new();

    /// <summary>Linhas do Corridor (feature lines, links) desenhadas depois de todos os fills.</summary>
    public bool LinhasPorCima { get; init; } = true;
}

/// <summary>
/// Configuracao do C3DORDEMFILL gravada no proprio DWG (NOD "C3D_ORDEMFILL", um Xrecord por Corridor,
/// chave = handle) e espelhada em memoria para o overrule consultar durante o desenho sem abrir nada.
/// Copy-on-write: quem le (o motor grafico) nunca ve um dicionario em alteracao.
/// </summary>
internal static class FillOrderStore
{
    public const string DictName = "C3D_ORDEMFILL";
    private const short Versao = 1;

    private static readonly object Sync = new();
    private static Dictionary<AcadDb.Database, Dictionary<long, FillOrderConfig>> _map = new();
    private static HashSet<AcadDb.ObjectId> _dicts = new();

    /// <summary>O objeto e o dicionario da configuracao (para o UNDO recarregar so quando ela muda).</summary>
    public static bool EDicionario(AcadDb.ObjectId id) => !id.IsNull && Volatile.Read(ref _dicts).Contains(id);

    /// <summary>Corridor tem ordem propria. Seguro em qualquer thread; nao abre nada.</summary>
    public static bool Tem(AcadDb.Database? db, long handle) =>
        db is not null && Volatile.Read(ref _map).TryGetValue(db, out var d) && d.ContainsKey(handle);

    public static FillOrderConfig? Obter(AcadDb.Database? db, long handle) =>
        db is not null && Volatile.Read(ref _map).TryGetValue(db, out var d) && d.TryGetValue(handle, out var c) ? c : null;

    /// <summary>Handles dos Corridors com ordem propria neste desenho.</summary>
    public static IReadOnlyList<long> Handles(AcadDb.Database db) =>
        Volatile.Read(ref _map).TryGetValue(db, out var d) ? d.Keys.ToList() : Array.Empty<long>();

    /// <summary>Le o dicionario do DWG para a memoria (thread principal, fora do desenho).</summary>
    public static void Carregar(AcadDb.Database db)
    {
        var lido = new Dictionary<long, FillOrderConfig>();
        try
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
            if (nod.Contains(DictName) &&
                tr.GetObject(nod.GetAt(DictName), AcadDb.OpenMode.ForRead) is AcadDb.DBDictionary dict)
            {
                lock (Sync)
                    Volatile.Write(ref _dicts, new HashSet<AcadDb.ObjectId>(_dicts) { dict.ObjectId });
                foreach (AcadDb.DBDictionaryEntry e in dict)
                {
                    if (e.Value.IsErased ||
                        tr.GetObject(e.Value, AcadDb.OpenMode.ForRead, false) is not AcadDb.Xrecord xr ||
                        !long.TryParse(e.Key, System.Globalization.NumberStyles.HexNumber, null, out long h))
                        continue;
                    if (Ler(xr.Data) is FillOrderConfig c)
                        lido[h] = c;
                }
            }
            tr.Commit();
        }
        catch (Exception ex)
        {
            Infrastructure.PluginLog.Erro("ORDEMFILL", "Falha ao ler a ordem dos fills do desenho.", ex);
        }

        Publicar(db, lido);
    }

    public static void Remover(AcadDb.Database db)
    {
        lock (Sync)
        {
            if (!_map.ContainsKey(db))
                return;
            var copia = new Dictionary<AcadDb.Database, Dictionary<long, FillOrderConfig>>(_map);
            copia.Remove(db);
            Volatile.Write(ref _map, copia);
        }
    }

    /// <summary>Grava (ou apaga, com config null) a ordem de um Corridor no DWG. Transacao do chamador.</summary>
    public static void Gravar(AcadDb.Transaction tr, AcadDb.Database db, long handle, FillOrderConfig? config)
    {
        var nod = (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, AcadDb.OpenMode.ForRead);
        AcadDb.DBDictionary dict;
        if (nod.Contains(DictName))
        {
            dict = (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(DictName), AcadDb.OpenMode.ForWrite);
        }
        else
        {
            if (config is null)
                return;
            nod.UpgradeOpen();
            dict = new AcadDb.DBDictionary();
            nod.SetAt(DictName, dict);
            tr.AddNewlyCreatedDBObject(dict, true);
        }

        string chave = handle.ToString("X");
        if (config is null)
        {
            if (dict.Contains(chave))
                tr.GetObject(dict.GetAt(chave), AcadDb.OpenMode.ForWrite).Erase();
            return;
        }

        var valores = new List<AcadDb.TypedValue>
        {
            new((int)AcadDb.DxfCode.Int16, Versao),
            new((int)AcadDb.DxfCode.Int16, (short)(config.LinhasPorCima ? 1 : 0))
        };
        valores.AddRange(config.Ordem.Select(s => new AcadDb.TypedValue((int)AcadDb.DxfCode.Text, s)));
        var rb = new AcadDb.ResultBuffer(valores.ToArray());

        if (dict.Contains(chave))
        {
            var xr = (AcadDb.Xrecord)tr.GetObject(dict.GetAt(chave), AcadDb.OpenMode.ForWrite);
            xr.Data = rb;
        }
        else
        {
            var xr = new AcadDb.Xrecord { Data = rb };
            dict.SetAt(chave, xr);
            tr.AddNewlyCreatedDBObject(xr, true);
        }
    }

    private static FillOrderConfig? Ler(AcadDb.ResultBuffer? rb)
    {
        if (rb is null)
            return null;
        AcadDb.TypedValue[] v = rb.AsArray();
        if (v.Length < 2)
            return null;
        bool linhas = Convert.ToInt32(v[1].Value) != 0;
        var ordem = v.Skip(2).Where(t => t.TypeCode == (int)AcadDb.DxfCode.Text).Select(t => Convert.ToString(t.Value) ?? "").ToList();
        return new FillOrderConfig { Ordem = ordem, LinhasPorCima = linhas };
    }

    private static void Publicar(AcadDb.Database db, Dictionary<long, FillOrderConfig> d)
    {
        lock (Sync)
        {
            var copia = new Dictionary<AcadDb.Database, Dictionary<long, FillOrderConfig>>(_map) { [db] = d };
            Volatile.Write(ref _map, copia);
        }
    }
}
