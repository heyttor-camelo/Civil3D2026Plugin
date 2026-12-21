using System.Globalization;
using System.Text;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Linha da nota de servico lida da planilha: faixa (ou codigo da area), estacas em metros, solucao e limite.</summary>
internal sealed record NotaLinhaLida(int Linha, string Alvo, double Inicio, double Fim, string Solucao, string Descricao, string Modo);

/// <summary>Nota de servico lida de uma planilha: as linhas entendidas e as recusadas (com o motivo).</summary>
internal sealed class NotaLida
{
    public string Aba { get; init; } = "";
    public List<NotaLinhaLida> Linhas { get; } = new();
    public List<(int Linha, string Motivo)> Recusadas { get; } = new();
}

/// <summary>Trecho ja lancado no desenho, como a importacao precisa ve-lo.</summary>
internal sealed record TrechoExistente(int Id, int Faixa, string AreaCodigo, double Inicio, double Fim, string Modo, string Solucao = "");

/// <summary>
/// Linha da planilha conferida com o desenho. <see cref="Pode"/> = vira trecho; <see cref="Situacao"/> diz o que
/// acontece com ela (vazio = entra como esta). <see cref="Faixa"/> 0 = trecho de area (<see cref="Area"/>).
/// </summary>
internal sealed record ItemImport(NotaLinhaLida Origem, int Faixa, AreaAParte? Area, double Inicio, double Fim, bool Pode, string Situacao)
{
    /// <summary>Ja vem marcada na janela. Falso no pedaco pequeno que sobra de uma linha quase toda coberta por trecho ja lancado.</summary>
    public bool Marcar { get; init; } = Pode;
    /// <summary>Id do trecho ja lancado que este pedaco continua (mesma linha da planilha, mesma solucao); 0 = trecho novo.</summary>
    public int Estende { get; init; }
}

/// <summary>
/// Importacao da nota de servico (.xlsx): le a tabela Faixa / Estaca inicial / Estaca final / Solucao (a planilha de
/// projeto ou a que o painel exporta) e confere cada linha com as faixas do desenho. Logica pura.
/// </summary>
internal static class NotaImport
{
    // os mesmos textos de PavTrecho.Inteira e PavTrecho.Fatia
    public const string Inteira = "inteira", Fatia = "fatia";

    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Pedaco de linha menor que isto (m), entre trechos ja lancados, nao vira trecho.</summary>
    public const double PedacoMin = 0.5;
    /// <summary>Distancia (m) ate a ponta de um trecho para o pedaco contar como continuacao dele.</summary>
    public const double Encosta = 0.05;

    /// <summary>Le a primeira aba do arquivo que tem a tabela da nota; null quando nenhuma tem.</summary>
    public static NotaLida? Ler(string caminho)
    {
        foreach (XlsxFolha f in XlsxLeitor.Ler(caminho))
            if (DaFolha(f) is NotaLida n) return n;
        return null;
    }

