using Autodesk.AutoCAD.Colors;

using AcColor = Autodesk.AutoCAD.Colors.Color;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>Hachura em planta de cada trecho, na cor e no padrao da solucao, num layer por solucao.</summary>
internal static class PavimentoHatch
{
    public const string RegApp = "C3D_PAVIMENTO";
    private const string Marca = "TRECHO";

    public static string LayerDe(PavConfig cfg, PavSolucao s)
    {
        string nome = (cfg.LayerHachura.Length == 0 ? "PAV-SOL" : cfg.LayerHachura) + "-" + s.Nome.Trim();
        foreach (char c in "<>/\\\":;?*|=,`")
            nome = nome.Replace(c, '_');
        return nome;
    }

    private static void GarantirRegApp(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.RegAppTable)tr.GetObject(db.RegAppTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(RegApp)) return;
        tab.UpgradeOpen();
        var r = new AcadDb.RegAppTableRecord { Name = RegApp };
        tab.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    private static AcadDb.ObjectId GarantirLayer(AcadDb.Transaction tr, AcadDb.Database db, string nome, int cor)
    {
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome)) return tab[nome];
        tab.UpgradeOpen();
        var l = new AcadDb.LayerTableRecord { Name = nome, Color = AcColor.FromColorIndex(ColorMethod.ByAci, (short)Math.Clamp(cor, 1, 255)) };
        AcadDb.ObjectId id = tab.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        return id;
    }

    /// <summary>Apaga as hachuras antigas do trecho (as que ainda existirem).</summary>
    public static void Apagar(AcadDb.Database db, AcadDb.Transaction tr, PavTrecho t)
    {
        foreach (string h in t.Hachuras)
        {
            try
            {
                if (!long.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out long v)) continue;
                if (!db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) || id.IsErased) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is AcadDb.Entity e) e.Erase();
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura antiga não apagada: " + ex.Message); }
        }
        t.Hachuras.Clear();
    }

    /// <summary>Redesenha a hachura do trecho e atualiza area/perimetro nele. Devolve quantas hachuras criou.</summary>
    public static int Desenhar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavTrecho t, Regiao regiao)
    {
        Apagar(db, tr, t);
        t.Area = regiao.Area; t.Perimetro = regiao.Perimetro();
        if (regiao.Vazia) return 0;
        PavSolucao sol = dados.Solucao(t.Solucao) ?? new PavSolucao { Nome = t.Solucao, Cor = 7 };
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = GarantirLayer(tr, db, LayerDe(dados.Config, sol), sol.Cor);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        var criadas = new AcadDb.ObjectIdCollection();
        foreach (Regiao parte in regiao.Partes())
        {
            var aneis = parte.Aneis();
            if (aneis.Count == 0 || parte.Area < 0.01) continue;
            var h = new AcadDb.Hatch();
            h.SetDatabaseDefaults(db);
            h.LayerId = layer;
            h.Color = AcColor.FromColorIndex(ColorMethod.ByAci, (short)Math.Clamp(sol.Cor, 1, 255));
            ms.AppendEntity(h);
            tr.AddNewlyCreatedDBObject(h, true);
            string padrao = string.IsNullOrWhiteSpace(sol.Padrao) ? "SOLID" : sol.Padrao.Trim().ToUpperInvariant();
            try { h.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao); }
            catch (System.Exception) { padrao = "SOLID"; h.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao); }
            if (padrao != "SOLID")
            {
                h.PatternScale = Math.Max(0.001, sol.Escala);
                h.PatternAngle = sol.Angulo * Math.PI / 180.0;
                h.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao);
            }
            h.Associative = false;
            h.HatchStyle = AcadDb.HatchStyle.Normal;
            for (int i = 0; i < aneis.Count; i++)
            {
                var (loop, bulges) = Laco(aneis[i]);
                if (loop.Count < 4) continue;
                h.AppendLoop((i == 0 ? AcadDb.HatchLoopTypes.External : AcadDb.HatchLoopTypes.Default) | AcadDb.HatchLoopTypes.Polyline, loop, bulges);
            }
            h.EvaluateHatch(true);
            int pct = Math.Clamp(dados.Config.Transparencia, 0, 90);
            if (pct > 0) h.Transparency = new Transparency((byte)Math.Round(255.0 * (100 - pct) / 100.0));
            h.XData = new AcadDb.ResultBuffer(
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
            criadas.Add(h.ObjectId);
            t.Hachuras.Add(h.Handle.Value.ToString("X"));
        }
        if (criadas.Count > 0)
        {
            try
            {
                var ordem = (AcadDb.DrawOrderTable)tr.GetObject(ms.DrawOrderTableId, AcadDb.OpenMode.ForWrite);
                ordem.MoveToBottom(criadas);
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Ordem de desenho: " + ex.Message); }
        }
        return criadas.Count;
    }

    internal static (Point2dCollection, DoubleCollection) Laco(List<Pt> anel)
    {
        var loop = new Point2dCollection(); var bulges = new DoubleCollection();
        Pt? ant = null;
        foreach (Pt p in anel)
        {
            if (ant != null && Math.Abs(ant.Value.X - p.X) < 1e-6 && Math.Abs(ant.Value.Y - p.Y) < 1e-6) continue;
            loop.Add(new Point2d(p.X, p.Y)); bulges.Add(0);
            ant = p;
        }
        if (loop.Count >= 3) { loop.Add(loop[0]); bulges.Add(0); }
        return (loop, bulges);
    }

    /// <summary>Id do trecho gravado na hachura (0 se a entidade nao e hachura do modulo).</summary>
    public static int TrechoDe(AcadDb.Entity e)
    {
        using AcadDb.ResultBuffer? rb = e.GetXDataForApplication(RegApp);
        if (rb == null) return 0;
        foreach (AcadDb.TypedValue v in rb)
            if (v.TypeCode == (short)AcadDb.DxfCode.ExtendedDataInteger32 && v.Value is int i) return i;
        return 0;
    }
}
