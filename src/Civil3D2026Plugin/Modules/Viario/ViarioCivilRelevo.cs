using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// O que no Civil depende das elevacoes da rede: o greide amarrado, os curb returns e os bordos do pavimento
/// (ViarioCivilProfiles.Amarrar) e a Surface (ViarioCivilSurface). Sai da mesma conta da vista 3D, depois dos
/// alinhamentos, e acompanha a rede, o greide e o terreno.
/// </summary>
internal static class ViarioCivilRelevo
{
    /// <summary>Acima disto (s) a Surface deixa de acompanhar sozinha e espera o "Atualizar rede".</summary>
    private const double Demora = 4.0;

    /// <summary>O que o usuario pediu, alem de levar para o Civil o que mudou.</summary>
    [Flags]
    internal enum Pedido
    {
        Nada = 0,

        /// <summary>Reescrever todos os perfis calculados.</summary>
        Perfis = 1,

        /// <summary>Ligar no greide amarrado os bordos do pavimento que seguem o outro, tambem com Corridor no desenho.</summary>
        Religar = 2,

        /// <summary>Criar a Surface ou reescrever a que existe.</summary>
        Surface = 4
    }

    internal sealed class Report
    {
        public string Nome { get; set; } = "";
        public bool Criada { get; set; }
        public bool Atualizada { get; set; }

        /// <summary>A Surface ficou com o que tinha (Lock, sem elevacoes ou erro).</summary>
        public bool Parada { get; set; }

        public int Pontos { get; set; }
        public int Triangulos { get; set; }
        public double Segundos { get; set; }
        public List<string> Mensagens { get; } = new();

        /// <summary>As mensagens que nao se repetem da vez anterior.</summary>
        public List<string> Novas { get; set; } = new();

        public override string ToString() => Nome.Length == 0 || Parada
            ? "Surface da rede: nao gravada."
            : $"Surface \"{Nome}\" {(Criada ? "criada" : Atualizada ? "refeita" : "ja estava em dia")}" +
              (Pontos > 0 ? $": {Pontos} pontos, {Triangulos} triangulos ({Segundos:0.0} s)." : ".");
    }

    /// <summary>O que se sabe da Surface da rede, para o painel.</summary>
    internal sealed record Situacao(string Nome, int Pontos, int Triangulos, bool Atrasada, int Eixos);

    private sealed class Acompanhamento
    {
        /// <summary>Contagem das mudancas do desenho na ultima vez que foi olhada.</summary>
        public (int, int, int) Visto;

        public AcadDb.ObjectId Surface;
        public bool Procurada;

        /// <summary>A Surface demora para gravar.</summary>
        public bool Lenta;

        /// <summary>A Surface esta atras da rede.</summary>
        public bool Atrasada;

        /// <summary>O que ja foi gravado: a rede, os alinhamentos dela e a marca do resto de que as elevacoes dependem.</summary>
        public ViarioResult? Rede;
        public ViarioCivil.Report? Civil;
        public string Marca = "";

        public HashSet<string> Ditas = new();

        /// <summary>Fim da ultima vez que acompanhou sozinho e quantas emendaram uma na outra.</summary>
        public DateTime Fim;
        public int Seguidas;
    }

    private static readonly Dictionary<AcadDb.Database, Acompanhamento> Desenhos = new();

    private static Acompanhamento De(AcadDb.Database db)
    {
        if (!Desenhos.TryGetValue(db, out Acompanhamento? a))
            Desenhos[db] = a = new Acompanhamento { Visto = ViarioRelevoFonte.Para(db).Estado };
        return a;
    }

    /// <summary>Procura a Surface uma vez so; o id continua valendo depois de um UNDO e de um REDO.</summary>
    private static AcadDb.ObjectId SurfaceDe(AcadDb.Database db)
    {
        Acompanhamento a = De(db);
        if (!a.Procurada)
            (a.Surface, a.Procurada) = (ViarioCivilSurface.Achar(db), true);
        return a.Surface.IsNull || a.Surface.IsErased ? AcadDb.ObjectId.Null : a.Surface;
    }

    public static bool TemSurface(AcadDb.Database db) => !SurfaceDe(db).IsNull;

    public static Situacao? Ver(AcadDb.Database db)
    {
        AcadDb.ObjectId id = SurfaceDe(db);
        if (id.IsNull)
            return null;
        Acompanhamento a = De(db);
        using LeituraCurta leitura = new(db);
        return leitura.Tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.TinSurface s
            ? new Situacao(s.Name, (int)s.GetGeneralProperties().NumberOfPoints, (int)s.GetTinProperties().NumberOfTriangles,
                a.Atrasada || Mudou(db) || ViarioSync.IsPending(db), ViarioStore.LoadSurfaceScope(db)?.Count ?? -1)
            : null;
    }