    /// <summary>Sem acento, minusculo, um espaco so: para comparar titulos de coluna e nomes.</summary>
    internal static string Chave(string? t)
    {
        if (string.IsNullOrWhiteSpace(t)) return "";
        var sb = new StringBuilder(t.Length);
        bool espaco = false;
        foreach (char c in t.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c)) { espaco = true; continue; }
            if (espaco && sb.Length > 0) sb.Append(' ');
            espaco = false;
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Tabela da nota dentro de uma aba: a linha de titulos e a que tem "Faixa" e "Solucao"; as estacas vem de
    /// "Estaca inicial" / "Estaca final" (texto "27+15,40") ou de "Inicio (m)" / "Fim (m)". Acaba na linha "Total".
    /// </summary>
    public static NotaLida? DaFolha(XlsxFolha folha)
    {
        int cab = -1, cFaixa = -1, cSol = -1, cEi = -1, cEf = -1, cMi = -1, cMf = -1, cDesc = -1, cLim = -1;
        for (int i = 0; i < folha.Linhas.Count && i < 60 && cab < 0; i++)
        {
            int f = -1, s = -1, ei = -1, ef = -1, mi = -1, mf = -1, d = -1, l = -1;
            foreach ((int col, XlsxCelula cel) in folha.Linhas[i].Celulas)
            {
                string k = Chave(cel.Texto);
                if (k == "faixa" || k == "faixa / area" || k == "faixa ou area") f = col;
                else if (k == "solucao") s = col;
                else if (k.StartsWith("estaca inicial", StringComparison.Ordinal)) ei = col;
                else if (k.StartsWith("estaca final", StringComparison.Ordinal)) ef = col;
                else if (k.StartsWith("inicio", StringComparison.Ordinal)) mi = col;
                else if (k.StartsWith("fim", StringComparison.Ordinal)) mf = col;
                else if (k.StartsWith("descricao", StringComparison.Ordinal)) d = col;
                else if (k == "limite") l = col;
            }
            if (f >= 0 && s >= 0 && ((ei >= 0 && ef >= 0) || (mi >= 0 && mf >= 0)))
            {
                cab = i; cFaixa = f; cSol = s; cEi = ei; cEf = ef; cMi = mi; cMf = mf; cDesc = d; cLim = l;
            }
        }
        if (cab < 0) return null;

        var nota = new NotaLida { Aba = folha.Nome };
        for (int i = cab + 1; i < folha.Linhas.Count; i++)
        {
            (int linha, Dictionary<int, XlsxCelula> cel) = folha.Linhas[i];
            string T(int c) => c >= 0 && cel.TryGetValue(c, out XlsxCelula x) ? x.Texto.Trim() : "";
            string alvo = T(cFaixa);
            if (Chave(alvo) == "total") break;
            string sol = T(cSol);
            if (alvo.Length == 0 && sol.Length == 0) continue;
            // numero de faixa gravado como 1.0
            if (double.TryParse(alvo, NumberStyles.Float, CultureInfo.InvariantCulture, out double nf) && Math.Abs(nf - Math.Round(nf)) < 1e-9)
                alvo = ((int)Math.Round(nf)).ToString(CultureInfo.InvariantCulture);
            if (alvo.Length == 0) { nota.Recusadas.Add((linha, "Sem faixa")); continue; }
            if (sol.Length == 0) { nota.Recusadas.Add((linha, "Sem solução")); continue; }
            if (!Posicao(cel, cEi, cMi, out double s1) || !Posicao(cel, cEf, cMf, out double s2))
            {
                nota.Recusadas.Add((linha, "Estaca não entendida")); continue;
            }
            if (s2 < s1) (s1, s2) = (s2, s1);
            if (s2 - s1 < 0.01) { nota.Recusadas.Add((linha, "Início e fim na mesma estaca")); continue; }
            string modo = Chave(T(cLim)).StartsWith("alarg", StringComparison.Ordinal) ? Fatia : Inteira;
            nota.Linhas.Add(new NotaLinhaLida(linha, alvo, s1, s2, sol, T(cDesc), modo));
        }
        return nota;
    }

    // posicao em metros: o texto de estaca digitado vale; se a estaca e formula (planilha exportada pelo painel), valem os metros
    private static bool Posicao(Dictionary<int, XlsxCelula> cel, int cEstaca, int cMetros, out double s)
    {
        s = 0;
        bool temE = cEstaca >= 0 && cel.TryGetValue(cEstaca, out XlsxCelula e) && e.Texto.Trim().Length > 0;
        XlsxCelula est = temE ? cel[cEstaca] : default;
        bool temM = cMetros >= 0 && cel.TryGetValue(cMetros, out XlsxCelula m)
            && double.TryParse(m.Texto.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out s);
        if (temE && !est.Formula && LerEstaca(est.Texto, out double v)) { s = v; return true; }
        if (temM) return true;
        return temE && LerEstaca(est.Texto, out s);
    }

