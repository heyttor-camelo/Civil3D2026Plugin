using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
// No .NET 10 o WinForms voltou a ter System.Windows.Forms.MenuItem (using global): fixa o do AutoCAD.
using MenuItem = Autodesk.AutoCAD.Windows.MenuItem;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Edicao dos trechos pelo proprio desenho, sem ir ao painel: grips nas barras do diagrama linear (seta em cada ponta =
/// estaca inicial e final; quadrado no meio = mover o trecho) e menu do botao direito nas barras e nas hachuras da planta.
/// Toda mudanca roda dentro do comando interno do modulo (um U desfaz) e passa pelo mesmo caminho do painel.
/// </summary>
internal static class PavimentoEdicao
{
    private const string Modulo = "PAVIMENTO";

    /// <summary>Roda a acao dentro do comando interno do modulo, no desenho ativo.</summary>
    public static void Executar(Action<Document, PavSessao> acao)
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return;
        PavimentoCommands.AcaoDoPainel = acao;
        doc.SendStringToExecute(C3DCommands.Pavimento.Executar + " ", true, false, false);
    }

    /// <summary>Estacas entre as quais o trecho pode ficar: as da faixa (com a area unida) ou as da area dele.</summary>
    public static (double De, double Ate)? Limites(ModeloPavimento m, PavTrecho t)
    {
        if (!t.DeArea)
        {
            var tiras = m.Faixas.Where(x => x.Numero == t.Faixa).ToList();
            if (tiras.Count == 0) return null;
            return m.ExtensaoDaFaixa(t.Faixa) ?? (tiras.Min(x => x.De), tiras.Max(x => x.Ate));
        }
        AreaAParte? a = m.AreaEm(m.Eixo.Ponto(t.AreaEstaca, t.AreaAfast));
        return a == null ? null : (a.De, a.Ate);
    }

    /// <summary>Muda os trechos e redesenha as hachuras deles e as dos que dependem deles (ja dentro de comando).</summary>
    public static void Alterar(Document doc, PavSessao s, IReadOnlyCollection<int> ids, Action<PavTrecho> mudar)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
        var alvo = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
        if (alvo.Count == 0) return;
        List<PavTrecho> dep = s.Dependentes(alvo);
        foreach (PavTrecho t in alvo) mudar(t);
        foreach (PavTrecho t in s.Dependentes(alvo)) if (!dep.Contains(t)) dep.Add(t);
        PavimentoCommands.Redesenhar(doc, s, alvo.Concat(dep));
        foreach (PavTrecho t in alvo) PavimentoCommands.AvisarSobrepostos(doc.Editor, t, PavimentoCommands.Sobrepostos(s, t));
    }

    /// <summary>Arraste de um grip da barra: muda a estaca inicial (0), a final (1) ou as duas (2) do trecho.</summary>
    public static void Arrastar(Document doc, PavSessao s, int trecho, int grip, double dx)
    {
        Editor ed = doc.Editor;
        if (!PavimentoCommands.Garantir(s, ed)) return;
        PavDiagrama? d = s.Dados.Diagrama;
        PavTrecho? t = s.Dados.Trechos.FirstOrDefault(x => x.Id == trecho);
        if (d == null || t == null || d.EscalaH <= 0) return;
        if (Limites(s.Modelo!, t) is not var (de, ate)) { ed.WriteMessage($"\n  Trecho {t.Id}: {t.AlvoTexto} não existe na geometria lida."); return; }
        double ds = dx / d.EscalaH, ini = t.Inicio, fim = t.Fim;
        const double minimo = 0.10;
        switch (grip)
        {
            case 0: ini = Math.Clamp(ini + ds, de, Math.Max(de, fim - minimo)); break;
            case 1: fim = Math.Clamp(fim + ds, Math.Min(ate, ini + minimo), ate); break;
            default:
                ds = Math.Clamp(ds, de - ini, ate - fim);
                ini += ds; fim += ds;
                break;
        }
        ini = Math.Round(ini, 2); fim = Math.Round(fim, 2);
        if (Math.Abs(ini - t.Inicio) < 0.005 && Math.Abs(fim - t.Fim) < 0.005) return;
        Alterar(doc, s, new[] { t.Id }, x => { x.Inicio = ini; x.Fim = fim; });
        ed.WriteMessage($"\n  Trecho {t.Id}: {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}, {Estaca.N(t.Fim - t.Inicio, "0.00")} m, {Estaca.N(t.Area, "#,##0.00")} m². U desfaz.");
        PluginLog.Info(Modulo, $"Trecho {t.Id} alterado pelo grip do diagrama: {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}");
    }

    /// <summary>Janela do trecho (solucao, limite e estacas), a mesma do painel.</summary>
    public static void Editar(Document doc, PavSessao s, int trecho)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
        PavTrecho? t = s.Dados.Trechos.FirstOrDefault(x => x.Id == trecho);
        if (t == null) return;
        if (Limites(s.Modelo!, t) is not var (de, ate)) { doc.Editor.WriteMessage($"\n  Trecho {t.Id}: {t.AlvoTexto} não existe na geometria lida."); return; }
        var (janela, resultado) = PavimentoDialogos.CriarTrecho(t, s.Dados.Solucoes.Select(x => x.Nome).ToList(), de, ate);
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } e) return;
            Alterar(doc, s, new[] { t.Id }, x => { x.Solucao = e.Solucao; x.Modo = e.Modo; x.Inicio = e.Inicio; x.Fim = e.Fim; });
        }
    }

    /// <summary>Zoom na planta, na janela das hachuras dos trechos.</summary>
    public static void ZoomNaPlanta(Document doc, PavSessao s, IReadOnlyCollection<int> ids)
    {
        double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            foreach (AcadDb.ObjectId id in PavimentoHatch.Ids(doc.Database, s.Dados.Trechos.Where(t => ids.Contains(t.Id))))
            {
                try
                {
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e) continue;
                    AcadDb.Extents3d ex = e.GeometricExtents;
                    x1 = Math.Min(x1, ex.MinPoint.X); y1 = Math.Min(y1, ex.MinPoint.Y);
                    x2 = Math.Max(x2, ex.MaxPoint.X); y2 = Math.Max(y2, ex.MaxPoint.Y);
                }
                catch (System.Exception) { /* entidade sem extensao */ }
            }
        if (x2 < x1) { doc.Editor.WriteMessage("\n  Trecho sem hachura na planta."); return; }
        double folga = Math.Max(4, 0.12 * Math.Max(x2 - x1, y2 - y1));
        x1 -= folga; x2 += folga; y1 -= folga; y2 += folga;
        using AcadDb.ViewTableRecord v = doc.Editor.GetCurrentView();
        v.CenterPoint = new Point2d(0.5 * (x1 + x2) - v.Target.X, 0.5 * (y1 + y2) - v.Target.Y);
        double razao = v.Width / Math.Max(1e-9, v.Height);
        double h = Math.Max(y2 - y1, (x2 - x1) / Math.Max(1e-9, razao));
        v.Height = h; v.Width = h * razao;
        doc.Editor.SetCurrentView(v);
    }

    /// <summary>Trechos das entidades (hachuras da planta e barras do diagrama), sem repetir.</summary>
    public static List<int> TrechosDe(AcadDb.Database db, IEnumerable<AcadDb.ObjectId> objetos, int maximo = 400)
    {
        var ids = new List<int>();
        int vistos = 0;
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        foreach (AcadDb.ObjectId id in objetos)
        {
            if (++vistos > maximo) break;
            if (id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is not AcadDb.Entity e) continue;
            int t = Math.Max(PavimentoHatch.TrechoDe(e), PavimentoDiagramaDwg.TrechoDaBarra(e));
            if (t > 0 && !ids.Contains(t)) ids.Add(t);
        }
        return ids;
    }
}

