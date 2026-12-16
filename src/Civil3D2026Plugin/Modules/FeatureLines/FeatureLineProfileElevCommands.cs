using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.FeatureLines;

/// <summary>
/// C3DELEVPERFIL (10/12/2026, pedido do Heyvid): editar a elevacao de varios pontos de uma feature line de uma vez,
/// escolhendo o trecho no profile view (o do QUICKPROFILE ou qualquer outro em que a feature line apareca).
/// O trecho e escolhido como no SETFEATUREGRADE nativo (ponto inicial, ponto final), so que clicando no perfil; os
/// pontos ganham as marcas do preview do C3DWEEDFEATURES (triangulo = PI, circulo = ponto de elevacao; vermelho = no
/// trecho). Prompts e contas da opcao Grade copiados do SETFEATUREGRADE (rodado sem tela no accoreconsole: mantem a
/// elevacao inicial, a final sai por rampa %, talude, elevacao ou diferenca, e os pontos do meio sao interpolados
/// pela distancia em planta). As demais opcoes sao as do Elevation Editor: Raise/Lower, Flatten (Constant Elevation /
/// Constant Grade) e Elevations from Surface.
/// </summary>
public sealed class FeatureLineProfileElevCommands
{
    private const string Mod = "C3DELEVPERFIL";
    private const short ColorFree = 3; // verde, como no nativo
    private static double LastCurveStep; // fica de um comando para o outro; padrao 0 = nao divide (pedido de 16/12/2026)
    private const short ColorRange = 1; // vermelho
    private const short ColorCurve = 2; // amarelo: previa da curva
    private const short ColorPvi = 8; // cinza: tangentes ate o PIV

    private sealed class Node
    {
        public Point3d P;
        public bool IsPi;
        public double Dist; // distancia em planta desde o inicio
        public bool InView;
        public Point3d V; // posicao no profile view
        public bool HasStation;
        public double Station; // estaca no alinhamento do profile view
    }

    private sealed class Session
    {
        public AcadDb.ObjectId FeatureLineId;
        public AcadDb.ObjectId ViewId;
        public List<Node> Nodes = new();
        public AcadDb.Extents3d ViewExtents;
        public bool HasViewExtents;
        public int Start = -1; // ponto inicial ja escolhido
        public int End = -1; // ponto final (ou o que esta sob o cursor)
        public int Hover = -1;
        public AcadDb.ObjectId ReferenceId; // ultimo perfil de referencia da opcao Profile
        public double RefGrade = -3.0; // declividade (%) da referencia ate a feature line
        public double RefWidth = 0.0; // distancia horizontal entre a referencia e a feature line
        public bool MapOk; // (estaca, elevacao) -> posicao no profile view, linear
        public double MapSt0, MapZ0, MapX0, MapY0, MapKx, MapKy;
        public Action<Point3d>? Drag; // previa ao vivo da opcao Curve
        public List<FeaturePointGlyphs.Mark> OverlayMarks = new();
        public List<FeaturePointGlyphs.Link> OverlayLinks = new();

        public Point3d ToView(double station, double z) => new(MapX0 + ((station - MapSt0) * MapKx), MapY0 + ((z - MapZ0) * MapKy), 0);

        public double StationAt(double x) => MapSt0 + ((x - MapX0) / MapKx);
        public double CurveStep = LastCurveStep; // intervalo dos pontos de elevacao criados na curva (0 = so os pontos que existem)
        public Point3dCollection? Added; // pontos de elevacao novos da ultima opcao (Curve), com o Z final
    }

