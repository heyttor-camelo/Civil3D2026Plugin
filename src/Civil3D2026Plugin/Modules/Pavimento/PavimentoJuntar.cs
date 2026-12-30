using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Juntar (C3DPAVUNIR): 1o clique na faixa de destino (fica com o numero dela); depois cada clique numa area ou numa faixa
/// vizinha entra ou sai da selecao, com a previa do resultado e o m2; Enter aplica. A faixa vizinha entra inteira ou por
/// trecho de estaca: a divisa automatica entre as duas sai nesse trecho (<see cref="JuncaoFaixas"/>). Os numeros das outras
/// faixas ficam presos onde estao. Separar desfaz uma juncao; U desfaz o comando.
/// </summary>
public sealed partial class PavimentoCommands
{
    internal sealed class ItemJuntar
    {
        public AreaAParte? Area;
        public int Faixa;
        public double De, Ate;
        public Regiao Regiao = null!;
        /// <summary>Faixa que continua o destino adiante (depois de uma boca de rua), sem divisa entre as duas: so troca o numero.</summary>
        public bool Continua;
        public string Nome => Area != null ? $"Área {Area.Codigo}" : Continua ? $"Faixa {Faixa} (continuação)" : $"Faixa {Faixa} de {Estaca.Texto(De)} a {Estaca.Texto(Ate)}";
    }

    /// <summary>A faixa b nao corre ao lado da a em estaca nenhuma (fica antes ou depois): pode ser a continuacao dela.</summary>
    internal static bool Continuacao(ModeloPavimento m, int a, int b)
        => !m.Faixas.Where(t => t.Numero == a).Any(ta => m.Faixas.Where(t => t.Numero == b).Any(tb => Math.Min(ta.Ate, tb.Ate) - Math.Max(ta.De, tb.De) > 0.5));

    /// <summary>Trechos da divisa entre as faixas a e b, de <paramref name="de"/> a <paramref name="ate"/>.</summary>
    internal static List<(Cadeia Linha, double De, double Ate)> DivisasEntre(ModeloPavimento m, int a, int b, double de, double ate)
    {
        var r = new List<(Cadeia, double, double)>();
        foreach (Tira ta in m.Faixas.Where(t => t.Numero == a))
            foreach (Tira tb in m.Faixas.Where(t => t.Numero == b))
            {
                double s0 = Math.Max(Math.Max(ta.De, tb.De), de), s1 = Math.Min(Math.Min(ta.Ate, tb.Ate), ate);
                if (s1 - s0 < 0.5) continue;
                Cadeia? c = ta.Dir != null && ta.Dir == tb.Esq ? ta.Dir : ta.Esq != null && ta.Esq == tb.Dir ? ta.Esq : null;
                if (c == null || c.Tipo != Cadeia.Divisa) continue;
                s0 = Math.Max(s0, c.Inicio); s1 = Math.Min(s1, c.Fim);
                if (s1 - s0 >= 0.5) r.Add((c, s0, s1));
            }
        return r;
    }

