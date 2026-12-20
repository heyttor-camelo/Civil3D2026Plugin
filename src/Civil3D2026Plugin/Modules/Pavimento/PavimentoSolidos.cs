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
/// nao destrutivo), abaixa a surface da espessura da camada de cima e gera o solido com <c>CreateSolidsAtDepth</c> (que
/// sobe a partir da surface), e repete para a camada seguinte. A surface temporaria e apagada. Cada solido leva o
/// Property Set C3D_PAVIMENTO. O contorno vai simplificado em milimetros: com um vertice a cada poucos centimetros o
/// Civil nao gera o solido em parte dos trechos, ou gera com volume errado sem avisar; por isso o volume e conferido.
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

    /// <summary>
    /// Tentativas, em ordem: desvio maximo do contorno simplificado e recuo do contorno para dentro (m). A divisa da faixa
    /// corre em cima de arestas da surface de topo, e ha lugares em que o Civil nao fecha o solido ali: recuar uns
    /// milimetros resolve. Pedaco de mais de 20 m2: so as tres primeiras, depois divide ao meio.
    /// </summary>
    private static readonly (double Tol, double Recuo)[] Tentativas =
        { (0.005, 0), (0.002, 0.002), (0.002, 0.005), (0.002, 0), (0.01, 0), (0.002, 0.01), (0.002, 0.02) };

    private static Point2dCollection Pontos(List<Pt> anel)
    {
        var c = new Point2dCollection(anel.Count);
        foreach (Pt p in anel) c.Add(new Point2d(p.X, p.Y));
        return c;
    }

    /// <summary>Tira do anel fechado os vertices que ficam a menos de <paramref name="tol"/> da linha que sobra (Douglas-Peucker).</summary>
    internal static List<Pt> Simplificar(List<Pt> anel, double tol)
    {
        int n = anel.Count;
        if (tol <= 0 || n < 5) return anel;
        int longe = 0; double maior = 0;
        for (int i = 1; i < n; i++)
        {
            double d = Math.Pow(anel[i].X - anel[0].X, 2) + Math.Pow(anel[i].Y - anel[0].Y, 2);
            if (d > maior) { maior = d; longe = i; }
        }
        var fica = new bool[n];
        fica[0] = fica[longe] = true;
        var pilha = new Stack<(int De, int Ate)>();
        pilha.Push((0, longe)); pilha.Push((longe, n));
        while (pilha.Count > 0)
        {
            (int de, int ate) = pilha.Pop();
            Pt a = anel[de], b = anel[ate % n];
            double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy, pior = 0;
            int k = -1;
            for (int i = de + 1; i < ate; i++)
            {
                double t = l2 > 0 ? Math.Clamp(((anel[i].X - a.X) * dx + (anel[i].Y - a.Y) * dy) / l2, 0, 1) : 0;
                double ex = a.X + t * dx - anel[i].X, ey = a.Y + t * dy - anel[i].Y, d = Math.Sqrt(ex * ex + ey * ey);
                if (d > pior) { pior = d; k = i; }
            }
            if (k >= 0 && pior > tol) { fica[k] = true; pilha.Push((de, k)); pilha.Push((k, ate)); }
        }
        var r = new List<Pt>();
        for (int i = 0; i < n; i++) if (fica[i]) r.Add(anel[i]);
        return r.Count >= 3 ? r : anel;
    }

    /// <summary>Surface temporaria: as de topo coladas e recortadas pelo contorno do pedaco.</summary>
    private static CivilDb.TinSurface Recortar(AcadDb.Database db, AcadDb.Transaction tr, IEnumerable<CivilDb.TinSurface> topo,
        List<List<Pt>> aneis, double tol, string nome)
    {
        AcadDb.ObjectId id = CivilDb.TinSurface.Create(db, nome);
        var tmp = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
        try
        {
            foreach (CivilDb.TinSurface x in topo) tmp.PasteSurface(x.ObjectId);
            // nao destrutivo = recorta os triangulos na linha do contorno (destrutivo esvaziava a surface)
            tmp.BoundariesDefinition.AddBoundaries(Pontos(Simplificar(aneis[0], tol)), 0.05, Autodesk.Civil.SurfaceBoundaryType.Outer, true);
            for (int i = 1; i < aneis.Count; i++)
                if (aneis[i].Count >= 3) tmp.BoundariesDefinition.AddBoundaries(Pontos(Simplificar(aneis[i], tol)), 0.05, Autodesk.Civil.SurfaceBoundaryType.Hide, true);
            tmp.Rebuild();
            return tmp;
        }
        catch (System.Exception) { ApagarTemporaria(tmp); throw; }
    }

    private static void ApagarTemporaria(CivilDb.TinSurface? tmp)
    {
        try { if (tmp != null && !tmp.IsErased) tmp.Erase(); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Sólidos: surface temporária não apagada: " + ex.Message); }
    }

    /// <summary>
    /// Solidos das camadas de um pedaco, de cima para baixo. Devolve nulo, sem deixar nada no desenho, se algum nao sair ou
    /// sair com volume diferente de area x espessura.
    /// </summary>
    private static List<(AcadDb.Entity Ent, int Camada, double Volume)>? Camadas(AcadDb.Transaction tr, CivilDb.TinSurface tmp, double area,
        IReadOnlyList<PavCamada> camadas, IReadOnlyList<string> layers, out string motivo)
    {
        var r = new List<(AcadDb.Entity Ent, int Camada, double Volume)>();
        motivo = "";
        try
        {
            for (int c = 0; c < camadas.Count; c++)
            {
                double e = camadas[c].Espessura / 100.0, soma = 0;
                tmp.RaiseSurface(-e);   // a surface vai para o fundo da camada: o solido sobe dali a espessura
                foreach (AcadDb.ObjectId id in tmp.CreateSolidsAtDepth(e, layers[c], 256))
                {
                    if (tr.GetObject(id, AcadDb.OpenMode.ForWrite) is not AcadDb.Entity ent) continue;
                    double vol = 0;
                    if (ent is AcadDb.Solid3d s3) { try { vol = s3.MassProperties.Volume; } catch (System.Exception) { } }
                    r.Add((ent, c, vol));
                    soma += vol;
                }
                if (Math.Abs(soma - area * e) > 0.005 * area * e) { motivo = $"volume {soma:0.00} m³ em vez de {area * e:0.00}"; break; }
            }
        }
        catch (System.Exception ex) { motivo = ex.Message; }
        if (motivo.Length == 0) return r;
        foreach (var x in r) x.Ent.Erase();
        return null;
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
            List<string> layers = camadas.Select(x => LayerDaCamada(s.Dados.Config, sol, x)).ToList();
            List<AcadDb.ObjectId> layerIds = layers.Select(x => GarantirLayer(tr, db, x, sol)).ToList();
            var topos = new double[camadas.Count];
            for (int c = 1; c < camadas.Count; c++) topos[c] = topos[c - 1] + camadas[c - 1].Espessura / 100.0;
            double semSolido = 0, semSurface = 0;
            string motivo = "";

            void Guardar(List<(AcadDb.Entity Ent, int Camada, double Volume)> feito)
            {
                foreach (var (ent, c, vol) in feito)
                {
                    ent.LayerId = layerIds[c];
                    ent.ColorIndex = 256;
                    ent.XData = new AcadDb.ResultBuffer(
                        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, PavimentoHatch.RegApp),
                        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
                        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
                    t.ListaSolidos().Add(ent.Handle.Value.ToString("X"));
                    volume += vol; solidos++;
                    if (definicao.IsNull) continue;
                    try { Propriedades(tr, ent, definicao, t, sol, camadas[c], c + 1, topos[c], vol); }
                    catch (System.Exception ex) { PluginLog.Diag(Modulo, $"Sólidos: Property Set do trecho {t.Id}: {ex.Message}"); }
                }
            }

            void Fazer(Regiao pedaco, int nivel)
            {
                List<List<Pt>> aneis = pedaco.Aneis();
                if (aneis.Count == 0 || aneis[0].Count < 3) return;
                double certa = pedaco.Area;
                var cobrem = topo.Where(x => Cobre(x, aneis[0], pedaco.PontoInterno())).ToList();
                if (cobrem.Count == 0) { semSurface += certa; return; }
                // contorno simplificado de outro jeito ate a area e os volumes baterem; se nao bater, divide ao meio
                foreach ((double tol, double recuo) in certa > 20 ? Tentativas.Take(3) : Tentativas)
                {
                    CivilDb.TinSurface? tmp = null;
                    List<(AcadDb.Entity Ent, int Camada, double Volume)>? feito = null;
                    double area = 0;
                    try
                    {
                        Regiao alvo = recuo > 0 ? pedaco.Encolher(recuo) : pedaco;
                        if (alvo.Vazia) break;
                        tmp = Recortar(db, tr, cobrem, recuo > 0 ? alvo.Aneis() : aneis, tol, $"C3DPAV-TMP-{t.Id}-{Guid.NewGuid():N}");
                        area = tmp.GetTerrainProperties().SurfaceArea2D;
                        if (area > 1.01 * certa) motivo = $"a surface recortada tem {area:0.0} m² em vez de {certa:0.0}";
                        else
                        {
                            feito = Camadas(tr, tmp, area, camadas, layers, out string m);
                            if (feito == null) motivo = m;
                        }
                    }
                    catch (System.Exception ex) { motivo = ex.Message; }
                    finally { ApagarTemporaria(tmp); }
                    if (feito != null)
                    {
                        // a surface de topo pode nao cobrir o pedaco todo
                        if (recuo <= 0 && area < 0.99 * certa) semSurface += certa - area;
                        Guardar(feito);
                        return;
                    }
                    PluginLog.Diag(Modulo, $"Sólidos: trecho {t.Id}, pedaço de {certa:0.0} m² perto de {aneis[0][0].X:0.00},{aneis[0][0].Y:0.00}, contorno a {tol * 1000:0} mm, recuo {recuo * 1000:0} mm: {motivo}");
                }
                List<Regiao> metades = nivel < 9 ? s.Modelo!.DividirNoMeio(pedaco, 2.0) : new List<Regiao>();
                if (metades.Count == 0) { semSolido += certa; return; }
                foreach (Regiao r in metades) Fazer(r, nivel + 1);
            }

            foreach (Regiao pedaco in reg.Partes()) Fazer(pedaco, 0);
            if (semSurface > 0.05) avisos.Add($"Trecho {t.Id}: {semSurface:0.0} de {reg.Area:0.0} m² fora das surfaces de topo, sem sólido.");
            if (semSolido > 0.05) avisos.Add($"Trecho {t.Id}: {semSolido:0.0} de {reg.Area:0.0} m² sem sólido ({motivo}).");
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
