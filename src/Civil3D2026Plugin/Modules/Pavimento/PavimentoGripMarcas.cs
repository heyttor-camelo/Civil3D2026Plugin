using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;

using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// O que se ve dos grips das barras do diagrama linear. O Civil 2026 nao desenha GripData proprio numa Hatch (teste em
/// tela da 2.200.0: o grip existe, pega o cursor e estica, mas nao aparece), entao as setas e o quadrado sao desenhados
/// por cima (transient, DirectTopmost) nas mesmas posicoes dos grips, enquanto a barra estiver selecionada. Cores e
/// tamanho do AutoCAD: GRIPCOLOR, GRIPHOVER com o cursor em cima, GRIPSIZE em pixels, refeitos a cada zoom.
/// </summary>
internal static class PavimentoGripMarcas
{
    private const string Modulo = "PAVIMENTO";
    private const int MaximoDeBarras = 60;

    private sealed class Marca
    {
        public Point3d P;
        public int Tipo;            // 0 = seta da ponta inicial, 1 = seta da ponta final, 2 = quadrado (mover)
        public AcadDb.Solid? Forma;
    }

    private static readonly IntegerCollection Vps = new();
    private static readonly HashSet<Document> Ouvindo = new();
    private static readonly List<Marca> Marcas = new();
    private static Document? _doc;
    private static double _unidade;
    private static int _sobre = -1;
    private static bool _ligado, _agendado;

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
                if (ReferenceEquals(_doc, e.Document)) Limpar();
            };
            AcApp.DocumentManager.DocumentActivated += (_, _) => Limpar();
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Marcas dos grips do diagrama não ligadas: " + ex.Message); }
    }

    public static void Terminate() => Limpar();

    private static void Ouvir(Document? doc)
    {
        if (doc == null || !Ouvindo.Add(doc)) return;
        try
        {
            doc.ImpliedSelectionChanged += AoMudarSelecao;
            doc.ViewChanged += AoMudarVista;
            doc.Editor.PointMonitor += AoMover;
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Marcas dos grips: " + ex.Message); }
    }

    // a selecao e lida depois, no Idle: ler dentro do proprio evento pode atrapalhar a selecao que esta sendo feita
    private static void AoMudarSelecao(object? sender, EventArgs e)
    {
        if (_agendado) return;
        _agendado = true;
        AcApp.Idle += UmaVez;
    }

    private static void UmaVez(object? sender, EventArgs e)
    {
        AcApp.Idle -= UmaVez;
        _agendado = false;
        try { Marcar(AcApp.DocumentManager.MdiActiveDocument); }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Marcas dos grips: " + ex.Message); }
    }

    private static void Marcar(Document? doc)
    {
        Limpar();
        if (doc == null) return;
        PromptSelectionResult r = doc.Editor.SelectImplied();
        if (r.Status != PromptStatus.OK || r.Value == null || r.Value.Count == 0) return;
        RXClass hatch = RXObject.GetClass(typeof(AcadDb.Hatch));
        int barras = 0;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
        {
            foreach (AcadDb.ObjectId id in r.Value.GetObjectIds())
            {
                if (barras >= MaximoDeBarras) break;
                if (id.IsErased || !id.ObjectClass.IsDerivedFrom(hatch)) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is not AcadDb.Hatch h) continue;
                if (PavimentoDiagramaDwg.TrechoDaBarra(h) <= 0) continue;
                barras++;
                // as mesmas posicoes de PavimentoDiagramaGrips.GetGripPoints
                AcadDb.Extents3d ex = h.GeometricExtents;
                double y = 0.5 * (ex.MinPoint.Y + ex.MaxPoint.Y);
                Marcas.Add(new Marca { Tipo = 0, P = new Point3d(ex.MinPoint.X, y, 0) });
                Marcas.Add(new Marca { Tipo = 1, P = new Point3d(ex.MaxPoint.X, y, 0) });
                Marcas.Add(new Marca { Tipo = 2, P = new Point3d(0.5 * (ex.MinPoint.X + ex.MaxPoint.X), y, 0) });
            }
            tr.Commit();
        }
        if (Marcas.Count == 0) return;
        _doc = doc;
        Desenhar();
    }

    private static void AoMudarVista(object? sender, EventArgs e)
    {
        if (Marcas.Count == 0 || !ReferenceEquals(sender, _doc)) return;
        try { Desenhar(); }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Marcas dos grips: " + ex.Message); }
    }

    private static void AoMover(object sender, PointMonitorEventArgs e)
    {
        if (Marcas.Count == 0 || _unidade <= 0) return;
        try
        {
            Point3d c = e.Context.RawPoint;
            int sobre = -1;
            double raio = 1.6 * _unidade;
            for (int i = 0; i < Marcas.Count; i++)
            {
                Point3d p = Marcas[i].P;
                if (Math.Abs(c.X - p.X) <= raio && Math.Abs(c.Y - p.Y) <= raio) { sobre = i; break; }
            }
            if (sobre == _sobre) return;
            int antes = _sobre;
            _sobre = sobre;
            if (antes >= 0) Pintar(antes);
            if (sobre >= 0) Pintar(sobre);
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Marcas dos grips: " + ex.Message); }
    }

    private static void Limpar()
    {
        foreach (Marca m in Marcas)
        {
            if (m.Forma == null) continue;
            try { TransientManager.CurrentTransientManager.EraseTransient(m.Forma, Vps); } catch (System.Exception) { }
            try { m.Forma.Dispose(); } catch (System.Exception) { }
        }
        Marcas.Clear();
        _doc = null;
        _sobre = -1;
    }

    // tamanho de meio grip em unidades do desenho, na vista ativa (GRIPSIZE pixels)
    private static double Unidade()
    {
        try
        {
            double vista = Convert.ToDouble(AcApp.GetSystemVariable("VIEWSIZE"), CultureInfo.InvariantCulture);
            var tela = (Point2d)AcApp.GetSystemVariable("SCREENSIZE");
            int grip = Convert.ToInt32(AcApp.GetSystemVariable("GRIPSIZE"), CultureInfo.InvariantCulture);
            return tela.Y > 1 ? vista / tela.Y * Math.Max(3, grip) : 0;
        }
        catch (System.Exception) { return 0; }
    }

    private static short Cor(string variavel, short padrao)
    {
        try { return Convert.ToInt16(AcApp.GetSystemVariable(variavel), CultureInfo.InvariantCulture); }
        catch (System.Exception) { return padrao; }
    }

    private static void Desenhar()
    {
        _unidade = Unidade();
        if (_unidade <= 0) return;
        for (int i = 0; i < Marcas.Count; i++) Pintar(i);
    }

    private static void Pintar(int i)
    {
        Marca m = Marcas[i];
        double u = _unidade;
        Point3d p = m.P;
        Point3d a, b, c, d;
        if (m.Tipo == 2)
        {
            // ordem do SOLID: 1-2 embaixo, 3-4 em cima
            a = p + new Vector3d(-u, -u, 0); b = p + new Vector3d(u, -u, 0);
            c = p + new Vector3d(-u, u, 0); d = p + new Vector3d(u, u, 0);
        }
        else
        {
            // seta para fora da barra, como a das faces de um solido
            double s = m.Tipo == 0 ? -1 : 1;
            a = p + new Vector3d(s * 1.6 * u, 0, 0);
            b = p + new Vector3d(-s * 0.6 * u, 1.2 * u, 0);
            c = p + new Vector3d(-s * 0.6 * u, -1.2 * u, 0);
            d = c;
        }
        short cor = i == _sobre ? Cor("GRIPHOVER", 11) : Cor("GRIPCOLOR", 150);
        TransientManager tm = TransientManager.CurrentTransientManager;
        if (m.Forma == null)
        {
            m.Forma = new AcadDb.Solid(a, b, c, d) { ColorIndex = cor };
            tm.AddTransient(m.Forma, TransientDrawingMode.DirectTopmost, 128, Vps);
            return;
        }
        m.Forma.SetPointAt(0, a); m.Forma.SetPointAt(1, b); m.Forma.SetPointAt(2, c); m.Forma.SetPointAt(3, d);
        m.Forma.ColorIndex = cor;
        tm.UpdateTransient(m.Forma, Vps);
    }
}
