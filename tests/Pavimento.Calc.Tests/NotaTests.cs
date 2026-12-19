using System.IO.Compression;
using System.Xml.Linq;

using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

public class NotaTests
{
    private static NotaSolucao S(string nome, string descricao) => new(nome, descricao, PavCamada.Padrao(nome));

    /// <summary>Nota pequena com faixas, uma area a parte, solucao sem camadas e solucao sem trecho.</summary>
    internal static NotaServico Exemplo() => new("Nota de serviço - Soluções de pavimentação", "teste.dwg - Alignment EIXO",
        new[]
        {
            S("A", "Fresagem descontínua 5 cm + CBUQ 5 cm"),
            S("B", "Fresagem contínua 5 cm + CBUQ 5 cm"),
            S("Tipo 1", "Reforço: fresagem 13 cm + regularização & base + CBUQ 13 cm"),
            S("PED", "Pavimento de concreto <placas>"),
            S("Implantação", "Pavimento novo"),
        },
        new[]
        {
            new NotaTrecho(3, 2, "", 100, 180, 280.0, "B", "Faixa inteira"),
            new NotaTrecho(1, 1, "", 555.4, 584.0, 100.1, "A", "Faixa inteira"),
            new NotaTrecho(2, 1, "", 0, 100, 350.0, "Tipo 1", "Faixa inteira"),
            new NotaTrecho(4, 0, "A10", 40, 59.999, 61.5, "A", "Faixa inteira"),
            new NotaTrecho(5, 0, "A2", 300, 312.345, 33.126, "Implantação", "Alargamento"),
            new NotaTrecho(6, 3, "", 19.996, 205.5, 500, "A", "Alargamento"),
        });

    [Fact]
    public void OrdenaPorFaixaEEstacaECalculaLarguraETotais()
    {
        NotaServico n = Exemplo();
        Assert.Equal(new[] { 2, 1, 3, 6, 5, 4 }, n.Linhas.Select(l => l.Trecho.Id));
        Assert.Equal(new[] { "1", "1", "2", "3", "A2", "A10" }, n.Linhas.Select(l => l.Alvo));
        NotaLinha l1 = n.Linhas[1];
        Assert.Equal(28.6, l1.Extensao, 6);
        Assert.Equal(3.5, l1.Largura, 6);
        Assert.Equal(100 + 28.6 + 80 + 185.5 + 12.35 + 20, n.Extensao, 6);
        Assert.Equal(350 + 100.1 + 280 + 500 + 33.13 + 61.5, n.Area, 6);
    }

    [Fact]
    public void QuantidadesPorSolucaoECamada()
    {
        NotaServico n = Exemplo();
        // A: 100,1 + 500 + 61,5 = 661,6 m2; duas camadas de 5 cm
        var a = n.Quantidades.Where(q => q.Solucao == "A").ToList();
        Assert.Equal(new[] { "Fresagem descontínua", "CBUQ" }, a.Select(q => q.Material));
        Assert.All(a, q => { Assert.Equal(661.6, q.Area, 6); Assert.Equal(33.08, q.Volume, 6); });
        // Tipo 1: regularizacao sem espessura = so area
        NotaQuantidade reg = n.Quantidades.Single(q => q.Solucao == "Tipo 1" && q.Material.StartsWith("Regular"));
        Assert.Equal(350, reg.Area, 6);
        Assert.Equal(0, reg.Volume, 6);
        Assert.Equal(350 * 0.08, n.Quantidades.Single(q => q.Solucao == "Tipo 1" && q.Material == "CBUQ binder").Volume, 6);
        // solucao sem camada cadastrada entra com a area; solucao sem trecho nao entra
        Assert.Equal(33.13, n.Quantidades.Single(q => q.Solucao == "Implantação").Area, 6);
        Assert.DoesNotContain(n.Quantidades, q => q.Solucao == "PED");
        // CBUQ soma A e B
        Assert.Equal((661.6 + 280) * 0.05, n.Materiais.Single(m => m.Material == "CBUQ").Volume, 6);
    }

    [Fact]
    public void EstacaEscreveComoNoProjeto()
    {
        Assert.Equal("27+15,40", NotaServico.Estaca(555.4));
        Assert.Equal("0+00,00", NotaServico.Estaca(0));
        Assert.Equal("1+00,00", NotaServico.Estaca(19.996));
        Assert.Equal("2+19,99", NotaServico.Estaca(59.99));
    }

