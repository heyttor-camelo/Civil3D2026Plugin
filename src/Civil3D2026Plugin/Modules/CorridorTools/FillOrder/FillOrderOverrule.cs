using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcGi = Autodesk.AutoCAD.GraphicsInterface;

namespace Civil3D2026Plugin.Modules.CorridorTools.FillOrder;

/// <summary>Uma peca do desenho do Corridor (o que o EXPLODE devolve), na ordem em que o Civil desenha.</summary>
internal sealed class FillPeca
{
    public int Indice { get; init; }
    public bool Hachura { get; init; }

    /// <summary>layer|pattern|cor (so hachuras).</summary>
    public string Assinatura { get; init; } = "";

    public AcadDb.Entity Entidade { get; init; } = null!;
}

/// <summary>
/// Desenho do Corridor desmontado pelo EXPLODE (sem mexer no DWG) e guardado em memoria por Corridor,
/// ja na ordem escolhida. Montado no Idle ou pelo comando (thread principal); o overrule so le.
///
/// Regra do Civil medida em 20/12/2026 (docs/DIARIO.md, thread "Entender a ordem das hachuras"): o Corridor
/// desenha os fills por baseline, region e offset da borda do link; nao ha opcao para mudar. Aqui os fills sao
/// redesenhados na ordem da lista do C3DORDEMFILL. Vale so com o plugin carregado (xref, outro PC ou eTransmit
/// sem o plugin mostram a ordem do Civil).
/// </summary>
internal static class FillOrderCache
{
    private static Dictionary<AcadDb.ObjectId, AcadDb.Entity[]> _cache = new();
    private static readonly object Sync = new();
    private static readonly HashSet<AcadDb.ObjectId> Pendentes = new();
    private static readonly List<AcadDb.Entity> ParaDescartar = new();
    private static readonly HashSet<AcadDb.Database> Recarregar = new();

    /// <summary>True enquanto o plugin explode um Corridor: o overrule fica de fora.</summary>
    public static volatile bool Explodindo;

    public static AcadDb.Entity[]? Obter(AcadDb.ObjectId id) =>
        Volatile.Read(ref _cache).TryGetValue(id, out var lista) ? lista : null;

    /// <summary>Pede a montagem no proximo Idle (chamado do desenho: so marca).</summary>
    public static void Pedir(AcadDb.ObjectId id)
    {
        lock (Sync)
            Pendentes.Add(id);
    }

    /// <summary>Corridor mudou (rebuild): o desenho volta ao do Civil ate a nova montagem.</summary>
    public static void Invalidar(AcadDb.ObjectId id)
    {
        lock (Sync)
        {
            Pendentes.Add(id);
            if (!_cache.TryGetValue(id, out var velho))
                return;
            var copia = new Dictionary<AcadDb.ObjectId, AcadDb.Entity[]>(_cache);
            copia.Remove(id);
            Volatile.Write(ref _cache, copia);
            ParaDescartar.AddRange(velho);
        }
    }

    public static void PedirRecarga(AcadDb.Database db)
    {
        lock (Sync)
            Recarregar.Add(db);
    }

    public static void EsquecerDesenho(AcadDb.Database db)
    {
        lock (Sync)
        {
            foreach (var id in _cache.Keys.Where(k => k.Database == db).ToList())
                Invalidar(id);
            Pendentes.RemoveWhere(k => k.Database == db);
            Recarregar.Remove(db);
        }
    }

    /// <summary>
    /// Desmonta o Corridor no que o Civil desenha (BlockReference anonimo com linhas e hachuras), na ordem
    /// do Civil. Nao grava nada. Thread principal, fora do desenho.
    /// </summary>
    public static List<FillPeca> Explodir(AcadDb.Entity corridor)
    {
        var pecas = new List<FillPeca>();
        bool antes = Explodindo;
        Explodindo = true;
        try
        {
            Juntar(corridor, pecas, 0);
        }
        finally
        {
            Explodindo = antes;
        }
        return pecas;
    }

    private static void Juntar(AcadDb.Entity e, List<FillPeca> pecas, int nivel)
    {
        var col = new AcadDb.DBObjectCollection();
        e.Explode(col);
        foreach (AcadDb.DBObject o in col)
        {
            if (o is AcadDb.BlockReference br && nivel < 6)
            {
                try { Juntar(br, pecas, nivel + 1); }
                finally { br.Dispose(); }
                continue;
            }
            if (o is not AcadDb.Entity ent)
            {
                o.Dispose();
                continue;
            }
            bool h = ent is AcadDb.Hatch;
            pecas.Add(new FillPeca
            {
                Indice = pecas.Count,
                Hachura = h,
                Assinatura = h ? Assinatura((AcadDb.Hatch)ent) : "",
                Entidade = ent
            });
        }
    }

    public static string Assinatura(AcadDb.Hatch h) => h.Layer + "|" + h.PatternName + "|" + h.Color;

