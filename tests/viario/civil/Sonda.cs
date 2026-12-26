using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Como o Civil trata a Surface da rede: cada jeito de lancar os pontos, as breaklines e os contornos, comparado com a
/// malha do plugin; troca das operacoes, Undo e Profiles com muitas PVIs. So mede: a escolha fica no plugin.
/// NAO faz parte do plugin (ver README desta pasta). Ordem, num desenho novo:
/// ZZSONDASURFACE, ZZSONDACRIAR, ZZSONDAMEXER, ZZSONDATROCAR, ZZSONDALER, U, ZZSONDALER, ZZV3DMONTAR, ZZSONDAPERFIL.
/// ZZSONDATEMPO mede sozinho, em qualquer desenho, o jeito mais rapido de lancar redes grandes.
/// ZZSONDAPASSOS, tambem sozinho, troca as operacoes passo a passo, do jeito antigo e do jeito do plugin.
/// </summary>
public sealed class SondaSurface
{
    private const string Nome = "SONDA", Pontos = "SONDA PONTOS", Contorno = "SONDA CONTORNO";
    private static readonly List<string> Linhas = new();

    private static readonly RoadSection Rua = new()
    {
        Id = "R", Name = "Rua", Tipo = "Local", Pista = 7.0, Faixas = 2, Sarjeta = 0.30, MeioFio = 0.15, Calcada = 2.5, Raio = 6.0
    };

    private static Document Doc => Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;

    private static string T(double v, string f = "0.000") => v.ToString(f, CultureInfo.InvariantCulture);

    private static void Diz(string linha)
    {
        Linhas.Add(linha);
        Doc.Editor.WriteMessage("\n" + linha);
    }