    [Fact]
    public void TsvTemAsDuasTabelasComVirgulaDecimal()
    {
        string[] linhas = Exemplo().Tsv().Split('\n').Select(x => x.TrimEnd('\r')).ToArray();
        Assert.Equal(string.Join("\t", NotaServico.ColunasNota), linhas[0]);
        Assert.Equal("1\t0+00,00\t5+00,00\t100,00\tTipo 1\tReforço: fresagem 13 cm + regularização & base + CBUQ 13 cm\tFaixa inteira\t0,00\t100,00\t350,00\t3,50", linhas[1]);
        Assert.StartsWith("Total\t\t\t426,45\t", linhas[7]);
        Assert.Equal(string.Join("\t", NotaServico.ColunasQuantidade), linhas[9]);
        Assert.Contains("A\tCBUQ\t5\t661,60\t33,08", linhas);
        Assert.Contains("Total\tCBUQ\t\t941,60\t47,08", linhas);
    }

    [Fact]
    public void XlsxTemFormulasEValoresJaCalculados()
    {
        NotaServico n = Exemplo();
        using var ms = new MemoryStream();
        NotaXlsx.Gravar(ms, n);
        // PAVIMENTO_XLSX=<caminho>: guarda o arquivo para abrir no Excel / LibreOffice
        string? destino = Environment.GetEnvironmentVariable("PAVIMENTO_XLSX");
        if (!string.IsNullOrWhiteSpace(destino)) File.WriteAllBytes(destino, ms.ToArray());

        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
        XNamespace x = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XDocument Xml(string parte)
        {
            using Stream s = zip.GetEntry(parte)!.Open();
            return XDocument.Load(s);
        }

        // todas as partes sao XML valido (descricoes com & e < nao quebram o arquivo)
        foreach (ZipArchiveEntry e in zip.Entries) { using Stream s = e.Open(); XDocument.Load(s); }

        XDocument livro = Xml("xl/workbook.xml");
        Assert.Equal(new[] { NotaXlsx.AbaNota, NotaXlsx.AbaQuantidades, NotaXlsx.AbaResumo, NotaXlsx.AbaSolucoes },
            livro.Descendants(x + "sheet").Select(s => s.Attribute("name")!.Value));

        XDocument nota = Xml("xl/worksheets/sheet1.xml");
        XElement Cel(XDocument d, string r) => d.Descendants(x + "c").Single(c => c.Attribute("r")!.Value == r);
        string F(XDocument d, string r) => Cel(d, r).Element(x + "f")!.Value;
        string V(XDocument d, string r) => Cel(d, r).Element(x + "v")!.Value;

        // linha 7 = faixa 1, 27+15,40 a 29+04,00
        Assert.Equal("1", V(nota, "A7"));
        Assert.Equal(NotaXlsx.FormulaEstaca("H7"), F(nota, "B7"));
        Assert.Equal("27+15,40", V(nota, "B7"));
        Assert.Equal("29+04,00", V(nota, "C7"));
        Assert.Equal("I7-H7", F(nota, "D7"));
        Assert.Equal(28.6, double.Parse(V(nota, "D7"), System.Globalization.CultureInfo.InvariantCulture), 6);
        Assert.Equal("IF(D7>0,J7/D7,0)", F(nota, "K7"));
        Assert.Equal("555.4", V(nota, "H7"));
        Assert.Contains("VLOOKUP(E7,'Soluções'!$A$4:$B$8,2,FALSE)", F(nota, "F7"));
        // total com SUBTOTAL (acompanha o filtro) logo abaixo da ultima linha
        Assert.Equal("SUBTOTAL(109,D6:D11)", F(nota, "D12"));
        Assert.Equal("SUBTOTAL(109,J6:J11)", F(nota, "J12"));
        Assert.Equal("A5:K11", nota.Descendants(x + "autoFilter").Single().Attribute("ref")!.Value);

        XDocument quant = Xml("xl/worksheets/sheet2.xml");
        Assert.Equal("SUMIFS('Nota de serviço'!$J$6:$J$12,'Nota de serviço'!$E$6:$E$12,$A4)", F(quant, "D4"));
        Assert.Equal("D4*C4/100", F(quant, "E4"));
        Assert.Equal(33.08, double.Parse(V(quant, "E4"), System.Globalization.CultureInfo.InvariantCulture), 6);

        XDocument resumo = Xml("xl/worksheets/sheet3.xml");
        Assert.Equal("SUMIFS('Nota de serviço'!$D$6:$D$12,'Nota de serviço'!$A$6:$A$12,B$4,'Nota de serviço'!$E$6:$E$12,$A5)", F(resumo, "B5"));
    }

    [Fact]
    public void CamadasPadraoSaoAsDaNotaDeReferencia()
    {
        Assert.Equal("Fresagem descontínua 5 + CBUQ 5", PavCamada.Resumo(PavCamada.Padrao("A")));
        Assert.Equal("Fresagem 14 + Regularização da base + CBUQ binder 9 + CBUQ capa 5", PavCamada.Resumo(PavCamada.Padrao("tipo 2")));
        Assert.Empty(PavCamada.Padrao("PED"));
        Assert.Empty(PavCamada.Padrao("Implantação"));
    }
}