    /// <summary>
    /// Ordem de desenho: hachuras de baixo para cima conforme a lista (as que nao estao na lista ficam no
    /// fundo, na ordem do Civil); dentro de um mesmo fill vale a ordem do Civil. As demais pecas (linhas)
    /// vao depois de todas as hachuras (LinhasPorCima) ou antes.
    /// </summary>
    public static List<FillPeca> Ordenar(IReadOnlyList<FillPeca> pecas, FillOrderConfig cfg)
    {
        var posicao = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < cfg.Ordem.Count; i++)
            posicao.TryAdd(cfg.Ordem[i], i);

        // rank maior = mais embaixo = desenhado primeiro
        int Rank(FillPeca p) => posicao.TryGetValue(p.Assinatura, out int i) ? i : int.MaxValue;

        var hachuras = pecas.Where(p => p.Hachura).OrderByDescending(Rank).ThenBy(p => p.Indice).ToList();
        var linhas = pecas.Where(p => !p.Hachura).ToList();
        return cfg.LinhasPorCima ? hachuras.Concat(linhas).ToList() : linhas.Concat(hachuras).ToList();
    }

    /// <summary>Monta o desenho reordenado de um Corridor. False se nao tem ordem propria ou falhou.</summary>
    public static bool Montar(AcadDb.Transaction tr, AcadDb.ObjectId id)
    {
        if (id.IsNull || id.IsErased || id.Database is not AcadDb.Database db)
            return false;
        if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not CivilDb.Corridor corr)
            return false;
        FillOrderConfig? cfg = FillOrderStore.Obter(db, corr.Handle.Value);
        if (cfg is null)
            return false;

        List<FillPeca> pecas = Explodir(corr);
        // O EXPLODE devolve na Defpoints o que o estilo poe nela, e objeto na Defpoints nao plota. No desenho do
        // Corridor o Civil ignora essa layer (plota mesmo com ela desligada ou congelada): vale a do Corridor.
        foreach (FillPeca p in pecas.Where(p => p.Entidade.Layer.Equals("Defpoints", StringComparison.OrdinalIgnoreCase)))
            p.Entidade.LayerId = corr.LayerId;
        AcadDb.Entity[] ordem = Ordenar(pecas, cfg).Select(p => p.Entidade).ToArray();
        lock (Sync)
        {
            if (_cache.TryGetValue(id, out var velho))
                ParaDescartar.AddRange(velho);
            var copia = new Dictionary<AcadDb.ObjectId, AcadDb.Entity[]>(_cache) { [id] = ordem };
            Volatile.Write(ref _cache, copia);
            Pendentes.Remove(id);
        }
        Infrastructure.PluginLog.Info("ORDEMFILL", "Corridor " + corr.Name + ": " + pecas.Count(p => p.Hachura) + " hachuras e " +
                                                   pecas.Count(p => !p.Hachura) + " linhas redesenhadas na ordem escolhida.");
        return true;
    }

    /// <summary>Libera as pecas antigas (so depois do Regen, quando ninguem mais as desenha).</summary>
    public static void Descartar()
    {
        List<AcadDb.Entity> lista;
        lock (Sync)
        {
            if (ParaDescartar.Count == 0)
                return;
            lista = ParaDescartar.ToList();
            ParaDescartar.Clear();
        }
        foreach (var e in lista)
        {
            try { e.Dispose(); }
            catch { /* ja liberada */ }
        }
    }

    /// <summary>Trabalho do Idle: recarrega a configuracao e monta o que foi pedido no desenho ativo.</summary>
    public static void Processar(Document doc)
    {
        AcadDb.Database db = doc.Database;
        bool recarregar;
        List<AcadDb.ObjectId> ids;
        lock (Sync)
        {
            recarregar = Recarregar.Remove(db);
            ids = Pendentes.Where(k => k.Database == db).ToList();
        }
        if (!recarregar && ids.Count == 0)
            return;

        bool mudou = false;
        using (doc.LockDocument())
        {
            if (recarregar)
            {
                FillOrderStore.Carregar(db);
                // Corridors que perderam ou ganharam a ordem (UNDO, outro comando)
                foreach (var id in Volatile.Read(ref _cache).Keys.Where(k => k.Database == db).ToList())
                {
                    if (!FillOrderStore.Tem(db, id.Handle.Value))
                    {
                        Invalidar(id);
                        lock (Sync) Pendentes.Remove(id);
                        mudou = true;
                    }
                    else
                    {
                        Invalidar(id);
                    }
                }
                foreach (long h in FillOrderStore.Handles(db))
                {
                    if (db.TryGetObjectId(new AcadDb.Handle(h), out AcadDb.ObjectId id) && !id.IsErased)
                        Pedir(id);
                }
                lock (Sync)
                    ids = Pendentes.Where(k => k.Database == db).ToList();
            }

            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            foreach (var id in ids)
            {
                try
                {
                    if (Montar(tr, id))
                        mudou = true;
                    else
                        lock (Sync) Pendentes.Remove(id);
                }
                catch (System.Exception ex)
                {
                    lock (Sync) Pendentes.Remove(id);
                    Infrastructure.PluginLog.Erro("ORDEMFILL", "Falha ao montar a ordem dos fills do Corridor " + id.Handle + ".", ex);
                }
            }
            tr.Commit();

            if (mudou)
                doc.Editor.Regen();
        }
        Descartar();
    }
}

