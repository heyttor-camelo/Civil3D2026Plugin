using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Utilitarios.Referencias;

/// <summary>Um objeto referenciado por data shortcut (alinhamento, superficie, rede, corredor...).</summary>
internal sealed class DataRefItem
{
    public AcadDb.ObjectId Id;
    public string Classe = "";
    public string Tipo = "";
    public string Nome = "";
    /// <summary>Caminho completo do desenho de origem gravado na referencia.</summary>
    public string Origem = "";
    public bool OrigemExiste;
    public bool Valida;
    public bool Desatualizada;
    public uint HandleHigh, HandleLow;
    /// <summary>Sub-objetos que vem junto (perfis de um alinhamento referenciado).</summary>
    public List<AcadDb.ObjectId> Filhos = new();
    public List<string> NomesFilhos = new();
    /// <summary>Objetos do desenho que usam esta referencia (corredor, sample lines, profile view...).</summary>
    public List<string> Dependentes = new();
    public string? DuplicataDe;

    public bool Quebrada => !Valida || !OrigemExiste;
    public string Arquivo => string.IsNullOrEmpty(Origem) ? "" : Path.GetFileName(Origem);
    public string NomeBase => DataRefCore.NomeBase(Nome);

    public string Situacao =>
        Quebrada ? "Origem nao encontrada"
        : Desatualizada ? "Desatualizada"
        : "OK";
}

/// <summary>Um desenho de origem e as referencias que apontam para ele.</summary>
internal sealed class DataRefSource
{
    public string Caminho = "";
    public bool Existe;
    public List<DataRefItem> Itens = new();
    /// <summary>Desenho sugerido para trocar a origem (mesmo nome com a revisao do desenho atual).</summary>
    public string? Sugestao;

    public string Arquivo => Path.GetFileName(Caminho);
    public string Pasta => Path.GetDirectoryName(Caminho) ?? "";
}

/// <summary>Grupo de referencias duplicadas (mesmo objeto da origem, ex. "RUA 01" e "RUA 01 (1)").</summary>
internal sealed class DataRefDupGroup
{
    public List<DataRefItem> Itens = new();
    public DataRefItem? Manter;
    public List<DataRefItem> Remover = new();
    /// <summary>Por que o grupo nao pode ser resolvido sozinho (null = pode).</summary>
    public string? Bloqueio;
}

/// <summary>
/// Leitura e reparo das referencias de data shortcut do desenho:
/// - lista os objetos referenciados, com o desenho de origem e a situacao;
/// - troca a origem (RepairBrokenDRef do Civil), com sugestao da revisao nova;
/// - acha duplicatas ("RUA 01" e "RUA 01 (1)" apontando para o mesmo objeto da origem) e remove
///   a copia que nao tem nada ligado a ela.
/// </summary>
internal static class DataRefCore
{
    public const string Modulo = "C3DREFERENCIAS";

