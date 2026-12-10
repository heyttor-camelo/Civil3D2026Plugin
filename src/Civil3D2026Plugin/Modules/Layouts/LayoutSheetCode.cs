using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Codigo da prancha no carimbo (C3DPRANCHACODIGO). O texto do carimbo que mostrava o nome do
/// arquivo passa a ser um campo ligado ao nome da aba (layout) em que ele esta, e as abas podem
/// ser renomeadas para o codigo de cada prancha: nome do arquivo com o sequencial antes da
/// revisao (VR742-PB-SL11-GEO-PLA-R00 -> VR742-PB-SL11-GEO-PLA-001-R00).
/// </summary>
internal static class LayoutSheetCode
{
    /// <summary>Marca (XData) do texto que mostra o codigo, para as proximas execucoes acharem.</summary>
    public const string App = "C3D_PRANCHA_COD";

    private static readonly Regex ComSequencial = new(@"^(?<p>.+)-(?<s>\d{2,4})-(?<r>R\d{1,3})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // Arquivo com todas as pranchas leva a faixa no nome: ...-PLA-001-006-R00 (pedido de 10/12/2026).
    private static readonly Regex ComFaixa = new(@"^(?<p>.+?)-\d{2,4}-\d{2,4}-(?<r>R\d{1,3})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ComRevisao = new(@"^(?<p>.+?)[-_ ](?<r>R\d{1,3})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal sealed record Prancha(string Nome, ObjectId LayoutId, int Sequencial, List<ObjectId> Textos);

    // ------------------------------------------------------------------
    // Codigo
    // ------------------------------------------------------------------

    /// <summary>Codigo da prancha: nome do arquivo (sem extensao) com o sequencial antes da revisao.</summary>
    public static string Codigo(string arquivo, int sequencial)
    {
        string seq = sequencial.ToString("000", CultureInfo.InvariantCulture);
        Match m = ComFaixa.Match(arquivo);
        if (!m.Success)
            m = ComSequencial.Match(arquivo);
        if (m.Success)
            return $"{m.Groups["p"].Value}-{seq}-{m.Groups["r"].Value}";
        m = ComRevisao.Match(arquivo);
        return m.Success ? $"{m.Groups["p"].Value}-{seq}-{m.Groups["r"].Value}" : $"{arquivo}-{seq}";
    }

    /// <summary>A aba ja esta com um codigo deste arquivo (qualquer sequencial).</summary>
    private static bool JaEhCodigo(string aba, string arquivo)
    {
        Match m = ComSequencial.Match(aba);
        return m.Success && Codigo(arquivo, int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture)).Equals(aba, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------
    // Comando
    // ------------------------------------------------------------------

    public static void Executar(Document doc)
    {
        Editor ed = doc.Editor;
        Database db = doc.Database;
        string arquivo = Path.GetFileNameWithoutExtension(doc.Name);

        List<Prancha> pranchas = Ler(db, null);
        if (pranchas.All(p => p.Textos.Count == 0))
        {
            // Nenhum texto com o campo do nome do arquivo: o usuario aponta qual e.
            var opt = new PromptEntityOptions("\nClique no texto do carimbo que mostra o codigo da prancha: ") { AllowObjectOnLockedLayer = true };
            opt.SetRejectMessage("\nSelecione um texto (TEXT ou MTEXT).");
            opt.AddAllowedClass(typeof(DBText), false);
            opt.AddAllowedClass(typeof(MText), false);
            PromptEntityResult res = ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK)
                return;
            pranchas = Ler(db, res.ObjectId);
        }

        int comTexto = pranchas.Count(p => p.Textos.Count > 0);
        if (comTexto == 0)
        {
            ed.WriteMessage("\nNenhuma prancha com esse texto. Clique no texto dentro de uma prancha (aba de layout).");
            return;
        }

        // Abas que nao estao com o codigo: oferece renomear (o campo mostra o nome da aba).
        var plano = pranchas
            .Where(p => !JaEhCodigo(p.Nome, arquivo))
            .Select(p => (Antigo: p.Nome, Novo: Codigo(arquivo, p.Sequencial)))
            .Where(x => !x.Antigo.Equals(x.Novo, StringComparison.Ordinal))
            .ToList();

        bool renomear = false;
        if (plano.Count > 0)
        {
            ed.WriteMessage($"\nO carimbo vai mostrar o nome da aba de cada prancha. {plano.Count} aba(s) ainda sem o codigo:");
            foreach ((string antigo, string novo) in plano.Take(8))
                ed.WriteMessage($"\n   {antigo}  ->  {novo}");
            if (plano.Count > 8)
                ed.WriteMessage($"\n   ... e mais {plano.Count - 8}");
            var pko = new PromptKeywordOptions("\nRenomear essas abas para o codigo (U desfaz)?") { AllowNone = true };
            pko.Keywords.Add("Sim");
            pko.Keywords.Add("Nao");
            pko.Keywords.Default = "Sim";
            PromptResult pr = ed.GetKeywords(pko);
            if (pr.Status is PromptStatus.Cancel or PromptStatus.Error)
                return;
            renomear = pr.Status != PromptStatus.OK || pr.StringResult == "Sim";
        }

        int renomeadas = 0;
        var falhas = new List<string>();
        using (doc.LockDocument())
        {
            if (renomear)
                renomeadas = Renomear(plano, falhas);
            (int campos, int fixos) = Aplicar(db, pranchas);

            var msg = new StringBuilder($"\nCodigo da prancha: {campos + fixos} texto(s) em {comTexto} prancha(s) ligados ao nome da aba");
            if (renomeadas > 0)
                msg.Append($"; {renomeadas} aba(s) renomeada(s)");
            msg.Append(". Para desfazer: U.");
            if (fixos > 0)
                msg.Append($"\n{fixos} texto(s) ficaram como texto comum (o campo nao foi aceito); rode o comando de novo se renomear a aba.");
            if (falhas.Count > 0)
                msg.Append("\nAbas nao renomeadas: " + string.Join("; ", falhas.Take(4)) + (falhas.Count > 4 ? " ..." : ""));
            if (comTexto < pranchas.Count)
                msg.Append($"\n{pranchas.Count - comTexto} prancha(s) sem o texto do codigo no carimbo.");
            ed.WriteMessage(msg.ToString());
            PluginLog.Info("Layouts", msg.ToString().Trim().Replace("\n", " | "));
        }

        LayoutOps.AtualizarAbas();
        ed.Regen();
    }

    // ------------------------------------------------------------------
    // Leitura
    // ------------------------------------------------------------------

    /// <summary>
    /// Pranchas na ordem das abas, com os textos do codigo de cada uma: os ja marcados e os que
    /// tem o campo do nome do arquivo. Com <paramref name="modelo"/>, os textos na mesma posicao
    /// e layer do texto clicado (o carimbo e igual em todas as pranchas).
    /// </summary>
    private static List<Prancha> Ler(Database db, ObjectId? modelo)
    {
        var lista = new List<(int Ordem, Prancha P)>();
        using Transaction tr = db.TransactionManager.StartTransaction();

        (Type Tipo, Point3d Pos, string Layer)? alvo = null;
        if (modelo is ObjectId mid && tr.GetObject(mid, OpenMode.ForRead) is Entity me && Posicao(me) is Point3d mp)
            alvo = (me.GetType(), mp, me.Layer);

        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry e in dic)
        {
            var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
            if (lay.ModelType)
                continue;
            var textos = new List<ObjectId>();
            var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent || ent is AttributeDefinition || ent is not (DBText or MText))
                    continue;
                bool entra = alvo is { } a
                    ? ent.GetType() == a.Tipo && ent.Layer.Equals(a.Layer, StringComparison.OrdinalIgnoreCase) && Posicao(ent) is Point3d p && p.DistanceTo(a.Pos) < 0.5
                    : Marcado(ent) || CampoDoArquivo(tr, ent);
                if (entra)
                    textos.Add(id);
            }
            lista.Add((lay.TabOrder, new Prancha(lay.LayoutName, e.Value, 0, textos)));
        }
        tr.Commit();

