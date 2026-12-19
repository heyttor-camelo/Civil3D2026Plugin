using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>
/// Grava a nota de servico em .xlsx COM FORMULAS (o que e calculado continua calculado no Excel):
///   "Nota de serviço"  trechos; estacas (texto 27+15,40) saem de Inicio/Fim em metros, Extensao = Fim - Inicio,
///                      Largura media = Area / Extensao, Descricao vem da aba Solucoes; total com SUBTOTAL (segue o filtro);
///   "Quantidades"      solucao x camada: Area por SUMIFS da nota, Volume = Area x Espessura / 100; total por material;
///   "Resumo"           extensao e area por solucao e faixa (SUMIFS);
///   "Soluções"         nome, descricao e camadas (lista suspensa da coluna Solucao da nota).
/// Cada formula leva tambem o valor ja calculado, para o arquivo abrir certo em qualquer leitor.
/// Sem dependencias externas (OpenXML minimo via ZipArchive), como o quadro de ruas.
/// </summary>
internal static class NotaXlsx
{
    public const string AbaNota = "Nota de serviço", AbaQuantidades = "Quantidades", AbaResumo = "Resumo", AbaSolucoes = "Soluções";
    /// <summary>Linha do cabecalho e primeira linha de dados da aba da nota (como na nota de servico de referencia).</summary>
    public const int LinhaCabecalho = 5, PrimeiraLinha = 6;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // estilos (indices do cellXfs)
    private const int Normal = 0, Titulo = 1, Obs = 2, Cab = 3, CabFaixa = 4, Txt = 5, Centro = 6, N2 = 7, Mil = 8, MilZero = 9, TotTxt = 10, TotMil = 11, Rotulo = 12;

    public static void Gravar(string caminho, NotaServico nota)
    {
        using var ms = new MemoryStream();
        Gravar(ms, nota);
        File.WriteAllBytes(caminho, ms.ToArray());
    }

