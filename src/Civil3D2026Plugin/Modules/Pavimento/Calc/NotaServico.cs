using System.Globalization;
using System.Text;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Camada de uma solucao: material (ou servico) e espessura em cm. Espessura 0 = servico medido so por area.</summary>
internal sealed class PavCamada
{
    public string Material { get; set; } = "";
    public double Espessura { get; set; }

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"Fresagem 13 + Regularização da base + CBUQ binder 8 + CBUQ capa 5" (espessuras em cm).</summary>
    public static string Resumo(IEnumerable<PavCamada>? camadas)
        => camadas == null ? "" : string.Join(" + ", camadas.Select(c => c.Espessura > 0 ? c.Material + " " + c.Espessura.ToString("0.##", Br) : c.Material));

    /// <summary>Camadas das solucoes da nota de servico de referencia (Av. Waldyr Soeiro); vazio para as que a nota nao detalha.</summary>
    public static List<PavCamada> Padrao(string solucao)
    {
        static PavCamada C(string m, double e) => new() { Material = m, Espessura = e };
        return solucao.Trim().ToUpperInvariant() switch
        {
            "A" => new() { C("Fresagem descontínua", 5), C("CBUQ", 5) },
            "B" => new() { C("Fresagem contínua", 5), C("CBUQ", 5) },
            "TIPO 1" => new() { C("Fresagem", 13), C("Regularização da base", 0), C("CBUQ binder", 8), C("CBUQ capa", 5) },
            "TIPO 2" => new() { C("Fresagem", 14), C("Regularização da base", 0), C("CBUQ binder", 9), C("CBUQ capa", 5) },
            _ => new(),
        };
    }
}

/// <summary>Solucao como entra na nota: nome, descricao e camadas.</summary>
internal sealed record NotaSolucao(string Nome, string Descricao, IReadOnlyList<PavCamada> Camadas);

/// <summary>Trecho como entra na nota. <paramref name="Faixa"/> 0 = area fora das faixas, com o codigo em <paramref name="AreaCodigo"/>.</summary>
internal sealed record NotaTrecho(int Id, int Faixa, string AreaCodigo, double Inicio, double Fim, double Area, string Solucao, string Limite);

/// <summary>Linha da nota de servico, ja calculada.</summary>
internal sealed record NotaLinha(NotaTrecho Trecho, string Alvo, double Extensao, double Largura, string Descricao);

/// <summary>Quantidade de uma camada de uma solucao (ou o total de um material quando <paramref name="Solucao"/> e vazio).</summary>
internal sealed record NotaQuantidade(string Solucao, string Material, double Espessura, double Area, double Volume);

