using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using CivilCorridor = Autodesk.Civil.DatabaseServices.Corridor;
using AecPropData = Autodesk.Aec.PropertyData;
using AecPropDb = Autodesk.Aec.PropertyData.DatabaseServices;

using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;

/// <summary>Semi-elevada: plato abaixo da calcada (rebaixo completa a diferenca). Elevada: plato no nivel da calcada.</summary>
internal enum TravessiaTipo
{
    SemiElevada = 0,
    Elevada = 1
}

/// <summary>Forma da travessia entre rebaixos desalinhados ao longo da pista.</summary>
internal enum TravessiaForma
{
    /// <summary>Esconsa: eixo de um rebaixo ao outro, plataforma em paralelogramo.</summary>
    Obliqua = 0,
    /// <summary>Esconsa com rampas perpendiculares a pista; so a faixa inclinada.</summary>
    Mista = 1,
    /// <summary>Plato retangular perpendicular a pista cobrindo os dois rebaixos, faixa reta.</summary>
    Perpendicular = 2,
    /// <summary>Perpendicular no meio dos dois; os rebaixos vao para o mesmo eixo.</summary>
    Alinhada = 3
}

/// <summary>Parametros da travessia (lombofaixa) entre dois rebaixos.</summary>
internal sealed class TravessiaParams
{
    /// <summary>Copia rasa (todos os campos sao valores): para editar sem mexer no original.</summary>
    public TravessiaParams Copy() => (TravessiaParams)MemberwiseClone();

    public TravessiaTipo Tipo { get; set; } = TravessiaTipo.SemiElevada;

    /// <summary>Altura do plato acima da borda da pista (semi-elevada). Na elevada sai da altura do meio-fio.</summary>
    public double Altura { get; set; } = 0.12;

    /// <summary>Largura da plataforma (faixa de pedestres), no sentido dos carros.</summary>
    public double Plataforma { get; set; } = 5.00;

    /// <summary>Comprimento de cada rampa dos veiculos.</summary>
    public double Rampa { get; set; } = 1.50;

    /// <summary>Tampa de concreto sobre a sarjeta (a agua passa por baixo).</summary>
    public bool Tampa { get; set; } = true;

    public double TampaEspessura { get; set; } = 0.10;

    /// <summary>Move os rebaixos para o eixo da travessia.</summary>
    public bool Centralizar { get; set; } = true;

    /// <summary>Superficie de topo escolhida pelo usuario (nome); vazio = a de topo do corredor.</summary>
    public string Superficie { get; set; } = "";

    /// <summary>Cobertura da sarjeta na plataforma: 0 grelha metalica (padrao), 1 tampa de concreto. Tampa=false: nenhuma.</summary>
    public int Cobertura { get; set; }

    public double GrelhaEspessura { get; set; } = 0.03;

    /// <summary>Grelha: largura das barras (transversais a sarjeta e do quadro) e vao entre elas.</summary>
    public double GrelhaBarra { get; set; } = 0.02;

    public double GrelhaVao { get; set; } = 0.03;

    /// <summary>Quanto a grelha (ou a tampa) passa da plataforma em cada ponta, descendo com a rampa.</summary>
    public double GrelhaExtensao { get; set; }

    /// <summary>Quanto a grelha entra alem do pe do meio-fio (encosta/entra na face), em m.</summary>
    public double GrelhaFolgaMF { get; set; } = 0.01;

    /// <summary>
    /// Esconsa: o eixo da travessia liga o centro de um rebaixo ao do outro, inclinado em relacao a
    /// perpendicular da pista; as linhas transversais do plato (pes e topos das rampas, vigas, faixa)
    /// ficam paralelas a esse eixo (plataforma em paralelogramo). Nao: eixo perpendicular a pista.
    /// </summary>
    public bool Esconsa { get; set; }

    /// <summary>
    /// Esconsa com as rampas perpendiculares a pista (o carro sobe de frente): so a faixa fica inclinada e
    /// a plataforma cresce o desalinhamento entre os rebaixos. Nao: rampas paralelas ao eixo inclinado.
    /// </summary>
    public bool RampasPerpendiculares { get; set; }

    /// <summary>
    /// Travessia perpendicular com rebaixos desalinhados (2.166.0, pedido do Heyvid): rampas perpendiculares a pista
    /// e a faixa de pedestres tambem reta (perpendicular a pista), cobrindo os dois rebaixos; a plataforma cresce o
    /// desalinhamento. So vale com Esconsa e RampasPerpendiculares (os rebaixos ficam onde estao).
    /// </summary>
    public bool FaixaPerpendicular { get; set; }

    /// <summary>Forma com rebaixos desalinhados: Perpendicular, Obliqua, Mista (so a faixa inclinada) ou Alinhada (rebaixos no mesmo eixo).</summary>
    public TravessiaForma Forma
    {
        get => !Esconsa ? TravessiaForma.Alinhada : !RampasPerpendiculares ? TravessiaForma.Obliqua : FaixaPerpendicular ? TravessiaForma.Perpendicular : TravessiaForma.Mista;
        set
        {
            Esconsa = value != TravessiaForma.Alinhada;
            RampasPerpendiculares = value is TravessiaForma.Perpendicular or TravessiaForma.Mista;
            FaixaPerpendicular = value == TravessiaForma.Perpendicular;
        }
    }

    public string FormaTexto => Forma switch
    {
        TravessiaForma.Perpendicular => "perpendicular a pista",
        TravessiaForma.Obliqua => "obliqua",
        TravessiaForma.Mista => "obliqua com rampas perpendiculares",
        _ => "perpendicular, rebaixos no mesmo eixo"
    };

    /// <summary>Triangulos pintados na rampa (2.146.0). Nao = so a rampa (ex. saida de via de mao unica).</summary>
    public bool Triangulos { get; set; } = true;

    /// <summary>
    /// Braco de cruzamento pelos cliques (2.146.0): a borda de fora da plataforma e a reta entre os dois pontos
    /// clicados nos meios-fios (as estacas/Anchor); a plataforma vai dessa borda para dentro. Sem grelha propria
    /// (a da uniao cobre o meio-fio rebaixado em volta) e com a faixa reta nos rebaixos do braco (FaixaDe/FaixaAte).
    /// </summary>
    public bool BordaClicada { get; set; }

    /// <summary>Faixa de pedestres do braco clicado: de/ate quantos metros da borda para dentro (Ate &lt;= De: sem faixa).</summary>
    public double FaixaDe { get; set; }

    public double FaixaAte { get; set; }

    /// <summary>Vigas baldrame transversais nas duas pontas da lombofaixa (ancoragem no pavimento).</summary>
    public bool Vigas { get; set; } = true;

    public double VigaLargura { get; set; } = 0.15;

    public double VigaAltura { get; set; } = 0.30;

    /// <summary>Fracao da altura da viga abaixo do pavimento (0,5 = metade enterrada).</summary>
    public double VigaEnterrada { get; set; } = 0.5;

    /// <summary>
    /// Distancia do pe da rampa ate a face de fora da viga (0 = no pe da rampa). Negativo = no comeco da
    /// plataforma (fim da rampa), acompanhando a rampa se ela mudar: padrao escolhido pelo Heyvid em 12/11/2026.
    /// </summary>
    public double VigaRecuo { get; set; } = -1;

    /// <summary>
    /// Concreto da lombofaixa por cima da viga (o topo da viga fica pelo menos isto abaixo do topo do
    /// plato, ponto a ponto). Sem ele a viga encostava no topo e aparecia como linha laranja no IFC (13/11/2026).
    /// </summary>
    public double VigaCobrimento { get; set; } = 0.03;

    public bool VigaNaPlataforma => VigaRecuo < 0;

    public string VigaPosicaoTexto => VigaNaPlataforma ? "no comeco da plataforma" : VigaRecuo < 0.005 ? "no pe da rampa" : $"a {MFTravessia.N(VigaRecuo)} m do pe da rampa";

    public bool Grelha => Tampa && Cobertura == 0;

    /// <summary>Espessura da cobertura da sarjeta (grelha ou concreto).</summary>
    public double LidThickness => Cobertura == 0 ? GrelhaEspessura : TampaEspessura;

    public string CoberturaTexto => !Tampa ? "sem cobertura" : Cobertura == 0 ? $"grelha metalica de {MFTravessia.Cm(GrelhaEspessura)}" : $"tampa de concreto de {MFTravessia.Cm(TampaEspessura)}";

    public string TipoTexto => Tipo == TravessiaTipo.Elevada ? "elevada" : "semi-elevada";
}

/// <summary>Um ponto do meio-fio lido do corredor numa secao: borda da pista, pe do meio-fio e topo.</summary>
internal readonly record struct CurbSample(double Station, Point3d Edge, Point3d Foot, double? Top);

/// <summary>Um lado da travessia: o meio-fio (MFSARJETA/MF) de um rebaixo, lido em volta do eixo.</summary>
internal sealed class TravessiaSide
{
    public AcadDb.ObjectId CorridorId { get; init; }
    public string CorridorHandle { get; init; } = "";
    public string BaselineKey { get; init; } = "";
    public string SubassemblyName { get; init; } = "";
    public bool Left { get; init; }
    public string Label { get; init; } = "";
    public double Station { get; init; }
    public List<CurbSample> Samples { get; } = new();

    /// <summary>O meio-fio foi emendado com a curva da esquina (retorno) de outra baseline.</summary>
    public bool CurveSplice { get; set; }

    /// <summary>
    /// Direcao do eixo da via neste lado (2.151.0): o alinhamento do corredor mais perto e paralelo ao meio-fio; sem ele, a
    /// baseline do proprio meio-fio na estaca (sem a emenda da curva da esquina). Usada no braco clicado do cruzamento.
    /// </summary>
    public Vector3d? AxisDir { get; set; }

    /// <summary>De onde veio <see cref="AxisDir"/> (para o log).</summary>
    public string AxisFrom { get; set; } = "";

    /// <summary>Altura normal do meio-fio (topo - pe) nas pontas do trecho lido, fora do rebaixo.</summary>
    public double? NormalExposed
    {
        get
        {
            var ends = new List<double>();
            // So as secoes da propria baseline (as emendadas de outra baseline vem sem topo).
            foreach (CurbSample s in new[] { Samples.FirstOrDefault(x => x.Top is not null), Samples.LastOrDefault(x => x.Top is not null) })
            {
                if (s.Top is double top)
                    ends.Add(top - s.Foot.Z);
            }
            return ends.Count == 0 ? null : ends.Max();
        }
    }
}

/// <summary>Geometria calculada: grades do plato e das tampas, contornos em planta e alvos dos rebaixos.</summary>
internal sealed class TravessiaGeometry
{
    public Point3d Origin { get; init; }
    public Vector3d Along { get; init; }
    public Vector3d Across { get; init; }
    public double HalfPlatform { get; init; }
    public double Total { get; init; }

    public Point3d[,] Top { get; init; } = new Point3d[0, 0];
    public Point3d[,] Bottom { get; init; } = new Point3d[0, 0];

    public List<(Point3d[,] Top, Point3d[,] Bottom, bool SideA)> Lids { get; } = new();

    /// <summary>Vigas baldrame: grades de topo/base, ponta (-1/+1), comprimento, parte enterrada e parte dentro da lombofaixa (min/max).</summary>
    public List<(Point3d[,] Top, Point3d[,] Bottom, int Sign, double Length, double Buried, double InsideMin, double InsideMax)> Beams { get; } = new();

    public List<Point3d> EdgeA { get; } = new();
    public List<Point3d> EdgeB { get; } = new();
    public List<Point3d> FootA { get; } = new();
    public List<Point3d> FootB { get; } = new();

    /// <summary>Lado de fora da cobertura da sarjeta (pe do meio-fio + folga), uma por linha; vazio = o pe.</summary>
    public List<Point3d> LidFootA { get; } = new();
    public List<Point3d> LidFootB { get; } = new();
    public List<double> Rows { get; } = new();

    public double HeightA { get; init; }
    public double HeightB { get; init; }

    /// <summary>Altura final do meio-fio (exposto) que deixa o topo do meio-fio no nivel do plato.</summary>
    public double TargetExposedA { get; init; }
    public double TargetExposedB { get; init; }

    /// <summary>Elevacao do topo do meio-fio no eixo, onde a lombofaixa chega (cada lado).</summary>
    public double CurbTopA { get; init; }
    public double CurbTopB { get; init; }

    public double WidthAtAxis { get; init; }

    /// <summary>Esconsidade: angulo do eixo da travessia com a perpendicular a pista (graus).</summary>
    public double SkewDeg { get; init; }

    /// <summary>Eixo da faixa de pedestre (o inclinado na esconsa), meia largura da faixa no sentido dos carros e meio comprimento no eixo.</summary>
    public Vector3d FaixaAxis { get; init; }
    public double FaixaHalf { get; init; }
    public double FaixaSpan { get; init; }

    /// <summary>Posicao (t) do centro de cada rebaixo; 0 menos na esconsa com rampas perpendiculares.</summary>
    public double CenterA { get; init; }
    public double CenterB { get; init; }

    /// <summary>Faixa reta do braco clicado (2.146.0): de T0 a T1 no sentido dos carros e de S0 a S1 em FaixaAxis (perpendicular a via).</summary>
    public bool FaixaReta { get; init; }
    public double FaixaT0 { get; init; }
    public double FaixaT1 { get; init; }
    public double FaixaS0 { get; init; }
    public double FaixaS1 { get; init; }
    public double TopElevationAtCenter { get; init; }
    public string RoadSource { get; set; } = "";
    public List<string> Notes { get; } = new();

    /// <summary>
    /// Altura do plato num ponto (2.124.0): <paramref name="baseH"/> (a do rebaixo) no miolo; a ate <paramref name="band"/> de cada
    /// borda, transicao suave ate a altura da borda (topo do meio-fio). Bordas mais perto que 2 x band: as duas pesam juntas.
    /// </summary>
    internal static double EdgeBlend(double baseH, double edgeA, double distA, double edgeB, double distB, double band)
    {
        static double S(double d, double b)
        {
            double s = Math.Clamp(1.0 - (d / Math.Max(1e-6, b)), 0.0, 1.0);
            return s * s * (3.0 - (2.0 * s));
        }
        double sa = S(distA, band), sb = S(distB, band);
        if (sa + sb > 1.0)
        {
            double k = sa + sb;
            sa /= k;
            sb /= k;
        }
        return baseH + ((edgeA - baseH) * sa) + ((edgeB - baseH) * sb);
    }
    /// <summary>Topo do meio-fio menos topo da lombofaixa na borda, ao longo da plataforma (m; 2.122.0).</summary>
    public double? CurbLevelMin { get; set; }

    public double? CurbLevelMax { get; set; }
}

internal static partial class MFTravessia
{
    public const string RegApp = "C3D_MFTRAVESSIA";

