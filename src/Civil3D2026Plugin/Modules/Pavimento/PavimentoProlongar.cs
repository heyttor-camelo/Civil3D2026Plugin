using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

public sealed partial class PavimentoCommands
{
    /// <summary>
    /// Prolongar faixas (pedido de 22/12/2026): a faixa cuja linha de fora acaba antes do pavimento segue pela paralela ao
    /// eixo (divisa no layer PAV-DIVISA) e a baia encostada numa faixa sem meio-fio entre elas passa a ser da faixa. Mostra a
    /// lista, pede confirmacao e faz tudo num comando (U desfaz). Trecho lancado numa area que vira faixa passa para a faixa.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Prolongar, CommandFlags.Modal)]
    public void Prolongar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed) || s.Modelo is not { } m) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (pro, uni, pon) = ProlongarFaixas.Propor(m);
            // pontas da via: simula (as paralelas entram, os raios vao para a faixa vizinha) para listar o que muda de fato
            var raiosSim = new List<AjusteArea>();
            var nRaios = new Dictionary<PontaVia, int>();
            if (pon.Count > 0) ed.WriteMessage("\nConferindo as pontas da via...");
            if (pon.Count > 0 && s.Leitura != null)
            {
                EntradaPavimento e = s.Leitura.Entrada;
                int n0 = e.DivisasManuais.Count;
                var ficam = new List<PontaVia>();
                try
                {
                    foreach (PontaVia p in pon) e.DivisasManuais.AddRange(p.Linhas);
                    if (s.MontarModelo() && s.Modelo is { } sim)
                        foreach (PontaVia p in pon)
                        {
                            double Faixas(ModeloPavimento q) => p.Faixas.Sum(n => q.RegiaoFaixa(n, p.De - 2, p.Ate + 2, false).Area);
                            var rs = sim.Areas.Where(a => ProlongarFaixas.EhRaio(a, p)).ToList();
                            double ganho = Faixas(sim) - Faixas(m) + rs.Sum(a => a.Area.Area);
                            if (ganho < 1) continue;
                            PontaVia q = p with { M2 = ganho };
                            ficam.Add(q); nRaios[q] = rs.Count;
                            raiosSim.AddRange(rs.Select(a => new AjusteArea(a.Referencia.Estaca, a.Referencia.Afast, a.FaixaVizinha)));
                        }
                }
                finally
                {
                    e.DivisasManuais.RemoveRange(n0, e.DivisasManuais.Count - n0);
                    s.MontarModelo();
                }
                pon = ficam;
            }
            PluginLog.Info(Modulo, $"Prolongar faixas: {pro.Count} prolongamentos, {uni.Count} baias e {pon.Count} pontas em {sw.ElapsedMilliseconds} ms");
            if (pro.Count == 0 && uni.Count == 0 && pon.Count == 0)
            {
                ed.WriteMessage("\n  Nada a prolongar: nenhuma faixa acabando antes do pavimento, nenhuma baia sem meio-fio e nenhuma ponta da via fora das faixas.");
                return;
            }
            var codigos = new HashSet<string>(uni.Select(u => u.AreaCodigo).Concat(pro.Select(p => p.AreaCodigo)).Concat(pon.SelectMany(p => p.Areas)));
            // os trechos das areas que mudam, guardados antes: os codigos das areas mudam ao reler
            var alvo = s.Dados.Trechos.Where(t => t.DeArea && codigos.Contains(t.AreaCodigo)).ToList();
            int naArea = alvo.Count;
            ed.WriteMessage("\nProlongar faixas: o que muda");
            foreach (Prolongamento p in pro)
                ed.WriteMessage($"\n  Faixa {p.Faixa}: segue pela paralela de {Estaca.Texto(p.De)} a {Estaca.Texto(p.Ate)}, +{Estaca.N(p.M2, "0.0")} m² (da área {p.AreaCodigo}).");
            foreach (PontaVia p in pon)
                ed.WriteMessage($"\n  {(p.Inicio ? "Início" : "Fim")} da via ({Estaca.Texto(p.De)} a {Estaca.Texto(p.Ate)}): {(p.Faixas.Count == 1 ? "a Faixa " : "as Faixas ")}{string.Join(", ", p.Faixas)} {(p.Faixas.Count == 1 ? "vai" : "vão")} até o fim do pavimento{(nRaios.GetValueOrDefault(p) > 0 ? ", com os raios de esquina" : "")}, +{Estaca.N(p.M2, "0.0")} m² (área {string.Join(", ", p.Areas)}).");
            foreach (UniaoBaia u in uni)
                ed.WriteMessage($"\n  Área {u.AreaCodigo} (baia, {Estaca.N(u.M2, "0.0")} m²) passa a ser da Faixa {u.Faixa}.");
            if (naArea > 0) ed.WriteMessage($"\n  {naArea} trecho(s) lançado(s) nessas áreas passam para a faixa, com as mesmas estacas.");
            ed.WriteMessage("\n  Os números das faixas ficam; as áreas são renumeradas. U desfaz.");
            var ok = new PromptKeywordOptions("\nAplicar? ") { AllowNone = true };
            ok.Keywords.Add("Aplicar"); ok.Keywords.Add("Cancelar");
            ok.Keywords.Default = "Cancelar";
            PromptResult r = ed.GetKeywords(ok);
            if (r.Status != PromptStatus.OK || r.StringResult != "Aplicar") { ed.WriteMessage("\n  Nada mudou."); return; }

            // 1) divisas pela paralela
            var linhas = pro.Select(p => p.Linha).Concat(pon.SelectMany(p => p.Linhas)).ToList();
            if (linhas.Count > 0)
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    string layer = PavConfig.LayerDivisaManual;
                    var lt = (AcadDb.LayerTable)tr.GetObject(doc.Database.LayerTableId, AcadDb.OpenMode.ForRead);
                    if (!lt.Has(layer))
                    {
                        lt.UpgradeOpen();
                        var l = new AcadDb.LayerTableRecord { Name = layer, Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 6), IsPlottable = false };
                        lt.Add(l); tr.AddNewlyCreatedDBObject(l, true);
                    }
                    var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(doc.Database), AcadDb.OpenMode.ForWrite);
                    foreach (List<Pt> linha in linhas)
                    {
                        var pl = new AcadDb.Polyline { Layer = layer };
                        for (int i = 0; i < linha.Count; i++) pl.AddVertexAt(i, new Point2d(linha[i].X, linha[i].Y), 0, 0, 0);
                        ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                    }
                    tr.Commit();
                }
            // 2) baias unidas a faixa
            foreach (UniaoBaia u in uni)
            {
                s.Dados.Unioes.RemoveAll(x => m.AreaEm(m.Eixo.Ponto(x.Estaca, x.Afast)) is AreaAParte a && a.Codigo == u.AreaCodigo);
                s.Dados.Unioes.Add(new AjusteArea(u.Referencia.Estaca, u.Referencia.Afast, u.Faixa));
            }
            // 3) le de novo (as divisas novas entram) e passa para a faixa os trechos de area que viraram faixa
            LayersDeApoio(doc);
            if (!Garantir(s, ed, reler: true) || s.Modelo is not { } m2) { s.Gravar(); return; }
            // 4) nas pontas da via, o que sobrou fora das paralelas (os raios de esquina) vai para a faixa vizinha
            int raios = raiosSim.Count;
            s.Dados.Unioes.AddRange(raiosSim);
            if (raios > 0 && (!s.MontarModelo() || s.Modelo is not { } m3)) { s.Gravar(); return; }
            m2 = s.Modelo!;
            var mudados = new List<PavTrecho>();
            foreach (PavTrecho t in alvo)
            {
                AreaAParte? a = m2.AreaEm(m2.Eixo.Ponto(t.AreaEstaca, t.AreaAfast));
                int faixa = a != null && a.UnidaAFaixa > 0 ? a.UnidaAFaixa
                    : a == null ? (m2.FaixaEm(t.AreaEstaca, t.AreaAfast)?.Numero ?? 0) : 0;
                if (faixa <= 0) continue;
                t.Faixa = faixa;
                t.AreaCodigo = "";
                s.Referenciar(t);
                mudados.Add(t);
            }
            var faixas = new HashSet<int>(pro.Select(p => p.Faixa).Concat(uni.Select(u => u.Faixa)).Concat(pon.SelectMany(p => p.Faixas)));
            var redesenhar = s.Dados.Trechos.Where(t => mudados.Contains(t) || (!t.DeArea && faixas.Contains(t.Faixa))).ToList();
            s.Gravar();
            if (redesenhar.Count > 0) Redesenhar(doc, s, redesenhar);
            ed.WriteMessage($"\n  {pro.Count + pon.Count} prolongamento(s), {uni.Count} baia(s) unida(s), {mudados.Count} trecho(s) passaram para a faixa. U desfaz.");
            PluginLog.Info(Modulo, $"Prolongar faixas aplicado: {pro.Count} prolongamentos, {pon.Count} pontas ({raios} raios unidos), {uni.Count} baias, {mudados.Count} trechos de area para faixa, {redesenhar.Count} redesenhados");
        }
        catch (System.Exception ex) { Falha(ex, "prolongar as faixas"); }
        PavSessao.Avisar();
    }
}
