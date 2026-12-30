using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Station tracking entre a planta e o diagrama linear desenhado no DWG: com o cursor sobre a via, uma linha marca a mesma
/// estaca no diagrama; com o cursor no diagrama, a secao e marcada na planta e a dica mostra a estaca e o trecho da barra.
/// Grafico transiente (nada entra no DWG). So funciona depois que o modulo leu o desenho (painel aberto ou um comando).
/// </summary>
internal static class PavimentoTracking
{
    private const short Cor = 6;
    private static readonly HashSet<Document> Ligados = new();
    private static readonly IntegerCollection Vps = new();
    private static bool _ouvindo;
    private static AcadDb.Polyline? _planta, _diagrama;
    private static Document? _doc;
    private static double _ultima = double.NaN, _largura;

    public static void Ligar(Document doc)
    {
        if (!_ouvindo)
        {
            _ouvindo = true;
            AcApp.DocumentManager.DocumentToBeDestroyed += (_, e) =>
            {
                Ligados.Remove(e.Document);
                if (ReferenceEquals(_doc, e.Document)) Limpar();
            };
        }
        if (!Ligados.Add(doc)) return;
        try { doc.Editor.PointMonitor += AoMover; }
        catch (System.Exception ex) { PluginLog.Aviso("PAVIMENTO", "Station tracking não ligado: " + ex.Message); }
    }

    /// <summary>
    /// Liga o tracking nos desenhos que ja tem dados do modulo, sem esperar um comando: ao carregar o plugin e ao abrir
    /// cada desenho. So le o que esta gravado no DWG (rapido); o Corridor nao e lido aqui.
    /// </summary>
    public static void Iniciar()
    {
        try
        {
            foreach (Document doc in AcApp.DocumentManager) Preparar(doc);
            AcApp.DocumentManager.DocumentCreated += (_, e) => Preparar(e.Document);
        }
        catch (System.Exception ex) { PluginLog.Aviso("PAVIMENTO", "Station tracking não iniciado: " + ex.Message); }
    }

