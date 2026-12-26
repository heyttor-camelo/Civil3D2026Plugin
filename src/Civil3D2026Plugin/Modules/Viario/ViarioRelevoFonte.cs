using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Greides da rede lidos do desenho: o layout profile do alinhamento do eixo (o gerado pelo modulo ou um do projeto
/// que passe por cima dele) ou, sem profile, a Surface do terreno ao longo do eixo. So leitura; o que ja foi lido
/// fica guardado enquanto o eixo, o profile e a Surface nao mudam. Ha uma por desenho: a vista 3D e os objetos do
/// Civil leem a mesma coisa.
/// </summary>
internal sealed class ViarioRelevoFonte
{
    /// <summary>Quantas vezes profiles, alinhamentos e surfaces mudaram num desenho.</summary>
    private sealed class Mudancas
    {
        public int Profiles;

        /// <summary>Surface criada ou apagada.</summary>
        public int Lista;

        /// <summary>Surface mudada, qualquer uma; e quantas vezes cada uma.</summary>
        public int DeSurfaces;

        public readonly Dictionary<AcadDb.ObjectId, int> Surfaces = new();

        /// <summary>Contagem de Profiles na ultima mudanca de cada alinhamento (o nulo vale por todos).</summary>
        public readonly Dictionary<AcadDb.ObjectId, int> Alinhamentos = new();
    }

    /// <summary>Alinhamento que nao e do modulo, com o profile de projeto dele.</summary>
    private sealed record DeProjeto(AcadDb.ObjectId Alinhamento, AcadDb.ObjectId Profile, Box2 Caixa);

    /// <summary>Greide lido de um profile, com o profile de onde saiu.</summary>
    private sealed record Lido(Greide? Greide, AcadDb.ObjectId Profile, string Nome);

    private static readonly Dictionary<AcadDb.Database, Mudancas> Contagens = new();
    private static readonly Dictionary<AcadDb.Database, ViarioRelevoFonte> Abertas = new();

    private readonly AcadDb.Database _db;
    private ConditionalWeakTable<GPath, Lido> _doProfile = new();
    private ConditionalWeakTable<GPath, StrongBox<Greide?>> _doTerreno = new();
    private AcadDb.ObjectId _surface;
    private string _pedida = "";
    private Box2 _caixa = Box2.Empty;

    /// <summary>Alinhamentos do projeto ja olhados, com a contagem da hora (nulo = sem profile que sirva), e a lista dos que servem.</summary>
    private readonly Dictionary<AcadDb.ObjectId, (int Quando, DeProjeto? P)> _olhados = new();
    private List<DeProjeto>? _deProjeto;
    private readonly Dictionary<AcadDb.ObjectId, (int Versao, Box2 Caixa)> _caixas = new();
    private int _vProfiles = -1, _vLista = -1, _vSurface;
    private bool _avisou;

    public ViarioRelevoFonte(AcadDb.Database db) => _db = db;

    /// <summary>A leitura deste desenho, uma so para todos.</summary>
    public static ViarioRelevoFonte Para(AcadDb.Database db)
    {
        if (!Abertas.TryGetValue(db, out ViarioRelevoFonte? f))
            Abertas[db] = f = new ViarioRelevoFonte(db);
        return f;
    }

    public AcadDb.Database Database => _db;

    /// <summary>Nome da Surface em uso (vazio = nenhuma).</summary>
    public string Surface { get; private set; } = "";

    public AcadDb.ObjectId SurfaceId => _surface;

    /// <summary>Muda quando o que ja foi lido deixa de valer.</summary>
    public string Marca => $"{Surface}|{_vSurface}|{_vProfiles}";

    // ------------------------------------------------------------------
    // Mudancas no desenho
    // ------------------------------------------------------------------

    /// <summary>O plugin esta gravando no Civil o que ele mesmo calculou: nada disso muda as elevacoes.</summary>
    public static bool Silencio { get; set; }

    /// <summary>
    /// Contagem das mudancas de que as elevacoes podem depender. Quem acompanha guarda a da ultima leitura e compara:
    /// cada mudanca e tratada uma vez so, e so ler nao muda nada.
    /// </summary>
    public (int Profiles, int Lista, int Surfaces) Estado =>
        Contagens.TryGetValue(_db, out Mudancas? m) ? (m.Profiles, m.Lista, m.DeSurfaces) : (0, 0, 0);

    private static Mudancas Contagem(AcadDb.Database db)
    {
        if (!Contagens.TryGetValue(db, out Mudancas? m))
            Contagens[db] = m = new Mudancas();
        return m;
    }

    /// <summary>Objeto que nao e da rede criado, apagado (lista) ou mudado.</summary>
    public static void Tocado(AcadDb.DBObject obj, bool lista)
    {
        if (Silencio || obj is not (CivilDb.Alignment or CivilDb.Profile or CivilDb.Surface) || Calculado(obj))
            return;
        switch (obj)
        {
            case CivilDb.Alignment:
                Mexido(obj.Database, obj.ObjectId);
                break;
            case CivilDb.Profile p:
                AcadDb.ObjectId dono = AcadDb.ObjectId.Null;
                try
                {
                    dono = p.AlignmentId;
                }
                catch
                {
                    // Profile sendo apagado: na duvida, todos.
                }

                Mexido(obj.Database, dono);
                break;
            case CivilDb.Surface:
                Mudancas m = Contagem(obj.Database);
                if (lista)
                    m.Lista++;
                m.DeSurfaces++;
                m.Surfaces[obj.ObjectId] = m.Surfaces.GetValueOrDefault(obj.ObjectId) + 1;
                break;
        }
    }

    /// <summary>Objeto que o modulo calcula a partir das elevacoes (so o eixo e o greide dele sao entrada).</summary>
    private static bool Calculado(AcadDb.DBObject obj) =>
        obj is CivilDb.Surface
            ? ViarioCivilSurface.EhDaRede(obj)
            : ViarioStore.ReadValues(obj) is { Count: >= 4 } v && v[0] == ViarioCivil.Tag &&
              (v[1] == ViarioCivilProfiles.KindProfile ? v[3] != ViarioCivilProfiles.RoleGrade : v[1] != ViarioCivil.KindAxis);

    private static void Mexido(AcadDb.Database db, AcadDb.ObjectId alinhamento)
    {
        Mudancas m = Contagem(db);
        m.Alinhamentos[alinhamento] = ++m.Profiles;
    }

    /// <summary>Tudo pode ter mudado (UNDO).</summary>
    public static void TudoMudou(AcadDb.Database db)
    {
        if (!Contagens.TryGetValue(db, out Mudancas? m))
            return;
        Mexido(db, AcadDb.ObjectId.Null);
        m.Lista++;
        m.DeSurfaces++;
        foreach (AcadDb.ObjectId id in m.Surfaces.Keys.ToList())
            m.Surfaces[id]++;
    }

    public static void Esquecer(AcadDb.Database db)
    {
        Contagens.Remove(db);
        Abertas.Remove(db);
    }

    // ------------------------------------------------------------------
    // Escolha da Surface
    // ------------------------------------------------------------------

    /// <summary>Antes de ler: descarta o que mudou e escolhe a Surface (pedida: a opcao gravada no desenho).</summary>
    public void Conferir(string pedida, IReadOnlyList<AxisInput> eixos)
    {
        Mudancas m = Contagem(_db);
        if (m.Profiles != _vProfiles)
        {
            _vProfiles = m.Profiles;
            _doProfile = new ConditionalWeakTable<GPath, Lido>();
            _deProjeto = null;
        }

        // Sem Surface nenhuma, tenta de novo: a rede pode ter crescido para dentro de uma.
        // E com a escolhida mexida: alguem pode ter colado a Surface da rede nela.
        AcadDb.ObjectId antes = _surface;
        if (m.Lista != _vLista || pedida != _pedida || _surface.IsNull || m.Surfaces.GetValueOrDefault(_surface) != _vSurface)
        {
            _vLista = m.Lista;
            _pedida = pedida;
            (_surface, Surface) = (AcadDb.ObjectId.Null, "");
            try
            {
                using AcadDb.Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
                (_surface, Surface, _caixa) = Escolher(tr, pedida, eixos);
            }
            catch (Exception ex)
            {
                Avisar("Surface do terreno: " + ex.Message);
            }
        }

        int versao = m.Surfaces.GetValueOrDefault(_surface);
        if (_surface != antes || versao != _vSurface)
        {
            if (versao != _vSurface && !_surface.IsNull)
                AtualizarCaixa();
            _vSurface = versao;
            _doTerreno = new ConditionalWeakTable<GPath, StrongBox<Greide?>>();
        }
    }

    /// <summary>Nome da Surface que serve de terreno para estes eixos: a pedida, a dos perfis do Civil ou a automatica (vazio = nenhuma).</summary>
    public static string Terreno(AcadDb.Database db, string pedida, IReadOnlyList<AxisInput> eixos)
    {
        ViarioRelevoFonte f = new(db);
        f.Conferir(pedida, eixos);
        return f.Surface;
    }

    /// <summary>A Surface em uso mudou: a extensao dela pode ter crescido.</summary>
    private void AtualizarCaixa()
    {
        using AcadDb.Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
        if (tr.GetObject(_surface, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s)
            _caixa = Caixa(s);
    }

    private (AcadDb.ObjectId Id, string Nome, Box2 Caixa) Escolher(AcadDb.Transaction tr, string pedida, IReadOnlyList<AxisInput> eixos)
    {
        (AcadDb.ObjectId, string, Box2) nenhuma = (AcadDb.ObjectId.Null, "", Box2.Empty);
        if (pedida == RelevoOpcoes.SemSuperficie)
            return nenhuma;

        List<(CivilDb.Surface S, string Nome)> todas = Todas(tr, _db);
        if (todas.Count == 0)
            return nenhuma;

        // A pedida; sem ela, a que ja serve de terreno para os perfis do Civil.
        foreach (string nome in new[] { pedida, ViarioStore.LoadCivilProfiles(_db).Surface })
        {
            foreach ((CivilDb.Surface s, string n) in todas)
            {
                if (nome.Length > 0 && string.Equals(n, nome, StringComparison.OrdinalIgnoreCase))
                    return (s.ObjectId, n, Caixa(s));
            }
        }

        // Automatica: nome de terreno e a maior cobertura da rede; as de projeto nunca entram sozinhas.
        List<V2> pontos = new();
        int salto = Math.Max(1, eixos.Count / 40);
        for (int i = 0; i < eixos.Count; i += salto)
        {
            GPath path = eixos[i].Path;
            pontos.AddRange(new[] { 0.1, 0.5, 0.9 }.Select(u => path.PointAt(path.Length * u)));
        }

        foreach (IGrouping<int, (CivilDb.Surface S, string Nome)> grupo in todas.GroupBy(t => NomeDeTerreno.Nota(t.Nome)).Where(g => g.Key >= 0).OrderByDescending(g => g.Key))
        {
            var melhor = grupo.Select(t => (t.S, t.Nome, Caixa: Caixa(t.S))).Select(t => (t.S, t.Nome, t.Caixa, Pontos: pontos.Count(p => Elevacao(t.S, t.Caixa, p) is not null)))
                .OrderByDescending(t => t.Pontos).First();
            if (melhor.Pontos > 0)
                return (melhor.S.ObjectId, melhor.Nome, melhor.Caixa);
        }

        return nenhuma;
    }

    private static List<(CivilDb.Surface S, string Nome)> Todas(AcadDb.Transaction tr, AcadDb.Database db)
    {
        List<(CivilDb.Surface S, string Nome)> todas = new();
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(db).GetSurfaceIds())
        {
            if (!id.IsNull && !id.IsErased && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s && !s.IsVolumeSurface && !TemARede(tr, s))
                todas.Add((s, s.Name));
        }

        return todas;
    }

    /// <summary>
    /// Se e a Surface da rede ou tem ela colada (Paste), direto ou dentro de outra: servindo de terreno, a rede tiraria a
    /// elevacao dela mesma.
    /// </summary>
    private static bool TemARede(AcadDb.Transaction tr, CivilDb.Surface s, int nivel = 0)
    {
        if (ViarioCivilSurface.EhDaRede(s))
            return true;
        if (nivel > 5 || s is not CivilDb.TinSurface)
            return false;
        try
        {
            for (int i = 0; i < s.Operations.Count; i++)
            {
                if (s.Operations[i] is CivilDb.SurfaceOperationPasteSurface { SurfaceId: { IsNull: false, IsErased: false } id } &&
                    tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface colada && TemARede(tr, colada, nivel + 1))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Referencia (data shortcut) nao mostra as operacoes.
        }

        return false;
    }

    /// <summary>Nomes das surfaces que podem servir de terreno (as de volume e as que tem a propria rede ficam de fora).</summary>
    public static List<string> Nomes(AcadDb.Database db)
    {
        try
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            return Todas(tr, db).Select(t => t.Nome).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    /// <summary>Extensao em planta (nao depende do estilo, como dependeria a do desenho).</summary>
    private Box2 Caixa(CivilDb.Surface s)
    {
        int versao = Contagem(_db).Surfaces.GetValueOrDefault(s.ObjectId);
        if (_caixas.TryGetValue(s.ObjectId, out (int Versao, Box2 Caixa) feita) && feita.Versao == versao)
            return feita.Caixa;
        Box2 caixa;
        try
        {
            CivilDb.GeneralSurfaceProperties p = s.GetGeneralProperties();
            caixa = new Box2(p.MinimumCoordinateX, p.MinimumCoordinateY, p.MaximumCoordinateX, p.MaximumCoordinateY);
        }
        catch
        {
            caixa = new Box2(double.MinValue, double.MinValue, double.MaxValue, double.MaxValue);
        }

        _caixas[s.ObjectId] = (versao, caixa);
        return caixa;
    }

    private static double? Elevacao(CivilDb.Surface s, Box2 caixa, V2 p)
    {
        if (p.X < caixa.MinX || p.X > caixa.MaxX || p.Y < caixa.MinY || p.Y > caixa.MaxY)
            return null;
        try
        {
            double z = s.FindElevationAtXY(p.X, p.Y);
            return double.IsFinite(z) ? z : null;
        }
        catch
        {
            // Fora da borda ou num furo da superficie.
            return null;
        }
    }

    // ------------------------------------------------------------------
    // Greide de um eixo
    // ------------------------------------------------------------------

    /// <summary>Greide do eixo, ou nulo sem profile nem terreno.</summary>
    public Greide? De(AxisInput axis)
    {
        if (!_doProfile.TryGetValue(axis.Path, out Lido? profile))
            _doProfile.Add(axis.Path, profile = Ler(() => DoProfile(axis)) ?? new Lido(null, AcadDb.ObjectId.Null, ""));
        if (profile.Greide is not null || _surface.IsNull)
            return profile.Greide;
        if (!_doTerreno.TryGetValue(axis.Path, out StrongBox<Greide?>? terreno))
            _doTerreno.Add(axis.Path, terreno = new StrongBox<Greide?>(Ler(() => DoTerreno(axis.Path))));
        return terreno.Value;
    }

    /// <summary>O greide do eixo, se ele ja foi lido.</summary>
    public Greide? JaLido(AxisInput axis) =>
        _doProfile.TryGetValue(axis.Path, out Lido? p) ? p.Greide ?? (_doTerreno.TryGetValue(axis.Path, out StrongBox<Greide?>? t) ? t.Value : null) : null;

    /// <summary>Profile de onde saiu o greide ja lido do eixo (nulo quando nao foi de um profile).</summary>
    public (AcadDb.ObjectId Id, string Nome)? ProfileDe(AxisInput axis) =>
        _doProfile.TryGetValue(axis.Path, out Lido? p) && p.Greide is not null ? (p.Profile, p.Nome) : null;

    private T? Ler<T>(Func<T?> como) where T : class
    {
        try
        {
            return como();
        }
        catch (Exception ex)
        {
            Avisar(ex.Message);
            return null;
        }
    }

    private void Avisar(string texto)
    {
        if (_avisou)
            return;
        _avisou = true;
        PluginLog.Aviso("Viario", "Elevacoes da rede: " + texto);
    }

    private Greide? DoTerreno(GPath path)
    {
        if (!path.Bounds().Intersects(_caixa))
            return null;
        using AcadDb.Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();
        return tr.GetObject(_surface, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s
            ? Greide.DoTerreno(estaca => Elevacao(s, _caixa, path.PointAt(estaca)), path.Length, path.Closed)
            : null;
    }

    private Lido? DoProfile(AxisInput axis)
    {
        using AcadDb.Transaction tr = _db.TransactionManager.StartOpenCloseTransaction();

        // Alinhamento gerado pelo modulo: a mesma geometria e o mesmo sentido do eixo. Com o eixo ainda sendo puxado, vale
        // o greide que ele vai ter quando for solto.
        if (ViarioCivil.IsActive(_db) && ViarioCivil.AxisIds(_db).TryGetValue(axis.Key, out AcadDb.ObjectId id) &&
            tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Alignment al && DeProjetoEm(tr, al) is CivilDb.Profile p)
        {
            if (ViarioCivilProfiles.Previsto(tr, al, p, axis) is List<Pvi> previsto)
                return new Lido(ViarioPerfis.ParaGreide(previsto, axis.Path.Length), p.ObjectId, p.Name);
            double inicio = al.StartingStation;
            return new Lido(Greide.DoProfile(Estacas(p).Select(s => (s - inicio, p.ElevationAt(s))), axis.Path.Length), p.ObjectId, p.Name);
        }

        // Alinhamento do projeto por cima do eixo.
        foreach (DeProjeto outro in _deProjeto ??= Projetos(tr))
        {
            if (!outro.Caixa.Intersects(axis.Path.Bounds()) || tr.GetObject(outro.Alinhamento, AcadDb.OpenMode.ForRead, false) is not CivilDb.Alignment dele ||
                !PorCima(dele, axis.Path) || tr.GetObject(outro.Profile, AcadDb.OpenMode.ForRead, false) is not CivilDb.Profile perfil)
            {
                continue;
            }

            double s0 = perfil.StartingStation, s1 = perfil.EndingStation;
            int n = Math.Clamp((int)Math.Ceiling(axis.Path.Length / 4.0), 2, 4000);
            List<(double, double)> pontos = new();
            for (int i = 0; i <= n; i++)
            {
                double s = axis.Path.Length * i / n;
                if (Estaca(dele, axis.Path.PointAt(s)) is (double dela, _) && dela >= s0 && dela <= s1)
                    pontos.Add((s, perfil.ElevationAt(dela)));
            }

            if (Greide.DoProfile(pontos, axis.Path.Length) is Greide g)
                return new Lido(g, outro.Profile, perfil.Name);
        }

        return null;
    }

    /// <summary>Estacas do profile onde ler: pontas de cada trecho e, nas curvas verticais, de 2 em 2 m.</summary>
    private static IEnumerable<double> Estacas(CivilDb.Profile p)
    {
        double s0 = p.StartingStation, s1 = p.EndingStation;
        SortedSet<double> estacas = new() { s0, s1 };
        try
        {
            foreach (CivilDb.ProfileEntity e in p.Entities)
            {
                double a = e.StartStation, b = e.EndStation;
                int n = e.EntityType == CivilDb.ProfileEntityType.Tangent ? 1 : Math.Clamp((int)Math.Ceiling((b - a) / 2.0), 1, 2000);
                for (int i = 0; i <= n; i++)
                    estacas.Add(Math.Clamp(a + ((b - a) * i / n), s0, s1));
            }
        }
        catch
        {
            // Sem os trechos: de 4 em 4 m.
            int n = Math.Clamp((int)Math.Ceiling((s1 - s0) / 4.0), 1, 4000);
            for (int i = 0; i <= n; i++)
                estacas.Add(s0 + ((s1 - s0) * i / n));
        }

        // Na estaca exata do fim o Civil as vezes recusa a leitura.
        return estacas.Select(s => Math.Clamp(s, s0 + 1e-6, s1 - 1e-6)).ToList();
    }

    /// <summary>
    /// Profile de projeto do alinhamento: o greide do modulo ou o layout profile com nome de greide, o mais comprido.
    /// O que ainda esta todo na elevacao zero nao conta.
    /// </summary>
    private static CivilDb.Profile? DeProjetoEm(AcadDb.Transaction tr, CivilDb.Alignment al)
    {
        CivilDb.Profile? melhor = null;
        (int Nota, double Comprimento) nota = (-1, 0);
        foreach (AcadDb.ObjectId id in al.GetProfileIds())
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Profile p ||
                p.ProfileType is not (CivilDb.ProfileType.FG or CivilDb.ProfileType.File))
            {
                continue;
            }

            double comprimento = p.EndingStation - p.StartingStation;
            if (comprimento < 0.1 || (Math.Abs(p.ElevationMin) < 1e-6 && Math.Abs(p.ElevationMax) < 1e-6))
                continue;
            List<string>? v = ViarioStore.ReadValues(p);
            bool doModulo = v is not null && v.Count >= 4 && v[0] == ViarioCivil.Tag && v[1] == ViarioCivilProfiles.KindProfile;
            if (doModulo && v![3] != ViarioCivilProfiles.RoleGrade)
                continue;
            int n = doModulo ? 3 : new[] { "GREIDE", "PROJET", "DESIGN", "LAYOUT", "FG" }.Any(t => p.Name.Contains(t, StringComparison.OrdinalIgnoreCase)) ? 2 : 1;
            if ((n, comprimento).CompareTo(nota) > 0)
                (melhor, nota) = (p, (n, comprimento));
        }

        return melhor;
    }

    private List<DeProjeto> Projetos(AcadDb.Transaction tr)
    {
        List<DeProjeto> lista = new();
        Mudancas m = Contagem(_db);
        int todos = m.Alinhamentos.GetValueOrDefault(AcadDb.ObjectId.Null);
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(_db).GetAlignmentIds())
        {
            if (!_olhados.TryGetValue(id, out (int Quando, DeProjeto? P) o) || Math.Max(todos, m.Alinhamentos.GetValueOrDefault(id)) > o.Quando)
                _olhados[id] = o = (m.Profiles, Olhar(tr, id));
            if (o.P is not null)
                lista.Add(o.P);
        }

        return lista;
    }

    private static DeProjeto? Olhar(AcadDb.Transaction tr, AcadDb.ObjectId id)
    {
        if (id.IsNull || id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Alignment al ||
            (ViarioStore.ReadValues(al) is { Count: > 0 } v && v[0] == ViarioCivil.Tag) || DeProjetoEm(tr, al) is not CivilDb.Profile p)
        {
            return null;
        }

        const int n = 24;
        double s0 = al.StartingStation, passo = (al.EndingStation - s0) / n;
        Box2 caixa = Box2.Empty;
        for (int i = 0; i <= n; i++)
        {
            double x = 0, y = 0;
            al.PointLocation(s0 + (passo * i), 0.0, ref x, ref y);
            caixa = caixa.Add(new V2(x, y));
        }

        return new DeProjeto(id, p.ObjectId, caixa.Inflate(passo));
    }

    /// <summary>Se o eixo corre em cima do alinhamento (10 cm), pelo menos em boa parte dele.</summary>
    private static bool PorCima(CivilDb.Alignment al, GPath path)
    {
        int dentro = 0;
        foreach (double u in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 })
        {
            if (Estaca(al, path.PointAt(path.Length * u)) is not (_, double afastamento))
                continue;
            if (Math.Abs(afastamento) > 0.10)
                return false;
            dentro++;
        }

        return dentro >= 3;
    }

    private static (double Estaca, double Afastamento)? Estaca(CivilDb.Alignment al, V2 p)
    {
        try
        {
            double s = 0, afastamento = 0;
            bool fora = false;
            al.StationOffsetAcceptOutOfRange(p.X, p.Y, ref s, ref afastamento, ref fora);
            return fora ? null : (s, afastamento);
        }
        catch
        {
            return null;
        }
    }
}