/// <summary>
/// Nota de servico das solucoes de pavimentacao: trechos em ordem de faixa e estaca, com extensao, area e largura media,
/// e as quantidades por solucao e camada (volume = area x espessura). Logica pura: o painel mostra, a planilha exporta.
/// </summary>
internal sealed class NotaServico
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public string Titulo { get; }
    public string Subtitulo { get; }
    public IReadOnlyList<NotaSolucao> Solucoes { get; }
    public IReadOnlyList<NotaLinha> Linhas { get; }
    /// <summary>Uma linha por camada das solucoes com trecho (solucao sem camada: uma linha so com a area).</summary>
    public IReadOnlyList<NotaQuantidade> Quantidades { get; }
    /// <summary>Total por material, somando as solucoes.</summary>
    public IReadOnlyList<NotaQuantidade> Materiais { get; }
    public double Extensao { get; }
    public double Area { get; }

    public NotaServico(string titulo, string subtitulo, IEnumerable<NotaSolucao> solucoes, IEnumerable<NotaTrecho> trechos)
    {
        Titulo = titulo;
        Subtitulo = subtitulo;
        Solucoes = solucoes.ToList();
        // a nota trabalha com duas casas, como aparece na tela e na planilha
        Linhas = trechos
            .Select(t => t with { Inicio = Math.Round(t.Inicio, 2), Fim = Math.Round(t.Fim, 2), Area = Math.Round(t.Area, 2) })
            .OrderBy(t => t.Faixa > 0 ? 0 : 1).ThenBy(t => t.Faixa).ThenBy(t => NumeroDoCodigo(t.AreaCodigo)).ThenBy(t => t.AreaCodigo, StringComparer.Ordinal)
            .ThenBy(t => t.Inicio).ThenBy(t => t.Id)
            .Select(t =>
            {
                double ext = t.Fim - t.Inicio;
                return new NotaLinha(t, t.Faixa > 0 ? t.Faixa.ToString(Br) : t.AreaCodigo, ext, ext > 1e-9 ? t.Area / ext : 0, Solucao(t.Solucao)?.Descricao ?? "");
            })
            .ToList();
        Extensao = Linhas.Sum(l => l.Extensao);
        Area = Linhas.Sum(l => l.Trecho.Area);

        var quantidades = new List<NotaQuantidade>();
        foreach (NotaSolucao s in Solucoes)
        {
            double area = AreaDa(s.Nome);
            if (!Linhas.Any(l => Mesma(l.Trecho.Solucao, s.Nome))) continue;
            if (s.Camadas.Count == 0) quantidades.Add(new NotaQuantidade(s.Nome, "", 0, area, 0));
            foreach (PavCamada c in s.Camadas) quantidades.Add(new NotaQuantidade(s.Nome, c.Material, c.Espessura, area, area * c.Espessura / 100.0));
        }
        Quantidades = quantidades;
        Materiais = quantidades.Where(q => q.Material.Length > 0)
            .GroupBy(q => q.Material, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new NotaQuantidade("", g.First().Material, 0, g.Sum(q => q.Area), g.Sum(q => q.Volume)))
            .ToList();
    }

    public NotaSolucao? Solucao(string nome) => Solucoes.FirstOrDefault(s => Mesma(s.Nome, nome));

    public double AreaDa(string solucao) => Linhas.Where(l => Mesma(l.Trecho.Solucao, solucao)).Sum(l => l.Trecho.Area);

    internal static bool Mesma(string a, string b) => a.Equals(b, StringComparison.CurrentCultureIgnoreCase);

    private static int NumeroDoCodigo(string codigo)
    {
        string d = new(codigo.Where(char.IsDigit).ToArray());
        return int.TryParse(d, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : int.MaxValue;
    }

    /// <summary>Texto de estaca de 20 m: "27+15,40". O mesmo que a formula da planilha escreve.</summary>
    public static string Estaca(double s)
    {
        s = Math.Round(s, 2);
        int e = (int)Math.Floor(s / 20.0 + 1e-9);
        return e.ToString(Br) + "+" + (s - 20.0 * e).ToString("00.00", Br);
    }

    public static readonly string[] ColunasNota =
    {
        "Faixa", "Estaca inicial", "Estaca final", "Extensão (m)", "Solução", "Descrição da solução", "Limite", "Início (m)", "Fim (m)", "Área (m²)", "Largura média (m)",
    };

    public static readonly string[] ColunasQuantidade = { "Solução", "Camada", "Espessura (cm)", "Área (m²)", "Volume (m³)" };

    /// <summary>
    /// As duas tabelas em texto separado por tabulacao, com virgula decimal: cola direto no Excel em portugues.
    /// Mesmas colunas e mesma ordem da planilha exportada, so com os valores.
    /// </summary>
    public string Tsv()
    {
        static string N(double v, string f = "0.00") => v.ToString(f, Br);
        var sb = new StringBuilder();
        sb.AppendLine(string.Join("\t", ColunasNota));
        foreach (NotaLinha l in Linhas)
            sb.AppendLine(string.Join("\t", l.Alvo, Estaca(l.Trecho.Inicio), Estaca(l.Trecho.Fim), N(l.Extensao), l.Trecho.Solucao, Limpo(l.Descricao), l.Trecho.Limite,
                N(l.Trecho.Inicio), N(l.Trecho.Fim), N(l.Trecho.Area), N(l.Largura)));
        sb.AppendLine(string.Join("\t", "Total", "", "", N(Extensao), "", "", "", "", "", N(Area), ""));
        sb.AppendLine();
        sb.AppendLine(string.Join("\t", ColunasQuantidade));
        foreach (NotaQuantidade q in Quantidades)
            sb.AppendLine(string.Join("\t", q.Solucao, q.Material, q.Espessura > 0 ? N(q.Espessura, "0.##") : "", N(q.Area), q.Espessura > 0 ? N(q.Volume) : ""));
        foreach (NotaQuantidade q in Materiais)
            sb.AppendLine(string.Join("\t", "Total", q.Material, "", N(q.Area), q.Volume > 0 ? N(q.Volume) : ""));
        return sb.ToString();
    }

    private static string Limpo(string t) => t.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
