using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;
using static Civil3D2026Plugin.Modules.Viario.TesteSurface;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste sem tela da superelevacao: o C3DVIARIOSUPER com as respostas digitadas e o que muda nos objetos do Civil (estacas
/// criticas do Alignment, Profile do bordo do pavimento, Surface, Corridor com pista de catalogo), com Undo, caimento normal
/// trocado, curva com outro raio, eixo invertido e rede copiada. NAO faz parte do plugin (ver README desta pasta).
/// </summary>
public sealed class TesteSuper
{
    private static AcadDb.Database Db => Doc.Database;

    // ------------------------------------------------------------------
    // Desenho de teste
    // ------------------------------------------------------------------

    /// <summary>Retas (graus = 0, medida = comprimento) e arcos (graus positivos = a esquerda, medida = raio).</summary>
    private static GPath Caminho(V2 p, double rumoGraus, params (double Medida, double Graus)[] trechos)
    {
        List<Seg> segs = new();
        double rumo = rumoGraus * Math.PI / 180.0;
        foreach ((double medida, double graus) in trechos)
        {
            V2 q;
            if (graus == 0)
            {
                q = p + (V2.FromAngle(rumo) * medida);
                segs.Add(Seg.Line(p, q));
            }
            else
            {
                double giro = graus * Math.PI / 180.0, r = medida * Math.Sign(giro);
                V2 centro = p + (V2.FromAngle(rumo).Left * r);
                rumo += giro;
                q = centro - (V2.FromAngle(rumo).Left * r);
                segs.Add(new Seg(p, q, Math.Tan(giro / 4.0)));
            }

            p = q;
        }

        return new GPath(segs);
    }

    /// <summary>Curva para a esquerda, reta curta e curva para a direita; a primeira com este raio.</summary>
    private static GPath Serra(double raio) => Caminho(new V2(0, 0), 0, (90, 0), (raio, 70), (70, 0), (60, -50), (80, 0));

    /// <summary>Chega por fora, no meio da primeira curva da RUA S.</summary>
    private static GPath Chegada(GPath serra)
    {
        CurvaDoEixo c = ViarioSuper.Curvas(serra)[0];
        V2 p = serra.PointAt(c.Meio);
        return new GPath(new[] { Seg.Line(p, p - (serra.TangentAt(c.Meio).Left * 40.0)) });
    }

    internal static void Vertices(AcadDb.Polyline pl, GPath path)
    {
        while (pl.NumberOfVertices > path.Segs.Count + 1)
            pl.RemoveVertexAt(pl.NumberOfVertices - 1);
        for (int i = 0; i <= path.Segs.Count; i++)
        {
            V2 p = i < path.Segs.Count ? path.Segs[i].A : path.End;
            double bulge = i < path.Segs.Count ? path.Segs[i].Bulge : 0;
            if (i < pl.NumberOfVertices)
            {
                pl.SetPointAt(i, new Point2d(p.X, p.Y));
                pl.SetBulgeAt(i, bulge);
            }
            else
            {
                pl.AddVertexAt(i, new Point2d(p.X, p.Y), bulge, 0, 0);
            }
        }
    }

    /// <summary>
    /// RUA S (coletora, 40 km/h) com curvas de R 45 a esquerda e R 60 a direita; RUA T chega na primeira; RUA R, so reta,
    /// cruza depois da segunda; AV M (arterial com canteiro, 60 km/h) com duas curvas para o mesmo lado.
    /// </summary>
    [CommandMethod("ZZV3UMONTAR")]
    public void Montar()
    {
        Parte("Montar", () =>
        {
            GPath serra = Serra(45);
            V2 cruza = serra.PointAt(serra.Length - 40), atravessa = serra.TangentAt(serra.Length - 40).Left;
            using (AcadDb.Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ViarioStore.EnsureRegApp(tr, Db);
                AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(Db), AcadDb.OpenMode.ForWrite);
                List<RoadSection> secoes = ViarioStore.LoadSections(Db);
                foreach ((string nome, string secao, GPath path) in new[]
                         {
                             ("RUA S", "Coletora", serra), ("RUA T", "Local", Chegada(serra)),
                             ("RUA R", "Local", new GPath(new[] { Seg.Line(cruza - (atravessa * 60.0), cruza + (atravessa * 50.0)) })),
                             ("AV M", "Arterial com canteiro", Caminho(new V2(-60, -180), 0, (60, 0), (150, 40), (30, 0), (120, 30), (60, 0)))
                         })
                {
                    AcadDb.Polyline pl = new();
                    Vertices(pl, path);
                    ms.AppendEntity(pl);
                    tr.AddNewlyCreatedDBObject(pl, true);
                    ViarioStore.SetAxis(pl, secoes.First(s => s.Name == secao).Id, null);
                    ViarioStore.SetAxisName(tr, Db, pl, nome);
                }

                tr.Commit();
            }

            ViarioSync.Regenerate(Doc, quiet: false, force: true);
            CriarSurface(Db, "TN_TESTE", Terreno, 10.0);
            (List<AxisInput> eixos, ViarioResult rede, _) = ViarioSync.ComputeCurrent(Db);
            Passo("Rede montada", eixos.Count == 4 && rede.Nodes.Count == 2, $"{eixos.Count} eixos, {rede.Nodes.Count} nos, {rede.Lines.Count} linhas");
        });
        Teste3D.Gravar("SUPER MONTAR");
    }

    // ------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------

    private static double Normal => ViarioStore.LoadRelevo(Db).Pista;

    private static CurvaPega Curva(string rua, int i) => ViarioSuper.Listar(Rua(rua), Normal)[i];

    private static string Digitada(TransicaoSuper? t) => t is TransicaoSuper v ? string.Create(CultureInfo.InvariantCulture, $"{v.Fora:0.##}:{v.Dentro:0.##}") : "auto";

    /// <summary>As superelevacoes da rede, como "RUA S 117.49 5% auto auto" (estaca do meio da curva, taxa, entrada e saida).</summary>
    private static string Escritas(AcadDb.Database db)
    {
        (List<AxisInput> eixos, _, _) = ViarioSync.ComputeCurrent(db);
        Dictionary<string, string> nomes = ViarioSync.AxisNames(db, eixos.Select(e => e.Key));
        string texto = string.Join(" + ", eixos.OrderBy(a => nomes[a.Key]).SelectMany(a => a.Events.Where(e => e.Kind == AxisEventKind.Superelevacao).OrderBy(e => e.S).Select(e =>
            string.Create(CultureInfo.InvariantCulture, $"{nomes[a.Key]} {e.S:0.##} {ViarioSuper.Porcento(e.Taxa, false)} {Digitada(e.Entrada)} {Digitada(e.Saida)}"))));
        return texto.Length == 0 ? "nada" : texto;
    }

    /// <summary>Como o comando faz: troca o elemento da curva e refaz a rede.</summary>
    private static void Trocar(CurvaPega c, AxisEvent? novo)
    {
        int feitas = 0;
        ViarioElementCommands.ModifyAxisEvents(Doc, c.Eixo.Key, eventos => feitas = ViarioPontos.Trocar(eventos, c.Gravado, novo) ? 1 : 0);
        if (feitas == 0)
            throw new InvalidOperationException("nao gravou a curva " + ViarioSuper.Nome(c.Curva));
        ViarioSync.Regenerate(Doc, quiet: true);
    }

    /// <summary>
    /// O caimento de cada lado medido na Surface, do eixo ao bordo da pista: positivo = sobe do eixo para o bordo. Com
    /// canteiro, o eixo esta em cima dele e desconta o meio-fio.
    /// </summary>
    private static (double Esquerda, double Direita) NaSurfaceEm(AxisInput a, double s)
    {
        V2 p = a.Path.PointAt(s), n = a.Path.TangentAt(s).Left;
        double meia = a.Section.EdgeOffset(EdgeLevel.Pista) - 0.01, eixo = Elevacao(p.X, p.Y) - (a.Section.Canteiro > 0 ? a.Section.MeioFio : 0);
        double Lado(double sinal) => (Elevacao(p.X + (n.X * meia * sinal), p.Y + (n.Y * meia * sinal)) - eixo) / meia;
        return (Lado(1), Lado(-1));
    }

    /// <summary>
    /// O alinhamento cujas curvas de superelevacao a conferencia esta lendo agora. O roteiro com tela usa para dizer em
    /// qual leitura a API do Civil travou o desenho por conta propria.
    /// </summary>
    internal static string? Lendo { get; private set; }

    /// <summary>O caimento de cada lado que o Civil responde no Alignment, na estaca do eixo.</summary>
    private static (double Esquerda, double Direita) NoAlignment(string rua, double s)
    {
        using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
        CivilDb.Alignment al = Alinhamento(tr, rua);
        Lendo = rua;
        try
        {
            _ = al.SuperelevationCurves.Count;
        }
        finally
        {
            Lendo = null;
        }

        return (al.GetCrossSlopeAtStation(al.StartingStation + s, Autodesk.Civil.SuperelevationCrossSegmentType.LeftOutLaneCrossSlope, false),
            al.GetCrossSlopeAtStation(al.StartingStation + s, Autodesk.Civil.SuperelevationCrossSegmentType.RightOutLaneCrossSlope, false));
    }

    internal static CivilDb.Alignment Alinhamento(AcadDb.Transaction tr, string nome) => CivilDocument.GetCivilDocument(Db).GetAlignmentIds().Cast<AcadDb.ObjectId>()
        .Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead)).First(a => a.Name == nome);

    /// <summary>
    /// A conta de fora: com a taxa da curva, o lado de fora sobe e o de dentro desce, na Surface e no Alignment. Longe do
    /// meio, para nao cair na boca da RUA T, mas ainda no trecho com a taxa cheia.
    /// </summary>
    private static void NaCurva(string rua, int i, double alem = 0)
    {
        CurvaPega c = Curva(rua, i);
        double taxa = c.Super?.Taxa ?? 0;
        SuperDoEixo super = SuperDoEixo.Calcular(c.Eixo, Normal);
        while (c.Super is not null && alem > 0 && Math.Abs(Math.Abs(super.Caimento(1, c.Curva.Meio + alem)) - taxa) > 1e-9)
            alem -= 1.0;
        double s = c.Curva.Meio + alem;
        (double E, double D) certo = c.Super is null ? (-Normal, -Normal) : c.Curva.Giro > 0 ? (-taxa, taxa) : (taxa, -taxa);
        (double E, double D) surface = NaSurfaceEm(c.Eixo, s), alinhamento = NoAlignment(rua, s);
        string P(double v) => ViarioSuper.Porcento(v);
        bool nativo = c.Super is null || (Math.Abs(alinhamento.E - certo.E) < 1e-6 && Math.Abs(alinhamento.D - certo.D) < 1e-6);
        Passo($"{rua}, {ViarioSuper.Nome(c.Curva)}: caimento na Surface e no Alignment", Math.Abs(surface.E - certo.E) < 1e-3 && Math.Abs(surface.D - certo.D) < 1e-3 && nativo,
            $"estaca {T(s)}: esperado {P(certo.E)} e {P(certo.D)}, Surface {P(surface.E)} e {P(surface.D)}, Alignment {P(alinhamento.E)} e {P(alinhamento.D)}");
    }

    /// <summary>Todos os Profiles do bordo do pavimento contra a Surface, de 0,5 em 0,5 m, onde a rede desenha o bordo.</summary>
    internal static void BordosNaSurface()
    {
        (_, ViarioResult rede) = ViarioSync.Current(Db);
        NaSurface((tr, surface) =>
        {
            foreach ((CivilDb.Alignment al, CivilDb.Profile p, string papel) in Perfis(tr).Where(x => x.Papel == ViarioCivilProfiles.RolePavement))
            {
                if (ViarioStore.ReadValues(al) is not { Count: >= 9 } v)
                    continue;
                int lado = -int.Parse(v[3], CultureInfo.InvariantCulture), pontos = 0, semProfile = 0;
                List<Seg> desenhada = rede.Pieces.Where(x => x.AxisKey == v[2] && x.Side == lado && x.Level == EdgeLevel.Pista).SelectMany(x => x.Segs).ToList();
                double pior = 0, onde = 0;
                for (double est = al.StartingStation + 0.1; est < al.EndingStation; est += 0.5)
                {
                    double e = 0, n = 0;
                    al.PointLocation(est, 0, ref e, ref n);
                    if (!desenhada.Any(g => g.Closest(new V2(e, n)).Dist < 1e-3))
                        continue;
                    pontos++;
                    if (est < p.StartingStation || est > p.EndingStation)
                    {
                        semProfile++;
                        continue;
                    }

                    double d = Math.Abs(p.ElevationAt(est) - surface.FindElevationAtXY(e, n));
                    if (d > pior)
                        (pior, onde) = (d, est);
                }

                Passo($"{al.Name}: Profile na elevacao da Surface", pontos > 0 && semProfile == 0 && pior < 0.01,
                    $"{p.ProfileType}, {pontos} pontos, {(semProfile > 0 ? $"{semProfile} FORA DO PROFILE, " : "")}maior diferenca {T(pior)} m na estaca {T(onde)}{(p.ProfileType == CivilDb.ProfileType.OffsetProfile ? $", lista de {p.OffsetParameters.Stations.Count}" : "")}");
            }

            return 0;
        });
    }

    // ------------------------------------------------------------------
    // Comandos
    // ------------------------------------------------------------------

    /// <summary>Depois do ZZV3UMONTAR: alinhamentos, perfis e Surface, sem superelevacao nenhuma.</summary>
    [CommandMethod("ZZV3UPREPARAR")]
    public void Preparar()
    {
        ViarioSync.Initialize();
        Parte("Preparar", () =>
        {
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = "TN_TESTE" }));
            ViarioCivil.Report r = ViarioCivil.Sync(Doc, create: true, religar: true);
            Diz("      " + r);
            Passo("Rede sem superelevacao nao mexe na do Alignment", r.AxesSuper == 0, r.AxesSuper.ToString());
            Falou(GravarSurface());
            Conferencia("Antes da superelevacao");
            Guardar("sem super");
        });
        Teste3D.Gravar("SUPER PREPARAR");
    }

    /// <summary>Depois de um comando (o Profile do bordo so acompanha quando ele acaba): tudo contra tudo.</summary>
    [CommandMethod("ZZV3UVIU", CommandFlags.NoUndoMarker)]
    public void Viu()
    {
        Parte("Viu", () =>
        {
            Diz("      " + Escritas(Db));
            Conferir();
            using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
            SondaSuper.Listar(Alinhamento(tr, "RUA S"), "como ficou");
        });
        Teste3D.Gravar("SUPER VIU");
    }

    /// <summary>A rede contra os Alignments, os Profiles e a Surface, e o caimento das quatro curvas.</summary>
    internal static void Conferir()
    {
        Conferencia("Rede, Alignment, Profiles e Surface");
        BordosNaSurface();
        NaCurva("RUA S", 0, 15);
        NaCurva("RUA S", 1, 15);
        NaCurva("AV M", 0);
        NaCurva("AV M", 1);
    }

    /// <summary>O que tem de estar gravado na rede: "RUA S 117.49 5% auto auto + ..." ou "nada".</summary>
    [CommandMethod("ZZV3UDEVE", CommandFlags.NoUndoMarker)]
    public void Deve()
    {
        string esperado = Doc.Editor.GetString(new PromptStringOptions("\nSuperelevacoes esperadas: ") { AllowSpaces = true }).StringResult.Trim();
        Parte("Deve", () =>
        {
            string ha = Escritas(Db);
            Passo("Ficou o que foi digitado", ha == esperado, $"{ha} (esperado: {esperado})");
        });
        Teste3D.Gravar("SUPER DEVE");
    }

    /// <summary>A taxa da norma nas quatro curvas, sem o comando.</summary>
    [CommandMethod("ZZV3UCRIAR")]
    public void Criar()
    {
        Parte("Criar", () =>
        {
            foreach (string rua in new[] { "RUA S", "AV M" })
            {
                for (int i = 0; i < 2; i++)
                {
                    CurvaPega c = Curva(rua, i);
                    Diz($"      {rua}: {ViarioSuper.Rotulo(c)}");
                    Trocar(c, ViarioSuper.ComTaxa(c, c.Taxa));
                }
            }
        });
        Teste3D.Gravar("SUPER CRIAR");
    }

    /// <summary>Caimento normal de 3 para 2%: as pontas das transicoes e as vias sem curva acompanham.</summary>
    [CommandMethod("ZZV3UNORMAL")]
    public void MudarNormal()
    {
        Parte("Caimento normal", () =>
        {
            RelevoOpcoes op = ViarioStore.LoadRelevo(Db);
            op.Pista = 0.02;
            Em(Db, tr => ViarioStore.SaveRelevo(tr, Db, op));
            ViarioSync.Regenerate(Doc, quiet: true);
        });
        Teste3D.Gravar("SUPER NORMAL");
    }

    /// <summary>A primeira curva da RUA S com R 60: a superelevacao continua nela, com a transicao do raio novo.</summary>
    [CommandMethod("ZZV3URAIO")]
    public void Raio()
    {
        Parte("Raio da curva", () =>
        {
            GPath serra = Serra(60);
            string s = Rua("RUA S").Key, t = Rua("RUA T").Key;
            Em(Db, tr =>
            {
                foreach ((string chave, GPath path) in new[] { (s, serra), (t, Chegada(serra)) })
                    Vertices((AcadDb.Polyline)tr.GetObject(Db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(chave, 16)), 0), AcadDb.OpenMode.ForWrite), path);
            });
            ViarioSync.Regenerate(Doc, quiet: true);
            Passo("As duas curvas continuam com a taxa delas", Curva("RUA S", 0) is { Super: not null, Curva.Raio: > 59.9 } && Curva("RUA S", 1).Super is not null, Escritas(Db));
        });
        Teste3D.Gravar("SUPER RAIO");
    }

    /// <summary>RUA S desenhada no outro sentido: o lado que sobe continua sendo o de fora.</summary>
    [CommandMethod("ZZV3UINVERTER")]
    public void Inverter()
    {
        Parte("Inverter", () =>
        {
            AxisInput a = Rua("RUA S");
            double s = Curva("RUA S", 0).Curva.Meio + 15;
            V2 eixo = a.Path.PointAt(s), fora = eixo - (a.Path.TangentAt(s).Left * 4.4);
            string antes = $"{T(Elevacao(fora.X, fora.Y))} no bordo de fora, {T(Elevacao(eixo.X, eixo.Y))} no eixo";
            (int quantos, _) = ViarioCommands.ReverseAxes(Doc, new[] { Db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(a.Key, 16)), 0) });
            ViarioSync.Regenerate(Doc, quiet: true);
            string agora = $"{T(Elevacao(fora.X, fora.Y))} no bordo de fora, {T(Elevacao(eixo.X, eixo.Y))} no eixo";
            Passo("Invertida, a Surface fica igual", quantos == 1 && agora == antes, $"{antes} -> {agora}");
        });
        Teste3D.Gravar("SUPER INVERTER");
    }

    /// <summary>Alinhamento da RUA S comecando na estaca 1000.</summary>
    [CommandMethod("ZZV3UESTACA")]
    public void Estaca()
    {
        Parte("Estaca inicial", () =>
        {
            Em(Db, tr =>
            {
                CivilDb.Alignment al = Alinhamento(tr, "RUA S");
                al.UpgradeOpen();
                al.ReferencePointStation = 1000.0;
                Diz($"      RUA S: estacas {T(al.StartingStation)} a {T(al.EndingStation)}");
            });
            ViarioSync.Regenerate(Doc, quiet: true, force: true);
            CurvaPega c = Curva("RUA S", 0);
            Trocar(c, ViarioSuper.ComTaxa(c, 0.06));
        });
        Teste3D.Gravar("SUPER ESTACA");
    }

    /// <summary>Corridor com pista de catalogo no eixo e no greide que o plugin fez.</summary>
    [CommandMethod("ZZV3UCORREDOR")]
    public void Corredor()
    {
        Parte("Corridor", () =>
        {
            AcadDb.ObjectId eixo = AcadDb.ObjectId.Null, greide = AcadDb.ObjectId.Null;
            double inicio = 0;
            using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
            {
                (CivilDb.Alignment al, CivilDb.Profile p, _) = Perfis(tr).First(x => x.Al.Name == "RUA S" && x.Papel == ViarioCivilProfiles.RoleGrade);
                (eixo, greide, inicio) = (al.ObjectId, p.ObjectId, al.StartingStation);
            }

            SuperDoEixo super = SuperDoEixo.Calcular(Rua("RUA S"), Normal);
            double? pior = SondaCorredor.Corredor("Subassembly.LaneSuperelevationAOR", eixo, greide, (s, direita) => -super.Caimento(direita ? -1 : 1, s - inicio));
            Passo("Corridor com o caimento da rede", pior < 1e-4, pior is double d ? $"maior diferenca {T(100 * d)}%" : "nao montou");
        });
        Teste3D.Gravar("SUPER CORREDOR");
    }

    /// <summary>A rede copiada para um desenho vazio, como faz o C3DVIARIOCOPIAR, e o desenho gravado e reaberto.</summary>
    [CommandMethod("ZZV3USALVAR")]
    public void Salvar()
    {
        Parte("Copiar", () =>
        {
            List<AxisInput> eixos = ViarioSync.Current(Db).Item1;
            AcadDb.ObjectIdCollection ids = new();
            Dictionary<AcadDb.ObjectId, string> secaoDe = new();
            foreach (AxisInput e in eixos)
            {
                AcadDb.ObjectId id = Db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(e.Key, 16)), 0);
                ids.Add(id);
                secaoDe[id] = e.Section.Id;
            }

            using AcadDb.Database vazio = new(true, true);
            vazio.DisableUndoRecording(false);
            ViarioTransfer.CopyNetwork(Db, vazio, ids, secaoDe, "vazio.dwg", new List<string>());
            Passo("Superelevacao igual no outro desenho", Escritas(vazio) == Escritas(Db), Escritas(vazio));
        });
        Parte("Gravar e reabrir", () =>
        {
            string arquivo = Path.Combine(Path.GetTempPath(), "viario-super-teste.dwg");
            Db.SaveAs(arquivo, true, AcadDb.DwgVersion.Current, Db.SecurityParameters);
            using AcadDb.Database lado = new(false, true);
            lado.ReadDwgFile(arquivo, AcadDb.FileOpenMode.OpenForReadAndAllShare, true, "");
            lado.CloseInput(true);
            Passo("Superelevacao relida da rede", Escritas(lado) == Escritas(Db), Escritas(lado));
            using AcadDb.Transaction tr = lado.TransactionManager.StartOpenCloseTransaction();
            CivilDb.Alignment al = CivilDocument.GetCivilDocument(lado).GetAlignmentIds().Cast<AcadDb.ObjectId>()
                .Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead)).First(a => a.Name == "RUA S");
            double desvio = ViarioCivilSuper.Diferenca(al, SuperDoEixo.Calcular(Rua("RUA S"), Normal));
            Passo("Superelevation relida do Alignment", desvio < 0.001, $"maior diferenca {T(desvio)}%");
        });
        Teste3D.Gravar("SUPER SALVAR");
    }

    /// <summary>Sem superelevacao nenhuma, tudo volta ao que era antes dela.</summary>
    [CommandMethod("ZZV3UTIRAR")]
    public void Tirar()
    {
        Parte("Tirar", () =>
        {
            foreach (string rua in new[] { "RUA S", "AV M" })
            {
                for (int i = 0; i < 2; i++)
                {
                    if (Curva(rua, i) is { Super: not null } c)
                        Trocar(c, null);
                }
            }
        });
        Teste3D.Gravar("SUPER TIRAR");
    }

    [CommandMethod("ZZV3UVOLTOU", CommandFlags.NoUndoMarker)]
    public void Voltou()
    {
        Parte("Voltou", () =>
        {
            string agora = Retrato();
            Passo("Igual ao que era antes da superelevacao", agora == Retratos["sem super"] && Escritas(Db) == "nada", $"{agora} / {Retratos["sem super"]}");
        });
        Teste3D.Gravar("SUPER VOLTOU");
    }
}
