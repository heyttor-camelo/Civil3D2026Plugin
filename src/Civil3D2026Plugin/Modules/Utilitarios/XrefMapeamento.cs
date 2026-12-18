using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>
/// Correspondencia entre os xrefs deste desenho e os de outro DWG, escolhida na janela
/// (LayerCopyWindow). Usada pelo C3DCOPIARLAYERS e pela importacao de VP overrides do C3DLAYOUT.
/// A escolha de cada xref fica guardada enquanto o Civil esta aberto.
/// </summary>
internal static class XrefMapeamento
{
    /// <summary>Ultima escolha por xref daqui (nome do xref -> chave da origem), entre execucoes.</summary>
    private static readonly Dictionary<string, string> _escolhas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Mostra a janela e devolve, para cada xref daqui, o prefixo da origem escolhido
    /// ("" = layers proprias da origem, null = nao copiar); null se cancelou.
    /// </summary>
    public static Dictionary<string, string?>? Escolher(Database srcDb, Database destDb, string arquivoOrigem,
        bool modoViewport, ref bool incluirProprias)
    {
        List<LayerCopyWindow.Xref> xrefsOrigem = Xrefs(srcDb);
        List<LayerCopyWindow.Xref> xrefsDestino = Xrefs(destDb);

        // Nomes das layers por prefixo ("" = layers proprias), para contar as layers em comum.
        Dictionary<string, HashSet<string>> sufixosOrigem = SufixosPorPrefixo(NomesLayers(srcDb));
        Dictionary<string, HashSet<string>> sufixosDestino = SufixosPorPrefixo(NomesLayers(destDb));

        var opcoes = new List<LayerCopyWindow.Fonte>();
        foreach (LayerCopyWindow.Xref x in xrefsOrigem)
            opcoes.Add(new LayerCopyWindow.Fonte(x.Nome, x.Nome, $"Xref {x.Nome} ({x.Arquivo})", x.Caminho));
        opcoes.Add(new LayerCopyWindow.Fonte(LayerCopyWindow.ChaveProprias, "",
            $"Layers proprias de {arquivoOrigem}",
            "Layers sem prefixo do arquivo de origem: use quando a origem e o proprio DWG do xref."));

        var linhas = new List<LayerCopyWindow.Linha>();
        foreach (LayerCopyWindow.Xref x in xrefsDestino)
        {
            sufixosDestino.TryGetValue(x.Nome, out HashSet<string>? meus);
            meus ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var comuns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (LayerCopyWindow.Fonte f in opcoes)
                comuns[f.Chave] = sufixosOrigem.TryGetValue(f.Prefixo, out HashSet<string>? deles)
                    ? meus.Count(n => deles.Contains(n) && !LayerNeutra(n))
                    : 0;
            string? sugestao = Sugestao(x, xrefsOrigem, comuns, meus.Count(n => !LayerNeutra(n)));
            linhas.Add(new LayerCopyWindow.Linha(x, meus.Count, comuns, sugestao));
        }

        int proprias = sufixosDestino.TryGetValue("", out HashSet<string>? propriasAqui) &&
                       sufixosOrigem.TryGetValue("", out HashSet<string>? po)
            ? propriasAqui.Count(po.Contains)
            : 0;

        LayerCopyWindow.Resultado? escolha = LayerCopyWindow.Mostrar(arquivoOrigem, opcoes, linhas,
            incluirProprias, proprias, modoViewport);
        if (escolha is null)
            return null;

        incluirProprias = escolha.IncluirProprias;
        var mapa = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string?> kv in escolha.Escolhas)
        {
            _escolhas[kv.Key] = kv.Value ?? LayerCopyWindow.ChaveNenhuma;
            mapa[kv.Key] = kv.Value is null ? null : opcoes.FirstOrDefault(o => o.Chave == kv.Value)?.Prefixo;
        }
        return mapa;
    }

    /// <summary>Xrefs do desenho (blocos de referencia externa com caminho).</summary>
    internal static List<LayerCopyWindow.Xref> Xrefs(Database db)
    {
        var result = new List<LayerCopyWindow.Xref>();
        using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        foreach (ObjectId id in bt)
        {
            var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
            if (!btr.IsFromExternalReference || string.IsNullOrWhiteSpace(btr.PathName))
                continue;
            string caminho = btr.PathName.Trim();
            result.Add(new LayerCopyWindow.Xref(btr.Name, Path.GetFileName(caminho), caminho));
        }
        tr.Commit();
        return result.OrderBy(x => x.Nome, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal static List<string> NomesLayers(Database db)
    {
        var result = new List<string>();
        using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId id in lt)
            result.Add(((LayerTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
        tr.Commit();
        return result;
    }

    /// <summary>Prefixo do xref ("" = sem prefixo) -> nomes das layers sem o prefixo.</summary>
    internal static Dictionary<string, HashSet<string>> SufixosPorPrefixo(IEnumerable<string> nomes)
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string nome in nomes)
        {
            int bar = nome.IndexOf('|');
            string prefixo = bar < 0 ? "" : nome.Substring(0, bar);
            string sufixo = bar < 0 ? nome : nome.Substring(bar + 1);
            if (!result.TryGetValue(prefixo, out HashSet<string>? set))
                result[prefixo] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            set.Add(sufixo);
        }
        return result;
    }

    /// <summary>Layers que todo desenho tem: nao contam para dizer que dois xrefs sao "iguais".</summary>
    internal static bool LayerNeutra(string sufixo) =>
        sufixo == "0" || string.Equals(sufixo, "Defpoints", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Origem sugerida para um xref daqui: a escolha anterior; senao o xref da origem com o mesmo
    /// arquivo; senao a origem com mais layers de mesmo nome (pelo menos 30% das layers dele).
    /// </summary>
    internal static string? Sugestao(LayerCopyWindow.Xref x, List<LayerCopyWindow.Xref> xrefsOrigem,
        Dictionary<string, int> comuns, int total)
    {
        if (_escolhas.TryGetValue(x.Nome, out string? anterior) &&
            (anterior == LayerCopyWindow.ChaveNenhuma || comuns.ContainsKey(anterior)))
            return anterior == LayerCopyWindow.ChaveNenhuma ? null : anterior;

        LayerCopyWindow.Xref? mesmo = xrefsOrigem.FirstOrDefault(o => string.Equals(o.Arquivo, x.Arquivo, StringComparison.OrdinalIgnoreCase));
        if (mesmo is not null)
            return mesmo.Nome;

        KeyValuePair<string, int> melhor = comuns.OrderByDescending(kv => kv.Value).FirstOrDefault();
        if (melhor.Key is not null && melhor.Value > 0 && melhor.Value >= Math.Max(1, 0.3 * total))
            return melhor.Key;
        return null;
    }
}