    private static void Parte(string nome, Action acao)
    {
        try
        {
            acao();
        }
        catch (System.Exception ex)
        {
            Diz($"EXCECAO em {nome}: {ex.GetType().Name}: {ex.Message} | {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
        }
    }

    private static void Gravar(string titulo)
    {
        string arquivo = Environment.GetEnvironmentVariable("ZZOUT") is { Length: > 0 } saida ? saida : Path.Combine(Path.GetTempPath(), "viario-3d.txt");
        File.AppendAllLines(arquivo, new[] { $"=== {titulo} | {DateTime.Now:HH:mm:ss} ===" }.Concat(Linhas).Append(""));
        Linhas.Clear();
    }

    // ------------------------------------------------------------------
    // Redes
    // ------------------------------------------------------------------

    private static double Z(V2 p) => 180.0 + (0.02 * p.X) + (0.03 * p.Y) + (1.5 * Math.Sin(p.X / 70.0));

    private static AxisInput Reta(string chave, double x0, double y0, double x1, double y1) =>
        new(chave, new GPath(new[] { Seg.Line(new V2(x0, y0), new V2(x1, y1)) }), Rua);

    private static SuperficieDaRede Montar(List<AxisInput> eixos)
    {
        ViarioResult rede = ViarioEngine.Compute(eixos, new EngineSettings());
        Dictionary<string, Greide> greides = eixos.ToDictionary(a => a.Key, a => Greide.DoTerreno(s => Z(a.Path.PointAt(s)), a.Path.Length, a.Path.Closed)!);
        return SuperficieDaRede.De(ViarioMalha.Montar(ViarioRelevo.Calcular(rede, greides, new RelevoOpcoes()))!);
    }

    private static List<AxisInput> Cruzamento() => new() { Reta("A", 0, 0, 200, 0), Reta("B", 90, -80, 110, 80) };

    private static List<AxisInput> Quadra() => new()
    {
        Reta("N", -20, 120, 180, 120), Reta("S", -20, 0, 180, 0), Reta("O", 0, -20, 0, 140), Reta("L", 160, -20, 160, 140)
    };

    private static List<AxisInput> Soltas()
    {
        List<AxisInput> e = Quadra();
        e.Add(Reta("I", 40, 60, 120, 60));
        e.Add(Reta("F", 300, 0, 300, 120));
        return e;
    }

    private static List<AxisInput> Grade(int n)
    {
        List<AxisInput> e = new();
        for (int i = 0; i < n; i++)
        {
            e.Add(Reta("H" + i, 0, i * 100, (n - 1) * 100, i * 100));
            e.Add(Reta("V" + i, i * 100, 0, i * 100, (n - 1) * 100));
        }

        return e;
    }

    // ------------------------------------------------------------------
    // Jeitos de lancar
    // ------------------------------------------------------------------

    private enum Dados { FacesBreaklines, FacesTodas, Breaklines }

    private enum Bordas { OuterHide, OuterHideNaoDestrutivo, RetanguloShowHide, OuterMaiorShowHide }

    private static void LancarPontos(CivilDb.TinSurface s, SuperficieDaRede r, Dados jeito, double sobe)
    {
        if (jeito == Dados.Breaklines)
        {
            foreach (List<int> linha in Correntes(r))
            {
                Point3dCollection pontos = new();
                foreach (int i in linha)
                    pontos.Add(new Point3d(r.Pontos[i].P.X, r.Pontos[i].P.Y, r.Pontos[i].Z + sobe));
                s.BreaklinesDefinition.AddStandardBreaklines(pontos, 1.0, 0.0, 0.0, 0.0);
            }

            return;
        }

        Point3dCollection todos = new();
        foreach ((V2 p, double z) in r.Pontos)
            todos.Add(new Point3d(p.X, p.Y, z + sobe));
        IEnumerable<(int A, int B)> arestas = jeito == Dados.FacesBreaklines
            ? r.Breaklines
            : r.Triangulos.SelectMany(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) }).Select(x => x.Item1 < x.Item2 ? x : (x.Item2, x.Item1)).Distinct();
        s.DrawingObjectsDefinition.AddFrom3DFaces(todos, arestas.Select(a => new KeyValuePair<int, int>(a.A, a.B)).ToList(), Pontos);
    }

    /// <summary>Breaklines soltas ligadas em linhas compridas.</summary>
    private static List<List<int>> Correntes(SuperficieDaRede r)
    {
        Dictionary<int, List<int>> vizinhos = new();
        void Liga(int a, int b)
        {
            if (!vizinhos.TryGetValue(a, out List<int>? l))
                vizinhos[a] = l = new List<int>();
            l.Add(b);
        }

        foreach ((int a, int b) in r.Breaklines)
        {
            Liga(a, b);
            Liga(b, a);
        }

        List<List<int>> correntes = new();
        foreach (int inicio in vizinhos.Keys.OrderByDescending(k => vizinhos[k].Count != 2).ToList())
        {
            while (vizinhos[inicio].Count > 0)
            {
                List<int> linha = new() { inicio };
                int atual = inicio;
                while (vizinhos[atual].Count > 0 && linha.Count < 500)
                {
                    int depois = vizinhos[atual][0];
                    vizinhos[atual].Remove(depois);
                    vizinhos[depois].Remove(atual);
                    linha.Add(depois);
                    atual = depois;
                }

                correntes.Add(linha);
            }
        }

        return correntes;
    }

    private static void LancarContornos(CivilDb.TinSurface s, SuperficieDaRede r, Bordas jeito)
    {
        CivilDb.SurfaceDefinitionBoundaries b = s.BoundariesDefinition;
        bool naoDestrutivo = jeito == Bordas.OuterHideNaoDestrutivo;
        int n = 0;
        void Lanca(IEnumerable<V2> pontos, SurfaceBoundaryType tipo)
        {
            Point2dCollection lista = new();
            foreach (V2 p in pontos)
                lista.Add(new Point2d(p.X, p.Y));
            lista.Add(lista[0]);
            b.AddBoundaries(lista, 1.0, tipo, naoDestrutivo).Name = $"{Contorno} {++n}";
        }

        if (jeito == Bordas.RetanguloShowHide)
        {
            Box2 caixa = Box2.Empty;
            foreach ((V2 p, _) in r.Pontos)
                caixa = caixa.Add(p);
            caixa = caixa.Inflate(10.0);
            Lanca(new[] { new V2(caixa.MinX, caixa.MinY), new V2(caixa.MaxX, caixa.MinY), new V2(caixa.MaxX, caixa.MaxY), new V2(caixa.MinX, caixa.MaxY) }, SurfaceBoundaryType.Hide);
        }

        for (int i = 0; i < r.Contornos.Count; i++)
        {
            ContornoDaRede c = r.Contornos[i];
            SurfaceBoundaryType tipo = c.Furo ? SurfaceBoundaryType.Hide
                : jeito == Bordas.RetanguloShowHide || (jeito == Bordas.OuterMaiorShowHide && i > 0) ? SurfaceBoundaryType.Show : SurfaceBoundaryType.Outer;
            Lanca(c.Pontos, tipo);
        }
    }

    private static double? Elevacao(CivilDb.TinSurface s, V2 p)
    {
        try
        {
            double z = s.FindElevationAtXY(p.X, p.Y);
            return double.IsFinite(z) ? z : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>A Surface contra a malha: centro dos triangulos, meio das breaklines e 3 cm para fora dos contornos.</summary>
    private static string Comparar(CivilDb.TinSurface s, SuperficieDaRede r, double sobe)
    {
        int n = 0, faltam = 0, fora = 0, sobram = 0, salto = Math.Max(1, r.Triangulos.Count / 4000);
        double maior = 0, nasLinhas = 0;
        for (int i = 0; i < r.Triangulos.Count; i += salto)
        {
            (int a, int b, int c) = r.Triangulos[i];
            V2 p = (r.Pontos[a].P + r.Pontos[b].P + r.Pontos[c].P) / 3.0;
            n++;
            if (Elevacao(s, p) is double z)
                maior = Math.Max(maior, Math.Abs(z - sobe - ((r.Pontos[a].Z + r.Pontos[b].Z + r.Pontos[c].Z) / 3.0)));
            else
                faltam++;
        }

        for (int i = 0; i < r.Breaklines.Count; i += salto)
        {
            (V2 p, double z) a = r.Pontos[r.Breaklines[i].A], b = r.Pontos[r.Breaklines[i].B];
            if (Elevacao(s, (a.p + b.p) / 2.0) is double z)
                nasLinhas = Math.Max(nasLinhas, Math.Abs(z - sobe - ((a.z + b.z) / 2.0)));
        }

        foreach (ContornoDaRede c in r.Contornos)
        {
            for (int i = 0; i < c.Pontos.Count; i++)
            {
                V2 a = c.Pontos[i], b = c.Pontos[(i + 1) % c.Pontos.Count];
                if (V2.Dist(a, b) < 0.2)
                    continue;
                fora++;
                if (Elevacao(s, ((a + b) / 2.0) - ((b - a).Unit().Left * 0.03)) is not null)
                    sobram++;
            }
        }

        string area = "?";
        try
        {
            area = T(s.GetTerrainProperties().SurfaceArea2D, "0.00");
        }
        catch (System.Exception ex)
        {
            area = ex.Message;
        }

        return $"pontos {s.GetGeneralProperties().NumberOfPoints}/{r.Pontos.Count}, triangulos {s.GetTinProperties().NumberOfTriangles}/{r.Triangulos.Count}, area {area}/{T(r.Area, "0.00")}, " +
               $"faltam {faltam}/{n}, sobram {sobram}/{fora}, maior dz {T(maior, "0.0000")}, nas breaklines {T(nasLinhas, "0.0000")}";
    }

    // ------------------------------------------------------------------
    // Comandos
    // ------------------------------------------------------------------

    [CommandMethod("ZZSONDASURFACE")]
    public void Jeitos()
    {
        AcadDb.Database db = Doc.Database;
        Parte("estilos", () =>
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            Diz("Surface styles: " + string.Join(", ", CivilDocument.GetCivilDocument(db).Styles.SurfaceStyles.Cast<AcadDb.ObjectId>()
                .Select(id => ((CivilDb.Styles.StyleBase)tr.GetObject(id, AcadDb.OpenMode.ForRead)).Name)));
        });

        (string Rede, List<AxisInput> Eixos, (Dados, Bordas)[] Casos)[] rodadas =
        {
            ("cruzamento", Cruzamento(), new[]
            {
                (Dados.FacesBreaklines, Bordas.OuterHide), (Dados.FacesTodas, Bordas.OuterHide), (Dados.Breaklines, Bordas.OuterHide), (Dados.FacesBreaklines, Bordas.OuterHideNaoDestrutivo)
            }),
            ("quadra", Quadra(), new[] { (Dados.FacesBreaklines, Bordas.OuterHide), (Dados.FacesTodas, Bordas.OuterHide), (Dados.FacesBreaklines, Bordas.RetanguloShowHide) }),
            ("quadra, rua dentro e rua fora", Soltas(), new[]
            {
                (Dados.FacesBreaklines, Bordas.OuterHide), (Dados.FacesBreaklines, Bordas.OuterMaiorShowHide), (Dados.FacesBreaklines, Bordas.RetanguloShowHide)
            }),
            ("grade 5x5", Grade(5), new[] { (Dados.FacesBreaklines, Bordas.OuterHide), (Dados.FacesTodas, Bordas.OuterHide), (Dados.FacesBreaklines, Bordas.RetanguloShowHide) }),
            ("grade 11x11", Grade(11), new[] { (Dados.FacesBreaklines, Bordas.OuterHide) })
        };
        foreach ((string rede, List<AxisInput> eixos, (Dados, Bordas)[] casos) in rodadas)
        {
            SuperficieDaRede r = Montar(eixos);
            Diz($"--- {rede}: {r.Pontos.Count} pontos, {r.Triangulos.Count} triangulos, {r.Breaklines.Count} breaklines, {r.Contornos.Count} contornos");
            foreach ((Dados dados, Bordas bordas) in casos)
            {
                Parte($"{dados} + {bordas}", () =>
                {
                    using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(db, $"{rede} {dados} {bordas}"), AcadDb.OpenMode.ForWrite);
                    Stopwatch relogio = Stopwatch.StartNew();
                    LancarPontos(s, r, dados, 0);
                    long pontos = relogio.ElapsedMilliseconds;
                    LancarContornos(s, r, bordas);
                    long contornos = relogio.ElapsedMilliseconds - pontos;
                    bool atrasada = s.IsOutOfDate;
                    s.Rebuild();
                    long refazer = relogio.ElapsedMilliseconds - contornos - pontos;
                    Diz($"{dados} + {bordas}: {Comparar(s, r, 0)} | pontos {pontos} ms, contornos {contornos} ms, Rebuild {refazer} ms (AutoRebuild {s.AutoRebuild}, atrasada antes {atrasada}, {s.Operations.Count} operacoes)");
                    tr.Abort();
                });
            }
        }

        Gravar("SONDA SURFACE");
    }

    /// <summary>Contornos em varias ordens, na rede de n x n ruas: um por um, antes dos pontos e juntos numa operacao so.</summary>
    [CommandMethod("ZZSONDATEMPO")]
    public void Tempo()
    {
        AcadDb.Database db = Doc.Database;
        foreach (int n in new[] { 11, 17 })
        {
            SuperficieDaRede r = Montar(Grade(n));
            Diz($"--- grade {n}x{n}: {r.Pontos.Count} pontos, {r.Triangulos.Count} triangulos, {r.Breaklines.Count} breaklines, {r.Contornos.Count} contornos");
            foreach ((string caso, Dados dados, bool antes, bool juntos) in new[]
                     {
                         ("um por um", Dados.FacesBreaklines, false, false), ("contornos antes dos pontos", Dados.FacesBreaklines, true, false),
                         ("quadras juntas", Dados.FacesBreaklines, false, true), ("quadras juntas antes dos pontos", Dados.FacesBreaklines, true, true),
                         ("quadras juntas antes, todas as arestas", Dados.FacesTodas, true, true)
                     })
            {
                Parte(caso, () =>
                {
                    using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(db, $"{n} {caso}"), AcadDb.OpenMode.ForWrite);
                    foreach (string vez in new[] { "criar", "trocar" })
                    {
                        Stopwatch relogio = Stopwatch.StartNew();
                        for (int i = s.Operations.Count - 1; i >= 0; i--)
                            s.Operations.RemoveAt(i);
                        long tirar = relogio.ElapsedMilliseconds;
                        if (!antes)
                            LancarPontos(s, r, dados, 0);
                        long pontos = relogio.ElapsedMilliseconds;
                        if (juntos)
                            Juntos(tr, db, s, r);
                        else
                            LancarContornos(s, r, Bordas.OuterMaiorShowHide);
                        long contornos = relogio.ElapsedMilliseconds;
                        if (antes)
                        {
                            LancarPontos(s, r, dados, 0);
                            s.Operations[s.Operations.Count - 1].MoveToTop();
                        }

                        long tudo = relogio.ElapsedMilliseconds;
                        s.Rebuild();
                        long fim = relogio.ElapsedMilliseconds;
                        Diz($"{caso}, {vez}: {fim} ms (tirar {tirar}, pontos {pontos - tirar + tudo - contornos}, contornos {contornos - pontos}, Rebuild {fim - tudo}) | {Comparar(s, r, 0)} | {s.Operations.Count} operacoes");
                    }

                    tr.Abort();
                });
            }
        }

        // Tamanho no arquivo: so as breaklines ou todas as arestas.
        foreach (Dados dados in new[] { Dados.FacesBreaklines, Dados.FacesTodas })
        {
            Parte("arquivo", () =>
            {
                SuperficieDaRede r = Montar(Grade(11));
                using AcadDb.Database novo = new(true, true);
                using (AcadDb.Transaction tr = novo.TransactionManager.StartTransaction())
                {
                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(novo, "ARQUIVO"), AcadDb.OpenMode.ForWrite);
                    LancarPontos(s, r, dados, 0);
                    LancarContornos(s, r, Bordas.OuterMaiorShowHide);
                    s.Rebuild();
                    tr.Commit();
                }

                string arquivo = Path.Combine(Path.GetTempPath(), $"viario-sonda-{dados}.dwg");
                novo.SaveAs(arquivo, AcadDb.DwgVersion.Current);
                Diz($"arquivo com {dados}: {new FileInfo(arquivo).Length / 1024} KB");
                File.Delete(arquivo);
            });
        }

        Gravar("SONDA TEMPO");
    }

    /// <summary>O contorno de fora e as ruas soltas um por um; as quadras numa operacao so, por polylines que saem do desenho em seguida.</summary>
    private static void Juntos(AcadDb.Transaction tr, AcadDb.Database db, CivilDb.TinSurface s, SuperficieDaRede r)
    {
        AcadDb.BlockTableRecord espaco = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        AcadDb.ObjectIdCollection quadras = new();
        List<AcadDb.Polyline> linhas = new();
        int n = 0;
        foreach (ContornoDaRede c in r.Contornos)
        {
            if (c.Furo)
            {
                AcadDb.Polyline p = new(c.Pontos.Count) { Closed = true };
                for (int i = 0; i < c.Pontos.Count; i++)
                    p.AddVertexAt(i, new Point2d(c.Pontos[i].X, c.Pontos[i].Y), 0, 0, 0);
                quadras.Add(espaco.AppendEntity(p));
                tr.AddNewlyCreatedDBObject(p, true);
                linhas.Add(p);
                continue;
            }

            Point2dCollection lista = new();
            foreach (V2 p in c.Pontos.Append(c.Pontos[0]))
                lista.Add(new Point2d(p.X, p.Y));
            s.BoundariesDefinition.AddBoundaries(lista, 1.0, n == 0 ? SurfaceBoundaryType.Outer : SurfaceBoundaryType.Show, false).Name = $"{Contorno} {++n}";
        }

        if (quadras.Count > 0)
            s.BoundariesDefinition.AddBoundaries(quadras, 1.0, SurfaceBoundaryType.Hide, false).Name = Contorno + " QUADRAS";
        foreach (AcadDb.Polyline p in linhas)
            p.Erase();
    }

    private static CivilDb.TinSurface? Achar(AcadDb.Transaction tr, AcadDb.OpenMode modo) =>
        CivilDocument.GetCivilDocument(Doc.Database).GetSurfaceIds().Cast<AcadDb.ObjectId>().Select(id => tr.GetObject(id, modo)).OfType<CivilDb.TinSurface>().FirstOrDefault(s => s.Name == Nome);

    private static void Operacoes(CivilDb.TinSurface s)
    {
        for (int i = 0; i < s.Operations.Count; i++)
        {
            CivilDb.SurfaceOperation o = s.Operations[i];
            string nome = o is CivilDb.SurfaceOperationAddDrawingObject d ? d.Description : o is CivilDb.SurfaceOperationAddBoundary b ? $"{b.Name} ({b.BoundaryType}, {b.Count})" : "";
            Diz($"  operacao {i}: {o.GetType().Name} {nome}");
        }
    }

    /// <summary>Cria a Surface da quadra com layer, estilo e XData, como o plugin faria.</summary>
    [CommandMethod("ZZSONDACRIAR")]
    public void Criar()
    {
        AcadDb.Database db = Doc.Database;
        Parte("criar", () =>
        {
            SuperficieDaRede r = Montar(Quadra());
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            ViarioStore.EnsureRegApp(tr, db);
            ViarioStore.EnsureLayer(tr, db, "SONDA-LAYER", 3);
            CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(db, Nome), AcadDb.OpenMode.ForWrite);
            Parte("layer", () => s.Layer = "SONDA-LAYER");
            Parte("descricao", () => s.Description = "Surface da sonda");
            Parte("XData", () => ViarioStore.SetTag(s, "CIVIL", "SUPERFICIE", "SONDA"));
            LancarPontos(s, r, Dados.FacesBreaklines, 0);
            LancarContornos(s, r, Bordas.OuterMaiorShowHide);
            s.Rebuild();
            Diz($"criada: {Comparar(s, r, 0)}; layer {s.Layer}; XData {string.Join("|", ViarioStore.ReadValues(s) ?? new List<string>())}; AutoRebuild {s.AutoRebuild}");
            Operacoes(s);
            tr.Commit();
        });
        Gravar("SONDA CRIAR");
    }

    // ------------------------------------------------------------------
    // Troca passo a passo
    // ------------------------------------------------------------------

    /// <summary>O retangulo em volta da rede sobre o qual os contornos entravam ate a 2.229.2.</summary>
    private static Point3dCollection EmVolta(SuperficieDaRede r)
    {
        Box2 caixa = Box2.Empty;
        foreach ((V2 p, _) in r.Pontos)
            caixa = caixa.Add(p);
        caixa = caixa.Inflate(1.0);
        double z = r.Pontos[0].Z;
        return new Point3dCollection
        {
            new Point3d(caixa.MinX, caixa.MinY, z), new Point3d(caixa.MaxX, caixa.MinY, z), new Point3d(caixa.MaxX, caixa.MaxY, z), new Point3d(caixa.MinX, caixa.MaxY, z)
        };
    }

    /// <summary>Um triangulo pequeno dentro de cada contorno, como o plugin lanca.</summary>
    private static Guid Apoio(CivilDb.TinSurface s, List<(V2 P, double Z)[]> sementes)
    {
        Point3dCollection pontos = new();
        List<KeyValuePair<int, int>> lados = new();
        foreach ((V2 P, double Z)[] semente in sementes)
        {
            int i = pontos.Count;
            foreach ((V2 p, double z) in semente)
                pontos.Add(new Point3d(p.X, p.Y, z));
            lados.Add(new KeyValuePair<int, int>(i, i + 1));
            lados.Add(new KeyValuePair<int, int>(i + 1, i + 2));
            lados.Add(new KeyValuePair<int, int>(i + 2, i));
        }

        return s.DrawingObjectsDefinition.AddFrom3DFaces(pontos, lados, "SONDA APOIO").Guid;
    }

    /// <summary>
    /// A troca das operacoes passo a passo, do jeito antigo (os contornos sobre um retangulo em volta da rede) e do
    /// jeito do plugin (um triangulo pequeno dentro de cada contorno, e os pontos para a frente antes de ele sair):
    /// tempo de cada passo, se a Surface ficou atrasada e quantos triangulos ela tem depois dele.
    /// Com marcar (ZZSONDAEVENTOS, so com tela), cada passo vira uma linha no Event Viewer do Civil: as linhas que o
    /// Civil puser entre elas dizem em qual passo ele registra "No triangles are enclosed by boundary". Ai roda uma
    /// rede so (com contorno de fora, quadra, rua solta dentro dela e rua solta fora) e um jeito so, para as linhas
    /// caberem numa foto do Panorama, e acaba com um aviso, para o Panorama abrir mesmo que o Civil nao registre nada.
    /// </summary>
    internal static void PassoAPasso(bool marcar, bool soAntigo = false)
    {
        AcadDb.Database db = Doc.Database;
        (string, List<AxisInput>)[] redes = marcar
            ? new[] { ("quadra, rua dentro e rua fora", Soltas()) }
            : new[] { ("cruzamento", Cruzamento()), ("quadra, rua dentro e rua fora", Soltas()), ("grade 5x5", Grade(5)), ("grade 11x11", Grade(11)) };
        foreach ((string rede, List<AxisInput> eixos) in redes)
        {
            SuperficieDaRede r = Montar(eixos);
            List<(V2 P, double Z)[]>? sementes = r.Sementes();
            Diz($"--- {rede}: {r.Pontos.Count} pontos, {r.Triangulos.Count} triangulos, {r.Breaklines.Count} breaklines, {r.Contornos.Count} contornos" +
                (sementes is null ? "; em algum contorno nao coube o triangulo de apoio" : ""));
            foreach (bool novo in new[] { false, true })
            {
                if ((novo && sementes is null) || (marcar && novo == soAntigo))
                    continue;
                string jeito = novo ? "novo" : "antigo";
                Parte($"{rede}, {jeito}", () =>
                {
                    using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(db, $"PASSOS {rede} {jeito}"), AcadDb.OpenMode.ForWrite);
                    foreach (string vez in new[] { "criar", "trocar" })
                    {
                        long total = 0;
                        void Passo(string nome, Action acao)
                        {
                            string titulo = $"{jeito}, {vez}: {nome}";
                            if (marcar)
                                CivilDb.Event.Log(CivilDb.Event.Type.Information, "SONDA", titulo);
                            Stopwatch relogio = Stopwatch.StartNew();
                            acao();
                            long ms = relogio.ElapsedMilliseconds;
                            total += ms;
                            string estado;
                            try
                            {
                                estado = $"atrasada {s.IsOutOfDate}, {s.GetTinProperties().NumberOfTriangles} triangulos, {s.Operations.Count} operacoes";
                            }
                            catch (System.Exception ex)
                            {
                                estado = ex.Message;
                            }

                            Diz($"  {titulo}: {ms} ms | {estado}");
                        }

                        // Com as marcas, um passo por contorno: o de fora e o de cada quadra podem responder diferente.
                        void Contornos()
                        {
                            for (int i = 0; i < r.Contornos.Count; i++)
                            {
                                ContornoDaRede c = r.Contornos[i];
                                SurfaceBoundaryType tipo = c.Furo ? SurfaceBoundaryType.Hide : i == 0 ? SurfaceBoundaryType.Outer : SurfaceBoundaryType.Show;
                                Point2dCollection lista = new();
                                foreach (V2 p in c.Pontos.Append(c.Pontos[0]))
                                    lista.Add(new Point2d(p.X, p.Y));
                                string nome = $"{Contorno} {i + 1}";
                                void Um() => s.BoundariesDefinition.AddBoundaries(lista, 1.0, tipo, false).Name = nome;
                                if (marcar)
                                    Passo($"contorno {i + 1} ({tipo})", Um);
                                else
                                    Um();
                            }
                        }

                        if (s.Operations.Count > 0)
                        {
                            Passo("tira as operacoes, da ultima para a primeira", () =>
                            {
                                for (int i = s.Operations.Count - 1; i >= 0; i--)
                                    s.Operations.RemoveAt(i);
                            });
                            Passo("Rebuild sem nada", s.Rebuild);
                        }

                        Guid provisoria = Guid.Empty;
                        Passo(novo ? "apoio (um triangulo dentro de cada contorno)" : "retangulo em volta", () => provisoria = novo ? Apoio(s, sementes!) : s.AddVertices(EmVolta(r)).Guid);
                        if (marcar)
                            Contornos();
                        else
                            Passo("contornos", Contornos);
                        Passo("pontos", () => LancarPontos(s, r, Dados.FacesBreaklines, 0));
                        if (novo)
                        {
                            Passo("pontos para a frente", () => s.Operations[s.Operations.Count - 1].MoveToTop());
                            Passo("tira o apoio", () => s.Operations.Remove(provisoria));
                        }
                        else
                        {
                            Passo("tira o retangulo", () => s.Operations.Remove(provisoria));
                            Passo("pontos para a frente", () => s.Operations[s.Operations.Count - 1].MoveToTop());
                        }

                        Passo("Rebuild", s.Rebuild);
                        Diz($"  {jeito}, {vez}: {total} ms ao todo | {Comparar(s, r, 0)}");
                    }

                    tr.Abort();
                });
            }
        }

        if (marcar)
            CivilDb.Event.Log(CivilDb.Event.Type.Warning, "SONDA", "fim da sonda (aviso de proposito, para o Panorama abrir)");
        Gravar(marcar ? "SONDA EVENTOS" : "SONDA PASSOS");
    }

    [CommandMethod("ZZSONDAPASSOS")]
    public void Passos() => PassoAPasso(false);

    /// <summary>Edicao que o usuario poderia fazer por cima: sobe 0,25.</summary>
    [CommandMethod("ZZSONDAMEXER")]
    public void Mexer()
    {
        Parte("mexer", () =>
        {
            using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartTransaction();
            Achar(tr, AcadDb.OpenMode.ForWrite)!.RaiseSurface(0.25);
            tr.Commit();
        });
        Gravar("SONDA MEXER");
    }

    /// <summary>Troca so as operacoes nossas (rede 1 m mais alta) e poe antes da edicao do usuario.</summary>
    [CommandMethod("ZZSONDATROCAR")]
    public void Trocar()
    {
        Parte("trocar", () =>
        {
            SuperficieDaRede r = Montar(Quadra());
            using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartTransaction();
            CivilDb.TinSurface s = Achar(tr, AcadDb.OpenMode.ForWrite)!;
            Diz($"antes: {Comparar(s, r, 0.25)}");
            Stopwatch relogio = Stopwatch.StartNew();
            for (int i = s.Operations.Count - 1; i >= 0; i--)
            {
                if ((s.Operations[i] is CivilDb.SurfaceOperationAddDrawingObject d && d.Description == Pontos) ||
                    (s.Operations[i] is CivilDb.SurfaceOperationAddBoundary b && b.Name.StartsWith(Contorno, StringComparison.Ordinal)))
                {
                    s.Operations.RemoveAt(i);
                }
            }

            Diz($"tirar as nossas: {relogio.ElapsedMilliseconds} ms, ficaram {s.Operations.Count}");
            int doUsuario = s.Operations.Count;
            LancarPontos(s, r, Dados.FacesBreaklines, 1.0);
            LancarContornos(s, r, Bordas.OuterMaiorShowHide);
            Operacoes(s);

            // As novas entram no fim: a ultima vai para o topo, uma por vez, e a ordem entre elas se mantem.
            for (int k = s.Operations.Count - doUsuario; k > 0; k--)
                s.Operations[s.Operations.Count - 1].MoveToTop();
            Diz("depois do MoveToTop:");
            Operacoes(s);
            relogio.Restart();
            s.Rebuild();
            Diz($"trocada: {Comparar(s, r, 1.25)} | Rebuild {relogio.ElapsedMilliseconds} ms");
            tr.Commit();
        });
        Gravar("SONDA TROCAR");
    }

    [CommandMethod("ZZSONDALER")]
    public void Ler()
    {
        Parte("ler", () =>
        {
            SuperficieDaRede r = Montar(Quadra());
            using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartOpenCloseTransaction();
            CivilDb.TinSurface? s = Achar(tr, AcadDb.OpenMode.ForRead);
            Diz(s is null ? "sem a Surface" : $"no terreno + 0,25: {Comparar(s, r, 0.25)} | atrasada {s.IsOutOfDate}");
            if (s is not null)
                Diz($"no terreno + 1,25: {Comparar(s, r, 1.25)}");
        });
        Gravar("SONDA LER");
    }

    // ------------------------------------------------------------------
    // Profiles
    // ------------------------------------------------------------------

    private static AcadDb.ObjectId Primeiro(System.Collections.IEnumerable estilos) => estilos.Cast<AcadDb.ObjectId>().DefaultIfEmpty(AcadDb.ObjectId.Null).First();

    /// <summary>Profiles por codigo nos curb returns e nos eixos gerados pelo C3DVIARIOCIVIL (rede do ZZV3DMONTAR).</summary>
    [CommandMethod("ZZSONDAPERFIL")]
    public void Perfis()
    {
        AcadDb.Database db = Doc.Database;
        Parte("gerar", () =>
        {
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                ViarioStore.CivilProfiles p = ViarioStore.LoadCivilProfiles(db);
                p.Enabled = true;
                ViarioStore.SaveCivilProfiles(tr, db, p);
                tr.Commit();
            }

            Diz(ViarioCivil.Sync(Doc, create: true).ToString());
        });
        CivilDocument civil = CivilDocument.GetCivilDocument(db);
        Parte("perfis", () =>
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            AcadDb.ObjectId estilo = Primeiro(civil.Styles.ProfileStyles), rotulos = Primeiro(civil.Styles.LabelSetStyles.ProfileLabelSetStyles);
            foreach (AcadDb.ObjectId id in civil.GetAlignmentIds())
            {
                CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                List<string> v = ViarioStore.ReadValues(al) ?? new List<string>();
                if (v.Count < 9)
                    continue;
                Diz($"{al.Name} [{v[1]} {v[8]}] tipo {al.AlignmentType}, estacas {T(al.StartingStation)} a {T(al.EndingStation)}, comprimento {T(al.Length)}, profiles: " +
                    string.Join(", ", al.GetProfileIds().Cast<AcadDb.ObjectId>().Select(x => (CivilDb.Profile)tr.GetObject(x, AcadDb.OpenMode.ForRead)).Select(p => $"{p.Name} ({p.ProfileType})")));
                if (v[1] is not (ViarioCivil.KindCurb or ViarioCivil.KindAxis))
                    continue;
                Parte("perfil em " + al.Name, () =>
                {
                    double s0 = al.StartingStation, l = al.EndingStation - s0;
                    double Curva(double s) => 180.0 + (0.05 * (s - s0)) + (0.4 * Math.Sin((s - s0) / l * 9.0));
                    int n = v[1] == ViarioCivil.KindCurb ? 14 : 200;
                    Stopwatch relogio = Stopwatch.StartNew();
                    AcadDb.ObjectId pid = CivilDb.Profile.CreateByLayout("SONDA", id, db.Clayer, estilo, rotulos);
                    CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(pid, AcadDb.OpenMode.ForWrite);
                    p.PVIs.AddPVI(s0, Curva(s0));
                    p.PVIs.AddPVI(s0 + l, Curva(s0 + l));
                    for (int i = 1; i < n; i++)
                        p.PVIs.AddPVI(s0 + (l * i / n), Curva(s0 + (l * i / n)));
                    long criar = relogio.ElapsedMilliseconds;
                    double Maior(double sobe) => Enumerable.Range(0, n).Max(i => Math.Abs(p.ElevationAt(s0 + (l * i / n)) - Curva(s0 + (l * i / n)) - sobe));
                    string depois = T(Maior(0), "0.0000");

                    // Atualizar no lugar: tira as do meio, acerta as pontas e lanca de novo.
                    relogio.Restart();
                    while (p.PVIs.Count > 2)
                        p.PVIs.RemoveAt(p.PVIs.Count - 2);
                    long tirar = relogio.ElapsedMilliseconds;
                    p.PVIs[0].Elevation += 1.0;
                    p.PVIs[1].Elevation += 1.0;
                    for (int i = 1; i < n; i++)
                        p.PVIs.AddPVI(s0 + (l * i / n), Curva(s0 + (l * i / n)) + 1.0);
                    long refazer = relogio.ElapsedMilliseconds;
                    Diz($"  {p.PVIs.Count} PVIs, criar {criar} ms, maior diferenca {depois}; no lugar: tirar {tirar} ms, tudo {refazer} ms, maior diferenca {T(Maior(1.0), "0.0000")}, estacas {T(p.StartingStation)} a {T(p.EndingStation)}");

                    // Mudar a estaca da ultima PVI (eixo que encurtou ou esticou).
                    Parte("  mover a ultima PVI", () =>
                    {
                        CivilDb.ProfilePVI ultima = p.PVIs[p.PVIs.Count - 1];
                        double antes = ultima.RawStation;
                        ultima.RawStation = antes - 0.2;
                        Diz($"  ultima PVI de {T(antes)} para {T(p.PVIs[p.PVIs.Count - 1].RawStation)}, fim do profile {T(p.EndingStation)}");
                    });
                });
            }

            // Bordo do pavimento preso ao profile de muitas PVIs.
            foreach (AcadDb.ObjectId id in civil.GetAlignmentIds())
            {
                CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                List<string> v = ViarioStore.ReadValues(al) ?? new List<string>();
                if (v.Count < 9 || v[1] != ViarioCivil.KindPav)
                    continue;
                Parte("offset em " + al.Name, () =>
                {
                    CivilDb.Alignment eixo = civil.GetAlignmentIds().Cast<AcadDb.ObjectId>().Select(x => (CivilDb.Alignment)tr.GetObject(x, AcadDb.OpenMode.ForRead))
                        .First(x => ViarioStore.ReadValues(x) is { Count: >= 3 } e && e[1] == ViarioCivil.KindAxis && e[2] == v[2]);
                    CivilDb.Profile pai = eixo.GetProfileIds().Cast<AcadDb.ObjectId>().Select(x => (CivilDb.Profile)tr.GetObject(x, AcadDb.OpenMode.ForWrite)).First(p => p.Name == "SONDA");
                    Stopwatch relogio = Stopwatch.StartNew();
                    AcadDb.ObjectId pid = pai.CreateOffsetProfileBySlope("SONDA PAV", id, estilo, -0.03);
                    CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(pid, AcadDb.OpenMode.ForRead);
                    double meio = (al.StartingStation + al.EndingStation) / 2.0, x = 0, y = 0, s = 0, d = 0;
                    al.PointLocation(meio, 0.0, ref x, ref y);
                    eixo.StationOffset(x, y, ref s, ref d);
                    double antes = p.ElevationAt(meio), quer = pai.ElevationAt(s) - (0.03 * Math.Abs(d));
                    foreach (CivilDb.ProfilePVI pvi in pai.PVIs)
                        pvi.Elevation += 0.5;
                    Diz($"  {al.Name}: offset profile em {relogio.ElapsedMilliseconds} ms, no meio {T(antes)}, esperado {T(quer)}; pai sobe 0,5: {T(p.ElevationAt(meio))}");
                });
                break;
            }

            tr.Abort();
        });
        Gravar("SONDA PERFIL");
    }
}
