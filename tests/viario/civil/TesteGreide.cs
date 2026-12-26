using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;
using static Civil3D2026Plugin.Modules.Viario.TesteSuper;
using static Civil3D2026Plugin.Modules.Viario.TesteSurface;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste sem tela do greide que acompanha o eixo: a elevacao de cada ponto da rua que continua no eixo tem de ficar a mesma
/// com o eixo puxado, encurtado, com outro raio, invertido ou com outra estaca inicial, e a vista 3D tem de mostrar, com o
/// eixo ainda sendo puxado, o greide que fica. Cada comando so mexe no eixo; quem leva o greide e o plugin, sozinho, no fim
/// dele. NAO faz parte do plugin (ver README desta pasta).
/// </summary>
public sealed class TesteGreide
{
    private static AcadDb.Database Db => Doc.Database;

    /// <summary>Elevacao do greide em pontos da rua (S = distancia do comeco do eixo), antes do ultimo comando.</summary>
    private static Dictionary<string, List<(V2 P, double S, double Z)>> _fotos = new();

    /// <summary>Pedaco da RUA S, contado como nas fotos, em que o ultimo comando pode mudar a elevacao.</summary>
    private static (double De, double Ate) _mudou;

    /// <summary>O greide que a vista 3D mostrou com o eixo ainda sendo puxado.</summary>
    private static readonly Dictionary<string, Greide> _previas = new();

    /// <summary>Estaca inicial que o usuario deu a cada alinhamento (sem nada = zero).</summary>
    private static readonly Dictionary<string, double> _inicios = new();

    /// <summary>Ruas em que o ultimo comando refez o greide de ponta a ponta (o que o plugin lancou e ninguem editou).</summary>
    private static readonly HashSet<string> _relancadas = new();

    // ------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------

    private static List<(string Rua, CivilDb.Alignment Al, CivilDb.Profile P)> Greides(AcadDb.Transaction tr) =>
        Perfis(tr).Where(x => x.Papel == ViarioCivilProfiles.RoleGrade).Select(x => (x.Al.Name, x.Al, x.P)).OrderBy(x => x.Name).ToList();

    private static Dictionary<string, List<(V2 P, double S, double Z)>> Fotografar()
    {
        using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
        return Greides(tr).ToDictionary(g => g.Rua, g =>
        {
            List<(V2, double, double)> fotos = new();
            for (double s = Math.Max(g.Al.StartingStation, g.P.StartingStation) + 0.01; s < Math.Min(g.Al.EndingStation, g.P.EndingStation); s += 1.7)
            {
                double e = 0, n = 0;
                g.Al.PointLocation(s, 0, ref e, ref n);
                fotos.Add((new V2(e, n), s - g.Al.StartingStation, g.P.ElevationAt(s)));
            }

            return fotos;
        });
    }

    private static string Pvis(CivilDb.Alignment al, CivilDb.Profile p)
    {
        List<CivilDb.ProfileEntity> curvas = p.Entities.Cast<CivilDb.ProfileEntity>().Where(e => e.EntityType != CivilDb.ProfileEntityType.Tangent).ToList();
        return $"{al.Name}, eixo {T(al.StartingStation)} a {T(al.EndingStation)}: " + string.Join(" | ", p.PVIs.Cast<CivilDb.ProfilePVI>().OrderBy(v => v.RawStation).Select(v =>
            $"{T(v.RawStation)} {T(v.Elevation)}" + (curvas.FirstOrDefault(c => c.StartStation < v.RawStation && c.EndStation > v.RawStation) is CivilDb.ProfileEntity c
                ? $" {c.EntityType} {T(v.RawStation - c.StartStation)}+{T(c.EndStation - v.RawStation)}" : "")));
    }

