using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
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
    // Desenho dentro do bloco da base
    // ------------------------------------------------------------------

    /// <summary>
    /// Desenha no bloco da base o que foi escolhido do corredor. Retorna false se nada foi escolhido
    /// (quem chama usa o jeito antigo, explodindo o corredor).
    /// </summary>
    public static bool Desenhar(Transaction tr, Database db, BlockTableRecord btr, CivilDb.Corridor c, KeyMapConfig cfg)
    {
        if (!cfg.CorEscolhido)
            return false;
        int hachuras = 0, linhas = 0;
        try
        {
            if (cfg.CorLinks.Count > 0 || cfg.CorShapes.Count > 0)
                hachuras = Hachuras(tr, db, btr, c, cfg);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"Mapa-chave: falha nas hachuras do corredor {c.Name}", ex);
        }
        try
        {
            if (cfg.CorPontos.Count > 0)
                linhas = FeatureLines(tr, db, btr, c, cfg);
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Mod, $"Mapa-chave: falha nas feature lines do corredor {c.Name}", ex);
        }
        PluginLog.Info(Mod, $"Mapa-chave: corredor {c.Name}: {linhas} feature line(s), {hachuras} hachura(s)");
        return true;
    }

    private static int FeatureLines(Transaction tr, Database db, BlockTableRecord btr, CivilDb.Corridor c, KeyMapConfig cfg)
    {
        int n = 0;
        foreach (CivilDb.Baseline b in c.Baselines)
        {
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
                        var pts = new List<Point2d>();
                        foreach (CivilDb.FeatureLinePoint fp in fl.FeatureLinePoints)
                        {
                            var q = new Point2d(fp.XYZ.X, fp.XYZ.Y);
                            if (pts.Count == 0 || pts[^1].GetDistanceTo(q) > 1e-4)
                                pts.Add(q);
                        }
                        if (pts.Count < 2)
                            continue;
                        var pl = new Polyline();
                        for (int i = 0; i < pts.Count; i++)
                            pl.AddVertexAt(i, pts[i], 0, 0, 0);
                        pl.Layer = Layer(tr, db, PrefixoFL, code, CoresFL, 0);
                        pl.ColorIndex = 256;
                        if (cfg.EspBase >= 0)
                            pl.LineWeight = LineWeight.ByBlock;
                        btr.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                        LayoutKeyMap.Sanear(tr, db, pl);
                        n++;
                    }
                }
            }
        }
        return n;
    }

    /// <summary>Faixa de um link/shape numa secao: pontos em planta na menor e na maior distancia ao eixo.</summary>
    private sealed class Faixa
    {
        public readonly List<Point2d> Esq = new();
        public readonly List<Point2d> Dir = new();
        public int UltimaSecao = -1;
    }

    private static int Hachuras(Transaction tr, Database db, BlockTableRecord btr, CivilDb.Corridor c, KeyMapConfig cfg)
    {
        int n = 0;
        int secao = 0;
        foreach (CivilDb.Baseline b in c.Baselines)
        {
            int reg = 0;
            foreach (CivilDb.BaselineRegion region in b.BaselineRegions)
            {
                reg++;
                // chave: tipo|code|subassembly|ordem do elemento com esse code na subassembly
                var abertas = new Dictionary<string, Faixa>();
                var prontas = new List<(string Tipo, string Code, Faixa F)>();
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
                                var soe = new List<Point3d>();
                                foreach (CivilDb.CalculatedPoint cp in link.CalculatedPoints)
                                    soe.Add(cp.StationOffsetElevationToBaseline);
                                foreach (string code in CodesEscolhidos(link.CorridorCodes, cfg.CorLinks))
                                    Somar(b, abertas, prontas, "L", code, sa, ordem, soe, secao);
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
                                    Somar(b, abertas, prontas, "S", code, sa, ordem, soe, secao);
                            }
                        }
                    }
                }
                foreach (KeyValuePair<string, Faixa> kv in abertas)
                {
                    string[] partes = kv.Key.Split('|');
                    prontas.Add((partes[0], partes[1], kv.Value));
                }
                foreach ((string tipo, string code, Faixa f) in prontas)
                    if (Hachurar(tr, db, btr, tipo, code, f))
                        n++;
            }
        }
        return n;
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

    private static void Somar(CivilDb.Baseline b, Dictionary<string, Faixa> abertas, List<(string, string, Faixa)> prontas,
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

        if (abertas.TryGetValue(chave, out Faixa? f) && f.UltimaSecao != secao - 1)
        {
            // Sumiu em alguma secao no meio: fecha a faixa e comeca outra.
            prontas.Add((tipo, code, f));
            abertas.Remove(chave);
            f = null;
        }
        if (f is null)
            abertas[chave] = f = new Faixa();
        f.Esq.Add(pa);
        f.Dir.Add(pz);
        f.UltimaSecao = secao;
    }

    private static bool Hachurar(Transaction tr, Database db, BlockTableRecord btr, string tipo, string code, Faixa f)
    {
        if (f.Esq.Count < 2)
            return false;
        var loop = new Point2dCollection();
        foreach (Point2d p in f.Esq)
            Adicionar(loop, p);
        for (int i = f.Dir.Count - 1; i >= 0; i--)
            Adicionar(loop, f.Dir[i]);
        if (loop.Count > 2 && loop[0].GetDistanceTo(loop[loop.Count - 1]) < 1e-4)
            loop.RemoveAt(loop.Count - 1);
        if (loop.Count < 3 || Math.Abs(Area(loop)) < 1e-3)
            return false;
        loop.Add(loop[0]);

        var bulges = new DoubleCollection();
        for (int i = 0; i < loop.Count; i++)
            bulges.Add(0);

        var h = new Hatch();
        h.SetDatabaseDefaults(db);
        h.Layer = tipo == "L" ? Layer(tr, db, PrefixoLink, code, CoresHachura, 50) : Layer(tr, db, PrefixoShape, code, CoresHachura, 50);
        h.ColorIndex = 256;
        btr.AppendEntity(h);
        tr.AddNewlyCreatedDBObject(h, true);
        LayoutKeyMap.Sanear(tr, db, h);
        try
        {
            h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            h.Associative = false;
            h.AppendLoop(HatchLoopTypes.Polyline, loop, bulges);
            h.EvaluateHatch(true);
            return true;
        }
        catch (Autodesk.AutoCAD.Runtime.Exception ex)
        {
            PluginLog.Aviso(Mod, $"Mapa-chave: hachura do code {code} nao fechou ({ex.Message})");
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

        ToolTheme t = ToolTheme.Current;
        var w = new SW.Window
        {
            Title = "Corredor no mapa-chave",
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
        List<WC.CheckBox> cLinks = Coluna(grade, 1, t, "Hachura por link", "Hachura em planta da largura de cada link do code (pista, calcada...).", codes.Links, cfg.CorLinks);
        List<WC.CheckBox> cShapes = Coluna(grade, 2, t, "Hachura por shape", "Hachura em planta da largura de cada shape do code.", codes.Shapes, cfg.CorShapes);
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
