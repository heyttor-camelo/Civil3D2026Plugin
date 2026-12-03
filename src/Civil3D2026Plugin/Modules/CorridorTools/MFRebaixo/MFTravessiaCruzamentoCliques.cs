using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>
/// MFTRAVESSIACRUZAMENTO pelos cliques (2.146.0, pedido do Heyvid em 03/12/2026: "eu delimito onde ficam as rampas,
/// clicando em dois pontos nos meio-fios, um em cada lado da via ... daí basta fechar a região e inserir as faixas nas
/// posições dos rebaixos"). Cada braco = 2 cliques nos meios-fios (encaixados no meio-fio do corredor); a reta entre
/// eles e a borda do plato (comeco da rampa dos carros). O plato e a regiao entre as bordas limitada pelo meio-fio
/// (motor da uniao); a faixa de cada braco fica reta, no trecho dos rebaixos dele.
/// </summary>
public sealed partial class MFTravessiaCommands
{
    private const double ClickSnap = 3.0;

    private sealed class ClickArm
    {
        public MFTravessia.CurbLine L1 = null!, L2 = null!;
        public Point3d P1, P2;
        public double St1, St2;
        public Vector3d D1, D2;
        public bool Triangulos = true;

        // Calculado depois dos cliques.
        public Vector3d Along, Outward, Perp, Normal;
        public double Width;
        public List<RebaixoInfo> Rebaixos { get; } = new();
        public double FaixaDe, FaixaAte;
        public List<string> Notes { get; } = new();

        public Point3d Mid => new((P1.X + P2.X) / 2.0, (P1.Y + P2.Y) / 2.0, 0);

        /// <summary>Distancia (m) da borda clicada ate q, para dentro do cruzamento, medida no sentido da via.</summary>
        public double Inward(Point3d q)
        {
            double den = Outward.DotProduct(Normal);
            return -new Vector3d(q.X - P1.X, q.Y - P1.Y, 0).DotProduct(Normal) / den;
        }

        /// <summary>Posicao de q de um meio-fio ao outro (0 = meio da borda), perpendicular a via.</summary>
        public double Side(Point3d q) => new Vector3d(q.X - Mid.X, q.Y - Mid.Y, 0).DotProduct(Perp);
    }

    private static void RunCrossingClicks(Document doc, List<RebaixoInfo> items, MFRebaixoSettings settings, Action<string> lap, Point3d firstUcs)
    {
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        Matrix3d toWcs = ed.CurrentUserCoordinateSystem, toUcs = toWcs.Inverse();

        var arms = new List<ClickArm>();
        Point3d? pending = firstUcs;
        void Show()
        {
            foreach (ClickArm a in arms)
                ed.DrawVector(a.P1.TransformBy(toUcs), a.P2.TransformBy(toUcs), 3, true);
        }
        (MFTravessia.CurbLine Line, Point3d Edge, double Station, Vector3d Dir)? Snap(Point3d ucs)
        {
            Point3d w = ucs.TransformBy(toWcs);
            var hit = MFTravessia.NearestCurb(db, new Point3d(w.X, w.Y, 0), ClickSnap);
            if (hit is null)
                ed.WriteMessage($"\nNao achei meio-fio do corredor a ate {MFTravessia.N(ClickSnap)} m do clique: clique mais perto da borda da pista (linha d'agua do meio-fio).");
            return hit;
        }
        while (true)
        {
            int k = arms.Count + 1;
            Point3d p1u;
            if (pending is Point3d pp)
            {
                p1u = pp;
                pending = null;
            }
            else
            {
                var o = new PromptPointOptions("") { AllowNone = true };
                o.SetMessageAndKeywords($"\nBraco {k}: clique no meio-fio de um lado da via, onde comeca a rampa{(arms.Count >= 2 ? " (Enter: terminou)" : "")} [Desfazer]: ", "Desfazer");
                PromptPointResult r = ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (arms.Count > 0)
                    {
                        arms.RemoveAt(arms.Count - 1);
                        ed.WriteMessage($"\nBraco {k - 1} desfeito.");
                    }
                    ed.Regen();
                    Show();
                    continue;
                }
                if (r.Status == PromptStatus.None)
                {
                    if (arms.Count >= 2)
                        break;
                    ed.WriteMessage("\nO cruzamento precisa de pelo menos 2 bracos (2 cliques em cada).");
                    continue;
                }
                if (r.Status != PromptStatus.OK)
                {
                    ed.Regen();
                    ed.WriteMessage("\nNada foi feito.\n");
                    return;
                }
                p1u = r.Value;
            }
            var h1 = Snap(p1u);
            if (h1 is null)
                continue;
            var o2 = new PromptPointOptions("")
            {
                UseBasePoint = true,
                BasePoint = h1.Value.Edge.TransformBy(toUcs),
                UseDashedLine = true
            };
            o2.SetMessageAndKeywords($"\nBraco {k}: clique no meio-fio do outro lado da via [Desfazer]: ", "Desfazer");
            PromptPointResult r2 = ed.GetPoint(o2);
            if (r2.Status == PromptStatus.Keyword)
                continue; // descarta o 1o ponto deste braco
            if (r2.Status != PromptStatus.OK)
            {
                ed.Regen();
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }
            var h2 = Snap(r2.Value);
            if (h2 is null)
                continue;
            if (Dist(h1.Value.Edge, h2.Value.Edge) < 2.0)
            {
                ed.WriteMessage("\nOs dois pontos encaixaram no mesmo lugar do meio-fio: clique um em cada lado da via.");
                continue;
            }
            var arm = new ClickArm
            {
                L1 = h1.Value.Line, P1 = Flat0(h1.Value.Edge), St1 = h1.Value.Station, D1 = h1.Value.Dir,
                L2 = h2.Value.Line, P2 = Flat0(h2.Value.Edge), St2 = h2.Value.Station, D2 = h2.Value.Dir
            };
            arms.Add(arm);
            ed.DrawVector(arm.P1.TransformBy(toUcs), arm.P2.TransformBy(toUcs), 3, true);
            ed.WriteMessage($"\nBraco {k}: borda de {MFTravessia.N(Dist(arm.P1, arm.P2))} m.");
        }

