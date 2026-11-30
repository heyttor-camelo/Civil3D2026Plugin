using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// C3DGIRARLEADERS: gira o texto dos leaders do Model (MLEADER e LEADER antigo com MTEXT) para que
/// fiquem horizontais na viewport, que pode estar girada (DVIEW TWist / VIEWTWIST / alinhar ao eixo).
/// Uma direcao do Model com angulo a aparece no papel com a + TwistAngle; o texto horizontal no papel
/// tem entao rotacao -TwistAngle no Model.
///
/// MLEADER: girado inteiro em torno do ponto onde a linha encontra o patamar (como o ROTATE faz:
/// texto e patamar juntos) e depois as pontas das setas e os vertices intermediarios voltam ao lugar.
/// A seta continua apontando para o mesmo objeto; so o texto e o patamar mudam de direcao.
/// LEADER antigo: o MTEXT anotado gira em torno do proprio ponto de insercao e o leader se reavalia.
/// </summary>
internal static class LayoutGirarLeaders
{
    private const string Mod = "Layouts";
    private const double Tol = 1e-6;

    /// <summary>Vista de onde sai o angulo e a area visivel (no Model, em WCS).</summary>
    private sealed record Vista(string Nome, double Twist, Point2d[] Contorno, ObjectId Viewport, int Numero);

    public static void Executar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        Database db = doc.Database;

        // Leaders ja selecionados antes do comando (dentro da viewport): usa direto.
        ObjectId[] previos = Array.Empty<ObjectId>();
        PromptSelectionResult imp = ed.SelectImplied();
        if (imp.Status == PromptStatus.OK && imp.Value is not null)
            previos = imp.Value.GetObjectIds();

        // Viewport selecionada antes do comando (no papel): da o angulo sem pedir clique.
        ObjectId vpPrevia = ObjectId.Null;
        List<ObjectId> leadersPrevios = new();
        if (previos.Length > 0)
        {
            using Transaction tr0 = db.TransactionManager.StartTransaction();
            foreach (ObjectId id in previos)
            {
                DBObject o = tr0.GetObject(id, OpenMode.ForRead);
                if (o is MLeader or Leader)
                    leadersPrevios.Add(id);
                else if (o is Viewport && vpPrevia.IsNull)
                    vpPrevia = id;
            }
            tr0.Commit();
            ed.SetImpliedSelection(Array.Empty<ObjectId>());
        }

        Vista? vista = EscolherVista(ed, db, vpPrevia);
        if (vista is null)
            return;

        double alvo = Normalizar(-vista.Twist);
        ed.WriteMessage($"\n{vista.Nome}: giro da vista {Graus(vista.Twist):0.##} graus; texto dos leaders a {Graus(alvo):0.##} graus no Model.");

        List<ObjectId> leaders;
        string origem;
        if (leadersPrevios.Count > 0)
        {
            leaders = leadersPrevios;
            origem = "selecionados";
        }
        else
        {
            var pko = new PromptKeywordOptions("\nLeaders a girar [Todos na viewport/Selecionar] <Todos>: ", "Todos Selecionar") { AllowNone = true };
            PromptResult pr = ed.GetKeywords(pko);
            if (pr.Status != PromptStatus.OK && pr.Status != PromptStatus.None)
                return;
            bool selecionar = pr.Status == PromptStatus.OK && pr.StringResult == "Selecionar";
            if (selecionar)
            {
                List<ObjectId>? sel = Selecionar(ed, vista);
                if (sel is null)
                    return;
                leaders = sel;
                origem = "selecionados";
            }
            else
            {
                leaders = NaVista(db, vista);
                origem = "visiveis na viewport";
            }
        }

        if (leaders.Count == 0)
        {
            ed.WriteMessage("\nNenhum leader (MLEADER ou LEADER) encontrado.");
            return;
        }

        // So pede confirmacao quando sao varios; um Ctrl+Z desfaz tudo.
        (int girar, int alinhados, int travados, int semTexto) = Contar(db, leaders, alvo);
        if (girar == 0)
        {
            ed.WriteMessage($"\n{leaders.Count} leader(s) {origem}: nenhum para girar ({Resumo(alinhados, travados, semTexto)}).");
            return;
        }
        if (girar > 1)
        {
            var conf = new PromptKeywordOptions(
                $"\nGirar o texto de {girar} leader(s) {origem} para ficar horizontal na viewport ({Resumo(alinhados, travados, semTexto)}). As setas nao saem do lugar; Ctrl+Z desfaz. Confirmar [Sim/Nao] <Sim>: ",
                "Sim Nao") { AllowNone = true };
            PromptResult rc = ed.GetKeywords(conf);
            if (rc.Status == PromptStatus.Cancel || (rc.Status == PromptStatus.OK && rc.StringResult == "Nao"))
            {
                ed.WriteMessage("\nCancelado: nada foi alterado.");
                return;
            }
        }