    public static void Gravar(Stream saida, NotaServico nota)
    {
        if (nota.Linhas.Count == 0) throw new InvalidOperationException("Nota de serviço sem trechos.");
        int n = nota.Linhas.Count;
        int ultima = PrimeiraLinha + n - 1, total = ultima + 1;
        int solPrimeira = 4, solUltima = solPrimeira + Math.Max(1, nota.Solucoes.Count) - 1;
        string qn = "'" + AbaNota + "'!";
        string Faixa(string col) => $"{qn}${col}${PrimeiraLinha}:${col}${total}";

        // ---------------------------------------------------------------- Nota de servico
        var f1 = new Folha(AbaNota) { Congelar = LinhaCabecalho, Filtro = $"A{LinhaCabecalho}:K{ultima}" };
        f1.Larguras(8, 14, 14, 13, 13, 62, 14, 11, 11, 12, 14);
        f1.T(1, 1, nota.Titulo, Titulo);
        f1.T(2, 1, nota.Subtitulo, Obs);
        f1.T(3, 1, "Estacas de 20 m. Extensão = Fim - Início. Largura média = Área / Extensão. Volume = Área x Espessura, na aba Quantidades.", Obs);
        for (int c = 0; c < NotaServico.ColunasNota.Length; c++) f1.T(LinhaCabecalho, c + 1, NotaServico.ColunasNota[c], Cab);
        f1.Altura(LinhaCabecalho, 30);
        for (int i = 0; i < n; i++)
        {
            NotaLinha l = nota.Linhas[i];
            int r = PrimeiraLinha + i;
            if (l.Trecho.Faixa > 0) f1.N(r, 1, l.Trecho.Faixa, Centro); else f1.T(r, 1, l.Alvo, Centro);
            f1.FT(r, 2, FormulaEstaca("H" + r), NotaServico.Estaca(l.Trecho.Inicio), Centro);
            f1.FT(r, 3, FormulaEstaca("I" + r), NotaServico.Estaca(l.Trecho.Fim), Centro);
            f1.F(r, 4, $"I{r}-H{r}", Math.Round(l.Trecho.Fim, 2) - Math.Round(l.Trecho.Inicio, 2), N2);
            f1.T(r, 5, l.Trecho.Solucao, Centro);
            f1.FT(r, 6, $"IFERROR(VLOOKUP(E{r},'{AbaSolucoes}'!$A${solPrimeira}:$B${solUltima},2,FALSE),\"\")", l.Descricao, Txt);
            f1.T(r, 7, l.Trecho.Limite, Txt);
            f1.N(r, 8, Math.Round(l.Trecho.Inicio, 2), N2);
            f1.N(r, 9, Math.Round(l.Trecho.Fim, 2), N2);
            f1.N(r, 10, Math.Round(l.Trecho.Area, 2), Mil);
            f1.F(r, 11, $"IF(D{r}>0,J{r}/D{r},0)", l.Largura, N2);
        }
        f1.T(total, 1, "Total", TotTxt);
        for (int c = 2; c <= 11; c++) f1.T(total, c, "", TotTxt);
        f1.F(total, 4, $"SUBTOTAL(109,D{PrimeiraLinha}:D{ultima})", nota.Extensao, TotMil);
        f1.F(total, 10, $"SUBTOTAL(109,J{PrimeiraLinha}:J{ultima})", nota.Linhas.Sum(l => Math.Round(l.Trecho.Area, 2)), TotMil);
        f1.Validacao = ($"E{PrimeiraLinha}:E{ultima}", $"'{AbaSolucoes}'!$A${solPrimeira}:$A${solUltima}");

        // ---------------------------------------------------------------- Solucoes
        var f4 = new Folha(AbaSolucoes);
        f4.Larguras(14, 90, 60);
        f4.T(1, 1, "Soluções", Titulo);
        f4.T(3, 1, "Solução", Cab); f4.T(3, 2, "Descrição", Cab); f4.T(3, 3, "Camadas (cm)", Cab);
        for (int i = 0; i < nota.Solucoes.Count; i++)
        {
            NotaSolucao s = nota.Solucoes[i];
            f4.T(solPrimeira + i, 1, s.Nome, Centro);
            f4.T(solPrimeira + i, 2, s.Descricao, Txt);
            f4.T(solPrimeira + i, 3, PavCamada.Resumo(s.Camadas), Txt);
        }

        // ---------------------------------------------------------------- Quantidades
        var f2 = new Folha(AbaQuantidades) { Congelar = 3 };
        f2.Larguras(14, 30, 15, 13, 13, 3, 30, 13, 13);
        f2.T(1, 1, "Quantidades por solução e camada", Titulo);
        for (int c = 0; c < NotaServico.ColunasQuantidade.Length; c++) f2.T(3, c + 1, NotaServico.ColunasQuantidade[c], Cab);
        var linhasQ = new List<(string Solucao, PavCamada? Camada)>();
        foreach (NotaSolucao s in nota.Solucoes)
        {
            if (s.Camadas.Count == 0) linhasQ.Add((s.Nome, null));
            foreach (PavCamada c in s.Camadas) linhasQ.Add((s.Nome, c));
        }
        int q1 = 4, q2 = q1 + Math.Max(1, linhasQ.Count) - 1;
        for (int i = 0; i < linhasQ.Count; i++)
        {
            var (sol, cam) = linhasQ[i];
            int r = q1 + i;
            double area = nota.Linhas.Where(l => NotaServico.Mesma(l.Trecho.Solucao, sol)).Sum(l => Math.Round(l.Trecho.Area, 2));
            f2.T(r, 1, sol, Centro);
            f2.T(r, 2, cam?.Material ?? "", Txt);
            if (cam is { Espessura: > 0 }) f2.N(r, 3, cam.Espessura, Centro); else f2.T(r, 3, "", Centro);
            f2.F(r, 4, $"SUMIFS({Faixa("J")},{Faixa("E")},$A{r})", area, MilZero);
            f2.F(r, 5, $"D{r}*C{r}/100", area * (cam?.Espessura ?? 0) / 100.0, MilZero);
        }
        f2.T(3, 7, "Material", Cab); f2.T(3, 8, "Área (m²)", Cab); f2.T(3, 9, "Volume (m³)", Cab);
        var materiais = linhasQ.Where(x => x.Camada != null && x.Camada.Material.Trim().Length > 0)
            .Select(x => x.Camada!.Material).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = 0; i < materiais.Count; i++)
        {
            int r = q1 + i;
            f2.T(r, 7, materiais[i], Txt);
            f2.F(r, 8, $"SUMIFS($D${q1}:$D${q2},$B${q1}:$B${q2},$G{r})", Soma(linhasQ, materiais[i], nota, volume: false), MilZero);
            f2.F(r, 9, $"SUMIFS($E${q1}:$E${q2},$B${q1}:$B${q2},$G{r})", Soma(linhasQ, materiais[i], nota, volume: true), MilZero);
        }

