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
/// tela da 2.200.0: o grip existe, pega o cursor e estica, mas nao aparece), entao as marcas sao desenhadas
/// por cima (transient, DirectTopmost) nas mesmas posicoes dos grips, enquanto a barra estiver selecionada. Aparencia
/// dos grips de Corridor (pedidos de 20/12/2026): triangulo em cada ponta, apontando para dentro do trecho; quadrado na
/// borda de cima para mover (fora do texto); e, onde dois trechos encostam, losango na divisa (move os dois juntos) com
/// o triangulo de cada um logo acima, do lado do proprio trecho. Cores do plugin (laranja dos icones do Pavimento, borda clara, ambar com o
/// cursor em cima) e vermelho no losango da divisa, que mexe em dois trechos. Tamanho por GRIPSIZE, refeito a cada zoom.
/// A moldura do diagrama (retangulo de fora) tem grips proprios: 10 = mover, 11 = escala horizontal (lado direito),
/// 12 = altura das linhas (lado de baixo).
/// </summary>
internal static class PavimentoGripMarcas
{
    private const string Modulo = "PAVIMENTO";
    private const int MaximoDeBarras = 60;

    private sealed class Marca
    {
        public Point3d P;
        public int Fonte;           // 0 = barra do diagrama, 1 = hachura em planta, 2 = moldura do diagrama
        public int Trecho;
        public AcadDb.ObjectId Id;
        public int Tipo;            // 0 e 1 = triangulo do inicio e do fim, 2 = quadrado (mover), 3 e 4 = losango da divisa; 10 a 12 = moldura
        public Vector3d Dir = Vector3d.XAxis;   // sentido crescente das estacas (em planta segue o eixo)
        public AcadDb.Solid? Forma;
        public AcadDb.Polyline? Borda;
    }

    private static readonly IntegerCollection Vps = new();
    private static readonly HashSet<Document> Ouvindo = new();
    private static readonly List<Marca> Marcas = new();
    private static Document? _doc;
    private static double _unidade, _giro;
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

    /// <summary>
    /// True quando o cursor esta no Model: na aba Model ou dentro de uma viewport ativa de layout (MSPACE, CVPORT &gt; 1;
    /// pedido de 30/12/2026, grips pela viewport). No paper space (CVPORT = 1) os grips e cliques do Model nao valem.
    /// </summary>
    public static bool NoModel(Document doc)
    {
        try
        {
            if (doc.Database.TileMode) return true;
            return Convert.ToInt32(AcApp.GetSystemVariable("CVPORT"), CultureInfo.InvariantCulture) > 1;
        }
        catch (System.Exception) { return false; }
    }

    // distancia do cursor a marca nos eixos da tela (a vista pode estar girada: VIEWTWIST da viewport ativa)
    private static (double X, double Y) NaTela(Point3d c, Point3d p)
    {
        double dx = c.X - p.X, dy = c.Y - p.Y;
        if (_giro == 0) return (Math.Abs(dx), Math.Abs(dy));
        double cs = Math.Cos(_giro), sn = Math.Sin(_giro);
        return (Math.Abs(dx * cs - dy * sn), Math.Abs(dx * sn + dy * cs));
    }

    /// <summary>
    /// Onde o ponto esta em relacao as marcas: 1 = dentro da caixa do grip de verdade (o clique e do grip), 2 = na beirada
    /// da marca, fora da caixa (o clique nao pegaria o grip e selecionaria a linha de baixo), 0 = fora.
    /// </summary>
    public static int Sobre(Point3d c)
    {
        if (Marcas.Count == 0 || _unidade <= 0) return 0;
        int r = 0;
        foreach (Marca m in Marcas)
        {
            (double dx, double dy) = NaTela(c, m.P);
            if (dx <= _unidade && dy <= _unidade) return 1;
            if (dx <= 2.2 * _unidade && dy <= 2.2 * _unidade) r = 2;
        }
        return r;
    }