    public static void Esquecer(AcadDb.Database db) => Desenhos.Remove(db);

    /// <summary>Depois de um UNDO ou REDO: rede, perfis e Surface voltaram juntos; nao ha o que gravar.</summary>
    public static void Desfeito(AcadDb.Database db)
    {
        Acompanhamento a = De(db);
        a.Visto = ViarioRelevoFonte.Para(db).Estado;
        (a.Rede, a.Civil, a.Procurada) = (null, null, false);
    }

    // ------------------------------------------------------------------
    // Acompanhar
    // ------------------------------------------------------------------

    /// <summary>Se profile, alinhamento ou surface mudou desde a ultima vez (so compara numeros).</summary>
    public static bool Mudou(AcadDb.Database db) => ViarioRelevoFonte.Para(db).Estado != De(db).Visto;

    /// <summary>
    /// Leva para o Civil o greide ou o terreno que mudou, no fim de um comando ou com o desenho parado (Panorama,
    /// Toolspace). opcoes = mudou uma opcao das elevacoes, que nao esta em objeto nenhum do desenho.
    /// </summary>
    public static void Conferir(Document doc, bool parado = false, bool opcoes = false)
    {
        AcadDb.Database db = doc.Database;
        if (!opcoes && !Mudou(db))
            return;

        // Cada mudanca e olhada uma vez so, mesmo que nao de para gravar.
        Acompanhamento a = De(db);
        a.Visto = ViarioRelevoFonte.Para(db).Estado;
        bool alinhamentos = ViarioCivil.IsActive(db), perfis = alinhamentos && ViarioStore.LoadCivilProfiles(db).Enabled;
        if (!perfis && !TemSurface(db) && !(opcoes && alinhamentos))
            return;
        if (!ViarioSync.IsAuto(db))
        {
            a.Atrasada = true;
            return;
        }

        // Uma Surface que depende desta e serve de terreno faria a conta andar em circulo: para na quarta emendada.
        a.Seguidas = parado && (DateTime.UtcNow - a.Fim).TotalSeconds < 1.0 ? a.Seguidas + 1 : 0;
        if (a.Seguidas > 3)
        {
            a.Atrasada = true;
            return;
        }

        try
        {
            (_, ViarioResult rede) = ViarioSync.Current(db);
            if (rede.Axes.Count == 0)
                return;

            // Travar o documento fora de um comando abre um passo do Undo, mesmo sem gravar nada: so trava com o que gravar.
            if (!opcoes && EmDia(db, a, rede, perfis))
                return;

            using (doc.LockDocument())
            {
                // Uma opcao pode ser o caimento normal, que tambem esta na Superelevation dos alinhamentos.
                ViarioCivil.Report? civil = !perfis && !(opcoes && alinhamentos) ? null
                    : !opcoes && ReferenceEquals(a.Rede, rede) && a.Civil is not null ? a.Civil.SameObjects() : ViarioCivil.Sync(doc, rede, create: false);
                Falar(doc, Gravar(doc, rede, civil, sozinho: true));
            }
        }
        catch (System.Exception ex)
        {
            a.Atrasada = true;
            PluginLog.Erro("Viario", "Elevacoes no Civil", ex);
            doc.Editor.WriteMessage("\n  [AVISO] Elevacoes no Civil nao atualizadas: " + ex.Message);
        }
        finally
        {
            a.Fim = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Olha, sem travar o documento e sem gravar nada, se os perfis e a Surface ja estao com as elevacoes de agora: e o que o
    /// Gravar concluiria, acompanhando a edicao, antes de calcular.
    /// </summary>
    private static bool EmDia(AcadDb.Database db, Acompanhamento a, ViarioResult rede, bool perfis)
    {
        if (!ReferenceEquals(a.Rede, rede) || (perfis && a.Civil is null))
            return false;
        string? inicios = perfis ? ViarioCivilProfiles.Acompanhar(db, a.Civil!.SameObjects(), ViarioStore.LoadCivilProfiles(db), new List<string>(), olhar: true) : "";
        return inicios is not null && Ler(db, a, rede, perfis, inicios).Marca == a.Marca;
    }

    /// <summary>As elevacoes lidas dos greides e a marca de tudo de que os perfis e a Surface dependem.</summary>
    private static (Dictionary<string, Greide> Greides, RelevoOpcoes Opcoes, string Marca) Ler(AcadDb.Database db, Acompanhamento a, ViarioResult rede, bool perfis, string inicios)
    {
        ViarioRelevoFonte fonte = ViarioRelevoFonte.Para(db);
        RelevoOpcoes op = ViarioStore.LoadRelevo(db);
        fonte.Conferir(op.Superficie, rede.Axes);
        a.Visto = fonte.Estado;
        Dictionary<string, Greide> greides = new();
        Impressao lido = new();
        foreach (AxisInput axis in rede.Axes)
        {
            if (fonte.De(axis) is not Greide g)
                continue;
            greides[axis.Key] = g;
            lido.Junta((long)greides.Count).Junta((long)g.Fonte);
            foreach (double s in g.Estacas)
                lido.Junta(s).Junta(g.Em(s));
        }

        // O que conta e a elevacao lida: profile so tocado ou Surface mexida longe da rede nao refazem nada.
        return (greides, op, $"{lido}|{op.Marca()}|{perfis}|{inicios}");
    }

    /// <summary>Mostra o que ha de novo a dizer.</summary>
    public static void Falar(Document doc, Report? r)
    {
        foreach (string m in r?.Novas.Take(6) ?? Enumerable.Empty<string>())
            doc.Editor.WriteMessage("\n  [CIVIL] " + m);
    }

    // ------------------------------------------------------------------
    // Gravar
    // ------------------------------------------------------------------

    /// <summary>
    /// Grava os perfis que dependem das elevacoes (com os alinhamentos de civil) e a Surface, se ela existe. O documento
    /// precisa estar travado. Nulo = nada a fazer.
    /// </summary>
    /// <param name="sozinho">Acompanhando a edicao: a Surface que demora fica para o "Atualizar rede".</param>
    public static Report? Gravar(Document doc, ViarioResult rede, ViarioCivil.Report? civil, Pedido pedido = Pedido.Nada, bool sozinho = false)
    {
        AcadDb.Database db = doc.Database;
        Acompanhamento a = De(db);
        AcadDb.ObjectId surface = SurfaceDe(db);
        bool perfis = civil?.Profiles is not null, comSurface = pedido.HasFlag(Pedido.Surface) || !surface.IsNull;
        ViarioRelevoFonte fonte = ViarioRelevoFonte.Para(db);
        if (!perfis && !comSurface)
        {
            a.Visto = fonte.Estado;
            return null;
        }

        Report r = new();
        Stopwatch relogio = Stopwatch.StartNew();

        // Os greides vao com os eixos que mudaram antes de as elevacoes serem lidas deles.
        string inicios = perfis ? ViarioCivilProfiles.Acompanhar(db, civil!, ViarioStore.LoadCivilProfiles(db), r.Mensagens)! : "";
        (Dictionary<string, Greide> greides, RelevoOpcoes op, string marca) = Ler(db, a, rede, perfis, inicios);
        if (ReferenceEquals(a.Rede, rede) && a.Marca == marca && pedido == Pedido.Nada && civil?.Changed != true && (sozinho || !a.Atrasada))
            return null;

        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, greides, op);
        long calculo = relogio.ElapsedMilliseconds, dosPerfis = 0;
        ViarioRelevoFonte.Silencio = true;
        try
        {
            if (perfis)
            {
                relogio.Restart();
                GravarPerfis(db, relevo, fonte, civil!, pedido, r);
                dosPerfis = relogio.ElapsedMilliseconds;
            }

            if (comSurface && a.Lenta && sozinho)
            {
                a.Atrasada = true;
            }
            else if (comSurface)
            {
                relogio.Restart();
                GravarSurface(db, a, surface, relevo, pedido.HasFlag(Pedido.Surface), r);
                r.Segundos = relogio.Elapsed.TotalSeconds;
                a.Atrasada = r.Parada;
                bool lenta = r.Segundos > Demora;
                if (lenta && !a.Lenta)
                    r.Mensagens.Add($"A Surface da rede levou {r.Segundos:0} s: daqui em diante ela so e refeita no \"Atualizar rede\" (C3DVIARIO > ATUalizar).");
                a.Lenta = lenta;
            }
        }
        finally
        {
            ViarioRelevoFonte.Silencio = false;
        }

        (a.Rede, a.Civil, a.Marca) = (rede, civil, marca);
        List<string> mensagens = r.Mensagens.Distinct().ToList();
        r.Novas = pedido != Pedido.Nada ? mensagens : mensagens.Where(m => !a.Ditas.Contains(m)).ToList();
        a.Ditas = mensagens.ToHashSet();
        foreach (string m in r.Novas)
            PluginLog.Info("Viario", "Civil: " + m);
        PluginLog.Diag("Viario", $"Elevacoes no Civil: conta {calculo} ms, perfis {dosPerfis} ms, Surface {r.Segundos * 1000.0:0} ms" +
                                 (r.Pontos > 0 ? $" ({r.Pontos} pontos, {r.Triangulos} triangulos)." : "."));
        return r;
    }

    private static void GravarPerfis(AcadDb.Database db, ViarioRelevo relevo, ViarioRelevoFonte fonte, ViarioCivil.Report civil, Pedido pedido, Report r)
    {
        ViarioCivilProfiles.Report feitos = civil.Profiles!;
        int antes = feitos.Messages.Count;
        try
        {
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();

            // Religar um bordo do pavimento e recria-lo, e o target do Corridor que usa ele cairia.
            bool religar = pedido.HasFlag(Pedido.Religar) || CivilDocument.GetCivilDocument(db).CorridorCollection.Count == 0;
            ViarioCivilProfiles.Amarrar(tr, db, relevo, fonte, civil, ViarioStore.LoadCivilProfiles(db), pedido.HasFlag(Pedido.Perfis), religar);
            tr.Commit();
        }
        catch (System.Exception ex)
        {
            r.Mensagens.Add("Perfis: " + ex.Message);
            PluginLog.Erro("Viario", "Perfis no Civil", ex);
        }

        r.Mensagens.AddRange(feitos.Messages.Skip(antes));
        if (feitos.PavementUntied > 0)
        {
            r.Mensagens.Add($"{feitos.PavementUntied} bordo(s) do pavimento seguem o greide sem a amarracao, porque ha Corridor no desenho. " +
                            "Para ligar no greide amarrado: C3DVIARIOCIVIL > Perfis > Refazer.");
        }
    }

    private static void GravarSurface(AcadDb.Database db, Acompanhamento a, AcadDb.ObjectId id, ViarioRelevo relevo, bool refazer, Report r)
    {
        try
        {
            if (Montar(relevo, ViarioStore.LoadSurfaceScope(db), out int semElevacao) is not SuperficieDaRede rede)
            {
                r.Parada = true;
                r.Mensagens.Add(semElevacao == 0
                    ? "Surface da rede: nenhuma via."
                    : $"Surface da rede: {(id.IsNull ? "nao criada" : "ficou como estava")}, porque nenhuma via tem elevacao. Faca o Profile dos eixos (C3DVIARIOCIVIL > Perfis) ou escolha a Surface do terreno na vista 3D.");
                return;
            }

            if (semElevacao > 0)
                r.Mensagens.Add($"Surface da rede: {semElevacao} via(s) sem Profile nem terreno ficaram de fora.");
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            AcadDb.ObjectId gravada = ViarioCivilSurface.Gravar(tr, db, id, rede, refazer, r);
            tr.Commit();
            (a.Surface, a.Procurada) = (gravada, true);
        }
        catch (System.Exception ex)
        {
            r.Parada = true;
            r.Mensagens.Add("Surface da rede: " + ex.Message);
            PluginLog.Erro("Viario", "Surface da rede", ex);
        }
    }

    /// <summary>A Surface dos eixos escolhidos (nulo = todos) que tem elevacao, ou nulo sem nenhum.</summary>
    public static SuperficieDaRede? Montar(ViarioRelevo relevo, HashSet<string>? escopo, out int semElevacao)
    {
        List<string> pedidos = relevo.Rede.Axes.Select(x => x.Key).Where(k => escopo is null || escopo.Contains(k)).Distinct().ToList();
        List<string> eixos = pedidos.Where(k => relevo.GreideDe(k).Fonte != FonteGreide.Nenhuma).ToList();
        semElevacao = pedidos.Count - eixos.Count;
        if (eixos.Count == 0 || ViarioMalha.Montar(relevo, eixos: eixos.Count == relevo.Rede.Axes.Count ? null : eixos) is not ViarioMalha malha)
            return null;
        SuperficieDaRede rede = SuperficieDaRede.De(malha);
        return rede.Triangulos.Count > 0 && rede.Contornos.Count > 0 ? rede : null;
    }

    /// <summary>Apaga a Surface da rede e a escolha de eixos dela. Falso = nao havia.</summary>
    public static bool Apagar(Document doc)
    {
        AcadDb.Database db = doc.Database;
        AcadDb.ObjectId id = SurfaceDe(db);
        if (id.IsNull)
            return false;
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true).Erase();
        ViarioStore.SaveSurfaceScope(tr, db, null);
        tr.Commit();
        De(db).Atrasada = false;
        return true;
    }
}
