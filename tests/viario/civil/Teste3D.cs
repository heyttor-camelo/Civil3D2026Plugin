using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste sem tela das elevacoes da rede dentro do Civil, com Surface, alinhamento e Profile criados por codigo.
/// NAO faz parte do plugin: compile junto com os fontes dele numa copia (ver README desta pasta).
/// Ordem, num desenho novo: ZZV3DMONTAR, ZZV3DCONFERIR, ZZV3DSUBIR, U, ZZV3DVOLTOU, ZZV3DTEMPO, ZZV3DGRAVAR, ZZV3DCOPIAR.
/// Relatorio: o arquivo da variavel ZZOUT ou %TEMP%\viario-3d.txt.
/// </summary>
public sealed class Teste3D
{
    private const string Tn = "TN_TESTE", Topo = "PROJETO_TOPO";
    private static readonly List<string> Linhas = new();
    private static int _ok, _falha;

    /// <summary>Com o roteiro na tela: nada vai para a linha de comando, que esta com os prompts de verdade.</summary>
    internal static bool Calado { get; set; }

    /// <summary>Partes gravadas no relatorio desde o comeco, e a soma delas.</summary>
    internal static (int Partes, int Ok, int Falha) Total { get; private set; }

    // Ficam entre um comando e outro (teste do Undo).
    private static ViarioRelevoFonte? _fonte;
    private static double _antes;
    private static (int, int, int) _visto;

    internal static Document Doc => Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;

    internal static double Terreno(double x, double y) => 180.0 + (0.02 * x) + (0.01 * y) + (1.2 * Math.Sin(x / 60.0) * Math.Cos(y / 45.0));

    internal static string T(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>Se profile, alinhamento ou surface mudou desde a ultima pergunta.</summary>
    private static bool Mudou(ViarioRelevoFonte f)
    {
        bool mudou = f.Estado != _visto;
        _visto = f.Estado;
        return mudou;
    }

    internal static void Passo(string nome, bool certo, string detalhe = "")
    {
        if (certo) _ok++; else _falha++;
        Diz($"{(certo ? "OK   " : "FALHA")} {nome}{(detalhe.Length > 0 ? " | " + detalhe : "")}");
    }

    internal static void Diz(string linha)
    {
        Linhas.Add(linha);
        if (!Calado)
            Doc.Editor.WriteMessage("\n" + linha);
    }

    /// <summary>Roda uma parte; excecao vira FALHA e as outras partes continuam.</summary>
    internal static void Parte(string nome, Action acao)
    {
        try
        {
            acao();
        }
        catch (System.Exception ex)
        {
            Passo(nome, false, "excecao: " + ex);
        }
    }

    internal static void Gravar(string titulo)
    {
        string arquivo = Environment.GetEnvironmentVariable("ZZOUT") is { Length: > 0 } saida ? saida : Path.Combine(Path.GetTempPath(), "viario-3d.txt");
        File.AppendAllLines(arquivo, new[] { $"=== {titulo} | {DateTime.Now:HH:mm:ss} | OK {_ok} | FALHA {_falha} ===" }.Concat(Linhas).Append(""));
        if (!Calado)
            Doc.Editor.WriteMessage($"\n=== {titulo} | OK {_ok} | FALHA {_falha} | {arquivo}\n");
        Total = (Total.Partes + 1, Total.Ok + _ok, Total.Falha + _falha);
        Linhas.Clear();
        _ok = _falha = 0;
    }

    // ------------------------------------------------------------------
    // Desenho de teste
    // ------------------------------------------------------------------

    /// <summary>Num desenho novo: tres ruas (cruzamento e T), terreno ondulado e uma surface de projeto plana.</summary>
    [CommandMethod("ZZV3DMONTAR")]
    public void Montar()
    {
        AcadDb.Database db = Doc.Database;
        Parte("Montar", () =>
        {
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                ViarioStore.EnsureRegApp(tr, db);
                AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
                string secao = ViarioStore.LoadSections(db)[0].Id;
                foreach ((string nome, Point2d a, Point2d b) in new[]
                         {
                             ("RUA A", new Point2d(0, 0), new Point2d(300, 0)), ("RUA B", new Point2d(120, -90), new Point2d(120, 90)),
                             ("RUA C", new Point2d(220, 0), new Point2d(220, -90))
                         })
                {
                    AcadDb.Polyline pl = new();
                    pl.AddVertexAt(0, a, 0, 0, 0);
                    pl.AddVertexAt(1, b, 0, 0, 0);
                    ms.AppendEntity(pl);
                    tr.AddNewlyCreatedDBObject(pl, true);
                    ViarioStore.SetAxis(pl, secao, null);
                    ViarioStore.SetAxisName(tr, db, pl, nome);
                }

                tr.Commit();
            }

            ViarioSync.Regenerate(Doc, quiet: false, force: true);
            CriarSurface(db, Topo, (_, _) => 50.0, 100.0);
            CriarSurface(db, Tn, Terreno, 10.0);
            (List<AxisInput> eixos, ViarioResult rede, _) = ViarioSync.ComputeCurrent(db);
            Passo("Rede montada", eixos.Count == 3 && rede.Nodes.Count == 2, $"{eixos.Count} eixos, {rede.Nodes.Count} nos, {rede.Lines.Count} linhas");
        });
        Gravar("MONTAR");
    }

