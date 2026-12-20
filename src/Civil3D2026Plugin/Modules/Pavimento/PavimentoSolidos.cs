using System.Collections.Specialized;
using System.Globalization;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using AecPropData = Autodesk.Aec.PropertyData;
using AecPropDb = Autodesk.Aec.PropertyData.DatabaseServices;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Solidos 3D das camadas de cada trecho. O topo e a surface do topo do pavimento (TinSurface, pode ser por data
/// shortcut): para cada parte do trecho cria uma surface temporaria (cola a de topo, recorta pelo contorno com boundary
/// nao destrutivo), gera o solido da camada de cima com <c>CreateSolidsAtDepth</c>, abaixa a surface da espessura e
/// repete para a camada seguinte. A surface temporaria e apagada. Cada solido leva o Property Set C3D_PAVIMENTO.
/// Receita conferida no Civil 3D 2026 em 20/12/2026 (CreateSolidsAtSurface e CreateByCropping falham neste uso).
/// </summary>
internal static class PavimentoSolidos
{
    private const string Modulo = "PAVIMENTO";
    private const string Marca = "SOLIDO";
    public const string PropertySet = "C3D_PAVIMENTO";

    public sealed record Resultado(int Trechos, int Solidos, double Volume, List<string> Avisos);

    /// <summary>Camada que e servico de retirada (fresagem, remocao, demolicao): nao vira solido.</summary>
    public static bool EhRemocao(string material)
    {
        string m = material.Trim().ToLowerInvariant();
        return m.StartsWith("fres") || m.StartsWith("remo") || m.StartsWith("demoli") || m.StartsWith("escava");
    }

    /// <summary>Camadas que viram solido, de cima para baixo (na solucao a ultima da lista e a de cima: "... binder 8 + capa 5").</summary>
    public static List<PavCamada> CamadasSolidas(PavSolucao s)
        => s.ListaCamadas().Where(c => c.Espessura > 0 && !EhRemocao(c.Material)).Reverse().ToList();

    public static List<string> SurfacesDoDesenho(AcadDb.Database db)
    {
        var r = new List<string>();
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(db).GetSurfaceIds())
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.TinSurface t) r.Add(t.Name);
        r.Sort(StringComparer.CurrentCultureIgnoreCase);
        return r;
    }

    public static string LayerDaCamada(PavConfig cfg, PavSolucao s, PavCamada c)
    {
        string nome = PavimentoHatch.LayerDe(cfg, s) + "-3D-" + c.Material.Trim();
        foreach (char x in "<>/\\\":;?*|=,`") nome = nome.Replace(x, '_');
        return nome.Length > 250 ? nome[..250] : nome;
    }

    public static int Apagar(AcadDb.Database db, AcadDb.Transaction tr, PavTrecho t)
    {
        int n = 0;
        foreach (string h in t.ListaSolidos())
        {
            try
            {
                if (!long.TryParse(h, NumberStyles.HexNumber, null, out long v)) continue;
                if (!db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) || id.IsErased) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is AcadDb.Entity e) { e.Erase(); n++; }
            }
            catch (System.Exception ex) { PluginLog.Diag(Modulo, "Sólido antigo não apagado: " + ex.Message); }
        }
        t.ListaSolidos().Clear();
        return n;
    }

    private static Point2dCollection Pontos(List<Pt> anel)
    {
        var c = new Point2dCollection(anel.Count);
        foreach (Pt p in anel) c.Add(new Point2d(p.X, p.Y));
        return c;
    }

    private static bool Cobre(CivilDb.TinSurface s, List<Pt> anel, Pt dentro)
    {
        int passo = Math.Max(1, anel.Count / 12);
        var amostra = new List<Pt> { dentro };
        for (int i = 0; i < anel.Count; i += passo) amostra.Add(anel[i]);
        foreach (Pt p in amostra)
        {
            try { s.FindElevationAtXY(p.X, p.Y); return true; }
            catch (System.Exception) { /* ponto fora da surface */ }
        }
        return false;
    }

    private static AcadDb.ObjectId GarantirLayer(AcadDb.Transaction tr, AcadDb.Database db, string nome, PavSolucao sol)
    {
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome)) return tab[nome];
        tab.UpgradeOpen();
        var l = new AcadDb.LayerTableRecord { Name = nome, Color = PavCor.De(sol) };
        AcadDb.ObjectId id = tab.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        return id;
    }

    /// <summary>
    /// Gera os solidos dos trechos (apaga antes os que o trecho ja tinha). Tudo na transacao recebida: um U desfaz.
    /// <paramref name="cancelar"/> e consultado entre um trecho e outro.
    /// </summary>
    public static Resultado Gerar(AcadDb.Database db, AcadDb.Transaction tr, PavSessao s, IReadOnlyList<PavTrecho> trechos,
        IReadOnlyCollection<string> surfaces, Func<bool> cancelar, Action<string> dizer)
    {
        var avisos = new List<string>();
        int feitos = 0, solidos = 0; double volume = 0;
        var topo = new List<CivilDb.TinSurface>();
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(db).GetSurfaceIds())
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.TinSurface t && surfaces.Contains(t.Name, StringComparer.CurrentCultureIgnoreCase)) topo.Add(t);
        if (topo.Count == 0) { avisos.Add("Nenhuma das surfaces escolhidas está no desenho."); return new Resultado(0, 0, 0, avisos); }

        PavimentoHatch.GarantirRegAppPublico(tr, db);
        AcadDb.ObjectId definicao = AcadDb.ObjectId.Null;
        try { definicao = GarantirDefinicao(tr, db); }
        catch (System.Exception ex) { avisos.Add("Property Set não criado: " + ex.Message); PluginLog.Aviso(Modulo, "Sólidos: Property Set: " + ex.Message); }

        int k = 0;
        foreach (PavTrecho t in trechos)
        {
            if (cancelar()) { avisos.Add("Interrompido: os trechos seguintes ficaram sem sólido."); break; }
            k++;
            PavSolucao? sol = s.Dados.Solucao(t.Solucao);
            Regiao? reg = s.RegiaoDoTrecho(t);
            if (sol == null || reg == null || reg.Vazia) { avisos.Add($"Trecho {t.Id}: sem área na geometria atual."); continue; }
            List<PavCamada> camadas = CamadasSolidas(sol);
            if (camadas.Count == 0) { avisos.Add($"Trecho {t.Id}: a solução {sol.Nome} não tem camada com espessura."); continue; }
            dizer($"\n  {k}/{trechos.Count}: trecho {t.Id} ({sol.Nome}, {t.AlvoTexto})...");
            Apagar(db, tr, t);
            int antes = solidos;
            int parte = 0;
            foreach (Regiao pedaco in reg.Partes())
            {
                parte++;
                List<List<Pt>> aneis = pedaco.Aneis();
                if (aneis.Count == 0 || aneis[0].Count < 3) continue;
                var cobrem = topo.Where(x => Cobre(x, aneis[0], pedaco.PontoInterno())).ToList();
                if (cobrem.Count == 0) { avisos.Add($"Trecho {t.Id}: fora das surfaces de topo."); continue; }
                CivilDb.TinSurface? tmp = null;
                try
                {
                    AcadDb.ObjectId tmpId = CivilDb.TinSurface.Create(db, $"C3DPAV-TMP-{t.Id}-{parte}-{Guid.NewGuid():N}"[..40]);
                    tmp = (CivilDb.TinSurface)tr.GetObject(tmpId, AcadDb.OpenMode.ForWrite);
                    foreach (CivilDb.TinSurface x in cobrem) tmp.PasteSurface(x.ObjectId);
                    // nao destrutivo = recorta os triangulos na linha do contorno (destrutivo esvaziava a surface)
                    tmp.BoundariesDefinition.AddBoundaries(Pontos(aneis[0]), 0.05, Autodesk.Civil.SurfaceBoundaryType.Outer, true);
                    for (int i = 1; i < aneis.Count; i++)
                        if (aneis[i].Count >= 3) tmp.BoundariesDefinition.AddBoundaries(Pontos(aneis[i]), 0.05, Autodesk.Civil.SurfaceBoundaryType.Hide, true);
                    tmp.Rebuild();
                    double acima = 0;
                    for (int c = 0; c < camadas.Count; c++)
                    {
                        PavCamada cam = camadas[c];
                        double e = cam.Espessura / 100.0;
                        string layer = LayerDaCamada(s.Dados.Config, sol, cam);
                        AcadDb.ObjectId layerId = GarantirLayer(tr, db, layer, sol);
                        AcadDb.ObjectIdCollection ids = tmp.CreateSolidsAtDepth(e, layer, 256);
                        foreach (AcadDb.ObjectId id in ids)
                        {
                            if (tr.GetObject(id, AcadDb.OpenMode.ForWrite) is not AcadDb.Entity ent) continue;
                            ent.LayerId = layerId;
                            ent.ColorIndex = 256;
                            ent.XData = new AcadDb.ResultBuffer(
                                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, PavimentoHatch.RegApp),
                                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
                                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
                            t.ListaSolidos().Add(ent.Handle.Value.ToString("X"));
                            double vol = 0;
                            if (ent is AcadDb.Solid3d s3) { try { vol = s3.MassProperties.Volume; } catch (System.Exception) { } }
                            volume += vol; solidos++;
                            if (!definicao.IsNull)
                            {
                                try { Propriedades(tr, ent, definicao, t, sol, cam, c + 1, acima, vol); }
                                catch (System.Exception ex) { PluginLog.Diag(Modulo, $"Sólidos: Property Set do trecho {t.Id}: {ex.Message}"); }
                            }
                        }
                        acima += e;
                        if (c < camadas.Count - 1) tmp.RaiseSurface(-e);
                    }
                }
                catch (System.Exception ex)
                {
                    avisos.Add($"Trecho {t.Id}: sólido não gerado ({ex.Message}).");
                    PluginLog.Aviso(Modulo, $"Sólidos: trecho {t.Id}, parte {parte}: {ex.Message}");
                }
                finally
                {
                    try { if (tmp != null && !tmp.IsErased) tmp.Erase(); }
                    catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Sólidos: surface temporária não apagada: " + ex.Message); }
                }
            }
            if (solidos > antes) feitos++;
        }
        return new Resultado(feitos, solidos, volume, avisos);
    }

    // ------------------------------------------------------------------ Property Set

    private static readonly (string Nome, AecPropData.DataType Tipo, string Descricao)[] Campos =
    {
        ("Trecho", AecPropData.DataType.Integer, "Número do trecho no painel de pavimentação."),
        ("Solucao", AecPropData.DataType.Text, "Solução de pavimentação."),
        ("Descricao", AecPropData.DataType.Text, "Descrição da solução."),
        ("Faixa", AecPropData.DataType.Text, "Faixa ou área do trecho."),
        ("Limite", AecPropData.DataType.Text, "Faixa inteira ou Alargamento."),
        ("Estaca_inicial", AecPropData.DataType.Text, "Estaca inicial do trecho."),
        ("Estaca_final", AecPropData.DataType.Text, "Estaca final do trecho."),
        ("Camada", AecPropData.DataType.Text, "Material da camada."),
        ("Ordem", AecPropData.DataType.Integer, "Posição da camada, de cima para baixo."),
        ("Espessura_cm", AecPropData.DataType.Real, "Espessura da camada, em centímetros."),
        ("Profundidade_topo_cm", AecPropData.DataType.Real, "Distância do topo do pavimento ao topo da camada, em centímetros."),
        ("Area_m2", AecPropData.DataType.Real, "Área do trecho em planta."),
        ("Volume_m3", AecPropData.DataType.Real, "Volume do sólido."),
    };

    private static AcadDb.ObjectId GarantirDefinicao(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var dic = new AecPropDb.DictionaryPropertySetDefinitions(db);
        AecPropDb.PropertySetDefinition def;
        AcadDb.ObjectId id;
        void Completar()
        {
            var tem = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AecPropDb.PropertyDefinition p in def.Definitions) tem.Add(p.Name);
            foreach ((string nome, AecPropData.DataType tipo, string descricao) in Campos)
            {
                if (tem.Contains(nome)) continue;
                var p = new AecPropDb.PropertyDefinition();
                p.SetToStandard(db);
                p.SubSetDatabaseDefaults(db);
                p.Name = nome; p.Description = descricao; p.DataType = tipo; p.IsVisible = true;
                def.Definitions.Add(p);
            }
        }
        if (dic.Has(PropertySet, tr))
        {
            id = dic.GetAt(PropertySet);
            def = (AecPropDb.PropertySetDefinition)tr.GetObject(id, AcadDb.OpenMode.ForWrite, false);
            Completar();
            return id;
        }
        def = new AecPropDb.PropertySetDefinition();
        def.SetToStandard(db);
        def.SubSetDatabaseDefaults(db);
        def.Description = "Camada de pavimento gerada pelo painel de pavimentação por faixas (Civil3D2026Plugin).";
        def.SetAppliesToFilter(new StringCollection { RXObject.GetClass(typeof(AcadDb.Solid3d)).Name }, false);
        Completar();   // os campos entram antes de registrar a definicao
        dic.AddNewRecord(PropertySet, def);
        tr.AddNewlyCreatedDBObject(def, true);
        return def.ObjectId;
    }

    private static void Propriedades(AcadDb.Transaction tr, AcadDb.Entity e, AcadDb.ObjectId definicao, PavTrecho t, PavSolucao sol, PavCamada cam,
        int ordem, double acima, double volume)
    {
        AcadDb.ObjectId psId;
        try { psId = AecPropDb.PropertyDataServices.GetPropertySet(e, definicao); }
        catch (System.Exception) { psId = AcadDb.ObjectId.Null; }
        if (psId.IsNull)
        {
            AecPropDb.PropertyDataServices.AddPropertySet(e, definicao);
            psId = AecPropDb.PropertyDataServices.GetPropertySet(e, definicao);
        }
        if (psId.IsNull || tr.GetObject(psId, AcadDb.OpenMode.ForWrite, false) is not AecPropDb.PropertySet ps) return;
        var valores = new Dictionary<string, object>
        {
            ["Trecho"] = t.Id, ["Solucao"] = sol.Nome, ["Descricao"] = sol.Descricao, ["Faixa"] = t.AlvoTexto,
            ["Limite"] = t.Modo == PavTrecho.Fatia ? "Alargamento" : "Faixa inteira",
            ["Estaca_inicial"] = Estaca.Texto(t.Inicio), ["Estaca_final"] = Estaca.Texto(t.Fim),
            ["Camada"] = cam.Material, ["Ordem"] = ordem, ["Espessura_cm"] = cam.Espessura, ["Profundidade_topo_cm"] = acima * 100.0,
            ["Area_m2"] = t.Area, ["Volume_m3"] = volume,
        };
        foreach ((string nome, object valor) in valores) ps.SetAt(ps.PropertyNameToId(nome), valor);
    }
}
