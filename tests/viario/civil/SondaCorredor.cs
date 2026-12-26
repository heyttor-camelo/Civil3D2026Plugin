using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.Runtime;
using static Civil3D2026Plugin.Modules.Viario.SondaSuper;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// O que o resto do Civil faz com a superelevacao: Profile de offset com um caimento por estaca (OffsetParameters.Stations),
/// Corridor com pista de catalogo que le o Alignment, gravar e reabrir. So mede. NAO faz parte do plugin (ver README desta
/// pasta). Num desenho novo: ZZSONDABORDO, ZZSONDABORDOMEXER, U, ZZSONDABORDOLER, ZZSONDACORREDOR, ZZSONDASUPERSALVAR.
/// </summary>
public sealed class SondaCorredor
{
    private static AcadDb.Database Db => Doc.Database;
    private static AcadDb.ObjectId _eixo, _greide;
    private static readonly AcadDb.ObjectId[] _bordos = new AcadDb.ObjectId[2], _perfis = new AcadDb.ObjectId[2];

    /// <summary>Caimento por estaca do eixo (negativo = desce para o bordo): a curva da esquerda, de 100 a 163 m.</summary>
    private static readonly (double S, double Esquerda, double Direita)[] Estacas =
        { (0, -0.03, -0.03), (70, -0.03, -0.03), (90, -0.03, 0.03), (105, -0.05, 0.05), (155, -0.05, 0.05), (170, -0.03, 0.03), (190, -0.03, -0.03) };

    private static double Caimento(double s, bool direita)
    {
        double V((double S, double Esquerda, double Direita) e) => direita ? e.Direita : e.Esquerda;
        int i = Array.FindLastIndex(Estacas, e => e.S <= s);
        if (i == Estacas.Length - 1)
            return V(Estacas[i]);
        double u = (s - Estacas[i].S) / (Estacas[i + 1].S - Estacas[i].S);
        return V(Estacas[i]) + ((V(Estacas[i + 1]) - V(Estacas[i])) * u);
    }

    /// <summary>
    /// Elevacoes do bordo de 10 em 10 m contra o greide em frente mais o caimento vezes 3,5 m, com a estaca do caimento lida
    /// no eixo e no proprio bordo: a que der zero diz de quem e a estaca.
    /// </summary>
    private static void Comparar(AcadDb.Transaction tr, string quando) => Tenta("comparar " + quando, () =>
    {
        CivilDb.Alignment eixo = Abrir(tr, _eixo, false);
        CivilDb.Profile greide = (CivilDb.Profile)tr.GetObject(_greide, AcadDb.OpenMode.ForRead);
        for (int k = 0; k < 2; k++)
        {
            CivilDb.Alignment bordo = Abrir(tr, _bordos[k], false);
            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(_perfis[k], AcadDb.OpenMode.ForRead);
            List<string> linhas = new();
            double peloEixo = 0, peloBordo = 0;
            for (double x = bordo.StartingStation; x <= bordo.EndingStation; x += 10)
            {
                double e = 0, n = 0, s = 0, d = 0;
                bordo.PointLocation(x, 0, ref e, ref n);
                eixo.StationOffset(e, n, ref s, ref d);
                double z = p.ElevationAt(x), g = greide.ElevationAt(Math.Clamp(s, eixo.StartingStation + 1e-6, eixo.EndingStation - 1e-6)), i = (z - g) / Math.Abs(d);
                peloEixo = Math.Max(peloEixo, Math.Abs(i - Caimento(s, k == 1)));
                peloBordo = Math.Max(peloBordo, Math.Abs(i - Caimento(x, k == 1)));
                linhas.Add($"{N(x)}/{N(s, "0.0")}={N(i)}");
            }

            Diz($"   {quando}, {(k == 0 ? "esquerda" : "direita")} ({bordo.Name}, {N(bordo.StartingStation)} a {N(bordo.EndingStation, "0.00")}): tipo {p.ProfileType}, PVIs {Conta(p)}, maior erro com a estaca do eixo {N(peloEixo, "0.00000")}, do bordo {N(peloBordo, "0.00000")}");
            Diz("     estaca do bordo/do eixo=caimento: " + string.Join(" ", linhas));
            Tenta("OffsetParameters.Stations", () => Diz("     lista: " + string.Join(" ", p.OffsetParameters.Stations.Select(e => $"{N(e.Station, "0.00")}={N(e.Slope)}{(string.IsNullOrEmpty(e.Description) ? "" : $"\"{e.Description}\"")}")) +
                $" | pai {p.OffsetParameters.ParentProfileId.Handle} (greide {greide.Handle}), eixo {p.OffsetParameters.ParentAlignmentId.Handle} ({eixo.Handle})"));
        }
    });

