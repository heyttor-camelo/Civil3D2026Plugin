using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Etapa 2 dos objetos do Civil: perfis.
/// - No alinhamento do eixo: perfil do terreno (da superficie escolhida) e um greide de projeto
///   (perfil por layout, reta do inicio ao fim na elevacao do terreno) que o usuario edita. Dali em
///   diante o plugin so mexe nele quando o eixo muda de ponta, de sentido ou de estaca inicial (Acompanhar).
/// - Tambem no eixo, nas vias secundarias: o greide amarrado, o do usuario ja com a chegada nas
///   principais. O do usuario nunca muda por causa delas.
/// - No curb return: perfil no pe do meio-fio, com a rampa de uma via numa ponta e a da outra na outra.
/// - No bordo do pavimento (encontro com a sarjeta; sem sarjeta, na face do meio-fio): perfil
///   offset dinamico do Civil, ligado ao greide (amarrado, onde ha) pela declividade transversal,
///   que nas curvas superelevadas muda de estaca em estaca (OffsetParameters.Stations).
///   Se a API do Civil instalado nao criar o offset dinamico, o plugin calcula o perfil (greide -
///   i x afastamento) e o refaz a cada atualizacao.
/// Os perfis levam XData do modulo (CIVIL/PERFIL) e sao reconhecidos por ela, nao pelo nome.
/// Terreno e greide saem junto com os alinhamentos (Sync); o resto depende das elevacoes da rede,
/// que se leem dos greides ja gravados (Amarrar).
/// </summary>
internal static class ViarioCivilProfiles
{
    public const string KindProfile = "PERFIL";
    public const string LayerProfile = "VIARIO-C3D-PERFIL";

    public const string RoleTerrain = "TERRENO";
    public const string RoleGrade = "GREIDE";
    public const string RolePavement = "PAV";

    /// <summary>Greide da via amarrado nas principais.</summary>
    public const string RoleTied = "AMARRADO";

    /// <summary>Curb return.</summary>
    public const string RoleCurb = "CR";

    private const string MethodOffset = "OFFSET";
    private const string MethodCalc = "CALC";
    private const string MethodLayout = "LAYOUT";

    internal sealed class Report
    {
        public int TerrainCreated, GradeCreated, PavementCreated, PavementKept, PavementCalc, Erased;
        public int TiedCreated, TiedUpdated, CurbCreated, CurbUpdated;

        /// <summary>Bordos do pavimento que ainda seguem o greide sem a amarracao (ligados antes dela existir).</summary>
        public int PavementUntied;

        public List<string> Messages { get; } = new();

        public override string ToString() =>
            $"Perfis: terreno +{TerrainCreated} | greide +{GradeCreated} | greide amarrado +{TiedCreated}/~{TiedUpdated} | curb returns +{CurbCreated}/~{CurbUpdated} | " +
            $"bordo do pavimento +{PavementCreated} (mantidos {PavementKept}; calculados pelo plugin {PavementCalc}) | removidos {Erased}";
    }

    private sealed class Existing
    {
        public AcadDb.ObjectId Id;
        public string Role = "";
        public int Side;
        public string Geom = "";
        public string Method = "";
    }

    /// <summary>
    /// Cria/mantem o terreno e o greide dos eixos do plano. Chamado dentro da transacao do
    /// ViarioCivil.Sync, depois dos alinhamentos.
    /// </summary>
    public static Report Sync(AcadDb.Transaction tr, AcadDb.Database db, CivilDocument cdoc, CivilPlan plan,
        IReadOnlyDictionary<string, AcadDb.ObjectId> axisIds, ViarioStore.CivilProfiles settings)
    {
        Report report = new();
        AcadDb.ObjectId layerId = EnsureLayer(tr, db);
        AcadDb.ObjectId styleEg = PickStyle(tr, cdoc.Styles.ProfileStyles, "Existing", "Terreno", "Existente", "EG");
        AcadDb.ObjectId styleFg = PickStyle(tr, cdoc.Styles.ProfileStyles, "Design", "Projeto", "Greide", "Layout", "FG");
        AcadDb.ObjectId labelId = PickStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, "No Labels", "Sem", "_No");
        AcadDb.ObjectId surfaceId = FindSurface(tr, cdoc, settings.Surface);
        if (settings.Surface.Length > 0 && surfaceId.IsNull)
            report.Messages.Add($"Superficie \"{settings.Surface}\" nao existe no desenho: perfis de terreno nao criados.");

        foreach (AxisInput axis in plan.Axes)
        {
            if (!axisIds.TryGetValue(axis.Key, out AcadDb.ObjectId alId) || alId.IsNull || alId.IsErased)
                continue;

            try
            {
                CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(alId, AcadDb.OpenMode.ForRead);
                List<Existing> existing = Read(tr, al);

                // ---------- Terreno ----------
                AcadDb.ObjectId terrainId = AcadDb.ObjectId.Null;
                Existing? terrain = existing.FirstOrDefault(e => e.Role == RoleTerrain);
                if (terrain is not null && (surfaceId.IsNull || !string.Equals(terrain.Geom, settings.Surface, StringComparison.OrdinalIgnoreCase)))
                {
                    Erase(tr, terrain.Id, report);
                    existing.Remove(terrain);
                    terrain = null;
                }

                if (terrain is not null)
                {
                    terrainId = terrain.Id;
                }
                else if (!surfaceId.IsNull)
                {
                    terrainId = CivilDb.Profile.CreateFromSurface(Unique(tr, al, $"{al.Name} - Terreno"), alId, surfaceId, layerId, styleEg, labelId);
                    Tag(tr, terrainId, axis.Key, RoleTerrain, 0, settings.Surface, "SUPERFICIE");
                    report.TerrainCreated++;
                }

                // ---------- Greide ----------
                if (existing.All(e => e.Role != RoleGrade))
                {
                    AcadDb.ObjectId gradeId = CivilDb.Profile.CreateByLayout(Unique(tr, al, $"{al.Name} - Greide"), alId, layerId, styleFg, labelId);
                    CivilDb.Profile g = (CivilDb.Profile)tr.GetObject(gradeId, AcadDb.OpenMode.ForWrite);
                    double z0 = 0.0, z1 = 0.0;
                    if (!terrainId.IsNull && tr.GetObject(terrainId, AcadDb.OpenMode.ForRead, false) is CivilDb.Profile t)
                    {
                        z0 = ElevationOrDefault(t, al.StartingStation, 0.0);
                        z1 = ElevationOrDefault(t, al.EndingStation, z0);
                    }

                    g.PVIs.AddPVI(al.StartingStation, z0);
                    g.PVIs.AddPVI(al.EndingStation, z1);
                    Ver(tr, g, axis, al, lancado: true);
                    report.GradeCreated++;
                }
            }
            catch (System.Exception ex)
            {
                report.Messages.Add($"Perfis do eixo {axis.Key}: {ex.Message}");
            }
        }

