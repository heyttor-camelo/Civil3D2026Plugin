using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcCor = Autodesk.AutoCAD.Colors.Color;
using CivilEstilos = Autodesk.Civil.DatabaseServices.Styles;
using SW = System.Windows;
using WC = System.Windows.Controls;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Corredor na base do mapa-chave. Em vez de explodir o corredor (que traz tudo), o mapa desenha so
/// o que foi escolhido: as feature lines dos codes de ponto marcados (polilinhas) e hachuras em planta
/// dos links e shapes dos codes marcados (faixa entre a menor e a maior distancia ao eixo de cada
/// link/shape, secao a secao). Cada code vai para a sua layer (MAPA_CHAVE_FL_&lt;code&gt;,
/// MAPA_CHAVE_LINK_&lt;code&gt;, MAPA_CHAVE_SHAPE_&lt;code&gt;): cor, transparencia e visibilidade
/// se ajustam pela layer. A escolha vale para todos os corredores da base e fica no desenho;
/// "Reler a base do Model" refaz o desenho com o corredor atual.
/// </summary>
internal static class KeyMapCorredor
{
    private const string Mod = "Layouts";
    public const string PrefixoFL = "MAPA_CHAVE_FL_";
    public const string PrefixoLink = "MAPA_CHAVE_LINK_";
    public const string PrefixoShape = "MAPA_CHAVE_SHAPE_";

    private static readonly short[] CoresFL = { 1, 3, 5, 6, 4, 2, 30, 140, 210, 92 };
    private static readonly short[] CoresHachura = { 253, 8, 151, 51, 31, 111, 191, 251, 71, 11 };

    /// <summary>Codes encontrados nos corredores (ordem alfabetica).</summary>
    internal sealed record Codes(List<string> Pontos, List<string> Links, List<string> Shapes);

    public static bool EhCorredor(Transaction tr, ObjectId id)
    {
        if (id.IsNull || id.IsErased || !id.IsValid)
            return false;
        try
        {
            return tr.GetObject(id, OpenMode.ForRead) is CivilDb.Corridor;
        }
        catch (Autodesk.AutoCAD.Runtime.Exception)
        {
            return false;
        }
    }