    internal static void CriarSurface(AcadDb.Database db, string nome, Func<double, double, double> z, double passo)
    {
        AcadDb.ObjectId id = CivilDb.TinSurface.Create(db, nome);
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
        Point3dCollection pontos = new();
        for (double x = -100; x <= 400; x += passo)
        {
            for (double y = -200; y <= 200; y += passo)
                pontos.Add(new Point3d(x, y, z(x, y)));
        }

        s.AddVertices(pontos);
        tr.Commit();
    }

    private static AcadDb.ObjectId Primeiro(System.Collections.IEnumerable estilos) => estilos.Cast<AcadDb.ObjectId>().DefaultIfEmpty(AcadDb.ObjectId.Null).First();

    /// <summary>Alinhamento reto do projeto, com um layout profile (PVIs: estaca, elevacao, comprimento da curva).</summary>
    private static (AcadDb.ObjectId Alinhamento, AcadDb.ObjectId Profile) CriarProjeto(AcadDb.Database db, string nome, Point3d a, Point3d b, params (double S, double Z, double L)[] pvis)
    {
        CivilDocument civil = CivilDocument.GetCivilDocument(db);
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        AcadDb.ObjectId id = CivilDb.Alignment.Create(civil, nome, AcadDb.ObjectId.Null, db.Clayer, Primeiro(civil.Styles.AlignmentStyles), Primeiro(civil.Styles.LabelSetStyles.AlignmentLabelSetStyles));
        CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
        al.Entities.AddFixedLine(a, b);
        AcadDb.ObjectId perfil = CivilDb.Profile.CreateByLayout("GREIDE " + nome, id, db.Clayer, Primeiro(civil.Styles.ProfileStyles), Primeiro(civil.Styles.LabelSetStyles.ProfileLabelSetStyles));
        CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(perfil, AcadDb.OpenMode.ForWrite);
        // As curvas por ultimo: AddPVISymParabola precisa da PVI seguinte ja lancada.
        foreach ((double s, double z, double l) in pvis.OrderBy(v => v.L > 0))
        {
            if (l > 0)
                p.PVIs.AddPVISymParabola(s, z, l);
            else
                p.PVIs.AddPVI(s, z);
        }

        tr.Commit();
        return (id, perfil);
    }

    // ------------------------------------------------------------------
    // Conferencias
    // ------------------------------------------------------------------