    /// <summary>
    /// Mostra ou oculta a representacao das travessias em planta: todas as hachuras com o XData da
    /// travessia (plato, rampas, faixa, triangulos, uniao). Nada e apagado e os solidos 3D nao mudam.
    /// </summary>
    public static string? TravessiaAt(AcadDb.Database db, Point3d p)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        RXClass hatchClass = RXObject.GetClass(typeof(AcadDb.Hatch));
        string? found = null;
        foreach (AcadDb.ObjectId oid in ms)
        {
            if (oid.IsErased || !oid.ObjectClass.IsDerivedFrom(hatchClass) || tr.GetObject(oid, AcadDb.OpenMode.ForRead) is not AcadDb.Hatch h)
                continue;
            if (PartOf(h) is not { } part || part.Part is not ("PLANTA_PLATO" or "PLANTA_RAMPA"))
                continue;
            try
            {
                for (int i = 0; i < h.NumberOfLoops && found is null; i++)
                {
                    AcadDb.HatchLoop loop = h.GetLoopAt(i);
                    if (!loop.IsPolyline)
                        continue;
                    var pts = loop.Polyline.Cast<AcadDb.BulgeVertex>().Select(v => v.Vertex).ToList();
                    bool inside = false;
                    for (int a = 0, b = pts.Count - 1; a < pts.Count; b = a++)
                    {
                        if (((pts[a].Y > p.Y) != (pts[b].Y > p.Y)) && p.X < ((pts[b].X - pts[a].X) * (p.Y - pts[a].Y) / (pts[b].Y - pts[a].Y)) + pts[a].X)
                            inside = !inside;
                    }
                    if (inside)
                        found = part.Id;
                }
            }
            catch
            {
                // Contorno ilegivel: segue.
            }
            if (found is not null)
                break;
        }
        tr.Commit();
        return found;
    }

    /// <summary>Filtros de pecas para selecionar no desenho.</summary>
    public static readonly string[] PartFilters = { "Tudo", "Solidos", "Plato", "Grelhas", "Vigas", "Sinalizacao", "Planta" };

    public static bool MatchesFilter(string part, bool isHatch, string filter) => filter switch
    {
        "Solidos" => !isHatch,
        "Plato" => part is "PLATO" or "UNIAO_PLATO",
        "Grelhas" => !isHatch && (part.StartsWith("GRELHA", StringComparison.Ordinal) || part.StartsWith("TAMPA", StringComparison.Ordinal) || part == "UNIAO_TAMPA"),
        "Vigas" => part.StartsWith("VIGA", StringComparison.Ordinal),
        "Sinalizacao" => part.EndsWith("_3D", StringComparison.Ordinal),
        "Planta" => isHatch,
        _ => true
    };

    /// <summary>Ids de todas as travessias e unioes que tem objetos no desenho.</summary>
    public static List<string> AllIds(AcadDb.Database db)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId oid in ms)
        {
            if (!oid.IsErased && tr.GetObject(oid, AcadDb.OpenMode.ForRead) is AcadDb.Entity e && PartOf(e) is { } p)
                ids.Add(p.Id);
        }
        tr.Commit();
        return ids.ToList();
    }

    /// <summary>Objetos das travessias (ids; vazio = todas) que passam no filtro de pecas.</summary>
    public static List<AcadDb.ObjectId> Objects(AcadDb.Database db, ICollection<string>? travIds, string filter)
    {
        var ids = new List<AcadDb.ObjectId>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId oid in ms)
        {
            if (oid.IsErased || tr.GetObject(oid, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e || PartOf(e) is not { } p)
                continue;
            if (travIds is { Count: > 0 } && !travIds.Contains(p.Id))
                continue;
            if (MatchesFilter(p.Part, e is AcadDb.Hatch, filter))
                ids.Add(oid);
        }
        tr.Commit();
        return ids;
    }

    public static int SetPlanVisible(AcadDb.Database db, bool visible)
    {
        int n = 0;
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        RXClass hatchClass = RXObject.GetClass(typeof(AcadDb.Hatch));
        foreach (AcadDb.ObjectId id in ms)
        {
            if (id.IsErased || !id.ObjectClass.IsDerivedFrom(hatchClass))
                continue;
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Hatch h || h.GetXDataForApplication(RegApp) is null || h.Visible == visible)
                continue;
            h.UpgradeOpen();
            h.Visible = visible;
            n++;
        }
        tr.Commit();
        return n;
    }
    public const string Marker = "MFTRAVESSIA";
    public const string PartPlato = "PLATO";
    public const string PropertySetName = "C3D_TRAVESSIA";

    // Espessura minima do solido no pe da rampa (so para o solido fechar).
    private const double MinThickness = 0.005;
    private const double Step = 0.50;

    // ------------------------------------------------------------------
    // Leitura do meio-fio
    // ------------------------------------------------------------------

    /// <summary>
    /// Le o meio-fio do rebaixo em [from, to] da baseline: borda da pista = origem da subassembly
    /// (P1 do MFSARJETA) com a elevacao; pe do meio-fio = ponto mais longe dos links "Sarjeta";
    /// topo = ponto mais alto dos links do meio-fio ("Curb", GUIA*, MF_*). Mesmo caminho da planta do rebaixo (links + nome).
    /// </summary>
    public static TravessiaSide ReadSide(AcadDb.Database db, RebaixoInfo r, double station, double from, double to)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(r.CorridorId, AcadDb.OpenMode.ForRead) is not CivilCorridor corridor)
            throw new InvalidOperationException($"O corredor de {r.Label} nao existe mais.");
        CivilDb.Baseline baseline = FindBaseline(corridor, r.BaselineKey)
            ?? throw new InvalidOperationException($"A baseline de {r.Label} nao existe mais.");

        Point3d near = r.Path.Count > 0 ? r.Path[r.Path.Count / 2] : r.P1;
        List<CurbSample> samples = ReadSamples(tr, baseline, r.SubassemblyName, from, to, near, r.Left, r.Label);
        var side = new TravessiaSide
        {
            CorridorId = r.CorridorId,
            CorridorHandle = r.CorridorId.Handle.ToString(),
            BaselineKey = r.BaselineKey,
            SubassemblyName = r.SubassemblyName,
            Left = r.Left,
            Label = r.Label,
            Station = station
        };
        side.Samples.AddRange(samples);
        SetAxis(db, tr, baseline, side);
        tr.Commit();
        ExtendAcrossBaselines(db, side, from, to);
        return side;
    }

    /// <summary>O mesmo, pelos dados guardados na travessia (MFTRAVESSIAREFAZER).</summary>
    public static TravessiaSide ReadSide(AcadDb.Database db, AcadDb.ObjectId corridorId, string baselineKey, string subassembly,
        bool left, string label, Point3d near, double station, double from, double to)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(corridorId, AcadDb.OpenMode.ForRead) is not CivilCorridor corridor)
            throw new InvalidOperationException($"O corredor de {label} nao existe mais.");
        CivilDb.Baseline baseline = FindBaseline(corridor, baselineKey)
            ?? throw new InvalidOperationException($"A baseline de {label} nao existe mais.");
        List<CurbSample> samples = ReadSamples(tr, baseline, subassembly, from, to, near, left, label);
        var side = new TravessiaSide
        {
            CorridorId = corridorId,
            CorridorHandle = corridorId.Handle.ToString(),
            BaselineKey = baselineKey,
            SubassemblyName = subassembly,
            Left = left,
            Label = label,
            Station = station
        };
        side.Samples.AddRange(samples);
        SetAxis(db, tr, baseline, side);
        tr.Commit();
        ExtendAcrossBaselines(db, side, from, to);
        return side;
    }

    /// <summary>
    /// Eixo da via no lado (2.151.0, faixa torta no braco norte da Boaventura, 03/12/2026): a direcao do braco era medida no
    /// meio-fio 0,5 m antes e depois da estaca e, com o clique no comeco do meio-fio, pegava a curva da esquina emendada.
    /// Agora: alinhamento (baseline "AL:") de qualquer corredor que passa a ate 15 m do meio-fio, paralelo a ele (ate 25
    /// graus); sem nenhum, a baseline do proprio meio-fio na estaca.
    /// </summary>
    private static void SetAxis(AcadDb.Database db, AcadDb.Transaction tr, CivilDb.Baseline own, TravessiaSide side)
    {
        try
        {
            if (side.Samples.Count < 2)
                return;
            CurbSample here = At(side.Samples, side.Station);
            Vector3d? ownDir = BaselineDir(own, side.Station);
            if (ownDir is null)
                return;
            string ownKey = MFRebaixoCommands.GetBaselineKey(own);
            if (ownKey.StartsWith("AL:", StringComparison.OrdinalIgnoreCase))
            {
                side.AxisDir = ownDir;
                side.AxisFrom = $"baseline {own.Name} (alinhamento da via)";
                return;
            }
            Vector3d? best = null;
            string bestFrom = "";
            double bestOff = 15.0;
            foreach (AcadDb.ObjectId cid in MFRebaixoData.CorridorIds(db, tr))
            {
                if (tr.GetObject(cid, AcadDb.OpenMode.ForRead) is not CivilCorridor corridor)
                    continue;
                foreach (CivilDb.Baseline b in corridor.Baselines)
                {
                    if (!MFRebaixoCommands.GetBaselineKey(b).StartsWith("AL:", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!MFRebaixoCommands.TryGetBaselineStationOffset(tr, b, here.Edge, out double st, out double off) || Math.Abs(off) >= bestOff)
                        continue;
                    if (st < Math.Min(b.StartStation, b.EndStation) - 0.01 || st > Math.Max(b.StartStation, b.EndStation) + 0.01)
                        continue;
                    if (BaselineDir(b, st) is not Vector3d d || Math.Abs(d.DotProduct(ownDir.Value)) < Math.Cos(25.0 * Math.PI / 180.0))
                        continue;
                    best = d;
                    bestOff = Math.Abs(off);
                    bestFrom = $"alinhamento {b.Name} ({corridor.Name}) a {N(bestOff)} m";
                }
            }
            side.AxisDir = best ?? ownDir;
            side.AxisFrom = best is null ? $"baseline do meio-fio {own.Name}" : bestFrom;
        }
        catch (System.Exception ex)
        {
            PluginLog.Info("MFTRAVESSIA", $"{side.Label}: eixo da via nao lido ({ex.Message}); fica a direcao do meio-fio.");
        }
    }

    /// <summary>Direcao em planta da baseline na estaca (pontos 1 m antes e depois, dentro dela).</summary>
    private static Vector3d? BaselineDir(CivilDb.Baseline b, double station)
    {
        double lo = Math.Min(b.StartStation, b.EndStation), hi = Math.Max(b.StartStation, b.EndStation);
        double s0 = Math.Max(lo, station - 1.0), s1 = Math.Min(hi, station + 1.0);
        if (s1 - s0 < 0.05)
            return null;
        Point3d p0 = b.StationOffsetElevationToXYZ(new Point3d(s0, 0, 0)), p1 = b.StationOffsetElevationToXYZ(new Point3d(s1, 0, 0));
        Vector3d v = Flat(p1 - p0);
        return v.Length < 1e-6 ? null : v.GetNormal();
    }

    /// <summary>
    /// O meio-fio pode continuar em outra baseline (o corredor troca de baseline perto da esquina):
    /// se o trecho lido nao chega em <paramref name="from"/>/<paramref name="to"/>, emenda o meio-fio
    /// de outra baseline/corredor que comeca a menos de 1,5 m da ponta e segue para fora.
    /// </summary>
    private static void ExtendAcrossBaselines(AcadDb.Database db, TravessiaSide side, double from, double to)
    {
        List<CurbSample> own = side.Samples;
        if (own.Count < 2)
            return;
        // O trecho pedido tem 4 m de folga de cada lado (ReadSide): so emenda quando falta mais que a folga.
        bool needStart = own[0].Station > from + 3.0, needEnd = own[^1].Station < to - 3.0;
        if (!needStart && !needEnd)
            return;
        try
        {
            foreach (bool atStart in new[] { true, false })
            {
                if (atStart ? !needStart : !needEnd)
                    continue;
                CurbSample tip = atStart ? own[0] : own[^1];
                CurbSample inner = atStart ? own[1] : own[^2];
                Vector3d outward = Flat(tip.Edge - inner.Edge);
                if (outward.Length < 1e-6)
                    continue;
                outward = outward.GetNormal();
                double missing = (atStart ? own[0].Station - from : to - own[^1].Station) + 2.0;

                // Linha de outra baseline/corredor que passa a menos de 1,5 m da ponta (encostando ou
                // sobreposta). O sentido e lido no ponto mais perto da ponta (a linha inteira pode ir para
                // outro lado, como o retorno da esquina). Prefere a continuacao reta; sem ela, segue a curva
                // da esquina ate ela ficar de lado (pedido do Heyvid: a rampa acompanha a curva).
                List<CurbSample>? best = null;
                bool bestCurve = false;
                double bestD = 1.5;
                foreach (List<CurbSample> line in CurbLines(db, tip.Edge, 15.0))
                {
                    int k = Enumerable.Range(0, line.Count).OrderBy(x => Dist2d(line[x].Edge, tip.Edge)).First();
                    double d = Dist2d(line[k].Edge, tip.Edge);
                    if (d >= 1.5)
                        continue;
                    // Anda para o lado em que a linha sai da ponta para fora.
                    double fwd = k + 1 < line.Count ? Flat(line[k + 1].Edge - line[k].Edge).DotProduct(outward) : double.MinValue;
                    double back = k > 0 ? Flat(line[k - 1].Edge - line[k].Edge).DotProduct(outward) : double.MinValue;
                    int step = fwd >= back ? 1 : -1;
                    var path = new List<CurbSample>();
                    bool curve = false;
                    Point3d last = line[k].Edge;
                    for (int x = k + step; x >= 0 && x < line.Count; x += step)
                    {
                        CurbSample s = line[x];
                        Vector3d tan = Flat(s.Edge - last);
                        if (tan.Length > 1e-6)
                        {
                            double dot = tan.GetNormal().DotProduct(outward);
                            if (dot < 0.6)
                                break; // a curva ja virou mais de ~50 graus (meio-fio da rua transversal): para ai
                            if (dot < 0.9)
                                curve = true;
                        }
                        last = s.Edge;
                        if (Flat(s.Edge - tip.Edge).DotProduct(outward) > 0.05)
                            path.Add(s);
                    }
                    if (path.Count < 2 || Dist2d(path[0].Edge, tip.Edge) > 2.0)
                        continue;
                    // Reta ganha da curva; entre iguais, a mais perto.
                    if (best is not null && curve && !bestCurve)
                        continue;
                    if (best is not null && curve == bestCurve && d >= bestD)
                        continue;
                    bestD = d;
                    best = path;
                    bestCurve = curve;
                }
                if (best is null)
                    continue;
                if (bestCurve)
                    side.CurveSplice = true;

                var add = new List<CurbSample>();
                double run = 0;
                Point3d prev = tip.Edge;
                foreach (CurbSample s in best)
                {
                    run += Dist2d(prev, s.Edge);
                    prev = s.Edge;
                    double st = atStart ? tip.Station - run : tip.Station + run;
                    add.Add(new CurbSample(st, s.Edge, s.Foot, null));
                    if (run > missing)
                        break;
                }
                double zStep = add[0].Edge.Z - tip.Edge.Z, gap = Dist2d(add[0].Edge, tip.Edge);                if (atStart)
                {
                    add.Reverse();
                    own.InsertRange(0, add.Where(s => s.Station < own[0].Station - 1e-5));
                }
                else
                {
                    own.AddRange(add.Where(s => s.Station > own[^1].Station + 1e-5));
                }
                PluginLog.Info("MFTRAVESSIA", $"{side.Label}: meio-fio emendado com outra baseline ({(bestCurve ? "curva da esquina" : "reta")}) na {(atStart ? "ponta de tras" : "ponta da frente")} ({add.Count} secoes, {N(run)} m; distancia ate a outra linha {N(bestD)} m, diferenca de elevacao na emenda {Cm(zStep)} em {N(gap)} m).");
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("MFTRAVESSIA", $"{side.Label}: meio-fio de outra baseline nao emendado: {ex.Message}");
        }
    }

    private static List<CurbSample> ReadSamples(AcadDb.Transaction tr, CivilDb.Baseline baseline, string subassemblyName,
        double from, double to, Point3d near, bool? left = null, string label = "")
    {
        const double eps = 0.0005;
        var byName = new Dictionary<AcadDb.ObjectId, List<CurbSample>>();
        var anyMf = new Dictionary<AcadDb.ObjectId, List<CurbSample>>();
        var sideOf = new Dictionary<AcadDb.ObjectId, int>();
        var kind = new Dictionary<AcadDb.ObjectId, int>(); // 0 = nao e MF, 1 = MF com o nome, 2 = outro MF

        foreach (CivilDb.BaselineRegion region in baseline.BaselineRegions)
        {
            if (Math.Max(region.StartStation, region.EndStation) < from - eps || Math.Min(region.StartStation, region.EndStation) > to + eps)
                continue;
            foreach (CivilDb.AppliedAssembly aa in region.AppliedAssemblies)
            {
                foreach (CivilDb.AppliedSubassembly asa in aa.GetAppliedSubassemblies())
                {
                    Point3d origin;
                    try
                    {
                        origin = asa.OriginStationOffsetElevationToBaseline;
                    }
                    catch
                    {
                        continue;
                    }
                    if (origin.X < from - eps || origin.X > to + eps)
                        break;

                    AcadDb.ObjectId said = asa.SubassemblyId;
                    if (!kind.TryGetValue(said, out int k))
                    {
                        k = 0;
                        try
                        {
                            if (tr.GetObject(said, AcadDb.OpenMode.ForRead) is CivilDb.Subassembly sa && MFRebaixoCommands.IsMfSubassemblyPublic(sa))
                            {
                                k = sa.Name.Equals(subassemblyName, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                                if (sa.HasSide)
                                    sideOf[said] = sa.Side == CivilDb.SubassemblySideType.Left ? -1 : 1;
                            }
                        }
                        catch
                        {
                            // Subassembly apagada.
                        }
                        kind[said] = k;
                    }
                    if (k == 0)
                        continue;

                    double o0 = origin.Y;
                    if (!sideOf.ContainsKey(said))
                        sideOf[said] = o0 < 0 ? -1 : 1; // peca sem lado: pelo sinal do offset
                    double? footOff = null, footElev = null, top = null;
                    foreach (CivilDb.CalculatedLink link in asa.Links)
                    {
                        bool isCurb = false, isGutter = false;
                        foreach (string code in link.CorridorCodes)
                        {
                            if (string.IsNullOrWhiteSpace(code)) continue;
                            // MFSARJETA: o meio-fio vem com GUIA / MF_T30, sem "Curb" (mesma regra do painel).
                            if (code.Equals("Curb", StringComparison.OrdinalIgnoreCase)
                                || code.StartsWith("GUIA", StringComparison.OrdinalIgnoreCase)
                                || code.StartsWith("MF_", StringComparison.OrdinalIgnoreCase)) isCurb = true;
                            else if (code.Equals("Sarjeta", StringComparison.OrdinalIgnoreCase)) isGutter = true;
                        }
                        if (!isCurb && !isGutter)
                            continue;
                        foreach (CivilDb.CalculatedPoint cp in link.CalculatedPoints)
                        {
                            Point3d soe = cp.StationOffsetElevationToBaseline;
                            if (isGutter && (footOff is null || Math.Abs(soe.Y - o0) > Math.Abs(footOff.Value - o0)))
                            {
                                footOff = soe.Y;
                                footElev = soe.Z;
                            }
                            if (isCurb && (top is null || soe.Z > top.Value))
                                top = soe.Z;
                        }
                    }

                    try
                    {
                        // A elevacao dos pontos do corredor e relativa ao perfil da baseline; o XYZ
                        // devolvido pela baseline ja vem com a elevacao absoluta (licao do 1.13.2).
                        Point3d edge = baseline.StationOffsetElevationToXYZ(new Point3d(origin.X, o0, origin.Z));
                        double profile = edge.Z - origin.Z;
                        Point3d foot = edge;
                        if (footOff is double fo && footElev is double fz)
                            foot = baseline.StationOffsetElevationToXYZ(new Point3d(origin.X, fo, fz));
                        double? topAbs = top is double tv ? tv + profile : null;
                        var target = k == 1 ? byName : anyMf;
                        if (!target.TryGetValue(said, out var list))
                            target[said] = list = new List<CurbSample>();
                        list.Add(new CurbSample(origin.X, edge, foot, topAbs));
                    }
                    catch
                    {
                        // Estaca fora da baseline.
                    }
                }
            }
        }

        // Pelo nome; sem ele, o MF mais perto do rebaixo. Cada region tem a propria peca (outro id):
        // as pecas com o mesmo nome na mesma baseline sao o mesmo meio-fio e sao juntadas (a lombofaixa
        // passa de uma region para a outra; antes ficava so a de uma region).
        // 2.148.0: secao tipica com a MESMA peca dos dois lados da baseline (MFSARJETA da Boaventura, R07/R08 do
        // cruzamento de 03/12/2026): fica so o lado do meio-fio mais perto do rebaixo/clique. Antes os dois lados eram
        // juntados como se fossem um meio-fio so e os dois lados da travessia caiam no mesmo (plato sem largura).
        var named = byName.Where(kv => kv.Value.Count > 0).ToList();
        if (named.Select(kv => sideOf[kv.Key]).Distinct().Count() > 1)
        {
            int nearSide = sideOf[named.OrderBy(kv => kv.Value.Min(s => Dist2d(s.Edge, near))).First().Key];
            if (left is bool lw && (lw ? -1 : 1) != nearSide)
                PluginLog.Aviso("MFTRAVESSIA", $"{label}: o lado gravado ({(lw ? "esquerdo" : "direito")}) nao e o do meio-fio mais perto; usado o mais perto ({(nearSide < 0 ? "esquerdo" : "direito")}).");
            foreach (AcadDb.ObjectId other in byName.Keys.Where(x => sideOf[x] != nearSide).ToList())
                byName.Remove(other);
            PluginLog.Info("MFTRAVESSIA", $"{label}: peca {subassemblyName} dos dois lados da baseline; usado so o lado {(nearSide < 0 ? "esquerdo" : "direito")}.");
        }
        List<CurbSample>? best;
        if (byName.Values.Count(x => x.Count > 0) > 1)
        {
            best = byName.Values.SelectMany(x => x).ToList();
            List<CurbSample> sorted = best.OrderBy(x => x.Station).ToList();
            int bridges = 0;
            double maxJump = 0;
            foreach (List<CurbSample> part in byName.Values.Where(x => x.Count > 0))
            {
                // Ponte: a ponta de uma peca ate o ponto seguinte de outra peca.
                CurbSample end = part.OrderBy(x => x.Station).Last();
                CurbSample? next = sorted.Where(x => x.Station > end.Station + 1e-5 && !part.Contains(x)).Select(x => (CurbSample?)x).FirstOrDefault();
                if (next is CurbSample nx && nx.Station - end.Station < 3.0)
                {
                    bridges++;
                    maxJump = Math.Max(maxJump, Dist2d(nx.Edge, end.Edge));
                }
            }
            PluginLog.Info("MFTRAVESSIA", $"Meio-fio {subassemblyName}: {byName.Count} trecho(s) de regions diferentes juntados ({bridges} ponte(s), maior distancia entre pontas {maxJump:0.000} m).");
        }
        else
        {
            best = Closest(byName.Values, near) ?? Closest(anyMf.Values, near);
        }
        if (best is null || best.Count < 2)
            return new List<CurbSample>();
        var clean = new List<CurbSample>();
        foreach (CurbSample s in best.OrderBy(x => x.Station))
        {
            if (clean.Count == 0 || s.Station - clean[^1].Station > 1e-5)
                clean.Add(s);
        }
        return clean;
    }

    private static List<CurbSample>? Closest(IEnumerable<List<CurbSample>> lists, Point3d near)
    {
        List<CurbSample>? best = null;
        double bestD = double.MaxValue;
        foreach (List<CurbSample> list in lists)
        {
            if (list.Count < 2)
                continue;
            double d = list.Min(s => Dist2d(s.Edge, near));
            if (d < bestD)
            {
                bestD = d;
                best = list;
            }
        }
        return best;
    }

    private static CivilDb.Baseline? FindBaseline(CivilCorridor corridor, string key)
    {
        foreach (CivilDb.Baseline b in corridor.Baselines)
        {
            if (MFRebaixoCommands.GetBaselineKey(b) == key)
                return b;
        }
        return null;
    }

    // ------------------------------------------------------------------
    // Superficie da pista
    // ------------------------------------------------------------------

    /// <summary>
    /// Elevacao da pista entre as duas bordas: a superficie do corredor mais alta que responde no
    /// ponto (a "Top"); sem superficie, null (o chamador usa a reta entre as bordas).
    /// </summary>
    public static Func<double, double, double?> RoadSurface(AcadDb.Database db, IEnumerable<AcadDb.ObjectId> corridorIds, out string description)
    {
        var surfaces = new List<(AcadDb.ObjectId Id, string Name)>();
        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (AcadDb.ObjectId cid in corridorIds.Distinct())
            {
                if (tr.GetObject(cid, AcadDb.OpenMode.ForRead) is not CivilCorridor corridor)
                    continue;
                try
                {
                    foreach (CivilDb.CorridorSurface cs in corridor.CorridorSurfaces)
                    {
                        try
                        {
                            if (!cs.SurfaceId.IsNull && !cs.SurfaceId.IsErased)
                                surfaces.Add((cs.SurfaceId, cs.Name));
                        }
                        catch
                        {
                            // Superficie sem objeto.
                        }
                    }
                }
                catch
                {
                    // Corredor sem superficies.
                }
            }
            tr.Commit();
        }

        // Superficie de topo do corredor (nome com TOP/TOPO), para acompanhar o pavimento; sem ela, todas.
        var tops = surfaces.Where(s => s.Name.Contains("TOP", StringComparison.OrdinalIgnoreCase)).ToList();
        if (tops.Count > 0)
            surfaces = tops;

        description = surfaces.Count == 0
            ? "sem superficie no corredor: pista em linha reta entre as bordas"
            : "superficie(s) do corredor: " + string.Join(", ", surfaces.Select(s => s.Name));
        if (surfaces.Count == 0)
            return (_, _) => null;

        return (x, y) =>
        {
            double? best = null;
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            foreach ((AcadDb.ObjectId id, _) in surfaces)
            {
                try
                {
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Surface s)
                    {
                        double z = s.FindElevationAtXY(x, y);
                        if (!double.IsNaN(z) && (best is null || z > best.Value))
                            best = z;
                    }
                }
                catch
                {
                    // Fora da superficie.
                }
            }
            tr.Commit();
            return best;
        };
    }

    // ------------------------------------------------------------------
    // Geometria
    // ------------------------------------------------------------------

    /// <summary>
    /// Plato da travessia entre o lado A e o lado B, perpendicular a pista no eixo que passa pelos
    /// dois rebaixos. Linhas no sentido dos carros (t) a cada 0,5 m; em cada linha, de borda a borda
    /// da pista (s) a cada 0,5 m. Topo = pista + altura (na rampa, cresce em linha reta de 0 ate a altura).
    /// </summary>
    public static TravessiaGeometry Build(TravessiaSide a, TravessiaSide b, TravessiaParams p,
        Func<double, double, double?> roadZ, double? normalA, double? normalB, double? finalA = null, double? finalB = null,
        int outerSign = 0, Point3d? unionCenter = null, (double S1, double S2)? lowA = null, (double S1, double S2)? lowB = null)
    {
        if (a.Samples.Count < 2)
            throw new InvalidOperationException($"Nao deu para ler o meio-fio de {a.Label} no corredor (Rebuild no corredor e tente de novo).");
        if (b.Samples.Count < 2)
            throw new InvalidOperationException($"Nao deu para ler o meio-fio de {b.Label} no corredor (Rebuild no corredor e tente de novo).");
        // Sem recusas (pedido do Heyvid): so o minimo para o solido fechar, com aviso.
        var early = new List<string>();
        if (p.Plataforma < 0.10)
        {
            early.Add($"AVISO: plataforma de {N(p.Plataforma)} m e pequena demais para o solido; usada 0,10 m.");
            p.Plataforma = 0.10;
        }
        if (p.Rampa < 0.01)
        {
            early.Add($"AVISO: rampa de {N(p.Rampa)} m; usada 0,01 m (degrau).");
            p.Rampa = 0.01;
        }

        CurbSample ca = At(a.Samples, a.Station);
        CurbSample cb = At(b.Samples, b.Station);

        Vector3d dirA = Flat(At(a.Samples, a.Station + 0.5).Edge - At(a.Samples, a.Station - 0.5).Edge);
        Vector3d dirB = Flat(At(b.Samples, b.Station + 0.5).Edge - At(b.Samples, b.Station - 0.5).Edge);
        if (dirA.Length < 1e-6 || dirB.Length < 1e-6)
            throw new InvalidOperationException("Nao deu para achar a direcao da pista nos rebaixos.");
        dirA = dirA.GetNormal();
        dirB = dirB.GetNormal();
        if (dirA.DotProduct(dirB) < 0)
            dirB = dirB.Negate();
        Vector3d along = (dirA + dirB).GetNormal();
        // Braco clicado (2.151.0): direcao do eixo da via (alinhamento), nao a do meio-fio na estaca do clique, que pega a
        // curva da esquina quando o clique cai no comeco do meio-fio (faixa torta ~15 graus no braco norte da Boaventura).
        if (p.BordaClicada && a.AxisDir is Vector3d xa && b.AxisDir is Vector3d xb)
        {
            Vector3d ua = Flat(xa).GetNormal(), ub = Flat(xb).GetNormal();
            if (ua.DotProduct(ub) < 0)
                ub = ub.Negate();
            Vector3d road = (ua + ub).GetNormal();
            if (road.DotProduct(along) < 0)
                road = road.Negate();
            double turn = Math.Acos(Math.Clamp(road.DotProduct(along), -1, 1)) * 180.0 / Math.PI;
            PluginLog.Info("MFTRAVESSIA", $"{a.Label}-{b.Label}: direcao do braco pelo eixo da via ({a.AxisFrom}; {b.AxisFrom}); diferenca para a do meio-fio no clique {turn:0.0} graus.");
            along = road;
        }
        Vector3d across = new Vector3d(-along.Y, along.X, 0);
        Vector3d ab = Flat(cb.Edge - ca.Edge);
        if (across.DotProduct(ab) < 0)
            across = across.Negate();
        Vector3d perpendicular = across;
        bool perp = p.Esconsa && p.RampasPerpendiculares && ab.Length > 0.05;
        if (p.Esconsa && ab.Length > 0.05 && !perp)
            across = ab.GetNormal(); // esconsa: linhas transversais paralelas ao eixo entre os dois rebaixos
        // Perpendicular (2.166.0): faixa reta, perpendicular a pista, cobrindo a plataforma que contem os dois rebaixos.
        bool faixaPerp = perp && p.FaixaPerpendicular;
        Vector3d faixaAxis = p.Esconsa && ab.Length > 0.05 && !faixaPerp ? ab.GetNormal() : across;
        if (ab.Length < 0.05)
            throw new InvalidOperationException($"{a.Label} e {b.Label} estao no mesmo lugar: nao ha largura para o plato.");
        if (ab.Length < 1.0)
            early.Add($"AVISO: {a.Label} e {b.Label} estao a {N(ab.Length)} m um do outro.");
        if (Math.Abs(ab.GetNormal().DotProduct(perpendicular)) < 0.5)
            early.Add($"AVISO: {a.Label} e {b.Label} quase no mesmo lado da pista: a travessia fica muito inclinada.");
        double skewDeg = Math.Acos(Math.Clamp(Math.Abs(faixaAxis.DotProduct(perpendicular)), 0, 1)) * 180.0 / Math.PI;

        Point3d origin = new((ca.Edge.X + cb.Edge.X) / 2.0, (ca.Edge.Y + cb.Edge.Y) / 2.0, 0);
        double half = p.Plataforma / 2.0;
        // Braco pelos cliques (2.146.0): a reta entre os dois pontos clicados e a borda de fora da plataforma
        // (comeco da rampa dos carros); a plataforma vai dela para dentro do cruzamento.
        int clickSign = 0;
        if (p.BordaClicada)
        {
            clickSign = outerSign != 0 ? Math.Sign(outerSign)
                : unionCenter is Point3d uc0 ? (Flat(origin - uc0).DotProduct(along) >= 0 ? 1 : -1)
                : 0; // fora de uniao (separado): travessia comum centrada na reta clicada
            origin -= along * (clickSign * half);
        }
        double halfOrig = half, tA0 = 0, tB0 = 0;
        if (perp)
        {
            // Rampas perpendiculares: a plataforma cresce para conter a faixa inclinada inteira.
            tA0 = Flat(ca.Edge - origin).DotProduct(along);
            tB0 = Flat(cb.Edge - origin).DotProduct(along);
            half += Math.Abs(tB0 - tA0) / 2.0;
        }
        double total = half + p.Rampa;

        List<double> rows = Stations(-total, -half);
        rows.AddRange(Stations(-half, half).Skip(1));
        rows.AddRange(Stations(half, total).Skip(1));

        var ea = new List<Point3d>();
        var eb = new List<Point3d>();
        var fa = new List<Point3d>();
        var fb = new List<Point3d>();
        List<Point3d> lineA = a.Samples.Select(s => s.Edge).ToList();
        List<Point3d> lineB = b.Samples.Select(s => s.Edge).ToList();
        List<Point3d> footA = a.Samples.Select(s => s.Foot).ToList();
        List<Point3d> footB = b.Samples.Select(s => s.Foot).ToList();
        int mouth = 0, tamed = 0;
        // Braco de cruzamento (2.145.1): o lado de dentro fica sob o plato da uniao, limitado pelo meio-fio; uma
        // fileira sem meio-fio ali nao impede o braco (teste do Heyvid em 03/12/2026, R01xR06 esconsa na esquina).
        int inSign = 0;
        if (clickSign != 0)
            inSign = clickSign;
        else if (unionCenter is Point3d uc)
            inSign = Flat(origin - uc).DotProduct(along) >= 0 ? 1 : -1;
        else if (outerSign != 0)
            inSign = outerSign;
        var rawA = new Point3d?[rows.Count];
        var rawB = new Point3d?[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            Point3d basePt = origin + (along * rows[i]);
            // Depois da curva da esquina (boca da rua transversal) a borda e o prolongamento do
            // alinhamento do meio-fio: a rampa nao invade a transversal alem dele.
            rawA[i] = Cross(lineA, basePt, across) ?? Alignment(a, basePt, across, ref mouth);
            rawB[i] = Cross(lineB, basePt, across) ?? Alignment(b, basePt, across, ref mouth);
            if (inSign == 0 && rawA[i] is null)
                throw new InvalidOperationException(OutOfCurb(a, total));
            if (inSign == 0 && rawB[i] is null)
                throw new InvalidOperationException(OutOfCurb(b, total));
        }
        if (inSign != 0)
        {
            foreach ((Point3d?[] raw, TravessiaSide side) in new[] { (rawA, a), (rawB, b) })
            {
                List<int> ok = Enumerable.Range(0, rows.Count).Where(i => raw[i] is not null).ToList();
                if (ok.Count == 0)
                    throw new InvalidOperationException(OutOfCurb(side, total));
                int inner = 0, outer = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (raw[i] is not null)
                        continue;
                    // Segue reto (no sentido da pista) a partir da fileira mais perto que achou o meio-fio.
                    int k = ok.OrderBy(j => Math.Abs(rows[j] - rows[i])).First();
                    Point3d q = raw[k]!.Value + (along * (rows[i] - rows[k]));
                    raw[i] = q;
                    if (inSign * rows[i] >= half - 1e-6)
                        outer++;
                    else
                        inner++;
                }
                if (outer > 0)
                    early.Add($"AVISO {side.Label}: do lado de fora do cruzamento faltou meio-fio em {outer} fileira(s) da rampa/plataforma; a borda seguiu reta no sentido da pista (confira a rampa ali).");
                if (inner > 0)
                    PluginLog.Info("MFTRAVESSIA", $"{side.Label}: {inner} fileira(s) do lado de dentro sem meio-fio (ficam sob o plato do cruzamento); borda seguiu reta.");
            }
        }
        for (int i = 0; i < rows.Count; i++)
        {
            Point3d basePt = origin + (along * rows[i]);
            // Na curva da esquina a borda nao se afasta mais de 1 m do alinhamento do meio-fio: sem isso a
            // rampa virava uma cunha para dentro do cruzamento (teste do Heyvid, 12/11/2026).
            Point3d pa = Tame(a, basePt, across, rawA[i]!.Value, ref tamed);
            Point3d pb = Tame(b, basePt, across, rawB[i]!.Value, ref tamed);
            ea.Add(pa);
            eb.Add(pb);
            fa.Add(Cross(footA, basePt, across) ?? pa);
            fb.Add(Cross(footB, basePt, across) ?? pb);
        }

        // Faixa reta do braco clicado: retangulo alinhado com a via, no trecho dos rebaixos, de meio-fio a meio-fio.
        bool faixaReta = false;
        double fT0 = 0, fT1 = 0, fS0 = 0, fS1 = 0;
        if (clickSign != 0 && p.FaixaAte > p.FaixaDe + 0.05)
        {
            double border = clickSign * half;
            double t1 = border - (clickSign * p.FaixaDe), t2 = border - (clickSign * p.FaixaAte);
            fT0 = Math.Min(t1, t2);
            fT1 = Math.Max(t1, t2);
            // De meio-fio a meio-fio: o que cabe nas duas pontas e no meio (meio-fio torto nao deixa listra para fora).
            fS0 = double.MinValue;
            fS1 = double.MaxValue;
            foreach (double tq in new[] { fT0, (fT0 + fT1) / 2.0, fT1 })
            {
                Point3d bp = origin + (along * tq);
                int kr = Enumerable.Range(0, rows.Count).OrderBy(i => Math.Abs(rows[i] - tq)).First();
                Point3d qa = Cross(lineA, bp, perpendicular) ?? ea[kr];
                Point3d qb = Cross(lineB, bp, perpendicular) ?? eb[kr];
                double sa = Flat(qa - bp).DotProduct(perpendicular), sb = Flat(qb - bp).DotProduct(perpendicular);
                fS0 = Math.Max(fS0, Math.Min(sa, sb));
                fS1 = Math.Min(fS1, Math.Max(sa, sb));
            }
            faixaReta = fS1 - fS0 > 1.0;
        }

        int mid = rows.IndexOf(rows.OrderBy(x => Math.Abs(x)).First());
        Point3d ea0 = ea[mid], eb0 = eb[mid], fa0 = fa[mid], fb0 = fb[mid];

        // Altura do plato acima da borda da pista em cada lado.
        double ha, hb;
        if (p.Tipo == TravessiaTipo.Elevada)
        {
            double na = normalA ?? a.NormalExposed ?? p.Altura;
            double nb = normalB ?? b.NormalExposed ?? p.Altura;
            if ((normalA ?? a.NormalExposed) is null || (normalB ?? b.NormalExposed) is null)
                early.Add($"AVISO: altura do meio-fio nao lida; usada a altura {Cm(p.Altura)}.");
            ha = na;
            hb = nb;
        }
        else
        {
            // Semi-elevada (12/11/2026): a lombofaixa chega no topo do meio-fio = fundo da sarjeta +
            // altura livre final do rebaixo (o MFREBAIXO mede assim); pode diferir entre os lados.
            ha = finalA ?? p.Altura;
            hb = finalB ?? p.Altura;
        }

        // Altura do plato sobre a borda da pista LINHA A LINHA: o topo do meio-fio (fundo da sarjeta +
        // altura livre) nao anda paralelo a borda da pista; com uma altura so por lado a lombofaixa
        // descolava ate 14 cm do meio-fio na ponta da plataforma (conferencia de 12/11/2026).
        var hA = new double[rows.Count];
        var hB = new double[rows.Count];
        int lowRows = 0;
        int First(Func<double, bool> ok) => Enumerable.Range(0, rows.Count).First(i => ok(rows[i]));
        int platLo = First(t0 => t0 >= -half - 1e-6), platHi = Enumerable.Range(0, rows.Count).Last(i => rows[i] <= half + 1e-6);
        for (int i = 0; i < rows.Count; i++)
        {
            int k = Math.Clamp(i, platLo, platHi); // na rampa vale a altura da ponta da plataforma
            hA[i] = fa[k].Z + ha - ea[k].Z;
            hB[i] = fb[k].Z + hb - eb[k].Z;
            if (hA[i] < 0.005 || hB[i] < 0.005)
                lowRows++;
            hA[i] = Math.Max(hA[i], 0.005);
            hB[i] = Math.Max(hB[i], 0.005);
        }
        if (lowRows > 0)
            early.Add($"AVISO: em {lowRows} linha(s) o topo do meio-fio fica abaixo da pista; plato com 0,5 cm ali.");
        double finalExposedA = ha, finalExposedB = hb;
        ha = hA[mid];
        hb = hB[mid];

        int cols = Math.Max(3, (int)Math.Ceiling(Dist2d(ea0, eb0) / Step) + 1);
        double band = Math.Max(0.05, MFRebaixoSettingsStore.Load().TravessiaFaixaTransicao);
        var top = new Point3d[rows.Count, cols];
        var bottom = new Point3d[rows.Count, cols];
        int fromSurface = 0, linear = 0;
        double maxDev = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            double t = Math.Abs(rows[i]);
            double f = t <= half + 1e-6 ? 1.0 : Math.Max(0.0, (total - t) / p.Rampa);
            double widthI = Dist2d(ea[i], eb[i]);
            for (int j = 0; j < cols; j++)
            {
                double w = j / (double)(cols - 1);
                double x = ea[i].X + ((eb[i].X - ea[i].X) * w);
                double y = ea[i].Y + ((eb[i].Y - ea[i].Y) * w);
                double zLine = ea[i].Z + ((eb[i].Z - ea[i].Z) * w);
                double z = zLine;
                if (j > 0 && j < cols - 1)
                {
                    // Na divisa de regions a superficie pode ter um buraco: tenta os vizinhos (0,3 m) antes da reta.
                    double? zs = roadZ(x, y) ?? NearZ(roadZ, x, y, along, across);
                    if (zs is double v && Math.Abs(v - zLine) < 0.60)
                    {
                        z = v;
                        fromSurface++;
                        maxDev = Math.Max(maxDev, Math.Abs(v - zLine));
                    }
                    else
                    {
                        linear++;
                    }
                }
                // 2.124.0 (Heyvid: "segue a superficie, com a mesma altura do rebaixo ... ou seja, fica paralela"): no miolo
                // a altura da lombofaixa sobre a superficie; so a faixa junto de cada borda vai ate o topo do meio-fio.
                // 2.125.1: de volta a ir de um meio-fio ao outro (a 2.124.0 punha 12 cm sobre a pista no meio e a faixa de 1 m
                // junto do meio-fio, que fica so ~5-9 cm acima da pista, fazia um "travesseiro"; retorno do Heyvid em 17/11/2026).
                double h = hA[i] + ((hB[i] - hA[i]) * w);
                bottom[i, j] = new Point3d(x, y, z);
                top[i, j] = new Point3d(x, y, z + Math.Max(h * f, MinThickness));
            }
        }

        TravessiaGeometry result = new()
        {
            Origin = origin,
            Along = along,
            Across = across,
            HalfPlatform = half,
            Total = total,
            Top = top,
            Bottom = bottom,
            HeightA = ha,
            HeightB = hb,
            TargetExposedA = finalExposedA,
            TargetExposedB = finalExposedB,
            CurbTopA = ea0.Z + ha,
            CurbTopB = eb0.Z + hb,
            WidthAtAxis = Dist2d(ea0, eb0),
            SkewDeg = skewDeg,
            FaixaAxis = faixaReta ? perpendicular : faixaAxis,
            FaixaHalf = faixaPerp ? half : halfOrig,
            FaixaSpan = Dist2d(ca.Edge, cb.Edge) / 2.0,
            CenterA = tA0,
            CenterB = tB0,
            FaixaReta = faixaReta,
            FaixaT0 = fT0,
            FaixaT1 = fT1,
            FaixaS0 = fS0,
            FaixaS1 = fS1,
            TopElevationAtCenter = top[mid, cols / 2].Z,
            RoadSource = fromSurface > 0
                ? $"pista pela superficie do corredor ({fromSurface} pontos; maior diferenca para a reta entre as bordas {Cm(maxDev)})"
                : "pista em linha reta entre as bordas (sem superficie do corredor no local)"
        };
        result.Notes.AddRange(early);
        var level = new List<(double Min, double Max)>();
        // Braco clicado: a borda com o meio-fio e conferida pela uniao (o plato dela e que encosta no meio-fio).
        if (clickSign == 0)
        {
            result.Notes.AddRange(CurbCheck(a, rows, ea, hA, half, p, tA0, halfOrig, level));
            result.Notes.AddRange(CurbCheck(b, rows, eb, hB, half, p, tB0, halfOrig, level));
        }
        if (level.Count > 0)
        {
            result.CurbLevelMin = level.Min(x => x.Min);
            result.CurbLevelMax = level.Max(x => x.Max);
        }
        result.Rows.AddRange(rows);
        result.EdgeA.AddRange(ea);
        result.EdgeB.AddRange(eb);
        result.FootA.AddRange(fa);
        result.FootB.AddRange(fb);
        if (a.CurveSplice || b.CurveSplice)
            result.Notes.Add($"a rampa acompanha a curva da esquina em {(a.CurveSplice ? a.Label : "")}{(a.CurveSplice && b.CurveSplice ? " e " : "")}{(b.CurveSplice ? b.Label : "")} (meio-fio de outra baseline).");
        if (tamed > 0)
            result.Notes.Add($"{tamed} linha(s) da rampa na curva da esquina presas a 1 m do alinhamento do meio-fio.");
        if (mouth > 0)
            result.Notes.Add($"{mouth} linha(s) da rampa passam da curva da esquina: limitadas pelo prolongamento do alinhamento do meio-fio.");
        if (linear > 0 && fromSurface > 0)
            result.Notes.Add($"{linear} ponto(s) fora da superficie do corredor: usada a reta entre as bordas.");

        // Tampas de concreto sobre a sarjeta, so na plataforma: topo no nivel do plato na borda da pista.
        // Cruzamento (2.146.0): grelha so onde o meio-fio e rebaixado de fato (S1-S2 do rebaixo); avisa o resto.
        bool[]? lowRowsA = LoweredRows(a, rows, ea, lowA, half, result.Notes);
        bool[]? lowRowsB = LoweredRows(b, rows, eb, lowB, half, result.Notes);
        // Braco clicado: sem grelha propria; a da uniao cobre o meio-fio rebaixado em volta do plato.
        if (p.Tampa && clickSign == 0)
        {
            AddLid(result, rows, ea, fa, hA, p, half, true, a.Label, tA0, halfOrig, lowRowsA);
            AddLid(result, rows, eb, fb, hB, p, half, false, b.Label, tB0, halfOrig, lowRowsB);
        }
        if (p.Vigas)
        {
            AddBeam(result, p, -1);
            AddBeam(result, p, 1);
        }

        return result;
    }

    /// <summary>
    /// Fileiras em que o meio-fio do lado esta rebaixado (estaca no trecho S1-S2 do rebaixo); null = sem o trecho
    /// (travessia comum: nao filtra). Avisa quanto da plataforma fica com meio-fio nao rebaixado.
    /// </summary>
    private static bool[]? LoweredRows(TravessiaSide side, List<double> rows, List<Point3d> edge, (double S1, double S2)? low, double half, List<string> notes)
    {
        if (low is not { } lw)
            return null;
        var ok = new bool[rows.Count];
        double lo = double.MaxValue, hi = double.MinValue;
        int notLow = 0, plat = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            double? st = StationNear(side, edge[i]);
            ok[i] = st is double s && s >= lw.S1 - 0.05 && s <= lw.S2 + 0.05;
            if (Math.Abs(rows[i]) > half + 1e-6)
                continue;
            plat++;
            if (!ok[i])
            {
                notLow++;
                lo = Math.Min(lo, rows[i]);
                hi = Math.Max(hi, rows[i]);
            }
        }
        if (notLow > 0 && plat > 1)
            notes.Add($"AVISO {side.Label}: meio-fio nao rebaixado em ~{N(2 * half * notLow / plat)} m dos {N(2 * half)} m da plataforma (de {N(lo)} a {N(hi)} m do eixo); ali fica sem grelha.");
        return ok;
    }

    /// <summary>Estaca do meio-fio do lado no ponto da borda (projecao nas secoes lidas); null se longe (mais de 1 m).</summary>
    private static double? StationNear(TravessiaSide side, Point3d p)
    {
        double? best = null;
        double bestD = 1.0;
        for (int k = 0; k + 1 < side.Samples.Count; k++)
        {
            Point3d a = side.Samples[k].Edge, b = side.Samples[k + 1].Edge;
            Vector3d ab = Flat(b - a);
            double len2 = ab.LengthSqrd;
            double w = len2 < 1e-12 ? 0 : Math.Clamp(Flat(p - a).DotProduct(ab) / len2, 0, 1);
            double d = Dist2d(a + (ab * w), p);
            if (d < bestD)
            {
                bestD = d;
                best = side.Samples[k].Station + ((side.Samples[k + 1].Station - side.Samples[k].Station) * w);
            }
        }
        return best;
    }

    private static void AddLid(TravessiaGeometry geo, List<double> rows, List<Point3d> edge, List<Point3d> foot,
        double[] heights, TravessiaParams p, double half, bool sideA, string label, double center, double halfSel, bool[]? lowered = null)
    {
        // Plataforma e mais a extensao em cada ponta (pedido do Heyvid: "estender a grelha um pouco mais").
        double total = half + p.Rampa;
        // 2.122.0 (pedido do Heyvid em 17/11/2026: "a grelha deve ser somente na parte rebaixada do meio-fio"):
        // nada de grelha/tampa sobre a rampa; o parametro GrelhaExtensao fica so por compatibilidade.
        double reach = halfSel;
        var idx = Enumerable.Range(0, rows.Count).Where(i => Math.Abs(rows[i] - center) <= reach + 1e-6 && Math.Abs(rows[i]) <= total + 1e-6 && (lowered is null || lowered[i])).ToList();
        if (idx.Count < 2)
        {
            if (lowered is not null)
                geo.Notes.Add($"AVISO {label}: meio-fio nao rebaixado na plataforma; {(p.Grelha ? "grelha" : "tampa")} nao desenhada.");
            return;
        }
        // So um pedaco continuo (o maior): a grelha nao pula trechos sem rebaixo.
        if (lowered is not null)
        {
            var runs = new List<List<int>>();
            foreach (int i in idx)
            {
                if (runs.Count == 0 || runs[^1][^1] != i - 1)
                    runs.Add(new List<int>());
                runs[^1].Add(i);
            }
            idx = runs.OrderByDescending(r => r.Count).First();
            if (idx.Count < 2)
                return;
        }
        double width = idx.Average(i => Dist2d(edge[i], foot[i]));
        if (width < 0.05)
        {
            geo.Notes.Add($"{label}: sem sarjeta lida entre a pista e o meio-fio; cobertura da sarjeta nao desenhada.");
            return;
        }
        // A grelha entra um pouco alem do pe do meio-fio (pedido do Heyvid: +1 cm em direcao ao meio-fio).
        double folga = p.Grelha ? Math.Max(0, p.GrelhaFolgaMF) : 0;
        List<Point3d> outer = sideA ? geo.LidFootA : geo.LidFootB;
        outer.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            Vector3d d = Flat(foot[i] - edge[i]);
            outer.Add(d.Length > 1e-6 && folga > 0 ? foot[i] + (d.GetNormal() * folga) : foot[i]);
        }
        var top = new Point3d[idx.Count, 2];
        var bottom = new Point3d[idx.Count, 2];
        double minGap = double.MaxValue;
        for (int k = 0; k < idx.Count; k++)
        {
            int i = idx[k];
            double ta = Math.Abs(rows[i]);
            double f = ta <= half + 1e-6 ? 1.0 : Math.Max(0.0, (total - ta) / Math.Max(1e-6, p.Rampa));
            double z = edge[i].Z + Math.Max(heights[i] * f, p.LidThickness);
            double zb = z - p.LidThickness;
            top[k, 0] = new Point3d(edge[i].X, edge[i].Y, z);
            top[k, 1] = new Point3d(outer[i].X, outer[i].Y, z);
            bottom[k, 0] = new Point3d(edge[i].X, edge[i].Y, zb);
            bottom[k, 1] = new Point3d(outer[i].X, outer[i].Y, zb);
            minGap = Math.Min(minGap, zb - foot[i].Z);
        }
        geo.Lids.Add((top, bottom, sideA));
        if (minGap < 0.05)
            geo.Notes.Add($"{label}: so {Cm(minGap)} livres entre a {(p.Grelha ? "grelha" : "tampa")} ({Cm(p.LidThickness)} de espessura) e o fundo da sarjeta.");
        else
            geo.Notes.Add($"{label}: {(p.Grelha ? "grelha" : "tampa")} de {N(width)} m de largura, {Cm(minGap)} livres para a agua no pe do meio-fio.");
    }

    /// <summary>
    /// Na boca da rua transversal (a linha passa da curva da esquina): cruzamento com a reta que
    /// prolonga o alinhamento do meio-fio do proprio rebaixo, na ponta mais perto.
    /// </summary>
    private static Point3d? Alignment(TravessiaSide side, Point3d basePt, Vector3d across, ref int count)
    {
        List<CurbSample> own = side.Samples.Where(s => s.Top is not null).ToList();
        if (own.Count < 2)
            return null;
        bool atStart = Dist2d(own[0].Edge, basePt) <= Dist2d(own[^1].Edge, basePt);
        Point3d p0 = atStart ? own[0].Edge : own[^1].Edge;
        Point3d p1 = atStart ? own[1].Edge : own[^2].Edge;
        Vector3d e = Flat(p0 - p1);
        if (e.Length < 1e-6)
            return null;
        e = e.GetNormal();
        double den = (across.X * (-e.Y)) - (across.Y * (-e.X));
        if (Math.Abs(den) < 1e-9)
            return null;
        double rx = p0.X - basePt.X, ry = p0.Y - basePt.Y;
        double w = ((across.X * ry) - (across.Y * rx)) / den;
        if (w < -0.05 || w > 50.0)
            return null;
        count++;
        return new Point3d(p0.X + (e.X * w), p0.Y + (e.Y * w), p0.Z);
    }

    /// <summary>
    /// Encontro do meio-fio rebaixado com a lombofaixa/grelha: ao longo da plataforma e da grelha, topo do
    /// meio-fio lido do corredor x topo da lombofaixa na borda da pista; avisa onde passa de 1 cm.
    /// </summary>
    private static IEnumerable<string> CurbCheck(TravessiaSide s, List<double> rows, List<Point3d> edge, double[] heights, double half, TravessiaParams p, double center, double halfSel,
        List<(double Min, double Max)>? level = null)
    {
        double tol = Math.Max(0.001, MFRebaixoSettingsStore.Load().TravessiaToleranciaMeioFio);
        List<CurbSample> own = s.Samples.Where(x => x.Top is not null).ToList();
        if (own.Count < 2)
            yield break;
        double total = half + p.Rampa;
        // So a plataforma: alem dela a lombofaixa desce com a rampa e o meio-fio sobe com a rampa do rebaixo
        // (meio-fio mais alto ao lado da grelha ali e normal).
        double reach = halfSel;
        double min = double.MaxValue, max = double.MinValue, tMin = 0, tMax = 0;
        int n = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            double ta = Math.Abs(rows[i]);
            if (Math.Abs(rows[i] - center) > reach + 1e-6)
                continue;
            // Topo do meio-fio no ponto da borda mais perto (interpolado no trecho do meio-fio).
            double? top = null;
            double best = double.MaxValue;
            for (int k = 0; k + 1 < own.Count; k++)
            {
                Vector3d seg = Flat(own[k + 1].Edge - own[k].Edge);
                double len2 = seg.LengthSqrd;
                double w = len2 < 1e-12 ? 0 : Math.Clamp(Flat(edge[i] - own[k].Edge).DotProduct(seg) / len2, 0, 1);
                Point3d q = own[k].Edge + (seg * w);
                double dd = Dist2d(q, edge[i]);
                if (dd < best)
                {
                    best = dd;
                    top = own[k].Top!.Value + ((own[k + 1].Top!.Value - own[k].Top!.Value) * w);
                }
            }
            if (top is not double tz || best > 1.0)
                continue;
            double f = ta <= half + 1e-6 ? 1.0 : Math.Max(0.0, (total - ta) / Math.Max(1e-6, p.Rampa));
            double diff = tz - (edge[i].Z + Math.Max(heights[i] * f, ta <= half + 1e-6 ? 0 : p.LidThickness));
            n++;
            if (diff < min)
            {
                min = diff;
                tMin = rows[i];
            }
            if (diff > max)
            {
                max = diff;
                tMax = rows[i];
            }
        }
        if (n == 0)
            yield break;
        level?.Add((min, max));
        string where = "ao longo da plataforma";
        if (max > tol || min < -tol)
            yield return $"AVISO {s.Label}: topo do meio-fio x topo da lombofaixa {where}: de {Cm(min)} (a {N(tMin)} m do eixo) a {Cm(max)} (a {N(tMax)} m do eixo)" +
                         (max > tol ? "; meio-fio acima da lombofaixa/grelha: o trecho rebaixado e mais curto que a plataforma (aumente o rebaixo ou diminua a plataforma)" : "") +
                         (min < -tol ? "; lombofaixa/grelha acima do meio-fio" : "") + ".";
        else
            yield return $"{s.Label}: topo do meio-fio rente a lombofaixa {where} (de {Cm(min)} a {Cm(max)}).";
    }

    private static Point3d Tame(TravessiaSide side, Point3d basePt, Vector3d across, Point3d hit, ref int count)
    {
        if (!side.CurveSplice)
            return hit;
        int dummy = 0;
        if (Alignment(side, basePt, across, ref dummy) is not Point3d al || Dist2d(al, hit) <= 1.0)
            return hit;
        count++;
        Vector3d d = Flat(hit - al);
        Point3d q = al + (d.GetNormal() * 1.0);
        return new Point3d(q.X, q.Y, hit.Z);
    }

    private static string OutOfCurb(TravessiaSide s, double total) =>
        $"A travessia ({N(2 * total)} m com as rampas, estacas {N(s.Station - total)} a {N(s.Station + total)}) passa do meio-fio que existe no corredor em {s.Label} " +
        $"(lido de {N(s.Samples[0].Station)} a {N(s.Samples[^1].Station)}, ja procurando o meio-fio das baselines vizinhas; se ali o meio-fio vira a esquina, a travessia nao passa). Diminua a plataforma/rampas, leve os rebaixos para mais longe da esquina ou, num cruzamento, una as travessias (MFTRAVESSIAUNIR).";

    /// <summary>
    /// Viga baldrame transversal numa ponta da lombofaixa (sign -1/+1), de borda a borda da pista:
    /// face de fora no pe da rampa (mais o recuo), parte enterrada fixa abaixo da superficie e a
    /// parte de cima ate onde a lombofaixa deixa, ponto a ponto (nunca passa do topo).
    /// </summary>
    private static void AddBeam(TravessiaGeometry g, TravessiaParams p, int sign)
    {
        double recuo = p.VigaNaPlataforma ? g.Total - g.HalfPlatform : p.VigaRecuo;
        double outer = Math.Max(-g.Total, g.Total - Math.Max(0, recuo));
        double inner = Math.Max(-g.Total, outer - Math.Max(0.01, p.VigaLargura));
        if (outer - inner < 0.01)
        {
            g.Notes.Add("AVISO: sem espaco para a viga baldrame (recuo maior que a travessia).");
            return;
        }
        double buried = Math.Max(0.0, p.VigaAltura * Math.Clamp(p.VigaEnterrada, 0, 1));
        double up = Math.Max(0.0, p.VigaAltura - buried);
        if (buried < 0.005 && up < 0.005)
            return;
        int nt = Math.Max(2, (int)Math.Ceiling((outer - inner) / 0.05) + 1);
        int cols = g.Top.GetLength(1);
        var top = new Point3d[nt, cols];
        var bottom = new Point3d[nt, cols];
        double inMin = double.MaxValue, inMax = 0;
        for (int i = 0; i < nt; i++)
        {
            double t = sign * (inner + ((outer - inner) * i / (nt - 1)));
            Point3d ea = RowAt(g, g.EdgeA, t), eb = RowAt(g, g.EdgeB, t);
            for (int j = 0; j < cols; j++)
            {
                double w = j / (double)(cols - 1);
                var q = new Point3d(ea.X + ((eb.X - ea.X) * w), ea.Y + ((eb.Y - ea.Y) * w), 0);
                double surf = GridAt(g, g.Bottom, q);
                double lid = GridAt(g, g.Top, q);
                double zt = Math.Max(surf, Math.Min(surf + up, lid - Math.Max(0, p.VigaCobrimento)));
                inMin = Math.Min(inMin, zt - surf);
                inMax = Math.Max(inMax, zt - surf);
                top[i, j] = new Point3d(q.X, q.Y, Math.Max(zt, surf - buried + 0.005));
                bottom[i, j] = new Point3d(q.X, q.Y, surf - buried);
            }
        }
        double tm = sign * ((inner + outer) / 2.0);
        double length = Dist2d(RowAt(g, g.EdgeA, tm), RowAt(g, g.EdgeB, tm));
        g.Beams.Add((top, bottom, sign, length, buried, inMin, inMax));
        if (inMax < up - 0.005)
            g.Notes.Add($"viga baldrame {(sign < 0 ? "de tras" : "da frente")}: {Cm(buried)} enterrada e de {Cm(inMin)} a {Cm(inMax)} dentro da lombofaixa (pediu {Cm(up)}; a lombofaixa ali nao tem mais que isso).");
    }

    /// <summary>Ponto da linha (borda A ou B) na posicao t do sentido dos carros, interpolado entre as linhas da grade.</summary>
    private static Point3d RowAt(TravessiaGeometry g, List<Point3d> line, double t)
    {
        List<double> rows = g.Rows;
        if (t <= rows[0])
            return line[0];
        for (int i = 0; i + 1 < rows.Count; i++)
        {
            if (t <= rows[i + 1])
            {
                double f = (t - rows[i]) / Math.Max(1e-9, rows[i + 1] - rows[i]);
                return Lerp(line[i], line[i + 1], f);
            }
        }
        return line[^1];
    }
    private static List<double> Stations(double from, double to)
    {
        int n = Math.Max(1, (int)Math.Ceiling((to - from) / Step - 1e-9));
        var list = new List<double>(n + 1);
        for (int i = 0; i <= n; i++)
            list.Add(from + ((to - from) * i / n));
        return list;
    }

    /// <summary>Ponto da linha (com Z interpolado) cruzado pela reta basePt + across*s, o mais perto de basePt.</summary>
    private static Point3d? Cross(List<Point3d> line, Point3d basePt, Vector3d across)
    {
        Point3d? best = null;
        double bestS = double.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Point3d a = line[i], b = line[i + 1];
            double ex = b.X - a.X, ey = b.Y - a.Y;
            double den = (across.X * (-ey)) - (across.Y * (-ex));
            if (Math.Abs(den) < 1e-12)
                continue;
            double rx = a.X - basePt.X, ry = a.Y - basePt.Y;
            // basePt + across*s = a + e*w
            double s = ((rx * (-ey)) - (ry * (-ex))) / den;
            double w = ((across.X * ry) - (across.Y * rx)) / den;
            if (w < -1e-6 || w > 1 + 1e-6)
                continue;
            if (Math.Abs(s) < Math.Abs(bestS))
            {
                bestS = s;
                w = Math.Clamp(w, 0, 1);
                best = new Point3d(a.X + (ex * w), a.Y + (ey * w), a.Z + ((b.Z - a.Z) * w));
            }
        }
        return best;
    }

    internal static CurbSample At(List<CurbSample> samples, double station)
    {
        if (station <= samples[0].Station)
            return samples[0];
        if (station >= samples[^1].Station)
            return samples[^1];
        for (int i = 0; i + 1 < samples.Count; i++)
        {
            CurbSample s0 = samples[i], s1 = samples[i + 1];
            if (station > s1.Station)
                continue;
            double w = (station - s0.Station) / Math.Max(1e-9, s1.Station - s0.Station);
            return new CurbSample(station, Lerp(s0.Edge, s1.Edge, w), Lerp(s0.Foot, s1.Foot, w),
                s0.Top is double a && s1.Top is double b ? a + ((b - a) * w) : s0.Top ?? s1.Top);
        }
        return samples[^1];
    }

    private static Point3d Lerp(Point3d a, Point3d b, double w) =>
        new(a.X + ((b.X - a.X) * w), a.Y + ((b.Y - a.Y) * w), a.Z + ((b.Z - a.Z) * w));

    private static Vector3d Flat(Vector3d v) => new(v.X, v.Y, 0);

    private static double? NearZ(Func<double, double, double?> roadZ, double x, double y, Vector3d along, Vector3d across)
    {
        var found = new List<double>();
        foreach (Vector3d d in new[] { along, -along, across, -across })
        {
            if (roadZ(x + (d.X * 0.3), y + (d.Y * 0.3)) is double z)
                found.Add(z);
        }
        return found.Count == 0 ? null : found.Average();
    }

    private static double Dist2d(Point3d a, Point3d b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    public static string N(double v, string fmt = "0.00") => v.ToString(fmt, CultureInfo.GetCultureInfo("pt-BR"));

    public static string Cm(double m) => (m * 100.0).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " cm";

    // ------------------------------------------------------------------
    // Desenho
    // ------------------------------------------------------------------

    /// <summary>Dados gravados no solido do plato (XData) para refazer a travessia depois.</summary>
    internal sealed class Stored
    {
        public string Id { get; set; } = "";
        public TravessiaParams Params { get; set; } = new();
        public Point3d Origin { get; set; }
        public string CorridorA { get; set; } = "";
        public string BaselineA { get; set; } = "";
        public string SubassemblyA { get; set; } = "";
        public bool LeftA { get; set; }
        public string LabelA { get; set; } = "";
        public string CorridorB { get; set; } = "";
        public string BaselineB { get; set; } = "";
        public string SubassemblyB { get; set; } = "";
        public bool LeftB { get; set; }
        public string LabelB { get; set; } = "";

        /// <summary>Uniao de travessias num cruzamento (MFTRAVESSIAUNIR); vazio = travessia sozinha.</summary>
        public string UnionId { get; set; } = "";

        /// <summary>Na uniao: lado de fora do cruzamento no sentido Along (+1/-1); so essa rampa fica.</summary>
        public int OuterSign { get; set; }

        /// <summary>Esconsa: pontos dos rebaixos onde o eixo encosta (centro de cada um); sem eles, a projecao de Origin.</summary>
        public Point3d? AnchorA { get; set; }
        public Point3d? AnchorB { get; set; }

        /// <summary>
        /// Topo do meio-fio menos topo da lombofaixa na borda (m): menor e maior ao longo da plataforma (travessia) ou
        /// da borda do plato que encosta no meio-fio (uniao). Null = nao medido (desenho de antes da 2.122.0).
        /// </summary>
        public double? CurbLevelMin { get; set; }

        public double? CurbLevelMax { get; set; }

        /// <summary>Pontos da borda da uniao encostando em meio-fio nao rebaixado (o plato nao pode descer/subir ate ele).</summary>
        public int CurbNotLowered { get; set; }

        /// <summary>Maior desnivel (em modulo) entre a lombofaixa e o meio-fio.</summary>
        public double? CurbLevelWorst => CurbLevelMin is double a && CurbLevelMax is double b ? Math.Max(Math.Abs(a), Math.Abs(b)) : null;
    }

    /// <summary>
    /// Desenha a travessia: solido do plato (com Property Set C3D_TRAVESSIA), tampas, hachura do
    /// plato e das rampas, faixa zebrada, triangulos das rampas e hachura das tampas. Apaga antes o
    /// que houver com o mesmo id. Abre a propria transacao.
    /// </summary>
    public static (int Entities, List<string> Notes) Draw(AcadDb.Database db, TravessiaGeometry g, Stored data, MFRebaixoSettings settings)
    {
        var notes = new List<string>();
        int count = 0;
        string layer = string.IsNullOrWhiteSpace(settings.TravessiaLayer) ? "MF-TRAVESSIA" : settings.TravessiaLayer.Trim();
        string layer3d = layer + "-3D", layerSign = layer + "-SINALIZACAO", layerLid = layer + "-TAMPA";
        string layerGrid = layer + "-GRELHA", layerBeam = layer + "-VIGA";
        TravessiaParams p = data.Params;
        string lidLayer = p.Grelha ? layerGrid : layerLid, lidPart = p.Grelha ? "GRELHA" : "TAMPA";
        var info = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        // Editar sem recriar (pedido do Heyvid): as pecas antigas ficam ate o fim; cada peca nova
        // assume o handle da antiga da mesma parte (SwapIdWith), como no C3DSOLIDLIGAR.
        Dictionary<string, List<AcadDb.ObjectId>> old = PartsOf(tr, db, data.Id);
        var oldSet = new HashSet<AcadDb.ObjectId>(old.Values.SelectMany(x => x));
        EnsureRegApp(tr, db);
        EnsureLayer(tr, db, layer, 8, "Travessias elevadas/semi-elevadas entre rebaixos (planta)");
        EnsureLayer(tr, db, layer3d, 8, "Travessias entre rebaixos: solidos do plato");
        EnsureLayer(tr, db, layerSign, 7, "Travessias entre rebaixos: faixa e triangulos (branco)");
        EnsureLayer(tr, db, lidLayer, p.Grelha ? (short)252 : (short)40, p.Grelha ? "Travessias entre rebaixos: grelha metalica sobre a sarjeta" : "Travessias entre rebaixos: tampa de concreto sobre a sarjeta");
        if (p.Vigas && g.Beams.Count > 0)
            EnsureLayer(tr, db, layerBeam, 30, "Travessias entre rebaixos: vigas baldrame nas pontas da lombofaixa");

        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForWrite);
        var hatches = new AcadDb.ObjectIdCollection();
        var signs = new AcadDb.ObjectIdCollection();

        // Na uniao de um cruzamento (MFTRAVESSIAUNIR) so fica a rampa de fora; o plato e da uniao.
        int outer = string.IsNullOrEmpty(data.UnionId) ? 0 : Math.Sign(data.OuterSign);
        List<int> keep = Enumerable.Range(0, g.Rows.Count).Where(i => outer == 0 || outer * g.Rows[i] >= g.HalfPlatform - 1e-6).ToList();

        // Solido do plato (ou so da rampa de fora).
        AcadDb.Entity? plato = MeshSolid(tr, ms, SubRows(g.Top, keep), SubRows(g.Bottom, keep), layer3d, out string mode);
        if (plato is not null)
        {
            // Nivel com o meio-fio: na travessia simples, o medido agora; na unida, o da uniao (gravado no Unite).
        if (string.IsNullOrEmpty(data.UnionId))
        {
            data.CurbLevelMin = g.CurbLevelMin;
            data.CurbLevelMax = g.CurbLevelMax;
            data.CurbNotLowered = 0;
        }
        plato.XData = PlatoXData(data);
            count++;
            notes.Add("plato: " + mode);
            info[PartPlato] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["Objeto"] = "Plato da travessia " + p.TipoTexto, ["Material"] = "Concreto" };
        }

        // Cobertura da sarjeta: grelha metalica (padrao) ou tampa de concreto.
        foreach ((Point3d[,] top, Point3d[,] bottom, bool sideA) in g.Lids)
        {
            int bars = 0;
            double freeArea = 0;
            AcadDb.Entity? lid = p.Grelha
                ? GratingX(tr, ms, top, bottom, p.GrelhaBarra, p.GrelhaVao, lidLayer, out string lidMode, out bars, out freeArea)
                : MeshSolid(tr, ms, top, bottom, lidLayer, out lidMode);
            if (lid is null)
                continue;
            string part = lidPart + (sideA ? "_A" : "_B");
            lid.XData = PartXData(data.Id, part);
            count++;
            double lenL = 0, widL = 0;
            int rowsL = top.GetLength(0);
            for (int k = 0; k < rowsL; k++)
            {
                widL += Dist2d(top[k, 0], top[k, 1]) / rowsL;
                if (k + 1 < rowsL)
                    lenL += Dist2d(top[k, 0], top[k + 1, 0]);
            }
            info[part] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["Objeto"] = p.Grelha ? "Grelha metalica sobre a sarjeta" : "Tampa de concreto sobre a sarjeta",
                ["Material"] = p.Grelha ? "Grelha metalica" : "Concreto",
                ["Comprimento"] = Math.Round(lenL, 3),
                ["Largura"] = Math.Round(widL, 3),
                ["Altura_Espessura"] = Math.Round(p.LidThickness, 3),
                ["Area"] = Math.Round(lenL * widL, 3),
                ["Quantidade"] = 1
            };
            if (p.Grelha)
            {
                info[part]["Barras"] = bars;
                info[part]["Area_Livre"] = Math.Round(freeArea, 3);
                notes.Add($"grelha {(sideA ? "A" : "B")}: {bars} barras de {Cm(p.GrelhaBarra)} com vaos de {Cm(p.GrelhaVao)}, area livre {N(freeArea)} m2");
            }
            if (lidMode.Length > 0 && !lidMode.StartsWith("solido", StringComparison.Ordinal))
                notes.Add(lidPart.ToLowerInvariant() + ": " + lidMode);
        }

        // Vigas baldrame nas duas pontas.
        foreach ((Point3d[,] top, Point3d[,] bottom, int sign, double length, double buried, double inMin, double inMax) in g.Beams)
        {
            if (outer != 0 && sign != outer)
                continue; // na uniao, so a ponta de fora
            AcadDb.Entity? beam = MeshSolid(tr, ms, top, bottom, layerBeam, out string beamMode);
            if (beam is null)
                continue;
            string part = sign < 0 ? "VIGA_A" : "VIGA_B";
            beam.XData = PartXData(data.Id, part);
            count++;
            info[part] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["Objeto"] = "Viga baldrame " + (sign < 0 ? "(ponta de tras)" : "(ponta da frente)"),
                ["Material"] = "Concreto",
                ["Comprimento"] = Math.Round(length, 3),
                ["Largura"] = Math.Round(p.VigaLargura, 3),
                ["Altura_Espessura"] = Math.Round(buried + inMax, 3),
                ["Area"] = Math.Round(length * p.VigaLargura, 3),
                ["Quantidade"] = 1
            };
            notes.Add($"viga {(sign < 0 ? "de tras" : "da frente")}: {N(length)} m, {Cm(p.VigaLargura)} x {Cm(buried + inMax)} ({Cm(buried)} enterrada, ate {Cm(inMax)} dentro da lombofaixa)" + (beamMode.StartsWith("solido", StringComparison.Ordinal) ? "" : "; " + beamMode));
        }

        // Planta: plato e rampas.
        int n = g.Rows.Count;
        List<int> plat = Enumerable.Range(0, n).Where(i => Math.Abs(g.Rows[i]) <= g.HalfPlatform + 1e-6).ToList();
        List<int> rampIn = Enumerable.Range(0, n).Where(i => g.Rows[i] <= -g.HalfPlatform + 1e-6).ToList();
        List<int> rampOut = Enumerable.Range(0, n).Where(i => g.Rows[i] >= g.HalfPlatform - 1e-6).ToList();
        if (outer == 0)
            count += Hatch(tr, db, ms, Band(g.EdgeA, g.EdgeB, plat), layer, "SOLID", 1, 0, 256, data.Id, "PLANTA_PLATO", hatches);
        if (outer <= 0)
            count += Hatch(tr, db, ms, Band(g.EdgeA, g.EdgeB, rampIn), layer, "SOLID", 1, 0, 9, data.Id, "PLANTA_RAMPA", hatches);
        if (outer >= 0)
            count += Hatch(tr, db, ms, Band(g.EdgeA, g.EdgeB, rampOut), layer, "SOLID", 1, 0, 9, data.Id, "PLANTA_RAMPA", hatches);

        // Tampas em planta.
        if (g.Lids.Count > 0)
        {
            // 2.146.0: o contorno da propria grelha (antes a plataforma inteira; agora a grelha pode ser so o trecho rebaixado).
            foreach ((Point3d[,] lt, Point3d[,] _, bool _) in g.Lids)
            {
                var loop = new List<Point3d>();
                int lr = lt.GetLength(0);
                for (int k = 0; k < lr; k++)
                    loop.Add(lt[k, 0]);
                for (int k = lr - 1; k >= 0; k--)
                    loop.Add(lt[k, 1]);
                count += Hatch(tr, db, ms, loop, lidLayer, "ANSI37", 0.03, Angle(g.Along), 256, data.Id, "PLANTA_" + lidPart, hatches);
            }
        }

        // Faixa zebrada: listras no sentido dos carros, empilhadas de borda a borda.
        double sa = Oblique(g, g.EdgeA[plat[plat.Count / 2]]).S;
        double sb = Oblique(g, g.EdgeB[plat[plat.Count / 2]]).S;
        double s0 = Math.Min(sa, sb) + 0.30, s1 = Math.Max(sa, sb) - 0.30;
        // Faixa: no eixo da travessia (inclinado na esconsa); com rampas perpendiculares o eixo da faixa
        // nao e o das linhas do plato, entao as pontas saem do meio comprimento do eixo.
        Vector3d fAxis = g.FaixaAxis.Length > 0.5 ? g.FaixaAxis : g.Across;
        bool ownAxis = !fAxis.IsEqualTo(g.Across, new Tolerance(1e-6, 1e-6));
        double fs0 = ownAxis ? -g.FaixaSpan + 0.30 : s0, fs1 = ownAxis ? g.FaixaSpan - 0.30 : s1;
        double fHalf = g.FaixaHalf > 0 ? g.FaixaHalf : g.HalfPlatform;
        double stripe = settings.TravessiaListra, gap = settings.TravessiaListraEspaco;
        double len = Math.Max(fHalf * 2.0 - 1.0, fHalf * 1.2);
        double tLo = -len / 2, tHi = len / 2;
        if (g.FaixaReta)
        {
            // Braco clicado: retangulo reto alinhado com a via (perpendicular a ela), no trecho dos rebaixos.
            fAxis = g.FaixaAxis; // perpendicular a via (gravado no Build junto com S0/S1)
            fs0 = g.FaixaS0 + 0.30;
            fs1 = g.FaixaS1 - 0.30;
            tLo = g.FaixaT0;
            tHi = g.FaixaT1;
        }
        else if (p.BordaClicada && outer != 0)
        {
            fs1 = fs0 - 1; // braco clicado sem rebaixo: sem faixa
            notes.Add("braco sem rebaixo: sem faixa de pedestres.");
        }
        Point3d LF(double t, double s) => g.Origin + (g.Along * t) + (fAxis * s);
        int stripes = (int)Math.Floor((fs1 - fs0 + gap) / (stripe + gap));
        if (stripes > 0)
        {
            double used = (stripes * stripe) + ((stripes - 1) * gap);
            double start = fs0 + ((fs1 - fs0 - used) / 2.0);
            for (int k = 0; k < stripes; k++)
            {
                double a0 = start + (k * (stripe + gap));
                var rect = new List<Point3d>
                {
                    LF(tLo, a0), LF(tHi, a0), LF(tHi, a0 + stripe), LF(tLo, a0 + stripe)
                };
                count += Hatch(tr, db, ms, rect, layerSign, "SOLID", 1, 0, 256, data.Id, "FAIXA", signs);
                count += PaintSolid(tr, ms, g, tLo, tHi, a0 + (stripe / 2.0), stripe / 2.0, stripe / 2.0, layerSign, data.Id, "FAIXA_3D", fAxis);
            }
        }

        // Triangulos nas rampas: base no pe da rampa, ponta para o plato.
        double rampLen = g.Total - g.HalfPlatform;
        double triH = Math.Min(0.80, rampLen * 0.8), triB = 0.90, triGap = 0.90;
        int tris = (int)Math.Floor((s1 - s0 + triGap) / (triB + triGap));
        if (!p.Triangulos)
            notes.Add("sem triangulos na rampa (opcao do braco).");
        else if (tris > 0 && triH > 0.05)
        {
            double used = (tris * triB) + ((tris - 1) * triGap);
            double start = s0 + ((s1 - s0 - used) / 2.0);
            foreach (double sign in new[] { -1.0, 1.0 })
            {
                if (outer != 0 && Math.Sign(sign) != outer)
                    continue;
                double toe = sign * (g.Total - 0.05);
                double tip = toe - (sign * triH);
                for (int k = 0; k < tris; k++)
                {
                    double a0 = start + (k * (triB + triGap));
                    var tri = new List<Point3d> { Local(g, toe, a0), Local(g, toe, a0 + triB), Local(g, tip, a0 + (triB / 2.0)) };
                    count += Hatch(tr, db, ms, tri, layerSign, "SOLID", 1, 0, 256, data.Id, "TRIANGULO", signs);
                    count += PaintSolid(tr, ms, g, toe, tip, a0 + (triB / 2.0), triB / 2.0, 0.01, layerSign, data.Id, "TRIANGULO_3D");
                }
            }
        }

        // Sinalizacao 3D tambem com Property Set (antes so plato, grelhas e vigas; IFC de 13/11/2026).
        info["FAIXA_3D"] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["Objeto"] = "Faixa de pedestre - listra", ["Material"] = "Pintura / termoplastico", ["Quantidade"] = 1 };
        info["TRIANGULO_3D"] = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { ["Objeto"] = "Triangulo de rampa", ["Material"] = "Pintura / termoplastico", ["Quantidade"] = 1 };
        string travCode = CodeOf(db, data);

        // Pecas novas assumem os handles das antigas; o que sobrar das antigas sai.
        (int reused, int erased) = Reuse(tr, db, data.Id, old, oldSet);
        if (reused > 0 || erased > 0)
            notes.Add($"editada no lugar: {reused} peca(s) mantiveram o handle, {erased} sairam");

        // Property Sets nas pecas finais (depois da troca: o Property Set antigo fica e e atualizado).
        foreach ((string part, List<AcadDb.ObjectId> ids) in PartsOf(tr, db, data.Id))
        {
            if (!info.TryGetValue(part, out Dictionary<string, object>? extra))
                continue;
            foreach (AcadDb.ObjectId oid in ids)
            {
                if (tr.GetObject(oid, AcadDb.OpenMode.ForWrite) is not AcadDb.Solid3d s3)
                    continue;
                Dictionary<string, object> values = PropertyValues(data, g, (string)extra["Objeto"]);
                values["Peca"] = part;
                values["Classe_IFC"] = IfcClassFor(part);
                values["Codigo_Travessia"] = travCode;
                foreach ((string k, object v) in extra)
                    values[k] = v;
                try
                {
                    values["Volume"] = Math.Round(s3.MassProperties.Volume, 4);
                }
                catch
                {
                    // Sem volume.
                }
                if (!TryPropertySet(tr, db, s3, values, out string psMsg))
                    notes.Add($"Property Set de {part} nao gravado: " + psMsg);
            }
        }

        try
        {
            var order = (AcadDb.DrawOrderTable)tr.GetObject(ms.DrawOrderTableId, AcadDb.OpenMode.ForWrite);
            var hatchIds = new AcadDb.ObjectIdCollection();
            var signIds = new AcadDb.ObjectIdCollection();
            foreach ((string part, List<AcadDb.ObjectId> ids) in PartsOf(tr, db, data.Id))
            {
                foreach (AcadDb.ObjectId oid in ids)
                {
                    if (!oid.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(AcadDb.Hatch))))
                        continue;
                    // Representacao em planta oculta (botao do painel / MFTRAVESSIAPLANTA): a nova tambem fica oculta.
                    if (settings.TravessiaPlantaOculta && tr.GetObject(oid, AcadDb.OpenMode.ForWrite) is AcadDb.Hatch hidden)
                        hidden.Visible = false;
                    (part is "FAIXA" or "TRIANGULO" ? signIds : hatchIds).Add(oid);
                }
            }
            if (hatchIds.Count > 0)
                order.MoveToTop(hatchIds);
            if (signIds.Count > 0)
                order.MoveToTop(signIds);
        }
        catch (System.Exception ex)
        {
            notes.Add("ordem de desenho nao alterada: " + ex.Message);
        }

        tr.Commit();
        return (count, notes);
    }

    /// <summary>Pecas da travessia/uniao no desenho por parte, na ordem do Model Space.</summary>
    private static Dictionary<string, List<AcadDb.ObjectId>> PartsOf(AcadDb.Transaction tr, AcadDb.Database db, string id)
    {
        var map = new Dictionary<string, List<AcadDb.ObjectId>>(StringComparer.Ordinal);
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId oid in ms)
        {
            if (oid.IsErased || tr.GetObject(oid, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e || PartOf(e) is not { } part || part.Id != id)
                continue;
            if (!map.TryGetValue(part.Part, out List<AcadDb.ObjectId>? list))
                map[part.Part] = list = new List<AcadDb.ObjectId>();
            list.Add(oid);
        }
        return map;
    }

    /// <summary>
    /// Cada peca nova (fora de <paramref name="oldSet"/>) assume o ObjectId/handle e o Property Set da
    /// antiga da mesma parte e do mesmo tipo (SwapIdWith, XData nova fica); antigas que sobram saem.
    /// </summary>
    private static (int Reused, int Erased) Reuse(AcadDb.Transaction tr, AcadDb.Database db, string id,
        Dictionary<string, List<AcadDb.ObjectId>> old, HashSet<AcadDb.ObjectId> oldSet)
    {
        int reused = 0, erased = 0;
        var used = new HashSet<AcadDb.ObjectId>();
        foreach ((string part, List<AcadDb.ObjectId> ids) in PartsOf(tr, db, id))
        {
            List<AcadDb.ObjectId> fresh = ids.Where(x => !oldSet.Contains(x)).ToList();
            List<AcadDb.ObjectId> prev = old.TryGetValue(part, out List<AcadDb.ObjectId>? o) ? o : new List<AcadDb.ObjectId>();
            for (int k = 0; k < fresh.Count && k < prev.Count; k++)
            {
                try
                {
                    var ne = (AcadDb.Entity)tr.GetObject(fresh[k], AcadDb.OpenMode.ForWrite);
                    var oe = (AcadDb.Entity)tr.GetObject(prev[k], AcadDb.OpenMode.ForWrite);
                    if (ne.GetType() != oe.GetType())
                        continue;
                    ne.SwapIdWith(oe.ObjectId, false, true);
                    oe.Erase();
                    used.Add(prev[k]);
                    reused++;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Aviso("MFTRAVESSIA", $"Peca {part} da travessia {id} nao manteve o handle: {ex.Message}");
                }
            }
        }
        foreach (AcadDb.ObjectId oid in oldSet)
        {
            if (used.Contains(oid) || oid.IsErased)
                continue;
            try
            {
                tr.GetObject(oid, AcadDb.OpenMode.ForWrite).Erase();
                erased++;
            }
            catch (System.Exception ex)
            {
                PluginLog.Aviso("MFTRAVESSIA", $"Peca antiga da travessia {id} nao apagada (layer trancada?): {ex.Message}");
            }
        }
        return (reused, erased);
    }

    // Espessura da pintura (faixa e triangulos) em solido, por cima do plato.
    private const double PaintThickness = 0.003;

    /// <summary>
    /// Solido fino da sinalizacao por cima do plato: de t0 a t1 (sentido dos carros), centrado em
    /// sCenter (de borda a borda), com meia largura h0 em t0 e h1 em t1 (triangulo: h1 quase zero).
    /// </summary>
    private static int PaintSolid(AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, TravessiaGeometry g,
        double t0, double t1, double sCenter, double h0, double h1, string layer, string id, string part, Vector3d? axis = null)
    {
        int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(t1 - t0) / Step) + 1);
        var top = new Point3d[n, 2];
        var bottom = new Point3d[n, 2];
        for (int i = 0; i < n; i++)
        {
            double f = i / (double)(n - 1);
            double t = t0 + ((t1 - t0) * f);
            double h = h0 + ((h1 - h0) * f);
            for (int c = 0; c < 2; c++)
            {
                double sv = sCenter + (c == 0 ? -h : h);
                Point3d q = axis is Vector3d ax ? g.Origin + (g.Along * t) + (ax * sv) : Local(g, t, sv);
                double z = TopAt(g, q);
                bottom[i, c] = new Point3d(q.X, q.Y, z);
                top[i, c] = new Point3d(q.X, q.Y, z + PaintThickness);
            }
        }
        AcadDb.Entity? e = MeshSolid(tr, ms, top, bottom, layer, out _);
        if (e is null)
            return 0;
        e.XData = PartXData(id, part);
        return 1;
    }

    /// <summary>Elevacao do topo do plato no ponto (interpolada na grade do plato).</summary>
    private static double TopAt(TravessiaGeometry g, Point3d p) => GridAt(g, g.Top, p);

    /// <summary>Elevacao interpolada numa grade da travessia (topo ou base/superficie) no ponto.</summary>
    private static double GridAt(TravessiaGeometry g, Point3d[,] grid, Point3d p)
    {
        int rows = g.Rows.Count, cols = g.Top.GetLength(1);
        double t = Oblique(g, p).T;
        int i = 0;
        while (i + 2 < rows && g.Rows[i + 1] < t)
            i++;
        double RowZ(int r)
        {
            Point3d a = g.EdgeA[r], b = g.EdgeB[r];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double w = Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / Math.Max(1e-9, (dx * dx) + (dy * dy)), 0, 1) * (cols - 1);
            int c = Math.Min(cols - 2, (int)Math.Floor(w));
            double u = w - c;
            return grid[r, c].Z + ((grid[r, c + 1].Z - grid[r, c].Z) * u);
        }
        double z0 = RowZ(i), z1 = RowZ(i + 1);
        double f = Math.Clamp((t - g.Rows[i]) / Math.Max(1e-9, g.Rows[i + 1] - g.Rows[i]), 0, 1);
        return z0 + ((z1 - z0) * f);
    }

    private static Point3d[,] SubRows(Point3d[,] grid, List<int> rows)
    {
        int cols = grid.GetLength(1);
        var sub = new Point3d[rows.Count, cols];
        for (int i = 0; i < rows.Count; i++)
            for (int c = 0; c < cols; c++)
                sub[i, c] = grid[rows[i], c];
        return sub;
    }

    private static Point3d Local(TravessiaGeometry g, double t, double s) => g.Origin + (g.Along * t) + (g.Across * s);

    /// <summary>Coordenadas (t no sentido dos carros, s no eixo da travessia) de um ponto; vale tambem na esconsa.</summary>
    internal static (double T, double S) Oblique(TravessiaGeometry g, Point3d p)
    {
        double dx = p.X - g.Origin.X, dy = p.Y - g.Origin.Y;
        double ux = g.Along.X, uy = g.Along.Y, vx = g.Across.X, vy = g.Across.Y;
        double det = (ux * vy) - (uy * vx);
        if (Math.Abs(det) < 1e-9)
            return ((dx * ux) + (dy * uy), (dx * vx) + (dy * vy));
        return (((dx * vy) - (dy * vx)) / det, ((ux * dy) - (uy * dx)) / det);
    }

    private static double Angle(Vector3d v) => Math.Atan2(v.Y, v.X);

    private static List<Point3d> Band(List<Point3d> a, List<Point3d> b, List<int> idx)
    {
        var loop = new List<Point3d>();
        foreach (int i in idx)
            loop.Add(a[i]);
        for (int k = idx.Count - 1; k >= 0; k--)
            loop.Add(b[idx[k]]);
        return loop;
    }

    private static int Hatch(AcadDb.Transaction tr, AcadDb.Database db, AcadDb.BlockTableRecord ms, List<Point3d> pts,
        string layer, string pattern, double scale, double angle, short color, string id, string part, AcadDb.ObjectIdCollection created)
    {
        var loop = new Point2dCollection();
        var bulges = new DoubleCollection();
        foreach (Point3d p in pts)
        {
            var q = new Point2d(p.X, p.Y);
            if (loop.Count > 0 && loop[loop.Count - 1].GetDistanceTo(q) < 0.0005)
                continue;
            loop.Add(q);
            bulges.Add(0.0);
        }
        if (loop.Count < 3)
            return 0;
        loop.Add(loop[0]);
        bulges.Add(0.0);

        var hatch = new AcadDb.Hatch();
        hatch.SetDatabaseDefaults(db);
        hatch.Layer = layer;
        hatch.ColorIndex = color;
        hatch.Normal = Vector3d.ZAxis;
        hatch.Elevation = 0.0;
        ms.AppendEntity(hatch);
        tr.AddNewlyCreatedDBObject(hatch, true);
        try
        {
            hatch.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, pattern);
        }
        catch
        {
            hatch.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, "SOLID");
        }
        if (!pattern.Equals("SOLID", StringComparison.OrdinalIgnoreCase))
        {
            hatch.PatternScale = scale;
            hatch.PatternAngle = angle;
        }
        hatch.Associative = false;
        hatch.AppendLoop(AcadDb.HatchLoopTypes.External | AcadDb.HatchLoopTypes.Polyline, loop, bulges);
        hatch.EvaluateHatch(true);
        hatch.XData = PartXData(id, part);
        created.Add(hatch.ObjectId);
        return 1;
    }

    /// <summary>
    /// Grelha em X, como a hachura da planta (ANSI37 girada com a sarjeta: barras a +-45 graus): chapa
    /// com quadro em volta menos os vaos em losango, numa subtracao so (os losangos sao um solido de
    /// varias pecas). Se a subtracao falhar, fica a grelha de barras transversais.
    /// </summary>
    private static AcadDb.Entity? GratingX(AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, Point3d[,] top, Point3d[,] bottom,
        double bar, double gap, string layer, out string mode, out int bars, out double freeArea)
    {
        mode = "";
        bars = 0;
        freeArea = 0;
        int rows = top.GetLength(0);
        if (rows < 2)
            return null;
        bar = Math.Max(0.005, bar);
        gap = Math.Max(0.005, gap);
        var acc = new double[rows];
        for (int k = 1; k < rows; k++)
            acc[k] = acc[k - 1] + Dist2d(top[k - 1, 0], top[k, 0]);
        double length = acc[^1];
        double width = Enumerable.Range(0, rows).Average(k => Dist2d(top[k, 0], top[k, 1]));
        double frame = bar;
        double pitch = bar + gap;
        double hd = gap / Math.Sqrt(2.0); // meia diagonal do vao (quadrado girado 45 graus)
        if (length < 4 * pitch || width < 2 * frame + (2 * hd) + 0.002)
            return GratingSolid(tr, ms, top, bottom, bar, gap, layer, out mode, out bars, out freeArea);

        Point3d At(Point3d[,] g, double u, double v)
        {
            int k = 0;
            while (k + 2 < rows && acc[k + 1] < u)
                k++;
            double f = Math.Clamp((u - acc[k]) / Math.Max(1e-9, acc[k + 1] - acc[k]), 0, 1);
            Point3d e = Lerp(g[k, 0], g[k + 1, 0], f), ft = Lerp(g[k, 1], g[k + 1, 1], f);
            return Lerp(e, ft, Math.Clamp(v / Math.Max(1e-6, Dist2d(e, ft)), 0, 1));
        }

        // Centros dos vaos: grade nas direcoes a = (u+v)/raiz2 e c = (u-v)/raiz2 (as barras).
        var centers = new List<(double U, double V)>();
        double r2 = Math.Sqrt(2.0);
        double aMax = (length + width) / r2, cMin = -width / r2, cMax = length / r2;
        for (double a = pitch / 2.0; a < aMax; a += pitch)
        {
            for (double c = (Math.Floor(cMin / pitch) * pitch) + (pitch / 2.0); c < cMax; c += pitch)
            {
                double u = (a + c) / r2, v = (a - c) / r2;
                if (u - hd >= frame && u + hd <= length - frame && v - hd >= frame && v + hd <= width - frame)
                    centers.Add((u, v));
            }
        }
        if (centers.Count == 0)
            return GratingSolid(tr, ms, top, bottom, bar, gap, layer, out mode, out bars, out freeArea);
        bars = (int)Math.Round((2.0 * (length + width)) / (pitch * r2));
        freeArea = centers.Count * gap * gap;

        AcadDb.Entity? plate = MeshSolid(tr, ms, top, bottom, layer, out string plateMode);
        if (plate is not AcadDb.Solid3d plateSolid)
            return GratingSolid(tr, ms, top, bottom, bar, gap, layer, out mode, out bars, out freeArea);

        Point3d o = top[0, 0];
        Vector3d shift = new(o.X, o.Y, Math.Floor(o.Z));
        var verts = new Point3dCollection();
        var index = new Int32Collection();
        foreach ((double u, double v) in centers)
        {
            Point3d ct = At(top, u, v), cb = At(bottom, u, v);
            double zt = ct.Z + 0.005, zb = cb.Z - 0.005;
            var ring = new[] { At(top, u + hd, v), At(top, u, v + hd), At(top, u - hd, v), At(top, u, v - hd) };
            // Giro anti-horario visto de cima.
            double area = 0;
            for (int i = 0; i < 4; i++)
                area += (ring[i].X * ring[(i + 1) % 4].Y) - (ring[(i + 1) % 4].X * ring[i].Y);
            if (area < 0)
                Array.Reverse(ring);
            int b0 = verts.Count;
            foreach (Point3d q in ring)
                verts.Add(new Point3d(q.X, q.Y, zt) - shift);
            foreach (Point3d q in ring)
                verts.Add(new Point3d(q.X, q.Y, zb) - shift);
            void Tri(int x0, int x1, int x2)
            {
                index.Add(3);
                index.Add(b0 + x0);
                index.Add(b0 + x1);
                index.Add(b0 + x2);
            }
            Tri(0, 1, 2);
            Tri(0, 2, 3);
            Tri(4, 6, 5);
            Tri(4, 7, 6);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Tri(i, 4 + i, 4 + j);
                Tri(i, 4 + j, j);
            }
        }
        var mesh = new AcadDb.SubDMesh();
        try
        {
            mesh.SetDatabaseDefaults();
            mesh.SetSubDMesh(verts, index, 0);
            using AcadDb.Solid3d holes = mesh.ConvertToSolid(false, true);
            holes.TransformBy(Matrix3d.Displacement(shift));
            plateSolid.BooleanOperation(AcadDb.BooleanOperationType.BoolSubtract, holes);
            mode = $"solido (grelha em X, {centers.Count} vaos)";
            return plateSolid;
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("MFTRAVESSIA", "Grelha em X nao saiu (" + ex.Message + "); feita a de barras transversais.");
            plateSolid.Erase();
            return GratingSolid(tr, ms, top, bottom, bar, gap, layer, out mode, out bars, out freeArea);
        }
        finally
        {
            mesh.Dispose();
        }
    }

    /// <summary>
    /// Grelha metalica de verdade sobre a sarjeta: quadro em volta e barras transversais (de borda a
    /// pe do meio-fio) com os vaos abertos entre elas, num solido so (malha fechada convertida).
    /// top/bottom: grades [linhas ao longo da sarjeta, 2] (borda da pista, pe do meio-fio).
    /// </summary>
    private static AcadDb.Entity? GratingSolid(AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, Point3d[,] top, Point3d[,] bottom,
        double bar, double gap, string layer, out string mode, out int bars, out double freeArea)
    {
        mode = "";
        bars = 0;
        freeArea = 0;
        int rows = top.GetLength(0);
        if (rows < 2)
            return null;
        bar = Math.Max(0.005, bar);
        gap = Math.Max(0.005, gap);
        // Comprimento acumulado ao longo da borda.
        var acc = new double[rows];
        for (int k = 1; k < rows; k++)
            acc[k] = acc[k - 1] + Dist2d(top[k - 1, 0], top[k, 0]);
        double length = acc[^1];
        double width = Enumerable.Range(0, rows).Average(k => Dist2d(top[k, 0], top[k, 1]));
        if (length < 3 * bar || width < 3 * bar)
            return MeshSolid(tr, ms, top, bottom, layer, out mode);

        // Faixas ao longo da sarjeta: quadro, (vao, barra)..., vao, quadro.
        var cells = new List<(double U0, double U1, bool Bar)> { (0, bar, true) };
        double pos = bar;
        while (pos + gap + bar + gap + bar <= length + 1e-9)
        {
            cells.Add((pos, pos + gap, false));
            cells.Add((pos + gap, pos + gap + bar, true));
            pos += gap + bar;
        }
        cells.Add((pos, length - bar, false));
        cells.Add((length - bar, length, true));
        var us = new List<double> { 0 };
        us.AddRange(cells.Select(x => x.U1));
        int nu = us.Count;
        // Transversal: quadro, miolo, quadro (fracoes da largura local).
        double vf = Math.Min(0.45, bar / width);
        double[] vs = { 0, vf, 1 - vf, 1 };
        bool Solid(int i, int j) => i >= 0 && i < cells.Count && j >= 0 && j < 3 && (j != 1 || cells[i].Bar);
        bars = cells.Count(x => x.Bar);
        freeArea = cells.Where(x => !x.Bar).Sum(x => x.U1 - x.U0) * width * (1 - (2 * vf));

        Point3d At(Point3d[,] g, double u, double v)
        {
            int k = 0;
            while (k + 2 < rows && acc[k + 1] < u)
                k++;
            double f = Math.Clamp((u - acc[k]) / Math.Max(1e-9, acc[k + 1] - acc[k]), 0, 1);
            Point3d e = Lerp(g[k, 0], g[k + 1, 0], f), ft = Lerp(g[k, 1], g[k + 1, 1], f);
            return Lerp(e, ft, v);
        }

        Point3d o = top[0, 0];
        Vector3d shift = new(o.X, o.Y, Math.Floor(o.Z));
        var verts = new Point3dCollection();
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < 4; j++)
                verts.Add(At(top, us[i], vs[j]) - shift);
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < 4; j++)
                verts.Add(At(bottom, us[i], vs[j]) - shift);
        int T(int i, int j) => (i * 4) + j;
        int B(int i, int j) => (nu * 4) + (i * 4) + j;

        var faces = new List<int[]>();
        void Wall(int p0, int q0, int pb, int qb)
        {
            faces.Add(new[] { q0, p0, pb });
            faces.Add(new[] { q0, pb, qb });
        }
        for (int i = 0; i < cells.Count; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                if (!Solid(i, j))
                    continue;
                faces.Add(new[] { T(i, j), T(i + 1, j), T(i + 1, j + 1) });
                faces.Add(new[] { T(i, j), T(i + 1, j + 1), T(i, j + 1) });
                faces.Add(new[] { B(i + 1, j + 1), B(i + 1, j), B(i, j) });
                faces.Add(new[] { B(i, j + 1), B(i + 1, j + 1), B(i, j) });
                // Lados da celula no giro do topo: (i,j)->(i+1,j)->(i+1,j+1)->(i,j+1).
                if (!Solid(i, j - 1))
                    Wall(T(i, j), T(i + 1, j), B(i, j), B(i + 1, j));
                if (!Solid(i + 1, j))
                    Wall(T(i + 1, j), T(i + 1, j + 1), B(i + 1, j), B(i + 1, j + 1));
                if (!Solid(i, j + 1))
                    Wall(T(i + 1, j + 1), T(i, j + 1), B(i + 1, j + 1), B(i, j + 1));
                if (!Solid(i - 1, j))
                    Wall(T(i, j + 1), T(i, j), B(i, j + 1), B(i, j));
            }
        }

        Point3d v0 = verts[T(0, 0)], v1 = verts[T(1, 0)], v2 = verts[T(1, 1)];
        if ((v1 - v0).CrossProduct(v2 - v0).Z < 0)
        {
            foreach (int[] fc in faces)
                Array.Reverse(fc);
        }
        var index = new Int32Collection();
        foreach (int[] fc in faces)
        {
            index.Add(3);
            foreach (int i in fc)
                index.Add(i);
        }

        var mesh = new AcadDb.SubDMesh();
        mesh.SetDatabaseDefaults();
        mesh.SetSubDMesh(verts, index, 0);
        mesh.Layer = layer;
        ms.AppendEntity(mesh);
        tr.AddNewlyCreatedDBObject(mesh, true);
        Matrix3d back = Matrix3d.Displacement(shift);
        try
        {
            AcadDb.Solid3d solid = mesh.ConvertToSolid(false, true);
            CleanSolid(solid);
            solid.SetDatabaseDefaults();
            solid.Layer = layer;
            solid.TransformBy(back);
            ms.AppendEntity(solid);
            tr.AddNewlyCreatedDBObject(solid, true);
            mesh.Erase();
            mode = $"solido (grelha com {bars} barras)";
            return solid;
        }
        catch (System.Exception ex)
        {
            // Sem a grelha vazada: fica a chapa (o volume de aco nao bate, mas a peca existe).
            mesh.Erase();
            PluginLog.Aviso("MFTRAVESSIA", "Grelha vazada nao virou solido; ficou a chapa: " + ex.Message);
            AcadDb.Entity? plate = MeshSolid(tr, ms, top, bottom, layer, out mode);
            mode = "chapa lisa (a grelha vazada falhou: " + ex.Message + ")";
            return plate;
        }
    }

    /// <summary>    /// Solido fechado a partir de duas grades (topo e base) de mesmo tamanho: malha de triangulos
    /// (sempre planos) convertida em Solid3d. Montada perto da origem (coordenadas UTM perdem
    /// precisao no modelador) e levada para o lugar depois. Se a conversao falhar, fica a malha.
    /// </summary>
    private static AcadDb.Entity? MeshSolid(AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, Point3d[,] top, Point3d[,] bottom,
        string layer, out string mode)
    {
        int rows = top.GetLength(0), cols = top.GetLength(1);
        mode = "";
        if (rows < 2 || cols < 2)
            return null;
        Point3d o = top[0, 0];
        Vector3d shift = new(o.X, o.Y, Math.Floor(o.Z));
        var verts = new Point3dCollection();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                verts.Add(top[r, c] - shift);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                verts.Add(bottom[r, c] - shift);
        int T(int r, int c) => (r * cols) + c;
        int B(int r, int c) => (rows * cols) + (r * cols) + c;

        var faces = new List<int[]>();
        for (int r = 0; r + 1 < rows; r++)
        {
            for (int c = 0; c + 1 < cols; c++)
            {
                faces.Add(new[] { T(r, c), T(r, c + 1), T(r + 1, c + 1) });
                faces.Add(new[] { T(r, c), T(r + 1, c + 1), T(r + 1, c) });
                faces.Add(new[] { B(r + 1, c + 1), B(r, c + 1), B(r, c) });
                faces.Add(new[] { B(r + 1, c), B(r + 1, c + 1), B(r, c) });
            }
        }

        // Paredes: bordas do topo no mesmo giro dos triangulos de cima (p -> q), parede q, p, p', q'.
        var boundary = new List<(int r0, int c0, int r1, int c1)>();
        for (int c = 0; c + 1 < cols; c++) boundary.Add((0, c, 0, c + 1));
        for (int r = 0; r + 1 < rows; r++) boundary.Add((r, cols - 1, r + 1, cols - 1));
        for (int c = cols - 1; c > 0; c--) boundary.Add((rows - 1, c, rows - 1, c - 1));
        for (int r = rows - 1; r > 0; r--) boundary.Add((r, 0, r - 1, 0));
        foreach ((int r0, int c0, int r1, int c1) in boundary)
        {
            int p = T(r0, c0), q = T(r1, c1), pb = B(r0, c0), qb = B(r1, c1);
            faces.Add(new[] { q, p, pb });
            faces.Add(new[] { q, pb, qb });
        }

        // Topo virado para cima; se nao, inverte tudo.
        Point3d v0 = verts[T(0, 0)], v1 = verts[T(0, 1)], v2 = verts[T(1, 1)];
        if ((v1 - v0).CrossProduct(v2 - v0).Z < 0)
        {
            foreach (int[] f in faces)
                Array.Reverse(f);
        }

        var index = new Int32Collection();
        foreach (int[] f in faces)
        {
            index.Add(3);
            foreach (int i in f)
                index.Add(i);
        }

        var mesh = new AcadDb.SubDMesh();
        mesh.SetDatabaseDefaults();
        mesh.SetSubDMesh(verts, index, 0);
        mesh.Layer = layer;
        ms.AppendEntity(mesh);
        tr.AddNewlyCreatedDBObject(mesh, true);
        Matrix3d back = Matrix3d.Displacement(shift);
        try
        {
            AcadDb.Solid3d solid = mesh.ConvertToSolid(false, true);
            CleanSolid(solid);
            solid.SetDatabaseDefaults();
            solid.Layer = layer;
            solid.TransformBy(back);
            ms.AppendEntity(solid);
            tr.AddNewlyCreatedDBObject(solid, true);
            mesh.Erase();
            mode = $"solido ({rows}x{cols} pontos)";
            return solid;
        }
        catch (System.Exception ex)
        {
            mesh.TransformBy(back);
            mode = $"malha (a conversao em solido falhou: {ex.Message})";
            PluginLog.Aviso("MFTRAVESSIA", "Conversao em solido falhou, ficou a malha: " + ex.Message);
            return mesh;
        }
    }

    // ------------------------------------------------------------------
    // XData, Property Set, layers
    // ------------------------------------------------------------------

    /// <summary>
    /// Renumeracao dos rebaixos (2.142.0): troca nas travessias/unioes o rotulo dos rebaixos ligados (R03 ... -> R07 ...).
    /// Devolve quantas travessias mudaram. Na transacao do chamador.
    /// </summary>
    internal static int Relabel(AcadDb.Transaction tr, AcadDb.Database db, IReadOnlyDictionary<string, string> map)
    {
        int n = 0;
        foreach ((AcadDb.ObjectId id, Stored d) in FindAll(db))
        {
            bool a = map.TryGetValue(d.LabelA, out string? na), b = map.TryGetValue(d.LabelB, out string? nb);
            if (!a && !b)
                continue;
            if (tr.GetObject(id, AcadDb.OpenMode.ForWrite) is not AcadDb.Entity e)
                continue;
            if (a)
                d.LabelA = na!;
            if (b)
                d.LabelB = nb!;
            e.XData = PlatoXData(d);
            n++;
        }
        return n;
    }

    private static AcadDb.ResultBuffer PartXData(string id, string part) => new(
        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marker),
        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, id),
        new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, part));

    private static AcadDb.ResultBuffer PlatoXData(Stored d)
    {
        TravessiaParams p = d.Params;
        string S(string v) => string.IsNullOrEmpty(v) ? "-" : v;
        return new AcadDb.ResultBuffer(
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marker),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, d.Id),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, PartPlato),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)p.Tipo),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.Altura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.Plataforma),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.Rampa),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(p.Tampa ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.TampaEspessura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.Origin.X),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.Origin.Y),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.CorridorA)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.BaselineA)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.SubassemblyA)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(d.LeftA ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.LabelA)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.CorridorB)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.BaselineB)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.SubassemblyB)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(d.LeftB ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.LabelB)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(d.UnionId)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)d.OuterSign),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, S(p.Superficie)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)p.Cobertura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.GrelhaEspessura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(p.Vigas ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.VigaLargura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.VigaAltura),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.VigaEnterrada),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.VigaRecuo),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.GrelhaBarra),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.GrelhaVao),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.GrelhaExtensao),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, p.GrelhaFolgaMF),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(p.Esconsa ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.AnchorA?.X ?? 0.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.AnchorA?.Y ?? 0.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.AnchorB?.X ?? 0.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.AnchorB?.Y ?? 0.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(p.RampasPerpendiculares ? 1 : 0)),
            // 2.122.0: nivel do plato x topo do meio-fio rebaixado na borda (menor e maior diferenca, m; -99 = nao medido)
            // e quantos pontos da borda encostam em meio-fio nao rebaixado (so na uniao).
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.CurbLevelMin ?? -99.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.CurbLevelMax ?? -99.0),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)Math.Min(short.MaxValue, d.CurbNotLowered)),
            // 2.146.0: triangulos na rampa (0 = braco sem triangulos, ex. saida de via de mao unica).
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(d.Params.Triangulos ? 1 : 0)),
            // 2.146.0: braco de cruzamento pelos cliques (borda = reta entre os Anchor) e a faixa reta (de/ate, m da borda).
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(d.Params.BordaClicada ? 1 : 0)),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.Params.FaixaDe),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataReal, d.Params.FaixaAte),
            // 2.166.0: travessia perpendicular com rebaixos desalinhados (faixa reta cobrindo os dois).
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger16, (short)(d.Params.FaixaPerpendicular ? 1 : 0)));
    }

    /// <summary>Le os dados da travessia gravados no solido do plato (null se nao for um).</summary>
    public static Stored? ReadStored(AcadDb.DBObject obj)
    {
        AcadDb.ResultBuffer? rb = obj.GetXDataForApplication(RegApp);
        if (rb is null)
            return null;
        AcadDb.TypedValue[] v = rb.AsArray();
        rb.Dispose();
        if (v.Length < 22 || (v[1].Value as string) != Marker || (v[3].Value as string) != PartPlato)
            return null;
        string S(int i) => v[i].Value as string is string s && s != "-" ? s : "";
        double D(int i) => Convert.ToDouble(v[i].Value, CultureInfo.InvariantCulture);
        bool B(int i) => Convert.ToInt32(v[i].Value, CultureInfo.InvariantCulture) != 0;
        return new Stored
        {
            Id = S(2),
            Params = new TravessiaParams
            {
                Tipo = (TravessiaTipo)Convert.ToInt32(v[4].Value, CultureInfo.InvariantCulture),
                Altura = D(5),
                Plataforma = D(6),
                Rampa = D(7),
                Tampa = B(8),
                TampaEspessura = D(9),
                Superficie = v.Length >= 25 ? S(24) : "",
                // Travessias de antes da 1.18: tampa de concreto e sem vigas (como foram desenhadas).
                Cobertura = v.Length >= 32 ? Convert.ToInt32(v[25].Value, CultureInfo.InvariantCulture) : 1,
                GrelhaEspessura = v.Length >= 32 ? D(26) : 0.03,
                Vigas = v.Length >= 32 && B(27),
                VigaLargura = v.Length >= 32 ? D(28) : 0.15,
                VigaAltura = v.Length >= 32 ? D(29) : 0.30,
                VigaEnterrada = v.Length >= 32 ? D(30) : 0.5,
                VigaRecuo = v.Length >= 32 ? D(31) : 0.0,
                GrelhaBarra = v.Length >= 34 ? D(32) : 0.02,
                GrelhaVao = v.Length >= 34 ? D(33) : 0.03,
                GrelhaExtensao = v.Length >= 35 ? D(34) : 0.0,
                GrelhaFolgaMF = v.Length >= 36 ? D(35) : 0.0,
                Esconsa = v.Length >= 41 && B(36),
                RampasPerpendiculares = v.Length >= 42 && B(41),
                Triangulos = v.Length < 46 || B(45),
                BordaClicada = v.Length >= 49 && B(46),
                FaixaDe = v.Length >= 49 ? D(47) : 0.0,
                FaixaAte = v.Length >= 49 ? D(48) : 0.0,
                FaixaPerpendicular = v.Length >= 50 && B(49)
            },
            Origin = new Point3d(D(10), D(11), 0),
            CorridorA = S(12),
            BaselineA = S(13),
            SubassemblyA = S(14),
            LeftA = B(15),
            LabelA = S(16),
            CorridorB = S(17),
            BaselineB = S(18),
            SubassemblyB = S(19),
            LeftB = B(20),
            LabelB = S(21),
            UnionId = v.Length >= 24 ? S(22) : "",
            OuterSign = v.Length >= 24 ? Convert.ToInt32(v[23].Value, CultureInfo.InvariantCulture) : 0,
            AnchorA = v.Length >= 41 && B(36) ? new Point3d(D(37), D(38), 0) : null,
            AnchorB = v.Length >= 41 && B(36) ? new Point3d(D(39), D(40), 0) : null,
            CurbLevelMin = v.Length >= 45 && D(42) > -98 ? D(42) : null,
            CurbLevelMax = v.Length >= 45 && D(43) > -98 ? D(43) : null,
            CurbNotLowered = v.Length >= 45 ? Convert.ToInt32(v[44].Value, CultureInfo.InvariantCulture) : 0
        };
    }

    /// <summary>Id da travessia e parte (null se o objeto nao e de travessia).</summary>
    public static (string Id, string Part)? PartOf(AcadDb.DBObject obj)
    {
        AcadDb.ResultBuffer? rb = obj.GetXDataForApplication(RegApp);
        if (rb is null)
            return null;
        AcadDb.TypedValue[] v = rb.AsArray();
        rb.Dispose();
        if (v.Length < 4 || (v[1].Value as string) != Marker)
            return null;
        return ((v[2].Value as string) ?? "", (v[3].Value as string) ?? "");
    }

    /// <summary>Todos os solidos de plato do desenho com os dados guardados.</summary>
    public static List<(AcadDb.ObjectId Id, Stored Data)> FindAll(AcadDb.Database db)
    {
        var list = new List<(AcadDb.ObjectId, Stored)>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId id in ms)
        {
            if (id.IsErased)
                continue;
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.Entity e && ReadStored(e) is Stored s)
                list.Add((id, s));
        }
        tr.Commit();
        return list;
    }

    private static int Erase(AcadDb.Transaction tr, AcadDb.Database db, string id)
    {
        int n = 0;
        var bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);
        foreach (AcadDb.ObjectId oid in ms)
        {
            if (oid.IsErased)
                continue;
            if (tr.GetObject(oid, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e)
                continue;
            (string Id, string Part)? part = PartOf(e);
            if (part is not null && part.Value.Id == id)
            {
                try
                {
                    e.UpgradeOpen();
                    e.Erase();
                    n++;
                }
                catch (System.Exception ex)
                {
                    PluginLog.Aviso("MFTRAVESSIA", $"Nao deu para apagar uma parte antiga da travessia {id} (layer trancada?): {ex.Message}");
                }
            }
        }
        return n;
    }

    private static void EnsureLayer(AcadDb.Transaction tr, AcadDb.Database db, string name, short color, string description)
    {
        var lt = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (lt.Has(name))
            return;
        lt.UpgradeOpen();
        var ltr = new AcadDb.LayerTableRecord
        {
            Name = name,
            Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(ColorMethod.ByAci, color),
            Description = description
        };
        lt.Add(ltr);
        tr.AddNewlyCreatedDBObject(ltr, true);
    }

    private static void EnsureRegApp(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var rat = (AcadDb.RegAppTable)tr.GetObject(db.RegAppTableId, AcadDb.OpenMode.ForRead);
        if (rat.Has(RegApp))
            return;
        rat.UpgradeOpen();
        var r = new AcadDb.RegAppTableRecord { Name = RegApp };
        rat.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    /// <summary>Classe IFC 4.3 sugerida para cada peca (a mesma da planilha de mapeamento do plugin).</summary>
    public static string IfcClassFor(string part) =>
        part.StartsWith("GRELHA", StringComparison.Ordinal) || part.StartsWith("TAMPA", StringComparison.Ordinal) || part == "UNIAO_TAMPA" ? "IfcPlate.COVER_PLATE"
        : part.StartsWith("VIGA", StringComparison.Ordinal) ? "IfcFooting.FOOTING_BEAM"
        : part.EndsWith("_3D", StringComparison.Ordinal) ? "IfcSurfaceFeature.PAVEMENTSURFACEMARKING"
        : "IfcPavement.RIGID";

    /// <summary>Codigo curto da travessia (T01...), na mesma ordem do painel (pelos rebaixos dela).</summary>
    public static string CodeOf(AcadDb.Database db, Stored d)
    {
        try
        {
            static int Num(string label)
            {
                string digits = new(label.Skip(1).TakeWhile(char.IsDigit).ToArray());
                return int.TryParse(digits, out int n) ? n : int.MaxValue;
            }
            List<Stored> all = FindAll(db).Select(x => x.Data).GroupBy(x => x.Id).Select(x => x.First())
                .OrderBy(x => Math.Min(Num(x.LabelA), Num(x.LabelB))).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
            if (!all.Any(x => x.Id == d.Id))
                all.Add(d);
            int i = all.FindIndex(x => x.Id == d.Id);
            return "T" + (i + 1).ToString("00", CultureInfo.InvariantCulture);
        }
        catch
        {
            return "";
        }
    }

    private static Dictionary<string, object> PropertyValues(Stored d, TravessiaGeometry g, string what) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["ID"] = d.Id,
        ["Versao"] = C3DVersions.MfRebaixo,
        ["Objeto"] = what,
        ["Tipo"] = d.Params.Tipo == TravessiaTipo.Elevada ? "Travessia elevada" : "Travessia semi-elevada",
        ["Altura_Plato"] = Math.Round((g.HeightA + g.HeightB) / 2.0, 3),
        ["Largura_Plataforma"] = d.Params.Plataforma,
        ["Comprimento_Rampa"] = d.Params.Rampa,
        ["Extensao_Travessia"] = Math.Round(g.WidthAtAxis, 3),
        ["Elevacao_Topo_Centro"] = Math.Round(g.TopElevationAtCenter, 3),
        ["Tampa_Sarjeta"] = d.Params.Tampa ? (d.Params.Grelha ? $"Grelha metalica, {N(d.Params.GrelhaEspessura)} m" : $"Concreto, {N(d.Params.TampaEspessura)} m") : "Sem cobertura",
        ["Rebaixo_A"] = d.LabelA,
        ["Rebaixo_B"] = d.LabelB,
        ["Esconsidade"] = Math.Round(g.SkewDeg, 1)
    };

    private static readonly (string Name, AecPropData.DataType Type)[] PsFields =
    {
        ("ID", AecPropData.DataType.Text), ("Versao", AecPropData.DataType.Text), ("Objeto", AecPropData.DataType.Text),
        ("Tipo", AecPropData.DataType.Text), ("Altura_Plato", AecPropData.DataType.Real), ("Largura_Plataforma", AecPropData.DataType.Real),
        ("Comprimento_Rampa", AecPropData.DataType.Real), ("Extensao_Travessia", AecPropData.DataType.Real),
        ("Elevacao_Topo_Centro", AecPropData.DataType.Real), ("Tampa_Sarjeta", AecPropData.DataType.Text),
        ("Rebaixo_A", AecPropData.DataType.Text), ("Rebaixo_B", AecPropData.DataType.Text),
        ("Material", AecPropData.DataType.Text), ("Comprimento", AecPropData.DataType.Real), ("Largura", AecPropData.DataType.Real),
        ("Altura_Espessura", AecPropData.DataType.Real), ("Area", AecPropData.DataType.Real), ("Volume", AecPropData.DataType.Real),
        ("Quantidade", AecPropData.DataType.Integer), ("Barras", AecPropData.DataType.Integer), ("Area_Livre", AecPropData.DataType.Real), ("Esconsidade", AecPropData.DataType.Real),
        ("Peca", AecPropData.DataType.Text), ("Classe_IFC", AecPropData.DataType.Text), ("Codigo_Travessia", AecPropData.DataType.Text)
    };

    /// <summary>Property Set C3D_TRAVESSIA (para a federacao BIM). Falha nao cancela o desenho.</summary>
    private static bool TryPropertySet(AcadDb.Transaction tr, AcadDb.Database db, AcadDb.Solid3d solid, Dictionary<string, object> values, out string message)
    {
        message = "";
        try
        {
            var dictionary = new AecPropDb.DictionaryPropertySetDefinitions(db);
            AecPropDb.PropertySetDefinition definition;
            AcadDb.ObjectId definitionId;
            if (dictionary.Has(PropertySetName, tr))
            {
                definitionId = dictionary.GetAt(PropertySetName);
                definition = (AecPropDb.PropertySetDefinition)tr.GetObject(definitionId, AcadDb.OpenMode.ForWrite, false);
                AddFields(db, definition);
            }
            else
            {
                definition = new AecPropDb.PropertySetDefinition();
                definition.SetToStandard(db);
                definition.SubSetDatabaseDefaults(db);
                definition.Description = "Travessia elevada/semi-elevada entre rebaixos (Civil3D2026Plugin, MFTRAVESSIA).";
                definition.SetAppliesToFilter(new StringCollection { RXObject.GetClass(typeof(AcadDb.Solid3d)).Name }, false);
                AddFields(db, definition);
                dictionary.AddNewRecord(PropertySetName, definition);
                tr.AddNewlyCreatedDBObject(definition, true);
                definitionId = definition.ObjectId;
            }

            AcadDb.ObjectId psId;
            try
            {
                psId = AecPropDb.PropertyDataServices.GetPropertySet(solid, definitionId);
            }
            catch
            {
                psId = AcadDb.ObjectId.Null;
            }
            if (psId.IsNull)
            {
                AecPropDb.PropertyDataServices.AddPropertySet(solid, definitionId);
                psId = AecPropDb.PropertyDataServices.GetPropertySet(solid, definitionId);
            }
            if (tr.GetObject(psId, AcadDb.OpenMode.ForWrite, false) is not AecPropDb.PropertySet ps)
            {
                message = "Property Set nao abriu.";
                return false;
            }
            foreach ((string name, object value) in values)
                ps.SetAt(ps.PropertyNameToId(name), value);
            return true;
        }
        catch (System.Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    private static void AddFields(AcadDb.Database db, AecPropDb.PropertySetDefinition definition)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AecPropDb.PropertyDefinition pd in definition.Definitions)
            existing.Add(pd.Name);
        foreach ((string name, AecPropData.DataType type) in PsFields)
        {
            if (existing.Contains(name))
                continue;
            var pd = new AecPropDb.PropertyDefinition();
            pd.SetToStandard(db);
            pd.SubSetDatabaseDefaults(db);
            pd.Name = name;
            pd.DataType = type;
            pd.IsVisible = true;
            definition.Definitions.Add(pd);
        }
    }
}
