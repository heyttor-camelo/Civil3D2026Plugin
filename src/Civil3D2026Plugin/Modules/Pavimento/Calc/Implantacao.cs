using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>
/// Implantacao na via toda: acha, faixa por faixa e area por area, onde ha pavimento novo (parte fora do pavimento
/// existente) e devolve um item de Alargamento para cada intervalo seguido de estacas. A nota de servico nao traz
/// essas linhas (a Implantacao prevalece sobre a solucao da faixa), entao sem isto cada uma era lancada a mao.
/// </summary>
internal static class Implantacao
{
    /// <summary>Parte nova menor que isto (m2) nao vira trecho.</summary>
    public const double AreaMin = 0.5;
    /// <summary>Dois pedacos de parte nova a menos disto (m de estaca) um do outro viram um trecho so.</summary>
    public const double Juntar = 1.0;
    /// <summary>Item com menos area que isto (m2) vem desmarcado: canto de boca de rua, para o usuario decidir.</summary>
    public const double AreaMarcar = 3.0;

    public static List<ItemImport> Conferir(ModeloPavimento m, IEnumerable<TrechoExistente> existentes, string solucao)
    {
        var ja = existentes.Where(o => o.Modo == NotaImport.Fatia).ToList();
        var r = new List<ItemImport>();
        int linha = 0;
        foreach (int n in m.NumerosDeFaixa)
        {
            if (m.ExtensaoDaFaixa(n) is not { } ext) continue;
            Regiao nova = m.FatiaNovaFaixa(n, ext.De, ext.Ate);
            if (nova.Vazia) continue;
            foreach ((double a, double b) in Intervalos(m, nova, ext.De, ext.Ate))
            {
                // tira o que ja tem Alargamento lancado nesta faixa
                var pedacos = new List<(double De, double Ate)> { (a, b) };
                foreach (TrechoExistente o in ja.Where(o => o.Faixa == n))
                    pedacos = pedacos.SelectMany(p => new[] { (De: p.De, Ate: Math.Min(p.Ate, o.Inicio)), (De: Math.Max(p.De, o.Fim), Ate: p.Ate) })
                        .Where(p => p.Ate - p.De >= NotaImport.PedacoMin).ToList();
                foreach ((double p1, double p2) in pedacos)
                {
                    Regiao reg = m.FatiaNovaFaixa(n, p1, p2);
                    if (reg.Vazia || reg.Area < AreaMin) continue;
                    var o = new NotaLinhaLida(++linha, n.ToString(CultureInfo.InvariantCulture), p1, p2, solucao, "", NotaImport.Fatia);
                    r.Add(new ItemImport(o, n, null, p1, p2, true, NotaImport.N(reg.Area)) { Marcar = Math.Round(reg.Area, 2) >= AreaMarcar });
                }
            }
        }
        foreach (AreaAParte area in m.Areas.Where(x => x.UnidaAFaixa <= 0))
        {
            if (ja.Any(o => o.Faixa <= 0 && o.AreaCodigo.Equals(area.Codigo, StringComparison.OrdinalIgnoreCase))) continue;
            Regiao reg = m.FatiaNovaArea(area);
            if (reg.Vazia || reg.Area < AreaMin) continue;
            // estacas do pavimento novo, nao as da area inteira (a extensao vai para a planilha)
            var ints = Intervalos(m, reg, area.De, area.Ate);
            double x1 = ints.Count > 0 ? ints[0].De : area.De, x2 = ints.Count > 0 ? ints[^1].Ate : area.Ate;
            var o = new NotaLinhaLida(++linha, area.Codigo, x1, x2, solucao, "", NotaImport.Fatia);
            r.Add(new ItemImport(o, 0, area, x1, x2, true, NotaImport.N(reg.Area)) { Marcar = Math.Round(reg.Area, 2) >= AreaMarcar });
        }
        return r;
    }

    /// <summary>Intervalos de estaca ocupados pelas partes da regiao (cada parte ligada com pelo menos AreaMin), juntando os vizinhos.</summary>
    internal static List<(double De, double Ate)> Intervalos(ModeloPavimento m, Regiao regiao, double de, double ate)
    {
        var lista = new List<(double De, double Ate)>();
        foreach (Regiao parte in regiao.Partes())
        {
            if (parte.Area < AreaMin) continue;
            double s1 = double.MaxValue, s2 = double.MinValue;
            foreach (List<Pt> anel in parte.Aneis())
                foreach (Pt p in anel)
                {
                    double s = m.Eixo.Projetar(p).Estaca;
                    if (s < s1) s1 = s;
                    if (s > s2) s2 = s;
                }
            s1 = Math.Max(s1, de); s2 = Math.Min(s2, ate);
            if (s2 - s1 >= 0.01) lista.Add((s1, s2));
        }
        lista.Sort((x, y) => x.De.CompareTo(y.De));
        var r = new List<(double De, double Ate)>();
        foreach ((double a, double b) in lista)
        {
            if (r.Count > 0 && a <= r[^1].Ate + Juntar) r[^1] = (r[^1].De, Math.Max(r[^1].Ate, b));
            else r.Add((a, b));
        }
        return r;
    }
}
