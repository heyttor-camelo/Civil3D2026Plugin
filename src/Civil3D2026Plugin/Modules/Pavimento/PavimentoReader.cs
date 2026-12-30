using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>O que existe no desenho para o usuario escolher na configuracao.</summary>
internal sealed class PavInventario
{
    public List<string> Corridors { get; } = new();
    public List<string> Alignments { get; } = new();
}

/// <summary>Resumo da leitura, para o painel e o log.</summary>
internal sealed class PavLeitura
{
    public EntradaPavimento Entrada { get; } = new();
    public int Secoes, Quads, Guias, Bordos, DivisasManuais, Divisas, Existente, Sarjeta, Xrefs;
    public bool CorridorPorReferencia;
    /// <summary>Quantos Corridors foram lidos.</summary>
    public int Corridors;
    public List<string> Avisos { get; } = new();
    public SortedSet<string> LayersXref { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Linhas e hachuras de divisa puladas por estarem em layer congelado ou desligado.</summary>
    public int Ocultas;
    public SortedSet<string> CodesLink { get; } = new(StringComparer.OrdinalIgnoreCase);
    public SortedSet<string> CodesFeature { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Le a geometria do desenho, SEM alterar nada: Alignment de referencia, topo do pavimento e bordo (GUIA) do Corridor
/// (inclusive Corridor por data shortcut: so leitura, nunca Rebuild) e as linhas dos xrefs (divisas e bordo existente).
/// </summary>
internal static class PavimentoReader
{
    private const string Modulo = "PAVIMENTO";

    public static PavInventario Inventario(AcadDb.Database db)
    {
        var inv = new PavInventario();
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        CivilDocument civil = CivilDocument.GetCivilDocument(db);
        foreach (AcadDb.ObjectId id in civil.CorridorCollection)
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Corridor c) inv.Corridors.Add(c.Name);
        foreach (AcadDb.ObjectId id in civil.GetAlignmentIds())
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Alignment a) inv.Alignments.Add(a.Name);
        inv.Corridors.Sort(StringComparer.CurrentCultureIgnoreCase);
        inv.Alignments.Sort(StringComparer.CurrentCultureIgnoreCase);
        return inv;
    }

    public static PavLeitura Ler(AcadDb.Database db, PavConfig cfg)
    {
        var r = new PavLeitura();
        using (PluginLog.Medir(Modulo, "Leitura do desenho"))
        using (AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
        {
            CivilDocument civil = CivilDocument.GetCivilDocument(db);

            CivilDb.Alignment? eixo = null;
            foreach (AcadDb.ObjectId id in civil.GetAlignmentIds())
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Alignment a
                    && a.Name.Equals(cfg.Alignment, StringComparison.CurrentCultureIgnoreCase)) { eixo = a; break; }
            var existentes = new List<CivilDb.Corridor>();
            foreach (AcadDb.ObjectId id in civil.CorridorCollection)
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Corridor c) existentes.Add(c);

            if (eixo == null) r.Avisos.Add("Alignment de referência não encontrado: " + (cfg.Alignment.Length == 0 ? "(não escolhido)" : cfg.Alignment));
            else LerEixo(eixo, r);
            // varios Corridors do mesmo viario (um por trecho da via): somam-se, todos no mesmo Alignment
            List<string> nomes = cfg.ListaCorridors();
            if (nomes.Count == 0 && !cfg.SemCorridor) r.Avisos.Add("Corridor não encontrado: (não escolhido)");
            foreach (string nome in nomes)
            {
                CivilDb.Corridor? corredor = existentes.FirstOrDefault(c => c.Name.Equals(nome, StringComparison.CurrentCultureIgnoreCase));
                if (corredor == null) { r.Avisos.Add("Corridor não encontrado: " + nome); continue; }
                try { if (corredor.IsReferenceObject) r.CorridorPorReferencia = true; } catch { /* propriedade pode faltar em algum update */ }
                int antes = r.Entrada.Quads.Count;
                LerCorredor(corredor, cfg, r);
                r.Corridors++;
                if (nomes.Count > 1) PluginLog.Info(Modulo, $"Corridor {nome}: {r.Entrada.Quads.Count - antes} quadros de pavimento");
                if (nomes.Count > 1 && r.Entrada.Quads.Count == antes)
                    r.Avisos.Add($"Corridor {nome}: nenhum link de topo do pavimento ({string.Join(", ", cfg.CodesPavimento)}).");
            }
            LerXrefs(db, tr, cfg, r);
        }
        r.Quads = r.Entrada.Quads.Count; r.Guias = r.Entrada.Guias.Count;
        r.Divisas = r.Entrada.Divisas.Count; r.Existente = r.Entrada.Existente.Count;
        r.Sarjeta = r.Entrada.Sarjeta.Count; r.Bordos = r.Entrada.Bordos.Count; r.DivisasManuais = r.Entrada.DivisasManuais.Count;
        if (r.Quads == 0 && cfg.SemCorridor)
        {
            if (r.Bordos == 0) r.Avisos.Add("Nenhuma polyline nos layers de Bordo do pavimento (" + string.Join("; ", cfg.LayersBordo) + ").");
        }
        else if (r.Quads == 0 && r.Avisos.Count == 0)
            r.Avisos.Add("Nenhum link de topo do pavimento (" + string.Join(", ", cfg.CodesPavimento) + ") no Corridor.");
        if (r.Guias == 0 && r.Bordos == 0 && r.Quads > 0)
            r.Avisos.Add("Nenhuma feature line de bordo (" + string.Join(", ", cfg.CodesGuia) + ") no Corridor.");
        if (r.Divisas == 0) r.Avisos.Add("Nenhuma divisa de faixa nos layers escolhidos dos xrefs.");
        PluginLog.Info(Modulo, $"Lido: {r.Secoes} seções, {r.Quads} quadros de pavimento, {r.Guias} linhas de bordo, " +
            $"{r.Bordos} polylines de bordo, {r.Divisas} divisas, {r.DivisasManuais} divisas manuais, {r.Existente} linhas de bordo existente, {r.Sarjeta} de sarjeta existente, {r.Xrefs} xrefs" +
            (r.Corridors > 1 ? $", {r.Corridors} Corridors" : "") + (r.CorridorPorReferencia ? " (Corridor por data shortcut)" : ""));
        foreach (string a in r.Avisos) PluginLog.Aviso(Modulo, a);
        return r;
    }

