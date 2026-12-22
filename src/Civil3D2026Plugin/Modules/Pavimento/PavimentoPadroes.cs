using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Hatch patterns do AutoCAD da maquina: acad.pat ou acadiso.pat (conforme o MEASUREMENT do desenho) e os .pat avulsos
/// das pastas de Support (Custom). Leitura em cache por arquivo (data de gravacao); aplicacao na Hatch com o tipo certo.
/// </summary>
internal static class PavPadroes
{
    private static readonly Dictionary<string, (DateTime Data, List<PadraoPat> Lista)> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static List<PadraoPat> LerArquivo(string caminho)
    {
        DateTime data = File.GetLastWriteTimeUtc(caminho);
        if (Cache.TryGetValue(caminho, out var c) && c.Data == data) return c.Lista;
        List<PadraoPat> l = LeitorPat.Ler(LeitorPat.Texto(File.ReadAllBytes(caminho)));
        Cache[caminho] = (data, l);
        return l;
    }

    private static string? Principal(Database db)
    {
        string nome = db.Measurement == MeasurementValue.Metric ? "acadiso.pat" : "acad.pat";
        try { return HostApplicationServices.Current.FindFile(nome, db, FindFileHint.PatternFile); }
        catch (Exception) { return null; }
    }

    private static IEnumerable<string> PastasSupport()
    {
        string s = "";
        try { s = Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("ACADPREFIX") as string ?? ""; } catch (Exception) { }
        return s.Split(';').Select(p => p.Trim()).Where(p => p.Length > 0 && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Patterns para a janela de escolha. <paramref name="falha"/> diz o que nao foi lido (nulo = tudo certo).</summary>
    internal static List<ItemPadrao> Listar(Database db, out string? falha)
    {
        falha = null;
        var itens = new List<ItemPadrao>();
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? principal = Principal(db);
        if (principal == null) falha = (db.Measurement == MeasurementValue.Metric ? "acadiso.pat" : "acad.pat") + " não encontrado.";
        else
        {
            try
            {
                foreach (PadraoPat p in LerArquivo(principal))
                    if (nomes.Add(p.Nome)) itens.Add(new ItemPadrao(p, PavimentoPadraoJanela.GrupoDe(p.Nome, false)));
            }
            catch (Exception ex) { falha = "Falha ao ler " + Path.GetFileName(principal) + "."; PluginLog.Erro("PAVIMENTO", "Leitura do " + principal, ex); }
        }
        foreach (string pasta in PastasSupport())
        {
            IEnumerable<string> arquivos;
            try { arquivos = Directory.EnumerateFiles(pasta, "*.pat").ToList(); }
            catch (Exception) { continue; }
            foreach (string arq in arquivos)
            {
                string n = Path.GetFileNameWithoutExtension(arq);
                if (n.Equals("acad", StringComparison.OrdinalIgnoreCase) || n.Equals("acadiso", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    // Custom: o AutoCAD so acha o pattern no arquivo de mesmo nome
                    PadraoPat? p = LerArquivo(arq).FirstOrDefault(x => x.Nome.Equals(n, StringComparison.OrdinalIgnoreCase));
                    if (p != null && nomes.Add(p.Nome)) itens.Add(new ItemPadrao(p, "Custom"));
                }
                catch (Exception ex) { PluginLog.Aviso("PAVIMENTO", "Hatch pattern ignorado (" + arq + "): " + ex.Message); }
            }
        }
        return itens;
    }

    /// <summary>True se o nome nao esta no acad.pat/acadiso.pat e ha um .pat com esse nome nas pastas de Support.</summary>
    private static bool Custom(Database db, string nome)
    {
        try
        {
            string? principal = Principal(db);
            if (principal != null && LerArquivo(principal).Any(p => p.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))) return false;
            return HostApplicationServices.Current.FindFile(nome + ".pat", db, FindFileHint.PatternFile) is { Length: > 0 };
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Aplica o pattern da solucao na Hatch (PreDefined ou CustomDefined conforme o arquivo), com escala e angulo.
    /// Pattern que nao existe vira SOLID. Devolve o nome usado.
    /// </summary>
    internal static string Aplicar(Hatch h, Database db, string? nome, double escala, double angulo)
    {
        string p = string.IsNullOrWhiteSpace(nome) ? "SOLID" : nome.Trim().ToUpperInvariant();
        HatchPatternType tipo = p != "SOLID" && Custom(db, p) ? HatchPatternType.CustomDefined : HatchPatternType.PreDefined;
        try { h.SetHatchPattern(tipo, p); }
        catch (Exception)
        {
            PluginLog.Aviso("PAVIMENTO", "Hatch pattern " + p + " não encontrado; usado SOLID.");
            p = "SOLID"; tipo = HatchPatternType.PreDefined;
            h.SetHatchPattern(tipo, p);
        }
        if (p != "SOLID")
        {
            h.PatternScale = Math.Max(0.001, escala);
            h.PatternAngle = angulo * Math.PI / 180.0;
            h.SetHatchPattern(tipo, p);
        }
        return p;
    }
}