        // Sequencial: o numero da aba quando o nome e so numero (01, 02...); senao a posicao da aba.
        var ordenadas = lista.OrderBy(x => x.Ordem).Select(x => x.P).ToList();
        return ordenadas.Select((p, i) =>
        {
            Match m = ComSequencial.Match(p.Nome);
            int seq = int.TryParse(p.Nome.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? n
                : m.Success ? int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture)
                : i + 1;
            return p with { Sequencial = seq };
        }).ToList();
    }

    private static Point3d? Posicao(Entity ent) => ent switch
    {
        DBText t => t.Position,
        MText m => m.Location,
        _ => null
    };

    private static bool Marcado(Entity ent)
    {
        using ResultBuffer? rb = ent.GetXDataForApplication(App);
        return rb is not null;
    }

    /// <summary>O texto tem um campo com o nome do arquivo (Filename).</summary>
    private static bool CampoDoArquivo(Transaction tr, Entity ent)
    {
        try
        {
            if (!ent.HasFields)
                return false;
            ObjectId fid = ent.GetField();
            return !fid.IsNull && CodigoDoCampo(tr, fid, 0).Contains("filename", StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Exception)
        {
            return false;
        }
    }

    private static string CodigoDoCampo(Transaction tr, ObjectId fid, int nivel)
    {
        if (nivel > 4 || tr.GetObject(fid, OpenMode.ForRead) is not Field f)
            return "";
        var sb = new StringBuilder(f.GetFieldCode());
        foreach (ObjectId filho in f.GetChildrenIds())
            sb.Append(' ').Append(CodigoDoCampo(tr, filho, nivel + 1));
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Escrita
    // ------------------------------------------------------------------

    /// <summary>Renomeia em duas passadas (nome temporario), para trocas entre abas do lote funcionarem.</summary>
    internal static int Renomear(List<(string Antigo, string Novo)> plano, List<string> falhas)
    {
        LayoutManager lm = LayoutManager.Current;
        string marca = "~cod" + Guid.NewGuid().ToString("N")[..6] + "_";
        var temporarios = new List<(string Antigo, string Temp, string Novo)>();
        for (int i = 0; i < plano.Count; i++)
        {
            string temp = marca + i.ToString(CultureInfo.InvariantCulture);
            try
            {
                lm.RenameLayout(plano[i].Antigo, temp);
                temporarios.Add((plano[i].Antigo, temp, plano[i].Novo));
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                falhas.Add($"{plano[i].Antigo}: {ex.Message}");
            }
        }

        int ok = 0;
        foreach ((string antigo, string temp, string novo) in temporarios)
        {
            try
            {
                lm.RenameLayout(temp, novo);
                ok++;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                falhas.Add($"{antigo} -> {novo}: {ex.Message}");
                try
                {
                    lm.RenameLayout(temp, antigo);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception ex2)
                {
                    PluginLog.Aviso("Layouts", $"Codigo da prancha: {temp} nao voltou para {antigo}: {ex2.Message}");
                }
            }
        }
        return ok;
    }

    /// <summary>
    /// Liga cada texto ao nome da aba em que esta (campo do objeto Layout, que acompanha a aba
    /// mesmo quando outra esta aberta). Se o campo nao avaliar, grava o nome como texto comum.
    /// </summary>
    private static (int Campos, int Fixos) Aplicar(Database db, List<Prancha> pranchas)
    {
        int campos = 0, fixos = 0;
        using Transaction tr = db.TransactionManager.StartTransaction();
        GarantirApp(tr, db);
        foreach (Prancha p in pranchas)
        {
            if (p.Textos.Count == 0)
                continue;
            string nome = ((Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(p.LayoutId, OpenMode.ForRead)).LayoutName;
            string codigo = $"%<\\AcObjProp Object(%<\\_ObjId {p.LayoutId.OldIdPtr.ToInt64().ToString(CultureInfo.InvariantCulture)}>%).Name>%";
            foreach (ObjectId id in p.Textos)
            {
                // Mesmo em layer travada (o carimbo costuma ficar travado).
                var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                bool ok = false;
                try
                {
                    TirarCampo(tr, ent);
                    Escrever(ent, codigo);
                    if (ent.HasFields && tr.GetObject(ent.GetField(), OpenMode.ForWrite) is Field f)
                    {
                        f.Evaluate();
                        ok = Texto(ent).Equals(nome, StringComparison.Ordinal);
                    }
                }
                catch (System.Exception ex)
                {
                    PluginLog.Aviso("Layouts", $"Codigo da prancha: campo recusado na aba {nome}: {ex.Message}");
                }

                if (!ok)
                {
                    TirarCampo(tr, ent);
                    Escrever(ent, nome);
                    fixos++;
                }
                else
                {
                    campos++;
                }
                ent.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App));
            }
        }
        tr.Commit();
        return (campos, fixos);
    }

    private static void TirarCampo(Transaction tr, Entity ent)
    {
        if (!ent.HasFields)
            return;
        ObjectId velho = ent.RemoveField();
        if (!velho.IsNull && !velho.IsErased && tr.GetObject(velho, OpenMode.ForWrite) is Field f)
            f.Erase();
    }

    private static void Escrever(Entity ent, string valor)
    {
        switch (ent)
        {
            case MText m: m.Contents = valor; break;
            case DBText t: t.TextString = valor; break;
        }
    }

    private static string Texto(Entity ent) => ent switch
    {
        MText m => m.Text,
        DBText t => t.TextString,
        _ => ""
    };

    private static void GarantirApp(Transaction tr, Database db)
    {
        var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (rat.Has(App))
            return;
        rat.UpgradeOpen();
        var r = new RegAppTableRecord { Name = App };
        rat.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }
}