        return report;
    }

    // ------------------------------------------------------------------
    // O greide do usuario quando o eixo muda
    // ------------------------------------------------------------------

    /// <summary>
    /// Como o plugin viu o greide pela ultima vez, guardado na marca dele: e o que diz se depois a estaca inicial do eixo
    /// mudou, se o Civil levou o greide junto e se o usuario ja mexeu nele.
    /// </summary>
    /// <param name="Inicio">Estaca inicial do alinhamento.</param>
    /// <param name="Comeco">Distancia do comeco do eixo ate a primeira PVI.</param>
    /// <param name="Lancado">Impressao das PVIs, enquanto elas sao as que o plugin lancou (vazio = editadas).</param>
    private sealed record Visto(double Inicio, double Comeco, string Lancado)
    {
        private const string Nome = "VISTO";

        public static Visto? Ler(string texto) =>
            texto.Split('|') is [Nome, var inicio, var comeco, var lancado] &&
            double.TryParse(inicio, NumberStyles.Float, CultureInfo.InvariantCulture, out double i) &&
            double.TryParse(comeco, NumberStyles.Float, CultureInfo.InvariantCulture, out double c)
                ? new Visto(i, c, lancado)
                : null;

        public override string ToString() => string.Join('|', Nome, F(Inicio), F(Comeco), Lancado);
    }

    /// <summary>Um eixo antes de a geometria dele mudar, e as PVIs do greide com as estacas contadas do comeco dele.</summary>
    internal sealed record Anterior(GPath Caminho, List<Pvi> Greide);

    /// <summary>Le o eixo e o greide antes de o alinhamento ser refeito. Nulo = nao ha greide para acompanhar.</summary>
    public static Anterior? Antes(AcadDb.Transaction tr, CivilDb.Alignment al)
    {
        try
        {
            if (Read(tr, al).FirstOrDefault(e => e.Role == RoleGrade) is not Existing grade ||
                tr.GetObject(grade.Id, AcadDb.OpenMode.ForRead) is not CivilDb.Profile { PVIs.Count: > 1 } p || ViarioCivil.PathOf(al) is not GPath caminho)
            {
                return null;
            }

            return new Anterior(caminho, LerPvis(p, Origem(p, al, Visto.Ler(grade.Geom))));
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Viario", $"{al.Name}: o greide nao vai acompanhar esta mudanca do eixo ({ex.Message}).");
            return null;
        }
    }

    /// <summary>
    /// Leva os greides para os eixos que mudaram (ver ViarioPerfis.NoEixoNovo); com outra estaca inicial, o greide vai junto
    /// com ela. Chamado antes de ler as elevacoes.
    /// </summary>
    /// <param name="olhar">So le, sem o documento travado: nulo se algum greide tem de ser levado.</param>
    /// <returns>Impressao das estacas iniciais dos eixos: as PVIs dos perfis calculados dependem delas.</returns>
    public static string? Acompanhar(AcadDb.Database db, ViarioCivil.Report civil, ViarioStore.CivilProfiles settings, List<string> mensagens, bool olhar = false)
    {
        Impressao inicios = new();
        List<string> foram = new();
        using LeituraCurta? leitura = olhar ? new LeituraCurta(db) : null;
        using AcadDb.Transaction? propria = olhar ? null : db.TransactionManager.StartTransaction();
        AcadDb.Transaction tr = leitura?.Tr ?? propria!;
        foreach (AxisInput axis in civil.Plan?.Axes ?? new List<AxisInput>())
        {
            if (!civil.AxisIds.TryGetValue(axis.Key, out AcadDb.ObjectId alId) || alId.IsNull || alId.IsErased)
                continue;
            CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(alId, AcadDb.OpenMode.ForRead);
            inicios.Junta(al.StartingStation);
            if (Read(tr, al).FirstOrDefault(e => e.Role == RoleGrade) is not Existing grade ||
                tr.GetObject(grade.Id, AcadDb.OpenMode.ForRead) is not CivilDb.Profile { PVIs.Count: > 1 } p)
            {
                continue;
            }

            Visto? visto = Visto.Ler(grade.Geom);
            Anterior? antes = civil.Antes.GetValueOrDefault(axis.Key);
            double comeco = p.StartingStation - al.StartingStation;
            if (antes is null && visto is not null && Math.Abs(visto.Inicio - al.StartingStation) < 1e-3 && Math.Abs(visto.Comeco - comeco) < 1e-3)
                continue;
            if (olhar)
                return null;

            try
            {
                CivilDb.Surface? terreno = Terreno(tr, db, settings);

                // Numa transacao propria: ou o greide vai inteiro, ou fica como estava.
                using AcadDb.Transaction dele = db.TransactionManager.StartTransaction();
                p = (CivilDb.Profile)dele.GetObject(grade.Id, AcadDb.OpenMode.ForWrite, false, true);
                string? como = Levar(p, axis, al, visto, antes, terreno, out bool lancado);
                Ver(dele, p, axis, al, lancado);
                dele.Commit();
                if (como is not null)
                    foram.Add(al.Name + como);
            }
            catch (System.Exception ex)
            {
                mensagens.Add($"{al.Name}: o eixo mudou e o greide ficou como estava ({ex.Message}). Confira as PVIs dele.");
                Tag(tr, grade.Id, axis.Key, RoleGrade, 0, new Visto(al.StartingStation, comeco, string.Empty).ToString(), MethodLayout);
            }
        }

        propria?.Commit();
        if (foram.Count > 0)
            mensagens.Add("Greide levado com o eixo: " + string.Join(", ", foram.Take(8)) + (foram.Count > 8 ? $" e mais {foram.Count - 8}" : "") + ".");
        return inicios.ToString();
    }

    /// <summary>Guarda no greide o que o proximo Acompanhar precisa saber.</summary>
    private static void Ver(AcadDb.Transaction tr, CivilDb.Profile greide, AxisInput axis, CivilDb.Alignment al, bool lancado)
    {
        List<Pvi> pvis = LerPvis(greide, al.StartingStation);
        Tag(tr, greide.ObjectId, axis.Key, RoleGrade, 0, new Visto(al.StartingStation, pvis[0].S, lancado ? ViarioPerfis.Marca(pvis) : string.Empty).ToString(), MethodLayout);
    }

    /// <summary>
    /// De que estaca as PVIs estao contando. Com outra estaca inicial no eixo, o Civil leva uns greides junto e deixa outros
    /// (o de duas PVIs, por exemplo) nas estacas antigas.
    /// </summary>
    private static double Origem(CivilDb.Profile p, CivilDb.Alignment al, Visto? visto)
    {
        double inicio = al.StartingStation, de = p.StartingStation;

        // Greide de antes de o plugin guardar isto: se ele tem o comprimento do eixo, comeca com ele.
        if (visto is null)
            return Math.Abs(p.EndingStation - de - (al.EndingStation - inicio)) < 0.01 ? de : inicio;
        return Math.Abs(de - inicio - visto.Comeco) >= 0.01 && Math.Abs(de - visto.Inicio - visto.Comeco) < 0.01 ? visto.Inicio : inicio;
    }

    /// <summary>Superficie em que os greides sao lancados (nulo = nenhuma).</summary>
    private static CivilDb.Surface? Terreno(AcadDb.Transaction tr, AcadDb.Database db, ViarioStore.CivilProfiles settings) =>
        FindSurface(tr, CivilDocument.GetCivilDocument(db), settings.Surface) is { IsNull: false } id ? tr.GetObject(id, AcadDb.OpenMode.ForRead, false) as CivilDb.Surface : null;

    /// <summary>
    /// As PVIs que o greide vai ter num eixo que ainda esta sendo puxado: o alinhamento e o greide dele so mudam quando ele
    /// e solto. Nulo = o alinhamento ja e o deste eixo, ou o greide nao e o do modulo.
    /// </summary>
    public static List<Pvi>? Previsto(AcadDb.Transaction tr, CivilDb.Alignment al, CivilDb.Profile greide, AxisInput axis)
    {
        if (ViarioCivil.MesmaGeometria(al, axis.Path) || Read(tr, al).FirstOrDefault(e => e.Role == RoleGrade) is not Existing grade || grade.Id != greide.ObjectId ||
            Antes(tr, al) is not Anterior antes)
        {
            return null;
        }

        CivilDb.Surface? terreno = Terreno(tr, al.Database, ViarioStore.LoadCivilProfiles(al.Database));
        return ViarioPerfis.NoEixoNovo(antes.Greide, antes.Caminho, axis.Path, Lancado(antes, Visto.Ler(grade.Geom), terreno), q => NoTerreno(terreno, q));
    }

    /// <summary>Se o greide ainda e a reta que o plugin lancou. Sem a marca dela, e a que vai do terreno de uma ponta ao da outra.</summary>
    private static bool Lancado(Anterior antes, Visto? visto, CivilDb.Surface? terreno)
    {
        bool DoTerreno(Pvi v, double s) => Math.Abs(v.S - s) < 0.01 && NoTerreno(terreno, antes.Caminho.PointAt(s)) is double z && Math.Abs(v.Z - z) < 0.002;
        return visto is null
            ? antes.Greide.Count == 2 && DoTerreno(antes.Greide[0], 0.0) && DoTerreno(antes.Greide[1], antes.Caminho.Length)
            : visto.Lancado.Length > 0 && ViarioPerfis.Marca(antes.Greide) == visto.Lancado;
    }

    /// <summary>Poe o greide no lugar dele no eixo de agora. Devolve o que dizer alem do nome do eixo (nulo = ja estava).</summary>
    private static string? Levar(CivilDb.Profile p, AxisInput axis, CivilDb.Alignment al, Visto? visto, Anterior? antes, CivilDb.Surface? terreno, out bool lancado)
    {
        double inicio = al.StartingStation;
        Anterior de = antes ?? new Anterior(axis.Path, LerPvis(p, Origem(p, al, visto)));
        lancado = Lancado(de, visto, terreno);
        List<Pvi> tinha = de.Greide, novas = antes is null ? tinha : ViarioPerfis.NoEixoNovo(tinha, de.Caminho, axis.Path, lancado, q => NoTerreno(terreno, q));
        List<Pvi> tem = LerPvis(p, inicio);
        if (tem.Count == novas.Count && tem.Zip(novas).All(v => Perto(v.First, v.Second) && Math.Abs(v.First.S - v.Second.S) < 1e-4 && Math.Abs(v.First.Z - v.Second.Z) < 1e-4))
            return null;

        double Diferenca() => MaiorDiferenca(p, novas, inicio, Math.Min(inicio + novas[^1].S, al.EndingStation));
        if (!Mover(p, tem, novas, inicio) || Diferenca() > 0.005)
        {
            LancarPvis(p, novas.Select(v => v with { S = v.S - novas[0].S }).ToList(), inicio + novas[0].S, inicio + novas[^1].S, exatas: true);
            if (Diferenca() is > 0.005 and double maior)
                throw new InvalidOperationException($"diferenca de {maior:0.000} m");
        }

        return lancado || novas.Count == tinha.Count ? "" : novas.Count > tinha.Count ? " (mais uma PVI, na ponta nova)" : $" ({tinha.Count - novas.Count} PVI a menos, no pedaco que saiu)";
    }

    /// <summary>Se as duas PVIs tem a mesma curva vertical.</summary>
    private static bool Perto(Pvi a, Pvi b) => Math.Abs(a.Antes - b.Antes) < 1e-4 && Math.Abs(a.Depois - b.Depois) < 1e-4;

    /// <summary>
    /// Leva as PVIs que ja existem para os lugares novos, com as curvas verticais do usuario como estao, e poe a que faltar
    /// numa ponta. Falso = nao da, e o greide tem de ser lancado de novo.
    /// </summary>
    private static bool Mover(CivilDb.Profile p, List<Pvi> tem, List<Pvi> novas, double inicio)
    {
        int mais = novas.Count - tem.Count;
        if (mais is not (0 or 1))
            return false;
        int pula = Enumerable.Range(0, mais + 1).FirstOrDefault(k => tem.Zip(novas.Skip(k)).All(v => Perto(v.First, v.Second)), -1);
        if (pula < 0)
            return false;
        try
        {
            // As que vao para a frente, da ultima para a primeira; as que voltam, da primeira para a ultima: nenhuma passa pela vizinha.
            List<CivilDb.ProfilePVI> pvis = p.PVIs.Cast<CivilDb.ProfilePVI>().OrderBy(v => v.RawStation).ToList();
            List<int> todas = Enumerable.Range(0, tem.Count).ToList();
            foreach (int i in todas.Where(i => novas[i + pula].S > tem[i].S).Reverse().Concat(todas.Where(i => novas[i + pula].S <= tem[i].S)))
            {
                Pvi nova = novas[i + pula];
                if (Math.Abs(nova.S - tem[i].S) > 1e-6)
                    pvis[i].RawStation = inicio + nova.S;
                if (Math.Abs(nova.Z - tem[i].Z) > 1e-6)
                    pvis[i].Elevation = nova.Z;
            }

            if (mais > 0)
            {
                Pvi ponta = pula > 0 ? novas[0] : novas[^1];
                p.PVIs.AddPVI(inicio + ponta.S, ponta.Z);
            }

            return true;
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Viario", $"Perfil \"{p.Name}\": PVIs nao puderam ser movidas ({ex.Message}).");
            return false;
        }
    }

    private static double? NoTerreno(CivilDb.Surface? s, V2 p)
    {
        try
        {
            return s?.FindElevationAtXY(p.X, p.Y) is double z && double.IsFinite(z) ? z : null;
        }
        catch
        {
            // Fora da superficie.
            return null;
        }
    }

    /// <summary>PVIs de um profile, com as estacas contadas de inicio.</summary>
    private static List<Pvi> LerPvis(CivilDb.Profile p, double inicio)
    {
        List<CivilDb.ProfileEntity> curvas = p.Entities.Cast<CivilDb.ProfileEntity>().Where(e => e.EntityType != CivilDb.ProfileEntityType.Tangent).ToList();
        List<Pvi> pvis = new();
        foreach (CivilDb.ProfilePVI v in p.PVIs)
        {
            double s = v.RawStation, antes = 0, depois = 0;
            if (curvas.FirstOrDefault(e => e.StartStation < s && e.EndStation > s) is CivilDb.ProfileEntity curva)
            {
                (antes, depois) = (Math.Round(s - curva.StartStation, 6), Math.Round(curva.EndStation - s, 6));
                if (Math.Abs(antes - depois) < 0.001)
                    antes = depois = Math.Round((curva.EndStation - curva.StartStation) / 2.0, 6);
            }

            pvis.Add(new Pvi(s - inicio, v.Elevation, antes, depois));
        }

        return pvis.OrderBy(v => v.S).ToList();
    }

    /// <summary>Greides que nao vao de ponta a ponta do eixo, para o autoteste.</summary>
    public static List<string> Curtos(AcadDb.Transaction tr, IEnumerable<AcadDb.ObjectId> eixos)
    {
        List<string> curtos = new();
        foreach (AcadDb.ObjectId id in eixos)
        {
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Alignment al || Read(tr, al).FirstOrDefault(e => e.Role == RoleGrade) is not Existing grade)
                continue;
            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(grade.Id, AcadDb.OpenMode.ForRead);
            if (p.StartingStation > al.StartingStation + 0.01 || p.EndingStation < al.EndingStation - 0.01)
                curtos.Add($"{al.Name} ({ViarioPlacas.Estaca(p.StartingStation)} a {ViarioPlacas.Estaca(p.EndingStation)}, eixo ate {ViarioPlacas.Estaca(al.EndingStation)})");
        }

        return curtos;
    }

    // ------------------------------------------------------------------
    // Com as elevacoes da rede: greide amarrado, curb returns e bordos do pavimento
    // ------------------------------------------------------------------

    /// <summary>
    /// Grava o que sai das elevacoes da rede, com os terrenos e greides ja no desenho. refazer = reescreve tambem o que
    /// nao mudou; religar = recria no greide amarrado os bordos do pavimento que ainda seguem o outro.
    /// </summary>
    public static void Amarrar(AcadDb.Transaction tr, AcadDb.Database db, ViarioRelevo relevo, ViarioRelevoFonte fonte,
        ViarioCivil.Report civil, ViarioStore.CivilProfiles settings, bool refazer, bool religar)
    {
        if (civil.Plan is not CivilPlan plan || civil.Profiles is not Report report)
            return;

        CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
        bool TemElevacao(string eixo) => relevo.GreideDe(eixo).Fonte != FonteGreide.Nenhuma;
        Lancamento como = new(
            EnsureLayer(tr, db),
            PickStyle(tr, cdoc.Styles.ProfileStyles, "Design", "Projeto", "Greide", "Layout", "FG"),
            PickStyle(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles, "No Labels", "Sem", "_No"),
            refazer);
        foreach (AxisInput axis in plan.Axes)
        {
            if (!civil.AxisIds.TryGetValue(axis.Key, out AcadDb.ObjectId alId) || alId.IsNull || alId.IsErased)
                continue;

            try
            {
                CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(alId, AcadDb.OpenMode.ForRead);
                List<Existing> existing = Read(tr, al);
                if (existing.FirstOrDefault(e => e.Role == RoleGrade) is not Existing grade)
                    continue;
                Existing? feito = existing.FirstOrDefault(e => e.Role == RoleTied);
                AcadDb.ObjectId tied = settings.Tied && TemElevacao(axis.Key) ? SyncTied(tr, axis, al, feito, relevo, fonte, como, report) : feito?.Id ?? AcadDb.ObjectId.Null;

                // Um bordo do pavimento por lado.
                foreach (int side in new[] { -1, +1 })
                {
                    CivilEdgePlan? edge = plan.Edges.FirstOrDefault(e => e.AxisKey == axis.Key && e.Side == side && e.IsPavement)
                                          ?? plan.Edges.Where(e => e.AxisKey == axis.Key && e.Side == side && !e.IsPavement).OrderByDescending(e => e.Length).FirstOrDefault();
                    if (edge is null || !civil.EdgeIds.TryGetValue(edge, out AcadDb.ObjectId edgeId) || edgeId.IsNull || edgeId.IsErased)
                        continue;

                    SyncPavement(tr, axis, side, edge, edgeId, al, tied.IsNull ? grade.Id : tied, new Inclinacao(relevo, axis.Key, -side, al.StartingStation), religar, como, report);
                }
            }
            catch (PerfilRecusado ex)
            {
                report.Messages.Add(ex.Message);
            }
            catch (System.Exception ex)
            {
                report.Messages.Add($"Perfis do eixo {axis.Key}: {ex.Message}");
            }
        }

        if (!settings.Tied)
            return;
        ILookup<string, VoltaVertical> voltas = relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Seg is not null).ToLookup(v => v.Volta.Key);
        foreach ((CivilCurbPlan curb, AcadDb.ObjectId id) in civil.CurbIds)
        {
            try
            {
                if (!id.IsNull && !id.IsErased && voltas[curb.Key].FirstOrDefault(v => MesmoArco(v.Volta.Seg!, curb.Arc)) is VoltaVertical volta && TemElevacao(volta.Volta.AxisA))
                    SyncCurb(tr, (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead), curb, volta, relevo, como, report);
            }
            catch (PerfilRecusado ex)
            {
                report.Messages.Add(ex.Message);
            }
            catch (System.Exception ex)
            {
                report.Messages.Add($"Perfil do curb return {curb.Key}: {ex.Message}");
            }
        }
    }

    /// <summary>O Civil nao aceitou as PVIs; a mensagem ja diz de qual perfil.</summary>
    private sealed class PerfilRecusado : System.Exception
    {
        public PerfilRecusado(string mensagem) : base(mensagem)
        {
        }
    }

    /// <summary>Com que layer, estilo e rotulos os perfis nascem, e se e para reescrever tudo.</summary>
    private sealed record Lancamento(AcadDb.ObjectId Layer, AcadDb.ObjectId Style, AcadDb.ObjectId Labels, bool Refazer);

    /// <summary>
    /// Greide amarrado da via. Nasce quando ela precisa chegar em alguma principal; depois de criado, fica (igual ao do
    /// usuario, se a via passou a ser a principal em tudo): pode haver Corridor ligado nele.
    /// </summary>
    private static AcadDb.ObjectId SyncTied(AcadDb.Transaction tr, AxisInput axis, CivilDb.Alignment al, Existing? feito, ViarioRelevo relevo,
        ViarioRelevoFonte fonte, Lancamento como, Report report)
    {
        List<Pvi>? pvis = Tied(tr, axis, al, relevo, fonte, sempre: feito is not null);
        if (pvis is null)
            return AcadDb.ObjectId.Null;
        AcadDb.ObjectId id = GravarPvis(tr, al, feito, $"{al.Name} - Greide amarrado", "Greide com a chegada nas vias principais. Calculado pelo Viario: edite o Greide.",
            axis.Key, RoleTied, pvis, como, out bool mudou);
        if (feito is null)
            report.TiedCreated++;
        else if (mudou)
            report.TiedUpdated++;
        return id;
    }

    /// <summary>PVIs do greide amarrado, a partir do profile do usuario (com as curvas verticais dele).</summary>
    public static List<Pvi>? Tied(AcadDb.Transaction tr, AxisInput axis, CivilDb.Alignment al, ViarioRelevo relevo, ViarioRelevoFonte fonte, bool sempre)
    {
        if (fonte.ProfileDe(axis) is not (AcadDb.ObjectId id, _) || tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Profile p || p.AlignmentId != al.ObjectId)
            return ViarioPerfis.Amarrado(relevo, axis, sempre: sempre);
        (Func<double, double?> greide, List<double> quebras) = Ler(p, al.StartingStation);
        return ViarioPerfis.Amarrado(relevo, axis, greide, quebras, sempre);
    }

    /// <summary>
    /// Elevacao do Profile na estaca contada do comeco do alinhamento (nulo = ele nao chega la) e as estacas em que ele
    /// muda de reta para curva, a primeira e a ultima incluidas.
    /// </summary>
    private static (Func<double, double?> Em, List<double> Quebras) Ler(CivilDb.Profile p, double inicio)
    {
        double s0 = p.StartingStation, s1 = p.EndingStation;
        double? Em(double s)
        {
            s += inicio;
            if (s < s0 - 1e-6 || s > s1 + 1e-6)
                return null;
            try
            {
                return p.ElevationAt(Math.Clamp(s, s0 + 1e-6, s1 - 1e-6));
            }
            catch
            {
                return null;
            }
        }

        List<double> quebras = new() { s0, s1 };
        foreach (CivilDb.ProfileEntity e in p.Entities)
            quebras.AddRange(new[] { e.StartStation, e.EndStation });
        return (Em, quebras.Select(s => s - inicio).ToList());
    }

    private static void SyncCurb(AcadDb.Transaction tr, CivilDb.Alignment al, CivilCurbPlan curb, VoltaVertical volta, ViarioRelevo relevo, Lancamento como, Report report)
    {
        Existing? feito = Read(tr, al).FirstOrDefault(e => e.Role == RoleCurb);
        GravarPvis(tr, al, feito, $"{al.Name} - Perfil", "Pe do meio-fio na esquina. Calculado pelo Viario.", curb.Key, RoleCurb, Curb(al, volta, relevo), como, out bool mudou);
        if (feito is null)
            report.CurbCreated++;
        else if (mudou)
            report.CurbUpdated++;
    }

    /// <summary>PVIs do curb return no sentido do alinhamento, com as sobras dele em cima dos bordos.</summary>
    public static List<Pvi> Curb(CivilDb.Alignment al, VoltaVertical volta, ViarioRelevo relevo)
    {
        double Em(V2 p)
        {
            double s = 0, afastamento = 0;
            bool fora = false;
            al.StationOffsetAcceptOutOfRange(p.X, p.Y, ref s, ref afastamento, ref fora);
            return Math.Clamp(s, al.StartingStation, al.EndingStation);
        }

        double a = Em(volta.Volta.Seg!.A), b = Em(volta.Volta.Seg!.B);
        return a <= b
            ? ViarioPerfis.Esquina(relevo, volta, a - al.StartingStation, al.EndingStation - b)
            : ViarioPerfis.Inverter(ViarioPerfis.Esquina(relevo, volta, al.EndingStation - a, b - al.StartingStation));
    }

    public static bool MesmoArco(Seg a, Seg b) =>
        (V2.Dist(a.A, b.A) < 0.01 && V2.Dist(a.B, b.B) < 0.01) || (V2.Dist(a.A, b.B) < 0.01 && V2.Dist(a.B, b.A) < 0.01);

    /// <summary>
    /// Cria o perfil com estas PVIs ou reescreve o que existe, no lugar: o que estiver ligado nele (bordo do pavimento,
    /// Corridor) continua. Se o Civil recusar alguma curva vertical, o perfil sai em pontos.
    /// </summary>
    private static AcadDb.ObjectId GravarPvis(AcadDb.Transaction tr, CivilDb.Alignment al, Existing? feito, string nome, string descricao,
        string key, string role, List<Pvi> pvis, Lancamento como, out bool mudou, int side = 0, string greide = "")
    {
        double s0 = al.StartingStation, s1 = al.EndingStation;
        string geom = $"{greide}{ViarioPerfis.Marca(pvis)}|{F(s0)}|{F(s1)}";
        mudou = feito is null || como.Refazer || feito.Geom != geom;
        if (!mudou)
            return feito!.Id;

        AcadDb.ObjectId id = feito?.Id ?? CivilDb.Profile.CreateByLayout(Unique(tr, al, nome), al.ObjectId, como.Layer, como.Style, como.Labels);
        CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true);
        if (feito is null)
            p.Description = descricao;
        string? erro = null;
        foreach (List<Pvi> lista in new[] { pvis, ViarioPerfis.SemCurvas(pvis) })
        {
            try
            {
                LancarPvis(p, lista, s0, s1);
                double maior = MaiorDiferenca(p, pvis, s0, s1);
                if (maior < 0.005)
                {
                    erro = null;
                    break;
                }

                erro = $"diferenca de {maior:0.000} m";
            }
            catch (System.Exception ex)
            {
                erro = ex.Message;
            }

            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Viario", $"Perfil \"{p.Name}\" ({lista.Count} PVIs): {erro}");
        }

        if (erro is not null)
            throw new PerfilRecusado($"\"{p.Name}\" nao pode ser refeito ({erro}). Apague esse Profile e rode C3DVIARIOCIVIL > Perfis > Refazer.");
        Tag(tr, id, key, role, side, geom, MethodLayout);
        return id;
    }

    /// <param name="exatas">As curvas verticais sao do usuario: com o comprimento dele, e nao um fio mais curtas.</param>
    private static void LancarPvis(CivilDb.Profile p, IReadOnlyList<Pvi> pvis, double s0, double s1, bool exatas = false)
    {
        // Com curva vertical presa nela, o Civil recusa tirar a PVI: as curvas saem antes.
        foreach (CivilDb.ProfileEntity e in p.Entities.Cast<CivilDb.ProfileEntity>().Where(e => e.EntityType != CivilDb.ProfileEntityType.Tangent).ToList())
            p.Entities.Remove(e);
        CivilDb.ProfilePVICollection c = p.PVIs;
        while (c.Count > 2)
            c.RemoveAt(c.Count - 2);
        if (c.Count < 2)
        {
            if (c.Count == 0)
                c.AddPVI(s0, pvis[0].Z);
            c.AddPVI(s1, pvis[^1].Z);
        }

        // As pontas; se o alinhamento mudou de estacas, primeiro a que se afasta da outra.
        bool adiante = s0 >= c[1].RawStation - 0.01;
        foreach (int i in adiante ? new[] { 1, 0 } : new[] { 0, 1 })
        {
            double estaca = i == 0 ? s0 : s1;
            if (Math.Abs(c[i].RawStation - estaca) > 1e-6)
                c[i].RawStation = estaca;
            c[i].Elevation = i == 0 ? pvis[0].Z : pvis[^1].Z;
        }

        // Primeiro todas as PVIs e depois as curvas: com a vizinha faltando, a PVI pode estar em linha com as outras, e o
        // Civil nao aceita curva sem mudanca de rampa.
        List<Pvi> meio = pvis.Skip(1).Take(pvis.Count - 2).ToList();
        foreach (Pvi v in meio)
            c.AddPVI(s0 + v.S, v.Z);

        // Um fio mais curta: encostada na vizinha, o arredondamento viraria sobreposicao.
        void Curva(Pvi v, double menos)
        {
            CivilDb.ProfilePVI pvi = c.GetPVIAt(s0 + v.S, v.Z);
            if (Math.Abs(v.Antes - v.Depois) < 1e-4)
                p.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(pvi, v.Curva - menos);
            else
                p.Entities.AddFreeAsymmetricParabolaByPVIAndLengths(pvi, v.Antes - (menos / 2.0), v.Depois - (menos / 2.0));
        }

        foreach (Pvi v in meio.Where(v => v.Curva > 0.01))
        {
            try
            {
                Curva(v, exatas ? 0.0 : 0.001);
            }
            catch (System.Exception) when (exatas)
            {
                Curva(v, 0.001);
            }
        }
    }

    /// <summary>Maior diferenca entre o perfil no Civil e as PVIs, nelas e entre elas.</summary>
    public static double MaiorDiferenca(CivilDb.Profile p, IReadOnlyList<Pvi> pvis, double s0, double s1)
    {
        double maior = 0;
        for (int i = 0; i + 1 < pvis.Count; i++)
        {
            foreach (double u in new[] { 0.0, 0.33, 0.67 })
            {
                double s = pvis[i].S + ((pvis[i + 1].S - pvis[i].S) * u);
                if (s0 + s > s1 + 0.001)
                    return maior;
                maior = Math.Max(maior, Math.Abs(p.ElevationAt(Math.Clamp(s0 + s, s0 + pvis[0].S + 1e-6, s1 - 1e-6)) - ViarioPerfis.Elevacao(pvis, s)));
            }
        }

        return maior;
    }

    /// <summary>Caimento da pista num lado da via, positivo do eixo para o bordo: um so, ou um por estaca nas curvas superelevadas.</summary>
    private sealed class Inclinacao
    {
        private readonly ViarioRelevo _relevo;
        private readonly string _eixo;
        private readonly int _lado;
        private readonly double _inicio;

        /// <param name="lado">Lado do motor (+1 = esquerda do eixo).</param>
        /// <param name="inicio">Estaca inicial do alinhamento do eixo: a lista gravada no perfil conta dela.</param>
        public Inclinacao(ViarioRelevo relevo, string eixo, int lado, double inicio)
        {
            (_relevo, _eixo, _lado, _inicio) = (relevo, eixo, lado, inicio);
            Estacas = relevo.Super(eixo).Estacas.Select(e => e.S).ToList();
            Impressao m = new Impressao().Junta(inicio);
            foreach (double s in Estacas)
                m.Junta(s).Junta(100.0 * Em(s));
            Chave = Estacas.Count == 0 ? F(Em(0)) : "S" + m;
        }

        /// <summary>Estacas do eixo em que o caimento muda (nenhuma = um caimento so); entre duas ele varia em linha reta.</summary>
        public IReadOnlyList<double> Estacas { get; }

        /// <summary>Muda quando o caimento muda.</summary>
        public string Chave { get; }

        public double Em(double s) => _relevo.Caimento(_eixo, _lado, s);

        /// <summary>
        /// Lista do offset dinamico: a estaca e a do eixo, e o Civil usa o sinal contrario (negativo = desce). Ele mesmo repete
        /// o ultimo caimento no fim.
        /// </summary>
        public List<CivilDb.Profile.OffsetProfileParametersStation> Lista() => Estacas.Where(s => s > 0.01).Prepend(0.0)
            .Select(s => new CivilDb.Profile.OffsetProfileParametersStation(_inicio + s, -Em(s), string.Empty)).ToList();
    }

    private static void SyncPavement(AcadDb.Transaction tr, AxisInput axis, int side, CivilEdgePlan edge, AcadDb.ObjectId edgeId,
        CivilDb.Alignment parentAl, AcadDb.ObjectId gradeId, Inclinacao slope, bool religar, Lancamento como, Report report)
    {
        CivilDb.Alignment edgeAl = (CivilDb.Alignment)tr.GetObject(edgeId, AcadDb.OpenMode.ForRead);
        CivilDb.Profile grade = (CivilDb.Profile)tr.GetObject(gradeId, AcadDb.OpenMode.ForRead);
        string parentKey = grade.Handle.ToString();
        List<Existing> existing = Read(tr, edgeAl).Where(e => e.Role == RolePavement).ToList();

        // Bordo com pontos arrastados: a distancia ao eixo muda ao longo dele, e o offset dinamico do Civil nao acompanha.
        if (edge.Linha is not null)
        {
            GravarPvis(tr, edgeAl, existing.FirstOrDefault(), $"{edgeAl.Name} - Perfil", "Greide menos o caimento ate o bordo. Calculado pelo Viario.",
                axis.Key, RolePavement, Bordo(axis, edge.Linha, parentAl, grade, slope), como, out _, side, parentKey + "|");
            if (existing.Count == 0)
                report.PavementCreated++;
            else
                report.PavementKept++;
            report.PavementCalc++;
            return;
        }

        // Perfil que ja existe: offset dinamico com o mesmo greide fica, e a declividade que mudou e
        // trocada nele; o calculado pelo plugin e refeito quando o greide ou a declividade mudam. O
        // dinamico preso ao outro greide do eixo so e trocado com licenca (religar).
        string calcGeom = parentKey + "|" + slope.Chave + "|" + GradeSignature(grade);
        Existing? keep = null;
        bool untied = false;
        foreach (Existing e in existing)
        {
            string[] parts = e.Geom.Split('|');
            bool own = parts.Length >= 2 && parts[0] == parentKey;
            bool tolerated = !own && !religar && e.Method == MethodOffset && parts.Length >= 2 && Find(edgeAl.Database, parts[0]) is not null;
            bool sameSlope = parts.Length >= 2 && (parts[1] == slope.Chave || (tolerated && parts[1].TrimStart('-') == slope.Chave.TrimStart('-')));
            if (keep is null && (e.Method == MethodOffset ? (own || tolerated) && (sameSlope || Incline(tr, e, parts[0], axis.Key, side, slope)) : e.Geom == calcGeom))
                (keep, untied) = (e, tolerated);
            else
                Erase(tr, e.Id, report);
        }

        if (keep is not null)
        {
            report.PavementKept++;
            if (untied)
                report.PavementUntied++;
            return;
        }

        string name = Unique(tr, edgeAl, $"{edgeAl.Name} - Perfil");

        // 1) Offset dinamico do Civil (segue o greide sozinho).
        AcadDb.ObjectId id = TryCreateOffsetProfile(tr, name, edgeId, como.Layer, como.Style, slope, parentAl, edgeAl, grade, out string why);
        if (!id.IsNull)
        {
            Tag(tr, id, axis.Key, RolePavement, side, parentKey + "|" + slope.Chave, MethodOffset);
            report.PavementCreated++;
            return;
        }

        if (why.Length > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Viario", $"Perfil offset nao criado em {edgeAl.Name}: {why}. Calculado pelo plugin.");

        // 2) Calculado pelo plugin: greide - i x afastamento, nas estacas correspondentes do bordo.
        id = CivilDb.Profile.CreateByLayout(name, edgeId, como.Layer, como.Style, como.Labels);
        CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
        List<(double S, double Z)> pvis = PavementPvis(parentAl, grade, edgeAl, slope);
        if (pvis.Count < 2)
        {
            p.Erase();
            report.Messages.Add($"{name}: nao consegui projetar o greide no bordo (estacas fora do alinhamento).");
            return;
        }

        foreach ((double s, double z) in pvis)
            p.PVIs.AddPVI(s, z);
        Tag(tr, id, axis.Key, RolePavement, side, calcGeom, MethodCalc);
        report.PavementCreated++;
        report.PavementCalc++;
    }

    /// <summary>
    /// Declividade nova no offset dinamico que ja existe: quem usa o perfil (Corridor) continua com ele. As elevacoes so
    /// mudam quando o comando termina.
    /// </summary>
    private static bool Incline(AcadDb.Transaction tr, Existing e, string parent, string axisKey, int side, Inclinacao slope)
    {
        try
        {
            ((CivilDb.Profile)tr.GetObject(e.Id, AcadDb.OpenMode.ForWrite)).OffsetParameters.Stations = slope.Lista();
            Tag(tr, e.Id, axisKey, RolePavement, side, parent + "|" + slope.Chave, MethodOffset);
            return true;
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Viario", $"Declividade do perfil offset nao trocada ({ex.Message}): o perfil e recriado.");
            return false;
        }
    }

    /// <summary>PVIs do bordo com linha propria, a partir do greide que ele segue.</summary>
    private static List<Pvi> Bordo(AxisInput axis, GPath linha, CivilDb.Alignment parentAl, CivilDb.Profile grade, Inclinacao slope)
    {
        (Func<double, double?> greide, List<double> quebras) = Ler(grade, parentAl.StartingStation);
        double de = quebras.Min(), ate = quebras.Max();
        return ViarioPerfis.Bordo(axis.Path, linha, slope.Em,
            s => greide(Math.Clamp(s, de, ate)) ?? throw new InvalidOperationException($"\"{grade.Name}\" sem elevacao na estaca {s:0.##}"), quebras.Concat(slope.Estacas));
    }

    // ------------------------------------------------------------------
    // Offset dinamico: Profile.CreateOffsetProfileBySlope (metodo do perfil pai)
    // ------------------------------------------------------------------

    private static AcadDb.ObjectId TryCreateOffsetProfile(AcadDb.Transaction tr, string name, AcadDb.ObjectId edgeId,
        AcadDb.ObjectId layerId, AcadDb.ObjectId styleId, Inclinacao inclinacao,
        CivilDb.Alignment parentAl, CivilDb.Alignment edgeAl, CivilDb.Profile grade, out string why)
    {
        why = string.Empty;
        List<string> errors = new();
        double slope = inclinacao.Em(0);

        // O Civil usa declividade negativa para "caindo do eixo para o bordo"; se o resultado subir, inverte.
        foreach (double signed in new[] { -slope, slope })
        {
            AcadDb.ObjectId id = AcadDb.ObjectId.Null;
            try
            {
                id = grade.CreateOffsetProfileBySlope(name, edgeId, styleId, signed);
                if (id.IsNull)
                    continue;

                CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
                try
                {
                    p.LayerId = layerId;
                }
                catch
                {
                    // Layer do perfil presa ao estilo.
                }

                if (VerifyPavement(parentAl, grade, edgeAl, p, slope))
                {
                    if (inclinacao.Estacas.Count > 0)
                        p.OffsetParameters.Stations = inclinacao.Lista();
                    return id;
                }

                errors.Add($"i={signed:0.###}: elevacao nao confere");
                p.Erase();
            }
            catch (System.Exception ex)
            {
                errors.Add($"i={signed:0.###}: {(ex.InnerException ?? ex).Message}");
                try
                {
                    if (!id.IsNull && !id.IsErased)
                        tr.GetObject(id, AcadDb.OpenMode.ForWrite, false).Erase();
                }
                catch
                {
                    // Ja apagado ou nunca criado.
                }
            }
        }

        why = string.Join(" | ", errors.Distinct().Take(3));
        return AcadDb.ObjectId.Null;
    }

    // ------------------------------------------------------------------
    // Geometria do perfil do bordo
    // ------------------------------------------------------------------

    /// <summary>PVIs do bordo: cada PVI do greide (e as pontas do bordo) projetados no bordo, elevacao = greide - i x afastamento.</summary>
    private static List<(double S, double Z)> PavementPvis(CivilDb.Alignment parentAl, CivilDb.Profile grade, CivilDb.Alignment edgeAl, Inclinacao slope)
    {
        List<double> parentStations = slope.Estacas.Select(s => s + parentAl.StartingStation).ToList();
        try
        {
            foreach (CivilDb.ProfilePVI pvi in grade.PVIs)
                parentStations.Add(pvi.RawStation);
        }
        catch
        {
            // Sem PVIs legiveis: pontas.
        }

        parentStations.Add(grade.StartingStation);
        parentStations.Add(grade.EndingStation);

        List<(double S, double Z)> list = new();
        foreach (double sp in parentStations.Distinct().OrderBy(s => s))
        {
            if (!Project(parentAl, sp, edgeAl, out double se, out double off))
                continue;
            if (se < edgeAl.StartingStation - 1e-6 || se > edgeAl.EndingStation + 1e-6)
                continue;
            double z = ElevationOrDefault(grade, sp, double.NaN);
            if (double.IsNaN(z))
                continue;
            list.Add((se, z - (slope.Em(sp - parentAl.StartingStation) * Math.Abs(off))));
        }

        // Pontas do bordo (o bordo pode comecar/terminar fora dos PVIs do greide).
        foreach (double se in new[] { edgeAl.StartingStation, edgeAl.EndingStation })
        {
            if (list.Any(p => Math.Abs(p.S - se) < 0.01))
                continue;
            if (!Project(edgeAl, se, parentAl, out double sp, out double off))
                continue;
            double z = ElevationOrDefault(grade, Math.Max(grade.StartingStation, Math.Min(grade.EndingStation, sp)), double.NaN);
            if (!double.IsNaN(z))
                list.Add((se, z - (slope.Em(sp - parentAl.StartingStation) * Math.Abs(off))));
        }

        List<(double S, double Z)> result = new();
        foreach ((double s, double z) in list.OrderBy(p => p.S))
        {
            if (result.Count > 0 && s - result[^1].S < 0.01)
                continue;
            result.Add((s, z));
        }

        return result;
    }

    /// <summary>Estaca "from" projetada no alinhamento "to" (estaca e afastamento com sinal).</summary>
    private static bool Project(CivilDb.Alignment from, double station, CivilDb.Alignment to, out double toStation, out double offset)
    {
        toStation = 0;
        offset = 0;
        try
        {
            double e = 0, n = 0;
            from.PointLocation(station, 0.0, ref e, ref n);
            bool outOfRange = false;
            to.StationOffsetAcceptOutOfRange(e, n, ref toStation, ref offset, ref outOfRange);
            return !outOfRange;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Confere o perfil do bordo no meio: greide - i x afastamento (2 cm).</summary>
    private static bool VerifyPavement(CivilDb.Alignment parentAl, CivilDb.Profile grade, CivilDb.Alignment edgeAl, CivilDb.Profile p, double slope)
    {
        double se = (edgeAl.StartingStation + edgeAl.EndingStation) / 2.0;
        if (!Project(edgeAl, se, parentAl, out double sp, out double off))
            return false;
        double zg = ElevationOrDefault(grade, Math.Max(grade.StartingStation, Math.Min(grade.EndingStation, sp)), double.NaN);
        double zp = ElevationOrDefault(p, se, double.NaN);
        if (double.IsNaN(zg) || double.IsNaN(zp))
            return false;
        return Math.Abs(zp - (zg - (slope * Math.Abs(off)))) <= 0.02;
    }

    private static double ElevationOrDefault(CivilDb.Profile p, double station, double fallback)
    {
        try
        {
            double s = Math.Max(p.StartingStation, Math.Min(p.EndingStation, station));
            return p.ElevationAt(s);
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>Muda quando o greide e editado (PVIs): o perfil calculado pelo plugin e refeito.</summary>
    private static string GradeSignature(CivilDb.Profile grade)
    {
        try
        {
            return string.Join(";", grade.PVIs.Cast<CivilDb.ProfilePVI>().Select(v => $"{v.RawStation:0.###},{v.Elevation:0.###}"));
        }
        catch
        {
            return $"{grade.StartingStation:0.###},{grade.EndingStation:0.###}";
        }
    }

    // ------------------------------------------------------------------
    // Autoteste (C3DVIARIOTESTE)
    // ------------------------------------------------------------------

    /// <summary>
    /// Confere os greides amarrados, os curb returns, os bordos do pavimento que o plugin calcula e de quem os outros sao
    /// filhos. So leitura.
    /// </summary>
    public static string Check(AcadDb.Transaction tr, IReadOnlyCollection<(AxisInput Axis, AcadDb.ObjectId Id)> axes, IEnumerable<(CivilCurbPlan Curb, AcadDb.ObjectId Id)> curbs,
        IReadOnlyCollection<(CivilEdgePlan Edge, AcadDb.ObjectId Id)> edges, ViarioRelevo relevo, ViarioRelevoFonte fonte, out bool good)
    {
        int tied = 0, wantTied = 0, curbCount = 0, wantCurbs = 0, lines = 0, supers = 0;
        double tiedMax = 0, curbMax = 0, lineMax = 0, superMax = 0;
        HashSet<string> tiedHandles = new();
        List<string> bad = new();
        void Compare(CivilDb.Alignment al, string role, List<Pvi>? pvis, ref int done, ref double max)
        {
            if (Read(tr, al).FirstOrDefault(e => e.Role == role) is not Existing e || pvis is null)
                return;
            done++;
            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(e.Id, AcadDb.OpenMode.ForRead);
            double d = MaiorDiferenca(p, pvis, al.StartingStation, al.EndingStation);
            max = Math.Max(max, d);
            if (d > 0.005)
                bad.Add($"{p.Name} ({d:0.000} m)");
            if (role == RoleTied)
                tiedHandles.Add(p.Handle.ToString());
        }

        foreach ((AxisInput axis, AcadDb.ObjectId id) in axes.Where(a => relevo.GreideDe(a.Axis.Key).Fonte != FonteGreide.Nenhuma))
        {
            CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            if (Tied(tr, axis, al, relevo, fonte, sempre: false) is not null)
                wantTied++;
            else if (Read(tr, al).All(e => e.Role != RoleTied))
                continue;
            Compare(al, RoleTied, Tied(tr, axis, al, relevo, fonte, sempre: true), ref tied, ref tiedMax);
        }

        ILookup<string, VoltaVertical> voltas = relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Seg is not null).ToLookup(v => v.Volta.Key);
        foreach ((CivilCurbPlan curb, AcadDb.ObjectId id) in curbs)
        {
            if (voltas[curb.Key].FirstOrDefault(v => MesmoArco(v.Volta.Seg!, curb.Arc)) is not VoltaVertical volta || relevo.GreideDe(volta.Volta.AxisA).Fonte == FonteGreide.Nenhuma)
                continue;
            wantCurbs++;
            CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            Compare(al, RoleCurb, Curb(al, volta, relevo), ref curbCount, ref curbMax);
        }

        int onTied = 0;
        foreach ((CivilEdgePlan edge, AcadDb.ObjectId id) in edges)
        {
            CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            if (Read(tr, al).FirstOrDefault(e => e.Role == RolePavement) is not Existing e)
                continue;
            string parent = e.Geom.Split('|')[0];
            if (tiedHandles.Contains(parent))
                onTied++;
            if (edge.Linha is null && relevo.Super(edge.AxisKey).Estacas.Count == 0)
                continue;

            (AxisInput axis, AcadDb.ObjectId axisId) = axes.FirstOrDefault(a => a.Axis.Key == edge.AxisKey);
            if (Find(al.Database, parent) is not AcadDb.ObjectId gradeId || axisId.IsNull)
            {
                bad.Add($"{al.Name} (sem o greide dele)");
                continue;
            }

            CivilDb.Alignment axisAl = (CivilDb.Alignment)tr.GetObject(axisId, AcadDb.OpenMode.ForRead);
            CivilDb.Profile grade = (CivilDb.Profile)tr.GetObject(gradeId, AcadDb.OpenMode.ForRead);
            Inclinacao slope = new(relevo, edge.AxisKey, -edge.Side, axisAl.StartingStation);
            if (edge.Linha is not null)
            {
                Compare(al, RolePavement, Bordo(axis, edge.Linha, axisAl, grade, slope), ref lines, ref lineMax);
                continue;
            }

            CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(e.Id, AcadDb.OpenMode.ForRead);
            double d = SlopeError(axisAl, grade, al, p, slope);
            supers++;
            superMax = Math.Max(superMax, d);
            if (d > 0.005)
                bad.Add($"{p.Name} ({d:0.000} m)");
        }

        good = tied >= wantTied && curbCount == wantCurbs && bad.Count == 0;
        return $"Perfis das intersecoes: greide amarrado em {tied} via(s) ({wantTied} precisam), maior diferenca {tiedMax:0.0000} m; curb returns {curbCount}/{wantCurbs}, " +
               $"maior diferenca {curbMax:0.0000} m; {onTied} bordo(s) do pavimento no greide amarrado" +
               (lines > 0 ? $"; {lines} com pontos no meio-fio, maior diferenca {lineMax:0.0000} m" : "") +
               (supers > 0 ? $"; {supers} com superelevacao, maior diferenca {superMax:0.0000} m" : "") +
               (bad.Count == 0 ? "." : "; fora: " + string.Join(", ", bad.Take(6)) + ".");
    }

    /// <summary>Maior diferenca entre o offset dinamico e o greide em frente menos o caimento de cada estaca vezes a distancia.</summary>
    private static double SlopeError(CivilDb.Alignment axisAl, CivilDb.Profile grade, CivilDb.Alignment edgeAl, CivilDb.Profile p, Inclinacao slope)
    {
        double max = 0, step = Math.Max(1.0, (p.EndingStation - p.StartingStation) / 400.0);
        for (double x = p.StartingStation + 1e-4; x < p.EndingStation; x += step)
        {
            if (!Project(edgeAl, x, axisAl, out double s, out double off))
                continue;
            double z = ElevationOrDefault(grade, s, double.NaN) - (slope.Em(s - axisAl.StartingStation) * Math.Abs(off));
            if (!double.IsNaN(z))
                max = Math.Max(max, Math.Abs(ElevationOrDefault(p, x, z) - z));
        }

        return max;
    }

    // ------------------------------------------------------------------
    // Leitura, marcacao e remocao
    // ------------------------------------------------------------------

    /// <summary>O objeto deste handle, se ainda existe.</summary>
    private static AcadDb.ObjectId? Find(AcadDb.Database db, string handle) =>
        long.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long h) &&
        db.TryGetObjectId(new AcadDb.Handle(h), out AcadDb.ObjectId id) && !id.IsNull && !id.IsErased ? id : null;

    private static List<Existing> Read(AcadDb.Transaction tr, CivilDb.Alignment al)
    {
        List<Existing> list = new();
        foreach (AcadDb.ObjectId id in al.GetProfileIds())
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Profile p)
                continue;
            List<string>? v = ViarioStore.ReadValues(p);
            if (v is null || v.Count < 4 || v[0] != ViarioCivil.Tag || v[1] != KindProfile)
                continue;
            list.Add(new Existing
            {
                Id = id,
                Role = v[3],
                Side = v.Count > 4 && int.TryParse(v[4], out int side) ? side : 0,
                Geom = v.Count > 7 ? v[7] : "",
                Method = v.Count > 8 ? v[8] : ""
            });
        }

        return list;
    }

    /// <summary>Perfis do modulo em todos os alinhamentos do Civil gerados (para o autoteste e o Remover).</summary>
    public static List<(AcadDb.ObjectId Id, string AxisKey, string Role, string Method)> All(AcadDb.Transaction tr, IEnumerable<AcadDb.ObjectId> alignmentIds)
    {
        List<(AcadDb.ObjectId, string, string, string)> list = new();
        foreach (AcadDb.ObjectId alId in alignmentIds)
        {
            if (alId.IsNull || alId.IsErased || tr.GetObject(alId, AcadDb.OpenMode.ForRead, false) is not CivilDb.Alignment al)
                continue;
            foreach (AcadDb.ObjectId id in al.GetProfileIds())
            {
                if (id.IsNull || id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Profile p)
                    continue;
                List<string>? v = ViarioStore.ReadValues(p);
                if (v is not null && v.Count >= 4 && v[0] == ViarioCivil.Tag && v[1] == KindProfile)
                    list.Add((id, v[2], v[3], v.Count > 8 ? v[8] : ""));
            }
        }

        return list;
    }

    private static void Tag(AcadDb.Transaction tr, AcadDb.ObjectId id, string axisKey, string role, int side, string geom, string method)
    {
        CivilDb.Profile p = (CivilDb.Profile)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
        ViarioStore.SetTag(p, ViarioCivil.Tag, KindProfile, axisKey, role, side.ToString(CultureInfo.InvariantCulture), "0", "0", geom, method);
    }

    private static void Erase(AcadDb.Transaction tr, AcadDb.ObjectId id, Report report)
    {
        try
        {
            if (id.IsNull || id.IsErased)
                return;
            tr.GetObject(id, AcadDb.OpenMode.ForWrite, false).Erase();
            report.Erased++;
        }
        catch
        {
            // Perfil preso a outro objeto.
        }
    }

    private static string Unique(AcadDb.Transaction tr, CivilDb.Alignment al, string name)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (AcadDb.ObjectId id in al.GetProfileIds())
        {
            if (!id.IsErased && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Profile p)
                names.Add(p.Name);
        }

        string candidate = ViarioCivil.SafeName(name);
        int i = 2;
        while (names.Contains(candidate))
            candidate = $"{ViarioCivil.SafeName(name)} ({i++})";
        return candidate;
    }

    private static AcadDb.ObjectId FindSurface(AcadDb.Transaction tr, CivilDocument cdoc, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return AcadDb.ObjectId.Null;
        foreach (AcadDb.ObjectId id in cdoc.GetSurfaceIds())
        {
            if (!id.IsErased && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s &&
                string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase) && !ViarioCivilSurface.EhDaRede(s))
            {
                return id;
            }
        }

        return AcadDb.ObjectId.Null;
    }

    /// <summary>Nomes das superficies do desenho que podem servir de terreno (a da rede nao conta).</summary>
    public static List<string> SurfaceNames(AcadDb.Database db)
    {
        List<string> names = new();
        try
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            foreach (AcadDb.ObjectId id in cdoc.GetSurfaceIds())
            {
                if (!id.IsErased && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s && !ViarioCivilSurface.EhDaRede(s))
                    names.Add(s.Name);
            }
        }
        catch
        {
            // Sem Civil document.
        }

        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static AcadDb.ObjectId EnsureLayer(AcadDb.Transaction tr, AcadDb.Database db)
    {
        ViarioStore.EnsureLayer(tr, db, LayerProfile, 3);
        AcadDb.LayerTable lt = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        return lt.Has(LayerProfile) ? lt[LayerProfile] : db.Clayer;
    }

    private static AcadDb.ObjectId PickStyle(AcadDb.Transaction tr, System.Collections.IEnumerable styles, params string[] preferred)
    {
        List<(AcadDb.ObjectId Id, string Name)> all = new();
        foreach (object item in styles)
        {
            if (item is AcadDb.ObjectId id && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Styles.StyleBase style)
                all.Add((id, style.Name));
        }

        foreach (string p in preferred)
        {
            foreach ((AcadDb.ObjectId id, string name) in all)
            {
                if (name.Contains(p, StringComparison.OrdinalIgnoreCase))
                    return id;
            }
        }

        return all.Count > 0 ? all[0].Id : AcadDb.ObjectId.Null;
    }

    private static string F(double d) => d.ToString("0.#####", CultureInfo.InvariantCulture);
}