        // Sentido da via, lado de fora e rebaixos de cada braco.
        Point3d center = new(arms.Average(a => a.Mid.X), arms.Average(a => a.Mid.Y), 0);
        for (int i = 0; i < arms.Count; i++)
        {
            ClickArm a = arms[i];
            Vector3d d2 = a.D1.DotProduct(a.D2) < 0 ? a.D2.Negate() : a.D2;
            Vector3d along = a.D1 + d2;
            a.Along = along.Length > 1e-6 ? along.GetNormal() : a.D1;
            a.Outward = new Vector3d(a.Mid.X - center.X, a.Mid.Y - center.Y, 0).DotProduct(a.Along) >= 0 ? a.Along : a.Along.Negate();
            a.Perp = new Vector3d(-a.Along.Y, a.Along.X, 0);
            Vector3d w = new Vector3d(a.P2.X - a.P1.X, a.P2.Y - a.P1.Y, 0).GetNormal();
            a.Normal = new Vector3d(-w.Y, w.X, 0);
            a.Width = Math.Abs(new Vector3d(a.P2.X - a.P1.X, a.P2.Y - a.P1.Y, 0).DotProduct(a.Perp));
            if (Math.Abs(a.Outward.DotProduct(a.Normal)) < 0.3)
            {
                ed.WriteMessage($"\nBraco {i + 1}: os dois cliques parecem estar no mesmo meio-fio (a borda fica quase no sentido da via). Refaca o comando clicando um ponto em cada lado da via.\n");
                return;
            }
            if (Math.Abs(a.D1.DotProduct(a.D2)) < 0.5)
                a.Notes.Add($"AVISO: os meios-fios clicados nao sao paralelos ({AngleDeg(a.D1, a.D2):0} graus): confira se os dois cliques sao da mesma via.");
        }
        AssignRebaixos(arms, items);
        foreach (ClickArm a in arms)
        {
            var pts = a.Rebaixos.SelectMany(LoweredPoints).ToList();
            if (pts.Count == 0)
            {
                a.Notes.Add("AVISO: nenhum rebaixo neste braco: sem faixa de pedestres.");
                continue;
            }
            double lo = pts.Min(a.Inward), hi = pts.Max(a.Inward);
            if (lo < -0.05)
                PluginLog.Info(Mod, $"MFTRAVESSIACRUZAMENTO cliques: o trecho rebaixado passa {MFTravessia.N(-lo)} m para fora da borda clicada (fica sob a rampa); a faixa comeca na borda (so no log, pedido do Heyvid 03/12/2026).");
            a.FaixaDe = Math.Max(0, lo);
            a.FaixaAte = Math.Max(a.FaixaDe, hi);
            if (a.FaixaAte - a.FaixaDe < 0.5)
                a.Notes.Add($"AVISO: trecho rebaixado de so {MFTravessia.N(a.FaixaAte - a.FaixaDe)} m no sentido da via: faixa estreita.");
        }
        for (int i = 0; i < arms.Count; i++)
        {
            ClickArm a = arms[i];
            PluginLog.Info(Mod, $"MFTRAVESSIACRUZAMENTO cliques: braco {i + 1} borda {a.P1.X:0.000},{a.P1.Y:0.000} -> {a.P2.X:0.000},{a.P2.Y:0.000} ({Dist(a.P1, a.P2):0.00} m, " +
                                $"{a.L1.BaselineKey}/{a.L1.Subassembly} est {a.St1:0.00} x {a.L2.BaselineKey}/{a.L2.Subassembly} est {a.St2:0.00}); rebaixos {string.Join(", ", a.Rebaixos.Select(r => r.Label))}; " +
                                $"faixa {a.FaixaDe:0.00}-{a.FaixaAte:0.00} m da borda. {string.Join(" ", a.Notes)}");
        }

