using System;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Civil3D2026Plugin.Modules.Ifc;

/// <summary>
/// Ponto base no desenho: o ponto COGO "IFC Project Base Point" que o Set IFC Base Point da Autodesk cria (é dele que
/// a exportação tira o IfcMapConversion), e o DWG pequeno só com o ponto base (layer PONTO_BASE, coordenadas reais).
/// </summary>
internal static class IfcBasePointDwg
{
    public const string CogoName = "IFC Project Base Point";

    private static readonly CultureInfo IC = CultureInfo.InvariantCulture;

    /// <summary>Ponto COGO do Set IFC Base Point (pelo nome ou pela descrição). Nulo se o desenho não tem.</summary>
    public static (double E, double N, double Z)? Find(Database db)
    {
        try
        {
            var civil = Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(db);
            using Transaction tr = db.TransactionManager.StartTransaction();
            foreach (ObjectId id in civil.CogoPoints)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not CivilDb.CogoPoint p)
                    continue;
                string name = p.PointName ?? "";
                string desc = p.RawDescription ?? "";
                if (name.Equals(CogoName, StringComparison.OrdinalIgnoreCase) || desc.Equals(CogoName, StringComparison.OrdinalIgnoreCase))
                    return (p.Easting, p.Northing, p.Elevation);
            }
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("IFC", "Ponto base do desenho nao lido: " + ex.Message);
        }
        return null;
    }

    /// <summary>Código da zona do desenho (Units and Zone); vazio = sem zona; nulo = não lido.</summary>
    public static string? Zone(Database db)
    {
        try
        {
            return Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(db).Settings.DrawingSettings.UnitZoneSettings.CoordinateSystemCode ?? "";
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("IFC", "Zona do desenho nao lida: " + ex.Message);
            return null;
        }
    }

    public static string Format(double e, double n, double z) =>
        $"E {e.ToString("N3", PtBr)}  N {n.ToString("N3", PtBr)}  Elev. {z.ToString("N3", PtBr)}";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>DWG novo só com o ponto base: cruz de 6 m, círculos, ponto e textos, na layer PONTO_BASE (vermelha).</summary>
    public static void Write(string path, double e, double n, double z, string crsLabel)
    {
        using var db = new Database(true, true);
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var layer = new LayerTableRecord { Name = "PONTO_BASE", Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 1) };
            ObjectId layerId = lt.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            void Add(Entity ent)
            {
                ent.LayerId = layerId;
                ms.AppendEntity(ent);
                tr.AddNewlyCreatedDBObject(ent, true);
            }
            var c = new Point3d(e, n, z);
            Add(new Line(new Point3d(e - 3, n, z), new Point3d(e + 3, n, z)));
            Add(new Line(new Point3d(e, n - 3, z), new Point3d(e, n + 3, z)));
            Add(new Circle(c, Vector3d.ZAxis, 0.5));
            Add(new Circle(c, Vector3d.ZAxis, 1.5));
            Add(new DBPoint(c));
            Add(new DBText { Position = new Point3d(e + 2, n + 1.2, z), Height = 0.8, TextString = "PONTO BASE", TextStyleId = db.Textstyle });
            Add(new DBText { Position = new Point3d(e + 2, n, z), Height = 0.4, TextString = $"E={e.ToString("0.000", IC)}  N={n.ToString("0.000", IC)}  Z={z.ToString("0.000", IC)}", TextStyleId = db.Textstyle });
            Add(new DBText { Position = new Point3d(e + 2, n - 0.7, z), Height = 0.4, TextString = crsLabel, TextStyleId = db.Textstyle });
            db.Clayer = layerId;
            tr.Commit();
        }
        db.SaveAs(path, DwgVersion.Current);
    }
}
