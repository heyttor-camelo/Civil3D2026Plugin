using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>
/// C3DCOPIARLAYERS: copia o estado das layers de outro DWG (on/off, freeze, lock, cor,
/// linetype, lineweight, transparencia e plot). Uma janela lista os xrefs deste desenho e, para
/// cada um, de qual xref da origem vem a formatacao: o mesmo arquivo e sugerido primeiro; se nao
/// houver, o xref da origem com mais layers de mesmo nome (xrefs diferentes com as mesmas layers,
/// pedido de 18/12/2026). Tambem pode vir das layers proprias do arquivo de origem (quando a origem
/// e o proprio DWG do xref). "BASE|EIXO" na origem vale para "OUTRO|EIXO" aqui.
/// Opcional: as layers do proprio desenho, pelo nome.
/// </summary>
public sealed class LayerCopyCommands
{
    private const string Modulo = "C3DCOPIARLAYERS";

    private static bool _incluirProprias;

    /// <summary>Ultima escolha por xref daqui (nome do xref -> chave da origem), entre execucoes.</summary>
    private static readonly Dictionary<string, string> _escolhas = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Estado de uma layer da origem, com o linetype pelo nome.</summary>
    private sealed record EstadoLayer(
        bool Off, bool Frozen, bool Locked, bool Plot,
        Autodesk.AutoCAD.Colors.Color Cor, string Linetype, LineWeight Peso, Autodesk.AutoCAD.Colors.Transparency Transparencia);

    [CommandMethod(C3DCommands.Utilitarios.CopiarLayers, CommandFlags.Modal)]
    public void CopiarLayers()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        Database destDb = doc.Database;

        var pfo = new PromptOpenFileOptions("\nDesenho com o estado das layers desejado")
        {
            Filter = "Desenho ou template (*.dwg;*.dwt)|*.dwg;*.dwt",
            PreferCommandLine = false
        };
        if (!string.IsNullOrEmpty(destDb.Filename) && Path.GetDirectoryName(destDb.Filename) is string pasta && Directory.Exists(pasta))
            pfo.InitialDirectory = pasta;
        PromptFileNameResult pfr = ed.GetFileNameForOpen(pfo);
        if (pfr.Status != PromptStatus.OK)
            return;
        string origem = pfr.StringResult;

        if (string.Equals(Path.GetFullPath(origem), Path.GetFullPath(destDb.Filename), StringComparison.OrdinalIgnoreCase))
        {
            ed.WriteMessage("\nO arquivo de origem e o proprio desenho atual.");
            return;
        }

        Database? srcDb = null;
        bool srcPropria = false;
        foreach (Document d in AcApp.DocumentManager)
        {
            if (string.Equals(Path.GetFullPath(d.Name), Path.GetFullPath(origem), StringComparison.OrdinalIgnoreCase))
            {
                srcDb = d.Database;
                break;
            }
        }