    private static string Conta(CivilDb.Profile p)
    {
        try
        {
            return p.PVIs.Count.ToString();
        }
        catch (System.Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    private static List<CivilDb.Profile.OffsetProfileParametersStation> Lista(bool direita, double soma = 0) =>
        Estacas.Select(e => new CivilDb.Profile.OffsetProfileParametersStation(e.S + (e.S > 0 ? soma : 0), direita ? e.Direita : e.Esquerda, "VIARIO")).ToList();

    [CommandMethod("ZZSONDABORDO")]
    public void Bordo()
    {
        Em("Eixo, greide e bordos", tr =>
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(Db);
            _eixo = Criar(tr, "SONDA C", Caminho(60, 80));
            AcadDb.ObjectId estilo = cdoc.Styles.ProfileStyles[0], rotulos = cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles[0];
            _greide = CivilDb.Profile.CreateByLayout("GREIDE C", _eixo, Db.Clayer, estilo, rotulos);
            CivilDb.Alignment eixo = Abrir(tr, _eixo);
            CivilDb.Profile greide = (CivilDb.Profile)tr.GetObject(_greide, AcadDb.OpenMode.ForWrite);
            greide.PVIs.AddPVI(eixo.StartingStation, 100);
            greide.PVIs.AddPVI(eixo.EndingStation, 99);
            greide.PVIs.AddPVISymParabola(120, 103.6, 40);
            for (int k = 0; k < 2; k++)
            {
                _bordos[k] = CivilDb.Alignment.CreateOffsetAlignment($"BORDO {(k == 0 ? "E" : "D")}", _eixo, k == 0 ? -3.5 : 3.5, cdoc.Styles.AlignmentStyles[0]);
                _perfis[k] = greide.CreateOffsetProfileBySlope($"PERFIL {(k == 0 ? "E" : "D")}", _bordos[k], estilo, -0.03);
            }
        });
        Em("Como nasce", tr => Comparar(tr, "de fabrica"));
        Em("Lista de estacas", tr =>
        {
            for (int k = 0; k < 2; k++)
            {
                bool direita = k == 1;
                Tenta($"gravar a lista em {(direita ? "D" : "E")}", () => ((CivilDb.Profile)tr.GetObject(_perfis[direita ? 1 : 0], AcadDb.OpenMode.ForWrite)).OffsetParameters.Stations = Lista(direita));
            }
        });
        Em("Reler", tr => Comparar(tr, "com a lista"));
        Gravar("SONDA BORDO");
    }

    /// <summary>O greide muda, o eixo muda de geometria, a lista muda: o que fica de pe.</summary>
    [CommandMethod("ZZSONDABORDOMEXER")]
    public void BordoMexer()
    {
        Em("PVI do greide sobe 1 m", tr => ((CivilDb.Profile)tr.GetObject(_greide, AcadDb.OpenMode.ForWrite)).PVIs[1].Elevation += 1);
        Em("Depois do greide", tr => Comparar(tr, "greide mexido"));
        Em("Outra geometria no eixo (o que o plugin faz)", tr => Tenta("BuildEntities", () => ViarioCivil.BuildEntities(Abrir(tr, _eixo), Caminho(75, 80))));
        Em("Depois da geometria", tr => Comparar(tr, "eixo refeito"));
        Em("Lista trocada (15 m adiante) e de volta a um caimento so", tr =>
        {
            Tenta("trocar a lista em D", () => ((CivilDb.Profile)tr.GetObject(_perfis[1], AcadDb.OpenMode.ForWrite)).OffsetParameters.Stations = Lista(true, 15));
            Tenta("um caimento so em E", () => ((CivilDb.Profile)tr.GetObject(_perfis[0], AcadDb.OpenMode.ForWrite)).OffsetParameters.Stations =
                new List<CivilDb.Profile.OffsetProfileParametersStation> { new(0, -0.02, "") });
        });
        Em("Depois da troca", tr => Comparar(tr, "lista trocada"));
        Gravar("SONDA BORDO MEXER");
    }

    [CommandMethod("ZZSONDABORDOLER", CommandFlags.NoUndoMarker)]
    public void BordoLer()
    {
        Em("Ler", tr => Comparar(tr, "como esta"));
        Gravar("SONDA BORDO LER");
    }

    // ------------------------------------------------------------------
    // Corridor
    // ------------------------------------------------------------------

    private static void Parametros(CivilDb.Subassembly s)
    {
        foreach (ParamLong p in s.ParamsLong)
        {
            List<string> nomes = new();
            Tenta("enum de " + p.Key, () =>
            {
                for (uint i = 0; i < p.EnumCount(); i++)
                {
                    string nome = "", tela = "";
                    int valor = 0;
                    p.GetEnumData(i, ref nome, ref tela, ref valor);
                    nomes.Add($"{valor}={nome}/{tela}");
                }
            });
            Diz($"     long {p.Key} \"{p.DisplayName}\" = {p.Value} [{string.Join(", ", nomes)}]");
        }

        foreach (ParamDouble p in s.ParamsDouble)
            Diz($"     double {p.Key} \"{p.DisplayName}\" = {N(p.Value)}");
        foreach (ParamBool p in s.ParamsBool)
            Diz($"     bool {p.Key} \"{p.DisplayName}\" = {p.Value}");
        foreach (ParamString p in s.ParamsString)
            Diz($"     string {p.Key} \"{p.DisplayName}\" = {p.Value}");
    }

    /// <summary>Pista de catalogo dos dois lados, Corridor no eixo superelevado e o caimento que saiu em cada estaca.</summary>
    [CommandMethod("ZZSONDACORREDOR")]
    public void Corredor()
    {
        Em("Superelevacao no eixo", tr =>
        {
            CivilDb.Alignment eixo = Abrir(tr, _eixo);
            Tenta("volta a geometria de 60 m", () => ViarioCivil.BuildEntities(eixo, Caminho(60, 80)));

            // Depois de refazer a geometria a colecao vem vazia ate alguem olhar as curvas.
            _ = eixo.SuperelevationCurves.Count;
            CivilDb.SuperelevationCriticalStationCollection estacas = eixo.SuperelevationCriticalStations;
            Caimentos(estacas[0], -0.03, -0.03);
            Caimentos(estacas[estacas.Count - 1], -0.03, -0.03);
            foreach ((double s, double e, double d) in Estacas.Skip(1))
                Manual(eixo, s, e, d);
            Listar(eixo, "para o Corridor");
        });
        foreach (string classe in new[] { "Subassembly.LaneSuperelevationAOR", "Subassembly.LaneOutsideSuperMultiLayer", "Subassembly.LaneOutsideSuperWithWidening", "Subassembly.BasicLane" })
            Corredor(classe, _eixo, _greide, Caimento);
        Gravar("SONDA CORREDOR");
    }

    /// <summary>
    /// Corridor com esta pista dos dois lados e a maior diferenca entre o caimento que saiu e o do eixo (estaca, lado direito);
    /// nulo se nao deu para montar.
    /// </summary>
    internal static double? Corredor(string classe, AcadDb.ObjectId eixo, AcadDb.ObjectId greide, Func<double, bool, double> caimento)
    {
        double? pior = null;
        string nome = classe[(classe.IndexOf('.') + 1)..];
        AcadDb.ObjectId corredor = AcadDb.ObjectId.Null;
        Em(nome, tr =>
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(Db);
            AcadDb.ObjectId montagem = cdoc.AssemblyCollection.Add("MONTAGEM " + nome, CivilDb.AssemblyType.UndividedCrownedRoad, new Autodesk.AutoCAD.Geometry.Point3d(0, -100, 0));
            CivilDb.Assembly a = (CivilDb.Assembly)tr.GetObject(montagem, AcadDb.OpenMode.ForWrite);
            foreach (CivilDb.SubassemblySideType lado in new[] { CivilDb.SubassemblySideType.Left, CivilDb.SubassemblySideType.Right })
            {
                Tenta($"ImportStockSubassembly {classe} {lado}", () =>
                {
                    AcadDb.ObjectId id = cdoc.SubassemblyCollection.ImportStockSubassembly($"{nome} {lado}", classe, new Autodesk.AutoCAD.Geometry.Point3d(0, -100, 0));
                    CivilDb.Subassembly s = (CivilDb.Subassembly)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
                    Tenta("lado " + lado, () => s.Side = lado);
                    Parametros(s);

                    // O parametro que diz de qual faixa do Alignment vem o caimento: escolhe a de fora do proprio lado.
                    foreach (ParamLong p in s.ParamsLong)
                    {
                        for (uint i = 0; i < p.EnumCount(); i++)
                        {
                            string interno = "", tela = "";
                            int valor = 0;
                            p.GetEnumData(i, ref interno, ref tela, ref valor);
                            string junto = (interno + tela).Replace(" ", "");
                            if (junto.Contains($"{lado}OutsideLane", StringComparison.OrdinalIgnoreCase) || junto.Contains($"{lado}OutLane", StringComparison.OrdinalIgnoreCase) || interno == lado + "LO")
                                Tenta($"{p.Key} = {valor} ({interno}/{tela})", () => p.Value = valor);
                        }
                    }

                    a.AddSubassembly(id);
                });
            }

            Tenta("Corridor", () => corredor = cdoc.CorridorCollection.Add("CORREDOR " + nome, "LINHA " + nome, eixo, greide, "REGIAO " + nome, montagem));
        });
        if (corredor.IsNull)
            return null;
        Em("Reconstruir " + nome, tr =>
        {
            CivilDb.Corridor c = (CivilDb.Corridor)tr.GetObject(corredor, AcadDb.OpenMode.ForWrite);
            Tenta("Rebuild", c.Rebuild);
        });
        Em("Caimento que saiu: " + nome, tr =>
        {
            CivilDb.Corridor c = (CivilDb.Corridor)tr.GetObject(corredor, AcadDb.OpenMode.ForRead);
            CivilDb.Baseline linha = c.Baselines[0];
            double[] estacas = linha.SortedStations();
            Diz($"   {estacas.Length} estacas: " + string.Join(" ", estacas.Select(s => N(s, "0.0"))));
            foreach (int lado in new[] { -1, 1 })
            {
                double maior = 0;
                List<string> valores = new();
                foreach (double s in estacas)
                {
                    // Ponto mais afastado do topo: o de maior elevacao entre os do bordo.
                    List<Autodesk.AutoCAD.Geometry.Point3d> pontos = linha.GetAppliedAssemblyAtStation(s).Points.Select(p => p.StationOffsetElevationToBaseline).Where(p => p.Y * lado > 0.1).ToList();
                    if (pontos.Count == 0)
                        continue;
                    double longe = pontos.Max(p => Math.Abs(p.Y));
                    Autodesk.AutoCAD.Geometry.Point3d bordo = pontos.Where(p => Math.Abs(p.Y) > longe - 0.001).OrderByDescending(p => p.Z).First();
                    double i = bordo.Z / Math.Abs(bordo.Y);
                    maior = Math.Max(maior, Math.Abs(i - caimento(s, lado > 0)));
                    valores.Add($"{N(s, "0.0")}={N(i)}");
                }

                if (valores.Count > 0)
                    pior = Math.Max(pior ?? 0, maior);

                Diz($"   lado {(lado < 0 ? "esquerdo" : "direito")}: maior diferenca para o Alignment {N(maior, "0.00000")} | " + string.Join(" ", valores));
            }
        });
        return pior;
    }

