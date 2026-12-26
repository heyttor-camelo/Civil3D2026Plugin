using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// O que acontece com o que uma transacao ja gravou quando, antes do Commit dela, outra funcao le os mesmos objetos.
/// So AutoCAD, nada do plugin. NAO faz parte do plugin (ver README desta pasta).
/// ZZTRANSACOES num desenho qualquer: uma linha por caso, "ficou" ou "SUMIU" para cada jeito de ler.
/// </summary>
public sealed class TesteTransacoes
{
    private static readonly string[] Jeitos = { "OpenClose sem Commit", "OpenClose com Commit", "TopTransaction", "StartTransaction sem Commit" };
    private static int _n;

    private sealed record Caso(string Nome, Action<AcadDb.Transaction, AcadDb.Database, string> Preparar, Action<AcadDb.Transaction, AcadDb.Database, string> Gravar,
        Action<AcadDb.Transaction, AcadDb.Database, string> Ler, Func<AcadDb.Transaction, AcadDb.Database, string, bool> Ficou);

    [CommandMethod("ZZTRANSACOES")]
    public void Rodar()
    {
        Autodesk.AutoCAD.ApplicationServices.Document doc = Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;
        List<string> linhas = new();
        using AcadDb.Database lado = new(true, true);
        foreach ((string onde, AcadDb.Database db) in new[] { ("desenho aberto", doc.Database), ("banco a parte", lado) })
        {
            linhas.Add($"--- {onde}");
            foreach (Caso c in Casos())
                linhas.Add($"{c.Nome}: " + string.Join(" | ", Jeitos.Select((j, i) => $"{j} = {Um(c, db, i)}")));
        }

        string arquivo = Environment.GetEnvironmentVariable("ZZOUT") is { Length: > 0 } saida ? saida : Path.Combine(Path.GetTempPath(), "viario-3d.txt");
        File.AppendAllLines(arquivo, new[] { $"=== TRANSACOES | {DateTime.Now:HH:mm:ss} ===" }.Concat(linhas).Append(""));
        doc.Editor.WriteMessage("\n" + string.Join("\n", linhas) + "\n");
    }

    private static string Um(Caso c, AcadDb.Database db, int jeito)
    {
        string nome = "ZZT" + ++_n;
        try
        {
            Em(db, tr => c.Preparar(tr, db, nome));
            Em(db, tr =>
            {
                c.Gravar(tr, db, nome);
                switch (jeito)
                {
                    case 0:
                    case 1:
                        using (AcadDb.Transaction oct = db.TransactionManager.StartOpenCloseTransaction())
                        {
                            c.Ler(oct, db, nome);
                            if (jeito == 1)
                                oct.Commit();
                        }

                        break;
                    case 2:
                        c.Ler(db.TransactionManager.TopTransaction, db, nome);
                        break;
                    default:
                        using (AcadDb.Transaction dentro = db.TransactionManager.StartTransaction())
                            c.Ler(dentro, db, nome);
                        break;
                }
            });

            bool ficou = false;
            Em(db, tr => ficou = c.Ficou(tr, db, nome));
            return ficou ? "ficou" : "SUMIU";
        }
        catch (System.Exception ex)
        {
            return "excecao " + ex.GetType().Name + " " + ex.Message;
        }
    }

    private static void Em(AcadDb.Database db, Action<AcadDb.Transaction> acao)
    {
        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        acao(tr);
        tr.Commit();
    }

    private static AcadDb.DBDictionary Nod(AcadDb.Transaction tr, AcadDb.Database db, AcadDb.OpenMode modo) => (AcadDb.DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, modo);

    private static AcadDb.DBDictionary? Dicionario(AcadDb.Transaction tr, AcadDb.Database db, string nome, AcadDb.OpenMode modo)
    {
        AcadDb.DBDictionary nod = Nod(tr, db, AcadDb.OpenMode.ForRead);
        return nod.Contains(nome) ? (AcadDb.DBDictionary)tr.GetObject(nod.GetAt(nome), modo) : null;
    }

    private static AcadDb.DBDictionary Criar(AcadDb.Transaction tr, AcadDb.Database db, string nome)
    {
        AcadDb.DBDictionary d = new();
        Nod(tr, db, AcadDb.OpenMode.ForWrite).SetAt(nome, d);
        tr.AddNewlyCreatedDBObject(d, true);
        return d;
    }

    private static void Registro(AcadDb.Transaction tr, AcadDb.DBDictionary d, string chave, int valor)
    {
        AcadDb.Xrecord x = new() { Data = Valor(valor) };
        d.SetAt(chave, x);
        tr.AddNewlyCreatedDBObject(x, true);
    }

