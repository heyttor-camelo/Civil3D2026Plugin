using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Solucao de pavimentacao por faixas de rodagem (etapa 1): delimitacao das areas das solucoes.
/// O usuario escolhe a solucao, clica na faixa (numeros na tela), marca inicio e fim; o plugin fecha a area
/// pelas divisas da sinalizacao (xref) e pelo bordo do pavimento do Corridor (GUIA/Flange) e desenha a hachura.
/// </summary>
public sealed partial class PavimentoCommands
{
    private const string Modulo = "PAVIMENTO";

    /// <summary>Acao pedida pelo painel, executada dentro de um comando (o jeito seguro de mexer no desenho).</summary>
    internal static Action<Document, PavSessao>? AcaoDoPainel;

    private static Document? Doc() => AcApp.DocumentManager.MdiActiveDocument;

    [CommandMethod(C3DCommands.Pavimento.Painel, CommandFlags.Modal)]
    public void Painel()
    {
        try
        {
            Document? doc = Doc();
            if (doc != null) PorLayer(doc, PavSessao.De(doc));
            PavimentoPanel.ShowPanel();
        }
        catch (System.Exception ex) { Falha(ex, "abrir o painel"); }
    }

    /// <summary>
    /// Desenhos de versoes anteriores tinham a cor gravada em cada hachura. Agora a cor e a do layer da solucao
    /// (hachura ByLayer), para valer o que for mudado na legenda ou no Layer Properties. Feito uma vez por desenho.
    /// </summary>
    internal static void PorLayer(Document doc, PavSessao s)
    {
        if (s.Dados.Versao >= 2) return;
        if (s.Dados.Trechos.Count == 0) { s.Dados.Versao = 2; return; }
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            int n = PavimentoHatch.PorLayerNasHachuras(doc.Database, tr, s.Dados.Trechos);
            s.Dados.Versao = 2;
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
            if (n > 0) PluginLog.Info(Modulo, $"{n} hachura(s) passaram a ByLayer (cor pelo layer da solução)");
        }
    }

    /// <summary>Troca a cor de uma solucao: muda a cor do layer dela (as hachuras sao ByLayer).</summary>
    internal static void TrocarCor(Document doc, PavSessao s, PavSolucao sol, Autodesk.AutoCAD.Colors.Color cor)
    {
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            PavimentoHatch.DefinirCor(doc.Database, tr, s.Dados, sol, cor);
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        doc.Editor.WriteMessage($"\n  Solução {sol.Nome}: layer {PavimentoHatch.LayerDe(s.Dados.Config, sol)}, Color {sol.CorTexto}.");
        PluginLog.Info(Modulo, $"Cor da solução {sol.Nome}: {sol.CorTexto}");
    }

    /// <summary>Troca o Lineweight de uma solucao: muda o do layer dela.</summary>
    internal static void TrocarEspessura(Document doc, PavSessao s, PavSolucao sol, int espessura)
    {
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            PavimentoHatch.DefinirEspessura(doc.Database, tr, s.Dados, sol, espessura);
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        doc.Editor.WriteMessage($"\n  Solução {sol.Nome}: layer {PavimentoHatch.LayerDe(s.Dados.Config, sol)}, Lineweight {sol.EspessuraTexto}.");
        PluginLog.Info(Modulo, $"Lineweight da solução {sol.Nome}: {sol.EspessuraTexto}");
    }

    /// <summary>Troca o Hatch pattern de uma solucao e redesenha as hachuras dos trechos dela.</summary>
    internal static void TrocarPadrao(Document doc, PavSessao s, PavSolucao sol, string padrao)
    {
        sol.Padrao = string.IsNullOrWhiteSpace(padrao) ? "SOLID" : padrao.Trim().ToUpperInvariant();
        var trechos = s.Dados.Trechos.Where(t => t.Solucao.Equals(sol.Nome, StringComparison.CurrentCultureIgnoreCase)).ToList();
        doc.Editor.WriteMessage($"\n  Solução {sol.Nome}: Hatch pattern {sol.Padrao}.");
        if (trechos.Count > 0 && Garantir(s, doc.Editor)) Redesenhar(doc, s, trechos);
        else s.Gravar();
        PluginLog.Info(Modulo, $"Hatch pattern da solução {sol.Nome}: {sol.Padrao}");
    }

    [CommandMethod(C3DCommands.Pavimento.Executar, CommandFlags.Modal | CommandFlags.NoHistory)]
    public void Executar()
    {
        Document? doc = Doc();
        Action<Document, PavSessao>? acao = AcaoDoPainel;
        AcaoDoPainel = null;
        if (doc == null || acao == null) return;
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        try { acao(doc, PavSessao.De(doc)); }
        catch (System.Exception ex) { Falha(ex, "executar a ação do painel"); }
        PavSessao.Avisar();
        PluginLog.Info(Modulo, $"Tempo da edição: {relogio.ElapsedMilliseconds} ms");
    }

    [CommandMethod(C3DCommands.Pavimento.Reler, CommandFlags.Modal)]
    public void Reler()
    {
        Document? doc = Doc();
        if (doc == null) return;
        try
        {
            PavSessao s = PavSessao.De(doc);
            LayersDeApoio(doc);
            if (!Garantir(s, doc.Editor, reler: true)) return;
            int n = s.Dados.Trechos.Count;
            if (n > 0)
            {
                var op = new PromptKeywordOptions($"\nRedesenhar as hachuras dos {n} trechos com a geometria lida agora?") { AllowNone = true };
                op.Keywords.Add("Sim"); op.Keywords.Add("Nao", "Nao", "Não");
                op.Keywords.Default = "Sim";
                PromptResult r = doc.Editor.GetKeywords(op);
                if (r.Status == PromptStatus.OK || r.Status == PromptStatus.None)
                    if (r.Status == PromptStatus.None || r.StringResult == "Sim") { Redesenhar(doc, s, s.Dados.Trechos); AvisarSobrepostosTodos(doc.Editor, s); }
            }
        }
        catch (System.Exception ex) { Falha(ex, "ler o desenho"); }
        PavSessao.Avisar();
    }

    [CommandMethod(C3DCommands.Pavimento.Hachuras, CommandFlags.Modal)]
    public void Hachuras()
    {
        Document? doc = Doc();
        if (doc == null) return;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, doc.Editor)) return;
            Redesenhar(doc, s, s.Dados.Trechos);
            AvisarSobrepostosTodos(doc.Editor, s);
        }
        catch (System.Exception ex) { Falha(ex, "redesenhar as hachuras"); }
        PavSessao.Avisar();
    }

    // ------------------------------------------------------------------ trecho novo

    [CommandMethod(C3DCommands.Pavimento.Trecho, CommandFlags.Modal)]
    public void Trecho()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed)) return;
            if (s.Solucao() == null) { ed.WriteMessage("\nCadastre uma solução em C3DPAVIMENTO > Soluções."); return; }
            if (s.Dados.Solucao(s.SolucaoAtual) == null) s.SolucaoAtual = s.Solucao()!.Nome;
            (int Faixa, EstAf? Area)? alvo = AlvoTrecho;
            AlvoTrecho = null;
            bool fim = false;
            // o modelo e refeito quando uma area e unida a uma faixa: a tela e montada de novo com o modelo novo
            while (!fim && s.Modelo != null)
            {
            ModeloPavimento m = s.Modelo;
            using var tela = new PavimentoTela(doc, m);
            tela.Ligar();
            while (ReferenceEquals(m, s.Modelo))
            {
                PavSolucao sol = s.Solucao()!;
                tela.SoParteNova = s.ModoAtual == PavTrecho.Fatia;
                tela.Modo = PavimentoTela.Fase.Escolha;
                tela.LimparPrevia();
                // alvo ja escolhido no painel (botao direito na faixa ou na area): vai direto para as estacas
                if (alvo is { } pedido)
                {
                    alvo = null;
                    int nFaixa = pedido.Faixa; EstAf? refArea = pedido.Area;
                    AreaAParte? pre = refArea is EstAf ea ? m.AreaEm(m.Eixo.PontoLivre(ea)) : null;
                    bool feito = pre != null ? TrechoDeArea(doc, s, tela, pre, sol)
                        : nFaixa > 0 && m.NumerosDeFaixa.Contains(nFaixa) && TrechoDeFaixa(doc, s, tela, nFaixa, sol);
                    if (feito) PavSessao.Avisar();
                    continue;
                }
                string limite = (s.ModoAtual == PavTrecho.Fatia ? "alargamento" : "faixa inteira") + (s.CheiaAtual ? ", largura cheia" : "");
                var op = new PromptPointOptions($"\nSolução {sol.Nome}, {limite}. Clique na faixa ou na área") { AllowNone = true };
                op.Keywords.Add("Solucao", "Solucao", "Solução");
                op.Keywords.Add("Limite");
                op.Keywords.Add("Cheia");
                PromptPointResult pr = ed.GetPoint(op);
                if (pr.Status == PromptStatus.Keyword)
                {
                    if (pr.StringResult == "Solucao") EscolherSolucao(ed, s);
                    else if (pr.StringResult == "Cheia")
                    {
                        s.CheiaAtual = !s.CheiaAtual;
                        ed.WriteMessage(s.CheiaAtual
                            ? "\n  Largura cheia: o trecho novo fica com a largura inteira e interrompe os outros trechos no mesmo lugar."
                            : "\n  Largura cheia desligada.");
                    }
                    else EscolherLimite(ed, s);
                    continue;
                }
                if (pr.Status != PromptStatus.OK) { fim = true; break; }
                Pt p = Wcs(ed, pr.Value);
                Tira? faixa = m.FaixaEm(p);
                AreaAParte? area = faixa == null ? m.AreaEm(p) : null;
                if (faixa == null && area == null)
                {
                    ed.WriteMessage("\n  Nenhuma faixa nem área de pavimento neste ponto.");
                    continue;
                }
                // area unida a uma faixa: o clique nela vale como clique na faixa
                int numero = faixa?.Numero ?? (area!.UnidaAFaixa > 0 && m.NumerosDeFaixa.Contains(area.UnidaAFaixa) ? area.UnidaAFaixa : 0);
                if (numero > 0) { if (!TrechoDeFaixa(doc, s, tela, numero, sol)) continue; }
                else if (!TrechoDeArea(doc, s, tela, area!, sol)) continue;
                PavSessao.Avisar();
            }
            }
        }
        catch (System.Exception ex) { Falha(ex, "criar o trecho"); }
        PavSessao.Avisar();
    }

    private static bool TrechoDeFaixa(Document doc, PavSessao s, PavimentoTela tela, int numero, PavSolucao sol)
    {
        Editor ed = doc.Editor;
        tela.Medir = null;
        ModeloPavimento m = s.Modelo!;
        var tiras = m.Faixas.Where(t => t.Numero == numero).ToList();
        // com area unida (abertura de canteiro, boca de rua) o trecho pode ir ate o fim dela
        (double de, double ate) = m.ExtensaoDaFaixa(numero) ?? (tiras.Min(t => t.De), tiras.Max(t => t.Ate));
        bool fatia = s.ModoAtual == PavTrecho.Fatia;
        tela.Prender = x => Math.Clamp(x, de, ate);
        tela.Transversal = x =>
        {
            Tira? t = tiras.FirstOrDefault(u => u.Cobre(x));
            return t == null ? null : (m.Eixo.Ponto(x, t.AfastEsq(x)), m.Eixo.Ponto(x, t.AfastDir(x)));
        };
        tela.CorPrevia = Math.Clamp(sol.Cor, 1, 255);
        tela.CorSolucao = PavCor.De(sol);
        tela.Titulo = "Faixa " + numero;

        if (!PedirEstaca(ed, m, tela, PavimentoTela.Fase.Inicio, $"\nFaixa {numero}: início do trecho", de, ate, out double s1)) return false;
        tela.Previa = x => Math.Abs(x - s1) < 0.01 ? null : fatia ? m.FatiaNovaFaixa(numero, s1, x) : m.RegiaoFaixa(numero, s1, x);
        if (!PedirEstaca(ed, m, tela, PavimentoTela.Fase.Fim, "\nFim do trecho", de, ate, out double s2, s1)) return false;
        if (Math.Abs(s2 - s1) < 0.01) { ed.WriteMessage("\n  Início e fim na mesma estaca."); return false; }
        if (s2 < s1) (s1, s2) = (s2, s1);
        if (fatia && m.IntervalosDoAlargamento(numero, s1, s2) is { Count: > 0 } p && (p[0].De > s1 + 0.01 || p[^1].Ate < s2 - 0.01))
        {
            // Alargamento: o trecho fica onde a parte nova esta (lancado na faixa inteira, mostrava a faixa toda; 30/12/2026)
            ed.WriteMessage($"\n  Parte nova de {Estaca.Texto(p[0].De)} a {Estaca.Texto(p[^1].Ate)}: o trecho fica nesse intervalo.");
            s1 = p[0].De; s2 = p[^1].Ate;
        }

        var t = new PavTrecho { Solucao = sol.Nome, Faixa = numero, Inicio = s1, Fim = s2, Modo = s.ModoAtual, LarguraCheia = s.CheiaAtual };
        return Criar(doc, s, t);
    }

    private static bool TrechoDeArea(Document doc, PavSessao s, PavimentoTela tela, AreaAParte a, PavSolucao sol)
    {
        Editor ed = doc.Editor;
        tela.Medir = null;
        ModeloPavimento m = s.Modelo!;
        if (a.UnidaAFaixa > 0)
        {
            ed.WriteMessage($"\n  A área {a.Codigo} está unida à faixa {a.UnidaAFaixa}: clique na faixa, ou isole a área (C3DPAVUNIR).");
            return false;
        }
        var op = new PromptKeywordOptions($"\nÁrea {a.Codigo} ({Estaca.N(a.Area.Area, "0.0")} m²)") { AllowNone = true };
        op.Keywords.Add("Inteira"); op.Keywords.Add("Trecho"); op.Keywords.Add("Unir");
        op.Keywords.Default = "Inteira";
        PromptResult r = ed.GetKeywords(op);
        if (r.Status != PromptStatus.OK && r.Status != PromptStatus.None) return false;
        string esc = r.Status == PromptStatus.None ? "Inteira" : r.StringResult;
        if (esc == "Unir") { UnirArea(doc, s, a); return false; }

        var t = new PavTrecho
        {
            Solucao = sol.Nome, Faixa = 0, AreaCodigo = a.Codigo,
            AreaEstaca = a.Referencia.Estaca, AreaAfast = a.Referencia.Afast,
            Inicio = a.De, Fim = a.Ate, Modo = s.ModoAtual, LarguraCheia = s.CheiaAtual,
        };
        if (esc == "Trecho")
        {
            bool fatia = s.ModoAtual == PavTrecho.Fatia;
            tela.CorPrevia = Math.Clamp(sol.Cor, 1, 255);
            tela.CorSolucao = PavCor.De(sol);
            tela.Titulo = "Área " + a.Codigo;
            // sentido do percurso: pelas estacas do eixo (como sempre) ou por uma direcao escolhida (29/12/2026)
            if (!PedirSentido(ed, m, a, out SentidoArea? sentido)) return false;
            if (sentido is SentidoArea sen) return TrechoNoSentido(doc, s, tela, a, sen, t, fatia);
            tela.Prender = x => Math.Clamp(x, a.De, a.Ate);
            tela.Transversal = x => (m.Eixo.Ponto(x, a.AfastMin), m.Eixo.Ponto(x, a.AfastMax));
            if (!PedirEstaca(ed, m, tela, PavimentoTela.Fase.Inicio, $"\nÁrea {a.Codigo}: início do trecho", a.De, a.Ate, out double s1)) return false;
            tela.Previa = x => Math.Abs(x - s1) < 0.01 ? null : fatia ? m.FatiaNovaArea(a, s1, x) : m.RegiaoArea(a, s1, x);
            if (!PedirEstaca(ed, m, tela, PavimentoTela.Fase.Fim, "\nFim do trecho", a.De, a.Ate, out double s2, s1)) return false;
            if (Math.Abs(s2 - s1) < 0.01) { ed.WriteMessage("\n  Início e fim na mesma estaca."); return false; }
            t.Inicio = Math.Min(s1, s2); t.Fim = Math.Max(s1, s2);
        }
        return Criar(doc, s, t);
    }

    /// <summary>
    /// Sentido em que o trecho percorre a area: Eixo (padrao, estacas do eixo principal), Pontos (origem e direcao, com
    /// Osnap/Ortho/Polar), Objeto (direcao de uma linha, polyline ou arco, ate dentro de XREF), Longo e Atravessado (lado maior e
    /// menor da propria area). Devolve false se cancelou; sentido nulo = Eixo.
    /// </summary>
    private static bool PedirSentido(Editor ed, ModeloPavimento m, AreaAParte a, out SentidoArea? sentido)
    {
        sentido = null;
        var op = new PromptKeywordOptions("\nSentido do trecho na área") { AllowNone = true };
        foreach (string k in new[] { "Eixo", "Pontos", "Objeto", "Longo", "Atravessado" }) op.Keywords.Add(k);
        op.Keywords.Default = "Eixo";
        PromptResult r = ed.GetKeywords(op);
        if (r.Status != PromptStatus.OK && r.Status != PromptStatus.None) return false;
        string esc = r.Status == PromptStatus.None ? "Eixo" : r.StringResult;
        Pt DirEixo(Pt p) { double d = m.Eixo.Direcao(m.Eixo.Projetar(p).Estaca); return new Pt(Math.Cos(d), Math.Sin(d)); }
        switch (esc)
        {
            case "Eixo": return true;
            case "Longo":
            case "Atravessado":
                sentido = SentidoArea.DaArea(a.Area, esc == "Longo", DirEixo, q => m.Eixo.Ponto(m.Eixo.Projetar(q).Estaca, 0));
                break;
            case "Pontos":
            {
                PromptPointResult p1 = ed.GetPoint(new PromptPointOptions("\nOrigem do sentido"));
                if (p1.Status != PromptStatus.OK) return false;
                var o2 = new PromptPointOptions("\nDireção do sentido (clique ou ângulo, ex.: <30)") { UseBasePoint = true, BasePoint = p1.Value, UseDashedLine = true };
                PromptPointResult p2 = ed.GetPoint(o2);
                if (p2.Status != PromptStatus.OK) return false;
                Pt a1 = Wcs(ed, p1.Value), a2 = Wcs(ed, p2.Value);
                if (Math.Abs(a2.X - a1.X) + Math.Abs(a2.Y - a1.Y) < 1e-6) { ed.WriteMessage("\n  Os dois pontos são o mesmo."); return false; }
                sentido = new SentidoArea(a1.X, a1.Y, Math.Atan2(a2.Y - a1.Y, a2.X - a1.X));
                break;
            }
            case "Objeto":
            {
                var oe = new PromptNestedEntityOptions("\nLinha, polyline ou arco com a direção (vale dentro de XREF)") { AllowNone = false };
                PromptNestedEntityResult pe = ed.GetNestedEntity(oe);
                if (pe.Status != PromptStatus.OK) return false;
                using (Autodesk.AutoCAD.DatabaseServices.Transaction tr = ed.Document.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(pe.ObjectId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead) is not Autodesk.AutoCAD.DatabaseServices.Curve c)
                    {
                        ed.WriteMessage("\n  O objeto não é uma linha, polyline ou arco.");
                        return false;
                    }
                    Matrix3d x = pe.Transform;
                    Point3d clique = pe.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem).TransformBy(x.Inverse());
                    Point3d q = c.GetClosestPointTo(clique, false);
                    Vector3d d = Tangente(c, q).TransformBy(x);
                    q = q.TransformBy(x);
                    if (d.Length < 1e-9) { ed.WriteMessage("\n  Não consegui ler a direção do objeto."); return false; }
                    double ang = Math.Atan2(d.Y, d.X);
                    // no sentido das estacas do eixo, como os outros
                    Pt e = DirEixo(new Pt(q.X, q.Y));
                    if (Math.Cos(ang) * e.X + Math.Sin(ang) * e.Y < 0) ang += Math.PI;
                    sentido = new SentidoArea(q.X, q.Y, SentidoArea.Normalizar(ang));
                }
                break;
            }
        }
        if (sentido is not SentidoArea sen) return true;
        // distancias a partir do comeco da area no sentido
        var lim = sen.Limites(a.Area);
        Pt o = sen.Ponto(lim.DMin);
        sentido = new SentidoArea(o.X, o.Y, sen.Angulo);
        ed.WriteMessage($"\n  Sentido {Estaca.N(SentidoArea.Normalizar(sen.Angulo) * 180 / Math.PI, "0.0")}°: a área tem {Estaca.N(lim.DMax - lim.DMin, "0.00")} m nele.");
        return true;
    }

    /// <summary>
    /// Direcao da curva no ponto (que esta sobre ela). GetFirstDerivative(ponto) recusa o ponto do GetClosestPointTo
    /// (eInvalidInput, visto na bancada): vai pelo parametro e, se falhar, pela corda de dois pontos vizinhos.
    /// </summary>
    private static Vector3d Tangente(Autodesk.AutoCAD.DatabaseServices.Curve c, Point3d q)
    {
        try { return c.GetFirstDerivative(c.GetParameterAtPoint(q)); }
        catch (Autodesk.AutoCAD.Runtime.Exception) { }
        double l = c.GetDistanceAtParameter(c.EndParam), d0;
        try { d0 = c.GetDistAtPoint(q); } catch (Autodesk.AutoCAD.Runtime.Exception) { return c.EndPoint - c.StartPoint; }
        double h = Math.Min(0.05, l / 4);
        Point3d a = c.GetPointAtDist(Math.Clamp(d0 - h, 0, l)), b = c.GetPointAtDist(Math.Clamp(d0 + h, 0, l));
        return b - a;
    }

    /// <summary>Trecho de area com sentido proprio: inicio e fim ao longo dele, com a previa da parte hachurada e o m2.</summary>
    private static bool TrechoNoSentido(Document doc, PavSessao s, PavimentoTela tela, AreaAParte a, SentidoArea sen, PavTrecho t, bool fatia)
    {
        Editor ed = doc.Editor;
        ModeloPavimento m = s.Modelo!;
        var (d0, d9, l1, l2) = sen.Limites(a.Area);
        d0 = Math.Round(d0, 2); d9 = Math.Round(d9, 2);
        tela.Medir = p => sen.Medir(p);
        tela.Prender = x => Math.Clamp(x, d0, d9);
        tela.Transversal = x => (sen.Ponto(x, l1 - 0.5), sen.Ponto(x, l2 + 0.5));
        tela.Previa = null;
        if (!PedirDistancia(ed, sen, tela, PavimentoTela.Fase.Inicio, $"\nÁrea {a.Codigo}: início do trecho (clique, ou distância desde o começo da área)", d0, d9, null, out double i1, out Point3d clique)) return false;
        tela.Previa = x => Math.Abs(x - i1) < 0.01 ? null : fatia ? m.FatiaNovaArea(a, sen, i1, x) : m.RegiaoArea(a, sen, i1, x);
        if (!PedirDistancia(ed, sen, tela, PavimentoTela.Fase.Fim, "\nFim do trecho (clique, ou extensão)", d0, d9, (i1, clique), out double i2, out _)) return false;
        if (Math.Abs(i2 - i1) < 0.01) { ed.WriteMessage("\n  Início e fim no mesmo lugar."); return false; }
        t.SentidoAng = sen.Angulo; t.SentidoX = sen.X; t.SentidoY = sen.Y;
        t.DistIni = Math.Round(Math.Min(i1, i2), 2); t.DistFim = Math.Round(Math.Max(i1, i2), 2);
        // estacas que o pedaco toca: o diagrama e a planilha mostram o trecho por elas
        if (m.EstacasDa(m.RegiaoArea(a, sen, t.DistIni, t.DistFim)) is var (de, ate)) { t.Inicio = Math.Round(de, 2); t.Fim = Math.Round(ate, 2); }
        return Criar(doc, s, t);
    }

    /// <summary>
    /// Distancia ao longo do sentido: clique (projetado nele) ou numero digitado (no inicio, desde o comeco da area; no fim,
    /// a extensao a partir do inicio, negativa para tras).
    /// </summary>
    private static bool PedirDistancia(Editor ed, SentidoArea sen, PavimentoTela tela, PavimentoTela.Fase fase, string texto,
        double de, double ate, (double D, Point3d P)? inicio, out double d, out Point3d clique)
    {
        d = 0; clique = Point3d.Origin;
        while (true)
        {
            tela.Modo = fase;
            var op = new PromptPointOptions(texto) { AllowNone = false, AllowArbitraryInput = true };
            if (inicio is var (_, bp)) { op.UseBasePoint = true; op.BasePoint = bp.TransformBy(ed.CurrentUserCoordinateSystem.Inverse()); op.UseDashedLine = true; }
            PromptPointResult pr = ed.GetPoint(op);
            if (pr.Status == PromptStatus.OK)
            {
                clique = pr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                d = Math.Clamp(sen.Medir(Wcs(ed, pr.Value)), de, ate);
            }
            else if (pr.Status == PromptStatus.Keyword
                && double.TryParse(pr.StringResult.Replace(',', '.').TrimEnd('m'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v))
            {
                d = Math.Clamp(inicio is var (b, _) ? b + v : de + v, de, ate);
                Pt w = sen.Ponto(d);
                clique = new Point3d(w.X, w.Y, 0);
            }
            else if (pr.Status == PromptStatus.Keyword) { ed.WriteMessage("\n  Digite a distância em metros (ex.: 12,5)."); continue; }
            else { tela.Modo = PavimentoTela.Fase.Escolha; return false; }
            ed.WriteMessage($"\n  {Estaca.N(d - de, "0.00")} m desde o começo da área" + (inicio is var (b2, _) ? $" (extensão {Estaca.N(Math.Abs(d - b2), "0.00")} m)" : ""));
            return true;
        }
    }

    /// <summary>Pede uma estaca: clique no desenho (a tela mostra a marca / a area ao vivo) ou digitada (opcao Estaca).</summary>
    private static bool PedirEstaca(Editor ed, ModeloPavimento m, PavimentoTela tela, PavimentoTela.Fase fase, string texto,
        double de, double ate, out double s, double? inicio = null)
    {
        s = 0;
        if (inicio is null) _clique = null;
        if (inicio is double b)
        {
            // fim do trecho: campo Extensao do Dynamic Input (a partir do inicio), estaca digitada ou clique
            tela.Modo = fase;
            double? v = new EntradaEstaca
            {
                Mensagem = texto + " (clique, extensão no campo ou estaca)", De = de, Ate = ate, Base = b,
                Ler = q => LugarNaPlanta(m, q),
                PontoBase = _clique ?? PontoNoEixo(m, b), NomeEstaca = "Estaca final",
            }.Pedir(ed);
            if (v is not double fim) { tela.Modo = PavimentoTela.Fase.Escolha; return false; }
            s = fim;
            return true;
        }
        while (true)
        {
            tela.Modo = fase;
            var op = new PromptPointOptions(texto) { AllowNone = false, AllowArbitraryInput = true };
            op.Keywords.Add("Estaca");
            PromptPointResult pr = ed.GetPoint(op);
            if (pr.Status == PromptStatus.OK)
            {
                _clique = pr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                s = Math.Clamp(m.Eixo.Projetar(Wcs(ed, pr.Value)).Estaca, de, ate);
                ed.WriteMessage("\n  Estaca " + Estaca.Texto(s));
                return true;
            }
            if (pr.Status != PromptStatus.Keyword) { tela.Modo = PavimentoTela.Fase.Escolha; return false; }
            // estaca digitada direto no pedido do ponto (27+15,40 ou 555,40m)
            if (pr.StringResult != "Estaca")
            {
                if (!Estaca.Ler(pr.StringResult, out double dig)) { ed.WriteMessage("\n  Não entendi a estaca."); continue; }
                s = Math.Clamp(dig, de, ate);
                ed.WriteMessage("\n  Estaca " + Estaca.Texto(s));
                return true;
            }
            var os = new PromptStringOptions($"\nEstaca (ex.: 27+15,40; ou em metros: 555,40m), entre {Estaca.Texto(de)} e {Estaca.Texto(ate)}: ") { AllowSpaces = false };
            PromptResult rs = ed.GetString(os);
            if (rs.Status != PromptStatus.OK) continue;
            if (!Estaca.Ler(rs.StringResult, out double v)) { ed.WriteMessage("\n  Não entendi a estaca."); continue; }
            if (v < de - 0.005 || v > ate + 0.005) ed.WriteMessage($"\n  Fora do alvo: ajustada para o limite.");
            s = Math.Clamp(v, de, ate);
            return true;
        }
    }

    // ponto clicado no inicio do trecho novo: base da distancia digitada no fim
    private static Point3d? _clique;

    internal static Point3d PontoNoEixo(ModeloPavimento m, double estaca)
    {
        Pt p = m.Eixo.Ponto(estaca, 0);
        return new Point3d(p.X, p.Y, 0);
    }

    /// <summary>Estaca do cursor em planta e os pontos das estacas no afastamento do cursor (para a cota da extensao).</summary>
    internal static LugarEstaca? LugarNaPlanta(ModeloPavimento m, Point3d q)
    {
        EstAf p = m.Eixo.Projetar(new Pt(q.X, q.Y));
        double af = p.Afast;
        return new LugarEstaca(p.Estaca, x => { Pt w = m.Eixo.Ponto(x, af); return new Point3d(w.X, w.Y, q.Z); });
    }

    internal static bool Criar(Document doc, PavSessao s, PavTrecho t)
    {
        Editor ed = doc.Editor;
        Regiao? reg = s.RegiaoDoTrecho(t);
        if (reg == null || reg.Vazia || reg.Area < 0.01)
        {
            ed.WriteMessage(t.Modo == PavTrecho.Fatia
                ? "\n  Sem alargamento entre o bordo existente e o bordo do pavimento neste trecho."
                : "\n  Sem área de pavimento neste trecho.");
            return false;
        }
        // mesmo limite na mesma faixa = area contada duas vezes; limites diferentes nao: o Alargamento prevalece
        List<PavTrecho> sobre = Sobrepostos(s, t);
        t.Id = s.Dados.ProximoId++;
        PlacasPed? placas;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            s.Referenciar(t);
            placas = s.PlacasDoTrecho(t, reg);
            PavimentoHatch.Desenhar(doc.Database, tr, s.Dados, t, reg, s.PontasDoTrecho(t, reg), placas);
            s.Dados.Trechos.Add(t);
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        ed.WriteMessage($"\n  Trecho {t.Id}: {t.Solucao}, {t.AlvoTexto}, {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}, " +
            $"{Estaca.N(t.Fim - t.Inicio, "0.00")} m, {Estaca.N(t.Area, "0.0")} m²." +
            (placas != null ? $" {placas.Placas} placa(s) de {Estaca.N(placas.ComprimentoEixo, "0.00")} m {(t.SentidoDe() != null ? "no sentido" : "pelo eixo")}." : ""));
        AvisarSobrepostos(ed, t, sobre);
        // o Alargamento prevalece: os trechos de faixa inteira no mesmo lugar ficam so com a parte existente
        if (t.Modo == PavTrecho.Fatia || t.LarguraCheia)
        {
            List<PavTrecho> dep = s.Dependentes(new[] { t });
            if (dep.Count > 0)
                Redesenhar(doc, s, dep, $"\n  {(t.LarguraCheia ? "Largura cheia" : "Alargamento")} descontado do trecho {string.Join(", ", dep.Select(o => o.Id + " (" + o.Solucao + ")"))}.");
        }
        PluginLog.Info(Modulo, $"Trecho {t.Id} criado: {t.Solucao}, {t.AlvoTexto}, {Estaca.N(t.Inicio, "0.00")}-{Estaca.N(t.Fim, "0.00")}, {Estaca.N(t.Area, "0.00")} m2, modo {t.Modo}");
        return true;
    }

    /// <summary>Trechos do mesmo limite no mesmo lugar da mesma faixa (ou area): a area conta duas vezes.</summary>
    internal static List<PavTrecho> Sobrepostos(PavSessao s, PavTrecho t)
        => s.Dados.Trechos.Where(o => !ReferenceEquals(o, t) && o.Id != t.Id && o.Modo == t.Modo && o.DeArea == t.DeArea && !o.LarguraCheia && !t.LarguraCheia
            && (t.DeArea ? o.AreaCodigo == t.AreaCodigo : o.Faixa == t.Faixa)
            && o.Inicio < t.Fim - 0.01 && o.Fim > t.Inicio + 0.01).ToList();

    internal static void AvisarSobrepostos(Editor ed, PavTrecho t, List<PavTrecho> sobre)
    {
        if (sobre.Count == 0) return;
        ed.WriteMessage($"\n  Atenção: o trecho {t.Id} ({t.Solucao}) sobrepõe o trecho {string.Join(", ", sobre.Select(o => o.Id + " (" + o.Solucao + ")"))} " +
            $"em {t.AlvoTexto}, com o mesmo limite: a área conta duas vezes.");
        PluginLog.Aviso(Modulo, $"Trecho {t.Id} sobrepõe {string.Join(", ", sobre.Select(o => o.Id))} em {t.AlvoTexto} (mesmo limite)");
    }

    private static void EscolherSolucao(Editor ed, PavSessao s)
    {
        List<PavSolucao> lista = s.Dados.Solucoes.ToList();
        if (lista.Count == 0) { ed.WriteMessage("\n  Nenhuma solução cadastrada (cadastre em C3DPAVIMENTO > Soluções)."); return; }
        // lista de opcoes da linha de comando (clique ou digite); nome que nao serve de opcao cai na pergunta por texto
        List<(string Chave, string Exibir)>? chaves = ChavesDeOpcao(lista.Select(x => x.Nome).ToList());
        if (chaves != null)
        {
            try
            {
                var op = new PromptKeywordOptions("\nSolução") { AllowNone = true };
                for (int i = 0; i < lista.Count; i++) op.Keywords.Add(chaves[i].Chave, chaves[i].Chave, chaves[i].Exibir);
                int atual = lista.FindIndex(x => x.Nome.Equals(s.Solucao()?.Nome, StringComparison.CurrentCultureIgnoreCase));
                if (atual >= 0) op.Keywords.Default = chaves[atual].Chave;
                PromptResult rk = ed.GetKeywords(op);
                if (rk.Status != PromptStatus.OK || string.IsNullOrEmpty(rk.StringResult)) return;
                int k = chaves.FindIndex(c => c.Chave.Equals(rk.StringResult, StringComparison.OrdinalIgnoreCase));
                if (k >= 0) s.SolucaoAtual = lista[k].Nome;
                return;
            }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Lista de soluções na linha de comando", ex); }
        }
        ed.WriteMessage("\n  Soluções: " + string.Join(", ", lista.Select(x => x.Nome)));
        var ops = new PromptStringOptions($"\nSolução <{s.Solucao()?.Nome}>: ") { AllowSpaces = true };
        PromptResult r = ed.GetString(ops);
        if (r.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(r.StringResult)) return;
        string nome = r.StringResult.Trim();
        PavSolucao? sol = s.Dados.Solucao(nome)
            ?? s.Dados.Solucoes.FirstOrDefault(x => x.Nome.StartsWith(nome, StringComparison.CurrentCultureIgnoreCase));
        if (sol == null) { ed.WriteMessage("\n  Solução não cadastrada (cadastre em C3DPAVIMENTO > Soluções)."); return; }
        s.SolucaoAtual = sol.Nome;
    }

    /// <summary>
    /// Nomes como opcoes da linha de comando: sem espaco nem acento na chave ("Tipo 1" = Tipo1, "Implantação" =
    /// Implantacao), o nome sem espaco no que aparece. Nulo quando algum nome nao da chave ou duas chaves coincidem.
    /// </summary>
    internal static List<(string Chave, string Exibir)>? ChavesDeOpcao(IReadOnlyList<string> nomes)
    {
        if (nomes.Count == 0 || nomes.Count > 24) return null;
        var r = new List<(string, string)>();
        var usadas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string nome in nomes)
        {
            var chave = new System.Text.StringBuilder(); var exibir = new System.Text.StringBuilder();
            foreach (char c in nome.Normalize(System.Text.NormalizationForm.FormD))
            {
                var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                if (c < 128 && (char.IsLetterOrDigit(c) || c == '_' || c == '-')) chave.Append(c);
            }
            foreach (char c in nome)
                if (char.IsLetterOrDigit(c) || c == '_' || c == '-') exibir.Append(c);
            if (chave.Length == 0 || exibir.Length == 0 || !usadas.Add(chave.ToString())) return null;
            r.Add((chave.ToString(), exibir.ToString()));
        }
        return r;
    }

    private static void EscolherLimite(Editor ed, PavSessao s)
    {
        var op = new PromptKeywordOptions("\nLimite") { AllowNone = true };
        op.Keywords.Add("Inteira"); op.Keywords.Add("Alargamento");
        op.Keywords.Default = s.ModoAtual == PavTrecho.Fatia ? "Alargamento" : "Inteira";
        PromptResult r = ed.GetKeywords(op);
        if (r.Status != PromptStatus.OK) return;
        s.ModoAtual = r.StringResult == "Alargamento" ? PavTrecho.Fatia : PavTrecho.Inteira;
        if (s.ModoAtual == PavTrecho.Fatia && (s.Leitura?.Existente ?? 0) == 0)
            ed.WriteMessage("\n  Atenção: nenhuma linha de bordo existente foi lida (confira o layer em C3DPAVIMENTO > Configuração).");
    }

    // ------------------------------------------------------------------ numerar / unir / apagar

    [CommandMethod(C3DCommands.Pavimento.Numerar, CommandFlags.Modal)]
    public void Numerar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed)) return;
            while (true)
            {
                ModeloPavimento m = s.Modelo!;
                Tira? faixa;
                using (var tela = new PavimentoTela(doc, m))
                {
                    tela.Ligar(); tela.Modo = PavimentoTela.Fase.Escolha;
                    PromptPointResult pr = ed.GetPoint(new PromptPointOptions("\nClique na faixa para trocar o número") { AllowNone = true });
                    if (pr.Status != PromptStatus.OK) break;
                    Pt p = Wcs(ed, pr.Value);
                    faixa = m.FaixaEm(p);
                    if (faixa == null) { ed.WriteMessage("\n  Nenhuma faixa neste ponto."); continue; }
                }
                var oi = new PromptIntegerOptions($"\nNúmero novo da faixa {faixa.Numero}") { AllowNone = true, LowerLimit = 1, UpperLimit = 99, DefaultValue = faixa.Numero, UseDefaultValue = true };
                PromptIntegerResult ri = ed.GetInteger(oi);
                if (ri.Status != PromptStatus.OK || ri.Value == faixa.Numero) continue;
                Renumerar(doc, s, faixa, ri.Value);
                PavSessao.Avisar();
                if (s.Modelo == null) break;
            }
        }
        catch (System.Exception ex) { Falha(ex, "numerar as faixas"); }
        PavSessao.Avisar();
    }

    /// <summary>Troca o numero de uma faixa (da sequencia inteira dela); os trechos ja lancados acompanham.</summary>
    internal static void Renumerar(Document doc, PavSessao s, Tira faixa, int novo)
    {
        ModeloPavimento m = s.Modelo!;
        int antigo = faixa.Numero, seq = faixa.Sequencia;
        if (novo == antigo) return;
        var daSeq = m.Faixas.Where(t => t.Sequencia == seq).ToList();
        double meio = 0.5 * (faixa.De + faixa.Ate);
        var levam = s.Dados.Trechos.Where(t => !t.DeArea && t.Faixa == antigo
            && daSeq.Any(u => u.Cobre(0.5 * (t.Inicio + t.Fim)))).ToList();
        s.Dados.Numeros.RemoveAll(a => { Tira? u = m.FaixaEm(a.Estaca, a.Afast); return u != null && u.Sequencia == seq; });
        s.Dados.Numeros.Add(new AjusteFaixa(meio, 0.5 * (faixa.AfastEsq(meio) + faixa.AfastDir(meio)), novo));
        foreach (PavTrecho t in levam) t.Faixa = novo;
        s.MontarModelo();
        s.Gravar();
        doc.Editor.WriteMessage($"\n  Faixa {antigo} agora é {novo}" + (levam.Count > 0 ? $" ({levam.Count} trechos acompanharam)." : "."));
        PluginLog.Info(Modulo, $"Faixa {antigo} renumerada para {novo} ({levam.Count} trechos)");
    }

    /// <summary>
    /// Juntar: clique na faixa de destino e depois nas areas e faixas vizinhas que passam a ser dela (Enter aplica). Clique
    /// primeiro numa area: so ela, unida a uma faixa pelo numero ou isolada (como ate a 2.224). Separar desfaz uma juncao.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Unir, CommandFlags.Modal)]
    public void Unir()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed)) return;
            while (s.Modelo != null)
            {
                ModeloPavimento m = s.Modelo;
                PromptPointResult pr;
                using (var tela = new PavimentoTela(doc, m))
                {
                    tela.Ligar(); tela.Modo = PavimentoTela.Fase.Escolha;
                    var op = new PromptPointOptions("\nClique na faixa de destino (ou numa área para unir/isolar só ela)") { AllowNone = true };
                    op.Keywords.Add("Separar"); op.AppendKeywordsToMessage = true;
                    pr = ed.GetPoint(op);
                }
                if (pr.Status == PromptStatus.Keyword) { SepararFaixas(doc, s); continue; }
                if (pr.Status != PromptStatus.OK) break;
                Pt p = Wcs(ed, pr.Value);
                if (m.AreaEm(p) is AreaAParte a) { UnirArea(doc, s, a); continue; }
                if (m.FaixaEm(p) is Tira f) { JuntarNaFaixa(doc, s, f.Numero); break; }
                ed.WriteMessage("\n  Clique dentro de uma faixa ou de uma área.");
            }
        }
        catch (System.Exception ex) { Falha(ex, "juntar"); }
        PavSessao.Avisar();
    }

    private static void UnirArea(Document doc, PavSessao s, AreaAParte a)
    {
        Editor ed = doc.Editor;
        ModeloPavimento m = s.Modelo!;
        int padrao = a.UnidaAFaixa > 0 ? 0 : a.FaixaVizinha;
        var oi = new PromptIntegerOptions($"\nÁrea {a.Codigo}: número da faixa que abrange a área (0 = isolada)")
        { AllowNone = true, LowerLimit = 0, UpperLimit = 99, DefaultValue = padrao, UseDefaultValue = true };
        PromptIntegerResult ri = ed.GetInteger(oi);
        if (ri.Status != PromptStatus.OK) return;
        AplicarUniao(doc, s, a, ri.Value);
    }

    /// <summary>Une a area a uma faixa (a faixa passa a abranger a area) ou isola (faixa 0). Redesenha os trechos afetados.</summary>
    internal static void AplicarUniao(Document doc, PavSessao s, AreaAParte a, int faixa)
    {
        Editor ed = doc.Editor;
        ModeloPavimento m = s.Modelo!;
        if (faixa > 0 && !m.NumerosDeFaixa.Contains(faixa)) { ed.WriteMessage("\n  Não existe faixa com esse número."); return; }
        s.Dados.Unioes.RemoveAll(u => { AreaAParte? x = m.AreaEm(m.Eixo.PontoLivre(u.Estaca, u.Afast)); return x != null && x.Id == a.Id; });
        if (faixa > 0) s.Dados.Unioes.Add(new AjusteArea(a.Referencia.Estaca, a.Referencia.Afast, faixa));
        s.MontarModelo();
        s.Gravar();
        ed.WriteMessage(faixa > 0 ? $"\n  Área {a.Codigo} unida à faixa {faixa}." : $"\n  Área {a.Codigo} isolada.");
        // trechos da faixa que passam por ali mudam de area: redesenha so esses
        var afetados = s.Dados.Trechos.Where(t => !t.DeArea && t.Inicio < a.Ate && t.Fim > a.De).ToList();
        if (afetados.Count > 0 && s.Modelo != null) Redesenhar(doc, s, afetados);
        PavSessao.Avisar();
    }

    /// <summary>
    /// Apagar trechos: com hachuras ja selecionadas, apaga os trechos delas; senao, cada clique dentro de um trecho no
    /// desenho marca (ou desmarca) o trecho, com o contorno aceso; Enter confirma. "Hachuras" abre a selecao de objetos.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Apagar, CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
    public void Apagar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            PromptSelectionResult imp = ed.SelectImplied();
            if (imp.Status == PromptStatus.OK && imp.Value.Count > 0)
            {
                List<PavTrecho> pre = TrechosDasEntidades(doc, s, imp.Value.GetObjectIds());
                if (pre.Count > 0)
                {
                    ed.SetImpliedSelection(Array.Empty<AcadDb.ObjectId>());
                    ApagarTrechos(doc, s, pre, confirmar: true);
                    PavSessao.Avisar();
                    return;
                }
            }
            if (s.Dados.Trechos.Count == 0) { ed.WriteMessage("\n  Nenhum trecho no desenho."); return; }
            if (!Garantir(s, ed)) return;
            var marcados = new List<PavTrecho>();
            try
            {
                while (true)
                {
                    var op = new PromptPointOptions(marcados.Count == 0 ? "\nClique no trecho a apagar" : $"\nClique em outro trecho ou Enter para apagar {marcados.Count}") { AllowNone = true };
                    op.Keywords.Add("Hachuras");
                    PromptPointResult pr = ed.GetPoint(op);
                    if (pr.Status == PromptStatus.Keyword)
                    {
                        var filtro = new SelectionFilter(new[] { new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, PavimentoHatch.RegApp) });
                        PromptSelectionResult sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSelecione as hachuras dos trechos a apagar: " }, filtro);
                        if (sel.Status != PromptStatus.OK) continue;
                        foreach (PavTrecho t in TrechosDasEntidades(doc, s, sel.Value.GetObjectIds()))
                            if (!marcados.Contains(t)) marcados.Add(t);
                    }
                    else if (pr.Status == PromptStatus.OK)
                    {
                        Pt p = Wcs(ed, pr.Value);
                        PavTrecho? t = s.Dados.Trechos
                            .Where(x => s.RegiaoEmCache(x) is Regiao r && !r.Vazia && r.Contem(p))
                            .OrderBy(x => x.Area).FirstOrDefault();
                        if (t == null) { ed.WriteMessage("\n  Nenhum trecho neste ponto."); continue; }
                        if (!marcados.Remove(t))
                        {
                            marcados.Add(t);
                            ed.WriteMessage($"\n  Trecho {t.Id}: {t.Solucao}, {t.AlvoTexto}, {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}.");
                        }
                    }
                    else if (pr.Status == PromptStatus.None) break;
                    else { marcados.Clear(); break; }
                    PavimentoDestaque.Mostrar(PavimentoDestaque.Selecao, doc, marcados
                        .SelectMany(x => s.RegiaoEmCache(x)?.Aneis() ?? new List<List<Pt>>())
                        .Select(anel => ((IReadOnlyList<Pt>)anel, true)));
                }
            }
            finally { PavimentoDestaque.Limpar(PavimentoDestaque.Selecao); }
            if (marcados.Count > 0) ApagarTrechos(doc, s, marcados, confirmar: true);
        }
        catch (System.Exception ex) { Falha(ex, "apagar trechos"); }
        PavSessao.Avisar();
    }

    private static List<PavTrecho> TrechosDasEntidades(Document doc, PavSessao s, AcadDb.ObjectId[] objetos)
    {
        var ids = new HashSet<int>();
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            foreach (AcadDb.ObjectId id in objetos)
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.Entity e) ids.Add(Math.Max(PavimentoHatch.TrechoDe(e), PavimentoDiagramaDwg.TrechoDaBarra(e)));
        return s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
    }

    internal static void ApagarTrechos(Document doc, PavSessao s, List<PavTrecho> lista, bool confirmar)
    {
        Editor ed = doc.Editor;
        if (lista.Count == 0) { ed.WriteMessage("\n  Nenhum trecho escolhido."); return; }
        if (confirmar && !ConfirmarApagar(lista)) return;
        // trechos de faixa inteira que tinham a area descontada por um Alargamento apagado: voltam a ter a area toda
        List<PavTrecho> dep = s.Modelo != null ? s.Dependentes(lista) : new List<PavTrecho>();
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (PavTrecho t in lista)
            {
                PavimentoHatch.Apagar(doc.Database, tr, t);
                PavimentoSolidos.Apagar(doc.Database, tr, t);
                s.Dados.Trechos.Remove(t);
            }
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        ed.WriteMessage($"\n  {lista.Count} trecho(s) apagado(s).");
        if (dep.Count > 0) Redesenhar(doc, s, dep, $"\n  Trecho {string.Join(", ", dep.Select(o => o.Id))} redesenhado sem o desconto do Alargamento.");
        PluginLog.Info(Modulo, $"{lista.Count} trecho(s) apagado(s)");
    }

    /// <summary>Confirmacao de apagar trechos (lista o que sai; U desfaz).</summary>
    internal static bool ConfirmarApagar(IReadOnlyList<PavTrecho> lista)
    {
        string itens = string.Join("\n", lista.Take(12).Select(t => $"{t.Id}   {t.Solucao}   {t.AlvoTexto}   {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}"))
            + (lista.Count > 12 ? $"\n... e mais {lista.Count - 12}" : "");
        string texto = (lista.Count == 1 ? "Apagar o trecho e a hachura dele?" : $"Apagar {lista.Count} trechos e as hachuras deles?")
            + "\n\n" + itens + "\n\nU desfaz.";
        return System.Windows.Forms.MessageBox.Show(texto, "Apagar trechos", System.Windows.Forms.MessageBoxButtons.YesNo,
            System.Windows.Forms.MessageBoxIcon.Question, System.Windows.Forms.MessageBoxDefaultButton.Button2) == System.Windows.Forms.DialogResult.Yes;
    }

    // ------------------------------------------------------------------ importar nota de servico

    /// <summary>
    /// Importar nota de servico: le a planilha (.xlsx) com Faixa, Estaca inicial, Estaca final e Solucao, mostra as
    /// linhas conferidas com o desenho e cria os trechos marcados. Um U desfaz a importacao inteira. Com FILEDIA = 0
    /// (script) o arquivo e a confirmacao vao pela linha de comando.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Importar, CommandFlags.Modal)]
    public void Importar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed) || s.Modelo == null) return;
            bool janelas = SemJanelas() == false;
            string? arquivo = EscolherNota(doc, janelas);
            if (arquivo == null) return;
            NotaLida? nota;
            try { nota = NotaImport.Ler(arquivo); }
            catch (System.Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                PluginLog.Aviso(Modulo, "Importar nota: " + ex.Message);
                ed.WriteMessage("\n  Não consegui abrir a planilha: " + ex.Message);
                return;
            }
            catch (System.Exception ex) when (ex is System.IO.InvalidDataException or System.Xml.XmlException)
            {
                PluginLog.Aviso(Modulo, "Importar nota: " + ex.Message);
                ed.WriteMessage("\n  O arquivo não é uma planilha .xlsx válida.");
                return;
            }
            if (nota == null || nota.Linhas.Count + nota.Recusadas.Count == 0)
            {
                ed.WriteMessage("\n  A planilha não tem a tabela da nota de serviço: colunas Faixa, Estaca inicial, Estaca final e Solução.");
                return;
            }
            List<ItemImport> itens = NotaImport.Conferir(nota, s.Modelo,
                s.Dados.Trechos.Select(t => new TrechoExistente(t.Id, t.Faixa, t.AreaCodigo, t.Inicio, t.Fim, t.Modo, t.Solucao)));
            var novas = itens.Where(i => i.Pode && s.Dados.Solucao(i.Origem.Solucao) == null)
                .Select(i => i.Origem.Solucao).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            PluginLog.Info(Modulo, $"Importar nota: {arquivo}, aba {nota.Aba}, {nota.Linhas.Count} linha(s), {itens.Count(i => i.Pode)} podem entrar, " +
                $"{nota.Recusadas.Count} não entendida(s)");

            List<ItemImport>? escolhidos;
            if (janelas)
            {
                var (janela, resultado) = PavimentoDialogos.CriarImportacao(arquivo, itens, nota.Recusadas, novas);
                using (janela)
                    escolhidos = AcApp.ShowModalDialog(janela) == System.Windows.Forms.DialogResult.OK ? resultado() : null;
            }
            else escolhidos = ConfirmarImportacaoNaLinha(ed, itens, nota);
            if (escolhidos == null || escolhidos.Count == 0) return;
            ImportarItens(doc, s, escolhidos);
        }
        catch (System.Exception ex) { Falha(ex, "importar a nota de serviço"); }
        PavSessao.Avisar();
    }

    /// <summary>
    /// Implantacao na via toda: propoe um trecho de Alargamento para cada intervalo com pavimento novo (faixas e areas),
    /// mostra a lista para conferir e cria os marcados numa transacao so (um U desfaz).
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Implantar, CommandFlags.Modal)]
    public void Implantar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed) || s.Modelo == null) return;
            string solucao = s.Dados.Solucao("Implantação")?.Nome ?? "Implantação";
            List<ItemImport> itens;
            ed.WriteMessage("\n  Procurando pavimento novo na via toda (pode levar até um minuto)...");
            using (new EsperaCursor())
            using (PluginLog.Medir(Modulo, "Implantação na via toda"))
                itens = Implantacao.Conferir(s.Modelo,
                    s.Dados.Trechos.Select(t => new TrechoExistente(t.Id, t.Faixa, t.AreaCodigo, t.Inicio, t.Fim, t.Modo, t.Solucao)), solucao);
            if (itens.Count == 0) { ed.WriteMessage("\n  Nenhum pavimento novo sem Alargamento lançado."); return; }
            var novas = s.Dados.Solucao(solucao) == null ? new List<string> { solucao } : new List<string>();
            List<ItemImport>? escolhidos;
            if (!SemJanelas())
            {
                var (janela, resultado) = PavimentoDialogos.CriarImplantacao(itens, novas);
                using (janela)
                    escolhidos = AcApp.ShowModalDialog(janela) == System.Windows.Forms.DialogResult.OK ? resultado() : null;
            }
            else
            {
                foreach (ItemImport i in itens)
                    ed.WriteMessage($"\n  {(i.Area != null ? i.Area.Codigo : "Faixa " + i.Faixa)}: {Estaca.Texto(i.Inicio)} a {Estaca.Texto(i.Fim)}, {i.Situacao} m²{(i.Marcar ? "" : " (menos de 3 m², não entra)")}.");
                itens = itens.Where(i => i.Marcar).ToList();
                if (itens.Count == 0) return;
                var op = new PromptKeywordOptions($"\nLançar {itens.Count} trecho(s) de Alargamento ({solucao})?") { AllowNone = true };
                op.Keywords.Add("Sim"); op.Keywords.Add("Nao", "Nao", "Não");
                op.Keywords.Default = "Sim";
                PromptResult r = ed.GetKeywords(op);
                escolhidos = r.Status == PromptStatus.None || (r.Status == PromptStatus.OK && r.StringResult == "Sim") ? itens : null;
            }
            if (escolhidos == null || escolhidos.Count == 0) return;
            ImportarItens(doc, s, escolhidos, "lançado(s)");
        }
        catch (System.Exception ex) { Falha(ex, "lançar a Implantação"); }
        PavSessao.Avisar();
    }

    // ------------------------------------------------------------------ solidos 3D das camadas

    /// <summary>Trechos escolhidos no painel para o proximo C3DPAVSOLIDOS (ids).</summary>
    internal static List<int>? AlvoSolidos;

    /// <summary>
    /// Solidos das camadas: um Solid3d por camada de cada trecho, abaixo da surface do topo do pavimento, com Property Set.
    /// Vale para as hachuras ja selecionadas, para os trechos marcados no painel ou para todos. Um U desfaz.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.Solidos, CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
    public void Solidos()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            List<int>? doPainel = AlvoSolidos; AlvoSolidos = null;
            if (s.Dados.Trechos.Count == 0) { ed.WriteMessage("\n  Nenhum trecho no desenho."); return; }
            if (!Garantir(s, ed) || s.Modelo == null) return;
            List<PavTrecho>? alvo = null;
            PromptSelectionResult imp = ed.SelectImplied();
            if (imp.Status == PromptStatus.OK && imp.Value.Count > 0)
            {
                alvo = TrechosDasEntidades(doc, s, imp.Value.GetObjectIds());
                ed.SetImpliedSelection(Array.Empty<AcadDb.ObjectId>());
                if (alvo.Count == 0) alvo = null;
            }
            if (alvo == null && doPainel is { Count: > 0 }) alvo = s.Dados.Trechos.Where(t => doPainel.Contains(t.Id)).ToList();

            while (true)
            {
                if (SurfacesDoTopo(doc, s) is not { } surfaces) return;
                int comSolido = s.Dados.Trechos.Count(t => t.ListaSolidos().Count > 0);
                ed.WriteMessage($"\n  Surface do topo: {string.Join(", ", surfaces)}." +
                    "\n  Os sólidos deixam o DWG bem maior. Para o IFC não são necessários: o C3DIFC cria os dele só durante a exportação.");
                string padrao = alvo != null ? "Marcados" : "Todos";
                var op = new PromptKeywordOptions(alvo != null
                    ? $"\nSólidos das camadas de {alvo.Count} trecho(s)" : $"\nSólidos das camadas dos {s.Dados.Trechos.Count} trechos") { AllowNone = true };
                if (alvo != null) op.Keywords.Add("Marcados");
                op.Keywords.Add("Todos"); op.Keywords.Add("Surfaces");
                if (comSolido > 0) op.Keywords.Add("Apagar");
                op.Keywords.Add("Cancelar");
                op.Keywords.Default = padrao;
                PromptResult r = ed.GetKeywords(op);
                if (r.Status != PromptStatus.OK && r.Status != PromptStatus.None) return;
                string k = r.Status == PromptStatus.None ? padrao : r.StringResult;
                if (k == "Cancelar") return;
                if (k == "Surfaces") { s.Dados.Config.SurfacesTopo = null; continue; }
                List<PavTrecho> lista = k == "Marcados" && alvo != null ? alvo : s.Dados.Trechos.ToList();
                if (k == "Apagar")
                {
                    int n = 0;
                    using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        foreach (PavTrecho t in alvo ?? lista) n += PavimentoSolidos.Apagar(doc.Database, tr, t);
                        PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                        tr.Commit();
                    }
                    ed.WriteMessage($"\n  {n} sólido(s) apagado(s). U desfaz.");
                    break;
                }
                GerarSolidos(doc, s, lista, surfaces);
                break;
            }
        }
        catch (System.Exception ex) { Falha(ex, "gerar os sólidos das camadas"); }
        PavSessao.Avisar();
    }

    /// <summary>Surfaces do topo do pavimento: as gravadas ou, na primeira vez, a escolha na janela. Nulo = nao ha ou cancelou.</summary>
    internal static List<string>? SurfacesDoTopo(Document doc, PavSessao s)
    {
        List<string> noDesenho = PavimentoSolidos.SurfacesDoDesenho(doc.Database);
        if (noDesenho.Count == 0)
        {
            doc.Editor.WriteMessage("\n  O desenho não tem TIN Surface. Traga a surface do topo do pavimento (pode ser por data shortcut).");
            return null;
        }
        List<string> surfaces = (s.Dados.Config.SurfacesTopo ?? new List<string>()).Where(n => noDesenho.Contains(n, StringComparer.CurrentCultureIgnoreCase)).ToList();
        if (surfaces.Count > 0) return surfaces;
        var sugestao = noDesenho.Where(n => n.Contains("TOPO", StringComparison.CurrentCultureIgnoreCase)).ToList();
        List<string>? escolha = !SemJanelas() ? EscolherSurfaces(noDesenho, sugestao) : (sugestao.Count > 0 ? sugestao : noDesenho);
        if (escolha == null || escolha.Count == 0) return null;
        s.Dados.Config.SurfacesTopo = escolha;
        s.Gravar();
        return escolha;
    }

    private static List<string>? EscolherSurfaces(IReadOnlyList<string> nomes, IReadOnlyCollection<string> marcadas)
    {
        var (janela, resultado) = PavimentoDialogos.CriarSurfaces(nomes, marcadas);
        using (janela)
            return AcApp.ShowModalDialog(janela) == System.Windows.Forms.DialogResult.OK ? resultado() : null;
    }

    internal static void GerarSolidos(Document doc, PavSessao s, IReadOnlyList<PavTrecho> trechos, IReadOnlyCollection<string> surfaces)
    {
        Editor ed = doc.Editor;
        PavimentoSolidos.Resultado r;
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        ed.WriteMessage($"\n  Gerando os sólidos de {trechos.Count} trecho(s). Esc interrompe entre um trecho e outro.");
        using (new EsperaCursor())
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            r = PavimentoSolidos.Gerar(doc.Database, tr, s, trechos, surfaces,
                PavimentoEsc.Pressionado, m => ed.WriteMessage(m));
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        ed.WriteMessage($"\n  {r.Solidos} sólido(s) em {r.Trechos} trecho(s), {Estaca.N(r.Volume, "#,##0.00")} m³, {relogio.Elapsed.TotalSeconds:0} s. U desfaz.");
        foreach (string a in r.Avisos.Take(15)) ed.WriteMessage("\n  " + a);
        if (r.Avisos.Count > 15) ed.WriteMessage($"\n  ... e mais {r.Avisos.Count - 15} aviso(s) no log (C3DLOG).");
        PluginLog.Info(Modulo, $"Sólidos: {r.Solidos} em {r.Trechos} de {trechos.Count} trecho(s), {Estaca.N(r.Volume, "0.00")} m3, {relogio.Elapsed.TotalSeconds:0.0} s, surfaces {string.Join(", ", surfaces)}");
        foreach (string a in r.Avisos) PluginLog.Aviso(Modulo, "Sólidos: " + a);
    }

    /// <summary>Cursor de espera do Windows enquanto um calculo demorado roda.</summary>
    private sealed class EsperaCursor : IDisposable
    {
        private readonly System.Windows.Forms.Cursor? _antes = System.Windows.Forms.Cursor.Current;
        public EsperaCursor() { try { System.Windows.Forms.Cursor.Current = System.Windows.Forms.Cursors.WaitCursor; } catch (System.Exception) { } }
        public void Dispose() { try { System.Windows.Forms.Cursor.Current = _antes ?? System.Windows.Forms.Cursors.Default; } catch (System.Exception) { } }
    }

    // FILEDIA = 0 (script, accoreconsole): sem janelas
    private static bool SemJanelas()
    {
        try { return Convert.ToInt32(AcApp.GetSystemVariable("FILEDIA")) == 0; }
        catch (System.Exception) { return false; }
    }

    private static string? EscolherNota(Document doc, bool janelas)
    {
        if (!janelas)
        {
            var op = new PromptStringOptions("\nPlanilha da nota de serviço (.xlsx): ") { AllowSpaces = true };
            PromptResult r = doc.Editor.GetString(op);
            if (r.Status != PromptStatus.OK) return null;
            string c = r.StringResult.Trim().Trim('"');
            if (c.Length == 0) return null;
            if (!System.IO.File.Exists(c)) { doc.Editor.WriteMessage("\n  Arquivo não encontrado."); return null; }
            return c;
        }
        string pasta = "";
        try { pasta = System.IO.Path.IsPathRooted(doc.Name) ? System.IO.Path.GetDirectoryName(doc.Name) ?? "" : ""; }
        catch (System.ArgumentException) { }
        using var dlg = new System.Windows.Forms.OpenFileDialog
        {
            Title = "Importar nota de serviço",
            Filter = "Excel (*.xlsx)|*.xlsx",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (pasta.Length > 0 && System.IO.Directory.Exists(pasta)) dlg.InitialDirectory = pasta;
        return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dlg.FileName : null;
    }

    private static List<ItemImport>? ConfirmarImportacaoNaLinha(Editor ed, List<ItemImport> itens, NotaLida nota)
    {
        foreach (ItemImport i in itens.Where(i => !i.Pode))
            ed.WriteMessage($"\n  Linha {i.Origem.Linha} ({i.Origem.Alvo}, {Estaca.Texto(i.Origem.Inicio)} a {Estaca.Texto(i.Origem.Fim)}, {i.Origem.Solucao}): {i.Situacao}.");
        foreach ((int linha, string motivo) in nota.Recusadas) ed.WriteMessage($"\n  Linha {linha}: {motivo}.");
        foreach (ItemImport i in itens.Where(i => i.Pode && (!i.Marcar || i.Situacao.Length > 0)))
            ed.WriteMessage($"\n  Linha {i.Origem.Linha} ({i.Origem.Alvo}, {Estaca.Texto(i.Inicio)} a {Estaca.Texto(i.Fim)}, {i.Origem.Solucao}): {i.Situacao}{(i.Marcar ? "" : " (pedaço pequeno, não entra)")}.");
        var podem = itens.Where(i => i.Pode && i.Marcar).ToList();
        if (podem.Count == 0) { ed.WriteMessage("\n  Nenhuma linha da planilha entra neste desenho."); return null; }
        var op = new PromptKeywordOptions($"\nImportar {podem.Count} trecho(s) da planilha?") { AllowNone = true };
        op.Keywords.Add("Sim"); op.Keywords.Add("Nao", "Nao", "Não");
        op.Keywords.Default = "Sim";
        PromptResult r = ed.GetKeywords(op);
        bool sim = r.Status == PromptStatus.None || (r.Status == PromptStatus.OK && r.StringResult == "Sim");
        return sim ? podem : null;
    }

    // cores das solucoes criadas pela importacao: a primeira ainda nao usada
    private static readonly int[] CoresNovas = { 2, 3, 4, 5, 6, 30, 40, 50, 140, 200, 210, 1 };

    /// <summary>Cria os trechos das linhas escolhidas (e as solucoes que faltam), numa transacao so.</summary>
    internal static List<PavTrecho> ImportarItens(Document doc, PavSessao s, IReadOnlyList<ItemImport> itens, string feito = "importado(s)")
    {
        Editor ed = doc.Editor;
        var novas = new List<string>();
        foreach (ItemImport i in itens)
        {
            PavSolucao? sol = s.Dados.Solucao(i.Origem.Solucao);
            if (sol == null)
            {
                string nome = i.Origem.Solucao;
                // cor inicial ja em True Color (RGB), a primeira da lista que nenhuma solucao usa
                var usadas = new HashSet<int>(s.Dados.Solucoes.Select(x => x.Rgb ?? PavCor.RgbDoIndice(x.Cor)));
                int cor = CoresNovas.FirstOrDefault(c => !usadas.Contains(PavCor.RgbDoIndice(c)), 7);
                s.Dados.Solucoes.Add(new PavSolucao
                {
                    Nome = nome, Descricao = i.Origem.Descricao,
                    Cor = cor, Rgb = PavCor.RgbDoIndice(cor),
                    Camadas = PavCamada.Padrao(nome), Placa = PavSolucao.PlacaPadrao(nome),
                });
                novas.Add(nome);
            }
            else if (string.IsNullOrWhiteSpace(sol.Descricao) && i.Origem.Descricao.Length > 0) sol.Descricao = i.Origem.Descricao;
        }

        var criados = new List<PavTrecho>();
        var estendidos = new List<PavTrecho>();
        var semArea = new List<int>();
        double areaAntes = 0;   // dos trechos continuados
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            // continuacao de trecho ja lancado (a via cresceu): o trecho ganha a estaca nova e e redesenhado
            foreach (ItemImport i in itens.Where(i => i.Estende > 0))
            {
                PavTrecho? t = s.Dados.Trechos.FirstOrDefault(x => x.Id == i.Estende);
                if (t == null) { semArea.Add(i.Origem.Linha); continue; }
                (double ini, double fim) = (t.Inicio, t.Fim);
                t.Inicio = Math.Min(t.Inicio, i.Inicio); t.Fim = Math.Max(t.Fim, i.Fim);
                Regiao? reg = s.RegiaoDoTrecho(t);
                if (reg == null || reg.Vazia || reg.Area < 0.01) { (t.Inicio, t.Fim) = (ini, fim); semArea.Add(i.Origem.Linha); continue; }
                if (!estendidos.Contains(t)) { estendidos.Add(t); areaAntes += t.Area; }
                s.Referenciar(t);
                PavimentoHatch.Desenhar(doc.Database, tr, s.Dados, t, reg, s.PontasDoTrecho(t, reg), s.PlacasDoTrecho(t, reg));
            }
            // os de Alargamento primeiro: os de faixa inteira ja nascem com o desconto deles
            foreach (ItemImport i in itens.Where(i => i.Estende <= 0).OrderBy(i => i.Origem.Modo == NotaImport.Fatia ? 0 : 1))
            {
                var t = new PavTrecho
                {
                    Solucao = s.Dados.Solucao(i.Origem.Solucao)!.Nome, Faixa = i.Faixa, Inicio = i.Inicio, Fim = i.Fim,
                    Modo = i.Origem.Modo == NotaImport.Fatia ? PavTrecho.Fatia : PavTrecho.Inteira,
                };
                if (i.Area is AreaAParte a) { t.AreaCodigo = a.Codigo; t.AreaEstaca = a.Referencia.Estaca; t.AreaAfast = a.Referencia.Afast; }
                Regiao? reg = s.RegiaoDoTrecho(t);
                if (reg == null || reg.Vazia || reg.Area < 0.01) { semArea.Add(i.Origem.Linha); continue; }
                t.Id = s.Dados.ProximoId++;
                s.Referenciar(t);
                PavimentoHatch.Desenhar(doc.Database, tr, s.Dados, t, reg, s.PontasDoTrecho(t, reg), s.PlacasDoTrecho(t, reg));
                s.Dados.Trechos.Add(t);
                criados.Add(t);
            }
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        var partes = new List<string>();
        if (criados.Count > 0)
            partes.Add($"{criados.Count} trecho(s) {feito}, {Estaca.N(criados.Sum(t => t.Area), "0.0")} m²");
        if (estendidos.Count > 0)
            partes.Add($"Trecho(s) {string.Join(", ", estendidos.Select(t => t.Id).OrderBy(x => x))} continuado(s) até a estaca da planilha, " +
                $"{Estaca.N(estendidos.Sum(t => t.Area) - areaAntes, "+0.0;-0.0;0.0")} m²");
        ed.WriteMessage("\n  " + (partes.Count > 0 ? string.Join(". ", partes) + ". U desfaz." : "Nenhum trecho importado.") +
            (novas.Count > 0 ? $" Solução nova: {string.Join(", ", novas)}." : ""));
        if (semArea.Count > 0)
            ed.WriteMessage($"\n  Linha(s) {string.Join(", ", semArea.OrderBy(x => x))} da planilha sem área de pavimento: não entraram.");
        // trechos de faixa inteira que ja existiam e ficam debaixo de um Alargamento importado
        List<PavTrecho> dep = s.Dependentes(criados.Concat(estendidos).Where(t => t.Modo == PavTrecho.Fatia)).Where(o => !criados.Contains(o) && !estendidos.Contains(o)).ToList();
        if (dep.Count > 0)
            Redesenhar(doc, s, dep, $"\n  Alargamento descontado do trecho {string.Join(", ", dep.Select(o => o.Id + " (" + o.Solucao + ")"))}.");
        PluginLog.Info(Modulo, $"Nota importada: {criados.Count} trecho(s), {Estaca.N(criados.Sum(t => t.Area), "0.00")} m2" +
            (novas.Count > 0 ? ", soluções novas: " + string.Join(", ", novas) : "") +
            (estendidos.Count > 0 ? ", continuados: " + string.Join(", ", estendidos.Select(t => t.Id)) : "") +
            (semArea.Count > 0 ? ", linhas sem área: " + string.Join(", ", semArea) : ""));
        return criados;
    }

    // ------------------------------------------------------------------ selecionar em planta

    /// <summary>Alvo do proximo C3DPAVTRECHO escolhido no painel: numero da faixa, ou ponto de referencia da area.</summary>
    internal static (int Faixa, EstAf? Area)? AlvoTrecho;

    /// <summary>
    /// Selecionar em planta: com hachuras de trechos ja selecionadas, marca os trechos no painel; senao, cada clique no
    /// desenho marca no painel o trecho, a faixa ou a area daquele ponto (Enter termina).
    /// </summary>
    // ------------------------------------------------------------------ diagrama linear no DWG

    [CommandMethod(C3DCommands.Pavimento.Diagrama, CommandFlags.Modal)]
    public void Diagrama()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed)) return;
            PavDiagrama? atual = s.Dados.Diagrama;
            // medidas em edicao: as do diagrama que ja existe ou as padrao
            var d = new PavDiagrama();
            if (atual != null) d.CopiarOpcoes(atual);

            bool Numero(string pergunta, double valor, double min, out double novo)
            {
                novo = valor;
                var o = new PromptDoubleOptions($"\n{pergunta}") { DefaultValue = valor, UseDefaultValue = true, AllowNegative = false, AllowZero = false };
                PromptDoubleResult r = ed.GetDouble(o);
                if (r.Status != PromptStatus.OK) return false;
                if (r.Value < min) { ed.WriteMessage($"\n  Mínimo {Estaca.N(min, "0.###")}."); return false; }
                novo = r.Value;
                return true;
            }

            double cantoX, cantoY;
            while (true)
            {
                var op = new PromptPointOptions(atual == null
                    ? "\nCanto superior esquerdo do diagrama linear"
                    : "\nNovo canto superior esquerdo do diagrama linear <redesenhar no lugar>") { AllowNone = atual != null };
                op.Keywords.Add("Propriedades");
                op.Keywords.Add("Texto"); op.Keywords.Add("Altura", "aLtura", "aLtura"); op.Keywords.Add("Escala");
                if (atual != null) { op.Keywords.Add("Tracking", "TRacking", "TRacking"); op.Keywords.Add("Apagar"); }
                op.AppendKeywordsToMessage = true;
                PromptPointResult r = ed.GetPoint(op);
                bool noLugar = false;
                if (r.Status == PromptStatus.Keyword && r.StringResult == "Propriedades")
                {
                    // janela das linhas (bands) e das demais propriedades; com o diagrama ja desenhado, aplica no lugar
                    string prefixo = s.Dados.Config.PrefixoFaixa ?? PavConfig.PrefixoPadrao;
                    var (janela, resultado) = PavimentoDiagramaJanela.Criar(d, DiagramaLinear.LinhasPadrao(s.Modelo!, prefixo),
                        PavimentoDiagramaDwg.TituloPadrao(s.Dados));
                    using (janela)
                    {
                        if (AcApp.ShowModalDialog(janela) != System.Windows.Forms.DialogResult.OK || resultado() is not PavDiagrama novo) continue;
                        d.CopiarOpcoes(novo);
                    }
                    if (atual == null) continue;
                    noLugar = true;
                }
                if (r.Status == PromptStatus.Keyword && !noLugar)
                {
                    switch (r.StringResult)
                    {
                        case "Texto": if (Numero("Altura do texto", d.Texto, 0.01, out double h)) d.Texto = h; break;
                        case "Altura": if (Numero("Altura de cada linha", d.AlturaLinha, 0.05, out double a)) d.AlturaLinha = a; break;
                        case "Escala": if (Numero("Unidades do desenho por metro de via", d.EscalaH, 0.001, out double k)) d.EscalaH = k; break;
                        case "Tracking":
                            atual!.Tracking = d.Tracking = !atual.Tracking;
                            s.Gravar();
                            if (!atual.Tracking) PavimentoTracking.Limpar();
                            ed.WriteMessage($"\n  Station tracking {(atual.Tracking ? "ligado" : "desligado")}.");
                            return;
                        case "Apagar":
                            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                            {
                                PavimentoDiagramaDwg.Apagar(doc.Database, tr, s.Dados);
                                PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                                tr.Commit();
                            }
                            PavimentoTracking.Limpar();
                            ed.WriteMessage("\n  Diagrama linear apagado. U desfaz.");
                            PluginLog.Info(Modulo, "Diagrama linear apagado pelo comando");
                            return;
                    }
                    continue;
                }
                if ((r.Status == PromptStatus.None || noLugar) && atual != null)
                {
                    // no lugar: o canto de fora continua onde esta, mesmo que a altura do texto mude
                    cantoX = atual.X - atual.LarguraTitulos; cantoY = atual.Y + atual.ReguaCima;
                    if (PavimentoDiagramaDwg.Canto(doc.Database, atual) is Point2d c) { cantoX = c.X; cantoY = c.Y; }
                }
                else if (r.Status == PromptStatus.OK)
                {
                    Point3d w = r.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                    cantoX = w.X; cantoY = w.Y;
                }
                else return;
                break;
            }

            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                if (atual != null)
                {
                    atual.CopiarOpcoes(d);
                    d = atual;
                }
                s.Dados.Diagrama = d;
                // a origem do diagrama fica depois da coluna dos titulos e abaixo da regua de cima
                DiagramaLinear g = PavimentoDiagramaDwg.Montar(s.Modelo!, s.Dados, d);
                d.X = cantoX + g.LarguraTitulos; d.Y = cantoY - g.ReguaCima;
                PavimentoDiagramaDwg.Desenhar(doc.Database, tr, s, forcar: true);
                PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                tr.Commit();
                ed.WriteMessage($"\n  Diagrama linear: {g.Titulos.Count} linhas, {g.Barras.Count} trechos, de {Estaca.Texto(g.Inicio)} a {Estaca.Texto(g.Fim)}. Acompanha os trechos; U desfaz.");
            }
        }
        catch (System.Exception ex) { Falha(ex, "desenhar o diagrama linear"); }
        PavSessao.Avisar();
    }

    // ------------------------------------------------------------------ zerar os dados do desenho

    [CommandMethod(C3DCommands.Pavimento.Zerar, CommandFlags.Modal)]
    public void Zerar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            PavConfig c = s.Dados.Config;
            ed.WriteMessage($"\nPavimento neste desenho: Corridor {(c.ListaCorridors().Count > 0 ? string.Join(", ", c.ListaCorridors()) : "(nenhum)")}, " +
                $"Alignment {(c.Alignment.Length > 0 ? c.Alignment : "(nenhum)")}, {s.Dados.Trechos.Count} trecho(s).");
            var op = new PromptKeywordOptions("\nZerar") { AllowNone = false };
            op.Keywords.Add("Configuracao", "Configuracao", "Configuração"); op.Keywords.Add("Tudo");
            PromptResult r = ed.GetKeywords(op);
            if (r.Status != PromptStatus.OK) return;
            bool tudo = r.StringResult == "Tudo";
            var ok = new PromptKeywordOptions(tudo
                ? $"\nApagar os {s.Dados.Trechos.Count} trecho(s) com as hachuras, o diagrama linear, os textos das faixas e a legenda, e voltar a Configuração ao padrão? As soluções ficam. U desfaz"
                : "\nVoltar Corridor, Alignment, codes e layers ao padrão? Os trechos e as hachuras ficam. U desfaz") { AllowNone = true };
            ok.Keywords.Add("Sim"); ok.Keywords.Add("Nao", "Nao", "Não");
            ok.Keywords.Default = "Nao";
            PromptResult k = ed.GetKeywords(ok);
            if (k.Status != PromptStatus.OK || k.StringResult != "Sim") return;
            int n;
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                n = s.Zerar(tr, tudo);
                tr.Commit();
            }
            PavimentoTracking.Limpar();
            if (s.SugerirConfig()) s.Gravar();
            PavConfig nova = s.Dados.Config;
            ed.WriteMessage((tudo ? $"\n  {n} trecho(s) apagado(s). " : "\n  ") + "Configuração no padrão" +
                (nova.Corridor.Length > 0 || nova.Alignment.Length > 0
                    ? $": Corridor {(nova.Corridor.Length > 0 ? nova.Corridor : "(escolher)")}, Alignment {(nova.Alignment.Length > 0 ? nova.Alignment : "(escolher)")}."
                    : ". Escolha o Corridor e o Alignment.") + " U desfaz.");
            PluginLog.Info(Modulo, $"Dados do desenho zerados ({(tudo ? "tudo" : "configuração")}): {n} trecho(s)");
            try { PavimentoPanel.ShowPanel(PavimentoPanel.Config); } catch (System.Exception) { }
        }
        catch (System.Exception ex) { Falha(ex, "zerar os dados do pavimento"); }
        PavSessao.Avisar();
    }

    // ------------------------------------------------------------------ divisa e bordo manuais

    /// <summary>
    /// Divisa de faixa (PAV-DIVISA) ou bordo (PAV-BORDO) desenhado por cliques, com o trecho seguinte ao vivo no cursor e os ja
    /// clicados marcados na tela. A linha fica no desenho: apagar a linha desfaz a divisa. Rele as faixas no fim.
    /// </summary>
    [CommandMethod(C3DCommands.Pavimento.DivisaManual, CommandFlags.Modal)]
    public void DivisaManual()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            bool bordo = false;
            var pts = new List<Point3d>();
            // previa ao vivo: pedacos (e m2) das areas a parte que a divisa dividiria com o cursor como proximo ponto
            ModeloPavimento? mod = s.Modelo;
            PavimentoTela? tela = mod != null ? new PavimentoTela(doc, mod) : null;
            var chaves = new List<string>();
            Point3d ultimo = new(double.NaN, 0, 0);
            string dica = "";
            Matrix3d ucsPrev = ed.CurrentUserCoordinateSystem;
            void Previa(object? o, PointMonitorEventArgs e)
            {
                try
                {
                    if (tela == null || mod == null) return;
                    Point3d w = e.Context.PointComputed ? e.Context.ComputedPoint : e.Context.RawPoint;
                    if (!double.IsNaN(ultimo.X) && w.DistanceTo(ultimo) < 1e-6) { if (dica.Length > 0) e.AppendToolTipText(dica); return; }
                    ultimo = w;
                    foreach (string k in chaves) tela.TirarFixa(k);
                    chaves.Clear();
                    dica = "";
                    if (bordo || pts.Count == 0) return;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var linha = pts.Select(p => p.TransformBy(ucsPrev)).Select(p => new Pt(p.X, p.Y)).Append(new Pt(w.X, w.Y)).ToList();
                    var cortes = mod.Corte(linha);
                    var textos = new List<string>();
                    int i = 0;
                    foreach (var (a, pedacos) in cortes)
                    {
                        foreach (Regiao r in pedacos) { string k = "c" + i; tela.Fixa(k, r, (short)(i % 2 == 0 ? 3 : 4)); chaves.Add(k); i++; }
                        textos.Add($"{a.Codigo}: {string.Join(" + ", pedacos.Select(r => Estaca.N(r.Area, "0.0")))} m²");
                    }
                    if (textos.Count > 0) { dica = "Divide a área\n" + string.Join("\n", textos); e.AppendToolTipText(dica); }
                    if (sw.ElapsedMilliseconds > 30) PluginLog.Diag(Modulo, $"Divisa manual: prévia em {sw.ElapsedMilliseconds} ms");
                }
                catch (System.Exception ex) { PluginLog.Diag(Modulo, "Prévia da divisa manual: " + ex.Message); }
            }
            ed.PointMonitor += Previa;
            try
            {
                while (true)
                {
                    string oque = bordo ? "do bordo (PAV-BORDO)" : "da divisa de faixa (PAV-DIVISA)";
                    var op = new PromptPointOptions(pts.Count == 0 ? $"\nPrimeiro ponto {oque}" : "\nPróximo ponto <terminar>") { AllowNone = pts.Count > 0 };
                    if (pts.Count == 0) op.Keywords.Add(bordo ? "Divisa" : "Bordo");
                    else op.Keywords.Add("Voltar");
                    op.AppendKeywordsToMessage = true;
                    if (pts.Count > 0) { op.UseBasePoint = true; op.BasePoint = pts[^1]; op.UseDashedLine = false; }
                    PromptPointResult r = ed.GetPoint(op);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        if (r.StringResult == "Voltar") { pts.RemoveAt(pts.Count - 1); ed.Regen(); Marcar(ed, pts); }
                        else bordo = r.StringResult == "Bordo";
                        continue;
                    }
                    if (r.Status == PromptStatus.OK) { pts.Add(r.Value); Marcar(ed, pts); continue; }
                    if (r.Status == PromptStatus.None) break;
                    ed.Regen();
                    return;
                }
            }
            finally
            {
                ed.PointMonitor -= Previa;
                tela?.Dispose();
            }
            if (pts.Count < 2) return;
            string layer = bordo ? PavConfig.LayerBordoManual : PavConfig.LayerDivisaManual;
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                var lt = (AcadDb.LayerTable)tr.GetObject(doc.Database.LayerTableId, AcadDb.OpenMode.ForRead);
                if (!lt.Has(layer))
                {
                    lt.UpgradeOpen();
                    var l = new AcadDb.LayerTableRecord { Name = layer, Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, (short)(bordo ? 4 : 6)), IsPlottable = false };
                    lt.Add(l); tr.AddNewlyCreatedDBObject(l, true);
                }
                var pl = new AcadDb.Polyline { Layer = layer };
                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                for (int i = 0; i < pts.Count; i++) { Point3d w = pts[i].TransformBy(ucs); pl.AddVertexAt(i, new Point2d(w.X, w.Y), 0, 0, 0); }
                var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(doc.Database), AcadDb.OpenMode.ForWrite);
                ms.AppendEntity(pl); tr.AddNewlyCreatedDBObject(pl, true);
                tr.Commit();
            }
            ed.Regen();
            ed.WriteMessage($"\n  {(bordo ? "Bordo" : "Divisa")} manual no layer {layer}. Apagar a linha desfaz; U desfaz.");
            PluginLog.Info(Modulo, $"{(bordo ? "Bordo" : "Divisa")} manual com {pts.Count} pontos");
            Reler();
        }
        catch (System.Exception ex) { Falha(ex, "desenhar a divisa manual"); }
        PavSessao.Avisar();
    }

    /// <summary>
    /// PAV-DIVISA e PAV-BORDO sao linhas de apoio: nao plotam e ficam com VP Freeze em todas as viewports (pedido do Heyvid
    /// em 21/12/2026). Feito uma vez por layer (marca APOIO no XData do layer); depois disso o que o usuario mudar a mao
    /// (descongelar numa viewport, ligar o plot) fica. ViewportVisibilityDefault = true e o New VP Freeze (conferido em copia:
    /// viewport nova nasce com o layer congelado). O layer do C3DPAVDIVISA ja nasce sem plotar, por isso o criterio e a marca.
    /// </summary>
    private const string MarcaApoio = "APOIO";

    private static void GarantirRegApp(AcadDb.Transaction tr, AcadDb.Database db, string nome)
    {
        var tab = (AcadDb.RegAppTable)tr.GetObject(db.RegAppTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome)) return;
        tab.UpgradeOpen();
        var r = new AcadDb.RegAppTableRecord { Name = nome };
        tab.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    internal static void LayersDeApoio(Document doc)
    {
        try
        {
            AcadDb.Database db = doc.Database;
            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            var lt = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
            var acertar = new AcadDb.ObjectIdCollection();
            foreach (string nome in new[] { PavConfig.LayerDivisaManual, PavConfig.LayerBordoManual })
            {
                if (!lt.Has(nome)) continue;
                var l = (AcadDb.LayerTableRecord)tr.GetObject(lt[nome], AcadDb.OpenMode.ForRead);
                if (l.XData?.AsArray().Any(v => v.Value is string t && t == MarcaApoio) == true) continue;
                if (acertar.Count == 0) GarantirRegApp(tr, db, PavimentoHatch.RegApp);
                l.UpgradeOpen();
                l.IsPlottable = false;
                l.ViewportVisibilityDefault = true;   // New VP Freeze: viewport nova ja nasce com o layer congelado
                l.XData = new AcadDb.ResultBuffer(
                    new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, PavimentoHatch.RegApp),
                    new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, MarcaApoio));
                acertar.Add(l.ObjectId);
            }
            if (acertar.Count == 0) return;
            int vps = 0;
            var layouts = (AcadDb.DBDictionary)tr.GetObject(db.LayoutDictionaryId, AcadDb.OpenMode.ForRead);
            foreach (AcadDb.DBDictionaryEntry e in layouts)
            {
                var lay = (AcadDb.Layout)tr.GetObject(e.Value, AcadDb.OpenMode.ForRead);
                if (lay.ModelType) continue;
                var btr = (AcadDb.BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, AcadDb.OpenMode.ForRead);
                // todas as viewports, a da propria folha tambem: a ordem no layout nao garante qual e ela, e congelar ali so
                // afeta o que estiver no paper space nesses layers (nada)
                foreach (AcadDb.ObjectId id in btr)
                {
                    if (id.ObjectClass.Name != "AcDbViewport") continue;
                    try
                    {
                        var vp = (AcadDb.Viewport)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
                        vp.FreezeLayersInViewport(acertar.GetEnumerator());
                        vps++;
                    }
                    catch (System.Exception ex) { PluginLog.Diag(Modulo, "VP Freeze do layer de apoio: " + ex.Message); }
                }
            }
            tr.Commit();
            doc.Editor.WriteMessage($"\n  Layers de apoio (PAV-DIVISA, PAV-BORDO): não plotam e ficaram com VP Freeze em {vps} viewport(s).");
            PluginLog.Info(Modulo, $"Layers de apoio sem plotar, VP Freeze em {vps} viewport(s)");
        }
        catch (System.Exception ex) { PluginLog.Erro(Modulo, "Layers de apoio não acertados", ex); }
    }

    private static void Marcar(Editor ed, List<Point3d> pts)
    {
        for (int i = 1; i < pts.Count; i++) ed.DrawVector(pts[i - 1], pts[i], 6, true);
    }

    // ------------------------------------------------------------------ textos das faixas e legenda no DWG

    [CommandMethod(C3DCommands.Pavimento.TextoFaixas, CommandFlags.Modal)]
    public void TextoFaixas()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (!Garantir(s, ed)) return;
            ModeloPavimento m = s.Modelo!;
            double altura = s.Dados.Rotulos?.Altura ?? 1.0, passo = s.Dados.Rotulos?.Passo ?? 100.0;
            string prefixo = s.Dados.Config.PrefixoFaixa ?? PavConfig.PrefixoPadrao;
            int postos = 0;

            // grava as medidas e o prefixo e poe em dia o que ja esta desenhado (textos e titulos do diagrama)
            int Aplicar(Action<PavRotulos>? mudar, bool criar)
            {
                using AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction();
                PavRotulos? r = s.Dados.Rotulos;
                if (r == null && criar) s.Dados.Rotulos = r = new PavRotulos { Automatico = false };
                if (r != null) { r.Altura = altura; r.Passo = passo; mudar?.Invoke(r); }
                s.Dados.Config.PrefixoFaixa = prefixo;
                int n = r != null ? PavimentoAnotacoes.DesenharRotulos(doc.Database, tr, s, forcar: false) : 0;
                PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                tr.Commit();
                return n;
            }

            while (true)
            {
                var jig = new PavimentoTextoFaixaJig(doc.Database, m, s.Dados.Config, altura, s.Dados.Rotulos != null);
                PromptResult r;
                try { r = ed.Drag(jig); }
                finally { jig.Soltar(); }
                if (r.Status == PromptStatus.Keyword)
                {
                    switch (r.StringResult)
                    {
                        case "Prefixo":
                        {
                            var ps = new PromptStringOptions($"\nPrefixo da numeração das faixas (ponto = só o número) <{prefixo}>") { AllowSpaces = true };
                            PromptResult pr = ed.GetString(ps);
                            if (pr.Status != PromptStatus.OK || pr.StringResult.Length == 0) break;
                            prefixo = pr.StringResult.Trim() == "." ? "" : pr.StringResult.Length > 30 ? pr.StringResult[..30] : pr.StringResult;
                            Aplicar(null, criar: false);
                            break;
                        }
                        case "Altura":
                        case "Espacamento":
                        {
                            bool h = r.StringResult == "Altura";
                            var po = new PromptDoubleOptions(h ? "\nText height" : "\nDistância entre os textos de uma mesma faixa na opção Todas (m)")
                                { DefaultValue = h ? altura : passo, UseDefaultValue = true, AllowNegative = false, AllowZero = false };
                            PromptDoubleResult pd = ed.GetDouble(po);
                            if (pd.Status != PromptStatus.OK) break;
                            if (h) altura = Math.Max(0.01, pd.Value); else passo = Math.Max(5.0, pd.Value);
                            Aplicar(null, criar: false);
                            break;
                        }
                        case "Todas":
                        {
                            var relogio = System.Diagnostics.Stopwatch.StartNew();
                            int n = Aplicar(x => x.Automatico = true, criar: true);
                            ed.WriteMessage($"\n  Texto em todas as faixas, um a cada {Estaca.N(passo, "0.#")} m: {n} texto(s) no layer {PavimentoAnotacoes.LayerFaixas}.");
                            PluginLog.Info(Modulo, $"Textos das faixas (todas): {n} em {relogio.ElapsedMilliseconds} ms");
                            break;
                        }
                        case "Apagar":
                        {
                            var ok = new PromptKeywordOptions("\nApagar todos os textos de faixa do desenho?") { AllowNone = true };
                            ok.Keywords.Add("Sim"); ok.Keywords.Add("Nao", "Nao", "Não");
                            ok.Keywords.Default = "Nao";
                            PromptResult pk = ed.GetKeywords(ok);
                            if (pk.Status != PromptStatus.OK || pk.StringResult != "Sim") break;
                            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                            {
                                PavimentoAnotacoes.ApagarRotulos(doc.Database, tr, s.Dados);
                                PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                                tr.Commit();
                            }
                            ed.WriteMessage("\n  Textos das faixas apagados. U desfaz.");
                            PluginLog.Info(Modulo, "Textos das faixas apagados pelo comando");
                            break;
                        }
                    }
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                if (jig.Faixa == null) { ed.WriteMessage("\n  Clique dentro de uma faixa."); continue; }
                var tempo = System.Diagnostics.Stopwatch.StartNew();
                EstAf ea = jig.Local;
                Aplicar(x => x.ListaPontos().Add(new PavPontoRotulo { Estaca = ea.Estaca, Afast = ea.Afast }), criar: true);
                postos++;
                PluginLog.Diag(Modulo, $"Texto da faixa {jig.Faixa.Numero} na estaca {Estaca.Texto(ea.Estaca)}: {tempo.ElapsedMilliseconds} ms");
            }
            if (postos > 0) ed.WriteMessage($"\n  {postos} texto(s) de faixa no layer {PavimentoAnotacoes.LayerFaixas}. Acompanham a numeração das faixas; U desfaz.");
        }
        catch (System.Exception ex) { Falha(ex, "inserir os textos das faixas"); }
        PavSessao.Avisar();
    }

    [CommandMethod(C3DCommands.Pavimento.Legenda, CommandFlags.Modal)]
    public void Legenda()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            if (s.SugerirConfig()) s.Gravar();
            // a legenda entra no espaco corrente: Model ou o paper space do layout aberto (uma por layout)
            AcadDb.Database dbl = doc.Database;
            AcadDb.ObjectId espacoId = dbl.CurrentSpaceId;
            string espaco = espacoId == AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(dbl) ? "" : espacoId.Handle.Value.ToString("X");
            PavLegenda? atual = PavimentoAnotacoes.LegendaDe(s.Dados, espaco);
            double texto = atual?.Texto ?? (espaco.Length > 0 ? 2.5 : s.Dados.Diagrama?.Texto ?? 1.5);
            bool areas = atual?.Areas ?? false;
            double x, y;
            while (true)
            {
                var op = new PromptPointOptions(atual == null
                    ? "\nCanto superior esquerdo da legenda"
                    : "\nNovo canto superior esquerdo da legenda <redesenhar no lugar>") { AllowNone = atual != null };
                op.Keywords.Add("Texto"); op.Keywords.Add("Areas", "aReas", "áReas");
                if (atual != null) op.Keywords.Add("Apagar");
                op.AppendKeywordsToMessage = true;
                PromptPointResult r = ed.GetPoint(op);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult == "Texto")
                    {
                        var po = new PromptDoubleOptions("\nText height") { DefaultValue = texto, UseDefaultValue = true, AllowNegative = false, AllowZero = false };
                        PromptDoubleResult pd = ed.GetDouble(po);
                        if (pd.Status == PromptStatus.OK) texto = Math.Max(0.01, pd.Value);
                    }
                    else if (r.StringResult == "Areas")
                    {
                        areas = !areas;
                        ed.WriteMessage(areas ? "\n  Com a área total de cada solução." : "\n  Sem a área das soluções.");
                    }
                    else if (r.StringResult == "Apagar")
                    {
                        using AcadDb.Transaction tra = doc.Database.TransactionManager.StartTransaction();
                        PavimentoAnotacoes.ApagarLegenda(doc.Database, tra, s.Dados, atual);
                        PavimentoStore.Gravar(doc.Database, tra, s.Dados);
                        tra.Commit();
                        ed.WriteMessage(espaco.Length > 0 ? "\n  Legenda deste layout apagada. U desfaz." : "\n  Legenda apagada. U desfaz.");
                        PluginLog.Info(Modulo, "Legenda apagada pelo comando");
                        PavSessao.Avisar();
                        return;
                    }
                    continue;
                }
                if (r.Status == PromptStatus.None && atual != null)
                {
                    x = atual.X; y = atual.Y;
                    if (PavimentoAnotacoes.Canto(doc.Database, atual) is Point2d c) { x = c.X; y = c.Y; }
                }
                else if (r.Status == PromptStatus.OK)
                {
                    Point3d w = r.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                    x = w.X; y = w.Y;
                }
                else return;
                break;
            }

            var relogio = System.Diagnostics.Stopwatch.StartNew();
            using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                PavLegenda l = atual ?? new PavLegenda { Espaco = espaco };
                l.X = x; l.Y = y; l.Texto = texto; l.Areas = areas;
                PavimentoAnotacoes.Guardar(s.Dados, l);
                PavimentoAnotacoes.DesenharLegenda(doc.Database, tr, s.Dados, forcar: true, so: l);
                PavimentoStore.Gravar(doc.Database, tr, s.Dados);
                tr.Commit();
            }
            int n = s.Dados.Trechos.Select(t => t.Solucao).Distinct(StringComparer.CurrentCultureIgnoreCase).Count();
            ed.WriteMessage($"\n  Legenda com {n} solução(ões) no layer {PavimentoAnotacoes.LayerLegenda}{(espaco.Length > 0 ? ", neste layout" : "")}. Acompanha os trechos; mova pelo retângulo de fora. U desfaz.");
            PluginLog.Info(Modulo, $"Legenda: {n} soluções em {relogio.ElapsedMilliseconds} ms");
        }
        catch (System.Exception ex) { Falha(ex, "desenhar a legenda"); }
        PavSessao.Avisar();
    }

    [CommandMethod(C3DCommands.Pavimento.Selecionar, CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.Redraw)]
    public void Selecionar()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            PromptSelectionResult imp = ed.SelectImplied();
            if (imp.Status == PromptStatus.OK && imp.Value.Count > 0)
            {
                var ids = new HashSet<int>();
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
                    foreach (AcadDb.ObjectId id in imp.Value.GetObjectIds())
                        if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.Entity e) ids.Add(Math.Max(PavimentoHatch.TrechoDe(e), PavimentoDiagramaDwg.TrechoDaBarra(e)));
                var achados = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
                if (achados.Count > 0)
                {
                    PavimentoPanel.ShowPanel();
                    PavimentoPanel.Selecionar(PavimentoPanel.Trechos, achados.Select(VisorItens.ChaveTrecho).ToList());
                    ed.WriteMessage($"\n  {achados.Count} trecho(s) marcado(s) no painel.");
                    return;
                }
            }
            if (!Garantir(s, ed)) return;
            ModeloPavimento m = s.Modelo!;
            PavimentoPanel.ShowPanel();
            var trechos = new List<string>(); var faixas = new List<string>();
            using var tela = new PavimentoTela(doc, m);
            tela.Ligar(); tela.Modo = PavimentoTela.Fase.Escolha;
            while (true)
            {
                PromptPointResult pr = ed.GetPoint(new PromptPointOptions("\nClique no trecho, na faixa ou na área") { AllowNone = true });
                if (pr.Status != PromptStatus.OK) break;
                Pt p = Wcs(ed, pr.Value);
                PavTrecho? t = s.Dados.Trechos
                    .Where(x => s.RegiaoEmCache(x) is Regiao r && !r.Vazia && r.Contem(p))
                    .OrderBy(x => x.Area).FirstOrDefault();
                if (t != null)
                {
                    string k = VisorItens.ChaveTrecho(t);
                    if (!trechos.Remove(k)) trechos.Add(k);
                    PavimentoPanel.Selecionar(PavimentoPanel.Trechos, trechos.ToList());
                    continue;
                }
                Tira? faixa = m.FaixaEm(p);
                AreaAParte? area = faixa == null ? m.AreaEm(p) : null;
                if (faixa == null && area == null) { ed.WriteMessage("\n  Nenhum trecho, faixa ou área neste ponto."); continue; }
                string kf = faixa != null ? VisorItens.ChaveFaixa(faixa.Numero) : VisorItens.ChaveArea(area!);
                if (!faixas.Remove(kf)) faixas.Add(kf);
                PavimentoPanel.Selecionar(PavimentoPanel.Faixas, faixas.ToList());
            }
        }
        catch (System.Exception ex) { Falha(ex, "selecionar em planta"); }
    }

    // ------------------------------------------------------------------ layers dos xrefs

    [CommandMethod(C3DCommands.Pavimento.Layer, CommandFlags.Modal)]
    public void Layer()
    {
        Document? doc = Doc();
        if (doc == null) return;
        Editor ed = doc.Editor;
        try
        {
            PavSessao s = PavSessao.De(doc);
            PavConfig cfg = s.Dados.Config;
            string alvo = AlvoLayer ?? "Divisa";
            AlvoLayer = null;
            bool mudou = false;
            while (true)
            {
                var op = new PromptNestedEntityOptions($"\nClique numa linha do desenho ou do XREF para usar o layer dela como {NomeAlvo(alvo)}") { AllowNone = true };
                op.Keywords.Add("Divisa"); op.Keywords.Add("Bordo"); op.Keywords.Add("Existente"); op.Keywords.Add("Sarjeta"); op.Keywords.Add("Ignorar");
                PromptNestedEntityResult r = ed.GetNestedEntity(op);
                if (r.Status == PromptStatus.Keyword) { alvo = r.StringResult; continue; }
                if (r.Status != PromptStatus.OK) break;
                string layer;
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(r.ObjectId, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e) continue;
                    layer = e.Layer.Split('|')[^1];
                }
                List<string> lista = alvo == "Bordo" ? cfg.LayersBordo : alvo == "Existente" ? cfg.LayersExistente : alvo == "Sarjeta" ? cfg.LayersSarjeta
                    : alvo == "Ignorar" ? cfg.LayersIgnorar : cfg.LayersDivisa;
                if (PavConfig.Casa(layer, lista)) { ed.WriteMessage($"\n  {layer}: já está na lista."); continue; }
                lista.Add(layer);
                mudou = true;
                ed.WriteMessage($"\n  {layer}: {NomeAlvo(alvo)}.");
            }
            if (mudou)
            {
                s.Gravar();
                ed.WriteMessage("\n  Layers gravados. C3DPAVRELER lê o desenho com eles.");
            }
        }
        catch (System.Exception ex) { Falha(ex, "escolher o layer"); }
        PavSessao.Avisar();
    }

    /// <summary>Lista que o proximo C3DPAVLAYER preenche (Divisa, Bordo, Existente, Sarjeta ou Ignorar), escolhida no painel.</summary>
    internal static string? AlvoLayer;

    private static string NomeAlvo(string alvo)
        => alvo == "Bordo" ? "bordo do pavimento" : alvo == "Existente" ? "bordo existente" : alvo == "Sarjeta" ? "sarjeta existente" : alvo == "Ignorar" ? "layer ignorado" : "divisa de faixa";

    // ------------------------------------------------------------------ apoio

    internal static Pt Wcs(Editor ed, Point3d ucs)
    {
        Point3d w = ucs.TransformBy(ed.CurrentUserCoordinateSystem);
        return new Pt(w.X, w.Y);
    }

    /// <summary>Garante configuracao, leitura do desenho e modelo montado; explica na linha de comando o que faltar.</summary>
    internal static bool Garantir(PavSessao s, Editor ed, bool reler = false)
    {
        if (s.SugerirConfig()) s.Gravar();
        if (!s.Configurado)
        {
            ed.WriteMessage("\nEscolha o Alignment de referência e o Corridor (ou o layer de Bordo do pavimento) em C3DPAVIMENTO > Configuração.");
            try { PavimentoPanel.ShowPanel(PavimentoPanel.Config); } catch (System.Exception) { }
            return false;
        }
        if (s.Modelo != null && !reler) { AvisarTrocas(ed, s); return true; }
        bool ler = reler || s.Leitura == null;
        if (ler)
            ed.WriteMessage(s.Dados.Config.SemCorridor
                ? "\nLendo as polylines de bordo e os xrefs (só leitura)..."
                : $"\nLendo o Corridor {string.Join(", ", s.Dados.Config.ListaCorridors())} e os xrefs (só leitura)...");
        bool ok = s.Montar(ler);
        PavLeitura? l = s.Leitura;
        if (l != null)
        {
            if (ler)
                ed.WriteMessage($"\n  {l.Secoes} seções, {l.Guias} linhas de bordo, {l.Bordos} polylines de bordo, {l.Divisas} divisas{(l.DivisasManuais > 0 ? $" ({l.DivisasManuais} manuais)" : "")}{(l.Ocultas > 0 ? $" ({l.Ocultas} em layer congelado ou desligado, fora)" : "")}, {l.Existente} linhas de bordo existente, {l.Sarjeta} de sarjeta existente" +
                    (l.CorridorPorReferencia ? " (Corridor por data shortcut)." : "."));
            foreach (string a in l.Avisos) ed.WriteMessage("\n  Atenção: " + a);
        }
        if (!ok || s.Modelo == null)
        {
            ed.WriteMessage("\n  Não foi possível montar as faixas. Confira C3DPAVIMENTO > Configuração (detalhe no log, C3DLOG).");
            return false;
        }
        ModeloPavimento m = s.Modelo;
        if (ler)
            ed.WriteMessage($"\n  Faixas {string.Join(", ", m.NumerosDeFaixa)}; {m.Areas.Count} áreas à parte; {m.Pendencias.Count} pendências; " +
                $"pavimento {Estaca.N(m.Pavimento.Area, "0")} m²{(m.PavimentoPorBordos ? " (entre as polylines de bordo, sem Corridor)" : "")}.");
        if (ler) AvisarDivisoes(ed, s);
        AvisarTrocas(ed, s);
        return true;
    }

    /// <summary>
    /// Areas divididas por divisa manual (PAV-DIVISA): pedacos com m2 e onde ficaram os trechos e as unioes ja lancados
    /// (no pedaco que tem o ponto guardado deles).
    /// </summary>
    internal static void AvisarDivisoes(Editor ed, PavSessao s)
    {
        ModeloPavimento? m = s.Modelo;
        if (m == null) return;
        foreach (var (cod, m2, pedacos) in m.Divisoes)
        {
            string txt = $"Área {cod} ({Estaca.N(m2, "0.0")} m²) dividida pela divisa manual em " +
                string.Join(", ", pedacos.Select(p => $"{p.Codigo} ({Estaca.N(p.Area.Area, "0.0")} m²)")) + ".";
            foreach (AreaAParte p in pedacos)
            {
                var ts = s.Dados.Trechos.Where(t => t.DeArea && m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast)) == p).Select(t => t.Id).ToList();
                if (ts.Count > 0) txt += $" Trecho {string.Join(", ", ts)} na {p.Codigo}.";
                if (p.UnidaAFaixa > 0) txt += $" {p.Codigo} unida à faixa {p.UnidaAFaixa}.";
            }
            ed.WriteMessage("\n  " + txt);
            PluginLog.Info(Modulo, txt);
        }
    }


    /// <summary>
    /// Avisa, uma vez, os trechos que acompanharam a mudanca de numero da faixa (<see cref="PavSessao.Trocas"/>) e os que
    /// com isso ficaram por cima de outro trecho da mesma faixa (a area contaria duas vezes).
    /// </summary>
    internal static void AvisarTrocas(Editor ed, PavSessao s)
    {
        if (s.Trocas.Count == 0) return;
        var trocas = s.Trocas.ToList();
        s.Trocas.Clear();
        ed.WriteMessage("\n  Numeração das faixas mudou: " +
            string.Join("; ", trocas.Select(x => $"trecho {x.Id} da Faixa {x.De} para a Faixa {x.Para}")) + ".");
        var vistos = new HashSet<int>();
        foreach (var x in trocas)
        {
            PavTrecho? t = s.Dados.Trechos.FirstOrDefault(o => o.Id == x.Id);
            if (t == null) continue;
            vistos.Add(t.Id);
            AvisarSobrepostos(ed, t, Sobrepostos(s, t).Where(o => !vistos.Contains(o.Id)).ToList());
        }
    }

    /// <summary>Depois de redesenhar tudo: avisa cada par de trechos do mesmo limite no mesmo lugar, uma vez por par.</summary>
    internal static void AvisarSobrepostosTodos(Editor ed, PavSessao s)
    {
        foreach (PavTrecho t in s.Dados.Trechos.OrderBy(o => o.Id))
            AvisarSobrepostos(ed, t, Sobrepostos(s, t).Where(o => o.Id > t.Id).ToList());
    }

    /// <summary>Redesenha as hachuras dos trechos. "aviso" troca a mensagem padrao da linha de comando.</summary>
    internal static void Redesenhar(Document doc, PavSessao s, IEnumerable<PavTrecho> trechos, string? aviso = null)
    {
        Editor ed = doc.Editor;
        int feitos = 0; var semArea = new List<int>();
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        long hachuras = 0, gravar = 0;
        var mexidos = new List<int>();
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            foreach (PavTrecho t in trechos.ToList())
            {
                mexidos.Add(t.Id);
                Regiao? reg = s.RegiaoDoTrecho(t);
                if (reg == null || reg.Vazia)
                {
                    PavimentoHatch.Apagar(doc.Database, tr, t);
                    t.Area = 0; t.Perimetro = 0;
                    semArea.Add(t.Id);
                    continue;
                }
                s.Referenciar(t);
                PavimentoHatch.Desenhar(doc.Database, tr, s.Dados, t, reg, s.PontasDoTrecho(t, reg), s.PlacasDoTrecho(t, reg));
                feitos++;
            }
            hachuras = relogio.ElapsedMilliseconds;
            PavimentoStore.Gravar(doc.Database, tr, s.Dados, mexidos);
            gravar = relogio.ElapsedMilliseconds - hachuras;
            tr.Commit();
        }
        PluginLog.Info(Modulo, $"Redesenho de {feitos} hachura(s): hachuras {hachuras} ms, gravar {gravar} ms, total com commit {relogio.ElapsedMilliseconds} ms");
        ed.WriteMessage(aviso ?? $"\n  {feitos} hachura(s) redesenhada(s).");
        if (semArea.Count > 0)
            ed.WriteMessage($"\n  Atenção: trecho(s) {string.Join(", ", semArea)} sem área na geometria atual (faixa ou área não existe mais).");
    }

    private static void Falha(System.Exception ex, string oque)
    {
        PluginLog.Erro(Modulo, "Falha ao " + oque, ex);
        try { Doc()?.Editor.WriteMessage($"\nPAVIMENTO: não foi possível {oque}: {ex.Message} (detalhe no log, C3DLOG)."); }
        catch (System.Exception) { }
    }
}