    /// <summary>Selecao de areas e faixas para juntar na faixa <paramref name="destino"/>; Enter aplica.</summary>
    internal static void JuntarNaFaixa(Document doc, PavSessao s, int destino)
    {
        Editor ed = doc.Editor;
        if (s.Modelo is not ModeloPavimento m) return;
        if (m.ExtensaoDaFaixa(destino) is not { } ex) return;
        Regiao base_ = m.RegiaoFaixa(destino, ex.Item1, ex.Item2);
        var itens = new List<ItemJuntar>();
        double M2() => itens.Sum(i => i.Regiao.Area);
        using (var tela = new PavimentoTela(doc, m))
        {
            // so o item que entra ou sai e desenhado de novo; a faixa de destino fica so no contorno
            var desenhados = new HashSet<ItemJuntar>();
            void Mostrar()
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (ItemJuntar i in desenhados.Where(i => !itens.Contains(i)).ToList()) { tela.TirarFixa(i); desenhados.Remove(i); }
                foreach (ItemJuntar i in itens.Where(i => desenhados.Add(i))) tela.Fixa(i, i.Regiao, 3);
                tela.Redesenhar();
                if (sw.ElapsedMilliseconds > 10) PluginLog.Diag(Modulo, $"Juntar: prévia em {sw.ElapsedMilliseconds} ms");
            }
            tela.Titulo = $"Juntar na Faixa {destino}";
            tela.Extra = (nf, na) =>
            {
                if (na > 0 && m.Areas.FirstOrDefault(x => x.Id == na) is AreaAParte a)
                {
                    bool dentro = itens.Any(i => i.Area?.Id == a.Id);
                    if (a.UnidaAFaixa == destino && !dentro) return (null, $"Já é da Faixa {destino}");
                    return (a.Area, $"{(dentro ? "-" : "+")}{Estaca.N(a.Area.Area, "0.0")} m²\n{(dentro ? "clique tira" : "clique junta")}");
                }
                if (nf > 0 && nf != destino)
                {
                    bool dentro = itens.Any(i => i.Faixa == nf);
                    if (dentro) return (null, "clique tira");
                    if (DivisasEntre(m, destino, nf, -1e9, 1e9).Count > 0) return (null, "clique junta (inteira ou trecho)");
                    if (Continuacao(m, destino, nf)) return (null, $"clique junta: passa a ser a Faixa {destino}");
                    return (null, $"Não encosta na Faixa {destino}");
                }
                return null;
            };
            tela.Modo = PavimentoTela.Fase.Escolha;
            tela.Ligar();
            tela.Fixa("destino", base_, 3, preencher: false);
            while (true)
            {
                var op = new PromptPointOptions($"\nClique nas áreas e faixas a juntar na Faixa {destino}, Enter aplica ({Estaca.N(M2(), "0.0")} m² marcados)")
                { AllowNone = true };
                op.Keywords.Add("Limpar");
                op.AppendKeywordsToMessage = true;
                PromptPointResult pr = ed.GetPoint(op);
                if (pr.Status == PromptStatus.Keyword) { itens.Clear(); Mostrar(); continue; }
                if (pr.Status == PromptStatus.None) break;
                if (pr.Status != PromptStatus.OK) { ed.WriteMessage("\n  Nada mudou."); return; }
                Pt p = Wcs(ed, pr.Value);
                if (m.AreaEm(p) is AreaAParte a)
                {
                    if (itens.RemoveAll(i => i.Area?.Id == a.Id) == 0)
                    {
                        if (a.UnidaAFaixa == destino) { ed.WriteMessage($"\n  Área {a.Codigo} já é da Faixa {destino}."); continue; }
                        itens.Add(new ItemJuntar { Area = a, De = a.De, Ate = a.Ate, Regiao = a.Area });
                    }
                    Mostrar();
                    continue;
                }
                Tira? f = m.FaixaEm(p);
                if (f == null) { ed.WriteMessage("\n  Clique dentro de uma área ou de uma faixa."); continue; }
                if (f.Numero == destino) { ed.WriteMessage($"\n  Esta é a Faixa {destino}."); continue; }
                if (itens.RemoveAll(i => i.Faixa == f.Numero) > 0) { Mostrar(); continue; }
                var divs = DivisasEntre(m, destino, f.Numero, -1e9, 1e9);
                if (divs.Count == 0 && Continuacao(m, destino, f.Numero) && m.ExtensaoDaFaixa(f.Numero) is { } ec)
                {
                    // faixa adiante (ou atras), depois de uma boca de rua: entra inteira com o numero do destino
                    var rc = new Clipper2Lib.Paths64();
                    foreach (Tira t in m.Faixas.Where(t => t.Numero == f.Numero)) rc.AddRange(t.Area.Caminhos);
                    itens.Add(new ItemJuntar { Faixa = f.Numero, De = ec.Item1, Ate = ec.Item2, Continua = true,
                        Regiao = new Regiao(Clipper2Lib.Clipper.Union(rc, Clipper2Lib.FillRule.NonZero), f.Area.Ox, f.Area.Oy) });
                    Mostrar();
                    continue;
                }
                if (divs.Count == 0) { ed.WriteMessage($"\n  A Faixa {f.Numero} não encosta na Faixa {destino}."); continue; }
                double de = divs.Min(d => d.De), ate = divs.Max(d => d.Ate);
                var ok = new PromptKeywordOptions($"\nFaixa {f.Numero}, encostada de {Estaca.Texto(de)} a {Estaca.Texto(ate)}: juntar") { AllowNone = true };
                ok.Keywords.Add("Inteira"); ok.Keywords.Add("Trecho"); ok.Keywords.Default = "Inteira";
                PromptResult rk = ed.GetKeywords(ok);
                if (rk.Status == PromptStatus.Cancel) continue;
                if (rk.Status == PromptStatus.OK && rk.StringResult == "Trecho")
                {
                    double? x0 = PavimentoEdicao.PedirEstaca(doc, s, "Início", de, ate, null, 1, de, ate);
                    if (x0 is not double a0) continue;
                    double? x1 = PavimentoEdicao.PedirEstaca(doc, s, "Fim", a0, ate, a0, 1, de, ate);
                    if (x1 is not double a1) continue;
                    (de, ate) = (Math.Min(a0, a1), Math.Max(a0, a1));
                    if (ate - de < 0.5) { ed.WriteMessage("\n  Trecho curto demais."); continue; }
                }
                var sr = System.Diagnostics.Stopwatch.StartNew();
                itens.Add(new ItemJuntar { Faixa = f.Numero, De = de, Ate = ate, Regiao = m.RegiaoFaixa(f.Numero, de, ate, false) });
                if (sr.ElapsedMilliseconds > 10) PluginLog.Diag(Modulo, $"Juntar: região da Faixa {f.Numero} em {sr.ElapsedMilliseconds} ms");
                Mostrar();
            }
        }
        if (itens.Count == 0) { ed.WriteMessage("\n  Nada marcado."); return; }

