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
using static Civil3D2026Plugin.Modules.Viario.Teste3D;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste sem tela da Surface da rede e dos perfis das intersecoes (greide amarrado, curb returns, bordo do pavimento),
/// gravados pelo proprio plugin: criar, acompanhar a rede, o greide e o terreno, edicoes do usuario, Undo, escopo,
/// Corridor, salvar e reabrir. NAO faz parte do plugin (ver README desta pasta, que tem a ordem dos comandos).
/// </summary>
public sealed class TesteSurface
{
    private const string Tn = "TN_TESTE";

    /// <summary>Marca da Surface e soma dos perfis depois de cada passo.</summary>
    internal static readonly Dictionary<string, string> Retratos = new();

    /// <summary>O retrato para onde o proximo U tem de voltar.</summary>
    internal static string _volta = "";

    private static AcadDb.Database Db => Doc.Database;

    // ------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------

    /// <summary>Tudo o que o C3DVIARIOTESTE confere; no relatorio entram as falhas e as linhas da Surface e dos perfis.</summary>
    internal static void Conferencia(string nome)
    {
        List<string> linhas = ViarioCivil.Check(Doc, out int ok, out int falha);
        Passo(nome, falha == 0 && !linhas.Any(l => l.Contains("Atrasada")), $"{ok} OK, {falha} falha(s)");
        foreach (string l in linhas.Where(l => l.StartsWith("FALHA", StringComparison.Ordinal) || l.Contains("Surface \"") || l.Contains("Perfis")))
            Diz("      " + l.Trim());
    }

    internal static void Falou(ViarioCivilRelevo.Report? r)
    {
        Diz("      " + (r?.ToString() ?? "nada a gravar"));
        foreach (string m in r?.Mensagens ?? new List<string>())
            Diz("      > " + m);
    }

    internal static T NaSurface<T>(Func<AcadDb.Transaction, CivilDb.TinSurface, T> le)
    {
        using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
        return le(tr, (CivilDb.TinSurface)tr.GetObject(ViarioCivilSurface.Achar(Db), AcadDb.OpenMode.ForRead));
    }

    internal static double Elevacao(double x, double y) => NaSurface((_, s) => s.FindElevationAtXY(x, y));

    private static double? TalvezElevacao(double x, double y)
    {
        try
        {
            return Elevacao(x, y);
        }
        catch
        {
            return null;
        }
    }

    internal static AxisInput Rua(string nome)
    {
        (List<AxisInput> eixos, _) = ViarioSync.Current(Db);
        Dictionary<string, string> nomes = ViarioSync.AxisNames(Db, eixos.Select(e => e.Key));
        return eixos.First(e => nomes[e.Key] == nome);
    }

