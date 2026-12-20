using System.IO.Compression;
using System.Text;

using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>Importacao da nota de servico: leitor de .xlsx, tabela da nota e conferencia com as faixas do desenho.</summary>
public class NotaImportTests
{
    private readonly ITestOutputHelper _out;
    public NotaImportTests(ITestOutputHelper o) => _out = o;

    // planilha minima no formato de projeto: textos compartilhados, estaca digitada como texto, metros em numero,
    // extensao por formula sem valor gravado (arquivo que nunca passou pelo Excel)
    private static MemoryStream Planilha(params string[][] linhas)
    {
        var textos = new List<string>();
        int T(string t) { int i = textos.IndexOf(t); if (i < 0) { textos.Add(t); i = textos.Count - 1; } return i; }
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (int r = 0; r < linhas.Length; r++)
        {
            sb.Append("<row r=\"").Append(r + 1).Append("\">");
            for (int c = 0; c < linhas[r].Length; c++)
            {
                string v = linhas[r][c];
                if (v.Length == 0) continue;
                string rf = (char)('A' + c) + (r + 1).ToString();
                if (v.StartsWith('=')) sb.Append($"<c r=\"{rf}\"><f>{v[1..]}</f></c>");
                else if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
                    sb.Append($"<c r=\"{rf}\"><v>{v}</v></c>");
                else sb.Append($"<c r=\"{rf}\" t=\"s\"><v>{T(v)}</v></c>");
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        var ss = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        foreach (string t in textos) ss.Append("<si><t>").Append(System.Security.SecurityElement.Escape(t)).Append("</t></si>");
        ss.Append("</sst>");
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void P(string nome, string xml) { using var w = new StreamWriter(zip.CreateEntry(nome).Open(), new UTF8Encoding(false)); w.Write(xml); }
            P("xl/workbook.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Nota de serviço\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            P("xl/_rels/workbook.xml.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            P("xl/sharedStrings.xml", ss.ToString());
            P("xl/worksheets/sheet1.xml", sb.ToString());
        }
        ms.Position = 0;
        return ms;
    }

    private static readonly string[] Cab = { "Faixa", "Estaca inicial", "Estaca final", "Extensão (m)", "Solução", "Descrição da solução", "Pista / posição", "Início (m)", "Fim (m)", "Segmento(s)" };

    [Fact]
    public void LeATabelaDaPlanilhaDeProjeto()
    {
        using MemoryStream ms = Planilha(
            new[] { "NOTA DE SERVIÇO – SOLUÇÕES DE PAVIMENTAÇÃO" },
            new[] { "Estaqueamento no eixo (estacas de 20 m)" },
            Array.Empty<string>(),
            Array.Empty<string>(),
            Cab,
            new[] { "1", "3+5,00", "8+12,50", "=I6-H6", "D", "Reconstrução parcial", "PE", "65", "172.5", "PE-01" },
            new[] { "1", "8+12,50", "9+12,50", "=I7-H7", "PED", "Concreto armado", "PE", "172.5", "192.5", "PED" },
            new[] { "2", "3+5,00", "20+0,00", "=I8-H8", "Tipo 1", "Reforço Tipo 1", "PE", "65", "400", "PE-01" },
            new[] { "3", "", "", "", "A", "", "PD", "", "", "" },
            new[] { "", "1+0,00", "2+0,00", "", "A", "", "", "20", "40", "" },
            new[] { "4", "5+0,00", "5+0,00", "", "B", "", "", "100", "100", "" },
            new[] { "Total", "", "", "=SUM(D6:D11)" },
            new[] { "9", "1+0,00", "2+0,00", "", "A" });
        List<XlsxFolha> folhas = XlsxLeitor.Ler(ms);
        Assert.Single(folhas);
        Assert.Equal("Nota de serviço", folhas[0].Nome);
        NotaLida nota = NotaImport.DaFolha(folhas[0])!;
        Assert.Equal(3, nota.Linhas.Count);
        Assert.Equal(new[] { 6, 7, 8 }, nota.Linhas.Select(l => l.Linha));
        NotaLinhaLida a = nota.Linhas[0];
        Assert.Equal("1", a.Alvo); Assert.Equal(65, a.Inicio, 6); Assert.Equal(172.5, a.Fim, 6);
        Assert.Equal("D", a.Solucao); Assert.Equal("Reconstrução parcial", a.Descricao); Assert.Equal(NotaImport.Inteira, a.Modo);
        Assert.Equal("Tipo 1", nota.Linhas[2].Solucao);
        Assert.Equal(new[] { 9, 10, 11 }, nota.Recusadas.Select(r => r.Linha));
        Assert.Contains("Estaca", nota.Recusadas[0].Motivo);
        Assert.Contains("faixa", nota.Recusadas[1].Motivo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mesma estaca", nota.Recusadas[2].Motivo);
    }

    [Fact]
    public void EstacaDigitadaValeMaisQueOsMetros()
    {
        // quem edita a planilha de projeto muda o texto da estaca; os metros ao lado podem ficar antigos
        using MemoryStream ms = Planilha(Cab, new[] { "1", "3+5,00", "8+12,50", "", "D", "", "", "60", "170" });
        NotaLida nota = NotaImport.DaFolha(XlsxLeitor.Ler(ms)[0])!;
        Assert.Equal(65, nota.Linhas[0].Inicio, 6); Assert.Equal(172.5, nota.Linhas[0].Fim, 6);
        // sem as colunas de estaca, valem os metros
        using MemoryStream m2 = Planilha(new[] { "Faixa", "Solução", "Início (m)", "Fim (m)", "Limite" }, new[] { "2", "A", "60", "170", "Alargamento" });
        NotaLida n2 = NotaImport.DaFolha(XlsxLeitor.Ler(m2)[0])!;
        Assert.Equal(60, n2.Linhas[0].Inicio, 6); Assert.Equal(NotaImport.Fatia, n2.Linhas[0].Modo);
        // aba sem a tabela
        using MemoryStream m3 = Planilha(new[] { "Solução", "Camada" }, new[] { "A", "CBUQ" });
        Assert.Null(NotaImport.DaFolha(XlsxLeitor.Ler(m3)[0]));
    }

    [Fact]
    public void LeAPlanilhaQueOPainelExporta()
    {
        var solucoes = new[] { new NotaSolucao("A", "Fresagem + CBUQ", PavCamada.Padrao("A")), new NotaSolucao("Implantação", "Pavimento novo", new List<PavCamada>()) };
        var trechos = new[]
        {
            new NotaTrecho(1, 1, "", 65, 172.5, 350.25, "A", "Faixa inteira"),
            new NotaTrecho(2, 2, "", 555.4, 604.91, 80.5, "Implantação", "Alargamento"),
            new NotaTrecho(3, 0, "A6", 571.2, 602.6, 114.2, "Implantação", "Alargamento"),
        };
        using var ms = new MemoryStream();
        NotaXlsx.Gravar(ms, new NotaServico("Nota", "teste", solucoes, trechos));
        ms.Position = 0;
        NotaLida? nota = XlsxLeitor.Ler(ms).Select(NotaImport.DaFolha).FirstOrDefault(n => n != null);
        Assert.NotNull(nota);
        foreach (NotaLinhaLida l in nota!.Linhas) _out.WriteLine($"{l.Linha}: {l.Alvo} {l.Inicio:0.00}-{l.Fim:0.00} {l.Solucao} {l.Modo}");
        Assert.Empty(nota.Recusadas);
        Assert.Equal(3, nota.Linhas.Count);
        Assert.Equal(new[] { "1", "2", "A6" }, nota.Linhas.Select(l => l.Alvo));
        Assert.Equal(555.4, nota.Linhas[1].Inicio, 2); Assert.Equal(604.91, nota.Linhas[1].Fim, 2);
        Assert.Equal(new[] { NotaImport.Inteira, NotaImport.Fatia, NotaImport.Fatia }, nota.Linhas.Select(l => l.Modo));
        Assert.Equal("Implantação", nota.Linhas[2].Solucao);
    }

    [Fact]
    public void ConfereAsLinhasComAsFaixasDoDesenho()
    {
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        (double de, double ate) = m.ExtensaoDaFaixa(1)!.Value;
        AreaAParte area = m.Areas.First(a => a.UnidaAFaixa == 0);
        var nota = new NotaLida { Aba = "t" };
        void L(int linha, string alvo, double a, double b, string sol, string modo = NotaImport.Inteira) => nota.Linhas.Add(new NotaLinhaLida(linha, alvo, a, b, sol, "", modo));
        L(6, "1", 0, 200, "D");                       // comeca antes da via: cortada
        L(7, "1", 200, 220, "PED");                   // inteira
        L(8, "1", 220, 3000, "D");                    // passa do fim: cortada
        L(9, "1", 3000, 3100, "A");                   // fora da via
        L(10, "9", 100, 200, "A");                    // faixa que nao existe
        L(11, "2", 300, 400, "A");                    // em cima de trecho ja lancado
        L(12, "2", 300, 400, "Implantação", NotaImport.Fatia); // limite diferente do trecho existente: nao e sobreposicao
        L(13, "1", 190, 210, "B");                    // em cima das linhas 6 e 7 da propria planilha
        L(14, area.Codigo.ToLowerInvariant(), 0, 3000, "Implantação"); // area isolada inteira
        L(15, "A99", 0, 100, "A");
        var existentes = new[] { new TrechoExistente(42, 2, "", 350, 380, NotaImport.Inteira) };
        List<ItemImport> itens = NotaImport.Conferir(nota, m, existentes);
        foreach (ItemImport i in itens) _out.WriteLine($"{i.Origem.Linha}: {(i.Pode ? "entra" : "fora ")} F{i.Faixa} {i.Inicio:0.00}-{i.Fim:0.00} {i.Situacao}");
        ItemImport I(int linha) => itens.Single(i => i.Origem.Linha == linha);
        Assert.Equal(11, itens.Count);
        Assert.True(I(6).Pode); Assert.Equal(de, I(6).Inicio, 6); Assert.Equal(200, I(6).Fim, 6); Assert.StartsWith("Cortada: início em", I(6).Situacao);
        Assert.True(I(7).Pode); Assert.Equal("", I(7).Situacao);
        Assert.True(I(8).Pode); Assert.Equal(ate, I(8).Fim, 6); Assert.StartsWith("Cortada: fim em", I(8).Situacao);
        Assert.False(I(9).Pode); Assert.Equal("Fora da via deste desenho", I(9).Situacao);
        Assert.False(I(10).Pode); Assert.Contains("não existe", I(10).Situacao);
        // linha 11 (300 a 400) com o trecho 42 (350 a 380) no meio: entram os dois pedacos; o de 20 m vem desmarcado
        var p11 = itens.Where(i => i.Origem.Linha == 11).OrderBy(i => i.Inicio).ToList();
        Assert.Equal(2, p11.Count);
        Assert.Equal(300, p11[0].Inicio, 6); Assert.Equal(350, p11[0].Fim, 6); Assert.True(p11[0].Pode && p11[0].Marcar);
        Assert.Equal(380, p11[1].Inicio, 6); Assert.Equal(400, p11[1].Fim, 6); Assert.True(p11[1].Pode); Assert.False(p11[1].Marcar);
        Assert.Contains("sobre o trecho 42", p11[0].Situacao);
        Assert.False(I(13).Pode); Assert.Equal("Sobre a linha 6 da planilha, linha 7 da planilha", I(13).Situacao);
        Assert.True(I(14).Pode); Assert.Same(area, I(14).Area); Assert.Equal(0, I(14).Faixa);
        Assert.Equal(area.De, I(14).Inicio, 6); Assert.Equal(area.Ate, I(14).Fim, 6);
        Assert.False(I(15).Pode);
        // linha 12: Alargamento na faixa 2 entre 300 e 400 so entra se houver parte nova ali
        Assert.True(I(12).Pode || I(12).Situacao == "Sem alargamento neste trecho");

        // a via cresceu: a linha 11 ja tinha entrado cortada como trecho 42 (mesma solucao): os pedacos continuam o trecho
        var cont = NotaImport.Conferir(nota, m, new[] { new TrechoExistente(42, 2, "", 350, 380, NotaImport.Inteira, "a") })
            .Where(i => i.Origem.Linha == 11).OrderBy(i => i.Inicio).ToList();
        Assert.Equal(2, cont.Count);
        Assert.All(cont, i => { Assert.True(i.Pode && i.Marcar); Assert.Equal(42, i.Estende); Assert.Equal("Continua o trecho 42", i.Situacao); });
        // trecho que passa do comeco da linha (lancado a mao): nao e esticado
        Assert.All(NotaImport.Conferir(nota, m, new[] { new TrechoExistente(42, 2, "", 280, 380, NotaImport.Inteira, "A") })
            .Where(i => i.Origem.Linha == 11), i => Assert.Equal(0, i.Estende));
        // solucao diferente: nao e continuacao
        Assert.All(itens, i => Assert.Equal(0, i.Estende));
    }

    /// <summary>Planilha real (nao vai para o git): NOTA_XLSX=caminho dotnet test --filter PlanilhaReal</summary>
    [Fact]
    public void PlanilhaReal()
    {
        string? arq = Environment.GetEnvironmentVariable("NOTA_XLSX");
        if (string.IsNullOrWhiteSpace(arq) || !File.Exists(arq)) return;
        NotaLida nota = NotaImport.Ler(arq)!;
        _out.WriteLine($"aba {nota.Aba}: {nota.Linhas.Count} linhas, {nota.Recusadas.Count} recusadas");
        var e = WaldyrTests.Carregar();
        if (e == null) return;
        ModeloPavimento m = ModeloPavimento.Montar(e);
        foreach (ItemImport i in NotaImport.Conferir(nota, m, Array.Empty<TrechoExistente>()))
            _out.WriteLine($"{i.Origem.Linha}: {(i.Pode ? "entra" : "fora ")} F{i.Origem.Alvo} {NotaServico.Estaca(i.Inicio)} a {NotaServico.Estaca(i.Fim)} {i.Origem.Solucao} | {i.Situacao}");
    }
}