        // Travessias que ja estao dentro deste cruzamento.
        double reach = arms.Max(a => Dist(a.Mid, center)) + 2.0;
        List<MFTravessia.Stored> existing = MFTravessia.FindAll(db).Select(x => x.Data).GroupBy(d => d.Id).Select(g => g.First())
            .Where(d => Dist(d.Origin, center) < reach).ToList();
        if (existing.Count > 0)
        {
            ed.WriteMessage($"\nJa existe travessia dentro deste cruzamento: {string.Join("; ", existing.Select(d => $"{d.LabelA}-{d.LabelB}{(d.UnionId.Length > 0 ? " (em uniao)" : "")}"))}.");
            var rep = new PromptKeywordOptions("\nApagar essas travessias e fazer o cruzamento no lugar? (U desfaz) [Substituir/Nao]", "Substituir Nao") { AllowNone = true };
            rep.Keywords.Default = "Substituir";
            PromptResult rr = ed.GetKeywords(rep);
            if (rr.Status == PromptStatus.Cancel || (rr.Status == PromptStatus.OK && rr.StringResult == "Nao"))
            {
                ed.Regen();
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }
        }

        TravessiaParams p = ParamsFrom(settings);
        if (!AskParams(ed, db, $"Cruzamento com {arms.Count} bracos", p, clicks: true))
        {
            ed.Regen();
            return;
        }
        SaveParams(settings, p);

        // Semi-elevada: os rebaixos dos bracos vao para a altura da lombofaixa (o trecho nao muda).
        var plan = new List<(RebaixoInfo R, double S1, double S2, double H, string Text)>();
        var notes = new List<string>();
        TravessiaParams pc = p.Copy();
        pc.Centralizar = false;
        foreach (RebaixoInfo r in arms.SelectMany(a => a.Rebaixos).Distinct())
        {
            if (PlanFor(r, (r.S1 + r.S2) / 2.0, pc, notes) is { } item)
                plan.Add(item);
        }

