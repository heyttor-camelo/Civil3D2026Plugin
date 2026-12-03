using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// MFTRAVESSIACRUZAMENTO (2.145.0, pedido do Heyvid em 02/12/2026): um clique no meio da intersecao faz o
/// cruzamento inteiro. Acha os rebaixos de cada braco (pares frente a frente em volta do clique; um rebaixo de
/// esquina, na curva, pode servir dois bracos), pede confirmacao (da para tirar/por rebaixos e mudar o raio) e
/// gera direto a uniao (mesmo motor do MFTRAVESSIAUNIR), sem gravar antes as travessias inteiras. U desfaz tudo.
/// </summary>
public sealed partial class MFTravessiaCommands
{
    private const double CrossingRadiusDefault = 25.0;

    /// <summary>Um braco do cruzamento: dois rebaixos frente a frente e o ponto de cada um onde a travessia encosta.</summary>
    private sealed record CrossingArm(RebaixoInfo A, RebaixoInfo B, Point3d PA, Point3d PB, Vector3d DirA, Vector3d DirB, double Cost)
    {
        public Point3d Mid => new((PA.X + PB.X) / 2.0, (PA.Y + PB.Y) / 2.0, 0);

        /// <summary>Desalinhamento ao longo do meio-fio (m), como o MFTRAVESSIA mede.</summary>
        public double Skew => Math.Abs(new Vector3d(PB.X - PA.X, PB.Y - PA.Y, 0).DotProduct(DirA));
    }