    private static void Preparar(Document? doc)
    {
        try
        {
            if (doc == null || !PavimentoStore.TemDados(doc.Database)) return;
            if (PavSessao.De(doc).Dados.Diagrama == null) return;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Station tracking: desenho não preparado: " + ex.Message); }
    }

    public static void Limpar()
    {
        foreach (AcadDb.Polyline? pl in new[] { _planta, _diagrama })
        {
            if (pl == null) continue;
            try { TransientManager.CurrentTransientManager.EraseTransient(pl, Vps); } catch (System.Exception) { }
            try { pl.Dispose(); } catch (System.Exception) { }
        }
        _planta = null; _diagrama = null; _doc = null; _ultima = double.NaN;
    }

    private static void AoMover(object sender, PointMonitorEventArgs e)
    {
        try
        {
            Document doc = ((Editor)sender).Document;
            PavSessao? s = PavSessao.Aberta(doc);
            PavDiagrama? d = s?.Dados.Diagrama;
            if (s == null || d == null || !d.Tracking || d.Largura <= 0 || d.EscalaH <= 0 || !PavimentoGripMarcas.NoModel(doc))
            {
                if (_doc != null) Limpar();
                return;
            }
            Point3d w = e.Context.PointComputed ? e.Context.ComputedPoint : e.Context.RawPoint;
            (double ox, double oy) = Origem(doc, d);
            double lx = w.X - ox, ly = w.Y - oy;
            ModeloPavimento? m = s.Modelo;
            EixoRef? eixo = m?.Eixo ?? EixoSemModelo(doc, s);
            double? estaca = null;
            bool noDiagrama = false;
            if (lx >= 0 && lx <= d.Largura && ly <= d.ReguaCima && ly >= d.Pe)
            {
                estaca = d.Inicio + lx / d.EscalaH;
                noDiagrama = true;
                string dica = "Estaca " + Estaca.Texto(estaca.Value);
                if (PavimentoDiagramaDwg.Desenhado(s)?.BarraEm(lx, ly) is { } b && s.Dados.Trechos.FirstOrDefault(t => t.Id == b.Trecho) is { } t)
                    dica += $"\nTrecho {t.Id}: {t.Solucao}, {t.AlvoTexto}, {(t.Modo == PavTrecho.Fatia ? "Alargamento" : "Faixa inteira")}" +
                        $"\n{Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}  {Estaca.N(t.Fim - t.Inicio, "0.00")} m  {Estaca.N(t.Area, "#,##0.00")} m²";
                e.AppendToolTipText(dica);
            }
            else if (eixo != null)
            {
                EstAf r = eixo.Projetar(new Pt(w.X, w.Y), out bool fora);
                if (!fora && r.Estaca >= d.Inicio - 0.01 && r.Estaca <= d.Fim + 0.01)
                {
                    (double lo, double hi) = Largura(m, r.Estaca);
                    if (r.Afast >= lo - 10 && r.Afast <= hi + 10) estaca = r.Estaca;
                }
            }
            if (estaca == null)
            {
                if (_doc != null) { Limpar(); Redesenhar(doc); }
                return;
            }
            Mostrar(doc, d, ox, oy, m, eixo, estaca.Value, noDiagrama);
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Station tracking: " + ex.Message); }
    }

    private static (Document Doc, string Alignment, long Quando, EixoRef? Eixo)? _eixo;

    // eixo lido direto do Alignment enquanto o modulo ainda nao leu o desenho (tracking logo ao abrir o DWG)
    private static EixoRef? EixoSemModelo(Document doc, PavSessao s)
    {
        string nome = s.Dados.Config.Alignment;
        long agora = Environment.TickCount64;
        if (_eixo is { } c && ReferenceEquals(c.Doc, doc) && c.Alignment == nome && (c.Eixo != null || agora - c.Quando < 10000)) return c.Eixo;
        EixoRef? e = null;
        try { e = PavimentoReader.EixoDe(doc.Database, s.Dados.Config); }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Station tracking: eixo não lido: " + ex.Message); }
        _eixo = (doc, nome, agora, e);
        return e;
    }

    private static (Document Doc, PavDiagrama Diagrama, long Quando, double X, double Y)? _origem;

    // origem do diagrama como esta no desenho: se o usuario moveu o diagrama, o tracking vai junto (conferido uma vez por segundo)
    private static (double X, double Y) Origem(Document doc, PavDiagrama d)
    {
        long agora = Environment.TickCount64;
        if (_origem is { } o && ReferenceEquals(o.Doc, doc) && ReferenceEquals(o.Diagrama, d) && agora - o.Quando < 1000) return (o.X, o.Y);
        double x = d.X, y = d.Y;
        if (PavimentoDiagramaDwg.Canto(doc.Database, d) is Point2d c) { x = c.X + d.LarguraTitulos; y = c.Y - d.ReguaCima; }
        _origem = (doc, d, agora, x, y);
        return (x, y);
    }

    // afastamentos do pavimento na estaca: da faixa mais a esquerda a mais a direita
    private static (double Lo, double Hi) Largura(ModeloPavimento? m, double s)
    {
        if (m == null) return (-12, 12);   // desenho ainda nao lido: largura generosa em volta do eixo
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (Tira t in m.Faixas)
        {
            if (!t.Cobre(s)) continue;
            lo = Math.Min(lo, t.AfastEsq(s)); hi = Math.Max(hi, t.AfastDir(s));
        }
        return hi > lo ? (Math.Max(lo, -60), Math.Min(hi, 60)) : (-8, 8);
    }

    private static void Redesenhar(Document doc)
    {
        try { doc.Editor.UpdateScreen(); } catch (System.Exception) { }
    }

    private static void Mostrar(Document doc, PavDiagrama d, double ox, double oy, ModeloPavimento? m, EixoRef? eixo, double estaca, bool noDiagrama)
    {
        double vista = 0;
        try { vista = Convert.ToDouble(AcApp.GetSystemVariable("VIEWSIZE"), System.Globalization.CultureInfo.InvariantCulture); }
        catch (System.Exception) { }
        if (vista <= 0) vista = 100;
        double largura = vista * 0.0015;
        if (ReferenceEquals(_doc, doc) && !double.IsNaN(_ultima) && Math.Abs(estaca - _ultima) < Math.Max(0.01, vista / 3000.0)
            && Math.Abs(largura - _largura) < largura * 0.02) return;
        if (!ReferenceEquals(_doc, doc)) Limpar();
        _doc = doc; _ultima = estaca; _largura = largura;

        double x = ox + (estaca - d.Inicio) * d.EscalaH;
        // a largura vem do VIEWSIZE da vista onde esta o cursor: a linha da outra vista fica com 1 pixel (largura 0),
        // senao a do diagrama saia grossa com o cursor na planta
        Por(ref _diagrama, new Point2d(x, oy + d.ReguaCima), new Point2d(x, oy + d.Pe), noDiagrama ? largura : 0);
        if (eixo != null)
        {
            // a secao passa do pavimento o bastante para ser vista com a via inteira na tela
            (double lo, double hi) = Largura(m, estaca);
            double sobra = Math.Max(1.0, vista * 0.03);
            Pt a = eixo.Ponto(estaca, lo - sobra), b = eixo.Ponto(estaca, hi + sobra);
            Por(ref _planta, new Point2d(a.X, a.Y), new Point2d(b.X, b.Y), noDiagrama ? 0 : largura);
        }
    }

    private static void Por(ref AcadDb.Polyline? pl, Point2d a, Point2d b, double largura)
    {
        if (pl == null)
        {
            pl = new AcadDb.Polyline();
            pl.AddVertexAt(0, a, 0, 0, 0);
            pl.AddVertexAt(1, b, 0, 0, 0);
            pl.ColorIndex = Cor;
            pl.ConstantWidth = largura;
            TransientManager.CurrentTransientManager.AddTransient(pl, TransientDrawingMode.DirectTopmost, 128, Vps);
            return;
        }
        pl.SetPointAt(0, a);
        pl.SetPointAt(1, b);
        pl.ConstantWidth = largura;
        TransientManager.CurrentTransientManager.UpdateTransient(pl, Vps);
    }
}
