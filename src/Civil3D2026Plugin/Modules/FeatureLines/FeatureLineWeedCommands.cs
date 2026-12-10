using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.Settings;
using Civil3D2026Plugin.Infrastructure;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.FeatureLines;

/// <summary>
/// C3DWEEDFEATURES (10/12/2026, pedido do Heyvid: "uma COPIA, fiel e exata do comando" WEEDFEATURES, "apenas com um
/// botao para weed only elev points"). Mesmos prompts, mesma janela (medidas e textos tirados do AeccUiLandRes.dll),
/// mesma regra (medida no comando nativo, ver <see cref="FeatureLineWeedCalc"/>), mesmo preview (triangulo = PI,
/// circulo = ponto de elevacao; verde fica, vermelho sai) e os mesmos valores iniciais (settings do comando nativo
/// no desenho). A unica diferenca e a caixa "Weed only elevation points": ligada, nenhum PI sai.
/// </summary>
public sealed class FeatureLineWeedCommands
{
    private const string Mod = "C3DWEEDFEATURES";
    private const string PromptOne = "\nSelect a feature line, 3d polyline or polyline or";
    private const string PromptMany = "\nSelect feature lines, 3d polylines or polylines: ";

    private static bool? _onlyElevation;

    private enum Kind
    {
        FeatureLine,
        Polyline3d,
        Polyline,
    }

    private sealed class Target
    {
        public AcadDb.ObjectId Id;
        public Kind Kind;
        public List<WeedPoint> Points = new();
        public int First;
        public int Last;
        public int Vertices;
        public bool[] Removed = Array.Empty<bool>();
    }

