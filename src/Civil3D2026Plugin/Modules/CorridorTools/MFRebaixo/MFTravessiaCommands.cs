using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// Travessia elevada / semi-elevada (lombofaixa) entre dois rebaixos de meio-fio frente a frente.
///
/// - Plato = plataforma (faixa) + rampa dos carros de cada lado, de borda a borda da pista, sobre
///   a superficie de topo do corredor; solido 3D com Property Set C3D_TRAVESSIA.
/// - Sarjeta livre com tampa de concreto por cima, no nivel do plato (a agua passa por baixo).
/// - Planta: plato e rampas em cinza, faixa zebrada e triangulos brancos nas rampas.
/// - Semi-elevada: os dois rebaixos vao para o eixo da travessia e a altura final deles passa a
///   deixar o topo do meio-fio no nivel do plato. Elevada: plato no nivel da calcada, rebaixos ficam.
/// </summary>
public sealed partial class MFTravessiaCommands
{
    /// <summary>Rebaixo escolhido no painel antes de chamar o comando (nome do Transition Set).</summary>
    internal static string? PreSelectedSet;

    private const string Mod = "MFTRAVESSIA";

    [CommandMethod(C3DCommands.Corridor.MfTravessia, CommandFlags.Modal)]
    public void Criar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        string? pre = PreSelectedSet;
        PreSelectedSet = null;

        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Lap(string what)
            {
                PluginLog.Diag(Mod, $"tempo: {what} {clock.ElapsedMilliseconds} ms");
                clock.Restart();
            }
            // Rebaixos lancados sem Rebuild (modo manual): a travessia le o meio-fio pronto (2.126.0).
            if (!MFRebaixoCommands.OfferFinalizeBefore(doc, "A travessia"))
                return;
            List<RebaixoInfo> items = MFRebaixoData.ReadAll(db);
            Lap("ler rebaixos");
            if (items.Count < 2)
            {
                ed.WriteMessage("\nA travessia liga dois rebaixos: lance os rebaixos dos dois lados da rua primeiro (MFREBAIXO).\n");
                return;
            }

            // O Heyvid quer clicar nos dois rebaixos (11/11/2026): nada de escolha automatica.
            _ = pre;
            // Superficie de topo primeiro (pedido do Heyvid): a escolha fica como padrao.
            MFRebaixoSettings settings = MFRebaixoSettingsStore.Load();
            if (!MFTravessia.Surfaces(db).Any(x => x.Name.Equals(settings.TravessiaSuperficie, StringComparison.OrdinalIgnoreCase)))
            {
                string? chosen = AskSurface(ed, db, settings.TravessiaSuperficie);
                if (chosen is null)
                    return;
                settings.TravessiaSuperficie = chosen;
                MFRebaixoSettingsStore.Save(settings);
            }
            ed.WriteMessage($"\nSuperficie de topo: {(settings.TravessiaSuperficie.Length > 0 ? settings.TravessiaSuperficie : "automatica (a de topo do corredor)")}.");

            // Opcao Cruzamento (2.145.0): um clique no meio da intersecao faz o cruzamento inteiro.
            RebaixoInfo? a = PickRebaixo(ed, items, "\nClique no primeiro rebaixo ou [Cruzamento]: ", null, "Cruzamento");
            if (a == CrossingChosen)
            {
                RunCrossing(doc, items, settings, Lap);
                return;
            }
            if (a is null)
                return;
            ed.WriteMessage($"\nPrimeiro rebaixo: {Describe(a)}");

            RebaixoInfo? b = PickRebaixo(ed, items.Where(r => r != a).ToList(), "\nClique no rebaixo do outro lado da rua: ", null);
            if (b is null)
                return;
            ed.WriteMessage($"\nSegundo rebaixo: {Describe(b)}");

            TravessiaParams p = ParamsFrom(settings);
            // Desalinhamento dos dois rebaixos ao longo da pista: acima de 0,30 m a travessia sai esconsa
            // (pedido do Heyvid, 12/11/2026); a forma (perpendicular, obliqua...) e perguntada (2.166.0).
            double desal = Misalignment(a, b);
            p.Esconsa = desal > 0.30;
            if (desal > 0.30)
            {
                // 2.166.0 (pedido do Heyvid): a forma e perguntada aqui, com a ultima escolha como padrao.
                p.Forma = settings.TravessiaForma is >= 0 and <= 3 ? (TravessiaForma)settings.TravessiaForma
                    : settings.TravessiaRampasPerpendiculares ? TravessiaForma.Mista : TravessiaForma.Obliqua;
                ed.WriteMessage($"\nOs rebaixos estao desalinhados {MFTravessia.N(desal)} m ao longo da pista.");
                if (AskForma(ed, p) is not TravessiaForma forma)
                    return;
                p.Forma = forma;
            }
            if (!AskParams(ed, db, a, b, p))
                return;
            SaveParams(settings, p);
            if (desal > 0.30)
            {
                settings.TravessiaForma = (int)p.Forma;
                MFRebaixoSettingsStore.Save(settings);
            }

            // Eixo: no meio dos dois rebaixos. Reta: estaca do meio na baseline de cada um (os rebaixos
            // vao para o eixo). Esconsa: cada lado fica no centro do proprio rebaixo e o eixo inclina.
            Point3d ca = Center(a), cb = Center(b);
            Point3d mid = new((ca.X + cb.X) / 2.0, (ca.Y + cb.Y) / 2.0, 0);
            double stA = p.Esconsa ? StationOrMiddle(db, a, ca) : StationOrMiddle(db, a, mid);
            double stB = p.Esconsa ? StationOrMiddle(db, b, cb) : StationOrMiddle(db, b, mid);

            var (side1, side2, geo, roadInfo) = Compute(db, a, b, stA, stB, p);
            Lap("meio-fio, superficie e geometria");