    private static readonly Regex SufixoCopia = new(@"\s*\(\d+\)\s*$", RegexOptions.Compiled);
    private static readonly Regex Revisao = new(@"(?<=^|[_\-\s.])R\d{1,3}(?=$|[_\-\s.])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string NomeBase(string nome) => SufixoCopia.Replace(nome ?? "", "").Trim();

    // ------------------------------------------------------------------ leitura

    /// <summary>Le todas as referencias do desenho (objetos Civil com IsReferenceObject).</summary>
    public static List<DataRefItem> Ler(AcadDb.Database db)
    {
        var itens = new List<DataRefItem>();
        var subPorPai = new List<(AcadDb.ObjectId Pai, AcadDb.ObjectId Filho, string Nome)>();

        using (PluginLog.Medir(Modulo, "leitura das referencias"))
        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (AcadDb.ObjectId id in IdsCivil(db))
            {
                CivilDb.Entity? ent;
                try
                {
                    ent = tr.GetObject(id, AcadDb.OpenMode.ForRead, false) as CivilDb.Entity;
                }
                catch
                {
                    continue;
                }

                if (ent is null)
                    continue;

                bool isRef, isSub;
                try
                {
                    isRef = ent.IsReferenceObject;
                    isSub = ent.IsReferenceSubObject;
                }
                catch
                {
                    continue;
                }

                if (isSub)
                {
                    if (ent is CivilDb.Profile p)
                        subPorPai.Add((p.AlignmentId, id, Seguro(() => p.Name) ?? ""));
                    continue;
                }

                if (!isRef)
                    continue;

                var item = new DataRefItem
                {
                    Id = id,
                    Classe = id.ObjectClass.Name,
                    Nome = Seguro(() => ent.Name) ?? "",
                    Valida = Seguro(() => ent.IsReferenceValid),
                    OrigemExiste = Seguro(() => ent.IsReferencedSourceExisting),
                    Desatualizada = Seguro(() => ent.IsReferenceStale)
                };
                item.Tipo = TipoDe(ent);

                try
                {
                    Autodesk.Civil.DataShortcuts.DataShortcutKey key = ent.GetReferenceInfo();
                    item.Origem = key.SourceDrawing ?? "";
                    item.HandleHigh = key.HandleHigh;
                    item.HandleLow = key.HandleLow;
                    if (!string.IsNullOrEmpty(item.Origem))
                        item.OrigemExiste = item.OrigemExiste && Existe(item.Origem);
                }
                catch (Exception ex)
                {
                    PluginLog.Diag(Modulo, $"GetReferenceInfo falhou em {item.Tipo} \"{item.Nome}\": {ex.Message}");
                    item.Valida = false;
                }

                PluginLog.Diag(Modulo, $"{item.Tipo} \"{item.Nome}\" <- {item.Origem} (valida={item.Valida}, origem existe={item.OrigemExiste}, " +
                                       $"desatualizada={item.Desatualizada}, handle origem={item.HandleHigh:X}{item.HandleLow:X8}, classe={item.Classe})");
                itens.Add(item);
            }

            tr.Commit();
        }

        var porId = itens.ToDictionary(i => i.Id);
        foreach ((AcadDb.ObjectId pai, AcadDb.ObjectId filho, string nome) in subPorPai)
        {
            if (porId.TryGetValue(pai, out DataRefItem? it))
            {
                it.Filhos.Add(filho);
                it.NomesFilhos.Add(nome);
            }
        }

        MarcarDuplicatas(itens);
        return itens.OrderBy(i => i.Tipo).ThenBy(i => i.Nome, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<DataRefSource> Origens(IEnumerable<DataRefItem> itens, string? desenhoAtual)
    {
        var lista = itens
            .GroupBy(i => i.Origem, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DataRefSource
            {
                Caminho = g.Key,
                Existe = !string.IsNullOrEmpty(g.Key) && Existe(g.Key),
                Itens = g.ToList()
            })
            .OrderBy(s => s.Arquivo, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (DataRefSource s in lista)
            s.Sugestao = Sugerir(s, desenhoAtual);
        return lista;
    }

    /// <summary>
    /// Sugere o desenho de origem da revisao do desenho atual: a origem RTA_..._IMP_R00.dwg com o
    /// desenho atual RTA_..._SEC_R02.dwg sugere RTA_..._IMP_R02.dwg (na pasta do desenho atual, na
    /// pasta da origem ou na pasta irma com o nome da revisao). Se a origem sumiu e nao tem revisao no
    /// nome, procura o mesmo arquivo na pasta do desenho atual.
    /// </summary>
    public static string? Sugerir(DataRefSource s, string? desenhoAtual)
    {
        if (string.IsNullOrWhiteSpace(s.Caminho) || string.IsNullOrWhiteSpace(desenhoAtual))
            return null;

        string arquivo = Path.GetFileName(s.Caminho);
        string? pastaAtual = Path.GetDirectoryName(desenhoAtual);
        string? pastaOrigem = Path.GetDirectoryName(s.Caminho);
        string? revAtual = UltimaRevisao(Path.GetFileNameWithoutExtension(desenhoAtual));
        string? revOrigem = UltimaRevisao(Path.GetFileNameWithoutExtension(arquivo));

        var candidatos = new List<string>();
        if (revAtual != null && revOrigem != null && !revAtual.Equals(revOrigem, StringComparison.OrdinalIgnoreCase))
        {
            string novoNome = TrocarUltimaRevisao(Path.GetFileNameWithoutExtension(arquivo), revAtual) + Path.GetExtension(arquivo);
            if (pastaAtual != null)
                candidatos.Add(Path.Combine(pastaAtual, novoNome));
            if (pastaOrigem != null)
            {
                candidatos.Add(Path.Combine(pastaOrigem, novoNome));
                // ...\R00\arquivo_R00.dwg -> ...\R02\arquivo_R02.dwg
                string pastaNome = Path.GetFileName(pastaOrigem);
                string? avo = Path.GetDirectoryName(pastaOrigem);
                if (avo != null && Revisao.IsMatch(pastaNome))
                    candidatos.Add(Path.Combine(avo, TrocarUltimaRevisao(pastaNome, revAtual), novoNome));
            }
        }

        if (!s.Existe && pastaAtual != null)
            candidatos.Add(Path.Combine(pastaAtual, arquivo));

        foreach (string c in candidatos)
        {
            if (!c.Equals(s.Caminho, StringComparison.OrdinalIgnoreCase) && Existe(c))
                return c;
        }

        return null;
    }

    private static string? UltimaRevisao(string nome)
    {
        MatchCollection m = Revisao.Matches(nome);
        return m.Count == 0 ? null : m[m.Count - 1].Value.ToUpperInvariant();
    }

    private static string TrocarUltimaRevisao(string nome, string rev)
    {
        MatchCollection m = Revisao.Matches(nome);
        if (m.Count == 0)
            return nome;
        Match ult = m[m.Count - 1];
        return nome.Substring(0, ult.Index) + rev + nome.Substring(ult.Index + ult.Length);
    }

    // ------------------------------------------------------------------ duplicatas

    /// <summary>
    /// Duplicata = mesmo tipo e mesmo nome base ("RUA 01" e "RUA 01 (1)", o "(n)" que o Civil poe
    /// quando o nome ja existe), vindo do mesmo desenho de origem ou de outra revisao dele
    /// (..._IMP_R00 e ..._IMP_R02). O handle nao entra: a origem pode ter sido refeita.
    /// </summary>
    private static void MarcarDuplicatas(List<DataRefItem> itens)
    {
        foreach (DataRefItem i in itens)
            i.DuplicataDe = null;

        foreach (List<DataRefItem> g in GruposDuplicados(itens))
        {
            DataRefItem principal = g.FirstOrDefault(i => i.Nome == i.NomeBase) ?? g[0];
            foreach (DataRefItem i in g)
            {
                if (!ReferenceEquals(i, principal))
                    i.DuplicataDe = principal.Nome;
            }
        }
    }

    public static List<List<DataRefItem>> GruposDuplicados(IEnumerable<DataRefItem> itens) =>
        itens
            .GroupBy(i => (i.Classe, i.NomeBase.ToUpperInvariant(), ArquivoSemRevisao(i.Origem)))
            .Where(g => g.Count() > 1 && g.Any(i => i.Nome != i.NomeBase))
            .Select(g => g.ToList())
            .ToList();

    private static string ArquivoSemRevisao(string caminho)
    {
        string nome = Path.GetFileNameWithoutExtension(caminho ?? "");
        return Revisao.Replace(nome, "R").ToUpperInvariant();
    }

    /// <summary>
    /// Decide o que fica e o que sai em cada grupo de duplicatas. Fica a que tem objetos ligados
    /// (corredor, sample lines, profile view...); se nenhuma tem, fica a de nome sem "(n)" e com
    /// origem encontrada. Se mais de uma tem objetos ligados, o grupo e deixado como esta.
    /// </summary>
    public static List<DataRefDupGroup> PlanejarRemocao(AcadDb.Database db, List<DataRefItem> itens)
    {
        List<List<DataRefItem>> grupos = GruposDuplicados(itens);
        var planos = new List<DataRefDupGroup>();
        if (grupos.Count == 0)
            return planos;

        CalcularDependentes(db, grupos);

        foreach (List<DataRefItem> g in grupos)
        {
            var plano = new DataRefDupGroup { Itens = g };
            List<DataRefItem> comDep = g.Where(i => i.Dependentes.Count > 0).ToList();
            if (comDep.Count > 1)
            {
                plano.Bloqueio = "mais de uma tem objetos ligados: " +
                                 string.Join("; ", comDep.Select(i => $"\"{i.Nome}\" ({Resumo(i.Dependentes)})"));
            }
            else
            {
                plano.Manter = comDep.Count == 1
                    ? comDep[0]
                    : g.OrderBy(i => i.Quebrada ? 1 : 0)
                        .ThenBy(i => i.Nome == i.NomeBase ? 0 : 1)
                        .ThenBy(i => i.Nome, StringComparer.OrdinalIgnoreCase)
                        .First();
                plano.Remover = g.Where(i => !ReferenceEquals(i, plano.Manter)).ToList();
            }

            planos.Add(plano);
        }

        return planos;
    }

    public static string Resumo(List<string> deps) =>
        string.Join(", ", deps.GroupBy(d => d).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key));

    /// <summary>
    /// Procura no desenho os objetos Civil que apontam para cada referencia (ou para os perfis
    /// dela), lendo os ponteiros de cada objeto (DwgOut com um filer que so guarda os ObjectIds).
    /// Rotulos e os perfis da propria referencia nao contam. O que todas as copias do grupo tem
    /// igual (objetos internos que o Civil cria com a referencia) tambem nao: conta so o que uma
    /// copia tem a mais que as outras (corredor, sample lines, profile view...).
    /// </summary>
    private static void CalcularDependentes(AcadDb.Database db, List<List<DataRefItem>> grupos)
    {
        var alvoDe = new Dictionary<AcadDb.ObjectId, DataRefItem>();
        var brutos = new Dictionary<DataRefItem, List<string>>();
        foreach (List<DataRefItem> g in grupos)
        {
            foreach (DataRefItem i in g)
            {
                i.Dependentes.Clear();
                brutos[i] = new List<string>();
                alvoDe[i.Id] = i;
                foreach (AcadDb.ObjectId f in i.Filhos)
                    alvoDe[f] = i;
            }
        }

        var proprios = new HashSet<AcadDb.ObjectId>(alvoDe.Keys);
        var filer = new PointerFiler(alvoDe.Keys);
        int lidos = 0, falhas = 0;

        using (PluginLog.Medir(Modulo, "busca de objetos ligados"))
        using (AcadDb.Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (AcadDb.ObjectId id in IdsCivil(db))
            {
                if (proprios.Contains(id))
                    continue;

                string classe = id.ObjectClass.Name;
                if (classe.IndexOf("Label", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                AcadDb.DBObject obj;
                try
                {
                    obj = tr.GetObject(id, AcadDb.OpenMode.ForRead, false);
                }
                catch
                {
                    continue;
                }

                filer.Limpar();
                try
                {
                    obj.DwgOut(filer);
                    lidos++;
                }
                catch
                {
                    falhas++;
                    continue;
                }

                // Dono tambem conta: Sample Line Group, por exemplo, fica dentro do alinhamento.
                if (proprios.Contains(obj.OwnerId))
                    filer.Achados.Add(obj.OwnerId);

                if (filer.Achados.Count == 0)
                    continue;

                string desc = NomeClasse(classe);
                foreach (DataRefItem it in filer.Achados.Select(a => alvoDe[a]).Distinct())
                    brutos[it].Add(desc);
            }

            tr.Commit();
        }

        // Tira de cada copia o que todas as copias do grupo tem (mesma classe, mesma quantidade).
        foreach (List<DataRefItem> g in grupos)
        {
            var minimo = brutos[g[0]].GroupBy(c => c).ToDictionary(c => c.Key, c => c.Count());
            foreach (DataRefItem i in g.Skip(1))
            {
                var cont = brutos[i].GroupBy(c => c).ToDictionary(c => c.Key, c => c.Count());
                foreach (string k in minimo.Keys.ToList())
                    minimo[k] = cont.TryGetValue(k, out int n) ? Math.Min(minimo[k], n) : 0;
            }

            foreach (DataRefItem i in g)
            {
                foreach (IGrouping<string, string> c in brutos[i].GroupBy(c => c))
                {
                    int extra = c.Count() - (minimo.TryGetValue(c.Key, out int m) ? m : 0);
                    for (int k = 0; k < extra; k++)
                        i.Dependentes.Add(c.Key);
                }

                PluginLog.Info(Modulo, $"{i.Tipo} \"{i.Nome}\" ({i.Arquivo}): " +
                                       (i.Dependentes.Count == 0 ? "nada ligado so a ela" : "ligados " + Resumo(i.Dependentes)) +
                                       (brutos[i].Count > i.Dependentes.Count ? $" (iguais nas copias: {Resumo(brutos[i])})" : ""));
            }
        }

        PluginLog.Diag(Modulo, $"busca de objetos ligados: {lidos} objetos Civil lidos, {falhas} sem leitura");
    }

    /// <summary>Apaga as copias planejadas (perfis primeiro) e devolve o nome base a que ficou.</summary>
    public static (int Apagados, List<string> Erros) Remover(AcadDb.Database db, List<DataRefDupGroup> planos)
    {
        int apagados = 0;
        var erros = new List<string>();
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        foreach (DataRefDupGroup p in planos.Where(p => p.Bloqueio == null && p.Manter != null))
        {
            bool todos = true;
            foreach (DataRefItem r in p.Remover)
            {
                foreach (AcadDb.ObjectId f in r.Filhos)
                {
                    try
                    {
                        AcadDb.DBObject fo = tr.GetObject(f, AcadDb.OpenMode.ForWrite, false);
                        if (!fo.IsErased)
                            fo.Erase();
                    }
                    catch (Exception ex)
                    {
                        // O alinhamento leva os perfis junto ao ser apagado.
                        PluginLog.Diag(Modulo, $"perfil da duplicata \"{r.Nome}\" nao apagado direto: {ex.Message}");
                    }
                }

                try
                {
                    AcadDb.DBObject o = tr.GetObject(r.Id, AcadDb.OpenMode.ForWrite, false);
                    if (!o.IsErased)
                        o.Erase();
                    apagados++;
                    PluginLog.Info(Modulo, $"apagada a duplicata {r.Tipo} \"{r.Nome}\" ({r.Arquivo}); fica \"{p.Manter!.Nome}\"");
                }
                catch (Exception ex)
                {
                    todos = false;
                    erros.Add($"\"{r.Nome}\": {ex.Message}");
                    PluginLog.Erro(Modulo, $"nao apagou {r.Tipo} \"{r.Nome}\"", ex);
                }
            }

            // "RUA 01 (1)" que ficou volta a se chamar "RUA 01".
            DataRefItem m = p.Manter!;
            if (todos && m.Nome != m.NomeBase)
            {
                try
                {
                    var ent = (CivilDb.Entity)tr.GetObject(m.Id, AcadDb.OpenMode.ForWrite, false);
                    ent.Name = m.NomeBase;
                    PluginLog.Info(Modulo, $"\"{m.Nome}\" renomeada para \"{m.NomeBase}\"");
                }
                catch (Exception ex)
                {
                    PluginLog.Aviso(Modulo, $"nao deu para renomear \"{m.Nome}\" para \"{m.NomeBase}\": {ex.Message}");
                }
            }
        }

        tr.Commit();
        return (apagados, erros);
    }

    // ------------------------------------------------------------------ troca de origem

    /// <summary>
    /// Aponta as referencias para outro desenho de origem (DataShortcuts.RepairBrokenDRef do Civil,
    /// chamado por reflexao: AeccDataShortcutMgd nao e referencia de compilacao).
    /// </summary>
    public static (int Ok, List<string> Falhas) TrocarOrigem(IEnumerable<DataRefItem> itens, string novoDesenho)
    {
        MethodInfo? repair = MetodoRepair();
        var falhas = new List<string>();
        int ok = 0;
        if (repair is null)
        {
            falhas.Add("o Civil 3D nao oferece DataShortcuts.RepairBrokenDRef nesta versao");
            PluginLog.Erro(Modulo, "DataShortcuts.RepairBrokenDRef nao encontrado (AeccDataShortcutMgd)");
            return (0, falhas);
        }

        foreach (DataRefItem i in itens)
        {
            try
            {
                object? r = repair.Invoke(null, new object[] { i.Id, novoDesenho, false });
                if (r is true)
                {
                    ok++;
                    PluginLog.Info(Modulo, $"{i.Tipo} \"{i.Nome}\": origem {i.Origem} -> {novoDesenho}");
                }
                else
                {
                    falhas.Add($"\"{i.Nome}\": o Civil recusou");
                    PluginLog.Aviso(Modulo, $"{i.Tipo} \"{i.Nome}\": RepairBrokenDRef devolveu false (origem {i.Origem}, quebrada={i.Quebrada}) -> {novoDesenho}");
                }
            }
            catch (Exception ex)
            {
                Exception e = ex is TargetInvocationException { InnerException: not null } t ? t.InnerException! : ex;
                falhas.Add($"\"{i.Nome}\": {e.Message}");
                PluginLog.Erro(Modulo, $"{i.Tipo} \"{i.Nome}\": troca de origem falhou", e);
            }
        }

        return (ok, falhas);
    }

    private static MethodInfo? MetodoRepair()
    {
        Type? t = Type.GetType("Autodesk.Civil.DataShortcuts.DataShortcuts, AeccDataShortcutMgd");
        if (t is null)
        {
            try
            {
                t = Assembly.Load("AeccDataShortcutMgd").GetType("Autodesk.Civil.DataShortcuts.DataShortcuts");
            }
            catch (Exception ex)
            {
                PluginLog.Diag(Modulo, "Assembly.Load(AeccDataShortcutMgd): " + ex.Message);
            }
        }

        return t?.GetMethod("RepairBrokenDRef", BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(AcadDb.ObjectId), typeof(string), typeof(bool) }, null);
    }

    // ------------------------------------------------------------------ apoio

    /// <summary>Todos os objetos Civil (classe Aecc*) vivos do desenho, pela tabela de handles.</summary>
    private static IEnumerable<AcadDb.ObjectId> IdsCivil(AcadDb.Database db)
    {
        long fim = db.Handseed.Value;
        for (long h = 1; h < fim; h++)
        {
            if (!db.TryGetObjectId(new AcadDb.Handle(h), out AcadDb.ObjectId id) || id.IsNull || id.IsErased)
                continue;
            string nome;
            try
            {
                nome = id.ObjectClass.Name;
            }
            catch
            {
                continue;
            }

            if (nome.StartsWith("Aecc", StringComparison.OrdinalIgnoreCase))
                yield return id;
        }
    }

    private static string TipoDe(CivilDb.Entity ent) => ent switch
    {
        CivilDb.Alignment => "Alinhamento",
        CivilDb.Surface => "Superficie",
        CivilDb.Profile => "Perfil",
        CivilDb.Corridor => "Corredor",
        CivilDb.Network => "Rede de tubos",
        CivilDb.SampleLineGroup => "Grupo de sample lines",
        CivilDb.ViewFrameGroup => "Grupo de view frames",
        _ => NomeClasse(ent.GetType().Name)
    };

    private static string NomeClasse(string classe)
    {
        string c = classe.StartsWith("AeccDb", StringComparison.OrdinalIgnoreCase) ? classe.Substring(6) : classe;
        return c switch
        {
            "Corridor" => "Corredor",
            "SampleLineGroup" => "Grupo de sample lines",
            "SampleLine" => "Sample line",
            "GraphProfile" or "ProfileView" => "Profile view",
            "SectionView" or "GraphSection" => "Section view",
            "Profile" => "Perfil",
            "Alignment" => "Alinhamento",
            _ => c
        };
    }

    private static bool Existe(string caminho)
    {
        try
        {
            return File.Exists(caminho);
        }
        catch
        {
            return false;
        }
    }

    private static T? Seguro<T>(Func<T> f)
    {
        try
        {
            return f();
        }
        catch
        {
            return default;
        }
    }

    /// <summary>Filer que nao grava nada: so guarda os ponteiros (ObjectId) que caem no conjunto pedido.</summary>
    private sealed class PointerFiler : AcadDb.DwgFiler
    {
        private readonly HashSet<AcadDb.ObjectId> _alvos;
        public readonly HashSet<AcadDb.ObjectId> Achados = new();

        public PointerFiler(IEnumerable<AcadDb.ObjectId> alvos) => _alvos = new HashSet<AcadDb.ObjectId>(alvos);

        public void Limpar() => Achados.Clear();

        private void Ver(AcadDb.ObjectId id)
        {
            if (!id.IsNull && _alvos.Contains(id))
                Achados.Add(id);
        }

        public override AcadDb.FilerType FilerType => AcadDb.FilerType.IdFiler;
        public override Autodesk.AutoCAD.Runtime.ErrorStatus FilerStatus { get; set; }
        public override long Position => 0;
        public override void ResetFilerStatus() => FilerStatus = Autodesk.AutoCAD.Runtime.ErrorStatus.OK;
        public override void Seek(long offset, int method) { }

        public override void WriteHardPointerId(AcadDb.ObjectId value) => Ver(value);
        public override void WriteSoftPointerId(AcadDb.ObjectId value) => Ver(value);
        // Ponteiros de posse (dono -> filho) nao sao uso; quem e possuido some com o dono.
        public override void WriteHardOwnershipId(AcadDb.ObjectId value) { }
        public override void WriteSoftOwnershipId(AcadDb.ObjectId value) { }

        public override void WriteAddress(IntPtr value) { }
        public override void WriteBinaryChunk(byte[] chunk) { }
        public override void WriteBoolean(bool value) { }
        public override void WriteByte(byte value) { }
        public override void WriteBytes(byte[] value) { }
        public override void WriteDouble(double value) { }
        public override void WriteHandle(AcadDb.Handle handle) { }
        public override void WriteInt16(short value) { }
        public override void WriteInt32(int value) { }
        public override void WriteInt64(long value) { }
        public override void WritePoint2d(Autodesk.AutoCAD.Geometry.Point2d value) { }
        public override void WritePoint3d(Autodesk.AutoCAD.Geometry.Point3d value) { }
        public override void WriteScale3d(Autodesk.AutoCAD.Geometry.Scale3d value) { }
        public override void WriteString(string value) { }
        public override void WriteUInt16(ushort value) { }
        public override void WriteUInt32(uint value) { }
        public override void WriteUInt64(ulong value) { }
        public override void WriteVector2d(Autodesk.AutoCAD.Geometry.Vector2d value) { }
        public override void WriteVector3d(Autodesk.AutoCAD.Geometry.Vector3d value) { }

        public override IntPtr ReadAddress() => IntPtr.Zero;
        public override byte[] ReadBinaryChunk() => Array.Empty<byte>();
        public override bool ReadBoolean() => false;
        public override byte ReadByte() => 0;
        public override void ReadBytes(byte[] value) { }
        public override double ReadDouble() => 0;
        public override AcadDb.Handle ReadHandle() => new(0);
        public override AcadDb.ObjectId ReadHardOwnershipId() => AcadDb.ObjectId.Null;
        public override AcadDb.ObjectId ReadHardPointerId() => AcadDb.ObjectId.Null;
        public override short ReadInt16() => 0;
        public override int ReadInt32() => 0;
        public override long ReadInt64() => 0;
        public override Autodesk.AutoCAD.Geometry.Point2d ReadPoint2d() => default;
        public override Autodesk.AutoCAD.Geometry.Point3d ReadPoint3d() => default;
        public override Autodesk.AutoCAD.Geometry.Scale3d ReadScale3d() => default;
        public override AcadDb.ObjectId ReadSoftOwnershipId() => AcadDb.ObjectId.Null;
        public override AcadDb.ObjectId ReadSoftPointerId() => AcadDb.ObjectId.Null;
        public override string ReadString() => "";
        public override ushort ReadUInt16() => 0;
        public override uint ReadUInt32() => 0;
        public override ulong ReadUInt64() => 0;
        public override Autodesk.AutoCAD.Geometry.Vector2d ReadVector2d() => default;
        public override Autodesk.AutoCAD.Geometry.Vector3d ReadVector3d() => default;
    }
}
