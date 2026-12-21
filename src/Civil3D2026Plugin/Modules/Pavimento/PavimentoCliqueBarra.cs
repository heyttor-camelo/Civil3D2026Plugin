using System.Globalization;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Clique em qualquer ponto de uma barra do diagrama linear seleciona a barra. No Civil 2026 a Hatch SOLID so e pega pela
/// borda (teste em tela da 2.200.3: nem uma hachura nova do HATCH e pega pelo miolo) e o clique no miolo abria a janela
/// de selecao. Sem comando ativo, o clique sobre uma barra soma a barra a selecao (Shift tira) e nao segue para o AutoCAD.
/// Clique sobre um grip da barra segue normalmente.
/// </summary>
internal static class PavimentoCliqueBarra
{
    private const string Modulo = "PAVIMENTO";
    private const int WmLButtonDown = 0x0201, MkShift = 0x0004;

    private sealed record Barra(AcadDb.ObjectId Id, double X1, double Y1, double X2, double Y2);

    private static readonly HashSet<Document> Ouvindo = new();
    private static (Document Doc, Point3d Ponto)? _cursor;
    private static (AcadDb.Database Db, string Chave, List<Barra> Barras)? _cache;
    private static (Document Doc, AcadDb.ObjectId Id, bool Tirar)? _pedido;
    private static bool _ligado;

    [DllImport("user32.dll")]
    private static extern bool IsChild(IntPtr pai, IntPtr filho);

    public static void Initialize()
    {
        if (_ligado) return;
        _ligado = true;
        try
        {
            foreach (Document doc in AcApp.DocumentManager) Ouvir(doc);
            AcApp.DocumentManager.DocumentCreated += (_, e) => Ouvir(e.Document);
            AcApp.DocumentManager.DocumentToBeDestroyed += (_, e) =>
            {
                Ouvindo.Remove(e.Document);
                if (_cursor is { } c && ReferenceEquals(c.Doc, e.Document)) _cursor = null;
                _cache = null;
            };
            AcApp.PreTranslateMessage += AoReceber;
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Clique na barra do diagrama não ligado: " + ex.Message); }
    }

    public static void Terminate()
    {
        if (!_ligado) return;
        _ligado = false;
        try { AcApp.PreTranslateMessage -= AoReceber; } catch (System.Exception) { /* encerramento */ }
    }

    private static void Ouvir(Document? doc)
    {
        if (doc == null || !Ouvindo.Add(doc)) return;
        try { doc.Editor.PointMonitor += (_, e) => _cursor = (doc, e.Context.RawPoint); }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Clique na barra: " + ex.Message); }
    }

    private static void AoReceber(object sender, PreTranslateMessageEventArgs e)
    {
        try
        {
            if (e.Message.message != WmLButtonDown || _pedido != null) return;
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || _cursor is not { } c || !ReferenceEquals(c.Doc, doc) || !doc.Database.TileMode) return;
            IntPtr janela = doc.Window.Handle, alvo = e.Message.hwnd;
            if (alvo != janela && !IsChild(janela, alvo)) return;
            string comandos = Convert.ToString(AcApp.GetSystemVariable("CMDNAMES"), CultureInfo.InvariantCulture) ?? "";
            if (comandos.Length > 0) return;
            // clique num grip: segue para o AutoCAD; na beirada da marca, fora da caixa do grip, nao faz nada (senao
            // selecionava a linha que passa por baixo do grip)
            int marca = PavimentoGripMarcas.Sobre(c.Ponto);
            if (marca == 1) return;
            if (marca == 2) { e.Handled = true; return; }
            PavSessao? s = PavSessao.Aberta(doc);
            PavDiagrama? d = s?.Dados.Diagrama;
            if (s == null || d == null || d.Entidades.Count == 0) return;
            Barra? barra = null;
            foreach (Barra b in Barras(doc.Database, d))
            {
                if (c.Ponto.X < b.X1 || c.Ponto.X > b.X2 || c.Ponto.Y < b.Y1 || c.Ponto.Y > b.Y2) continue;
                if (barra == null || b.Y2 - b.Y1 < barra.Y2 - barra.Y1) barra = b;   // a de Alargamento, mais baixa, fica por cima
            }
            if (barra == null || barra.Id.IsErased) return;
            bool tirar = (e.Message.wParam.ToInt64() & MkShift) != 0;
            _pedido = (doc, barra.Id, tirar);
            e.Handled = true;
            AcApp.Idle += Selecionar;
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Clique na barra: " + ex.Message); }
    }

    private static void Selecionar(object? sender, EventArgs e)
    {
        AcApp.Idle -= Selecionar;
        var pedido = _pedido;
        _pedido = null;
        try
        {
            if (pedido is not { } p || !ReferenceEquals(p.Doc, AcApp.DocumentManager.MdiActiveDocument) || p.Id.IsErased) return;
            Editor ed = p.Doc.Editor;
            var ids = new List<AcadDb.ObjectId>();
            PromptSelectionResult r = ed.SelectImplied();
            if (r.Status == PromptStatus.OK && r.Value != null) ids.AddRange(r.Value.GetObjectIds());
            bool tinha = ids.Remove(p.Id);
            if (!p.Tirar) ids.Add(p.Id);
            else if (!tinha) return;
            if (ids.Count == 0) ed.SetImpliedSelection(Array.Empty<AcadDb.ObjectId>());
            else ed.SetImpliedSelection(ids.ToArray());
            ed.UpdateScreen();
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Clique na barra: " + ex.Message); }
    }

    // barras do diagrama (Hatch com a marca do trecho) e o retangulo de cada uma; relido quando o diagrama e redesenhado
    private static List<Barra> Barras(AcadDb.Database db, PavDiagrama d)
    {
        string chave = d.Assinatura + "|" + d.Entidades.Count.ToString(CultureInfo.InvariantCulture) + "|" + d.Ancora;
        if (_cache is { } c && ReferenceEquals(c.Db, db) && c.Chave == chave && c.Barras.All(b => !b.Id.IsErased)
            && PavimentoDiagramaDwg.Canto(db, d) is Point2d canto && Math.Abs(canto.X - _canto.X) < 1e-6 && Math.Abs(canto.Y - _canto.Y) < 1e-6)
            return c.Barras;
        var lista = new List<Barra>();
        using (AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
        {
            foreach (string texto in d.Entidades)
            {
                try
                {
                    if (!long.TryParse(texto, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long valor)) continue;
                    if (!db.TryGetObjectId(new AcadDb.Handle(valor), out AcadDb.ObjectId id) || id.IsErased) continue;
                    if (!id.ObjectClass.IsDerivedFrom(Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(AcadDb.Hatch)))) continue;
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Hatch h || PavimentoDiagramaDwg.TrechoDaBarra(h) <= 0) continue;
                    AcadDb.Extents3d ex = h.GeometricExtents;
                    lista.Add(new Barra(id, ex.MinPoint.X, ex.MinPoint.Y, ex.MaxPoint.X, ex.MaxPoint.Y));
                }
                catch (System.Exception) { /* entidade sem extensao */ }
            }
            tr.Commit();
        }
        _canto = PavimentoDiagramaDwg.Canto(db, d) ?? default;
        _cache = (db, chave, lista);
        return lista;
    }

    private static Point2d _canto;
}