    /// <summary>Os perfis do modulo, com o alinhamento e o papel de cada um.</summary>
    internal static List<(CivilDb.Alignment Al, CivilDb.Profile P, string Papel)> Perfis(AcadDb.Transaction tr) =>
        CivilDocument.GetCivilDocument(Db).GetAlignmentIds().Cast<AcadDb.ObjectId>().Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead))
            .SelectMany(al => al.GetProfileIds().Cast<AcadDb.ObjectId>().Select(id => (al, (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForRead))))
            .Select(x => (x.al, x.Item2, ViarioStore.ReadValues(x.Item2) is { Count: >= 4 } v && v[0] == ViarioCivil.Tag ? v[3] : "")).Where(x => x.Item3.Length > 0).ToList();

    internal static string Retrato()
    {
        using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
        AcadDb.ObjectId id = ViarioCivilSurface.Achar(Db);
        string surface = id.IsNull ? "sem Surface" : ViarioStore.ReadValues(tr.GetObject(id, AcadDb.OpenMode.ForRead))![3] + " " +
                                                     T(((CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForRead)).GetGeneralProperties().MeanElevation);
        double soma = Perfis(tr).Sum(p => p.P.ElevationAt((p.P.StartingStation * 0.6) + (p.P.EndingStation * 0.4)) + p.P.ElevationAt((p.P.StartingStation * 0.1) + (p.P.EndingStation * 0.9)));
        return $"{surface} | perfis {Perfis(tr).Count}, soma {T(soma)}";
    }

    internal static void Guardar(string passo)
    {
        Retratos[passo] = Retrato();
        Diz($"      retrato \"{passo}\": {Retratos[passo]}");
    }

    internal static void EditarGreide(string rua, Action<CivilDb.ProfilePVICollection, double> muda) => Em(Db, tr =>
    {
        (CivilDb.Alignment al, CivilDb.Profile p, _) = Perfis(tr).First(x => x.Papel == ViarioCivilProfiles.RoleGrade && x.Al.Name == rua);
        muda(((CivilDb.Profile)tr.GetObject(p.ObjectId, AcadDb.OpenMode.ForWrite)).PVIs, al.Length);
    });

    internal static ViarioCivilRelevo.Report? GravarSurface()
    {
        (List<AxisInput> eixos, ViarioResult rede) = ViarioSync.Current(Db);
        return ViarioCivilRelevo.Gravar(Doc, eixos, rede, null, ViarioCivilRelevo.Pedido.Surface);
    }

    internal static void MudarRaio(double raio)
    {
        (_, ViarioResult rede) = ViarioSync.Current(Db);
        Em(Db, tr => ViarioStore.SaveCornerRadii(tr, Db, new Dictionary<string, double> { [rede.Corners[0].Key] = raio }));
        ViarioSync.Regenerate(Doc, quiet: true);
    }

    // ------------------------------------------------------------------
    // So a Surface, pelo terreno
    // ------------------------------------------------------------------

    /// <summary>Depois do ZZV3DMONTAR: sem elevacao nenhuma (recusa) e com a do terreno.</summary>
    [CommandMethod("ZZV3SGRAVAR")]
    public void Gravar()
    {
        ViarioSync.Initialize();
        Parte("Sem elevacao", () =>
        {
            Em(Db, tr => ViarioStore.SaveRelevo(tr, Db, new RelevoOpcoes { Superficie = RelevoOpcoes.SemSuperficie }));
            ViarioCivilRelevo.Report? r = GravarSurface();
            Passo("Sem elevacao nenhuma, nao cria e explica", r is { Parada: true } && !ViarioCivilRelevo.TemSurface(Db));
            Falou(r);
        });
        Parte("Pelo terreno", () =>
        {
            Em(Db, tr => ViarioStore.SaveRelevo(tr, Db, new RelevoOpcoes()));
            ViarioCivilRelevo.Report? r = GravarSurface();
            Passo("Surface criada", r is { Criada: true, Parada: false } && ViarioCivilRelevo.TemSurface(Db));
            Falou(r);
            Diz(NaSurface((_, s) => $"      layer {s.Layer}, estilo {s.StyleName}, {s.Operations.Count} operacoes, AutoRebuild {s.AutoRebuild}, atrasada {s.IsOutOfDate}"));
            Passo("Ela nao serve de terreno para ela mesma", !ViarioRelevoFonte.Nomes(Db).Contains(ViarioCivilSurface.NomePadrao), string.Join(", ", ViarioRelevoFonte.Nomes(Db)));
            Conferencia("Surface igual a malha");
            Guardar("terreno");
        });
        Teste3D.Gravar("SURFACE GRAVAR");
    }

    /// <summary>So sobe o terreno 0,50: a Surface da rede tem de subir sozinha no fim do comando.</summary>
    [CommandMethod("ZZV3STERRENO")]
    public void Terreno()
    {
        Retratos["antes"] = T(Elevacao(60, 1));
        Em(Db, tr => CivilDocument.GetCivilDocument(Db).GetSurfaceIds().Cast<AcadDb.ObjectId>()
            .Select(id => (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).First(s => s.Name == Tn).RaiseSurface(0.5));
    }

    /// <summary>Se o comando anterior foi acompanhado sozinho (CommandEnded); so le, para nao entrar no Undo.</summary>
    [CommandMethod("ZZV3SSEGUIU", CommandFlags.NoUndoMarker)]
    public void Seguiu()
    {
        Parte("Seguiu", () =>
        {
            Diz($"      elevacao em (60, 1): {Retratos.GetValueOrDefault("antes")} -> {T(Elevacao(60, 1))}");
            Conferencia("Acompanhou sozinho");
            Guardar("seguiu");
        });
        Teste3D.Gravar("SURFACE SEGUIU");
    }

    // ------------------------------------------------------------------
    // Com os perfis
    // ------------------------------------------------------------------

    [CommandMethod("ZZV3SPERFIS")]
    public void ComPerfis()
    {
        Parte("Perfis", () =>
        {
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = Tn }));
            Stopwatch relogio = Stopwatch.StartNew();
            ViarioCivil.Report r = ViarioCivil.Sync(Doc, create: true, religar: true);
            Diz($"      {r} | {relogio.ElapsedMilliseconds} ms");
            foreach (string m in r.Messages.Distinct())
                Diz("      > " + m);
            using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach ((CivilDb.Alignment al, CivilDb.Profile p, string papel) in Perfis(tr))
                    Diz($"      {papel,-8} {p.Name}: {p.PVIs.Count} PVIs, {T(p.ElevationAt(p.StartingStation + 1e-6))} a {T(p.ElevationAt(p.EndingStation - 1e-6))}");
                Passo("Curb returns com profile", Perfis(tr).Count(p => p.Papel == ViarioCivilProfiles.RoleCurb) == 6);
                Passo("Ruas secundarias com greide amarrado", Perfis(tr).Count(p => p.Papel == ViarioCivilProfiles.RoleTied) == 2);
                int curvas = Perfis(tr).Where(p => p.Papel == ViarioCivilProfiles.RoleTied).Sum(p => p.P.Entities.Count(e => e.EntityType == CivilDb.ProfileEntityType.ParabolaSymmetric));
                Passo("Chegadas em curva vertical, e nao em pontos", curvas == 6, $"{curvas} curvas");
            }

            Conferencia("Perfis e Surface iguais a rede");
            Guardar(_volta = "perfis");
        });
        Teste3D.Gravar("PERFIS");
    }

    /// <summary>PVI nova com curva vertical no Greide da RUA A e ponta da RUA B 0,70 mais alta; o resto acompanha sozinho.</summary>
    [CommandMethod("ZZV3SPVI")]
    public void Pvi()
    {
        Retratos["antes"] = T(Elevacao(60, 1));
        EditarGreide("RUA A", (pvis, l) =>
        {
            CivilDb.ProfilePVI p = pvis.AddPVISymParabola(l * 0.3, 0, 40);
            p.Elevation = ((pvis[0].Elevation + pvis[^1].Elevation) / 2.0) + 1.2;
        });
        EditarGreide("RUA B", (pvis, _) => pvis[pvis.Count - 1].Elevation += 0.7);
    }

    /// <summary>Depois do U: tudo como antes do comando desfeito (ZZV3SPVI ou ZZV3SAPAGAR).</summary>
    [CommandMethod("ZZV3SVOLTOU", CommandFlags.NoUndoMarker)]
    public void Voltou()
    {
        Parte("Voltou", () =>
        {
            string agora = Retrato();
            Passo($"Undo voltou para \"{_volta}\"", agora == Retratos.GetValueOrDefault(_volta), $"{agora} / {Retratos.GetValueOrDefault(_volta)}");
            Conferencia("Depois do Undo");
        });
        Teste3D.Gravar("VOLTOU");
    }

    /// <summary>Raio de uma esquina, como no painel: planta, alinhamentos, perfis e Surface juntos.</summary>
    [CommandMethod("ZZV3SRAIO")]
    public void Raio()
    {
        Parte("Raio", () =>
        {
            foreach (double raio in new[] { 12.0, 9.0 })
            {
                Stopwatch relogio = Stopwatch.StartNew();
                MudarRaio(raio);
                Diz($"      raio {raio:0}: {relogio.ElapsedMilliseconds} ms");
                Conferencia($"Raio {raio:0}");
            }

            Guardar("raio");
        });
        Teste3D.Gravar("RAIO");
    }

    /// <summary>Opcoes da vista 3D (via principal e ligacao), que nao mexem em objeto nenhum do desenho.</summary>
    [CommandMethod("ZZV3SOPCOES")]
    public void Opcoes()
    {
        Parte("Opcoes", () =>
        {
            (_, ViarioResult rede) = ViarioSync.Current(Db);
            RelevoOpcoes op = ViarioStore.LoadRelevo(Db);
            op.Nos[rede.Nodes.First(n => V2.Dist(n.Point, new V2(120, 0)) < 1).Key] = new NoRelevo(Rua("RUA B").Key, LigacaoNo.Eixo);
            Em(Db, tr => ViarioStore.SaveRelevo(tr, Db, op));
            ViarioCivilRelevo.Conferir(Doc, opcoes: true);
            Conferencia("RUA B passa direto, ligacao no eixo");
            op.Nos.Clear();
            Em(Db, tr => ViarioStore.SaveRelevo(tr, Db, op));
            ViarioCivilRelevo.Conferir(Doc, opcoes: true);
            Conferencia("De volta a automatica");
        });
        Teste3D.Gravar("OPCOES");
    }

    // ------------------------------------------------------------------
    // Edicoes do usuario na Surface
    // ------------------------------------------------------------------

    /// <summary>Raise 0,25 e um ponto do usuario; a rede muda por baixo e as edicoes continuam por cima. Lock no fim.</summary>
    [CommandMethod("ZZV3SMEXER")]
    public void Mexer()
    {
        Parte("Edicao do usuario", () =>
        {
            AcadDb.ObjectId id = ViarioCivilSurface.Achar(Db);
            int nossas = NaSurface((_, s) => s.Operations.Count);
            double antes = Elevacao(60, 1);
            Em(Db, tr => ((CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).RaiseSurface(0.25));
            Passo("Raise do usuario", Math.Abs(Elevacao(60, 1) - antes - 0.25) < 1e-3, $"{T(antes)} -> {T(Elevacao(60, 1))}");
            MudarRaio(7.0);
            Diz("      " + NaSurface((_, s) => string.Join(", ", Enumerable.Range(0, s.Operations.Count).Select(i => (ViarioCivilSurface.Nossa(s.Operations[i]) ? "" : "*") + s.Operations[i].GetType().Name.Replace("SurfaceOperation", "")))));
            Passo("Edicao do usuario continua, no fim", NaSurface((_, s) => s.Operations.Count == nossas + 1 && !ViarioCivilSurface.Nossa(s.Operations[s.Operations.Count - 1])));
            Passo("Elevacao da rede + 0,25", Math.Abs(Elevacao(60, 1) - antes - 0.25) < 1e-3, T(Elevacao(60, 1)));
            foreach (string l in ViarioCivil.Check(Doc, out _, out _).Where(l => l.Contains("Surface \"")))
                Diz("      " + l);
            Em(Db, tr =>
            {
                CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
                s.Operations.RemoveAt(s.Operations.Count - 1);
                s.Rebuild();
            });
            Conferencia("Sem a edicao, igual a malha de novo");
        });
        Parte("Lock", () =>
        {
            AcadDb.ObjectId id = ViarioCivilSurface.Achar(Db);
            string antes = Retrato().Split('|')[0];
            Em(Db, tr => ((CivilDb.Surface)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).Lock = true);
            MudarRaio(11.0);
            Passo("Com Lock ela fica como esta", Retrato().Split('|')[0] == antes && ViarioCivilRelevo.Ver(Db) is { Atrasada: true });
            Em(Db, tr => ((CivilDb.Surface)tr.GetObject(id, AcadDb.OpenMode.ForWrite)).Lock = false);
            ViarioSync.Regenerate(Doc, quiet: true, force: true);
            Conferencia("Sem Lock, Atualizar rede poe em dia");
        });
        Teste3D.Gravar("MEXER");
    }

    // ------------------------------------------------------------------
    // Escopo, Corridor, Paste
    // ------------------------------------------------------------------

    [CommandMethod("ZZV3SESCOPO")]
    public void Escopo()
    {
        Parte("Escopo", () =>
        {
            Em(Db, tr => ViarioStore.SaveSurfaceScope(tr, Db, new[] { Rua("RUA A").Key }));
            Falou(GravarSurface());
            Conferencia("So a RUA A, com as intersecoes inteiras");
            Passo("Ponta da RUA B de fora, esquina dentro", TalvezElevacao(120, 85) is null && TalvezElevacao(120, 7) is not null, $"{TalvezElevacao(120, 85)} / {TalvezElevacao(120, 7)}");
            Em(Db, tr => ViarioStore.SaveSurfaceScope(tr, Db, null));
            Falou(GravarSurface());
            Conferencia("Rede inteira de novo");
            Passo("Ponta da RUA B dentro", TalvezElevacao(120, 85) is not null);
        });
        Teste3D.Gravar("ESCOPO");
    }

    /// <summary>Desenho com perfis antigos (sem amarracao) e Corridor: nada muda sozinho; religar so quando pedido.</summary>
    [CommandMethod("ZZV3SCORREDOR")]
    public void Corredor()
    {
        Parte("Corridor", () =>
        {
            ViarioCivil.RemoveProfiles(Doc);
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Surface = Tn }));
            ViarioCivil.Report antigo = ViarioCivil.Sync(Doc, create: true);
            using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
                Passo("Sem a amarracao, so terreno, greide e bordos", Perfis(tr).All(p => p.Papel is ViarioCivilProfiles.RoleGrade or ViarioCivilProfiles.RoleTerrain or ViarioCivilProfiles.RolePavement), antigo.ToString());
            Em(Db, tr => CivilDocument.GetCivilDocument(Db).CorridorCollection.Add("CORREDOR DE TESTE"));
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = Tn }));
            ViarioCivil.Report mantidos = ViarioCivil.Sync(Doc, create: true, religar: false);
            Passo("Com Corridor, os bordos ficam no greide antigo e o plugin avisa", mantidos.Profiles is { PavementUntied: > 0, PavementCreated: 0 }, $"{mantidos.Profiles?.PavementUntied} | {string.Join(" ", mantidos.Messages)}");
            Conferencia("Perfis com os bordos no greide antigo");
            ViarioCivil.Report religados = ViarioCivil.Sync(Doc, create: true, religar: true);
            Passo("Religar recria no greide amarrado", religados.Profiles is { PavementUntied: 0, PavementCreated: > 0 }, religados.Profiles?.ToString() ?? "");
            Conferencia("Perfis com os bordos no greide amarrado");
        });
        Teste3D.Gravar("CORREDOR");
    }

    /// <summary>Surface composta (terreno + rede colada): nao pode servir de terreno.</summary>
    [CommandMethod("ZZV3SCOLAR")]
    public void Colar()
    {
        Parte("Paste", () =>
        {
            CivilDocument civil = CivilDocument.GetCivilDocument(Db);
            AcadDb.ObjectId rede = ViarioCivilSurface.Achar(Db);
            foreach ((string nome, bool comRede) in new[] { ("TERRENO COPIA", false), ("TERRENO E PROJETO", true) })
            {
                Em(Db, tr =>
                {
                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(Db, nome), AcadDb.OpenMode.ForWrite);
                    s.PasteSurface(civil.GetSurfaceIds().Cast<AcadDb.ObjectId>().First(id => ((CivilDb.Surface)tr.GetObject(id, AcadDb.OpenMode.ForRead)).Name == Tn));
                    if (comRede)
                        s.PasteSurface(rede);
                });
            }

            List<string> nomes = ViarioRelevoFonte.Nomes(Db);
            Passo("Composta com a rede fora da lista de terrenos", nomes.Contains("TERRENO COPIA") && !nomes.Contains("TERRENO E PROJETO"), string.Join(", ", nomes));
            Conferencia("A rede continua igual");
        });
        Teste3D.Gravar("COLAR");
    }

    // ------------------------------------------------------------------
    // Salvar, reabrir, apagar
    // ------------------------------------------------------------------

    [CommandMethod("ZZV3SSALVAR")]
    public void Salvar()
    {
        Parte("Salvar", () =>
        {
            string arquivo = Path.Combine(Path.GetTempPath(), "viario-surface-teste.dwg");
            Db.SaveAs(arquivo, true, AcadDb.DwgVersion.Current, Db.SecurityParameters);
            using AcadDb.Database lado = new(false, true);
            lado.ReadDwgFile(arquivo, AcadDb.FileOpenMode.OpenForReadAndAllShare, true, "");
            lado.CloseInput(true);
            using AcadDb.Transaction tr = lado.TransactionManager.StartOpenCloseTransaction();
            AcadDb.ObjectId id = ViarioCivilSurface.Achar(lado);
            CivilDb.TinSurface? s = id.IsNull ? null : (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            Passo("Relida do DWG gravado", s is not null && s.GetTinProperties().NumberOfTriangles == NaSurface((_, x) => x.GetTinProperties().NumberOfTriangles) &&
                                           ViarioStore.ReadValues(s)![3] == NaSurface((_, x) => ViarioStore.ReadValues(x)![3]), $"{s?.Name}, {s?.GetTinProperties().NumberOfTriangles} triangulos, {new FileInfo(arquivo).Length / 1024} KB");
            Passo("Opcao dos perfis relida", ViarioStore.LoadCivilProfiles(lado) is { Enabled: true, Tied: true });
        });
        Parte("Copia do usuario", () =>
        {
            // Copia comum da Surface: e do usuario, e a rede nao mexe nela.
            AcadDb.ObjectId rede = ViarioCivilSurface.Achar(Db);
            using AcadDb.Transaction tr = Db.TransactionManager.StartTransaction();
            AcadDb.IdMapping mapa = new();
            Db.DeepCloneObjects(new AcadDb.ObjectIdCollection { rede }, AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(Db), mapa, false);
            AcadDb.DBObject copia = tr.GetObject(mapa[rede].Value, AcadDb.OpenMode.ForRead);
            Passo("Copia da Surface nao e a da rede", !ViarioCivilSurface.EhDaRede(copia) && ViarioCivilSurface.EhDaRede(tr.GetObject(rede, AcadDb.OpenMode.ForRead)), ((CivilDb.Entity)copia).Name);
            tr.Abort();
        });
        Teste3D.Gravar("SALVAR");
    }

    [CommandMethod("ZZV3SAPAGAR")]
    public void Apagar()
    {
        Guardar(_volta = "antes de apagar");
        Passo("Surface apagada", ViarioCivilRelevo.Apagar(Doc) && !ViarioCivilRelevo.TemSurface(Db));
        ViarioSync.Regenerate(Doc, quiet: true, force: true);
        Passo("Atualizar rede nao a recria", !ViarioCivilRelevo.TemSurface(Db));
        Teste3D.Gravar("APAGAR");
    }

    // ------------------------------------------------------------------
    // Tempo
    // ------------------------------------------------------------------

    /// <summary>
    /// Num desenho novo: grade de n x n ruas (variavel ZZGRADE, 11 se vazia) com terreno. Tempo de criar a Surface e de
    /// acompanhar um raio; com ZZPERFIS=1, tambem os perfis e uma PVI editada.
    /// </summary>
    [CommandMethod("ZZV3STEMPO")]
    public void Tempo()
    {
        ViarioSync.Initialize();
        int n = int.TryParse(Environment.GetEnvironmentVariable("ZZGRADE"), out int pedido) ? pedido : 11;
        bool perfis = Environment.GetEnvironmentVariable("ZZPERFIS") == "1";
        Stopwatch relogio = new();
        void Medir(string nome, Action acao)
        {
            relogio.Restart();
            acao();
            Diz($"      {nome}: {relogio.ElapsedMilliseconds} ms, processo com {Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} MB");
        }

        Parte("Grade", () =>
        {
            Medir($"rede {n} x {n}", () =>
            {
                Em(Db, tr =>
                {
                    ViarioStore.EnsureRegApp(tr, Db);
                    AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(Db), AcadDb.OpenMode.ForWrite);
                    string secao = ViarioStore.LoadSections(Db)[0].Id;
                    double l = (n - 1) * 100.0;
                    for (int i = 0; i < 2 * n; i++)
                    {
                        double c = i / 2 * 100.0;
                        AcadDb.Polyline pl = new();
                        pl.AddVertexAt(0, i % 2 == 0 ? new Point2d(0, c) : new Point2d(c, 0), 0, 0, 0);
                        pl.AddVertexAt(1, i % 2 == 0 ? new Point2d(l, c) : new Point2d(c, l), 0, 0, 0);
                        ms.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                        ViarioStore.SetAxis(pl, secao, null);
                        ViarioStore.SetAxisName(tr, Db, pl, $"RUA {i + 1}");
                    }

                    CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(CivilDb.TinSurface.Create(Db, Tn), AcadDb.OpenMode.ForWrite);
                    Point3dCollection pontos = new();
                    for (double x = -100; x <= l + 100; x += 20)
                    {
                        for (double y = -100; y <= l + 100; y += 20)
                            pontos.Add(new Point3d(x, y, 180.0 + (0.02 * x) + (0.01 * y) + (1.2 * Math.Sin(x / 60.0) * Math.Cos(y / 45.0))));
                    }

                    s.AddVertices(pontos);
                });
                ViarioSync.Regenerate(Doc, quiet: true, force: true);
            });
            if (perfis)
            {
                Medir("alinhamentos e perfis", () =>
                {
                    Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = Tn }));
                    Diz("      " + ViarioCivil.Sync(Doc, create: true, religar: true));
                });
            }

            Medir("Surface criada", () => Falou(GravarSurface()));
            foreach (double raio in new[] { 12.0, 9.0 })
                Medir($"raio {raio:0}, tudo", () => MudarRaio(raio));
            Medir("ponto no meio-fio, tudo", () => TestePontos.Arrastar("RUA 1", 1, 50, 50, 2.0));
            Medir("ponto arrastado, tudo", () => TestePontos.Arrastar("RUA 1", 1, 50, 53, 3.0));
            if (perfis)
            {
                EditarGreide("RUA 1", (pvis, _) => pvis[0].Elevation += 0.4);
                Medir("uma PVI", () => ViarioCivilRelevo.Conferir(Doc));
            }

            Medir("autoteste", () => Conferencia("Grade igual a malha"));
        });
        Teste3D.Gravar($"TEMPO {n} x {n}");
    }
}