/// <summary>
/// Overrule do Corridor: com ordem propria (C3DORDEMFILL), o Corridor e desenhado pelas pecas do cache, com os
/// fills na ordem escolhida. Regras de seguranca iguais as do C3DOCULTARPLANTA: nada do DWG e aberto durante o
/// desenho, nenhuma excecao escapa e, sem cache pronto, o Civil desenha normalmente.
/// </summary>
internal sealed class FillOrderOverrule : AcGi.DrawableOverrule
{
    public override bool IsApplicable(RXObject overruledSubject)
    {
        try
        {
            return !FillOrderCache.Explodindo &&
                   overruledSubject is CivilDb.Corridor c &&
                   FillOrderStore.Tem(c.Database, c.Handle.Value);
        }
        catch
        {
            return false;
        }
    }

    public override bool WorldDraw(AcGi.Drawable drawable, AcGi.WorldDraw wd)
    {
        try
        {
            if (FillOrderCache.Explodindo || wd.RegenType != AcGi.RegenType.StandardDisplay || drawable is not AcadDb.Entity ent)
                return base.WorldDraw(drawable, wd);

            AcadDb.Entity[]? pecas = FillOrderCache.Obter(ent.ObjectId);
            if (pecas is null)
            {
                FillOrderCache.Pedir(ent.ObjectId);
                return base.WorldDraw(drawable, wd);
            }

            AcGi.Geometry g = wd.Geometry;
            foreach (AcadDb.Entity p in pecas)
                g.Draw(p);
            return true;
        }
        catch
        {
            return true; // nunca derruba o AutoCAD
        }
    }
}

/// <summary>Liga o overrule e os eventos (Idle, mudancas no Corridor e na configuracao).</summary>
internal static class FillOrderManager
{
    private static FillOrderOverrule? _overrule;
    private static readonly HashSet<Document> Ligados = new();

    public static void Initialize()
    {
        if (_overrule is not null)
            return;

        DocumentCollection docs = AcApp.DocumentManager;
        docs.DocumentCreated += (_, e) => { if (e.Document is not null) Ligar(e.Document); };
        docs.DocumentToBeDestroyed += (_, e) => { if (e.Document is not null) Desligar(e.Document); };
        foreach (Document d in docs)
            Ligar(d);

        _overrule = new FillOrderOverrule();
        Overrule.AddOverrule(RXObject.GetClass(typeof(CivilDb.Corridor)), _overrule, false);
        _overrule.SetCustomFilter();
        Overrule.Overruling = true;
        AcApp.Idle += OnIdle;
    }

    public static void Terminate()
    {
        try
        {
            AcApp.Idle -= OnIdle;
            if (_overrule is not null)
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(CivilDb.Corridor)), _overrule);
        }
        catch
        {
            // encerramento do AutoCAD
        }
        _overrule = null;
    }

    private static void Ligar(Document doc)
    {
        if (!Ligados.Add(doc))
            return;
        AcadDb.Database db = doc.Database;
        db.ObjectModified += OnObject;
        db.ObjectAppended += OnObject;
        db.ObjectErased += OnErased;
        FillOrderStore.Carregar(db);
        FillOrderCache.PedirRecarga(db);
    }

    private static void Desligar(Document doc)
    {
        if (!Ligados.Remove(doc))
            return;
        try
        {
            AcadDb.Database db = doc.Database;
            db.ObjectModified -= OnObject;
            db.ObjectAppended -= OnObject;
            db.ObjectErased -= OnErased;
            FillOrderCache.EsquecerDesenho(db);
            FillOrderStore.Remover(db);
        }
        catch
        {
        }
    }

    private static void OnObject(object? sender, AcadDb.ObjectEventArgs e) => Marcar(e.DBObject);

    private static void OnErased(object? sender, AcadDb.ObjectErasedEventArgs e) => Marcar(e.DBObject);

    private static void Marcar(AcadDb.DBObject? o)
    {
        try
        {
            if (o is null || FillOrderCache.Explodindo)
                return;
            if (o is CivilDb.Corridor c)
            {
                if (FillOrderStore.Tem(c.Database, c.Handle.Value))
                    FillOrderCache.Invalidar(c.ObjectId);
            }
            else if (o is AcadDb.Xrecord && FillOrderStore.EDicionario(o.OwnerId) && o.Database is AcadDb.Database db)
            {
                // UNDO/REDO do C3DORDEMFILL mexe nos Xrecords da configuracao
                FillOrderCache.PedirRecarga(db);
            }
        }
        catch
        {
        }
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        try
        {
            if (!doc.Editor.IsQuiescent || !string.IsNullOrEmpty(doc.CommandInProgress) ||
                System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None)
                return;
            FillOrderCache.Processar(doc);
        }
        catch (System.Exception ex)
        {
            Infrastructure.PluginLog.Erro("ORDEMFILL", "Falha no Idle da ordem dos fills.", ex);
        }
    }
}