        // Resumo e confirmacao (da para tirar os triangulos de um braco, ex. saida de via de mao unica).
        while (true)
        {
            ed.WriteMessage($"\n\nCruzamento {p.TipoTexto} pelos cliques, {arms.Count} braco(s), num plato so:");
            for (int i = 0; i < arms.Count; i++)
            {
                ClickArm a = arms[i];
                ed.WriteMessage($"\n  braco {i + 1}: borda de {MFTravessia.N(Dist(a.P1, a.P2))} m; rebaixos {(a.Rebaixos.Count > 0 ? string.Join(", ", a.Rebaixos.Select(r => r.Label)) : "nenhum")}; " +
                                (a.FaixaAte > a.FaixaDe + 0.05 ? $"faixa de {MFTravessia.N(a.FaixaDe)} a {MFTravessia.N(a.FaixaAte)} m da borda para dentro" : "sem faixa") +
                                $"; triangulos {(a.Triangulos ? "sim" : "nao")}");
                foreach (string n in a.Notes)
                    ed.WriteMessage($"\n     {n}");
            }
            ed.WriteMessage("\n  O que cada medida e neste modo:");
            ed.WriteMessage("\n   - borda de cada braco: a reta entre os dois pontos que voce clicou (onde comeca a rampa dos carros);");
            ed.WriteMessage($"\n   - rampa: {MFTravessia.N(p.Rampa)} m para fora de cada borda, de meio-fio a meio-fio; viga e triangulos acompanham a borda;");
            ed.WriteMessage($"\n   - plato: toda a regiao entre as bordas, limitada pelo meio-fio (seguindo as curvas das esquinas); topo = superficie de topo + {(p.Tipo == TravessiaTipo.SemiElevada ? MFTravessia.Cm(p.Altura) : "altura do meio-fio")};");
            ed.WriteMessage("\n   - faixa de pedestres: um retangulo reto por braco, no trecho dos rebaixos dele, listras no sentido dos carros (a medida Plataforma nao e usada aqui);");
            ed.WriteMessage($"\n   - sarjeta: {p.CoberturaTexto}{(p.Tampa ? " so nos trechos de meio-fio rebaixado que encostam no plato (meio-fio normal fica sem grelha, com aviso)" : "")}.");
            foreach (string n in notes)
                ed.WriteMessage("\n  " + n);
            if (plan.Count == 0)
                ed.WriteMessage("\n  Rebaixos: nada muda.");
            foreach (var item in plan)
                ed.WriteMessage("\n  Muda no corredor: " + item.Text);
            if (existing.Count > 0)
                ed.WriteMessage($"\n  Substitui (apaga) as travessias que ja estavam no cruzamento: {string.Join("; ", existing.Select(d => d.LabelA + "-" + d.LabelB))}.");
            ed.WriteMessage("\n  Para desfazer: U (ou Ctrl+Z) logo em seguida desfaz tudo (rebaixos e desenho).");
            var confirm = new PromptKeywordOptions("\nCriar o cruzamento? [Sim/Nao/Triangulos]", "Sim Nao Triangulos") { AllowNone = true };
            confirm.Keywords.Default = "Sim";
            PromptResult ok = ed.GetKeywords(confirm);
            if (ok.Status == PromptStatus.Cancel || (ok.Status == PromptStatus.OK && ok.StringResult == "Nao"))
            {
                ed.Regen();
                ed.WriteMessage("\nNada foi feito.\n");
                return;
            }
            if (ok.Status == PromptStatus.OK && ok.StringResult == "Triangulos")
            {
                var io = new PromptIntegerOptions($"\nNumero do braco para ligar/desligar os triangulos da rampa (1 a {arms.Count})")
                {
                    LowerLimit = 1,
                    UpperLimit = arms.Count,
                    AllowNone = true
                };
                PromptIntegerResult ir = ed.GetInteger(io);
                if (ir.Status == PromptStatus.OK)
                    arms[ir.Value - 1].Triangulos = !arms[ir.Value - 1].Triangulos;
                continue;
            }
            break;
        }
        ed.Regen();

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
            var failed = new List<string>();
            for (int i = 0; i < arms.Count; i++)
            {
                ClickArm a = arms[i];
                string label1 = SideLabel(a, a.P1, $"B{i + 1}.1"), label2 = SideLabel(a, a.P2, $"B{i + 1}.2");
                TravessiaParams pp = p.Copy();
                pp.Esconsa = true;
                pp.RampasPerpendiculares = false;
                pp.Centralizar = false;
                pp.BordaClicada = true;
                pp.Triangulos = a.Triangulos;
                pp.FaixaDe = a.FaixaDe;
                pp.FaixaAte = a.FaixaAte;
                // Plataforma do braco: da borda ate o fim da faixa (so ela fica sob a faixa; o plato e o da uniao).
                pp.Plataforma = Math.Max(1.0, a.FaixaAte + 0.5);
                try
                {
                    double span = pp.Plataforma + pp.Rampa + 4.0;
                    TravessiaSide s1 = MFTravessia.ReadSide(db, a.L1.CorridorId, a.L1.BaselineKey, a.L1.Subassembly, a.L1.Left, label1, a.P1, a.St1, a.St1 - span, a.St1 + span);
                    TravessiaSide s2 = MFTravessia.ReadSide(db, a.L2.CorridorId, a.L2.BaselineKey, a.L2.Subassembly, a.L2.Left, label2, a.P2, a.St2, a.St2 - span, a.St2 + span);
                    Func<double, double, double?> road = MFTravessia.RoadSurface(db, new[] { a.L1.CorridorId, a.L2.CorridorId }, pp.Superficie, out string _);
                    RebaixoInfo? r1 = RebaixoAt(items, a.L1.CorridorId, a.L1.BaselineKey, a.L1.Left, a.St1);
                    RebaixoInfo? r2 = RebaixoAt(items, a.L2.CorridorId, a.L2.BaselineKey, a.L2.Left, a.St2);
                    TravessiaGeometry geo = MFTravessia.Build(s1, s2, pp, road, r1?.NormalHeight, r2?.NormalHeight, pp.Altura, pp.Altura, 0, center);
                    int sign = new Vector3d(a.Mid.X - center.X, a.Mid.Y - center.Y, 0).DotProduct(geo.Along) >= 0 ? 1 : -1;
                    foreach (string w in geo.Notes.Where(n => n.StartsWith("AVISO", StringComparison.Ordinal)))
                        ed.WriteMessage($"\n  braco {i + 1}: {w}");
                    var data = new MFTravessia.Stored
                    {
                        Id = Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant(),
                        Params = pp,
                        Origin = a.Mid,
                        CorridorA = s1.CorridorHandle,
                        BaselineA = s1.BaselineKey,
                        SubassemblyA = s1.SubassemblyName,
                        LeftA = s1.Left,
                        LabelA = label1,
                        CorridorB = s2.CorridorHandle,
                        BaselineB = s2.BaselineKey,
                        SubassemblyB = s2.SubassemblyName,
                        LeftB = s2.Left,
                        LabelB = label2,
                        AnchorA = a.P1,
                        AnchorB = a.P2,
                        OuterSign = sign
                    };
                    members.Add((data, geo));
                }
                catch (System.Exception ex)
                {
                    failed.Add($"braco {i + 1}: {ex.Message}");
                    PluginLog.Aviso(Mod, $"MFTRAVESSIACRUZAMENTO: braco {i + 1} nao montado: {ex.Message}");
                }
            }
            lap("meio-fio, superficie e geometria dos bracos");
            if (failed.Count > 0)
            {
                foreach (string f in failed)
                    ed.WriteMessage("\n  BRACO FORA: " + f);
                if (members.Count < 2)
                    throw new InvalidOperationException($"So {members.Count} braco(s) montaram; o cruzamento precisa de pelo menos 2 ({string.Join(" ", failed)})");
                ed.WriteMessage($"\n  O cruzamento sai com os outros {members.Count} bracos; o contorno pode ficar aberto onde falta o braco.");
            }
            string unionId = "U" + Guid.NewGuid().ToString("N").Substring(0, 11).ToUpperInvariant();
            string summary = MFTravessia.Unite(db, unionId, members, settings);
            lap("uniao (plato, rampas e planta)");
            string fim = $"Cruzamento {unionId} ({p.TipoTexto}, {arms.Count} bracos pelos cliques): {summary}";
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
    /// Rebaixos de cada braco: os que encostam no meio-fio de um dos dois lados (de 2 m para fora ate 20 m para
    /// dentro da borda). Um rebaixo fica no braco em que esta mais perto da borda.
    /// </summary>
    private static void AssignRebaixos(List<ClickArm> arms, List<RebaixoInfo> items)
    {
        foreach (RebaixoInfo r in items)
        {
            List<Point3d> pts = LoweredPoints(r).ToList();
            if (pts.Count == 0)
                continue;
            ClickArm? best = null;
            double bestT = double.MaxValue;
            foreach (ClickArm a in arms)
            {
                int ok = pts.Count(q =>
                {
                    double t = a.Inward(q);
                    return t is >= -2.0 and <= 20.0 && Math.Abs(Math.Abs(a.Side(q)) - (a.Width / 2.0)) <= 2.0;
                });
                if (ok * 2 < pts.Count)
                    continue;
                double tMin = pts.Min(a.Inward);
                if (tMin < bestT)
                {
                    bestT = tMin;
                    best = a;
                }
            }
            best?.Rebaixos.Add(r);
        }
    }