        // ---------------------------------------------------------------- Resumo
        var f3 = new Folha(AbaResumo);
        var faixas = nota.Linhas.Where(l => l.Trecho.Faixa > 0).Select(l => l.Trecho.Faixa).Distinct().OrderBy(x => x).ToList();
        bool temAreas = nota.Linhas.Any(l => l.Trecho.Faixa <= 0);
        int colAreas = temAreas ? 2 + faixas.Count : 0, colTotal = 2 + faixas.Count + (temAreas ? 1 : 0);
        f3.Larguras(new[] { 14.0 }.Concat(Enumerable.Repeat(12.0, colTotal - 1)).ToArray());
        f3.T(1, 1, "Resumo por solução e faixa", Titulo);
        int linha = 3;
        foreach (var (rotulo, coluna, valor) in new (string, string, Func<NotaLinha, double>)[]
        {
            ("Extensão (m)", "D", l => Math.Round(l.Trecho.Fim, 2) - Math.Round(l.Trecho.Inicio, 2)),
            ("Área (m²)", "J", l => Math.Round(l.Trecho.Area, 2)),
        })
        {
            f3.T(linha, 1, rotulo, Rotulo);
            int cab = linha + 1, r1 = cab + 1, r2 = r1 + Math.Max(1, nota.Solucoes.Count) - 1, tot = r2 + 1;
            f3.T(cab, 1, "Solução", Cab);
            for (int i = 0; i < faixas.Count; i++) f3.N(cab, 2 + i, faixas[i], CabFaixa);
            if (temAreas) f3.T(cab, colAreas, "Áreas", Cab);
            f3.T(cab, colTotal, "Total", Cab);
            for (int k = 0; k < nota.Solucoes.Count; k++)
            {
                string sol = nota.Solucoes[k].Nome;
                int r = r1 + k;
                var daSolucao = nota.Linhas.Where(l => NotaServico.Mesma(l.Trecho.Solucao, sol)).ToList();
                f3.T(r, 1, sol, Centro);
                for (int i = 0; i < faixas.Count; i++)
                    f3.F(r, 2 + i, $"SUMIFS({Faixa(coluna)},{Faixa("A")},{Col(2 + i)}${cab},{Faixa("E")},$A{r})",
                        daSolucao.Where(l => l.Trecho.Faixa == faixas[i]).Sum(valor), MilZero);
                if (temAreas)
                    f3.F(r, colAreas, $"SUMIFS({Faixa(coluna)},{Faixa("A")},\"A*\",{Faixa("E")},$A{r})", daSolucao.Where(l => l.Trecho.Faixa <= 0).Sum(valor), MilZero);
                f3.F(r, colTotal, $"SUM(B{r}:{Col(colTotal - 1)}{r})", daSolucao.Sum(valor), MilZero);
            }
            f3.T(tot, 1, "Total", TotTxt);
            for (int c = 2; c <= colTotal; c++)
            {
                int cc = c;
                double v = c == colTotal ? nota.Linhas.Sum(valor)
                    : temAreas && c == colAreas ? nota.Linhas.Where(l => l.Trecho.Faixa <= 0).Sum(valor)
                    : nota.Linhas.Where(l => l.Trecho.Faixa == faixas[cc - 2]).Sum(valor);
                f3.F(tot, c, $"SUM({Col(c)}{r1}:{Col(c)}{r2})", v, TotMil);
            }
            linha = tot + 2;
        }

