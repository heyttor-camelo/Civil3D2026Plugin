using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Como o Civil guarda a superelevacao de um Alignment criado por codigo: curvas definidas pelo usuario, estacas criticas
/// (Manual e as nativas), caimento de cada faixa, o que acontece ao refazer a geometria e no Undo. So mede.
/// NAO faz parte do plugin (ver README desta pasta). Num desenho novo: ZZSONDASUPER, ZZSONDASUPERMEXER, ZZSONDASUPERLER, U,
/// ZZSONDASUPERLER.
/// </summary>
public sealed class SondaSuper
{
    private static AcadDb.Database Db => Doc.Database;
    private static AcadDb.ObjectId _um, _dois;

    private static readonly SuperelevationCrossSegmentType[] Faixas = Enum.GetValues<SuperelevationCrossSegmentType>();

    internal static string N(double v, string f = "0.####") => v.ToString(f, CultureInfo.InvariantCulture);

    /// <summary>Reta de 100 m, curva para a esquerda, reta de 60 m, curva para a direita, reta de 80 m.</summary>
    internal static GPath Caminho(double raio1, double raio2)
    {
        List<Seg> segs = new();
        V2 p = new(0, 0);
        double rumo = 0;
        void Reta(double d)
        {
            V2 q = p + (new V2(Math.Cos(rumo), Math.Sin(rumo)) * d);
            segs.Add(Seg.Line(p, q));
            p = q;
        }

        void Curva(double r, double graus)
        {
            double giro = graus * Math.PI / 180.0, lado = Math.Sign(giro);
            V2 centro = p + (new V2(-Math.Sin(rumo), Math.Cos(rumo)) * (r * lado));
            rumo += giro;
            V2 q = centro - (new V2(-Math.Sin(rumo), Math.Cos(rumo)) * (r * lado));
            segs.Add(new Seg(p, q, Math.Tan(giro / 4.0)));
            p = q;
        }

        Reta(100);
        Curva(raio1, 60);
        Reta(60);
        Curva(raio2, -45);
        Reta(80);
        return new GPath(segs);
    }