    /// <summary>Pontos da borda da pista no trecho rebaixado (S1-S2) do rebaixo.</summary>
    private static IEnumerable<Point3d> LoweredPoints(RebaixoInfo r)
    {
        var band = r.BandBetween(r.S1, r.S2);
        if (band.Count > 0)
            return band.Select(e => new Point3d(e.Inner.X, e.Inner.Y, 0));
        return new[] { new Point3d(r.P1.X, r.P1.Y, 0), new Point3d(r.P2.X, r.P2.Y, 0) };
    }

    /// <summary>Nome do lado do braco: o rebaixo do braco do mesmo lado da via que o clique (o mais perto); sem rebaixo ali, o padrao.</summary>
    private static string SideLabel(ClickArm a, Point3d click, string fallback)
    {
        int side = Math.Sign(a.Side(click));
        return a.Rebaixos
            .Select(r => (R: r, Pts: LoweredPoints(r).ToList()))
            .Where(x => x.Pts.Count > 0 && Math.Sign(x.Pts.Average(a.Side)) == side)
            .OrderBy(x => x.Pts.Min(q => Dist(q, click)))
            .Select(x => x.R.Label)
            .FirstOrDefault() ?? fallback;
    }

    private static Point3d Flat0(Point3d p) => new(p.X, p.Y, 0);

    private static double AngleDeg(Vector3d a, Vector3d b) =>
        Math.Acos(Math.Clamp(Math.Abs(a.DotProduct(b)), 0, 1)) * 180.0 / Math.PI;
}