        int ok = 0, falhas = 0;
        using (doc.LockDocument())
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in leaders)
            {
                try
                {
                    Entity e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (Travado(tr, e))
                        continue;
                    bool girou = e switch
                    {
                        MLeader ml => GirarMLeader(ml, alvo),
                        Leader ld => GirarLeader(tr, ld, alvo),
                        _ => false
                    };
                    if (girou)
                        ok++;
                }
                catch (System.Exception ex)
                {
                    falhas++;
                    PluginLog.Erro(Mod, $"Girar leaders: falha no objeto {id.Handle}", ex);
                }
            }
            tr.Commit();
        }

        string msg = $"{ok} leader(s) girado(s) para {Graus(alvo):0.##} graus (horizontais em {vista.Nome})" +
                     (falhas > 0 ? $"; {falhas} falha(s), detalhes no C3DLOG" : "") + ". Para voltar: Ctrl+Z.";
        ed.WriteMessage("\n" + msg);
        if (falhas > 0)
            PluginLog.Aviso(Mod, "Girar leaders: " + msg);
        else
            PluginLog.Info(Mod, "Girar leaders: " + msg);
    }

    // ------------------------------------------------------------------
    // Vista (viewport do layout ou vista atual do Model)
    // ------------------------------------------------------------------

    private static Vista? EscolherVista(Editor ed, Database db, ObjectId vpPrevia)
    {
        // Aba Model: a propria vista atual (VIEWTWIST).
        if (Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) == 1)
        {
            using ViewTableRecord v = ed.GetCurrentView();
            if (!v.ViewDirection.IsParallelTo(Vector3d.ZAxis))
            {
                ed.WriteMessage("\nA vista atual nao e em planta (vista 3D); o comando so trabalha com vista de cima.");
                return null;
            }
            Matrix3d dcs2wcs = Matrix3d.Rotation(-v.ViewTwist, v.ViewDirection, v.Target) *
                               Matrix3d.Displacement(v.Target - Point3d.Origin) *
                               Matrix3d.PlaneToWorld(v.ViewDirection);
            double hw = v.Width / 2, hh = v.Height / 2;
            Point2d c = v.CenterPoint;
            Point2d[] cont = new[] { new Point2d(c.X - hw, c.Y - hh), new Point2d(c.X + hw, c.Y - hh), new Point2d(c.X + hw, c.Y + hh), new Point2d(c.X - hw, c.Y + hh) }
                .Select(p => { Point3d w = new Point3d(p.X, p.Y, 0).TransformBy(dcs2wcs); return new Point2d(w.X, w.Y); }).ToArray();
            return new Vista("vista atual do Model", v.ViewTwist, cont, ObjectId.Null, 0);
        }

        // Layout: dentro de uma viewport (MSPACE) usa ela; no papel, pede um clique dentro dela.
        ObjectId vpId = vpPrevia;
        if (!vpId.IsNull)
        {
            // Viewport ja selecionada no papel.
        }
        else if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
        {
            vpId = ed.CurrentViewportObjectId;
        }
        else
        {
            var ppo = new PromptPointOptions("\nClique dentro da viewport que da o angulo da vista: ");
            PromptPointResult ppr = ed.GetPoint(ppo);
            if (ppr.Status != PromptStatus.OK)
                return null;
            Point3d p = ppr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            using Transaction tr0 = db.TransactionManager.StartTransaction();
            var btr = (BlockTableRecord)tr0.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            Viewport? vp0 = LayoutNorte.ViewportDoPonto(tr0, btr, p);
            if (vp0 is not null && Contem(vp0, p))
                vpId = vp0.ObjectId;
            tr0.Commit();
            if (vpId.IsNull)
            {
                ed.WriteMessage("\nNenhuma viewport de planta nesse ponto. Clique dentro da viewport (ou entre nela com duplo clique e rode o comando).");
                return null;
            }
        }

        using Transaction tr = db.TransactionManager.StartTransaction();
        if (vpId.IsNull || tr.GetObject(vpId, OpenMode.ForRead) is not Viewport vp)
        {
            ed.WriteMessage("\nNao foi possivel identificar a viewport.");
            return null;
        }
        if (!vp.ViewDirection.IsParallelTo(Vector3d.ZAxis))
        {
            ed.WriteMessage("\nA viewport mostra uma vista 3D; o comando so trabalha com vista em planta.");
            return null;
        }
        Point2d[] contorno = ContornoNoModel(tr, vp);
        string nome = $"viewport do layout {LayoutManager.Current.CurrentLayout}";
        var vista = new Vista(nome, vp.TwistAngle, contorno, vp.ObjectId, vp.Number);
        tr.Commit();
        return vista;
    }

    private static bool Contem(Viewport vp, Point3d p) =>
        Math.Abs(p.X - vp.CenterPoint.X) <= vp.Width / 2 + 1e-9 && Math.Abs(p.Y - vp.CenterPoint.Y) <= vp.Height / 2 + 1e-9;

    /// <summary>Contorno da viewport levado para o Model (retangulo, ou a polilinha de recorte).</summary>
    private static Point2d[] ContornoNoModel(Transaction tr, Viewport vp)
    {
        Matrix3d dcs2wcs = Matrix3d.Rotation(-vp.TwistAngle, vp.ViewDirection, vp.ViewTarget) *
                           Matrix3d.Displacement(vp.ViewTarget - Point3d.Origin) *
                           Matrix3d.PlaneToWorld(vp.ViewDirection);
        Matrix3d dcs2ps = Matrix3d.Scaling(vp.CustomScale, vp.CenterPoint) *
                          Matrix3d.Displacement(vp.CenterPoint - Point3d.Origin) *
                          Matrix3d.Displacement(new Vector3d(-vp.ViewCenter.X, -vp.ViewCenter.Y, 0.0));
        Matrix3d ps2wcs = dcs2wcs * dcs2ps.Inverse();

        var papel = new List<Point3d>();
        if (vp.NonRectClipOn && !vp.NonRectClipEntityId.IsNull)
        {
            try
            {
                if (tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead) is Curve c)
                {
                    if (c is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                            papel.Add(pl.GetPoint3dAt(i));
                    }
                    else
                    {
                        // Circulo, elipse, spline: amostra a curva.
                        double ini = c.StartParam, fim = c.EndParam;
                        for (int i = 0; i < 64; i++)
                            papel.Add(c.GetPointAtParameter(ini + (fim - ini) * i / 64.0));
                    }
                }
            }
            catch (System.Exception)
            {
                papel.Clear();
            }
        }
        if (papel.Count < 3)
        {
            double hw = vp.Width / 2, hh = vp.Height / 2;
            Point3d c = vp.CenterPoint;
            papel.AddRange(new[]
            {
                new Point3d(c.X - hw, c.Y - hh, 0), new Point3d(c.X + hw, c.Y - hh, 0),
                new Point3d(c.X + hw, c.Y + hh, 0), new Point3d(c.X - hw, c.Y + hh, 0)
            });
        }
        return papel.Select(p => { Point3d w = p.TransformBy(ps2wcs); return new Point2d(w.X, w.Y); }).ToArray();
    }

    // ------------------------------------------------------------------
    // Quais leaders
    // ------------------------------------------------------------------

    /// <summary>Selecao com filtro, dentro da viewport (entra nela se o usuario estava no papel).</summary>
    private static List<ObjectId>? Selecionar(Editor ed, Vista vista)
    {
        bool voltarPapel = false;
        if (!vista.Viewport.IsNull && Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) == 1)
        {
            ed.SwitchToModelSpace();
            try
            {
                if (vista.Numero > 1)
                    AcApp.SetSystemVariable("CVPORT", vista.Numero);
            }
            catch (System.Exception ex)
            {
                PluginLog.Diag(Mod, "Girar leaders: CVPORT nao trocou: " + ex.Message);
            }
            voltarPapel = true;
        }
        try
        {
            var filtro = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "MULTILEADER,LEADER") });
            var pso = new PromptSelectionOptions { MessageForAdding = "\nSelecione os leaders: ", AllowDuplicates = false };
            PromptSelectionResult psr = ed.GetSelection(pso, filtro);
            if (psr.Status != PromptStatus.OK || psr.Value is null)
            {
                if (psr.Status == PromptStatus.Error)
                    ed.WriteMessage("\nNenhum leader selecionado.");
                return null;
            }
            return psr.Value.GetObjectIds().ToList();
        }
        finally
        {
            if (voltarPapel)
                ed.SwitchToPaperSpace();
        }
    }

    /// <summary>Leaders do Model com o texto (ou a seta) dentro do contorno da vista, em layers visiveis nela.</summary>
    private static List<ObjectId> NaVista(Database db, Vista vista)
    {
        var lista = new List<ObjectId>();
        using Transaction tr = db.TransactionManager.StartTransaction();
        Viewport? vp = vista.Viewport.IsNull ? null : tr.GetObject(vista.Viewport, OpenMode.ForRead) as Viewport;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        var layerVisivel = new Dictionary<ObjectId, bool>();
        foreach (ObjectId id in ms)
        {
            if (!id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(MLeader))) &&
                !id.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(Leader))))
                continue;
            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
            if (!e.Visible)
                continue;
            if (!layerVisivel.TryGetValue(e.LayerId, out bool visivel))
            {
                var lr = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
                visivel = !lr.IsOff && !lr.IsFrozen && (vp is null || !vp.IsLayerFrozenInViewport(e.LayerId));
                layerVisivel[e.LayerId] = visivel;
            }
            if (!visivel)
                continue;
            if (PontosDeReferencia(tr, e).Any(p => DentroDoPoligono(vista.Contorno, p)))
                lista.Add(id);
        }
        tr.Commit();
        return lista;
    }

    private static IEnumerable<Point2d> PontosDeReferencia(Transaction tr, Entity e)
    {
        var pts = new List<Point3d>();
        try
        {
            if (e is MLeader ml)
            {
                if (ml.ContentType == ContentType.MTextContent)
                    pts.Add(ml.TextLocation);
                else if (ml.ContentType == ContentType.BlockContent)
                    pts.Add(ml.BlockPosition);
                foreach (int ln in LinhasDoMLeader(ml))
                    pts.Add(ml.GetFirstVertex(ln));
            }
            else if (e is Leader ld)
            {
                if (!ld.Annotation.IsNull && tr.GetObject(ld.Annotation, OpenMode.ForRead) is MText mt)
                    pts.Add(mt.Location);
                if (ld.NumVertices > 0)
                    pts.Add(ld.VertexAt(0));
            }
        }
        catch (System.Exception)
        {
            // Sem pontos legiveis: fica de fora.
        }
        return pts.Select(p => new Point2d(p.X, p.Y));
    }

    private static bool DentroDoPoligono(Point2d[] pol, Point2d p)
    {
        bool dentro = false;
        for (int i = 0, j = pol.Length - 1; i < pol.Length; j = i++)
        {
            if ((pol[i].Y > p.Y) != (pol[j].Y > p.Y) &&
                p.X < (pol[j].X - pol[i].X) * (p.Y - pol[i].Y) / (pol[j].Y - pol[i].Y) + pol[i].X)
                dentro = !dentro;
        }
        return dentro;
    }

    // ------------------------------------------------------------------
    // Giro
    // ------------------------------------------------------------------

    private static (int Girar, int Alinhados, int Travados, int SemTexto) Contar(Database db, List<ObjectId> ids, double alvo)
    {
        int girar = 0, alinhados = 0, travados = 0, semTexto = 0;
        using Transaction tr = db.TransactionManager.StartTransaction();
        foreach (ObjectId id in ids)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
            double? atual = RotacaoAtual(tr, e);
            if (atual is null)
                semTexto++;
            else if (Math.Abs(Normalizar(alvo - atual.Value)) < Tol)
                alinhados++;
            else if (Travado(tr, e))
                travados++;
            else
                girar++;
        }
        tr.Commit();
        return (girar, alinhados, travados, semTexto);
    }

    private static string Resumo(int alinhados, int travados, int semTexto)
    {
        var partes = new List<string>();
        if (alinhados > 0)
            partes.Add($"{alinhados} ja alinhado(s)");
        if (travados > 0)
            partes.Add($"{travados} em layer travada");
        if (semTexto > 0)
            partes.Add($"{semTexto} sem texto");
        return partes.Count == 0 ? "todos precisam girar" : string.Join(", ", partes);
    }

    /// <summary>Rotacao do texto (ou do bloco do conteudo); null = leader sem conteudo que gire.</summary>
    private static double? RotacaoAtual(Transaction tr, Entity e)
    {
        if (e is MLeader ml)
        {
            if (ml.ContentType == ContentType.MTextContent)
            {
                using MText mt = ml.MText;
                return mt.Rotation;
            }
            if (ml.ContentType == ContentType.BlockContent)
                return ml.BlockRotation;
            return null;
        }
        if (e is Leader ld && !ld.Annotation.IsNull && tr.GetObject(ld.Annotation, OpenMode.ForRead) is MText t)
            return t.Rotation;
        return null;
    }

    private static bool Travado(Transaction tr, Entity e)
    {
        var lr = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
        if (lr.IsLocked)
            return true;
        if (e is Leader ld && !ld.Annotation.IsNull && tr.GetObject(ld.Annotation, OpenMode.ForRead) is Entity a)
        {
            var la = (LayerTableRecord)tr.GetObject(a.LayerId, OpenMode.ForRead);
            return la.IsLocked;
        }
        return false;
    }

    private static List<int> LinhasDoMLeader(MLeader ml)
    {
        var linhas = new List<int>();
        foreach (object li in (IEnumerable)ml.GetLeaderIndexes())
            foreach (object ln in (IEnumerable)ml.GetLeaderLineIndexes(Convert.ToInt32(li)))
                linhas.Add(Convert.ToInt32(ln));
        return linhas;
    }

    /// <summary>
    /// Gira o MLEADER inteiro (texto + patamar) em torno do ponto onde a primeira linha chega ao
    /// patamar e devolve as setas e os vertices intermediarios ao lugar original.
    /// </summary>
    private static bool GirarMLeader(MLeader ml, double alvo)
    {
        bool texto = ml.ContentType == ContentType.MTextContent;
        double atual;
        Point3d conteudo;
        if (texto)
        {
            using MText mt = ml.MText;
            atual = mt.Rotation;
            conteudo = ml.TextLocation;
        }
        else if (ml.ContentType == ContentType.BlockContent)
        {
            atual = ml.BlockRotation;
            conteudo = ml.BlockPosition;
        }
        else
        {
            return false;
        }
        double delta = Normalizar(alvo - atual);
        if (Math.Abs(delta) < Tol)
            return false;

        var linhas = new List<(int Linha, Point3d[] Pontos)>();
        foreach (int ln in LinhasDoMLeader(ml))
        {
            int n = ml.VerticesCount(ln);
            var pts = new Point3d[n];
            for (int i = 0; i < n; i++)
                pts[i] = ml.GetVertex(ln, i);
            linhas.Add((ln, pts));
        }
        Point3d centro = linhas.Count > 0 && linhas[0].Pontos.Length > 0 ? linhas[0].Pontos[^1] : conteudo;

        ml.UpgradeOpen();
        ml.TransformBy(Matrix3d.Rotation(delta, ml.Normal, centro));
        foreach ((int ln, Point3d[] pts) in linhas)
        {
            int n = Math.Min(pts.Length - 1, ml.VerticesCount(ln) - 1);
            for (int i = 0; i < n; i++)
                ml.SetVertex(ln, i, pts[i]);
        }

        // Garante o angulo exato (estilos com "texto sempre horizontal" ignoram o giro).
        if (texto)
        {
            using MText mt = ml.MText;
            if (Math.Abs(Normalizar(alvo - mt.Rotation)) > Tol)
            {
                if (ml.TextAngleType != TextAngleType.InsertAngle)
                    ml.TextAngleType = TextAngleType.InsertAngle;
                mt.Rotation = alvo;
                ml.MText = mt;
            }
        }
        else if (Math.Abs(Normalizar(alvo - ml.BlockRotation)) > Tol)
        {
            ml.BlockRotation = alvo;
        }
        return true;
    }

    /// <summary>LEADER antigo: gira o MTEXT anotado em torno do ponto de insercao e reavalia o leader.</summary>
    private static bool GirarLeader(Transaction tr, Leader ld, double alvo)
    {
        if (ld.Annotation.IsNull || tr.GetObject(ld.Annotation, OpenMode.ForWrite) is not MText mt)
            return false;
        double delta = Normalizar(alvo - mt.Rotation);
        if (Math.Abs(delta) < Tol)
            return false;
        mt.TransformBy(Matrix3d.Rotation(delta, mt.Normal, mt.Location));
        ld.UpgradeOpen();
        try
        {
            ld.EvaluateLeader();
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag(Mod, $"Girar leaders: EvaluateLeader {ld.Handle}: {ex.Message}");
        }
        return true;
    }

    // ------------------------------------------------------------------

    /// <summary>Angulo em (-pi, pi].</summary>
    private static double Normalizar(double a)
    {
        double r = Math.IEEERemainder(a, 2 * Math.PI);
        return r <= -Math.PI ? r + 2 * Math.PI : r;
    }

    private static double Graus(double rad)
    {
        double g = rad * 180.0 / Math.PI % 360.0;
        return g < 0 ? g + 360.0 : g;
    }
}
