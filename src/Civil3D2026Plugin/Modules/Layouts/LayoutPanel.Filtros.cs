using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SW = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Filtro e ordenacao por coluna da lista (todas as categorias): clicar no cabecalho abre a lista
/// de valores daquela coluna com caixas, busca e ordenar A-Z/Z-A, como o autofiltro do Excel.
/// </summary>
internal sealed partial class LayoutPanel
{
    /// <summary>Por categoria: coluna -> valores visiveis (sem entrada = sem filtro).</summary>
    private readonly Dictionary<string, Dictionary<int, HashSet<string>>> _filtrosColuna = new();
    private readonly Dictionary<string, (int Coluna, bool Desc)> _ordemColuna = new();
    /// <summary>Linhas da lista antes dos filtros de coluna (depois do Localizar).</summary>
    private List<Row> _linhasBase = new();

    private Dictionary<int, HashSet<string>> FiltrosDaCategoria()
    {
        if (!_filtrosColuna.TryGetValue(_category, out Dictionary<int, HashSet<string>>? f))
            _filtrosColuna[_category] = f = new Dictionary<int, HashSet<string>>();
        return f;
    }

    private static string Celula(Row r, int coluna) => coluna < r.Cells.Length ? r.Cells[coluna] ?? "" : "";

    /// <summary>Aplica os filtros de coluna (menos o da coluna "exceto") e a ordenacao.</summary>
    private List<Row> AplicarFiltrosColuna(List<Row> linhas, int exceto = -1, bool ordenar = true)
    {
        IEnumerable<Row> r = linhas;
        foreach ((int col, HashSet<string> valores) in FiltrosDaCategoria())
        {
            if (col == exceto)
                continue;
            int c = col;
            r = r.Where(x => valores.Contains(Celula(x, c)));
        }
        if (ordenar && _ordemColuna.TryGetValue(_category, out (int Coluna, bool Desc) o))
        {
            r = o.Desc
                ? r.OrderByDescending(x => Celula(x, o.Coluna), LayoutOps.NaturalComparer.Instance)
                : r.OrderBy(x => Celula(x, o.Coluna), LayoutOps.NaturalComparer.Instance);
        }
        return r.ToList();
    }

    /// <summary>Cabecalho clicavel: nome, seta de ordenacao e destaque quando filtrado.</summary>
    private WC.GridViewColumnHeader CabecalhoFiltravel(string titulo, int coluna)
    {
        bool filtrada = FiltrosDaCategoria().ContainsKey(coluna);
        string ordem = _ordemColuna.TryGetValue(_category, out (int Coluna, bool Desc) o) && o.Coluna == coluna ? (o.Desc ? "  ↓" : "  ↑") : "";
        var texto = new WC.TextBlock { Foreground = filtrada ? T.Accent : T.Text, FontWeight = filtrada ? SW.FontWeights.Bold : SW.FontWeights.Normal };
        texto.Inlines.Add(new SW.Documents.Run(titulo + ordem));
        texto.Inlines.Add(new SW.Documents.Run(filtrada ? "  ▼" : "  ▾") { Foreground = filtrada ? T.Accent : T.Muted });
        var h = new WC.GridViewColumnHeader
        {
            Content = texto,
            ToolTip = filtrada ? $"{titulo}: filtrado ({FiltrosDaCategoria()[coluna].Count} valor(es)). Clique para mudar." : $"Clique para filtrar ou ordenar por {titulo}."
        };
        h.Click += (_, _) => AbrirFiltro(h, titulo, coluna);
        return h;
    }

    private void AbrirFiltro(WC.GridViewColumnHeader cabecalho, string titulo, int coluna)
    {
        // Valores com os outros filtros aplicados (como no Excel), com contagem.
        List<Row> linhas = AplicarFiltrosColuna(_linhasBase, exceto: coluna, ordenar: false);
        List<(string Valor, int N)> valores = linhas.GroupBy(x => Celula(x, coluna))
            .Select(g => (g.Key, g.Count()))
            .OrderBy(v => v.Key, LayoutOps.NaturalComparer.Instance).ToList();
        Dictionary<int, HashSet<string>> filtros = FiltrosDaCategoria();
        HashSet<string>? atual = filtros.GetValueOrDefault(coluna);

        // Canto do cabecalho na tela (pixels do dispositivo).
        SW.Point tela = cabecalho.PointToScreen(new SW.Point(0, cabecalho.ActualHeight));
        (System.Windows.Forms.Form f, Func<LayoutDialogos.EscolhaFiltro?> resultado) =
            LayoutDialogos.CriarFiltro(titulo, valores, atual, new System.Drawing.Point((int)tela.X, (int)tela.Y));
        LayoutDialogos.EscolhaFiltro? e;
        using (f)
            e = Autodesk.AutoCAD.ApplicationServices.Application.ShowModalDialog(f) == System.Windows.Forms.DialogResult.OK ? resultado() : null;
        if (e is null)
            return;

        switch (e.Acao)
        {
            case LayoutDialogos.AcaoFiltro.AZ:
            case LayoutDialogos.AcaoFiltro.ZA:
                _ordemColuna[_category] = (coluna, e.Acao == LayoutDialogos.AcaoFiltro.ZA);
                break;
            case LayoutDialogos.AcaoFiltro.Limpar:
                filtros.Remove(coluna);
                if (_ordemColuna.TryGetValue(_category, out (int Coluna, bool Desc) o) && o.Coluna == coluna)
                    _ordemColuna.Remove(_category);
                break;
            default:
                if (e.Marcados.Count == e.Total)
                    filtros.Remove(coluna);
                else
                    filtros[coluna] = e.Marcados;
                break;
        }        FillList();
        Status();
    }

    /// <summary>Quantos filtros de coluna estao ativos na categoria (para o rodape).</summary>
    private int FiltrosAtivos() => FiltrosDaCategoria().Count;
}
