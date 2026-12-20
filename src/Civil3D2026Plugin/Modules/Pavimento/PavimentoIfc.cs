using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Camadas do pavimento no C3DIFC: o desenho fica so com as hachuras; os solidos das camadas sao criados para a exportacao
/// e apagados logo depois (solido no DWG pesa muito: 72 MB viraram 268 MB em 20/12/2026).
/// </summary>
internal static class PavimentoIfc
{
    private const string Modulo = "PAVIMENTO";

    /// <summary>Solidos criados para uma exportacao e o que precisa sair do desenho depois dela.</summary>
    internal sealed record Lote(List<AcadDb.ObjectId> Solidos, List<AcadDb.ObjectId> LayersNovos, List<string> Layers, string Resumo);

    /// <summary>Solucoes com trecho no desenho. <c>Trechos</c> = 0 quando a solucao nao tem camada com espessura.</summary>
    public static List<(string Solucao, int Trechos)> Solucoes(AcadDb.Database db)
    {
        PavDados d = PavimentoStore.Ler(db);
        return d.Solucoes
            .Select(s => (s, n: d.Trechos.Count(t => t.Solucao.Equals(s.Nome, StringComparison.CurrentCultureIgnoreCase))))
            .Where(x => x.n > 0)
            .Select(x => (x.s.Nome, PavimentoSolidos.CamadasSolidas(x.s).Count > 0 ? x.n : 0)).ToList();
    }

    /// <summary>Cria os solidos dos trechos das solucoes. Nulo, com o desenho como estava, se nao deu ou se foi cancelado.</summary>
    public static Lote? Criar(Document doc, IReadOnlyCollection<string> solucoes, out string motivo)
    {
        motivo = "";
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        PavSessao s = PavSessao.De(doc);
        List<PavTrecho> trechos = s.Dados.Trechos.Where(t => solucoes.Contains(t.Solucao, StringComparer.CurrentCultureIgnoreCase)
            && s.Dados.Solucao(t.Solucao) is { } x && PavimentoSolidos.CamadasSolidas(x).Count > 0).ToList();
        if (trechos.Count == 0) { motivo = "nenhum trecho das soluções marcadas tem camada com espessura"; return null; }
        if (!PavimentoCommands.Garantir(s, ed) || s.Modelo == null) { motivo = "faixas não lidas (confira C3DPAVIMENTO > Configuração)"; return null; }
        List<string>? surfaces = PavimentoCommands.SurfacesDoTopo(doc, s);
        if (surfaces == null) { motivo = "surface do topo do pavimento não escolhida"; return null; }

        var relogio = System.Diagnostics.Stopwatch.StartNew();
        ed.WriteMessage($"\nCamadas do pavimento: criando os sólidos de {trechos.Count} trecho(s) só para a exportação. Esc cancela.");
        var solidos = new List<AcadDb.ObjectId>();
        bool cancelado = false;
        PavimentoSolidos.Resultado r;
        var novos = new List<AcadDb.ObjectId>();
        var layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
            var antes = new HashSet<AcadDb.ObjectId>(tab.Cast<AcadDb.ObjectId>());
            r = PavimentoSolidos.Gerar(db, tr, s, trechos, surfaces, () => cancelado |= AcadDb.HostApplicationServices.Current.UserBreak(),
                m => ed.WriteMessage(m), solidos);
            if (cancelado) { motivo = "cancelado"; return null; }
            if (solidos.Count == 0) { motivo = r.Avisos.FirstOrDefault() ?? "nenhum sólido gerado"; return null; }
            foreach (AcadDb.ObjectId id in solidos) layers.Add(((AcadDb.Entity)tr.GetObject(id, AcadDb.OpenMode.ForRead)).Layer);
            novos.AddRange(tab.Cast<AcadDb.ObjectId>().Where(id => !antes.Contains(id)));
            tr.Commit();
        }
        foreach (string a in r.Avisos) PluginLog.Aviso(Modulo, "IFC: " + a);
        string resumo = $"Camadas do pavimento: {r.Solidos} sólidos de {r.Trechos} trecho(s), {Estaca.N(r.Volume, "#,##0.00")} m³" +
            (r.Avisos.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, r.Avisos.Take(10).Select(a => "   " + a)) : "");
        PluginLog.Info(Modulo, $"IFC: {r.Solidos} sólidos temporários em {relogio.Elapsed.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s");
        return new Lote(solidos, novos, layers.ToList(), resumo);
    }

    /// <summary>Tira do desenho os solidos da exportacao e os layers que nasceram com eles.</summary>
    public static void Apagar(AcadDb.Database db, Lote lote)
    {
        try
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            foreach (AcadDb.ObjectId id in lote.Solidos)
                if (!id.IsErased) tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true).Erase();
            foreach (AcadDb.ObjectId id in lote.LayersNovos)
            {
                try { if (!id.IsErased && id != db.Clayer) tr.GetObject(id, AcadDb.OpenMode.ForWrite).Erase(); }
                catch (System.Exception ex) { PluginLog.Diag(Modulo, "IFC: layer não apagado: " + ex.Message); }
            }
            tr.Commit();
        }
        catch (System.Exception ex) { PluginLog.Erro(Modulo, "IFC: sólidos temporários não apagados", ex); }
    }
}