    [CommandMethod("ZZSONDASUPERSALVAR")]
    public void Salvar()
    {
        Parte("Gravar e reabrir", () =>
        {
            string arquivo = Path.Combine(Path.GetTempPath(), "sonda-superelevacao.dwg");
            Db.SaveAs(arquivo, true, AcadDb.DwgVersion.Current, Db.SecurityParameters);
            using AcadDb.Database lado = new(false, true);
            lado.ReadDwgFile(arquivo, AcadDb.FileOpenMode.OpenForReadAndAllShare, true, "");
            lado.CloseInput(true);
            using AcadDb.Transaction tr = lado.TransactionManager.StartOpenCloseTransaction();
            foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(lado).GetAlignmentIds())
            {
                CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
                if (al.SuperelevationCriticalStations.Count > 2)
                    Listar(al, "relido do arquivo");
                foreach (AcadDb.ObjectId p in al.GetProfileIds())
                {
                    CivilDb.Profile perfil = (CivilDb.Profile)tr.GetObject(p, AcadDb.OpenMode.ForRead);
                    Tenta("lista de " + perfil.Name, () => Diz($"     {perfil.Name}: " + string.Join(" ", perfil.OffsetParameters.Stations.Select(e => $"{N(e.Station, "0.00")}={N(e.Slope)}"))));
                }
            }
        });
        Gravar("SONDA SUPERELEVACAO SALVAR");
    }
}
