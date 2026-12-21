using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Highlight no desenho do que esta marcado ou sob o cursor no painel (grafico transiente, nada entra no DWG):
/// contorno do trecho, da faixa, da area ou da pendencia. Duas camadas: a selecao (ciano) e o cursor (amarelo).
/// A espessura acompanha o zoom, como um lineweight.
/// </summary>
internal static class PavimentoDestaque
{
    public const int Selecao = 0, Cursor = 1;
    private const double FracaoDaTela = 0.004;
    private const int MaxLinhas = 80;
    private static readonly List<AcadDb.Polyline>[] Linhas = { new(), new() };
    private static readonly short[] Cores = { 4, 2 };
    private static Document? _doc;

    private static bool EmComando()
    {
        try
        {
            // em C3DPAVSELECIONAR o highlight e a propria resposta do comando: fica
            string nomes = Convert.ToString(AcApp.GetSystemVariable("CMDNAMES"), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return nomes.Length > 0 && !nomes.Equals(C3DCommands.Pavimento.Selecionar, StringComparison.OrdinalIgnoreCase);
        }
        catch (System.Exception) { return false; }
    }

    public static void Limpar()
    {
        bool havia = Linhas[Selecao].Count > 0 || Linhas[Cursor].Count > 0;
        Document? doc = _doc;
        Tirar(Selecao); Tirar(Cursor);
        if (havia) Atualizar(doc);
    }

    public static void Limpar(int camada)
    {
        bool havia = Linhas[camada].Count > 0;
        Document? doc = _doc;
        Tirar(camada);
        if (havia) Atualizar(doc);
    }

    /// <summary>
    /// Com o foco no painel o AutoCAD nao redesenha sozinho: sem isto o highlight so aparecia (ou sumia) depois de um clique
    /// no desenho.
    /// </summary>
    private static void Atualizar(Document? doc)
    {
        try { (doc ?? AcApp.DocumentManager.MdiActiveDocument)?.Editor.UpdateScreen(); }
        catch (System.Exception) { /* so visual */ }
    }

    private static void Tirar(int camada)
    {
        foreach (AcadDb.Polyline pl in Linhas[camada])
        {
            try { TransientManager.CurrentTransientManager.EraseTransient(pl, new IntegerCollection()); } catch (System.Exception) { }
            try { pl.Dispose(); } catch (System.Exception) { }
        }
        Linhas[camada].Clear();
        if (Linhas[Selecao].Count == 0 && Linhas[Cursor].Count == 0 && _doc != null)
        {
            try { _doc.ViewChanged -= AoMudarVista; } catch (System.Exception) { }
            _doc = null;
        }
    }

    /// <summary>Troca o contorno da camada. Durante um comando nao mostra nada (o comando tem os graficos dele).</summary>
    public static void Mostrar(int camada, Document? doc, IEnumerable<(IReadOnlyList<Pt> Pontos, bool Fechada)> linhas, bool emComando = false)
    {
        bool havia = Linhas[camada].Count > 0;
        Document? antes = _doc;
        Tirar(camada);
        if (doc == null || !ReferenceEquals(doc, AcApp.DocumentManager.MdiActiveDocument) || (!emComando && EmComando()))
        {
            if (havia) Atualizar(antes);
            return;
        }
        double largura = Largura();
        // ponto a menos de 1/4 da espessura do traco do anterior nao muda o desenho: contorno de faixa inteira tem milhares
        double passo = largura * 0.25;
        try
        {
            foreach (var (pontos, fechada) in linhas)
            {
                if (pontos.Count < 2) continue;
                if (Linhas[camada].Count >= MaxLinhas) break;
                var pl = new AcadDb.Polyline();
                int n = 0;
                Pt ultimo = default;
                for (int i = 0; i < pontos.Count; i++)
                {
                    Pt p = pontos[i];
                    // o primeiro e o ultimo ficam sempre; os do meio, so os que andam mais que o passo
                    if (n > 0 && Math.Abs(ultimo.X - p.X) + Math.Abs(ultimo.Y - p.Y) < (i == pontos.Count - 1 ? 1e-4 : passo)) continue;
                    pl.AddVertexAt(n++, new Point2d(p.X, p.Y), 0, 0, 0);
                    ultimo = p;
                }
                if (n < 2) { pl.Dispose(); continue; }
                pl.Closed = fechada && n > 2;
                pl.ConstantWidth = camada == Cursor ? largura : largura * 0.7;
                pl.ColorIndex = Cores[camada];
                TransientManager.CurrentTransientManager.AddTransient(pl, TransientDrawingMode.DirectTopmost, 128, new IntegerCollection());
                Linhas[camada].Add(pl);
            }
            if (_doc == null && (Linhas[Selecao].Count > 0 || Linhas[Cursor].Count > 0))
            {
                _doc = doc;
                _doc.ViewChanged += AoMudarVista;
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("PAVIMENTO", "Highlight no desenho não mostrado: " + ex.Message);
        }
        if (havia || Linhas[camada].Count > 0) Atualizar(doc);
    }

    private static double Largura()
    {
        try
        {
            double v = Convert.ToDouble(AcApp.GetSystemVariable("VIEWSIZE"), System.Globalization.CultureInfo.InvariantCulture);
            if (v > 0) return v * FracaoDaTela;
        }
        catch (System.Exception) { }
        return 0.08;
    }

    private static void AoMudarVista(object? sender, EventArgs e)
    {
        try
        {
            double largura = Largura();
            for (int camada = 0; camada < 2; camada++)
            {
                double alvo = camada == Cursor ? largura : largura * 0.7;
                foreach (AcadDb.Polyline pl in Linhas[camada])
                {
                    if (Math.Abs(alvo - pl.ConstantWidth) < alvo * 0.02) continue;
                    pl.ConstantWidth = alvo;
                    TransientManager.CurrentTransientManager.UpdateTransient(pl, new IntegerCollection());
                }
            }
        }
        catch (System.Exception) { /* o highlight e so visual: nunca atrapalha o zoom */ }
    }
}