        Pacote(saida, new[] { f1, f2, f3, f4 }, $"'{AbaNota}'!$A${LinhaCabecalho}:$K${ultima}");
    }

    private static double Soma(List<(string Solucao, PavCamada? Camada)> linhas, string material, NotaServico nota, bool volume)
    {
        double soma = 0;
        foreach (var (sol, cam) in linhas)
        {
            if (cam == null || !NotaServico.Mesma(cam.Material, material)) continue;
            double area = nota.Linhas.Where(l => NotaServico.Mesma(l.Trecho.Solucao, sol)).Sum(l => Math.Round(l.Trecho.Area, 2));
            soma += volume ? area * cam.Espessura / 100.0 : area;
        }
        return soma;
    }

    /// <summary>
    /// Texto da estaca (27+15,40) a partir da celula com a distancia em metros. FIXED escreve o decimal no idioma do Excel
    /// (virgula em portugues); TEXT nao serve aqui porque o codigo de formato muda com o idioma.
    /// </summary>
    internal static string FormulaEstaca(string celula)
    {
        string s = $"ROUND({celula},2)";
        return $"INT({s}/20)&\"+\"&IF(MOD({s},20)<10,\"0\",\"\")&FIXED(MOD({s},20),2,TRUE)";
    }

    internal static string Col(int c)
    {
        string s = "";
        while (c > 0) { int r = (c - 1) % 26; s = (char)('A' + r) + s; c = (c - 1) / 26; }
        return s;
    }

    // =====================================================================  OpenXML minimo

    private sealed class Cel
    {
        public string? Texto;
        public double? Numero;
        public string? Formula;
        public int Estilo;
    }

    private sealed class Folha
    {
        public string Nome { get; }
        public int Congelar { get; init; }
        public string? Filtro { get; init; }
        public (string Celulas, string Lista)? Validacao { get; set; }
        private readonly SortedDictionary<int, SortedDictionary<int, Cel>> _linhas = new();
        private readonly Dictionary<int, double> _alturas = new();
        private double[] _larguras = Array.Empty<double>();

        public Folha(string nome) => Nome = nome;

        public void Larguras(params double[] larguras) => _larguras = larguras;
        public void Altura(int linha, double pontos) => _alturas[linha] = pontos;

        private Cel C(int r, int c, int estilo)
        {
            if (!_linhas.TryGetValue(r, out var cols)) _linhas[r] = cols = new SortedDictionary<int, Cel>();
            var cel = new Cel { Estilo = estilo };
            cols[c] = cel;
            return cel;
        }

        public void T(int r, int c, string texto, int estilo) => C(r, c, estilo).Texto = texto;
        public void N(int r, int c, double valor, int estilo) => C(r, c, estilo).Numero = valor;
        /// <summary>Formula numerica, com o valor ja calculado.</summary>
        public void F(int r, int c, string formula, double valor, int estilo) { Cel x = C(r, c, estilo); x.Formula = formula; x.Numero = valor; }
        /// <summary>Formula de texto, com o texto ja calculado.</summary>
        public void FT(int r, int c, string formula, string texto, int estilo) { Cel x = C(r, c, estilo); x.Formula = formula; x.Texto = texto; }

        public string Xml()
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>")
              .Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">")
              .Append("<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>")
              .Append("<sheetViews><sheetView workbookViewId=\"0\">");
            if (Congelar > 0)
                sb.Append("<pane ySplit=\"").Append(Congelar).Append("\" topLeftCell=\"A").Append(Congelar + 1)
                  .Append("\" activePane=\"bottomLeft\" state=\"frozen\"/><selection pane=\"bottomLeft\"/>");
            sb.Append("</sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>");
            if (_larguras.Length > 0)
            {
                sb.Append("<cols>");
                for (int i = 0; i < _larguras.Length; i++)
                    sb.Append("<col min=\"").Append(i + 1).Append("\" max=\"").Append(i + 1).Append("\" width=\"")
                      .Append(_larguras[i].ToString("0.##", Inv)).Append("\" customWidth=\"1\"/>");
                sb.Append("</cols>");
            }
            sb.Append("<sheetData>");
            foreach (var (r, cols) in _linhas)
            {
                sb.Append("<row r=\"").Append(r).Append('"');
                if (_alturas.TryGetValue(r, out double h)) sb.Append(" ht=\"").Append(h.ToString("0.##", Inv)).Append("\" customHeight=\"1\"");
                sb.Append('>');
                foreach (var (c, cel) in cols)
                {
                    sb.Append("<c r=\"").Append(Col(c)).Append(r).Append("\" s=\"").Append(cel.Estilo).Append('"');
                    if (cel.Formula != null)
                    {
                        if (cel.Texto != null)
                            sb.Append(" t=\"str\"><f>").Append(SecurityElement.Escape(cel.Formula)).Append("</f><v>").Append(SecurityElement.Escape(cel.Texto)).Append("</v></c>");
                        else
                            sb.Append("><f>").Append(SecurityElement.Escape(cel.Formula)).Append("</f><v>").Append(Num(cel.Numero ?? 0)).Append("</v></c>");
                    }
                    else if (cel.Numero is double v) sb.Append("><v>").Append(Num(v)).Append("</v></c>");
                    else if (!string.IsNullOrEmpty(cel.Texto))
                        sb.Append(" t=\"inlineStr\"><is><t xml:space=\"preserve\">").Append(SecurityElement.Escape(cel.Texto)).Append("</t></is></c>");
                    else sb.Append("/>");
                }
                sb.Append("</row>");
            }
            sb.Append("</sheetData>");
            if (Filtro != null) sb.Append("<autoFilter ref=\"").Append(Filtro).Append("\"/>");
            if (Validacao is var (celulas, lista))
                sb.Append("<dataValidations count=\"1\"><dataValidation type=\"list\" allowBlank=\"1\" showErrorMessage=\"0\" sqref=\"").Append(celulas)
                  .Append("\"><formula1>").Append(SecurityElement.Escape(lista)).Append("</formula1></dataValidation></dataValidations>");
            sb.Append("<pageMargins left=\"0.5\" right=\"0.5\" top=\"0.6\" bottom=\"0.6\" header=\"0.3\" footer=\"0.3\"/>")
              .Append("<pageSetup paperSize=\"9\" orientation=\"landscape\" fitToHeight=\"0\"/>")
              .Append("</worksheet>");
            return sb.ToString();
        }
    }

    private static string Num(double v) => (Math.Abs(v) < 5e-10 ? 0 : Math.Round(v, 9)).ToString("R", Inv);

    private static string Estilos()
    {
        const string borda = " borderId=\"1\" applyBorder=\"1\"";
        static string Alinhar(string h, bool quebra = false)
            => $"<alignment horizontal=\"{h}\" vertical=\"center\"{(quebra ? " wrapText=\"1\"" : "")}/>";
        string[] xfs =
        {
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>",                                                                     // Normal
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>",                                                     // Titulo
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>",                                                     // Obs
            $"<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\"{borda} xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\">{Alinhar("center", true)}</xf>", // Cab
            $"<xf numFmtId=\"165\" fontId=\"1\" fillId=\"2\"{borda} xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\">{Alinhar("center")}</xf>", // CabFaixa
            $"<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\"{borda} xfId=\"0\" applyAlignment=\"1\">{Alinhar("left")}</xf>",                                  // Txt
            $"<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\"{borda} xfId=\"0\" applyAlignment=\"1\">{Alinhar("center")}</xf>",                                // Centro
            $"<xf numFmtId=\"2\" fontId=\"0\" fillId=\"0\"{borda} xfId=\"0\" applyNumberFormat=\"1\"/>",                                                    // N2
            $"<xf numFmtId=\"4\" fontId=\"0\" fillId=\"0\"{borda} xfId=\"0\" applyNumberFormat=\"1\"/>",                                                    // Mil
            $"<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\"{borda} xfId=\"0\" applyNumberFormat=\"1\"/>",                                                  // MilZero
            $"<xf numFmtId=\"0\" fontId=\"1\" fillId=\"3\"{borda} xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/>",                                            // TotTxt
            $"<xf numFmtId=\"4\" fontId=\"1\" fillId=\"3\"{borda} xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\"/>",                    // TotMil
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>",                                                     // Rotulo
        };
        return
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"2\">" +
            "<numFmt numFmtId=\"164\" formatCode=\"#,##0.00;\\-#,##0.00;\"/>" +          // zero em branco
            "<numFmt numFmtId=\"165\" formatCode=\"&quot;Faixa &quot;0\"/>" +
            "</numFmts>" +
            "<fonts count=\"4\">" +
            "<font><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
            "<font><b/><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
            "<font><b/><sz val=\"14\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
            "<font><i/><sz val=\"9\"/><color rgb=\"FF595959\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
            "</fonts>" +
            "<fills count=\"4\">" +
            "<fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFD9E1F2\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF2F2F2\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
            "</fills>" +
            "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
            "<border><left style=\"thin\"><color auto=\"1\"/></left><right style=\"thin\"><color auto=\"1\"/></right>" +
            "<top style=\"thin\"><color auto=\"1\"/></top><bottom style=\"thin\"><color auto=\"1\"/></bottom><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"" + xfs.Length + "\">" + string.Concat(xfs) + "</cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "</styleSheet>";
    }

    private static void Pacote(Stream saida, IReadOnlyList<Folha> folhas, string filtro)
    {
        using var zip = new ZipArchive(saida, ZipArchiveMode.Create, leaveOpen: true);
        void Parte(string nome, string xml)
        {
            ZipArchiveEntry e = zip.CreateEntry(nome, CompressionLevel.Optimal);
            using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
            w.Write(xml);
        }

        var tipos = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
        var livro = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<bookViews><workbookView xWindow=\"0\" yWindow=\"0\" windowWidth=\"24000\" windowHeight=\"12000\"/></bookViews><sheets>");
        var rels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 0; i < folhas.Count; i++)
        {
            int k = i + 1;
            tipos.Append("<Override PartName=\"/xl/worksheets/sheet").Append(k)
                 .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            livro.Append("<sheet name=\"").Append(SecurityElement.Escape(folhas[i].Nome)).Append("\" sheetId=\"").Append(k).Append("\" r:id=\"rId").Append(k).Append("\"/>");
            rels.Append("<Relationship Id=\"rId").Append(k)
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet").Append(k).Append(".xml\"/>");
        }
        tipos.Append("</Types>");
        livro.Append("</sheets><definedNames><definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\" hidden=\"1\">")
             .Append(SecurityElement.Escape(filtro)).Append("</definedName></definedNames>")
             .Append("<calcPr calcId=\"191029\" fullCalcOnLoad=\"1\"/></workbook>");
        rels.Append("<Relationship Id=\"rId").Append(folhas.Count + 1)
            .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");

        Parte("[Content_Types].xml", tipos.ToString());
        Parte("_rels/.rels",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
            "</Relationships>");
        Parte("xl/workbook.xml", livro.ToString());
        Parte("xl/_rels/workbook.xml.rels", rels.ToString());
        Parte("xl/styles.xml", Estilos());
        for (int i = 0; i < folhas.Count; i++) Parte("xl/worksheets/sheet" + (i + 1) + ".xml", folhas[i].Xml());
    }
}