    [CommandMethod("ZZV3DCONFERIR")]
    public void Conferir()
    {
        AcadDb.Database db = Doc.Database;
        (List<AxisInput> eixos, ViarioResult rede, _) = ViarioSync.ComputeCurrent(db);
        Dictionary<string, string> nomes = ViarioSync.AxisNames(db, eixos.Select(e => e.Key));
        AxisInput A(string nome) => eixos.First(e => nomes[e.Key] == nome);
        AxisInput a = A("RUA A"), b = A("RUA B"), c = A("RUA C");
        ViarioRelevoFonte f = _fonte = new ViarioRelevoFonte(db);
        AcadDb.ObjectId perfilA = AcadDb.ObjectId.Null, perfilB = AcadDb.ObjectId.Null;

        double NoTerreno(AxisInput e, double subiu = 0)
        {
            double maior = 0;
            Greide g = f.De(e)!;
            for (double s = 1; s < e.Path.Length; s += 3.7)
            {
                V2 p = e.Path.PointAt(s);
                maior = Math.Max(maior, Math.Abs(g.Em(s) - Terreno(p.X, p.Y) - subiu));
            }

            return maior;
        }

        // Elevacao do profile na estaca que corresponde a s do eixo.
        double ContraProfile(AxisInput e, AcadDb.ObjectId perfil, Func<double, double> estaca)
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(perfil, AcadDb.OpenMode.ForRead);
            Greide g = f.De(e)!;
            double maior = 0;
            for (double s = 1.3; s < e.Path.Length; s += 3.7)
                maior = Math.Max(maior, Math.Abs(g.Em(s) - p.ElevationAt(estaca(s))));
            return maior;
        }

        Parte("Surface automatica", () =>
        {
            _visto = f.Estado;
            f.Conferir("", eixos);
            Passo("Surface automatica pelo nome", f.Surface == Tn, f.Surface);
            Greide? g = f.De(a);
            Passo("Greide pela Surface", g?.Fonte == FonteGreide.Terreno && NoTerreno(a) < 0.06, g is null ? "sem greide" : "maior diferenca " + T(NoTerreno(a)));
            f.Conferir(RelevoOpcoes.SemSuperficie, eixos);
            Passo("Opcao nenhuma", f.Surface.Length == 0 && f.De(a) is null, f.Surface);
            f.Conferir(Topo, eixos);
            Passo("Surface escolhida pelo nome", f.Surface == Topo && Math.Abs(f.De(a)!.Em(50) - 50.0) < 1e-6, f.Surface);
            f.Conferir("", eixos);
            Passo("De volta a automatica", f.Surface == Tn && f.De(a)!.Em(50) > 100, f.Surface);
            Passo("Nomes para a lista", ViarioRelevoFonte.Nomes(db).SequenceEqual(new[] { Topo, Tn }), string.Join(", ", ViarioRelevoFonte.Nomes(db)));
            Passo("Ler nao conta como mudanca", !Mudou(f));
        });