    // ------------------------------------------------------------------ eixo

    /// <summary>
    /// So o eixo de referencia (rapido, sem ler Corridor nem xref): serve ao station tracking do diagrama linear antes de o
    /// desenho ser lido. Null se o Alignment da Configuracao nao existe.
    /// </summary>
    internal static EixoRef? EixoDe(AcadDb.Database db, PavConfig cfg)
    {
        if (cfg.Alignment.Length == 0) return null;
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(db).GetAlignmentIds())
        {
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not CivilDb.Alignment a
                || !a.Name.Equals(cfg.Alignment, StringComparison.CurrentCultureIgnoreCase)) continue;
            var r = new PavLeitura();
            LerEixo(a, r);
            return r.Entrada.Eixo.Count >= 2 ? new EixoRef(r.Entrada.Eixo) : null;
        }
        return null;
    }

    private static void LerEixo(CivilDb.Alignment al, PavLeitura r)
    {
        double ini = al.StartingStation, fim = al.EndingStation;
        const double passo = 2.0;
        var est = new List<double>();
        for (double s = ini; s < fim - 1e-6; s += passo) est.Add(s);
        est.Add(fim);
        foreach (double s in est)
        {
            double x = 0, y = 0;
            try { al.PointLocation(s, 0, ref x, ref y); }
            catch (System.Exception) { continue; }
            r.Entrada.Eixo.Add((s, x, y));
        }
    }

    // ------------------------------------------------------------------ corredor

    private static bool TemCode(string[] codes, List<string> procurados)
    {
        foreach (string c in codes)
            foreach (string p in procurados)
                if (c.Equals(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static void LerCorredor(CivilDb.Corridor corredor, PavConfig cfg, PavLeitura r)
    {
        foreach (CivilDb.Baseline b in corredor.Baselines)
        {
            // regioes em ordem de estaca, para cortar o bordo onde nao ha Region
            var regioes = new List<(double Ini, double Fim)>();
            foreach (CivilDb.BaselineRegion reg in b.BaselineRegions)
            {
                regioes.Add((Math.Min(reg.StartStation, reg.EndStation), Math.Max(reg.StartStation, reg.EndStation)));
                try { LerRegiao(b, reg, cfg, r); }
                catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Region '{reg.Name}' da baseline '{b.Name}' não lida: {ex.Message}"); }
            }
            regioes.Sort((x, y) => x.Ini.CompareTo(y.Ini));
            try { LerGuias(b, regioes, cfg, r); }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Feature lines da baseline '{b.Name}' não lidas: {ex.Message}"); }
        }
    }

    // Uma secao = para cada subassembly (pelo indice), os links de topo do pavimento (inicio e fim em planta).
    private static void LerRegiao(CivilDb.Baseline b, CivilDb.BaselineRegion reg, PavConfig cfg, PavLeitura r)
    {
        List<List<(Pt A, Pt B)>>? anterior = null;
        CivilDb.OffsetBaseline?[]? ganchosDaRegiao = null;
        int nSubs = -1;
        foreach (CivilDb.AppliedAssembly aa in reg.AppliedAssemblies)
        {
            var secao = new List<List<(Pt A, Pt B)>>();
            var subs = aa.GetAppliedSubassemblies();
            // o gancho de cada subassembly e o mesmo na Region toda: decidido na primeira secao (ler o gancho custa ~3 s no SL21)
            if (ganchosDaRegiao == null || nSubs != subs.Count) { ganchosDaRegiao = OffsetsDosPontos(b, subs); nSubs = subs.Count; }
            CivilDb.OffsetBaseline?[] ganchos = ganchosDaRegiao;
            for (int i = 0; i < subs.Count; i++)
            {
                CivilDb.AppliedSubassembly sub = subs[i];
                CivilDb.OffsetBaseline? gancho = ganchos[i];
                var links = new List<(Pt A, Pt B)>();
                foreach (CivilDb.CalculatedLink l in sub.Links)
                {
                    string[] codes = l.CorridorCodes.Cast<string>().ToArray();
                    foreach (string c in codes) r.CodesLink.Add(c);
                    if (!TemCode(codes, cfg.CodesPavimento)) continue;
                    Pt? p0 = null, p1 = null;
                    foreach (CivilDb.CalculatedPoint p in l.CalculatedPoints)
                    {
                        Point3d w;
                        try { w = gancho != null ? gancho.StationOffsetElevationToXYZ(p.StationOffsetElevationToBaseline) : b.StationOffsetElevationToXYZ(p.StationOffsetElevationToBaseline); }
                        catch (System.Exception) { w = b.StationOffsetElevationToXYZ(p.StationOffsetElevationToBaseline); }
                        var pt = new Pt(w.X, w.Y);
                        p0 ??= pt; p1 = pt;
                    }
                    if (p0 != null && p1 != null) links.Add((p0.Value, p1.Value));
                }
                secao.Add(links);
            }
            r.Secoes++;
            if (anterior != null)
                for (int j = 0; j < Math.Min(anterior.Count, secao.Count); j++)
                    foreach (var (a, d) in SecaoLinks.Casar(anterior[j], secao[j]))
                    {
                        if (Dist(a.A, d.A) < 0.0015 && Dist(a.B, d.B) < 0.0015) continue;
                        r.Entrada.Quads.Add(new[] { a.A, a.B, d.B, d.A });
                    }
            anterior = secao;
        }
    }

    /// <summary>
    /// Para cada subassembly da secao, o offset baseline em que estao a estaca e o afastamento dos pontos dela, ou null quando
    /// estao na baseline. Subassembly presa num offset baseline (assembly com offset) da os pontos no offset baseline quando o
    /// Corridor e nativo (e no PAV com o GEO aberto); pelo data shortcut sozinho eles ja vem na baseline. Lidos pela baseline
    /// errada, as pistas iam parar no eixo, umas sobre as outras (SL21, 21/12/2026). Decide por offset baseline: a origem das
    /// subassemblies presas nele tem de cair sobre ele.
    /// </summary>
    private static CivilDb.OffsetBaseline?[] OffsetsDosPontos(CivilDb.Baseline b, CivilDb.AppliedSubassemblyCollection subs)
    {
        var r = new CivilDb.OffsetBaseline?[subs.Count];
        var grupos = new Dictionary<string, (CivilDb.OffsetBaseline Ob, double DOb, double DBase, List<int> Itens)>();
        for (int i = 0; i < subs.Count; i++)
        {
            CivilDb.OffsetBaseline? ob = null;
            try { ob = subs[i].BaselineHookedTo as CivilDb.OffsetBaseline; } catch (System.Exception) { /* na baseline */ }
            if (ob == null) continue;
            string k = ob.Name ?? "";
            if (!grupos.TryGetValue(k, out var g)) g = (ob, double.MaxValue, double.MaxValue, new List<int>());
            g.Itens.Add(i);
            try
            {
                Point3d o = subs[i].OriginStationOffsetElevationToBaseline;
                Point3d sobre = ob.StationOffsetElevationToXYZ(new Point3d(o.X, 0, 0));
                Point3d pelaOb = ob.StationOffsetElevationToXYZ(o), pelaBase = b.StationOffsetElevationToXYZ(o);
                g.DOb = Math.Min(g.DOb, Math.Sqrt((pelaOb.X - sobre.X) * (pelaOb.X - sobre.X) + (pelaOb.Y - sobre.Y) * (pelaOb.Y - sobre.Y)));
                g.DBase = Math.Min(g.DBase, Math.Sqrt((pelaBase.X - sobre.X) * (pelaBase.X - sobre.X) + (pelaBase.Y - sobre.Y) * (pelaBase.Y - sobre.Y)));
            }
            catch (System.Exception) { /* fica na baseline */ }
            grupos[k] = g;
        }
        foreach (var g in grupos.Values)
            if (g.DOb < double.MaxValue && g.DOb + 0.05 < g.DBase)
                foreach (int i in g.Itens) r[i] = g.Ob;
        return r;
    }

    private static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static void LerGuias(CivilDb.Baseline b, List<(double Ini, double Fim)> regioes, PavConfig cfg, PavLeitura r)
    {
        // feature lines da baseline e das offset baselines (canteiro central, ciclovia, BRT costumam vir de offset baseline:
        // sem elas o meio-fio do meio da via nao existia e as duas pistas viravam uma faixa so, SL21 em 21/12/2026)
        var colecoes = new List<(CivilDb.FeatureLineCollection Col, bool Principal)>();
        foreach (CivilDb.FeatureLineCollection col in b.MainBaselineFeatureLines.FeatureLineCollectionMap) colecoes.Add((col, true));
        try
        {
            foreach (CivilDb.BaselineFeatureLines ob in b.OffsetBaselineFeatureLinesCol)
                foreach (CivilDb.FeatureLineCollection col in ob.FeatureLineCollectionMap) colecoes.Add((col, false));
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Offset baselines de '{b.Name}' não lidas: {ex.Message}"); }
        foreach (var (col, principal) in colecoes)
            foreach (CivilDb.CorridorFeatureLine fl in col)
            {
                string code = fl.CodeName ?? "";
                r.CodesFeature.Add(code);
                if (!cfg.CodesGuia.Any(c => c.Equals(code, StringComparison.OrdinalIgnoreCase))) continue;
                var atual = new List<Pt>();
                double estAnt = double.NaN;
                void Fechar() { if (atual.Count >= 2) r.Entrada.Guias.Add(atual); atual = new List<Pt>(); }
                foreach (CivilDb.FeatureLinePoint p in fl.FeatureLinePoints)
                {
                    double est = p.Station;
                    // onde a baseline fica sem Region o Civil liga os dois lados com uma reta: corta ali (a estaca da offset
                    // baseline e a dela, nao a da baseline: la so vale o IsBreak)
                    if (principal && !double.IsNaN(estAnt) && SaltaVao(regioes, estAnt, est)) Fechar();
                    Point3d w = p.XYZ;
                    atual.Add(new Pt(w.X, w.Y));
                    estAnt = est;
                    if (p.IsBreak) { Fechar(); estAnt = double.NaN; }
                }
                Fechar();
            }
    }

    private static bool SaltaVao(List<(double Ini, double Fim)> regioes, double a, double b)
    {
        if (a > b) (a, b) = (b, a);
        for (int k = 1; k < regioes.Count; k++)
        {
            double fimAnt = regioes[k - 1].Fim, ini = regioes[k].Ini;
            if (ini - fimAnt <= 0.01) continue;
            if (a <= fimAnt + 0.01 && b >= ini - 0.01) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ xrefs

    private static void LerXrefs(AcadDb.Database db, AcadDb.Transaction tr, PavConfig cfg, PavLeitura r)
    {
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        var xrefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tipos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // layer congelado ou desligado no desenho nao conta: o Heyvid congela a sinalizacao velha de um xref (Sinfronio, 30/12/2026)
        var lt = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        var estados = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int Estado(string nome) // 0 = visivel, 1 = desligado, 2 = congelado
        {
            if (estados.TryGetValue(nome, out int e)) return e;
            e = lt.Has(nome) && tr.GetObject(lt[nome], AcadDb.OpenMode.ForRead) is AcadDb.LayerTableRecord l ? (l.IsFrozen ? 2 : l.IsOff ? 1 : 0) : 0;
            return estados[nome] = e;
        }
        Andar(tr, ms, Matrix3d.Identity, null, null, 0, cfg, r, xrefs, tipos, Estado);
        r.Xrefs = xrefs.Count;
    }

    private static void Andar(AcadDb.Transaction tr, AcadDb.BlockTableRecord btr, Matrix3d m, string? xref, string? herdado, int nivel,
        PavConfig cfg, PavLeitura r, HashSet<string> xrefs, Dictionary<string, int> tipos, Func<string, int> estado, bool sobCongelado = false)
    {
        foreach (AcadDb.ObjectId id in btr)
        {
            if (id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Entity en) continue;
            string lay = en.Layer;
            if ((lay == "0" || lay.EndsWith("|0", StringComparison.Ordinal)) && herdado != null) lay = herdado; // layer 0 herda do bloco
            if (en is AcadDb.BlockReference br)
            {
                if (tr.GetObject(br.BlockTableRecord, AcadDb.OpenMode.ForRead) is not AcadDb.BlockTableRecord sub) continue;
                bool ehXref = sub.IsFromExternalReference;
                if (!ehXref && xref == null) continue;          // bloco comum do desenho atual: nao interessa
                if (ehXref) xrefs.Add(sub.Name);
                // bloco (ou xref) em layer congelado: nada dele aparece (so a divisa deixa de contar; cadastro e bordo seguem)
                if (nivel < 8 && !sub.IsLayout)
                    Andar(tr, sub, m * br.BlockTransform, ehXref ? sub.Name : xref, lay, nivel + 1, cfg, r, xrefs, tipos, estado, sobCongelado || estado(br.Layer) == 2);
                continue;
            }
            if (en is not AcadDb.Curve c || en is AcadDb.Ray || en is AcadDb.Xline) continue;
            string nome = lay.Split('|')[^1];
            // 0 = nao interessa, 1 = divisa, 2 = bordo existente, 3 = contorno da sarjeta existente, 4 = bordo do pavimento,
            // 5 = divisa manual (PAV-DIVISA, so do proprio desenho)
            // (resultado guardado por layer: o cadastro tem milhares de linhas)
            if (!tipos.TryGetValue(nome, out int tipo))
            {
                tipo = nome.Equals(PavConfig.LayerDivisaManual, StringComparison.OrdinalIgnoreCase) ? 5
                    : nome.Equals(PavConfig.LayerBordoManual, StringComparison.OrdinalIgnoreCase) || PavConfig.Casa(nome, cfg.LayersBordo) ? 4
                    : PavConfig.Casa(nome, cfg.LayersExistente) ? 2
                    : PavConfig.Casa(nome, cfg.LayersSarjeta) ? 3
                    : PavConfig.Casa(nome, cfg.LayersDivisa) && !PavConfig.Casa(nome, cfg.LayersIgnorar) ? 1 : 0;
                tipos[nome] = tipo;
            }
            if (xref != null) r.LayersXref.Add(nome);
            // linhas do proprio desenho: as do cadastro (bordo e sarjeta existentes), que as vezes sao copiadas para ele, e as
            // polylines de bordo do pavimento; divisa de faixa vale so a dos xrefs
            if (tipo == 0 || (xref == null && tipo == 1) || (xref != null && tipo == 5)) continue;
            if (tipo == 1 && (sobCongelado || estado(lay) != 0)) { r.Ocultas++; continue; }
            List<Point3d> pts;
            try { pts = Pontos(c); }
            catch (System.Exception) { continue; }
            if (pts.Count < 2) continue;
            var linha = new List<Pt>(pts.Count);
            foreach (Point3d q in pts) { Point3d w = q.TransformBy(m); linha.Add(new Pt(w.X, w.Y)); }
            (tipo == 2 ? r.Entrada.Existente : tipo == 3 ? r.Entrada.Sarjeta : tipo == 4 ? r.Entrada.Bordos : tipo == 5 ? r.Entrada.DivisasManuais : r.Entrada.Divisas).Add(linha);
        }
    }

    /// <summary>Vertices da curva, com os arcos trocados por cordas de flecha 1 cm.</summary>
    internal static List<Point3d> Pontos(AcadDb.Curve c)
    {
        var p = new List<Point3d>();
        if (c is AcadDb.Polyline pl)
        {
            int nv = pl.NumberOfVertices, ns = pl.Closed ? nv : nv - 1;
            for (int i = 0; i < nv; i++)
            {
                p.Add(pl.GetPoint3dAt(i));
                if (i < ns && Math.Abs(pl.GetBulgeAt(i)) > 1e-6)
                {
                    double raio = pl.GetArcSegmentAt(i).Radius, ang = 4 * Math.Atan(Math.Abs(pl.GetBulgeAt(i)));
                    int n = (int)Math.Ceiling(ang / (2 * Math.Acos(Math.Max(0, 1 - 0.01 / Math.Max(0.0101, raio)))));
                    n = Math.Clamp(n, 1, 720);
                    for (int j = 1; j < n; j++) p.Add(pl.GetPointAtParameter(i + (double)j / n));
                }
            }
            if (pl.Closed && nv > 0) p.Add(pl.GetPoint3dAt(0));
        }
        else if (c is AcadDb.Line ln) { p.Add(ln.StartPoint); p.Add(ln.EndPoint); }
        else
        {
            double len = c.GetDistanceAtParameter(c.EndParam);
            int n = Math.Clamp((int)Math.Ceiling(len / 0.25), 2, 20000);
            for (int j = 0; j <= n; j++) p.Add(c.GetPointAtDist(Math.Min(len, len * j / n)));
        }
        return p;
    }
}