    /// <summary>Troca a geometria de uma rua, e so; antes, le o greide como a vista 3D faz com a rua sendo puxada.</summary>
    private static void Eixo(string rua, Func<GPath, GPath> muda)
    {
        AxisInput a = Rua(rua);
        GPath novo = muda(a.Path);
        Diz($"      {rua}: {T(a.Path.Length)} -> {T(novo.Length)} m");
        ViarioResult puxada = ViarioEngine.Compute(ViarioSync.Current(Db).Axes.Select(x => x.Key == a.Key ? x.With(novo) : x).ToList(), ViarioSync.EngineSettingsFor(Db));
        ViarioRelevoFonte fonte = new(Db);
        fonte.Conferir(ViarioStore.LoadRelevo(Db).Superficie, puxada.Axes);
        if (fonte.De(puxada.Axes.First(x => x.Key == a.Key)) is { Fonte: FonteGreide.Civil } previa)
            _previas[rua] = previa;
        Em(Db, tr => Vertices((AcadDb.Polyline)tr.GetObject(IdDe(a), AcadDb.OpenMode.ForWrite), novo));
    }

    private static AcadDb.ObjectId IdDe(AxisInput a) => Db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(a.Key, 16)), 0);

    private static GPath FimPuxado(GPath p, double metros)
    {
        Seg fim = p.Segs[^1];
        return new GPath(p.Segs.Take(p.Segs.Count - 1).Append(Seg.Line(fim.A, fim.B + (fim.TangentAt(1) * metros))));
    }

    private static GPath ComecoPuxado(GPath p, double metros) => FimPuxado(p.Reverse(), metros).Reverse();

    /// <summary>O mesmo eixo com outro raio no arco i, entre as mesmas retas.</summary>
    private static GPath OutroRaio(GPath p, int i, double raio)
    {
        Seg antes = p.Segs[i - 1], arco = p.Segs[i], depois = p.Segs[i + 1];
        V2 u = antes.TangentAt(1), v = depois.TangentAt(0);
        double ate = arco.Radius * Math.Tan(Math.Abs(arco.Sweep) / 2.0), novo = raio * Math.Tan(Math.Abs(arco.Sweep) / 2.0);
        V2 pi = arco.A + (u * ate), a = pi - (u * novo), b = pi + (v * novo);
        List<Seg> segs = p.Segs.ToList();
        (segs[i - 1], segs[i], segs[i + 1]) = (Seg.Line(antes.A, a), new Seg(a, b, arco.Bulge), Seg.Line(b, depois.B));
        return new GPath(segs);
    }

    private static void Comeca(string nome, Action acao, params string[] relancadas)
    {
        _fotos = Fotografar();
        _previas.Clear();
        _mudou = default;
        _relancadas.Clear();
        _relancadas.UnionWith(relancadas);
        Parte(nome, acao);
        Teste3D.Gravar("GREIDE " + nome.ToUpperInvariant());
    }

    // ------------------------------------------------------------------
    // Preparar
    // ------------------------------------------------------------------

    /// <summary>Depois do ZZV3UMONTAR: alinhamentos, perfis e Surface.</summary>
    [CommandMethod("ZZV3GPREPARAR")]
    public void Preparar()
    {
        ViarioSync.Initialize();
        _inicios.Clear();
        Parte("Preparar", () =>
        {
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = "TN_TESTE" }));
            Diz("      " + ViarioCivil.Sync(Doc, create: true, religar: true));
            Falou(GravarSurface());
        });
        Teste3D.Gravar("GREIDE PREPARAR");
    }

    /// <summary>
    /// O usuario edita dois greides: RUA S com tres PVIs (parabola, parabola assimetrica, parabola) e RUA R com uma curva
    /// circular. RUA T e AV M continuam com a reta que o plugin lancou.
    /// </summary>
    [CommandMethod("ZZV3GEDITAR")]
    public void Editar()
    {
        Comeca("Editar", () => Em(Db, tr =>
        {
            foreach ((string rua, CivilDb.Alignment al, CivilDb.Profile lido) in Greides(tr).Where(g => g.Rua is "RUA S" or "RUA R"))
            {
                CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(lido.ObjectId, AcadDb.OpenMode.ForWrite);
                double Reta(double s) => p.PVIs[0].Elevation + ((p.PVIs[p.PVIs.Count - 1].Elevation - p.PVIs[0].Elevation) * s / al.Length);
                if (rua == "RUA R")
                {
                    double z = Reta(55) + 0.9;
                    p.Entities.AddFreeCircularCurveByPVIAndRadius(p.PVIs.AddPVI(55, z), 700);
                    continue;
                }

                (double S, double Z)[] novas = { (60, Reta(60) + 1.4), (150, Reta(150) - 1.1), (290, Reta(290) + 1.6) };
                List<CivilDb.ProfilePVI> pvis = novas.Select(n => p.PVIs.AddPVI(n.S, n.Z)).ToList();
                p.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(pvis[0], 40);
                p.Entities.AddFreeAsymmetricParabolaByPVIAndLengths(pvis[1], 15, 25);
                p.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(pvis[2], 30);
            }
        }), "RUA S", "RUA R");
    }

    // ------------------------------------------------------------------
    // Conferir
    // ------------------------------------------------------------------

    /// <summary>
    /// Depois de cada comando: a estaca inicial e a que o usuario deu, e o greide cobre o eixo com a elevacao que cada ponto
    /// da rua tinha, como a vista 3D ja mostrava.
    /// </summary>
    [CommandMethod("ZZV3GVIU", CommandFlags.NoUndoMarker)]
    public void Viu() => Ver(cobre: true);

    /// <summary>O mesmo, com o eixo encurtado para dentro das PVIs.</summary>
    [CommandMethod("ZZV3GVIUPASSOU", CommandFlags.NoUndoMarker)]
    public void ViuPassou() => Ver(cobre: false);

    private static void Ver(bool cobre)
    {
        Parte("Viu", () =>
        {
            using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach ((string rua, CivilDb.Alignment al, CivilDb.Profile p) in Greides(tr))
                {
                    Diz("      " + Pvis(al, p));
                    bool acaba = Math.Abs(p.EndingStation - al.EndingStation) < 0.01;
                    Passo($"{rua}: greide de ponta a ponta", Math.Abs(p.StartingStation - al.StartingStation) < 0.01 && (acaba || (!cobre && p.EndingStation > al.EndingStation)),
                        $"{T(p.StartingStation)} a {T(p.EndingStation)}");
                    double inicio = _inicios.GetValueOrDefault(rua);
                    Passo($"{rua}: estaca inicial", Math.Abs(al.StartingStation - inicio) < 1e-3, $"{T(al.StartingStation)}, deveria ser {T(inicio)}");
                    int pontos = 0;
                    double pior = 0, onde = 0;
                    if (_previas.TryGetValue(rua, out Greide? previa))
                    {
                        for (double s = 0.05; s < al.Length; s += 1.3, pontos++)
                        {
                            if (Math.Abs(p.ElevationAt(al.StartingStation + s) - previa.Em(s)) is double d && d > pior)
                                (pior, onde) = (d, s);
                        }

                        Passo($"{rua}: a vista 3D ja mostrava este greide com o eixo sendo puxado", pontos > 10 && pior < 0.003, $"{pontos} pontos, maior diferenca {T(pior)} m a {T(onde)} m do comeco");
                    }

                    if (_relancadas.Contains(rua) || !_fotos.TryGetValue(rua, out List<(V2 P, double S, double Z)>? fotos))
                        continue;
                    (pontos, pior, onde) = (0, 0, 0);
                    foreach ((V2 lugar, _, double z) in fotos.Where(f => rua != "RUA S" || f.S <= _mudou.De || f.S >= _mudou.Ate))
                    {
                        double s = 0, fora = 0;
                        bool passou = false;
                        al.StationOffsetAcceptOutOfRange(lugar.X, lugar.Y, ref s, ref fora, ref passou);
                        if (passou || Math.Abs(fora) > 0.002 || s < p.StartingStation || s > p.EndingStation)
                            continue;
                        pontos++;
                        if (Math.Abs(p.ElevationAt(s) - z) is double d && d > pior)
                            (pior, onde) = (d, s);
                    }

                    Passo($"{rua}: mesma elevacao em cada ponto da rua", pontos > fotos.Count / 3 && pior < 0.002, $"{pontos} de {fotos.Count} pontos, maior diferenca {T(pior)} m na estaca {T(onde)}");
                }
            }

            Conferencia("Rede, Alignment, Profiles e Surface");
            BordosNaSurface();
        });
        Teste3D.Gravar("GREIDE VIU");
    }

    // ------------------------------------------------------------------
    // Mexer no eixo
    // ------------------------------------------------------------------

    /// <summary>Fim da RUA S 20 m adiante (a rampa segue) e o da RUA R 40 m (mais uma PVI, no terreno).</summary>
    [CommandMethod("ZZV3GCRESCER")]
    public void Crescer() => Comeca("Crescer", () =>
    {
        Eixo("RUA S", p => FimPuxado(p, 20));
        Eixo("RUA R", p => FimPuxado(p, 40));
    });

    /// <summary>Comeco da RUA S 15 m para tras, o da RUA R 10 m para dentro, e a AV M (reta do plugin) com o fim 25 m adiante.</summary>
    [CommandMethod("ZZV3GCOMECO")]
    public void Comeco() => Comeca("Comeco", () =>
    {
        Eixo("RUA S", p => ComecoPuxado(p, 15));
        Eixo("RUA R", p => ComecoPuxado(p, -10));
        Eixo("AV M", p => FimPuxado(p, 25));
    }, "AV M");

    /// <summary>
    /// Segunda curva da RUA S com R 15 no lugar de R 60: as duas pontas ficam onde estao. As PVIs dos dois lados da curva
    /// continuam no lugar delas, e a rampa que as liga, com outro comprimento, muda.
    /// </summary>
    [CommandMethod("ZZV3GRAIO")]
    public void Raio() => Comeca("Raio", () =>
    {
        GPath p = Rua("RUA S").Path;
        double de = p.SAt(3, 0), ate = p.SAt(3, 1);
        using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
        {
            (_, CivilDb.Alignment al, CivilDb.Profile greide) = Greides(tr).First(g => g.Rua == "RUA S");
            List<CivilDb.ProfileEntity> curvas = greide.Entities.Cast<CivilDb.ProfileEntity>().Where(e => e.EntityType != CivilDb.ProfileEntityType.Tangent).ToList();
            _mudou = (curvas.Select(e => e.StartStation - al.StartingStation).Where(s => s < de).Max(), curvas.Select(e => e.EndStation - al.StartingStation).Where(s => s > ate).Min());
        }

        Eixo("RUA S", x => OutroRaio(x, 3, 15));
    });

    [CommandMethod("ZZV3GINVERTER")]
    public void Inverter() => Comeca("Inverter", () =>
    {
        Guardar(_volta = "antes de inverter");
        (int quantos, _) = ViarioCommands.ReverseAxes(Doc, new[] { IdDe(Rua("RUA S")), IdDe(Rua("RUA R")), IdDe(Rua("AV M")) });
        Passo("Tres eixos invertidos", quantos == 3);
    });

    /// <summary>Comeco da RUA S cortado no meio da primeira curva vertical.</summary>
    [CommandMethod("ZZV3GCORTAR")]
    public void Cortar() => Comeca("Cortar", () =>
    {
        double corte;
        using (AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction())
        {
            CivilDb.ProfileEntity curva = Greides(tr).First(g => g.Rua == "RUA S").P.Entities.Cast<CivilDb.ProfileEntity>()
                .Where(e => e.EntityType != CivilDb.ProfileEntityType.Tangent).OrderBy(e => e.StartStation).First();
            corte = curva.StartStation + ((curva.EndStation - curva.StartStation) / 3.0);
        }

        Eixo("RUA S", p => ComecoPuxado(p, -corte));
    });

    /// <summary>Fim da RUA S encurtado para antes da ultima curva vertical.</summary>
    [CommandMethod("ZZV3GENCURTAR")]
    public void Encurtar() => Comeca("Encurtar", () => Eixo("RUA S", p => FimPuxado(p, -90)));

    [CommandMethod("ZZV3GDEVOLVER")]
    public void Devolver() => Comeca("Devolver", () => Eixo("RUA S", p => FimPuxado(p, 90)));

    /// <summary>So a estaca inicial dos alinhamentos, como nas propriedades deles: greide editado e o de duas PVIs.</summary>
    [CommandMethod("ZZV3GESTACA")]
    public void Estaca() => Comeca("Estaca", () => Em(Db, tr =>
    {
        foreach ((string rua, double estaca) in new[] { ("RUA S", 1000.0), ("RUA R", 40.0), ("RUA T", 200.0), ("AV M", 1000.0) })
        {
            CivilDb.Alignment al = Alinhamento(tr, rua);
            al.UpgradeOpen();
            al.ReferencePointStation = estaca;
            _inicios[rua] = estaca;
        }
    }));

    /// <summary>Eixo que ja comeca noutra estaca, puxado pelo comeco ate 34 cm do eixo da RUA R (na rede, ele vai ate la).</summary>
    [CommandMethod("ZZV3GCOMECOESTACA")]
    public void ComecoComEstaca() => Comeca("Comeco com estaca", () => Eixo("RUA S", p => ComecoPuxado(p, 12)));

    /// <summary>
    /// Desenho de uma versao anterior: greides sem a marca nova, um deles deixado para tras por uma estaca inicial, e a primeira
    /// coisa que acontece e puxar um eixo.
    /// </summary>
    [CommandMethod("ZZV3GANTIGO")]
    public void Antigo() => Comeca("Antigo", () =>
    {
        Em(Db, tr =>
        {
            foreach ((_, _, CivilDb.Profile lido) in Greides(tr))
            {
                List<string> marca = ViarioStore.ReadValues(lido)!;
                marca[7] = "TERRENO";
                ViarioStore.SetTag((CivilDb.Profile)tr.GetObject(lido.ObjectId, AcadDb.OpenMode.ForWrite), marca.ToArray());
            }

            CivilDb.Alignment al = Alinhamento(tr, "RUA T");
            al.UpgradeOpen();
            al.ReferencePointStation = _inicios["RUA T"] = 700.0;
        });
        Eixo("RUA S", p => FimPuxado(p, 10));
        Eixo("AV M", p => ComecoPuxado(p, 18));
    }, "AV M");

    /// <summary>Eixo de 12 trechos com coordenadas de UTM: a geometria guardada na marca do alinhamento passa de 255 letras.</summary>
    [CommandMethod("ZZV3GTEXTO")]
    public void Texto()
    {
        Parte("Texto longo", () =>
        {
            GPath longo = new(Enumerable.Range(0, 12).Select(i => Seg.Line(P(i), P(i + 1))));
            Em(Db, tr =>
            {
                AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(Db), AcadDb.OpenMode.ForWrite);
                AcadDb.Polyline pl = new();
                Vertices(pl, longo);
                ms.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ViarioStore.SetAxis(pl, ViarioStore.LoadSections(Db)[0].Id, null);
                ViarioStore.SetAxisName(tr, Db, pl, "RUA LONGA");
            });
            ViarioSync.Regenerate(Doc, quiet: true, force: true);
            Diz("      " + ViarioCivil.Sync(Doc, create: true));
            int certo = ViarioCivil.PathKey(Rua("RUA LONGA").Path).Length;
            ViarioCivil.Report r = ViarioCivil.Sync(Doc, create: false);
            Passo("Eixo que nao mudou nao e refeito", r.AxesUpdated == 0, $"{r.AxesUpdated} refeitos; marca com {Marca(Db)} letras, deveria ter {certo}");
            string arquivo = Path.Combine(Path.GetTempPath(), "viario-greide-teste.dwg");
            Db.SaveAs(arquivo, true, AcadDb.DwgVersion.Current, Db.SecurityParameters);
            using AcadDb.Database lado = new(false, true);
            lado.ReadDwgFile(arquivo, AcadDb.FileOpenMode.OpenForReadAndAllShare, true, "");
            lado.CloseInput(true);
            Passo("Marca inteira no DWG gravado", Marca(lado) == certo, $"{Marca(lado)} letras");
        });
        Teste3D.Gravar("GREIDE TEXTO");

        static V2 P(int i) => new(612345.678 + (i * 41.3), 8274512.345 + (Math.Sin(i) * 12.7));

        static int Marca(AcadDb.Database db)
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            return Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(db).GetAlignmentIds().Cast<AcadDb.ObjectId>()
                .Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead)).Where(a => a.Name == "RUA LONGA").Select(a => ViarioStore.ReadValues(a)![7].Length).First();
        }
    }
}