    /// <summary>
    /// Aceita "27+15,40", "27+15.4", "27" (estaca inteira) e "555,40m" / "555.4 m" (metros). Estaca de 20 m. Depois da
    /// estaca, cada "+" ou "-" a mais soma ou tira metros: "33+18,87+20" = 34+18,87; "33+18,87-5" = 33+13,87;
    /// "555,40m+20" = 575,40 m.
    /// </summary>
    public static bool LerEstaca(string? texto, out double s)
    {
        s = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        string t = texto.Trim().ToLowerInvariant().Replace(" ", "");
        static bool Num(string x, out double v)
            => double.TryParse(x.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        // a estaca vai ate o segundo operador (o primeiro "+" separa estaca e metros; em "555,40m" nao ha esse "+")
        int primeiro = t.IndexOf('+');
        int corte = -1;
        for (int k = 1; k < t.Length; k++)
        {
            if (t[k] != '+' && t[k] != '-') continue;
            if (t[k] == '+' && k == primeiro && !t[..k].EndsWith('m')) continue;
            corte = k; break;
        }
        string estaca = corte < 0 ? t : t[..corte];
        bool metros = estaca.EndsWith('m');
        if (metros) estaca = estaca[..^1];
        int i = estaca.IndexOf('+');
        if (i > 0)
        {
            if (metros || !Num(estaca[..i], out double e) || !Num(estaca[(i + 1)..], out double r)) return false;
            s = e * 20.0 + r;
        }
        else
        {
            if (!Num(estaca, out double v)) return false;
            s = metros ? v : v * 20.0;
        }
        // somas e subtracoes em metros
        while (corte >= 0)
        {
            int proximo = -1;
            for (int k = corte + 1; k < t.Length; k++)
                if (t[k] == '+' || t[k] == '-') { proximo = k; break; }
            string termo = t[(corte + 1)..(proximo < 0 ? t.Length : proximo)];
            if (termo.EndsWith('m')) termo = termo[..^1];
            if (!Num(termo, out double x)) { s = 0; return false; }
            s += t[corte] == '+' ? x : -x;
            corte = proximo;
        }
        return true;
    }

    /// <summary>
    /// Confere as linhas com o desenho. Linha de faixa e cortada no comeco e no fim da faixa e em volta dos trechos do
    /// mesmo limite ja lancados (e das linhas anteriores da planilha): cada pedaco que sobra e um item. Fica de fora a
    /// que cai fora da via, numa faixa que nao existe, sem area de pavimento, ou toda coberta.
    /// </summary>
    public static List<ItemImport> Conferir(NotaLida nota, ModeloPavimento m, IEnumerable<TrechoExistente> existentes)
    {
        var ja = existentes.ToList();
        var r = new List<ItemImport>();
        var faixas = new HashSet<int>(m.NumerosDeFaixa);
        static bool Cruza(double a1, double a2, double b1, double b2) => a1 < b2 - 0.01 && a2 > b1 + 0.01;
        foreach (NotaLinhaLida l in nota.Linhas)
        {
            ItemImport Nao(string motivo, int faixa = 0) => new(l, faixa, null, l.Inicio, l.Fim, false, motivo);
            bool fatia = l.Modo == Fatia;
            if (int.TryParse(l.Alvo, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
            {
                if (n <= 0 || !faixas.Contains(n)) { r.Add(Nao($"Faixa {l.Alvo} não existe neste desenho", Math.Max(n, 0))); continue; }
                (double de, double ate) = m.ExtensaoDaFaixa(n) ?? (double.MaxValue, double.MinValue);
                double a = Math.Max(l.Inicio, de), b = Math.Min(l.Fim, ate);
                if (b - a < 0.01) { r.Add(Nao("Fora da via deste desenho", n)); continue; }
                // o que ja esta coberto (trecho do mesmo limite no desenho, linha anterior da planilha) sai da linha:
                // entram os pedacos que sobram
                var cobre = new List<(double De, double Ate, string Quem, TrechoExistente? Trecho)>();
                foreach (TrechoExistente o in ja.Where(o => o.Faixa == n && o.Modo == l.Modo && Cruza(a, b, o.Inicio, o.Fim)))
                    cobre.Add((o.Inicio, o.Fim, "trecho " + o.Id.ToString(CultureInfo.InvariantCulture), o));
                foreach (ItemImport o in r.Where(o => o.Pode && o.Faixa == n && o.Origem.Modo == l.Modo && Cruza(a, b, o.Inicio, o.Fim)))
                    cobre.Add((o.Inicio, o.Fim, $"linha {o.Origem.Linha} da planilha", null));
                var pedacos = new List<(double De, double Ate)> { (a, b) };
                foreach ((double cd, double ca, _, _) in cobre)
                    pedacos = pedacos.SelectMany(p => new[] { (De: p.De, Ate: Math.Min(p.Ate, cd)), (De: Math.Max(p.De, ca), Ate: p.Ate) })
                        .Where(p => p.Ate - p.De >= PedacoMin).ToList();
                string sobre = cobre.Count == 0 ? "" : "sobre " + (cobre[0].Quem.StartsWith('t') ? "o " : "a ") + string.Join(", ", cobre.Select(c => c.Quem).Distinct());
                if (pedacos.Count == 0) { r.Add(Nao(char.ToUpperInvariant(sobre[0]) + sobre[1..], n)); continue; }
                int antes = r.Count;
                foreach ((double p1, double p2) in pedacos)
                {
                    Regiao reg = fatia ? m.FatiaNovaFaixa(n, p1, p2) : m.RegiaoFaixa(n, p1, p2);
                    if (reg.Vazia || reg.Area < 0.01) continue;
                    var corte = new List<string>();
                    if (p1 > l.Inicio + 0.01) corte.Add("início em " + NotaServico.Estaca(p1));
                    if (p2 < l.Fim - 0.01) corte.Add("fim em " + NotaServico.Estaca(p2));
                    string sit = corte.Count == 0 ? "" : "Cortada: " + string.Join(", ", corte);
                    // a via cresceu (mais um Corridor) e a linha ja tinha entrado cortada: o pedaco que encosta no trecho
                    // da mesma solucao e a continuacao dele, nao um trecho novo
                    TrechoExistente? cont = cobre.Select(c => c.Trecho).FirstOrDefault(o => o != null
                        && o.Solucao.Equals(l.Solucao, StringComparison.CurrentCultureIgnoreCase)
                        && o.Inicio >= l.Inicio - Encosta && o.Fim <= l.Fim + Encosta   // trecho nascido desta linha, nao um maior lancado a mao
                        && (Math.Abs(o.Fim - p1) < Encosta || Math.Abs(o.Inicio - p2) < Encosta));
                    if (cont != null)
                    {
                        r.Add(new ItemImport(l, n, null, p1, p2, true, "Continua o trecho " + cont.Id.ToString(CultureInfo.InvariantCulture)) { Estende = cont.Id });
                        continue;
                    }
                    if (sobre.Length > 0) sit += (sit.Length > 0 ? "; " : "") + sobre;
                    // pedaco pequeno de uma linha quase toda coberta: entra so se o usuario marcar
                    r.Add(new ItemImport(l, n, null, p1, p2, true, sit) { Marcar = cobre.Count == 0 || p2 - p1 >= 0.5 * (b - a) });
                }
                if (r.Count == antes) r.Add(Nao(fatia ? "Sem alargamento neste trecho" : "Sem pavimento neste trecho", n));
                continue;
            }
            AreaAParte? area = m.Areas.FirstOrDefault(x => x.Codigo.Equals(l.Alvo, StringComparison.OrdinalIgnoreCase));
            if (area == null) { r.Add(Nao($"Faixa {l.Alvo} não existe neste desenho")); continue; }
            if (area.UnidaAFaixa > 0) { r.Add(Nao($"Área {area.Codigo} unida à faixa {area.UnidaAFaixa}")); continue; }
            double x1 = Math.Max(l.Inicio, area.De), x2 = Math.Min(l.Fim, area.Ate);
            if (x2 - x1 < 0.01) { r.Add(Nao("Fora da área")); continue; }
            TrechoExistente? sa = ja.FirstOrDefault(o => o.Faixa <= 0 && o.AreaCodigo.Equals(area.Codigo, StringComparison.OrdinalIgnoreCase)
                && o.Modo == l.Modo && Cruza(x1, x2, o.Inicio, o.Fim));
            if (sa != null) { r.Add(Nao($"Sobre o trecho {sa.Id}")); continue; }
            ItemImport? aa = r.FirstOrDefault(o => o.Pode && ReferenceEquals(o.Area, area) && o.Origem.Modo == l.Modo && Cruza(x1, x2, o.Inicio, o.Fim));
            if (aa != null) { r.Add(Nao($"Sobre a linha {aa.Origem.Linha} da planilha")); continue; }
            bool toda = x1 <= area.De + 0.01 && x2 >= area.Ate - 0.01;
            Regiao ra = fatia ? (toda ? m.FatiaNovaArea(area) : m.FatiaNovaArea(area, x1, x2)) : (toda ? m.RegiaoArea(area) : m.RegiaoArea(area, x1, x2));
            if (ra.Vazia || ra.Area < 0.01) { r.Add(Nao(fatia ? "Sem alargamento neste trecho" : "Sem pavimento neste trecho")); continue; }
            r.Add(new ItemImport(l, 0, area, x1, x2, true, ""));
        }
        return r;
    }

    /// <summary>Numero no formato brasileiro, para os textos da janela.</summary>
    internal static string N(double v, string formato = "0.00") => v.ToString(formato, Br);
}