    private static AcadDb.ResultBuffer Valor(int v) => new(new AcadDb.TypedValue((int)AcadDb.DxfCode.Int32, v));

    private static int Le(AcadDb.Transaction tr, AcadDb.DBDictionary? d, string chave) =>
        d is not null && d.Contains(chave) && tr.GetObject(d.GetAt(chave), AcadDb.OpenMode.ForRead) is AcadDb.Xrecord x ? (int)x.Data.AsArray()[0].Value : -1;

    private static AcadDb.Polyline Linha(AcadDb.Transaction tr, AcadDb.Database db, string nome, AcadDb.OpenMode modo) =>
        (AcadDb.Polyline)tr.GetObject(db.GetObjectId(false, new AcadDb.Handle(Le(tr, Dicionario(tr, db, nome, AcadDb.OpenMode.ForRead), "LINHA")), 0), modo);

    private static IEnumerable<Caso> Casos()
    {
        static void Nada(AcadDb.Transaction tr, AcadDb.Database db, string n)
        {
        }

        static void Um(AcadDb.Transaction tr, AcadDb.Database db, string n) => Registro(tr, Criar(tr, db, n), "A", 1);

        static void LerTudo(AcadDb.Transaction tr, AcadDb.Database db, string n)
        {
            if (Dicionario(tr, db, n, AcadDb.OpenMode.ForRead) is not AcadDb.DBDictionary d)
                return;
            foreach (AcadDb.DBDictionaryEntry e in d)
                _ = tr.GetObject(e.Value, AcadDb.OpenMode.ForRead);
        }

        yield return new Caso("Dicionario novo com registro novo, le o dicionario", Nada, Um, LerTudo,
            (tr, db, n) => Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "A") == 1);
        yield return new Caso("Registro novo em dicionario que ja existia, le outro registro", Um,
            (tr, db, n) => Registro(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForWrite)!, "B", 2),
            (tr, db, n) => _ = Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "A"),
            (tr, db, n) => Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "B") == 2);
        yield return new Caso("Registro regravado, le ele mesmo", Um,
            (tr, db, n) => ((AcadDb.Xrecord)tr.GetObject(Dicionario(tr, db, n, AcadDb.OpenMode.ForRead)!.GetAt("A"), AcadDb.OpenMode.ForWrite)).Data = Valor(7), LerTudo,
            (tr, db, n) => Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "A") == 7);
        yield return new Caso("Registro apagado, le o dicionario", Um,
            (tr, db, n) => tr.GetObject(Dicionario(tr, db, n, AcadDb.OpenMode.ForRead)!.GetAt("A"), AcadDb.OpenMode.ForWrite).Erase(), LerTudo,
            (tr, db, n) => Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "A") < 0);
        yield return new Caso("Layer nova, le a tabela", Nada,
            (tr, db, n) =>
            {
                AcadDb.LayerTableRecord l = new() { Name = n };
                ((AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForWrite)).Add(l);
                tr.AddNewlyCreatedDBObject(l, true);
            },
            (tr, db, n) => _ = ((AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead)).Has(n),
            (tr, db, n) => ((AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead)).Has(n));
        yield return new Caso("Polyline movida, le ela", (tr, db, n) =>
            {
                AcadDb.Polyline pl = new();
                pl.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(10, 0), 0, 0, 0);
                ((AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite)).AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                Registro(tr, Criar(tr, db, n), "LINHA", (int)pl.Handle.Value);
            },
            (tr, db, n) => Linha(tr, db, n, AcadDb.OpenMode.ForWrite).SetPointAt(1, new Point2d(25, 0)),
            (tr, db, n) => _ = Linha(tr, db, n, AcadDb.OpenMode.ForRead).Length,
            (tr, db, n) => Math.Abs(Linha(tr, db, n, AcadDb.OpenMode.ForRead).Length - 25) < 1e-9);
        yield return new Caso("Polyline nova no Model, le o bloco", Nada, (tr, db, n) =>
            {
                AcadDb.Line l = new(new Point3d(0, 0, 0), new Point3d(5, 5, 0));
                ((AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite)).AppendEntity(l);
                tr.AddNewlyCreatedDBObject(l, true);
                Registro(tr, Criar(tr, db, n), "LINHA", (int)l.Handle.Value);
            },
            (tr, db, n) =>
            {
                foreach (AcadDb.ObjectId id in (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForRead))
                    _ = tr.GetObject(id, AcadDb.OpenMode.ForRead);
            },
            (tr, db, n) =>
            {
                int h = Le(tr, Dicionario(tr, db, n, AcadDb.OpenMode.ForRead), "LINHA");
                return ((AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForRead)).Cast<AcadDb.ObjectId>().Any(id => id.Handle.Value == h);
            });
    }
}