            // Mudancas nos rebaixos. Semi-elevada: a altura livre final (do fundo da sarjeta ao topo do
            // meio-fio) e a informada; a lombofaixa chega no topo do meio-fio que resultar (12/11/2026).
            var plan = new List<(RebaixoInfo R, double S1, double S2, double H, string Text)>();
            foreach ((RebaixoInfo r, double st) in new[] { (a, stA), (b, stB) })
            {
                var item = PlanFor(r, st, p, geo.Notes);
                if (item is not null)
                    plan.Add(item.Value);
            }
            // Confirmacao (regra do Heyvid: acao que mexe em varias pecas explica o que muda e como desfazer).
            ed.WriteMessage($"\n\nTravessia {p.TipoTexto} entre {a.Label} e {b.Label}:");
            ed.WriteMessage($"\n  plataforma {MFTravessia.N(p.Plataforma)} m + rampas de {MFTravessia.N(p.Rampa)} m, {MFTravessia.N(geo.WidthAtAxis)} m de borda a borda" + (p.Forma == TravessiaForma.Perpendicular ? ", perpendicular a pista cobrindo os dois rebaixos" : p.Esconsa ? $", {p.FormaTexto} ({MFTravessia.N(geo.SkewDeg, "0.0")} graus)" : ""));
            ed.WriteMessage($"\n  topo do meio-fio (onde a lombofaixa chega): {a.Label} elevacao {MFTravessia.N(geo.CurbTopA, "0.000")}, plato {MFTravessia.Cm(geo.HeightA)} sobre a pista; {b.Label} elevacao {MFTravessia.N(geo.CurbTopB, "0.000")}, plato {MFTravessia.Cm(geo.HeightB)} sobre a pista");
            ed.WriteMessage($"\n  {geo.RoadSource}");
            ed.WriteMessage($"\n  sarjeta: {p.CoberturaTexto}{(p.Tampa ? ", nos dois lados" : "")}");
            if (p.Vigas)
                ed.WriteMessage($"\n  vigas baldrame {MFTravessia.Cm(p.VigaLargura)} x {MFTravessia.Cm(p.VigaAltura)} {p.VigaPosicaoTexto}, nas duas pontas, de borda a borda da pista");
            foreach (string note in geo.Notes)
                ed.WriteMessage("\n  " + note);
            if (plan.Count == 0)
                ed.WriteMessage("\n  Rebaixos: nada muda.");
            foreach (var item in plan)
                ed.WriteMessage("\n  Muda no corredor: " + item.Text);
            if (p.Tipo == TravessiaTipo.Elevada)
                ed.WriteMessage("\n  Elevada: o plato fica no nivel da calcada e os rebaixos nao sao mexidos (podem ser removidos no painel).");
            ed.WriteMessage($"\n  Desenha: solido do plato (layer {settings.TravessiaLayer}-3D), grelha/tampa (-GRELHA / -TAMPA), vigas (-VIGA), hachura, faixa e triangulos ({settings.TravessiaLayer}, -SINALIZACAO).");
            ed.WriteMessage("\n  Para desfazer: U (ou Ctrl+Z) logo em seguida.");

            var confirm = new PromptKeywordOptions("\nCriar a travessia? [Sim/Nao]", "Sim Nao") { AllowNone = true };
            confirm.Keywords.Default = "Sim";
            PromptResult ok = ed.GetKeywords(confirm);
            if (ok.Status == PromptStatus.Cancel || (ok.Status == PromptStatus.OK && ok.StringResult == "Nao"))
            {
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }

            // 1) Rebaixos: remove todos com um Rebuild so (antes era um por rebaixo) e aplica de novo.
            List<string> reapplyNotes = ReapplyAll(db, ed, plan.Select(x => (x.R, x.S1, x.S2, x.H)).ToList());
            foreach (string w in reapplyNotes)
                ed.WriteMessage("\n  " + w);
            if (plan.Count > 0)
                Lap("reaplicar rebaixos");
            // 2) Desenho (o meio-fio e a pista nao dependem do REB; relido so se os rebaixos mudaram).
            if (plan.Count > 0)
                (side1, side2, geo, roadInfo) = Compute(db, a, b, stA, stB, p);
            var data = new MFTravessia.Stored
            {
                Id = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant(),
                Params = p,
                Origin = mid,
                CorridorA = side1.CorridorHandle,
                BaselineA = side1.BaselineKey,
                SubassemblyA = side1.SubassemblyName,
                LeftA = side1.Left,
                LabelA = a.Label,
                CorridorB = side2.CorridorHandle,
                BaselineB = side2.BaselineKey,
                SubassemblyB = side2.SubassemblyName,
                LeftB = side2.Left,
                LabelB = b.Label,
                AnchorA = p.Esconsa ? ca : null,
                AnchorB = p.Esconsa ? cb : null
            };
            int count;
            List<string> notes;
            try
            {
                (count, notes) = MFTravessia.Draw(db, geo, data, settings);
                Lap("desenho (solidos e hachuras)");
            }
            catch (System.Exception ex) when (plan.Count > 0)
            {
                // Os rebaixos ja foram mexidos: dizer isso, senao parece que nada mudou.
                throw new InvalidOperationException($"{ex.Message} Os rebaixos ja tinham sido reaplicados ({string.Join("; ", plan.Select(x => x.R.Label))}): use U para voltar como estavam.", ex);
            }
            notes.AddRange(reapplyNotes);
            notes.AddRange(geo.Notes.Where(x => x.Contains("meio-fio", StringComparison.OrdinalIgnoreCase) && x.Contains("lombofaixa", StringComparison.OrdinalIgnoreCase)));
            string fim = $"Travessia {data.Id} ({p.TipoTexto}, {a.Label}-{b.Label}): {count} objeto(s) desenhado(s); {string.Join("; ", notes)}.";
            string gravado = MFTravessia.Summary(db, data.Id);
            Lap("conferencia do gravado");
            ed.WriteMessage("\n" + fim + "\n" + gravado + "\n");
            PluginLog.Info(Mod, fim + " " + roadInfo + " " + gravado);
            ed.UpdateScreen();
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "MFTRAVESSIA: " + ex.Message, ex);
            ed.WriteMessage("\nTravessia nao criada: " + ex.Message + "\n");
        }
    }

    [CommandMethod(C3DCommands.Corridor.MfTravessiaRefazer, CommandFlags.Modal)]
    public void Refazer()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        try
        {
            List<(AcadDb.ObjectId Id, MFTravessia.Stored Data)> all = MFTravessia.FindAll(db);
            if (all.Count == 0)
            {
                ed.WriteMessage("\nNenhuma travessia (MFTRAVESSIA) no desenho.\n");
                return;
            }
            if (!MFRebaixoCommands.OfferFinalizeBefore(doc, "Refazer a travessia"))
            {
                ed.WriteMessage("\nCancelado. Nada mudou.\n");
                return;
            }

            var mode = new PromptKeywordOptions($"\n{all.Count} travessia(s) no desenho. Refazer [Todas/Selecionar]", "Todas Selecionar") { AllowNone = true };
            mode.Keywords.Default = "Todas";
            PromptResult mr = ed.GetKeywords(mode);
            if (mr.Status == PromptStatus.Cancel)
                return;
            if (mr.Status == PromptStatus.OK && mr.StringResult == "Selecionar")
            {
                PromptSelectionResult sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSelecione partes das travessias: " });
                if (sel.Status != PromptStatus.OK)
                    return;
                var ids = new HashSet<string>();
                using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (AcadDb.ObjectId oid in sel.Value.GetObjectIds())
                    {
                        if (tr.GetObject(oid, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e)
                            continue;
                        (string Id, string Part)? part = MFTravessia.PartOf(e);
                        if (part is not null)
                            ids.Add(part.Value.Id);
                    }
                    tr.Commit();
                }
                all = all.Where(x => ids.Contains(x.Data.Id)).ToList();
            }

            MFRebaixoSettings settings = MFRebaixoSettingsStore.Load();
            List<RebaixoInfo> rebaixos = MFRebaixoData.ReadAll(db);

            // 2.123.0 (pedido do Heyvid em 17/11/2026: "a altura nos pontos de rampa"): rebaixo que nao cobre a
            // plataforma da semi-elevada (o meio-fio sobe nas pontas e fica acima da lombofaixa/grelha) ou com altura
            // diferente da lombofaixa e acertado antes de redesenhar, com confirmacao (U desfaz). Rebaixo de duas
            // travessias (cruzamento) cobre as duas plataformas.
            var need = new Dictionary<string, (RebaixoInfo R, double S1, double S2, double H)>(StringComparer.OrdinalIgnoreCase);
            foreach ((_, MFTravessia.Stored d) in all.GroupBy(x => x.Data.Id).Select(g => g.First()))
            {
                // Braco de cruzamento pelos cliques: a estaca e a da borda clicada, nao o meio de uma plataforma.
                if (d.Params.Tipo != TravessiaTipo.SemiElevada || d.Params.BordaClicada)
                    continue;
                foreach ((string corridor, string baseline, bool left, Point3d? anchor) in new[] { (d.CorridorA, d.BaselineA, d.LeftA, d.AnchorA), (d.CorridorB, d.BaselineB, d.LeftB, d.AnchorB) })
                {
                    AcadDb.ObjectId cid = CorridorId(db, corridor);
                    if (cid.IsNull || Station(db, cid, baseline, anchor ?? d.Origin) is not double st)
                        continue;
                    RebaixoInfo? r = RebaixoAt(rebaixos, cid, baseline, left, st);
                    if (r is null)
                        continue;
                    double half = (d.Params.Plataforma / 2.0) + 0.10;
                    (RebaixoInfo R, double S1, double S2, double H) cur = need.TryGetValue(r.SetName, out var x) ? x : (r, r.S1, r.S2, r.TargetFinal ?? d.Params.Altura);
                    cur.S1 = Math.Min(cur.S1, st - half);
                    cur.S2 = Math.Max(cur.S2, st + half);
                    cur.H = d.Params.Altura;
                    need[r.SetName] = cur;
                }
            }
            var fit = need.Values.Where(v => v.S1 < v.R.S1 - 0.02 || v.S2 > v.R.S2 + 0.02 || Math.Abs(v.H - (v.R.TargetFinal ?? v.H)) > 0.005).ToList();
            if (fit.Count > 0)
            {
                ed.WriteMessage($"\n{fit.Count} rebaixo(s) nao cobrem a plataforma da lombofaixa ou estao em outra altura (o meio-fio sobe nas pontas da plataforma):");
                foreach (var v in fit)
                    ed.WriteMessage($"\n  {v.R.Label}: trecho rebaixado {Num(v.R.S1)}-{Num(v.R.S2)} -> {Num(v.S1)}-{Num(v.S2)}, altura final {(v.R.TargetFinal is double tf ? MFTravessia.Cm(tf) : "?")} -> {MFTravessia.Cm(v.H)}");
                var ask = new PromptKeywordOptions("\nAcertar esses rebaixos antes de redesenhar? (U desfaz) [Sim/Nao]", "Sim Nao") { AllowNone = true };
                ask.Keywords.Default = "Sim";
                PromptResult ar = ed.GetKeywords(ask);
                if (ar.Status == PromptStatus.Cancel)
                    return;
                if (ar.Status != PromptStatus.OK || ar.StringResult == "Sim")
                {
                    foreach (string w in ReapplyAll(db, ed, fit.Select(v => (v.R, v.S1, v.S2, v.H)).ToList()))
                        ed.WriteMessage("\n" + w);
                    rebaixos = MFRebaixoData.ReadAll(db);
                    PluginLog.Info(Mod, "MFTRAVESSIAREFAZER: rebaixos acertados a plataforma: " + string.Join("; ", fit.Select(v => $"{v.R.Label} {Num(v.S1)}-{Num(v.S2)} h {MFTravessia.Cm(v.H)}")));
                }
            }
            int ok = 0, fail = 0;
            foreach ((_, MFTravessia.Stored d) in all)
            {
                try
                {
                    if (d.Params.BordaClicada)
                    {
                        // Braco do cruzamento pelos cliques: mesmo calculo do cruzamento (borda clicada, faixa reta).
                        TravessiaGeometry cg = MFTravessia.GeometryFor(db, d, rebaixos, out string cRoad);
                        (int cCount, List<string> cNotes) = MFTravessia.Draw(db, cg, d, settings);
                        ok++;
                        string cLine = $"Travessia {d.Id} ({d.LabelA}-{d.LabelB}, braco de cruzamento) refeita: {cCount} objeto(s). {cRoad}";
                        ed.WriteMessage("\n" + cLine);
                        PluginLog.Info(Mod, cLine + " " + string.Join("; ", cNotes));
                        continue;
                    }
                    AcadDb.ObjectId ca = CorridorId(db, d.CorridorA), cb = CorridorId(db, d.CorridorB);
                    if (ca.IsNull || cb.IsNull)
                        throw new InvalidOperationException("corredor nao existe mais");
                    double stA = Station(db, ca, d.BaselineA, d.AnchorA ?? d.Origin) ?? throw new InvalidOperationException($"eixo fora da baseline de {d.LabelA}");
                    double stB = Station(db, cb, d.BaselineB, d.AnchorB ?? d.Origin) ?? throw new InvalidOperationException($"eixo fora da baseline de {d.LabelB}");
                    double span = (d.Params.Plataforma / 2.0) + d.Params.Rampa + 4.0;
                    TravessiaSide s1 = MFTravessia.ReadSide(db, ca, d.BaselineA, d.SubassemblyA, d.LeftA, d.LabelA, d.Origin, stA, stA - span, stA + span);
                    TravessiaSide s2 = MFTravessia.ReadSide(db, cb, d.BaselineB, d.SubassemblyB, d.LeftB, d.LabelB, d.Origin, stB, stB - span, stB + span);
                    RebaixoInfo? ra = RebaixoAt(rebaixos, ca, d.BaselineA, d.LeftA, stA);
                    RebaixoInfo? rb = RebaixoAt(rebaixos, cb, d.BaselineB, d.LeftB, stB);
                    Func<double, double, double?> road = MFTravessia.RoadSurface(db, new[] { ca, cb }, d.Params.Superficie, out string roadInfo);
                    TravessiaGeometry geo = MFTravessia.Build(s1, s2, d.Params, road, ra?.NormalHeight, rb?.NormalHeight, ra?.FinalHeight, rb?.FinalHeight, d.UnionId.Length > 0 ? d.OuterSign : 0);
                    (int count, List<string> notes) = MFTravessia.Draw(db, geo, d, settings);
                    ok++;
                    string line = $"Travessia {d.Id} ({d.LabelA}-{d.LabelB}) refeita: {count} objeto(s). {roadInfo} {MFTravessia.Summary(db, d.Id)}";
                    if (d.Params.Tipo == TravessiaTipo.SemiElevada)
                    {
                        // Mesma conta do MFTRAVESSIA: topo do meio-fio no eixo x nivel do plato na borda da pista.
                        foreach ((RebaixoInfo? r, TravessiaSide s, double st, double desired, string label) in new (RebaixoInfo?, TravessiaSide, double, double, string)[]
                        {
                            (ra, s1, stA, MFTravessia.At(s1.Samples, stA).Edge.Z + geo.HeightA, d.LabelA),
                            (rb, s2, stB, MFTravessia.At(s2.Samples, stB).Edge.Z + geo.HeightB, d.LabelB)
                        })
                        {
                            if (r is null)
                                line += $" AVISO: nao ha rebaixo no eixo em {label}.";
                            else if (MFTravessia.At(s.Samples, st).Top is double top && Math.Abs(top - desired) > 0.01)
                                line += $" AVISO: o topo do meio-fio de {r.Label} esta {MFTravessia.Cm(top - desired)} do nivel do plato (rode MFTRAVESSIA de novo para acertar).";
                        }
                    }
                    ed.WriteMessage("\n" + line);
                    PluginLog.Info(Mod, line + " " + string.Join("; ", notes));
                }
                catch (System.Exception ex)
                {
                    fail++;
                    ed.WriteMessage($"\nTravessia {d.Id} ({d.LabelA}-{d.LabelB}) nao refeita: {ex.Message}");
                    PluginLog.Aviso(Mod, $"Travessia {d.Id} nao refeita: {ex.Message}");
                }
            }
            ed.WriteMessage($"\n{ok} travessia(s) refeita(s){(fail > 0 ? $", {fail} com erro" : "")}.\n");
            // Unioes de cruzamento (MFTRAVESSIAUNIR) das travessias refeitas.
            MFTravessia.RedoUnions(db, ed, all.Select(x => x.Data.UnionId).Where(u => u.Length > 0).Distinct().ToList());
            ed.UpdateScreen();
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "MFTRAVESSIAREFAZER: " + ex.Message, ex);
            ed.WriteMessage("\nErro: " + ex.Message + "\n");
        }
    }

    // ------------------------------------------------------------------

    private static (TravessiaSide A, TravessiaSide B, TravessiaGeometry Geo, string RoadInfo) Compute(
        AcadDb.Database db, RebaixoInfo a, RebaixoInfo b, double stA, double stB, TravessiaParams p, Point3d? unionCenter = null,
        (double S1, double S2)? lowA = null, (double S1, double S2)? lowB = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        double span = (p.Plataforma / 2.0) + p.Rampa + 4.0;
        TravessiaSide s1 = MFTravessia.ReadSide(db, a, stA, stA - span, stA + span);
        TravessiaSide s2 = MFTravessia.ReadSide(db, b, stB, stB - span, stB + span);
        PluginLog.Diag(Mod, $"tempo: ler meio-fio dos dois lados {sw.ElapsedMilliseconds} ms");
        sw.Restart();
        PluginLog.Diag(Mod, $"{a.Label}: {s1.Samples.Count} secoes do meio-fio em {Num(stA - span)}-{Num(stA + span)}; {b.Label}: {s2.Samples.Count} secoes em {Num(stB - span)}-{Num(stB + span)}");
        Func<double, double, double?> road = MFTravessia.RoadSurface(db, new[] { a.CorridorId, b.CorridorId }, p.Superficie, out string roadInfo);
        // Semi-elevada: o topo do meio-fio fica no fundo da sarjeta + altura livre final (a que o comando aplica).
        TravessiaGeometry geo = MFTravessia.Build(s1, s2, p, road, a.NormalHeight, b.NormalHeight, p.Altura, p.Altura, 0, unionCenter, lowA, lowB);
        PluginLog.Diag(Mod, $"tempo: superficie e geometria {sw.ElapsedMilliseconds} ms");
        return (s1, s2, geo, roadInfo);
    }

    /// <summary>
    /// Remove os rebaixos com um Rebuild so por corredor (no ultimo de cada um) e lanca de novo cada um
    /// (mesmo caminho do painel); se um falhar, o antigo dele volta.
    /// </summary>
    private static List<string> ReapplyAll(AcadDb.Database db, Editor ed, List<(RebaixoInfo R, double S1, double S2, double H)> items)
    {
        var warnings = new List<string>();
        if (items.Count == 0)
            return warnings;
        var old = items.Select(x => (x.R, OldH: x.R.FinalHeight ?? x.H)).ToList();
        // A travessia desenha em cima do meio-fio pronto: Rebuild mesmo no modo manual (2.126.0).
        using IDisposable rebuild = MFRebaixoCommands.ForceRebuildScope();
        for (int i = 0; i < items.Count; i++)
        {
            bool lastOfCorridor = !items.Skip(i + 1).Any(x => x.R.CorridorId == items[i].R.CorridorId);
            MFRebaixoData.Remove(db, items[i].R, rebuild: lastOfCorridor);
        }
        var errors = new List<string>();
        for (int i = 0; i < items.Count; i++)
        {
            (RebaixoInfo r, double s1, double s2, double h) = items[i];
            // Tentativas: o trecho pedido; o comprimento original no mesmo centro; o rebaixo antigo.
            double mid = (s1 + s2) / 2.0, len0 = r.LoweredLength;
            var tries = new List<(double A, double B, double H, string What)> { (s1, s2, h, "") };
            if (Math.Abs((s2 - s1) - len0) > 0.02)
                tries.Add((mid - (len0 / 2.0), mid + (len0 / 2.0), h, "com o comprimento original"));
            tries.Add((r.S1, r.S2, old[i].OldH, "o rebaixo antigo foi mantido"));
            string? firstError = null;
            foreach ((double ta, double tb, double th, string what) in tries)
            {
                try
                {
                    MFRebaixoCommands.ApplyFromPanel(db, ed, r.CorridorId, r.BaselineKey, r.RegionName, r.Left, ta, tb, th, MFRebaixoData.CommentFor(r), r.EntrySlopeArg, r.ExitSlopeArg);
                    PluginLog.Info(Mod, $"{r.Label} reaplicado: {Num(ta)}-{Num(tb)}, altura livre final {MFTravessia.Cm(th)}" + (what.Length > 0 ? $" ({what})." : "."));
                    if (firstError is not null)
                        warnings.Add($"AVISO {r.Label}: {firstError} Ficou {what} ({Num(ta)}-{Num(tb)}).");
                    firstError = null;
                    break;
                }
                catch (System.Exception ex)
                {
                    firstError ??= ex.Message;
                }
            }
            if (firstError is not null)
                errors.Add($"{r.Label}: {firstError} (o rebaixo antigo tambem nao voltou; use U para desfazer)");
        }
        if (errors.Count > 0)
            throw new InvalidOperationException(string.Join(" ", errors));
        return warnings;
    }

    /// <summary>Remove e lanca de novo o rebaixo (mesmo caminho do painel); se falhar, volta o antigo.</summary>
    private static void Reapply(AcadDb.Database db, Editor ed, RebaixoInfo r, double s1, double s2, double h)
    {
        double oldH = r.FinalHeight ?? h;
        MFRebaixoData.Remove(db, r, rebuild: true);
        try
        {
            MFRebaixoCommands.ApplyFromPanel(db, ed, r.CorridorId, r.BaselineKey, r.RegionName, r.Left, s1, s2, h, MFRebaixoData.CommentFor(r), r.EntrySlopeArg, r.ExitSlopeArg);
            PluginLog.Info(Mod, $"{r.Label} reaplicado: {Num(s1)}-{Num(s2)}, altura final {MFTravessia.Cm(h)}.");
        }
        catch (System.Exception ex)
        {
            try
            {
                MFRebaixoCommands.ApplyFromPanel(db, ed, r.CorridorId, r.BaselineKey, r.RegionName, r.Left, r.S1, r.S2, oldH, MFRebaixoData.CommentFor(r), r.EntrySlopeArg, r.ExitSlopeArg);
            }
            catch
            {
                throw new InvalidOperationException($"{r.Label}: {ex.Message} (o rebaixo antigo tambem nao voltou; use U para desfazer)");
            }
            throw new InvalidOperationException($"{r.Label}: {ex.Message} (o rebaixo antigo foi mantido)");
        }
    }

    private static TravessiaParams ParamsFrom(MFRebaixoSettings settings) => new()
    {
        Tipo = settings.TravessiaTipo == 1 ? TravessiaTipo.Elevada : TravessiaTipo.SemiElevada,
        Altura = settings.TravessiaAltura,
        Plataforma = settings.TravessiaPlataforma,
        Rampa = settings.TravessiaRampa,
        Tampa = settings.TravessiaTampa,
        TampaEspessura = settings.TravessiaTampaEspessura,
        Centralizar = settings.TravessiaCentralizar,
        Superficie = settings.TravessiaSuperficie,
        Cobertura = settings.TravessiaCobertura,
        GrelhaEspessura = settings.TravessiaGrelhaEspessura,
        GrelhaBarra = settings.TravessiaGrelhaBarra,
        GrelhaVao = settings.TravessiaGrelhaVao,
        GrelhaExtensao = settings.TravessiaGrelhaExtensao,
        GrelhaFolgaMF = settings.TravessiaGrelhaFolgaMF,
        RampasPerpendiculares = settings.TravessiaRampasPerpendiculares,
        Vigas = settings.TravessiaVigas,
        VigaLargura = settings.TravessiaVigaLargura,
        VigaAltura = settings.TravessiaVigaAltura,
        VigaEnterrada = settings.TravessiaVigaEnterrada,
        VigaRecuo = settings.TravessiaVigaRecuo
    };

    private static void SaveParams(MFRebaixoSettings settings, TravessiaParams p)
    {
        settings.TravessiaSuperficie = p.Superficie;
        settings.TravessiaTipo = (int)p.Tipo;
        settings.TravessiaAltura = p.Altura;
        settings.TravessiaPlataforma = p.Plataforma;
        settings.TravessiaRampa = p.Rampa;
        settings.TravessiaTampa = p.Tampa;
        settings.TravessiaTampaEspessura = p.TampaEspessura;
        settings.TravessiaCentralizar = p.Centralizar;
        settings.TravessiaCobertura = p.Cobertura;
        settings.TravessiaGrelhaEspessura = p.GrelhaEspessura;
        settings.TravessiaGrelhaBarra = p.GrelhaBarra;
        settings.TravessiaGrelhaVao = p.GrelhaVao;
        settings.TravessiaGrelhaExtensao = p.GrelhaExtensao;
        settings.TravessiaGrelhaFolgaMF = p.GrelhaFolgaMF;
        settings.TravessiaRampasPerpendiculares = p.RampasPerpendiculares;
        settings.TravessiaVigas = p.Vigas;
        settings.TravessiaVigaLargura = p.VigaLargura;
        settings.TravessiaVigaAltura = p.VigaAltura;
        settings.TravessiaVigaEnterrada = p.VigaEnterrada;
        settings.TravessiaVigaRecuo = p.VigaRecuo;
        MFRebaixoSettingsStore.Save(settings);
    }

    /// <summary>
    /// O que muda num rebaixo para a travessia com eixo na estaca st: trecho rebaixado (centralizar) e altura
    /// livre final (semi-elevada). null = nada muda.
    /// </summary>
    private static (RebaixoInfo R, double S1, double S2, double H, string Text)? PlanFor(RebaixoInfo r, double st, TravessiaParams p, List<string> notes)
    {
        double s1 = r.S1, s2 = r.S2;
        if (p.Centralizar && p.Tipo == TravessiaTipo.SemiElevada)
        {
            // Trecho rebaixado pelo menos do tamanho da plataforma: o meio-fio fica rente a
            // lombofaixa e a grelha na plataforma inteira (encontro conferido em 12/11/2026).
            double len = Math.Max(r.LoweredLength, p.Plataforma + 0.20); // 10 cm de folga em cada ponta
            s1 = st - (len / 2.0);
            s2 = st + (len / 2.0);
        }
        double h = r.FinalHeight ?? p.Altura;
        var changes = new List<string>();
        if (Math.Abs(s1 - r.S1) > 0.02 || Math.Abs(s2 - r.S2) > 0.02)
            changes.Add($"trecho rebaixado {Num(r.S1)}-{Num(r.S2)} -> {Num(s1)}-{Num(s2)}");
        if (p.Tipo == TravessiaTipo.SemiElevada)
        {
            if (r.FinalHeight is not double cur || Math.Abs(cur - p.Altura) > 0.005)
                changes.Add($"altura livre final {(r.FinalHeight is double c ? MFTravessia.Cm(c) : "?")} -> {MFTravessia.Cm(p.Altura)}");
            h = p.Altura;
            if (r.NormalHeight is double normal && p.Altura > normal + 0.005)
                notes.Add($"AVISO {r.Label}: altura livre {MFTravessia.Cm(p.Altura)} acima da altura normal do meio-fio ({MFTravessia.Cm(normal)}): o meio-fio sobe no trecho.");
        }
        return changes.Count > 0 ? (r, s1, s2, h, $"{r.Label}: " + string.Join(", ", changes)) : null;
    }

    private static bool AskParams(Editor ed, AcadDb.Database db, RebaixoInfo a, RebaixoInfo b, TravessiaParams p) =>
        AskParams(ed, db, $"Travessia {a.Label}-{b.Label}", p);

    /// <summary>Medidas da travessia; clicks = cruzamento pelos cliques (sem plataforma, centralizar e esconsa: a borda e a clicada).</summary>
    private static bool AskParams(Editor ed, AcadDb.Database db, string title, TravessiaParams p, bool clicks = false)
    {
        while (true)
        {
            string alt = p.Tipo == TravessiaTipo.Elevada ? "ate o topo do meio-fio normal" : "altura livre do meio-fio " + MFTravessia.Cm(p.Altura) + " (lombofaixa ate o topo dele)";
            string msg = $"\n{title}: {p.TipoTexto}, {alt}, {(clicks ? "" : $"plataforma {MFTravessia.N(p.Plataforma)} m, ")}rampas {MFTravessia.N(p.Rampa)} m, " +
                         $"sarjeta {p.CoberturaTexto}, vigas {(p.Vigas ? $"{MFTravessia.Cm(p.VigaLargura)} x {MFTravessia.Cm(p.VigaAltura)} {p.VigaPosicaoTexto}" : "nao")}, {(clicks ? "" : $"centralizar rebaixos {(p.Centralizar ? "sim" : "nao")}, ")}" +
                         $"superficie {(p.Superficie.Length > 0 ? p.Superficie : "automatica")}." +
                         (clicks ? "\nMudar algo ou Enter para seguir [Tipo/Altura/Rampa/cObertura/Vigas/sUperficie/Seguir]"
                                 : "\nMudar algo ou Enter para seguir [Tipo/Altura/Plataforma/Rampa/cObertura/Vigas/Centralizar/Forma/sUperficie/Seguir]");
            if (!clicks)
                msg = msg.Replace("superficie ", $"forma {p.FormaTexto}, superficie ");
            var opt = new PromptKeywordOptions(msg, clicks ? "Tipo Altura Rampa cObertura Vigas sUperficie Seguir" : "Tipo Altura Plataforma Rampa cObertura Vigas Centralizar Forma sUperficie Seguir") { AllowNone = true };
            opt.Keywords.Default = "Seguir";
            PromptResult r = ed.GetKeywords(opt);
            if (r.Status == PromptStatus.Cancel)
                return false;
            string k = r.Status == PromptStatus.OK ? r.StringResult : "Seguir";
            switch (k)
            {
                case "Seguir":
                    return true;
                case "Tipo":
                {
                    var t = new PromptKeywordOptions("\nTipo [Semi/Elevada]", "Semi Elevada") { AllowNone = true };
                    t.Keywords.Default = p.Tipo == TravessiaTipo.Elevada ? "Elevada" : "Semi";
                    PromptResult tr = ed.GetKeywords(t);
                    if (tr.Status == PromptStatus.OK)
                        p.Tipo = tr.StringResult == "Elevada" ? TravessiaTipo.Elevada : TravessiaTipo.SemiElevada;
                    break;
                }
                case "Altura":
                    if (p.Tipo == TravessiaTipo.Elevada)
                        ed.WriteMessage("\nNa elevada a altura e a do meio-fio (nivel da calcada), lida do corredor.");
                    else if (AskDouble(ed, "\nAltura livre final do meio-fio, do fundo da sarjeta ao topo (m); a lombofaixa chega nesse topo", p.Altura, 0.005, 2.0) is double h)
                        p.Altura = h;
                    break;
                case "Plataforma":
                    if (AskDouble(ed, "\nLargura da plataforma, no sentido dos carros (m; o detalhe pede > 4,0)", p.Plataforma, 0.10, 100.0) is double w)
                        p.Plataforma = w;
                    break;
                case "Rampa":
                    if (AskDouble(ed, "\nComprimento de cada rampa dos carros (m)", p.Rampa, 0.01, 50.0) is double rl)
                        p.Rampa = rl;
                    break;
                case "cObertura":
                {
                    var t = new PromptKeywordOptions("\nCobertura da sarjeta na plataforma [Grelha/Concreto/Nenhuma]", "Grelha Concreto Nenhuma") { AllowNone = true };
                    t.Keywords.Default = !p.Tampa ? "Nenhuma" : p.Cobertura == 1 ? "Concreto" : "Grelha";
                    PromptResult tr = ed.GetKeywords(t);
                    if (tr.Status == PromptStatus.OK)
                    {
                        p.Tampa = tr.StringResult != "Nenhuma";
                        p.Cobertura = tr.StringResult == "Concreto" ? 1 : 0;
                    }
                    if (p.Grelha && AskDouble(ed, "\nEspessura da grelha metalica (m)", p.GrelhaEspessura, 0.005, 0.30) is double eg)
                        p.GrelhaEspessura = eg;
                    if (p.Grelha && AskDouble(ed, "\nLargura das barras da grelha (m)", p.GrelhaBarra, 0.003, 0.30) is double gb)
                        p.GrelhaBarra = gb;
                    if (p.Grelha && AskDouble(ed, "\nVao entre as barras da grelha (m)", p.GrelhaVao, 0.003, 0.50) is double gv)
                        p.GrelhaVao = gv;
                    if (p.Tampa && AskDouble(ed, "\nQuanto a cobertura passa da plataforma em cada ponta (m)", p.GrelhaExtensao, 0.001, 20.0) is double ge)
                        p.GrelhaExtensao = ge;
                    if (p.Grelha && AskDouble(ed, "\nQuanto a grelha entra alem do pe do meio-fio (m)", p.GrelhaFolgaMF, 0.0005, 0.50) is double gf)
                        p.GrelhaFolgaMF = gf;
                    else if (p.Tampa && p.Cobertura == 1 && AskDouble(ed, "\nEspessura da tampa de concreto (m)", p.TampaEspessura, 0.01, 0.50) is double e)
                        p.TampaEspessura = e;
                    break;
                }
                case "Vigas":
                {
                    var t = new PromptKeywordOptions("\nVigas baldrame nas duas pontas da lombofaixa [Sim/Nao]", "Sim Nao") { AllowNone = true };
                    t.Keywords.Default = p.Vigas ? "Sim" : "Nao";
                    PromptResult tr = ed.GetKeywords(t);
                    if (tr.Status == PromptStatus.OK)
                        p.Vigas = tr.StringResult == "Sim";
                    if (!p.Vigas)
                        break;
                    if (AskDouble(ed, "\nLargura da viga (m)", p.VigaLargura, 0.05, 2.0) is double vl)
                        p.VigaLargura = vl;
                    if (AskDouble(ed, "\nAltura da viga (m)", p.VigaAltura, 0.05, 3.0) is double va)
                        p.VigaAltura = va;
                    var pos = new PromptKeywordOptions("\nPlataforma: no comeco da plataforma. Pe: no pe da rampa. Medida: recuo em m a partir do pe.\nPosicao da viga [Plataforma/Pe/Medida]", "Plataforma Pe Medida") { AllowNone = true };
                    pos.Keywords.Default = p.VigaNaPlataforma ? "Plataforma" : p.VigaRecuo < 0.005 ? "Pe" : "Medida";
                    PromptResult pr = ed.GetKeywords(pos);
                    if (pr.Status == PromptStatus.OK)
                    {
                        if (pr.StringResult == "Plataforma")
                            p.VigaRecuo = -1;
                        else if (pr.StringResult == "Pe")
                            p.VigaRecuo = 0;
                        else if (AskDouble(ed, "\nRecuo da viga a partir do pe da rampa (m)", Math.Max(0, p.VigaRecuo), 0.0, 50.0) is double vr)
                            p.VigaRecuo = vr;
                    }
                    break;
                }
                case "Forma":
                    if (AskForma(ed, p) is TravessiaForma fm)
                        p.Forma = fm;
                    break;
                case "sUperficie":
                    if (AskSurface(ed, db, p.Superficie) is string sn)
                        p.Superficie = sn;
                    break;
                case "Centralizar":
                {
                    var t = new PromptKeywordOptions("\nMover os rebaixos para o eixo da travessia [Sim/Nao]", "Sim Nao") { AllowNone = true };
                    t.Keywords.Default = p.Centralizar ? "Sim" : "Nao";
                    PromptResult tr = ed.GetKeywords(t);
                    if (tr.Status == PromptStatus.OK)
                        p.Centralizar = tr.StringResult == "Sim";
                    break;
                }
            }
        }
    }

    /// <summary>Forma da travessia entre rebaixos desalinhados (2.166.0); null = cancelado.</summary>
    private static TravessiaForma? AskForma(Editor ed, TravessiaParams p)
    {
        var t = new PromptKeywordOptions(
            "\nPerpendicular: plato retangular perpendicular a pista, cobrindo os dois rebaixos, faixa reta." +
            "\nObliqua: eixo de um rebaixo ao outro. Mista: rampas perpendiculares, so a faixa inclinada." +
            "\nAlinhar: perpendicular, os rebaixos vao para o mesmo eixo (o corredor muda)." +
            "\nForma da travessia [Perpendicular/Obliqua/Mista/Alinhar]", "Perpendicular Obliqua Mista Alinhar") { AllowNone = true };
        t.Keywords.Default = p.Forma switch
        {
            TravessiaForma.Perpendicular => "Perpendicular",
            TravessiaForma.Mista => "Mista",
            TravessiaForma.Alinhada => "Alinhar",
            _ => "Obliqua"
        };
        PromptResult r = ed.GetKeywords(t);
        if (r.Status == PromptStatus.Cancel)
            return null;
        string k = r.Status == PromptStatus.OK && !string.IsNullOrEmpty(r.StringResult) ? r.StringResult : t.Keywords.Default;
        return k switch
        {
            "Perpendicular" => TravessiaForma.Perpendicular,
            "Mista" => TravessiaForma.Mista,
            "Alinhar" => TravessiaForma.Alinhada,
            _ => TravessiaForma.Obliqua
        };
    }

    /// <summary>
    /// Lista as superficies do desenho e pede o numero da de topo. Devolve o nome ("" = automatica,
    /// a de topo do corredor) ou null se cancelado.
    /// </summary>
    internal static string? AskSurface(Editor ed, AcadDb.Database db, string current)
    {
        List<(AcadDb.ObjectId Id, string Name)> list = MFTravessia.Surfaces(db);
        ed.WriteMessage("\nSuperficie de topo do pavimento (base do plato):");
        ed.WriteMessage("\n   0  automatica: a superficie de topo do corredor dos rebaixos");
        for (int i = 0; i < list.Count; i++)
            ed.WriteMessage($"\n  {i + 1,2}  {list[i].Name}");
        int def = list.FindIndex(x => x.Name.Equals(current, StringComparison.OrdinalIgnoreCase)) + 1;
        if (def == 0)
            def = list.FindIndex(x => x.Name.Contains("TOP", StringComparison.OrdinalIgnoreCase)) + 1;
        var o = new PromptIntegerOptions("\nNumero da superficie de topo")
        {
            AllowNone = true,
            LowerLimit = 0,
            UpperLimit = list.Count,
            DefaultValue = def,
            UseDefaultValue = true
        };
        PromptIntegerResult r = ed.GetInteger(o);
        if (r.Status == PromptStatus.Cancel)
            return null;
        int n = r.Status == PromptStatus.OK ? r.Value : def;
        return n <= 0 || n > list.Count ? "" : list[n - 1].Name;
    }

    private static double? AskDouble(Editor ed, string message, double current, double min, double max)
    {
        var o = new PromptDoubleOptions($"{message} <{current.ToString("0.00", CultureInfo.InvariantCulture)}>: ")
        {
            AllowNone = true,
            AllowNegative = false,
            AllowZero = false
        };
        PromptDoubleResult r = ed.GetDouble(o);
        if (r.Status != PromptStatus.OK)
            return null;
        if (r.Value < min || r.Value > max)
        {
            ed.WriteMessage($"\nValor fora do intervalo ({min.ToString("0.00", CultureInfo.InvariantCulture)} a {max.ToString("0.00", CultureInfo.InvariantCulture)}); mantido o anterior.");
            return null;
        }
        return r.Value;
    }

    /// <summary>Devolvido pelo PickRebaixo quando o usuario escolhe a palavra-chave (ex. Cruzamento).</summary>
    private static readonly RebaixoInfo CrossingChosen = new();

    private static RebaixoInfo? PickRebaixo(Editor ed, List<RebaixoInfo> items, string message, RebaixoInfo? auto, string? keyword = null)
    {
        while (true)
        {
            var o = new PromptPointOptions(message) { AllowNone = auto is not null };
            if (keyword is not null)
            {
                o.SetMessageAndKeywords(message, keyword);
                o.AppendKeywordsToMessage = false;
            }
            PromptPointResult r = ed.GetPoint(o);
            if (r.Status == PromptStatus.Keyword)
                return CrossingChosen;
            if (r.Status == PromptStatus.None && auto is not null)
                return auto;
            if (r.Status != PromptStatus.OK)
                return null;
            Point3d pt = r.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            RebaixoInfo? best = null;
            double bestD = double.MaxValue;
            foreach (RebaixoInfo item in items)
            {
                double d = DistanceTo(item, pt);
                if (d < bestD)
                {
                    bestD = d;
                    best = item;
                }
            }
            if (best is not null && bestD < 15.0)
                return best;
            ed.WriteMessage("\nNenhum rebaixo perto do clique (ate 15 m). Clique mais perto do meio-fio rebaixado.");
        }
    }

    /// <summary>Quanto o centro de um rebaixo esta deslocado do outro no sentido da pista (m).</summary>
    private static double Misalignment(RebaixoInfo a, RebaixoInfo b)
    {
        Vector3d dir = a.Path.Count >= 2 ? a.Path[^1] - a.Path[0] : a.P3 - a.P0;
        dir = new Vector3d(dir.X, dir.Y, 0);
        if (dir.Length < 1e-6)
            return 0;
        Vector3d d = Center(b) - Center(a);
        return Math.Abs(new Vector3d(d.X, d.Y, 0).DotProduct(dir.GetNormal()));
    }

    private static Point3d Center(RebaixoInfo r)
    {
        double mid = (r.S1 + r.S2) / 2.0;
        if (r.Band.Count > 0)
        {
            var e = r.Band.OrderBy(x => Math.Abs(x.Station - mid)).First();
            return new Point3d((e.Inner.X + e.Outer.X) / 2.0, (e.Inner.Y + e.Outer.Y) / 2.0, 0);
        }
        return new Point3d((r.P1.X + r.P2.X) / 2.0, (r.P1.Y + r.P2.Y) / 2.0, 0);
    }

    private static double DistanceTo(RebaixoInfo r, Point3d p)
    {
        IEnumerable<Point3d> pts = r.Path.Count > 0 ? r.Path : new[] { r.P0, r.P1, r.P2, r.P3 };
        return pts.Min(q => Math.Sqrt(((q.X - p.X) * (q.X - p.X)) + ((q.Y - p.Y) * (q.Y - p.Y))));
    }

    private static double StationOrMiddle(AcadDb.Database db, RebaixoInfo r, Point3d p) =>
        MFRebaixoCommands.TryStationAt(db, r.CorridorId, r.BaselineKey, p, out double st) ? st : (r.S1 + r.S2) / 2.0;

    private static double? Station(AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey, Point3d p) =>
        MFRebaixoCommands.TryStationAt(db, corridorId, baselineKey, p, out double st) ? st : null;

    // Pelo lado tambem: os dois lados da rua costumam estar na mesma baseline (MFSARJETA_ESQ/DIR).
    private static RebaixoInfo? RebaixoAt(List<RebaixoInfo> items, AcadDb.ObjectId corridorId, string baselineKey, bool left, double station) =>
        items.Where(r => r.CorridorId == corridorId && r.BaselineKey == baselineKey && r.Left == left && station >= r.S0 - 0.5 && station <= r.S3 + 0.5)
             .OrderBy(r => Math.Abs(((r.S1 + r.S2) / 2.0) - station))
             .FirstOrDefault();

    private static AcadDb.ObjectId CorridorId(AcadDb.Database db, string handle)
    {
        try
        {
            AcadDb.ObjectId id = db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(handle, 16)), 0);
            return id.IsErased ? AcadDb.ObjectId.Null : id;
        }
        catch
        {
            return AcadDb.ObjectId.Null;
        }
    }

    private static string Describe(RebaixoInfo r) =>
        $"{r.Label} ({r.SideLabel}, {r.CorridorName}, altura final {(r.FinalHeight is double h ? MFTravessia.Cm(h) : "?")})";

    private static string Num(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
}