    /// <summary>
    /// A marca de grip sob o cursor (a mesma area que acende com o cursor em cima), ou null. Usada para o clique ali ser
    /// sempre do grip, por cima de qualquer objeto (pedido de 21/12/2026). Sem marcas na tela custa so o teste da lista.
    /// </summary>
    public static (int Fonte, int Trecho, int Tipo, Point3d P, AcadDb.ObjectId Id)? MarcaEm(Point3d c)
    {
        if (Marcas.Count == 0 || _unidade <= 0) return null;
        double raio = 2.2 * _unidade, melhor = double.MaxValue;
        Marca? achou = null;
        foreach (Marca m in Marcas)
        {
            (double dx, double dy) = NaTela(c, m.P);
            if (dx > raio || dy > raio) continue;
            double d = dx * dx + dy * dy;
            if (d < melhor) { melhor = d; achou = m; }
        }
        return achou == null ? null : (achou.Fonte, achou.Trecho, achou.Tipo, achou.P, achou.Id);
    }

    /// <summary>True quando o cursor esta sobre uma das marcas (o clique ali e do grip, nao da selecao da barra).</summary>
    public static bool SobreMarca => _sobre >= 0;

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
        if (doc == null || !NoModel(doc)) return;
        PromptSelectionResult r = doc.Editor.SelectImplied();
        if (r.Status != PromptStatus.OK || r.Value == null || r.Value.Count == 0) return;
        RXClass hatch = RXObject.GetClass(typeof(AcadDb.Hatch));
        int barras = 0;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
        {
            foreach (AcadDb.ObjectId id in r.Value.GetObjectIds())
            {
                if (barras >= MaximoDeBarras) break;
                if (id.IsErased) continue;
                if (!id.ObjectClass.IsDerivedFrom(hatch))
                {
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.Polyline pl && PavimentoDiagramaDwg.EAncora(pl))
                        foreach ((int tipo, Point3d ponto) in PontosDaMoldura(pl)) Marcas.Add(new Marca { Fonte = 2, Id = id, Tipo = tipo, P = ponto });
                    continue;
                }
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is not AcadDb.Hatch h) continue;
                if (PavimentoDiagramaDwg.TrechoDaBarra(h) <= 0)
                {
                    // hachura de trecho em planta: os mesmos grips, no meio da faixa e virados para o eixo
                    foreach ((int tipo, Calc.Pt ponto, Calc.Pt dir) in PavimentoPlantaGrips.Pontos(h))
                    {
                        var q = new Point3d(ponto.X, ponto.Y, 0);
                        if (!Marcas.Any(x => x.Tipo == tipo && x.P.DistanceTo(q) < 1e-6))
                            Marcas.Add(new Marca { Fonte = 1, Id = id, Trecho = PavimentoHatch.TrechoDe(h), Tipo = tipo, P = q, Dir = new Vector3d(dir.X, dir.Y, 0) });
                    }
                    if (++barras >= MaximoDeBarras) break;
                    continue;
                }
                barras++;
                foreach ((int tipo, Point3d ponto) in Pontos(h))
                    if (!Marcas.Any(x => x.Tipo >= 3 && tipo >= 3 && x.P.DistanceTo(ponto) < 1e-6))   // losango comum a duas barras marcadas
                        Marcas.Add(new Marca { Fonte = 0, Id = id, Trecho = PavimentoDiagramaDwg.TrechoDaBarra(h), Tipo = tipo, P = ponto });
            }
            tr.Commit();
        }
        if (Marcas.Count == 0) return;
        _doc = doc;
        Desenhar();
    }

    /// <summary>
    /// Grips de uma barra, usados pelo grip de verdade e pela marca desenhada. Ponta livre: triangulo na ponta, no meio da
    /// altura (0 = inicio, 1 = fim). Ponta encostada em outro trecho da mesma faixa e do mesmo limite: losango na divisa
    /// (3 = com o anterior, 4 = com o seguinte) e o triangulo acima, um pouco para dentro do trecho. 2 = mover, no meio
    /// da borda de cima.
    /// </summary>
    public static List<(int Tipo, Point3d Ponto)> Pontos(AcadDb.Entity barra)
    {
        AcadDb.Extents3d ex = barra.GeometricExtents;
        double x1 = ex.MinPoint.X, x2 = ex.MaxPoint.X, h = ex.MaxPoint.Y - ex.MinPoint.Y, y = 0.5 * (ex.MinPoint.Y + ex.MaxPoint.Y);
        bool antes = false, depois = false;
        try
        {
            int id = PavimentoDiagramaDwg.TrechoDaBarra(barra);
            PavSessao? s = barra.Database != null ? PavSessao.Aberta(barra.Database) : null;
            if (s != null && s.Dados.Trechos.FirstOrDefault(t => t.Id == id) is { } trecho)
            {
                (PavTrecho? a, PavTrecho? d) = PavimentoEdicao.Encostados(s, trecho);
                antes = a != null; depois = d != null;
            }
        }
        catch (System.Exception ex2) { PluginLog.Diag(Modulo, "Vizinhos da barra: " + ex2.Message); }
        double dentro = Math.Min(0.15 * h, 0.2 * (x2 - x1)), acima = y + 0.3 * h;
        var r = new List<(int, Point3d)>(5);
        if (antes) { r.Add((3, new Point3d(x1, y, 0))); r.Add((0, new Point3d(x1 + dentro, acima, 0))); }
        else r.Add((0, new Point3d(x1, y, 0)));
        if (depois) { r.Add((4, new Point3d(x2, y, 0))); r.Add((1, new Point3d(x2 - dentro, acima, 0))); }
        else r.Add((1, new Point3d(x2, y, 0)));
        r.Add((2, new Point3d(0.5 * (x1 + x2), ex.MaxPoint.Y, 0)));
        return r;
    }

    /// <summary>Grips da moldura do diagrama: 10 = mover (canto de cima, a esquerda), 11 = escala horizontal, 12 = altura das linhas.</summary>
    public static List<(int Tipo, Point3d Ponto)> PontosDaMoldura(AcadDb.Entity moldura)
    {
        AcadDb.Extents3d ex = moldura.GeometricExtents;
        return new List<(int, Point3d)>
        {
            (10, new Point3d(ex.MinPoint.X, ex.MaxPoint.Y, 0)),
            (11, new Point3d(ex.MaxPoint.X, 0.5 * (ex.MinPoint.Y + ex.MaxPoint.Y), 0)),
            (12, new Point3d(0.5 * (ex.MinPoint.X + ex.MaxPoint.X), ex.MinPoint.Y, 0)),
        };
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
            double raio = 2.2 * _unidade;
            for (int i = 0; i < Marcas.Count; i++)
            {
                (double dx, double dy) = NaTela(c, Marcas[i].P);
                if (dx <= raio && dy <= raio) { sobre = i; break; }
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
            foreach (AcadDb.Entity? e in new AcadDb.Entity?[] { m.Forma, m.Borda })
            {
                if (e == null) continue;
                try { TransientManager.CurrentTransientManager.EraseTransient(e, Vps); } catch (System.Exception) { }
                try { e.Dispose(); } catch (System.Exception) { }
            }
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

    private static void Desenhar()
    {
        _unidade = Unidade();
        if (_unidade <= 0) return;
        try { _giro = Convert.ToDouble(AcApp.GetSystemVariable("VIEWTWIST"), CultureInfo.InvariantCulture); } catch (System.Exception) { _giro = 0; }
        for (int i = 0; i < Marcas.Count; i++) Pintar(i);
    }

    private static void Pintar(int i)
    {
        Marca m = Marcas[i];
        // pouco maior que a caixa do grip de verdade (GRIPSIZE): o que se ve e o que se clica
        double u = 1.15 * _unidade;
        Point3d p = m.P;
        Point3d[] v;
        if (m.Tipo is 2 or 10)
        {
            // quadrado: os quatro cantos em volta
            v = new[] { p + new Vector3d(-u, -u, 0), p + new Vector3d(u, -u, 0), p + new Vector3d(u, u, 0), p + new Vector3d(-u, u, 0) };
        }
        else if (m.Tipo == 12)
        {
            // altura das linhas: triangulo apontando para baixo
            v = new[] { p + new Vector3d(0, -1.1 * u, 0), p + new Vector3d(-1.1 * u, 0.9 * u, 0), p + new Vector3d(1.1 * u, 0.9 * u, 0) };
        }
        else if (m.Tipo is 3 or 4)
        {
            // losango: esquerda, baixo, direita, cima
            v = new[] { p + new Vector3d(-1.3 * u, 0, 0), p + new Vector3d(0, -1.3 * u, 0), p + new Vector3d(1.3 * u, 0, 0), p + new Vector3d(0, 1.3 * u, 0) };
        }
        else
        {
            // triangulo apontando para dentro do trecho dele, como nas regioes de um Corridor
            double s = m.Tipo is 0 or 11 ? 1 : -1;
            v = new[] { p + new Vector3d(s * 1.1 * u, 0, 0), p + new Vector3d(-s * 0.9 * u, 1.1 * u, 0), p + new Vector3d(-s * 0.9 * u, -1.1 * u, 0) };
        }
        if (Math.Abs(m.Dir.X - 1) > 1e-9 || Math.Abs(m.Dir.Y) > 1e-9)
        {
            Matrix3d gira = Matrix3d.Rotation(Math.Atan2(m.Dir.Y, m.Dir.X), Vector3d.ZAxis, p);
            for (int k = 0; k < v.Length; k++) v[k] = v[k].TransformBy(gira);
        }
        // ordem do SOLID: o 3o e o 4o vertices sao trocados em relacao ao contorno
        Point3d a = v[0], b = v[1], c = v.Length == 4 ? v[3] : v[2], d = v[2];
        bool sobre = i == _sobre;
        TransientManager tm = TransientManager.CurrentTransientManager;
        if (m.Forma == null || m.Borda == null)
        {
            m.Forma = new AcadDb.Solid(a, b, c, d);
            m.Borda = new AcadDb.Polyline(v.Length) { Closed = true };
            for (int k = 0; k < v.Length; k++) m.Borda.AddVertexAt(k, new Point2d(v[k].X, v[k].Y), 0, 0, 0);
            Colorir(m, sobre);
            tm.AddTransient(m.Forma, TransientDrawingMode.DirectTopmost, 128, Vps);
            tm.AddTransient(m.Borda, TransientDrawingMode.DirectTopmost, 129, Vps);
            return;
        }
        m.Forma.SetPointAt(0, a); m.Forma.SetPointAt(1, b); m.Forma.SetPointAt(2, c); m.Forma.SetPointAt(3, d);
        for (int k = 0; k < v.Length; k++) m.Borda.SetPointAt(k, new Point2d(v[k].X, v[k].Y));
        Colorir(m, sobre);
        tm.UpdateTransient(m.Forma, Vps);
        tm.UpdateTransient(m.Borda, Vps);
    }

    // cores do plugin (icones do Pavimento): laranja com borda clara, ambar com o cursor em cima; vermelho no losango da
    // divisa, que altera dois trechos de uma vez
    private static void Colorir(Marca m, bool sobre)
    {
        if (m.Forma == null || m.Borda == null) return;
        m.Forma.Color = sobre ? Autodesk.AutoCAD.Colors.Color.FromRgb(255, 224, 130)
            : m.Tipo is 3 or 4 ? Autodesk.AutoCAD.Colors.Color.FromRgb(255, 40, 40)
            : Autodesk.AutoCAD.Colors.Color.FromRgb(255, 159, 85);
        m.Borda.Color = Autodesk.AutoCAD.Colors.Color.FromRgb(255, 255, 255);
    }
}