    /// <summary>Tenta e conta o que deu.</summary>
    internal static void Tenta(string nome, Action acao)
    {
        Stopwatch t = Stopwatch.StartNew();
        try
        {
            acao();
            Diz($"  fez  {nome} ({t.ElapsedMilliseconds} ms)");
        }
        catch (System.Exception ex)
        {
            Diz($"  NAO  {nome}: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
        }
    }

    internal static void Em(string nome, Action<AcadDb.Transaction> acao) => Parte(nome, () =>
    {
        Diz("-- " + nome);
        using AcadDb.Transaction tr = Db.TransactionManager.StartTransaction();
        acao(tr);
        tr.Commit();
    });

    internal static CivilDb.Alignment Abrir(AcadDb.Transaction tr, AcadDb.ObjectId id, bool escrever = true) =>
        (CivilDb.Alignment)tr.GetObject(id, escrever ? AcadDb.OpenMode.ForWrite : AcadDb.OpenMode.ForRead);

    private static string Estacas(SuperelevationCriticalStationLista lista) => string.Join("\n", lista.Select((c, i) =>
    {
        string Caimento(SuperelevationCrossSegmentType f)
        {
            try
            {
                return N(c.GetSlope(f));
            }
            catch (System.Exception ex)
            {
                return ex.GetType().Name[..3];
            }
        }

        string curva;
        try
        {
            curva = c.SuperelevationCurveName;
        }
        catch (System.Exception ex)
        {
            curva = ex.GetType().Name;
        }

        return $"     {i}: {N(c.Station, "0.000")} {c.StationType} {c.TransitionRegionType} \"{curva}\" | " + string.Join(" ", Faixas.Select(f => $"{f.ToString().Replace("CrossSlope", "")}={Caimento(f)}"));
    }));

    /// <summary>As duas colecoes do Civil nao sao IEnumerable de verdade para o Linq: viram lista.</summary>
    private sealed class SuperelevationCriticalStationLista : List<CivilDb.SuperelevationCriticalStation>
    {
        public SuperelevationCriticalStationLista(CivilDb.SuperelevationCriticalStationCollection c)
        {
            for (int i = 0; i < c.Count; i++)
                Add(c[i]);
        }
    }

    internal static void Listar(CivilDb.Alignment al, string quando)
    {
        Tenta("listar " + quando, () =>
        {
            CivilDb.SuperelevationCurveCollection curvas = al.SuperelevationCurves;
            Diz($"   {quando}: {al.Name}, tipo {al.SuperelevationType}, estacas {N(al.StartingStation)} a {N(al.EndingStation)}, velocidades {al.DesignSpeeds.Count}, curvas {curvas.Count}, aberto para escrever: {al.IsWriteEnabled}");
            for (int i = 0; i < curvas.Count; i++)
            {
                CivilDb.SuperelevationCurve c = curvas[i];
                Diz($"   curva \"{c.Name}\" {N(c.StartStation, "0.000")} a {N(c.EndStation, "0.000")}, {c.CriticalStations.Count} estaca(s)");
            }

            Diz(Estacas(new SuperelevationCriticalStationLista(al.SuperelevationCriticalStations)));
        });
        Tenta("caimentos " + quando, () =>
        {
            foreach (SuperelevationCrossSegmentType f in new[] { SuperelevationCrossSegmentType.LeftOutLaneCrossSlope, SuperelevationCrossSegmentType.RightOutLaneCrossSlope, SuperelevationCrossSegmentType.LeftInLaneCrossSlope })
            {
                List<string> valores = new();
                for (double s = al.StartingStation; s <= al.EndingStation; s += 10)
                {
                    try
                    {
                        valores.Add(N(al.GetCrossSlopeAtStation(s, f, false)));
                    }
                    catch (System.Exception ex)
                    {
                        valores.Add(ex.GetType().Name[..3]);
                    }
                }

                Diz($"     {f} de 10 em 10 m: " + string.Join(" ", valores));
            }
        });
    }

    internal static AcadDb.ObjectId Criar(AcadDb.Transaction tr, string nome, GPath caminho)
    {
        CivilDocument cdoc = CivilDocument.GetCivilDocument(Db);
        AcadDb.ObjectId id = CivilDb.Alignment.Create(cdoc, nome, AcadDb.ObjectId.Null, Db.Clayer, cdoc.Styles.AlignmentStyles[0], cdoc.Styles.LabelSetStyles.AlignmentLabelSetStyles[0]);
        ViarioCivil.BuildEntities(Abrir(tr, id), caminho);
        return id;
    }

    /// <summary>Subentidade do arco de ordem dada (0 = primeiro), ou a primeira/ultima do alinhamento.</summary>
    private static CivilDb.AlignmentSubEntity Arco(CivilDb.Alignment al, int ordem) =>
        EmOrdem(al).Where(e => e.EntityType == CivilDb.AlignmentEntityType.Arc).ElementAt(ordem)[0];

    private static List<CivilDb.AlignmentEntity> EmOrdem(CivilDb.Alignment al)
    {
        List<CivilDb.AlignmentEntity> lista = new();
        for (int i = 0; i < al.Entities.Count; i++)
            lista.Add(al.Entities.GetEntityByOrder(i));
        return lista;
    }

    internal static void Caimentos(CivilDb.SuperelevationCriticalStation c, double esquerda, double direita)
    {
        c.SetSlope(SuperelevationCrossSegmentType.LeftOutLaneCrossSlope, esquerda);
        c.SetSlope(SuperelevationCrossSegmentType.RightOutLaneCrossSlope, direita);
    }

    /// <summary>Estaca Manual com os caimentos das duas pistas.</summary>
    internal static void Manual(CivilDb.Alignment al, double s, double esquerda, double direita,
        SuperelevationAttainmentRegionType regiao = SuperelevationAttainmentRegionType.AutoAttainmentRegionType) =>
        Tenta($"Manual em {N(s)} ({N(esquerda)}, {N(direita)}, {regiao})", () =>
        {
            CivilDb.SuperelevationCriticalStationCollection estacas = al.SuperelevationCriticalStations;
            estacas.Add(s, SuperelevationCriticalStationType.Manual, regiao);
            Caimentos(estacas.GetCriticalStationAt(s, 0.01) ?? throw new InvalidOperationException("nao achei a estaca criada"), esquerda, direita);
        });

    [CommandMethod("ZZSONDASUPER")]
    public void Super()
    {
        // 1) Uma curva por arco, com as estacas de fabrica e as nativas.
        Em("Alinhamento 1, sem velocidade", tr =>
        {
            _um = Criar(tr, "SONDA SE 1", Caminho(60, 80));
            CivilDb.Alignment al = Abrir(tr, _um);
            Listar(al, "recem criado");
            Manual(al, 50, -0.03, -0.03);
            Tenta("AddUserDefinedCurve sem velocidade", () => al.SuperelevationCurves.AddUserDefinedCurve(Arco(al, 0), Arco(al, 0)));
            Listar(al, "depois da curva sem velocidade");
        });
        Em("Alinhamento 1, com velocidade", tr =>
        {
            CivilDb.Alignment al = Abrir(tr, _um);
            Tenta("DesignSpeeds.Add(0, 40)", () => al.DesignSpeeds.Add(al.StartingStation, 40));
            Tenta("AddUserDefinedCurve com velocidade", () => al.SuperelevationCurves.AddUserDefinedCurve(Arco(al, 0), Arco(al, 0)));
            Listar(al, "depois da curva");
            Manual(al, 70, -0.03, -0.03);
            Manual(al, 80, -0.03, 0.0, SuperelevationAttainmentRegionType.BeginingAttainmentRegion);
            Manual(al, 110, 0.04, -0.04, SuperelevationAttainmentRegionType.BeginingAttainmentRegion);
            Manual(al, 150, 0.04, -0.04, SuperelevationAttainmentRegionType.EndingAttainmentRegion);
            Manual(al, 190, -0.03, -0.03, SuperelevationAttainmentRegionType.EndingAttainmentRegion);
            Listar(al, "com estacas Manual");
        });
        Em("Alinhamento 1, estacas nativas na segunda curva", tr =>
        {
            CivilDb.Alignment al = Abrir(tr, _um);
            Tenta("AddUserDefinedCurve na segunda", () => al.SuperelevationCurves.AddUserDefinedCurve(Arco(al, 1), Arco(al, 1)));
            CivilDb.SuperelevationCriticalStationCollection estacas = al.SuperelevationCriticalStations;
            foreach ((double s, SuperelevationCriticalStationType tipo, SuperelevationAttainmentRegionType regiao, double e, double d) in new[]
                     {
                         (205.0, SuperelevationCriticalStationType.EndNormalCrown, SuperelevationAttainmentRegionType.BeginingAttainmentRegion, -0.03, -0.03),
                         (210.0, SuperelevationCriticalStationType.LevelCrown, SuperelevationAttainmentRegionType.BeginingAttainmentRegion, 0.0, -0.03),
                         (215.0, SuperelevationCriticalStationType.ReverseCrown, SuperelevationAttainmentRegionType.BeginingAttainmentRegion, 0.03, -0.03),
                         (225.0, SuperelevationCriticalStationType.BeginFullSuper, SuperelevationAttainmentRegionType.BeginingAttainmentRegion, 0.04, -0.04),
                         (280.0, SuperelevationCriticalStationType.EndFullSuper, SuperelevationAttainmentRegionType.EndingAttainmentRegion, 0.04, -0.04),
                         (300.0, SuperelevationCriticalStationType.BeginNormalCrown, SuperelevationAttainmentRegionType.EndingAttainmentRegion, -0.03, -0.03)
                     })
            {
                Tenta($"{tipo} em {N(s)}", () =>
                {
                    estacas.Add(s, tipo, regiao);
                    Caimentos(estacas.GetCriticalStationAt(s, 0.01) ?? throw new InvalidOperationException("nao achei"), e, d);
                });
            }

            Listar(al, "com estacas nativas");
        });

        // 2) Uma curva so, do comeco ao fim do alinhamento, so com estacas Manual.
        Em("Alinhamento 2, uma curva do comeco ao fim", tr =>
        {
            _dois = Criar(tr, "SONDA SE 2", Caminho(60, 80));
            CivilDb.Alignment al = Abrir(tr, _dois);
            Tenta("DesignSpeeds.Add(0, 40)", () => al.DesignSpeeds.Add(al.StartingStation, 40));
            List<CivilDb.AlignmentEntity> entidades = EmOrdem(al);
            Tenta("AddUserDefinedCurve(primeira, ultima)", () => al.SuperelevationCurves.AddUserDefinedCurve(entidades[0][0], entidades[^1][0]));
            Listar(al, "depois da curva unica");
            Tenta("nome da curva", () => al.SuperelevationCurves[0].Name = "VIARIO");
            foreach ((double s, double e, double d) in new[] { (70.0, -0.03, -0.03), (80, -0.03, 0), (90, -0.03, 0.03), (95, -0.04, 0.04), (160, -0.04, 0.04), (185, -0.03, -0.03), (225, 0.04, -0.04), (280, 0.04, -0.04), (300, -0.03, -0.03) })
                Manual(al, s, e, d);
            Listar(al, "com estacas Manual");
            Tenta("caimento nas pontas do alinhamento", () =>
            {
                CivilDb.SuperelevationCriticalStationCollection estacas = al.SuperelevationCriticalStations;
                Caimentos(estacas[0], -0.03, -0.03);
                Caimentos(estacas[estacas.Count - 1], -0.03, -0.03);
            });
            Tenta("tirar as que sairam de fabrica com a curva", () =>
            {
                CivilDb.SuperelevationCriticalStationCollection estacas = al.SuperelevationCriticalStations;
                for (int i = estacas.Count - 1; i >= 0; i--)
                {
                    SuperelevationCriticalStationType tipo = estacas[i].StationType;
                    if (tipo is SuperelevationCriticalStationType.Manual or SuperelevationCriticalStationType.BeginAlignment or SuperelevationCriticalStationType.EndAlignment)
                        continue;
                    int qual = i;
                    Tenta($"RemoveAt({i}) {tipo}", () => estacas.RemoveAt(qual));
                }
            });
            Listar(al, "so com Manual");
        });
        Em("Reler os dois noutra transacao", tr =>
        {
            Listar(Abrir(tr, _um, false), "relido");
            Listar(Abrir(tr, _dois, false), "relido");
        });
        Gravar("SONDA SUPERELEVACAO");
    }

    /// <summary>O que o plugin faria ao acompanhar a rede: outras estacas; depois, outra geometria no mesmo alinhamento.</summary>
    [CommandMethod("ZZSONDASUPERMEXER")]
    public void Mexer()
    {
        Em("Trocar as estacas Manual do 2", tr =>
        {
            CivilDb.Alignment al = Abrir(tr, _dois);
            CivilDb.SuperelevationCriticalStationCollection estacas = al.SuperelevationCriticalStations;
            Tenta("tirar todas as Manual", () =>
            {
                for (int i = estacas.Count - 1; i >= 0; i--)
                {
                    if (estacas[i].StationType == SuperelevationCriticalStationType.Manual)
                        estacas.RemoveAt(i);
                }
            });
            Listar(al, "sem nenhuma");
            foreach ((double s, double e, double d) in new[] { (75.0, -0.03, -0.03), (100, -0.05, 0.05), (155, -0.05, 0.05), (180, -0.03, -0.03) })
                Manual(al, s, e, d);
            Tenta("mover uma estaca", () => estacas.GetCriticalStationAt(75, 0.01)!.Station = 72);
            Listar(al, "com as outras");
        });
        Em("Outra geometria no 2 (Entities.Clear e de novo)", tr =>
        {
            CivilDb.Alignment al = Abrir(tr, _dois);
            Tenta("BuildEntities", () => ViarioCivil.BuildEntities(al, Caminho(50, 80)));
            Listar(al, "geometria nova");
            List<CivilDb.AlignmentEntity> entidades = EmOrdem(al);
            Tenta("AddUserDefinedCurve de novo", () => al.SuperelevationCurves.AddUserDefinedCurve(entidades[0][0], entidades[^1][0]));
            Manual(al, 75, -0.03, -0.03);
            Manual(al, 100, -0.05, 0.05);
            Listar(al, "geometria nova, curva nova");
        });
        Em("Outra geometria no 1 (curvas por arco)", tr =>
        {
            CivilDb.Alignment al = Abrir(tr, _um);
            Tenta("BuildEntities", () => ViarioCivil.BuildEntities(al, Caminho(50, 80)));
            Listar(al, "geometria nova");
        });
        Gravar("SONDA SUPERELEVACAO MEXER");
    }

    [CommandMethod("ZZSONDASUPERLER", CommandFlags.NoUndoMarker)]
    public void Ler()
    {
        Em("Ler", tr =>
        {
            Listar(Abrir(tr, _um, false), "como esta");
            Listar(Abrir(tr, _dois, false), "como esta");
        });
        Gravar("SONDA SUPERELEVACAO LER");
    }
}