        Parte("Profile de projeto", () =>
        {
            // Ao contrario do eixo e 5 cm para o lado: a estaca 0 do projeto fica em x = 320.
            (_, perfilA) = CriarProjeto(db, "PROJ_A", new Point3d(320, 0.05, 0), new Point3d(-20, 0.05, 0), (0, 190, 0), (160, 184, 60), (340, 188, 0));
            Passo("Aviso de Profile novo", Mudou(f));
            f.Conferir("", eixos);
            Passo("Greide pelo alinhamento por cima do eixo", f.De(a)?.Fonte == FonteGreide.Civil, f.De(a)?.Fonte + " " + f.ProfileDe(a)?.Nome);
            Passo("Elevacoes iguais as do Profile", ContraProfile(a, perfilA, s => 320 - s) < 0.005, "maior diferenca " + T(ContraProfile(a, perfilA, s => 320 - s)));
            Passo("Vias sem Profile seguem na Surface", f.De(c)?.Fonte == FonteGreide.Terreno);

            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                ((CivilDb.Profile)tr.GetObject(perfilA, AcadDb.OpenMode.ForWrite)).PVIs[1].Elevation += 1.0;
                tr.Commit();
            }

            Passo("Aviso de PVI editada", Mudou(f));
            f.Conferir("", eixos);
            Passo("Elevacoes depois da PVI", ContraProfile(a, perfilA, s => 320 - s) < 0.005 && f.De(a)!.Em(160) > 184.5, "no meio " + T(f.De(a)!.Em(160)));
        });

        Parte("Profile zerado", () =>
        {
            (_, perfilB) = CriarProjeto(db, "PROJ_B", new Point3d(120, -90, 0), new Point3d(120, 90, 0), (0, 0, 0), (180, 0, 0));
            f.Conferir("", eixos);
            Passo("Profile todo em zero nao conta", f.De(b)?.Fonte == FonteGreide.Terreno, f.De(b)?.Fonte.ToString() ?? "-");
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(perfilB, AcadDb.OpenMode.ForWrite);
                p.PVIs[0].Elevation = 183.0;
                p.PVIs[1].Elevation = 186.6;
                tr.Commit();
            }

            f.Conferir("", eixos);
            Passo("Com elevacao, passa a valer", f.De(b)?.Fonte == FonteGreide.Civil && Math.Abs(f.De(b)!.Em(90) - 184.8) < 0.002, f.De(b) is Greide g ? T(g.Em(90)) : "-");
        });

        Parte("Surface editada", () =>
        {
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivilDb.TinSurface s = CivilDocument.GetCivilDocument(db).GetSurfaceIds().Cast<AcadDb.ObjectId>()
                    .Select(id => (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).First(s => s.Name == Tn);
                s.RaiseSurface(0.5);
                tr.Commit();
            }

            Passo("Aviso de Surface editada", Mudou(f));
            f.Conferir("", eixos);
            Passo("Elevacoes depois de subir a Surface 0,50", NoTerreno(c, 0.5) < 0.06, "maior diferenca " + T(NoTerreno(c, 0.5)));
        });

        Parte("Opcoes gravadas", () =>
        {
            string assinatura = ViarioStore.RecordsSignature(db);
            RelevoOpcoes op = new() { Pista = 0.025, Sarjeta = 0.08, MeioFio = 0.13, Calcada = 0.03, Canteiro = 0.2, Transicao = 25, Ligacao = LigacaoNo.Eixo, Superficie = Tn };
            op.Nos[rede.Nodes[0].Key] = new NoRelevo(b.Key, LigacaoNo.Bordo);
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                ViarioStore.SaveRelevo(tr, db, op);
                tr.Commit();
            }

            Passo("Gravar e reler", ViarioStore.LoadRelevo(db).Marca() == op.Marca(), ViarioStore.LoadRelevo(db).Marca());
            Passo("A planta nao fica pendente", ViarioStore.RecordsSignature(db) == assinatura);
            Passo("Caimento vale tambem para os perfis do Civil", Math.Abs(ViarioStore.LoadCivilProfiles(db).CrossSlope - 0.025) < 1e-9);

            string arquivo = Path.Combine(Path.GetTempPath(), "viario-3d-teste.dwg");
            db.SaveAs(arquivo, true, AcadDb.DwgVersion.Current, db.SecurityParameters);
            using AcadDb.Database lado = new(false, true);
            lado.ReadDwgFile(arquivo, AcadDb.FileOpenMode.OpenForReadAndAllShare, true, "");
            lado.CloseInput(true);
            Passo("Relido do DWG gravado", ViarioStore.LoadRelevo(lado).Marca() == op.Marca(), ViarioStore.LoadRelevo(lado).Marca());

            op = new RelevoOpcoes();
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                ViarioStore.SaveRelevo(tr, db, op);
                tr.Commit();
            }
        });

        Parte("Encontro das vias", () =>
        {
            Dictionary<string, Greide> greides = eixos.Where(e => f.De(e) is not null).ToDictionary(e => e.Key, e => f.De(e)!);
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(perfilA, AcadDb.OpenMode.ForRead);
            double principal = p.ElevationAt(320 - 220);
            foreach (LigacaoNo ligacao in new[] { LigacaoNo.Bordo, LigacaoNo.Eixo })
            {
                RelevoOpcoes op = new() { Ligacao = ligacao };
                ViarioRelevo relevo = ViarioRelevo.Calcular(rede, greides, op);
                NoVertical no = relevo.Nos.First(n => V2.Dist(n.Ponto, new V2(220, 0)) < 0.5);
                Amarracao chegada = no.Amarracoes.First(x => x.Eixo == c.Key);
                double quer = ligacao == LigacaoNo.Eixo ? principal : principal - (op.Pista * a.Section.Pista / 2.0);
                Passo($"T: RUA C chega na RUA A ({ligacao})", no.Principal == a.Key && Math.Abs(chegada.Elevacao - quer) < 0.005 && Math.Abs(relevo.Eixo(c.Key, chegada.Estaca) - quer) < 0.005,
                    $"chega em {T(chegada.Elevacao)}, esperado {T(quer)}, ajuste {T(chegada.Ajuste)}, rampa {T(relevo.RampaDeChegada(chegada) * 100)}%");
            }
        });

        Parte("Conferencia do C3DVIARIOTESTE", () =>
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            ViarioRelevoTeste.Conferir(tr, db, rede, Linhas, ref _ok, ref _falha);
        });
        _antes = f.De(a)?.Em(160) ?? 0;
        Gravar("CONFERIR");
    }

    // ------------------------------------------------------------------
    // Undo
    // ------------------------------------------------------------------

    /// <summary>Sobe a PVI do meio 2 m; depois disto, U e ZZV3DVOLTOU.</summary>
    [CommandMethod("ZZV3DSUBIR", CommandFlags.Modal)]
    public void Subir()
    {
        AcadDb.Database db = Doc.Database;
        Parte("Subir", () =>
        {
            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                CivilDb.Profile p = CivilDocument.GetCivilDocument(db).GetAlignmentIds().Cast<AcadDb.ObjectId>()
                    .Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead)).First(al => al.Name == "PROJ_A").GetProfileIds().Cast<AcadDb.ObjectId>()
                    .Select(id => (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).First();
                p.PVIs[1].Elevation += 2.0;
                tr.Commit();
            }

            Passo("Aviso ao subir a PVI", Mudou(_fonte!));
            (List<AxisInput> eixos, _, _) = ViarioSync.ComputeCurrent(db);
            _fonte!.Conferir("", eixos);
            double agora = NaRuaA(eixos);
            Passo("Greide subiu", agora > _antes + 0.5, $"{T(_antes)} -> {T(agora)}");
        });
        Gravar("SUBIR");
    }

    [CommandMethod("ZZV3DVOLTOU")]
    public void Voltou()
    {
        Parte("Voltou", () =>
        {
            Passo("Aviso depois do U", Mudou(_fonte!));
            (List<AxisInput> eixos, _, _) = ViarioSync.ComputeCurrent(Doc.Database);
            _fonte!.Conferir("", eixos);
            double agora = NaRuaA(eixos);
            Passo("Greide voltou com o U", Math.Abs(agora - _antes) < 1e-6, $"{T(_antes)} / {T(agora)}");
        });
        Gravar("UNDO");
    }

    private static double NaRuaA(List<AxisInput> eixos)
    {
        Dictionary<string, string> nomes = ViarioSync.AxisNames(Doc.Database, eixos.Select(e => e.Key));
        return _fonte!.De(eixos.First(e => nomes[e.Key] == "RUA A"))!.Em(160);
    }

    // ------------------------------------------------------------------
    // Gravacao dos registros e copia para outro desenho
    // ------------------------------------------------------------------

    /// <summary>Banco a parte com a gravacao de Undo ligada, como num desenho aberto: sem ela, os defeitos de transacao nao aparecem.</summary>
    private static AcadDb.Database Novo()
    {
        AcadDb.Database novo = new(true, true);
        novo.DisableUndoRecording(false);
        return novo;
    }

    internal static void Em(AcadDb.Database db, Action<AcadDb.Transaction> acao)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        acao(tr);
        tr.Commit();
    }

    /// <summary>Varios registros gravados e lidos dentro da mesma transacao, num desenho que ainda nao tem nenhum.</summary>
    [CommandMethod("ZZV3DGRAVAR")]
    public void GravarRegistros()
    {
        foreach (double caimento in new[] { new RelevoOpcoes().Pista, 0.021 })
        {
            Parte("Gravacao", () =>
            {
                using AcadDb.Database novo = Novo();
                string antes = ViarioStore.RecordsSignature(novo);
                RelevoOpcoes op = new() { Pista = caimento, MeioFio = 0.17, Ligacao = LigacaoNo.Eixo, Superficie = "TERRENO" };
                op.Nos["1A|2B"] = new NoRelevo("2B", LigacaoNo.Bordo);
                Em(novo, tr => ViarioStore.SaveRelevo(tr, novo, op));
                Passo($"Elevacoes num desenho sem registros ({caimento:0.###})", ViarioStore.LoadRelevo(novo).Marca() == op.Marca(), ViarioStore.LoadRelevo(novo).Marca());
                Passo("A planta nao fica pendente", ViarioStore.RecordsSignature(novo) == antes, $"'{antes}' / '{ViarioStore.RecordsSignature(novo)}'");

                op.MeioFio = 0.12;
                Em(novo, tr => ViarioStore.SaveRelevo(tr, novo, op));
                Passo("Elevacoes regravadas", ViarioStore.LoadRelevo(novo).Marca() == op.Marca());
            });
            Parte("Salvar da Configuracao", () =>
            {
                using AcadDb.Database novo = Novo();
                RelevoOpcoes op = new() { Pista = caimento, Transicao = 33 };
                ViarioStore.Settings cfg = ViarioStore.LoadSettings(novo);
                cfg.Capture = 7.5;
                Em(novo, tr =>
                {
                    ViarioStore.SaveSettings(tr, novo, cfg);
                    ViarioStore.SaveRelevo(tr, novo, op);
                });
                Passo($"Configuracao e elevacoes juntas ({caimento:0.###})", Math.Abs(ViarioStore.LoadSettings(novo).Capture - 7.5) < 1e-9 && ViarioStore.LoadRelevo(novo).Marca() == op.Marca(),
                    $"captura {ViarioStore.LoadSettings(novo).Capture:0.##}, {ViarioStore.LoadRelevo(novo).Marca()}");
            });
        }

        Parte("Leitura no meio da gravacao", () =>
        {
            using AcadDb.Database novo = Novo();
            RoadSection s = ViarioStore.DefaultSection();
            s.Id = "P9";
            s.Pista = 8.4;
            bool viu = false;
            Em(novo, tr =>
            {
                ViarioStore.SaveSection(tr, novo, s);
                _ = ViarioStore.LoadCornerRadii(novo);
                _ = ViarioStore.LoadRelevo(novo);
                _ = ViarioStore.RecordsSignature(novo);
                viu = ViarioStore.LoadSections(novo).Any(x => x.Id == "P9");
            });
            Passo("Secao nova, com leitura no meio", viu && ViarioStore.LoadSections(novo).Any(x => x.Id == "P9" && Math.Abs(x.Pista - 8.4) < 1e-9), $"dentro da transacao {viu}, depois {ViarioStore.LoadSections(novo).Count(x => x.Id == "P9")}");
        });
        Gravar("GRAVAR");
    }

    /// <summary>C3DVIARIOCOPIAR sem os prompts: para um desenho vazio e para um que ja tem a rede dele.</summary>
    [CommandMethod("ZZV3DCOPIAR")]
    public void Copiar()
    {
        AcadDb.Database db = Doc.Database;
        Parte("Copiar", () =>
        {
            (List<AxisInput> eixos, ViarioResult rede, _) = ViarioSync.ComputeCurrent(db);
            string esquina = rede.Corners[0].Key, outra = rede.Corners[1].Key;
            RoadSection secao = ViarioStore.LoadSections(db).First(s => s.Id == eixos[0].Section.Id);
            secao.Pista = 7.6;
            RelevoOpcoes op = new() { Pista = 0.022, Calcada = 0.025 };
            op.Nos[rede.Nodes[0].Key] = new NoRelevo(rede.Nodes[0].Key.Split('|')[1], LigacaoNo.Eixo);
            ViarioStore.Settings cfg = ViarioStore.LoadSettings(db);
            cfg.Capture = 6.5;
            Em(db, tr =>
            {
                ViarioStore.SaveSection(tr, db, secao);
                ViarioStore.SaveCornerRadii(tr, db, new Dictionary<string, double> { [esquina] = 9.5, [esquina + "#2"] = 11.5 });
                ViarioStore.SaveSlipLanes(tr, db, new Dictionary<string, SlipLane> { [outra] = new() { Radius = 21 } });
                ViarioStore.SaveRemovedIslands(tr, db, new[] { new V2(1, 2) });
                ViarioStore.SaveIslandRadii(tr, db, new[] { (new V2(3, 4), 0.7) });
                ViarioStore.SaveReleased(tr, db, new[] { "SOLTA" });
                ViarioStore.SaveSettings(tr, db, cfg);
                ViarioStore.SaveAutoUpdate(tr, db, false);
                ViarioStore.SaveRelevo(tr, db, op);
            });

            AcadDb.ObjectIdCollection ids = new();
            Dictionary<AcadDb.ObjectId, string> secaoDe = new();
            foreach (AxisInput e in eixos)
            {
                AcadDb.ObjectId id = db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(e.Key, 16)), 0);
                ids.Add(id);
                secaoDe[id] = e.Section.Id;
            }

            Parte("Destino vazio", () =>
            {
                using AcadDb.Database vazio = Novo();
                List<string> relatorio = new();
                List<AcadDb.ObjectId> novos = ViarioTransfer.CopyNetwork(db, vazio, ids, secaoDe, "vazio.dwg", relatorio);
                string De(string chave) => novos[eixos.FindIndex(e => e.Key == chave)].Handle.ToString();
                string Traduz(string esq) => string.Join("|", esq.Split('|').Select(p => De(p[..^1]) + p[^1]));
                Diz("  " + relatorio[0]);
                Passo("Eixos copiados", novos.Count == eixos.Count);
                Passo("Nomes dos eixos", ViarioStore.ReadAxisNames(vazio, novos.Select(n => n.Handle.ToString())).Values.OrderBy(n => n).SequenceEqual(new[] { "RUA A", "RUA B", "RUA C" }));
                Passo("Secao", ViarioStore.LoadSections(vazio).Any(s => s.Id == secao.Id && Math.Abs(s.Pista - 7.6) < 1e-9), string.Join(" ", ViarioStore.LoadSections(vazio).Select(s => s.Id + "=" + s.Pista)));
                Dictionary<string, double> raios = ViarioStore.LoadCornerRadii(vazio);
                Passo("Raios de esquina", raios.Count == 2 && raios.GetValueOrDefault(Traduz(esquina)) == 9.5 && raios.GetValueOrDefault(Traduz(esquina) + "#2") == 11.5, string.Join(" ", raios.Select(r => r.Key + "=" + r.Value)));
                Passo("Faixa livre", ViarioStore.LoadSlipLanes(vazio).TryGetValue(Traduz(outra), out SlipLane? livre) && Math.Abs(livre.Radius - 21) < 1e-9);
                Passo("Ilhas e linhas soltas", ViarioStore.LoadRemovedIslands(vazio).Count == 1 && ViarioStore.LoadIslandRadii(vazio).Count == 1 && ViarioStore.LoadReleased(vazio).Contains("SOLTA"));
                Passo("Configuracao e atualizacao automatica", Math.Abs(ViarioStore.LoadSettings(vazio).Capture - 6.5) < 1e-9 && !ViarioStore.LoadAutoUpdate(vazio));
                RelevoOpcoes la = ViarioStore.LoadRelevo(vazio);
                Passo("Elevacoes: caimentos, via principal e ligacao", Math.Abs(la.Pista - 0.022) < 1e-9 && Math.Abs(la.Calcada - 0.025) < 1e-9 && la.Nos.Count == 1 &&
                                                                     la.Nos.Values.First() == new NoRelevo(De(op.Nos.Values.First().Principal), LigacaoNo.Eixo), la.Marca());
            });

            Parte("Destino com rede", () =>
            {
                using AcadDb.Database cheio = Novo();
                List<string> relatorio = new();
                string la1 = "", la2 = "";
                Em(cheio, tr =>
                {
                    ViarioStore.EnsureRegApp(tr, cheio);
                    AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(cheio), AcadDb.OpenMode.ForWrite);
                    foreach (double y in new[] { 500.0, 600.0 })
                    {
                        AcadDb.Polyline pl = new();
                        pl.AddVertexAt(0, new Point2d(0, y), 0, 0, 0);
                        pl.AddVertexAt(1, new Point2d(100, y), 0, 0, 0);
                        ms.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                        ViarioStore.SetAxis(pl, secao.Id, null);
                        (la1, la2) = (la2, pl.Handle.ToString());
                    }

                    RoadSection deles = secao.Clone();
                    deles.Pista = 6.0;
                    ViarioStore.SaveSection(tr, cheio, deles);
                    ViarioStore.SaveCornerRadii(tr, cheio, new Dictionary<string, double> { [$"{la1}+|{la2}-"] = 4.5, [$"{la1}+|{la2}-#2"] = 5.5, ["FFFF1+|FFFF2-"] = 1 });
                    ViarioStore.Settings outros = new() { Capture = 3.0 };
                    ViarioStore.SaveSettings(tr, cheio, outros);
                });

                List<AcadDb.ObjectId> novos = ViarioTransfer.CopyNetwork(db, cheio, ids, secaoDe, "cheio.dwg", relatorio);
                foreach (string linha in relatorio)
                    Diz("  " + linha);
                List<RoadSection> secoes = ViarioStore.LoadSections(cheio);
                RoadSection? nova = secoes.FirstOrDefault(s => Math.Abs(s.Pista - 7.6) < 1e-9);
                Passo("Secao de la intacta e a copiada com codigo novo", secoes.Any(s => s.Id == secao.Id && Math.Abs(s.Pista - 6.0) < 1e-9) && nova is not null && nova.Id != secao.Id, string.Join(" ", secoes.Select(s => s.Id + "=" + s.Pista)));
                using (AcadDb.Transaction tr = cheio.TransactionManager.StartOpenCloseTransaction())
                {
                    Passo("Eixos copiados apontam para a secao nova", nova is not null && novos.All(id => ViarioStore.ReadAxis(tr.GetObject(id, AcadDb.OpenMode.ForRead), out string sid, out _) && sid == nova.Id));
                }

                Dictionary<string, double> raios = ViarioStore.LoadCornerRadii(cheio);
                Passo("Raios de la ficam, os de eixo apagado saem", raios.Count == 4 && raios.GetValueOrDefault($"{la1}+|{la2}-") == 4.5 && raios.GetValueOrDefault($"{la1}+|{la2}-#2") == 5.5, string.Join(" ", raios.Select(r => r.Key + "=" + r.Value)));
                Passo("Configuracao de la intacta", Math.Abs(ViarioStore.LoadSettings(cheio).Capture - 3.0) < 1e-9 && ViarioStore.LoadAutoUpdate(cheio));
                Passo("Via principal e ligacao copiadas, caimentos de la", ViarioStore.LoadRelevo(cheio).Nos.Count == 1 && Math.Abs(ViarioStore.LoadRelevo(cheio).Pista - new RelevoOpcoes().Pista) < 1e-9, ViarioStore.LoadRelevo(cheio).Marca());
            });
        });
        Gravar("COPIAR");
    }

    // ------------------------------------------------------------------
    // Tempo
    // ------------------------------------------------------------------

    /// <summary>Tempo de leitura por eixo: em cima da Surface, fora da borda dela e em cima de um alinhamento com Profile.</summary>
    [CommandMethod("ZZV3DTEMPO")]
    public void Tempo()
    {
        AcadDb.Database db = Doc.Database;
        Parte("Tempo", () =>
        {
            RoadSection secao = ViarioStore.LoadSections(db)[0];
            List<AxisInput> Feixe(double x, double y, double dx, double dy, int n, double passo) => Enumerable.Range(0, n)
                .Select(i => new AxisInput("T" + i, new GPath(new[] { Seg.Line(new V2(x, y + (i * passo)), new V2(x + dx, y + dy + (i * passo))) }), secao)).ToList();
            foreach ((string nome, List<AxisInput> eixos) in new[]
                     {
                         ("40 eixos de 400 m em cima da Surface", Feixe(-50, -150, 400, 0, 40, 7)),
                         ("40 eixos de 1000 m, metade fora da borda", Feixe(-600, -150, 1000, 0, 40, 7)),
                         ("40 eixos em cima do alinhamento de projeto", Feixe(0, 0.01, 300, 0, 40, 0.001))
                     })
            {
                ViarioRelevoFonte f = new(db);
                Stopwatch relogio = Stopwatch.StartNew();
                f.Conferir("", eixos);
                long escolha = relogio.ElapsedMilliseconds;
                int com = eixos.Count(e => f.De(e) is not null);
                Diz($"{nome}: escolha da Surface {escolha} ms, leitura {(relogio.ElapsedMilliseconds - escolha) / 40.0:0.0} ms por eixo, {com} com greide ({f.De(eixos[0])?.Fonte})");
            }
        });
        Gravar("TEMPO");
    }
}
