using System.Globalization;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Clique em qualquer ponto de uma barra do diagrama linear seleciona a barra. No Civil 2026 a Hatch SOLID so e pega pela
/// borda (teste em tela da 2.200.3: nem uma hachura nova do HATCH e pega pelo miolo) e o clique no miolo abria a janela
/// de selecao. Sem comando ativo, o clique sobre uma barra soma a barra a selecao (Shift tira) e nao segue para o AutoCAD.
/// Clique sobre a marca de um grip do Pavimento (barra, moldura do diagrama ou hachura em planta) e sempre do grip, por
/// cima de qualquer objeto (pedido de 21/12/2026: o clique as vezes pegava a linha, o xref ou o Corridor de baixo): o
/// clique nao segue para o AutoCAD e o arraste e feito pelo plugin, num comando so (um U desfaz). Clique e clique, como
/// nos grips do AutoCAD, ou apertar, arrastar e soltar. Shift ou Ctrl: segue para o AutoCAD.
/// </summary>
internal static class PavimentoCliqueBarra
{
    private const string Modulo = "PAVIMENTO";
    private const int WmLButtonDown = 0x0201, WmLButtonUp = 0x0202, MkShift = 0x0004, MkControl = 0x0008;

    private sealed record Barra(AcadDb.ObjectId Id, double X1, double Y1, double X2, double Y2);

    private static readonly HashSet<Document> Ouvindo = new();
    private static (Document Doc, Point3d Ponto)? _cursor;
    private static (AcadDb.Database Db, string Chave, List<Barra> Barras)? _cache;
    private static (Document Doc, AcadDb.ObjectId Id, bool Tirar)? _pedido;
    private static bool _ligado;