    public static List<ObjectId> CorredoresDa(Database db, IEnumerable<ObjectId> ids)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        List<ObjectId> r = ids.Where(i => EhCorredor(tr, i)).ToList();
        tr.Commit();
        return r;
    }

    /// <summary>Codes de ponto, link e shape de todos os corredores (pela API; se falhar, pelas secoes).</summary>
    public static Codes LerCodes(Database db, IEnumerable<ObjectId> corredores)
    {
        var p = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var l = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var s = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        using Transaction tr = db.TransactionManager.StartTransaction();
        foreach (ObjectId id in corredores)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not CivilDb.Corridor c)
                continue;
            try
            {
                Somar(p, c.GetPointCodes());
                Somar(l, c.GetLinkCodes());
                Somar(s, c.GetShapeCodes());
            }
            catch (System.Exception ex)
            {
                PluginLog.Aviso(Mod, $"Mapa-chave: codes do corredor {c.Name} lidos pelas secoes ({ex.Message})");
                foreach (CivilDb.Baseline b in c.Baselines)
                    foreach (CivilDb.BaselineRegion reg in b.BaselineRegions)
                        foreach (CivilDb.AppliedAssembly aa in reg.AppliedAssemblies)
                            foreach (CivilDb.AppliedSubassembly asa in aa.GetAppliedSubassemblies())
                            {
                                foreach (CivilDb.CalculatedPoint cp in asa.Points)
                                    Somar(p, cp.CorridorCodes);
                                foreach (CivilDb.CalculatedLink cl in asa.Links)
                                    Somar(l, cl.CorridorCodes);
                                foreach (CivilDb.CalculatedShape cs in asa.Shapes)
                                    Somar(s, cs.CorridorCodes);
                            }
            }
        }
        tr.Commit();
        return new Codes(p.ToList(), l.ToList(), s.ToList());
    }

    private static void Somar(SortedSet<string> alvo, IEnumerable<string>? codes)
    {
        if (codes is null)
            return;
        foreach (string c in codes)
            if (!string.IsNullOrWhiteSpace(c))
                alvo.Add(c.Trim());
    }

    // ------------------------------------------------------------------
    // Corredor -> geometria em memoria -> bloco da base
    // ------------------------------------------------------------------

    /// <summary>Feature line de um code, em planta, com a cor que ela tem na planta (estilo da feature line).</summary>
    internal sealed record CorLinha(string Code, Point2d[] Pts, AcCor? Cor, string? Layer = null);

    /// <summary>Faixa de um link/shape: bordas em planta na menor e na maior distancia ao eixo, secao a secao.</summary>
    internal sealed class CorFaixa
    {
        public string Tipo = "L";
        public string Code = "";
        public readonly List<Point2d> Esq = new();
        public readonly List<Point2d> Dir = new();
        public int UltimaSecao = -1;
    }

    internal sealed class CorDados
    {
        public string Nome = "";
        public string LayerCorredor = "";
        public readonly List<CorLinha> Linhas = new();
        public readonly List<CorFaixa> Faixas = new();

        public IEnumerable<Point2d> Pontos() =>
            Linhas.SelectMany(l => l.Pts).Concat(Faixas.SelectMany(f => f.Esq.Concat(f.Dir)));
    }

    /// <summary>
    /// Le do corredor o que foi escolhido (nada e explodido). null = ainda nao ha escolha de codes.
    /// </summary>
    public static CorDados? Coletar(Transaction tr, Database db, CivilDb.Corridor c, KeyMapConfig cfg)
    {
        if (!cfg.CorEscolhido)
            return null;
        var d = new CorDados { Nome = c.Name };
        try { d.LayerCorredor = c.Layer; } catch (System.Exception) { }
        try
        {
            if (cfg.CorLinks.Count > 0 || cfg.CorShapes.Count > 0)
                Faixas(c, cfg, d);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"Mapa-chave: falha nas hachuras do corredor {c.Name}", ex);
        }
        try
        {
            if (cfg.CorPontos.Count > 0)
                FeatureLines(tr, db, c, cfg, d);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"Mapa-chave: falha nas feature lines do corredor {c.Name}", ex);
        }
        return d;
    }

    /// <summary>
    /// Poe a geometria do corredor no bloco da base, cortada por <paramref name="recorte"/> (contorno
    /// em coordenadas do Model; null = sem corte). Hachuras primeiro (ficam atras das linhas).
    /// </summary>
    public static void Emitir(Transaction tr, Database db, BlockTableRecord btr, CorDados d, KeyMapConfig cfg, Point2d[]? recorte)
    {
        int hachuras = 0, linhas = 0;
        foreach (CorFaixa f in d.Faixas)
        {
            try
            {
                if (Hachurar(tr, db, btr, f, recorte, cfg.LayersOriginais))
                    hachuras++;
            }
            catch (System.Exception ex)
            {
                PluginLog.Aviso(Mod, $"Mapa-chave: hachura do code {f.Code} falhou ({ex.Message})");
            }
        }
        foreach (CorLinha l in d.Linhas)
        {
            IEnumerable<Point2d[]> partes = recorte is null ? new[] { l.Pts } : KeyMapRecorte.Linha(l.Pts, recorte);
            foreach (Point2d[] pts in partes)
            {
                if (pts.Length < 2)
                    continue;
                var pl = new Polyline();
                for (int i = 0; i < pts.Length; i++)
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                var ltO = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (!cfg.LayersOriginais)
                {
                    pl.Layer = LayoutKeyMap.LayerBase; // opcao "uma layer so"
                    pl.ColorIndex = 256;
                }
                else
                {
                    string nome = NomeLayerLinha(ltO, l, d, true);
                    pl.Layer = ltO.Has(nome) ? nome : Layer(tr, db, PrefixoFL, l.Code, CoresFL, 0);
                    if (l.Cor is not null)
                        pl.Color = l.Cor;      // cor da feature line na planta (estilo do Civil)
                    else
                        pl.ColorIndex = 256;
                }
                if (cfg.EspBase >= 0)
                    pl.LineWeight = LineWeight.ByBlock;
                btr.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                LayoutKeyMap.Sanear(tr, db, pl);
                linhas++;
            }
        }
        PluginLog.Info(Mod, $"Mapa-chave: corredor {d.Nome}: {linhas} feature line(s), {hachuras} hachura(s){(recorte is null ? "" : " (recortado)")}");
    }

    private static void FeatureLines(Transaction tr, Database db, CivilDb.Corridor c, KeyMapConfig cfg, CorDados d)
    {
        var cores = new Dictionary<ObjectId, (AcCor? Cor, string? Layer)>();
        foreach (CivilDb.Baseline b in c.Baselines)
        {
            // Trechos com regiao (estaca inicial/final): a feature line nao pode ligar um ponto ao do outro
            // lado de um vao sem regiao (cruzamento), senao atravessa a hachura no mapa (11/12/2026).
            var regioes = new List<(double I, double F)>();
            try
            {
                foreach (CivilDb.BaselineRegion r in b.BaselineRegions)
                    regioes.Add((Math.Min(r.StartStation, r.EndStation), Math.Max(r.StartStation, r.EndStation)));
            }
            catch (System.Exception)
            {
            }
            CivilDb.Alignment? al = null;
            try { al = tr.GetObject(b.AlignmentId, OpenMode.ForRead) as CivilDb.Alignment; } catch (System.Exception) { }
            var grupos = new List<CivilDb.BaselineFeatureLines>();
            try { grupos.Add(b.MainBaselineFeatureLines); } catch (System.Exception) { }
            try
            {
                foreach (CivilDb.BaselineFeatureLines o in b.OffsetBaselineFeatureLinesCol)
                    grupos.Add(o);
            }
            catch (System.Exception)
            {
            }

            foreach (CivilDb.BaselineFeatureLines g in grupos)
            {
                foreach (CivilDb.FeatureLineCollection col in g.FeatureLineCollectionMap)
                {
                    foreach (CivilDb.CorridorFeatureLine fl in col)
                    {
                        string code = fl.CodeName ?? "";
                        if (!cfg.CorPontos.Contains(code))
                            continue;
                        (AcCor? corFl, string? layerFl) = CorDaFeatureLine(tr, db, c, fl, cores);
                        foreach (Point2d[] trecho in Trechos(g == grupos[0] ? al : null, fl, regioes))
                            d.Linhas.Add(new CorLinha(code, trecho, corFl, layerFl));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Pontos da feature line em trechos continuos: quebra onde dois pontos seguidos ficam em regioes
    /// diferentes com vao entre elas (ex. cruzamento sem a subassembly) ou onde o salto e muito maior
    /// que o espacamento normal dos pontos.
    /// </summary>
    private static List<Point2d[]> Trechos(CivilDb.Alignment? al, CivilDb.CorridorFeatureLine fl, List<(double I, double F)> regioes)
    {
        var pts = new List<(Point2d P, double Est)>();
        foreach (CivilDb.FeatureLinePoint fp in fl.FeatureLinePoints)
        {
            var q = new Point2d(fp.XYZ.X, fp.XYZ.Y);
            if (pts.Count > 0 && pts[^1].P.GetDistanceTo(q) <= 1e-4)
                continue;
            double est = double.NaN;
            if (al is not null)
            {
                try
                {
                    double st = 0, off = 0;
                    al.StationOffset(fp.XYZ.X, fp.XYZ.Y, ref st, ref off);
                    est = st;
                }
                catch (System.Exception)
                {
                }
            }
            pts.Add((q, est));
        }
        var saida = new List<Point2d[]>();
        if (pts.Count < 2)
            return saida;

        // Espacamento tipico (mediana) para achar saltos anormais quando a estaca nao for lida.
        var passos = new List<double>();
        for (int i = 1; i < pts.Count; i++)
            passos.Add(pts[i - 1].P.GetDistanceTo(pts[i].P));
        passos.Sort();
        double mediana = passos[passos.Count / 2];
        double limite = Math.Max(5 * mediana, 30);

        int Regiao(double est)
        {
            if (double.IsNaN(est))
                return -1;
            for (int k = 0; k < regioes.Count; k++)
                if (est >= regioes[k].I - 0.01 && est <= regioes[k].F + 0.01)
                    return k;
            return -2; // fora de qualquer regiao
        }
        bool Vao(double e0, double e1)
        {
            if (double.IsNaN(e0) || double.IsNaN(e1) || regioes.Count == 0)
                return false;
            double meio = (e0 + e1) / 2;
            return Regiao(meio) == -2 && Math.Abs(e1 - e0) > 0.05;
        }

        var atual = new List<Point2d> { pts[0].P };
        for (int i = 1; i < pts.Count; i++)
        {
            bool quebra = Vao(pts[i - 1].Est, pts[i].Est) || pts[i - 1].P.GetDistanceTo(pts[i].P) > limite;
            if (quebra)
            {
                if (atual.Count >= 2)
                    saida.Add(atual.ToArray());
                atual = new List<Point2d>();
            }
            atual.Add(pts[i].P);
        }
        if (atual.Count >= 2)
            saida.Add(atual.ToArray());
        return saida;
    }

    /// <summary>
    /// Cor com que a feature line aparece na planta: a do componente de planta do estilo dela
    /// (ByLayer = cor da layer do componente; layer 0/ByBlock = cor do corredor). null se nao der para ler.
    /// So leitura; as propriedades sao buscadas por nome porque mudam entre updates do Civil.
    /// </summary>
    private static (AcCor? Cor, string? Layer) CorDaFeatureLine(Transaction tr, Database db, CivilDb.Corridor c, CivilDb.CorridorFeatureLine fl, Dictionary<ObjectId, (AcCor? Cor, string? Layer)> cache)
    {
        try
        {
            if (fl.GetType().GetProperty("StyleId")?.GetValue(fl) is not ObjectId sid || sid.IsNull)
                return (null, null);
            if (cache.TryGetValue(sid, out (AcCor? Cor, string? Layer) ja))
                return ja;
            AcCor? cor = null;
            string? layer = null;
            DBObject st = tr.GetObject(sid, OpenMode.ForRead);
            CivilEstilos.DisplayStyle? ds = null;
            System.Reflection.MethodInfo? m = st.GetType().GetMethods().FirstOrDefault(x =>
                x.Name == "GetDisplayStylePlan" && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.IsEnum);
            if (m is not null)
            {
                Type te = m.GetParameters()[0].ParameterType;
                object? valor = Enum.GetNames(te).Where(n => n.Equals("FeatureLine", StringComparison.OrdinalIgnoreCase)).Select(n => Enum.Parse(te, n)).FirstOrDefault()
                                ?? Enum.GetValues(te).Cast<object>().FirstOrDefault();
                if (valor is not null)
                    ds = m.Invoke(st, new[] { valor }) as CivilEstilos.DisplayStyle;
            }
            if (ds is not null)
            {
                cor = Resolver(tr, db, ds.Color, ds.Layer, c);
                layer = ds.Layer;
            }
            cache[sid] = (cor, layer);
            return (cor, layer);
        }
        catch (System.Exception)
        {
            return (null, null);
        }
    }

    private static AcCor? Resolver(Transaction tr, Database db, AcCor cor, string? layer, Entity dono)
    {
        if (cor.IsByLayer)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!string.IsNullOrEmpty(layer) && layer != "0" && lt.Has(layer))
                return ((LayerTableRecord)tr.GetObject(lt[layer], OpenMode.ForRead)).Color;
            cor = dono.Color; // layer 0 no estilo: vale o objeto
        }
        else if (cor.IsByBlock)
        {
            cor = dono.Color;
        }
        if (cor.IsByLayer)
            return ((LayerTableRecord)tr.GetObject(dono.LayerId, OpenMode.ForRead)).Color;
        return cor.IsByBlock ? null : cor;
    }

    private static void Faixas(CivilDb.Corridor c, KeyMapConfig cfg, CorDados d)
    {
        int secao = 0;
        foreach (CivilDb.Baseline b in c.Baselines)
        {
            foreach (CivilDb.BaselineRegion region in b.BaselineRegions)
            {
                // chave: tipo|code|subassembly|ordem do elemento com esse code na subassembly
                var abertas = new Dictionary<string, CorFaixa>();
                foreach (CivilDb.AppliedAssembly aa in region.AppliedAssemblies)
                {
                    secao++;
                    foreach (CivilDb.AppliedSubassembly asa in aa.GetAppliedSubassemblies())
                    {
                        long sa = asa.SubassemblyId.Handle.Value;
                        if (cfg.CorLinks.Count > 0)
                        {
                            var ordem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            foreach (CivilDb.CalculatedLink link in asa.Links)
                            {
                                List<string> cs = CodesEscolhidos(link.CorridorCodes, cfg.CorLinks);
                                if (cs.Count == 0)
                                    continue;
                                var soe = new List<Point3d>();
                                foreach (CivilDb.CalculatedPoint cp in link.CalculatedPoints)
                                    soe.Add(cp.StationOffsetElevationToBaseline);
                                foreach (string code in cs)
                                    Somar(b, abertas, d.Faixas, "L", code, sa, ordem, soe, secao);
                            }
                        }
                        if (cfg.CorShapes.Count > 0)
                        {
                            var ordem = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            foreach (CivilDb.CalculatedShape shape in asa.Shapes)
                            {
                                List<string> cs = CodesEscolhidos(shape.CorridorCodes, cfg.CorShapes);
                                if (cs.Count == 0)
                                    continue;
                                var soe = new List<Point3d>();
                                foreach (CivilDb.CalculatedLink sl in shape.CalculatedLinks)
                                    foreach (CivilDb.CalculatedPoint cp in sl.CalculatedPoints)
                                        soe.Add(cp.StationOffsetElevationToBaseline);
                                foreach (string code in cs)
                                    Somar(b, abertas, d.Faixas, "S", code, sa, ordem, soe, secao);
                            }
                        }
                    }
                }
                d.Faixas.AddRange(abertas.Values);
            }
        }
    }

    private static List<string> CodesEscolhidos(IEnumerable<string>? codes, HashSet<string> escolhidos)
    {
        var r = new List<string>();
        if (codes is null)
            return r;
        foreach (string c in codes)
            if (!string.IsNullOrWhiteSpace(c) && escolhidos.Contains(c.Trim()) && !r.Contains(c.Trim(), StringComparer.OrdinalIgnoreCase))
                r.Add(c.Trim());
        return r;
    }

    private static void Somar(CivilDb.Baseline b, Dictionary<string, CorFaixa> abertas, List<CorFaixa> prontas,
        string tipo, string code, long sa, Dictionary<string, int> ordem, List<Point3d> soe, int secao)
    {
        if (soe.Count < 2)
            return;
        ordem.TryGetValue(code, out int k);
        ordem[code] = k + 1;
        string chave = $"{tipo}|{code}|{sa}|{k}";

        Point3d a = soe.MinBy(q => q.Y);
        Point3d z = soe.MaxBy(q => q.Y);
        Point2d pa, pz;
        try
        {
            Point3d wa = b.StationOffsetElevationToXYZ(new Point3d(a.X, a.Y, 0));
            Point3d wz = b.StationOffsetElevationToXYZ(new Point3d(z.X, z.Y, 0));
            pa = new Point2d(wa.X, wa.Y);
            pz = new Point2d(wz.X, wz.Y);
        }
        catch (System.Exception)
        {
            return;
        }

        if (abertas.TryGetValue(chave, out CorFaixa? f) && f.UltimaSecao != secao - 1)
        {
            // Sumiu em alguma secao no meio: fecha a faixa e comeca outra.
            prontas.Add(f);
            abertas.Remove(chave);
            f = null;
        }
        if (f is null)
            abertas[chave] = f = new CorFaixa { Tipo = tipo, Code = code };
        f.Esq.Add(pa);
        f.Dir.Add(pz);
        f.UltimaSecao = secao;
    }

    /// <summary>Contornos (lacos) da faixa: inteira, ou cortada pelo recorte trecho a trecho.</summary>
    internal static List<Point2d[]> Lacos(CorFaixa f, Point2d[]? recorte)
    {
        var lacos = new List<Point2d[]>();
        int n = Math.Min(f.Esq.Count, f.Dir.Count);
        void Trecho(int i0, int i1)
        {
            // contorno do trecho i0..i1 (bordas esquerda indo, direita voltando)
            if (i1 <= i0)
                return;
            var loop = new List<Point2d>();
            for (int i = i0; i <= i1; i++)
                loop.Add(f.Esq[i]);
            for (int i = i1; i >= i0; i--)
                loop.Add(f.Dir[i]);
            lacos.Add(loop.ToArray());
        }
        if (recorte is null)
        {
            Trecho(0, n - 1);
            return lacos;
        }

        int inicio = -1; // inicio do trecho corrido que esta todo dentro do recorte
        for (int i = 0; i + 1 < n; i++)
        {
            var quad = new[] { f.Esq[i], f.Esq[i + 1], f.Dir[i + 1], f.Dir[i] };
            double aq = Math.Abs(KeyMapRecorte.Area(quad));
            bool todoDentro = false;
            Point2d[] parte = Array.Empty<Point2d>();
            if (aq > 1e-9)
            {
                if (KeyMapRecorte.Convexo(quad))
                {
                    parte = KeyMapRecorte.PorConvexo(recorte, quad);
                    todoDentro = parte.Length >= 3 && Math.Abs(Math.Abs(KeyMapRecorte.Area(parte)) - aq) <= 1e-6 * aq;
                }
                else
                {
                    // trecho torcido (curva fechada): entra inteiro se o meio esta dentro
                    var meio = new Point2d(quad.Average(q => q.X), quad.Average(q => q.Y));
                    todoDentro = KeyMapRecorte.Dentro(meio, recorte);
                }
            }
            if (todoDentro)
            {
                if (inicio < 0)
                    inicio = i;
                continue;
            }
            if (inicio >= 0)
            {
                Trecho(inicio, i);
                inicio = -1;
            }
            if (parte.Length >= 3)
                lacos.Add(parte);
        }
        if (inicio >= 0)
            Trecho(inicio, n - 1);
        return lacos;
    }

    private static bool Hachurar(Transaction tr, Database db, BlockTableRecord btr, CorFaixa f, Point2d[]? recorte, bool layersOriginais = true)
    {
        if (f.Esq.Count < 2)
            return false;
        List<Point2d[]> lacos = Lacos(f, recorte);
        if (lacos.Count == 0)
            return false;

        Hatch? h = null;
        int postos = 0;
        foreach (Point2d[] laco in lacos)
        {
            var loop = new Point2dCollection();
            foreach (Point2d p in laco)
                Adicionar(loop, p);
            if (loop.Count > 2 && loop[0].GetDistanceTo(loop[loop.Count - 1]) < 1e-4)
                loop.RemoveAt(loop.Count - 1);
            if (loop.Count < 3 || Math.Abs(Area(loop)) < 1e-3)
                continue;
            loop.Add(loop[0]);
            var bulges = new DoubleCollection();
            for (int i = 0; i < loop.Count; i++)
                bulges.Add(0);

            if (h is null)
            {
                h = new Hatch();
                h.SetDatabaseDefaults(db);
                h.Layer = !layersOriginais ? LayoutKeyMap.LayerBase
                    : f.Tipo == "L" ? Layer(tr, db, PrefixoLink, f.Code, CoresHachura, 50) : Layer(tr, db, PrefixoShape, f.Code, CoresHachura, 50);
                h.ColorIndex = 256;
                btr.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                LayoutKeyMap.Sanear(tr, db, h);
                h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                h.Associative = false;
            }
            try
            {
                h.AppendLoop(HatchLoopTypes.Polyline, loop, bulges);
                postos++;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
            }
        }
        if (h is null)
            return false;
        if (postos == 0)
        {
            h.Erase();
            return false;
        }
        try
        {
            h.EvaluateHatch(true);
            return true;
        }
        catch (Autodesk.AutoCAD.Runtime.Exception ex)
        {
            PluginLog.Aviso(Mod, $"Mapa-chave: hachura do code {f.Code} nao fechou ({ex.Message})");
            h.Erase();
            return false;
        }
    }

    private static void Adicionar(Point2dCollection loop, Point2d p)
    {
        if (loop.Count == 0 || loop[loop.Count - 1].GetDistanceTo(p) > 1e-4)
            loop.Add(p);
    }

    private static double Area(Point2dCollection p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++)
        {
            Point2d u = p[i], v = p[(i + 1) % p.Count];
            a += u.X * v.Y - v.X * u.Y;
        }
        return a / 2;
    }

    internal static string LayerDaFaixa(CorFaixa f) => (f.Tipo == "L" ? PrefixoLink : PrefixoShape) + Limpo(f.Code);

    internal static string LayerDaLinha(CorLinha l) => PrefixoFL + Limpo(l.Code);

    /// <summary>Layer em que a feature line vai para o mapa: a do estilo dela (layer 0 = a do corredor) ou a do code.</summary>
    internal static string NomeLayerLinha(LayerTable lt, CorLinha l, CorDados d, bool originais)
    {
        if (!originais)
            return LayoutKeyMap.LayerBase;
        string? lo = !string.IsNullOrEmpty(l.Layer) && l.Layer != "0" ? l.Layer : d.LayerCorredor;
        return !string.IsNullOrEmpty(lo) && lt.Has(lo) ? lo : LayerDaLinha(l);
    }

    /// <summary>Layer do code (criada na primeira vez com cor da paleta; depois o usuario manda nela).</summary>
    private static string Layer(Transaction tr, Database db, string prefixo, string code, short[] cores, int transparencia)
    {
        string nome = prefixo + Limpo(code);
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(nome))
            return nome;
        lt.UpgradeOpen();
        int idx = 0;
        foreach (ObjectId id in lt)
            if (tr.GetObject(id, OpenMode.ForRead) is LayerTableRecord l && l.Name.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase))
                idx++;
        var ltr = new LayerTableRecord
        {
            Name = nome,
            Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, cores[idx % cores.Length])
        };
        lt.Add(ltr);
        tr.AddNewlyCreatedDBObject(ltr, true);
        // Transparencia so depois de a layer estar no desenho (antes dava eNoDatabase e o corredor sumia do mapa).
        if (transparencia > 0)
        {
            try
            {
                ltr.Transparency = new Autodesk.AutoCAD.Colors.Transparency((byte)Math.Round(255 * (100 - transparencia) / 100.0));
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                PluginLog.Aviso(Mod, $"Mapa-chave: transparencia da layer {nome} nao aplicada ({ex.Message})");
            }
        }
        return nome;
    }

    private static string Limpo(string code)
    {
        const string proibidos = "<>/\\\":;?*|,=`";
        var sb = new System.Text.StringBuilder();
        foreach (char ch in code.Trim())
            sb.Append(proibidos.IndexOf(ch) >= 0 ? '_' : ch);
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Janela
    // ------------------------------------------------------------------

    /// <summary>
    /// Janela com os codes dos corredores para marcar. Grava a escolha em <paramref name="cfg"/> e
    /// retorna true se confirmada.
    /// </summary>
    public static bool Escolher(Database db, List<ObjectId> corredores, KeyMapConfig cfg)
    {
        Codes codes = LerCodes(db, corredores);
        var nomes = new List<string>();
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in corredores)
                if (tr.GetObject(id, OpenMode.ForRead) is CivilDb.Corridor c)
                    nomes.Add(c.Name);
            tr.Commit();
        }

        // Janela de opcoes: sempre clara (pedido de 18/12/2026).
        ToolTheme t = ToolTheme.Light;
        var w = new SW.Window
        {
            Title = "Corredor no mapa-chave",
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 12,
            Width = 720,
            Height = 560,
            MinWidth = 520,
            MinHeight = 360,
            ShowInTaskbar = false,
            Background = t.Back,
            Foreground = t.Text,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.DockPanel { Margin = new SW.Thickness(12), LastChildFill = true };
        var cab = new WC.TextBlock
        {
            Text = (nomes.Count == 1 ? "Corredor: " : "Corredores: ") + string.Join(", ", nomes),
            TextWrapping = SW.TextWrapping.Wrap,
            Foreground = t.Text,
            Margin = new SW.Thickness(0, 0, 0, 8),
            ToolTip = "A escolha vale para todos os corredores da base do mapa-chave. Cada code vai para uma layer propria (MAPA_CHAVE_FL_, MAPA_CHAVE_LINK_, MAPA_CHAVE_SHAPE_): cor e transparencia se ajustam pela layer."
        };
        WC.DockPanel.SetDock(cab, WC.Dock.Top);
        raiz.Children.Add(cab);

        var rodape = new WC.StackPanel { Margin = new SW.Thickness(0, 8, 0, 0) };
        var botoes = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, HorizontalAlignment = SW.HorizontalAlignment.Right };
        var ok = new WC.Button { Content = "Usar no mapa", Padding = new SW.Thickness(14, 4, 14, 4), Margin = new SW.Thickness(0, 0, 6, 0), IsDefault = true, ToolTip = "Guarda a escolha e desenha o corredor na base do mapa-chave." };
        var cancelar = new WC.Button { Content = "Cancelar", Padding = new SW.Thickness(14, 4, 14, 4), IsCancel = true };
        var ajuda = new WC.Button { Content = "?", Width = 26, Margin = new SW.Thickness(0, 0, 12, 0), FontWeight = SW.FontWeights.Bold, ToolTip = "Ajuda" };
        ajuda.Click += (_, _) => SW.MessageBox.Show(w,
            "Escolha os codes do corredor que entram no mapa-chave: feature lines pelos codes de ponto, hachura em planta pelos codes de link e de shape. " +
            "A escolha vale para todos os corredores da base. Cada code vai para uma layer propria (MAPA_CHAVE_FL_, MAPA_CHAVE_LINK_, MAPA_CHAVE_SHAPE_): cor e transparencia se ajustam pela layer.",
            "Corredor no mapa-chave", SW.MessageBoxButton.OK, SW.MessageBoxImage.Information);
        botoes.Children.Add(ajuda);
        botoes.Children.Add(ok);
        botoes.Children.Add(cancelar);
        rodape.Children.Add(botoes);
        WC.DockPanel.SetDock(rodape, WC.Dock.Bottom);
        raiz.Children.Add(rodape);

        var grade = new WC.Grid();
        for (int i = 0; i < 3; i++)
            grade.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });

        bool primeiraVez = !cfg.CorEscolhido;
        List<WC.CheckBox> cPontos = Coluna(grade, 0, t, "Feature lines", "Linhas pelos codes de ponto (bordos, eixo, meio-fio...).", codes.Pontos, cfg.CorPontos);
        List<WC.CheckBox> cLinks = Coluna(grade, 1, t, "Links", "Hachura em planta da largura de cada link do code (pista, calcada...).", codes.Links, cfg.CorLinks);
        List<WC.CheckBox> cShapes = Coluna(grade, 2, t, "Shapes", "Hachura em planta da largura de cada shape do code.", codes.Shapes, cfg.CorShapes);
        raiz.Children.Add(grade);
        w.Content = raiz;

        if (primeiraVez && cLinks.Count + cShapes.Count + cPontos.Count > 0)
        {
            // Sugestao inicial: o contorno do topo, se existir.
            foreach (WC.CheckBox cb in cLinks)
                if (string.Equals(cb.Tag as string, "Top", StringComparison.OrdinalIgnoreCase))
                    cb.IsChecked = true;
        }

        bool confirmado = false;
        ok.Click += (_, _) =>
        {
            confirmado = true;
            w.DialogResult = true;
        };
        if (AcApp.ShowModalWindow(w) != true || !confirmado)
            return false;

        Guardar(cPontos, cfg.CorPontos);
        Guardar(cLinks, cfg.CorLinks);
        Guardar(cShapes, cfg.CorShapes);
        cfg.CorEscolhido = true;
        return true;
    }

    private static void Guardar(List<WC.CheckBox> caixas, HashSet<string> alvo)
    {
        // Codes que nao aparecem agora (corredor trocado) continuam guardados.
        foreach (WC.CheckBox cb in caixas)
        {
            if (cb.Tag is not string code)
                continue;
            if (cb.IsChecked == true)
                alvo.Add(code);
            else
                alvo.Remove(code);
        }
    }

    private static List<WC.CheckBox> Coluna(WC.Grid grade, int col, ToolTheme t, string titulo, string dica, List<string> codes, HashSet<string> marcados)
    {
        var painel = new WC.DockPanel { Margin = new SW.Thickness(col == 0 ? 0 : 6, 0, 0, 0), LastChildFill = true };
        var tit = new WC.TextBlock { Text = titulo, FontWeight = SW.FontWeights.SemiBold, Foreground = t.Text, Margin = new SW.Thickness(0, 0, 0, 4), ToolTip = dica };
        WC.DockPanel.SetDock(tit, WC.Dock.Top);
        painel.Children.Add(tit);

        var caixas = new List<WC.CheckBox>();
        var barra = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new SW.Thickness(0, 0, 0, 4) };
        var bTodos = new WC.Button { Content = "Todos", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(0, 0, 6, 0) };
        var bNenhum = new WC.Button { Content = "Nenhum", Padding = new SW.Thickness(8, 1, 8, 1) };
        bTodos.Click += (_, _) => caixas.ForEach(c => c.IsChecked = true);
        bNenhum.Click += (_, _) => caixas.ForEach(c => c.IsChecked = false);
        barra.Children.Add(bTodos);
        barra.Children.Add(bNenhum);
        WC.DockPanel.SetDock(barra, WC.Dock.Top);
        painel.Children.Add(barra);

        var lista = new WC.StackPanel();
        foreach (string code in codes)
        {
            var cb = new WC.CheckBox
            {
                Content = code,
                Tag = code,
                IsChecked = marcados.Contains(code),
                Foreground = t.Text,
                Margin = new SW.Thickness(0, 1, 0, 1)
            };
            caixas.Add(cb);
            lista.Children.Add(cb);
        }
        if (codes.Count == 0)
            lista.Children.Add(new WC.TextBlock { Text = "Nenhum code no corredor.", Foreground = t.Muted });
        painel.Children.Add(new WC.ScrollViewer { Content = lista, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto, Background = t.Pane, Padding = new SW.Thickness(6) });

        WC.Grid.SetColumn(painel, col);
        grade.Children.Add(painel);
        return caixas;
    }
}
