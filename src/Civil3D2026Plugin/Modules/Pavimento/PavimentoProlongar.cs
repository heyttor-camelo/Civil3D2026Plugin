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
    /// Prolongar faixas (pedidos de 22/12/2026): clique na faixa; ao passar o cursor aparece o que ela ganharia (areas
    /// encostadas na ponta, que seguem pela paralela com os raios, e do lado sem meio-fio); depois clique nas areas que
    /// entram (marca/desmarca; com meio-fio entre a area e a faixa so entra clicando) e Enter aplica. Opcao Todas: a lista
    /// automatica da via toda, com confirmacao. Um comando so (U desfaz); trecho lancado numa area que vira faixa passa para a faixa.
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
            var escolha = EscolherProlongamento(doc, s, m);
            if (escolha == null) return;
            if (escolha.Value.Todas)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var (p0, u0, t0) = ProlongarFaixas.Propor(m);
                PluginLog.Info(Modulo, $"Prolongar faixas (Todas): proposta em {sw.ElapsedMilliseconds} ms");
                AplicarProlongar(doc, ed, s, m, p0, u0, t0, confirmar: true);
            }
            else AplicarProlongar(doc, ed, s, m, new List<Prolongamento>(), escolha.Value.Unir, escolha.Value.Pontas, confirmar: false);
        }
        catch (System.Exception ex) { Falha(ex, "prolongar as faixas"); }
        PavSessao.Avisar();
    }

    /// <summary>Clique na faixa e nas areas que entram, com previa ao vivo; nulo = cancelou.</summary>
    private static (bool Todas, List<UniaoBaia> Unir, List<PontaVia> Pontas)? EscolherProlongamento(Document doc, PavSessao s, ModeloPavimento m)
    {
        Editor ed = doc.Editor;
        var cache = new Dictionary<int, List<GanhoFaixa>>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        List<GanhoFaixa> Cands(int f)
        {
            if (cache.TryGetValue(f, out var l)) return l;
            sw.Restart();
            l = ProlongarFaixas.Candidatas(m, f);
            PluginLog.Diag(Modulo, $"Prolongar: candidatas da Faixa {f} ({l.Count}) em {sw.ElapsedMilliseconds} ms");
            return cache[f] = l;
        }
        static Regiao? Juntar(IEnumerable<GanhoFaixa> gs)
        {
            var l = gs.ToList();
            if (l.Count == 0) return null;
            var c = new Clipper2Lib.Paths64();
            foreach (GanhoFaixa g in l) c.AddRange(g.Regiao.Caminhos);
            return new Regiao(Clipper2Lib.Clipper.Union(c, Clipper2Lib.FillRule.NonZero), l[0].Regiao.Ox, l[0].Regiao.Oy);
        }
        // as candidatas de todas as faixas antes (no SL13 sao ~0,1 s por faixa): a previa ao passar o cursor fica imediata
        var tudo = System.Diagnostics.Stopwatch.StartNew();
        foreach (int f in m.NumerosDeFaixa) Cands(f);
        PluginLog.Info(Modulo, $"Prolongar: candidatas de {m.NumerosDeFaixa.Count} faixas em {tudo.ElapsedMilliseconds} ms");
        using var tela = new PavimentoTela(doc, m);
        tela.Extra = (nf, na) =>
        {
            if (nf <= 0) return null;
            var l = Cands(nf).Where(g => !g.ComMeioFio).ToList();
            if (l.Count == 0) return (null, "Nada a prolongar nesta faixa");
            return (Juntar(l), $"Ganharia {Estaca.N(l.Sum(g => g.M2), "0.0")} m² ({string.Join(", ", l.Select(g => g.AreaCodigo))})");
        };
        tela.Modo = PavimentoTela.Fase.Escolha;
        tela.Ligar();
        int faixa = 0;
        while (faixa <= 0)
        {
            var op = new PromptPointOptions("\nClique na faixa a prolongar") { AllowNone = true };
            op.Keywords.Add("Todas");
            PromptPointResult pr = ed.GetPoint(op);
            if (pr.Status == PromptStatus.Keyword) return (true, new(), new());
            if (pr.Status != PromptStatus.OK) return null;
            Pt p = Wcs(ed, pr.Value);
            faixa = m.FaixaEm(p)?.Numero ?? (m.AreaEm(p)?.UnidaAFaixa ?? 0);
            if (faixa <= 0) { ed.WriteMessage("\n  Clique dentro de uma faixa (números na tela)."); continue; }
            if (Cands(faixa).Count == 0) { ed.WriteMessage($"\n  A Faixa {faixa} não tem área encostada."); faixa = 0; }
        }
        var cands = Cands(faixa);
        var marcadas = new HashSet<GanhoFaixa>(cands.Where(g => !g.ComMeioFio));
        void Mostrar()
        {
            tela.Fixas(marcadas.Select(g => g.Regiao), 2);
            tela.Redesenhar();
        }
        tela.Extra = (nf, na) =>
        {
            AreaAParte? a = na > 0 ? m.Areas.FirstOrDefault(x => x.Id == na) : null;
            GanhoFaixa? g = a == null ? null : cands.FirstOrDefault(c => c.AreaCodigo == a.Codigo);
            if (g == null) return na > 0 ? (null, $"Não encosta na Faixa {faixa}") : null;
            string estado = marcadas.Contains(g) ? "marcada, clique desmarca" : "clique marca";
            return (g.Regiao, $"+{Estaca.N(g.M2, "0.0")} m² na Faixa {faixa}{(g.Ponta ? ", pela paralela" : "")}{(g.ComMeioFio ? "\nMeio-fio entre a área e a faixa" : "")}\n{estado}");
        };
        Mostrar();
        while (true)
        {
            var op = new PromptPointOptions($"\nÁreas que entram na Faixa {faixa} (clique marca ou desmarca, Enter aplica)") { AllowNone = true };
            op.Keywords.Add("Limpar");
            PromptPointResult pr = ed.GetPoint(op);
            if (pr.Status == PromptStatus.Keyword) { marcadas.Clear(); Mostrar(); continue; }
            if (pr.Status == PromptStatus.None) break;
            if (pr.Status != PromptStatus.OK) return null;
            Pt p = Wcs(ed, pr.Value);
            AreaAParte? a = m.AreaEm(p);
            GanhoFaixa? g = a == null ? null : cands.FirstOrDefault(c => c.AreaCodigo == a.Codigo);
            if (g == null) { ed.WriteMessage(a == null ? "\n  Clique numa área." : $"\n  A área {a.Codigo} não encosta na Faixa {faixa}."); continue; }
            if (!marcadas.Remove(g)) marcadas.Add(g);
            ed.WriteMessage($"\n  {g.AreaCodigo} {(marcadas.Contains(g) ? "marcada" : "desmarcada")} (+{Estaca.N(g.M2, "0.0")} m²).");
            Mostrar();
        }
        if (marcadas.Count == 0) { ed.WriteMessage("\n  Nada marcado: nada mudou."); return null; }
        return (false, marcadas.Where(g => g.Uniao != null).Select(g => g.Uniao!).ToList(),
            marcadas.Where(g => g.Plano != null).Select(g => g.Plano!).ToList());
    }

    private static void AplicarProlongar(Document doc, Editor ed, PavSessao s, ModeloPavimento m,
        List<Prolongamento> pro, List<UniaoBaia> uni, List<PontaVia> pon, bool confirmar)
    {
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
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
                            var rs = sim.Areas.Where(a => ProlongarFaixas.EhRaio(a, p)
                                && (p.Ganho == null || p.Ganho.Contem(sim.Eixo.PontoLivre(a.Referencia)))).ToList();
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
                ed.WriteMessage($"\n  Área {u.AreaCodigo} ({Estaca.N(u.M2, "0.0")} m²) passa a ser da Faixa {u.Faixa}.");
            if (naArea > 0) ed.WriteMessage($"\n  {naArea} trecho(s) lançado(s) nessas áreas passam para a faixa, com as mesmas estacas.");
            ed.WriteMessage("\n  Os números das faixas ficam; as áreas são renumeradas. U desfaz.");
            if (confirmar)
            {
                var ok = new PromptKeywordOptions("\nAplicar? ") { AllowNone = true };
                ok.Keywords.Add("Aplicar"); ok.Keywords.Add("Cancelar");
                ok.Keywords.Default = "Cancelar";
                PromptResult r = ed.GetKeywords(ok);
                if (r.Status != PromptStatus.OK || r.StringResult != "Aplicar") { ed.WriteMessage("\n  Nada mudou."); return; }
            }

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
                s.Dados.Unioes.RemoveAll(x => m.AreaEm(m.Eixo.PontoLivre(x.Estaca, x.Afast)) is AreaAParte a && a.Codigo == u.AreaCodigo);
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
                AreaAParte? a = m2.AreaEm(m2.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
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
            PluginLog.Info(Modulo, $"Prolongar faixas aplicado: {pro.Count} prolongamentos, {pon.Count} pontas ({raios} raios unidos), {uni.Count} unioes, {mudados.Count} trechos de area para faixa, {redesenhar.Count} redesenhados");
        }
    }
}