    [CommandMethod(C3DCommands.FeatureLines.ElevPerfil, CommandFlags.Modal)]
    public void EditInProfile()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        FeaturePointGlyphs? glyphs = null;
        PointMonitorEventHandler? monitor = null;
        try
        {
            Session? s = Select(doc);
            if (s is null)
                return;

            Func<double, string> elev = ReadElevationFormat();
            glyphs = new FeaturePointGlyphs();
            FeaturePointGlyphs g = glyphs;
            Paint(s, g);
            g.Show();

            bool pickingEnd = false;
            monitor = (_, e) =>
            {
                try
                {
                    if (s.Drag is not null)
                    {
                        s.Drag(e.Context.ComputedPoint);
                        Paint(s, g);
                        g.Refresh();
                        return;
                    }

                    int i = Nearest(s, e.Context.ComputedPoint);
                    if (pickingEnd)
                    {
                        if (i == s.End)
                            return;
                        s.End = i;
                    }
                    else
                    {
                        if (i == s.Hover)
                            return;
                        s.Hover = i;
                    }

                    Paint(s, g);
                    g.Refresh();
                }
                catch
                {
                    // o preview nunca derruba o Civil
                }
            };
            ed.PointMonitor += monitor;

            var history = new Stack<List<(Point3d P, bool IsPi)>>();
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            while (true)
            {
                s.Start = s.End = s.Hover = -1;
                pickingEnd = false;
                Paint(s, g);
                g.Refresh();

                var po = new PromptPointOptions("\nSpecify the start point or") { AllowNone = true };
                po.Keywords.Add("All");
                po.Keywords.Add("Curve");
                if (history.Count > 0)
                    po.Keywords.Add("Undo");
                po.AppendKeywordsToMessage = true;
                PromptPointResult r1 = ed.GetPoint(po);
                if (r1.Status == PromptStatus.Keyword && r1.StringResult == "Undo")
                {
                    if (Restore(doc, s, history.Pop()))
                        ed.WriteMessage("\nLast elevation edit undone.");
                    continue;
                }

                if (r1.Status == PromptStatus.Keyword && r1.StringResult == "Curve")
                {
                    try
                    {
                        CurveMode(doc, s, g, elev, history);
                    }
                    finally
                    {
                        s.Drag = null;
                        s.OverlayMarks.Clear();
                        s.OverlayLinks.Clear();
                    }

                    continue;
                }

                if (r1.Status == PromptStatus.Keyword && r1.StringResult == "All")
                {
                    s.Start = 0;
                    s.End = s.Nodes.Count - 1;
                }
                else if (r1.Status == PromptStatus.OK)
                {
                    s.Start = s.End = Nearest(s, r1.Value.TransformBy(ucs));
                    s.Hover = -1;
                    pickingEnd = true;
                    Paint(s, g);
                    g.Refresh();
                    bool ok = false;
                    while (true)
                    {
                        PromptPointResult r2 = ed.GetPoint(new PromptPointOptions("\nSpecify the end point: "));
                        if (r2.Status != PromptStatus.OK)
                            break;
                        int b = Nearest(s, r2.Value.TransformBy(ucs));
                        if (b == s.Start)
                        {
                            ed.WriteMessage("\nInvalid selection. The end point must be different then the start point.\n");
                            continue;
                        }

                        s.End = b;
                        ok = true;
                        break;
                    }

                    pickingEnd = false;
                    if (!ok)
                        break;
                }
                else
                {
                    break;
                }

                Paint(s, g);
                g.Refresh();
                Node a = s.Nodes[s.Start], z = s.Nodes[s.End];
                ed.WriteMessage($"\nStart Elevation {elev(a.P.Z)},  End Elevation {elev(z.P.Z)},  Distance {elev(Math.Abs(z.Dist - a.Dist))}\n");

                s.Added = null;
                Dictionary<int, double>? change = AskOption(doc, s, elev);
                if (change is null || (change.Count == 0 && (s.Added is null || s.Added.Count == 0)))
                    continue;
                var before = s.Nodes.Select(n => (n.P, n.IsPi)).ToList();
                if (Apply(doc, s, change, s.Added))
                    history.Push(before);
                s.Added = null;
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "EditInProfile", ex);
            ed.WriteMessage("\n" + Mod + ": " + ex.Message + "\n");
        }
        finally
        {
            if (monitor is not null)
                ed.PointMonitor -= monitor;
            glyphs?.Close();
        }
    }

    // ------------------------------------------------------------------ opcoes

    /// <summary>Pergunta a opcao e devolve a nova elevacao de cada ponto do trecho (indice -> Z); null = nada a fazer.</summary>
    private static Dictionary<int, double>? AskOption(Document doc, Session s, Func<double, string> elev)
    {
        Editor ed = doc.Editor;
        var ko = new PromptKeywordOptions("\nSpecify option") { AllowNone = true };
        ko.Keywords.Add("Grade");
        ko.Keywords.Add("Elevation");
        ko.Keywords.Add("Raise");
        ko.Keywords.Add("Flatten");
        ko.Keywords.Add("Surface");
        ko.Keywords.Add("Profile");
        ko.Keywords.Add("eXit");
        ko.Keywords.Default = "Grade";
        ko.AppendKeywordsToMessage = true;
        PromptResult r = ed.GetKeywords(ko);
        if (r.Status != PromptStatus.OK)
            return null;

        int lo = Math.Min(s.Start, s.End), hi = Math.Max(s.Start, s.End);
        Node a = s.Nodes[s.Start], z = s.Nodes[s.End];
        double run = Math.Abs(z.Dist - a.Dist);
        var res = new Dictionary<int, double>();

        void Ramp(double z0, double z1)
        {
            for (int i = lo; i <= hi; i++)
            {
                double f = run > 1e-9 ? Math.Abs(s.Nodes[i].Dist - a.Dist) / run : 0;
                res[i] = z0 + ((z1 - z0) * f);
            }
        }

        switch (r.StringResult)
        {
            case "Grade":
            {
                // igual ao SETFEATUREGRADE: elevacao do inicio, depois rampa / talude / elevacao / diferenca do fim
                double? z0 = AskDouble(ed, "\nSpecify elevation", a.P.Z, elev(a.P.Z));
                if (z0 is null)
                    return null;
                if (run < 1e-9)
                {
                    ed.WriteMessage("\nNo solution found.");
                    return null;
                }

                double z1 = z.P.Z;
                ed.WriteMessage("\n" + Status(run, z0.Value, z1, elev) + "\n");
                double grade = (z1 - z0.Value) / run * 100;
                // o valor entre <> so aparece pelo DefaultValue; Enter devolve esse valor arredondado, que nao muda nada
                double shown = Math.Round(grade, 2);
                var go = new PromptDoubleOptions("\nSpecify grade or") { AllowNone = true, AllowNegative = true, AllowZero = true, DefaultValue = shown, UseDefaultValue = true };
                go.Keywords.Add("Slope");
                go.Keywords.Add("Elevation");
                go.Keywords.Add("Difference");
                go.AppendKeywordsToMessage = true;
                PromptDoubleResult gr = ed.GetDouble(go);
                if (gr.Status == PromptStatus.OK && Math.Abs(gr.Value - shown) < 1e-9)
                {
                    // Enter: mantem a rampa mostrada
                }
                else if (gr.Status == PromptStatus.OK)
                {
                    z1 = z0.Value + (gr.Value / 100 * run);
                }
                else if (gr.Status == PromptStatus.None)
                {
                    // Enter: mantem a rampa mostrada (a elevacao final nao muda)
                }
                else if (gr.Status == PromptStatus.Keyword)
                {
                    switch (gr.StringResult)
                    {
                        case "Slope":
                        {
                            double cur = Math.Abs(z1 - z0.Value) > 1e-12 ? run / (z1 - z0.Value) : 0;
                            double? v = AskDouble(ed, "\nSpecify slope", cur, cur.ToString("0.00", CultureInfo.InvariantCulture));
                            if (v is null)
                                return null;
                            if (Math.Abs(v.Value) < 1e-12)
                            {
                                ed.WriteMessage("\nNo solution found.");
                                return null;
                            }

                            z1 = z0.Value + (run / v.Value);
                            break;
                        }

                        case "Elevation":
                        {
                            double? v = AskDouble(ed, "\nSpecify elevation", z1, elev(z1));
                            if (v is null)
                                return null;
                            z1 = v.Value;
                            break;
                        }

                        default:
                        {
                            double d = z1 - z0.Value;
                            double? v = AskDouble(ed, "\nSpecify elevation difference", d, d.ToString("0.000", CultureInfo.InvariantCulture));
                            if (v is null)
                                return null;
                            z1 = z0.Value + v.Value;
                            break;
                        }
                    }
                }
                else
                {
                    return null;
                }

                Ramp(z0.Value, z1);
                ed.WriteMessage("\n" + Status(run, z0.Value, z1, elev) + "\n");
                break;
            }

            case "Elevation":
            {
                double? v = AskDouble(ed, "\nSpecify elevation", a.P.Z, elev(a.P.Z));
                if (v is null)
                    return null;
                for (int i = lo; i <= hi; i++)
                    res[i] = v.Value;
                ed.WriteMessage($"\n{hi - lo + 1} points set to elevation {elev(v.Value)}");
                break;
            }

            case "Raise":
            {
                double? v = AskDouble(ed, "\nSpecify elevation difference", 0, "0.000");
                if (v is null || Math.Abs(v.Value) < 1e-12)
                    return null;
                for (int i = lo; i <= hi; i++)
                    res[i] = s.Nodes[i].P.Z + v.Value;
                ed.WriteMessage($"\n{hi - lo + 1} points were {(v.Value > 0 ? "raised" : "lowered")} {elev(Math.Abs(v.Value))}");
                break;
            }

            case "Flatten":
            {
                // janela Flatten do Elevation Editor: Constant Elevation / Constant Grade
                var fo = new PromptKeywordOptions("\nFlatten to constant") { AllowNone = true };
                fo.Keywords.Add("Elevation");
                fo.Keywords.Add("Grade");
                fo.Keywords.Default = "Grade";
                fo.AppendKeywordsToMessage = true;
                PromptResult fr = ed.GetKeywords(fo);
                if (fr.Status != PromptStatus.OK)
                    return null;
                if (fr.StringResult == "Elevation")
                    Ramp(a.P.Z, a.P.Z);
                else
                    Ramp(a.P.Z, z.P.Z);
                ed.WriteMessage("\n" + Status(run, a.P.Z, fr.StringResult == "Elevation" ? a.P.Z : z.P.Z, elev));
                break;
            }

            case "Surface":
            {
                AcadDb.ObjectId surfaceId = PickSurface(doc);
                if (surfaceId.IsNull)
                    return null;
                int outside = 0;
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var surf = (CivilDb.Surface)tr.GetObject(surfaceId, AcadDb.OpenMode.ForRead);
                    for (int i = lo; i <= hi; i++)
                    {
                        try
                        {
                            res[i] = surf.FindElevationAtXY(s.Nodes[i].P.X, s.Nodes[i].P.Y);
                        }
                        catch
                        {
                            outside++;
                        }
                    }

                    tr.Commit();
                }

                if (outside == 1)
                    ed.WriteMessage("\nThe point is not on the surface.");
                else if (outside > 1)
                    ed.WriteMessage($"\n{outside} points are not on the surface.");
                break;
            }

            case "Profile":
                if (!FromReference(doc, s, lo, hi, elev, res))
                    return null;
                break;

            default:
                return null;
        }

        // so o que muda de verdade
        foreach (int i in res.Keys.ToList())
        {
            if (Math.Abs(res[i] - s.Nodes[i].P.Z) < 1e-9)
                res.Remove(i);
        }

        return res;
    }

    /// <summary>
    /// Opcao Profile (16/12/2026, pedido do Heyvid): o greide de referencia desenhado no mesmo profile view comanda o
    /// trecho. Cada ponto do trecho fica com a elevacao da referencia na mesma estaca + diferenca, e a diferenca vem da
    /// declividade (%) vezes a distancia horizontal entre a referencia e a feature line (ex. eixo a 3,50 m do bordo com
    /// -3%: 0,105 m abaixo), ou e digitada direto (Difference). Assim o trecho fica paralelo ao greide, com a
    /// declividade constante.
    /// </summary>
    private static bool FromReference(Document doc, Session s, int lo, int hi, Func<double, string> elev, Dictionary<int, double> res)
    {
        Editor ed = doc.Editor;
        AcadDb.ObjectId alignmentId;
        var candidates = new List<(AcadDb.ObjectId Id, string Name)>();
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var pv = (CivilDb.ProfileView)tr.GetObject(s.ViewId, AcadDb.OpenMode.ForRead);
            alignmentId = pv.AlignmentId;
            var al = (CivilDb.Alignment)tr.GetObject(alignmentId, AcadDb.OpenMode.ForRead);
            foreach (AcadDb.ObjectId id in al.GetProfileIds())
            {
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Profile pf && pf.ProfileType == CivilDb.ProfileType.FG)
                    candidates.Add((id, pf.Name));
            }

            tr.Commit();
        }

        AcadDb.ObjectId refId = AcadDb.ObjectId.Null;
        if (!s.ReferenceId.IsNull && !s.ReferenceId.IsErased && candidates.Any(c => c.Id == s.ReferenceId))
            refId = s.ReferenceId;
        else if (candidates.Count == 1)
            refId = candidates[0].Id;

        string? refName = candidates.FirstOrDefault(c => c.Id == refId).Name;
        var po = new PromptEntityOptions(refId.IsNull ? "\nSelect the reference profile: " : $"\nSelect the reference profile <{refName}>: ") { AllowNone = !refId.IsNull };
        po.SetRejectMessage("\n*Invalid selection*");
        po.AddAllowedClass(typeof(CivilDb.Profile), false);
        while (true)
        {
            PromptEntityResult pr = ed.GetEntity(po);
            if (pr.Status == PromptStatus.None && !refId.IsNull)
                break;
            if (pr.Status != PromptStatus.OK)
                return false;
            using AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction();
            var pf = (CivilDb.Profile)tr.GetObject(pr.ObjectId, AcadDb.OpenMode.ForRead);
            AcadDb.ObjectId pfAlignment = pf.AlignmentId;
            refName = pf.Name;
            tr.Commit();
            if (pfAlignment != alignmentId)
            {
                ed.WriteMessage("\nThe profile is not in this profile view.");
                continue;
            }

            refId = pr.ObjectId;
            break;
        }

        s.ReferenceId = refId;

        // diferenca atual no ponto inicial do trecho (para mostrar e para o Enter da opcao Difference)
        double? currentDiff = null;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var pf = (CivilDb.Profile)tr.GetObject(refId, AcadDb.OpenMode.ForRead);
            Node a = s.Nodes[s.Start];
            if (a.HasStation)
            {
                try
                {
                    currentDiff = a.P.Z - pf.ElevationAt(a.Station);
                }
                catch
                {
                    // ponto inicial fora do perfil de referencia
                }
            }

            tr.Commit();
        }

        if (currentDiff is not null)
            ed.WriteMessage($"\nReference profile {refName},  Current difference {elev(currentDiff.Value)}");

        var inv = CultureInfo.InvariantCulture;
        var go = new PromptDoubleOptions("\nSpecify grade from reference (%) or") { AllowNone = true, AllowNegative = true, AllowZero = true, DefaultValue = s.RefGrade, UseDefaultValue = true };
        go.Keywords.Add("Difference");
        go.AppendKeywordsToMessage = true;
        PromptDoubleResult gr = ed.GetDouble(go);
        double diff;
        if (gr.Status == PromptStatus.Keyword)
        {
            double d0 = currentDiff ?? 0;
            double? v = AskDouble(ed, "\nSpecify elevation difference", d0, d0.ToString("0.000", inv));
            if (v is null)
                return false;
            diff = v.Value;
        }
        else if (gr.Status == PromptStatus.OK || gr.Status == PromptStatus.None)
        {
            double grade = gr.Status == PromptStatus.OK ? gr.Value : s.RefGrade;
            double? w = AskDouble(ed, "\nSpecify horizontal distance to reference", s.RefWidth, s.RefWidth.ToString("0.000", inv));
            if (w is null)
                return false;
            if (w.Value < 0)
            {
                ed.WriteMessage("\nThe distance must be positive.");
                return false;
            }

            s.RefGrade = grade;
            s.RefWidth = w.Value;
            diff = grade / 100 * w.Value;
        }
        else
        {
            return false;
        }

        int outside = 0;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var pf = (CivilDb.Profile)tr.GetObject(refId, AcadDb.OpenMode.ForRead);
            for (int i = lo; i <= hi; i++)
            {
                Node n = s.Nodes[i];
                if (!n.HasStation)
                {
                    outside++;
                    continue;
                }

                try
                {
                    res[i] = pf.ElevationAt(n.Station) + diff;
                }
                catch
                {
                    outside++;
                }
            }

            tr.Commit();
        }

        if (outside == 1)
            ed.WriteMessage("\n1 point is outside the reference profile.");
        else if (outside > 1)
            ed.WriteMessage($"\n{outside} points are outside the reference profile.");
        ed.WriteMessage($"\n{res.Count} points set from {refName},  Difference {elev(diff)}\n");
        PluginLog.Info(Mod, $"opcao Profile: referencia {refName}, diferenca {diff.ToString("0.000", inv)}, {res.Count} ponto(s), {outside} fora.");
        return true;
    }

    /// <summary>
    /// Opcao Curve (16/12/2026, pedido do Heyvid): concordancia vertical direto na feature line. Duas tangentes, cada
    /// uma por dois pontos da linha; o encontro delas e o PIV. Puxando o cursor, a distancia em estaca ate o PIV e a
    /// metade do comprimento da curva (parabola simetrica) e a previa mostra ao vivo como a linha fica. Ao clicar, os
    /// pontos entre os extremos das tangentes vao para tangente + curva + tangente, e a curva ganha pontos de elevacao
    /// novos no intervalo pedido (a feature line so tem retas entre pontos).
    /// </summary>
    private static void CurveMode(Document doc, Session s, FeaturePointGlyphs g, Func<double, string> elev, Stack<List<(Point3d P, bool IsPi)>> history)
    {
        Editor ed = doc.Editor;
        var inv = CultureInfo.InvariantCulture;
        if (!s.MapOk)
        {
            ed.WriteMessage("\nThe curve option needs the feature line shown in the profile view.");
            return;
        }

        Matrix3d ucs = ed.CurrentUserCoordinateSystem;
        string[] ask =
        {
            "\nSpecify the first tangent start point: ", "\nSpecify the first tangent end point: ",
            "\nSpecify the second tangent start point: ", "\nSpecify the second tangent end point: ",
        };
        int[] t = new int[4];
        for (int k = 0; k < 4; k++)
        {
            while (true)
            {
                PromptPointResult r = ed.GetPoint(new PromptPointOptions(ask[k]));
                if (r.Status != PromptStatus.OK)
                    return;
                int i = Nearest(s, r.Value.TransformBy(ucs));
                if (!s.Nodes[i].InView || !s.Nodes[i].HasStation)
                    continue;
                if (k % 2 == 1 && Math.Abs(s.Nodes[i].Station - s.Nodes[t[k - 1]].Station) < 1e-6)
                {
                    ed.WriteMessage("\nInvalid selection. The end point must be different then the start point.\n");
                    continue;
                }

                t[k] = i;
                break;
            }

            s.OverlayMarks.Add(new FeaturePointGlyphs.Mark(s.Nodes[t[k]].V, s.Nodes[t[k]].IsPi, ColorRange));
            if (k % 2 == 1)
                s.OverlayLinks.Add(new FeaturePointGlyphs.Link(s.Nodes[t[k - 1]].V, s.Nodes[t[k]].V, ColorCurve));
            s.Hover = -1;
            Paint(s, g);
            g.Refresh();
        }

        // cada tangente como (estaca, elevacao) crescente; a primeira e a de estaca menor
        (double S, double Z) P(int i) => (s.Nodes[i].Station, s.Nodes[i].P.Z);
        var a1 = P(t[0]);
        var a2 = P(t[1]);
        var b1 = P(t[2]);
        var b2 = P(t[3]);
        if (a1.S > a2.S)
            (a1, a2) = (a2, a1);
        if (b1.S > b2.S)
            (b1, b2) = (b2, b1);
        if (a1.S + a2.S > b1.S + b2.S)
            (a1, a2, b1, b2) = (b1, b2, a1, a2);
        double g1 = (a2.Z - a1.Z) / (a2.S - a1.S), g2 = (b2.Z - b1.Z) / (b2.S - b1.S);
        if (Math.Abs(g1 - g2) < 1e-9)
        {
            ed.WriteMessage("\nNo solution found. The tangents are parallel.");
            return;
        }

        double sp = (b1.Z - a1.Z + (g1 * a1.S) - (g2 * b1.S)) / (g1 - g2);
        double zp = a1.Z + (g1 * (sp - a1.S));
        double sFrom = a1.S, sTo = b2.S;
        double hMax = Math.Min(sp - sFrom, sTo - sp);
        if (hMax < 1e-6)
        {
            ed.WriteMessage("\nNo solution found. The tangents do not meet between the selected points.");
            return;
        }

        ed.WriteMessage($"\nPVI Elevation {elev(zp)},  Grade in {(g1 * 100).ToString("0.00", inv)},  Grade out {(g2 * 100).ToString("0.00", inv)},  Maximum curve length {elev(2 * hMax)}\n");

        // padrao: so os pontos que ja existem (None); um intervalo cria pontos de elevacao novos na curva
        var so = new PromptDoubleOptions($"\nSpecify spacing of new elevation points or [None] <{(s.CurveStep > 1e-9 ? s.CurveStep.ToString("0.000", inv) : "None")}>: ") { AllowNone = true, AllowNegative = false, AllowZero = true };
        so.Keywords.Add("None");
        PromptDoubleResult sr = ed.GetDouble(so);
        if (sr.Status == PromptStatus.Keyword)
            s.CurveStep = 0;
        else if (sr.Status == PromptStatus.OK)
            s.CurveStep = Math.Max(0, sr.Value);
        else if (sr.Status != PromptStatus.None)
            return;
        LastCurveStep = s.CurveStep;

        double h = hMax / 2;
        double Design(double st)
        {
            if (st <= sp - h || h < 1e-9)
                return zp + ((st <= sp ? g1 : g2) * (st - sp));
            if (st >= sp + h)
                return zp + (g2 * (st - sp));
            double x = st - (sp - h);
            return zp + (g1 * (st - sp)) + ((g2 - g1) * x * x / (4 * h));
        }

        int lo = t.Min(), hi = t.Max();
        bool InRange(int i) => i >= lo && i <= hi && s.Nodes[i].HasStation && s.Nodes[i].Station >= sFrom - 1e-6 && s.Nodes[i].Station <= sTo + 1e-6;

        void Preview()
        {
            s.OverlayMarks.Clear();
            s.OverlayLinks.Clear();
            const int Seg = 32;
            Point3d prev = s.ToView(sFrom, Design(sFrom));
            void To(double st)
            {
                Point3d p = s.ToView(st, Design(st));
                s.OverlayLinks.Add(new FeaturePointGlyphs.Link(prev, p, ColorCurve));
                prev = p;
            }

            To(sp - h);
            for (int k = 1; k <= Seg; k++)
                To(sp - h + (2 * h * k / Seg));
            To(sTo);
            // tangentes ate o PIV, para ver de onde a curva sai
            Point3d pvi = s.ToView(sp, zp);
            s.OverlayLinks.Add(new FeaturePointGlyphs.Link(s.ToView(sp - h, Design(sp - h)), pvi, ColorPvi));
            s.OverlayLinks.Add(new FeaturePointGlyphs.Link(pvi, s.ToView(sp + h, Design(sp + h)), ColorPvi));
            for (int i = lo; i <= hi; i++)
            {
                if (InRange(i))
                    s.OverlayMarks.Add(new FeaturePointGlyphs.Mark(s.ToView(s.Nodes[i].Station, Design(s.Nodes[i].Station)), s.Nodes[i].IsPi, ColorRange));
            }
        }

        void SetHalf(double v) => h = Math.Max(0, Math.Min(hMax, v));

        Preview();
        s.Drag = wcs =>
        {
            SetHalf(Math.Abs(s.StationAt(wcs.X) - sp));
            Preview();
        };
        Paint(s, g);
        g.Refresh();

        var po = new PromptPointOptions("\nSpecify curve end or") { AllowNone = false };
        po.Keywords.Add("Length");
        po.AppendKeywordsToMessage = true;
        PromptPointResult pr = ed.GetPoint(po);
        s.Drag = null;
        if (pr.Status == PromptStatus.Keyword)
        {
            double? len = AskDouble(ed, "\nSpecify curve length", 2 * h, elev(2 * h));
            if (len is null)
                return;
            SetHalf(Math.Abs(len.Value) / 2);
        }
        else if (pr.Status == PromptStatus.OK)
        {
            SetHalf(Math.Abs(s.StationAt(pr.Value.TransformBy(ucs).X) - sp));
        }
        else
        {
            return;
        }

        s.OverlayMarks.Clear();
        s.OverlayLinks.Clear();
        var change = new Dictionary<int, double>();
        for (int i = lo; i <= hi; i++)
        {
            if (!InRange(i))
                continue;
            double z = Design(s.Nodes[i].Station);
            if (Math.Abs(z - s.Nodes[i].P.Z) > 1e-9)
                change[i] = z;
        }

        // pontos de elevacao novos: inicio e fim da curva e um a cada intervalo, menos onde ja existe ponto (5 cm)
        var added = new Point3dCollection();
        if (s.CurveStep > 1e-9 && h > 1e-6)
        {
            var stations = new List<double>();
            for (int k = 0; sp - h + (k * s.CurveStep) < sp + h - 0.05; k++)
                stations.Add(sp - h + (k * s.CurveStep));
            stations.Add(sp + h);
            using AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction();
            var fl = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForRead);
            var curve = (AcadDb.Curve)(object)fl;
            for (int i = lo; i < hi; i++)
            {
                Node n0 = s.Nodes[i], n1 = s.Nodes[i + 1];
                if (!n0.HasStation || !n1.HasStation || n1.Dist - n0.Dist < 0.1 || Math.Abs(n1.Station - n0.Station) < 1e-9)
                    continue;
                foreach (double st in stations)
                {
                    // a estaca varia linearmente com a distancia entre dois pontos vizinhos
                    double f = (st - n0.Station) / (n1.Station - n0.Station);
                    double d = n0.Dist + (f * (n1.Dist - n0.Dist));
                    if (f <= 0 || f >= 1 || d - n0.Dist < 0.05 || n1.Dist - d < 0.05)
                        continue;
                    Point3d q;
                    try
                    {
                        q = curve.GetPointAtDist(d);
                    }
                    catch
                    {
                        continue;
                    }

                    added.Add(new Point3d(q.X, q.Y, Design(st)));
                }
            }

            tr.Commit();
        }

        var before = s.Nodes.Select(n => (n.P, n.IsPi)).ToList();
        int changed = change.Count, addedCount = added.Count;
        if (changed == 0 && addedCount == 0)
        {
            ed.WriteMessage("\nNo change: the points are already on the curve.");
            return;
        }

        if (!Apply(doc, s, change, added))
            return;
        history.Push(before);
        ed.WriteMessage($"\nCurve length {elev(2 * h)},  PVI Elevation {elev(zp)},  {changed} points set,  {addedCount} elevation points added.\n");
        PluginLog.Info(Mod, $"opcao Curve: PIV z {zp.ToString("0.000", inv)}, rampas {(g1 * 100).ToString("0.00", inv)}/{(g2 * 100).ToString("0.00", inv)} %, comprimento {(2 * h).ToString("0.000", inv)}, {changed} ponto(s), {addedCount} criado(s).");
    }

    /// <summary>
    /// Undo dentro do comando: volta a feature line para a foto tirada antes da edicao. Se so mudaram elevacoes, grava
    /// a diferenca; se a edicao criou pontos (opcao Curve), tira todos os pontos de elevacao, acerta os PIs e poe de
    /// volta os pontos de elevacao da foto, numa transacao so.
    /// </summary>
    private static bool Restore(Document doc, Session s, List<(Point3d P, bool IsPi)> old)
    {
        bool same = old.Count == s.Nodes.Count;
        for (int i = 0; same && i < old.Count; i++)
            same = Math.Abs(old[i].P.X - s.Nodes[i].P.X) < 1e-5 && Math.Abs(old[i].P.Y - s.Nodes[i].P.Y) < 1e-5;
        if (same)
        {
            var back = new Dictionary<int, double>();
            for (int i = 0; i < old.Count; i++)
            {
                if (Math.Abs(old[i].P.Z - s.Nodes[i].P.Z) > 1e-9)
                    back[i] = old[i].P.Z;
            }

            return Apply(doc, s, back);
        }

        Editor ed = doc.Editor;
        try
        {
            using (doc.LockDocument())
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                var fl = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForWrite);
                using var del = new Point3dCollection();
                foreach (Node n in s.Nodes.Where(n => !n.IsPi))
                    del.Add(n.P);
                if (del.Count > 0)
                    fl.DeleteElevationPoints(del);

                var oldPis = old.Where(o => o.IsPi).Select(o => o.P).ToList();
                Point3dCollection now = fl.GetPoints(FeatureLinePointType.AllPoints);
                if (now.Count < oldPis.Count)
                    throw new InvalidOperationException("PI count changed.");
                for (int k = 0; k < oldPis.Count && k < now.Count; k++)
                {
                    if (Math.Abs(now[k].Z - oldPis[k].Z) > 1e-9)
                        fl.SetPointElevation(k, oldPis[k].Z);
                }

                using var ins = new Point3dCollection();
                foreach (var o in old.Where(o => !o.IsPi))
                    ins.Add(o.P);
                if (ins.Count > 0)
                    fl.InsertElevationPoints(ins);

                if (ReadNodes(fl).Count != old.Count)
                    throw new InvalidOperationException("Point count changed during undo.");
                tr.Commit();
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"desfazer em {s.FeatureLineId.Handle}", ex);
            ed.WriteMessage("\nError: Unable to edit the object. " + ex.Message);
            return false;
        }

        Reload(doc, s);
        return true;
    }

    /// <summary>Linha de situacao do SETFEATUREGRADE: "Distance 125.000m,  Grade 3.60,  Slope 27.78:1,  Elevation 104.500m".</summary>
    private static string Status(double run, double z0, double z1, Func<double, string> elev)
    {
        var inv = CultureInfo.InvariantCulture;
        double grade = run > 1e-9 ? (z1 - z0) / run * 100 : 0;
        string slope = Math.Abs(z1 - z0) > 1e-12 ? (run / (z1 - z0)).ToString("0.00", inv) + ":1" : "Horizontal";
        return $"Distance {elev(run)},  Grade {grade.ToString("0.00", inv)},  Slope {slope},  Elevation {elev(z1)}";
    }

    private static double? AskDouble(Editor ed, string message, double current, string shown)
    {
        var o = new PromptDoubleOptions($"{message} <{shown}>: ") { AllowNone = true, AllowNegative = true, AllowZero = true };
        PromptDoubleResult r = ed.GetDouble(o);
        if (r.Status == PromptStatus.None)
            return current;
        return r.Status == PromptStatus.OK ? r.Value : null;
    }

    private static AcadDb.ObjectId PickSurface(Document doc)
    {
        Editor ed = doc.Editor;
        try
        {
            AcadDb.ObjectIdCollection all = CivilApplication.ActiveDocument.GetSurfaceIds();
            if (all.Count == 0)
            {
                ed.WriteMessage("\nThere are no surfaces in the drawing.");
                return AcadDb.ObjectId.Null;
            }

            if (all.Count == 1)
                return all[0];
        }
        catch
        {
            // segue para a escolha no desenho
        }

        var o = new PromptEntityOptions("\nSelect a surface: ");
        o.SetRejectMessage("\n*Invalid selection*");
        o.AddAllowedClass(typeof(CivilDb.Surface), false);
        PromptEntityResult r = ed.GetEntity(o);
        return r.Status == PromptStatus.OK ? r.ObjectId : AcadDb.ObjectId.Null;
    }

    // ------------------------------------------------------------------ aplicar

    /// <summary>
    /// Grava as elevacoes. <c>SetPointElevation</c> fica lento com muitos pontos de elevacao (802 pontos: 21 s; o Civil
    /// refaz a linha a cada chamada), entao os pontos de elevacao que mudam saem e voltam em lote com o Z novo
    /// (<c>DeleteElevationPoints</c> + <c>InsertElevationPoints</c>: 800 pontos em 0,07 s, mesma posicao) e so os PIs
    /// usam <c>SetPointElevation</c>. Qualquer erro aborta a transacao: a feature line fica como estava.
    /// </summary>
    private static bool Apply(Document doc, Session s, Dictionary<int, double> change, Point3dCollection? added = null)
    {
        int addCount = added?.Count ?? 0;
        if (change.Count == 0 && addCount == 0)
            return false;
        Editor ed = doc.Editor;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using (doc.LockDocument())
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                var fl = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForWrite);
                int changedPis = change.Keys.Count(i => s.Nodes[i].IsPi);
                int elevTotal = s.Nodes.Count(n => !n.IsPi);
                // muitos PIs numa linha cheia de pontos de elevacao: tira todos os pontos de elevacao durante a troca
                bool liftAll = (long)changedPis * elevTotal > 4000;

                using var del = new Point3dCollection();
                using var ins = new Point3dCollection();
                for (int i = 0; i < s.Nodes.Count; i++)
                {
                    Node n = s.Nodes[i];
                    if (n.IsPi)
                        continue;
                    bool changed = change.TryGetValue(i, out double nz);
                    if (!changed && !liftAll)
                        continue;
                    del.Add(n.P);
                    ins.Add(new Point3d(n.P.X, n.P.Y, changed ? nz : n.P.Z));
                }

                if (del.Count > 0)
                    fl.DeleteElevationPoints(del);

                if (changedPis > 0)
                {
                    Point3dCollection now = fl.GetPoints(FeatureLinePointType.AllPoints);
                    int k = 0;
                    for (int i = 0; i < s.Nodes.Count; i++)
                    {
                        Node n = s.Nodes[i];
                        if (!n.IsPi)
                            continue;
                        // as duas listas estao na mesma ordem: avanca ate o PI na lista atual
                        while (k < now.Count && (Math.Abs(now[k].X - n.P.X) > 1e-5 || Math.Abs(now[k].Y - n.P.Y) > 1e-5))
                            k++;
                        if (k >= now.Count)
                            throw new InvalidOperationException("PI not found after update.");
                        if (change.TryGetValue(i, out double nz))
                            fl.SetPointElevation(k, nz);
                        k++;
                    }
                }

                if (added is not null)
                {
                    foreach (Point3d q in added)
                        ins.Add(q);
                }

                if (ins.Count > 0)
                    fl.InsertElevationPoints(ins);

                if (ReadNodes(fl).Count != s.Nodes.Count + addCount)
                    throw new InvalidOperationException("Point count changed during update.");
                tr.Commit();
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"gravar {change.Count} elevacao(oes) em {s.FeatureLineId.Handle}", ex);
            ed.WriteMessage("\nError: Unable to edit the object. " + ex.Message);
            return false;
        }

        PluginLog.Info(Mod, $"{change.Count} elevacao(oes) gravada(s), {addCount} ponto(s) novo(s) em {s.FeatureLineId.Handle}; {sw.Elapsed.TotalSeconds:0.00} s.");
        Reload(doc, s);
        return true;
    }

    // ------------------------------------------------------------------ selecao

    private static Session? Select(Document doc)
    {
        Editor ed = doc.Editor;
        var o = new PromptEntityOptions("\nSelect a profile view or feature line: ") { AllowNone = false };
        o.SetRejectMessage("\n*Invalid selection*");
        o.AddAllowedClass(typeof(CivilDb.ProfileView), false);
        o.AddAllowedClass(typeof(CivilDb.Profile), false);
        o.AddAllowedClass(typeof(CivilDb.FeatureLine), false);
        PromptEntityResult r = ed.GetEntity(o);
        if (r.Status != PromptStatus.OK)
            return null;
        Point3d pick = r.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);

        var s = new Session();
        AcadDb.ObjectId alignmentId = AcadDb.ObjectId.Null;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            AcadDb.DBObject obj = tr.GetObject(r.ObjectId, AcadDb.OpenMode.ForRead);
            List<AcadDb.ObjectId> views = AllOf(tr, doc.Database, typeof(CivilDb.ProfileView));
            switch (obj)
            {
                case CivilDb.ProfileView pv:
                    s.ViewId = pv.ObjectId;
                    break;
                case CivilDb.Profile pf:
                {
                    // o perfil desenhado: o profile view e o que contem o clique (ou o unico do alinhamento)
                    var mine = views.Where(v => ((CivilDb.ProfileView)tr.GetObject(v, AcadDb.OpenMode.ForRead)).AlignmentId == pf.AlignmentId).ToList();
                    s.ViewId = mine.FirstOrDefault(v => Inside(Extents(tr, v), pick));
                    if (s.ViewId.IsNull && mine.Count > 0)
                        s.ViewId = mine[0];
                    break;
                }

                case CivilDb.FeatureLine fl:
                    s.FeatureLineId = fl.ObjectId;
                    // clicada dentro de um profile view (feature line projetada)?
                    s.ViewId = views.FirstOrDefault(v => Inside(Extents(tr, v), pick));
                    break;
            }

            if (s.ViewId.IsNull && !s.FeatureLineId.IsNull)
            {
                // feature line clicada em planta: o profile view cujo alinhamento segue a linha
                var picked = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForRead);
                List<Node> nodes = ReadNodes(picked);
                double length = picked.Length2D;
                var follow = views.Where(v => Follows(Alignment(tr, v), nodes, length) != 0).ToList();
                if (follow.Count == 1)
                    s.ViewId = follow[0];
            }

            tr.Commit();
        }

        if (s.ViewId.IsNull)
        {
            var o2 = new PromptEntityOptions("\nSelect a profile view: ");
            o2.SetRejectMessage("\n*Invalid selection*");
            o2.AddAllowedClass(typeof(CivilDb.ProfileView), false);
            PromptEntityResult r2 = ed.GetEntity(o2);
            if (r2.Status != PromptStatus.OK)
                return null;
            s.ViewId = r2.ObjectId;
        }

        if (s.FeatureLineId.IsNull)
        {
            // a feature line do profile view: a unica que segue o alinhamento dele (caso do QUICKPROFILE)
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                CivilDb.Alignment? al = Alignment(tr, s.ViewId);
                var follow = new List<AcadDb.ObjectId>();
                if (al is not null)
                {
                    AcadDb.Extents3d? box = TryExtents(al);
                    foreach (AcadDb.ObjectId id in AllOf(tr, doc.Database, typeof(CivilDb.FeatureLine)))
                    {
                        var fl = (CivilDb.FeatureLine)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                        AcadDb.Extents3d? fb = TryExtents(fl);
                        if (box is not null && fb is not null && !Overlap(box.Value, fb.Value, 1.0))
                            continue;
                        if (Follows(al, ReadNodes(fl), fl.Length2D) != 0)
                            follow.Add(id);
                    }
                }

                if (follow.Count == 1)
                    s.FeatureLineId = follow[0];
                tr.Commit();
            }
        }

        if (s.FeatureLineId.IsNull)
        {
            var o3 = new PromptEntityOptions("\nSelect a feature line: ");
            o3.SetRejectMessage("\n*Invalid selection*");
            o3.AddAllowedClass(typeof(CivilDb.FeatureLine), false);
            PromptEntityResult r3 = ed.GetEntity(o3);
            if (r3.Status != PromptStatus.OK)
                return null;
            s.FeatureLineId = r3.ObjectId;
        }

        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            var fl = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForRead);
            string? blocked = null;
            if (fl.IsReferenceObject)
                blocked = "Error: Unable to edit the object.";
            else if (((AcadDb.LayerTableRecord)tr.GetObject(fl.LayerId, AcadDb.OpenMode.ForRead)).IsLocked)
                blocked = "The layer is locked";
            tr.Commit();
            if (blocked is not null)
            {
                ed.WriteMessage("\n" + blocked);
                return null;
            }
        }

        Reload(doc, s);
        if (s.Nodes.Count < 2)
            return null;
        if (!s.Nodes.Any(n => n.InView))
        {
            ed.WriteMessage("\nThe feature line is outside of the profile view's extent.");
            return null;
        }

        return s;
    }

    /// <summary>Le os pontos da feature line e onde cada um cai no profile view.</summary>
    private static void Reload(Document doc, Session s)
    {
        using AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction();
        var fl = (CivilDb.FeatureLine)tr.GetObject(s.FeatureLineId, AcadDb.OpenMode.ForRead);
        s.Nodes = ReadNodes(fl);
        var pv = (CivilDb.ProfileView)tr.GetObject(s.ViewId, AcadDb.OpenMode.ForRead);
        var al = (CivilDb.Alignment)tr.GetObject(pv.AlignmentId, AcadDb.OpenMode.ForRead);
        AcadDb.Extents3d? ext = TryExtents(pv);
        s.HasViewExtents = ext is not null;
        if (ext is not null)
            s.ViewExtents = ext.Value;

        int follows = Follows(al, s.Nodes, fl.Length2D);
        double st0 = pv.StationStart, st1 = pv.StationEnd;
        s.MapOk = false;
        try
        {
            double zb = pv.ElevationMin, xa = 0, ya = 0, xb = 0, yb = 0, xc = 0, yc = 0;
            pv.FindXYAtStationAndElevation(st0, zb, ref xa, ref ya);
            pv.FindXYAtStationAndElevation(st1, zb, ref xb, ref yb);
            pv.FindXYAtStationAndElevation(st0, zb + 1, ref xc, ref yc);
            if (Math.Abs(st1 - st0) > 1e-9 && Math.Abs(xb - xa) > 1e-9 && Math.Abs(yc - ya) > 1e-9)
            {
                s.MapSt0 = st0;
                s.MapZ0 = zb;
                s.MapX0 = xa;
                s.MapY0 = ya;
                s.MapKx = (xb - xa) / (st1 - st0);
                s.MapKy = yc - ya;
                s.MapOk = true;
            }
        }
        catch
        {
            // sem o mapeamento a opcao Curve avisa e nao roda
        }

        foreach (Node n in s.Nodes)
        {
            double station, offset = 0;
            if (follows > 0)
            {
                station = al.StartingStation + n.Dist;
            }
            else if (follows < 0)
            {
                station = al.EndingStation - n.Dist;
            }
            else
            {
                try
                {
                    station = 0;
                    al.StationOffset(n.P.X, n.P.Y, ref station, ref offset);
                }
                catch
                {
                    continue; // o ponto nao projeta no alinhamento
                }
            }

            n.Station = station;
            n.HasStation = true;
            if (station < Math.Min(st0, st1) - 1e-6 || station > Math.Max(st0, st1) + 1e-6)
                continue;
            double x = 0, y = 0;
            try
            {
                pv.FindXYAtStationAndElevation(station, n.P.Z, ref x, ref y);
            }
            catch
            {
                continue;
            }

            n.V = new Point3d(x, y, 0);
            n.InView = true;
        }

        tr.Commit();
    }

    private static List<Node> ReadNodes(CivilDb.FeatureLine fl)
    {
        var nodes = new List<Node>();
        Point3dCollection all = fl.GetPoints(FeatureLinePointType.AllPoints);
        Point3dCollection pis = fl.GetPoints(FeatureLinePointType.PIPoint);
        // PI = ponto que esta na lista de PIs, pela posicao em planta (igual ao C3DWEEDFEATURES)
        var cells = new HashSet<(long, long)>();
        foreach (Point3d q in pis)
            cells.Add(((long)Math.Round(q.X * 1e4), (long)Math.Round(q.Y * 1e4)));
        var curve = (AcadDb.Curve)(object)fl;
        double total = fl.Length2D, last = 0;
        for (int i = 0; i < all.Count; i++)
        {
            Point3d p = all[i];
            long cx = (long)Math.Round(p.X * 1e4), cy = (long)Math.Round(p.Y * 1e4);
            bool isPi = false;
            for (long dx = -1; dx <= 1 && !isPi; dx++)
            {
                for (long dy = -1; dy <= 1 && !isPi; dy++)
                    isPi = cells.Contains((cx + dx, cy + dy));
            }

            double d;
            try
            {
                d = curve.GetDistAtPoint(p);
            }
            catch
            {
                d = last;
            }

            // linha fechada: o ultimo ponto repete o primeiro e a distancia dele e o comprimento todo
            if (i == all.Count - 1 && i > 0 && d < last - 1e-6)
                d = total;
            last = d;
            nodes.Add(new Node { P = p, IsPi = isPi, Dist = d });
        }

        // linha fechada: a lista repete o primeiro ponto no fim; e o mesmo vertice, entao fica so o primeiro
        if (nodes.Count > 2 && Math.Abs(nodes[0].P.X - nodes[^1].P.X) < 1e-5 && Math.Abs(nodes[0].P.Y - nodes[^1].P.Y) < 1e-5)
            nodes.RemoveAt(nodes.Count - 1);

        return nodes;
    }

    /// <summary>1 = o alinhamento segue a feature line (mesmo sentido), -1 = sentido contrario, 0 = nao segue.</summary>
    private static int Follows(CivilDb.Alignment? al, List<Node> nodes, double total)
    {
        if (al is null || nodes.Count < 2)
            return 0;
        try
        {
            if (Math.Abs(al.Length - total) > Math.Max(0.01, total * 1e-4))
                return 0;
            int dir = 0;
            foreach (int i in new[] { 0, nodes.Count / 2, nodes.Count - 1 })
            {
                double st = 0, off = 0;
                al.StationOffset(nodes[i].P.X, nodes[i].P.Y, ref st, ref off);
                if (Math.Abs(off) > 0.01)
                    return 0;
                if (i == 0 || i == nodes.Count - 1)
                {
                    // nas pontas de linha fechada a estaca pode sair no outro extremo
                    continue;
                }

                if (Math.Abs(st - (al.StartingStation + nodes[i].Dist)) < 0.02)
                    dir = 1;
                else if (Math.Abs(st - (al.EndingStation - nodes[i].Dist)) < 0.02)
                    dir = -1;
                else
                    return 0;
            }

            if (dir == 0)
            {
                // so dois pontos: decide pela ponta inicial
                double st = 0, off = 0;
                al.StationOffset(nodes[0].P.X, nodes[0].P.Y, ref st, ref off);
                dir = Math.Abs(st - al.StartingStation) <= Math.Abs(st - al.EndingStation) ? 1 : -1;
            }

            return dir;
        }
        catch
        {
            return 0;
        }
    }

    private static CivilDb.Alignment? Alignment(AcadDb.Transaction tr, AcadDb.ObjectId viewId)
    {
        try
        {
            var pv = (CivilDb.ProfileView)tr.GetObject(viewId, AcadDb.OpenMode.ForRead);
            return tr.GetObject(pv.AlignmentId, AcadDb.OpenMode.ForRead) as CivilDb.Alignment;
        }
        catch
        {
            return null;
        }
    }

    private static List<AcadDb.ObjectId> AllOf(AcadDb.Transaction tr, AcadDb.Database db, Type type)
    {
        RXClass cls = RXObject.GetClass(type);
        var list = new List<AcadDb.ObjectId>();
        var space = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId id in space)
        {
            if (id.ObjectClass.IsDerivedFrom(cls))
                list.Add(id);
        }

        return list;
    }

    private static AcadDb.Extents3d? Extents(AcadDb.Transaction tr, AcadDb.ObjectId id) =>
        TryExtents((AcadDb.Entity)tr.GetObject(id, AcadDb.OpenMode.ForRead));

    private static AcadDb.Extents3d? TryExtents(AcadDb.Entity ent)
    {
        try
        {
            return ent.GeometricExtents;
        }
        catch
        {
            return null;
        }
    }

    private static bool Inside(AcadDb.Extents3d? e, Point3d p) =>
        e is not null && p.X >= e.Value.MinPoint.X && p.X <= e.Value.MaxPoint.X && p.Y >= e.Value.MinPoint.Y && p.Y <= e.Value.MaxPoint.Y;

    private static bool Overlap(AcadDb.Extents3d a, AcadDb.Extents3d b, double margin) =>
        a.MinPoint.X - margin <= b.MaxPoint.X && b.MinPoint.X - margin <= a.MaxPoint.X &&
        a.MinPoint.Y - margin <= b.MaxPoint.Y && b.MinPoint.Y - margin <= a.MaxPoint.Y;

    /// <summary>Ponto da feature line mais perto do clique: pela estaca se o clique foi no profile view, senao em planta.</summary>
    private static int Nearest(Session s, Point3d wcs)
    {
        bool inView = s.HasViewExtents && Inside(s.ViewExtents, wcs);
        int best = -1;
        double bd = double.MaxValue;
        for (int i = 0; i < s.Nodes.Count; i++)
        {
            Node n = s.Nodes[i];
            double d;
            if (inView)
            {
                if (!n.InView)
                    continue;
                d = Math.Abs(n.V.X - wcs.X) + (Math.Abs(n.V.Y - wcs.Y) * 1e-6);
            }
            else
            {
                double dx = n.P.X - wcs.X, dy = n.P.Y - wcs.Y;
                d = (dx * dx) + (dy * dy);
            }

            if (d < bd)
            {
                bd = d;
                best = i;
            }
        }

        return best < 0 ? 0 : best;
    }

    // ------------------------------------------------------------------ preview

    private static void Paint(Session s, FeaturePointGlyphs g)
    {
        int lo = -1, hi = -1;
        if (s.Start >= 0 && s.End >= 0)
        {
            lo = Math.Min(s.Start, s.End);
            hi = Math.Max(s.Start, s.End);
        }

        var marks = new List<FeaturePointGlyphs.Mark>(s.Nodes.Count * 2);
        var links = new List<FeaturePointGlyphs.Link>(s.Nodes.Count);
        int prev = -1;
        for (int i = 0; i < s.Nodes.Count; i++)
        {
            Node n = s.Nodes[i];
            bool hot = (i >= lo && i <= hi) || i == s.Hover;
            short color = hot ? ColorRange : ColorFree;
            marks.Add(new FeaturePointGlyphs.Mark(n.P, n.IsPi, color));
            if (!n.InView)
                continue;
            marks.Add(new FeaturePointGlyphs.Mark(n.V, n.IsPi, color));
            if (prev >= 0)
                links.Add(new FeaturePointGlyphs.Link(s.Nodes[prev].V, n.V, prev >= lo && i <= hi && lo >= 0 ? ColorRange : ColorFree));
            prev = i;
        }

        marks.AddRange(s.OverlayMarks);
        links.AddRange(s.OverlayLinks);
        g.Set(marks, links);
    }

    /// <summary>Elevacao e distancia como o Civil mostra na linha de comando (precisao do desenho, "m" ou "'").</summary>
    private static Func<double, string> ReadElevationFormat()
    {
        int precision = 3;
        string unit = "m";
        try
        {
            var amb = CivilApplication.ActiveDocument.Settings.DrawingSettings.AmbientSettings;
            precision = amb.Elevation.Precision.Value;
            string u = amb.Elevation.Unit.Value.ToString();
            unit = u.Contains("Meter", StringComparison.OrdinalIgnoreCase) ? "m" : u.Contains("Foot", StringComparison.OrdinalIgnoreCase) || u.Contains("Feet", StringComparison.OrdinalIgnoreCase) ? "'" : string.Empty;
        }
        catch
        {
            // padrao do template metrico
        }

        string fmt = "0" + (precision > 0 ? "." + new string('0', Math.Min(precision, 8)) : string.Empty);
        return v => v.ToString(fmt, CultureInfo.InvariantCulture) + unit;
    }
}
