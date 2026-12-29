using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Grips das hachuras dos trechos em planta (pedido de 20/12/2026: a mesma edicao do diagrama linear, em planta). No
/// lugar dos grips de Hatch entram os do trecho, no meio da largura da faixa: inicio e fim (triangulos), mover
/// (quadrado) e, onde dois trechos encostam, a divisa (losango, muda os dois). O ponto arrastado vira estaca pela
/// projecao no eixo. Durante o arraste a planta mostra o contorno novo; a mudanca de verdade e feita depois, num comando
/// so (um U desfaz). Sem o modelo montado valem os grips normais da hachura. O que se ve sao as marcas de
/// <see cref="PavimentoGripMarcas"/> (o Civil 2026 nao desenha GripData de programa em Hatch).
/// </summary>
internal sealed class PavimentoPlantaGrips : AcadDb.GripOverrule
{
    private static PavimentoPlantaGrips? _instancia;

    public static void Initialize()
    {
        if (_instancia != null) return;
        try
        {
            _instancia = new PavimentoPlantaGrips();
            _instancia.SetXDataFilter(PavimentoHatch.RegApp);
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia, false);
            // linhas das pontas e das placas do trecho: sem grips (ver GetGripPoints)
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Line)), _instancia, false);
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Polyline)), _instancia, false);
            Overruling = true;
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("PAVIMENTO", "Grips das hachuras em planta não registrados: " + ex.Message);
            _instancia = null;
        }
    }

    public static void Terminate()
    {
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Line)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Polyline)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        _instancia = null;
    }

    /// <summary>Grips do trecho da hachura em planta; vazio quando a entidade nao e hachura de trecho ou nao ha modelo.</summary>
    public static List<(int Tipo, Pt Ponto, Pt Dir)> Pontos(AcadDb.Entity e)
    {
        if (e is not AcadDb.Hatch || e.ObjectId.IsNull || e.Database == null) return new();
        int id = PavimentoHatch.TrechoDe(e);
        PavSessao? s = id > 0 ? PavSessao.Aberta(e.Database) : null;
        PavTrecho? t = s?.Dados.Trechos.FirstOrDefault(x => x.Id == id);
        return s == null || t == null ? new() : PavimentoEdicao.PontosEmPlanta(s, t);
    }

    public override void GetGripPoints(AcadDb.Entity entity, AcadDb.GripDataCollection grips, double curViewUnitSize, int gripSize, Vector3d curViewDir, AcadDb.GetGripPointsFlags bitFlags)
    {
        // linhas das pontas (Osnap) e juntas/contorno das placas do trecho: sem grips. Elas ficam sob os grips do trecho
        // (meio da largura) e, selecionadas junto com a hachura, iam junto no arraste (teste do Heyvid em 21/12/2026);
        // sao refeitas com a hachura, entao nao ha o que editar nelas a mao
        if (entity is AcadDb.Line || entity is AcadDb.Polyline)
        {
            if (!entity.ObjectId.IsNull && PavimentoHatch.TrechoDe(entity) > 0) return;
            base.GetGripPoints(entity, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);
            return;
        }
        try
        {
            var pontos = Pontos(entity);
            if (pontos.Count > 0)
            {
                int trecho = PavimentoHatch.TrechoDe(entity);
                foreach ((int tipo, Pt p, _) in pontos) grips.Add(new GripDaPlanta(trecho, tipo, new Point3d(p.X, p.Y, 0)));
                return;
            }
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Grips da hachura em planta: " + ex.Message); }
        base.GetGripPoints(entity, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);
    }

    public override void MoveGripPointsAt(AcadDb.Entity entity, AcadDb.GripDataCollection grips, Vector3d offset, AcadDb.MoveGripPointsFlags bitFlags)
    {
        GripDaPlanta? nosso = null;
        foreach (AcadDb.GripData g in grips)
            if (g is GripDaPlanta b) { nosso = b; break; }
        if (nosso == null)
        {
            base.MoveGripPointsAt(entity, grips, offset, bitFlags);
            return;
        }
        try
        {
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            PavSessao? s = PavSessao.Aberta(doc);
            ModeloPavimento? m = s?.Modelo;
            if (doc == null || m == null) return;
            // o ponto arrastado vira estaca pela projecao no eixo; no trecho de area com sentido proprio, distancia nele
            Point3d p = nosso.GripPoint;
            Pt de = new(p.X, p.Y), para = new(p.X + offset.X, p.Y + offset.Y);
            double ds = s!.Dados.Trechos.FirstOrDefault(x => x.Id == nosso.Trecho)?.SentidoDe() is SentidoArea sen
                ? sen.Medir(para) - sen.Medir(de)
                : m.Eixo.Projetar(para).Estaca - m.Eixo.Projetar(de).Estaca;
            if (entity.ObjectId.IsNull) PavimentoDiagramaGrips.AoVivoEmPlanta(doc, nosso.Trecho, nosso.Tipo, ds);   // copia de arraste: so a previa
            else if (doc.Database == entity.Database) PavimentoDiagramaGrips.PendenteEmPlanta(doc, nosso.Trecho, nosso.Tipo, ds);
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Arraste do grip em planta: " + ex.Message); }
    }

    private sealed class GripDaPlanta : AcadDb.GripData
    {
        public int Trecho { get; }
        public int Tipo { get; }

        public GripDaPlanta(int trecho, int tipo, Point3d ponto)
        {
            Trecho = trecho;
            Tipo = tipo;
            GripPoint = ponto;
        }

        public override bool ViewportDraw(ViewportDraw worldDraw, AcadDb.ObjectId entityId, DrawType type, Point3d? imageGripPoint, int gripSizeInPixels) => true;
    }
}