    [DllImport("user32.dll")]
    private static extern bool IsChild(IntPtr pai, IntPtr filho);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr janela, int mensagem, IntPtr wParam, IntPtr lParam);

    private sealed record Alvo(int Fonte, int Trecho, int Tipo, Point3d P, AcadDb.ObjectId Id);

    private static (Document Doc, Alvo Grip)? _grip;
    // arraste do grip em curso: onde o botao desceu (pixels da janela), para soltar o botao terminar o arraste
    private static (IntPtr Janela, int X, int Y)? _desde;
    private static bool _soltouLonge;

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
            if (e.Message.message == WmLButtonUp) { AoSoltar(e); return; }
            // segundo clique do clique-e-clique, ja no arraste: o soltar dele nao termina nada
            if (e.Message.message == WmLButtonDown && _desde != null && _grip == null) _desde = null;
            if (e.Message.message != WmLButtonDown || _pedido != null || _grip != null) return;
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null || _cursor is not { } c || !ReferenceEquals(c.Doc, doc) || !PavimentoGripMarcas.NoModel(doc)) return;
            IntPtr janela = doc.Window.Handle, alvo = e.Message.hwnd;
            if (alvo != janela && !IsChild(janela, alvo)) return;
            string comandos = Convert.ToString(AcApp.GetSystemVariable("CMDNAMES"), CultureInfo.InvariantCulture) ?? "";
            if (comandos.Length > 0) return;
            // clique num grip: segue para o AutoCAD; na beirada da marca, fora da caixa do grip, nao faz nada (senao
            // selecionava a linha que passa por baixo do grip)
            long botoes = e.Message.wParam.ToInt64();
            if ((botoes & (MkShift | MkControl)) == 0 && PavimentoGripMarcas.MarcaEm(c.Ponto) is { } g)
            {
                // clique na marca: e do grip, seja o que for que esteja embaixo
                long lp = e.Message.lParam.ToInt64();
                _desde = (alvo, (short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                _soltouLonge = false;
                _grip = (doc, new Alvo(g.Fonte, g.Trecho, g.Tipo, g.P, g.Id));
                e.Handled = true;
                AcApp.Idle += ComecarArraste;
                return;
            }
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

    // botao solto longe de onde desceu, com o arraste do grip em curso: apertar, arrastar e soltar termina o arraste
    // (manda um clique no ponto em que soltou)
    private static void AoSoltar(PreTranslateMessageEventArgs e)
    {
        if (_desde is not { } d || e.Message.hwnd != d.Janela) return;
        long lp = e.Message.lParam.ToInt64();
        int x = (short)(lp & 0xFFFF), y = (short)((lp >> 16) & 0xFFFF);
        if (Math.Abs(x - d.X) + Math.Abs(y - d.Y) < 8) return;
        _desde = null;
        if (_grip != null) { _soltouLonge = true; return; }   // soltou antes de o arraste comecar: clica quando comecar
        PostMessage(d.Janela, WmLButtonDown, new IntPtr(0x0001), e.Message.lParam);
    }

    private static void ComecarArraste(object? sender, EventArgs e)
    {
        AcApp.Idle -= ComecarArraste;
        var pedido = _grip;
        _grip = null;
        if (pedido is not { } p || !ReferenceEquals(p.Doc, AcApp.DocumentManager.MdiActiveDocument)) { _desde = null; return; }
        PavimentoEdicao.Executar((doc, s) => Arrastar(doc, s, p.Grip));
    }

    private static void Arrastar(Document doc, PavSessao s, Alvo g)
    {
        Editor ed = doc.Editor;
        Autodesk.AutoCAD.GraphicsInterface.TransientManager tm = Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager;
        var vps = new Autodesk.AutoCAD.Geometry.IntegerCollection();
        AcadDb.Polyline? barra = null;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        try
        {
            if (!PavimentoCommands.Garantir(s, ed) || s.Modelo is not { } m) { _desde = null; return; }
            Point3d origem = g.P;
            if (g.Fonte == 0 && !g.Id.IsErased)
            {
                // previa da barra do diagrama: o retangulo novo, por cima
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(g.Id, AcadDb.OpenMode.ForRead) is AcadDb.Entity h)
                    {
                        AcadDb.Extents3d ex = h.GeometricExtents;
                        x1 = ex.MinPoint.X; x2 = ex.MaxPoint.X; y1 = ex.MinPoint.Y; y2 = ex.MaxPoint.Y;
                    }
                    tr.Commit();
                }
                if (x2 > x1)
                {
                    barra = new AcadDb.Polyline(4) { Closed = true, Color = Autodesk.AutoCAD.Colors.Color.FromRgb(255, 159, 85) };
                    for (int k = 0; k < 4; k++) barra.AddVertexAt(k, new Point2d(x1, y1), 0, 0, 0);
                    Retangulo(barra, g.Tipo, 0, x1, x2, y1, y2);
                    tm.AddTransient(barra, Autodesk.AutoCAD.GraphicsInterface.TransientDrawingMode.DirectTopmost, 130, vps);
                }
            }
            double Estaca(Point3d q) => m.Eixo.Projetar(new Pt(q.X, q.Y)).Estaca;
            double e0 = g.Fonte == 1 ? Estaca(origem) : 0;
            void Previa(Point3d q)
            {
                if (g.Fonte == 0)
                {
                    double travado = PavimentoDiagramaGrips.AoVivoNaBarra(doc, g.Trecho, g.Tipo, q.X - origem.X);
                    if (barra != null) { Retangulo(barra, g.Tipo, travado, x1, x2, y1, y2); tm.UpdateTransient(barra, vps); }
                }
                else if (g.Fonte == 1) PavimentoDiagramaGrips.AoVivoEmPlanta(doc, g.Trecho, g.Tipo, Estaca(q) - e0);
            }
            PointMonitorEventHandler monitor = (_, a) =>
            {
                try { Previa(a.Context.ComputedPoint); }
                catch (System.Exception ex) { PluginLog.Diag(Modulo, "Previa do grip: " + ex.Message); }
            };
            Matrix3d ucs = ed.CurrentUserCoordinateSystem;
            var op = new PromptPointOptions("\nNovo ponto do grip:") { UseBasePoint = true, BasePoint = origem.TransformBy(ucs.Inverse()), AllowNone = true };
            PromptPointResult r;
            ed.PointMonitor += monitor;
            try
            {
                if (_soltouLonge && _desde == null)
                {
                    // ja soltou o botao longe: termina no ponto do cursor
                    _soltouLonge = false;
                    if (_cursor is { } c) { Previa(c.Ponto); Aplicar(doc, s, g, c.Ponto, origem, e0, Estaca); }
                    return;
                }
                if (g.Fonte is 0 or 1)
                {
                    // grips da barra e da planta: campo Extensao (ponta) ou Deslocamento (mover) e estaca na linha de comando
                    ed.PointMonitor -= monitor;
                    if (PedirEstacaDoGrip(doc, s, m, g, origem, barra, x1, x2, y1, y2, vps) is double ds)
                    {
                        PavimentoDiagramaGrips.LimparPrevia();
                        PavimentoEdicao.ArrastarEstaca(doc, s, g.Trecho, g.Tipo, ds);
                    }
                    return;
                }
                r = ed.GetPoint(op);
            }
            finally { ed.PointMonitor -= monitor; _desde = null; _soltouLonge = false; }
            if (r.Status != PromptStatus.OK) return;
            Aplicar(doc, s, g, r.Value.TransformBy(ucs), origem, e0, Estaca);
        }
        finally
        {
            PavimentoDiagramaGrips.LimparPrevia();
            if (barra != null)
            {
                try { tm.EraseTransient(barra, vps); } catch (System.Exception) { /* so visual */ }
                barra.Dispose();
            }
        }
    }

    /// <summary>
    /// Arraste de grip da barra (fonte 0) ou da planta (fonte 1) pelo pedido de estaca com Dynamic Input: na ponta o campo e
    /// a extensao do trecho (a outra ponta fica), no grip de mover e o deslocamento. Devolve o deslocamento em estaca.
    /// </summary>
    private static double? PedirEstacaDoGrip(Document doc, PavSessao s, ModeloPavimento m, Alvo g, Point3d origem,
        AcadDb.Polyline? barra, double x1, double x2, double y1, double y2, Autodesk.AutoCAD.Geometry.IntegerCollection vps)
    {
        if (s.Dados.Trechos.FirstOrDefault(x => x.Id == g.Trecho) is not PavTrecho t) return null;
        bool inicio = g.Tipo is 0 or 3, fim = g.Tipo is 1 or 4;
        PavDiagrama? d = s.Dados.Diagrama;
        double esc = d != null && d.EscalaH > 0 ? d.EscalaH : 1;
        // estaca do grip: a da ponta; no de mover, a do ponto pego
        double eg = inicio ? t.Inicio : fim ? t.Fim
            : g.Fonte == 0 ? (PavimentoEdicao.Lugar(doc, s, origem)?.Estaca ?? t.Inicio) : m.Eixo.Projetar(new Pt(origem.X, origem.Y)).Estaca;
        Func<Point3d, LugarEstaca?> ler = g.Fonte == 0
            ? q => new LugarEstaca(eg + (q.X - origem.X) / esc, x => new Point3d(origem.X + (x - eg) * esc, q.Y, q.Z))
            : q => PavimentoCommands.LugarNaPlanta(m, q);
        var tm = Autodesk.AutoCAD.GraphicsInterface.TransientManager.CurrentTransientManager;
        void Previa(double v)
        {
            if (g.Fonte == 0)
            {
                double travado = PavimentoDiagramaGrips.AoVivoNaBarra(doc, g.Trecho, g.Tipo, (v - eg) * esc);
                if (barra != null) { Retangulo(barra, g.Tipo, travado, x1, x2, y1, y2); tm.UpdateTransient(barra, vps); }
            }
            else PavimentoDiagramaGrips.AoVivoEmPlanta(doc, g.Trecho, g.Tipo, v - eg);
        }
        double? v = new EntradaEstaca
        {
            Mensagem = inicio ? "\nEstaca inicial (clique, extensão no campo ou estaca)"
                : fim ? "\nEstaca final (clique, extensão no campo ou estaca)"
                : "\nMover o trecho (clique, deslocamento no campo ou estaca nova do ponto)",
            De = m.Eixo.Inicio, Ate = m.Eixo.Fim, Inicial = eg,
            Base = inicio ? t.Fim : fim ? t.Inicio : eg,
            Sinal = inicio ? -1 : 1,
            Campo = inicio || fim ? "Extensão" : "Deslocamento",
            Ler = ler, Previa = Previa, PontoBase = origem,
            NomeEstaca = inicio ? "Estaca inicial" : fim ? "Estaca final" : "Estaca",
            PontaInicio = t.Faixa > 0 ? m.ExtensaoDaFaixa(t.Faixa)?.Item1 : null,
            PontaFim = t.Faixa > 0 ? m.ExtensaoDaFaixa(t.Faixa)?.Item2 : null,
        }.Pedir(doc.Editor);
        return v is double e ? e - eg : null;
    }

    private static void Aplicar(Document doc, PavSessao s, Alvo g, Point3d q, Point3d origem, double e0, Func<Point3d, double> estaca)
    {
        PavimentoDiagramaGrips.LimparPrevia();
        if (g.Fonte == 2) PavimentoEdicao.Redimensionar(doc, s, g.Tipo, q.X - origem.X, q.Y - origem.Y);
        else if (g.Fonte == 1) PavimentoEdicao.ArrastarEstaca(doc, s, g.Trecho, g.Tipo, estaca(q) - e0);
        else PavimentoEdicao.Arrastar(doc, s, g.Trecho, g.Tipo, q.X - origem.X);
    }

    // previa da barra: a ponta (ou a barra toda) deslocada em x
    private static void Retangulo(AcadDb.Polyline pl, int tipo, double dx, double x1, double x2, double y1, double y2)
    {
        if (tipo is 0 or 3) x1 = Math.Min(x1 + dx, x2 - 0.05);
        else if (tipo is 1 or 4) x2 = Math.Max(x2 + dx, x1 + 0.05);
        else { x1 += dx; x2 += dx; }
        pl.SetPointAt(0, new Point2d(x1, y1)); pl.SetPointAt(1, new Point2d(x2, y1));
        pl.SetPointAt(2, new Point2d(x2, y2)); pl.SetPointAt(3, new Point2d(x1, y2));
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