    [CommandMethod(C3DCommands.FeatureLines.Weed, CommandFlags.Modal)]
    public void Weed()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        WeedGlyphs? glyphs = null;
        try
        {
            List<Target>? targets = Select(doc);
            if (targets is null || targets.Count == 0)
                return;

            WeedOptions options = ReadDefaults();
            (Func<double, string> angle, Func<double, string> grade, Func<double, string> length) fmt = ReadFormats();
            glyphs = new WeedGlyphs(targets.Select(t => (IReadOnlyList<WeedPoint>)t.Points).ToList());
            int total = targets.Sum(t => t.Vertices);

            int Recalc(WeedOptions o)
            {
                int n = 0;
                for (int i = 0; i < targets.Count; i++)
                {
                    Target t = targets[i];
                    t.Removed = FeatureLineWeedCalc.Weed(t.Points, o, t.First, t.Last);
                    n += t.Removed.Count(r => r);
                    glyphs.SetState(i, t.Removed, t.First, t.Last);
                }

                glyphs.Refresh();
                return n;
            }

            glyphs.Show();
            WeedOptions? chosen = OptionsForTest is not null
                ? OptionsForTest(options)
                : AskOptions(ed, options, total, Recalc, fmt);
            if (chosen is null)
                return;
            options = chosen;

            Recalc(options);
            glyphs.Close();
            glyphs = null;
            SaveDefaults(options);
            Apply(doc, targets);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "Weed", ex);
            ed.WriteMessage("\n" + Mod + ": " + ex.Message + "\n");
        }
        finally
        {
            glyphs?.Close();
        }
    }

    /// <summary>So para o teste sem tela (accoreconsole nao abre janela): devolve as opcoes no lugar da janela.</summary>
    internal static Func<WeedOptions, WeedOptions?>? OptionsForTest { get; set; }

    /// <summary>A janela; o botao de medir fecha a janela, pede o comprimento no desenho e reabre.</summary>
    private static WeedOptions? AskOptions(
        Editor ed,
        WeedOptions options,
        int total,
        Func<WeedOptions, int> recalc,
        (Func<double, string> angle, Func<double, string> grade, Func<double, string> length) fmt)
    {
        while (true)
        {
            using var dlg = new FeatureLineWeedDialog(options, total, recalc, fmt.angle, fmt.grade, fmt.length);
            DialogResult r = AcApp.ShowModalDialog(dlg);
            options = dlg.Options;
            if (r == DialogResult.Retry)
            {
                var po = new PromptDistanceOptions("\nSpecify length: ") { AllowNegative = false, AllowZero = true };
                PromptDoubleResult pr = ed.GetDistance(po);
                if (pr.Status == PromptStatus.OK)
                    options.Length = pr.Value;
                continue;
            }

            return r == DialogResult.OK ? options : null;
        }
    }

    // ------------------------------------------------------------------ selecao (mesmos prompts do nativo)

    private static List<Target>? Select(Document doc)
    {
        Editor ed = doc.Editor;
        var o = new PromptEntityOptions(PromptOne) { AllowNone = false };
        o.SetRejectMessage("\n*Invalid selection*");
        AddClasses(o);
        o.Keywords.Add("Multiple");
        o.Keywords.Add("Partial");
        o.AppendKeywordsToMessage = true;
        PromptEntityResult r = ed.GetEntity(o);

        var ids = new List<AcadDb.ObjectId>();
        Point3d? p1 = null;
        if (r.Status == PromptStatus.Keyword && r.StringResult == "Multiple")
        {
            var so = new PromptSelectionOptions { MessageForAdding = PromptMany };
            var filter = new SelectionFilter(new[] { new AcadDb.TypedValue((int)AcadDb.DxfCode.Start, "AECC_FEATURE_LINE,LWPOLYLINE,POLYLINE") });
            PromptSelectionResult sr = ed.GetSelection(so, filter);
            if (sr.Status != PromptStatus.OK)
                return null;
            ids.AddRange(sr.Value.GetObjectIds());
        }
        else if (r.Status == PromptStatus.Keyword && r.StringResult == "Partial")
        {
            var o2 = new PromptEntityOptions("\nSelect a feature line, 3d polyline or polyline: ");
            o2.SetRejectMessage("\n*Invalid selection*");
            AddClasses(o2);
            PromptEntityResult r2 = ed.GetEntity(o2);
            if (r2.Status != PromptStatus.OK)
                return null;
            ids.Add(r2.ObjectId);
            PromptPointResult a = ed.GetPoint(new PromptPointOptions("\nSpecify the start point: "));
            if (a.Status != PromptStatus.OK)
                return null;
            p1 = a.Value;
        }
        else if (r.Status == PromptStatus.OK)
        {
            ids.Add(r.ObjectId);
        }
        else
        {
            return null;
        }

        var targets = new List<Target>();
        bool notEditable = false;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (AcadDb.ObjectId id in ids)
            {
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Entity ent)
                    continue;
                Target? t = Read(tr, ent);
                if (t is null)
                    continue;
                if (!Editable(tr, ent))
                {
                    notEditable = true;
                    continue;
                }

                targets.Add(t);
            }

            tr.Commit();
        }

        if (notEditable)
            ed.WriteMessage("\nOne or more of the selected feature lines could not be weeded because they are not editable.");

        if (p1 is not null && targets.Count == 1)
        {
            Target t = targets[0];
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            double s = Param(t.Points, p1.Value.TransformBy(ucs));
            while (true)
            {
                PromptPointResult b = ed.GetPoint(new PromptPointOptions("\nSpecify the end point: "));
                if (b.Status != PromptStatus.OK)
                    return null;
                double e = Param(t.Points, b.Value.TransformBy(ucs));
                if (Math.Abs(e - s) < 1e-9)
                {
                    ed.WriteMessage("\nInvalid selection. The end point must be different then the start point.\n");
                    continue;
                }

                t.First = (int)Math.Floor(Math.Min(s, e) + 1e-9);
                t.Last = (int)Math.Ceiling(Math.Max(s, e) - 1e-9);
                t.Vertices = t.Last - t.First + 1;
                break;
            }
        }

        return targets;
    }

    private static void AddClasses(PromptEntityOptions o)
    {
        o.AddAllowedClass(typeof(CivilDb.FeatureLine), false);
        o.AddAllowedClass(typeof(AcadDb.Polyline), true);
        o.AddAllowedClass(typeof(AcadDb.Polyline3d), true);
    }

    private static bool Editable(AcadDb.Transaction tr, AcadDb.Entity ent)
    {
        try
        {
            if (ent is CivilDb.FeatureLine fl && fl.IsReferenceObject)
                return false;
            var layer = (AcadDb.LayerTableRecord)tr.GetObject(ent.LayerId, AcadDb.OpenMode.ForRead);
            return !layer.IsLocked;
        }
        catch
        {
            return true;
        }
    }

    private static Target? Read(AcadDb.Transaction tr, AcadDb.Entity ent)
    {
        var t = new Target { Id = ent.ObjectId };
        switch (ent)
        {
            case CivilDb.FeatureLine fl:
            {
                t.Kind = Kind.FeatureLine;
                Point3dCollection all = fl.GetPoints(FeatureLinePointType.AllPoints);
                Point3dCollection pis = fl.GetPoints(FeatureLinePointType.PIPoint);
                // PI = ponto que esta na lista de PIs, pela posicao em planta (as duas listas nem sempre vem na mesma
                // ordem: casar em sequencia deixava PIs marcados como ponto de elevacao, 10/12/2026).
                var cells = new Dictionary<(long, long), List<Point3d>>();
                foreach (Point3d q in pis)
                {
                    (long, long) key = ((long)Math.Floor(q.X * 100), (long)Math.Floor(q.Y * 100));
                    if (!cells.TryGetValue(key, out List<Point3d>? list))
                        cells[key] = list = new List<Point3d>();
                    list.Add(q);
                }

                foreach (Point3d p in all)
                {
                    long cx = (long)Math.Floor(p.X * 100), cy = (long)Math.Floor(p.Y * 100);
                    bool isPi = false;
                    for (long dx = -1; dx <= 1 && !isPi; dx++)
                    {
                        for (long dy = -1; dy <= 1 && !isPi; dy++)
                        {
                            if (!cells.TryGetValue((cx + dx, cy + dy), out List<Point3d>? list))
                                continue;
                            foreach (Point3d q in list)
                            {
                                if (Math.Abs(q.X - p.X) < 1e-5 && Math.Abs(q.Y - p.Y) < 1e-5)
                                {
                                    isPi = true;
                                    break;
                                }
                            }
                        }
                    }

                    t.Points.Add(new WeedPoint(p.X, p.Y, p.Z, isPi));
                }

                t.Vertices = t.Points.Count;
                break;
            }

            case AcadDb.Polyline3d p3 when p3.PolyType == AcadDb.Poly3dType.SimplePoly:
            {
                t.Kind = Kind.Polyline3d;
                foreach (AcadDb.ObjectId vid in p3)
                {
                    var v = (AcadDb.PolylineVertex3d)tr.GetObject(vid, AcadDb.OpenMode.ForRead);
                    t.Points.Add(new WeedPoint(v.Position.X, v.Position.Y, v.Position.Z, true));
                }

                t.Vertices = t.Points.Count;
                if (p3.Closed && t.Points.Count > 0)
                    t.Points.Add(t.Points[0]);
                break;
            }

            case AcadDb.Polyline pl:
            {
                t.Kind = Kind.Polyline;
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    Point3d p = pl.GetPoint3dAt(i);
                    t.Points.Add(new WeedPoint(p.X, p.Y, p.Z, true));
                }

                t.Vertices = t.Points.Count;
                if (pl.Closed && t.Points.Count > 0)
                    t.Points.Add(t.Points[0]);
                break;
            }

            default:
                return null;
        }

        t.First = 0;
        t.Last = t.Points.Count - 1;
        t.Removed = new bool[t.Points.Count];
        return t.Points.Count >= 2 ? t : null;
    }

    /// <summary>Posicao do ponto ao longo da linha (indice do vertice + fracao do trecho), em planta.</summary>
    private static double Param(IReadOnlyList<WeedPoint> pts, Point3d p)
    {
        double best = double.MaxValue, at = 0;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            double ax = pts[i].X, ay = pts[i].Y, dx = pts[i + 1].X - ax, dy = pts[i + 1].Y - ay;
            double len2 = (dx * dx) + (dy * dy);
            double f = len2 > 1e-18 ? Math.Clamp((((p.X - ax) * dx) + ((p.Y - ay) * dy)) / len2, 0, 1) : 0;
            double ex = ax + (f * dx) - p.X, ey = ay + (f * dy) - p.Y;
            double d = (ex * ex) + (ey * ey);
            if (d < best)
            {
                best = d;
                at = i + f;
            }
        }

        return at;
    }

    // ------------------------------------------------------------------ aplicar

    private static void Apply(Document doc, List<Target> targets)
    {
        int done = 0, failed = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using (doc.LockDocument())
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (Target t in targets)
            {
                if (!t.Removed.Any(r => r))
                    continue;
                AcadDb.DBObject obj = tr.GetObject(t.Id, AcadDb.OpenMode.ForWrite);
                int hi = Math.Min(t.Last, t.Removed.Length - 1), lo = Math.Max(t.First, 0);
                List<AcadDb.ObjectId>? vertexIds = obj is AcadDb.Polyline3d poly ? poly.Cast<AcadDb.ObjectId>().ToList() : null;

                // Pontos de elevacao: todos de uma vez. Um por um o Civil refaz a linha a cada ponto
                // (3562 pontos levaram 8 minutos; 400 pontos de uma linha de 800: 15 s um por um, 0,05 s assim).
                bool bulkDone = false;
                if (obj is CivilDb.FeatureLine flBulk)
                {
                    using var elev = new Point3dCollection();
                    for (int i = lo; i <= hi; i++)
                    {
                        if (t.Removed[i] && !t.Points[i].IsPi)
                            elev.Add(new Point3d(t.Points[i].X, t.Points[i].Y, t.Points[i].Z));
                    }

                    if (elev.Count > 0)
                    {
                        try
                        {
                            flBulk.DeleteElevationPoints(elev);
                            done += elev.Count;
                            bulkDone = true;
                        }
                        catch (System.Exception ex)
                        {
                            PluginLog.Erro(Mod, $"DeleteElevationPoints de {t.Id.Handle} ({elev.Count} pontos); vou um por um", ex);
                        }
                    }
                }

                for (int i = hi; i >= lo; i--)
                {
                    if (!t.Removed[i] || (bulkDone && !t.Points[i].IsPi))
                        continue;
                    try
                    {
                        WeedPoint w = t.Points[i];
                        switch (obj)
                        {
                            case CivilDb.FeatureLine fl:
                                var p = new Point3d(w.X, w.Y, w.Z);
                                if (w.IsPi)
                                    fl.DeletePIPoint(p);
                                else
                                    fl.DeleteElevationPoint(p);
                                break;
                            case AcadDb.Polyline3d:
                                if (vertexIds is not null && i < vertexIds.Count)
                                    tr.GetObject(vertexIds[i], AcadDb.OpenMode.ForWrite).Erase();
                                break;
                            case AcadDb.Polyline pl:
                                if (i > 0)
                                    pl.SetBulgeAt(i - 1, 0); // arco conta como corda, como no nativo
                                pl.RemoveVertexAt(i);
                                break;
                        }

                        done++;
                    }
                    catch (System.Exception ex)
                    {
                        failed++;
                        if (failed <= 5)
                            PluginLog.Erro(Mod, $"vertice {i} de {t.Id.Handle}", ex);
                    }
                }
            }

            tr.Commit();
        }

        PluginLog.Info(Mod, $"{done} vertice(s) removido(s) em {targets.Count} objeto(s); {failed} recusado(s) pelo Civil; {sw.Elapsed.TotalSeconds:0.00} s.");
        if (failed > 0)
            doc.Editor.WriteMessage($"\n{failed} vertices could not be weeded.");
    }

    // ------------------------------------------------------------------ valores iniciais (settings do comando nativo)

    private static string OnlyElevFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Civil3D2026Plugin", "weedfeatures.txt");

    private static WeedOptions ReadDefaults()
    {
        var o = new WeedOptions { Angle = 1 * Math.PI / 180, Grade = 0.01, Length = 1, Distance3D = 0.1 };
        try
        {
            var s = CivilApplication.ActiveDocument.Settings.GetSettings<SettingsCmdWeedFeatures>().FeatureLineWeed;
            o.UseAngle = s.ApplyAngleFactor.Value;
            o.Angle = s.AngleFactor.Value;
            o.UseGrade = s.ApplyGradeFactor.Value;
            o.Grade = s.GradeFactor.Value;
            o.UseLength = s.ApplyLengthFactor.Value;
            o.Length = s.LengthFactor.Value;
            o.UseDistance3D = s.ClosePointRemoval.Value;
            o.Distance3D = s.ClosePoint3DDistance.Value;
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "ler settings do WeedFeatures", ex);
        }

        if (_onlyElevation is null)
        {
            try
            {
                _onlyElevation = !File.Exists(OnlyElevFile) || File.ReadAllText(OnlyElevFile).Trim() != "0";
            }
            catch
            {
                _onlyElevation = true;
            }
        }

        o.OnlyElevationPoints = _onlyElevation.Value;
        return o;
    }

    private static void SaveDefaults(WeedOptions o)
    {
        try
        {
            var s = CivilApplication.ActiveDocument.Settings.GetSettings<SettingsCmdWeedFeatures>().FeatureLineWeed;
            s.ApplyAngleFactor.Value = o.UseAngle;
            s.AngleFactor.Value = o.Angle;
            s.ApplyGradeFactor.Value = o.UseGrade;
            s.GradeFactor.Value = o.Grade;
            s.ApplyLengthFactor.Value = o.UseLength;
            s.LengthFactor.Value = o.Length;
            s.ClosePointRemoval.Value = o.UseDistance3D;
            s.ClosePoint3DDistance.Value = o.Distance3D;
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, "gravar settings do WeedFeatures", ex);
        }

        _onlyElevation = o.OnlyElevationPoints;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(OnlyElevFile)!);
            File.WriteAllText(OnlyElevFile, o.OnlyElevationPoints ? "1" : "0");
        }
        catch
        {
            // preferencia so da sessao
        }
    }

    /// <summary>Formatos .NET dos tres campos, pela precisao dos settings do comando (como a janela nativa mostra).</summary>
    private static (Func<double, string> angle, Func<double, string> grade, Func<double, string> length) ReadFormats()
    {
        int pa = 4, pg = 2, pd = 3;
        string unit = "m";
        try
        {
            SettingsCmdWeedFeatures s = CivilApplication.ActiveDocument.Settings.GetSettings<SettingsCmdWeedFeatures>();
            pa = s.Angle.Precision.Value;
            pg = s.Grade.Precision.Value;
            pd = s.Distance.Precision.Value;
            string u = s.Distance.Unit.Value.ToString();
            unit = u.Contains("Meter", StringComparison.OrdinalIgnoreCase) ? "m" : u.Contains("Foot", StringComparison.OrdinalIgnoreCase) || u.Contains("Feet", StringComparison.OrdinalIgnoreCase) ? "'" : string.Empty;
        }
        catch
        {
            // padrao do template metrico
        }

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        static string Dec(int p) => p > 0 ? "." + new string('0', Math.Min(p, 8)) : string.Empty;
        string fa = "000" + Dec(pa), fg = "0" + Dec(pg), fd = "0" + Dec(pd);
        return (
            rad => (rad * 180 / Math.PI).ToString(fa, inv) + " (d)",
            frac => (frac * 100).ToString(fg, inv) + "%",
            len => len.ToString(fd, inv) + unit);
    }

    // ------------------------------------------------------------------ preview (igual ao nativo)

    /// <summary>Triangulo em cada PI e circulo em cada ponto de elevacao, tamanho fixo na tela; verde fica, vermelho sai.</summary>
    private sealed class WeedGlyphs : Transient
    {
        private readonly List<IReadOnlyList<WeedPoint>> _lines;
        private readonly List<bool[]> _removed = new();
        private readonly List<(int first, int last)> _range = new();
        private readonly IntegerCollection _vps = new();
        private bool _shown;

        public WeedGlyphs(List<IReadOnlyList<WeedPoint>> lines)
        {
            _lines = lines;
            foreach (IReadOnlyList<WeedPoint> l in lines)
            {
                _removed.Add(new bool[l.Count]);
                _range.Add((0, l.Count - 1));
            }
        }

        public void SetState(int line, bool[] removed, int first, int last)
        {
            _removed[line] = removed;
            _range[line] = (first, last);
        }

        public void Show()
        {
            TransientManager.CurrentTransientManager.AddTransient(this, TransientDrawingMode.DirectTopmost, 128, _vps);
            _shown = true;
        }

        public void Refresh()
        {
            if (!_shown)
                return;
            TransientManager.CurrentTransientManager.UpdateTransient(this, _vps);
            AcApp.UpdateScreen();
        }

        public void Close()
        {
            if (_shown)
            {
                _shown = false;
                try
                {
                    TransientManager.CurrentTransientManager.EraseTransient(this, _vps);
                    AcApp.UpdateScreen();
                }
                catch
                {
                    // desenho ja fechado
                }
            }

            Dispose();
        }

        protected override int SubSetAttributes(DrawableTraits traits) => 0;

        protected override bool SubWorldDraw(WorldDraw wd) => false;

        protected override void SubViewportDraw(ViewportDraw vd)
        {
            try
            {
                Matrix3d e2w = vd.Viewport.EyeToWorldTransform;
                Vector3d right = Vector3d.XAxis.TransformBy(e2w).GetNormal();
                Vector3d up = Vector3d.YAxis.TransformBy(e2w).GetNormal();
                Vector3d normal = Vector3d.ZAxis.TransformBy(e2w).GetNormal();
                using var tri = new Point3dCollection();
                double unit = -1;
                for (int l = 0; l < _lines.Count; l++)
                {
                    IReadOnlyList<WeedPoint> pts = _lines[l];
                    bool[] rem = _removed[l];
                    (int first, int last) = _range[l];
                    for (int i = Math.Max(first, 0); i <= last && i < pts.Count; i++)
                    {
                        var p = new Point3d(pts[i].X, pts[i].Y, pts[i].Z);
                        if (unit < 0)
                        {
                            double px = vd.Viewport.GetNumPixelsInUnitSquare(p).X;
                            unit = px > 1e-12 ? 1.0 / px : 1;
                        }

                        vd.SubEntityTraits.Color = (short)(i < rem.Length && rem[i] ? 1 : 3);
                        if (pts[i].IsPi)
                        {
                            double r = 20 * unit;
                            tri.Clear();
                            tri.Add(p + (up * r));
                            tri.Add(p - (up * (r * 0.5)) - (right * (r * 0.866)));
                            tri.Add(p - (up * (r * 0.5)) + (right * (r * 0.866)));
                            tri.Add(p + (up * r));
                            vd.Geometry.Polyline(tri, normal, IntPtr.Zero);
                        }
                        else
                        {
                            vd.Geometry.Circle(p, 14 * unit, normal);
                        }
                    }
                }
            }
            catch
            {
                // o preview nunca derruba o Civil
            }
        }
    }
}
