using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Edicao associativa do modulo Viario.
///
/// - Acompanha os eixos (XData EIXO) e as linhas geradas (XData GERADO) de
///   cada desenho por eventos do banco de dados.
/// - Quando um eixo e criado, alterado, copiado ou apagado, a rede fica
///   pendente e e refeita ao fim do comando (ou no Idle, para edicoes pela
///   paleta de propriedades).
/// - A regeneracao compara as linhas desejadas com as existentes pela
///   geometria: so cria/apaga o que mudou.
/// - UNDO/REDO nao disparam regeneracao (o desfazer ja restaura tudo).
/// - Atualizacao automatica pode ser desligada por desenho (redes grandes): os eixos
///   mudam, a rede fica pendente e so e refeita no "Atualizar rede".
/// - A ultima rede calculada fica guardada enquanto nem os eixos nem os registros do
///   modulo mudarem: o painel e os comandos nao recalculam a mesma rede de novo.
/// </summary>
internal static class ViarioSync
{
    private sealed class DbState
    {
        public readonly HashSet<AcadDb.ObjectId> Axes = new();
        public readonly HashSet<AcadDb.ObjectId> Generated = new();
        /// <summary>Ultima geometria concordante de cada eixo (para reconhecer a edicao do arco).</summary>
        public readonly Dictionary<AcadDb.ObjectId, (List<V2> Pts, List<double> Bulges)> ChainSnapshot = new();
        public bool Scanned;
        public bool Pending;

        /// <summary>Muda a cada alteracao de eixo (fora da propria regeneracao).</summary>
        public long Version;

        /// <summary>Ultima rede calculada e de que estado ela veio.</summary>
        public Snapshot? Last;

        /// <summary>Atualizacao automatica (null = ainda nao lida do desenho).</summary>
        public bool? Auto;

        /// <summary>Ja avisou que a rede e pesada para a atualizacao automatica.</summary>
        public bool SlowHinted;

        /// <summary>Versao que o painel ja recebeu (atualizacao manual: so avisa quando muda).</summary>
        public long NotifiedVersion = -1;

        /// <summary>Eixos mexidos desde a ultima concordancia (atualizacao manual: so esses sao refeitos).</summary>
        public readonly HashSet<AcadDb.ObjectId> Dirty = new();

        /// <summary>Linhas geradas mexidas fora da regeneracao (UNDO, edicao manual).</summary>
        public bool LinesTouched;

        /// <summary>
        /// Eixos ja lidos do desenho (geometria, XData e nome). Sai do cache quando o objeto e
        /// aberto para escrita, modificado ou apagado: numa rede de centenas de vias, cada leitura
        /// so le de novo os eixos mexidos.
        /// </summary>
        public readonly Dictionary<AcadDb.ObjectId, CachedAxis> AxisCache = new();
    }

    private sealed class CachedAxis
    {
        public string Key = "";
        public GPath? Path;
        public string SectionId = "";
        public double? Radius;
        public List<AxisEvent> Events = new();
        public bool Chained;
        public bool InModel;
        public string Name = "";
    }

    private sealed class Snapshot
    {
        public long Version;
        public string Signature = "";
        public List<AxisInput> Axes = new();
        public ViarioResult Result = new();
    }

    /// <summary>
    /// Rede para o painel: eixos e a rede calculada. Stale = ha mudancas nos eixos ainda nao
    /// aplicadas ao desenho; Missing = a rede ainda nao foi calculada nesta sessao (atualizacao manual).
    /// </summary>
    public readonly record struct NetworkView(List<AxisInput> Axes, ViarioResult Result, bool Stale, bool Missing);

    private static readonly Dictionary<AcadDb.Database, DbState> States = new();
    private static readonly HashSet<Document> Attached = new();
    private static bool _initialized;
    private static bool _syncing;

    /// <summary>Durante comandos do proprio modulo a regeneracao e chamada explicitamente.</summary>
    public static bool Suspended { get; set; }