    [CommandMethod(C3DCommands.Corridor.MfTravessiaCruzamento, CommandFlags.Modal)]
    public void Cruzamento()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Lap(string what)
            {
                PluginLog.Diag(Mod, $"tempo: {what} {clock.ElapsedMilliseconds} ms");
                clock.Restart();
            }
            if (!MFRebaixoCommands.OfferFinalizeBefore(doc, "O cruzamento"))
                return;
            List<RebaixoInfo> items = MFRebaixoData.ReadAll(db);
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
            RunCrossing(doc, items, settings, Lap);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "MFTRAVESSIACRUZAMENTO: " + ex.Message, ex);
            ed.WriteMessage("\nCruzamento nao criado: " + ex.Message + "\n");
        }
    }

    /// <summary>Clique no meio da intersecao, deteccao dos bracos, confirmacao e uniao direta.</summary>
    private static void RunCrossing(Document doc, List<RebaixoInfo> items, MFRebaixoSettings settings, Action<string> lap)
    {
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;

        // 2.146.0 (pedido do Heyvid em 03/12/2026): o padrao e marcar as bordas com 2 cliques por braco; o clique
        // unico no meio (bracos achados pelos rebaixos) fica como opcao Automatico.
        var pm = new PromptPointOptions("\nBraco 1: clique no meio-fio de um lado da via, onde comeca a rampa [Automatico]: ");
        pm.SetMessageAndKeywords("\nBraco 1: clique no meio-fio de um lado da via, onde comeca a rampa (ou Automatico: um clique no meio do cruzamento) [Automatico]: ", "Automatico");
        PromptPointResult first = ed.GetPoint(pm);
        if (first.Status == PromptStatus.OK)
        {
            RunCrossingClicks(doc, items, settings, lap, first.Value);
            return;
        }
        if (first.Status != PromptStatus.Keyword)
            return;
        if (items.Count < 3)
        {
            ed.WriteMessage($"\nO modo automatico precisa dos rebaixos dos bracos (pelo menos 2 bracos); o desenho tem {items.Count} rebaixo(s). Lance os rebaixos primeiro (MFREBAIXO) ou marque as bordas com os cliques.\n");
            return;
        }

        PromptPointResult pr = ed.GetPoint(new PromptPointOptions("\nClique no meio do cruzamento (dentro da intersecao): "));
        if (pr.Status != PromptStatus.OK)
            return;
        Point3d click = pr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
        click = new Point3d(click.X, click.Y, 0);

        double radius = settings.TravessiaCruzamentoRaio > 1.0 ? settings.TravessiaCruzamentoRaio : CrossingRadiusDefault;
        var added = new HashSet<RebaixoInfo>();
        var removed = new HashSet<RebaixoInfo>();
        List<CrossingArm> arms;
        while (true)
        {
            List<RebaixoInfo> cand = items
                .Where(r => !removed.Contains(r) && (added.Contains(r) || DistanceTo(r, click) <= radius))
                .OrderBy(r => DistanceTo(r, click))
                .ToList();
            // Mais de 12 perto do clique: so os 12 mais perto (os adicionados a mao ficam sempre).
            if (cand.Count > 12)
                cand = cand.Where(added.Contains).Concat(cand.Where(r => !added.Contains(r))).Take(Math.Max(12, added.Count)).ToList();
            List<RebaixoInfo> loose;
            (arms, loose) = MatchArms(cand);
            PluginLog.Info(Mod, $"MFTRAVESSIACRUZAMENTO: clique {click.X:0.000},{click.Y:0.000}, raio {radius:0.0} m, {cand.Count} rebaixo(s) ({string.Join(", ", cand.Select(r => r.Label))}); bracos: " +
                                string.Join("; ", arms.Select(x => $"{x.A.Label}-{x.B.Label} ({Dist(x.PA, x.PB):0.00} m, custo {x.Cost:0.0})")) +
                                (loose.Count > 0 ? "; sem par: " + string.Join(", ", loose.Select(r => r.Label)) : ""));

            ed.WriteMessage($"\n\nCruzamento: {cand.Count} rebaixo(s) ate {MFTravessia.N(radius)} m do clique, {arms.Count} braco(s):");
            for (int i = 0; i < arms.Count; i++)
                ed.WriteMessage($"\n  braco {i + 1}: {Describe(arms[i].A)}  x  {Describe(arms[i].B)}, {MFTravessia.N(Dist(arms[i].PA, arms[i].PB))} m de um ao outro");
            foreach (RebaixoInfo r in arms.SelectMany(x => new[] { x.A, x.B }).GroupBy(r => r).Where(g => g.Count() > 1).Select(g => g.Key))
                ed.WriteMessage($"\n  {r.Label} serve dois bracos (rebaixo de esquina): o trecho rebaixado dele cobre as duas plataformas.");
            foreach (RebaixoInfo r in loose)
                ed.WriteMessage($"\n  SEM PAR: {Describe(r)} - nao achei o rebaixo do outro lado da rua deste braco (fica de fora; lance o que falta com MFREBAIXO ou tire este com Remover).");
            Highlight(ed, arms, loose);

            if (arms.Count < 2)
                ed.WriteMessage("\nO cruzamento precisa de pelo menos 2 bracos com rebaixo dos dois lados da rua. Aumente o Raio, Adicione rebaixos ou confira se falta rebaixo em algum braco.");
            bool can = arms.Count >= 2;
            var o = new PromptKeywordOptions(can
                ? "\nSao esses os bracos do cruzamento? [Sim/Nao/Adicionar/Remover/Raio]"
                : "\n[Adicionar/Remover/Raio/Nao]", can ? "Sim Nao Adicionar Remover Raio" : "Adicionar Remover Raio Nao") { AllowNone = true };
            o.Keywords.Default = can ? "Sim" : "Nao";
            PromptResult k = ed.GetKeywords(o);
            string key = k.Status == PromptStatus.OK ? k.StringResult : k.Status == PromptStatus.None ? o.Keywords.Default : "Nao";
            if (key == "Sim")
                break;
            if (key == "Nao")
            {
                ed.Regen();
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }
            if (key == "Raio")
            {
                var ro = new PromptDistanceOptions($"\nRaio de busca dos rebaixos em volta do clique (m) <{MFTravessia.N(radius)}>: ")
                {
                    AllowNone = true,
                    AllowNegative = false,
                    AllowZero = false,
                    BasePoint = pr.Value,
                    UseBasePoint = true
                };
                PromptDoubleResult rr = ed.GetDistance(ro);
                if (rr.Status == PromptStatus.OK && rr.Value is > 1.0 and < 500.0)
                {
                    radius = rr.Value;
                    settings.TravessiaCruzamentoRaio = radius;
                    MFRebaixoSettingsStore.Save(settings);
                }
            }
            else if (key == "Adicionar")
            {
                RebaixoInfo? r = PickRebaixo(ed, items.Where(x => !cand.Contains(x)).ToList(), "\nClique no rebaixo a incluir: ", null);
                if (r is not null)
                {
                    added.Add(r);
                    removed.Remove(r);
                }
            }
            else if (key == "Remover")
            {
                RebaixoInfo? r = PickRebaixo(ed, cand, "\nClique no rebaixo a tirar do cruzamento: ", null);
                if (r is not null)
                {
                    removed.Add(r);
                    added.Remove(r);
                }
            }
            ed.Regen();
        }
        ed.Regen();

        // Braco que ja tem travessia (eixo a menos de 4 m): o cruzamento faria outra em cima. Pela posicao, nao
        // pelo nome: o nome gravado na travessia pode ser de uma numeracao antiga.
        List<MFTravessia.Stored> existing = MFTravessia.FindAll(db).Select(x => x.Data).GroupBy(d => d.Id).Select(g => g.First())
            .Where(d => arms.Any(x => Dist(d.Origin, x.Mid) < 4.0)).ToList();
        if (existing.Count > 0)
        {
            ed.WriteMessage($"\nJa existe travessia em {existing.Count} braco(s) deste cruzamento: {string.Join("; ", existing.Select(d => $"{d.LabelA}-{d.LabelB}{(d.UnionId.Length > 0 ? " (em uniao)" : "")}"))}.");
            var rep = new PromptKeywordOptions("\nApagar essas travessias e fazer o cruzamento no lugar? (U desfaz) [Substituir/Nao]", "Substituir Nao") { AllowNone = true };
            rep.Keywords.Default = "Substituir";
            PromptResult rr = ed.GetKeywords(rep);
            if (rr.Status == PromptStatus.Cancel || (rr.Status == PromptStatus.OK && rr.StringResult == "Nao"))
            {
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }

        }

        TravessiaParams p = ParamsFrom(settings);
        p.Esconsa = false;
        ed.WriteMessage("\nAs medidas valem para todos os bracos do cruzamento. Braco com rebaixos desalinhados mais de 0,30 m sai esconso sozinho (esConsa > Esconsa deixa todos esconsos).");
        if (!AskParams(ed, db, arms[0].A, arms[0].B, p))
            return;
        SaveParams(settings, p);

        // Eixo de cada braco (mesmo calculo do MFTRAVESSIA, com o ponto onde cada rebaixo encara o outro).
        var plans = new List<(CrossingArm Arm, TravessiaParams P, double StA, double StB)>();
        var stations = new Dictionary<RebaixoInfo, List<double>>();
        foreach (CrossingArm arm in arms)
        {
            TravessiaParams pp = p.Copy();
            pp.Esconsa = p.Esconsa || arm.Skew > 0.30;
            double stA = pp.Esconsa ? StationOrMiddle(db, arm.A, arm.PA) : StationOrMiddle(db, arm.A, arm.Mid);
            double stB = pp.Esconsa ? StationOrMiddle(db, arm.B, arm.PB) : StationOrMiddle(db, arm.B, arm.Mid);
            plans.Add((arm, pp, stA, stB));
            foreach ((RebaixoInfo r, double st) in new[] { (arm.A, stA), (arm.B, stB) })
            {
                if (!stations.TryGetValue(r, out List<double>? list))
                    stations[r] = list = new List<double>();
                list.Add(st);
            }
        }
        // O que muda nos rebaixos (um rebaixo de esquina em dois bracos cobre as duas plataformas).
        var plan = new List<(RebaixoInfo R, double S1, double S2, double H, string Text)>();
        var notes = new List<string>();
        foreach ((RebaixoInfo r, List<double> sts) in stations)
        {
            if (sts.Count == 1)
            {
                var item = PlanFor(r, sts[0], p, notes);
                if (item is not null)
                    plan.Add(item.Value);
                continue;
            }
            double half = (p.Plataforma / 2.0) + 0.10;
            double s1 = r.S1, s2 = r.S2;
            if (p.Centralizar && p.Tipo == TravessiaTipo.SemiElevada)
            {
                s1 = Math.Min(r.S1, sts.Min() - half);
                s2 = Math.Max(r.S2, sts.Max() + half);
            }
            double h = p.Tipo == TravessiaTipo.SemiElevada ? p.Altura : r.FinalHeight ?? p.Altura;
            var changes = new List<string>();
            if (Math.Abs(s1 - r.S1) > 0.02 || Math.Abs(s2 - r.S2) > 0.02)
                changes.Add($"trecho rebaixado {Num(r.S1)}-{Num(r.S2)} -> {Num(s1)}-{Num(s2)} (cobre os {sts.Count} bracos)");
            if (p.Tipo == TravessiaTipo.SemiElevada && (r.FinalHeight is not double cur || Math.Abs(cur - p.Altura) > 0.005))
                changes.Add($"altura livre final {(r.FinalHeight is double c ? MFTravessia.Cm(c) : "?")} -> {MFTravessia.Cm(p.Altura)}");
            if (changes.Count > 0)
                plan.Add((r, s1, s2, h, $"{r.Label}: " + string.Join(", ", changes)));
        }
        List<double> heights = stations.Keys.Select(r => r.FinalHeight).OfType<double>().ToList();
        bool unequal = heights.Count > 1 && heights.Max() - heights.Min() > 0.01;

        ed.WriteMessage($"\n\nCruzamento {p.TipoTexto} com {arms.Count} braco(s), num plato so:");
        foreach (var x in plans)
            ed.WriteMessage($"\n  {x.Arm.A.Label} x {x.Arm.B.Label}{(x.P.Esconsa ? $" (esconsa, desalinhados {MFTravessia.N(x.Arm.Skew)} m)" : "")}");
        ed.WriteMessage($"\n  plataforma {MFTravessia.N(p.Plataforma)} m + rampa de {MFTravessia.N(p.Rampa)} m em cada braco (so a de fora); o miolo do cruzamento sobe junto, limitado pelo meio-fio.");
        ed.WriteMessage($"\n  sarjeta: {p.CoberturaTexto}{(p.Tampa ? " so onde o meio-fio e rebaixado" : "")}.");
        if (unequal && p.Tipo == TravessiaTipo.SemiElevada)
            ed.WriteMessage($"\n  Os rebaixos estao em alturas diferentes hoje ({string.Join(", ", heights.Select(MFTravessia.Cm).Distinct())}): todos vao para {MFTravessia.Cm(p.Altura)}.");
        else if (unequal)
            ed.WriteMessage($"\n  AVISO: rebaixos em alturas diferentes ({string.Join(", ", heights.Select(MFTravessia.Cm).Distinct())}); na elevada eles nao sao mexidos e o plato segue cada um.");
        foreach (string n in notes)
            ed.WriteMessage("\n  " + n);
        if (plan.Count == 0)
            ed.WriteMessage("\n  Rebaixos: nada muda.");
        foreach (var item in plan)
            ed.WriteMessage("\n  Muda no corredor: " + item.Text);
        ed.WriteMessage($"\n  Desenha: plato do cruzamento e rampas (layer {settings.TravessiaLayer}-3D), grelha/tampa, vigas, hachura, faixas e triangulos. Nao grava travessias soltas antes.");
        if (existing.Count > 0)
            ed.WriteMessage($"\n  Substitui (apaga) as travessias que ja estavam nos bracos: {string.Join("; ", existing.Select(d => d.LabelA + "-" + d.LabelB))}.");
        ed.WriteMessage("\n  Para desfazer: U (ou Ctrl+Z) logo em seguida desfaz tudo (rebaixos e desenho). Depois: MFTRAVESSIAUNIR > Separar volta a travessias inteiras.");
        var confirm = new PromptKeywordOptions("\nCriar o cruzamento? [Sim/Nao]", "Sim Nao") { AllowNone = true };
        confirm.Keywords.Default = "Sim";
        PromptResult ok = ed.GetKeywords(confirm);
        if (ok.Status == PromptStatus.Cancel || (ok.Status == PromptStatus.OK && ok.StringResult == "Nao"))
        {
            ed.WriteMessage("\nNada foi feito.\n");
            return;
        }

        // Travessias antigas dos bracos saem so depois da confirmacao (Substituir).
        foreach (string u in existing.Select(d => d.UnionId).Where(u => u.Length > 0).Distinct())
            MFTravessia.EraseUnion(db, u);
        foreach (MFTravessia.Stored d in existing)
            MFTravessia.EraseTravessia(db, ed, d.Id);
        if (existing.Count > 0)
            PluginLog.Info(Mod, "MFTRAVESSIACRUZAMENTO: travessias substituidas: " + string.Join("; ", existing.Select(d => $"{d.Id} {d.LabelA}-{d.LabelB}")));
        List<string> reapplyNotes = ReapplyAll(db, ed, plan.Select(x => (x.R, x.S1, x.S2, x.H)).ToList());
        foreach (string w in reapplyNotes)
            ed.WriteMessage("\n  " + w);
        if (plan.Count > 0)
            lap("reaplicar rebaixos");
        try
        {
            var members = new List<(MFTravessia.Stored, TravessiaGeometry)>();
            // Centro do cruzamento (como a uniao calcula): cada braco so precisa de meio-fio do lado de fora.
            Point3d center = new(arms.Average(x => x.Mid.X), arms.Average(x => x.Mid.Y), 0);
            var failed = new List<string>();
            foreach (var x in plans)
            {
                (TravessiaSide side1, TravessiaSide side2, TravessiaGeometry geo, string _) cg;
                try
                {
                    // Grelha do braco so no trecho rebaixado (o novo, se o cruzamento mudou o rebaixo).
                    (double, double) Low(RebaixoInfo r) => plan.FirstOrDefault(v => v.R == r) is { R: not null } q ? (q.S1, q.S2) : (r.S1, r.S2);
                    cg = Compute(db, x.Arm.A, x.Arm.B, x.StA, x.StB, x.P, center, Low(x.Arm.A), Low(x.Arm.B));
                }
                catch (System.Exception ex)
                {
                    failed.Add($"{x.Arm.A.Label}-{x.Arm.B.Label}: {ex.Message}");
                    PluginLog.Aviso(Mod, $"MFTRAVESSIACRUZAMENTO: braco {x.Arm.A.Label}-{x.Arm.B.Label} nao montado: {ex.Message}");
                    continue;
                }
                var (side1, side2, geo, _) = cg;
                foreach (string w in geo.Notes.Where(n => n.StartsWith("AVISO", StringComparison.Ordinal)))
                    ed.WriteMessage($"\n  {x.Arm.A.Label}-{x.Arm.B.Label}: {w}");
                var data = new MFTravessia.Stored
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant(),
                    Params = x.P,
                    Origin = x.Arm.Mid,
                    CorridorA = side1.CorridorHandle,
                    BaselineA = side1.BaselineKey,
                    SubassemblyA = side1.SubassemblyName,
                    LeftA = side1.Left,
                    LabelA = x.Arm.A.Label,
                    CorridorB = side2.CorridorHandle,
                    BaselineB = side2.BaselineKey,
                    SubassemblyB = side2.SubassemblyName,
                    LeftB = side2.Left,
                    LabelB = x.Arm.B.Label,
                    AnchorA = x.P.Esconsa ? x.Arm.PA : null,
                    AnchorB = x.P.Esconsa ? x.Arm.PB : null
                };
                members.Add((data, geo));
            }
            lap("meio-fio, superficie e geometria dos bracos");
            if (failed.Count > 0)
            {
                foreach (string f in failed)
                    ed.WriteMessage("\n  BRACO FORA: " + f);
                if (members.Count < 2)
                    throw new InvalidOperationException($"So {members.Count} braco(s) montaram; o cruzamento precisa de pelo menos 2 ({string.Join(" ", failed)})");
                ed.WriteMessage($"\n  O cruzamento sai com os outros {members.Count} bracos; o contorno da uniao pode ficar aberto onde falta o braco.");
            }
            string unionId = "U" + Guid.NewGuid().ToString("N").Substring(0, 11).ToUpperInvariant();
            string summary = MFTravessia.Unite(db, unionId, members, settings);
            lap("uniao (plato, rampas e planta)");
            string fim = $"Cruzamento {unionId} ({p.TipoTexto}, {string.Join("; ", arms.Select(x => x.A.Label + "-" + x.B.Label))}): {summary}";
            if (reapplyNotes.Count > 0)
                fim += " " + string.Join("; ", reapplyNotes);
            ed.WriteMessage("\n" + fim + "\n");
            PluginLog.Info(Mod, fim);
            ed.Regen();
        }
        catch (System.Exception ex) when (plan.Count > 0)
        {
            throw new InvalidOperationException($"{ex.Message} Os rebaixos ja tinham sido reaplicados ({string.Join("; ", plan.Select(x => x.R.Label))}): use U para voltar como estavam.", ex);
        }
    }

    /// <summary>
    /// Escolhe os bracos: pares de rebaixos frente a frente (a linha de um ao outro atravessa a rua, quase
    /// perpendicular ao meio-fio dos dois, e os meios-fios sao quase paralelos). Cada rebaixo entra em no maximo
    /// dois bracos (rebaixo de esquina) e os bracos nao se cruzam. Minimiza rebaixos sem par e, depois, a soma dos
    /// custos (busca completa; no maximo 12 rebaixos e 22 pares possiveis).
    /// </summary>
    private static (List<CrossingArm> Arms, List<RebaixoInfo> Loose) MatchArms(List<RebaixoInfo> cand)
    {
        var edges = new List<CrossingArm>();
        for (int i = 0; i < cand.Count; i++)
        {
            for (int j = i + 1; j < cand.Count; j++)
            {
                if (Facing(cand[i], cand[j]) is CrossingArm arm)
                    edges.Add(arm);
            }
        }
        edges = edges.OrderBy(e => e.Cost).Take(22).ToList();
        int m = edges.Count;
        var crosses = new bool[m, m];
        for (int i = 0; i < m; i++)
        {
            for (int j = i + 1; j < m; j++)
                crosses[i, j] = crosses[j, i] = SegmentsCross(edges[i].PA, edges[i].PB, edges[j].PA, edges[j].PB);
        }
        const double LoosePenalty = 1000.0;
        var degree = cand.ToDictionary(r => r, _ => 0);
        var dirs = cand.ToDictionary(r => r, _ => new List<Vector3d>());
        var chosen = new List<int>();
        List<int> best = new();
        double bestCost = double.MaxValue;

        double Score(double acc) => acc + (LoosePenalty * degree.Count(kv => kv.Value == 0));

        void Search(int k, double acc)
        {
            if (acc >= bestCost)
                return;
            double now = Score(acc);
            if (now < bestCost)
            {
                bestCost = now;
                best = new List<int>(chosen);
            }
            for (int e = k; e < m; e++)
            {
                CrossingArm arm = edges[e];
                if (degree[arm.A] >= 2 || degree[arm.B] >= 2 || chosen.Any(c => crosses[c, e]))
                    continue;
                // Um par so vale a pena se cobrir rebaixo ainda sem braco.
                if (degree[arm.A] > 0 && degree[arm.B] > 0)
                    continue;
                Vector3d u = new Vector3d(arm.PB.X - arm.PA.X, arm.PB.Y - arm.PA.Y, 0).GetNormal();
                // Rebaixo em dois bracos: um para cada lado (as duas travessias nao sao paralelas).
                if (dirs[arm.A].Any(d => Math.Abs(d.DotProduct(u)) > 0.85) || dirs[arm.B].Any(d => Math.Abs(d.DotProduct(u)) > 0.85))
                    continue;
                chosen.Add(e);
                degree[arm.A]++;
                degree[arm.B]++;
                dirs[arm.A].Add(u);
                dirs[arm.B].Add(u);
                Search(e + 1, acc + arm.Cost);
                dirs[arm.A].RemoveAt(dirs[arm.A].Count - 1);
                dirs[arm.B].RemoveAt(dirs[arm.B].Count - 1);
                degree[arm.A]--;
                degree[arm.B]--;
                chosen.RemoveAt(chosen.Count - 1);
            }
        }
        Search(0, 0);

        List<CrossingArm> arms = best.Select(i => edges[i]).ToList();
        var covered = new HashSet<RebaixoInfo>(arms.SelectMany(x => new[] { x.A, x.B }));
        return (arms, cand.Where(r => !covered.Contains(r)).ToList());
    }

    /// <summary>Os dois rebaixos como braco (null = nao sao frente a frente).</summary>
    private static CrossingArm? Facing(RebaixoInfo a, RebaixoInfo b)
    {
        bool ca = Curved(a), cb = Curved(b);
        Point3d pa = Center(a), pb = Center(b);
        Vector3d da = CurbDir(a), db = CurbDir(b);
        // Rebaixo de esquina (na curva): vale o ponto dele que encara o outro, com o rumo do meio-fio ali.
        if (ca && !cb)
            (pa, da) = Closest(a, pb);
        else if (cb && !ca)
            (pb, db) = Closest(b, pa);
        else if (ca && cb)
        {
            (pa, da) = Closest(a, pb);
            (pb, db) = Closest(b, pa);
            (pa, da) = Closest(a, pb);
        }
        double d = Dist(pa, pb);
        if (d < 2.0 || d > 60.0)
            return null;
        Vector3d u = new Vector3d(pb.X - pa.X, pb.Y - pa.Y, 0).GetNormal();
        double ua = Math.Abs(u.DotProduct(da)), ub = Math.Abs(u.DotProduct(db));
        // Frente a frente: a linha atravessa a rua (ate ~50 graus de esconsidade) e os meios-fios sao quase
        // paralelos. Dois rebaixos na mesma esquina ficam na diagonal, com os meios-fios quase perpendiculares.
        if (ua > 0.65 || ub > 0.65 || Math.Abs(da.DotProduct(db)) < 0.5)
            return null;
        return new CrossingArm(a, b, pa, pb, da, db, d * (1.0 + ua + ub));
    }

    /// <summary>Rebaixo que vira a esquina: o rumo do meio-fio muda mais de 30 graus de uma ponta a outra.</summary>
    private static bool Curved(RebaixoInfo r)
    {
        if (r.Path.Count < 3)
            return false;
        Vector3d first = r.Path[1] - r.Path[0], last = r.Path[^1] - r.Path[^2];
        first = new Vector3d(first.X, first.Y, 0);
        last = new Vector3d(last.X, last.Y, 0);
        if (first.Length < 1e-6 || last.Length < 1e-6)
            return false;
        return first.GetNormal().DotProduct(last.GetNormal()) < Math.Cos(30.0 * Math.PI / 180.0);
    }

    /// <summary>Ponto da faixa do rebaixo mais perto de q e o rumo do meio-fio ali.</summary>
    private static (Point3d P, Vector3d Dir) Closest(RebaixoInfo r, Point3d q)
    {
        Point3d bestP = Center(r);
        Vector3d bestD = CurbDir(r);
        double bestDist = double.MaxValue;
        for (int i = 0; i + 1 < r.Path.Count; i++)
        {
            Point3d a = new(r.Path[i].X, r.Path[i].Y, 0), b = new(r.Path[i + 1].X, r.Path[i + 1].Y, 0);
            Vector3d ab = b - a;
            double len2 = ab.DotProduct(ab);
            if (len2 < 1e-12)
                continue;
            double t = Math.Clamp((q - a).DotProduct(ab) / len2, 0, 1);
            Point3d p = a + (ab * t);
            double dd = Dist(p, q);
            if (dd < bestDist)
            {
                bestDist = dd;
                bestP = p;
                bestD = ab.GetNormal();
            }
        }
        return (bestP, bestD);
    }

    private static bool SegmentsCross(Point3d a, Point3d b, Point3d c, Point3d d)
    {
        static double Cross(Point3d o, Point3d p, Point3d q) => ((p.X - o.X) * (q.Y - o.Y)) - ((p.Y - o.Y) * (q.X - o.X));
        double d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
        return ((d1 > 1e-9 && d2 < -1e-9) || (d1 < -1e-9 && d2 > 1e-9)) && ((d3 > 1e-9 && d4 < -1e-9) || (d3 < -1e-9 && d4 > 1e-9));
    }

    private static Vector3d CurbDir(RebaixoInfo r)
    {
        Vector3d dir = r.Path.Count >= 2 ? r.Path[^1] - r.Path[0] : r.P3 - r.P0;
        dir = new Vector3d(dir.X, dir.Y, 0);
        return dir.Length < 1e-6 ? Vector3d.XAxis : dir.GetNormal();
    }

    private static double Dist(Point3d a, Point3d b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>Destaque provisorio na tela (some no Regen): rebaixos em amarelo, ligacao de cada braco em verde, sem par em vermelho.</summary>
    private static void Highlight(Editor ed, List<CrossingArm> arms, List<RebaixoInfo> loose)
    {
        try
        {
            Matrix3d toUcs = ed.CurrentUserCoordinateSystem.Inverse();
            void Path(RebaixoInfo r, int color)
            {
                List<Point3d> pts = r.Path.Count >= 2 ? r.Path : new List<Point3d> { r.P0, r.P1, r.P2, r.P3 };
                for (int i = 0; i + 1 < pts.Count; i++)
                    ed.DrawVector(pts[i].TransformBy(toUcs), pts[i + 1].TransformBy(toUcs), color, true);
            }
            foreach (CrossingArm arm in arms)
            {
                Path(arm.A, 2);
                Path(arm.B, 2);
                ed.DrawVector(arm.PA.TransformBy(toUcs), arm.PB.TransformBy(toUcs), 3, true);
            }
            foreach (RebaixoInfo r in loose)
                Path(r, 1);
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag(Mod, "destaque do cruzamento: " + ex.Message);
        }
    }
}
