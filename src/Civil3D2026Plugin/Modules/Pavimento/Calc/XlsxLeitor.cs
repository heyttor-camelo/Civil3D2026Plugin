using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Celula lida de uma planilha: o texto (numero no formato invariante) e se veio de formula.</summary>
internal readonly record struct XlsxCelula(string Texto, bool Formula);

/// <summary>Aba de uma planilha: linhas na ordem do arquivo, cada uma com as celulas por coluna (0 = A).</summary>
internal sealed class XlsxFolha
{
    public string Nome { get; }
    public List<(int Linha, Dictionary<int, XlsxCelula> Celulas)> Linhas { get; } = new();

    public XlsxFolha(string nome) => Nome = nome;
}

/// <summary>
/// Leitor minimo de .xlsx (so os valores das celulas), sem biblioteca externa: o par do <see cref="NotaXlsx"/>.
/// Formula sem valor gravado (planilha que nunca passou pelo Excel) vem com texto vazio.
/// </summary>
internal static class XlsxLeitor
{
    private const int MaxLinhas = 20000;
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Pacote = "http://schemas.openxmlformats.org/package/2006/relationships";

    public static List<XlsxFolha> Ler(string caminho)
    {
        // aberto para leitura mesmo com o arquivo aberto no Excel
        using var arq = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Ler(arq);
    }

    public static List<XlsxFolha> Ler(Stream dados)
    {
        using var zip = new ZipArchive(dados, ZipArchiveMode.Read, leaveOpen: true);
        XDocument livro = Xml(zip, "xl/workbook.xml") ?? throw new InvalidDataException("Arquivo sem xl/workbook.xml: não é uma planilha .xlsx.");
        var alvos = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Xml(zip, "xl/_rels/workbook.xml.rels") is XDocument rels)
            foreach (XElement r in rels.Root!.Elements(Pacote + "Relationship"))
                if ((string?)r.Attribute("Id") is string id && (string?)r.Attribute("Target") is string alvo)
                    alvos[id] = alvo.StartsWith('/') ? alvo.TrimStart('/') : "xl/" + alvo;
        List<string> textos = Compartilhados(zip);

        var folhas = new List<XlsxFolha>();
        int n = 0;
        foreach (XElement s in livro.Root!.Element(Main + "sheets")?.Elements(Main + "sheet") ?? Enumerable.Empty<XElement>())
        {
            n++;
            string nome = (string?)s.Attribute("name") ?? "Planilha" + n;
            string? id = (string?)s.Attribute(Rel + "id");
            string parte = id != null && alvos.TryGetValue(id, out string? a) ? a : $"xl/worksheets/sheet{n}.xml";
            if (Xml(zip, parte) is not XDocument x) continue;
            folhas.Add(Folha(nome, x, textos));
        }
        return folhas;
    }

    private static XlsxFolha Folha(string nome, XDocument x, List<string> textos)
    {
        var folha = new XlsxFolha(nome);
        int linha = 0;
        foreach (XElement row in x.Root!.Element(Main + "sheetData")?.Elements(Main + "row") ?? Enumerable.Empty<XElement>())
        {
            linha = (int?)row.Attribute("r") ?? linha + 1;
            var celulas = new Dictionary<int, XlsxCelula>();
            int col = -1;
            foreach (XElement c in row.Elements(Main + "c"))
            {
                col = Coluna((string?)c.Attribute("r")) ?? col + 1;
                string tipo = (string?)c.Attribute("t") ?? "n";
                string? v = (string?)c.Element(Main + "v");
                bool formula = c.Element(Main + "f") != null;
                string texto = tipo switch
                {
                    "s" => int.TryParse(v, out int i) && i >= 0 && i < textos.Count ? textos[i] : "",
                    "inlineStr" => Texto(c.Element(Main + "is")),
                    "b" => v == "1" ? "VERDADEIRO" : "FALSO",
                    "e" => "",
                    _ => v ?? "",
                };
                if (texto.Length > 0 || formula) celulas[col] = new XlsxCelula(texto, formula);
            }
            if (celulas.Count > 0) folha.Linhas.Add((linha, celulas));
            if (folha.Linhas.Count >= MaxLinhas) break;
        }
        return folha;
    }

    private static List<string> Compartilhados(ZipArchive zip)
    {
        var r = new List<string>();
        if (Xml(zip, "xl/sharedStrings.xml") is XDocument x)
            foreach (XElement si in x.Root!.Elements(Main + "si")) r.Add(Texto(si));
        return r;
    }

    // texto de um <si> ou <is>: os <t> diretos e os dos trechos formatados <r>, sem a leitura fonetica <rPh>
    private static string Texto(XElement? e)
    {
        if (e == null) return "";
        var sb = new StringBuilder();
        foreach (XElement f in e.Elements())
        {
            if (f.Name == Main + "t") sb.Append(f.Value);
            else if (f.Name == Main + "r") sb.Append((string?)f.Element(Main + "t") ?? "");
        }
        return sb.ToString();
    }

    // "B6" -> 1; "AA10" -> 26
    private static int? Coluna(string? referencia)
    {
        if (string.IsNullOrEmpty(referencia)) return null;
        int c = 0, n = 0;
        foreach (char ch in referencia)
        {
            char u = char.ToUpperInvariant(ch);
            if (u < 'A' || u > 'Z') break;
            c = c * 26 + (u - 'A' + 1); n++;
        }
        return n == 0 ? null : c - 1;
    }

    private static XDocument? Xml(ZipArchive zip, string parte)
    {
        ZipArchiveEntry? e = zip.GetEntry(parte)
            ?? zip.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(parte, StringComparison.OrdinalIgnoreCase));
        if (e == null) return null;
        using Stream s = e.Open();
        using var leitor = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(leitor);
    }
}