    private static readonly HashSet<string> UndoCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "UNDO", "U", "REDO", "MREDO", "OOPS"
    };

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    public static void Initialize()
    {
        if (_initialized)
            return;

        _initialized = true;
        DocumentCollection documents = AcApp.DocumentManager;
        documents.DocumentCreated += OnDocumentCreated;
        documents.DocumentToBeDestroyed += OnDocumentToBeDestroyed;

        foreach (Document doc in documents)
            Attach(doc);

        AcApp.Idle += OnIdle;
        ViarioGripPreview.Register();
    }

    public static void Terminate()
    {
        if (!_initialized)
            return;

        _initialized = false;
        ViarioGripPreview.Unregister();
        try
        {
            AcApp.Idle -= OnIdle;
            AcApp.DocumentManager.DocumentCreated -= OnDocumentCreated;
            AcApp.DocumentManager.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
        }
        catch
        {
            // Encerramento.
        }

        foreach (Document doc in Attached.ToList())
            Detach(doc);
    }

    private static void OnDocumentCreated(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document is not null)
            Attach(e.Document);
    }

    private static void OnDocumentToBeDestroyed(object? sender, DocumentCollectionEventArgs e)
    {
        if (e.Document is not null)
            Detach(e.Document);
    }

    private static void Attach(Document doc)
    {
        if (!Attached.Add(doc))
            return;

        AcadDb.Database db = doc.Database;
        db.ObjectAppended += OnObjectAppended;
        db.ObjectModified += OnObjectModified;
        db.ObjectOpenedForModify += OnObjectOpenedForModify;
        db.ObjectErased += OnObjectErased;
        doc.CommandWillStart += OnCommandWillStart;
        doc.CommandEnded += OnCommandEnded;
        doc.CommandCancelled += OnCommandStopped;
        doc.CommandFailed += OnCommandStopped;
    }

    private static void Detach(Document doc)
    {
        if (!Attached.Remove(doc))
            return;

        try
        {
            AcadDb.Database db = doc.Database;
            db.ObjectAppended -= OnObjectAppended;
            db.ObjectModified -= OnObjectModified;
            db.ObjectOpenedForModify -= OnObjectOpenedForModify;
            db.ObjectErased -= OnObjectErased;
            doc.CommandWillStart -= OnCommandWillStart;
            doc.CommandEnded -= OnCommandEnded;
            doc.CommandCancelled -= OnCommandStopped;
            doc.CommandFailed -= OnCommandStopped;
            States.Remove(db);
            ViarioCivil.Forget(db);
            ViarioCivilRelevo.Esquecer(db);
            ViarioRelevoFonte.Esquecer(db);
        }
        catch
        {
            // Documento fechando.
        }
    }

    private static DbState State(AcadDb.Database db)
    {
        if (!States.TryGetValue(db, out DbState? state))
        {
            state = new DbState();
            States[db] = state;
        }

        return state;
    }

    // ------------------------------------------------------------------
    // Eventos do banco
    // ------------------------------------------------------------------

    private static bool IsCandidate(AcadDb.DBObject obj) =>
        obj is AcadDb.Polyline || obj is AcadDb.Line || obj is AcadDb.Arc || obj is AcadDb.Circle;

    private static void OnObjectAppended(object? sender, AcadDb.ObjectEventArgs e)
    {
        try
        {
            AcadDb.DBObject obj = e.DBObject;
            if (!IsCandidate(obj))
            {
                ViarioRelevoFonte.Tocado(obj, lista: true);
                return;
            }

            DbState state = State(obj.Database);
            state.AxisCache.Remove(obj.ObjectId);
            string? tag = ViarioStore.ReadTag(obj, out _);

            if (tag == ViarioStore.TagAxis)
            {
                state.Axes.Add(obj.ObjectId);
                MarkPending(state, obj.ObjectId);
            }
            else if (tag == ViarioStore.TagGenerated)
            {
                state.Generated.Add(obj.ObjectId);
                TouchLines(state);
            }
        }
        catch
        {
            // Nunca interromper a edicao do usuario.
        }
    }

    /// <summary>
    /// Guarda a geometria do eixo concordante antes da primeira edicao (quando ainda nao
    /// ha retrato da ultima atualizacao): e o que permite reconhecer "so o arco mudou".
    /// </summary>
    private static void OnObjectOpenedForModify(object? sender, AcadDb.ObjectEventArgs e)
    {
        try
        {
            // Aberto para escrita: a leitura guardada deixa de valer (mesmo dentro da transacao).
            if (IsCandidate(e.DBObject) && States.TryGetValue(e.DBObject.Database, out DbState? cached))
                cached.AxisCache.Remove(e.DBObject.ObjectId);

            if (_syncing || e.DBObject is not AcadDb.Polyline pl || pl.Closed || pl.NumberOfVertices < 3)
                return;
            DbState state = State(pl.Database);
            if (state.ChainSnapshot.ContainsKey(pl.ObjectId) || !ViarioStore.IsChained(pl))
                return;
            (List<V2> pts, List<double> bulges) = ViarioStore.Vertices(pl);
            state.ChainSnapshot[pl.ObjectId] = (pts, bulges);
        }
        catch
        {
            // Nunca interromper a edicao do usuario.
        }
    }

    private static void OnObjectModified(object? sender, AcadDb.ObjectEventArgs e)
    {
        try
        {
            AcadDb.DBObject obj = e.DBObject;
            if (!IsCandidate(obj))
            {
                ViarioRelevoFonte.Tocado(obj, lista: false);
                return;
            }

            DbState state = State(obj.Database);
            state.AxisCache.Remove(obj.ObjectId);
            string? tag = ViarioStore.ReadTag(obj, out _);

            if (tag == ViarioStore.TagGenerated)
            {
                state.Generated.Add(obj.ObjectId);
                TouchLines(state);
                return;
            }

            bool wasAxis = state.Axes.Contains(obj.ObjectId);
            bool isAxis = tag == ViarioStore.TagAxis;

            if (isAxis)
                state.Axes.Add(obj.ObjectId);
            else if (wasAxis)
                state.Axes.Remove(obj.ObjectId);

            if (isAxis || wasAxis)
                MarkPending(state, obj.ObjectId);
        }
        catch
        {
            // Nunca interromper a edicao do usuario.
        }
    }

    private static void OnObjectErased(object? sender, AcadDb.ObjectErasedEventArgs e)
    {
        try
        {
            AcadDb.DBObject obj = e.DBObject;
            if (!IsCandidate(obj))
            {
                ViarioRelevoFonte.Tocado(obj, lista: true);
                return;
            }

            DbState state = State(obj.Database);
            state.AxisCache.Remove(obj.ObjectId);
            string? tag = ViarioStore.ReadTag(obj, out _);

            if (tag == ViarioStore.TagGenerated)
            {
                // Linha gerada que volta por UNDO/REDO precisa voltar ao controle.
                if (!e.Erased)
                    state.Generated.Add(obj.ObjectId);
                TouchLines(state);
                return;
            }

            if (state.Axes.Contains(obj.ObjectId) || tag == ViarioStore.TagAxis)
            {
                state.Axes.Add(obj.ObjectId);
                MarkPending(state, obj.ObjectId);
            }
        }
        catch
        {
            // Nunca interromper a edicao do usuario.
        }
    }

    private static void MarkPending(DbState state, AcadDb.ObjectId axis)
    {
        if (_syncing)
            return;
        state.Pending = true;
        state.Version++;
        state.Dirty.Add(axis);
        ViarioGripPreview.Invalidate();
    }

    private static void TouchLines(DbState state)
    {
        if (!_syncing)
            state.LinesTouched = true;
    }

    // ------------------------------------------------------------------
    // Atualizacao automatica
    // ------------------------------------------------------------------

    /// <summary>Atualizacao automatica ligada neste desenho (padrao: sim).</summary>
    public static bool IsAuto(AcadDb.Database db)
    {
        DbState state = State(db);
        if (state.Auto is null)
        {
            state.Auto = ViarioStore.LoadAutoUpdate(db);

            // Desenho aberto com a atualizacao desligada: nao se sabe se as linhas
            // acompanham os eixos (a pendencia nao fica no DWG), entao conta como pendente.
            if (!state.Auto.Value && state.Last is null)
                state.Pending = true;
        }

        return state.Auto.Value;
    }

    /// <summary>Rede com mudancas ainda nao aplicadas ao desenho.</summary>
    public static bool IsPending(AcadDb.Database db) => State(db).Pending;

    /// <summary>
    /// Liga/desliga a atualizacao automatica do desenho (fica salvo no DWG). Ao religar
    /// com mudancas pendentes, a rede e refeita na hora. O documento precisa estar travado.
    /// </summary>
    public static void SetAuto(Document doc, bool on)
    {
        AcadDb.Database db = doc.Database;
        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            ViarioStore.SaveAutoUpdate(tr, db, on);
            tr.Commit();
        }

        DbState state = State(db);
        state.Auto = on;
        if (on)
        {
            // Sempre refaz: as linhas podem estar atrasadas mesmo sem pendencia nesta sessao.
            doc.Editor.WriteMessage("\n  Atualizacao automatica da rede ligada.");
            Regenerate(doc, quiet: false, force: true);
        }
        else
        {
            doc.Editor.WriteMessage("\n  Atualizacao automatica da rede desligada: mexa nos eixos a vontade e use \"Atualizar rede\" (C3DVIARIO > ATUalizar) quando quiser ver o resultado.");
        }

        ViarioPanel.NotifyChanged(doc);
    }

    // ------------------------------------------------------------------
    // Disparo da atualizacao
    // ------------------------------------------------------------------

    private static void OnCommandWillStart(object? sender, CommandEventArgs e) => ViarioGripPreview.Arm(e.GlobalCommandName);

    private static void OnCommandStopped(object? sender, CommandEventArgs e)
    {
        ViarioGripPreview.Disarm();
        ViarioPanel.FimAoVivo(cancelado: true);
    }

    private static void OnCommandEnded(object? sender, CommandEventArgs e)
    {
        ViarioGripPreview.Disarm();
        ViarioPanel.FimAoVivo(cancelado: false);
        if (sender is not Document doc || Suspended)
            return;

        try
        {
            DbState state = State(doc.Database);
            bool linesTouched = state.LinesTouched;
            state.LinesTouched = false;

            ViarioPanel.ConferirRelevo();
            if (UndoCommands.Contains(e.GlobalCommandName))
            {
                // A opcao salva pode ter sido desfeita junto; os objetos do Civil tambem (Gerar desfeito).
                state.Auto = null;
                ViarioCivil.Forget(doc.Database);
                ViarioRelevoFonte.TudoMudou(doc.Database);
                ViarioCivilRelevo.Desfeito(doc.Database);
                bool auto = IsAuto(doc.Database);
                state.Dirty.Clear();
                ViarioGripPreview.Invalidate();
                if (auto)
                {
                    // O desfazer restaurou eixos e linhas juntos.
                    state.Pending = false;
                }
                else if (linesTouched)
                {
                    // Atualizacao manual: o desfazer pode ter trazido linhas de outra rede
                    // (um "Atualizar rede" desfeito, por exemplo).
                    state.Pending = true;
                }

                ViarioPanel.NotifyChanged(doc);
                return;
            }

            if (!IsAuto(doc.Database))
            {
                // Linha gerada apagada/mexida a mao: o "Atualizar rede" a refaz.
                bool wasPending = state.Pending;
                if (linesTouched)
                    state.Pending = true;
                ManualIdle(doc, state);
                if (!wasPending && state.Pending)
                    ViarioPanel.NotifyChanged(doc);
                return;
            }

            if (!state.Pending)
            {
                ViarioCivilRelevo.Conferir(doc);
                return;
            }

            using (doc.LockDocument())
                Regenerate(doc, quiet: true);
        }
        catch
        {
            // Tenta de novo no Idle.
        }
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (_syncing || Suspended)
            return;

        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;

        try
        {
            // Profile ou Surface mexido sem comando (Panorama, Toolspace).
            ViarioPanel.ConferirRelevo();
            DbState state = State(doc.Database);
            if (!state.Pending && !ViarioCivilRelevo.Mudou(doc.Database))
                return;

            bool auto = IsAuto(doc.Database);
            if (!auto && (!state.Pending || (state.Dirty.Count == 0 && state.NotifiedVersion == state.Version)))
                return;

            if (!doc.Editor.IsQuiescent ||
                !string.IsNullOrEmpty(doc.CommandInProgress) ||
                Convert.ToInt32(AcApp.GetSystemVariable("CMDACTIVE")) != 0 ||
                System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None)
            {
                return;
            }

            if (!auto)
            {
                // Edicao pela paleta de propriedades com a atualizacao manual.
                ManualIdle(doc, state);
                return;
            }

            if (!state.Pending)
            {
                ViarioCivilRelevo.Conferir(doc, parado: true);
                return;
            }

            using (doc.LockDocument())
                Regenerate(doc, quiet: true);
        }
        catch
        {
            // Proxima oportunidade.
        }
    }

    // ------------------------------------------------------------------
    // Regeneracao
    // ------------------------------------------------------------------

    /// <summary>Entradas do motor a partir dos eixos do desenho.</summary>
    public static List<AxisInput> CollectAxes(AcadDb.Database db, AcadDb.Transaction tr, Dictionary<string, RoadSection> sections)
    {
        DbState state = State(db);
        EnsureScanned(db, tr, state);

        List<AxisInput> axes = new();
        RoadSection fallback = sections.Values.FirstOrDefault() ?? ViarioStore.DefaultSection();

        foreach (AcadDb.ObjectId id in state.Axes.ToList())
        {
            if (id.IsNull || id.IsErased)
            {
                state.AxisCache.Remove(id);
                continue;
            }

            if (!state.AxisCache.TryGetValue(id, out CachedAxis? c))
            {
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not AcadDb.Curve curve)
                    continue;

                if (!ViarioStore.ReadAxis(curve, out string sectionId, out double? radius, out List<AxisEvent> events, out bool chained))
                {
                    state.Axes.Remove(id);
                    continue;
                }

                bool inModel = string.Equals(curve.BlockName, AcadDb.BlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase);
                c = new CachedAxis
                {
                    Key = curve.Handle.ToString() ?? string.Empty,
                    Path = inModel ? ViarioStore.ToPath(curve) : null,
                    SectionId = sectionId,
                    Radius = radius,
                    Events = events,
                    Chained = chained,
                    InModel = inModel,
                    Name = ViarioStore.AxisName(curve)
                };

                // Objeto aberto para escrita nesta transacao: le de novo na proxima vez.
                if (!curve.IsWriteEnabled)
                    state.AxisCache[id] = c;
            }

            if (!c.InModel || c.Path is null)
                continue;

            RoadSection section = sections.TryGetValue(c.SectionId, out RoadSection? sec) ? sec : fallback;
            axes.Add(new AxisInput(c.Key, c.Path, section, c.Radius, c.Events, c.Chained));
        }

        return axes;
    }

    /// <summary>Nomes proprios dos eixos (chave = handle), do cache de leitura: sem abrir os eixos de novo.</summary>
    public static Dictionary<string, string> AxisNames(AcadDb.Database db, IEnumerable<string> keys)
    {
        DbState state = State(db);
        Dictionary<string, string> cached = new(StringComparer.Ordinal);
        foreach (CachedAxis c in state.AxisCache.Values)
            cached[c.Key] = c.Name;

        Dictionary<string, string> names = new(StringComparer.Ordinal);
        List<string> missing = new();
        foreach (string key in keys)
        {
            if (!cached.TryGetValue(key, out string? name))
                missing.Add(key);
            else if (name.Length > 0)
                names[key] = name;
        }

        if (missing.Count > 0)
        {
            foreach ((string key, string name) in ViarioStore.ReadAxisNames(db, missing))
                names[key] = name;
        }

        return names;
    }

    /// <summary>Configuracao do motor a partir do DWG.</summary>
    public static EngineSettings EngineSettingsFor(AcadDb.Database db)
    {
        ViarioStore.Settings settings = ViarioStore.LoadSettings(db);
        return new EngineSettings
        {
            SnapTolerance = settings.SnapTolerance,
            MedianSetback = settings.MedianSetback,
            EndCapture = settings.Capture,
            CornerRadius = ViarioStore.LoadCornerRadii(db),
            SlipLanes = ViarioStore.LoadSlipLanes(db),
            RemovedIslands = ViarioStore.LoadRemovedIslands(db),
            IslandRadii = ViarioStore.LoadIslandRadii(db)
        };
    }

    /// <summary>
    /// Calcula a rede atual sem alterar o desenho (reaproveita a ultima rede calculada
    /// se nada mudou desde entao).
    /// </summary>
    public static (List<AxisInput> Axes, ViarioResult Result) Current(AcadDb.Database db)
    {
        DbState state = State(db);
        if (Valid(db, state) is Snapshot last)
            return (new List<AxisInput>(last.Axes), last.Result);

        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        List<AxisInput> axes = CollectAxes(db, tr, SectionMap(db));
        ViarioResult result = ViarioEngine.Compute(axes, EngineSettingsFor(db));
        Remember(db, state, axes, result);
        return (new List<AxisInput>(axes), result);
    }

    /// <summary>A rede atual e as chaves das linhas que existem no desenho.</summary>
    public static (List<AxisInput> Axes, ViarioResult Result, HashSet<string> ExistingKeys) ComputeCurrent(AcadDb.Database db)
    {
        (List<AxisInput> axes, ViarioResult result) = Current(db);
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        return (axes, result, ExistingKeys(db, tr));
    }

    /// <summary>So os eixos atuais (do cache de leitura), sem calcular a rede nem ler as linhas geradas.</summary>
    public static List<AxisInput> CurrentAxesOnly(AcadDb.Database db)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        return CollectAxes(db, tr, SectionMap(db));
    }

    /// <summary>Eixos atuais e chaves das linhas existentes, sem calcular a rede.</summary>
    public static (List<AxisInput> Axes, HashSet<string> ExistingKeys) CurrentAxes(AcadDb.Database db)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        return (CollectAxes(db, tr, SectionMap(db)), ExistingKeys(db, tr));
    }

    /// <summary>
    /// Rede para o painel. Com a atualizacao automatica, a atual (calculada se preciso);
    /// desligada, os eixos atuais com a ultima rede calculada, sem recalcular.
    /// </summary>
    public static NetworkView View(AcadDb.Database db)
    {
        DbState state = State(db);
        bool auto = IsAuto(db);
        // O painel passa a mostrar esta versao: o Idle nao precisa avisar de novo.
        state.NotifiedVersion = state.Version;
        if (Valid(db, state) is Snapshot last)
            return new NetworkView(new List<AxisInput>(last.Axes), last.Result, !auto && state.Pending, false);

        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        List<AxisInput> axes = CollectAxes(db, tr, SectionMap(db));
        if (!auto)
            return new NetworkView(axes, state.Last?.Result ?? new ViarioResult(), state.Pending, state.Last is null);

        ViarioResult result = ViarioEngine.Compute(axes, EngineSettingsFor(db));
        Remember(db, state, axes, result);
        return new NetworkView(new List<AxisInput>(axes), result, false, false);
    }

    /// <summary>Esquece a rede guardada (o proximo calculo e completo).</summary>
    public static void Forget(AcadDb.Database db) => State(db).Last = null;

    /// <summary>
    /// Eixos trazidos de outro desenho (WblockCloneObjects): na hora do ObjectAppended a XData
    /// ainda pode nao ser legivel (RegApp traduzido depois), entao o evento nao os marca como
    /// pendentes. Registra os eixos no estado e deixa a rede pendente, para ser refeita.
    /// </summary>
    public static void NotifyImported(AcadDb.Database db, IEnumerable<AcadDb.ObjectId> axes)
    {
        DbState state = State(db);
        // Estado do destino zerado: o proximo calculo varre o desenho de novo (eixos e linhas
        // geradas que ja estavam la) e le cada eixo do zero, sem cache.
        state.AxisCache.Clear();
        state.Generated.Clear();
        state.Scanned = false;
        foreach (AcadDb.ObjectId id in axes)
        {
            if (id.IsNull)
                continue;
            state.Axes.Add(id);
            state.Dirty.Add(id);
        }
        state.Last = null;
        state.Pending = true;
        state.Version++;
        ViarioGripPreview.Invalidate();
    }

    private static Snapshot? Valid(AcadDb.Database db, DbState state) =>
        state.Last is Snapshot last && last.Version == state.Version &&
        string.Equals(last.Signature, ViarioStore.RecordsSignature(db), StringComparison.Ordinal)
            ? last
            : null;

    private static void Remember(AcadDb.Database db, DbState state, List<AxisInput> axes, ViarioResult result) =>
        state.Last = new Snapshot { Version = state.Version, Signature = ViarioStore.RecordsSignature(db), Axes = axes, Result = result };

    /// <summary>Chaves geometricas das linhas geradas que existem hoje no desenho.</summary>
    public static HashSet<string> ExistingKeys(AcadDb.Database db, AcadDb.Transaction tr)
    {
        DbState state = State(db);
        EnsureScanned(db, tr, state);

        HashSet<string> keys = new();
        foreach (AcadDb.ObjectId id in state.Generated)
        {
            if (id.IsNull || id.IsErased)
                continue;

            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is AcadDb.Polyline pl &&
                ViarioStore.ReadTag(pl, out string levelText) == ViarioStore.TagGenerated)
            {
                keys.Add(ViarioStore.GeometryKey(pl, ViarioStore.ParseLevel(levelText)));
            }
        }

        return keys;
    }

    private static void EnsureScanned(AcadDb.Database db, AcadDb.Transaction tr, DbState state)
    {
        if (state.Scanned)
            return;

        AcadDb.BlockTable bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
        AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForRead);

        foreach (AcadDb.ObjectId id in ms)
        {
            string dxf = id.ObjectClass.DxfName;
            if (dxf != "LWPOLYLINE" && dxf != "LINE" && dxf != "ARC" && dxf != "CIRCLE")
                continue;

            AcadDb.DBObject obj = tr.GetObject(id, AcadDb.OpenMode.ForRead, false);
            string? tag = ViarioStore.ReadTag(obj, out _);
            if (tag == ViarioStore.TagAxis)
                state.Axes.Add(id);
            else if (tag == ViarioStore.TagGenerated)
                state.Generated.Add(id);
        }

        state.Scanned = true;
    }

    /// <summary>
    /// Eixos com concordancia mantida: depois de um grip, STRETCH ou MOVE de vertice,
    /// refaz a cadeia (retas na direcao corrente, arcos tangentes) a partir dos
    /// vertices atuais. Devolve quantos eixos foram reescritos.
    /// </summary>
    private static int EnforceChains(AcadDb.Transaction tr, DbState state, HashSet<AcadDb.ObjectId>? only = null)
    {
        int count = 0;
        foreach (AcadDb.ObjectId id in only is null ? state.Axes.ToList() : state.Axes.Where(only.Contains).ToList())
        {
            if (id.IsNull || id.IsErased)
                continue;

            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not AcadDb.Polyline pl ||
                pl.Closed || pl.NumberOfVertices < 3 || !ViarioStore.IsChained(pl))
            {
                continue;
            }

            (List<V2> pts, List<double> bulges) = ViarioStore.Vertices(pl);
            state.ChainSnapshot.TryGetValue(id, out (List<V2> Pts, List<double> Bulges) prev);
            (List<V2> np, List<double> nb, bool changed) = ViarioChain.Solve(pts, bulges, prev.Pts, prev.Bulges);
            state.ChainSnapshot[id] = (np, nb);
            if (!changed)
                continue;

            pl.UpgradeOpen();
            for (int i = 0; i < np.Count; i++)
            {
                pl.SetPointAt(i, new Autodesk.AutoCAD.Geometry.Point2d(np[i].X, np[i].Y));
                pl.SetBulgeAt(i, i < nb.Count ? nb[i] : 0.0);
            }

            count++;
        }

        return count;
    }

    /// <summary>
    /// Atualizacao manual, fim de comando ou Idle: refaz so a concordancia dos eixos mexidos
    /// (barato) e avisa o painel quando os eixos mudaram.
    /// </summary>
    private static void ManualIdle(Document doc, DbState state)
    {
        if (state.Dirty.Count > 0 && !_syncing)
        {
            HashSet<AcadDb.ObjectId> dirty = new(state.Dirty);
            state.Dirty.Clear();
            _syncing = true;
            try
            {
                AcadDb.Database db = doc.Database;
                using (doc.LockDocument())
                {
                    using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
                    EnsureScanned(db, tr, state);
                    int count = EnforceChains(tr, state, dirty);
                    tr.Commit();
                    if (count > 0)
                        state.Version++;
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        if (state.NotifiedVersion != state.Version)
        {
            state.NotifiedVersion = state.Version;
            ViarioPanel.NotifyChanged(doc);
        }
    }

    public static Dictionary<string, RoadSection> SectionMap(AcadDb.Database db) =>
        ViarioStore.LoadSections(db).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());

    /// <summary>
    /// Refaz a rede inteira e aplica so as diferencas. O documento precisa estar
    /// travado (comando em andamento ou LockDocument). Com a atualizacao automatica
    /// desligada, so marca a rede como pendente (salvo com force: o "Atualizar rede").
    /// </summary>
    public static ViarioResult? Regenerate(Document doc, bool quiet, bool force = false)
    {
        if (_syncing)
            return null;

        AcadDb.Database db = doc.Database;
        DbState state = State(db);
        if (!force && !IsAuto(db))
        {
            // Avisa uma vez, quando a rede passa a ficar pendente.
            if (!state.Pending)
                doc.Editor.WriteMessage("\n  Atualizacao automatica desligada: a rede fica pendente ate \"Atualizar rede\" (C3DVIARIO > ATUalizar).");
            state.Pending = true;
            ViarioPanel.NotifyChanged(doc);
            return null;
        }

        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        _syncing = true;

        try
        {
            Dictionary<string, RoadSection> sections = SectionMap(db);
            HashSet<string> released = ViarioStore.LoadReleased(db);
            ViarioResult result;
            List<AxisInput> axes;
            int created = 0, erased = 0;

            using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
            {
                EnsureScanned(db, tr, state);
                int rechained = EnforceChains(tr, state);
                state.Dirty.Clear();
                if (rechained > 0 && !quiet)
                    doc.Editor.WriteMessage($"\n  Concordancia refeita em {rechained} eixo(s).");

                if (rechained == 0 && Valid(db, state) is Snapshot last)
                {
                    axes = new List<AxisInput>(last.Axes);
                    result = last.Result;
                }
                else
                {
                    axes = CollectAxes(db, tr, sections);
                    result = ViarioEngine.Compute(axes, EngineSettingsFor(db));
                    Remember(db, state, axes, result);
                    axes = new List<AxisInput>(axes);
                }

                // Linhas desejadas por chave (multiconjunto).
                Dictionary<string, List<OutputLine>> wanted = new();
                foreach (OutputLine line in result.Lines)
                {
                    string key = ViarioStore.GeometryKey(line);
                    if (released.Contains(key))
                        continue;
                    if (!wanted.TryGetValue(key, out List<OutputLine>? list))
                        wanted[key] = list = new List<OutputLine>();
                    list.Add(line);
                }

                // Linhas existentes: mantem as iguais, apaga as demais.
                foreach (AcadDb.ObjectId id in state.Generated.ToList())
                {
                    if (id.IsNull || id.IsErased)
                    {
                        state.Generated.Remove(id);
                        continue;
                    }

                    AcadDb.DBObject obj = tr.GetObject(id, AcadDb.OpenMode.ForRead, false);
                    if (obj is not AcadDb.Polyline pl || ViarioStore.ReadTag(pl, out string levelText) != ViarioStore.TagGenerated)
                    {
                        state.Generated.Remove(id);
                        continue;
                    }

                    EdgeLevel level = ViarioStore.ParseLevel(levelText);
                    string key = ViarioStore.GeometryKey(pl, level);
                    bool rightLayer = string.Equals(pl.Layer, ViarioStore.LayerFor(level), StringComparison.OrdinalIgnoreCase);
                    if (rightLayer && wanted.TryGetValue(key, out List<OutputLine>? list) && list.Count > 0)
                    {
                        list.RemoveAt(list.Count - 1);
                        continue;
                    }

                    pl.UpgradeOpen();
                    pl.Erase();
                    state.Generated.Remove(id);
                    erased++;
                }

                List<OutputLine> toCreate = wanted.Values.SelectMany(l => l).ToList();
                if (toCreate.Count > 0)
                {
                    ViarioStore.EnsureRegApp(tr, db);
                    ViarioStore.EnsureLayers(tr, db);

                    AcadDb.BlockTable bt = (AcadDb.BlockTable)tr.GetObject(db.BlockTableId, AcadDb.OpenMode.ForRead);
                    AcadDb.BlockTableRecord ms = (AcadDb.BlockTableRecord)tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace], AcadDb.OpenMode.ForWrite);

                    foreach (OutputLine line in toCreate)
                    {
                        AcadDb.Polyline pl = ViarioStore.ToPolyline(line.Segs, line.Closed);
                        pl.SetDatabaseDefaults(db);
                        pl.Layer = ViarioStore.LayerFor(line.Level);
                        AcadDb.ObjectId id = ms.AppendEntity(pl);
                        tr.AddNewlyCreatedDBObject(pl, true);
                        ViarioStore.SetTag(pl, ViarioStore.TagGenerated, line.Level.ToString());
                        state.Generated.Add(id);
                        created++;
                    }
                }

                tr.Commit();
            }

            state.Pending = false;
            state.LinesTouched = false;
            ViarioGripPreview.Invalidate();

            // Objetos do Civil acompanham a rede quando ja foram gerados.
            ViarioCivil.Report? civil = null;
            if (ViarioCivil.IsActive(db))
            {
                try
                {
                    civil = ViarioCivil.Sync(doc, axes, result, create: false);
                }
                catch (System.Exception ex)
                {
                    doc.Editor.WriteMessage("\n  [AVISO] Objetos do Civil nao atualizados: " + ex.Message);
                }
            }

            // E o que depende das elevacoes: perfis amarrados e Surface da rede. A demora desta tem aviso proprio.
            ViarioCivilRelevo.Report? relevo = null;
            clock.Stop();
            try
            {
                relevo = ViarioCivilRelevo.Gravar(doc, axes, result, civil, sozinho: !force);
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage("\n  [AVISO] Elevacoes no Civil nao atualizadas: " + ex.Message);
            }

            clock.Start();

            // Sinalizacao previa acompanha a rede quando o bloco existe.
            try
            {
                ViarioSignageSync.Sync(doc, axes, result, create: false);
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage("\n  [AVISO] Sinalizacao nao atualizada: " + ex.Message);
            }

            // Hachura do pavimento acompanha a rede enquanto existir. Os avisos do contorno
            // vao para o log (antes se perdiam) e, fora do modo quieto, uma linha resume.
            try
            {
                List<string> hatchMessages = new();
                int hatchLoops = ViarioHatchSync.Sync(doc, axes, result, create: false, hatchMessages);
                if (hatchLoops >= 0 && hatchMessages.Count > 0)
                {
                    foreach (string m in hatchMessages.Distinct())
                        Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Viario", "Hachura: " + m);
                    if (!quiet)
                        doc.Editor.WriteMessage($"\n  [HACHURA] {hatchMessages.Distinct().Count()} aviso(s) no contorno; detalhes no C3DLOG.");
                }
            }
            catch (System.Exception ex)
            {
                doc.Editor.WriteMessage("\n  [AVISO] Hachura nao atualizada: " + ex.Message);
            }

            // O que as saidas gravaram nos registros do modulo nao muda a rede.
            if (state.Last is Snapshot done && ReferenceEquals(done.Result, result))
                done.Signature = ViarioStore.RecordsSignature(db);

            ViarioPanel.NotifyChanged(doc);

            if (civil is not null)
            {
                foreach (string m in civil.Messages.Distinct().Take(6))
                    doc.Editor.WriteMessage("\n  [CIVIL] " + m);
            }

            ViarioCivilRelevo.Falar(doc, relevo);

            // Sempre no log (diagnostico de "nao desenhou nada" em outro desenho).
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Viario",
                $"Rede refeita em \"{System.IO.Path.GetFileName(db.Filename)}\": {axes.Count} eixo(s), {result.Nodes.Count} no(s), {result.Lines.Count} linha(s) | criadas {created}, removidas {erased} ({clock.Elapsed.TotalSeconds:0.00} s).");
            if (!quiet)
            {
                doc.Editor.WriteMessage(
                    $"\n  Rede viaria: {result.Nodes.Count} no(s), {result.Lines.Count} linha(s) | criadas {created}, removidas {erased}.");
                WriteWarnings(doc, result);
            }

            // Rede pesada para refazer a cada edicao: sugere a atualizacao manual uma vez.
            if (!force && !state.SlowHinted && clock.Elapsed.TotalSeconds > 4.0)
            {
                state.SlowHinted = true;
                doc.Editor.WriteMessage(
                    $"\n  A rede levou {clock.Elapsed.TotalSeconds:0} s para ser refeita. Em redes grandes, desligue a atualizacao automatica " +
                    "(botao Auto no explorador ou C3DVIARIO > AUtomatico) e use \"Atualizar rede\" quando quiser.");
            }

            return result;
        }
        finally
        {
            _syncing = false;
        }
    }

    public static void WriteWarnings(Document doc, ViarioResult result)
    {
        List<string> warnings = result.Warnings.Distinct().ToList();
        foreach (string warning in warnings.Take(8))
            doc.Editor.WriteMessage("\n  [AVISO] " + warning);
        if (warnings.Count > 8)
            doc.Editor.WriteMessage($"\n  ... mais {warnings.Count - 8} aviso(s).");
    }
}