        try
        {
            if (srcDb is null)
            {
                srcDb = new Database(false, true);
                srcPropria = true;
                srcDb.ReadDwgFile(origem, FileOpenMode.OpenForReadAndAllShare, true, null);
                srcDb.CloseInput(true);
            }

            List<LayerCopyWindow.Xref> xrefsOrigem = Xrefs(srcDb);
            List<LayerCopyWindow.Xref> xrefsDestino = Xrefs(destDb);
            Dictionary<string, EstadoLayer> estados = LerEstados(srcDb);

            // Nomes das layers por prefixo ("" = layers proprias), para contar as layers em comum.
            Dictionary<string, HashSet<string>> sufixosOrigem = SufixosPorPrefixo(estados.Keys);
            Dictionary<string, HashSet<string>> sufixosDestino = SufixosPorPrefixo(NomesLayers(destDb));

            var opcoes = new List<LayerCopyWindow.Fonte>();
            foreach (LayerCopyWindow.Xref x in xrefsOrigem)
                opcoes.Add(new LayerCopyWindow.Fonte(x.Nome, x.Nome, $"Xref {x.Nome} ({x.Arquivo})", x.Caminho));
            opcoes.Add(new LayerCopyWindow.Fonte(LayerCopyWindow.ChaveProprias, "",
                $"Layers proprias de {Path.GetFileName(origem)}",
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

            int proprias = sufixosDestino.TryGetValue("", out HashSet<string>? propriasAqui)
                ? propriasAqui.Count(n => sufixosOrigem.TryGetValue("", out HashSet<string>? po) && po.Contains(n))
                : 0;

            LayerCopyWindow.Resultado? escolha = LayerCopyWindow.Mostrar(Path.GetFileName(origem), opcoes, linhas,
                _incluirProprias, proprias);
            if (escolha is null)
                return;

            _incluirProprias = escolha.IncluirProprias;
            var prefixos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string?> kv in escolha.Escolhas)
            {
                if (kv.Value is null)
                {
                    _escolhas[kv.Key] = LayerCopyWindow.ChaveNenhuma;
                    continue;
                }
                _escolhas[kv.Key] = kv.Value;
                LayerCopyWindow.Fonte? f = opcoes.FirstOrDefault(o => o.Chave == kv.Value);
                if (f is not null)
                    prefixos[kv.Key] = f.Prefixo;
            }

            if (prefixos.Count == 0 && !_incluirProprias)
            {
                ed.WriteMessage("\nNenhum xref escolhido; nada foi alterado.");
                return;
            }

            using (doc.LockDocument())
                Aplicar(destDb, ed, estados, prefixos, _incluirProprias, Path.GetFileName(origem));
        }
        catch (System.Exception ex)
        {
            ed.WriteMessage($"\nNao foi possivel copiar as layers: {ex.Message}");
            PluginLog.Erro(Modulo, $"Falha ao copiar de {origem}", ex);
        }
        finally
        {
            if (srcPropria)
                srcDb?.Dispose();
        }
    }

    /// <summary>Xrefs do desenho (blocos de referencia externa com caminho).</summary>
    private static List<LayerCopyWindow.Xref> Xrefs(Database db)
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