/// <summary>
/// Grips das barras do diagrama linear, no lugar dos grips de Hatch: seta na ponta inicial e na final (esticam a barra =
/// mudam a estaca) e quadrado no meio (move o trecho pela via). Cores do AutoCAD (GRIPCOLOR, GRIPHOVER, GRIPHOT).
/// Durante o arraste so a copia de arraste e esticada; a mudanca de verdade e feita depois, dentro do comando do modulo.
/// Tudo protegido: excecao aqui derrubaria o Civil 3D.
/// </summary>
internal sealed class PavimentoDiagramaGrips : AcadDb.GripOverrule
{
    private static PavimentoDiagramaGrips? _instancia;
    private static (Document Doc, int Trecho, int Grip, double Dx)? _pendente;
    private static readonly HashSet<Document> Ouvindo = new();

    public static void Initialize()
    {
        if (_instancia != null) return;
        try
        {
            _instancia = new PavimentoDiagramaGrips();
            _instancia.SetXDataFilter(PavimentoDiagramaDwg.RegApp);
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia, false);
            Overruling = true;
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("PAVIMENTO", "Grips do diagrama linear não registrados: " + ex.Message);
            _instancia = null;
        }
    }

    public static void Terminate()
    {
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        _instancia = null;
    }

    public override void GetGripPoints(AcadDb.Entity entity, AcadDb.GripDataCollection grips, double curViewUnitSize, int gripSize, Vector3d curViewDir, AcadDb.GetGripPointsFlags bitFlags)
    {
        try
        {
            if (!entity.ObjectId.IsNull && PavimentoDiagramaDwg.TrechoDaBarra(entity) > 0)
            {
                AcadDb.Extents3d ex = entity.GeometricExtents;
                double y = 0.5 * (ex.MinPoint.Y + ex.MaxPoint.Y);
                // tamanho do grip em unidades do desenho: o AutoCAD ja da o tamanho de um pixel na vista atual
                double u = curViewUnitSize > 0 ? curViewUnitSize * Math.Max(3, gripSize) : 0;
                grips.Add(new GripDaBarra(0, new Point3d(ex.MinPoint.X, y, 0), u));
                grips.Add(new GripDaBarra(1, new Point3d(ex.MaxPoint.X, y, 0), u));
                grips.Add(new GripDaBarra(2, new Point3d(0.5 * (ex.MinPoint.X + ex.MaxPoint.X), y, 0), u));
                return;
            }
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Grips da barra: " + ex.Message); }
        base.GetGripPoints(entity, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);
    }

    public override void MoveGripPointsAt(AcadDb.Entity entity, AcadDb.GripDataCollection grips, Vector3d offset, AcadDb.MoveGripPointsFlags bitFlags)
    {
        GripDaBarra? nosso = null;
        var outros = new AcadDb.GripDataCollection();
        foreach (AcadDb.GripData g in grips)
        {
            if (g is GripDaBarra b) nosso ??= b; else outros.Add(g);
        }
        if (nosso == null)
        {
            base.MoveGripPointsAt(entity, grips, offset, bitFlags);
            return;
        }
        try
        {
            if (entity.ObjectId.IsNull)
            {
                Esticar(entity, nosso.Tipo, offset.X);   // copia de arraste: so a previa
                return;
            }
            int trecho = PavimentoDiagramaDwg.TrechoDaBarra(entity);
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            if (trecho <= 0 || doc == null || doc.Database != entity.Database) return;
            // a barra de verdade nao e mexida aqui: o trecho muda depois do arraste, num comando so (um U desfaz tudo)
            _pendente = (doc, trecho, nosso.Tipo, offset.X);
            if (Ouvindo.Add(doc))
            {
                doc.CommandEnded += AoTerminar;
                doc.CommandCancelled += (_, _) => _pendente = null;
                doc.CommandFailed += (_, _) => _pendente = null;
            }
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Arraste do grip da barra: " + ex.Message); }
    }

    private static void AoTerminar(object? sender, CommandEventArgs e)
    {
        try
        {
            if (_pendente is not { } p || !ReferenceEquals(sender, p.Doc)) return;
            _pendente = null;
            if (e.GlobalCommandName.Equals(C3DCommands.Pavimento.Executar, StringComparison.OrdinalIgnoreCase)) return;
            PavimentoEdicao.Executar((doc, s) => PavimentoEdicao.Arrastar(doc, s, p.Trecho, p.Grip, p.Dx));
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Grip da barra: " + ex.Message); }
    }

    // previa: refaz o contorno da copia com a ponta (ou a barra toda) deslocada em x
    private static void Esticar(AcadDb.Entity entity, int tipo, double dx)
    {
        if (entity is not AcadDb.Hatch h || h.NumberOfLoops < 1) return;
        AcadDb.Extents3d ex = h.GeometricExtents;
        double x1 = ex.MinPoint.X, x2 = ex.MaxPoint.X, y1 = ex.MinPoint.Y, y2 = ex.MaxPoint.Y;
        if (tipo == 0) x1 = Math.Min(x1 + dx, x2 - 0.05);
        else if (tipo == 1) x2 = Math.Max(x2 + dx, x1 + 0.05);
        else { x1 += dx; x2 += dx; }
        var loop = new Point2dCollection { new Point2d(x1, y2), new Point2d(x2, y2), new Point2d(x2, y1), new Point2d(x1, y1), new Point2d(x1, y2) };
        while (h.NumberOfLoops > 0) h.RemoveLoopAt(0);
        h.AppendLoop(AcadDb.HatchLoopTypes.External | AcadDb.HatchLoopTypes.Polyline, loop, new DoubleCollection { 0, 0, 0, 0, 0 });
        h.EvaluateHatch(true);
    }

    /// <summary>Grip da barra: 0 = estaca inicial, 1 = estaca final (setas), 2 = mover (quadrado).</summary>
    private sealed class GripDaBarra : AcadDb.GripData
    {
        private static bool _medido;

        public int Tipo { get; }
        private readonly double _unidade;

        public GripDaBarra(int tipo, Point3d ponto, double unidade)
        {
            Tipo = tipo;
            GripPoint = ponto;
            _unidade = unidade;
        }

        private static short Cor(string variavel, short padrao)
        {
            try { return Convert.ToInt16(AcApp.GetSystemVariable(variavel), CultureInfo.InvariantCulture); }
            catch (System.Exception) { return padrao; }
        }

        public override bool ViewportDraw(ViewportDraw worldDraw, AcadDb.ObjectId entityId, DrawType type, Point3d? imageGripPoint, int gripSizeInPixels)
        {
            try
            {
                Point3d p = imageGripPoint ?? GripPoint;
                // pelo GetNumPixelsInUnitSquare o grip saia invisivel no Civil 2026 (teste em tela da 2.200.0): vale o
                // tamanho do pixel que o AutoCAD passou no GetGripPoints; o calculo pela vista fica so de reserva
                double pixels = worldDraw.Viewport.GetNumPixelsInUnitSquare(p).X;
                double pelaVista = pixels > 1e-9 && !double.IsNaN(pixels) ? Math.Max(3, gripSizeInPixels) / pixels : 0;
                double u = _unidade > 0 ? _unidade : pelaVista > 0 ? pelaVista : 0.5;
                if (!_medido)
                {
                    _medido = true;
                    PluginLog.Diag("PAVIMENTO", $"Grip da barra: pixels/unidade {pixels:0.####}, grip {gripSizeInPixels} px, tamanho {u:0.###} (GetGripPoints {_unidade:0.###}, vista {pelaVista:0.###})");
                }
                worldDraw.SubEntityTraits.Color = type switch
                {
                    DrawType.HotGrip => Cor("GRIPHOT", 12),
                    DrawType.HoverGrip => Cor("GRIPHOVER", 11),
                    _ => Cor("GRIPCOLOR", 150),
                };
                worldDraw.SubEntityTraits.FillType = FillType.FillAlways;
                var pts = new Point3dCollection();
                if (Tipo == 2)
                {
                    pts.Add(p + new Vector3d(-u, -u, 0)); pts.Add(p + new Vector3d(u, -u, 0));
                    pts.Add(p + new Vector3d(u, u, 0)); pts.Add(p + new Vector3d(-u, u, 0));
                }
                else
                {
                    // seta para fora da barra, como a das faces de um solido
                    double s = Tipo == 0 ? -1 : 1;
                    pts.Add(p + new Vector3d(s * 1.6 * u, 0, 0));
                    pts.Add(p + new Vector3d(-s * 0.6 * u, 1.2 * u, 0));
                    pts.Add(p + new Vector3d(-s * 0.6 * u, -1.2 * u, 0));
                }
                worldDraw.Geometry.Polygon(pts);
            }
            catch (System.Exception) { /* desenho do grip nunca derruba o Civil */ }
            return true;
        }
    }
}

/// <summary>
/// Menu "Pavimento" no botao direito quando ha hachura de trecho (planta) ou barra do diagrama linear selecionada. Entra
/// no menu das Hatch so enquanto a selecao tem algo do modulo, para nao aparecer nas outras hachuras do desenho.
/// </summary>
internal static class PavimentoMenuContexto
{
    private static ContextMenuExtension? _menu;
    private static bool _ligado, _registrado;
    private static readonly HashSet<Document> Ouvindo = new();

    public static void Initialize()
    {
        if (_ligado) return;
        _ligado = true;
        try
        {
            foreach (Document doc in AcApp.DocumentManager) Ouvir(doc);
            AcApp.DocumentManager.DocumentCreated += (_, e) => Ouvir(e.Document);
            AcApp.DocumentManager.DocumentToBeDestroyed += (_, e) => Ouvindo.Remove(e.Document);
            AcApp.DocumentManager.DocumentActivated += (_, _) => Tirar();
        }
        catch (System.Exception ex) { PluginLog.Aviso("PAVIMENTO", "Menu de contexto não registrado: " + ex.Message); }
    }

    public static void Terminate() => Tirar();

    private static void Ouvir(Document? doc)
    {
        if (doc == null || !Ouvindo.Add(doc)) return;
        try { doc.ImpliedSelectionChanged += AoMudarSelecao; }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Menu de contexto: " + ex.Message); }
    }

    private static void Tirar()
    {
        if (!_registrado || _menu == null) return;
        try { AcApp.RemoveObjectContextMenuExtension(RXObject.GetClass(typeof(AcadDb.Hatch)), _menu); }
        catch (System.Exception) { /* ja removido */ }
        _registrado = false;
    }

    private static void AoMudarSelecao(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not Document doc || !ReferenceEquals(doc, AcApp.DocumentManager.MdiActiveDocument)) return;
            Tirar();
            PavSessao? s = PavSessao.Aberta(doc);
            if (s == null || s.Dados.Trechos.Count == 0) return;
            PromptSelectionResult r = doc.Editor.SelectImplied();
            if (r.Status != PromptStatus.OK || r.Value == null || r.Value.Count == 0) return;
            List<int> ids = PavimentoEdicao.TrechosDe(doc.Database, r.Value.GetObjectIds());
            if (ids.Count == 0) return;
            _menu = Montar(s, ids);
            AcApp.AddObjectContextMenuExtension(RXObject.GetClass(typeof(AcadDb.Hatch)), _menu);
            _registrado = true;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Menu de contexto: " + ex.Message); }
    }

    private static ContextMenuExtension Montar(PavSessao s, List<int> ids)
    {
        var menu = new ContextMenuExtension { Title = "Pavimento" };
        var trechos = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
        string alvo = ids.Count == 1 ? "trecho " + ids[0].ToString(CultureInfo.InvariantCulture) : ids.Count.ToString(CultureInfo.InvariantCulture) + " trechos";

        void Item(Menu onde, string texto, Action<Document, PavSessao> acao, bool marcado = false, bool ativo = true)
        {
            var item = new MenuItem(texto) { Checked = marcado, Enabled = ativo };
            item.Click += (_, _) =>
            {
                try { PavimentoEdicao.Executar(acao); }
                catch (System.Exception ex) { PluginLog.Erro("PAVIMENTO", "Menu de contexto", ex); }
            };
            onde.MenuItems.Add(item);
        }
        void Comando(string texto, string comando)
        {
            var item = new MenuItem(texto);
            // sem cancelar antes: a selecao clicada continua valendo como pickfirst do comando
            item.Click += (_, _) => AcApp.DocumentManager.MdiActiveDocument?.SendStringToExecute(comando + " ", true, false, false);
            menu.MenuItems.Add(item);
        }

        int unico = ids[0];
        Item(menu, "Editar trecho...", (doc, x) => PavimentoEdicao.Editar(doc, x, unico), ativo: ids.Count == 1);

        var solucao = new MenuItem("Solução");
        foreach (PavSolucao sol in s.Dados.Solucoes)
        {
            string nome = sol.Nome;
            bool todos = trechos.Count > 0 && trechos.All(t => t.Solucao.Equals(nome, StringComparison.CurrentCultureIgnoreCase));
            Item(solucao, nome, (doc, x) =>
            {
                PavimentoEdicao.Alterar(doc, x, ids, t => t.Solucao = nome);
                doc.Editor.WriteMessage($"\n  Solução {nome} no {alvo}. U desfaz.");
            }, marcado: todos);
        }
        menu.MenuItems.Add(solucao);

        var limite = new MenuItem("Limite");
        foreach ((string texto, string modo) in new[] { ("Faixa inteira", PavTrecho.Inteira), ("Alargamento", PavTrecho.Fatia) })
            Item(limite, texto, (doc, x) =>
            {
                PavimentoEdicao.Alterar(doc, x, ids, t => t.Modo = modo);
                doc.Editor.WriteMessage($"\n  Limite {texto} no {alvo}. U desfaz.");
            }, marcado: trechos.Count > 0 && trechos.All(t => t.Modo == modo));
        menu.MenuItems.Add(limite);

        menu.MenuItems.Add(new MenuItem(""));
        Comando("Marcar no painel", C3DCommands.Pavimento.Selecionar);
        Item(menu, "Zoom na planta", (doc, x) => PavimentoEdicao.ZoomNaPlanta(doc, x, ids));
        menu.MenuItems.Add(new MenuItem(""));
        Comando("Apagar trecho...", C3DCommands.Pavimento.Apagar);
        return menu;
    }
}