        // trechos ja lancados que mudam de faixa: mostra e confirma
        var faixas = itens.Where(i => i.Faixa > 0).ToList();
        var mudam = s.Dados.Trechos.Where(t => !t.DeArea && faixas.Any(i => t.Faixa == i.Faixa && t.Inicio < i.Ate && t.Fim > i.De)).ToList();
        var dobram = s.Dados.Trechos.Where(t => !t.DeArea && t.Faixa == destino && faixas.Any(i => t.Inicio < i.Ate && t.Fim > i.De)).ToList();
        if (mudam.Count > 0)
        {
            ed.WriteMessage($"\n  Trechos lançados nas faixas juntadas (passam para a Faixa {destino} onde ficam dentro do intervalo):");
            foreach (PavTrecho t in mudam) ed.WriteMessage($"\n    Trecho {t.Id}: {t.Solucao}, Faixa {t.Faixa}, {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}");
            if (dobram.Count > 0)
                ed.WriteMessage($"\n  A Faixa {destino} já tem trecho no mesmo intervalo ({string.Join(", ", dobram.Select(t => t.Id))}): confira as soluções depois.");
            var conf = new PromptKeywordOptions("\nJuntar?") { AllowNone = true };
            conf.Keywords.Add("Sim"); conf.Keywords.Add("Nao", "Nao", "Não"); conf.Keywords.Default = "Sim";
            PromptResult rc = ed.GetKeywords(conf);
            if (!(rc.Status == PromptStatus.None || rc.Status == PromptStatus.OK && rc.StringResult == "Sim")) { ed.WriteMessage("\n  Nada mudou."); return; }
        }
        AplicarJuncao(doc, s, m, destino, itens, mudam);
    }

    internal static void AplicarJuncao(Document doc, PavSessao s, ModeloPavimento m, int destino, List<ItemJuntar> itens, List<PavTrecho> mudam)
    {
        Editor ed = doc.Editor;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (ItemJuntar i in itens)
        {
            if (i.Area is AreaAParte a)
            {
                s.Dados.Unioes.RemoveAll(u => m.AreaEm(m.Eixo.PontoLivre(u.Estaca, u.Afast)) is AreaAParte x && x.Id == a.Id);
                s.Dados.Unioes.Add(new AjusteArea(a.Referencia.Estaca, a.Referencia.Afast, destino));
                continue;
            }
            if (i.Continua)
            {
                foreach (PavTrecho t in mudam.Where(t => t.Faixa == i.Faixa)) t.Faixa = destino;
                continue;
            }
            foreach (var (c, d0, d1) in DivisasEntre(m, destino, i.Faixa, i.De, i.Ate))
            {
                var linha = new List<EstAf>();
                for (double x = d0; x < d1 - 1e-6; x += 2.0) linha.Add(new EstAf(x, c.Afast(x)));
                linha.Add(new EstAf(d1, c.Afast(d1)));
                s.Dados.Juncoes.Add(new JuncaoFaixas(linha));
            }
            foreach (PavTrecho t in mudam.Where(t => t.Faixa == i.Faixa && t.Inicio >= i.De - 0.01 && t.Fim <= i.Ate + 0.01)) t.Faixa = destino;
            // areas unidas a faixa juntada, dentro do intervalo, vao junto
            for (int k = 0; k < s.Dados.Unioes.Count; k++)
            {
                AjusteArea u = s.Dados.Unioes[k];
                if (u.Faixa == i.Faixa && u.Estaca >= i.De && u.Estaca <= i.Ate) s.Dados.Unioes[k] = u with { Faixa = destino };
            }
        }
        s.MontarModelo();
        if (s.Modelo is ModeloPavimento novo) PrenderNumeros(s, m, novo, destino, itens.Where(i => i.Faixa > 0).ToList());
        s.Gravar();
        string lista = string.Join("; ", itens.Select(i => i.Nome));
        PluginLog.Info(Modulo, $"Juntar na Faixa {destino}: {lista} em {sw.ElapsedMilliseconds} ms");
        ed.WriteMessage($"\n  Juntado na Faixa {destino}: {lista}. U desfaz; Separar (C3DPAVUNIR) desfaz uma junção de faixas.");
        var redesenhar = s.Dados.Trechos.Where(t => !t.DeArea && (t.Faixa == destino || mudam.Contains(t))
            && itens.Any(i => t.Inicio < i.Ate && t.Fim > i.De)).ToList();
        if (redesenhar.Count > 0 && s.Modelo != null) Redesenhar(doc, s, redesenhar);
        PavSessao.Avisar();
    }

    /// <summary>
    /// Depois da juncao as sequencias mudam (a tira unida liga pedacos das duas faixas) e a numeracao automatica, ou um numero
    /// dado a sequencia inteira, troca o numero de faixas que nao foram juntadas. Cada tira nova recebe o numero que tinha
    /// antes no mesmo lugar (as do intervalo juntado, o do destino), so para ela; o modelo e refeito uma vez.
    /// </summary>
    private static void PrenderNumeros(PavSessao s, ModeloPavimento antes, ModeloPavimento novo, int destino, List<ItemJuntar> faixas)
    {
        int n = 0;
        foreach (Tira t in novo.Faixas)
        {
            double sm = 0.5 * (t.De + t.Ate), om = 0.5 * (t.AfastEsq(sm) + t.AfastDir(sm));
            Tira? a0 = antes.FaixaEm(sm, om);
            bool juntada = a0 != null && (faixas.Any(i => i.Continua && i.Faixa == a0.Numero)
                || faixas.Any(i => !i.Continua && Math.Min(i.Ate, t.Ate) - Math.Max(i.De, t.De) > 0.5 * (t.Ate - t.De))
                    && (a0.Numero == destino || faixas.Any(i => i.Faixa == a0.Numero)));
            int quer = juntada ? destino : antes.FaixaEm(sm, om)?.Numero ?? t.Numero;
            if (quer == t.Numero) continue;
            s.Dados.Numeros.Add(new AjusteFaixa(sm, om, quer, true)); n++;
        }
        if (n > 0) s.MontarModelo();
        PluginLog.Diag(Modulo, $"Juntar: {n} números presos por tira");
    }

    /// <summary>Separar: clique na faixa juntada; a juncao que passa ali sai e a divisa volta.</summary>
    internal static void SepararFaixas(Document doc, PavSessao s)
    {
        Editor ed = doc.Editor;
        if (s.Modelo is not ModeloPavimento m) return;
        if (s.Dados.Juncoes.Count == 0) { ed.WriteMessage("\n  Não há faixas juntadas neste desenho."); return; }
        PromptPointResult pr;
        using (var tela = new PavimentoTela(doc, m))
        {
            tela.Ligar(); tela.Modo = PavimentoTela.Fase.Escolha;
            pr = ed.GetPoint(new PromptPointOptions("\nClique na faixa juntada para separar") { AllowNone = true });
        }
        if (pr.Status != PromptStatus.OK) return;
        Pt p = Wcs(ed, pr.Value);
        EstAf ea = m.Eixo.Projetar(p);
        Tira? f = m.FaixaEm(p);
        if (f == null) { ed.WriteMessage("\n  Clique dentro da faixa juntada."); return; }
        var js = s.Dados.Juncoes.Where(x => x.Linha.Count >= 2 && ea.Estaca >= x.De - 0.01 && ea.Estaca <= x.Ate + 0.01)
            .Where(x => new Cadeia(Cadeia.Divisa, x.Linha).Afast(ea.Estaca) is double o && o > f.AfastEsq(ea.Estaca) && o < f.AfastDir(ea.Estaca)).ToList();
        if (js.Count == 0) { ed.WriteMessage("\n  Nenhuma junção de faixas neste ponto."); return; }
        foreach (JuncaoFaixas j in js) s.Dados.Juncoes.Remove(j);
        double de = js.Min(j => j.De), ate = js.Max(j => j.Ate);
        // numeros presos pela juncao (so da tira) dentro do intervalo saem junto
        s.Dados.Numeros.RemoveAll(a => a.SoTira && a.Estaca >= de - 0.01 && a.Estaca <= ate + 0.01);
        var afetados = s.Dados.Trechos.Where(t => !t.DeArea && t.Faixa == f.Numero && t.Inicio < ate && t.Fim > de).ToList();
        s.MontarModelo();
        s.Gravar();
        ed.WriteMessage($"\n  Junção de {Estaca.Texto(de)} a {Estaca.Texto(ate)} desfeita: a divisa volta a dividir. Confira o número da faixa que voltou (Numerar).");
        if (afetados.Count > 0 && s.Modelo != null) Redesenhar(doc, s, afetados);
        PavSessao.Avisar();
    }
}