    private static List<string> NomesLayers(Database db)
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
    private static Dictionary<string, HashSet<string>> SufixosPorPrefixo(IEnumerable<string> nomes)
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
    private static bool LayerNeutra(string sufixo) =>
        sufixo == "0" || string.Equals(sufixo, "Defpoints", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Origem sugerida para um xref daqui: a escolha anterior; senao o xref da origem com o mesmo
    /// arquivo; senao a origem com mais layers de mesmo nome (pelo menos 30% das layers dele).
    /// </summary>
    private static string? Sugestao(LayerCopyWindow.Xref x, List<LayerCopyWindow.Xref> xrefsOrigem,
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

    private static Dictionary<string, EstadoLayer> LerEstados(Database db)
    {
        var result = new Dictionary<string, EstadoLayer>(StringComparer.OrdinalIgnoreCase);
        using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId id in lt)
        {
            var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
            string linetype = "";
            if (!ltr.LinetypeObjectId.IsNull && tr.GetObject(ltr.LinetypeObjectId, OpenMode.ForRead) is LinetypeTableRecord ltt)
                linetype = ltt.Name;
            result[ltr.Name] = new EstadoLayer(ltr.IsOff, ltr.IsFrozen, ltr.IsLocked, ltr.IsPlottable,
                ltr.Color, linetype, ltr.LineWeight, ltr.Transparency);
        }
        tr.Commit();
        return result;
    }

    /// <summary>
    /// Nome na origem da layer daqui: troca o prefixo do xref pelo da origem escolhida ("" = layer
    /// propria da origem, sem prefixo); null se o xref nao foi escolhido.
    /// </summary>
    private static string? NomeNaOrigem(string nome, Dictionary<string, string> prefixos, bool todas,
        out string? prefixoAqui, out string? prefixoOrigem)
    {
        prefixoAqui = null;
        prefixoOrigem = null;
        int bar = nome.IndexOf('|');
        if (bar < 0)
            return todas ? nome : null;
        string prefixo = nome.Substring(0, bar);
        if (!prefixos.TryGetValue(prefixo, out string? p))
            return null;
        prefixoAqui = prefixo;
        prefixoOrigem = p;
        string resto = nome.Substring(bar + 1);
        return p.Length == 0 ? resto : p + "|" + resto;
    }

    /// <summary>Linetype da origem com o prefixo trocado pelo do xref daqui; "" se nao existe aqui.</summary>
    private static string LinetypeAqui(string linetype, string? prefixoAqui, string? prefixoOrigem,
        Dictionary<string, string> prefixos, LinetypeTable ltt)
    {
        if (linetype.Length == 0)
            return "";
        var candidatos = new List<string>();
        int bar = linetype.IndexOf('|');
        if (bar >= 0)
        {
            string prefixo = linetype.Substring(0, bar);
            string resto = linetype.Substring(bar + 1);
            if (prefixoAqui is not null && string.Equals(prefixo, prefixoOrigem, StringComparison.OrdinalIgnoreCase))
                candidatos.Add(prefixoAqui + "|" + resto);
            foreach (KeyValuePair<string, string> kv in prefixos)
                if (string.Equals(kv.Value, prefixo, StringComparison.OrdinalIgnoreCase))
                    candidatos.Add(kv.Key + "|" + resto);
        }
        else if (prefixoAqui is not null && prefixoOrigem == "")
        {
            candidatos.Add(prefixoAqui + "|" + linetype);
        }
        candidatos.Add(linetype);
        return candidatos.FirstOrDefault(ltt.Has) ?? "";
    }

    private static void Aplicar(Database db, Editor ed, Dictionary<string, EstadoLayer> estados,
        Dictionary<string, string> prefixos, bool todas, string nomeOrigem)
    {
        int alteradas = 0, iguais = 0, semPar = 0, falhas = 0;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            foreach (ObjectId id in lt)
            {
                var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                string? nome = NomeNaOrigem(ltr.Name, prefixos, todas, out string? prefixoAqui, out string? prefixoOrigem);
                if (nome is null)
                    continue;
                if (!estados.TryGetValue(nome, out EstadoLayer? e))
                {
                    semPar++;
                    continue;
                }

                ObjectId linetype = ltr.LinetypeObjectId;
                string ltNome = LinetypeAqui(e.Linetype, prefixoAqui, prefixoOrigem, prefixos, ltt);
                if (ltNome.Length > 0)
                    linetype = ltt[ltNome];
                bool podeCongelar = id != db.Clayer;

                bool igual = ltr.IsOff == e.Off && (ltr.IsFrozen == e.Frozen || !podeCongelar) && ltr.IsLocked == e.Locked &&
                             ltr.IsPlottable == e.Plot && ltr.Color == e.Cor && ltr.LinetypeObjectId == linetype &&
                             ltr.LineWeight == e.Peso && ltr.Transparency == e.Transparencia;
                if (igual)
                {
                    iguais++;
                    continue;
                }

                try
                {
                    ltr.UpgradeOpen();
                    ltr.IsOff = e.Off;
                    if (podeCongelar)
                        ltr.IsFrozen = e.Frozen;
                    ltr.IsLocked = e.Locked;
                    ltr.IsPlottable = e.Plot;
                    ltr.Color = e.Cor;
                    ltr.LinetypeObjectId = linetype;
                    ltr.LineWeight = e.Peso;
                    ltr.Transparency = e.Transparencia;
                    alteradas++;
                }
                catch (System.Exception ex)
                {
                    falhas++;
                    PluginLog.Aviso(Modulo, $"{ltr.Name}: {ex.Message}");
                }
            }
            tr.Commit();
        }

        string xrefs = prefixos.Count == 0 ? "nenhum"
            : string.Join(", ", prefixos.Select(kv => kv.Value.Length == 0 ? $"{kv.Key} <- layers proprias"
                : string.Equals(kv.Key, kv.Value, StringComparison.OrdinalIgnoreCase) ? kv.Key : $"{kv.Key} <- {kv.Value}"));
        string resumo = $"Layers de {nomeOrigem}: {alteradas} alterada(s), {iguais} ja iguais, {semPar} sem par na origem" +
                        (falhas > 0 ? $", {falhas} falha(s) (log: Ctrl+Shift+L)" : "") + $". Xrefs: {xrefs}.";
        ed.WriteMessage($"\n{resumo}");
        PluginLog.Info(Modulo, resumo);

        if (alteradas > 0 && Convert.ToInt32(AcApp.GetSystemVariable("VISRETAIN")) == 0)
        {
            AcApp.SetSystemVariable("VISRETAIN", 1);
            ed.WriteMessage("\nVISRETAIN estava em 0 (as layers dos xrefs voltariam ao recarregar); passou para 1.");
        }
        ed.Regen();
    }
}
